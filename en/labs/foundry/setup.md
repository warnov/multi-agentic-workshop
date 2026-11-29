# Microsoft Foundry — Multi-Agent Workshop

## Introduction

This section of the workshop covers the **reasoning and execution layer** of the Contoso Retail multi-agent architecture, implemented on **Microsoft Foundry**. This is where the intelligent agents are built: they interpret data and plan actions (executing some of them) based on the information produced by the data layer (Microsoft Fabric).

### Agents in this layer

| Agent | Role | Description |
|-------|------|-------------|
| **Anders** | Executor Agent | Receives requests for operational actions (such as generating reports or rendering orders) and executes them by interacting with external services like the `FxContosoRetail` Azure Function. Type: `kind: "prompt"` with an OpenAPI tool. |
| **Julie** | Planner Workflow | Orchestrates personalized marketing campaigns. Receives a customer segment description and runs a two-step workflow: (1) asks **SqlAgent** for the customers in the segment (it generates the T-SQL and runs it against Fabric through the **Function App OpenAPI** tool), (2) asks **MarketingAgent** (with Web Search and the Contoso product catalog in Foundry IQ) for a message per customer that recommends real products, and organizes the result as a JSON email campaign. Type: `kind: "hosted"`, built with the Microsoft Agent Framework. |

### Overall architecture

The Foundry layer sits at the center of the three-layer architecture:

```
┌─────────────────────┐
│   Copilot Studio    │  ← Interaction layer (Charles, Bill, Ric)
├─────────────────────┤
│  Microsoft Foundry  │  ← Reasoning layer (Anders, Julie) ★
├─────────────────────┤
│  Microsoft Fabric   │  ← Data layer (Mark, Amy)
└─────────────────────┘
```

The Anders and Julie agents use GPT-5.1 models deployed in Azure AI Services to reason about business information. Anders directly consumes the `FxContosoRetail` API via an OpenAPI tool. Julie is a hosted agent whose code runs a multi-agent workflow: she asks **SqlAgent** for the customers (it generates the T-SQL and runs it against Fabric through a Function App OpenAPI tool) and **MarketingAgent** for a personalized message per customer (with Web Search and a product catalog served by Foundry IQ), and the order of the steps is fixed by the workflow.

---

## Infrastructure setup

Before starting the labs, each participant must deploy the Azure infrastructure into their own subscription. The process is automated with Bicep and a PowerShell script.

### Prerequisites

- **Azure CLI** installed and up to date ([install](https://aka.ms/installazurecli))

- **.NET 10 SDK (LTS)** installed ([download](https://dotnet.microsoft.com/download/dotnet/10.0)). Run `dotnet --version` from `en/labs/foundry` and confirm it returns `10.0.xxx`. For local Functions testing, install the current [Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local#install-the-azure-functions-core-tools).

- **PowerShell 7+** (required on all operating systems, including Windows)
  - Windows: `winget install Microsoft.PowerShell` or [download MSI](https://aka.ms/powershell-release?tag=stable)
  - Linux: [instructions](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-linux)
  - macOS: `brew install powershell/tap/powershell` or [instructions](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-macos)
  > ⚠️ **Important:** Run the scripts from `pwsh` (PowerShell 7), **not** from `powershell` (5.1). PowerShell 5.1 is not supported.
  
- **ExecutionPolicy** configured (Windows only): To be able to run scripts from an external source such as GitHub, you need to enable this option. Open `pwsh` as administrator and run:
  
  ```powershell
  Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser
  ```
  
  ✅ This is only required once.
  
- An active **Azure subscription** where you hold **Owner**, or **Contributor** together with **User Access Administrator**. The deployment creates role assignments for the Function App managed identity, and Contributor on its own cannot create them.

- The connection and database values from Microsoft Fabric. To obtain them, follow [this](./setup/sql-parameters.md) guide.


### ↗️ Deployment

To deploy the resources required for these labs, we have prepared Bicep and PowerShell scripts that automate the process without needing to manually create resources through the Azure or Foundry portal.

These scripts can be run from your local machine. However, to perform actions, you need to authenticate your local session with Azure to obtain the necessary permissions. Therefore, you must start by signing in to Azure from the terminal.

1. **Open a terminal in VS Code:** use the menu **Terminal → New Terminal** or the shortcut <kbd>Ctrl</kbd>+<kbd>`</kbd>.

2. **Sign in with Azure CLI:**

   ```bash
   az login
   ```
   This will open the browser so you can authenticate with the Azure account assigned to you for the lab. Once completed, the terminal will display the list of available subscriptions.

3. **Verify the active subscription:**

   ```bash
   az account show --output table
   ```
   Confirm that the subscription shown is the correct one for the workshop. If you need to change it:
   
   ```bash
   az account set --subscription "subscription-name-or-id"
   ```

### Running the Script

Once you have confirmed the login with the user corresponding to your Azure subscription, run:

```bash
cd en/labs/foundry/setup/op-flex
pwsh ./deploy.ps1
```

> **Updating an existing workshop deployment?** Run the same setup script again with the same resource group and deployment options. The resource group keeps its suffix, so the script updates the same resources. It updates the Function App stack and publishes the .NET 10 ZIP in one run. Publishing only the ZIP to an app still configured for .NET 8 is not enough.

After this, the script will interactively prompt you for your deployment parameters. Press **Enter** to accept the default value for location and resource group. Here is an example of a full run:

```text
Press Enter for default.
Location [eastus]: 
ResourceGroupName [rg-contoso-retail]: 
Do you want to configure the Fabric SQL connection for Lab04 now? (y/N): y
FabricWarehouseSqlEndpoint (no protocol, no port): kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
FabricWarehouseDatabase: retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

The following confirmation will be shown:

```text
========================================
 Multi-Agent Workshop - Deployment
 Plan: Flex Consumption (FC1 / Linux)
========================================

  Location:       eastus
  Resource Group: rg-contoso-retail
  Fabric SQL:     kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
  Fabric DB:      retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

After this, you will start seeing the deployment progress and be informed about the resources being created. In less than 10 minutes your working environment should be fully ready.

---

> 👁️ **Review the output.** When the script finishes, it displays the names and URLs of all created resources. Take note of these values — you will need them in the labs!

> **Note:** If you do not provide the Fabric parameters, the deployment **does not fail**. It skips the SQL connection configuration and shows a warning to configure it manually later. The SQL connection is only needed for Lab 4 (Julie) and the `SqlExecutor` Function App.

---

### Verification

After the deployment, verify that the resources were created correctly:

```bash
az resource list --resource-group rg-contoso-retail --output table
```

---

The output should contain the following resources (names may vary):

| Resource            | Name                          | Description                                                  |
| ------------------- | ----------------------------- | ------------------------------------------------------------ |
| Storage Account     | `stcontosoretail{suffix}`     | Storage for the Function App                                 |
| App Service Plan    | `asp-contosoretail-{suffix}`  | Hosting plan: Flex for Azure Functions                       |
| Function App        | `func-contosoretail-{suffix}` | Contoso Retail API (.NET 10, dotnet-isolated)                |
| Foundry Resource    | `ais-contosoretail-{suffix}`  | Unified Foundry resource (AI Services + project management) with GPT-5.1 model deployed |
| Foundry Project     | `aip-contosoretail-{suffix}`  | Working project inside the Foundry Resource                  |
| Search service (Foundry IQ) | `srch-contosoretail-{suffix}` | Serves the product catalog to `MarketingAgent` (Lab 4). Tier set with `-SearchSku`, `basic` by default |

> 💰 **Foundry IQ adds one billable resource.** With the default `basic` tier it costs about US$2.5 per day while it exists. To avoid the cost you can deploy with `-SearchSku free`, but a subscription allows only **one** free search service: if you already have one, the deployment fails with `ServiceQuotaExceeded`, so use the default. Delete the resource group when you finish the workshop.

> **Note:** The `{suffix}` is a unique 5-character identifier. The setup script generates it at random when it creates the resource group and keeps it in the group's `suffix` tag, so running the script again on the same group updates the same resources. This ensures resource names do not collide between participants.

> **Starting over?** Delete the **whole** resource group and run the script again: it creates the group with a new suffix, so every resource gets a new name. Do not delete only the Foundry resource and recreate it with the same name: Julie (a hosted agent) does not work on a Foundry resource created again with the name of a deleted one. See [Microsoft Foundry cleanup and redeployment](setup/foundry-troubleshooting.md).

> **Note:** The Web Search Toolbox and the Foundry IQ knowledge base used by `MarketingAgent` do not appear here: they are not ARM resources, they are created automatically when `JulieDeployer` runs (a data-plane call, same as agent creation).

### RBAC permissions for Microsoft Foundry

For agents to be created and run in Microsoft Foundry, your user needs the **Cognitive Services User** role on the AI Services resource. This role includes the data action `Microsoft.CognitiveServices/*` required for agent operations. Without it, you will get a `PermissionDenied` error when trying to create agents.

Run the following commands to assign the role (replace `{suffix}` with your 5-character suffix):

```bash
# Assign the Cognitive Services User role on the AI Services resource to your own user
az role assignment create --assignee "$(az account show --query user.name -o tsv)" --role "Cognitive Services User" --scope "/subscriptions/$(az account show --query id -o tsv)/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-{suffix}"
```

> **Note:** If you do not know the exact resource name, you can look it up with:
> ```bash
> az cognitiveservices account list --resource-group rg-contoso-retail --query "[].name" -o tsv
> ```
>
> RBAC propagation can take up to 1 minute. Wait before attempting to create agents.

### Additional permissions for hosted agents (Lab 4)

From **Lab 4** onwards, Julie is deployed as a **hosted agent**. A hosted agent runs under its own Microsoft Entra identity, and that identity must be granted the **Foundry User** role on the project before it can reach the `SqlAgent` and `MarketingAgent` prompt agents.

The Julie deployer creates that role assignment for you, so **your own user needs to be able to create role assignments**:

- **Foundry Project Manager** at the project scope, or
- **Owner** on the `rg-contoso-retail` resource group.

```bash
az role assignment create --assignee "$(az account show --query user.name -o tsv)" --role "Foundry Project Manager" --scope "/subscriptions/$(az account show --query id -o tsv)/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-{suffix}/projects/aip-contosoretail-{suffix}"
```

> If you cannot obtain these permissions, the deployer does not fail: it prints the exact `az role assignment create` command so an administrator can run it on your behalf. See Lab 4 for details.

### Additional permissions for Foundry IQ (Lab 4)

`MarketingAgent` recommends products from a catalog served by Foundry IQ. The Julie deployer uploads the catalog and creates the knowledge base **with your own identity**, which needs three more roles on the `rg-contoso-retail` resource group. Being Owner does not include them, because they cover data operations: **Search Service Contributor**, **Search Index Data Contributor** and **Storage Blob Data Contributor**.

The `setup/assign-role.sh` script assigns them together with *Cognitive Services User*. Run it once the deployment has finished (it is safe to run again):

```bash
cd en/labs/foundry/setup
bash assign-role.sh
```

The identities of the services involved (the search service and the Foundry project) receive their roles from the Bicep template.

---

## Code structure

```
labs/foundry/
├── README.md                              ← This file
├── lab03-anders-executor-agent.en.md      ← Lab 3: Anders Agent
├── lab04-julie-planner-agent.en.md       ← Lab 4: Julie Agent
├── setup/
│   ├── op-flex/                           ← ⭐ Recommended option (Flex Consumption / Linux)
│   │   ├── main.bicep
│   │   ├── storage-rbac.bicep
│   │   └── deploy.ps1
│   └── op-consumption/                    ← Classic option (Consumption Y1 / Windows; see es/ folder)
└── code/
    ├── api/
    │   └── FxContosoRetail/               ← Azure Function (API)
    │       ├── FxContosoRetail.cs          ← Endpoints: HelloWorld, OrdersReporter, SqlExecutor
    │       ├── Program.cs
    │       ├── Models/
    │       └── ...
    ├── agents/
    │   ├── AndersDeployer/                ← Console App: Anders Agent (kind: prompt + OpenAPI tool)
    │   │   └── ms-foundry/
    │   │       ├── Program.cs
    │   │       └── appsettings.json
    │   ├── JulieDeployer/                 ← Console App: deploys the agents + chat with Julie
    │   │   ├── Program.cs                 ← Creates the Toolbox and the Foundry IQ knowledge base, creates SqlAgent/MarketingAgent, deploys Julie, grants RBAC
    │   │   ├── SqlAgent.cs                ← Sub-agent: generates T-SQL from natural language
    │   │   ├── MarketingAgent.cs           ← Sub-agent: generates messages with Web Search (Toolbox) and the product catalog (Foundry IQ)
    │   │   ├── db-structure.txt            ← DB DDL injected into SqlAgent
    │   │   └── appsettings.json
    │   └── JulieHosted/                   ← Julie herself (kind: hosted, Microsoft Agent Framework)
    │       ├── Program.cs                 ← Orchestration in code, Responses protocol
    │       ├── hosted.csproj
    │       └── appsettings.json
    └── tests/
        ├── bruno/                         ← Bruno collection (REST client)
        │   ├── bruno.json
        │   ├── OrdersReporter.bru
        │   └── environments/
        │       └── local.bru
        └── http/
            └── FxContosoRetail.http       ← .http file (VS Code REST Client)
```

---

## Labs

| Lab   | File                                                          | Description                                                  |
| ----- | ------------------------------------------------------------- | ------------------------------------------------------------ |
| Lab 3 | [Anders — Executor Agent](lab03-anders-executor-agent.en.md) | Create the executor agent that generates reports and interacts with Contoso Retail services. |
| Lab 4 | [Julie — Planner Agent](lab04-julie-planner-agent.en.md)     | Create the marketing campaign orchestrator agent using the workflow pattern with sub-agents (SqlAgent, MarketingAgent), an OpenAPI tool, Web Search and a product catalog served by Foundry IQ. |

---

## 

## Next step

Once the setup is complete, continue with [Lab 3 — Anders (Executor Agent)](lab03-anders-executor-agent.en.md).
