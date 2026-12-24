using System.Numerics;
using Accretion.Core.Scale;

namespace Accretion.Core.Rpg;

public enum Archetype : byte { SchwarzschildMaw = 0, KerrVortex = 1, QuasarEngine = 2 }

/// <summary>The 5 core gravitational attributes.</summary>
public enum CoreAttr : byte { GravitationalPull = 0, InfluenceRadius = 1, HorizonDensity = 2, OrbitalVelocity = 3, DriftThrust = 4 }

/// <summary>Skill ids; slot = fixed binding (Mobility, Primary, Offensive, Ultimate).</summary>
public enum SkillId : byte { WarpBlink = 0, GravitationalSurge = 1, AccretionRailSlingshot = 2, QuasarJetBeam = 3 }

public enum MutationTag : byte { Gravity, Spin, Mobility, Economy, Defense }

/// <summary>Additive/multiplicative modifier bundle used by mutations and exotic cores.</summary>
public struct Mods
{
    public float PullInc, InfluenceInc, DriftInc, GainInc, EssenceInc, CooldownRed, RailDamageInc, JetDurationInc;
    public float PullMult, InfluenceMult, DriftMult, GainMult, EssenceMult, CooldownMult;
    public float DensityAdd, SpinAdd, ShedResistAdd, ThresholdAdd, RailDamageMult, JetDurationMult;

    public static Mods Identity => new()
    {
        PullMult = 1, InfluenceMult = 1, DriftMult = 1, GainMult = 1, EssenceMult = 1, CooldownMult = 1,
        RailDamageMult = 1, JetDurationMult = 1,
    };

    public void ApplyIncreased(in Mods m)
    {
        PullInc += m.PullInc + (m.PullMult != 0 && m.PullMult != 1 ? m.PullMult - 1f : 0f);
        InfluenceInc += m.InfluenceInc + (m.InfluenceMult != 0 && m.InfluenceMult != 1 ? m.InfluenceMult - 1f : 0f);
        DriftInc += m.DriftInc + (m.DriftMult != 0 && m.DriftMult != 1 ? m.DriftMult - 1f : 0f);
        GainInc += m.GainInc + (m.GainMult != 0 && m.GainMult != 1 ? m.GainMult - 1f : 0f);
        EssenceInc += m.EssenceInc + (m.EssenceMult != 0 && m.EssenceMult != 1 ? m.EssenceMult - 1f : 0f);
        CooldownRed += m.CooldownRed + (m.CooldownMult != 0 && m.CooldownMult != 1 ? 1f - m.CooldownMult : 0f);
        RailDamageInc += m.RailDamageInc + (m.RailDamageMult != 0 && m.RailDamageMult != 1 ? m.RailDamageMult - 1f : 0f);
        JetDurationInc += m.JetDurationInc + (m.JetDurationMult != 0 && m.JetDurationMult != 1 ? m.JetDurationMult - 1f : 0f);
        DensityAdd += m.DensityAdd; SpinAdd += m.SpinAdd; ShedResistAdd += m.ShedResistAdd; ThresholdAdd += m.ThresholdAdd;
    }

    public void ApplyMore(in Mods m)
    {
        PullMult *= m.PullMult == 0 ? 1 : m.PullMult;
        InfluenceMult *= m.InfluenceMult == 0 ? 1 : m.InfluenceMult;
        DriftMult *= m.DriftMult == 0 ? 1 : m.DriftMult;
        GainMult *= m.GainMult == 0 ? 1 : m.GainMult;
        EssenceMult *= m.EssenceMult == 0 ? 1 : m.EssenceMult;
        CooldownMult *= m.CooldownMult == 0 ? 1 : m.CooldownMult;
        RailDamageMult *= m.RailDamageMult == 0 ? 1 : m.RailDamageMult;
        JetDurationMult *= m.JetDurationMult == 0 ? 1 : m.JetDurationMult;
        PullInc += m.PullInc; InfluenceInc += m.InfluenceInc; DriftInc += m.DriftInc; GainInc += m.GainInc;
        EssenceInc += m.EssenceInc; CooldownRed += m.CooldownRed; RailDamageInc += m.RailDamageInc; JetDurationInc += m.JetDurationInc;
        DensityAdd += m.DensityAdd; SpinAdd += m.SpinAdd; ShedResistAdd += m.ShedResistAdd; ThresholdAdd += m.ThresholdAdd;
    }

    public void Apply(in Mods m) => ApplyMore(in m);
}

public sealed record MutationDef(int Id, string Name, MutationTag Tag, Mods Mods);
public sealed record ExoticCoreDef(int Id, string Name, Mods Mods);
public sealed record ArchetypeDef(Archetype Id, string Name, int[] StartAttrs, Mods Mods);
public sealed record CodexTierEntry(int TierIndex, string Title, string ContainmentLog);

public static class Defs
{
    public const int SkillSlots = 4;
    public const int CoreSockets = 3;
    /// <summary>Base cooldowns in 60 Hz ticks: Mobility 3s, Primary 6s, Offensive 8s, Ultimate 25s.</summary>
    public static readonly int[] BaseCooldownTicks = { 180, 360, 480, 1500 };
    public static readonly string[] SkillNames = { "Phase-Shear Blink", "Singularity Implosion Pulse", "Kinetic Rail Hurl", "Relativistic Quasar Lance" };

    public static readonly ArchetypeDef[] Archetypes =
    {
        new(Archetype.SchwarzschildMaw, "Schwarzschild Maw", new[] { 2, 0, 3, 0, 0 }, new Mods { ShedResistAdd = 0.1f, PullMult = 1.1f }),
        new(Archetype.KerrVortex, "Kerr Vortex", new[] { 0, 1, 0, 3, 2 }, new Mods { SpinAdd = 8f, DriftMult = 1.1f }),
        new(Archetype.QuasarEngine, "Quasar Engine", new[] { 1, 3, 0, 1, 0 }, new Mods { InfluenceMult = 1.1f, CooldownMult = 0.9f }),
    };

    public static readonly MutationDef[] Mutations =
    {
        new(0, "Dense Core", MutationTag.Defense, new Mods { DensityAdd = 2 }),
        new(1, "Wide Well", MutationTag.Gravity, new Mods { InfluenceInc = 0.25f }),
        new(2, "Tidal Lock", MutationTag.Gravity, new Mods { PullInc = 0.25f }),
        new(3, "Frame Dragging", MutationTag.Spin, new Mods { SpinAdd = 10f }),
        new(4, "Ion Thrusters", MutationTag.Mobility, new Mods { DriftInc = 0.2f }),
        new(5, "Hawking Siphon", MutationTag.Economy, new Mods { GainInc = 0.10f, ShedResistAdd = 0.1f }),
        new(6, "Dark Harvest", MutationTag.Economy, new Mods { EssenceInc = 0.25f }),
        new(7, "Chrono Capacitor", MutationTag.Mobility, new Mods { CooldownRed = 0.15f }),
        new(8, "Horizon Plating", MutationTag.Defense, new Mods { ShedResistAdd = 0.2f }),
        new(9, "Singular Appetite", MutationTag.Economy, new Mods { ThresholdAdd = 1.5f }),
        new(10, "Binary Seed", MutationTag.Gravity, new Mods { PullInc = 0.1f, SpinAdd = 4f }),
        new(11, "Photon Ring", MutationTag.Spin, new Mods { InfluenceInc = 0.15f, SpinAdd = 5f }),
        new(12, "Slingshot Drift", MutationTag.Mobility, new Mods { RailDamageInc = 0.5f, DriftInc = 0.1f }),
        new(13, "Quasar Overdrive", MutationTag.Spin, new Mods { JetDurationInc = 0.5f, CooldownRed = 0.05f }),
        new(14, "Nucleus Shear", MutationTag.Gravity, new Mods { PullInc = 0.20f, ThresholdAdd = 1.0f, RailDamageInc = 0.25f }),
        new(15, "Graviton Burst", MutationTag.Spin, new Mods { InfluenceInc = 0.20f, SpinAdd = 6f, CooldownRed = 0.10f }),
    };

    public static readonly ExoticCoreDef[] Cores =
    {
        new(0, "Binary Companion Core", new Mods { PullMult = 1.2f, SpinAdd = 8f }),
        new(1, "Plasma Accretion Core", new Mods { GainMult = 1.15f, SpinAdd = 6f }),
        new(2, "Neutron Heart Core", new Mods { DensityAdd = 3, ThresholdAdd = 2f }),
        new(3, "Tachyon Lens Core", new Mods { InfluenceMult = 1.3f }),
        new(4, "Void Engine Core", new Mods { CooldownMult = 0.8f, DriftMult = 1.15f }),
        new(5, "Hadal Cavitation Core", new Mods { RailDamageInc = 0.8f, SpinAdd = 6f, ThresholdAdd = 1.0f }),
        new(6, "Aegis Rail Conduit Core", new Mods { DriftInc = 0.35f, RailDamageInc = 0.65f, ShedResistAdd = 0.20f, PullMult = 1.15f }),
    };

    public static readonly string[] MutationDescriptions =
    {
        "Adds +2 Horizon Density (+12% horizon radius, +10% shed resist up to 90% cap).",
        "Increases Influence Radius by +25%.",
        "Increases Gravitational Pull by +25%.",
        "Adds +10 Orbital Spin.",
        "Increases Drift Speed by +20%.",
        "Increases Mass Gain by +10% and adds +10% Shed Resist.",
        "Increases Dark Essence gain by +25%.",
        "Reduces all skill cooldowns by +15%.",
        "Adds +20% Shed Resist (up to the 90% cap).",
        "Adds +1.5 flat Pull Threshold.",
        "Increases Gravitational Pull by +10% and adds +4 Orbital Spin.",
        "Increases Influence Radius by +15% and adds +5 Orbital Spin.",
        "Increases Rail Hurl & Quasar Lance damage scaling by +50% and Drift Speed by +10%.",
        "Extends Quasar Lance duration by +50% and reduces skill cooldowns by +5%.",
        "Adds +20% Pull, +1.0 Pull Threshold, +25% Rail/Lance damage, and unlocks Nucleus Shear.",
        "Adds +20% Influence, +6 Spin, +10% cooldown reduction, and spawns a 1.5s Lensing Well ahead of Rail Hurl.",
    };

    public static readonly string[] CoreDescriptions =
    {
        "Multiplies Gravitational Pull by 1.20x and adds +8 Orbital Spin.",
        "Multiplies Mass Gain by 1.15x and adds +6 Orbital Spin.",
        "Adds +3 Horizon Density and +2.0 flat Pull Threshold.",
        "Multiplies Influence Radius by 1.30x.",
        "Multiplies skill cooldowns by 0.80x and Drift Speed by 1.15x.",
        "Adds +80% Rail/Lance damage, +6 Spin, +1.0 Pull Threshold, and triggers Cavitation Dash shockwaves on Rail Hurl.",
        "Adds +35% Drift Speed, +65% Rail/Lance damage, +20% Shed Resist, 1.15x Pull, and fires an Aegis Rail Lance on Rail Hurl.",
    };

    public static readonly string[] SynergyNames =
    {
        "Gravity Well Synergy",
        "Accretion Spin Synergy",
        "Drift Vector Synergy",
        "Dark Economy Synergy",
        "Event Shield Synergy",
    };

    public static readonly string[] SynergyDescriptions =
    {
        "Owning 3+ Gravity mutations multiplies Gravitational Pull by 1.15x.",
        "Owning 3+ Spin mutations adds +8 Orbital Spin.",
        "Owning 3+ Mobility mutations multiplies Drift Speed by 1.15x.",
        "Owning 3+ Economy mutations multiplies Mass Gain by 1.10x and boosts mass harvested from combat targets.",
        "Owning 2+ Defense mutations adds +10% Shed Resist and grants a 2-second Phase Parry every 5 seconds.",
    };

    public static readonly CodexTierEntry[] CodexTiers =
    {
        new(
            1,
            $"{ScaleTiers.Names[1]} — Apex: {ScaleTiers.ApexNames[1]}",
            "Your horizon wakes inside living fluid. Nutrient vesicles and crawling mites drift along tissue walls while three Bio-Anchors pin the East Seal shut. Break the anchors, starve the Mitotic Leviathan, and tear open the rift to the deep."
        ),
        new(
            2,
            $"{ScaleTiers.Names[2]} — Apex: {ScaleTiers.ApexNames[2]}",
            "Eleven kilometers down, the water presses like bone. Feed on krill schools and vent pyrite until your pull can crack the Abyssal Behemoth's shell—then finish the Containment Drone that climbs out of its carcass."
        ),
        new(
            3,
            $"{ScaleTiers.Names[3]} — Apex: {ScaleTiers.ApexNames[3]}",
            "No grace respawn survives orbital scale. Megacity conduits shove debris through reflective canyons while patrol fleets circle the citadel. Strip the Aegis Grid's pylons to expose its spinning Orbital Core Reactor."
        ),
        new(
            4,
            $"{ScaleTiers.Names[4]} — Apex: {ScaleTiers.ApexNames[4]}",
            "At stellar mass, the star itself fights back. Every three seconds a Solar Flare Sweep strips unshielded mass and hurls you outward—duck into the shadow of solid planetary cores while hunting the orbiting Binary Pulsar Dreadnought."
        ),
        new(
            5,
            $"{ScaleTiers.Names[5]} — Apex: {ScaleTiers.ApexNames[5]}",
            "Tissue, ocean, planet, and star are gone—only filament currents, crushing entropy rims, and one rival horizon at the center. Strip The Great Attractor's armor and devour it to end the run."
        ),
    };

    /// <summary>Defense has only two cards; every other tag needs three.</summary>
    public static int SynergyCardCount(MutationTag tag) => tag == MutationTag.Defense ? 2 : 3;

    /// <summary>Extra tag bonus once the tag's card threshold is reached.</summary>
    public static Mods SynergyFor(MutationTag tag) => tag switch
    {
        MutationTag.Gravity => new Mods { PullMult = 1.15f },
        MutationTag.Spin => new Mods { SpinAdd = 8f },
        MutationTag.Mobility => new Mods { DriftMult = 1.15f },
        MutationTag.Economy => new Mods { GainMult = 1.1f },
        _ => new Mods { ShedResistAdd = 0.1f },
    };

    /// <summary>Cumulative Dark Essence needed to reach <paramref name="level"/> (level 0 = 0).</summary>
    public static double EssenceForLevel(int level) => level <= 0 ? 0 : 50.0 * (Math.Pow(1.28, level) - 1.0) / 0.28;
}

/// <summary>Per-tick player/AI intent (also the network InputCmd payload).</summary>
public struct InputCmd
{
    public const ushort BtnMobility = 1, BtnPrimary = 2, BtnOffensive = 4, BtnUltimate = 8, BtnDraft1 = 16, BtnDraft2 = 32, BtnDraft3 = 64, BtnLash = 128;
    public uint Tick;
    public byte PlayerId;
    public Vector2 Move;
    public Vector2 Aim;
    public ushort Buttons;
}
