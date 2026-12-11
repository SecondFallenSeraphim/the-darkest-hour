using System.Numerics;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Popups;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Recon;

// Сканирование и маскировка (решения автора 2026-12-03, claude/scan-camo-design.md):
// - генератор маскировочного поля: прячет от приборов всё в радиусе, пробивается накоплением точечного скана;
// - пост РЭР: широкий, секторный, точечный скан, пассивный перехват, целеуказание, РЭБ и ложные цели;
// - карманный сканер: направление на ближайший контакт и сила сигнала.
// Логика — на сервере: DHCamoFieldSystem, DHConcealmentSystem, DHScanSystem, DHElectronicWarfareSystem,
// DHPocketScannerSystem.

#region Генератор маскировочного поля

/// <summary>Мощность поля: сильнее — дольше пробивать, но быстрее садится батарея и заметнее «аномалия».</summary>
[Serializable, NetSerializable]
public enum DHCamoFieldPower : byte
{
    Low,
    Medium,
    High,
}

/// <summary>
/// Переносной генератор маскировочного поля (или ЭМ-глушилка сапёров, <see cref="Jammer"/>). Ставится в руке за
/// <see cref="DeployTime"/>, работает от сменной батареи. Поле прячет от приборов всё в радиусе на своём и соседних
/// Z-уровнях; выдаёт выстрел (на ~15 с) и движение техники. Снять поле — выключить или уничтожить генератор;
/// чужой генератор можно выключить, свернуть и забрать.
/// Глушилка не прячет, а слепит: скан в её радиусе видит только помехи, а сама она — громкий ЭМ-источник.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHCamoFieldGeneratorComponent : Component
{
    /// <summary>ЭМ-глушилка вместо маскировочного поля.</summary>
    [DataField]
    public bool Jammer;

    [DataField]
    public float Radius = 5f;

    [DataField, AutoNetworkedField]
    public DHCamoFieldPower Power = DHCamoFieldPower.Medium;

    /// <summary>Развёрнут (закреплён на земле, поднять нельзя).</summary>
    [DataField, AutoNetworkedField]
    public bool Deployed;

    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>Расход батареи, Вт: на большой батарее (1080 Дж) — 15 / 10 / 6 минут.</summary>
    [DataField]
    public float DrawLow = 1.2f;

    [DataField]
    public float DrawMedium = 1.8f;

    [DataField]
    public float DrawHigh = 3f;

    /// <summary>Сколько точечный скан должен держаться на поле, чтобы пробить его (из атмосферы — вдвое быстрее).</summary>
    [DataField]
    public TimeSpan BreachLow = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan BreachMedium = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan BreachHigh = TimeSpan.FromSeconds(60);

    /// <summary>Сколько пробитое поле остаётся открытым.</summary>
    [DataField]
    public TimeSpan BreachedTime = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan DeployTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan FoldTime = TimeSpan.FromSeconds(3);

    /// <summary>Чей генератор: кто последним развернул или включил (захваченный становится чужим).</summary>
    [ViewVariables]
    public Content.Shared._DarkestHour.Assault.DHAssaultFaction? Faction;

    /// <summary>Накоплено точечным сканом, с.</summary>
    [ViewVariables]
    public float Breach;

    /// <summary>Поле пробито до этого времени.</summary>
    [ViewVariables, AutoNetworkedField]
    public TimeSpan? BreachedUntil;

    public float DrawRate => Power switch
    {
        DHCamoFieldPower.Low => DrawLow,
        DHCamoFieldPower.High => DrawHigh,
        _ => DrawMedium,
    };

    public TimeSpan BreachTime => Power switch
    {
        DHCamoFieldPower.Low => BreachLow,
        DHCamoFieldPower.High => BreachHigh,
        _ => BreachMedium,
    };
}

[Serializable, NetSerializable]
public enum DHCamoFieldVisuals : byte
{
    /// <summary>bool: генератор работает.</summary>
    Active,
}

[Serializable, NetSerializable]
public sealed partial class DHCamoFieldDeployDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHCamoFieldFoldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Общая часть генератора: развёрнутый нельзя поднять, осмотр показывает состояние.</summary>
public sealed partial class DHCamoFieldGeneratorSharedSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHCamoFieldGeneratorComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<DHCamoFieldGeneratorComponent, ExaminedEvent>(OnExamined);
    }

    private void OnPickupAttempt(Entity<DHCamoFieldGeneratorComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (!ent.Comp.Deployed)
            return;

        args.Cancel();
        if (args.ShowPopup)
            _popup.PopupClient(Loc.GetString("dh-camo-field-fold-first"), ent, args.User);
    }

    private void OnExamined(Entity<DHCamoFieldGeneratorComponent> ent, ref ExaminedEvent args)
    {
        var prefix = ent.Comp.Jammer ? "dh-jammer" : "dh-camo-field";
        args.PushMarkup(Loc.GetString(prefix + (ent.Comp.Active ? "-examine-on" : "-examine-off"),
            ("power", Loc.GetString("dh-camo-field-power-" + ent.Comp.Power.ToString().ToLowerInvariant()))));
        if (ent.Comp.BreachedUntil != null)
            args.PushMarkup(Loc.GetString("dh-camo-field-examine-breached"));
    }
}

#endregion

#region Карманный сканер

/// <summary>
/// Карманный сканер (вместо детектора движения): включённый в руках или на поясе показывает владельцу направление на
/// ближайший контакт и силу сигнала, а на тактическую карту стороны — сектор «контакт в эту сторону, ~N м».
/// Включённый — сам ЭМ-источник: его ловит пассивный перехват противника.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHPocketScannerComponent : Component
{
    [DataField]
    public float Range = 20f;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public bool Active;

    [ViewVariables]
    public TimeSpan NextScan;
}

[Serializable, NetSerializable]
public enum DHPocketScannerVisuals : byte
{
    Active,
}

/// <summary>Показание сканера владельцу: направление (мировое) на ближайший контакт, сила сигнала 0–1, ~расстояние.</summary>
[Serializable, NetSerializable]
public sealed class DHPocketScanEvent(Vector2 direction, float strength, int distance, bool anomaly) : EntityEventArgs
{
    public readonly Vector2 Direction = direction;
    public readonly float Strength = strength;
    public readonly int Distance = distance;

    /// <summary>Ближе всего — не боец, а «аномалия» (работающий генератор поля или глушилка).</summary>
    public readonly bool Anomaly = anomaly;
}

#endregion

#region Пост РЭР

/// <summary>
/// Уровень помех зоны РЭБ (MVP углубления 2026-12-10): RadioOnly глушит рации; RadarNoise портит блитпы РЛС;
/// HardJam — как прежний бинарный jam (слепит РЛС и бьёт по проводному ПТУР).
/// </summary>
[Serializable, NetSerializable]
public enum DHJamTier : byte
{
    None = 0,
    RadioOnly = 1,
    RadarNoise = 2,
    HardJam = 3,
}

/// <summary>Что умеет пост РЭР.</summary>
[Flags, Serializable, NetSerializable]
public enum DHEWAbility : ushort
{
    None = 0,

    /// <summary>Широкий скан: вся поверхность, грубо.</summary>
    Wide = 1 << 0,

    /// <summary>Секторный скан: круг, точнее и сильнее.</summary>
    Sector = 1 << 1,

    /// <summary>Точечный скан: держится на месте, пробивает маскировочное поле накоплением.</summary>
    Point = 1 << 2,

    /// <summary>Пассивный перехват: ЭМ-источники противника (у Республики — ещё сканы и радиопередачи).</summary>
    Passive = 1 << 3,

    /// <summary>Целеуказание: метка для орбитального удара и штурмовика по данным скана.</summary>
    Designate = 1 << 4,

    /// <summary>РЭБ: глушит рации (и у Империи — РЛС) противника в круге.</summary>
    Jam = 1 << 5,

    /// <summary>Ложные цели: сигнатуры-обманки для противника.</summary>
    Decoy = 1 << 6,
}

/// <summary>
/// Пост РЭР. У Империи — офицер радиоэлектронной разведки на мостике авианосца (все режимы); у Республики —
/// радиотехник в бункере у РЛС (перехват, РЭБ, ложные цели; без своего активного скана, работает, пока цела РЛС).
/// Общий запас мощности восстанавливается со временем; каждый режим его тратит.
/// </summary>
[RegisterComponent]
public sealed partial class DHEWConsoleComponent : Component
{
    [DataField]
    public DHEWAbility Abilities = DHEWAbility.Wide | DHEWAbility.Sector | DHEWAbility.Point | DHEWAbility.Passive |
                                   DHEWAbility.Designate | DHEWAbility.Jam | DHEWAbility.Decoy;

    /// <summary>Чей пост. Не задан — сторона станции, к гриду которой он относится.</summary>
    [DataField]
    public Content.Shared._DarkestHour.Assault.DHAssaultFaction? Faction;

    /// <summary>Работает только при живой РЛС своей стороны (пост Республики).</summary>
    [DataField]
    public bool NeedsRadar;

    [DataField]
    public float MaxPower = 100f;

    /// <summary>Восстановление мощности, ед/с.</summary>
    [DataField]
    public float Regen = 1f;

    [DataField]
    public float WideCost = 60f;

    [DataField]
    public float SectorCost = 30f;

    [DataField]
    public float PointStartCost = 5f;

    /// <summary>Точечный скан тратит, пока держится, ед/с.</summary>
    [DataField]
    public float PointDrain = 3f;

    [DataField]
    public float PassiveDrain = 0.3f;

    [DataField]
    public float DesignateCost = 10f;

    /// <summary>Стоимость HardJam (полная зона как раньше).</summary>
    [DataField]
    public float JamCost = 40f;

    /// <summary>Стоимость мягкого RadioOnly.</summary>
    [DataField]
    public float JamRadioCost = 20f;

    /// <summary>Стоимость RadarNoise.</summary>
    [DataField]
    public float JamNoiseCost = 30f;

    [DataField]
    public float DecoyCost = 20f;

    [DataField]
    public float SectorRadius = 30f;

    [DataField]
    public float PointRadius = 8f;

    [DataField]
    public float JamRadius = 25f;

    [DataField]
    public TimeSpan JamTime = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan DecoyTime = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan MarkTime = TimeSpan.FromSeconds(60);

    [ViewVariables]
    public float Power = -1f;

    /// <summary>Точечный скан держится здесь (мировые координаты на карте поверхности).</summary>
    [ViewVariables]
    public Vector2? Point;

    [ViewVariables]
    public bool Passive;

    [ViewVariables]
    public TimeSpan NextPassive;

    /// <summary>Выбранный уровень РЭБ перед постановкой зоны (цикл Radio → Noise → Hard).</summary>
    [ViewVariables]
    public DHJamTier SelectedJamTier = DHJamTier.HardJam;

    /// <summary>Журнал поста (последние записи сверху).</summary>
    [ViewVariables]
    public List<string> Log = new();
}

[Serializable, NetSerializable]
public enum DHEWConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class DHEWConsoleState : BoundUserInterfaceState
{
    public DHOverwatchState? Map;
    public DHEWAbility Abilities;
    public float Power;
    public float MaxPower;
    public float Regen;

    /// <summary>Где авианосец и как это влияет на скан (или почему пост не работает).</summary>
    public string Status = string.Empty;

    public bool Working;

    /// <summary>Точечный скан: где держится и как идёт пробитие поля.</summary>
    public Vector2? Point;
    public string? Breach;

    public bool Passive;

    public float SectorRadius;
    public float PointRadius;
    public float JamRadius;

    public float WideCost;
    public float SectorCost;
    public float PointStartCost;
    public float PointDrain;
    public float DesignateCost;
    public float JamCost;
    public float JamRadioCost;
    public float JamNoiseCost;
    public float DecoyCost;

    /// <summary>Выбранный уровень РЭБ для кнопки Jam.</summary>
    public DHJamTier SelectedJamTier = DHJamTier.HardJam;

    public List<string> Log = new();
}

/// <summary>Действие поста по точке на тактической карте (для широкого скана точка не нужна).</summary>
[Serializable, NetSerializable]
public sealed class DHEWActionMessage(DHEWAbility action, Vector2 point) : BoundUserInterfaceMessage
{
    public readonly DHEWAbility Action = action;
    public readonly Vector2 Point = point;
}

[Serializable, NetSerializable]
public sealed class DHEWStopPointMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class DHEWPassiveMessage(bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
}

/// <summary>Цикл выбранного уровня РЭБ: RadioOnly → RadarNoise → HardJam.</summary>
[Serializable, NetSerializable]
public sealed class DHEWJamTierMessage : BoundUserInterfaceMessage;

#endregion
