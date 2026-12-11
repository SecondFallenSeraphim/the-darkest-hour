using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Carrier;

/// <summary>
/// Корабельный энергетический щит (осада / авианосец): сегменты закрывают грани корпуса, питаются генераторами
/// и управляются с консоли. Поле постепенно заряжается и гасит кинетическую энергию входящих снарядов ПКО /
/// тяжёлых орудий; мгновенная перегрузка сегмента может сжечь излучатель генератора — тогда нужен запасной.
/// </summary>
[Serializable, NetSerializable]
public enum DHShipShieldSegment : byte
{
    Bow = 0,
    Stern = 1,
    Port = 2,
    Starboard = 3,
    Dorsal = 4,
    Ventral = 5,
}

/// <summary>Состояние одного сегмента щита на корпусе.</summary>
[DataDefinition]
public sealed partial class DHShipShieldSegmentState
{
    [DataField]
    public DHShipShieldSegment Segment;

    /// <summary>Текущий запас поглощаемой кинетической энергии (в тех же единицах, что hullDamage снаряда).</summary>
    [DataField]
    public float Charge;

    [DataField]
    public float MaxCharge = 40f;

    /// <summary>Сегмент включён с консоли (при выключенном — не принимает удары и не заряжается).</summary>
    [DataField]
    public bool Enabled = true;
}

/// <summary>
/// Щит на корпусе корабля (грид). Сегменты живут здесь; генераторы на палубах кормят «свой» сегмент энергией,
/// консоль включает/выключает поле.
/// </summary>
[RegisterComponent]
public sealed partial class DHShipShieldComponent : Component
{
    [DataField]
    public List<DHShipShieldSegmentState> Segments = new();

    /// <summary>Сколько заряда сегмент набирает в секунду при живом генераторе и питании.</summary>
    [DataField]
    public float RechargePerSecond = 1.5f;

    /// <summary>
    /// Шанс сжечь излучатель при мгновенной перегрузке (удар сильнее остатка заряда сегмента).
    /// </summary>
    [DataField]
    public float InstantOverloadBurnChance = 0.4f;

    /// <summary>Глобально щит поднят с консоли.</summary>
    [DataField]
    public bool Raised = true;
}

/// <summary>Генератор сегмента: тянет питание с сети корабля и держит сменный излучатель.</summary>
[RegisterComponent]
public sealed partial class DHShipShieldGeneratorComponent : Component
{
    [DataField]
    public DHShipShieldSegment Segment = DHShipShieldSegment.Bow;

    /// <summary>Излучатель на месте (после сгорания — false, пока не поставят запасной).</summary>
    [DataField]
    public bool EmitterInstalled = true;

    [DataField]
    public bool EmitterBurned;

    [DataField]
    public TimeSpan ReplaceTime = TimeSpan.FromSeconds(6);
}

/// <summary>Консоль управления щитом.</summary>
[RegisterComponent]
public sealed partial class DHShipShieldConsoleComponent : Component;

/// <summary>Запасной излучатель щита (предмет; ставится в генератор взамен сгоревшего).</summary>
[RegisterComponent]
public sealed partial class DHShipShieldEmitterSpareComponent : Component;

[Serializable, NetSerializable]
public sealed partial class DHShipShieldReplaceEmitterDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum DHShipShieldUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHShipShieldSegmentRow(
    DHShipShieldSegment segment,
    float charge,
    float maxCharge,
    bool enabled,
    bool generatorOnline,
    bool emitterBurned,
    bool emitterInstalled)
{
    public readonly DHShipShieldSegment Segment = segment;
    public readonly float Charge = charge;
    public readonly float MaxCharge = maxCharge;
    public readonly bool Enabled = enabled;
    public readonly bool GeneratorOnline = generatorOnline;
    public readonly bool EmitterBurned = emitterBurned;
    public readonly bool EmitterInstalled = emitterInstalled;
}

[Serializable, NetSerializable]
public sealed class DHShipShieldState(bool raised, bool powered, List<DHShipShieldSegmentRow> rows)
    : BoundUserInterfaceState
{
    public readonly bool Raised = raised;
    public readonly bool Powered = powered;
    public readonly List<DHShipShieldSegmentRow> Rows = rows;
}

[Serializable, NetSerializable]
public sealed class DHShipShieldToggleRaisedMessage(bool raised) : BoundUserInterfaceMessage
{
    public readonly bool Raised = raised;
}

[Serializable, NetSerializable]
public sealed class DHShipShieldToggleSegmentMessage(DHShipShieldSegment segment, bool enabled)
    : BoundUserInterfaceMessage
{
    public readonly DHShipShieldSegment Segment = segment;
    public readonly bool Enabled = enabled;
}

public static class DHShipShieldSegmentLoc
{
    public static string Id(DHShipShieldSegment segment) => segment switch
    {
        DHShipShieldSegment.Bow => "dh-ship-shield-segment-bow",
        DHShipShieldSegment.Stern => "dh-ship-shield-segment-stern",
        DHShipShieldSegment.Port => "dh-ship-shield-segment-port",
        DHShipShieldSegment.Starboard => "dh-ship-shield-segment-starboard",
        DHShipShieldSegment.Dorsal => "dh-ship-shield-segment-dorsal",
        DHShipShieldSegment.Ventral => "dh-ship-shield-segment-ventral",
        _ => "dh-ship-shield-segment-bow",
    };
}
