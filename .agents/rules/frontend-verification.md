---
trigger: glob
description: "Enforces UI/HUD presentation verification, Godot MCP live runtime inspection, screenshot capture (--capture-docs), and Browser Subagent DOM/visual verification whenever UI components, overlays, shaders, or web surfaces are modified."
globs: "Game/src/*Overlay*.cs, Game/src/*Visual*.cs, Game/src/ArenaView.cs, Game/src/MultiMeshBridge.cs, Game/scenes/*.tscn, Game/shaders/*.gdshader, *.html, *.css"
---

# Frontend, Godot Presentation & Browser Verification Protocol

## 1. Godot 4 UI, Overlay & Shader Verification
Whenever `Game/src/` overlays, visuals, `Game/scenes/*.tscn`, or `Game/shaders/*.gdshader` are modified:
1. **Compile First**: Run `dotnet build Game/Accretion.sln --nologo -v q` before launching Godot so updated C# assemblies are loaded.
2. **Runtime Log Inspection**: Use `godot` MCP (`run_project`, `get_debug_output`, `stop_project`) or `C:\Godot\godot_console.exe --path Game --headless -- --smoke` to verify zero shader compilation warnings, null node references, or runtime exceptions.
3. **Visual Capture & Parity Check**:
   - Verify `Control.LayoutPreset` responsive anchoring for both `1920x1080` and `1280x800` (Steam Deck) and confirm keyboard/mouse + gamepad input parity.
   - Preserve explicit shader `RenderPriority` ordering (`depth_grid: -2`, `matter_disc: -1`, `gravitational_lensing: 1`, `accretion_disk: 2`).
   - Run `C:\Godot\godot_console.exe --path Game -- --capture-docs` (non-headless) when HUD/visuals change and inspect the rendered PNGs in `vault/Onboarding/assets/screenshots/`.

## 2. Browser Subagent Verification Protocol (Web / HTML Surfaces)
Whenever web UI components, HTML/CSS files, interactive documentation previews, or HTTP endpoints are created or modified:
1. **DOM Inspection**: Launch the browser subagent against the local surface and inspect DOM structure, layout bounds, and console/network logs for zero uncaught errors.
2. **Visual Screenshot Capture**: Capture desktop and narrow/mobile viewport screenshots to confirm there is no clipping, overflow, or broken styling.
3. **Step-by-Step Browser Recording**: Record interactive navigation/state transitions end-to-end and embed screenshots/recordings into the final **Walkthrough Artifact**.
