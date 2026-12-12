<#
.SYNOPSIS
  Build the Beauty Corner sandbox and run every automated playtest / capture mode.

.DESCRIPTION
  Gate 1  dotnet build Game/BeautyCorner.sln (0 warnings expected)
  Gate 2  Godot headless --import (refreshes .godot/ cache; required on a fresh clone)
  Gate 3  Scripted visual captures: --capture-pass1, --capture-pass2, --capture-pass3, --capture-interactive
  Gate 4  Input-driven playtest: --playtest (13 scenarios, exit code 1 on any failed assertion)

  Captures and reports land in .agents/artifacts/beauty_corner/ (playtest output in playtest/).
  Gates 3-4 need a real GPU window (Vulkan); they cannot run with --headless.

.PARAMETER Godot
  Path to the Godot 4.7 .NET console executable.

.PARAMETER SkipCaptures
  Skip Gate 3 and only run the input playtest.
#>
param(
    [string]$Godot = "C:\Godot\godot_console.exe",
    [switch]$SkipCaptures
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$game = Join-Path $root "Game"
$failed = $false

function Invoke-Gate([string]$name, [scriptblock]$body) {
    Write-Host "`n=== $name ===" -ForegroundColor Cyan
    & $body
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED: $name (exit $LASTEXITCODE)" -ForegroundColor Red
        $script:failed = $true
    }
}

Invoke-Gate "Gate 1: dotnet build" { dotnet build (Join-Path $game "BeautyCorner.sln") --nologo -v q }
if ($failed) { exit 1 }

Invoke-Gate "Gate 2: Godot import" { & $Godot --path $game --headless --import 2>&1 | Out-Null }

if (-not $SkipCaptures) {
    foreach ($mode in "pass1", "pass2", "pass3", "interactive") {
        Invoke-Gate "Gate 3: --capture-$mode" {
            & $Godot --path $game res://scenes/BeautyCorner.tscn -- "--capture-$mode" 2>&1 |
                Select-String "\[BeautyCorner\]|ERROR" | ForEach-Object { $_.Line }
        }
    }
}

Invoke-Gate "Gate 4: --playtest" {
    & $Godot --path $game res://scenes/BeautyCorner.tscn -- --playtest 2>&1 |
        Select-String "\[Playtest\]|ERROR" | ForEach-Object { $_.Line }
}

if ($failed) { Write-Host "`nPLAYTEST GATES FAILED" -ForegroundColor Red; exit 1 }
Write-Host "`nALL PLAYTEST GATES PASSED" -ForegroundColor Green
