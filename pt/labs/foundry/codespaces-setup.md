# Microsoft Foundry — Introdução e Configuração de Infraestrutura

## Introdução

Esta seção do workshop cobre a **camada de raciocínio e execução** da arquitetura multi-agente da Contoso Retail, implementada sobre o **Microsoft Foundry**. Aqui são construídos os agentes inteligentes que interpretam dados e planejam ações (executando algumas delas), com base nas informações produzidas pela camada de dados (Microsoft Fabric).

### Agentes desta camada

| Agente | Papel | Descrição |
|--------|-------|-----------|
| **Anders** | Executor Agent | Recebe solicitações de ações operacionais (como geração de relatórios ou renderização de pedidos) e as executa interagindo com serviços externos como a Azure Function `FxContosoRetail`. Tipo: `kind: "prompt"` com ferramenta OpenAPI. |
| **Julie** | Planner Workflow | Orquestra campanhas de marketing personalizadas. Recebe uma descrição de segmento de clientes e executa um workflow de dois passos: (1) pede ao **SqlAgent** os clientes do segmento (ele gera o T-SQL e o executa no Fabric por meio da ferramenta **Function App OpenAPI**), (2) pede ao **MarketingAgent** (com Web Search e o catálogo de produtos da Contoso no Foundry IQ) uma mensagem por cliente que recomenda produtos reais, e organiza o resultado como JSON de campanha de e-mails. Tipo: `kind: "hosted"`, construído com o Microsoft Agent Framework. |

### Arquitetura geral

A camada Foundry está no centro da arquitetura de três camadas:

```
┌─────────────────────┐
│   Copilot Studio    │  ← Camada de interação (Charles, Bill, Ric)
├─────────────────────┤
│  Microsoft Foundry  │  ← Camada de raciocínio (Anders, Julie) ★
├─────────────────────┤
│  Microsoft Fabric   │  ← Camada de dados (Mark, Amy)
└─────────────────────┘
```

Os agentes Anders e Julie utilizam modelos GPT-5.1 implantados no Azure AI Services para raciocinar sobre as informações do negócio. Anders consome diretamente a API `FxContosoRetail` via ferramenta OpenAPI. Julie é um agente hospedado cujo código executa um workflow multiagente: pede ao **SqlAgent** os clientes (ele gera o T-SQL e o executa no Fabric por meio de uma ferramenta OpenAPI da Function App) e ao **MarketingAgent** uma mensagem personalizada por cliente (com Web Search e um catálogo de produtos servido pelo Foundry IQ), e a ordem dos passos é fixada pelo workflow.

---

## Configuração com GitHub Codespaces

> 💡 **Prefere trabalhar na sua máquina local?** Consulte [setup.md](setup.md) para instruções de instalação manual com Azure CLI, .NET e PowerShell 7.

O GitHub Codespaces fornece um ambiente de desenvolvimento completo na nuvem, pré-configurado com todas as ferramentas necessárias. Não é necessário instalar nada na sua máquina — apenas um navegador e acesso ao repositório do GitHub.

> [!IMPORTANT]
> **Requisito: conta do GitHub**
> Para usar o GitHub Codespaces você precisa de uma conta do GitHub. Se ainda não tiver uma, pode criar uma conta gratuita seguindo as instruções em [https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github](https://docs.github.com/en/get-started/start-your-journey/creating-an-account-on-github).

### O que está incluído no ambiente?

| Ferramenta | Pré-instalada |
|---|---|
| SDK do .NET 10 (LTS) | ✅ |
| Azure CLI (versão mais recente) | ✅ |
| PowerShell 7+ | ✅ |
| C# Dev Kit (extensão VS Code) | ✅ |
| Bicep (extensão VS Code) | ✅ |
| REST Client (extensão VS Code) | ✅ |

---

### Passo 1: Acessar o repositório no GitHub

1. Abra o navegador e navegue até a URL do repositório GitHub do workshop informada pelo instrutor.
2. Faça login no GitHub.

---

### Passo 2: Criar o Codespace

1. Na página principal do repositório, clique no botão verde **`< > Code`**.
2. Selecione a aba **Codespaces**.
3. Clique em **"Create codespace on master"**.

   > 💡 Se aparecer a opção de escolher o tipo de máquina, a opção **2-core** é mais que suficiente para este workshop.

4. Aguarde entre **2 e 4 minutos** enquanto o GitHub constrói o ambiente. Você verá uma tela de carregamento com logs de construção. **Isso só ocorre na primeira vez** — as sessões seguintes iniciam em segundos porque o ambiente fica salvo.

5. Quando o ambiente estiver pronto, o **VS Code abrirá no navegador** com todos os arquivos do repositório já disponíveis no painel esquerdo. Se a conexão pelo navegador for problemática, recomenda-se abrir o Codespace no VS Code local, indicando isso na seção Code do repositório no GitHub:  
   ![Instruções para abrir Codespace no VS Code local](../../../assets/codespaces-instructions.png)

> 💡 **Prefere o VS Code desktop?** Se você tem o VS Code instalado com a extensão **GitHub Codespaces**, clique no ícone `><` (canto inferior esquerdo) → *Connect to Codespace* para se conectar pelo VS Code local sem perder o ambiente na nuvem.

---

### Passo 3: Verificar se o ambiente está pronto

> **Reutilizando um Codespace?** Execute **Codespaces: Rebuild Container** na paleta de comandos para carregar a imagem do .NET 10. No Azure Cloud Shell, verifique primeiro o SDK instalado a partir da pasta do Foundry; se o .NET 10 não estiver disponível, use o Codespaces ou o ambiente local.

> [!NOTE]
> **Os comandos deste guia foram escritos para bash.** O terminal do Codespaces é um shell bash (Linux), então você pode copiá-los e colá-los como estão. Os scripts do PowerShell (`.ps1`) são executados a partir desse mesmo terminal bash com `pwsh`, portanto você nunca precisa trocar de shell. Se usar o Azure Cloud Shell, selecione o ambiente **Bash**.

Abra o terminal integrado com <kbd>Ctrl</kbd>+<kbd>`</kbd> (ou **Terminal → New Terminal**) e execute os três comandos abaixo para confirmar que tudo está instalado:

```bash
cd pt/labs/foundry
dotnet --version
```
Você deve ver algo como `10.0.xxx`.

```bash
az version
```
Você deve ver a versão do Azure CLI instalada (JSON com `"azure-cli": "2.x.x"`).

```bash
pwsh --version
```
Você deve ver `PowerShell 7.x.x`.

Se os três responderem corretamente, restaure as dependências .NET do workshop:

```bash
dotnet restore code/workshop-multi-agentic.sln
dotnet restore code/api/FxContosoRetail/FxContosoRetail.csproj
cd ../../..
```

O segundo comando restaura a Function App separadamente: o `Azure.Functions.Sdk` prepara as extensões do Functions somente quando esse projeto é restaurado diretamente, não por meio da solução.

O ambiente está pronto para os próximos passos.

---

### Passo 4: Autenticar-se no Azure

> ℹ️ **O sufixo único dos seus recursos é gerado automaticamente.** O script o cria de forma aleatória quando cria o grupo de recursos e o guarda na tag `suffix` do grupo. Não é necessário informar nenhum número de tenant ou identificador manual.

---

No terminal do Codespace, execute:

```bash
az login --use-device-code
```

> ⚠️ É importante usar `--use-device-code` no Codespaces. O fluxo normal (`az login`) tenta abrir um browser local a partir do servidor remoto, o que não funciona corretamente neste ambiente. Lembre-se de abrir a URL de autenticação no seu navegador local, onde você está logado com sua conta de laboratório criada para o workshop (a que termina em `@azurehol<número>.com`).

Você verá uma saída semelhante a esta:

```
To sign in, use a web browser to open the page https://microsoft.com/devicelogin
and enter the code XXXXXXXX to authenticate.
```

Siga estes passos:
1. Abra `https://microsoft.com/devicelogin` no seu navegador (em uma nova aba).
2. Digite o código de 8 caracteres exibido no terminal do Codespace.
3. Selecione a **conta Azure do workshop** (a que termina em `@azurehol<número>.com`).
4. Autorize o acesso quando solicitado.
5. Volte ao terminal do Codespace — em alguns segundos você verá a lista de assinaturas disponíveis.

Verifique se a assinatura ativa está correta:

```bash
az account show --output table
```

Se precisar alterá-la:

```bash
az account set --subscription "nome-ou-id-da-assinatura"
```

---

### Passo 6: Obter os parâmetros do Microsoft Fabric

Para o Lab 4 (Julie/SqlAgent), você precisará de dois valores do Warehouse do Fabric:

- **FabricWarehouseSqlEndpoint**: endpoint SQL do Warehouse, sem `tcp://` ou porta. Exemplo: `xyz.datawarehouse.fabric.microsoft.com`
- **FabricWarehouseDatabase**: nome exato e completo do banco de dados.

Para obtê-los no portal do Fabric, siga o guia [sql-parameters.md](./setup/sql-parameters.md).

> **Nota:** Se ainda não tiver esses valores, pode omiti-los. O deploy continuará sem eles e o restante da infraestrutura será criado corretamente. Você poderá configurar a conexão SQL manualmente mais tarde pelo portal do Azure.

---

### Passo 7: Executar o script de implantação

No terminal do Codespace, navegue até a pasta do script:

```bash
cd /workspaces/multi-agentic-workshop/pt/labs/foundry/setup/op-flex
```

Execute o script de implantação (usando `pwsh` para iniciar o PowerShell 7):

```bash
pwsh ./deployFromAzure.ps1
```

O script solicitará apenas os parâmetros opcionais. Pressione <kbd>Enter</kbd> para aceitar os valores padrão de `Location` e `ResourceGroupName`:

```
Pressione Enter para o padrão.
Location [eastus]:
ResourceGroupName [rg-contoso-retail]:
Deseja configurar a conexão SQL do Fabric para o Lab04 agora? (s/N): s
FabricWarehouseSqlEndpoint (sem protocolo, sem porta): kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
FabricWarehouseDatabase: retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

Você verá a confirmação do plano antes da execução começar:

```
========================================
 Workshop Multi-Agente - Implantação
 Plano: Flex Consumption (FC1 / Linux)
 Modo: Azure Cloud Shell
========================================

  Assinatura:     Minha Assinatura Azure (xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx)
  Sufixo:         ab3f2
  Location:       eastus
  Resource Group: rg-contoso-retail
  Fabric SQL:     kqbvkknqlijebcyrtw2rgtsx2e-...
  Fabric DB:      retail_sqldatabase_...
```

Em seguida, verá o progresso da implantação recurso a recurso:

```
  ⏳ CognitiveServices/accounts/ais-contosoretail-ab3f2 ...
  ✅ Storage/storageAccounts/stcontosoretailab3f2
  ✅ Web/serverFarms/asp-contosoretail-ab3f2
  ✅ Web/sites/func-contosoretail-ab3f2
  ✅ CognitiveServices/accounts/ais-contosoretail-ab3f2
  ✅ Código publicado com sucesso.
```

O processo completo leva entre **5 e 10 minutos**. Criar o serviço de busca (Foundry IQ, usado pelo Lab 4) é a parte mais lenta e pode levar alguns minutos a mais.

> 💰 **Camada do serviço de busca.** O script cria um serviço Foundry IQ (Azure AI Search) para o catálogo de produtos do Lab 4. Por padrão usa a camada `basic` (cerca de US$ 2,5 por dia enquanto existir). Para escolher outra, informe `-SearchSku`: `./deployFromAzure.ps1 -SearchSku free`. A camada `free` não tem custo, mas permite apenas **um** por assinatura: se você já tiver um, a implantação falha com `ServiceQuotaExceeded`. Apague o grupo de recursos ao terminar o workshop.

> 👁️ **Anote a saída final!** Ao terminar, o script exibe os nomes e URLs de todos os recursos criados. Você precisará desses valores para configurar os agentes nos próximos passos.

---

### Passo 8: Registrar os outputs da implantação

Ao finalizar, anote estes valores da saída do script:

| Output do script | Descrição | Onde é usado |
|---|---|---|
| `Sufixo único` | 5 caracteres, ex: `ab3f2` | Para identificar seus recursos no Azure |
| `Storage Account` | Nome da storage account | `appsettings.json` de Julie (catálogo de produtos) |
| `Function App Base URL` | URL base da API | `appsettings.json` de Anders e Julie |
| `Foundry Project Endpoint` | Endpoint do projeto Foundry | `appsettings.json` de Anders e Julie |
| `Subscription ID` | ID da assinatura | `appsettings.json` de Julie (RBAC) |
| `Resource Group` | Nome do grupo de recursos | `appsettings.json` de Julie (RBAC) |
| `Search Endpoint` | URL do serviço de busca do Foundry IQ | `appsettings.json` de Julie (catálogo de produtos) |

---

### Passo 9: Configurar os appsettings.json dos agentes

#### Anders (Lab 3)

No painel de arquivos do Codespace, abra:
`pt/labs/foundry/code/agents/AndersDeployer/ms-foundry/appsettings.json`

Substitua os valores `<sufixo>` pelo sufixo obtido no passo anterior:

```json
{
  "FoundryProjectEndpoint": "https://ais-contosoretail-<sufixo>.services.ai.azure.com/api/projects/aip-contosoretail-<sufixo>",
  "ModelDeploymentName": "gpt-deployment",
  "FunctionAppBaseUrl": "https://func-contosoretail-<sufixo>.azurewebsites.net/api",
  "TenantId": ""
}
```

> **TenantId**: deixe vazio se tiver apenas uma conta Azure ativa no Codespace (o caso habitual). Se estiver trabalhando localmente e tiver múltiplos tenants, informe o Tenant ID do tenant do workshop:
> ```bash
> az account show --query tenantId -o tsv
> ```

#### Julie (Lab 4)

Abra `pt/labs/foundry/code/agents/JulieDeployer/appsettings.json` e preencha todos os valores usando os outputs da implantação anotados no Passo 8.

---

### Passo 10: Atribuir permissões RBAC no Foundry

Para que os agentes possam ser criados e executados, seu usuário precisa da função **Cognitive Services User** no recurso de AI Services. Sem essa função você receberá um erro `PermissionDenied` ao tentar criar agentes.

Execute o script `assign-role.sh` a partir da pasta `setup`. Se você vem do Passo 7 (está em `setup/op-flex`), basta subir um nível:

```bash
cd ..
bash assign-role.sh
```

Aguarde **1 minuto** para que a permissão se propague antes de executar os agentes.

> **Nota:** Se receber um erro `RoleAssignmentExists`, a função já foi atribuída automaticamente pelo script de implantação. Pode continuar.

> **Foundry IQ (Lab 4).** O mesmo script também atribui *Search Service Contributor*, *Search Index Data Contributor* e *Storage Blob Data Contributor* em `rg-contoso-retail`. O deployer da Julie usa a sua identidade para enviar o catálogo de produtos e criar a base de conhecimento do Foundry IQ, e ser Owner não inclui essas funções de dados.

> **Agentes hospedados (Lab 4).** A Julie é implantada como agente hospedado e executa com a sua própria identidade do Microsoft Entra, que precisa da função **Foundry User** no projeto. O deployer da Julie cria essa atribuição para você, então o seu próprio usuário deve ter **Foundry Project Manager** no escopo do projeto ou **Owner** em `rg-contoso-retail`. Se não conseguir, o deployer imprime o comando `az role assignment create` exato para que um administrador o execute.

---

### Passo 11: Verificar a implantação

Confirme que todos os recursos foram criados corretamente:

```bash
az resource list --resource-group rg-contoso-retail --output table
```

Você deve ver **seis recursos**, todos com `Succeeded` na coluna **Status**. A saída é parecida com esta (o seu `{suffix}` será diferente e a ordem das linhas pode variar):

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

O que é cada linha:

| Nome                                                  | Tipo                                            | Descrição |
| ----------------------------------------------------- | ----------------------------------------------- | --------- |
| `srch-contosoretail-{suffix}`                         | `Microsoft.Search/searchServices`               | Serviço de busca (Foundry IQ): serve o catálogo de produtos ao `MarketingAgent` (Lab 4) |
| `ais-contosoretail-{suffix}`                          | `Microsoft.CognitiveServices/accounts`          | Recurso do Foundry: AI Services + projetos Foundry com GPT-5.1 |
| `stcontosoretail{suffix}`                             | `Microsoft.Storage/storageAccounts`             | Armazenamento para a Function App |
| `asp-contosoretail-{suffix}`                          | `Microsoft.Web/serverFarms`                     | Plano de hospedagem Flex Consumption |
| `func-contosoretail-{suffix}`                         | `Microsoft.Web/sites`                           | API da Contoso Retail (.NET 10, dotnet-isolated) |
| `ais-contosoretail-{suffix}/aip-contosoretail-{suffix}` | `Microsoft.CognitiveServices/accounts/projects` | Projeto do Foundry (aparece como filho do recurso do Foundry): o seu projeto de trabalho no Foundry |

> **Nota:** As implantações de modelos (`gpt-deployment` com GPT-5.1 e `embedding-deployment`) pertencem ao recurso do Foundry e não aparecem nesta lista. Para verificá-las, execute `az cognitiveservices account deployment list --resource-group rg-contoso-retail --name ais-contosoretail-{suffix} --output table`.

> **Nota:** O Toolbox de Web Search e a base de conhecimento do Foundry IQ usados pelo `MarketingAgent` não aparecem aqui: não são recursos ARM, são criados automaticamente ao executar o `JulieDeployer` (chamada de data-plane, assim como a criação de agentes).

> **Nota:** O `{suffix}` é um identificador único de 5 caracteres. O script o gera de forma aleatória quando cria o grupo de recursos e o guarda na tag `suffix` do grupo; assim, executá-lo novamente no mesmo grupo atualiza os mesmos recursos. Isso garante que os nomes dos recursos não colidam entre participantes.

> **Quer recomeçar do zero?** Exclua o grupo de recursos **inteiro** (`az group delete --name rg-contoso-retail --yes`) e execute o script novamente: ele cria o grupo com um novo sufixo, então todos os recursos recebem nomes novos. Não exclua apenas o recurso do Foundry para recriá-lo com o mesmo nome: a Julie (um agente hospedado) não funciona em um recurso do Foundry criado novamente com o nome de um recurso excluído. Veja [Limpeza e reimplantação do Microsoft Foundry](setup/solucao-de-problemas-foundry.md).

---

### Gerenciamento do Codespace

#### Pausar (para conservar horas gratuitas)

O Codespace pausa automaticamente após **30 minutos de inatividade**. Você também pode pausá-lo manualmente na aba Codespaces do GitHub. Seus arquivos e configuração são preservados entre sessões.

#### Retomar uma sessão salva

- Vá ao repositório no GitHub → **Code** → **Codespaces** → clique no seu Codespace existente.
- O ambiente reabre em segundos com tudo como você deixou.
- Verifique se a sessão do Azure CLI ainda está ativa com `az account show`. Se tiver expirado, repita o Passo 4.

#### Excluir ao finalizar o workshop

Para liberar as horas da sua cota:
- Vá a `github.com/codespaces`
- Encontre seu Codespace → clique em `···` → **Delete**.

> ⚠️ Ao excluir o Codespace, as alterações locais não commitadas serão perdidas. Se você modificou os arquivos `appsettings.json` e deseja salvá-los, copie-os para algum lugar seguro antes de excluir.

#### Horas gratuitas disponíveis

O GitHub oferece **120 horas/mês** gratuitas em máquinas de 2 cores para contas pessoais. Um workshop de 8 horas consome apenas 7% do limite mensal.

---

## Estrutura do código

```
labs/foundry/
├── setup.md                               ← Guia de configuração na máquina local
├── codespaces-setup.md                    ← Este arquivo (guia Codespaces — recomendado)
├── lab03-anders-executor-agent.md         ← Lab 3: Agente Anders
├── lab04-julie-planner-agent.md           ← Lab 4: Agente Julie
├── setup/
│   ├── op-flex/                           ← ⭐ Opção recomendada (Flex Consumption / Linux)
│   │   ├── main.bicep
│   │   ├── storage-rbac.bicep
│   │   ├── deploy.ps1                     ← Script para máquina local (Windows/macOS/Linux)
│   │   └── deployFromAzure.ps1            ← Script para Codespaces / Azure Cloud Shell
│   └── op-consumption/                    ← Opção clássica (Consumption Y1 / Windows; disponível em es/)
│       ├── main.bicep
│       ├── storage-rbac.bicep
│       └── deploy.ps1
└── code/
    ├── api/
    │   └── FxContosoRetail/               ← Azure Function (API)
    │       ├── FxContosoRetail.cs         ← Endpoints: HelloWorld, OrdersReporter, SqlExecutor
    │       ├── Program.cs
    │       ├── Models/
    │       └── ...
    ├── agents/
    │   ├── AndersDeployer/                ← Console App: Agente Anders (kind: prompt + ferramenta OpenAPI)
    │   │   └── ms-foundry/
    │   │       ├── Program.cs
    │   │       └── appsettings.json
    │   ├── JulieDeployer/                 ← Console App: implanta os agentes + chat com Julie
    │   │   ├── Program.cs                 ← Cria o Toolbox e a base de conhecimento do Foundry IQ, cria SqlAgent/MarketingAgent, implanta Julie, concede RBAC
    │   │   ├── SqlAgent.cs                ← Sub-agente: gera T-SQL a partir de linguagem natural
    │   │   ├── MarketingAgent.cs          ← Sub-agente: gera mensagens com Web Search (Toolbox) e o catálogo de produtos (Foundry IQ)
    │   │   ├── db-structure.txt           ← DDL do BD injetado no SqlAgent
    │   │   └── appsettings.json
    │   └── JulieHosted/                   ← A própria Julie (kind: hosted, Microsoft Agent Framework)
    │       ├── Program.cs                 ← Orquestração em código, protocolo Responses
    │       ├── hosted.csproj
    │       └── appsettings.json
    └── tests/
        ├── bruno/                         ← Coleção Bruno (REST client)
        │   ├── bruno.json
        │   ├── OrdersReporter.bru
        │   └── environments/
        │       └── local.bru
        └── http/
            └── FxContosoRetail.http       ← Arquivo .http (VS Code REST Client)
```

---

## Laboratórios

| Lab   | Arquivo                                                   | Descrição                                                    |
| ----- | --------------------------------------------------------- | ------------------------------------------------------------ |
| Lab 3 | [Anders — Executor Agent](lab03-anders-executor-agent.md) | Criar o agente executor que gera relatórios e interage com os serviços da Contoso Retail. |
| Lab 4 | [Julie — Planner Agent](lab04-julie-planner-agent.md)     | Criar o agente orquestrador de campanhas de marketing usando o padrão workflow com sub-agentes (SqlAgent, MarketingAgent), ferramenta OpenAPI, Web Search e um catálogo de produtos servido pelo Foundry IQ. |

---

## Próximo passo

Após concluir a configuração, continue com o [Lab 3 — Anders (Executor Agent)](lab03-anders-executor-agent.md).
