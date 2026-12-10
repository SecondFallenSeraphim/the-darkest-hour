using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.HeavyGuns;

// Космические турели авианосца (Siege S3): башня с интерьером, FCC (огонь) и TCC (поворот).
// Средняя — спарка 570 мм (2 снаряда/залп); лёгкая — тройник 300 мм (3 снаряда/залп).
// Placeholder-спрайты (kitbash танковой башни); art pass позже.
// TODO(art): уникальные RSI спарки/тройника и интерьера башни.

/// <summary>Режим наведения FCC: авто медленнее/безопаснее; ручной быстрее, ошибка уходит в соседний сектор / космос.</summary>
[Serializable, NetSerializable]
public enum DHSpaceTurretAimMode : byte
{
    Auto,
    Manual,
}

/// <summary>Наружная башня на корпусе авианосца.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretComponent : Component
{
    [DataField(required: true)]
    public int Caliber;

    /// <summary>Стволов в башне (спарка / тройник) — для UI и лора.</summary>
    [DataField]
    public int Barrels = 2;

    /// <summary>Снарядов одного калибра, списываемых за залп.</summary>
    [DataField]
    public int ShellsPerSalvo = 2;

    [DataField]
    public ProtoId<Content.Shared._DarkestHour.Vehicles.DHVehicleInteriorPrototype> Interior = "DHInteriorSpaceTurret";

    [DataField]
    public TimeSpan EnterTime = TimeSpan.FromSeconds(2);

    [DataField]
    public Vector2 ExitOffset = new(0f, -1.5f);

    [DataField]
    public float ArtilleryRange = 20000f;

    [DataField]
    public float TargetZone = 1500f;

    [DataField]
    public float Spread = 3f;

    /// <summary>Разброс при ручном промахе (градусы наведения далеко от решения) — уход в «сосед».</summary>
    [DataField]
    public float ManualMissSpread = 900f;

    [DataField]
    public TimeSpan FlightTime = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan ReloadTime = TimeSpan.FromSeconds(50);

    /// <summary>Скорость авто-доворота, град/с.</summary>
    [DataField]
    public float AutoSlewRate = 4f;

    /// <summary>Порог «наведено» для безопасного авто-залпа, градусы.</summary>
    [DataField]
    public float AutoReadyTolerance = 1.5f;

    /// <summary>Если ошибка traverse/elevation больше этого — ручной залп считается промахом.</summary>
    [DataField]
    public float ManualMissTolerance = 8f;

    [DataField, AutoNetworkedField]
    public float Traverse;

    [DataField, AutoNetworkedField]
    public float Elevation = 45f;

    /// <summary>Цель авто-наведения (null — нет активного авто-доворота).</summary>
    [ViewVariables]
    public float? AutoTraverseTarget;

    [ViewVariables]
    public float? AutoElevationTarget;

    [ViewVariables]
    public TimeSpan NextShot;

    [ViewVariables]
    public EntityUid? InteriorMap;

    [ViewVariables]
    public EntityUid? InteriorGrid;

    [ViewVariables]
    public Vector2 InteriorEntry;

    [ViewVariables]
    public EntityUid? AmmoCrate;

    [ViewVariables]
    public EntityUid? Fcc;

    [ViewVariables]
    public EntityUid? Tcc;
}

/// <summary>Отсек башни: грид внутри башни (как у техники).</summary>
[RegisterComponent]
public sealed partial class DHSpaceTurretInteriorComponent : Component
{
    [ViewVariables]
    public EntityUid Turret;
}

/// <summary>Люк / лестница: выход из башни или вход снаружи.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretHatchComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;

    /// <summary>true — люк в интерьере (выход); false — лестница снаружи (вход).</summary>
    [DataField]
    public bool Exit;
}

/// <summary>Ящик БК турели: сюда кладут снаряды калибра башни.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretAmmoCrateComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;

    [DataField]
    public string Container = "space-turret-ammo";

    [DataField]
    public int MaxShells = 24;

    [DataField]
    public TimeSpan LoadTime = TimeSpan.FromSeconds(3);
}

/// <summary>FCC — компьютер управления огнём.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretFccComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;

    [DataField, AutoNetworkedField]
    public string? SelectedBody;

    [DataField, AutoNetworkedField]
    public DHSpaceTurretAimMode Mode = DHSpaceTurretAimMode.Auto;

    /// <summary>Планетарный / глобальный код цели (SECTOR:X:Y или тело:X:Y); MVP хранит строку.</summary>
    [DataField, AutoNetworkedField]
    public string PlanetaryCode = string.Empty;
}

/// <summary>TCC — компьютер управления башней (traverse / elevation).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretTccComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;
}

[Serializable, NetSerializable]
public enum DHSpaceTurretFccUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHSpaceTurretTccUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretBodyEntry(string id, string name, float altitude)
{
    public readonly string Id = id;
    public readonly string Name = name;
    public readonly float Altitude = altitude;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccState(
    bool seated,
    int caliber,
    int barrels,
    int shellsPerSalvo,
    int ammo,
    int ammoMax,
    float traverse,
    float elevation,
    float? autoTraverse,
    float? autoElevation,
    bool aimed,
    bool ready,
    string status,
    DHSpaceTurretAimMode mode,
    List<DHSpaceTurretBodyEntry> bodies,
    string? selectedBody,
    float targetZone,
    string planetaryCode,
    float solutionTraverse,
    float solutionElevation) : BoundUserInterfaceState
{
    public readonly bool Seated = seated;
    public readonly int Caliber = caliber;
    public readonly int Barrels = barrels;
    public readonly int ShellsPerSalvo = shellsPerSalvo;
    public readonly int Ammo = ammo;
    public readonly int AmmoMax = ammoMax;
    public readonly float Traverse = traverse;
    public readonly float Elevation = elevation;
    public readonly float? AutoTraverse = autoTraverse;
    public readonly float? AutoElevation = autoElevation;
    public readonly bool Aimed = aimed;
    public readonly bool Ready = ready;
    public readonly string Status = status;
    public readonly DHSpaceTurretAimMode Mode = mode;
    public readonly List<DHSpaceTurretBodyEntry> Bodies = bodies;
    public readonly string? SelectedBody = selectedBody;
    public readonly float TargetZone = targetZone;
    public readonly string PlanetaryCode = planetaryCode;
    public readonly float SolutionTraverse = solutionTraverse;
    public readonly float SolutionElevation = solutionElevation;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretTccState(float traverse, float elevation, float? autoTraverse, float? autoElevation, string status)
    : BoundUserInterfaceState
{
    public readonly float Traverse = traverse;
    public readonly float Elevation = elevation;
    public readonly float? AutoTraverse = autoTraverse;
    public readonly float? AutoElevation = autoElevation;
    public readonly string Status = status;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccSelectBodyMessage(string body) : BoundUserInterfaceMessage
{
    public readonly string Body = body;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccSetModeMessage(DHSpaceTurretAimMode mode) : BoundUserInterfaceMessage
{
    public readonly DHSpaceTurretAimMode Mode = mode;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccSetCoordsMessage(string? body, Vector2 position, string planetaryCode)
    : BoundUserInterfaceMessage
{
    public readonly string? Body = body;
    public readonly Vector2 Position = position;
    public readonly string PlanetaryCode = planetaryCode;
}

/// <summary>Авто: начать доворот на решение; ручной — сразу залп (с риском промаха).</summary>
[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccFireMessage(string? body, Vector2 position, string planetaryCode, bool fireNow)
    : BoundUserInterfaceMessage
{
    public readonly string? Body = body;
    public readonly Vector2 Position = position;
    public readonly string PlanetaryCode = planetaryCode;
    public readonly bool FireNow = fireNow;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretTccSetAnglesMessage(float traverse, float elevation) : BoundUserInterfaceMessage
{
    public readonly float Traverse = traverse;
    public readonly float Elevation = elevation;
}

[Serializable, NetSerializable]
public sealed partial class DHSpaceTurretEnterDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHSpaceTurretAmmoLoadDoAfterEvent : SimpleDoAfterEvent;
