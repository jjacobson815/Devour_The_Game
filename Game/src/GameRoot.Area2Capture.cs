using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>Command-line picture suites for the crossing and Area 2. Nothing here runs in normal play.</summary>
public partial class GameRoot
{

    /// <summary>Handles <c>--start-area 2</c>, <c>--capture-crossing</c> and <c>--capture-area2</c>. Returns true if one of them took over.</summary>
    private bool TryRunArea2CommandLine(string[] args)
    {
        bool crossing = System.Array.IndexOf(args, "--capture-crossing") >= 0;
        bool area2 = System.Array.IndexOf(args, "--capture-area2") >= 0;
        int at = System.Array.IndexOf(args, "--start-area");
        bool start = (at >= 0 && at + 1 < args.Length && args[at + 1] == "2") || System.Array.IndexOf(args, "--start-area=2") >= 0;
        if (!crossing && !area2 && !start) return false;

        if (!crossing) StartCampaignInArea2();
        _fsm.TransitionTo<States.InRunState>();
        if (crossing) _ = RunCaptureAsync(CaptureCrossingAsync);
        else if (area2) _ = RunCaptureAsync(CaptureArea2Async);
        return true;
    }

    /// <summary>Begins a campaign run at the Area 2 arrival point with the build a player usually brings through the rift.</summary>
    private void StartCampaignInArea2()
    {
        StartNewRun(PlayerArchetype, 0, WorldSeed, false, AllowRivalMovement, ArenaRuleset.CampaignStadium);
        var player = _host.Singularities[PlayerId];
        GiveTypicalArea1Build(player);
        var arena = _host.GetArena(2);
        player.TierIndex = 2;
        player.Log10Mass = ScaleTiers.FloorLog10Mass(2);
        player.RecomputeStats();
        _host.Place(PlayerId, 2, arena.Abyss!.ArrivalPoint);
        _arena.SwitchToPlayerArea();
        _area1Hud.Bind(_host, PlayerId, _cam, _arena.MinimapPolylines);
    }

    /// <summary>Level 5 with every core socket filled: the middle of what 200 simulated Area 1 clears brought through the rift.</summary>
    private static void GiveTypicalArea1Build(Singularity s)
    {
        for (int level = s.Level; level < 5; level++)
        {
            s.DarkEssence = System.Math.Max(s.DarkEssence, Defs.EssenceForLevel(s.Level + 1));
            s.AddEssence(0);
            if (s.DraftOpen) s.PickDraft(0);
        }
        s.SocketCore(3);
        s.SocketCore(1);
        s.SocketCore(5);
        s.RecomputeMods();
    }

    private async Task RunCaptureAsync(System.Func<string, Task> suite)
    {
        try
        {
            string outDir = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".agents", "artifacts", "area2_captures"));
            Directory.CreateDirectory(outDir);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            await WaitFramesAsync(10);
            await suite(outDir);
            GetTree().Quit(0);
        }
        catch (System.Exception ex)
        {
            GD.PushError($"AREA 2 CAPTURE FAILED: {ex}");
            GetTree().Quit(1);
        }
    }

    private async Task CaptureCrossingAsync(string outDir)
    {
        var player = _host.Singularities[PlayerId];
        var arena = _host.GetArena(1);
        GiveTypicalArea1Build(player);
        BreakAllBioAnchorsAndOpenSanctum(arena);
        for (int i = 0; i < arena.World.BodyCount; i++)
            if (arena.World.Bodies[i].Class == BodyClass.Apex) arena.World.Bodies[i].Alive = 0;
        _host.Place(PlayerId, 1, new NumVec2(415f, 24f));
        _arena.Capture();
        await WaitPhysicsTicksAsync(20);
        await WaitFramesAsync(20);
        await CaptureViewportPngAsync(Path.Combine(outDir, "crossing_00_rift_open.png"));
        _host.Place(PlayerId, 1, new NumVec2(446f, 18f));
        for (int guard = 0; !IsCrossing; guard++)
        {
            if (guard > 60) throw new System.InvalidOperationException("The crossing never started.");
            await WaitFramesAsync(1);
        }
        float[] marks = { 0.35f, 0.75f, 1.0f, 1.2f, 1.42f, 1.8f, 2.1f, 2.4f };
        for (int m = 0; m < marks.Length; m++)
        {
            while (IsCrossing && _crossing.Elapsed < marks[m]) await WaitFramesAsync(1);
            await CaptureViewportPngAsync(Path.Combine(outDir, $"crossing_{m + 1:00}.png"));
        }
        while (IsCrossing) await WaitFramesAsync(1);
        await WaitFramesAsync(2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "crossing_09_first_control.png"));
        await WaitFramesAsync(180);
        await CaptureViewportPngAsync(Path.Combine(outDir, "crossing_10_three_seconds_later.png"));
        GD.Print($"[Area2Capture] CROSSING OK tier={player.TierIndex} level={player.Level} mutations={player.MutationCount} pos={_host.SlotOf(PlayerId).Item1.World.Attractors[0].Position}");
    }

    private async Task CaptureArea2Async(string outDir)
    {
        var player = _host.Singularities[PlayerId];
        var arena = _host.GetArena(2);
        var world = arena.World;
        var abyss = arena.Abyss!;
        await WaitFramesAsync(20);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_1_arrival.png"));

        SetArea2Progress(player, 0.25f);
        _host.Place(PlayerId, 2, FindFeedingCrowd(world));
        _arena.Capture();
        await WaitPhysicsTicksAsync(50);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_2_feeding.png"));

        for (int i = 0; i < world.BodyCount; i++)
        {
            var b = world.Bodies[i];
            if (b.Alive == 0 || b.VisualType != AbyssalVisual.StingingSiphonophore) continue;
            bool nearVent = false;
            for (int z = 0; z < world.ZoneCount; z++) nearVent |= world.Zones[z].Kind == HazardZoneKind.LinearCurrent && NumVec2.Distance(world.Zones[z].Center, b.Position) < 170f;
            if (!nearVent) continue;
            _host.Place(PlayerId, 2, b.Position + new NumVec2(75f, 30f));
            _arena.Capture();
            await WaitPhysicsTicksAsync(6);
            await CaptureViewportPngAsync(Path.Combine(outDir, "area2_2_hazards.png"));
            break;
        }

        SetArea2Progress(player, 0.6f);
        _host.Place(PlayerId, 2, abyss.LairCenter + new NumVec2(105f, 45f));
        _arena.Capture();
        // Late in the warning, just before the pulse lands.
        while (world.Tick % Area2Tuning.PulsePeriodTicks != Area2Tuning.PulsePeriodTicks - 14) await WaitPhysicsTicksAsync(1);
        _host.Place(PlayerId, 2, abyss.LairCenter + new NumVec2(105f, 45f));
        _arena.Capture();
        await WaitFramesAsync(2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_3_behemoth.png"));

        abyss.BossIntegrity = 0f;
        while (abyss.DroneAgeTicks < 26) await WaitFramesAsync(1);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_4_change.png"));
        while (abyss.DroneAgeTicks < Area2Tuning.DroneIntroTicks + 26) await WaitFramesAsync(1);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_5_drone_intro.png"));
        while (abyss.DroneAgeTicks < Area2Tuning.DroneIntroTicks + 145) await WaitFramesAsync(1);
        _host.Place(PlayerId, 2, world.Bodies[AbyssalCampaign.BossBodyIndex].Position + new NumVec2(105f, 45f));
        _arena.Capture();
        await WaitPhysicsTicksAsync(6);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area2_6_drone.png"));
        GD.Print($"[Area2Capture] AREA2 OK stage={arena.AbyssStage}");
    }

    private static void SetArea2Progress(Singularity s, float progress)
    {
        s.Log10Mass = ScaleTiers.FloorLog10Mass(2) + progress * ScaleTiers.DecadesPerTier;
        s.RecomputeStats();
    }

    private static NumVec2 FindFeedingCrowd(GravityWorld world)
    {
        NumVec2 best = NumVec2.Zero;
        int bestCount = -1;
        for (int i = 1; i < world.BodyCount; i += 7)
        {
            ref readonly var c = ref world.Bodies[i];
            if (c.Alive == 0 || c.Class != BodyClass.Sub || c.Position.Length() < 450f) continue;
            int count = 0;
            for (int j = 1; j < world.BodyCount; j++)
                if (world.Bodies[j].Alive != 0 && NumVec2.DistanceSquared(world.Bodies[j].Position, c.Position) < 130f * 130f) count++;
            if (count <= bestCount) continue;
            bestCount = count;
            best = c.Position;
        }
        return best;
    }
}
