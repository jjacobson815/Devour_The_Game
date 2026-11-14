using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Accretion.Core.Scale;

/// <summary>
/// Composite scale-rebased state: tier + normalized local position + 64-bit log10 mass.
/// Radius is always derived from the mass (never accumulated), so no drift occurs.
/// </summary>
public struct CompositeCoord
{
    public int TierIndex;
    public Vector2 LocalPos;
    public double Log10Mass;

    public CompositeCoord(int tier, Vector2 pos, double log10Mass)
    {
        TierIndex = tier;
        LocalPos = pos;
        Log10Mass = log10Mass;
        ScaleRebaser.Normalize(ref this);
    }

    public readonly float Radius => ScaleRebaser.RadiusFor(TierIndex, Log10Mass);
}

public static class ScaleRebaser
{
    /// <summary>Exact decimal power-of-ten table for cross-tier projection (computed in double).</summary>
    private static readonly double[] Pow10 = { 1e0, 1e-1, 1e-2, 1e-3, 1e-4, 1e-5 };

    /// <summary>Radius in [1,10] world units for the tier given the total mass.</summary>
    public static float RadiusFor(int tier, double log10Mass)
    {
        Debug.Assert(ScaleTiers.IsValid(tier), "Invalid tier in RadiusFor.");
        Debug.Assert(double.IsFinite(log10Mass), "Non-finite log10Mass in RadiusFor.");
        if (!double.IsFinite(log10Mass)) return ScaleTiers.MinRadius;
        double e = (log10Mass - ScaleTiers.FloorLog10Mass(tier)) / ScaleTiers.DecadesPerTier;
        return Math.Clamp((float)Math.Pow(10.0, e), ScaleTiers.MinRadius, ScaleTiers.MaxRadius);
    }

    /// <summary>Normalized progress within <paramref name="tier"/> (1.0 = next tier floor).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float ProgressInTier(int tier, double log10Mass)
    {
        if (!double.IsFinite(log10Mass)) return 0f;
        return (float)((log10Mass - ScaleTiers.FloorLog10Mass(tier)) / ScaleTiers.DecadesPerTier);
    }

    /// <summary>Tier implied purely by mass (clamped to 1..5).</summary>
    public static int TierForMass(double log10Mass)
    {
        Debug.Assert(double.IsFinite(log10Mass), "Non-finite log10Mass in TierForMass.");
        if (!double.IsFinite(log10Mass)) return ScaleTiers.MinTier;
        int t = 1 + (int)Math.Floor((log10Mass - ScaleTiers.Tier1FloorLog10Mass) / ScaleTiers.DecadesPerTier);
        return Math.Clamp(t, ScaleTiers.MinTier, ScaleTiers.MaxTier);
    }

    /// <summary>Adds linear mass (expressed as log10 of the delta) in the log domain: log10(10^a + 10^b).</summary>
    public static double AddLog10(double a, double b)
    {
        double hi = Math.Max(a, b), lo = Math.Min(a, b);
        return hi + Math.Log10(1.0 + Math.Pow(10.0, lo - hi));
    }

    /// <summary>Subtracts mass in the log domain (b must be &lt; a); returns -inf-safe floor.</summary>
    public static double SubLog10(double a, double b)
    {
        if (b >= a) return ScaleTiers.Tier1FloorLog10Mass;
        return a + Math.Log10(1.0 - Math.Pow(10.0, b - a));
    }

    /// <summary>
    /// Ascends tier(s) while the mass-derived tier exceeds the current one.
    /// Each ascension maps LocalPos *= 0.1f (radius 10 -> 1). Returns tiers ascended.
    /// </summary>
    public static int Normalize(ref CompositeCoord c)
    {
        int start = c.TierIndex;
        if (c.TierIndex < ScaleTiers.MinTier) c.TierIndex = ScaleTiers.MinTier;
        int target = TierForMass(c.Log10Mass);
        while (c.TierIndex < target)
        {
            c.TierIndex++;
            c.LocalPos *= 0.1f;
        }
        return c.TierIndex - start;
    }

    /// <summary>Projects a local position from <paramref name="fromTier"/> space to <paramref name="toTier"/> space.</summary>
    public static Vector2 ProjectPosition(Vector2 pos, int fromTier, int toTier)
    {
        Debug.Assert(ScaleTiers.IsValid(fromTier) && ScaleTiers.IsValid(toTier), "Invalid tier in ProjectPosition.");
        int d = Math.Clamp(toTier - fromTier, -5, 5);
        if (d == 0) return pos;
        double f = d > 0 ? Pow10[d] : Math.Round(1.0 / Pow10[-d]);
        return new Vector2((float)(pos.X * f), (float)(pos.Y * f));
    }

    /// <summary>Scale factor applied to a prior tier's layer when rendered relative to the active tier (0.1^k).</summary>
    public static float BackgroundScale(int activeTier, int layerTier)
        => (float)Pow10[Math.Clamp(activeTier - layerTier, 0, 5)];

    /// <summary>Z-depth (negative = further away) for a background layer tier.</summary>
    public static float BackgroundDepth(int activeTier, int layerTier, float spacing = 400f)
        => -Math.Max(0, activeTier - layerTier) * spacing;
}
