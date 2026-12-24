using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class CellularStadiumTests
{
    [Fact]
    public void Generate_Builds_1200x640_Stadium_With_3_Anchors_Bridges_CrystalGates_And_EastSeal()
    {
        CellularStadiumMap map = CellularStadiumGenerator.Generate(42UL);
        CellularStadiumMap mapRepeat = CellularStadiumGenerator.Generate(42UL);

        Assert.Equal(new Vector2(600f, 320f), map.HalfExtents);
        Assert.Equal(new Vector2(-480f, 0f), map.PlayerSpawn);
        Assert.Equal(new Vector2(480f, 0f), map.RiftCenter);
        Assert.NotNull(map.Topology);
        Assert.Equal(3, map.AnchorEntityIds.Length);
        Assert.True(map.BridgeSplines.Length >= 2, $"Expected >= 2 bridge splines, got {map.BridgeSplines.Length}");

        // Determinism check
        Assert.Equal(TierSpawner.Hash(map.Topology.Entities), TierSpawner.Hash(mapRepeat.Topology.Entities));

        // PlayerSpawn is on walkable non-chasm deck
        ElevationBand spawnBand = map.Topology.Elevation.GetBand(map.PlayerSpawn, out CellWalkFlags spawnFlags);
        Assert.NotEqual(ElevationBand.Chasm, spawnBand);
        Assert.True((spawnFlags & CellWalkFlags.Walkable) != 0, "PlayerSpawn must be Walkable.");

        // Exactly 3 Bio-Anchors in X in [-320f, 260f] and 1 dormant MitoticLeviathan at (440f, 0f)
        int anchorCount = 0;
        int bossCount = 0;
        int miteCount = 0;
        int swimmerCount = 0;
        int shardCount = 0;
        Vector2 bossPos = default;

        for (int i = 0; i < map.Topology.Entities.Length; i++)
        {
            ref readonly var e = ref map.Topology.Entities[i];
            Assert.InRange(e.Position.X, -map.HalfExtents.X, map.HalfExtents.X);
            Assert.InRange(e.Position.Y, -map.HalfExtents.Y, map.HalfExtents.Y);

            if (e.VisualType == BioVisual.BioticGenerator)
            {
                anchorCount++;
                Assert.InRange(e.Position.X, -320f, 260f);
                ElevationBand ab = map.Topology.Elevation.GetBand(e.Position, out CellWalkFlags af);
                Assert.NotEqual(ElevationBand.Chasm, ab);
                Assert.True((af & CellWalkFlags.Walkable) != 0);
            }
            else if (e.VisualType == BioVisual.MitoticLeviathan)
            {
                bossCount++;
                bossPos = e.Position;
                Assert.Equal(map.BossEntityId, e.EntityId);
            }
            else if (e.VisualType == BioVisual.CrawlingMite) miteCount++;
            else if (e.VisualType == BioVisual.FlagellateSwimmer) swimmerCount++;
            else if (e.VisualType == BioVisual.CrystalShard) shardCount++;
        }

        Assert.Equal(3, anchorCount);
        Assert.Equal(1, bossCount);
        Assert.Equal(new Vector2(440f, 0f), bossPos);
        Assert.True(miteCount > 0, "Expected CrawlingMite entities.");
        Assert.True(swimmerCount > 0, "Expected FlagellateSwimmer entities.");
        Assert.True(shardCount > 0, "Expected CrystalShard entities.");

        // >= 2 TerrainBridge spans over ChasmVoid
        Assert.True(map.Topology.BridgeCount >= 2, $"Expected >= 2 bridges, got {map.Topology.BridgeCount}");
        int bridgesOverChasm = 0;
        int chasmPlateaus = 0;
        for (int p = 0; p < map.Topology.PlateauCount; p++)
        {
            if (map.Topology.Plateaus[p].Band == ElevationBand.Chasm) chasmPlateaus++;
        }
        Assert.True(chasmPlateaus >= 2, "Expected at least 2 Chasm plateaus.");

        for (int b = 0; b < map.Topology.BridgeCount; b++)
        {
            ref readonly var br = ref map.Topology.Bridges[b];
            Vector2 mid = (br.Start + br.End) * 0.5f;
            map.Topology.Elevation.GetBand(mid, out CellWalkFlags midFlags);
            if ((midFlags & CellWalkFlags.Bridge) != 0 && (midFlags & CellWalkFlags.Walkable) != 0)
            {
                bridgesOverChasm++;
            }
        }
        Assert.True(bridgesOverChasm >= 2, $"Expected >= 2 walkable bridge spans, got {bridgesOverChasm}");

        // >= 2 DestructibleCrust crystal gates
        int crystalGates = 0;
        for (int w = 0; w < map.Topology.WallCount; w++)
        {
            if (map.Topology.Walls[w].Kind == WallKind.DestructibleCrust) crystalGates++;
        }
        Assert.True(crystalGates >= 2, $"Expected >= 2 DestructibleCrust crystal gates, got {crystalGates}");

        // Unbroken East Seal wall at X = 280f
        Assert.InRange(map.EastSealWallIndex, 0, map.Topology.WallCount - 1);
        ref readonly var seal = ref map.Topology.Walls[map.EastSealWallIndex];
        Assert.Equal(280f, seal.Start.X, 2);
        Assert.Equal(280f, seal.End.X, 2);
        Assert.Equal((byte)0, seal.Broken);
    }

    [Fact]
    public void Simultaneous_ThreeAnchor_Kill_Shatters_EastSeal_And_Awakens_Boss_Once()
    {
        var arena = new Arena(1, 42UL, ruleset: ArenaRuleset.CampaignStadium);
        var player = new Singularity(0, Archetype.SchwarzschildMaw, false, 42UL);
        arena.Join(player, arena.StadiumMap!.PlayerSpawn);

        Assert.Equal(ArenaRuleset.CampaignStadium, arena.Ruleset);
        Assert.Equal(Area1Stage.BreachAnchors, arena.Stage);
        Assert.Equal(3, arena.BioAnchorsRemaining);
        Assert.Equal(0, arena.World.Topology!.BarrierRevision);
        Assert.Equal((byte)0, arena.World.Walls[arena.StadiumMap.EastSealWallIndex].Broken);
        Assert.False(arena.StadiumMap.BossAwakened);

        // Step while anchors are alive -> boss stays dormant at (440, 0)
        for (int t = 0; t < 5; t++) arena.Step();
        Assert.Equal(Area1Stage.BreachAnchors, arena.Stage);
        Assert.False(arena.StadiumMap.BossAwakened);

        // Kill all 3 Bio-Anchors simultaneously in the same tick
        int killed = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            ref var b = ref arena.World.Bodies[i];
            if (b.Alive != 0 && Array.IndexOf(arena.StadiumMap.AnchorEntityIds, b.EntityId) >= 0)
            {
                b.Alive = 0;
                killed++;
            }
        }
        Assert.Equal(3, killed);

        arena.Step();

        Assert.Equal(Area1Stage.HeartUnlocked, arena.Stage);
        Assert.Equal(0, arena.BioAnchorsRemaining);
        Assert.Equal(1, arena.World.Topology.BarrierRevision);
        Assert.Equal((byte)1, arena.World.Walls[arena.StadiumMap.EastSealWallIndex].Broken);
        Assert.Equal((byte)1, arena.World.Topology.Walls[arena.StadiumMap.EastSealWallIndex].Broken);
        Assert.True(arena.StadiumMap.BossAwakened);

        // Verify boss is live at ~(440, 0) and subsequent ticks do not re-trigger seal break or duplicate boss
        int liveBosses = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.MitoticLeviathan)
            {
                liveBosses++;
                Assert.True(Vector2.Distance(arena.World.Bodies[i].Position, new Vector2(440f, 0f)) < 15f);
            }
        }
        Assert.Equal(1, liveBosses);

        for (int t = 0; t < 10; t++) arena.Step();
        Assert.Equal(1, arena.World.Topology.BarrierRevision);
        Assert.Equal(Area1Stage.HeartUnlocked, arena.Stage);
    }

    [Fact]
    public void Boss_Cleaves_After_Armor_And_Integrity_Gates_And_Rift_Entry_Wins_Run()
    {
        var host = new SimHost(42UL, ruleset: ArenaRuleset.CampaignStadium);
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        var (arena, pIdx) = host.SlotOf(player.Id);

        Assert.Equal(ArenaRuleset.CampaignStadium, arena.Ruleset);
        Assert.Equal(new Vector2(-480f, 0f), arena.World.Attractors[pIdx].Position);

        // Mass-threshold auto-ascension is suppressed in CampaignStadium
        player.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.995 * ScaleTiers.DecadesPerTier;
        player.StabilizationTicks = Singularity.RequiredStabilizationTicks;
        host.Step();
        Assert.Equal(1, player.TierIndex);
        Assert.False(player.AscendPending);

        // Destroy all 3 Bio-Anchors to unlock Heart Sanctum
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (Array.IndexOf(arena.StadiumMap!.AnchorEntityIds, arena.World.Bodies[i].EntityId) >= 0)
                arena.World.Bodies[i].Alive = 0;
        }
        host.Step();
        Assert.Equal(Area1Stage.HeartUnlocked, arena.Stage);

        // Low integrity alone must not cleave an armored campaign Leviathan.
        int bossIdx = -1;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.MitoticLeviathan)
            {
                bossIdx = i;
                break;
            }
        }
        Assert.True(bossIdx >= 0, "Expected live MitoticLeviathan in Heart Sanctum.");
        arena.World.Bodies[bossIdx].MassResistance *= 0.40f;
        host.Step();
        Assert.Equal(BioVisual.MitoticLeviathan, arena.World.Bodies[bossIdx].VisualType);
        arena.World.Bodies[bossIdx].ArmorPlates = 2;
        for (int i = 0; i < 60; i++)
        {
            host.Step();
            Assert.Equal(BioVisual.MitoticLeviathan, arena.World.Bodies[bossIdx].VisualType);
        }
        host.Step();

        int daughterCount = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.MitoticDaughter)
                daughterCount++;
        }
        Assert.Equal(2, daughterCount);

        // Consume all boss/daughter Apex bodies -> Stage transitions to RiftOpen
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].Class == BodyClass.Apex)
                arena.World.Bodies[i].Alive = 0;
        }
        host.Step();
        Assert.Equal(Area1Stage.RiftOpen, arena.Stage);
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);

        // Move player within 45f of East Rift (480, 0) -> Area 1 Cleared, and the run continues in Area 2
        arena.World.Attractors[pIdx].Position = new Vector2(460f, 0f);
        host.Step();
        Assert.Equal(Area1Stage.Cleared, arena.Stage);
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        Assert.Equal(2, player.TierIndex);
    }

    [Fact]
    public void Default_ClassicArena_Leaves_Legacy_Tier1_Invariants_Untouched()
    {
        var arena = new Arena(1, 42UL);
        Assert.Equal(ArenaRuleset.ClassicArena, arena.Ruleset);
        Assert.Null(arena.StadiumMap);

        int bossIdx = -1;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.MitoticLeviathan)
            {
                bossIdx = i;
                break;
            }
        }
        Assert.True(bossIdx >= 0);
        Assert.Equal(Vector2.Zero, arena.World.Bodies[bossIdx].Position);

        var host = new SimHost(42UL);
        Assert.Equal(ArenaRuleset.ClassicArena, host.Ruleset);
    }
}
