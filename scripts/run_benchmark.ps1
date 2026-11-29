$ErrorActionPreference = "Stop"

foreach ($dir in @("$env:USERPROFILE\.dotnet", "$env:LOCALAPPDATA\Microsoft\dotnet")) {
    if (Test-Path "$dir\dotnet.exe") {
        $env:DOTNET_ROOT = $dir
        $env:PATH = "$dir;$env:PATH"
        break
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$testProj = Join-Path $repoRoot "tests\SmartSwitcher.Core.Tests\SmartSwitcher.Core.Tests.csproj"

Write-Host "Running SmartSwitcher 1,500+ RU & EN Words & Phrases Benchmark..." -ForegroundColor Cyan
& dotnet test $testProj -c Release --filter "FullyQualifiedName~CorpusBenchmarkTests" --logger "console;verbosity=detailed"
exit $LASTEXITCODE
