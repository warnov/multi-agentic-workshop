# Microsoft Foundry — Workshop Multi-Agêntico

## Introdução

Esta seção do workshop cobre a **camada de raciocínio e execução** da arquitetura multi-agêntica da Contoso Retail, implementada sobre o **Microsoft Foundry**. Aqui são construídos os agentes inteligentes que interpretam dados e planejam ações (executando algumas delas), a partir das informações geradas pela camada de dados (Microsoft Fabric).

### Agentes desta camada

| Agente | Papel | Descrição |
|--------|-------|-----------|
| **Anders** | Executor Agent | Recebe solicitações de ações operacionais (como a geração de relatórios ou renderização de pedidos) e as executa interagindo com serviços externos como a Azure Function `FxContosoRetail`. Tipo: `kind: "prompt"` com ferramenta OpenAPI. |
| **Julie** | Planner Workflow | Orquestra campanhas de marketing personalizadas. Recebe uma descrição de segmento de clientes e executa um workflow de dois passos: (1) pede ao **SqlAgent** os clientes do segmento (ele gera o T-SQL e o executa no Fabric por meio da ferramenta **Function App OpenAPI**), (2) pede ao **MarketingAgent** (com Web Search e o catálogo de produtos da Contoso no Foundry IQ) uma mensagem por cliente que recomenda produtos reais, e organiza o resultado como JSON de campanha de e-mails. Tipo: `kind: "hosted"`, construído com o Microsoft Agent Framework. |

### Arquitetura geral

A camada Foundry se localiza no centro da arquitetura de três camadas:

```
┌─────────────────────┐
│   Copilot Studio    │  ← Camada de interação (Charles, Bill, Ric)
├─────────────────────┤
│  Microsoft Foundry  │  ← Camada de raciocínio (Anders, Julie) ★
├─────────────────────┤
│  Microsoft Fabric   │  ← Camada de dados (Mark, Amy)
└─────────────────────┘
```

Os agentes Anders e Julie utilizam modelos GPT-5.1 implantados no Azure AI Services para raciocinar sobre as informações do negócio. Anders consome diretamente a API do `FxContosoRetail` via ferramenta OpenAPI. Julie é um agente hospedado cujo código executa um workflow multiagente: pede ao **SqlAgent** os clientes (ele gera o T-SQL e o executa no Fabric por meio de uma ferramenta OpenAPI da Function App) e ao **MarketingAgent** uma mensagem personalizada por cliente (com Web Search e um catálogo de produtos servido pelo Foundry IQ), e a ordem dos passos é fixada pelo workflow.

---

## Setup de infraestrutura

Antes de iniciar os laboratórios, cada participante precisa implantar a infraestrutura do Azure em sua própria assinatura. O processo é automatizado com Bicep e um script PowerShell.

### Pré-requisitos

- **Azure CLI** instalado e atualizado ([instalar](https://aka.ms/installazurecli))

- **SDK do .NET 10 (LTS)** instalado ([baixar](https://dotnet.microsoft.com/download/dotnet/10.0)). Execute `dotnet --version` em `pt/labs/foundry` e confirme que ele retorna `10.0.xxx`. Para testar Functions localmente, instale a versão atual do [Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local#install-the-azure-functions-core-tools).

- **PowerShell 7+** (necessário em todos os sistemas operacionais, incluindo Windows)
  - Windows: `winget install Microsoft.PowerShell` ou [baixar MSI](https://aka.ms/powershell-release?tag=stable)
  - Linux: [instruções](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-linux)
  - macOS: `brew install powershell/tap/powershell` ou [instruções](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-macos)
  > ⚠️ **Importante:** Execute os scripts no `pwsh` (PowerShell 7), **não** no `powershell` (5.1). O PowerShell 5.1 não é compatível.
  
- **ExecutionPolicy** configurada (somente Windows): Para executar scripts provenientes de uma origem como o GitHub, é necessário habilitar esta opção. Para isso, abra o `pwsh` como administrador e execute:
  
  ```powershell
  Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser
  ```
  
  ✅ Isso só é necessário uma vez.
  
- Uma **assinatura do Azure** ativa na qual você tenha **Owner**, ou então **Contributor** junto com **User Access Administrator**. A implantação cria atribuições de função para a identidade gerenciada da Function App, e Contributor sozinho não consegue criá-las.

- Os valores de conexão e banco de dados no Microsoft Fabric. Para obtê-los, siga [este](./setup/sql-parameters.md) guia.


### ↗️ Implantação

Para implantar os elementos necessários nestes laboratórios, preparamos scripts com Bicep e PowerShell que permitem automatizar o processo sem precisar acessar manualmente o portal do Azure ou do Foundry para criar recursos. 

Esses scripts podem ser executados nas nossas máquinas locais. Mas, para poder executar ações, precisamos autenticar nosso processo local com o Azure para obter as permissões necessárias. Portanto, devemos começar autenticando no Azure pelo terminal.

1. **Abrir um terminal no VS Code:** use o menu **Terminal → New Terminal** ou o atalho <kbd>Ctrl</kbd>+<kbd>`</kbd>.

2. **Fazer login com Azure CLI:**

   ```bash
   az login
   ```
   Isso abrirá o navegador para que você se autentique com a conta do Azure atribuída para o laboratório. Após concluir, o terminal exibirá a lista de assinaturas disponíveis.

3. **Verificar a assinatura ativa:**

   ```bash
   az account show --output table
   ```
   Confirme que a assinatura exibida é a correta para o workshop. Se precisar alterá-la:
   
   ```bash
   az account set --subscription "nome-ou-id-da-assinatura"
   ```

### Execução do Script

Após confirmar o login com o usuário adequado para sua assinatura do Azure, execute: 

```bash
cd pt/labs/foundry/setup/op-flex
pwsh ./deploy.ps1
```

> **Atualizando uma implantação existente do workshop?** Execute novamente o mesmo script com o mesmo grupo de recursos e as mesmas opções de implantação. O grupo de recursos mantém o seu sufixo, então o script atualiza os mesmos recursos. O script atualiza o runtime da Function App e publica o ZIP do .NET 10 na mesma execução. Não basta publicar o ZIP se o aplicativo ainda estiver configurado para .NET 8.

Após isso, o script solicitará interativamente os parâmetros da sua implantação. Pressione **Enter** para aceitar o valor padrão no caso da zona e grupo de recursos. Aqui você pode ver um exemplo de execução:

```text
Pressione Enter para o padrão.
Location [eastus]: 
ResourceGroupName [rg-contoso-retail]: 
Deseja configurar agora a conexão SQL do Fabric para o Lab04? (s/N): s
FabricWarehouseSqlEndpoint (sem protocolo, sem porta): kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
FabricWarehouseDatabase: retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

A seguinte confirmação será apresentada:

```text
========================================
 Workshop Multi-Agêntico - Implantação
 Plano: Flex Consumption (FC1 / Linux)
========================================

  Location:       eastus
  Resource Group: rg-contoso-retail
  Fabric SQL:     kqbvkknqlijebcyrtw2rgtsx2e-dvthxhg2tsuurev2kck26gww4q.database.fabric.microsoft.com
  Fabric DB:      retail_sqldatabase_danrdol6ases3c-6d18d61e-43a5-4281-a754-b255fc9a6c9b
```

Após isso, você começará a ver o progresso da implantação e será informado sobre os recursos que estão sendo criados. Em menos de 10 minutos seu ambiente de trabalho estará pronto.

---

> 👁️ **Revisar a saída.** Ao finalizar, o script exibe os nomes e URLs de todos os recursos criados. Anote esses valores — você precisará deles nos laboratórios!

> **Nota:** Se você não fornecer os parâmetros do Fabric, a implantação **não falha**. Ela omite a configuração da conexão SQL e exibe um aviso para configurá-la manualmente depois. A conexão SQL só é necessária para o Lab 4 (Julie) e a Function App `SqlExecutor`.

---

### Verificação

Após a implantação, verifique que os recursos foram criados corretamente:

```bash
az resource list --resource-group rg-contoso-retail --output table
```

---

O resultado deve conter estes elementos (os nomes podem variar):

| Recurso             | Nome                          | Descrição                                                    |
| ------------------- | ----------------------------- | ------------------------------------------------------------ |
| Storage Account     | `stcontosoretail{suffix}`     | Armazenamento para a Function App                            |
| App Service Plan    | `asp-contosoretail-{suffix}`  | Plano de hospedagem: Flex para Azure Functions               |
| Function App        | `func-contosoretail-{suffix}` | API da Contoso Retail (.NET 10, dotnet-isolated)             |
| Foundry Resource    | `ais-contosoretail-{suffix}`  | Recurso unificado do Foundry (AI Services + gerenciamento de projetos) com modelo GPT-5.1 implantado |
| Foundry Project     | `aip-contosoretail-{suffix}`  | Projeto de trabalho dentro do Foundry Resource               |
| Serviço de busca (Foundry IQ) | `srch-contosoretail-{suffix}` | Serve o catálogo de produtos ao `MarketingAgent` (Lab 4). Camada definida com `-SearchSku`, `basic` por padrão |

> 💰 **O Foundry IQ adiciona um recurso cobrado.** Com a camada `basic` padrão, custa cerca de US$ 2,5 por dia enquanto existir. Para evitar o custo você pode implantar com `-SearchSku free`, mas uma assinatura permite apenas **um** serviço de busca gratuito: se você já tiver um, a implantação falha com `ServiceQuotaExceeded`, então use o padrão. Apague o grupo de recursos ao terminar o workshop.

> **Nota:** O `{suffix}` é um identificador único de 5 caracteres. O script de setup o gera de forma aleatória quando cria o grupo de recursos e o guarda na tag `suffix` do grupo; assim, executar o script novamente no mesmo grupo atualiza os mesmos recursos. Isso garante que os nomes dos recursos não colidam entre participantes.

> **Quer recomeçar do zero?** Exclua o grupo de recursos **inteiro** e execute o script novamente: ele cria o grupo com um novo sufixo, então todos os recursos recebem nomes novos. Não exclua apenas o recurso do Foundry para recriá-lo com o mesmo nome: a Julie (um agente hospedado) não funciona em um recurso do Foundry criado novamente com o nome de um recurso excluído. Veja [Limpeza e reimplantação do Microsoft Foundry](setup/solucao-de-problemas-foundry.md).

> **Nota:** O Toolbox de Web Search e a base de conhecimento do Foundry IQ usados pelo `MarketingAgent` não aparecem aqui: não são recursos ARM, são criados automaticamente quando o `JulieDeployer` é executado (uma chamada de data-plane, assim como criar um agente).

### Permissões RBAC para o Microsoft Foundry

Para que os agentes possam ser criados e executados no Microsoft Foundry, seu usuário precisa do role **Cognitive Services User** sobre o recurso de AI Services. Este role inclui o data action `Microsoft.CognitiveServices/*` necessário para operações de agentes. Se não o tiver, você receberá um erro `PermissionDenied` ao tentar criar agentes.

Execute os seguintes comandos para atribuir o role (substitua `{suffix}` pelo seu sufixo de 5 caracteres):

```bash
# Atribuir o role Cognitive Services User sobre o recurso de AI Services ao seu próprio usuário
az role assignment create --assignee "$(az account show --query user.name -o tsv)" --role "Cognitive Services User" --scope "/subscriptions/$(az account show --query id -o tsv)/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-{suffix}"
```

> **Nota:** Se não souber o nome exato do recurso, você pode verificá-lo com:
> ```bash
> az cognitiveservices account list --resource-group rg-contoso-retail --query "[].name" -o tsv
> ```
>
> A propagação do RBAC pode levar até 1 minuto. Aguarde antes de tentar criar agentes.

### Permissões adicionais para agentes hospedados (Lab 4)

A partir do **Lab 4**, a Julie é implantada como **agente hospedado**. Um agente hospedado executa com a sua própria identidade do Microsoft Entra, e essa identidade precisa da função **Foundry User** no projeto para conseguir alcançar os agentes de prompt `SqlAgent` e `MarketingAgent`.

O deployer da Julie cria essa atribuição para você, então **o seu próprio usuário precisa conseguir criar atribuições de função**:

- **Foundry Project Manager** no escopo do projeto, ou
- **Owner** no grupo de recursos `rg-contoso-retail`.

```bash
az role assignment create --assignee "$(az account show --query user.name -o tsv)" --role "Foundry Project Manager" --scope "/subscriptions/$(az account show --query id -o tsv)/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-{suffix}/projects/aip-contosoretail-{suffix}"
```

> Se você não conseguir essas permissões, o deployer não falha: ele imprime o comando `az role assignment create` exato para que um administrador o execute. Veja o Lab 4 para os detalhes.

### Permissões adicionais para o Foundry IQ (Lab 4)

O `MarketingAgent` recomenda produtos de um catálogo servido pelo Foundry IQ. O deployer da Julie envia o catálogo e cria a base de conhecimento **com a sua própria identidade**, que precisa de mais três funções no grupo de recursos `rg-contoso-retail`. Ser Owner não as inclui, porque cobrem operações de dados: **Search Service Contributor**, **Search Index Data Contributor** e **Storage Blob Data Contributor**.

O script `setup/assign-role.sh` as atribui junto com *Cognitive Services User*. Execute-o quando a implantação terminar (é seguro executá-lo de novo):

```bash
cd pt/labs/foundry/setup
bash assign-role.sh
```

As identidades dos serviços envolvidos (o serviço de busca e o projeto Foundry) recebem as suas funções do template Bicep.

---

## Estrutura do código

```
labs/foundry/
├── README.md                              ← Este arquivo
├── lab03-anders-executor-agent.md         ← Lab 3: Agente Anders
├── lab04-julie-planner-agent.md           ← Lab 4: Agente Julie
├── setup/
│   ├── op-flex/                           ← ⭐ Opção recomendada (Flex Consumption / Linux)
│   │   ├── main.bicep
│   │   ├── storage-rbac.bicep
│   │   └── deploy.ps1
│   └── op-consumption/                    ← Opção clássica (Consumption Y1 / Windows; disponível em es/)
│       ├── main.bicep
│       ├── storage-rbac.bicep
│       └── deploy.ps1
└── code/
    ├── api/
    │   └── FxContosoRetail/               ← Azure Function (API)
    │       ├── FxContosoRetail.cs         ← Endpoints: OlaMundo, OrdersReporter, SqlExecutor
    │       ├── Program.cs
    │       ├── Models/
    │       └── ...
    ├── agents/
    │   ├── AndersDeployer/                ← Console App: Agente Anders (kind: prompt + OpenAPI tool)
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

| Lab   | Arquivo                                                         | Descrição                                                    |
| ----- | --------------------------------------------------------------- | ------------------------------------------------------------ |
| Lab 3 | [Anders — Executor Agent](lab03-anders-executor-agent.md)       | Criar o agente executor que gera relatórios e interage com serviços da Contoso Retail. |
| Lab 4 | [Julie — Planner Agent](lab04-julie-planner-agent.md)           | Criar o agente orquestrador de campanhas de marketing usando o padrão workflow com sub-agentes (SqlAgent, MarketingAgent), ferramenta OpenAPI, Web Search e um catálogo de produtos servido pelo Foundry IQ. |

---

## Próximo passo

Após concluir o setup, continue com o [Lab 3 — Anders (Executor Agent)](lab03-anders-executor-agent.md).
