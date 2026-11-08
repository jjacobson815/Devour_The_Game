using Godot;
using Accretion.Core.Physics;

namespace Accretion.Game;

/// <summary>
/// Single-call GPU bridge: packs every AttractableBody of one tier into a contiguous float[] and pushes it with
/// RenderingServer.MultimeshSetBuffer once per frame. Performs visual transform interpolation between 60 Hz ticks.
/// Layout per instance (16 floats): 3x4 row-major transform (12) + RGBA color (4).
/// </summary>
public partial class MultiMeshBridge : Node3D
{
    private const int Stride = 16;
    private MultiMeshInstance3D _mmi = null!;
    private MultiMesh _mm = null!;
    private float[] _buf = System.Array.Empty<float>();
    private System.Numerics.Vector2[] _prev = System.Array.Empty<System.Numerics.Vector2>();
    private GravityWorld? _world;
    private int _capacity;
    private Color _tint = Colors.White;
    private int _uploadedCount;
    public GravityWorld? World => _world;

    private static readonly Color[] ClassColors =
    {
        new(0.55f, 0.95f, 1.0f),   // Sub
        new(1.0f, 0.75f, 0.35f),   // Tethered
        new(1.0f, 0.2f, 0.25f),    // Hazard
        new(1.0f, 0.2f, 0.95f),    // Apex
        new(1.0f, 1.0f, 1.0f),     // Debris
    };

    public void Bind(GravityWorld world, Color tint)
    {
        _world = world; _tint = tint;
        _capacity = world.Bodies.Length;
        _buf = new float[_capacity * Stride];
        _prev = new System.Numerics.Vector2[_capacity];

        var mesh = new PlaneMesh { Size = new Vector2(1, 1) };
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/matter_disc.gdshader"), RenderPriority = -1 };
        mesh.Material = mat;
        _mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = _capacity,
            VisibleInstanceCount = 0,
        };
        _mmi = new MultiMeshInstance3D
        {
            Multimesh = _mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-1200f, -200f, -1200f), new Vector3(2400f, 400f, 2400f))
        };
        AddChild(_mmi);
        Capture();
    }

    /// <summary>Call immediately BEFORE each simulation tick to remember the previous positions.</summary>
    public void Capture()
    {
        if (_world == null) return;
        var b = _world.Bodies;
        for (int i = 0; i < _world.BodyCount; i++) _prev[i] = b[i].Position;
    }

    /// <summary>Interpolates between the captured and current state and uploads in one call.</summary>
    public void Upload(float alpha)
    {
        if (_world == null) return;
        var bodies = _world.Bodies;
        int n = _world.BodyCount;
        var buf = _buf;
        for (int i = 0; i < n; i++)
        {
            ref var b = ref bodies[i];
            int o = i * Stride;
            if (b.Alive == 0)
            {
                // Zero-scale basis hides consumed matter without touching instance counts.
                buf[o] = buf[o + 1] = buf[o + 2] = buf[o + 3] = 0f;
                buf[o + 4] = buf[o + 5] = buf[o + 6] = buf[o + 7] = 0f;
                buf[o + 8] = buf[o + 9] = buf[o + 10] = buf[o + 11] = 0f;
                continue;
            }
            var p0 = _prev[i];
            var p1 = b.Position;
            float jump = (p1 - p0).LengthSquared();
            float ax = jump > 10000f ? 1f : alpha;
            float x = p0.X + (p1.X - p0.X) * ax;
            float z = p0.Y + (p1.Y - p0.Y) * ax;
            float s = b.Class switch
            {
                BodyClass.Apex => 2f * GravityWorld.HazardRadius(b.Mass) * 1.5f,
                BodyClass.Hazard => 2f * GravityWorld.HazardRadius(b.Mass),
                _ => 3.6f + 2.2f * Mathf.Sqrt(b.Mass),
            };
            buf[o + 0] = s; buf[o + 1] = 0f; buf[o + 2] = 0f; buf[o + 3] = x;
            buf[o + 4] = 0f; buf[o + 5] = 1f; buf[o + 6] = 0f; buf[o + 7] = 0f;
            buf[o + 8] = 0f; buf[o + 9] = 0f; buf[o + 10] = s; buf[o + 11] = z;
            var c = ClassColors[(int)b.Class];
            buf[o + 12] = c.R * 0.5f + _tint.R * 0.5f; buf[o + 13] = c.G * 0.5f + _tint.G * 0.5f;
            buf[o + 14] = c.B * 0.5f + _tint.B * 0.5f; buf[o + 15] = 1f;
        }
        for (int i = n; i < _uploadedCount; i++) System.Array.Clear(buf, i * Stride, 12);
        _uploadedCount = n;
        _mm.VisibleInstanceCount = n;
        RenderingServer.MultimeshSetBuffer(_mm.GetRid(), buf);
    }
}

