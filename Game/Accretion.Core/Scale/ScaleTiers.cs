namespace Accretion.Core.Scale;

/// <summary>Static definition of the 5 continuous scale tiers.</summary>
public static class ScaleTiers
{
    public const int MinTier = 1;
    public const int MaxTier = 5;
    public const float WorldExtent = 1200f;
    public const float MinRadius = 1.0f;
    public const float MaxRadius = 10.0f;
    /// <summary>Orders of magnitude of mass covered by one tier (radius grows 10x over this band).</summary>
    public const double DecadesPerTier = 8.0;
    /// <summary>Log10 mass at which Tier 1 starts (radius = 1.0).</summary>
    public const double Tier1FloorLog10Mass = -15.0;
    public const int TierCount = 5;

    public static readonly string[] Names =
    {
        "",
        "Microscopic Cellular Matrix",
        "Abyssal Biosphere",
        "Terrestrial & Orbital Grid",
        "Planetary & Stellar System",
        "Galactic Endgame",
    };

    public static readonly string[] ApexNames =
    {
        "",
        "Mitotic Leviathan",
        "Abyssal Behemoth",
        "Planetary Aegis Grid",
        "Binary Pulsar Dreadnought",
        "The Great Attractor",
    };

    public static double FloorLog10Mass(int tier) => Tier1FloorLog10Mass + (tier - 1) * DecadesPerTier;

    public static bool IsValid(int tier) => tier >= MinTier && tier <= MaxTier;

    /// <summary>Tier 1-2 grant one Emergency Quantum Respawn; Tier 3+ is Sudden Death.</summary>
    public static bool HasGraceRespawn(int tier) => tier <= 2;
}
