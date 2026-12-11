using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Vehicles;

// Модули техники (hardpoints), как в CM-SS13 / RMC (решение автора 2026-11-11).
// Каждый модуль — отдельный предмет: колёса или гусеницы, основное и вспомогательное орудие, поддержка (дымовые
// гранатомёты, связь), броня у танков, бортовые пулемёты-порты у БТР. Модуль ставят на машину (предметом по ней) и
// снимают гаечным ключом; у каждого своя прочность — он забирает часть урона по машине, разбитый не работает
// (без колёс машина не едет, без орудия не стреляет), чинят сваркой — на машине или снятым.

public enum DHHardpointSlot : byte
{
    Primary,
    Secondary,
    Support,
    Armor,
    Wheels,
    PortLeft,
    PortRight,
}

/// <summary>
/// Где модуль на машине — с какой стороны попадание бьёт прежде всего по нему (как зоны модулей в RMC-14 / RuCM).
/// <see cref="Auto"/> — по месту: броня и курсовой пулемёт — лоб, поддержка — корма, ходовая и порты — борта,
/// орудие башни — внешний (с любой стороны).
/// </summary>
public enum DHHardpointRegion : byte
{
    Auto,
    Exterior,
    Front,
    Rear,
    Sides,
    Left,
    Right,
    Internal,
}

/// <summary>Модуль техники (предмет).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHHardpointComponent : Component
{
    [DataField(required: true)]
    public DHHardpointSlot Slot;

    /// <summary>На какие машины встаёт (их <see cref="DHVehicleHardpointsComponent.Family"/>).</summary>
    [DataField(required: true)]
    public List<string> Families = new();

    [DataField]
    public float MaxIntegrity = 300f;

    [DataField, AutoNetworkedField]
    public float Integrity = 300f;

    /// <summary>Доля урона по машине, которая достаётся модулю.</summary>
    [DataField]
    public float DamageShare = 0.1f;

    /// <summary>Зона модуля: попадание с этой стороны бьёт прежде всего по нему.</summary>
    [DataField]
    public DHHardpointRegion Region = DHHardpointRegion.Auto;

    /// <summary>Состояние слоя машины с этим модулем (целым и разбитым); пусто — модуль снаружи не виден.</summary>
    [DataField]
    public string? VehicleState;

    [DataField]
    public string? DamagedVehicleState;

    /// <summary>
    /// Дополнительные слои машины с этим модулем: слой (map) → состояние (целый модуль). Например, пулемёт в турели хамви
    /// поверх кольца турели. Слои должны быть перечислены в <see cref="DHVehicleHardpointsComponent.ExtraLayers"/>.
    /// </summary>
    [DataField]
    public Dictionary<string, string> ExtraVehicleStates = new();

    /// <summary>То же для разбитого модуля; нет слоя — берётся целое состояние.</summary>
    [DataField]
    public Dictionary<string, string> DamagedExtraVehicleStates = new();

    /// <summary>Орудие модуля: появляется на машине, пока модуль стоит.</summary>
    [DataField]
    public EntProtoId? Gun;

    /// <summary>Запасные ящики боеприпасов к орудию модуля: кладутся в отсек, когда модуль выбирают на лифте.</summary>
    [DataField]
    public List<EntProtoId> SpareAmmo = new();

    /// <summary>Сколько выстрелов было в орудии, когда модуль сняли (вернётся при установке).</summary>
    [DataField]
    public int? StoredAmmo;

    /// <summary>Броня: какую долю урона по машине забирает на себя.</summary>
    [DataField]
    public float ArmorAbsorb;

    /// <summary>Колёса или гусеницы: множитель скорости машины.</summary>
    [DataField]
    public float SpeedMultiplier = 1f;

    /// <summary>Дымовые гранатомёты.</summary>
    [DataField]
    public bool Smoke;

    /// <summary>
    /// EW suite (MVP РЭБ 2026-12-10): LWR — предупреждение о пуске ПТУР в секторе + ограниченный авто-дым.
    /// Не полный бортовой jammer.
    /// </summary>
    [DataField]
    public bool EwSuite;

    /// <summary>Сколько авто-дымовых зарядов у модуля при установке.</summary>
    [DataField]
    public int AutoSmokeCharges = 1;

    /// <summary>Сколько авто-дымовых зарядов осталось.</summary>
    [DataField, AutoNetworkedField]
    public int AutoSmokeRemaining;

    // --- модули поддержки (решение автора 2026-12-03, спрайты RMC-14) ---

    /// <summary>Множитель темпа огня всех орудий машины (сенсорный блок).</summary>
    [DataField]
    public float FireRateMultiplier = 1f;

    /// <summary>Множитель разброса всех орудий машины (сенсорный блок; меньше — точнее).</summary>
    [DataField]
    public float SpreadMultiplier = 1f;

    /// <summary>Множитель скорости хода поверх колёс или гусениц (форсаж двигателя).</summary>
    [DataField]
    public float DriveSpeedMultiplier = 1f;

    /// <summary>Прибавка к обзору наводчика (артиллерийский модуль).</summary>
    [DataField]
    public float GunnerZoomBonus;

    /// <summary>Сварка за один цикл ремонта.</summary>
    [DataField]
    public float RepairPerCycle = 50f;

    public bool Broken => Integrity <= 0f;
}

/// <summary>Машина с модулями.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHVehicleHardpointsComponent : Component
{
    /// <summary>Модель машины: модули ставятся только на свою.</summary>
    [DataField(required: true)]
    public string Family = string.Empty;

    /// <summary>Какие места под модули есть у машины и слой спрайта каждого (пусто — слоя нет).</summary>
    [DataField(required: true)]
    public Dictionary<DHHardpointSlot, string> Slots = new();

    /// <summary>Дополнительные слои спрайта у места модуля: видны, только пока модуль стоит (состояние — у модуля).</summary>
    [DataField]
    public Dictionary<DHHardpointSlot, List<string>> ExtraLayers = new();

    /// <summary>Модули с завода.</summary>
    [DataField]
    public Dictionary<DHHardpointSlot, EntProtoId> Starting = new();

    /// <summary>
    /// Что можно поставить в слот на компьютере лифта, пока машина в трюме (решение автора 2026-12-03). Первый —
    /// заводской.
    /// </summary>
    [DataField]
    public Dictionary<DHHardpointSlot, List<EntProtoId>> Options = new();

    [DataField]
    public TimeSpan InstallTime = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(3);

    /// <summary>Машина может ехать (колёса стоят и целы).</summary>
    [DataField, AutoNetworkedField]
    public bool CanDrive = true;

    /// <summary>
    /// Доля урона по модулям, уходящая не модулю на стороне попадания, а случайному другому (как в RuCM — 25 %).
    /// </summary>
    [DataField]
    public float HitSpillover = 0.25f;

    /// <summary>Откуда пришло последнее попадание снаряда (смещение от центра машины в мире) и в каком тике.</summary>
    [ViewVariables]
    public System.Numerics.Vector2? HitOffset;

    [ViewVariables]
    public Robust.Shared.Timing.GameTick HitTick;

    /// <summary>Множитель скорости от колёс или гусениц.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 1f;

    /// <summary>Итог модулей поддержки: темп огня орудий.</summary>
    [DataField, AutoNetworkedField]
    public float GunFireRateMultiplier = 1f;

    /// <summary>Итог модулей поддержки: разброс орудий.</summary>
    [DataField, AutoNetworkedField]
    public float GunSpreadMultiplier = 1f;

    /// <summary>Итог модулей поддержки: прибавка к обзору наводчика.</summary>
    [DataField, AutoNetworkedField]
    public float GunnerZoomBonus;
}

/// <summary>
/// Снаряд огнемёта техники (решение автора 2026-12-03): летит медленно, поджигает клетки, над которыми пролетает, и
/// разливает огонь вокруг места, где упал или во что врезался.
/// </summary>
[RegisterComponent]
public sealed partial class DHVehicleFireTrailComponent : Component
{
    [DataField]
    public Robust.Shared.Prototypes.ProtoId<Content.Shared._DarkestHour.Atmos.Fire.DHFlammableReagentPrototype> Fuel = "Napalm";

    /// <summary>Сколько секунд горит клетка.</summary>
    [DataField]
    public float Duration = 15f;

    /// <summary>Радиус лужи огня там, где снаряд закончил полёт, клеток.</summary>
    [DataField]
    public int BurstRadius = 1;

    /// <summary>Первые клетки от дула не поджигаются (не жечь свою машину).</summary>
    [DataField]
    public float SafeDistance = 2.5f;

    [ViewVariables]
    public Robust.Shared.Maths.Vector2i? LastTile;

    [ViewVariables]
    public System.Numerics.Vector2? Start;
}

/// <summary>Состояние слоя модуля на машине: ключ — <see cref="DHHardpointSlot"/>, значение — строка (пусто — скрыт).</summary>
[Serializable, NetSerializable]
public enum DHHardpointVisuals : byte
{
    Primary,
    Secondary,
    Support,
    Armor,
    Wheels,
    PortLeft,
    PortRight,
}

/// <summary>Дополнительные слои места модуля: строка «слой=состояние;…» (пустое состояние — слой скрыт).</summary>
[Serializable, NetSerializable]
public enum DHHardpointExtraVisuals : byte
{
    Primary,
    Secondary,
    Support,
    Armor,
    Wheels,
    PortLeft,
    PortRight,
}

[Serializable, NetSerializable]
public sealed partial class DHHardpointInstallDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHHardpointRemoveDoAfterEvent : DoAfterEvent
{
    [DataField]
    public DHHardpointSlot Slot;

    private DHHardpointRemoveDoAfterEvent()
    {
    }

    public DHHardpointRemoveDoAfterEvent(DHHardpointSlot slot)
    {
        Slot = slot;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}

[Serializable, NetSerializable]
public sealed partial class DHHardpointRepairDoAfterEvent : DoAfterEvent
{
    /// <summary>Место модуля на машине; пусто — чиним снятый модуль (цель — сам модуль).</summary>
    [DataField]
    public DHHardpointSlot? Slot;

    private DHHardpointRepairDoAfterEvent()
    {
    }

    public DHHardpointRepairDoAfterEvent(DHHardpointSlot? slot)
    {
        Slot = slot;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}

public sealed partial class DHVehicleHornActionEvent : InstantActionEvent;

public sealed partial class DHVehicleLightsActionEvent : InstantActionEvent;

/// <summary>Смотровой прибор в отсеке: посмотреть наружу (пока не отойдёшь).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHVehiclePeriscopeComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Vehicle;
}

/// <summary>Смотрит наружу через смотровой прибор.</summary>
[RegisterComponent]
public sealed partial class DHVehicleViewerComponent : Component
{
    [ViewVariables]
    public EntityUid Vehicle;
}

public static class DHHardpoints
{
    public static string SlotName(DHHardpointSlot slot)
    {
        return slot switch
        {
            DHHardpointSlot.Primary => "primary",
            DHHardpointSlot.Secondary => "secondary",
            DHHardpointSlot.Support => "support",
            DHHardpointSlot.Armor => "armor",
            DHHardpointSlot.Wheels => "wheels",
            DHHardpointSlot.PortLeft => "port_left",
            DHHardpointSlot.PortRight => "port_right",
            _ => "unknown",
        };
    }

    public static DHHardpointVisuals Visual(DHHardpointSlot slot)
    {
        return (DHHardpointVisuals) (byte) slot;
    }

    public static DHHardpointExtraVisuals ExtraVisual(DHHardpointSlot slot)
    {
        return (DHHardpointExtraVisuals) (byte) slot;
    }

    public static string Container(DHHardpointSlot slot)
    {
        return "dh_hardpoint_" + SlotName(slot);
    }
}
