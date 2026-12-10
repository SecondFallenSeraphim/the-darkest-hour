using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Rastar;

[RegisterComponent]
public sealed partial class DHRastarEvolutionComponent : Component
{
    [DataField]
    public DHRastarEvolutionStage Stage;

    [DataField]
    public DHRastarForm Form;

    [DataField]
    public DHRastarUpgrade Upgrade;

    [DataField]
    public DHRastarForm PreviousForm;

    [ViewVariables]
    public bool Evolving;
}

[Serializable, NetSerializable]
public enum DHRastarEvolutionStage : byte
{
    Stricken,
    Mature,
    Specialized,
    Upgraded,
    TierThree,
    TierThreeUpgraded,
}

[Serializable, NetSerializable]
public enum DHRastarForm : byte
{
    None,
    Ram,
    Hunter,
    Sprayer,
    Sporebearer,
}

[Serializable, NetSerializable]
public enum DHRastarUpgrade : byte
{
    None,
    Resilience,
    Power,
}

[Serializable, NetSerializable]
public enum DHRastarEvolutionChoice : byte
{
    Mature,
    Ram,
    Hunter,
    Sprayer,
    Sporebearer,
    Resilience,
    Power,
}

[Serializable, NetSerializable]
public enum DHRastarSpitType : byte
{
    Infective,
    Paralyzing,
    Caustic,
}

public static class DHRastarEvolution
{
    public static readonly Color MatureSkin = Color.FromHex("#425c32");

    public static int GetTier(DHRastarEvolutionStage stage) => stage switch
    {
        DHRastarEvolutionStage.Stricken or DHRastarEvolutionStage.Mature => 1,
        DHRastarEvolutionStage.Specialized or DHRastarEvolutionStage.Upgraded => 2,
        _ => 3,
    };

    public static bool TryGetCost(DHRastarEvolutionStage stage, DHRastarEvolutionChoice choice, out int cost)
    {
        cost = (stage, choice) switch
        {
            (DHRastarEvolutionStage.Stricken, DHRastarEvolutionChoice.Mature) => 60,
            (DHRastarEvolutionStage.Mature, DHRastarEvolutionChoice.Ram) => 150,
            (DHRastarEvolutionStage.Mature, DHRastarEvolutionChoice.Hunter) => 100,
            (DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Sprayer) => 120,
            (DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Sporebearer) => 120,
            (DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Resilience) => 100,
            (DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Power) => 100,
            (DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Resilience) => 100,
            (DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Power) => 100,
            _ => 0,
        };
        return cost > 0;
    }

    public static int GetStrickenSlotLimit(int playerCount) => Math.Max(0, playerCount / 3);

    public static bool CanEvolveToTierTwo(int totalRastar, int tierTwoOrHigher, int tierThree) =>
        totalRastar == 1 || totalRastar - tierTwoOrHigher - 1 >= 2 * (tierTwoOrHigher - tierThree + 1);

    public static bool CanEvolveToTierThree(int totalRastar, int tierTwoOrHigher, int tierThree) =>
        totalRastar == 1 || tierTwoOrHigher - tierThree - 1 >= 2 * (tierThree + 1);
}

[Serializable, NetSerializable]
public enum DHRastarEvolutionUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHRastarEvolutionState(
    DHRastarEvolutionStage stage,
    DHRastarForm form,
    DHRastarUpgrade upgrade,
    int biomass,
    bool hasMind,
    bool nearProcessor,
    DHRastarForm previousForm,
    bool canEvolveToTierTwo,
    bool canEvolveToTierThree,
    bool evolving,
    DHRastarUnlockFlags unlocks = DHRastarUnlockFlags.None) : BoundUserInterfaceState
{
    public readonly DHRastarEvolutionStage Stage = stage;
    public readonly DHRastarForm Form = form;
    public readonly DHRastarUpgrade Upgrade = upgrade;
    public readonly int Biomass = biomass;
    public readonly bool HasMind = hasMind;
    public readonly bool NearProcessor = nearProcessor;
    public readonly DHRastarForm PreviousForm = previousForm;
    public readonly bool CanEvolveToTierTwo = canEvolveToTierTwo;
    public readonly bool CanEvolveToTierThree = canEvolveToTierThree;
    public readonly bool Evolving = evolving;
    /// <summary>Флаги разблокировок Сознания; T2/T3 метаморфоз отключён — тела выращивает Сознание.</summary>
    public readonly DHRastarUnlockFlags Unlocks = unlocks;
}

[Serializable, NetSerializable]
public sealed class DHRastarEvolutionSelectMessage(DHRastarEvolutionChoice choice) : BoundUserInterfaceMessage
{
    public readonly DHRastarEvolutionChoice Choice = choice;
}

public sealed partial class DHRastarEvolutionMenuActionEvent : InstantActionEvent;

public sealed partial class DHRastarRushActionEvent : InstantActionEvent;

public sealed partial class DHRastarSporePulseActionEvent : InstantActionEvent;

public sealed partial class DHRastarHunterMarkActionEvent : EntityTargetActionEvent;

public sealed partial class DHRastarBreachActionEvent : EntityTargetActionEvent;

public sealed partial class DHRastarSlamActionEvent : EntityTargetActionEvent;

public sealed partial class DHRastarSporeShotActionEvent : WorldTargetActionEvent;

public sealed partial class DHRastarSubclassActionEvent : InstantActionEvent;

public sealed partial class DHRastarSubclassShotActionEvent : WorldTargetActionEvent;

public sealed partial class DHRastarSpitActionEvent : WorldTargetActionEvent
{
    [DataField]
    public DHRastarSpitType Type;
}

public sealed partial class DHRastarDegradeActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class DHRastarEvolutionDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public DHRastarEvolutionChoice Choice;

    private DHRastarEvolutionDoAfterEvent() { }

    public DHRastarEvolutionDoAfterEvent(DHRastarEvolutionChoice choice)
    {
        Choice = choice;
    }

    public override DoAfterEvent Clone() => new DHRastarEvolutionDoAfterEvent(Choice);
}

[Serializable, NetSerializable]
public sealed partial class DHRastarRushDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHRastarSlamDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHRastarSporeShotDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetCoordinates Coordinates;

    private DHRastarSporeShotDoAfterEvent() { }

    public DHRastarSporeShotDoAfterEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }

    public override DoAfterEvent Clone() => new DHRastarSporeShotDoAfterEvent(Coordinates);
}

[Serializable, NetSerializable]
public sealed partial class DHRastarSupportDoAfterEvent : DoAfterEvent
{
    [DataField]
    public bool Mend;

    [DataField]
    public float Radius;

    [DataField]
    public float Heal;

    private DHRastarSupportDoAfterEvent() { }

    public DHRastarSupportDoAfterEvent(bool mend, float radius, float heal = 0f)
    {
        Mend = mend;
        Radius = radius;
        Heal = heal;
    }

    public override DoAfterEvent Clone() => new DHRastarSupportDoAfterEvent(Mend, Radius, Heal);
}
