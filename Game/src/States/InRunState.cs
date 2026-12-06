using Godot;
using Accretion.Game.Fsm;

namespace Accretion.Game.States;

/// <summary>
/// Active gameplay state driving the 60 Hz deterministic simulation, HUD overlay, and player input translation.
/// Transitions to <see cref="MatchSummaryState"/> when the run concludes outside headless smoke mode.
/// </summary>
public partial class InRunState : State<GameRoot>
{
    public override void Enter()
    {
        Actor.TitleLobbyOverlay.HideAll();
        Actor.Codex.HideCodex();
        Actor.SetActiveHudVisible(true);
    }

    public override void PhysicsUpdate(double delta)
    {
        Actor.StepRunPhysics(delta);
    }

    public override void Update(double delta)
    {
        Actor.UpdateRunVisuals(delta);
    }

    public override void HandleInput(InputEvent @event)
    {
        Actor.HandleRunInput(@event);
    }

    public override void Exit()
    {
        Actor.Codex.HideCodex();
    }
}
