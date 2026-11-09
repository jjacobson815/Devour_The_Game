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
        if (tier == 2) return GenerateTier2(worldSeed, count);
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

    public static SpawnEntity[] GenerateTier2(ulong worldSeed, int count = DefaultCount)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0xA8B15UL));
        var list = new SpawnEntity[count];
        const float E = ScaleTiers.WorldExtent;
        var map = AbyssalTrenchGenerator.Generate(worldSeed, E);

        int i = 0;

        // 1. Apex Boss: Abyssal Behemoth at center
        list[i] = new SpawnEntity
        {
            EntityId = MakeId(2, i),
            Class = MatterClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 120f,
            RelativeMass = 80f,
            AnchorIndex = -1,
        };
        i++;

        // 2. 8 bioluminescent tentacle tethers orbiting Behemoth
        int tentacleCount = Math.Min(8, Math.Max(0, count / 15));
        for (int t = 0; t < tentacleCount && i < count; t++, i++)
        {
            float ang = t * (MathF.Tau / 8f);
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Tethered,
                VisualType = AbyssalVisual.AbyssalBehemoth,
                Position = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 85f,
                Velocity = Vector2.Zero,
                MassResistance = 6.0f,
                RelativeMass = 2.0f,
                AnchorIndex = 0,
            };
        }

        // 3. Coral barrier nodes along map.Barriers
        int barrierBudget = count >= 1000 ? Math.Min(450, (int)(count * 0.20f)) : Math.Min(24, Math.Max(8, count / 20));
        int barrierLimit = i + barrierBudget;
        for (int b = 0; b < map.BarrierCount && i < barrierLimit && i < count; b++)
        {
            ref var barrier = ref map.Barriers[b];
            Vector2 delta = barrier.End - barrier.Start;
            float segLen = delta.Length();
            int steps = Math.Clamp((int)(segLen / 16f), 6, 18);
            int prevNode = -1;
            barrier.FirstBodyIndex = i;
            int spawned = 0;

            for (int s = 0; s < steps && i < barrierLimit && i < count; s++)
            {
                if (barrier.HasNavigableGap && s == steps / 2)
                {
                    prevNode = -1;
                    continue;
                }
                float frac = (s + 0.5f) / steps;
                Vector2 pos = Vector2.Clamp(barrier.Start + delta * frac, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(2, i),
                    Class = MatterClass.Tethered,
                    VisualType = AbyssalVisual.CoralMembrane,
                    Position = pos,
                    Velocity = Vector2.Zero,
                    MassResistance = rng.Range(2.5f, 4.0f),
                    RelativeMass = 0.6f,
                    AnchorIndex = prevNode,
                };
                prevNode = i;
                spawned++;
                i++;
            }
            barrier.BodyCount = spawned;
        }

        // 4. Vent Pyrite nuggets clustered near active chimneys
        int pyritePerVent = count >= 1000 ? 10 : 3;
        for (int v = 0; v < map.VentCount && i < count; v++)
        {
            var vent = map.Vents[v];
            for (int p = 0; p < pyritePerVent && i < count; p++, i++)
            {
                float angle = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(15f, 65f);
                Vector2 pos = Vector2.Clamp(vent.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(2, i),
                    Class = MatterClass.SubThreshold,
                    VisualType = AbyssalVisual.VentPyrite,
                    Position = pos,
                    Velocity = vent.PlumeDirection * rng.Range(1f, 4f),
                    MassResistance = rng.Range(0.4f, 0.8f),
                    RelativeMass = rng.Range(1.2f, 2.0f),
                    AnchorIndex = -1,
                };
            }
        }

        // 5. Armored Isopods crawling along coral shelf zones
        int isopodCount = count >= 1000 ? 50 : Math.Min(6, count / 50);
        for (int k = 0; k < isopodCount && i < count; k++, i++)
        {
            int bIdx = rng.RangeInt(0, map.BarrierCount);
            var barrier = map.Barriers[bIdx];
            Vector2 basePos = Vector2.Lerp(barrier.Start, barrier.End, rng.NextFloat());
            Vector2 offset = new Vector2(rng.Range(-25f, 25f), rng.Range(-25f, 25f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Tethered,
                VisualType = AbyssalVisual.ArmoredIsopod,
                Position = Vector2.Clamp(basePos + offset, new Vector2(-E), new Vector2(E)),
                Velocity = new Vector2(rng.Range(-2f, 2f), rng.Range(-2f, 2f)),
                MassResistance = rng.Range(2.5f, 4.5f),
                RelativeMass = rng.Range(2.0f, 3.8f),
                AnchorIndex = -1,
            };
        }

        // 6. Stinging Siphonophores in open pelagic pockets
        int siphCount = count >= 1000 ? 25 : Math.Min(4, count / 70);
        for (int s = 0; s < siphCount && i < count; s++, i++)
        {
            Vector2 pos = new Vector2(rng.Range(-0.85f * E, 0.85f * E), rng.Range(-0.85f * E, 0.85f * E));
            if (pos.LengthSquared() < 250f * 250f)
            {
                pos = Vector2.Normalize(pos.LengthSquared() > 1e-4f ? pos : Vector2.UnitX) * 320f;
            }
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Hazard,
                VisualType = AbyssalVisual.StingingSiphonophore,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f)),
                MassResistance = rng.Range(8.0f, 14.0f),
                RelativeMass = rng.Range(4.0f, 8.0f),
                AnchorIndex = -1,
            };
        }

        // 7. Remaining slots: Schooling Krill swarms along the trench spline
        int splineSegs = map.SplinePointCount - 1;
        while (i < count)
        {
            int seg = rng.RangeInt(0, splineSegs);
            Vector2 p0 = map.TrenchSpline[seg];
            Vector2 p1 = map.TrenchSpline[seg + 1];
            Vector2 tangent = p1 - p0;
            float tLen = tangent.Length();
            Vector2 tDir = tLen > 1e-4f ? tangent / tLen : Vector2.UnitX;
            Vector2 tNorm = new Vector2(-tDir.Y, tDir.X);

            float t = rng.NextFloat();
            Vector2 splinePoint = Vector2.Lerp(p0, p1, t);
            float lateral = rng.Range(-180f, 180f);
            Vector2 pos = Vector2.Clamp(splinePoint + tNorm * lateral, new Vector2(-E), new Vector2(E));

            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.SubThreshold,
                VisualType = AbyssalVisual.SchoolingKrill,
                Position = pos,
                Velocity = tDir * rng.Range(4f, 10f) + tNorm * rng.Range(-1.5f, 1.5f),
                MassResistance = rng.Range(0.05f, 0.40f),
                RelativeMass = rng.Range(0.08f, 0.25f),
                AnchorIndex = -1,
            };
            i++;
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
