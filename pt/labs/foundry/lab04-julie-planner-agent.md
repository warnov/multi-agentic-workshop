# Lab 4: Julie, a orquestradora de campanhas (agente hospedado)

## Índice

- [Lab 4: Julie, a orquestradora de campanhas (agente hospedado)](#lab-4-julie-a-orquestradora-de-campanhas-agente-hospedado)
	- [Índice](#índice)
	- [Introdução](#introdução)
  - [Advanced Foundry Agents Concepts](#advanced-foundry-agents-concepts)
    - [Workflow Agents](#workflow-agents)
    - [Hosted Agents](#hosted-agents)
    - [Toolbox-Based Tools (MCP)](#toolbox-based-tools-mcp)
    - [Knowledge Bases (Foundry IQ)](#knowledge-bases-foundry-iq)
    - [Caso de uso implementado: campanhas de varejo personalizadas](#caso-de-uso-implementado-campanhas-de-varejo-personalizadas)
	- [Continuidade da configuração](#continuidade-da-configuração)
	- [Checklist rápido](#checklist-rápido)
		- [1) Verificar valores de conexão SQL](#1-verificar-valores-de-conexão-sql)
		- [2) Alternativa se você não seguir toda a sequência de labs](#2-alternativa-se-você-não-seguir-toda-a-sequência-de-labs)
		- [3) Comportamento quando os valores do Fabric não são fornecidos](#3-comportamento-quando-os-valores-do-fabric-não-são-fornecidos)
	- [Configuração manual de permissões no Fabric (obrigatório para o Lab 4)](#configuração-manual-de-permissões-no-fabric-obrigatório-para-o-lab-4)
		- [Parte A — Acesso ao Workspace](#parte-a--acesso-ao-workspace)
		- [Parte B — Usuário SQL e permissões no banco](#parte-b--usuário-sql-e-permissões-no-banco)
		- [Validação recomendada](#validação-recomendada)
	- [Arquitetura do projeto Julie (detalhe)](#arquitetura-do-projeto-julie-detalhe)
	- [Que tipo de agente a Julie é agora?](#que-tipo-de-agente-a-julie-é-agora)
	- [Como a orquestração é implementada](#como-a-orquestração-é-implementada)
		- [O grafo](#o-grafo)
		- [Modos de dados: funcionar sem o Fabric](#modos-de-dados-funcionar-sem-o-fabric)
		- [O laço: uma mensagem por cliente](#o-laço-uma-mensagem-por-cliente)
		- [Ver o grafo](#ver-o-grafo)
	- [Definição dos agentes especializados](#definição-dos-agentes-especializados)
		- [SqlAgent](#sqlagent)
		- [MarketingAgent](#marketingagent)
		- [Julie (hospedada)](#julie-hospedada)
	- [Toolbox, Web Search e MCP: como o MarketingAgent busca](#toolbox-web-search-e-mcp-como-o-marketingagent-busca)
		- [O que é um Toolbox no Microsoft Foundry?](#o-que-é-um-toolbox-no-microsoft-foundry)
		- [Web Search: o motor por trás do Toolbox](#web-search-o-motor-por-trás-do-toolbox)
		- [MCP: o protocolo que conecta o agente ao Toolbox](#mcp-o-protocolo-que-conecta-o-agente-ao-toolbox)
		- [Da teoria ao nosso caso: como conectamos isso no MarketingAgent](#da-teoria-ao-nosso-caso-como-conectamos-isso-no-marketingagent)
	- [Foundry IQ: como o MarketingAgent conhece o catálogo de produtos](#foundry-iq-como-o-marketingagent-conhece-o-catálogo-de-produtos)
		- [O que é o Foundry IQ?](#o-que-é-o-foundry-iq)
		- [Por que o MarketingAgent precisa dele](#por-que-o-marketingagent-precisa-dele)
		- [As peças e quem cria cada uma](#as-peças-e-quem-cria-cada-uma)
		- [Como o agente chega à base de conhecimento](#como-o-agente-chega-à-base-de-conhecimento)
		- [Custo e camada de preço](#custo-e-camada-de-preço)
	- [O que o Program.cs faz exatamente?](#o-que-o-programcs-faz-exatamente)
	- [Identidade e permissões do agente hospedado](#identidade-e-permissões-do-agente-hospedado)
	- [Passos do laboratório](#passos-do-laboratório)
		- [Passo 1: Configurar appsettings.json](#passo-1-configurar-appsettingsjson)
		- [Passo 2: Garantir que as permissões do Fabric estão configuradas](#passo-2-garantir-que-as-permissões-do-fabric-estão-configuradas)
		- [Passo 3: Garantir que os pré-requisitos do Foundry IQ existem](#passo-3-garantir-que-os-pré-requisitos-do-foundry-iq-existem)
		- [Passo 4: Implantar e executar a Julie](#passo-4-implantar-e-executar-a-julie)
		- [Passo 5: Verificar a atribuição de função](#passo-5-verificar-a-atribuição-de-função)
		- [Passo 6: Explorar a base de conhecimento](#passo-6-explorar-a-base-de-conhecimento)
		- [Passo 7: Testar o fluxo end-to-end](#passo-7-testar-o-fluxo-end-to-end)
		- [Validação do laboratório](#validação-do-laboratório)
	- [Solução de problemas](#solução-de-problemas)
	- [Challenges](#challenges)
		- [Challenge 1: Melhorar o prompt do MarketingAgent para campanhas atuais](#challenge-1-melhorar-o-prompt-do-marketingagent-para-campanhas-atuais)
		- [Challenge 2: Criar um agente no-code com Code Interpreter](#challenge-2-criar-um-agente-no-code-com-code-interpreter)

---

## Introdução

Neste laboratório você vai construir e validar a Julie, a orquestradora de campanhas de marketing, como **agente hospedado** no Microsoft Foundry, escrito com o **Microsoft Agent Framework**.

A Julie recebe a descrição em linguagem natural de um segmento de clientes e devolve uma campanha de e-mail em JSON. Ela faz isso como um **workflow determinista**: um grafo explícito de dois nós, cada um envolvendo um agente de prompt, com o `MarketingAgent` chamado uma vez por cliente para que cada destinatário receba uma mensagem sobre a categoria que realmente compra.

- `query-customers` — pede o segmento ao `SqlAgent` (T-SQL executado através da ferramenta OpenAPI `SqlExecutor`), e cai para clientes de demonstração claramente marcados quando o Fabric SQL não está configurado.
- `write-campaign` — percorre esses clientes, pede ao `MarketingAgent` uma mensagem para cada um e monta o JSON final.

> ✅ O laboratório funciona de ponta a ponta **mesmo sem o Fabric**, usando dados de demonstração sempre sinalizados como tais. Veja [Modos de dados](#modos-de-dados-funcionar-sem-o-fabric).

Progressivamente você vai configurar o ambiente, verificar permissões e conectividade SQL, implantar o código-fonte da Julie no Foundry e executar o fluxo end-to-end para obter a saída final de campanha em formato JSON.

## Advanced Foundry Agents Concepts

Este laboratório amplia o cenário da Contoso Retail com quatro capacidades complementares:

- **Workflow Agents**: orquestração explícita e determinística construída com o Microsoft Agent Framework.
- **Hosted Agents**: aplicações de agentes personalizadas implantadas e operadas pelo Microsoft Foundry.
- **Toolbox-Based Tools (MCP)**: ferramentas gerenciadas de forma centralizada e expostas através de um único endpoint compatível com o Model Context Protocol (MCP).
- **Knowledge Bases (Foundry IQ)**: seus próprios documentos, indexados e servidos aos agentes com citações, para que respondam a partir dos dados da empresa e não da memória do modelo.

Juntos, esses conceitos mostram como coordenar agentes especializados, conectá-los a dados e ferramentas empresariais governadas de forma centralizada, fundamentá-los no seu próprio conteúdo e implantar a orquestração como um agente do Foundry.

### Workflow Agents

Um workflow é um grafo explícito de nós e arestas. O grafo define a ordem de execução e os dados que passam entre as etapas.

A Julie usa dois nós:

- `query-customers` obtém o segmento de clientes por meio do `SqlAgent`.
- `write-campaign` invoca o `MarketingAgent` uma vez para cada cliente e produz o JSON da campanha.

O workflow é criado com `WorkflowBuilder` e é representado por um objeto `Workflow`. `Workflow` não é um agente e não expõe um endpoint HTTP. `workflow.AsAIAgent(...)` adapta o grafo à interface `AIAgent` para que ele possa receber solicitações e devolver respostas.

O primeiro nó herda de `ChatProtocolExecutor`. Esse executor do framework adapta o protocolo de chat do Foundry, incluindo os valores `ChatMessage` recebidos e o `TurnToken`, para as mensagens tipadas do workflow. Em seguida, o nó emite um objeto `CustomerQuery` para o próximo nó.

Os agentes de prompt especializados continuam sendo instâncias de `AIAgent` dentro dos nós do workflow. Essa estrutura permite que os nós controlem dados tipados, tratamento de erros, comportamento alternativo e iteração por cliente, mantendo os recursos dos agentes de prompt.

### Hosted Agents

A Julie é implantada como um agente hospedado do Foundry. O projeto hospedado contém uma aplicação web que:

1. Cria o workflow.
2. Converte o workflow em um `AIAgent`.
3. Registra o agente com o protocolo Responses do Foundry.
4. Inicia o servidor web.

O deployer local envia o código-fonte do projeto hospedado usando `CreateAgentVersionFromCodeAsync`. O Foundry executa o build remoto, cria o contêiner gerenciado e expõe o agente hospedado pelo seu endpoint. Esse processo não exige Docker, Dockerfile nem Azure Container Registry.

O Foundry administra o runtime hospedado, a identidade, as versões, o endpoint e a integração operacional. O agente hospedado usa sua identidade gerenciada para acessar o projeto e os agentes de prompt que invoca.

### Toolbox-Based Tools (MCP)

Além das ferramentas embutidas diretamente na definição de um agente (o padrão que o Anders usa com `OpenAPITool`), o Foundry oferece um segundo modelo: um **Toolbox** que centraliza um conjunto de ferramentas atrás de um único endpoint compatível com **MCP** (Model Context Protocol), um padrão aberto para expor ferramentas a agentes de IA.

O `MarketingAgent` usa esse modelo para sua ferramenta de **Web Search**: em vez de uma conexão com chave (como exigia o Grounding with Bing Search), o agente se conecta ao endpoint MCP de um Toolbox através de `McpTool` + `AsProjectTool` — o mesmo mecanismo genérico que você usaria para se conectar a qualquer servidor MCP externo.

Isso habilita um terceiro padrão de integração, além dos de Workflow Agents e Hosted Agents:

- A ferramenta é versionada e governada no nível do **projeto**, não do agente.
- Pode ser substituída ou versionada sem recompilar nem reimplantar o agente que a consome.
- O mesmo mecanismo de conexão (MCP) serve tanto para ferramentas próprias do Foundry (um Toolbox) quanto para servidores MCP de terceiros.

Veja [Toolbox, Web Search e MCP: como o MarketingAgent busca](#toolbox-web-search-e-mcp-como-o-marketingagent-busca) para a teoria completa, os detalhes do protocolo e o passo a passo da implementação.

### Knowledge Bases (Foundry IQ)

O Web Search dá ao `MarketingAgent` conhecimento sobre o *mundo*; ele não sabe nada sobre a *Contoso*. Sem uma fonte própria, só consegue terminar cada mensagem com "visite o nosso catálogo". O **Foundry IQ** (o novo nome do Azure AI Search) fecha essa lacuna: você aponta para os seus documentos, ele os indexa e qualquer agente pode consultá-los através de uma **base de conhecimento** (*knowledge base*).

- Uma **knowledge source** conecta o Foundry IQ ao conteúdo (aqui, um container de Blob com o catálogo de produtos da Contoso) e constrói todo o pipeline de ingestão: divisão em chunks, embeddings vetoriais e um índice.
- Uma **knowledge base** agrupa uma ou mais knowledge sources atrás de um único endpoint de recuperação e devolve as passagens relevantes **com referências**.
- A knowledge base é exposta via **MCP** e se conecta ao agente exatamente como o Toolbox: `McpTool` + `AsProjectTool`.

Neste laboratório, o catálogo dá ao `MarketingAgent` produtos e preços reais para recomendar, e impede que o agente os invente. Veja [Foundry IQ: como o MarketingAgent conhece o catálogo de produtos](#foundry-iq-como-o-marketingagent-conhece-o-catálogo-de-produtos) para a explicação completa.

### Caso de uso implementado: campanhas de varejo personalizadas

A Julie implementa um workflow para campanhas de varejo:

1. O usuário descreve em linguagem natural o segmento de clientes desejado.
2. O `SqlAgent` gera a consulta T-SQL necessária para identificar os clientes e sua categoria de produto preferida.
3. O `SqlExecutor` executa a consulta no Fabric Warehouse.
4. O `query-customers` converte o resultado em registros tipados `Customer`.
5. O `write-campaign` chama o `MarketingAgent` uma vez por cliente, fornecendo o nome e a categoria preferida.
6. A Julie devolve uma mensagem de marketing personalizada por cliente em um documento JSON de campanha.

O `MarketingAgent` usa Web Search (via um Toolbox de Foundry) para incorporar informações atuais às mensagens, e o catálogo de produtos da Contoso (uma base de conhecimento do Foundry IQ) para recomendar produtos reais da categoria favorita do cliente, com seus preços. O resultado inclui o nome da campanha, a origem dos dados, os indicadores de dados de demonstração, os avisos e as mensagens personalizadas.

O workflow oferece três modos de dados:

- `auto`: usa o Fabric quando disponível e dados de demonstração claramente marcados quando não estiver.
- `real`: exige dados do Fabric e exibe os erros de SQL.
- `demo`: usa os clientes fictícios integrados sem consultar o Fabric.

Os clientes de demonstração usam endereços `@example.invalid`, e a resposta inclui os campos `dataSource`, `isDemoData` e `warning` para que os dados de teste não sejam confundidos com dados de produção.

> **Requisito sobre o tipo de agente:** o `kind` de um agente é imutável. Se um agente existente tiver outro tipo, o deployer o recria como agente hospedado.

## Continuidade da configuração

Este laboratório assume que você já completou:

- A implantação base da infraestrutura do Foundry (`pt/labs/foundry/setup.md` ou `codespaces-setup.md`)
- O fluxo de dados no Fabric do **Lab 1** (`../fabric/lab01-data-setup.md`)

> 🆕 **Pré-requisitos do Foundry IQ.** Este laboratório também precisa dos recursos que o `deploy.ps1` cria para o Foundry IQ: um serviço de busca, um deployment de embeddings, um container `knowledge` e a conexão do projeto. Se você implantou a infraestrutura **antes** de este laboratório incluir o Foundry IQ, vai executar a implantação novamente no [Passo 3](#passo-3-garantir-que-os-pré-requisitos-do-foundry-iq-existem): é seguro repeti-la e ela só adiciona o que estiver faltando.

## Checklist rápido

### 1) Verificar valores de conexão SQL

Para a configuração atualizada são usados estes valores:

- `FabricWarehouseSqlEndpoint`
- `FabricWarehouseDatabase`

Eles são obtidos da connection string SQL do Warehouse do Fabric:

- `FabricWarehouseSqlEndpoint` = `Data Source` sem `,1433`
- `FabricWarehouseDatabase` = `Initial Catalog`

### 2) Alternativa se você não seguir toda a sequência de labs

Se você não estiver seguindo toda a sequência de laboratórios, para o Lab 4 também pode usar um banco SQL standalone (por exemplo, Azure SQL Database), ajustando esses dois valores para o host e o nome de banco correspondentes.

### 3) Comportamento quando os valores do Fabric não são fornecidos

Se você não fornecer esses valores durante a configuração, a implantação da infraestrutura não falha, mas a conexão SQL do Lab 4 não é configurada automaticamente e precisa ser ajustada manualmente na Function App.

Nessa situação o `SqlExecutor` devolve um HTTP 400 e o `SqlAgent` não consegue devolver linhas. Com o valor padrão `JULIE_DATA_MODE=auto`, a Julie **ainda assim termina com sucesso** usando clientes de demonstração, e a resposta diz isso explicitamente. Veja [Modos de dados](#modos-de-dados-funcionar-sem-o-fabric).

## Configuração manual de permissões no Fabric (obrigatório para o Lab 4)

Após a implantação, verifique se a Managed Identity da Function App tem acesso ao workspace e ao banco SQL `retail`.

### Parte A — Acesso ao Workspace

1. Abra o workspace onde o banco de dados `retail` foi implantado.
2. Vá em **Manage access**.
3. Clique em **Add people or groups**.
4. Procure e adicione a identidade da Function App.
	- Nome esperado: `func-contosoretail-[sufixo]`
	- Exemplo: `func-contosoretail-siwhb`
5. Na função, selecione **Contributor** (se seu Fabric estiver em inglês) ou **Colaborador** (se estiver em português).
6. Clique em **Add**.

### Parte B — Usuário SQL e permissões no banco

1. Dentro do mesmo workspace, abra o banco de dados `retail`.
2. Clique em **New Query**.
3. Execute o seguinte código T-SQL para criar o usuário externo:

```sql
CREATE USER [func-contosoretail-[sufixo]] FROM EXTERNAL PROVIDER;
```

Exemplo real:

```sql
CREATE USER [func-contosoretail-siwhb] FROM EXTERNAL PROVIDER;
```

4. Em seguida, atribua permissões de leitura:

```sql
ALTER ROLE db_datareader ADD MEMBER [func-contosoretail-[sufixo]];
```

Exemplo real:

```sql
ALTER ROLE db_datareader ADD MEMBER [func-contosoretail-siwhb];
```

### Validação recomendada

- Aguarde de 1 a 3 minutos para a propagação das permissões.

## Arquitetura do projeto Julie (detalhe)

A solução agora está dividida em **dois projetos**:

```text
pt/labs/foundry/code/agents/
├── JulieAgent/            ← deployer + cliente de chat local (executa na sua máquina)
│   ├── SqlAgent.cs             definição do agente de prompt que gera T-SQL
│   ├── MarketingAgent.cs       definição do agente de prompt com duas ferramentas MCP: Web Search (Toolbox) e o catálogo de produtos (Foundry IQ)
│   ├── Program.cs              cria o Toolbox e a base de conhecimento, cria os subagentes, implanta a Julie, concede RBAC, abre o chat
│   ├── db-structure.txt        esquema do banco injetado no SqlAgent
│   ├── product-catalog.md      catálogo de produtos da Contoso indexado pelo Foundry IQ
│   └── appsettings.json
└── JulieHosted/           ← a própria agente (executa dentro do Foundry)
    ├── Program.cs              grafo do workflow, protocolo Responses, nós de consulta e laço
    ├── hosted.csproj
    └── appsettings.json
```

> 🔎 O `JulieAgent.cs`, que continha a definição do workflow em CSDL YAML, **não existe mais**. O trabalho dele agora é feito pelo `JulieHosted/Program.cs`.

> ⚠️ O `JulieHosted` é deliberadamente irmão do `JulieAgent`, não uma subpasta. Se estivesse aninhado, o `.csproj` pai absorveria as suas fontes e a compilação falharia com `CS8802` (múltiplos pontos de entrada).

## Que tipo de agente a Julie é agora?

A Julie é um **agente hospedado** cujo comportamento é um **workflow do Agent Framework**: uma aplicação em contêiner que o Foundry compila a partir do seu código-fonte, executa, escala e expõe através do protocolo **Responses**.

- `SqlAgent` e `MarketingAgent` continuam sendo **agentes de prompt**. Eles mantêm as suas instruções, as suas ferramentas (OpenAPI, Web Search) e o seu versionamento, e continuam visíveis e editáveis no playground do portal. A Julie chama cada um deles de dentro de um dos seus nós.
- A própria Julie não tem modelo nem instruções: ela é o grafo mais dois nós de código.

## Como a orquestração é implementada

O `JulieHosted/Program.cs` constrói um `AIAgent` e o registra com as extensões de hosting do Foundry:

```csharp
Workflow workflow = new WorkflowBuilder(queryCustomers)
    .AddEdge(queryCustomers, writeCampaign, label: "clientes")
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

`Workflow.AsAIAgent(...)` devolve um `AIAgent` comum (um `WorkflowHostAgent`), e é por isso que o workflow pode ser servido pelo mesmo protocolo Responses que qualquer outro agente hospedado.

### O grafo

```mermaid
flowchart LR
    A[query-customers] -->|clientes| B[write-campaign]
    B --> D([JSON da campanha])
    A -.->|uma vez| S[SqlAgent]
    S -.-> A
    B -.->|uma vez por cliente| M[MarketingAgent]
    M -.-> B
```

Dois nós, cada um envolvendo um agente de prompt:

| Nó | O que faz |
|---|---|
| `query-customers` | Pede o segmento ao `SqlAgent`, interpreta as linhas e **cai para clientes de demonstração** quando o Fabric SQL não está disponível |
| `write-campaign` | Percorre os clientes, chama o `MarketingAgent` uma vez para cada um e monta o JSON |

### Modos de dados: funcionar sem o Fabric

O `JULIE_DATA_MODE` decide o que acontece quando o lado SQL não está disponível:

| Modo | Comportamento |
|---|---|
| `auto` (padrão) | Tenta o `SqlAgent`; em caso de falha ou resultado vazio, usa clientes de demonstração claramente marcados |
| `real` | Nunca cai para o plano B — uma falha de SQL faz a execução falhar, que é o que você quer ao diagnosticar |
| `demo` | Nunca consulta o SQL, útil para ensaios offline |

O deployer o repassa a partir do `appsettings.json`:

```json
"JulieDataMode": "auto"
```

O plano B é **explícito, nunca silencioso**. Os clientes de demonstração usam endereços `@example.invalid`, e a campanha carrega `dataSource`, `isDemoData` e um `warning` explicando exatamente por que dados reais não foram usados.

### O laço: uma mensagem por cliente

Esta é a parte que torna a campanha útil. O `write-campaign` chama o `MarketingAgent` **uma vez por cliente**, passando o nome e a categoria favorita daquele cliente:

```csharp
[YieldsOutput(typeof(string))]
internal sealed class WriteCampaign(AIAgent marketingAgent) : Executor<CustomerQuery>("write-campaign")
{
    // O Web Search e o catálogo do Foundry IQ fazem o modelo acrescentar marcadores de citação
    // como 【6:0†source】. O corpo de um e-mail deve ser texto simples, então a Julie os remove.
    private static readonly Regex CitationMarker = new(@"\s*【[^】]*】", RegexOptions.Compiled);

    public override async ValueTask HandleAsync(
        CustomerQuery query, IWorkflowContext context, CancellationToken cancellationToken = default)
    {
        List<object> messages = [];

        foreach (var customer in query.Customers)
        {
            if (string.IsNullOrWhiteSpace(customer.Email)) continue;

            var reply = await marketingAgent.RunAsync(
                $"Cliente: {customer.FullName}. Categoria favorita: {customer.FavoriteCategory}.",
                cancellationToken: cancellationToken);

            messages.Add(new
            {
                to = customer.Email,
                subject = $"{customer.FirstName}, novidades em {customer.FavoriteCategory}",
                body = CitationMarker.Replace(reply.Text, string.Empty).Trim()
            });
        }
        // ... serializa a campanha e a emite
    }
}
```

Um cliente que compra **Bikes** recebe uma mensagem sobre um evento de ciclismo e modelos de bicicleta do catálogo; um que compra **Clothing**, uma sobre a semana de moda e as camisas (jerseys) do catálogo. Cada destinatário, o seu próprio texto.

> 💡 A API de grafos não tem fan-out dinâmico (N clientes → N invocações paralelas do mesmo nó), então o laço vive dentro do nó. É isso que torna possível hoje a personalização por cliente.

> 💡 **Por que a Julie remove as citações.** O Foundry IQ devolve referências para que um agente possa *citar* suas fontes, e o modelo costuma escrevê-las no meio do texto (`【6:0†source】`) mesmo quando o prompt o proíbe. Como o formato da saída é trabalho da Julie (é construído em C#, não em um prompt), a garantia vive aí. Cada mensagem leva cerca de 15–25 segundos, já que o `MarketingAgent` agora chama duas ferramentas.

### Ver o grafo

O workflow consegue imprimir a si mesmo como DOT do Graphviz, e o agente faz isso ao iniciar:

```csharp
Console.WriteLine(workflow.ToDotString());
```

Esta é a saída real do grafo da Julie:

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

Salve como `julie.dot` e renderize com o [Graphviz](https://graphviz.org/download/):

```bash
dot -Tsvg julie.dot -o julie.svg
```

O valor não é o desenho em si: o diagrama é gerado **a partir do grafo em execução**, então ele não pode divergir do código.

### Comportamento durante a inicialização

A aplicação hospedada resolve os agentes de prompt antes de construir o grafo. Se houver uma configuração de inicialização ausente, ela cria um workflow de um único nó que informa o erro pelo mesmo endpoint Responses:

```csharp
catch (Exception ex)
{
    StartupFailure failure = new(ex.Message);
    workflow = new WorkflowBuilder(failure).WithOutputFrom(failure).Build();
}
```

O contêiner inicia e a resposta contém `WORKFLOW_ERROR: ...` com a causa do problema.

O grafo executa a sequência declarada: consulta de clientes, geração da campanha personalizada e saída da campanha. O laço por cliente fica implementado dentro do `write-campaign`.

## Definição dos agentes especializados

### SqlAgent

O `SqlAgent.cs` define um agente do tipo `prompt` com instruções estritas para retornar exatamente 4 colunas (`FirstName`, `LastName`, `PrimaryEmail`, `FavoriteCategory`) e usa o `db-structure.txt` como contexto.

Instruções completas:

```text
Você é SqlAgent, um agente especializado em gerar consultas T-SQL
para o banco de dados da Contoso Retail.

Sua Única responsabilidade é receber uma descrição em linguagem natural
de um segmento de clientes e gerar uma consulta T-SQL válida que retorne
EXATAMENTE estas colunas:
- FirstName (nome do cliente)
- LastName (sobrenome do cliente)
- PrimaryEmail (e-mail do cliente)
- FavoriteCategory (a categoria de produto em que o cliente mais gastou)

Para determinar a FavoriteCategory, faça JOIN entre as tabelas de
pedidos, linhas de pedido e produtos, agrupe por categoria e selecione
a que tiver o maior valor total (SUM de LineTotal).

ESTRUTURA DO BANCO DE DADOS:
{dbStructure}

REGRAS:
1. SEMPRE retorne EXATAMENTE as 4 colunas: FirstName, LastName, PrimaryEmail, FavoriteCategory.
2. Use JOINs adequados entre customer, orders, orderline e product.
   - Para FavoriteCategory, priorize product.CategoryName.
   - NÃO dependa de productcategory, salvo se estritamente necessário.
3. Para FavoriteCategory, use uma subconsulta ou CTE que agrupe por categoria
   e selecione a de maior gasto (SUM(ol.LineTotal)).
4. Inclua somente clientes ativos (IsActive = 1).
5. Inclua somente clientes com PrimaryEmail não nulo e não vazio.
6. NÃO execute a consulta, apenas gere-a.
7. Retorne SOMENTE o código T-SQL, sem explicação, sem markdown,
   sem blocos de código. Apenas o SQL puro.
8. Responda sempre em português se precisar adicionar algum comentário SQL.
9. Use EXATAMENTE os nomes de colunas fornecidos no esquema; não invente colunas.
10. Garanta que a consulta seja compatível com SQL Server/Fabric Warehouse (T-SQL).
```

Racional de design:

- Restringir explicitamente as colunas reduz a ambiguidade na saída.
- Obrigar SQL puro (sem markdown) evita ambiguidade ao encadear a saída com a Julie.
- Injetar o `db-structure.txt` melhora a precisão dos joins e dos nomes de tabelas.

```csharp
return new PromptAgentDefinition(modelDeployment)
{
	Instructions = GetInstructions(dbStructure)
};
```

### MarketingAgent

O `MarketingAgent.cs` também é `prompt`, mas consome **dois servidores MCP**: Web Search através de um Toolbox de Foundry e o catálogo de produtos da Contoso através de uma base de conhecimento do Foundry IQ.

Instruções completas:

```text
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
```

Racional de design:

- Separar o marketing em um agente próprio desacopla a criatividade da lógica SQL.
- O Web Search traz contexto atual sem "contaminar" a Julie com buscas na web.
- O catálogo transforma um genérico "visite o nosso catálogo" em **recomendações reais**: o nome e o preço do produto vêm do seu próprio documento, não da memória do modelo.
- "Recomende SOMENTE produtos retornados pelo catálogo" é o que impede produtos inventados. Quando uma categoria não tem nenhum produto (por exemplo "Garden Tools"), o agente escreve uma mensagem sobre o evento e o catálogo, sem recomendar nada.
- Limitar o formato/saída facilita a consolidação posterior no JSON de campanha.
- O Toolbox centraliza a ferramenta web no nível do projeto: dá para versionar ou trocar o motor de busca sem recompilar o `MarketingAgent`.

```csharp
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
```

> 🔎 **Toolbox vs. ferramenta direta**: diferente do Anders (`OpenAPITool` embutida diretamente), o MarketingAgent consome Web Search através de um **Toolbox** exposto como servidor MCP. Veja a seção [Toolbox, Web Search e MCP](#toolbox-web-search-e-mcp-como-o-marketingagent-busca) mais abaixo para a explicação completa da teoria e de como isso se integra a este caso de uso.

> 🔎 **A única diferença entre as duas ferramentas** é o `ProjectConnectionId`: o Toolbox vive dentro do Foundry e se autentica com a identidade de quem chama, enquanto a base de conhecimento vive em outro serviço (Foundry IQ), então o Foundry precisa de uma **conexão do projeto** que diga como se autenticar nele. Veja [Foundry IQ: como o MarketingAgent conhece o catálogo de produtos](#foundry-iq-como-o-marketingagent-conhece-o-catálogo-de-produtos).

### Julie (hospedada)

A Julie **não tem instruções nem modelo próprios**. Esse é justamente o sentido da mudança: a orquestração é o grafo, não um prompt. O trabalho do modelo acontece dentro de `SqlAgent` e `MarketingAgent`, cada um com a sua própria implantação e as suas ferramentas.

O que antes era um prompt longo cheio de "primeiro chame isto, depois aquilo" agora é o formato do grafo mais um nó de código:

| Antes (YAML de workflow / ferramentas) | Agora (workflow do Agent Framework) |
|---|---|
| A ordem, escrita em prosa ou em ações YAML | A ordem são as arestas do grafo |
| Um modelo decide se obedece | O runtime executa as arestas |
| O formato de saída é pedido no prompt | A saída é montada pelo `WriteCampaign` em C# |
| Podia inventar destinatários | Não pode: o laço só percorre linhas que vieram do SQL |

O problema das alucinações desaparece por construção. A antiga versão workflow inventava destinatários como *John Doe* e *Jane Smith* quando o SQL não devolvia nada; aqui o laço não tem nada para percorrer, então a campanha volta vazia e com uma nota.

## Toolbox, Web Search e MCP: como o MarketingAgent busca

Esta seção aprofunda a teoria por trás da ferramenta de busca do `MarketingAgent`: o que é um Toolbox, o que é Web Search, como o protocolo MCP os conecta, e como tudo isso se traduz no código real deste laboratório.

### O que é um Toolbox no Microsoft Foundry?

Um **Toolbox** é um recurso do Foundry que agrupa um conjunto curado de ferramentas (busca web, APIs, outros servidores MCP, etc.) atrás de um **único endpoint compatível com MCP**. Em vez de cada agente declarar suas próprias ferramentas uma a uma, o Toolbox as centraliza no nível de **projeto**, e qualquer agente que aponte para esse endpoint as "herda" automaticamente.

A Microsoft descreve o ciclo de vida de um Toolbox em quatro pilares:

| Pilar | O que resolve |
|---|---|
| **Build** | Criar o Toolbox e configurar quais ferramentas ele contém (uma chamada de data-plane via SDK, sem Bicep/ARM envolvido) |
| **Discover** | Qualquer cliente MCP (incluindo um agente) pode listar quais ferramentas o Toolbox expõe sem precisar conhecê-las de antemão |
| **Consume** | Os agentes se conectam ao endpoint MCP do Toolbox para invocar as ferramentas em tempo de execução |
| **Govern** | O Toolbox versiona seu conteúdo (`v1`, `v2`, ...) e centraliza permissões/autenticação no nível do projeto, independentemente de cada agente que o consome |

O ponto-chave de design é que o Toolbox **desacopla a ferramenta do agente**: dá para adicionar, remover ou versionar uma ferramenta dentro do Toolbox sem tocar nem recompilar nenhum agente que o consome — algo impossível com o padrão de "ferramenta embutida diretamente" que o Anders usa.

No SDK .NET isso se reflete em **duas famílias de tipos distintas**:

| Família | Exemplos | Onde pode ser usada |
|---|---|---|
| `ProjectsAgentTool` (ferramenta direta) | `OpenAPITool`, `BingGroundingTool`, `AzureAISearchTool` | Diretamente em `Tools` de um `DeclarativeAgentDefinition` — o padrão do Anders |
| `ToolboxTool` (ferramenta de toolbox) | `WebSearchToolboxTool`, `AzureAISearchToolboxTool`, `OpenApiToolboxTool`, `MCPToolboxTool` | **Somente** dentro de uma versão de Toolbox (`AgentToolboxes.CreateVersion(...)`); nunca diretamente na definição de um agente |

### Web Search: o motor por trás do Toolbox

`WebSearchToolboxTool` é a ferramenta que adicionamos ao Toolbox do `MarketingAgent`. É o motor de busca web **já disponível em caráter geral (GA)** do Microsoft Foundry, administrado inteiramente pela Microsoft:

- **Não exige nenhum recurso externo**: diferente do Grounding with Bing Search (que exigia criar uma conta `Microsoft.Bing/accounts` e uma conexão com chave de API, como fazia a versão anterior deste laboratório), o Web Search não precisa de nenhuma conta, conexão nem credencial própria — a Microsoft gerencia o recurso subjacente por você.
- **Ainda tem custo**: mesmo sem exigir provisionamento, o Web Search é cobrado da mesma forma que o Grounding with Bing Search (são o mesmo motor por trás). Não precisar criar um recurso não significa que seja gratuito.
- **É a recomendação oficial da Microsoft** para substituir o Grounding with Bing Search em novos projetos.
- **Só existe como `ToolboxTool`**: ainda não há um `WebSearchTool` direto para agentes de prompt no SDK — por isso essa mudança exigiu introduzir um Toolbox, e não foi uma simples troca do tipo de ferramenta.

> 💡 O [**Web IQ**](https://aka.ms/WebIQLearn) é o conjunto de APIs de busca e grounding web da Microsoft. Já está disponível para clientes do Azure (sujeito aos seus termos de uso), mas exige uma assinatura paga (os créditos do Azure não se aplicam) e seu consumo é cobrado à parte. A ferramenta Web Search do Foundry só o usa quando é adicionada diretamente a um agente; o Toolbox deste lab usa o Grounding with Bing Search, então aqui não é necessário nenhum recurso do Web IQ.

### MCP: o protocolo que conecta o agente ao Toolbox

**MCP (Model Context Protocol)** é um padrão aberto, baseado em JSON-RPC 2.0, para expor ferramentas a agentes de IA através de uma interface uniforme: um cliente MCP abre uma sessão contra um servidor MCP, pode listar quais ferramentas ele expõe (`list_tools`) e invocá-las (`call_tool`), independentemente da tecnologia por trás do servidor.

Cada Toolbox do Foundry **é, nem mais nem menos, um servidor MCP** que hospeda as ferramentas que você configurou. Ele expõe duas variantes de endpoint:

| Endpoint | Padrão | Quando usar |
|---|---|---|
| **Developer** (versão específica) | `{project_endpoint}/toolboxes/{nome}/versions/{version}/mcp?api-version=v1` | Testar ou validar uma versão específica antes de promovê-la a default |
| **Consumer** (sempre a versão padrão) | `{project_endpoint}/toolboxes/{nome}/mcp?api-version=v1` | Conectar agentes — usando esse endpoint, promover uma nova versão do Toolbox nunca exige tocar ou recompilar o agente |

A autenticação contra o endpoint do Toolbox usa o Microsoft Entra ID com a própria identidade de quem chama (o agente, no caso de um agente hospedado; o processo que invoca a API, no caso de um agente de prompt) — não é preciso gerenciar tokens nem chaves de API separadamente, já que o Web Search também não precisa se autenticar contra nenhum terceiro.

**Como um agente de *prompt* (não hospedado) se conecta a esse servidor MCP?** Diferente dos agentes hospedados — que usam o `HostedMcpToolboxAITool` do Agent Framework, resolvido em tempo de execução via um esquema lógico `foundry-toolbox://` próprio do sandbox do Foundry —, um agente de prompt como o `MarketingAgent` usa o mecanismo **genérico** de MCP do SDK da OpenAI, em dois passos:

```csharp
// 1) Um McpTool genérico, apontando para QUALQUER servidor MCP por URL http(s)
//    (o endpoint "consumer" do Toolbox é apenas um caso particular)
McpTool mcpTool = ResponseTool.CreateMcpTool(
    serverLabel: "marketing-websearch",
    serverUri: toolboxMcpEndpoint,
    toolCallApprovalPolicy: GlobalMcpToolCallApprovalPolicy.NeverRequireApproval);

// 2) A ponte que a torna compatível com a definição declarativa do agente
ProjectsAgentTool webSearchTool = ProjectsAgentTool.AsProjectTool(mcpTool);
```

Esse detalhe é importante: **o mesmo mecanismo funciona com qualquer servidor MCP externo**, não só com um Toolbox do Foundry. Um Toolbox nada mais é que a implementação própria do Foundry de um servidor MCP, com o benefício adicional de versionamento e governança centralizada no nível do projeto — mas a "fiação" do lado do agente é idêntica à que você usaria para se conectar a qualquer servidor MCP público.

### Da teoria ao nosso caso: como conectamos isso no MarketingAgent

O fluxo completo, desde que o `Program.cs` arranca até o `MarketingAgent` responder com um evento real, é:

```mermaid
flowchart LR
    J[Julie<br/>hosted] -->|AsAIAgent.RunAsync| M[MarketingAgent<br/>prompt agent]
    M -->|McpTool + AsProjectTool| T[Toolbox MCP endpoint<br/>marketing-websearch-toolbox]
    T -->|contém| W[WebSearchToolboxTool]
    W -->|busca| WEB([Web])
```

Passo a passo, tal como está implementado em [Program.cs](code/agents/JulieAgent/Program.cs) e [MarketingAgent.cs](code/agents/JulieAgent/MarketingAgent.cs):

1. **`Program.cs`** cria (ou reutiliza, se já existir) uma versão de Toolbox chamada `marketing-websearch-toolbox` que contém um único `WebSearchToolboxTool` — sem conexão nem credenciais, assim como criar um agente.
2. Calcula a URL do endpoint **consumer** do Toolbox a partir do endpoint do projeto: `{foundryEndpoint}/toolboxes/marketing-websearch-toolbox/mcp?api-version=v1`.
3. Passa essa URL para `MarketingAgent.GetAgentDefinition(...)`, que constrói o `McpTool` + `AsProjectTool` do Web Search e o anexa ao agente. O mesmo método adiciona uma segunda ferramenta, o catálogo do Foundry IQ, explicada na [próxima seção](#foundry-iq-como-o-marketingagent-conhece-o-catálogo-de-produtos).
4. Quando a **Julie** (agente hospedado, sem mudanças) invoca o `MarketingAgent` como sub-agente — via `projectClient.AsAIAgent(...).RunAsync(...)`, o mesmo mecanismo que ela usa para chamar o `SqlAgent` —, o modelo do `MarketingAgent` decide invocar a ferramenta de busca; o Foundry abre uma sessão MCP contra o Toolbox, executa a busca com o `WebSearchToolboxTool` e devolve os resultados ao modelo como qualquer outra chamada de ferramenta.

Isso já foi validado de ponta a ponta em produção: ao testar o fluxo completo, a Julie gerou uma campanha de marketing citando um evento real e vigente (*UCI Gran Fondo World Series 2026*) para um cliente do segmento "Bikes" — confirmando que a cadeia completa Toolbox → MCP → agente de prompt → agente hospedado funciona igual ao que funcionava antes com o Bing, mas sem precisar de nenhuma conexão nem recurso externo.

Com isso, o mapa das três formas de consumir ferramentas que convivem neste workshop fica assim:

| Agente | Tipo | Como consome sua ferramenta |
|---|---|---|
| **Anders** | prompt | `OpenAPITool` embutida diretamente na definição do agente |
| **MarketingAgent** (web) | prompt | `McpTool` + `AsProjectTool` apontando para o endpoint MCP de um **Toolbox** |
| **MarketingAgent** (catálogo) | prompt | `McpTool` + `AsProjectTool` + `ProjectConnectionId` apontando para o endpoint MCP de uma **base de conhecimento do Foundry IQ** |
| **Julie** | hospedado (workflow) | Não tem ferramentas próprias — orquestra `SqlAgent` e `MarketingAgent` como sub-agentes a partir do código |

## Foundry IQ: como o MarketingAgent conhece o catálogo de produtos

Esta seção explica a peça que dá ao `MarketingAgent` conhecimento sobre a própria Contoso: o que é o Foundry IQ, quais recursos participam, quem cria cada um e como o agente chega até eles.

### O que é o Foundry IQ?

**O Foundry IQ é o novo nome do Azure AI Search.** É o mesmo serviço: o tipo de recurso (`Microsoft.Search/searchServices`), os endpoints (`https://<nome>.search.windows.net`), os SDKs e as versões de API não mudaram. O que o novo nome destaca é a camada projetada para agentes, que fica sobre o motor de busca clássico:

| Nível | O que você consulta | O que você recebe |
|---|---|---|
| **Busca clássica** | Um **índice** que você projetou (esquema, campos) | Documentos ordenados por relevância |
| **Knowledge base** (*agentic retrieval*) | Uma ou mais **knowledge sources** | Passagens relevantes com **referências**, ou uma resposta sintetizada |

As peças do segundo nível:

| Conceito | O que é |
|---|---|
| **Knowledge source** | Uma conexão com conteúdo (um container de Blob, SharePoint, OneLake, a web...). Para fontes indexadas, o Foundry IQ gera todo o pipeline de ingestão: data source, skillset (chunking + embeddings), índice e indexer |
| **Knowledge base** | O endpoint de recuperação com o qual os agentes conversam. Agrupa knowledge sources e define como a recuperação se comporta |
| **Agentic retrieval** | O pipeline de consulta: pode dividir uma pergunta em subconsultas, executá-las em paralelo, reordenar semanticamente os resultados e devolvê-los com referências |
| **Retrieval reasoning effort** | `minimal`, `low` ou `medium`: quanto um modelo de linguagem participa do planejamento das consultas |

> ℹ️ **Maturidade.** O motor de recuperação usado neste laboratório é o contrato de disponibilidade geral (`api-version=2026-10-01`). A *conexão do projeto* do tipo `RemoteTool`, que permite a um agente do Foundry chegar à knowledge base, é um recurso em pré-visualização do Foundry, como o Toolbox e os agentes hospedados que o restante do laboratório já usa.

### Por que o MarketingAgent precisa dele

Antes desta mudança, o `MarketingAgent` só sabia o que o Web Search lhe contava, então toda mensagem terminava do mesmo jeito:

```text
...Visite o catálogo online da Contoso Retail para encontrar os melhores produtos da categoria.
```

Com o catálogo como base de conhecimento, o mesmo agente escreve algo assim (exemplo de saída deste laboratório, para um cliente cuja categoria favorita é **Bikes**):

```text
...Para apoiar suas ambições no ciclismo de estrada, dê uma olhada na Road-150 da Contoso Outdoor,
por $3,578.27, nossa bicicleta de corrida topo de linha, com quadro ultraleve e transmissão de alto
nível, criada para competições e subidas longas e rápidas, ou na Road-450, por $1,457.99, uma escolha
confiável para pedaladas de clube e eventos de fim de semana, com trocas de marcha suaves e frenagem segura.
```

Os dois produtos e os dois preços vêm do `product-catalog.md`, não da memória do modelo. E quando uma categoria não tem nenhum produto no catálogo (experimente *Garden Tools*), o agente **não** inventa um.

### As peças e quem cria cada uma

O Foundry IQ segue a mesma divisão do restante do laboratório: **a infraestrutura vai no Bicep, os objetos de data-plane vão no código** (como o Toolbox).

| Peça | O que é | Criada por |
|---|---|---|
| Serviço de busca `srch-contosoretail-{suffix}` | O motor do Foundry IQ. A camada é escolhida com o parâmetro `searchSku` (padrão `basic`) | `main.bicep` |
| Deployment `embedding-deployment` | `text-embedding-3-small`, usado para vetorizar o catálogo | `main.bicep` |
| Container `knowledge` | Container de Blob que guarda o catálogo | `main.bicep` |
| Função *Storage Blob Data Reader* | Permite que a **identidade do serviço de busca** leia o catálogo | `main.bicep` |
| Função *Cognitive Services User* | Permite que a **identidade do serviço de busca** chame o modelo de embeddings | `main.bicep` |
| Função *Search Index Data Reader* | Permite que a **identidade do projeto Foundry** consulte a knowledge base | `main.bicep` |
| Conexão do projeto `foundryiq-kb-connection` | Tipo `RemoteTool`, autenticada com a managed identity do projeto. Aponta para o endpoint MCP da knowledge base | `main.bicep` |
| Blob `product-catalog.md` | O catálogo de produtos, enviado ao `knowledge` | `JulieAgent/Program.cs` |
| Knowledge source `contoso-catalog-ks` | Aponta para o container; gera o data source, o skillset, o índice e o indexer | `JulieAgent/Program.cs` |
| Knowledge base `contoso-catalog-kb` | O que o `MarketingAgent` consulta | `JulieAgent/Program.cs` |

Os nomes do container, da knowledge base e da conexão aparecem tanto no `main.bicep` quanto no `Program.cs`. Se mudar um, mude o outro.

#### O catálogo

O `product-catalog.md` tem uma seção `##` por **categoria**, com o nome exatamente igual ao da coluna `CategoryName` da tabela `product` (*Road Bikes*, *Helmets*, *Camping Stoves*, *Wheels*...). Isso importa porque o `SqlAgent` devolve `FavoriteCategory` a partir dessa coluna, e o `MarketingAgent` pesquisa o catálogo com ela. Cada produto repete sua categoria no próprio texto, de modo que qualquer passagem recuperada isoladamente ainda diz a que categoria pertence:

```markdown
## Road Bikes

Brand: Contoso Outdoor. Family: Bikes. Fast, efficient bikes for road racing, gran fondos, ...

### Road-450: $1,457.99
Category: Road Bikes. A dependable road bike for club rides and weekend events, with smooth
shifting and confident braking.
```

Os preços são os preços de tabela do banco de dados de exemplo. O catálogo cobre **o que os clientes da Contoso realmente compram**: ciclismo e, em menor medida, camping e trilhas.

#### O que o `Program.cs` cria

A knowledge source diz ao Foundry IQ onde está o catálogo e como vetorizá-lo. Repare que a connection string não tem chave: é um `ResourceId=`, e o serviço de busca lê os blobs com a **sua própria managed identity**:

```csharp
var sourceDefinition = new
{
    name = "contoso-catalog-ks",
    kind = "azureBlob",
    azureBlobParameters = new
    {
        connectionString = $"ResourceId={storageResourceId};",   // sem chave: managed identity
        containerName = "knowledge",
        ingestionParameters = new
        {
            contentExtractionMode = "minimal",                    // texto simples e Markdown
            embeddingModel = new { kind = "azureOpenAI", azureOpenAIParameters = new {
                resourceUri = "https://<account>.cognitiveservices.azure.com/",
                deploymentId = "embedding-deployment", modelName = "text-embedding-3-small" } }
        }
    }
};
```

A knowledge base agrupa a fonte e fixa como a recuperação funciona:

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

Duas decisões que vale a pena entender:

- **Reasoning effort `minimal`.** Nenhum modelo de linguagem planeja as consultas dentro do Foundry IQ: o próprio modelo do `MarketingAgent` já as escreve (ele as envia no argumento `queries` da ferramenta). O resultado é a menor latência e nenhum modelo extra para implantar ou autorizar. `low` e `medium` acrescentam um modelo de planejamento; a knowledge base só aceita os modelos listados para a sua versão de API, que no momento da escrita não incluíam o `gpt-5.1`.
- **Saída `extractiveData`.** A knowledge base devolve as passagens correspondentes, não uma resposta pronta. O agente decide como usá-las. É isso que permite ao `MarketingAgent` combinar um evento e um produto em uma única mensagem.

A descrição da knowledge base não é decoração: ela é copiada para a descrição da ferramenta `knowledge_base_retrieve`, para que o agente saiba o que a knowledge base contém e quando usá-la.

### Como o agente chega à base de conhecimento

```mermaid
flowchart LR
    M[MarketingAgent<br/>prompt agent] -->|McpTool + ProjectConnectionId| C[Conexão do projeto<br/>foundryiq-kb-connection]
    C -->|managed identity do projeto<br/>Search Index Data Reader| K[Knowledge base<br/>contoso-catalog-kb]
    K --> S[Knowledge source<br/>contoso-catalog-ks]
    S --> I[(Índice<br/>11 chunks)]
    B[(Blob: knowledge/<br/>product-catalog.md)] -.->|indexer, identidade do serviço de busca| I
```

**Não há chaves em lugar nenhum.** Três identidades diferentes participam, cada uma com o mínimo de que precisa:

| Identidade | O que faz | Função que possui |
|---|---|---|
| **Seu usuário** | Envia o catálogo e cria a knowledge source e a knowledge base (a partir do `Program.cs`) | *Search Service Contributor*, *Search Index Data Contributor*, *Storage Blob Data Contributor* |
| **Serviço de busca** | Lê o catálogo do Blob e chama o modelo de embeddings durante a indexação | *Storage Blob Data Reader*, *Cognitive Services User* |
| **Projeto Foundry** | Consulta a knowledge base em nome do agente | *Search Index Data Reader* |

A ferramenta que o agente enxerga se chama `knowledge_base_retrieve`, a que o Foundry Agent Service usa para consultar uma knowledge base. O agente a chama com algumas consultas curtas (`"Road Bikes"`) e recebe as passagens correspondentes mais as referências da sua fonte, que o modelo costuma escrever no meio do texto como `【6:0†source】`.

> 🔎 A conexão é o que diferencia isto do Toolbox. O Web Search vive dentro do Foundry e reutiliza a identidade de quem chama; a knowledge base vive em **outro serviço**, então o Foundry precisa de uma conexão que diga *onde* ele está e *qual identidade* apresentar.

### Custo e camada de preço

O Foundry IQ adiciona um recurso cobrado ao laboratório, e você escolhe a camada dele ao implantar:

```powershell
.\deploy.ps1 -TenantName "<seu-tenant-temporario>"                      # basic (padrão)
.\deploy.ps1 -TenantName "<seu-tenant-temporario>" -SearchSku free      # sem custo, mas com uma pegadinha
```

| `searchSku` | Custo | Notas |
|---|---|---|
| `basic` (padrão) | Cerca de US$ 2,5 por dia enquanto existir | Funciona em qualquer assinatura |
| `free` | Nenhum | Apenas **um** serviço de busca gratuito por assinatura. Se você já tiver um, a implantação falha com `ServiceQuotaExceeded` |
| `standard` | Maior | Para catálogos de tamanho de produção; não é necessário aqui |

A recuperação deste laboratório usa a franquia mensal gratuita de tokens do agentic retrieval, e o custo dos embeddings é desprezível (um único documento pequeno). **Apague o grupo de recursos ao terminar o workshop** para interromper a cobrança do serviço de busca.

## O que o Program.cs faz exatamente?

O `JulieAgent/Program.cs` não contém lógica de negócio de campanhas; o seu papel é operacional:

1. Carregar o `appsettings.json`.
2. Ler o `db-structure.txt`.
3. Baixar a spec OpenAPI da Function App (se disponível).
4. Criar ou reutilizar o Toolbox de Web Search usado pelo `MarketingAgent` (sem conexão nem credenciais: é uma chamada de data-plane, assim como criar um agente).
5. **Preparar a base de conhecimento do Foundry IQ**: enviar o `product-catalog.md` ao container `knowledge`, criar ou atualizar a knowledge source e a knowledge base, e esperar até que o catálogo esteja indexado. Cada etapa é idempotente, então executar o programa de novo é seguro e incorpora qualquer mudança que você tenha feito no catálogo.
6. Criar ou reutilizar os subagentes de **prompt** no Foundry.
7. Implantar a **Julie** como agente hospedado a partir da pasta de código `JulieHosted`.
8. Conceder à identidade da Julie a função de que ela precisa no projeto.
9. Abrir um chat interativo com a Julie.

O helper `EnsureAgent(...)` implementa o padrão **procurar → decidir sobrescrita → criar versão** para os dois agentes de prompt:

```csharp
await EnsureAgent(SqlAgent.Name, SqlAgent.GetAgentDefinition(modelDeployment, dbStructure, openApiSpecJson));
await EnsureAgent(MarketingAgent.Name, MarketingAgent.GetAgentDefinition(
    modelDeployment, marketingToolboxEndpoint, knowledgeBaseMcpEndpoint, knowledgeBaseConnectionName));
```

A Julie é implantada a partir do código-fonte com `CreateAgentVersionFromCodeAsync`:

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

Depois o deployer consulta o status até a versão chegar a `active` e roteia o endpoint do agente para ela:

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

Por fim, o chat aponta para o endpoint do agente hospedado:

```csharp
ProjectResponsesClient responseClient = projectClient.ProjectOpenAIClient
    .GetProjectResponsesClientForAgentEndpoint(julieAgentName);
```

> ⚠️ **A saída de build local quebra a compilação remota.** O SDK envia a pasta como está; um `bin/` ou `obj/` desatualizado faz a compilação remota falhar com `CS2001`. O deployer apaga as duas pastas antes de empacotar. Pelo mesmo motivo, os arquivos remanescentes de `dotnet new web` (como a pasta `Properties/`) foram removidos: as subpastas não são enviadas, mas o build ainda as procura e falha com `MSB3030`.

> ⚠️ **Versões de pacotes.** O quickstart oficial fixa `Azure.AI.Projects 2.1.0-beta.4`, que é **incompatível** com o Agent Framework e produz `NU1605`. Os dois projetos deste laboratório usam `Azure.AI.Projects 3.0.0-beta.2`.

## Identidade e permissões do agente hospedado

Um agente hospedado executa com **a sua própria identidade do Microsoft Entra**, exposta como `instance_identity.principal_id` no objeto agente. Essa identidade nasce **sem nenhuma função**, então a Julie nem sequer consegue ler as definições de `SqlAgent` e `MarketingAgent` até você conceder acesso a ela.

Sintoma quando a função está faltando:

```text
HTTP 403: Forbidden
Identity(object id: ...) does not have permissions for
Microsoft.CognitiveServices/accounts/AIServices/agents/read actions.
```

Duas coisas vale a pena saber:

| Função | O que concede | Suficiente para a Julie? |
|---|---|---|
| `Foundry Agent Consumer` | apenas `.../endpoints/interact/action` | ❌ Não — a Julie continua recebendo 403 em `agents/read` |
| `Foundry User` | data actions `Microsoft.CognitiveServices/*` | ✅ Sim |

- A função precisa ser atribuída no escopo do **projeto** (`.../accounts/<conta>/projects/<projeto>`). Atribuí-la somente no escopo da conta não foi suficiente na prática.
- O `principal_id` **muda toda vez que o objeto agente é apagado e recriado**, que é exatamente o que acontece ao migrar a Julie de `workflow` para `hosted`.

Por causa desse último ponto, **o deployer faz a atribuição ele mesmo** em cada execução, logo após a Julie ficar ativa:

```text
[RBAC] Concedendo 'Foundry User' à identidade da Julie 95c37595-306b-434c-9033-da90333cc2bd...
[RBAC] Papel atribuído. Pode levar cerca de um minuto para fazer efeito.
```

Se a sua conta não puder criar atribuições de função, o deployer não quebra: ele imprime o comando exato para você executar.

```bash
az role assignment create \
  --role "Foundry User" \
  --assignee-object-id <principal-id> \
  --assignee-principal-type ServicePrincipal \
  --scope "/subscriptions/<sub>/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-<suffix>/projects/aip-contosoretail-<suffix>"
```

> 🔐 Para que o deployer possa fazer isso por você, a sua própria conta precisa de **Foundry Project Manager** no projeto ou **Owner** no grupo de recursos. Veja o `setup.md`.

## Passos do laboratório

### Passo 1: Configurar appsettings.json

Abra `pt/labs/foundry/code/agents/JulieAgent/appsettings.json` e substitua todos os valores `<suffix>` pelos outputs da implantação:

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

Todos esses valores são obtidos da saída do script de implantação (ou do portal → recurso de AI Foundry → **Project settings** → **Overview**). `SubscriptionId` e `ResourceGroupName` são usados para conceder à Julie o papel **Foundry User** sobre o projeto e para dizer ao Foundry IQ qual storage account guarda o catálogo; não têm relação com a ferramenta de Web Search do `MarketingAgent`, que não precisa de nenhuma conexão nem credencial. `SearchEndpoint` e `StorageAccountName` são os dois valores novos do Foundry IQ: o script de implantação os imprime como **Search Endpoint** e **Storage Account**.

### Passo 2: Garantir que as permissões do Fabric estão configuradas

Antes de executar, confirme que você já completou a seção **Configuração manual de permissões no Fabric** deste documento (Partes A e B). Se não tiver feito, a Function App não conseguirá executar SQL contra o Warehouse e o `SqlAgent` falhará.

### Passo 3: Garantir que os pré-requisitos do Foundry IQ existem

O `MarketingAgent` agora consulta um catálogo de produtos, então duas coisas precisam estar prontas antes de executar a Julie. Se você implantou a infraestrutura **depois** de o Foundry IQ ser adicionado ao laboratório, as duas já estão feitas e você pode ir direto ao Passo 4. Caso contrário, faça o seguinte.

**1. Implante os recursos do Foundry IQ.** Execute o script de implantação novamente, a partir da pasta `setup/op-flex`. Ele é idempotente: mantém o que você já tem e só adiciona o serviço de busca, o deployment de embeddings, o container `knowledge`, as três funções e a conexão do projeto.

```powershell
cd /workspaces/multi-agentic-workshop/pt/labs/foundry/setup/op-flex
pwsh ./deploy.ps1 -TenantName "<seu-tenant-temporario>"
```

A camada do serviço de busca é o parâmetro `-SearchSku`: `basic` por padrão (cerca de US$ 2,5 por dia), ou `free` se você não tiver outro serviço de busca gratuito na assinatura. Veja [Custo e camada de preço](#custo-e-camada-de-preço).

> ⏱️ Criar o serviço de busca é a parte mais lenta da implantação. Pode levar 10 minutos ou mais; isso é normal.

Ao terminar, o resumo mostra duas linhas novas. Copie-as para o `appsettings.json` (Passo 1) se ainda não o fez:

```text
  Search Service (Foundry IQ): srch-contosoretail-<suffix> [basic]
  Search Endpoint:             https://srch-contosoretail-<suffix>.search.windows.net
```

**2. Dê ao seu próprio usuário as funções do Foundry IQ.** O deployer da Julie envia o catálogo e cria a base de conhecimento **com a sua identidade**. Ser Owner não basta, porque as funções que cobrem essas operações de dados são separadas da propriedade. Execute o `assign-role.sh` novamente: além de *Cognitive Services User*, agora ele atribui *Search Service Contributor*, *Search Index Data Contributor* e *Storage Blob Data Contributor* no grupo de recursos.

```bash
cd /workspaces/multi-agentic-workshop/pt/labs/foundry/setup
bash assign-role.sh
```

Aguarde cerca de um minuto para as funções se propagarem. Se você pular isto, o programa para com uma mensagem clara que inclui as funções que estão faltando (`[Foundry IQ] Não foi possível enviar o catálogo (403)...`).

### Passo 4: Implantar e executar a Julie

O deployer local requer o [SDK do .NET 10](setup.md#pré-requisitos). O Foundry também compila e executa o agente hospedado no .NET 10 (`dotnet_10`).

No terminal, a partir da raiz do repositório:

```bash
cd /workspaces/multi-agentic-workshop/pt/labs/foundry/code/agents/JulieAgent
dotnet run
```

Ao iniciar, o programa:

1. Baixa a spec OpenAPI da Function App (pode levar alguns segundos).
2. Cria (ou reutiliza) o Toolbox de Web Search.
3. **Prepara a base de conhecimento do Foundry IQ**: envia o catálogo, cria a knowledge source e a knowledge base, e espera a indexação terminar.
4. Pergunta se você quer recriar `SqlAgent` e `MarketingAgent`. Responda `n` para manter os existentes. Responda `s` para o `MarketingAgent` se ele foi criado antes de este laboratório incluir o catálogo: ele precisa ser recriado para receber a nova ferramenta.
5. Verifica o `kind` da `Julie` existente. Se ela ainda for um `workflow`, pede permissão para apagá-la, porque o `kind` não pode ser alterado no lugar.
6. Envia a pasta `JulieHosted` e aguarda o Foundry compilar e provisionar.
7. Atribui a função `Foundry User` à nova identidade da Julie.
8. Abre um chat interativo no terminal.

Saída esperada:

```text
[Foundry] Procurando o toolbox 'marketing-websearch-toolbox'...
[Foundry] Toolbox 'marketing-websearch-toolbox' já existe, será reutilizado.
[Foundry IQ] Enviando 'product-catalog.md' (21610 bytes) para stcontosoretail<suffix>/knowledge...
[Foundry IQ] Criando/atualizando a knowledge source 'contoso-catalog-ks'...
[Foundry IQ] Indexando o catálogo (chunking + embeddings)...
[Foundry IQ] Indexer inProgress... (1/60)
[Foundry IQ] Catálogo indexado: 11 chunks.
[Foundry IQ] Criando/atualizando a knowledge base 'contoso-catalog-kb'...
[Foundry IQ] Knowledge base 'contoso-catalog-kb' pronta.
[Foundry] Procurando o agente 'SqlAgent'...
[Foundry] Agente 'SqlAgent' encontrado
[Foundry] Apagar 'SqlAgent' e recriá-lo do zero? (s/N): n
[Foundry] O 'SqlAgent' existente será mantido.
...
[Foundry] Agente 'Julie' não encontrado. Um novo será criado.
[Foundry] Enviando o código do agente hospedado Julie a partir de .../JulieHosted...
[Foundry] Versão 1 da Julie criada. Aguardando o provisionamento...
[Foundry] Status do provisionamento: creating (1/60)
[Foundry] Status do provisionamento: creating (2/60)
[Foundry] Status do provisionamento: active (3/60)
[Foundry] Endpoint da Julie roteado para a versão 1
[RBAC] Concedendo 'Foundry User' à identidade da Julie 95c37595-...
[RBAC] Papel atribuído. Pode levar cerca de um minuto para fazer efeito.

[Foundry] Todos os agentes estão prontos.

=== Chat com Julie (digite 'sair' para terminar) ===
```

> ⏱️ A primeira implantação leva alguns minutos porque o Foundry compila o projeto remotamente. As execuções seguintes com o código inalterado são muito mais rápidas.

> 💡 As linhas do Foundry IQ se repetem em toda execução, e isso é intencional: se você editar o `product-catalog.md`, a próxima execução o envia e o reindexa, de modo que o agente vê a mudança sem nenhum outro passo.

### Passo 5: Verificar a atribuição de função

```bash
az role assignment list \
  --scope "/subscriptions/<sub>/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/ais-contosoretail-<suffix>/projects/aip-contosoretail-<suffix>" \
  --query "[?roleDefinitionName=='Foundry User'].{principal:principalId, role:roleDefinitionName}" -o table
```

O `principal_id` da Julie precisa aparecer na lista. Se não aparecer, execute o comando `az role assignment create` da seção anterior.

### Passo 6: Explorar a base de conhecimento

Antes de testar o fluxo completo, veja o que o Foundry IQ construiu a partir do catálogo. Este é o melhor momento para entender o que o agente vai "enxergar".

**1. Veja no portal do Azure.** Abra o grupo de recursos → o serviço de busca `srch-contosoretail-<suffix>` (tipo *Foundry IQ (Azure AI Search)*) e confira:

| Onde no portal | O que você deve ver |
|---|---|
| **Agentic retrieval** → **Knowledge sources** | `contoso-catalog-ks`, do tipo *Azure Blob* |
| **Agentic retrieval** → **Knowledge bases** | `contoso-catalog-kb`, com a fonte acima e reasoning effort de recuperação *minimal* |
| **Search management** → **Indexers** | `contoso-catalog-ks-indexer`, última execução *Success* |
| **Search management** → **Indexes** | `contoso-catalog-ks-index`, com o catálogo dividido em **11 chunks** |

Repare que você não criou o índice, o indexer nem o skillset: a knowledge source gerou todos eles (abra também **Data sources** e **Skillsets**). Esse é o valor da API de nível mais alto.

**2. Consulte você mesmo o índice gerado.** Abra **Search management** → **Indexes** → `contoso-catalog-ks-index` → **Search explorer** e pesquise `Road Bikes`, depois `Camping Stoves`, depois `Garden Tools`. Nas duas primeiras voltam as passagens do catálogo; na última não volta nada relevante, porque o catálogo não tem essa categoria. Essa é a matéria-prima que o `MarketingAgent` recebe, e o motivo pelo qual ele não inventa um produto.

> ℹ️ A knowledge base está configurada com reasoning effort de recuperação `minimal`, que aceita *intenções* de busca em vez de mensagens de chat. Por isso este passo consulta o índice com o Search explorer e o próximo testa a knowledge base através do agente, que é a forma como ela foi pensada para ser consumida.

**3. Veja as ferramentas do agente.** No portal do Foundry → seu projeto → **Agents** → `MarketingAgent`, abra a definição dele. Ela lista duas ferramentas MCP: `marketing-websearch` (o Toolbox) e `contoso-catalog` (a knowledge base, com a ferramenta `knowledge_base_retrieve`). No playground, pergunte:

```text
Cliente: Laura Mendez. Categoria favorita: Camping Stoves.
```

O agente chama as duas ferramentas e responde com um evento e os fogões de camping do catálogo com seus preços. Depois pergunte por `Garden Tools` e repare que ele escreve a mensagem sem recomendar nenhum produto.

> ⏱️ No playground, uma mensagem leva 15–25 segundos: o agente faz duas chamadas de ferramenta (web e catálogo) antes de escrever. No playground você também verá os marcadores de citação (`【8:0†source】`) que a Julie remove do e-mail final.

### Passo 7: Testar o fluxo end-to-end

Escreva um prompt descrevendo o segmento de clientes para a campanha. Por exemplo:

```text
Crie uma campanha para clientes que compraram bicicletas
```

```text
Gere uma campanha para clientes cuja categoria favorita seja Clothing
```

O grafo executa em ordem: o `query-customers` obtém o segmento e o `write-campaign` pede ao `MarketingAgent` uma mensagem por cliente:

```json
{
  "campaignName": "Campanha da Contoso Retail",
  "dataSource": "fabric",
  "isDemoData": false,
  "warning": null,
  "messageCount": 2,
  "messages": [
    {
      "to": "ana.torres@exemplo.com",
      "subject": "Ana, novidades em Road Bikes",
      "body": "Olá Ana Torres, o Tour de France 2026 aconteceu neste verão... dê uma olhada na nossa Contoso Outdoor Road-150 por $3,578.27 ... ou na Road-450 por $1,457.99..."
    },
    {
      "to": "luis.garcia@exemplo.com",
      "subject": "Luis, novidades em Jerseys",
      "body": "Olá Luis Garcia, as roupas de ciclismo estão evoluindo rápido... recomendamos a nossa Long-Sleeve Logo Jersey por $49.99 e a nossa Short-Sleeve Classic Jersey por $53.99..."
    }
  ]
}
```

> ✅ Os dois corpos são **diferentes**: um fala de bicicletas de estrada e recomenda dois modelos de bike, o outro de roupas de ciclismo e recomenda duas camisas, porque cada um veio da sua própria chamada ao `MarketingAgent` com a categoria daquele cliente. Todo nome de produto e todo preço vêm do `product-catalog.md`: confira-os no arquivo.

> ✅ Os corpos são texto simples. O `MarketingAgent` escreve marcadores de citação (`【6:0†source】`) junto aos fatos que toma da web e do catálogo, e o `WriteCampaign` os remove antes de montar o e-mail.

**Sem o Fabric configurado**, a execução continua bem-sucedida. Este é um exemplo de saída do ambiente do laboratório (`JULIE_DATA_MODE=demo`, prompt *Crie uma campanha para clientes que compraram bicicletas*):

```json
{
  "campaignName": "Campanha da Contoso Retail (DADOS DE DEMONSTRAÇÃO)",
  "dataSource": "demo",
  "isDemoData": true,
  "warning": "JULIE_DATA_MODE=demo: o Fabric SQL não foi consultado. Estes clientes são fictícios. Eles foram filtrados para o segmento 'Bikes'.",
  "messageCount": 1,
  "messages": [
    {
      "to": "ana.torres@example.invalid",
      "subject": "Ana, novidades em Bikes",
      "body": "Olá Ana Torres, ... eventos do início de 2027, como o Rattlesnake Gravel Grind no Texas e o True Grit Epic em Utah, são uma ótima inspiração ... recomendamos a nossa Contoso Outdoor Road-250, bicicleta de estrada de alto desempenho, por $2,443.35 ... e a versátil Mountain-300 por $1,079.99 ..."
    }
  ]
}
```

Os clientes de demonstração usam as categorias genéricas *Bikes*, *Clothing*, *Accessories* e *Components*. O catálogo agrupa seus produtos sob essas mesmas famílias (veja o *Catalog overview* dele), então até os clientes fictícios recebem recomendações reais. Com dados reais, `FavoriteCategory` é a categoria exata do banco de dados (*Road Bikes*, *Helmets*...), e o catálogo tem uma seção para cada uma.

A metade de marketing funciona exatamente como funcionaria com dados reais, enquanto `dataSource`, `isDemoData` e `warning` tornam impossível confundir o resultado com clientes reais.

Com `JULIE_DATA_MODE=real` a mesma situação falha em vez de continuar, com status `Failed` e o erro completo do `SqlExecutor`, que é o que você quer enquanto diagnostica a conexão:

```text
[DEBUG] Status: Failed
"Message": "{ \"error\": \"Validation Error\", \"message\": \"('HTTP error 400: Bad Request', ...
            \"func_call_name\": \"sqlExecutor\", \"spec_id\": \"SqlExecutor\" ... }"
```

> ⏱️ Cada cliente leva cerca de 15–25 segundos, porque o `MarketingAgent` chama o Web Search e o catálogo antes de escrever. Um segmento com muitos clientes leva proporcionalmente mais tempo: o laço é sequencial.

### Validação do laboratório

O laboratório é considerado completo quando:

- [ ] `SqlAgent`, `MarketingAgent` e `Julie` aparecem no portal do Foundry (AI Foundry → seu projeto → **Agents**).
- [ ] A `Julie` aparece como agente **hosted** com uma versão `active`.
- [ ] A identidade da Julie possui a função `Foundry User` no projeto.
- [ ] Os logs do agente mostram o grafo DOT impresso na inicialização, com os dois nós.
- [ ] O deployer imprimiu `[Foundry IQ] Catálogo indexado: 11 chunks.` e `Knowledge base 'contoso-catalog-kb' pronta.`
- [ ] No portal do Azure, o serviço de busca mostra a knowledge source `contoso-catalog-ks`, a knowledge base `contoso-catalog-kb` e um indexer cuja última execução foi bem-sucedida.
- [ ] O `MarketingAgent` lista duas ferramentas MCP: `marketing-websearch` e `contoso-catalog`.
- [ ] Um prompt de campanha devolve uma mensagem **por cliente**, cada uma sobre a sua própria categoria.
- [ ] Cada mensagem recomenda **produtos e preços que existem no `product-catalog.md`** e não contém marcadores de citação.
- [ ] Perguntar ao `MarketingAgent` sobre uma categoria que não está no catálogo (*Garden Tools*) produz uma mensagem **sem nenhum produto inventado**.
- [ ] Com o Fabric configurado, a resposta carrega `"dataSource": "fabric"`.
- [ ] Sem o Fabric, a execução continua bem-sucedida e carrega `"isDemoData": true` mais um aviso — nada é apresentado como real.

---

## Solução de problemas

| Sintoma | Causa | Solução |
|---|---|---|
| `[Foundry IQ] Não foi possível enviar o catálogo (403)` ou `Não foi possível criar a knowledge source (403)` | O seu usuário não tem as funções do Foundry IQ: *Owner* não inclui as funções dessas operações de dados | Execute o `assign-role.sh` ([Passo 3](#passo-3-garantir-que-os-pré-requisitos-do-foundry-iq-existem)) e aguarde ~1 minuto |
| `Configure SearchEndpoint e StorageAccountName em appsettings.json` | Os dois valores novos ainda são placeholders | Copie `Search Endpoint` e `Storage Account` do resumo da implantação ([Passo 1](#passo-1-configurar-appsettingsjson)) |
| O envio falha com `ContainerNotFound` ou o host de busca não é resolvido | A infraestrutura foi implantada antes de o Foundry IQ ser adicionado | Execute o `deploy.ps1` novamente ([Passo 3](#passo-3-garantir-que-os-pré-requisitos-do-foundry-iq-existem)) |
| A implantação falha com `ServiceQuotaExceeded` no serviço de busca | Você usou `-SearchSku free` e a assinatura já tem um serviço de busca gratuito | Implante com o padrão `basic`: `-SearchSku basic` |
| `[Foundry IQ] O indexer terminou com status 'transientFailure'...` | A identidade do serviço de busca ainda não consegue ler o Blob ou chamar o modelo de embeddings (funções ainda se propagando) | Aguarde um minuto e execute `dotnet run` novamente; confirme que o deployment de embeddings existe e tem cota |
| As mensagens da Julie não recomendam nenhum produto | O `MarketingAgent` foi criado antes de ter a ferramenta de catálogo | Execute `dotnet run` e responda `s` para recriar o `MarketingAgent` |
| As mensagens recomendam produtos que não estão no catálogo | O prompt perdeu a regra "Recomende SOMENTE produtos retornados pelo catálogo", ou você alterou o catálogo sem executar o deployer de novo | Restaure a regra; execute `dotnet run` para que o catálogo editado seja reindexado |
| Os corpos dos e-mails contêm `【6:0†source】` | A limpeza `CitationMarker` da Julie foi removida | Restaure o `CitationMarker.Replace(...)` no `WriteCampaign` e execute `dotnet run` para implantar uma nova versão da Julie |
| A resposta volta **vazia** mas nada falhou | `includeWorkflowOutputsInResponse` ficou no valor padrão `false` | Coloque `true` em `AsAIAgent(...)` |
| `Workflow does not support ChatProtocol` | O nó inicial só aceita `List<ChatMessage>` | Faça o nó inicial herdar de `ChatProtocolExecutor`, que também trata `TurnToken` |
| A campanha aparece **duas vezes** em uma resposta | Um nó agente reencaminhou as suas mensagens recebidas, então o grafo rodou pelo turno do usuário e de novo pela resposta | Envolva o agente dentro de um nó, ou defina `ForwardIncomingMessages = false` |
| Todos os clientes recebem o mesmo texto genérico | O `MarketingAgent` está sendo chamado uma vez para todo o segmento | Chame-o dentro do laço, uma vez por cliente, como faz o `WriteCampaign` |
| `"isDemoData": true` inesperadamente | O Fabric SQL está inacessível e o `JULIE_DATA_MODE=auto` caiu para o plano B | Leia o campo `warning`; defina `JULIE_DATA_MODE=real` para ver a falha crua |
| Um nó próprio entre dois nós agente é ignorado | Não é suportado pela API de grafos | Envolva cada agente dentro de um nó próprio |
| `HTTP 424 session_not_ready` | O contêiner morreu na inicialização | Mantenha a construção do grafo dentro do `try/catch` que cai no workflow de erro de um único nó |
| `HTTP 403 ... agents/read` | A identidade da Julie não tem função, ou só tem `Foundry Agent Consumer` | Atribua `Foundry User` no escopo do **projeto** e aguarde ~1 minuto |
| Status `Failed` mencionando `SqlExecutor` | O Fabric SQL não está configurado **e** `JULIE_DATA_MODE=real` | Complete a seção do Fabric, ou volte para `auto` para manter o laboratório funcionando |
| O build remoto falha com `CS2001` | Um `bin/` ou `obj/` local foi enviado | O deployer os apaga; não os recrie entre a compilação e o envio |
| O build remoto falha com `MSB3030` | O projeto referencia uma subpasta que não é enviada (por exemplo `Properties/`) | Remova os arquivos remanescentes gerados por `dotnet new web` |
| `NU1605` package downgrade | `Azure.AI.Projects 2.1.0-beta.4` do quickstart | Use `3.0.0-beta.2` nos dois projetos |
| `CS8802` múltiplos pontos de entrada | `JulieHosted` aninhado dentro de `JulieAgent` | Mantenha o `JulieHosted` como pasta irmã |
| A Julie não consegue mudar de workflow para hosted | O `kind` de um agente é imutável | Deixe o deployer apagar e recriar o objeto agente |

---

## Challenges

### Challenge 1: Melhorar o prompt do MarketingAgent para campanhas atuais

#### Contexto

Ao testar o fluxo da Julie, é possível que o MarketingAgent gere mensagens baseadas em notícias ou eventos desatualizados (por exemplo, eventos de anos anteriores). Isso acontece porque o prompt atual não restringe o Web Search para filtrar por data, nem indica ao agente que descarte resultados antigos.

#### Objetivo

Fazer com que o MarketingAgent **sempre** gere mensagens de marketing baseadas em eventos atuais ou futuros, nunca em eventos já passados.

#### Parte A — Iterar o prompt no Playground

1. Abra o portal do **Azure AI Foundry** em [https://ai.azure.com](https://ai.azure.com).
2. Navegue até o seu projeto e abra a seção **Agents**.
3. Localize o agente **MarketingAgent** e abra-o.
4. No painel **Instructions**, modifique o prompt para resolver o problema dos eventos desatualizados.
5. Use o painel **Chat** do playground para testar iterativamente. Envie mensagens como:
   - `"Gere uma mensagem de marketing para João Pereira, cuja categoria favorita é Bikes"`
   - `"Gere uma mensagem para Maria Lopes, categoria Clothing"`
6. Itere o prompt até que **todas** as respostas façam referência a eventos vigentes ou futuros.

> 💡 **Dica:** O playground permite modificar e testar o prompt imediatamente, sem recompilar nem reimplantar. Use-o para experimentar rapidamente.

#### Parte B — Levar o prompt melhorado para o código

Assim que você tiver um prompt que funcione corretamente no playground:

1. Copie as instruções finais do playground.
2. Abra o arquivo `MarketingAgent.cs` no projeto `JulieAgent`.
3. Substitua o conteúdo da propriedade `Instructions` pelo prompt melhorado.
4. Execute `dotnet run` e sobrescreva o MarketingAgent quando for perguntado.
5. Verifique que o comportamento é idêntico ao que você validou no playground.

#### Critério de sucesso

- No playground, o MarketingAgent gera mensagens que só referenciam eventos atuais ou futuros.
- O mesmo prompt, levado para o código, produz o mesmo resultado ao executar a Julie end-to-end.

---

### Challenge 2: Criar um agente no-code com Code Interpreter

#### Contexto

O Azure AI Foundry oferece uma experiência visual **no-code/low-code** para criar agentes diretamente do portal. Além do Web Search (que já usamos no `MarketingAgent`), o Foundry oferece outras ferramentas integradas. Neste challenge você vai usar o **Code Interpreter** — uma ferramenta que permite ao agente escrever e executar código Python para analisar dados, fazer cálculos e gerar gráficos.

#### Objetivo

Criar um agente chamado **"SalesAnalyst"** a partir da interface visual do Azure AI Foundry que analise dados de vendas da Contoso Retail e gere visualizações.

#### Passos

1. Abra o portal do **Azure AI Foundry** em [https://ai.azure.com](https://ai.azure.com).
2. Navegue até o seu projeto (`aip-contosoretail-<suffix>`).
3. No menu lateral, vá em **Agents**.
4. Clique em **+ New Agent**.
5. Configure o agente:
   - **Nome:** `SalesAnalyst`
   - **Model:** Selecione `gpt-deployment`
   - **Instructions:** Copie e cole as seguintes instruções:

```text
Você é SalesAnalyst, um analista de dados de vendas da Contoso Retail.

Seu papel é receber dados de vendas (em texto, CSV ou como descrição),
analisá-los e gerar insights úteis para a equipe comercial.

Capacidades:
1. Quando receber dados de vendas, use o Code Interpreter para:
   - Calcular totais, médias e tendências.
   - Gerar gráficos de barras, linhas ou pizza conforme apropriado.
   - Identificar os produtos ou categorias mais vendidos.
2. Apresente os resultados de forma clara e executiva.
3. Se o usuário enviar um arquivo CSV, analise-o automaticamente.

Regras:
- Responda sempre em português.
- Gere gráficos sempre que os dados permitirem.
- Inclua sempre um resumo executivo em texto além do gráfico.
- Use cores profissionais nas visualizações.
```

6. Na seção **Tools**, clique em **+ Add tool**.
7. Selecione **Code Interpreter**.
8. Clique em **Save** (ou **Create**).

#### Testes

Use o painel **Chat** para testar com estas conversas:

a. `"Tenho estas vendas por categoria: Bikes $45,000, Clothing $12,000, Accessories $8,500, Components $23,000. Gere um gráfico de pizza e me diga qual é a categoria mais forte."`

b. `"Compare as vendas do Q1 vs Q2: Q1 — Bikes: 120 unidades, Clothing: 340, Accessories: 210. Q2 — Bikes: 155, Clothing: 290, Accessories: 380. Gere um gráfico comparativo e analise a tendência."`

c. `"Calcule o crescimento percentual de cada categoria entre Q1 e Q2 e ordene-as do maior para o menor crescimento."`

#### Critério de sucesso

- O agente gera **código Python** que executa dentro da conversa.
- As respostas incluem **gráficos** visíveis diretamente no chat.
- O agente fornece um **resumo executivo** em português junto com cada visualização.
- A ferramenta **Code Interpreter** aparece como habilitada na configuração do agente.

#### Reflexão

- Em que o Code Interpreter difere das outras ferramentas (Web Search, OpenAPI)?
- Que tipo de tarefas de negócio você poderia automatizar com um agente que executa código?
- Compare a experiência de criar este agente visualmente vs. a criação programática dos agentes anteriores:
  - Que vantagens tem cada abordagem?
  - Que limitações a abordagem no-code tem que o SDK não tem?
