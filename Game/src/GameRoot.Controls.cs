using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// Campaign mouse and keyboard controls. Every slot of the skill bar has a key and a skill, both chosen by the player.
/// A slot only counts as held after its key went down during play, so a click on a menu or a key held through a cutscene
/// never casts anything.
/// </summary>
public partial class GameRoot
{
    private readonly ClickCommander _clicks = new();
    private OptionsOverlay? _options;
    private SkillPickerOverlay? _skillPicker;
    private int _slotsHeld;

    public PlayerSettings Settings { get; private set; } = null!;
    public bool IsPickingSkill => _skillPicker != null && _skillPicker.Visible;

    private void InitSettings()
    {
        Settings = new PlayerSettings(DetectCliCaptureOrSmokeArgs() ? null : PlayerSettings.DefaultPath);
        Settings.ApplyDisplay();
        ApplySound();
        _area1Hud.BindControls(Settings.Controls);
    }

    private void ApplySound()
    {
        _audio.SetMasterVolume(Settings.Volume);
        _audio.SetMuted(Settings.Muted);
    }

    private void BuildControlOverlays()
    {
        _options = new OptionsOverlay(Settings) { Name = "OptionsOverlay" };
        AddChild(_options);
        _options.ButtonHovered += () => _audio?.PlayUiHover();
        _options.SoundChanged += () => { ApplySound(); _audio.PlayVolumePreview(); };
        _options.Closed += () =>
        {
            _audio?.PlayUiCancel();
            if (_runPaused && _host != null) _pauseOverlay?.ShowPause(_host, PlayerId, IsCampaignRun, _savedCampaignArea, _thisRunIsSaved);
        };

        _skillPicker = new SkillPickerOverlay(Settings.Controls) { Name = "SkillPickerOverlay" };
        AddChild(_skillPicker);
        _skillPicker.ButtonHovered += () => _audio?.PlayUiHover();
        _skillPicker.Picked += () => _audio?.PlayUiConfirm();
        _skillPicker.VisibilityChanged += () => _area1Hud.ShowSlotTips = !IsPickingSkill;
        _codex.VisibilityChanged += () => { if (_codex.Visible) ReleaseMouseControls(); };
    }

    private void OpenOptions()
    {
        _audio?.PlayUiClick();
        _pauseOverlay?.HidePause();
        _options?.ShowOptions(IsCampaignRun);
    }

    /// <summary>Escape, Start or B while paused: options go back to the menu, a question is dropped, and the menu resumes.</summary>
    private void GoBackInPauseMenu()
    {
        if (_options != null && _options.Visible) _options.Close();
        else if (_pauseOverlay == null || !_pauseOverlay.GoBack()) ResumeFromPause();
    }

    /// <summary>Forgets every held key, any press not yet acted on and any walk in progress.</summary>
    private void ReleaseMouseControls()
    {
        _skillLatch = 0;
        _draftPressed = 0;
        _slotsHeld = 0;
        _clicks.Cancel();
        _area1Hud.ShowWalkGoal = false;
        _area1Hud.HoveredEnemy = _area1Hud.ClickedEnemy = -1;
    }

    /// <summary>A click on an upgrade card takes it, and a click on a skill slot opens its choices.</summary>
    private bool TryClickHud(InputEventMouseButton e)
    {
        if (e.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return false;
        int card = e.ButtonIndex == MouseButton.Left ? _area1Hud.DraftCardAt(e.Position) : -1;
        if (card >= 0)
        {
            _draftPressed |= card == 0 ? InputCmd.BtnDraft1 : card == 1 ? InputCmd.BtnDraft2 : InputCmd.BtnDraft3;
            return true;
        }
        int slot = _area1Hud.SlotAt(e.Position);
        if (slot < 0 || _skillPicker == null) return false;
        ReleaseMouseControls();
        _audio?.PlayUiClick();
        _skillPicker.Open(slot, _area1Hud.SlotRect(slot));
        return true;
    }

    private bool TryPressSlot(InputEvent e)
    {
        int key = Keys.Pressed(e);
        if (key == 0) return false;
        for (int i = 0; i < ControlBindings.SlotCount; i++)
        {
            if (Settings.Controls.KeyOf(i) != key) continue;
            _slotsHeld |= 1 << i;
            var action = Settings.Controls.ActionOf(i);
            if (action is SlotAction.MoveAttack or SlotAction.Move) PressMouseMove(action == SlotAction.MoveAttack);
            else
            {
                _skillLatch |= ButtonOf(action);
                // A blink goes where the cursor is, and then stays there instead of walking back to an old click.
                if (action == SlotAction.Blink) _clicks.StopWalking(held: IsMoveHeld());
            }
            return true;
        }
        return false;
    }

    private void PressMouseMove(bool attacks)
    {
        var (arena, _) = _host.SlotOf(PlayerId);
        if (!TryGetCursor(out NumVec2 cursor)) return;
        int enemy = attacks ? _area1Hud.EnemyAt(arena, GetViewport().GetMousePosition(), cursor) : -1;
        // With Shift, or while the keys already steer, the click is purely an attack.
        if (attacks && (Input.IsKeyPressed(Key.Shift) || enemy < 0 && MoveKeys() != Vector2.Zero)) _clicks.PressStandStill(arena.World);
        else _clicks.Press(arena.World, cursor, enemy);
    }

    /// <summary>Drops keys that went up, then tells whether a move button is still down.</summary>
    private bool IsMoveHeld()
    {
        bool moving = false;
        for (int i = 0; i < ControlBindings.SlotCount; i++)
        {
            if ((_slotsHeld & (1 << i)) == 0) continue;
            if (!Keys.IsDown(Settings.Controls.KeyOf(i))) _slotsHeld &= ~(1 << i);
            else moving |= Settings.Controls.ActionOf(i) is SlotAction.MoveAttack or SlotAction.Move;
        }
        return moving;
    }

    /// <summary>One simulation tick of walking and attacking with the mouse.</summary>
    private ClickOrder StepMouseControls(bool steering)
    {
        var (arena, index) = _host.SlotOf(PlayerId);
        bool walking = IsMoveHeld(), attacks = Settings.Controls.SlotOf(SlotAction.MoveAttack) >= 0;

        NumVec2 cursor = default;
        bool pointing = !_area1Hud.IsControllerMode && TryGetCursor(out cursor);
        int hovered = pointing && attacks ? _area1Hud.EnemyAt(arena, GetViewport().GetMousePosition(), cursor) : -1;
        var order = _clicks.Step(arena, index, _host.Singularities[PlayerId], walking && pointing, cursor, hovered, steering);
        _area1Hud.HoveredEnemy = hovered;
        _area1Hud.ClickedEnemy = _clicks.TargetIndex;
        _area1Hud.ShowWalkGoal = _clicks.IsWalking && !walking;
        _area1Hud.WalkGoal = _clicks.Goal;
        return order;
    }

    /// <summary>Skills whose key is held and that are ready again. Blink needs a new press each time: repeating it could throw the player into danger.</summary>
    private ushort HeldSkills()
    {
        ushort buttons = 0;
        var s = _host.Singularities[PlayerId];
        for (int i = 0; i < ControlBindings.SlotCount; i++)
        {
            if ((_slotsHeld & (1 << i)) == 0) continue;
            var action = Settings.Controls.ActionOf(i);
            ushort button = ButtonOf(action);
            int cooldown = action switch
            {
                SlotAction.Lash => s.LashCooldownTicks,
                SlotAction.Implosion => s.Cooldowns[1],
                SlotAction.RailHurl => s.Cooldowns[2],
                SlotAction.Quasar => s.Cooldowns[3],
                _ => int.MaxValue,
            };
            if (button != 0 && ClickCommander.ReadyToPress(s, button, cooldown)) buttons |= button;
        }
        return buttons;
    }

    private static ushort ButtonOf(SlotAction action) => action switch
    {
        SlotAction.Lash => InputCmd.BtnLash,
        SlotAction.RailHurl => InputCmd.BtnOffensive,
        SlotAction.Blink => InputCmd.BtnMobility,
        SlotAction.Implosion => InputCmd.BtnPrimary,
        SlotAction.Quasar => InputCmd.BtnUltimate,
        _ => 0,
    };

    private Vector2 MoveKeys()
    {
        var c = Settings.Controls;
        float x = (Keys.IsDown(c.KeyOf(10)) ? 1f : 0f) - (Keys.IsDown(c.KeyOf(8)) ? 1f : 0f);
        float y = (Keys.IsDown(c.KeyOf(9)) ? 1f : 0f) - (Keys.IsDown(c.KeyOf(7)) ? 1f : 0f);
        return new Vector2(x, y).LimitLength();
    }

    /// <summary>The cursor on the map, in simulation units.</summary>
    private bool TryGetCursor(out NumVec2 point)
    {
        bool hit = TryGetMouseWorldPos(out Vector2 meters);
        point = new NumVec2(meters.X, meters.Y) / IsometricStadiumRenderer.SimToWorldScale;
        return hit;
    }
}
