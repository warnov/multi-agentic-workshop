function Invoke-FoundryDotNet {
    # El SDK se resuelve desde el directorio de trabajo, no desde la ruta del proyecto.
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
    throw "El taller requiere el SDK de .NET 10. Instálalo desde https://dotnet.microsoft.com/download/dotnet/10.0 o usa un Codespace reconstruido."
}
