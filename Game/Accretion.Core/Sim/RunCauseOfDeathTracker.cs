using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;

namespace Accretion.Core.Sim;

/// <summary>
/// Zero-allocation observer, never part of the simulation, that records what damaged or collapsed the local player
/// by observing authoritative simulation events and zone ticks once per advancing <see cref="SimHost.Tick"/>.
/// Only a hit on the very tick of the collapse counts as its cause, and no cause is given when none was seen.
/// </summary>
public sealed class RunCauseOfDeathTracker
{
    private SimHost? _boundHost;
    private long _lastTick = -1;
    private double _prevMass = double.NaN;
    private int _prevTier = -1;
    private string? _fatalCause;
    private bool _ended;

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
        _fatalCause = null;
        _ended = false;

        if (host != null && playerId >= 0 && playerId < host.Singularities.Count)
        {
            var s = host.Singularities[playerId];
            _lastTick = (long)host.Tick;
            _prevMass = s.Log10Mass;
            _prevTier = s.TierIndex;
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

        string? cause = null;
        int evCount = world.EventCount;
        for (int i = 0; i < evCount; i++)
        {
            ref readonly var ev = ref world.Events[i];
            if (ev.Kind == PhysEventKind.ShedHit && ev.AttractorIndex == myIdx)
                cause = DescribeShedHit(in ev, arena.TierIndex);
        }

        // Environmental zone mass stripping (CrushingPressure / SolarFlareSweep) calls ShedFrom without emitting ShedHit.
        // The attractor is already inactive after a fatal strip, and its mass is held at the collapse floor, so any loss counts then.
        bool lost = !double.IsNaN(_prevMass) && s.Log10Mass < _prevMass - (s.Alive ? 0.01 : 0.0);
        if (cause == null && lost && _prevTier == s.TierIndex && myIdx >= 0 && myIdx < world.AttractorCount)
            cause = DetectZoneStripCause(world, in world.Attractors[myIdx]);

        bool rivalWon = host.Outcome == MatchOutcome.VictoryByConsumption && host.WinnerId != playerId;
        if (!_ended && (!s.Alive || rivalWon || host.Outcome == MatchOutcome.DefeatCollapsed))
        {
            _ended = true;
            _fatalCause = cause ?? (rivalWon ? "Devoured by a larger rival singularity" : null);
        }

        _prevMass = s.Log10Mass;
        _prevTier = s.TierIndex;
    }

    private static string DescribeShedHit(in PhysEvent ev, int tier)
    {
        if (ev.BodyIndex < 0 && ev.VisualType == (byte)WallKind.SolidBasalt)
        {
            return "Slammed into solid rock at high speed";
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
