---
name: godot-resource-data-engine
description: Use when designing or implementing RPG stats, item affixes, equipment, buffs, or scaling calculation pipelines in Godot 4 (C# or GDScript).
---

# Godot Resource Data Engine (ARPG Stats & Affixes)

This skill governs the architecture and implementation of data-driven stat scaling, item definitions, mutation cards, and affixes for Action RPGs in Godot 4.

> [!IMPORTANT]
> ***Accretion* Sim-Boundary & Compound Scaling Alignment (`GEMINI.md`):**  
> - **Authoritative Stats Live in `Game/Accretion.Core/Rpg/` (`Defs.cs`, `Singularity.cs`):** Keep all stat calculation logic (`DerivedStats`, `Mods`, `MutationDef`, `ExoticCoreDef`) 100% free of `Godot` namespace dependencies so deterministic netcode and xUnit tests run headless.  
> - **Modifier Mapping in *Accretion*:**  
>   - **Base + Flat:** Base archetype attributes (`Attrs[0..4]`) + additive flat modifiers (`DensityAdd`, `SpinAdd`, `ShedResistAdd`, `ThresholdAdd`).  
>   - **Increased (Additive Bucket):** Standard Mutation Card percentage bonuses (`1.0f + Σ Increased`).  
>   - **More (Compound Bucket):** 3-Tag Mutation Synergies, Exotic Core relics, and Active Skill bursts (`GravitationalSurge`, `QuasarJetBeam`).

## 1. The Canonical ARPG Stat Formula

To avoid hardcoded arithmetic decay, all derived character attributes must follow the Path of Exile / Diablo standard formula:

$$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$

### Modifier Categories:
1. **Flat**: Additive bonus directly to base (`+15 Max Health`, `+5 Base Damage`).
2. **Increased / Decreased**: All percentages in this category are summed together into one multiplier:
   $$\text{SumIncreased} = 1.0 + (\text{Inc}_1 + \text{Inc}_2 - \text{Dec}_1)$$
3. **More / Less**: Each percentage in this category is applied as an independent compound multiplier:
   $$\text{ProductMore} = (1.0 + \text{More}_1) \times (1.0 + \text{More}_2) \times (1.0 - \text{Less}_1)$$

---

## 2. Core Data Structures (C#)

### Stat Modifier Definition
```csharp
namespace Accretion.Core.Rpg;

public enum StatType : byte
{
    Health,
    Speed,
    Damage,
    PullRadius,
    CooldownReduction
}

public enum ModifierType : byte
{
    Flat,       // Added to base
    Increased,  // Summed with other Increased mods
    More        // Multiplied independently
}

public readonly record struct StatModifier(
    StatType Stat,
    ModifierType Type,
    float Value,
    string SourceTag = ""
);
```

### Pure Stat Calculation Engine
```csharp
using System.Collections.Generic;

namespace Accretion.Core.Rpg;

public static class StatCalculator
{
    public static float Calculate(float baseValue, StatType stat, IReadOnlyList<StatModifier> modifiers)
    {
        float flatSum = 0f;
        float increasedSum = 0f;
        float moreProduct = 1.0f;

        for (int i = 0; i < modifiers.Count; i++)
        {
            var mod = modifiers[i];
            if (mod.Stat != stat) continue;

            switch (mod.Type)
            {
                case ModifierType.Flat:
                    flatSum += mod.Value;
                    break;
                case ModifierType.Increased:
                    increasedSum += mod.Value; // e.g. 0.20 for +20%
                    break;
                case ModifierType.More:
                    moreProduct *= (1.0f + mod.Value); // e.g. 1.15 for 15% More
                    break;
            }
        }

        return (baseValue + flatSum) * (1.0f + increasedSum) * moreProduct;
    }
}
```

---

## 3. Data-Driven Definitions: Resources & Definitions

### Godot Custom Resource (for Editor inspection / UI)
When stats and items need to be designed inside the Godot inspector, use a custom `Resource`:

```csharp
using Godot;

namespace Accretion.Game.Data;

[GlobalClass]
public partial class ItemDefinitionResource : Resource
{
    [Export] public string ItemId { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public Texture2D? Icon { get; set; }
    [Export] public Godot.Collections.Array<Godot.Collections.Dictionary> StatModifiers { get; set; } = new();
}
```

### Core Simulation Definition (Zero Engine Dependency)
In `Accretion.Core`, definitions live as pure C# definitions (`Defs.cs`):
```csharp
public sealed class MutationCardDef
{
    public readonly int Id;
    public readonly string Name;
    public readonly StatModifier[] Modifiers;

    public MutationCardDef(int id, string name, params StatModifier[] mods)
    {
        Id = id;
        Name = name;
        Modifiers = mods;
    }
}
```

---

## 4. Serialization & Save/Load Rules

1. **Never serialize Godot Scene Trees**: Full node graphs carry runtime pointers and fragile engine states.
2. **Implement DTO / Dictionary Serialization**:
   Every persistent entity or inventory container must implement clean data extraction:
   ```csharp
   public readonly record struct SaveDataDto(
       int PlayerLevel,
       double Mass,
       uint MutationMask,
       int[] Sockets
   );
   ```
3. **Deterministic Roundtrip**:
   Ensure `entity.ToDto()` followed by `entity.FromDto(dto)` preserves exact simulation state without floating-point divergence.

---

## 5. Verification Checklist

1. **Headless Unit Test**: Always test stat formulas in xUnit / NUnit without running Godot:
   ```csharp
   [Fact]
   public void CompoundStatScaling_ComputesAccurateResult()
   {
       var mods = new[]
       {
           new StatModifier(StatType.Damage, ModifierType.Flat, 10f),
           new StatModifier(StatType.Damage, ModifierType.Increased, 0.50f), // +50%
           new StatModifier(StatType.Damage, ModifierType.More, 0.20f)       // 20% More
       };
       // Base: 100. (100 + 10) * 1.50 * 1.20 = 198.0
       float result = StatCalculator.Calculate(100f, StatType.Damage, mods);
       Assert.Equal(198.0f, result, precision: 2);
   }
   ```
2. **Zero Allocation in Combat Loop**: Recompute `DerivedStats` when equipment or cards change, **never** in `_Process()` or `Tick()`.
