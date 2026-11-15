using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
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
    private static readonly Color PrimaryAccretionLight = new(1.0f, 0.55f, 0.12f);
    private static readonly Color Tier1BioAccretionLight = new(0.18f, 0.96f, 0.82f);

    private static readonly Color AqueousBgColor = new(0.016f, 0.055f, 0.059f, 1.0f);
    private static readonly Color CosmicBgColor = new(0.012f, 0.016f, 0.038f, 1.0f);
    private static readonly Color AqueousAmbientColor = new(0.22f, 0.78f, 0.85f, 1.0f);
    private static readonly Color CosmicAmbientColor = new(0.42f, 0.54f, 0.78f, 1.0f);
    private static readonly Color DebrisTintColor = new(0.28f, 0.88f, 0.82f, 0.22f);

    private static readonly StringName ParamAqueousFactor = new("aqueous_factor");
    private static readonly StringName ParamTierIndex = new("tier_index");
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
        public int BarrierRevision = -1;
    }

    [Export] public PackedScene? SingularityScene;
    [Export] public PackedScene? AmoebaScene;
    [Export] public PackedScene? RotiferScene;
    [Export] public PackedScene? CiliateScene;
    private SimHost _host = null!;
    private readonly Dictionary<int, Layer> _layers = new();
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
    public System.Numerics.Vector2 FocusPos;

    private Camera3D? _cam;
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

    public void Init(SimHost host)
    {
        _host = host;
        _prevPos = new System.Numerics.Vector2[64];
        _prevSimTier = new int[64];
        System.Array.Fill(_prevSimTier, -1);
        _prevConsumed = new int[64];
        _consumePulses = new float[64];
        _focusTier = -1;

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
            if (GodotObject.IsInstanceValid(l.Root))
            {
                l.Root.QueueFree();
            }
        }
        _layers.Clear();

        if (_host.Singularities.Count > 0)
        {
            int startTier = _host.Singularities[0].TierIndex;
            EnsureLayer(startTier);
        }
    }

    private void ConfigureWorldEnvironment()
    {
        _worldEnv = GetTree()?.Root?.FindChild("WorldEnvironment", true, false) as WorldEnvironment;
        _env = _worldEnv?.Environment;
        if (_env != null)
        {
            _env.BackgroundMode = Godot.Environment.BGMode.Color;
            _env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            _env.AmbientLightColor = AqueousAmbientColor;
            _env.AmbientLightEnergy = 1.25f;
            _env.GlowEnabled = true;
            _env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
            _env.GlowHdrThreshold = 1.15f;

            // Top-down camera sits ~220-520+ units above the gameplay plane; exponential depth fog blacks out the arena.
            _env.FogEnabled = false;
            _env.FogDensity = 0f;
            ApplyAqueousEnvironment(_currentAqueousFactor);
        }

        var sun = GetTree()?.Root?.FindChild("SunKeyLight", true, false) as DirectionalLight3D;
        if (sun != null)
        {
            sun.Visible = true;
            sun.LightEnergy = Mathf.Max(sun.LightEnergy, 1.45f);
            sun.LightColor = new Color(0.88f, 0.96f, 1.0f);
            sun.LightCullMask = uint.MaxValue;
        }
    }

    private static float ComputeTargetAqueousFactor(int tierIndex)
    {
        if (tierIndex <= 2) return 1.0f;
        return Math.Clamp(1.0f - (tierIndex - 2) / 3.0f, 0.0f, 1.0f);
    }

    private void ApplyAqueousEnvironment(float aqueous)
    {
        if (_env == null) return;
        _env.BackgroundColor = CosmicBgColor.Lerp(AqueousBgColor, aqueous);
        _env.AmbientLightColor = CosmicAmbientColor.Lerp(AqueousAmbientColor, aqueous);
        _env.AmbientLightEnergy = 1.25f;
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
        var mat = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/depth_grid.gdshader"),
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

    public void Refresh(int focusTier, float alpha, float dt = -1f)
    {
        float clampedAlpha = Mathf.Clamp(alpha, 0f, 1f);
        float frameDt = dt >= 0f ? Mathf.Min(dt, 0.05f) : Mathf.Clamp((float)GetProcessDeltaTime(), 0f, 0.05f);
        if (focusTier != _focusTier)
        {
            _focusTier = focusTier;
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
                }
            }
            float sc = ScaleRebaser.BackgroundScale(focusTier, tier);
            layer.Root.Scale = new Vector3(sc, 1f, sc);
            layer.Root.Position = new Vector3(0, ScaleRebaser.BackgroundDepth(focusTier, tier, LayerSpacing), 0);
            float layerAlpha = k == 0 ? 1.0f : 0.04f;
            layer.Plane.Visible = (k == 0);
            if (layer.TerrainRoot != null) layer.TerrainRoot.Visible = (k == 0);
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

            v.UpdateVisual(new Vector3(p.X, 1.2f, p.Y), at.HorizonRadius * rScale, at.Spin, s.SurgeTicks, s.JetTicks, at.InfluenceRadius * rScale, pulse, s.LanceDir, at.OrbitCount, s.PhaseParryTicks, displayTier, frameDt);
        }
    }

    /// <summary>Interpolated focus (local-tier coordinates) for the camera on the flat 2.5D plane.</summary>
    public Vector3 GetFocus(int playerId, float alpha, out int tier)
    {
        EnsureSingularitySlotCapacity(playerId);
        var (arena, idx) = _host.SlotOf(playerId);
        tier = arena.TierIndex;
        ref var at = ref arena.World.Attractors[idx];
        if (_prevSimTier[playerId] != tier)
        {
            _prevPos[playerId] = at.Position;
            _prevSimTier[playerId] = tier;
        }
        var p = System.Numerics.Vector2.Lerp(_prevPos[playerId], at.Position, Mathf.Clamp(alpha, 0f, 1f));
        FocusPos = p;
        return new Vector3(p.X, 0f, p.Y);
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
            if (b.Alive == 0 || !MultiMeshBridge.IsOrganismVisual(b.VisualType)) continue;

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
        if (_host == null) return;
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

        UpdateForegroundDebris(dt);
        UpdateSubmergedLens();
    }

    public override void _ExitTree()
    {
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
        bool visible = _currentAqueousFactor > 0.01f;
        _submergedLensLayer.Visible = visible;
        _submergedLensRect.Visible = visible;
        if (visible)
        {
            _submergedLensMat.SetShaderParameter(ParamLayerAlpha, _currentAqueousFactor);
        }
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

        bool visible = _currentAqueousFactor > 0.01f;
        _debrisMmi.Visible = visible;
        if (!visible)
        {
            _hasLastCamPos = false;
            return;
        }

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
        _debrisMat.SetShaderParameter(ParamLayerAlpha, _currentAqueousFactor);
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
}
