using Godot;
using Accretion.Game.Fsm;

namespace Accretion.Game.States;

/// <summary>
/// Presentation state for the Pre-Run / P2P Lobby View. Allows selecting singularity archetype,
/// AI rival count (1-3), world seed, and session mode before launching into <see cref="InRunState"/>.
/// </summary>
public partial class LobbyState : State<GameRoot>
{
    public override void Enter()
    {
        Actor.SetActiveHudVisible(false);
        Actor.Codex.HideCodex();
        Actor.TitleLobbyOverlay.ShowLobbyView(Actor.LobbyP2PMode);
        if (Actor.LobbyP2PMode && Actor.ActiveTransport != null)
        {
            Actor.TitleLobbyOverlay.SetP2PStatus(Actor.ActiveTransport.ActiveLobbyId, "Local Mock SDR Relay (Host Active)");
        }
    }

    public override void PhysicsUpdate(double delta)
    {
        Actor.StepAttractModePhysics(delta);
    }

    public override void Update(double delta)
    {
        Actor.UpdateRunVisuals(delta);
    }

    public override void HandleInput(InputEvent @event)
    {
        if (Actor.Codex.Visible) return;
        if (Actor.TitleLobbyOverlay.IsStartOverVisible)
        {
            Actor.TitleLobbyOverlay.TryCancelStartOver(@event);
            return;
        }
        if (@event.IsActionPressed("ui_cancel") ||
            (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }))
        {
            Actor.GetViewport().SetInputAsHandled();
            Machine.TransitionTo<TitleState>();
        }
    }

    public override void Exit()
    {
        Actor.Codex.HideCodex();
    }
}
