using System;
using System.Collections.Generic;
using Godot;

namespace Accretion.Game;

/// <summary>
/// Crisp vector-rendered ARPG HUD for the Beauty Corner vertical slice (Game/scenes/BeautyCorner.tscn).
/// Renders exactly 4 anchored clusters on a single dedicated CanvasLayer draw surface (Layer = 2)
/// with zero per-frame heap allocations inside _Process / _Draw / UpdateHudState.
/// </summary>
public partial class BeautyArpgHud : CanvasLayer
{
    private const int MaxMinimapEnemies = 64;
    private const int MaxCavernPolylines = 32;
    private const int OrbPolygonPointCount = 28;
    private const int OrbWavePointCount = 11;
    private const int CooldownTableSize = 100;

    private const float WorldMinX = -10.2f;
    private const float WorldMaxX = 10.2f;
    private const float WorldMinY = -5.5f;
    private const float WorldMaxY = 5.5f;
    private static readonly Vector2 VortexWorldPos = new(3.8f, 0.3f);

    private static readonly string[] SlotKeyLabels = { "01", "02", "03", "04", "05" };
    private const string TargetHealthLabel = "Target Health";
    private const string CollapsedTitle = "SINGULARITY COLLAPSED";
    private const string GodModeTag = "GOD MODE (F6)";
    private const string ShieldedTag = "SHIELDED";
    private const int CollapseCountdownSteps = 31; // 0.0 .. 3.0 s in 0.1 s steps
    private static readonly string[] CollapseCountdownStrings = BuildCollapseCountdownTable();
    private static readonly Color ColDamageVignette = new(0.85f, 0.04f, 0.08f, 1.0f);
    private const string ControlsHintInteractive = "LMB / WASD: Move Vortex  |  Click: Target  |  1-5 / Q-E-R-T / RMB: Cast  |  Wheel: Zoom  |  F1: Clay  |  F5: Demo  |  Tab: Hide";
    private const string ControlsHintShowcase = "AUTO-SHOWCASE  |  WASD: Parallax  |  F1: Clay  |  F2-F4: Layers  |  F5: Play Mode  |  H: HUD  |  Tab: Hide";
    private static readonly string[] CooldownStrings = BuildCooldownTable();

    // Pre-allocated color palette (no allocations at runtime)
    private static readonly Color ColTextSilver = new(0.90f, 0.93f, 0.97f, 0.98f);
    private static readonly Color ColTextOutline = new(0.02f, 0.03f, 0.05f, 0.95f);
    private static readonly Color ColTextKey = new(0.82f, 0.87f, 0.93f, 0.95f);
    private static readonly Color ColTextCooldown = new(0.98f, 0.98f, 1.00f, 0.98f);

    private static readonly Color ColMetalShadow = new(0.02f, 0.03f, 0.05f, 0.72f);
    private static readonly Color ColMetalDark = new(0.06f, 0.08f, 0.12f, 0.96f);
    private static readonly Color ColMetalMid = new(0.16f, 0.21f, 0.27f, 0.98f);
    private static readonly Color ColMetalBevelHi = new(0.45f, 0.54f, 0.65f, 0.95f);
    private static readonly Color ColMetalBevelLo = new(0.10f, 0.14f, 0.19f, 0.95f);
    private static readonly Color ColRecessBg = new(0.035f, 0.048f, 0.075f, 0.95f);

    // Split orb colors (#D92028 -> #FF4D38, #0D72D6 -> #38D8FF)
    private static readonly Color ColHpDeep = new(0.56f, 0.05f, 0.08f, 0.98f);
    private static readonly Color ColHpMid = new(0.851f, 0.125f, 0.157f, 0.98f);
    private static readonly Color ColHpTop = new(1.000f, 0.302f, 0.220f, 0.98f);
    private static readonly Color ColHpWave = new(1.000f, 0.620f, 0.440f, 0.95f);

    private static readonly Color ColManaDeep = new(0.03f, 0.24f, 0.58f, 0.98f);
    private static readonly Color ColManaMid = new(0.051f, 0.447f, 0.839f, 0.98f);
    private static readonly Color ColManaTop = new(0.220f, 0.847f, 1.000f, 0.98f);
    private static readonly Color ColManaWave = new(0.680f, 0.950f, 1.000f, 0.95f);

    private static readonly Color ColXpDeep = new(0.06f, 0.44f, 0.52f, 0.95f);
    private static readonly Color ColXpBright = new(0.24f, 0.92f, 0.86f, 0.98f);
    private static readonly Color ColGoldTick = new(1.00f, 0.86f, 0.36f, 0.98f);

    private static readonly Color ColMapBackdrop = new(0.03f, 0.045f, 0.085f, 0.88f);
    private static readonly Color ColMapContourGlow = new(0.20f, 0.36f, 0.44f, 0.52f);
    private static readonly Color ColMapContourLine = new(0.42f, 0.64f, 0.72f, 0.78f);
    private static readonly Color ColMapTick = new(0.36f, 0.78f, 0.88f, 0.88f);
    private static readonly Color ColEnemyMiteGlow = new(1.00f, 0.32f, 0.14f, 0.45f);
    private static readonly Color ColEnemyMiteCore = new(1.00f, 0.48f, 0.24f, 0.98f);
    private static readonly Color ColEnemyFlagGlow = new(0.28f, 0.94f, 0.36f, 0.45f);
    private static readonly Color ColEnemyFlagCore = new(0.58f, 1.00f, 0.46f, 0.98f);

    // Simulation-driven HUD state
    private float _timelineTime;
    private float _targetHpRatio = 0.82f;
    private float _hpRatio = 0.78f;
    private float _manaRatio = 0.84f;
    private readonly Vector2[] _enemyWorldPositions = new Vector2[MaxMinimapEnemies];
    private readonly int[] _enemyTypes = new int[MaxMinimapEnemies];
    private int _enemyCount;

    // Interactive mode state (zero allocations)
    private bool _useLiveCooldowns;
    private readonly float[] _liveCdRemain = new float[5];
    private readonly float[] _liveCdDuration = { 0.45f, 2.8f, 5.0f, 6.0f, 7.5f };
    private readonly Rect2[] _slotRects = new Rect2[5];
    private int _hoveredSlot = -1;
    private Vector2 _vortexMinimapWorldPos = VortexWorldPos;
    private bool _showCursorReticle;
    private Vector2 _cursorScreenPos;
    private bool _cursorHoveringEnemy;
    private float _cursorClickPulse;
    private bool _showControlsHint;
    private bool _interactivePlayActive;
    private float _damageFlash;
    private float _collapseRemaining;
    private float _invulnRemaining;
    private bool _godMode;

    // Pre-allocated minimap polyline buffers (populated during Init only)
    private readonly Vector2[][] _worldPolylines = new Vector2[MaxCavernPolylines][];
    private readonly Vector2[][] _screenPolylines = new Vector2[MaxCavernPolylines][];
    private int _polylineCount;
    private bool _hasPolylines;

    // Pre-allocated polygon & polyline scratch buffers for _Draw
    private readonly Vector2[] _leftOrbPoly = new Vector2[OrbPolygonPointCount];
    private readonly Color[] _leftOrbColors = new Color[OrbPolygonPointCount];
    private readonly Vector2[] _leftWaveLine = new Vector2[OrbWavePointCount];

    private readonly Vector2[] _rightOrbPoly = new Vector2[OrbPolygonPointCount];
    private readonly Color[] _rightOrbColors = new Color[OrbPolygonPointCount];
    private readonly Vector2[] _rightWaveLine = new Vector2[OrbWavePointCount];

    private readonly Vector2[] _claspPoly = new Vector2[6];
    private readonly Vector2[] _diamondPoly = new Vector2[4];
    private readonly Vector2[] _flameOuterPoly = new Vector2[7];
    private readonly Vector2[] _flameInnerPoly = new Vector2[5];
    private readonly Vector2[] _hexPoly = new Vector2[6];
    private readonly Vector2[] _spiralPolyA = new Vector2[18];
    private readonly Vector2[] _spiralPolyB = new Vector2[18];
    private readonly Vector2[] _shardPoly = new Vector2[6];
    private readonly Vector2[] _shardFacetPoly = new Vector2[4];
    private readonly Vector2[] _cdWedgePoly = new Vector2[14];
    private readonly Vector2[] _barPoly = new Vector2[4];
    private readonly Color[] _barColors = new Color[4];

    private HudSurface? _surface;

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

    public override void _Ready()
    {
        Init(null);
    }

    /// <summary>
    /// Idempotently initializes the HUD draw surface and caches minimap cavern contours.
    /// </summary>
    public void Init(IReadOnlyList<Vector2[]>? cavernPolylines = null)
    {
        Layer = 2;
        FollowViewportEnabled = false;

        if (_surface == null)
        {
            _surface = new HudSurface
            {
                Name = "HudSurface",
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _surface.BindOwner(this);
            _surface.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_surface);
        }

        if (cavernPolylines != null && cavernPolylines.Count > 0)
        {
            LoadCavernPolylines(cavernPolylines);
            _hasPolylines = true;
        }
        else if (!_hasPolylines)
        {
            BuildFallbackCavernPolylines();
            _hasPolylines = true;
        }

        _surface.QueueRedraw();
    }

    /// <summary>
    /// Updates HUD metrics from the BeautyCorner simulation with zero heap allocations
    /// and queues a redraw strictly on the dedicated HUD draw surface.
    /// </summary>
    public void UpdateHudState(
        float timelineTime,
        float targetHpRatio,
        ReadOnlySpan<Vector2> enemyWorldPositions,
        ReadOnlySpan<int> enemyTypes,
        float hpRatio,
        float manaRatio)
    {
        _timelineTime = timelineTime;
        _targetHpRatio = Mathf.Clamp(targetHpRatio, 0.0f, 1.0f);
        _hpRatio = Mathf.Clamp(hpRatio, 0.0f, 1.0f);
        _manaRatio = Mathf.Clamp(manaRatio, 0.0f, 1.0f);

        int count = enemyWorldPositions.Length;
        if (enemyTypes.Length < count) count = enemyTypes.Length;
        if (count > MaxMinimapEnemies) count = MaxMinimapEnemies;

        _enemyCount = count;
        for (int i = 0; i < count; i++)
        {
            _enemyWorldPositions[i] = enemyWorldPositions[i];
            _enemyTypes[i] = enemyTypes[i];
        }

        _surface?.QueueRedraw();
    }

    private static string[] BuildCollapseCountdownTable()
    {
        var table = new string[CollapseCountdownSteps];
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < CollapseCountdownSteps; i++) table[i] = string.Format(culture, "Re-forming in {0:0.0} s", i * 0.1f);
        return table;
    }

    /// <summary>
    /// Player survival state from the controller (F-05): damage vignette strength (0..1), seconds until re-forming
    /// after a collapse (0 = alive), post-respawn invulnerability seconds, and the F6 dev god-mode flag. Zero allocation.
    /// </summary>
    public void SetPlayerStatus(float damageFlash, float collapseRemaining, float invulnRemaining, bool godMode)
    {
        _damageFlash = Mathf.Clamp(damageFlash, 0.0f, 1.0f);
        _collapseRemaining = Mathf.Max(0.0f, collapseRemaining);
        _invulnRemaining = Mathf.Max(0.0f, invulnRemaining);
        _godMode = godMode;
    }

    public void ClearInteractiveHudExtras()
    {
        _useLiveCooldowns = false;
        _hoveredSlot = -1;
        _vortexMinimapWorldPos = VortexWorldPos;
        _showCursorReticle = false;
        _showControlsHint = false;
        _interactivePlayActive = false;
        _damageFlash = 0.0f;
        _collapseRemaining = 0.0f;
        _invulnRemaining = 0.0f;
        _godMode = false;
    }

    public void SetInteractiveHudExtras(
        Vector2 vortexWorldPos,
        ReadOnlySpan<float> cdRemain,
        ReadOnlySpan<float> cdDuration,
        bool useLiveCooldowns,
        bool showCursor,
        Vector2 cursorScreenPos,
        bool cursorHoveringEnemy,
        float cursorClickPulse,
        bool showControlsHint,
        bool isInteractivePlay)
    {
        _vortexMinimapWorldPos = vortexWorldPos;
        _useLiveCooldowns = useLiveCooldowns;
        if (useLiveCooldowns)
        {
            int n = cdRemain.Length < 5 ? cdRemain.Length : 5;
            for (int i = 0; i < n; i++)
            {
                _liveCdRemain[i] = cdRemain[i];
                _liveCdDuration[i] = i < cdDuration.Length && cdDuration[i] > 0.01f ? cdDuration[i] : 1.0f;
            }
        }
        _showCursorReticle = showCursor;
        _cursorScreenPos = cursorScreenPos;
        _cursorHoveringEnemy = cursorHoveringEnemy;
        _cursorClickPulse = cursorClickPulse;
        _showControlsHint = showControlsHint;
        _interactivePlayActive = isInteractivePlay;
        _hoveredSlot = showCursor ? HitTestHotbarSlot(cursorScreenPos) : -1;
    }

    public int HitTestHotbarSlot(Vector2 screenPos)
    {
        for (int i = 0; i < 5; i++)
        {
            if (_slotRects[i].Size.X > 1.0f && _slotRects[i].HasPoint(screenPos))
            {
                return i;
            }
        }
        return -1;
    }

    private void LoadCavernPolylines(IReadOnlyList<Vector2[]> source)
    {
        int count = source.Count < MaxCavernPolylines ? source.Count : MaxCavernPolylines;
        int valid = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2[] src = source[i];
            if (src == null || src.Length < 2) continue;

            var worldCopy = new Vector2[src.Length];
            for (int k = 0; k < src.Length; k++)
            {
                worldCopy[k] = src[k];
            }

            _worldPolylines[valid] = worldCopy;
            _screenPolylines[valid] = new Vector2[src.Length];
            valid++;
        }
        _polylineCount = valid;
    }

    private void BuildFallbackCavernPolylines()
    {
        // Organic cavern chambers & curved bridge contours across X in [-10.2, 10.2], Y in [-5.5, 5.5]
        _polylineCount = 0;
        AddFallbackContour(new Vector2[]
        {
            new(-9.0f, 3.8f), new(-6.8f, 4.5f), new(-3.5f, 4.1f), new(-0.8f, 2.7f),
            new(1.4f, 3.2f), new(4.8f, 4.3f), new(8.2f, 3.4f), new(9.2f, 1.0f)
        });
        AddFallbackContour(new Vector2[]
        {
            new(-9.1f, -1.2f), new(-7.6f, -3.5f), new(-4.4f, -4.4f), new(-1.2f, -3.3f),
            new(1.9f, -4.1f), new(5.6f, -4.2f), new(8.6f, -2.5f), new(9.2f, 0.2f)
        });
        // Curved organic bridge spanning upper-left to vortex chamber
        AddFallbackContour(new Vector2[]
        {
            new(-6.6f, 1.8f), new(-4.2f, 1.1f), new(-1.5f, 0.5f), new(1.2f, 0.9f),
            new(3.8f, 1.8f), new(6.4f, 1.3f)
        });
        // Lower curved bridge
        AddFallbackContour(new Vector2[]
        {
            new(-6.2f, -1.5f), new(-3.6f, -0.9f), new(-0.6f, -1.4f), new(2.2f, -1.1f),
            new(5.1f, -1.6f), new(7.4f, -0.8f)
        });
        // Inner vortex chamber ring contour
        AddFallbackContour(new Vector2[]
        {
            new(1.6f, 0.3f), new(2.3f, 1.5f), new(3.8f, 2.0f), new(5.5f, 1.5f),
            new(6.3f, 0.3f), new(5.6f, -1.0f), new(3.8f, -1.5f), new(2.2f, -0.9f),
            new(1.6f, 0.3f)
        });
        // Left chamber pocket
        AddFallbackContour(new Vector2[]
        {
            new(-7.4f, 2.1f), new(-5.5f, 2.8f), new(-3.8f, 2.0f), new(-4.4f, 0.2f),
            new(-6.3f, -0.4f), new(-7.8f, 0.6f), new(-7.4f, 2.1f)
        });
    }

    private void AddFallbackContour(Vector2[] pts)
    {
        if (_polylineCount >= MaxCavernPolylines) return;
        _worldPolylines[_polylineCount] = pts;
        _screenPolylines[_polylineCount] = new Vector2[pts.Length];
        _polylineCount++;
    }

    private sealed partial class HudSurface : Control
    {
        private BeautyArpgHud? _owner;

        public HudSurface() { }

        public void BindOwner(BeautyArpgHud owner)
        {
            _owner = owner;
        }

        public override void _Draw()
        {
            _owner?.DrawAllClusters(this);
        }
    }

    private void DrawAllClusters(Control canvas)
    {
        Vector2 viewSize = canvas.Size;
        if (viewSize.X < 64.0f || viewSize.Y < 64.0f) return;

        Font? font = ThemeDB.FallbackFont;

        DrawDamageVignette(canvas, viewSize);
        DrawBottomLeftCluster(canvas, font, viewSize);
        DrawTopCenterTargetFrame(canvas, font, viewSize);
        DrawTopLeftPassives(canvas);
        DrawTopRightMinimap(canvas, viewSize);

        if (_showControlsHint)
        {
            DrawControlsHintPill(canvas, font, viewSize);
        }
        DrawPlayerStatusOverlay(canvas, font, viewSize);
        if (_showCursorReticle)
        {
            DrawCursorReticle(canvas);
        }
    }

    // =========================================================================
    // PLAYER SURVIVAL FEEDBACK (F-05): damage vignette, collapse overlay, god-mode tag
    // =========================================================================
    private void DrawDamageVignette(Control c, Vector2 viewSize)
    {
        if (_damageFlash <= 0.01f) return;
        // Nested edge bands fading inward: a cheap red screen-edge vignette (no textures, no allocation).
        const int bands = 7;
        const float bandW = 9.0f;
        for (int b = 0; b < bands; b++)
        {
            float a = _damageFlash * 0.42f * (1.0f - b / (float)bands);
            Color col = new(ColDamageVignette.R, ColDamageVignette.G, ColDamageVignette.B, a);
            float o = b * bandW;
            c.DrawRect(new Rect2(o, o, viewSize.X - o * 2.0f, bandW), col, true);
            c.DrawRect(new Rect2(o, viewSize.Y - o - bandW, viewSize.X - o * 2.0f, bandW), col, true);
            c.DrawRect(new Rect2(o, o + bandW, bandW, viewSize.Y - (o + bandW) * 2.0f), col, true);
            c.DrawRect(new Rect2(viewSize.X - o - bandW, o + bandW, bandW, viewSize.Y - (o + bandW) * 2.0f), col, true);
        }
    }

    private void DrawPlayerStatusOverlay(Control c, Font? font, Vector2 viewSize)
    {
        if (font == null) return;

        if (_godMode)
        {
            Vector2 tagPos = new(18.0f, 128.0f);
            c.DrawString(font, tagPos + new Vector2(1.0f, 1.0f), GodModeTag, HorizontalAlignment.Left, -1, 13, ColTextOutline);
            c.DrawString(font, tagPos, GodModeTag, HorizontalAlignment.Left, -1, 13, ColGoldTick);
        }

        if (_invulnRemaining > 0.0f)
        {
            // Post-respawn shield: cyan tag on a dark pill right of the globe, above the buff row; fades in the last 0.5 s.
            float a = Mathf.Clamp(_invulnRemaining * 2.0f, 0.0f, 1.0f);
            float glow = 0.80f + 0.20f * Mathf.Sin(_invulnRemaining * 14.0f);
            const int size = 16;
            Vector2 tsz = font.GetStringSize(ShieldedTag, HorizontalAlignment.Left, -1, size);
            Rect2 pill = new(146.0f, viewSize.Y - 194.0f, tsz.X + 16.0f, 24.0f);
            c.DrawRect(pill, new Color(0.02f, 0.05f, 0.09f, 0.82f * a), true);
            DrawBeveledBoxFrame(c, pill, new Color(0.40f, 0.95f, 1.00f, 0.85f * a), new Color(0.10f, 0.30f, 0.40f, 0.85f * a));
            Vector2 tp = new(pill.Position.X + 8.0f, pill.End.Y - 6.0f);
            c.DrawString(font, tp + new Vector2(1.0f, 1.0f), ShieldedTag, HorizontalAlignment.Left, -1, size, new Color(0.0f, 0.0f, 0.0f, a));
            c.DrawString(font, tp, ShieldedTag, HorizontalAlignment.Left, -1, size, new Color(0.40f * glow + 0.2f, 0.95f, 1.00f, a));
        }

        if (_collapseRemaining <= 0.0f) return;

        c.DrawRect(new Rect2(Vector2.Zero, viewSize), new Color(0.0f, 0.0f, 0.02f, 0.52f), true);
        const int titleSize = 46;
        const int subSize = 22;
        Vector2 titleSz = font.GetStringSize(CollapsedTitle, HorizontalAlignment.Left, -1, titleSize);
        Vector2 titlePos = new((viewSize.X - titleSz.X) * 0.5f, viewSize.Y * 0.46f);
        c.DrawString(font, titlePos + new Vector2(2.0f, 2.0f), CollapsedTitle, HorizontalAlignment.Left, -1, titleSize, ColTextOutline);
        c.DrawString(font, titlePos, CollapsedTitle, HorizontalAlignment.Left, -1, titleSize, new Color(1.00f, 0.36f, 0.30f, 0.98f));

        int step = Mathf.Clamp(Mathf.CeilToInt(_collapseRemaining * 10.0f), 0, CollapseCountdownSteps - 1);
        string sub = CollapseCountdownStrings[step];
        Vector2 subSz = font.GetStringSize(sub, HorizontalAlignment.Left, -1, subSize);
        Vector2 subPos = new((viewSize.X - subSz.X) * 0.5f, titlePos.Y + 40.0f);
        c.DrawString(font, subPos + new Vector2(1.0f, 1.0f), sub, HorizontalAlignment.Left, -1, subSize, ColTextOutline);
        c.DrawString(font, subPos, sub, HorizontalAlignment.Left, -1, subSize, ColTextSilver);
    }

    // =========================================================================
    // 1. BOTTOM-LEFT CLUSTER: Split-Globe Orb + 5 Hotbar Slots + XP Bar + Buffs
    // =========================================================================
    private void DrawBottomLeftCluster(Control c, Font? font, Vector2 viewSize)
    {
        const float margin = 18.0f;
        const float orbDiameter = 106.0f;
        const float orbRadius = orbDiameter * 0.5f;
        Vector2 orbCenter = new(margin + orbRadius, viewSize.Y - margin - orbRadius);

        DrawSplitGlobeOrb(c, orbCenter, orbRadius);

        // Hotbar starts immediately right of orb
        const float slotSize = 46.0f;
        const float slotGap = 6.0f;
        const int slotCount = 5;
        float hotbarX = margin + orbDiameter + 12.0f;
        float badgeH = 13.0f;
        float badgeY = viewSize.Y - margin - badgeH;
        float slotY = badgeY - 3.0f - slotSize;
        float hotbarW = slotCount * slotSize + (slotCount - 1) * slotGap; // 254px

        // Slim Horizontal Resource/XP Bar directly above the 5 hotbar slots
        const float xpH = 11.0f;
        float xpY = slotY - 6.0f - xpH;
        DrawXpBar(c, new Vector2(hotbarX, xpY), hotbarW, xpH);

        // Compact Buff/Debuff Tray directly above the left end of the XP bar
        const float buffSize = 24.0f;
        const float buffGap = 5.0f;
        float buffY = xpY - 6.0f - buffSize;
        DrawBuffTray(c, new Vector2(hotbarX, buffY), buffSize, buffGap);

        // 5-Slot Active Ability Hotbar + Key Badges
        for (int i = 0; i < slotCount; i++)
        {
            float sx = hotbarX + i * (slotSize + slotGap);
            _slotRects[i] = new Rect2(sx, slotY, slotSize, slotSize);
            float cdRemain = ComputeSlotCooldown(i, out float cdDuration);
            DrawAbilitySlot(c, font, new Vector2(sx, slotY), slotSize, i, cdRemain, cdDuration);

            if (i == _hoveredSlot)
            {
                c.DrawRect(new Rect2(sx - 1.5f, slotY - 1.5f, slotSize + 3.0f, slotSize + 3.0f), new Color(0.95f, 0.96f, 0.72f, 0.92f), false, 1.8f);
            }

            // Key badge "01".."05" centered beneath slot
            float badgeW = 22.0f;
            float bx = sx + (slotSize - badgeW) * 0.5f;
            DrawKeyBadge(c, font, new Rect2(bx, badgeY, badgeW, badgeH), SlotKeyLabels[i]);
        }
    }

    private float ComputeSlotCooldown(int slotIndex, out float duration)
    {
        if (_useLiveCooldowns && (uint)slotIndex < 5u)
        {
            duration = _liveCdDuration[slotIndex];
            return _liveCdRemain[slotIndex];
        }

        // Deterministic, loop-friendly cooldown showcase across the 10s BeautyCorner timeline
        switch (slotIndex)
        {
            case 1:
                duration = 3.2f;
                float phase1 = _timelineTime % 6.0f;
                return phase1 < 2.6f ? 2.6f - phase1 : 0.0f;
            case 4:
                duration = 4.5f;
                float phase4 = (_timelineTime + 1.4f) % 7.0f;
                return phase4 < 3.4f ? 3.4f - phase4 : 0.0f;
            default:
                duration = 1.0f;
                return 0.0f;
        }
    }

    private void DrawSplitGlobeOrb(Control c, Vector2 center, float outerRadius)
    {
        float innerRadius = outerRadius - 9.0f; // 44px glass interior

        // Outer soft shadow halo & dark gunmetal bezel
        c.DrawCircle(center + new Vector2(0.0f, 2.0f), outerRadius + 3.0f, ColMetalShadow);
        c.DrawCircle(center, outerRadius, ColMetalDark);
        c.DrawCircle(center, outerRadius - 2.0f, ColMetalMid);

        // Subtle bevel highlight ring (brighter upper-left, darker lower-right)
        c.DrawArc(center, outerRadius - 2.5f, Mathf.Pi * 0.85f, Mathf.Pi * 1.85f, 32, ColMetalBevelHi, 1.8f, true);
        c.DrawArc(center, outerRadius - 2.5f, -Mathf.Pi * 0.15f, Mathf.Pi * 0.85f, 32, ColMetalBevelLo, 1.8f, true);

        // Inner recessed rim & deep abyssal glass backing
        c.DrawCircle(center, innerRadius + 2.2f, ColMetalDark);
        c.DrawCircle(center, innerRadius, new Color(0.025f, 0.032f, 0.060f, 0.98f));

        // Ambient internal fluid backlight glow
        if (_hpRatio > 0.02f)
        {
            c.DrawCircle(center + new Vector2(-14.0f, 6.0f), innerRadius * 0.56f, new Color(0.75f, 0.10f, 0.14f, 0.16f * _hpRatio));
        }
        if (_manaRatio > 0.02f)
        {
            c.DrawCircle(center + new Vector2(14.0f, 6.0f), innerRadius * 0.56f, new Color(0.08f, 0.54f, 0.92f, 0.16f * _manaRatio));
        }

        const float dividerHalf = 3.2f;
        float fluidRadius = innerRadius - 1.0f;

        // Left Crimson-Red HP Hemisphere
        DrawOrbHemisphereFluid(
            c, center, fluidRadius, dividerHalf, _hpRatio, isLeft: true,
            ColHpDeep, ColHpMid, ColHpTop, ColHpWave,
            _leftOrbPoly, _leftOrbColors, _leftWaveLine);

        // Right Electric Cyan-Blue Mana Hemisphere
        DrawOrbHemisphereFluid(
            c, center, fluidRadius, dividerHalf, _manaRatio, isLeft: false,
            ColManaDeep, ColManaMid, ColManaTop, ColManaWave,
            _rightOrbPoly, _rightOrbColors, _rightWaveLine);

        // Rising fluid bubbles inside hemispheres
        DrawOrbFluidBubbles(c, center, fluidRadius);

        // Inner glass rim shadow
        c.DrawArc(center, innerRadius - 0.5f, 0.0f, Mathf.Tau, 48, new Color(0.02f, 0.03f, 0.05f, 0.72f), 2.2f, true);

        // Dark obsidian/indigo vertical center core divider + central core medallion
        c.DrawRect(new Rect2(center.X - dividerHalf, center.Y - innerRadius, dividerHalf * 2.0f, innerRadius * 2.0f), new Color(0.045f, 0.048f, 0.095f, 0.98f), true);
        c.DrawLine(new Vector2(center.X - dividerHalf, center.Y - innerRadius + 2.0f), new Vector2(center.X - dividerHalf, center.Y + innerRadius - 2.0f), new Color(0.28f, 0.34f, 0.44f, 0.75f), 1.1f, true);
        c.DrawLine(new Vector2(center.X + dividerHalf, center.Y - innerRadius + 2.0f), new Vector2(center.X + dividerHalf, center.Y + innerRadius - 2.0f), new Color(0.28f, 0.34f, 0.44f, 0.75f), 1.1f, true);

        // Central obsidian/indigo core ring accent
        c.DrawCircle(center, 14.5f, new Color(0.05f, 0.05f, 0.11f, 0.94f));
        c.DrawCircle(center, 10.5f, new Color(0.10f, 0.06f, 0.22f, 0.92f));
        c.DrawArc(center, 14.5f, 0.0f, Mathf.Tau, 28, new Color(0.32f, 0.38f, 0.52f, 0.70f), 1.3f, true);
        c.DrawArc(center, 8.5f, 0.0f, Mathf.Tau, 24, new Color(0.54f, 0.36f, 0.88f, 0.35f), 1.1f, true);

        // Curved upper-left glass specular arc reflection
        c.DrawArc(center, innerRadius - 5.5f, Mathf.Pi * 1.08f, Mathf.Pi * 1.46f, 20, new Color(0.92f, 0.97f, 1.00f, 0.44f), 3.2f, true);
        c.DrawArc(center, innerRadius - 4.0f, Mathf.Pi * 1.14f, Mathf.Pi * 1.36f, 14, new Color(1.00f, 1.00f, 1.00f, 0.65f), 1.5f, true);
        c.DrawCircle(center + new Vector2(-innerRadius * 0.56f, -innerRadius * 0.50f), 2.4f, new Color(1.0f, 1.0f, 1.0f, 0.58f));

        // 4 cardinal metallic clasps (Top, Bottom, Left, Right)
        DrawOrbCardinalClasp(c, center, outerRadius, 0.0f);               // Right
        DrawOrbCardinalClasp(c, center, outerRadius, Mathf.Pi * 0.5f);    // Bottom
        DrawOrbCardinalClasp(c, center, outerRadius, Mathf.Pi);           // Left
        DrawOrbCardinalClasp(c, center, outerRadius, Mathf.Pi * 1.5f);    // Top
    }

    private void DrawOrbHemisphereFluid(
        Control c,
        Vector2 center,
        float r,
        float dividerHalf,
        float ratio,
        bool isLeft,
        Color deepCol,
        Color midCol,
        Color topCol,
        Color waveCol,
        Vector2[] poly,
        Color[] colors,
        Vector2[] waveLine)
    {
        if (ratio <= 0.015f) return;

        float yBottom = Mathf.Sqrt(Mathf.Max(1.0f, r * r - dividerHalf * dividerHalf));
        float yLimit = yBottom - 1.5f;
        float ySurface = Mathf.Lerp(yLimit, -yLimit, Mathf.Clamp(ratio, 0.02f, 0.985f));

        float thetaBottom = isLeft
            ? Mathf.Pi - Mathf.Asin(Mathf.Clamp(yBottom / r, -0.995f, 0.995f))
            : Mathf.Asin(Mathf.Clamp(yBottom / r, -0.995f, 0.995f));

        float thetaSurface = isLeft
            ? Mathf.Pi - Mathf.Asin(Mathf.Clamp(ySurface / r, -0.995f, 0.995f))
            : Mathf.Asin(Mathf.Clamp(ySurface / r, -0.995f, 0.995f));

        const int arcCount = 18;
        for (int i = 0; i < arcCount; i++)
        {
            float t = i / (float)(arcCount - 1);
            float theta = Mathf.Lerp(thetaBottom, thetaSurface, t);
            float ox = Mathf.Cos(theta) * r;
            float oy = Mathf.Sin(theta) * r;

            if (isLeft && ox > -dividerHalf) ox = -dividerHalf;
            if (!isLeft && ox < dividerHalf) ox = dividerHalf;

            poly[i] = center + new Vector2(ox, oy);
            float hFrac = Mathf.Clamp((yLimit - oy) / (2.0f * yLimit), 0.0f, 1.0f);
            colors[i] = hFrac < 0.55f
                ? deepCol.Lerp(midCol, hFrac / 0.55f)
                : midCol.Lerp(topCol, (hFrac - 0.55f) / 0.45f);
        }

        float surfaceEdgeX = Mathf.Cos(thetaSurface) * r;
        if (isLeft && surfaceEdgeX > -dividerHalf) surfaceEdgeX = -dividerHalf;
        if (!isLeft && surfaceEdgeX < dividerHalf) surfaceEdgeX = dividerHalf;

        float dividerEdgeX = isLeft ? -dividerHalf : dividerHalf;
        float waveAmp = 1.6f * (1.0f - Mathf.Abs(ratio - 0.5f) * 1.4f);
        if (waveAmp < 0.2f) waveAmp = 0.2f;

        waveLine[0] = center + new Vector2(surfaceEdgeX, ySurface);
        float phaseOffset = isLeft ? 0.0f : 1.7f;

        const int waveSteps = OrbPolygonPointCount - arcCount; // 10
        for (int j = 0; j < waveSteps; j++)
        {
            float t = (j + 1) / (float)waveSteps;
            float wx = Mathf.Lerp(surfaceEdgeX, dividerEdgeX, t);
            float wy = ySurface + Mathf.Sin(_timelineTime * 3.3f + wx * 0.14f + phaseOffset) * waveAmp * t;
            Vector2 pt = center + new Vector2(wx, wy);

            poly[arcCount + j] = pt;
            colors[arcCount + j] = topCol;
            waveLine[j + 1] = pt;
        }

        c.DrawPolygon(poly, colors);
        c.DrawPolyline(waveLine, waveCol, 1.6f, true);
    }

    private void DrawOrbFluidBubbles(Control c, Vector2 center, float r)
    {
        for (int i = 0; i < 3; i++)
        {
            float hpCycle = (_timelineTime * (0.22f + i * 0.07f) + i * 0.37f) % 1.0f;
            if (hpCycle < _hpRatio * 0.88f)
            {
                float bx = -12.0f - i * 8.5f + Mathf.Sin(_timelineTime * 2.1f + i) * 2.0f;
                float by = r * 0.72f - hpCycle * (r * 1.35f);
                if (bx * bx + by * by < (r - 6.0f) * (r - 6.0f))
                {
                    c.DrawCircle(center + new Vector2(bx, by), 1.4f + (i % 2) * 0.6f, new Color(1.0f, 0.78f, 0.72f, 0.55f));
                }
            }

            float manaCycle = (_timelineTime * (0.24f + i * 0.06f) + i * 0.41f + 0.2f) % 1.0f;
            if (manaCycle < _manaRatio * 0.88f)
            {
                float bx = 12.0f + i * 8.5f + Mathf.Cos(_timelineTime * 2.0f + i) * 2.0f;
                float by = r * 0.72f - manaCycle * (r * 1.35f);
                if (bx * bx + by * by < (r - 6.0f) * (r - 6.0f))
                {
                    c.DrawCircle(center + new Vector2(bx, by), 1.4f + (i % 2) * 0.6f, new Color(0.75f, 0.96f, 1.0f, 0.58f));
                }
            }
        }
    }

    private void DrawOrbCardinalClasp(Control c, Vector2 center, float outerRadius, float angle)
    {
        float cos = Mathf.Cos(angle);
        float sin = Mathf.Sin(angle);
        Vector2 radial = new(cos, sin);
        Vector2 tangent = new(-sin, cos);

        float rIn = outerRadius - 8.5f;
        float rOut = outerRadius + 3.0f;
        const float halfW = 6.5f;

        _claspPoly[0] = center + radial * rIn - tangent * (halfW * 0.8f);
        _claspPoly[1] = center + radial * rOut - tangent * halfW;
        _claspPoly[2] = center + radial * (rOut + 1.5f) - tangent * (halfW * 0.45f);
        _claspPoly[3] = center + radial * (rOut + 1.5f) + tangent * (halfW * 0.45f);
        _claspPoly[4] = center + radial * rOut + tangent * halfW;
        _claspPoly[5] = center + radial * rIn + tangent * (halfW * 0.8f);

        c.DrawColoredPolygon(_claspPoly, ColMetalMid);
        c.DrawPolyline(_claspPoly, ColMetalDark, 1.3f, true);
        c.DrawLine(_claspPoly[1], _claspPoly[3], ColMetalBevelHi, 1.2f, true);
        c.DrawCircle(center + radial * (outerRadius - 2.5f), 1.6f, ColMetalBevelHi);
    }

    private void DrawXpBar(Control c, Vector2 pos, float width, float height)
    {
        Rect2 outer = new(pos, new Vector2(width, height));
        Rect2 inner = new(pos.X + 2.0f, pos.Y + 2.0f, width - 4.0f, height - 4.0f);

        c.DrawRect(new Rect2(pos.X - 1.0f, pos.Y - 1.0f, width + 2.0f, height + 2.0f), ColMetalShadow, true);
        c.DrawRect(outer, ColMetalDark, true);
        c.DrawRect(inner, ColRecessBg, true);

        float xpRatio = 0.76f + 0.04f * Mathf.Sin(_timelineTime * 0.55f);
        float fillW = inner.Size.X * Mathf.Clamp(xpRatio, 0.0f, 1.0f);

        _barPoly[0] = new Vector2(inner.Position.X, inner.Position.Y);
        _barPoly[1] = new Vector2(inner.Position.X + fillW, inner.Position.Y);
        _barPoly[2] = new Vector2(inner.Position.X + fillW, inner.Position.Y + inner.Size.Y);
        _barPoly[3] = new Vector2(inner.Position.X, inner.Position.Y + inner.Size.Y);

        _barColors[0] = ColXpBright;
        _barColors[1] = ColXpBright;
        _barColors[2] = ColXpDeep;
        _barColors[3] = ColXpDeep;
        c.DrawPolygon(_barPoly, _barColors);

        // Bright leading edge spark
        c.DrawRect(new Rect2(inner.Position.X + fillW - 2.0f, inner.Position.Y, 2.0f, inner.Size.Y), new Color(0.84f, 1.0f, 0.98f, 0.95f), true);

        // 10 crisp dark segment dividers
        const int segments = 10;
        float step = inner.Size.X / segments;
        for (int i = 1; i < segments; i++)
        {
            float sx = inner.Position.X + step * i;
            c.DrawLine(new Vector2(sx, inner.Position.Y), new Vector2(sx, inner.Position.Y + inner.Size.Y), ColMetalDark, 1.3f);
        }

        DrawBeveledBoxFrame(c, outer, ColMetalBevelHi, ColMetalBevelLo);
    }

    private void DrawBuffTray(Control c, Vector2 pos, float size, float gap)
    {
        // 1) Cyan Resonance Diamond
        Rect2 b0 = new(pos, new Vector2(size, size));
        DrawSmallIconFrame(c, b0, new Color(0.24f, 0.74f, 0.88f, 0.72f));
        Vector2 c0 = b0.GetCenter();
        c.DrawCircle(c0, 7.5f, new Color(0.14f, 0.76f, 0.92f, 0.25f));
        _diamondPoly[0] = c0 + new Vector2(0.0f, -7.0f);
        _diamondPoly[1] = c0 + new Vector2(6.0f, 0.0f);
        _diamondPoly[2] = c0 + new Vector2(0.0f, 7.0f);
        _diamondPoly[3] = c0 + new Vector2(-6.0f, 0.0f);
        c.DrawColoredPolygon(_diamondPoly, new Color(0.20f, 0.88f, 1.0f, 0.92f));
        c.DrawPolyline(_diamondPoly, new Color(0.85f, 0.98f, 1.0f, 0.90f), 1.1f, true);
        c.DrawCircle(c0, 2.2f, Colors.White);

        // 2) Fiery Amber Frenzy Flame
        Rect2 b1 = new(new Vector2(pos.X + size + gap, pos.Y), new Vector2(size, size));
        DrawSmallIconFrame(c, b1, new Color(0.95f, 0.56f, 0.18f, 0.75f));
        Vector2 c1 = b1.GetCenter();
        c.DrawCircle(c1, 7.5f, new Color(1.0f, 0.42f, 0.10f, 0.28f));
        _flameOuterPoly[0] = c1 + new Vector2(0.0f, 7.5f);
        _flameOuterPoly[1] = c1 + new Vector2(-5.5f, 3.5f);
        _flameOuterPoly[2] = c1 + new Vector2(-4.5f, -3.5f);
        _flameOuterPoly[3] = c1 + new Vector2(-0.5f, -8.0f);
        _flameOuterPoly[4] = c1 + new Vector2(3.0f, -2.5f);
        _flameOuterPoly[5] = c1 + new Vector2(6.0f, -4.5f);
        _flameOuterPoly[6] = c1 + new Vector2(5.0f, 4.0f);
        c.DrawColoredPolygon(_flameOuterPoly, new Color(1.0f, 0.42f, 0.10f, 0.96f));

        _flameInnerPoly[0] = c1 + new Vector2(0.0f, 6.2f);
        _flameInnerPoly[1] = c1 + new Vector2(-3.0f, 2.5f);
        _flameInnerPoly[2] = c1 + new Vector2(-0.2f, -4.5f);
        _flameInnerPoly[3] = c1 + new Vector2(3.2f, 1.8f);
        _flameInnerPoly[4] = c1 + new Vector2(1.8f, 5.8f);
        c.DrawColoredPolygon(_flameInnerPoly, new Color(1.0f, 0.86f, 0.34f, 0.98f));

        // 3) Emerald Carapace Glyph
        Rect2 b2 = new(new Vector2(pos.X + (size + gap) * 2.0f, pos.Y), new Vector2(size, size));
        DrawSmallIconFrame(c, b2, new Color(0.24f, 0.86f, 0.52f, 0.72f));
        Vector2 c2 = b2.GetCenter();
        c.DrawCircle(c2, 7.0f, new Color(0.16f, 0.86f, 0.48f, 0.24f));
        for (int k = 0; k < 6; k++)
        {
            float a = k * (Mathf.Tau / 6.0f) - Mathf.Pi * 0.5f;
            _hexPoly[k] = c2 + new Vector2(Mathf.Cos(a) * 6.5f, Mathf.Sin(a) * 7.2f);
        }
        c.DrawColoredPolygon(_hexPoly, new Color(0.12f, 0.56f, 0.34f, 0.92f));
        c.DrawPolyline(_hexPoly, new Color(0.45f, 1.0f, 0.70f, 0.95f), 1.3f, true);
        c.DrawCircle(c2, 2.5f, new Color(0.80f, 1.0f, 0.88f, 0.95f));
    }

    private void DrawAbilitySlot(Control c, Font? font, Vector2 pos, float size, int index, float cdRemain, float cdDuration)
    {
        Rect2 outer = new(pos, new Vector2(size, size));
        Rect2 inner = new(pos.X + 3.0f, pos.Y + 3.0f, size - 6.0f, size - 6.0f);
        Vector2 center = outer.GetCenter();

        c.DrawRect(new Rect2(pos.X - 1.0f, pos.Y - 1.0f, size + 2.0f, size + 2.0f), ColMetalShadow, true);
        c.DrawRect(outer, ColMetalDark, true);
        c.DrawRect(inner, ColRecessBg, true);

        // Draw distinct custom ability artwork
        switch (index)
        {
            case 0:
                DrawIconEnergyLance(c, center);
                break;
            case 1:
                DrawIconGravityBeam(c, center);
                break;
            case 2:
                DrawIconAccretionSpiral(c, center);
                break;
            case 3:
                DrawIconBioNova(c, center);
                break;
            case 4:
                DrawIconMoltenMeteor(c, center);
                break;
        }

        // Cooldown darkened overlay + radial sweep + pre-cached timer text
        if (cdRemain > 0.05f && cdDuration > 0.01f)
        {
            float frac = Mathf.Clamp(cdRemain / cdDuration, 0.0f, 1.0f);
            c.DrawRect(inner, new Color(0.015f, 0.025f, 0.045f, 0.52f), true);

            // Radial pie wedge sweeping clockwise from top (-Pi/2)
            float rWedge = (size - 6.0f) * 0.5f;
            float startAngle = -Mathf.Pi * 0.5f;
            float sweepAngle = Mathf.Tau * frac;
            _cdWedgePoly[0] = center;
            const int wedgeSteps = 12;
            for (int k = 0; k <= wedgeSteps; k++)
            {
                float a = startAngle + sweepAngle * (k / (float)wedgeSteps);
                float wx = Mathf.Clamp(Mathf.Cos(a) * rWedge * 1.42f, -rWedge, rWedge);
                float wy = Mathf.Clamp(Mathf.Sin(a) * rWedge * 1.42f, -rWedge, rWedge);
                _cdWedgePoly[k + 1] = center + new Vector2(wx, wy);
            }
            c.DrawColoredPolygon(_cdWedgePoly, new Color(0.01f, 0.02f, 0.04f, 0.62f));

            // Crisp sweep hand
            float endA = startAngle + sweepAngle;
            Vector2 edgePt = center + new Vector2(
                Mathf.Clamp(Mathf.Cos(endA) * rWedge * 1.42f, -rWedge, rWedge),
                Mathf.Clamp(Mathf.Sin(endA) * rWedge * 1.42f, -rWedge, rWedge));
            c.DrawLine(center, edgePt, new Color(0.64f, 0.84f, 1.0f, 0.72f), 1.2f, true);

            if (font != null)
            {
                int tableIdx = Mathf.Clamp(Mathf.RoundToInt(cdRemain * 10.0f), 0, CooldownTableSize - 1);
                string cdText = CooldownStrings[tableIdx];
                Vector2 textPos = new(pos.X, pos.Y + 28.0f);
                c.DrawStringOutline(font, textPos, cdText, HorizontalAlignment.Center, (int)size, 14, 4, ColTextOutline);
                c.DrawString(font, textPos, cdText, HorizontalAlignment.Center, (int)size, 14, ColTextCooldown);
            }
        }

        // Crisp dark-bezeled metallic border + corner ticks
        Color slotGlow = cdRemain > 0.05f ? ColMetalBevelHi : GetSlotAccentBorder(index);
        DrawBeveledBoxFrame(c, outer, slotGlow, ColMetalBevelLo);
        c.DrawRect(new Rect2(pos.X + 1.0f, pos.Y + 1.0f, 3.0f, 3.0f), ColMetalBevelHi, true);
        c.DrawRect(new Rect2(pos.X + size - 4.0f, pos.Y + 1.0f, 3.0f, 3.0f), ColMetalBevelHi, true);
    }

    private static Color GetSlotAccentBorder(int index)
    {
        return index switch
        {
            0 => new Color(0.32f, 0.78f, 0.96f, 0.90f),
            1 => new Color(0.72f, 0.44f, 0.96f, 0.90f),
            2 => new Color(0.96f, 0.56f, 0.24f, 0.90f),
            3 => new Color(0.30f, 0.90f, 0.58f, 0.90f),
            _ => new Color(0.96f, 0.68f, 0.26f, 0.90f)
        };
    }

    private void DrawIconEnergyLance(Control c, Vector2 center)
    {
        c.DrawCircle(center, 16.0f, new Color(0.05f, 0.34f, 0.52f, 0.45f));
        c.DrawCircle(center + new Vector2(4.0f, -4.0f), 11.0f, new Color(0.14f, 0.78f, 1.00f, 0.28f));

        Vector2 tail = center + new Vector2(-14.0f, 14.0f);
        Vector2 tip = center + new Vector2(14.0f, -14.0f);
        c.DrawLine(tail, tip, new Color(0.10f, 0.68f, 0.98f, 0.80f), 6.0f, true);
        c.DrawLine(tail + new Vector2(2.0f, -2.0f), tip, new Color(0.45f, 0.94f, 1.00f, 0.95f), 2.8f, true);
        c.DrawLine(center + new Vector2(-8.0f, 8.0f), tip, Colors.White, 1.4f, true);

        // Energy siphon flare & arcs
        c.DrawCircle(tip + new Vector2(-2.0f, 2.0f), 4.0f, new Color(0.72f, 0.98f, 1.0f, 0.85f));
        c.DrawArc(center, 11.0f, -Mathf.Pi * 0.65f, -Mathf.Pi * 0.05f, 12, new Color(0.45f, 0.94f, 1.0f, 0.85f), 1.4f, true);
        c.DrawArc(center, 9.0f, Mathf.Pi * 0.35f, Mathf.Pi * 0.90f, 12, new Color(0.35f, 0.86f, 1.0f, 0.75f), 1.2f, true);
    }

    private void DrawIconGravityBeam(Control c, Vector2 center)
    {
        c.DrawCircle(center, 16.5f, new Color(0.34f, 0.10f, 0.58f, 0.52f));
        c.DrawCircle(center, 9.0f, new Color(0.74f, 0.24f, 1.00f, 0.40f));

        Vector2 a = center + new Vector2(-14.0f, 13.0f);
        Vector2 b = center + new Vector2(14.0f, -13.0f);
        c.DrawLine(a, b, new Color(0.64f, 0.18f, 0.96f, 0.82f), 7.5f, true);
        c.DrawLine(a, b, new Color(0.92f, 0.46f, 1.00f, 0.95f), 3.4f, true);
        c.DrawLine(a + new Vector2(2.0f, -2.0f), b + new Vector2(-2.0f, 2.0f), new Color(1.0f, 0.88f, 1.0f, 0.98f), 1.4f, true);

        // Orbiting gravity arcs
        c.DrawArc(center, 13.0f, 0.2f, 2.2f, 14, new Color(0.82f, 0.44f, 1.0f, 0.85f), 1.4f, true);
        c.DrawArc(center, 13.0f, 3.3f, 5.3f, 14, new Color(0.82f, 0.44f, 1.0f, 0.85f), 1.4f, true);
        c.DrawCircle(center + new Vector2(-9.0f, -6.0f), 2.0f, new Color(0.96f, 0.72f, 1.0f, 0.90f));
        c.DrawCircle(center + new Vector2(9.0f, 6.0f), 2.0f, new Color(0.96f, 0.72f, 1.0f, 0.90f));
    }

    private void DrawIconAccretionSpiral(Control c, Vector2 center)
    {
        c.DrawCircle(center, 17.0f, new Color(0.58f, 0.18f, 0.05f, 0.50f));
        c.DrawCircle(center, 10.0f, new Color(1.00f, 0.48f, 0.12f, 0.38f));

        float spin = _timelineTime * 1.35f;
        const int steps = 18;
        for (int i = 0; i < steps; i++)
        {
            float t = i / (float)(steps - 1);
            float rad = 2.0f + t * 14.0f;
            float angA = spin + t * Mathf.Pi * 2.15f;
            float angB = angA + Mathf.Pi;
            _spiralPolyA[i] = center + new Vector2(Mathf.Cos(angA) * rad, Mathf.Sin(angA) * rad);
            _spiralPolyB[i] = center + new Vector2(Mathf.Cos(angB) * rad, Mathf.Sin(angB) * rad);
        }

        c.DrawPolyline(_spiralPolyA, new Color(1.00f, 0.44f, 0.12f, 0.92f), 2.6f, true);
        c.DrawPolyline(_spiralPolyB, new Color(1.00f, 0.74f, 0.24f, 0.90f), 2.2f, true);
        c.DrawCircle(center, 4.2f, new Color(1.00f, 0.92f, 0.68f, 0.98f));
        c.DrawCircle(center + new Vector2(-11.0f, -8.0f), 1.6f, new Color(1.0f, 0.85f, 0.45f, 0.90f));
        c.DrawCircle(center + new Vector2(11.0f, 8.0f), 1.6f, new Color(1.0f, 0.75f, 0.35f, 0.90f));
    }

    private void DrawIconBioNova(Control c, Vector2 center)
    {
        c.DrawCircle(center, 17.0f, new Color(0.05f, 0.38f, 0.24f, 0.52f));
        c.DrawCircle(center, 12.0f, new Color(0.14f, 0.78f, 0.48f, 0.28f));

        c.DrawArc(center, 13.0f, 0.0f, Mathf.Tau, 28, new Color(0.24f, 0.96f, 0.60f, 0.88f), 2.1f, true);
        c.DrawArc(center, 8.5f, 0.4f, Mathf.Tau - 0.5f, 22, new Color(0.58f, 1.00f, 0.78f, 0.78f), 1.4f, true);
        c.DrawCircle(center, 4.5f, new Color(0.26f, 0.95f, 0.58f, 0.95f));
        c.DrawCircle(center, 2.2f, new Color(0.86f, 1.00f, 0.92f, 0.98f));

        // Bioluminescent spores around the nova ring
        for (int s = 0; s < 6; s++)
        {
            float a = s * (Mathf.Tau / 6.0f) + _timelineTime * 0.45f;
            float sr = 12.0f + (s % 2) * 3.0f;
            c.DrawCircle(center + new Vector2(Mathf.Cos(a) * sr, Mathf.Sin(a) * sr), 1.7f, new Color(0.70f, 1.00f, 0.78f, 0.92f));
        }
    }

    private void DrawIconMoltenMeteor(Control c, Vector2 center)
    {
        c.DrawCircle(center, 17.0f, new Color(0.52f, 0.20f, 0.04f, 0.52f));
        Vector2 start = center + new Vector2(13.0f, -13.0f);
        Vector2 core = center + new Vector2(-6.0f, 6.0f);

        // Fiery meteor tail & blazing impact head
        c.DrawLine(start, core, new Color(1.00f, 0.38f, 0.08f, 0.80f), 8.0f, true);
        c.DrawLine(start + new Vector2(-2.0f, 2.0f), core, new Color(1.00f, 0.72f, 0.18f, 0.94f), 4.0f, true);
        c.DrawLine(center + new Vector2(8.0f, -8.0f), core, new Color(1.00f, 0.96f, 0.72f, 0.96f), 1.8f, true);

        c.DrawCircle(core, 7.0f, new Color(1.00f, 0.46f, 0.10f, 0.88f));
        c.DrawCircle(core, 4.4f, new Color(1.00f, 0.84f, 0.30f, 0.98f));
        c.DrawCircle(core, 2.2f, new Color(1.00f, 0.98f, 0.86f, 1.00f));

        c.DrawCircle(center + new Vector2(-13.0f, 12.0f), 1.6f, new Color(1.0f, 0.70f, 0.25f, 0.90f));
        c.DrawCircle(center + new Vector2(4.0f, 11.0f), 1.4f, new Color(1.0f, 0.56f, 0.18f, 0.85f));
    }

    private void DrawKeyBadge(Control c, Font? font, Rect2 rect, string label)
    {
        c.DrawRect(rect, ColMetalDark, true);
        c.DrawRect(new Rect2(rect.Position.X + 1.0f, rect.Position.Y + 1.0f, rect.Size.X - 2.0f, rect.Size.Y - 2.0f), new Color(0.08f, 0.11f, 0.16f, 0.96f), true);
        c.DrawRect(rect, new Color(0.32f, 0.40f, 0.50f, 0.85f), false, 1.0f);

        if (font != null)
        {
            c.DrawString(font, new Vector2(rect.Position.X, rect.Position.Y + 10.5f), label, HorizontalAlignment.Center, (int)rect.Size.X, 10, ColTextKey);
        }
    }

    // =========================================================================
    // 2. TOP-CENTER TARGET FRAME
    // =========================================================================
    private void DrawTopCenterTargetFrame(Control c, Font? font, Vector2 viewSize)
    {
        float cx = viewSize.X * 0.5f;
        const float topY = 16.0f;

        // Crisp "Target Health" label with subtle dark backdrop pill for contrast over canopy pores
        if (font != null)
        {
            c.DrawRect(new Rect2(cx - 56.0f, topY - 2.0f, 112.0f, 16.0f), new Color(0.02f, 0.03f, 0.06f, 0.74f), true);
            Vector2 labelPos = new(cx - 120.0f, topY + 11.0f);
            c.DrawStringOutline(font, labelPos, TargetHealthLabel, HorizontalAlignment.Center, 240, 13, 5, ColTextOutline);
            c.DrawString(font, labelPos, TargetHealthLabel, HorizontalAlignment.Center, 240, 13, ColTextSilver);
        }

        const float barW = 244.0f;
        const float barH = 13.0f;
        float barX = cx - barW * 0.5f;
        float barY = topY + 17.0f;

        Rect2 outer = new(barX, barY, barW, barH);
        Rect2 inner = new(barX + 2.0f, barY + 2.0f, barW - 4.0f, barH - 4.0f);

        c.DrawRect(new Rect2(barX - 2.0f, barY - 1.0f, barW + 4.0f, barH + 2.0f), ColMetalShadow, true);
        c.DrawRect(outer, ColMetalDark, true);
        c.DrawRect(inner, ColRecessBg, true);

        float fillW = inner.Size.X * _targetHpRatio;
        if (fillW > 1.0f)
        {
            _barPoly[0] = new Vector2(inner.Position.X, inner.Position.Y);
            _barPoly[1] = new Vector2(inner.Position.X + fillW, inner.Position.Y);
            _barPoly[2] = new Vector2(inner.Position.X + fillW, inner.Position.Y + inner.Size.Y);
            _barPoly[3] = new Vector2(inner.Position.X, inner.Position.Y + inner.Size.Y);

            _barColors[0] = ColHpTop;
            _barColors[1] = ColHpTop;
            _barColors[2] = ColHpDeep;
            _barColors[3] = ColHpDeep;
            c.DrawPolygon(_barPoly, _barColors);

            // Top glossy rim & bright leading edge
            c.DrawLine(new Vector2(inner.Position.X, inner.Position.Y + 1.0f), new Vector2(inner.Position.X + fillW, inner.Position.Y + 1.0f), new Color(1.0f, 0.58f, 0.48f, 0.72f), 1.3f);
            c.DrawRect(new Rect2(inner.Position.X + fillW - 2.5f, inner.Position.Y, 2.5f, inner.Size.Y), new Color(1.0f, 0.82f, 0.64f, 0.92f), true);
        }

        // Sleek dark metallic frame + end cap accents
        DrawBeveledBoxFrame(c, outer, ColMetalBevelHi, ColMetalBevelLo);
        c.DrawRect(new Rect2(barX - 4.0f, barY + 2.0f, 4.0f, barH - 4.0f), ColMetalMid, true);
        c.DrawRect(new Rect2(barX + barW, barY + 2.0f, 4.0f, barH - 4.0f), ColMetalMid, true);

        // Bright vertical golden threshold tick marker along the bar
        float tickX = inner.Position.X + inner.Size.X * 0.68f;
        c.DrawRect(new Rect2(tickX - 1.5f, barY - 1.0f, 3.0f, barH + 2.0f), new Color(1.0f, 0.74f, 0.18f, 0.40f), true);
        c.DrawLine(new Vector2(tickX, barY - 1.5f), new Vector2(tickX, barY + barH + 1.5f), ColGoldTick, 2.0f, true);

        // 2 compact framed 22x22 px status-effect icons centered directly underneath the bar
        const float iconSize = 22.0f;
        const float iconGap = 6.0f;
        float iconY = barY + barH + 5.0f;
        float leftIconX = cx - iconSize - iconGap * 0.5f;
        float rightIconX = cx + iconGap * 0.5f;

        // Left: Cyan Stasis Tether
        Rect2 s0 = new(leftIconX, iconY, iconSize, iconSize);
        DrawSmallIconFrame(c, s0, new Color(0.24f, 0.80f, 0.94f, 0.78f));
        Vector2 sc0 = s0.GetCenter();
        c.DrawCircle(sc0, 6.5f, new Color(0.14f, 0.74f, 0.92f, 0.25f));
        c.DrawArc(sc0, 6.0f, -Mathf.Pi * 0.85f, -Mathf.Pi * 0.15f, 10, new Color(0.36f, 0.94f, 1.0f, 0.95f), 1.5f, true);
        c.DrawArc(sc0, 6.0f, Mathf.Pi * 0.15f, Mathf.Pi * 0.85f, 10, new Color(0.36f, 0.94f, 1.0f, 0.95f), 1.5f, true);
        c.DrawLine(sc0 + new Vector2(-4.0f, 0.0f), sc0 + new Vector2(4.0f, 0.0f), new Color(0.75f, 0.98f, 1.0f, 0.92f), 1.3f, true);
        c.DrawCircle(sc0, 2.2f, Colors.White);

        // Right: Crimson Bleed / Corrode
        Rect2 s1 = new(rightIconX, iconY, iconSize, iconSize);
        DrawSmallIconFrame(c, s1, new Color(0.92f, 0.26f, 0.28f, 0.78f));
        Vector2 sc1 = s1.GetCenter();
        c.DrawCircle(sc1, 6.5f, new Color(0.88f, 0.16f, 0.20f, 0.28f));
        c.DrawLine(sc1 + new Vector2(-5.5f, 4.5f), sc1 + new Vector2(5.5f, -5.5f), new Color(1.0f, 0.34f, 0.28f, 0.96f), 2.4f, true);
        c.DrawLine(sc1 + new Vector2(-4.5f, 3.5f), sc1 + new Vector2(4.5f, -4.5f), new Color(1.0f, 0.80f, 0.68f, 0.92f), 1.1f, true);
        c.DrawCircle(sc1 + new Vector2(3.5f, 4.5f), 2.0f, new Color(1.0f, 0.28f, 0.28f, 0.95f));
    }

    // =========================================================================
    // 3. TOP-LEFT PASSIVE / CORE MUTATION SLOTS
    // =========================================================================
    private void DrawTopLeftPassives(Control c)
    {
        const float margin = 18.0f;
        const float slotSize = 44.0f;
        const float barH = 4.0f;
        const float slotSpacing = 16.0f;

        // Top Passive Slot: Glowing Magenta-Violet Void Orb / Rift + 4px violet charge bar
        Vector2 p0 = new(margin, margin);
        Rect2 r0 = new(p0, new Vector2(slotSize, slotSize));
        Rect2 r0In = new(p0.X + 3.0f, p0.Y + 3.0f, slotSize - 6.0f, slotSize - 6.0f);
        c.DrawRect(new Rect2(p0.X - 1.0f, p0.Y - 1.0f, slotSize + 2.0f, slotSize + 2.0f), ColMetalShadow, true);
        c.DrawRect(r0, ColMetalDark, true);
        c.DrawRect(r0In, ColRecessBg, true);

        Vector2 c0 = r0.GetCenter();
        c.DrawCircle(c0, 15.0f, new Color(0.48f, 0.12f, 0.76f, 0.45f));
        c.DrawCircle(c0, 10.5f, new Color(0.84f, 0.28f, 1.00f, 0.34f));
        c.DrawArc(c0, 10.0f, 0.0f, Mathf.Tau, 28, new Color(0.88f, 0.42f, 1.00f, 0.92f), 2.5f, true);
        c.DrawArc(c0, 13.0f, _timelineTime * 0.8f, _timelineTime * 0.8f + Mathf.Pi * 1.15f, 16, new Color(0.96f, 0.72f, 1.00f, 0.80f), 1.3f, true);
        c.DrawCircle(c0, 5.5f, new Color(0.08f, 0.03f, 0.14f, 0.96f));
        c.DrawCircle(c0 + new Vector2(-2.0f, -2.0f), 1.8f, new Color(1.0f, 0.85f, 1.0f, 0.85f));
        DrawBeveledBoxFrame(c, r0, new Color(0.72f, 0.42f, 0.94f, 0.88f), ColMetalBevelLo);

        float charge0 = 0.78f + 0.14f * Mathf.Sin(_timelineTime * 1.1f);
        DrawPassiveChargeBar(c, new Vector2(p0.X, p0.Y + slotSize + 4.0f), slotSize, barH, charge0, new Color(0.78f, 0.34f, 1.00f, 0.98f));

        // Bottom Passive Slot: Glowing Cyan Crystalline Shard + 4px cyan charge bar
        Vector2 p1 = new(margin, margin + slotSize + slotSpacing);
        Rect2 r1 = new(p1, new Vector2(slotSize, slotSize));
        Rect2 r1In = new(p1.X + 3.0f, p1.Y + 3.0f, slotSize - 6.0f, slotSize - 6.0f);
        c.DrawRect(new Rect2(p1.X - 1.0f, p1.Y - 1.0f, slotSize + 2.0f, slotSize + 2.0f), ColMetalShadow, true);
        c.DrawRect(r1, ColMetalDark, true);
        c.DrawRect(r1In, ColRecessBg, true);

        Vector2 c1 = r1.GetCenter();
        c.DrawCircle(c1, 15.0f, new Color(0.06f, 0.44f, 0.64f, 0.45f));
        _shardPoly[0] = c1 + new Vector2(10.0f, -12.0f);
        _shardPoly[1] = c1 + new Vector2(12.0f, -3.0f);
        _shardPoly[2] = c1 + new Vector2(-4.0f, 12.0f);
        _shardPoly[3] = c1 + new Vector2(-12.0f, 11.0f);
        _shardPoly[4] = c1 + new Vector2(-9.0f, 2.0f);
        _shardPoly[5] = c1 + new Vector2(2.0f, -10.0f);
        c.DrawColoredPolygon(_shardPoly, new Color(0.14f, 0.72f, 0.96f, 0.94f));

        _shardFacetPoly[0] = _shardPoly[0];
        _shardFacetPoly[1] = c1 + new Vector2(3.0f, -1.0f);
        _shardFacetPoly[2] = _shardPoly[3];
        _shardFacetPoly[3] = _shardPoly[5];
        c.DrawColoredPolygon(_shardFacetPoly, new Color(0.58f, 0.95f, 1.00f, 0.94f));
        c.DrawPolyline(_shardPoly, new Color(0.84f, 0.99f, 1.00f, 0.92f), 1.2f, true);
        c.DrawCircle(c1 + new Vector2(-6.0f, -6.0f), 1.6f, new Color(0.80f, 0.98f, 1.0f, 0.90f));
        c.DrawCircle(c1 + new Vector2(8.0f, 7.0f), 1.4f, new Color(0.55f, 0.94f, 1.0f, 0.85f));
        DrawBeveledBoxFrame(c, r1, new Color(0.32f, 0.82f, 0.98f, 0.88f), ColMetalBevelLo);

        float charge1 = 0.64f + 0.16f * Mathf.Cos(_timelineTime * 0.95f);
        DrawPassiveChargeBar(c, new Vector2(p1.X, p1.Y + slotSize + 4.0f), slotSize, barH, charge1, new Color(0.24f, 0.88f, 1.00f, 0.98f));
    }

    private void DrawPassiveChargeBar(Control c, Vector2 pos, float width, float height, float ratio, Color fillCol)
    {
        c.DrawRect(new Rect2(pos, new Vector2(width, height)), ColMetalDark, true);
        float fillW = Mathf.Max(2.0f, (width - 2.0f) * Mathf.Clamp(ratio, 0.0f, 1.0f));
        c.DrawRect(new Rect2(pos.X + 1.0f, pos.Y + 1.0f, fillW, height - 2.0f), fillCol, true);
        c.DrawRect(new Rect2(pos, new Vector2(width, height)), new Color(0.30f, 0.38f, 0.48f, 0.70f), false, 1.0f);
    }

    // =========================================================================
    // 4. TOP-RIGHT MINIMAP (SINGLE INSTANCE ONLY)
    // =========================================================================
    private void DrawTopRightMinimap(Control c, Vector2 viewSize)
    {
        const float margin = 18.0f;
        const float mapSize = 146.0f;
        Vector2 mapPos = new(viewSize.X - margin - mapSize, margin);
        Rect2 outer = new(mapPos, new Vector2(mapSize, mapSize));
        Rect2 inner = new(mapPos.X + 4.0f, mapPos.Y + 4.0f, mapSize - 8.0f, mapSize - 8.0f);

        // Dark translucent abyss backdrop & metallic frame
        c.DrawRect(new Rect2(mapPos.X - 2.0f, mapPos.Y - 2.0f, mapSize + 4.0f, mapSize + 4.0f), ColMetalShadow, true);
        c.DrawRect(outer, ColMapBackdrop, true);

        // Subtle topographical grid crosshairs inside minimap
        Vector2 mapCenter = outer.GetCenter();
        c.DrawLine(new Vector2(inner.Position.X, mapCenter.Y), new Vector2(inner.End.X, mapCenter.Y), new Color(0.18f, 0.30f, 0.38f, 0.25f), 1.0f);
        c.DrawLine(new Vector2(mapCenter.X, inner.Position.Y), new Vector2(mapCenter.X, inner.End.Y), new Color(0.18f, 0.30f, 0.38f, 0.25f), 1.0f);

        // Topographical organic cavern contours / curved bridge outlines
        for (int i = 0; i < _polylineCount; i++)
        {
            Vector2[] worldPts = _worldPolylines[i];
            Vector2[] screenPts = _screenPolylines[i];
            for (int k = 0; k < worldPts.Length; k++)
            {
                screenPts[k] = WorldToMinimap(worldPts[k], inner);
            }
            c.DrawPolyline(screenPts, ColMapContourGlow, 3.2f, true);
            c.DrawPolyline(screenPts, ColMapContourLine, 1.2f, true);
        }

        // Live color-coded enemy dots (0 = orange-red mite, 1 = lime-green flagellate)
        for (int i = 0; i < _enemyCount; i++)
        {
            Vector2 mp = WorldToMinimap(_enemyWorldPositions[i], inner);
            int type = _enemyTypes[i];
            if (type == 0)
            {
                c.DrawCircle(mp, 4.2f, ColEnemyMiteGlow);
                c.DrawCircle(mp, 2.2f, ColEnemyMiteCore);
            }
            else if (type == 1)
            {
                c.DrawCircle(mp, 4.6f, ColEnemyFlagGlow);
                c.DrawCircle(mp, 2.4f, ColEnemyFlagCore);
            }
            else
            {
                c.DrawCircle(mp, 3.6f, new Color(0.45f, 0.88f, 1.0f, 0.45f));
                c.DrawCircle(mp, 1.8f, new Color(0.75f, 0.96f, 1.0f, 0.95f));
            }
        }

        // Bright pulsing white-gold vortex/player marker
        Vector2 vortexPt = WorldToMinimap(_vortexMinimapWorldPos, inner);
        float pulse = 0.5f + 0.5f * Mathf.Sin(_timelineTime * 4.2f);
        c.DrawCircle(vortexPt, 7.5f + pulse * 2.5f, new Color(1.0f, 0.84f, 0.36f, 0.22f + pulse * 0.16f));
        c.DrawArc(vortexPt, 5.2f + pulse * 1.4f, 0.0f, Mathf.Tau, 20, new Color(1.0f, 0.90f, 0.52f, 0.88f), 1.4f, true);
        c.DrawCircle(vortexPt, 2.8f, new Color(1.0f, 0.98f, 0.86f, 1.0f));

        // Sleek dark metallic border + corner tick accents
        DrawBeveledBoxFrame(c, outer, ColMetalBevelHi, ColMetalBevelLo);
        c.DrawRect(new Rect2(mapPos.X + 1.0f, mapPos.Y + 1.0f, mapSize - 2.0f, mapSize - 2.0f), ColMetalDark, false, 1.2f);

        const float tickLen = 10.0f;
        float x0 = mapPos.X;
        float y0 = mapPos.Y;
        float x1 = mapPos.X + mapSize;
        float y1 = mapPos.Y + mapSize;

        // Top-Left corner tick
        c.DrawLine(new Vector2(x0, y0), new Vector2(x0 + tickLen, y0), ColMapTick, 2.0f);
        c.DrawLine(new Vector2(x0, y0), new Vector2(x0, y0 + tickLen), ColMapTick, 2.0f);
        // Top-Right corner tick
        c.DrawLine(new Vector2(x1 - tickLen, y0), new Vector2(x1, y0), ColMapTick, 2.0f);
        c.DrawLine(new Vector2(x1, y0), new Vector2(x1, y0 + tickLen), ColMapTick, 2.0f);
        // Bottom-Left corner tick
        c.DrawLine(new Vector2(x0, y1 - tickLen), new Vector2(x0, y1), ColMapTick, 2.0f);
        c.DrawLine(new Vector2(x0, y1), new Vector2(x0 + tickLen, y1), ColMapTick, 2.0f);
        // Bottom-Right corner tick
        c.DrawLine(new Vector2(x1 - tickLen, y1), new Vector2(x1, y1), ColMapTick, 2.0f);
        c.DrawLine(new Vector2(x1, y1 - tickLen), new Vector2(x1, y1), ColMapTick, 2.0f);
    }

    private static Vector2 WorldToMinimap(Vector2 worldPos, Rect2 inner)
    {
        float nx = Mathf.Clamp((worldPos.X - WorldMinX) / (WorldMaxX - WorldMinX), 0.03f, 0.97f);
        float ny = Mathf.Clamp(1.0f - (worldPos.Y - WorldMinY) / (WorldMaxY - WorldMinY), 0.03f, 0.97f);
        return new Vector2(
            inner.Position.X + nx * inner.Size.X,
            inner.Position.Y + ny * inner.Size.Y);
    }

    // =========================================================================
    // INTERACTIVE CONTROLS HINT & HIGH-CONTRAST ARPG CURSOR RETICLE
    // =========================================================================
    private void DrawControlsHintPill(Control c, Font? font, Vector2 viewSize)
    {
        if (font == null) return;
        string text = _interactivePlayActive ? ControlsHintInteractive : ControlsHintShowcase;
        const int fontSize = 12;
        Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        float padX = 12.0f;
        float pillW = textSize.X + padX * 2.0f;
        float pillH = 22.0f;

        // Place cleanly along bottom-right / bottom-center without touching bottom-left hotbar
        float minX = 410.0f;
        float pillX = Mathf.Max(minX, viewSize.X - pillW - 18.0f);
        float pillY = viewSize.Y - pillH - 14.0f;
        Rect2 rect = new(pillX, pillY, pillW, pillH);

        c.DrawRect(rect, new Color(0.03f, 0.045f, 0.08f, 0.80f), true);
        DrawBeveledBoxFrame(c, rect, new Color(0.32f, 0.68f, 0.80f, 0.65f), ColMetalBevelLo);
        Vector2 textPos = new(pillX + padX, pillY + pillH - 6.0f);
        c.DrawString(font, textPos + new Vector2(1.0f, 1.0f), text, HorizontalAlignment.Left, -1, fontSize, ColTextOutline);
        c.DrawString(font, textPos, text, HorizontalAlignment.Left, -1, fontSize, ColTextSilver);
    }

    private void DrawCursorReticle(Control c)
    {
        Vector2 p = _cursorScreenPos;
        Color outerRing = _cursorHoveringEnemy
            ? new Color(1.00f, 0.36f, 0.24f, 0.96f)
            : new Color(0.36f, 0.94f, 1.00f, 0.94f);
        Color innerCore = _cursorHoveringEnemy
            ? new Color(1.00f, 0.86f, 0.38f, 1.00f)
            : new Color(1.00f, 0.94f, 0.72f, 1.00f);

        float r = (_cursorHoveringEnemy ? 14.5f : 11.5f) + _cursorClickPulse * 7.0f;

        // High-contrast dark backdrop so cursor is unmistakable on any background
        c.DrawArc(p, r, 0.0f, Mathf.Tau, 24, new Color(0.02f, 0.03f, 0.05f, 0.88f), 4.2f, true);
        c.DrawArc(p, r, 0.0f, Mathf.Tau, 24, outerRing, 1.9f, true);

        // 4 crisp crosshair ticks
        float innerTick = r - 4.0f;
        float outerTick = r + 5.5f;
        c.DrawLine(new Vector2(p.X - outerTick, p.Y), new Vector2(p.X - innerTick, p.Y), ColTextOutline, 3.4f, true);
        c.DrawLine(new Vector2(p.X + innerTick, p.Y), new Vector2(p.X + outerTick, p.Y), ColTextOutline, 3.4f, true);
        c.DrawLine(new Vector2(p.X, p.Y - outerTick), new Vector2(p.X, p.Y - innerTick), ColTextOutline, 3.4f, true);
        c.DrawLine(new Vector2(p.X, p.Y + innerTick), new Vector2(p.X, p.Y + outerTick), ColTextOutline, 3.4f, true);

        c.DrawLine(new Vector2(p.X - outerTick, p.Y), new Vector2(p.X - innerTick, p.Y), innerCore, 1.6f, true);
        c.DrawLine(new Vector2(p.X + innerTick, p.Y), new Vector2(p.X + outerTick, p.Y), innerCore, 1.6f, true);
        c.DrawLine(new Vector2(p.X, p.Y - outerTick), new Vector2(p.X, p.Y - innerTick), innerCore, 1.6f, true);
        c.DrawLine(new Vector2(p.X, p.Y + innerTick), new Vector2(p.X, p.Y + outerTick), innerCore, 1.6f, true);

        // Center pinpoint dot
        c.DrawCircle(p, 3.2f, ColTextOutline);
        c.DrawCircle(p, 1.9f, innerCore);
    }

    // =========================================================================
    // SHARED FRAME HELPERS (ZERO ALLOCATION)
    // =========================================================================
    private static void DrawSmallIconFrame(Control c, Rect2 rect, Color borderTint)
    {
        c.DrawRect(new Rect2(rect.Position.X - 1.0f, rect.Position.Y - 1.0f, rect.Size.X + 2.0f, rect.Size.Y + 2.0f), ColMetalShadow, true);
        c.DrawRect(rect, ColMetalDark, true);
        c.DrawRect(new Rect2(rect.Position.X + 2.0f, rect.Position.Y + 2.0f, rect.Size.X - 4.0f, rect.Size.Y - 4.0f), ColRecessBg, true);
        DrawBeveledBoxFrame(c, rect, borderTint, ColMetalBevelLo);
    }

    private static void DrawBeveledBoxFrame(Control c, Rect2 rect, Color hiCol, Color loCol)
    {
        float x0 = rect.Position.X;
        float y0 = rect.Position.Y;
        float x1 = rect.End.X;
        float y1 = rect.End.Y;

        c.DrawLine(new Vector2(x0, y0), new Vector2(x1, y0), hiCol, 1.4f);
        c.DrawLine(new Vector2(x0, y0), new Vector2(x0, y1), hiCol, 1.4f);
        c.DrawLine(new Vector2(x0, y1), new Vector2(x1, y1), loCol, 1.6f);
        c.DrawLine(new Vector2(x1, y0), new Vector2(x1, y1), loCol, 1.6f);
    }
}
