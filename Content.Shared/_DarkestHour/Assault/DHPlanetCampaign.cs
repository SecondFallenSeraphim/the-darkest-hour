using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Assault;

// Планетарная кампания Осады + орбита авианосца (tacmap stubs PR #22; S0 orbit/engines APIs).
//
// Соглашение координат (долгота / угол орбиты):
//   • OrbitAngle ∈ [0, τ): радианы, 0 = +X на карте поверхности тела (восток), рост против часовой
//     стрелки в мировых XY поверхности (стандартный Atan2(Y, X)).
//   • «Долгота» в градусах для UI/двигателей: λ° = OrbitAngle · 180/π, нормализация [0, 360).
//   • Точка поверхности (x, y) → угол = Atan2(y, x); покрытие = |Δangle| ≤ CoverageHalfAngle.
//   • На карте системы маркер: body.Position + (cos θ, sin θ) · (Radius + DisplayOrbitAltitude).
//   • Экранный ToPixel зеркалит Y только при отрисовке; мировые углы не инвертируются.
//   • Мягкие пояса карт секторов — позже (CenterAngle / HalfWidth на секторе уже заготовлены).

/// <summary>
/// Состояние планетарной кампании Осады (сектора + орбита авианосца).
/// Имена совпадают с docs/planet-sectors-siege-update-proposals.md — граф секторов заполнит отдельный PR;
/// tacmap читает снимок <see cref="DHOperationMapState"/>.
/// </summary>
[RegisterComponent]
public sealed partial class DHPlanetCampaignStateComponent : Component
{
    /// <summary>Id графа секторов (<see cref="DHPlanetSectorGraphPrototype"/>).</summary>
    [DataField]
    public ProtoId<DHPlanetSectorGraphPrototype> Graph = "DHSiegeSectorGraph";

    /// <summary>Секторы операции (id → данные). Пусто — tacmap строит stub из контрольных точек.</summary>
    [DataField]
    public List<DHPlanetSectorEntry> Sectors = new();

    /// <summary>Орбита имперского авианосца (один state на носитель).</summary>
    [DataField]
    public DHCarrierOrbitState Orbit = new();

    /// <summary>Звёздная система целевой планеты (REP-27).</summary>
    [DataField]
    public string System = "DHSystemREP27";

    /// <summary>Id небесного тела (Terminus = P7).</summary>
    [DataField]
    public string Body = "P7";

    /// <summary>true после загрузки сектора(ов); очки командования — только с секторных флагштоков.</summary>
    [DataField]
    public bool SectorScoring = true;

    [ViewVariables]
    public bool Loaded;

    /// <summary>Корпус авианосца (hull), если уже заспавнен.</summary>
    [ViewVariables]
    public EntityUid? CarrierHull;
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
    /// <see cref="DHSiegeOpsLattice"/> или LayoutX/Y. Прототип/пояс 0…2 → смещение −1 при записи.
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

    /// <summary>Центр мягкого пояса долготы (радианы). S1 заполнит по картам.</summary>
    [DataField]
    public float CenterAngle;

    /// <summary>Полуширина пояса (радианы). π = весь диск (stub Terminus).</summary>
    [DataField]
    public float HalfWidth = MathF.PI;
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

/// <summary>Орбита авианосца — shared state для UI и систем ОБ/ПКО/РЭБ / двигателей (TDH-28).</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHCarrierOrbitState
{
    [DataField]
    public DHCarrierOrbitMode Mode = DHCarrierOrbitMode.HighOrbit;

    /// <summary>Сектор, над которым стоит авианосец (null в HighOrbit / Transit / ParkedExternal).</summary>
    [DataField]
    public string? OverSector;

    /// <summary>Непрерывный угол на кольце вокруг планеты, радианы 0…τ.</summary>
    [DataField]
    public float OrbitAngle;

    /// <summary>Угловая скорость орбиты, рад/с (марш / ротация; TDH-28).</summary>
    [DataField]
    public float AngularRate;

    /// <summary>Половина угла дуги покрытия ОБ/РЭБ (радианы).</summary>
    [DataField]
    public float CoverageHalfAngle = MathF.PI / 2f;

    /// <summary>Высота отображаемой орбиты над радиусом тела на карте системы, м.</summary>
    [DataField]
    public float DisplayOrbitAltitude = 8000f;

    /// <summary>
    /// Пунктирный путь транзита в координатах звёздной системы (карта разрыва). Пусто — только кольцо.
    /// </summary>
    [DataField]
    public List<Vector2> TransitPath = new();

    /// <summary>Курс / attitude корпуса (радианы), для турелей позже.</summary>
    [DataField]
    public float Attitude;

    [DataField]
    public bool ManeuverBusy;

    [DataField]
    public bool CruiseBusy;

    /// <summary>
    /// Накопленное непрерывное время AtmosphereHover. Сбрасывается при выходе из атмосферы.
    /// Лимит — <see cref="DHCarrierOpsZone.AtmosphereHoverLimit"/> (6 мин) → premature crash.
    /// </summary>
    [DataField]
    public TimeSpan AtmosphereHoverElapsed;

    /// <summary>Цель текущего манёвра по долготе (радианы); null — нет активного хода.</summary>
    [ViewVariables]
    public float? ManeuverTargetAngle;

    /// <summary>До какого момента действует уклонение (Evasion) от манёвровых двигателей.</summary>
    [ViewVariables]
    public TimeSpan? EvasionUntil;

    /// <summary>До какого момента занят марш (транзит к телу).</summary>
    [ViewVariables]
    public TimeSpan? CruiseUntil;

    /// <summary>
    /// true — игрок нажал Park/Orbit и авианосец на орбите (кольцо на карте).
    /// Без этого оверлей орбиты не рисуется (только путь транзита / маркер).
    /// </summary>
    [DataField]
    public bool OrbitEngaged;

    /// <summary>
    /// После текущего транзита включить <see cref="OrbitEngaged"/> (Park далеко от точки входа).
    /// </summary>
    [ViewVariables]
    public bool EngageOrbitOnArrival;
}

/// <summary>Снимок «Карты операции» для консоли наблюдения (BUI).</summary>
[Serializable, NetSerializable]
public sealed class DHOperationMapState
{
    public List<DHPlanetSectorEntry> Sectors = new();
    public DHCarrierOrbitState Orbit = new();

    /// <summary>Активный сектор (авиаконсоль / текущая карта); null — нет подсветки.</summary>
    public string? ActiveSectorId;

    /// <summary>true — данные синтезированы stub’ом (нет заполненного <see cref="DHPlanetCampaignStateComponent"/>).</summary>
    public bool IsStub;

    /// <summary>Краткий статус для легенды (локализованная строка с сервера).</summary>
    public string StatusText = string.Empty;
}

/// <summary>Математика угла орбиты / покрытия (без EntitySystem).</summary>
public static class DHCarrierOrbitMath
{
    public static float Normalize(float radians)
    {
        var x = radians % MathF.Tau;
        if (x < 0f)
            x += MathF.Tau;
        return x;
    }

    public static float NormalizeDegrees(float degrees)
    {
        var x = degrees % 360f;
        if (x < 0f)
            x += 360f;
        return x;
    }

    public static float ToDegrees(float radians) => NormalizeDegrees(radians * (180f / MathF.PI));

    public static float ToRadians(float degrees) => Normalize(degrees * (MathF.PI / 180f));

    /// <summary>Кратчайшая подписанная разность to − from в (−π, π].</summary>
    public static float Delta(float fromRad, float toRad)
    {
        var d = Normalize(toRad) - Normalize(fromRad);
        if (d > MathF.PI)
            d -= MathF.Tau;
        else if (d <= -MathF.PI)
            d += MathF.Tau;
        return d;
    }

    public static float AbsDelta(float a, float b) => MathF.Abs(Delta(a, b));

    public static bool InArc(float pointRad, float centerRad, float halfWidthRad)
    {
        if (halfWidthRad >= MathF.PI)
            return true;

        return AbsDelta(centerRad, pointRad) <= halfWidthRad;
    }

    /// <summary>Угол точки поверхности: Atan2(y, x) ∈ [0, τ). У начала координат — 0.</summary>
    public static float SurfaceAngle(Vector2 surfaceXy)
    {
        if (surfaceXy.LengthSquared() < 0.0001f)
            return 0f;

        return Normalize(MathF.Atan2(surfaceXy.Y, surfaceXy.X));
    }

    public static bool Covers(DHCarrierOrbitState orbit, float surfaceAngleRad) =>
        InArc(surfaceAngleRad, orbit.OrbitAngle, orbit.CoverageHalfAngle);

    public static bool CoversPoint(DHCarrierOrbitState orbit, Vector2 surfaceXy) =>
        Covers(orbit, SurfaceAngle(surfaceXy));

    public static Vector2 OrbitMarkerPosition(Vector2 bodyPosition, float bodyRadius, float displayAltitude,
        float orbitAngleRad)
    {
        var radius = bodyRadius + MathF.Max(0f, displayAltitude);
        var a = Normalize(orbitAngleRad);
        return bodyPosition + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
    }

    /// <summary>Первый сектор, чей пояс содержит угол; иначе null.</summary>
    public static string? SectorAt(IReadOnlyList<DHPlanetSectorEntry> sectors, float orbitAngleRad)
    {
        foreach (var sector in sectors)
        {
            if (InArc(orbitAngleRad, sector.CenterAngle, sector.HalfWidth))
                return sector.Id;
        }

        return null;
    }
}

/// <summary>
/// Лимит AtmosphereHover исчерпан — Assault rule запускает существующий crash pipeline.
/// </summary>
[ByRefEvent]
public record struct DHCarrierAtmosphereTimeoutEvent;
