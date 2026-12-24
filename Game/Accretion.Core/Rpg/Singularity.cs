using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Rpg;

public struct DerivedStats
{
    public float PullStrength, Softening, InfluenceRadius, HorizonRadius, Spin, PullThreshold, ShedResist, GainMult, MaxSpeed, Accel, Agility;
    public float EssenceMult, CooldownMult, RailDamageMult, JetDurationMult, Radius;
}

/// <summary>ARPG state of one singularity (player or AI rival). Both run through the identical Attractor ruleset.</summary>
public sealed class Singularity
{
    public const double MinMassMarginDecades = 0.08;
    public const float MitoticLeviathanMassPg = 450.0f;
    public const float Tier1MaxMassPg = 100.0f;
    public readonly int Id;
    public readonly bool IsRival;
    public Archetype Archetype;
    public bool Alive = true;
    public int RespawnsLeft = 1;
    public int TierIndex = 1;
    public double Log10Mass;
    public double DarkEssence;
    public int Level;
    public readonly int[] Attrs = new int[5];
    public const int BaseLashCooldownTicks = 27;
    public readonly int[] Cooldowns = new int[Defs.SkillSlots];
    public int LashCooldownTicks;
    public int SurgeTicks, JetTicks, AtpSurgeTicks, CarapaceTicks;
    public int FluxShieldTicks, OverchargeSurgeTicks, CapacitorCount;
    public int DashTicks, ParalysisTicks, ParalysisImmunityTicks;
    public int IsolationTicks;
    public ushort PrevButtons;
    public int PhaseParryTicks;
    public Vector2 LanceDir = new(1, 0);
    public int DestabilizedTicks; // Applied for 45 ticks if Implosion Pulse is cast with 0 orbiting/nearby bodies
    public uint MutationMask;
    public readonly int[] CoreSockets = { -1, -1, -1 };
    public int CoreWrite;
    public int PendingDrafts;
    public bool DraftOpen;
    public readonly int[] DraftChoices = new int[3];
    public const int RequiredStabilizationTicks = 180;
    public bool AscendPending;
    public bool ApexConsumedInTier;
    public int StabilizationTicks;
    public int Kills;
    public int ConsumedCount;
    public byte SynergyFlags;
    public DerivedStats Stats;
    public Mods Mods = Mods.Identity;
    private ulong _draftSeed;
    private bool _statsDirty = true;

    public bool HasSynergy(MutationTag tag) => (SynergyFlags & (1 << (int)tag)) != 0;
    private double _lastMass = double.NaN;
    private int _lastTier = -1;
    private bool _lastSurgeActive;
    private bool _lastJetActive;
    private bool _lastAtpActive;
    private bool _lastCarapaceActive;
    private bool _lastFluxActive;
    private bool _lastOverchargeActive;
    private bool _lastParalysisActive;
    private bool _lastDestabActive;

    public void ApplyCarapaceBuff(int ticks)
    {
        CarapaceTicks = ticks;
        _statsDirty = true;
    }

    public void ApplyFluxShieldBuff(int ticks)
    {
        FluxShieldTicks = ticks;
        _statsDirty = true;
    }

    public void ApplyOverchargeSurgeBuff(int ticks)
    {
        OverchargeSurgeTicks = ticks;
        _statsDirty = true;
    }

    public void ResetTierLocalTimers()
    {
        SurgeTicks = 0;
        JetTicks = 0;
        AtpSurgeTicks = 0;
        CarapaceTicks = 0;
        FluxShieldTicks = 0;
        OverchargeSurgeTicks = 0;
        CapacitorCount = 0;
        DashTicks = 0;
        ParalysisTicks = 0;
        ParalysisImmunityTicks = 0;
        PhaseParryTicks = 0;
        DestabilizedTicks = 0;
        LashCooldownTicks = 0;
        _statsDirty = true;
    }

    public Singularity(int id, Archetype arch, bool rival, ulong worldSeed)
    {
        if (!Enum.IsDefined(arch)) throw new ArgumentOutOfRangeException(nameof(arch));
        Id = id; Archetype = arch; IsRival = rival;
        _draftSeed = DetRng.Mix(worldSeed, (ulong)(id + 1000));
        var def = Defs.Archetypes[(int)arch];
        for (int i = 0; i < 5; i++) Attrs[i] = def.StartAttrs[i];
        Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.1 * ScaleTiers.DecadesPerTier;
        RecomputeMods();
    }

    public float Progress => (float)((Log10Mass - ScaleTiers.FloorLog10Mass(TierIndex)) / ScaleTiers.DecadesPerTier);

    public float MassPicograms => Math.Clamp(Progress, 0.01f, 1.0f) * Tier1MaxMassPg;

    public int MutationCount => System.Numerics.BitOperations.PopCount(MutationMask);

    public void RecomputeMods()
    {
        var m = Mods.Identity;
        m.ApplyMore(Defs.Archetypes[(int)Archetype].Mods);
        Span<int> tagCount = stackalloc int[5];
        for (int i = 0; i < Defs.Mutations.Length; i++)
            if ((MutationMask & (1u << i)) != 0) { m.ApplyIncreased(Defs.Mutations[i].Mods); tagCount[(int)Defs.Mutations[i].Tag]++; }
        byte syn = 0;
        for (int t = 0; t < 5; t++)
            if (tagCount[t] >= Defs.SynergyCardCount((MutationTag)t))
            {
                m.ApplyMore(Defs.SynergyFor((MutationTag)t));
                syn |= (byte)(1 << t);
            }
        SynergyFlags = syn;
        for (int s = 0; s < Defs.CoreSockets; s++) if (CoreSockets[s] >= 0) m.ApplyMore(Defs.Cores[CoreSockets[s]].Mods);
        Mods = m;
        _statsDirty = true;
    }

    /// <summary>Base mass-gain tapering across Tiers 1-5 (combines with GravityWorld tierTaper to pace runs into 12-15 min).</summary>
    public static float BaseGainScaleForTier(int tier) => tier switch
    {
        1 => 0.43f,
        2 => 0.42f,
        3 => 0.40f,
        4 => 0.39f,
        _ => 0.38f,
    };

    /// <summary>Recomputes all derived stats from attributes, mutations, cores, mass tier radius and active skills.</summary>
    public void RecomputeStats()
    {
        Debug.Assert(ScaleTiers.IsValid(TierIndex), "Singularity has invalid TierIndex.");
        Debug.Assert(double.IsFinite(Log10Mass), "Singularity has non-finite Log10Mass.");
        bool surgeActive = SurgeTicks > 0;
        bool jetActive = JetTicks > 0;
        bool atpActive = AtpSurgeTicks > 0;
        bool carapaceActive = CarapaceTicks > 0;
        bool fluxActive = FluxShieldTicks > 0;
        bool overchargeActive = OverchargeSurgeTicks > 0;
        bool paralysisActive = ParalysisTicks > 0;
        bool destabActive = DestabilizedTicks > 0;
        if (!_statsDirty && Log10Mass == _lastMass && TierIndex == _lastTier && surgeActive == _lastSurgeActive && jetActive == _lastJetActive && atpActive == _lastAtpActive && carapaceActive == _lastCarapaceActive && fluxActive == _lastFluxActive && overchargeActive == _lastOverchargeActive && paralysisActive == _lastParalysisActive && destabActive == _lastDestabActive)
            return;
        _statsDirty = false;
        _lastMass = Log10Mass;
        _lastTier = TierIndex;
        _lastSurgeActive = surgeActive;
        _lastJetActive = jetActive;
        _lastAtpActive = atpActive;
        _lastCarapaceActive = carapaceActive;
        _lastFluxActive = fluxActive;
        _lastOverchargeActive = overchargeActive;
        _lastParalysisActive = paralysisActive;
        _lastDestabActive = destabActive;

        float r = ScaleRebaser.RadiusFor(TierIndex, Log10Mass);
        Debug.Assert(r >= ScaleTiers.MinRadius && r <= ScaleTiers.MaxRadius, "Singularity radius out of [1,10] band.");
        float p = Math.Clamp(Progress, 0f, 1f);
        ref var s = ref Stats;
        s.Radius = r;
        float g = Attrs[(int)CoreAttr.GravitationalPull], inf = Attrs[(int)CoreAttr.InfluenceRadius];
        float dens = Attrs[(int)CoreAttr.HorizonDensity] + Mods.DensityAdd + (carapaceActive ? 2f : 0f);
        float orb = Attrs[(int)CoreAttr.OrbitalVelocity];
        float drift = Attrs[(int)CoreAttr.DriftThrust];
        float surge = surgeActive ? 1f : 0f;

        s.HorizonRadius = 3.5f * r * (1f + 0.06f * dens);
        s.PullStrength = (30000f + 10000f * r) * (1f + 0.2f * g) * (1f + Mods.PullInc + (atpActive ? 0.25f : 0f) + (overchargeActive ? 0.25f : 0f)) * Mods.PullMult * (1f + 2f * surge);
        s.InfluenceRadius = (60f + 25f * r) * (1f + 0.12f * inf) * (1f + Mods.InfluenceInc) * Mods.InfluenceMult * (1f + 0.5f * surge);
        s.Softening = 6f + r;
        s.Spin = (12f + 4f * orb + Mods.SpinAdd) * (fluxActive ? 1.25f : 1f);
        s.ShedResist = Math.Min(0.90f, 0.60f + 0.05f * dens + Mods.ShedResistAdd + (carapaceActive ? 0.30f : 0f) + (fluxActive ? 0.45f : 0f));
        if (destabActive) s.ShedResist *= 0.5f;
        float baseGain = BaseGainScaleForTier(TierIndex);
        s.GainMult = baseGain * (1f + Mods.GainInc) * Mods.GainMult * (jetActive ? 1.5f : 1f);
        s.EssenceMult = (1f + Mods.EssenceInc) * Mods.EssenceMult;
        s.CooldownMult = Math.Clamp(1f - Mods.CooldownRed, 0.1f, 2f) * Mods.CooldownMult;
        s.RailDamageMult = (1f + Mods.RailDamageInc) * Mods.RailDamageMult;
        s.JetDurationMult = (1f + Mods.JetDurationInc) * Mods.JetDurationMult;
        // Square-Cube: larger singularities pull wider but turn/accelerate slower.
        s.Agility = 1f / (1f + 0.07f * (r - 1f));
        float driftInc = MathF.Max(-0.90f, Mods.DriftInc + (atpActive ? 0.30f : 0f) + (overchargeActive ? 0.15f : 0f) - (paralysisActive ? 0.40f : 0f));
        s.MaxSpeed = (220f + 30f * drift) * (1f + driftInc) * Mods.DriftMult * s.Agility;
        s.Accel = 9f * s.Agility;
        s.PullThreshold = CalculatePullThreshold(p, Mods.ThresholdAdd, jetActive);
    }

    // Shared by authoritative stats and snapshot reconstruction. The caller clamps progress.
    internal static float CalculatePullThreshold(float progress, float thresholdAdd, bool jetActive)
    {
        float baseThreshold = 2.0f + 14f * progress + 16f * progress * progress + thresholdAdd;
        return baseThreshold * (jetActive ? 6f : 1f);
    }

    public void ToAttractor(ref Attractor a)
    {
        RecomputeStats();
        a.PullStrength = Stats.PullStrength; a.Softening = Stats.Softening; a.InfluenceRadius = Stats.InfluenceRadius;
        a.HorizonRadius = Stats.HorizonRadius; a.Spin = Stats.Spin; a.PullThreshold = Stats.PullThreshold;
        a.ShedResist = Stats.ShedResist; a.GainMultiplier = Stats.GainMult;
        a.Log10Mass = Log10Mass; a.DarkEssence = 0; a.Active = (byte)(Alive ? 1 : 0);
        a.DashTicks = DashTicks;
        a.IsolationTicks = IsolationTicks;
        a.ParalysisTicks = ParalysisTicks;
        a.ParalysisImmunityTicks = ParalysisImmunityTicks;
        a.PhaseParryTicks = PhaseParryTicks;
        a.SynergyFlags = SynergyFlags;
        a.AbilityFlags = (byte)(((MutationMask & (1u << 14)) != 0 ? Attractor.FlagNucleusShear : 0)
                              | ((MutationMask & (1u << 15)) != 0 ? Attractor.FlagGravitonBurst : 0));
    }

    // ------------------------------------------------------------ Mutation draft (non-pausing)

    public void AddEssence(double amount)
    {
        if (amount < 0 || !double.IsFinite(amount)) return;
        DarkEssence += amount * Stats.EssenceMult;
        while (DarkEssence >= Defs.EssenceForLevel(Level + 1))
        {
            Level++;
            PendingDrafts++;
            // Free attribute point rotation: every level slightly boosts a core attribute
            Attrs[Level % 5]++;
            _statsDirty = true;
        }
        if (!DraftOpen && PendingDrafts > 0) OpenDraft();
    }

    public void EnsureDraftOpen()
    {
        if (!DraftOpen && PendingDrafts > 0) OpenDraft();
    }

    private void OpenDraft()
    {
        var rng = new DetRng(DetRng.Mix(_draftSeed, (ulong)Level));
        int n = Defs.Mutations.Length;
        int found = 0, guard = 0;
        // Pull three distinct, unowned mutations deterministically.
        while (found < 3 && guard++ < 200)
        {
            int c = rng.RangeInt(0, n);
            if ((MutationMask & (1u << c)) != 0) continue;
            bool dup = false;
            for (int i = 0; i < found; i++) if (DraftChoices[i] == c) dup = true;
            if (!dup) DraftChoices[found++] = c;
        }
        if (found < 3) { // pool nearly exhausted: fall back to any distinct ids
            for (int c = 0; c < n && found < 3; c++)
            {
                bool dup = false;
                for (int i = 0; i < found; i++) if (DraftChoices[i] == c) dup = true;
                if (!dup) DraftChoices[found++] = c;
            }
        }
        DraftOpen = true;
    }

    /// <summary>Picks card 0..2 from the open draft. Returns false when no draft is open.</summary>
    public bool PickDraft(int index)
    {
        if (!DraftOpen || index < 0 || index > 2) return false;
        MutationMask |= 1u << DraftChoices[index];
        RecomputeMods();
        PendingDrafts--;
        DraftOpen = false;
        if (PendingDrafts > 0) OpenDraft();
        return true;
    }

    public void SocketCore(int coreId)
    {
        if ((uint)coreId >= (uint)Defs.Cores.Length) throw new ArgumentOutOfRangeException(nameof(coreId));
        for (int i = 0; i < Defs.CoreSockets; i++) if (CoreSockets[i] == coreId) return;
        for (int i = 0; i < Defs.CoreSockets; i++)
            if (CoreSockets[i] < 0) { CoreSockets[i] = coreId; RecomputeMods(); return; }
        CoreSockets[CoreWrite] = coreId;
        CoreWrite = (CoreWrite + 1) % Defs.CoreSockets;
        RecomputeMods();
    }

    public int CooldownFor(int slot) => (int)(Defs.BaseCooldownTicks[slot] * Stats.CooldownMult);

    public void TickTimers()
    {
        for (int i = 0; i < Cooldowns.Length; i++) if (Cooldowns[i] > 0) Cooldowns[i]--;
        if (LashCooldownTicks > 0) LashCooldownTicks--;
        if (SurgeTicks > 0) SurgeTicks--;
        if (JetTicks > 0) JetTicks--;
        if (AtpSurgeTicks > 0) AtpSurgeTicks--;
        if (CarapaceTicks > 0) CarapaceTicks--;
        if (FluxShieldTicks > 0) { FluxShieldTicks--; if (FluxShieldTicks == 0) _statsDirty = true; }
        if (OverchargeSurgeTicks > 0) { OverchargeSurgeTicks--; if (OverchargeSurgeTicks == 0) _statsDirty = true; }
        if (DashTicks > 0) DashTicks--;
        if (ParalysisImmunityTicks > 0) ParalysisImmunityTicks--;
        if (ParalysisTicks > 0)
        {
            ParalysisTicks--;
            if (ParalysisTicks == 0)
            {
                ParalysisImmunityTicks = 60;
                _statsDirty = true;
            }
        }
        if (IsolationTicks > 0) IsolationTicks--;
        if (PhaseParryTicks > 0) PhaseParryTicks--;
        if (DestabilizedTicks > 0) { DestabilizedTicks--; if (DestabilizedTicks == 0) _statsDirty = true; }
    }

    /// <summary>Collapse handling: Tier 1-2 grant a single Emergency Quantum Respawn; Tier 3+ is Sudden Death. Returns true if respawned.</summary>
    public bool Collapse(ref DetRng rng)
    {
        if (ScaleTiers.HasGraceRespawn(TierIndex) && RespawnsLeft > 0)
        {
            RespawnsLeft--;
            Log10Mass = ScaleTiers.FloorLog10Mass(TierIndex) + 0.05 * ScaleTiers.DecadesPerTier;
            Array.Clear(Cooldowns);
            ResetTierLocalTimers();
            StabilizationTicks = 0;
            PrevButtons = 0;
            return true;
        }
        double collapseFloor = Arena.CriticalMassFloor(TierIndex);
        if (Log10Mass < collapseFloor) Log10Mass = collapseFloor;
        Alive = false;
        return false;
    }
}
