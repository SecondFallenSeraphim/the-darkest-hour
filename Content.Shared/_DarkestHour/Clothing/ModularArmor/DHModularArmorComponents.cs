using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Clothing.ModularArmor;

// Модульная броня (этап 6; с 2026-12-03 — МБ-4 обеих сторон). Экзоскелет (outerClothing) с пятью слотами модулей
// (торс, руки, ноги) и слотом спецсистемы. Модуль защищает только свою часть тела: часть выбирается до брони (травмы бьют туда же),
// модуль теряет прочность на поглощённом уроне и, разбитый, перестаёт защищать. Лёгкие и композитные модули меняются
// на ходу с задержкой, тяжёлые — только у стойки обслуживания брони. Скорость — произведение штрафов модулей.

[Serializable, NetSerializable]
public enum DHArmorSlot : byte
{
    Torso,
    ArmLeft,
    ArmRight,
    LegLeft,
    LegRight,
    Special,

    /// <summary>
    /// Второй слот спецсистемы (ЭМБ-5, решение автора 2026-12-03): встаёт любая спецсистема, когда первый занят —
    /// у десантника там пехотный щит.
    /// </summary>
    Special2,
}

[Serializable, NetSerializable]
public enum DHArmorClass : byte
{
    Light,
    Heavy,
    Composite,

    /// <summary>
    /// Экспериментальные пластины ЭМБ-5 ассоциативного десантника (план осады п. 28): класс брони как у лёгких, прочность
    /// выше, вес как у композитных.
    /// </summary>
    Experimental,

    /// <summary>Пластины МБ-3Р (разведка, решение автора 2026-12-03): класс брони 1, прочность 140.</summary>
    Recon,

    /// <summary>Пластины гермокостюма пилота МБ-4КП (решение автора 2026-12-03): класс брони 1.</summary>
    Pilot,
}

[Serializable, NetSerializable]
public enum DHArmorSpecialKind : byte
{
    /// <summary>Автоаптечка: сама вкалывает дозу при тяжёлых ранениях.</summary>
    AutoMed,

    /// <summary>Встроенное оружие: действием выдвигается в руку.</summary>
    Weapon,

    /// <summary>Дополнительное хранилище (в т.ч. для баков огнемёта): открывается действием.</summary>
    Storage,

    /// <summary>Ком-модуль связи: приказы своим вокруг (план осады п. 26, <c>DHOrdersModule</c>).</summary>
    Comms,

    /// <summary>
    /// Жизнеобеспечение МБ-4КП (решение автора 2026-12-03): включается действием, даёт воздух и держит холод, пока не
    /// кончится запас (~10 мин); выключенный — медленно восполняется. Дальше нужен баллон.
    /// </summary>
    LifeSupport,

    /// <summary>Пехотный щит ЭМБ-5 (<see cref="DHInfantryShieldComponent"/> на модуле): работает сам, действие — статус.</summary>
    Shield,

    /// <summary>
    /// Модуль маскировки (решение автора 2026-12-03, снайперы и разведка): включённый прячет носителя от приборов, глазами —
    /// мерцающий силуэт. Запас (~3 мин) тает стоя медленно, шагом — быстрее, бег срывает маскировку; выстрел раскрывает
    /// на ~5 с. Выключенный восполняется. Те же поля запаса, что у жизнеобеспечения.
    /// </summary>
    Camo,
}

[Serializable, NetSerializable]
public enum DHExoClass : byte
{
    Light,
    Medium,
    Heavy,
}

/// <summary>
/// Экзоскелет — основа модульной брони (решение автора 2026-11-11). Класс задаёт, какие пластины на него встают
/// (лёгкий — композитные, средний — композитные и лёгкие, тяжёлый — тяжёлые), скорость носителя (вес пластин экзоскелет
/// несёт сам: лёгкий слегка ускоряет, средний компенсирует ровно, тяжёлый замедляет), разгрузку (доля веса остального
/// снаряжения, которая ложится на носителя) и силу удара в ближнем бою. У лёгкого нет спецсистемы и он не герметичен.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHExoskeletonComponent : Component
{
    [DataField]
    public DHExoClass Class = DHExoClass.Medium;

    /// <summary>Классы пластин, которые встают на этот экзоскелет.</summary>
    [DataField]
    public List<DHArmorClass> Plates = new() { DHArmorClass.Composite, DHArmorClass.Light };

    /// <summary>Множитель скорости носителя (пластины уже учтены).</summary>
    [DataField]
    public float Speed = 1f;

    /// <summary>Доля веса остального снаряжения, которая ложится на носителя.</summary>
    [DataField]
    public float LoadFactor = 0.7f;

    /// <summary>Множитель урона в ближнем бою (кулаки и любое холодное оружие).</summary>
    [DataField]
    public float MeleeMultiplier = 1.25f;

    /// <summary>
    /// Прибавка дробящего урона к каждому удару в ближнем бою (после множителя): сервоприводы бьют сами по себе,
    /// поэтому даже лёгкий нож или кулак в тяжёлом экзоскелете бьёт ощутимо.
    /// </summary>
    [DataField]
    public float MeleeBluntBonus;

    /// <summary>Есть ли слот спецсистемы.</summary>
    [DataField]
    public bool Special = true;

    /// <summary>Сколько слотов спецсистем (2 — у ЭМБ-5: второй под щит или ещё одну систему).</summary>
    [DataField]
    public int SpecialSlots = 1;

    /// <summary>Множитель урона от падения с высоты и аварии летательного аппарата (у МБ-4КП — вдвое меньше).</summary>
    [DataField]
    public float FallDamageMultiplier = 1f;
}

/// <summary>Корпус модульной брони.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHModularArmorComponent : Component
{
    /// <summary>
    /// Совместимость: встают только модули с той же меткой (или без неё). МБ-4 обеих сторон — одна модель («mb4»):
    /// имперская пластина встаёт на республиканский экзоскелет и наоборот, но остаётся своего цвета.
    /// </summary>
    [DataField(required: true)]
    public string Faction = string.Empty;

    [DataField]
    public EntProtoId SpecialAction = "DHActionArmorSpecial";

    [DataField, AutoNetworkedField]
    public EntityUid? SpecialActionEntity;

    /// <summary>Действие второй спецсистемы (<see cref="DHArmorSlot.Special2"/>).</summary>
    [DataField]
    public EntProtoId SpecialAction2 = "DHActionArmorSpecial2";

    [DataField, AutoNetworkedField]
    public EntityUid? SpecialAction2Entity;

    /// <summary>Задержка установки/снятия модуля по классам, секунды.</summary>
    [DataField]
    public Dictionary<DHArmorClass, float> SwapTime = new()
    {
        [DHArmorClass.Light] = 3f,
        [DHArmorClass.Composite] = 5f,
        [DHArmorClass.Heavy] = 8f,
        [DHArmorClass.Experimental] = 4f,
        [DHArmorClass.Recon] = 4f,
        [DHArmorClass.Pilot] = 4f,
    };

    /// <summary>Тяжёлый модуль без стойки обслуживания: можно, но долго, секунды.</summary>
    [DataField]
    public float HeavyFieldSwapTime = 20f;

    /// <summary>Модули, которые ставятся при создании корпуса (наборы подклассов).</summary>
    [DataField]
    public Dictionary<DHArmorSlot, EntProtoId> StartingModules = new();

    /// <summary>
    /// Что надевается в слоты правой/левой руки и ноги, пока корпус надет и в нём стоит модуль этой конечности
    /// (защита считается по самим модулям).
    /// </summary>
    [DataField]
    public Dictionary<DHArmorSlot, EntProtoId> Covers = new();

    /// <summary>RSI слоёв спецсистем на персонаже (state — <see cref="DHArmorSpecialComponent.Layer"/>).</summary>
    [DataField]
    public string? SpecialRsi;

    /// <summary>
    /// RSI правого наплечника цвета отряда (серый, красится в цвет отряда; рисуется, пока стоит пластина правой руки,
    /// с её повреждениями — <c>_damaged</c> / <c>_broken</c>); null — нет.
    /// </summary>
    [DataField]
    public string? PatchRsi;

    [DataField]
    public string PatchState = "patch";

    /// <summary>Надетые сейчас части (сервер).</summary>
    [ViewVariables]
    public Dictionary<DHArmorSlot, EntityUid> CoverEntities = new();
}

/// <summary>
/// Модуль руки или ноги модульной брони в слоте инвентаря этой конечности: появляется, когда корпус с модулем надет,
/// и пропадает, когда корпус сняли или модуль вынули. Снять отдельно нельзя.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHArmorLimbCoverComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Suit;

    /// <summary>Слоты модулей корпуса, которые показывает эта часть.</summary>
    [DataField]
    public List<DHArmorSlot> Slots = new();
}

/// <summary>Тяжёлые перчатки: действия с задержкой (перевязка, установка, ремонт) идут медленнее.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHClumsyGlovesComponent : Component
{
    [DataField]
    public float DoAfterMultiplier = 1.5f;
}

/// <summary>Модуль брони.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DHArmorModuleComponent : Component
{
    [DataField(required: true)]
    public DHArmorSlot Slot;

    [DataField]
    public DHArmorClass Class = DHArmorClass.Light;

    /// <summary>Фракция модуля; пусто — подходит к любому корпусу (спецсистемы).</summary>
    [DataField]
    public string Faction = string.Empty;

    /// <summary>Множитель скорости носителя.</summary>
    [DataField]
    public float Speed = 1f;

    [DataField]
    public float MaxIntegrity = 150f;

    [DataField, AutoNetworkedField]
    public float Integrity = 150f;

    /// <summary>Слой на персонаже (rsi + состояние), рисуется поверх корпуса.</summary>
    [DataField]
    public string? EquippedRsi;

    [DataField]
    public string? EquippedState;

    /// <summary>
    /// В RSI есть состояния повреждений: «_damaged» (ниже половины прочности — трещины, нагар) и «_broken» (разбит —
    /// сколы). Без них разбитый модуль просто затемняется.
    /// </summary>
    [DataField]
    public bool DamageStates;

    /// <summary>Сколько прочности восстанавливает одна сварка.</summary>
    [DataField]
    public float RepairAmount = 60f;

    /// <summary>
    /// Пули/осколки, застрявшие в пластине (осада 2026-12-17): сначала извлечь хирургическим инструментом,
    /// потом варить. При извлечении выпадают предметы <c>DHExtractedBullet</c>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int StuckBullets;

    public bool Broken => Integrity <= 0f;
}

/// <summary>Спецсистема (модуль слота <see cref="DHArmorSlot.Special"/>).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHArmorSpecialComponent : Component
{
    [DataField(required: true)]
    public DHArmorSpecialKind Kind;

    /// <summary>Слой спецсистемы на персонаже — state в <see cref="DHModularArmorComponent.SpecialRsi"/>.</summary>
    [DataField]
    public string? Layer;

    // --- жизнеобеспечение и маскировка
    /// <summary>Полный запас, секунды.</summary>
    [DataField]
    public float MaxReserve = 600f;

    [DataField, AutoNetworkedField]
    public float Reserve = 600f;

    [DataField, AutoNetworkedField]
    public bool Active;

    /// <summary>Сколько секунд запаса восполняется за секунду, пока система выключена.</summary>
    [DataField]
    public float Recharge = 0.33f;

    // --- оружие
    [DataField]
    public EntProtoId? Weapon;

    [DataField, AutoNetworkedField]
    public EntityUid? WeaponEntity;

    [DataField]
    public string WeaponContainer = "dh_armor_weapon";

    // --- автоаптечка
    [DataField]
    public string Solution = "automed";

    /// <summary>Общий урон носителя, с которого аптечка срабатывает.</summary>
    [DataField]
    public float Threshold = 70f;

    [DataField]
    public float Dose = 10f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    [DataField, AutoNetworkedField]
    public TimeSpan NextUse;
}

/// <summary>
/// Отдельная броня по частям тела вне модулей (шлем — голова). Состояние сетевое: у наплечника и наколенника часть
/// тела выставляется по слоту при надевании (<see cref="DHLimbPadsComponent"/>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHPartArmorComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<string> Parts = new();

    /// <summary>
    /// Класс брони (0–6, осада 2026-12-17): 0 — нет, 1–3 жилет, 4–6 модульная.
    /// Пуля с классом бронепробития не ниже этого пробивает.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int ArmorClass = 1;

    /// <summary>
    /// Свой класс для отдельных частей (немодульная броня на всё тело: торс плотнее конечностей). Части отсюда
    /// защищены, даже если их нет в <see cref="Parts"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, int> Classes = new();

    /// <summary>Класс брони на части тела; 0 — часть не закрыта.</summary>
    public int ClassFor(string part)
    {
        if (Classes.TryGetValue(part, out var level))
            return level;

        return Parts.Contains(part) ? ArmorClass : 0;
    }

    /// <summary>Наибольший класс среди закрытых частей.</summary>
    public int MaxClass()
    {
        var max = Parts.Count > 0 ? ArmorClass : 0;
        foreach (var level in Classes.Values)
        {
            max = Math.Max(max, level);
        }

        return max;
    }
}

/// <summary>
/// Жилет-носитель пластин классов 1–3 (осада 2026-12-17): без пластины своего класса броня = 0.
/// Модульная броня уже требует модуль в слоте; здесь то же правило для мягких бронежилетов.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHVestPlateCarrierComponent : Component
{
    /// <summary>Какой класс пластины нужен (1–3).</summary>
    [DataField]
    public int RequiredPlateClass = 1;

    /// <summary>Пластина, вставляемая при создании жилета (наборы ролей).</summary>
    [DataField]
    public EntProtoId? StartingPlate;

    /// <summary>Задержка установки/снятия пластины, секунды.</summary>
    [DataField]
    public float SwapTime = 3f;
}

/// <summary>
/// Съёмная бронепластина жилета (классы 1–3). Класс должен совпадать с носителем, иначе броня не активируется.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DHArmorPlateComponent : Component
{
    [DataField]
    public int PlateClass = 1;

    [DataField]
    public float MaxIntegrity = 120f;

    [DataField, AutoNetworkedField]
    public float Integrity = 120f;

    /// <summary>Сколько прочности восстанавливает одна сварка (после извлечения застрявших пуль).</summary>
    [DataField]
    public float RepairAmount = 50f;

    /// <summary>Пули, застрявшие в пластине жилета — извлечение до сварки (как у модулей).</summary>
    [DataField, AutoNetworkedField]
    public int StuckBullets;

    public bool Broken => Integrity <= 0f;
}

/// <summary>
/// Ранец для запасных пластин (решение автора 2026-12-03): пока он на спине, пластины ставятся и снимаются быстрее.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHArmorModulePackComponent : Component
{
    [DataField]
    public float SwapMultiplier = 0.6f;
}

[Serializable, NetSerializable]
public sealed partial class DHVestPlateInsertDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHVestPlateRemoveDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Стойка обслуживания брони: рядом с ней ставятся и снимаются тяжёлые модули.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHArmorRackComponent : Component
{
    [DataField]
    public float Range = 2f;
}

/// <summary>Встроенное оружие спецсистемы: из руки не выбрасывается, при снятии брони убирается обратно.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHArmorWeaponItemComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Module;
}

[Serializable, NetSerializable]
public sealed partial class DHArmorModuleInsertDoAfterEvent : DoAfterEvent
{
    [DataField]
    public DHArmorSlot Slot;

    private DHArmorModuleInsertDoAfterEvent()
    {
    }

    public DHArmorModuleInsertDoAfterEvent(DHArmorSlot slot)
    {
        Slot = slot;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class DHArmorModuleRemoveDoAfterEvent : DoAfterEvent
{
    [DataField]
    public DHArmorSlot Slot;

    private DHArmorModuleRemoveDoAfterEvent()
    {
    }

    public DHArmorModuleRemoveDoAfterEvent(DHArmorSlot slot)
    {
        Slot = slot;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class DHArmorModuleRepairDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHArmorPlateRepairDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Извлечение застрявшей пули из модуля или пластины (этап ремонта до сварки).</summary>
[Serializable, NetSerializable]
public sealed partial class DHArmorExtractBulletDoAfterEvent : SimpleDoAfterEvent;

public sealed partial class DHArmorSpecialActionEvent : InstantActionEvent
{
    /// <summary>Чья спецсистема: первого или второго слота.</summary>
    [DataField]
    public DHArmorSlot Slot = DHArmorSlot.Special;
}

public static class DHModularArmor
{
    /// <summary>Максимальный класс пехотной брони / бронепробития (осада 2026-12-17, шкала 0–6).</summary>
    public const int MaxClass = 6;

    /// <summary>
    /// Класс брони модуля (осада 2026-12-17): без брони — 0; композитный / развед / пилот — 4 (лёгкий модуль);
    /// лёгкий и экспериментальный — 5 (обычный модуль); тяжёлый — 6.
    /// Пуля с классом бронепробития не ниже класса брони пробивает (полный урон), иначе — заброневая травма.
    /// </summary>
    public static int Level(DHArmorClass cls)
    {
        return cls switch
        {
            DHArmorClass.Composite => 4,
            DHArmorClass.Recon => 4,
            DHArmorClass.Pilot => 4,
            DHArmorClass.Light => 5,
            DHArmorClass.Experimental => 5,
            DHArmorClass.Heavy => 6,
            _ => 0,
        };
    }

    /// <summary>
    /// Базовая доля (3%) для непробития: износ пластины и урон сквозь (осада 2026-12-17; было 5% сквозь).
    /// </summary>
    public const float BlockedBaseFraction = 0.03f;

    /// <summary>
    /// Доля прочности пластины, снимаемая при непробитии.
    /// <c>wear% = 3% × (1 + 0.25 × (P - 1) / max(A, 1))</c> — слабый БП по высокой броне жрёт пластину меньше.
    /// </summary>
    public static float BlockedWearFraction(int penetrationClass, int armorClass)
    {
        var a = Math.Max(armorClass, 1);
        var p = Math.Max(penetrationClass, 0);
        return BlockedBaseFraction * (1f + 0.25f * (p - 1) / a);
    }

    /// <summary>
    /// Доля урона пули, проходящая сквозь непробитую броню тупым ударом.
    /// <c>through% = 3% × (1 + 0.15 × P / A)</c> — чуть больше при более сильном «недобое».
    /// </summary>
    public static float BlockedThroughFraction(int penetrationClass, int armorClass)
    {
        var a = Math.Max(armorClass, 1);
        var p = Math.Max(penetrationClass, 0);
        return BlockedBaseFraction * (1f + 0.15f * p / a);
    }

    /// <summary>
    /// Устаревшее имя: базовые 3% сквозь. Предпочтительно <see cref="BlockedThroughFraction"/>.
    /// </summary>
    public const float BlockedFraction = BlockedBaseFraction;

    /// <summary>
    /// Перелом под непробитой бронёй (решение автора 2026-11-18): шанс по калибру — по физическому урону пули.
    /// Пистолет (~20) — почти никогда, винтовка (30–45) — изредка, крупный калибр (60+) — заметно.
    /// </summary>
    public static float BlockedFractureChance(float bulletDamage)
    {
        return Math.Clamp((bulletDamage - 25f) / 150f, 0f, 0.5f);
    }

    /// <summary>Доля физического урона не от пуль (холодное оружие, взрывы), проходящая через броню.</summary>
    public const float NonBulletFraction = 0.5f;

    /// <summary>Износ модуля при пробитии — доля урона пули.</summary>
    public const float PenetratedWear = 0.5f;

    /// <summary>Макс. застрявших пуль в одной пластине/модуле (как осколки в травме).</summary>
    public const int MaxStuckBullets = 5;

    /// <summary>Шанс застрять при непробитии (пуля остановилась в пластине).</summary>
    public const float StuckOnBlockChance = 0.45f;

    /// <summary>Шанс застрять при пробитии (часть металла осталась в пластине).</summary>
    public const float StuckOnPenChance = 0.15f;

    /// <summary>Предмет, выпадающий при извлечении пули из пластины или тела.</summary>
    public static readonly EntProtoId ExtractedBulletProto = "DHExtractedBullet";

    /// <summary>Контейнер жилетной пластины (классы 1–3).</summary>
    public const string VestPlateContainerId = "dh_vest_plate";

    public static string ContainerId(DHArmorSlot slot) => "dh_armor_" + slot.ToString().ToLowerInvariant();

    /// <summary>Слот инвентаря, который занимает модуль конечности (null — торс, спецсистема).</summary>
    public static string? InventorySlot(DHArmorSlot slot)
    {
        return slot switch
        {
            DHArmorSlot.ArmLeft => "armLeft",
            DHArmorSlot.ArmRight => "armRight",
            DHArmorSlot.LegLeft => "legLeft",
            DHArmorSlot.LegRight => "legRight",
            _ => null,
        };
    }

    public static readonly DHArmorSlot[] Slots =
    {
        DHArmorSlot.Torso, DHArmorSlot.ArmLeft, DHArmorSlot.ArmRight, DHArmorSlot.LegLeft, DHArmorSlot.LegRight,
        DHArmorSlot.Special, DHArmorSlot.Special2,
    };

    /// <summary>Слоты спецсистем.</summary>
    public static readonly DHArmorSlot[] SpecialSlots = { DHArmorSlot.Special, DHArmorSlot.Special2 };

    public static bool IsSpecial(DHArmorSlot slot) => slot is DHArmorSlot.Special or DHArmorSlot.Special2;

    /// <summary>Какой слот защищает часть тела (категория органа из травм).</summary>
    public static DHArmorSlot? SlotFor(string part)
    {
        return part switch
        {
            "Torso" => DHArmorSlot.Torso,
            // Кисти защищают перчатки (DHPartArmor), не модули рук.
            "ArmLeft" => DHArmorSlot.ArmLeft,
            "ArmRight" => DHArmorSlot.ArmRight,
            // Стопы защищают только ботинки (DHPartArmor), не модули ног.
            "LegLeft" => DHArmorSlot.LegLeft,
            "LegRight" => DHArmorSlot.LegRight,
            _ => null,
        };
    }
}
