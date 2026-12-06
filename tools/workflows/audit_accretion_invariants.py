"""Accretion 4-phase determinism, zero-allocation, boundary, and 4-gate invariant workflow."""

CORE_HOT_PATHS = [
    "Game/Accretion.Core/Physics/GravityWorld.cs",
    "Game/Accretion.Core/Rpg/Arena.cs",
    "Game/Accretion.Core/Rpg/RivalBrain.cs",
    "Game/Accretion.Core/Rpg/Singularity.cs",
    "Game/Accretion.Core/Sim/SimHost.cs",
    "Game/Accretion.Core/World/TierSpawner.cs",
    "Game/src/GameRoot.cs",
    "Game/src/ArenaView.cs",
    "Game/src/MultiMeshBridge.cs",
    "Game/src/HudOverlay.cs",
]

DISCOVER_SCHEMA = {
    "type": "object",
    "required": ["dirty_tracked", "files"],
    "properties": {
        "dirty_tracked": {"type": "boolean"},
        "files": {"type": "array", "items": {"type": "string"}},
    },
}

AUDIT_SCHEMA = {
    "type": "object",
    "required": ["file", "clean", "findings"],
    "properties": {
        "file": {"type": "string"},
        "clean": {"type": "boolean"},
        "findings": {
            "type": "array",
            "items": {
                "type": "object",
                "required": ["severity", "category", "line", "issue", "suggested_fix"],
                "properties": {
                    "severity": {"type": "string", "enum": ["High", "Medium", "Low"]},
                    "category": {"type": "string", "enum": ["Allocation", "Determinism", "Boundary"]},
                    "line": {"type": "integer"},
                    "issue": {"type": "string"},
                    "suggested_fix": {"type": "string"},
                },
            },
        },
    },
}

FIX_SCHEMA = {
    "type": "object",
    "required": [
        "file",
        "branch_name",
        "diff_summary",
        "tests_added",
        "gate_1_build",
        "gate_2_debug_test",
        "gate_3_release_test",
        "gate_4_smoke",
        "errors",
    ],
    "properties": {
        "file": {"type": "string"},
        "branch_name": {"type": "string"},
        "diff_summary": {"type": "string"},
        "tests_added": {"type": "array", "items": {"type": "string"}},
        "gate_1_build": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_2_debug_test": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_3_release_test": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_4_smoke": {"type": "string", "enum": ["PASS", "FAIL"]},
        "errors": {"type": "string"},
    },
}

GATE_SCHEMA = {
    "type": "object",
    "required": ["gate_1_build", "gate_2_debug_test", "gate_3_release_test", "gate_4_smoke", "summary"],
    "properties": {
        "gate_1_build": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_2_debug_test": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_3_release_test": {"type": "string", "enum": ["PASS", "FAIL"]},
        "gate_4_smoke": {"type": "string", "enum": ["PASS", "FAIL"]},
        "summary": {"type": "string"},
    },
}


phase("Discover")
discovery = await agent(
    "Inspect git state in the workspace:\n"
    "1. Run `git status --porcelain` and check if any tracked file has uncommitted edits (`dirty_tracked = true` if so).\n"
    "2. Run `git diff --name-only main` filtered to `.cs` files under `Game/Accretion.Core/` and `Game/src/`.\n"
    f"3. If no `.cs` files differ from `main`, return this fallback list: {CORE_HOT_PATHS}.\n"
    "Return JSON `{dirty_tracked, files}`.",
    schema=DISCOVER_SCHEMA,
    role="Discover changed C# files",
    type_name="research",
    model="flash",
)
files = discovery.get("files") or CORE_HOT_PATHS
dirty_tracked = bool(discovery.get("dirty_tracked", False))
log(f"Discovered {len(files)} file(s); dirty_tracked={dirty_tracked}")


phase("Parallel Audit")
audits = await parallel(
    files,
    lambda f: agent(
        f"Read `{f}` and audit ONLY these Accretion invariants:\n"
        "1. Zero-allocation hot paths (`GravityWorld.Step`, `IntegrateRange`, `ResolveHorizons`, `SimHost.Step`, `RivalBrain`, `Arena`, `_Process`, `_PhysicsProcess`, `_Draw`): flag LINQ, capturing closures, boxing, params arrays, or unguarded per-frame string formatting.\n"
        "2. Determinism & safety: flag `System.Random`, `DateTime`/`Stopwatch` branching, `Guid.NewGuid()`, unordered `Dictionary`/`HashSet` iteration, broken ascending `BodyIndex` consumption order, `IntegratorMode` parity drift, or missing `IsFinite` guards on `Packets.cs` inputs.\n"
        "3. Architecture boundary: flag any `using Godot;` inside `Game/Accretion.Core/` or missing `.gdignore` in `Accretion.Core/` / `Accretion.Tests/`.\n"
        "Return structured JSON `{file, clean, findings}`.",
        schema=AUDIT_SCHEMA,
        role=f"Audit {f}",
        type_name="research",
        model="flash",
    ),
)
for a in audits:
    verdict = "CLEAN" if a["clean"] else f"{len(a['findings'])} finding(s)"
    log(f"AUDIT {a['file']}: {verdict}")

flagged = [
    a for a in audits
    if any(item["severity"] in ("High", "Medium") for item in a["findings"])
]


phase("Isolated Worktree Fixes")
fix_results = []
try:
    _wf_args = args
except NameError:
    _wf_args = None
audit_only = bool((_wf_args or {}).get("audit_only", False))
if not flagged:
    log("No High/Medium findings; skipping isolated worktree fixes.")
elif dirty_tracked or audit_only:
    log(
        "WARNING: Dirty tracked files detected (or audit_only=true); commit changes first before spawning "
        "workspace='branch' Fixers. Skipping Phase 3 edits."
    )
else:
    fix_results = await parallel(
        flagged,
        lambda item: agent(
            f"Fix ONLY the reported High/Medium findings in `{item['file']}` inside this isolated branch worktree:\n"
            f"Findings: {item['findings']}\n"
            "Requirements:\n"
            "1. Patch only the flagged issues without unrelated refactors.\n"
            "2. Add or tighten a targeted xUnit regression test in `Game/Accretion.Tests/`.\n"
            "3. Run all 4 gates sequentially from workspace root:\n"
            "   - `dotnet build Game/Accretion.sln --nologo -v q` (0 warnings, 0 errors)\n"
            "   - `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m`\n"
            "   - `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m`\n"
            "   - `C:/Godot/godot_console.exe --path Game --headless -- --smoke` (must output `SMOKE OK`)\n"
            "4. Do NOT merge into `main`. Return `{file, branch_name, diff_summary, tests_added, gate_1_build, gate_2_debug_test, gate_3_release_test, gate_4_smoke, errors}`.",
            schema=FIX_SCHEMA,
            role=f"Fix {item['file']}",
            type_name="self",
            workspace="branch",
            model="pro",
        ),
    )
    for r in fix_results:
        log(f"FIX {r['file']} [{r['branch_name']}]: G1={r['gate_1_build']} G2={r['gate_2_debug_test']} G3={r['gate_3_release_test']} G4={r['gate_4_smoke']}")


phase("Final Gate")
if not fix_results:
    gate = await agent(
        "Run Accretion's mandatory 4-step verification gate sequentially from the workspace root:\n"
        "1. `dotnet build Game/Accretion.sln --nologo -v q`\n"
        "2. `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m`\n"
        "3. `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m`\n"
        "4. `C:/Godot/godot_console.exe --path Game --headless -- --smoke`\n"
        "Return exact PASS/FAIL status for each gate and test counts in `summary`.",
        schema=GATE_SCHEMA,
        role="Final 4-Gate Verification",
        type_name="verification-auditor",
        workspace="inherit",
        model="flash",
    )
    log(f"FINAL GATE: {gate}")
