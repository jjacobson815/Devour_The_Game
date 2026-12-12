using Godot;
using System;
using System.Collections.Generic;

namespace Accretion.Game;

/// <summary>
/// Procedural sculpted organic cavern &amp; trabecular tissue bridge builder using 3D SDF Surface Nets
/// plus Taubin smoothing. Produces seamless, watertight, non-boxy biological bridges, suspension arches,
/// and genuine 3D fenestrated trabecular webbing with baked SDF ambient occlusion and curvature masks.
/// </summary>
public sealed class OrganicCavernBuilder
{
    public sealed class MeshEntry
    {
        public MeshInstance3D Instance { get; init; } = null!;
        public string ZoneTag { get; init; } = "bridge";
        public bool IsWarmBacklit { get; init; }
    }

    private readonly List<MeshEntry> _entries = new();
    private readonly List<Vector2[]> _topologyPolylines = new();
    private Material? _clayMaterial;

    public IReadOnlyList<MeshEntry> Entries => _entries;
    public IReadOnlyList<Vector2[]> TopologyPolylines => _topologyPolylines;

    private static readonly Vector3[] UpperLeftSpur =
    {
        new(-10.2f, 2.35f, -1.3f),
        new(-7.4f, 2.15f, -0.3f),
        new(-5.0f, 1.75f, 0.5f),
        new(-3.1f, 1.05f, 1.0f),
        new(-1.8f, -0.75f, 1.55f)
    };

    private static readonly Vector3[] LowerLeftSpur =
    {
        new(-10.2f, -3.5f, 2.4f),
        new(-7.3f, -2.6f, 2.1f),
        new(-4.8f, -1.75f, 1.85f),
        new(-1.8f, -0.75f, 1.55f)
    };

    private static readonly Vector3[] MainBridgeArch =
    {
        new(-1.8f, -0.75f, 1.55f),
        new(-0.1f, -1.55f, 1.45f),
        new(1.6f, -2.25f, 1.55f),
        new(3.7f, -2.90f, 1.75f),
        new(6.2f, -2.15f, 1.15f),
        new(8.6f, -0.75f, 0.45f),
        new(10.6f, 0.70f, -0.35f)
    };

    private static readonly Vector3[] TopCanopyArch =
    {
        new(-10.6f, 5.15f, 1.4f),
        new(-6.4f, 4.65f, 0.6f),
        new(-2.4f, 4.45f, 0.0f),
        new(1.8f, 4.55f, -0.45f),
        new(5.8f, 4.70f, 0.25f),
        new(10.2f, 5.00f, 1.1f)
    };

    private static readonly Vector3[] RightPorousArch =
    {
        new(4.8f, -3.55f, 1.7f),
        new(7.2f, -2.45f, 1.25f),
        new(8.8f, -0.35f, 0.65f),
        new(9.1f, 2.25f, 0.45f),
        new(7.4f, 4.45f, 0.75f)
    };

    private static readonly Vector3[] SuspArchLeft =
    {
        new(-7.6f, 4.85f, 0.6f),
        new(-5.7f, 3.35f, 0.25f),
        new(-4.1f, 1.90f, 0.65f)
    };

    private static readonly Vector3[] SuspArchCenter =
    {
        new(-0.3f, 4.45f, -0.05f),
        new(0.25f, 2.55f, -0.55f),
        new(-0.85f, 0.45f, 0.85f),
        new(-1.75f, -0.75f, 1.50f)
    };

    private static readonly Vector3[] SuspArchRight =
    {
        new(1.5f, 4.55f, -0.45f),
        new(4.1f, 3.45f, -0.85f),
        new(6.6f, 2.90f, -0.50f),
        new(8.9f, 3.65f, 0.55f)
    };

    // Pre-sampled spline polylines for fast SDF evaluation
    private Vector3[] _upperSamples = null!;
    private Vector3[] _lowerSamples = null!;
    private Vector3[] _mainSamples = null!;
    private Vector3[] _topSamples = null!;
    private Vector3[] _rightSamples = null!;
    private Vector3[] _suspLeftSamples = null!;
    private Vector3[] _suspCenterSamples = null!;
    private Vector3[] _suspRightSamples = null!;

    public void Build(Node3D cavernArena, Shader clayShader)
    {
        _entries.Clear();
        _topologyPolylines.Clear();

        var clayMat = new ShaderMaterial { Shader = clayShader };
        clayMat.SetShaderParameter("u_base_value", 0.66f);
        clayMat.SetShaderParameter("u_ao_floor", 0.14f);
        clayMat.SetShaderParameter("u_pore_scale", 2.4f);
        clayMat.SetShaderParameter("u_pore_depth", 0.48f);
        _clayMaterial = clayMat;

        _upperSamples = SampleSpline3D(UpperLeftSpur, 20);
        _lowerSamples = SampleSpline3D(LowerLeftSpur, 16);
        _mainSamples = SampleSpline3D(MainBridgeArch, 26);
        _topSamples = SampleSpline3D(TopCanopyArch, 22);
        _rightSamples = SampleSpline3D(RightPorousArch, 20);
        _suspLeftSamples = SampleSpline3D(SuspArchLeft, 10);
        _suspCenterSamples = SampleSpline3D(SuspArchCenter, 14);
        _suspRightSamples = SampleSpline3D(SuspArchRight, 14);

        // Extract seamless sculpted trabecular cavern & bridge mesh via Surface Nets
        ArrayMesh cavernMesh = BuildSurfaceNetsMesh(
            minBounds: new Vector3(-10.8f, -5.8f, -2.6f),
            maxBounds: new Vector3(10.8f, 5.6f, 3.6f),
            nx: 118, ny: 66, nz: 36,
            EvalCavernSdf,
            ComputeCavernVertexColor,
            smoothIterations: 3);

        var heroMi = new MeshInstance3D
        {
            Name = "SculptedCavernAndBridge",
            Mesh = cavernMesh,
            MaterialOverride = _clayMaterial
        };
        cavernArena.AddChild(heroMi);
        _entries.Add(new MeshEntry
        {
            Instance = heroMi,
            ZoneTag = "hero_cavern",
            IsWarmBacklit = false
        });

        BuildCollisionHull(cavernArena);

        _topologyPolylines.Add(SampleSpline2D(UpperLeftSpur, 14));
        _topologyPolylines.Add(SampleSpline2D(LowerLeftSpur, 12));
        _topologyPolylines.Add(SampleSpline2D(MainBridgeArch, 18));
        _topologyPolylines.Add(SampleSpline2D(TopCanopyArch, 14));
    }

    private float EvalCavernSdf(Vector3 p)
    {
        // 1. Playable bridge spine (solid walkable organic arches)
        float dUpper = DistToPolyline(p, _upperSamples, out float tU);
        float rUpper = Mathf.Lerp(0.62f, 0.78f, tU) + 0.08f * Mathf.Sin(tU * 12.0f);
        float dLower = DistToPolyline(p, _lowerSamples, out float tL);
        float rLower = Mathf.Lerp(0.72f, 0.78f, tL);
        float dMain = DistToPolyline(p, _mainSamples, out float tM);
        float rMain = Mathf.Lerp(0.84f, 0.90f, Mathf.Sin(tM * Mathf.Pi)) + 0.06f * Mathf.Cos(tM * 14.0f);

        float bridge = SmoothMin(dUpper - rUpper, dLower - rLower, 0.65f);
        bridge = SmoothMin(bridge, dMain - rMain, 0.75f);

        // Flatten bridge deck slightly along Y so creatures walk cleanly, while sculpting bottom
        float nSurface = ValueNoise3D(p * 1.15f) - 0.5f;
        bridge += nSurface * 0.22f;

        // 2. Suspension arches & top canopy
        float dTop = DistToPolyline(p, _topSamples, out _) - 0.85f;
        float dSuspL = DistToPolyline(p, _suspLeftSamples, out _) - 0.42f;
        float dSuspC = DistToPolyline(p, _suspCenterSamples, out _) - 0.34f;
        float dSuspR = DistToPolyline(p, _suspRightSamples, out _) - 0.44f;
        float dRight = DistToPolyline(p, _rightSamples, out _) - 0.62f;

        float arches = SmoothMin(dTop, dSuspL, 0.55f);
        arches = SmoothMin(arches, dSuspC, 0.48f);
        arches = SmoothMin(arches, dSuspR, 0.50f);
        arches = SmoothMin(arches, dRight, 0.60f);
        arches += (ValueNoise3D(p * 1.4f + new Vector3(4.1f, 0.0f, 2.3f)) - 0.5f) * 0.24f;

        // 3. Trabecular porous webbing masses (carved with smooth 3D gyroidal pores!)
        // Tucked strictly under the bridge, along left wall, upper-left corner, and lower-right honeycomb arch
        float webLeft = BoxEllipsoid(p - new Vector3(-7.6f, 0.2f, 0.65f), new Vector3(2.3f, 2.4f, 1.15f));
        float webUnder = BoxEllipsoid(p - new Vector3(0.4f, -3.55f, 1.45f), new Vector3(3.8f, 1.35f, 1.05f));
        float webRight = BoxEllipsoid(p - new Vector3(7.3f, -2.55f, 1.15f), new Vector3(2.8f, 2.15f, 1.25f));
        float webUpperL = BoxEllipsoid(p - new Vector3(-5.8f, 3.65f, 0.1f), new Vector3(2.4f, 1.25f, 0.95f));

        float webEnvelope = Mathf.Min(Mathf.Min(webLeft, webUnder), Mathf.Min(webRight, webUpperL));

        // 3D Gyroidal + multi-frequency trabecular strut field (creates genuine smooth rounded Swiss-cheese pores!)
        float gScale = 2.35f;
        Vector3 gp = p * gScale + new Vector3(nSurface * 0.95f, nSurface * 0.75f, 0.0f);
        float gyroid = Mathf.Sin(gp.X) * Mathf.Cos(gp.Y) + Mathf.Sin(gp.Y) * Mathf.Cos(gp.Z) + Mathf.Sin(gp.Z) * Mathf.Cos(gp.X);
        float strutWall = Mathf.Abs(gyroid) * 0.42f - 0.20f;
        float trabeculae = SmoothMax(webEnvelope, strutWall, 0.26f);

        // 4. Perimeter floor/wall framing bowl (negative ONLY outside cavern perimeter!)
        float bottomBowl = p.Y + 4.75f + 0.35f * Mathf.Sin(p.X * 0.45f);
        float leftWall = p.X + 9.25f + 0.45f * Mathf.Sin(p.Y * 0.7f);
        float rightWall = 9.45f - p.X + 0.40f * Mathf.Cos(p.Y * 0.65f);
        float perimeter = Mathf.Min(bottomBowl, Mathf.Min(leftWall, rightWall));
        float outerWeb = SmoothMax(perimeter, Mathf.Abs(gyroid * 0.62f) - 0.30f, 0.28f);

        float combined = SmoothMin(bridge, arches, 0.55f);
        combined = SmoothMin(combined, trabeculae, 0.42f);
        combined = SmoothMin(combined, outerWeb, 0.45f);

        // 5. Keep Singularity Focal Amphitheater at (3.8, 0.35, -0.35) and upper cavern bay crystal clear!
        Vector3 vDelta = p - new Vector3(3.8f, 0.45f, -0.2f);
        float vortexClear = (new Vector3(vDelta.X * 0.75f, vDelta.Y * 0.85f, vDelta.Z * 0.45f)).Length() - 3.15f;
        combined = SmoothMax(combined, -vortexClear, 0.55f);

        // Soft clamp near bounds so Surface Nets stays watertight inside volume
        float boundX = Mathf.Abs(p.X) - 10.4f;
        float boundY = Mathf.Abs(p.Y + 0.1f) - 5.35f;
        float boundZ = Mathf.Abs(p.Z - 0.5f) - 2.85f;
        float boxBound = Mathf.Max(boundX, Mathf.Max(boundY, boundZ));
        return SmoothMax(combined, boxBound, 0.22f);
    }

    private Color ComputeCavernVertexColor(Vector3 p, Vector3 normal, float curvature)
    {
        // SDF-based ambient occlusion: march 4 steps along outward normal
        float aoAccum = 0.0f;
        float weight = 0.5f;
        for (int i = 1; i <= 4; i++)
        {
            float dist = i * 0.30f;
            float sampleSdf = EvalCavernSdf(p + normal * dist);
            float occ = Mathf.Clamp(sampleSdf / dist, 0.0f, 1.0f);
            aoAccum += occ * weight;
            weight *= 0.62f;
        }
        float ao = Mathf.Clamp(aoAccum * 1.12f, 0.10f, 1.0f);

        // Ridge / convex curvature mask
        float ridge = Mathf.Clamp(0.35f + curvature * 2.2f, 0.0f, 1.0f);

        // Membrane thinness: sample inside along -normal to detect thin struts/webs
        float backSdf = EvalCavernSdf(p - normal * 0.55f);
        float thinness = Mathf.Clamp((backSdf + 0.35f) * 1.85f, 0.12f, 1.0f);

        // Zone tag: right-side arches (x > 3.6) get warm backlit tag (1.0)
        float rightBlend = Mathf.Clamp((p.X - 2.8f) / 3.8f, 0.0f, 1.0f);
        float zone = Mathf.Lerp(0.50f, 1.0f, rightBlend);

        return new Color(ao, ridge, thinness, zone);
    }

    /// <summary>
    /// Extracts a watertight manifold mesh from any 3D SDF via Naive Surface Nets + Taubin smoothing.
    /// Reusable by MacroDepthStack for the foreground porous rib as well.
    /// </summary>
    public static ArrayMesh BuildSurfaceNetsMesh(
        Vector3 minBounds,
        Vector3 maxBounds,
        int nx,
        int ny,
        int nz,
        Func<Vector3, float> sdfFunc,
        Func<Vector3, Vector3, float, Color> colorFunc,
        int smoothIterations)
    {
        Vector3 size = maxBounds - minBounds;
        Vector3 step = new Vector3(size.X / (nx - 1), size.Y / (ny - 1), size.Z / (nz - 1));

        // 1. Sample scalar field
        // Parallel over Z slices (F-09): sdfFunc is a pure function of position and every sample writes its own
        // index, so the field and therefore the mesh are identical to the serial loop.
        var field = new float[nx * ny * nz];
        System.Threading.Tasks.Parallel.For(0, nz, z =>
        {
            float pz = minBounds.Z + z * step.Z;
            int zOff = z * nx * ny;
            for (int y = 0; y < ny; y++)
            {
                float py = minBounds.Y + y * step.Y;
                int yOff = zOff + y * nx;
                for (int x = 0; x < nx; x++)
                {
                    field[yOff + x] = sdfFunc(new Vector3(minBounds.X + x * step.X, py, pz));
                }
            }
        });

        // 2. Surface Nets vertex placement per active cell
        int cnx = nx - 1;
        int cny = ny - 1;
        int cnz = nz - 1;
        var cellVertIdx = new int[cnx * cny * cnz];
        Array.Fill(cellVertIdx, -1);

        var verts = new List<Vector3>(16384);
        var indices = new List<int>(65536);

        Span<float> cornerVals = stackalloc float[8];
        for (int z = 0; z < cnz; z++)
        {
            for (int y = 0; y < cny; y++)
            {
                for (int x = 0; x < cnx; x++)
                {
                    int mask = 0;
                    for (int c = 0; c < 8; c++)
                    {
                        int cx = x + (c & 1);
                        int cy = y + ((c >> 1) & 1);
                        int cz = z + ((c >> 2) & 1);
                        float v = field[(cz * ny + cy) * nx + cx];
                        cornerVals[c] = v;
                        if (v < 0.0f) mask |= (1 << c);
                    }
                    if (mask == 0 || mask == 255) continue;

                    Vector3 sum = Vector3.Zero;
                    int crossings = 0;
                    for (int e = 0; e < 12; e++)
                    {
                        int a = EdgeCorners[e * 2];
                        int b = EdgeCorners[e * 2 + 1];
                        float va = cornerVals[a];
                        float vb = cornerVals[b];
                        if ((va < 0.0f) == (vb < 0.0f)) continue;

                        float t = va / (va - vb);
                        Vector3 pa = new Vector3(a & 1, (a >> 1) & 1, (a >> 2) & 1);
                        Vector3 pb = new Vector3(b & 1, (b >> 1) & 1, (b >> 2) & 1);
                        sum += pa.Lerp(pb, t);
                        crossings++;
                    }
                    if (crossings == 0) continue;

                    Vector3 cellAvg = sum / crossings;
                    Vector3 worldPos = new Vector3(
                        minBounds.X + (x + cellAvg.X) * step.X,
                        minBounds.Y + (y + cellAvg.Y) * step.Y,
                        minBounds.Z + (z + cellAvg.Z) * step.Z);
                    cellVertIdx[(z * cny + y) * cnx + x] = verts.Count;
                    verts.Add(worldPos);
                }
            }
        }

        // 3. Emit quads across crossing interior grid edges
        for (int z = 1; z < cnz; z++)
        {
            for (int y = 1; y < cny; y++)
            {
                for (int x = 1; x < cnx; x++)
                {
                    float v0 = field[(z * ny + y) * nx + x];

                    // +X edge
                    float vx = field[(z * ny + y) * nx + (x + 1)];
                    if ((v0 < 0.0f) != (vx < 0.0f))
                    {
                        EmitQuad(cellVertIdx, cnx, cny,
                            x, y - 1, z - 1,
                            x, y, z - 1,
                            x, y, z,
                            x, y - 1, z,
                            v0 < 0.0f, indices);
                    }

                    // +Y edge
                    float vy = field[(z * ny + (y + 1)) * nx + x];
                    if ((v0 < 0.0f) != (vy < 0.0f))
                    {
                        EmitQuad(cellVertIdx, cnx, cny,
                            x - 1, y, z - 1,
                            x - 1, y, z,
                            x, y, z,
                            x, y, z - 1,
                            v0 < 0.0f, indices);
                    }

                    // +Z edge
                    float vz = field[((z + 1) * ny + y) * nx + x];
                    if ((v0 < 0.0f) != (vz < 0.0f))
                    {
                        EmitQuad(cellVertIdx, cnx, cny,
                            x - 1, y - 1, z,
                            x, y - 1, z,
                            x, y, z,
                            x - 1, y, z,
                            v0 < 0.0f, indices);
                    }
                }
            }
        }

        int vCount = verts.Count;
        var posArr = verts.ToArray();
        var curvatureArr = new float[vCount];

        // 4. Taubin smoothing (shrink-free) + curvature capture
        if (smoothIterations > 0 && vCount > 0)
        {
            var accum = new Vector3[vCount];
            var counts = new int[vCount];
            for (int iter = 0; iter < smoothIterations; iter++)
            {
                SmoothStep(posArr, indices, accum, counts, 0.52f, curvatureArr, iter == 0);
                SmoothStep(posArr, indices, accum, counts, -0.49f, curvatureArr, false);
            }
        }

        // 5. Compute smooth normals & vertex colors
        var normals = new Vector3[vCount];
        for (int i = 0; i < indices.Count; i += 3)
        {
            int ia = indices[i];
            int ib = indices[i + 1];
            int ic = indices[i + 2];
            Vector3 e1 = posArr[ib] - posArr[ia];
            Vector3 e2 = posArr[ic] - posArr[ia];
            Vector3 fn = e2.Cross(e1);
            normals[ia] += fn;
            normals[ib] += fn;
            normals[ic] += fn;
        }

        var colors = new Color[vCount];
        var uvs = new Vector2[vCount];
        // Per-vertex colours (baked AO probes the SDF) are independent per vertex: parallel, same result as serial.
        System.Threading.Tasks.Parallel.For(0, vCount, i =>
        {
            normals[i] = normals[i].LengthSquared() > 1e-8f ? normals[i].Normalized() : Vector3.Up;
            colors[i] = colorFunc(posArr[i], normals[i], curvatureArr[i]);
            uvs[i] = new Vector2(posArr[i].X * 0.25f, posArr[i].Y * 0.25f);
        });

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = posArr;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();

        var mesh = new ArrayMesh();
        if (indices.Count > 0)
        {
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }
        return mesh;
    }

    private static void SmoothStep(
        Vector3[] pos,
        List<int> indices,
        Vector3[] accum,
        int[] counts,
        float lambda,
        float[] curvatureOut,
        bool recordCurvature)
    {
        Array.Clear(accum, 0, accum.Length);
        Array.Clear(counts, 0, counts.Length);
        for (int i = 0; i < indices.Count; i += 3)
        {
            int a = indices[i];
            int b = indices[i + 1];
            int c = indices[i + 2];
            accum[a] += pos[b] + pos[c]; counts[a] += 2;
            accum[b] += pos[a] + pos[c]; counts[b] += 2;
            accum[c] += pos[a] + pos[b]; counts[c] += 2;
        }
        for (int i = 0; i < pos.Length; i++)
        {
            if (counts[i] == 0) continue;
            Vector3 avg = accum[i] / counts[i];
            Vector3 delta = avg - pos[i];
            if (recordCurvature)
            {
                // Positive curvature where vertex protrudes outward relative to neighbor average
                curvatureOut[i] = delta.Length();
            }
            pos[i] += delta * lambda;
        }
    }

    private static void EmitQuad(
        int[] cellVertIdx, int cnx, int cny,
        int x0, int y0, int z0,
        int x1, int y1, int z1,
        int x2, int y2, int z2,
        int x3, int y3, int z3,
        bool flipNegToPos,
        List<int> indices)
    {
        int i0 = cellVertIdx[(z0 * cny + y0) * cnx + x0];
        int i1 = cellVertIdx[(z1 * cny + y1) * cnx + x1];
        int i2 = cellVertIdx[(z2 * cny + y2) * cnx + x2];
        int i3 = cellVertIdx[(z3 * cny + y3) * cnx + x3];
        if (i0 < 0 || i1 < 0 || i2 < 0 || i3 < 0) return;

        if (flipNegToPos)
        {
            indices.Add(i0); indices.Add(i2); indices.Add(i1);
            indices.Add(i0); indices.Add(i3); indices.Add(i2);
        }
        else
        {
            indices.Add(i0); indices.Add(i1); indices.Add(i2);
            indices.Add(i0); indices.Add(i2); indices.Add(i3);
        }
    }

    private static readonly int[] EdgeCorners =
    {
        0, 1, 2, 3, 4, 5, 6, 7,
        0, 2, 1, 3, 4, 6, 5, 7,
        0, 4, 1, 5, 2, 6, 3, 7
    };

    /// <summary>
    /// Samples a smooth point along the playable sweeping tissue bridge (t in [0, 1]).
    /// </summary>
    public static Vector3 SampleBridgePoint(float t)
    {
        t = Mathf.Clamp(t, 0.0f, 1.0f);
        if (t < 0.35f) return EvalCatmullRom(UpperLeftSpur, t / 0.35f);
        return EvalCatmullRom(MainBridgeArch, (t - 0.35f) / 0.65f);
    }

    public static Vector3 SampleLowerLeftBridgePoint(float t)
        => EvalCatmullRom(LowerLeftSpur, Mathf.Clamp(t, 0.0f, 1.0f));

    public void SetClayMode(bool clay)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            _entries[i].Instance.MaterialOverride = clay ? _clayMaterial : null;
        }
    }

    private static void BuildCollisionHull(Node3D parent)
    {
        var body = new StaticBody3D { Name = "BridgeCollision" };
        parent.AddChild(body);
        AddSplineCapsules(body, UpperLeftSpur, 6, 0.55f);
        AddSplineCapsules(body, LowerLeftSpur, 5, 0.60f);
        AddSplineCapsules(body, MainBridgeArch, 8, 0.72f);
    }

    private static void AddSplineCapsules(StaticBody3D body, Vector3[] pts, int segs, float radius)
    {
        for (int i = 0; i < segs; i++)
        {
            Vector3 p0 = EvalCatmullRom(pts, (float)i / segs);
            Vector3 p1 = EvalCatmullRom(pts, (float)(i + 1) / segs);
            Vector3 mid = (p0 + p1) * 0.5f;
            Vector3 dir = p1 - p0;
            float len = dir.Length();
            if (len < 0.05f) continue;

            var col = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = radius, Height = len + radius } };
            Vector3 up = dir / len;
            Vector3 refAxis = Mathf.Abs(up.Dot(Vector3.Forward)) > 0.9f ? Vector3.Right : Vector3.Forward;
            Vector3 xAxis = up.Cross(refAxis).Normalized();
            Vector3 zAxis = xAxis.Cross(up).Normalized();
            col.Transform = new Transform3D(new Basis(xAxis, up, zAxis), mid);
            body.AddChild(col);
        }
    }

    private static Vector3[] SampleSpline3D(Vector3[] pts, int count)
    {
        var arr = new Vector3[count];
        for (int i = 0; i < count; i++)
            arr[i] = EvalCatmullRom(pts, (float)i / (count - 1));
        return arr;
    }

    private static Vector2[] SampleSpline2D(Vector3[] pts, int count)
    {
        var arr = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 p = EvalCatmullRom(pts, (float)i / (count - 1));
            arr[i] = new Vector2(p.X, p.Y);
        }
        return arr;
    }

    public static Vector3 EvalCatmullRom(Vector3[] pts, float t)
    {
        int n = pts.Length;
        if (n == 0) return Vector3.Zero;
        if (n == 1) return pts[0];
        float scaled = Mathf.Clamp(t, 0.0f, 1.0f) * (n - 1);
        int i = Mathf.Min((int)scaled, n - 2);
        float u = scaled - i;

        Vector3 p0 = pts[Mathf.Max(i - 1, 0)];
        Vector3 p1 = pts[i];
        Vector3 p2 = pts[i + 1];
        Vector3 p3 = pts[Mathf.Min(i + 2, n - 1)];

        float u2 = u * u;
        float u3 = u2 * u;
        return 0.5f * (
            (2.0f * p1) +
            (-p0 + p2) * u +
            (2.0f * p0 - 5.0f * p1 + 4.0f * p2 - p3) * u2 +
            (-p0 + 3.0f * p1 - 3.0f * p2 + p3) * u3
        );
    }

    public static float DistToPolyline(Vector3 p, Vector3[] pts, out float bestT)
    {
        float minD2 = float.MaxValue;
        bestT = 0.0f;
        int segs = pts.Length - 1;
        for (int i = 0; i < segs; i++)
        {
            Vector3 a = pts[i];
            Vector3 b = pts[i + 1];
            Vector3 ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 > 1e-6f ? Mathf.Clamp((p - a).Dot(ab) / len2, 0.0f, 1.0f) : 0.0f;
            Vector3 closest = a + ab * t;
            float d2 = p.DistanceSquaredTo(closest);
            if (d2 < minD2)
            {
                minD2 = d2;
                bestT = (i + t) / segs;
            }
        }
        return Mathf.Sqrt(minD2);
    }

    public static float SmoothMin(float a, float b, float k)
    {
        float h = Mathf.Clamp(0.5f + 0.5f * (b - a) / k, 0.0f, 1.0f);
        return Mathf.Lerp(b, a, h) - k * h * (1.0f - h);
    }

    public static float SmoothMax(float a, float b, float k) => -SmoothMin(-a, -b, k);

    private static float BoxEllipsoid(Vector3 p, Vector3 r)
    {
        Vector3 q = new Vector3(p.X / r.X, p.Y / r.Y, p.Z / r.Z);
        return (q.Length() - 1.0f) * Mathf.Min(r.X, Mathf.Min(r.Y, r.Z));
    }

    public static float ValueNoise3D(Vector3 p)
    {
        Vector3 i = new Vector3(Mathf.Floor(p.X), Mathf.Floor(p.Y), Mathf.Floor(p.Z));
        Vector3 f = p - i;
        f = new Vector3(f.X * f.X * (3.0f - 2.0f * f.X), f.Y * f.Y * (3.0f - 2.0f * f.Y), f.Z * f.Z * (3.0f - 2.0f * f.Z));

        int ix = (int)i.X, iy = (int)i.Y, iz = (int)i.Z;
        float n000 = Hash3(ix, iy, iz);
        float n100 = Hash3(ix + 1, iy, iz);
        float n010 = Hash3(ix, iy + 1, iz);
        float n110 = Hash3(ix + 1, iy + 1, iz);
        float n001 = Hash3(ix, iy, iz + 1);
        float n101 = Hash3(ix + 1, iy, iz + 1);
        float n011 = Hash3(ix, iy + 1, iz + 1);
        float n111 = Hash3(ix + 1, iy + 1, iz + 1);

        float nx00 = Mathf.Lerp(n000, n100, f.X);
        float nx10 = Mathf.Lerp(n010, n110, f.X);
        float nx01 = Mathf.Lerp(n001, n101, f.X);
        float nx11 = Mathf.Lerp(n011, n111, f.X);

        float nxy0 = Mathf.Lerp(nx00, nx10, f.Y);
        float nxy1 = Mathf.Lerp(nx01, nx11, f.Y);
        return Mathf.Lerp(nxy0, nxy1, f.Z);
    }

    private static float Hash3(int x, int y, int z)
    {
        float h = Mathf.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453123f;
        return h - Mathf.Floor(h);
    }

    public static void AppendSweptTube(
        OrganicMeshAccumulator acc,
        Vector3[] controlPts,
        int rings,
        int sides,
        float radiusX,
        float radiusY,
        float thinness,
        float zoneTag,
        bool flareEnds,
        int seed)
    {
        int baseIdx = acc.VertexCount;
        Vector3 prevTangent = (EvalCatmullRom(controlPts, 0.02f) - EvalCatmullRom(controlPts, 0.0f)).Normalized();
        Vector3 prevNormal = Mathf.Abs(prevTangent.Y) > 0.9f ? Vector3.Right : Vector3.Up;
        prevNormal = (prevNormal - prevTangent * prevTangent.Dot(prevNormal)).Normalized();

        for (int r = 0; r <= rings; r++)
        {
            float t = (float)r / rings;
            Vector3 center = EvalCatmullRom(controlPts, t);
            Vector3 pPrev = EvalCatmullRom(controlPts, Mathf.Max(0.0f, t - 0.015f));
            Vector3 pNext = EvalCatmullRom(controlPts, Mathf.Min(1.0f, t + 0.015f));
            Vector3 tangent = (pNext - pPrev).Normalized();
            if (tangent.LengthSquared() < 0.0001f) tangent = prevTangent;

            Vector3 nrm = prevNormal - tangent * tangent.Dot(prevNormal);
            if (nrm.LengthSquared() < 0.0001f) nrm = tangent.Cross(Vector3.Forward);
            nrm = nrm.Normalized();
            Vector3 binorm = tangent.Cross(nrm).Normalized();
            prevTangent = tangent;
            prevNormal = nrm;

            float flare = flareEnds ? (1.0f + 0.40f * Mathf.Pow(Mathf.Abs(t * 2.0f - 1.0f), 2.5f)) : 1.0f;
            float swell = 1.0f + 0.16f * Mathf.Sin(t * Mathf.Pi * 5.0f + seed * 0.7f);

            for (int s = 0; s <= sides; s++)
            {
                float a = ((float)s / sides) * Mathf.Tau;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                float lobe = 1.0f + 0.14f * Mathf.Sin(a * 3.0f + t * 7.0f + seed);
                Vector3 localOffset = (binorm * (ca * radiusX) + nrm * (sa * radiusY)) * (flare * swell * lobe);
                Vector3 pos = center + localOffset;
                float nDisp = ValueNoise3D(pos * 1.25f + new Vector3(seed * 0.17f, 0.0f, 0.0f));
                pos += localOffset.Normalized() * ((nDisp - 0.5f) * 0.18f * radiusY);

                float ao = Mathf.Clamp(0.28f + 0.52f * (sa * 0.5f + 0.5f) + 0.22f * (nDisp - 0.5f), 0.12f, 1.0f);
                float ridge = Mathf.Clamp(0.45f + 0.55f * Mathf.Sin(a * 3.0f + t * 7.0f + seed), 0.0f, 1.0f);
                acc.AddVertex(pos, localOffset.Normalized(), new Color(ao, ridge, thinness, zoneTag), new Vector2(t * 4.0f, (float)s / sides));
            }
        }

        int stride = sides + 1;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sides; s++)
            {
                int i0 = baseIdx + r * stride + s;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }
    }

    public static void AppendOrganicNodule(
        OrganicMeshAccumulator acc,
        Vector3 center,
        Vector3 radii,
        int uSegs,
        int vSegs,
        float thinness,
        float zoneTag,
        int seed)
    {
        int baseIdx = acc.VertexCount;
        for (int v = 0; v <= vSegs; v++)
        {
            float phi = ((float)v / vSegs) * Mathf.Pi;
            float sp = Mathf.Sin(phi);
            float cp = Mathf.Cos(phi);

            for (int u = 0; u <= uSegs; u++)
            {
                float theta = ((float)u / uSegs) * Mathf.Tau;
                Vector3 dir = new Vector3(sp * Mathf.Cos(theta), cp, sp * Mathf.Sin(theta));
                Vector3 p = center + new Vector3(dir.X * radii.X, dir.Y * radii.Y, dir.Z * radii.Z);
                float n = ValueNoise3D(p * 1.45f + new Vector3(seed * 0.21f, 0.0f, seed * 0.13f));
                p += dir * ((n - 0.45f) * 0.28f * radii.Y);

                float ao = Mathf.Clamp(0.24f + 0.56f * (dir.Y * 0.5f + 0.5f) + 0.24f * (n - 0.5f), 0.12f, 1.0f);
                float ridge = Mathf.Clamp((n - 0.42f) * 1.85f, 0.0f, 1.0f);
                acc.AddVertex(p, dir, new Color(ao, ridge, thinness, zoneTag), new Vector2((float)u / uSegs, (float)v / vSegs));
            }
        }

        int stride = uSegs + 1;
        for (int v = 0; v < vSegs; v++)
        {
            for (int u = 0; u < uSegs; u++)
            {
                int i0 = baseIdx + v * stride + u;
                int i1 = i0 + 1;
                int i2 = i0 + stride;
                int i3 = i2 + 1;
                acc.AddTriangle(i0, i2, i1);
                acc.AddTriangle(i1, i2, i3);
            }
        }
    }

    public sealed class OrganicMeshAccumulator
    {
        private readonly List<Vector3> _verts = new(4096);
        private readonly List<Vector3> _normals = new(4096);
        private readonly List<Color> _colors = new(4096);
        private readonly List<Vector2> _uvs = new(4096);
        private readonly List<int> _indices = new(12288);

        public int VertexCount => _verts.Count;

        public void AddVertex(Vector3 pos, Vector3 normal, Color color, Vector2 uv)
        {
            _verts.Add(pos);
            _normals.Add(normal);
            _colors.Add(color);
            _uvs.Add(uv);
        }

        public void AddTriangle(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        public ArrayMesh BuildMesh()
        {
            int vCount = _verts.Count;
            var smoothNormals = new Vector3[vCount];
            for (int i = 0; i < _indices.Count; i += 3)
            {
                int ia = _indices[i];
                int ib = _indices[i + 1];
                int ic = _indices[i + 2];
                Vector3 e1 = _verts[ib] - _verts[ia];
                Vector3 e2 = _verts[ic] - _verts[ia];
                Vector3 fn = e2.Cross(e1);
                smoothNormals[ia] += fn;
                smoothNormals[ib] += fn;
                smoothNormals[ic] += fn;
            }
            for (int i = 0; i < vCount; i++)
            {
                smoothNormals[i] = smoothNormals[i].LengthSquared() > 1e-6f ? smoothNormals[i].Normalized() : _normals[i].Normalized();
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = smoothNormals;
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = _indices.ToArray();

            var mesh = new ArrayMesh();
            if (_indices.Count > 0) mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }
}
