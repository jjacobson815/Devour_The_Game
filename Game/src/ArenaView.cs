using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Renders the current scale tier plus up to one receding prior tier as depth layers (scale 0.1^k, lower Y = further away),
/// each driven by the same MultiMesh bridge, with Tier 1 bioluminescent cellular matrix / higher-tier space backdrop and singularity visuals.
/// </summary>
public partial class ArenaView : Node3D
{
    public const int BackgroundLayers = 1;
    public const float LayerSpacing = 12f;
    private static readonly Color[] TierColors =
    {
        Colors.Black,
        new(0.1f, 0.9f, 0.7f), new(0.1f, 0.5f, 1.0f), new(1.0f, 0.7f, 0.2f), new(1.0f, 0.4f, 0.2f), new(0.7f, 0.3f, 1.0f),
    };
    private static readonly Color[] SunTierColors =
    {
        Colors.White,
        new(0.86f, 0.98f, 0.84f), // Tier 1: warm bioluminescent emerald-amber
        new(0.74f, 0.92f, 1.00f), // Tier 2: deep pelagic cyan-caustic
        new(1.00f, 0.95f, 0.84f), // Tier 3: crisp orbital white-gold
        new(1.00f, 0.72f, 0.42f), // Tier 4: coronal orange-gold
        new(0.88f, 0.76f, 1.00f), // Tier 5: relic violet-gold
    };
    private static readonly Color PrimaryAccretionLight = new(1.0f, 0.55f, 0.12f);
    private static readonly Color Tier1BioAccretionLight = new(0.18f, 0.96f, 0.82f);

    private static readonly Color AqueousBgColor = new(0.014f, 0.020f, 0.056f, 1.0f);
    private static readonly Color CosmicBgColor = new(0.012f, 0.016f, 0.048f, 1.0f);
    private static readonly Color AqueousAmbientColor = new(0.24f, 0.34f, 0.56f, 1.0f);
    private static readonly Color CosmicAmbientColor = new(0.26f, 0.36f, 0.62f, 1.0f);
    private static readonly Color DebrisTintColor = new(0.24f, 0.78f, 0.92f, 0.24f);

    private static readonly StringName ParamAqueousFactor = new("aqueous_factor");
    private static readonly StringName ParamTierIndex = new("tier_index");
    private static readonly StringName ParamPlayerPos = new("player_pos");
    private static readonly StringName ParamSeeUnit = new("see_unit");
    private static readonly StringName ParamFocus = new("focus");
    private static readonly StringName ParamDebrisTint = new("debris_tint");
    private static readonly StringName ParamFocalDistance = new("focal_distance");
    private static readonly StringName ParamLayerAlpha = new("layer_alpha");
    private static readonly StringName ParamCamVelocity = new("cam_velocity");
    private static readonly StringName ParamTurbulenceStrength = new("turbulence_strength");

    private const int DebrisCount = 96;
    private const int DebrisStride = 20;
    private const float DebrisSpanX = 4.2f;
    private const float DebrisSpanY = 2.6f;
    private const float DebrisNearZ = -2.0f;
    private const float DebrisWrapNearZ = -1.6f;
    private const float DebrisFarZ = -6.0f;

    private struct DebrisParticle
    {
        public float X;
        public float Y;
        public float Z;
        public float Parallax;
        public float Scale;
        public float PhaseX;
        public float PhaseY;
        public float FreqX;
        public float FreqY;
        public float Seed;
        public float Kind;
    }

    private sealed class Layer
    {
        public Node3D Root = null!;
        public MeshInstance3D Plane = null!;
        public MultiMeshBridge Bridge = null!;
        public ShaderMaterial Material = null!;
        public Node3D? TerrainRoot;
        public MeshInstance3D? TerrainBarriers;
        public OrbitalLandmarks? OrbitalLandmarks;
        public int BarrierRevision = -1;
        /// <summary>Walls and props that thin out in front of the player.</summary>
        public readonly List<ShaderMaterial> Scenery = new();
    }

    [Export] public PackedScene? SingularityScene;
    [Export] public PackedScene? AmoebaScene;
    [Export] public PackedScene? RotiferScene;
    [Export] public PackedScene? CiliateScene;
    private SimHost _host = null!;
    private readonly Dictionary<int, Layer> _layers = new();
    private BossModelView? _bossModel;
    private readonly Dictionary<int, SingularityVisual> _visuals = new();
    private readonly Dictionary<int, int> _visualTier = new();
    private readonly Stack<OrganismVisual> _amoebaPool = new(32);
    private readonly Stack<OrganismVisual> _rotiferPool = new(128);
    private readonly Stack<OrganismVisual> _ciliatePool = new(256);
    private readonly Dictionary<uint, OrganismVisual> _activeOrganisms = new(384);
    private readonly Dictionary<uint, System.Numerics.Vector2> _prevOrganismPos = new(384);
    private readonly HashSet<uint> _seenOrganisms = new(384);
    private readonly List<uint> _staleOrganismIds = new(64);
    private bool _poolsInitialized;
    private readonly List<int> _staleLayerKeys = new(8);
    private readonly List<int> _reparentVisualKeys = new(8);
    private System.Numerics.Vector2[] _prevPos = System.Array.Empty<System.Numerics.Vector2>();
    private int[] _prevSimTier = System.Array.Empty<int>();
    private int[] _prevConsumed = System.Array.Empty<int>();
    private float[] _consumePulses = System.Array.Empty<float>();
    private int _focusTier = -1;
    private float _smoothedFocusY;
    private bool _hasSmoothedFocusY;
    public System.Numerics.Vector2 FocusPos;

    private Camera3D? _cam;
    private DirectionalLight3D? _sunKeyLight;
    private WorldEnvironment? _worldEnv;
    private Godot.Environment? _env;
    private float _currentAqueousFactor = 1.0f;

    private MultiMeshInstance3D? _debrisMmi;
    private MultiMesh? _debrisMm;
    private ShaderMaterial? _debrisMat;
    private CanvasLayer? _submergedLensLayer;
    private ColorRect? _submergedLensRect;
    private ShaderMaterial? _submergedLensMat;
    private readonly DebrisParticle[] _debris = new DebrisParticle[DebrisCount];
    private readonly float[] _debrisBuffer = new float[DebrisCount * DebrisStride];
    private Vector3 _lastCamPos;
    private bool _hasLastCamPos;
    private Vector2 _smoothedCamVel;
    private float _debrisTime;
    private float _turbulenceImpulse;
    private int _prevSurgeTicks;
    private int _prevJetTicks;
    private int _prevPhaseParryTicks;
    private int _prevDebrisTier = 1;

    private SingularityVisual? _bossVisual;
    private int _bossVisualTier = -1;
    private MeshInstance3D? _shearArcMeshInst;
    private ImmediateMesh? _shearArcMesh;
    private MultiMeshInstance3D? _cometBoltsMmi;
    private MultiMesh? _cometBoltsMm;
    private MultiMeshInstance3D? _impactFlaresMmi;
    private MultiMesh? _impactFlaresMm;
    private MultiMeshInstance3D? _chasmBubblesMmi;
    private MultiMesh? _chasmBubblesMm;

    private struct ImpactFlare
    {
        public Vector3 Pos;
        public float Size;
        public float Age;
        public float MaxAge;
        public Color Tint;
    }
    private const int MaxImpactFlares = 32;
    private const int MaxCometBolts = 64;
    private readonly ImpactFlare[] _flares = new ImpactFlare[MaxImpactFlares];
    private int _activeFlareCount;
    private int _flareOverwriteCursor;
    private uint _lastVfxTick = uint.MaxValue;

    /// <summary>What is drawn right now. The campaign has one view per area; Classic uses one layered view for every tier.</summary>
    private enum AreaView : byte { Classic, Stadium, Abyss }
    private AreaView _view;
    private AbyssalStageRenderer? _abyss;
    // Set while the crossing plays: the simulation is already in Area 2, but Area 1 is still on screen.
    private bool _leaving;
    private System.Numerics.Vector2 _leavingPos;

    // Shared by both campaign areas
    private IsometricStadiumRenderer? _stadiumRenderer;
    private Area1CreaturePool? _area1Pool;
    private BeautySingularity? _area1PlayerVortex;
    private MeshInstance3D? _area1CoreSphere;
    private MeshInstance3D? _area1QuasarBeam;
    private float _area1Time;
    private Node3D? _stadiumRoot;

    public IReadOnlyList<Vector2[]>? MinimapPolylines => _stadiumRenderer?.MinimapPolylines;

    private const string ArcBeamShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
void fragment() {
    float cross_d = abs(UV.y - 0.5) * 2.0;
    float core = exp(-cross_d * cross_d * 10.0);
    float halo = exp(-cross_d * cross_d * 2.4) * 0.45;
    float pulse = 0.82 + 0.18 * sin(UV.x * 24.0 - TIME * 4.5);
    ALBEDO = COLOR.rgb * ((core * 1.9 + halo) * pulse);
    ALPHA = clamp((core + halo) * COLOR.a * pulse, 0.0, 1.0);
}
";

    private const string CometBoltShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
void fragment() {
    // UV.x = 0 (tail) -> 1 (head)
    float u = UV.x;
    float v = abs(UV.y - 0.5) * 2.0;
    float head = exp(-pow((u - 0.85) * 6.5, 2.0) - v * v * 4.5);
    float tail = smoothstep(0.0, 0.85, u) * exp(-v * v * mix(16.0, 4.0, u));
    vec3 col = mix(COLOR.rgb, vec3(1.15, 1.25, 1.35), head);
    ALBEDO = col * (head * 2.4 + tail * 1.35);
    ALPHA = clamp(head * 0.98 + tail * 0.85, 0.0, 1.0);
}
";

    private const string ChasmBubbleShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
void fragment() {
    vec3 N = normalize(NORMAL);
    vec3 V = normalize(VIEW);
    float ndotv = clamp(dot(N, V), 0.0, 1.0);
    float rim = pow(1.0 - ndotv, 2.3);
    vec2 ruv = clamp(SCREEN_UV - N.xy * 0.022 * (1.0 - ndotv), vec2(0.002), vec2(0.998));
    vec3 bg = textureLod(screen_tex, ruv, 0.0).rgb;
    vec3 L = normalize(vec3(-0.55, 0.78, 0.42));
    float spec = pow(max(dot(N, normalize(L + V)), 0.0), 64.0);
    ALBEDO = bg * 0.90 + vec3(0.22, 0.84, 0.98) * (rim * 1.45) + vec3(0.95) * (spec * 0.90);
    ALPHA = clamp(0.10 + rim * 0.68 + spec * 0.55, 0.0, 0.88);
}
";

    public void Init(SimHost host)
    {
        _host = host;
        _prevPos = new System.Numerics.Vector2[64];
        _prevSimTier = new int[64];
        System.Array.Fill(_prevSimTier, -1);
        _prevConsumed = new int[64];
        _consumePulses = new float[64];
        _focusTier = -1;
        _smoothedFocusY = 0f;
        _hasSmoothedFocusY = false;

        _cam = GetViewport()?.GetCamera3D() ?? GetParent()?.GetNodeOrNull<Camera3D>("Camera3D");
        _hasLastCamPos = false;
        _smoothedCamVel = Vector2.Zero;
        _debrisTime = 0f;
        _turbulenceImpulse = 0f;

        int initialTier = _host.Singularities.Count > 0 ? _host.Singularities[0].TierIndex : 1;
        _currentAqueousFactor = ComputeTargetAqueousFactor(initialTier);
        _prevDebrisTier = initialTier;
        if (_host.Singularities.Count > 0)
        {
            var s0 = _host.Singularities[0];
            _prevSurgeTicks = s0.SurgeTicks;
            _prevJetTicks = s0.JetTicks;
            _prevPhaseParryTicks = s0.PhaseParryTicks;
        }
        else
        {
            _prevSurgeTicks = 0;
            _prevJetTicks = 0;
            _prevPhaseParryTicks = 0;
        }

        ConfigureWorldEnvironment();
        InitForegroundDebris();
        InitSubmergedLens();
        InitTacticalVfx();

        if (_bossVisual != null && GodotObject.IsInstanceValid(_bossVisual))
        {
            _bossVisual.GetParent()?.RemoveChild(_bossVisual);
            _bossVisual.QueueFree();
        }
        _bossVisual = null;
        _bossVisualTier = -1;
        if (_bossModel != null && GodotObject.IsInstanceValid(_bossModel)) _bossModel.QueueFree();
        _bossModel = null;

        // Clean up visual singularity instances from prior host
        foreach (var v in _visuals.Values)
        {
            if (GodotObject.IsInstanceValid(v))
            {
                if (v.GetParent() != null)
                {
                    v.GetParent().RemoveChild(v);
                }
                v.QueueFree();
            }
        }
        _visuals.Clear();
        _visualTier.Clear();

        ReleaseAllOrganismsToPool();
        _prevOrganismPos.Clear();
        _seenOrganisms.Clear();
        EnsureOrganismPools();

        // Clean up multi-mesh layers bound to previous host's GravityWorld
        foreach (var l in _layers.Values)
        {
            l.OrbitalLandmarks?.ClearLandmarks();
            if (GodotObject.IsInstanceValid(l.Root))
            {
                l.Root.QueueFree();
            }
        }
        _layers.Clear();

        _leaving = false;
        DisposeCampaignPresentation();
        _view = ViewForPlayer();
        if (_view != AreaView.Classic)
        {
            InitCampaignPresentation();
            return;
        }

        if (_host.Singularities.Count > 0)
        {
            int startTier = _host.Singularities[0].TierIndex;
            EnsureLayer(startTier);
        }
    }

    private AreaView ViewForPlayer()
    {
        if (_host.Singularities.Count == 0) return AreaView.Classic;
        var arena = _host.SlotOf(_host.Singularities[0].Id).Item1;
        return arena.StadiumMap != null ? AreaView.Stadium : arena.Abyss != null ? AreaView.Abyss : AreaView.Classic;
    }

    /// <summary>Frees everything of the area just left, builds the one the player is in and forgets old positions.</summary>
    public void SwitchToPlayerArea()
    {
        _leaving = false;
        DisposeCampaignPresentation();
        _view = ViewForPlayer();
        System.Array.Fill(_prevSimTier, -1);
        _hasSmoothedFocusY = false;
        _hasLastCamPos = false;
        if (_view != AreaView.Classic) InitCampaignPresentation();
        Capture();
    }

    /// <summary>Crossing only: holds the player at <paramref name="simPos"/> while Area 1 shrinks away beneath them.</summary>
    public void SetLeavingPose(System.Numerics.Vector2 simPos, float areaScale)
    {
        if (!_leaving && _stadiumRoot != null)
        {
            // Pull lines point at where the player was, and the paused simulation will not move them.
            foreach (var line in _stadiumRoot.FindChildren("PullLashTether_*", "MeshInstance3D", true, false)) ((MeshInstance3D)line).Visible = false;
        }
        _leaving = true;
        _leavingPos = simPos;
        if (_stadiumRoot == null) return;
        const float s = IsometricStadiumRenderer.SimToWorldScale;
        Vector3 pivot = new(simPos.X * s, 0f, simPos.Y * s);
        _stadiumRoot.Scale = Vector3.One * areaScale;
        _stadiumRoot.Position = pivot * (1f - areaScale) + Vector3.Down * ((1f - areaScale) * 9f);
    }

    private void DisposeCampaignPresentation()
    {
        _abyss?.Dispose();
        _abyss = null;
        _stadiumRenderer?.Dispose();
        _stadiumRenderer = null;
        _area1Pool?.Dispose();
        _area1Pool = null;
        if (_stadiumRoot != null && GodotObject.IsInstanceValid(_stadiumRoot))
        {
            _stadiumRoot.GetParent()?.RemoveChild(_stadiumRoot);
            _stadiumRoot.QueueFree();
        }
        _stadiumRoot = null;
        if (_area1PlayerVortex != null && GodotObject.IsInstanceValid(_area1PlayerVortex))
        {
            _area1PlayerVortex.GetParent()?.RemoveChild(_area1PlayerVortex);
            _area1PlayerVortex.QueueFree();
        }
        _area1PlayerVortex = null;
        _area1CoreSphere = null;
        if (_area1QuasarBeam != null && GodotObject.IsInstanceValid(_area1QuasarBeam))
        {
            _area1QuasarBeam.GetParent()?.RemoveChild(_area1QuasarBeam);
            _area1QuasarBeam.QueueFree();
        }
        _area1QuasarBeam = null;
        _area1Time = 0f;
    }

    private void InitCampaignPresentation()
    {
        if (_submergedLensLayer != null && GodotObject.IsInstanceValid(_submergedLensLayer))
            _submergedLensLayer.Visible = false;
        if (_debrisMmi != null && GodotObject.IsInstanceValid(_debrisMmi))
            _debrisMmi.Visible = false;
        if (_shearArcMeshInst != null && GodotObject.IsInstanceValid(_shearArcMeshInst))
            _shearArcMeshInst.Visible = false;
        if (_cometBoltsMmi != null && GodotObject.IsInstanceValid(_cometBoltsMmi))
            _cometBoltsMmi.Visible = false;
        if (_impactFlaresMmi != null && GodotObject.IsInstanceValid(_impactFlaresMmi))
            _impactFlaresMmi.Visible = false;
        if (_chasmBubblesMmi != null && GodotObject.IsInstanceValid(_chasmBubblesMmi))
            _chasmBubblesMmi.Visible = false;

        bool abyss = _view == AreaView.Abyss;
        if (_env != null)
        {
            _env.BackgroundColor = abyss ? new Color(0.004f, 0.020f, 0.040f, 1.0f) : new Color(0.010f, 0.024f, 0.056f, 1.0f);
            _env.AmbientLightColor = abyss ? new Color(0.20f, 0.42f, 0.56f, 1.0f) : new Color(0.22f, 0.30f, 0.48f, 1.0f);
            _env.AmbientLightEnergy = abyss ? 0.62f : 0.36f;
            _env.GlowEnabled = true;
            _env.GlowIntensity = 0.45f;
            _env.GlowBloom = 0.08f;
            _env.GlowHdrThreshold = 1.15f;
        }
        if (_sunKeyLight != null && GodotObject.IsInstanceValid(_sunKeyLight))
        {
            _sunKeyLight.Visible = true;
            _sunKeyLight.RotationDegrees = new Vector3(-48f, -32f, 0f);
            _sunKeyLight.LightColor = abyss ? new Color(0.62f, 0.90f, 1.00f) : new Color(0.86f, 0.95f, 1.00f);
            _sunKeyLight.LightEnergy = abyss ? 1.10f : 0.92f;
        }

        if (abyss)
        {
            _abyss = new AbyssalStageRenderer();
            _abyss.Build(this, _host.GetArena(2).World);
        }
        else
        {
            var arena = _host.GetArena(ScaleTiers.MinTier);
            var map = arena.StadiumMap ?? CellularStadiumGenerator.Generate(_host.WorldSeed);

            _stadiumRoot = new Node3D { Name = "Area1Root" };
            AddChild(_stadiumRoot);
            _stadiumRenderer = new IsometricStadiumRenderer();
            _stadiumRenderer.Build(_stadiumRoot, map);
            _stadiumRenderer.AttachForegroundToCamera(_cam);

            // Under the stadium's root, so the crossing shrinks and frees them together with the rest of Area 1.
            Area1PropScatter.Build(_stadiumRoot, map, _host.WorldSeed);

            _area1Pool = new Area1CreaturePool();
            _area1Pool.Init(_stadiumRoot, maxMites: 36, maxSwimmers: 36, maxShards: 256);
        }

        _area1PlayerVortex = new BeautySingularity { Name = "Area1PlayerVortex" };
        AddChild(_area1PlayerVortex);
        _area1PlayerVortex.Init();
        _area1PlayerVortex.ClearTethers();

        // Pure black unshaded core sphere ensures the event horizon center never washes out
        var coreMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = Colors.Black,
        };
        if (abyss)
        {
            // Area 2's creatures are transparent sprites, so the core joins that pass, after them and before the vortex.
            coreMat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            coreMat.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always;
            coreMat.RenderPriority = 0;
        }
        _area1CoreSphere = new MeshInstance3D
        {
            Name = "EventHorizonBlackCore",
            Mesh = new SphereMesh { Radius = 0.88f, Height = 1.76f, RadialSegments = 20, Rings = 10 },
            MaterialOverride = coreMat,
            Position = new Vector3(0f, 0.1f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _area1PlayerVortex.AddChild(_area1CoreSphere);

        var beamMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.35f, 0.92f, 1.0f, 0.92f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _area1QuasarBeam = new MeshInstance3D
        {
            Name = "Area1QuasarLanceBeam",
            Mesh = new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.25f, Height = 26f, RadialSegments = 12 },
            MaterialOverride = beamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_area1QuasarBeam);
    }

    private void ConfigureWorldEnvironment()
    {
        _worldEnv = GetTree()?.Root?.FindChild("WorldEnvironment", true, false) as WorldEnvironment;
        _env = _worldEnv?.Environment;
        if (_env != null)
        {
            _env.BackgroundMode = Godot.Environment.BGMode.Color;
            _env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            _env.AmbientLightColor = CosmicAmbientColor;
            _env.AmbientLightEnergy = 0.65f;
            _env.TonemapMode = Godot.Environment.ToneMapper.Aces;
            _env.GlowEnabled = true;
            _env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
            _env.GlowIntensity = 0.85f;
            _env.GlowBloom = 0.14f;
            _env.GlowHdrThreshold = 0.90f;

            // Top-down camera sits ~220-520+ units above the gameplay plane; exponential depth fog blacks out the arena.
            _env.FogEnabled = false;
            _env.FogDensity = 0f;
            ApplyAqueousEnvironment(_currentAqueousFactor);
        }

        _sunKeyLight = GetTree()?.Root?.FindChild("SunKeyLight", true, false) as DirectionalLight3D;
        int sunInitTier = _host != null && _host.Singularities.Count > 0 ? _host.Singularities[0].TierIndex : 1;
        ApplyTierSunLighting(sunInitTier);
    }

    private void ApplyTierSunLighting(int tier)
    {
        if (_sunKeyLight == null || !GodotObject.IsInstanceValid(_sunKeyLight)) return;
        int clamped = Math.Clamp(tier, ScaleTiers.MinTier, ScaleTiers.MaxTier);
        _sunKeyLight.Visible = true;
        _sunKeyLight.LightEnergy = clamped == 4 ? 1.50f : 1.35f;
        _sunKeyLight.LightColor = SunTierColors[clamped];
        _sunKeyLight.LightCullMask = uint.MaxValue;
    }

    private static float ComputeTargetAqueousFactor(int tierIndex)
    {
        if (tierIndex <= 2) return 1.0f;
        return 0.0f;
    }

    private void ApplyAqueousEnvironment(float aqueous)
    {
        if (_env == null) return;
        _env.BackgroundColor = CosmicBgColor.Lerp(AqueousBgColor, aqueous);
        _env.AmbientLightColor = CosmicAmbientColor.Lerp(AqueousAmbientColor, aqueous);
        _env.AmbientLightEnergy = 0.65f;
    }

    private Layer EnsureLayer(int tier)
    {
        if (_layers.TryGetValue(tier, out var l)) return l;
        var world = _host.GetArena(tier).World;
        l = new Layer { Root = new Node3D { Name = $"Tier{tier}Layer" } };
        AddChild(l.Root);

        var bg = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(8000f, 8000f) },
            Position = new Vector3(0f, -2f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        string depthShaderPath = tier == 3 && ResourceLoader.Exists("res://shaders/orbital_depth.gdshader")
            ? "res://shaders/orbital_depth.gdshader"
            : "res://shaders/depth_grid.gdshader";
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(depthShaderPath),
            RenderPriority = -2,
        };
        mat.SetShaderParameter("tier_color", TierColors[tier]);
        mat.SetShaderParameter("tier_index", (float)tier);
        mat.SetShaderParameter("grid_scale", 25f + tier * 6f);
        mat.SetShaderParameter(ParamAqueousFactor, _currentAqueousFactor);
        bg.MaterialOverride = mat;
        l.Plane = bg;
        l.Material = mat;
        l.Root.AddChild(bg);

        l.Bridge = new MultiMeshBridge();
        l.Root.AddChild(l.Bridge);
        l.Bridge.Bind(world, TierColors[tier], "res://shaders/matter_disc.gdshader");
        if (world.Topology != null)
        {
            world.Topology.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
            l.TerrainRoot = TerrainMeshBuilder.Build(world, tier);
            l.TerrainBarriers = l.TerrainRoot.GetNodeOrNull<MeshInstance3D>("TerrainBarriers");
            l.BarrierRevision = world.Topology.BarrierRevision;
            l.Root.AddChild(l.TerrainRoot);
            FindLayerScenery(l);
        }
        if (tier == 3)
        {
            var orbitalMap = world.OrbitalMap ?? OrbitalGridGenerator.Generate(_host.WorldSeed, ScaleTiers.WorldExtent);
            var landmarks = new OrbitalLandmarks { Name = "OrbitalLandmarks" };
            l.Root.AddChild(landmarks);
            landmarks.Rebuild(orbitalMap, world);
            l.OrbitalLandmarks = landmarks;
        }
        _layers[tier] = l;
        return l;
    }

    private void EnsureSingularitySlotCapacity(int id)
    {
        if (id < _prevPos.Length) return;
        int newSize = Math.Max(_prevPos.Length * 2, id + 16);
        int oldLen = _prevSimTier.Length;
        System.Array.Resize(ref _prevPos, newSize);
        System.Array.Resize(ref _prevSimTier, newSize);
        System.Array.Resize(ref _prevConsumed, newSize);
        System.Array.Resize(ref _consumePulses, newSize);
        for (int i = oldLen; i < newSize; i++) _prevSimTier[i] = -1;
    }

    /// <summary>Call before each sim tick.</summary>
    public void Capture()
    {
        if (_view != AreaView.Classic)
        {
            foreach (var s in _host.Singularities)
            {
                EnsureSingularitySlotCapacity(s.Id);
                var (a, i) = _host.SlotOf(s.Id);
                _prevPos[s.Id] = a.World.Attractors[i].Position;
                _prevSimTier[s.Id] = a.TierIndex;
            }
            _area1Pool?.Capture(_host.GetArena(ScaleTiers.MinTier).World);
            _abyss?.Capture();
            return;
        }
        foreach (var l in _layers.Values) l.Bridge.Capture();
        foreach (var s in _host.Singularities)
        {
            EnsureSingularitySlotCapacity(s.Id);
            var (a, i) = _host.SlotOf(s.Id);
            _prevPos[s.Id] = a.World.Attractors[i].Position;
            _prevSimTier[s.Id] = a.TierIndex;
        }
        var t1World = _host.GetArena(ScaleTiers.MinTier).World;
        for (int i = 0; i < t1World.BodyCount; i++)
        {
            ref readonly var b = ref t1World.Bodies[i];
            if (b.Alive != 0 && MultiMeshBridge.IsOrganismVisual(b.VisualType))
            {
                _prevOrganismPos[b.EntityId] = b.Position;
            }
        }
    }

    public bool PresentationFrozen { get; set; }

    public void Refresh(int focusTier, float alpha, float dt = -1f)
    {
        float clampedAlpha = Mathf.Clamp(alpha, 0f, 1f);
        float frameDt = PresentationFrozen ? 0f : dt >= 0f ? Mathf.Min(dt, 0.05f) : Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);
        if (_view != AreaView.Classic)
        {
            // Title-screen demos and debug tools change area without a crossing.
            if (!_leaving && _view != ViewForPlayer()) SwitchToPlayerArea();
            if (_view != AreaView.Classic)
            {
                RefreshCampaign(clampedAlpha, frameDt);
                return;
            }
        }
        if (focusTier != _focusTier)
        {
            _focusTier = focusTier;
            _hasSmoothedFocusY = false;
            ApplyTierSunLighting(focusTier);
            _staleLayerKeys.Clear();
            foreach (var kv in _layers)
            {
                if (kv.Key > focusTier || kv.Key < focusTier - BackgroundLayers)
                    _staleLayerKeys.Add(kv.Key);
            }
            for (int idx = 0; idx < _staleLayerKeys.Count; idx++)
            {
                int staleKey = _staleLayerKeys[idx];
                var staleLayer = _layers[staleKey];
                _reparentVisualKeys.Clear();
                foreach (var vk in _visuals)
                {
                    if (vk.Value.GetParent() == staleLayer.Root)
                        _reparentVisualKeys.Add(vk.Key);
                }
                for (int vi = 0; vi < _reparentVisualKeys.Count; vi++)
                {
                    int vId = _reparentVisualKeys[vi];
                    _visuals[vId].Reparent(this, false);
                    _visualTier[vId] = -1;
                }
                if (staleKey == ScaleTiers.MinTier)
                {
                    ReleaseAllOrganismsToPool();
                }
                staleLayer.OrbitalLandmarks?.ClearLandmarks();
                staleLayer.Root.QueueFree();
                _layers.Remove(staleKey);
            }
        }

        bool tier1OrganismsUpdated = false;
        for (int k = 0; k <= BackgroundLayers; k++)
        {
            int tier = focusTier - k;
            if (tier < ScaleTiers.MinTier) continue;
            var layer = EnsureLayer(tier);
            var world = _host.GetArena(tier).World;
            var topo = world.Topology;
            if (topo != null)
            {
                topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
                if (layer.BarrierRevision != topo.BarrierRevision)
                {
                    layer.BarrierRevision = topo.BarrierRevision;
                    if (layer.TerrainBarriers != null && GodotObject.IsInstanceValid(layer.TerrainBarriers))
                    {
                        layer.TerrainBarriers.Mesh = TerrainMeshBuilder.BuildBarrierMesh(world);
                    }
                    if (layer.TerrainRoot != null)
                    {
                        TerrainMeshBuilder.RebuildWallModules(layer.TerrainRoot, world, tier);
                        FindLayerScenery(layer);
                    }
                }
            }
            float sc = ScaleRebaser.BackgroundScale(focusTier, tier);
            layer.Root.Scale = new Vector3(sc, 1f, sc);
            layer.Root.Position = new Vector3(0, ScaleRebaser.BackgroundDepth(focusTier, tier, LayerSpacing), 0);
            float layerAlpha = k == 0 ? 1.0f : 0.04f;
            layer.Plane.Visible = (k == 0);
            if (layer.TerrainRoot != null) layer.TerrainRoot.Visible = (k == 0);
            if (k == 0 && layer.Scenery.Count > 0)
            {
                var player = new Vector4(FocusPos.X, MathF.Max(0f, world.SampleElevation(FocusPos)), FocusPos.Y, 1f);
                for (int i = 0; i < layer.Scenery.Count; i++) layer.Scenery[i].SetShaderParameter(ParamPlayerPos, player);
            }
            if (layer.OrbitalLandmarks != null)
            {
                layer.OrbitalLandmarks.Visible = (k == 0);
                if (k == 0) layer.OrbitalLandmarks.UpdateBossPose(world, frameDt);
            }
            layer.Material.SetShaderParameter(ParamLayerAlpha, layerAlpha);
            layer.Material.SetShaderParameter(ParamTierIndex, (float)tier);
            layer.Material.SetShaderParameter(ParamFocus, new Vector2(FocusPos.X * sc, FocusPos.Y * sc));
            layer.Material.SetShaderParameter(ParamAqueousFactor, _currentAqueousFactor);
            layer.Bridge.SetLayerAlpha(layerAlpha);
            float pullThreshold = k == 0 && _host.Singularities.Count > 0 ? _host.Singularities[0].Stats.PullThreshold : 0f;
            float focusHorizon = 0f;
            float focusInfluence = 0f;
            if (k == 0 && _host.Singularities.Count > 0)
            {
                var p0 = _host.Singularities[0];
                var (p0Arena, p0Idx) = _host.SlotOf(p0.Id);
                if (p0Arena.TierIndex == tier)
                {
                    focusHorizon = p0Arena.World.Attractors[p0Idx].HorizonRadius;
                    focusInfluence = p0Arena.World.Attractors[p0Idx].InfluenceRadius;
                }
            }
            Color tierLight = tier == 1 ? Tier1BioAccretionLight : PrimaryAccretionLight;
            bool useOrganismPool = tier == ScaleTiers.MinTier && _poolsInitialized && !layer.Bridge.Is3DOrganelleLayer;
            layer.Bridge.Upload(clampedAlpha, pullThreshold, FocusPos, focusHorizon, tierLight, useOrganismPool);

            if (useOrganismPool && k == 0)
            {
                UpdateTier1Organisms(_host.GetArena(tier).World, layer.Root, clampedAlpha, pullThreshold, focusHorizon, focusInfluence, layerAlpha);
                tier1OrganismsUpdated = true;
            }
        }
        if (!tier1OrganismsUpdated)
        {
            ReleaseAllOrganismsToPool();
        }

        foreach (var s in _host.Singularities)
        {
            EnsureSingularitySlotCapacity(s.Id);
            var (arena, idx) = _host.SlotOf(s.Id);
            int tier = arena.TierIndex;
            int displayTier = Math.Clamp(tier, focusTier - BackgroundLayers, focusTier);
            bool visible = s.Alive && tier >= focusTier - BackgroundLayers && tier <= focusTier + 1;
            if (!_visuals.TryGetValue(s.Id, out var v))
            {
                if (SingularityScene == null) continue;
                v = SingularityScene.Instantiate<SingularityVisual>();
                AddChild(v);
                v.SetArchetype(s.Archetype, s.IsRival);
                _visuals[s.Id] = v;
                _visualTier[s.Id] = -1;
            }
            v.Visible = visible;
            if (!visible) continue;
            ref var at = ref arena.World.Attractors[idx];
            if (_prevSimTier[s.Id] != tier)
            {
                _prevPos[s.Id] = at.Position;
                _prevSimTier[s.Id] = tier;
            }
            if (_visualTier[s.Id] != displayTier)
            {
                _visualTier[s.Id] = displayTier;
                v.Reparent(EnsureLayer(displayTier).Root, false);
            }
            var rawPos = System.Numerics.Vector2.Lerp(_prevPos[s.Id], at.Position, clampedAlpha);
            var p = tier != displayTier ? ScaleRebaser.ProjectPosition(rawPos, tier, displayTier) : rawPos;
            float rScale = tier > displayTier ? 10f : 1f;

            if (s.ConsumedCount > _prevConsumed[s.Id])
            {
                _prevConsumed[s.Id] = s.ConsumedCount;
                _consumePulses[s.Id] = 1.0f;
            }
            else if (_consumePulses[s.Id] > 0f)
            {
                _consumePulses[s.Id] = Mathf.Max(0f, _consumePulses[s.Id] - frameDt * 4.5f);
            }
            float pulse = _consumePulses[s.Id];

            float elevY = arena.World.SampleElevation(p);
            v.UpdateVisual(new Vector3(p.X, elevY + 1.2f, p.Y), at.HorizonRadius * rScale, at.Spin, s.SurgeTicks, s.JetTicks, at.InfluenceRadius * rScale, pulse, s.LanceDir, at.OrbitCount, s.PhaseParryTicks, displayTier, frameDt);
        }

        UpdateBossAndTacticalVfx(focusTier, clampedAlpha, frameDt);
    }

    /// <summary>Interpolated focus (local-tier coordinates) for the camera with smoothed terrain elevation Y.</summary>
    public Vector3 GetFocus(int playerId, float alpha, out int tier)
    {
        EnsureSingularitySlotCapacity(playerId);
        var (arena, idx) = _host.SlotOf(playerId);
        tier = arena.TierIndex;
        if (_leaving)
        {
            const float s = IsometricStadiumRenderer.SimToWorldScale;
            return new Vector3(_leavingPos.X * s, 0f, _leavingPos.Y * s);
        }
        ref var at = ref arena.World.Attractors[idx];
        if (_prevSimTier[playerId] != tier)
        {
            _prevPos[playerId] = at.Position;
            _prevSimTier[playerId] = tier;
            _hasSmoothedFocusY = false;
        }
        var p = System.Numerics.Vector2.Lerp(_prevPos[playerId], at.Position, Mathf.Clamp(alpha, 0f, 1f));
        FocusPos = p;
        float targetY = arena.World.SampleElevation(p);
        if (!_hasSmoothedFocusY)
        {
            _smoothedFocusY = targetY;
            _hasSmoothedFocusY = true;
        }
        else
        {
            float dt = Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);
            float t = 1f - MathF.Exp(-6.0f * dt);
            _smoothedFocusY = Mathf.Lerp(_smoothedFocusY, targetY, t);
        }
        return _view != AreaView.Classic
            ? new Vector3(p.X * IsometricStadiumRenderer.SimToWorldScale, _smoothedFocusY * IsometricStadiumRenderer.SimToWorldScale, p.Y * IsometricStadiumRenderer.SimToWorldScale)
            : new Vector3(p.X, _smoothedFocusY, p.Y);
    }

    private float FocusHorizon => _host.Singularities.Count > 0 ? _host.Singularities[0].Stats.HorizonRadius : 0f;

    /// <summary>Lash strikes first, then the nearest prey being pulled, drawn with the player vortex's own pull lines.</summary>
    private void SyncAbyssPullLines(GravityWorld world)
    {
        if (_area1PlayerVortex == null) return;
        const int slots = BeautySingularity.TetherSlots;
        const float scale = IsometricStadiumRenderer.SimToWorldScale;
        int used = 0;
        for (int i = 0; i < world.ShearLineCount && used < slots; i++)
        {
            var end = world.ShearLines[i].End;
            _area1PlayerVortex.SetTetherTarget(used++, new Vector3(end.X * scale, world.SampleElevation(end) * scale + 1f, end.Y * scale), true, false, 2.2f);
        }
        for (int i = 0; i < world.BodyCount && used < slots; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class == BodyClass.Sub || b.Class == BodyClass.Debris || b.Strain <= 0.08f && b.OrbitState != 1) continue;
            if (System.Numerics.Vector2.DistanceSquared(b.Position, FocusPos) > 260f * 260f) continue;
            _area1PlayerVortex.SetTetherTarget(used, new Vector3(b.Position.X * scale, world.SampleElevation(b.Position) * scale + 0.65f, b.Position.Y * scale), true, (used & 1) == 1, 1.2f + MathF.Min(b.Strain, 1.5f) * 0.8f);
            used++;
        }
        for (; used < slots; used++) _area1PlayerVortex.SetTetherTarget(used, Vector3.Zero, false, false);
    }

    private void RefreshCampaign(float alpha, float dt)
    {
        _area1Time += dt;
        var arena = _host.GetArena(_view == AreaView.Abyss ? 2 : ScaleTiers.MinTier);
        var world = arena.World;
        Vector3 vortexWorldPos = Vector3.Zero;

        if (_host.Singularities.Count > 0 && _area1PlayerVortex != null)
        {
            var s0 = _host.Singularities[0];
            EnsureSingularitySlotCapacity(s0.Id);
            var (sa, sIdx) = _host.SlotOf(s0.Id);
            ref readonly var at = ref sa.World.Attractors[sIdx];
            if (_prevSimTier[s0.Id] != sa.TierIndex)
            {
                _prevPos[s0.Id] = at.Position;
                _prevSimTier[s0.Id] = sa.TierIndex;
            }
            var p = _leaving ? _leavingPos : System.Numerics.Vector2.Lerp(_prevPos[s0.Id], at.Position, alpha);
            FocusPos = p;
            float elevY = world.SampleElevation(p) * IsometricStadiumRenderer.SimToWorldScale;
            vortexWorldPos = new Vector3(p.X * IsometricStadiumRenderer.SimToWorldScale, elevY + 0.95f, p.Y * IsometricStadiumRenderer.SimToWorldScale);
            // Presentation only: the simulated horizon and attractor radii are unchanged.
            float vortexScale = Mathf.Clamp(0.42f + at.HorizonRadius * 0.022f, 0.54f, 0.72f);
            _area1PlayerVortex.Visible = s0.Alive;
            // The camera-facing rings span several metres: at a raised
            // bridge the lower half intersects the terrain depth buffer.
            // Move only the presentation along the view ray, and compensate
            // scale for perspective so aim, screen centre and radius stay put.
            Vector3 visualPos = vortexWorldPos;
            if (_cam != null)
            {
                Vector3 toCamera = ToLocal(_cam.GlobalPosition) - vortexWorldPos;
                float distance = toCamera.Length();
                if (distance > 4f)
                {
                    const float clearance = 2.2f;
                    float depthFactor = 1f - clearance / distance;
                    visualPos += toCamera * (1f - depthFactor);
                    if (_cam.Projection == Camera3D.ProjectionType.Perspective)
                        vortexScale *= depthFactor;
                }
            }
            _area1PlayerVortex.Position = visualPos;
            _area1PlayerVortex.Scale = Vector3.One * vortexScale;

            if (s0.SurgeTicks > 0 || s0.LashCooldownTicks >= Singularity.BaseLashCooldownTicks - 2)
                _area1PlayerVortex.TriggerSurgePulse(0.85f);

            _area1PlayerVortex.UpdateVortex(_area1Time, dt);

            if (_area1QuasarBeam != null)
            {
                bool beamOn = s0.Alive && s0.JetTicks > 0 && !_leaving;
                _area1QuasarBeam.Visible = beamOn;
                if (beamOn)
                {
                    float beamYaw = MathF.Atan2(s0.LanceDir.X, s0.LanceDir.Y);
                    Vector3 dir3 = new(s0.LanceDir.X, 0f, s0.LanceDir.Y);
                    _area1QuasarBeam.Position = vortexWorldPos + dir3 * 13f;
                    _area1QuasarBeam.Rotation = new Vector3(MathF.PI * 0.5f, beamYaw, 0f);
                }
            }
        }

        _stadiumRenderer?.Sync(world, arena.Stage, vortexWorldPos, dt);
        if (!_leaving) _area1Pool?.SyncFromWorld(world, alpha, dt);
        _abyss?.Sync(alpha, FocusPos, _host.Singularities.Count > 0 ? _host.Singularities[0].Stats.PullThreshold : 0f, FocusHorizon, dt);
        if (_abyss != null) SyncAbyssPullLines(world);
    }

    private void EnsureOrganismPools()
    {
        if (_poolsInitialized) return;
        AmoebaScene ??= GD.Load<PackedScene>("res://scenes/organisms/AmoebaVisual.tscn");
        RotiferScene ??= GD.Load<PackedScene>("res://scenes/organisms/RotiferVisual.tscn");
        CiliateScene ??= GD.Load<PackedScene>("res://scenes/organisms/CiliateVisual.tscn");
        if (AmoebaScene == null || RotiferScene == null || CiliateScene == null) return;

        PopulatePool(_amoebaPool, AmoebaScene, 32);
        PopulatePool(_rotiferPool, RotiferScene, 128);
        PopulatePool(_ciliatePool, CiliateScene, 256);
        _poolsInitialized = true;
    }

    private void PopulatePool(Stack<OrganismVisual> pool, PackedScene scene, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var inst = scene.Instantiate<OrganismVisual>();
            inst.Visible = false;
            AddChild(inst);
            pool.Push(inst);
        }
    }

    private void ReleaseAllOrganismsToPool()
    {
        if (_activeOrganisms.Count == 0) return;
        foreach (var kv in _activeOrganisms)
        {
            ReturnOrganismToPool(kv.Value);
        }
        _activeOrganisms.Clear();
    }

    private void ReturnOrganismToPool(OrganismVisual v)
    {
        if (!GodotObject.IsInstanceValid(v)) return;
        v.Visible = false;
        if (v.GetParent() != this)
        {
            v.Reparent(this, false);
        }
        switch (v.Kind)
        {
            case OrganismKind.Amoeba: _amoebaPool.Push(v); break;
            case OrganismKind.Rotifer: _rotiferPool.Push(v); break;
            default: _ciliatePool.Push(v); break;
        }
    }

    private OrganismVisual? AcquireOrganism(OrganismKind kind)
    {
        return kind switch
        {
            OrganismKind.Amoeba => _amoebaPool.Count > 0 ? _amoebaPool.Pop() : null,
            OrganismKind.Rotifer => _rotiferPool.Count > 0 ? _rotiferPool.Pop() : null,
            _ => _ciliatePool.Count > 0 ? _ciliatePool.Pop() : null,
        };
    }

    private void UpdateTier1Organisms(GravityWorld world, Node3D layerRoot, float alpha, float pullThreshold, float focusHorizon, float focusInfluence, float layerAlpha)
    {
        _seenOrganisms.Clear();
        var bodies = world.Bodies;
        int n = world.BodyCount;

        for (int i = 0; i < n; i++)
        {
            ref readonly var b = ref bodies[i];
            if (b.Alive == 0 || !MultiMeshBridge.IsOrganismVisual(b.VisualType) || b.VisualType == BioVisual.MitoticLeviathan) continue;

            OrganismKind kind = b.VisualType switch
            {
                BioVisual.MitoticLeviathan or BioVisual.MitoticDaughter => OrganismKind.Amoeba,
                BioVisual.Lysosome => OrganismKind.Rotifer,
                _ => OrganismKind.Ciliate,
            };

            if (!_activeOrganisms.TryGetValue(b.EntityId, out var vis) || !GodotObject.IsInstanceValid(vis))
            {
                vis = AcquireOrganism(kind);
                if (vis == null) continue;
                _activeOrganisms[b.EntityId] = vis;
                float initAng = (b.EntityId * 2654435761u & 0xFFFFu) * (MathF.Tau / 65536f);
                vis.BindEntity(b.EntityId, b.ArmorPlates, initAng);
                if (vis.GetParent() != layerRoot)
                {
                    vis.Reparent(layerRoot, false);
                }
                vis.Visible = true;
            }
            else if (vis.GetParent() != layerRoot)
            {
                vis.Reparent(layerRoot, false);
            }

            _seenOrganisms.Add(b.EntityId);

            var prev = _prevOrganismPos.TryGetValue(b.EntityId, out var p0) ? p0 : b.Position;
            var bp = (b.Position - prev).LengthSquared() > 10000f
                ? b.Position
                : System.Numerics.Vector2.Lerp(prev, b.Position, alpha);

            float radius = b.VisualType switch
            {
                BioVisual.MitoticLeviathan => MathF.Max(130f, GravityWorld.HazardRadius(b.Mass) * 8f),
                BioVisual.MitoticDaughter => GravityWorld.HazardRadius(b.Mass) * 1.4f,
                BioVisual.Lysosome or BioVisual.ViralCapsid => GravityWorld.HazardRadius(b.Mass),
                _ => 8.0f + 2.8f * MathF.Sqrt(b.Mass),
            };

            var toFocus = FocusPos - bp;
            float toLenSq = toFocus.LengthSquared();
            float dist = toLenSq > 1e-4f ? MathF.Sqrt(toLenSq) : 0f;
            var pullDir = dist > 1e-2f ? toFocus / dist : new System.Numerics.Vector2(1f, 0f);
            bool canEat = pullThreshold >= b.MassResistance;
            float proxPull = 0f;
            if (focusInfluence > focusHorizon && dist < focusInfluence)
            {
                proxPull = 1f - Math.Clamp((dist - focusHorizon) / Math.Max(focusInfluence - focusHorizon, 1f), 0f, 1f);
                if (!canEat) proxPull *= 0.35f;
            }
            float siphonStrain = MathF.Max(b.Strain, proxPull);

            vis.UpdateState(
                new Vector3(bp.X, 1.35f, bp.Y),
                b.Velocity,
                radius,
                canEat,
                siphonStrain,
                pullDir,
                b.ArmorPlates,
                layerAlpha,
                1f / 60f);
        }

        if (_activeOrganisms.Count > _seenOrganisms.Count)
        {
            _staleOrganismIds.Clear();
            foreach (var kv in _activeOrganisms)
            {
                if (!_seenOrganisms.Contains(kv.Key))
                {
                    _staleOrganismIds.Add(kv.Key);
                }
            }
            for (int i = 0; i < _staleOrganismIds.Count; i++)
            {
                uint id = _staleOrganismIds[i];
                if (_activeOrganisms.TryGetValue(id, out var staleVis))
                {
                    ReturnOrganismToPool(staleVis);
                    _activeOrganisms.Remove(id);
                }
                _prevOrganismPos.Remove(id);
            }
        }
    }

    public override void _Process(double delta)
    {
        if (_host == null || PresentationFrozen) return;
        if (_view != AreaView.Classic)
        {
            if (_submergedLensLayer != null && GodotObject.IsInstanceValid(_submergedLensLayer))
                _submergedLensLayer.Visible = false;
            if (_debrisMmi != null && GodotObject.IsInstanceValid(_debrisMmi))
                _debrisMmi.Visible = false;
            return;
        }
        float dt = (float)Math.Min(delta, 0.1);
        if (dt <= 0f) return;

        int activeTier = _focusTier > 0
            ? _focusTier
            : (_host.Singularities.Count > 0 ? _host.Singularities[0].TierIndex : 1);
        float targetAqueous = ComputeTargetAqueousFactor(activeTier);
        if (MathF.Abs(_currentAqueousFactor - targetAqueous) > 1e-4f)
        {
            _currentAqueousFactor = Mathf.Lerp(_currentAqueousFactor, targetAqueous, 1f - Mathf.Exp(-2.2f * dt));
        }
        else
        {
            _currentAqueousFactor = targetAqueous;
        }
        ApplyAqueousEnvironment(_currentAqueousFactor);
        if (_sunKeyLight != null && GodotObject.IsInstanceValid(_sunKeyLight))
        {
            _sunKeyLight.LightColor = activeTier == 3
                ? new Color(1.0f, 0.96f, 0.88f)
                : (activeTier <= 2 ? new Color(0.88f, 0.96f, 1.0f) : new Color(0.95f, 0.88f, 1.0f));
        }

        UpdateForegroundDebris(dt);
        UpdateSubmergedLens();
    }

    public override void _ExitTree()
    {
        DisposeCampaignPresentation();
        if (_debrisMmi != null && GodotObject.IsInstanceValid(_debrisMmi))
        {
            _debrisMmi.GetParent()?.RemoveChild(_debrisMmi);
            _debrisMmi.QueueFree();
        }
        _debrisMmi = null;
        _debrisMm = null;
        _debrisMat = null;
    }

    private void InitSubmergedLens()
    {
        if (_submergedLensLayer != null && GodotObject.IsInstanceValid(_submergedLensLayer))
        {
            if (_submergedLensLayer.GetParent() != null)
            {
                _submergedLensLayer.GetParent().RemoveChild(_submergedLensLayer);
            }
            _submergedLensLayer.QueueFree();
        }
        _submergedLensLayer = null;
        _submergedLensRect = null;
        _submergedLensMat = null;

        if (_cam != null && GodotObject.IsInstanceValid(_cam))
        {
            var legacyCamLens = _cam.GetNodeOrNull<Node>("SubmergedCameraLens");
            if (legacyCamLens != null && GodotObject.IsInstanceValid(legacyCamLens))
            {
                _cam.RemoveChild(legacyCamLens);
                legacyCamLens.QueueFree();
            }
        }

        var existingLayer = GetNodeOrNull<CanvasLayer>("SubmergedLensLayer");
        if (existingLayer != null && GodotObject.IsInstanceValid(existingLayer))
        {
            RemoveChild(existingLayer);
            existingLayer.QueueFree();
        }

        const string submergedShaderPath = "res://shaders/submerged_camera.gdshader";
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>(submergedShaderPath),
        };
        mat.SetShaderParameter(ParamLayerAlpha, _currentAqueousFactor);
        _submergedLensMat = mat;

        // Render after the full 3D opaque + transparent scene and beneath HudOverlay (Layer 1) / CodexOverlay (Layer 20).
        _submergedLensLayer = new CanvasLayer
        {
            Name = "SubmergedLensLayer",
            Layer = -1,
            Visible = _currentAqueousFactor > 0.01f,
        };

        _submergedLensRect = new ColorRect
        {
            Name = "SubmergedCameraLens",
            Material = mat,
            Color = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _submergedLensRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        _submergedLensLayer.AddChild(_submergedLensRect);
        AddChild(_submergedLensLayer);
    }

    private void UpdateSubmergedLens()
    {
        if (_submergedLensLayer == null || _submergedLensRect == null || _submergedLensMat == null) return;
        _submergedLensLayer.Visible = true;
        _submergedLensRect.Visible = true;
        _submergedLensMat.SetShaderParameter(ParamLayerAlpha, 0.85f);
    }

    private void InitForegroundDebris()
    {
        if (_debrisMmi != null && GodotObject.IsInstanceValid(_debrisMmi))
        {
            if (_debrisMmi.GetParent() != null)
            {
                _debrisMmi.GetParent().RemoveChild(_debrisMmi);
            }
            _debrisMmi.QueueFree();
        }
        _debrisMmi = null;
        _debrisMm = null;
        _debrisMat = null;

        if (_cam == null || !GodotObject.IsInstanceValid(_cam)) return;

        var existing = _cam.GetNodeOrNull<MultiMeshInstance3D>("ForegroundAqueousDebris");
        if (existing != null && GodotObject.IsInstanceValid(existing))
        {
            _cam.RemoveChild(existing);
            existing.QueueFree();
        }

        const string debrisShaderPath = "res://shaders/foreground_bokeh_debris.gdshader";
        var mat = new ShaderMaterial
        {
            Shader = ResourceLoader.Exists(debrisShaderPath) ? GD.Load<Shader>(debrisShaderPath) : null,
            RenderPriority = 3,
        };
        mat.SetShaderParameter(ParamDebrisTint, DebrisTintColor);
        mat.SetShaderParameter(ParamFocalDistance, 4.0f);
        mat.SetShaderParameter(ParamLayerAlpha, _currentAqueousFactor);
        mat.SetShaderParameter(ParamCamVelocity, Vector2.Zero);
        mat.SetShaderParameter(ParamTurbulenceStrength, 0.25f);
        _debrisMat = mat;

        var quad = new QuadMesh
        {
            Size = new Vector2(0.28f, 0.28f),
            Material = mat,
        };

        _debrisMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = quad,
            InstanceCount = DebrisCount,
            VisibleInstanceCount = DebrisCount,
        };

        _debrisMmi = new MultiMeshInstance3D
        {
            Name = "ForegroundAqueousDebris",
            Multimesh = _debrisMm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-60f, -60f, -20f), new Vector3(120f, 120f, 25f)),
            Visible = _currentAqueousFactor > 0.01f,
        };
        _cam.AddChild(_debrisMmi);

        uint rng = 0x9E3779B9u;
        for (int i = 0; i < DebrisCount; i++)
        {
            float rx = NextUnitFloat(ref rng);
            float ry = NextUnitFloat(ref rng);
            float rz = NextUnitFloat(ref rng);
            float rScale = NextUnitFloat(ref rng);
            float rPhaseX = NextUnitFloat(ref rng);
            float rPhaseY = NextUnitFloat(ref rng);
            float rFreqX = NextUnitFloat(ref rng);
            float rFreqY = NextUnitFloat(ref rng);
            float rSeed = NextUnitFloat(ref rng);
            float rKind = NextUnitFloat(ref rng);

            float maxSpawnZ = rKind >= 0.65f ? DebrisWrapNearZ : DebrisNearZ;
            float z = Mathf.Lerp(DebrisFarZ, maxSpawnZ, rz);
            float nearT = (z - DebrisFarZ) / (maxSpawnZ - DebrisFarZ); // 0 far (-6), 1 near
            float edgeBias = MathF.Max(MathF.Abs(rx * 2f - 1f), MathF.Abs(ry * 2f - 1f));
            float debrisScale = (rScale > 0.88f && edgeBias > 0.55f)
                ? Mathf.Lerp(1.10f, 1.45f, (rScale - 0.88f) / 0.12f)
                : Mathf.Lerp(0.35f, 1.10f, MathF.Min(rScale / 0.88f, 1.0f));
            _debris[i] = new DebrisParticle
            {
                X = (rx * 2f - 1f) * DebrisSpanX,
                Y = (ry * 2f - 1f) * DebrisSpanY,
                Z = z,
                Parallax = Mathf.Lerp(1.4f, 2.2f, nearT),
                Scale = debrisScale,
                PhaseX = rPhaseX * MathF.Tau,
                PhaseY = rPhaseY * MathF.Tau,
                FreqX = Mathf.Lerp(0.35f, 0.95f, rFreqX),
                FreqY = Mathf.Lerp(0.30f, 0.85f, rFreqY),
                Seed = rSeed,
                Kind = rKind,
            };
        }

        UploadDebrisBuffer(0f);
    }

    private void UpdateForegroundDebris(float dt)
    {
        if (_debrisMmi == null || _debrisMm == null || _debrisMat == null || _cam == null || !GodotObject.IsInstanceValid(_cam))
            return;

        _debrisMmi.Visible = true;
        float effAlpha = Mathf.Max(0.45f, _currentAqueousFactor);

        _debrisTime += dt;

        // Detect skill activation or tier ascension impulses from focused player
        if (_host.Singularities.Count > 0)
        {
            var s = _host.Singularities[0];
            if (s.SurgeTicks > _prevSurgeTicks || s.JetTicks > _prevJetTicks || s.PhaseParryTicks > _prevPhaseParryTicks)
            {
                _turbulenceImpulse = MathF.Min(2.0f, _turbulenceImpulse + 0.85f);
            }
            if (s.TierIndex > _prevDebrisTier)
            {
                _turbulenceImpulse = MathF.Min(2.0f, _turbulenceImpulse + 1.5f);
            }
            _prevSurgeTicks = s.SurgeTicks;
            _prevJetTicks = s.JetTicks;
            _prevPhaseParryTicks = s.PhaseParryTicks;
            _prevDebrisTier = s.TierIndex;
        }
        _turbulenceImpulse = MathF.Max(0f, _turbulenceImpulse - dt * 2.4f);

        Vector3 camPos = _cam.GlobalPosition;
        Vector3 worldDelta = _hasLastCamPos ? (camPos - _lastCamPos) : Vector3.Zero;
        _lastCamPos = camPos;
        _hasLastCamPos = true;

        var camBasis = _cam.GlobalBasis;
        float localDx = worldDelta.Dot(camBasis.X);
        float localDy = worldDelta.Dot(camBasis.Y);

        Vector2 instVel = new(localDx / dt, localDy / dt);
        _smoothedCamVel = _smoothedCamVel.Lerp(instVel, 1f - MathF.Exp(-10f * dt));

        float turbulence = 0.25f + _turbulenceImpulse;
        _debrisMat.SetShaderParameter(ParamLayerAlpha, effAlpha);
        _debrisMat.SetShaderParameter(ParamCamVelocity, _smoothedCamVel);
        _debrisMat.SetShaderParameter(ParamTurbulenceStrength, turbulence);

        float swirlStrength = _turbulenceImpulse * 1.35f;
        for (int i = 0; i < DebrisCount; i++)
        {
            ref var p = ref _debris[i];
            float driftX = MathF.Sin(_debrisTime * p.FreqX + p.PhaseX) * 0.28f * dt;
            float driftY = MathF.Cos(_debrisTime * p.FreqY + p.PhaseY) * 0.24f * dt;

            if (p.Kind >= 0.65f)
            {
                // Rising refractive water bubbles drift upward (+Y) and toward the camera lens (+Z)
                float riseSpeed = Mathf.Lerp(0.35f, 0.75f, p.Seed);
                float approachSpeed = Mathf.Lerp(0.30f, 0.65f, (p.Kind - 0.65f) / 0.35f);
                driftY += riseSpeed * dt;
                p.Z += approachSpeed * dt;
                if (p.Z > DebrisWrapNearZ)
                {
                    p.Z = DebrisFarZ + (p.Z - DebrisWrapNearZ);
                    if (p.Z > DebrisWrapNearZ) p.Z = DebrisFarZ;
                }
            }

            if (swirlStrength > 0.01f)
            {
                driftX += MathF.Cos(_debrisTime * 3.7f + p.Seed * MathF.Tau) * swirlStrength * dt;
                driftY += MathF.Sin(_debrisTime * 3.3f + p.Seed * MathF.Tau) * swirlStrength * dt;
            }

            p.X = WrapCoord(p.X - localDx * p.Parallax + driftX, DebrisSpanX);
            p.Y = WrapCoord(p.Y - localDy * p.Parallax + driftY, DebrisSpanY);
        }

        UploadDebrisBuffer(_debrisTime);
    }

    private void UploadDebrisBuffer(float time)
    {
        if (_debrisMm == null) return;
        var buf = _debrisBuffer;
        for (int i = 0; i < DebrisCount; i++)
        {
            ref readonly var p = ref _debris[i];
            int o = i * DebrisStride;

            bool isBubble = p.Kind >= 0.65f;
            float maxZ = isBubble ? DebrisWrapNearZ : DebrisNearZ;
            float nearT = Math.Clamp((p.Z - DebrisFarZ) / (maxZ - DebrisFarZ), 0f, 1f);
            float pulse = 0.88f + 0.12f * MathF.Sin(time * 1.4f + p.PhaseX);
            float approachExpand = isBubble ? Mathf.Lerp(0.85f, 1.65f, nearT) : 1.0f;
            float sc = p.Scale * pulse * approachExpand;

            buf[o + 0] = sc;  buf[o + 1] = 0f; buf[o + 2] = 0f;  buf[o + 3] = p.X;
            buf[o + 4] = 0f;  buf[o + 5] = sc; buf[o + 6] = 0f;  buf[o + 7] = p.Y;
            buf[o + 8] = 0f;  buf[o + 9] = 0f; buf[o + 10] = sc; buf[o + 11] = p.Z;

            float tintMix = p.Kind;
            float zFade = isBubble
                ? Mathf.SmoothStep(0.0f, 0.10f, nearT) * Mathf.SmoothStep(1.0f, 0.90f, nearT)
                : 1.0f;
            buf[o + 12] = Mathf.Lerp(0.18f, 0.55f, tintMix);
            buf[o + 13] = Mathf.Lerp(0.86f, 0.96f, tintMix);
            buf[o + 14] = isBubble ? Mathf.Lerp(0.84f, 1.0f, tintMix) : Mathf.Lerp(0.76f, 0.92f, 1f - tintMix);
            buf[o + 15] = Mathf.Lerp(0.60f, 1.0f, nearT) * zFade;

            buf[o + 16] = p.Seed;
            buf[o + 17] = p.Kind;
            buf[o + 18] = 1f - nearT;
            buf[o + 19] = p.Parallax;
        }
        RenderingServer.MultimeshSetBuffer(_debrisMm.GetRid(), buf);
    }

    private static float WrapCoord(float v, float halfSpan)
    {
        float span = halfSpan * 2f;
        float shifted = v + halfSpan;
        shifted -= MathF.Floor(shifted / span) * span;
        return shifted - halfSpan;
    }

    private static float NextUnitFloat(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0x00FFFFFFu) / 16777216f;
    }

    private void InitTacticalVfx()
    {
        if (_shearArcMeshInst != null && GodotObject.IsInstanceValid(_shearArcMeshInst))
            _shearArcMeshInst.QueueFree();
        if (_cometBoltsMmi != null && GodotObject.IsInstanceValid(_cometBoltsMmi))
            _cometBoltsMmi.QueueFree();
        if (_impactFlaresMmi != null && GodotObject.IsInstanceValid(_impactFlaresMmi))
            _impactFlaresMmi.QueueFree();
        if (_chasmBubblesMmi != null && GodotObject.IsInstanceValid(_chasmBubblesMmi))
            _chasmBubblesMmi.QueueFree();

        _activeFlareCount = 0;
        _flareOverwriteCursor = 0;
        _lastVfxTick = uint.MaxValue;

        _shearArcMesh = new ImmediateMesh();
        var arcMat = new ShaderMaterial { Shader = new Shader { Code = ArcBeamShaderCode }, RenderPriority = 2 };
        _shearArcMeshInst = new MeshInstance3D
        {
            Name = "ShearArcRibbon",
            Mesh = _shearArcMesh,
            MaterialOverride = arcMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_shearArcMeshInst);

        var boltMat = new ShaderMaterial { Shader = new Shader { Code = CometBoltShaderCode }, RenderPriority = 3 };
        _cometBoltsMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxCometBolts,
            VisibleInstanceCount = 0,
            Mesh = new PlaneMesh { Size = new Vector2(1f, 1f) },
        };
        _cometBoltsMmi = new MultiMeshInstance3D
        {
            Name = "CometBolts",
            Multimesh = _cometBoltsMm,
            MaterialOverride = boltMat,
            CustomAabb = new Aabb(new Vector3(-2400f, -200f, -2400f), new Vector3(4800f, 400f, 4800f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_cometBoltsMmi);

        var flareMat = new ShaderMaterial { Shader = new Shader { Code = CometBoltShaderCode }, RenderPriority = 3 };
        _impactFlaresMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxImpactFlares,
            VisibleInstanceCount = 0,
            Mesh = new PlaneMesh { Size = new Vector2(1f, 1f) },
        };
        _impactFlaresMmi = new MultiMeshInstance3D
        {
            Name = "ImpactFlares",
            Multimesh = _impactFlaresMm,
            MaterialOverride = flareMat,
            CustomAabb = new Aabb(new Vector3(-2400f, -200f, -2400f), new Vector3(4800f, 400f, 4800f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_impactFlaresMmi);

        var chasmMat = new ShaderMaterial { Shader = new Shader { Code = ChasmBubbleShaderCode }, RenderPriority = 3 };
        _chasmBubblesMm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = GravityWorld.MaxAnnihilationPoints,
            VisibleInstanceCount = 0,
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12 },
        };
        _chasmBubblesMmi = new MultiMeshInstance3D
        {
            Name = "GravityChasmBubbles",
            Multimesh = _chasmBubblesMm,
            MaterialOverride = chasmMat,
            CustomAabb = new Aabb(new Vector3(-2400f, -200f, -2400f), new Vector3(4800f, 400f, 4800f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_chasmBubblesMmi);
    }

    private void SpawnImpactFlare(Vector3 pos, float size, Color tint)
    {
        int idx = _activeFlareCount < MaxImpactFlares ? _activeFlareCount++ : _flareOverwriteCursor;
        if (_activeFlareCount == MaxImpactFlares) _flareOverwriteCursor = (_flareOverwriteCursor + 1) % MaxImpactFlares;
        _flares[idx] = new ImpactFlare
        {
            Pos = pos,
            Size = size,
            Age = 0f,
            MaxAge = 0.42f,
            Tint = tint,
        };
    }

    /// <summary>This view draws in simulation units, so the see-through distances grow to match.</summary>
    private static void FindLayerScenery(Layer layer)
    {
        layer.Scenery.Clear();
        TerrainMeshBuilder.FindScenery(layer.TerrainRoot!, layer.Scenery);
        foreach (var mat in layer.Scenery) mat.SetShaderParameter(ParamSeeUnit, 1f / IsometricStadiumRenderer.SimToWorldScale);
    }

    private void UpdateBossAndTacticalVfx(int focusTier, float alpha, float dt)
    {
        if (!_layers.TryGetValue(focusTier, out var layer)) return;
        var arena = _host.GetArena(focusTier);
        var world = arena.World;

        // 1. Update Central Sovereign Spiral Vortex Visual for active Apex Boss
        int bossIdx = -1;
        for (int bi = 0; bi < world.BodyCount; bi++)
        {
            if (world.Bodies[bi].Alive != 0 && world.Bodies[bi].Class == BodyClass.Apex)
            {
                bossIdx = bi;
                break;
            }
        }

        bool bossHasModel = bossIdx >= 0 && BossModelView.Has(focusTier, world.Bodies[bossIdx].VisualType);
        if (bossHasModel)
        {
            if (_bossModel == null || !GodotObject.IsInstanceValid(_bossModel) || _bossModel.GetParent() != layer.Root)
            {
                if (_bossModel != null && GodotObject.IsInstanceValid(_bossModel)) _bossModel.QueueFree();
                _bossModel = new BossModelView { Name = "BossModel" };
                layer.Root.AddChild(_bossModel);
            }
            ref readonly var apex = ref world.Bodies[bossIdx];
            float apexY = world.SampleElevation(apex.Position);
            _bossModel.Refresh(focusTier, apex.VisualType, new Vector3(apex.Position.X, apexY + 2.0f, apex.Position.Y),
                new Vector2(apex.Velocity.X, apex.Velocity.Y), MathF.Max(265f, GravityWorld.HazardRadius(apex.Mass) * 18.0f),
                apex.Strain, arena.SovereignSubScaleMode, arena.GetSovereignIntegrity(), new Vector3(FocusPos.X, apexY + 8f, FocusPos.Y), dt);
        }
        if (_bossModel != null && GodotObject.IsInstanceValid(_bossModel)) _bossModel.Visible = bossHasModel;

        if (bossIdx >= 0 && !bossHasModel && SingularityScene != null)
        {
            if (_bossVisual == null || !GodotObject.IsInstanceValid(_bossVisual))
            {
                _bossVisual = SingularityScene.Instantiate<SingularityVisual>();
                AddChild(_bossVisual);
                _bossVisual.SetBossMode(true);
                _bossVisualTier = -1;
            }
            if (_bossVisualTier != focusTier)
            {
                _bossVisualTier = focusTier;
                _bossVisual.Reparent(layer.Root, false);
            }
            _bossVisual.Visible = true;
            ref readonly var boss = ref world.Bodies[bossIdx];
            float elevY = world.SampleElevation(boss.Position);
            float bossDia = MathF.Max(265f, GravityWorld.HazardRadius(boss.Mass) * 18.0f);
            _bossVisual.UpdateSovereignVisual(
                new Vector3(boss.Position.X, elevY + 2.0f, boss.Position.Y),
                bossDia,
                boss.Strain,
                arena.SovereignSubScaleMode,
                arena.GetSovereignIntegrity(),
                dt);
        }
        else if (_bossVisual != null && GodotObject.IsInstanceValid(_bossVisual))
        {
            _bossVisual.Visible = false;
        }

        // Keep tactical VFX attached to current focus layer
        if (_shearArcMeshInst != null && _shearArcMeshInst.GetParent() != layer.Root)
            _shearArcMeshInst.Reparent(layer.Root, false);
        if (_cometBoltsMmi != null && _cometBoltsMmi.GetParent() != layer.Root)
            _cometBoltsMmi.Reparent(layer.Root, false);
        if (_impactFlaresMmi != null && _impactFlaresMmi.GetParent() != layer.Root)
            _impactFlaresMmi.Reparent(layer.Root, false);
        if (_chasmBubblesMmi != null && _chasmBubblesMmi.GetParent() != layer.Root)
            _chasmBubblesMmi.Reparent(layer.Root, false);

        // 2. Render Tidal Shear & Orbital Resonance Elliptical Arcs via ImmediateMesh
        if (_shearArcMesh != null)
        {
            _shearArcMesh.ClearSurfaces();
            int shearCount = world.ShearLineCount;
            if (shearCount > 0)
            {
                _shearArcMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                float tAnim = Time.GetTicksMsec() * 0.001f;
                for (int s = 0; s < shearCount; s++)
                {
                    ref readonly var seg = ref world.ShearLines[s];
                    Vector2 pA = new(seg.Start.X, seg.Start.Y);
                    Vector2 pB = bossIdx >= 0
                        ? new Vector2(world.Bodies[bossIdx].Position.X, world.Bodies[bossIdx].Position.Y)
                        : new Vector2(seg.End.X, seg.End.Y);

                    Vector2 center = (pA + pB) * 0.5f;
                    Vector2 delta = pB - pA;
                    float halfSpan = MathF.Max(delta.Length() * 0.5f, 40f);
                    Vector2 dir = delta.LengthSquared() > 1e-4f ? delta / delta.Length() : Vector2.Right;
                    Vector2 perp = new(-dir.Y, dir.X);

                    // 4 concentric razor-crisp glowing cyan & magenta-violet elliptical resonance arcs
                    for (int ring = 0; ring < 4; ring++)
                    {
                        float rx = halfSpan * (1.06f + ring * 0.08f);
                        float ry = halfSpan * (0.48f + ring * 0.09f);
                        float width = 1.35f + (ring & 1) * 0.45f;
                        Color arcCol = (ring & 1) == 0
                            ? new Color(0.22f, 0.94f, 1.00f, 0.82f)
                            : new Color(0.86f, 0.30f, 1.00f, 0.76f);
                        float yH = 2.4f + ring * 0.45f;
                        EmitEllipseArcTriangles(_shearArcMesh, center, dir, perp, rx, ry, width, yH, arcCol, tAnim + ring * 0.6f);
                    }
                }
                _shearArcMesh.SurfaceEnd();
            }
        }

        // 3. Render Ballistic / Graviton Burst Comet Projectiles
        if (_cometBoltsMm != null)
        {
            int boltOut = 0;
            for (int bi = 0; bi < world.BodyCount && boltOut < MaxCometBolts; bi++)
            {
                ref readonly var b = ref world.Bodies[bi];
                if (b.Alive == 0 || (b.Class != BodyClass.Ballistic && b.OrbitState != 2)) continue;
                float spdSq = b.Velocity.LengthSquared();
                Vector2 dir2 = spdSq > 1e-4f ? new Vector2(b.Velocity.X, b.Velocity.Y).Normalized() : Vector2.Right;
                Vector3 fwd = new(dir2.X, 0f, dir2.Y);
                Vector3 side = new(-dir2.Y, 0f, dir2.X);
                float len = 62f;
                float wid = 16f;
                float elevY = world.SampleElevation(b.Position) + 4.5f;
                var basis = new Basis(fwd * len, Vector3.Up, side * wid);
                _cometBoltsMm.SetInstanceTransform(boltOut, new Transform3D(basis, new Vector3(b.Position.X, elevY, b.Position.Y) - fwd * (len * 0.35f)));
                bool lensed = (b.ArmorPlates & 1) != 0;
                _cometBoltsMm.SetInstanceColor(boltOut, lensed ? new Color(0.28f, 0.96f, 1.0f, 1.0f) : new Color(0.38f, 0.86f, 1.0f, 0.95f));
                boltOut++;
            }
            _cometBoltsMm.VisibleInstanceCount = boltOut;
        }

        // 4. Process PhysEvents for Impact Spark Flares
        if (arena.Tick != _lastVfxTick)
        {
            _lastVfxTick = arena.Tick;
            for (int e = 0; e < world.EventCount; e++)
            {
                ref readonly var ev = ref world.Events[e];
                if (ev.Kind == PhysEventKind.BallisticHit || ev.Kind == PhysEventKind.LensingDeflect)
                {
                    SpawnImpactFlare(new Vector3(ev.Position.X, 4.5f, ev.Position.Y), 38f, new Color(0.75f, 0.52f, 1.0f, 1.0f));
                }
                else if (ev.Kind == PhysEventKind.TidalShearCrit && (arena.Tick % 12 == 0))
                {
                    SpawnImpactFlare(new Vector3(ev.Position.X - 38f, 4.5f, ev.Position.Y + 18f), 32f, new Color(1.0f, 0.56f, 0.24f, 0.95f));
                }
            }
        }

        if (_impactFlaresMm != null)
        {
            int fi = 0;
            while (fi < _activeFlareCount)
            {
                ref var fl = ref _flares[fi];
                fl.Age += dt;
                if (fl.Age >= fl.MaxAge)
                {
                    _activeFlareCount--;
                    if (fi < _activeFlareCount) _flares[fi] = _flares[_activeFlareCount];
                    continue;
                }
                float life = fl.Age / fl.MaxAge;
                float s = fl.Size * (0.65f + 0.75f * life);
                float fade = 1f - life;
                _impactFlaresMm.SetInstanceTransform(fi, new Transform3D(Basis.Identity.Scaled(new Vector3(s, 1f, s)), fl.Pos));
                _impactFlaresMm.SetInstanceColor(fi, new Color(fl.Tint.R, fl.Tint.G, fl.Tint.B, fl.Tint.A * fade));
                fi++;
            }
            _impactFlaresMm.VisibleInstanceCount = _activeFlareCount;
        }

        // 5. Render Gravity Chasm (AnnihilationPoint) Refractive Cyan Bubbles
        if (_chasmBubblesMm != null)
        {
            int chasmOut = 0;
            for (int ap = 0; ap < world.AnnihilationPointCount && chasmOut < GravityWorld.MaxAnnihilationPoints; ap++)
            {
                ref readonly var pt = ref world.AnnihilationPoints[ap];
                if (pt.TicksRemaining == 0) continue;
                float sc = MathF.Max(20f, pt.Radius * 0.14f);
                float elevY = world.SampleElevation(pt.Position) + 3.0f;
                _chasmBubblesMm.SetInstanceTransform(chasmOut, new Transform3D(Basis.Identity.Scaled(new Vector3(sc, sc, sc)), new Vector3(pt.Position.X, elevY, pt.Position.Y)));
                _chasmBubblesMm.SetInstanceColor(chasmOut, new Color(0.24f, 0.90f, 1.0f, 0.90f));
                chasmOut++;
            }
            _chasmBubblesMm.VisibleInstanceCount = chasmOut;
        }
    }

    private static void EmitEllipseArcTriangles(
        ImmediateMesh mesh, Vector2 center, Vector2 axisX, Vector2 axisY,
        float rx, float ry, float halfWidth, float yHeight, Color col, float phaseOffset)
    {
        const int segs = 48;
        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs;
            float t1 = (i + 1) / (float)segs;
            float a0 = t0 * MathF.Tau;
            float a1 = t1 * MathF.Tau;

            Vector2 c0 = center + axisX * (MathF.Cos(a0) * rx) + axisY * (MathF.Sin(a0) * ry);
            Vector2 c1 = center + axisX * (MathF.Cos(a1) * rx) + axisY * (MathF.Sin(a1) * ry);

            Vector2 n0 = (axisX * (MathF.Cos(a0) * ry) + axisY * (MathF.Sin(a0) * rx)).Normalized();
            Vector2 n1 = (axisX * (MathF.Cos(a1) * ry) + axisY * (MathF.Sin(a1) * rx)).Normalized();

            Vector2 p0a = c0 - n0 * halfWidth;
            Vector2 p0b = c0 + n0 * halfWidth;
            Vector2 p1a = c1 - n1 * halfWidth;
            Vector2 p1b = c1 + n1 * halfWidth;

            Vector3 v0a = new(p0a.X, yHeight, p0a.Y);
            Vector3 v0b = new(p0b.X, yHeight, p0b.Y);
            Vector3 v1a = new(p1a.X, yHeight, p1a.Y);
            Vector3 v1b = new(p1b.X, yHeight, p1b.Y);

            float u0 = t0 + phaseOffset * 0.1f;
            float u1 = t1 + phaseOffset * 0.1f;

            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u0, 0f));
            mesh.SurfaceAddVertex(v0a);
            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u0, 1f));
            mesh.SurfaceAddVertex(v0b);
            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u1, 0f));
            mesh.SurfaceAddVertex(v1a);

            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u0, 1f));
            mesh.SurfaceAddVertex(v0b);
            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u1, 1f));
            mesh.SurfaceAddVertex(v1b);
            mesh.SurfaceSetColor(col);
            mesh.SurfaceSetUV(new Vector2(u1, 0f));
            mesh.SurfaceAddVertex(v1a);
        }
    }
}
