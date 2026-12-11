using System.Collections.Generic;
using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._DarkestHour.Rastar;

// Растар (решение автора 2026-12-04, claude/distress-signal.md): агрессивная биомасса с коллективным сознанием.
// Сознание строит, покров растёт от ядра и узлов, споры заражают, заражённый становится Поражённым, Поражённый —
// Переработанным.

/// <summary>Принадлежит Растару: тела, Сознание, структуры. Покров их лечит и не замедляет.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHRastarComponent : Component;

/// <summary>Клетка покрова биомассы.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHRastarCoverComponent : Component;

/// <summary>Нарост на стене (мягкий weedwall); маркер для авто-роста и Expand.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHRastarWallGrowthMarkerComponent : Component;

/// <summary>Ядро или узел: от них растёт покров.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarSourceComponent : Component
{
    /// <summary>Радиус покрова, клеток.</summary>
    [DataField]
    public int Radius = 5;

    /// <summary>Сколько новых клеток за такт роста.</summary>
    [DataField]
    public int GrowthPerTick = 3;

    /// <summary>Ядро: его гибель — поражение Растара, Сознание без него угасает.</summary>
    [DataField]
    public bool Core;

    [DataField, AutoPausedField]
    public TimeSpan BoostUntil;
}

/// <summary>Важная структура, повреждение которой ощущает коллектив.</summary>
[RegisterComponent]
public sealed partial class DHRastarAlertComponent : Component;

/// <summary>Биологическая дверь, открываемая только телами Растара.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHRastarDoorComponent : Component;

/// <summary>Спорангий: периодически выбрасывает облако спор.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarSporangiumComponent : Component
{
    [DataField]
    public float Interval = 20f;

    [DataField]
    public float Radius = 2.5f;

    [DataField]
    public EntProtoId Cloud = "DHRastarSporeCloud";

    [DataField, AutoPausedField]
    public TimeSpan NextBurst;
}

/// <summary>Переработчик: перерабатывает трупы рядом — очки Сознанию и подъём трупа Поражённым.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarProcessorComponent : Component
{
    [DataField]
    public float Range = 1.2f;

    [DataField]
    public float Duration = 15f;

    [DataField]
    public int Points = 40;

    [ViewVariables]
    public EntityUid? Target;

    [DataField, AutoPausedField]
    public TimeSpan End;
}

/// <summary>
/// Сознание Растара: бестелесный разум, строящий структуры за очки биомассы; без ядра угасает.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHRastarMindComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Points = 100;

    [DataField, AutoNetworkedField]
    public int MaxPoints = 400;

    [DataField, AutoNetworkedField]
    public float PersonalBiomass = 100f;

    [DataField, AutoNetworkedField]
    public float MaxPersonalBiomass = 100f;

    [DataField]
    public float PersonalBiomassRegen = 1f;

    [ViewVariables]
    public float PersonalBiomassAccumulator;

    [DataField, AutoNetworkedField]
    public DHRastarPheromoneMode ActivePheromone;

    [DataField]
    public TimeSpan ForcedDegradeReadyAt;

    [ViewVariables]
    public float PheromoneAccumulator;

    /// <summary>Очков в секунду, плюс по одному за каждый узел.</summary>
    [DataField]
    public float Regen = 1f;

    [ViewVariables]
    public float Accumulator;

    [DataField]
    public List<EntProtoId> Actions = new();

    [ViewVariables]
    public List<EntityUid?> ActionEntities = new();

    /// <summary>Сколько осталось жить без ядра.</summary>
    [ViewVariables]
    public TimeSpan? CorelessUntil;

    /// <summary>Касты и ветки, купленные Сознанием в магазине разблокировок.</summary>
    [DataField, AutoNetworkedField]
    public DHRastarUnlockFlags Unlocks;
}

[Flags, Serializable, NetSerializable]
public enum DHRastarUnlockFlags : byte
{
    None = 0,
    Mature = 1 << 0,
    Ram = 1 << 1,
    Hunter = 1 << 2,
    Sprayer = 1 << 3,
    Sporebearer = 1 << 4,
    Power = 1 << 5,
    Resilience = 1 << 6,
}

[Serializable, NetSerializable]
public enum DHRastarUnlockChoice : byte
{
    Mature,
    Ram,
    Hunter,
    Sprayer,
    Sporebearer,
    Power,
    Resilience,
}

[Serializable, NetSerializable]
public enum DHRastarGrowChoice : byte
{
    Ram,
    Hunter,
    Sprayer,
    Sporebearer,
}

public static class DHRastarUnlocks
{
    public static int UnlockCost(DHRastarUnlockChoice choice) => choice switch
    {
        DHRastarUnlockChoice.Mature => 80,
        DHRastarUnlockChoice.Ram => 200,
        DHRastarUnlockChoice.Hunter => 150,
        DHRastarUnlockChoice.Sprayer => 250,
        DHRastarUnlockChoice.Sporebearer => 250,
        DHRastarUnlockChoice.Power => 120,
        DHRastarUnlockChoice.Resilience => 120,
        _ => 0,
    };

    public static int GrowCost(DHRastarGrowChoice choice) => choice switch
    {
        DHRastarGrowChoice.Ram => 200,
        DHRastarGrowChoice.Hunter => 160,
        DHRastarGrowChoice.Sprayer => 230,
        DHRastarGrowChoice.Sporebearer => 230,
        _ => 0,
    };

    public static DHRastarUnlockFlags Flag(DHRastarUnlockChoice choice) => choice switch
    {
        DHRastarUnlockChoice.Mature => DHRastarUnlockFlags.Mature,
        DHRastarUnlockChoice.Ram => DHRastarUnlockFlags.Ram,
        DHRastarUnlockChoice.Hunter => DHRastarUnlockFlags.Hunter,
        DHRastarUnlockChoice.Sprayer => DHRastarUnlockFlags.Sprayer,
        DHRastarUnlockChoice.Sporebearer => DHRastarUnlockFlags.Sporebearer,
        DHRastarUnlockChoice.Power => DHRastarUnlockFlags.Power,
        DHRastarUnlockChoice.Resilience => DHRastarUnlockFlags.Resilience,
        _ => DHRastarUnlockFlags.None,
    };

    public static DHRastarUnlockFlags Flag(DHRastarGrowChoice choice) => choice switch
    {
        DHRastarGrowChoice.Ram => DHRastarUnlockFlags.Ram,
        DHRastarGrowChoice.Hunter => DHRastarUnlockFlags.Hunter,
        DHRastarGrowChoice.Sprayer => DHRastarUnlockFlags.Sprayer,
        DHRastarGrowChoice.Sporebearer => DHRastarUnlockFlags.Sporebearer,
        _ => DHRastarUnlockFlags.None,
    };

    public static EntProtoId BodyPrototype(DHRastarGrowChoice choice) => choice switch
    {
        DHRastarGrowChoice.Ram => "DHRastarRam",
        DHRastarGrowChoice.Hunter => "DHRastarHunter",
        DHRastarGrowChoice.Sprayer => "DHRastarSprayer",
        DHRastarGrowChoice.Sporebearer => "DHRastarSporebearer",
        _ => "DHRastarHunter",
    };

    public static bool Has(DHRastarUnlockFlags flags, DHRastarUnlockFlags need) =>
        (flags & need) == need;

    /// <summary>
    /// Prior-tier gates for the Mind unlock shop (Assault command-tree style).
    /// T2 castes need Mature; T3 needs both T2 castes; Power/Resilience need Mature.
    /// </summary>
    public static DHRastarUnlockFlags Requirements(DHRastarUnlockChoice choice) => choice switch
    {
        DHRastarUnlockChoice.Mature => DHRastarUnlockFlags.None,
        DHRastarUnlockChoice.Ram or DHRastarUnlockChoice.Hunter => DHRastarUnlockFlags.Mature,
        DHRastarUnlockChoice.Sprayer or DHRastarUnlockChoice.Sporebearer =>
            DHRastarUnlockFlags.Ram | DHRastarUnlockFlags.Hunter,
        DHRastarUnlockChoice.Power or DHRastarUnlockChoice.Resilience => DHRastarUnlockFlags.Mature,
        _ => DHRastarUnlockFlags.None,
    };

    public static bool RequirementsMet(DHRastarUnlockFlags unlocks, DHRastarUnlockChoice choice) =>
        Has(unlocks, Requirements(choice));
}

/// <summary>Заражённый спорами: скрытая инкубация, затем — Поражённый. Необратимо.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarInfectedComponent : Component
{
    /// <summary>Секунды до Поражённого. Баланс 2026-12-10: 10–15 мин (было 300).</summary>
    [DataField]
    public float Incubation = 720f;

    [DataField, AutoPausedField]
    public TimeSpan Start;

    [DataField, AutoPausedField]
    public TimeSpan NextSymptom;
}

/// <summary>Одежда, защищающая от спор: противогаз, ОЗК.</summary>
[RegisterComponent]
public sealed partial class DHRastarSporeProtectionComponent : Component;

/// <summary>Поражённый: человек, проросший биомассой. Оружием не пользуется.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHRastarStrickenComponent : Component;

/// <summary>Удары заражают с этим шансом. Баланс 2026-12-10: stricken 5%, mature 15%.</summary>
[RegisterComponent]
public sealed partial class DHRastarInfectiveMeleeComponent : Component
{
    [DataField]
    public float Chance = 0.05f;
}

[Serializable, NetSerializable]
public enum DHRastarBuildChoice : byte
{
    Node,
    Sporangium,
    Processor,
    Membrane,
    Core,
    Door,
    Trap,
    WallGrowth,
}

[Serializable, NetSerializable]
public enum DHRastarPheromoneMode : byte
{
    None,
    Frenzy,
    Ward,
    Recovery,
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarPheromoneBuffComponent : Component
{
    [DataField]
    public DHRastarPheromoneMode Mode;

    [DataField, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Сознание растит структуру в выбранной клетке покрова.</summary>
public sealed partial class DHRastarBuildActionEvent : WorldTargetActionEvent
{
    [DataField(required: true)]
    public EntProtoId Structure;

    [DataField]
    public int Cost = 50;

    /// <summary>Не ближе этого к другой такой же структуре.</summary>
    [DataField]
    public float Spacing;
}

public sealed partial class DHRastarBuildMenuActionEvent : WorldTargetActionEvent;

public sealed partial class DHRastarPheromoneMenuActionEvent : InstantActionEvent;

public sealed partial class DHRastarForcedDegradeActionEvent : EntityTargetActionEvent;

public sealed partial class DHRastarMarkActionEvent : WorldTargetActionEvent;

public sealed partial class DHRastarBoostActionEvent : WorldTargetActionEvent
{
    [DataField]
    public int Cost = 40;
}

/// <summary>Спороносец: облако спор вокруг себя.</summary>
public sealed partial class DHRastarSporeBurstActionEvent : InstantActionEvent
{
    [DataField]
    public float Radius = 2.5f;
}

/// <summary>Спороносец: подлечить тела Растара вокруг.</summary>
public sealed partial class DHRastarMendActionEvent : InstantActionEvent
{
    [DataField]
    public float Radius = 3f;

    [DataField]
    public float Heal = 30f;
}

/// <summary>T3 (Распылитель / Спороносец): уклонение в духе Praetorian Dancer Dodge.</summary>
public sealed partial class DHRastarSidestepActionEvent : InstantActionEvent
{
    [DataField]
    public float Cost = 25f;

    [DataField]
    public float Duration = 6f;

    [DataField]
    public float CrowdRange = 2.5f;
}

/// <summary>
/// Active Twining Growth dodge on Sprayer/Sporebearer. Networked so clients can spawn
/// Praetorian Dancer–style afterimages while it lasts.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class DHRastarSidestepComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField, AutoNetworkedField]
    public float CrowdRange = 2.5f;

    /// <summary>Server-only fixture mask bits stripped for mob phasing; not networked.</summary>
    [ViewVariables]
    public Dictionary<string, int> DisabledMasks = new();
}

/// <summary>Охотник Power: точечный пронзающий удар.</summary>
public sealed partial class DHRastarImpaleActionEvent : EntityTargetActionEvent;

/// <summary>Сознание: вернуться к ядру.</summary>
public sealed partial class DHRastarToCoreActionEvent : InstantActionEvent;

/// <summary>Сознание: сколько биомассы, узлов и тел.</summary>
public sealed partial class DHRastarStatusActionEvent : InstantActionEvent;

/// <summary>Сознание: магазин разблокировок каст.</summary>
public sealed partial class DHRastarUnlockMenuActionEvent : InstantActionEvent;

/// <summary>Сознание: вырастить тело касты на покрове.</summary>
public sealed partial class DHRastarGrowBodyMenuActionEvent : WorldTargetActionEvent;

/// <summary>Сознание: разрастить наросты на стенах у покрова.</summary>
public sealed partial class DHRastarExpandWeedsActionEvent : WorldTargetActionEvent
{
    [DataField]
    public int Cost = 30;

    [DataField]
    public float Radius = 3.5f;
}

/// <summary>Сознание: слово всему рою.</summary>
public sealed partial class DHRastarWordOfMindActionEvent : InstantActionEvent
{
    [DataField]
    public int Cost = 40;
}

/// <summary>Сознание: психический шёпот одному телу.</summary>
public sealed partial class DHRastarPsychicWhisperActionEvent : EntityTargetActionEvent;

[Serializable, NetSerializable]
public enum DHRastarBuildMenuUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHRastarPheromoneMenuUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHRastarUnlockMenuUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHRastarGrowBodyMenuUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHRastarWordUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHRastarWhisperUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHRastarBuildMenuState(Dictionary<DHRastarBuildChoice, string> unavailable) : BoundUserInterfaceState
{
    public readonly Dictionary<DHRastarBuildChoice, string> Unavailable = unavailable;
}

[Serializable, NetSerializable]
public sealed class DHRastarBuildSelectMessage(DHRastarBuildChoice choice) : BoundUserInterfaceMessage
{
    public readonly DHRastarBuildChoice Choice = choice;
}

[Serializable, NetSerializable]
public sealed class DHRastarPheromoneSelectMessage(DHRastarPheromoneMode mode) : BoundUserInterfaceMessage
{
    public readonly DHRastarPheromoneMode Mode = mode;
}

[Serializable, NetSerializable]
public sealed class DHRastarUnlockMenuState(DHRastarUnlockFlags unlocks, int points) : BoundUserInterfaceState
{
    public readonly DHRastarUnlockFlags Unlocks = unlocks;
    public readonly int Points = points;
}

[Serializable, NetSerializable]
public sealed class DHRastarUnlockSelectMessage(DHRastarUnlockChoice choice) : BoundUserInterfaceMessage
{
    public readonly DHRastarUnlockChoice Choice = choice;
}

[Serializable, NetSerializable]
public sealed class DHRastarGrowBodyMenuState(Dictionary<DHRastarGrowChoice, string> unavailable) : BoundUserInterfaceState
{
    public readonly Dictionary<DHRastarGrowChoice, string> Unavailable = unavailable;
}

[Serializable, NetSerializable]
public sealed class DHRastarGrowBodySelectMessage(DHRastarGrowChoice choice) : BoundUserInterfaceMessage
{
    public readonly DHRastarGrowChoice Choice = choice;
}

[Serializable, NetSerializable]
public sealed class DHRastarWordMessage(string text) : BoundUserInterfaceMessage
{
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class DHRastarWhisperMessage(string text) : BoundUserInterfaceMessage
{
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public enum DHRastarProcessorVisuals : byte
{
    Active,
}
