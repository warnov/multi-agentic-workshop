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

#pragma warning disable AAIP001 // Azure.AI.Projects.Agents: Toolbox es API de vista previa
#pragma warning disable OPENAI001 // API de vista previa de OpenAI

// =====================================================================
//  Julie - Agente Orquestador de Campañas de Marketing
//  (Microsoft Foundry - nueva experiencia)
//
//  Program.cs SOLO se encarga de:
//  1. Crear/verificar los agentes de prompt en Microsoft Foundry
//     (SqlAgent y MarketingAgent)
//  2. Desplegar Julie como agente hospedado a partir del código fuente
//     del proyecto JulieHosted
//  3. Abrir un chat interactivo con Julie
//
//  Toda la orquestación la hace Julie internamente, ya como código de
//  Agent Framework:
//    SqlAgent (tool) → genera T-SQL
//    SqlExecutor (OpenAPI tool) → ejecuta SQL contra la BD
//    MarketingAgent (tool) → genera mensajes personalizados
//    Julie → organiza el resultado como JSON de campaña
// =====================================================================

// --- Cargar configuración ---
var config = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .Build();

var foundryEndpoint = config["FoundryProjectEndpoint"]
    ?? throw new InvalidOperationException("Falta FoundryProjectEndpoint en appsettings.json");
var modelDeployment = config["ModelDeploymentName"]
    ?? throw new InvalidOperationException("Falta ModelDeploymentName en appsettings.json");

// URL base de la Function App con el ejecutor de consultas SQL.
// Se configura en appsettings.json cuando la función esté desplegada.
var functionAppBaseUrl = config["FunctionAppBaseUrl"];

// Foundry IQ (catálogo de productos): el servicio de búsqueda y la cuenta de storage vienen
// de main.bicep. Son obligatorios porque MarketingAgent siempre recomienda productos del catálogo.
var searchEndpoint = config["SearchEndpoint"]?.TrimEnd('/');
var storageAccountName = config["StorageAccountName"];
if (string.IsNullOrWhiteSpace(searchEndpoint) || searchEndpoint.Contains('<')
    || string.IsNullOrWhiteSpace(storageAccountName) || storageAccountName.Contains('<'))
{
    throw new InvalidOperationException(
        "Configura SearchEndpoint y StorageAccountName en appsettings.json (reemplaza <suffix>). " +
        "Si tu infraestructura se desplegó antes de agregar Foundry IQ, ejecuta deploy.ps1 de nuevo: crea el servicio de búsqueda.");
}

// --- Cargar estructura de la base de datos ---
var dbStructurePath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "db-structure.txt");
if (!File.Exists(dbStructurePath))
    dbStructurePath = Path.Combine(Directory.GetCurrentDirectory(), "db-structure.txt");
if (!File.Exists(dbStructurePath))
{
    throw new FileNotFoundException(
        "No se encontró el archivo db-structure.txt. " +
        "Asegúrate de que existe en la carpeta raíz del proyecto JulieDeployer.");
}
var dbStructure = File.ReadAllText(dbStructurePath);
Console.WriteLine($"[Config] Estructura de BD cargada ({dbStructure.Length} caracteres)");

// --- (Opcional) Descargar spec OpenAPI de la Function App ---
JsonElement? openApiSpecJson = null;

if (!string.IsNullOrEmpty(functionAppBaseUrl) && !functionAppBaseUrl.StartsWith("<"))
{
    Console.WriteLine("[OpenAPI] Descargando especificación desde la Function App...");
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
            Console.WriteLine($"[OpenAPI] Especificación descargada ({openApiSpec.Length} bytes)");
            break;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[OpenAPI] Intento {attempt}/{maxAttempts} falló: {ex.Message}");
            if (attempt < maxAttempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                continue;
            }

            Console.WriteLine("[OpenAPI] Julie se creará sin herramienta OpenAPI.");
        }
    }
}
else
{
    Console.WriteLine("[Config] FunctionAppBaseUrl no configurada.");
    Console.WriteLine("  → Julie se creará sin herramienta OpenAPI (ejecución SQL pendiente).");
    Console.WriteLine("  → Configura FunctionAppBaseUrl en appsettings.json cuando la Function App esté desplegada.");
}

// --- Cliente del proyecto Foundry ---
AIProjectClient projectClient = new(
    endpoint: new Uri(foundryEndpoint),
    tokenProvider: new DefaultAzureCredential());

// =====================================================================
//  FASE 1: Crear/verificar los agentes en Microsoft Foundry
// =====================================================================

Console.WriteLine();
Console.WriteLine("========================================");
Console.WriteLine(" Julie - Orquestador de Campañas");
Console.WriteLine("========================================");
Console.WriteLine();

// --- Helper para crear o reutilizar un agente (definición tipada) ---
var agentsClient = projectClient.AgentAdministrationClient;

// Un agente existente se borra y se recrea en lugar de versionarse, para que
// siempre se aprovisione bajo el modelo de objetos actual con su propia identidad.
async Task EnsureAgent(string agentName, ProjectsAgentDefinition agentDefinition)
{
    Console.WriteLine($"[Foundry] Buscando agente '{agentName}'...");
    try
    {
        var existing = agentsClient.GetAgent(agentName);
        Console.WriteLine($"[Foundry] Agente '{agentName}' encontrado");
        Console.Write($"[Foundry] ¿Borrar '{agentName}' y recrearlo desde cero? (s/N): ");
        var answer = Console.ReadLine()?.Trim();
        var shouldRecreate = string.Equals(answer, "s", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(answer, "si", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(answer, "sí", StringComparison.OrdinalIgnoreCase);

        if (!shouldRecreate)
        {
            Console.WriteLine($"[Foundry] Se conserva '{agentName}' existente.");
            return;
        }

        agentsClient.DeleteAgent(agentName);
        Console.WriteLine($"[Foundry] Agente '{agentName}' borrado.");
    }
    catch (ClientResultException ex) when (ex.Status == 404)
    {
        Console.WriteLine($"[Foundry] Agente '{agentName}' no encontrado. Se creará uno nuevo.");
    }

    ProjectsAgentVersion created = await agentsClient.CreateAgentVersionAsync(
        agentName,
        new ProjectsAgentVersionCreationOptions(agentDefinition));

    Console.WriteLine($"[Foundry] Agente '{agentName}' creado (v{created.Version})");

    // instance_identity no es nulo en los agentes con identidad propia de
    // Entra, que es lo que sincroniza Agent 365.
    using var agentJson = JsonDocument.Parse(agentsClient.GetAgent(agentName).GetRawResponse().Content.ToString());
    var hasIdentity = agentJson.RootElement.TryGetProperty("instance_identity", out var identity)
                      && identity.ValueKind != JsonValueKind.Null;
    Console.WriteLine(hasIdentity
        ? $"[Foundry] {agentName} instance_identity: {identity}"
        : $"[Foundry] {agentName} instance_identity: null/ausente -> el agente no tiene identidad propia, NO se sincronizará con Agent 365.");
}


// --- Asegurar que existe el Toolbox de Web Search que usa MarketingAgent ---
// Crear una versión de Toolbox es una llamada de data-plane (SDK), igual que
// crear un agente: no requiere ningún recurso ARM ni conexión con clave.
const string marketingToolboxName = "marketing-websearch-toolbox";
var toolboxesClient = agentsClient.GetAgentToolboxes();

Console.WriteLine($"[Foundry] Buscando toolbox '{marketingToolboxName}'...");
try
{
    toolboxesClient.Get(marketingToolboxName);
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' ya existe, se reutiliza.");
}
catch (ClientResultException ex) when (ex.Status == 404)
{
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' no encontrado. Se creará.");
    await toolboxesClient.CreateVersionAsync(
        marketingToolboxName,
        tools: new List<ToolboxTool> { new WebSearchToolboxTool() },
        description: "Web Search para MarketingAgent");
    Console.WriteLine($"[Foundry] Toolbox '{marketingToolboxName}' creado.");
}

// Endpoint "consumer": siempre sirve la default_version, así que promover una
// versión nueva del toolbox no requiere tocar ni recompilar MarketingAgent.
var marketingToolboxEndpoint = new Uri($"{foundryEndpoint}/toolboxes/{marketingToolboxName}/mcp?api-version=v1");

// =====================================================================
//  Foundry IQ: la base de conocimiento del catálogo de productos que usa MarketingAgent
//
//  Foundry IQ (Azure AI Search) aloja el catálogo. Igual que el Toolbox, su
//  knowledge source y su knowledge base son objetos del plano de datos, creados aquí
//  con llamadas idempotentes. main.bicep aporta el servicio, el container, el
//  deployment de embeddings, los roles y la conexión del proyecto.
// =====================================================================

const string knowledgeSourceName = "contoso-catalog-ks";
const string knowledgeBaseName = "contoso-catalog-kb";                // mismo nombre que en main.bicep
const string knowledgeBaseConnectionName = "foundryiq-kb-connection"; // mismo nombre que en main.bicep
const string knowledgeContainerName = "knowledge";                    // mismo nombre que en main.bicep
const string catalogBlobName = "product-catalog.md";
const string embeddingDeploymentName = "embedding-deployment";
const string embeddingModelName = "text-embedding-3-small";
const string searchApiVersion = "2026-10-01"; // contrato disponible de forma general (GA)
const string searchScope = "https://search.azure.com/.default";

var iqSubscriptionId = config["SubscriptionId"];
var iqResourceGroup = config["ResourceGroupName"];
if (string.IsNullOrWhiteSpace(iqSubscriptionId) || iqSubscriptionId.StartsWith('<')
    || string.IsNullOrWhiteSpace(iqResourceGroup) || iqResourceGroup.StartsWith('<'))
{
    throw new InvalidOperationException("Configura SubscriptionId y ResourceGroupName en appsettings.json: Foundry IQ los necesita para llegar a la cuenta de storage.");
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
        ? " Tu usuario necesita 'Search Service Contributor', 'Search Index Data Contributor' y 'Storage Blob Data Contributor' sobre el grupo de recursos. " +
          "Ejecuta assign-role.sh (carpeta setup) y espera ~1 minuto, o: az role assignment create --assignee <tu-usuario> " +
          $"--role \"<rol>\" --scope /subscriptions/{iqSubscriptionId}/resourceGroups/{iqResourceGroup}"
        : "";
    throw new InvalidOperationException($"[Foundry IQ] No se pudo {action} ({(int)response.StatusCode}): {body}{hint}");
}

StringContent IqJson(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

async Task EnsureKnowledgeBaseAsync()
{
    // 1) Subir el catálogo al container que creó main.bicep.
    var catalogPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "product-catalog.md");
    if (!File.Exists(catalogPath))
        catalogPath = Path.Combine(Directory.GetCurrentDirectory(), "product-catalog.md");
    if (!File.Exists(catalogPath))
        throw new FileNotFoundException("No se encontró el archivo product-catalog.md. Asegúrate de que existe en la carpeta raíz del proyecto JulieDeployer.");

    var catalogBytes = await File.ReadAllBytesAsync(catalogPath);
    Console.WriteLine($"[Foundry IQ] Subiendo '{catalogBlobName}' ({catalogBytes.Length} bytes) a {storageAccountName}/{knowledgeContainerName}...");
    var blobContent = new ByteArrayContent(catalogBytes);
    blobContent.Headers.ContentType = new("text/markdown");
    using (var blobResponse = await IqSendAsync(
        HttpMethod.Put,
        $"https://{storageAccountName}.blob.core.windows.net/{knowledgeContainerName}/{catalogBlobName}",
        "https://storage.azure.com/.default",
        blobContent,
        ("x-ms-version", "2023-11-03"), ("x-ms-blob-type", "BlockBlob")))
    {
        await IqEnsureSuccessAsync(blobResponse, "subir el catálogo");
    }

    // 2) Knowledge source: apunta al container. Foundry IQ genera el data source,
    //    el skillset (chunking + embeddings), el índice y el indexer. El servicio de búsqueda lee los
    //    blobs con su propia identidad administrada (connection string 'ResourceId=': sin llaves).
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

    Console.WriteLine($"[Foundry IQ] Creando/actualizando la knowledge source '{knowledgeSourceName}'...");
    string indexerName, indexName;
    using (var sourceResponse = await IqSendAsync(
        HttpMethod.Put,
        $"{searchEndpoint}/knowledgesources/{knowledgeSourceName}?api-version={searchApiVersion}",
        searchScope,
        IqJson(sourceDefinition),
        ("Prefer", "return=representation")))
    {
        await IqEnsureSuccessAsync(sourceResponse, "crear la knowledge source");
        using var sourceJson = JsonDocument.Parse(await sourceResponse.Content.ReadAsStringAsync());
        var created = sourceJson.RootElement.GetProperty("azureBlobParameters").GetProperty("createdResources");
        indexerName = created.GetProperty("indexer").GetString()!;
        indexName = created.GetProperty("index").GetString()!;
    }

    // 3) Indexar el catálogo. Una knowledge source nueva arranca su indexer sola, pero también se
    //    pide una ejecución para que un catálogo editado entre ejecuciones siempre se tome
    //    (un 409 solo significa que ya hay una ejecución en curso).
    var requestedAt = DateTimeOffset.UtcNow.AddSeconds(-5);
    using (var runResponse = await IqSendAsync(
        HttpMethod.Post,
        $"{searchEndpoint}/indexers('{indexerName}')/search.run?api-version={searchApiVersion}",
        searchScope,
        new StringContent("")))
    {
        if (runResponse.StatusCode != HttpStatusCode.Conflict)
            await IqEnsureSuccessAsync(runResponse, "ejecutar el indexer");
    }

    Console.WriteLine("[Foundry IQ] Indexando el catálogo (chunking + embeddings)...");
    var indexed = false;
    for (var attempt = 1; attempt <= 60 && !indexed; attempt++)
    {
        await Task.Delay(TimeSpan.FromSeconds(5));
        using var statusResponse = await IqSendAsync(
            HttpMethod.Get,
            $"{searchEndpoint}/indexers('{indexerName}')/search.status?api-version={searchApiVersion}",
            searchScope);
        await IqEnsureSuccessAsync(statusResponse, "leer el estado del indexer");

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
            var errorMessage = lastResult.TryGetProperty("errorMessage", out var message) ? message.GetString() : "sin detalles";
            throw new InvalidOperationException($"[Foundry IQ] El indexer terminó con estado '{state}': {errorMessage}");
        }

        indexed = true;
    }

    if (!indexed)
        throw new TimeoutException("[Foundry IQ] Se agotó el tiempo esperando a que el indexer terminara.");

    using (var countResponse = await IqSendAsync(
        HttpMethod.Get,
        $"{searchEndpoint}/indexes('{indexName}')/docs/$count?api-version={searchApiVersion}",
        searchScope))
    {
        await IqEnsureSuccessAsync(countResponse, "contar los chunks indexados");
        Console.WriteLine($"[Foundry IQ] Catálogo indexado: {(await countResponse.Content.ReadAsStringAsync()).Trim()} chunks.");
    }

    // 4) Knowledge base: lo que consulta el agente. El reasoning effort 'minimal' no necesita
    //    un modelo de chat (el modelo del propio agente ya planifica las consultas) y devuelve
    //    los pasajes del catálogo que coinciden, con sus referencias.
    var baseDefinition = new
    {
        name = knowledgeBaseName,
        description = "Contoso Retail product catalog with product names, prices and descriptions: "
                    + "bikes, frames, components, cycling clothing and accessories, camping and hiking gear.",
        knowledgeSources = new[] { new { name = knowledgeSourceName } },
        retrievalReasoningEffort = new { kind = "minimal" },
        outputMode = "extractiveData"
    };

    Console.WriteLine($"[Foundry IQ] Creando/actualizando la knowledge base '{knowledgeBaseName}'...");
    using var baseResponse = await IqSendAsync(
        HttpMethod.Put,
        $"{searchEndpoint}/knowledgebases/{knowledgeBaseName}?api-version={searchApiVersion}",
        searchScope,
        IqJson(baseDefinition));
    await IqEnsureSuccessAsync(baseResponse, "crear la knowledge base");
    Console.WriteLine($"[Foundry IQ] La knowledge base '{knowledgeBaseName}' está lista.");
}

await EnsureKnowledgeBaseAsync();

// Endpoint MCP de la base de conocimiento. Los agentes llegan a él a través de la conexión
// del proyecto creada por main.bicep (RemoteTool + identidad administrada del proyecto).
var knowledgeBaseMcpEndpoint = new Uri($"{searchEndpoint}/knowledgebases/{knowledgeBaseName}/mcp?api-version={searchApiVersion}");

// Crear los dos sub-agentes de prompt que Julie orquesta
await EnsureAgent(SqlAgent.Name, SqlAgent.GetAgentDefinition(modelDeployment, dbStructure, openApiSpecJson));
await EnsureAgent(MarketingAgent.Name, MarketingAgent.GetAgentDefinition(
    modelDeployment, marketingToolboxEndpoint, knowledgeBaseMcpEndpoint, knowledgeBaseConnectionName));

// =====================================================================
//  Julie: agente hospedado desplegado desde el código fuente
// =====================================================================

const string julieAgentName = "Julie";

// Foundry compila el código subido de forma remota, así que en local no hacen
// falta ni Docker ni un Container Registry.
var hostedSourcePath = Path.GetFullPath(
    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "JulieHosted"));

if (!Directory.Exists(hostedSourcePath))
    throw new DirectoryNotFoundException($"No se encontró el código del agente hospedado en {hostedSourcePath}");

Console.WriteLine($"[Foundry] Subiendo el código del agente hospedado Julie desde {hostedSourcePath}...");

// El SDK sube la carpeta tal cual y la compilación remota falla con los
// artefactos de compilación locales, así que se borran bin/ y obj/ antes.
foreach (var stale in new[] { "bin", "obj" })
{
    var staleDir = Path.Combine(hostedSourcePath, stale);
    if (Directory.Exists(staleDir))
    {
        Directory.Delete(staleDir, recursive: true);
        Console.WriteLine($"[Foundry] Eliminada la salida de compilación local '{stale}' antes de subir.");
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
// auto permite a Julie caer a clientes de demostración claramente marcados cuando falta Fabric SQL.
julieDefinition.EnvironmentVariables.Add("JULIE_DATA_MODE", config["JulieDataMode"] ?? "auto");

async Task<ProjectsAgentVersion> CreateJulieVersionAsync() =>
    await agentsClient.CreateAgentVersionFromCodeAsync(
        agentName: julieAgentName,
        filePath: hostedSourcePath,
        metadata: new AgentVersionFromCodeMetadata(julieDefinition));

// Ofrece borrar a Julie para crearla de nuevo desde cero.
bool JulieDeletedToRetry()
{
    string currentJson;
    try { currentJson = agentsClient.GetAgent(julieAgentName).GetRawResponse().Content.ToString(); }
    catch (ClientResultException ex) when (ex.Status == 404)
    {
        Console.WriteLine("[Foundry] 'Julie' todavía no existe, así que el conflicto está en el proyecto, no en el registro de su agente.");
        Console.WriteLine("[Foundry] Comprueba en el portal de Azure que el proyecto tiene una identidad asignada por el sistema (Identidad), espera unos minutos y ejecuta el deployer de nuevo.");
        Console.WriteLine("[Foundry] Si sigue fallando, contacta con soporte e incluye el ID de la solicitud indicado arriba.");
        return false;
    }

    Console.WriteLine("[Foundry] Agente 'Julie' actual:");
    Console.WriteLine(currentJson.Length > 1500 ? currentJson[..1500] + "..." : currentJson);
    Console.Write($"[Foundry] ¿Borrar '{julieAgentName}' y crearla de nuevo desde cero? (s/N): ");
    var answer = Console.ReadLine()?.Trim();
    if (!string.Equals(answer, "s", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(answer, "si", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(answer, "sí", StringComparison.OrdinalIgnoreCase))
        return false;

    agentsClient.DeleteAgent(julieAgentName, force: true);
    Console.WriteLine($"[Foundry] Agente '{julieAgentName}' borrado.");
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
    // El servicio rechaza la versión con "The project workspace identity changed during
    // version creation" y esperar no lo resuelve, así que se ofrece recrear a Julie.
    var requestId = System.Text.RegularExpressions.Regex.Match(ex.Message, "Request ID: ([0-9a-f]+)").Groups[1].Value;
    Console.WriteLine($"[Foundry] El servicio rechazó la nueva versión (409, solicitud {requestId}): la identidad del workspace del proyecto cambió durante la creación de la versión.");
    if (!JulieDeletedToRetry()) throw;
    julieVersion = await CreateJulieVersionAsync();
}

Console.WriteLine($"[Foundry] Versión {julieVersion.Version} de Julie creada. Esperando el aprovisionamiento...");

for (var attempt = 1; attempt <= 60; attempt++)
{
    await Task.Delay(TimeSpan.FromSeconds(10));
    julieVersion = await agentsClient.GetAgentVersionAsync(julieAgentName, julieVersion.Version);
    Console.WriteLine($"[Foundry] Estado del aprovisionamiento: {julieVersion.Status} ({attempt}/60)");

    if (julieVersion.Status == AgentVersionStatus.Active) break;
    if (julieVersion.Status == AgentVersionStatus.Failed)
        throw new InvalidOperationException("Falló el aprovisionamiento del agente hospedado Julie.");
}

if (julieVersion.Status != AgentVersionStatus.Active)
    throw new TimeoutException("Se agotó el tiempo esperando a que Julie estuviera activa.");

await agentsClient.PatchAgentAsync(julieAgentName, new PatchAgentOptions
{
    AgentEndpoint = new AgentEndpointConfiguration
    {
        VersionSelector = new([new FixedRatioVersionSelectionRule(julieVersion.Version, 100)]),
        ProtocolConfiguration = new() { Responses = new ResponsesProtocolConfiguration() }
    }
});
Console.WriteLine($"[Foundry] Endpoint de Julie enrutado a la versión {julieVersion.Version}");

// =====================================================================
//  Dar acceso al proyecto a la identidad del agente hospedado
//
//  Un agente hospedado se ejecuta con su propia identidad de Entra, que se
//  recrea junto con el objeto agente, así que el rol se vuelve a asignar en
//  cada ejecución en lugar de ser un paso manual puntual.
//  Hace falta 'Foundry User': 'Foundry Agent Consumer' solo concede
//  endpoints/interact y Julie recibe 403 en agents/read al buscar SqlAgent y
//  MarketingAgent. La asignación debe apuntar al ámbito del proyecto; con el
//  ámbito de la cuenta no fue suficiente.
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

// El ámbito ARM del proyecto (para el RBAC de Julie) ya no se puede derivar
// oportunistamente de la conexión Bing (eliminada). Se arma explícitamente a
// partir de la suscripción/grupo de recursos configurados y del nombre de
// cuenta/proyecto, que ya vienen embebidos en FoundryProjectEndpoint.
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
    Console.WriteLine("[RBAC] No se pudo resolver la identidad de Julie o el ámbito del proyecto.");
    Console.WriteLine("[RBAC] Asigna manualmente el rol 'Foundry User' a Julie antes de chatear.");
}
else
{
    await AssignFoundryUserAsync(projectScope, juliePrincipalId);
}

async Task AssignFoundryUserAsync(string scope, string principalId)
{
    Console.WriteLine($"[RBAC] Concediendo 'Foundry User' a la identidad de Julie {principalId}...");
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
            Console.WriteLine("[RBAC] Rol asignado. Puede tardar aproximadamente un minuto en hacerse efectivo.");
        else if (armResponse.StatusCode == HttpStatusCode.Conflict)
            Console.WriteLine("[RBAC] Julie ya tenía el rol.");
        else
        {
            Console.WriteLine($"[RBAC] Falló la asignación ({(int)armResponse.StatusCode}): {await armResponse.Content.ReadAsStringAsync()}");
            Console.WriteLine($"[RBAC] Ejecútalo manualmente: {manualCommand}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[RBAC] Falló la asignación: {ex.Message}");
        Console.WriteLine($"[RBAC] Ejecútalo manualmente: {manualCommand}");
    }
}

Console.WriteLine();
Console.WriteLine("[Foundry] Todos los agentes están listos.");

// =====================================================================
//  FASE 2: Chat interactivo con Julie
// =====================================================================

ProjectResponsesClient responseClient = projectClient.ProjectOpenAIClient
    .GetProjectResponsesClientForAgentEndpoint(julieAgentName);

Console.WriteLine();
Console.WriteLine("=== Chat con Julie (escribe 'salir' para terminar) ===");
Console.WriteLine("Ejemplo: 'Crea una campaña para clientes que hayan comprado bicicletas'");
Console.WriteLine();

while (true)
{
    Console.Write("Tú: ");
    var input = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(input) ||
        input.Equals("salir", StringComparison.OrdinalIgnoreCase))
        break;

    Console.Write("Julie: ");
    try
    {
        ResponseResult response = responseClient.CreateResponse(input);

        Console.WriteLine();
        Console.WriteLine($"  [Estado] {response.Status}");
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
            Console.WriteLine("[El agente no devolvió texto de salida]");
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
Console.WriteLine("[Foundry] Los agentes permanecen disponibles en Microsoft Foundry.");
