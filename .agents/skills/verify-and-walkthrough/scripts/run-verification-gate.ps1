param(
    [string]$GodotConsole = "C:\Godot\godot_console.exe"
)

$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\..")).Path
Push-Location $RepoRoot

try {
    Write-Host "=== Gate 1: dotnet build Game/Accretion.sln ===" -ForegroundColor Cyan
    dotnet build Game/Accretion.sln --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Gate 1 failed with exit code $LASTEXITCODE" }

    Write-Host "=== Gate 2: dotnet test (Debug) ===" -ForegroundColor Cyan
    dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --no-build --nologo -v m
    if ($LASTEXITCODE -ne 0) { throw "Gate 2 failed with exit code $LASTEXITCODE" }

    Write-Host "=== Gate 3: dotnet test (Release) ===" -ForegroundColor Cyan
    dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m
    if ($LASTEXITCODE -ne 0) { throw "Gate 3 failed with exit code $LASTEXITCODE" }

    Write-Host "=== Gate 4: Godot Headless --smoke ===" -ForegroundColor Cyan
    if (-not (Test-Path $GodotConsole)) {
        throw "Godot console binary not found at $GodotConsole"
    }
    $smokeOutput = & $GodotConsole --path Game --headless -- --smoke 2>&1 | Out-String
    Write-Host $smokeOutput
    if ($LASTEXITCODE -ne 0 -or $smokeOutput -notmatch "SMOKE OK") {
        throw "Gate 4 failed: expected 'SMOKE OK' with exit code 0"
    }

    Write-Host "ALL 4 GATES PASSED" -ForegroundColor Green
}
finally {
    Pop-Location
}
