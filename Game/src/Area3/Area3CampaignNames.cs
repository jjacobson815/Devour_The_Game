using System;
using Accretion.Core.Scale;

namespace Accretion.Game;

/// <summary>
/// Shared campaign area titles, victory copy, and loss summaries for Areas 1–3.
/// Used by victory, loss, and (once Claude applies the 1-line hook) pause screens.
/// </summary>
public static class Area3CampaignNames
{
    public static string CampaignAreaName(int tierIndex) => tierIndex switch
    {
        <= 1 => "Area 1: Cellular Matrix",
        2 => "Area 2: Abyssal Biosphere",
        3 => "Area 3: Orbital Defense Grid",
        _ => $"Tier {tierIndex}: {ScaleTiers.Names[Math.Clamp(tierIndex, 1, ScaleTiers.MaxTier)]}",
    };

    public static string CampaignLossSubtitle(int tierIndex) => tierIndex switch
    {
        <= 1 => "Your mass fell below critical stability in the Cellular Matrix.",
        2 => "Your mass fell below critical stability in the Abyssal Biosphere.",
        3 => "Your mass fell below critical stability in the Orbital Defense Grid (Sudden Death — no second life).",
        _ => "Your singularity collapsed below the critical mass horizon.",
    };

    public static string CampaignVictoryTitle(int clearedArea) => clearedArea switch
    {
        >= 3 => "CAMPAIGN VICTORY \u2014 ORBITAL DEFENSE GRID CLEARED",
        2 => "CAMPAIGN VICTORY \u2014 ABYSSAL BIOSPHERE CLEARED",
        _ => "AREA 1 CLEARED \u2014 CELLULAR RIFT BREACHED",
    };

    public static string CampaignVictorySubtitle(int clearedArea) => clearedArea switch
    {
        >= 3 => "Orbital Core Reactor devoured. The defense grid belongs to your singularity.",
        2 => "Containment Drone devoured. The deep trench belongs to your singularity.",
        _ => "Mitotic Leviathan shattered and the East Rift stabilized.",
    };

    public static string CampaignLossTip(int tierIndex) => tierIndex switch
    {
        >= 3 => "Tip: Chain 5 Capacitor Clusters for Overcharge Surge, devour Magnetic Pylons for Flux Shield, and back outside the pulse/EMP rings.",
        2 => "Tip: Feed on Krill & Vent Pyrite until 45% mass, use Rail Hurl & Quasar Lance on the boss, and Blink out of pulls.",
        _ => "Tip: Strip gold armor with Lash or Rail Hurl before closing in, and collect glowing debris orbs after a Shed Hit.",
    };
}
