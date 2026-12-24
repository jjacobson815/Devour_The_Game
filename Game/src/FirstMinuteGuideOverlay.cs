using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Short, non-blocking, reactive First-Minute Guide for Campaign Area 1.
/// Advances automatically as the player performs each core action (Move &amp; Devour -> Gravitational Lash ->
/// Blink / Rail Hurl -> Implosion / Draft -> Rupture Bio-Anchors) and can be skipped at any moment.
/// Positioned in the clear upper-left negative space (x=18..398, y=76..264) for zero overlap at 1280x720 and 1920x1080.
/// Zero heap allocations during steady-state physics/process ticks.
/// </summary>
public partial class FirstMinuteGuideOverlay : CanvasLayer
{
    private const int TotalSteps = 5;
    private const float FinalStepHoldSeconds = 9.0f;
    private const float CompletionFlashSeconds = 0.45f;
    /// <summary>Long enough to read a step that the player happens to finish at once.</summary>
    private const float MinStepSeconds = 2.5f;

    private static readonly string[] StepTitles =
    {
        "1 / 5  \u2022  MOVE & DEVOUR",
        "2 / 5  \u2022  STRIP ARMOR WITH LASH",
        "3 / 5  \u2022  BLINK OR RAIL HURL",
        "4 / 5  \u2022  IMPLOSION & MUTATIONS",
        "5 / 5  \u2022  BREACH THE 3 BIO-ANCHORS",
    };

    private readonly ControlBindings _controls;

    public FirstMinuteGuideOverlay(ControlBindings controls)
    {
        _controls = controls;
        controls.Changed += () => { if (_active) RefreshVisualText(); };
    }

    private string BodyForKeys(int step) => step switch
    {
        0 => _controls.SlotOf(SlotAction.MoveAttack) is >= 0 and var walk
            ? $"{Keys.LongLabel(_controls.KeyOf(walk))} the ground to move there, or steer with {_controls.MoveKeysLabel()}. Pull nearby shards into your event horizon to grow."
            : $"Steer with {_controls.MoveKeysLabel()} and pull nearby shards into your event horizon to grow.",
        1 => _controls.SlotOf(SlotAction.MoveAttack) is >= 0 and var attack
            ? $"{Keys.LongLabel(_controls.KeyOf(attack))} an enemy to walk up to it, yank it and shatter gold armor plates. Hold to keep attacking."
            : $"Aim with the mouse and press {_controls.LabelOf(SlotAction.Lash)} to yank enemies and shatter gold armor plates.",
        2 => $"Press {_controls.LabelOf(SlotAction.Blink)} to blink across chasms, or {_controls.LabelOf(SlotAction.RailHurl)} to launch orbiting matter as slugs.",
        3 => $"Press {_controls.LabelOf(SlotAction.Implosion)} to implode orbiting matter for burst mass. Pick upgrades live: click one or press 1 / 2 / 3.",
        _ => StepBodiesPad[4],
    };

    private static readonly string[] StepBodiesPad =
    {
        "Steer with Left Stick and pull nearby shards into your event horizon to grow.",
        "Aim with Right Stick and press RT to yank enemies and shatter gold armor plates.",
        "Press RB to blink across chasms, or LT to launch orbiting matter as slugs.",
        "Press LB to implode orbiting matter for burst mass. Pick upgrades live with D-Pad.",
        "Follow the gold diamonds on the top-right map. Rupture all 3 Bio-Anchors to open the East Seal.",
    };

    private static bool _skippedThisSession;

    private bool _built;
    private bool _active;
    private bool _usingController;
    private int _step;
    private float _stepElapsed;
    private bool _stepDone;
    private float _flashTimer;
    private bool _hasSpawnPos;
    private NumVec2 _spawnPos;
    private int _startConsumed;
    private int _startAnchors = 3;

    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private Label _bodyLabel = null!;
    private Label _statusLabel = null!;
    private Button _skipBtn = null!;
    private StyleBoxFlat _cardStyle = null!;

    public event Action? StepCompleted;
    public event Action? GuideSkipped;

    public bool IsGuideActive => _active && Visible;
    public static bool SkippedThisSession => _skippedThisSession;

    public override void _Ready()
    {
        Layer = 6;
        BuildIfNeeded();
        Visible = false;
    }

    public void BeginForRun(SimHost host, int playerId, bool usingController)
    {
        BuildIfNeeded();
        _usingController = usingController;
        if (_skippedThisSession || !host.IsCampaign || host.Singularities.Count <= playerId)
        {
            StopGuide();
            return;
        }

        var (arena, idx) = host.SlotOf(playerId);
        if (arena.TierIndex != 1)
        {
            StopGuide();
            return;
        }

        _spawnPos = arena.World.Attractors[idx].Position;
        _hasSpawnPos = true;
        _startConsumed = host.Singularities[playerId].ConsumedCount;
        _startAnchors = arena.BioAnchorsRemaining;
        _step = 0;
        _stepElapsed = 0f;
        _stepDone = false;
        _flashTimer = 0f;
        _active = true;
        RefreshVisualText();
        Visible = true;
    }

    public void StopGuide()
    {
        _active = false;
        Visible = false;
    }

    public void SkipGuide()
    {
        bool wasActive = _active;
        _skippedThisSession = true;
        StopGuide();
        if (wasActive) GuideSkipped?.Invoke();
    }

    public void SetControllerMode(bool controller)
    {
        if (_usingController == controller) return;
        _usingController = controller;
        if (_active) RefreshVisualText();
    }

    public void TickProgress(SimHost host, int playerId, float dt)
    {
        if (!_active || host.Singularities.Count <= playerId) return;
        var s = host.Singularities[playerId];
        var (arena, idx) = host.SlotOf(playerId);
        if (!host.IsCampaign || arena.TierIndex != 1 || !s.Alive)
        {
            StopGuide();
            return;
        }

        if (_flashTimer > 0f)
        {
            _flashTimer -= dt;
            if (_flashTimer <= 0f)
            {
                _flashTimer = 0f;
                _cardStyle.BorderColor = new Color(0.28f, 0.86f, 0.94f, 0.84f);
            }
        }

        _stepElapsed += dt;
        ref readonly var at = ref arena.World.Attractors[idx];
        bool completed = false;

        switch (_step)
        {
            case 0: // Move & Devour
                bool moved = _hasSpawnPos && NumVec2.DistanceSquared(at.Position, _spawnPos) >= 65f * 65f;
                bool ate = (s.ConsumedCount - _startConsumed) >= 2;
                completed = (moved && ate) || (s.ConsumedCount - _startConsumed) >= 5;
                break;

            case 1: // Lash / Armor Strip
                completed = s.LashCooldownTicks > 0 || HasEvent(arena.World, idx, PhysEventKind.ArmorStripped);
                break;

            case 2: // Blink or Rail Hurl
                completed = s.Cooldowns[0] > 0 || s.Cooldowns[2] > 0;
                break;

            case 3: // Implosion Pulse or Mutation Picked
                completed = s.Cooldowns[1] > 0 || s.MutationCount > 0 || _stepElapsed >= 14f;
                break;

            case 4: // Rupture Bio-Anchors
                completed = arena.BioAnchorsRemaining < _startAnchors || _stepElapsed >= FinalStepHoldSeconds;
                break;
        }

        _stepDone |= completed;
        if (!_stepDone || _stepElapsed < MinStepSeconds) return;

        _step++;
        _stepElapsed = 0f;
        _stepDone = false;
        StepCompleted?.Invoke();
        if (_step >= TotalSteps)
        {
            StopGuide();
            return;
        }

        _flashTimer = CompletionFlashSeconds;
        _cardStyle.BorderColor = new Color(0.32f, 0.98f, 0.66f, 1.00f);
        RefreshVisualText();
    }

    private static bool HasEvent(GravityWorld world, int attractorIdx, PhysEventKind kind)
    {
        for (int i = 0; i < world.EventCount; i++)
        {
            ref readonly var ev = ref world.Events[i];
            if (ev.AttractorIndex == attractorIdx && ev.Kind == kind) return true;
        }
        return false;
    }

    private void RefreshVisualText()
    {
        int clamped = Math.Clamp(_step, 0, TotalSteps - 1);
        _titleLabel.Text = StepTitles[clamped];
        _bodyLabel.Text = _usingController ? StepBodiesPad[clamped] : BodyForKeys(clamped);
        _statusLabel.Text = _usingController ? "BACK: Skip Guide  \u2022  START: Pause" : "F1: Skip Guide  \u2022  ESC: Menu";
        _skipBtn.Text = "Skip";
    }

    private void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;

        var root = new Control
        {
            Name = "FirstMinuteGuideRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.022f, 0.036f, 0.072f, 0.90f),
            BorderColor = new Color(0.28f, 0.86f, 0.94f, 0.84f),
            BorderWidthLeft = 4,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 10,
        };

        // Positioned in upper-left clear space: never overlaps Top-Left Cores, Top-Center Banner,
        // Top-Right Minimap, Bottom-Left Orb+Hotbar, or Lower-Center Draft Cards at 1280x720 or 1920x1080.
        _card = new PanelContainer
        {
            Name = "GuideCard",
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _card.AnchorLeft = 0f;
        _card.AnchorRight = 0f;
        _card.AnchorTop = 0f;
        _card.AnchorBottom = 0f;
        _card.OffsetLeft = 18f;
        _card.OffsetRight = 398f;
        _card.OffsetTop = 76f;
        _card.OffsetBottom = 258f;
        _card.AddThemeStyleboxOverride("panel", _cardStyle);
        root.AddChild(_card);

        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 16);
        pad.AddThemeConstantOverride("margin_right", 14);
        pad.AddThemeConstantOverride("margin_top", 12);
        pad.AddThemeConstantOverride("margin_bottom", 12);
        _card.AddChild(pad);

        var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 8);
        pad.AddChild(vbox);

        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        topRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(topRow);

        _titleLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 16);
        _titleLabel.AddThemeColorOverride("font_color", new Color(1.00f, 0.82f, 0.36f));
        _titleLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _titleLabel.AddThemeConstantOverride("outline_size", 3);
        topRow.AddChild(_titleLabel);

        _skipBtn = new Button
        {
            Name = "SkipGuideButton",
            Text = "Skip",
            CustomMinimumSize = new Vector2(64f, 28f),
            FocusMode = Control.FocusModeEnum.None,
        };
        _skipBtn.AddThemeFontSizeOverride("font_size", 13);
        var skipNorm = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.10f, 0.18f, 0.90f),
            BorderColor = new Color(0.40f, 0.72f, 0.92f, 0.75f),
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
        };
        skipNorm.SetBorderWidthAll(1);
        _skipBtn.AddThemeStyleboxOverride("normal", skipNorm);
        _skipBtn.AddThemeStyleboxOverride("hover", skipNorm);
        _skipBtn.AddThemeColorOverride("font_color", new Color(0.84f, 0.92f, 1.0f));
        _skipBtn.Pressed += SkipGuide;
        topRow.AddChild(_skipBtn);

        _bodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _bodyLabel.AddThemeFontSizeOverride("font_size", 15);
        _bodyLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.00f));
        _bodyLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _bodyLabel.AddThemeConstantOverride("outline_size", 3);
        vbox.AddChild(_bodyLabel);

        _statusLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _statusLabel.AddThemeFontSizeOverride("font_size", 12);
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.56f, 0.78f, 0.90f));
        vbox.AddChild(_statusLabel);
    }
}
