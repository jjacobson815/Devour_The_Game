[CmdletBinding()]
param(
    [string]$TargetRoot = 'C:\Users\User\source\repos\portfolio\public\demos\accretion',
    [int]$WebpQuality = 82
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$gameDir = Split-Path -Parent $scriptDir
$wasmProj = Join-Path $gameDir 'Accretion.WebWasm\Accretion.WebWasm.csproj'
$contractSrc = Join-Path $gameDir 'Accretion.WebWasm\contract.json'
$publishWwwroot = Join-Path $gameDir 'Accretion.WebWasm\bin\Release\net8.0\publish\wwwroot'
$publishFramework = Join-Path $publishWwwroot '_framework'
$tier1SpritesDir = Join-Path $gameDir 'assets\tier1\entities'

$wasmDest = Join-Path $TargetRoot 'wasm'
$wasmFrameworkDest = Join-Path $wasmDest '_framework'
$spritesDest = Join-Path $TargetRoot 'sprites'

function Write-Utf8NoBom {
    param([string]$Path, [string]$Text)
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Text, $utf8NoBom)
}

function Get-GzipSizeBytes {
    param([string]$FilePath)
    $bytes = [System.IO.File]::ReadAllBytes($FilePath)
    $ms = New-Object System.IO.MemoryStream
    try {
        $gz = New-Object System.IO.Compression.GZipStream($ms, [System.IO.Compression.CompressionLevel]::Optimal, $true)
        try {
            $gz.Write($bytes, 0, $bytes.Length)
        } finally {
            $gz.Dispose()
        }
        return [long]$ms.Length
    } finally {
        $ms.Dispose()
    }
}

Write-Host '[1/4] Publishing Accretion.WebWasm (Release, browser-wasm)...' -ForegroundColor Cyan
Push-Location $gameDir
try {
    & dotnet publish 'Accretion.WebWasm/Accretion.WebWasm.csproj' -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }
} finally {
    Pop-Location
}

if (-not (Test-Path $publishFramework)) {
    throw "Expected published _framework directory not found: $publishFramework"
}
if (-not (Test-Path $contractSrc)) {
    throw "Expected ABI contract not found: $contractSrc"
}

Write-Host "[2/4] Syncing WASM runtime bundle -> $wasmDest" -ForegroundColor Cyan
if (Test-Path $wasmDest) {
    Get-ChildItem -Path $wasmDest -Force | Remove-Item -Recurse -Force
}
New-Item -ItemType Directory -Path $wasmFrameworkDest -Force | Out-Null

$runtimeFiles = Get-ChildItem -Path $publishFramework -File | Where-Object {
    ($_.Name -match '\.(wasm|js)$' -or $_.Name -eq 'blazor.boot.json' -or $_.Name -eq 'mono-config.json') -and
    ($_.Name -notmatch '\.pdb(\.|$)')
}

if ($runtimeFiles.Count -eq 0) {
    throw "No runtime files found in $publishFramework"
}

foreach ($f in $runtimeFiles) {
    Copy-Item -Path $f.FullName -Destination (Join-Path $wasmFrameworkDest $f.Name) -Force
}
Copy-Item -Path $contractSrc -Destination (Join-Path $wasmDest 'contract.json') -Force

# Sanity check: ensure Accretion.WebWasm.wasm and Accretion.Core.wasm are present
foreach ($required in @('dotnet.js', 'dotnet.native.wasm', 'blazor.boot.json', 'Accretion.WebWasm.wasm', 'Accretion.Core.wasm')) {
    $reqPath = Join-Path $wasmFrameworkDest $required
    if (-not (Test-Path $reqPath)) {
        throw "Required WASM runtime artifact missing from publish output: $required"
    }
}

Write-Host "[3/4] Converting Tier 1 sprite sheets -> $spritesDest" -ForegroundColor Cyan
if (Test-Path $spritesDest) {
    Get-ChildItem -Path $spritesDest -Force | Remove-Item -Recurse -Force
}
New-Item -ItemType Directory -Path $spritesDest -Force | Out-Null

$magickCmd = Get-Command 'magick' -ErrorAction SilentlyContinue
$ffmpegCmd = Get-Command 'ffmpeg' -ErrorAction SilentlyContinue
$cwebpCmd = Get-Command 'cwebp' -ErrorAction SilentlyContinue

$spriteSpecs = @(
    @{ Id = 'amoeba';         Source = 'amoeba_sheet.png';   Cols = 4; Rows = 2; TargetW = 1024; TargetH = 512 },
    @{ Id = 'ciliate';        Source = 'ciliate_sheet.png';  Cols = 4; Rows = 2; TargetW = 1024; TargetH = 512 },
    @{ Id = 'crystal_shards'; Source = 'crystal_shards.png'; Cols = 1; Rows = 1; TargetW = 256;  TargetH = 256 },
    @{ Id = 'rotifer';        Source = 'rotifer_sheet.png';  Cols = 4; Rows = 2; TargetW = 1024; TargetH = 512 }
)

$manifestEntries = @()
foreach ($spec in $spriteSpecs) {
    $srcPath = Join-Path $tier1SpritesDir $spec.Source
    if (-not (Test-Path $srcPath)) {
        throw "Missing Tier 1 sprite source: $srcPath"
    }

    $baseName = [System.IO.Path]::GetFileNameWithoutExtension($spec.Source)
    $outFormat = 'webp'
    $outFile = "$baseName.webp"
    $outPath = Join-Path $spritesDest $outFile

    if ($null -ne $magickCmd) {
        & $magickCmd.Source $srcPath -resize "$($spec.TargetW)x$($spec.TargetH)!" -quality $WebpQuality -define 'webp:method=6' $outPath
        if ($LASTEXITCODE -ne 0) { throw "magick conversion failed for $srcPath" }
    } elseif ($null -ne $cwebpCmd) {
        & $cwebpCmd.Source -quiet -q $WebpQuality -resize $spec.TargetW $spec.TargetH $srcPath -o $outPath
        if ($LASTEXITCODE -ne 0) { throw "cwebp conversion failed for $srcPath" }
    } elseif ($null -ne $ffmpegCmd) {
        & $ffmpegCmd.Source -y -loglevel error -i $srcPath -vf "scale=$($spec.TargetW):$($spec.TargetH)" -q:v $WebpQuality $outPath
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg conversion failed for $srcPath" }
    } else {
        # Fallback: copy resized PNG via System.Drawing if no WebP encoder is installed
        $outFormat = 'png'
        $outFile = "$baseName.png"
        $outPath = Join-Path $spritesDest $outFile
        Add-Type -AssemblyName System.Drawing
        $srcImg = [System.Drawing.Image]::FromFile($srcPath)
        try {
            $bmp = New-Object System.Drawing.Bitmap($spec.TargetW, $spec.TargetH)
            try {
                $g = [System.Drawing.Graphics]::FromImage($bmp)
                try {
                    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $g.DrawImage($srcImg, 0, 0, $spec.TargetW, $spec.TargetH)
                } finally { $g.Dispose() }
                $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
            } finally { $bmp.Dispose() }
        } finally { $srcImg.Dispose() }
    }

    $fileInfo = Get-Item $outPath
    $manifestEntries += [ordered]@{
        id          = $spec.Id
        file        = $outFile
        format      = $outFormat
        width       = $spec.TargetW
        height      = $spec.TargetH
        cols        = $spec.Cols
        rows        = $spec.Rows
        frameCount  = ($spec.Cols * $spec.Rows)
        frameWidth  = [int]($spec.TargetW / $spec.Cols)
        frameHeight = [int]($spec.TargetH / $spec.Rows)
        bytes       = [long]$fileInfo.Length
    }
}

$manifestObj = [ordered]@{
    version   = 1
    tier      = 1
    basePath  = '/demos/accretion/sprites/'
    sprites   = $manifestEntries
}
$manifestJson = ($manifestObj | ConvertTo-Json -Depth 5) + "`n"
Write-Utf8NoBom -Path (Join-Path $spritesDest 'sprites-manifest.json') -Text $manifestJson

Write-Host '[4/4] Computing payload sizes...' -ForegroundColor Cyan
$wasmSyncedFiles = Get-ChildItem -Path $wasmDest -Recurse -File
$spriteSyncedFiles = Get-ChildItem -Path $spritesDest -Recurse -File

[long]$wasmRaw = 0
[long]$wasmGz = 0
foreach ($f in $wasmSyncedFiles) {
    $wasmRaw += $f.Length
    $wasmGz += Get-GzipSizeBytes -FilePath $f.FullName
}

[long]$spriteRaw = 0
[long]$spriteGz = 0
foreach ($f in $spriteSyncedFiles) {
    $spriteRaw += $f.Length
    $spriteGz += Get-GzipSizeBytes -FilePath $f.FullName
}

$totalRaw = $wasmRaw + $spriteRaw
$totalGz = $wasmGz + $spriteGz

Write-Host ''
Write-Host '=== Accretion Web-WASM Export Summary ===' -ForegroundColor Green
Write-Host ("Target Root : {0}" -f $TargetRoot)
Write-Host ("WASM Files  : {0} files | Raw: {1:N2} MB | Gzip: {2:N2} MB" -f $wasmSyncedFiles.Count, ($wasmRaw / 1MB), ($wasmGz / 1MB))
Write-Host ("Sprites     : {0} files | Raw: {1:N2} MB | Gzip: {2:N2} MB" -f $spriteSyncedFiles.Count, ($spriteRaw / 1MB), ($spriteGz / 1MB))
Write-Host ("TOTAL       : {0} files | Raw: {1:N2} MB | Gzip: {2:N2} MB" -f ($wasmSyncedFiles.Count + $spriteSyncedFiles.Count), ($totalRaw / 1MB), ($totalGz / 1MB))
Write-Host '=========================================' -ForegroundColor Green
