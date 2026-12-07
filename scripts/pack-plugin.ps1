# SPDX-License-Identifier: MPL-2.0
<#
.SYNOPSIS
    Builds and packages an Open Notch plugin into a distributable .onpkg (ZIP) package + SHA-256 checksum.
.EXAMPLE
    .\scripts\pack-plugin.ps1 -ProjectPath .\samples\OpenNotch.Plugin.FocusPulse\OpenNotch.Plugin.FocusPulse.csproj
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectPath,
    [string]$OutputDirectory = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "true"

$ResolvedProject = (Resolve-Path $ProjectPath).Path
$ProjectDir = Split-Path -Parent $ResolvedProject
$ManifestPath = Join-Path $ProjectDir "plugin.json"

if (-not (Test-Path $ManifestPath)) {
    throw "Missing plugin.json next to project: $ManifestPath"
}

$Manifest = Get-Content $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$PluginId = [string]$Manifest.id
$Version = [string]$Manifest.version
$EntryAssembly = [string]$Manifest.entryAssembly

if ([string]::IsNullOrWhiteSpace($PluginId) -or [string]::IsNullOrWhiteSpace($Version) -or [string]::IsNullOrWhiteSpace($EntryAssembly)) {
    throw "plugin.json must declare non-empty id, version, and entryAssembly."
}

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $RepoRoot "artifacts\plugins"
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

Write-Host "Building plugin '$PluginId' v$Version..." -ForegroundColor Cyan
& dotnet build $ResolvedProject -c Release
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed for plugin '$PluginId'."
}

$BinDir = Join-Path $ProjectDir "bin\Release\net10.0"
$DllPath = Join-Path $BinDir $EntryAssembly
if (-not (Test-Path $DllPath)) {
    $found = Get-ChildItem -Path (Join-Path $ProjectDir "bin\Release") -Recurse -Filter $EntryAssembly | Select-Object -First 1
    if ($null -eq $found) {
        throw "Built entry assembly '$EntryAssembly' not found under bin\Release."
    }
    $DllPath = $found.FullName
}

$StagingDir = Join-Path $env:TEMP ("OpenNotch_PluginPack_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $StagingDir -Force | Out-Null

try {
    Copy-Item $ManifestPath (Join-Path $StagingDir "plugin.json") -Force
    Copy-Item $DllPath (Join-Path $StagingDir $EntryAssembly) -Force

    $PkgName = "$PluginId-$Version.onpkg"
    $PkgPath = Join-Path $OutputDirectory $PkgName
    $TempZipPath = Join-Path $OutputDirectory "$PluginId-$Version.zip"
    if (Test-Path $PkgPath) { Remove-Item $PkgPath -Force }
    if (Test-Path $TempZipPath) { Remove-Item $TempZipPath -Force }

    Compress-Archive -Path (Join-Path $StagingDir "*") -DestinationPath $TempZipPath -CompressionLevel Optimal
    Move-Item -Path $TempZipPath -Destination $PkgPath -Force

    $PkgHash = (Get-FileHash $PkgPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $DllHash = (Get-FileHash $DllPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $SumPath = "$PkgPath.sha256"
    @(
        "$PkgHash  $PkgName"
        "$DllHash  $EntryAssembly"
    ) | Set-Content -Path $SumPath -Encoding UTF8

    Write-Host "============================================================" -ForegroundColor Green
    Write-Host " Plugin package created: $PkgPath" -ForegroundColor Green
    Write-Host " Package SHA-256 : $PkgHash"
    Write-Host " Assembly SHA-256: $DllHash"
    Write-Host "============================================================" -ForegroundColor Green
}
finally {
    if (Test-Path $StagingDir) {
        Remove-Item $StagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
