using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Состояние планетарной кампании Осады (сектора + орбита авианосца).
/// Имена совпадают с docs/planet-sectors-siege-update-proposals.md — граф секторов заполнит отдельный PR;
/// tacmap читает снимок <see cref="DHOperationMapState"/>.
/// </summary>
[RegisterComponent]
public sealed partial class DHPlanetCampaignStateComponent : Component
{
    /// <summary>Секторы операции (id → данные). Пусто — tacmap строит stub из контрольных точек.</summary>
    [DataField]
    public List<DHPlanetSectorEntry> Sectors = new();

    /// <summary>Орбита имперского авианосца (один state на носитель).</summary>
    [DataField]
    public DHCarrierOrbitState Orbit = new();
}

/// <summary>Сектор планеты: отдельная карта (или stub до нарезки).</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHPlanetSectorEntry
{
    [DataField(required: true)]
    public string Id = string.Empty;

    /// <summary>Отображаемое имя (уже локализованная строка или LocId-резолв на сервере).</summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>Соседи по дорожным тоннелям (граф).</summary>
    [DataField]
    public List<string> Neighbors = new();

    /// <summary>Позиция узла на «Карте операции» (условные единицы UI; для 3×3 обычно = OpsX/OpsY).</summary>
    [DataField]
    public float LayoutX;

    [DataField]
    public float LayoutY;

    /// <summary>
    /// Индекс ячейки 3×3 ops-решётки (−1…+1). null — ещё не размечен; UI берёт
    /// <see cref="DHSiegeOpsLattice"/> или LayoutX/Y.
    /// </summary>
    [DataField]
    public sbyte? OpsX;

    [DataField]
    public sbyte? OpsY;

    /// <summary>Ячейка 3×3 задана явно.</summary>
    public bool HasOpsCell => OpsX != null && OpsY != null;

    /// <summary>Чей сектор (доминирующий контроль / владелец stub).</summary>
    [DataField]
    public DHAssaultFaction? Owner;

    /// <summary>Мачты / флагштоки / ключевые объекты сектора.</summary>
    [DataField]
    public List<DHPlanetSectorMast> Masts = new();

    /// <summary>Слоты орбиты, с которых ОБ/РЭБ бьют этот сектор (обычно сам id).</summary>
    [DataField]
    public List<string> OrbitSlots = new();
}

/// <summary>Мачта / флагшток / объект инфраструктуры на карте операции.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHPlanetSectorMast
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField]
    public string Name = string.Empty;

    /// <summary>Онлайн: объект работает (питание / не заглушён / не оспорен — по правилам заполняющей системы).</summary>
    [DataField]
    public bool Online;

    [DataField]
    public DHAssaultFaction? Owner;
}

/// <summary>Режим орбиты авианосца (дискретная станция + непрерывный угол для дуги покрытия).</summary>
[Serializable, NetSerializable]
public enum DHCarrierOrbitMode : byte
{
    HighOrbit,
    SectorStation,
    AtmosphereHover,
    Transit,
    ParkedExternal,
}

/// <summary>Орбита авианосца — shared state для UI и будущих систем ОБ/ПКО/РЭБ.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHCarrierOrbitState
{
    [DataField]
    public DHCarrierOrbitMode Mode = DHCarrierOrbitMode.HighOrbit;

    /// <summary>Сектор, над которым стоит авианосец (null в HighOrbit / Transit / ParkedExternal).</summary>
    [DataField]
    public string? OverSector;

    /// <summary>Непрерывный угол на кольце вокруг планеты, радианы 0…τ (отрисовка дуги покрытия).</summary>
    [DataField]
    public float OrbitAngle;

    /// <summary>Половина угла дуги покрытия ОБ/РЭБ (радианы).</summary>
    [DataField]
    public float CoverageHalfAngle = 0.55f;

    /// <summary>Курс / attitude корпуса (радианы), для турелей позже.</summary>
    [DataField]
    public float Attitude;

    [DataField]
    public bool ManeuverBusy;

    [DataField]
    public bool CruiseBusy;
}

/// <summary>
/// Маркер загруженного сектора на карте поверхности (совпадает с sector-graph PR #23).
/// Пилотские консоли читают <see cref="Sector"/> для подсветки ячейки 3×3.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSectorMapComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public string Sector = string.Empty;
}

/// <summary>Снимок «Карты операции» для overwatch / авиаконсолей (BUI).</summary>
[Serializable, NetSerializable]
public sealed class DHOperationMapState
{
    public List<DHPlanetSectorEntry> Sectors = new();
    public DHCarrierOrbitState Orbit = new();

    /// <summary>true — данные синтезированы stub’ом (нет заполненного <see cref="DHPlanetCampaignStateComponent"/>).</summary>
    public bool IsStub;

    /// <summary>Краткий статус для легенды (локализованная строка с сервера).</summary>
    public string StatusText = string.Empty;

    /// <summary>Сектор под курсором интереса (штурмовик / выделенная ячейка); подсветка на 3×3.</summary>
    public string? ActiveSectorId;
}
