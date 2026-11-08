---
name: godot-fsm-contract
description: Use when building or refactoring character state machines, movement controllers, enemy AI behaviors, or action sequencing in Godot 4 (C# or GDScript).
---

# Godot Finite State Machine (FSM) Contract

This skill establishes the architecture for component-based Finite State Machines (FSM) for player input controllers, enemy AI, and boss behavior patterns in Godot 4.

> [!IMPORTANT]
> ***Accretion* Sim-Boundary Rule (`GEMINI.md`):**  
> - **Authoritative Simulation AI (`Game/Accretion.Core/Rpg/RivalBrain.cs`):** AI rivals and boss entities (`Apex` / *The Great Attractor*) run inside deterministic 60 Hz `Accretion.Core` and emit `InputCmd` structs. Implement FSM states in `Accretion.Core` as pure C# classes/structs with zero `Godot.Node` dependencies and zero per-tick allocations.  
> - **Godot Presentation Layer (`Game/src/`):** Use the `Node`-based `State<TActor>` and `StateMachine<TActor>` below for UI screen flows (Title $\rightarrow$ Lobby $\rightarrow$ HUD $\rightarrow$ Victory/Defeat), camera controllers, and multi-stage visual/shader transitions.

## Core Rules

1. **State Isolation**: Every state must be an isolated class or node (e.g. `IdleState`, `MoveState`, `AttackWindupState`, `AttackActiveState`, `StunState`).
2. **Dependency Injection**: States must receive their actor controller via dependency injection (`Init(TActor actor)`), never via hardcoded node queries (`$"../../Player"`).
3. **Explicit Lifecycle**: States implement `Enter()`, `Exit()`, `Update(double delta)`, and `PhysicsUpdate(double delta)`.
4. **Clean Exit Guarantee**: Timers, active tweens, raycasts, or animation locks initiated in `Enter()` must be terminated or cleaned up in `Exit()`.

---

## Architecture Diagram

```
[Actor / CharacterBody3D]
        │ owns
        ▼
 [StateMachine] ─────── manages ───────┐
        │                              │
        ├── [IdleState]                ├── [AttackWindupState]
        ├── [MoveState]                └── [StunState]
        │
        └── CurrentState: points to active state, receives Update / PhysicsUpdate ticks
```

---

## 1. State Base Interface & Class (C#)

```csharp
using Godot;

namespace Accretion.Game.Fsm;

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
```

---

## 2. StateMachine Manager (C#)

```csharp
using System;
using System.Collections.Generic;
using Godot;

namespace Accretion.Game.Fsm;

[GlobalClass]
public partial class StateMachine<TActor> : Node where TActor : Node
{
    [Signal] public delegate void StateChangedEventHandler(string fromState, string toState);

    [Export] public NodePath InitialStatePath { get; set; } = null!;

    public State<TActor>? CurrentState { get; private set; }
    private readonly Dictionary<Type, State<TActor>> _states = new();
    private bool _isTransitioning;

    public void Initialize(TActor actor)
    {
        foreach (Node child in GetChildren())
        {
            if (child is State<TActor> state)
            {
                state.Init(actor, this);
                _states[state.GetType()] = state;
            }
        }

        if (!string.IsNullOrEmpty(InitialStatePath))
        {
            var initial = GetNodeOrNull<State<TActor>>(InitialStatePath);
            if (initial != null)
                TransitionTo(initial.GetType());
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
```

---

## 3. Concrete State Example: Attack Windup & Execution

```csharp
using Godot;

namespace Accretion.Game.Fsm;

public partial class AttackWindupState : State<CharacterBody3D>
{
    [Export] public double WindupTimeSec = 0.3;
    private double _timer;

    public override void Enter()
    {
        _timer = WindupTimeSec;
        Actor.Velocity = Vector3.Zero; // Root actor during windup
    }

    public override void PhysicsUpdate(double delta)
    {
        _timer -= delta;
        if (_timer <= 0.0)
        {
            Machine.TransitionTo<AttackActiveState>();
        }
    }

    public override void Exit()
    {
        _timer = 0.0;
    }
}
```

---

## Verification & Pitfall Prevention

1. **Re-entrance Guard**: Notice `_isTransitioning` in `TransitionTo()`. If a state's `Enter()` immediately triggers a transition, the flag prevents stack overflow.
2. **Resource Cleanup**: Never leave active tweens running when leaving a state:
   ```csharp
   private Tween? _activeTween;
   public override void Exit()
   {
       _activeTween?.Kill();
       _activeTween = null;
   }
   ```
3. **No Sibling Lookups**: States must never execute `GetNode("../MoveState")`. Transition using `Machine.TransitionTo<MoveState>()`.
