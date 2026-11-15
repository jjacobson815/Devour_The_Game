using System;
using Godot;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>
/// 3D volumetric singularity visual:
/// - Lens (RenderPriority = 1): screen-space gravitational lensing quad (`gravitational_lensing.gdshader`, horizon_radius = 0.0833).
/// - HorizonMesh: 3D event horizon sphere (Radius = 1.0, Height = 2.0, 24x12) with pure black core absorption and sharp Fresnel photon-ring halo.
/// - Disk + FunnelMesh + VortexShell (RenderPriority = 2): 3D warped accretion funnel (`accretion_disk_3d.gdshader`, blend_add) plunging along depth axis.
/// - CavitationBubbles: zero-allocation pooled MultiMeshInstance3D micro-bubble ring/stream system.
/// </summary>
public partial class SingularityVisual : Node3D
{
    private static readonly Color PlayerPrimaryColor = new(1.0f, 0.549f, 0.102f);    // #FF8C1A
    private static readonly Color PlayerSecondaryColor = new(1.0f, 0.878f, 0.510f);  // #FFE082
    private static readonly Color BioPlayerPrimaryColor = new(0.10f, 0.92f, 0.76f);  // #1AEBC2
    private static readonly Color BioPlayerSecondaryColor = new(0.45f, 0.98f, 0.92f);// #73FAEB
    private static readonly Color RivalPrimaryColor = new(0.180f, 0.420f, 1.0f);     // #2E6BFF
    private static readonly Color RivalSecondaryColor = new(0.702f, 0.533f, 1.0f);   // #B388FF

    private const float BaseHorizonUv = 0.0833f;
    private const int MaxBubbles = 192;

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
    private static readonly StringName ParamShellColor = "shell_color";
    private static readonly StringName ParamShellAlpha = "shell_alpha";
    private static readonly StringName ParamShadowRadiusWorld = "shadow_radius_world";
    private static readonly StringName ParamShadowHeightOffset = "shadow_height_offset";
    private static readonly StringName ParamRimIntensity = "rim_intensity";
    private static readonly StringName ParamDomeColor = "dome_color";
    private static readonly StringName ParamNucleusColor = "nucleus_color";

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

    private MeshInstance3D _lens = null!;
    private MeshInstance3D _disk = null!;
    private MeshInstance3D _horizonMesh = null!;
    private MeshInstance3D _funnelMesh = null!;
    private MeshInstance3D _vortexShell = null!;
    private MeshInstance3D _lanceBeam = null!;
    private MeshInstance3D _bossDomeMesh = null!;
    private MeshInstance3D _bossNucleusMeshA = null!;
    private MeshInstance3D _bossNucleusMeshB = null!;
    private MultiMeshInstance3D _cavitationBubbles = null!;
    private MultiMesh _bubbleMultiMesh = null!;

    private ShaderMaterial? _lensMat;
    private ShaderMaterial? _diskMat;
    private ShaderMaterial? _funnelMat;
    private ShaderMaterial? _horizonMat;
    private ShaderMaterial? _vortexShellMat;
    private ShaderMaterial? _bossDomeMat;
    private ShaderMaterial? _bossNucleusMat;

    private readonly CavitationBubble[] _bubbles = new CavitationBubble[MaxBubbles];
    private int _activeBubbleCount;
    private int _bubbleOverwriteCursor;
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

    // Glowing 3D Einstein photon ring wrapping around the silhouette rim
    float einstein_ring = smoothstep(0.56, 0.93, rim);
    float inner_caustic = smoothstep(0.78, 0.985, rim);
    float fresnel_boost = pow(rim, max(rim_power * 0.45, 1.5));
    vec3 photon_col = mix(ring_tint, vec3(0.95, 0.99, 1.0), 0.48 + 0.45 * inner_caustic);
    vec3 rim_glow = photon_col * (einstein_ring * (0.65 + 0.55 * fresnel_boost) * rim_intensity);

    // Crisp 3D top-left specular lens reflection on the upper dome (pitch-black core otherwise)
    vec3 L = normalize(vec3(-0.55, 0.72, 0.42));
    vec3 H = normalize(L + V);
    float spec = pow(max(dot(N, H), 0.0), 64.0);
    vec3 spec_glint = mix(vec3(0.92, 0.98, 1.0), ring_tint, 0.22) * (spec * 1.45);

    ALBEDO = rim_glow + spec_glint;
    ALPHA = 1.0;
}
";

    private const string VortexShellShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

uniform vec3 shell_color : source_color = vec3(0.10, 0.92, 0.76);
uniform float shell_alpha : hint_range(0.0, 1.0) = 0.24;
uniform float spin_speed = 0.22;
uniform float spin_phase = 0.0;

void fragment() {
    float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
    float rim = pow(1.0 - ndotv, 4.2);
    float rim_mask = smoothstep(0.48, 0.96, 1.0 - ndotv);
    float breath = 0.88 + 0.12 * sin(TIME * 0.7854);
    float wave = 0.60 + 0.40 * sin(UV.x * 18.84955 + UV.y * 12.56637 - spin_phase * 1.8 - TIME * 0.25);
    ALBEDO = mix(shell_color, vec3(0.85, 0.98, 1.0), 0.35) * (rim * 1.45) * wave * breath;
    ALPHA = clamp(rim_mask * rim * shell_alpha * wave * breath, 0.0, 0.80);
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

    // Bright white top-left specular dot + lower-right refractive caustic bounce
    vec3 l1 = normalize(vec3(-0.55, 0.78, 0.42));
    vec3 h1 = normalize(l1 + V);
    float spec1 = pow(max(dot(N, h1), 0.0), 64.0);

    vec3 l2 = normalize(vec3(0.50, -0.45, 0.35));
    vec3 h2 = normalize(l2 + V);
    float spec2 = pow(max(dot(N, h2), 0.0), 24.0) * 0.38;

    vec3 base_col = COLOR.rgb;
    vec3 cyan_rim = mix(base_col, vec3(0.42, 0.98, 1.0), 0.58);
    vec3 core_tint = cyan_rim * 0.22;
    vec3 rim_col = mix(cyan_rim, vec3(0.95, 1.0, 1.0), 0.35) * (1.45 * fresnel);
    vec3 glint = vec3(1.0, 1.0, 1.0) * (spec1 * 2.25 + spec2 * 0.70);

    ALBEDO = core_tint + rim_col + glint;
    ALPHA = clamp((0.12 + 0.75 * fresnel + 0.92 * spec1 + 0.25 * spec2) * COLOR.a, 0.0, 0.96);
}
";

    private const string BossDomeShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

uniform vec3 dome_color : source_color = vec3(0.16, 0.90, 0.80);
uniform float boss_strain : hint_range(0.0, 1.0) = 0.0;

void vertex() {
    float wobble = sin(VERTEX.x * 4.5 + TIME * 2.2) * cos(VERTEX.z * 4.5 - TIME * 1.8);
    float pinch = exp(-VERTEX.x * VERTEX.x * 3.5) * (0.10 + 0.08 * sin(TIME * 1.4));
    VERTEX.y *= 1.0 - pinch;
    VERTEX += NORMAL * (wobble * (0.035 + 0.03 * boss_strain));
}

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float fresnel = pow(1.0 - ndotv, 2.2);

    vec3 L = normalize(vec3(-0.55, 0.72, 0.42));
    vec3 H = normalize(L + V);
    float spec = pow(max(dot(N, H), 0.0), 48.0);

    vec3 membrane_col = mix(dome_color, vec3(0.68, 1.0, 0.96), fresnel * 0.65);
    membrane_col = mix(membrane_col, vec3(1.0, 0.45, 0.82), clamp(boss_strain * 0.35, 0.0, 0.4));
    ALBEDO = membrane_col * (0.34 + 1.35 * fresnel) + vec3(1.0) * (spec * 1.65);
    ALPHA = clamp(0.18 + 0.68 * fresnel + 0.76 * spec, 0.0, 0.92);
}
";

    private const string BossNucleusShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_always, cull_back, shadows_disabled, fog_disabled;

uniform vec3 nucleus_color : source_color = vec3(0.96, 0.24, 0.68);
uniform float boss_strain : hint_range(0.0, 1.0) = 0.0;

void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float fresnel = pow(1.0 - ndotv, 2.4);

    vec3 L = normalize(vec3(-0.55, 0.72, 0.42));
    vec3 H = normalize(L + V);
    float diff = 0.45 + 0.55 * max(dot(N, L), 0.0);
    float spec = pow(max(dot(N, H), 0.0), 42.0);

    vec3 core = mix(nucleus_color * 0.55, vec3(1.0, 0.58, 0.92), diff * 0.6 + fresnel * 0.55 + boss_strain * 0.25);
    ALBEDO = core + vec3(1.0, 0.92, 0.98) * (spec * 1.35);
    ALPHA = 1.0;
}
";

    public override void _Ready()
    {
        Init();
    }

    /// <summary>Initializes or resets all 3D volumetric singularity meshes and pooled cavitation buffers.</summary>
    public void Init()
    {
        if (!_initialized)
        {
            _lens = GetNode<MeshInstance3D>("Lens");
            _disk = GetNode<MeshInstance3D>("Disk");
            _lensMat = _lens.MaterialOverride as ShaderMaterial;
            _diskMat = _disk.MaterialOverride as ShaderMaterial;

            // Upgrade Disk to subdivided mesh so 3D accretion shaders can displace vertices smoothly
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

            // 1. 3D Event Horizon Sphere (pitch-black core, crisp top-left dome reflection, 3D Einstein photon ring)
            _horizonMat = new ShaderMaterial
            {
                Shader = new Shader { Code = HorizonShaderCode },
                RenderPriority = 2,
            };
            _horizonMat.SetShaderParameter(ParamRingTint, _secondaryColor);
            _horizonMesh = new MeshInstance3D
            {
                Name = "HorizonMesh",
                Mesh = new SphereMesh
                {
                    Radius = 1.0f,
                    Height = 2.0f,
                    RadialSegments = 32,
                    Rings = 16,
                },
                MaterialOverride = _horizonMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_horizonMesh);

            // 2. 3D Warped Accretion Funnel (subdivided PlaneMesh bound to accretion_disk_3d.gdshader at RenderPriority = 2)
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
                Mesh = new PlaneMesh
                {
                    Size = new Vector2(1f, 1f),
                    SubdivideWidth = 48,
                    SubdivideDepth = 48,
                },
                MaterialOverride = _funnelMat,
                Rotation = new Vector3(0.14f, 0f, -0.08f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_funnelMesh);

            // 3. Inner Translucent Cytoplasm / Vortex Shell
            _vortexShellMat = new ShaderMaterial
            {
                Shader = new Shader { Code = VortexShellShaderCode },
                RenderPriority = 2,
            };
            _vortexShellMat.SetShaderParameter(ParamShellColor, _primaryColor);
            _vortexShellMat.SetShaderParameter(ParamSpinSpeed, 0.22f);
            _vortexShellMat.SetShaderParameter(ParamSpinPhase, 0.0f);
            _vortexShell = new MeshInstance3D
            {
                Name = "VortexShell",
                Mesh = new SphereMesh
                {
                    Radius = 1.0f,
                    Height = 1.35f,
                    RadialSegments = 20,
                    Rings = 10,
                },
                MaterialOverride = _vortexShellMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_vortexShell);

            // 4. Quasar Jet Lance Beam
            var lanceShader = GD.Load<Shader>("res://shaders/quasar_jet.gdshader");
            var lanceMat = new ShaderMaterial
            {
                Shader = lanceShader,
                RenderPriority = 2,
            };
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

            // 5. Pooled Zero-Alloc Cavitation & Reaction Bubbles (MultiMeshInstance3D)
            var bubbleMat = new ShaderMaterial
            {
                Shader = new Shader { Code = BubbleShaderCode },
                RenderPriority = 2,
            };
            _bubbleMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = MaxBubbles,
                VisibleInstanceCount = 0,
                Mesh = new SphereMesh
                {
                    Radius = 1.0f,
                    Height = 2.0f,
                    RadialSegments = 16,
                    Rings = 10,
                },
            };
            _cavitationBubbles = new MultiMeshInstance3D
            {
                Name = "CavitationBubbles",
                Multimesh = _bubbleMultiMesh,
                MaterialOverride = bubbleMat,
                Position = Vector3.Zero,
                CustomAabb = new Aabb(new Vector3(-350f, -80f, -350f), new Vector3(700f, 600f, 700f)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_cavitationBubbles);

            // 6. Mitotic Leviathan 3D Volumetric Cell (translucent gelatinous outer dome + dual inner pink/magenta nuclei spheres)
            _bossNucleusMat = new ShaderMaterial
            {
                Shader = new Shader { Code = BossNucleusShaderCode },
                RenderPriority = 2,
            };
            _bossNucleusMat.SetShaderParameter(ParamNucleusColor, new Color(0.96f, 0.24f, 0.68f));
            var nucSphere = new SphereMesh
            {
                Radius = 1.0f,
                Height = 1.85f,
                RadialSegments = 20,
                Rings = 12,
            };
            _bossNucleusMeshA = new MeshInstance3D
            {
                Name = "BossNucleusA",
                Mesh = nucSphere,
                MaterialOverride = _bossNucleusMat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _bossNucleusMeshB = new MeshInstance3D
            {
                Name = "BossNucleusB",
                Mesh = nucSphere,
                MaterialOverride = _bossNucleusMat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_bossNucleusMeshA);
            AddChild(_bossNucleusMeshB);

            _bossDomeMat = new ShaderMaterial
            {
                Shader = new Shader { Code = BossDomeShaderCode },
                RenderPriority = 3,
            };
            _bossDomeMat.SetShaderParameter(ParamDomeColor, new Color(0.16f, 0.90f, 0.80f));
            _bossDomeMesh = new MeshInstance3D
            {
                Name = "BossGelatinousDome",
                Mesh = new SphereMesh
                {
                    Radius = 1.0f,
                    Height = 1.45f,
                    RadialSegments = 28,
                    Rings = 14,
                },
                MaterialOverride = _bossDomeMat,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_bossDomeMesh);

            _initialized = true;
        }

        _activeBubbleCount = 0;
        _bubbleOverwriteCursor = 0;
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
        if (_bubbleMultiMesh != null)
        {
            _bubbleMultiMesh.VisibleInstanceCount = 0;
        }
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

        if (_horizonMesh != null) _horizonMesh.Visible = true;
        if (_vortexShell != null) _vortexShell.Visible = true;
        if (_funnelMesh != null) _funnelMesh.Visible = true;
        if (_bossDomeMesh != null) _bossDomeMesh.Visible = false;
        if (_bossNucleusMeshA != null) _bossNucleusMeshA.Visible = false;
        if (_bossNucleusMeshB != null) _bossNucleusMeshB.Visible = false;

        _diskMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _lensMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _funnelMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _diskMat?.SetShaderParameter(ParamDiskPrimaryColor, _primaryColor);
        _diskMat?.SetShaderParameter(ParamDiskSecondaryColor, _secondaryColor);
        _funnelMat?.SetShaderParameter(ParamDiskPrimaryColor, _primaryColor);
        _funnelMat?.SetShaderParameter(ParamDiskSecondaryColor, _secondaryColor);
        _lensMat?.SetShaderParameter(ParamRingTint, _secondaryColor);
        _horizonMat?.SetShaderParameter(ParamRingTint, _secondaryColor);
        _vortexShellMat?.SetShaderParameter(ParamShellColor, _primaryColor);
    }

    public void SetBossMode(bool isMitoticBoss)
    {
        _isBoss = isMitoticBoss;
        float bm = isMitoticBoss ? 1.0f : 0.0f;
        _diskMat?.SetShaderParameter(ParamBossMode, bm);
        _lensMat?.SetShaderParameter(ParamBossMode, bm);
        _funnelMat?.SetShaderParameter(ParamBossMode, bm);
        if (_horizonMesh != null) _horizonMesh.Visible = !isMitoticBoss;
        if (_vortexShell != null) _vortexShell.Visible = !isMitoticBoss;
        if (_bossDomeMesh != null) _bossDomeMesh.Visible = isMitoticBoss;
        if (_bossNucleusMeshA != null) _bossNucleusMeshA.Visible = isMitoticBoss;
        if (_bossNucleusMeshB != null) _bossNucleusMeshB.Visible = isMitoticBoss;
        if (isMitoticBoss && _lanceBeam != null)
            _lanceBeam.Visible = false;
    }

    private static float DampFactor(float k, float dt) => dt > 0f ? 1f - MathF.Exp(-k * dt) : 0f;

    public void UpdateMitoticBossVisual(Vector3 pos, float diameter, float strain)
    {
        if (!_isBoss) SetBossMode(true);
        Position = pos;
        if (_lanceBeam != null) _lanceBeam.Visible = false;
        float dt = Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);
        _spinPhase += 0.22 * dt;

        float bossR = MathF.Max(diameter * 0.5f, 1.0f);
        float lensDia = diameter * 0.92f;
        _lens.Scale = new Vector3(lensDia, 1f, lensDia);
        _disk.Scale = new Vector3(diameter, 1f, diameter);
        _funnelMesh.Scale = new Vector3(diameter * 0.96f, 1f, diameter * 0.96f);
        _lens.Position = new Vector3(0f, bossR * 0.42f, 0f);
        _disk.Position = new Vector3(0f, 0.45f, 0f);
        _funnelMesh.Position = new Vector3(0f, 0.35f, 0f);

        // 3D volumetric multi-layered dividing cell: raised translucent outer dome + dual pink/magenta 3D nuclei
        float t = Time.GetTicksMsec() * 0.001f;
        float pinch = 0.5f + 0.5f * MathF.Sin(t * 1.15f);
        float sep = bossR * (0.24f + 0.045f * pinch + Math.Clamp(strain, 0f, 0.5f) * 0.14f);
        float nucScale = bossR * 0.24f;
        float ca = MathF.Cos(-0.68f);
        float sa = MathF.Sin(-0.68f);

        float domeElevation = bossR * 0.42f;
        _bossDomeMesh.Visible = true;
        _bossDomeMesh.Position = new Vector3(0f, domeElevation, 0f);
        _bossDomeMesh.Scale = new Vector3(bossR * 0.86f, bossR * 0.68f, bossR * 0.86f);
        _bossDomeMesh.Rotation = new Vector3(0f, 0.68f, 0f);
        _bossDomeMat?.SetShaderParameter(ParamBossStrain, strain);

        _bossNucleusMeshA.Visible = true;
        _bossNucleusMeshB.Visible = true;
        _bossNucleusMeshA.Position = new Vector3(-sep * ca, bossR * 0.50f, -sep * sa);
        _bossNucleusMeshB.Position = new Vector3(sep * ca, bossR * 0.50f, sep * sa);
        _bossNucleusMeshA.Scale = new Vector3(nucScale, nucScale * 0.92f, nucScale);
        _bossNucleusMeshB.Scale = new Vector3(nucScale, nucScale * 0.92f, nucScale);
        _bossNucleusMat?.SetShaderParameter(ParamBossStrain, strain);

        _diskMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _diskMat?.SetShaderParameter(ParamBossStrain, strain);
        _diskMat?.SetShaderParameter(ParamTierIndex, 1.0f);
        _diskMat?.SetShaderParameter(ParamSpinSpeed, 0.22f);
        _diskMat?.SetShaderParameter(ParamSpinPhase, (float)_spinPhase);
        _diskMat?.SetShaderParameter(ParamShadowRadiusWorld, 0.0f);
        _diskMat?.SetShaderParameter(ParamShadowHeightOffset, domeElevation - _disk.Position.Y);

        _funnelMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _funnelMat?.SetShaderParameter(ParamBossStrain, strain);
        _funnelMat?.SetShaderParameter(ParamTierIndex, 1.0f);
        _funnelMat?.SetShaderParameter(ParamHorizonRadius, 0.18f);
        _funnelMat?.SetShaderParameter(ParamSpinSpeed, 0.22f);
        _funnelMat?.SetShaderParameter(ParamSpinPhase, (float)_spinPhase);
        _funnelMat?.SetShaderParameter(ParamShadowRadiusWorld, 0.0f);
        _funnelMat?.SetShaderParameter(ParamShadowHeightOffset, domeElevation - _funnelMesh.Position.Y);
        _funnelMat?.SetShaderParameter(ParamFunnelDepth, bossR * 0.35f);

        _lensMat?.SetShaderParameter(ParamBossMode, 1.0f);
        _lensMat?.SetShaderParameter(ParamTierIndex, 1.0f);

        EmitBossOrganelles(dt, bossR, strain);
        UpdateBubbles(dt, bossR * 0.35f);
    }

    /// <summary>Positions on the XZ gameplay plane and sizes 3D horizon, lensing (12 * R), warped accretion funnel, and cavitation bubbles.</summary>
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
        float sParry = _smoothParry;
        float sConsume = _smoothConsume;

        float baseLensSize = MathF.Max(sHorizon * 12f, 1e-3f);
        float baseDiskSize = MathF.Max(baseLensSize, sInfluence * 0.85f);

        // Gravitational Surge (W): smoothly expand and brighten the accretion disk / funnel
        float diskSize = baseDiskSize;
        float lensSize = baseLensSize;
        float intensity = 2.0f + 0.08f * MathF.Min(_smoothOrbitCount, 12f);
        if (sSurge > 0.001f)
        {
            float targetSurgeSize = Mathf.Max(baseDiskSize * 1.22f, sInfluence * 1.05f);
            diskSize = Mathf.Lerp(baseDiskSize, targetSurgeSize, sSurge * (0.5f + 0.5f * sSurge));
            lensSize = Mathf.Max(baseLensSize, Mathf.Lerp(baseLensSize, MathF.Max(baseLensSize * 1.15f, diskSize * 0.96f), sSurge));
            intensity = Mathf.Lerp(intensity, MathF.Max(intensity, 2.45f), sSurge);
        }

        // Swirl / Absorption pulse on consuming matter
        if (sConsume > 0.001f)
        {
            intensity += sConsume * 1.4f;
            diskSize *= 1f + 0.06f * sConsume;
            lensSize *= 1f + 0.04f * sConsume;
        }

        // Slow, hypnotic idle swirl (~0.15 to 0.30 rad/s) integrated monotonically into spin_phase
        float baseSpin = 0.16f + MathF.Min(MathF.Abs(_smoothSpin), 12f) * 0.012f;
        float spinSign = _smoothSpin < -0.001f ? -1f : 1f;
        float spinBoost = 1.0f + sSurge * 0.55f + sJet * 1.45f + sConsume * 0.65f;
        float effectiveSpin = baseSpin * spinBoost * spinSign;
        _spinPhase += effectiveSpin * dt;

        Color basePrimary = (tierIndex == 1 && !_isRival) ? BioPlayerPrimaryColor : _primaryColor;
        Color baseSecondary = (tierIndex == 1 && !_isRival) ? BioPlayerSecondaryColor : _secondaryColor;
        Color curPrimary = basePrimary;
        Color curSecondary = baseSecondary;
        if (sConsume > 0.001f)
        {
            curSecondary = curSecondary.Lerp(Colors.White, MathF.Min(sConsume * 0.35f, 1f));
        }
        if (sParry > 0.001f)
        {
            curSecondary = curSecondary.Lerp(new Color(0.85f, 1.0f, 1.0f), sParry * 0.65f);
            curPrimary = curPrimary.Lerp(new Color(0.25f, 0.9f, 1.0f), sParry * 0.55f);
            intensity = Mathf.Max(intensity, Mathf.Lerp(intensity, 2.5f, sParry));
        }
        if (sJet > 0.001f)
        {
            curSecondary = curSecondary.Lerp(new Color(1.0f, 1.25f, 1.55f), 0.32f * sJet);
            curPrimary = curPrimary.Lerp(new Color(0.95f, 0.72f, 0.28f), 0.25f * sJet);
            intensity = Mathf.Max(intensity, Mathf.Lerp(intensity, 2.3f + 0.55f * sJet, sJet));
        }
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
        _lensMat?.SetShaderParameter(ParamStrength, 0.16f + sConsume * 0.06f + sJet * 0.06f);
        _lensMat?.SetShaderParameter(ParamChromatic, 0.008f + sConsume * 0.005f + sJet * 0.005f);

        // Volumetric 3D hierarchy: sphere center sunk into disk equator (y = 0.14 * R)
        float horizonSphereRadius = 1.15f * sHorizon;
        float horizonElevation = 0.14f * sHorizon;
        _horizonMesh.Visible = true;
        _horizonMesh.Scale = Vector3.One * horizonSphereRadius;
        _horizonMesh.Position = new Vector3(0f, horizonElevation, 0f);

        float shellRadius = sHorizon * (1.28f + 0.14f * sSurge + 0.08f * sConsume);
        _vortexShell.Visible = true;
        _vortexShell.Scale = new Vector3(shellRadius, shellRadius * 0.92f, shellRadius);
        _vortexShell.Position = new Vector3(0f, horizonElevation, 0f);

        _lens.Scale = new Vector3(lensSize, 1f, lensSize);
        _lens.Position = new Vector3(0f, horizonElevation, 0f);

        _disk.Scale = new Vector3(diskSize, 1f, diskSize);
        _disk.Position = new Vector3(0f, horizonElevation + 0.04f * sHorizon, 0f);

        float funnelSize = diskSize * 0.94f;
        _funnelMesh.Scale = new Vector3(funnelSize, 1f, funnelSize);
        _funnelMesh.Position = new Vector3(0f, horizonElevation + 0.02f * sHorizon - 0.04f * sHorizon * sSurge, 0f);

        // Keep physical event horizon radius aligned around the sunken 3D sphere across all scales & Surge
        float lensHorizonUv = Mathf.Clamp(BaseHorizonUv * (baseLensSize / Math.Max(lensSize, 1e-3f)), 0.055f, BaseHorizonUv);
        float diskHorizonUv = Mathf.Clamp((2.0f * sHorizon) / MathF.Max(diskSize, 1e-3f), 0.04f, 0.25f);
        float funnelHorizonUv = Mathf.Clamp((2.0f * sHorizon) / MathF.Max(funnelSize, 1e-3f), 0.04f, 0.25f);
        float arms = tierIndex == 1 ? 4.0f : 3.0f;
        float funnelDepth = sHorizon * (0.78f + 0.36f * sSurge + 0.20f * sConsume);
        float spinPhaseF = (float)_spinPhase;

        _horizonMat?.SetShaderParameter(ParamRingTint, curSecondary);
        _horizonMat?.SetShaderParameter(ParamRimIntensity, 2.8f + sConsume * 1.8f + sJet * 1.2f);

        _vortexShellMat?.SetShaderParameter(ParamShellColor, curPrimary);
        _vortexShellMat?.SetShaderParameter(ParamShellAlpha, tierIndex <= 2 ? 0.22f + 0.14f * sSurge : 0.14f);
        _vortexShellMat?.SetShaderParameter(ParamSpinSpeed, effectiveSpin);
        _vortexShellMat?.SetShaderParameter(ParamSpinPhase, spinPhaseF);

        _diskMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _diskMat?.SetShaderParameter(ParamArms, arms);
        _diskMat?.SetShaderParameter(ParamHorizonRadius, diskHorizonUv);
        _diskMat?.SetShaderParameter(ParamShadowRadiusWorld, horizonSphereRadius * 0.96f);
        _diskMat?.SetShaderParameter(ParamShadowHeightOffset, horizonElevation - _disk.Position.Y);
        _diskMat?.SetShaderParameter(ParamFunnelDepth, sHorizon * (0.28f + 0.16f * sSurge));
        _diskMat?.SetShaderParameter(ParamSurgeStrength, sSurge);
        _diskMat?.SetShaderParameter(ParamSpinSpeed, effectiveSpin);
        _diskMat?.SetShaderParameter(ParamSpinPhase, spinPhaseF);
        _diskMat?.SetShaderParameter(ParamIntensity, intensity);
        _diskMat?.SetShaderParameter(ParamDiskPrimaryColor, curPrimary);
        _diskMat?.SetShaderParameter(ParamDiskSecondaryColor, curSecondary);
        _diskMat?.SetShaderParameter(ParamTierIndex, (float)tierIndex);

        _funnelMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _funnelMat?.SetShaderParameter(ParamBossStrain, 0.0f);
        _funnelMat?.SetShaderParameter(ParamArms, arms);
        _funnelMat?.SetShaderParameter(ParamHorizonRadius, funnelHorizonUv);
        _funnelMat?.SetShaderParameter(ParamShadowRadiusWorld, horizonSphereRadius * 0.96f);
        _funnelMat?.SetShaderParameter(ParamShadowHeightOffset, horizonElevation - _funnelMesh.Position.Y);
        _funnelMat?.SetShaderParameter(ParamSpinSpeed, effectiveSpin);
        _funnelMat?.SetShaderParameter(ParamSpinPhase, spinPhaseF);
        _funnelMat?.SetShaderParameter(ParamIntensity, intensity * 0.85f);
        _funnelMat?.SetShaderParameter(ParamDiskPrimaryColor, curPrimary);
        _funnelMat?.SetShaderParameter(ParamDiskSecondaryColor, curSecondary);
        _funnelMat?.SetShaderParameter(ParamTierIndex, (float)tierIndex);
        _funnelMat?.SetShaderParameter(ParamSurgeStrength, sSurge);
        _funnelMat?.SetShaderParameter(ParamJetStrength, sJet);
        _funnelMat?.SetShaderParameter(ParamFunnelDepth, funnelDepth);

        _lensMat?.SetShaderParameter(ParamBossMode, 0.0f);
        _lensMat?.SetShaderParameter(ParamTierIndex, (float)tierIndex);
        _lensMat?.SetShaderParameter(ParamHorizonRadius, lensHorizonUv);
        _lensMat?.SetShaderParameter(ParamRingTint, curSecondary);

        // Cavitation & Reaction Bubbles (zero-alloc pooled 3D vertical plume)
        float moveSpeed = _smoothSpeed;
        bool speedImpulse = false;
        if (_speedImpulseCooldown > 0f)
        {
            _speedImpulseCooldown = MathF.Max(0f, _speedImpulseCooldown - dt);
        }
        if (_hasPrevPos && dt > 1e-5f)
        {
            float dx = pos.X - _prevWorldPos.X;
            float dz = pos.Z - _prevWorldPos.Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            if (dist < rawHorizon * 20f)
            {
                float instantSpeed = dist / dt;
                _smoothSpeed = Mathf.Lerp(_smoothSpeed, instantSpeed, DampFactor(14f, dt));
                _speedBaseline = Mathf.Lerp(_speedBaseline, _smoothSpeed, DampFactor(4f, dt));
                moveSpeed = _smoothSpeed;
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

        EmitCavitationBubbles(dt, sHorizon, rawHorizon, horizonElevation, sInfluence, effectiveSpin, moveSpeed, speedImpulse, surgeTicks, jetTicks, rawConsume, orbitCount, phaseParryTicks, tierIndex, lanceDir, curSecondary);
        UpdateBubbles(dt, sHorizon);
    }

    private void EmitBossOrganelles(float dt, float bossRadius, float strain)
    {
        float emitRate = 22.0f + strain * 26.0f;
        _bubbleEmitAccum += emitRate * dt;
        int toSpawn = (int)_bubbleEmitAccum;
        if (toSpawn <= 0) return;

        _bubbleEmitAccum -= toSpawn;
        if (toSpawn > 8) toSpawn = 8;

        Color tealTint = new(0.24f, 0.96f, 0.88f);
        Color pinkTint = new(1.0f, 0.42f, 0.80f);
        for (int i = 0; i < toSpawn; i++)
        {
            float ang = NextFloat() * MathF.Tau;
            float r = bossRadius * (0.28f + NextFloat() * 0.56f);
            float h = bossRadius * (0.12f + NextFloat() * 0.35f);
            Color tint = (i & 1) == 0 ? tealTint : pinkTint;
            SpawnBubble(
                ang,
                r,
                h,
                -0.18f * bossRadius,
                (1.8f + NextFloat() * 2.2f) * ((i & 1) == 0 ? 1f : -1f),
                bossRadius * (0.85f + NextFloat() * 1.15f),
                bossRadius * (0.06f + NextFloat() * 0.08f),
                0.55f + NextFloat() * 0.45f,
                tint);
        }
    }

    private void EmitCavitationBubbles(
        float dt,
        float horizonRadius,
        float rawHorizonRadius,
        float horizonElevation,
        float influenceRadius,
        float spin,
        float moveSpeed,
        bool speedImpulse,
        int surgeTicks,
        int jetTicks,
        float consumePulse,
        int orbitCount,
        int phaseParryTicks,
        int tierIndex,
        System.Numerics.Vector2 lanceDir,
        Color tint)
    {
        float spinSign = spin >= 0f ? 1f : -1f;

        if (_shedCooldown > 0f) _shedCooldown = MathF.Max(0f, _shedCooldown - dt);
        if (_hurlCooldown > 0f) _hurlCooldown = MathF.Max(0f, _hurlCooldown - dt);
        _fastHorizon = Mathf.Lerp(_fastHorizon, rawHorizonRadius, DampFactor(16f, dt));
        _slowHorizon = Mathf.Lerp(_slowHorizon, rawHorizonRadius, DampFactor(4f, dt));
        _fastOrbit = Mathf.Lerp(_fastOrbit, orbitCount, DampFactor(16f, dt));
        _slowOrbit = Mathf.Lerp(_slowOrbit, orbitCount, DampFactor(4f, dt));

        // 1. Burst when absorbing mass across the event horizon (consumePulse spike)
        if (consumePulse > _prevConsumePulse + 0.02f)
        {
            int burstCount = tierIndex <= 2 ? 14 : 8;
            for (int i = 0; i < burstCount; i++)
            {
                float ang = NextFloat() * MathF.Tau;
                float r = horizonRadius * (1.05f + NextFloat() * 0.70f);
                SpawnBubble(
                    ang,
                    r,
                    horizonElevation + horizonRadius * (0.05f + NextFloat() * 0.25f),
                    -0.75f * horizonRadius,
                    (3.4f + NextFloat() * 3.0f) * spinSign,
                    horizonRadius * (5.2f + NextFloat() * 4.8f),
                    horizonRadius * (0.12f + NextFloat() * 0.20f),
                    0.50f + NextFloat() * 0.35f,
                    tint);
            }
        }

        // 2. MASS SHED! collision / sudden horizon drop (damped frame-rate independent delta)
        bool horizonDrop = _hasPrevState && _shedCooldown <= 0f &&
            (_slowHorizon - _fastHorizon) > MathF.Max(0.10f, _slowHorizon * 0.03f);
        bool orbitShed = _hasPrevState && _shedCooldown <= 0f &&
            (_slowOrbit - _fastOrbit) >= 1.8f && surgeTicks == 0 && !speedImpulse;
        bool shedDetected = horizonDrop || orbitShed;
        if (shedDetected)
        {
            _shedCooldown = 0.35f;
            int shedCount = 22;
            Color shedTint = tint.Lerp(new Color(1.0f, 0.68f, 0.35f), 0.45f);
            for (int i = 0; i < shedCount; i++)
            {
                float ang = (i / (float)shedCount) * MathF.Tau + NextFloat() * 0.25f;
                SpawnBubble(
                    ang,
                    horizonRadius * (1.10f + NextFloat() * 0.45f),
                    horizonElevation + horizonRadius * (0.10f + NextFloat() * 0.30f),
                    horizonRadius * (1.6f + NextFloat() * 1.4f),
                    (2.8f + NextFloat() * 2.2f) * spinSign,
                    horizonRadius * (6.2f + NextFloat() * 5.2f),
                    horizonRadius * (0.14f + NextFloat() * 0.18f),
                    0.50f + NextFloat() * 0.35f,
                    shedTint);
            }
        }

        // 3. Active skill triggers: Q (PhaseParry), W (Surge), E (Kinetic Rail Hurl), R (Jet)
        if (phaseParryTicks > _prevParryTicks && phaseParryTicks > 0)
        {
            int ringCount = 18;
            for (int i = 0; i < ringCount; i++)
            {
                float ang = (i / (float)ringCount) * MathF.Tau + NextFloat() * 0.15f;
                SpawnBubble(
                    ang,
                    horizonRadius * 1.25f,
                    horizonElevation + horizonRadius * 0.15f,
                    horizonRadius * 1.4f,
                    3.8f * spinSign,
                    horizonRadius * (5.6f + NextFloat() * 4.4f),
                    horizonRadius * (0.13f + NextFloat() * 0.19f),
                    0.52f + NextFloat() * 0.30f,
                    tint);
            }
        }

        if (surgeTicks > _prevSurgeTicks && surgeTicks > 0)
        {
            int surgeBurst = 18;
            float outerRef = MathF.Max(horizonRadius * 2.6f, influenceRadius * 0.50f);
            for (int i = 0; i < surgeBurst; i++)
            {
                float ang = (i / (float)surgeBurst) * MathF.Tau + NextFloat() * 0.2f;
                SpawnBubble(
                    ang,
                    horizonRadius * 1.35f + NextFloat() * MathF.Max(outerRef - horizonRadius * 1.35f, horizonRadius),
                    horizonElevation + horizonRadius * 0.08f,
                    -1.15f * horizonRadius,
                    4.6f * spinSign,
                    horizonRadius * (5.8f + NextFloat() * 4.8f),
                    horizonRadius * (0.12f + NextFloat() * 0.20f),
                    0.55f + NextFloat() * 0.30f,
                    tint);
            }
        }

        // E (Kinetic Rail Hurl): sudden velocity impulse or smoothed orbit salvo launch
        bool railHurlTriggered = _hasPrevState && _hurlCooldown <= 0f && surgeTicks == 0 &&
            (speedImpulse || (_slowOrbit - _fastOrbit) >= 1.2f);
        if (railHurlTriggered)
        {
            _hurlCooldown = 0.30f;
            int railBurst = 16;
            for (int i = 0; i < railBurst; i++)
            {
                float ang = NextFloat() * MathF.Tau;
                SpawnBubble(
                    ang,
                    horizonRadius * (1.10f + NextFloat() * 0.85f),
                    horizonElevation + horizonRadius * 0.12f,
                    horizonRadius * (1.2f + NextFloat() * 1.3f),
                    3.6f * spinSign,
                    horizonRadius * (6.0f + NextFloat() * 5.0f),
                    horizonRadius * (0.12f + NextFloat() * 0.20f),
                    0.48f + NextFloat() * 0.30f,
                    tint);
            }
        }

        if (jetTicks > _prevJetTicks && jetTicks > 0)
        {
            int jetBurst = 18;
            for (int i = 0; i < jetBurst; i++)
            {
                float ang = NextFloat() * MathF.Tau;
                SpawnBubble(
                    ang,
                    horizonRadius * (1.05f + NextFloat() * 0.55f),
                    horizonElevation + horizonRadius * 0.12f,
                    horizonRadius * 1.1f,
                    4.2f * spinSign,
                    horizonRadius * (6.4f + NextFloat() * 5.4f),
                    horizonRadius * (0.13f + NextFloat() * 0.19f),
                    0.45f + NextFloat() * 0.30f,
                    tint);
            }
        }

        _prevConsumePulse = consumePulse;
        _prevParryTicks = phaseParryTicks;
        _prevSurgeTicks = surgeTicks;
        _prevJetTicks = jetTicks;
        _hasPrevState = true;

        // 4. Continuous cavitation plume when idle, moving, pulling organisms, absorbing mass, or channeling skills
        float moveRatio = Mathf.Clamp(moveSpeed / MathF.Max(horizonRadius * 1.5f, 1.0f), 0f, 3.0f);
        float emitRate = (tierIndex <= 2 ? 10.0f : 4.0f) + moveRatio * 14.0f;
        if (orbitCount > 0) emitRate += Math.Min(orbitCount, 10) * 3.5f;
        if (phaseParryTicks > 0) emitRate += 28.0f;
        if (surgeTicks > 0) emitRate += 46.0f;
        if (jetTicks > 0) emitRate += 54.0f;
        if (consumePulse > 0.05f) emitRate += 30.0f * consumePulse;

        _bubbleEmitAccum += emitRate * dt;
        int toSpawn = (int)_bubbleEmitAccum;
        if (toSpawn > 0)
        {
            _bubbleEmitAccum -= toSpawn;
            if (toSpawn > 12) toSpawn = 12;

            float jetAngle = 0f;
            bool hasJetDir = jetTicks > 0 && lanceDir.LengthSquared() > 1e-6f;
            if (hasJetDir)
            {
                jetAngle = MathF.Atan2(lanceDir.Y, lanceDir.X);
            }

            float outerRef = MathF.Max(horizonRadius * 2.4f, influenceRadius * 0.52f);
            for (int i = 0; i < toSpawn; i++)
            {
                if (jetTicks > 0 && hasJetDir && (i & 1) == 0)
                {
                    float spread = (NextFloat() - 0.5f) * 0.65f;
                    float ang = jetAngle + MathF.PI + spread;
                    SpawnBubble(
                        ang,
                        horizonRadius * (1.1f + NextFloat() * 0.9f),
                        horizonElevation + horizonRadius * (0.10f + NextFloat() * 0.25f),
                        horizonRadius * (1.8f + NextFloat() * 1.8f),
                        (NextFloat() - 0.5f) * 2.0f,
                        horizonRadius * (5.5f + NextFloat() * 5.0f),
                        horizonRadius * (0.12f + NextFloat() * 0.20f),
                        0.45f + NextFloat() * 0.30f,
                        tint);
                }
                else
                {
                    float ang = NextFloat() * MathF.Tau;
                    float r = surgeTicks > 0 || orbitCount > 0
                        ? horizonRadius * 1.15f + NextFloat() * MathF.Max(outerRef - horizonRadius * 1.15f, horizonRadius)
                        : horizonRadius * (1.10f + NextFloat() * 1.10f);
                    SpawnBubble(
                        ang,
                        r,
                        horizonElevation + horizonRadius * (0.04f + NextFloat() * 0.22f),
                        surgeTicks > 0 ? -1.05f * horizonRadius : -0.60f * horizonRadius,
                        (2.8f + NextFloat() * 3.4f) * (surgeTicks > 0 ? 1.5f : 1.0f) * spinSign,
                        horizonRadius * (4.2f + NextFloat() * 4.8f),
                        horizonRadius * (0.12f + NextFloat() * 0.20f),
                        0.55f + NextFloat() * 0.40f,
                        tint);
                }
            }
        }
    }

    private void SpawnBubble(
        float angle,
        float radius,
        float height,
        float radialVel,
        float angularVel,
        float buoyancyVel,
        float size,
        float maxAge,
        Color tint)
    {
        int idx;
        if (_activeBubbleCount < MaxBubbles)
        {
            idx = _activeBubbleCount++;
        }
        else
        {
            idx = _bubbleOverwriteCursor;
            _bubbleOverwriteCursor = (_bubbleOverwriteCursor + 1) % MaxBubbles;
        }

        _bubbles[idx] = new CavitationBubble
        {
            Angle = angle,
            Radius = radius,
            Height = height,
            RadialVel = radialVel,
            AngularVel = angularVel,
            BuoyancyVel = buoyancyVel,
            Size = size,
            Age = 0f,
            MaxAge = maxAge,
            Tint = tint,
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
                if (i < _activeBubbleCount)
                {
                    _bubbles[i] = _bubbles[_activeBubbleCount];
                }
                continue;
            }

            float invR = horizonRadius / MathF.Max(b.Radius, horizonRadius * 0.72f);
            b.Angle += b.AngularVel * MathF.Min(invR, 1.8f) * dt;
            b.Radius = MathF.Max(horizonRadius * 0.72f, b.Radius + b.RadialVel * dt);
            b.BuoyancyVel += horizonRadius * 3.2f * dt;
            b.Height += b.BuoyancyVel * dt;

            float lifeT = b.Age / b.MaxAge;
            float env = lifeT < 0.16f
                ? lifeT / 0.16f
                : 1f - ((lifeT - 0.16f) / 0.84f);
            float scale = b.Size * (0.80f + 0.28f * env);

            float x = MathF.Cos(b.Angle) * b.Radius;
            float z = MathF.Sin(b.Angle) * b.Radius;

            var xform = new Transform3D(
                new Basis(
                    new Vector3(scale, 0f, 0f),
                    new Vector3(0f, scale, 0f),
                    new Vector3(0f, 0f, scale)),
                new Vector3(x, b.Height, z));

            var col = new Color(b.Tint.R, b.Tint.G, b.Tint.B, Mathf.Clamp(env * 0.9f, 0f, 1f));
            _bubbleMultiMesh.SetInstanceTransform(i, xform);
            _bubbleMultiMesh.SetInstanceColor(i, col);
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
