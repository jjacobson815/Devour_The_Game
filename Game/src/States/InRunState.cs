using Godot;
using Accretion.Game.Fsm;

namespace Accretion.Game.States;

/// <summary>
/// Active gameplay state driving the 60 Hz deterministic simulation, HUD overlay, and player input translation.
/// Delegates pause, first-minute guide, and end-screen freeze gates to <see cref="GameRoot"/> UI-flow helpers,
/// and transitions to <see cref="MatchSummaryState"/> when the run concludes outside headless smoke mode.
/// </summary>
public partial class InRunState : State<GameRoot>
{
    public override void Enter()
    {
        Actor.TitleLobbyOverlay.HideAll();
        Actor.Codex.HideCodex();
        Actor.SetActiveHudVisible(true);
        Actor.OnEnterInRunUiFlow();
    }

    public override void PhysicsUpdate(double delta)
    {
        if (Actor.IsRunPausedOrBlockedByUi) return;
        Actor.StepRunPhysics(delta);
        Actor.TickUiFlowPhysics();
    }

    public override void Update(double delta)
    {
        Actor.TickUiFlowUpdate(delta);
        Actor.UpdateRunVisuals(delta, frozen: Actor.IsRunPausedOrBlockedByUi);
    }

    public override void HandleInput(InputEvent @event)
    {
        if (Actor.TryHandleUiFlowInput(@event)) return;
        Actor.HandleRunInput(@event);
    }

    public override void Exit()
    {
        Actor.OnExitInRunUiFlow();
        Actor.Codex.HideCodex();
    }
}
