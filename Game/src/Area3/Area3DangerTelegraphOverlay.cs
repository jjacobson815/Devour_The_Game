using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation, colorblind-safe (amber/cyan/violet/white + distinct geometric patterns) 2D projected danger
/// telegraph overlay for Area 3 (Orbital Defense Grid), modeled directly on <see cref="Area2DangerTelegraphOverlay"/>.
/// Draws only what the simulation already knows:
/// 1) Phase 1 Planetary Aegis Grid 45-tick repulsor pulse warning ring + outward shove vector.
/// 2) Phase 2 Orbital Core Reactor 60-tick EMP shockwave countdown ring + radial spikes.
/// 3) Phase 2 Orbital Core Reactor tractor-pull radius and active tether line with inward chevrons.
/// 4) Boss contact danger ring (when MassResistance &gt; PullThreshold).
/// 5) Magnetic Containment Pylon tether-drag rings (140u) and active drag line.
/// 6) Dangerous Defense Fleet Interceptors and EMP Containment Mines (MassResistance &gt; PullThreshold).
/// 7) SE Crushing Pressure zone countdown ring + orbit-shield status tag.
/// </summary>
public partial class Area3DangerTelegraphOverlay : CanvasLayer
{
    private const float SimToWorldScale = IsometricStadiumRenderer.SimToWorldScale;
    private const float HazardWarnRange = 300f;
    private const float PylonWarnRange = 260f;
    private const float PylonTetherRadius = 140f;
    private const int RingSegments = 32;

    // Colorblind-safe Okabe-Ito-derived high-contrast palette (no red-vs-green reliance).
    private static readonly Color ColAmberDanger = new(0.95f, 0.65f, 0.08f, 0.94f);
    private static readonly Color ColCyanPull = new(0.34f, 0.84f, 0.98f, 0.94f);
    private static readonly Color ColWhiteHigh = new(0.97f, 0.98f, 1.00f, 0.96f);
    private static readonly Color ColOutlineDark = new(0.02f, 0.04f, 0.08f, 0.92f);
    private static readonly Color ColEmpViolet = new(0.84f, 0.56f, 0.98f, 0.94f);

    private const string TagPulseWarning = "REPULSOR PULSE";
    private const string TagEmpWarning = "EMP SHOCKWAVE";
    private const string TagTractorPull = "TRACTOR PULL \u2014 DASH";
    private const string TagTetherDrag = "MAGNETIC TETHER";
    private const string TagPressureUnsafe = "PRESSURE: NEED 4 ORBIT";
    private const string TagPressureSafe = "PRESSURE SHIELDED (4+)";

    private Control _canvas = null!;
    private SimHost? _host;
    private Camera3D? _cam;
    private int _playerId;
    private float _elapsed;

    // Pre-allocated screen-space geometry buffers (zero per-frame allocations).
    private readonly Vector2[] _ringPts = new Vector2[RingSegments + 1];
    private readonly Vector2[] _chevronPts = new Vector2[3];

    public override void _Ready()
    {
        Layer = 1;
        Visible = false;
        _canvas = new Control
        {
            Name = "Area3DangerTelegraphCanvas",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _canvas.Draw += OnCanvasDraw;
        AddChild(_canvas);
    }

    public void Sync(SimHost? host, int playerId, Camera3D? cam, float delta, bool allowVisible)
    {
        _host = host;
        _playerId = playerId;
        _cam = cam;
        _elapsed += delta;

        bool show = allowVisible
            && host != null
            && host.IsCampaign
            && cam != null
            && playerId >= 0
            && playerId < host.Singularities.Count
            && host.Singularities[playerId].Alive
            && host.Singularities[playerId].TierIndex == 3
            && host.Outcome == MatchOutcome.Ongoing
            && host.GetArena(3).Orbital != null;

        Visible = show;
        if (show) _canvas.QueueRedraw();
    }

    public void HideOverlay()
    {
        Visible = false;
    }

    private void OnCanvasDraw() => DrawTelegraphs(_canvas);

    private void DrawTelegraphs(Control c)
    {
        if (_host == null || _cam == null || _playerId < 0 || _playerId >= _host.Singularities.Count) return;
        var s = _host.Singularities[_playerId];
        if (!s.Alive || s.TierIndex != 3) return;

        var (arena, myIdx) = _host.SlotOf(_playerId);
        var world = arena.World;
        if (myIdx < 0 || myIdx >= world.AttractorCount) return;

        ref readonly var at = ref world.Attractors[myIdx];
        if (at.Active == 0) return;

        Font font = ThemeDB.FallbackFont;
        Vector2 view = c.GetViewportRect().Size;
        float sc = Mathf.Clamp(view.Y / 1080f, 0.65f, 1.25f);
        int tagSize = Math.Max(14, Mathf.RoundToInt(15f * sc));

        DrawOrbitalHazardsAndPylons(c, font, tagSize, world, in at);
        DrawCrushingPressureZones(c, font, tagSize, world, in at);

        if (world.Orbital is { } orbital)
            DrawOrbitalBossTelegraphs(c, font, tagSize, world, orbital, in at);
    }

    private void DrawOrbitalHazardsAndPylons(Control c, Font font, int tagSize, GravityWorld world, in Attractor at)
    {
        float hazSq = HazardWarnRange * HazardWarnRange;
        float pylonSq = PylonWarnRange * PylonWarnRange;

        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0) continue;

            if (b.Class == BodyClass.Hazard && b.MassResistance > at.PullThreshold)
            {
                float dSq = NumVec2.DistanceSquared(b.Position, at.Position);
                if (dSq > hazSq) continue;

                float contactR = at.HorizonRadius + GravityWorld.HazardRadius(b.Mass);
                DrawProjectedDashedRing(c, world, b.Position, contactR, 10, ColAmberDanger, 2.2f, _elapsed * 1.4f);
                DrawProjectedSpikes(c, world, b.Position, contactR, 6, 4.5f, ColWhiteHigh, 1.6f, _elapsed * 1.4f);

                float speedSq = b.Velocity.LengthSquared();
                if (speedSq > 64f)
                {
                    float sp = MathF.Sqrt(speedSq);
                    NumVec2 dir = b.Velocity / sp;
                    NumVec2 p0 = b.Position + dir * contactR;
                    NumVec2 p1 = b.Position + dir * (contactR + MathF.Min(35f, sp * 0.5f));
                    DrawProjectedLine(c, world, p0, p1, ColWhiteHigh, 2.0f);
                }
            }
            else if (b.Class == BodyClass.Tethered && b.VisualType == OrbitalVisual.MagneticPylon && b.Anchor < 0)
            {
                float dSq = NumVec2.DistanceSquared(b.Position, at.Position);
                if (dSq > pylonSq) continue;

                DrawProjectedDashedRing(c, world, b.Position, PylonTetherRadius, 16, ColCyanPull, 1.8f, -_elapsed * 0.9f);
                if (dSq <= PylonTetherRadius * PylonTetherRadius && at.DashTicks == 0)
                {
                    DrawProjectedLine(c, world, at.Position, b.Position, ColOutlineDark, 4.2f);
                    DrawProjectedLine(c, world, at.Position, b.Position, ColCyanPull, 2.2f);
                    if (TryProject(world, (at.Position + b.Position) * 0.5f, 2.4f, out Vector2 mid))
                        DrawTag(c, font, mid + new Vector2(0f, -16f), TagTetherDrag, tagSize, ColCyanPull);
                }
            }
        }
    }

    private void DrawCrushingPressureZones(Control c, Font font, int tagSize, GravityWorld world, in Attractor at)
    {
        if (world.ZoneCount <= 0) return;
        for (int z = 0; z < world.ZoneCount; z++)
        {
            ref readonly var zone = ref world.Zones[z];
            if (zone.Active == 0 || zone.Kind != HazardZoneKind.CrushingPressure || zone.Radius <= 1e-4f) continue;

            float dist = NumVec2.Distance(at.Position, zone.Center);
            if (dist > zone.Radius + 240f) continue;

            int period = Math.Max(1, zone.PulsePeriodTicks);
            float charge = ((world.Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period) / (float)period;

            DrawProjectedDashedRing(c, world, zone.Center, zone.Radius, 18, ColEmpViolet, 2.4f, 0f);
            float innerR = MathF.Max(8f, zone.Radius * (1f - charge));
            DrawProjectedSolidRing(c, world, zone.Center, innerR, charge > 0.72f ? ColWhiteHigh : ColEmpViolet, charge > 0.72f ? 2.6f : 1.6f);

            if (dist <= zone.Radius && TryProject(world, at.Position, 3.2f, out Vector2 playerScreen))
            {
                bool shielded = at.OrbitCount >= 4;
                DrawTag(c, font, playerScreen + new Vector2(0f, -34f),
                    shielded ? TagPressureSafe : TagPressureUnsafe,
                    tagSize, shielded ? ColCyanPull : ColAmberDanger);
            }
        }
    }

    private void DrawOrbitalBossTelegraphs(Control c, Font font, int tagSize, GravityWorld world, OrbitalCampaign orbital, in Attractor at)
    {
        int bossIdx = OrbitalCampaign.BossSlot(world);
        if (bossIdx < 0) return;
        ref readonly var boss = ref world.Bodies[bossIdx];

        bool isReactor = orbital.ReactorAgeTicks >= 0;
        bool contactDangerous = boss.MassResistance > at.PullThreshold;
        float contactR = at.HorizonRadius + 1.5f * GravityWorld.HazardRadius(MathF.Max(0.01f, boss.Mass));

        // 1) Boss contact danger ring
        if (contactDangerous && (!isReactor || orbital.ReactorAgeTicks > Area3Tuning.ReactorIntroTicks))
        {
            DrawProjectedSolidRing(c, world, boss.Position, contactR, ColAmberDanger, 2.8f);
            DrawProjectedDashedRing(c, world, boss.Position, contactR + 6f, 12, ColWhiteHigh, 1.8f, _elapsed * 1.2f);
            DrawProjectedSpikes(c, world, boss.Position, contactR, 12, 6.5f, ColAmberDanger, 2.0f, _elapsed * 0.8f);
        }

        if (!isReactor)
        {
            // 2) Phase 1 Planetary Aegis Grid: 45-tick repulsor pulse warning
            if (orbital.PulseWarningActive)
            {
                float charge = 1f - orbital.NextPulseTicksRemaining / (float)Area3Tuning.PulseWarningTicks;
                DrawProjectedDashedRing(c, world, boss.Position, Area3Tuning.PulseRadius, 24, ColAmberDanger, 2.4f, _elapsed * 1.5f);
                DrawProjectedSolidRing(c, world, boss.Position, Area3Tuning.PulseRadius * MathF.Max(0.08f, charge), ColWhiteHigh, 2.2f);

                NumVec2 away = at.Position - boss.Position;
                float dist = away.Length();
                if (dist < Area3Tuning.PulseRadius && dist > 1e-2f)
                {
                    NumVec2 dir = away / dist;
                    float arrowLen = Math.Clamp((1f - dist / Area3Tuning.PulseRadius) * 140f, 36f, 140f);
                    DrawProjectedArrow(c, world, at.Position, at.Position + dir * arrowLen, ColAmberDanger, ColWhiteHigh, 3.0f);
                }

                if (TryProject(world, boss.Position, 4.0f, out Vector2 bossScreen))
                    DrawTag(c, font, bossScreen + new Vector2(0f, -40f), TagPulseWarning, tagSize, ColAmberDanger);
            }
            return;
        }

        // 3) Phase 2 Orbital Core Reactor: continuous tractor pull ring + tether
        if (orbital.BossIntegrity > 0f)
        {
            DrawProjectedSolidRing(c, world, boss.Position, Area3Tuning.TractorRadius, ColCyanPull, 2.0f);
            float dist = NumVec2.Distance(at.Position, boss.Position);
            if (dist <= Area3Tuning.TractorRadius && dist > 1e-2f && at.DashTicks == 0)
            {
                DrawProjectedLine(c, world, at.Position, boss.Position, ColOutlineDark, 5.0f);
                DrawProjectedLine(c, world, at.Position, boss.Position, ColCyanPull, 2.6f);
                DrawInwardChevrons(c, world, at.Position, boss.Position, 4, ColWhiteHigh);
                if (TryProject(world, (at.Position + boss.Position) * 0.5f, 2.5f, out Vector2 midScreen))
                    DrawTag(c, font, midScreen + new Vector2(0f, -18f), TagTractorPull, tagSize, ColCyanPull);
            }
        }

        // 4) Phase 2 Orbital Core Reactor: 60-tick EMP shockwave warning (every 240 ticks)
        if (orbital.EmpWarningActive)
        {
            float frac = orbital.NextEmpTicksRemaining / (float)Area3Tuning.EmpWarningTicks;
            DrawProjectedDashedRing(c, world, boss.Position, Area3Tuning.EmpRadius, 20, ColEmpViolet, 2.6f, -_elapsed * 2.0f);
            float innerR = MathF.Max(contactR + 6f, Area3Tuning.EmpRadius * frac);
            DrawProjectedSolidRing(c, world, boss.Position, innerR, ColWhiteHigh, 2.4f);
            DrawProjectedSpikes(c, world, boss.Position, Area3Tuning.EmpRadius, 12, 8f, ColAmberDanger, 2.0f, -_elapsed * 1.6f);

            if (TryProject(world, boss.Position, 4.0f, out Vector2 bossScreen))
                DrawTag(c, font, bossScreen + new Vector2(0f, -44f), TagEmpWarning, tagSize, ColEmpViolet);
        }
    }

    private bool TryProject(GravityWorld world, NumVec2 simPos, float yLift, out Vector2 screen)
    {
        screen = default;
        if (_cam == null) return false;
        float elev = MathF.Max(0f, world.SampleElevation(simPos));
        var wp = new Vector3(simPos.X * SimToWorldScale, (elev + yLift) * SimToWorldScale, simPos.Y * SimToWorldScale);
        if (_cam.IsPositionBehind(wp)) return false;
        screen = _cam.UnprojectPosition(wp);
        return true;
    }

    private void DrawProjectedSolidRing(Control c, GravityWorld world, NumVec2 center, float radius, Color color, float width)
    {
        int count = 0;
        for (int i = 0; i <= RingSegments; i++)
        {
            float ang = i * (MathF.Tau / RingSegments);
            NumVec2 p = center + new NumVec2(MathF.Cos(ang), MathF.Sin(ang)) * radius;
            if (!TryProject(world, p, 1.8f, out Vector2 sp)) return;
            _ringPts[count++] = sp;
        }
        for (int i = 0; i < count - 1; i++)
        {
            c.DrawLine(_ringPts[i], _ringPts[i + 1], ColOutlineDark, width + 2.0f, true);
            c.DrawLine(_ringPts[i], _ringPts[i + 1], color, width, true);
        }
    }

    private void DrawProjectedDashedRing(Control c, GravityWorld world, NumVec2 center, float radius, int dashes, Color color, float width, float phaseOffset)
    {
        float step = MathF.Tau / dashes;
        for (int i = 0; i < dashes; i++)
        {
            float a0 = phaseOffset + i * step;
            float a1 = a0 + step * 0.52f;
            NumVec2 p0 = center + new NumVec2(MathF.Cos(a0), MathF.Sin(a0)) * radius;
            NumVec2 p1 = center + new NumVec2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
            if (TryProject(world, p0, 1.8f, out Vector2 s0) && TryProject(world, p1, 1.8f, out Vector2 s1))
            {
                c.DrawLine(s0, s1, ColOutlineDark, width + 2.0f, true);
                c.DrawLine(s0, s1, color, width, true);
            }
        }
    }

    private void DrawProjectedSpikes(Control c, GravityWorld world, NumVec2 center, float radius, int spikes, float spikeLen, Color color, float width, float phaseOffset)
    {
        float step = MathF.Tau / spikes;
        for (int i = 0; i < spikes; i++)
        {
            float ang = phaseOffset + i * step;
            NumVec2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
            NumVec2 p0 = center + dir * radius;
            NumVec2 p1 = center + dir * (radius + spikeLen);
            if (TryProject(world, p0, 1.8f, out Vector2 s0) && TryProject(world, p1, 1.8f, out Vector2 s1))
            {
                c.DrawLine(s0, s1, ColOutlineDark, width + 1.8f, true);
                c.DrawLine(s0, s1, color, width, true);
            }
        }
    }

    private void DrawProjectedLine(Control c, GravityWorld world, NumVec2 a, NumVec2 b, Color color, float width)
    {
        if (TryProject(world, a, 2.0f, out Vector2 sa) && TryProject(world, b, 2.0f, out Vector2 sb))
            c.DrawLine(sa, sb, color, width, true);
    }

    private void DrawProjectedArrow(Control c, GravityWorld world, NumVec2 from, NumVec2 to, Color shaftColor, Color headColor, float width)
    {
        if (!TryProject(world, from, 2.2f, out Vector2 sFrom) || !TryProject(world, to, 2.2f, out Vector2 sTo)) return;
        Vector2 delta = sTo - sFrom;
        float len = delta.Length();
        if (len < 6f) return;
        Vector2 dir = delta / len;
        Vector2 perp = new(-dir.Y, dir.X);

        c.DrawLine(sFrom, sTo, ColOutlineDark, width + 2.4f, true);
        c.DrawLine(sFrom, sTo, shaftColor, width, true);

        _chevronPts[0] = sTo - dir * 13f + perp * 7.5f;
        _chevronPts[1] = sTo;
        _chevronPts[2] = sTo - dir * 13f - perp * 7.5f;
        c.DrawPolyline(_chevronPts, ColOutlineDark, width + 2.0f, true);
        c.DrawPolyline(_chevronPts, headColor, width, true);
    }

    private void DrawInwardChevrons(Control c, GravityWorld world, NumVec2 from, NumVec2 to, int count, Color color)
    {
        if (!TryProject(world, from, 2.2f, out Vector2 sFrom) || !TryProject(world, to, 2.2f, out Vector2 sTo)) return;
        Vector2 delta = sTo - sFrom;
        float len = delta.Length();
        if (len < 24f) return;
        Vector2 dir = delta / len;
        Vector2 perp = new(-dir.Y, dir.X);
        float anim = (_elapsed * 1.6f) % 1f;

        for (int i = 0; i < count; i++)
        {
            float t = ((i + anim) / count);
            Vector2 tip = sFrom + delta * t;
            _chevronPts[0] = tip - dir * 8f + perp * 6f;
            _chevronPts[1] = tip;
            _chevronPts[2] = tip - dir * 8f - perp * 6f;
            c.DrawPolyline(_chevronPts, ColOutlineDark, 3.6f, true);
            c.DrawPolyline(_chevronPts, color, 2.0f, true);
        }
    }

    private static void DrawTag(Control c, Font font, Vector2 centerPos, string text, int fontSize, Color color)
    {
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize);
        Vector2 pos = new(centerPos.X - size.X * 0.5f, centerPos.Y);
        var bg = new Rect2(pos.X - 6f, pos.Y - size.Y + 2f, size.X + 12f, size.Y + 6f);
        c.DrawRect(bg, ColOutlineDark, true);
        c.DrawRect(bg, color, false, 1.4f);
        c.DrawString(font, pos, text, HorizontalAlignment.Left, -1f, fontSize, color);
    }
}
