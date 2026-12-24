using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// NEON-12 live player-feedback additions for the campaign HUD:
/// - Captured Orbit Ring count badge (zero allocations per frame)
/// - Last-life warning pill and tick-guarded respawn banner
/// - Boss armor-broken hint to use Rail Hurl or Quasar Lance
/// All new text stays at or above 14 px at 1280x720.
/// </summary>
public partial class Area1ArpgHud
{
    private const int OrbitLabelTableSize = 100;
    private const string OrbitOverflowLabel = "ORBIT: 99+";
    private const string LastLifeLabel = "LAST LIFE";
    private const string RespawnLastLifeLabel = "RECONSTITUTED \u2014 LAST LIFE!";
    private const string RespawnFallbackLabel = "RECONSTITUTED \u2014 RESPAWNED";
    private const string BossArmorBroken = "ARMOR BROKEN \u2014 HIT IT WITH";
    private const string BossArmorBrokenPad = "RAIL HURL (LT) OR QUASAR LANCE (Y)";
    private const float RespawnNoticeDuration = 3.25f;

    private static readonly string[] OrbitCountLabels = BuildOrbitCountLabels();
    private static readonly string[] RespawnNoticeLabels =
    {
        RespawnLastLifeLabel,
        "RECONSTITUTED \u2014 1 RESPAWN LEFT",
        "RECONSTITUTED \u2014 2 RESPAWNS LEFT",
        "RECONSTITUTED \u2014 3 RESPAWNS LEFT",
    };

    private static readonly Color ColLastLifeBg = new(0.28f, 0.04f, 0.06f, 0.92f);
    private static readonly Color ColLastLifeBorder = new(1.00f, 0.32f, 0.28f, 0.96f);
    private static readonly Color ColLastLifeText = new(1.00f, 0.84f, 0.62f, 0.98f);

    private string _bossArmorBrokenKeys = string.Empty;
    private uint _lastFeedbackTick = uint.MaxValue;
    private int _lastKnownRespawns = -1;
    private float _respawnNoticeTimer;
    private string _respawnNoticeText = string.Empty;

    private static string[] BuildOrbitCountLabels()
    {
        var table = new string[OrbitLabelTableSize];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = $"ORBIT: {i}";
        }
        return table;
    }

    /// <summary>Names the player's own keys. Rebuilt only when a key changes, so drawing allocates nothing.</summary>
    private void RefreshFeedbackKeys(ControlBindings bindings)
    {
        string? rail = bindings.SlotOf(SlotAction.RailHurl) < 0 ? null : $"RAIL HURL ({bindings.LabelOf(SlotAction.RailHurl).ToUpperInvariant()})";
        string? lance = bindings.SlotOf(SlotAction.Quasar) < 0 ? null : $"QUASAR LANCE ({bindings.LabelOf(SlotAction.Quasar).ToUpperInvariant()})";
        _bossArmorBrokenKeys = (rail, lance) switch
        {
            (null, null) => "RAIL HURL OR QUASAR LANCE \u2014 PUT ONE IN A SKILL SLOT",
            (null, _) => lance!,
            (_, null) => rail,
            _ => $"{rail} OR {lance}",
        };
    }

    private void ResetPlayerFeedbackState()
    {
        _lastFeedbackTick = uint.MaxValue;
        _lastKnownRespawns = -1;
        _respawnNoticeTimer = 0f;
        _respawnNoticeText = string.Empty;
    }

    private void AgePlayerFeedback(float dt)
    {
        if (_respawnNoticeTimer > 0f)
        {
            _respawnNoticeTimer = MathF.Max(0f, _respawnNoticeTimer - dt);
        }
    }

    /// <summary>
    /// Tracks respawn count transitions strictly on advancing simulation ticks
    /// so hit-stops or frozen frames cannot re-trigger notices.
    /// </summary>
    private void UpdatePlayerFeedbackState(Arena arena, Singularity s)
    {
        if (arena.Tick == _lastFeedbackTick) return;
        _lastFeedbackTick = arena.Tick;

        int current = s.RespawnsLeft;
        if (_lastKnownRespawns < 0)
        {
            _lastKnownRespawns = current;
            return;
        }

        if (current < _lastKnownRespawns)
        {
            _respawnNoticeText = (uint)current < (uint)RespawnNoticeLabels.Length
                ? RespawnNoticeLabels[current]
                : RespawnFallbackLabel;
            _respawnNoticeTimer = RespawnNoticeDuration;
        }
        _lastKnownRespawns = current;
    }

    private void DrawPlayerFeedback(
        Control c,
        Font font,
        Vector2 view,
        float sc,
        Arena arena,
        GravityWorld world,
        int attractorIdx,
        Singularity s)
    {
        float margin = 18f * sc;
        float orbDia = 108f * sc;
        int badgeFont = Math.Max(14, Mathf.RoundToInt(15f * sc));
        float pillH = MathF.Max(26f, 26f * sc);
        float pillY = view.Y - margin - orbDia - pillH - 10f * sc;

        // 1. Orbit ring count pill above the split orb
        int orbitCount = (uint)attractorIdx < (uint)world.AttractorCount
            ? Math.Max(0, world.Attractors[attractorIdx].OrbitCount)
            : 0;
        string orbitText = orbitCount < OrbitLabelTableSize ? OrbitCountLabels[orbitCount] : OrbitOverflowLabel;
        float orbitW = MathF.Max(110f, orbDia);
        Rect2 orbitRect = new(margin, pillY, orbitW, pillH);

        c.DrawRect(orbitRect, ColMetalDark, true);
        DrawBevel(c, orbitRect, orbitCount > 0 ? ColTextCyan : ColMetalBevelHi, ColMetalBevelLo);
        float baselineY = pillY + pillH * 0.5f + badgeFont * 0.36f;
        c.DrawStringOutline(font, new Vector2(orbitRect.Position.X, baselineY), orbitText, HorizontalAlignment.Center, (int)orbitW, badgeFont, 3, ColTextOutline);
        c.DrawString(font, new Vector2(orbitRect.Position.X, baselineY), orbitText, HorizontalAlignment.Center, (int)orbitW, badgeFont, orbitCount > 0 ? ColTextCyan : ColTextSilver);

        // 2. Persistent Last-Life pill when 0 respawns remain during an active run
        if ((s.RespawnsLeft <= 0 || !ScaleTiers.HasGraceRespawn(s.TierIndex)) && _host != null && _host.Outcome == MatchOutcome.Ongoing)
        {
            float pulse = 0.72f + 0.28f * MathF.Sin(_elapsed * 5.2f);
            float lifeW = MathF.Max(112f, 118f * sc);
            float lifeX = orbitRect.End.X + 8f * sc;
            Rect2 lifeRect = new(lifeX, pillY, lifeW, pillH);

            c.DrawRect(lifeRect, ColLastLifeBg, true);
            DrawBevel(c, lifeRect, new Color(ColLastLifeBorder.R, ColLastLifeBorder.G, ColLastLifeBorder.B, pulse), ColMetalBevelLo);
            c.DrawStringOutline(font, new Vector2(lifeRect.Position.X, baselineY), LastLifeLabel, HorizontalAlignment.Center, (int)lifeW, badgeFont, 3, ColTextOutline);
            c.DrawString(font, new Vector2(lifeRect.Position.X, baselineY), LastLifeLabel, HorizontalAlignment.Center, (int)lifeW, badgeFont, ColLastLifeText);
        }

        // 3. Fading respawn notice banner when the player just reconstituted
        if (_respawnNoticeTimer > 0f && !string.IsNullOrEmpty(_respawnNoticeText))
        {
            float elapsed = RespawnNoticeDuration - _respawnNoticeTimer;
            float alpha = Mathf.Clamp(elapsed / 0.22f, 0f, 1f) * Mathf.Clamp(_respawnNoticeTimer / 0.65f, 0f, 1f);
            int toastFont = Math.Max(16, Mathf.RoundToInt(20f * sc));
            float toastY = view.Y * 0.175f;
            var outline = new Color(ColTextOutline.R, ColTextOutline.G, ColTextOutline.B, 0.92f * alpha);
            var tint = s.RespawnsLeft <= 0
                ? new Color(1.00f, 0.48f, 0.36f, alpha)
                : new Color(1.00f, 0.86f, 0.42f, alpha);
            c.DrawStringOutline(font, new Vector2(0f, toastY), _respawnNoticeText, HorizontalAlignment.Center, view.X, toastFont, 5, outline);
            c.DrawString(font, new Vector2(0f, toastY), _respawnNoticeText, HorizontalAlignment.Center, view.X, toastFont, tint);
        }
    }

    private void DrawBossArmorBrokenHint(
        Control c,
        Font font,
        float cx,
        float barBottomY,
        float sc,
        Arena arena,
        GravityWorld world,
        string targetName)
    {
        if (!IsVulnerableBossTarget(arena, world, targetName)) return;

        string hint = _useControllerGlyphs ? BossArmorBrokenPad : _bossArmorBrokenKeys;
        int hintFs = Math.Max(14, Mathf.RoundToInt(15f * sc));
        float hintW = 1000f * sc; // The longest pair of key names, about 520 px at 14 px, fits the 680 px this is at 1280x720.
        float hintY = barBottomY + 18f * sc;
        float pulse = 0.82f + 0.18f * MathF.Sin(_elapsed * 4.5f);
        var tint = new Color(ColTextCyan.R, ColTextCyan.G, ColTextCyan.B, pulse);

        c.DrawStringOutline(font, new Vector2(cx - hintW * 0.5f, hintY), BossArmorBroken, HorizontalAlignment.Center, (int)hintW, hintFs, 4, ColTextOutline);
        c.DrawString(font, new Vector2(cx - hintW * 0.5f, hintY), BossArmorBroken, HorizontalAlignment.Center, (int)hintW, hintFs, tint);
        hintY += hintFs * 1.3f;
        c.DrawStringOutline(font, new Vector2(cx - hintW * 0.5f, hintY), hint, HorizontalAlignment.Center, (int)hintW, hintFs, 4, ColTextOutline);
        c.DrawString(font, new Vector2(cx - hintW * 0.5f, hintY), hint, HorizontalAlignment.Center, (int)hintW, hintFs, tint);
    }

    private static bool IsVulnerableBossTarget(Arena arena, GravityWorld world, string targetName)
    {
        if (arena.Abyss != null)
        {
            // Do not show Rail/Lance hint while Behemoth is still locked behind Feed stage or once Drone core is cracked.
            if (arena.AbyssStage == Area2Stage.Feed) return false;
            if (arena.AbyssStage == Area2Stage.DestroyDrone && arena.Abyss.BossIntegrity <= 0f) return false;
            return targetName == BehemothName || targetName == DroneName;
        }

        return arena.Stage == Area1Stage.HeartUnlocked && targetName == "MITOTIC LEVIATHAN";
    }
}
