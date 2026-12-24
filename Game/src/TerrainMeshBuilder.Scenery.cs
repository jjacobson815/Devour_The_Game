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
        _ => Array.Empty<PropSpec>(),
    };

    private static bool HasModelScenery(int tier)
    {
        var specs = PropsFor(tier);
        return specs.Length > 0 && ModelLibrary.LoadMesh(tier, specs[0].Model) != null;
    }

    private static void BuildModelScenery(Node3D root, GravityWorld world, BiomeTopology topo, int tier, PropSpot[] edges, List<PropSpot> sanctum)
    {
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

    /// <summary>One draw call for every copy of a scenery model.</summary>
    internal static MultiMeshInstance3D? SpawnModels(Node3D root, int tier, string name, Mesh mesh, List<Transform3D> at, ModelMotion motion, float prominence, Color? tint = null)
    {
        if (at.Count == 0) return null;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = at.Count,
        };
        for (int i = 0; i < at.Count; i++)
        {
            float seed = i * 0.61803f % 1f;
            mm.SetInstanceTransform(i, at[i]);
            mm.SetInstanceColor(i, tint ?? Colors.White);
            mm.SetInstanceCustomData(i, new Color(seed, 0.8f, 0f, 0.85f + 0.3f * seed));
        }
        var node = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = ModelLibrary.CreateMaterial(tier, motion, prominence),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(node);
        return node;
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
                var basis = new Basis(dir * side * step * 1.06f / box3.Size.X, Vector3.Up * high * (0.95f + 0.15f * ((h >> 3 & 7u) / 7f)) / box3.Size.Y, across * -side * thick * 1.45f / box3.Size.Z);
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
