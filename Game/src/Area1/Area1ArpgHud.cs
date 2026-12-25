using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Authoritative SimHost-bound 4-cluster ARPG HUD for Area 1 Campaign Stadium (1920x1080 &amp; 1280x800).
/// Zero per-frame heap allocations inside _Process / _Draw.
/// </summary>
public partial class Area1ArpgHud : CanvasLayer
{
    private const int MaxMinimapPolylines = 32;
    private const int MaxPopups = 24;
    private const int MaxHitTargets = 16;
    private const float HitFlashSeconds = 0.24f;
    private const float HitBarSeconds = 1.65f;
    private const int OrbPoints = 28;
    private const int OrbWavePoints = 11;
    private const int CooldownTableSize = 100;
    private const int LevelTableSize = 100;
    private const float SimHalfW = 600f;
    private const float SimHalfH = 320f;

    public event Action? ReplayArea1Requested;
    public event Action? ReturnToTitleRequested;

    private static readonly string[] CooldownStrings = BuildCooldownTable();
    private static readonly string[] LevelStrings = BuildLevelTable();
    private static readonly string[] KeycapPad = { "RT", "LT", "RB", "LB", "Y" };
    private static readonly string[] DraftKeysKbm = { "KEY 1", "KEY 2", "KEY 3" };
    private static readonly string[] DraftKeysPad = { "D-PAD ←", "D-PAD ↑", "D-PAD →" };
    /// <summary>Counts the anchors already broken; looked up by how many are left.</summary>
    private static readonly string[] AnchorObjectives =
    {
        "RUPTURE BIO-ANCHORS: 3/3",
        "RUPTURE BIO-ANCHORS: 2/3",
        "RUPTURE BIO-ANCHORS: 1/3",
        "RUPTURE BIO-ANCHORS: 0/3",
    };
    private const string ObjectiveHeart = "BREACH SANCTUM: DEVOUR MITOTIC GUARDIAN";
    private const string ObjectiveRift = "CELLULAR RIFT OPEN \u2014 ENTER EAST RIFT";
    private const string ObjectiveCleared = "AREA 1 CLEARED \u2014 CELLULAR RIFT BREACHED";
    private const string VictoryArea2 = "AREA 2 CLEARED \u2014 ABYSSAL BIOSPHERE";
    private static readonly string[] MutationTitles = BuildMutationTitles();
    private static readonly string[] MutationTags = BuildMutationTags();
    private static readonly string[][] MutationEffects = BuildMutationEffects();
    private static readonly string[] CoreShortNames = { "BIN", "PLS", "NTR", "TCH", "VOD", "HAD", "AEG" };

    // Pre-allocated color palette
    private static readonly Color ColTextSilver = new(0.92f, 0.95f, 0.98f, 0.98f);
    private static readonly Color ColTextOutline = new(0.02f, 0.03f, 0.05f, 0.96f);
    private static readonly Color ColTextGold = new(1.00f, 0.86f, 0.36f, 0.98f);
    private static readonly Color ColTextCyan = new(0.45f, 0.95f, 1.00f, 0.98f);
    private static readonly Color ColMetalShadow = new(0.02f, 0.03f, 0.05f, 0.72f);
    private static readonly Color ColMetalDark = new(0.06f, 0.08f, 0.12f, 0.96f);
    private static readonly Color ColMetalMid = new(0.16f, 0.21f, 0.27f, 0.98f);
    private static readonly Color ColMetalBevelHi = new(0.45f, 0.54f, 0.65f, 0.95f);
    private static readonly Color ColMetalBevelLo = new(0.10f, 0.14f, 0.19f, 0.95f);
    private static readonly Color ColRecessBg = new(0.035f, 0.048f, 0.075f, 0.95f);

    private static readonly Color ColHpDeep = new(0.56f, 0.05f, 0.08f, 0.98f);
    private static readonly Color ColHpMid = new(0.85f, 0.13f, 0.16f, 0.98f);
    private static readonly Color ColHpTop = new(1.00f, 0.30f, 0.22f, 0.98f);
    private static readonly Color ColHpWave = new(1.00f, 0.62f, 0.44f, 0.95f);

    private static readonly Color ColManaDeep = new(0.03f, 0.24f, 0.58f, 0.98f);
    private static readonly Color ColManaMid = new(0.05f, 0.45f, 0.84f, 0.98f);
    private static readonly Color ColManaTop = new(0.22f, 0.85f, 1.00f, 0.98f);
    private static readonly Color ColManaWave = new(0.68f, 0.95f, 1.00f, 0.95f);

    private static readonly Color ColXpDeep = new(0.06f, 0.44f, 0.52f, 0.95f);
    private static readonly Color ColXpBright = new(0.24f, 0.92f, 0.86f, 0.98f);
    private static readonly Color ColMapBackdrop = new(0.025f, 0.042f, 0.080f, 0.90f);
    private static readonly Color ColMapContourGlow = new(0.16f, 0.44f, 0.54f, 0.48f);
    private static readonly Color ColMapContourLine = new(0.36f, 0.72f, 0.84f, 0.80f);

    private struct CombatPopup
    {
        public bool Active;
        public NumVec2 SimPos;
        public string Text;
        public Color Tint;
        public float Age;
        public float MaxAge;
        public bool IsDamage;
    }

    private struct HitTarget
    {
        public bool Active;
        public int Index;
        public uint EntityId;
        public byte VisualType;
        public float Age;
        public float FlashAge;
    }

    private readonly HitTarget[] _hitTargets = new HitTarget[MaxHitTargets];
    private readonly Rect2[] _feedbackRects = new Rect2[MaxPopups + MaxHitTargets];
    private int _feedbackRectCount;
    private int _hitCursor;
    public int DrawnHitBars { get; private set; }
    public int DrawnHitFlashes { get; private set; }
    public int DrawnDamageNumbers { get; private set; }
    public bool HasActiveCombatFeedback
    {
        get
        {
            for (int i = 0; i < MaxPopups; i++) if (_popups[i].Active) return true;
            for (int i = 0; i < MaxHitTargets; i++) if (_hitTargets[i].Active) return true;
            return false;
        }
    }

    private SimHost? _host;
    private int _playerId;
    private Camera3D? _cam;
    private bool _useControllerGlyphs;
    private float _elapsed;
    private uint _lastEventTick = uint.MaxValue;
    private bool _victoryShown;

    private readonly Vector2[][] _worldPolylines = new Vector2[MaxMinimapPolylines][];
    private readonly Vector2[][] _screenPolylines = new Vector2[MaxMinimapPolylines][];
    private int _polylineCount;

    private readonly Vector2[] _leftOrbPoly = new Vector2[OrbPoints];
    private readonly Color[] _leftOrbCols = new Color[OrbPoints];
    private readonly Vector2[] _leftWaveLine = new Vector2[OrbWavePoints];
    private readonly Vector2[] _rightOrbPoly = new Vector2[OrbPoints];
    private readonly Color[] _rightOrbCols = new Color[OrbPoints];
    private readonly Vector2[] _rightWaveLine = new Vector2[OrbWavePoints];
    private readonly Vector2[] _barPoly = new Vector2[4];
    private readonly Color[] _barCols = new Color[4];
    private readonly Vector2[] _cdWedgePoly = new Vector2[14];
    private readonly Vector2[] _diamondPoly = new Vector2[4];
    private readonly Vector2[] _spiralA = new Vector2[16];
    private readonly Vector2[] _spiralB = new Vector2[16];
    private readonly Vector2[] _chasmPoly = new Vector2[4];
    private readonly CombatPopup[] _popups = new CombatPopup[MaxPopups];
    private int _popupCursor;

    private HudSurface? _surface;
    private Control? _victoryOverlay;
    private Label? _victoryStatsLabel, _victoryTitleLabel;

    public bool IsControllerMode => _useControllerGlyphs;

    public override void _Ready()
    {
        Layer = 2;
        FollowViewportEnabled = false;
        EnsureNodes();
        Visible = false;
    }

    public void Bind(SimHost host, int playerId, Camera3D cam, IReadOnlyList<Vector2[]>? polylines)
    {
        EnsureNodes();
        _host = host;
        _playerId = playerId;
        _cam = cam;
        _lastEventTick = uint.MaxValue;
        _victoryShown = false;
        _routeCount = 0;
        _routeAge = float.MaxValue;
        if (_victoryOverlay != null) _victoryOverlay.Visible = false;
        ClearPopups();
        ResetPlayerFeedbackState();
        LoadPolylines(polylines);
        Visible = true;
        _surface?.QueueRedraw();
    }

    public void Unbind()
    {
        _host = null;
        _cam = null;
        _polylineCount = 0;
        _lastEventTick = uint.MaxValue;
        _victoryShown = false;
        if (_victoryOverlay != null) _victoryOverlay.Visible = false;
        ClearPopups();
        ResetPlayerFeedbackState();
        Visible = false;
    }

    public void SetControllerMode(bool usingController)
    {
        _useControllerGlyphs = usingController;
    }

    public override void _Process(double delta)
    {
        if (!Visible || _host == null || !_host.IsCampaign) return;
        float dt = MathF.Min((float)delta, 0.05f);
        _elapsed += dt;

        AgeCombatFeedback(dt);
        AgePlayerFeedback(dt);

        bool cleared = _host.Outcome == MatchOutcome.VictoryAreaCleared;
        if (cleared && !_victoryShown)
        {
            _victoryShown = true;
            ShowVictoryOverlay();
        }
        else if (!cleared && _victoryShown)
        {
            _victoryShown = false;
            if (_victoryOverlay != null) _victoryOverlay.Visible = false;
        }

        _surface?.QueueRedraw();
    }

    private void EnsureNodes()
    {
        if (_surface == null)
        {
            _surface = new HudSurface
            {
                Name = "Area1HudSurface",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _surface.BindOwner(this);
            _surface.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_surface);
        }
        if (_victoryOverlay == null)
        {
            BuildVictoryOverlay();
        }
    }

    private void LoadPolylines(IReadOnlyList<Vector2[]>? source)
    {
        _polylineCount = 0;
        if (source == null) return;
        int n = Math.Min(source.Count, MaxMinimapPolylines);
        for (int i = 0; i < n; i++)
        {
            var src = source[i];
            if (src == null || src.Length < 2) continue;
            var copy = new Vector2[src.Length];
            Array.Copy(src, copy, src.Length);
            _worldPolylines[_polylineCount] = copy;
            _screenPolylines[_polylineCount] = new Vector2[src.Length];
            _polylineCount++;
        }
    }

    private void ClearPopups()
    {
        Array.Clear(_popups);
        Array.Clear(_hitTargets);
        _popupCursor = _hitCursor = _feedbackRectCount = 0;
        DrawnHitBars = DrawnHitFlashes = DrawnDamageNumbers = 0;
    }

    private void AgeCombatFeedback(float dt)
    {
        for (int i = 0; i < MaxPopups; i++)
        {
            if (!_popups[i].Active) continue;
            _popups[i].Age += dt;
            if (_popups[i].Age >= _popups[i].MaxAge) _popups[i].Active = false;
        }
        for (int i = 0; i < MaxHitTargets; i++)
        {
            if (!_hitTargets[i].Active) continue;
            _hitTargets[i].Age += dt;
            _hitTargets[i].FlashAge += dt;
            if (_hitTargets[i].Age >= HitBarSeconds) _hitTargets[i].Active = false;
        }
    }

    // Called once after the authoritative simulation step, not from _Process:
    // a slow rendering frame must not silently lose intermediate tick events.
    public bool RecordCombatEvents(Arena arena, int attractorIndex)
    {
        if (_host == null || arena.Tick == _lastEventTick) return false;
        _lastEventTick = arena.Tick;
        var world = arena.World;
        if ((uint)attractorIndex >= (uint)world.AttractorCount) return false;
        NumVec2 playerPos = world.Attractors[attractorIndex].Position;
        bool heavyHit = false;
        for (int e = 0; e < world.EventCount; e++)
        {
            ref readonly var ev = ref world.Events[e];
            if (ev.AttractorIndex != attractorIndex) continue;
            bool liveTarget = IsLiveTarget(world, ev.BodyIndex, ev.EntityId, ev.VisualType);
            NumVec2 pos = liveTarget ? world.Bodies[ev.BodyIndex].Position : ev.Position;
            if (!liveTarget && pos == NumVec2.Zero) pos = playerPos;
            switch (ev.Kind)
            {
                case PhysEventKind.Consumed when ev.BodyClass != BodyClass.Sub:
                    SpawnPopup(pos, playerPos, "DEVOURED", ColTextGold, 1.15f);
                    break;
                case PhysEventKind.ArmorStripped:
                    heavyHit |= !liveTarget || TrackHit(ev.BodyIndex, ev.EntityId, ev.VisualType);
                    // Each actual armor-strip event removes one plate, not fictitious HP.
                    SpawnPopup(pos, playerPos, "-1 ARMOR", new Color(1f, .70f, .30f), 1.05f, true);
                    break;
                case PhysEventKind.BallisticHit:
                    heavyHit |= !liveTarget || TrackHit(ev.BodyIndex, ev.EntityId, ev.VisualType);
                    break;
                case PhysEventKind.TidalShearCrit:
                    if (liveTarget) heavyHit |= TrackHit(ev.BodyIndex, ev.EntityId, ev.VisualType);
                    // This is the existing MAS telemetry value emitted by Core.
                    SpawnPopup(pos, playerPos, ev.Value == 14240f ? "14,240 MAS" : "CRIT",
                        ColTextGold, 1.05f, ev.Value == 14240f);
                    break;
                case PhysEventKind.WallShattered:
                    SpawnPopup(pos, playerPos, "BREACHED!", ColTextCyan, 1.35f);
                    break;
                case PhysEventKind.ShedHit:
                    // ShedHit represents player damage; its body slot may already
                    // contain debris. Never attach a health bar to this event.
                    SpawnPopup(playerPos, playerPos, "SHED HIT", new Color(1f, .34f, .32f), 1.05f);
                    break;
            }
        }
        return heavyHit;
    }

    private static bool IsLiveTarget(GravityWorld world, int index, uint id, byte visualType)
    {
        if ((uint)index >= (uint)world.BodyCount) return false;
        ref readonly var b = ref world.Bodies[index];
        return b.Alive != 0 && b.EntityId == id && b.VisualType == visualType &&
            (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex || b.Class == BodyClass.Tethered);
    }

    private bool TrackHit(int index, uint id, byte visualType)
    {
        for (int i = 0; i < MaxHitTargets; i++)
        {
            if (!_hitTargets[i].Active || _hitTargets[i].Index != index || _hitTargets[i].EntityId != id || _hitTargets[i].VisualType != visualType) continue;
            _hitTargets[i].Age = 0f;
            // Sustained shear refreshes the bar, but gives each flash a dark gap.
            if (_hitTargets[i].FlashAge < HitFlashSeconds + .10f) return false;
            _hitTargets[i].FlashAge = 0f;
            return true;
        }
        _hitTargets[_hitCursor] = new HitTarget { Active = true, Index = index, EntityId = id, VisualType = visualType };
        _hitCursor = (_hitCursor + 1) % MaxHitTargets;
        return true;
    }

    private void SpawnPopup(NumVec2 simPos, NumVec2 playerPos, string text, Color tint, float maxAge, bool damage = false)
    {
        // Keep the player core clear. All text is literal/cached; no formatting or
        // Label allocation on a hit. The bounded ring replaces the oldest entry.
        NumVec2 rel = simPos - playerPos;
        float distSq = rel.LengthSquared();
        if (distSq < 27f * 27f)
        {
            NumVec2 dir = distSq > 1e-4f ? NumVec2.Normalize(rel) : new NumVec2(0.86f, -0.50f);
            simPos = playerPos + dir * 28f;
        }
        // Continuous shear can emit every tick: keep it legible rather than
        // flooding the pool. Discrete armor strips each retain their own popup.
        if (text == "14,240 MAS" || text == "CRIT")
            for (int i = 0; i < MaxPopups; i++)
                if (_popups[i].Active && _popups[i].Text == text && _popups[i].Age < .25f &&
                    NumVec2.DistanceSquared(_popups[i].SimPos, simPos) < 100f) return;

        ref var p = ref _popups[_popupCursor];
        _popupCursor = (_popupCursor + 1) % MaxPopups;
        p = new CombatPopup { Active = true, SimPos = simPos, Text = text, Tint = tint, MaxAge = maxAge, IsDamage = damage };
    }

    private sealed partial class HudSurface : Control
    {
        private Area1ArpgHud? _owner;
        public void BindOwner(Area1ArpgHud owner) => _owner = owner;
        public override void _Draw() => _owner?.DrawAll(this);
    }

    private void DrawAll(Control c)
    {
        if (_host == null || _host.Singularities.Count <= _playerId) return;
        Vector2 view = c.Size;
        if (view.X < 64f || view.Y < 64f) return;

        float scale = Mathf.Clamp(Mathf.Min(view.X / 1920f, view.Y / 1080f), 0.68f, 1.15f);
        Font font = ThemeDB.FallbackFont;
        var s = _host.Singularities[_playerId];
        (var arena, int attractorIdx) = _host.SlotOf(_playerId);
        var world = arena.World;
        UpdatePlayerFeedbackState(arena, s);

        DrawMouseTargets(c, arena, world, scale);
        DrawWorldFeedback(c, arena, world, scale);
        DrawWorldPopups(c, font, world, scale);
        DrawBottomLeft(c, font, view, scale, s);
        DrawPlayerFeedback(c, font, view, scale, arena, world, attractorIdx, s);
        // Orbital campaign owns its objective and two-phase boss bar. Do not draw the Area 1 banner over it.
        if (arena.Orbital == null) DrawTopCenter(c, font, view, scale, arena, world);
        DrawTopLeftCores(c, font, scale, s);
        DrawDraftCards(c, font, view, scale, s);
        DrawTopRightMinimap(c, view, scale, arena, world);
    }

    // =========================================================================
    // 1. BOTTOM-LEFT: Split Core Stability / Dark Essence Globe + 5-Slot Hotbar
    // =========================================================================
    private void DrawBottomLeft(Control c, Font font, Vector2 view, float sc, Singularity s)
    {
        float margin = 18f * sc;
        float orbDia = 108f * sc;
        float orbR = orbDia * 0.5f;
        Vector2 orbCenter = new(margin + orbR, view.Y - margin - orbR);

        double floor = Arena.CriticalMassFloor(s.TierIndex);
        double ceiling = ScaleTiers.FloorLog10Mass(s.TierIndex) + ScaleTiers.DecadesPerTier;
        float stabilityRatio = Mathf.Clamp((float)((s.Log10Mass - floor) / Math.Max(0.1, ceiling - floor)), 0f, 1f);

        double curLvlEss = Defs.EssenceForLevel(s.Level);
        double nextLvlEss = Defs.EssenceForLevel(s.Level + 1);
        float essenceRatio = Mathf.Clamp((float)((s.DarkEssence - curLvlEss) / Math.Max(1.0, nextLvlEss - curLvlEss)), 0f, 1f);

        DrawSplitOrb(c, orbCenter, orbR, stabilityRatio, essenceRatio, sc);

        float slotSize = 48f * sc;
        float slotGap = 6f * sc;
        float hotbarX = margin + orbDia + 12f * sc;
        float badgeH = 15f * sc;
        float badgeY = view.Y - margin - badgeH;
        float slotY = badgeY - 3f * sc - slotSize;
        int slots = SlotsShown;
        float hotbarW = slots * slotSize + (slots - 1) * slotGap;

        float xpH = 10f * sc;
        float xpY = slotY - 6f * sc - xpH;
        DrawXpStrip(c, font, new Vector2(hotbarX, xpY), hotbarW, xpH, essenceRatio, s.Level, sc);

        float buffSize = 22f * sc;
        float buffY = xpY - 6f * sc - buffSize;
        DrawStatusTray(c, new Vector2(hotbarX, buffY), buffSize, 5f * sc, s);

        string[] keys = _useControllerGlyphs ? KeycapPad : _slotKeys;
        for (int i = 0; i < slots; i++)
        {
            Rect2 slot = SlotRect(view, i);
            float sx = slot.Position.X;
            int icon = SkillShown(i);
            float remainSec = 0f, totalSec = 0f;
            if (icon <= 4) GetSlotCooldown(s, icon < 0 ? 0 : icon, out remainSec, out totalSec);
            DrawHotbarSlot(c, font, slot.Position, slotSize, icon, remainSec, totalSec, sc);

            float badgeW = 38f * sc;
            float bx = sx + (slotSize - badgeW) * 0.5f;
            Rect2 br = new(bx, badgeY, badgeW, badgeH);
            c.DrawRect(br, ColMetalDark, true);
            c.DrawRect(br, new Color(0.32f, 0.42f, 0.54f, 0.85f), false, 1f);
            int keyFont = Math.Max(9, Mathf.RoundToInt(10f * sc));
            c.DrawString(font, new Vector2(br.Position.X, br.Position.Y + badgeH - 3f * sc), keys[i], HorizontalAlignment.Center, (int)badgeW, keyFont, ColTextSilver);
        }
        if (!_useControllerGlyphs) DrawSlotTip(c, font, view, sc);
    }

    private static void GetSlotCooldown(Singularity s, int slotIdx, out float remainSec, out float totalSec)
    {
        switch (slotIdx)
        {
            case 0: // LMB / RT — Gravitational Lash
                remainSec = s.LashCooldownTicks / 60f;
                totalSec = MathF.Max(0.1f, Singularity.BaseLashCooldownTicks * s.Stats.CooldownMult / 60f);
                return;
            case 1: // RMB / LT — Slot 2 Kinetic Rail Hurl
                remainSec = s.Cooldowns[2] / 60f;
                totalSec = MathF.Max(0.5f, 360f * s.Stats.CooldownMult / 60f);
                return;
            case 2: // Space / RB — Slot 0 Phase-Shear Blink
                remainSec = s.Cooldowns[0] / 60f;
                totalSec = MathF.Max(0.5f, 180f * s.Stats.CooldownMult / 60f);
                return;
            case 3: // Q / LB — Slot 1 Implosion Pulse
                remainSec = s.Cooldowns[1] / 60f;
                totalSec = MathF.Max(0.5f, 300f * s.Stats.CooldownMult / 60f);
                return;
            default: // R / Y — Slot 3 Quasar Lance
                remainSec = s.Cooldowns[3] / 60f;
                totalSec = MathF.Max(1.0f, 1200f * s.Stats.CooldownMult / 60f);
                return;
        }
    }

    private void DrawSplitOrb(Control c, Vector2 center, float outerR, float leftRatio, float rightRatio, float sc)
    {
        float innerR = outerR - 8f * sc;
        c.DrawCircle(center + new Vector2(0f, 2f * sc), outerR + 3f * sc, ColMetalShadow);
        c.DrawCircle(center, outerR, ColMetalDark);
        c.DrawCircle(center, outerR - 2f * sc, ColMetalMid);
        c.DrawCircle(center, innerR + 2f * sc, ColMetalDark);
        c.DrawCircle(center, innerR, new Color(0.025f, 0.032f, 0.06f, 0.98f));

        float divHalf = 3.0f * sc;
        float fluidR = innerR - 1f;
        DrawHemisphere(c, center, fluidR, divHalf, leftRatio, true, ColHpDeep, ColHpMid, ColHpTop, ColHpWave, _leftOrbPoly, _leftOrbCols, _leftWaveLine);
        DrawHemisphere(c, center, fluidR, divHalf, rightRatio, false, ColManaDeep, ColManaMid, ColManaTop, ColManaWave, _rightOrbPoly, _rightOrbCols, _rightWaveLine);

        c.DrawRect(new Rect2(center.X - divHalf, center.Y - innerR, divHalf * 2f, innerR * 2f), new Color(0.045f, 0.048f, 0.095f, 0.98f), true);
        c.DrawCircle(center, 13f * sc, new Color(0.05f, 0.05f, 0.11f, 0.96f));
        c.DrawArc(center, 13f * sc, 0f, Mathf.Tau, 24, new Color(0.32f, 0.38f, 0.52f, 0.75f), 1.3f, true);
        c.DrawArc(center, innerR - 4f * sc, Mathf.Pi * 1.08f, Mathf.Pi * 1.46f, 16, new Color(0.95f, 0.98f, 1f, 0.48f), 2.5f * sc, true);
    }

    private void DrawHemisphere(
        Control c, Vector2 center, float r, float dividerHalf, float ratio, bool isLeft,
        Color deepCol, Color midCol, Color topCol, Color waveCol,
        Vector2[] poly, Color[] cols, Vector2[] waveLine)
    {
        if (ratio <= 0.015f) return;
        float yBot = Mathf.Sqrt(Mathf.Max(1f, r * r - dividerHalf * dividerHalf));
        float yLim = yBot - 1.2f;
        float ySurf = Mathf.Lerp(yLim, -yLim, Mathf.Clamp(ratio, 0.02f, 0.985f));
        float tBot = isLeft ? Mathf.Pi - Mathf.Asin(Mathf.Clamp(yBot / r, -0.995f, 0.995f)) : Mathf.Asin(Mathf.Clamp(yBot / r, -0.995f, 0.995f));
        float tSurf = isLeft ? Mathf.Pi - Mathf.Asin(Mathf.Clamp(ySurf / r, -0.995f, 0.995f)) : Mathf.Asin(Mathf.Clamp(ySurf / r, -0.995f, 0.995f));

        const int arcCount = 18;
        for (int i = 0; i < arcCount; i++)
        {
            float th = Mathf.Lerp(tBot, tSurf, i / (float)(arcCount - 1));
            float ox = Mathf.Cos(th) * r;
            float oy = Mathf.Sin(th) * r;
            if (isLeft && ox > -dividerHalf) ox = -dividerHalf;
            if (!isLeft && ox < dividerHalf) ox = dividerHalf;
            poly[i] = center + new Vector2(ox, oy);
            float hf = Mathf.Clamp((yLim - oy) / (2f * yLim), 0f, 1f);
            cols[i] = hf < 0.55f ? deepCol.Lerp(midCol, hf / 0.55f) : midCol.Lerp(topCol, (hf - 0.55f) / 0.45f);
        }

        float surfX = Mathf.Cos(tSurf) * r;
        if (isLeft && surfX > -dividerHalf) surfX = -dividerHalf;
        if (!isLeft && surfX < dividerHalf) surfX = dividerHalf;
        float divX = isLeft ? -dividerHalf : dividerHalf;
        waveLine[0] = center + new Vector2(surfX, ySurf);
        const int waveSteps = OrbPoints - arcCount;
        for (int j = 0; j < waveSteps; j++)
        {
            float t = (j + 1) / (float)waveSteps;
            float wx = Mathf.Lerp(surfX, divX, t);
            float wy = ySurf + Mathf.Sin(_elapsed * 3.3f + wx * 0.14f + (isLeft ? 0f : 1.7f)) * 1.4f * t;
            Vector2 pt = center + new Vector2(wx, wy);
            poly[arcCount + j] = pt;
            cols[arcCount + j] = topCol;
            waveLine[j + 1] = pt;
        }
        c.DrawPolygon(poly, cols);
        c.DrawPolyline(waveLine, waveCol, 1.5f, true);
    }

    private void DrawXpStrip(Control c, Font font, Vector2 pos, float w, float h, float ratio, int level, float sc)
    {
        Rect2 outer = new(pos, new Vector2(w, h));
        Rect2 inner = new(pos.X + 2f, pos.Y + 2f, w - 4f, h - 4f);
        c.DrawRect(outer, ColMetalDark, true);
        c.DrawRect(inner, ColRecessBg, true);
        float fw = inner.Size.X * ratio;
        if (fw > 1f)
        {
            _barPoly[0] = inner.Position;
            _barPoly[1] = new Vector2(inner.Position.X + fw, inner.Position.Y);
            _barPoly[2] = new Vector2(inner.Position.X + fw, inner.End.Y);
            _barPoly[3] = new Vector2(inner.Position.X, inner.End.Y);
            _barCols[0] = ColXpBright; _barCols[1] = ColXpBright; _barCols[2] = ColXpDeep; _barCols[3] = ColXpDeep;
            c.DrawPolygon(_barPoly, _barCols);
        }
        DrawBevel(c, outer, ColMetalBevelHi, ColMetalBevelLo);

        int lvIdx = Math.Clamp(level, 0, LevelTableSize - 1);
        int fs = Math.Max(10, Mathf.RoundToInt(11f * sc));
        Vector2 lp = new(pos.X + w - 48f * sc, pos.Y - 4f * sc);
        c.DrawStringOutline(font, lp, LevelStrings[lvIdx], HorizontalAlignment.Right, Mathf.RoundToInt(48f * sc), fs, 3, ColTextOutline);
        c.DrawString(font, lp, LevelStrings[lvIdx], HorizontalAlignment.Right, Mathf.RoundToInt(48f * sc), fs, ColTextCyan);
    }

    private static void DrawStatusTray(Control c, Vector2 pos, float sz, float gap, Singularity s)
    {
        float x = pos.X;
        if (s.AtpSurgeTicks > 0)
        {
            c.DrawRect(new Rect2(x, pos.Y, sz, sz), ColMetalDark, true);
            c.DrawCircle(new Vector2(x + sz * 0.5f, pos.Y + sz * 0.5f), sz * 0.28f, new Color(0.24f, 0.96f, 0.62f));
            x += sz + gap;
        }
        if (s.SurgeTicks > 0)
        {
            c.DrawRect(new Rect2(x, pos.Y, sz, sz), ColMetalDark, true);
            c.DrawCircle(new Vector2(x + sz * 0.5f, pos.Y + sz * 0.5f), sz * 0.28f, new Color(0.28f, 0.88f, 1.0f));
            x += sz + gap;
        }
        if (s.PhaseParryTicks > 0)
        {
            c.DrawRect(new Rect2(x, pos.Y, sz, sz), ColMetalDark, true);
            c.DrawCircle(new Vector2(x + sz * 0.5f, pos.Y + sz * 0.5f), sz * 0.28f, ColTextGold);
        }
    }

    private void DrawHotbarSlot(Control c, Font font, Vector2 pos, float size, int index, float cdRemain, float cdTotal, float sc)
    {
        Rect2 outer = new(pos, new Vector2(size, size));
        Rect2 inner = new(pos.X + 3f, pos.Y + 3f, size - 6f, size - 6f);
        Vector2 ctr = outer.GetCenter();
        c.DrawRect(outer, ColMetalDark, true);
        c.DrawRect(inner, ColRecessBg, true);

        float r = size * 0.34f;
        switch (index)
        {
            case IconMoveAttack:
            case IconMove:
                DrawWalkIcon(c, ctr, r, sc, index == IconMoveAttack);
                break;
            case IconEmpty:
                c.DrawLine(ctr + new Vector2(-r * 0.3f, 0f), ctr + new Vector2(r * 0.3f, 0f), ColMetalBevelHi, 2f * sc, true);
                c.DrawLine(ctr + new Vector2(0f, -r * 0.3f), ctr + new Vector2(0f, r * 0.3f), ColMetalBevelHi, 2f * sc, true);
                break;
            case 0: // Lash
                c.DrawLine(ctr + new Vector2(-r, r), ctr + new Vector2(r, -r), new Color(0.22f, 0.86f, 1.0f, 0.92f), 3.4f * sc, true);
                c.DrawCircle(ctr + new Vector2(r * 0.7f, -r * 0.7f), 3.2f * sc, Colors.White);
                break;
            case 1: // Rail Hurl
                c.DrawLine(ctr + new Vector2(-r, r * 0.8f), ctr + new Vector2(r, -r * 0.8f), new Color(0.76f, 0.35f, 1.0f, 0.94f), 4.0f * sc, true);
                c.DrawArc(ctr, r * 0.75f, 0.3f, 2.3f, 10, ColTextCyan, 1.5f, true);
                break;
            case 2: // Blink
                for (int k = 0; k < 16; k++)
                {
                    float t = k / 15f;
                    float rad = 2f + t * r;
                    float a = _elapsed * 1.4f + t * Mathf.Pi * 2.1f;
                    _spiralA[k] = ctr + new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad);
                    _spiralB[k] = ctr + new Vector2(Mathf.Cos(a + Mathf.Pi) * rad, Mathf.Sin(a + Mathf.Pi) * rad);
                }
                c.DrawPolyline(_spiralA, new Color(1.0f, 0.48f, 0.14f, 0.95f), 2.0f * sc, true);
                c.DrawPolyline(_spiralB, new Color(1.0f, 0.78f, 0.28f, 0.95f), 1.8f * sc, true);
                break;
            case 3: // Implosion
                c.DrawArc(ctr, r * 0.85f, 0f, Mathf.Tau, 20, new Color(0.28f, 0.95f, 0.62f, 0.92f), 2.0f * sc, true);
                c.DrawCircle(ctr, r * 0.35f, new Color(0.32f, 0.96f, 0.65f, 0.95f));
                break;
            default: // Quasar Lance
                c.DrawLine(ctr + new Vector2(r * 0.85f, -r * 0.85f), ctr + new Vector2(-r * 0.4f, r * 0.4f), new Color(1.0f, 0.56f, 0.14f, 0.94f), 5.0f * sc, true);
                c.DrawCircle(ctr + new Vector2(-r * 0.4f, r * 0.4f), 4.5f * sc, ColTextGold);
                break;
        }

        if (cdRemain > 0.05f && cdTotal > 0.01f)
        {
            float frac = Mathf.Clamp(cdRemain / cdTotal, 0f, 1f);
            float rw = (size - 6f) * 0.5f;
            float startA = -Mathf.Pi * 0.5f;
            float sweepA = Mathf.Tau * frac;
            _cdWedgePoly[0] = ctr;
            for (int k = 0; k <= 12; k++)
            {
                float a = startA + sweepA * (k / 12f);
                _cdWedgePoly[k + 1] = ctr + new Vector2(Mathf.Clamp(Mathf.Cos(a) * rw * 1.4f, -rw, rw), Mathf.Clamp(Mathf.Sin(a) * rw * 1.4f, -rw, rw));
            }
            c.DrawColoredPolygon(_cdWedgePoly, new Color(0.01f, 0.02f, 0.04f, 0.68f));
            int cdIdx = Math.Clamp(Mathf.RoundToInt(cdRemain * 10f), 0, CooldownTableSize - 1);
            int fs = Math.Max(11, Mathf.RoundToInt(13f * sc));
            Vector2 tp = new(pos.X, pos.Y + size * 0.65f);
            c.DrawStringOutline(font, tp, CooldownStrings[cdIdx], HorizontalAlignment.Center, (int)size, fs, 3, ColTextOutline);
            c.DrawString(font, tp, CooldownStrings[cdIdx], HorizontalAlignment.Center, (int)size, fs, ColTextSilver);
        }

        Color border = cdRemain > 0.05f ? ColMetalBevelHi : ColTextCyan;
        DrawBevel(c, outer, border, ColMetalBevelLo);
    }

    // =========================================================================
    // 2. TOP-CENTER: Live Objective Banner + Target Health Bar
    // =========================================================================
    private void DrawTopCenter(Control c, Font font, Vector2 view, float sc, Arena arena, GravityWorld world)
    {
        float cx = view.X * 0.5f;
        float topY = 12f * sc;
        float bannerW = 430f * sc;
        float bannerH = 26f * sc;
        Rect2 bannerRect = new(cx - bannerW * 0.5f, topY, bannerW, bannerH);

        c.DrawRect(bannerRect, new Color(0.025f, 0.038f, 0.072f, 0.88f), true);
        DrawBevel(c, bannerRect, new Color(0.32f, 0.78f, 0.94f, 0.85f), ColMetalBevelLo);

        string objText = arena.Abyss != null ? Area2Objective(arena) : arena.Stage switch
        {
            Area1Stage.BreachAnchors => AnchorObjectives[Math.Clamp(arena.BioAnchorsRemaining, 0, 3)],
            Area1Stage.HeartUnlocked => ObjectiveHeart,
            Area1Stage.RiftOpen => ObjectiveRift,
            _ => ObjectiveCleared,
        };
        int objFs = Math.Max(11, Mathf.RoundToInt(13f * sc));
        c.DrawStringOutline(font, new Vector2(bannerRect.Position.X, topY + bannerH - 7f * sc), objText, HorizontalAlignment.Center, (int)bannerW, objFs, 3, ColTextOutline);
        c.DrawString(font, new Vector2(bannerRect.Position.X, topY + bannerH - 7f * sc), objText, HorizontalAlignment.Center, (int)bannerW, objFs, (arena.Abyss != null ? arena.AbyssStage == Area2Stage.Cleared : arena.Stage >= Area1Stage.RiftOpen) ? ColTextCyan : ColTextGold);
        if (arena.Abyss != null) DrawDroneNotice(c, font, view, sc, arena.Abyss);

        if (TryFindTarget(arena, world, out string targetName, out float hpRatio, out byte armorPips))
        {
            float barW = 280f * sc;
            float barH = 14f * sc;
            float barY = topY + bannerH + 22f * sc;
            float barX = cx - barW * 0.5f;

            int lblFs = Math.Max(11, Mathf.RoundToInt(12f * sc));
            // As wide as the banner above, not the bar: the font stops shrinking at 11, so long names outgrow the bar on small screens.
            Vector2 lblAt = new(bannerRect.Position.X, barY - 4f * sc);
            c.DrawStringOutline(font, lblAt, targetName, HorizontalAlignment.Center, (int)bannerW, lblFs, 3, ColTextOutline);
            c.DrawString(font, lblAt, targetName, HorizontalAlignment.Center, (int)bannerW, lblFs, ColTextSilver);

            Rect2 outer = new(barX, barY, barW, barH);
            Rect2 inner = new(barX + 2f, barY + 2f, barW - 4f, barH - 4f);
            c.DrawRect(outer, ColMetalDark, true);
            c.DrawRect(inner, ColRecessBg, true);
            float fw = inner.Size.X * hpRatio;
            if (fw > 1f)
            {
                _barPoly[0] = inner.Position;
                _barPoly[1] = new Vector2(inner.Position.X + fw, inner.Position.Y);
                _barPoly[2] = new Vector2(inner.Position.X + fw, inner.End.Y);
                _barPoly[3] = new Vector2(inner.Position.X, inner.End.Y);
                _barCols[0] = ColHpTop; _barCols[1] = ColHpTop; _barCols[2] = ColHpDeep; _barCols[3] = ColHpDeep;
                c.DrawPolygon(_barPoly, _barCols);
            }
            DrawBevel(c, outer, ColMetalBevelHi, ColMetalBevelLo);

            if (armorPips > 0)
            {
                int pips = Math.Min((int)armorPips, 6);
                float pipW = 12f * sc;
                float pipGap = 4f * sc;
                float startX = cx - (pips * pipW + (pips - 1) * pipGap) * 0.5f;
                float pipY = barY + barH + 4f * sc;
                for (int p = 0; p < pips; p++)
                {
                    c.DrawRect(new Rect2(startX + p * (pipW + pipGap), pipY, pipW, 5f * sc), ColTextGold, true);
                }
            }
            else
            {
                DrawBossArmorBrokenHint(c, font, cx, barY + barH, sc, arena, world, targetName);
            }
        }
    }

    private static bool TryFindTarget(Arena arena, GravityWorld world, out string targetName, out float ratio, out byte armorPips)
    {
        NumVec2 playerPos = world.AttractorCount > 0 ? world.Attractors[0].Position : NumVec2.Zero;
        if (arena.Abyss != null) return TryFindAbyssTarget(arena, world, playerPos, out targetName, out ratio, out armorPips);
        int bestIdx = -1;
        float bestDistSq = 290f * 290f;

        // Prioritize awakened Mitotic Guardian or Daughters when in sanctum or engaged
        int daughterIdx = -1;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0) continue;
            if (b.VisualType == BioVisual.MitoticLeviathan && arena.Stage >= Area1Stage.HeartUnlocked)
            {
                targetName = "MITOTIC GUARDIAN";
                ratio = arena.GetSovereignIntegrity();
                armorPips = b.ArmorPlates;
                return true;
            }
            if (b.VisualType == BioVisual.MitoticDaughter && arena.Stage >= Area1Stage.HeartUnlocked && daughterIdx < 0)
            {
                daughterIdx = i;
            }
            if (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) continue;
            float dSq = NumVec2.DistanceSquared(b.Position, playerPos);
            if (b.Strain > 0.1f) dSq *= 0.35f;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        if (daughterIdx >= 0) bestIdx = daughterIdx;

        if (bestIdx < 0)
        {
            targetName = string.Empty;
            ratio = 0f;
            armorPips = 0;
            return false;
        }

        ref readonly var t = ref world.Bodies[bestIdx];
        targetName = t.VisualType switch
        {
            BioVisual.BioticGenerator => "BIO-ANCHOR CYST",
            BioVisual.MitoticDaughter => "MITOTIC DAUGHTER",
            BioVisual.CrawlingMite => "CHITIN MITE",
            BioVisual.FlagellateSwimmer => "FLAGELLATE SWIMMER",
            _ => "CELLULAR HAZARD",
        };
        ratio = Mathf.Clamp(1.0f - t.Strain * 0.45f, 0.12f, 1.0f);
        armorPips = t.ArmorPlates;
        return true;
    }

    // =========================================================================
    // 3. TOP-LEFT: Socketed Exotic Cores / LOWER-CENTER: live mutation choices
    // =========================================================================
    private void DrawTopLeftCores(Control c, Font font, float sc, Singularity s)
    {
        float margin = 16f * sc;
        float slotSz = 40f * sc;
        float gap = 8f * sc;
        for (int i = 0; i < Defs.CoreSockets; i++)
        {
            int coreId = s.CoreSockets[i];
            if (coreId < 0 || coreId >= Defs.Cores.Length) continue; // Empty sockets are not unexplained dark boxes.
            Rect2 r = new(margin + i * (slotSz + gap), margin, slotSz, slotSz);
            c.DrawRect(r, ColMetalDark, true);
            c.DrawRect(new Rect2(r.Position.X + 3f, r.Position.Y + 3f, slotSz - 6f, slotSz - 6f), new Color(0.10f, 0.24f, 0.38f, 0.95f), true);
            c.DrawCircle(r.GetCenter(), slotSz * 0.24f, ColTextCyan);
            int fs = Math.Max(9, Mathf.RoundToInt(10f * sc));
            c.DrawString(font, new Vector2(r.Position.X, r.Position.Y + slotSz - 6f * sc), CoreShortNames[coreId], HorizontalAlignment.Center, (int)slotSz, fs, ColTextGold);
            DrawBevel(c, r, ColTextCyan, ColMetalBevelLo);
        }
    }

    private static float DraftScale(Vector2 view) => Mathf.Clamp(view.X / 1280f, 1f, 1.5f);

    private static Rect2 DraftCardRect(Vector2 view, float hudScale, int index)
    {
        float ui = DraftScale(view);
        float gap = 12f * ui;
        float width = MathF.Min(282f * ui, (view.X - 48f * ui - gap * 2f) / 3f);
        float height = 142f * ui;
        // Above the hotbar, below the camera-focused singularity. A separate
        // draft scale keeps the cards legible at the Deck/720p size.
        float bottom = view.Y - MathF.Max(90f, 145f * hudScale);
        float left = (view.X - 3f * width - 2f * gap) * .5f;
        return new Rect2(left + index * (width + gap), bottom - height, width, height);
    }

    private static Color DraftCategoryColor(MutationTag tag) => tag switch
    {
        MutationTag.Gravity => new Color(.46f, .75f, 1f),
        MutationTag.Spin => new Color(1f, .77f, .31f),
        MutationTag.Mobility => new Color(.42f, .96f, .95f),
        MutationTag.Economy => new Color(.43f, .96f, .60f),
        _ => new Color(1f, .49f, .63f),
    };

    private static void DrawDraftCategoryIcon(Control c, Vector2 center, float ui, MutationTag tag, Color tint)
    {
        float r = 10f * ui, lw = 2f * ui;
        switch (tag)
        {
            case MutationTag.Gravity:
                c.DrawArc(center, r, 0f, MathF.Tau, 24, tint, lw, true);
                c.DrawCircle(center, 3.6f * ui, tint);
                c.DrawLine(center + new Vector2(-r, 0f), center + new Vector2(-4f * ui, 0f), tint, lw, true);
                c.DrawLine(center + new Vector2(r, 0f), center + new Vector2(4f * ui, 0f), tint, lw, true);
                break;
            case MutationTag.Spin:
                c.DrawArc(center, r, .3f, MathF.Tau - .5f, 24, tint, lw, true);
                c.DrawLine(center + new Vector2(r, -4f * ui), center + new Vector2(r + 4f * ui, 3f * ui), tint, lw, true);
                c.DrawLine(center + new Vector2(r, -4f * ui), center + new Vector2(3f * ui, -5f * ui), tint, lw, true);
                c.DrawCircle(center, 3f * ui, tint);
                break;
            case MutationTag.Mobility:
                for (int i = 0; i < 2; i++)
                {
                    float x = (i * 8f - 7f) * ui;
                    c.DrawLine(center + new Vector2(x, -8f * ui), center + new Vector2(x + 7f * ui, 0f), tint, lw, true);
                    c.DrawLine(center + new Vector2(x + 7f * ui, 0f), center + new Vector2(x, 8f * ui), tint, lw, true);
                }
                break;
            case MutationTag.Economy:
                c.DrawArc(center - new Vector2(0f, 4f * ui), 7f * ui, 0f, MathF.Tau, 20, tint, lw, true);
                c.DrawArc(center + new Vector2(0f, 4f * ui), 7f * ui, 0f, MathF.Tau, 20, tint, lw, true);
                break;
            default:
                Vector2 a = center + new Vector2(-9f * ui, -8f * ui), b = center + new Vector2(9f * ui, -8f * ui);
                Vector2 l = center + new Vector2(-7f * ui, 5f * ui), rr = center + new Vector2(7f * ui, 5f * ui);
                Vector2 tip = center + new Vector2(0f, 11f * ui);
                c.DrawLine(a, b, tint, lw, true); c.DrawLine(a, l, tint, lw, true);
                c.DrawLine(b, rr, tint, lw, true); c.DrawLine(l, tip, tint, lw, true); c.DrawLine(rr, tip, tint, lw, true);
                break;
        }
    }

    private void DrawDraftCards(Control c, Font font, Vector2 view, float sc, Singularity s)
    {
        if (!s.DraftOpen) return;
        float ui = DraftScale(view);
        int text = Math.Max(18, Mathf.RoundToInt(18f * ui));
        int title = Math.Max(20, Mathf.RoundToInt(20f * ui));
        Rect2 first = DraftCardRect(view, sc, 0);
        float fullWidth = DraftCardRect(view, sc, 2).End.X - first.Position.X;
        c.DrawStringOutline(font, new Vector2(first.Position.X, first.Position.Y - 10f * ui),
            "CHOOSE A MUTATION • LIVE", HorizontalAlignment.Center, (int)fullWidth, text, 4, ColTextOutline);
        c.DrawString(font, new Vector2(first.Position.X, first.Position.Y - 10f * ui),
            "CHOOSE A MUTATION • LIVE", HorizontalAlignment.Center, (int)fullWidth, text, ColTextGold);
        string[] keys = _useControllerGlyphs ? DraftKeysPad : DraftKeysKbm;
        for (int i = 0; i < 3; i++)
        {
            int id = Math.Clamp(s.DraftChoices[i], 0, Defs.Mutations.Length - 1);
            var tag = Defs.Mutations[id].Tag;
            Color accent = DraftCategoryColor(tag);
            Rect2 card = DraftCardRect(view, sc, i);
            c.DrawRect(new Rect2(card.Position + new Vector2(3f * ui, 4f * ui), card.Size), ColMetalShadow, true);
            c.DrawRect(card, new Color(.035f, .052f, .09f, .97f), true);
            c.DrawRect(new Rect2(card.Position, new Vector2(card.Size.X, 4f * ui)), accent);
            DrawBevel(c, card, accent, ColMetalBevelLo);
            DrawDraftCategoryIcon(c, card.Position + new Vector2(20f * ui, 22f * ui), ui, tag, accent);
            c.DrawString(font, card.Position + new Vector2(36f * ui, 28f * ui), MutationTags[id],
                HorizontalAlignment.Left, (int)(card.Size.X - 145f * ui), text, accent);
            Rect2 key = new(card.End.X - 106f * ui, card.Position.Y + 9f * ui, 96f * ui, 25f * ui);
            c.DrawRect(key, ColMetalMid, true); c.DrawRect(key, accent, false, 1f);
            c.DrawString(font, key.Position + new Vector2(0f, 19f * ui), keys[i],
                HorizontalAlignment.Center, (int)key.Size.X, text, ColTextSilver);
            c.DrawString(font, card.Position + new Vector2(12f * ui, 53f * ui), MutationTitles[id],
                HorizontalAlignment.Left, (int)(card.Size.X - 24f * ui), title, ColTextSilver);
            c.DrawLine(card.Position + new Vector2(12f * ui, 61f * ui), new Vector2(card.End.X - 12f * ui, card.Position.Y + 61f * ui), ColMetalMid, ui);
            string[] effects = MutationEffects[id];
            for (int row = 0; row < effects.Length; row++)
            {
                float y = (82f + row * 22f) * ui;
                c.DrawCircle(card.Position + new Vector2(15f * ui, y - 6f * ui), 2.5f * ui, accent);
                c.DrawString(font, card.Position + new Vector2(24f * ui, y), effects[row],
                    HorizontalAlignment.Left, (int)(card.Size.X - 36f * ui), text, ColTextSilver);
            }
        }
    }

    // The explicit capture-only audit checks the actual layout constants and
    // fonts for all choices at both requested sizes, not just the sampled draft.
    public void AuditDraftCards(Vector2 view)
    {
        float ui = DraftScale(view);
        float sc = Mathf.Clamp(Mathf.Min(view.X / 1920f, view.Y / 1080f), .68f, 1.15f);
        Font font = ThemeDB.FallbackFont;
        int text = Math.Max(18, Mathf.RoundToInt(18f * ui)), title = Math.Max(20, Mathf.RoundToInt(20f * ui));
        Rect2 card = DraftCardRect(view, sc, 0);
        Rect2 last = DraftCardRect(view, sc, 2);
        if (card.Position.X < 0f || last.End.X > view.X || card.Position.Y < view.Y * .62f || card.End.Y > view.Y - 90f)
            throw new InvalidOperationException("D36 draft bounds overlap central or bottom HUD.");
        for (int id = 0; id < MutationTitles.Length; id++)
        {
            if (font.GetStringSize(MutationTitles[id], HorizontalAlignment.Left, -1, title).X > card.Size.X - 24f * ui)
                throw new InvalidOperationException("D36 title overflow: " + MutationTitles[id]);
            if (font.GetStringSize(MutationTags[id], HorizontalAlignment.Left, -1, text).X > card.Size.X - 145f * ui)
                throw new InvalidOperationException("D36 category overflow: " + MutationTags[id]);
            foreach (string effect in MutationEffects[id])
                if (font.GetStringSize(effect, HorizontalAlignment.Left, -1, text).X > card.Size.X - 36f * ui)
                    throw new InvalidOperationException("D36 effect overflow: " + effect);
            if (MutationEffects[id].Length > 3) throw new InvalidOperationException("D36 too many effect lines.");
        }
        foreach (string key in DraftKeysKbm)
            if (font.GetStringSize(key, HorizontalAlignment.Left, -1, text).X > 96f * ui)
                throw new InvalidOperationException("D36 keyboard label overflow.");
        foreach (string key in DraftKeysPad)
            if (font.GetStringSize(key, HorizontalAlignment.Left, -1, text).X > 96f * ui)
                throw new InvalidOperationException("D36 controller label overflow.");
        GD.Print($"D36 AUDIT PASS view={view} cards={card}...{last} text={text}px title={title}px mutations={MutationTitles.Length} keys=KEY 1/2/3,D-PAD LEFT/UP/RIGHT");
    }

    // =========================================================================
    // 4. TOP-RIGHT: 1.85:1 Rectangular 120m x 64m Stadium Minimap
    // =========================================================================
    private void DrawTopRightMinimap(Control c, Vector2 view, float sc, Arena arena, GravityWorld world)
    {
        float margin = 16f * sc;
        float mapW = 296f * sc;
        float mapH = mapW / 1.85f; // 160 * sc (1.85:1 matching 120m x 64m)
        Rect2 outer = new(view.X - margin - mapW, margin, mapW, mapH);
        Rect2 inner = new(outer.Position.X + 5f * sc, outer.Position.Y + 5f * sc, mapW - 10f * sc, mapH - 10f * sc);

        c.DrawRect(new Rect2(outer.Position.X - 2f, outer.Position.Y - 2f, mapW + 4f, mapH + 4f), ColMetalShadow, true);
        c.DrawRect(outer, ColMapBackdrop, true);

        if (arena.Abyss != null)
        {
            DrawAbyssMap(c, inner, sc, arena, world, world.AttractorCount > 0 ? world.Attractors[0].Position : NumVec2.Zero);
            DrawBevel(c, outer, ColMetalBevelHi, ColMetalBevelLo);
            return;
        }

        // Abyssal Chasm cutouts
        DrawChasmBox(c, inner, new Vector2(-110f, -110f), new Vector2(130f, 52f));
        DrawChasmBox(c, inner, new Vector2(-90f, 110f), new Vector2(130f, 52f));
        DrawChasmBox(c, inner, new Vector2(115f, 0f), new Vector2(50f, 210f));

        // Topology polylines (stadium border, basalt ribs, bridge splines)
        for (int i = 0; i < _polylineCount; i++)
        {
            Vector2[] wp = _worldPolylines[i];
            Vector2[] sp = _screenPolylines[i];
            for (int k = 0; k < wp.Length; k++)
                sp[k] = SimToMinimap(wp[k], inner);
            c.DrawPolyline(sp, ColMapContourGlow, 3.0f, true);
            c.DrawPolyline(sp, ColMapContourLine, 1.3f, true);
        }

        // Dynamic Crystal Gates & East Containment Seal
        int eastSealIdx = arena.StadiumMap?.EastSealWallIndex ?? -1;
        for (int w = 0; w < world.WallCount; w++)
        {
            ref readonly var wall = ref world.Walls[w];
            if (wall.Broken != 0 || wall.Kind == WallKind.SolidBasalt && w != eastSealIdx) continue;
            Vector2 a = SimToMinimap(new Vector2(wall.Start.X, wall.Start.Y), inner);
            Vector2 b = SimToMinimap(new Vector2(wall.End.X, wall.End.Y), inner);
            Color wCol = w == eastSealIdx ? new Color(1.0f, 0.34f, 0.24f, 0.92f) : new Color(0.28f, 0.92f, 1.0f, 0.92f);
            c.DrawLine(a, b, wCol, w == eastSealIdx ? 2.4f : 2.0f, true);
        }

        // Live Bodies on minimap (Bio-Anchors, Boss, Mites, Swimmers)
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) continue;
            Vector2 mp = SimToMinimap(new Vector2(b.Position.X, b.Position.Y), inner);
            switch (b.VisualType)
            {
                case BioVisual.BioticGenerator:
                    float dr = 4.6f * sc;
                    _diamondPoly[0] = mp + new Vector2(0f, -dr);
                    _diamondPoly[1] = mp + new Vector2(dr, 0f);
                    _diamondPoly[2] = mp + new Vector2(0f, dr);
                    _diamondPoly[3] = mp + new Vector2(-dr, 0f);
                    c.DrawColoredPolygon(_diamondPoly, ColTextGold);
                    break;
                case BioVisual.MitoticLeviathan:
                case BioVisual.MitoticDaughter:
                    c.DrawCircle(mp, 5.2f * sc, new Color(0.88f, 0.32f, 1.0f, 0.95f));
                    break;
                case BioVisual.CrawlingMite:
                    c.DrawCircle(mp, 2.2f * sc, new Color(1.0f, 0.45f, 0.18f, 0.92f));
                    break;
                case BioVisual.FlagellateSwimmer:
                    c.DrawCircle(mp, 2.3f * sc, new Color(0.36f, 0.98f, 0.56f, 0.92f));
                    break;
            }
        }

        // East Cellular Rift marker
        NumVec2 riftCenter = arena.StadiumMap?.RiftCenter ?? CellularStadiumGenerator.DefaultRiftCenter;
        Vector2 rp = SimToMinimap(new Vector2(riftCenter.X, riftCenter.Y), inner);
        Color riftCol = arena.Stage >= Area1Stage.RiftOpen ? ColTextCyan : new Color(0.35f, 0.58f, 0.72f, 0.65f);
        c.DrawArc(rp, 5.2f * sc, 0f, Mathf.Tau, 16, riftCol, 1.6f, true);

        // Player Singularity marker
        if (world.AttractorCount > 0)
        {
            Vector2 pp = SimToMinimap(new Vector2(world.Attractors[0].Position.X, world.Attractors[0].Position.Y), inner);
            c.DrawCircle(pp, 4.5f * sc, new Color(1.0f, 0.88f, 0.36f, 0.35f));
            c.DrawCircle(pp, 2.6f * sc, Colors.White);
        }

        DrawBevel(c, outer, ColMetalBevelHi, ColMetalBevelLo);
    }

    private void DrawChasmBox(Control c, Rect2 inner, Vector2 simCenter, Vector2 simHalf)
    {
        _chasmPoly[0] = SimToMinimap(simCenter - simHalf, inner);
        _chasmPoly[1] = SimToMinimap(new Vector2(simCenter.X + simHalf.X, simCenter.Y - simHalf.Y), inner);
        _chasmPoly[2] = SimToMinimap(simCenter + simHalf, inner);
        _chasmPoly[3] = SimToMinimap(new Vector2(simCenter.X - simHalf.X, simCenter.Y + simHalf.Y), inner);
        c.DrawColoredPolygon(_chasmPoly, new Color(0.01f, 0.015f, 0.035f, 0.85f));
    }

    private static Vector2 SimToMinimap(Vector2 simPos, Rect2 inner)
    {
        float nx = Mathf.Clamp((simPos.X + SimHalfW) / (SimHalfW * 2f), 0.02f, 0.98f);
        float ny = Mathf.Clamp((simPos.Y + SimHalfH) / (SimHalfH * 2f), 0.02f, 0.98f);
        return new Vector2(inner.Position.X + nx * inner.Size.X, inner.Position.Y + ny * inner.Size.Y);
    }

    // =========================================================================
    // 5. WORLD POPUPS & VICTORY OVERLAY
    // =========================================================================
    private bool ReserveFeedbackRect(Rect2 rect)
    {
        for (int i = 0; i < _feedbackRectCount; i++)
            if (_feedbackRects[i].Intersects(rect)) return false;
        if (_feedbackRectCount >= _feedbackRects.Length) return false;
        _feedbackRects[_feedbackRectCount++] = rect;
        return true;
    }

    private void DrawWorldFeedback(Control c, Arena arena, GravityWorld world, float sc)
    {
        _feedbackRectCount = 0;
        DrawnHitBars = DrawnHitFlashes = DrawnDamageNumbers = 0;
        if (_cam == null || !GodotObject.IsInstanceValid(_cam)) return;
        for (int i = 0; i < MaxHitTargets; i++)
        {
            ref var hit = ref _hitTargets[i];
            if (!hit.Active) continue;
            if (!IsLiveTarget(world, hit.Index, hit.EntityId, hit.VisualType)) { hit.Active = false; continue; }
            ref readonly var b = ref world.Bodies[hit.Index];
            float scale = arena.Orbital == null ? IsometricStadiumRenderer.SimToWorldScale : 1f;
            float elev = world.SampleElevation(b.Position) * scale;
            bool boss = arena.Abyss != null ? hit.Index == AbyssalCampaign.BossBodyIndex : b.VisualType == BioVisual.MitoticLeviathan;
            float height = boss ? 2.6f : arena.Abyss != null ? 1f : b.VisualType == BioVisual.BioticGenerator ? 1.25f : .8f;
            var wp = new Vector3(b.Position.X * scale, elev + height, b.Position.Y * scale);
            if (_cam.IsPositionBehind(wp)) continue;
            Vector2 sp = _cam.UnprojectPosition(wp);
            if (sp.X < 0f || sp.X > c.Size.X || sp.Y < 0f || sp.Y > c.Size.Y) continue;
            float flash = MathF.Max(0f, 1f - hit.FlashAge / HitFlashSeconds);
            if (flash > 0f)
            {
                float r = (boss ? 65f : 22f) * sc * (1f + .45f * (1f - flash));
                c.DrawCircle(sp, r * .72f, new Color(1f, .80f, .36f, flash * .24f));
                c.DrawArc(sp, r, 0f, Mathf.Tau, 28, new Color(1f, .94f, .65f, flash), 3f * sc, true);
                for (int ray = 0; ray < 4; ray++)
                {
                    float a = Mathf.Pi * .25f + ray * Mathf.Pi * .5f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    c.DrawLine(sp + dir * r, sp + dir * (r + 9f * sc), new Color(1f, .7f, .28f, flash), 2f * sc, true);
                }
                DrawnHitFlashes++;
            }
            float w = (boss ? 94f : 62f) * sc;
            float h = 7f * sc;
            var bar = new Rect2(sp.X - w * .5f, sp.Y - (boss ? 76f : 38f) * sc, w, h + 6f * sc);
            if (!ReserveFeedbackRect(bar.Grow(3f * sc))) continue;
            // Same existing health proxy as the target HUD; the boss has
            // authoritative sovereign integrity, and gold pips are actual armor.
            float ratio = boss ? arena.GetSovereignIntegrity() : Mathf.Clamp(1f - b.Strain * .45f, .12f, 1f);
            float opacity = Mathf.Clamp((HitBarSeconds - hit.Age) * 4f, 0f, 1f);
            c.DrawRect(new Rect2(bar.Position - Vector2.One, new Vector2(w + 2f, h + 2f)), new Color(.02f, .03f, .05f, opacity), true);
            c.DrawRect(new Rect2(bar.Position, new Vector2(w, h)), new Color(.09f, .05f, .07f, opacity), true);
            c.DrawRect(new Rect2(bar.Position, new Vector2(w * ratio, h)), new Color(.96f, .24f, .20f, opacity), true);
            int pips = Math.Min((int)b.ArmorPlates, 6);
            for (int pip = 0; pip < pips; pip++)
                c.DrawRect(new Rect2(bar.Position.X + pip * 8f * sc, bar.Position.Y + h + 2f * sc, 6f * sc, 3f * sc), new Color(1f, .81f, .28f, opacity), true);
            DrawnHitBars++;
        }
    }

    private void DrawWorldPopups(Control c, Font font, GravityWorld world, float sc)
    {
        if (_cam == null || !GodotObject.IsInstanceValid(_cam)) return;
        for (int i = 0; i < MaxPopups; i++)
        {
            ref readonly var p = ref _popups[i];
            if (!p.Active) continue;
            int fs = Math.Max(12, Mathf.RoundToInt((p.IsDamage ? 19f : 14f) * sc));
            float t = p.Age / p.MaxAge;
            float scale = world.Orbital == null ? IsometricStadiumRenderer.SimToWorldScale : 1f;
            float elevM = world.SampleElevation(p.SimPos) * scale;
            Vector3 wp = new(p.SimPos.X * scale, elevM + 1.6f + t * 1.8f, p.SimPos.Y * scale);
            if (_cam.IsPositionBehind(wp)) continue;
            Vector2 sp = _cam.UnprojectPosition(wp);
            if (sp.X < 0f || sp.X > c.Size.X || sp.Y < 0f || sp.Y > c.Size.Y) continue;
            // Reserve generous fixed-width text boxes. If all lanes are occupied,
            // drop a visual rather than draw an overlapping unreadable number.
            float width = (p.IsDamage ? 164f : 140f) * sc;
            float height = fs + 10f * sc;
            float x = Mathf.Clamp(sp.X - width * .5f, 4f, MathF.Max(4f, c.Size.X - width - 4f));
            bool placed = false;
            Rect2 rect = default;
            for (int lane = 0; lane < 6; lane++)
            {
                float y = sp.Y - height - lane * (height + 3f * sc);
                if (y < 95f * sc) y = sp.Y + lane * (height + 3f * sc);
                if (y + height > c.Size.Y - 70f * sc) continue;
                rect = new Rect2(x, y, width, height);
                if (ReserveFeedbackRect(rect)) { placed = true; break; }
            }
            if (!placed) continue;
            Color col = new(p.Tint.R, p.Tint.G, p.Tint.B, 1f - t);
            Color outCol = new(0f, 0f, 0f, 1f - t);
            Vector2 baseline = rect.Position + new Vector2(0f, fs + 2f * sc);
            c.DrawStringOutline(font, baseline, p.Text, HorizontalAlignment.Center, width, fs, 4, outCol);
            c.DrawString(font, baseline, p.Text, HorizontalAlignment.Center, width, fs, col);
            if (p.IsDamage) DrawnDamageNumbers++;
        }
    }

    private void BuildVictoryOverlay()
    {
        var root = new ColorRect
        {
            Name = "Area1VictoryOverlay",
            Color = new Color(0.015f, 0.025f, 0.055f, 0.82f),
            Visible = false,
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(720, 340) };
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 36);
        margin.AddThemeConstantOverride("margin_right", 36);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 20);
        margin.AddChild(vbox);

        var title = _victoryTitleLabel = new Label
        {
            Text = ObjectiveCleared,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", ColTextCyan);
        vbox.AddChild(title);

        _victoryStatsLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _victoryStatsLabel.AddThemeFontSizeOverride("font_size", 20);
        vbox.AddChild(_victoryStatsLabel);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(row);

        var replayBtn = new Button { Text = "Play Again", CustomMinimumSize = new Vector2(220, 48) };
        replayBtn.AddThemeFontSizeOverride("font_size", 20);
        replayBtn.Pressed += () => ReplayArea1Requested?.Invoke();
        row.AddChild(replayBtn);

        var titleBtn = new Button { Text = "Return to Title", CustomMinimumSize = new Vector2(220, 48) };
        titleBtn.AddThemeFontSizeOverride("font_size", 20);
        titleBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        row.AddChild(titleBtn);

        AddChild(root);
        _victoryOverlay = root;
    }

    private void ShowVictoryOverlay()
    {
        if (_victoryOverlay == null || _victoryStatsLabel == null || _host == null || _host.Singularities.Count <= _playerId) return;
        var s = _host.Singularities[_playerId];
        if (_victoryTitleLabel != null) _victoryTitleLabel.Text = _host.ClearedArea >= 2 ? VictoryArea2 : ObjectiveCleared;
        float sec = _host.Tick / 60f;
        _victoryStatsLabel.Text = $"Time: {sec:0.0}s   |   Level: {s.Level}   |   Matter Devoured: {s.ConsumedCount}\nExotic Cores Socketed: {CountCores(s)}/3   |   Mutations: {s.MutationCount}";
        _victoryOverlay.Visible = true;
    }

    private static int CountCores(Singularity s)
    {
        int n = 0;
        for (int i = 0; i < Defs.CoreSockets; i++)
            if (s.CoreSockets[i] >= 0) n++;
        return n;
    }

    private static void DrawBevel(Control c, Rect2 r, Color hi, Color lo)
    {
        c.DrawLine(r.Position, new Vector2(r.End.X, r.Position.Y), hi, 1.4f);
        c.DrawLine(r.Position, new Vector2(r.Position.X, r.End.Y), hi, 1.4f);
        c.DrawLine(new Vector2(r.Position.X, r.End.Y), r.End, lo, 1.5f);
        c.DrawLine(new Vector2(r.End.X, r.Position.Y), r.End, lo, 1.5f);
    }

    private static string[] BuildCooldownTable()
    {
        var table = new string[CooldownTableSize];
        Span<char> chars = stackalloc char[3];
        chars[1] = '.';
        for (int i = 0; i < CooldownTableSize; i++)
        {
            chars[0] = (char)('0' + (i / 10));
            chars[2] = (char)('0' + (i % 10));
            table[i] = new string(chars);
        }
        return table;
    }

    private static string[] BuildLevelTable()
    {
        var t = new string[LevelTableSize];
        for (int i = 0; i < LevelTableSize; i++) t[i] = $"LV {i}";
        return t;
    }

    private static string[] BuildMutationTitles()
    {
        var t = new string[Defs.Mutations.Length];
        for (int i = 0; i < t.Length; i++) t[i] = Defs.Mutations[i].Name;
        return t;
    }

    private static string[] BuildMutationTags()
    {
        var t = new string[Defs.Mutations.Length];
        for (int i = 0; i < t.Length; i++) t[i] = Defs.Mutations[i].Tag.ToString().ToUpperInvariant();
        return t;
    }

    private static string[][] BuildMutationEffects()
    {
        var t = new string[Defs.Mutations.Length][];
        for (int i = 0; i < t.Length; i++)
        {
            var def = Defs.Mutations[i];
            string effects = HudOverlay.Describe(def.Mods);
            if (def.Tag == MutationTag.Defense) effects += $", {Defs.SynergyCardCount(def.Tag)} cards unlock synergy";
            t[i] = effects.Split(", ", StringSplitOptions.RemoveEmptyEntries);
        }
        return t;
    }
}
