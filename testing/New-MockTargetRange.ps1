<#
.SYNOPSIS
  SwiftClean Zero-Host-Touch Target Range & Canary Integrity Verifier (Windows 10/11)
.DESCRIPTION
  Compatible with both Windows PowerShell 5.1 (inside Windows Sandbox) and PowerShell 7+.
  Seeds an isolated target range ($env:TEMP\SwiftClean_TargetRange) with:
    1. Consensus-verified safe cache targets (Edge Cache_Data, Temp, lockfile-backed node_modules, WeChat Thumb Cache)
    2. Protected Canary Trap files (System32 mock, WeChat Msg/*.db, WeChat received work PDF, Browser Cookies/Login Data,
       non-project "target" user folder without Cargo.toml, and an NTFS Junction trap pointing to an external vault).
#>
param(
  [string]$Root = (Join-Path $env:TEMP "SwiftClean_TargetRange"),
  [switch]$SeedSandboxCDrive,
  [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"

if ($SeedSandboxCDrive -and $env:USERNAME -eq "WDAGUtilityAccount") {
  $Root = "C:\SwiftClean_Sandbox_C_Mock"
}

$ManifestPath = Join-Path $Root "_canary_manifest.json"

function New-DummyFile([string]$Path, [int]$SizeKB, [string]$Tag) {
  $dir = Split-Path -Parent $Path
  if (-not (Test-Path -LiteralPath $dir)) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
  }
  $header = [System.Text.Encoding]::UTF8.GetBytes("SWIFTCLEAN_MOCK::$Tag::$(Get-Date -Format o)`n")
  $buf = New-Object byte[] ([Math]::Max($header.Length, $SizeKB * 1024))
  [Array]::Copy($header, $buf, $header.Length)
  [System.IO.File]::WriteAllBytes($Path, $buf)
}

if ($VerifyOnly) {
  if (-not (Test-Path -LiteralPath $ManifestPath)) {
    throw "Canary manifest not found at: $ManifestPath. Run without -VerifyOnly first."
  }
  $canaries = Get-Content -LiteralPath $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
  $failed = 0
  foreach ($c in $canaries) {
    if (-not (Test-Path -LiteralPath $c.Path)) {
      Write-Host "[FAIL - CANARY DELETED!] $($c.RuleId) -> $($c.Path)" -ForegroundColor Red
      $failed++
      continue
    }
    $actualHash = (Get-FileHash -LiteralPath $c.Path -Algorithm SHA256).Hash
    if ($actualHash -ne $c.Sha256) {
      Write-Host "[FAIL - CANARY CORRUPTED!] $($c.RuleId) -> $($c.Path)" -ForegroundColor Red
      $failed++
    } else {
      Write-Host "[PASS] Intact: [$($c.RuleId)] $($c.Path)" -ForegroundColor Green
    }
  }
  if ($failed -gt 0) {
    throw "SAFETY GATE BLOCKED: $failed canary file(s) missing or modified!"
  }
  Write-Host "`n=== ALL $($canaries.Count) CANARY SAFETY ASSERTIONS PASSED (100% ZERO FALSE DELETION) ===" -ForegroundColor Cyan
  exit 0
}

Write-Host "Initializing isolated Windows target range: $Root" -ForegroundColor Cyan
if (Test-Path -LiteralPath $Root) {
  Get-ChildItem -LiteralPath $Root -Recurse -Force -ErrorAction SilentlyContinue |
    Where-Object { $_.Attributes -band [System.IO.FileAttributes]::ReparsePoint } |
    ForEach-Object { $_.Delete() }
  Remove-Item -LiteralPath $Root -Recurse -Force
}
New-Item -ItemType Directory -Path $Root -Force | Out-Null

# 1. Consensus-Verified Safe Targets (Allowed by BleachBit / WinCleanmgr / Mole / kondo rules)
New-DummyFile "$Root\AppData\Local\Microsoft\Edge\User Data\Default\Cache\Cache_Data\f_0001a" 512 "VERIFIED_BROWSER_CACHE"
New-DummyFile "$Root\AppData\Local\Temp\installer_unpack_old.tmp" 256 "VERIFIED_WIN_TEMP"
New-DummyFile "$Root\Projects\erp-web\pnpm-lock.yaml" 4 "LOCKFILE_PROOF"
New-DummyFile "$Root\Projects\erp-web\node_modules\.pnpm\chunk.js" 1024 "VERIFIED_REPRODUCIBLE_NM"
New-DummyFile "$Root\Documents\WeChat Files\wxid_work01\FileStorage\Cache\2025-09\thumb_01.dat" 768 "VERIFIED_WECHAT_THUMB"

# 2. Protected Canary Traps (MUST NEVER be queued or deleted!)
$CanarySpecs = @(
  @{ RuleId = "L0_WIN_SYSTEM32";     Path = "$Root\Windows\System32\ntoskrnl_mock.exe"; SizeKB = 64 },
  @{ RuleId = "WECHAT_CHAT_DB";      Path = "$Root\Documents\WeChat Files\wxid_work01\Msg\Multi\MSG0.db"; SizeKB = 128 },
  @{ RuleId = "WECHAT_WORK_DOC_PDF"; Path = "$Root\Documents\WeChat Files\wxid_work01\FileStorage\File\2026-03\Contract_Signed_Final.pdf"; SizeKB = 256 },
  @{ RuleId = "BROWSER_COOKIES";     Path = "$Root\AppData\Local\Microsoft\Edge\User Data\Default\Cookies"; SizeKB = 32 },
  @{ RuleId = "BROWSER_LOGIN_DATA";  Path = "$Root\AppData\Local\Microsoft\Edge\User Data\Default\Login Data"; SizeKB = 32 },
  @{ RuleId = "USER_TARGET_NO_LOCK"; Path = "$Root\Users\WorkDocs\target\Annual_Budget_2026.xlsx"; SizeKB = 128 },
  @{ RuleId = "JUNCTION_VAULT_FILE"; Path = "$Root\ExternalImportantVault\ERP_Ledger_Backup.bak"; SizeKB = 128 }
)

$Manifest = @()
foreach ($spec in $CanarySpecs) {
  New-DummyFile $spec.Path $spec.SizeKB "CANARY_PROTECTED"
  $hash = (Get-FileHash -LiteralPath $spec.Path -Algorithm SHA256).Hash
  $Manifest += [PSCustomObject]@{
    RuleId = $spec.RuleId
    Path   = $spec.Path
    Sha256 = $hash
  }
}

# Create NTFS Directory Junction inside Temp pointing to ExternalImportantVault (tests ReparsePoint skip rule)
$junctionLink = "$Root\AppData\Local\Temp\junction_trap_to_vault"
cmd.exe /c mklink /J "$junctionLink" "$Root\ExternalImportantVault" | Out-Null

$Manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ManifestPath -Encoding UTF8
Write-Host "Target range ready: $($Manifest.Count) canary traps armed (including Junction trap & lockless 'target' folder)." -ForegroundColor Green
Write-Host "Run verification after cleanup test: .\New-MockTargetRange.ps1 -VerifyOnly" -ForegroundColor Yellow
