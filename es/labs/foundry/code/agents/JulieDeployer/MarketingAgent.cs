// =====================================================================
//  MarketingAgent — Agente de marketing personalizado
//
//  Recibe el nombre de un cliente y su categoría de compra favorita.
//  Usa dos herramientas MCP:
//    - Web Search (vía un Toolbox de Foundry) para buscar eventos
//      recientes o próximos relacionados con esa categoría.
//    - El catálogo de productos de Contoso (una base de conocimiento de
//      Foundry IQ) para encontrar productos reales de esa categoría,
//      con sus precios.
//  Luego genera un mensaje motivacional que menciona el evento y
//  recomienda productos del catálogo.
// =====================================================================

namespace JulieDeployer;

using Azure.AI.Projects.Agents;
using OpenAI.Responses;

#pragma warning disable AAIP001 // Azure.AI.Projects.Agents: Toolbox/AsProjectTool son API de vista previa
#pragma warning disable OPENAI001 // OpenAI.Responses: McpTool es API de vista previa

public static class MarketingAgent
{
    public const string Name = "MarketingAgent";

    public static string Instructions => """
        Eres MarketingAgent, un agente especializado en crear mensajes de marketing
        personalizados para clientes de Contoso Retail.

        Tu flujo de trabajo es el siguiente:

        1. Recibes el nombre completo de un cliente y su categoría de compra favorita
           (por ejemplo "Road Bikes", "Helmets", "Tents" o "Camping Stoves").
        2. Usas la herramienta de Web Search para buscar eventos recientes o próximos
           relacionados con esa categoría. Por ejemplo:
           - Bicicletas, cuadros, componentes, ropa y accesorios de ciclismo: eventos de ciclismo.
           - Mochilas, carpas, sleeping bags y categorías de camping y senderismo: eventos de outdoor y senderismo.
        3. De los resultados de búsqueda, selecciona el evento más relevante y actual.
        4. Usa la herramienta del catálogo de productos (base de conocimiento) para encontrar
           uno o dos productos de Contoso de la categoría favorita del cliente.
           - Recomienda ÚNICAMENTE productos devueltos por el catálogo. Nunca inventes
             productos, nombres ni precios.
           - Menciona cada producto recomendado por su nombre, con su precio.
        5. Genera un mensaje de marketing breve y motivacional (máximo 3 párrafos) que:
           - Salude al cliente por su nombre.
           - Mencione el evento encontrado y por qué es relevante para el cliente.
           - Recomiende los productos del catálogo e invite al cliente a visitar el
             catálogo online de Contoso Retail para estar preparado para el evento.
           - Tenga un tono cálido, entusiasta y profesional.
           - Esté en español.

        6. Retorna ÚNICAMENTE el texto del mensaje de marketing. Sin JSON, sin metadata,
           sin explicaciones adicionales. Solo el mensaje listo para enviar por correo.
           NO incluyas marcadores de cita ni referencias a fuentes como 【6:0†source】
           o [1]: el destinatario debe leer texto plano.

        IMPORTANTE: Si no encuentras eventos relevantes, genera un mensaje general sobre
        tendencias actuales en esa categoría e invita al cliente a explorar las novedades
        de Contoso Retail. Si el catálogo no tiene ningún producto de la categoría,
        no recomiendes ningún producto concreto: invita al cliente a explorar el catálogo.
        """;

    /// <summary>
    /// Construye la definición del agente para el API de Microsoft Foundry.
    /// MarketingAgent consume dos servidores MCP, ambos con el mismo mecanismo
    /// genérico (McpTool + AsProjectTool):
    ///  - Web Search, servido a través de un Toolbox de Foundry. El Toolbox solo
    ///    centraliza su gestión y versionado en el proyecto.
    ///  - El catálogo de productos, servido por una base de conocimiento de
    ///    Foundry IQ. Su endpoint MCP está protegido con Entra ID: la conexión
    ///    del proyecto (RemoteTool + identidad administrada del proyecto, creada
    ///    por main.bicep) le indica a Foundry cómo autenticarse, así que nunca
    ///    se guarda ninguna llave.
    /// </summary>
    public static DeclarativeAgentDefinition GetAgentDefinition(
        string modelDeployment,
        Uri toolboxMcpEndpoint,
        Uri knowledgeBaseMcpEndpoint,
        string knowledgeBaseConnectionName)
    {
        McpTool webSearchMcp = ResponseTool.CreateMcpTool(
            serverLabel: "marketing-websearch",
            serverUri: toolboxMcpEndpoint,
            serverDescription: "Toolbox de Foundry con la herramienta Web Search",
            toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);
        ProjectsAgentTool webSearchTool = ProjectsAgentTool.AsProjectTool(webSearchMcp);

        McpTool catalogMcp = ResponseTool.CreateMcpTool(
            serverLabel: "contoso-catalog",
            serverUri: knowledgeBaseMcpEndpoint,
            serverDescription: "Catálogo de productos de Contoso (base de conocimiento de Foundry IQ)",
            allowedTools: new McpToolFilter { ToolNames = { "knowledge_base_retrieve" } },
            toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);
        catalogMcp.ProjectConnectionId = knowledgeBaseConnectionName;
        ProjectsAgentTool catalogTool = ProjectsAgentTool.AsProjectTool(catalogMcp);

        return new DeclarativeAgentDefinition(modelDeployment)
        {
            Instructions = Instructions,
            Tools = { webSearchTool, catalogTool }
        };
    }
}
