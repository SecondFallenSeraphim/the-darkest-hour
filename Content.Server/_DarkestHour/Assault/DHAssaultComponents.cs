using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Assault;

/// <summary>Итог раунда «Штурм».</summary>
public enum DHAssaultOutcome : byte
{
    None,

    /// <summary>Образец вывезен и войска Республики уничтожены.</summary>
    ImperialMajor,

    /// <summary>Войска Республики уничтожены без образца — или образец вывезен, но гарнизон жив.</summary>
    ImperialMinor,

    /// <summary>Десант отбит, Империя отступила.</summary>
    RepublicMinor,

    /// <summary>Авианосец сбит и упал на планету.</summary>
    RepublicMajor,
}

/// <summary>
/// Правило раунда «Штурм»: фаза подготовки, прыжок авианосца, образец, итоги, подкрепления волнами.
/// </summary>
[RegisterComponent, Access(typeof(DHAssaultRuleSystem), typeof(DHWaldenConflictSystem))]
public sealed partial class DHAssaultRuleComponent : Component
{
    #region Настройка

    /// <summary>Шаттл авианосца (грид-файл).</summary>
    [DataField]
    public ResPath CarrierPath = new("/Maps/_DarkestHour/Shuttles/imperial_carrier.yml");

    /// <summary>Челноки десанта: грид и имена (по одному челноку на имя), стыкуются к авианосцу.</summary>
    [DataField]
    public ResPath DropshipPath = new("/Maps/_DarkestHour/Shuttles/imperial_dropship.yml");

    [DataField]
    public List<LocId> DropshipNames = new() { "dh-dropship-name-alpha", "dh-dropship-name-bravo" };

    /// <summary>Станция авианосца: должности экипажа и десанта.</summary>
    [DataField]
    public EntProtoId CarrierStation = "DHStationImperialCarrier";

    [DataField]
    public LocId CarrierName = "dh-assault-carrier-name";

    /// <summary>Соседняя система, откуда авианосец начинает раунд (Walden default: VAL-18 for VAL-7 conflict).</summary>
    [DataField]
    public ProtoId<DHStarSystemPrototype> StartSystem = "DHSystemVAL18";

    /// <summary>Точка появления авианосца в соседней системе (метры от начала отсчёта системы).</summary>
    [DataField]
    public System.Numerics.Vector2 StartPosition = new(-2000f, 3000f);

    /// <summary>Система целевого landable (Walden default: VAL-7).</summary>
    [DataField]
    public ProtoId<DHStarSystemPrototype> TargetSystem = "DHSystemVAL7";

    /// <summary>Id небесного тела целевого landable (Walden default: VAL-7-B).</summary>
    [DataField]
    public string TargetBody = "B";

    /// <summary>Фаза подготовки: разрывной генератор авианосца заблокирован, гарнизон укрепляется.</summary>
    [DataField]
    public TimeSpan PrepTime = TimeSpan.FromMinutes(12);

    /// <summary>Лимит раунда: к этому сроку образец не вывезен — малая победа Республики.</summary>
    [DataField]
    public TimeSpan TimeLimit = TimeSpan.FromMinutes(75);

    /// <summary>Поисковая операция после падения авианосца: столько длится, если выжившие не добиты раньше.</summary>
    [DataField]
    public TimeSpan SearchTime = TimeSpan.FromMinutes(10);

    /// <summary>Сколько раз за раунд каждая сторона может вернуть погибшего бойца волной подкреплений.</summary>
    [DataField]
    public Dictionary<DHAssaultFaction, int> Tickets = new()
    {
        { DHAssaultFaction.Republic, 15 },
        { DHAssaultFaction.Empire, 25 },
    };

    /// <summary>Как часто приходят волны подкреплений.</summary>
    [DataField]
    public Dictionary<DHAssaultFaction, TimeSpan> WaveInterval = new()
    {
        { DHAssaultFaction.Republic, TimeSpan.FromMinutes(6) },
        { DHAssaultFaction.Empire, TimeSpan.FromMinutes(5) },
    };

    /// <summary>Музыка стороны при выдаче роли (появление в раунде и с волной подкреплений).</summary>
    [DataField]
    public Dictionary<DHAssaultFaction, SoundSpecifier> BriefingSound = new()
    {
        { DHAssaultFaction.Republic, new SoundPathSpecifier("/Audio/_DarkestHour/Antag/republic_anthem.ogg") },
        { DHAssaultFaction.Empire, new SoundPathSpecifier("/Audio/_DarkestHour/Antag/imperial_raid_start.ogg") },
    };

    /// <summary>Должность, в которой возвращаются погибшие.</summary>
    [DataField]
    public Dictionary<DHAssaultFaction, ProtoId<JobPrototype>> ReinforcementJob = new()
    {
        { DHAssaultFaction.Republic, "DHGarrisonRifleman" },
        { DHAssaultFaction.Empire, "DHMarineRifleman" },
    };

    /// <summary>Прочность авианосца «для ПКО»: на нуле авианосец падает на планету.</summary>
    [DataField]
    public float CarrierHull = 100f;

    #endregion

    #region Состояние

    [DataField]
    public EntityUid? Carrier;

    [DataField]
    public EntityUid? CarrierStationUid;

    [DataField]
    public TimeSpan PrepEnd;

    [DataField]
    public TimeSpan RoundLimit;

    [DataField]
    public bool PrepAnnounced;

    /// <summary>Авианосец вошёл в систему базы.</summary>
    [DataField]
    public bool Arrived;

    [DataField]
    public bool RepublicDestroyedAnnounced;

    [DataField]
    public DHAssaultOutcome Outcome = DHAssaultOutcome.None;

    [DataField]
    public bool SampleExtracted;

    /// <summary>Образец вывезли ЧВК LA-V на своём шаттле (план п. 11) — провал для обеих сторон.</summary>
    [DataField]
    public bool SampleStolen;

    /// <summary>Авианосец сбит: когда закончится поисковая операция.</summary>
    [DataField]
    public TimeSpan? SearchEnd;

    /// <summary>Сторона каждого игрока раунда — для подкреплений.</summary>
    [ViewVariables]
    public Dictionary<NetUserId, DHAssaultFaction> Players = new();

    [DataField]
    public Dictionary<DHAssaultFaction, TimeSpan> NextWave = new();

    /// <summary>Ghosts who pressed Ready for the next wave (cleared on spawn / when they leave).</summary>
    [ViewVariables]
    public HashSet<NetUserId> ReadyForWave = new();

    [DataField]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextGhostStatusPush;

    #endregion
}

/// <summary>Станция одной из сторон «Штурма»: кто на ней появляется — боец этой стороны.</summary>
[RegisterComponent]
public sealed partial class DHAssaultFactionStationComponent : Component
{
    [DataField(required: true)]
    public DHAssaultFaction Faction;
}

/// <summary>
/// Приветствие при появлении — своё у каждой карты (план осады п. 23, решение автора 2026-11-20). Ставится на станцию
/// карты в прототипе <c>gameMap</c> (stations → components). Нет на карте — общее приветствие
/// (<c>dh-assault-briefing-republic/empire</c>). Тексты получают <c>$minutes</c> (до разрыва) и <c>$relief</c> (до эскадры).
/// </summary>
[RegisterComponent]
public sealed partial class DHAssaultMapBriefingComponent : Component
{
    [DataField(required: true)]
    public Dictionary<DHAssaultFaction, LocId> Briefings = new();
}

/// <summary>Боец «Штурма»: по нему считаются живые силы сторон.</summary>
[RegisterComponent]
public sealed partial class DHAssaultFighterComponent : Component
{
    [DataField]
    public DHAssaultFaction Faction;
}

/// <summary>Имперский десантный авианосец: прочность «для ПКО», падение.</summary>
[RegisterComponent]
public sealed partial class DHAssaultCarrierComponent : Component
{
    [DataField]
    public float Hull = 100f;

    [DataField]
    public float MaxHull = 100f;

    [DataField]
    public bool Downed;

    /// <summary>Падение: когда авианосец рушится на поверхность.</summary>
    [DataField]
    public TimeSpan? CrashAt;

    /// <summary>Падение: когда рвутся взрывы по корпусу (после выхода на поверхность).</summary>
    [DataField]
    public TimeSpan? ImpactAt;
}

/// <summary>
/// Станция на поверхности планеты: при создании карта станции становится поверхностью тела звёздной системы
/// (биом, атмосфера, освещение), и посадочные консоли садятся именно на неё.
/// </summary>
[RegisterComponent]
public sealed partial class DHPlanetBaseComponent : Component
{
    [DataField(required: true)]
    public ProtoId<DHStarSystemPrototype> System;

    /// <summary>Id тела в системе.</summary>
    [DataField(required: true)]
    public string Body = string.Empty;

    /// <summary>
    /// Поверхность нарисована вручную: карта станции — сама поверхность (база и вся местность на одном гриде карты),
    /// биома нет. Тело даёт только свет, тяжесть и воздух; воздух открытой местности и построек — из атмосферы карты,
    /// без потайловой симуляции. Зоны посадки — маяки <c>DHLandingZonePad</c>, расставленные на карте.
    /// </summary>
    [DataField]
    public bool Mapped;

    /// <summary>Load the configured levels without changing an already configured surface.</summary>
    [DataField]
    public bool LevelsOnly;

    /// <summary>Нарисованная поверхность: тайл грунта — им застилаются пустые места (маяк ЗП, обстрел).</summary>
    [DataField]
    public ProtoId<Content.Shared.Maps.ContentTileDefinition> GroundTile = "FloorAsteroidSand";

    /// <summary>Нарисованная поверхность: какие ещё тайлы считаются голой землёй (мешки с песком).</summary>
    [DataField]
    public HashSet<ProtoId<Content.Shared.Maps.ContentTileDefinition>> GroundTiles = new();

    /// <summary>Запас вокруг базы, где биом не ставит деревья и камни, тайлов.</summary>
    [DataField]
    public int ClearMargin = 6;

    /// <summary>Готовые зоны посадки вокруг базы: имя → точка на поверхности (мировые координаты).</summary>
    [DataField]
    public Dictionary<string, System.Numerics.Vector2> LandingZones = new();

    /// <summary>Сколько тайлов вокруг ЗП биом оставляет чистыми.</summary>
    [DataField]
    public int LandingZoneClear = 10;

    /// <summary>
    /// Подземный уровень (бункер): грид, который грузится на свою карту «под» базой с тем же смещением, так что
    /// координаты уровней совпадают. Связь — лестницы, люки и лифт (DHLevelSystem). Нет — бункера нет.
    /// </summary>
    [DataField]
    public ResPath? Underground;

    [DataField]
    public LocId UndergroundName = "dh-bunker-name";

    /// <summary>Окружающий свет под землёй (почти темно: светят лампы бункера).</summary>
    [DataField]
    public Color UndergroundLight = Color.FromHex("#0d0c0b");

    [ViewVariables]
    public EntityUid? UndergroundGrid;

    /// <summary>
    /// Z-уровни над и под базой: номер уровня (−3..−1, +1..+8) → грид, который грузится на свою карту с тем же
    /// смещением. Уровень −1 из <see cref="Underground"/>, если его нет здесь. Поверхность — уровень 0.
    /// </summary>
    [DataField]
    public Dictionary<int, ResPath> Levels = new();

    /// <summary>
    /// Явные имена карт и соседей по номеру уровня. Ключи должны быть уникальны в стопке, связи выше/ниже —
    /// взаимными. Команда dhzsave печатает заготовку для этого поля.
    /// </summary>
    [DataField]
    public Dictionary<int, DHPlanetBaseLevelLinks> LevelLinks = new();

    /// <summary>
    /// Симулировать атмосферу гридов уровней (<see cref="Levels"/>) потайлово. false — без атмосферы грида: на
    /// отдельном гриде это вакуум (атмосфера карты действует только на тайлы самой карты-грида), поэтому на уровнях,
    /// где есть люди, не выключать (в «Восстании» выключение оставило этажи без воздуха, 2026-11-06).
    /// </summary>
    [DataField]
    public bool LevelAtmosphere = true;

    [ViewVariables]
    public Dictionary<int, EntityUid> LevelGrids = new();

    /// <summary>Своя погода нарисованной поверхности (иначе — по умолчанию DHWeatherSchedule: песчаные бури).</summary>
    [DataField]
    public List<Content.Shared._DarkestHour.Environment.DHWeatherOption>? Weather;

    [DataField]
    public TimeSpan? WeatherMinClear;

    [DataField]
    public TimeSpan? WeatherMaxClear;

    [DataField]
    public TimeSpan? WeatherFirstDelay;
}

[DataDefinition]
public sealed partial record DHPlanetBaseLevelLinks
{
    [DataField(required: true)]
    public string MapKey = string.Empty;

    [DataField]
    public string MapAboveKey = string.Empty;

    [DataField]
    public string MapBelowKey = string.Empty;
}
