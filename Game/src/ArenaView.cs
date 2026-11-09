using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Renders the current scale tier plus up to two receding prior tiers as depth layers (scale 0.1^k, lower Y = further away),
/// each driven by the same MultiMesh bridge, with a procedural depth-grid backdrop and singularity visuals.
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

    private sealed class Layer
    {
        public Node3D Root = null!;
        public MultiMeshBridge Bridge = null!;
        public ShaderMaterial Material = null!;
    }

    [Export] public PackedScene? SingularityScene;
    private SimHost _host = null!;
    private readonly Dictionary<int, Layer> _layers = new();
    private readonly Dictionary<int, SingularityVisual> _visuals = new();
    private readonly Dictionary<int, int> _visualTier = new();
    private AbyssalLandmarks? _abyssalLandmarks;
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

        // Clean up visual singularity instances from prior host
        if (GodotObject.IsInstanceValid(_abyssalLandmarks))
        {
            _abyssalLandmarks.QueueFree();
            _abyssalLandmarks = null;
        }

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

    private Layer EnsureLayer(int tier)
    {
        if (_layers.TryGetValue(tier, out var l)) return l;
        l = new Layer { Root = new Node3D { Name = $"Tier{tier}Layer" } };
        AddChild(l.Root);
        var bg = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(8000f, 8000f) }, Position = new Vector3(0, -2f, 0) };
        var shaderPath = tier == 1 ? "res://shaders/cytoplasm_depth.gdshader" : (tier == 2 ? "res://shaders/abyssal_depth.gdshader" : "res://shaders/depth_grid.gdshader");
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath), RenderPriority = -2 };
        mat.SetShaderParameter("tier_color", TierColors[tier]);
        mat.SetShaderParameter("grid_scale", 25f + tier * 6f);
        bg.MaterialOverride = mat;
        l.Material = mat;
        l.Root.AddChild(bg);
        l.Bridge = new MultiMeshBridge();
        l.Root.AddChild(l.Bridge);
        l.Bridge.Bind(_host.GetArena(tier).World, TierColors[tier]);
        if (tier == 2)
        {
            var world = _host.GetArena(2).World;
            if (world.AbyssalMap != null)
            {
                _abyssalLandmarks = new AbyssalLandmarks { Name = "AbyssalLandmarks" };
                l.Root.AddChild(_abyssalLandmarks);
                _abyssalLandmarks.Build(world.AbyssalMap, world);
            }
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
    }

    public void Refresh(int focusTier, float alpha)
    {
        if (focusTier != _focusTier)
        {
            _focusTier = focusTier;
            foreach (var kv in new List<KeyValuePair<int, Layer>>(_layers))
                if (kv.Key > focusTier || kv.Key < focusTier - BackgroundLayers)
                {
                    foreach (var vk in new List<int>(_visuals.Keys))
                        if (_visuals[vk].GetParent() == kv.Value.Root) { _visuals[vk].Reparent(this, false); _visualTier[vk] = -1; }
                    kv.Value.Root.QueueFree();
                    _layers.Remove(kv.Key);
                }
        }

        for (int k = 0; k <= BackgroundLayers; k++)
        {
            int tier = focusTier - k;
            if (tier < ScaleTiers.MinTier) continue;
            var layer = EnsureLayer(tier);
            float sc = ScaleRebaser.BackgroundScale(focusTier, tier);
            layer.Root.Scale = new Vector3(sc, 1f, sc);
            layer.Root.Position = new Vector3(0, ScaleRebaser.BackgroundDepth(focusTier, tier, LayerSpacing), 0);
            float layerAlpha = k == 0 ? 1.0f : (k == 1 ? 0.22f : 0.2f);
            layer.Material.SetShaderParameter("layer_alpha", layerAlpha);
            layer.Material.SetShaderParameter("focus", new Vector2(FocusPos.X * sc, FocusPos.Y * sc));
            float pullThreshold = k == 0 && _host.Singularities.Count > 0 ? _host.Singularities[0].Stats.PullThreshold : 0f;
            layer.Bridge.Upload(alpha, pullThreshold);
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

            v.UpdateVisual(new Vector3(p.X, 0f, p.Y), at.HorizonRadius * rScale, at.Spin, s.SurgeTicks, s.JetTicks, at.InfluenceRadius * rScale, pulse);
        }
    }

    /// <summary>Interpolated focus (local-tier coordinates) for the camera.</summary>
    public Vector3 GetFocus(int playerId, float alpha, out int tier)
    {
        var (arena, idx) = _host.SlotOf(playerId);
        tier = arena.TierIndex;
        var p = System.Numerics.Vector2.Lerp(_prevPos[playerId], arena.World.Attractors[idx].Position, alpha);
        FocusPos = p;
        return new Vector3(p.X, 0f, p.Y);
    }
}
