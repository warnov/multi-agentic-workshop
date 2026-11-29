# Limpeza e reimplantação do Microsoft Foundry

Use este guia quando precisar remover completamente os recursos do Azure criados pelo setup do Foundry e implantá-los novamente do zero.

> [!WARNING]
> Estas operações excluem permanentemente os recursos e dados do Foundry usados no workshop. Verifique a assinatura ativa e os nomes dos recursos antes de continuar.

## Exclua o Resource Group inteiro, não recursos individuais

Por padrão, a implantação cria os recursos do Azure em `rg-contoso-retail`. A exclusão desse Resource Group remove a Function App, a Storage Account, o App Service Plan, o projeto do Foundry, a implantação do modelo, as conexões e as atribuições de função.

Os nomes desses recursos terminam com um sufixo de 5 caracteres (`ais-contosoretail-<suffix>`). O script de setup o gera de forma aleatória quando cria o Resource Group e o guarda na tag `suffix` do grupo. Executar o script novamente no mesmo grupo reutiliza o sufixo; excluir o grupo e executar o script de novo cria um novo grupo com um **novo sufixo**, de modo que todos os recursos recebem nomes novos.

É isso que faz a reimplantação funcionar:

> [!IMPORTANT]
> Um recurso do Foundry criado novamente com o nome de um recurso excluído não consegue hospedar agentes hospedados (hosted agents). A versão da Julie aparece como `active`, mas, ao chamá-la, a resposta é `404` (`Project not found` ou `Subdomain does not map to a resource`). Em nossos testes, eliminar permanentemente o recurso excluído e criá-lo de novo com o mesmo nome não resolveu o problema. Exclua sempre o **Resource Group inteiro** e deixe o script criá-lo novamente; não exclua somente o recurso do Foundry.

## Pré-requisitos

- Azure CLI instalado e atualizado.
- Uma sessão ativa na assinatura correta do Azure.
- Permissão para excluir o Resource Group.
- Somente para o purge opcional: permissão para eliminar permanentemente recursos do Cognitive Services. Pode ser necessário ter a função `Contributor` no escopo da assinatura; apenas o escopo do Resource Group não é suficiente para a operação de purge.

Confirme a assinatura ativa:

```bash
az account show --output table
```

Se necessário, selecione a assinatura correta:

```bash
az account set --subscription "<nome-ou-id-da-assinatura>"
```

## Passo 1 - Exclua o Resource Group

```bash
az group delete \
  --name rg-contoso-retail \
  --yes
```

Aguarde a conclusão da exclusão.

## Passo 2 - Implante novamente

A partir da pasta `op-flex`, execute o script de implantação como no guia de setup (`pwsh ./deployFromAzure.ps1` no Codespaces ou no Cloud Shell, `pwsh ./deploy.ps1` na sua máquina). Ele cria o Resource Group novamente com um novo sufixo.

## Passo 3 - Use os novos nomes

Ao terminar, o script exibe os novos valores (sufixo, URL da Function App, endpoint do projeto do Foundry, endpoint de busca, Storage Account). Copie-os para o `appsettings.json` do `AndersDeployer` e do `JulieDeployer`, porque os antigos apontam para recursos que não existem mais.

## Opcional - Elimine permanentemente o recurso do Foundry excluído temporariamente

O Azure mantém o recurso do Foundry excluído em estado de exclusão temporária (soft-delete) por até 48 horas. Isso não bloqueia a nova implantação, porque os novos recursos têm nomes diferentes. O purge apenas o remove de forma permanente.

Liste os recursos excluídos temporariamente (o recurso pode levar alguns minutos para aparecer):

```bash
az cognitiveservices account list-deleted \
  --query "[].{Name:name, Location:location, ResourceGroup:resourceGroup}" \
  --output table
```

Elimine-o permanentemente usando exatamente o nome, o Resource Group original e a localização exibidos nesse resultado:

```bash
az cognitiveservices account purge \
  --name ais-contosoretail-<suffix> \
  --resource-group rg-contoso-retail \
  --location eastus
```

O valor de `--resource-group` deve ser o nome do Resource Group original, mesmo que esse grupo já tenha sido excluído.

> [!CAUTION]
> A operação de purge é permanente. Depois de executá-la, o recurso, seus dados e suas chaves não poderão ser recuperados.

Verifique a operação de purge:

```bash
az cognitiveservices account list-deleted \
  --query "[?name=='ais-contosoretail-<suffix>']" \
  --output table
```

Se nenhum resultado for exibido, o recurso excluído não está mais na lista.

## Erros comuns

### O recurso excluído não foi encontrado

A exclusão ainda pode estar sendo propagada. Aguarde alguns minutos, execute `az cognitiveservices account list-deleted` novamente e use exatamente o nome, o Resource Group original e a localização exibidos no resultado.

### Falha de autorização durante a operação de purge

Verifique se sua conta tem a permissão de purge necessária no escopo da assinatura. A função `Contributor` atribuída somente ao Resource Group excluído não é suficiente.

### A implantação informa que um nome já existe

Alguns desses nomes (Storage Account, Function App) são únicos em todo o Azure, portanto um nome pode já estar em uso por outra pessoa. Exclua o Resource Group e execute o script novamente para obter um sufixo diferente.