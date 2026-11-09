using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;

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

    private static readonly Color EdibleColor = new(0.25f, 1.0f, 0.6f);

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
        string shaderPath = world.TierIndex == 2 ? "res://shaders/abyssal_matter.gdshader" : "res://shaders/matter_disc.gdshader";
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath), RenderPriority = 3 };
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
            CustomAabb = new Aabb(new Vector3(-2400f, -200f, -2400f), new Vector3(4800f, 400f, 4800f))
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
    public void Upload(float alpha, float playerPullThreshold = 0f)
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
            Color c;
            float alphaCode;
            if (_world.TierIndex == 1)
            {
                bool canEat = playerPullThreshold >= b.MassResistance;
                switch (b.VisualType)
                {
                    case BioVisual.NutrientVesicle:
                        s = 7.5f + 3.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = new Color(0.15f, 0.92f, 0.78f);
                        alphaCode = 0.95f;
                        break;
                    case BioVisual.LipidMembrane:
                        s = 13.0f;
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = new Color(0.18f, 0.82f, 0.65f);
                        alphaCode = 0.80f;
                        break;
                    case BioVisual.Mitochondrion:
                        s = 16.0f + 3.0f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s * 1.65f;
                        buf[o + 10] = s * 0.95f;
                        c = new Color(1.0f, 0.68f, 0.15f);
                        alphaCode = 0.65f;
                        break;
                    case BioVisual.Lysosome:
                        s = 22.0f + 2.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = canEat ? EdibleColor : new Color(0.85f, 0.95f, 0.15f);
                        alphaCode = canEat ? 0.50f : 0.35f;
                        break;
                    case BioVisual.ViralCapsid:
                        s = 20.0f + 2.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = canEat ? EdibleColor : new Color(1.0f, 0.15f, 0.35f);
                        alphaCode = canEat ? 0.50f : 0.18f;
                        break;
                    case BioVisual.MitoticLeviathan:
                    case BioVisual.MitoticDaughter:
                        s = 3.0f * GravityWorld.HazardRadius(b.Mass) * 1.5f;
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = canEat ? EdibleColor : new Color(0.95f, 0.2f, 0.85f);
                        alphaCode = canEat ? 0.50f : 0.18f;
                        break;
                    case AbyssalVisual.SchoolingKrill:
                        s = 8.0f + 2.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s * 1.6f;
                        buf[o + 10] = s * 0.9f;
                        c = new Color(0.2f, 0.75f, 1.0f);
                        alphaCode = 0.95f;
                        break;
                    case AbyssalVisual.VentPyrite:
                        s = 14.0f + 3.0f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = new Color(1.0f, 0.85f, 0.25f);
                        alphaCode = 0.80f;
                        break;
                    case AbyssalVisual.CoralMembrane:
                        s = 15.0f;
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = new Color(0.4f, 0.65f, 0.75f);
                        alphaCode = 0.65f;
                        break;
                    case AbyssalVisual.ArmoredIsopod:
                        s = 18.0f + 3.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s * 1.5f;
                        buf[o + 10] = s * 1.0f;
                        c = new Color(0.7f, 0.5f, 0.35f);
                        alphaCode = 0.50f;
                        break;
                    case AbyssalVisual.StingingSiphonophore:
                        s = 24.0f + 3.5f * Mathf.Sqrt(b.Mass);
                        buf[o + 0] = s * 3.0f;
                        buf[o + 10] = s * 1.1f;
                        c = canEat ? EdibleColor : new Color(1.0f, 0.45f, 0.15f);
                        alphaCode = canEat ? 0.50f : 0.35f;
                        break;
                    case AbyssalVisual.AbyssalBehemoth:
                    case AbyssalVisual.ContainmentDrone:
                        s = 3.5f * GravityWorld.HazardRadius(b.Mass) * 1.5f;
                        buf[o + 0] = s;
                        buf[o + 10] = s;
                        c = canEat ? EdibleColor : new Color(0.1f, 0.75f, 1.0f);
                        alphaCode = canEat ? 0.50f : 0.18f;
                        break;
                    default:
                        if (b.Class == BodyClass.Debris)
                        {
                            s = 6.5f;
                            buf[o + 0] = s;
                            buf[o + 10] = s;
                            c = new Color(0.25f, 0.95f, 0.70f);
                            alphaCode = 0.95f;
                        }
                        else if (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex)
                        {
                            if (canEat)
                            {
                                c = EdibleColor;
                                alphaCode = 0.50f;
                            }
                            else
                            {
                                c = ClassColors[(int)b.Class];
                                alphaCode = 0.25f;
                            }
                        }
                        else if (b.Class == BodyClass.Tethered)
                        {
                            c = ClassColors[(int)b.Class];
                            alphaCode = 0.75f;
                        }
                        else
                        {
                            c = ClassColors[(int)b.Class];
                            alphaCode = 1.0f;
                        }
                        break;
                }
            }
            else
            {
                switch (b.Class)
                {
                    case BodyClass.Sub:
                    case BodyClass.Debris:
                        c = ClassColors[(int)b.Class];
                        alphaCode = 1.0f;
                        break;
                    case BodyClass.Tethered:
                        c = ClassColors[(int)b.Class];
                        alphaCode = 0.75f;
                        break;
                    case BodyClass.Hazard:
                    case BodyClass.Apex:
                        bool canEat = playerPullThreshold >= b.MassResistance;
                        if (canEat)
                        {
                            c = EdibleColor;
                            alphaCode = 0.50f;
                        }
                        else
                        {
                            c = ClassColors[(int)b.Class];
                            alphaCode = 0.25f;
                        }
                        break;
                    default:
                        c = ClassColors[(int)b.Class];
                        alphaCode = 1.0f;
                        break;
                }
            }
            buf[o + 12] = c.R * 0.85f + _tint.R * 0.15f;
            buf[o + 13] = c.G * 0.85f + _tint.G * 0.15f;
            buf[o + 14] = c.B * 0.85f + _tint.B * 0.15f;
            buf[o + 15] = alphaCode;
        }
        for (int i = n; i < _uploadedCount; i++) System.Array.Clear(buf, i * Stride, 12);
        _uploadedCount = n;
        _mm.VisibleInstanceCount = n;
        RenderingServer.MultimeshSetBuffer(_mm.GetRid(), buf);
    }
}

