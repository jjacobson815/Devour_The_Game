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
    /// <summary>The area this run was last saved at, or 0. A failed write keeps the previous save, so this keeps its area too.</summary>
    private int _savedCampaignArea;
    private static string CampaignSavePath => Path.Combine(ProjectSettings.GlobalizePath("user://saves"), CampaignCheckpointStore.FileName);

    // Called only after an actual launch/restart (not the title's attract-mode host or CLI capture).
    private void BeginCampaignCheckpoint()
    {
        _savedCampaignArea = 0;
        _campaignCheckpointActive = IsCampaignRun && !LobbyP2PMode && !DetectCliCaptureOrSmokeArgs() &&
            _fsm?.CurrentState is LobbyState or InRunState;
        if (_campaignCheckpointActive) SaveCampaignCheckpoint();
    }

    private void SaveCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        if (CampaignCheckpointStore.TryWrite(CampaignSavePath, _host, out var error))
            _savedCampaignArea = _host.Singularities[PlayerId].TierIndex;
        else
            Log.Warn("Save", $"Could not write campaign checkpoint: {error}");
    }

    private void RetireCampaignCheckpoint()
    {
        if (!_campaignCheckpointActive) return;
        _campaignCheckpointActive = false;
        _savedCampaignArea = 0;
        if (!CampaignCheckpointStore.TryRetire(CampaignSavePath, out var error))
            Log.Warn("Save", $"Could not retire campaign checkpoint: {error}");
    }

    public void RefreshCampaignContinue()
    {
        int area = 0;
        if (!DetectCliCaptureOrSmokeArgs() && CampaignCheckpointStore.TryLoad(CampaignSavePath, out var candidate, out _) && candidate != null)
        {
            area = candidate.Singularities[PlayerId].TierIndex;
            foreach (var arena in candidate.Arenas) arena?.World.Dispose();
        }
        _titleLobby.SetCampaignContinue(area);
    }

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
        _attractBrain = new RivalBrain(player, DetRng.Mix(WorldSeed, 31337UL));
        ApplyRulesetCameraAndBind();
        _arena.Capture();
        SetPhysicsProcess(true);
        _fsm.TransitionTo<InRunState>();
    }
}
