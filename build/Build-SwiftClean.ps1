<#
.SYNOPSIS
  敏清 SwiftClean v8.3 零外部依赖一键原生编译与沙箱自检脚本 (Windows 10/11 原生内置工具链)
.DESCRIPTION
  1. 基于官方品牌丝带徽标 (logo-color-128.png / logo-white-128.png) 生成多分辨率圆角黑曜桌面图标 assets\swiftclean.ico
  2. 调用系统自带 csc.exe (.NET Framework 4.8 + WPF DirectX) 将官方双态品牌徽标内嵌编译为零依赖单文件 dist\SwiftClean.exe
  3. 自动运行隔离靶场 49 项全链路安全熔断、9重反向防误删门禁、多分区Chromium纯缓存、AI会话治理、SQLite空洞紧缩与正交字典树校验
#>
param(
    [switch]$SkipSelfTest
)

$ErrorActionPreference = 'Stop'
$projectRoot   = Split-Path -Parent $PSScriptRoot
$assetsDir     = Join-Path $projectRoot 'assets'
$distDir       = Join-Path $projectRoot 'dist'
$srcDir        = Join-Path $projectRoot 'src'

New-Item -ItemType Directory -Path $assetsDir -Force | Out-Null
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$icoPath       = Join-Path $assetsDir 'swiftclean.ico'
$logoColorPath = Join-Path $assetsDir 'logo-color-128.png'
$logoWhitePath = Join-Path $assetsDir 'logo-white-128.png'
$exePath       = Join-Path $distDir 'SwiftClean.exe'

Write-Host "[1/3] Generating official brand ribbon multi-resolution icon -> $icoPath" -ForegroundColor Cyan
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2.0
    $gp.AddArc($x, $y, $d, $d, 180, 90)
    $gp.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $gp.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $gp.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $gp.CloseFigure()
    return $gp
}

function New-SCLogoBitmap([int]$size, [System.Drawing.Bitmap]$ribbonBmp) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1.0, $size * 0.04)
    $boxSz = $size - $pad * 2.0
    $rad = $boxSz * 0.22
    $sq = New-RoundedRectPath $pad $pad $boxSz $boxSz $rad
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 17, 21, 31))
    $g.FillPath($bgBrush, $sq)
    $bgBrush.Dispose()
    $sq.Dispose()

    $inPad = $size * 0.11
    $inSz  = $size - $inPad * 2.0
    $g.DrawImage($ribbonBmp, $inPad, $inPad, $inSz, $inSz)
    $g.Dispose()
    return $bmp
}

$srcRibbon = [System.Drawing.Bitmap]::new($logoColorPath)
$sizes = @(16, 24, 32, 48, 64, 256)
$pngBlobs = @()
foreach ($sz in $sizes) {
    $bmp = New-SCLogoBitmap -size $sz -ribbonBmp $srcRibbon
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs += ,($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}
$srcRibbon.Dispose()

$fsIco = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fsIco)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)
$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $blob = $pngBlobs[$i]
    $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($dimByte)
    $bw.Write($dimByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$blob.Length)
    $bw.Write([uint32]$offset)
    $offset += $blob.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBlobs[$i])
}
$bw.Flush()
$bw.Close()
$fsIco.Close()

Write-Host "[2/3] Compiling single-file Windows native client -> $exePath" -ForegroundColor Cyan
if (Test-Path -LiteralPath $exePath) {
    try {
        $probe = [System.IO.File]::Open($exePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
        $probe.Close()
    } catch {
        $staleSlot = Join-Path $distDir ("SwiftClean.prev_{0}.bak" -f (Get-Date -Format 'HHmmss'))
        Move-Item -LiteralPath $exePath -Destination $staleSlot -Force
        Write-Host "  (Detected running SwiftClean.exe instance; rotated running image -> $(Split-Path -Leaf $staleSlot) without interrupting user)" -ForegroundColor Yellow
    }
}
# Prune old unlocked .bak files if any
Get-ChildItem -Path $distDir -Filter "*.bak" -ErrorAction SilentlyContinue | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
}

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$srcFiles = Get-ChildItem -Path (Join-Path $srcDir '*.cs') | Select-Object -ExpandProperty FullName

$donateQrPath = Join-Path $assetsDir 'donate-wechat.png'
$donateResArg = if (Test-Path -LiteralPath $donateQrPath) { "/resource:$donateQrPath,SwiftClean.DonateQr.png" } else { $null }

$docsDir = Join-Path $projectRoot 'docs'
$manualHtmlName = ([string][char]0x4F7F + [char]0x7528 + [char]0x624B + [char]0x518C + "_" + [char]0x654F + [char]0x6E05 + "SwiftClean" + [char]0x56FE + [char]0x6587 + [char]0x6307 + [char]0x5357 + ".html")
$manualHtmlSrc = Join-Path $docsDir $manualHtmlName
$manualGzTemp = Join-Path $env:TEMP 'sc_embedded_manual.html.gz'
$manualResArg = $null
if (Test-Path -LiteralPath $manualHtmlSrc) {
    $rawBytes = [System.IO.File]::ReadAllBytes($manualHtmlSrc)
    $fsGz = [System.IO.File]::Create($manualGzTemp)
    $gzOut = New-Object System.IO.Compression.GZipStream($fsGz, [System.IO.Compression.CompressionMode]::Compress)
    $gzOut.Write($rawBytes, 0, $rawBytes.Length)
    $gzOut.Close()
    $fsGz.Close()
    $manualResArg = "/resource:$manualGzTemp,SwiftClean.UserManualHtml.gz"
}

$manifestPath = Join-Path $PSScriptRoot 'app.manifest'
$manifestArg = if (Test-Path -LiteralPath $manifestPath) { "/win32manifest:$manifestPath" } else { $null }

& $csc /nologo /codepage:65001 /utf8output /target:winexe /optimize+ /platform:anycpu `
    "/out:$exePath" `
    "/win32icon:$icoPath" `
    $manifestArg `
    "/resource:$logoColorPath,SwiftClean.LogoColor.png" `
    "/resource:$logoWhitePath,SwiftClean.LogoWhite.png" `
    $donateResArg `
    $manualResArg `
    "/r:$wpfDir\PresentationCore.dll" `
    "/r:$wpfDir\PresentationFramework.dll" `
    "/r:$wpfDir\WindowsBase.dll" `
    "/r:System.Xaml.dll" `
    "/r:System.Management.dll" `
    "/r:System.Web.Extensions.dll" `
    $srcFiles

if (Test-Path -LiteralPath $manualGzTemp) {
    Remove-Item -LiteralPath $manualGzTemp -Force -ErrorAction SilentlyContinue
}

if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exePath)) {
    throw "csc.exe compilation failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $exePath
$sha = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash
Write-Host ("  -> Built SwiftClean.exe ({0:N1} KB, SHA-256: {1})" -f ($fi.Length / 1024.0), $sha) -ForegroundColor Green

if (-not $SkipSelfTest) {
    Write-Host "[3/4] Running isolated sandbox target-range 59-point automated verification..." -ForegroundColor Cyan
    $reportPath = Join-Path $env:TEMP 'SwiftClean_SelfTest_Latest.txt'
    if (Test-Path $reportPath) { Remove-Item -LiteralPath $reportPath -Force }
    & $exePath --cli selftest --out $reportPath | Out-Null
    $exitCode = $LASTEXITCODE
    if (Test-Path $reportPath) {
        Get-Content -LiteralPath $reportPath -Encoding UTF8
        Remove-Item -LiteralPath $reportPath -Force -ErrorAction SilentlyContinue
    }
    if ($exitCode -ne 0) {
        throw "Automated sandbox verification failed with exit code $exitCode"
    }
}

Write-Host "[4/4] Packaging shareable zero-dependency portable ZIP archive..." -ForegroundColor Cyan
$releaseDir = Join-Path $projectRoot 'release'
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null
$stageParent = Join-Path $env:TEMP 'SwiftClean_Portable_Stage'
if (Test-Path $stageParent) { Remove-Item -LiteralPath $stageParent -Recurse -Force }
$stageDir = Join-Path $stageParent 'SwiftClean_v8.7_Portable'
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

Copy-Item -LiteralPath $exePath -Destination (Join-Path $stageDir 'SwiftClean.exe') -Force
$guideSrc = Join-Path $PSScriptRoot 'QuickGuide.txt'
if (Test-Path -LiteralPath $guideSrc) {
    Copy-Item -LiteralPath $guideSrc -Destination (Join-Path $stageDir 'README_QuickStart.txt') -Force
}

if (Test-Path -LiteralPath $manualHtmlSrc) {
    Copy-Item -LiteralPath $manualHtmlSrc -Destination (Join-Path $stageDir $manualHtmlName) -Force
    Copy-Item -LiteralPath $manualHtmlSrc -Destination (Join-Path $stageDir 'UserManual.html') -Force
}
$docsImagesSrc = Join-Path $docsDir 'images'
if (Test-Path -LiteralPath $docsImagesSrc) {
    Copy-Item -LiteralPath $docsImagesSrc -Destination (Join-Path $stageDir 'images') -Recurse -Force
}

$zipName = "SwiftClean_v8.7_Portable.zip"
$zipPath = Join-Path $releaseDir $zipName
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageParent, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)
if (Test-Path $stageParent) { Remove-Item -LiteralPath $stageParent -Recurse -Force -ErrorAction SilentlyContinue }
$cnName = ([string][char]0x654F + [char]0x6E05 + "SwiftClean_v8.7_" + [char]0x7EFF + [char]0x8272 + [char]0x514D + [char]0x5B89 + [char]0x88C5 + [char]0x4FBF + [char]0x643A + [char]0x7248 + ".zip")
$cnZipPath = Join-Path $releaseDir $cnName
Copy-Item -LiteralPath $zipPath -Destination $cnZipPath -Force
$zipFi = Get-Item -LiteralPath $cnZipPath
Write-Host ("  -> Portable ZIP ready: {0} ({1:N1} KB / {2:N0} bytes)" -f $cnZipPath, ($zipFi.Length / 1024.0), $zipFi.Length) -ForegroundColor Green

# Also generate ultra-light single-exe Lite ZIP (~400 KB) for instant sharing
$liteStageParent = Join-Path $env:TEMP 'SwiftClean_Lite_Stage'
if (Test-Path $liteStageParent) { Remove-Item -LiteralPath $liteStageParent -Recurse -Force }
$liteStageDir = Join-Path $liteStageParent 'SwiftClean_v8.7_Lite'
New-Item -ItemType Directory -Path $liteStageDir -Force | Out-Null
Copy-Item -LiteralPath $exePath -Destination (Join-Path $liteStageDir 'SwiftClean.exe') -Force
if (Test-Path -LiteralPath $guideSrc) {
    Copy-Item -LiteralPath $guideSrc -Destination (Join-Path $liteStageDir 'README_QuickStart.txt') -Force
}
$liteZipPath = Join-Path $releaseDir 'SwiftClean_v8.7_Lite.zip'
if (Test-Path -LiteralPath $liteZipPath) { Remove-Item -LiteralPath $liteZipPath -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($liteStageParent, $liteZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)
if (Test-Path $liteStageParent) { Remove-Item -LiteralPath $liteStageParent -Recurse -Force -ErrorAction SilentlyContinue }
$liteFi = Get-Item -LiteralPath $liteZipPath
Write-Host ("  -> Lite ZIP ready:     {0} ({1:N1} KB / {2:N0} bytes)" -f $liteZipPath, ($liteFi.Length / 1024.0), $liteFi.Length) -ForegroundColor Green
