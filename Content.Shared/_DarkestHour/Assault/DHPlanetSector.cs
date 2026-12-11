using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

// Siege multi-sector planet (author 2026-12-10): sector graph stubs + 10-tile tunnel mouths.
// Shared with map-gen PRs (#20 Spaceport, #21 MilitaryBase) and Operation tacmap (#22).

namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Horizontal Siege sector (author 2026-12-10): one surface map (+ Z stack) in the planet graph.
/// Sector graph / tunnel map-hop systems own runtime wiring; map generators place matching ids.
/// </summary>
[Prototype("dhPlanetSector")]
public sealed partial class DHPlanetSectorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId Name = string.Empty;

    [DataField]
    public LocId? Description;

    /// <summary>Краткое имя для UI челнока / tacmap.</summary>
    [DataField]
    public LocId? ShortName;

    /// <summary>Surface map path for this sector (Z0). Levels come from the station's DHPlanetBase.</summary>
    [DataField]
    public ResPath? MapPath;

    /// <summary>Neighbor sector prototype ids (tunnel stubs on the map should match these).</summary>
    [DataField]
    public List<string> Neighbors = new();

    /// <summary>Republic garrison spawn / home sector.</summary>
    [DataField]
    public bool RepublicHome;

    /// <summary>Station entity prototype id (e.g. DHStationMilitaryBase).</summary>
    [DataField]
    public string? StationProto;

    /// <summary>Долгота на кольце орбиты (градусы 0…360) для coverage.</summary>
    [DataField]
    public float OrbitLongitude;

    /// <summary>Очков командования в минуту при удержании сектора.</summary>
    [DataField]
    public int PointsPerMinute = 3;

    [DataField]
    public int CaptureBonus = 40;

    [DataField]
    public DHAssaultFaction? DefaultHolder;

    /// <summary>Метка ЗП на stub-карте (LocId); пусто — без ЗП.</summary>
    [DataField]
    public LocId? LandingZoneName;

    /// <summary>Республике сразу ставить мачту связи (РЛС / ПКО).</summary>
    [DataField]
    public bool PreDeployRepublicMast;

    /// <summary>Размер runtime-stub площадки в тайлах.</summary>
    [DataField]
    public int StubSize = 24;

    /// <summary>
    /// Ячейка 3×3 ops-zone (0…2). MilitaryBase = (1,1). X растёт на восток, Y — на север.
    /// </summary>
    [DataField]
    public int OpsX;

    [DataField]
    public int OpsY;

    /// <summary>Позиция узла на «Карте операции» (обычно совпадает с <see cref="OpsX"/>/<see cref="OpsY"/>).</summary>
    [DataField]
    public float LayoutX;

    [DataField]
    public float LayoutY;
}

/// <summary>Список секторов одной операции (граф).</summary>
[Prototype("dhPlanetSectorGraph")]
public sealed partial class DHPlanetSectorGraphPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<DHPlanetSectorPrototype>> Sectors = new();
}

/// <summary>
/// Map marker for a 10-tile-wide inter-sector tunnel mouth. Transit systems resolve Neighbor to a paired stub.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHSectorTunnelStubComponent : Component
{
    /// <summary>Target sector prototype id (e.g. Spaceport).</summary>
    [DataField(required: true)]
    public string Neighbor = string.Empty;

    /// <summary>Id сектора, на карте которого стоит этот устьевой маркер (заполняет loader).</summary>
    [DataField]
    public string FromSector = string.Empty;

    /// <summary>Cardinal mouth facing the map edge: N / S / E / W.</summary>
    [DataField]
    public string Direction = string.Empty;

    /// <summary>Ширина тоннеля в тайлах (решение автора: 10).</summary>
    [DataField]
    public int Width = 10;

    /// <summary>Парный stub на соседней карте (runtime).</summary>
    [ViewVariables]
    public EntityUid? Pair;
}

/// <summary>Маркер загруженного сектора на его карте поверхности.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSectorMapComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public string Sector = string.Empty;
}

/// <summary>
/// Флагшток сектора: захват как у КП (<see cref="ControlPoints.DHControlPointComponent"/>),
/// PointId = id сектора; при заполненной кампании только такие точки дают очки.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHSectorFlagpoleComponent : Component
{
    [DataField(required: true)]
    public string Sector = string.Empty;
}

/// <summary>Кулдаун после hop через тоннель.</summary>
[RegisterComponent]
public sealed partial class DHSectorTunnelCooldownComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>
/// Метка мачты сектора на ретрансляторе (tacmap / IsLinked). Связь — через <c>DHCommsRelay</c>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSectorCommsMastComponent : Component
{
    [DataField, AutoNetworkedField]
    public string? Sector;
}
