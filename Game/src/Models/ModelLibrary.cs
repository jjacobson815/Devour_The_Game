using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>How a model moves in the vertex shader. Values match <c>motion</c> in model_common.gdshaderinc.</summary>
public enum ModelMotion { Still = 0, Swim = 1, Crawl = 2, Spin = 3, Jelly = 4, Tumble = 5, Sway = 6, Disc = 7, Boil = 8 }

/// <summary>What one kind of body looks like. Purely visual: Scale never touches the simulated radius.</summary>
public sealed class ModelSpec
{
    public readonly string[] Files;
    public readonly float Scale;
    public readonly ModelMotion Motion;
    public readonly float Speed;
    public readonly bool FacesTravel;
    public readonly float Prominence;
    public readonly float Lift;

    public ModelSpec(float scale, ModelMotion motion, float speed, bool facesTravel, float prominence, float lift, params string[] files)
    {
        Scale = scale; Motion = motion; Speed = speed; FacesTravel = facesTravel; Prominence = prominence; Lift = lift; Files = files;
    }
}

/// <summary>
/// Looks models up by area and visual id together (id 70 is a mite in Area 1 and an isopod in Area 2).
/// Anything missing here, or missing on disk, keeps the previous procedural look.
/// </summary>
public static class ModelLibrary
{
    private const float Food = 0.82f, Matter = 0.92f, Enemy = 1.18f;
    private static readonly Dictionary<int, ModelSpec> Specs = new();
    private static readonly Dictionary<string, Mesh?> Meshes = new();
    private static bool? _enabled;

    /// <summary>False with the <c>--no-models</c> review flag, which restores the previous look for comparison.</summary>
    public static bool Enabled => _enabled ??= Array.IndexOf(OS.GetCmdlineUserArgs(), "--no-models") < 0;

    static ModelLibrary()
    {
        Add(1, BioVisual.NutrientVesicle, new(1.15f, ModelMotion.Boil, 1.0f, false, Food, 0f, "nutrient_vesicle"));
        Add(1, BioVisual.Mitochondrion, new(1.7f, ModelMotion.Swim, 0.35f, false, Matter, 0f, "mitochondrion"));
        Add(1, BioVisual.CrawlingMite, new(2.3f, ModelMotion.Crawl, 1.0f, true, Enemy, 0f, "crawling_mite_a", "crawling_mite_b"));
        Add(1, BioVisual.FlagellateSwimmer, new(2.6f, ModelMotion.Swim, 1.0f, true, Enemy, 0f, "flagellate_swimmer_a", "flagellate_swimmer_b"));
        Add(1, BioVisual.Lysosome, new(1.7f, ModelMotion.Boil, 1.0f, false, Enemy, 0f, "lysosome"));
        Add(1, BioVisual.ViralCapsid, new(2.1f, ModelMotion.Crawl, 0.35f, false, Enemy, 0f, "viral_capsid"));

        Add(2, AbyssalVisual.SchoolingKrill, new(3.4f, ModelMotion.Swim, 1.2f, true, Food, 0f, "schooling_krill_a", "schooling_krill_b", "schooling_krill_c"));
        Add(2, AbyssalVisual.VentPyrite, new(1.5f, ModelMotion.Tumble, 0.8f, false, Food, 0f, "vent_pyrite"));
        Add(2, AbyssalVisual.CoralMembrane, new(2.4f, ModelMotion.Still, 0.3f, false, Matter, -0.15f, "coral_membrane_a", "coral_membrane_b", "coral_membrane_c"));
        Add(2, AbyssalVisual.ArmoredIsopod, new(2.4f, ModelMotion.Crawl, 1.0f, true, Enemy, 0f, "armored_isopod"));
        Add(2, AbyssalVisual.StingingSiphonophore, new(3.2f, ModelMotion.Jelly, 1.0f, true, Enemy, 0f, "stinging_siphonophore"));
        // The boss itself is a BossModelView; this is for the limbs that circle it under the same id.
        Add(2, AbyssalVisual.AbyssalBehemoth, new(2.6f, ModelMotion.Swim, 0.6f, true, Matter, 0f, "behemoth_tentacle"));

        Add(3, OrbitalVisual.OrbitalSatellite, new(2.4f, ModelMotion.Tumble, 0.5f, false, Food, 0f, "orbital_satellite_a", "orbital_satellite_b", "orbital_satellite_c"));
        Add(3, OrbitalVisual.CapacitorCluster, new(1.6f, ModelMotion.Still, 0.3f, false, Food, 0f, "capacitor_cluster"));
        Add(3, OrbitalVisual.TectonicPlateNode, new(2.3f, ModelMotion.Still, 0.3f, false, Matter, -0.10f, "tectonic_plate_a", "tectonic_plate_b"));
        Add(3, OrbitalVisual.MagneticPylon, new(2.6f, ModelMotion.Still, 0.3f, false, Matter, 0f, "magnetic_pylon"));
        Add(3, OrbitalVisual.DefenseFleetInterceptor, new(3.2f, ModelMotion.Still, 1.0f, true, Enemy, 0.15f, "fleet_interceptor"));
        Add(3, OrbitalVisual.EmpContainmentMine, new(2.7f, ModelMotion.Spin, 0.6f, false, Enemy, 0.10f, "emp_mine"));
    }

    private static int Key(int tier, int visual) => tier << 8 | visual;
    private static void Add(int tier, byte visual, ModelSpec spec) => Specs[Key(tier, visual)] = spec;

    public static ModelSpec? Find(int tier, byte visual) =>
        Enabled && Specs.TryGetValue(Key(tier, visual), out var s) && LoadMesh(tier, s.Files[0]) != null ? s : null;

    public static string PathOf(int tier, string name) => $"res://assets/tier{tier}/models/{name}.glb";

    /// <summary>Loads a single-mesh model once and keeps it for the whole session.</summary>
    public static Mesh? LoadMesh(int tier, string name)
    {
        if (!Enabled) return null;
        string path = PathOf(tier, name);
        if (Meshes.TryGetValue(path, out var cached)) return cached;
        Mesh? mesh = null;
        if (ResourceLoader.Exists(path) && GD.Load<PackedScene>(path) is { } scene)
        {
            var root = scene.Instantiate();
            mesh = FindMesh(root);
            root.Free();
        }
        Meshes[path] = mesh;
        return mesh;
    }

    private static Mesh? FindMesh(Node n)
    {
        if (n is MeshInstance3D { Mesh: { } m }) return m;
        for (int i = 0; i < n.GetChildCount(); i++)
            if (FindMesh(n.GetChild(i)) is { } found) return found;
        return null;
    }

    /// <param name="scenery">Uses the area's see-through shader, if it has one, so scenery never hides the player.</param>
    public static ShaderMaterial CreateMaterial(int tier, ModelMotion motion, float prominence, float glow = 1f, bool scenery = false)
    {
        string kind = scenery && tier == 2 ? "scenery" : "model";
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>($"res://shaders/models/area{Math.Clamp(tier, 1, 5)}_{kind}.gdshader") };
        mat.SetShaderParameter("motion", (int)motion);
        mat.SetShaderParameter("prominence", prominence);
        mat.SetShaderParameter("glow_energy", glow);
        return mat;
    }
}
