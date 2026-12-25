using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Draws an Apex body as a model made of named parts. Part names choose the movement:
/// ring_ turns, gimbal_ tumbles, seg_ closes in as the boss weakens, tent_ writhes, jaw_ opens and shuts,
/// orbit_ circles the centre, disc_ spins fast. When the simulation swaps the boss's visual id, the old body
/// bursts apart around the new one.
/// </summary>
public partial class BossModelView : Node3D
{
    private enum Kind { Fixed, Ring, Gimbal, Segment, Tentacle, Jaw, Orbit, Disc }

    private struct Part
    {
        public MeshInstance3D Node;
        public Transform3D Rest;
        public Kind Kind;
        public int Index;
        public Vector3 Fling;
    }

    private readonly record struct BossSpec(string File, float Scale, float Lift, bool Heads);

    private const float BurstSeconds = 1.8f;
    private static readonly Dictionary<int, BossSpec> Specs = new()
    {
        [2 << 8 | AbyssalVisual.AbyssalBehemoth] = new("abyssal_behemoth", 1.0f, 0.10f, false),
        [2 << 8 | AbyssalVisual.ContainmentDrone] = new("containment_drone", 0.95f, 0.16f, true),
        [3 << 8 | OrbitalVisual.PlanetaryAegisGrid] = new("planetary_aegis_grid", 1.0f, 0.10f, false),
        [3 << 8 | OrbitalVisual.OrbitalCoreReactor] = new("orbital_core_reactor", 0.95f, 0.14f, false),
    };
    private static readonly Dictionary<string, PackedScene> Scenes = new();
    private static readonly Dictionary<int, bool> OnDisk = new();

    private static readonly StringName ParamHole = new("primary_attractor_pos");
    private static readonly StringName ParamSolo = new("solo");
    private static readonly StringName ParamFlash = new("flash");

    private Part[] _parts = Array.Empty<Part>();
    private Part[] _husk = Array.Empty<Part>();
    private Node3D? _body, _huskRoot;
    private BossSpec _spec;
    private int _key = -1;
    private float _time, _burst, _open = 1f, _heading, _pulse;

    /// <summary>How far the player's glow reaches, in drawn units.</summary>
    public float Reach = 260f;
    /// <summary>Draws the boss over ground warnings that ignore depth. Used by the campaign's Area 2.</summary>
    public bool AfterWarnings;
    /// <summary>Extra turning speed, for a boss that is winding something up.</summary>
    public float Spin = 1f;

    /// <summary>Loads both phases up front, so the change never waits on the disk.</summary>
    public static void Preload(int tier)
    {
        foreach (var (key, spec) in Specs)
            if (key >> 8 == tier && ResourceLoader.Exists(ModelLibrary.PathOf(tier, spec.File))) SceneOf(tier, spec.File);
    }

    private static PackedScene SceneOf(int tier, string file)
    {
        string path = ModelLibrary.PathOf(tier, file);
        if (!Scenes.TryGetValue(path, out var scene)) Scenes[path] = scene = GD.Load<PackedScene>(path);
        return scene;
    }

    /// <summary>Boss names by visual id. Used by the HUD whether or not models are on.</summary>
    public static string NameOf(byte visual) => visual switch
    {
        BioVisual.MitoticLeviathan => "Mitotic Leviathan",
        BioVisual.MitoticDaughter => "Mitotic Daughter",
        AbyssalVisual.AbyssalBehemoth => "Abyssal Behemoth",
        AbyssalVisual.ContainmentDrone => "Containment Drone",
        OrbitalVisual.PlanetaryAegisGrid => "Planetary Aegis Grid",
        OrbitalVisual.OrbitalCoreReactor => "Orbital Core Reactor",
        CosmicVisual.BinaryPulsarDreadnought => "Binary Pulsar Dreadnought",
        CosmicVisual.GreatAttractor => "The Great Attractor",
        _ => "Sovereign",
    };

    /// <summary>Asked every frame, so the answer is looked up on disk once and remembered.</summary>
    public static bool Has(int tier, byte visual)
    {
        if (!ModelLibrary.Enabled) return false;
        int key = tier << 8 | visual;
        if (OnDisk.TryGetValue(key, out bool found)) return found;
        found = Specs.TryGetValue(key, out var s) && ResourceLoader.Exists(ModelLibrary.PathOf(tier, s.File));
        OnDisk[key] = found;
        return found;
    }

    public void Refresh(int tier, byte visual, Vector3 pos, Vector2 travel, float diameter, float strain, byte subScaleMode, float integrity, Vector3 hole, float dt)
    {
        int key = tier << 8 | visual;
        if (key != _key) Load(tier, visual, key);
        if (_body == null) return;

        _time += dt * (1f + strain * 0.6f) * Spin;
        _burst = MathF.Max(0f, _burst - dt / BurstSeconds);
        _open = Mathf.Lerp(_open, Mathf.Clamp(integrity - strain * 0.5f, 0f, 1f), 1f - MathF.Exp(-2.5f * dt));
        // Micro-implosion draws the body in, macro-burst swells it: same warning the old spiral gave.
        float want = subScaleMode switch { 1 => -0.16f, 2 => 0.14f, _ => 0f };
        _pulse = Mathf.Lerp(_pulse, want, 1f - MathF.Exp(-6f * dt));

        Position = pos;
        if (_spec.Heads && travel.LengthSquared() > 4f)
            _heading = Mathf.LerpAngle(_heading, MathF.Atan2(travel.X, travel.Y), 1f - MathF.Exp(-2f * dt));
        float arrive = 1f - _burst;
        float grow = _husk.Length > 0 ? Mathf.Lerp(0.35f, 1f, 1f - MathF.Pow(1f - MathF.Min(arrive * 2.2f, 1f), 3f)) : 1f;
        float s = diameter * _spec.Scale * (1f + _pulse) * grow;
        _body.Position = new Vector3(0f, _spec.Lift * s, 0f);
        _body.Basis = new Basis(Vector3.Up, _heading).Scaled(Vector3.One * s);

        float flash = MathF.Max(_burst * _burst * 0.9f, subScaleMode == 1 ? 0.030f + 0.025f * MathF.Sin(_time * 9f) : 0f);
        var solo = new Vector4(0.37f, 1f, Mathf.Clamp(strain, 0f, 1f), 1f);
        for (int i = 0; i < _parts.Length; i++)
        {
            ref var p = ref _parts[i];
            p.Node.Transform = Pose(in p);
            var mat = (ShaderMaterial)p.Node.MaterialOverride;
            mat.SetShaderParameter(ParamHole, hole);
            mat.SetShaderParameter(ParamSolo, solo);
            mat.SetShaderParameter(ParamFlash, flash);
        }

        if (_husk.Length > 0 && _huskRoot != null)
        {
            if (_burst <= 0f) { DropHusk(); return; }
            float t = 1f - _burst;
            float reach = 1f - MathF.Pow(1f - t, 2.4f);
            for (int i = 0; i < _husk.Length; i++)
            {
                ref var p = ref _husk[i];
                var spin = new Basis(p.Fling.Cross(Vector3.Up).Normalized(), t * (2.2f + i % 3));
                p.Node.Transform = new Transform3D(spin * p.Rest.Basis * Basis.FromScale(Vector3.One * MathF.Max(0.02f, 1f - t * t)), p.Rest.Origin + p.Fling * reach * 1.1f);
            }
        }
    }

    private Transform3D Pose(in Part p)
    {
        float t = _time, side = (p.Index & 1) == 0 ? 1f : -1f;
        switch (p.Kind)
        {
            case Kind.Ring:
                return new Transform3D(new Basis(Vector3.Up, t * (0.22f + p.Index * 0.09f) * side) * p.Rest.Basis, p.Rest.Origin);
            case Kind.Gimbal:
                return new Transform3D(new Basis(p.Index == 1 ? Vector3.Right : Vector3.Back, t * (0.5f + 0.23f * p.Index) * side) * p.Rest.Basis, p.Rest.Origin);
            case Kind.Disc:
                return new Transform3D(new Basis(Vector3.Up, t * (0.9f - p.Index * 0.22f)) * p.Rest.Basis, p.Rest.Origin);
            case Kind.Segment:
            {
                // Pieces stand off while the boss is healthy and lock together as it is worn down.
                Vector3 outward = p.Rest.Origin.Normalized();
                float gap = 0.13f * _open + 0.012f * MathF.Sin(t * 1.7f + p.Index);
                var turn = new Basis(Vector3.Up, t * 0.16f);
                return new Transform3D(turn * p.Rest.Basis, turn * (p.Rest.Origin + outward * gap));
            }
            case Kind.Tentacle:
            {
                float a = t * 0.9f + p.Index * 1.7f;
                var turn = new Basis(Vector3.Up, 0.16f * MathF.Sin(a)) * new Basis(Vector3.Right, 0.07f * MathF.Sin(a * 0.7f + 1f));
                return new Transform3D(turn * p.Rest.Basis, p.Rest.Origin);
            }
            case Kind.Jaw:
            {
                Vector3 outward = new Vector3(p.Rest.Origin.X, 0f, p.Rest.Origin.Z).Normalized();
                float bite = 0.5f + 0.5f * MathF.Sin(t * 1.6f);
                return new Transform3D(new Basis(outward.Cross(Vector3.Up).Normalized(), -0.5f * bite * bite) * p.Rest.Basis, p.Rest.Origin);
            }
            case Kind.Orbit:
            {
                var turn = new Basis(Vector3.Up, t * 0.7f);
                return new Transform3D(turn * p.Rest.Basis, turn * p.Rest.Origin);
            }
            default:
                return p.Rest;
        }
    }

    private void Load(int tier, byte visual, int key)
    {
        bool phaseChange = _key >= 0 && _key >> 8 == tier && _body != null;
        DropHusk();
        if (phaseChange)
        {
            _husk = _parts;
            _huskRoot = _body;
            for (int i = 0; i < _husk.Length; i++)
            {
                Vector3 o = _husk[i].Node.Mesh.GetAabb().GetCenter() + _husk[i].Rest.Origin;
                float a = i * 2.39996f;
                _husk[i].Fling = new Vector3(o.X, 0.25f, o.Z).Normalized() * 0.75f + new Vector3(MathF.Cos(a), 0.3f, MathF.Sin(a)) * 0.3f;
                _husk[i].Rest = _husk[i].Node.Transform;
            }
            _burst = 1f;
        }
        else
        {
            _body?.QueueFree();
            _burst = 0f;
            _open = 1f;
        }
        _parts = Array.Empty<Part>();
        _body = null;
        _key = key;
        if (!Has(tier, visual)) return;
        _spec = Specs[key];
        _body = SceneOf(tier, _spec.File).Instantiate<Node3D>();
        AddChild(_body);
        var list = new List<Part>();
        Collect(_body, tier, Reach, list);
        if (AfterWarnings)
        {
            foreach (var part in list)
            {
                var mat = (ShaderMaterial)part.Node.MaterialOverride;
                mat.Shader = GD.Load<Shader>("res://shaders/models/area2_boss.gdshader");
                mat.RenderPriority = -2;
            }
        }
        _parts = list.ToArray();
    }

    private static void Collect(Node n, int tier, float reach, List<Part> into)
    {
        if (n is MeshInstance3D m)
        {
            string name = m.Name.ToString();
            int cut = name.IndexOf('_');
            Kind kind = (cut > 0 ? name[..cut] : name) switch
            {
                "ring" => Kind.Ring, "gimbal" => Kind.Gimbal, "seg" => Kind.Segment, "tent" => Kind.Tentacle,
                "jaw" => Kind.Jaw, "orbit" => Kind.Orbit, "disc" => Kind.Disc, _ => Kind.Fixed,
            };
            int index = cut > 0 && int.TryParse(name[(cut + 1)..], out int v) ? v : 0;
            var motion = kind == Kind.Tentacle ? ModelMotion.Swim : ModelMotion.Boil;
            var mat = ModelLibrary.CreateMaterial(tier, motion, 1.0f, 0.75f);
            mat.SetShaderParameter("attractor_reach", reach);
            if (kind == Kind.Tentacle) mat.SetShaderParameter("motion_gain", 1f);
            m.MaterialOverride = mat;
            m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            m.ExtraCullMargin = 400f;
            into.Add(new Part { Node = m, Rest = m.Transform, Kind = kind, Index = index });
        }
        for (int i = 0; i < n.GetChildCount(); i++) Collect(n.GetChild(i), tier, reach, into);
    }

    private void DropHusk()
    {
        _huskRoot?.QueueFree();
        _huskRoot = null;
        _husk = Array.Empty<Part>();
    }
}
