using System.Numerics;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Carrier;

// Двухуровневые двигатели авианосца Осады (S2 / TDH-28):
// манёвр — непрерывная долгота и уклонение; марш — угловая скорость, парковка, транзит к телам
// (пунктир на карте разрывных прыжков). Орбитальный state — DHCarrierOrbitState; математика/API —
// DHCarrierOrbitSystem (PR #24). Повреждения отсека глушат класс через DHCarrierDamage.

/// <summary>Класс двигателей авианосца.</summary>
[Serializable, NetSerializable]
public enum DHCarrierEngineClass : byte
{
    Maneuver,
    Cruise,
}

/// <summary>Консоль манёвровых двигателей: долгота и уклонение.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHCarrierManeuverConsoleComponent : Component;

/// <summary>Консоль маршевых двигателей: ротация, парковка, транзит.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHCarrierCruiseConsoleComponent : Component
{
    /// <summary>Система, которую сейчас смотрит карта транзита (null — система кампании).</summary>
    [ViewVariables]
    public string? ViewedSystem;
}

/// <summary>Трастер авианосца одного класса; питание — отдельный power draw.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHCarrierEngineThrusterComponent : Component
{
    [DataField]
    public DHCarrierEngineClass Class = DHCarrierEngineClass.Maneuver;

    /// <summary>Тяга в процентах готовности (несколько трастеров суммируются).</summary>
    [DataField]
    public float ThrustWeight = 1f;
}

[Serializable, NetSerializable]
public enum DHCarrierManeuverUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHCarrierCruiseUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHCarrierEngineThrusterVisuals : byte
{
    Burning,
}

/// <summary>Состояние консоли манёвра.</summary>
[Serializable, NetSerializable]
public sealed class DHCarrierManeuverState(
    float longitudeDegrees,
    string mode,
    string? overSector,
    bool busy,
    bool silenced,
    bool powered,
    bool evading,
    float evasionSeconds,
    int thrustersWorking,
    int thrustersTotal,
    string status,
    string? overflightSector = null,
    string? overflightPath = null,
    string? overflightTiming = null) : BoundUserInterfaceState
{
    public readonly float LongitudeDegrees = longitudeDegrees;
    public readonly string Mode = mode;
    public readonly string? OverSector = overSector;
    public readonly bool Busy = busy;
    public readonly bool Silenced = silenced;
    public readonly bool Powered = powered;
    public readonly bool Evading = evading;
    public readonly float EvasionSeconds = evasionSeconds;
    public readonly int ThrustersWorking = thrustersWorking;
    public readonly int ThrustersTotal = thrustersTotal;
    public readonly string Status = status;
    public readonly string? OverflightSector = overflightSector;
    public readonly string? OverflightPath = overflightPath;
    public readonly string? OverflightTiming = overflightTiming;
}

/// <summary>Состояние консоли марша.</summary>
[Serializable, NetSerializable]
public sealed class DHCarrierCruiseState(
    float longitudeDegrees,
    float angularRateDegPerSec,
    string mode,
    string? overSector,
    string systemId,
    string bodyId,
    bool busy,
    bool silenced,
    bool powered,
    int thrustersWorking,
    int thrustersTotal,
    List<DHCarrierCruiseBodyEntry> bodies,
    List<DHRiftNavGrid> grids,
    List<Vector2> transitPath,
    string status,
    string? overflightSector = null,
    string? overflightPath = null,
    string? overflightTiming = null,
    DHRiftNavOrbitOverlay? orbit = null) : BoundUserInterfaceState
{
    public readonly float LongitudeDegrees = longitudeDegrees;
    public readonly float AngularRateDegPerSec = angularRateDegPerSec;
    public readonly string Mode = mode;
    public readonly string? OverSector = overSector;
    public readonly string SystemId = systemId;
    public readonly string BodyId = bodyId;
    public readonly bool Busy = busy;
    public readonly bool Silenced = silenced;
    public readonly bool Powered = powered;
    public readonly int ThrustersWorking = thrustersWorking;
    public readonly int ThrustersTotal = thrustersTotal;
    public readonly List<DHCarrierCruiseBodyEntry> Bodies = bodies;
    public readonly List<DHRiftNavGrid> Grids = grids;
    public readonly List<Vector2> TransitPath = transitPath;
    public readonly string Status = status;
    public readonly string? OverflightSector = overflightSector;
    public readonly string? OverflightPath = overflightPath;
    public readonly string? OverflightTiming = overflightTiming;
    public readonly DHRiftNavOrbitOverlay? Orbit = orbit;
}

/// <summary>Тело на карте марша (для выбора парковки / транзита).</summary>
[Serializable, NetSerializable]
public sealed class DHCarrierCruiseBodyEntry(string id, string name, Vector2 position, float radius, Color color)
{
    public readonly string Id = id;
    public readonly string Name = name;
    public readonly Vector2 Position = position;
    public readonly float Radius = radius;
    public readonly Color Color = color;
}

[Serializable, NetSerializable]
public sealed class DHCarrierManeuverAdjustMessage(float deltaDegrees) : BoundUserInterfaceMessage
{
    /// <summary>Сдвиг долготы, градусы (обычно ±5 / ±15 / ±45).</summary>
    public readonly float DeltaDegrees = deltaDegrees;
}

[Serializable, NetSerializable]
public sealed class DHCarrierManeuverDodgeMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class DHCarrierCruiseSetRateMessage(float degreesPerSecond) : BoundUserInterfaceMessage
{
    public readonly float DegreesPerSecond = degreesPerSecond;
}

[Serializable, NetSerializable]
public sealed class DHCarrierCruiseParkMessage(string? bodyId) : BoundUserInterfaceMessage
{
    /// <summary>Тело для парковки; null — парковка «на месте» (сброс ротации / транзита).</summary>
    public readonly string? BodyId = bodyId;
}

[Serializable, NetSerializable]
public sealed class DHCarrierCruiseTransitMessage(string bodyId) : BoundUserInterfaceMessage
{
    public readonly string BodyId = bodyId;
}
