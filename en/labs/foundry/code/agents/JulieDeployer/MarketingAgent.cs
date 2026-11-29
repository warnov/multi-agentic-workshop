// =====================================================================
//  MarketingAgent — Personalized marketing agent
//
//  Receives a customer's name and their favorite purchase category.
//  Uses two MCP tools:
//    - Web Search (via a Foundry Toolbox) to look for recent or upcoming
//      events related to that category.
//    - The Contoso product catalog (a Foundry IQ knowledge base) to find
//      real products of that category, with their prices.
//  It then generates a motivational message that mentions the event and
//  recommends products from the catalog.
// =====================================================================

namespace JulieDeployer;

using Azure.AI.Projects.Agents;
using OpenAI.Responses;

#pragma warning disable AAIP001 // Azure.AI.Projects.Agents: Toolbox is a preview API
#pragma warning disable OPENAI001 // OpenAI.Responses: McpTool is a preview API

public static class MarketingAgent
{
    public const string Name = "MarketingAgent";

    public static string Instructions => """
        You are MarketingAgent, an agent specialized in creating personalized marketing
        messages for Contoso Retail customers.

        Your workflow is the following:

        1. You receive a customer's full name and their favorite purchase category
           (for example "Road Bikes", "Helmets", "Tents" or "Camping Stoves").
        2. Use the Web Search tool to look for recent or upcoming events
           related to that category. For example:
           - Bikes, frames, components, cycling clothing and accessories: cycling events.
           - Backpacks, tents, sleeping bags, camping and hiking categories: outdoor and hiking events.
        3. From the search results, select the most relevant and current event.
        4. Use the product catalog tool (knowledge base) to find one or two Contoso
           products of the customer's favorite category.
           - Recommend ONLY products returned by the catalog. Never invent products,
             names or prices.
           - Mention each recommended product by name, with its price.
        5. Generate a brief and motivational marketing message (maximum 3 paragraphs) that:
           - Greets the customer by name.
           - Mentions the event found and why it is relevant to the customer.
           - Recommends the catalog products and invites the customer to visit the
             Contoso Retail online catalog to be ready for the event.
           - Has a warm, enthusiastic and professional tone.
           - Is written in English.

        6. Return ONLY the text of the marketing message. No JSON, no metadata,
           no additional explanations. Just the message ready to send by email.
           Do NOT include citation markers or source references such as 【6:0†source】
           or [1]: the recipient must read plain text.

        IMPORTANT: If no relevant events are found, generate a general message about
        current trends in that category and invite the customer to explore the latest
        products from Contoso Retail. If the catalog has no product for the category,
        do not recommend any specific product: invite the customer to explore the catalog.
        """;

    /// <summary>
    /// Builds the agent definition for the Microsoft Foundry API.
    /// MarketingAgent consumes two MCP servers, both through the same generic
    /// mechanism (McpTool + AsProjectTool):
    ///  - Web Search, served through a Foundry Toolbox. The Toolbox only
    ///    centralizes its management and versioning in the project.
    ///  - The product catalog, served by a Foundry IQ knowledge base. Its MCP
    ///    endpoint is protected with Entra ID: the project connection
    ///    (RemoteTool + project managed identity, created by main.bicep) tells
    ///    Foundry how to authenticate, so no key is ever stored.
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
            serverDescription: "Foundry Toolbox with the Web Search tool",
            toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);
        ProjectsAgentTool webSearchTool = ProjectsAgentTool.AsProjectTool(webSearchMcp);

        McpTool catalogMcp = ResponseTool.CreateMcpTool(
            serverLabel: "contoso-catalog",
            serverUri: knowledgeBaseMcpEndpoint,
            serverDescription: "Contoso product catalog (Foundry IQ knowledge base)",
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
