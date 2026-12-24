using System;
using Godot;
using Accretion.Core.Sim;
using Accretion.Game.States;

namespace Accretion.Game;

/// <summary>
/// Wires the Pause Screen, First-Minute Guide, Codex pause gate, and Victory screen freeze/polish
/// into <see cref="GameRoot"/> without modifying <c>GameRoot.cs</c>.
/// </summary>
public partial class GameRoot
{
    private PauseOverlay? _pauseOverlay;
    private FirstMinuteGuideOverlay? _guideOverlay;
    private SimHost? _uiFlowBoundHost;
    private bool _runPaused;
    private bool _returnToPauseAfterCodex;
    private bool _suppressGuideForCli;
    private bool _uiFlowInitialized;

    public PauseOverlay? PauseScreen => _pauseOverlay;
    public FirstMinuteGuideOverlay? FirstMinuteGuide => _guideOverlay;

    /// <summary>
    /// True whenever the 60 Hz gameplay loop should freeze for a modal UI surface:
    /// Pause screen, Codex overlay, or Campaign Victory end screen.
    /// </summary>
    public bool IsRunPausedOrBlockedByUi =>
        _runPaused
        || (_codex != null && _codex.Visible)
        || (IsCampaignRun && _host != null && _host.Outcome == MatchOutcome.VictoryAreaCleared && _area1Hud != null && _area1Hud.IsVictoryOverlayVisible);

    public void OnEnterInRunUiFlow()
    {
        EnsureUiFlowNodes();
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
        Area1ArpgHud.EnsureAnchorObjectiveLabelsFixed();
        SyncGuideBindingForCurrentHost();
    }

    public void OnExitInRunUiFlow()
    {
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
        _guideOverlay?.StopGuide();
    }

    public void TickUiFlowPhysics()
    {
        if (_host == null) return;
        SyncGuideBindingForCurrentHost();
        if (_guideOverlay != null && _guideOverlay.IsGuideActive)
        {
            _guideOverlay.TickProgress(_host, PlayerId, 1f / 60f);
        }
    }

    public void TickUiFlowUpdate(double delta)
    {
        if (_host == null) return;
        SyncGuideBindingForCurrentHost();
        _area1Hud?.SyncVictoryOverlayPolish();
    }

    /// <summary>
    /// Intercepts Pause (Esc / Gamepad Start), Pause-menu cancel (B), and First-Minute Guide Skip (F1 / Back)
    /// before normal run input runs. Returns true if the event was consumed.
    /// </summary>
    public bool TryHandleUiFlowInput(InputEvent e)
    {
        EnsureUiFlowNodes();

        if (e is InputEventJoypadButton || (e is InputEventJoypadMotion jm && Mathf.Abs(jm.AxisValue) > 0.25f))
        {
            _guideOverlay?.SetControllerMode(true);
            _pauseOverlay?.SetControllerMode(true);
        }
        else if (e is InputEventKey || e is InputEventMouseButton)
        {
            _guideOverlay?.SetControllerMode(false);
            _pauseOverlay?.SetControllerMode(false);
        }

        // Never open pause during automated smoke, capture suites, crossing cutscene, or Tutorial Demo (Esc exits demo).
        if (_smoke || _suppressGuideForCli || IsTutorialDemoMode || IsCrossing) return false;
        if (_codex != null && _codex.Visible) return true;
        if (_area1Hud != null && _area1Hud.IsVictoryOverlayVisible) return true;

        bool togglePause =
            e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start };

        if (togglePause)
        {
            GetViewport().SetInputAsHandled();
            if (_runPaused) ResumeFromPause();
            else OpenPauseScreen();
            return true;
        }

        if (_runPaused)
        {
            if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B } || e.IsActionPressed("ui_cancel"))
            {
                GetViewport().SetInputAsHandled();
                ResumeFromPause();
                return true;
            }
            // Block unhandled gameplay keys while paused (GUI controls already handled clicks and ui_* navigation).
            return true;
        }

        // First-Minute Guide skip shortcut (F1 or Gamepad Back/Select).
        if (_guideOverlay != null && _guideOverlay.IsGuideActive)
        {
            bool skipGuide =
                e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F1 }
                || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back };
            if (skipGuide)
            {
                GetViewport().SetInputAsHandled();
                _guideOverlay.SkipGuide();
                return true;
            }
        }

        return false;
    }

    private void EnsureUiFlowNodes()
    {
        if (_uiFlowInitialized) return;
        _uiFlowInitialized = true;
        _suppressGuideForCli = DetectCliCaptureOrSmokeArgs();

        _pauseOverlay = new PauseOverlay { Name = "PauseOverlay" };
        AddChild(_pauseOverlay);
        _pauseOverlay.ResumeRequested += ResumeFromPause;
        _pauseOverlay.RestartRunRequested += () =>
        {
            ResumeFromPause();
            if (_host != null)
            {
                int rivals = IsCampaignRun ? 0 : RivalCount;
                StartNewRun(PlayerArchetype, rivals, WorldSeed, LobbyP2PMode, AllowRivalMovement, _host.Ruleset);
                SetActiveHudVisible(true);
                OnEnterInRunUiFlow();
            }
        };
        _pauseOverlay.OpenCodexRequested += () =>
        {
            _returnToPauseAfterCodex = true;
            _pauseOverlay?.HidePause();
            _codex?.ShowCodex();
        };
        _pauseOverlay.ReturnToTitleRequested += () =>
        {
            _runPaused = false;
            _returnToPauseAfterCodex = false;
            _pauseOverlay?.HidePause();
            _guideOverlay?.StopGuide();
            _fsm.TransitionTo<TitleState>();
        };

        if (_codex != null)
        {
            _codex.CloseRequested += () =>
            {
                if (_returnToPauseAfterCodex)
                {
                    _returnToPauseAfterCodex = false;
                    OpenPauseScreen();
                }
            };
        }

        _guideOverlay = new FirstMinuteGuideOverlay { Name = "FirstMinuteGuideOverlay" };
        AddChild(_guideOverlay);
    }

    private void OpenPauseScreen()
    {
        if (_host == null || _pauseOverlay == null) return;
        _runPaused = true;
        Engine.TimeScale = 1.0;
        _skillLatch = 0;
        _draftPressed = 0;
        _hasMoveTarget = false;
        bool ctrl = _area1Hud != null && _area1Hud.IsControllerMode;
        _pauseOverlay.ShowPause(_host, PlayerId, IsCampaignRun, ctrl);
        _audio?.SetSimState(
            _host.Singularities.Count > PlayerId ? _host.Singularities[PlayerId].TierIndex : 1,
            _host.Singularities.Count > PlayerId ? _host.Singularities[PlayerId].Progress : 0f,
            0, false, false, muted: true);
    }

    private void ResumeFromPause()
    {
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
    }

    private void SyncGuideBindingForCurrentHost()
    {
        if (_host == null || _guideOverlay == null) return;
        if (ReferenceEquals(_uiFlowBoundHost, _host)) return;
        _uiFlowBoundHost = _host;

        if (_smoke || _suppressGuideForCli || _pilot != null || IsTutorialDemoMode || !IsCampaignRun)
        {
            _guideOverlay.StopGuide();
            return;
        }

        bool ctrl = _area1Hud != null && _area1Hud.IsControllerMode;
        _guideOverlay.BeginForRun(_host, PlayerId, ctrl);
    }

    private static bool DetectCliCaptureOrSmokeArgs()
    {
        string[] args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--smoke" || a == "--autoplay" || a.StartsWith("--capture-", StringComparison.Ordinal) || a.StartsWith("--preview-tier", StringComparison.Ordinal) || a.StartsWith("--start-area", StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
