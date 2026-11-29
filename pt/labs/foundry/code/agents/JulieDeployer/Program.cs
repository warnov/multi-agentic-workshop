using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.AI.Extensions.OpenAI;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using System.ClientModel;
using System.Net;
using System.Text;
using System.Text.Json;
using OpenAI.Responses;
using JulieDeployer;

#pragma warning disable AAIP001 // Azure.AI.Projects.Agents: Toolbox é uma API de pré-visualização
#pragma warning disable OPENAI001 // API de pré-visualização da OpenAI

// =====================================================================
//  Julie - Agente Orquestradora de Campanhas de Marketing
//  (Microsoft Foundry - nova experiência)
//
//  O Program.cs cuida SOMENTE de:
//  1. Criar/verificar os agentes de prompt no Microsoft Foundry
//     (SqlAgent e MarketingAgent)
//  2. Implantar Julie como agente hospedado a partir do código-fonte
//     do projeto JulieHosted
//  3. Abrir um chat interativo com Julie
//
//  Toda a orquestração é feita pela Julie internamente, já como código do
//  Agent Framework:
//    SqlAgent (tool) → gera T-SQL
//    SqlExecutor (OpenAPI tool) → executa SQL contra o banco de dados
//    MarketingAgent (tool) → gera mensagens personalizadas
//    Julie → organiza o resultado como JSON de campanha
// =====================================================================

// --- Carregar configuração ---
var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .Build();

var foundryEndpoint = config["FoundryProjectEndpoint"]
    ?? throw new InvalidOperationException("Falta FoundryProjectEndpoint em appsettings.json");
var modelDeployment = config["ModelDeploymentName"]
    ?? throw new InvalidOperationException("Falta ModelDeploymentName em appsettings.json");

// URL base da Function App com o executor de consultas SQL.
// É configurada em appsettings.json quando a função estiver implantada.
var functionAppBaseUrl = config["FunctionAppBaseUrl"];

// Foundry IQ (catálogo de produtos): o serviço de busca e a storage account vêm do
// main.bicep. São obrigatórios porque o MarketingAgent sempre recomenda produtos do catálogo.
var searchEndpoint = config["SearchEndpoint"]?.TrimEnd('/');
var storageAccountName = config["StorageAccountName"];
if (string.IsNullOrWhiteSpace(searchEndpoint) || searchEndpoint.Contains('<')
    || string.IsNullOrWhiteSpace(storageAccountName) || storageAccountName.Contains('<'))
{
    throw new InvalidOperationException(
        "Configure SearchEndpoint e StorageAccountName em appsettings.json (substitua <suffix>). " +
        "Se sua infraestrutura foi implantada antes de o Foundry IQ ser adicionado, execute o deploy.ps1 novamente: ele cria o serviço de busca.");
}

// --- Carregar estrutura do banco de dados ---
var dbStructurePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "db-structure.txt");
if (!File.Exists(dbStructurePath))
    dbStructurePath = Path.Combine(Directory.GetCurrentDirectory(), "db-structure.txt");
if (!File.Exists(dbStructurePath))
{
    throw new FileNotFoundException(
        "O arquivo db-structure.txt não foi encontrado. " +
        "Verifique se ele existe na pasta raiz do projeto JulieDeployer.");
}
var dbStructure = File.ReadAllText(dbStructurePath);
Console.WriteLine($"[Config] Estrutura do banco carregada ({dbStructure.Length} caracteres)");

// --- (Opcional) Baixar a spec OpenAPI da Function App ---
JsonElement? openApiSpecJson = null;

if (!string.IsNullOrEmpty(functionAppBaseUrl) && !functionAppBaseUrl.StartsWith("<"))
{
    Console.WriteLine("[OpenAPI] Baixando a especificação da Function App...");
    var openApiUrl = $"{functionAppBaseUrl}/openapi/v3.json";
    var maxAttempts = 3;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            using var httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(20)
            };

            var openApiSpec = await httpClient.GetStringAsync(openApiUrl);
            openApiSpecJson = JsonSerializer.Deserialize<JsonElement>(openApiSpec);
            Console.WriteLine($"[OpenAPI] Especificação baixada ({openApiSpec.Length} bytes)");
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[OpenAPI] Tentativa {attempt}/{maxAttempts} falhou: {ex.Message}");
            if (attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                continue;
            }

            Console.WriteLine("[OpenAPI] Julie será criada sem a ferramenta OpenAPI.");
        }
    }
}
else
{
    Console.WriteLine("[Config] FunctionAppBaseUrl não configurada.");
    Console.WriteLine("  → Julie será criada sem a ferramenta OpenAPI (execução SQL pendente).");
    Console.WriteLine("  → Configure FunctionAppBaseUrl em appsettings.json quando a Function App estiver implantada.");
}

// --- Cliente do projeto do Foundry ---
AIProjectClient projectClient = new(
    endpoint: new Uri(foundryEndpoint),
    tokenProvider: new DefaultAzureCredential());

// =====================================================================
//  FASE 1: Criar/verificar os agentes no Microsoft Foundry
// =====================================================================

Console.WriteLine();
Console.WriteLine("========================================");
Console.WriteLine(" Julie - Orquestradora de Campanhas");
Console.WriteLine("========================================");
Console.WriteLine();

// --- Helper para criar ou reutilizar um agente (definição tipada) ---
var agentsClient = projectClient.AgentAdministrationClient;

// Um agente existente é apagado e recriado em vez de versionado, para que
// seja sempre provisionado sob o modelo de objetos atual com a sua própria identidade.
async Task EnsureAgent(string agentName, ProjectsAgentDefinition agentDefinition)
{
    Console.WriteLine($"[Foundry] Procurando o agente '{agentName}'...");
    try
    {
        var existing = agentsClient.GetAgent(agentName);
        Console.WriteLine($"[Foundry] Agente '{agentName}' encontrado");
        Console.Write($"[Foundry] Apagar '{agentName}' e recriá-lo do zero? (s/N): ");
        var answer = Console.ReadLine()?.Trim();
        var shouldRecreate = string.Equals(answer, "s", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(answer, "sim", StringComparison.OrdinalIgnoreCase);

        if (!shouldRecreate)
        {
            Console.WriteLine($"[Foundry] O '{agentName}' existente será mantido.");
            return;
        }

        agentsClient.DeleteAgent(agentName);
        Console.WriteLine($"[Foundry] Agente '{agentName}' apagado.");
    }
    catch (ClientResultException ex) when (ex.Status == 404)
    {
        Console.WriteLine($"[Foundry] Agente '{agentName}' não encontrado. Um novo será criado.");
    }

    ProjectsAgentVersion created = await agentsClient.CreateAgentVersionAsync(
        agentName,
        new ProjectsAgentVersionCreationOptions(agentDefinition));

    Console.WriteLine($"[Foundry] Agente '{agentName}' criado (v{created.Version})");

    // instance_identity não é nulo em agentes com identidade própria do
    // Entra, que é o que o Agent 365 sincroniza.
    using var agentJson = JsonDocument.Parse(agentsClient.GetAgent(agentName).GetRawResponse().Content.ToString());
    var hasIdentity = agentJson.RootElement.TryGetProperty("instance_identity", out var identity)
                      && identity.ValueKind != JsonValueKind.Null;
    Console.WriteLine(hasIdentity
        ? $"[Foundry] {agentName} instance_identity: {identity}"
        : $"[Foundry] {agentName} instance_identity: null/ausente -> o agente não tem identidade própria, NÃO será sincronizado com o Agent 365.");
}


// --- Garantir que existe o Toolbox de Web Search usado pelo MarketingAgent ---
// Criar uma versão de Toolbox é uma chamada de data-plane (SDK), assim como
// criar um agente: não requer nenhum recurso ARM nem conexão com chave.
const string marketingToolboxName = "marketing-websearch-toolbox";
var toolboxesClient = agentsClient.GetAgentToolboxes();

Console.WriteLine($"[Foundry] Procurando o toolbox '{marketingToolboxName}'...");
try
{
    toolboxesClient.Get(marketingToolboxName);
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' já existe, será reutilizado.");
}
catch (ClientResultException ex) when (ex.Status == 404)
{
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' não encontrado. Será criado.");
    await toolboxesClient.CreateVersionAsync(
        marketingToolboxName,
        tools: new List<ToolboxTool> { new WebSearchToolboxTool() },
        description: "Web Search para o MarketingAgent");
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' criado.");
}

// Endpoint "consumer": sempre serve a default_version, então promover uma
// versão nova do toolbox nunca exige tocar ou recompilar o MarketingAgent.
var marketingToolboxEndpoint = new Uri($"{foundryEndpoint}/toolboxes/{marketingToolboxName}/mcp?api-version=v1");

// =====================================================================
//  Foundry IQ: a base de conhecimento do catálogo de produtos usada pelo MarketingAgent
//
//  O Foundry IQ (Azure AI Search) hospeda o catálogo. Como o Toolbox, sua
//  knowledge source e sua knowledge base são objetos de data-plane, criados
//  aqui com chamadas idempotentes. O main.bicep fornece o serviço, o container,
//  o deployment de embeddings, as roles e a conexão do projeto.
// =====================================================================

const string knowledgeSourceName = "contoso-catalog-ks";
const string knowledgeBaseName = "contoso-catalog-kb";                // mesmo nome do main.bicep
const string knowledgeBaseConnectionName = "foundryiq-kb-connection"; // mesmo nome do main.bicep
const string knowledgeContainerName = "knowledge";                    // mesmo nome do main.bicep
const string catalogBlobName = "product-catalog.md";
const string embeddingDeploymentName = "embedding-deployment";
const string embeddingModelName = "text-embedding-3-small";
const string searchApiVersion = "2026-10-01"; // contrato de disponibilidade geral (GA)
const string searchScope = "https://search.azure.com/.default";

var iqSubscriptionId = config["SubscriptionId"];
var iqResourceGroup = config["ResourceGroupName"];
if (string.IsNullOrWhiteSpace(iqSubscriptionId) || iqSubscriptionId.StartsWith('<')
    || string.IsNullOrWhiteSpace(iqResourceGroup) || iqResourceGroup.StartsWith('<'))
{
    throw new InvalidOperationException("Configure SubscriptionId e ResourceGroupName em appsettings.json: o Foundry IQ precisa deles para chegar à storage account.");
}
var foundryAccountName = new Uri(foundryEndpoint).Host.Split('.')[0];

var iqCredential = new DefaultAzureCredential();
using var iqHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

async Task<HttpResponseMessage> IqSendAsync(
    HttpMethod method, string url, string scope, HttpContent? content = null, params (string Name, string Value)[] headers)
{
    var token = await iqCredential.GetTokenAsync(new TokenRequestContext([scope]), default);
    using var request = new HttpRequestMessage(method, url) { Content = content };
    request.Headers.Authorization = new("Bearer", token.Token);
    foreach (var (name, value) in headers) request.Headers.Add(name, value);
    return await iqHttp.SendAsync(request);
}

async Task IqEnsureSuccessAsync(HttpResponseMessage response, string action)
{
    if (response.IsSuccessStatusCode) return;

    var body = await response.Content.ReadAsStringAsync();
    var hint = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
        ? " Seu usuário precisa de 'Search Service Contributor', 'Search Index Data Contributor' e 'Storage Blob Data Contributor' no grupo de recursos. " +
          "Execute o assign-role.sh (pasta setup) e aguarde ~1 minuto, ou: az role assignment create --assignee <seu-usuario> " +
          $"--role \"<role>\" --scope /subscriptions/{iqSubscriptionId}/resourceGroups/{iqResourceGroup}"
        : "";
    throw new InvalidOperationException($"[Foundry IQ] Não foi possível {action} ({(int)response.StatusCode}): {body}{hint}");
}

StringContent IqJson(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

async Task EnsureKnowledgeBaseAsync()
{
    // 1) Enviar o catálogo ao container criado pelo main.bicep.
    var catalogPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "product-catalog.md");
    if (!File.Exists(catalogPath))
        catalogPath = Path.Combine(Directory.GetCurrentDirectory(), "product-catalog.md");
    if (!File.Exists(catalogPath))
        throw new FileNotFoundException("O arquivo product-catalog.md não foi encontrado. Verifique se ele existe na pasta raiz do projeto JulieDeployer.");

    var catalogBytes = await File.ReadAllBytesAsync(catalogPath);
    Console.WriteLine($"[Foundry IQ] Enviando '{catalogBlobName}' ({catalogBytes.Length} bytes) para {storageAccountName}/{knowledgeContainerName}...");
    var blobContent = new ByteArrayContent(catalogBytes);
    blobContent.Headers.ContentType = new("text/markdown");
    using (var blobResponse = await IqSendAsync(
        HttpMethod.Put,
        $"https://{storageAccountName}.blob.core.windows.net/{knowledgeContainerName}/{catalogBlobName}",
        "https://storage.azure.com/.default",
        blobContent,
        ("x-ms-version", "2023-11-03"), ("x-ms-blob-type", "BlockBlob")))
    {
        await IqEnsureSuccessAsync(blobResponse, "enviar o catálogo");
    }

    // 2) Knowledge source: aponta para o container. O Foundry IQ gera o data source,
    //    o skillset (chunking + embeddings), o índice e o indexer. O serviço de busca lê
    //    os blobs com sua própria managed identity (connection string 'ResourceId=': sem chaves).
    var storageResourceId = $"/subscriptions/{iqSubscriptionId}/resourceGroups/{iqResourceGroup}"
                          + $"/providers/Microsoft.Storage/storageAccounts/{storageAccountName}";
    var sourceDefinition = new
    {
        name = knowledgeSourceName,
        kind = "azureBlob",
        description = "Contoso product catalog",
        azureBlobParameters = new
        {
            connectionString = $"ResourceId={storageResourceId};",
            containerName = knowledgeContainerName,
            isADLSGen2 = false,
            ingestionParameters = new
            {
                networkAccessMode = "public",
                contentExtractionMode = "minimal",
                embeddingModel = new
                {
                    kind = "azureOpenAI",
                    azureOpenAIParameters = new
                    {
                        resourceUri = $"https://{foundryAccountName}.cognitiveservices.azure.com/",
                        deploymentId = embeddingDeploymentName,
                        modelName = embeddingModelName
                    }
                }
            }
        }
    };

    Console.WriteLine($"[Foundry IQ] Criando/atualizando a knowledge source '{knowledgeSourceName}'...");
    string indexerName, indexName;
    using (var sourceResponse = await IqSendAsync(
        HttpMethod.Put,
        $"{searchEndpoint}/knowledgesources/{knowledgeSourceName}?api-version={searchApiVersion}",
        searchScope,
        IqJson(sourceDefinition),
        ("Prefer", "return=representation")))
    {
        await IqEnsureSuccessAsync(sourceResponse, "criar a knowledge source");
        using var sourceJson = JsonDocument.Parse(await sourceResponse.Content.ReadAsStringAsync());
        var created = sourceJson.RootElement.GetProperty("azureBlobParameters").GetProperty("createdResources");
        indexerName = created.GetProperty("indexer").GetString()!;
        indexName = created.GetProperty("index").GetString()!;
    }

    // 3) Indexar o catálogo. Uma knowledge source nova inicia seu indexer sozinha, mas também
    //    se solicita uma execução para que um catálogo editado entre execuções seja sempre
    //    reprocessado (409 só significa que já há uma execução em andamento).
    var requestedAt = DateTimeOffset.UtcNow.AddSeconds(-5);
    using (var runResponse = await IqSendAsync(
        HttpMethod.Post,
        $"{searchEndpoint}/indexers('{indexerName}')/search.run?api-version={searchApiVersion}",
        searchScope,
        new StringContent("")))
    {
        if (runResponse.StatusCode != HttpStatusCode.Conflict)
            await IqEnsureSuccessAsync(runResponse, "executar o indexer");
    }

    Console.WriteLine("[Foundry IQ] Indexando o catálogo (chunking + embeddings)...");
    var indexed = false;
    for (var attempt = 1; attempt <= 60 && !indexed; attempt++)
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        using var statusResponse = await IqSendAsync(
            HttpMethod.Get,
            $"{searchEndpoint}/indexers('{indexerName}')/search.status?api-version={searchApiVersion}",
            searchScope);
        await IqEnsureSuccessAsync(statusResponse, "ler o status do indexer");

        using var statusJson = JsonDocument.Parse(await statusResponse.Content.ReadAsStringAsync());
        if (!statusJson.RootElement.TryGetProperty("lastResult", out var lastResult) || lastResult.ValueKind != JsonValueKind.Object)
            continue;

        var state = lastResult.GetProperty("status").GetString();
        var finishedAt = lastResult.TryGetProperty("endTime", out var endTime) && endTime.ValueKind == JsonValueKind.String
            ? endTime.GetDateTimeOffset()
            : (DateTimeOffset?)null;

        if (finishedAt is null || finishedAt < requestedAt)
        {
            Console.WriteLine($"[Foundry IQ] Indexer {state}... ({attempt}/60)");
            continue;
        }

        if (state != "success")
        {
            var errorMessage = lastResult.TryGetProperty("errorMessage", out var message) ? message.GetString() : "sem detalhes";
            throw new InvalidOperationException($"[Foundry IQ] O indexer terminou com status '{state}': {errorMessage}");
        }

        indexed = true;
    }

    if (!indexed)
        throw new TimeoutException("[Foundry IQ] Tempo esgotado esperando o indexer terminar.");

    using (var countResponse = await IqSendAsync(
        HttpMethod.Get,
        $"{searchEndpoint}/indexes('{indexName}')/docs/$count?api-version={searchApiVersion}",
        searchScope))
    {
        await IqEnsureSuccessAsync(countResponse, "contar os chunks indexados");
        Console.WriteLine($"[Foundry IQ] Catálogo indexado: {(await countResponse.Content.ReadAsStringAsync()).Trim()} chunks.");
    }

    // 4) Knowledge base: o que o agente consulta. O reasoning effort 'minimal' não precisa de
    //    um modelo de chat (o próprio modelo do agente já planeja as consultas) e retorna as
    //    passagens correspondentes do catálogo com suas referências.
    var baseDefinition = new
    {
        name = knowledgeBaseName,
        description = "Contoso Retail product catalog with product names, prices and descriptions: "
                    + "bikes, frames, components, cycling clothing and accessories, camping and hiking gear.",
        knowledgeSources = new[] { new { name = knowledgeSourceName } },
        retrievalReasoningEffort = new { kind = "minimal" },
        outputMode = "extractiveData"
    };

    Console.WriteLine($"[Foundry IQ] Criando/atualizando a knowledge base '{knowledgeBaseName}'...");
    using var baseResponse = await IqSendAsync(
        HttpMethod.Put,
        $"{searchEndpoint}/knowledgebases/{knowledgeBaseName}?api-version={searchApiVersion}",
        searchScope,
        IqJson(baseDefinition));
    await IqEnsureSuccessAsync(baseResponse, "criar a knowledge base");
    Console.WriteLine($"[Foundry IQ] Knowledge base '{knowledgeBaseName}' pronta.");
}

await EnsureKnowledgeBaseAsync();

// Endpoint MCP da knowledge base. Os agentes chegam a ele pela conexão do projeto
// criada pelo main.bicep (RemoteTool + managed identity do projeto).
var knowledgeBaseMcpEndpoint = new Uri($"{searchEndpoint}/knowledgebases/{knowledgeBaseName}/mcp?api-version={searchApiVersion}");

// Criar os dois subagentes de prompt que Julie orquestra
await EnsureAgent(SqlAgent.Name, SqlAgent.GetAgentDefinition(modelDeployment, dbStructure, openApiSpecJson));
await EnsureAgent(MarketingAgent.Name, MarketingAgent.GetAgentDefinition(
    modelDeployment, marketingToolboxEndpoint, knowledgeBaseMcpEndpoint, knowledgeBaseConnectionName));

// =====================================================================
//  Julie: agente hospedado implantado a partir do código-fonte
// =====================================================================

const string julieAgentName = "Julie";

// O Foundry compila o código enviado remotamente, então localmente não são
// necessários nem Docker nem um Container Registry.
var hostedSourcePath = Path.GetFullPath(
    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "JulieHosted"));

if (!Directory.Exists(hostedSourcePath))
    throw new DirectoryNotFoundException($"Código do agente hospedado não encontrado em {hostedSourcePath}");

Console.WriteLine($"[Foundry] Enviando o código do agente hospedado Julie a partir de {hostedSourcePath}...");

// O SDK envia a pasta como está e a compilação remota falha com os artefatos
// de build locais, por isso bin/ e obj/ são removidos antes do empacotamento.
foreach (var stale in new[] { "bin", "obj" })
{
    var staleDir = Path.Combine(hostedSourcePath, stale);
    if (Directory.Exists(staleDir))
    {
        Directory.Delete(staleDir, recursive: true);
        Console.WriteLine($"[Foundry] Saída de build local '{stale}' removida antes do envio.");
    }
}

HostedAgentDefinition julieDefinition = new(cpu: "0.5", memory: "1Gi")
{
    Versions = { new ProtocolVersionRecord(ProjectsAgentProtocol.Responses, "2.0.0") },
    CodeConfiguration = new(
        runtime: "dotnet_10",
        entryPoint: ["dotnet", "julie-hosted.dll"],
        dependencyResolution: CodeDependencyResolution.RemoteBuild)
};
julieDefinition.EnvironmentVariables.Add("FOUNDRY_PROJECT_ENDPOINT", foundryEndpoint);
julieDefinition.EnvironmentVariables.Add("AZURE_AI_MODEL_DEPLOYMENT_NAME", modelDeployment);
// auto permite à Julie cair para clientes de demonstração claramente marcados quando falta o Fabric SQL.
julieDefinition.EnvironmentVariables.Add("JULIE_DATA_MODE", config["JulieDataMode"] ?? "auto");

async Task<ProjectsAgentVersion> CreateJulieVersionAsync() =>
    await agentsClient.CreateAgentVersionFromCodeAsync(
        agentName: julieAgentName,
        filePath: hostedSourcePath,
        metadata: new AgentVersionFromCodeMetadata(julieDefinition));

// Oferece apagar a Julie para criá-la novamente do zero.
bool JulieDeletedToRetry()
{
    string currentJson;
    try { currentJson = agentsClient.GetAgent(julieAgentName).GetRawResponse().Content.ToString(); }
    catch (ClientResultException ex) when (ex.Status == 404)
    {
        Console.WriteLine("[Foundry] A 'Julie' ainda não existe, então o conflito está no projeto, não no registro do agente dela.");
        Console.WriteLine("[Foundry] Verifique no portal do Azure se o projeto tem uma identidade atribuída pelo sistema (Identidade), aguarde alguns minutos e execute o deployer novamente.");
        Console.WriteLine("[Foundry] Se continuar falhando, entre em contato com o suporte e inclua o ID da solicitação indicado acima.");
        return false;
    }

    Console.WriteLine("[Foundry] Agente 'Julie' atual:");
    Console.WriteLine(currentJson.Length > 1500 ? currentJson[..1500] + "..." : currentJson);
    Console.Write($"[Foundry] Apagar '{julieAgentName}' e criá-la novamente do zero? (s/N): ");
    var answer = Console.ReadLine()?.Trim();
    if (!string.Equals(answer, "s", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(answer, "sim", StringComparison.OrdinalIgnoreCase))
        return false;

    agentsClient.DeleteAgent(julieAgentName, force: true);
    Console.WriteLine($"[Foundry] Agente '{julieAgentName}' apagado.");
    return true;
}

ProjectsAgentVersion julieVersion;
try
{
    julieVersion = await CreateJulieVersionAsync();
}
catch (ClientResultException ex) when (ex.Status == 409
    && ex.Message.Contains("identity changed", StringComparison.OrdinalIgnoreCase))
{
    // O serviço rejeita a versão com "The project workspace identity changed during
    // version creation" e esperar não resolve, então se oferece recriar a Julie.
    var requestId = System.Text.RegularExpressions.Regex.Match(ex.Message, "Request ID: ([0-9a-f]+)").Groups[1].Value;
    Console.WriteLine($"[Foundry] O serviço rejeitou a nova versão (409, solicitação {requestId}): a identidade do workspace do projeto mudou durante a criação da versão.");
    if (!JulieDeletedToRetry()) throw;
    julieVersion = await CreateJulieVersionAsync();
}

Console.WriteLine($"[Foundry] Versão {julieVersion.Version} da Julie criada. Aguardando o provisionamento...");

for (var attempt = 1; attempt <= 60; attempt++)
{
    await Task.Delay(TimeSpan.FromSeconds(10));
    julieVersion = await agentsClient.GetAgentVersionAsync(julieAgentName, julieVersion.Version);
    Console.WriteLine($"[Foundry] Status do provisionamento: {julieVersion.Status} ({attempt}/60)");

    if (julieVersion.Status == AgentVersionStatus.Active) break;
    if (julieVersion.Status == AgentVersionStatus.Failed)
        throw new InvalidOperationException("O provisionamento do agente hospedado Julie falhou.");
}

if (julieVersion.Status != AgentVersionStatus.Active)
    throw new TimeoutException("Tempo esgotado aguardando a Julie ficar ativa.");

await agentsClient.PatchAgentAsync(julieAgentName, new PatchAgentOptions
{
    AgentEndpoint = new AgentEndpointConfiguration
    {
        VersionSelector = new([new FixedRatioVersionSelectionRule(julieVersion.Version, 100)]),
        ProtocolConfiguration = new() { Responses = new ResponsesProtocolConfiguration() }
    }
});
Console.WriteLine($"[Foundry] Endpoint da Julie roteado para a versão {julieVersion.Version}");

// =====================================================================
//  Dar acesso ao projeto à identidade do agente hospedado
//
//  Um agente hospedado é executado com a sua própria identidade do Entra,
//  que é recriada junto com o objeto agente, então o papel é reatribuído a
//  cada execução em vez de ser um passo manual pontual.
//  É necessário 'Foundry User': 'Foundry Agent Consumer' concede apenas
//  endpoints/interact e a Julie recebe 403 em agents/read ao procurar
//  SqlAgent e MarketingAgent. A atribuição deve ter como alvo o escopo do
//  projeto; o escopo da conta sozinho não foi suficiente.
// =====================================================================

const string foundryUserRoleId = "53ca6127-db72-4b80-b1b0-d745d6d5456d";

string? juliePrincipalId = null;
using (var julieIdentityJson = JsonDocument.Parse(agentsClient.GetAgent(julieAgentName).GetRawResponse().Content.ToString()))
{
    if (julieIdentityJson.RootElement.TryGetProperty("instance_identity", out var julieIdentity)
        && julieIdentity.ValueKind == JsonValueKind.Object
        && julieIdentity.TryGetProperty("principal_id", out var juliePrincipal))
    {
        juliePrincipalId = juliePrincipal.GetString();
    }
}

// O escopo ARM do projeto (para o RBAC da Julie) não pode mais ser derivado
// oportunisticamente da conexão do Bing (removida). É montado explicitamente
// a partir da assinatura/grupo de recursos configurados e do nome da
// conta/projeto, já embutidos em FoundryProjectEndpoint.
var subscriptionId = config["SubscriptionId"];
var resourceGroupName = config["ResourceGroupName"];

string? projectScope = null;
if (!string.IsNullOrWhiteSpace(subscriptionId) && !string.IsNullOrWhiteSpace(resourceGroupName)
    && !subscriptionId.StartsWith('<') && !resourceGroupName.StartsWith('<'))
{
    var foundryUri = new Uri(foundryEndpoint);
    var accountName = foundryUri.Host.Split('.')[0];
    var projectName = foundryUri.AbsolutePath.TrimEnd('/').Split('/')[^1];
    projectScope = $"/subscriptions/{subscriptionId}/resourceGroups/{resourceGroupName}"
                 + $"/providers/Microsoft.CognitiveServices/accounts/{accountName}/projects/{projectName}";
}

if (juliePrincipalId is null || projectScope is null)
{
    Console.WriteLine("[RBAC] Não foi possível resolver a identidade da Julie ou o escopo do projeto.");
    Console.WriteLine("[RBAC] Atribua manualmente o papel 'Foundry User' à Julie antes de conversar.");
}
else
{
    await AssignFoundryUserAsync(projectScope, juliePrincipalId);
}

async Task AssignFoundryUserAsync(string scope, string principalId)
{
    Console.WriteLine($"[RBAC] Concedendo 'Foundry User' à identidade da Julie {principalId}...");
    var manualCommand = $"az role assignment create --role \"Foundry User\" "
                      + $"--assignee-object-id {principalId} --assignee-principal-type ServicePrincipal "
                      + $"--scope \"{scope}\"";
    try
    {
        var subscriptionId = scope.Split('/')[2];
        var armToken = await new DefaultAzureCredential().GetTokenAsync(
            new TokenRequestContext(["https://management.azure.com/.default"]), default);

        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", armToken.Token);

        var payload = JsonSerializer.Serialize(new
        {
            properties = new
            {
                roleDefinitionId = $"/subscriptions/{subscriptionId}/providers/Microsoft.Authorization/roleDefinitions/{foundryUserRoleId}",
                principalId,
                principalType = "ServicePrincipal"
            }
        });

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var armResponse = await http.PutAsync(
            $"https://management.azure.com{scope}/providers/Microsoft.Authorization/roleAssignments/{Guid.NewGuid()}?api-version=2022-04-01",
            content);

        if (armResponse.IsSuccessStatusCode)
            Console.WriteLine("[RBAC] Papel atribuído. Pode levar cerca de um minuto para fazer efeito.");
        else if (armResponse.StatusCode == HttpStatusCode.Conflict)
            Console.WriteLine("[RBAC] A Julie já tinha o papel.");
        else
        {
            Console.WriteLine($"[RBAC] A atribuição falhou ({(int)armResponse.StatusCode}): {await armResponse.Content.ReadAsStringAsync()}");
            Console.WriteLine($"[RBAC] Execute manualmente: {manualCommand}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[RBAC] A atribuição falhou: {ex.Message}");
        Console.WriteLine($"[RBAC] Execute manualmente: {manualCommand}");
    }
}

Console.WriteLine();
Console.WriteLine("[Foundry] Todos os agentes estão prontos.");

// =====================================================================
//  FASE 2: Chat interativo com Julie
// =====================================================================

ProjectResponsesClient responseClient = projectClient.ProjectOpenAIClient
    .GetProjectResponsesClientForAgentEndpoint(julieAgentName);

Console.WriteLine();
Console.WriteLine("=== Chat com Julie (digite 'sair' para terminar) ===");
Console.WriteLine("Exemplo: 'Crie uma campanha para clientes que compraram bicicletas'");
Console.WriteLine();

while (true)
{
    Console.Write("Você: ");
    var input = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(input) ||
        input.Equals("sair", StringComparison.OrdinalIgnoreCase))
        break;

    Console.Write("Julie: ");
    try
    {
        ResponseResult response = responseClient.CreateResponse(input);

        Console.WriteLine();
        Console.WriteLine($"  [Status] {response.Status}");
        if (response.Error is not null)
            Console.WriteLine($"  [Error] {response.Error.Message}");

        var outputText = response.GetOutputText();
        if (!string.IsNullOrEmpty(outputText))
        {
            Console.WriteLine();
            Console.WriteLine(outputText);
        }
        else
        {
            Console.WriteLine();
            Console.WriteLine("[O agente não devolveu texto de saída]");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"\n[Error] {ex.Message}");
        if (ex.InnerException != null)
            Console.WriteLine($"  [Inner] {ex.InnerException.Message}");
    }

    Console.WriteLine();
}

Console.WriteLine("[Foundry] Chat finalizado.");
Console.WriteLine("[Foundry] Os agentes permanecem disponíveis no Microsoft Foundry.");
