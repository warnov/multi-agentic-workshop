# Resolves the suffix of the resource names and makes sure the resource group exists.
#
# The suffix is random. It is generated when the resource group is created and kept in the
# group's 'suffix' tag, so running the setup again on the same group reuses it and updates the
# same resources. Deleting the group and creating it again produces a NEW suffix, and with it
# new resource names. That matters: a Foundry account re-created with the name of a deleted one
# cannot host agents (hosted agents such as Julie answer 404 on it).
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
        if ($LASTEXITCODE -ne 0) { throw "Could not create the resource group '$ResourceGroupName'." }
        return $suffix
    }

    $suffix = az group show --name $ResourceGroupName --query "tags.suffix" --output tsv 2>$null
    if ($suffix -match $pattern) { return $suffix }

    # A group without the tag that already holds the workshop resources keeps their suffix.
    $accountName = az cognitiveservices account list --resource-group $ResourceGroupName `
        --query "[?starts_with(name, 'ais-contosoretail-')].name | [0]" --output tsv 2>$null
    $suffix = if ($accountName -match '^ais-contosoretail-([a-z0-9]{5})$') { $Matches[1] } else { & $newSuffix }

    az group update --name $ResourceGroupName --set "tags.suffix=$suffix" --output none
    if ($LASTEXITCODE -ne 0) { throw "Could not tag the resource group '$ResourceGroupName'." }
    return $suffix
}
