// ============================================================================
// Contoso Retail - Azure Infrastructure (Flex Consumption)
// Multi-Agent Workshop
// ============================================================================
// Each attendee deploys into their own subscription.
// The unique suffix (5 chars) is derived from the temporary tenant name.
//
// Plan: Flex Consumption (FC1 / Linux)
// - Full identity-based storage (no connection strings for runtime)
// - No pre-created file share required
// - Deployment via blob container
// Based on: https://github.com/Azure-Samples/azure-functions-flex-consumption-samples
// ============================================================================

targetScope = 'resourceGroup'

// ============================================================================
// Parameters
// ============================================================================

@description('Temporary tenant name assigned to the attendee (e.g. "contoso-abc123tenant"). Optional: defaults to subscription ID when not provided.')
param tenantName string = ''

@description('Resource location. Default: eastus.')
param location string = 'eastus'

@description('Name of the GPT model to deploy in AI Services.')
param gptModelName string = 'gpt-5.1'

@description('GPT model version.')
param gptModelVersion string = '2025-11-13'

@description('Model deployment name (independent of the model name).')
param gptDeploymentName string = 'gpt-deployment'

@description('Deployment capacity (tokens per minute in thousands).')
param gptDeploymentCapacity int = 30

@description('Pricing tier of the Foundry IQ (Azure AI Search) service used by MarketingAgent for the product catalog. "basic" (~US$2.5/day) works in any subscription. "free" costs nothing but is limited to ONE service per subscription, so the deployment fails if you already have one.')
@allowed([
  'free'
  'basic'
  'standard'
])
param searchSku string = 'basic'

@description('Embedding model used by Foundry IQ to vectorize the product catalog.')
param embeddingModelName string = 'text-embedding-3-small'

@description('Embedding model version.')
param embeddingModelVersion string = '1'

@description('Embedding deployment name (independent of the model name).')
param embeddingDeploymentName string = 'embedding-deployment'

@description('Embedding deployment capacity (tokens per minute in thousands).')
param embeddingDeploymentCapacity int = 30

@description('Fabric Warehouse SQL endpoint (no protocol), e.g.: xyz.datawarehouse.fabric.microsoft.com')
param fabricWarehouseSqlEndpoint string = ''

@description('Fabric Warehouse database name.')
param fabricWarehouseDatabase string = ''

@description('Full Fabric SQL connection string. Used to preserve an existing value when endpoint/database are not provided.')
param fabricWarehouseConnectionString string = ''

// ============================================================================
// Variables - Suffix and names
// ============================================================================

var suffix = substring(uniqueString(empty(tenantName) ? subscription().subscriptionId : tenantName), 0, 5)

var storageAccountName = 'stcontosoretail${suffix}'
var appServicePlanName = 'asp-contosoretail-${suffix}'
var functionAppName = 'func-contosoretail-${suffix}'
var aiFoundryName = 'ais-contosoretail-${suffix}'
var aiProjectName = 'aip-contosoretail-${suffix}'
var searchServiceName = 'srch-contosoretail-${suffix}'

// Foundry IQ (knowledge base) names. JulieDeployer/Program.cs creates the knowledge
// source and the knowledge base with these same names: keep both in sync.
var knowledgeContainerName = 'knowledge'
var knowledgeBaseName = 'contoso-catalog-kb'
var knowledgeBaseConnectionName = 'foundryiq-kb-connection'
var searchApiVersion = '2026-10-01'

// Built-in role definition IDs
var storageBlobDataReaderRoleId = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'
var cognitiveServicesUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'
var searchIndexDataReaderRoleId = '1407120a-92aa-4202-b7e9-c0e197c71c8f'

// Container for the Function App deployment package
var deploymentContainerName = 'app-package-${toLower(functionAppName)}'
var hasFabricWarehouseConfig = !empty(fabricWarehouseSqlEndpoint) && !empty(fabricWarehouseDatabase)
var computedFabricWarehouseConnectionString = 'Server=tcp:${fabricWarehouseSqlEndpoint},1433;Database=${fabricWarehouseDatabase};Encrypt=True;TrustServerCertificate=False;Authentication=Active Directory Default;Connection Timeout=30;'
var effectiveFabricWarehouseConnectionString = !empty(fabricWarehouseConnectionString)
  ? fabricWarehouseConnectionString
  : (hasFabricWarehouseConfig ? computedFabricWarehouseConnectionString : '')
var optionalFabricSettings = !empty(effectiveFabricWarehouseConnectionString)
  ? [
      { name: 'FabricWarehouseConnectionString', value: effectiveFabricWarehouseConnectionString }
    ]
  : []

var tags = {
  project: 'taller-multi-agentic'
  environment: 'workshop'
}

// ============================================================================
// 1. Storage Account
// ============================================================================

resource storageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageAccountName
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    supportsHttpsTrafficOnly: true
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false // Flex Consumption supports full identity-based access
  }
}

// Blob containers: reports (app) + deployment package

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storageAccount
  name: 'default'
}

resource reportsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'reports'
}

resource deploymentContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: deploymentContainerName
}

// Product catalog that Foundry IQ indexes (JulieDeployer/Program.cs uploads it)
resource knowledgeContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: knowledgeContainerName
}

// Flex Consumption does not require a file share, but does need table and queue services
resource tableService 'Microsoft.Storage/storageAccounts/tableServices@2023-05-01' = {
  parent: storageAccount
  name: 'default'
}

resource queueService 'Microsoft.Storage/storageAccounts/queueServices@2023-05-01' = {
  parent: storageAccount
  name: 'default'
}

// ============================================================================
// 2. App Service Plan (Flex Consumption FC1 / Linux)
// ============================================================================

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  tags: tags
  sku: {
    name: 'FC1'
    tier: 'FlexConsumption'
  }
  properties: {
    reserved: true // Linux required for Flex Consumption
  }
}

// ============================================================================
// 3. Function App (Flex Consumption / Linux)
// ============================================================================

resource functionApp 'Microsoft.Web/sites@2023-12-01' = {
  name: functionAppName
  location: location
  tags: tags
  kind: 'functionapp,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storageAccount.properties.primaryEndpoints.blob}${deploymentContainerName}'
          authentication: {
            type: 'SystemAssignedIdentity'
          }
        }
      }
      scaleAndConcurrency: {
        maximumInstanceCount: 100
        instanceMemoryMB: 2048
      }
      runtime: {
        name: 'dotnet-isolated'
        version: '10.0'
      }
    }
    siteConfig: {
      appSettings: concat([
        { name: 'AzureWebJobsStorage__credential', value: 'managedidentity' }
        { name: 'AzureWebJobsStorage__blobServiceUri', value: 'https://${storageAccountName}.blob.${environment().suffixes.storage}' }
        { name: 'AzureWebJobsStorage__queueServiceUri', value: 'https://${storageAccountName}.queue.${environment().suffixes.storage}' }
        { name: 'AzureWebJobsStorage__tableServiceUri', value: 'https://${storageAccountName}.table.${environment().suffixes.storage}' }
        { name: 'StorageAccountName', value: storageAccountName }
        { name: 'FUNCTIONS_EXTENSION_VERSION', value: '~4' }
        { name: 'BillTemplate', value: 'https://raw.githubusercontent.com/warnov/multi-agentic-workshop/refs/heads/master/assets/bill-template.en.html' }
      ], optionalFabricSettings)
    }
  }
}

// ============================================================================
// 3b. Role Assignments - Function App → Storage Account
// ============================================================================
// The Function App uses Managed Identity for everything: runtime + code.
// Three roles are required:
//   - Storage Blob Data Owner         → triggers, bindings, blob storage, deployment
//   - Storage Queue Data Contributor  → queue triggers
//   - Storage Account Contributor     → general management

module functionStorageRbac 'storage-rbac.bicep' = {
  name: 'functionStorageRbacDeployment'
  params: {
    storageAccountName: storageAccount.name
    principalId: functionApp.identity.principalId
  }
}

// ============================================================================
// 7. Foundry Resource (CognitiveServices/accounts with allowProjectManagement)
// ============================================================================
// This resource combines AI Services + Foundry Hub into a single resource.
// Replaces the old Hub pattern (MachineLearningServices/workspaces kind:Hub).
// Ref: https://learn.microsoft.com/azure/ai-foundry/how-to/create-resource-template

resource aiFoundry 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: aiFoundryName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  sku: {
    name: 'S0'
  }
  kind: 'AIServices'
  properties: {
    allowProjectManagement: true
    customSubDomainName: aiFoundryName
    disableLocalAuth: false
    publicNetworkAccess: 'Enabled'
  }
}

// ============================================================================
// 8. Foundry Project (direct child of the Foundry Resource)
// ============================================================================

resource aiProject 'Microsoft.CognitiveServices/accounts/projects@2025-06-01' = {
  name: aiProjectName
  parent: aiFoundry
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {}
}

// ============================================================================
// 9. Model Deployments (GPT + embeddings on the Foundry Resource)
// ============================================================================
// Deployments on the same account must not overlap with other operations on it
// (RequestConflict), so they are chained: project -> GPT -> embeddings.

resource gptDeployment 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: aiFoundry
  name: gptDeploymentName
  dependsOn: [
    aiProject
  ]
  sku: {
    name: 'Standard'
    capacity: gptDeploymentCapacity
  }
  properties: {
    model: {
      name: gptModelName
      format: 'OpenAI'
      version: gptModelVersion
    }
  }
}

// Embeddings used by Foundry IQ to vectorize the product catalog
resource embeddingDeployment 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: aiFoundry
  name: embeddingDeploymentName
  dependsOn: [
    gptDeployment
  ]
  sku: {
    name: 'Standard'
    capacity: embeddingDeploymentCapacity
  }
  properties: {
    model: {
      name: embeddingModelName
      format: 'OpenAI'
      version: embeddingModelVersion
    }
  }
}

// ============================================================================
// 10. Foundry IQ (Azure AI Search): product-catalog knowledge for MarketingAgent
// ============================================================================
// The service only hosts the engine. The knowledge source and the knowledge base
// are data-plane objects created by JulieDeployer/Program.cs (like the Toolbox).
// Entra ID authentication is enabled (aadOrApiKey) so no keys are needed.

resource searchService 'Microsoft.Search/searchServices@2025-05-01' = {
  name: searchServiceName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  sku: {
    name: searchSku
  }
  properties: {
    replicaCount: 1
    partitionCount: 1
    hostingMode: 'Default'
    publicNetworkAccess: 'enabled'
    semanticSearch: 'free'
    authOptions: {
      aadOrApiKey: {
        aadAuthFailureMode: 'http401WithBearerChallenge'
      }
    }
  }
}

// The service identity runs the generated indexer: it reads the catalog from Blob...
resource searchStorageReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storageAccount.id, searchService.id, storageBlobDataReaderRoleId)
  scope: storageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReaderRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ...and calls the embedding deployment to vectorize it.
resource searchModelsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(aiFoundry.id, searchService.id, cognitiveServicesUserRoleId)
  scope: aiFoundry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUserRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// The Foundry project identity queries the knowledge base on behalf of the agents.
// Read access to the search service is the only permission it needs.
resource projectSearchReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(searchService.id, aiProject.id, searchIndexDataReaderRoleId)
  scope: searchService
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', searchIndexDataReaderRoleId)
    principalId: aiProject.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Project connection (RemoteTool + managed identity) that lets agents call the
// knowledge base through its MCP endpoint without any key.
resource knowledgeBaseConnection 'Microsoft.CognitiveServices/accounts/projects/connections@2025-10-01-preview' = {
  parent: aiProject
  name: knowledgeBaseConnectionName
  dependsOn: [
    projectSearchReader
  ]
  properties: {
    // 'ProjectManagedIdentity' is accepted by the service but missing from the published Bicep types.
    #disable-next-line BCP036
    authType: 'ProjectManagedIdentity'
    category: 'RemoteTool'
    target: 'https://${searchService.name}.search.windows.net/knowledgebases/${knowledgeBaseName}/mcp?api-version=${searchApiVersion}'
    isSharedToAll: true
    audience: 'https://search.azure.com/'
    metadata: {
      ApiType: 'Azure'
    }
  }
}

// ============================================================================
// Outputs
// ============================================================================

output suffix string = suffix
output storageAccountName string = storageAccountName
output functionAppName string = functionAppName
output functionAppUrl string = 'https://${functionAppName}.azurewebsites.net'
output aiFoundryName string = aiFoundryName
output aiFoundryEndpoint string = aiFoundry.properties.endpoint
output aiProjectName string = aiProjectName
output foundryProjectEndpoint string = aiProject.properties.endpoints['AI Foundry API']
output subscriptionId string = subscription().subscriptionId
output resourceGroupName string = resourceGroup().name
output searchServiceName string = searchService.name
output searchEndpoint string = 'https://${searchService.name}.search.windows.net'
output searchSku string = searchSku
output knowledgeContainerName string = knowledgeContainerName
output knowledgeBaseName string = knowledgeBaseName
output knowledgeBaseConnectionName string = knowledgeBaseConnection.name
output embeddingDeploymentName string = embeddingDeployment.name
