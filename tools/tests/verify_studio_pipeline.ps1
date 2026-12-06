param(
    [ValidateSet('Rules', 'Sync', 'Workflow', 'All')]
    [string]$Check = 'All'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) {
        throw "ASSERTION FAILED: $Message"
    }
}

function Test-RuleHygiene {
    $retiredPattern = '\b(Gemini 4 Argon|Orchestrator \(Argon\)|Gemini 3\.8 Flash|Claude 4\.6|GPT-OSS-120B|Gemini 3\.1)\b'
    foreach ($rel in @('AGENTS.md', 'GEMINI.md', 'GUARDRAILS.md')) {
        $path = Join-Path $RepoRoot $rel
        Assert-True (Test-Path $path) "Missing rule file: $rel"
        $bytes = [System.IO.File]::ReadAllBytes($path)
        Assert-True ($bytes.Length -lt 24000) "$rel exceeds 24,000 bytes ($($bytes.Length))"
        $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
        Assert-True (-not $hasBom) "$rel contains UTF-8 BOM"
        $text = [System.Text.Encoding]::UTF8.GetString($bytes)
        $m = [regex]::Match($text, $retiredPattern)
        Assert-True (-not $m.Success) "$rel contains retired model reference: '$($m.Value)'"
    }
    $guardrailsText = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'GUARDRAILS.md'))
    $agentsText = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'AGENTS.md'))
    Assert-True (($guardrailsText -match 'forward_plus') -or ($agentsText -match 'forward_plus')) "AGENTS.md / GUARDRAILS.md must reference forward_plus matching Game/project.godot"
    Write-Host "RULES OK"
}

function Test-SyncAccretionHq {
    $configPath = Join-Path $RepoRoot 'repomix.config.json'
    $syncScript = Join-Path $RepoRoot 'tools\sync_accretion_hq.ps1'
    Assert-True (Test-Path $configPath) "Missing repomix.config.json"
    Assert-True (Test-Path $syncScript) "Missing tools/sync_accretion_hq.ps1"

    $prevHqEnv = $env:ACCRETION_HQ_DIR
    $tempHq = Join-Path $env:TEMP ("accretion_hq_test_" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    try {
        $env:ACCRETION_HQ_DIR = $tempHq
        $syncOut1 = (& powershell -ExecutionPolicy Bypass -File $syncScript 2>&1 | Out-String)
        Assert-True ($LASTEXITCODE -eq 0) "sync_accretion_hq.ps1 failed with exit code $LASTEXITCODE"
        Assert-True ($syncOut1 -match [regex]::Escape($tempHq)) "sync_accretion_hq.ps1 did not resolve via ACCRETION_HQ_DIR ($tempHq)"
        Assert-True ($syncOut1 -match '0 Flow target\(s\) synced \(fallback active\)') "sync_accretion_hq.ps1 missing empty Flow target fallback message"

        $bundlePath = Join-Path $tempHq '01_Codebase\repomix-accretion-core-and-game.md'
        Assert-True (Test-Path $bundlePath) "Missing synced repomix bundle at $bundlePath"
        $bundleLen = (Get-Item $bundlePath).Length
        Assert-True ($bundleLen -gt 51200) "Repomix bundle suspiciously small ($bundleLen bytes)"
        Assert-True ($bundleLen -lt 2097152) "Repomix bundle exceeds 2 MB ($bundleLen bytes)"
        $bundleText = [System.IO.File]::ReadAllText($bundlePath)
        Assert-True ($bundleText -match 'SimHost\.cs') "Repomix bundle missing SimHost.cs"
        Assert-True ($bundleText -match 'BeautyArpgHud\.cs') "Repomix bundle missing BeautyArpgHud.cs"
        Assert-True (-not ($bundleText -match '(?m)^## File: .+\.(png|uid)\b')) "Repomix bundle leaked .png or .uid files"

        $ingDir = Join-Path $tempHq '03_Flow_Ingredients'
        foreach ($img in @('pass2_lookdev_vfx.png', 'pass3_hero.png', 'trabecular_iridescent_albedo.png', 'crystal_shards.png')) {
            Assert-True (Test-Path (Join-Path $ingDir $img)) "Missing Flow ingredient: $img"
        }

        $targetsLocal = Join-Path $RepoRoot '.agents\artifacts\area1_targets'
        Assert-True (Test-Path $targetsLocal) "Missing local .agents/artifacts/area1_targets/"

        $hqTargetsDir = Join-Path $tempHq '04_Flow_Targets'
        $dummyTarget = Join-Path $hqTargetsDir 'flow_pipeline_verify_dummy.png'
        [System.IO.File]::WriteAllBytes($dummyTarget, [byte[]](0x89, 0x50, 0x4E, 0x47))
        $syncOut2 = (& powershell -ExecutionPolicy Bypass -File $syncScript -TargetRoot $tempHq -SkipRepomix 2>&1 | Out-String)
        Assert-True ($LASTEXITCODE -eq 0) "sync_accretion_hq.ps1 -SkipRepomix failed"
        Assert-True ($syncOut2 -match '1 Flow target\(s\) synced') "sync_accretion_hq.ps1 did not report synced Flow target"
        $localCopied = Join-Path $targetsLocal 'flow_pipeline_verify_dummy.png'
        Assert-True (Test-Path $localCopied) "Flow target did not sync back to .agents/artifacts/area1_targets/"
        Remove-Item $localCopied -Force
        Write-Host "SYNC OK (bundle=$bundleLen bytes)"
    }
    finally {
        if ($null -eq $prevHqEnv) { Remove-Item Env:ACCRETION_HQ_DIR -ErrorAction SilentlyContinue }
        else { $env:ACCRETION_HQ_DIR = $prevHqEnv }
        if (Test-Path $tempHq) { Remove-Item $tempHq -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

function Test-WorkflowSyntax {
    $pyTest = Join-Path $RepoRoot 'tools\tests\test_workflow_syntax.py'
    Assert-True (Test-Path $pyTest) "Missing tools/tests/test_workflow_syntax.py"
    & python $pyTest
    Assert-True ($LASTEXITCODE -eq 0) "test_workflow_syntax.py failed with exit code $LASTEXITCODE"
}

if ($Check -eq 'Rules' -or $Check -eq 'All') { Test-RuleHygiene }
if ($Check -eq 'Sync' -or $Check -eq 'All') { Test-SyncAccretionHq }
if ($Check -eq 'Workflow' -or $Check -eq 'All') { Test-WorkflowSyntax }
