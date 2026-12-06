using System;
using Godot;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>
/// 3D volumetric singularity &amp; Sovereign boss visual:
/// - Lens (RenderPriority = 1): screen-space gravitational lensing quad (`gravitational_lensing.gdshader`).
/// - BiomechanicalCore + ContainmentBubble + OrbitDebris: 3D rotating biomechanical/crystalline core
///   with glowing energy veins inside a refractive Fresnel bubble and orbiting 3D asteroid chunks.
/// - Disk + FunnelMesh (RenderPriority = 2): 3D warped accretion funnel / Abyssal Bio-Sovereign spiral vortex.
/// - CavitationBubbles + SparkWake: zero-allocation pooled MultiMeshInstance3D particles &amp; thruster/slingshot sparks.
/// </summary>
public partial class SingularityVisual : Node3D
{
    // Iridescent Electron-Microscopy Singularity: blazing white-gold spiral core -> electric violet-indigo outer arms
    private static readonly Color PlayerPrimaryColor = new(0.56f, 0.32f, 1.00f);        // Electric Violet-Indigo outer spiral
    private static readonly Color PlayerSecondaryColor = new(1.00f, 0.90f, 0.62f);      // Blazing White-Gold inner accretion core
    private static readonly Color BioPlayerPrimaryColor = new(0.56f, 0.32f, 1.00f);
    private static readonly Color BioPlayerSecondaryColor = new(1.00f, 0.90f, 0.62f);
    private static readonly Color RivalPrimaryColor = new(1.00f, 0.42f, 0.72f);         // Neon Magenta-Crimson
    private static readonly Color RivalSecondaryColor = new(0.28f, 0.92f, 1.00f);       // Electric Cyan

    private const float BaseHorizonUv = 0.0833f;
    private const int MaxBubbles = 192;
    private const int OrbitDebrisCount = 24;
    private const int MaxSparks = 240;

    private static readonly StringName ParamHorizonRadius = "horizon_radius";
    private static readonly StringName ParamStrength = "strength";
    private static readonly StringName ParamChromatic = "chromatic";
    private static readonly StringName ParamRingTint = "ring_tint";
    private static readonly StringName ParamArms = "arms";
    private static readonly StringName ParamSpinSpeed = "spin_speed";
    private static readonly StringName ParamSpinPhase = "spin_phase";
    private static readonly StringName ParamIntensity = "intensity";
    private static readonly StringName ParamDiskPrimaryColor = "disk_primary_color";
    private static readonly StringName ParamDiskSecondaryColor = "disk_secondary_color";
    private static readonly StringName ParamTierIndex = "tier_index";
    private static readonly StringName ParamSurgeStrength = "surge_strength";
    private static readonly StringName ParamJetStrength = "jet_strength";
    private static readonly StringName ParamFunnelDepth = "funnel_depth";
    private static readonly StringName ParamBossMode = "boss_mode";
    private static readonly StringName ParamBossStrain = "boss_strain";
    private static readonly StringName ParamSwirlStrength = "swirl_strength";
    private static readonly StringName ParamRimTint = "rim_tint";
    private static readonly StringName ParamShadowRadiusWorld = "shadow_radius_world";
    private static readonly StringName ParamShadowHeightOffset = "shadow_height_offset";
    private static readonly StringName ParamRimIntensity = "rim_intensity";
    private static readonly StringName ParamVeinColor = "vein_color";
    private static readonly StringName ParamCoreColor = "core_color";

    private struct CavitationBubble
    {
        public float Angle;
        public float Radius;
        public float Height;
        public float RadialVel;
        public float AngularVel;
        public float BuoyancyVel;
        public float Size;
        public float Age;
        public float MaxAge;
        public Color Tint;
    }

    private struct SparkParticle
    {
        public Vector3 Pos;
        public Vector3 Vel;
        public float Length;
        public float Width;
        public float Age;
        public float MaxAge;
        public Color Tint;
    }

    private MeshInstance3D _lens = null!;
    private MeshInstance3D _disk = null!;
    private MeshInstance3D _horizonMesh = null!;
    private MeshInstance3D _funnelMesh = null!;
    private MeshInstance3D _lanceBeam = null!;

    // 3D Biomechanical Core + Containment Bubble + Orbiting Chunks
    private Node3D _bioCoreGroup = null!;
    private MeshInstance3D _coreShellMesh = null!;
    private MeshInstance3D _coreHeartMesh = null!;
    private readonly MeshInstance3D[] _coreRings = new MeshInstance3D[3];
    private MeshInstance3D _containmentBubble = null!;
    private readonly MeshInstance3D[] _haloRings = new MeshInstance3D[3];
    private MultiMeshInstance3D _orbitDebrisMmi = null!;
    private MultiMesh _orbitDebrisMm = null!;

    // Sovereign internal BioticGenerator nodes (exposed during Scale-Rebase Phase 1)
    private readonly MeshInstance3D[] _bioticGenMeshes = new MeshInstance3D[3];

    // Pooled Cavitation & Golden/Cyan Spark Wake
    private MultiMeshInstance3D _cavitationBubbles = null!;
    private MultiMesh _bubbleMultiMesh = null!;
    private MultiMeshInstance3D _sparkWakeMmi = null!;
    private MultiMesh _sparkWakeMm = null!;

    private ShaderMaterial? _lensMat;
    private ShaderMaterial? _diskMat;
    private ShaderMaterial? _funnelMat;
    private ShaderMaterial? _horizonMat;
    private ShaderMaterial? _coreShellMat;
    private ShaderMaterial? _coreHeartMat;
    private ShaderMaterial? _coreRingMat;
    private ShaderMaterial? _bubbleContainmentMat;
    private ShaderMaterial? _haloRingMat;
    private ShaderMaterial? _bioticGenMat;

    private readonly CavitationBubble[] _bubbles = new CavitationBubble[MaxBubbles];
    private int _activeBubbleCount;
    private int _bubbleOverwriteCursor;

    private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];
    private int _activeSparkCount;
    private int _sparkOverwriteCursor;
    private float _sparkEmitAccum;

    private float _prevConsumePulse;
    private int _prevParryTicks;
    private int _prevSurgeTicks;
    private int _prevJetTicks;
    private Vector3 _prevWorldPos;
    private bool _hasPrevPos;
    private bool _hasPrevState;
    private bool _hasSmoothedState;
    private int _prevTierIndex = -1;
    private double _spinPhase;
    private float _smoothHorizon;
    private float _smoothInfluence;
    private float _smoothSpin;
    private float _smoothOrbitCount;
    private float _smoothSurge;
    private float _smoothJet;
    private float _smoothParry;
    private float _smoothConsume;
    private float _smoothSpeed;
    private float _speedBaseline;
    private float _fastHorizon;
    private float _slowHorizon;
    private float _fastOrbit;
    private float _slowOrbit;
    private float _shedCooldown;
    private float _hurlCooldown;
    private float _speedImpulseCooldown;
    private float _bubbleEmitAccum;
    private uint _rngState = 0x9E3779B9u;
    private bool _initialized;

    private Color _primaryColor = PlayerPrimaryColor;
    private Color _secondaryColor = PlayerSecondaryColor;
    private bool _isRival;
    private bool _isBoss;

    private const string HorizonShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_always, cull_back, shadows_disabled, fog_disabled;

uniform vec3 ring_tint : source_color = vec3(0.45, 0.98, 0.92);
uniform float rim_power : hint_range(1.0, 12.0) = 6.2;
uniform float rim_intensity : hint_range(0.0, 6.0) = 2.8;

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float rim = 1.0 - ndotv;
    float einstein_ring = smoothstep(0.56, 0.93, rim);
    float fresnel_boost = pow(rim, max(rim_power * 0.45, 1.5));
    vec3 photon_col = mix(ring_tint, vec3(0.95, 0.99, 1.0), 0.48);
    ALBEDO = photon_col * (einstein_ring * (0.65 + 0.55 * fresnel_boost) * rim_intensity);
    ALPHA = 1.0;
}
";

    private const string BioCoreShellShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_opaque, cull_back, shadows_disabled, fog_disabled;

uniform vec3 vein_color : source_color = vec3(0.18, 0.98, 0.76);
uniform vec3 core_color : source_color = vec3(0.92, 0.28, 1.0);
varying vec3 v_local;

void vertex() {
    v_local = VERTEX;
    float spike = sin(VERTEX.x * 8.5 + TIME * 1.6) * cos(VERTEX.y * 8.5 - TIME * 1.3) * sin(VERTEX.z * 8.5);
    VERTEX += NORMAL * (spike * 0.18);
}

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float fresnel = pow(1.0 - ndotv, 2.5);

    // Biomechanical glowing vein circuit fissures across dark jagged titanium-obsidian shell
    float vein_a = abs(sin(v_local.x * 11.0 + v_local.y * 7.0 + TIME * 1.2));
    float vein_b = abs(cos(v_local.z * 11.0 - v_local.x * 6.0 - TIME * 1.0));
    float vein = exp(-vein_a * vein_a * 42.0) + exp(-vein_b * vein_b * 42.0);

    vec3 L = normalize(vec3(-0.55, 0.78, 0.42));
    vec3 H = normalize(L + V);
    float diff = 0.18 + 0.82 * max(dot(N, L), 0.0);
    float spec = pow(max(dot(N, H), 0.0), 48.0);

    vec3 metal = vec3(0.008, 0.016, 0.034) * diff;
    vec3 glow_veins = vein_color * (vein * 1.45 + fresnel * 0.50);
    vec3 heart_bleed = core_color * pow(ndotv, 22.0) * 1.65;
    ALBEDO = metal + glow_veins + heart_bleed + vec3(0.82, 0.96, 1.0) * spec * 1.15;
    ALPHA = 1.0;
}
";

    private const string ContainmentBubbleShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform vec3 rim_tint : source_color = vec3(0.42, 0.85, 1.0);
uniform vec3 core_color : source_color = vec3(0.68, 0.34, 1.0);

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float rim = pow(1.0 - ndotv, 2.6);
    float outer_rim = smoothstep(0.45, 0.96, 1.0 - ndotv);

    // Subtle glass/gravity refraction of background stars & debris
    vec2 refract_uv = clamp(SCREEN_UV - N.xy * (0.018 * (1.0 - ndotv)), vec2(0.002), vec2(0.998));
    vec3 bg = textureLod(screen_tex, refract_uv, 0.0).rgb;

    vec3 L = normalize(vec3(-0.55, 0.78, 0.42));
    vec3 H = normalize(L + V);
    float spec = pow(max(dot(N, H), 0.0), 64.0);

    vec3 tint_mix = mix(rim_tint, core_color, 0.32 * sin(N.y * 3.0 + TIME * 1.2) + 0.32);
    vec3 col = bg * (1.0 - outer_rim * 0.42) + tint_mix * (rim * 1.15 + outer_rim * 0.32) + vec3(0.92, 0.98, 1.0) * (spec * 1.35);
    float alpha = clamp(0.06 + rim * 0.62 + spec * 0.72, 0.0, 0.86);
    ALBEDO = col;
    ALPHA = alpha;
}
";

    private const string HaloRingShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 ring_tint : source_color = vec3(0.45, 0.75, 1.0);

void fragment() {
    float wave = 0.65 + 0.35 * sin(UV.x * 18.84955 + TIME * 2.2);
    ALBEDO = ring_tint * (0.95 * wave);
    ALPHA = 0.34 * wave;
}
";

    private const string BubbleShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float fresnel = pow(1.0 - ndotv, 2.3);
    vec3 l1 = normalize(vec3(-0.55, 0.78, 0.42));
    vec3 h1 = normalize(l1 + V);
    float spec1 = pow(max(dot(N, h1), 0.0), 64.0);
    vec3 base_col = COLOR.rgb;
    vec3 cyan_rim = mix(base_col, vec3(0.42, 0.98, 1.0), 0.50);
    ALBEDO = cyan_rim * (0.24 + 1.45 * fresnel) + vec3(1.0) * (spec1 * 2.1);
    ALPHA = clamp((0.14 + 0.75 * fresnel + 0.88 * spec1) * COLOR.a, 0.0, 0.96);
}
";

    private const string SparkShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

void fragment() {
    vec2 c = (UV - vec2(0.5)) * 2.0;
    float d_x = abs(c.x);
    float d_y = abs(c.y);
    float core = exp(-d_x * d_x * 3.5) * exp(-d_y * d_y * 12.0);
    ALBEDO = COLOR.rgb * (core * 2.2);
    ALPHA = clamp(core * COLOR.a, 0.0, 1.0);
}
";

    private const string OrbitRockShaderCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, shadows_disabled, fog_disabled;

varying vec4 v_custom;
void vertex() {
    v_custom = INSTANCE_CUSTOM;
    float crag = sin(VERTEX.x * 8.0 + INSTANCE_CUSTOM.x * 14.0) * cos(VERTEX.z * 8.0 + INSTANCE_CUSTOM.y * 11.0);
    VERTEX += NORMAL * (crag * 0.28);
}
void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    vec3 L = normalize(vec3(-0.55, 0.78, 0.42));
    float diff = 0.16 + 0.84 * max(dot(N, L), 0.0);
    float fresnel = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 2.8);
    ALBEDO = COLOR.rgb * diff;
    EMISSION = COLOR.rgb * (v_custom.z * 0.75) + vec3(0.18, 0.62, 0.88) * fresnel * 0.14;
    ROUGHNESS = 0.85;
}
";

    public override void _Ready()
    {
        Init();
    }

    public void Init()
    {
        if (!_initialized)
        {
            _lens = GetNode<MeshInstance3D>("Lens");
            _disk = GetNode<MeshInstance3D>("Disk");
            _lensMat = _lens.MaterialOverride as ShaderMaterial;
            _diskMat = _disk.MaterialOverride as ShaderMaterial;

            _disk.Mesh = new PlaneMesh
            {
                Size = new Vector2(1f, 1f),
                SubdivideWidth = 48,
                SubdivideDepth = 48,
            };

            if (_lensMat != null)
            {
                _lensMat.RenderPriority = 1;
                _lensMat.SetShaderParameter(ParamHorizonRadius, BaseHorizonUv);
                _lensMat.SetShaderParameter(ParamStrength, 0.16f);
                _lensMat.SetShaderParameter(ParamChromatic, 0.008f);
                _lensMat.SetShaderParameter(ParamRingTint, _secondaryColor);
            }

            if (_diskMat != null)
            {
                _diskMat.RenderPriority = 2;
                _diskMat.SetShaderParameter(ParamHorizonRadius, 0.17f);
                _diskMat.SetShaderParameter(ParamArms, 3.0f);
                _diskMat.SetShaderParameter(ParamSpinSpeed, 0.22f);
                _diskMat.SetShaderParameter(ParamSpinPhase, 0.0f);
                _diskMat.SetShaderParameter(ParamIntensity, 2.0f);
                _diskMat.SetShaderParameter(ParamDiskPrimaryColor, _primaryColor);
                _diskMat.SetShaderParameter(ParamDiskSecondaryColor, _secondaryColor);
            }

            // 1. Event Horizon inner sphere (used subtly beneath core)
            _horizonMat = new ShaderMaterial
            {
                Shader = new Shader { Code = HorizonShaderCode },
                RenderPriority = 2,
            };
            _horizonMat.SetShaderParameter(ParamRingTint, _secondaryColor);
            _horizonMesh = new MeshInstance3D
            {
                Name = "HorizonMesh",
                Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 24, Rings = 12 },
                MaterialOverride = _horizonMat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_horizonMesh);

            // 2. 3D Warped Accretion Funnel / Sovereign Spiral Vortex
            Shader funnelShader = ResourceLoader.Exists("res://shaders/accretion_disk_3d.gdshader")
                ? GD.Load<Shader>("res://shaders/accretion_disk_3d.gdshader")
                : GD.Load<Shader>("res://shaders/accretion_disk.gdshader");
            _funnelMat = new ShaderMaterial
            {
                Shader = funnelShader,
                RenderPriority = 2,
            };
            _funnelMat.SetShaderParameter(ParamDiskPrimaryColor, _primaryColor);
            _funnelMat.SetShaderParameter(ParamDiskSecondaryColor, _secondaryColor);
            _funnelMat.SetShaderParameter(ParamHorizonRadius, BaseHorizonUv);
            _funnelMat.SetShaderParameter(ParamSpinSpeed, 0.22f);
            _funnelMat.SetShaderParameter(ParamSpinPhase, 0.0f);
            _funnelMat.SetShaderParameter(ParamArms, 3.0f);
            _funnelMat.SetShaderParameter(ParamIntensity, 2.0f);
            _funnelMat.SetShaderParameter(ParamTierIndex, 1.0f);
            _funnelMat.SetShaderParameter(ParamSurgeStrength, 0.0f);
            _funnelMat.SetShaderParameter(ParamJetStrength, 0.0f);
            _funnelMat.SetShaderParameter(ParamFunnelDepth, 0.55f);
            _funnelMat.SetShaderParameter(ParamBossMode, 0.0f);
            _funnelMat.SetShaderParameter(ParamBossStrain, 0.0f);

            _funnelMesh = new MeshInstance3D
            {
                Name = "FunnelMesh",
                Mesh = new PlaneMesh { Size = new Vector2(1f, 1f), SubdivideWidth = 48, SubdivideDepth = 48 },
                MaterialOverride = _funnelMat,
                Rotation = new Vector3(0.10f, 0f, -0.06f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_funnelMesh);

            // 3. 3D Biomechanical Core Assembly + Refractive Containment Bubble + Orbiting Rocks
            _bioCoreGroup = new Node3D { Name = "BioCoreGroup" };
            AddChild(_bioCoreGroup);

            _coreShellMat = new ShaderMaterial { Shader = new Shader { Code = BioCoreShellShaderCode }, RenderPriority = 2 };
            _coreShellMesh = new MeshInstance3D
            {
                Name = "CoreShell",
                Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 14, Rings = 8 },
                MaterialOverride = _coreShellMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _bioCoreGroup.AddChild(_coreShellMesh);

            _coreHeartMat = new ShaderMaterial { Shader = new Shader { Code = HaloRingShaderCode }, RenderPriority = 2 };
            _coreHeartMesh = new MeshInstance3D
            {
                Name = "CoreHeart",
                Mesh = new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = _coreHeartMat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _bioCoreGroup.AddChild(_coreHeartMesh);

            _coreRingMat = new ShaderMaterial { Shader = new Shader { Code = HaloRingShaderCode }, RenderPriority = 2 };
            for (int r = 0; r < 3; r++)
            {
                _coreRings[r] = new MeshInstance3D
                {
                    Name = $"CoreVeinRing{r}",
                    Mesh = new TorusMesh { InnerRadius = 1.14f, OuterRadius = 1.18f, Rings = 28, RingSegments = 6 },
                    MaterialOverride = _coreRingMat,
                    Rotation = new Vector3(0.75f * r, 0.9f * r, 0.55f * (r + 1)),
                    Visible = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                _bioCoreGroup.AddChild(_coreRings[r]);
            }

            _bubbleContainmentMat = new ShaderMaterial { Shader = new Shader { Code = ContainmentBubbleShaderCode }, RenderPriority = 3 };
            _containmentBubble = new MeshInstance3D
            {
                Name = "ContainmentBubble",
                Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 28, Rings = 16 },
                MaterialOverride = _bubbleContainmentMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_containmentBubble);

            _haloRingMat = new ShaderMaterial { Shader = new Shader { Code = HaloRingShaderCode }, RenderPriority = 2 };
            for (int h = 0; h < 3; h++)
            {
                _haloRings[h] = new MeshInstance3D
                {
                    Name = $"HaloRing{h}",
                    Mesh = new TorusMesh { InnerRadius = 0.994f, OuterRadius = 1.002f, Rings = 48, RingSegments = 6 },
                    MaterialOverride = _haloRingMat,
                    Rotation = new Vector3(0.45f + 0.35f * h, 0.6f * h, -0.35f + 0.42f * h),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(_haloRings[h]);
            }

            var rockMat = new ShaderMaterial { Shader = new Shader { Code = OrbitRockShaderCode }, RenderPriority = 2 };
            _orbitDebrisMm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                InstanceCount = OrbitDebrisCount,
                VisibleInstanceCount = OrbitDebrisCount,
                Mesh = new SphereMesh { Radius = 1.0f, Height = 1.65f, RadialSegments = 6, Rings = 4 },
            };
            _orbitDebrisMmi = new MultiMeshInstance3D
            {
                Name = "OrbitDebris",
                Multimesh = _orbitDebrisMm,
                MaterialOverride = rockMat,
                CustomAabb = new Aabb(new Vector3(-300f, -150f, -300f), new Vector3(600f, 300f, 600f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_orbitDebrisMmi);

            // 4. Sovereign BioticGenerator Weak-Point Nodes (for Scale-Rebase Phase 1)
            _bioticGenMat = new ShaderMaterial { Shader = new Shader { Code = HaloRingShaderCode }, RenderPriority = 3 };
            _bioticGenMat.SetShaderParameter(ParamRingTint, new Color(0.62f, 0.22f, 0.95f));
            for (int g = 0; g < 3; g++)
            {
                _bioticGenMeshes[g] = new MeshInstance3D
                {
                    Name = $"BioticGen{g}",
                    Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 14, Rings = 8 },
                    MaterialOverride = _bioticGenMat,
                    Visible = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                AddChild(_bioticGenMeshes[g]);
            }

            // 5. Quasar Jet Lance Beam
            var lanceShader = GD.Load<Shader>("res://shaders/quasar_jet.gdshader");
            var lanceMat = new ShaderMaterial { Shader = lanceShader, RenderPriority = 2 };
            lanceMat.SetShaderParameter("core_color", new Color(1.0f, 0.98f, 1.0f));
            lanceMat.SetShaderParameter("edge_color", new Color(0.28f, 0.72f, 1.0f));
            lanceMat.SetShaderParameter("intensity", 3.2f);
            _lanceBeam = new MeshInstance3D
            {
                Name = "LanceBeam",
                Mesh = new PlaneMesh { Size = new Vector2(580f, 52f) },
                MaterialOverride = lanceMat,
                Visible = false,
            };
            AddChild(_lanceBeam);

            // 6. Pooled Cavitation Bubbles
            var bubbleMat = new ShaderMaterial { Shader = new Shader { Code = BubbleShaderCode }, RenderPriority = 2 };
            _bubbleMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = MaxBubbles,
                VisibleInstanceCount = 0,
                Mesh = new SphereMesh { Radius = 1.0f, Height = 2.0f, RadialSegments = 14, Rings = 8 },
            };
            _cavitationBubbles = new MultiMeshInstance3D
            {
                Name = "CavitationBubbles",
                Multimesh = _bubbleMultiMesh,
                MaterialOverride = bubbleMat,
                CustomAabb = new Aabb(new Vector3(-350f, -80f, -350f), new Vector3(700f, 600f, 700f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_cavitationBubbles);

            // 7. Pooled Blazing Golden-Orange / Cyan Spark Wake
            var sparkMat = new ShaderMaterial { Shader = new Shader { Code = SparkShaderCode }, RenderPriority = 3 };
            _sparkWakeMm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = MaxSparks,
                VisibleInstanceCount = 0,
                Mesh = new PlaneMesh { Size = new Vector2(1f, 1f) },
            };
            _sparkWakeMmi = new MultiMeshInstance3D
            {
                Name = "SparkWake",
                Multimesh = _sparkWakeMm,
                MaterialOverride = sparkMat,
                CustomAabb = new Aabb(new Vector3(-450f, -150f, -450f), new Vector3(900f, 300f, 900f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_sparkWakeMmi);

            _initialized = true;
        }

        _activeBubbleCount = 0;
        _bubbleOverwriteCursor = 0;
        _activeSparkCount = 0;
        _sparkOverwriteCursor = 0;
        _sparkEmitAccum = 0f;
        _prevConsumePulse = 0f;
        _prevParryTicks = 0;
        _prevSurgeTicks = 0;
        _prevJetTicks = 0;
        _prevWorldPos = Vector3.Zero;
        _hasPrevPos = false;
        _hasPrevState = false;
        _hasSmoothedState = false;
        _prevTierIndex = -1;
        _spinPhase = 0.0;
        _smoothHorizon = 0f;
        _smoothInfluence = 0f;
        _smoothSpin = 0f;
        _smoothOrbitCount = 0f;
        _smoothSurge = 0f;
        _smoothJet = 0f;
        _smoothParry = 0f;
        _smoothConsume = 0f;
        _smoothSpeed = 0f;
        _speedBaseline = 0f;
        _fastHorizon = 0f;
        _slowHorizon = 0f;
        _fastOrbit = 0f;
        _slowOrbit = 0f;
        _shedCooldown = 0f;
        _hurlCooldown = 0f;
        _speedImpulseCooldown = 0f;
        _bubbleEmitAccum = 0f;
        if (_bubbleMultiMesh != null) _bubbleMultiMesh.VisibleInstanceCount = 0;
        if (_sparkWakeMm != null) _sparkWakeMm.VisibleInstanceCount = 0;
    }

    public void SetArchetype(Archetype a, bool rival)
    {
        _isRival = rival;
        _isBoss = false;
        if (rival)
        {
            _primaryColor = RivalPrimaryColor;
            _secondaryColor = RivalSecondaryColor;
        }
        else
        {
            _primaryColor = PlayerPrimaryColor;
            _secondaryColor = PlayerSecondaryColor;
        }

        if (_bioCoreGroup != null) _bioCoreGroup.Visible = rival;
        if (_containmentBubble != null) _containmentBubble.Visible = rival;
        if (_orbitDebrisMmi != null) _orbitDebrisMmi.Visible = true;
        for (int h = 0; h < _haloRings.Length; h++)
        {
            if (_haloRings[h] != null) _haloRings[h].Visible = false;
        }
        for (int g = 0; g < _bioticGenMeshes.Length; g++)
        {
            if (_bioticGenMeshes[g] != null) _bioticGenMeshes[g].Visible = false;
        }
        if (_horizonMesh != null) _horizonMesh.Visible = !rival;
        if (_funnelMesh != null) _funnelMesh.Visible = !rival;
        if (_disk != null) _disk.Visible = false;

        _coreShellMat?.SetShaderParameter(ParamVeinColor, rival ? new Color(0.28f, 0.96f, 0.56f) : new Color(1.00f, 0.88f, 0.54f));
        _coreShellMat?.SetShaderParameter(ParamCoreColor, rival ? new Color(1.0f, 0.42f, 0.72f) : new Color(0.56f, 0.32f, 1.0f));
        _coreHeartMat?.SetShaderParameter(ParamRingTint, rival ? new Color(1.0f, 0.52f, 0.82f) : new Color(1.00f, 0.92f, 0.68f));
        _coreRingMat?.SetShaderParameter(ParamRingTint, rival ? new Color(0.32f, 0.96f, 0.92f) : new Color(0.66f, 0.48f, 1.0f));
        _bubbleContainmentMat?.SetShaderParameter(ParamRimTint, rival ? new Color(0.24f, 0.88f, 1.0f) : new Color(0.64f, 0.44f, 1.0f));
        _bubbleContainmentMat?.SetShaderParameter(ParamCoreColor, rival ? new Color(0.76f, 0.24f, 0.92f) : new Color(1.00f, 0.86f, 0.52f));
        _haloRingMat?.SetShaderParameter(ParamRingTint, new Color(0.68f, 0.54f, 1.0f));

        _diskMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _lensMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _funnelMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _lensMat?.SetShaderParameter(ParamRingTint, _secondaryColor);
    }

    public void SetBossMode(bool isBoss)
    {
        _isBoss = isBoss;
        float bm = isBoss ? 1.0f : 0.0f;
        _diskMat?.SetShaderParameter(ParamBossMode, bm);
        _lensMat?.SetShaderParameter(ParamBossMode, bm);
        _funnelMat?.SetShaderParameter(ParamBossMode, bm);
        if (_horizonMesh != null) _horizonMesh.Visible = false;
        if (_bioCoreGroup != null) _bioCoreGroup.Visible = !isBoss;
        if (_containmentBubble != null) _containmentBubble.Visible = !isBoss;
        if (_orbitDebrisMmi != null) _orbitDebrisMmi.Visible = !isBoss;
        for (int h = 0; h < _haloRings.Length; h++)
        {
            if (_haloRings[h] != null) _haloRings[h].Visible = !isBoss && !_isRival;
        }
        if (_disk != null) _disk.Visible = false;
        if (_funnelMesh != null) _funnelMesh.Visible = isBoss;
        if (isBoss && _lanceBeam != null) _lanceBeam.Visible = false;
    }

    private static float DampFactor(float k, float dt) => dt > 0f ? 1f - MathF.Exp(-k * dt) : 0f;

    public void UpdateMitoticBossVisual(Vector3 pos, float diameter, float strain)
    {
        UpdateSovereignVisual(pos, diameter, strain, subScaleMode: 0, integrity: 1.0f);
    }

    public void UpdateSovereignVisual(Vector3 pos, float diameter, float strain, byte subScaleMode, float integrity, float frameDt = -1f)
    {
        if (!_isBoss) SetBossMode(true);
        Position = pos;
        if (_lanceBeam != null) _lanceBeam.Visible = false;
        float dt = frameDt >= 0f ? Mathf.Min(frameDt, 0.05f) : Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);
        _spinPhase += (0.55 + strain * 0.45) * dt;

        float bossR = MathF.Max(diameter * 0.5f, 1.0f);
        float lensDia = diameter * 1.38f;
        _lens.Scale = new Vector3(lensDia, 1f, lensDia);
        _disk.Scale = new Vector3(diameter, 1f, diameter);
        _funnelMesh.Scale = new Vector3(diameter * 0.96f, 1f, diameter * 0.96f);
        _lens.Position = new Vector3(0f, 1.8f, 0f);
        _disk.Position = new Vector3(0f, 2.5f, 0f);
        _funnelMesh.Position = new Vector3(0f, 2.2f, 0f);

        _diskMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _diskMat?.SetShaderParameter(ParamBossStrain, strain);
        _diskMat?.SetShaderParameter(ParamTierIndex, 3.0f);
        _diskMat?.SetShaderParameter(ParamSpinSpeed, 0.55f);
        _diskMat?.SetShaderParameter(ParamSpinPhase, (float)_spinPhase);
        _diskMat?.SetShaderParameter(ParamShadowRadiusWorld, 0.0f);

        _funnelMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _funnelMat?.SetShaderParameter(ParamBossStrain, strain);
        _funnelMat?.SetShaderParameter(ParamTierIndex, 3.0f);
        _funnelMat?.SetShaderParameter(ParamHorizonRadius, 0.14f);
        _funnelMat?.SetShaderParameter(ParamSpinSpeed, 0.55f);
        _funnelMat?.SetShaderParameter(ParamSpinPhase, (float)_spinPhase);
        _funnelMat?.SetShaderParameter(ParamShadowRadiusWorld, 0.0f);
        _funnelMat?.SetShaderParameter(ParamFunnelDepth, bossR * 0.18f);

        _lensMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _lensMat?.SetShaderParameter(ParamTierIndex, 3.0f);
        _lensMat?.SetShaderParameter(ParamSwirlStrength, subScaleMode > 0 ? 0.55f : 0.35f);

        // Show 3 glowing internal BioticGenerator nodes during Scale-Rebase Micro-Implosion (subScaleMode == 1)
        float t = Time.GetTicksMsec() * 0.001f;
        bool showNodes = subScaleMode == 1;
        for (int g = 0; g < 3; g++)
        {
            var node = _bioticGenMeshes[g];
            if (node == null) continue;
            node.Visible = showNodes;
            if (showNodes)
            {
                float ang = t * 1.4f + g * (MathF.Tau / 3f);
                float rad = bossR * 0.34f;
                node.Position = new Vector3(MathF.Cos(ang) * rad, 3.2f, MathF.Sin(ang) * rad);
                float ns = bossR * 0.022f * (1f + 0.15f * MathF.Sin(t * 4f + g));
                node.Scale = new Vector3(ns, ns, ns);
            }
        }

        EmitBossOrganelles(dt, bossR, strain);
        UpdateBubbles(dt, bossR * 0.30f);
        UpdateSparks(dt);
    }

    public void UpdateVisual(Vector3 pos, float horizonRadius, float spin, int surgeTicks = 0, int jetTicks = 0, float influenceRadius = 0f, float consumePulse = 0f, System.Numerics.Vector2 lanceDir = default, int orbitCount = 0, int phaseParryTicks = 0, int tierIndex = 1, float frameDt = -1f)
    {
        if (_isBoss) SetBossMode(false);
        Position = pos;
        float dt = frameDt >= 0f ? Mathf.Min(frameDt, 0.05f) : Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);

        float rawHorizon = MathF.Max(horizonRadius, 0.1f);
        float rawInfluence = MathF.Max(influenceRadius, 0f);
        float rawSurge = surgeTicks > 0 ? Mathf.Clamp(surgeTicks / 90f, 0f, 1f) : 0f;
        float rawJet = jetTicks > 0 ? Mathf.Clamp(jetTicks / 180f, 0f, 1f) : 0f;
        float rawParry = phaseParryTicks > 0 ? Mathf.Clamp(phaseParryTicks / 18f, 0.35f, 1f) : 0f;
        float rawOrbit = Math.Max(orbitCount, 0);
        float rawConsume = MathF.Max(consumePulse, 0f);

        bool tierChanged = _hasSmoothedState && tierIndex != _prevTierIndex;
        if (!_hasSmoothedState)
        {
            _smoothHorizon = rawHorizon;
            _smoothInfluence = rawInfluence;
            _smoothSpin = spin;
            _smoothOrbitCount = rawOrbit;
            _smoothSurge = rawSurge;
            _smoothJet = rawJet;
            _smoothParry = rawParry;
            _smoothConsume = rawConsume;
            _fastHorizon = rawHorizon;
            _slowHorizon = rawHorizon;
            _fastOrbit = rawOrbit;
            _slowOrbit = rawOrbit;
            _hasSmoothedState = true;
        }
        else
        {
            _smoothHorizon = Mathf.Lerp(_smoothHorizon, rawHorizon, DampFactor(14f, dt));
            _smoothInfluence = Mathf.Lerp(_smoothInfluence, rawInfluence, DampFactor(10f, dt));
            _smoothSpin = Mathf.Lerp(_smoothSpin, spin, DampFactor(8f, dt));
            _smoothOrbitCount = Mathf.Lerp(_smoothOrbitCount, rawOrbit, DampFactor(8f, dt));
            _smoothSurge = Mathf.Lerp(_smoothSurge, rawSurge, DampFactor(12f, dt));
            _smoothJet = Mathf.Lerp(_smoothJet, rawJet, DampFactor(12f, dt));
            _smoothParry = Mathf.Lerp(_smoothParry, rawParry, DampFactor(14f, dt));
            _smoothConsume = Mathf.Lerp(_smoothConsume, rawConsume, DampFactor(18f, dt));
        }

        if (tierChanged)
        {
            _fastHorizon = rawHorizon;
            _slowHorizon = rawHorizon;
            _fastOrbit = rawOrbit;
            _slowOrbit = rawOrbit;
            _hasPrevPos = false;
            _hasPrevState = false;
            _smoothSpeed = 0f;
            _speedBaseline = 0f;
        }
        _prevTierIndex = tierIndex;

        float sHorizon = MathF.Max(_smoothHorizon, 0.1f);
        float sInfluence = _smoothInfluence;
        float sSurge = _smoothSurge;
        float sJet = _smoothJet;
        float sConsume = _smoothConsume;

        float effectiveSpin = (0.45f + MathF.Min(MathF.Abs(_smoothSpin), 20f) * 0.03f) * (1f + sSurge * 0.6f + sJet * 1.4f);
        _spinPhase += effectiveSpin * dt;

        // Size the 3D Biomechanical Core, Refractive Containment Bubble & Orbiting Debris
        float bubbleR = MathF.Max(sHorizon * (_isRival ? 2.4f : 2.9f), _isRival ? 36f : 44f) * (1f + 0.16f * sSurge + 0.06f * sConsume);
        float coreR = bubbleR * (_isRival ? 0.34f : 0.42f);
        float elev = coreR * 0.45f;

        _bioCoreGroup.Visible = true;
        _bioCoreGroup.Position = new Vector3(0f, elev, 0f);
        _bioCoreGroup.Scale = Vector3.One * coreR;
        _bioCoreGroup.Rotation = new Vector3((float)_spinPhase * 0.42f, (float)_spinPhase * 0.85f, (float)_spinPhase * 0.28f);

        for (int r = 0; r < _coreRings.Length; r++)
        {
            _coreRings[r].RotateY((0.8f + r * 0.35f) * dt);
            _coreRings[r].RotateX((0.4f - r * 0.25f) * dt);
        }

        _containmentBubble.Visible = true;
        _containmentBubble.Position = new Vector3(0f, elev, 0f);
        _containmentBubble.Scale = Vector3.One * bubbleR;

        // Faint concentric orbital halo rings around player Core_Alpha
        for (int h = 0; h < _haloRings.Length; h++)
        {
            var hr = _haloRings[h];
            hr.Visible = !_isRival;
            if (!_isRival)
            {
                float ringR = bubbleR * (1.06f + h * 0.10f);
                hr.Position = new Vector3(0f, elev, 0f);
                hr.Scale = new Vector3(ringR, ringR, ringR);
                hr.RotateY((0.28f + h * 0.14f) * dt * ((h & 1) == 0 ? 1f : -1f));
            }
        }

        // Update orbiting 3D asteroid/debris chunks around core inside containment bubble
        UpdateOrbitDebris(bubbleR, coreR, elev, (float)_spinPhase);

        // Subtle lensing behind containment bubble
        float lensSize = bubbleR * 2.5f;
        _lens.Scale = new Vector3(lensSize, 1f, lensSize);
        _lens.Position = new Vector3(0f, elev, 0f);
        _lensMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _lensMat?.SetShaderParameter(ParamTierIndex, (float)tierIndex);
        _lensMat?.SetShaderParameter(ParamHorizonRadius, 0.045f);
        _lensMat?.SetShaderParameter(ParamStrength, 0.12f + sSurge * 0.10f);
        _lensMat?.SetShaderParameter(ParamChromatic, 0.008f + sConsume * 0.004f);
        _lensMat?.SetShaderParameter(ParamRingTint, _secondaryColor);

        if (jetTicks > 0)
        {
            float lenSq = lanceDir.LengthSquared();
            var dir = lenSq > 1e-6f ? lanceDir / MathF.Sqrt(lenSq) : new System.Numerics.Vector2(1f, 0f);
            _lanceBeam.Visible = true;
            _lanceBeam.Rotation = new Vector3(0f, MathF.Atan2(-dir.Y, dir.X), 0f);
            _lanceBeam.Position = new Vector3(dir.X * 290f, 0.5f, dir.Y * 290f);
        }
        else
        {
            _lanceBeam.Visible = false;
        }

        // Compute movement speed & direction for spark wake
        float moveSpeed = _smoothSpeed;
        Vector3 moveDir = _isRival ? new Vector3(0.75f, 0f, -0.66f) : new Vector3(1f, 0f, 0f);
        bool speedImpulse = false;
        if (_speedImpulseCooldown > 0f) _speedImpulseCooldown = MathF.Max(0f, _speedImpulseCooldown - dt);
        if (_hasPrevPos && dt > 1e-5f)
        {
            Vector3 delta = pos - _prevWorldPos;
            float dist = delta.Length();
            if (dist < rawHorizon * 24f)
            {
                float instantSpeed = dist / dt;
                _smoothSpeed = Mathf.Lerp(_smoothSpeed, instantSpeed, DampFactor(14f, dt));
                _speedBaseline = Mathf.Lerp(_speedBaseline, _smoothSpeed, DampFactor(4f, dt));
                moveSpeed = _smoothSpeed;
                if (dist > 0.05f) moveDir = delta / dist;
                if (_speedImpulseCooldown <= 0f && _smoothSpeed > _speedBaseline + sHorizon * 10f && _smoothSpeed > sHorizon * 12f)
                {
                    speedImpulse = true;
                    _speedImpulseCooldown = 0.30f;
                }
            }
            else
            {
                _smoothSpeed = 0f;
                _speedBaseline = 0f;
            }
        }
        else if (!_hasPrevPos)
        {
            _smoothSpeed = 0f;
            _speedBaseline = 0f;
        }
        _prevWorldPos = pos;
        _hasPrevPos = true;

        EmitSparkWake(dt, bubbleR, elev, moveDir, moveSpeed);
        UpdateSparks(dt);
        EmitCavitationBubbles(dt, sHorizon, rawHorizon, elev, sInfluence, effectiveSpin, moveSpeed, speedImpulse, surgeTicks, jetTicks, rawConsume, orbitCount, phaseParryTicks, tierIndex, lanceDir, _secondaryColor);
        UpdateBubbles(dt, sHorizon);
    }

    private void UpdateOrbitDebris(float bubbleR, float coreR, float elev, float phase)
    {
        if (_orbitDebrisMm == null) return;
        for (int i = 0; i < OrbitDebrisCount; i++)
        {
            float frac = i / (float)OrbitDebrisCount;
            float seed = ((i * 73 + 19) % 97) / 97f;
            float orbitR = Mathf.Lerp(coreR * 1.45f, bubbleR * 0.94f, seed);
            float ang = frac * MathF.Tau + phase * (0.55f + seed * 0.65f) * ((i & 1) == 0 ? 1f : -0.75f);
            float tilt = (seed - 0.5f) * 0.95f;

            float x = MathF.Cos(ang) * orbitR;
            float z = MathF.Sin(ang) * orbitR * MathF.Cos(tilt);
            float y = elev + MathF.Sin(ang) * orbitR * MathF.Sin(tilt) * 0.55f;

            float sz = bubbleR * Mathf.Lerp(0.055f, 0.125f, (i * 37 % 17) / 16f);
            float rot = phase * (1.2f + seed) + i;
            var basis = Basis.FromEuler(new Vector3(rot * 0.6f, rot, rot * 0.4f)).Scaled(new Vector3(sz, sz * 0.78f, sz * 0.92f));
            _orbitDebrisMm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(x, y, z)));

            // Faceted diamond-blue, white-gold, and lavender crystalline debris spiraling around the vortex
            Color rockCol = (i % 3 == 0)
                ? (_isRival ? new Color(0.28f, 0.92f, 1.00f) : new Color(0.76f, 0.92f, 1.00f))
                : ((i % 3 == 1) ? new Color(0.96f, 0.96f, 1.00f) : new Color(0.74f, 0.54f, 1.00f));
            float emissiveAmt = (i % 2 == 0) ? 0.92f : 0.62f;
            _orbitDebrisMm.SetInstanceColor(i, rockCol);
            _orbitDebrisMm.SetInstanceCustomData(i, new Color(seed, frac, emissiveAmt, 1f));
        }
        _orbitDebrisMm.VisibleInstanceCount = OrbitDebrisCount;
    }

    private void EmitSparkWake(float dt, float bubbleR, float elev, Vector3 moveDir, float moveSpeed)
    {
        // P2: Orbit_Nexus always emits a blazing golden-orange slingshot spark wake; Core_Alpha emits subtle cyan/violet sparks
        float emitRate = _isRival ? (160f + MathF.Min(moveSpeed * 0.45f, 80f)) : (22f + MathF.Min(moveSpeed * 0.15f, 30f));
        _sparkEmitAccum += emitRate * dt;
        int toSpawn = (int)_sparkEmitAccum;
        if (toSpawn <= 0) return;
        _sparkEmitAccum -= toSpawn;
        if (toSpawn > 24) toSpawn = 24;

        Vector3 backDir = _isRival
            ? new Vector3(-0.62f, -0.05f, 0.78f).Normalized()
            : -moveDir.Normalized();
        if (backDir.LengthSquared() < 1e-4f) backDir = new Vector3(-0.7f, 0f, 0.7f);
        Vector3 side = new(-backDir.Z, 0f, backDir.X);

        for (int i = 0; i < toSpawn; i++)
        {
            float spread = (NextFloat() - 0.5f) * (_isRival ? 0.56f : 0.45f);
            float vertSpread = (NextFloat() - 0.5f) * 0.12f;
            Vector3 dir = (backDir + side * spread + new Vector3(0f, vertSpread, 0f)).Normalized();
            float speed = bubbleR * (_isRival ? (3.2f + NextFloat() * 3.4f) : (1.5f + NextFloat() * 1.4f));
            Vector3 spawnPos = new Vector3(0f, elev, 0f) + backDir * (bubbleR * 0.15f) + side * ((NextFloat() - 0.5f) * bubbleR * 0.42f);

            Color col = _isRival
                ? (NextFloat() < 0.60f ? new Color(1.0f, 0.52f, 0.10f, 1.0f) : new Color(1.0f, 0.88f, 0.34f, 1.0f))
                : (NextFloat() < 0.6f ? new Color(0.24f, 0.92f, 1.0f, 0.80f) : new Color(0.70f, 0.38f, 1.0f, 0.75f));

            int idx = _activeSparkCount < MaxSparks ? _activeSparkCount++ : _sparkOverwriteCursor;
            if (_activeSparkCount == MaxSparks) _sparkOverwriteCursor = (_sparkOverwriteCursor + 1) % MaxSparks;

            _sparks[idx] = new SparkParticle
            {
                Pos = spawnPos,
                Vel = dir * speed,
                Length = bubbleR * (_isRival ? (0.48f + NextFloat() * 0.75f) : (0.18f + NextFloat() * 0.25f)),
                Width = bubbleR * (_isRival ? 0.085f : 0.036f),
                Age = 0f,
                MaxAge = _isRival ? (0.72f + NextFloat() * 0.55f) : (0.35f + NextFloat() * 0.30f),
                Tint = col,
            };
        }
    }

    private void UpdateSparks(float dt)
    {
        if (_sparkWakeMm == null) return;
        int i = 0;
        while (i < _activeSparkCount)
        {
            ref SparkParticle sp = ref _sparks[i];
            sp.Age += dt;
            if (sp.Age >= sp.MaxAge)
            {
                _activeSparkCount--;
                if (i < _activeSparkCount) _sparks[i] = _sparks[_activeSparkCount];
                continue;
            }
            sp.Pos += sp.Vel * dt;
            sp.Vel *= 1f - 0.65f * dt;

            float life = sp.Age / sp.MaxAge;
            float fade = (1f - life) * Mathf.SmoothStep(0f, 0.12f, life);
            Vector3 dir = sp.Vel.LengthSquared() > 1e-4f ? sp.Vel.Normalized() : Vector3.Right;
            Vector3 up = Vector3.Up;
            Vector3 side = dir.Cross(up);
            if (side.LengthSquared() < 1e-4f) side = Vector3.Forward;
            else side = side.Normalized();

            float curLen = sp.Length * (0.7f + 0.6f * (1f - life));
            float curW = sp.Width * (0.65f + 0.35f * (1f - life));
            // PlaneMesh lies in local XZ: X along spark velocity, Z across width
            var basis = new Basis(dir * curLen, up, side * curW);
            _sparkWakeMm.SetInstanceTransform(i, new Transform3D(basis, sp.Pos));
            _sparkWakeMm.SetInstanceColor(i, new Color(sp.Tint.R, sp.Tint.G, sp.Tint.B, sp.Tint.A * fade));
            i++;
        }
        _sparkWakeMm.VisibleInstanceCount = _activeSparkCount;
    }

    private void EmitBossOrganelles(float dt, float bossRadius, float strain)
    {
        float emitRate = 18.0f + strain * 22.0f;
        _bubbleEmitAccum += emitRate * dt;
        int toSpawn = (int)_bubbleEmitAccum;
        if (toSpawn <= 0) return;

        _bubbleEmitAccum -= toSpawn;
        if (toSpawn > 8) toSpawn = 8;

        Color tealTint = new(0.24f, 0.96f, 0.92f);
        Color violetTint = new(0.78f, 0.36f, 1.00f);
        for (int i = 0; i < toSpawn; i++)
        {
            float ang = NextFloat() * MathF.Tau;
            float r = bossRadius * (0.28f + NextFloat() * 0.56f);
            float h = bossRadius * (0.04f + NextFloat() * 0.14f);
            Color tint = (i & 1) == 0 ? tealTint : violetTint;
            SpawnBubble(ang, r, h, -0.18f * bossRadius, (1.8f + NextFloat() * 2.2f) * ((i & 1) == 0 ? 1f : -1f),
                bossRadius * (0.25f + NextFloat() * 0.35f), bossRadius * (0.03f + NextFloat() * 0.04f), 0.55f + NextFloat() * 0.45f, tint);
        }
    }

    private void EmitCavitationBubbles(
        float dt, float horizonRadius, float rawHorizonRadius, float horizonElevation, float influenceRadius,
        float spin, float moveSpeed, bool speedImpulse, int surgeTicks, int jetTicks, float consumePulse,
        int orbitCount, int phaseParryTicks, int tierIndex, System.Numerics.Vector2 lanceDir, Color tint)
    {
        float spinSign = spin >= 0f ? 1f : -1f;
        if (_shedCooldown > 0f) _shedCooldown = MathF.Max(0f, _shedCooldown - dt);
        if (_hurlCooldown > 0f) _hurlCooldown = MathF.Max(0f, _hurlCooldown - dt);
        _fastHorizon = Mathf.Lerp(_fastHorizon, rawHorizonRadius, DampFactor(16f, dt));
        _slowHorizon = Mathf.Lerp(_slowHorizon, rawHorizonRadius, DampFactor(4f, dt));
        _fastOrbit = Mathf.Lerp(_fastOrbit, orbitCount, DampFactor(16f, dt));
        _slowOrbit = Mathf.Lerp(_slowOrbit, orbitCount, DampFactor(4f, dt));

        if (consumePulse > _prevConsumePulse + 0.02f)
        {
            for (int i = 0; i < 8; i++)
            {
                SpawnBubble(NextFloat() * MathF.Tau, horizonRadius * (1.2f + NextFloat() * 0.8f), horizonElevation,
                    -0.75f * horizonRadius, (3.2f + NextFloat() * 2.5f) * spinSign, horizonRadius * 2.5f,
                    horizonRadius * (0.10f + NextFloat() * 0.14f), 0.45f + NextFloat() * 0.3f, tint);
            }
        }

        if (surgeTicks > _prevSurgeTicks && surgeTicks > 0)
        {
            for (int i = 0; i < 14; i++)
            {
                SpawnBubble((i / 14f) * MathF.Tau, horizonRadius * 1.8f, horizonElevation,
                    -1.1f * horizonRadius, 4.4f * spinSign, horizonRadius * 3.0f,
                    horizonRadius * 0.14f, 0.5f, tint);
            }
        }

        _prevConsumePulse = consumePulse;
        _prevParryTicks = phaseParryTicks;
        _prevSurgeTicks = surgeTicks;
        _prevJetTicks = jetTicks;
        _hasPrevState = true;

        float emitRate = 6.0f + Mathf.Clamp(moveSpeed / MathF.Max(horizonRadius * 1.5f, 1f), 0f, 3f) * 8f;
        _bubbleEmitAccum += emitRate * dt;
        int toSpawn = (int)_bubbleEmitAccum;
        if (toSpawn > 0)
        {
            _bubbleEmitAccum -= toSpawn;
            if (toSpawn > 6) toSpawn = 6;
            for (int i = 0; i < toSpawn; i++)
            {
                SpawnBubble(NextFloat() * MathF.Tau, horizonRadius * (1.4f + NextFloat() * 1.1f), horizonElevation,
                    -0.55f * horizonRadius, 2.8f * spinSign, horizonRadius * 2.0f,
                    horizonRadius * (0.09f + NextFloat() * 0.12f), 0.55f + NextFloat() * 0.35f, tint);
            }
        }
    }

    private void SpawnBubble(float angle, float radius, float height, float radialVel, float angularVel, float buoyancyVel, float size, float maxAge, Color tint)
    {
        int idx = _activeBubbleCount < MaxBubbles ? _activeBubbleCount++ : _bubbleOverwriteCursor;
        if (_activeBubbleCount == MaxBubbles) _bubbleOverwriteCursor = (_bubbleOverwriteCursor + 1) % MaxBubbles;

        _bubbles[idx] = new CavitationBubble
        {
            Angle = angle, Radius = radius, Height = height, RadialVel = radialVel, AngularVel = angularVel,
            BuoyancyVel = buoyancyVel, Size = size, Age = 0f, MaxAge = maxAge, Tint = tint,
        };
    }

    private void UpdateBubbles(float dt, float horizonRadius)
    {
        int i = 0;
        while (i < _activeBubbleCount)
        {
            ref CavitationBubble b = ref _bubbles[i];
            b.Age += dt;
            if (b.Age >= b.MaxAge)
            {
                _activeBubbleCount--;
                if (i < _activeBubbleCount) _bubbles[i] = _bubbles[_activeBubbleCount];
                continue;
            }
            float invR = horizonRadius / MathF.Max(b.Radius, horizonRadius * 0.72f);
            b.Angle += b.AngularVel * MathF.Min(invR, 1.8f) * dt;
            b.Radius = MathF.Max(horizonRadius * 0.72f, b.Radius + b.RadialVel * dt);
            b.Height += b.BuoyancyVel * dt;

            float lifeT = b.Age / b.MaxAge;
            float env = lifeT < 0.16f ? lifeT / 0.16f : 1f - ((lifeT - 0.16f) / 0.84f);
            float scale = b.Size * (0.80f + 0.28f * env);
            float x = MathF.Cos(b.Angle) * b.Radius;
            float z = MathF.Sin(b.Angle) * b.Radius;

            _bubbleMultiMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(scale, scale, scale)), new Vector3(x, b.Height, z)));
            _bubbleMultiMesh.SetInstanceColor(i, new Color(b.Tint.R, b.Tint.G, b.Tint.B, Mathf.Clamp(env * 0.85f, 0f, 1f)));
            i++;
        }
        _bubbleMultiMesh.VisibleInstanceCount = _activeBubbleCount;
    }

    private float NextFloat()
    {
        uint x = _rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rngState = x;
        return (x & 0x00FFFFFFu) * (1.0f / 16777216.0f);
    }
}
