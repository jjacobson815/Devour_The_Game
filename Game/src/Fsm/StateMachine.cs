using System;
using System.Collections.Generic;
using Godot;

namespace Accretion.Game.Fsm;

/// <summary>
/// Generic finite state machine manager node following the godot-fsm-contract.
/// Supports both scene-tree child discovery and programmatic state registration via <see cref="RegisterState"/>.
/// </summary>
public partial class StateMachine<TActor> : Node where TActor : Node
{
    [Signal] public delegate void StateChangedEventHandler(string fromState, string toState);

    [Export] public NodePath? InitialStatePath { get; set; }

    public State<TActor>? CurrentState { get; private set; }

    private TActor? _actor;
    private readonly Dictionary<Type, State<TActor>> _states = new();
    private bool _isTransitioning;

    /// <summary>
    /// Programmatically registers a state instance, adding it as a child node if unparented,
    /// and binds it to the actor if <see cref="Initialize"/> has already been called.
    /// </summary>
    public void RegisterState(State<TActor> state)
    {
        if (state.GetParent() == null)
            AddChild(state);

        if (_actor != null)
            state.Init(_actor, this);

        _states[state.GetType()] = state;
    }

    /// <summary>
    /// Initializes all child and registered states with the owning <paramref name="actor"/>.
    /// </summary>
    public void Initialize(TActor actor)
    {
        _actor = actor;

        foreach (Node child in GetChildren())
        {
            if (child is State<TActor> state)
            {
                state.Init(actor, this);
                _states[state.GetType()] = state;
            }
        }

        foreach (var state in _states.Values)
        {
            state.Init(actor, this);
        }

        if (InitialStatePath != null && !InitialStatePath.IsEmpty)
        {
            var initial = GetNodeOrNull<Node>(InitialStatePath);
            if (initial is State<TActor> typedInitial)
                TransitionTo(typedInitial.GetType());
        }
    }

    public void TransitionTo<TState>() where TState : State<TActor>
    {
        TransitionTo(typeof(TState));
    }

    public void TransitionTo(Type stateType)
    {
        if (_isTransitioning) return;
        if (!_states.TryGetValue(stateType, out var nextState))
        {
            GD.PushError($"[StateMachine] State {stateType.Name} not found.");
            return;
        }

        if (CurrentState == nextState) return;

        _isTransitioning = true;
        string from = CurrentState?.GetType().Name ?? "None";
        CurrentState?.Exit();

        CurrentState = nextState;
        CurrentState.Enter();
        _isTransitioning = false;

        EmitSignal(SignalName.StateChanged, from, CurrentState.GetType().Name);
    }

    public override void _Process(double delta)
    {
        CurrentState?.Update(delta);
    }

    public override void _PhysicsProcess(double delta)
    {
        CurrentState?.PhysicsUpdate(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        CurrentState?.HandleInput(@event);
    }
}
