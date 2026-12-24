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

    private readonly List<Vector2[]> _minimapPolylines = new();
    private Node3D? _root;
    private GravityWorld? _world;
    private MultiMesh? _matter;
    private float[] _buffer = Array.Empty<float>();
    private NumVec2[] _prev = Array.Empty<NumVec2>();
    private uint[] _prevId = Array.Empty<uint>();
    private int _uploaded;
    private ShaderMaterial? _depthMat;
    private ShaderMaterial? _groundMat, _wallMat;
    private MeshInstance3D? _barriers;
    private int _barrierRevision = -1;

    public IReadOnlyList<Vector2[]> MinimapPolylines => _minimapPolylines;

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
        BuildMinimapPolylines(world);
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
        _barriers = null;
        _barrierRevision = -1;
        _uploaded = 0;
        _minimapPolylines.Clear();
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

    public void Sync(float alpha, NumVec2 focus, float pullThreshold)
    {
        if (_world == null || _matter == null) return;
        _depthMat?.SetShaderParameter(ParamFocus, new Vector2(focus.X, focus.Y));
        var vortex = new Vector3(focus.X, 0f, focus.Y) * SimToWorldScale;
        _groundMat?.SetShaderParameter(ParamVortexPos, vortex);
        _wallMat?.SetShaderParameter(ParamVortexPos, vortex);
        SyncBarriers(_world);
        UploadMatter(_world, alpha, focus, pullThreshold);
    }

    private void SyncBarriers(GravityWorld world)
    {
        if (world.Topology is not { } topo) return;
        topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
        if (_barrierRevision == topo.BarrierRevision) return;
        _barrierRevision = topo.BarrierRevision;
        if (_barriers != null && GodotObject.IsInstanceValid(_barriers)) _barriers.Mesh = TerrainMeshBuilder.BuildBarrierMesh(world);
    }

    private void UploadMatter(GravityWorld world, float alpha, NumVec2 focus, float pullThreshold)
    {
        var buf = _buffer;
        int count = 0;
        int n = Math.Min(world.BodyCount, _prev.Length);
        for (int i = 0; i < n; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0) continue;
            NumVec2 p = b.Position;
            if (_prevId[i] == b.EntityId && NumVec2.DistanceSquared(_prev[i], p) < 10000f) p = NumVec2.Lerp(_prev[i], p, alpha);
            if (MathF.Abs(p.X - focus.X) > ViewRadius || MathF.Abs(p.Y - focus.Y) > ViewRadius) continue;

            var look = AbyssalLook.For(b.VisualType);
            float mass = MathF.Max(0.01f, b.Mass);
            float size = b.Class switch
            {
                BodyClass.Apex => 7f * GravityWorld.HazardRadius(mass),
                BodyClass.Hazard => 2.4f * GravityWorld.HazardRadius(mass),
                BodyClass.Tethered => 9f + 3f * MathF.Sqrt(mass),
                _ => 6f + 2.6f * MathF.Sqrt(mass),
            };
            uint hash = b.EntityId * 2654435761u;
            float seed = ((hash >> 16) & 0xFFFFu) * (1f / 65536f);
            float speedSq = b.Velocity.LengthSquared();
            NumVec2 dir = speedSq > 9f ? b.Velocity / MathF.Sqrt(speedSq) : new NumVec2(MathF.Cos(seed * MathF.Tau), MathF.Sin(seed * MathF.Tau));
            // The siphonophore and krill sprites face left.
            if (b.VisualType is AbyssalVisual.SchoolingKrill or AbyssalVisual.StingingSiphonophore) dir = -dir;
            float sx = size * look.Length, sz = size * look.Width;
            float y = MathF.Max(0f, world.SampleElevation(p)) + 4f + size * 0.25f;
            float threat = b.Class is BodyClass.Hazard or BodyClass.Apex ? 1f : b.MassResistance <= pullThreshold ? 0f : 0.5f;

            int o = count++ * Stride;
            buf[o] = dir.X * sx; buf[o + 1] = 0f; buf[o + 2] = -dir.Y * sz; buf[o + 3] = p.X;
            buf[o + 4] = 0f; buf[o + 5] = 1f; buf[o + 6] = 0f; buf[o + 7] = y;
            buf[o + 8] = dir.Y * sx; buf[o + 9] = 0f; buf[o + 10] = dir.X * sz; buf[o + 11] = p.Y;
            buf[o + 12] = look.Tint.R; buf[o + 13] = look.Tint.G; buf[o + 14] = look.Tint.B; buf[o + 15] = look.ShaderCode;
            buf[o + 16] = look.ShaderCode; buf[o + 17] = seed; buf[o + 18] = Math.Clamp(b.Strain * 0.5f, 0f, 1f); buf[o + 19] = threat;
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

    private void BuildMinimapPolylines(GravityWorld world)
    {
        const float e = ScaleTiers.WorldExtent;
        _minimapPolylines.Add(new Vector2[] { new(-e, -e), new(e, -e), new(e, e), new(-e, e), new(-e, -e) });
        for (int w = 0; w < world.WallCount; w++)
        {
            ref readonly var wall = ref world.Walls[w];
            if (wall.Kind == WallKind.SolidBasalt)
                _minimapPolylines.Add(new Vector2[] { new(wall.Start.X, wall.Start.Y), new(wall.End.X, wall.End.Y) });
        }
    }
}
