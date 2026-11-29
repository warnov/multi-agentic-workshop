# Resolve o sufixo dos nomes dos recursos e garante que o Resource Group exista.
#
# O sufixo é aleatório. Ele é gerado quando o Resource Group é criado e guardado na tag
# 'suffix' do grupo; assim, executar a configuração de novo no mesmo grupo reutiliza o sufixo e
# atualiza os mesmos recursos. Excluir o grupo e criá-lo de novo gera um sufixo NOVO e, com ele,
# nomes de recursos novos. Isso importa: uma conta do Foundry recriada com o nome de uma conta
# excluída não consegue hospedar agentes (agentes hospedados, como a Julie, respondem 404 nela).
function Resolve-ResourceSuffix {
    param(
        [Parameter(Mandatory = $true)] [string]$ResourceGroupName,
        [Parameter(Mandatory = $true)] [string]$Location
    )

    $pattern = '^[a-z0-9]{5}$'
    $newSuffix = { -join ((48..57) + (97..122) | Get-Random -Count 5 | ForEach-Object { [char]$_ }) }

    $groupExists = (az group exists --name $ResourceGroupName --output tsv) -eq 'true'

    if (-not $groupExists) {
        $suffix = & $newSuffix
        az group create --name $ResourceGroupName --location $Location --tags "suffix=$suffix" --output none
        if ($LASTEXITCODE -ne 0) { throw "Não foi possível criar o Resource Group '$ResourceGroupName'." }
        return $suffix
    }

    $suffix = az group show --name $ResourceGroupName --query "tags.suffix" --output tsv 2>$null
    if ($suffix -match $pattern) { return $suffix }

    # Um grupo sem a tag que já contém os recursos do workshop mantém o sufixo deles.
    $accountName = az cognitiveservices account list --resource-group $ResourceGroupName `
        --query "[?starts_with(name, 'ais-contosoretail-')].name | [0]" --output tsv 2>$null
    $suffix = if ($accountName -match '^ais-contosoretail-([a-z0-9]{5})$') { $Matches[1] } else { & $newSuffix }

    az group update --name $ResourceGroupName --set "tags.suffix=$suffix" --output none
    if ($LASTEXITCODE -ne 0) { throw "Não foi possível adicionar a tag ao Resource Group '$ResourceGroupName'." }
    return $suffix
}
