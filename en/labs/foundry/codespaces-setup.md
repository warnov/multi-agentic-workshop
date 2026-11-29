# Microsoft Foundry — Intro and Infrastructure Setup

## Introduction

This section of the workshop covers the **reasoning and execution layer** of Contoso Retail's multi-agent architecture, implemented on **Microsoft Foundry**. This is where the intelligent agents are built: they interpret data and plan actions (executing some of them) based on the information produced by the data layer (Microsoft Fabric).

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

## Setup with GitHub Codespaces

> 💡 **Prefer working on your local machine?** See [setup.md](setup.md) for manual installation instructions with Azure CLI, .NET, and PowerShell 7.

GitHub Codespaces provides a complete cloud-based development environment, pre-configured with all the necessary tools. You don't need to install anything on your machine — just a browser and access to the GitHub repository.

> [!IMPORTANT]
> **Requirement: GitHub account**
> To use GitHub Codespaces you need a GitHub account. If you don't have one yet, you can create a free account following the instructions at [https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github](https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github).

### What's included in the environment?

| Tool | Pre-installed |
|---|---|
| .NET 10 SDK (LTS) | ✅ |
| Azure CLI (latest version) | ✅ |
| PowerShell 7+ | ✅ |
| C# Dev Kit (VS Code extension) | ✅ |
| Bicep (VS Code extension) | ✅ |
| REST Client (VS Code extension) | ✅ |

---

### Step 1: Access the repository on GitHub

1. Open your browser and navigate to the workshop GitHub repository URL provided by your instructor.
2. Sign in to GitHub.

---

### Step 2: Create the Codespace

1. On the repository home page, click the green **`< > Code`** button.
2. Select the **Codespaces** tab.
3. Click **"Create codespace on master"**.

   > 💡 If you see an option to choose the machine type, the **2-core** option is more than enough for this workshop.

4. Wait **2 to 4 minutes** while GitHub builds the environment. You will see a loading screen with build logs. **This only happens the first time** — subsequent sessions start in seconds because the environment is saved.

5. When the environment is ready, **VS Code will open in the browser** with all repository files already available in the left panel. If the browser connection is problematic, you can launch the Codespace in your local VS Code from the Code section of the repo on GitHub:  
   ![Instructions to open Codespace in local VS Code](../../../assets/codespaces-instructions.png)

> 💡 **Prefer VS Code desktop?** If you have VS Code installed with the **GitHub Codespaces** extension, click the `><` icon (bottom-left corner) → *Connect to Codespace* to connect from local VS Code without losing the cloud environment.

---

### Step 3: Verify the environment is ready

> **Reusing a Codespace?** Run **Codespaces: Rebuild Container** from the Command Palette to pick up the .NET 10 image. In Azure Cloud Shell, check the installed SDK from the Foundry folder first; use Codespaces or local setup if the .NET 10 SDK is not available.

> [!NOTE]
> **The commands in this guide are written for bash.** The Codespace terminal is a bash (Linux) shell, so you can copy and paste them as they are. The PowerShell scripts (`.ps1`) are launched from that same bash terminal with `pwsh`, so you never need to switch shells. If you use Azure Cloud Shell instead, select the **Bash** environment.

Open the integrated terminal with <kbd>Ctrl</kbd>+<kbd>`</kbd> (or **Terminal → New Terminal**) and run the following three commands to confirm everything is installed:

```bash
cd en/labs/foundry
dotnet --version
```
You should see something like `10.0.xxx`.

```bash
az version
```
You should see the installed Azure CLI version (JSON with `"azure-cli": "2.x.x"`).

```bash
pwsh --version
```
You should see `PowerShell 7.x.x`.

If all three respond correctly, restore the workshop .NET dependencies:

```bash
dotnet restore code/workshop-multi-agentic.sln
dotnet restore code/api/FxContosoRetail/FxContosoRetail.csproj
cd ../../..
```

The second command restores the Function App on its own: `Azure.Functions.Sdk` prepares the Functions extensions only when that project is restored directly, not through the solution.

The environment is ready for the next steps.

---

### Step 4: Authenticate with Azure

> ℹ️ **Your unique resource suffix is generated automatically.** The script creates it at random when it creates the resource group and keeps it in the group's `suffix` tag. You don't need to enter any tenant number or manual identifier.

---

In the Codespace terminal, run:

```bash
az login --use-device-code
```

> ⚠️ It is important to use `--use-device-code` in Codespaces. The normal flow (`az login`) tries to open a local browser from the remote server, which does not work correctly in this environment. Remember to open the authentication URL in your local browser, where you are logged in with your lab account created for the workshop (the one ending in `@azurehol<number>.com`).

You will see output similar to this:

```
To sign in, use a web browser to open the page https://microsoft.com/devicelogin
and enter the code XXXXXXXX to authenticate.
```

Follow these steps:
1. Open `https://microsoft.com/devicelogin` in your browser (in a new tab).
2. Enter the 8-character code shown in the Codespace terminal.
3. Select the **workshop Azure account** (the one ending in `@azurehol<number>.com`).
4. Authorize access when prompted.
5. Return to the Codespace terminal — within a few seconds you will see the list of available subscriptions.

Verify that the active subscription is correct:

```bash
az account show --output table
```

If you need to change it:

```bash
az account set --subscription "subscription-name-or-id"
```

---

### Step 5: Obtain the Microsoft Fabric parameters

For Lab 4 (Julie/SqlAgent), you will need two values from the Fabric Warehouse:

- **FabricWarehouseSqlEndpoint**: SQL endpoint of the Warehouse, without `tcp://` or port. Example: `xyz.datawarehouse.fabric.microsoft.com`
- **FabricWarehouseDatabase**: exact full name of the database.

To obtain them from the Fabric portal, follow the [sql-parameters.md](./setup/sql-parameters.md) guide.

> **Note:** If you don't have these values yet, you can skip them. The deployment will continue without them and the rest of the infrastructure will be created correctly. You can configure the SQL connection manually later from the Azure portal.

---

### Step 6: Run the deployment script

In the Codespace terminal, navigate to the script folder:

```bash
cd /workspaces/multi-agentic-workshop/en/labs/foundry/setup/op-flex
```

Run the deployment script (using `pwsh` to start PowerShell 7):

```bash
pwsh ./deployFromAzure.ps1
```

The script will only ask for optional parameters. Press <kbd>Enter</kbd> to accept the default values for `Location` and `ResourceGroupName`:

```
Press Enter for default.
Location [eastus]:
ResourceGroupName [rg-contoso-retail]:
Do you want to configure the Fabric SQL connection for Lab04 now? (y/N): y
FabricWarehouseSqlEndpoint (no protocol, no port): kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
FabricWarehouseDatabase: retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

You will see the plan confirmation before execution begins:

```
========================================
 Multi-Agent Workshop - Deployment
 Plan: Flex Consumption (FC1 / Linux)
 Mode: Azure Cloud Shell
========================================

  Subscription:   My Azure Subscription (xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx)
  Suffix:         ab3f2
  Location:       eastus
  Resource Group: rg-contoso-retail
  Fabric SQL:     kqbvkknqlijebcyrtw2rgtsx2e-...
  Fabric DB:      retail_sqldatabase_...
```

You will then see the deployment progress resource by resource:

```
  ⏳ CognitiveServices/accounts/ais-contosoretail-ab3f2 ...
  ✅ Storage/storageAccounts/stcontosoretailab3f2
  ✅ Web/serverFarms/asp-contosoretail-ab3f2
  ✅ Web/sites/func-contosoretail-ab3f2
  ✅ CognitiveServices/accounts/ais-contosoretail-ab3f2
  ✅ Code published successfully.
```

The full process takes between **5 and 10 minutes**. Creating the search service (Foundry IQ, used by Lab 4) is the slowest part and can take a few minutes more.

> 💰 **Search service tier.** The script creates a Foundry IQ (Azure AI Search) service for the product catalog of Lab 4. By default it uses the `basic` tier (about US$2.5 per day while it exists). To choose another one, pass `-SearchSku`: `./deployFromAzure.ps1 -SearchSku free`. The `free` tier costs nothing but allows only **one** per subscription: if you already have one, the deployment fails with `ServiceQuotaExceeded`. Delete the resource group when you finish the workshop.

> 👁️ **Take note of the final output!** When finished, the script displays the names and URLs of all created resources. You will need these values to configure the agents in the following steps.

---

### Step 7: Record the deployment outputs

When finished, note these values from the script output:

| Script output | Description | Where it's used |
|---|---|---|
| `Unique suffix` | 5 characters, e.g.: `ab3f2` | To identify your resources in Azure |
| `Storage Account` | Storage account name | `appsettings.json` for Julie (product catalog) |
| `Function App Base URL` | API base URL | `appsettings.json` for Anders and Julie |
| `Foundry Project Endpoint` | Foundry project endpoint | `appsettings.json` for Anders and Julie |
| `Subscription ID` | Subscription ID | `appsettings.json` for Julie (RBAC) |
| `Resource Group` | Resource group name | `appsettings.json` for Julie (RBAC) |
| `Search Endpoint` | Foundry IQ search service URL | `appsettings.json` for Julie (product catalog) |

---

### Step 8: Configure the agents' appsettings.json

#### Anders (Lab 3)

In the Codespace file panel, open:
`en/labs/foundry/code/agents/AndersDeployer/ms-foundry/appsettings.json`

Replace the `<suffix>` values with the suffix you obtained in the previous step:

```json
{
  "FoundryProjectEndpoint": "https://ais-contosoretail-<suffix>.services.ai.azure.com/api/projects/aip-contosoretail-<suffix>",
  "ModelDeploymentName": "gpt-deployment",
  "FunctionAppBaseUrl": "https://func-contosoretail-<suffix>.azurewebsites.net/api"
}
```

#### Julie (Lab 4)

Open `en/labs/foundry/code/agents/JulieDeployer/appsettings.json` and fill in all values using the deployment outputs noted in Step 8.

---

### Step 9: Assign RBAC permissions in Foundry

For agents to be created and run, your user needs the **Cognitive Services User** role on the AI Services resource. Without this role you will get a `PermissionDenied` error when trying to create agents.

Run the `assign-role.sh` script from the `setup` folder. If you are coming from Step 7 (you are in `setup/op-flex`), just go up one level:

```bash
cd ..
bash assign-role.sh
```

Wait **1 minute** for the permission to propagate before running the agents.

> **Note:** If you get a `RoleAssignmentExists` error, the role was already assigned automatically by the deployment script. You can continue.

> **Foundry IQ (Lab 4).** The same script also assigns *Search Service Contributor*, *Search Index Data Contributor* and *Storage Blob Data Contributor* on `rg-contoso-retail`. The Julie deployer uses your identity to upload the product catalog and create the Foundry IQ knowledge base, and being Owner does not include these data roles.

> **Hosted agents (Lab 4).** Julie is deployed as a hosted agent and runs under her own Microsoft Entra identity, which needs the **Foundry User** role on the project. The Julie deployer creates that assignment for you, so your own user must hold **Foundry Project Manager** at the project scope or **Owner** on `rg-contoso-retail`. If it cannot, the deployer prints the exact `az role assignment create` command for an administrator to run.

---

### Step 10: Verify the deployment

Confirm that all resources were created correctly:

```bash
az resource list --resource-group rg-contoso-retail --output table
```

You should see **six resources**, all with `Succeeded` in the **Status** column. The output looks like this (your `{suffix}` will be different, and the order of the rows may vary):

```text
Name                                             ResourceGroup      Location    Type                                           Status
-----------------------------------------------  -----------------  ----------  ---------------------------------------------  ---------
srch-contosoretail-x7k2q                         rg-contoso-retail  eastus      Microsoft.Search/searchServices                Succeeded
ais-contosoretail-x7k2q                          rg-contoso-retail  eastus      Microsoft.CognitiveServices/accounts           Succeeded
stcontosoretailx7k2q                             rg-contoso-retail  eastus      Microsoft.Storage/storageAccounts              Succeeded
asp-contosoretail-x7k2q                          rg-contoso-retail  eastus      Microsoft.Web/serverFarms                      Succeeded
func-contosoretail-x7k2q                         rg-contoso-retail  eastus      Microsoft.Web/sites                            Succeeded
ais-contosoretail-x7k2q/aip-contosoretail-x7k2q  rg-contoso-retail  eastus      Microsoft.CognitiveServices/accounts/projects  Succeeded
```

What each row is:

| Name                                                  | Type                                            | Description |
| ----------------------------------------------------- | ----------------------------------------------- | ----------- |
| `srch-contosoretail-{suffix}`                         | `Microsoft.Search/searchServices`               | Search service (Foundry IQ): serves the product catalog to `MarketingAgent` (Lab 4) |
| `ais-contosoretail-{suffix}`                          | `Microsoft.CognitiveServices/accounts`          | Foundry resource: AI Services + Foundry projects with GPT-5.1 |
| `stcontosoretail{suffix}`                             | `Microsoft.Storage/storageAccounts`             | Storage for the Function App |
| `asp-contosoretail-{suffix}`                          | `Microsoft.Web/serverFarms`                     | Flex Consumption hosting plan |
| `func-contosoretail-{suffix}`                         | `Microsoft.Web/sites`                           | Contoso Retail API (.NET 10, dotnet-isolated) |
| `ais-contosoretail-{suffix}/aip-contosoretail-{suffix}` | `Microsoft.CognitiveServices/accounts/projects` | Foundry project (listed as a child of the Foundry resource): your working project in Foundry |

> **Note:** The model deployments (`gpt-deployment` with GPT-5.1 and `embedding-deployment`) belong to the Foundry resource and don't show up in this list. To check them, run `az cognitiveservices account deployment list --resource-group rg-contoso-retail --name ais-contosoretail-{suffix} --output table`.

> **Note:** The Web Search Toolbox and the Foundry IQ knowledge base used by `MarketingAgent` don't appear here: they aren't ARM resources, they are created automatically when `JulieDeployer` runs (a data-plane call, same as agent creation).

> **Note:** The `{suffix}` is a unique 5-character identifier. The script generates it at random when it creates the resource group and keeps it in the group's `suffix` tag, so running it again on the same group updates the same resources. This ensures that resource names don't collide between participants.

> **Starting over?** Delete the **whole** resource group (`az group delete --name rg-contoso-retail --yes`) and run the script again: it creates the group with a new suffix, so every resource gets a new name. Do not delete only the Foundry resource and recreate it with the same name: Julie (a hosted agent) does not work on a Foundry resource created again with the name of a deleted one. See [Microsoft Foundry cleanup and redeployment](setup/foundry-troubleshooting.md).

---

### Codespace management

#### Pause (to conserve free hours)

The Codespace pauses automatically after **30 minutes of inactivity**. You can also pause it manually from the Codespaces tab on GitHub. Your files and configuration are preserved between sessions.

#### Resume a saved session

- Go to the repository on GitHub → **Code** → **Codespaces** → click your existing Codespace.
- The environment reopens in seconds with everything as you left it.
- Verify that the Azure CLI session is still active with `az account show`. If it expired, repeat Step 4.

#### Delete when the workshop is finished

To free up your quota hours:
- Go to `github.com/codespaces`
- Find your Codespace → click `···` → **Delete**.

> ⚠️ Deleting the Codespace will lose any uncommitted local changes. If you modified `appsettings.json` files and want to save them, copy them somewhere safe before deleting.

#### Available free hours

GitHub offers **120 hours/month** free on 2-core machines for personal accounts. An 8-hour workshop uses only 7% of the monthly limit.

---

## Code structure

```
labs/foundry/
├── setup.md                               ← Local machine setup guide
├── codespaces-setup.md                    ← This file (Codespaces guide — recommended)
├── lab03-anders-executor-agent.en.md      ← Lab 3: Anders Agent
├── lab04-julie-planner-agent.en.md        ← Lab 4: Julie Agent
├── setup/
│   ├── op-flex/                           ← ⭐ Recommended option (Flex Consumption / Linux)
│   │   ├── main.bicep
│   │   ├── storage-rbac.bicep
│   │   ├── deploy.ps1                     ← Script for local machine (Windows/macOS/Linux)
│   │   └── deployFromAzure.ps1            ← Script for Codespaces / Azure Cloud Shell
│   └── op-consumption/                    ← Classic option (Consumption Y1 / Windows; see es/ folder)
└── code/
    ├── api/
    │   └── FxContosoRetail/               ← Azure Function (API)
    │       ├── FxContosoRetail.cs         ← Endpoints: HelloWorld, OrdersReporter, SqlExecutor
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
    │   │   ├── MarketingAgent.cs          ← Sub-agent: generates messages with Web Search (Toolbox) and the product catalog (Foundry IQ)
    │   │   ├── db-structure.txt           ← DB DDL injected into SqlAgent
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

| Lab   | File                                                            | Description                                                  |
| ----- | --------------------------------------------------------------- | ------------------------------------------------------------ |
| Lab 3 | [Anders — Executor Agent](lab03-anders-executor-agent.en.md)   | Create the executor agent that generates reports and interacts with Contoso Retail services. |
| Lab 4 | [Julie — Planner Agent](lab04-julie-planner-agent.en.md)       | Create the marketing campaign orchestrator agent using the workflow pattern with sub-agents (SqlAgent, MarketingAgent), an OpenAPI tool, Web Search and a product catalog served by Foundry IQ. |

---

## Next step

Once setup is complete, continue with [Lab 3 — Anders (Executor Agent)](lab03-anders-executor-agent.en.md).
