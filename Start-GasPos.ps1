[CmdletBinding()]
param(
    [switch] $FirstRun,
    [int] $Port = 5176
)

$ErrorActionPreference = 'Stop'
$localDotnet = Join-Path $PSScriptRoot '.dotnet/dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { (Get-Command dotnet).Source }
$apiRoot = Join-Path $PSScriptRoot 'api'
$assembly = Join-Path $apiRoot 'bin/Debug/net10.0/GasPos.Api.dll'
if (-not (Test-Path -LiteralPath $assembly)) { throw 'Build the Gas POS backend before starting it. See README.md.' }
if (-not (Test-Path -LiteralPath (Join-Path $apiRoot 'wwwroot/index.html'))) { throw 'Build the Gas POS client before starting it. See README.md.' }

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
if ($FirstRun) {
    $env:Bootstrap__Username = 'admin'
    $env:Bootstrap__Password = Read-Host 'First administrator password' -MaskInput
    $env:Bootstrap__Pin = Read-Host 'First administrator PIN (four digits)' -MaskInput
}

Push-Location -LiteralPath $apiRoot
try {
    & $dotnet $assembly "--urls=http://127.0.0.1:$Port"
    if ($LASTEXITCODE -ne 0) { throw "Gas POS exited with code $LASTEXITCODE." }
} finally {
    if ($FirstRun) {
        Remove-Item Env:Bootstrap__Username, Env:Bootstrap__Password, Env:Bootstrap__Pin -ErrorAction SilentlyContinue
    }
    Pop-Location
}
