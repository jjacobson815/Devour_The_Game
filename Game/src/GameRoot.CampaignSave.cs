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
    /// <summary>The area of the save on disk, or 0. It can belong to an earlier run when this run's write failed.</summary>
    private int _savedCampaignArea;
    private bool _thisRunIsSaved;
    /// <summary>Lets the controls check use real files without touching the player's save.</summary>
    private string? _campaignSaveForChecks;
    private string CampaignSavePath => _campaignSaveForChecks ?? Path.Combine(ProjectSettings.GlobalizePath("user://saves"), CampaignCheckpointStore.FileName);

    // Called only after an actual launch/restart (not the title's attract-mode host or CLI capture).
    private void BeginCampaignCheckpoint()
    {
        _savedCampaignArea = 0;
        _thisRunIsSaved = false;
        _campaignCheckpointActive = IsCampaignRun && !LobbyP2PMode && MayUseCampaignSave &&
            _fsm?.CurrentState is LobbyState or InRunState;
        if (_campaignCheckpointActive) SaveCampaignCheckpoint();
    }

    private void SaveCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        if (CampaignCheckpointStore.TryWrite(CampaignSavePath, _host, out var error))
        {
            _savedCampaignArea = _host.Singularities[PlayerId].TierIndex;
            _thisRunIsSaved = true;
            return;
        }
        Log.Warn("Save", $"Could not write campaign checkpoint: {error}");
        _savedCampaignArea = ReadSavedCampaignArea();
    }

    private void RetireCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        _campaignCheckpointActive = false;
        _savedCampaignArea = 0;
        _thisRunIsSaved = false;
        if (CampaignCheckpointStore.TryRetire(CampaignSavePath, out var error)) return;
        Log.Warn("Save", $"Could not retire campaign checkpoint: {error}");
        _savedCampaignArea = ReadSavedCampaignArea();
    }

    /// <summary>Looks at the save again, because it can change or break during a run. Never changes the file.</summary>
    private (int Area, bool ThisRun) CheckCampaignSave()
    {
        int area = ReadSavedCampaignArea();
        if (area != _savedCampaignArea) _thisRunIsSaved = false;
        _savedCampaignArea = area;
        return (area, _thisRunIsSaved);
    }

    private bool MayUseCampaignSave => _campaignSaveForChecks != null || !DetectCliCaptureOrSmokeArgs();

    /// <summary>The area Continue would load right now, or 0. Restores the whole save, so not for every frame.</summary>
    private int ReadSavedCampaignArea()
    {
        if (!MayUseCampaignSave || !CampaignCheckpointStore.TryLoad(CampaignSavePath, out var candidate, out _) || candidate == null) return 0;
        int area = candidate.Singularities[PlayerId].TierIndex;
        foreach (var arena in candidate.Arenas) arena?.World.Dispose();
        return area;
    }

    public void RefreshCampaignContinue() => _titleLobby.SetCampaignContinue(ReadSavedCampaignArea());

    private void ContinueCampaign()
    {
        // Do not replace a running game or trust a file that changed after the title was rendered.
        if (_fsm.CurrentState is not TitleState || DetectCliCaptureOrSmokeArgs()) return;
        if (!CampaignCheckpointStore.TryLoad(CampaignSavePath, out var restored, out var error) || restored == null)
        {
            if (error != null) Log.Warn("Save", $"Cannot continue campaign: {error}");
            _titleLobby.SetCampaignContinue(0);
            _titleLobby.ShowTitleView();
            return;
        }

        _host = restored;
        var player = _host.Singularities[PlayerId];
        PlayerArchetype = player.Archetype;
        WorldSeed = _host.WorldSeed;
        RivalCount = 0;
        LobbyP2PMode = false;
        IsTutorialDemoMode = false;
        _tutorialFrozen = false;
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
        _savedCampaignArea = player.TierIndex;
        _thisRunIsSaved = true;
        _attractBrain = new RivalBrain(player, DetRng.Mix(WorldSeed, 31337UL));
        ApplyRulesetCameraAndBind();
        _arena.Capture();
        SetPhysicsProcess(true);
        _fsm.TransitionTo<InRunState>();
    }
}
