using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Accretion.Game;

/// <summary>
/// Automated input-driven playtest for the Beauty Corner sandbox (launch with <c>-- --playtest</c>).
/// Unlike the <c>--capture-*</c> modes (which call controller methods directly with a frozen timeline),
/// this driver runs the real interactive loop and feeds genuine <see cref="InputEvent"/>s through
/// <see cref="Input.ParseInputEvent"/>, so keyboard/mouse routing, <c>_UnhandledInput</c>, cooldowns,
/// mana, targeting, kills/respawns, camera zoom and debug toggles are all exercised end to end.
///
/// Output: <c>.agents/artifacts/beauty_corner/playtest/</c> — one PNG per scenario plus
/// <c>playtest_report.md</c> / <c>playtest_report.json</c> with per-scenario assertions and frame timing.
/// Exit code: 0 when every assertion passes, 1 otherwise.
///
/// Test-only code: allocations here are acceptable (never instantiated in normal play).
/// The OS cursor is never moved: the virtual cursor is pushed via
/// <see cref="BeautyCornerController.PlaytestCursorOverride"/> and matching mouse events.
/// </summary>
public partial class BeautyPlaytestDriver : Node
{
    public BeautyCornerController? Controller { get; set; }

    private sealed class Check
    {
        public string Name = "";
        public bool Passed;
        public string Detail = "";
    }

    private sealed class ScenarioResult
    {
        public string Id = "";
        public string Title = "";
        public string Screenshot = "";
        public readonly List<Check> Checks = new();
        public readonly List<double> FrameMs = new();
        public string State = "";
    }

    private readonly List<ScenarioResult> _results = new();
    private readonly HashSet<Key> _heldKeys = new();
    private ScenarioResult? _current;
    private string _outDir = "";
    private Vector2 _virtualCursor;
    private int _kills;
    private int _respawns;
    private readonly bool[] _wasAlive = new bool[BeautyMicrobeRig.TotalMicrobeCount];

    // Damage-number layout monitor (F-07): sampled every frame, reset per scenario.
    private int _popupMaxOnScreen;
    private int _popupOverlapFrames;
    private int _popupBarOverlapFrames;
    private string _popupOverlapExample = "";

    public static bool IsRequested()
    {
        foreach (string a in OS.GetCmdlineUserArgs()) if (a == "--playtest") return true;
        foreach (string a in OS.GetCmdlineArgs()) if (a == "--playtest") return true;
        return false;
    }

    public override void _Ready()
    {
        _outDir = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".agents", "artifacts", "beauty_corner", "playtest"));
        Directory.CreateDirectory(_outDir);
        _ = RunAsync();
    }

    // ------------------------------------------------------------------ harness plumbing

    private BeautyCornerController C => Controller!;

    private Vector2 ViewportSize => GetViewport().GetVisibleRect().Size;

    /// <summary>Viewport (visible-rect) coordinates → window pixels, the space ParseInputEvent expects.</summary>
    private Vector2 ToWindow(Vector2 viewportPos) => GetViewport().GetFinalTransform() * viewportPos;

    private void SetCursor(Vector2 viewportPos)
    {
        _virtualCursor = viewportPos;
        C.PlaytestCursorOverride = viewportPos;
        var ev = new InputEventMouseMotion { Position = ToWindow(viewportPos), GlobalPosition = ToWindow(viewportPos) };
        Input.ParseInputEvent(ev);
    }

    private void SendMouseButton(Godot.MouseButton button, bool pressed)
    {
        var ev = new InputEventMouseButton
        {
            ButtonIndex = button,
            Pressed = pressed,
            Position = ToWindow(_virtualCursor),
            GlobalPosition = ToWindow(_virtualCursor),
            ButtonMask = pressed && button == Godot.MouseButton.Left ? MouseButtonMask.Left
                : pressed && button == Godot.MouseButton.Right ? MouseButtonMask.Right : 0,
        };
        Input.ParseInputEvent(ev);
    }

    private void KeyEvent(Key key, bool pressed, bool echo = false)
    {
        var ev = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, Echo = echo };
        Input.ParseInputEvent(ev);
    }

    private async Task TapKey(Key key)
    {
        KeyEvent(key, true);
        await Frames(2);
        KeyEvent(key, false);
        await Frames(1);
    }

    private async Task HoldKeys(float seconds, params Key[] keys)
    {
        foreach (Key k in keys) { _heldKeys.Add(k); KeyEvent(k, true); }
        await Seconds(seconds);
        foreach (Key k in keys) { _heldKeys.Remove(k); KeyEvent(k, false); }
        await Frames(1);
    }

    private async Task Click(Godot.MouseButton button)
    {
        SendMouseButton(button, true);
        await Frames(2);
        SendMouseButton(button, false);
        await Frames(1);
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await OneFrame();
    }

    private async Task Seconds(float s)
    {
        double t = 0;
        while (t < s) t += await OneFrame();
    }

    private async Task<double> OneFrame()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        double dt = GetProcessDeltaTime();
        _current?.FrameMs.Add(dt * 1000.0);
        // Re-assert held keys as echo events so a focus-out key release cannot silently cancel a hold.
        foreach (Key k in _heldKeys) KeyEvent(k, true, echo: true);
        TrackKillsAndRespawns();
        MonitorPopupLayout();
        return dt;
    }

    private void TrackKillsAndRespawns()
    {
        var m = C.Microbes;
        if (m == null) return;
        for (int i = 0; i < m.MicrobeCount; i++)
        {
            bool alive = m.IsMicrobeAlive(i);
            if (_wasAlive[i] && !alive) _kills++;
            if (!_wasAlive[i] && alive) _respawns++;
            _wasAlive[i] = alive;
        }
    }

    private void MonitorPopupLayout()
    {
        var fb = C.CombatFeedback;
        if (fb == null || !C.IsInteractivePlay) return;
        int n = fb.CombatTextPoolCount;
        var rects = new Rect2[n];
        var texts = new string[n];
        var vis = new bool[n];
        int onScreen = 0;
        for (int i = 0; i < n; i++)
        {
            if (fb.TryGetPopupDebug(i, out texts[i], out Rect2 r, out float a) && a > 0.25f)
            {
                rects[i] = r.Grow(-5.0f); // strip layout padding + 1 px tolerance → glyph bounds
                vis[i] = true;
                onScreen++;
            }
        }
        _popupMaxOnScreen = Math.Max(_popupMaxOnScreen, onScreen);
        bool overlap = false, barOverlap = false;
        for (int i = 0; i < n; i++)
        {
            if (!vis[i]) continue;
            for (int j = i + 1; j < n; j++)
                if (vis[j] && rects[i].Intersects(rects[j]))
                {
                    overlap = true;
                    if (_popupOverlapExample.Length == 0) _popupOverlapExample = $"'{texts[i]}' vs '{texts[j]}'";
                }
            for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
                if (fb.TryGetBarRect(m, out Rect2 bar) && rects[i].Intersects(bar.Grow(-1.0f)))
                {
                    barOverlap = true;
                    if (_popupOverlapExample.Length == 0) _popupOverlapExample = $"'{texts[i]}' over HP bar {m}";
                }
        }
        if (overlap) _popupOverlapFrames++;
        if (barOverlap) _popupBarOverlapFrames++;
    }

    private void ResetPopupMonitor()
    {
        _popupMaxOnScreen = 0; _popupOverlapFrames = 0; _popupBarOverlapFrames = 0; _popupOverlapExample = "";
    }

    private void ExpectCleanPopupLayout(int minSimultaneous)
    {
        Expect("several damage numbers on screen at once", _popupMaxOnScreen >= minSimultaneous, $"max simultaneous={_popupMaxOnScreen} (need ≥{minSimultaneous})");
        Expect("damage numbers never overlap each other", _popupOverlapFrames == 0, $"overlap frames={_popupOverlapFrames} {_popupOverlapExample}");
        Expect("damage numbers never cover an HP bar", _popupBarOverlapFrames == 0, $"bar-overlap frames={_popupBarOverlapFrames} {_popupOverlapExample}");
    }

    private void Begin(string id, string title)
    {
        ResetPopupMonitor();
        _current = new ScenarioResult { Id = id, Title = title };
        _results.Add(_current);
        GD.Print($"[Playtest] >>> {id}: {title}");
    }

    private void Expect(string name, bool ok, string detail)
    {
        _current!.Checks.Add(new Check { Name = name, Passed = ok, Detail = detail });
        GD.Print($"[Playtest]     {(ok ? "PASS" : "FAIL")} {name} — {detail}");
    }

    private async Task Shot(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image img = GetViewport().GetTexture().GetImage();
        string path = Path.Combine(_outDir, file);
        Error err = img.SavePng(path);
        for (int attempt = 1; err != Error.Ok && attempt <= 3; attempt++)
        {
            // Transient Windows file locks (indexer/AV/preview) can reject a write; retry before failing.
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            err = img.SavePng(path);
        }
        if (err != Error.Ok) Expect($"screenshot {file} saved", false, $"SavePng error {err}");
        _current!.Screenshot = file;
        _current.State = StateLine();
        GD.Print($"[Playtest]     shot {file} ({img.GetWidth()}x{img.GetHeight()})");
    }

    private string StateLine()
    {
        Vector3 v = C.VortexPosition;
        return $"vortex=({v.X:0.00},{v.Y:0.00}) hp={C.PlayerHp:0.00} mana={C.PlayerMana:0.00} hovered={C.HoveredMicrobe} locked={C.LockedMicrobe} " +
               $"zoom={C.ZoomOffset:0.00} clay={C.IsClayMode} interactive={C.IsInteractivePlay} kills={_kills} respawns={_respawns} " +
               $"cd=[{C.GetAbilityCooldown(0):0.0},{C.GetAbilityCooldown(1):0.0},{C.GetAbilityCooldown(2):0.0},{C.GetAbilityCooldown(3):0.0},{C.GetAbilityCooldown(4):0.0}]";
    }

    /// <summary>Screen position (viewport coords) of an alive microbe well inside the frame and away from the HUD, or -1.</summary>
    private int PickOnScreenMicrobe(out Vector2 screen, int exclude = -1)
    {
        screen = Vector2.Zero;
        var m = C.Microbes; var cam = C.Camera;
        if (m == null || cam == null) return -1;
        Vector2 size = ViewportSize;
        int best = -1; float bestScore = float.MaxValue;
        for (int i = 0; i < m.MicrobeCount; i++)
        {
            if (i == exclude || !m.IsMicrobeAlive(i)) continue;
            Vector3 a = m.GetMicrobeAnchor(i);
            if (cam.IsPositionBehind(a)) continue;
            Vector2 sp = cam.UnprojectPosition(a);
            if (sp.X < size.X * 0.08f || sp.X > size.X * 0.85f || sp.Y < size.Y * 0.12f || sp.Y > size.Y * 0.80f) continue;
            float score = sp.DistanceTo(size * 0.5f);
            if (score < bestScore) { bestScore = score; best = i; screen = sp; }
        }
        return best;
    }

    /// <summary>Find an empty arena point (no microbe within hover radius, not on the HUD).</summary>
    private Vector2 FindEmptyArenaPoint(Vector2 preferred)
    {
        var m = C.Microbes; var cam = C.Camera;
        Vector2 size = ViewportSize;
        for (int ring = 0; ring < 12; ring++)
        {
            for (int k = 0; k < 8; k++)
            {
                float ang = k * Mathf.Tau / 8.0f;
                Vector2 p = preferred + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * ring * 40.0f;
                if (p.X < size.X * 0.1f || p.X > size.X * 0.85f || p.Y < size.Y * 0.15f || p.Y > size.Y * 0.78f) continue;
                bool clear = true;
                if (m != null && cam != null)
                {
                    for (int i = 0; i < m.MicrobeCount && clear; i++)
                    {
                        if (!m.IsMicrobeAlive(i)) continue;
                        if (cam.UnprojectPosition(m.GetMicrobeAnchor(i)).DistanceTo(p) < 90.0f) clear = false;
                    }
                }
                if (clear) return p;
            }
        }
        return preferred;
    }

    private Vector2 FindHotbarSlotCenter(int slot)
    {
        var hud = C.ArpgHud;
        if (hud == null) return new Vector2(-1, -1);
        Vector2 size = ViewportSize;
        Vector2 sum = Vector2.Zero; int n = 0;
        for (float y = size.Y * 0.6f; y < size.Y; y += 3.0f)
            for (float x = 0; x < size.X * 0.5f; x += 3.0f)
                if (hud.HitTestHotbarSlot(new Vector2(x, y)) == slot) { sum += new Vector2(x, y); n++; }
        return n > 0 ? sum / n : new Vector2(-1, -1);
    }

    private async Task WaitAllCooldowns(float maxSeconds = 9.0f)
    {
        double t = 0;
        while (t < maxSeconds)
        {
            bool ready = true;
            for (int i = 0; i < 5; i++) if (C.GetAbilityCooldown(i) > 0.0f) ready = false;
            if (ready && C.PlayerMana > 0.85f) return;
            t += await OneFrame();
        }
    }

    // ------------------------------------------------------------------ scenarios

    private async Task RunAsync()
    {
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        await Frames(10);
        for (int i = 0; i < _wasAlive.Length; i++) _wasAlive[i] = C.Microbes?.IsMicrobeAlive(i) ?? false;
        SetCursor(ViewportSize * 0.5f);

        try
        {
            await ScenarioBoot();
            await ScenarioKeyboardMove();
            await ScenarioLmbDragMove();
            await ScenarioHoverTarget();
            await ScenarioClickAttack();
            await ScenarioCastAllHotkeys();
            await ScenarioManaStarvation();
            await ScenarioHotbarClickAndRmb();
            await ScenarioSustainedCombat();
            await ScenarioZoom();
            await ScenarioBoundaryClamp();
            await ScenarioDebugToggles();
            await ScenarioShowcaseToggle();
            await ScenarioOcclusionXray();
            await ScenarioSurvival();
        }
        catch (Exception ex)
        {
            Begin("exception", "Unhandled exception during playtest");
            Expect("no exception", false, ex.ToString());
        }

        WriteReports(out int passed, out int failed);
        GD.Print($"[Playtest] RESULT {(failed == 0 ? "PASS" : "FAIL")} passed={passed} failed={failed} report={Path.Combine(_outDir, "playtest_report.md")}");
        C.PlaytestCursorOverride = null;
        GetTree().Quit(failed == 0 ? 0 : 1);
    }

    private async Task ScenarioBoot()
    {
        Begin("01_boot", "Boot into interactive play, idle 2 s");
        await Seconds(2.0f);
        Expect("interactive mode on boot", C.IsInteractivePlay, $"IsInteractivePlay={C.IsInteractivePlay}");
        Expect("OS cursor visible", Input.MouseMode == Input.MouseModeEnum.Visible, $"MouseMode={Input.MouseMode}");
        Expect("8 microbes alive", CountAlive() == 8, $"alive={CountAlive()}");
        Expect("HUD visible", C.ArpgHud?.Visible == true, $"hud={C.ArpgHud?.Visible}");
        Expect("controls hint shown", C.IsControlsHintVisible, $"hint={C.IsControlsHintVisible}");
        await Shot("01_boot.png");
    }

    private async Task ScenarioKeyboardMove()
    {
        Begin("02_wasd_move", "Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s");
        Vector3 p0 = C.VortexPosition;
        await HoldKeys(0.9f, Key.D);
        Vector3 p1 = C.VortexPosition;
        Expect("D moves vortex +X", p1.X > p0.X + 1.0f, $"x {p0.X:0.00} → {p1.X:0.00}");
        await HoldKeys(0.6f, Key.W);
        Vector3 p2 = C.VortexPosition;
        Expect("W moves vortex +Y", p2.Y > p1.Y + 0.8f, $"y {p1.Y:0.00} → {p2.Y:0.00}");
        await HoldKeys(0.5f, Key.Left);
        Vector3 p3 = C.VortexPosition;
        Expect("Left arrow moves vortex -X", p3.X < p2.X - 0.8f, $"x {p2.X:0.00} → {p3.X:0.00}");
        await Seconds(0.4f);
        Vector3 p4 = C.VortexPosition;
        Expect("vortex settles after release (velocity damping)", p4.DistanceTo(p3) < 0.6f, $"drift after release {p4.DistanceTo(p3):0.000}");
        await Shot("02_wasd_move.png");
    }

    private async Task ScenarioLmbDragMove()
    {
        Begin("03_lmb_drag", "Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s)");
        Vector2 target = FindEmptyArenaPoint(new Vector2(ViewportSize.X * 0.30f, ViewportSize.Y * 0.40f));
        SetCursor(target);
        await Frames(2);
        Vector3 p0 = C.VortexPosition;
        SendMouseButton(Godot.MouseButton.Left, true);
        await Seconds(1.4f);
        await Shot("03_lmb_drag.png");
        SendMouseButton(Godot.MouseButton.Left, false);
        await Frames(2);
        Vector3 p1 = C.VortexPosition;
        Vector2 vScreen = C.Camera!.UnprojectPosition(p1);
        Expect("vortex moved toward cursor", vScreen.DistanceTo(target) < C.Camera.UnprojectPosition(p0).DistanceTo(target) * 0.6f,
            $"screen dist {C.Camera.UnprojectPosition(p0).DistanceTo(target):0} px → {vScreen.DistanceTo(target):0} px (target {target.X:0},{target.Y:0})");
        Expect("no ability fired by empty-space click", C.GetAbilityCooldown(0) <= 0.0f, $"cd0={C.GetAbilityCooldown(0):0.00}");
    }

    private async Task ScenarioHoverTarget()
    {
        Begin("04_hover", "Hover the cursor over a microbe → hover highlight, Target Health frame");
        int idx = PickOnScreenMicrobe(out Vector2 sp);
        Expect("found on-screen microbe", idx >= 0, $"idx={idx} at ({sp.X:0},{sp.Y:0})");
        if (idx < 0) return;
        // Track the microbe for a few frames (they crawl/swim).
        for (int f = 0; f < 6; f++)
        {
            SetCursor(C.Camera!.UnprojectPosition(C.Microbes!.GetMicrobeAnchor(idx)));
            await Frames(1);
        }
        Expect("hover picks the microbe under cursor", C.HoveredMicrobe == idx, $"hovered={C.HoveredMicrobe} expected={idx}");
        await Shot("04_hover.png");
    }

    private async Task ScenarioClickAttack()
    {
        Begin("05_click_attack", "LMB on a microbe → lock target + Gravity Lance (slot 1)");
        int idx = PickOnScreenMicrobe(out _);
        if (idx < 0) { Expect("found on-screen microbe", false, "none"); return; }
        SetCursor(C.Camera!.UnprojectPosition(C.Microbes!.GetMicrobeAnchor(idx)));
        await Frames(1);
        SetCursor(C.Camera.UnprojectPosition(C.Microbes.GetMicrobeAnchor(idx)));
        float hp0 = C.Microbes.GetMicrobeHpRatio(idx);
        float mana0 = C.PlayerMana;
        await Click(Godot.MouseButton.Left);
        float hp1 = C.Microbes.GetMicrobeHpRatio(idx);
        Expect("target locked", C.LockedMicrobe == idx, $"locked={C.LockedMicrobe} expected={idx}");
        Expect("slot 1 on cooldown", C.GetAbilityCooldown(0) > 0.2f, $"cd0={C.GetAbilityCooldown(0):0.00}");
        Expect("target took damage", hp1 < hp0 - 0.1f || !C.Microbes.IsMicrobeAlive(idx), $"hp {hp0:0.00} → {hp1:0.00}");
        Expect("mana spent", C.PlayerMana < mana0, $"mana {mana0:0.000} → {C.PlayerMana:0.000}");
        bool killedNow = !C.Microbes.IsMicrobeAlive(idx);
        string expected = BeautyCombatFeedback.DamageText(Mathf.Min(0.18f, hp0), crit: false, killed: killedNow);
        bool found = false; string seen = "";
        for (int i = 0; i < C.CombatFeedback!.CombatTextPoolCount; i++)
            if (C.CombatFeedback.TryGetPopupDebug(i, out string t, out _, out _)) { seen += $"'{t}' "; if (t == expected) found = true; }
        Expect("damage number shows the real HP removed", found, $"expected '{expected}' (0.18 × {BeautyCombatFeedback.DisplayMaxHp:0}); on screen: {seen}");
        await Frames(4);
        await Shot("05_click_attack.png");
    }

    private async Task ScenarioCastAllHotkeys()
    {
        Begin("06_cast_all", "Cast all five abilities via 1, 2, E, R, T within ~0.5 s");
        await WaitAllCooldowns();
        SetCursor(FindEmptyArenaPoint(ViewportSize * 0.5f));
        float mana0 = C.PlayerMana;
        float hp0 = C.PlayerHp;
        Key[] keys = { Key.Key1, Key.Key2, Key.E, Key.R, Key.T };
        float expectedCost = 0;
        for (int i = 0; i < 5; i++) expectedCost += BeautyCornerController.GetAbilityManaCost(i);
        int onCd = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            await TapKey(keys[i]);
            if (C.GetAbilityCooldown(i) > 0.0f) onCd++;
        }
        await Seconds(0.6f);
        ExpectCleanPopupLayout(3);
        Expect("all 5 abilities fired", onCd == 5, $"slots on cooldown={onCd}/5 (mana before {mana0:0.00}, total cost {expectedCost:0.00})");
        Expect("Bio-Siphon (R) heals player", C.PlayerHp >= Mathf.Min(1.0f, hp0 + 0.1f) - 0.001f, $"hp {hp0:0.00} → {C.PlayerHp:0.00}");
        await Frames(6);
        await Shot("06_cast_all.png");
        Expect("re-tapping T during cooldown is ignored", await TapIgnoredDuringCooldown(Key.Key5, 4), "slot 5 cooldown not reset by re-press");
    }

    private async Task<bool> TapIgnoredDuringCooldown(Key key, int slot)
    {
        float before = C.GetAbilityCooldown(slot);
        await TapKey(key);
        return C.GetAbilityCooldown(slot) <= before;
    }

    private async Task ScenarioManaStarvation()
    {
        Begin("07_mana_gate", "Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing");
        await WaitAllCooldowns();
        int casts = 0;
        float lastCd = 0;
        double t = 0;
        float minMana = 1f;
        while (t < 6.0)
        {
            KeyEvent(Key.Q, true);
            t += await OneFrame();
            KeyEvent(Key.Q, false);
            t += await OneFrame();
            float cd = C.GetAbilityCooldown(0);
            if (cd > lastCd + 0.2f) casts++;
            lastCd = cd;
            minMana = Mathf.Min(minMana, C.PlayerMana);
        }
        // 0.45 s cooldown → at most ~14 casts in 6 s.
        Expect("cooldown limits cast rate", casts >= 6 && casts <= 14, $"casts={casts} in 6 s (cd 0.45 s)");
        Expect("mana never negative", minMana >= 0.0f, $"min mana={minMana:0.000}");
        await Shot("07_mana_gate.png");
    }

    private async Task ScenarioHotbarClickAndRmb()
    {
        Begin("08_hotbar_rmb", "Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear)");
        await WaitAllCooldowns();
        Vector2 slot3 = FindHotbarSlotCenter(2);
        Expect("hotbar slot 03 hit-testable", slot3.X >= 0, $"center=({slot3.X:0},{slot3.Y:0})");
        if (slot3.X >= 0)
        {
            SetCursor(slot3);
            await Frames(1);
            await Click(Godot.MouseButton.Left);
            Expect("hotbar click casts Implosion Pulse", C.GetAbilityCooldown(2) > 4.0f, $"cd2={C.GetAbilityCooldown(2):0.00}");
            Expect("hotbar click does not start drag-move", C.GetAbilityCooldown(0) <= 0.0f, $"cd0={C.GetAbilityCooldown(0):0.00}");
        }
        await Seconds(1.3f);
        int idx = PickOnScreenMicrobe(out Vector2 sp);
        if (idx >= 0)
        {
            SetCursor(sp);
            await Frames(1);
            SetCursor(C.Camera!.UnprojectPosition(C.Microbes!.GetMicrobeAnchor(idx)));
            await Click(Godot.MouseButton.Right);
            Expect("RMB casts Tidal Shear", C.GetAbilityCooldown(1) > 2.0f, $"cd1={C.GetAbilityCooldown(1):0.00}");
            Expect("RMB locks hovered microbe", C.LockedMicrobe == idx, $"locked={C.LockedMicrobe} expected={idx}");
        }
        await Frames(4);
        await Shot("08_hotbar_rmb.png");
    }

    private async Task ScenarioSustainedCombat()
    {
        Begin("09_sustained_combat", "12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns");
        int kills0 = _kills, resp0 = _respawns;
        SetCursor(FindEmptyArenaPoint(ViewportSize * 0.55f));
        Key[] path = { Key.D, Key.S, Key.A, Key.W };
        Key[] casts = { Key.Key1, Key.Key2, Key.Key3, Key.Key4, Key.Key5 };
        double t = 0; int seg = -1; bool shot = false;
        while (t < 12.0)
        {
            int s = (int)(t / 0.75) % path.Length;
            if (s != seg)
            {
                if (seg >= 0) { _heldKeys.Remove(path[seg]); KeyEvent(path[seg], false); }
                seg = s; _heldKeys.Add(path[seg]); KeyEvent(path[seg], true);
            }
            for (int i = 0; i < 5; i++)
                if (C.GetAbilityCooldown(i) <= 0.0f && C.PlayerMana >= BeautyCornerController.GetAbilityManaCost(i)) { KeyEvent(casts[i], true); KeyEvent(casts[i], false); }
            t += await OneFrame();
            if (!shot && t > 6.0) { shot = true; await Shot("09_sustained_combat.png"); }
        }
        _heldKeys.Remove(path[seg]); KeyEvent(path[seg], false);
        Expect("microbes consumed", _kills - kills0 >= 2, $"kills={_kills - kills0}");
        ExpectCleanPopupLayout(3);
        Expect("consumed microbes respawn (2.2 s timer)", _respawns - resp0 >= 1, $"respawns={_respawns - resp0}");
        await Seconds(2.5f);
        Expect("population recovers to 8", CountAlive() == 8, $"alive={CountAlive()}");
        Expect("player HP stays in [0,1]", C.PlayerHp >= 0.0f && C.PlayerHp <= 1.0f, $"hp={C.PlayerHp:0.00}");
    }

    private async Task ScenarioZoom()
    {
        Begin("10_zoom", $"Mouse wheel: zoom in ×6 (clamp at {BeautyCornerController.ZoomMin:0.0}), then out ×12 (clamp at +{BeautyCornerController.ZoomMax:0.0})");
        Vector3 cam0 = C.Camera!.Position;
        for (int i = 0; i < 6; i++) { SendMouseButton(Godot.MouseButton.WheelUp, true); await Frames(1); }
        await Seconds(1.0f);
        Expect("zoom-in clamps at ZoomMin", Mathf.IsEqualApprox(C.ZoomOffset, BeautyCornerController.ZoomMin), $"zoom={C.ZoomOffset:0.00}");
        Expect("camera dolly moved in", C.Camera.Position.Z < cam0.Z - 2.0f, $"camZ {cam0.Z:0.00} → {C.Camera.Position.Z:0.00}");
        await Shot("10a_zoom_in.png");
        for (int i = 0; i < 12; i++) { SendMouseButton(Godot.MouseButton.WheelDown, true); await Frames(1); }
        await Seconds(1.0f);
        Expect("zoom-out clamps at ZoomMax", Mathf.IsEqualApprox(C.ZoomOffset, BeautyCornerController.ZoomMax), $"zoom={C.ZoomOffset:0.00}");
        var shotResult = _current!;
        await Shot("10b_zoom_out.png");
        shotResult.Screenshot = "10a_zoom_in.png, 10b_zoom_out.png";
        for (int i = 0; i < 2; i++) { SendMouseButton(Godot.MouseButton.WheelUp, true); await Frames(1); }
        await Seconds(0.8f);
        Expect("zoom returns near default", Mathf.Abs(C.ZoomOffset) < 0.2f, $"zoom={C.ZoomOffset:0.00}");
    }

    private async Task ScenarioBoundaryClamp()
    {
        Begin("11_bounds", "Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds");
        await HoldKeys(3.0f, Key.A, Key.S);
        Vector3 lo = C.VortexPosition;
        Expect("clamped at min X/Y", Mathf.IsEqualApprox(lo.X, BeautyCornerController.VortexMinX) && Mathf.IsEqualApprox(lo.Y, BeautyCornerController.VortexMinY), $"pos=({lo.X:0.00},{lo.Y:0.00}) bounds X[{BeautyCornerController.VortexMinX},{BeautyCornerController.VortexMaxX}] Y[{BeautyCornerController.VortexMinY},{BeautyCornerController.VortexMaxY}]");
        await Shot("11a_bounds_min.png");
        await HoldKeys(4.5f, Key.D, Key.W);
        Vector3 hi = C.VortexPosition;
        Expect("clamped at max X/Y", Mathf.IsEqualApprox(hi.X, BeautyCornerController.VortexMaxX) && Mathf.IsEqualApprox(hi.Y, BeautyCornerController.VortexMaxY), $"pos=({hi.X:0.00},{hi.Y:0.00})");
        var r = _current!;
        await Shot("11b_bounds_max.png");
        r.Screenshot = "11a_bounds_min.png, 11b_bounds_max.png";
        await HoldKeys(1.2f, Key.A, Key.S);
    }

    private async Task ScenarioDebugToggles()
    {
        Begin("12_toggles", "F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off");
        await TapKey(Key.F1); await Frames(3);
        Expect("F1 enables clay render", C.IsClayMode, $"clay={C.IsClayMode}");
        await Shot("12a_clay.png");
        await TapKey(Key.C); await Frames(2);
        Expect("C disables clay render", !C.IsClayMode, $"clay={C.IsClayMode}");

        await TapKey(Key.F2); await Frames(2);
        Expect("F2 hides foreground frame", C.ForegroundFrame?.Visible == false, $"fg={C.ForegroundFrame?.Visible}");
        await Shot("12b_no_foreground.png");
        await TapKey(Key.F2);

        await TapKey(Key.F3); await Frames(2);
        Expect("F3 hides cavern arena", C.CavernArena?.Visible == false, $"arena={C.CavernArena?.Visible}");
        await Shot("12c_no_cavern.png");
        await TapKey(Key.F3);

        await TapKey(Key.F4); await Frames(2);
        Expect("F4 hides background abyss", C.BackgroundAbyss?.Visible == false, $"abyss={C.BackgroundAbyss?.Visible}");
        await TapKey(Key.F4);

        await TapKey(Key.H); await Frames(2);
        Expect("H hides HUD", C.ArpgHud?.Visible == false, $"hud={C.ArpgHud?.Visible}");
        await Shot("12d_hud_hidden.png");
        await TapKey(Key.H);

        await TapKey(Key.Tab); await Frames(1);
        Expect("Tab hides controls hint", !C.IsControlsHintVisible, $"hint={C.IsControlsHintVisible}");
        await TapKey(Key.Tab); await Frames(1);

        // F-09 quality: Auto has decided by now (it measures once after a 1.5 s warm-up); F8 cycles Auto → High → Fast → Auto.
        bool autoFast = C.UsingFastPoreNormals;
        Expect("auto quality decided from measured GPU time", C.QualitySetting == BeautyCornerController.RenderQuality.Auto && C.AutoQualityDecided,
            $"measured {C.AutoQualityMeasuredGpuMs:0.0} ms vs budget {BeautyCornerController.AutoQualityGpuBudgetMs:0} ms → fast={autoFast}");
        await TapKey(Key.F8);
        Expect("F8 → High uses original pore normals", C.QualitySetting == BeautyCornerController.RenderQuality.High && !C.UsingFastPoreNormals, $"q={C.QualitySetting} fast={C.UsingFastPoreNormals}");
        await TapKey(Key.F8);
        Expect("F8 → Fast uses analytic pore normals", C.QualitySetting == BeautyCornerController.RenderQuality.Fast && C.UsingFastPoreNormals, $"q={C.QualitySetting} fast={C.UsingFastPoreNormals}");
        await TapKey(Key.F8);
        double wq = 0;
        while (!C.AutoQualityDecided && wq < 8.0) wq += await OneFrame();
        Expect("F8 → Auto re-measures and decides the same way", C.AutoQualityDecided && C.UsingFastPoreNormals == autoFast, $"decided={C.AutoQualityDecided} fast={C.UsingFastPoreNormals} (was {autoFast}) after {wq:0.0} s");

        Expect("all layers restored", C.ForegroundFrame?.Visible == true && C.CavernArena?.Visible == true && C.BackgroundAbyss?.Visible == true && C.ArpgHud?.Visible == true && C.IsControlsHintVisible,
            "fg/arena/abyss/hud/hint all visible");
        _current!.Screenshot = "12a_clay.png, 12b_no_foreground.png, 12c_no_cavern.png, 12d_hud_hidden.png";
    }

    private async Task ScenarioShowcaseToggle()
    {
        Begin("13_showcase", "F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play");
        await TapKey(Key.F5); await Seconds(3.0f);
        Expect("F5 enters showcase", !C.IsInteractivePlay, $"interactive={C.IsInteractivePlay}");
        float cd = C.GetAbilityCooldown(3);
        await TapKey(Key.R);
        Expect("abilities ignored in showcase", C.GetAbilityCooldown(3) <= cd, $"cd3 {cd:0.00} → {C.GetAbilityCooldown(3):0.00}");
        await Shot("13_showcase.png");
        await TapKey(Key.F5); await Seconds(0.5f);
        Expect("F5 returns to play", C.IsInteractivePlay, $"interactive={C.IsInteractivePlay}");
        Expect("population reset to 8 on re-entry", CountAlive() == 8, $"alive={CountAlive()}");
    }

    private async Task ScenarioOcclusionXray()
    {
        Begin("14_occlusion", "Drag the vortex under the main tissue arch → x-ray ring stays visible through the bridge");
        Vector3 under = new(0.6f, -1.9f, -1.2f); // behind Main Sweeping Bridge Arch sample (0.8, -1.9, 1.4)
        Vector2 target = C.Camera!.UnprojectPosition(under);
        SetCursor(target);
        await Frames(2);
        SendMouseButton(Godot.MouseButton.Left, true);
        await Seconds(1.6f);
        SendMouseButton(Godot.MouseButton.Left, false);
        await Seconds(0.3f);
        Vector3 p = C.VortexPosition;
        Expect("vortex parked under the arch", Mathf.Abs(p.X - under.X) < 0.8f && Mathf.Abs(p.Y - under.Y) < 0.6f, $"pos=({p.X:0.00},{p.Y:0.00}) target=({under.X:0.00},{under.Y:0.00})");
        var xray = C.Singularity?.GetNodeOrNull<MeshInstance3D>("OcclusionXray");
        Expect("x-ray silhouette node present and visible", xray != null && xray.IsVisibleInTree(), $"node={(xray != null)}");
        await Shot("14_occlusion.png");
    }

    private async Task ScenarioSurvival()
    {
        Begin("15_survival", "Idle in a microbe crowd → lashes hurt; Bio-Siphon heals; F7 to collapse; locked out; re-form + shield; F6 god mode");
        Expect("god mode off by default", !C.IsGodMode, $"god={C.IsGodMode}");
        Expect("active play (scenarios 01–14) survives without collapsing", C.CollapseCount == 0, $"collapses so far={C.CollapseCount}, hp={C.PlayerHp:0.00}");

        // a) Park the vortex next to the densest microbe group and idle (no casts).
        var m = C.Microbes!;
        int best = -1, bestN = -1;
        for (int i = 0; i < m.MicrobeCount; i++)
        {
            if (!m.IsMicrobeAlive(i)) continue;
            int n = 0;
            for (int j = 0; j < m.MicrobeCount; j++)
                if (m.IsMicrobeAlive(j) && m.GetMicrobeAnchor(i).DistanceTo(m.GetMicrobeAnchor(j)) < BeautyCornerController.RetaliationRadius) n++;
            if (n > bestN) { bestN = n; best = i; }
        }
        Vector3 a = m.GetMicrobeAnchor(best);
        Vector3 park = new(Mathf.Clamp(a.X, BeautyCornerController.VortexMinX, BeautyCornerController.VortexMaxX),
                           Mathf.Clamp(a.Y - 2.6f, BeautyCornerController.VortexMinY, BeautyCornerController.VortexMaxY), -1.2f);
        SetCursor(FindEmptyArenaPoint(C.Camera!.UnprojectPosition(park)));
        await Frames(2);
        SendMouseButton(Godot.MouseButton.Left, true);
        await Seconds(1.2f);
        SendMouseButton(Godot.MouseButton.Left, false);

        float hpStart = C.PlayerHp;
        int hits = 0; float lastHp = C.PlayerHp; bool shotHit = false; string hitText = ""; bool redPopup = false;
        double t = 0;
        while (t < 7.0)
        {
            t += await OneFrame();
            if (C.PlayerHp < lastHp - 0.01f)
            {
                hits++;
                float dmg = lastHp - C.PlayerHp;
                for (int i = 0; i < C.CombatFeedback!.CombatTextPoolCount; i++)
                    if (C.CombatFeedback.TryGetPopupDebug(i, out string txt, out _, out _) &&
                        (txt == BeautyCombatFeedback.DamageText(BeautyCornerController.MiteLashDamage, false, false) ||
                         txt == BeautyCombatFeedback.DamageText(BeautyCornerController.SwimmerLashDamage, false, false)))
                    { redPopup = true; hitText = txt; }
                if (!shotHit) { shotHit = true; await Frames(2); await Shot("15a_taking_damage.png"); }
            }
            lastHp = C.PlayerHp;
        }
        Expect("microbes in range lash the idle vortex", hits >= 2, $"lash hits in 7 s={hits} (crowd size {bestN}), hp {hpStart:0.00} → {C.PlayerHp:0.00}");
        Expect("idling in a crowd costs net HP (regen + passive kills don't cancel it)", C.PlayerHp < hpStart - 0.05f, $"hp {hpStart:0.00} → {C.PlayerHp:0.00} over 7 s");
        Expect("damage taken shows a popup with the real amount", redPopup, $"popup '{hitText}' (mite {BeautyCombatFeedback.DamageText(BeautyCornerController.MiteLashDamage, false, false)} / swimmer {BeautyCombatFeedback.DamageText(BeautyCornerController.SwimmerLashDamage, false, false)})");

        // b) Bio-Siphon now has something to heal.
        await WaitCooldown(3);
        float hpBeforeHeal = C.PlayerHp;
        await TapKey(Key.R);
        Expect("Bio-Siphon heals real damage", C.PlayerHp > hpBeforeHeal + 0.1f || C.PlayerHp >= 0.999f, $"hp {hpBeforeHeal:0.00} → {C.PlayerHp:0.00}");

        // c) Collapse (F7 dev hit speeds this up; the natural rate is ~30 s idling in a 3-microbe crowd).
        int collapses0 = C.CollapseCount;
        for (int i = 0; i < 8 && !C.IsCollapsed; i++) { await TapKey(Key.F7); await Frames(2); }
        Expect("HP 0 collapses the singularity", C.IsCollapsed && C.PlayerHp <= 0.0f, $"collapsed={C.IsCollapsed} hp={C.PlayerHp:0.00}");
        Expect("collapse counted", C.CollapseCount == collapses0 + 1, $"collapses {collapses0} → {C.CollapseCount}");
        await Seconds(0.8f);
        await Shot("15b_collapsed.png");
        Vector3 pCollapsed = C.VortexPosition;
        await HoldKeys(0.6f, Key.D);
        Expect("steering locked while collapsed", C.VortexPosition.DistanceTo(pCollapsed) < 0.05f, $"moved {C.VortexPosition.DistanceTo(pCollapsed):0.000}");
        await TapKey(Key.Key1);
        Expect("abilities locked while collapsed", C.GetAbilityCooldown(0) <= 0.0f, $"cd0={C.GetAbilityCooldown(0):0.00}");

        // d) Re-form.
        double w = 0;
        while (C.IsCollapsed && w < BeautyCornerController.CollapseDuration + 1.0f) w += await OneFrame();
        Vector3 pr = C.VortexPosition;
        Expect("re-forms after the collapse timer", !C.IsCollapsed, $"collapsed={C.IsCollapsed}");
        Expect("re-form restores HP and mana", C.PlayerHp >= 0.999f && C.PlayerMana >= 0.999f, $"hp={C.PlayerHp:0.00} mana={C.PlayerMana:0.00}");
        Expect("re-form returns vortex to its focal well", Mathf.Abs(pr.X - 3.8f) < 0.05f && Mathf.Abs(pr.Y - 0.3f) < 0.05f, $"pos=({pr.X:0.00},{pr.Y:0.00})");
        Expect("re-form resets the microbe population", CountAlive() == 8, $"alive={CountAlive()}");
        Expect("post-respawn shield active", C.InvulnerabilityRemaining > 1.0f, $"shield={C.InvulnerabilityRemaining:0.00} s");
        await Frames(6);
        await Shot("15c_reformed.png");

        // e) Shield blocks damage; f) god mode blocks damage.
        await TapKey(Key.F7);
        Expect("shield blocks damage", C.PlayerHp >= 0.999f, $"hp={C.PlayerHp:0.00}");
        await Seconds(BeautyCornerController.RespawnInvulnerability);
        await TapKey(Key.F6);
        float hpGod = C.PlayerHp;
        await TapKey(Key.F7);
        Expect("F6 god mode blocks damage", C.IsGodMode && C.PlayerHp >= hpGod - 0.001f, $"god={C.IsGodMode} hp {hpGod:0.00} → {C.PlayerHp:0.00}");
        await TapKey(Key.F6);
        Expect("F6 toggles god mode back off", !C.IsGodMode, $"god={C.IsGodMode}");
        _current!.Screenshot = "15a_taking_damage.png, 15b_collapsed.png, 15c_reformed.png";
    }

    private async Task WaitCooldown(int slot, float maxSeconds = 8.0f)
    {
        double t = 0;
        while ((C.GetAbilityCooldown(slot) > 0.0f || C.PlayerMana < BeautyCornerController.GetAbilityManaCost(slot)) && t < maxSeconds) t += await OneFrame();
    }

    private int CountAlive()
    {
        var m = C.Microbes; if (m == null) return 0;
        int n = 0; for (int i = 0; i < m.MicrobeCount; i++) if (m.IsMicrobeAlive(i)) n++;
        return n;
    }

    // ------------------------------------------------------------------ reporting

    private static (double avg, double p95, double max) Stats(List<double> ms)
    {
        if (ms.Count == 0) return (0, 0, 0);
        var sorted = new List<double>(ms); sorted.Sort();
        double sum = 0; foreach (double d in ms) sum += d;
        return (sum / ms.Count, sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * 0.95))], sorted[^1]);
    }

    private void WriteReports(out int passed, out int failed)
    {
        passed = 0; failed = 0;
        var allMs = new List<double>();
        foreach (var r in _results) { allMs.AddRange(r.FrameMs); foreach (var c in r.Checks) { if (c.Passed) passed++; else failed++; } }
        var (aAvg, aP95, aMax) = Stats(allMs);

        var md = new StringBuilder();
        md.AppendLine("# Beauty Corner — Automated Input Playtest Report");
        md.AppendLine();
        md.AppendLine($"- **Generated:** {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        md.AppendLine($"- **Engine:** Godot {Engine.GetVersionInfo()["string"]} · renderer `{RenderingServer.GetCurrentRenderingDriverName()}` · GPU `{RenderingServer.GetVideoAdapterName()}`");
        md.AppendLine($"- **Window / viewport:** {DisplayServer.WindowGetSize()} / {ViewportSize}");
        md.AppendLine($"- **Result:** {(failed == 0 ? "✅ PASS" : "❌ FAIL")} — {passed} passed, {failed} failed across {_results.Count} scenarios");
        md.AppendLine($"- **Frame time (all scenarios):** avg {aAvg:0.00} ms ({1000.0 / Math.Max(aAvg, 0.001):0} fps) · p95 {aP95:0.00} ms · max {aMax:0.00} ms · {allMs.Count} frames");
        md.AppendLine();
        md.AppendLine("| # | Scenario | Checks | Avg ms | p95 ms | Max ms | Screenshot(s) |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var r in _results)
        {
            int p = 0; foreach (var c in r.Checks) if (c.Passed) p++;
            var (avg, p95, max) = Stats(r.FrameMs);
            md.AppendLine($"| {r.Id} | {r.Title} | {(p == r.Checks.Count ? "✅" : "❌")} {p}/{r.Checks.Count} | {avg:0.00} | {p95:0.00} | {max:0.00} | {r.Screenshot} |");
        }
        md.AppendLine();
        foreach (var r in _results)
        {
            md.AppendLine($"## {r.Id} — {r.Title}");
            md.AppendLine();
            foreach (var c in r.Checks) md.AppendLine($"- {(c.Passed ? "✅" : "❌")} **{c.Name}** — {c.Detail}");
            if (r.State.Length > 0) md.AppendLine($"- State at screenshot: `{r.State}`");
            md.AppendLine();
        }
        File.WriteAllText(Path.Combine(_outDir, "playtest_report.md"), md.ToString());

        var json = new Godot.Collections.Dictionary
        {
            ["passed"] = passed,
            ["failed"] = failed,
            ["frame_ms_avg"] = aAvg,
            ["frame_ms_p95"] = aP95,
            ["frame_ms_max"] = aMax,
        };
        var arr = new Godot.Collections.Array();
        foreach (var r in _results)
        {
            var (avg, p95, max) = Stats(r.FrameMs);
            var checks = new Godot.Collections.Array();
            foreach (var c in r.Checks) checks.Add(new Godot.Collections.Dictionary { ["name"] = c.Name, ["passed"] = c.Passed, ["detail"] = c.Detail });
            arr.Add(new Godot.Collections.Dictionary
            {
                ["id"] = r.Id, ["title"] = r.Title, ["screenshot"] = r.Screenshot, ["state"] = r.State,
                ["frame_ms_avg"] = avg, ["frame_ms_p95"] = p95, ["frame_ms_max"] = max, ["checks"] = checks,
            });
        }
        json["scenarios"] = arr;
        File.WriteAllText(Path.Combine(_outDir, "playtest_report.json"), Json.Stringify(json, "  "));
    }
}
