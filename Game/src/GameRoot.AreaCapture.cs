using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// CLI-only art review captures: <c>--capture-area N [--no-models] [--capture-out DIR]</c>.
/// Saves wide, crowd, landmark and boss views from fixed positions, prints render cost, then quits.
/// Never runs during normal play.
/// </summary>
public partial class GameRoot
{
    private const int CaptureSettleTicks = 12; // Areas 4-5 kill the staged player after about two seconds.
    private int _captureAreaIndex;

    private static int ParseIntArg(string[] args, string name)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == name && i + 1 < args.Length && int.TryParse(args[i + 1], out int v)) return v;
            if (args[i].StartsWith(name + "=", StringComparison.Ordinal) && int.TryParse(args[i].AsSpan(name.Length + 1), out int e)) return e;
        }
        return 0;
    }

    private static string ParseStringArg(string[] args, string name, string fallback)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) return args[i + 1];
        return fallback;
    }

    private async Task RunAreaCaptureSuiteAsync(int area)
    {
        try
        {
            string[] args = OS.GetCmdlineUserArgs();
            string root = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), ".."));
            string outDir = Path.GetFullPath(Path.Combine(root, ParseStringArg(args, "--capture-out", $".agents/artifacts/area{area}_captures")));
            Directory.CreateDirectory(outDir);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
            await WaitFramesAsync(6);

            bool campaign = area == 2 && Array.IndexOf(args, "--campaign") >= 0; // the campaign draws Area 2 with its own renderer
            string[] shots = { "wide", "crowd", "landmark", "boss" };
            for (int i = 0; i < shots.Length; i++)
            {
                _fsm.SetPhysicsProcess(false);
                if (area == 1) StageArea1Shot(i); else if (campaign) StageCampaignAbyssShot(i); else StageCosmicShot(area, i);
                SetActiveHudVisible(i == 3); // the boss picture also proves the boss name bar
                await WaitFramesAsync(2);
                _fsm.SetPhysicsProcess(true);
                await WaitPhysicsTicksAsync(CaptureSettleTicks);
                _fsm.SetPhysicsProcess(false);
                await WaitFramesAsync(24);
                await CaptureViewportPngAsync(Path.Combine(outDir, $"area{area}_{shots[i]}.png"));
                await ReportRenderCostAsync($"area{area}_{shots[i]}");
            }
            GD.Print($"AREA CAPTURE OK area={area}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError($"AREA CAPTURE FAILED: {ex}");
            GetTree().Quit(1);
        }
    }

    private void StageArea1Shot(int shot)
    {
        StartNewRun(PlayerArchetype, 0, WorldSeed, false, AllowRivalMovement, ArenaRuleset.CampaignStadium);
        var arena = _host.GetArena(ScaleTiers.MinTier);
        var player = _host.Singularities[PlayerId];
        float progress = shot == 3 ? 0.78f : 0.42f;
        player.Log10Mass = ScaleTiers.FloorLog10Mass(1) + progress * ScaleTiers.DecadesPerTier;
        player.RecomputeStats();
        if (shot == 3) BreakAllBioAnchorsAndOpenSanctum(arena);
        NVec2 at = shot switch
        {
            0 => new NVec2(-60f, 20f),
            1 => DensestPoint(arena.World, 60f, 120f),
            2 => new NVec2(168f, -14f),
            _ => new NVec2(358f, 16f),
        };
        _host.Place(PlayerId, 1, at);
        _area1Zoom = shot == 0 ? Area1MaxCamDist / Area1BaseCamDist : 1f;
        _camDistance = Area1BaseCamDist * _area1Zoom;
        _arena.Capture();
    }

    private void StageCampaignAbyssShot(int shot)
    {
        StartCampaignInArea2();
        var player = _host.Singularities[PlayerId];
        var arena = _host.GetArena(2);
        SetArea2Progress(player, shot == 3 ? 0.6f : 0.25f);
        NVec2 at = shot switch
        {
            0 => arena.Abyss!.ArrivalPoint,
            1 => FindFeedingCrowd(arena.World),
            2 => arena.World.AbyssalMap is { VentCount: > 0 } map ? map.Vents[0].Position + new NVec2(-70f, 70f) : NVec2.Zero,
            _ => arena.Abyss!.LairCenter + new NVec2(85f, 70f),
        };
        _host.Place(PlayerId, 2, at);
        _area1Zoom = shot == 0 ? Area1MaxCamDist / Area1BaseCamDist : 1f;
        _camDistance = Area1BaseCamDist * _area1Zoom;
        _arena.Capture();
    }

    private void StageCosmicShot(int area, int shot)
    {
        StartNewRun(PlayerArchetype, 1, WorldSeed, false, false, ArenaRuleset.ClassicArena);
        SetupTierPreview(area, dualDuel: false, spawnPopups: false);
        _hud.ClearNotification();
        var world = _host.GetArena(area).World;
        NVec2 boss = NVec2.Zero;
        for (int i = 0; i < world.BodyCount; i++)
        {
            if (world.Bodies[i].Alive != 0 && world.Bodies[i].Class == BodyClass.Apex)
            {
                boss = world.Bodies[i].Position;
                break;
            }
        }

        NVec2 player, focus;
        float dist;
        switch (shot)
        {
            case 0:
                player = focus = new NVec2(-430f, 330f);
                dist = 980f;
                break;
            case 1:
                player = DensestPoint(world, 90f, 330f);
                focus = player;
                dist = 430f;
                break;
            case 2:
                focus = LandmarkPoint(world);
                player = focus + new NVec2(-95f, 60f);
                dist = 520f;
                break;
            default:
                // Stay outside the boss's own pull so its first phase is what gets photographed.
                player = boss + (boss.LengthSquared() > 1f ? -NVec2.Normalize(boss) : new NVec2(-0.86f, 0.5f)) * 250f;
                focus = boss + (player - boss) * 0.3f;
                dist = 760f;
                break;
        }
        _host.Place(PlayerId, area, player);
        _showcaseCamOverride = true;
        _showcaseFocus = new Vector3(focus.X, world.SampleElevation(focus), focus.Y);
        _showcaseCamDistance = dist;
        _arena.Capture();
    }

    /// <summary>Centre of the fullest neighbourhood at least <paramref name="minFromCentre"/> from the arena centre.</summary>
    private static NVec2 DensestPoint(GravityWorld world, float radius, float minFromCentre)
    {
        int best = -1;
        NVec2 at = NVec2.Zero;
        for (int i = 0; i < world.BodyCount; i += 3)
        {
            ref readonly var a = ref world.Bodies[i];
            if (a.Alive == 0 || a.Position.Length() < minFromCentre || a.Position.Length() > 900f) continue;
            int n = 0;
            for (int j = 0; j < world.BodyCount; j++)
                if (world.Bodies[j].Alive != 0 && NVec2.DistanceSquared(world.Bodies[j].Position, a.Position) < radius * radius) n++;
            if (n > best) { best = n; at = a.Position; }
        }
        return at;
    }

    private static NVec2 LandmarkPoint(GravityWorld world)
    {
        var topo = world.Topology;
        NVec2 best = new(520f, -260f);
        float score = float.MinValue;
        if (topo == null) return best;
        for (int i = 0; i < topo.RampCount; i++)
        {
            ref readonly var r = ref topo.Ramps[i];
            float s = r.HalfWidth + r.HighHeight3D - r.End.Length() * 0.02f;
            if (r.End.Length() > 850f || s <= score) continue;
            score = s;
            best = r.End;
        }
        return best;
    }

    /// <summary>
    /// Triangles in every visible mesh, copies included, for everything the camera can see. Godot's own counter leaves out the
    /// copies when a MultiMesh uses an imported model, so it cannot compare old with new.
    /// </summary>
    private static (long Mesh, long Multi) CountTriangles(Node node)
    {
        long mesh = 0, multi = 0;
        if (node is MultiMeshInstance3D { Multimesh: { Mesh: { } shape } mm } copies && copies.IsVisibleInTree() && InView(copies))
            multi = (long)(mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount) * (shape.GetFaces().Length / 3);
        else if (node is MeshInstance3D { Mesh: { } single } one && one.IsVisibleInTree() && InView(one))
            mesh = single.GetFaces().Length / 3;
        for (int i = 0; i < node.GetChildCount(); i++)
        {
            var (a, b) = CountTriangles(node.GetChild(i));
            mesh += a;
            multi += b;
        }
        return (mesh, multi);
    }

    private static bool InView(VisualInstance3D v)
    {
        var cam = v.GetViewport().GetCamera3D();
        if (cam == null) return true;
        var box = v.GlobalTransform * v.GetAabb();
        foreach (var plane in cam.GetFrustum())
            if (plane.DistanceTo(box.GetSupport(-plane.Normal)) > 0f) return false;
        return true;
    }

    private async Task ReportRenderCostAsync(string label)
    {
        const int frames = 60;
        Rid vp = GetViewport().GetViewportRid();
        double gpu = 0, cpu = 0;
        ulong t0 = Time.GetTicksUsec();
        for (int i = 0; i < frames; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp);
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp);
        }
        double wall = (Time.GetTicksUsec() - t0) / 1000.0 / frames;
        var (mesh, multi) = CountTriangles(GetTree().Root);
        GD.Print($"PERF {label} tris={mesh + multi} " +
                 $"draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} " +
                 $"gpu={gpu / frames:0.00}ms cpu={cpu / frames:0.00}ms frame={wall:0.00}ms");
    }
}
