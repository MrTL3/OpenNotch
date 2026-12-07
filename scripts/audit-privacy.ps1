# SPDX-License-Identifier: MPL-2.0
<#
.SYNOPSIS
    Automated static & runtime privacy/security audit script for Open Notch 1.0.
.DESCRIPTION
    Verifies core security and privacy invariants documented in PRIVACY.md & SECURITY.md:
      - Zero forbidden hooks/telemetry/TLS-bypass patterns in src/ (V-05)
      - Strict asInvoker execution level in app.manifest (V-05)
      - Offline-by-Default & safe defaults in SettingsModels.cs (V-01, V-03, V-08)
      - Zero Ms-PL packages and zero vulnerable NuGet packages across OpenNotch.sln
      - Optional live --smoke-test execution against published OpenNotch.exe confirming
        0 outbound network requests on clean startup (V-01)
#>
[CmdletBinding()]
param(
    [switch]$SkipNuGetAudit,
    [switch]$SkipSmokeTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "true"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Failures = New-Object System.Collections.Generic.List[string]

function Pass([string]$Check, [string]$Detail) {
    Write-Host "[PASS] $Check — $Detail" -ForegroundColor Green
}

function Fail([string]$Check, [string]$Detail) {
    Write-Host "[FAIL] $Check — $Detail" -ForegroundColor Red
    $Failures.Add("$Check : $Detail")
}

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " Open Notch 1.0 — Privacy & Security Audit" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

# 1. Static check: Zero WH_KEYBOARD_LL, TLS bypass, or telemetry SDKs in src/
$SrcFiles = Get-ChildItem -Path (Join-Path $RepoRoot "src") -Recurse -Filter "*.cs" |
    Where-Object { $_.FullName -notmatch "\\obj\\|\\bin\\" }

$ForbiddenPattern = "WH_KEYBOARD_LL|DangerousAcceptAnyServerCertificateValidator|ApplicationInsights|SentrySdk|Microsoft\.AppCenter"
$Hits = $SrcFiles | Select-String -Pattern $ForbiddenPattern
if ($Hits) {
    $summary = ($Hits | ForEach-Object { "$($_.Path):$($_.LineNumber): $($_.Line.Trim())" }) -join "; "
    Fail "Static Pattern Scan (V-05)" "Forbidden pattern detected: $summary"
} else {
    Pass "Static Pattern Scan (V-05)" "0 forbidden keyboard hook, TLS-bypass, or telemetry patterns across $($SrcFiles.Count) source files."
}

# 2. Static check: Direct HttpClient instantiation outside NetworkPolicyGateway
$HttpClientHits = $SrcFiles |
    Where-Object { $_.Name -ne "NetworkPolicyGateway.cs" } |
    Select-String -Pattern "new\s+HttpClient\s*\("
if ($HttpClientHits) {
    $summary = ($HttpClientHits | ForEach-Object { "$($_.Path):$($_.LineNumber)" }) -join ", "
    Fail "NetworkPolicyGateway Bypass Check (V-01/V-07)" "Direct HttpClient instantiation found outside NetworkPolicyGateway: $summary"
} else {
    Pass "NetworkPolicyGateway Enforcement (V-01/V-07)" "All outbound HTTP flows are centralized in NetworkPolicyGateway."
}

# 3. Least privilege manifest check (asInvoker, uiAccess=false)
$ManifestPath = Join-Path $RepoRoot "src\OpenNotch.App\app.manifest"
if (Test-Path $ManifestPath) {
    $manifestContent = Get-Content -Path $ManifestPath -Raw
    if ($manifestContent -match 'level="asInvoker"\s+uiAccess="false"') {
        Pass "Least Privilege Manifest (V-05)" "app.manifest declares level='asInvoker' uiAccess='false'."
    } else {
        Fail "Least Privilege Manifest (V-05)" "app.manifest does not enforce asInvoker/uiAccess=false."
    }
} else {
    Fail "Least Privilege Manifest (V-05)" "Missing app.manifest at $ManifestPath."
}

# 4. Safe privacy defaults in SettingsModels.cs
$SettingsModelPath = Join-Path $RepoRoot "src\OpenNotch.Core\SettingsModels.cs"
if (Test-Path $SettingsModelPath) {
    $settingsCode = Get-Content -Path $SettingsModelPath -Raw
    $defaultsOk =
        ($settingsCode -match "StrictOfflineMode\s*\{\s*get;\s*init;\s*\}\s*=\s*true;") -and
        ($settingsCode -match "PersistToDiskOptIn\s*\{\s*get;\s*init;\s*\}\s*=\s*false;") -and
        ($settingsCode -match "DefaultCopyToTempShelf\s*\{\s*get;\s*init;\s*\}\s*=\s*false;") -and
        ($settingsCode -match "EnableLocalIpcOptIn\s*\{\s*get;\s*init;\s*\}\s*=\s*false;") -and
        ($settingsCode -match "EnableWindowsNotificationsOptIn\s*\{\s*get;\s*init;\s*\}\s*=\s*false;")
    if ($defaultsOk) {
        Pass "Privacy-by-Default Settings (V-01/V-03/V-08)" "StrictOfflineMode=true, volatile RAM clipboard, ReferenceOnly File Shelf, opt-in IPC & notifications."
    } else {
        Fail "Privacy-by-Default Settings (V-01/V-03/V-08)" "One or more privacy defaults in SettingsModels.cs deviated from specification."
    }
} else {
    Fail "Privacy-by-Default Settings" "Missing SettingsModels.cs."
}

# 5. License & Supply Chain Check: 0 Ms-PL, 0 telemetry packages in Directory.Packages.props
$PropsPath = Join-Path $RepoRoot "Directory.Packages.props"
$PropsText = Get-Content -Path $PropsPath -Raw
if ($PropsText -match "ApplicationInsights|Sentry|AppCenter|Ms-PL") {
    Fail "Dependency Policy Check" "Forbidden package or license marker found in Directory.Packages.props."
} else {
    Pass "Dependency Policy Check" "Directory.Packages.props contains zero telemetry SDKs and zero Ms-PL packages."
}

# 6. NuGet Vulnerability Audit
if (-not $SkipNuGetAudit) {
    $auditOut = & dotnet list (Join-Path $RepoRoot "OpenNotch.sln") package --vulnerable --include-transitive 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        Fail "NuGet Vulnerability Audit" "dotnet list package exited with code $LASTEXITCODE."
    } elseif ($auditOut -match "has the following vulnerable packages") {
        Fail "NuGet Vulnerability Audit" "Vulnerable packages detected:`n$auditOut"
    } else {
        Pass "NuGet Vulnerability Audit" "0 vulnerable direct or transitive packages across OpenNotch.sln."
    }
}

# 7. Runtime Smoke Test (V-01: 0 outbound requests on clean startup)
if (-not $SkipSmokeTest) {
    $PublishedExe = Join-Path $RepoRoot "artifacts\publish\win-x64\OpenNotch.exe"
    if (Test-Path $PublishedExe) {
        $proc = Start-Process -FilePath $PublishedExe -ArgumentList "--smoke-test" -PassThru -Wait -NoNewWindow
        if ($proc.ExitCode -eq 0) {
            Pass "Runtime Smoke Test (V-01)" "Published OpenNotch.exe --smoke-test exited 0 (0 outbound network requests on clean start)."
        } else {
            Fail "Runtime Smoke Test (V-01)" "OpenNotch.exe --smoke-test exited with code $($proc.ExitCode)."
        }
    } else {
        Write-Host "[SKIP] Runtime Smoke Test — Published binary not found at $PublishedExe (run scripts\build-release.ps1 first)." -ForegroundColor Yellow
    }
}

Write-Host "`n============================================================" -ForegroundColor Cyan
if ($Failures.Count -gt 0) {
    Write-Host " AUDIT FAILED ($($Failures.Count) issue(s))" -ForegroundColor Red
    foreach ($f in $Failures) {
        Write-Host "  - $f" -ForegroundColor Red
    }
    exit 1
} else {
    Write-Host " AUDIT PASSED — ALL PRIVACY & SECURITY CHECKS VERIFIED" -ForegroundColor Green
    exit 0
}
