using Godot;
using Accretion.Game.Fsm;

namespace Accretion.Game.States;

/// <summary>
/// Post-run summary state displayed when a match reaches a terminal <see cref="Accretion.Core.Sim.MatchOutcome"/>
/// or the player's singularity is consumed. Allows returning to the Lobby or Title view.
/// </summary>
public partial class MatchSummaryState : State<GameRoot>
{
    public override void Enter()
    {
        Actor.SetActiveHudVisible(false);
        Actor.Codex.HideCodex();
        Actor.TitleLobbyOverlay.ShowMatchSummaryView(Actor.Host, GameRoot.PlayerId, Actor.LastCauseOfDeath);
    }

    public override void Update(double delta)
    {
        Actor.UpdateRunVisuals(delta, frozen: true);
    }

    public override void Exit()
    {
        Actor.TitleLobbyOverlay.HideAll();
    }
}
