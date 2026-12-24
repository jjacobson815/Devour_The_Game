using Godot;
using Accretion.Game.Fsm;

namespace Accretion.Game.States;

/// <summary>
/// Presentation state for the main Title View. Hides the in-run HUD, displays the Title menu over the live 3D arena backdrop,
/// and transitions to <see cref="LobbyState"/> or opens the <see cref="CodexOverlay"/>.
/// </summary>
public partial class TitleState : State<GameRoot>
{
    public override void Enter()
    {
        Actor.SetActiveHudVisible(false);
        Actor.Codex.HideCodex();
        Actor.RefreshCampaignContinue();
        Actor.TitleLobbyOverlay.ShowTitleView();
    }

    public override void PhysicsUpdate(double delta)
    {
        Actor.StepAttractModePhysics(delta);
    }

    public override void Update(double delta)
    {
        Actor.UpdateRunVisuals(delta);
    }

    public override void Exit()
    {
        Actor.Codex.HideCodex();
    }
}
