# SPDX-License-Identifier: MPL-2.0
<#
.SYNOPSIS
    Builds and packages Open Notch 1.0 (win-x64 framework-dependent ReadyToRun, deterministic, unsigned local build).
.DESCRIPTION
    1. Enforces DOTNET_CLI_TELEMETRY_OPTOUT=1.
    2. Restores OpenNotch.App with --locked-mode for win-x64.
    3. Publishes OpenNotch.App (Release, win-x64, framework-dependent .NET 10 Desktop R2R, Deterministic=true)
       into artifacts\publish\win-x64\.
    4. Copies legal & public notices (LICENSE, LICENSE-SDK, THIRD-PARTY-NOTICES.md, README.md, PRIVACY.md).
    5. Creates artifacts\OpenNotch-1.0.0-win-x64-portable.zip.
    6. Generates artifacts\SHA256SUMS.txt for the portable .zip and OpenNotch.exe.
    7. Verifies all SHA-256 checksums using Get-FileHash.
.NOTES
    HONESTY NOTICE: Local builds produced by this script are UNSIGNED.
    Public releases are planned to be code-signed via SignPath Foundation.
#>
[CmdletBinding()]
param(
    [string]$Version = "1.0.0",
    [string]$Runtime = "win-x64",
    [switch]$SkipClean,
    [switch]$BuildStandaloneExe,
    [switch]$BuildInstaller
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# Enforce zero .NET CLI telemetry during build
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "true"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$SolutionFile = Join-Path $RepoRoot "OpenNotch.sln"
$AppProject = Join-Path $RepoRoot "src\OpenNotch.App\OpenNotch.App.csproj"
$ArtifactsRoot = Join-Path $RepoRoot "artifacts"
$PublishDir = Join-Path $ArtifactsRoot "publish\$Runtime"
$ZipName = "OpenNotch-$Version-$Runtime-portable.zip"
$ZipPath = Join-Path $ArtifactsRoot $ZipName
$ShaSumsPath = Join-Path $ArtifactsRoot "SHA256SUMS.txt"

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " Open Notch $Version Release Build ($Runtime — UNSIGNED LOCAL)" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "Repo root : $RepoRoot"
Write-Host "Output dir: $PublishDir"

if (-not (Test-Path $AppProject)) {
    throw "Project file not found: $AppProject"
}

if (-not $SkipClean) {
    if (Test-Path $PublishDir) {
        Remove-Item -Path $PublishDir -Recurse -Force
    }
    if (Test-Path $ZipPath) {
        Remove-Item -Path $ZipPath -Force
    }
    if (Test-Path $ShaSumsPath) {
        Remove-Item -Path $ShaSumsPath -Force
    }
}

New-Item -ItemType Directory -Path $PublishDir -Force | Out-Null

# 1. Verify solution lockfiles in strict --locked-mode (never mutates packages.lock.json)
Write-Host "`n[1/5] Verifying solution dependencies (strict --locked-mode)..." -ForegroundColor Yellow
& dotnet restore $SolutionFile --locked-mode
if ($LASTEXITCODE -ne 0) {
    throw "dotnet restore --locked-mode failed with exit code $LASTEXITCODE"
}

# 2. Publish compact framework-dependent .NET 10 Desktop R2R binary with Deterministic=true
#    Redirect NuGetLockFilePath inside artifacts\ and disable lockfile generation for this RID-specific publish
#    so src\**\packages.lock.json are NEVER modified after Step 1 validated them in strict --locked-mode.
Write-Host "`n[2/5] Publishing OpenNotch.App (Release, $Runtime, Framework-Dependent R2R, Deterministic=true)..." -ForegroundColor Yellow
$TempLockPath = Join-Path $ArtifactsRoot ".publish-rid.lock.json"
& dotnet publish $AppProject `
    -c Release `
    -r $Runtime `
    --self-contained false `
    -o $PublishDir `
    -p:RestorePackagesWithLockFile=false `
    -p:NuGetLockFilePath=$TempLockPath `
    -p:PublishReadyToRun=true `
    -p:TieredPGO=false `
    -p:Deterministic=true `
    -p:ContinuousIntegrationBuild=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -p:VersionPrefix=$Version `
    -p:AssemblyVersion="$Version.0" `
    -p:FileVersion="$Version.0"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}
if (Test-Path $TempLockPath) {
    Remove-Item -Path $TempLockPath -Force
}

$ExePath = Join-Path $PublishDir "OpenNotch.exe"
if (-not (Test-Path $ExePath)) {
    throw "Expected executable not found after publish: $ExePath"
}

# 3. Copy mandatory open-source licenses and notices into portable payload
Write-Host "`n[3/5] Bundling open-source licenses and notices..." -ForegroundColor Yellow
$DocsToBundle = @(
    "LICENSE",
    "LICENSE-SDK",
    "NOTICE",
    "THIRD-PARTY-NOTICES.md",
    "README.md",
    "PRIVACY.md"
)
foreach ($doc in $DocsToBundle) {
    $srcDoc = Join-Path $RepoRoot $doc
    if (Test-Path $srcDoc) {
        Copy-Item -Path $srcDoc -Destination (Join-Path $PublishDir $doc) -Force
    } else {
        Write-Warning "Notice file not found (skipped): $srcDoc"
    }
}

# 4. Package portable ZIP archive
Write-Host "`n[4/5] Packaging portable archive: $ZipName ..." -ForegroundColor Yellow
if (Test-Path $ZipPath) {
    Remove-Item -Path $ZipPath -Force
}
Compress-Archive -Path (Join-Path $PublishDir "*") -DestinationPath $ZipPath -CompressionLevel Optimal

$StandaloneName = "OpenNotch-$Version-$Runtime-standalone.exe"
$StandalonePath = Join-Path $ArtifactsRoot $StandaloneName
$SetupName = "OpenNotch-Setup-$Version-$Runtime.exe"
$SetupPath = Join-Path $ArtifactsRoot $SetupName

if ($BuildStandaloneExe -or $BuildInstaller) {
    $StandaloneDir = Join-Path $ArtifactsRoot "publish-standalone\$Runtime"
    if (Test-Path $StandaloneDir) { Remove-Item -Path $StandaloneDir -Recurse -Force }
    New-Item -ItemType Directory -Path $StandaloneDir -Force | Out-Null

    Write-Host "`n[4b] Publishing self-contained single-file EXE ($StandaloneName)..." -ForegroundColor Yellow
    $TempLockPath2 = Join-Path $ArtifactsRoot ".publish-standalone.lock.json"
    & dotnet publish $AppProject `
        -c Release `
        -r $Runtime `
        --self-contained true `
        -o $StandaloneDir `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:RestorePackagesWithLockFile=false `
        -p:NuGetLockFilePath=$TempLockPath2 `
        -p:PublishReadyToRun=true `
        -p:TieredPGO=false `
        -p:Deterministic=true `
        -p:ContinuousIntegrationBuild=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -p:VersionPrefix=$Version `
        -p:AssemblyVersion="$Version.0" `
        -p:FileVersion="$Version.0"
    if ($LASTEXITCODE -ne 0) {
        throw "Standalone single-file dotnet publish failed with exit code $LASTEXITCODE"
    }
    if (Test-Path $TempLockPath2) { Remove-Item -Path $TempLockPath2 -Force }

    $BuiltStandaloneExe = Join-Path $StandaloneDir "OpenNotch.exe"
    if (-not (Test-Path $BuiltStandaloneExe)) {
        throw "Expected standalone executable not found: $BuiltStandaloneExe"
    }
    Copy-Item -Path $BuiltStandaloneExe -Destination $StandalonePath -Force

    if ($BuildInstaller) {
        $IssPath = Join-Path $RepoRoot "installer\OpenNotch.iss"
        $IsccCmd = Get-Command iscc -ErrorAction SilentlyContinue
        if ($null -eq $IsccCmd) {
            $DefaultIscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
            if (Test-Path $DefaultIscc) { $IsccExe = $DefaultIscc } else { $IsccExe = $null }
        } else {
            $IsccExe = $IsccCmd.Source
        }

        if ($IsccExe -and (Test-Path $IssPath)) {
            Write-Host "`n[4c] Building Inno Setup Windows Installer ($SetupName)..." -ForegroundColor Yellow
            & $IsccExe "/DAppVersion=$Version" "/DPublishDir=$StandaloneDir" "/DOutputDir=$ArtifactsRoot" $IssPath
            if ($LASTEXITCODE -ne 0) {
                throw "Inno Setup (ISCC) failed with exit code $LASTEXITCODE"
            }
        } else {
            Write-Warning "Inno Setup (ISCC.exe) not found locally; skipping Setup EXE build (automated in GitHub Actions release.yml)."
        }
    }
}

# 5. Generate and verify SHA256SUMS.txt
Write-Host "`n[5/5] Generating and verifying SHA256SUMS.txt..." -ForegroundColor Yellow
$ZipHash = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$ExeHash = (Get-FileHash -Path $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()

$ShaLines = @(
    "# Open Notch $Version ($Runtime) — SHA-256 Checksums"
    "# Build status: UNSIGNED local release build (public releases planned via SignPath Foundation)"
    "$ZipHash  $ZipName"
    "$ExeHash  publish/$Runtime/OpenNotch.exe"
)
$ExpectedChecksumCount = 2

if (Test-Path $StandalonePath) {
    $StandaloneHash = (Get-FileHash -Path $StandalonePath -Algorithm SHA256).Hash.ToLowerInvariant()
    $ShaLines += "$StandaloneHash  $StandaloneName"
    $ExpectedChecksumCount++
}

if (Test-Path $SetupPath) {
    $SetupHash = (Get-FileHash -Path $SetupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $ShaLines += "$SetupHash  $SetupName"
    $ExpectedChecksumCount++
}

$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllLines($ShaSumsPath, $ShaLines, $Utf8NoBom)

# Independent verification pass reading back SHA256SUMS.txt
Write-Host "`nVerifying checksums against $ShaSumsPath ..." -ForegroundColor Yellow
$VerifiedCount = 0
foreach ($line in (Get-Content -Path $ShaSumsPath)) {
    if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith("#")) {
        continue
    }
    if ($line -match "^([0-9a-fA-F]{64})\s+(.+)$") {
        $expected = $Matches[1].ToLowerInvariant()
        $relFile = $Matches[2].Trim()
        $fullFile = Join-Path $ArtifactsRoot ($relFile -replace "/", "\")
        if (-not (Test-Path $fullFile)) {
            throw "Checksum verification failed: file missing at $fullFile"
        }
        $actual = (Get-FileHash -Path $fullFile -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) {
            throw "Checksum MISMATCH for $relFile! Expected=$expected Actual=$actual"
        }
        Write-Host "  [OK] $relFile" -ForegroundColor Green
        Write-Host "       SHA256: $actual" -ForegroundColor DarkGray
        $VerifiedCount++
    }
}

if ($VerifiedCount -ne $ExpectedChecksumCount) {
    throw "Expected $ExpectedChecksumCount verified checksum entries, got $VerifiedCount"
}

$ZipInfo = Get-Item $ZipPath
$ExeInfo = Get-Item $ExePath
$ZipSizeMB = [Math]::Round($ZipInfo.Length / 1MB, 2)
$ExeSizeKB = [Math]::Round($ExeInfo.Length / 1KB, 2)

Write-Host "`n============================================================" -ForegroundColor Green
Write-Host " BUILD COMPLETE (UNSIGNED LOCAL ARTIFACTS VERIFIED)" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green
Write-Host ("Portable ZIP : {0} ({1:N0} bytes / {2} MB)" -f $ZipPath, $ZipInfo.Length, $ZipSizeMB)
Write-Host ("ZIP SHA-256  : {0}" -f $ZipHash)
Write-Host ("Executable   : {0} ({1:N0} bytes / {2} KB)" -f $ExePath, $ExeInfo.Length, $ExeSizeKB)
Write-Host ("EXE SHA-256  : {0}" -f $ExeHash)
Write-Host ("Checksums    : {0}" -f $ShaSumsPath)
Write-Host "Signature    : UNSIGNED (local build; SignPath Foundation planned for public releases)"
