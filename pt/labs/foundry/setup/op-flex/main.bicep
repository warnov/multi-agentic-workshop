// ============================================================================
// Contoso Retail - Infraestrutura Azure (Flex Consumption)
// Workshop Multi-Agêntico
// ============================================================================
// Cada participante implanta em sua própria assinatura.
// O sufixo único (5 chars) é gerado pelos scripts de implantação quando o Resource Group é criado
// e fica guardado na tag 'suffix' dele; assim, excluir e recriar o grupo gera nomes novos.
//
// Plan: Flex Consumption (FC1 / Linux)
// - Identity-based storage completo (sin connection strings para runtime)
// - No requiere file share pre-creado
// - Deployment via blob container
// Basado en: https://github.com/Azure-Samples/azure-functions-flex-consumption-samples
// ============================================================================

targetScope = 'resourceGroup'

// ============================================================================
// Parâmetros
// ============================================================================

@description('Sufixo único de 5 caracteres dos nomes dos recursos (letras minúsculas e dígitos). Os scripts de implantação o geram uma vez por Resource Group.')
@minLength(5)
@maxLength(5)
param suffix string

@description('Localização dos recursos. Padrão: eastus.')
param location string = 'eastus'

@description('Nome do modelo GPT a implantar no AI Services.')
param gptModelName string = 'gpt-5.1'

@description('Versão do modelo GPT.')
param gptModelVersion string = '2025-11-13'

@description('Nome do deployment do modelo (independente do nome do modelo).')
param gptDeploymentName string = 'gpt-deployment'

@description('Capacidade do deployment (tokens por minuto em milhares).')
param gptDeploymentCapacity int = 30

@description('Camada de preço do serviço Foundry IQ (Azure AI Search) usado pelo MarketingAgent para o catálogo de produtos. "basic" (~US$2,5/dia) funciona em qualquer assinatura. "free" não tem custo, mas é limitado a UM serviço por assinatura, então a implantação falha se você já tiver um.')
@allowed([
  'free'
  'basic'
  'standard'
])
param searchSku string = 'basic'

@description('Modelo de embeddings usado pelo Foundry IQ para vetorizar o catálogo de produtos.')
param embeddingModelName string = 'text-embedding-3-small'

@description('Versão do modelo de embeddings.')
param embeddingModelVersion string = '1'

@description('Nome do deployment de embeddings (independente do nome do modelo).')
param embeddingDeploymentName string = 'embedding-deployment'

@description('Capacidade do deployment de embeddings (tokens por minuto em milhares).')
param embeddingDeploymentCapacity int = 30

@description('Endpoint SQL do Warehouse do Fabric (sem protocolo), por exemplo: xyz.datawarehouse.fabric.microsoft.com')
param fabricWarehouseSqlEndpoint string = ''

@description('Nome do banco de dados do Warehouse do Fabric.')
param fabricWarehouseDatabase string = ''

@description('Connection string SQL completa do Fabric. Usada para preservar um valor existente quando endpoint/database não são enviados.')
param fabricWarehouseConnectionString string = ''

// ============================================================================
// Variáveis - Nomes
// ============================================================================

var storageAccountName = 'stcontosoretail${suffix}'
var appServicePlanName = 'asp-contosoretail-${suffix}'
var functionAppName = 'func-contosoretail-${suffix}'
var aiFoundryName = 'ais-contosoretail-${suffix}'
var aiProjectName = 'aip-contosoretail-${suffix}'
var searchServiceName = 'srch-contosoretail-${suffix}'

// Nomes do Foundry IQ (base de conhecimento). O JulieDeployer/Program.cs cria a
// knowledge source e a knowledge base com estes mesmos nomes: mantenha os dois em sincronia.
var knowledgeContainerName = 'knowledge'
var knowledgeBaseName = 'contoso-catalog-kb'
var knowledgeBaseConnectionName = 'foundryiq-kb-connection'
var searchApiVersion = '2026-10-01'

// IDs das definições de roles internas (built-in)
var storageBlobDataReaderRoleId = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'
var cognitiveServicesUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'
var searchIndexDataReaderRoleId = '1407120a-92aa-4202-b7e9-c0e197c71c8f'

// Container para o pacote de deployment da Function App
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

// Catálogo de produtos que o Foundry IQ indexa (o JulieDeployer/Program.cs o envia)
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
        { name: 'BillTemplate', value: 'https://raw.githubusercontent.com/warnov/multi-agentic-workshop/refs/heads/master/assets/bill-template.pt.html' }
      ], optionalFabricSettings)
    }
  }
}

// ============================================================================
// 3b. Role Assignments - Function App → Storage Account
// ============================================================================
// A Function App usa Managed Identity para TUDO: runtime + código.
// São necessários 3 roles:
//   - Storage Blob Data Owner       → triggers, bindings, blob storage, deployment
//   - Storage Queue Data Contributor → queue triggers
//   - Storage Account Contributor   → gestão geral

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
// Este recurso unifica AI Services + Foundry Hub em um único recurso.
// Substitui o antigo padrão Hub (MachineLearningServices/workspaces kind:Hub).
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
// 8. Foundry Project (filho direto do Foundry Resource)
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
// 9. Model Deployments (GPT + embeddings sobre o Foundry Resource)
// ============================================================================
// Deployments na mesma conta não devem se sobrepor a outras operações sobre ela
// (RequestConflict), então são encadeados: projeto -> GPT -> embeddings.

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

// Embeddings usados pelo Foundry IQ para vetorizar o catálogo de produtos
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
// 10. Foundry IQ (Azure AI Search): conhecimento do catálogo de produtos para o MarketingAgent
// ============================================================================
// O serviço apenas hospeda o motor. A knowledge source e a knowledge base são
// objetos de data plane criados pelo JulieDeployer/Program.cs (como o Toolbox).
// A autenticação Entra ID está habilitada (aadOrApiKey), então nenhuma chave é necessária.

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

// A identidade do serviço executa o indexer gerado: lê o catálogo do Blob...
resource searchStorageReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storageAccount.id, searchService.id, storageBlobDataReaderRoleId)
  scope: storageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReaderRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ...e chama o deployment de embeddings para vetorizá-lo.
resource searchModelsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(aiFoundry.id, searchService.id, cognitiveServicesUserRoleId)
  scope: aiFoundry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUserRoleId)
    principalId: searchService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// A identidade do projeto Foundry consulta a base de conhecimento em nome dos agentes.
// O acesso de leitura ao serviço de busca é a única permissão de que ela precisa.
resource projectSearchReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(searchService.id, aiProject.id, searchIndexDataReaderRoleId)
  scope: searchService
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', searchIndexDataReaderRoleId)
    principalId: aiProject.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Conexão do projeto (RemoteTool + managed identity) que permite aos agentes chamar a
// base de conhecimento pelo seu endpoint MCP sem nenhuma chave.
resource knowledgeBaseConnection 'Microsoft.CognitiveServices/accounts/projects/connections@2025-10-01-preview' = {
  parent: aiProject
  name: knowledgeBaseConnectionName
  dependsOn: [
    projectSearchReader
  ]
  properties: {
    // 'ProjectManagedIdentity' é aceito pelo serviço, mas não consta nos tipos Bicep publicados.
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
