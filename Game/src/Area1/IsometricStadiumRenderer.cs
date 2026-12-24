using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// 0.1x scale (10 sim units = 1m) 4x2 chunked SDF trabecular terrain, Y=-18m volumetric abyss,
/// foreground corner tendrils, dynamic Crystal Gates &amp; East Seal (BarrierRevision),
/// 3 Bio-Anchor tether arcs, and East Cellular Rift portal for Area 1.
/// Zero heap allocations inside Sync().
/// </summary>
public sealed class IsometricStadiumRenderer
{
    public const float SimToWorldScale = 0.1f;

    private const string IridescentShaderPath = "res://shaders/beauty_corner/iridescent_tissue.gdshader";
    private const string VolumetricsShaderPath = "res://shaders/beauty_corner/cavern_volumetrics.gdshader";
    private const string ForegroundShaderPath = "res://shaders/beauty_corner/foreground_tendril.gdshader";
    private const string CrystalShaderPath = "res://shaders/beauty_corner/crystal_shard.gdshader";
    private const string TetherShaderPath = "res://shaders/beauty_corner/pull_tether.gdshader";
    private const string VortexPlasmaShaderPath = "res://shaders/beauty_corner/vortex_plasma.gdshader";
    private const string MicrobeShaderPath = "res://shaders/beauty_corner/microbe_biolum.gdshader";

    private static readonly StringName ParamVortexPos = new("u_vortex_pos");
    private static readonly StringName ParamTime = new("u_time");
    private static readonly StringName ParamP0 = new("u_p0");
    private static readonly StringName ParamP1 = new("u_p1");
    private static readonly StringName ParamP2 = new("u_p2");
    private static readonly StringName ParamColorOuter = new("u_color_outer");
    private static readonly StringName ParamIntensity = new("u_intensity");
    private static readonly StringName ParamWidth = new("u_width");

    private static readonly Color TetherAmber = new(1.00f, 0.58f, 0.16f, 1.0f);

    private Node3D? _root;
    private Node3D? _fgTendrilRoot;
    private CellularStadiumMap? _map;
    private ShaderMaterial? _tissueMat;
    private ShaderMaterial? _crystalMat;
    private ShaderMaterial? _sealMat;
    private ShaderMaterial? _riftPortalMat;

    private MeshInstance3D? _crystalGatesMesh;
    private MeshInstance3D? _eastSealMesh;
    private Node3D? _riftRoot;
    private MeshInstance3D? _riftPortalDisc;
    private OmniLight3D? _riftLight;
    private OmniLight3D? _vortexLight;

    private readonly MeshInstance3D?[] _anchorTethers = new MeshInstance3D?[3];
    private readonly ShaderMaterial?[] _anchorTetherMats = new ShaderMaterial?[3];
    private readonly List<Vector2[]> _minimapPolylines = new(24);
    private readonly Vector3[][] _bridgeSamples = new Vector3[5][];
    private readonly float[] _bridgeHalfWidths = new float[5];

    private int _lastBarrierRevision = -1;
    private float _elapsed;

    public IReadOnlyList<Vector2[]> MinimapPolylines => _minimapPolylines;

    public void Build(Node3D parent, CellularStadiumMap map)
    {
        long buildStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _auditDumpMs = 0;
        Dispose();
        _map = map;
        _root = new Node3D { Name = "Area1IsometricStadium" };
        parent.AddChild(_root);

        var tissueShader = GD.Load<Shader>(IridescentShaderPath);
        _tissueMat = new ShaderMaterial { Shader = tissueShader };
        _tissueMat.SetShaderParameter("u_is_background", false);
        _tissueMat.SetShaderParameter("u_area1_floor_mask", true);
        _tissueMat.SetShaderParameter("u_irid_strength", 0.88f);
        _tissueMat.SetShaderParameter("u_sss_strength", 0.95f);
        _tissueMat.SetShaderParameter("u_ao_power", 2.15f);
        _tissueMat.SetShaderParameter("u_base_darkness", 1.95f);
        _tissueMat.SetShaderParameter("u_pore_scale", 0.82f);
        _tissueMat.SetShaderParameter(ParamVortexPos, new Vector3(map.PlayerSpawn.X * SimToWorldScale, 0f, map.PlayerSpawn.Y * SimToWorldScale));

        _crystalMat = new ShaderMaterial { Shader = GD.Load<Shader>(CrystalShaderPath) };
        _crystalMat.SetShaderParameter("u_area1_facets", true);
        _crystalMat.SetShaderParameter("u_glow_strength", 0.95f);
        _crystalMat.SetShaderParameter("u_cyan_tint", new Color(0.08f, 0.58f, 1.00f));
        _crystalMat.SetShaderParameter("u_violet_tint", new Color(0.58f, 0.20f, 1.00f));
        _crystalMat.SetShaderParameter("u_core_white", new Color(0.83f, 0.94f, 1.00f));

        _sealMat = new ShaderMaterial { Shader = GD.Load<Shader>(MicrobeShaderPath) };
        _sealMat.SetShaderParameter("u_color_primary", new Color(0.38f, 0.13f, 0.19f, 1.0f));
        _sealMat.SetShaderParameter("u_color_secondary", new Color(0.47f, 0.24f, 0.11f, 1.0f));
        _sealMat.SetShaderParameter("u_color_rim", new Color(0.50f, 0.27f, 0.15f, 1.0f));
        // The large orange obstruction in the midfield capture is the solid East seal,
        // not a camera-attached tendril. Keep its collision-aligned outline, lower emission.
        _sealMat.SetShaderParameter("u_emission_strength", 0.30f);
        _sealMat.SetShaderParameter("u_rim_intensity", 0.90f);

        PrecomputeBridgeSamples(map);
        BuildChunkedTerrain(map);
        BuildAbyssVolumetrics(map);
        BuildPitMist(map);
        BuildDynamicBarrierNodes();
        BuildBioAnchorTethers(map);
        BuildEastRiftPortal(map);
        BuildLocalLights(map);
        BuildMinimapPolylines(map);
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--area1-terrain-audit") >= 0 || Array.IndexOf(OS.GetCmdlineUserArgs(), "--area1-terrain-timing") >= 0)
            GD.Print($"[D07 TerrainAudit] rendererMs={System.Diagnostics.Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds - _auditDumpMs:F1} (excluding mesh dump)");
    }

    public void AttachForegroundToCamera(Camera3D? cam)
    {
        if (_fgTendrilRoot != null && GodotObject.IsInstanceValid(_fgTendrilRoot))
        {
            _fgTendrilRoot.GetParent()?.RemoveChild(_fgTendrilRoot);
            _fgTendrilRoot.QueueFree();
            _fgTendrilRoot = null;
        }
        if (cam == null || !GodotObject.IsInstanceValid(cam)) return;

        var fgShader = GD.Load<Shader>(ForegroundShaderPath);
        var fgMat = new ShaderMaterial { Shader = fgShader };
        fgMat.SetShaderParameter("u_tint", new Color(0.035f, 0.025f, 0.075f));
        fgMat.SetShaderParameter("u_rim_tint", new Color(0.18f, 0.42f, 0.68f));
        fgMat.SetShaderParameter("u_backlight_tint", new Color(0.88f, 0.42f, 0.16f));
        fgMat.SetShaderParameter("u_backlight_strength", 0.36f);

        var acc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        // Top-left corner overhang (strictly tucked into extreme viewport corner)
        OrganicCavernBuilder.AppendSweptTube(acc, new[]
        {
            new Vector3(-6.2f, 3.6f, -6.5f),
            new Vector3(-5.1f, 3.15f, -6.4f),
            new Vector3(-4.1f, 3.45f, -6.3f)
        }, 10, 8, 0.28f, 0.22f, 0.25f, 0.0f, true, seed: 2101);
        // Bottom-left corner overhang
        OrganicCavernBuilder.AppendSweptTube(acc, new[]
        {
            new Vector3(-6.2f, -3.4f, -6.5f),
            new Vector3(-5.2f, -2.95f, -6.4f),
            new Vector3(-4.2f, -3.45f, -6.3f)
        }, 10, 8, 0.28f, 0.22f, 0.25f, 0.0f, true, seed: 2102);
        // Top-right corner overhang
        OrganicCavernBuilder.AppendSweptTube(acc, new[]
        {
            new Vector3(4.2f, 3.45f, -6.3f),
            new Vector3(5.2f, 3.05f, -6.4f),
            new Vector3(6.2f, 2.65f, -6.5f)
        }, 10, 8, 0.26f, 0.20f, 0.25f, 0.0f, true, seed: 2103);
        // Bottom-right corner overhang
        OrganicCavernBuilder.AppendSweptTube(acc, new[]
        {
            new Vector3(4.3f, -3.45f, -6.3f),
            new Vector3(5.3f, -2.95f, -6.4f),
            new Vector3(6.2f, -2.45f, -6.5f)
        }, 10, 8, 0.28f, 0.22f, 0.25f, 0.0f, true, seed: 2104);

        _fgTendrilRoot = new Node3D { Name = "Area1ForegroundTendrils" };
        var mi = new MeshInstance3D
        {
            Name = "CornerTendrils",
            Mesh = acc.BuildMesh(),
            MaterialOverride = fgMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fgTendrilRoot.AddChild(mi);
        cam.AddChild(_fgTendrilRoot);
    }

    public void Sync(GravityWorld world, Area1Stage stage, Vector3 vortexWorldPos, float dt)
    {
        if (_root == null || _map == null) return;
        _elapsed += dt;

        if (_tissueMat != null)
        {
            _tissueMat.SetShaderParameter(ParamVortexPos, vortexWorldPos);
            _tissueMat.SetShaderParameter(ParamTime, _elapsed);
        }
        if (_vortexLight != null)
        {
            _vortexLight.Position = vortexWorldPos + new Vector3(0f, 2.6f, 0f);
        }

        var topo = world.Topology;
        if (topo != null)
        {
            topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
            if (_lastBarrierRevision != topo.BarrierRevision)
            {
                _lastBarrierRevision = topo.BarrierRevision;
                RebuildDynamicBarriers(world);
            }
        }

        bool sealBroken = (uint)_map.EastSealWallIndex < (uint)world.WallCount && world.Walls[_map.EastSealWallIndex].Broken != 0;
        for (int a = 0; a < _anchorTethers.Length && a < _map.AnchorEntityIds.Length; a++)
        {
            var mesh = _anchorTethers[a];
            if (mesh == null) continue;
            bool alive = !sealBroken && IsEntityAlive(world, _map.AnchorEntityIds[a]);
            mesh.Visible = alive;
            if (alive && _anchorTetherMats[a] != null)
            {
                float pulse = 0.78f + 0.22f * MathF.Sin(_elapsed * 3.6f + a * 1.4f);
                _anchorTetherMats[a]!.SetShaderParameter(ParamIntensity, pulse);
            }
        }

        if (_riftRoot != null && _riftPortalDisc != null && _riftPortalMat != null && _riftLight != null)
        {
            bool open = stage >= Area1Stage.RiftOpen;
            float targetScale = open ? 1.0f + 0.08f * MathF.Sin(_elapsed * 3.2f) : 0.42f;
            _riftPortalDisc.Scale = Vector3.One * targetScale;
            _riftPortalMat.SetShaderParameter(ParamIntensity, open ? 2.15f : 0.45f);
            _riftLight.LightEnergy = open ? 3.8f + 0.8f * MathF.Sin(_elapsed * 4.0f) : 0.9f;
            _riftLight.LightColor = open ? new Color(0.28f, 0.95f, 1.00f) : new Color(0.25f, 0.45f, 0.72f);
        }
    }

    public void Dispose()
    {
        if (_fgTendrilRoot != null && GodotObject.IsInstanceValid(_fgTendrilRoot))
        {
            _fgTendrilRoot.GetParent()?.RemoveChild(_fgTendrilRoot);
            _fgTendrilRoot.QueueFree();
        }
        _fgTendrilRoot = null;

        if (_root != null && GodotObject.IsInstanceValid(_root))
        {
            _root.GetParent()?.RemoveChild(_root);
            _root.QueueFree();
        }
        _root = null;
        _crystalGatesMesh = null;
        _eastSealMesh = null;
        _riftRoot = null;
        _riftPortalDisc = null;
        _riftLight = null;
        _vortexLight = null;
        Array.Clear(_anchorTethers, 0, _anchorTethers.Length);
        Array.Clear(_anchorTetherMats, 0, _anchorTetherMats.Length);
        _minimapPolylines.Clear();
        _lastBarrierRevision = -1;
        _map = null;
    }

    private void PrecomputeBridgeSamples(CellularStadiumMap map)
    {
        for (int b = 0; b < map.BridgeSplines.Length && b < _bridgeSamples.Length; b++)
        {
            var sp = map.BridgeSplines[b];
            _bridgeHalfWidths[b] = sp.HalfWidth * SimToWorldScale;
            var arr = new Vector3[14];
            for (int i = 0; i < arr.Length; i++)
            {
                float t = i / (float)(arr.Length - 1);
                float omt = 1f - t;
                NumVec2 p2 = omt * omt * sp.Start + 2f * omt * t * sp.Control + t * t * sp.End;
                float archY = 0.6f * 4f * t * (1f - t);
                arr[i] = new Vector3(p2.X * SimToWorldScale, archY, p2.Y * SimToWorldScale);
            }
            _bridgeSamples[b] = arr;
            Rect2 bounds = new(new Vector2(arr[0].X, arr[0].Z), Vector2.Zero);
            for (int i = 1; i < arr.Length; i++) bounds = bounds.Expand(new Vector2(arr[i].X, arr[i].Z));
            _bridgeBounds[b] = bounds.Grow(_bridgeHalfWidths[b] * 1.08f);
        }
    }

    private const int TerrainNx = 217, TerrainNz = 123;
    private const float TerrainMinX = -64f, TerrainMaxX = 64f, TerrainMinZ = -36f, TerrainMaxZ = 36f;
    private readonly Rect2[] _bridgeBounds = new Rect2[5];

    private static bool IsPit(ElevationGrid elev, int x, int z)
    {
        var flags = elev.FlagsField[z * ElevationGrid.Dim + x];
        return (flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0;
    }

    private static float[] BuildPitDistanceField(ElevationGrid elev)
    {
        const int dim = ElevationGrid.Dim;
        const float extent = ElevationGrid.Extent * SimToWorldScale;
        const float cell = ElevationGrid.CellSize * SimToWorldScale;
        var edges = new List<(Vector2 A, Vector2 B)>();
        for (int z = 1; z < dim - 1; z++)
            for (int x = 1; x < dim - 1; x++)
            {
                if (!IsPit(elev, x, z)) continue;
                float px = -extent + x * cell, pz = -extent + z * cell;
                if (!IsPit(elev, x - 1, z)) edges.Add((new(px, pz), new(px, pz + cell)));
                if (!IsPit(elev, x + 1, z)) edges.Add((new(px + cell, pz), new(px + cell, pz + cell)));
                if (!IsPit(elev, x, z - 1)) edges.Add((new(px, pz), new(px + cell, pz)));
                if (!IsPit(elev, x, z + 1)) edges.Add((new(px, pz + cell), new(px + cell, pz + cell)));
            }
        // Endpoints where orthogonal grid boundaries meet. Taper the ripple
        // near these corners to preserve tight traversability alignment.
        var endpointDirections = new Dictionary<Vector2, byte>();
        foreach (var edge in edges)
        {
            byte axis = edge.A.X == edge.B.X ? (byte)1 : (byte)2;
            endpointDirections.TryGetValue(edge.A, out byte a);
            endpointDirections.TryGetValue(edge.B, out byte b);
            endpointDirections[edge.A] = (byte)(a | axis);
            endpointDirections[edge.B] = (byte)(b | axis);
        }
        var corners = new List<Vector2>();
        foreach (var endpoint in endpointDirections)
            if (endpoint.Value == 3) corners.Add(endpoint.Key);
        var rawField = new float[TerrainNx * TerrainNz];
        var cornerWeights = new float[rawField.Length];
        float stepX = (TerrainMaxX - TerrainMinX) / (TerrainNx - 1);
        float stepZ = (TerrainMaxZ - TerrainMinZ) / (TerrainNz - 1);
        for (int z = 0; z < TerrainNz; z++)
        {
            float pz = TerrainMinZ + z * stepZ;
            for (int x = 0; x < TerrainNx; x++)
            {
                float px = TerrainMinX + x * stepX;
                float d2 = 64f;
                foreach (var edge in edges)
                {
                    float ex = px - Math.Clamp(px, edge.A.X, edge.B.X);
                    float ez = pz - Math.Clamp(pz, edge.A.Y, edge.B.Y);
                    d2 = MathF.Min(d2, ex * ex + ez * ez);
                }
                int cx = elev.CellCoord(px / SimToWorldScale);
                int cz = elev.CellCoord(pz / SimToWorldScale);
                float distance = MathF.Sqrt(d2) * (IsPit(elev, cx, cz) ? -1f : 1f);
                // Blend only near changes in edge direction. The signed field is
                // exactly linear along straight runs, so it keeps their footprint.
                float cornerD2 = 4f;
                if (d2 < 4f)
                    foreach (Vector2 corner in corners)
                        cornerD2 = MathF.Min(cornerD2, (new Vector2(px, pz) - corner).LengthSquared());
                int i = z * TerrainNx + x;
                rawField[i] = distance;
                cornerWeights[i] = 1f - Mathf.SmoothStep(.85f, 1.85f, MathF.Sqrt(cornerD2));
            }
        }
        // Small binomial kernel rounds orthogonal grid steps before the subtle
        // organic ripple. No kernel crosses far from a corner; bound the SDF
        // displacement there so the visible traversal edge stays near the grid.
        var field = new float[rawField.Length];
        ReadOnlySpan<int> weights = stackalloc int[] { 1, 4, 6, 4, 1 };
        for (int z = 0; z < TerrainNz; z++)
            for (int x = 0; x < TerrainNx; x++)
            {
                int i = z * TerrainNx + x;
                float distance = rawField[i], blend = cornerWeights[i];
                float smoothed = distance;
                if (blend > 0f)
                {
                    float total = 0f;
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                            total += weights[dz + 2] * weights[dx + 2] *
                                rawField[Math.Clamp(z + dz, 0, TerrainNz - 1) * TerrainNx + Math.Clamp(x + dx, 0, TerrainNx - 1)];
                    smoothed += Math.Clamp(total / 256f - distance, -.65f, .65f) * blend;
                }
                float px = TerrainMinX + x * stepX, pz = TerrainMinZ + z * stepZ;
                float ripple = .19f * MathF.Sin(px * 2.4f + pz * 1.9f) + .065f * MathF.Sin(pz * 3.4f - px * 2.7f);
                float stepRipple = .10f * MathF.Sin(px * 1.8f + pz * 1.35f) + .04f * MathF.Sin(pz * 2.3f - px * 1.9f);
                field[i] = smoothed + Mathf.Lerp(ripple, stepRipple * .35f, Mathf.SmoothStep(0f, .75f, blend));
            }
        return field;
    }

    private static float SamplePitDistance(float[] field, Vector3 p)
    {
        int x = Mathf.RoundToInt((p.X - TerrainMinX) * (TerrainNx - 1) / (TerrainMaxX - TerrainMinX));
        int z = Mathf.RoundToInt((p.Z - TerrainMinZ) * (TerrainNz - 1) / (TerrainMaxZ - TerrainMinZ));
        return field[Math.Clamp(z, 0, TerrainNz - 1) * TerrainNx + Math.Clamp(x, 0, TerrainNx - 1)];
    }

    private void BuildChunkedTerrain(CellularStadiumMap map)
    {
        long auditStart = System.Diagnostics.Stopwatch.GetTimestamp();
        const int cols = 4;
        const int rows = 2;
        const float minX = TerrainMinX, maxX = TerrainMaxX;
        const float minZ = TerrainMinZ, maxZ = TerrainMaxZ;
        const float minY = -6.0f, maxY = 4.0f;

        float colW = (maxX - minX) / cols;
        float rowD = (maxZ - minZ) / rows;

        var elev = map.Topology.Elevation;
        var walls = map.Topology.Walls;
        int wallCount = map.Topology.WallCount;
        var pitField = BuildPitDistanceField(elev);

        // Build one unified SurfaceNets mesh across the full stadium so Taubin smoothing,
        // curvature ridge weights, and shared-edge normals are 100% continuous across 4x2 chunks.
        ArrayMesh fullMesh = OrganicCavernBuilder.BuildSurfaceNetsMesh(
            new Vector3(minX, minY, minZ),
            new Vector3(maxX, maxY, maxZ),
            nx: TerrainNx, ny: 12, nz: TerrainNz,
            p => EvalStadiumSdf(p, map, elev, walls, wallCount, SamplePitDistance(pitField, p)),
            (p, n, curv) => EvalStadiumVertexColor(p, n, curv, map, elev),
            smoothIterations: 1);

        if (fullMesh.GetSurfaceCount() == 0) return;

        var arrays = fullMesh.SurfaceGetArrays(0);
        var verts = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        var normals = (Vector3[])arrays[(int)Mesh.ArrayType.Normal];
        var colors = (Color[])arrays[(int)Mesh.ArrayType.Color];
        var uvs = (Vector2[])arrays[(int)Mesh.ArrayType.TexUV];
        var indices = (int[])arrays[(int)Mesh.ArrayType.Index];
        if (Array.IndexOf(OS.GetCmdlineUserArgs(), "--area1-terrain-audit") >= 0)
            DumpTerrainAudit(elev, verts, indices, System.Diagnostics.Stopwatch.GetElapsedTime(auditStart).TotalMilliseconds);

        var chunkTris = new List<int>[cols * rows];
        for (int i = 0; i < chunkTris.Length; i++)
        {
            chunkTris[i] = new List<int>(indices.Length / 6);
        }

        for (int i = 0; i < indices.Length; i += 3)
        {
            int ia = indices[i];
            int ib = indices[i + 1];
            int ic = indices[i + 2];
            float cxPos = (verts[ia].X + verts[ib].X + verts[ic].X) * (1f / 3f);
            float czPos = (verts[ia].Z + verts[ib].Z + verts[ic].Z) * (1f / 3f);
            int cx = Math.Clamp((int)((cxPos - minX) / colW), 0, cols - 1);
            int rz = Math.Clamp((int)((czPos - minZ) / rowD), 0, rows - 1);
            var bucket = chunkTris[rz * cols + cx];
            bucket.Add(ia);
            bucket.Add(ib);
            bucket.Add(ic);
        }

        var remap = new int[verts.Length];
        var cVerts = new List<Vector3>(verts.Length / 4);
        var cNormals = new List<Vector3>(verts.Length / 4);
        var cColors = new List<Color>(verts.Length / 4);
        var cUvs = new List<Vector2>(verts.Length / 4);
        var cIndices = new List<int>(indices.Length / 4);

        for (int rz = 0; rz < rows; rz++)
        {
            for (int cx = 0; cx < cols; cx++)
            {
                var tris = chunkTris[rz * cols + cx];
                if (tris.Count == 0) continue;

                Array.Fill(remap, -1);
                cVerts.Clear();
                cNormals.Clear();
                cColors.Clear();
                cUvs.Clear();
                cIndices.Clear();

                for (int i = 0; i < tris.Count; i++)
                {
                    int srcIdx = tris[i];
                    int dstIdx = remap[srcIdx];
                    if (dstIdx < 0)
                    {
                        dstIdx = cVerts.Count;
                        remap[srcIdx] = dstIdx;
                        cVerts.Add(verts[srcIdx]);
                        cNormals.Add(normals[srcIdx]);
                        cColors.Add(colors[srcIdx]);
                        cUvs.Add(uvs[srcIdx]);
                    }
                    cIndices.Add(dstIdx);
                }

                var cArrays = new Godot.Collections.Array();
                cArrays.Resize((int)Mesh.ArrayType.Max);
                cArrays[(int)Mesh.ArrayType.Vertex] = cVerts.ToArray();
                cArrays[(int)Mesh.ArrayType.Normal] = cNormals.ToArray();
                cArrays[(int)Mesh.ArrayType.Color] = cColors.ToArray();
                cArrays[(int)Mesh.ArrayType.TexUV] = cUvs.ToArray();
                cArrays[(int)Mesh.ArrayType.Index] = cIndices.ToArray();

                var chunkMesh = new ArrayMesh();
                chunkMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, cArrays);

                var mi = new MeshInstance3D
                {
                    Name = $"StadiumChunk_{cx}_{rz}",
                    Mesh = chunkMesh,
                    MaterialOverride = _tissueMat,
                };
                _root!.AddChild(mi);
            }
        }
    }

    // Explicit diagnostics only: actual generated triangle mesh plus the exact
    // simulation flag grid. No per-frame work or simulation modifications.
    private double _auditDumpMs;
    private void DumpTerrainAudit(ElevationGrid elev, Vector3[] vertices, int[] indices, double meshMs)
    {
        long dumpStart = System.Diagnostics.Stopwatch.GetTimestamp();
        string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".agents", "artifacts", "area1_captures"));
        System.IO.Directory.CreateDirectory(root);
        using var writer = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(root, "area1_terrain_audit.bin")));
        writer.Write(ElevationGrid.Dim);
        writer.Write(ElevationGrid.Extent * SimToWorldScale);
        writer.Write(ElevationGrid.CellSize * SimToWorldScale);
        writer.Write(meshMs);
        writer.Write(vertices.Length);
        writer.Write(indices.Length);
        for (int i = 0; i < elev.FlagsField.Length; i++)
            writer.Write((byte)(((elev.FlagsField[i] & CellWalkFlags.ChasmVoid) != 0 && (elev.FlagsField[i] & CellWalkFlags.Bridge) == 0) ? 1 : 0));
        foreach (Vector3 v in vertices) { writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z); }
        foreach (int i in indices) writer.Write(i);
        writer.Flush();
        _auditDumpMs = System.Diagnostics.Stopwatch.GetElapsedTime(dumpStart).TotalMilliseconds;
        GD.Print($"[D07 TerrainAudit] meshMs={meshMs:F1} vertices={vertices.Length} indices={indices.Length}");
    }

    private float EvalStadiumSdf(
        Vector3 p,
        CellularStadiumMap map,
        ElevationGrid elev,
        TerrainWallSegment[] walls,
        int wallCount,
        float pitDistance)
    {
        float sx = p.X / SimToWorldScale;
        float sz = p.Z / SimToWorldScale;
        NumVec2 simPos = new(sx, sz);

        // Outer organic canyon boundary walls outside [-60m, +60m] x [-32m, +32m]
        float halfWm = map.HalfExtents.X * SimToWorldScale;
        float halfHm = map.HalfExtents.Y * SimToWorldScale;
        float edgeX = MathF.Abs(p.X) - halfWm;
        float edgeZ = MathF.Abs(p.Z) - halfHm;
        float outDist = MathF.Max(edgeX, edgeZ);

        ElevationBand band = elev.GetBand(simPos, out CellWalkFlags flags);
        float deckY = elev.SampleHeight(simPos) * SimToWorldScale;
        // The abyss base is continuous beneath the terrain; masking it with the
        // complementary pit distance creates an internal zero seam.
        float abyssFloor = p.Y + 4.8f;

        float undulate = 0.14f * MathF.Sin(p.X * 0.35f) * MathF.Cos(p.Z * 0.42f);
        float sdf;

        if (outDist > 0f)
        {
            // Smooth raised porous perimeter ridge framing the stadium bowl
            float wallTop = 2.4f + 0.55f * MathF.Sin(p.X * 0.28f + p.Z * 0.34f);
            float ridgeSlope = Math.Clamp(outDist * 0.65f, 0f, 2.2f);
            float slab = MathF.Max(p.Y - (wallTop - 1.4f + ridgeSlope), -5.2f - p.Y);
            sdf = slab;
        }
        else
        {
            float top = deckY + undulate;
            float bot = deckY - 2.6f - MathF.Abs(undulate);
            // Banks are solid down to the abyss floor. Only real bridge cells
            // retain their underside, allowing water to show beneath the span.
            bool bridge = (flags & CellWalkFlags.Bridge) != 0;
            float deck = bridge ? MathF.Max(p.Y - top, bot - p.Y) : p.Y - top;
            sdf = MathF.Min(MathF.Max(deck, -pitDistance), abyssFloor);
        }

        // Smooth-union the 5 trabecular bridge arches over the chasms
        for (int b = 0; b < _bridgeSamples.Length; b++)
        {
            var samples = _bridgeSamples[b];
            if (samples == null) continue;
            // Conservative lower bound: beyond the padded bounds this
            // smooth union cannot alter the sampled field.
            if (!_bridgeBounds[b].Grow(MathF.Max(0f, sdf) + .65f).HasPoint(new Vector2(p.X, p.Z))) continue;
            float dLine = OrganicCavernBuilder.DistToPolyline(new Vector3(p.X, p.Y + 0.65f, p.Z), samples, out float bt);
            float r = _bridgeHalfWidths[b] * (0.92f + 0.16f * MathF.Cos((bt - 0.5f) * MathF.PI));
            float bridgeSdf = MathF.Max(dLine - r, MathF.Abs(p.Y - 0.15f) - 1.15f);
            sdf = OrganicCavernBuilder.SmoothMin(sdf, bridgeSdf, 0.65f);
        }

        // Static SolidBasalt rib walls (excluding EastSealWallIndex which is dynamic)
        for (int w = 0; w < wallCount; w++)
        {
            if (w == map.EastSealWallIndex) continue;
            ref readonly var wall = ref walls[w];
            if (wall.Kind != WallKind.SolidBasalt || wall.Broken != 0) continue;
            float dSeg = DistToSegment2D(p.X, p.Z,
                wall.Start.X * SimToWorldScale, wall.Start.Y * SimToWorldScale,
                wall.End.X * SimToWorldScale, wall.End.Y * SimToWorldScale);
            float rW = MathF.Max(wall.Thickness * SimToWorldScale * 0.55f, 0.7f);
            float hW = wall.Height3D * SimToWorldScale;
            float wallSdf = MathF.Max(dSeg - rW, p.Y - hW);
            sdf = OrganicCavernBuilder.SmoothMin(sdf, wallSdf, 0.55f);
        }

        // Subtle organic porosity on cliff walls and ribs (never breaks walkable deck flatness)
        if (p.Y < -0.55f || p.Y > 0.65f)
        {
            float g = MathF.Sin(p.X * 1.55f) * MathF.Cos(p.Y * 1.55f) + MathF.Sin(p.Z * 1.55f) * MathF.Cos(p.X * 1.55f);
            sdf += (MathF.Abs(g) - 0.55f) * 0.18f;
        }

        // Clip decorative unions at the actual blocked pit footprint.
        if (outDist <= 0f) sdf = MathF.Min(MathF.Max(sdf, -pitDistance), abyssFloor);
        return sdf;
    }

    private static Color EvalStadiumVertexColor(Vector3 p, Vector3 n, float curv, CellularStadiumMap map, ElevationGrid elev)
    {
        float up = Math.Clamp(n.Y * 0.5f + 0.5f, 0f, 1f);
        float ao = Math.Clamp(0.22f + 0.74f * up - Math.Clamp(-p.Y * 0.10f, 0f, 0.42f), 0.08f, 1.0f);
        float ridge = Math.Clamp(0.32f + curv * 2.15f + (1f - up) * 0.35f, 0f, 1f);
        float thinness = Math.Clamp(MathF.Abs(p.X) > 26f || p.Y > 0.45f ? 0.78f : 0.35f, 0f, 1f);
        // Area 1's shader variant reads alpha as a presentation-only floor mask.
        // Use the same elevation and walk flags as the terrain SDF; steep faces,
        // chasm/outer edges and raised walls retain the rich tissue response.
        var simPos = new NumVec2(p.X / SimToWorldScale, p.Z / SimToWorldScale);
        elev.GetBand(simPos, out CellWalkFlags flags);
        bool bridge = (flags & CellWalkFlags.Bridge) != 0;
        bool walkable = (flags & CellWalkFlags.Walkable) != 0 &&
            ((flags & CellWalkFlags.ChasmVoid) == 0 || bridge);
        float edgeDistance = MathF.Min(map.HalfExtents.X * SimToWorldScale - MathF.Abs(p.X),
            map.HalfExtents.Y * SimToWorldScale - MathF.Abs(p.Z));
        float deckY = elev.SampleHeight(simPos) * SimToWorldScale;
        float undulate = 0.14f * MathF.Sin(p.X * 0.35f) * MathF.Cos(p.Z * 0.42f);
        float heightMask = 1f - Math.Clamp((MathF.Abs(p.Y - deckY - undulate) - 0.42f)
            / (bridge ? 1.35f : 0.72f), 0f, 1f);
        float normalMask = Math.Clamp((n.Y - 0.58f) / 0.32f, 0f, 1f);
        float edgeMask = Math.Clamp((edgeDistance - 0.45f) / 1.25f, 0f, 1f);
        float cliffMask = (flags & CellWalkFlags.CliffEdge) != 0 ? 0.58f : 1f;
        float floorMask = walkable ? heightMask * normalMask * edgeMask * cliffMask : 0f;
        return new Color(ao, ridge, thinness, floorMask);
    }

    private void BuildAbyssVolumetrics(CellularStadiumMap map)
    {
        var volShader = GD.Load<Shader>(VolumetricsShaderPath);

        // Deep unshaded abyssal backdrop beneath Y=-18m
        var floorMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.015f, 0.045f, 0.095f, 1.0f),
        };
        var floor = new MeshInstance3D
        {
            Name = "AbyssFloor",
            Mesh = new PlaneMesh { Size = new Vector2(320f, 260f) },
            MaterialOverride = floorMat,
            Position = new Vector3(0f, -23.0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _root!.AddChild(floor);

        // Y=-18m drifting volumetric mist plane
        var mistMat = new ShaderMaterial { Shader = volShader, RenderPriority = -1 };
        mistMat.SetShaderParameter("is_god_ray", false);
        mistMat.SetShaderParameter("mist_color_deep", new Color(0.04f, 0.18f, 0.32f));
        mistMat.SetShaderParameter("mist_color_glow", new Color(0.16f, 0.62f, 0.76f));
        mistMat.SetShaderParameter("density", 0.84f);
        // Keep the mist texture frequency despite expanding the backdrop.
        mistMat.SetShaderParameter("mist_uv_scale", new Vector2(320f / 150f, 260f / 95f));
        var mistPlane = new MeshInstance3D
        {
            Name = "AbyssMistPlane",
            Mesh = new PlaneMesh { Size = new Vector2(320f, 260f) },
            MaterialOverride = mistMat,
            Position = new Vector3(0f, -18.0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _root.AddChild(mistPlane);

        // Volumetric god-rays rising from the 3 Abyssal Chasms
        Vector3[] rayPositions =
        {
            new(-11.0f, -9.5f, -11.0f),
            new(-9.0f, -9.5f, 11.0f),
            new(11.5f, -9.5f, 0.0f),
        };
        for (int i = 0; i < rayPositions.Length; i++)
        {
            var rayMat = new ShaderMaterial { Shader = volShader };
            rayMat.SetShaderParameter("is_god_ray", true);
            rayMat.SetShaderParameter("ray_color", new Color(0.38f, 0.92f, 1.00f));
            rayMat.SetShaderParameter("density", 0.38f);
            rayMat.SetShaderParameter("time_offset", i * 2.1f);
            var ray = new MeshInstance3D
            {
                Name = $"ChasmGodRay_{i}",
                Mesh = new PlaneMesh { Size = new Vector2(18f, 20f) },
                MaterialOverride = rayMat,
                Position = rayPositions[i],
                RotationDegrees = new Vector3(58f, -18f + i * 16f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _root.AddChild(ray);
        }
    }

    // The visible SDF chasm surface sits near Y=-4.8, well above the old -18m
    // backdrop. Add two local, depth-tested translucent layers within each pit.
    // All instance transforms are built once; drift comes entirely from shader TIME.
    private void BuildPitMist(CellularStadiumMap map)
    {
        var topo = map.Topology;
        int pitCount = 0;
        for (int i = 0; i < topo.PlateauCount; i++)
            if (topo.Plateaus[i].Band == ElevationBand.Chasm) pitCount++;
        if (pitCount == 0) return;

        var shader = GD.Load<Shader>(VolumetricsShaderPath);
        var plane = new PlaneMesh { Size = Vector2.One };
        for (int layer = 0; layer < 2; layer++)
        {
            var mat = new ShaderMaterial { Shader = shader, RenderPriority = layer - 1 };
            mat.SetShaderParameter("u_area1_pit_layer", layer + 1);
            var mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = plane,
                InstanceCount = pitCount,
            };
            int index = 0;
            for (int i = 0; i < topo.PlateauCount; i++)
            {
                ref readonly var pit = ref topo.Plateaus[i];
                if (pit.Band != ElevationBand.Chasm) continue;
                // The edge fade begins inside the rounded pit; depth testing against
                // existing bridges and cliffs also prevents fog washing over the deck.
                float width = pit.HalfExtents.X * SimToWorldScale * 2f;
                float depth = pit.HalfExtents.Y * SimToWorldScale * 2f;
                var scale = new Basis(new Vector3(width, 0f, 0f), Vector3.Up, new Vector3(0f, 0f, depth));
                var basis = new Basis(Vector3.Up, -pit.RotationRad) * scale;
                mesh.SetInstanceTransform(index++, new Transform3D(basis,
                    new Vector3(pit.Center.X * SimToWorldScale, layer == 0 ? -4.25f : -3.55f, pit.Center.Y * SimToWorldScale)));
            }
            _root!.AddChild(new MultiMeshInstance3D
            {
                Name = $"Area1PitMistLayer{layer}",
                Multimesh = mesh,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        // Two softly feathered vertical light shafts per chasm: spectral depth
        // rather than a bright horizontal sheet. Keep their tops below deck level.
        var shaftMat = new ShaderMaterial { Shader = shader, RenderPriority = 1 };
        shaftMat.SetShaderParameter("u_area1_pit_layer", 3);
        var shafts = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = plane,
            InstanceCount = pitCount * 2,
        };
        int shaftIndex = 0;
        for (int i = 0; i < topo.PlateauCount; i++)
        {
            ref readonly var pit = ref topo.Plateaus[i];
            if (pit.Band != ElevationBand.Chasm) continue;
            float width = pit.HalfExtents.X * SimToWorldScale * 2f;
            var yaw = new Basis(Vector3.Up, -pit.RotationRad + 0.55f);
            for (int side = 0; side < 2; side++)
            {
                float w = MathF.Min(width * 0.28f, side == 0 ? 4.0f : 2.8f);
                float h = side == 0 ? 4.0f : 3.1f;
                var scale = new Basis(new Vector3(w, 0f, 0f), Vector3.Up, new Vector3(0f, 0f, h));
                var basis = yaw * new Basis(Vector3.Right, -MathF.PI * 0.5f) * scale;
                Vector3 center = new(pit.Center.X * SimToWorldScale, -4.75f + h * 0.5f, pit.Center.Y * SimToWorldScale);
                center += yaw.X * (width * (side == 0 ? -0.12f : 0.16f));
                shafts.SetInstanceTransform(shaftIndex++, new Transform3D(basis, center));
            }
        }
        _root!.AddChild(new MultiMeshInstance3D
        {
            Name = "Area1PitLightShafts",
            Multimesh = shafts,
            MaterialOverride = shaftMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void BuildDynamicBarrierNodes()
    {
        _crystalGatesMesh = new MeshInstance3D
        {
            Name = "DynamicCrystalGates",
            MaterialOverride = _crystalMat,
        };
        _root!.AddChild(_crystalGatesMesh);

        _eastSealMesh = new MeshInstance3D
        {
            Name = "DynamicEastContainmentSeal",
            MaterialOverride = _sealMat,
        };
        _root.AddChild(_eastSealMesh);
    }

    private void RebuildDynamicBarriers(GravityWorld world)
    {
        if (_map == null) return;

        // 1. Rebuild Destructible Crystal-Membrane Gates
        var gateAcc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        for (int w = 0; w < world.WallCount; w++)
        {
            if (w == _map.EastSealWallIndex) continue;
            ref readonly var wall = ref world.Walls[w];
            if (wall.Broken != 0 || wall.Kind == WallKind.SolidBasalt) continue;
            AppendCrystalClusterWall(gateAcc, wall.Start * SimToWorldScale, wall.End * SimToWorldScale, wall.Height3D * SimToWorldScale, w);
        }
        if (_crystalGatesMesh != null)
        {
            _crystalGatesMesh.Mesh = gateAcc.BuildMesh();
            _crystalGatesMesh.Visible = gateAcc.VertexCount > 0;
        }

        // 2. Rebuild East Containment Seal at X=+280 (+28m)
        if (_eastSealMesh != null)
        {
            if ((uint)_map.EastSealWallIndex < (uint)world.WallCount && world.Walls[_map.EastSealWallIndex].Broken == 0)
            {
                ref readonly var seal = ref world.Walls[_map.EastSealWallIndex];
                var sealAcc = new OrganicCavernBuilder.OrganicMeshAccumulator();
                Vector3 a = new(seal.Start.X * SimToWorldScale, 1.3f, seal.Start.Y * SimToWorldScale);
                Vector3 b = new(seal.End.X * SimToWorldScale, 1.3f, seal.End.Y * SimToWorldScale);
                Vector3 mid1 = a.Lerp(b, 0.33f) + new Vector3(0.4f, 0.3f, 0f);
                Vector3 mid2 = a.Lerp(b, 0.67f) + new Vector3(-0.4f, 0.3f, 0f);
                OrganicCavernBuilder.AppendSweptTube(sealAcc, new[] { a, mid1, mid2, b }, 22, 8, 0.72f, 1.85f, 0.7f, 0.9f, true, seed: 3099);
                _eastSealMesh.Mesh = sealAcc.BuildMesh();
                _eastSealMesh.Visible = true;
            }
            else
            {
                _eastSealMesh.Visible = false;
            }
        }
    }

    private static void AppendCrystalClusterWall(OrganicCavernBuilder.OrganicMeshAccumulator acc, NumVec2 startM, NumVec2 endM, float heightM, int seed)
    {
        NumVec2 delta = endM - startM;
        float len = delta.Length();
        if (len < 0.1f) return;
        NumVec2 dir = delta / len;
        NumVec2 perp = new(-dir.Y, dir.X);

        // Three inequivalent roots retain the gate's full span while replacing
        // the picket-fence silhouette with dense, outward-growing mineral fans.
        for (int group = 0; group < 3; group++)
        {
            float t = group == 0 ? 0.18f : group == 1 ? 0.49f : 0.82f;
            NumVec2 p2 = startM + delta * t;
            Vector3 root = new(p2.X, -0.35f, p2.Y);
            Vector3 along = new(dir.X, 0f, dir.Y);
            Vector3 across = new(perp.X, 0f, perp.Y);
            float h = MathF.Max(1.6f, heightM) * (group == 1 ? 1.08f : group == 0 ? 0.87f : 0.76f);
            AppendCrystalFan(acc, root, Vector3.Up, along, across, h,
                MathF.Min(1.15f, len * 0.15f), seed * 3 + group);
        }
    }

    // Seven overlapping hexagonal shards with mixed length, tilt and thickness.
    // Build-time only, no managed work during render ticks.
    private static void AppendCrystalFan(OrganicCavernBuilder.OrganicMeshAccumulator acc,
        Vector3 root, Vector3 axis, Vector3 fanU, Vector3 fanV, float height, float spread, int seed)
    {
        for (int i = 0; i < 7; i++)
        {
            float angle = i * 2.399963f + seed * 0.71f;
            Vector3 radial = fanU * MathF.Cos(angle) + fanV * MathF.Sin(angle);
            float fraction = i == 0 ? 1f : 0.35f + 0.53f * (0.5f + 0.5f * MathF.Sin(seed * 1.13f + i * 2.17f));
            float lean = i == 0 ? 0.07f : 0.42f + 0.51f * (0.5f + 0.5f * MathF.Cos(i * 1.47f + seed));
            Vector3 baseP = root + radial * spread * (i == 0 ? 0f : 0.13f + 0.10f * fraction);
            Vector3 tipP = baseP + axis * (height * fraction) + radial * (spread * lean);
            float radius = 0.18f + 0.27f * fraction;
            float palette = ((i + seed) & 1) == 0 ? 0.08f : 0.88f;
            AppendCrystalPrism(acc, baseP, tipP, radius, palette);
        }
    }

    private static void AppendCrystalPrism(OrganicCavernBuilder.OrganicMeshAccumulator acc, Vector3 baseP, Vector3 tipP, float radius, float palette)
    {
        Vector3 axis = tipP - baseP;
        float len = axis.Length();
        if (len < 0.05f) return;
        Vector3 dir = axis / len;
        Vector3 refA = MathF.Abs(dir.Y) > 0.9f ? Vector3.Right : Vector3.Up;
        Vector3 u = dir.Cross(refA).Normalized();
        Vector3 v = dir.Cross(u).Normalized();
        Vector3 midCenter = baseP + axis * 0.58f;
        Color shardColor = new(palette, 1f, 1f, 1f);

        const int sides = 6;
        int baseIdx = acc.VertexCount;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * (MathF.Tau / sides);
            float a1 = ((i + 1) % sides) * (MathF.Tau / sides);
            Vector3 r0 = (u * MathF.Cos(a0) + v * MathF.Sin(a0)) * radius;
            Vector3 r1 = (u * MathF.Cos(a1) + v * MathF.Sin(a1)) * radius;
            Vector3 b0 = baseP + r0 * 0.85f;
            Vector3 b1 = baseP + r1 * 0.85f;
            Vector3 m0 = midCenter + r0;
            Vector3 m1 = midCenter + r1;

            Vector3 fnSide = (m1 - b0).Cross(m0 - b0).Normalized();
            int s0 = acc.VertexCount;
            acc.AddVertex(b0, fnSide, shardColor, new Vector2(0f, 0f));
            acc.AddVertex(b1, fnSide, shardColor, new Vector2(1f, 0f));
            acc.AddVertex(m1, fnSide, shardColor, new Vector2(1f, 0.58f));
            acc.AddVertex(m0, fnSide, shardColor, new Vector2(0f, 0.58f));
            acc.AddTriangle(s0, s0 + 2, s0 + 1);
            acc.AddTriangle(s0, s0 + 3, s0 + 2);

            Vector3 fnTip = (tipP - m0).Cross(m1 - m0).Normalized();
            int t0 = acc.VertexCount;
            acc.AddVertex(m0, fnTip, shardColor, new Vector2(0f, 0.58f));
            acc.AddVertex(m1, fnTip, shardColor, new Vector2(1f, 0.58f));
            acc.AddVertex(tipP, fnTip, shardColor, new Vector2(0.5f, 1f));
            acc.AddTriangle(t0, t0 + 2, t0 + 1);
        }
        _ = baseIdx;
    }

    private void BuildBioAnchorTethers(CellularStadiumMap map)
    {
        var tetherShader = GD.Load<Shader>(TetherShaderPath);
        ArrayMesh unitRibbon = BuildUnitRibbonMesh(18);
        var bounds = new Aabb(new Vector3(-70f, -20f, -40f), new Vector3(140f, 40f, 80f));

        for (int a = 0; a < 3 && a < map.AnchorPositions.Length; a++)
        {
            Vector3 p0 = new(map.AnchorPositions[a].X * SimToWorldScale, 1.6f, map.AnchorPositions[a].Y * SimToWorldScale);
            Vector3 p2 = new(CellularStadiumGenerator.EastSealX * SimToWorldScale, 1.8f, p0.Z * 0.55f);
            Vector3 p1 = (p0 + p2) * 0.5f + new Vector3(0f, 3.8f, (a - 1) * 2.5f);

            var mat = new ShaderMaterial { Shader = tetherShader, RenderPriority = 3 };
            mat.SetShaderParameter(ParamP0, p0);
            mat.SetShaderParameter(ParamP1, p1);
            mat.SetShaderParameter(ParamP2, p2);
            mat.SetShaderParameter(ParamColorOuter, TetherAmber);
            mat.SetShaderParameter(ParamWidth, 0.13f);
            mat.SetShaderParameter(ParamIntensity, 0.78f);

            var mi = new MeshInstance3D
            {
                Name = $"BioAnchorSealTether_{a}",
                Mesh = unitRibbon,
                MaterialOverride = mat,
                CustomAabb = bounds,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _root!.AddChild(mi);
            _anchorTethers[a] = mi;
            _anchorTetherMats[a] = mat;
        }
    }

    private void BuildEastRiftPortal(CellularStadiumMap map)
    {
        Vector3 riftPos = new(map.RiftCenter.X * SimToWorldScale, 1.5f, map.RiftCenter.Y * SimToWorldScale);
        _riftRoot = new Node3D { Name = "EastCellularRift", Position = riftPos };
        _root!.AddChild(_riftRoot);

        // Crystal archway ring framing the Rift
        var ringAcc = new OrganicCavernBuilder.OrganicMeshAccumulator();
        // Asymmetric crown and two rooted side fans frame the opening without
        // a uniform ring of teeth; directions point away from the portal.
        for (int group = 0; group < 3; group++)
        {
            float ang = group == 0 ? 0.24f : group == 1 ? 1.66f : 3.18f;
            Vector3 axis = new(0f, MathF.Sin(ang), MathF.Cos(ang));
            Vector3 tangent = new(0f, MathF.Cos(ang), -MathF.Sin(ang));
            Vector3 root = axis * 2.7f + Vector3.Up;
            float height = group == 1 ? 2.15f : group == 0 ? 1.75f : 1.45f;
            AppendCrystalFan(ringAcc, root, axis, tangent, Vector3.Right, height, 1.08f, 17 + group);
        }
        var archMi = new MeshInstance3D
        {
            Name = "RiftCrystalArch",
            Mesh = ringAcc.BuildMesh(),
            MaterialOverride = _crystalMat,
        };
        _riftRoot.AddChild(archMi);

        _riftPortalMat = new ShaderMaterial { Shader = GD.Load<Shader>(VortexPlasmaShaderPath), RenderPriority = 2 };
        _riftPortalMat.SetShaderParameter("u_layer_mode", 1);
        _riftPortalMat.SetShaderParameter(ParamIntensity, 0.5f);
        _riftPortalDisc = new MeshInstance3D
        {
            Name = "RiftPortalDisc",
            Mesh = new PlaneMesh { Size = new Vector2(6.8f, 6.8f) },
            MaterialOverride = _riftPortalMat,
            Position = new Vector3(0f, 1.0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _riftRoot.AddChild(_riftPortalDisc);

        _riftLight = new OmniLight3D
        {
            Name = "RiftLight",
            Position = new Vector3(0f, 2.2f, 0f),
            LightColor = new Color(0.28f, 0.95f, 1.0f),
            OmniRange = 20f,
            LightEnergy = 1.0f,
        };
        _riftRoot.AddChild(_riftLight);
    }

    private void BuildLocalLights(CellularStadiumMap map)
    {
        _vortexLight = new OmniLight3D
        {
            Name = "PlayerVortexLight",
            Position = new Vector3(map.PlayerSpawn.X * SimToWorldScale, 2.6f, map.PlayerSpawn.Y * SimToWorldScale),
            LightColor = new Color(1.00f, 0.72f, 0.36f),
            OmniRange = 22f,
            LightEnergy = 2.4f,
        };
        _root!.AddChild(_vortexLight);

        Vector3[] chasmLights = { new(-11f, -6f, -11f), new(-9f, -6f, 11f), new(11.5f, -6f, 0f) };
        for (int i = 0; i < chasmLights.Length; i++)
        {
            _root.AddChild(new OmniLight3D
            {
                Name = $"ChasmFillLight_{i}",
                Position = chasmLights[i],
                LightColor = new Color(0.18f, 0.78f, 0.95f),
                OmniRange = 26f,
                LightEnergy = 1.8f,
            });
        }

        _root.AddChild(new OmniLight3D
        {
            Name = "SanctumAccentLight",
            Position = new Vector3(44f, 6.5f, 0f),
            LightColor = new Color(0.88f, 0.42f, 1.00f),
            OmniRange = 28f,
            LightEnergy = 2.1f,
        });
    }

    private void BuildMinimapPolylines(CellularStadiumMap map)
    {
        float hx = map.HalfExtents.X;
        float hy = map.HalfExtents.Y;
        // Stadium boundary rectangle (in sim units)
        _minimapPolylines.Add(new[]
        {
            new Vector2(-hx, -hy), new Vector2(hx, -hy), new Vector2(hx, hy), new Vector2(-hx, hy), new Vector2(-hx, -hy),
        });

        // Static SolidBasalt rib walls
        for (int w = 0; w < map.Topology.WallCount; w++)
        {
            if (w == map.EastSealWallIndex) continue;
            ref readonly var wall = ref map.Topology.Walls[w];
            if (wall.Kind != WallKind.SolidBasalt) continue;
            _minimapPolylines.Add(new[]
            {
                new Vector2(wall.Start.X, wall.Start.Y),
                new Vector2(wall.End.X, wall.End.Y),
            });
        }

        // 5 Bridge spline centerlines
        for (int b = 0; b < map.BridgeSplines.Length; b++)
        {
            var sp = map.BridgeSplines[b];
            var pts = new Vector2[7];
            for (int i = 0; i < pts.Length; i++)
            {
                float t = i / (float)(pts.Length - 1);
                float omt = 1f - t;
                NumVec2 p2 = omt * omt * sp.Start + 2f * omt * t * sp.Control + t * t * sp.End;
                pts[i] = new Vector2(p2.X, p2.Y);
            }
            _minimapPolylines.Add(pts);
        }
    }

    private static bool IsEntityAlive(GravityWorld world, uint entityId)
    {
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive != 0 && b.EntityId == entityId) return true;
        }
        return false;
    }

    private static float DistToSegment2D(float px, float pz, float ax, float az, float bx, float bz)
    {
        float abx = bx - ax, abz = bz - az;
        float lenSq = abx * abx + abz * abz;
        float t = lenSq > 1e-6f ? Math.Clamp(((px - ax) * abx + (pz - az) * abz) / lenSq, 0f, 1f) : 0f;
        float dx = px - (ax + abx * t);
        float dz = pz - (az + abz * t);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static ArrayMesh BuildUnitRibbonMesh(int segments)
    {
        int vertCount = (segments + 1) * 2;
        var verts = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var indices = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            int v = i * 2;
            verts[v] = new Vector3(t, -0.5f, 0f);
            verts[v + 1] = new Vector3(t, 0.5f, 0f);
            uvs[v] = new Vector2(t, 0f);
            uvs[v + 1] = new Vector2(t, 1f);
            if (i < segments)
            {
                int idx = i * 6;
                indices[idx] = v; indices[idx + 1] = v + 1; indices[idx + 2] = v + 2;
                indices[idx + 3] = v + 1; indices[idx + 4] = v + 3; indices[idx + 5] = v + 2;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
