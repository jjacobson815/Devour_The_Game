using System.Numerics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

/// <summary>Deterministic SplitMix64 generator: identical output on every platform/runtime.</summary>
public struct DetRng
{
    private ulong _s;
    public DetRng(ulong seed) { _s = seed; }

    public static ulong Mix(ulong a, ulong b)
    {
        ulong z = a + 0x9E3779B97F4A7C15UL * (b + 1);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public ulong NextU64()
    {
        _s += 0x9E3779B97F4A7C15UL;
        ulong z = _s;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform float in [0,1) from the top 24 bits (exact in float).</summary>
    public float NextFloat() => (NextU64() >> 40) * (1f / 16777216f);
    public float Range(float lo, float hi) => lo + (hi - lo) * NextFloat();
    public int RangeInt(int lo, int hiExclusive) => lo + (int)(NextU64() % (ulong)(hiExclusive - lo));
}

public enum MatterClass : byte { SubThreshold = 0, Tethered = 1, Hazard = 2, Apex = 3 }

public struct SpawnEntity
{
    public uint EntityId;
    public MatterClass Class;
    public byte VisualType;
    public Vector2 Position;
    public Vector2 Velocity;
    public float MassResistance;
    /// <summary>Mass of the entity relative to the player's starting mass for this tier (linear, 1.0 = player at tier floor).</summary>
    public float RelativeMass;
    /// <summary>For Tethered: index of orbit anchor entity (or -1).</summary>
    public int AnchorIndex;
}

public static class TierSpawner
{
    public const int DefaultCount = 2500;

    public static uint MakeId(int tier, int index) => ((uint)tier << 24) | (uint)index;
    public static int TierOfId(uint id) => (int)(id >> 24);

    public static SpawnEntity[] Generate(ulong worldSeed, int tier, int count = DefaultCount)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        var rng = new DetRng(DetRng.Mix(worldSeed, (ulong)tier));
        var list = new SpawnEntity[count];

        int hazardCount = Math.Max(4, count / 250);
        int tetheredCount = count / 12;
        int i = 0;
        const float E = ScaleTiers.WorldExtent;

        // Apex boss: Great Attractor at center for tier 5; orbiting/patrolling near arena perimeter for tiers < 5.
        Vector2 apexPos;
        Vector2 apexVel;
        if (tier == 5)
        {
            apexPos = Vector2.Zero;
            apexVel = Vector2.Zero;
        }
        else
        {
            apexPos = new Vector2(rng.Range(0.5f, 0.9f) * E * (rng.NextFloat() < 0.5f ? -1 : 1),
                                  rng.Range(0.5f, 0.9f) * E * (rng.NextFloat() < 0.5f ? -1 : 1));
            Vector2 tan = new Vector2(-apexPos.Y, apexPos.X);
            apexVel = tan.LengthSquared() > 1e-4f ? Vector2.Normalize(tan) * 12f : Vector2.Zero;
        }

        list[i] = new SpawnEntity
        {
            EntityId = MakeId(tier, i), Class = MatterClass.Apex, VisualType = (byte)(200 + tier),
            Position = apexPos,
            Velocity = apexVel,
            MassResistance = 100f, RelativeMass = 40f + tier * 10f, AnchorIndex = -1,
        };
        i++;

        for (int h = 0; h < hazardCount && i < count; h++, i++)
        {
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i), Class = MatterClass.Hazard, VisualType = (byte)(100 + rng.RangeInt(0, 4)),
                Position = new Vector2(rng.Range(-E, E), rng.Range(-E, E)),
                Velocity = new Vector2(rng.Range(-4f, 4f), rng.Range(-4f, 4f)),
                MassResistance = 20f, RelativeMass = rng.Range(8f, 20f), AnchorIndex = -1,
            };
        }

        int firstTethered = i;
        for (int t = 0; t < tetheredCount && i < count; t++, i++)
        {
            // Tethered matter orbits a hazard/apex anchor, or drifts in dense clumps.
            int anchor = rng.RangeInt(0, firstTethered);
            float ang = rng.Range(0f, MathF.Tau), dist = rng.Range(25f, 120f);
            var ap = list[anchor].Position;
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i), Class = MatterClass.Tethered, VisualType = (byte)(50 + rng.RangeInt(0, 6)),
                Position = Vector2.Clamp(ap + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-E), new Vector2(E)),
                Velocity = Vector2.Zero, MassResistance = rng.Range(1.5f, 4f), RelativeMass = rng.Range(0.5f, 2.5f), AnchorIndex = anchor,
            };
        }

        int subCount = count - i;
        int cols = (int)MathF.Ceiling(MathF.Sqrt(subCount));
        int rows = cols > 0 ? (subCount + cols - 1) / cols : 1;
        float cellW = cols > 0 ? (2f * E) / cols : 2f * E;
        float cellH = rows > 0 ? (2f * E) / rows : 2f * E;
        int subIdx = 0;

        for (; i < count; i++, subIdx++)
        {
            int col = subIdx % cols;
            int row = subIdx / cols;
            float xMin = -E + col * cellW;
            float yMin = -E + row * cellH;
            float px = Math.Clamp(xMin + rng.Range(0.05f, 0.95f) * cellW, -E, E);
            float py = Math.Clamp(yMin + rng.Range(0.05f, 0.95f) * cellH, -E, E);

            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i), Class = MatterClass.SubThreshold, VisualType = (byte)rng.RangeInt(0, 8),
                Position = new Vector2(px, py),
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.9f), RelativeMass = rng.Range(0.08f, 0.35f), AnchorIndex = -1,
            };
        }
        return list;
    }

    /// <summary>Order-sensitive FNV-1a style hash for determinism checks.</summary>
    public static ulong Hash(SpawnEntity[] e)
    {
        ulong h = 1469598103934665603UL;
        foreach (var s in e)
        {
            h = (h ^ s.EntityId) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.Position.X)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.Position.Y)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.RelativeMass)) * 1099511628211UL;
            h = (h ^ (ulong)s.Class) * 1099511628211UL;
        }
        return h;
    }
}
