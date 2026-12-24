using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Game.States;

namespace Accretion.Game;

/// <summary>
/// Wires the Pause Screen, First-Minute Guide, Codex pause gate, Victory screen freeze/polish,
/// and NEON-5 Part C procedural audio cues into <see cref="GameRoot"/> without modifying <c>GameRoot.cs</c>.
/// </summary>
public partial class GameRoot
{
    private PauseOverlay? _pauseOverlay;
    private FirstMinuteGuideOverlay? _guideOverlay;
    private Area2DangerTelegraphOverlay? _dangerTelegraphs;
    private Area3CampaignHudOverlay? _area3Hud;
    private Area3DangerTelegraphOverlay? _area3DangerTelegraphs;
    private readonly RunCauseOfDeathTracker _deathTracker = new();
    private SimHost? _uiFlowBoundHost;
    private bool _runPaused;
    private bool _returnToPauseAfterCodex;
    private bool _suppressGuideForCli;
    private bool _uiFlowInitialized;

    // Zero-allocation edge-detection state for NEON-5 Part C gameplay audio cues.
    private long _audioPrevTick = -1;
    private long _guidePrevTick = -1;
    private int _audioPrevLevel;
    private bool _audioPrevDraftOpen;
    private int _audioPrevMutationCount;
    private byte _audioPrevSynergyFlags;
    private int _audioPrevKills;
    private int _audioPrevDestabilized;
    private int _audioPrevParalysis;
    private int _audioPrevAtpSurge;
    private int _audioPrevCarapace;
    private int _audioPrevFluxShield;
    private int _audioPrevOvercharge;
    private int _audioPrevCapacitors;
    private int _audioPrevAnchorsRemaining = -1;
    private Area1Stage _audioPrevArea1Stage;
    private Area2Stage _audioPrevArea2Stage;
    private MatchOutcome _audioPrevOutcome;
    private bool _audioPrevAlive = true;
    private bool _audioEndingCuePlayed;

    public PauseOverlay? PauseScreen => _pauseOverlay;
    public FirstMinuteGuideOverlay? FirstMinuteGuide => _guideOverlay;
    public string? LastCauseOfDeath => _deathTracker.LastCauseOfDeath;

    /// <summary>
    /// True whenever the 60 Hz gameplay loop should freeze for a modal UI surface:
    /// Pause screen, Codex overlay, or Campaign Victory end screen.
    /// </summary>
    public bool IsRunPausedOrBlockedByUi =>
        _runPaused
        || IsPickingSkill
        || (_codex != null && _codex.Visible)
        || (IsCampaignRun && _host != null && _host.Outcome == MatchOutcome.VictoryAreaCleared && _area1Hud != null && _area1Hud.IsVictoryOverlayVisible);

    public void OnEnterInRunUiFlow()
    {
        EnsureUiFlowNodes();
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
        SyncGuideBindingForCurrentHost();
    }

    public void OnExitInRunUiFlow()
    {
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
        _skillPicker?.Close();
        _guideOverlay?.StopGuide();
        _dangerTelegraphs?.HideOverlay();
        _area3Hud?.HideOverlay();
        _area3Hud?.ResetArrivalNotice();
        _area3DangerTelegraphs?.HideOverlay();
    }

    public void TickUiFlowPhysics()
    {
        if (_host == null) return;
        SyncGuideBindingForCurrentHost();
        long tick = (long)_host.Tick;
        if (tick != _guidePrevTick)
        {
            _guidePrevTick = tick;
            if (!IsCrossing && _guideOverlay != null && _guideOverlay.IsGuideActive)
                _guideOverlay.TickProgress(_host, PlayerId, 1f / 60f);
        }
        TickAudioCuesPhysics();
    }

    public void TickUiFlowUpdate(double delta)
    {
        if (_host == null) return;
        SyncGuideBindingForCurrentHost();
        _area1Hud?.SyncVictoryOverlayPolish();
        bool showDanger = !_runPaused && !IsCrossing && (_codex == null || !_codex.Visible);
        _dangerTelegraphs?.Sync(_host, PlayerId, _cam, (float)delta, showDanger);
        _area3Hud?.Sync(_host, PlayerId, (float)delta, showDanger);
        _area3DangerTelegraphs?.Sync(_host, PlayerId, _cam, (float)delta, showDanger);
        SyncOutcomeAudio();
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
        }
        else if (e is InputEventKey || e is InputEventMouseButton)
        {
            _guideOverlay?.SetControllerMode(false);
        }

        // Never open pause during automated smoke, capture suites, crossing cutscene, or Tutorial Demo (Esc exits demo).
        if (_smoke || _suppressGuideForCli || IsTutorialDemoMode || IsCrossing) return false;
        if (_codex != null && _codex.Visible) return true;
        if (_area1Hud != null && _area1Hud.IsVictoryOverlayVisible) return true;

        if (IsPickingSkill)
        {
            if (e.IsActionPressed("ui_cancel") || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
            {
                GetViewport().SetInputAsHandled();
                _skillPicker!.Close();
            }
            return true;
        }

        bool togglePause =
            e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start };

        if (togglePause)
        {
            GetViewport().SetInputAsHandled();
            if (_runPaused) GoBackInPauseMenu();
            else OpenPauseScreen();
            return true;
        }

        if (_runPaused)
        {
            if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B } || e.IsActionPressed("ui_cancel"))
            {
                GetViewport().SetInputAsHandled();
                GoBackInPauseMenu();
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
        _suppressGuideForCli = DetectCliCaptureOrSmokeArgs() && !CapturingControls;

        _pauseOverlay = new PauseOverlay { Name = "PauseOverlay" };
        AddChild(_pauseOverlay);
        BuildControlOverlays();
        _pauseOverlay.OptionsRequested += OpenOptions;
        _pauseOverlay.ExitGameRequested += () => GetTree().Quit(0);
        _pauseOverlay.ButtonHovered += () => _audio?.PlayUiHover();
        _pauseOverlay.ResumeRequested += ResumeFromPause;
        _pauseOverlay.RestartRunRequested += () =>
        {
            _audio?.PlayUiConfirm();
            ResumeFromPause();
            if (_host != null)
            {
                int rivals = IsCampaignRun ? 0 : RivalCount;
                StartNewRun(PlayerArchetype, rivals, WorldSeed, LobbyP2PMode, AllowRivalMovement, _host.Ruleset);
                SetActiveHudVisible(true);
                OnEnterInRunUiFlow();
            }
        };
        _pauseOverlay.ReadSave = CheckCampaignSave;
        _pauseOverlay.OpenCodexRequested += () =>
        {
            _audio?.PlayUiClick();
            _returnToPauseAfterCodex = true;
            _pauseOverlay?.HidePause();
            _codex?.ShowCodex();
        };
        _pauseOverlay.ReturnToTitleRequested += () =>
        {
            _audio?.PlayUiCancel();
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
                _audio?.PlayUiCancel();
                if (_returnToPauseAfterCodex)
                {
                    _returnToPauseAfterCodex = false;
                    OpenPauseScreen();
                }
            };
        }

        _guideOverlay = new FirstMinuteGuideOverlay(Settings.Controls) { Name = "FirstMinuteGuideOverlay" };
        AddChild(_guideOverlay);
        _guideOverlay.StepCompleted += () => _audio?.PlayGuideStepComplete();
        _guideOverlay.GuideSkipped += () => _audio?.PlayUiCancel();

        _dangerTelegraphs = new Area2DangerTelegraphOverlay { Name = "Area2DangerTelegraphOverlay" };
        AddChild(_dangerTelegraphs);

        _area3Hud = new Area3CampaignHudOverlay { Name = "Area3CampaignHudOverlay" };
        AddChild(_area3Hud);

        _area3DangerTelegraphs = new Area3DangerTelegraphOverlay { Name = "Area3DangerTelegraphOverlay" };
        AddChild(_area3DangerTelegraphs);
    }

    private void OpenPauseScreen()
    {
        if (_host == null || _pauseOverlay == null) return;
        _runPaused = true;
        Engine.TimeScale = 1.0;
        _skillLatch = 0;
        _draftPressed = 0;
        _hasMoveTarget = false;
        ReleaseMouseControls();
        _pauseOverlay.ShowPause(_host, PlayerId, IsCampaignRun);
        _audio?.PlayPauseToggle(paused: true);
        _audio?.SetSimState(
            _host.Singularities.Count > PlayerId ? _host.Singularities[PlayerId].TierIndex : 1,
            _host.Singularities.Count > PlayerId ? _host.Singularities[PlayerId].Progress : 0f,
            0, false, false, muted: true);
    }

    private void ResumeFromPause()
    {
        bool wasPaused = _runPaused;
        _runPaused = false;
        _returnToPauseAfterCodex = false;
        _pauseOverlay?.HidePause();
        if (wasPaused) _audio?.PlayPauseToggle(paused: false);
    }

    private void SyncGuideBindingForCurrentHost()
    {
        if (_host == null || _guideOverlay == null) return;
        if (ReferenceEquals(_uiFlowBoundHost, _host)) return;
        _uiFlowBoundHost = _host;
        _guidePrevTick = (long)_host.Tick;
        ResetAudioTrackersForCurrentHost();
        _deathTracker.Reset(_host, PlayerId);

        if (_smoke || _suppressGuideForCli || _pilot != null || IsTutorialDemoMode || !IsCampaignRun)
        {
            _guideOverlay.StopGuide();
            return;
        }

        bool ctrl = _area1Hud != null && _area1Hud.IsControllerMode;
        _guideOverlay.BeginForRun(_host, PlayerId, ctrl);
    }

    private void ResetAudioTrackersForCurrentHost()
    {
        if (_host == null || _host.Singularities.Count <= PlayerId) return;
        var s = _host.Singularities[PlayerId];
        var (arena, _) = _host.SlotOf(PlayerId);

        _audioPrevTick = (long)_host.Tick;
        _audioPrevLevel = s.Level;
        _audioPrevDraftOpen = s.DraftOpen;
        _audioPrevMutationCount = s.MutationCount;
        _audioPrevSynergyFlags = s.SynergyFlags;
        _audioPrevKills = s.Kills;
        _audioPrevDestabilized = s.DestabilizedTicks;
        _audioPrevParalysis = s.ParalysisTicks;
        _audioPrevAtpSurge = s.AtpSurgeTicks;
        _audioPrevCarapace = s.CarapaceTicks;
        _audioPrevFluxShield = s.FluxShieldTicks;
        _audioPrevOvercharge = s.OverchargeSurgeTicks;
        _audioPrevCapacitors = s.CapacitorCount;
        _audioPrevAnchorsRemaining = arena.BioAnchorsRemaining;
        _audioPrevArea1Stage = arena.Stage;
        _audioPrevArea2Stage = arena.AbyssStage;
        _audioPrevOutcome = _host.Outcome;
        _audioPrevAlive = s.Alive;
        _audioEndingCuePlayed = false;
    }

    /// <summary>
    /// Zero-allocation 60 Hz cue dispatcher for every combat, pickup, progression, warning, and stage event
    /// not already voiced in <c>GameRoot.cs</c>.
    /// </summary>
    private void TickAudioCuesPhysics()
    {
        if (_audio == null || _host == null || _host.Singularities.Count <= PlayerId) return;

        // The simulation stands still during a hit-stop or a crossing, and the last tick's events stay in the list.
        long tick = (long)_host.Tick;
        if (tick == _audioPrevTick) return;
        _audioPrevTick = tick;

        var s = _host.Singularities[PlayerId];
        var (arena, myIdx) = _host.SlotOf(PlayerId);
        var world = arena.World;

        // 1. Physics events emitted this tick (excluding Consumed & ShedHit which GameRoot.cs already plays).
        int evCount = world.EventCount;
        for (int i = 0; i < evCount; i++)
        {
            ref readonly var ev = ref world.Events[i];
            switch (ev.Kind)
            {
                case PhysEventKind.BossPulse:
                    _audio.PlayBossPulse();
                    break;
                case PhysEventKind.BossShellBroken:
                    _audio.PlayBossShellBreak();
                    break;
                case PhysEventKind.WallShattered:
                    _audio.PlayWallShatter();
                    break;
                case PhysEventKind.ArmorStripped:
                    if (ev.AttractorIndex == myIdx) _audio.PlayArmorStrip();
                    break;
                case PhysEventKind.BallisticHit:
                    if (ev.AttractorIndex == myIdx) _audio.PlayBallisticHit();
                    break;
                case PhysEventKind.TidalShearCrit:
                    if (ev.AttractorIndex == myIdx) _audio.PlayTidalShearCrit();
                    break;
                case PhysEventKind.LensingDeflect:
                    if (ev.AttractorIndex == myIdx) _audio.PlayLensingDeflect();
                    break;
                case PhysEventKind.TetherBroken:
                    if (ev.AttractorIndex == myIdx) _audio.PlayTetherBreak();
                    break;
                case PhysEventKind.GravityShift:
                    if (ev.AttractorIndex == myIdx) _audio.PlayGravityShift();
                    break;
            }
        }

        // 2. Exotic Core drops socketed by the player.
        int dropCount = arena.CoreDropCount;
        for (int i = 0; i < dropCount; i++)
        {
            if (arena.CoreDrops[i].SingularityId == PlayerId)
            {
                _audio.PlayCoreSocketed();
                break;
            }
        }

        // 3. Progression: Level-up, Draft open/pick, Synergy unlock, Kills.
        if (s.Level > _audioPrevLevel)
            _audio.PlayLevelUp();
        _audioPrevLevel = s.Level;

        if (s.DraftOpen && !_audioPrevDraftOpen)
            _audio.PlayDraftOpen();
        _audioPrevDraftOpen = s.DraftOpen;

        if (s.MutationCount > _audioPrevMutationCount)
            _audio.PlayDraftPick();
        _audioPrevMutationCount = s.MutationCount;

        if ((s.SynergyFlags & ~_audioPrevSynergyFlags) != 0)
            _audio.PlaySynergyUnlock();
        _audioPrevSynergyFlags = s.SynergyFlags;

        if (s.Kills > _audioPrevKills)
            _audio.PlayKillConfirm();
        _audioPrevKills = s.Kills;

        // 4. Buff pickups (ATP surge, Carapace, Flux shield, Overcharge, Capacitors).
        bool buffGained =
            s.AtpSurgeTicks > _audioPrevAtpSurge
            || s.CarapaceTicks > _audioPrevCarapace
            || s.FluxShieldTicks > _audioPrevFluxShield
            || s.OverchargeSurgeTicks > _audioPrevOvercharge
            || s.CapacitorCount > _audioPrevCapacitors;
        if (buffGained)
            _audio.PlayPickupBuff();

        _audioPrevAtpSurge = s.AtpSurgeTicks;
        _audioPrevCarapace = s.CarapaceTicks;
        _audioPrevFluxShield = s.FluxShieldTicks;
        _audioPrevOvercharge = s.OverchargeSurgeTicks;
        _audioPrevCapacitors = s.CapacitorCount;

        // 5. Warnings: Destabilized, Paralyzed, Low-Mass critical floor.
        if (s.DestabilizedTicks > 0 && _audioPrevDestabilized == 0)
            _audio.PlayWarning(WarningKind.Destabilized);
        _audioPrevDestabilized = s.DestabilizedTicks;

        if (s.ParalysisTicks > 0 && _audioPrevParalysis == 0)
            _audio.PlayWarning(WarningKind.Paralyzed);
        _audioPrevParalysis = s.ParalysisTicks;

        if (s.Alive && s.Log10Mass < Arena.CriticalMassFloor(s.TierIndex) + 0.08)
            _audio.PlayWarning(WarningKind.LowMass);

        // 6. Campaign objectives & boss stage transitions.
        if (IsCampaignRun)
        {
            if (_audioPrevAnchorsRemaining >= 0 && arena.BioAnchorsRemaining < _audioPrevAnchorsRemaining)
                _audio.PlayAnchorBroken();
            _audioPrevAnchorsRemaining = arena.BioAnchorsRemaining;

            if (arena.Stage != _audioPrevArea1Stage)
            {
                if (arena.Stage == Area1Stage.HeartUnlocked || arena.Stage == Area1Stage.RiftOpen)
                    _audio.PlayObjectiveUnlock();
                _audioPrevArea1Stage = arena.Stage;
            }

            if (arena.AbyssStage != _audioPrevArea2Stage)
            {
                // The machine that follows has its own sounds: the shell breaking, then its reveal.
                if (arena.AbyssStage == Area2Stage.BreakBehemoth)
                    _audio.PlayBossWarning();
                _audioPrevArea2Stage = arena.AbyssStage;
            }
        }

        SyncOutcomeAudio();
    }

    private void SyncOutcomeAudio()
    {
        if (_audio == null || _host == null || _audioEndingCuePlayed || _host.Singularities.Count <= PlayerId) return;

        var s = _host.Singularities[PlayerId];
        bool outcomeChanged = _host.Outcome != _audioPrevOutcome;
        bool died = _audioPrevAlive && !s.Alive;

        if (outcomeChanged && _host.Outcome != MatchOutcome.Ongoing)
        {
            _audioEndingCuePlayed = true;
            if (_host.HasWon(PlayerId))
                _audio.PlayVictoryFanfare();
            else
                _audio.PlayDefeatStinger();
        }
        else if (died)
        {
            _audioEndingCuePlayed = true;
            _audio.PlayDefeatStinger();
        }

        _audioPrevOutcome = _host.Outcome;
        _audioPrevAlive = s.Alive;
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
