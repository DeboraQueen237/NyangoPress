#Requires -Version 5.1
<#
.SYNOPSIS
    Compile et génère l'installateur Windows 100 % pur Desktop autonome (NyangoPress-Setup-win-x64.exe).
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SelfContained = $true
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$StageRoot = Join-Path $RepoRoot "installer\_stage"
$DistRoot = Join-Path $RepoRoot "dist"
$PayloadZip = Join-Path $RepoRoot "installer\payload.zip"

Write-Host "==> Nettoyage des dossiers temporaires..." -ForegroundColor Cyan
if (Test-Path $StageRoot) { Remove-Item $StageRoot -Recurse -Force }
if (Test-Path $PayloadZip) { Remove-Item $PayloadZip -Force }
New-Item -ItemType Directory -Path "$StageRoot\Desktop",$DistRoot -Force | Out-Null

$scFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "==> Publication de NyangoPress.Desktop 100 % natif ($Configuration / $Runtime)..." -ForegroundColor Cyan
dotnet publish (Join-Path $RepoRoot "src\NyangoPress.Desktop\NyangoPress.Desktop.csproj") `
    -c $Configuration -r $Runtime --self-contained:$scFlag `
    -p:PublishSingleFile=false `
    -o "$StageRoot\Desktop"
if ($LASTEXITCODE -ne 0) { throw "Échec publication NyangoPress.Desktop" }

Write-Host "==> Création du payload compressé (Desktop pur uniquement)..." -ForegroundColor Cyan
Compress-Archive -Path "$StageRoot\Desktop" -DestinationPath $PayloadZip -CompressionLevel Optimal

Write-Host "==> Publication du Setup autonome ($DistRoot\NyangoPress-Setup-$Runtime.exe)..." -ForegroundColor Cyan
dotnet publish (Join-Path $RepoRoot "src\NyangoPress.Setup\NyangoPress.Setup.csproj") `
    -c $Configuration -r $Runtime --self-contained:true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o "$StageRoot\SetupOut"
if ($LASTEXITCODE -ne 0) { throw "Échec publication NyangoPress.Setup" }

Copy-Item "$StageRoot\SetupOut\NyangoPress.Setup.exe" (Join-Path $DistRoot "NyangoPress-Setup-$Runtime.exe") -Force
Copy-Item $PayloadZip (Join-Path $DistRoot "NyangoPress-Desktop-$Runtime.zip") -Force

Remove-Item $StageRoot -Recurse -Force
Remove-Item $PayloadZip -Force

Write-Host ""
Write-Host "Installateur 100 % Pur Desktop généré avec succès :" -ForegroundColor Green
Get-ChildItem $DistRoot | Select-Object Name, @{N='MB';E={[math]::Round($_.Length / 1MB, 2)}} | Format-Table -AutoSize
