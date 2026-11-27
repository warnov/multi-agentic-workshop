# Lab 4: Julie, the Campaign Orchestrator (hosted agent)

## Table of contents

- [Lab 4: Julie, the Campaign Orchestrator (hosted agent)](#lab-4-julie-the-campaign-orchestrator-hosted-agent)
	- [Table of contents](#table-of-contents)
	- [Introduction](#introduction)
  - [Advanced Foundry Agents Concepts](#advanced-foundry-agents-concepts)
    - [Workflow Agents](#workflow-agents)
    - [Hosted Agents](#hosted-agents)
    - [Toolbox-Based Tools (MCP)](#toolbox-based-tools-mcp)
    - [Knowledge Bases (Foundry IQ)](#knowledge-bases-foundry-iq)
    - [Implemented use case: personalized retail campaigns](#implemented-use-case-personalized-retail-campaigns)
	- [Setup continuity](#setup-continuity)
	- [Quick checklist](#quick-checklist)
		- [1) Verify SQL connection values](#1-verify-sql-connection-values)
		- [2) Alternative if you are not following the full lab sequence](#2-alternative-if-you-are-not-following-the-full-lab-sequence)
		- [3) Behavior when Fabric values are not provided](#3-behavior-when-fabric-values-are-not-provided)
	- [Manual configuration of permissions in Fabric (required for Lab 4)](#manual-configuration-of-permissions-in-fabric-required-for-lab-4)
		- [Part A — Workspace access](#part-a--workspace-access)
		- [Part B — SQL user and database permissions](#part-b--sql-user-and-database-permissions)
		- [Recommended validation](#recommended-validation)
	- [Julie project architecture (detailed)](#julie-project-architecture-detailed)
	- [What kind of agent is Julie now?](#what-kind-of-agent-is-julie-now)
	- [How the orchestration is implemented](#how-the-orchestration-is-implemented)
		- [The graph](#the-graph)
		- [Data modes: working without Fabric](#data-modes-working-without-fabric)
		- [The loop: one message per customer](#the-loop-one-message-per-customer)
		- [Seeing the graph](#seeing-the-graph)
	- [Definition of specialized agents](#definition-of-specialized-agents)
		- [SqlAgent](#sqlagent)
		- [MarketingAgent](#marketingagent)
		- [Julie (hosted)](#julie-hosted)
	- [Toolbox, Web Search, and MCP: how MarketingAgent searches](#toolbox-web-search-and-mcp-how-marketingagent-searches)
		- [What is a Toolbox in Microsoft Foundry?](#what-is-a-toolbox-in-microsoft-foundry)
		- [Web Search: the engine behind the Toolbox](#web-search-the-engine-behind-the-toolbox)
		- [MCP: the protocol that connects the agent with the Toolbox](#mcp-the-protocol-that-connects-the-agent-with-the-toolbox)
		- [From theory to our case: how we wired it into MarketingAgent](#from-theory-to-our-case-how-we-wired-it-into-marketingagent)
	- [Foundry IQ: how MarketingAgent knows the product catalog](#foundry-iq-how-marketingagent-knows-the-product-catalog)
		- [What is Foundry IQ?](#what-is-foundry-iq)
		- [Why MarketingAgent needs it](#why-marketingagent-needs-it)
		- [The pieces and who creates each one](#the-pieces-and-who-creates-each-one)
		- [How the agent reaches the knowledge base](#how-the-agent-reaches-the-knowledge-base)
		- [Cost and pricing tier](#cost-and-pricing-tier)
	- [What does Program.cs do exactly?](#what-does-programcs-do-exactly)
	- [Identity and permissions of the hosted agent](#identity-and-permissions-of-the-hosted-agent)
	- [Lab steps](#lab-steps)
		- [Step 1: Configure appsettings.json](#step-1-configure-appsettingsjson)
		- [Step 2: Ensure Fabric permissions are configured](#step-2-ensure-fabric-permissions-are-configured)
		- [Step 3: Make sure the Foundry IQ prerequisites exist](#step-3-make-sure-the-foundry-iq-prerequisites-exist)
		- [Step 4: Deploy and run Julie](#step-4-deploy-and-run-julie)
		- [Step 5: Verify the role assignment](#step-5-verify-the-role-assignment)
		- [Step 6: Explore the knowledge base](#step-6-explore-the-knowledge-base)
		- [Step 7: Test the end-to-end flow](#step-7-test-the-end-to-end-flow)
		- [Lab validation](#lab-validation)
	- [Troubleshooting](#troubleshooting)
	- [Challenges](#challenges)
		- [Challenge 1: Improve the MarketingAgent prompt for current campaigns](#challenge-1-improve-the-marketingagent-prompt-for-current-campaigns)
		- [Challenge 2: Create a no-code agent with Code Interpreter](#challenge-2-create-a-no-code-agent-with-code-interpreter)

---

## Introduction

In this lab you will build and validate Julie, the marketing campaign orchestrator, as a **hosted agent** in Microsoft Foundry, written with the **Microsoft Agent Framework**.

Julie receives a natural language description of a customer segment and returns an e-mail campaign in JSON. She does it as a **deterministic workflow**: an explicit graph of two nodes, each wrapping one prompt agent, with `MarketingAgent` called once per customer so every recipient gets a message about the category they actually buy.

- `query-customers` — asks `SqlAgent` for the segment (T-SQL executed through the OpenAPI tool `SqlExecutor`), and falls back to clearly marked demo customers when Fabric SQL is not configured.
- `write-campaign` — loops over those customers, asks `MarketingAgent` for one message each, and assembles the final JSON.

> ✅ The lab runs end to end **even without Fabric**, using demo data that is always flagged as such. See [Data modes](#data-modes-working-without-fabric).

You will progressively configure the environment, verify permissions and SQL connectivity, deploy Julie's source code to Foundry, and run the end-to-end flow to obtain the final campaign output in JSON format.

## Advanced Foundry Agents Concepts

This lab enriches the Contoso Retail scenario with four complementary capabilities:

- **Workflow Agents**: explicit, deterministic orchestration built with the Microsoft Agent Framework.
- **Hosted Agents**: custom agent applications deployed and operated by Microsoft Foundry.
- **Toolbox-Based Tools (MCP)**: centrally managed tools exposed through a single endpoint compatible with the Model Context Protocol (MCP).
- **Knowledge Bases (Foundry IQ)**: your own documents, indexed and served to the agents with citations, so they answer from company data instead of from the model's memory.

Together, these concepts show how to coordinate specialized agents, connect them to enterprise data and centrally governed tools, ground them in your own content, and deploy the orchestration as a Foundry agent.

### Workflow Agents

A workflow is an explicit graph of nodes and edges. The graph defines the order of execution and the data passed between steps.

Julie uses two nodes:

- `query-customers` obtains the customer segment through `SqlAgent`.
- `write-campaign` invokes `MarketingAgent` once for each customer and produces the campaign JSON.

The workflow is created with `WorkflowBuilder` and is represented by a `Workflow` object. `Workflow` is not itself an agent and does not expose an HTTP endpoint. `workflow.AsAIAgent(...)` adapts the graph to the `AIAgent` interface so it can receive requests and return responses.

The first node derives from `ChatProtocolExecutor`. This framework executor adapts the Foundry chat protocol, including incoming `ChatMessage` values and the `TurnToken`, to the workflow's typed messages. The node then emits a `CustomerQuery` object for the next node.

The specialized prompt agents remain `AIAgent` instances inside the workflow nodes. This structure allows the nodes to control typed data, error handling, fallback behavior, and per-customer iteration while still using the capabilities of the prompt agents.

### Hosted Agents

Julie is deployed as a Foundry hosted agent. The hosted project contains a web application that:

1. Creates the workflow.
2. Converts the workflow to an `AIAgent`.
3. Registers the agent with the Foundry Responses protocol.
4. Starts the web host.

The local deployer uploads the hosted project source through `CreateAgentVersionFromCodeAsync`. Foundry performs the remote build, creates the managed container, and exposes the hosted agent through its endpoint. This process does not require a Dockerfile, Docker commands, or an Azure Container Registry.

Foundry manages the hosted runtime, identity, version, endpoint, and operational integration. The hosted agent uses its managed identity to access the project and the prompt agents it invokes.

### Toolbox-Based Tools (MCP)

Besides tools embedded directly in an agent's definition (the pattern Anders uses with `OpenAPITool`), Foundry offers a second model: a **Toolbox** that centralizes a set of tools behind a single endpoint compatible with **MCP** (Model Context Protocol), an open standard for exposing tools to AI agents.

`MarketingAgent` uses this model for its **Web Search** tool: instead of a key-based connection (as Grounding with Bing Search required), the agent connects to a Toolbox's MCP endpoint via `McpTool` + `AsProjectTool` — the same generic mechanism you'd use to connect to any external MCP server.

This enables a third integration pattern, alongside those of Workflow Agents and Hosted Agents:

- The tool is versioned and governed at the **project** level, not the agent's.
- It can be replaced or versioned without recompiling or redeploying the agent that consumes it.
- The same connection mechanism (MCP) works both for Foundry's own tools (a Toolbox) and for third-party MCP servers.

See [Toolbox, Web Search, and MCP: how MarketingAgent searches](#toolbox-web-search-and-mcp-how-marketingagent-searches) for the full theory, protocol details, and a step-by-step walkthrough of the implementation.

### Knowledge Bases (Foundry IQ)

Web Search gives `MarketingAgent` knowledge about the *world*; it knows nothing about *Contoso*. Without a source of its own it can only end every message with "visit our catalog". **Foundry IQ** (the new name of Azure AI Search) closes that gap: you point it at your documents, it indexes them, and any agent can query them through a **knowledge base**.

- A **knowledge source** connects Foundry IQ to the content (here, a Blob container with the Contoso product catalog) and builds the whole ingestion pipeline: chunking, vector embeddings and an index.
- A **knowledge base** groups one or more knowledge sources behind a single retrieval endpoint, and returns the relevant passages **with references**.
- The knowledge base is exposed over **MCP** and plugs into the agent exactly like the Toolbox does: `McpTool` + `AsProjectTool`.

In this lab the catalog gives `MarketingAgent` real products and prices to recommend, and it keeps the agent from inventing them. See [Foundry IQ: how MarketingAgent knows the product catalog](#foundry-iq-how-marketingagent-knows-the-product-catalog) for the full explanation.

### Implemented use case: personalized retail campaigns

Julie implements a retail campaign workflow:

1. A user describes the target customer segment in natural language.
2. `SqlAgent` generates the T-SQL query required to identify matching customers and their preferred product category.
3. `SqlExecutor` runs the query against the Fabric Warehouse.
4. `query-customers` converts the result into typed `Customer` records.
5. `write-campaign` calls `MarketingAgent` once per customer, providing the customer's name and preferred category.
6. Julie returns one personalized marketing message per customer in a JSON campaign document.

`MarketingAgent` uses Web Search (via a Foundry Toolbox) to incorporate current information into the messages, and the Contoso product catalog (a Foundry IQ knowledge base) to recommend real products of the customer's favorite category, with their prices. The result includes the campaign name, data source, demo-data indicators, warnings, and the personalized messages.

The workflow supports three data modes:

- `auto`: use Fabric when available and use clearly marked demo data when it is not.
- `real`: require Fabric data and surface SQL errors.
- `demo`: use the built-in fictional customers without querying Fabric.

Demo customers use `@example.invalid` addresses, and the response includes `dataSource`, `isDemoData`, and `warning` fields so test data cannot be mistaken for production data.

> **Agent type requirement:** the `kind` of an agent is immutable. If an existing agent has a different kind, the deployer recreates it as a hosted agent.

## Setup continuity

This lab assumes you have already completed:

- The base Foundry infrastructure deployment (`en/labs/foundry/codespaces-setup.md`)
- The Fabric data flow from **Lab 1** (`../fabric/lab01-data-setup.en.md`)

> 🆕 **Foundry IQ prerequisites.** This lab also needs the resources that `deploy.ps1` creates for Foundry IQ: a search service, an embeddings deployment, a `knowledge` container and the project connection. If you deployed the infrastructure **before** this lab included Foundry IQ, you will run the deployment again in [Step 3](#step-3-make-sure-the-foundry-iq-prerequisites-exist): it is safe to repeat and only adds what is missing.

## Quick checklist

### 1) Verify SQL connection values

For the updated setup, these values are used:

- `FabricWarehouseSqlEndpoint`
- `FabricWarehouseDatabase`

They are obtained from the Fabric Warehouse SQL connection string:

- `FabricWarehouseSqlEndpoint` = `Data Source` without `,1433`
- `FabricWarehouseDatabase` = `Initial Catalog`

### 2) Alternative if you are not following the full lab sequence

If you are not following the full sequence of labs, for Lab 4 you can also use a standalone SQL database (for example Azure SQL Database), adjusting those two values to the corresponding host and database name.

### 3) Behavior when Fabric values are not provided

If you do not provide these values during setup, the infrastructure deployment does not fail, but the SQL connection for Lab 4 is not configured automatically and must be adjusted manually in the Function App.

In that situation `SqlExecutor` returns an HTTP 400 and `SqlAgent` cannot return rows. With the default `JULIE_DATA_MODE=auto`, Julie **still completes successfully** using demo customers, and the answer says so explicitly. See [Data modes](#data-modes-working-without-fabric).

## Manual configuration of permissions in Fabric (required for Lab 4)

After deployment, make sure that the Managed Identity of the Function App has access to the workspace and to the `retail` SQL database.

### Part A — Workspace access

1. Open the workspace where the `retail` database was deployed.
2. Go to **Manage access**.
3. Click **Add people or groups**.
4. Search for and add the Function App identity.
	- Expected name: `func-contosoretail-[suffix]`
	- Example: `func-contosoretail-siwhb`
5. For the role, select **Contributor**.
6. Click **Add**.

### Part B — SQL user and database permissions

1. Within the same workspace, open the `retail` database.
2. Click **New Query**.
3. Run the following T-SQL code to create the external user:

```sql
CREATE USER [func-contosoretail-[suffix]] FROM EXTERNAL PROVIDER;
```

Real example:

```sql
CREATE USER [func-contosoretail-siwhb] FROM EXTERNAL PROVIDER;
```

4. Then assign read permissions:

```sql
ALTER ROLE db_datareader ADD MEMBER [func-contosoretail-[suffix]];
```

Real example:

```sql
ALTER ROLE db_datareader ADD MEMBER [func-contosoretail-siwhb];
```

### Recommended validation

- Wait 1–3 minutes for permission propagation.

## Julie project architecture (detailed)

The solution is now split into **two projects**:

```text
en/labs/foundry/code/agents/
├── JulieAgent/            ← deployer + local chat client (runs on your machine)
│   ├── SqlAgent.cs             definition of the T-SQL prompt agent
│   ├── MarketingAgent.cs       definition of the prompt agent with two MCP tools: Web Search (Toolbox) and the product catalog (Foundry IQ)
│   ├── Program.cs              creates the Toolbox and the knowledge base, creates the sub-agents, deploys Julie, grants RBAC, opens the chat
│   ├── db-structure.txt        database schema injected into SqlAgent
│   ├── product-catalog.md      Contoso product catalog indexed by Foundry IQ
│   └── appsettings.json
└── JulieHosted/           ← the agent itself (runs inside Foundry)
    ├── Program.cs              workflow graph, Responses protocol, query + loop nodes
    ├── hosted.csproj
    └── appsettings.json
```

> 🔎 `JulieAgent.cs`, which used to hold the CSDL YAML workflow definition, **no longer exists**. Its job is now done by `JulieHosted/Program.cs`.

> ⚠️ `JulieHosted` is deliberately a sibling of `JulieAgent`, not a subfolder. If it were nested, the parent `.csproj` would absorb its sources and the build would fail with `CS8802` (multiple entry points).

## What kind of agent is Julie now?

Julie is a **hosted agent** whose behaviour is an **Agent Framework workflow**: a containerized application that Foundry builds from your source code, runs, scales, and exposes through the **Responses** protocol.

- `SqlAgent` and `MarketingAgent` remain **prompt agents**. They keep their own instructions, tools (OpenAPI, Web Search) and versioning, and they are still visible and editable in the portal playground. Julie calls each of them from inside one of her nodes.
- Julie herself has no model and no instructions: she is the graph plus two nodes of code.

## How the orchestration is implemented

Julie is an **Agent Framework workflow**: an explicit graph of nodes and edges. `JulieHosted/Program.cs` builds the graph, turns it into an agent, and serves it:

```csharp
Workflow workflow = new WorkflowBuilder(queryCustomers)
    .AddEdge(queryCustomers, writeCampaign, label: "customers")
    .WithOutputFrom(writeCampaign)
    .Build();

AIAgent julie = workflow.AsAIAgent(
    name: "Julie",
    includeExceptionDetails: true,
    includeWorkflowOutputsInResponse: true);

var builder = AgentHost.CreateBuilder(args);
builder.Services.AddFoundryResponses(julie);
builder.RegisterProtocol("responses", endpoints => endpoints.MapFoundryResponses());
```

`Workflow.AsAIAgent(...)` returns an ordinary `AIAgent` (a `WorkflowHostAgent`), which is why the workflow can be served through the same Responses protocol as any other hosted agent.

### The graph

```mermaid
flowchart LR
    A[query-customers] -->|customers| B[write-campaign]
    B --> D([Campaign JSON])
    A -.->|once| S[SqlAgent]
    S -.-> A
    B -.->|once per customer| M[MarketingAgent]
    M -.-> B
```

Two nodes, each one wrapping a prompt agent:

| Node | What it does |
|---|---|
| `query-customers` | Asks `SqlAgent` for the segment, parses the rows, and **falls back to demo customers** when Fabric SQL is unavailable |
| `write-campaign` | Loops over the customers, calls `MarketingAgent` once each, and assembles the JSON |

### Data modes: working without Fabric

`JULIE_DATA_MODE` decides what happens when the SQL side is not available:

| Mode | Behaviour |
|---|---|
| `auto` (default) | Try `SqlAgent`; on failure or empty result, use clearly marked demo customers |
| `real` | Never fall back — a SQL failure fails the run, which is what you want when diagnosing |
| `demo` | Never query SQL at all, useful for offline rehearsals |

The deployer passes it through from `appsettings.json`:

```json
"JulieDataMode": "auto"
```

The fallback is **explicit, never silent**. Demo customers use `@example.invalid` addresses, and the campaign carries `dataSource`, `isDemoData` and a `warning` explaining exactly why real data was not used.

### The loop: one message per customer

This is the part that makes the campaign useful. `write-campaign` calls `MarketingAgent` **once per customer**, passing that customer's name and favourite category:

```csharp
[YieldsOutput(typeof(string))]
internal sealed class WriteCampaign(AIAgent marketingAgent) : Executor<CustomerQuery>("write-campaign")
{
    // Web Search and the Foundry IQ catalog make the model append citation markers
    // such as 【6:0†source】. An e-mail body must be plain text, so Julie removes them.
    private static readonly Regex CitationMarker = new(@"\s*【[^】]*】", RegexOptions.Compiled);

    public override async ValueTask HandleAsync(
        CustomerQuery query, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        List<object> messages = [];

        foreach (var customer in query.Customers)
        {
            if (string.IsNullOrWhiteSpace(customer.Email)) continue;

            var reply = await marketingAgent.RunAsync(
                $"Customer: {customer.FullName}. Favorite category: {customer.FavoriteCategory}.",
                cancellationToken: cancellationToken);

            messages.Add(new
            {
                to = customer.Email,
                subject = $"{customer.FirstName}, news about {customer.FavoriteCategory}",
                body = CitationMarker.Replace(reply.Text, string.Empty).Trim()
            });
        }
        // ... serialize the campaign and yield it
    }
}
```

A customer who buys **Bikes** gets a message about a cycling event and bike models from the catalog; a customer who buys **Clothing** gets one about fashion week and the catalog's jerseys. Each recipient, their own text.

> 💡 The graph API has no dynamic fan-out (N customers → N parallel invocations of the same node), so the loop lives inside the node. That is what makes per-customer personalization possible today.

> 💡 **Why Julie strips the citations.** Foundry IQ returns references so an agent can *cite* its sources, and the model tends to write them inline (`【6:0†source】`) even when the prompt forbids it. Because the output format is Julie's job (it is built in C#, not in a prompt), the guarantee lives there. Each message takes about 15–25 seconds, since `MarketingAgent` now calls two tools.

### Seeing the graph

The workflow can print itself as Graphviz DOT, and the agent does so on startup:

```csharp
Console.WriteLine(workflow.ToDotString());
```

This is the real output for Julie's graph:

```dot
digraph Workflow {
  rankdir=TD;
  node [shape=box, style=filled, fillcolor=lightblue];
  edge [color=black, arrowhead=vee];

  "query-customers" [fillcolor=lightgreen, label="query-customers\n(Start)"];
  "write-campaign" [label="write-campaign"];
  "query-customers" -> "write-campaign" [label="customers"];
}
```

Save it as `julie.dot` and render it with [Graphviz](https://graphviz.org/download/):

```bash
dot -Tsvg julie.dot -o julie.svg
```

The value is not the picture itself: the diagram is generated **from the running graph**, so it cannot drift away from the code.

### Startup behavior

The hosted application resolves the prompt agents before building the graph. If startup configuration is incomplete, the application builds a one-node workflow that reports the startup error through the same Responses endpoint:

```csharp
catch (Exception ex)
{
    StartupFailure failure = new(ex.Message);
    workflow = new WorkflowBuilder(failure).WithOutputFrom(failure).Build();
}
```

The container starts and the response contains `WORKFLOW_ERROR: ...` with the startup cause.

The graph executes the declared sequence: customer query, personalized campaign generation, and campaign output. The per-customer loop is implemented inside `write-campaign`.

## Definition of specialized agents

### SqlAgent

`SqlAgent.cs` defines a `prompt`-type agent with strict instructions to return exactly 4 columns (`FirstName`, `LastName`, `PrimaryEmail`, `FavoriteCategory`) and uses `db-structure.txt` as context.

Full instructions:

```text
You are **SqlAgent**, an agent specialized in generating T-SQL queries
for the Contoso Retail database.

Your **ONLY** responsibility is to receive a natural language description
of a customer segment and generate a valid T-SQL query that returns
**EXACTLY** these columns:
- FirstName (customer first name)
- LastName (customer last name)
- PrimaryEmail (customer email address)
- FavoriteCategory (the product category in which the customer has spent the most money)

To determine **FavoriteCategory**, you must JOIN the
orders, order lines, and products tables, group by category, and select
the one with the highest total amount (SUM of LineTotal).

DATABASE STRUCTURE:
{dbStructure}

RULES:
1. ALWAYS return EXACTLY the 4 columns: FirstName, LastName, PrimaryEmail, FavoriteCategory.
2. Use appropriate JOINs between customer, orders, orderline, product, and productcategory.
3. For FavoriteCategory, use a subquery or CTE that groups by category
   and selects the highest spend (SUM(ol.LineTotal)).
4. Include only active customers (IsActive = 1).
5. Include only customers with a non-null and non-empty PrimaryEmail.
6. DO NOT execute the query; only generate it.
7. Return ONLY the T-SQL code, with no explanation, no markdown,
   and no code blocks. Pure SQL only.
8. Always respond in English if you need to add any SQL comments.
```

Design rationale:

- Explicitly restricting columns reduces ambiguity in the output.
- Enforcing pure SQL (no markdown) avoids ambiguity when chaining the output with Julie.
- Injecting `db-structure.txt` improves join accuracy and table naming.

```csharp
return new PromptAgentDefinition(modelDeployment)
{
    Instructions = GetInstructions(dbStructure)
};
```

### MarketingAgent

`MarketingAgent.cs` is also a `prompt` agent, but it consumes **two MCP servers**: Web Search through a Foundry Toolbox, and the Contoso product catalog through a Foundry IQ knowledge base.

Full instructions:

```text
You are **MarketingAgent**, an agent specialized in creating personalized marketing messages
for Contoso Retail customers.

Your workflow is as follows:

1. You receive the full name of a customer and their favorite purchase category
   (for example "Road Bikes", "Helmets", "Tents" or "Camping Stoves").
2. You use the Web Search tool to look for recent or upcoming events
   related to that category. For example:
   - Bikes, frames, components, cycling clothing and accessories: cycling events.
   - Backpacks, tents, sleeping bags, camping and hiking categories: outdoor and hiking events.
3. From the search results, select the most relevant and current event.
4. You use the product catalog tool (knowledge base) to find one or two Contoso
   products of the customer's favorite category.
   - Recommend ONLY products returned by the catalog. Never invent products,
     names or prices.
   - Mention each recommended product by name, with its price.
5. Generate a brief and motivational marketing message (maximum 3 paragraphs) that:
   - Greets the customer by name.
   - Mentions the event found and why it is relevant to the customer.
   - Recommends the catalog products and invites the customer to visit the
     Contoso Retail online catalog to be ready for the event.
   - Uses a warm, enthusiastic, and professional tone.
   - Is written in English.

6. Return **ONLY** the text of the marketing message. No JSON, no metadata,
   and no additional explanations. Just the message ready to be sent by email.
   Do NOT include citation markers or source references such as 【6:0†source】
   or [1]: the recipient must read plain text.

IMPORTANT: If you do not find relevant events, generate a general message about
current trends in that category and invite the customer to explore the latest
offerings from Contoso Retail. If the catalog has no product for the category,
do not recommend any specific product: invite the customer to explore the catalog.
```

Design rationale:

- Separating marketing into its own agent decouples creativity from SQL logic.
- Web Search provides current context without "polluting" Julie with web searches.
- The catalog turns a generic "visit our catalog" into **real recommendations**: the product name and price come from your own document, not from the model's memory.
- "Recommend ONLY products returned by the catalog" is what prevents invented products. When a category has no product (for example "Garden Tools"), the agent writes a message about the event and the catalog, without recommending anything.
- Limiting format/output simplifies later consolidation into campaign JSON.
- The Toolbox centralizes the web tool at the project level: it can be versioned or its search engine swapped without recompiling `MarketingAgent`.

```csharp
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
```

> 🔎 **Toolbox vs. direct tool**: unlike Anders (`OpenAPITool` embedded directly), MarketingAgent consumes Web Search through a **Toolbox** exposed as an MCP server. See the [Toolbox, Web Search, and MCP](#toolbox-web-search-and-mcp-how-marketingagent-searches) section below for the full theory and how it's wired into this use case.

> 🔎 **The only difference between the two tools** is `ProjectConnectionId`: the Toolbox lives inside Foundry and authenticates with the caller's identity, whereas the knowledge base lives in another service (Foundry IQ), so Foundry needs a **project connection** that says how to authenticate against it. See [Foundry IQ: how MarketingAgent knows the product catalog](#foundry-iq-how-marketingagent-knows-the-product-catalog).

### Julie (hosted)

Julie has **no instructions and no model of her own**. That is the point of the change: the orchestration is the graph, not a prompt. The model work happens inside `SqlAgent` and `MarketingAgent`, each with its own deployment and tools.

What used to be a long prompt full of "first call this, then call that" is now the shape of the graph plus one node of code:

| Old (workflow YAML / tools) | New (Agent Framework workflow) |
|---|---|
| Order written in prose or YAML actions | Order is the edges of the graph |
| A model decides whether to obey | The runtime executes the edges |
| Output format asked for in the prompt | Output built by `WriteCampaign` in C# |
| Could invent recipients | Cannot: the loop only iterates rows that came from SQL |

The anti-hallucination problem disappears by construction. The old workflow version invented recipients such as *John Doe* and *Jane Smith* when SQL returned nothing; here the loop has nothing to iterate, so the campaign comes back empty with a note.

## Toolbox, Web Search, and MCP: how MarketingAgent searches

This section digs into the theory behind `MarketingAgent`'s search tool: what a Toolbox is, what Web Search is, how the MCP protocol connects them, and how all of that translates into this lab's actual code.

### What is a Toolbox in Microsoft Foundry?

A **Toolbox** is a Foundry resource that groups a curated set of tools (web search, APIs, other MCP servers, etc.) behind a **single MCP-compatible endpoint**. Instead of each agent declaring its own tools one by one, the Toolbox centralizes them at the **project** level, and any agent pointing at that endpoint automatically "inherits" them.

Microsoft describes a Toolbox's lifecycle in four pillars:

| Pillar | What it solves |
|---|---|
| **Build** | Create the Toolbox and configure which tools it contains (a data-plane call via the SDK, no Bicep/ARM involved) |
| **Discover** | Any MCP client (including an agent) can list which tools the Toolbox exposes without needing to know them in advance |
| **Consume** | Agents connect to the Toolbox's MCP endpoint to invoke the tools at runtime |
| **Govern** | The Toolbox versions its content (`v1`, `v2`, ...) and centralizes permissions/authentication at the project level, independently of each agent consuming it |

The key design point is that the Toolbox **decouples the tool from the agent**: you can add, remove, or version a tool inside the Toolbox without touching or recompiling any agent that consumes it — something impossible with the "tool embedded directly" pattern that Anders uses.

In the .NET SDK this shows up as **two distinct type families**:

| Family | Examples | Where it can be used |
|---|---|---|
| `ProjectsAgentTool` (direct tool) | `OpenAPITool`, `BingGroundingTool`, `AzureAISearchTool` | Directly in the `Tools` of a `DeclarativeAgentDefinition` — Anders' pattern |
| `ToolboxTool` (toolbox tool) | `WebSearchToolboxTool`, `AzureAISearchToolboxTool`, `OpenApiToolboxTool`, `MCPToolboxTool` | **Only** inside a Toolbox version (`AgentToolboxes.CreateVersion(...)`); never directly in an agent's definition |

### Web Search: the engine behind the Toolbox

`WebSearchToolboxTool` is the tool we added to `MarketingAgent`'s Toolbox. It is Microsoft Foundry's **generally available (GA)** web search engine, fully managed by Microsoft:

- **Requires no external resource**: unlike Grounding with Bing Search (which required creating a `Microsoft.Bing/accounts` account and an API-key connection, as the previous version of this lab did), Web Search needs no account, connection, or additional credential of its own — Microsoft manages the underlying resource for you.
- **Still has a cost**: even though it requires no provisioning, Web Search is billed the same way as Grounding with Bing Search (they're the same engine under the hood). Not needing to create a resource doesn't mean it's free.
- **It's Microsoft's official recommendation** for replacing Grounding with Bing Search in new projects.
- **Only exists as a `ToolboxTool`**: there is no (yet) direct `WebSearchTool` for prompt agents in the SDK — that's why this change required introducing a Toolbox, and wasn't a simple tool-type swap.

> 💡 [**Web IQ**](https://aka.ms/WebIQLearn) is Microsoft's suite of web search and grounding APIs. It is now available to Azure customers (subject to its terms of use), but it requires a paid subscription (Azure credits do not apply) and its usage is billed separately. Foundry's Web Search tool uses it only when added directly to an agent; the Toolbox in this lab uses Grounding with Bing Search, so no Web IQ resource is needed here.

### MCP: the protocol that connects the agent with the Toolbox

**MCP (Model Context Protocol)** is an open standard, based on JSON-RPC 2.0, for exposing tools to AI agents through a uniform interface: an MCP client opens a session against an MCP server, can list which tools it exposes (`list_tools`), and invoke them (`call_tool`), regardless of the technology behind the server.

Every Foundry Toolbox **is, simply put, an MCP server** hosting whichever tools you configured. It exposes two endpoint variants:

| Endpoint | Pattern | When to use it |
|---|---|---|
| **Developer** (version-specific) | `{project_endpoint}/toolboxes/{name}/versions/{version}/mcp?api-version=v1` | Test or validate a specific version before promoting it to default |
| **Consumer** (always the default version) | `{project_endpoint}/toolboxes/{name}/mcp?api-version=v1` | Connect agents — using this endpoint means promoting a new Toolbox version never requires touching or recompiling the agent |

Authentication against the Toolbox endpoint uses Microsoft Entra ID with the caller's own identity (the agent, for a hosted agent; the process invoking the API, for a prompt agent) — there's no need to manage separate tokens or API keys, since Web Search itself needs no third-party authentication either.

**How does a *prompt* (non-hosted) agent connect to that MCP server?** Unlike hosted agents — which use Agent Framework's `HostedMcpToolboxAITool`, resolved at runtime through a logical `foundry-toolbox://` scheme that only Foundry's own sandbox understands —, a prompt agent like `MarketingAgent` uses the OpenAI SDK's **generic** MCP mechanism, in two steps:

```csharp
// 1) A generic McpTool, pointing at ANY MCP server by http(s) URL
//    (the Toolbox's "consumer" endpoint is just one particular case)
McpTool mcpTool = ResponseTool.CreateMcpTool(
    serverLabel: "marketing-websearch",
    serverUri: toolboxMcpEndpoint,
    toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);

// 2) The bridge that makes it compatible with the agent's declarative definition
ProjectsAgentTool webSearchTool = ProjectsAgentTool.AsProjectTool(mcpTool);
```

This detail matters: **the same mechanism works with any external MCP server**, not just a Foundry Toolbox. A Toolbox is nothing more than Foundry's own implementation of an MCP server, with the added benefit of versioning and centralized governance at the project level — but the agent-side "wiring" is identical to what you'd use to connect to any public MCP server.

### From theory to our case: how we wired it into MarketingAgent

The full flow, from when `Program.cs` starts up to when `MarketingAgent` responds with a real event, is:

```mermaid
flowchart LR
    J[Julie<br/>hosted] -->|AsAIAgent.RunAsync| M[MarketingAgent<br/>prompt agent]
    M -->|McpTool + AsProjectTool| T[Toolbox MCP endpoint<br/>marketing-websearch-toolbox]
    T -->|contains| W[WebSearchToolboxTool]
    W -->|searches| WEB([Web])
```

Step by step, as implemented in [Program.cs](code/agents/JulieAgent/Program.cs) and [MarketingAgent.cs](code/agents/JulieAgent/MarketingAgent.cs):

1. **`Program.cs`** creates (or reuses, if it already exists) a Toolbox version called `marketing-websearch-toolbox` containing a single `WebSearchToolboxTool` — no connection or credentials, just like creating an agent.
2. It computes the Toolbox's **consumer** endpoint URL from the project endpoint: `{foundryEndpoint}/toolboxes/marketing-websearch-toolbox/mcp?api-version=v1`.
3. It passes that URL to `MarketingAgent.GetAgentDefinition(...)`, which builds the `McpTool` + `AsProjectTool` for Web Search and attaches it to the agent. The same method adds a second tool, the Foundry IQ catalog, which is explained in [the next section](#foundry-iq-how-marketingagent-knows-the-product-catalog).
4. When **Julie** (hosted agent, unchanged) invokes `MarketingAgent` as a sub-agent — via `projectClient.AsAIAgent(...).RunAsync(...)`, the same mechanism it uses to call `SqlAgent` —, `MarketingAgent`'s model decides to invoke the search tool; Foundry opens an MCP session against the Toolbox, runs the search with `WebSearchToolboxTool`, and returns the results to the model like any other tool call.

This was already validated end-to-end in production: when testing the full flow, Julie generated a marketing campaign citing a real, current event (*UCI Gran Fondo World Series 2026*) for a customer in the "Bikes" segment — confirming that the full Toolbox → MCP → prompt agent → hosted agent chain works just as it did before with Bing, but without needing any external connection or resource.

With that, the map of the three ways of consuming tools that coexist in this workshop looks like this:

| Agent | Type | How it consumes its tool |
|---|---|---|
| **Anders** | prompt | `OpenAPITool` embedded directly in the agent's definition |
| **MarketingAgent** (web) | prompt | `McpTool` + `AsProjectTool` pointing at a **Toolbox**'s MCP endpoint |
| **MarketingAgent** (catalog) | prompt | `McpTool` + `AsProjectTool` + `ProjectConnectionId` pointing at a **Foundry IQ knowledge base**'s MCP endpoint |
| **Julie** | hosted (workflow) | Has no tools of its own — orchestrates `SqlAgent` and `MarketingAgent` as sub-agents from code |

## Foundry IQ: how MarketingAgent knows the product catalog

This section explains the piece that gives `MarketingAgent` knowledge about Contoso itself: what Foundry IQ is, which resources take part, who creates each one, and how the agent reaches them.

### What is Foundry IQ?

**Foundry IQ is the new name of Azure AI Search.** It is the same service: the resource type (`Microsoft.Search/searchServices`), the endpoints (`https://<name>.search.windows.net`), the SDKs and the API versions did not change. What the new name highlights is the layer designed for agents, which sits on top of the classic search engine:

| Level | What you query | What you get back |
|---|---|---|
| **Classic search** | One **index** you designed (schema, fields) | Ranked documents |
| **Knowledge base** (*agentic retrieval*) | One or more **knowledge sources** | Relevant passages with **references**, or a synthesized answer |

The pieces of the second level:

| Concept | What it is |
|---|---|
| **Knowledge source** | A connection to content (a Blob container, SharePoint, OneLake, the web...). For indexed sources, Foundry IQ generates the whole ingestion pipeline: data source, skillset (chunking + embeddings), index and indexer |
| **Knowledge base** | The retrieval endpoint agents talk to. It groups knowledge sources and defines how retrieval behaves |
| **Agentic retrieval** | The query pipeline: it can split a question into subqueries, run them in parallel, re-rank the results semantically and return them with references |
| **Retrieval reasoning effort** | `minimal`, `low` or `medium`: how much a language model takes part in planning the queries |

> ℹ️ **Maturity.** The retrieval engine used in this lab is the generally available contract (`api-version=2026-10-01`). The *project connection* of type `RemoteTool`, which lets a Foundry agent reach the knowledge base, is a preview feature of Foundry, like the Toolbox and hosted agents that the rest of the lab already uses.

### Why MarketingAgent needs it

Before this change, `MarketingAgent` only knew what Web Search told it, so every message ended the same way:

```text
...Visit the Contoso Retail online catalog to find the best products in the category.
```

With the catalog as a knowledge base, the same agent writes this (real output of this lab, for a customer whose favorite category is **Bikes**):

```text
...To support your road cycling ambitions, take a look at Contoso Outdoor's Road-150 at $3,578.27,
our flagship race bike with an ultra-light frame and high-end drivetrain built for competitive
events and long fast climbs, or the Road-450 at $1,457.99, a dependable choice for club rides
and weekend events with smooth shifting and confident braking.
```

Both products and both prices come from `product-catalog.md`, not from the model's memory. And when a category has no product in the catalog (try *Garden Tools*), the agent does **not** invent one.

### The pieces and who creates each one

Foundry IQ follows the same split as the rest of the lab: **infrastructure goes in Bicep, data-plane objects go in code** (like the Toolbox).

| Piece | What it is | Created by |
|---|---|---|
| Search service `srch-contosoretail-{suffix}` | The Foundry IQ engine. The tier is chosen with the `searchSku` parameter (default `basic`) | `main.bicep` |
| Deployment `embedding-deployment` | `text-embedding-3-small`, used to vectorize the catalog | `main.bicep` |
| Container `knowledge` | Blob container that holds the catalog | `main.bicep` |
| Role *Storage Blob Data Reader* | Lets the **search service identity** read the catalog | `main.bicep` |
| Role *Cognitive Services User* | Lets the **search service identity** call the embeddings model | `main.bicep` |
| Role *Search Index Data Reader* | Lets the **Foundry project identity** query the knowledge base | `main.bicep` |
| Project connection `foundryiq-kb-connection` | Type `RemoteTool`, authenticated with the project's managed identity. Targets the knowledge base MCP endpoint | `main.bicep` |
| Blob `product-catalog.md` | The product catalog, uploaded to `knowledge` | `JulieAgent/Program.cs` |
| Knowledge source `contoso-catalog-ks` | Points at the container; generates the data source, skillset, index and indexer | `JulieAgent/Program.cs` |
| Knowledge base `contoso-catalog-kb` | What `MarketingAgent` queries | `JulieAgent/Program.cs` |

The names of the container, the knowledge base and the connection appear in both `main.bicep` and `Program.cs`. If you change one, change the other.

#### The catalog

`product-catalog.md` has one `##` section per **category**, named exactly as in the `CategoryName` column of the `product` table (*Road Bikes*, *Helmets*, *Camping Stoves*, *Wheels*...). That matters because `SqlAgent` returns `FavoriteCategory` from that column, and `MarketingAgent` searches the catalog with it. Each product repeats its category in its own text, so any passage retrieved on its own still says which category it belongs to:

```markdown
## Road Bikes

Brand: Contoso Outdoor. Family: Bikes. Fast, efficient bikes for road racing, gran fondos, ...

### Road-450: $1,457.99
Category: Road Bikes. A dependable road bike for club rides and weekend events, with smooth
shifting and confident braking.
```

Prices are the list prices of the sample database. The catalog covers **what Contoso's customers actually buy**: cycling and, to a lesser extent, camping and hiking.

#### What `Program.cs` creates

The knowledge source tells Foundry IQ where the catalog is and how to vectorize it. Note that the connection string has no key: it is a `ResourceId=`, and the search service reads the blobs with **its own managed identity**:

```csharp
var sourceDefinition = new
{
    name = "contoso-catalog-ks",
    kind = "azureBlob",
    azureBlobParameters = new
    {
        connectionString = $"ResourceId={storageResourceId};",   // no key: managed identity
        containerName = "knowledge",
        ingestionParameters = new
        {
            contentExtractionMode = "minimal",                    // plain text and Markdown
            embeddingModel = new { kind = "azureOpenAI", azureOpenAIParameters = new {
                resourceUri = "https://<account>.cognitiveservices.azure.com/",
                deploymentId = "embedding-deployment", modelName = "text-embedding-3-small" } }
        }
    }
};
```

The knowledge base groups the source and fixes how retrieval works:

```csharp
var baseDefinition = new
{
    name = "contoso-catalog-kb",
    description = "Contoso Retail product catalog with product names, prices and descriptions...",
    knowledgeSources = new[] { new { name = "contoso-catalog-ks" } },
    retrievalReasoningEffort = new { kind = "minimal" },
    outputMode = "extractiveData"
};
```

Two decisions worth understanding:

- **`minimal` reasoning effort.** No language model plans the queries inside Foundry IQ: `MarketingAgent`'s own model already writes them (it sends them in the `queries` argument of the tool). The result is the lowest latency and no extra model to deploy or authorize. `low` and `medium` add a planning model; the knowledge base only accepts the models listed for its API version, which at the time of writing did not include `gpt-5.1`.
- **`extractiveData` output.** The knowledge base returns the matching passages, not a ready-made answer. The agent decides how to use them. That is what lets `MarketingAgent` mix an event and a product in a single message.

The description of the knowledge base is not decoration: it is copied into the description of the `knowledge_base_retrieve` tool, so the agent knows what the knowledge base contains and when to use it.

### How the agent reaches the knowledge base

```mermaid
flowchart LR
    M[MarketingAgent<br/>prompt agent] -->|McpTool + ProjectConnectionId| C[Project connection<br/>foundryiq-kb-connection]
    C -->|project managed identity<br/>Search Index Data Reader| K[Knowledge base<br/>contoso-catalog-kb]
    K --> S[Knowledge source<br/>contoso-catalog-ks]
    S --> I[(Index<br/>11 chunks)]
    B[(Blob: knowledge/<br/>product-catalog.md)] -.->|indexer, search service identity| I
```

There are **no keys anywhere**. Three different identities take part, each with the minimum it needs:

| Identity | Does | Role it holds |
|---|---|---|
| **Your user** | Uploads the catalog and creates the knowledge source and base (from `Program.cs`) | *Search Service Contributor*, *Search Index Data Contributor*, *Storage Blob Data Contributor* |
| **Search service** | Reads the catalog from Blob and calls the embeddings model while indexing | *Storage Blob Data Reader*, *Cognitive Services User* |
| **Foundry project** | Queries the knowledge base on behalf of the agent | *Search Index Data Reader* |

The tool that the agent sees is called `knowledge_base_retrieve`, the one Foundry Agent Service uses to query a knowledge base. The agent calls it with a few short queries (`"Road Bikes"`) and receives the matching passages plus the references of their source, which the model usually writes inline as `【6:0†source】`.

> 🔎 The connection is what makes this different from the Toolbox. Web Search lives inside Foundry and reuses the caller's identity; the knowledge base lives in **another service**, so Foundry needs a connection that says *where* it is and *which identity* to present.

### Cost and pricing tier

Foundry IQ adds one billable resource to the lab, and you choose its tier when you deploy:

```powershell
.\deploy.ps1 -TenantName "<your-temporary-tenant>"                      # basic (default)
.\deploy.ps1 -TenantName "<your-temporary-tenant>" -SearchSku free      # no cost, with a catch
```

| `searchSku` | Cost | Notes |
|---|---|---|
| `basic` (default) | About US$2.5 per day while it exists | Works in any subscription |
| `free` | None | Only **one** free search service per subscription. If you already have one, the deployment fails with `ServiceQuotaExceeded` |
| `standard` | Higher | For production-sized catalogs; not needed here |

The retrieval of this lab uses the free monthly allowance of tokens of agentic retrieval and the cost of the embeddings is negligible (one small document). **Delete the resource group when you finish the workshop** to stop the search service charges.

## What does Program.cs do exactly?

`JulieAgent/Program.cs` contains no campaign business logic; its role is operational:

1. Load `appsettings.json`.
2. Read `db-structure.txt`.
3. Download the Function App OpenAPI spec (if available).
4. Create or reuse the Web Search Toolbox used by `MarketingAgent` (no connection or credentials needed: it's a data-plane call, same as creating an agent).
5. **Prepare the Foundry IQ knowledge base**: upload `product-catalog.md` to the `knowledge` container, create or update the knowledge source and the knowledge base, and wait until the catalog is indexed. Every step is idempotent, so running the program again is safe and picks up any change you made to the catalog.
6. Create or reuse the **prompt** sub-agents in Foundry.
7. Deploy **Julie** as a hosted agent from the `JulieHosted` source folder.
8. Grant Julie's identity the role it needs on the project.
9. Open an interactive chat with Julie.

The `EnsureAgent(...)` helper implements the **find → decide override → create version** pattern for the two prompt agents:

```csharp
await EnsureAgent(SqlAgent.Name, SqlAgent.GetAgentDefinition(modelDeployment, dbStructure, openApiSpecJson));
await EnsureAgent(MarketingAgent.Name, MarketingAgent.GetAgentDefinition(
    modelDeployment, marketingToolboxEndpoint, knowledgeBaseMcpEndpoint, knowledgeBaseConnectionName));
```

Julie is deployed from source with `CreateAgentVersionFromCodeAsync`:

```csharp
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

ProjectsAgentVersion julieVersion = await agentsClient.CreateAgentVersionFromCodeAsync(
    agentName: julieAgentName,
    filePath: hostedSourcePath,
    metadata: new AgentVersionFromCodeMetadata(julieDefinition));
```

The deployer then polls until the version reaches `active` and routes the agent endpoint to it:

```csharp
await agentsClient.PatchAgentAsync(julieAgentName, new PatchAgentOptions
{
    AgentEndpoint = new AgentEndpointConfiguration
    {
        VersionSelector = new([new FixedRatioVersionSelectionRule(julieVersion.Version, 100)]),
        ProtocolConfiguration = new() { Responses = new ResponsesProtocolConfiguration() }
    }
});
```

Finally, the chat targets the hosted agent endpoint:

```csharp
ProjectResponsesClient responseClient = projectClient.ProjectOpenAIClient
    .GetProjectResponsesClientForAgentEndpoint(julieAgentName);
```

> ⚠️ **Local build output breaks the remote build.** The SDK uploads the folder as-is; a stale `bin/` or `obj/` makes the remote compilation fail with `CS2001`. The deployer deletes both folders before packaging. For the same reason, leftover files from `dotnet new web` (such as a `Properties/` folder) were removed: subfolders are not uploaded, but the build still looks for them and fails with `MSB3030`.

> ⚠️ **Package versions.** The official quickstart pins `Azure.AI.Projects 2.1.0-beta.4`, which is **incompatible** with Agent Framework and produces `NU1605`. Both projects in this lab use `Azure.AI.Projects 3.0.0-beta.2`.

## Identity and permissions of the hosted agent

A hosted agent runs under **its own Microsoft Entra identity**, exposed as `instance_identity.principal_id` on the agent object. That identity starts with **no roles at all**, so Julie cannot even read the definitions of `SqlAgent` and `MarketingAgent` until you grant her access.

Symptom when the role is missing:

```text
HTTP 403: Forbidden
Identity(object id: ...) does not have permissions for
Microsoft.CognitiveServices/accounts/AIServices/agents/read actions.
```

Two things are worth knowing:

| Role | What it grants | Enough for Julie? |
|---|---|---|
| `Foundry Agent Consumer` | only `.../endpoints/interact/action` | ❌ No — Julie still gets 403 on `agents/read` |
| `Foundry User` | `Microsoft.CognitiveServices/*` data actions | ✅ Yes |

- The role must be assigned at the **project** scope (`.../accounts/<account>/projects/<project>`). Assigning it only at the account scope was not enough in practice.
- The `principal_id` **changes every time the agent object is deleted and recreated**, which is exactly what happens when you migrate Julie from `workflow` to `hosted`.

Because of that last point, **the deployer performs the assignment itself** on every run, right after Julie becomes active:

```text
[RBAC] Granting 'Foundry User' to Julie's identity 95c37595-306b-434c-9033-da90333cc2bd...
[RBAC] Role assigned. It may take about a minute to take effect.
```

If your account is not allowed to create role assignments, the deployer does not crash: it prints the exact command to run instead.

```bash
az role assignment create \
  --role "Foundry User" \
  --assignee-object-id <principal-id> \
  --assignee-principal-type ServicePrincipal \
  --scope "/subscriptions/<sub>/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-<suffix>/projects/aip-contosoretail-<suffix>"
```

> 🔐 To let the deployer do this for you, your own account needs **Foundry Project Manager** on the project or **Owner** on the resource group. See `setup.md`.

## Lab steps

### Step 1: Configure appsettings.json

Open `en/labs/foundry/code/agents/JulieAgent/appsettings.json` and replace all `<suffix>` values with the outputs from the deployment:

```json
{
  "FoundryProjectEndpoint": "https://ais-contosoretail-<suffix>.services.ai.azure.com/api/projects/aip-contosoretail-<suffix>",
  "ModelDeploymentName": "gpt-deployment",
  "FunctionAppBaseUrl": "https://func-contosoretail-<suffix>.azurewebsites.net/api",
  "SubscriptionId": "<subscription-id>",
  "ResourceGroupName": "rg-contoso-retail",
  "SearchEndpoint": "https://srch-contosoretail-<suffix>.search.windows.net",
  "StorageAccountName": "stcontosoretail<suffix>",
  "JulieDataMode": "auto"
}
```

All these values are obtained from the deployment script output (or from the portal → AI Foundry resource → **Project settings** → **Overview**). `SubscriptionId` and `ResourceGroupName` are used to grant Julie the **Foundry User** role on the project and to tell Foundry IQ which storage account holds the catalog; they are unrelated to `MarketingAgent`'s Web Search tool, which needs no connection or credentials. `SearchEndpoint` and `StorageAccountName` are the two new values for Foundry IQ: the deployment script prints them as **Search Endpoint** and **Storage Account**.

### Step 2: Ensure Fabric permissions are configured

Before running, confirm that you have already completed the **Manual configuration of permissions in Fabric** section in this document (Parts A and B). If you haven't, the Function App will not be able to execute SQL against the Warehouse and `SqlAgent` will fail.

### Step 3: Make sure the Foundry IQ prerequisites exist

`MarketingAgent` now queries a product catalog, so two things must be in place before you run Julie. If you deployed the infrastructure **after** Foundry IQ was added to the lab, both are already done and you can go straight to Step 4. Otherwise, do the following.

**1. Deploy the Foundry IQ resources.** Run the deployment script again, from the `setup/op-flex` folder. It is idempotent: it keeps what you already have and only adds the search service, the embeddings deployment, the `knowledge` container, the three roles and the project connection.

```powershell
cd /workspaces/multi-agentic-workshop/en/labs/foundry/setup/op-flex
pwsh ./deploy.ps1 -TenantName "<your-temporary-tenant>"
```

The search service tier is the `-SearchSku` parameter: `basic` by default (about US$2.5 per day), or `free` if you do not have another free search service in the subscription. See [Cost and pricing tier](#cost-and-pricing-tier).

> ⏱️ Creating the search service is the slowest part of the deployment. It can take 10 minutes or more; this is normal.

When it finishes, the summary shows two new lines. Copy them to `appsettings.json` (Step 1) if you have not done so:

```text
  Search Service (Foundry IQ): srch-contosoretail-<suffix> [basic]
  Search Endpoint:             https://srch-contosoretail-<suffix>.search.windows.net
```

**2. Give your own user the Foundry IQ roles.** Julie's deployer uploads the catalog and creates the knowledge base **with your identity**. Being Owner is not enough, because the roles that cover these data operations are separate from ownership. Run `assign-role.sh` again: besides *Cognitive Services User* it now assigns *Search Service Contributor*, *Search Index Data Contributor* and *Storage Blob Data Contributor* on the resource group.

```bash
cd /workspaces/multi-agentic-workshop/en/labs/foundry/setup
bash assign-role.sh
```

Wait about a minute for the roles to propagate. If you skip this, the program stops with a clear message that includes the roles you are missing (`[Foundry IQ] Could not upload the catalog (403)...`).

### Step 4: Deploy and run Julie

The local deployer requires the [.NET 10 SDK](setup.md#prerequisites). Foundry also builds and runs the hosted agent on .NET 10 (`dotnet_10`).

From the terminal, at the root of the repository:

```bash
cd /workspaces/multi-agentic-workshop/en/labs/foundry/code/agents/JulieAgent
dotnet run
```

On startup, the program:

1. Downloads the OpenAPI spec from the Function App (may take a few seconds).
2. Creates (or reuses) the Web Search Toolbox.
3. **Prepares the Foundry IQ knowledge base**: uploads the catalog, creates the knowledge source and the knowledge base, and waits for the indexing to finish.
4. Asks whether to recreate `SqlAgent` and `MarketingAgent`. Answer `n` to keep the existing ones. Answer `y` for `MarketingAgent` if it was created before this lab included the catalog: it has to be recreated to receive the new tool.
5. Checks the `kind` of the existing `Julie`. If she is still a `workflow`, it asks permission to delete her, because the `kind` cannot be changed in place.
6. Uploads the `JulieHosted` folder and waits for Foundry to build and provision it.
7. Assigns the `Foundry User` role to Julie's new identity.
8. Opens an interactive chat in the terminal.

Expected output:

```text
[Foundry] Looking for toolbox 'marketing-websearch-toolbox'...
[Foundry] Toolbox 'marketing-websearch-toolbox' already exists, reusing it.
[Foundry IQ] Uploading 'product-catalog.md' (21610 bytes) to stcontosoretail<suffix>/knowledge...
[Foundry IQ] Creating/updating knowledge source 'contoso-catalog-ks'...
[Foundry IQ] Indexing the catalog (chunking + embeddings)...
[Foundry IQ] Indexer inProgress... (1/60)
[Foundry IQ] Catalog indexed: 11 chunks.
[Foundry IQ] Creating/updating knowledge base 'contoso-catalog-kb'...
[Foundry IQ] Knowledge base 'contoso-catalog-kb' is ready.
[Foundry] Searching for agent 'SqlAgent'...
[Foundry] Agent 'SqlAgent' found
[Foundry] Delete 'SqlAgent' and recreate it from scratch? (y/N): n
[Foundry] Keeping existing 'SqlAgent'.
...
[Foundry] Agent 'Julie' not found. A new one will be created.
[Foundry] Uploading Julie hosted agent source from .../JulieHosted...
[Foundry] Julie version 1 created. Waiting for provisioning...
[Foundry] Provisioning status: creating (1/60)
[Foundry] Provisioning status: creating (2/60)
[Foundry] Provisioning status: active (3/60)
[Foundry] Julie endpoint routed to version 1
[RBAC] Granting 'Foundry User' to Julie's identity 95c37595-...
[RBAC] Role assigned. It may take about a minute to take effect.

[Foundry] All agents are ready.

=== Chat with Julie (type 'exit' to quit) ===
```

> ⏱️ The first deployment takes a few minutes because Foundry compiles the project remotely. Subsequent runs with unchanged source are much faster.

> 💡 The Foundry IQ lines are repeated on every run, and that is intentional: if you edit `product-catalog.md`, the next run uploads it and re-indexes it, so the agent sees the change without any other step.

### Step 5: Verify the role assignment

```bash
az role assignment list \
  --scope "/subscriptions/<sub>/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-<suffix>/projects/aip-contosoretail-<suffix>" \
  --query "[?roleDefinitionName=='Foundry User'].{principal:principalId, role:roleDefinitionName}" -o table
```

Julie's `principal_id` must appear in the list. If it does not, run the `az role assignment create` command from the previous section.

### Step 6: Explore the knowledge base

Before testing the whole flow, look at what Foundry IQ built from the catalog. This is the best moment to understand what the agent will "see".

**1. See it in the Azure portal.** Open the resource group → the search service `srch-contosoretail-<suffix>` (type *Foundry IQ (Azure AI Search)*) and check:

| Where in the portal | What you should see |
|---|---|
| **Agentic retrieval** → **Knowledge sources** | `contoso-catalog-ks`, of kind *Azure Blob* |
| **Agentic retrieval** → **Knowledge bases** | `contoso-catalog-kb`, with the source above and *minimal* retrieval reasoning effort |
| **Search management** → **Indexers** | `contoso-catalog-ks-indexer`, last run *Success* |
| **Search management** → **Indexes** | `contoso-catalog-ks-index`, with the catalog split into **11 chunks** |

Notice that you did not create the index, the indexer or the skillset: the knowledge source generated all of them (open **Data sources** and **Skillsets** too). That is the value of the higher-level API.

**2. Query the generated index yourself.** Open **Search management** → **Indexes** → `contoso-catalog-ks-index` → **Search explorer** and search for `Road Bikes`, then `Camping Stoves`, then `Garden Tools`. For the first two the passages of the catalog come back; for the last one nothing relevant does, because the catalog has no such category. That is the raw material `MarketingAgent` gets, and the reason why it does not invent a product.

> ℹ️ The knowledge base is configured with `minimal` retrieval reasoning effort, which accepts search *intents* instead of chat messages. That is why this step queries the index with Search explorer and the next one tests the knowledge base through the agent, which is how it is meant to be consumed.

**3. Look at the agent's tools.** In the Foundry portal → your project → **Agents** → `MarketingAgent`, open its definition. It lists two MCP tools: `marketing-websearch` (the Toolbox) and `contoso-catalog` (the knowledge base, with the `knowledge_base_retrieve` tool). In the playground, ask:

```text
Customer: Laura Mendez. Favorite category: Camping Stoves.
```

The agent calls both tools and answers with an event and the stoves of the catalog with their prices. Then ask for `Garden Tools` and notice that it writes the message without recommending any product.

> ⏱️ In the playground, a message takes 15–25 seconds: the agent makes two tool calls (web and catalog) before writing. In the playground you will also see the citation markers (`【8:0†source】`) that Julie removes from the final e-mail.

### Step 7: Test the end-to-end flow

Type a prompt describing the customer segment for the campaign. For example:

```text
Create a campaign for customers who have purchased bicycles
```

```text
Generate a campaign for customers whose favorite category is Clothing
```

The graph runs in order: `query-customers` gets the segment, `write-campaign` asks `MarketingAgent` for one message per customer:

```json
{
  "campaignName": "Contoso Retail campaign",
  "dataSource": "fabric",
  "isDemoData": false,
  "warning": null,
  "messageCount": 2,
  "messages": [
    {
      "to": "ana.torres@example.com",
      "subject": "Ana, news about Road Bikes",
      "body": "Hi Ana Torres, the 2026 Tour de France ran this summer... take a look at our Contoso Outdoor Road-150 at $3,578.27 ... or the Road-450 at $1,457.99..."
    },
    {
      "to": "luis.garcia@example.com",
      "subject": "Luis, news about Jerseys",
      "body": "Hi Luis Garcia, cycling apparel is evolving fast... we recommend our Long-Sleeve Logo Jersey from $49.99 and our Short-Sleeve Classic Jersey from $53.99..."
    }
  ]
}
```

> ✅ The two bodies are **different**: one talks about road bikes and recommends two bike models, the other about cycling clothing and recommends two jerseys, because each came from its own `MarketingAgent` call with that customer's category. Every product name and price comes from `product-catalog.md`: check them against the file.

> ✅ The bodies are plain text. `MarketingAgent` writes citation markers (`【6:0†source】`) next to the facts it takes from the web and from the catalog, and `WriteCampaign` removes them before building the e-mail.

**Without Fabric configured**, the run still succeeds. This is real output from the lab environment (`JULIE_DATA_MODE=demo`, prompt *Create a campaign for customers who have purchased bicycles*):

```json
{
  "campaignName": "Contoso Retail campaign (DEMO DATA)",
  "dataSource": "demo",
  "isDemoData": true,
  "warning": "JULIE_DATA_MODE=demo: Fabric SQL was not queried. These customers are fictional. They were filtered to the 'Bikes' segment.",
  "messageCount": 1,
  "messages": [
    {
      "to": "ana.torres@example.invalid",
      "subject": "Ana, news about Bikes",
      "body": "Hi Ana Torres, ... early-2027 events like the Rattlesnake Gravel Grind in Texas and the True Grit Epic in Utah are perfect inspiration ... we recommend our Contoso Outdoor Road-250 performance road bike at $2,443.35 ... and the versatile Mountain-300 at $1,079.99 ..."
    }
  ]
}
```

The demo customers use the generic categories *Bikes*, *Clothing*, *Accessories* and *Components*. The catalog groups its products under those same families (see its *Catalog overview*), so even the fictional customers receive real recommendations. With real data, `FavoriteCategory` is the exact category of the database (*Road Bikes*, *Helmets*...), and the catalog has a section for each one.

The marketing half works exactly as it would with real data, while `dataSource`, `isDemoData` and `warning` make it impossible to mistake the result for real customers.

With `JULIE_DATA_MODE=real` the same situation fails instead, with status `Failed` and the full `SqlExecutor` error, which is what you want while diagnosing the connection.

> ⏱️ Each customer takes about 15–25 seconds, because `MarketingAgent` calls Web Search and the catalog before writing. A segment with many customers takes proportionally longer: the loop is sequential.

### Lab validation

The lab is considered complete when:

- [ ] `SqlAgent`, `MarketingAgent` and `Julie` appear in the Foundry portal (AI Foundry → your project → **Agents**).
- [ ] `Julie` is listed as a **hosted** agent with an `active` version.
- [ ] Julie's identity holds the `Foundry User` role on the project.
- [ ] The agent logs show the DOT graph printed at startup, with the two nodes.
- [ ] The deployer printed `[Foundry IQ] Catalog indexed: 11 chunks.` and `Knowledge base 'contoso-catalog-kb' is ready.`
- [ ] In the Azure portal, the search service shows the knowledge source `contoso-catalog-ks`, the knowledge base `contoso-catalog-kb` and an indexer whose last run succeeded.
- [ ] `MarketingAgent` lists two MCP tools: `marketing-websearch` and `contoso-catalog`.
- [ ] A campaign prompt returns one message **per customer**, each about that customer's own category.
- [ ] Each message recommends **products and prices that exist in `product-catalog.md`**, and contains no citation markers.
- [ ] Asking `MarketingAgent` about a category that is not in the catalog (*Garden Tools*) produces a message **without any invented product**.
- [ ] With Fabric configured, the answer carries `"dataSource": "fabric"`.
- [ ] Without Fabric, the run still succeeds and carries `"isDemoData": true` plus a warning — nothing is passed off as real.

---

## Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| `[Foundry IQ] Could not upload the catalog (403)` or `Could not create the knowledge source (403)` | Your user lacks the Foundry IQ roles: *Owner* does not include the roles for these data operations | Run `assign-role.sh` ([Step 3](#step-3-make-sure-the-foundry-iq-prerequisites-exist)) and wait ~1 minute |
| `Set SearchEndpoint and StorageAccountName in appsettings.json` | The two new values are still placeholders | Copy `Search Endpoint` and `Storage Account` from the deployment summary ([Step 1](#step-1-configure-appsettingsjson)) |
| Upload fails with `ContainerNotFound` or the search host does not resolve | The infrastructure was deployed before Foundry IQ was added | Run `deploy.ps1` again ([Step 3](#step-3-make-sure-the-foundry-iq-prerequisites-exist)) |
| Deployment fails with `ServiceQuotaExceeded` on the search service | You used `-SearchSku free` and the subscription already has a free search service | Deploy with the default `basic`: `-SearchSku basic` |
| `[Foundry IQ] The indexer finished with status 'transientFailure'...` | The search service identity cannot read the Blob or call the embeddings model yet (roles still propagating) | Wait a minute and run `dotnet run` again; check that the embeddings deployment exists and has quota |
| Julie's messages recommend no product at all | `MarketingAgent` was created before it had the catalog tool | Run `dotnet run` and answer `y` to recreate `MarketingAgent` |
| Messages recommend products that are not in the catalog | The prompt lost the "Recommend ONLY products returned by the catalog" rule, or you changed the catalog without running the deployer again | Restore the rule; run `dotnet run` so that the edited catalog is re-indexed |
| The e-mail bodies contain `【6:0†source】` | Julie's `CitationMarker` cleanup was removed | Restore the `CitationMarker.Replace(...)` in `WriteCampaign` and run `dotnet run` to deploy a new Julie version |
| The answer comes back **empty** but nothing failed | `includeWorkflowOutputsInResponse` left at its default `false` | Set it to `true` in `AsAIAgent(...)` |
| `Workflow does not support ChatProtocol` | The start node only accepts `List<ChatMessage>` | Derive the start node from `ChatProtocolExecutor`, which also handles `TurnToken` |
| The campaign appears **twice** in one answer | An agent node forwarded its incoming messages, so the graph ran for the user turn and again for the answer | Wrap the agent inside a node, or set `ForwardIncomingMessages = false` |
| Every customer gets the same generic text | `MarketingAgent` is being called once for the whole segment | Call it inside the loop, once per customer, as `WriteCampaign` does |
| `"isDemoData": true` unexpectedly | Fabric SQL is unreachable and `JULIE_DATA_MODE=auto` fell back | Read the `warning` field; set `JULIE_DATA_MODE=real` to see the raw failure |
| Status `Failed` mentioning `SqlExecutor` | Fabric SQL is not configured **and** `JULIE_DATA_MODE=real` | Complete the Fabric section, or switch back to `auto` to keep the lab running |
| A custom node between two agent nodes is skipped | Not supported by the graph API | Wrap each agent inside a node of your own instead |
| `HTTP 424 session_not_ready` | The container crashed at startup | Keep the graph construction inside the `try/catch` that falls back to the one-node error workflow |
| `HTTP 403 ... agents/read` | Julie's identity has no role, or only `Foundry Agent Consumer` | Assign `Foundry User` at the **project** scope and wait ~1 minute |
| Status `Failed` mentioning `SqlExecutor` | The Fabric SQL connection is not configured | Complete the Fabric permissions section and the Function App settings |
| Remote build fails with `CS2001` | A local `bin/` or `obj/` was uploaded | The deployer deletes them; do not re-create them between the build and the upload |
| Remote build fails with `MSB3030` | The project references a subfolder that is not uploaded (for example `Properties/`) | Remove the leftover files generated by `dotnet new web` |
| `NU1605` package downgrade | `Azure.AI.Projects 2.1.0-beta.4` from the quickstart | Use `3.0.0-beta.2` in both projects |
| `CS8802` multiple entry points | `JulieHosted` nested inside `JulieAgent` | Keep `JulieHosted` as a sibling folder |
| Julie cannot change from workflow to hosted | The `kind` of an agent is immutable | Let the deployer delete and recreate the agent object |

---

## Challenges

### Challenge 1: Improve the MarketingAgent prompt for current campaigns

#### Context

When testing Julie's flow, MarketingAgent may generate messages based on outdated news or events (for example, events from previous years). This happens because the current prompt does not instruct Web Search to filter by date, nor does it tell the agent to discard old results.

#### Objective

Ensure that MarketingAgent **always** generates marketing messages based on current or upcoming events, never on events that have already passed.

#### Part A — Iterate the prompt in the Playground

1. Open the **Azure AI Foundry** portal at [https://ai.azure.com](https://ai.azure.com).
2. Navigate to your project and open the **Agents** section.
3. Locate the **MarketingAgent** agent and open it.
4. In the **Instructions** panel, modify the prompt to solve the outdated events problem.
5. Use the **Chat** panel in the playground to test iteratively. Send messages like:
   - `"Generate a marketing message for John Smith, whose favorite category is Bikes"`
   - `"Generate a message for Maria López, category Clothing"`
6. Iterate the prompt until **all** responses reference current or upcoming events.

> 💡 **Tip:** The playground allows you to modify and test the prompt immediately, without recompiling or redeploying. Use it to experiment quickly.

#### Part B — Bring the improved prompt to the code

Once you have a prompt that works correctly in the playground:

1. Copy the final instructions from the playground.
2. Open the `MarketingAgent.cs` file in the `JulieAgent` project.
3. Replace the contents of the `Instructions` property with the improved prompt.
4. Run `dotnet run` and overwrite MarketingAgent when prompted.
5. Verify that the behavior is identical to what you validated in the playground.

#### Success criteria

- In the playground, MarketingAgent generates messages that only reference current or upcoming events.
- The same prompt, transferred to the code, produces the same result when running Julie end-to-end.

---

### Challenge 2: Create a no-code agent with Code Interpreter

#### Context

Azure AI Foundry offers a visual **no-code/low-code** experience for creating agents directly from the portal. In addition to Web Search (which we already use in `MarketingAgent`), Foundry offers other integrated tools. In this challenge you will use **Code Interpreter** — a tool that allows the agent to write and execute Python code to analyze data, perform calculations, and generate charts.

#### Objective

Create an agent called **"SalesAnalyst"** from the Azure AI Foundry visual interface that analyzes Contoso Retail sales data and generates visualizations.

#### Steps

1. Open the **Azure AI Foundry** portal at [https://ai.azure.com](https://ai.azure.com).
2. Navigate to your project (`aip-contosoretail-<suffix>`).
3. In the side menu, go to **Agents**.
4. Click **+ New Agent**.
5. Configure the agent:
   - **Name:** `SalesAnalyst`
   - **Model:** Select `gpt-deployment`
   - **Instructions:** Copy and paste the following instructions:

```text
You are SalesAnalyst, a sales data analyst for Contoso Retail.

Your role is to receive sales data (as text, CSV, or as a description),
analyze it, and generate useful insights for the commercial team.

Capabilities:
1. When you receive sales data, use Code Interpreter to:
   - Calculate totals, averages, and trends.
   - Generate bar, line, or pie charts as appropriate.
   - Identify the best-selling products or categories.
2. Present the results clearly and in an executive format.
3. If the user uploads a CSV file, analyze it automatically.

Rules:
- Always respond in English.
- Generate charts whenever the data allows it.
- Always include an executive text summary in addition to the chart.
- Use professional colors in visualizations.
```

6. In the **Tools** section, click **+ Add tool**.
7. Select **Code Interpreter**.
8. Click **Save** (or **Create**).

#### Testing

Use the **Chat** panel to test with these conversations:

a. `"I have these sales by category: Bikes $45,000, Clothing $12,000, Accessories $8,500, Components $23,000. Generate a pie chart and tell me which category is the strongest."`

b. `"Compare Q1 vs Q2 sales: Q1 — Bikes: 120 units, Clothing: 340, Accessories: 210. Q2 — Bikes: 155, Clothing: 290, Accessories: 380. Generate a comparative chart and analyze the trend."`

c. `"Calculate the percentage growth of each category between Q1 and Q2 and rank them from highest to lowest growth."`

#### Success criteria

- The agent generates **Python code** that executes within the conversation.
- Responses include **charts** visible directly in the chat.
- The agent provides an **executive summary** in English along with each visualization.
- The **Code Interpreter** tool appears as enabled in the agent configuration.

#### Reflection

- How does Code Interpreter differ from the other tools (Web Search, OpenAPI)?
- What types of business tasks could you automate with an agent that executes code?
- Compare the experience of creating this agent visually vs. the programmatic creation of the previous agents:
  - What advantages does each approach have?
  - What limitations does the no-code approach have that the SDK doesn't?
