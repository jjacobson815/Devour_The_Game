using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Dresses the campaign's cellular stadium with twelve kinds of tissue prop. Positions come only from the run's seed.
/// Props hug the walls; they stay off bridges, spawn points, anchors, the boss floor and every enemy's start.
/// Purely visual: nothing here collides.
/// </summary>
public static class Area1PropScatter
{
    private const float ToWorld = IsometricStadiumRenderer.SimToWorldScale;

    private readonly record struct Kind(string Model, int Count, float Metres, float Gap, ModelMotion Motion, bool OverChasm = false);

    private static readonly Kind[] Kinds =
    {
        new("prop_bone_lattice_arch", 7, 6.2f, 60f, ModelMotion.Still),
        new("prop_pore_gate", 7, 4.2f, 46f, ModelMotion.Still),
        new("prop_dna_root_coil", 9, 5.0f, 46f, ModelMotion.Still),
        new("prop_membrane_curtain", 8, 4.8f, 44f, ModelMotion.Sway),
        new("prop_fibril_bridge", 6, 5.4f, 48f, ModelMotion.Still),
        new("prop_collagen_bundle", 9, 4.4f, 40f, ModelMotion.Still),
        new("prop_broken_cell_husk", 9, 3.2f, 34f, ModelMotion.Still),
        new("prop_spore_pod", 14, 2.8f, 28f, ModelMotion.Still),
        new("prop_stalked_anemone", 16, 2.7f, 26f, ModelMotion.Sway),
        new("prop_cilia_tuft", 22, 2.2f, 20f, ModelMotion.Sway),
        new("prop_atp_cluster", 16, 1.5f, 18f, ModelMotion.Still),
        new("prop_floating_debris", 6, 3.0f, 90f, ModelMotion.Tumble, OverChasm: true),
    };

    public static Node3D? Build(Node3D parent, CellularStadiumMap map, ulong seed)
    {
        if (ModelLibrary.LoadMesh(1, Kinds[0].Model) == null) return null;
        var root = new Node3D { Name = "Area1Props" };
        parent.AddChild(root);
        var rng = new DetRng(DetRng.Mix(seed, 0xA1A27UL));
        var taken = new List<(NVec2 At, float Gap)>(160);
        var topo = map.Topology;
        foreach (var kind in Kinds)
        {
            var mesh = ModelLibrary.LoadMesh(1, kind.Model);
            if (mesh == null) continue;
            var at = new List<Transform3D>(kind.Count);
            var same = new List<NVec2>(kind.Count);
            for (int tries = 0; tries < 900 && at.Count < kind.Count; tries++)
            {
                NVec2 p = new(rng.Range(-0.95f, 0.95f) * map.HalfExtents.X, rng.Range(-0.93f, 0.93f) * map.HalfExtents.Y);
                float h = topo.Elevation.SampleHeight(p);
                bool chasm = h < -4f;
                if (chasm != kind.OverChasm || !Clear(map, p, kind, taken, out NVec2 wallDir)) continue;
                bool twin = false; // spread copies of one prop out, so no wall gets a row of the same thing
                foreach (var s in same) twin |= NVec2.Distance(s, p) < 95f + kind.Gap;
                if (twin) continue;
                same.Add(p);
                taken.Add((p, kind.Gap));
                float size = kind.Metres * rng.Range(0.8f, 1.2f);
                // Long pieces run along the wall they lean on.
                float yaw = kind.OverChasm ? rng.Range(0f, MathF.Tau) : MathF.Atan2(-wallDir.Y, wallDir.X) + rng.Range(-0.35f, 0.35f);
                float y = kind.OverChasm ? -0.6f : MathF.Max(h, 0f) * ToWorld - 0.05f;
                at.Add(new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * size), new Vector3(p.X * ToWorld, y, p.Y * ToWorld)));
            }
            TerrainMeshBuilder.SpawnModels(root, 1, kind.Model, mesh, at, kind.Motion, kind.OverChasm ? 0.30f : 0.46f, chunk: 24f);
        }
        return root;
    }

    private static bool Clear(CellularStadiumMap map, NVec2 p, Kind kind, List<(NVec2 At, float Gap)> taken, out NVec2 wallDir)
    {
        wallDir = NVec2.UnitX;
        var topo = map.Topology;
        float half = kind.Metres / ToWorld * 0.5f;
        if (NVec2.Distance(p, map.PlayerSpawn) < 70f + half || NVec2.Distance(p, map.RiftCenter) < 90f + half) return false;
        if (NVec2.Distance(p, CellularStadiumGenerator.DefaultBossPosition) < 110f + half) return false;
        foreach (var a in map.AnchorPositions) if (NVec2.Distance(p, a) < 55f + half) return false;
        foreach (var b in map.BridgeSplines)
        {
            NVec2 mid = b.Start * 0.25f + b.Control * 0.5f + b.End * 0.25f;
            float need = b.HalfWidth + half + 6f;
            if (TerrainMeshBuilder.SegmentDistance(p, b.Start, mid) < need || TerrainMeshBuilder.SegmentDistance(p, mid, b.End) < need) return false;
        }
        foreach (var t in taken) if (NVec2.Distance(p, t.At) < MathF.Max(t.Gap, kind.Gap)) return false;
        foreach (var e in topo.Entities)
            if (e.Class != MatterClass.SubThreshold && NVec2.Distance(p, e.Position) < 14f + half * 0.6f) return false;
        if (kind.OverChasm) return true;

        // Near a wall or a chasm rim, never in the middle of the floor where people walk.
        float nearest = float.MaxValue;
        for (int w = 0; w < topo.WallCount; w++)
        {
            ref readonly var wall = ref topo.Walls[w];
            float d = TerrainMeshBuilder.SegmentDistance(p, wall.Start, wall.End);
            if (d >= nearest) continue;
            nearest = d;
            NVec2 dir = wall.End - wall.Start;
            if (dir.LengthSquared() > 1f) wallDir = NVec2.Normalize(dir);
        }
        for (int i = 0; i < 8; i++)
        {
            // The whole footprint must sit on level floor.
            float a = i * MathF.Tau / 8f;
            NVec2 q = p + new NVec2(MathF.Cos(a), MathF.Sin(a)) * half * 0.8f;
            if (MathF.Abs(topo.Elevation.SampleHeight(q) - topo.Elevation.SampleHeight(p)) > 1.5f) return false;
        }
        return nearest > 7f + half * 0.35f && nearest < 24f + half;
    }
}
