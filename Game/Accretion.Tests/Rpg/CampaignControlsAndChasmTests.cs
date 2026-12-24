using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Rpg;

[Collection(AllocationTestCollection.Name)]
public class CampaignControlsAndChasmTests
{
    private static BiomeTopology BuildChasmTestTopology(float chasmHalfWidthX)
    {
        var topo = new BiomeTopology(1, Array.Empty<SpawnEntity>());
        topo.Plateaus[topo.PlateauCount++] = new TerrainPlateau
        {
            Center = Vector2.Zero,
            HalfExtents = new Vector2(chasmHalfWidthX, 240f),
            CornerRadius = 4f,
            RotationRad = 0f,
            Band = ElevationBand.Chasm,
            Height3D = -28f,
        };
        topo.Elevation.Build(
            topo.Plateaus.AsSpan(0, topo.PlateauCount),
            topo.Ramps.AsSpan(0, topo.RampCount),
            topo.Bridges.AsSpan(0, topo.BridgeCount));
        return topo;
    }

    [Fact]
    public void BtnLash_EdgeTriggered_Yanks_Target_Strips_Armor_And_Enforces_27Tick_Cooldown()
    {
        Assert.Equal(4, Defs.SkillSlots);
        Assert.Equal((ushort)128, InputCmd.BtnLash);
        Assert.Equal(27, Singularity.BaseLashCooldownTicks);

        var arena = new Arena(1, 55UL, ruleset: ArenaRuleset.CampaignStadium);
        var player = new Singularity(0, Archetype.SchwarzschildMaw, false, 55UL);
        int pIdx = arena.Join(player, arena.StadiumMap!.PlayerSpawn);

        // Place an armored CrawlingMite directly in the +X aim cone within 165f range
        Vector2 startPlayerPos = arena.World.Attractors[pIdx].Position;
        Vector2 miteStartPos = startPlayerPos + new Vector2(115f, 0f);
        int targetIdx = -1;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.CrawlingMite)
            {
                targetIdx = i;
                break;
            }
        }
        Assert.True(targetIdx >= 0, "Expected a CrawlingMite in CampaignStadium.");
        arena.World.Bodies[targetIdx].Position = miteStartPos;
        arena.World.Bodies[targetIdx].Velocity = Vector2.Zero;
        arena.World.Bodies[targetIdx].MassResistance = 12f;
        arena.World.Bodies[targetIdx].ArmorPlates = 2;

        float distBefore = Vector2.Distance(startPlayerPos, arena.World.Bodies[targetIdx].Position);

        // Hold BtnLash across 10 consecutive ticks -> fires ONLY on tick 0
        arena.Inputs[pIdx] = new InputCmd
        {
            PlayerId = 0,
            Aim = Vector2.UnitX,
            Buttons = InputCmd.BtnLash,
        };

        arena.Step();
        Assert.Equal(27, player.LashCooldownTicks);
        Assert.Equal((byte)1, arena.World.Bodies[targetIdx].ArmorPlates);
        Assert.True(arena.World.ShearLineCount > 0, "Expected Gravitational Lash to record a TidalShearSegment for tether VFX.");

        float distAfter = Vector2.Distance(arena.World.Attractors[pIdx].Position, arena.World.Bodies[targetIdx].Position);
        Assert.True(distAfter < distBefore - 15f, $"Expected target to be yanked closer (before={distBefore:F1}, after={distAfter:F1}).");

        // Holding BtnLash for 9 more ticks must NOT re-fire or strip another armor plate
        for (int t = 1; t < 10; t++)
        {
            arena.Step();
        }
        Assert.Equal(18, player.LashCooldownTicks);
        Assert.Equal((byte)1, arena.World.Bodies[targetIdx].ArmorPlates);
        Assert.Equal(4, Defs.SkillSlots);

        // Release until cooldown reaches 0, then verify rising edge fires again
        arena.Inputs[pIdx].Buttons = 0;
        for (int t = 0; t < 18; t++) arena.Step();
        Assert.Equal(0, player.LashCooldownTicks);

        arena.World.Bodies[targetIdx].Position = arena.World.Attractors[pIdx].Position + new Vector2(100f, 0f);
        arena.Inputs[pIdx].Buttons = InputCmd.BtnLash;
        arena.Step();
        Assert.Equal(27, player.LashCooldownTicks);
        Assert.Equal((byte)0, arena.World.Bodies[targetIdx].ArmorPlates);
    }

    [Fact]
    public void Walking_Into_Chasm_Clamps_At_Edge_While_Blink_Crosses_Narrow_Chasm_And_Clamps_MidChasm()
    {
        // 1. Narrow 110f (11m) chasm spanning X in [-55, +55]
        var arena = new Arena(1, 77UL, ruleset: ArenaRuleset.CampaignStadium);
        var narrowTopo = BuildChasmTestTopology(chasmHalfWidthX: 55f);
        arena.World.LoadTopology(narrowTopo);

        var player = new Singularity(0, Archetype.SchwarzschildMaw, false, 77UL);
        int pIdx = arena.Join(player, new Vector2(-90f, 0f));

        // Normal Move (+X) into the 110f chasm must stop at the launch cliff edge
        arena.Inputs[pIdx] = new InputCmd { PlayerId = 0, Move = Vector2.UnitX, Aim = Vector2.UnitX };
        for (int t = 0; t < 40; t++) arena.Step();

        Vector2 afterWalk = arena.World.Attractors[pIdx].Position;
        narrowTopo.Elevation.GetBand(afterWalk, out CellWalkFlags walkFlags);
        Assert.True((walkFlags & CellWalkFlags.ChasmVoid) == 0, "Walking must not enter ChasmVoid.");
        Assert.True(afterWalk.X < -50f, $"Walking should clamp on the West launch bank, got X={afterWalk.X:F1}");

        // BtnMobility (180f Phase-Shear Blink in CampaignStadium) across the 110f chasm lands on East Walkable bank
        arena.Inputs[pIdx] = new InputCmd { PlayerId = 0, Move = Vector2.Zero, Aim = Vector2.UnitX, Buttons = InputCmd.BtnMobility };
        arena.Step();

        Vector2 afterNarrowBlink = arena.World.Attractors[pIdx].Position;
        narrowTopo.Elevation.GetBand(afterNarrowBlink, out CellWalkFlags narrowBlinkFlags);
        Assert.True((narrowBlinkFlags & CellWalkFlags.Walkable) != 0);
        Assert.True((narrowBlinkFlags & CellWalkFlags.ChasmVoid) == 0);
        Assert.True(afterNarrowBlink.X > 60f, $"Expected 180f Blink to clear 110f chasm onto East bank, got X={afterNarrowBlink.X:F1}");
        Assert.Equal(180 - 1, player.Cooldowns[(int)SkillId.WarpBlink]); // 180t Campaign CD ticked once on cast tick

        // 2. Wide 260f (26m) chasm spanning X in [-130, +130]: 180f Blink aimed into center must clamp safely to launch bank
        var wideTopo = BuildChasmTestTopology(chasmHalfWidthX: 130f);
        arena.World.LoadTopology(wideTopo);
        arena.World.Attractors[pIdx].Position = new Vector2(-170f, 0f);
        arena.World.Attractors[pIdx].Velocity = Vector2.Zero;
        player.Cooldowns[(int)SkillId.WarpBlink] = 0;
        player.PrevButtons = 0;

        // Direct ResolveBlinkEndpoint check
        Vector2 resolvedMid = arena.World.ResolveBlinkEndpoint(new Vector2(-170f, 0f), new Vector2(10f, 0f), player.Stats.HorizonRadius);
        wideTopo.Elevation.GetBand(resolvedMid, out CellWalkFlags resolvedFlags);
        Assert.True((resolvedFlags & CellWalkFlags.ChasmVoid) == 0, "ResolveBlinkEndpoint must never return a ChasmVoid cell.");
        Assert.True((resolvedFlags & CellWalkFlags.Walkable) != 0);
        Assert.True(resolvedMid.X < -125f, $"Mid-chasm Blink should clamp to West launch edge, got X={resolvedMid.X:F1}");

        // Full Arena cast check
        arena.Inputs[pIdx] = new InputCmd { PlayerId = 0, Move = Vector2.Zero, Aim = Vector2.UnitX, Buttons = InputCmd.BtnMobility };
        arena.Step();
        Vector2 afterWideBlink = arena.World.Attractors[pIdx].Position;
        wideTopo.Elevation.GetBand(afterWideBlink, out CellWalkFlags wideBlinkFlags);
        Assert.True((wideBlinkFlags & CellWalkFlags.ChasmVoid) == 0, "Player must never be stranded inside ChasmVoid after Blink.");
        Assert.True((wideBlinkFlags & CellWalkFlags.Walkable) != 0);
        Assert.True(afterWideBlink.X < -125f, $"Wide-chasm Blink must stay on launch bank, got X={afterWideBlink.X:F1}");
    }

    [Fact]
    public void FlagellateSwimmers_Traverse_ChasmVoid_While_CrawlingMites_Stay_On_Walkable_Deck()
    {
        var topo = BuildChasmTestTopology(chasmHalfWidthX: 55f); // X in [-55, +55] is ChasmVoid
        using var world = new GravityWorld(1, 88UL, capacity: 32, workers: 1) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo);
        world.BodyCount = 2;

        // Body 0: FlagellateSwimmer flying East (+X) across ChasmVoid
        world.Bodies[0] = new AttractableBody
        {
            Position = new Vector2(-80f, -20f),
            Velocity = new Vector2(220f, 0f),
            MassResistance = 5f,
            Mass = 3f,
            Anchor = -1,
            EntityId = TierSpawner.MakeId(1, 0),
            VisualType = BioVisual.FlagellateSwimmer,
            Class = BodyClass.Hazard,
            Alive = 1,
        };

        // Body 1: CrawlingMite moving East (+X) toward the same ChasmVoid
        world.Bodies[1] = new AttractableBody
        {
            Position = new Vector2(-80f, 20f),
            Velocity = new Vector2(220f, 0f),
            MassResistance = 5f,
            Mass = 3f,
            Anchor = -1,
            EntityId = TierSpawner.MakeId(1, 1),
            VisualType = BioVisual.CrawlingMite,
            Class = BodyClass.Hazard,
            Alive = 1,
        };

        bool swimmerEnteredChasm = false;
        for (int t = 0; t < 45; t++)
        {
            world.Step();
            topo.Elevation.GetBand(world.Bodies[0].Position, out CellWalkFlags swFlags);
            if ((swFlags & CellWalkFlags.ChasmVoid) != 0) swimmerEnteredChasm = true;

            topo.Elevation.GetBand(world.Bodies[1].Position, out CellWalkFlags miteFlags);
            Assert.True((miteFlags & CellWalkFlags.ChasmVoid) == 0, $"CrawlingMite must never enter ChasmVoid (tick {t}, X={world.Bodies[1].Position.X:F1}).");
        }

        Assert.True(swimmerEnteredChasm, "Expected FlagellateSwimmer to fly over ChasmVoid.");
        Assert.True(world.Bodies[0].Position.X > 55f, $"Expected FlagellateSwimmer to reach East bank across chasm, got X={world.Bodies[0].Position.X:F1}");
        Assert.True(world.Bodies[1].Position.X < -50f, $"Expected CrawlingMite to remain on West bank, got X={world.Bodies[1].Position.X:F1}");
    }

    [Fact]
    public void CampaignStadium_Step_Allocates_Zero_Bytes_Per_Tick()
    {
        var arena = new Arena(1, 99UL, ruleset: ArenaRuleset.CampaignStadium);
        var player = new Singularity(0, Archetype.SchwarzschildMaw, false, 99UL);
        int pIdx = arena.Join(player, arena.StadiumMap!.PlayerSpawn);

        // Warm up 5 ticks with active BtnLash + QuasarJetBeam (and verify Campaign cooldowns & 90t Jet duration)
        arena.Inputs[pIdx] = new InputCmd
        {
            PlayerId = 0,
            Move = new Vector2(0.5f, 0f),
            Aim = Vector2.UnitX,
            Buttons = InputCmd.BtnLash | InputCmd.BtnUltimate,
        };
        arena.Step();
        Assert.Equal(89, player.JetTicks); // 90t Campaign QuasarJetBeam duration ticked once
        Assert.Equal(1199, player.Cooldowns[(int)SkillId.QuasarJetBeam]); // 1200t Campaign CD ticked once

        arena.Inputs[pIdx].Buttons = 0;
        for (int w = 1; w < 5; w++) arena.Step();

        long allocBefore, allocAfter;
        using (AllocationMeasurementRegion.Enter())
        {
            allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < 60; t++)
            {
                arena.Inputs[pIdx].Buttons = (t == 30) ? InputCmd.BtnLash : (ushort)0;
                arena.Step();
            }
            allocAfter = GC.GetAllocatedBytesForCurrentThread();
        }
        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void CampaignStadium_Scopes_Skill_Cooldowns_And_Preserves_ClassicArena_Timings()
    {
        var campaign = new Arena(1, 123UL, ruleset: ArenaRuleset.CampaignStadium);
        var cp = new Singularity(0, Archetype.SchwarzschildMaw, false, 123UL);
        int cIdx = campaign.Join(cp, campaign.StadiumMap!.PlayerSpawn);
        campaign.Inputs[cIdx] = new InputCmd
        {
            PlayerId = 0,
            Aim = Vector2.UnitX,
            Buttons = InputCmd.BtnMobility | InputCmd.BtnPrimary | InputCmd.BtnOffensive | InputCmd.BtnUltimate,
        };
        campaign.Step();

        Assert.Equal(180 - 1, cp.Cooldowns[(int)SkillId.WarpBlink]);
        Assert.Equal(300 - 1, cp.Cooldowns[(int)SkillId.GravitationalSurge]);
        Assert.Equal(360 - 1, cp.Cooldowns[(int)SkillId.AccretionRailSlingshot]);
        Assert.Equal(1200 - 1, cp.Cooldowns[(int)SkillId.QuasarJetBeam]);
        Assert.Equal(90 - 1, cp.JetTicks);

        var classic = new Arena(1, 123UL);
        var lp = new Singularity(0, Archetype.SchwarzschildMaw, false, 123UL);
        int lIdx = classic.Join(lp, Vector2.Zero);
        classic.Inputs[lIdx] = new InputCmd
        {
            PlayerId = 0,
            Aim = Vector2.UnitX,
            Buttons = InputCmd.BtnMobility | InputCmd.BtnPrimary | InputCmd.BtnOffensive | InputCmd.BtnUltimate,
        };
        classic.Step();

        Assert.Equal(180 - 1, lp.Cooldowns[(int)SkillId.WarpBlink]);
        Assert.Equal(360 - 1, lp.Cooldowns[(int)SkillId.GravitationalSurge]);
        Assert.Equal(480 - 1, lp.Cooldowns[(int)SkillId.AccretionRailSlingshot]);
        Assert.Equal(1500 - 1, lp.Cooldowns[(int)SkillId.QuasarJetBeam]);
        Assert.Equal(180 - 1, lp.JetTicks);
    }
}
