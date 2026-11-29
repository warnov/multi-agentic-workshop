function Invoke-FoundryDotNet {
    # O SDK é resolvido a partir do diretório de trabalho, não do caminho do projeto.
    Push-Location $PSScriptRoot
    try {
        $PSNativeCommandUseErrorActionPreference = $false
        & dotnet @args
    } finally {
        Pop-Location
    }
}

function Assert-FoundryDotNetSdk {
    if (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue) {
        $version = Invoke-FoundryDotNet --version 2>$null
        if ($LASTEXITCODE -eq 0 -and $version -match '^10\.0\.\d+$') {
            return
        }
    }
    throw "O workshop requer o SDK do .NET 10. Instale-o em https://dotnet.microsoft.com/download/dotnet/10.0 ou use um Codespace reconstruído."
}
