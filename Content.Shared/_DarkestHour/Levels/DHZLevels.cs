using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Levels;

// Z-уровни: у SS14 одна карта — один слой, поэтому этаж — отдельная карта с теми же координатами, что у земли.
// Stack группирует карты сети, строковые ключи задают постоянные связи, а runtime-ссылки ускоряют обход.
// Level остаётся числовой высотой для физики.
// Уровень 0 — земля, +1..+8 — этажи и крыши, −1..−3 — подземелье. Переходы ведут в ту же точку XY на соседнюю карту.

/// <summary>Карта в сети Z-уровней: ссылки задают топологию, высота остаётся отдельной игровой величиной.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHZLevelComponent : Component
{
    public const int MinLevel = -3;
    public const int MaxLevel = 8;

    /// <summary>Legacy ID сети, используемый при миграции и для группировки карт.</summary>
    [DataField, AutoNetworkedField]
    public int Stack;

    /// <summary>Относительная высота карты для баллистики, авиации и отображения этажей.</summary>
    [DataField, AutoNetworkedField]
    public int Level;

    /// <summary>Стабильный ключ карты внутри стопки для ссылок между отдельно сохраняемыми картами.</summary>
    [DataField]
    public string MapKey = string.Empty;

    /// <summary>Ключ соседней карты выше; не обязан совпадать с Level + 1.</summary>
    [DataField]
    public string MapAboveKey = string.Empty;

    /// <summary>Ключ соседней карты ниже; не обязан совпадать с Level - 1.</summary>
    [DataField]
    public string MapBelowKey = string.Empty;

    /// <summary>Resolved runtime reference. Not serialized: links may target a separately saved map.</summary>
    [AutoNetworkedField]
    public EntityUid? MapAbove;

    /// <summary>Resolved runtime reference. Not serialized: links may target a separately saved map.</summary>
    [AutoNetworkedField]
    public EntityUid? MapBelow;
}

/// <summary>
/// Уровень воздуха над полем боя (решение автора 2026-11-13): пустая карта стопки, на которой штурмовик идёт
/// бреющим на своей высоте. Отсюда видно всю стопку до земли, а здания сверху закрыты крышами.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHZAirLevelComponent : Component;

/// <summary>
/// Универсальная лестница (решение автора 2026-11-27, вместо лестничных маршей и проёмов; спрайты RMC-14 через RuCM):
/// ставится на каждом уровне в одной точке. Лестница ведёт туда, где в той же точке на соседнем уровне стоит другая
/// такая же: вверх, вниз или в обе стороны. Клик — подняться (если выше ничего — спуститься), в альтернативных
/// действиях — подняться, спуститься, посмотреть вверх или вниз. Спрайт выбирается сам по соединениям.
/// </summary>
[RegisterComponent]
public sealed partial class DHZLadderComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Универсальная лестница (как в RuCM): ведёт на соседний уровень в ту же точку, если там есть пол, и пары на
    /// том уровне не требует. Обычная (false) ведёт только к лестнице в той же точке соседнего уровня.
    /// </summary>
    [DataField]
    public bool Universal;

    /// <summary>По лестнице можно подняться.</summary>
    [DataField]
    public bool CanUp = true;

    /// <summary>По лестнице можно спуститься.</summary>
    [DataField]
    public bool CanDown = true;

    /// <summary>
    /// Второй конец разложенной лестницы из набора: стоит на соседнем уровне у края, не обязательно в той же точке.
    /// Только в раунде (наборы на картах не сохраняются).
    /// </summary>
    [ViewVariables]
    public EntityUid? Linked;

    /// <summary>Набор, в который лестница складывается обратно; null — стационарная лестница карты.</summary>
    [DataField]
    public EntProtoId? FoldsInto;

    [DataField]
    public TimeSpan FoldTime = TimeSpan.FromSeconds(3);
}

[Serializable, NetSerializable]
public sealed partial class DHZLadderFoldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Лестничный марш между Z-уровнями (порт идеи RuCM CMUMultiZStairs): по нему просто идут. Направление подъёма —
/// куда повёрнут марш. Низ (<see cref="Down"/> = false) стоит на нижнем уровне: идёшь по нему в сторону подъёма —
/// выходишь на уровень выше на клетку дальше марша. Верх (<see cref="Down"/> = true) — последняя ступень на верхнем
/// уровне у проёма: идёшь по ней против подъёма — спускаешься на марш внизу.
/// </summary>
[RegisterComponent]
public sealed partial class DHZStairsComponent : Component
{
    /// <summary>Верхняя ступень: ведёт вниз.</summary>
    [DataField]
    public bool Down;
}

/// <summary>Folded ladder kit that creates connected ladder endpoints on the current and adjacent levels.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHZLadderKitComponent : Component
{
    [DataField]
    public EntProtoId Deployed = "DHZLadder";

    [DataField]
    public TimeSpan DeployTime = TimeSpan.FromSeconds(3);
}

[Serializable, NetSerializable]
public sealed partial class DHZLadderDeployDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetCoordinates Coordinates;

    private DHZLadderDeployDoAfterEvent()
    {
    }

    public DHZLadderDeployDoAfterEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public enum DHZLadderVisuals : byte
{
    Connections,
}

[Serializable, NetSerializable]
public enum DHZLadderConnections : byte
{
    None,
    Up,
    Down,
    Both,
}

[Serializable, NetSerializable]
public sealed partial class DHZLadderDoAfterEvent : DoAfterEvent
{
    /// <summary>+1 — подняться, −1 — спуститься.</summary>
    [DataField]
    public int Step;

    private DHZLadderDoAfterEvent()
    {
    }

    public DHZLadderDoAfterEvent(int step)
    {
        Step = step;
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>
/// Боец с Z-взглядом и наведением вниз (решение автора 2026-12-10):
/// <list type="bullet">
/// <item>«Посмотреть вверх» — кнопка, под открытым небом или у лестницы/лифта;</item>
/// <item>«Посмотреть вниз» — только через альтернативное действие на вертикальной лестнице
/// (<see cref="DHZLadderComponent"/> / <see cref="DHLadderComponent"/>), не с края и не со ступеней;</item>
/// <item>«Навестись вниз» — боевой режим без переноса глаза: стрельба на нижние уровни через проёмы (RuCM/CMU).</item>
/// </list>
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHZViewerComponent : Component
{
    [DataField]
    public EntProtoId LookUpAction = "DHActionLookUp";

    [DataField]
    public EntProtoId AimDownAction = "DHActionAimDown";

    [DataField]
    public EntityUid? LookUpActionEntity;

    [DataField]
    public EntityUid? AimDownActionEntity;

    /// <summary>Камера на другом уровне, через которую сейчас смотрит боец (полный look).</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Camera;

    /// <summary>На какой уровень смотрит (если смотрит через камеру).</summary>
    [ViewVariables, AutoNetworkedField]
    public int ViewLevel;

    /// <summary>
    /// Боевое наведение на этот Z-уровень вниз без переноса глаза; null — режим выключен.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int? AimLevel;
}

/// <summary>Прицел (обвес или встроенный): на сколько уровней видно с края, когда оружие в двух руках.</summary>
[RegisterComponent]
public sealed partial class DHZSightComponent : Component
{
    [DataField]
    public int Depth = 1;
}

/// <summary>Камера взгляда на другой уровень (служебная сущность).</summary>
[RegisterComponent]
public sealed partial class DHZCameraComponent : Component
{
    [ViewVariables]
    public EntityUid Viewer;
}

/// <summary>Призрак (и админ-призрак): кнопки «на уровень выше/ниже» — сразу в ту же точку на другом Z-уровне.</summary>
[RegisterComponent]
public sealed partial class DHZGhostMoverComponent : Component
{
    [DataField]
    public EntProtoId UpAction = "DHActionGhostLevelUp";

    [DataField]
    public EntProtoId DownAction = "DHActionGhostLevelDown";

    [DataField]
    public EntityUid? UpActionEntity;

    [DataField]
    public EntityUid? DownActionEntity;
}

public sealed partial class DHGhostLevelUpActionEvent : InstantActionEvent;

public sealed partial class DHGhostLevelDownActionEvent : InstantActionEvent;

public sealed partial class DHLookUpActionEvent : InstantActionEvent;

/// <summary>Устарело: глобальной кнопки «посмотреть вниз» больше нет; событие оставлено для совместимости.</summary>
public sealed partial class DHLookDownActionEvent : InstantActionEvent;

/// <summary>Переключатель боевого наведения на нижний уровень (без полного look-eye).</summary>
public sealed partial class DHAimDownActionEvent : InstantActionEvent;

/// <summary>
/// Выстрел по точке на другом уровне той же стопки (look через лестницу или aim-down через проём):
/// пуля вылетает уже на уровне цели. Обработчик может сдвинуть и Origin, и Target.
/// </summary>
[ByRefEvent]
public record struct DHCrossLevelShotEvent(Robust.Shared.Map.EntityCoordinates Origin,
    Robust.Shared.Map.EntityCoordinates Target);
