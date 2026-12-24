using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation, colorblind-safe (blue/amber/white + distinct geometric patterns) 2D projected danger telegraph
/// overlay for Area 2 (Abyssal Biosphere). Draws only what the simulation already knows:
/// 1) Contact danger rings for the Abyssal Behemoth and Containment Drone (missing from ground shader warnings).
/// 2) Projected shove-trajectory arrow and wall-splat diamond during the Behemoth's 75-tick pulse charge.
/// 3) Containment Drone tractor-pull countdown ring and active pull tether with inward chevrons.
/// 4) Filtered Stinging Siphonophore danger rings (only when MassResistance &gt; PullThreshold) with velocity ticks.
/// 5) Elevation-aware Crushing Pressure countdown rings with orbit-shield status tag (&lt; 4 vs &gt;= 4 orbiters).
/// 6) High-speed wall-splat warning chevron when hurtling toward SolidBasalt rock.
/// </summary>
public partial class Area2DangerTelegraphOverlay : CanvasLayer
{
    private const float SimToWorldScale = IsometricStadiumRenderer.SimToWorldScale;
    private const float SiphonophoreRange = 280f;
    private const float WallWarnSpeed = 450f;
    private const float WallWarnDistance = 145f;
    private const int RingSegments = 32;

    // Colorblind-safe Okabe-Ito-derived high-contrast palette (distinguishable without red-vs-green perception).
    private static readonly Color ColAmberDanger = new(0.95f, 0.65f, 0.08f, 0.94f);
    private static readonly Color ColCyanPull = new(0.34f, 0.84f, 0.98f, 0.94f);
    private static readonly Color ColWhiteHigh = new(0.97f, 0.98f, 1.00f, 0.96f);
    private static readonly Color ColOutlineDark = new(0.02f, 0.04f, 0.08f, 0.92f);
    private static readonly Color ColPressure = new(0.84f, 0.56f, 0.98f, 0.92f);

    private const string TagWallSplat = "! WALL SPLAT";
    private const string TagPressureUnsafe = "PRESSURE: NEED 4 ORBIT";
    private const string TagPressureSafe = "PRESSURE SHIELDED (4+)";
    private const string TagPullActive = "DRONE PULL";
    private const string TagPullCharging = "PULL CHARGING";

    private Control _canvas = null!;
    private SimHost? _host;
    private Camera3D? _cam;
    private int _playerId;
    private float _elapsed;

    // Pre-allocated screen-space ring buffer (zero per-frame allocations).
    private readonly Vector2[] _ringPts = new Vector2[RingSegments + 1];
    private readonly Vector2[] _chevronPts = new Vector2[3];

    public override void _Ready()
    {
        Layer = 1;
        Visible = false;
        _canvas = new Control
        {
            Name = "Area2DangerTelegraphCanvas",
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
            && cam != null
            && playerId >= 0
            && playerId < host.Singularities.Count
            && host.Singularities[playerId].Alive
            && host.Singularities[playerId].TierIndex == 2
            && host.Outcome == MatchOutcome.Ongoing;

        Visible = show;
        if (show)
        {
            _canvas.QueueRedraw();
        }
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
        if (!s.Alive || s.TierIndex != 2) return;

        var (arena, myIdx) = _host.SlotOf(_playerId);
        var world = arena.World;
        if (myIdx < 0 || myIdx >= world.AttractorCount) return;

        ref readonly var at = ref world.Attractors[myIdx];
        if (at.Active == 0) return;

        Font font = ThemeDB.FallbackFont;
        Vector2 view = c.GetViewportRect().Size;
        float sc = Mathf.Clamp(view.Y / 1080f, 0.65f, 1.25f);
        int tagSize = Math.Max(14, Mathf.RoundToInt(15f * sc));

        DrawSiphonophoreRings(c, world, in at);
        DrawCrushingPressureZones(c, font, tagSize, world, in at);
        DrawWallSplatWarning(c, font, tagSize, world, in at);

        if (world.Campaign is { } campaign)
        {
            DrawBossAndDroneTelegraphs(c, font, tagSize, world, campaign, in at);
        }
    }

    private void DrawSiphonophoreRings(Control c, GravityWorld world, in Attractor at)
    {
        float maxSq = SiphonophoreRange * SiphonophoreRange;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class != BodyClass.Hazard) continue;
            // Only mark hazards that will actually hurt the player (MassResistance > PullThreshold).
            if (b.MassResistance <= at.PullThreshold) continue;

            float dSq = NumVec2.DistanceSquared(b.Position, at.Position);
            if (dSq > maxSq) continue;

            float contactRadius = at.HorizonRadius + GravityWorld.HazardRadius(b.Mass);
            DrawProjectedDashedRing(c, world, b.Position, contactRadius, 10, ColAmberDanger, 2.2f, _elapsed * 1.4f);
            DrawProjectedSpikes(c, world, b.Position, contactRadius, 6, 4.5f, ColWhiteHigh, 1.6f, _elapsed * 1.4f);

            // Show movement direction tick if the hazard is drifting noticeably.
            float speedSq = b.Velocity.LengthSquared();
            if (speedSq > 64f)
            {
                float sp = MathF.Sqrt(speedSq);
                NumVec2 dir = b.Velocity / sp;
                NumVec2 p0 = b.Position + dir * contactRadius;
                NumVec2 p1 = b.Position + dir * (contactRadius + MathF.Min(35f, sp * 0.5f));
                DrawProjectedLine(c, world, p0, p1, ColWhiteHigh, 2.0f);
            }
        }
    }

    private void DrawCrushingPressureZones(Control c, Font font, int tagSize, GravityWorld world, in Attractor at)
    {
        if (world.ZoneCount <= 0) return;

        ElevationBand atBand = ElevationBand.LowerBasin;
        CellWalkFlags atFlags = CellWalkFlags.Walkable;
        if (world.Topology != null)
        {
            atBand = world.Topology.Elevation.GetBand(at.Position, out atFlags);
        }

        for (int z = 0; z < world.ZoneCount; z++)
        {
            ref readonly var zone = ref world.Zones[z];
            if (zone.Active == 0 || zone.Kind != HazardZoneKind.CrushingPressure || zone.Radius <= 1e-4f) continue;
            if (world.Topology != null && atBand != zone.Band && (atFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0)
                continue;

            float dist = NumVec2.Distance(at.Position, zone.Center);
            if (dist > zone.Radius + 240f) continue;

            int period = Math.Max(1, zone.PulsePeriodTicks);
            float charge = ((world.Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period) / (float)period;

            // Outer boundary (dashed violet-white) + closing inner timing ring.
            DrawProjectedDashedRing(c, world, zone.Center, zone.Radius, 18, ColPressure, 2.4f, 0f);
            float innerR = MathF.Max(8f, zone.Radius * (1f - charge));
            DrawProjectedSolidRing(c, world, zone.Center, innerR, charge > 0.72f ? ColWhiteHigh : ColPressure, charge > 0.72f ? 2.6f : 1.6f);

            if (dist <= zone.Radius && TryProject(world, at.Position, 3.2f, out Vector2 playerScreen))
            {
                bool shielded = at.OrbitCount >= 4;
                string tag = shielded ? TagPressureSafe : TagPressureUnsafe;
                Color col = shielded ? ColCyanPull : ColAmberDanger;
                DrawTag(c, font, playerScreen + new Vector2(0f, -34f), tag, tagSize, col);
            }
        }
    }

    private void DrawBossAndDroneTelegraphs(Control c, Font font, int tagSize, GravityWorld world, AbyssalCampaign campaign, in Attractor at)
    {
        int bossIdx = AbyssalCampaign.BossSlot(world);
        if (bossIdx < 0) return;
        ref readonly var boss = ref world.Bodies[bossIdx];

        bool isDrone = campaign.DroneAgeTicks >= 0;
        bool contactDangerous = boss.MassResistance > at.PullThreshold;
        float contactR = at.HorizonRadius + 1.5f * GravityWorld.HazardRadius(MathF.Max(0.01f, boss.Mass));

        // 1) Contact danger ring (missing from AbyssalWarnings, which skips BodyClass.Apex).
        if (contactDangerous && (!isDrone || campaign.DroneAgeTicks > Area2Tuning.DroneIntroTicks))
        {
            DrawProjectedSolidRing(c, world, boss.Position, contactR, ColAmberDanger, 2.8f);
            DrawProjectedDashedRing(c, world, boss.Position, contactR + 6f, 12, ColWhiteHigh, 1.8f, _elapsed * 1.2f);
            DrawProjectedSpikes(c, world, boss.Position, contactR, 12, 6.5f, ColAmberDanger, 2.0f, _elapsed * 0.8f);
        }

        if (!isDrone)
        {
            // 2) Behemoth radial shove pulse: 75-tick (1.25s) charge warning.
            int phase = (int)(world.Tick % Area2Tuning.PulsePeriodTicks);
            int left = Area2Tuning.PulsePeriodTicks - phase;
            if (left <= AbyssalWarnings.PulseWarningTicks)
            {
                float charge = 1f - left / (float)AbyssalWarnings.PulseWarningTicks;
                DrawProjectedDashedRing(c, world, boss.Position, Area2Tuning.PulseRadius, 24, ColAmberDanger, 2.4f, _elapsed * 1.5f);
                DrawProjectedSolidRing(c, world, boss.Position, Area2Tuning.PulseRadius * MathF.Max(0.08f, charge), ColWhiteHigh, 2.2f);

                // If player is inside the pulse radius, draw projected shove vector + wall-splat point.
                NumVec2 away = at.Position - boss.Position;
                float dist = away.Length();
                if (dist < Area2Tuning.PulseRadius && dist > 1e-2f)
                {
                    NumVec2 dir = away / dist;
                    float shoveSpeed = (1f - dist / Area2Tuning.PulseRadius) * Area2Tuning.PulseShove;
                    float arrowLen = Math.Clamp(shoveSpeed * 0.28f, 36f, 185f);
                    NumVec2 tip = at.Position + dir * arrowLen;
                    DrawProjectedArrow(c, world, at.Position, tip, ColAmberDanger, ColWhiteHigh, 3.0f);

                    if (shoveSpeed > Area2Tuning.WallSplatSpeed * 0.82f && TryFindWallIntersection(world, at.Position, dir, 220f, out NumVec2 wallHit))
                    {
                        DrawProjectedDiamond(c, world, wallHit, 10f, ColWhiteHigh, ColAmberDanger);
                        if (TryProject(world, wallHit, 2.5f, out Vector2 hitScreen))
                        {
                            DrawTag(c, font, hitScreen + new Vector2(0f, -18f), TagWallSplat, tagSize, ColAmberDanger);
                        }
                    }
                }
            }
            return;
        }

        // 3) Containment Drone tractor pull (120-tick warning -> 120-tick active pull).
        if (campaign.DroneAgeTicks <= Area2Tuning.DroneIntroTicks || campaign.BossIntegrity <= 0f) return;

        bool pulling = GravityWorld.DronePullActive(campaign);
        float pullPhase = GravityWorld.DronePullPhase(campaign);
        float warnTicks = MathF.Max(1f, Area2Tuning.DronePullPeriodTicks - Area2Tuning.DronePullTicks);
        float warnFrac = Math.Clamp(pullPhase / warnTicks, 0f, 1f);

        if (!pulling)
        {
            // Warning half (2.0s): dashed cyan-amber boundary + shrinking countdown ring.
            DrawProjectedDashedRing(c, world, boss.Position, Area2Tuning.DronePullRadius, 24, ColAmberDanger, 2.2f, -_elapsed * 1.2f);
            float shrinkR = MathF.Max(contactR + 8f, Area2Tuning.DronePullRadius * (1f - warnFrac * 0.85f));
            DrawProjectedSolidRing(c, world, boss.Position, shrinkR, ColCyanPull, 1.9f);

            if (NumVec2.Distance(at.Position, boss.Position) <= Area2Tuning.DronePullRadius && TryProject(world, boss.Position, 3.5f, out Vector2 bossScreen))
            {
                DrawTag(c, font, bossScreen + new Vector2(0f, -38f), TagPullCharging, tagSize, ColAmberDanger);
            }
        }
        else
        {
            // Active pull half (2.0s): solid cyan boundary + tether with inward chevrons to player.
            DrawProjectedSolidRing(c, world, boss.Position, Area2Tuning.DronePullRadius, ColCyanPull, 2.4f);
            float dist = NumVec2.Distance(at.Position, boss.Position);
            if (dist <= Area2Tuning.DronePullRadius && dist > 1e-2f)
            {
                DrawProjectedLine(c, world, at.Position, boss.Position, ColOutlineDark, 5.2f);
                DrawProjectedLine(c, world, at.Position, boss.Position, ColCyanPull, 2.8f);
                DrawInwardChevrons(c, world, at.Position, boss.Position, 4, ColWhiteHigh);
                if (TryProject(world, (at.Position + boss.Position) * 0.5f, 2.5f, out Vector2 midScreen))
                {
                    DrawTag(c, font, midScreen + new Vector2(0f, -18f), TagPullActive, tagSize, ColCyanPull);
                }
            }
        }
    }

    private void DrawWallSplatWarning(Control c, Font font, int tagSize, GravityWorld world, in Attractor at)
    {
        float speedSq = at.Velocity.LengthSquared();
        if (speedSq < WallWarnSpeed * WallWarnSpeed) return;

        float speed = MathF.Sqrt(speedSq);
        NumVec2 dir = at.Velocity / speed;
        if (!TryFindWallIntersection(world, at.Position, dir, WallWarnDistance, out NumVec2 hitPos)) return;

        DrawProjectedLine(c, world, at.Position, hitPos, ColAmberDanger, 2.6f);
        DrawProjectedDiamond(c, world, hitPos, 9f, ColWhiteHigh, ColAmberDanger);
        if (TryProject(world, hitPos, 2.5f, out Vector2 hitScreen))
        {
            DrawTag(c, font, hitScreen + new Vector2(0f, -18f), TagWallSplat, tagSize, ColAmberDanger);
        }
    }

    private static bool TryFindWallIntersection(GravityWorld world, NumVec2 origin, NumVec2 dir, float maxDist, out NumVec2 hitPos)
    {
        hitPos = default;
        float bestT = maxDist;
        bool found = false;

        for (int w = 0; w < world.WallCount; w++)
        {
            ref readonly var wall = ref world.Walls[w];
            if (wall.Broken != 0 || wall.Kind != WallKind.SolidBasalt) continue;

            NumVec2 v1 = origin - wall.Start;
            NumVec2 v2 = wall.End - wall.Start;
            NumVec2 v3 = new(-dir.Y, dir.X);
            float dot = NumVec2.Dot(v2, v3);
            if (MathF.Abs(dot) < 1e-4f) continue;

            float t1 = (v2.X * v1.Y - v2.Y * v1.X) / dot;
            float t2 = NumVec2.Dot(v1, v3) / dot;
            if (t1 >= 0f && t1 < bestT && t2 >= 0f && t2 <= 1f)
            {
                bestT = t1;
                hitPos = origin + dir * t1;
                found = true;
            }
        }
        return found;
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
        {
            c.DrawLine(sa, sb, color, width, true);
        }
    }

    private void DrawProjectedArrow(Control c, GravityWorld world, NumVec2 from, NumVec2 to, Color mainCol, Color tipCol, float width)
    {
        if (!TryProject(world, from, 2.0f, out Vector2 s0) || !TryProject(world, to, 2.0f, out Vector2 s1)) return;
        c.DrawLine(s0, s1, ColOutlineDark, width + 2.4f, true);
        c.DrawLine(s0, s1, mainCol, width, true);

        Vector2 d = s1 - s0;
        float len = d.Length();
        if (len < 6f) return;
        Vector2 f = d / len;
        Vector2 perp = new(-f.Y, f.X);
        Vector2 left = s1 - f * 12f + perp * 7f;
        Vector2 right = s1 - f * 12f - perp * 7f;
        c.DrawLine(s1, left, tipCol, width, true);
        c.DrawLine(s1, right, tipCol, width, true);
    }

    private void DrawInwardChevrons(Control c, GravityWorld world, NumVec2 fromPlayer, NumVec2 toDrone, int count, Color color)
    {
        if (!TryProject(world, fromPlayer, 2.0f, out Vector2 s0) || !TryProject(world, toDrone, 2.0f, out Vector2 s1)) return;
        Vector2 d = s1 - s0;
        float len = d.Length();
        if (len < 16f) return;
        Vector2 f = d / len;
        Vector2 perp = new(-f.Y, f.X);
        float scroll = (_elapsed * 1.4f) % 1f;

        for (int i = 0; i < count; i++)
        {
            float t = ((i + scroll) / count) % 1f;
            Vector2 tip = s0.Lerp(s1, t);
            _chevronPts[0] = tip - f * 8f + perp * 6f;
            _chevronPts[1] = tip;
            _chevronPts[2] = tip - f * 8f - perp * 6f;
            c.DrawLine(_chevronPts[0], _chevronPts[1], color, 2.2f, true);
            c.DrawLine(_chevronPts[1], _chevronPts[2], color, 2.2f, true);
        }
    }

    private void DrawProjectedDiamond(Control c, GravityWorld world, NumVec2 pos, float halfPx, Color fillCol, Color borderCol)
    {
        if (!TryProject(world, pos, 2.2f, out Vector2 s)) return;
        Vector2 top = s + new Vector2(0f, -halfPx);
        Vector2 right = s + new Vector2(halfPx, 0f);
        Vector2 bottom = s + new Vector2(0f, halfPx);
        Vector2 left = s + new Vector2(-halfPx, 0f);
        c.DrawLine(top, right, borderCol, 2.6f, true);
        c.DrawLine(right, bottom, borderCol, 2.6f, true);
        c.DrawLine(bottom, left, borderCol, 2.6f, true);
        c.DrawLine(left, top, borderCol, 2.6f, true);
        c.DrawCircle(s, halfPx * 0.35f, fillCol);
    }

    private static void DrawTag(Control c, Font? font, Vector2 centerPos, string text, int fontSize, Color color)
    {
        if (font == null) return;
        float w = 260f;
        Vector2 pos = new(centerPos.X - w * 0.5f, centerPos.Y);
        c.DrawStringOutline(font, pos, text, HorizontalAlignment.Center, w, fontSize, 4, ColOutlineDark);
        c.DrawString(font, pos, text, HorizontalAlignment.Center, w, fontSize, color);
    }
}
