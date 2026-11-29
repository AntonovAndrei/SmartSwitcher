$ErrorActionPreference = "Stop"
foreach ($dir in @("$env:USERPROFILE\.dotnet", "$env:LOCALAPPDATA\Microsoft\dotnet")) {
    if (Test-Path "$dir\dotnet.exe") {
        $env:DOTNET_ROOT = $dir
        $env:PATH = "$dir;$env:PATH"
        break
    }
}
Set-Location $PSScriptRoot
dotnet run --project src/SmartSwitcher.App/SmartSwitcher.App.csproj
