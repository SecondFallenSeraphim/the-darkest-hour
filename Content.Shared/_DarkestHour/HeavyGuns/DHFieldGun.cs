using System.Numerics;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Pulling.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.HeavyGuns;

// Пехотные пушки (решение автора 2026-10-25): Республика — 90 мм на базе, Империя — 75 мм на авианосце (спуск на
// поверхность на корабле или сброс с парашютом на маяк). Наводчик выставляет горизонтальный угол (сектор от
// направления лафета) и угол возвышения; дальность — по баллистике от снаряда и угла. До ~10° — прямая наводка
// (снаряд летит снарядом и бьёт в первое препятствие), выше — навесной огонь (перелетает препятствия и падает
// в расчётной точке, как мина). Обслуживает 1–2 человека: если зарядить, пока за прицелом другой, — быстрее.

// Доработка (решение автора 2026-12-03): ствол отдельным слоем ходит по наводке и укорачивается с возвышением, вспышка
// и откат ствола при выстреле; стрельба без закрепления (пушку откатывает, разброс больше); инерция при буксировке;
// взрывы толкают незакреплённую пушку; щит прикрывает расчёт от пуль и осколков спереди; прямой наводкой снаряд
// проходит над мешками и баррикадами у самой пушки; подкалиберный рикошетит от брони под острым углом; поломки
// узлов (прицел, колесо, ствол) с ремонтом сваркой; карта в окне наводчика; дымовой, осветительный, картечь и
// кумулятивный (90 мм); заряжание из соседнего ящика; гильзы.

/// <summary>Узлы пушки, которые выводит из строя попадание.</summary>
[Serializable, NetSerializable]
public enum DHFieldGunPart : byte
{
    /// <summary>Прицел: разброс вдвое больше.</summary>
    Sight,

    /// <summary>Колесо: не катить и не буксировать.</summary>
    Wheel,

    /// <summary>Ствол: не стрелять.</summary>
    Barrel,
}

/// <summary>Слои спрайта пушки: лафет, ствол (поворачивается по наводке), вспышка выстрела.</summary>
[Serializable, NetSerializable]
public enum DHFieldGunLayers : byte
{
    Carriage,
    Barrel,
    Flash,
}

/// <summary>Пехотная пушка на колёсном лафете.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHFieldGunComponent : Component
{
    [DataField]
    public int Caliber = 75;

    /// <summary>Сектор горизонтальной наводки в каждую сторону от направления лафета, градусы.</summary>
    [DataField]
    public float Traverse = 30f;

    [DataField]
    public float MinElevation;

    [DataField]
    public float MaxElevation = 65f;

    /// <summary>До этого угла возвышения — прямая наводка, выше — навесной огонь.</summary>
    [DataField]
    public float DirectFireMaxElevation = 10f;

    /// <summary>Заряжание, когда за прицелом другой номер расчёта.</summary>
    [DataField]
    public TimeSpan LoadTime = TimeSpan.FromSeconds(2);

    /// <summary>Заряжание в одиночку (встать от прицела, взять снаряд, вернуться).</summary>
    [DataField]
    public TimeSpan SoloLoadTime = TimeSpan.FromSeconds(5);

    /// <summary>После выстрела — откат, гильза: раньше не зарядить.</summary>
    [DataField]
    public TimeSpan ReloadTime = TimeSpan.FromSeconds(3);

    /// <summary>Разброс по направлению, градусы.</summary>
    [DataField]
    public float AzimuthSpread = 1f;

    /// <summary>Разброс по дальности, доля.</summary>
    [DataField]
    public float RangeSpread = 0.04f;

    /// <summary>Скорость того, кто катит пушку (множитель).</summary>
    [DataField]
    public float TowSpeed = 0.6f;

    /// <summary>Ускорение того, кто катит пушку (множитель): тяжёлую не разогнать и не остановить сразу.</summary>
    [DataField]
    public float TowAcceleration = 0.4f;

    /// <summary>Выстрел без закрепления: на сколько клеток откатывает пушку.</summary>
    [DataField]
    public float RecoilDistance = 1.5f;

    /// <summary>Выстрел без закрепления: множитель разброса.</summary>
    [DataField]
    public float UnanchoredSpread = 3f;

    /// <summary>Щит держит пули и осколки, летящие спереди в пределах этого угла от направления лафета, градусы.</summary>
    [DataField]
    public float ShieldArc = 45f;

    [DataField]
    public float ShieldBlockChance = 0.85f;

    /// <summary>Прямой наводкой снаряд проходит над низкими препятствиями (мешки, баррикады) на этом расстоянии, м.</summary>
    [DataField]
    public float Clearance = 2.5f;

    /// <summary>Попадание с уроном не меньше этого может вывести из строя узел.</summary>
    [DataField]
    public float PartBreakDamage = 25f;

    [DataField]
    public float PartBreakChance = 0.3f;

    /// <summary>Ремонт одного узла сваркой, с.</summary>
    [DataField]
    public float RepairTime = 6f;

    /// <summary>Стреляная гильза (падает у казённика).</summary>
    [DataField]
    public EntProtoId? Casing;

    /// <summary>Ящик со снарядами ближе этого — заряжают прямо из него.</summary>
    [DataField]
    public float CrateRange = 1.6f;

    /// <summary>Горизонтальный угол наводки, градусы; плюс — вправо от направления лафета.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Azimuth;

    [ViewVariables, AutoNetworkedField]
    public float Elevation = 5f;

    /// <summary>Счётчик выстрелов: клиент по нему играет вспышку и откат ствола.</summary>
    [ViewVariables, AutoNetworkedField]
    public int Shots;

    [ViewVariables, AutoNetworkedField]
    public bool SightBroken;

    [ViewVariables, AutoNetworkedField]
    public bool WheelBroken;

    [ViewVariables, AutoNetworkedField]
    public bool BarrelBroken;

    /// <summary>Клиент: последний показанный выстрел и когда он был.</summary>
    [ViewVariables]
    public int SeenShots = -1;

    [ViewVariables]
    public TimeSpan ShotAt;

    /// <summary>Заряженный снаряд (прототип); null — пусто.</summary>
    [ViewVariables]
    public EntProtoId? Loaded;

    [ViewVariables]
    public TimeSpan NextLoad;

    /// <summary>
    /// Целевой сектор обстрела (Siege S4). null / свой id — тот же сектор; id соседа — cross-sector
    /// (навес через ImpactPoint / прямая с map-hop). Не соседний — огонь запрещён.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public string? TargetSector;
}

/// <summary>Снаряд пехотной пушки.</summary>
[RegisterComponent]
public sealed partial class DHFieldGunShellComponent : Component
{
    [DataField]
    public int Caliber = 75;

    [DataField]
    public DHWarhead Warhead = DHWarhead.HighExplosive;

    /// <summary>Предельная дальность (на угле ~43°), м: v²/g для этого снаряда в этой пушке.</summary>
    [DataField]
    public float MaxRange = 100f;

    /// <summary>Скорость полёта при прямой наводке, м/с.</summary>
    [DataField]
    public float DirectSpeed = 35f;

    /// <summary>Наибольший угол возвышения для этого снаряда (подкалиберный — только прямая наводка).</summary>
    [DataField]
    public float MaxElevation = 65f;

    /// <summary>Чем летит при прямой наводке (у картечи — одна пуля, их <see cref="Pellets"/>).</summary>
    [DataField(required: true)]
    public EntProtoId Projectile;

    /// <summary>Картечь: сколько пуль летит конусом (0 — обычный снаряд).</summary>
    [DataField]
    public int Pellets;

    /// <summary>Картечь: полуугол конуса, градусы.</summary>
    [DataField]
    public float PelletSpread = 12f;
}

/// <summary>Снаряд пехотной пушки в полёте (прямая наводка): взрыв при попадании или на дальности падения.</summary>
[RegisterComponent]
public sealed partial class DHFieldShellProjectileComponent : Component
{
    [ViewVariables]
    public DHWarhead Warhead;

    [ViewVariables]
    public int Caliber;

    [ViewVariables]
    public System.Numerics.Vector2 Origin;

    [ViewVariables]
    public float MaxDistance;

    [ViewVariables]
    public bool Done;

    /// <summary>Проходит над низкими препятствиями до этого расстояния от пушки.</summary>
    [ViewVariables]
    public float Clearance;

    /// <summary>
    /// Сколько Z вниз разрешено при падении над проёмом (от угла возвышения при выстреле).
    /// </summary>
    [ViewVariables]
    public int OpeningTransitDepth = 1;

    [ViewVariables]
    public bool Ricocheted;

    [ViewVariables]
    public EntityUid? RicochetFrom;
}

/// <summary>Тяжёлое орудие на колёсах (не пехотная пушка — например, зенитка): кто его тянет, идёт медленнее.</summary>
[RegisterComponent]
public sealed partial class DHTowableComponent : Component
{
    [DataField]
    public float TowSpeed = 0.6f;
}

/// <summary>Тот, кто катит тяжёлую пушку: идёт медленнее.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHTowingComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Modifier = 1f;

    /// <summary>Ускорение и торможение (тяжёлое орудие — по инерции).</summary>
    [DataField, AutoNetworkedField]
    public float Acceleration = 1f;
}

/// <summary>
/// Груз, который сбрасывают с корабля в атмосфере: падает, если оказался за бортом. Садится, только если к нему
/// прицеплено не меньше <see cref="RequiredParachutes"/> парашютов, иначе разбивается.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHParadroppableComponent : Component
{
    [DataField]
    public int RequiredParachutes = 1;

    [DataField, AutoNetworkedField]
    public int Parachutes;
}

public static class DHFieldGunBallistics
{
    /// <summary>Высота ствола над землёй даёт снаряду пролететь немного и при нулевом возвышении.</summary>
    public const float MuzzleHeightDegrees = 2f;

    /// <summary>Дальность падения снаряда при угле возвышения, м.</summary>
    public static float Range(float maxRange, float elevation)
    {
        var angle = MathHelper.DegreesToRadians(Math.Clamp(elevation + MuzzleHeightDegrees, 0f, 88f));
        return maxRange * MathF.Sin(2f * angle);
    }

    /// <summary>
    /// Угол возвышения для дальности: настильный (low) или навесной (high) вариант; null — не достать.
    /// </summary>
    public static float? ElevationFor(float maxRange, float distance, bool high)
    {
        if (maxRange <= 0f || distance > maxRange)
            return null;

        var half = MathHelper.RadiansToDegrees(MathF.Asin(Math.Clamp(distance / maxRange, 0f, 1f))) / 2f;
        var elevation = (high ? 90f - half : half) - MuzzleHeightDegrees;
        return elevation < -MuzzleHeightDegrees ? null : MathF.Max(elevation, 0f);
    }

    /// <summary>Время полёта навесом, с (для игры: дольше на большой дальности и крутой траектории).</summary>
    public static float FlightTime(float range, float elevation)
    {
        return Math.Clamp(2f + range / 30f + elevation / 30f, 3f, 10f);
    }
}

[Serializable, NetSerializable]
public sealed partial class DHFieldGunLoadDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHFieldGunRepairDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Снаряды в ящике рядом с пушкой: прототип, название, сколько.</summary>
[Serializable, NetSerializable]
public sealed class DHFieldGunCrateEntry(string proto, string name, int count)
{
    public readonly string Proto = proto;
    public readonly string Name = name;
    public readonly int Count = count;
}

[Serializable, NetSerializable]
public enum DHFieldGunUiKey : byte
{
    Key,
}

/// <summary>Строка таблицы стрельб: снаряд и дальности на углах <see cref="DHFieldGunState.TableAngles"/>.</summary>
[Serializable, NetSerializable]
public sealed class DHFieldGunTableRow(string name, float maxElevation, List<int> ranges)
{
    public readonly string Name = name;
    public readonly float MaxElevation = maxElevation;
    public readonly List<int> Ranges = ranges;
}

/// <summary>Метка ЛЦУ для наводчика: дистанция и горизонтальный угол относительно лафета (вне сектора — за ним).</summary>
[Serializable, NetSerializable]
public sealed class DHFieldGunMarkEntry(int code, float distance, float azimuth, string? sector = null)
{
    public readonly int Code = code;
    public readonly float Distance = distance;
    public readonly float Azimuth = azimuth;

    /// <summary>Сектор метки (null — тот же, что у пушки).</summary>
    public readonly string? Sector = sector;
}

/// <summary>Соседний сектор для выбора цели (Siege S4).</summary>
[Serializable, NetSerializable]
public sealed class DHFieldGunSectorEntry(string id, string name)
{
    public readonly string Id = id;
    public readonly string Name = name;
}

[Serializable, NetSerializable]
public sealed class DHFieldGunState(
    int caliber,
    float azimuth,
    float elevation,
    float traverse,
    float minElevation,
    float maxElevation,
    float directMax,
    string? loaded,
    float? loadedMaxRange,
    float loadedMaxElevation,
    int? predictedRange,
    bool deployed,
    bool ready,
    string status,
    List<int> tableAngles,
    List<DHFieldGunTableRow> table,
    List<DHFieldGunMarkEntry> marks) : BoundUserInterfaceState
{
    public readonly int Caliber = caliber;
    public readonly float Azimuth = azimuth;
    public readonly float Elevation = elevation;
    public readonly float Traverse = traverse;
    public readonly float MinElevation = minElevation;
    public readonly float MaxElevation = maxElevation;
    public readonly float DirectMax = directMax;
    public readonly string? Loaded = loaded;

    /// <summary>Предельная дальность заряженного снаряда (для подсказки угла по метке).</summary>
    public readonly float? LoadedMaxRange = loadedMaxRange;

    public readonly float LoadedMaxElevation = loadedMaxElevation;

    public readonly int? PredictedRange = predictedRange;
    public readonly bool Deployed = deployed;
    public readonly bool Ready = ready;
    public readonly string Status = status;
    public readonly List<int> TableAngles = tableAngles;
    public readonly List<DHFieldGunTableRow> Table = table;

    /// <summary>Метки ЛЦУ своей стороны: дистанция и горизонтальный угол до них.</summary>
    public readonly List<DHFieldGunMarkEntry> Marks = marks;

    /// <summary>Где пушка и куда смотрит лафет (мировые координаты и угол, радианы) — для карты.</summary>
    public Vector2 Position;

    public float Facing;

    /// <summary>Тактическая карта (null — пушка не на поверхности).</summary>
    public DHOverwatchState? Map;

    /// <summary>Снаряды этого калибра в ящиках рядом.</summary>
    public List<DHFieldGunCrateEntry> Crate = new();

    /// <summary>Выведенные из строя узлы (названия).</summary>
    public List<string> Faults = new();

    /// <summary>Не закреплена: стрелять можно, но откатит и разброс больше.</summary>
    public bool Unanchored;

    /// <summary>Текущий сектор пушки (null — граф секторов не загружен).</summary>
    public string? CurrentSector;

    /// <summary>Выбранный целевой сектор (null / CurrentSector — локально).</summary>
    public string? TargetSector;

    /// <summary>Соседи для cross-sector огня.</summary>
    public List<DHFieldGunSectorEntry> NeighborSectors = new();
}

[Serializable, NetSerializable]
public sealed class DHFieldGunAimMessage(float azimuth, float elevation, string? targetSector = null) : BoundUserInterfaceMessage
{
    public readonly float Azimuth = azimuth;
    public readonly float Elevation = elevation;

    /// <summary>null / пусто — свой сектор; иначе id соседа.</summary>
    public readonly string? TargetSector = targetSector;
}

[Serializable, NetSerializable]
public sealed class DHFieldGunFireMessage : BoundUserInterfaceMessage;

/// <summary>Зарядить снаряд из ящика рядом.</summary>
[Serializable, NetSerializable]
public sealed class DHFieldGunLoadCrateMessage(string proto) : BoundUserInterfaceMessage
{
    public readonly string Proto = proto;
}

/// <summary>Кто катит пушку, идёт со скоростью лафета (общая система: движение предсказывается клиентом).</summary>
public sealed partial class DHFieldGunTowSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHFieldGunComponent, PullStartedMessage>(OnPullStarted);
        SubscribeLocalEvent<DHFieldGunComponent, PullStoppedMessage>(OnPullStopped);
        SubscribeLocalEvent<DHTowableComponent, PullStartedMessage>(OnTowablePullStarted);
        SubscribeLocalEvent<DHTowableComponent, PullStoppedMessage>(OnTowablePullStopped);
        SubscribeLocalEvent<DHTowingComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<DHTowingComponent, RefreshFrictionModifiersEvent>(OnRefreshFriction);
        SubscribeLocalEvent<DHFieldGunComponent, BeingPulledAttemptEvent>(OnBeingPulledAttempt);
    }

    /// <summary>Разбитое колесо: пушку не сдвинуть.</summary>
    private void OnBeingPulledAttempt(Entity<DHFieldGunComponent> ent, ref BeingPulledAttemptEvent args)
    {
        if (ent.Comp.WheelBroken)
            args.Cancel();
    }

    private void OnPullStarted(Entity<DHFieldGunComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            StartTowing(args.PullerUid, ent.Comp.TowSpeed, ent.Comp.TowAcceleration);
    }

    private void OnPullStopped(Entity<DHFieldGunComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            StopTowing(args.PullerUid);
    }

    private void OnTowablePullStarted(Entity<DHTowableComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            StartTowing(args.PullerUid, ent.Comp.TowSpeed);
    }

    private void OnTowablePullStopped(Entity<DHTowableComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            StopTowing(args.PullerUid);
    }

    private void StartTowing(EntityUid puller, float speed, float acceleration = 1f)
    {
        var towing = EnsureComp<DHTowingComponent>(puller);
        towing.Modifier = speed;
        towing.Acceleration = acceleration;
        Dirty(puller, towing);
        _movement.RefreshMovementSpeedModifiers(puller);
        _movement.RefreshFrictionModifiers(puller);
    }

    private void StopTowing(EntityUid puller)
    {
        RemComp<DHTowingComponent>(puller);
        _movement.RefreshMovementSpeedModifiers(puller);
        _movement.RefreshFrictionModifiers(puller);
    }

    /// <summary>Тяжёлая пушка: разгоняется медленно и катится, когда перестаёшь толкать.</summary>
    private void OnRefreshFriction(Entity<DHTowingComponent> ent, ref RefreshFrictionModifiersEvent args)
    {
        if (ent.Comp.Acceleration >= 1f || ent.Comp.Acceleration <= 0f)
            return;

        args.ModifyAcceleration(ent.Comp.Acceleration);
        args.ModifyFriction(1f, ent.Comp.Acceleration);
    }

    private void OnRefreshSpeed(Entity<DHTowingComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(ent.Comp.Modifier, ent.Comp.Modifier);
    }
}
