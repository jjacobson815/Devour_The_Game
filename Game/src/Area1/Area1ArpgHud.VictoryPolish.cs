using System;
using System.Text;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Presentation polish for the existing Campaign Victory end screen and Bio-Anchor objective counter.
/// Enhances <see cref="Area1ArpgHud"/> in place without creating a second end screen or touching draft card drawing.
/// </summary>
public partial class Area1ArpgHud
{
    private static bool _anchorLabelsFixed;
    private bool _victoryStyled;
    private bool _victoryStatsApplied;
    private Button? _victoryPlayAgainBtn;
    private Label? _victorySubtitleLabel;
    private Label? _victoryNextStepLabel;

    public bool IsVictoryOverlayVisible => _victoryOverlay != null && _victoryOverlay.Visible;

    /// <summary>
    /// Fixes the backwards Bio-Anchor remaining counter once per process so the banner climbs 0/3 -> 3/3 as anchors rupture.
    /// </summary>
    public static void EnsureAnchorObjectiveLabelsFixed()
    {
        if (_anchorLabelsFixed) return;
        _anchorLabelsFixed = true;
        if (AnchorObjectives.Length >= 4)
        {
            AnchorObjectives[3] = "RUPTURE BIO-ANCHORS: 0/3";
            AnchorObjectives[2] = "RUPTURE BIO-ANCHORS: 1/3";
            AnchorObjectives[1] = "RUPTURE BIO-ANCHORS: 2/3";
            AnchorObjectives[0] = "RUPTURE BIO-ANCHORS: 3/3";
        }
    }

    /// <summary>
    /// Called from <see cref="GameRoot"/> UI-flow update to style and populate the existing Victory overlay
    /// when it becomes visible, with full keyboard/gamepad focus and 1280x720 / 1920x1080 responsive sizing.
    /// </summary>
    public void SyncVictoryOverlayPolish()
    {
        EnsureAnchorObjectiveLabelsFixed();

        if (_victoryOverlay == null || !_victoryOverlay.Visible)
        {
            _victoryStatsApplied = false;
            return;
        }

        if (!_victoryStyled)
        {
            ApplyVictoryLivingTissueStyling();
        }

        if (!_victoryStatsApplied && _host != null && _host.Singularities.Count > _playerId)
        {
            _victoryStatsApplied = true;
            PopulateVictoryRunStats();
            _victoryPlayAgainBtn?.GrabFocus();
        }
    }

    private void ApplyVictoryLivingTissueStyling()
    {
        if (_victoryOverlay == null) return;
        _victoryStyled = true;

        if (_victoryOverlay is ColorRect backdrop)
        {
            backdrop.Color = new Color(0.012f, 0.018f, 0.044f, 0.84f);
        }

        PanelContainer? panel = null;
        VBoxContainer? vbox = null;
        foreach (var node in _victoryOverlay.FindChildren("*", "PanelContainer", true, false))
        {
            if (node is PanelContainer pc)
            {
                panel = pc;
                break;
            }
        }

        if (panel != null)
        {
            panel.CustomMinimumSize = new Vector2(760f, 440f);
            panel.AddThemeStyleboxOverride("panel", BuildVictoryPanelStyle());
            foreach (var node in panel.FindChildren("*", "VBoxContainer", true, false))
            {
                if (node is VBoxContainer vb)
                {
                    vbox = vb;
                    break;
                }
            }
        }

        if (_victoryTitleLabel != null)
        {
            _victoryTitleLabel.AddThemeFontSizeOverride("font_size", 30);
            _victoryTitleLabel.AddThemeColorOverride("font_color", new Color(0.42f, 0.96f, 0.98f));
            _victoryTitleLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
            _victoryTitleLabel.AddThemeConstantOverride("outline_size", 5);
        }

        if (vbox != null && _victorySubtitleLabel == null)
        {
            _victorySubtitleLabel = new Label
            {
                Name = "VictorySubtitleLabel",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            _victorySubtitleLabel.AddThemeFontSizeOverride("font_size", 18);
            _victorySubtitleLabel.AddThemeColorOverride("font_color", new Color(1.00f, 0.80f, 0.36f));
            _victorySubtitleLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
            _victorySubtitleLabel.AddThemeConstantOverride("outline_size", 3);
            vbox.AddChild(_victorySubtitleLabel);
            vbox.MoveChild(_victorySubtitleLabel, 1);

            _victoryNextStepLabel = new Label
            {
                Name = "VictoryNextStepLabel",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            _victoryNextStepLabel.AddThemeFontSizeOverride("font_size", 18);
            _victoryNextStepLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.96f));
            _victoryNextStepLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
            _victoryNextStepLabel.AddThemeConstantOverride("outline_size", 3);
            vbox.AddChild(_victoryNextStepLabel);
            // Place directly above the button row.
            vbox.MoveChild(_victoryNextStepLabel, Math.Max(0, vbox.GetChildCount() - 2));
        }

        if (_victoryStatsLabel != null)
        {
            _victoryStatsLabel.AddThemeFontSizeOverride("font_size", 20);
            _victoryStatsLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.00f));
            _victoryStatsLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
            _victoryStatsLabel.AddThemeConstantOverride("outline_size", 3);
            _victoryStatsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }

        foreach (var node in _victoryOverlay.FindChildren("*", "Button", true, false))
        {
            if (node is not Button btn) continue;
            bool isPrimary = btn.Text == "Play Again";
            if (isPrimary) _victoryPlayAgainBtn = btn;
            btn.CustomMinimumSize = new Vector2(260f, 52f);
            btn.FocusMode = Control.FocusModeEnum.All;
            btn.AddThemeFontSizeOverride("font_size", 20);
            StyleVictoryButton(btn, isPrimary);
        }
    }

    private void PopulateVictoryRunStats()
    {
        if (_host == null || _victoryStatsLabel == null) return;
        var s = _host.Singularities[_playerId];
        int clearedArea = _host.ClearedArea;
        float sec = _host.Tick / 60f;
        int mins = (int)(sec / 60f);
        float remSec = sec - mins * 60f;
        string archName = Defs.Archetypes[(int)s.Archetype].Name;
        int synergies = CountSynergies(s.SynergyFlags);

        if (_victoryTitleLabel != null)
        {
            _victoryTitleLabel.Text = clearedArea >= 2
                ? "CAMPAIGN VICTORY \u2014 ABYSSAL BIOSPHERE CLEARED"
                : "AREA 1 CLEARED \u2014 CELLULAR RIFT BREACHED";
        }

        if (_victorySubtitleLabel != null)
        {
            _victorySubtitleLabel.Text = clearedArea >= 2
                ? "Containment Drone devoured. The deep trench belongs to your singularity."
                : "Mitotic Guardian shattered and the East Rift stabilized.";
        }

        var sb = new StringBuilder(256);
        sb.Append($"Run Time: {mins:00}:{remSec:00.0}   |   Archetype: {archName}\n");
        sb.Append($"Level: {s.Level}   |   Matter Devoured: {s.ConsumedCount}   |   Respawns Left: {s.RespawnsLeft}\n");
        sb.Append($"Mutations: {s.MutationCount} (Synergies: {synergies})   |   Exotic Cores: {CountCores(s)}/3");
        _victoryStatsLabel.Text = sb.ToString();

        if (_victoryNextStepLabel != null)
        {
            _victoryNextStepLabel.Text = "Next Step: Press Play Again for an immediate run, or Return to Title to change Archetype, Seed, or try Classic 5-Tier Arena.";
        }
    }

    private static int CountSynergies(byte flags)
    {
        int n = 0;
        for (int i = 0; i < 5; i++)
            if ((flags & (1 << i)) != 0) n++;
        return n;
    }

    private static StyleBoxFlat BuildVictoryPanelStyle()
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.024f, 0.036f, 0.074f, 0.94f),
            BorderColor = new Color(0.28f, 0.88f, 0.96f, 0.88f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.65f),
            ShadowSize = 18,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }

    private static void StyleVictoryButton(Button btn, bool primary)
    {
        Color bgNorm = primary ? new Color(0.08f, 0.24f, 0.28f, 0.94f) : new Color(0.06f, 0.09f, 0.17f, 0.88f);
        Color brdNorm = primary ? new Color(0.32f, 0.94f, 0.78f, 0.90f) : new Color(0.32f, 0.62f, 0.88f, 0.65f);
        Color bgHov = primary ? new Color(0.12f, 0.34f, 0.38f, 0.98f) : new Color(0.10f, 0.17f, 0.30f, 0.96f);
        Color brdFocus = new Color(1.00f, 0.80f, 0.32f, 1.00f);

        btn.AddThemeStyleboxOverride("normal", MakeBtnBox(bgNorm, brdNorm));
        btn.AddThemeStyleboxOverride("hover", MakeBtnBox(bgHov, new Color(0.45f, 0.96f, 1.00f, 0.95f)));
        btn.AddThemeStyleboxOverride("pressed", MakeBtnBox(new Color(0.16f, 0.42f, 0.48f, 1.0f), brdFocus));
        btn.AddThemeStyleboxOverride("focus", MakeBtnBox(bgHov, brdFocus));
        btn.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.00f));
    }

    private static StyleBoxFlat MakeBtnBox(Color bg, Color border)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }
}
