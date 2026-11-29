#!/usr/bin/env bash
set -euo pipefail

# Evita que o Git Bash (MINGW) converta o argumento --scope "/subscriptions/..." em um caminho Windows.
export MSYS_NO_PATHCONV=1

# Atribui ao seu usuario as funcoes necessarias para criar e executar os agentes no Foundry:
#   - Cognitive Services User (recurso de AI Services): criar e executar agentes.
#   - Search Service Contributor + Search Index Data Contributor, e
#     Storage Blob Data Contributor (grupo de recursos): permitem que o JulieDeployer crie a
#     base de conhecimento do Foundry IQ e envie o catalogo de produtos (Lab 4).

# 0. Garantir que ha uma assinatura ativa (evita o erro MissingSubscription)
subId=$(az account show --query id -o tsv 2>/dev/null | tr -d '\r' || true)
if [ -z "$subId" ]; then
    echo "Nenhuma assinatura ativa. Execute: az login  e depois  az account set --subscription <ID>"
    az account list --query "[].{Nome:name, Id:id, Estado:state}" -o table
    exit 1
fi

# 1. Object ID do usuario (Graph primeiro; se falhar, decodifica o token de MS Graph)
objectId=$(az ad signed-in-user show --query id -o tsv 2>/dev/null | tr -d '\r' || true)
if [ -z "$objectId" ]; then
    objectId=$(az account get-access-token --resource-type ms-graph --query accessToken -o tsv | \
        python3 -c "import sys,base64,json; t=sys.stdin.read().strip(); p=t.split('.')[1]; p+='='*(-len(p)%4); print(json.loads(base64.b64decode(p))['oid'])" | tr -d '\r')
fi

# 2. Nome do recurso AI Services criado pela implantacao
aisName=$(az cognitiveservices account list \
    --resource-group rg-contoso-retail \
    --query "[0].name" -o tsv | tr -d '\r')

# 3. Atribuir a funcao usando o Object ID (nao requer permissoes de Graph API)
az role assignment create \
    --assignee-object-id "$objectId" \
    --assignee-principal-type User \
    --role "Cognitive Services User" \
    --scope "/subscriptions/$subId/resourceGroups/rg-contoso-retail/providers/Microsoft.CognitiveServices/accounts/$aisName"

# 4. Funcoes do Foundry IQ (data plane: Owner nao as inclui), atribuidas no grupo de recursos
for role in "Search Service Contributor" "Search Index Data Contributor" "Storage Blob Data Contributor"; do
    az role assignment create \
        --assignee-object-id "$objectId" \
        --assignee-principal-type User \
        --role "$role" \
        --scope "/subscriptions/$subId/resourceGroups/rg-contoso-retail" \
        --output none
done

echo "Funcoes atribuidas. Aguarde ~1 minuto para propagar antes de executar os agentes."
