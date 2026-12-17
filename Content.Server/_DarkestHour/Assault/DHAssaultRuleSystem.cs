using System.Linq;
using System.Numerics;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Shared.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Antag;
using Content.Shared.Cuffs.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Station;
using Robust.Server.Player;
using Content.Shared.Chat;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Utility;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// Режим «Штурм». Гарнизон Республики (станция на планете) и Империя (авианосец в соседней системе). Фаза
/// подготовки: разрывной генератор авианосца заблокирован. Потом авианосец прыгает в систему базы и штурмует её;
/// задача — вывезти экспериментальный образец.
/// <list type="bullet">
/// <item>Авианосец ушёл из системы базы: образец на борту — победа Империи (крупная, если гарнизон уничтожен,
/// иначе малая); без образца — малая победа Империи, если гарнизон уничтожен, иначе малая победа Республики.</item>
/// <item>Авианосец сбит (прочность на нуле) — падает на планету: крупная победа Республики, поисковая операция.</item>
/// <item>Все силы Империи уничтожены — малая победа Республики. Лимит времени — то же, если гарнизон жив.</item>
/// </list>
/// Погибшие возвращаются волнами подкреплений, пока у стороны есть тикеты (Империя — пока цел авианосец).
/// </summary>
public sealed partial class DHAssaultRuleSystem : GameRuleSystem<DHAssaultRuleComponent>
{
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private Content.Server._DarkestHour.Chat.DHSpeechColorSystem _speechColor = default!;
    [Dependency] private Content.Server._DarkestHour.Carrier.DHCarrierDamageSystem _carrierDamage = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private DHDropshipSystem _dropships = default!;
    [Dependency] private Content.Server._DarkestHour.Carrier.DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private DHLandingSystem _landing = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DHRiftSystem _rift = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private ServerGameTicker _serverTicker = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHCarrierOrbitSystem _carrierOrbit = default!;

    public static readonly Color RepublicGreen = Color.FromHex("#7FAE46");
    public static readonly Color ImperialYellow = Color.FromHex("#F2C230");
    private static readonly SoundSpecifier AlarmSound = new SoundPathSpecifier("/Audio/Announcements/war.ogg");
    private static readonly SoundSpecifier AnnounceSound = new SoundPathSpecifier("/Audio/Announcements/announce.ogg");
    private static readonly SoundSpecifier CarrierArrivalSound =
        new SoundPathSpecifier("/Audio/_DarkestHour/Announcements/carrier_arrival.ogg");

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CrashDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ImpactDelay = TimeSpan.FromSeconds(9);

    public override void Initialize()
    {
        base.Initialize();

        // Карты звёздных систем создаёт DHRiftSystem на старте раунда — авианосец грузим после.
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting, after: new[] { typeof(DHRiftSystem) });
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
        SubscribeLocalEvent<DHAssaultFighterComponent, MobStateChangedEvent>(OnFighterMobState);
        SubscribeLocalEvent<DHAssaultCarrierComponent, DHCarrierAtmosphereTimeoutEvent>(OnAtmosphereTimeout);
        SubscribeNetworkEvent<DHAssaultReinforcementReadyEvent>(OnReinforcementReady);
        InitializeStats();
    }

    #region Старт

    protected override void Started(Entity<DHAssaultRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        var now = Timing.CurTime;
        rule.Comp1.PrepEnd = now + rule.Comp1.PrepTime;
        rule.Comp1.RoundLimit = now + rule.Comp1.TimeLimit;
        foreach (var (faction, interval) in rule.Comp1.WaveInterval)
        {
            rule.Comp1.NextWave[faction] = now + interval;
        }

        // Правило добавили посреди раунда — карты систем уже есть.
        if (GameTicker.RunLevel == GameRunLevel.InRound)
            SetupCarrier((rule.Owner, rule.Comp1));
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        var query = EntityQueryEnumerator<DHAssaultRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var uid, out var comp, out var gameRule))
        {
            if (GameTicker.IsGameRuleActive((uid, gameRule)))
                SetupCarrier((uid, comp));
        }
    }

    /// <summary>Авианосец в соседней системе — вторая станция раунда с должностями Империи.</summary>
    private void SetupCarrier(Entity<DHAssaultRuleComponent> rule)
    {
        if (rule.Comp.Carrier != null)
            return;

        if (_celestial.GetSystemMap(rule.Comp.StartSystem) is not { } map ||
            !_celestial.TryGetSystem(map, out _, out var origin) ||
            !TryComp<MapComponent>(map, out var mapComp))
        {
            Log.Error($"Assault: no map for the carrier start system {rule.Comp.StartSystem}");
            return;
        }

        if (!_loader.TryLoadGrid(mapComp.MapId, rule.Comp.CarrierPath, out var grid,
                offset: origin + rule.Comp.StartPosition))
        {
            Log.Error($"Assault: failed to load the carrier {rule.Comp.CarrierPath}");
            return;
        }

        var name = Loc.GetString(rule.Comp.CarrierName);
        _meta.SetEntityName(grid.Value, name);

        // Палуба орудий пристроена к корпусу генератором карт — у её тайлов нет сохранённого воздуха.
        if (TryComp<GridAtmosphereComponent>(grid.Value, out var gridAtmos))
            _atmos.RebuildGridAtmosphere((grid.Value.Owner, gridAtmos, grid.Value.Comp));

        var carrier = EnsureComp<DHAssaultCarrierComponent>(grid.Value);
        carrier.Hull = rule.Comp.CarrierHull;
        carrier.MaxHull = rule.Comp.CarrierHull;
        rule.Comp.Carrier = grid.Value;

        // S0/S2: campaign orbit state for maneuver/cruise engine consoles.
        var campaignEnt = _carrierOrbit.EnsureCampaign(rule, rule.Comp.TargetSystem.Id);
        _carrierOrbit.BindCarrier(rule, grid.Value, campaignEnt.Comp);

        var config = new StationConfig
        {
            StationPrototype = rule.Comp.CarrierStation,
            StationComponentOverrides = new ComponentRegistry(),
        };
        rule.Comp.CarrierStationUid = _station.InitializeNewStation(config, new[] { grid.Value.Owner }, name);

        // Авианосец не садится: на поверхность ходят челноки, пристыкованные к нему.
        EnsureComp<DHNoSurfaceLandingComponent>(grid.Value);
        var dropshipNames = rule.Comp.DropshipNames.Select(n => Loc.GetString(n)).ToList();
        // Верхние уровни авианосца — полётная палуба и надстройка (2026-11-27); маркер стоянки челнока — на палубе.
        _carrierDecks.LoadDecks(grid.Value, rule.Comp.CarrierPath, rule.Comp.CarrierStationUid);
        _dropships.SpawnDropships(grid.Value, rule.Comp.CarrierStationUid, rule.Comp.DropshipPath, dropshipNames);

        // Фаза подготовки: разрывной генератор заблокирован до её конца.
        var generators = EntityQueryEnumerator<DHRiftGeneratorComponent, TransformComponent>();
        while (generators.MoveNext(out _, out var generator, out var xform))
        {
            if (xform.GridUid == grid.Value.Owner)
                generator.NextJump = rule.Comp.PrepEnd;
        }
    }

    #endregion

    #region Бойцы

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent ev)
    {
        if (!TryComp<DHAssaultFactionStationComponent>(ev.Station, out var factionStation))
            return;

        var faction = factionStation.Faction;
        EnsureComp<DHAssaultFighterComponent>(ev.Mob).Faction = faction;
        _speechColor.SetColor(ev.Mob, SpeechColor(faction));

        foreach (var rule in ActiveRules())
        {
            // Wave() also raises this event for ranks/abbrev/trucks; skip the intro briefing —
            // Wave sends dh-assault-reinforced instead.
            var returning = rule.Comp.Players.ContainsKey(ev.Player.UserId);
            rule.Comp.Players[ev.Player.UserId] = faction;
            if (returning)
                continue;

            var minutes = Math.Max(0, (int) Math.Ceiling((rule.Comp.PrepEnd - Timing.CurTime).TotalMinutes));
            // Эскадра Республики приходит к концу раунда (лимит времени — малая победа Республики).
            var relief = Math.Max(0, (int) Math.Ceiling((rule.Comp.RoundLimit - Timing.CurTime).TotalMinutes));
            var briefing = Loc.GetString(BriefingKey(faction), ("minutes", minutes), ("relief", relief));
            _antag.SendBriefing(ev.Player, briefing, FactionColor(faction),
                rule.Comp.BriefingSound.GetValueOrDefault(faction));
        }
    }

    /// <summary>Приветствие карты (план п. 23), иначе общее.</summary>
    private string BriefingKey(DHAssaultFaction faction)
    {
        var maps = EntityQueryEnumerator<DHAssaultMapBriefingComponent>();
        while (maps.MoveNext(out var map))
        {
            if (map.Briefings.TryGetValue(faction, out var key))
                return key;
        }

        return faction == DHAssaultFaction.Republic ? "dh-assault-briefing-republic" : "dh-assault-briefing-empire";
    }

    private void OnFighterMobState(Entity<DHAssaultFighterComponent> ent, ref MobStateChangedEvent args)
    {
        RecordMobState(ent, args); // итоги раунда: потери, убийства, спасения

        if (args.NewMobState != MobState.Dead ||
            !_mind.TryGetMind(ent.Owner, out _, out var mind) ||
            !_player.TryGetSessionById(mind.UserId, out var session))
        {
            return;
        }

        foreach (var rule in ActiveRules())
        {
            var faction = ent.Comp.Faction;
            var tickets = rule.Comp.Tickets.GetValueOrDefault(faction);
            if (tickets <= 0 || !CanReinforce(rule.Comp, faction))
            {
                _chatManager.DispatchServerMessage(session, Loc.GetString("dh-assault-no-reinforcements"));
                continue;
            }

            var wave = rule.Comp.NextWave.GetValueOrDefault(faction);
            var seconds = Math.Max(0, (int) (wave - Timing.CurTime).TotalSeconds);
            _chatManager.DispatchServerMessage(session, Loc.GetString("dh-assault-next-wave",
                ("minutes", seconds / 60), ("seconds", seconds % 60), ("tickets", tickets)));
            PushGhostStatus(session, rule.Comp, faction);
        }
    }

    private void OnReinforcementReady(DHAssaultReinforcementReadyEvent msg, EntitySessionEventArgs args)
    {
        foreach (var rule in ActiveRules())
        {
            if (!rule.Comp.Players.TryGetValue(args.SenderSession.UserId, out var faction))
                continue;

            var tickets = rule.Comp.Tickets.GetValueOrDefault(faction);
            // Ready is opt-in for ghosts/dead waiting on a wave — living fighters cannot queue.
            var waiting = args.SenderSession.AttachedEntity is { } attached &&
                          (HasComp<GhostComponent>(attached) ||
                           TryComp<MobStateComponent>(attached, out var mobState) &&
                           mobState.CurrentState == MobState.Dead);
            if (tickets <= 0 || !CanReinforce(rule.Comp, faction) || !waiting)
            {
                rule.Comp.ReadyForWave.Remove(args.SenderSession.UserId);
                PushGhostStatus(args.SenderSession, rule.Comp, faction);
                continue;
            }

            if (msg.Ready)
                rule.Comp.ReadyForWave.Add(args.SenderSession.UserId);
            else
                rule.Comp.ReadyForWave.Remove(args.SenderSession.UserId);

            PushGhostStatus(args.SenderSession, rule.Comp, faction);
        }
    }

    private void PushGhostStatus(ICommonSession session, DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        var tickets = rule.Tickets.GetValueOrDefault(faction);
        var available = tickets > 0 && CanReinforce(rule, faction);
        var wave = rule.NextWave.GetValueOrDefault(faction);
        var seconds = Math.Max(0, (int) (wave - Timing.CurTime).TotalSeconds);
        RaiseNetworkEvent(new DHAssaultReinforcementStatusEvent
        {
            Available = available,
            Ready = rule.ReadyForWave.Contains(session.UserId),
            Tickets = tickets,
            SecondsUntilWave = seconds,
        }, session);
    }

    private void PushGhostStatuses(DHAssaultRuleComponent rule)
    {
        foreach (var faction in Enum.GetValues<DHAssaultFaction>())
        {
            if (faction is DHAssaultFaction.Front or DHAssaultFaction.Expedition)
                continue;

            foreach (var session in WaitingForWave(rule, faction))
                PushGhostStatus(session, rule, faction);
        }
    }

    /// <summary>Живые и не связанные бойцы стороны.</summary>
    private int ActiveFighters(DHAssaultFaction faction)
    {
        var count = 0;
        var query = EntityQueryEnumerator<DHAssaultFighterComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var fighter, out var mobState))
        {
            if (fighter.Faction != faction || mobState.CurrentState == MobState.Dead)
                continue;

            if (TryComp<CuffableComponent>(uid, out var cuffable) && cuffable.CuffedHandCount > 0)
                continue;

            count++;
        }

        return count;
    }

    /// <summary>Сторона уничтожена: живых бойцов нет и вернуть некого.</summary>
    private bool FactionDestroyed(DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        if (ActiveFighters(faction) > 0)
            return false;

        return rule.Tickets.GetValueOrDefault(faction) <= 0 ||
               !CanReinforce(rule, faction) ||
               WaitingForWave(rule, faction).Count == 0;
    }

    private bool CanReinforce(DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        if (faction == DHAssaultFaction.Republic)
            return FactionStation(DHAssaultFaction.Republic) != null;

        return rule.CarrierStationUid != null &&
               rule.Carrier is { } carrier &&
               TryComp<DHAssaultCarrierComponent>(carrier, out var carrierComp) &&
               !carrierComp.Downed;
    }

    /// <summary>Погибшие игроки стороны, которых можно вернуть волной (сейчас призраки или мертвы).</summary>
    private List<ICommonSession> WaitingForWave(DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        var result = new List<ICommonSession>();
        foreach (var (user, playerFaction) in rule.Players)
        {
            if (playerFaction != faction ||
                !_player.TryGetSessionById(user, out var session) ||
                session.AttachedEntity is not { } attached)
            {
                continue;
            }

            var dead = HasComp<GhostComponent>(attached) ||
                       TryComp<MobStateComponent>(attached, out var mobState) && mobState.CurrentState == MobState.Dead;
            if (dead)
                result.Add(session);
        }

        return result;
    }

    /// <summary>Dead players who pressed Ready for this wave.</summary>
    private List<ICommonSession> ReadyWaitingForWave(DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        var result = new List<ICommonSession>();
        foreach (var session in WaitingForWave(rule, faction))
        {
            if (rule.ReadyForWave.Contains(session.UserId))
                result.Add(session);
        }

        return result;
    }

    private EntityUid? FactionStation(DHAssaultFaction faction)
    {
        var query = EntityQueryEnumerator<DHAssaultFactionStationComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Faction == faction)
                return uid;
        }

        return null;
    }

    private void Wave(DHAssaultRuleComponent rule, DHAssaultFaction faction)
    {
        if (!CanReinforce(rule, faction) ||
            FactionStation(faction) is not { } station ||
            !rule.ReinforcementJob.TryGetValue(faction, out var job))
        {
            return;
        }

        var returned = 0;
        // Ready-only: never auto-join non-Ready ghosts. Empty Ready set → skip this interval
        // (NextWave still advanced by ActiveTick); document in vehicle-turret / role-spawn docs.
        var queue = ReadyWaitingForWave(rule, faction);

        foreach (var session in queue)
        {
            if (rule.Tickets.GetValueOrDefault(faction) <= 0)
                break;

            rule.Tickets[faction]--;
            rule.ReadyForWave.Remove(session.UserId);
            var profile = _serverTicker.GetPlayerProfile(session);
            _mind.WipeMind(session);
            _serverTicker.DoSpawn(session, profile, station, job, true, out var mob, out _, out _);
            EnsureComp<DHAssaultFighterComponent>(mob).Faction = faction;
            _speechColor.SetColor(mob, SpeechColor(faction));
            // Match SpawnPlayer: ranks / abbrev / warcry / truck board message listen here.
            RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(
                mob, session, job, lateJoin: true, silent: true,
                joinOrder: 0, station, profile), broadcast: true);
            _antag.SendBriefing(session, Loc.GetString("dh-assault-reinforced",
                ("tickets", rule.Tickets[faction])), FactionColor(faction), rule.BriefingSound.GetValueOrDefault(faction));
            returned++;
        }

        if (returned > 0)
            Announce(faction, Loc.GetString("dh-assault-wave-arrived", ("count", returned), ("tickets", rule.Tickets[faction])));
    }

    #endregion

    #region Ход раунда

    protected override void ActiveTick(EntityUid uid, DHAssaultRuleComponent component, GameRuleComponent gameRule,
        float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        var now = Timing.CurTime;
        if (now < component.NextCheck || component.Outcome != DHAssaultOutcome.None && component.SearchEnd == null)
            return;

        component.NextCheck = now + CheckInterval;

        if (now >= component.NextGhostStatusPush)
        {
            component.NextGhostStatusPush = now + TimeSpan.FromSeconds(1);
            PushGhostStatuses(component);
        }

        if (!component.PrepAnnounced && now >= component.PrepEnd)
        {
            component.PrepAnnounced = true;
            Announce(DHAssaultFaction.Empire, "dh-assault-prep-over-empire");
            Announce(DHAssaultFaction.Republic, "dh-assault-prep-over-republic");
        }

        if (component.Carrier is { } carrier && TryComp<DHAssaultCarrierComponent>(carrier, out var carrierComp))
        {
            UpdateCrash(component, (carrier, carrierComp), now);

            var system = SystemOfMap(Transform(carrier).MapUid);
            if (!component.Arrived && system == component.TargetSystem.Id)
            {
                component.Arrived = true;
                // Звук прибытия авианосца в систему — обеим сторонам (решение автора 2026-11-26).
                Announce(DHAssaultFaction.Republic, "dh-assault-carrier-arrived", CarrierArrivalSound);
                Announce(DHAssaultFaction.Empire, "dh-assault-carrier-arrived-empire", CarrierArrivalSound);
            }

            // Авианосец ушёл из системы базы — итог по образцу и гарнизону.
            if (component.Arrived && !carrierComp.Downed && system != null && system != component.TargetSystem.Id)
            {
                var sample = SampleAboard(carrier);
                var republicDown = FactionDestroyed(component, DHAssaultFaction.Republic);
                component.SampleExtracted = sample;
                Finish(component, sample
                    ? (republicDown ? DHAssaultOutcome.ImperialMajor : DHAssaultOutcome.ImperialMinor)
                    : (republicDown ? DHAssaultOutcome.ImperialMinor : DHAssaultOutcome.RepublicMinor));
                return;
            }
        }

        // Поисковая операция после падения авианосца.
        if (component.SearchEnd is { } searchEnd)
        {
            if (now >= searchEnd || ActiveFighters(DHAssaultFaction.Empire) == 0)
            {
                component.SearchEnd = null;
                Finish(component, DHAssaultOutcome.RepublicMajor);
            }

            return;
        }

        if (component.Arrived)
        {
            if (!component.RepublicDestroyedAnnounced && FactionDestroyed(component, DHAssaultFaction.Republic))
            {
                component.RepublicDestroyedAnnounced = true;
                Announce(DHAssaultFaction.Empire, "dh-assault-garrison-destroyed");
            }

            var downed = component.Carrier is { } c && TryComp<DHAssaultCarrierComponent>(c, out var cc) && cc.Downed;
            if (!downed && FactionDestroyed(component, DHAssaultFaction.Empire))
            {
                Finish(component, DHAssaultOutcome.RepublicMinor);
                return;
            }
        }

        if (now >= component.RoundLimit)
        {
            Finish(component, FactionDestroyed(component, DHAssaultFaction.Republic)
                ? DHAssaultOutcome.ImperialMinor
                : DHAssaultOutcome.RepublicMinor);
            return;
        }

        foreach (var faction in Enum.GetValues<DHAssaultFaction>())
        {
            if (!component.WaveInterval.TryGetValue(faction, out var interval) ||
                now < component.NextWave.GetValueOrDefault(faction))
            {
                continue;
            }

            component.NextWave[faction] = now + interval;
            Wave(component, faction);
        }
    }

    /// <summary>Образец вывезли ЧВК LA-V (план п. 11): Империя его уже не получит, Республика не сохранила.</summary>
    public void MarkSampleStolen()
    {
        var query = QueryActiveRules();
        while (query.MoveNext(out _, out var rule, out _, out _))
        {
            rule.SampleStolen = true;
        }

        _chat.DispatchGlobalAnnouncement(Loc.GetString("dh-assault-sample-stolen"), Loc.GetString("dh-assault-outcome-sender"),
            true, null, Color.FromHex("#8A6AD0"));
    }

    private void Finish(DHAssaultRuleComponent rule, DHAssaultOutcome outcome)
    {
        if (rule.Outcome != DHAssaultOutcome.None && outcome != DHAssaultOutcome.RepublicMajor)
            return;

        rule.Outcome = outcome;
        _chat.DispatchGlobalAnnouncement(Loc.GetString(OutcomeText(outcome)), Loc.GetString("dh-assault-outcome-sender"),
            true, null, outcome is DHAssaultOutcome.ImperialMajor or DHAssaultOutcome.ImperialMinor
                ? ImperialYellow
                : RepublicGreen);
        _roundEnd.EndRound(TimeSpan.FromMinutes(1));
    }

    private static string OutcomeText(DHAssaultOutcome outcome)
    {
        return outcome switch
        {
            DHAssaultOutcome.ImperialMajor => "dh-assault-outcome-imperial-major",
            DHAssaultOutcome.ImperialMinor => "dh-assault-outcome-imperial-minor",
            DHAssaultOutcome.RepublicMajor => "dh-assault-outcome-republic-major",
            DHAssaultOutcome.RepublicMinor => "dh-assault-outcome-republic-minor",
            _ => "dh-assault-outcome-none",
        };
    }

    protected override void AppendRoundEndText(Entity<DHAssaultRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(rule, ref args);

        args.AddLine(Loc.GetString(OutcomeText(rule.Comp.Outcome)));
        args.AddLine(Loc.GetString(rule.Comp.SampleStolen ? "dh-assault-end-sample-stolen"
            : rule.Comp.SampleExtracted ? "dh-assault-end-sample-taken" : "dh-assault-end-sample-kept"));
        args.AddLine(Loc.GetString("dh-assault-end-tickets",
            ("republic", rule.Comp.Tickets.GetValueOrDefault(DHAssaultFaction.Republic)),
            ("empire", rule.Comp.Tickets.GetValueOrDefault(DHAssaultFaction.Empire))));
        args.AddLine("");
        AppendStats(rule.Comp, ref args);
    }

    #endregion

    #region Авианосец

    /// <summary>Урон авианосцу (админская команда): первому авианосцу активного «Штурма».</summary>
    public bool DamageCarrier(float amount)
    {
        return DamageCarrier(null, amount);
    }

    /// <summary>
    /// Попадание ПКО по гриду: если это авианосец «Штурма» — урон прочности; на нуле — падение на планету.
    /// <paramref name="grid"/> null — первый авианосец активного «Штурма». <paramref name="announce"/> false — без
    /// объявления (медленный урон от пробоин и пожаров, живучесть авианосца).
    /// </summary>
    public bool DamageCarrier(EntityUid? grid, float amount, bool announce = true)
    {
        foreach (var rule in ActiveRules())
        {
            if (rule.Comp.Carrier is not { } carrier || !TryComp<DHAssaultCarrierComponent>(carrier, out var comp) ||
                grid != null && grid != carrier)
            {
                continue;
            }

            if (comp.Downed)
                return false;

            comp.Hull = MathF.Max(0f, comp.Hull - amount);
            if (comp.Hull <= 0f)
                Down(rule.Comp, (carrier, comp));
            else if (announce)
                Announce(DHAssaultFaction.Empire, Loc.GetString("dh-assault-carrier-damaged", ("hull", (int) MathF.Ceiling(comp.Hull))));

            return true;
        }

        return false;
    }

    private void OnAtmosphereTimeout(Entity<DHAssaultCarrierComponent> carrier, ref DHCarrierAtmosphereTimeoutEvent args)
    {
        if (carrier.Comp.Downed || carrier.Comp.CrashAt != null)
            return;

        foreach (var rule in ActiveRules())
        {
            if (rule.Comp.Carrier != carrier.Owner)
                continue;

            // Premature crash: тот же pipeline, что и при Hull=0 (ПКО / живучесть).
            carrier.Comp.Hull = 0f;
            Announce(DHAssaultFaction.Empire, "dh-assault-carrier-atmosphere-timeout", AlarmSound);
            Down(rule.Comp, carrier);
            return;
        }
    }

    private void Down(DHAssaultRuleComponent rule, Entity<DHAssaultCarrierComponent> carrier)
    {
        carrier.Comp.Downed = true;
        carrier.Comp.CrashAt = Timing.CurTime + CrashDelay;
        // Падает: трясёт, по палубам взрывы и пожары до самого удара (2026-12-04).
        _carrierDamage.StartFalling(carrier, Timing.CurTime + CrashDelay + ImpactDelay);
        Announce(DHAssaultFaction.Empire, "dh-assault-carrier-falling", AlarmSound);
        Announce(DHAssaultFaction.Republic, "dh-assault-carrier-hit");
    }

    private void UpdateCrash(DHAssaultRuleComponent rule, Entity<DHAssaultCarrierComponent> carrier, TimeSpan now)
    {
        if (carrier.Comp.CrashAt is { } crashAt && now >= crashAt)
        {
            carrier.Comp.CrashAt = null;
            carrier.Comp.ImpactAt = now + ImpactDelay;

            // Не на поверхности — рушится на неё: из атмосферы — под собой, с орбиты — рядом с базой.
            if (!HasComp<DHPlanetSurfaceMapComponent>(Transform(carrier).MapUid) && CrashSite(carrier) is { } site)
                _landing.PlaceShuttle(carrier, site);
        }

        if (carrier.Comp.ImpactAt is { } impactAt && now >= impactAt)
        {
            carrier.Comp.ImpactAt = null;
            Impact(carrier);
            rule.Outcome = DHAssaultOutcome.RepublicMajor;
            rule.SearchEnd = now + rule.SearchTime;
            Announce(DHAssaultFaction.Republic, "dh-assault-search-operation");
            Announce(DHAssaultFaction.Empire, "dh-assault-crashed");
        }
    }

    /// <summary>Точка падения: из атмосферы — под авианосцем, иначе на поверхности тела базы в стороне от неё.</summary>
    private EntityCoordinates? CrashSite(EntityUid carrier)
    {
        if (TryComp<DHPlanetAtmosphereMapComponent>(Transform(carrier).MapUid, out var atmosphere) &&
            _landing.GetSurface(atmosphere.System, atmosphere.Body) is { } below)
        {
            var above = _transform.GetWorldPosition(carrier);
            for (var i = 0; i < 12; i++)
            {
                var offset = i == 0 ? Vector2.Zero : _random.NextAngle().ToVec() * _random.NextFloat(10f, 80f);
                var coordinates = new EntityCoordinates(below, ClampToMappedSurface(below, carrier, above + offset));
                if (_rift.ExitFree(carrier, coordinates))
                    return coordinates;
            }
        }

        var bases = EntityQueryEnumerator<DHPlanetBaseComponent>();
        while (bases.MoveNext(out var station, out var planetBase))
        {
            if (_landing.GetSurface(planetBase.System, planetBase.Body) is not { } surface ||
                _station.GetLargestGrid(station) is not { } baseGrid)
            {
                continue;
            }

            var center = _transform.GetWorldPosition(baseGrid);
            for (var i = 0; i < 12; i++)
            {
                var offset = _random.NextAngle().ToVec() * _random.NextFloat(90f, 160f);
                var coordinates = new EntityCoordinates(surface, ClampToMappedSurface(surface, carrier, center + offset));
                if (_rift.ExitFree(carrier, coordinates))
                    return coordinates;
            }
        }

        return null;
    }

    /// <summary>
    /// Нарисованная вручную поверхность конечна: за её краем нет грунта. Точку падения прижимаем внутрь карты
    /// с запасом на размер корабля.
    /// </summary>
    private Vector2 ClampToMappedSurface(EntityUid surface, EntityUid ship, Vector2 position)
    {
        if (!HasComp<DHMappedSurfaceComponent>(surface) || !TryComp<MapGridComponent>(surface, out var surfaceGrid))
            return position;

        var margin = 8f;
        if (TryComp<MapGridComponent>(ship, out var shipGrid))
            margin += Math.Max(shipGrid.LocalAABB.Width, shipGrid.LocalAABB.Height) / 2f;

        // LocalAABB у карты-грида бывает нулевым — рамку считаем по тайлам.
        var bounds = TileBounds(surface, surfaceGrid);
        if (bounds.Width <= margin * 2f || bounds.Height <= margin * 2f)
            return bounds.Center;

        return new Vector2(
            Math.Clamp(position.X, bounds.Left + margin, bounds.Right - margin),
            Math.Clamp(position.Y, bounds.Bottom + margin, bounds.Top - margin));
    }

    private Box2 TileBounds(EntityUid gridUid, MapGridComponent grid)
    {
        var any = false;
        var box = new Box2();
        foreach (var tile in _map.GetAllTiles(gridUid, grid))
        {
            var tileBox = Box2.FromDimensions(tile.GridIndices.X, tile.GridIndices.Y, 1f, 1f);
            box = any ? box.Union(tileBox) : tileBox;
            any = true;
        }

        return any ? box : grid.LocalAABB;
    }

    /// <summary>Удар о поверхность: взрывы по корпусу, шаттл больше не летает.</summary>
    private void Impact(EntityUid carrier)
    {
        if (TryComp<ShuttleComponent>(carrier, out var shuttle))
            shuttle.Enabled = false;

        if (!TryComp<MapGridComponent>(carrier, out var grid))
            return;

        var tiles = _map.GetAllTiles(carrier, grid).ToList();
        if (tiles.Count == 0)
            return;

        for (var i = 0; i < 6; i++)
        {
            var tile = _random.Pick(tiles);
            var coordinates = _map.GridTileToWorld(carrier, grid, tile.GridIndices);
            _explosion.QueueExplosion(coordinates, "Default", 140f, 4f, 18f, null);
        }

        // Корпус раскалывается на обломки, по всем палубам пожары (2026-12-04).
        _carrierDamage.Wreck(carrier);
    }

    private bool SampleAboard(EntityUid carrier)
    {
        var query = EntityQueryEnumerator<DHExperimentalSampleComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (_carrierDecks.OnCarrier(xform.GridUid, carrier))
                return true;
        }

        return false;
    }

    #endregion

    #region Помощники

    private IEnumerable<Entity<DHAssaultRuleComponent>> ActiveRules()
    {
        var result = new List<Entity<DHAssaultRuleComponent>>();
        var query = EntityQueryEnumerator<DHAssaultRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var uid, out var comp, out var gameRule))
        {
            if (GameTicker.IsGameRuleActive((uid, gameRule)))
                result.Add((uid, comp));
        }

        return result;
    }

    /// <summary>Звёздная система карты: карта системы, поверхность или атмосфера тела; null — в пути (FTL).</summary>
    private string? SystemOfMap(EntityUid? map)
    {
        map = _carrierDecks.BaseMap(map);
        if (TryComp<DHStarSystemMapComponent>(map, out var systemMap) && systemMap.System is { } system)
            return system.Id;

        if (TryComp<DHPlanetSurfaceMapComponent>(map, out var surface))
            return surface.System;

        if (TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere))
            return atmosphere.System;

        return null;
    }

    /// <summary>
    /// Объявление только своей стороне (живым бойцам и погибшим игрокам стороны). Станционное объявление не
    /// годится: его слышат все в 32 м от гридов станции — и штурмующие базу имперцы тоже.
    /// </summary>
    private void Announce(DHAssaultFaction faction, string message, SoundSpecifier? sound = null)
    {
        var text = Loc.TryGetString(message, out var localized) ? localized : message;
        AnnounceToFaction(faction, Loc.GetString(SenderOf(faction)), text, sound);
    }

    /// <summary>Сообщение только бойцам стороны (по радио, без утечки соседям): текст уже готовый, не ключ локали.</summary>
    public void AnnounceToFaction(DHAssaultFaction faction, string sender, string text, SoundSpecifier? sound = null,
        Color? color = null, bool onScreen = false)
    {
        var sessions = new HashSet<ICommonSession>();
        var fighters = EntityQueryEnumerator<DHAssaultFighterComponent, ActorComponent>();
        while (fighters.MoveNext(out _, out var fighter, out var actor))
        {
            if (fighter.Faction == faction)
                sessions.Add(actor.PlayerSession);
        }

        foreach (var rule in ActiveRules())
        {
            foreach (var (user, playerFaction) in rule.Comp.Players)
            {
                if (playerFaction == faction && _player.TryGetSessionById(user, out var session))
                    sessions.Add(session);
            }
        }

        AnnounceTo(sessions, sender, text, sound, color ?? FactionColor(faction), onScreen);
    }

    /// <summary>Объявление выбранным игрокам: в чат цветом, звук и (при onScreen) крупно наверху экрана.</summary>
    public void AnnounceTo(IEnumerable<ICommonSession> players, string sender, string text, SoundSpecifier? sound,
        Color announceColor, bool onScreen = false)
    {
        var sessions = new HashSet<ICommonSession>(players);
        if (sessions.Count == 0)
            return;

        var filter = Filter.Empty().AddPlayers(sessions);
        var wrapped = Loc.GetString("chat-manager-sender-announcement-wrap-message",
            ("sender", FormattedMessage.EscapeText(sender)), ("message", FormattedMessage.EscapeText(text)));
        _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, text, wrapped, EntityUid.Invalid, false, true,
            announceColor);
        _audio.PlayGlobal(sound ?? AnnounceSound, filter, true, AudioParams.Default.WithVolume(-2f));

        // Приказы с консоли наблюдения — ещё и крупно наверху экрана (решение автора 2026-11-05).
        if (onScreen)
            RaiseNetworkEvent(new Content.Shared._DarkestHour.Overwatch.DHScreenAnnouncementEvent(sender, text, announceColor), filter);
    }

    private static string SenderOf(DHAssaultFaction faction)
    {
        return faction == DHAssaultFaction.Republic ? "dh-assault-sender-republic" : "dh-assault-sender-empire";
    }

    private static Color FactionColor(DHAssaultFaction faction)
    {
        return faction switch
        {
            DHAssaultFaction.Republic => RepublicGreen,
            DHAssaultFaction.Expedition => Color.FromHex("#8fb35a"),
            _ => ImperialYellow,
        };
    }

    #endregion

    /// <summary>Цвет реплик над головой по стороне (решение автора 2026-11-11).</summary>
    private static Color SpeechColor(DHAssaultFaction faction)
    {
        return faction switch
        {
            DHAssaultFaction.Republic => Content.Shared._DarkestHour.Chat.DHSpeechColors.Republic,
            DHAssaultFaction.Empire => Content.Shared._DarkestHour.Chat.DHSpeechColors.Empire,
            _ => Content.Shared._DarkestHour.Chat.DHSpeechColors.Front,
        };
    }
}
