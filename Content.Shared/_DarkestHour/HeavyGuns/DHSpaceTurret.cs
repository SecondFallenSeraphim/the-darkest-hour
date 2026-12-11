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

/// <summary>Домен FCC/TCC: грунт (поверхность тела) или космос (корабль / грид в системе).</summary>
[Serializable, NetSerializable]
public enum DHSpaceTurretDomain : byte
{
    Ground,
    Space,
}

/// <summary>
/// Решение огня: Direct — текущая точка; Laser — точное, плохо / блокируется в движении;
/// Lead — упреждение по относительной скорости; Manual — огонь по текущим углам TCC (быстрее, риск промаха).
/// Direct/Laser/Lead требуют доворота traverse+elevation как у наземной ОБ (авто медленнее/безопаснее).
/// </summary>
[Serializable, NetSerializable]
public enum DHSpaceTurretSolution : byte
{
    Direct,
    Laser,
    Lead,
    Manual,
}

/// <summary>Устарело: Auto≈Direct+доворот, Manual≈Manual. Оставлено для совместимости сообщений.</summary>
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

    /// <summary>Ручной доворот (TCC / Manual) быстрее авто.</summary>
    [DataField]
    public float ManualSlewRate = 12f;

    /// <summary>Порог «наведено» для безопасного авто-залпа, градусы.</summary>
    [DataField]
    public float AutoReadyTolerance = 1.5f;

    /// <summary>Если ошибка traverse/elevation больше этого — ручной залп считается промахом.</summary>
    [DataField]
    public float ManualMissTolerance = 8f;

    /// <summary>Скорость собственной сетки (м/с), выше которой Laser деградирует / блокируется.</summary>
    [DataField]
    public float LaserMotionBlockSpeed = 8f;

    /// <summary>Дальность корабль-корабль в координатах системы, м.</summary>
    [DataField]
    public float SpaceRange = 25000f;

    /// <summary>Шанс попадания по гриду цели (как ПКО).</summary>
    [DataField]
    public float HitChance = 0.65f;

    /// <summary>Прямой урон корпусу авианосца / кораблю при попадании.</summary>
    [DataField]
    public float HullDamage = 8f;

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

    /// <summary>Лестница на вакуумной крыше у башни — выход в космос и вход снаружи.</summary>
    [ViewVariables]
    public EntityUid? ExteriorLadder;

    /// <summary>Парная лестница в герметичном корпусе — выход вниз в корабль.</summary>
    [ViewVariables]
    public EntityUid? HullLadder;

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

/// <summary>Куда ведёт люк космической турели.</summary>
[Serializable, NetSerializable]
public enum DHSpaceTurretHatchDestination : byte
{
    /// <summary>Вход снаружи в интерьер (если люк стоит снаружи).</summary>
    Enter = 0,

    /// <summary>Выход в герметичный корпус (к лестнице внизу).</summary>
    Hull = 1,

    /// <summary>Выход на вакуумную крышу / в космос у башни.</summary>
    Exterior = 2,
}

/// <summary>Люк: вход в башню или выход в корпус / на крышу.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretHatchComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;

    /// <summary>Куда телепортирует люк при клике.</summary>
    [DataField, AutoNetworkedField]
    public DHSpaceTurretHatchDestination Destination = DHSpaceTurretHatchDestination.Exterior;

    /// <summary>Устарело: true ≡ Exterior, false ≡ Enter. Читается только если Destination не задан явно в YAML через legacy.</summary>
    [DataField("exit")]
    public bool? Exit;
}

/// <summary>Лестница у космической турели: подъём/спуск ведёт в интерьер башни, а не на соседний Z.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSpaceTurretLadderComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Turret;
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

    /// <summary>Цель в космосе (грид / шаттл).</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? SelectedTarget;

    [DataField, AutoNetworkedField]
    public DHSpaceTurretDomain Domain = DHSpaceTurretDomain.Ground;

    [DataField, AutoNetworkedField]
    public DHSpaceTurretSolution Solution = DHSpaceTurretSolution.Direct;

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
public sealed class DHSpaceTurretShipEntry(NetEntity target, string name, float range)
{
    public readonly NetEntity Target = target;
    public readonly string Name = name;
    public readonly float Range = range;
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
    DHSpaceTurretDomain domain,
    DHSpaceTurretSolution solution,
    List<DHSpaceTurretBodyEntry> bodies,
    string? selectedBody,
    List<DHSpaceTurretShipEntry> ships,
    NetEntity? selectedTarget,
    float targetZone,
    string planetaryCode,
    float solutionTraverse,
    float solutionElevation,
    bool laserBlocked,
    float ownSpeed) : BoundUserInterfaceState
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
    public readonly DHSpaceTurretDomain Domain = domain;
    public readonly DHSpaceTurretSolution Solution = solution;
    public readonly List<DHSpaceTurretBodyEntry> Bodies = bodies;
    public readonly string? SelectedBody = selectedBody;
    public readonly List<DHSpaceTurretShipEntry> Ships = ships;
    public readonly NetEntity? SelectedTarget = selectedTarget;
    public readonly float TargetZone = targetZone;
    public readonly string PlanetaryCode = planetaryCode;
    public readonly float SolutionTraverse = solutionTraverse;
    public readonly float SolutionElevation = solutionElevation;
    public readonly bool LaserBlocked = laserBlocked;
    public readonly float OwnSpeed = ownSpeed;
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
public sealed class DHSpaceTurretFccSelectTargetMessage(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccSetDomainMessage(DHSpaceTurretDomain domain) : BoundUserInterfaceMessage
{
    public readonly DHSpaceTurretDomain Domain = domain;
}

[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccSetSolutionMessage(DHSpaceTurretSolution solution) : BoundUserInterfaceMessage
{
    public readonly DHSpaceTurretSolution Solution = solution;
}

/// <summary>Совместимость: Auto→Direct, Manual→Manual.</summary>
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

/// <summary>
/// Ground: body+position; Space: Target ship. FireNow=false — доворот на решение (Direct/Laser/Lead);
/// FireNow=true — залп (Manual всегда сразу).
/// </summary>
[Serializable, NetSerializable]
public sealed class DHSpaceTurretFccFireMessage(
    string? body,
    Vector2 position,
    string planetaryCode,
    NetEntity? target,
    bool fireNow) : BoundUserInterfaceMessage
{
    public readonly string? Body = body;
    public readonly Vector2 Position = position;
    public readonly string PlanetaryCode = planetaryCode;
    public readonly NetEntity? Target = target;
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
