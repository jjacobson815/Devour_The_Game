using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>How one Area 2 creature is drawn by <c>abyssal_matter.gdshader</c>.</summary>
public readonly struct AbyssalLook
{
    /// <summary>Selects the creature in the shader (it reads the instance alpha).</summary>
    public readonly float ShaderCode;
    public readonly float Length, Width;
    public readonly Color Tint;
    public readonly string Name;

    public AbyssalLook(float shaderCode, float length, float width, Color tint, string name)
    {
        ShaderCode = shaderCode;
        Length = length;
        Width = width;
        Tint = tint;
        Name = name;
    }

    /// <summary>The one place that maps an Area 2 visual id to a look. Ids repeat between areas, so never look one up without its area.</summary>
    public static AbyssalLook For(byte visualType) => visualType switch
    {
        AbyssalVisual.SchoolingKrill => new(0.94f, 1.9f, 0.95f, new Color(0.16f, 0.62f, 0.78f), "KRILL"),
        AbyssalVisual.VentPyrite => new(0.80f, 1.15f, 1.15f, new Color(1.0f, 0.84f, 0.42f), "VENT PYRITE"),
        AbyssalVisual.CoralMembrane => new(0.65f, 1.3f, 1.3f, new Color(0.70f, 0.36f, 0.78f), "CORAL"),
        AbyssalVisual.ArmoredIsopod => new(0.50f, 1.9f, 1.5f, new Color(0.95f, 0.56f, 0.30f), "ARMORED ISOPOD"),
        AbyssalVisual.StingingSiphonophore => new(0.34f, 3.6f, 1.5f, new Color(0.55f, 0.80f, 1.0f), "SIPHONOPHORE"),
        AbyssalVisual.AbyssalBehemoth => new(0.12f, 1.6f, 1.6f, new Color(0.90f, 0.28f, 0.52f), "ABYSSAL BEHEMOTH"),
        AbyssalVisual.ContainmentDrone => new(0.12f, 1.6f, 1.6f, new Color(0.42f, 0.92f, 1.0f), "CONTAINMENT DRONE"),
        _ => new(0.94f, 1.5f, 1.0f, new Color(0.60f, 0.78f, 0.90f), "DRIFTING MATTER"),
    };
}

/// <summary>
/// Draws the campaign's Area 2 at the same 1:10 scale as Area 1's stadium, so the camera, the player and the HUD carry over
/// unchanged. Everything lives under one root that <see cref="Dispose"/> frees.
/// </summary>
public sealed class AbyssalStageRenderer
{
    public const float SimToWorldScale = IsometricStadiumRenderer.SimToWorldScale;
    private const int Stride = 20;
    /// <summary>Half-size of the drawn window around the player, in sim units. Wider than the camera at full zoom-out.</summary>
    private const float ViewRadius = 520f;
    private static readonly StringName ParamFocus = new("focus");
    private static readonly StringName ParamVortexPos = new("vortex_pos");
    private static readonly StringName ParamT = new("t");
    private static readonly StringName ParamPlayerPos = new("player_pos");

    private Node3D? _root;
    private GravityWorld? _world;
    private MultiMesh? _matter;
    private float[] _buffer = Array.Empty<float>();
    private NumVec2[] _prev = Array.Empty<NumVec2>();
    private uint[] _prevId = Array.Empty<uint>();
    private int _uploaded;
    private float _behemothMass = 1f;
    private ShaderMaterial? _depthMat;
    private ShaderMaterial? _groundMat, _wallMat;
    private MeshInstance3D? _barriers;
    private readonly List<ShaderMaterial> _scenery = new();
    private int _barrierRevision = -1;
    private readonly AbyssalWarnings _warnings = new();
    private MeshInstance3D? _crack;
    private Node3D? _terrain;
    private ModelInstancer? _models;
    private BossModelView? _boss;
    private static readonly Color HoleLight = new(0.62f, 0.86f, 1.0f);
    private ShaderMaterial? _crackMat;

    public void Build(Node3D parent, GravityWorld world)
    {
        Dispose();
        _world = world;
        _root = new Node3D { Name = "Area2AbyssalStage", Scale = Vector3.One * SimToWorldScale };
        parent.AddChild(_root);

        _depthMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/abyssal_depth.gdshader"), RenderPriority = -2 };
        _depthMat.SetShaderParameter("glow", 0.10f);
        _depthMat.SetShaderParameter("contour_strength", 0.02f);
        _root.AddChild(new MeshInstance3D
        {
            Name = "AbyssBelow",
            Mesh = new PlaneMesh { Size = new Vector2(8000f, 8000f) },
            Position = new Vector3(0f, -60f, 0f),
            MaterialOverride = _depthMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        if (world.Topology is { } topo)
        {
            topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
            var seabed = GD.Load<Shader>("res://shaders/abyssal_seabed.gdshader");
            _groundMat = new ShaderMaterial { Shader = seabed };
            _wallMat = new ShaderMaterial { Shader = seabed };
            _wallMat.SetShaderParameter("is_wall", true);

            var terrain = TerrainMeshBuilder.Build(world, 2);
            _barriers = terrain.GetNodeOrNull<MeshInstance3D>("TerrainBarriers");
            if (_barriers != null) _barriers.MaterialOverride = _wallMat;
            foreach (string part in new[] { "WalkableSurface", "StratifiedCliffs", "RampsAndBridges" })
                if (terrain.GetNodeOrNull<MeshInstance3D>(part) is { } mesh) mesh.MaterialOverride = _groundMat;
            foreach (string prop in new[] { "HydrothermalSpires", "CalcifiedRibArches", "MushroomCorals" })
                if (terrain.GetNodeOrNull<GeometryInstance3D>(prop) is { } batch) batch.MaterialOverride = _wallMat;
            terrain.AddChild(new MeshInstance3D { Name = "BasinFloor", Mesh = BuildBasinMesh(topo.Elevation), MaterialOverride = _groundMat });
            _barrierRevision = topo.BarrierRevision;
            _root.AddChild(terrain);
            _terrain = terrain;
            TerrainMeshBuilder.FindScenery(terrain, _scenery);
        }

        int capacity = Math.Max(1, world.Bodies.Length);
        _buffer = new float[capacity * Stride];
        _prev = new NumVec2[capacity];
        _prevId = new uint[capacity];
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/abyssal_matter.gdshader"), RenderPriority = -1 };
        _matter = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = Vector2.One },
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
        };
        _root.AddChild(new MultiMeshInstance3D
        {
            Name = "AbyssalLife",
            Multimesh = _matter,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 500f, 4800f)),
        });
        _models = new ModelInstancer { Name = "AbyssalModels" };
        _root.AddChild(_models);
        _models.Bind(world, 2, 190f * SimToWorldScale);
        if (BossModelView.Has(2, AbyssalVisual.AbyssalBehemoth) && BossModelView.Has(2, AbyssalVisual.ContainmentDrone))
        {
            BossModelView.Preload(2);
            _boss = new BossModelView { Name = "AbyssalBossModel", AfterWarnings = true, Reach = 260f * SimToWorldScale, Visible = false };
            _root.AddChild(_boss);
        }
        _warnings.Build(_root);
        if (world.AbyssalMap is { } map)
        {
            var landmarks = new AbyssalLandmarks { Name = "AbyssalLandmarks" };
            landmarks.Build(map, world);
            _root.AddChild(landmarks);
        }
        BuildCrack();
        Capture();
    }

    public void Dispose()
    {
        if (_root != null && GodotObject.IsInstanceValid(_root))
        {
            _root.GetParent()?.RemoveChild(_root);
            _root.QueueFree();
        }
        _root = null;
        _world = null;
        _matter = null;
        _depthMat = null;
        _groundMat = null;
        _wallMat = null;
        _scenery.Clear();
        _barriers = null;
        _crack = null;
        _crackMat = null;
        _terrain = null;
        _models = null;
        _boss = null;
        _barrierRevision = -1;
        _uploaded = 0;
    }

    /// <summary>Call immediately before each simulation tick.</summary>
    public void Capture()
    {
        if (_world == null) return;
        int n = Math.Min(_world.BodyCount, _prev.Length);
        for (int i = 0; i < n; i++)
        {
            _prev[i] = _world.Bodies[i].Position;
            _prevId[i] = _world.Bodies[i].EntityId;
        }
    }

    public void Sync(float alpha, NumVec2 focus, float pullThreshold, float playerHorizon)
    {
        if (_world == null || _matter == null) return;
        _depthMat?.SetShaderParameter(ParamFocus, new Vector2(focus.X, focus.Y));
        var vortex = new Vector3(focus.X, MathF.Max(0f, _world.SampleElevation(focus)), focus.Y) * SimToWorldScale;
        _groundMat?.SetShaderParameter(ParamVortexPos, vortex);
        _wallMat?.SetShaderParameter(ParamVortexPos, vortex);
        SyncBarriers(_world);
        var player = new Vector4(vortex.X, vortex.Y, vortex.Z, 1f);
        for (int i = 0; i < _scenery.Count; i++) _scenery[i].SetShaderParameter(ParamPlayerPos, player);
        _warnings.Sync(_world, focus, playerHorizon);
        SyncCrack(_world);
        _models?.Begin(vortex + Vector3.Up * 0.8f, HoleLight);
        UploadMatter(_world, alpha, focus, pullThreshold);
        _models?.End();
        SyncBoss(_world, alpha, vortex + Vector3.Up * 0.8f);
    }

    /// <summary>
    /// Draws the Behemoth, then the machine that bursts out of it. Pose only: the timing comes from the campaign's own
    /// state, so the body draws in while the pulse charges, swells as it fires, and spins up while the drone pulls.
    /// </summary>
    private void SyncBoss(GravityWorld world, float alpha, Vector3 hole)
    {
        if (_boss == null) return;
        ref readonly var b = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
        bool shown = AbyssalCampaign.BossSlot(world) >= 0;
        _boss.Visible = shown;
        if (!shown) return;
        var campaign = world.Campaign!;
        bool machine = campaign.DroneAgeTicks >= AbyssalLandmarks.DroneRevealTicks;
        byte mode = 0;
        if (campaign.DroneAgeTicks < 0)
        {
            int phase = (int)(world.Tick % Area2Tuning.PulsePeriodTicks);
            if (Area2Tuning.PulsePeriodTicks - phase <= AbyssalWarnings.PulseWarningTicks) mode = 1;
            else if (phase < 26 && world.Tick >= Area2Tuning.PulsePeriodTicks) mode = 2;
        }
        _boss.Spin = machine && GravityWorld.DronePullActive(campaign) ? 3.5f : 1f;
        float mass = machine ? b.Mass : _behemothMass;
        NumVec2 p = b.Position;
        if (_prevId[AbyssalCampaign.BossBodyIndex] == b.EntityId && NumVec2.DistanceSquared(_prev[AbyssalCampaign.BossBodyIndex], p) < 10000f)
            p = NumVec2.Lerp(_prev[AbyssalCampaign.BossBodyIndex], p, alpha);
        float dt = MathF.Min((float)_boss.GetProcessDeltaTime(), 0.05f);
        _boss.Refresh(2, machine ? AbyssalVisual.ContainmentDrone : AbyssalVisual.AbyssalBehemoth,
            new Vector3(p.X, MathF.Max(0f, world.SampleElevation(p)) + 3f, p.Y), new Vector2(b.Velocity.X, b.Velocity.Y),
            BossDiameter(mass, machine),
            machine || campaign.DroneAgeTicks < 0 ? 1f - campaign.BossIntegrity : 1f, mode, campaign.BossIntegrity, hole, dt);
    }

    /// <summary>Models against the sprites they replace: a shoal needs more room than one krill did.</summary>
    private static float ModelLength(byte visual) => visual switch
    {
        AbyssalVisual.SchoolingKrill => 1.35f,
        AbyssalVisual.CoralMembrane => 1.6f,
        AbyssalVisual.AbyssalBehemoth => 1.5f,
        _ => 1.1f,
    };

    private static float BodySize(BodyClass kind, float mass) => kind switch
    {
        BodyClass.Apex => 7f * GravityWorld.HazardRadius(mass),
        BodyClass.Hazard => 2.4f * GravityWorld.HazardRadius(mass),
        BodyClass.Tethered => 9f + 3f * MathF.Sqrt(mass),
        _ => 6f + 2.6f * MathF.Sqrt(mass),
    };

    private static float BossDiameter(float mass, bool machine) => MathF.Max(machine ? 92f : 0f, 11.2f * GravityWorld.HazardRadius(MathF.Max(0.01f, mass)));

    /// <summary>How long a creature is on the map as drawn, in simulation units. Much longer than what it collides with.</summary>
    public static float DrawnLength(in AttractableBody b) => b.Class == BodyClass.Apex
        ? BossDiameter(b.Mass, b.VisualType == AbyssalVisual.ContainmentDrone)
        : BodySize(b.Class, b.Mass) * AbyssalLook.For(b.VisualType).Length * ModelLength(b.VisualType);

    private void SyncBarriers(GravityWorld world)
    {
        if (world.Topology is not { } topo) return;
        topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
        if (_barrierRevision == topo.BarrierRevision) return;
        _barrierRevision = topo.BarrierRevision;
        if (_barriers != null && GodotObject.IsInstanceValid(_barriers)) _barriers.Mesh = TerrainMeshBuilder.BuildBarrierMesh(world);
        if (_terrain == null) return;
        TerrainMeshBuilder.RebuildWallModules(_terrain, world, 2);
        _scenery.Clear();
        TerrainMeshBuilder.FindScenery(_terrain, _scenery);
    }


    private void UploadMatter(GravityWorld world, float alpha, NumVec2 focus, float pullThreshold)
    {
        var buf = _buffer;
        int count = 0;
        int n = Math.Min(world.BodyCount, _prev.Length);
        int bossSlot = AbyssalCampaign.BossSlot(world);
        for (int i = 0; i < n; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0) continue;
            byte visual = b.VisualType;
            float mass = MathF.Max(0.01f, b.Mass);
            if (visual == AbyssalVisual.ContainmentDrone)
            {
                // The machine is a model. Until it shows, the husk it is climbing out of stays on screen.
                if (world.Campaign is not { } breaking || breaking.DroneAgeTicks >= AbyssalLandmarks.DroneRevealTicks) continue;
                visual = AbyssalVisual.AbyssalBehemoth;
                mass = _behemothMass;
            }
            else if (i == bossSlot) _behemothMass = mass;
            if (_boss != null && i == bossSlot) continue;
            NumVec2 p = b.Position;
            if (_prevId[i] == b.EntityId && NumVec2.DistanceSquared(_prev[i], p) < 10000f) p = NumVec2.Lerp(_prev[i], p, alpha);
            if (MathF.Abs(p.X - focus.X) > ViewRadius || MathF.Abs(p.Y - focus.Y) > ViewRadius) continue;

            var look = AbyssalLook.For(visual);
            float size = BodySize(b.Class, mass);
            uint hash = b.EntityId * 2654435761u;
            float seed = ((hash >> 16) & 0xFFFFu) * (1f / 65536f);
            float speedSq = b.Velocity.LengthSquared();
            NumVec2 dir = speedSq > 9f ? b.Velocity / MathF.Sqrt(speedSq) : new NumVec2(MathF.Cos(seed * MathF.Tau), MathF.Sin(seed * MathF.Tau));
            if (_models != null && _models.Has(visual))
            {
                float above = MathF.Max(0f, world.SampleElevation(p)) + (visual == AbyssalVisual.CoralMembrane ? 0f : 4f + size * 0.25f);
                int cue = b.Class is BodyClass.Hazard or BodyClass.Apex ? 3 : b.MassResistance <= pullThreshold ? 1 : 2;
                // The Behemoth's loose limbs point away from it.
                Vector2 travel = visual == AbyssalVisual.AbyssalBehemoth && world.Campaign is { } lair
                    ? new Vector2(p.X - lair.LairCenter.X, p.Y - lair.LairCenter.Y) : new Vector2(b.Velocity.X, b.Velocity.Y);
                _models.Add(visual, hash, new Vector3(p.X, above, p.Y), Vector3.Up, travel, size * look.Length / _models.ScaleOf(visual) * ModelLength(visual), seed, Math.Clamp(b.Strain * 0.5f, 0f, 1f), 1f, 1f, cue);
                continue;
            }
            // The siphonophore and krill sprites face left.
            if (visual is AbyssalVisual.SchoolingKrill or AbyssalVisual.StingingSiphonophore) dir = -dir;
            float sx = size * look.Length, sz = size * look.Width;
            float y = MathF.Max(0f, world.SampleElevation(p)) + 4f + size * 0.25f;
            float threat = b.Class is BodyClass.Hazard or BodyClass.Apex ? 1f : b.MassResistance <= pullThreshold ? 0f : 0.5f;

            int o = count++ * Stride;
            buf[o] = dir.X * sx; buf[o + 1] = 0f; buf[o + 2] = -dir.Y * sz; buf[o + 3] = p.X;
            buf[o + 4] = 0f; buf[o + 5] = 1f; buf[o + 6] = 0f; buf[o + 7] = y;
            buf[o + 8] = dir.Y * sx; buf[o + 9] = 0f; buf[o + 10] = dir.X * sz; buf[o + 11] = p.Y;
            buf[o + 12] = look.Tint.R; buf[o + 13] = look.Tint.G; buf[o + 14] = look.Tint.B; buf[o + 15] = look.ShaderCode;
            buf[o + 16] = look.ShaderCode; buf[o + 17] = seed; buf[o + 18] = i == AbyssalCampaign.BossBodyIndex && world.Campaign != null ? (world.Campaign.DroneAgeTicks >= 0 ? 1f : 1f - world.Campaign.BossIntegrity) : Math.Clamp(b.Strain * 0.5f, 0f, 1f); buf[o + 19] = threat;
        }
        if (count < _uploaded) Array.Clear(buf, count * Stride, (_uploaded - count) * Stride);
        _uploaded = count;
        _matter!.VisibleInstanceCount = count;
        RenderingServer.MultimeshSetBuffer(_matter.GetRid(), buf);
    }

    /// <summary>The lowest walkable ground. The shared terrain builder leaves it out, because Classic shows its backdrop there.</summary>
    private static ArrayMesh BuildBasinMesh(ElevationGrid grid)
    {
        const float cs = ElevationGrid.CellSize, e = ElevationGrid.Extent;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int cy = 0; cy < ElevationGrid.Dim; cy++)
        {
            for (int cx = 0; cx < ElevationGrid.Dim; cx++)
            {
                if (!IsBasin(grid, cy * ElevationGrid.Dim + cx)) continue;
                int start = cx;
                while (cx + 1 < ElevationGrid.Dim && IsBasin(grid, cy * ElevationGrid.Dim + cx + 1)) cx++;
                float x0 = -e + start * cs, x1 = -e + (cx + 1) * cs, z0 = -e + cy * cs, z1 = z0 + cs;
                Vertex(x0, z0); Vertex(x1, z0); Vertex(x1, z1);
                Vertex(x0, z0); Vertex(x1, z1); Vertex(x0, z1);
            }
        }
        return st.Commit();

        void Vertex(float x, float z)
        {
            st.SetColor(new Color(0f, 0f, 0f, 1f));
            st.SetNormal(Vector3.Up);
            st.AddVertex(new Vector3(x, 0f, z));
        }
    }

    private static bool IsBasin(ElevationGrid grid, int cell) =>
        grid.BandField[cell] == ElevationBand.LowerBasin && (grid.FlagsField[cell] & CellWalkFlags.ChasmVoid) == 0;

    private const string CrackShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_test_disabled, blend_add;
uniform float t = 0.0; // 0..1 over the whole break
void vertex() {
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz),0,0,0), vec4(0,length(MODEL_MATRIX[1].xyz),0,0), vec4(0,0,1,0), vec4(0,0,0,1));
}
void fragment() {
    vec2 p = (UV - 0.5) * 2.0;
    float open = smoothstep(0.0, 0.45, t);
    float fade = 1.0 - smoothstep(0.55, 1.0, t);
    float saw = abs(fract(p.y * 3.1) - 0.5) + 0.6 * abs(fract(p.y * 7.7 + 0.3) - 0.5);
    float jag = (saw - 0.4) * 0.13 + p.y * 0.10;
    float w = mix(0.004, 0.026, open * open) * (1.0 - abs(p.y) * 0.9);
    float reach = smoothstep(open * 0.95 + 0.05, open * 0.75, abs(p.y));
    float line = smoothstep(w * 2.2 + 0.006, w * 0.5, abs(p.x + jag)) * reach;
    float halo = exp(-abs(p.x + jag) * 13.0) * reach * 0.30 * open;
    float a = atan(p.y, p.x);
    float rays = pow(max(0.0, sin(a * 9.0 + 0.6) * sin(a * 5.0 + 2.1)), 3.0) * smoothstep(1.0, 0.1, length(p)) * smoothstep(0.35, 0.6, t);
    float ring = smoothstep(0.09, 0.0, abs(length(p) - smoothstep(0.42, 1.0, t))) * step(0.42, t);
    ALBEDO = (vec3(0.75, 0.97, 1.0) * line * 2.4 + vec3(0.25, 0.80, 1.0) * (halo + rays * 1.3 + ring * 0.9)) * fade;
    ALPHA = clamp(line + halo + rays + ring, 0.0, 1.0) * fade * smoothstep(1.0, 0.9, length(p));
}
";

    /// <summary>Ticks the light takes to split the Behemoth and fade once the machine is out.</summary>
    private const int CrackTicks = 78;

    private void BuildCrack()
    {
        _crackMat = new ShaderMaterial { Shader = new Shader { Code = CrackShader }, RenderPriority = 6 };
        _crack = new MeshInstance3D
        {
            Name = "BehemothCrack",
            Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = _crackMat,
            Scale = Vector3.One * 230f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _root!.AddChild(_crack);
    }

    private void SyncCrack(GravityWorld world)
    {
        if (_crack == null || world.Campaign is not { } campaign) return;
        bool on = campaign.DroneAgeTicks >= 0 && campaign.DroneAgeTicks < CrackTicks;
        _crack.Visible = on;
        if (!on) return;
        var p = world.Bodies[AbyssalCampaign.BossBodyIndex].Position;
        _crack.Position = new Vector3(p.X, MathF.Max(0f, world.SampleElevation(p)) + 14f, p.Y);
        _crackMat!.SetShaderParameter(ParamT, campaign.DroneAgeTicks / (float)CrackTicks);
    }
}
