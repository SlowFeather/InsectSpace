param([switch]$GmOnly, [switch]$CommandsOnly)
$ErrorActionPreference = 'Stop'
if ($GmOnly -and $CommandsOnly) { throw 'Choose GmOnly or CommandsOnly.' }
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $testArgs = @()
    if ($GmOnly) { $testArgs = @('--','--gm-only') }
    if ($CommandsOnly) { $testArgs = @('--','--commands-only') }
    & dotnet run --project 'tests/InsectSpace.Foundation.Tests/InsectSpace.Foundation.Tests.csproj' @testArgs
    if ($LASTEXITCODE -ne 0) { throw 'Foundation regression tests failed.' }
    & dotnet run --project 'server/InsectSpace.Server/InsectSpace.Server.csproj' -- --validate
    if ($LASTEXITCODE -ne 0) { throw 'Server bootstrap validation failed.' }
} finally { Pop-Location }
