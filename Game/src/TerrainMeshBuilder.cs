using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using NVec2 = System.Numerics.Vector2;
using NVec3 = System.Numerics.Vector3;

namespace Accretion.Game;

/// <summary>
/// Builds the procedural 3D multi-elevation terrain hierarchy (walkable surface, sculpted stratified cliffs,
/// stepped ramps, arched bridges, chasm mist, and 350 biome props) from a GravityWorld's BiomeTopology.
/// </summary>
public static class TerrainMeshBuilder
{
    private readonly struct PropSpot
    {
        public readonly Vector3 Pos;
        public readonly Vector2 OutNormal;
        public readonly uint Hash;

        public PropSpot(Vector3 pos, Vector2 outNormal, uint hash)
        {
            Pos = pos;
            OutNormal = outNormal;
            Hash = hash;
        }
    }

    public static Node3D Build(GravityWorld world, int tier)
    {
        var root = new Node3D { Name = $"TerrainTier{tier}" };
        var topo = world.Topology;
        if (topo == null) return root;

        var terrainMat = CreateTerrainMaterial(tier);

        var walkableMesh = BuildWalkableMesh(topo);
        if (walkableMesh != null)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "WalkableSurface",
                Mesh = walkableMesh,
                MaterialOverride = terrainMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        var cliffMesh = BuildCliffMesh(topo);
        if (cliffMesh != null)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "StratifiedCliffs",
                Mesh = cliffMesh,
                MaterialOverride = terrainMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        var barrierMesh = BuildBarrierMesh(world);
        if (barrierMesh != null)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "TerrainBarriers",
                Mesh = barrierMesh,
                MaterialOverride = CreateBarrierMaterial(tier),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        var structuresMesh = BuildRampsAndBridgesMesh(topo);
        if (structuresMesh != null)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "RampsAndBridges",
                Mesh = structuresMesh,
                MaterialOverride = terrainMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        AddChasmMistPlanes(root, topo, tier);
        BuildBiomeProps(root, topo, tier);

        return root;
    }

    private static ShaderMaterial CreateTerrainMaterial(int tier)
    {
        var shader = GD.Load<Shader>("res://shaders/terrain_arpg.gdshader");
        var mat = new ShaderMaterial { Shader = shader, RenderPriority = -1 };
        mat.SetShaderParameter("tier_index", tier);

        switch (tier)
        {
            case 1:
                mat.SetShaderParameter("tier_color", new Color(0.10f, 0.90f, 0.70f));
                mat.SetShaderParameter("albedo_floor", new Color(0.06f, 0.15f, 0.16f));
                mat.SetShaderParameter("albedo_cliff", new Color(0.04f, 0.08f, 0.11f));
                mat.SetShaderParameter("albedo_path", new Color(0.14f, 0.24f, 0.22f));
                mat.SetShaderParameter("rim_color", new Color(0.18f, 0.58f, 0.52f));
                break;
            case 2:
                mat.SetShaderParameter("tier_color", new Color(0.10f, 0.55f, 1.00f));
                mat.SetShaderParameter("albedo_floor", new Color(0.07f, 0.12f, 0.18f));
                mat.SetShaderParameter("albedo_cliff", new Color(0.04f, 0.06f, 0.10f));
                mat.SetShaderParameter("albedo_path", new Color(0.15f, 0.20f, 0.26f));
                mat.SetShaderParameter("rim_color", new Color(0.24f, 0.48f, 0.68f));
                break;
            default:
                mat.SetShaderParameter("tier_color", new Color(0.85f, 0.65f, 0.25f));
                mat.SetShaderParameter("albedo_floor", new Color(0.08f, 0.08f, 0.14f));
                mat.SetShaderParameter("albedo_cliff", new Color(0.04f, 0.04f, 0.08f));
                mat.SetShaderParameter("albedo_path", new Color(0.18f, 0.16f, 0.24f));
                mat.SetShaderParameter("rim_color", new Color(0.45f, 0.38f, 0.62f));
                break;
        }
        return mat;
    }

    private static ShaderMaterial CreateBarrierMaterial(int tier)
    {
        var mat = CreateTerrainMaterial(tier);
        mat.SetShaderParameter("show_walls", true);

        Color wallColor = tier switch
        {
            1 => new Color(0.14f, 0.78f, 0.62f, 1.0f),
            2 => new Color(0.18f, 0.72f, 0.88f, 1.0f),
            _ => new Color(0.68f, 0.52f, 0.85f, 1.0f)
        };
        mat.SetShaderParameter("wall_color", wallColor);
        return mat;
    }

    private static ArrayMesh? BuildWalkableMesh(BiomeTopology topo)
    {
        var grid = topo.Elevation;
        const int dim = ElevationGrid.Dim;
        const float extent = ElevationGrid.Extent;
        const float cs = ElevationGrid.CellSize;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool any = false;

        for (int cy = 0; cy < dim; cy++)
        {
            float z0 = -extent + cy * cs;
            float z1 = z0 + cs;

            for (int cx = 0; cx < dim; cx++)
            {
                int idx = cy * dim + cx;
                var flags = grid.FlagsField[idx];
                if ((flags & CellWalkFlags.Walkable) == 0) continue;
                if ((flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0) continue;

                float x0 = -extent + cx * cs;
                float x1 = x0 + cs;
                var myBand = grid.BandField[idx];
                if (myBand == ElevationBand.LowerBasin && (flags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0) continue;
                float myH = grid.HeightField[idx];

                float h00 = SampleCornerHeight(grid, cx, cy, -1, -1, myBand, myH, flags);
                float h10 = SampleCornerHeight(grid, cx, cy, 1, -1, myBand, myH, flags);
                float h01 = SampleCornerHeight(grid, cx, cy, -1, 1, myBand, myH, flags);
                float h11 = SampleCornerHeight(grid, cx, cy, 1, 1, myBand, myH, flags);

                float bandNorm = Math.Clamp((int)myBand * 0.5f, 0f, 1f);
                float rimW = (flags & CellWalkFlags.CliffEdge) != 0 ? 1.0f : (HasCliffNeighbor(grid, cx, cy) ? 0.35f : 0f);
                float pathW = (flags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0 ? 1.0f : ComputePoiPathWeight(topo, x0 + cs * 0.5f, z0 + cs * 0.5f);
                float ao = HasHigherNeighbor(grid, cx, cy, myBand) ? 0.38f : 1.0f;

                var col = new Color(bandNorm, rimW, pathW, ao);

                var v00 = new Vector3(x0, h00, z0);
                var v10 = new Vector3(x1, h10, z0);
                var v01 = new Vector3(x0, h01, z1);
                var v11 = new Vector3(x1, h11, z1);

                var n1 = (v11 - v00).Cross(v01 - v00).Normalized();
                var n2 = (v10 - v00).Cross(v11 - v00).Normalized();
                if (n1.Y < 0f) n1 = -n1;
                if (n2.Y < 0f) n2 = -n2;

                EmitTri(st, v00, v10, v11, n2, col);
                EmitTri(st, v00, v11, v01, n1, col);
                any = true;
            }
        }

        if (!any) return null;
        st.Index();
        return st.Commit();
    }

    private static float SampleCornerHeight(ElevationGrid grid, int cx, int cy, int dx, int dy, ElevationBand myBand, float myH, CellWalkFlags myFlags)
    {
        bool isRampOrBridge = (myFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0;
        float sum = myH;
        int count = 1;

        for (int oy = 0; oy <= 1; oy++)
        {
            for (int ox = 0; ox <= 1; ox++)
            {
                if (ox == 0 && oy == 0) continue;
                int nx = cx + ox * dx;
                int ny = cy + oy * dy;
                if ((uint)nx >= ElevationGrid.Dim || (uint)ny >= ElevationGrid.Dim) continue;
                int nIdx = ny * ElevationGrid.Dim + nx;
                var nFlags = grid.FlagsField[nIdx];
                if ((nFlags & CellWalkFlags.Walkable) == 0) continue;
                float nh = grid.HeightField[nIdx];
                bool nIsRampOrBridge = (nFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0;
                if (grid.BandField[nIdx] == myBand || ((isRampOrBridge || nIsRampOrBridge) && MathF.Abs(nh - myH) <= 4.5f))
                {
                    sum += nh;
                    count++;
                }
            }
        }
        return sum / count;
    }

    private static bool HasCliffNeighbor(ElevationGrid grid, int cx, int cy)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if ((uint)nx >= ElevationGrid.Dim || (uint)ny >= ElevationGrid.Dim) continue;
                if ((grid.FlagsField[ny * ElevationGrid.Dim + nx] & CellWalkFlags.CliffEdge) != 0) return true;
            }
        }
        return false;
    }

    private static bool HasHigherNeighbor(ElevationGrid grid, int cx, int cy, ElevationBand myBand)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if ((uint)nx >= ElevationGrid.Dim || (uint)ny >= ElevationGrid.Dim) continue;
                if (grid.BandField[ny * ElevationGrid.Dim + nx] > myBand) return true;
            }
        }
        return false;
    }

    private static float ComputePoiPathWeight(BiomeTopology topo, float x, float z)
    {
        for (int i = 0; i < topo.PoICount; i++)
        {
            ref readonly var poi = ref topo.PoIs[i];
            float dx = x - poi.Center.X;
            float dz = z - poi.Center.Y;
            float r = poi.Radius * 0.85f;
            float dSq = dx * dx + dz * dz;
            if (dSq < r * r)
            {
                return 0.65f * (1f - MathF.Sqrt(dSq) / r);
            }
        }
        return 0f;
    }

    private static ArrayMesh? BuildCliffMesh(BiomeTopology topo)
    {
        var grid = topo.Elevation;
        const int dim = ElevationGrid.Dim;
        const float extent = ElevationGrid.Extent;
        const float cs = ElevationGrid.CellSize;
        const int steps = 5;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool any = false;

        for (int cy = 0; cy < dim; cy++)
        {
            float z0 = -extent + cy * cs;
            float z1 = z0 + cs;

            for (int cx = 0; cx < dim; cx++)
            {
                int idx = cy * dim + cx;
                var flags = grid.FlagsField[idx];
                if ((flags & CellWalkFlags.Walkable) == 0) continue;
                if ((flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0) continue;

                float topY = grid.HeightField[idx];
                float bandNorm = Math.Clamp((int)grid.BandField[idx] * 0.5f, 0f, 1f);
                float x0 = -extent + cx * cs;
                float x1 = x0 + cs;

                for (int dir = 0; dir < 4; dir++)
                {
                    int dx = dir == 0 ? 1 : (dir == 1 ? -1 : 0);
                    int dy = dir == 2 ? 1 : (dir == 3 ? -1 : 0);
                    int nx = cx + dx;
                    int ny = cy + dy;
                    if ((uint)nx >= dim || (uint)ny >= dim) continue;

                    int nIdx = ny * dim + nx;
                    var nFlags = grid.FlagsField[nIdx];
                    bool neighborChasm = (nFlags & CellWalkFlags.ChasmVoid) != 0 && (nFlags & CellWalkFlags.Bridge) == 0;
                    float nH = grid.HeightField[nIdx];

                    if (!neighborChasm && topY - nH <= 2.0f) continue;

                    float bottomY = neighborChasm ? -28f : nH;
                    float endY = bottomY - 14f;

                    Vector2 pA, pB, outN;
                    switch (dir)
                    {
                        case 0: // +X
                            pA = new Vector2(x1, z0); pB = new Vector2(x1, z1); outN = new Vector2(1f, 0f);
                            break;
                        case 1: // -X
                            pA = new Vector2(x0, z1); pB = new Vector2(x0, z0); outN = new Vector2(-1f, 0f);
                            break;
                        case 2: // +Z
                            pA = new Vector2(x1, z1); pB = new Vector2(x0, z1); outN = new Vector2(0f, 1f);
                            break;
                        default: // -Z
                            pA = new Vector2(x0, z0); pB = new Vector2(x1, z0); outN = new Vector2(0f, -1f);
                            break;
                    }

                    Vector3 prevA = new(pA.X, topY, pA.Y);
                    Vector3 prevB = new(pB.X, topY, pB.Y);

                    for (int s = 1; s <= steps; s++)
                    {
                        float t = s / (float)steps;
                        float y = topY + (endY - topY) * t;
                        float lip = s == 1 ? 0.95f : (0.55f + (s - 1) * 0.35f);

                        float offA = lip + Fbm1D(pA.X * 0.08f + pA.Y * 0.11f + s * 3.1f) * 1.4f;
                        float offB = lip + Fbm1D(pB.X * 0.08f + pB.Y * 0.11f + s * 3.1f) * 1.4f;

                        Vector3 nextA = new(pA.X + outN.X * offA, y, pA.Y + outN.Y * offA);
                        Vector3 nextB = new(pB.X + outN.X * offB, y, pB.Y + outN.Y * offB);

                        var n = (nextB - prevA).Cross(nextA - prevA).Normalized();
                        float ao = 1.0f - t * 0.72f;
                        float rim = s <= 1 ? 1.0f : 0.20f;
                        var col = new Color(bandNorm, rim, 0f, ao);

                        EmitQuad(st, prevB, prevA, nextA, nextB, n, col);

                        prevA = nextA;
                        prevB = nextB;
                    }
                    any = true;
                }
            }
        }

        if (!any) return null;
        st.Index();
        return st.Commit();
    }

    public static ArrayMesh? BuildBarrierMesh(GravityWorld world)
    {
        var topo = world.Topology;
        if (topo == null) return null;
        return BuildBarrierMesh(world.Walls.AsSpan(0, world.WallCount), topo.Elevation);
    }

    private static ArrayMesh? BuildBarrierMesh(ReadOnlySpan<TerrainWallSegment> walls, ElevationGrid? elevation)
    {
        if (TerrainBarrierGeometry.CountRenderableBarriers(walls) == 0)
        {
            return null;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool any = false;

        for (int i = 0; i < walls.Length; i++)
        {
            ref readonly var wall = ref walls[i];
            TerrainBarrierGeometry.ComputeBarrierBox(in wall, elevation, out var box);
            if (!box.Valid) continue;

            Color col = wall.Kind switch
            {
                WallKind.SolidBasalt => new Color(0.25f, 0.80f, 0.0f, 0.90f),
                WallKind.DestructibleCrust => new Color(0.55f, 1.00f, 0.0f, 0.95f),
                WallKind.SemiPermeableGate => new Color(0.75f, 0.65f, 0.25f, 0.75f),
                WallKind.ReflectiveCrystal => new Color(0.95f, 1.00f, 0.50f, 1.00f),
                _ => new Color(0.50f, 0.85f, 0.0f, 0.90f)
            };

            Vector3 t0L = ToGodot(box.Top0L);
            Vector3 t0R = ToGodot(box.Top0R);
            Vector3 t1L = ToGodot(box.Top1L);
            Vector3 t1R = ToGodot(box.Top1R);
            Vector3 b0L = ToGodot(box.Bot0L);
            Vector3 b0R = ToGodot(box.Bot0R);
            Vector3 b1L = ToGodot(box.Bot1L);
            Vector3 b1R = ToGodot(box.Bot1R);

            EmitBarrierQuad(st, t0L, t1L, t1R, t0R, ToGodot(box.NormalTop), col, 1f, 1f, 1f, 1f);
            EmitBarrierQuad(st, t0L, b0L, b1L, t1L, ToGodot(box.NormalLeft), col, 1f, 0f, 0f, 1f);
            EmitBarrierQuad(st, t1R, b1R, b0R, t0R, ToGodot(box.NormalRight), col, 1f, 0f, 0f, 1f);
            EmitBarrierQuad(st, t0R, b0R, b0L, t0L, ToGodot(box.NormalFront), col, 1f, 0f, 0f, 1f);
            EmitBarrierQuad(st, t1L, b1L, b1R, t1R, ToGodot(box.NormalBack), col, 1f, 0f, 0f, 1f);
            any = true;
        }

        if (!any) return null;
        st.Index();
        return st.Commit();
    }

    private static void EmitBarrierQuad(
        SurfaceTool st,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 normal, Color col,
        float va, float vb, float vc, float vd)
    {
        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(0f, va)); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(0f, vb)); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(1f, vc)); st.AddVertex(c);

        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(0f, va)); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(1f, vc)); st.AddVertex(c);
        st.SetColor(col); st.SetNormal(normal); st.SetUV(new Vector2(1f, vd)); st.AddVertex(d);
    }

    private static Vector3 ToGodot(NVec3 v) => new(v.X, v.Y, v.Z);

    private static ArrayMesh? BuildRampsAndBridgesMesh(BiomeTopology topo)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        bool any = false;

        // 1. Stepped stone/chitin staircases & side curb parapets for TerrainRamps
        for (int i = 0; i < topo.RampCount; i++)
        {
            ref readonly var ramp = ref topo.Ramps[i];
            NVec2 ab = ramp.End - ramp.Start;
            float len = ab.Length();
            if (len < 1e-3f) continue;
            NVec2 dir = ab / len;
            NVec2 perp = new(-dir.Y, dir.X);
            float hw = MathF.Max(ramp.HalfWidth, 8f);
            int steps = Math.Max(6, (int)(len / 6f));

            var treadCol = new Color(0.5f, 0.35f, 1.0f, 0.90f);
            var curbCol = new Color(0.6f, 0.90f, 0.45f, 0.85f);

            for (int s = 0; s < steps; s++)
            {
                float t0 = s / (float)steps;
                float t1 = (s + 1) / (float)steps;
                NVec2 p0 = ramp.Start + ab * t0;
                NVec2 p1 = ramp.Start + ab * t1;
                float y0 = ramp.LowHeight3D + (ramp.HighHeight3D - ramp.LowHeight3D) * t0;
                float y1 = ramp.LowHeight3D + (ramp.HighHeight3D - ramp.LowHeight3D) * t1;

                EmitOrientedSlab(st, p0, p1, perp, hw, y1 + 0.15f, y0 - 1.5f, treadCol);
            }

            // Left and right curb parapets (+2.5f high)
            for (int side = -1; side <= 1; side += 2)
            {
                NVec2 offset = perp * (side * (hw + 1.0f));
                EmitSlopedParapet(st, ramp.Start + offset, ramp.End + offset, perp, 1.1f, ramp.LowHeight3D, ramp.HighHeight3D, 2.5f, curbCol);
            }
            any = true;
        }

        // 2. Arched decks, side parapets, and chasm support pillars for TerrainBridges
        for (int i = 0; i < topo.BridgeCount; i++)
        {
            ref readonly var br = ref topo.Bridges[i];
            if (br.Broken != 0) continue;
            NVec2 ab = br.End - br.Start;
            float len = ab.Length();
            if (len < 1e-3f) continue;
            NVec2 dir = ab / len;
            NVec2 perp = new(-dir.Y, dir.X);
            float hw = MathF.Max(br.HalfWidth, 8f);
            int segs = Math.Max(10, (int)(len / 10f));

            var deckCol = new Color(0.6f, 0.40f, 1.0f, 0.92f);
            var parapetCol = new Color(0.75f, 0.95f, 0.40f, 0.88f);
            var pillarCol = new Color(0.25f, 0.30f, 0.0f, 0.45f);

            for (int s = 0; s < segs; s++)
            {
                float t0 = s / (float)segs;
                float t1 = (s + 1) / (float)segs;
                NVec2 p0 = br.Start + ab * t0;
                NVec2 p1 = br.Start + ab * t1;
                float y0 = br.DeckHeight3D + br.ArchHeight3D * 4f * t0 * (1f - t0);
                float y1 = br.DeckHeight3D + br.ArchHeight3D * 4f * t1 * (1f - t1);

                EmitSlopedParapet(st, p0, p1, perp, hw, y0 - 2.6f, y1 - 2.6f, 2.8f, deckCol);

                for (int side = -1; side <= 1; side += 2)
                {
                    NVec2 offset = perp * (side * (hw + 0.9f));
                    EmitSlopedParapet(st, p0 + offset, p1 + offset, perp, 1.0f, y0, y1, 2.5f, parapetCol);
                }
            }

            // Underside support pillars descending into the chasm (-42f)
            float[] pillarTs = { 0.28f, 0.72f };
            foreach (float pt in pillarTs)
            {
                NVec2 center = br.Start + ab * pt;
                float deckY = br.DeckHeight3D + br.ArchHeight3D * 4f * pt * (1f - pt);
                for (int side = -1; side <= 1; side += 2)
                {
                    NVec2 pPos = center + perp * (side * (hw - 1.5f));
                    EmitPillarBox(st, new Vector3(pPos.X, deckY - 2.2f, pPos.Y), -42f, 3.2f, pillarCol);
                }
            }
            any = true;
        }

        if (!any) return null;
        st.Index();
        return st.Commit();
    }

    private static void AddChasmMistPlanes(Node3D root, BiomeTopology topo, int tier)
    {
        var shader = GD.Load<Shader>("res://shaders/chasm_mist.gdshader");
        var mat = new ShaderMaterial { Shader = shader, RenderPriority = -1 };
        Color tc = tier == 1 ? new Color(0.1f, 0.9f, 0.7f) : (tier == 2 ? new Color(0.1f, 0.55f, 1.0f) : new Color(0.9f, 0.65f, 0.25f));
        mat.SetShaderParameter("tier_color", tc);
        mat.SetShaderParameter("mist_color", tier == 2 ? new Color(0.015f, 0.055f, 0.12f) : new Color(0.018f, 0.075f, 0.085f));
        mat.SetShaderParameter("ray_color", tc * 0.75f);
        mat.SetShaderParameter("opacity", 0.62f);

        for (int i = 0; i < topo.PlateauCount; i++)
        {
            ref readonly var pl = ref topo.Plateaus[i];
            if (pl.Band != ElevationBand.Chasm) continue;

            root.AddChild(new MeshInstance3D
            {
                Name = $"ChasmMist{i}",
                Mesh = new PlaneMesh { Size = new Vector2(pl.HalfExtents.X * 2.15f, pl.HalfExtents.Y * 2.15f) },
                Position = new Vector3(pl.Center.X, -14f, pl.Center.Y),
                Rotation = new Vector3(0f, -pl.RotationRad, 0f),
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
    }

    private static void BuildBiomeProps(Node3D root, BiomeTopology topo, int tier)
    {
        const int targetProps = 350;
        var grid = topo.Elevation;
        var candidates = new List<PropSpot>(1024);

        for (int cy = 1; cy < ElevationGrid.Dim - 1; cy++)
        {
            for (int cx = 1; cx < ElevationGrid.Dim - 1; cx++)
            {
                int idx = cy * ElevationGrid.Dim + cx;
                var flags = grid.FlagsField[idx];
                if ((flags & CellWalkFlags.Walkable) == 0) continue;
                if ((flags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0) continue;
                if ((flags & CellWalkFlags.CliffEdge) == 0) continue;

                NVec2 c = ElevationGrid.CellCenter(cx, cy);
                float h = grid.HeightField[idx];
                NVec2 cn = grid.CliffNormalField[idx];
                uint hash = HashCoords(cx, cy, tier);
                candidates.Add(new PropSpot(new Vector3(c.X, h, c.Y), new Vector2(cn.X, cn.Y), hash));
            }
        }

        if (candidates.Count == 0)
        {
            for (int i = 0; i < targetProps; i++)
            {
                float ang = (i / (float)targetProps) * MathF.Tau;
                float r = ScaleTiers.WorldExtent * 0.92f;
                candidates.Add(new PropSpot(
                    new Vector3(MathF.Cos(ang) * r, 0f, MathF.Sin(ang) * r),
                    new Vector2(-MathF.Cos(ang), -MathF.Sin(ang)),
                    (uint)(i * 2654435761u)));
            }
        }

        var selected = new PropSpot[targetProps];
        for (int i = 0; i < targetProps; i++)
        {
            int pick = (int)(((long)i * candidates.Count) / targetProps);
            selected[i] = candidates[Math.Clamp(pick, 0, candidates.Count - 1)];
        }

        if (tier == 1)
        {
            SpawnPropBatch(root, "ChromatinRootArches", CreateArchMesh(10f, 12f), CreatePropMat(new Color(0.08f, 0.24f, 0.22f), new Color(0.12f, 0.78f, 0.62f), 0.55f), selected, 0, 120, true);
            SpawnPropBatch(root, "AtpClusters", new SphereMesh { Radius = 3.2f, Height = 5.4f, RadialSegments = 8, Rings = 4 }, CreatePropMat(new Color(0.85f, 0.68f, 0.18f), new Color(1.0f, 0.78f, 0.22f), 1.45f), selected, 120, 130, false);
            SpawnPropBatch(root, "PorePillars", new CylinderMesh { TopRadius = 1.8f, BottomRadius = 3.4f, Height = 12f, RadialSegments = 8 }, CreatePropMat(new Color(0.09f, 0.16f, 0.19f), new Color(0.10f, 0.65f, 0.55f), 0.35f), selected, 250, 100, true);
        }
        else if (tier == 2)
        {
            SpawnPropBatch(root, "HydrothermalSpires", new CylinderMesh { TopRadius = 1.4f, BottomRadius = 4.2f, Height = 16f, RadialSegments = 8 }, CreatePropMat(new Color(0.08f, 0.10f, 0.14f), new Color(1.0f, 0.45f, 0.15f), 0.75f), selected, 0, 100, true);
            SpawnPropBatch(root, "MushroomCorals", CreateMushroomCoralMesh(), CreatePropMat(new Color(0.14f, 0.38f, 0.52f), new Color(0.15f, 0.85f, 1.0f), 1.35f), selected, 100, 110, false);
            SpawnPropBatch(root, "CalcifiedRibArches", CreateArchMesh(11f, 14f), CreatePropMat(new Color(0.24f, 0.32f, 0.38f), new Color(0.12f, 0.55f, 0.85f), 0.35f), selected, 210, 80, true);
            SpawnWaterfallRibbons(root, selected, 290, 60);
        }
        else
        {
            SpawnPropBatch(root, "VoidMonoliths", new BoxMesh { Size = new Vector3(3.5f, 16f, 3.5f) }, CreatePropMat(new Color(0.12f, 0.10f, 0.22f), new Color(0.65f, 0.45f, 1.0f), 0.85f), selected, 0, targetProps, true);
        }
    }

    private static void SpawnPropBatch(Node3D root, string name, Mesh mesh, Material mat, PropSpot[] spots, int start, int count, bool castShadow)
    {
        if (count <= 0) return;
        mesh.SurfaceSetMaterial(0, mat);
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = count
        };

        for (int i = 0; i < count; i++)
        {
            ref readonly var sp = ref spots[start + i];
            float yaw = ((sp.Hash & 0xFFu) / 255f) * MathF.Tau;
            float scale = 0.75f + (((sp.Hash >> 8) & 0xFFu) / 255f) * 0.70f;
            var basis = Basis.FromEuler(new Vector3(0f, yaw, 0f)).Scaled(new Vector3(scale, scale, scale));
            mm.SetInstanceTransform(i, new Transform3D(basis, sp.Pos));
        }

        root.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static void SpawnWaterfallRibbons(Node3D root, PropSpot[] spots, int start, int count)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.35f, 0.85f, 1.0f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.25f, 0.80f, 1.0f),
            EmissionEnergyMultiplier = 1.6f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.15f
        };
        var mesh = new BoxMesh { Size = new Vector3(4.5f, 26f, 0.6f) };
        mesh.SurfaceSetMaterial(0, mat);

        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = count,
            VisibleInstanceCount = count
        };

        for (int i = 0; i < count; i++)
        {
            ref readonly var sp = ref spots[start + i];
            float yaw = MathF.Atan2(sp.OutNormal.X, sp.OutNormal.Y);
            var pos = sp.Pos + new Vector3(sp.OutNormal.X * 1.8f, -12.5f, sp.OutNormal.Y * 1.8f);
            var basis = Basis.FromEuler(new Vector3(0f, yaw, 0f));
            mm.SetInstanceTransform(i, new Transform3D(basis, pos));
        }

        root.AddChild(new MultiMeshInstance3D
        {
            Name = "BrineWaterfalls",
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private static StandardMaterial3D CreatePropMat(Color albedo, Color emission, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Roughness = 0.65f,
        EmissionEnabled = true,
        Emission = emission,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh CreateArchMesh(float span, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segs = 8;
        float r = 1.1f;
        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs;
            float t1 = (i + 1) / (float)segs;
            float a0 = t0 * MathF.PI;
            float a1 = t1 * MathF.PI;
            var p0 = new Vector3(MathF.Cos(a0) * span * 0.5f, MathF.Sin(a0) * height, 0f);
            var p1 = new Vector3(MathF.Cos(a1) * span * 0.5f, MathF.Sin(a1) * height, 0f);
            EmitSegmentBox(st, p0, p1, r);
        }
        st.Index();
        return st.Commit();
    }

    private static ArrayMesh CreateMushroomCoralMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitSegmentBox(st, Vector3.Zero, new Vector3(0f, 4.5f, 0f), 0.7f);
        EmitSegmentBox(st, new Vector3(-2.6f, 4.5f, 0f), new Vector3(2.6f, 4.5f, 0f), 1.6f);
        st.Index();
        return st.Commit();
    }

    private static void EmitSegmentBox(SurfaceTool st, Vector3 a, Vector3 b, float r)
    {
        Vector3 dir = b - a;
        float len = dir.Length();
        if (len < 1e-4f) return;
        dir /= len;
        Vector3 side = MathF.Abs(dir.Y) < 0.9f ? dir.Cross(Vector3.Up).Normalized() : Vector3.Right;
        Vector3 up = side.Cross(dir).Normalized();

        Vector3 a00 = a - side * r - up * r;
        Vector3 a10 = a + side * r - up * r;
        Vector3 a01 = a - side * r + up * r;
        Vector3 a11 = a + side * r + up * r;

        Vector3 b00 = b - side * r - up * r;
        Vector3 b10 = b + side * r - up * r;
        Vector3 b01 = b - side * r + up * r;
        Vector3 b11 = b + side * r + up * r;

        EmitQuad(st, a01, b01, b11, a11, up, Colors.White);
        EmitQuad(st, a10, b10, b00, a00, -up, Colors.White);
        EmitQuad(st, a11, b11, b10, a10, side, Colors.White);
        EmitQuad(st, a00, b00, b01, a01, -side, Colors.White);
    }

    private static void EmitOrientedSlab(SurfaceTool st, NVec2 p0, NVec2 p1, NVec2 perp, float halfW, float topY, float botY, Color col)
    {
        EmitSlopedParapet(st, p0, p1, perp, halfW, botY, botY, topY - botY, col);
    }

    private static void EmitSlopedParapet(SurfaceTool st, NVec2 p0, NVec2 p1, NVec2 perp, float halfW, float y0, float y1, float height, Color col)
    {
        Vector3 t0L = new(p0.X - perp.X * halfW, y0 + height, p0.Y - perp.Y * halfW);
        Vector3 t0R = new(p0.X + perp.X * halfW, y0 + height, p0.Y + perp.Y * halfW);
        Vector3 t1L = new(p1.X - perp.X * halfW, y1 + height, p1.Y - perp.Y * halfW);
        Vector3 t1R = new(p1.X + perp.X * halfW, y1 + height, p1.Y + perp.Y * halfW);

        Vector3 b0L = new(p0.X - perp.X * halfW, y0, p0.Y - perp.Y * halfW);
        Vector3 b0R = new(p0.X + perp.X * halfW, y0, p0.Y + perp.Y * halfW);
        Vector3 b1L = new(p1.X - perp.X * halfW, y1, p1.Y - perp.Y * halfW);
        Vector3 b1R = new(p1.X + perp.X * halfW, y1, p1.Y + perp.Y * halfW);

        Vector3 nTop = (t1L - t0L).Cross(t0R - t0L).Normalized();
        if (nTop.Y < 0f) nTop = -nTop;
        Vector3 nL = new(-perp.X, 0f, -perp.Y);
        Vector3 nR = new(perp.X, 0f, perp.Y);

        EmitQuad(st, t0L, t1L, t1R, t0R, nTop, col);
        EmitQuad(st, t0L, b0L, b1L, t1L, nL, col);
        EmitQuad(st, t1R, b1R, b0R, t0R, nR, col);
        EmitQuad(st, t0R, b0R, b0L, t0L, (t0L - t1L).Normalized(), col);
        EmitQuad(st, t1L, b1L, b1R, t1R, (t1L - t0L).Normalized(), col);
    }

    private static void EmitPillarBox(SurfaceTool st, Vector3 topCenter, float bottomY, float halfSize, Color col)
    {
        float x0 = topCenter.X - halfSize, x1 = topCenter.X + halfSize;
        float z0 = topCenter.Z - halfSize, z1 = topCenter.Z + halfSize;
        float yTop = topCenter.Y;

        Vector3 t00 = new(x0, yTop, z0), t10 = new(x1, yTop, z0), t11 = new(x1, yTop, z1), t01 = new(x0, yTop, z1);
        Vector3 b00 = new(x0, bottomY, z0), b10 = new(x1, bottomY, z0), b11 = new(x1, bottomY, z1), b01 = new(x0, bottomY, z1);

        EmitQuad(st, t11, t10, b10, b11, Vector3.Right, col);
        EmitQuad(st, t00, t01, b01, b00, Vector3.Left, col);
        EmitQuad(st, t01, t11, b11, b01, Vector3.Back, col);
        EmitQuad(st, t10, t00, b00, b10, Vector3.Forward, col);
    }

    private static void EmitQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color col)
    {
        EmitTri(st, a, b, c, normal, col);
        EmitTri(st, a, c, d, normal, col);
    }

    private static void EmitTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color col)
    {
        st.SetColor(col);
        st.SetNormal(normal);
        st.AddVertex(a);
        st.SetColor(col);
        st.SetNormal(normal);
        st.AddVertex(b);
        st.SetColor(col);
        st.SetNormal(normal);
        st.AddVertex(c);
    }

    private static float Fbm1D(float x)
    {
        return 0.5f * MathF.Sin(x * 1.7f) + 0.3f * MathF.Cos(x * 3.9f) + 0.2f * MathF.Sin(x * 8.3f);
    }

    private static uint HashCoords(int x, int y, int tier)
    {
        uint h = (uint)(x * 73856093 ^ y * 19349663 ^ tier * 83492791);
        h ^= h >> 16;
        h *= 0x85ebca6bu;
        h ^= h >> 13;
        return h;
    }
}
