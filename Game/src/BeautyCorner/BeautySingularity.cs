using System;
using Godot;

namespace Accretion.Game;

public partial class BeautySingularity : Node3D
{
    private const int MaxTethers = 8;
    private const int TetherSegments = 24;
    private const int MoteCount = 180;

    private const string LensingShaderPath = "res://shaders/beauty_corner/vortex_lensing.gdshader";
    private const string PlasmaShaderPath = "res://shaders/beauty_corner/vortex_plasma.gdshader";
    private const string TetherShaderPath = "res://shaders/beauty_corner/pull_tether.gdshader";
    private const string XrayShaderPath = "res://shaders/beauty_corner/vortex_xray.gdshader";

    private static readonly StringName ParamLayerMode = new("u_layer_mode");
    private static readonly StringName ParamP0 = new("u_p0");
    private static readonly StringName ParamP1 = new("u_p1");
    private static readonly StringName ParamP2 = new("u_p2");
    private static readonly StringName ParamColorOuter = new("u_color_outer");
    private static readonly StringName ParamIntensity = new("u_intensity");
    private static readonly StringName ParamWidth = new("u_width");

    private static readonly Color WarmGoldOuter = new(1.00f, 0.58f, 0.16f);
    private static readonly Color CyanOuter = new(0.35f, 0.78f, 1.00f);
    private static readonly Color VioletOuter = new(0.68f, 0.35f, 1.00f);
    private static readonly Color HostileOuter = new(1.00f, 0.12f, 0.16f); // microbe retaliation lash (F-05)

    private static readonly Vector3[] DefaultTetherTargets =
    {
        new(-3.6f, 2.05f, 0.6f),
        new(-1.6f, -0.25f, 1.8f),
        new(1.6f, -1.1f, -0.2f),
        new(3.6f, -2.65f, 2.1f),
    };

    private struct TetherSlot
    {
        public MeshInstance3D Mesh;
        public ShaderMaterial Material;
        public Vector3 StartPos;
        public bool Active;
        public bool WarmGold;
        public bool Hostile;
        public float Intensity;
        public float ArcSign;
    }

    private struct VortexMote
    {
        public float Angle;
        public float Radius;
        public float MinRadius;
        public float MaxRadius;
        public float RadialSpeed;
        public float AngularSpeed;
        public float ZDepth;
        public float Length;
        public float Width;
        public Color Tint;
    }

    private MeshInstance3D _lensingQuad = null!;
    private MeshInstance3D _outerHaloQuad = null!;
    private MeshInstance3D _innerPlasmaQuad = null!;
    private MeshInstance3D _xrayQuad = null!;
    private ArrayMesh _tetherUnitMesh = null!;
    private readonly TetherSlot[] _tethers = new TetherSlot[MaxTethers];

    private MultiMeshInstance3D _moteMmi = null!;
    private MultiMesh _moteMm = null!;
    private readonly VortexMote[] _motes = new VortexMote[MoteCount];

    private float _surgePulse;
    private bool _initialized;

    private const string MoteSparkShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

void fragment() {
    vec2 c = (UV - vec2(0.5)) * 2.0;
    float d_x = abs(c.x);
    float d_y = abs(c.y);
    float core = exp(-d_x * d_x * 4.2) * exp(-d_y * d_y * 11.0);
    ALBEDO = COLOR.rgb * (core * 2.4);
    ALPHA = clamp(core * COLOR.a, 0.0, 1.0);
}
";

    public override void _Ready()
    {
        Init();
    }

    public void Init()
    {
        if (_initialized)
        {
            return;
        }

        Shader lensingShader = GD.Load<Shader>(LensingShaderPath);
        Shader plasmaShader = GD.Load<Shader>(PlasmaShaderPath);
        Shader tetherShader = GD.Load<Shader>(TetherShaderPath);

        var lensingMat = new ShaderMaterial
        {
            Shader = lensingShader,
            RenderPriority = 1,
        };
        _lensingQuad = new MeshInstance3D
        {
            Name = "VortexLensing",
            Mesh = new PlaneMesh { Size = new Vector2(9.6f, 9.6f) },
            MaterialOverride = lensingMat,
            Position = new Vector3(0f, 0f, 0.05f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_lensingQuad);

        var outerHaloMat = new ShaderMaterial
        {
            Shader = plasmaShader,
            RenderPriority = 1,
        };
        outerHaloMat.SetShaderParameter(ParamLayerMode, 1);
        _outerHaloQuad = new MeshInstance3D
        {
            Name = "OuterFilamentHalo",
            Mesh = new PlaneMesh { Size = new Vector2(8.6f, 8.6f) },
            MaterialOverride = outerHaloMat,
            Position = new Vector3(0f, 0f, 0.10f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_outerHaloQuad);

        var innerPlasmaMat = new ShaderMaterial
        {
            Shader = plasmaShader,
            RenderPriority = 2,
        };
        innerPlasmaMat.SetShaderParameter(ParamLayerMode, 0);
        _innerPlasmaQuad = new MeshInstance3D
        {
            Name = "InnerPlasmaCore",
            Mesh = new PlaneMesh { Size = new Vector2(5.6f, 5.6f) },
            MaterialOverride = innerPlasmaMat,
            Position = new Vector3(0f, 0f, 0.15f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_innerPlasmaQuad);

        // Occlusion silhouette: only renders where tissue/foreground geometry hides the vortex (F-03).
        var xrayMat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(XrayShaderPath),
            RenderPriority = 4,
        };
        _xrayQuad = new MeshInstance3D
        {
            Name = "OcclusionXray",
            Mesh = new PlaneMesh { Size = new Vector2(3.2f, 3.2f) },
            MaterialOverride = xrayMat,
            Position = new Vector3(0f, 0f, 0.2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_xrayQuad);

        _tetherUnitMesh = BuildUnitRibbonMesh(TetherSegments);
        var tetherAabb = new Aabb(new Vector3(-40f, -40f, -40f), new Vector3(80f, 80f, 80f));

        for (int i = 0; i < MaxTethers; i++)
        {
            var mat = new ShaderMaterial
            {
                Shader = tetherShader,
                RenderPriority = 3,
            };
            mat.SetShaderParameter(ParamWidth, 0.24f);
            mat.SetShaderParameter(ParamIntensity, 1.4f);

            var mi = new MeshInstance3D
            {
                Name = $"PullTether_{i}",
                Mesh = _tetherUnitMesh,
                MaterialOverride = mat,
                CustomAabb = tetherAabb,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            AddChild(mi);

            _tethers[i] = new TetherSlot
            {
                Mesh = mi,
                Material = mat,
                StartPos = Vector3.Zero,
                Active = false,
                WarmGold = (i & 1) == 0,
                Intensity = 1.0f,
                ArcSign = (i & 1) == 0 ? 1.0f : -1.0f,
            };
        }

        var moteMat = new ShaderMaterial
        {
            Shader = new Shader { Code = MoteSparkShaderCode },
            RenderPriority = 3,
        };
        _moteMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MoteCount,
            VisibleInstanceCount = MoteCount,
            Mesh = new PlaneMesh { Size = new Vector2(1.0f, 1.0f) },
        };
        _moteMmi = new MultiMeshInstance3D
        {
            Name = "VortexMotes",
            Multimesh = _moteMm,
            MaterialOverride = moteMat,
            CustomAabb = new Aabb(new Vector3(-12f, -12f, -12f), new Vector3(24f, 24f, 24f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_moteMmi);

        SeedMotes();

        for (int i = 0; i < DefaultTetherTargets.Length; i++)
        {
            bool warmGold = (i == 0 || i == 3);
            SetTetherTarget(i, DefaultTetherTargets[i], active: true, warmGold: warmGold, intensity: 1.35f);
        }

        _initialized = true;
        UpdateVortex(0.0f, 0.0f);
    }

    public void SetTetherTarget(int index, Vector3 worldStart, bool active, bool warmGold, float intensity = 1.0f, bool hostile = false)
    {
        if ((uint)index >= MaxTethers)
        {
            return;
        }

        ref TetherSlot slot = ref _tethers[index];
        slot.StartPos = worldStart;
        slot.Active = active;
        slot.WarmGold = warmGold;
        slot.Hostile = hostile;
        slot.Intensity = intensity;
        slot.Mesh.Visible = active;

        if (!active)
        {
            return;
        }

        Vector3 vortexCenter = GlobalPosition;
        Vector3 delta = vortexCenter - worldStart;
        Vector3 mid = (worldStart + vortexCenter) * 0.5f;
        Vector3 perp = new(-delta.Y, delta.X, 0.0f);
        float len = perp.Length();
        if (len > 1e-4f)
        {
            perp /= len;
        }
        else
        {
            perp = Vector3.Up;
        }

        float arcOffset = Mathf.Clamp(delta.Length() * 0.24f, 0.45f, 1.95f) * slot.ArcSign;
        Vector3 control = mid + perp * arcOffset + new Vector3(0.0f, 0.35f, 0.25f);

        Color outerColor = hostile ? HostileOuter : (warmGold ? WarmGoldOuter : ((index & 2) == 0 ? CyanOuter : VioletOuter));
        slot.Material.SetShaderParameter(ParamP0, worldStart);
        slot.Material.SetShaderParameter(ParamP1, control);
        slot.Material.SetShaderParameter(ParamP2, vortexCenter);
        slot.Material.SetShaderParameter(ParamColorOuter, outerColor);
        slot.Material.SetShaderParameter(ParamIntensity, intensity);
    }

    public void ClearTethers()
    {
        for (int i = 0; i < MaxTethers; i++)
        {
            _tethers[i].Active = false;
            _tethers[i].Mesh.Visible = false;
        }
    }

    public void TriggerSurgePulse(float strength = 1.0f)
    {
        _surgePulse = Mathf.Clamp(Mathf.Max(_surgePulse, strength), 0.0f, 1.5f);
    }

    public void UpdateVortex(float time, float dt)
    {
        if (!_initialized)
        {
            return;
        }

        if (dt > 0.0f && _surgePulse > 0.0f)
        {
            _surgePulse = Mathf.Max(0.0f, _surgePulse - dt * 2.4f);
        }
        float pulseScale = 1.0f + _surgePulse * 0.18f;
        if (_outerHaloQuad != null) _outerHaloQuad.Scale = Vector3.One * pulseScale;
        if (_innerPlasmaQuad != null) _innerPlasmaQuad.Scale = Vector3.One * (1.0f + _surgePulse * 0.24f);
        if (_lensingQuad != null) _lensingQuad.Scale = Vector3.One * (1.0f + _surgePulse * 0.14f);

        for (int i = 0; i < MaxTethers; i++)
        {
            if (_tethers[i].Active)
            {
                SetTetherTarget(i, _tethers[i].StartPos, true, _tethers[i].WarmGold, _tethers[i].Intensity, _tethers[i].Hostile);
            }
        }

        float surgeSpeedMul = 1.0f + _surgePulse * 1.45f;
        for (int i = 0; i < MoteCount; i++)
        {
            ref VortexMote m = ref _motes[i];
            if (dt > 0.0f)
            {
                float rNorm = Mathf.Clamp((m.Radius - m.MinRadius) / Mathf.Max(m.MaxRadius - m.MinRadius, 0.01f), 0.0f, 1.0f);
                float keplerSpeed = m.AngularSpeed * (0.65f + 1.65f * (1.0f - rNorm)) * surgeSpeedMul;
                m.Angle += keplerSpeed * dt;
                m.Radius -= m.RadialSpeed * dt * (0.75f + 0.55f * (1.0f - rNorm)) * surgeSpeedMul;
                if (m.Radius <= m.MinRadius)
                {
                    m.Radius = m.MaxRadius;
                }
            }

            float angle = m.Angle + time * 0.15f;
            float cosA = Mathf.Cos(angle);
            float sinA = Mathf.Sin(angle);
            float x = cosA * m.Radius;
            float y = sinA * m.Radius * 0.86f;
            float z = m.ZDepth + Mathf.Sin(angle * 2.0f + time) * 0.08f;

            Vector3 tangent = new(-sinA, cosA * 0.86f, 0.0f);
            float tLen = tangent.Length();
            if (tLen > 1e-4f)
            {
                tangent /= tLen;
            }
            else
            {
                tangent = Vector3.Right;
            }
            Vector3 normal = new(-tangent.Y, tangent.X, 0.0f);

            var basis = new Basis(
                tangent * m.Length,
                Vector3.Back,
                normal * m.Width
            );
            var xform = new Transform3D(basis, new Vector3(x, y, z));

            float fadeIn = Mathf.Clamp((m.MaxRadius - m.Radius) / 0.55f, 0.0f, 1.0f);
            float fadeOut = Mathf.Clamp((m.Radius - m.MinRadius) / 0.25f, 0.0f, 1.0f);
            float twinkle = 0.68f + 0.32f * Mathf.Sin(time * 5.0f + i * 1.37f);
            Color col = m.Tint;
            col.A = fadeIn * fadeOut * twinkle;

            _moteMm.SetInstanceTransform(i, xform);
            _moteMm.SetInstanceColor(i, col);
        }
    }

    private void SeedMotes()
    {
        uint rng = 0x9E3779B9u;
        for (int i = 0; i < MoteCount; i++)
        {
            float u0 = NextFloat(ref rng);
            float u1 = NextFloat(ref rng);
            float u2 = NextFloat(ref rng);
            float u3 = NextFloat(ref rng);
            float u4 = NextFloat(ref rng);

            float minR = 0.96f + u0 * 0.25f;
            float maxR = 2.85f + u1 * 1.55f;
            float startR = Mathf.Lerp(minR, maxR, u2);

            Color tint;
            if (u3 < 0.42f)
            {
                tint = new Color(1.45f, 1.25f, 0.72f, 1.0f);
            }
            else if (u3 < 0.76f)
            {
                tint = new Color(0.42f, 1.12f, 1.55f, 1.0f);
            }
            else
            {
                tint = new Color(0.78f, 0.44f, 1.50f, 1.0f);
            }

            _motes[i] = new VortexMote
            {
                Angle = u0 * Mathf.Tau,
                Radius = startR,
                MinRadius = minR,
                MaxRadius = maxR,
                RadialSpeed = 0.35f + u4 * 0.55f,
                AngularSpeed = 1.15f + u1 * 1.65f,
                ZDepth = 0.16f + (u2 - 0.5f) * 0.24f,
                Length = 0.14f + u4 * 0.28f,
                Width = 0.045f + u3 * 0.055f,
                Tint = tint,
            };
        }
    }

    private static float NextFloat(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0x00FFFFFFu) / 16777216.0f;
    }

    private static ArrayMesh BuildUnitRibbonMesh(int segments)
    {
        int vertCount = (segments + 1) * 2;
        int indexCount = segments * 6;
        var verts = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var indices = new int[indexCount];

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            int vIdx = i * 2;
            verts[vIdx] = new Vector3(t, -0.5f, 0.0f);
            verts[vIdx + 1] = new Vector3(t, 0.5f, 0.0f);
            uvs[vIdx] = new Vector2(t, 0.0f);
            uvs[vIdx + 1] = new Vector2(t, 1.0f);

            if (i < segments)
            {
                int iIdx = i * 6;
                indices[iIdx] = vIdx;
                indices[iIdx + 1] = vIdx + 1;
                indices[iIdx + 2] = vIdx + 2;
                indices[iIdx + 3] = vIdx + 1;
                indices[iIdx + 4] = vIdx + 3;
                indices[iIdx + 5] = vIdx + 2;
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
