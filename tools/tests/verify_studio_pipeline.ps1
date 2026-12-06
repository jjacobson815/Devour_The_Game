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

if ($Check -eq 'Rules' -or $Check -eq 'All') { Test-RuleHygiene }
if ($Check -eq 'Sync' -or $Check -eq 'All') { throw "Sync check not yet implemented" }
if ($Check -eq 'Workflow' -or $Check -eq 'All') { throw "Workflow check not yet implemented" }
