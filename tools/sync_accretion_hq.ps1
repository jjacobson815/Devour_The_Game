param(
    [string]$TargetRoot = '',
    [switch]$SkipRepomix
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$BundleRel = '.agents\artifacts\repomix-accretion-core-and-game.md'
$BundlePath = Join-Path $RepoRoot $BundleRel
$LocalTargetsDir = Join-Path $RepoRoot '.agents\artifacts\area1_targets'

function Resolve-AccretionHqRoot {
    param([string]$ExplicitRoot)
    if (-not [string]::IsNullOrWhiteSpace($ExplicitRoot)) {
        return $ExplicitRoot
    }
    if (-not [string]::IsNullOrWhiteSpace($env:ACCRETION_HQ_DIR)) {
        return $env:ACCRETION_HQ_DIR
    }
    foreach ($letter in 'G','H','I','J','K','L','M','N','O','P','Q','R','S','T','U','V','W','X','Y','Z') {
        $driveRoot = "${letter}:\My Drive"
        if (Test-Path $driveRoot) {
            return (Join-Path $driveRoot 'Accretion_HQ')
        }
    }
    return (Join-Path $RepoRoot '.agents\artifacts\accretion_hq_staging')
}

$HqRoot = Resolve-AccretionHqRoot -ExplicitRoot $TargetRoot
$DirCodebase = Join-Path $HqRoot '01_Codebase'
$DirSpecs = Join-Path $HqRoot '02_Specs_and_Vault'
$DirIngredients = Join-Path $HqRoot '03_Flow_Ingredients'
$DirTargets = Join-Path $HqRoot '04_Flow_Targets'

foreach ($d in @($HqRoot, $DirCodebase, $DirSpecs, $DirIngredients, $DirTargets, $LocalTargetsDir)) {
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}

if (-not $SkipRepomix) {
    Push-Location $RepoRoot
    try {
        & npx --yes repomix --config (Join-Path $RepoRoot 'repomix.config.json') | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "repomix exited with code $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }
}

if (-not (Test-Path $BundlePath)) {
    throw "Missing repomix bundle at $BundlePath"
}

$bundleLen = (Get-Item $BundlePath).Length
if ($bundleLen -ge 2097152) {
    throw "Repomix bundle exceeds 2 MB limit ($bundleLen bytes). Tighten repomix.config.json exclusions."
}

Copy-Item -Path $BundlePath -Destination (Join-Path $DirCodebase 'repomix-accretion-core-and-game.md') -Force

# Mirror root design plan, vault/*.md, and docs/superpowers/specs/*.md
$specSources = @()
foreach ($rootDoc in @('Accretion_2_0_Overhaul_Plan.md', 'docs\walkthrough.md')) {
    $p = Join-Path $RepoRoot $rootDoc
    if (Test-Path $p) {
        $specSources += Get-Item $p
    }
}
$vaultDir = Join-Path $RepoRoot 'vault'
if (Test-Path $vaultDir) {
    $specSources += Get-ChildItem -Path $vaultDir -Filter '*.md' -File
}
$specsDir = Join-Path $RepoRoot 'docs\superpowers\specs'
if (Test-Path $specsDir) {
    $specSources += Get-ChildItem -Path $specsDir -Filter '*.md' -File
}
foreach ($doc in $specSources) {
    Copy-Item -Path $doc.FullName -Destination (Join-Path $DirSpecs $doc.Name) -Force
}

# Stage the 4 Google Flow Ingredient assets
$ingredients = @(
    '.agents\artifacts\beauty_corner\pass2_lookdev_vfx.png',
    '.agents\artifacts\beauty_corner\pass3_hero.png',
    'Game\assets\tier1\terrain\trabecular_iridescent_albedo.png',
    'Game\assets\tier1\entities\crystal_shards.png'
)
foreach ($rel in $ingredients) {
    $src = Join-Path $RepoRoot $rel
    if (-not (Test-Path $src)) {
        throw "Missing Flow Ingredient source: $rel"
    }
    Copy-Item -Path $src -Destination (Join-Path $DirIngredients (Split-Path $src -Leaf)) -Force
}

# Pull any flow_*.png targets back into .agents/artifacts/area1_targets/
$flowTargets = Get-ChildItem -Path $DirTargets -Filter 'flow_*.png' -File -ErrorAction SilentlyContinue
$targetCount = 0
foreach ($ft in $flowTargets) {
    Copy-Item -Path $ft.FullName -Destination (Join-Path $LocalTargetsDir $ft.Name) -Force
    $targetCount++
}

$mb = [math]::Round($bundleLen / 1MB, 2)
Write-Host "Accretion_HQ synced -> $HqRoot (bundle=${mb} MB, specs=$($specSources.Count), ingredients=$($ingredients.Count))"
if ($targetCount -eq 0) {
    Write-Host "0 Flow target(s) synced (fallback active)"
}
else {
    Write-Host "$targetCount Flow target(s) synced -> $LocalTargetsDir"
}
