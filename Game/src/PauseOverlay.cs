using System;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// In-run Pause Screen matching the living-tissue and black-hole look.
/// Supports keyboard, mouse, and gamepad navigation at 1280x720 and 1920x1080,
/// live master volume and mute controls, run telemetry, and Campaign/Classic control reference.
/// Zero per-frame heap allocations.
/// </summary>
public partial class PauseOverlay : CanvasLayer
{
    public event Action? ResumeRequested;
    public event Action? RestartRunRequested;
    public event Action? OpenCodexRequested;
    public event Action? ReturnToTitleRequested;
    public event Action<float>? MasterVolumeChanged;
    public event Action<bool>? MasterMuteChanged;
    public event Action? ButtonHovered;

    private bool _built;
    private bool _usingController;
    private float _masterVolume = 1.00f; // Full volume is how the game sounded before this screen existed.
    private bool _muted;

    private Label _runInfoLabel = null!;
    private Label _controlsLabel = null!;
    private Label _volumeValueLabel = null!;
    private HSlider _volumeSlider = null!;
    private Button _muteBtn = null!;
    private Button _resumeBtn = null!;

    public float MasterVolume => _masterVolume;
    public bool IsMuted => _muted;

    public override void _Ready()
    {
        Layer = 15;
        BuildIfNeeded();
        Visible = false;
    }

    public void SetControllerMode(bool controller)
    {
        if (_usingController == controller) return;
        _usingController = controller;
        if (Visible) UpdateControlsText(_lastCampaignMode);
    }

    private bool _lastCampaignMode = true;

    public void ShowPause(SimHost host, int playerId, bool isCampaign, bool usingController)
    {
        BuildIfNeeded();
        _lastCampaignMode = isCampaign;
        _usingController = usingController;

        if (host.Singularities.Count > playerId)
        {
            var s = host.Singularities[playerId];
            float sec = host.Tick / 60f;
            int mins = (int)(sec / 60f);
            float rem = sec - mins * 60f;
            int clampedTier = Math.Clamp(s.TierIndex, 1, ScaleTiers.MaxTier);
            string areaTitle = isCampaign
                ? (s.TierIndex <= 1 ? "Area 1: Cellular Matrix" : "Area 2: Abyssal Biosphere")
                : $"Tier {s.TierIndex}: {ScaleTiers.Names[clampedTier]}";
            _runInfoLabel.Text = $"{areaTitle}  \u2022  {mins:00}:{rem:00}  \u2022  Lv {s.Level}  \u2022  Respawns Left: {s.RespawnsLeft}";
        }
        else
        {
            _runInfoLabel.Text = "Simulation Paused";
        }

        UpdateControlsText(isCampaign);
        SyncAudioControlsVisual();
        Visible = true;
        LinkAudioFocus();
        _resumeBtn.GrabFocus();
    }

    /// <summary>The slider is thin and keeps Left/Right for itself, so automatic focus never reaches it. Resume, Up: volume, Up: mute.</summary>
    private void LinkAudioFocus()
    {
        _resumeBtn.FocusNeighborTop = _volumeSlider.GetPath();
        _volumeSlider.FocusNeighborTop = _muteBtn.GetPath();
        _volumeSlider.FocusNeighborBottom = _resumeBtn.GetPath();
        _muteBtn.FocusNeighborLeft = _volumeSlider.GetPath();
        _muteBtn.FocusNeighborBottom = _resumeBtn.GetPath();
    }

    public void HidePause()
    {
        Visible = false;
    }

    public void SetAudioState(float linearVolume, bool muted)
    {
        _masterVolume = Mathf.Clamp(linearVolume, 0f, 1f);
        _muted = muted;
        ApplyBusAudio();
        if (_built) SyncAudioControlsVisual();
    }

    private void UpdateControlsText(bool isCampaign)
    {
        if (isCampaign)
        {
            _controlsLabel.Text = _usingController
                ? "Move: Left Stick  \u2022  Aim: Right Stick  \u2022  Lash: RT  \u2022  Rail Hurl: LT\nBlink: RB  \u2022  Implosion Pulse: LB  \u2022  Quasar Lance: Y  \u2022  Draft: D-Pad \u25C4 / \u25B2 / \u25BA"
                : "Move: WASD  \u2022  Aim: Mouse  \u2022  Lash: LMB  \u2022  Rail Hurl: RMB\nBlink: Space  \u2022  Implosion Pulse: Q  \u2022  Quasar Lance: R\nDraft: 1 / 2 / 3  \u2022  Codex: Tab";
        }
        else
        {
            _controlsLabel.Text = _usingController
                ? "Move: Left Stick  \u2022  Aim: Right Stick  \u2022  Blink: LB  \u2022  Surge: RB\nRail Slingshot: LT  \u2022  Quasar Jet: RT  \u2022  Draft: D-Pad \u25C4 / \u25B2 / \u25BA"
                : "Move: Click / Hold LMB  \u2022  Blink: Q  \u2022  Implosion: W  \u2022  Rail Hurl: E  \u2022  Quasar: R\nDraft: 1 / 2 / 3  \u2022  Codex: Tab  \u2022  Draft Slow-Mo: F7  \u2022  Auto-Draft: F8";
        }
    }

    private void SyncAudioControlsVisual()
    {
        _volumeSlider.SetValueNoSignal(_masterVolume * 100.0);
        int pct = Mathf.RoundToInt(_masterVolume * 100f);
        _volumeValueLabel.Text = _muted ? "MUTED" : $"{pct}%";
        _muteBtn.Text = _muted ? "Unmute Audio" : "Mute Audio";
    }

    private void ApplyBusAudio()
    {
        if (AudioServer.GetBusCount() <= 0) return;
        AudioServer.SetBusMute(0, _muted || _masterVolume <= 0.001f);
        float db = _masterVolume <= 0.001f ? -80f : Mathf.LinearToDb(_masterVolume);
        AudioServer.SetBusVolumeDb(0, db);
    }

    private void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;

        var backdrop = new ColorRect
        {
            Name = "PauseBackdrop",
            Color = new Color(0.012f, 0.018f, 0.044f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);

        var panel = new PanelContainer
        {
            Name = "PausePanel",
            CustomMinimumSize = new Vector2(740f, 520f),
        };
        panel.AddThemeStyleboxOverride("panel", BuildPanelStyle());
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 36);
        margin.AddThemeConstantOverride("margin_right", 36);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 16);
        margin.AddChild(vbox);

        // Header + emblem
        var headerRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        headerRow.AddThemeConstantOverride("separation", 14);
        vbox.AddChild(headerRow);

        var emblem = new SingularityEmblemControl { CustomMinimumSize = new Vector2(40f, 40f) };
        headerRow.AddChild(emblem);

        var title = MakeLabel("PAUSED", 32, new Color(0.42f, 0.96f, 0.98f));
        headerRow.AddChild(title);

        _runInfoLabel = MakeLabel("", 18, new Color(1.00f, 0.82f, 0.38f));
        _runInfoLabel.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_runInfoLabel);

        // Controls card
        var ctrlPanel = new PanelContainer();
        ctrlPanel.AddThemeStyleboxOverride("panel", BuildSubCardStyle());
        vbox.AddChild(ctrlPanel);

        var ctrlPad = new MarginContainer();
        ctrlPad.AddThemeConstantOverride("margin_left", 16);
        ctrlPad.AddThemeConstantOverride("margin_right", 16);
        ctrlPad.AddThemeConstantOverride("margin_top", 10);
        ctrlPad.AddThemeConstantOverride("margin_bottom", 10);
        ctrlPanel.AddChild(ctrlPad);

        _controlsLabel = MakeLabel("", 16, new Color(0.86f, 0.93f, 0.98f));
        _controlsLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _controlsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ctrlPad.AddChild(_controlsLabel);

        // Audio bar: Master Volume + Mute
        var audioPanel = new PanelContainer();
        audioPanel.AddThemeStyleboxOverride("panel", BuildSubCardStyle());
        vbox.AddChild(audioPanel);

        var audioPad = new MarginContainer();
        audioPad.AddThemeConstantOverride("margin_left", 16);
        audioPad.AddThemeConstantOverride("margin_right", 16);
        audioPad.AddThemeConstantOverride("margin_top", 10);
        audioPad.AddThemeConstantOverride("margin_bottom", 10);
        audioPanel.AddChild(audioPad);

        var audioRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        audioRow.AddThemeConstantOverride("separation", 14);
        audioPad.AddChild(audioRow);

        audioRow.AddChild(MakeLabel("Master Volume", 18, new Color(0.88f, 0.94f, 1.0f)));

        _volumeSlider = new HSlider
        {
            MinValue = 0,
            MaxValue = 100,
            Step = 5,
            Value = _masterVolume * 100.0,
            CustomMinimumSize = new Vector2(210f, 28f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.All,
        };
        _volumeSlider.ValueChanged += val =>
        {
            _masterVolume = (float)(val / 100.0);
            if (_muted && _masterVolume > 0.01f) _muted = false;
            ApplyBusAudio();
            SyncAudioControlsVisual();
            MasterVolumeChanged?.Invoke(_masterVolume);
            MasterMuteChanged?.Invoke(_muted);
        };
        audioRow.AddChild(_volumeSlider);

        _volumeValueLabel = MakeLabel("100%", 18, new Color(0.42f, 0.96f, 0.98f));
        _volumeValueLabel.CustomMinimumSize = new Vector2(68f, 0f);
        _volumeValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
        audioRow.AddChild(_volumeValueLabel);

        _muteBtn = MakeButton("Mute Audio", 165f, primary: false);
        _muteBtn.Pressed += () =>
        {
            _muted = !_muted;
            ApplyBusAudio();
            SyncAudioControlsVisual();
            MasterMuteChanged?.Invoke(_muted);
        };
        audioRow.AddChild(_muteBtn);

        // Primary action buttons
        var btnCol = new VBoxContainer();
        btnCol.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(btnCol);

        _resumeBtn = MakeButton("Resume", 420f, primary: true);
        _resumeBtn.Pressed += () => ResumeRequested?.Invoke();
        btnCol.AddChild(_resumeBtn);

        var midRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        midRow.AddThemeConstantOverride("separation", 16);
        btnCol.AddChild(midRow);

        var restartBtn = MakeButton("Restart Run", 250f, primary: false);
        restartBtn.Pressed += () => RestartRunRequested?.Invoke();
        midRow.AddChild(restartBtn);

        var codexBtn = MakeButton("Cosmic Codex", 250f, primary: false);
        codexBtn.Pressed += () => OpenCodexRequested?.Invoke();
        midRow.AddChild(codexBtn);

        var titleBtn = MakeButton("Return to Title", 420f, primary: false);
        titleBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        btnCol.AddChild(titleBtn);

        var hint = MakeLabel("ESC / Start / B to Resume", 14, new Color(0.62f, 0.76f, 0.88f));
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(hint);

        ApplyBusAudio();
    }

    private static Label MakeLabel(string text, int size, Color color)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 3);
        return l;
    }

    private Button MakeButton(string text, float minWidth, bool primary)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(minWidth, 48f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.All,
        };
        b.AddThemeFontSizeOverride("font_size", 20);
        Color bgNorm = primary ? new Color(0.08f, 0.24f, 0.28f, 0.94f) : new Color(0.05f, 0.08f, 0.16f, 0.88f);
        Color brdNorm = primary ? new Color(0.32f, 0.94f, 0.78f, 0.92f) : new Color(0.32f, 0.62f, 0.88f, 0.65f);
        Color bgHov = primary ? new Color(0.12f, 0.34f, 0.38f, 0.98f) : new Color(0.10f, 0.16f, 0.28f, 0.96f);
        Color brdFocus = new Color(1.00f, 0.80f, 0.32f, 1.00f);

        b.AddThemeStyleboxOverride("normal", BuildBtnStyle(bgNorm, brdNorm));
        b.AddThemeStyleboxOverride("hover", BuildBtnStyle(bgHov, new Color(0.45f, 0.96f, 1.00f, 0.95f)));
        b.AddThemeStyleboxOverride("pressed", BuildBtnStyle(new Color(0.16f, 0.42f, 0.48f, 1.0f), brdFocus));
        b.AddThemeStyleboxOverride("focus", BuildBtnStyle(bgHov, brdFocus));
        b.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.00f));
        b.MouseEntered += () => { if (Visible) ButtonHovered?.Invoke(); };
        b.FocusEntered += () => { if (Visible) ButtonHovered?.Invoke(); };
        return b;
    }

    private static StyleBoxFlat BuildPanelStyle()
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.024f, 0.036f, 0.074f, 0.94f),
            BorderColor = new Color(0.28f, 0.86f, 0.94f, 0.86f),
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ShadowColor = new Color(0f, 0f, 0f, 0.65f),
            ShadowSize = 18,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }

    private static StyleBoxFlat BuildSubCardStyle()
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.016f, 0.026f, 0.056f, 0.88f),
            BorderColor = new Color(0.56f, 0.30f, 0.88f, 0.55f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };
        sb.SetBorderWidthAll(1);
        return sb;
    }

    private static StyleBoxFlat BuildBtnStyle(Color bg, Color border)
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

    /// <summary>Compact zero-allocation black-hole and accretion-ring vector emblem.</summary>
    private sealed partial class SingularityEmblemControl : Control
    {
        public override void _Draw()
        {
            Vector2 c = Size * 0.5f;
            float r = MathF.Min(Size.X, Size.Y) * 0.44f;
            DrawArc(c, r, 0.2f, Mathf.Pi * 1.45f, 24, new Color(0.24f, 0.88f, 0.96f, 0.92f), 2.4f, true);
            DrawArc(c, r * 0.84f, Mathf.Pi * 0.7f, Mathf.Pi * 2.1f, 24, new Color(0.68f, 0.34f, 0.98f, 0.85f), 2.0f, true);
            DrawCircle(c, r * 0.52f, Colors.Black);
            DrawArc(c, r * 0.56f, 0f, Mathf.Tau, 24, new Color(1.00f, 0.84f, 0.40f, 0.96f), 1.8f, true);
        }
    }
}
