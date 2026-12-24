using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

public class RpgTests
{
    [Fact]
    public void Content_Meets_Spec_Counts()
    {
        Assert.Equal(3, Defs.Archetypes.Length);
        Assert.Equal(4, Defs.SkillSlots);
        Assert.Equal(5, Enum.GetValues<CoreAttr>().Length);
        Assert.True(Defs.Mutations.Length >= 12);
        Assert.True(Defs.Cores.Length >= 5);
        Assert.Equal(Defs.Mutations.Length, Defs.Mutations.Select(m => m.Name).Distinct().Count());
    }

    [Fact]
    public void Draft_Is_NonPausing_Distinct_And_Hotkey_Pickable()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 42);
        s.RecomputeStats();
        s.AddEssence(Defs.EssenceForLevel(1) + 1);
        Assert.True(s.DraftOpen);
        Assert.Equal(3, s.DraftChoices.Distinct().Count());
        int picked = s.DraftChoices[1];
        Assert.True(s.PickDraft(1));
        Assert.False(s.DraftOpen);
        Assert.True((s.MutationMask & (1u << picked)) != 0);
        // Simulation keeps ticking while draft is open (Arena never pauses).
        var arena = new Arena(1, 42, 500);
        arena.Join(s, Vector2.Zero);
        s.AddEssence(Defs.EssenceForLevel(2));
        Assert.True(s.DraftOpen);
        uint t0 = arena.Tick;
        for (int i = 0; i < 30; i++) arena.Step();
        Assert.Equal(t0 + 30, arena.Tick);
        arena.Inputs[0].Buttons = InputCmd.BtnDraft3;
        arena.Step();
        Assert.False(s.DraftOpen);
    }

    [Fact]
    public void Mutation_Synergy_And_Cores_Change_Stats()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 1);
        s.RecomputeStats(); float basePull = s.Stats.PullStrength;
        s.MutationMask = (1u << 1) | (1u << 2) | (1u << 10); // 3 Gravity cards => synergy
        s.RecomputeMods(); s.RecomputeStats();
        Assert.True(s.Stats.PullStrength > basePull * (1f + 0.25f + 0.10f) * 1.15f - 1);
        float before = s.Stats.InfluenceRadius;
        s.SocketCore(3);
        s.RecomputeStats();
        Assert.True(s.Stats.InfluenceRadius > before * 1.29f);
        for (int c = 0; c < 5; c++) s.SocketCore(c);
        Assert.Equal(3, s.CoreSockets.Count(x => x >= 0));
    }

    [Fact]
    public void Increased_Mutations_Sum_Additively_While_More_Core_Multiplies()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 7);
        s.RecomputeStats();
        float basePull = s.Stats.PullStrength;
        // Mutation 2 (+25% PullInc) + Mutation 10 (+10% PullInc) => 1.35x Increased (only 2 Gravity tags, so no synergy)
        s.MutationMask = (1u << 2) | (1u << 10);
        s.RecomputeMods();
        s.RecomputeStats();
        Assert.Equal(basePull * 1.35f, s.Stats.PullStrength, 1f);
        // Core 0 (Binary Companion Core: 1.2x More PullMult) multiplies on top of the additive Increased bucket
        s.SocketCore(0);
        s.RecomputeStats();
        Assert.Equal(basePull * 1.35f * 1.2f, s.Stats.PullStrength, 1f);
    }

    [Fact]
    public void DamagePayload_Respects_ShedResist_Isolation_And_Knockback()
    {
        var src = new Singularity(0, Archetype.KerrVortex, false, 11);
        var tgt = new Singularity(1, Archetype.SchwarzschildMaw, false, 11) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 4.0 };
        var arena = new Arena(1, 11, 100);
        arena.Join(src, Vector2.Zero);
        arena.Join(tgt, new Vector2(100, 0));
        tgt.RecomputeStats();
        double m0 = tgt.Log10Mass;
        // Isolation blocks damage completely
        tgt.IsolationTicks = 5;
        Assert.Equal(0.0, arena.ApplyDamage(new DamagePayload(0, 1, 0.5, new Vector2(20, 0), false)));
        Assert.Equal(m0, tgt.Log10Mass);
        // When not isolated, damage is scaled by (1 - ShedResist) and applies knockback
        tgt.IsolationTicks = 0;
        double loss = arena.ApplyDamage(new DamagePayload(0, 1, 0.5, new Vector2(25, 0), true));
        Assert.Equal(0.5 * (1.0 - tgt.Stats.ShedResist), loss, 4);
        Assert.True(tgt.Log10Mass < m0);
        Assert.Equal(25f, arena.World.Attractors[1].Velocity.X, 1e-3f);
    }

    [Fact]
    public void RivalBrain_WhenMovementRestricted_RemainsStationaryAndEmitsZeroMove()
    {
        var rival = new Singularity(0, Archetype.QuasarEngine, true, 42);
        var arena = new Arena(1, 42, 500) { AllowRivalMovement = false };
        var startPos = new Vector2(100f, 200f);
        arena.Join(rival, startPos, ai: true);

        var brain = arena.Brains[0]!;
        var cmd = brain.Decide(arena, 0);

        Assert.Equal(Vector2.Zero, cmd.Move);
        Assert.Equal(0, cmd.Buttons & InputCmd.BtnMobility);

        for (int i = 0; i < 60; i++)
        {
            arena.Step();
        }

        ref var at = ref arena.World.Attractors[0];
        Assert.Equal(startPos.X, at.Position.X, 1e-3f);
        Assert.Equal(startPos.Y, at.Position.Y, 1e-3f);
        Assert.Equal(Vector2.Zero, at.Velocity);
    }

    [Fact]
    public void RivalBrain_Transitions_Across_Farm_Hunt_Flee_And_ApexContest()
    {
        var rival = new Singularity(0, Archetype.QuasarEngine, true, 21) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 5.5 };
        var arena = new Arena(1, 21, 500);
        int apexIdx = Enumerable.Range(0, arena.World.BodyCount).First(i => arena.World.Bodies[i].Class == BodyClass.Apex);
        arena.Join(rival, new Vector2(-1500, -1500));
        var brain = arena.Brains[0]!;
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.Farm, brain.Current);

        // Smaller prey nearby -> Hunt (after Tier 1 grace period)
        arena.Tick = RivalBrain.Tier1HuntGraceTicks;
        var prey = new Singularity(1, Archetype.KerrVortex, false, 21) { Log10Mass = rival.Log10Mass - 1.0 };
        int preySlot = arena.Join(prey, new Vector2(-1400, -1500));
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.Hunt, brain.Current);
        Assert.Equal(RivalBrain.Mode.Farm, brain.Previous);

        // Larger predator nearby -> Flee
        var predator = new Singularity(2, Archetype.SchwarzschildMaw, false, 21) { Log10Mass = rival.Log10Mass + 1.5 };
        int predSlot = arena.Join(predator, new Vector2(-1450, -1500));
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.Flee, brain.Current);
        Assert.Equal(RivalBrain.Mode.Hunt, brain.Previous);

        // Remove prey/predator and position high-progress rival near Apex -> ApexContest
        arena.Detach(preySlot);
        arena.Detach(predSlot);
        rival.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 7.5;
        rival.ToAttractor(ref arena.World.Attractors[0]);
        arena.World.Attractors[0].Position = arena.World.Bodies[apexIdx].Position + new Vector2(40, 0);
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.ApexContest, brain.Current);
        Assert.Equal(RivalBrain.Mode.Flee, brain.Previous);
    }

    [Fact]
    public void Square_Cube_Larger_Is_Slower()
    {
        var small = new Singularity(0, Archetype.KerrVortex, false, 1);
        var large = new Singularity(1, Archetype.KerrVortex, false, 1) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 7.9 };
        small.RecomputeStats(); large.RecomputeStats();
        Assert.True(small.Stats.MaxSpeed > large.Stats.MaxSpeed);
        Assert.True(large.Stats.InfluenceRadius > small.Stats.InfluenceRadius);
    }

    [Fact]
    public void Skills_Respect_Cooldowns_And_Emit_Events()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, 1);
        var arena = new Arena(1, 1, 200);
        arena.Join(s, Vector2.Zero);
        arena.Inputs[0].Buttons = InputCmd.BtnMobility | InputCmd.BtnPrimary | InputCmd.BtnOffensive | InputCmd.BtnUltimate;
        arena.Inputs[0].Aim = new Vector2(1, 0);
        arena.Step();
        Assert.Equal(4, arena.SkillEventCount);
        Assert.True(s.SurgeTicks > 0 && s.JetTicks > 0);
        arena.Step();
        Assert.Equal(0, arena.SkillEventCount);
        Assert.All(s.Cooldowns, c => Assert.True(c > 0));
    }

    [Fact]
    public void Quasar_Jet_Lets_Late_Singularity_Devour_Apex_And_Drops_Core()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 3) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 7.5 };
        var arena = new Arena(1, 3, 2500);
        int apexIdx = Enumerable.Range(0, arena.World.BodyCount).First(i => arena.World.Bodies[i].Class == BodyClass.Apex);
        arena.Join(s, arena.World.Bodies[apexIdx].Position + new Vector2(8, 0));
        arena.Inputs[0].Buttons = InputCmd.BtnUltimate;
        for (int i = 0; i < 300; i++) { arena.Step(); arena.Inputs[0].Buttons = 0; }
        Assert.Equal(0, arena.World.Bodies[apexIdx].Alive);
        Assert.Contains(s.CoreSockets, c => c >= 0);
    }

    [Fact]
    public void Collapse_Grace_Respawn_Tier2_Then_Sudden_Death_Tier3()
    {
        var rng = new DetRng(1);
        var a = new Singularity(0, Archetype.KerrVortex, false, 1)
        {
            TierIndex = 2,
            PhaseParryTicks = 5,
            DestabilizedTicks = 10,
            PrevButtons = 3,
        };
        Assert.True(a.Collapse(ref rng)); Assert.True(a.Alive);
        Assert.Equal(0, a.PhaseParryTicks);
        Assert.Equal(0, a.DestabilizedTicks);
        Assert.Equal(0u, a.PrevButtons);
        Assert.False(a.Collapse(ref rng)); Assert.False(a.Alive);
        var b = new Singularity(1, Archetype.KerrVortex, false, 1) { TierIndex = 3 };
        Assert.False(b.Collapse(ref rng)); Assert.False(b.Alive);
    }

    [Fact]
    public void Larger_Singularity_Devours_Smaller_And_Rivals_Run_Same_Rules()
    {
        var big = new Singularity(0, Archetype.SchwarzschildMaw, false, 9) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 3.0 };
        var small = new Singularity(1, Archetype.KerrVortex, false, 9);
        var arena = new Arena(1, 9, 100);
        arena.Join(big, Vector2.Zero);
        arena.Join(small, new Vector2(1, 0));
        arena.Step();
        Assert.Equal(1, big.Kills);
        Assert.Equal(0, small.RespawnsLeft); // Tier 1 grace respawn consumed
        Assert.True(small.Alive);
    }

    [Fact]
    public void AI_Rival_Farms_Grows_Drafts_And_Flees_Larger()
    {
        var rival = new Singularity(1, Archetype.QuasarEngine, true, 5);
        var arena = new Arena(1, 5, 2500);
        arena.Join(rival, new Vector2(200, 200));
        double m0 = rival.Log10Mass;
        for (int i = 0; i < 60 * 40; i++) arena.Step();
        Assert.True(rival.Log10Mass > m0, "rival gained mass");
        Assert.True(rival.Level > 0 && rival.MutationCount > 0, "rival drafted mutations");

        var brain = arena.Brains[0]!;
        var predator = new Singularity(2, Archetype.SchwarzschildMaw, false, 5) { Log10Mass = rival.Log10Mass + 1.5 };
        arena.Join(predator, arena.World.Attractors[0].Position + new Vector2(150, 0));
        arena.Step();
        Assert.Equal(RivalBrain.Mode.Flee, brain.Current);
    }

    [Fact]
    public void Rail_Slingshot_Strips_Mass_Leader_Bounty()
    {
        var leader = new Singularity(0, Archetype.SchwarzschildMaw, false, 2) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 5.0 };
        var chaser = new Singularity(1, Archetype.KerrVortex, false, 2);
        var arena = new Arena(1, 2, 100);
        arena.Join(leader, new Vector2(200, 0));
        arena.Join(chaser, Vector2.Zero);
        double lm = leader.Log10Mass, cm = chaser.Log10Mass;
        arena.Inputs[1].Buttons = InputCmd.BtnOffensive; arena.Inputs[1].Aim = new Vector2(1, 0);
        arena.Step();
        Assert.True(leader.Log10Mass < lm);
        Assert.True(chaser.Log10Mass > cm);
    }

    [Fact]
    public void Endgame_Devour_Great_Attractor_And_Last_Singularity_Standing_Win_Loss()
    {
        // 1. Great Attractor consumption in Tier 5 sets VictoryGreatAttractor
        var host = new SimHost(42, 500) { Mode = IntegratorMode.Sequential };
        var s = host.AddSingularity(Archetype.SchwarzschildMaw, false, 5, new Vector2(5, 0));
        s.Log10Mass = ScaleTiers.FloorLog10Mass(5) + 7.5;
        s.RecomputeStats();
        var a5 = host.GetArena(5);
        s.ToAttractor(ref a5.World.Attractors[0]);
        // Trigger ultimate jet for high pull threshold to consume the Great Attractor (Apex at index 0)
        host.SubmitInput(new InputCmd { PlayerId = (byte)s.Id, Buttons = InputCmd.BtnUltimate });
        for (int i = 0; i < 300; i++)
        {
            host.Step();
            host.SubmitInput(new InputCmd { PlayerId = (byte)s.Id, Buttons = 0 });
            if (host.Outcome == MatchOutcome.VictoryGreatAttractor) break;
        }
        Assert.Equal(MatchOutcome.VictoryGreatAttractor, host.Outcome);
        Assert.Equal(s.Id, host.WinnerId);

        // 2. Last Singularity Standing in Tier 3+ sets VictoryByConsumption
        var host2 = new SimHost(99, 100) { Mode = IntegratorMode.Sequential };
        var s1 = host2.AddSingularity(Archetype.SchwarzschildMaw, false, 3, Vector2.Zero);
        s1.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 4.0;
        var s2 = host2.AddSingularity(Archetype.KerrVortex, true, 3, new Vector2(1, 0));
        s2.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.1;
        s2.Cooldowns[0] = 99; s2.Cooldowns[2] = 99; // Prevent escape during instantaneous duel test
        var a3 = host2.GetArena(3);
        s1.ToAttractor(ref a3.World.Attractors[0]);
        s2.ToAttractor(ref a3.World.Attractors[1]);

        host2.Step(); // Duel devours s2, eliminating rival with Sudden Death (no Tier 3 grace)
        Assert.False(s2.Alive);
        Assert.Equal(MatchOutcome.VictoryByConsumption, host2.Outcome);
        Assert.Equal(s1.Id, host2.WinnerId);

        // 3. Player defeat if local singularity collapses
        var host3 = new SimHost(101, 100) { Mode = IntegratorMode.Sequential };
        var p0 = host3.AddSingularity(Archetype.KerrVortex, false, 3, Vector2.Zero);
        p0.Log10Mass = ScaleTiers.FloorLog10Mass(3) - 2.0; // Below critical margin triggers collapse
        host3.Step();
        Assert.False(p0.Alive);
        Assert.Equal(MatchOutcome.DefeatCollapsed, host3.Outcome);
    }

    [Fact]
    public void CodexTiers_Contains_Valid_Five_Tier_Entries()
    {
        Assert.NotNull(Defs.CodexTiers);
        Assert.Equal(5, Defs.CodexTiers.Length);
        for (int i = 0; i < 5; i++)
        {
            var entry = Defs.CodexTiers[i];
            Assert.Equal(i + 1, entry.TierIndex);
            Assert.False(string.IsNullOrWhiteSpace(entry.Title));
            Assert.False(string.IsNullOrWhiteSpace(entry.ContainmentLog));
        }
    }

    [Fact]
    public void Essence_Curve_And_Hazard_Recovery_Meet_Match_Pacing_Targets()
    {
        Assert.Equal(50.0, Defs.EssenceForLevel(1), 1e-6);
        double prev = 0.0;
        for (int lvl = 1; lvl <= 15; lvl++)
        {
            double cur = Defs.EssenceForLevel(lvl);
            Assert.True(cur > prev, $"Level {lvl} essence {cur} should exceed previous {prev}");
            prev = cur;
        }
        Assert.True(Defs.EssenceForLevel(12) < 3500.0);

        using var w = new GravityWorld(1, 7) { Mode = IntegratorMode.Sequential };
        var hz = new SpawnEntity
        {
            EntityId = 1,
            Class = MatterClass.Hazard,
            Position = new Vector2(10, 0),
            MassResistance = 20,
            RelativeMass = 10,
            AnchorIndex = -1
        };
        w.LoadSpawn(new[] { hz });
        var at = new Attractor
        {
            Position = Vector2.Zero,
            PullStrength = 30000f,
            Softening = 8f,
            InfluenceRadius = 220f,
            HorizonRadius = 24f,
            Spin = 20f,
            PullThreshold = 5f,
            ShedResist = 0.2f,
            GainMultiplier = 1f,
            Log10Mass = ScaleTiers.FloorLog10Mass(1) + 2.0,
            Active = 1
        };
        w.AddAttractor(at);
        double m0 = w.Attractors[0].Log10Mass;
        w.Step();

        double expectedLoss = GravityWorld.ShedDecades * (1.0 - at.ShedResist);
        Assert.Equal(m0 - expectedLoss, w.Attractors[0].Log10Mass, 1e-6);
        Assert.Equal(60, w.Attractors[0].InvulnTicks);

        int debrisCount = 0;
        double debrisMassSum = 0.0;
        for (int i = 0; i < w.BodyCount; i++)
        {
            if (w.Bodies[i].Alive != 0 && w.Bodies[i].Class == BodyClass.Debris)
            {
                debrisCount++;
                debrisMassSum += w.Bodies[i].Mass;
            }
        }
        Assert.Equal(GravityWorld.DebrisPerShed, debrisCount);
        double expectedDebrisMass = (expectedLoss / GravityWorld.MassGainPerRel) * GravityWorld.ShedRecoveryRatio;
        Assert.Equal(expectedDebrisMass, debrisMassSum, 1e-4);
    }

    [Fact]
    public void RivalBrain_InTier1BeforeGraceTicks_FarmsInsteadOfHuntingSmallerPrey()
    {
        var rival = new Singularity(0, Archetype.QuasarEngine, true, 31) { Log10Mass = ScaleTiers.FloorLog10Mass(1) + 3.0 };
        var arena = new Arena(1, 31, 500);
        arena.Join(rival, new Vector2(-1500, -1500));
        var prey = new Singularity(1, Archetype.KerrVortex, false, 31) { Log10Mass = rival.Log10Mass - 1.0 };
        arena.Join(prey, new Vector2(-1400, -1500));

        var brain = arena.Brains[0]!;
        arena.Tick = RivalBrain.Tier1HuntGraceTicks - 1;
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.Farm, brain.Current);

        arena.Tick = RivalBrain.Tier1HuntGraceTicks;
        brain.Decide(arena, 0);
        Assert.Equal(RivalBrain.Mode.Hunt, brain.Current);
    }

    [Fact]
    public void RivalBrain_InTier5WithoutHumanPresent_DoesNotContestGreatAttractorBeforeClimax()
    {
        // 1. Verify SimHost Tier 5 ascension places singularity at radius >= 400f
        var host = new SimHost(55, 100) { Mode = IntegratorMode.Sequential };
        var ascender = host.AddSingularity(Archetype.KerrVortex, true, 4, Vector2.Zero);
        ascender.Log10Mass = ScaleTiers.FloorLog10Mass(4) + 8.5;
        ascender.AscendPending = true;
        host.Step();
        Assert.Equal(5, ascender.TierIndex);
        var a5 = host.GetArena(5);
        Assert.True(a5.World.Attractors[0].Position.Length() >= 400f);

        // 2. Verify AI rival in Tier 5 without human present does not contest Great Attractor before tick 54_000
        var rival = new Singularity(0, Archetype.QuasarEngine, true, 66) { TierIndex = 5, Log10Mass = ScaleTiers.FloorLog10Mass(5) + 7.5 };
        var arena5 = new Arena(5, 66, 500);
        for (int i = 0; i < arena5.World.BodyCount; i++)
        {
            if (arena5.World.Bodies[i].Class == BodyClass.Hazard) arena5.World.Bodies[i].Alive = 0;
        }
        int apexIdx = Enumerable.Range(0, arena5.World.BodyCount).First(i => arena5.World.Bodies[i].Class == BodyClass.Apex);
        arena5.Join(rival, arena5.World.Bodies[apexIdx].Position + new Vector2(40, 0), ai: true);
        rival.RecomputeStats();
        rival.ToAttractor(ref arena5.World.Attractors[0]);
        arena5.World.Attractors[0].PullThreshold = 999f;

        var brain = arena5.Brains[0]!;
        arena5.Tick = 10_000;
        brain.Decide(arena5, 0);
        Assert.NotEqual(RivalBrain.Mode.ApexContest, brain.Current);

        // Once a human player joins Tier 5 (or tick >= 54_000), ApexContest is allowed
        var human = new Singularity(1, Archetype.SchwarzschildMaw, false, 66) { TierIndex = 5, Log10Mass = ScaleTiers.FloorLog10Mass(5) + 1.0 };
        arena5.Join(human, new Vector2(1200, 0), ai: false);
        brain.Decide(arena5, 0);
        Assert.Equal(RivalBrain.Mode.ApexContest, brain.Current);
    }

    [Fact]
    public void Mitochondrion_Consumption_Grants_240Tick_AtpSurge_And_Expires_Cleanly()
    {
        var arena = new Arena(1, 88, 64, IntegratorMode.Sequential);
        for (int i = 0; i < arena.World.BodyCount; i++) arena.World.Bodies[i].Alive = 0;

        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 88);
        arena.Join(s, new Vector2(300f, 300f));
        s.RecomputeStats();
        float baseSpeed = s.Stats.MaxSpeed;
        float basePull = s.Stats.PullStrength;

        // Place a consumable Mitochondrion directly inside the player's horizon
        arena.World.Bodies[1] = new AttractableBody
        {
            Position = new Vector2(300f, 300f),
            Velocity = Vector2.Zero,
            MassResistance = 0.5f,
            Mass = 0.001f, // tiny mass so radius change is negligible
            Anchor = -1,
            EntityId = TierSpawner.MakeId(1, 1),
            VisualType = BioVisual.Mitochondrion,
            Class = BodyClass.Sub,
            Alive = 1,
        };

        arena.Step();
        Assert.Equal(240, s.AtpSurgeTicks);

        s.RecomputeStats();
        Assert.Equal(baseSpeed * 1.30f, s.Stats.MaxSpeed, 0.5f);
        Assert.Equal(basePull * 1.25f, s.Stats.PullStrength, 50f);

        // Tick 240 times so ATP Surge expires
        for (int t = 0; t < 240; t++) arena.Step();
        Assert.Equal(0, s.AtpSurgeTicks);

        s.RecomputeStats();
        Assert.Equal(baseSpeed, s.Stats.MaxSpeed, 0.5f);
        Assert.Equal(basePull, s.Stats.PullStrength, 50f);
    }

    [Fact]
    public void OrbitalRing_CapturesAndImplodesWithComboBonus()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 7);
        var arena = new Arena(1, 7, 100);
        arena.Join(s, Vector2.Zero);

        var spawn = new SpawnEntity[8];
        for (int i = 0; i < 8; i++)
        {
            float ang = i * (MathF.Tau / 8f);
            Vector2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
            Vector2 tan = new(-dir.Y, dir.X);
            spawn[i] = new SpawnEntity
            {
                Position = dir * 26f,
                Velocity = tan * 35f,
                MassResistance = 0.2f,
                RelativeMass = 1.0f,
                Class = MatterClass.SubThreshold,
                AnchorIndex = -1,
                EntityId = (uint)(100 + i),
                VisualType = 0,
            };
        }
        arena.World.LoadSpawn(spawn);

        for (int t = 0; t < 5; t++)
        {
            arena.Step();
        }

        int orbitCountBefore = arena.World.Attractors[0].OrbitCount;
        Assert.True(orbitCountBefore > 0, $"Expected OrbitCount > 0 after 5 ticks, got {orbitCountBefore}");

        int aliveBefore = arena.World.AliveCount();
        Assert.Equal(8, aliveBefore);
        double massBefore = s.Log10Mass;

        float r = ScaleRebaser.RadiusFor(1, massBefore);
        float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
        double singleGainNoCombo = 1.0f * GravityWorld.MassGainPerRel * s.Stats.GainMult * taper;
        double expectedComboMult = 1.0 + 0.06 * aliveBefore;

        arena.Inputs[0].Buttons = InputCmd.BtnPrimary;
        arena.Step();

        Assert.Equal(0, arena.World.AliveCount());
        double actualGain = s.Log10Mass - massBefore;
        Assert.True(actualGain > singleGainNoCombo * aliveBefore * 1.35, $"Expected combo bonus gain > {singleGainNoCombo * aliveBefore * 1.35}, got {actualGain} (expected ~{singleGainNoCombo * aliveBefore * expectedComboMult})");
    }

    [Fact]
    public void KineticRailHurl_LaunchesOrbitingBodiesAndStripsHazardArmor()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, 11);
        var arena = new Arena(1, 11, 100);
        arena.Join(s, Vector2.Zero);

        var spawn = new SpawnEntity[]
        {
            new() { Position = new Vector2(22f, 0f), Velocity = new Vector2(0f, 30f), MassResistance = 0.2f, RelativeMass = 1.0f, Class = MatterClass.SubThreshold, AnchorIndex = 0, EntityId = 201u, VisualType = 0 },
            new() { Position = new Vector2(120f, 0f), Velocity = Vector2.Zero, MassResistance = 8.0f, RelativeMass = 16.0f, Class = MatterClass.Hazard, AnchorIndex = -1, EntityId = 202u, VisualType = 0 },
        };
        arena.World.LoadSpawn(spawn);
        arena.World.Bodies[0].OrbitState = 1;
        arena.World.Bodies[0].Anchor = 0;
        arena.World.Attractors[0].OrbitCount = 1;
        Assert.Equal(2, arena.World.Bodies[1].ArmorPlates);

        arena.Inputs[0].Aim = new Vector2(1f, 0f);
        arena.Inputs[0].Buttons = InputCmd.BtnOffensive;
        arena.Step();
        Assert.Equal(BodyClass.Ballistic, arena.World.Bodies[0].Class);

        arena.Inputs[0].Buttons = 0;
        bool sawArmorStripped = false;
        bool sawBallisticHit = false;
        for (int t = 0; t < 15; t++)
        {
            arena.Step();
            for (int e = 0; e < arena.World.EventCount; e++)
            {
                if (arena.World.Events[e].Kind == PhysEventKind.ArmorStripped) sawArmorStripped = true;
                if (arena.World.Events[e].Kind == PhysEventKind.BallisticHit) sawBallisticHit = true;
            }
        }

        Assert.True(sawArmorStripped, "Expected ArmorStripped event");
        Assert.True(sawBallisticHit, "Expected BallisticHit event");
        Assert.Equal(1, arena.World.Bodies[1].ArmorPlates);
    }

    [Fact]
    public void SkillCast_RequiresEdgeTransition_DoesNotAutoRepeatOnHold()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 13);
        var arena = new Arena(1, 13, 100);
        arena.Join(s, Vector2.Zero);

        arena.Inputs[0].Aim = new Vector2(1f, 0f);
        arena.Inputs[0].Buttons = InputCmd.BtnMobility;

        arena.Step();
        Assert.Equal(1, arena.SkillEventCount);
        Assert.True(s.Cooldowns[0] > 0);

        for (int t = 1; t < 250; t++)
        {
            arena.Step();
            Assert.Equal(0, arena.SkillEventCount);
        }

        Assert.Equal(0, s.Cooldowns[0]);

        // Release for 1 tick
        arena.Inputs[0].Buttons = 0;
        arena.Step();
        Assert.Equal(0, arena.SkillEventCount);

        // Press again -> fires on rising edge
        arena.Inputs[0].Buttons = InputCmd.BtnMobility;
        arena.Step();
        Assert.Equal(1, arena.SkillEventCount);
    }

    [Fact]
    public void DualPathAscension_RequiresApexOrStabilization_AndResetsBuffs()
    {
        var host = new SimHost(701UL) { BodiesPerTier = 64 };
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, false, 1, new Vector2(900f, 900f));
        p0.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.99 * ScaleTiers.DecadesPerTier;

        // Stabilization path requires 180 consecutive ticks at >= 0.98 progress without ShedHit
        for (int t = 0; t < 179; t++)
        {
            if (t == 170)
            {
                p0.SurgeTicks = 50;
                p0.JetTicks = 50;
                p0.AtpSurgeTicks = 50;
            }
            host.Step();
            Assert.Equal(1, p0.TierIndex);
        }
        host.Step();
        Assert.Equal(2, p0.TierIndex);
        Assert.Equal(0, p0.SurgeTicks);
        Assert.Equal(0, p0.JetTicks);
        Assert.Equal(0, p0.AtpSurgeTicks);
        Assert.Equal(0, p0.StabilizationTicks);
        Assert.False(p0.ApexConsumedInTier);

        // Apex path unlocks immediately at >= 0.85 progress
        var p1 = host.AddSingularity(Archetype.KerrVortex, false, 1, new Vector2(100f, 0f));
        p1.ApexConsumedInTier = true;
        p1.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.86 * ScaleTiers.DecadesPerTier;
        host.Step();
        Assert.Equal(2, p1.TierIndex);
    }

    [Fact]
    public void TutorialLeashMode_ClampsRivalMassAndPreventsOvertake()
    {
        var host = new SimHost(702UL) { BodiesPerTier = 64, TutorialLeashMode = true };
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        var rival = host.AddSingularity(Archetype.KerrVortex, true, 1, new Vector2(200f, 0f));

        rival.Log10Mass = p0.Log10Mass + 2.5;
        host.Step();

        Assert.Equal(1, rival.TierIndex);
        Assert.True(rival.Log10Mass <= p0.Log10Mass + 0.35 + 1e-6);
    }

    [Fact]
    public void ThreeTagSynergy_SetsSynergyFlags_AndActivatesKeystones()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, 99UL);
        // Pick 3 Gravity mutations: Id 1, 2, 10
        s.MutationMask = (1u << 1) | (1u << 2) | (1u << 10);
        s.RecomputeMods();
        Assert.True(s.HasSynergy(MutationTag.Gravity));
        Assert.False(s.HasSynergy(MutationTag.Spin));

        // Add 3 Spin mutations: Id 3, 11, 13
        s.MutationMask |= (1u << 3) | (1u << 11) | (1u << 13);
        s.RecomputeMods();
        Assert.True(s.HasSynergy(MutationTag.Spin));

        Attractor at = default;
        s.ToAttractor(ref at);
        Assert.Equal(s.SynergyFlags, at.SynergyFlags);
    }

    [Theory]
    [InlineData(MatchOutcome.VictoryGreatAttractor, 0, true, true)]
    [InlineData(MatchOutcome.VictoryByConsumption, 0, true, true)]
    [InlineData(MatchOutcome.VictoryAreaCleared, 0, true, true)]
    [InlineData(MatchOutcome.VictoryGreatAttractor, 1, true, false)] // a rival won and the player is still alive
    [InlineData(MatchOutcome.VictoryGreatAttractor, 0, false, false)]
    [InlineData(MatchOutcome.DefeatCollapsed, -1, false, false)]
    [InlineData(MatchOutcome.DefeatCollapsed, 0, true, false)]
    [InlineData(MatchOutcome.Ongoing, -1, true, false)]
    public void HasWon_NeedsAVictoryByThisLivingPlayer(MatchOutcome outcome, int winner, bool alive, bool won)
    {
        var host = new SimHost(42);
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        host.AddSingularity(Archetype.SchwarzschildMaw, true);
        player.Alive = alive;
        host.Outcome = outcome;
        host.WinnerId = winner;

        Assert.Equal(won, host.HasWon(player.Id));
        Assert.False(host.HasWon(7));
    }
}
