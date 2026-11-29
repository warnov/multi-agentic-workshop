# Changelog

All notable engineering changes to this workshop are documented in this file, so
maintainers and future contributors have a historical record of *why* the code
and labs look the way they do. Format loosely follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

This file is intentionally **English-only and not duplicated** under `en/`, `es/`,
`pt/`: unlike the lab documents, it targets maintainers/architects rather than
workshop attendees.

## [Fix] — 2026-11-29: random suffix per resource group (hosted agents on re-created Foundry names)

**Symptom.** After deleting the resource group, purging the Foundry resource and deploying
again, Julie (the hosted agent) failed even though her version was `active`: uploading her
answered `HTTP 409 conflict: The project workspace identity changed during version
creation`, and calling her answered `HTTP 404` with `Project not found` or `Subdomain does
not map to a resource`. The agent record read fine, `SqlAgent` answered through the general
Responses route and the Foundry portal playground failed the same way, so it was not the
client. Retrying five times over 100 seconds, and waiting more than 15 minutes, did not help.

**What was tested** (temporary accounts in one subscription, East US, SDK `3.0.0-beta.2`, one
run per case). A Foundry account and project with a new name hosted Julie and answered at the
first call. Deleting the resource group, purging the account and creating it again with the
same name failed with `404 Project not found`, also when the hosted agent was force-deleted
before the group, and also with a new project name inside the re-created account. The root
cause was not identified (the working hypothesis is a per-account record of the hosted-agent
layer that deleting and purging do not clear) and how long it lasts is unknown: the affected
name was still broken after about 24 hours between the purge and the re-creation.

**Change.** The names no longer repeat when the group is deleted and created again.
`setup/resource-suffix.ps1` (new, called by `deploy.ps1` and `deployFromAzure.ps1`) generates a
random 5-character suffix when it creates the resource group and keeps it in the group's
`suffix` tag; running the script again on the same group reuses it. A group without the tag
that already holds `ais-contosoretail-*` keeps that account's suffix instead of creating a
second set of resources. `main.bicep` takes `suffix` as a required parameter and the
`-TenantName` parameter and the `uniqueString` derivation are gone (it also fixes the probe
that looked for an existing Function App connection string with a suffix that never matched
the one Bicep computed). Applied to `op-flex` in `en/`, `es/`, `pt/` and to `op-consumption`
(`es/` only); `main.json` regenerated.

`JulieDeployer` no longer offers to delete and recreate Julie on that 409 (it did not fix the
404 that followed). It recognizes the 409/404 symptoms, both when uploading and in the chat,
and prints what to do. The foundry cleanup guide now says to delete the whole resource group
and deploy again (purging became optional), and the Lab 4 troubleshooting table has the row.

## [Docs] — 2026-11-29: the guides describe only the current design

The workshop is meant to read as current, not as a history of how it evolved, so the
Lab 4 guide (en, es, pt) no longer carries notes about earlier versions: the removed
`JulieAgent.cs` file, the old/new comparison table, the earlier workflow version that
invented recipients, and the comparisons with Grounding with Bing Search. The
Toolbox description created by `JulieDeployer` no longer mentions it either. The
Spanish deck notes got the same treatment. History belongs in this file.

The same clean cut applies to code: `JulieDeployer` no longer carries the path that
asked to delete and recreate a Julie of another kind (an agent's kind cannot be changed in
place), nor the three places in the Lab 4 guide that described it. A Julie that still
exists with another kind must now be deleted by hand in the portal before deploying. The
remaining "legacy agent" wording in both deployers now says what is meant: the agent has
no identity of its own.

The READMEs and setup guides (en, es, pt) now describe Julie as she is: a hosted agent
whose code defines a two-step workflow, instead of a `workflow`-kind agent with a
five-step flow. The Portuguese-only `JulieBackup` project (a pre-migration copy of the
old Julie) was removed together with its entries in the solution file.

## [Naming] — 2026-11-29: `JulieAgent` and `AndersAgent` become `JulieDeployer` and `AndersDeployer`

The two console apps that provision the agents and chat with them were named like
the agents themselves, so `JulieAgent` looked like Julie when she is actually
`JulieHosted`. They now say what they do (the guides already called them "the
deployer"). Applied identically across `en/`, `es/`, `pt/`.

- `code/agents/JulieAgent/` is now `JulieDeployer/` (`JulieDeployer.csproj`) and
  `code/agents/AndersAgent/` is now `AndersDeployer/` (`AndersDeployer.csproj`). The
  files were moved with `git mv`, so their history follows them. The root namespaces
  follow (`JulieDeployer`, `AndersDeployer.MsFoundry`). The agents keep their Foundry
  names (`Anders`, `Julie`, `SqlAgent`, `MarketingAgent`) and `JulieHosted` is unchanged.
- Updated the solution files, the code comments and messages, Labs 3 and 4, the
  `README`, `setup.md`, `codespaces-setup.md`, the `assign-role.sh` comment and the
  Bicep comments, plus the Spanish deck notes.
- Left unchanged on purpose: the older entries in this file keep the names they had at
  the time.
- Checked: every changed file equals its original except for the renamed names, the
  three solutions build, and the Bicep templates compile to the same ARM output. In an
  existing clone, after pulling you can delete the old `JulieAgent/` and `AndersAgent/`
  folders: only ignored `bin/` and `obj/` build output stays behind.

## [Unreleased] — .NET 10 LTS

- Retargeted `FxContosoRetail` in EN, ES and PT, and `JulieBackup` in PT, to
  `net10.0`. `JulieBackup` explicitly opts into the preview APIs it already
  consumes. Anders and the active Julie projects already targeted .NET 10.
- Migrated `FxContosoRetail` (EN, ES, PT) from the `Microsoft.Azure.Functions.Worker.Sdk`
  package to the `Azure.Functions.Sdk` 1.1.0 project SDK, following Microsoft's
  migration guide: the project now uses `Sdk="Azure.Functions.Sdk/1.1.0"` and drops
  the package reference, `OutputType` and `AzureFunctionsVersion`. The SDK always uses
  worker indexing, so the publish output no longer contains `functions.metadata`; the
  host asks the worker for the functions at startup. The Functions project must be
  restored on its own (restoring only the solution skips the SDK's extension step and
  raises warning AZFW0108), so the Codespaces guide now restores it explicitly.
- Set the Azure Functions v4 isolated runtime to .NET 10 in all Flex templates
  and in the Spanish classic Windows Consumption template; regenerated the
  corresponding ARM JSON. Deployment scripts check for the .NET 10 SDK before
  provisioning and use it to publish the Functions package.
- Updated the shared Codespaces image and the localized installation and lab
  guides. Anne/A2A still uses Python 3.12; its Windows setup documents `tzdata`.
- Rewrote the commands of `setup.md` (EN, ES, PT), `README.en.md`, Labs 3 and 4 and
  the Foundry troubleshooting guide so that they can be pasted into the default
  Codespaces terminal (bash): PowerShell scripts are called as `pwsh ./script.ps1`,
  multi-line commands use `\`, variables use bash syntax or are replaced by `$(...)`,
  Windows paths became repository-relative or `/workspaces/...` paths, and the
  code-only publish (Option B) builds the zip with `zip` instead of `Compress-Archive`.
  The single-line commands also run unchanged in PowerShell 7. Also fixed the
  `assign-role.sh` path in `setup.md` and a truncated command block in `README.en.md`.
- Cleaned up examples and output: Julie's chat no longer prints the `[DEBUG]` dump of the
  response JSON (EN) and, in all three languages, prints the error message when a response
  has one; the English `AndersAgent/appsettings.json` and the three
  `local.settings.json.example` use `<suffix>` placeholders instead of real values.

Verified locally: all three Release solutions built with an isolated .NET 10
SDK and runtime. All three Functions packages contained the host files, the
extension payload (`extensions.json`) and `.azurefunctions`. Under Functions Core Tools
4.6.0 on Windows, the output built with the old SDK and the one built with
`Azure.Functions.Sdk` served the same seven functions with the same responses
(greeting, OpenAPI, Swagger UI and request validation); on Linux the new SDK was
verified to publish the same layout in all three languages. All four Bicep
templates compiled, and all 13 A2A tests passed with Python 3.12 and `tzdata`.
Afterwards, in a GitHub Codespace created from the branch (Linux, .NET 10), the
`deploy.ps1` deployment completed and Lab 4 ran end to end: the knowledge base indexed
the catalog in 10 chunks, Julie was deployed as a hosted agent, and the campaign
recommended real catalog products with their prices. The deployed Function App
(.NET 10 on Flex Consumption, built with `Azure.Functions.Sdk`) answers over HTTP
(`HelloWorld` returns `Hello World!`). Not verified yet: `SqlExecutor` against a real
Fabric SQL endpoint (the run used demo data because Fabric SQL was not configured).

## [Foundry IQ] — 2026-11-26: product catalog knowledge base for `MarketingAgent`

Adds **Foundry IQ** (the new name of Azure AI Search) to Lab 4 as an integral part
of the flow, not as an optional challenge: `MarketingAgent` now recommends real
Contoso products, with prices, instead of ending every message with a generic
"visit our catalog". Applied identically across `en/`, `es/`, `pt/`.

### Added

- **Infrastructure (`main.bicep`, `deploy.ps1`, `deployFromAzure.ps1`; `op-consumption`
  too in `es/`)**: a search service `srch-contosoretail-{suffix}`, an
  `embedding-deployment` (`text-embedding-3-small`), a `knowledge` blob container, a
  project connection `foundryiq-kb-connection` (`RemoteTool`, project managed identity)
  and three role assignments: *Storage Blob Data Reader* and *Cognitive Services User*
  for the search service identity, *Search Index Data Reader* for the project identity.
  No keys are used anywhere. The tier is the new **`searchSku`** parameter
  (`-SearchSku` in the scripts), `basic` by default: `free` allows one service per
  subscription and fails with `ServiceQuotaExceeded` when the subscription already has one.
- **`JulieAgent/Program.cs`**: an idempotent step, run on every execution, uploads
  `product-catalog.md`, creates the knowledge source and the knowledge base through the
  generally available REST contract (`api-version=2026-10-01`), re-runs the generated
  indexer and waits for it. It talks to Search and Storage with plain `HttpClient` and an
  Entra token, so no new package is needed. A missing role produces a message with the
  exact roles to assign.
- **`JulieAgent/product-catalog.md`**: the catalog, with one section per `CategoryName` of
  the sample database that customers actually buy (*Road Bikes*, *Helmets*, *Camping
  Stoves*, *Wheels*...) and its list prices. The file is identical in the three languages.
- **`appsettings.json` (`JulieAgent`)**: `SearchEndpoint` and `StorageAccountName`.
- **`assign-role.sh`**: also assigns *Search Service Contributor*, *Search Index Data
  Contributor* and *Storage Blob Data Contributor* to the user on the resource group.
  Owner does not include these data-plane roles.
- **Lab 4 documentation**: a *Knowledge Bases (Foundry IQ)* concept, a full
  *Foundry IQ: how MarketingAgent knows the product catalog* section, and two steps:
  *Step 3: Give your user the Foundry IQ roles* and *Step 6: Explore the
  knowledge base*. Also updated `README`, `setup.md`, `codespaces-setup.md` and the
  root `readme.md` of each language.

### Changed

- **`MarketingAgent`** now has two MCP tools: Web Search (Toolbox) and the catalog
  (`McpTool` + `ProjectConnectionId` + `AsProjectTool`). Its prompt maps the customer's
  category to events and tells the agent to recommend **only** products returned by the
  catalog; a category without products produces a message with no invented product.
  `GetAgentDefinition` takes two extra arguments (the knowledge base MCP endpoint and the
  connection name).
- **`JulieHosted/Program.cs`**: `WriteCampaign` removes the citation markers
  (`【6:0†source】`) from each message body. The model writes them inline even when the prompt
  forbids it, so the guarantee lives in code, where Julie already owns the output format.
- **Deployments on the Foundry account are chained** (project → GPT → embeddings) to avoid
  `RequestConflict` between concurrent operations on the same account.
- **`deploy.ps1` now runs on Linux/macOS** (GitHub Codespaces, Cloud Shell) as well as on
  Windows. Two Windows-only constructs stopped it: the three `Join-Path $env:TEMP ...`
  calls (suffix calculation and the Function zip) became
  `Join-Path ([System.IO.Path]::GetTempPath()) ...`, because `$env:TEMP` is only defined on
  Windows and the script stopped right after creating the Resource Group with
  `Cannot bind argument to parameter 'Path' because it is null`; and the zip of the
  Function App is now built with `[System.IO.Compression.ZipFile]::CreateFromDirectory`
  instead of `Compress-Archive -Path "$publishDir\*"`: the backslash is a literal
  character on Linux, and even with a valid path the wildcard skips dot-folders such as
  `.azurefunctions`, which Flex Consumption requires (`deployFromAzure.ps1` already worked
  around this). Verified by running the four `deploy.ps1` files under PowerShell 7 on
  Ubuntu with a stubbed `az`/`dotnet`, and the zip layout on Windows.

### Design decisions

- **`minimal` retrieval reasoning effort and `extractiveData` output.** The agent's own
  model already plans the queries, so no planning model is deployed or authorized. At the
  time of writing `gpt-5.1` was not among the models accepted by a knowledge base on the
  GA contract. A `minimal` knowledge base accepts search *intents*, not chat messages.
- **The knowledge source is created without a chat completion model**, which avoids
  coupling the ingestion to the GPT model name. `contentExtractionMode` is `minimal`.
- **Infrastructure in Bicep, data-plane objects in code**, same split as the Toolbox. The
  names of the container, knowledge base and connection exist in both places and must
  match.
- **Cost**: Search is the only new billable resource (`basic` is about US$2.5/day).
- **Not used on purpose**: Web IQ (access conditions are not universal) and Fabric IQ /
  Work IQ (outside the Foundry labs).

### Verified

Deployed end to end with `deploy.ps1 -SearchSku basic` in a clean resource group: Bicep,
catalog indexing (11 chunks from a Windows checkout, 10 from a Linux checkout), project connection, `MarketingAgent` with both tools, hosted
Julie and a full campaign. Re-running `JulieAgent` was verified to be idempotent.
Latency per message with both tools is about 15–25 s.

## [V2-FY27] — 2026-09-23: Julie hosted agent + Toolbox/Web Search/MCP migration

This entry covers the branch `V2-FY27`, which evolves **Lab 4 (Julie)** and, as a
side effect, aligns **Lab 3 (Anders)** to the same current Foundry SDK surface.
Applied identically across `en/`, `es/`, `pt/`. On 2026-09-23 this branch was
merged into `master`, becoming the workshop's new main baseline.

### Added

- **Foundry Toolbox for `MarketingAgent`**: a `marketing-websearch-toolbox`
  Toolbox is created (or reused) at startup by `JulieAgent/Program.cs`, wrapping
  a single `WebSearchToolboxTool`. The Toolbox is addressed by `MarketingAgent`
  through its stable "consumer" MCP endpoint
  (`{project_endpoint}/toolboxes/{name}/mcp?api-version=v1`), which always
  resolves to the Toolbox's `default_version` — so promoting a new Toolbox
  version never requires touching or recompiling `MarketingAgent`.
- **`McpTool` + `AsProjectTool` wiring in `MarketingAgent`**: `MarketingAgent.cs`
  now builds its tool with `ResponseTool.CreateMcpTool(...)` (OpenAI SDK,
  `serverUri` = the Toolbox MCP endpoint, `NeverRequireApproval` policy) bridged
  into the agent definition via `ProjectsAgentTool.AsProjectTool(mcpTool)`. This
  is the documented pattern for **prompt agents** to consume an MCP server
  (remote or Toolbox-backed) without any `ProjectConnectionId`/API key.
- **RBAC auto-grant for the hosted agent identity**: after deploying `Julie` as
  a hosted agent, `Program.cs` resolves her `instance_identity.principal_id`
  and grants the **Foundry User** role (`53ca6127-db72-4b80-b1b0-d745d6d5456d`)
  at the **project** scope (account-scope alone was not honoured), so Julie can
  call `agents/read` against `SqlAgent`/`MarketingAgent`. The project ARM scope
  is now built explicitly from `SubscriptionId` + `ResourceGroupName` (see
  *Changed* below), since it can no longer be derived opportunistically from
  the removed Bing connection resource.
- **New conceptual documentation** in `lab04-julie-planner-agent*.md` (3
  languages): a full theory section on **Toolbox**, **Web Search**, and **MCP**
  — what a Toolbox is, why Web Search replaces Grounding with Bing Search, how
  MCP is the protocol connecting a prompt agent to a Toolbox, and how all three
  pieces wire together in `MarketingAgent`'s case. Includes a callout
  clarifying Web Search still incurs cost (same billing engine as Bing
  Grounding) and a note on **Web IQ** (still invitation-only access; expected
  to become the recommended option in the future), linking to
  `https://aka.ms/WebIQLearn`.
- **Additional setup/RBAC documentation**: `setup.md`/`readme.md` (3 languages)
  now document the extra permission needed to run Lab 4 — the user's own
  identity needs **Foundry Project Manager** (project scope) or **Owner** (RG
  scope) so the Julie deployer can create the RBAC assignment above; if it
  can't, the deployer prints the exact `az role assignment create` command
  instead of failing.

### Changed

- **`MarketingAgent`: Bing Grounding → Web Search via MCP.** The agent no
  longer uses `BingGroundingAgentTool`/`BingGroundingSearchConfiguration`; its
  definition type changed from `PromptAgentDefinition` to
  `DeclarativeAgentDefinition` to carry the MCP-backed tool.
- **`Julie`: promoted to a hosted agent.** `JulieAgent.cs` (the in-process
  `workflow` agent definition) was removed; `Julie` is now uploaded as source
  (`JulieHosted/`) and deployed/provisioned remotely by Foundry, running under
  its own Microsoft Entra identity (see RBAC above). `Program.cs` grew
  significantly (+346/-lines) to drive this: checks the existing agent's
  `kind`, deletes/recreates when it can't be changed in place, uploads
  `JulieHosted`, polls provisioning status, and routes the endpoint to the new
  version.
- **`AndersAgent`: consolidated onto the current Foundry SDK surface.** Removed
  the legacy `Azure.AI.Projects.OpenAI` / `Azure.AI.Agents.Persistent`-based
  variant; the remaining `ms-foundry` project now uses
  `Azure.AI.Projects.Agents` + `Azure.AI.Extensions.OpenAI` with GPT-5.1, and
  deletes-and-recreates the agent object on each run (rather than versioning
  it in place) so it is provisioned under the current object model and
  receives its own Entra agent identity, which Agent 365 registry sync depends
  on.
- **`appsettings.json` schema (`JulieAgent`)**: `BingConnectionName` replaced
  by `SubscriptionId`, `ResourceGroupName` (used only to grant Julie's RBAC —
  unrelated to `MarketingAgent`'s Web Search tool, which needs no connection or
  credentials) and `JulieDataMode` (`auto`/`demo`/`real` — controls the SQL
  fallback-to-demo-data behavior documented in Lab 4's *Data modes* section).
- **Infra (`main.bicep`, both `op-flex` and `op-consumption`)**: removed the
  `Microsoft.Bing/accounts` (Grounding with Bing Search) resource and its
  Foundry connection; added `subscriptionId`/`resourceGroupName` outputs used
  to seed the new `appsettings.json` fields.
- **Solution files** (`workshop-multi-agentic.sln` / `taller-multi-agentic.sln`):
  updated project references — single `AndersAgent` project (see *Removed*),
  and `JulieHosted` (`hosted.csproj`) replacing `JulieBackup`.
- **Required Azure permissions** to run the labs: an active subscription with
  **Owner**, or **Contributor** *together with* **User Access Administrator**
  (Contributor alone cannot create the Function App's role assignments); Lab 4
  additionally needs **Foundry Project Manager** (project scope) or RG-level
  **Owner** for Julie's RBAC auto-grant.

### Removed

- `AndersAgent/ai-foundry/` — obsolete `Azure.AI.Agents.Persistent`-based
  variant of Anders, superseded by the consolidated `ms-foundry/` project.
- `JulieAgent/JulieAgent.cs` — Julie's in-process `workflow` agent definition,
  no longer used now that Julie is a hosted agent (split responsibilities live
  in `Program.cs`, `SqlAgent.cs`, `MarketingAgent.cs`, and the uploaded
  `JulieHosted/` source).
- `JulieBackup/` — pre-migration backup copy of the old Julie project, no
  longer needed once the migration was validated end-to-end.
