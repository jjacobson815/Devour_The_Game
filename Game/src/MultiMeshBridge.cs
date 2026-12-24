using System;
using System.Runtime.CompilerServices;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Single-call GPU bridge: packs every AttractableBody of one tier into a contiguous float[] and pushes it with
/// RenderingServer.MultimeshSetBuffer once per frame. Performs visual transform interpolation between 60 Hz ticks.
/// Layout per instance (20 floats): 3x4 row-major transform (12) + RGBA color (4) + INSTANCE_CUSTOM (4).
/// INSTANCE_CUSTOM layout: (visual_type, norm_mass, velocity_stretch, random_seed).
/// </summary>
public partial class MultiMeshBridge : Node3D
{
    private const int Stride = 20;
    private const int LeviathanSubInstanceHeadroom = 128;
    private static readonly Color DefaultPrimaryLight = new(0.20f, 0.96f, 0.82f);
    private const string Organelle3DShaderPath = "res://shaders/organelle_3d.gdshader";
    private const string OrbitalMatterShaderPath = "res://shaders/orbital_matter.gdshader";
    private const string MatterDiscShaderPath = "res://shaders/matter_disc.gdshader";
    private const string ContactShadowShaderSource = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, unshaded, cull_disabled, fog_disabled;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
void fragment() {
    vec2 uv = (UV - vec2(0.5)) * 2.0;
    ALBEDO = vec3(0.01, 0.04, 0.05);
    ALPHA = smoothstep(1.0, 0.15, length(uv)) * 0.48 * clamp(layer_alpha, 0.0, 1.0) * clamp(COLOR.a, 0.0, 1.0);
}
";
    private static readonly Color LeviathanNucleusColor = new(0.96f, 0.28f, 0.72f);
    private static readonly Color LeviathanMitoColor = new(1.00f, 0.54f, 0.20f);
    private static readonly Color LeviathanVacuoleColor = new(0.28f, 0.95f, 1.00f);
    private static readonly StringName ParamLayerAlpha = new("layer_alpha");
    private static readonly StringName ParamPrimaryAttractorPos = new("primary_attractor_pos");
    private static readonly StringName ParamPrimaryLightColor = new("primary_light_color");
    private static readonly StringName ParamTierIndex = new("tier_index");
    private static readonly StringName ParamWobbleAmp = new("wobble_amp");
    private static readonly StringName ParamSssStrength = new("sss_strength");

    private static readonly Color[] OrganelleMitoPalette =
    {
        new(0.88f, 0.24f, 0.96f), // electric iridescent magenta
        new(0.18f, 0.96f, 0.88f), // hyper-cyan matrix
        new(0.98f, 0.72f, 0.22f), // glowing golden nucleus
        new(0.52f, 0.98f, 0.34f), // acid-lime bioluminescent cristae
    };

    private static readonly Color[] VesicleLysosomePalette =
    {
        new(0.68f, 0.88f, 1.00f), // faceted ice-blue crystal
        new(0.94f, 0.96f, 1.00f), // diamond-white nutrient shard
        new(0.76f, 0.56f, 1.00f), // lavender-violet crystal
        new(0.32f, 0.98f, 0.92f), // luminous cryo-cyan vesicle
    };

    private static readonly Color[] BacteriaBacilliPalette =
    {
        new(0.74f, 0.26f, 1.00f), // neon violet bacillus
        new(0.64f, 0.98f, 0.24f), // acid-lime flagellate
        new(0.22f, 0.94f, 1.00f), // electric cyan flora
        new(1.00f, 0.56f, 0.24f), // warm amber-gold tendrils
    };

    private static readonly Color[] PhageViralPalette =
    {
        new(0.34f, 0.92f, 1.00f), // electric cyan capsid
        new(0.92f, 0.30f, 0.88f), // neon magenta viral shell
        new(0.84f, 0.92f, 1.00f), // diamond-ice crystal phage
        new(0.62f, 0.44f, 1.00f), // deep violet-indigo capsid
    };

    private static readonly Color[] AsteroidRockPalette =
    {
        new(0.11f, 0.13f, 0.18f), // dark slate rock
        new(0.14f, 0.13f, 0.15f), // charcoal asteroid
        new(0.08f, 0.10f, 0.15f), // obsidian basalt
        new(0.16f, 0.12f, 0.12f), // iron-silicate shard
    };

    private static readonly Color[] CrystalShardPalette =
    {
        new(0.24f, 0.88f, 1.00f), // cyan shard
        new(0.86f, 0.38f, 0.96f), // amethyst shard
        new(0.28f, 0.92f, 0.64f), // emerald shard
        new(1.00f, 0.78f, 0.32f), // amber crystal
    };

    private static readonly Color[] PlanetoidPalette =
    {
        new(0.76f, 0.62f, 0.48f), // Jovian cream-ochre
        new(0.64f, 0.50f, 0.42f), // warm sienna planetoid
        new(0.52f, 0.58f, 0.68f), // ice/iron moonlet
        new(0.82f, 0.58f, 0.38f), // banded copper dwarf
    };

    private const float SolidBodyArchetype = 6.0f; // organelle_3d.gdshader: opaque banded sphere w/ emissive core
    private static readonly Color[] HazardPalette =
    {
        new(0.95f, 0.32f, 0.18f), // molten red-orange
        new(0.90f, 0.20f, 0.30f), // crimson
        new(0.98f, 0.52f, 0.14f), // amber
    };
    private static readonly Color[] GasGiantPalette =
    {
        new(0.88f, 0.72f, 0.54f), // banded Jovian gold-cream
        new(0.78f, 0.52f, 0.36f), // storm-banded terracotta giant
        new(0.58f, 0.66f, 0.82f), // azure-banded ice giant
    };
    private static readonly Color[] OrbitalSatPalette =
    {
        new(0.72f, 0.78f, 0.88f), // titanium foil satellite
        new(0.86f, 0.72f, 0.36f), // gold thermal blanket
        new(0.54f, 0.64f, 0.76f), // gunmetal alloy hull
    };
    private static readonly Color OrbitalCapacitorColor = new(0.28f, 0.92f, 1.00f);
    private static readonly Color OrbitalPlateColor = new(0.32f, 0.38f, 0.48f);
    private static readonly Color OrbitalPylonColor = new(0.24f, 0.84f, 1.00f);
    private static readonly Color OrbitalInterceptorColor = new(1.00f, 0.42f, 0.20f);
    private static readonly Color OrbitalEmpMineColor = new(0.42f, 0.68f, 1.00f);
    private static readonly Color OrbitalAegisBossColor = new(1.00f, 0.74f, 0.24f);

    private MultiMeshInstance3D _mmi = null!;
    private MultiMesh _mm = null!;
    private ShaderMaterial? _material;
    private MultiMeshInstance3D? _shadowMmi;
    private MultiMesh? _shadowMm;
    private ShaderMaterial? _shadowMaterial;
    private float[] _buf = System.Array.Empty<float>();
    private float[] _shadowBuf = System.Array.Empty<float>();
    private System.Numerics.Vector2[] _prev = System.Array.Empty<System.Numerics.Vector2>();
    private GravityWorld? _world;
    private int _capacity;
    private int _shadowCapacity;
    private Color _tint = Colors.White;
    private int _uploadedCount;
    private int _uploadedShadowCount;
    private float _layerAlpha = 1.0f;
    private bool _is3DOrganelleLayer;
    private ModelInstancer? _models;
    public bool Is3DOrganelleLayer => _is3DOrganelleLayer;
    public GravityWorld? World => _world;

    public void Bind(GravityWorld world, Color tint, string? shaderOverride = null)
    {
        if (_mmi != null && GodotObject.IsInstanceValid(_mmi))
        {
            RemoveChild(_mmi);
            _mmi.QueueFree();
        }
        if (_shadowMmi != null && GodotObject.IsInstanceValid(_shadowMmi))
        {
            RemoveChild(_shadowMmi);
            _shadowMmi.QueueFree();
        }
        _shadowMmi = null;
        _shadowMm = null;
        _shadowMaterial = null;
        if (_models == null)
        {
            _models = new ModelInstancer { Name = "Models" };
            AddChild(_models);
        }
        _models.Bind(world, world.TierIndex, 190f);
        _models.Visible = _layerAlpha > 0.05f;

        _world = world;
        _tint = tint;
        bool use3DOrganelle = world.TierIndex <= 5
            && (string.IsNullOrEmpty(shaderOverride) || shaderOverride == MatterDiscShaderPath || shaderOverride == Organelle3DShaderPath)
            && ResourceLoader.Exists(Organelle3DShaderPath);
        bool useOrbitalMatter = false;
        _is3DOrganelleLayer = use3DOrganelle;

        int bodyCap = Math.Max(1, world.Bodies.Length);
        _capacity = use3DOrganelle ? bodyCap + LeviathanSubInstanceHeadroom : bodyCap;
        _shadowCapacity = use3DOrganelle ? bodyCap : 0;
        _buf = new float[_capacity * Stride];
        _shadowBuf = use3DOrganelle ? new float[_shadowCapacity * Stride] : System.Array.Empty<float>();
        _prev = new System.Numerics.Vector2[bodyCap];
        _uploadedCount = 0;
        _uploadedShadowCount = 0;

        PrimitiveMesh mesh = use3DOrganelle
            ? new SphereMesh
            {
                RadialSegments = 24,
                Rings = 16,
                Radius = 0.5f,
                Height = 1.0f,
            }
            : new PlaneMesh { Size = new Vector2(1, 1) };

        string shaderPath = use3DOrganelle
            ? Organelle3DShaderPath
            : (useOrbitalMatter ? OrbitalMatterShaderPath : (shaderOverride ?? MatterDiscShaderPath));

        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(shaderPath),
            RenderPriority = -1,
        };
        mat.SetShaderParameter(ParamLayerAlpha, _layerAlpha);
        mat.SetShaderParameter(ParamPrimaryLightColor, DefaultPrimaryLight);
        mat.SetShaderParameter(ParamTierIndex, (float)world.TierIndex);
        if (use3DOrganelle)
        {
            mat.SetShaderParameter(ParamWobbleAmp, world.TierIndex == 1 ? 0.08f : 0.03f);
            mat.SetShaderParameter(ParamSssStrength, world.TierIndex == 1 ? 0.65f : 0.45f);
        }
        _material = mat;
        mesh.Material = mat;
        _mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = _capacity,
            VisibleInstanceCount = 0,
        };
        _mmi = new MultiMeshInstance3D
        {
            Multimesh = _mm,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 500f, 4800f)),
            Visible = _layerAlpha > 0.05f,
        };
        AddChild(_mmi);

        if (use3DOrganelle)
        {
            var shadowMat = new ShaderMaterial
            {
                Shader = new Shader { Code = ContactShadowShaderSource },
                RenderPriority = -2,
            };
            shadowMat.SetShaderParameter(ParamLayerAlpha, _layerAlpha);
            var shadowMesh = new QuadMesh
            {
                Size = new Vector2(1f, 1f),
                Material = shadowMat,
            };
            _shadowMaterial = shadowMat;
            _shadowMm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = shadowMesh,
                InstanceCount = _shadowCapacity,
                VisibleInstanceCount = 0,
            };
            _shadowMmi = new MultiMeshInstance3D
            {
                Multimesh = _shadowMm,
                MaterialOverride = shadowMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 500f, 4800f)),
                Visible = _layerAlpha > 0.05f,
            };
            AddChild(_shadowMmi);
        }

        Capture();
    }

    public void SetLayerAlpha(float alpha)
    {
        _layerAlpha = alpha;
        _material?.SetShaderParameter(ParamLayerAlpha, alpha);
        _shadowMaterial?.SetShaderParameter(ParamLayerAlpha, alpha);
        bool vis = alpha > 0.05f;
        if (_mmi != null)
        {
            _mmi.Visible = vis;
        }
        if (_shadowMmi != null)
        {
            _shadowMmi.Visible = vis;
        }
        if (_models != null)
        {
            _models.Visible = vis;
        }
    }

    /// <summary>Call immediately BEFORE each simulation tick to remember the previous positions.</summary>
    public void Capture()
    {
        if (_world == null) return;
        var b = _world.Bodies;
        int n = Math.Min(_world.BodyCount, _prev.Length);
        for (int i = 0; i < n; i++) _prev[i] = b[i].Position;
    }

    public static bool IsOrganismVisual(byte visualType) =>
        visualType == BioVisual.MitoticLeviathan
        || visualType == BioVisual.MitoticDaughter
        || visualType == BioVisual.Lysosome
        || visualType == BioVisual.ViralCapsid
        || visualType == BioVisual.Mitochondrion;

    /// <summary>Interpolates between the captured and current state and uploads in one call.</summary>
    public void Upload(
        float alpha,
        float playerPullThreshold = 0f,
        System.Numerics.Vector2 focusPos = default,
        float focusHorizon = 0f,
        Color primaryLightColor = default,
        bool skipOrganisms = false)
    {
        if (_world == null || _mm == null) return;

        if (_material != null)
        {
            if (!_is3DOrganelleLayer)
            {
                _material.SetShaderParameter(ParamPrimaryAttractorPos, new Vector2(focusPos.X, focusPos.Y));
            }
            Color lightCol = primaryLightColor.A > 0f ? primaryLightColor : DefaultPrimaryLight;
            _material.SetShaderParameter(ParamPrimaryLightColor, lightCol);
            _material.SetShaderParameter(ParamTierIndex, (float)_world.TierIndex);
        }

        bool isBioTier = _world.TierIndex == 1;
        bool isOrbitalTier = _world.TierIndex == 3;
        bool use3D = _is3DOrganelleLayer;
        float animTime = (float)(Time.GetTicksMsec() * 0.001);
        var bodies = _world.Bodies;
        int n = Math.Min(_world.BodyCount, _prev.Length);
        var buf = _buf;
        var shadowBuf = _shadowBuf;
        bool hasShadowPass = use3D && _shadowMm != null;
        var elevation = _world.Topology?.Elevation;
        float sparkRadius = focusHorizon > 0f ? focusHorizon * 1.8f : 0f;
        float sparkRadiusSq = sparkRadius * sparkRadius;
        int outIdx = 0;
        int shadowIdx = 0;
        bool drawModels = _models is { Any: true, Visible: true };
        if (drawModels)
        {
            float focusY = elevation != null ? MathF.Max(0f, elevation.SampleHeight(focusPos)) : 0f;
            _models!.Begin(new Vector3(focusPos.X, focusY + 8f, focusPos.Y), primaryLightColor.A > 0f ? primaryLightColor : DefaultPrimaryLight);
        }

        for (int i = 0; i < n; i++)
        {
            ref var b = ref bodies[i];
            bool skipOrganism = isBioTier && skipOrganisms && IsOrganismVisual(b.VisualType);
            if (b.Alive == 0 || skipOrganism || b.Class == BodyClass.Apex || b.Class == BodyClass.Ballistic)
            {
                continue;
            }
            if (outIdx >= _capacity) break;

            var p0 = _prev[i];
            var p1 = b.Position;
            float jump = (p1 - p0).LengthSquared();
            float ax = jump > 10000f ? 1f : alpha;
            float x = p0.X + (p1.X - p0.X) * ax;
            float z = p0.Y + (p1.Y - p0.Y) * ax;

            uint idHash = b.EntityId * 2654435761u;
            idHash ^= idHash >> 16;
            float randomSeed = (idHash & 0xFFFFu) * (1f / 65536f);

            float safeMass = MathF.Max(0.01f, b.Mass);
            float jitter = (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard) ? 1f : (0.76f + 0.48f * randomSeed);
            float size = jitter * b.Class switch
            {
                BodyClass.Apex => 2.2f * GravityWorld.HazardRadius(safeMass) * 1.4f,
                BodyClass.Hazard => 2.0f * GravityWorld.HazardRadius(safeMass),
                BodyClass.Tethered => 8.0f + 2.8f * MathF.Sqrt(safeMass),
                BodyClass.Debris => 6.2f + 1.4f * MathF.Sqrt(safeMass),
                _ => 5.0f + 2.6f * MathF.Sqrt(safeMass),
            };
            float baseW = size;
            float baseY = use3D ? size : 1f;
            float baseH = size;

            float visualTypeCode;
            float encoded3DType = 0f;
            Color c;
            if (isOrbitalTier && !use3D)
            {
                visualTypeCode = b.VisualType / 255f;
                switch (b.VisualType)
                {
                    case OrbitalVisual.OrbitalSatellite:
                        baseW = size * 1.35f;
                        baseH = size * 1.05f;
                        c = OrbitalSatPalette[(int)((idHash >> 3) % (uint)OrbitalSatPalette.Length)];
                        break;
                    case OrbitalVisual.CapacitorCluster:
                        baseW = size * 1.15f;
                        baseH = size * 1.15f;
                        c = OrbitalCapacitorColor;
                        break;
                    case OrbitalVisual.TectonicPlateNode:
                        baseW = size * 1.30f;
                        baseH = size * 1.30f;
                        c = OrbitalPlateColor;
                        break;
                    case OrbitalVisual.MagneticPylon:
                        baseW = size * 1.45f;
                        baseH = size * 1.45f;
                        c = OrbitalPylonColor;
                        break;
                    case OrbitalVisual.DefenseFleetInterceptor:
                        baseW = size * 1.55f;
                        baseH = size * 1.10f;
                        c = OrbitalInterceptorColor;
                        break;
                    case OrbitalVisual.EmpContainmentMine:
                        baseW = size * 1.35f;
                        baseH = size * 1.35f;
                        c = OrbitalEmpMineColor;
                        break;
                    case OrbitalVisual.PlanetaryAegisGrid:
                    case OrbitalVisual.OrbitalCoreReactor:
                        baseW = size * 1.45f;
                        baseH = size * 1.45f;
                        c = OrbitalAegisBossColor;
                        break;
                    default:
                        c = OrbitalSatPalette[(int)((idHash >> 3) % (uint)OrbitalSatPalette.Length)];
                        break;
                }
            }
            else if (isBioTier)
            {
                if (b.Class == BodyClass.Apex || b.VisualType == BioVisual.MitoticLeviathan)
                {
                    visualTypeCode = 0.94f;
                    encoded3DType = 4.0f;
                    baseW = size * 1.35f;
                    baseY = use3D ? size * 1.08f : 1f;
                    baseH = size * 1.35f;
                    c = OrganelleMitoPalette[0];
                }
                else if (b.Class == BodyClass.Tethered)
                {
                    visualTypeCode = 0.78f;
                    encoded3DType = 0.0f; // solid mitochondria-style super-cell (4.0 is reserved for the Leviathan dome)
                    baseW = size * 1.28f;
                    baseY = use3D ? size * 1.05f : 1f;
                    baseH = size * 1.22f;
                    c = OrganelleMitoPalette[(int)((idHash >> 3) % (uint)OrganelleMitoPalette.Length)];
                }
                else if (b.VisualType == BioVisual.Mitochondrion || b.VisualType == BioVisual.MitoticDaughter)
                {
                    // VisualType 0: Organelles (full 3D ellipsoid proportions)
                    visualTypeCode = 0.72f;
                    encoded3DType = 0.0f;
                    baseW = size * 1.22f;
                    baseY = use3D ? size * 0.88f : 1f;
                    baseH = size * 1.02f;
                    c = OrganelleMitoPalette[(int)((idHash >> 3) % (uint)OrganelleMitoPalette.Length)];
                }
                else if (b.VisualType == BioVisual.Lysosome || b.VisualType == BioVisual.LipidMembrane || b.Class == BodyClass.Debris)
                {
                    // VisualType 1: Nutrient Globules & Vesicles (full 3D spherical proportions)
                    visualTypeCode = b.Class == BodyClass.Debris ? 0.86f : 0.54f;
                    encoded3DType = 1.0f;
                    baseW = size * 1.08f;
                    baseY = use3D ? size * 0.94f : 1f;
                    baseH = size * 1.06f;
                    c = VesicleLysosomePalette[(int)((idHash >> 3) % (uint)VesicleLysosomePalette.Length)];
                }
                else if (b.VisualType == BioVisual.ViralCapsid || (b.Class == BodyClass.Sub && (idHash & 7u) == 2u))
                {
                    // VisualType 2: Flagellated Protozoa / Viral Capsids (elongated along velocity axis)
                    visualTypeCode = 0.36f;
                    encoded3DType = 2.0f;
                    baseW = size * 1.80f;
                    baseY = use3D ? size * 0.90f : 1f;
                    baseH = size * 0.92f;
                    c = PhageViralPalette[(int)((idHash >> 3) % (uint)PhageViralPalette.Length)];
                }
                else
                {
                    // VisualType 3: Rod-shaped bacilli w/ flagella vs. coccoid bacteria
                    encoded3DType = 3.0f;
                    if ((idHash & 3u) != 0u)
                    {
                        visualTypeCode = 0.14f;
                        baseW = size * 2.15f;
                        baseY = use3D ? size * 0.88f : 1f;
                        baseH = size * 0.84f;
                    }
                    else
                    {
                        visualTypeCode = 0.24f;
                        baseW = size * 1.42f;
                        baseY = use3D ? size * 0.92f : 1f;
                        baseH = size * 0.96f;
                    }
                    c = BacteriaBacilliPalette[(int)((idHash >> 3) % (uint)BacteriaBacilliPalette.Length)];
                }
            }
            else if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
            {
                visualTypeCode = b.Class == BodyClass.Apex ? 0.92f : 0.82f;
                encoded3DType = SolidBodyArchetype;
                baseW = size * 1.25f;
                baseY = use3D ? size * 0.98f : 1f;
                baseH = size * 1.25f;
                c = b.Class == BodyClass.Hazard
                    ? HazardPalette[(int)(idHash % (uint)HazardPalette.Length)]
                    : GasGiantPalette[(int)(idHash % (uint)GasGiantPalette.Length)];
            }
            else if (b.Class == BodyClass.Tethered && (idHash & 7u) == 0u)
            {
                visualTypeCode = 0.62f;
                encoded3DType = 1.0f;
                baseW = size * 1.10f;
                baseY = use3D ? size * 0.96f : 1f;
                baseH = size * 1.10f;
                c = PlanetoidPalette[(int)((idHash >> 3) % (uint)PlanetoidPalette.Length)];
            }
            else
            {
                // ~16% of sub-threshold / tethered matter are glowing mineral crystal shards; the rest are rugged rocky asteroids
                bool isCrystal = (idHash & 7u) == 1u || b.VisualType == BioVisual.Mitochondrion
                    || b.VisualType == AbyssalVisual.VentPyrite;
                if (isCrystal)
                {
                    visualTypeCode = 0.34f;
                    encoded3DType = 2.0f;
                    baseW = size * 1.18f;
                    baseY = use3D ? size * 0.94f : 1f;
                    baseH = size * 0.96f;
                    c = CrystalShardPalette[(int)((idHash >> 3) % (uint)CrystalShardPalette.Length)];
                }
                else
                {
                    visualTypeCode = 0.12f;
                    encoded3DType = 3.0f;
                    baseY = use3D ? size * 0.92f : 1f;
                    c = AsteroidRockPalette[(int)((idHash >> 3) % (uint)AsteroidRockPalette.Length)];
                }
            }

            float floorY = elevation != null ? MathF.Max(0f, elevation.SampleHeight(new System.Numerics.Vector2(x, z))) : 0f;
            float bobY = use3D ? MathF.Sin(randomSeed * MathF.Tau + animTime * (1.2f + 0.8f * randomSeed)) * 0.45f : 0f;

            // Multi-layered 3D Mitotic Leviathan boss assembly (inner nucleus + orbiting organelles + translucent outer dome)
            if (use3D && isBioTier && (b.VisualType == BioVisual.MitoticLeviathan || b.Class == BodyClass.Apex))
            {
                float leviathanR = size * 1.35f;
                float strainNorm = Math.Clamp(b.Strain * 0.35f, 0f, 1f);

                // (b) Raised 3D inner spherical pink/magenta nucleus at y + 0.35 * R (drawn first inside dome)
                if (outIdx < _capacity)
                {
                    float nucPulse = 1.0f + 0.05f * MathF.Sin(animTime * 2.2f + randomSeed * MathF.Tau);
                    float nucScale = 0.40f * leviathanR * nucPulse;
                    float nucY = floorY + 0.35f * leviathanR + bobY * 0.25f;
                    WriteInstance(
                        buf, outIdx++,
                        nucScale, 0f, 0f, x,
                        0f, nucScale, 0f, nucY,
                        0f, 0f, nucScale, z,
                        LeviathanNucleusColor, 1.0f,
                        randomSeed, 5.0f, strainNorm, 1.0f);
                }

                // (c) 8 surrounding 3D mitochondria/vacuole organelles orbiting at varied 3D heights inside dome
                const int organelleCount = 8;
                for (int k = 0; k < organelleCount && outIdx < _capacity; k++)
                {
                    float frac = k / (float)organelleCount;
                    float orbitDir = (k & 1) == 0 ? 1f : -0.82f;
                    float orbitAngle = randomSeed * MathF.Tau + frac * MathF.Tau + animTime * (0.45f + (k % 3) * 0.16f) * orbitDir;
                    float orbitRad = leviathanR * (0.23f + 0.13f * ((k * 37 % 10) * 0.1f));
                    float ox = x + MathF.Cos(orbitAngle) * orbitRad;
                    float oz = z + MathF.Sin(orbitAngle) * orbitRad;
                    float heightT = (k * 53 % 11) * (1f / 10f);
                    float oy = floorY + leviathanR * (0.18f + 0.34f * heightT) + MathF.Sin(animTime * 1.8f + k * 1.3f) * (0.03f * leviathanR);

                    bool isMito = (k & 1) == 0;
                    float orgBase = leviathanR * (isMito ? 0.15f : 0.13f);
                    float orgW = isMito ? orgBase * 1.45f : orgBase;
                    float orgY = orgBase * 0.94f;
                    float orgH = orgBase * 0.92f;
                    float tx = -MathF.Sin(orbitAngle);
                    float tz = MathF.Cos(orbitAngle);

                    WriteInstance(
                        buf, outIdx++,
                        tx * orgW, 0f, -tz * orgH, ox,
                        0f, orgY, 0f, oy,
                        tz * orgW, 0f, tx * orgH, oz,
                        isMito ? LeviathanMitoColor : LeviathanVacuoleColor, 1.0f,
                        (randomSeed + frac) % 1f, isMito ? 0.0f : 1.0f, strainNorm, 1.0f);
                }

                // (a) Outer domed translucent gelatinous cytoplasm scaled (R, 0.65 * R, R) at y + 0.45 * R (drawn last for blend_mix)
                if (outIdx < _capacity)
                {
                    float domeY = floorY + 0.45f * leviathanR + bobY * 0.25f;
                    WriteInstance(
                        buf, outIdx++,
                        leviathanR, 0f, 0f, x,
                        0f, 0.65f * leviathanR, 0f, domeY,
                        0f, 0f, leviathanR, z,
                        c, 1.0f,
                        randomSeed, 4.0f, strainNorm, 1.0f);
                }

                if (hasShadowPass && shadowIdx < _shadowCapacity)
                {
                    WriteContactShadow(
                        shadowBuf, shadowIdx++,
                        x + 0.35f * leviathanR, floorY + 0.04f, z + 0.25f * leviathanR,
                        leviathanR * 1.18f, leviathanR * 1.18f, 1f, 0f, 1.0f);
                }
                continue;
            }

            // Inward velocity sparks / cytoplasmic elongation & organic swim heading
            float stretch = 1f;
            float sparkFactor = 0f;
            float swimAngle = randomSeed * MathF.Tau + (use3D ? animTime * (0.35f * (randomSeed - 0.5f)) : 0f);
            float dirX = isBioTier ? MathF.Cos(swimAngle) : 1f;
            float dirZ = isBioTier ? MathF.Sin(swimAngle) : 0f;
            float vSq = b.Velocity.LengthSquared();
            float speedNorm = vSq > 1e-4f ? Math.Clamp(MathF.Sqrt(vSq) / 260f, 0f, 1f) : 0f;
            if (isBioTier && vSq > 4f)
            {
                float invV = 1f / MathF.Sqrt(vSq);
                dirX = b.Velocity.X * invV;
                dirZ = b.Velocity.Y * invV;
            }
            if (sparkRadiusSq > 0f && b.Class != BodyClass.Apex)
            {
                float dx = x - focusPos.X;
                float dz = z - focusPos.Y;
                float dSq = dx * dx + dz * dz;
                if (dSq > 1e-4f && dSq < sparkRadiusSq)
                {
                    float dist = MathF.Sqrt(dSq);
                    float prox = 1f - Math.Clamp((dist - focusHorizon) / Math.Max(sparkRadius - focusHorizon, 1f), 0f, 1f);
                    sparkFactor = Math.Clamp(prox * (0.45f + 0.55f * speedNorm), 0f, 1f);
                    stretch = 1f + sparkFactor * (isBioTier ? 1.85f : 2.6f);
                    if (vSq > 1f)
                    {
                        float invV = 1f / MathF.Sqrt(vSq);
                        dirX = b.Velocity.X * invV;
                        dirZ = b.Velocity.Y * invV;
                    }
                    else
                    {
                        float invD = 1f / dist;
                        dirX = -dz * invD;
                        dirZ = dx * invD;
                    }
                }
            }

            float invRootStretch = 1f / MathF.Sqrt(MathF.Max(0.1f, stretch));
            float sx = MathF.Max(0.1f, baseW * stretch);
            float sy = use3D ? Math.Clamp(baseY * invRootStretch, 0.85f * size, 1.10f * size) : 1f;
            float sz = MathF.Max(0.1f, baseH * invRootStretch);
            float baseHover = use3D ? 0.65f * size : 0.4f;
            float hoverOffset = use3D ? (floorY + baseHover + bobY * 0.35f) : (floorY + baseHover + randomSeed * 2.0f);
            float bodyY = hoverOffset;

            float c0 = use3D ? randomSeed : visualTypeCode;
            float c1 = use3D ? encoded3DType : (isOrbitalTier ? randomSeed : Math.Clamp(MathF.Sqrt(safeMass) * 0.25f, 0.05f, 1.0f));
            float c2 = use3D
                ? Math.Max(sparkFactor, Math.Clamp(Math.Max(speedNorm, b.Strain * 0.35f), 0f, 1f))
                : (isOrbitalTier ? Math.Clamp(b.Strain * 0.5f, 0f, 1f) : Math.Max(sparkFactor, Math.Clamp(b.Strain * 0.35f, 0f, 0.35f)));
            float c3 = use3D ? 1.0f : (isOrbitalTier ? (playerPullThreshold >= b.MassResistance ? 1.0f : 0.0f) : randomSeed);

            bool asModel = drawModels && _models!.Has(b.VisualType);
            float modelStrain = Math.Clamp(MathF.Max(sparkFactor, b.Strain * 0.6f), 0f, 1f);
            float modelStretch = 1f + sparkFactor * 0.8f;
            Vector2 travel = new(b.Velocity.X, b.Velocity.Y);
            if (_world.TierIndex == 2 && b.VisualType == AbyssalVisual.AbyssalBehemoth) travel = new Vector2(x, z); // loose limbs point away from the lair

            if (b.OrbitState == 1 && (uint)b.Anchor < (uint)_world.AttractorCount)
            {
                ref readonly var anchor = ref _world.Attractors[b.Anchor];
                float tiltAngle = 0.65f + (b.Anchor & 3) * 1.1f;
                float axisX = MathF.Cos(tiltAngle);
                float axisZ = MathF.Sin(tiltAngle);
                const float tiltSlope = 0.28f;

                float dx = x - anchor.Position.X;
                float dz = z - anchor.Position.Y;
                float orbitY = (dx * axisX + dz * axisZ) * tiltSlope;
                float anchorFloorY = elevation != null ? MathF.Max(0f, elevation.SampleHeight(anchor.Position)) : 0f;
                bodyY = anchorFloorY + 1.2f + orbitY + (baseHover + bobY * 0.35f) * 0.35f;

                float invN = 1f / MathF.Sqrt(1f + tiltSlope * tiltSlope);
                float nx = -axisX * tiltSlope * invN;
                float ny = invN;
                float nz = -axisZ * tiltSlope * invN;

                float dotTN = dirX * nx + dirZ * nz;
                float tx = dirX - dotTN * nx;
                float ty = -dotTN * ny;
                float tz = dirZ - dotTN * nz;
                float tLenSq = tx * tx + ty * ty + tz * tz;
                if (tLenSq > 1e-6f)
                {
                    float invT = 1f / MathF.Sqrt(tLenSq);
                    tx *= invT; ty *= invT; tz *= invT;
                }
                else
                {
                    tx = 1f; ty = 0f; tz = 0f;
                }

                float zx = ty * nz - tz * ny;
                float zy = tz * nx - tx * nz;
                float zz = tx * ny - ty * nx;

                if (asModel)
                    _models!.Add(b.VisualType, idHash, new Vector3(x, bodyY, z), new Vector3(nx, ny, nz), travel, size, randomSeed, modelStrain, modelStretch);
                else WriteInstance(
                    buf, outIdx++,
                    tx * sx, nx * sy, zx * sz, x,
                    ty * sx, ny * sy, zy * sz, bodyY,
                    tz * sx, nz * sy, zz * sz, z,
                    c, 1.0f,
                    c0, c1, c2, c3);
            }
            else
            {
                if (asModel)
                    _models!.Add(b.VisualType, idHash, new Vector3(x, bodyY, z), Vector3.Up, travel, size, randomSeed, modelStrain, modelStretch);
                else WriteInstance(
                    buf, outIdx++,
                    dirX * sx, 0f, -dirZ * sz, x,
                    0f, sy, 0f, bodyY,
                    dirZ * sx, 0f, dirX * sz, z,
                    c, 1.0f,
                    c0, c1, c2, c3);
            }

            if (hasShadowPass && shadowIdx < _shadowCapacity)
            {
                float heightFade = Math.Clamp(1.0f - MathF.Max(0f, bodyY - floorY - 0.65f * size) * 0.02f, 0.35f, 1.0f);
                WriteContactShadow(
                    shadowBuf, shadowIdx++,
                    x + 0.35f * size, floorY + 0.04f, z + 0.25f * size,
                    sx * 1.25f, sz * 1.25f, dirX, dirZ, heightFade);
            }
        }

        if (drawModels) _models!.End();
        for (int i = outIdx; i < _uploadedCount; i++) System.Array.Clear(buf, i * Stride, Stride);
        _uploadedCount = outIdx;
        _mm.VisibleInstanceCount = outIdx;
        RenderingServer.MultimeshSetBuffer(_mm.GetRid(), buf);

        if (hasShadowPass && _shadowMm != null)
        {
            for (int i = shadowIdx; i < _uploadedShadowCount; i++) System.Array.Clear(shadowBuf, i * Stride, Stride);
            _uploadedShadowCount = shadowIdx;
            _shadowMm.VisibleInstanceCount = shadowIdx;
            RenderingServer.MultimeshSetBuffer(_shadowMm.GetRid(), shadowBuf);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteInstance(
        float[] buf, int idx,
        float m00, float m01, float m02, float tx,
        float m10, float m11, float m12, float ty,
        float m20, float m21, float m22, float tz,
        Color c, float alpha,
        float c0, float c1, float c2, float c3)
    {
        int o = idx * Stride;
        buf[o + 0] = m00; buf[o + 1] = m01; buf[o + 2] = m02; buf[o + 3] = tx;
        buf[o + 4] = m10; buf[o + 5] = m11; buf[o + 6] = m12; buf[o + 7] = ty;
        buf[o + 8] = m20; buf[o + 9] = m21; buf[o + 10] = m22; buf[o + 11] = tz;
        buf[o + 12] = c.R;
        buf[o + 13] = c.G;
        buf[o + 14] = c.B;
        buf[o + 15] = alpha;
        buf[o + 16] = c0;
        buf[o + 17] = c1;
        buf[o + 18] = c2;
        buf[o + 19] = c3;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteContactShadow(
        float[] buf, int idx,
        float x, float y, float z,
        float width, float height,
        float dirX, float dirZ,
        float alpha)
    {
        // QuadMesh lies in local XY (+Z normal); map local X->(dirX,0,dirZ), local Y->(dirZ,0,-dirX), local Z->(0,1,0)
        WriteInstance(
            buf, idx,
            dirX * width, dirZ * height, 0f, x,
            0f, 0f, 1f, y,
            dirZ * width, -dirX * height, 0f, z,
            Colors.Black, alpha,
            0f, 0f, 0f, 1f);
    }
}
