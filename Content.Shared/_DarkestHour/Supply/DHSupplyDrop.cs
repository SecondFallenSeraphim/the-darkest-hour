using Content.Shared._DarkestHour.Assault;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Supply;

// Сброс грузов на маяк и лифты авианосца (план осады п. 4, решения автора 2026-11-19), по образцу RMC SupplyDrop и
// Elevators:
// - площадка сброса 3×3 в карго и консоль «Сброс грузов»: всё, что стоит на площадке, улетает к включённому маяку на
//   поверхности и через ~20 с опускается рядом с ним на парашютах; поддоны распаковываются в технику. Работает
//   всегда, после сброса — 2 минуты перезарядки;
// - лифт техники 5×5 у ВПП с компьютером: в трюме — поддоны и опущенная техника, поднять можно любое по выбору;
// - лифт штурмовика: отдельный компьютер с одной кнопкой «Поднять».

/// <summary>Площадка сброса: с неё консоль отправляет груз к маяку.</summary>
[RegisterComponent]
public sealed partial class DHSupplyDropPadComponent : Component
{
    /// <summary>Сколько клеток от центра — площадка (1 — квадрат 3×3).</summary>
    [DataField]
    public int Radius = 1;
}

/// <summary>Консоль «Сброс грузов».</summary>
[RegisterComponent]
public sealed partial class DHSupplyDropConsoleComponent : Component
{
    /// <summary>Как далеко на том же гриде искать площадку.</summary>
    [DataField]
    public float PadRange = 15f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(2);

    /// <summary>Сколько груз летит до маяка.</summary>
    [DataField]
    public TimeSpan FlightTime = TimeSpan.FromSeconds(20);

    [ViewVariables]
    public TimeSpan NextDrop;
}

[Serializable, NetSerializable]
public enum DHSupplyDropUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHSupplyDropBeaconRow
{
    public NetEntity Beacon;
    public string Name = string.Empty;
    public int X;
    public int Y;

    /// <summary>К маяку уже летит груз.</summary>
    public bool Incoming;
}

[Serializable, NetSerializable]
public sealed class DHSupplyDropState : BoundUserInterfaceState
{
    public bool HasPad;

    /// <summary>Что стоит на площадке.</summary>
    public List<string> Cargo = new();

    public List<DHSupplyDropBeaconRow> Beacons = new();

    /// <summary>Сколько секунд до готовности (0 — готово).</summary>
    public int Cooldown;

    /// <summary>Почему сброс сейчас невозможен (повреждён ангар и т. п.); пусто — возможен.</summary>
    public string Blocked = string.Empty;
}

[Serializable, NetSerializable]
public sealed class DHSupplyDropLaunchMessage : BoundUserInterfaceMessage
{
    public NetEntity Beacon;

    public DHSupplyDropLaunchMessage(NetEntity beacon)
    {
        Beacon = beacon;
    }
}

/// <summary>Дым включённого маяка: ставится маяком раз в несколько секунд, сам гаснет.</summary>
[RegisterComponent]
public sealed partial class DHDropBeaconSmokeComponent : Component;

/// <summary>Лифт техники 5×5: поднимает из трюма поддон или машину, опускает в трюм то, что стоит на платформе.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHVehicleLiftComponent : Component
{
    /// <summary>Платформа — квадрат со стороной 2·Radius+1 клеток.</summary>
    [DataField]
    public int Radius = 2;

    [DataField, AutoNetworkedField]
    public DHSupplyElevatorMode Mode = DHSupplyElevatorMode.Lowered;

    /// <summary>Что лежит в трюме в начале раунда.</summary>
    [DataField]
    public List<EntProtoId> Starting = new();

    /// <summary>Что сейчас в трюме (сервер; сущности вне карты).</summary>
    [ViewVariables]
    public List<EntityUid> Stored = new();

    /// <summary>
    /// People and loose items that rode the platform down (nullspace with the hold).
    /// Restored onto the pad whenever the platform finishes raising.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Riders = new();

    /// <summary>Что поднимается сейчас.</summary>
    [ViewVariables]
    public EntityUid? Cargo;

    [DataField]
    public TimeSpan RaiseTime = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan LowerTime = TimeSpan.FromSeconds(15);

    [ViewVariables]
    public TimeSpan? DoneAt;

    [DataField]
    public SoundSpecifier RaisingSound = new SoundPathSpecifier("/Audio/_RMC14/Machines/asrs_raising.ogg");

    [DataField]
    public SoundSpecifier LoweringSound = new SoundPathSpecifier("/Audio/_RMC14/Machines/asrs_lowering.ogg");

    [DataField]
    public string PitFixture = "pit";

    /// <summary>Чей лифт: сюда приходит заказанная техника этой стороны (решение автора 2026-11-26).</summary>
    [DataField]
    public DHAssaultFaction Faction = DHAssaultFaction.Empire;

    /// <summary>Тяжёлый (танк) или лёгкий (БТР, заказанные хамви).</summary>
    [DataField]
    public DHVehicleLiftKind Kind = DHVehicleLiftKind.Heavy;

    /// <summary>Можно ли поднять поддон сброса как поддон (у Республики сбрасывать некуда — только машиной).</summary>
    [DataField]
    public bool AllowPallet = true;

    /// <summary>Поднимаемый поддон распаковать в машину на платформе.</summary>
    [ViewVariables]
    public bool UnpackCargo;

    /// <summary>Who started the current raise — receives the tank key when a tank finishes raising.</summary>
    [ViewVariables]
    public EntityUid? RaisedBy;
}

[Serializable, NetSerializable]
public enum DHVehicleLiftKind : byte
{
    Heavy,
    Light,
}

/// <summary>Компьютер лифта техники.</summary>
[RegisterComponent]
public sealed partial class DHVehicleLiftConsoleComponent : Component
{
    [DataField]
    public float LiftRange = 20f;
}

[Serializable, NetSerializable]
public enum DHVehicleLiftUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHVehicleLiftRow
{
    public NetEntity Entity;
    public string Name = string.Empty;

    /// <summary>В трюме поддон сброса: поднять его можно машиной (распаковать) или поддоном — одно из двух.</summary>
    public bool Pallet;

    /// <summary>Закрыт древом командования: какой узел нужен (ключ локализации) или null.</summary>
    public string? LockedBy;

    /// <summary>Слоты машины, в которые можно выбрать модуль.</summary>
    public List<DHVehicleLiftSlotRow> Slots = new();
}

/// <summary>Слот машины в трюме: что можно поставить и что выбрано.</summary>
[Serializable, NetSerializable]
public sealed class DHVehicleLiftSlotRow
{
    public Content.Shared._DarkestHour.Vehicles.DHHardpointSlot Slot;

    /// <summary>Прототипы модулей и их названия.</summary>
    public List<string> Options = new();
    public List<string> Names = new();
    public string Selected = string.Empty;
}

/// <summary>Выбрать модуль в слот машины в трюме.</summary>
[Serializable, NetSerializable]
public sealed class DHVehicleLiftModuleMessage : BoundUserInterfaceMessage
{
    public NetEntity Cargo;
    public Content.Shared._DarkestHour.Vehicles.DHHardpointSlot Slot;
    public string Module;

    public DHVehicleLiftModuleMessage(NetEntity cargo, Content.Shared._DarkestHour.Vehicles.DHHardpointSlot slot, string module)
    {
        Cargo = cargo;
        Slot = slot;
        Module = module;
    }
}

[Serializable, NetSerializable]
public sealed class DHVehicleLiftState : BoundUserInterfaceState
{
    public bool HasLift;
    public DHSupplyElevatorMode Mode;
    public DHVehicleLiftKind Kind;
    public bool AllowPallet;

    /// <summary>Трюм.</summary>
    public List<DHVehicleLiftRow> Stored = new();

    /// <summary>Что стоит на поднятой платформе.</summary>
    public List<string> OnPlatform = new();

    /// <summary>Почему лифт сейчас не работает; пусто — работает.</summary>
    public string Blocked = string.Empty;

    /// <summary>People/items that rode down and will return when the platform raises.</summary>
    public int Riders;
}

[Serializable, NetSerializable]
public sealed class DHVehicleLiftRaiseMessage : BoundUserInterfaceMessage
{
    /// <summary>Что поднять (не путать с <see cref="BoundUserInterfaceMessage.Entity"/> — это консоль).</summary>
    public NetEntity Cargo;

    /// <summary>Поднять поддон сброса как есть (иначе — распаковать в машину).</summary>
    public bool AsPallet;

    public DHVehicleLiftRaiseMessage(NetEntity cargo, bool asPallet)
    {
        Cargo = cargo;
        AsPallet = asPallet;
    }
}

[Serializable, NetSerializable]
public sealed class DHVehicleLiftLowerMessage : BoundUserInterfaceMessage;

/// <summary>Компьютер лифта штурмовика: одна кнопка — «Поднять».</summary>
[RegisterComponent]
public sealed partial class DHAircraftLiftConsoleComponent : Component
{
    [DataField]
    public float LiftRange = 15f;
}
