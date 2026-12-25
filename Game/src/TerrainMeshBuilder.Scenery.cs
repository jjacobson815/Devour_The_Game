using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using NVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>Real models for scenery and walls. Falls back to the primitive props while an area has no models.</summary>
public static partial class TerrainMeshBuilder
{
    /// <summary>
    /// Edge: along platform rims, set back from the drop. Sanctum: high ground first. Face: hung on cliff faces, facing out.
    /// Void: open floor away from walls, ramps, bridges and points of interest.
    /// </summary>
    private enum Place { Edge, Sanctum, Face, Void }

    private readonly record struct PropSpec(string Model, Place Place, int Count, float Size, ModelMotion Motion = ModelMotion.Still, float Prominence = 0.6f, float Lift = 0f);

    private static PropSpec[] PropsFor(int tier) => tier switch
    {
        2 => new PropSpec[]
        {
            new("prop_sunken_probe", Place.Void, 1, 58f),
            new("prop_whale_bone_arch", Place.Void, 9, 74f, Prominence: 0.45f),
            new("prop_brine_fall", Place.Void, 9, 36f, ModelMotion.Sway),
            new("prop_ammonite_steps", Place.Void, 18, 26f, Prominence: 0.36f),
            new("prop_basalt_columns", Place.Edge, 46, 28f, Prominence: 0.7f),
            new("prop_crinoid_garden", Place.Edge, 60, 17f, ModelMotion.Sway),
            new("prop_barnacle_cluster", Place.Edge, 56, 13f, Prominence: 0.42f),
            new("prop_crinoid_garden", Place.Void, 54, 21f, ModelMotion.Sway),
            new("prop_barnacle_cluster", Place.Void, 30, 16f, Prominence: 0.42f),
            new("prop_basalt_columns", Place.Void, 22, 30f, Prominence: 0.7f),
        },
        3 => new PropSpec[]
        {
            new("prop_city_block", Place.Void, 40, 44f, Prominence: 0.62f),
            new("prop_shuttle_wreck", Place.Void, 5, 48f, Prominence: 0.5f),
            new("prop_docking_arm", Place.Void, 12, 44f, Prominence: 0.45f),
            new("prop_solar_array", Place.Void, 20, 52f, Prominence: 0.55f),
            new("prop_pipe_run", Place.Edge, 50, 22f),
            new("prop_control_tower", Place.Sanctum, 14, 26f, Prominence: 0.8f),
            new("prop_antenna_farm", Place.Edge, 34, 24f, Prominence: 0.6f),
        },
        _ => Array.Empty<PropSpec>(),
    };

    private static bool HasModelScenery(int tier)
    {
        var specs = PropsFor(tier);
        return specs.Length > 0 && ModelLibrary.LoadMesh(tier, specs[0].Model) != null;
    }

    private static void BuildModelScenery(Node3D root, GravityWorld world, BiomeTopology topo, int tier, PropSpot[] edges, List<PropSpot> sanctum)
    {
        if (tier == 2) BuildVents(root, world);
        var specs = PropsFor(tier);
        var voids = VoidSpots(topo, tier, 900);
        int edgeAt = 0, voidAt = 0, sanctumAt = 0;
        foreach (var spec in specs)
        {
            var mesh = ModelLibrary.LoadMesh(tier, spec.Model);
            if (mesh == null) continue;
            var at = new List<Transform3D>(spec.Count);
            for (int i = 0; i < spec.Count; i++)
            {
                PropSpot sp;
                if (spec.Place == Place.Void)
                {
                    if (voidAt >= voids.Count) break;
                    sp = voids[voidAt++];
                }
                else if (spec.Place == Place.Sanctum && sanctum.Count > 0)
                {
                    sp = sanctum[(int)(sanctumAt++ * 2654435761L % sanctum.Count)];
                }
                else
                {
                    sp = edges[(int)(edgeAt++ * 97L % edges.Length)];
                }
                float jitter = 0.75f + ((sp.Hash >> 8) & 0xFFu) / 255f * 0.55f;
                float size = spec.Size * jitter;
                bool face = spec.Place == Place.Face;
                float yaw = face || spec.Place == Place.Edge ? MathF.Atan2(sp.OutNormal.X, sp.OutNormal.Y) : (sp.Hash & 0xFFu) / 255f * MathF.Tau;
                Vector3 outward = new(sp.OutNormal.X, 0f, sp.OutNormal.Y);
                Vector3 pos = sp.Pos + (face ? outward * 3.5f : outward * -MathF.Min(size * 0.28f, 7f)) + Vector3.Up * (spec.Lift * size);
                at.Add(new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * size), pos));
            }
            SpawnModels(root, tier, spec.Model, mesh, at, spec.Motion, spec.Prominence);
        }
    }

    /// <summary>A smoking chimney on every hydrothermal vent the simulation has.</summary>
    private static void BuildVents(Node3D root, GravityWorld world)
    {
        if (world.AbyssalMap is not { VentCount: > 0 } map || ModelLibrary.LoadMesh(2, "vent_smoker") is not { } mesh) return;
        const float size = 52f;
        const int puffs = 14;
        var at = new List<Transform3D>(map.VentCount);
        var smoke = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = map.VentCount * puffs,
        };
        for (int v = 0; v < map.VentCount; v++)
        {
            NVec2 p = map.Vents[v].Position;
            var pos = new Vector3(p.X, MathF.Max(0f, world.SampleElevation(p)) - 1f, p.Y);
            at.Add(new Transform3D(new Basis(Vector3.Up, v * 2.4f).Scaled(Vector3.One * size), pos));
            for (int i = 0; i < puffs; i++)
            {
                int k = v * puffs + i;
                smoke.SetInstanceTransform(k, new Transform3D(Basis.Identity, pos + Vector3.Up * size * 0.80f));
                smoke.SetInstanceCustomData(k, new Color((i + 0.37f * v) / puffs % 1f, 78f, 34f, 1f));
            }
        }
        SpawnModels(root, 2, "Vents", mesh, at, ModelMotion.Still, 0.85f);
        root.AddChild(new MultiMeshInstance3D
        {
            Name = "VentSmoke",
            Multimesh = smoke,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/models/vent_smoke.gdshader"), RenderPriority = 1 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 700f, 4800f)),
        });
    }

    /// <summary>
    /// Draws copies of a scenery model, one MultiMesh per square of the map that holds any, so whatever is off screen
    /// costs nothing. <paramref name="chunk"/> is the side of a square in the parent's units; 0 keeps a single batch.
    /// </summary>
    internal static void SpawnModels(Node3D root, int tier, string name, Mesh mesh, List<Transform3D> at, ModelMotion motion, float prominence, float chunk = 420f)
    {
        if (at.Count == 0) return;
        var material = ModelLibrary.CreateMaterial(tier, motion, prominence, scenery: true);
        var squares = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < at.Count; i++)
        {
            var key = chunk > 0f ? ((int)MathF.Floor(at[i].Origin.X / chunk), (int)MathF.Floor(at[i].Origin.Z / chunk)) : (0, 0);
            if (!squares.TryGetValue(key, out var list)) squares[key] = list = new List<int>();
            list.Add(i);
        }
        foreach (var list in squares.Values)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = mesh,
                InstanceCount = list.Count,
            };
            for (int k = 0; k < list.Count; k++)
            {
                float seed = list[k] * 0.61803f % 1f;
                mm.SetInstanceTransform(k, at[list[k]]);
                mm.SetInstanceColor(k, Colors.White);
                mm.SetInstanceCustomData(k, new Color(seed, 0.8f, 0f, 0.85f + 0.3f * seed));
            }
            root.AddChild(new MultiMeshInstance3D
            {
                Name = name,
                Multimesh = mm,
                MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    private static List<PropSpot> VoidSpots(BiomeTopology topo, int tier, int tries)
    {
        var grid = topo.Elevation;
        var spots = new List<PropSpot>(256);
        for (int i = 0; i < tries && spots.Count < 260; i++)
        {
            uint h = HashCoords(i * 31 + 7, i * 17 + 3, tier + 40);
            uint h2 = HashCoords(i * 13 + 5, i * 29 + 11, tier + 80);
            NVec2 p = new(((h & 0xFFFFu) / 65535f * 2f - 1f) * ScaleTiers.WorldExtent * 0.95f, ((h2 & 0xFFFFu) / 65535f * 2f - 1f) * ScaleTiers.WorldExtent * 0.95f);
            if (p.Length() < 260f || MathF.Abs(grid.SampleHeight(p)) > 1f || NearStructure(topo, p, 34f)) continue;
            bool crowded = false;
            for (int k = 0; k < spots.Count && !crowded; k++)
                crowded = new Vector2(spots[k].Pos.X - p.X, spots[k].Pos.Z - p.Y).LengthSquared() < 46f * 46f;
            if (!crowded) spots.Add(new PropSpot(new Vector3(p.X, -1.5f, p.Y), Vector2.Zero, h ^ h2 << 5));
        }
        return spots;
    }

    private static bool NearStructure(BiomeTopology topo, NVec2 p, float gap)
    {
        for (int w = 0; w < topo.WallCount; w++)
            if (SegmentDistance(p, topo.Walls[w].Start, topo.Walls[w].End) < gap) return true;
        for (int r = 0; r < topo.RampCount; r++)
            if (SegmentDistance(p, topo.Ramps[r].Start, topo.Ramps[r].End) < gap + topo.Ramps[r].HalfWidth) return true;
        for (int b = 0; b < topo.BridgeCount; b++)
            if (SegmentDistance(p, topo.Bridges[b].Start, topo.Bridges[b].End) < gap + topo.Bridges[b].HalfWidth) return true;
        for (int i = 0; i < topo.PoICount; i++)
            if (NVec2.Distance(p, topo.PoIs[i].Center) < topo.PoIs[i].Radius * 0.6f) return true;
        return false;
    }

    internal static float SegmentDistance(NVec2 p, NVec2 a, NVec2 b)
    {
        NVec2 ab = b - a;
        float t = ab.LengthSquared() > 1e-4f ? Math.Clamp(NVec2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return NVec2.Distance(p, a + ab * t);
    }

    /// <summary>Lists the materials that must know where the player is, so walls and props thin out in front of it.</summary>
    internal static void FindScenery(Node node, List<ShaderMaterial> found)
    {
        if (node is MultiMeshInstance3D { MaterialOverride: ShaderMaterial mat } && mat.Shader.ResourcePath.EndsWith("_scenery.gdshader") && !found.Contains(mat))
            found.Add(mat);
        for (int i = 0; i < node.GetChildCount(); i++) FindScenery(node.GetChild(i), found);
    }

    /// <summary>
    /// Lines every standing wall with repeating modules. Called when the terrain is built and again whenever a wall breaks.
    /// Returns false when this area has no wall module, so the plain slab stays visible.
    /// </summary>
    public static bool RebuildWallModules(Node3D terrainRoot, GravityWorld world, int tier)
    {
        var old = terrainRoot.GetNodeOrNull<Node3D>("WallModules");
        if (old != null)
        {
            terrainRoot.RemoveChild(old);
            old.QueueFree();
        }
        var a = ModelLibrary.LoadMesh(tier, "wall_a");
        if (a == null || world.Topology == null) return false;
        var b = ModelLibrary.LoadMesh(tier, "wall_b") ?? a;
        var holder = new Node3D { Name = "WallModules" };
        terrainRoot.AddChild(holder);

        var solidA = new List<Transform3D>();
        var solidB = new List<Transform3D>();
        var weak = new List<Transform3D>();
        for (int i = 0; i < world.WallCount; i++)
        {
            ref readonly var wall = ref world.Walls[i];
            TerrainBarrierGeometry.ComputeBarrierBox(in wall, world.Topology.Elevation, out var box);
            if (!box.Valid) continue;
            Vector3 b0 = ToGodot((box.Bot0L + box.Bot0R) * 0.5f), b1 = ToGodot((box.Bot1L + box.Bot1R) * 0.5f);
            Vector3 t0 = ToGodot((box.Top0L + box.Top0R) * 0.5f);
            float thick = (box.Top0L - box.Top0R).Length();
            Vector3 along = b1 - b0;
            float len = along.Length(), high = MathF.Max(t0.Y - b0.Y, 4f);
            if (len < 1f) continue;
            int n = Math.Max(1, (int)MathF.Round(len / MathF.Max(high * 1.15f, 24f)));
            Vector3 dir = along / len, across = dir.Cross(Vector3.Up).Normalized();
            for (int k = 0; k < n; k++)
            {
                uint h = HashCoords(i * 7 + k, k * 5 + 1, tier);
                var mesh = (h & 1u) == 0 ? a : b;
                Aabb box3 = mesh.GetAabb();
                float side = (h & 2u) == 0 ? 1f : -1f; // turned end for end, so repeats do not show
                float step = len / n;
                var basis = new Basis(dir * side * step * 1.06f / box3.Size.X, Vector3.Up * high * (0.95f + 0.15f * ((h >> 3 & 7u) / 7f)) / box3.Size.Y, across * side * thick * 1.45f / box3.Size.Z);
                var xf = new Transform3D(basis, b0 + dir * (step * (k + 0.5f)));
                if (wall.Kind == WallKind.DestructibleCrust) weak.Add(xf);
                else if (mesh == a) solidA.Add(xf);
                else solidB.Add(xf);
            }
        }
        SpawnModels(holder, tier, "WallA", a, solidA, ModelMotion.Still, 0.72f);
        SpawnModels(holder, tier, "WallB", b, solidB, ModelMotion.Still, 0.72f);
        // Breakable walls use their own cracked module where an area has one, and always sit a little brighter.
        SpawnModels(holder, tier, "WallWeak", ModelLibrary.LoadMesh(tier, "wall_weak") ?? a, weak, ModelMotion.Still, 0.95f);
        return true;
    }
}
