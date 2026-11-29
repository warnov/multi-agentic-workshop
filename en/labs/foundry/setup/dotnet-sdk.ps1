function Invoke-FoundryDotNet {
    # SDK resolution starts from the working directory, not the project path.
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
    throw "The workshop requires the .NET 10 SDK. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 or use a rebuilt Codespace."
}
