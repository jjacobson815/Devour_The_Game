using Godot;
using System;

namespace Accretion.Game;

/// <summary>
/// Combat feedback presentation layer for the Beauty Corner vertical slice.
/// Manages 4 pooled 3D additive radial sunburst hit-flash quads, a zero-allocation custom-drawn
/// CanvasLayer overlay for overhead microbe HP bars &amp; tiny status-effect icons, and a pool of
/// 6 bold floating combat text Labels anchored in the dark negative space around the vortex rim.
/// </summary>
public partial class BeautyCombatFeedback : Node3D
{
    private const int FlarePoolSize = 4;
    private const int BarSlotCount = 5;
    private const int CombatTextPoolSize = 6;
    private const float TimelineLoopDuration = 10.0f;

    private static readonly StringName ParamIntensity = new("u_intensity");
    private static readonly StringName ParamColorCore = new("u_color_core");
    private static readonly StringName ParamColorRay = new("u_color_ray");
    private static readonly StringName ParamSpin = new("u_spin");

    // ---- Interactive damage numbers (playtest finding F-06) ----
    /// <summary>Display scale: microbe HP fractions are shown as points out of this maximum (0.18 → "-540").</summary>
    public const float DisplayMaxHp = 3000.0f;
    private const int DamageStep = 10;
    private const int DamageTableSize = (int)(DisplayMaxHp / DamageStep) + 1; // 0..3000 step 10
    private const int InteractiveFontSize = 24;
    private const float CritPopScale = 1.22f;
    private const float LabelPadding = 4.0f;
    private const float MinLabelTopY = 64.0f; // keep clear of the top-centre Target Health frame

    // One-time pre-formatted tables so a hit never allocates a string.
    private static readonly string[] DamageStrings = BuildDamageTable("-{0:N0}");
    private static readonly string[] CritStrings = BuildDamageTable("-{0:N0}!");
    private static readonly string[] KillStrings = BuildDamageTable("-{0:N0} CONSUMED");

    private static readonly StringName ThemeFontSize = new("font_size");
    private static readonly StringName ThemeFontColor = new("font_color");

    private static readonly Color DamageColor = new(1.00f, 0.62f, 0.38f);
    private static readonly Color CritColor = new(1.00f, 0.84f, 0.22f);
    private static readonly Color KillColor = new(0.62f, 1.00f, 0.86f);
    private static readonly Color PlayerDamageColor = new(1.00f, 0.24f, 0.26f); // damage taken by the vortex (F-05)

    private static string[] BuildDamageTable(string format)
    {
        var table = new string[DamageTableSize];
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < DamageTableSize; i++) table[i] = string.Format(culture, format, i * DamageStep);
        return table;
    }

    /// <summary>Displayed damage points for an HP fraction (rounded to the nearest 10).</summary>
    public static int DamageToDisplay(float hpFraction)
        => Mathf.Clamp(Mathf.RoundToInt(hpFraction * DisplayMaxHp / DamageStep), 0, DamageTableSize - 1) * DamageStep;

    /// <summary>The exact popup string the interactive path shows for a hit (used by the playtest).</summary>
    public static string DamageText(float hpFraction, bool crit, bool killed)
    {
        int idx = DamageToDisplay(hpFraction) / DamageStep;
        return killed ? KillStrings[idx] : (crit ? CritStrings[idx] : DamageStrings[idx]);
    }

    private static readonly string[] CombatStrings =
    {
        "-540",
        "-1,200",
        "CRITICAL!",
        "-890",
        "-1,450",
        "CRITICAL!"
    };

    // Anchored in the darker negative space around the vortex perimeter (never over busy HUD/terrain)
    private static readonly Vector3[] CombatWorldAnchors =
    {
        new(3.00f, 2.75f, -0.40f),
        new(4.90f, 2.15f, -0.40f),
        new(6.25f, 0.95f, -0.30f),
        new(2.35f, 1.95f, -0.40f),
        new(5.55f, -0.65f, -0.20f),
        new(4.15f, -1.55f, 0.60f),
    };

    private static readonly Color[] CombatTextColors =
    {
        new(1.00f, 0.56f, 0.34f), // -540
        new(1.00f, 0.88f, 0.60f), // -1,200
        new(1.00f, 0.84f, 0.22f), // CRITICAL!
        new(1.00f, 0.60f, 0.38f), // -890
        new(1.00f, 0.90f, 0.64f), // -1,450
        new(1.00f, 0.82f, 0.20f), // CRITICAL!
    };

    private static readonly float[] CombatPhaseOffsets = { 0.35f, 1.85f, 1.15f, 2.40f, 0.70f, 1.50f };
    private static readonly bool[] CombatIsCritical = { false, false, true, false, false, true };

    // 5 overhead HP + status slots correspond to microbes 0, 1, 2, 4, 5
    private static readonly int[] TrackedMicrobeIndices = { 0, 1, 2, 4, 5 };
    private static readonly float[] TrackedHeightOffsets = { 0.62f, 0.60f, 0.78f, 0.56f, 0.54f };
    private static readonly Color[] TrackedBarColors =
    {
        new(0.95f, 0.22f, 0.24f), // Mite 0: crimson HP
        new(0.30f, 0.92f, 0.42f), // Mite 1: toxic green HP
        new(0.98f, 0.28f, 0.24f), // Mite 2 (Hero): bright crimson HP
        new(0.32f, 0.92f, 0.44f), // Swimmer 4: emerald HP
        new(0.96f, 0.36f, 0.22f), // Swimmer 5: orange-red HP
    };

    private const string RadialFlareShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform float u_intensity : hint_range(0.0, 8.0) = 1.0;
uniform float u_spin = 0.0;
uniform vec4 u_color_core : source_color = vec4(1.00, 0.96, 0.78, 1.0);
uniform vec4 u_color_ray : source_color = vec4(1.00, 0.66, 0.24, 1.0);

void fragment() {
	vec2 p = (UV - vec2(0.5)) * 2.0;
	float r = length(p);
	float ang = atan(p.y, p.x) + u_spin;

	float core = exp(-r * 6.5);
	float halo = exp(-r * 2.6) * 0.45;
	float ring = exp(-pow((r - 0.52) * 8.0, 2.0)) * 0.42;

	// 8 sharp anisotropic sunburst rays + 4 major cross spikes
	float rays8 = pow(abs(cos(ang * 4.0)), 14.0) * exp(-r * 2.2);
	float rays4 = pow(abs(cos(ang * 2.0)), 22.0) * exp(-r * 1.6) * 1.35;
	float edge_fade = 1.0 - smoothstep(0.70, 1.0, r);

	vec3 col = u_color_core.rgb * (core * 2.4 + rays4 * 0.95)
		+ u_color_ray.rgb * (rays8 * 1.4 + halo + ring);
	float alpha = clamp((core + rays4 + rays8 + halo + ring) * edge_fade, 0.0, 1.0);

	ALBEDO = col * u_intensity;
	ALPHA = alpha * clamp(u_intensity, 0.0, 1.0);
}
";

    private sealed partial class FeedbackOverlayControl : Control
    {
        public readonly Vector2[] BarPositions = new Vector2[BeautyMicrobeRig.TotalMicrobeCount];
        public readonly float[] HpRatios = new float[BeautyMicrobeRig.TotalMicrobeCount];
        public readonly bool[] BarVisible = new bool[BeautyMicrobeRig.TotalMicrobeCount];
        public readonly Color[] BarColors = new Color[BeautyMicrobeRig.TotalMicrobeCount];
        public readonly int[] IconA = new int[BeautyMicrobeRig.TotalMicrobeCount];
        public readonly int[] IconB = new int[BeautyMicrobeRig.TotalMicrobeCount];
        public int ActiveBarCount = BarSlotCount;

        public bool ShowHoverRing;
        public Vector2 HoverRingPos;
        public bool ShowLockRing;
        public Vector2 LockRingPos;
        public float PulseTime;

        private static readonly Color FrameBg = new(0.035f, 0.045f, 0.075f, 0.88f);
        private static readonly Color FrameBorder = new(0.28f, 0.42f, 0.52f, 0.92f);
        private static readonly Color IconBg = new(0.05f, 0.06f, 0.10f, 0.90f);
        private static readonly Color IconPoison = new(0.30f, 0.96f, 0.42f);
        private static readonly Color IconBurn = new(1.00f, 0.48f, 0.16f);
        private static readonly Color IconVoid = new(0.32f, 0.86f, 1.00f);
        private static readonly Color IconCrit = new(1.00f, 0.28f, 0.34f);

        public override void _Draw()
        {
            if (ShowLockRing)
            {
                float r = 34.0f + 3.0f * Mathf.Sin(PulseTime * 4.5f);
                float rot = PulseTime * 0.65f;
                for (int q = 0; q < 4; q++)
                {
                    float a0 = rot + q * Mathf.Pi * 0.5f + 0.18f;
                    float a1 = rot + q * Mathf.Pi * 0.5f + Mathf.Pi * 0.5f - 0.18f;
                    DrawArc(LockRingPos, r + 1.2f, a0, a1, 10, new Color(0.02f, 0.03f, 0.05f, 0.78f), 4.2f, true);
                    DrawArc(LockRingPos, r, a0, a1, 10, new Color(1.00f, 0.74f, 0.22f, 0.92f), 2.1f, true);
                }
            }
            if (ShowHoverRing)
            {
                float r = 28.0f + 2.5f * Mathf.Sin(PulseTime * 6.5f);
                DrawArc(HoverRingPos, r, 0.0f, Mathf.Tau, 28, new Color(0.36f, 0.94f, 1.00f, 0.85f), 1.8f, true);
            }

            const float barW = 64.0f;
            const float barH = 7.0f;
            const float iconSize = 11.0f;

            for (int i = 0; i < ActiveBarCount; i++)
            {
                if (!BarVisible[i]) continue;

                Vector2 pos = BarPositions[i];
                float x = pos.X - barW * 0.5f;
                float y = pos.Y;

                // Outer frame & dark track
                DrawRect(new Rect2(x - 1.5f, y - 1.5f, barW + 3.0f, barH + 3.0f), FrameBorder, filled: false, width: 1.2f);
                DrawRect(new Rect2(x, y, barW, barH), FrameBg, filled: true);

                // HP fill + specular top edge
                float fillW = Mathf.Clamp(HpRatios[i], 0.0f, 1.0f) * barW;
                if (fillW > 0.5f)
                {
                    Color fill = BarColors[i];
                    DrawRect(new Rect2(x, y, fillW, barH), fill, filled: true);
                    DrawRect(new Rect2(x, y, fillW, 2.0f), new Color(1.0f, 1.0f, 1.0f, 0.32f), filled: true);
                }

                // Two tiny status-effect icons centered directly above the bar
                float iconY = y - iconSize - 5.0f;
                float iconX0 = pos.X - iconSize - 2.5f;
                float iconX1 = pos.X + 2.5f;
                DrawStatusBadge(iconX0, iconY, iconSize, IconA[i]);
                DrawStatusBadge(iconX1, iconY, iconSize, IconB[i]);
            }
        }

        private void DrawStatusBadge(float x, float y, float size, int kind)
        {
            Color tint = kind switch
            {
                0 => IconPoison,
                1 => IconBurn,
                2 => IconVoid,
                _ => IconCrit,
            };

            DrawRect(new Rect2(x, y, size, size), IconBg, filled: true);
            DrawRect(new Rect2(x, y, size, size), tint * 0.85f, filled: false, width: 1.0f);

            float cx = x + size * 0.5f;
            float cy = y + size * 0.5f;
            switch (kind)
            {
                case 0: // Biohazard / poison trefoil
                    DrawCircle(new Vector2(cx, cy - 2.0f), 1.5f, tint);
                    DrawCircle(new Vector2(cx - 2.0f, cy + 1.6f), 1.5f, tint);
                    DrawCircle(new Vector2(cx + 2.0f, cy + 1.6f), 1.5f, tint);
                    break;
                case 1: // Flame / burn spike
                    DrawLine(new Vector2(cx, y + 2.0f), new Vector2(cx - 2.5f, y + size - 2.2f), tint, 1.5f);
                    DrawLine(new Vector2(cx, y + 2.0f), new Vector2(cx + 2.5f, y + size - 2.2f), tint, 1.5f);
                    DrawCircle(new Vector2(cx, cy + 1.2f), 2.0f, tint);
                    break;
                case 2: // Void-slow concentric ring
                    DrawCircle(new Vector2(cx, cy), 3.0f, tint);
                    DrawCircle(new Vector2(cx, cy), 1.3f, IconBg);
                    break;
                default: // Crit / armor-break crosshair
                    DrawLine(new Vector2(cx - 3.2f, cy), new Vector2(cx + 3.2f, cy), tint, 1.2f);
                    DrawLine(new Vector2(cx, cy - 3.2f), new Vector2(cx, cy + 3.2f), tint, 1.2f);
                    break;
            }
        }
    }

    private struct FlareSlot
    {
        public MeshInstance3D Quad;
        public ShaderMaterial Material;
    }

    private struct LiveFlare
    {
        public bool Active;
        public int TargetMicrobe;
        public Vector3 FallbackPos;
        public float Age;
        public float Duration;
        public float BaseScale;
        public Color CoreCol;
        public Color RayCol;
    }

    private struct LivePopup
    {
        public bool Active;
        public Vector3 WorldAnchor;
        public float Age;
        public float Duration;
        public bool IsCrit;
        public Color Tint;
    }

    private Camera3D _camera = null!;
    private BeautyMicrobeRig _microbes = null!;
    private CanvasLayer _canvasLayer = null!;
    private FeedbackOverlayControl _overlay = null!;
    private readonly FlareSlot[] _flares = new FlareSlot[FlarePoolSize];
    private readonly Label[] _combatLabels = new Label[CombatTextPoolSize];
    private readonly float[] _microbeFlashAccum = new float[BeautyMicrobeRig.TotalMicrobeCount];
    private readonly LiveFlare[] _liveFlares = new LiveFlare[FlarePoolSize];
    private readonly LivePopup[] _livePopups = new LivePopup[CombatTextPoolSize];
    private int _flareCursor;
    private float _interactiveTime;
    private bool _initialized;
    private bool _labelsInInteractiveStyle;
    private int _popupSerial;
    // Per-frame label layout scratch (screen centre + half extents), resolved for overlaps.
    private readonly Vector2[] _popCenter = new Vector2[CombatTextPoolSize];
    private readonly Vector2[] _popHalf = new Vector2[CombatTextPoolSize];
    private readonly bool[] _popVisible = new bool[CombatTextPoolSize];
    private readonly float[] _popAlpha = new float[CombatTextPoolSize];
    private readonly int[] _popOrder = new int[CombatTextPoolSize];

    public void SetOverlayVisible(bool visible)
    {
        if (_canvasLayer != null) _canvasLayer.Visible = visible;
    }

    public void Init(Camera3D camera, BeautyMicrobeRig microbes)
    {
        _camera = camera;
        _microbes = microbes;

        if (_initialized)
        {
            for (int i = GetChildCount() - 1; i >= 0; i--)
            {
                Node child = GetChild(i);
                RemoveChild(child);
                child.QueueFree();
            }
        }

        // 1. 4 pooled additive 3D radial sunburst hit-flash quads
        var flareShader = new Shader { Code = RadialFlareShaderCode };
        var quadMesh = new QuadMesh { Size = new Vector2(1.95f, 1.95f) };
        for (int i = 0; i < FlarePoolSize; i++)
        {
            var mat = new ShaderMaterial { Shader = flareShader };
            mat.SetShaderParameter(ParamColorCore, new Color(1.00f, 0.96f, 0.78f));
            mat.SetShaderParameter(ParamColorRay, new Color(1.00f, 0.64f, 0.22f));
            mat.SetShaderParameter(ParamIntensity, 0.0f);
            mat.SetShaderParameter(ParamSpin, 0.0f);

            var mi = new MeshInstance3D
            {
                Name = $"HitFlare_{i}",
                Mesh = quadMesh,
                MaterialOverride = mat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(mi);
            _flares[i] = new FlareSlot { Quad = mi, Material = mat };
        }

        // 2. CanvasLayer (Layer = 1) for crisp overhead bars/icons + floating combat text pool
        _canvasLayer = new CanvasLayer
        {
            Name = "CombatFeedbackLayer",
            Layer = 1,
        };
        AddChild(_canvasLayer);

        _overlay = new FeedbackOverlayControl
        {
            Name = "OverheadStatusOverlay",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _canvasLayer.AddChild(_overlay);

        for (int i = 0; i < BarSlotCount; i++)
        {
            _overlay.BarColors[i] = TrackedBarColors[i];
            _overlay.IconA[i] = i switch { 0 => 0, 1 => 0, 2 => 1, 3 => 2, _ => 0 };
            _overlay.IconB[i] = i switch { 0 => 1, 1 => 3, 2 => 3, 3 => 0, _ => 2 };
        }

        // 3. Pre-allocated pool of 6 bold outlined floating combat text Labels
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            bool isCrit = CombatIsCritical[i];
            int fontSize = ShowcaseFontSize(i);

            var lbl = new Label
            {
                Name = $"CombatText_{i}",
                Text = CombatStrings[i],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
            lbl.AddThemeFontSizeOverride("font_size", fontSize);
            lbl.AddThemeColorOverride("font_color", CombatTextColors[i]);
            lbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.015f, 0.05f, 0.96f));
            lbl.AddThemeConstantOverride("outline_size", 6);
            lbl.AddThemeColorOverride("font_shadow_color", new Color(0.0f, 0.0f, 0.0f, 0.85f));
            lbl.AddThemeConstantOverride("shadow_offset_x", 2);
            lbl.AddThemeConstantOverride("shadow_offset_y", 2);
            lbl.AddThemeConstantOverride("shadow_outline_size", 4);

            _canvasLayer.AddChild(lbl);
            _combatLabels[i] = lbl;
        }

        _initialized = true;
        UpdateFeedback(0.0f, 0.0f);
    }

    public void UpdateFeedback(float timelineTime, float dt)
    {
        if (!_initialized || _camera == null || _microbes == null) return;

        _overlay.ActiveBarCount = BarSlotCount;
        _overlay.ShowHoverRing = false;
        _overlay.ShowLockRing = false;
        for (int i = 0; i < BarSlotCount; i++)
        {
            _overlay.BarColors[i] = TrackedBarColors[i];
        }

        float t = Mathf.PosMod(timelineTime, TimelineLoopDuration);

        if (_labelsInInteractiveStyle) ApplyShowcaseLabelStyle();
        UpdateHitFlashesAndFlares(t);
        UpdateOverheadBars();
        UpdateFloatingCombatText(t);
    }

    private void ApplyShowcaseLabelStyle()
    {
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            Label lbl = _combatLabels[i];
            lbl.Text = CombatStrings[i];
            lbl.AddThemeFontSizeOverride(ThemeFontSize, ShowcaseFontSize(i));
            lbl.AddThemeColorOverride(ThemeFontColor, CombatTextColors[i]);
            lbl.ResetSize();
        }
        _labelsInInteractiveStyle = false;
    }

    private void ApplyInteractiveLabelStyle()
    {
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            Label lbl = _combatLabels[i];
            lbl.AddThemeFontSizeOverride(ThemeFontSize, InteractiveFontSize);
            lbl.AddThemeColorOverride(ThemeFontColor, Colors.White); // tinted per hit through Modulate
        }
        _labelsInInteractiveStyle = true;
    }

    private static int ShowcaseFontSize(int i) => CombatIsCritical[i] ? 29 : (i == 1 || i == 4 ? 26 : 23);

    public void ResetInteractiveFeedback()
    {
        if (!_initialized) return;
        for (int i = 0; i < FlarePoolSize; i++)
        {
            _liveFlares[i].Active = false;
            _flares[i].Quad.Visible = false;
        }
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            _livePopups[i].Active = false;
            _combatLabels[i].Visible = false;
        }
        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            _microbeFlashAccum[m] = 0.0f;
            _microbes?.SetHitFlash(m, 0.0f);
        }
        if (_overlay != null)
        {
            _overlay.ShowHoverRing = false;
            _overlay.ShowLockRing = false;
        }
    }

    /// <summary>
    /// Spawn a hit flare and (when <paramref name="damageFraction"/> ≥ 0) a floating damage number showing the
    /// real HP removed, scaled by <see cref="DisplayMaxHp"/>. Crits get gold styling and a larger pop; killing blows
    /// read "-N CONSUMED". Pass a negative fraction for a flare-only accent.
    /// </summary>
    public void TriggerInteractiveHit(
        int targetMicrobe,
        Vector3 worldHitPos,
        Vector3 popupAnchorPos,
        float damageFraction,
        bool isCrit,
        bool killed,
        Color coreCol,
        Color rayCol,
        float scale = 1.25f,
        bool playerDamage = false)
    {
        if (!_initialized) return;

        int fIdx = _flareCursor;
        _flareCursor = (_flareCursor + 1) % FlarePoolSize;
        _liveFlares[fIdx] = new LiveFlare
        {
            Active = true,
            TargetMicrobe = targetMicrobe,
            FallbackPos = worldHitPos,
            Age = 0.0f,
            Duration = 0.56f,
            BaseScale = scale,
            CoreCol = coreCol,
            RayCol = rayCol,
        };

        if (damageFraction < 0.0f) return;
        if (!_labelsInInteractiveStyle) ApplyInteractiveLabelStyle();

        // F-07: reuse a free label, else the oldest one — never a fixed slot that may still be on screen.
        int pIdx = 0;
        float oldest = -1.0f;
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            if (!_livePopups[i].Active) { pIdx = i; oldest = float.MaxValue; break; }
            if (_livePopups[i].Age > oldest) { oldest = _livePopups[i].Age; pIdx = i; }
        }

        // Seed a small horizontal stagger so simultaneous AoE hits fan out before overlap resolution.
        float stagger = ((_popupSerial++ % 3) - 1) * 0.38f;

        Label lbl = _combatLabels[pIdx];
        lbl.Text = DamageText(damageFraction, isCrit, killed);
        lbl.ResetSize();

        _livePopups[pIdx] = new LivePopup
        {
            Active = true,
            WorldAnchor = popupAnchorPos + new Vector3(stagger, 0.0f, 0.0f),
            Age = 0.0f,
            Duration = 1.35f,
            IsCrit = isCrit || killed,
            Tint = playerDamage ? PlayerDamageColor : (killed ? KillColor : (isCrit ? CritColor : DamageColor)),
        };
    }

    // ---- Playtest read-only accessors ----
    public int CombatTextPoolCount => CombatTextPoolSize;

    /// <summary>Screen rect, text and alpha of an on-screen interactive popup (test-only; allocates the text string).</summary>
    public bool TryGetPopupDebug(int index, out string text, out Rect2 rect, out float alpha)
    {
        text = ""; rect = default; alpha = 0.0f;
        if ((uint)index >= CombatTextPoolSize || !_livePopups[index].Active || !_popVisible[index]) return false;
        text = _combatLabels[index].Text;
        rect = new Rect2(_popCenter[index] - _popHalf[index], _popHalf[index] * 2.0f);
        alpha = _popAlpha[index];
        return true;
    }

    /// <summary>Screen rect covered by microbe <paramref name="m"/>'s overhead HP bar + status icons, if drawn.</summary>
    public bool TryGetBarRect(int m, out Rect2 rect)
    {
        rect = default;
        if (_overlay == null || (uint)m >= BeautyMicrobeRig.TotalMicrobeCount || !_overlay.BarVisible[m]) return false;
        rect = BarRect(_overlay.BarPositions[m]);
        return true;
    }

    // Matches FeedbackOverlayControl._Draw: 64×7 bar (+1.5 frame) with 11 px icons 5 px above it.
    private static Rect2 BarRect(Vector2 pos) => new(pos.X - 34.0f, pos.Y - 18.0f, 68.0f, 27.0f);

    public void UpdateInteractiveFeedback(float dt, int hoveredMicrobe, int lockedMicrobe)
    {
        if (!_initialized || _camera == null || _microbes == null) return;

        _interactiveTime += dt;
        _overlay.PulseTime = _interactiveTime;

        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            _microbeFlashAccum[m] = 0.0f;
        }

        // Update live flares
        for (int i = 0; i < FlarePoolSize; i++)
        {
            ref LiveFlare lf = ref _liveFlares[i];
            ref FlareSlot slot = ref _flares[i];
            if (!lf.Active)
            {
                slot.Quad.Visible = false;
                continue;
            }

            lf.Age += dt;
            if (lf.Age >= lf.Duration)
            {
                lf.Active = false;
                slot.Quad.Visible = false;
                continue;
            }

            float u = lf.Age / lf.Duration;
            float punch = u < 0.14f ? u / 0.14f : Mathf.Pow(1.0f - (u - 0.14f) / 0.86f, 1.85f);
            float intensity = punch * 2.75f;
            float flashAmt = Mathf.Clamp(punch * 0.98f, 0.0f, 1.0f);
            if ((uint)lf.TargetMicrobe < BeautyMicrobeRig.TotalMicrobeCount && flashAmt > _microbeFlashAccum[lf.TargetMicrobe])
            {
                _microbeFlashAccum[lf.TargetMicrobe] = flashAmt;
            }

            Vector3 anchor = ((uint)lf.TargetMicrobe < BeautyMicrobeRig.TotalMicrobeCount && _microbes.IsMicrobeAlive(lf.TargetMicrobe))
                ? _microbes.GetMicrobeAnchor(lf.TargetMicrobe)
                : lf.FallbackPos;
            Vector3 toCam = (_camera.GlobalPosition - anchor).Normalized();
            float scale = lf.BaseScale * Mathf.Lerp(0.58f, 1.30f, Mathf.Sin(u * Mathf.Pi * 0.65f));

            slot.Quad.Visible = true;
            slot.Quad.GlobalTransform = new Transform3D(
                _camera.GlobalBasis.Scaled(Vector3.One * scale),
                anchor + toCam * 0.48f);
            slot.Material.SetShaderParameter(ParamIntensity, intensity);
            slot.Material.SetShaderParameter(ParamColorCore, lf.CoreCol);
            slot.Material.SetShaderParameter(ParamColorRay, lf.RayCol);
            slot.Material.SetShaderParameter(ParamSpin, u * 1.15f + i * 0.6f);
        }

        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            _microbes.SetHitFlash(m, _microbeFlashAccum[m]);
        }

        // Overhead bars for all alive microbes
        _overlay.ActiveBarCount = BeautyMicrobeRig.TotalMicrobeCount;
        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            if (!_microbes.IsMicrobeAlive(m))
            {
                _overlay.BarVisible[m] = false;
                continue;
            }

            float hp = _microbes.GetMicrobeHpRatio(m);
            bool showBar = hp < 0.995f || m == hoveredMicrobe || m == lockedMicrobe || m == 0 || m == 1 || m == 2 || m == 4 || m == 5;
            Vector3 anchor = _microbes.GetMicrobeAnchor(m);
            Vector3 barWorld = anchor + new Vector3(0.0f, m < 4 ? 0.68f : 0.56f, 0.0f);
            if (!showBar || _camera.IsPositionBehind(barWorld))
            {
                _overlay.BarVisible[m] = false;
                continue;
            }

            _overlay.BarVisible[m] = true;
            _overlay.BarPositions[m] = _camera.UnprojectPosition(barWorld);
            _overlay.HpRatios[m] = hp;
            _overlay.BarColors[m] = m < 4
                ? (hp < 0.45f ? new Color(0.98f, 0.24f, 0.24f) : new Color(0.95f, 0.34f, 0.24f))
                : new Color(0.32f, 0.94f, 0.46f);
            _overlay.IconA[m] = m & 3;
            _overlay.IconB[m] = (m + 1) & 3;
        }

        // Hover & Target-Lock rings
        _overlay.ShowHoverRing = false;
        if ((uint)hoveredMicrobe < BeautyMicrobeRig.TotalMicrobeCount && _microbes.IsMicrobeAlive(hoveredMicrobe))
        {
            Vector3 p = _microbes.GetMicrobeAnchor(hoveredMicrobe);
            if (!_camera.IsPositionBehind(p))
            {
                _overlay.ShowHoverRing = true;
                _overlay.HoverRingPos = _camera.UnprojectPosition(p);
            }
        }
        _overlay.ShowLockRing = false;
        if ((uint)lockedMicrobe < BeautyMicrobeRig.TotalMicrobeCount && _microbes.IsMicrobeAlive(lockedMicrobe))
        {
            Vector3 p = _microbes.GetMicrobeAnchor(lockedMicrobe);
            if (!_camera.IsPositionBehind(p))
            {
                _overlay.ShowLockRing = true;
                _overlay.LockRingPos = _camera.UnprojectPosition(p);
            }
        }
        _overlay.QueueRedraw();

        // Update live floating combat text: 1) desired positions, 2) resolve overlaps (F-07), 3) apply.
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            ref LivePopup lp = ref _livePopups[i];
            _popVisible[i] = false;
            if (!lp.Active) continue;

            lp.Age += dt;
            if (lp.Age >= lp.Duration)
            {
                lp.Active = false;
                continue;
            }

            float u = lp.Age / lp.Duration;
            Vector3 worldPos = lp.WorldAnchor + new Vector3(0.0f, u * 0.72f, 0.0f);
            if (_camera.IsPositionBehind(worldPos)) continue;

            float pop = lp.IsCrit
                ? (u < 0.15f ? Mathf.Lerp(1.48f, 1.05f, u / 0.15f) : Mathf.Lerp(1.05f, 0.96f, (u - 0.15f) / 0.85f)) * CritPopScale
                : (u < 0.12f ? Mathf.Lerp(1.22f, 1.00f, u / 0.12f) : 1.00f);

            _popVisible[i] = true;
            _popCenter[i] = _camera.UnprojectPosition(worldPos);
            _popHalf[i] = _combatLabels[i].GetCombinedMinimumSize() * (0.5f * pop) + new Vector2(LabelPadding, LabelPadding);
            _popAlpha[i] = Mathf.Clamp(u < 0.10f ? u / 0.10f : (u > 0.68f ? 1.0f - (u - 0.68f) / 0.32f : 1.0f), 0.0f, 1.0f);
        }

        ResolvePopupOverlaps();

        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            Label lbl = _combatLabels[i];
            if (!_popVisible[i])
            {
                lbl.Visible = false;
                continue;
            }

            ref LivePopup lp = ref _livePopups[i];
            Vector2 baseHalf = lbl.Size * 0.5f;
            float pop = (_popHalf[i].Y - LabelPadding) / Mathf.Max(lbl.GetCombinedMinimumSize().Y * 0.5f, 1.0f);
            lbl.PivotOffset = baseHalf;
            lbl.Position = _popCenter[i] - baseHalf;
            lbl.Scale = new Vector2(pop, pop);
            lbl.Modulate = new Color(lp.Tint.R, lp.Tint.G, lp.Tint.B, _popAlpha[i]);
            lbl.Visible = true;
        }
    }

    /// <summary>
    /// Greedy, oldest-first label placement: each popup is settled against the popups already placed (older ones,
    /// so text people are already reading stays still) and against every drawn HP bar. It is pushed upward past each
    /// conflict; if that would cross the top margin it searches downward from its desired spot instead.
    /// Fixed-size arrays only (zero allocation).
    /// </summary>
    private void ResolvePopupOverlaps()
    {
        int count = 0;
        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            if (!_popVisible[i]) continue;
            int k = count++;
            while (k > 0 && _livePopups[_popOrder[k - 1]].Age < _livePopups[i].Age) { _popOrder[k] = _popOrder[k - 1]; k--; }
            _popOrder[k] = i;
        }

        for (int n = 0; n < count; n++)
        {
            int i = _popOrder[n];
            float desiredY = _popCenter[i].Y;
            if (!TrySettle(i, n, up: true))
            {
                _popCenter[i].Y = desiredY;
                TrySettle(i, n, up: false);
            }
        }
    }

    private bool TrySettle(int i, int placedCount, bool up)
    {
        const int maxSteps = 24;
        for (int step = 0; step < maxSteps; step++)
        {
            bool moved = false;
            for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
            {
                if (!_overlay.BarVisible[m]) continue;
                Rect2 bar = BarRect(_overlay.BarPositions[m]);
                if (Overlaps(_popCenter[i], _popHalf[i], bar.GetCenter(), bar.Size * 0.5f))
                {
                    _popCenter[i].Y = up ? bar.Position.Y - _popHalf[i].Y - 0.5f : bar.End.Y + _popHalf[i].Y + 0.5f;
                    moved = true;
                }
            }
            for (int n = 0; n < placedCount; n++)
            {
                int j = _popOrder[n];
                if (Overlaps(_popCenter[i], _popHalf[i], _popCenter[j], _popHalf[j]))
                {
                    _popCenter[i].Y = up ? _popCenter[j].Y - _popHalf[j].Y - _popHalf[i].Y - 0.5f
                                         : _popCenter[j].Y + _popHalf[j].Y + _popHalf[i].Y + 0.5f;
                    moved = true;
                }
            }
            if (up && _popCenter[i].Y - _popHalf[i].Y < MinLabelTopY) return false;
            if (!moved) return true;
        }
        return false;
    }

    private static bool Overlaps(Vector2 ca, Vector2 ha, Vector2 cb, Vector2 hb)
        => Mathf.Abs(ca.X - cb.X) < ha.X + hb.X && Mathf.Abs(ca.Y - cb.Y) < ha.Y + hb.Y;

    private void UpdateHitFlashesAndFlares(float t)
    {
        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            _microbeFlashAccum[m] = 0.0f;
        }

        // 4 deterministic scripted flare channels hitting primary bridge/vortex microbes
        // Slot 0: Mite 0 (upper-left ledge)
        // Slot 1: Mite 2 (lower-right Hero Target)
        // Slot 2: Mite 1 (central junction)
        // Slot 3: Swimmer 5 (mid-left vortex approach)
        EvaluateFlareSlot(0, targetMicrobe: 0, t, period: 2.50f, phase: 0.15f,
            coreCol: new Color(1.00f, 0.96f, 0.78f), rayCol: new Color(1.00f, 0.62f, 0.18f), baseScale: 1.05f);
        EvaluateFlareSlot(1, targetMicrobe: 2, t, period: 2.50f, phase: 0.95f,
            coreCol: new Color(1.00f, 0.96f, 0.75f), rayCol: new Color(1.00f, 0.56f, 0.24f), baseScale: 1.32f);
        EvaluateFlareSlot(2, targetMicrobe: 1, t, period: 3.333f, phase: 1.90f,
            coreCol: new Color(0.92f, 0.98f, 1.00f), rayCol: new Color(0.45f, 0.85f, 1.00f), baseScale: 1.00f);
        EvaluateFlareSlot(3, targetMicrobe: 5, t, period: 3.333f, phase: 0.60f,
            coreCol: new Color(1.00f, 0.92f, 0.88f), rayCol: new Color(0.96f, 0.42f, 0.92f), baseScale: 0.92f);

        for (int m = 0; m < BeautyMicrobeRig.TotalMicrobeCount; m++)
        {
            _microbes.SetHitFlash(m, _microbeFlashAccum[m]);
        }
    }

    private void EvaluateFlareSlot(
        int slotIdx,
        int targetMicrobe,
        float t,
        float period,
        float phase,
        Color coreCol,
        Color rayCol,
        float baseScale)
    {
        ref FlareSlot slot = ref _flares[slotIdx];
        float localT = Mathf.PosMod(t + phase, period);
        const float activeDur = 0.68f;

        if (localT > activeDur)
        {
            slot.Quad.Visible = false;
            return;
        }

        float u = localT / activeDur;
        // Fast punch-in (0..0.14), crisp exponential decay (0.14..1.0)
        float punch = u < 0.14f ? u / 0.14f : Mathf.Pow(1.0f - (u - 0.14f) / 0.86f, 1.85f);
        float intensity = punch * 2.65f;
        float flashAmt = Mathf.Clamp(punch * 0.95f, 0.0f, 1.0f);
        if (flashAmt > _microbeFlashAccum[targetMicrobe])
        {
            _microbeFlashAccum[targetMicrobe] = flashAmt;
        }

        Vector3 anchor = _microbes.GetMicrobeAnchor(targetMicrobe);
        Vector3 toCam = (_camera.GlobalPosition - anchor).Normalized();
        float scale = baseScale * Mathf.Lerp(0.55f, 1.25f, Mathf.Sin(u * Mathf.Pi * 0.65f));

        slot.Quad.Visible = true;
        slot.Quad.GlobalTransform = new Transform3D(
            _camera.GlobalBasis.Scaled(Vector3.One * scale),
            anchor + toCam * 0.48f);

        slot.Material.SetShaderParameter(ParamIntensity, intensity);
        slot.Material.SetShaderParameter(ParamColorCore, coreCol);
        slot.Material.SetShaderParameter(ParamColorRay, rayCol);
        slot.Material.SetShaderParameter(ParamSpin, u * 0.95f + slotIdx * 0.6f);
    }

    private void UpdateOverheadBars()
    {
        for (int i = 0; i < BarSlotCount; i++)
        {
            int mIdx = TrackedMicrobeIndices[i];
            Vector3 worldPos = _microbes.GetMicrobeAnchor(mIdx) + new Vector3(0.0f, TrackedHeightOffsets[i], 0.0f);

            if (_camera.IsPositionBehind(worldPos))
            {
                _overlay.BarVisible[i] = false;
                continue;
            }

            Vector2 screenPos = _camera.UnprojectPosition(worldPos);
            _overlay.BarVisible[i] = true;
            _overlay.BarPositions[i] = screenPos;
            _overlay.HpRatios[i] = _microbes.GetMicrobeHpRatio(mIdx);
        }

        _overlay.QueueRedraw();
    }

    private void UpdateFloatingCombatText(float t)
    {
        const float cyclePeriod = 2.50f;
        const float visibleDur = 1.95f;

        for (int i = 0; i < CombatTextPoolSize; i++)
        {
            Label lbl = _combatLabels[i];
            float localT = Mathf.PosMod(t + CombatPhaseOffsets[i], cyclePeriod);

            if (localT > visibleDur)
            {
                lbl.Visible = false;
                continue;
            }

            float u = localT / visibleDur;
            Vector3 worldPos = CombatWorldAnchors[i] + new Vector3(0.0f, u * 0.58f, 0.0f);
            if (_camera.IsPositionBehind(worldPos))
            {
                lbl.Visible = false;
                continue;
            }

            Vector2 screenPos = _camera.UnprojectPosition(worldPos);

            // Fade in (0..0.10), hold, smooth fade out (0.72..1.0)
            float alpha = u < 0.10f
                ? u / 0.10f
                : (u > 0.72f ? 1.0f - (u - 0.72f) / 0.28f : 1.0f);
            alpha = Mathf.Clamp(alpha, 0.0f, 1.0f);

            // Critical scale pop
            float pop = CombatIsCritical[i]
                ? (u < 0.14f ? Mathf.Lerp(1.42f, 1.04f, u / 0.14f) : Mathf.Lerp(1.04f, 0.96f, (u - 0.14f) / 0.86f))
                : (u < 0.12f ? Mathf.Lerp(1.18f, 1.00f, u / 0.12f) : 1.00f);

            Vector2 halfSize = lbl.Size * 0.5f;
            lbl.PivotOffset = halfSize;
            lbl.Position = screenPos - halfSize;
            lbl.Scale = new Vector2(pop, pop);
            lbl.Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
            lbl.Visible = true;
        }
    }
}
