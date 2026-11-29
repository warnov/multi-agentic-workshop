# Resuelve el sufijo de los nombres de los recursos y se asegura de que exista el resource group.
#
# El sufijo es aleatorio. Se genera cuando se crea el resource group y queda guardado en el tag
# 'suffix' del grupo, así que volver a ejecutar el setup sobre el mismo grupo lo reutiliza y
# actualiza los mismos recursos. Borrar el grupo y volver a crearlo produce un sufijo NUEVO y,
# con él, nombres de recursos nuevos. Eso importa: una cuenta de Foundry re-creada con el nombre
# de una borrada no puede alojar agentes (los agentes hospedados, como Julie, responden 404 en ella).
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
        if ($LASTEXITCODE -ne 0) { throw "No se pudo crear el resource group '$ResourceGroupName'." }
        return $suffix
    }

    $suffix = az group show --name $ResourceGroupName --query "tags.suffix" --output tsv 2>$null
    if ($suffix -match $pattern) { return $suffix }

    # Un grupo sin el tag que ya contiene los recursos del taller conserva su sufijo.
    $accountName = az cognitiveservices account list --resource-group $ResourceGroupName `
        --query "[?starts_with(name, 'ais-contosoretail-')].name | [0]" --output tsv 2>$null
    $suffix = if ($accountName -match '^ais-contosoretail-([a-z0-9]{5})$') { $Matches[1] } else { & $newSuffix }

    az group update --name $ResourceGroupName --set "tags.suffix=$suffix" --output none
    if ($LASTEXITCODE -ne 0) { throw "No se pudo etiquetar el resource group '$ResourceGroupName'." }
    return $suffix
}
