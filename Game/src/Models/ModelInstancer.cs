using System;
using Godot;
using Accretion.Core.Physics;

namespace Accretion.Game;

/// <summary>
/// Draws bodies as real models with one MultiMesh per model file. Buffers are sized from the world when bound and
/// only grow if more bodies of a kind appear than ever before, so a normal frame allocates nothing.
/// Buffer layout matches <see cref="MultiMeshBridge"/>: 3x4 transform, colour, custom (seed, speed, strain, brightness).
/// </summary>
public partial class ModelInstancer : Node3D
{
    private const int Stride = 20;
    private static readonly StringName ParamHole = new("primary_attractor_pos");
    private static readonly StringName ParamHoleLight = new("primary_light_color");
    private static readonly StringName ParamFlash = new("flash");

    private sealed class Batch
    {
        public ModelSpec Spec = null!;
        public MultiMesh Mm = null!;
        public ShaderMaterial Mat = null!;
        public float[] Buf = Array.Empty<float>();
        public int Capacity, Count, Uploaded;
    }

    private Batch[] _batches = Array.Empty<Batch>();
    private readonly short[] _first = new short[256];
    private readonly byte[] _variants = new byte[256];
    private int _tier;

    public bool Any => _batches.Length > 0;

    /// <param name="reach">How far, in drawn units, the player's glow falls on nearby bodies.</param>
    public void Bind(GravityWorld world, int tier, float reach, Func<byte, bool>? wanted = null)
    {
        Clear();
        _tier = tier;
        Span<int> counts = stackalloc int[256];
        for (int i = 0; i < world.BodyCount; i++) counts[world.Bodies[i].VisualType]++;
        var list = new System.Collections.Generic.List<Batch>();
        for (int vt = 0; vt < 256; vt++)
        {
            _first[vt] = -1;
            if (wanted != null && !wanted((byte)vt)) continue;
            var spec = ModelLibrary.Find(tier, (byte)vt);
            if (spec == null) continue;
            _first[vt] = (short)list.Count;
            int have = 0;
            for (int v = 0; v < spec.Files.Length; v++)
            {
                var mesh = ModelLibrary.LoadMesh(tier, spec.Files[v]);
                if (mesh == null) continue;
                have++;
                int cap = Math.Max(16, counts[vt] / spec.Files.Length * 5 / 4 + 24);
                var mat = ModelLibrary.CreateMaterial(tier, spec.Motion, spec.Prominence);
                mat.SetShaderParameter("attractor_reach", reach);
                var mm = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    UseColors = true,
                    UseCustomData = true,
                    Mesh = mesh,
                    InstanceCount = cap,
                    VisibleInstanceCount = 0,
                };
                AddChild(new MultiMeshInstance3D
                {
                    Name = spec.Files[v],
                    Multimesh = mm,
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    CustomAabb = new Aabb(new Vector3(-2400f, -250f, -2400f), new Vector3(4800f, 500f, 4800f)),
                });
                list.Add(new Batch { Spec = spec, Mm = mm, Mat = mat, Capacity = cap, Buf = new float[cap * Stride] });
            }
            _variants[vt] = (byte)have;
        }
        _batches = list.ToArray();
    }

    public void Clear()
    {
        for (int i = GetChildCount() - 1; i >= 0; i--)
        {
            var c = GetChild(i);
            RemoveChild(c);
            c.QueueFree();
        }
        _batches = Array.Empty<Batch>();
        Array.Fill(_first, (short)-1);
        Array.Clear(_variants);
    }

    public bool Has(byte visual) => _first[visual] >= 0;

    /// <summary>The model's own size factor, for callers that already know the drawn length they want.</summary>
    public float ScaleOf(byte visual) => _first[visual] >= 0 ? _batches[_first[visual]].Spec.Scale : 1f;

    public void Begin(Vector3 holePos, Color holeLight)
    {
        for (int i = 0; i < _batches.Length; i++)
        {
            _batches[i].Count = 0;
            _batches[i].Mat.SetShaderParameter(ParamHole, holePos);
            _batches[i].Mat.SetShaderParameter(ParamHoleLight, holeLight);
        }
    }

    /// <summary>
    /// Adds one body. <paramref name="travel"/> need not be normalised; <paramref name="up"/> must be.
    /// <paramref name="cue"/>: 0 none, 1 edible, 2 too heavy, 3 dangerous.
    /// </summary>
    public void Add(byte visual, uint hash, Vector3 pos, Vector3 up, Vector2 travel, float size, float seed, float strain, float stretch, float brighten = 1f, int cue = 0)
    {
        int slot = _first[visual];
        if (slot < 0) return;
        int variants = _variants[visual];
        var b = _batches[slot + (variants > 1 ? (int)((hash >> 7) % (uint)variants) : 0)];
        if (b.Count >= b.Capacity) Grow(b);

        // Blend a fixed heading with the real one, so slow bodies do not twitch as their velocity changes sign.
        float yaw = seed * MathF.Tau;
        Vector2 dir = new(MathF.Cos(yaw), MathF.Sin(yaw));
        if (b.Spec.FacesTravel) dir = dir * 3f + travel;
        float len = dir.Length();
        dir = len > 1e-4f ? dir / len : Vector2.Right;
        Vector3 fwd = new(dir.X, 0f, dir.Y);
        fwd = (fwd - up * fwd.Dot(up)).Normalized();
        Vector3 side = up.Cross(fwd);

        float s = size * b.Spec.Scale;
        float thin = stretch > 1.001f ? s / MathF.Sqrt(stretch) : s;
        float lenS = s * stretch;
        var buf = b.Buf;
        int o = b.Count++ * Stride;
        buf[o] = side.X * thin; buf[o + 1] = up.X * thin; buf[o + 2] = fwd.X * lenS; buf[o + 3] = pos.X;
        buf[o + 4] = side.Y * thin; buf[o + 5] = up.Y * thin; buf[o + 6] = fwd.Y * lenS; buf[o + 7] = pos.Y + b.Spec.Lift * s;
        buf[o + 8] = side.Z * thin; buf[o + 9] = up.Z * thin; buf[o + 10] = fwd.Z * lenS; buf[o + 11] = pos.Z;
        float warm = (seed * 7.13f % 1f - 0.5f) * 0.16f;
        buf[o + 12] = 1f + warm; buf[o + 13] = 1f; buf[o + 14] = 1f - warm; buf[o + 15] = 1f;
        buf[o + 16] = seed; buf[o + 17] = b.Spec.Speed + 8f * cue; buf[o + 18] = strain; buf[o + 19] = brighten * (0.88f + 0.24f * (seed * 3.7f % 1f));
    }

    public void End()
    {
        for (int i = 0; i < _batches.Length; i++)
        {
            var b = _batches[i];
            if (b.Count == 0 && b.Uploaded == 0) continue;
            b.Uploaded = b.Count;
            b.Mm.VisibleInstanceCount = b.Count;
            if (b.Count > 0) RenderingServer.MultimeshSetBuffer(b.Mm.GetRid(), b.Buf);
        }
    }

    public void SetFlash(float amount)
    {
        for (int i = 0; i < _batches.Length; i++) _batches[i].Mat.SetShaderParameter(ParamFlash, amount);
    }

    private static void Grow(Batch b)
    {
        b.Capacity *= 2;
        Array.Resize(ref b.Buf, b.Capacity * Stride);
        b.Mm.InstanceCount = b.Capacity;
    }
}
