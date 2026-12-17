using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Shuttles.Rift;

// Навигационная консоль разрывных прыжков: карта звёздной системы (тела, орбиты, корабли), выбор системы и
// точки выхода, прыжок. Прыжок в другую систему — только отсюда (разрыв: генератор, накопитель, хронит);
// в пределах своей системы консоль прыгает обычным FTL.

[RegisterComponent, NetworkedComponent]
public sealed partial class DHRiftNavConsoleComponent : Component
{
    /// <summary>Система, которую сейчас смотрит консоль (null — текущая система корабля).</summary>
    [ViewVariables]
    public string? ViewedSystem;
}

[Serializable, NetSerializable]
public enum DHRiftNavUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHRiftNavSystemEntry(string id, string name, bool current)
{
    public readonly string Id = id;
    public readonly string Name = name;
    public readonly bool Current = current;
}

/// <summary>Корабль или станция на карте системы.</summary>
[Serializable, NetSerializable]
public sealed class DHRiftNavGrid(string name, Vector2 position, Color color, bool self)
{
    public readonly string Name = name;

    /// <summary>Позиция в координатах системы (от начала отсчёта).</summary>
    public readonly Vector2 Position = position;

    public readonly Color Color = color;
    public readonly bool Self = self;
}

/// <summary>
/// Снаряд в координатах звёздной системы для оверлея карты: клиент интерполирует позицию по FiredAt→ImpactAt
/// (предсказанный след, не entity Transform).
/// </summary>
[Serializable, NetSerializable]
public sealed class DHSystemMapShell(
    int id,
    Vector2 origin,
    Vector2 target,
    TimeSpan firedAt,
    TimeSpan impactAt,
    bool friendly)
{
    public readonly int Id = id;
    public readonly Vector2 Origin = origin;
    public readonly Vector2 Target = target;
    public readonly TimeSpan FiredAt = firedAt;
    public readonly TimeSpan ImpactAt = impactAt;
    public readonly bool Friendly = friendly;
}

/// <summary>
/// Орбита авианосца Осады на карте системы: пунктирное кольцо, маркер по долготе, опциональный путь транзита.
/// </summary>
[Serializable, NetSerializable]
public sealed class DHRiftNavOrbitOverlay(
    string bodyId,
    Vector2 bodyPosition,
    float orbitRadius,
    float longitudeDegrees,
    string carrierName,
    Vector2 carrierMarker,
    List<Vector2>? transitPath,
    string? overSector = null,
    float angularRateDegPerSec = 0f,
    string? overflightPath = null,
    bool showOrbitRing = true)
{
    public readonly string BodyId = bodyId;
    public readonly Vector2 BodyPosition = bodyPosition;
    public readonly float OrbitRadius = orbitRadius;
    public readonly float LongitudeDegrees = longitudeDegrees;
    public readonly string CarrierName = carrierName;
    public readonly Vector2 CarrierMarker = carrierMarker;
    public readonly List<Vector2>? TransitPath = transitPath;

    /// <summary>Текущий ops-сектор или null (OutsideOps / transit / parked).</summary>
    public readonly string? OverSector = overSector;

    public readonly float AngularRateDegPerSec = angularRateDegPerSec;

    /// <summary>Человекочитаемый путь поясов через 3×3 (W→E / E→W).</summary>
    public readonly string? OverflightPath = overflightPath;

    /// <summary>false — только маркер/путь (орбита ещё не «вставлена» через Park).</summary>
    public readonly bool ShowOrbitRing = showOrbitRing;
}

[Serializable, NetSerializable]
public sealed class DHRiftNavState(
    List<DHRiftNavSystemEntry> systems,
    string viewedSystem,
    List<DHRiftNavGrid> grids,
    string status,
    bool canJump,
    bool rift,
    List<DHSystemMapShell>? shells = null,
    DHRiftNavOrbitOverlay? orbit = null) : BoundUserInterfaceState
{
    public readonly List<DHRiftNavSystemEntry> Systems = systems;

    /// <summary>Id прототипа системы, показанной на карте.</summary>
    public readonly string ViewedSystem = viewedSystem;

    public readonly List<DHRiftNavGrid> Grids = grids;

    /// <summary>Готовность к прыжку или причина, почему нельзя.</summary>
    public readonly string Status = status;

    public readonly bool CanJump = canJump;

    /// <summary>Прыжок в показанную систему пойдёт через разрыв.</summary>
    public readonly bool Rift = rift;

    /// <summary>Пунктирная орбита / путь авианосца Осады, если смотрим целевую систему.</summary>
    public readonly DHRiftNavOrbitOverlay? Orbit = orbit;

    /// <summary>Живые снаряды ОБ / ПКО / турелей в координатах системы.</summary>
    public readonly List<DHSystemMapShell> Shells = shells ?? new();
}

[Serializable, NetSerializable]
public sealed class DHRiftNavViewSystemMessage(string system) : BoundUserInterfaceMessage
{
    public readonly string System = system;
}

[Serializable, NetSerializable]
public sealed class DHRiftNavJumpMessage(string system, Vector2 position) : BoundUserInterfaceMessage
{
    public readonly string System = system;

    /// <summary>Точка выхода в координатах системы.</summary>
    public readonly Vector2 Position = position;
}
