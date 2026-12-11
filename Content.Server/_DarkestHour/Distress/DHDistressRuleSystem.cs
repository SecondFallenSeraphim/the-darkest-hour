using System.Linq;
using Content.Server._DarkestHour.Rastar;
using Content.Server._DarkestHour.Assault;
using Content.Shared._DarkestHour.Assault;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Station.Systems;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Chat;
using Content.Shared.Access.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Events;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Distress;

public enum DHDistressOutcome : byte
{
    None,
    /// <summary>Ядро и узлы уничтожены, Растара не осталось.</summary>
    OnkMajor,
    /// <summary>Кобальтовая торпеда, экспедиция успела уйти.</summary>
    OnkMinor,
    /// <summary>Кобальт выжег всё — и экспедицию тоже.</summary>
    Scorched,
    /// <summary>Экспедиция ушла или вышло время, ядро живо.</summary>
    RastarMinor,
    /// <summary>Экспедиция погибла или зараза попала на корабль.</summary>
    RastarMajor,
}

public enum DHDistressSpreadStage : byte
{
    Local,
    Spreading,
    Critical,
}

[RegisterComponent]
public sealed partial class DHDistressColonyComponent : Component
{
    [DataField] public string System = "DHSystemDistress";
    [DataField] public string Body = "Saltern";
    [DataField] public LocId SystemName = "dh-distress-system-name";
    [DataField] public LocId ExpeditionBriefing = "dh-distress-briefing-ek";
    [DataField] public LocId SurvivorBriefing = "dh-distress-briefing-survivor";
}

/// <summary>
/// «Сигнал бедствия» (решения автора 2026-12-04, claude/distress-signal.md): Экспедиционный Корпус ОНК на авианосце
/// отвечает на сигнал бедствия с колонии, захваченной Растаром.
/// </summary>
[RegisterComponent, Access(typeof(DHDistressRuleSystem)), AutoGenerateComponentPause]
public sealed partial class DHDistressRuleComponent : Component
{
    /// <summary>Авианосец ЭК ОНК: нижняя палуба (уровни над «Зоной вылета» — файлы _deck и _island рядом).</summary>
    [DataField]
    public ResPath CarrierPath = new("/Maps/_DarkestHour/Distress/onk_carrier.yml");

    [DataField]
    public EntProtoId CarrierStation = "DHStationEKCarrier";

    [DataField]
    public LocId CarrierName = "dh-distress-carrier-name";

    [DataField]
    public ResPath DropshipPath = new("/Maps/_DarkestHour/Shuttles/imperial_dropship.yml");

    [DataField]
    public List<LocId> DropshipNames = new() { "dh-distress-dropship-name" };

    /// <summary>Звёздная система режима: авианосец на её карте, колония — «поверхность» тела для посадки «Мидуэя».</summary>
    [DataField]
    public string System = "DHSystemDistress";

    [DataField]
    public string Body = "Saltern";

    [DataField] public LocId SystemName = "dh-distress-system-name";
    [DataField] public LocId ExpeditionBriefing = "dh-distress-briefing-ek";
    [DataField] public LocId SurvivorBriefing = "dh-distress-briefing-survivor";

    [DataField]
    public System.Numerics.Vector2 CarrierPosition = new(0f, 600f);

    /// <summary>Сознание ролью призрака — если игрок из персонализации его не взял.</summary>
    [DataField]
    public EntProtoId MindProto = "DHRastarMind";

    /// <summary>Когда проверить, взял ли кто-то Сознание из персонализации.</summary>
    [ViewVariables]
    public TimeSpan? MindCheckAt;

    /// <summary>Шанс, что выживший уже заражён (сам не знает).</summary>
    [DataField]
    public float SurvivorInfectedChance = 0.3f;

    /// <summary>Торпеду можно вызвать не раньше этого с начала раунда — или когда пала половина экспедиции.</summary>
    [DataField]
    public TimeSpan TorpedoAfter = TimeSpan.FromMinutes(25);

    [DataField]
    public TimeSpan TorpedoCountdown = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan TimeLimit = TimeSpan.FromMinutes(75);

    [ViewVariables]
    public EntityUid? Carrier;

    [ViewVariables]
    public MapId CarrierMap = MapId.Nullspace;

    [ViewVariables]
    public MapId ColonyMap = MapId.Nullspace;

    [ViewVariables]
    public EntityUid? CarrierStationUid;

    /// <summary>Челнок побывал на колонии (дальше — проверка заразы на авианосце).</summary>
    [ViewVariables]
    public bool VisitedColony;

    [DataField, AutoPausedField]
    public TimeSpan RoundStart;

    [DataField, AutoPausedField]
    public TimeSpan? TorpedoAt;

    [ViewVariables]
    public bool TorpedoAnnouncedMinute;

    [DataField, AutoPausedField]
    public TimeSpan NextCheck;

    [ViewVariables]
    public int ExpeditionSpawned;

    [ViewVariables]
    public DHDistressOutcome Outcome;

    /// <summary>Spreading: nodes (не ядро). Баланс 2026-12-10: 3 (было 2).</summary>
    [DataField]
    public int SpreadNodes = 3;

    /// <summary>Spreading: клетки покрова. Баланс 2026-12-10: 140 (было 70).</summary>
    [DataField]
    public int SpreadCover = 140;

    /// <summary>Critical: nodes. Баланс 2026-12-10: 5 (было 4).</summary>
    [DataField]
    public int CriticalNodes = 5;

    /// <summary>Critical: покров. Баланс 2026-12-10: 280 (было 160).</summary>
    [DataField]
    public int CriticalCover = 280;

    /// <summary>Задержка подъёма стадии. Баланс 2026-12-10: 4 мин (было 90с).</summary>
    [DataField]
    public TimeSpan SpreadRiseDelay = TimeSpan.FromMinutes(4);

    [DataField]
    public TimeSpan SpreadFallDelay = TimeSpan.FromMinutes(3);

    [ViewVariables]
    public DHDistressSpreadStage SpreadStage;

    [ViewVariables]
    public DHDistressSpreadStage PendingSpreadStage;

    [DataField, AutoPausedField]
    public TimeSpan? SpreadCandidateSince;

    [DataField, AutoPausedField]
    public TimeSpan NextSpreadCheck;

    [DataField] public int ReconReward = 1200;
    [DataField] public int NodeReward = 1800;
    [DataField] public int LandingReward = 1800;
    [DataField] public int CoreReward = 3500;
    [DataField] public TimeSpan LandingHoldTime = TimeSpan.FromSeconds(90);

    [ViewVariables] public bool ReconComplete;
    [ViewVariables] public bool NodeComplete;
    [ViewVariables] public bool LandingComplete;
    [ViewVariables] public bool CoreComplete;
    [ViewVariables] public HashSet<EntityUid> KnownNodes = new();
    [ViewVariables] public HashSet<EntityUid> KnownCores = new();
    [DataField, AutoPausedField] public TimeSpan? LandingHeldSince;
    [ViewVariables] public EntityUid? LandingHeldZone;
}

/// <summary>Боец Экспедиционного Корпуса в этом раунде.</summary>
[RegisterComponent]
public sealed partial class DHExpeditionMemberComponent : Component;

/// <summary>Пульт кобальтовой торпеды на авианосце: два нажатия подряд у командования ЭК.</summary>
[RegisterComponent]
public sealed partial class DHCobaltTorpedoConsoleComponent : Component
{
    [ViewVariables]
    public TimeSpan ConfirmUntil;
}

public sealed partial class DHDistressRuleSystem : GameRuleSystem<DHDistressRuleComponent>
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DHRastarSystem _rastar = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private ServerGameTicker _serverTicker = default!;
    [Dependency] private Content.Server._DarkestHour.Carrier.DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private Content.Server._DarkestHour.Assault.DHDropshipSystem _dropships = default!;
    [Dependency] private Content.Server._DarkestHour.Shuttles.Rift.DHLandingSystem _landing = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private Content.Server.Station.Systems.ServerStationJobsSystem _stationJobs = default!;
    [Dependency] private Content.Shared.Mind.SharedMindSystem _mind = default!;
    [Dependency] private ISharedPlayerManager _playerManager = default!;
    private readonly HashSet<PlayerJobSpawnAttemptEvent> _strickenReservations = new();

    private static readonly SoundSpecifier AlarmSound = new SoundPathSpecifier("/Audio/Announcements/war.ogg");
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);
    private static readonly HashSet<string> ExpeditionJobs =
    [
        "DHEKPlatoonCommander", "DHEKSergeant", "DHEKRifleman", "DHEKMachinegunner", "DHEKMedic", "DHEKFlamer",
        "DHEKEngineer", "DHEKQuartermaster", "DHEKPilot",
    ];

    private const string SurvivorJob = "DHDistressSurvivor";
    private const string StrickenJob = "DHDistressStricken";
    private const string MindJob = "DHDistressRastarMind";

    /// <summary>Сколько ждать игрока-Сознание после старта, прежде чем отдать роль призракам.</summary>
    private static readonly TimeSpan MindGrace = TimeSpan.FromSeconds(20);
    private readonly HashSet<Entity<DHRastarCoverComponent>> _strickenCover = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<PlayerJobSpawnAttemptEvent>(OnJobSpawnAttempt);
        SubscribeLocalEvent<PlayerJobSpawnAttemptFinishedEvent>(OnJobSpawnAttemptFinished);
        SubscribeLocalEvent<DHRastarMindComponent, MindAddedMessage>(OnRastarMindTaken);
        SubscribeLocalEvent<DHCobaltTorpedoConsoleComponent, ActivateInWorldEvent>(OnTorpedoActivate);
        InitializeObjectives();
    }

    // ---------------------------------------------------------------- старт

    protected override void Started(Entity<DHDistressRuleComponent, GameRuleComponent> rule,
        ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);
        rule.Comp1.RoundStart = Timing.CurTime;
        if (GameTicker.RunLevel == GameRunLevel.InRound)
            Setup((rule.Owner, rule.Comp1));
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        var query = EntityQueryEnumerator<DHDistressRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var uid, out var comp, out var gameRule))
        {
            if (GameTicker.IsGameRuleActive((uid, gameRule)))
                Setup((uid, comp));
        }
    }

    /// <summary>
    /// Авианосец ЭК — вторая станция раунда на карте звёздной системы режима; «Мидуэй» стоит в его «Зоне вылета».
    /// Колония — «поверхность» тела этой системы: челнок заходит на неё и садится на мини-ЗП. Сознание Растара — у ядра.
    /// </summary>
    private void Setup(Entity<DHDistressRuleComponent> rule)
    {
        UpdateStrickenSlots();
        if (rule.Comp.Carrier != null)
            return;

        rule.Comp.ColonyMap = _serverTicker.DefaultMap;
        if (_map.TryGetMap(rule.Comp.ColonyMap, out var colony) &&
            TryComp<DHDistressColonyComponent>(colony.Value, out var config))
        {
            rule.Comp.System = config.System;
            rule.Comp.Body = config.Body;
            rule.Comp.SystemName = config.SystemName;
            rule.Comp.ExpeditionBriefing = config.ExpeditionBriefing;
            rule.Comp.SurvivorBriefing = config.SurvivorBriefing;
        }

        var systemMap = _map.CreateMap(out var mapId);
        _meta.SetEntityName(systemMap, Loc.GetString(rule.Comp.SystemName));
        EnsureComp<Content.Shared._DarkestHour.Shuttles.Rift.DHStarSystemMapComponent>(systemMap).System = rule.Comp.System;
        var parallax = EnsureComp<Content.Shared.Parallax.ParallaxComponent>(systemMap);
        parallax.Parallax = "Default";
        Dirty(systemMap, parallax);
        rule.Comp.CarrierMap = mapId;

        if (!_loader.TryLoadGrid(mapId, rule.Comp.CarrierPath, out var grid, offset: rule.Comp.CarrierPosition))
        {
            Log.Error($"Distress: failed to load the carrier {rule.Comp.CarrierPath}");
            return;
        }

        var name = Loc.GetString(rule.Comp.CarrierName);
        _meta.SetEntityName(grid.Value, name);
        rule.Comp.Carrier = grid.Value;
        var stationConfig = new StationConfig
        {
            StationPrototype = rule.Comp.CarrierStation,
            StationComponentOverrides = new ComponentRegistry(),
        };
        rule.Comp.CarrierStationUid = _station.InitializeNewStation(stationConfig, new[] { grid.Value.Owner }, name);

        // Авианосец не садится; уровни над «Зоной вылета» и челнок — как у имперского.
        EnsureComp<Content.Server._DarkestHour.Shuttles.Rift.DHNoSurfaceLandingComponent>(grid.Value);
        _carrierDecks.LoadDecks(grid.Value, rule.Comp.CarrierPath, rule.Comp.CarrierStationUid);
        var names = rule.Comp.DropshipNames.Select(n => Loc.GetString(n)).ToList();
        _dropships.SpawnDropships(grid.Value, rule.Comp.CarrierStationUid, rule.Comp.DropshipPath, names);

        if (_map.TryGetMap(rule.Comp.ColonyMap, out var colonyMap))
            _landing.RegisterSurface(rule.Comp.System, rule.Comp.Body, colonyMap.Value);

        // Сознание — роль из персонализации; если на старте её никто не взял, через MindGrace — роль призрака.
        rule.Comp.MindCheckAt = Timing.CurTime + MindGrace;
    }

    /// <summary>
    /// Сознание кто-то занял (игрок из персонализации или призрак) — место «Сознание Растара» закрывается, чтобы не
    /// было второго.
    /// </summary>
    private void OnRastarMindTaken(Entity<DHRastarMindComponent> ent, ref MindAddedMessage args)
    {
        _rastar.EnsureMindActions(ent);

        var rules = QueryActiveRules();
        if (!rules.MoveNext(out _, out _, out _, out _))
            return;

        var stations = EntityQueryEnumerator<StationJobsComponent>();
        while (stations.MoveNext(out var station, out var jobs))
        {
            if (_stationJobs.GetJobs(station, jobs).ContainsKey(MindJob))
                _stationJobs.TrySetJobSlot(station, MindJob, 0, stationJobs: jobs);
        }
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent ev)
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out var comp, out _, out _))
        {
            if (ev.JobId != null && ExpeditionJobs.Contains(ev.JobId))
            {
                EnsureComp<DHExpeditionMemberComponent>(ev.Mob);
                EnsureComp<DHAssaultFighterComponent>(ev.Mob).Faction = DHAssaultFaction.Expedition;
                if (ev.LateJoin)
                    EntityManager.System<Content.Server._DarkestHour.Squads.DHSquadSystem>()
                        .AssignExpeditionLateJoin(ev.Mob, ev.JobId);
                comp.ExpeditionSpawned++;
                SendBriefing(ev.Player, comp.ExpeditionBriefing);
            }

            else if (ev.JobId == MindJob)
            {
                // Сознание из персонализации — к ядру. Ничьё Сознание-роль призрака (если уже стояло) уступает место.
                var stale = new List<EntityUid>();
                var minds = EntityQueryEnumerator<DHRastarMindComponent>();
                while (minds.MoveNext(out var other, out _))
                {
                    if (other != ev.Mob && !_mind.TryGetMind(other, out _, out _))
                        stale.Add(other);
                }

                foreach (var other in stale)
                    QueueDel(other);

                if (_rastar.FindCore() is { } mindCore)
                    _transform.SetCoordinates(ev.Mob, Transform(mindCore).Coordinates);

                SendBriefing(ev.Player, "dh-distress-briefing-rastar-mind");
            }
            else if (ev.JobId == StrickenJob)
            {
                // Поражённый из лобби: появляется у очага уже телом Растара. Ядро могли отстроить в другом месте —
                // тогда переносим к нему, на клетку покрова рядом.
                if (_rastar.FindCore() is { } core &&
                    !_transform.InRange(Transform(ev.Mob).Coordinates, Transform(core).Coordinates, 12f))
                {
                    _strickenCover.Clear();
                    _lookup.GetEntitiesInRange(Transform(core).Coordinates, 6f, _strickenCover);
                    if (_strickenCover.Count > 0)
                        _transform.SetCoordinates(ev.Mob, Transform(_random.Pick(_strickenCover)).Coordinates);
                }

                _rastar.MakeStricken(ev.Mob);
                SendBriefing(ev.Player, "dh-distress-briefing-stricken");
            }
            else if (ev.JobId == SurvivorJob)
            {
                SendBriefing(ev.Player, comp.SurvivorBriefing);
                // Часть выживших уже несёт споры — и не знает об этом.
                if (_random.Prob(comp.SurvivorInfectedChance))
                {
                    _rastar.Infect(ev.Mob);
                    if (TryComp<DHRastarInfectedComponent>(ev.Mob, out var infected))
                        infected.Incubation = _random.NextFloat(360f, 720f);
                }
            }
        }
        UpdateStrickenSlots();
    }

    private void OnPlayerAttached(PlayerAttachedEvent ev) => UpdateStrickenSlots();

    private void OnPlayerDetached(PlayerDetachedEvent ev) => UpdateStrickenSlots();

    private int CountActivePlayers()
    {
        if (GameTicker.RunLevel == GameRunLevel.PreRoundLobby)
            return GameTicker.ReadyPlayerCount();

        return _playerManager.Sessions.Count(session =>
            session.Status == SessionStatus.InGame &&
            session.AttachedEntity is { } entity &&
            !TerminatingOrDeleted(entity) && !HasComp<GhostComponent>(entity));
    }

    private int CountOccupiedStricken()
    {
        var count = 0;
        var query = EntityQueryEnumerator<DHRastarStrickenComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_mind.TryGetMind(uid, out _, out var mind) && mind.UserId != null)
                count++;
        }
        return count;
    }

    private void OnJobSpawnAttempt(PlayerJobSpawnAttemptEvent ev)
    {
        if (ev.Cancelled || ev.JobId != StrickenJob || !QueryActiveRules().MoveNext(out _, out _, out _, out _))
            return;

        if (GetFreeStrickenSlots() <= 0 ||
            _strickenReservations.Any(reservation => reservation.Player.UserId == ev.Player.UserId))
        {
            ev.Cancelled = true;
            _chatManager.DispatchServerMessage(ev.Player, Loc.GetString("dh-rastar-latejoin-full"));
            return;
        }

        _strickenReservations.Add(ev);
        UpdateStrickenSlots();
    }

    private void OnJobSpawnAttemptFinished(PlayerJobSpawnAttemptFinishedEvent ev)
    {
        if (_strickenReservations.Remove(ev.Attempt))
            UpdateStrickenSlots();
    }

    private int GetFreeStrickenSlots() => Math.Max(0,
        DHRastarEvolution.GetStrickenSlotLimit(CountActivePlayers()) -
        CountOccupiedStricken() - _strickenReservations.Count);

    private void UpdateStrickenSlots()
    {
        var free = GetFreeStrickenSlots();
        var stations = EntityQueryEnumerator<StationJobsComponent>();
        while (stations.MoveNext(out var station, out var jobs))
        {
            if (!_stationJobs.GetJobs(station, jobs).ContainsKey(StrickenJob))
                continue;

            _stationJobs.TrySetJobSlot(station, StrickenJob, free, stationJobs: jobs);
        }
    }

    private void SendBriefing(ICommonSession player, LocId key)
    {
        var briefing = Loc.GetString(key);
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", briefing));
        _chatManager.ChatMessageToOne(ChatChannel.Server, FormattedMessage.RemoveMarkupOrThrow(briefing),
            wrapped, default, false, player.Channel);
    }

    public EntityUid? ColonySurface()
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out var rule, out _, out _))
        {
            if (_map.TryGetMap(rule.ColonyMap, out var map))
                return map.Value;
        }

        return null;
    }

    // ---------------------------------------------------------------- ход раунда

    protected override void ActiveTick(EntityUid uid, DHDistressRuleComponent component, GameRuleComponent gameRule,
        float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        var now = Timing.CurTime;
        if (component.MindCheckAt is { } mindAt && now >= mindAt)
        {
            component.MindCheckAt = null;
            if (_rastar.FindCore() is { } core && _rastar.GetMind() == null)
                Spawn(component.MindProto, Transform(core).Coordinates);
        }

        if (component.Outcome != DHDistressOutcome.None || now < component.NextCheck)
            return;

        component.NextCheck = now + CheckInterval;
        UpdateStrickenSlots();
        var rule = (uid, component);
        UpdateSpread(rule, now);
        UpdateObjectives(rule, now);

        if (component.TorpedoAt is { } at)
        {
            if (now >= at)
            {
                Detonate(rule);
                return;
            }

            if (!component.TorpedoAnnouncedMinute && at - now <= TimeSpan.FromMinutes(1))
            {
                component.TorpedoAnnouncedMinute = true;
                Announce(Loc.GetString("dh-distress-torpedo-minute"));
            }
        }

        // Челнок сел на колонии — дальше следим, что он привезёт на авианосец.
        var ships = EntityQueryEnumerator<Content.Server._DarkestHour.Assault.DHDropshipComponent, TransformComponent>();
        while (ships.MoveNext(out _, out _, out var shipXform))
        {
            if (shipXform.MapID == component.ColonyMap)
                component.VisitedColony = true;
        }

        var (ekAlive, _) = Expedition(null);
        var rastarAlive = 0;
        var bodies = EntityQueryEnumerator<DHRastarComponent, MobStateComponent>();
        while (bodies.MoveNext(out var body, out _, out _))
        {
            if (!_mobState.IsDead(body))
                rastarAlive++;
        }

        // Очаг уничтожен: ни ядра, ни Сознания, ни живых тел.
        if (_rastar.FindCore() == null && _rastar.GetMind() == null && rastarAlive == 0)
        {
            End(rule, DHDistressOutcome.OnkMajor);
            return;
        }

        // Экспедиция погибла целиком.
        if (component.ExpeditionSpawned > 0 && ekAlive == 0)
        {
            End(rule, DHDistressOutcome.RastarMajor);
            return;
        }

        // Челнок вернулся с колонии, а на авианосце — Растар или заражённый.
        if (component.VisitedColony && Contaminated(component.CarrierMap))
        {
            End(rule, DHDistressOutcome.RastarMajor);
            return;
        }

        if (now - component.RoundStart >= component.TimeLimit)
            End(rule, DHDistressOutcome.RastarMinor);
    }

    /// <summary>Живые бойцы ЭК (не Растар) — всего и вне колонии.</summary>
    private (int Alive, int Outside) Expedition(DHDistressRuleComponent? rule)
    {
        var alive = 0;
        var outside = 0;
        var query = EntityQueryEnumerator<DHExpeditionMemberComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (_mobState.IsDead(uid) || HasComp<DHRastarComponent>(uid))
                continue;

            alive++;
            if (rule != null && xform.MapID == rule.CarrierMap)
                outside++;
        }

        return (alive, outside);
    }

    /// <summary>На карте авианосца (корпус, уровни, пристыкованный челнок) есть Растар или заражённый.</summary>
    private bool Contaminated(MapId carrierMap)
    {
        var rastar = EntityQueryEnumerator<DHRastarComponent, MobStateComponent, TransformComponent>();
        while (rastar.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapID == carrierMap && xform.GridUid != null && !_mobState.IsDead(uid))
                return true;
        }

        var infected = EntityQueryEnumerator<DHRastarInfectedComponent, TransformComponent>();
        while (infected.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID == carrierMap && xform.GridUid != null)
                return true;
        }

        return false;
    }

    // ---------------------------------------------------------------- кобальтовая торпеда

    private void OnTorpedoActivate(Entity<DHCobaltTorpedoConsoleComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        var user = args.User;
        if (!_access.IsAllowed(user, ent))
        {
            _popup.PopupEntity(Loc.GetString("dh-distress-torpedo-denied"), ent, user);
            return;
        }

        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out var comp, out _, out _))
        {
            if (comp.TorpedoAt != null)
            {
                _popup.PopupEntity(Loc.GetString("dh-distress-torpedo-already",
                    ("seconds", (int) (comp.TorpedoAt.Value - Timing.CurTime).TotalSeconds)), ent, user);
                return;
            }

            var now = Timing.CurTime;
            var (alive, _) = Expedition(null);
            var halfLost = comp.ExpeditionSpawned > 0 && alive * 2 <= comp.ExpeditionSpawned;
            if (now - comp.RoundStart < comp.TorpedoAfter && !halfLost)
            {
                _popup.PopupEntity(Loc.GetString("dh-distress-torpedo-not-yet",
                    ("minutes", (int) Math.Ceiling((comp.TorpedoAfter - (now - comp.RoundStart)).TotalMinutes))),
                    ent, user);
                return;
            }

            if (now > ent.Comp.ConfirmUntil)
            {
                ent.Comp.ConfirmUntil = now + TimeSpan.FromSeconds(5);
                _popup.PopupEntity(Loc.GetString("dh-distress-torpedo-confirm"), ent, user, PopupType.LargeCaution);
                return;
            }

            comp.TorpedoAt = now + comp.TorpedoCountdown;
            Announce(Loc.GetString("dh-distress-torpedo-launched",
                ("minutes", (int) comp.TorpedoCountdown.TotalMinutes)));
            return;
        }
    }

    /// <summary>Кобальт-60 над колонией: всё живое на её уровнях гибнет, биомасса выгорает.</summary>
    private void Detonate(Entity<DHDistressRuleComponent> rule)
    {
        var lethal = new DamageSpecifier { DamageDict = { ["Radiation"] = 400, ["Heat"] = 200 } };

        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        var victims = new List<EntityUid>();
        while (mobs.MoveNext(out var uid, out _, out var xform))
        {
            if (OnColony(rule.Comp, xform))
                victims.Add(uid);
        }

        foreach (var uid in victims)
        {
            _damageable.TryChangeDamage(uid, lethal, ignoreResistances: true);
            if (!_mobState.IsDead(uid))
                _mobState.ChangeMobState(uid, MobState.Dead);
        }

        var biomass = EntityQueryEnumerator<DHRastarComponent, TransformComponent>();
        var burn = new List<EntityUid>();
        while (biomass.MoveNext(out var uid, out _, out var xform))
        {
            if (OnColony(rule.Comp, xform) && !HasComp<MobStateComponent>(uid))
                burn.Add(uid);
        }

        foreach (var uid in burn)
        {
            QueueDel(uid);
        }

        var (_, outside) = Expedition(rule.Comp);
        End(rule, outside > 0 ? DHDistressOutcome.OnkMinor : DHDistressOutcome.Scorched);
    }

    // ---------------------------------------------------------------- конец

    private void Announce(string message)
    {
        _chat.DispatchGlobalAnnouncement(message, Loc.GetString("dh-distress-sender"), playSound: true,
            announcementSound: AlarmSound, colorOverride: Color.FromHex("#8fb35a"));
    }

    private void End(Entity<DHDistressRuleComponent> rule, DHDistressOutcome outcome)
    {
        if (rule.Comp.Outcome != DHDistressOutcome.None)
            return;

        rule.Comp.Outcome = outcome;
        Announce(Loc.GetString(OutcomeText(outcome)));
        _roundEnd.EndRound(TimeSpan.FromMinutes(1));
    }

    private static string OutcomeText(DHDistressOutcome outcome)
    {
        return outcome switch
        {
            DHDistressOutcome.OnkMajor => "dh-distress-outcome-onk-major",
            DHDistressOutcome.OnkMinor => "dh-distress-outcome-onk-minor",
            DHDistressOutcome.Scorched => "dh-distress-outcome-scorched",
            DHDistressOutcome.RastarMinor => "dh-distress-outcome-rastar-minor",
            DHDistressOutcome.RastarMajor => "dh-distress-outcome-rastar-major",
            _ => "dh-distress-outcome-none",
        };
    }

    protected override void AppendRoundEndText(Entity<DHDistressRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(rule, ref args);
        args.AddLine(Loc.GetString(OutcomeText(rule.Comp.Outcome)));
        args.AddLine(Loc.GetString("dh-distress-end-spores"));
    }
}
