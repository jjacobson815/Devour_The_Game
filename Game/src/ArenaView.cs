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
    private int[] _prevConsumed = System.Array.Empty<int>();
    private float[] _consumePulses = System.Array.Empty<float>();
    private int _focusTier = -1;
    public System.Numerics.Vector2 FocusPos;

    public void Init(SimHost host)
    {
        _host = host;
        _prevPos = new System.Numerics.Vector2[64];
        _prevConsumed = new int[64];
        _consumePulses = new float[64];
        _focusTier = -1;

        ConfigureWorldEnvironment();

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
        var worldEnv = GetTree()?.Root?.FindChild("WorldEnvironment", true, false) as WorldEnvironment;
        if (worldEnv?.Environment == null) return;
        worldEnv.Environment.BackgroundMode = Godot.Environment.BGMode.Color;
        worldEnv.Environment.BackgroundColor = new Color(0.016f, 0.055f, 0.059f, 1.0f);
        worldEnv.Environment.GlowEnabled = true;
        worldEnv.Environment.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
        worldEnv.Environment.GlowHdrThreshold = 1.15f;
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

    /// <summary>Call before each sim tick.</summary>
    public void Capture()
    {
        foreach (var l in _layers.Values) l.Bridge.Capture();
        foreach (var s in _host.Singularities)
        {
            var (a, i) = _host.SlotOf(s.Id);
            _prevPos[s.Id] = a.World.Attractors[i].Position;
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

    public void Refresh(int focusTier, float alpha)
    {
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
            layer.Material.SetShaderParameter("layer_alpha", layerAlpha);
            layer.Material.SetShaderParameter("tier_index", (float)tier);
            layer.Material.SetShaderParameter("focus", new Vector2(FocusPos.X * sc, FocusPos.Y * sc));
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
            bool useOrganismPool = tier == ScaleTiers.MinTier && _poolsInitialized;
            layer.Bridge.Upload(alpha, pullThreshold, FocusPos, focusHorizon, tierLight, useOrganismPool);

            if (useOrganismPool && k == 0)
            {
                UpdateTier1Organisms(_host.GetArena(tier).World, layer.Root, alpha, pullThreshold, focusHorizon, focusInfluence, layerAlpha);
                tier1OrganismsUpdated = true;
            }
        }
        if (!tier1OrganismsUpdated)
        {
            ReleaseAllOrganismsToPool();
        }

        foreach (var s in _host.Singularities)
        {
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
            if (_visualTier[s.Id] != displayTier)
            {
                _visualTier[s.Id] = displayTier;
                _prevPos[s.Id] = arena.World.Attractors[idx].Position;
                v.Reparent(EnsureLayer(displayTier).Root, false);
            }
            ref var at = ref arena.World.Attractors[idx];
            var rawPos = System.Numerics.Vector2.Lerp(_prevPos[s.Id], at.Position, alpha);
            var p = tier != displayTier ? ScaleRebaser.ProjectPosition(rawPos, tier, displayTier) : rawPos;
            float rScale = tier > displayTier ? 10f : 1f;

            if (s.ConsumedCount > _prevConsumed[s.Id])
            {
                _prevConsumed[s.Id] = s.ConsumedCount;
                _consumePulses[s.Id] = 1.0f;
            }
            else if (_consumePulses[s.Id] > 0f)
            {
                _consumePulses[s.Id] = Mathf.Max(0f, _consumePulses[s.Id] - (1f / 60f) * 4.5f);
            }
            float pulse = _consumePulses[s.Id];

            v.UpdateVisual(new Vector3(p.X, 1.2f, p.Y), at.HorizonRadius * rScale, at.Spin, s.SurgeTicks, s.JetTicks, at.InfluenceRadius * rScale, pulse, s.LanceDir, at.OrbitCount, s.PhaseParryTicks, displayTier);
        }
    }

    /// <summary>Interpolated focus (local-tier coordinates) for the camera on the flat 2.5D plane.</summary>
    public Vector3 GetFocus(int playerId, float alpha, out int tier)
    {
        var (arena, idx) = _host.SlotOf(playerId);
        tier = arena.TierIndex;
        var p = System.Numerics.Vector2.Lerp(_prevPos[playerId], arena.World.Attractors[idx].Position, alpha);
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
}
