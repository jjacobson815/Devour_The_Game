# Walkthrough: Accretion .NET 8 Browser-WASM Simulation Bridge & Asset Sync Pipeline

## Summary
Implemented an isolated .NET 8 single-threaded `browser-wasm` simulation bridge (`Accretion.WebWasm`) wrapping `Accretion.Core`'s authoritative 60 Hz deterministic `SimHost`, a zero-allocation flat typed-array snapshot ABI (`contract.json`), deterministic unit tests (`WebBridgeTests.cs`), and a repeatable publish/sync pipeline (`export-web-demo.ps1`) exporting the trimmed WASM bundle and compressed Tier 1 WebP sprite sheets directly to `C:\Users\User\source\repos\portfolio\public\demos\accretion\`.

## Architectural Decisions & Guardrail Compliance
- **Zero-Workload-Elevation Browser-WASM Publish**: Under .NET SDK `8.0.423` (pinned by `Game/global.json`), `dotnet workload list` showed `wasm-tools` was not installed and `dotnet workload install wasm-tools` requires Windows elevation. Using the SDK-bundled `Microsoft.NET.Sdk.BlazorWebAssembly` with `RunAOTCompilation=false`, `WasmBuildNative=false`, `WasmEnableThreads=false`, `InvariantGlobalization=true`, and `PublishTrimmed=true` (and no Blazor UI packages) publishes a compact pure-.NET interpreter bundle with Webcil `.wasm` assemblies and `dotnet.js` / `blazor.boot.json` without needing COOP/COEP headers or elevated workload installation. (If optional native optimizations are desired later, run `dotnet workload install wasm-tools` from an elevated terminal inside `Game/`.)
- **Godot Isolation Without Touching `Accretion.Game.csproj`**: Added `Game/Accretion.WebWasm/.gdignore` so Godot ignores the folder, left `Game/Accretion.sln` untouched, and added `Game/Directory.Build.props` scoped strictly to `MSBuildProjectName == 'Accretion.Game'` to exclude `Accretion.WebWasm/**` from Godot's wildcard `**/*.cs` glob without editing `Game/Accretion.Game.csproj`.
- **Shared Core Session & Zero-Alloc Snapshot Packer**: Placed the pure-C# session controller (`WebSimSession.cs`) and binary layout constants (`FrameSnapshotLayout.cs`) in `Game/Accretion.Core/Sim/` so both `Accretion.WebWasm/WebSimBridge.cs` (`[JSExport]` facade) and `Accretion.Tests/WebBridgeTests.cs` exercise the exact same code path with zero edits to any existing `.csproj`.
- **Zero Reflection / Trimmer-Safe Metadata JSON**: `GetStaticMetadataJson()` serializes tiers, archetypes, skills, mutations, `CampaignStadium` geometry (bounds, spawn, rift, anchors, bridge splines), and a downsampled `64x64` `ElevationGrid` (`heights` + `chasmMask`) via `StringBuilder` with `CultureInfo.InvariantCulture`, avoiding `System.Text.Json` reflection overhead and trimmer warnings.
- **Deterministic Autopilot & Edge-Latched Input**: Forces `SimHost.Mode = IntegratorMode.Sequential` before spawning arenas; drives player `id = 0` via a deterministic `RivalBrain` when `autopilot` is enabled (including automatic mutation draft picks and clean `PrevButtons` handoff on `SetAutopilot(false)`); rising-edge latches one-shot buttons (`Q/W/E/R`, `1/2/3`, `Lash`) so fast clicks between 60 Hz ticks are never dropped.

## Added Files
- [FrameSnapshotLayout.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/FrameSnapshotLayout.cs) — Word offsets, section strides, capacities, and status flag bitmasks (`TotalWords = 50,360`, `TotalBytes = 201,440`).
- [WebSimSession.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/WebSimSession.cs) — Single-threaded `SimHost` wrapper, `RivalBrain` autopilot, edge-latched input handler, zero-allocation snapshot packer, and static metadata JSON builder.
- [.gdignore](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.WebWasm/.gdignore) — Prevents Godot from importing `Game/Accretion.WebWasm/`.
- [Accretion.WebWasm.csproj](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.WebWasm/Accretion.WebWasm.csproj) — Isolated `net8.0` `browser-wasm` project (`WasmEnableThreads=false`, `InvariantGlobalization=true`, `PublishTrimmed=true`, `RunAOTCompilation=false`).
- [Program.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.WebWasm/Program.cs) — Minimal browser entry point.
- [WebSimBridge.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.WebWasm/WebSimBridge.cs) — `[JSExport]` facade exposing pinned WASM linear memory pointers, `MemoryView` copy helper, match lifecycle, input, stepping, and metadata exports.
- [contract.json](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.WebWasm/contract.json) — Machine-readable ABI specification (copied to `wasm/contract.json`).
- [Directory.Build.props](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Directory.Build.props) — Excludes `Accretion.WebWasm/**` from `Accretion.Game`'s default glob without editing `Accretion.Game.csproj`.
- [WebBridgeTests.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Tests/WebBridgeTests.cs) — 7 deterministic xUnit tests covering ClassicArena, CampaignStadium, autopilot, player takeover + fast-click button latching, bit-identical deterministic replay, zero-allocation steady-state snapshot packing, and `contract.json` parity.
- [export-web-demo.ps1](file:///c:/Users/User/Desktop/Devour_The_Game/Game/scripts/export-web-demo.ps1) — Publishes `Accretion.WebWasm`, cleans & syncs runtime files + `contract.json`, converts Tier 1 sprite sheets to WebP + `sprites-manifest.json`, and reports raw & gzip payload sizes.

## Exported ABI Summary (`Accretion.WebWasm.WebSimBridge`)
- `InitMatch(worldSeed, ruleset, archetype, rivalCount, autopilot)`
- `SetAutopilot(enabled)`
- `SetInput(moveX, moveY, aimX, aimY, buttons)`
- `Step(ticks)` -> returns elapsed sim step time in `ms` (`ticks` clamped `1..4`)
- `WriteFrameSnapshot()` -> packs pre-allocated pinned buffer (0 heap allocations), returns `50360`
- `GetSnapshotBufferPtr()` -> pinned byte pointer inside WASM linear memory (`wordStart = ptr >>> 2`, sliced via `runtime.localHeapViewI32()` & `runtime.localHeapViewF32()`)
- `GetSnapshotBufferWordLength()` -> `50360`
- `GetSnapshotBufferByteLength()` -> `201440`
- `CopyFrameSnapshotTo(destination)` -> optional `[JSMarshalAs<JSType.MemoryView>] Span<int>` copy path
- `GetStaticMetadataJson()` -> one-time JSON metadata (`tiers`, `archetypes`, `skills`, `mutations`, `stadium`, `elevationGrid`)

### Flat Snapshot Buffer Layout (`50,360` 32-bit words / `201,440` bytes)
| Section | Word Offset | Max Count | Stride (words) | Total Words |
| :--- | ---: | ---: | ---: | ---: |
| Header | 0 | 1 | 40 | 40 |
| Attractors | 40 | 8 | 14 | 112 |
| Live Bodies | 152 | 4096 | 12 | 49,152 |
| Walls | 49,304 | 64 | 8 | 512 |
| Zones | 49,816 | 32 | 7 | 224 |
| PhysEvents | 50,040 | 64 | 5 | 320 |

## Synced Bundle Payload (`C:\Users\User\source\repos\portfolio\public\demos\accretion\`)
- **WASM Runtime (`wasm/`)**: 12 files (`contract.json` + `_framework/dotnet.js`, `dotnet.runtime.*.js`, `dotnet.native.*.js`, `dotnet.native.wasm`, `blazor.boot.json`, `Accretion.WebWasm.wasm`, `Accretion.Core.wasm`, trimmed BCL `.wasm` assemblies) — **4.20 MB raw / 1.62 MB gzip**
- **Tier 1 Sprites (`sprites/`)**: 5 files (`amoeba_sheet.webp` 1024x512 4x2, `ciliate_sheet.webp` 1024x512 4x2, `rotifer_sheet.webp` 1024x512 4x2, `crystal_shards.webp` 256x256 1x1, `sprites-manifest.json`) — **0.23 MB raw / 0.23 MB gzip**
- **Combined Total**: 17 files — **4.43 MB raw / 1.85 MB gzip**

## Verbatim Verification Command Outputs

### Gate 1: `dotnet build Game/Accretion.sln --nologo -v q`
```text
Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:06.54
```

### Gate 2: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m`
```text
  Determining projects to restore...
  All projects are up-to-date for restore.
  Accretion.Core -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Core\bin\Debug\net8.0\Accretion.Core.dll
  Accretion.Tests -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Tests\bin\Debug\net8.0\Accretion.Tests.dll
Test run for C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Tests\bin\Debug\net8.0\Accretion.Tests.dll (.NETCoreApp,Version=v8.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:   138, Skipped:     0, Total:   138, Duration: 2 s - Accretion.Tests.dll (net8.0)
```

### Gate 3: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m`
```text
  Determining projects to restore...
  All projects are up-to-date for restore.
  Accretion.Core -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Core\bin\Release\net8.0\Accretion.Core.dll
  Accretion.Tests -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Tests\bin\Release\net8.0\Accretion.Tests.dll
Test run for C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Tests\bin\Release\net8.0\Accretion.Tests.dll (.NETCoreApp,Version=v8.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:   138, Skipped:     0, Total:   138, Duration: 1 s - Accretion.Tests.dll (net8.0)
```

### Gate 4: `C:\Godot\godot_console.exe --path Game --headless -- --smoke`
```text
Godot Engine v4.7.2.stable.mono.official.ed1daf0bf - https://godotengine.org

[2026-12-07 18:40:11.661] [INFO] [CrashLogger] Logging unhandled exceptions to C:/Users/User/AppData/Roaming/Godot/app_userdata/Accretion/logs/errors.log
SMOKE OK ticks=600 tier=1 mass=-13.840 level=1 consumed=415
```

### Gate 5: `powershell -ExecutionPolicy Bypass -File Game/scripts/export-web-demo.ps1`
```text
[1/4] Publishing Accretion.WebWasm (Release, browser-wasm)...
  Determining projects to restore...
  Restored C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Core\Accretion.Core.csproj (in 57 ms).
  1 of 2 projects are up-to-date for restore.
  Accretion.Core -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.Core\bin\Release\net8.0\Accretion.Core.dll
  Accretion.WebWasm -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.WebWasm\bin\Release\net8.0\Accretion.WebWasm.dll
  Accretion.WebWasm (Blazor output) -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.WebWasm\bin\Release\net8.0\wwwroot
  Optimizing assemblies for size may change the behavior of the app. Be sure to test after publishing. See: https://aka.ms/dotnet-illink
  Optimizing assemblies for size. This process might take a while.
  Publishing without optimizations. Although it's optional for Blazor, we strongly recommend using `wasm-tools` workload! You can install it by running `dotnet workload install wasm-tools` from the command line.
  Accretion.WebWasm -> C:\Users\User\Desktop\Devour_The_Game\Game\Accretion.WebWasm\bin\Release\net8.0\publish\
[2/4] Syncing WASM runtime bundle -> C:\Users\User\source\repos\portfolio\public\demos\accretion\wasm
[3/4] Converting Tier 1 sprite sheets -> C:\Users\User\source\repos\portfolio\public\demos\accretion\sprites
[4/4] Computing payload sizes...

=== Accretion Web-WASM Export Summary ===
Target Root : C:\Users\User\source\repos\portfolio\public\demos\accretion
WASM Files  : 12 files | Raw: 4.20 MB | Gzip: 1.62 MB
Sprites     : 5 files | Raw: 0.23 MB | Gzip: 0.23 MB
TOTAL       : 17 files | Raw: 4.43 MB | Gzip: 1.85 MB
=========================================
```

### Live Node ESM Runtime Smoke Test (Published Bundle)
```text
WASM_CLASSIC_OK {
  tick: 60, tier: 1, ruleset: 0, extX: 1200, extY: 1200,
  attractors: 4, bodies: 2445, events: 64,
  playerPosX: 511.13, playerPosY: 151.12,
  tiers: 5, mutations: 16, stepMs60Ticks: 250.54
}
WASM_CAMPAIGN_OK {
  tick: 4, ruleset: 1, stage: 0, anchors: 3,
  extX: 600, extY: 320, walls: 8, bodies: 258,
  bridges: 5, elevCols: 64
}
```
