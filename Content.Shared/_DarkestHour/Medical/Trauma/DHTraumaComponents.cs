using Content.Shared.Damage;
using Content.Shared.Body;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._DarkestHour.Medical.Trauma;

// Травмы The Darkest Hour: урон по частям тела поверх общего урона апстрима. Общий урон по-прежнему решает крит и смерть,
// а урон по частям — куда попали и что из этого следует: переломы, внутреннее кровотечение, осколки, повреждение органов,
// отрыв конечности и боль (болевой шок, потеря сознания).

/// <summary>
/// Выбранная зона попадания (кукла в интерфейсе). Ближний бой почти всегда попадает в неё, стрельба — чаще всего.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHTargetingComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<OrganCategoryPrototype> Target = "Torso";
}

/// <summary>
/// Клиент просит сменить зону попадания.
/// </summary>
[Serializable, NetSerializable]
public sealed class DHSetTargetRequestEvent(string category) : EntityEventArgs
{
    public readonly string Category = category;
}

/// <summary>
/// Травмы одной части тела.
/// </summary>
[DataDefinition]
public sealed partial class DHPartTrauma
{
    /// <summary>Механический урон части (удары, порезы, пули).</summary>
    [DataField]
    public float Brute;

    /// <summary>Ожоги и прочий «поверхностный» урон.</summary>
    [DataField]
    public float Burn;

    [DataField]
    public bool Fracture;

    /// <summary>Перелом зафиксирован шиной: последствия слабее, но кость не срослась.</summary>
    [DataField]
    public bool Splinted;

    /// <summary>Потеря крови за тик от внутреннего кровотечения (0 — нет).</summary>
    [DataField]
    public float InternalBleeding;

    /// <summary>Осколков и пуль в части тела.</summary>
    [DataField]
    public int Shrapnel;

    /// <summary>Наложенный жгут/турникет (прототип — его возвращают при снятии); null — нет.</summary>
    [DataField]
    public string? Tourniquet;

    /// <summary>Когда наложен жгут: через 10 минут конечность начинает отмирать.</summary>
    [DataField]
    public TimeSpan TourniquetSince;

    /// <summary>
    /// Повреждён нерв конечности (план осады п. 18): рука роняет предметы и медленнее стреляет, нога хромает, боль из
    /// этой части не чувствуется.
    /// </summary>
    [DataField]
    public bool Nerve;

    /// <summary>Ожог III степени (план осады п. 18): теряет жидкость и болит, пока не иссекут и не пересадят кожу.</summary>
    [DataField]
    public bool DeepBurn;

    /// <summary>В части тела застрял неразорвавшийся боеприпас (план осады п. 18).</summary>
    [DataField]
    public bool Unexploded;

    public bool HasInjury => Fracture || InternalBleeding > 0f || Shrapnel > 0 || Tourniquet != null || Nerve || DeepBurn ||
                             Unexploded;

    public bool IsEmpty => Brute <= 0.01f && Burn <= 0.01f && !HasInjury;
}

/// <summary>
/// Травмы тела. Сетевое только замедление (для предсказания движения), остальное — на сервере.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHTraumaComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, DHPartTrauma> Parts = new();

    /// <summary>Повреждение внутренних органов по категориям (0…<see cref="OrganMaxDamage"/>).</summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, float> Organs = new();

    /// <summary>Орган с таким повреждением отказывает (как если бы его не было).</summary>
    [DataField]
    public float OrganMaxDamage = 60f;

    /// <summary>Прочность части тела: после неё — переломы чаще, после двойной — возможен отрыв конечности.</summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, float> PartMax = new()
    {
        ["Head"] = 80f,
        ["Torso"] = 120f,
        ["ArmLeft"] = 60f,
        ["ArmRight"] = 60f,
        ["HandLeft"] = 40f,
        ["HandRight"] = 40f,
        ["LegLeft"] = 70f,
        ["LegRight"] = 70f,
        ["FootLeft"] = 40f,
        ["FootRight"] = 40f,
    };

    /// <summary>Кратковременная боль (удары, операции без наркоза); спадает со временем.</summary>
    [DataField]
    public float PainSpike;

    /// <summary>Обезболивание (морфин и т.п.) и до какого времени оно действует.</summary>
    [DataField]
    public float PainSuppression;

    [DataField]
    public TimeSpan PainSuppressionUntil;

    /// <summary>
    /// Дополнительная боль, которая снимается обезболиванием (откат омниреазина); медленно спадает,
    /// на <see cref="ExtraPainDecay"/> в секунду.
    /// </summary>
    [DataField]
    public float ExtraPain;

    [DataField]
    public float ExtraPainDecay = 0.25f;

    /// <summary>Фантомная боль ветеранов омниреазина: не спадает и не снимается ничем.</summary>
    [DataField]
    public float PhantomPain;

    /// <summary>Внутреннее кровотечение замедлено (транексамовая кислота) до этого времени.</summary>
    [DataField]
    public TimeSpan BleedingSlowedUntil;

    /// <summary>Текущая боль (для осмотра и интерфейса).</summary>
    [ViewVariables]
    public float Pain;

    [DataField]
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Множитель скорости от переломов ног и боли.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 1f;

    /// <summary>
    /// Часть тела, уже выбранная для текущего удара бронёй по частям тела (модульная броня): травмы бьют в неё же.
    /// Действует только в тот же тик.
    /// </summary>
    [ViewVariables]
    public string? PendingHitPart;

    [ViewVariables]
    public GameTick PendingHitTick;

    /// <summary>Тик, в который тело задел взрыв: урон этого тика — от взрыва (отрыв частей тела).</summary>
    [ViewVariables]
    public GameTick ExplosionTick;

    /// <summary>Не раньше этого времени — следующий кашель кровью.</summary>
    [DataField]
    public TimeSpan NextBloodCough;

    /// <summary>
    /// Черепно-мозговая травма (план осады п. 18): без трепанации мозг повреждается на <see cref="BrainInjuryRate"/>
    /// в секунду и через ~5 минут отказывает — после смерти такого не реанимировать.
    /// </summary>
    [DataField]
    public bool BrainInjury;

    [DataField]
    public float BrainInjuryRate = 0.2f;

    /// <summary>Травма спинного мозга (план осады п. 18): паралич ног или полный.</summary>
    [DataField, AutoNetworkedField]
    public DHSpinalInjury Spinal;

    [DataField]
    public TimeSpan SpinalSince;

    /// <summary>Без декомпрессии дольше этого — паралич до конца раунда (помогает только экзоскелет).</summary>
    [DataField]
    public TimeSpan SpinalWindow = TimeSpan.FromMinutes(10);

    [DataField]
    public bool SpinalPermanent;

    /// <summary>Парализованного держит экзоскелет: может стоять и ходить медленнее.</summary>
    [DataField, AutoNetworkedField]
    public bool SpinalSupported;

    /// <summary>
    /// Пневмоторакс (план осады п. 18): 0 — нет, иначе напряжённость 0…1. Растёт, пока грудь не закрыта окклюзионной
    /// повязкой и не стравлена игла-декомпрессией; чем выше — тем сильнее удушье. Лечится дренажом.
    /// </summary>
    [DataField]
    public float Pneumothorax;

    /// <summary>Рана груди закрыта окклюзионной повязкой — напряжение не растёт.</summary>
    [DataField]
    public bool ChestSealed;

    /// <summary>До этого времени напряжение стравлено иглой и не растёт.</summary>
    [DataField]
    public TimeSpan DecompressedUntil;

    /// <summary>Дыхательные пути перекрыты (разбитое лицо или горло, ожог дыхательных путей) — нужна трахеостомия.</summary>
    [DataField]
    public bool AirwayBlocked;

    /// <summary>Лицо обезображено (план осады п. 18): человека не узнать, пока не сделают реконструкцию.</summary>
    [DataField, AutoNetworkedField]
    public bool Disfigured;

    /// <summary>Сколько повреждения глаз (минимум для BlindableComponent) сейчас ставят травмы; -1 — не ставят.</summary>
    [DataField]
    public int EyeMinApplied = -1;

    /// <summary>Минимум повреждения глаз до травм (врождённая слепота и т. п.) — возвращается после лечения.</summary>
    [DataField]
    public int EyeBaseMin;

    /// <summary>Глаза были и их извлекли или вырвали (у кого глаз нет от природы — не слепнет).</summary>
    [DataField]
    public bool EyesLost;

    /// <summary>Множитель урона в ближнем бою (кибер-рука «Тиски»).</summary>
    [DataField, AutoNetworkedField]
    public float MeleeModifier = 1f;

    /// <summary>Множитель разброса оружия в руках (кибер-рука «Тиски»).</summary>
    [DataField, AutoNetworkedField]
    public float GunSpreadModifier = 1f;

    /// <summary>Множитель скорострельности оружия в руках (повреждённый нерв руки).</summary>
    [DataField, AutoNetworkedField]
    public float FireRateModifier = 1f;

    /// <summary>
    /// Глобальные строки для анализатора (боль, реанимация, импланты, стимуляторы) — не привязаны к части тела.
    /// Сервер обновляет раз в секунду и шлёт клиенту, только если изменились.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<string> Summary = new();

    /// <summary>
    /// Снимок травм по зонам для куклы медсканера (цвет + находки выбранной части).
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<DHAnalyzerPartStatus> AnalyzerParts = new();
}

/// <summary>
/// Шина: накладывается на сломанную конечность в выбранной зоне.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHSplintComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);
}

public static class DHTraumaConstants
{
    public static readonly string[] Parts =
    {
        "Head", "Torso", "ArmLeft", "HandLeft", "ArmRight", "HandRight", "LegLeft", "FootLeft", "LegRight", "FootRight",
    };

    /// <summary>Какие органы внутри какой части тела.</summary>
    public static readonly Dictionary<string, string[]> OrgansIn = new()
    {
        ["Head"] = new[] { "Brain", "Eyes" },
        ["Torso"] = new[] { "Heart", "Lungs", "Liver", "Kidneys", "Stomach" },
    };

    /// <summary>Куда переходит попадание, если части тела нет (кисть → рука → торс).</summary>
    public static readonly Dictionary<string, string> ParentOf = new()
    {
        ["HandLeft"] = "ArmLeft",
        ["HandRight"] = "ArmRight",
        ["FootLeft"] = "LegLeft",
        ["FootRight"] = "LegRight",
        ["ArmLeft"] = "Torso",
        ["ArmRight"] = "Torso",
        ["LegLeft"] = "Torso",
        ["LegRight"] = "Torso",
        ["Head"] = "Torso",
    };
}

[Serializable, NetSerializable]
public sealed partial class DHSplintDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>
/// Жгут или турникет: накладывается на руку или ногу (выбранная зона или самая кровоточащая конечность),
/// останавливает кровотечение из неё. Держать дольше 10 минут нельзя — конечность начинает отмирать.
/// Снимается действием на пациенте — жгут возвращается в руки.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHTourniquetComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>На сколько уменьшается наружное кровотечение при наложении.</summary>
    [DataField]
    public float BleedReduction = 8f;
}

/// <summary>
/// Полевая повязка на часть тела (окклюзионная повязка — на грудь): уменьшает внутреннее кровотечение в ней,
/// наружное кровотечение и немного лечит.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHFieldDressingComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public string Part = "Torso";

    /// <summary>Во сколько раз остаётся внутреннее кровотечение части.</summary>
    [DataField]
    public float InternalBleedingFactor = 0.5f;

    [DataField]
    public float BleedReduction = 6f;

    [DataField]
    public DamageSpecifier Heal = new();

    /// <summary>Окклюзионная: закрывает рану груди — пневмоторакс перестаёт нарастать.</summary>
    [DataField]
    public bool SealsChest;
}

/// <summary>
/// Игла для декомпрессии (план осады п. 18): стравливает напряжённый пневмоторакс в поле. Временная мера — до дренажа.
/// </summary>
[RegisterComponent]
public sealed partial class DHDecompressionNeedleComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    /// <summary>Шанс промахнуться мимо плевральной полости (урон, без эффекта; игла не расходуется).</summary>
    [DataField]
    public float FailChance = 0.15f;

    /// <summary>Сколько напряжение после стравливания не растёт.</summary>
    [DataField]
    public TimeSpan Relief = TimeSpan.FromMinutes(3);
}

[Serializable, NetSerializable]
public sealed partial class DHNeedleDecompressionDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHTourniquetDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHFieldDressingDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>
/// Мёртвого сейчас не поднять дефибриллятором и СЛР: сердце отказало или его нет (план осады п. 18). Ставится и
/// снимается травмами раз в секунду — починили или пересадили сердце, и снова можно.
/// </summary>
[RegisterComponent]
public sealed partial class DHReviveBlockedComponent : Component
{
    [DataField]
    public LocId Reason = "dh-revive-heart-failed";
}

[Serializable, NetSerializable]
public enum DHSpinalInjury : byte
{
    None,
    /// <summary>Паралич ног.</summary>
    Legs,
    /// <summary>Полный паралич: ноги и руки.</summary>
    Full,
}

/// <summary>
/// Протез или кибернетическая конечность (план осады п. 18, п. 29): не кровит, не ломается, нервов нет. Обычный протез
/// просто возвращает конечность; «Тиски» и «Опора» дают бонусы ценой отторжения (импланты).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHProstheticComponent : Component;
