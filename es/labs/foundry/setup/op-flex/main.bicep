// ============================================================================
// Contoso Retail - Infraestructura Azure (Flex Consumption)
// Taller Multi-Agéntico
// ============================================================================
// Cada attendee despliega en su propia suscripción.
// El sufijo único (5 chars) lo generan los scripts de despliegue al crear el resource group
// y queda guardado en su tag 'suffix', así que borrar y volver a crear el grupo da nombres nuevos.
//
// Plan: Flex Consumption (FC1 / Linux)
// - Identity-based storage completo (sin connection strings para runtime)
// - No requiere file share pre-creado
// - Deployment via blob container
// Basado en: https://github.com/Azure-Samples/azure-functions-flex-consumption-samples
// ============================================================================

targetScope = 'resourceGroup'

// ============================================================================
// Parámetros
// ============================================================================

@description('Sufijo único de 5 caracteres de los nombres de los recursos (letras minúsculas y dígitos). Los scripts de despliegue lo generan una sola vez por resource group.')
@minLength(5)
@maxLength(5)
param suffix string

@description('Ubicación de los recursos. Por defecto: eastus.')
param location string = 'eastus'

@description('Nombre del modelo GPT a desplegar en AI Services.')
param gptModelName string = 'gpt-5.1'

@description('Versión del modelo GPT.')
param gptModelVersion string = '2025-11-13'

@description('Nombre del deployment del modelo (independiente del nombre del modelo).')
param gptDeploymentName string = 'gpt-deployment'

@description('Capacidad del deployment (tokens por minuto en miles).')
param gptDeploymentCapacity int = 30

@description('Nivel de precio del servicio Foundry IQ (Azure AI Search) que usa MarketingAgent para el catálogo de productos. "basic" (~US$2.5/día) funciona en cualquier suscripción. "free" no cuesta nada pero está limitado a UN servicio por suscripción, así que el despliegue falla si ya tienes uno.')
@allowed([
  'free'
  'basic'
  'standard'
])
param searchSku string = 'basic'

@description('Modelo de embeddings que usa Foundry IQ para vectorizar el catálogo de productos.')
param embeddingModelName string = 'text-embedding-3-small'

@description('Versión del modelo de embeddings.')
param embeddingModelVersion string = '1'

@description('Nombre del deployment de embeddings (independiente del nombre del modelo).')
param embeddingDeploymentName string = 'embedding-deployment'

@description('Capacidad del deployment de embeddings (tokens por minuto en miles).')
param embeddingDeploymentCapacity int = 30

@description('Endpoint SQL del Warehouse de Fabric (sin protocolo), por ejemplo: xyz.datawarehouse.fabric.microsoft.com')
param fabricWarehouseSqlEndpoint string = ''

@description('Nombre de la base de datos del Warehouse de Fabric.')
param fabricWarehouseDatabase string = ''

@description('Connection string SQL completa de Fabric. Se usa para preservar un valor existente cuando no se envían endpoint/database.')
param fabricWarehouseConnectionString string = ''

// ============================================================================
// Variables - Nombres
// ============================================================================

var storageAccountName = 'stcontosoretail${suffix}'
var appServicePlanName = 'asp-contosoretail-${suffix}'
var functionAppName = 'func-contosoretail-${suffix}'
var aiFoundryName = 'ais-contosoretail-${suffix}'
var aiProjectName = 'aip-contosoretail-${suffix}'
var searchServiceName = 'srch-contosoretail-${suffix}'

// Nombres de Foundry IQ (base de conocimiento). JulieDeployer/Program.cs crea la
// knowledge source y la knowledge base con estos mismos nombres: mantén ambos en sincronía.
var knowledgeContainerName = 'knowledge'
var knowledgeBaseName = 'contoso-catalog-kb'
var knowledgeBaseConnectionName = 'foundryiq-kb-connection'
var searchApiVersion = '2026-10-01'

// IDs de definiciones de roles integrados
var storageBlobDataReaderRoleId = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'
var cognitiveServicesUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'
var searchIndexDataReaderRoleId = '1407120a-92aa-4202-b7e9-c0e197c71c8f'

// Container para el paquete de deployment de la Function App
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
    allowSharedKeyAccess: false // Flex Consumption soporta identity-based completo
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

// Catálogo de productos que indexa Foundry IQ (JulieDeployer/Program.cs lo sube)
resource knowledgeContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: knowledgeContainerName
}

// Flex Consumption no requiere file share, pero sí table y queue services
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
    reserved: true // Linux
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
        { name: 'BillTemplate', value: 'https://raw.githubusercontent.com/warnov/multi-agentic-workshop/refs/heads/master/assets/bill-template.html' }
      ], optionalFabricSettings)
    }
  }
}

// ============================================================================
// 3b. Role Assignments - Function App → Storage Account
// ============================================================================
// La Function App usa Managed Identity para TODO: runtime + código.
// Se requieren 3 roles:
//   - Storage Blob Data Owner       → triggers, bindings, blob storage, deployment
//   - Storage Queue Data Contributor → queue triggers
//   - Storage Account Contributor   → gestión general

module functionStorageRbac 'storage-rbac.bicep' = {
  name: 'functionStorageRbacDeployment'
  params: {
    storageAccountName: storageAccount.name
    principalId: functionApp.identity.principalId
  }
}

// ============================================================================
// 7. Foundry Resource (CognitiveServices/accounts con allowProjectManagement)
// ============================================================================
// Este recurso unifica AI Services + Foundry Hub en un solo recurso.
// Reemplaza el antiguo patrón Hub (MachineLearningServices/workspaces kind:Hub).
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
// 8. Foundry Project (hijo directo del Foundry Resource)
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
// 9. Model Deployments (GPT + embeddings sobre el Foundry Resource)
// ============================================================================
// Los deployments de una misma cuenta no pueden solaparse con otras operaciones
// sobre ella (RequestConflict), así que se encadenan: project -> GPT -> embeddings.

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

// Embeddings que usa Foundry IQ para vectorizar el catálogo de productos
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
// 10. Foundry IQ (Azure AI Search): conocimiento del catálogo de productos para MarketingAgent
// ============================================================================
// El servicio solo aloja el motor. La knowledge source y la knowledge base son
// objetos del plano de datos que crea JulieDeployer/Program.cs (igual que el Toolbox).
// Se habilita la autenticación con Entra ID (aadOrApiKey) para no usar llaves.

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

// La identidad del servicio ejecuta el indexer generado: lee el catálogo desde Blob...
resource searchStorageReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storageAccount.id, searchService.id, storageBlobDataReaderRoleId)
  scope: storageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReaderRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ...y llama al deployment de embeddings para vectorizarlo.
resource searchModelsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(aiFoundry.id, searchService.id, cognitiveServicesUserRoleId)
  scope: aiFoundry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUserRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// La identidad del proyecto Foundry consulta la base de conocimiento en nombre de los agentes.
// El acceso de lectura al servicio de búsqueda es el único permiso que necesita.
resource projectSearchReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(searchService.id, aiProject.id, searchIndexDataReaderRoleId)
  scope: searchService
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', searchIndexDataReaderRoleId)
    principalId: aiProject.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Conexión del proyecto (RemoteTool + identidad administrada) que permite a los agentes
// llamar a la base de conocimiento por su endpoint MCP sin ninguna llave.
resource knowledgeBaseConnection 'Microsoft.CognitiveServices/accounts/projects/connections@2025-10-01-preview' = {
  parent: aiProject
  name: knowledgeBaseConnectionName
  dependsOn: [
    projectSearchReader
  ]
  properties: {
    // 'ProjectManagedIdentity' lo acepta el servicio pero falta en los tipos de Bicep publicados.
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
