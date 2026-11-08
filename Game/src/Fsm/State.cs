using Godot;

namespace Accretion.Game.Fsm;

/// <summary>
/// Base class for finite state machine states bound to an actor of type <typeparamref name="TActor"/>.
/// Follows the godot-fsm-contract lifecycle: Init -> Enter -> (Update / PhysicsUpdate / HandleInput) -> Exit.
/// </summary>
public abstract partial class State<TActor> : Node where TActor : Node
{
    protected TActor Actor { get; private set; } = null!;
    protected StateMachine<TActor> Machine { get; private set; } = null!;

    public virtual void Init(TActor actor, StateMachine<TActor> machine)
    {
        Actor = actor;
        Machine = machine;
    }

    public virtual void Enter() { }
    public virtual void Exit() { }
    public virtual void Update(double delta) { }
    public virtual void PhysicsUpdate(double delta) { }
    public virtual void HandleInput(InputEvent @event) { }
}
