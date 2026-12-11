using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Carrier;

// Живучесть авианосца (план осады п. 19, решения автора 2026-11-19, переделка 2026-12-04). Попадание ПКО (и ПВО) —
// настоящий взрыв в точке корпуса: разрушения, пожары, вторичные взрывы, выбитые машины и консоли рядом (чинятся
// сваркой), в энергетике — гаснет свет и может потечь реактор. Корабль трясёт. Пробоин-заглушек больше нет: дыры в
// корпусе — от самого взрыва, их закрывают надувными стенками с аварийных постов. Ангар попадания не блокируют.
// Непотушенные пожары, выбитые машины и утечки понемногу съедают прочность корабля. Код — DHCarrierDamageSystem.

[Serializable, NetSerializable]
public enum DHCarrierCompartmentKind : byte
{
    /// <summary>Только разрушения на месте попадания, без особых последствий.</summary>
    None,

    /// <summary>Ангар и палуба. С 2026-12-04 попадания вылеты и лифты не блокируют — только разрушения.</summary>
    Hangar,

    /// <summary>Орудийные палубы ОБ: выбитые консоли орудий молчат до ремонта.</summary>
    Guns,

    /// <summary>Мостик и штаб: выбитые консоли мостика, сбои засечки и маскировки.</summary>
    Bridge,

    /// <summary>Энергетика и реактор: пока там выбито оборудование, по кораблю гаснет свет (аварийный остаётся); утечки радиации.</summary>
    Engineering,

    /// <summary>Машинный зал манёвровых двигателей: выбитое оборудование глушит манёвр (долгота / уклонение).</summary>
    ManeuverEngines,

    /// <summary>Машинный зал маршевых двигателей: выбитое оборудование глушит марш (ротация / парковка / транзит).</summary>
    CruiseEngines,
}

/// <summary>Разметка отсеков корабля (генерирует скрипт сборки карты).</summary>
[Prototype("dhCarrierLayout")]
public sealed partial class DHCarrierLayoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<DHCarrierCompartment> Compartments = new();
}

[DataDefinition]
public sealed partial class DHCarrierCompartment
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public DHCarrierCompartmentKind Kind = DHCarrierCompartmentKind.None;

    /// <summary>Клетки грида отсека прямоугольниками (left, bottom, right, top).</summary>
    [DataField(required: true)]
    public List<Box2> Boxes = new();
}

/// <summary>На гриде авианосца: по какой разметке делятся отсеки.</summary>
[RegisterComponent]
public sealed partial class DHCarrierCompartmentsComponent : Component
{
    [DataField(required: true)]
    public ProtoId<DHCarrierLayoutPrototype> Layout;
}

/// <summary>
/// Машина или консоль авианосца, выбитая попаданием: обесточена и искрит, пока её не починят сваркой.
/// </summary>
[RegisterComponent]
public sealed partial class DHCarrierDamagedComponent : Component
{
    [ViewVariables]
    public EntityUid Grid;

    [ViewVariables]
    public string Compartment = string.Empty;

    /// <summary>Была ли машина обесточена до попадания (тогда ремонт питание не включает).</summary>
    [ViewVariables]
    public bool WasDisabled;

    [DataField]
    public float RepairTime = 8f;

    [DataField]
    public float RepairFuel = 3f;

    [ViewVariables]
    public TimeSpan NextSpark;
}

[Serializable, NetSerializable]
public sealed partial class DHCarrierRepairDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Утечка радиации из повреждённого реактора: заваривается сваркой с листом стали в руках.</summary>
[RegisterComponent]
public sealed partial class DHCarrierBreachComponent : Component
{
    [ViewVariables]
    public EntityUid Grid;

    [ViewVariables]
    public string Compartment = string.Empty;

    [DataField]
    public float WeldTime = 10f;

    [DataField]
    public float WeldFuel = 5f;

    /// <summary>Доля воздуха клетки, что уходит наружу за секунду (у утечки реактора — 0).</summary>
    [DataField]
    public float VentFraction;
}

[Serializable, NetSerializable]
public sealed partial class DHCarrierBreachWeldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Схема повреждений: отсеки, выбитое оборудование, утечки, пожары и прочность корабля, на котором стоит консоль.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHCarrierDamageConsoleComponent : Component;

[Serializable, NetSerializable]
public enum DHCarrierDamageUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHCarrierCompartmentRow(string name, DHCarrierCompartmentKind kind, int damaged, int fires,
    int leaks = 0)
{
    public readonly string Name = name;
    public readonly DHCarrierCompartmentKind Kind = kind;
    /// <summary>Выбитых машин и консолей.</summary>
    public readonly int Damaged = damaged;
    public readonly int Fires = fires;
    public readonly int Leaks = leaks;
}

[Serializable, NetSerializable]
public sealed class DHCarrierDamageState(float hull, float maxHull, List<DHCarrierCompartmentRow> rows)
    : BoundUserInterfaceState
{
    public readonly float Hull = hull;
    public readonly float MaxHull = maxHull;
    public readonly List<DHCarrierCompartmentRow> Rows = rows;
}
