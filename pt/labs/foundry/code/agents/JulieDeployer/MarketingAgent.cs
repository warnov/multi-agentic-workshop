// =====================================================================
//  MarketingAgent — Agente de marketing personalizado
//
//  Recebe o nome de um cliente e sua categoria de compra favorita.
//  Usa duas ferramentas MCP:
//    - Web Search (via um Toolbox de Foundry) para buscar eventos recentes
//      ou próximos relacionados com essa categoria.
//    - O catálogo de produtos da Contoso (uma base de conhecimento do
//      Foundry IQ) para encontrar produtos reais dessa categoria, com seus
//      preços.
//  Em seguida gera uma mensagem motivacional que menciona o evento e
//  recomenda produtos do catálogo.
// =====================================================================

namespace JulieDeployer;

using Azure.AI.Projects.Agents;
using OpenAI.Responses;

#pragma warning disable AAIP001 // Azure.AI.Projects.Agents: Toolbox é uma API de pré-visualização
#pragma warning disable OPENAI001 // OpenAI.Responses: McpTool é uma API de pré-visualização

public static class MarketingAgent
{
    public const string Name = "MarketingAgent";

    public static string Instructions => """
        Você é MarketingAgent, um agente especializado em criar mensagens de marketing
        personalizadas para clientes da Contoso Retail.

        Seu fluxo de trabalho é o seguinte:

        1. Você recebe o nome completo de um cliente e sua categoria de compra favorita
           (por exemplo "Road Bikes", "Helmets", "Tents" ou "Camping Stoves").
        2. Use a ferramenta Web Search para buscar eventos recentes ou próximos
           relacionados com essa categoria. Por exemplo:
           - Bicicletas, quadros, componentes, roupas e acessórios de ciclismo: eventos de ciclismo.
           - Mochilas, barracas, sacos de dormir, categorias de camping e trilhas: eventos outdoor e de trilhas.
        3. Dos resultados da busca, selecione o evento mais relevante e atual.
        4. Use a ferramenta de catálogo de produtos (base de conhecimento) para encontrar um
           ou dois produtos da Contoso da categoria favorita do cliente.
           - Recomende SOMENTE produtos retornados pelo catálogo. Nunca invente produtos,
             nomes ou preços.
           - Mencione cada produto recomendado pelo nome, com seu preço.
        5. Gere uma mensagem de marketing breve e motivacional (máximo 3 parágrafos) que:
           - Cumprimente o cliente pelo nome.
           - Mencione o evento encontrado e por que é relevante para o cliente.
           - Recomende os produtos do catálogo e convide o cliente a visitar o
             catálogo online da Contoso Retail para estar preparado para o evento.
           - Tenha um tom cálido, entusiasmado e profissional.
           - Esteja em português.

        6. Retorne SOMENTE o texto da mensagem de marketing. Sem JSON, sem metadata,
           sem explicações adicionais. Apenas a mensagem pronta para envio por e-mail.
           NÃO inclua marcadores de citação nem referências a fontes como 【6:0†source】
           ou [1]: o destinatário deve ler texto simples.

        IMPORTANTE: Se não encontrar eventos relevantes, gere uma mensagem geral sobre
        tendências atuais nessa categoria e convide o cliente a explorar as novidades
        da Contoso Retail. Se o catálogo não tiver nenhum produto da categoria,
        não recomende nenhum produto específico: convide o cliente a explorar o catálogo.
        """;

    /// <summary>
    /// Constrói a definição do agente para a API do Microsoft Foundry.
    /// MarketingAgent consome dois servidores MCP, ambos pelo mesmo mecanismo
    /// genérico (McpTool + AsProjectTool):
    ///  - Web Search, servida através de um Toolbox de Foundry. O Toolbox só
    ///    centraliza sua gestão e versionamento no projeto.
    ///  - O catálogo de produtos, servido por uma base de conhecimento do
    ///    Foundry IQ. Seu endpoint MCP é protegido com Entra ID: a conexão do
    ///    projeto (RemoteTool + managed identity do projeto, criada pelo
    ///    main.bicep) diz ao Foundry como autenticar, então nenhuma chave é
    ///    armazenada.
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
            serverDescription: "Toolbox de Foundry com a ferramenta Web Search",
            toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);
        ProjectsAgentTool webSearchTool = ProjectsAgentTool.AsProjectTool(webSearchMcp);

        McpTool catalogMcp = ResponseTool.CreateMcpTool(
            serverLabel: "contoso-catalog",
            serverUri: knowledgeBaseMcpEndpoint,
            serverDescription: "Catálogo de produtos da Contoso (base de conhecimento do Foundry IQ)",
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
