using System.IO;
using Godot;
using Accretion.Core.Logging;
using Accretion.Core.Save;
using Accretion.Core.World;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Game.States;

namespace Accretion.Game;

public partial class GameRoot
{
    private bool _campaignCheckpointActive;
    /// <summary>The save that this run last wrote or was continued from, or null. The one on disk can be another run's.</summary>
    private string? _thisRunsSave;
    /// <summary>Lets the controls check use real files without touching the player's save.</summary>
    private string? _campaignSaveForChecks;
    private string CampaignSavePath => _campaignSaveForChecks ?? Path.Combine(ProjectSettings.GlobalizePath("user://saves"), CampaignCheckpointStore.FileName);

    // Called only after an actual launch/restart (not the title's attract-mode host or CLI capture).
    private void BeginCampaignCheckpoint()
    {
        _thisRunsSave = null;
        _campaignCheckpointActive = IsCampaignRun && !LobbyP2PMode && MayUseCampaignSave &&
            _fsm?.CurrentState is LobbyState or InRunState;
        if (_campaignCheckpointActive) SaveCampaignCheckpoint();
    }

    private void SaveCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        // A failed write leaves the save before it, so this run still owns that one.
        if (CampaignCheckpointStore.TryWrite(CampaignSavePath, _host, out var error, out string? id)) _thisRunsSave = id;
        else Log.Warn("Save", $"Could not write campaign checkpoint: {error}");
    }

    private void RetireCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        _campaignCheckpointActive = false;
        _thisRunsSave = null;
        if (!CampaignCheckpointStore.TryRetire(CampaignSavePath, out var error))
            Log.Warn("Save", $"Could not retire campaign checkpoint: {error}");
    }

    private bool MayUseCampaignSave => _campaignSaveForChecks != null || !DetectCliCaptureOrSmokeArgs();

    /// <summary>
    /// What Continue would load right now: its area, or 0, and whether it is this run's own save. Reads the disk, because the
    /// save can break or be replaced during a run, but never changes it. Restores the whole save, so not for every frame.
    /// </summary>
    private (int Area, bool ThisRun) CheckCampaignSave()
    {
        if (!MayUseCampaignSave) return (0, false);
        int area = CampaignCheckpointStore.ReadSavedArea(CampaignSavePath, out string? id);
        return (area, id != null && id == _thisRunsSave);
    }

    public void RefreshCampaignContinue() => _titleLobby.SetCampaignContinue(CheckCampaignSave().Area);

    private void ContinueCampaign()
    {
        // Do not replace a running game; a finished campaign summary is another
        // explicit Continue entry point, with a fresh read of the advertised Area 2 save.
        bool fromLoss = _fsm.CurrentState is MatchSummaryState
            && _host.IsCampaign && _host.Outcome != MatchOutcome.Ongoing && !_host.HasWon(PlayerId);
        if ((_fsm.CurrentState is not TitleState && !fromLoss) || DetectCliCaptureOrSmokeArgs()) return;
        if (!CampaignCheckpointStore.TryLoad(CampaignSavePath, out var restored, out var error, out string? id) || restored == null
            || (fromLoss && restored.Singularities[PlayerId].TierIndex != 2))
        {
            if (restored != null)
                foreach (var arena in restored.Arenas) arena?.World.Dispose();
            if (error != null) Log.Warn("Save", $"Cannot continue campaign: {error}");
            if (fromLoss) _titleLobby.HideUnavailableSummaryContinue();
            else
            {
                _titleLobby.SetCampaignContinue(0);
                _titleLobby.ShowTitleView();
            }
            return;
        }

        var previousHost = _host;
        _host = restored;
        var player = _host.Singularities[PlayerId];
        PlayerArchetype = player.Archetype;
        WorldSeed = _host.WorldSeed;
        RivalCount = 0;
        LobbyP2PMode = false;
        IsTutorialDemoMode = false;
        _tutorialFrozen = false;
        _demoBrain = null;
        _tutorialStep = 0;
        _tutorialStepTicks = 0;
        _tutorialPendingFreezeTicks = -1;
        _tutorialForcedButtons = 0;
        _tutorialFreezeRemainingSeconds = 0;
        _simFaulted = false;
        _lastSavedTier = player.TierIndex;
        _crossing.Cancel();
        // A resume is a fresh arrival at the presentation layer as well. Reuse the
        // existing release gate; do not change the input handlers or saved PrevButtons.
        _hasMoveTarget = false;
        _moveTargetTier = -1;
        ReleaseMouseControls();
        _autoDraftDelayTicks = 0;
        _waitForRelease = true;
        _bossBreakHold = 0;
        _area1Zoom = 1f;
        _shakeTrauma = 0f;
        Engine.TimeScale = 1.0;
        _campaignCheckpointActive = true;
        _thisRunsSave = id;
        _attractBrain = new RivalBrain(player, DetRng.Mix(WorldSeed, 31337UL));
        ApplyRulesetCameraAndBind();
        _arena.Capture();
        SetPhysicsProcess(true);
        _fsm.TransitionTo<InRunState>();
        foreach (var arena in previousHost.Arenas) arena?.World.Dispose();
    }
}
