# Builds the site for upload to SmarterASP.NET (or any IIS host) and writes the database update script.
#   .\deploy\publish.ps1                 framework-dependent (the host has the .NET 10 runtime)
#   .\deploy\publish.ps1 -SelfContained  includes the runtime (use if the host doesn't offer .NET 10 yet)
# Output: artifacts\publish (upload its contents) and artifacts\migrate.sql (review, then run it).
param([switch]$SelfContained)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'artifacts\publish'
$sql = Join-Path $root 'artifacts\migrate.sql'

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

$publishArgs = @('publish', (Join-Path $root 'src\Church.Web'), '-c', 'Release', '-o', $out)
if ($SelfContained) { $publishArgs += @('-r', 'win-x64', '--self-contained', 'true') }
dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# Development-only and secret files never go to the server from here.
Get-ChildItem $out -Filter 'appsettings.Development.json' | Remove-Item
if (Test-Path (Join-Path $out 'appsettings.Production.json')) { throw 'appsettings.Production.json must not be in the upload folder.' }
if (Test-Path (Join-Path $out 'App_Data')) { Remove-Item (Join-Path $out 'App_Data') -Recurse -Force }

dotnet tool restore | Out-Null
dotnet ef migrations script --idempotent -p (Join-Path $root 'src\Church.Data') -s (Join-Path $root 'src\Church.Web') -o $sql
if ($LASTEXITCODE -ne 0) { throw 'Writing migrate.sql failed.' }

Write-Host ''
Write-Host "Upload the contents of $out (keep the server's App_Data folder and appsettings.Production.json)."
Write-Host "Review $sql, then run it against the production database before or right after uploading."
