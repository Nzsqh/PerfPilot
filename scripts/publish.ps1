<#
.SYNOPSIS
    Compile, teste et produit les livrables de PerfPilot :
      - artifacts\PerfPilot-<version>-win-x64.exe         (exécutable autonome, aucune installation de .NET requise)
      - artifacts\PerfPilot-<version>-portable-win-x64.zip (version portable : données stockées à côté de l'exe)
      - artifacts\PerfPilot-<version>-setup-win-x64.exe   (installateur Windows, si Inno Setup est installé)
      - artifacts\SHA256SUMS.txt                           (empreintes pour vérifier les téléchargements)

.EXAMPLE
    .\scripts\publish.ps1                 # version lue dans Directory.Build.props
    .\scripts\publish.ps1 -Version 1.2.0  # version forcée (utilisé par GitHub Actions)
#>
param(
    [string]$Version,
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
}
Write-Host "==> PerfPilot $Version" -ForegroundColor Cyan

$artifacts = Join-Path $root 'artifacts'
$publishDir = Join-Path $artifacts 'publish'
if (Test-Path $artifacts) { Remove-Item $artifacts -Recurse -Force }
New-Item -ItemType Directory -Path $publishDir | Out-Null

if (-not $SkipTests) {
    Write-Host '==> Tests unitaires' -ForegroundColor Cyan
    dotnet test PerfPilot.sln -c Release -p:Version=$Version
    if ($LASTEXITCODE -ne 0) { throw 'Les tests ont échoué.' }
}

Write-Host '==> Publication (exécutable autonome, fichier unique)' -ForegroundColor Cyan
dotnet publish src/PerfPilot.App/PerfPilot.App.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:Version=$Version `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'La publication a échoué.' }

$exe = Join-Path $publishDir 'PerfPilot.exe'
$standalone = Join-Path $artifacts "PerfPilot-$Version-win-x64.exe"
Copy-Item $exe $standalone

Write-Host '==> Version portable' -ForegroundColor Cyan
$portableDir = Join-Path $artifacts 'portable'
New-Item -ItemType Directory -Path $portableDir | Out-Null
Copy-Item $exe $portableDir
Copy-Item (Join-Path $root 'LICENSE') $portableDir
Copy-Item (Join-Path $root 'README.md') $portableDir
# La présence de ce fichier active le mode portable (données dans .\data).
Set-Content -Path (Join-Path $portableDir 'portable.flag') -Value 'PerfPilot portable mode' -Encoding UTF8
Compress-Archive -Path (Join-Path $portableDir '*') -DestinationPath (Join-Path $artifacts "PerfPilot-$Version-portable-win-x64.zip")

if (-not $SkipInstaller) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1

    if ($iscc) {
        Write-Host '==> Installateur (Inno Setup)' -ForegroundColor Cyan
        & $iscc "/DMyAppVersion=$Version" "/DSourceDir=$publishDir" "/DOutputDir=$artifacts" (Join-Path $root 'installer\PerfPilot.iss')
        if ($LASTEXITCODE -ne 0) { throw "La création de l'installateur a échoué." }
    }
    else {
        Write-Warning "Inno Setup 6 introuvable : installateur non généré (winget install JRSoftware.InnoSetup)."
    }
}

Write-Host '==> Empreintes SHA-256' -ForegroundColor Cyan
Get-ChildItem $artifacts -File | Where-Object { $_.Extension -in '.exe', '.zip' } | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
} | Set-Content (Join-Path $artifacts 'SHA256SUMS.txt') -Encoding UTF8

Remove-Item $portableDir -Recurse -Force
Write-Host "==> Terminé : $artifacts" -ForegroundColor Green
Get-ChildItem $artifacts -File | Format-Table Name, @{ n = 'Taille (Mo)'; e = { [math]::Round($_.Length / 1MB, 1) } }
