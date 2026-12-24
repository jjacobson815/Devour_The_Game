using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Zero-allocation presentation-side tracker that records what damaged or collapsed the local player
/// by observing authoritative simulation events and zone ticks once per advancing <see cref="SimHost.Tick"/>.
/// Never invents a cause when the simulation has not recorded one.
/// </summary>
public sealed class RunCauseOfDeathTracker
{
    private const ulong BossPulseWallSplatWindowTicks = 90;
    private const ulong RecentCauseWindowTicks = 300; // 5 seconds at 60 Hz

    private SimHost? _boundHost;
    private long _lastTick = -1;
    private double _prevMass = double.NaN;
    private int _prevTier = -1;
    private int _prevRespawns = -1;
    private ulong _lastBossPulseTick = ulong.MaxValue;
    private ulong _lastCauseTick;
    private string? _lastDamageCause;
    private string? _fatalCause;

    /// <summary>
    /// The verified cause of the player's collapse, or <c>null</c> if the simulation did not provide one.
    /// </summary>
    public string? LastCauseOfDeath => _fatalCause;

    public void Reset(SimHost? host = null, int playerId = 0)
    {
        _boundHost = host;
        _lastTick = -1;
        _prevMass = double.NaN;
        _prevTier = -1;
        _prevRespawns = -1;
        _lastBossPulseTick = ulong.MaxValue;
        _lastCauseTick = 0;
        _lastDamageCause = null;
        _fatalCause = null;

        if (host != null && playerId >= 0 && playerId < host.Singularities.Count)
        {
            var s = host.Singularities[playerId];
            _lastTick = (long)host.Tick;
            _prevMass = s.Log10Mass;
            _prevTier = s.TierIndex;
            _prevRespawns = s.RespawnsLeft;
        }
    }

    /// <summary>
    /// Samples authoritative events once per advancing simulation tick. Safe to call during UI freeze/hit-stop
    /// because duplicate ticks are ignored.
    /// </summary>
    public void Tick(SimHost? host, int playerId)
    {
        if (host == null || playerId < 0 || playerId >= host.Singularities.Count) return;
        if (!ReferenceEquals(_boundHost, host))
        {
            Reset(host, playerId);
            return;
        }

        long tick = (long)host.Tick;
        if (tick == _lastTick) return;
        _lastTick = tick;

        var s = host.Singularities[playerId];
        var (arena, myIdx) = host.SlotOf(playerId);
        var world = arena.World;
        ulong curTick = host.Tick;

        bool sawShedHit = false;
        int evCount = world.EventCount;
        for (int i = 0; i < evCount; i++)
        {
            ref readonly var ev = ref world.Events[i];
            if (ev.Kind == PhysEventKind.BossPulse)
            {
                _lastBossPulseTick = curTick;
            }
            else if (ev.Kind == PhysEventKind.ShedHit && ev.AttractorIndex == myIdx)
            {
                sawShedHit = true;
                _lastDamageCause = DescribeShedHit(in ev, arena.TierIndex, curTick);
                _lastCauseTick = curTick;
            }
        }

        // Environmental zone mass stripping (CrushingPressure / SolarFlareSweep) calls ShedFrom without emitting ShedHit.
        if (!sawShedHit && myIdx >= 0 && myIdx < world.AttractorCount && _prevTier == s.TierIndex && !double.IsNaN(_prevMass))
        {
            ref readonly var at = ref world.Attractors[myIdx];
            if (at.Active != 0 && s.Log10Mass < _prevMass - 0.01)
            {
                string? zoneCause = DetectZoneStripCause(world, in at);
                if (zoneCause != null)
                {
                    _lastDamageCause = zoneCause;
                    _lastCauseTick = curTick;
                }
            }
        }

        // Capture terminal defeat cause when the player dies or match ends in defeat.
        if (_fatalCause == null && (!s.Alive || host.Outcome == MatchOutcome.DefeatCollapsed || (host.Outcome == MatchOutcome.VictoryByConsumption && host.WinnerId != playerId)))
        {
            if (host.Outcome == MatchOutcome.VictoryByConsumption && host.WinnerId != playerId)
            {
                _fatalCause = "Devoured by a larger rival singularity";
            }
            else if (_lastDamageCause != null && curTick >= _lastCauseTick && (curTick - _lastCauseTick) <= RecentCauseWindowTicks)
            {
                _fatalCause = _lastDamageCause;
            }
        }

        // Clear stale non-fatal cause after a respawn so a previous life's hit is not blamed on a new life.
        if (_prevRespawns >= 0 && s.RespawnsLeft < _prevRespawns && s.Alive)
        {
            _lastDamageCause = null;
        }

        _prevMass = s.Log10Mass;
        _prevTier = s.TierIndex;
        _prevRespawns = s.RespawnsLeft;
    }

    private string DescribeShedHit(in PhysEvent ev, int tier, ulong curTick)
    {
        if (ev.BodyIndex < 0 && ev.VisualType == (byte)WallKind.SolidBasalt)
        {
            bool recentPulse = _lastBossPulseTick != ulong.MaxValue && curTick >= _lastBossPulseTick && (curTick - _lastBossPulseTick) <= BossPulseWallSplatWindowTicks;
            if (recentPulse)
                return "Slammed into canyon rock by the Abyssal Behemoth's shockwave";
            return ev.EntityId == 0u
                ? "Slammed into a cliff wall at high speed"
                : "Crushed against solid basalt rock (Wall-Splat)";
        }

        return tier switch
        {
            1 => ev.VisualType switch
            {
                BioVisual.Lysosome => "Dissolved by a Lysosome",
                BioVisual.ViralCapsid => "Drained on contact with a Viral Capsid",
                BioVisual.MitoticDaughter => "Crushed by a Mitotic Daughter",
                BioVisual.MitoticLeviathan => "Crushed by the Mitotic Leviathan",
                BioVisual.FlagellateSwimmer => "Struck by a Flagellate Swimmer",
                _ => "Shattered by a Cellular Hazard",
            },
            2 => ev.VisualType switch
            {
                AbyssalVisual.StingingSiphonophore => "Stung by a Stinging Siphonophore",
                AbyssalVisual.AbyssalBehemoth => "Crushed on contact with the Abyssal Behemoth",
                AbyssalVisual.ContainmentDrone => "Crushed on contact with the Containment Drone",
                _ => "Shattered by an Abyssal Hazard",
            },
            3 => ev.VisualType switch
            {
                OrbitalVisual.DefenseFleetInterceptor => "Intercepted by a Defense Fleet Interceptor",
                OrbitalVisual.EmpContainmentMine => "Detonated by an EMP Containment Mine",
                OrbitalVisual.PlanetaryAegisGrid => "Repelled by the Planetary Aegis Grid",
                OrbitalVisual.OrbitalCoreReactor => "Overwhelmed by the Orbital Core Reactor",
                _ => "Shattered by an Orbital Hazard",
            },
            4 => ev.VisualType switch
            {
                CosmicVisual.FlareSpike => "Scorched by a Solar Flare Spike",
                CosmicVisual.PulsarFragment => "Struck by a Pulsar Fragment",
                CosmicVisual.BinaryPulsarDreadnought => "Crushed by the Binary Pulsar Dreadnought",
                _ => "Shattered by a Stellar Hazard",
            },
            _ => ev.VisualType switch
            {
                CosmicVisual.QuasarRemnant => "Torn apart by a Quasar Remnant",
                CosmicVisual.GravityAnvil => "Crushed by a Gravity Anvil",
                CosmicVisual.GreatAttractor => "Overwhelmed by The Great Attractor",
                _ => "Shattered by a Cosmic Hazard",
            },
        };
    }

    private static string? DetectZoneStripCause(GravityWorld world, in Attractor at)
    {
        if (world.ZoneCount <= 0) return null;

        ElevationBand atBand = ElevationBand.LowerBasin;
        CellWalkFlags atFlags = CellWalkFlags.Walkable;
        if (world.Topology != null)
        {
            atBand = world.Topology.Elevation.GetBand(at.Position, out atFlags);
        }

        // The step has already moved on to the next tick, so the pulse may belong to this one or the one before.
        for (int z = 0; z < world.ZoneCount; z++)
        {
            ref readonly var zone = ref world.Zones[z];
            if (zone.Active == 0 || zone.Radius <= 1e-4f) continue;
            if (zone.Kind != HazardZoneKind.CrushingPressure && zone.Kind != HazardZoneKind.SolarFlareSweep) continue;
            if (world.Topology != null && zone.Kind != HazardZoneKind.SolarFlareSweep && atBand != zone.Band && (atFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0)
                continue;

            float dSq = Vector2.DistanceSquared(at.Position, zone.Center);
            if (dSq > zone.Radius * zone.Radius) continue;

            int period = Math.Max(1, zone.PulsePeriodTicks);
            ulong tNow = world.Tick;
            ulong tPrev = tNow > 0 ? tNow - 1 : 0;
            bool fired = ((tNow + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0)
                      || ((tPrev + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0);
            if (!fired) continue;

            if (zone.Kind == HazardZoneKind.CrushingPressure && at.OrbitCount < 4)
                return "Crushed by Deep-Trench Pressure (fewer than 4 orbiting bodies)";
            if (zone.Kind == HazardZoneKind.SolarFlareSweep)
                return "Scorched by a Solar Flare Sweep";
        }

        return null;
    }
}
