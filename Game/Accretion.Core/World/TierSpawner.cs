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
        if (tier == 1) return GenerateTier1(worldSeed, count);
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

    private static SpawnEntity[] GenerateTier1(ulong worldSeed, int count)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 1UL));
        var list = new SpawnEntity[count];
        var tissue = VoronoiTissueGenerator.Generate(worldSeed, ScaleTiers.WorldExtent);
        const float E = ScaleTiers.WorldExtent;
        int i = 0;

        // 0: Mitotic Leviathan at center
        list[i] = new SpawnEntity
        {
            EntityId = MakeId(1, i),
            Class = MatterClass.Apex,
            VisualType = BioVisual.MitoticLeviathan,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 85f,
            RelativeMass = 50f,
            AnchorIndex = -1,
        };
        i++;

        // 12 cytoskeletal tethers around the Leviathan
        int tetherCount = Math.Min(12, Math.Max(0, count / 10));
        for (int t = 0; t < tetherCount && i < count; t++, i++)
        {
            float ang = t * (MathF.Tau / 12f);
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.LipidMembrane,
                Position = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 65f,
                Velocity = Vector2.Zero,
                MassResistance = 4.0f,
                RelativeMass = 1.2f,
                AnchorIndex = 0,
            };
        }

        // Discretize Voronoi ridge segments into chained lipid wall nodes
        int wallBudget = count >= 1000 ? Math.Min(850, (int)(count * 0.34f)) : Math.Min(24, Math.Max(6, count / 25));
        int wallLimit = i + wallBudget;
        int wallCount = tissue.Walls.Length;
        int perWallMax = wallCount > 0 ? Math.Max(6, (wallLimit - i) / wallCount) : 0;

        for (int w = 0; w < wallCount && i < wallLimit && i < count; w++)
        {
            ref var seg = ref tissue.Walls[w];
            Vector2 delta = seg.End - seg.Start;
            float segLen = delta.Length();
            float wallAngle = MathF.Atan2(delta.Y, delta.X);
            int steps = Math.Clamp((int)(segLen / 22f), 2, Math.Max(2, perWallMax));
            int mid = steps / 2;
            int prevNode = -1;
            seg.FirstBodyIndex = i;
            int spawnedInWall = 0;

            for (int s = 0; s < steps && i < wallLimit && i < count; s++)
            {
                if (seg.HasIonPore && steps >= 3 && (s == mid || (steps >= 6 && s == mid - 1)))
                {
                    prevNode = -1;
                    continue;
                }
                float frac = steps > 1 ? (s + 0.5f) / steps : 0.5f;
                Vector2 pos = Vector2.Clamp(seg.Start + delta * frac, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(1, i),
                    Class = MatterClass.Tethered,
                    VisualType = BioVisual.LipidMembrane,
                    Position = pos,
                    Velocity = new Vector2(wallAngle, 0f),
                    MassResistance = rng.Range(1.05f, 2.1f),
                    RelativeMass = 0.45f,
                    AnchorIndex = prevNode,
                };
                prevNode = i;
                spawnedInWall++;
                i++;
            }
            seg.BodyCount = spawnedInWall;
        }

        // Populate chambers by archetype (Lysosomes, Viral Capsids, Mitochondria)
        int organelleBudget = count >= 1000 ? Math.Min(350, count / 7) : Math.Min(12, Math.Max(3, count / 45));
        int organelleLimit = i + organelleBudget;
        for (int c = 1; c < tissue.Cells.Length && i < organelleLimit && i < count; c++)
        {
            var cell = tissue.Cells[c];
            int localCount = cell.Archetype switch
            {
                ChamberArchetype.MitochondrialHub => 22,
                ChamberArchetype.LysosomePocket => 16,
                ChamberArchetype.ViralSwarm => 16,
                ChamberArchetype.Nursery => 12,
                _ => 8,
            };

            for (int k = 0; k < localCount && i < organelleLimit && i < count; k++)
            {
                float ang = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(30f, 220f);
                Vector2 pos = Vector2.Clamp(cell.Site + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-E), new Vector2(E));

                if (cell.Archetype == ChamberArchetype.LysosomePocket || (cell.Archetype == ChamberArchetype.MitochondrialHub && k == localCount - 1))
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Hazard,
                        VisualType = BioVisual.Lysosome,
                        Position = pos,
                        Velocity = new Vector2(rng.Range(-3f, 3f), rng.Range(-3f, 3f)),
                        MassResistance = rng.Range(14f, 22f),
                        RelativeMass = rng.Range(8f, 16f),
                        AnchorIndex = -1,
                    };
                }
                else if (cell.Archetype == ChamberArchetype.ViralSwarm)
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Hazard,
                        VisualType = BioVisual.ViralCapsid,
                        Position = pos,
                        Velocity = new Vector2(rng.Range(-5f, 5f), rng.Range(-5f, 5f)),
                        MassResistance = rng.Range(8f, 15f),
                        RelativeMass = rng.Range(4f, 9f),
                        AnchorIndex = -1,
                    };
                }
                else
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Tethered,
                        VisualType = BioVisual.Mitochondrion,
                        Position = pos,
                        Velocity = Vector2.Zero,
                        MassResistance = rng.Range(0.75f, 1.35f),
                        RelativeMass = rng.Range(1.5f, 2.8f),
                        AnchorIndex = -1,
                    };
                }
                i++;
            }
        }

        // Scatter 60 Mitochondrion organelles across [-500, 500]^2 around the player spawn ring (radius 150..500)
        int spawnRingMito = count >= 1000 ? 60 : Math.Min(6, Math.Max(0, (count - i) / 25));
        for (int rm = 0; rm < spawnRingMito && i < count; rm++, i++)
        {
            float ang = rng.Range(0f, MathF.Tau);
            float dist = rng.Range(150f, 500f);
            Vector2 pos = Vector2.Clamp(new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-500f), new Vector2(500f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.Mitochondrion,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = rng.Range(0.75f, 1.35f),
                RelativeMass = rng.Range(1.5f, 2.8f),
                AnchorIndex = -1,
            };
        }

        // Seed origin-cluster NutrientVesicles in [-90, 90]^2 across all 4 quadrants
        int originCluster = Math.Min(16, Math.Max(0, (count - i) / 20));
        for (int oc = 0; oc < originCluster && i < count; oc++, i++)
        {
            float sx = (oc & 1) == 0 ? 1f : -1f;
            float sy = (oc & 2) == 0 ? 1f : -1f;
            Vector2 pos = new(sx * rng.Range(12f, 90f), sy * rng.Range(12f, 90f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.SubThreshold,
                VisualType = BioVisual.NutrientVesicle,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.8f),
                RelativeMass = rng.Range(0.08f, 0.35f),
                AnchorIndex = -1,
            };
        }

        // Fill remaining slots with stratified NutrientVesicles across [-E, E]^2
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
                EntityId = MakeId(1, i),
                Class = MatterClass.SubThreshold,
                VisualType = BioVisual.NutrientVesicle,
                Position = new Vector2(px, py),
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.8f),
                RelativeMass = rng.Range(0.08f, 0.35f),
                AnchorIndex = -1,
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
