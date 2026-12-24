using System;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// The menu behind Escape: resume, options, codex, restart, title and exit. Whatever throws the run away asks first.
/// Works with mouse, keyboard and gamepad. No work per frame.
/// </summary>
public partial class PauseOverlay : CanvasLayer
{
    public event Action? ResumeRequested;
    public event Action? OptionsRequested;
    public event Action? RestartRunRequested;
    public event Action? OpenCodexRequested;
    public event Action? ReturnToTitleRequested;
    public event Action? ExitGameRequested;
    public event Action? ButtonHovered;

    private bool _built;
    private bool _campaign = true;
    private Label _title = null!;
    private Label _runInfo = null!;
    private VBoxContainer _menu = null!;
    private VBoxContainer _confirm = null!;
    private Label _confirmText = null!;
    private Button _confirmYes = null!;
    private Button _confirmNo = null!;
    private Button _resume = null!;
    private Button? _askedFrom;
    private Action? _confirmed;

    public override void _Ready()
    {
        Layer = 15;
        BuildIfNeeded();
        Visible = false;
    }

    public void ShowPause(SimHost host, int playerId, bool isCampaign)
    {
        BuildIfNeeded();
        _campaign = isCampaign;
        if (host.Singularities.Count > playerId)
        {
            var s = host.Singularities[playerId];
            uint sec = host.Tick / 60;
            string area = isCampaign
                ? (s.TierIndex <= 1 ? "Area 1: Cellular Matrix" : "Area 2: Abyssal Biosphere")
                : $"Tier {s.TierIndex}: {ScaleTiers.Names[Math.Clamp(s.TierIndex, 1, ScaleTiers.MaxTier)]}";
            _runInfo.Text = $"{area}  \u2022  {sec / 60:00}:{sec % 60:00}  \u2022  Lv {s.Level}  \u2022  Respawns Left: {s.RespawnsLeft}";
        }
        else _runInfo.Text = "";
        ShowMenu(_resume);
        Visible = true;
        _resume.GrabFocus();
    }

    public void HidePause() => Visible = false;

    /// <summary>Escape or B inside the menu. True when it only closed the question, so the menu stays open.</summary>
    public bool GoBack()
    {
        if (!_confirm.Visible) return false;
        ShowMenu(_askedFrom ?? _resume);
        return true;
    }

    private void Ask(Button from, string question, string yes, Action confirmed)
    {
        _askedFrom = from;
        _confirmed = confirmed;
        _confirmText.Text = _campaign ? question + "\nProgress in this run is not saved." : question;
        _confirmYes.Text = yes;
        _title.Text = "ARE YOU SURE?";
        _menu.Visible = false;
        _confirm.Visible = true;
        _confirmNo.GrabFocus();
    }

    private void ShowMenu(Button focus)
    {
        _title.Text = "PAUSED";
        _confirm.Visible = false;
        _menu.Visible = true;
        if (Visible) focus.GrabFocus();
    }

    private void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;
        void Hover() => ButtonHovered?.Invoke();

        var column = MenuStyle.CenteredPanel(this, 560f, out _);
        var header = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        header.AddThemeConstantOverride("separation", 14);
        column.AddChild(header);
        header.AddChild(new SingularityEmblemControl { CustomMinimumSize = new Vector2(40f, 40f) });
        header.AddChild(_title = MenuStyle.Label("PAUSED", 32, MenuStyle.Cyan));
        column.AddChild(_runInfo = MenuStyle.Label("", 18, MenuStyle.Gold, centered: true));

        _menu = new VBoxContainer();
        _menu.AddThemeConstantOverride("separation", 12);
        column.AddChild(_menu);

        Button Add(string text, Action<Button> pressed, bool primary = false)
        {
            Button b = null!;
            b = MenuStyle.Button(text, 400f, () => pressed(b), Hover, primary);
            _menu.AddChild(b);
            return b;
        }
        _resume = Add("Resume", _ => ResumeRequested?.Invoke(), primary: true);
        Add("Options", _ => OptionsRequested?.Invoke());
        Add("Cosmic Codex", _ => OpenCodexRequested?.Invoke());
        Add("Restart Run", b => Ask(b, "Start this run again from the beginning?", "Restart", () => RestartRunRequested?.Invoke()));
        Add("Return to Title", b => Ask(b, "Leave this run and go to the title screen?", "Leave Run", () => ReturnToTitleRequested?.Invoke()));
        Add("Exit Game", b => Ask(b, "Close the game?", "Exit", () => ExitGameRequested?.Invoke()));
        _menu.AddChild(MenuStyle.Label("ESC / Start / B to Resume", 14, MenuStyle.Quiet, centered: true));

        _confirm = new VBoxContainer { Visible = false };
        _confirm.AddThemeConstantOverride("separation", 20);
        column.AddChild(_confirm);
        _confirm.AddChild(_confirmText = MenuStyle.Label("", 20, MenuStyle.Text, centered: true));
        var answers = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        answers.AddThemeConstantOverride("separation", 16);
        _confirm.AddChild(answers);
        answers.AddChild(_confirmNo = MenuStyle.Button("Cancel", 200f, () => GoBack(), Hover, primary: true));
        answers.AddChild(_confirmYes = MenuStyle.Button("Yes", 200f, () => _confirmed?.Invoke(), Hover));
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
