using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Accretion.Game;

/// <summary>
/// Rendering cost profiler for the Beauty Corner sandbox (launch with <c>-- --bench</c>).
/// Holds the interactive scene idle (no input) and measures frame time and GPU render time with one feature
/// disabled at a time, so each feature's cost is the delta against the baseline. Also reports triangle counts
/// per layer, draw calls and startup build timings.
///
/// Output: <c>.agents/artifacts/beauty_corner/bench/bench_report.md</c>. Test-only code; allocations are fine.
/// </summary>
public partial class BeautyBenchDriver : Node
{
    public BeautyCornerController? Controller { get; set; }

    private const int WarmupFrames = 30;
    private const int MeasureFrames = 150;

    private sealed class Result
    {
        public string Name = "";
        public double FrameMs, FrameP95, GpuMs, CpuRenderMs;
        public long Primitives, DrawCalls, Objects;
    }

    public static bool IsRequested()
    {
        foreach (string a in OS.GetCmdlineUserArgs()) if (a == "--bench") return true;
        foreach (string a in OS.GetCmdlineArgs()) if (a == "--bench") return true;
        return false;
    }

    public override void _Ready() => _ = RunAsync();

    private BeautyCornerController C => Controller!;

    private async Task<Result> Measure(string name)
    {
        Rid vp = GetViewport().GetViewportRid();
        for (int i = 0; i < WarmupFrames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var frame = new List<double>(MeasureFrames);
        var gpuSamples = new List<double>(MeasureFrames);
        var cpuSamples = new List<double>(MeasureFrames);
        long prim = 0, dc = 0, obj = 0;
        for (int i = 0; i < MeasureFrames; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            frame.Add(GetProcessDeltaTime() * 1000.0);
            gpuSamples.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
            cpuSamples.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp));
            prim += (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
            dc += (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            obj += (long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        }
        frame.Sort();
        gpuSamples.Sort(); // median: a single corrupt GPU timestamp sample cannot skew the row
        cpuSamples.Sort();
        double sum = 0; foreach (double d in frame) sum += d;
        var r = new Result
        {
            Name = name,
            FrameMs = sum / frame.Count,
            FrameP95 = frame[(int)(frame.Count * 0.95)],
            GpuMs = gpuSamples[gpuSamples.Count / 2],
            CpuRenderMs = cpuSamples[cpuSamples.Count / 2],
            Primitives = prim / MeasureFrames,
            DrawCalls = dc / MeasureFrames,
            Objects = obj / MeasureFrames,
        };
        GD.Print($"[Bench] {name,-34} frame {r.FrameMs,6:0.00} ms  gpu {r.GpuMs,6:0.00} ms  prims {r.Primitives,8}  draws {r.DrawCalls,5}");
        return r;
    }

    private async Task<Result> WithToggle(string name, Action off, Action on)
    {
        off();
        Result r = await Measure(name);
        on();
        return r;
    }

    private static long CountTriangles(Node root)
    {
        long tris = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            if (n is MeshInstance3D mi && mi.Mesh != null) tris += MeshTriangles(mi.Mesh);
            if (n is MultiMeshInstance3D mmi && mmi.Multimesh?.Mesh != null)
                tris += MeshTriangles(mmi.Multimesh.Mesh) * mmi.Multimesh.InstanceCount;
            foreach (Node c in n.GetChildren()) stack.Push(c);
        }
        return tris;
    }

    private static long MeshTriangles(Mesh m)
    {
        long t = 0;
        for (int s = 0; s < m.GetSurfaceCount(); s++)
        {
            if (m is ArrayMesh am)
            {
                int idx = am.SurfaceGetArrayIndexLen(s);
                t += (idx > 0 ? idx : am.SurfaceGetArrayLen(s)) / 3;
            }
            else
            {
                var arrays = m.SurfaceGetArrays(s);
                var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                t += (indices.Length > 0 ? indices.Length : verts.Length) / 3;
            }
        }
        return t;
    }

    private async Task RunAsync()
    {
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Rid vp = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(vp, true);
        C.PlaytestCursorOverride = GetViewport().GetVisibleRect().Size * 0.5f;
        for (int i = 0; i < 60; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        Node root = C;
        var sun = root.GetNode<DirectionalLight3D>("LightingRig/SunKeyLight");
        var omnis = new[] { root.GetNode<OmniLight3D>("LightingRig/VortexCoreLight"), root.GetNode<OmniLight3D>("LightingRig/CavernRimLight"), root.GetNode<OmniLight3D>("LightingRig/AbyssBackLight") };
        var env = root.GetNode<WorldEnvironment>("WorldEnvironment").Environment;
        var sing = C.Singularity!;
        Node3D lens = sing.GetNode<Node3D>("VortexLensing");
        Node3D halo = sing.GetNode<Node3D>("OuterFilamentHalo");
        Node3D core = sing.GetNode<Node3D>("InnerPlasmaCore");
        Node3D motes = sing.GetNode<Node3D>("VortexMotes");
        Node3D xray = sing.GetNode<Node3D>("OcclusionXray");
        Viewport view = GetViewport();

        var results = new List<Result>();
        C.SetRenderQuality(BeautyCornerController.RenderQuality.High);
        Result high = await Measure("baseline, quality High (original pore normals)");
        results.Add(high);
        C.SetRenderQuality(BeautyCornerController.RenderQuality.Fast);
        Result baseline = await Measure("baseline, quality Fast (analytic pore normals)");
        results.Add(baseline);
        // Feature rows below are measured under Fast; deltas are against the Fast baseline.
        results.Add(await WithToggle("sun shadows off", () => sun.ShadowEnabled = false, () => sun.ShadowEnabled = true));
        results.Add(await WithToggle("3 omni lights off", () => { foreach (var o in omnis) o.Visible = false; }, () => { foreach (var o in omnis) o.Visible = true; }));
        results.Add(await WithToggle("glow off", () => env.GlowEnabled = false, () => env.GlowEnabled = true));
        results.Add(await WithToggle("fog off", () => env.FogEnabled = false, () => env.FogEnabled = true));
        results.Add(await WithToggle("lensing quad hidden", () => lens.Visible = false, () => lens.Visible = true));
        results.Add(await WithToggle("plasma halo+core hidden", () => { halo.Visible = false; core.Visible = false; }, () => { halo.Visible = true; core.Visible = true; }));
        results.Add(await WithToggle("motes hidden", () => motes.Visible = false, () => motes.Visible = true));
        results.Add(await WithToggle("x-ray ring hidden", () => xray.Visible = false, () => xray.Visible = true));
        results.Add(await WithToggle("foreground frame hidden", () => C.ForegroundFrame!.Visible = false, () => C.ForegroundFrame!.Visible = true));
        results.Add(await WithToggle("cavern arena hidden", () => C.CavernArena!.Visible = false, () => C.CavernArena!.Visible = true));
        results.Add(await WithToggle("background abyss hidden", () => C.BackgroundAbyss!.Visible = false, () => C.BackgroundAbyss!.Visible = true));
        results.Add(await WithToggle("microbes + shards hidden", () => C.Microbes!.Visible = false, () => C.Microbes!.Visible = true));
        results.Add(await WithToggle("HUD + combat overlay hidden", () => { C.ArpgHud!.Visible = false; C.CombatFeedback!.SetOverlayVisible(false); }, () => { C.ArpgHud!.Visible = true; C.CombatFeedback!.SetOverlayVisible(true); }));
        results.Add(await WithToggle("3D scale 0.75", () => view.Scaling3DScale = 0.75f, () => view.Scaling3DScale = 1.0f));
        results.Add(await WithToggle("3D scale 0.5", () => view.Scaling3DScale = 0.5f, () => view.Scaling3DScale = 1.0f));

        var tri = new (string, Node)[]
        {
            ("ForegroundFrame", C.ForegroundFrame!), ("CavernArena", C.CavernArena!), ("BackgroundAbyss", C.BackgroundAbyss!),
            ("BeautySingularity", sing), ("MicrobeSystem", C.Microbes!), ("CombatFeedback", C.CombatFeedback!),
        };

        var md = new StringBuilder();
        md.AppendLine("# Beauty Corner — Rendering Bench");
        md.AppendLine();
        md.AppendLine($"- **Generated:** {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        md.AppendLine($"- **Renderer:** `{RenderingServer.GetCurrentRenderingMethod()}` / `{RenderingServer.GetCurrentRenderingDriverName()}` · GPU `{RenderingServer.GetVideoAdapterName()}`");
        md.AppendLine($"- **Window:** {DisplayServer.WindowGetSize()} · vsync off · {WarmupFrames} warm-up + {MeasureFrames} measured frames per row, idle interactive scene");
        md.AppendLine($"- **Startup (`_Ready`):** cavern SDF {C.StartupCavernMs:0} ms · depth stack {C.StartupDepthStackMs:0} ms · look-dev {C.StartupLookDevMs:0} ms · entities {C.StartupEntitiesMs:0} ms · **total {C.StartupTotalMs:0} ms**");
        md.AppendLine();
        md.AppendLine("Feature rows are measured with quality **Fast**; Δ GPU is against the Fast baseline.");
        md.AppendLine();
        md.AppendLine("| Configuration | Frame ms | p95 ms | GPU ms (median) | Δ GPU vs baseline | CPU render ms | Primitives | Draw calls | Objects |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var r in results)
        {
            string delta = ReferenceEquals(r, baseline) ? "—" : $"{r.GpuMs - baseline.GpuMs:+0.00;-0.00}";
            md.AppendLine($"| {r.Name} | {r.FrameMs:0.00} | {r.FrameP95:0.00} | {r.GpuMs:0.00} | {delta} | {r.CpuRenderMs:0.00} | {r.Primitives:N0} | {r.DrawCalls:N0} | {r.Objects:N0} |");
        }
        md.AppendLine();
        md.AppendLine("| Layer | Triangles |");
        md.AppendLine("|---|---|");
        foreach (var (n, node) in tri) md.AppendLine($"| {n} | {CountTriangles(node):N0} |");

        string outDir = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".agents", "artifacts", "beauty_corner", "bench"));
        Directory.CreateDirectory(outDir);
        string renderer = RenderingServer.GetCurrentRenderingMethod();
        string path = Path.Combine(outDir, $"bench_report_{renderer}.md");
        File.WriteAllText(path, md.ToString());
        GD.Print(md.ToString());
        GD.Print($"[Bench] DONE report={path}");
        GetTree().Quit(0);
    }
}
