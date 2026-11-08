---
name: godot-arpg-combat-components
description: Use when creating or refactoring combat mechanics, damage systems, hitboxes, hurtboxes, health, or status effects in Godot 4 (C# or GDScript).
---

# Godot ARPG Combat Components

This skill guides the design and implementation of modular, decoupled combat systems in Godot 4 for Action RPGs, following strict composition patterns in C# and GDScript.

> [!IMPORTANT]
> ***Accretion* Sim-Boundary Rule (`GEMINI.md`):**  
> In ***Accretion***, all 2,500 simulated matter bodies, hazards, rail-slingshot impacts, and singularity duels execute deterministically inside **`Game/Accretion.Core/`** (`GravityWorld`, `Arena`, `Singularity`) and render via `MultiMeshInstance3D` (`MultiMeshBridge.cs`) with **zero per-entity Godot nodes**.  
> - **In `Accretion.Core`:** Apply this skill's **Zero Circular Coupling** and stack-allocated `readonly record struct` payload pattern (`PhysEvent` / `DamagePayload`) in pure C# without `Area3D` nodes.  
> - **In `Game/src/`:** Only use `Area3D` `HitboxComponent` / `HurtboxComponent` nodes for presentation-only triggers or non-simulated 3D scene props. Never spawn `Area3D` nodes for simulated matter or projectiles.

## Core Principle: Zero Circular Coupling

Combat logic in an ARPG frequently breaks when entities directly call methods on each other (e.g. `otherEntity.TakeDamage(10)` or `$Sprite2D.Play("hit")`).
To ensure maintainability, testability, and zero runtime crashes:
1. **Hitboxes** deliver damage payloads without knowing who they hit.
2. **Hurtboxes** detect damage, validate team/faction and invulnerability frames, and pass payloads inward.
3. **Health Components** manage health values and death state without knowing about visual effects, audio, or physics.

```
[Attacker Action] ──► [HitboxComponent (Area3D)]
                              │ (Collision Overlap)
                              ▼
                      [HurtboxComponent (Area3D)] (Validates Team & I-Frames)
                              │
                              ▼
                      [HealthComponent] (Applies Mitigation & Emits Events)
                              │
                    ┌─────────┴─────────┐
                    ▼                   ▼
            [Visual / Audio]    [Entity State / FSM]
```

---

## 1. Damage Payload Definition

The payload is a readonly data structure carrying all metadata for a single combat hit.

### C# (`DamagePayload.cs`)
```csharp
namespace Accretion.Game.Combat;

public readonly record struct DamagePayload(
    float Amount,
    DamageType Type,
    Godot.Vector3 KnockbackVector,
    bool IsCritical = false,
    int AttackerId = -1
);

public enum DamageType : byte
{
    Physical,
    Gravitational,
    Thermal,
    Void
}
```

---

## 2. Hitbox Component

Attached to attacks, weapons, projectiles, or offensive hazard zones.

### Responsibilities:
- Configure collision layer (e.g., Layer 4: `PlayerHitbox`, Layer 5: `EnemyHitbox`).
- Store current `DamagePayload`.
- Emit signal `HitDelivered(HurtboxComponent target)` on contact.
- Does **not** calculate damage mitigation or mutate enemy health directly.

### C# Implementation
```csharp
using Godot;

namespace Accretion.Game.Combat;

[GlobalClass]
public partial class HitboxComponent : Area3D
{
    [Signal] public delegate void HitDeliveredEventHandler(HurtboxComponent hurtbox);

    [Export] public int AttackerId { get; set; } = -1;
    [Export] public DamageType DamageType { get; set; } = DamageType.Physical;
    [Export] public float KnockbackForce { get; set; } = 5f;

    public DamagePayload BuildPayload(float damageAmount, bool isCrit = false, Vector3 direction = default)
    {
        Vector3 knockback = (direction == default ? -GlobalTransform.Basis.Z : direction).Normalized() * KnockbackForce;
        return new DamagePayload(damageAmount, DamageType, knockback, isCrit, AttackerId);
    }
}
```

---

## 3. Hurtbox Component

Attached to entities that can receive damage.

### Responsibilities:
- Configure collision mask to match enemy hitbox layers.
- Check faction / team affiliation (prevent friendly fire).
- Handle invulnerability frames (i-frames) and cooldown between hits.
- Forward valid payloads to `HealthComponent` or core simulation.

### C# Implementation
```csharp
using Godot;

namespace Accretion.Game.Combat;

[GlobalClass]
public partial class HurtboxComponent : Area3D
{
    [Signal] public delegate void DamagedReceivedEventHandler(float amount, int damageType, Vector3 knockback);

    [Export] public int TeamId { get; set; } = 0;
    [Export] public double InvulnerabilityDurationSec { get; set; } = 0.2;
    [Export] public HealthComponent? TargetHealth { get; set; }

    private double _invulnerabilityTimer = 0.0;

    public bool IsInvulnerable => _invulnerabilityTimer > 0.0;

    public override void _Ready()
    {
        AreaEntered += OnAreaEntered;
    }

    public override void _Process(double delta)
    {
        if (_invulnerabilityTimer > 0.0)
            _invulnerabilityTimer = Mathf.Max(0.0, _invulnerabilityTimer - delta);
    }

    private void OnAreaEntered(Area3D area)
    {
        if (IsInvulnerable || area is not HitboxComponent hitbox) return;
        if (hitbox.AttackerId == TeamId) return; // Prevent friendly fire

        var payload = hitbox.BuildPayload(10f); // Or fetch dynamic damage
        _invulnerabilityTimer = InvulnerabilityDurationSec;

        TargetHealth?.ApplyDamage(payload);
        EmitSignal(SignalName.DamagedReceived, payload.Amount, (int)payload.Type, payload.KnockbackVector);
    }
}
```

---

## 4. Health Component

Pure state holder. Exists either as a Godot node or inside the engine-agnostic core simulation (`Accretion.Core`).

### Responsibilities:
- Maintain `CurrentHealth`, `MaxHealth`, and `IsDead`.
- Apply flat or percentage damage mitigation.
- Emit signals/events: `Damaged`, `Healed`, `Died`.
- Zero dependencies on UI, sounds, or visual rendering.

### C# Implementation
```csharp
using Godot;

namespace Accretion.Game.Combat;

[GlobalClass]
public partial class HealthComponent : Node
{
    [Signal] public delegate void HealthChangedEventHandler(float current, float max);
    [Signal] public delegate void DamagedEventHandler(float amount, int damageType);
    [Signal] public delegate void HealedEventHandler(float amount);
    [Signal] public delegate void DiedEventHandler();

    [Export] public float MaxHealth { get; set; } = 100f;
    public float CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0f;

    public override void _Ready()
    {
        CurrentHealth = MaxHealth;
    }

    public void ApplyDamage(DamagePayload payload)
    {
        if (IsDead) return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - payload.Amount);
        EmitSignal(SignalName.Damaged, payload.Amount, (int)payload.Type);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);

        if (IsDead)
            EmitSignal(SignalName.Died);
    }

    public void ApplyHeal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        EmitSignal(SignalName.Healed, amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }
}
```

---

## Verification & Sanity Checklist

1. **No direct sibling calls**: Never call `GetParent().GetNode<HealthComponent>("...")`. Always inject references via `[Export]` or constructor injection in `_Ready()`.
2. **Layer matrix validation**: Verify project collision layers in `project.godot`:
   - Layer 1: World / Geometry
   - Layer 2: Player Body / Enemies
   - Layer 3: Player Hitboxes
   - Layer 4: Enemy Hitboxes
   - Layer 5: Player Hurtboxes
   - Layer 6: Enemy Hurtboxes
3. **No heap allocation in damage tick**: Payloads should be stack-allocated structs (`record struct` or `struct`).
