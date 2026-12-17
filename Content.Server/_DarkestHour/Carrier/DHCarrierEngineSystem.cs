using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Server.Power.Components;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Carrier;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Carrier;

/// <summary>
/// Манёвровые и маршевые двигатели авианосца: консоли, трастеры, питание и глушение через
/// <see cref="DHCarrierDamageSystem"/>. Орбиту двигает только <see cref="DHCarrierOrbitSystem"/>.
/// </summary>
public sealed partial class DHCarrierEngineSystem : EntitySystem
{
    [Dependency] private DHCarrierDamageSystem _carrierDamage = default!;
    [Dependency] private DHCarrierDecksSystem _decks = default!;
    [Dependency] private DHCarrierOrbitSystem _orbit = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>Скорость манёвра по долготе, °/с.</summary>
    private const float ManeuverDegPerSec = 6f;

    /// <summary>Длительность уклонения.</summary>
    private static readonly TimeSpan DodgeDuration = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Транзит: длительность и физическое движение гридов по длине пути в координатах системы.
    /// Скорость намеренно низкая (десинк); ближние hops ≥90 с, дальние до 30 мин.
    /// </summary>
    private const float TransitSpeedMetersPerSecond = 80f;

    private const float TransitMinSeconds = 90f;

    private const float TransitMaxSeconds = 1800f;

    /// <summary>Пределы маршевой ротации, °/с.</summary>
    private const float MaxCruiseRateDeg = DHCarrierOverflight.MaxCruiseRateDegPerSec;

    private static readonly TimeSpan UiInterval = TimeSpan.FromSeconds(0.5);
    private TimeSpan _nextUi;

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<DHCarrierManeuverConsoleComponent>(DHCarrierManeuverUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnManeuverOpened);
            subs.Event<DHCarrierManeuverAdjustMessage>(OnManeuverAdjust);
            subs.Event<DHCarrierManeuverDodgeMessage>(OnManeuverDodge);
        });

        Subs.BuiEvents<DHCarrierCruiseConsoleComponent>(DHCarrierCruiseUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnCruiseOpened);
            subs.Event<DHCarrierCruiseSetRateMessage>(OnCruiseSetRate);
            subs.Event<DHCarrierCruiseParkMessage>(OnCruisePark);
            subs.Event<DHCarrierCruiseTransitMessage>(OnCruiseTransit);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (_orbit.TryGetCampaign(out var campaignEnt))
            TickOrbitEngines(campaignEnt, now, frameTime);

        UpdateThrusterVisuals();

        if (now < _nextUi)
            return;

        _nextUi = now + UiInterval;
        RefreshOpenUis();
    }

    #region Тик манёвра / транзита

    private void TickOrbitEngines(Entity<DHPlanetCampaignStateComponent> campaignEnt, TimeSpan now, float dt)
    {
        var orbit = campaignEnt.Comp.Orbit;

        if (orbit.EvasionUntil is { } until && now >= until)
            orbit.EvasionUntil = null;

        if (orbit.ManeuverTargetAngle is { } target)
        {
            if (EngineSilenced(campaignEnt.Comp.CarrierHull, DHCarrierEngineClass.Maneuver))
            {
                AbortManeuver(campaignEnt);
            }
            else
            {
                var step = ManeuverDegPerSec * (MathF.PI / 180f) * MathF.Max(dt, 0f);
                var delta = DHCarrierOrbitMath.Delta(orbit.OrbitAngle, target);
                if (MathF.Abs(delta) <= step || step <= 0f)
                {
                    _orbit.SetOrbitAngle(campaignEnt, target, campaignEnt.Comp);
                    orbit.ManeuverTargetAngle = null;
                    orbit.ManeuverBusy = false;
                }
                else
                {
                    _orbit.SetOrbitAngle(campaignEnt, orbit.OrbitAngle + MathF.Sign(delta) * step, campaignEnt.Comp);
                    orbit.ManeuverBusy = true;
                }
            }
        }
        else if (orbit.ManeuverBusy)
        {
            orbit.ManeuverBusy = false;
        }

        if (orbit.CruiseUntil is { } cruiseUntil)
        {
            if (EngineSilenced(campaignEnt.Comp.CarrierHull, DHCarrierEngineClass.Cruise))
            {
                AbortCruise(campaignEnt);
            }
            else if (now >= cruiseUntil)
            {
                FinishTransit(campaignEnt);
            }
            else
            {
                orbit.CruiseBusy = true;
                MoveCarrierAlongTransit(campaignEnt, now, progress: null);
            }
        }
        else if (orbit.CruiseBusy && orbit.TransitPath.Count == 0)
        {
            orbit.CruiseBusy = false;
        }
    }

    /// <summary>
    /// Двигает корпус и все палубы вдоль <see cref="DHCarrierOrbitState.TransitPath"/> (координаты системы).
    /// Палубы — через <see cref="DHCarrierDecksSystem.SetGroupWorldPosition"/>, без разъезда стопки.
    /// </summary>
    private void MoveCarrierAlongTransit(Entity<DHPlanetCampaignStateComponent> campaignEnt, TimeSpan now,
        float? progress)
    {
        var orbit = campaignEnt.Comp.Orbit;
        if (orbit.TransitPath.Count < 2 || campaignEnt.Comp.CarrierHull is not { } hull || !Exists(hull))
            return;

        if (!TryGetSystemOrigin(campaignEnt.Comp, out var origin, out var systemMap))
            return;

        var hullMap = _decks.BaseMap(Transform(hull).MapUid);
        if (hullMap != systemMap)
            return;

        float t;
        if (progress is { } forced)
        {
            t = Math.Clamp(forced, 0f, 1f);
        }
        else if (orbit.CruiseUntil is { } until)
        {
            var duration = TransitDurationForPath(orbit.TransitPath);
            if (duration <= TimeSpan.Zero)
                return;

            var start = until - duration;
            t = Math.Clamp((float) ((now - start).TotalSeconds / duration.TotalSeconds), 0f, 1f);
        }
        else
        {
            return;
        }

        var local = PointAlongPath(orbit.TransitPath, t);
        _decks.SetGroupWorldPosition(hull, origin + local);
    }

    private bool TryGetSystemOrigin(DHPlanetCampaignStateComponent campaign, out Vector2 origin,
        out EntityUid systemMap)
    {
        origin = default;
        systemMap = default;
        if (_celestial.GetSystemMap(campaign.System) is not { } map ||
            !_celestial.TryGetSystem(map, out _, out origin))
        {
            return false;
        }

        systemMap = map;
        return true;
    }

    /// <summary>Точка на полилинии по нормированному прогрессу 0…1 (по длине сегментов).</summary>
    public static Vector2 PointAlongPath(IReadOnlyList<Vector2> path, float t)
    {
        if (path.Count == 0)
            return Vector2.Zero;
        if (path.Count == 1 || t <= 0f)
            return path[0];
        if (t >= 1f)
            return path[^1];

        var total = PathLength(path);
        if (total <= 1e-3f)
            return path[^1];

        var remain = total * t;
        for (var i = 1; i < path.Count; i++)
        {
            var a = path[i - 1];
            var b = path[i];
            var seg = (b - a).Length();
            if (seg <= 1e-6f)
                continue;

            if (remain <= seg)
                return a + (b - a) * (remain / seg);

            remain -= seg;
        }

        return path[^1];
    }

    private void AbortManeuver(Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        var orbit = campaignEnt.Comp.Orbit;
        orbit.ManeuverTargetAngle = null;
        orbit.ManeuverBusy = false;
    }

    private void AbortCruise(Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        _orbit.ClearTransitPath(campaignEnt, campaignEnt.Comp);
        campaignEnt.Comp.Orbit.CruiseUntil = null;
        campaignEnt.Comp.Orbit.CruiseBusy = false;
        campaignEnt.Comp.Orbit.EngageOrbitOnArrival = false;
        _orbit.SetAngularRate(campaignEnt, 0f, campaignEnt.Comp);
    }

    private void FinishTransit(Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        var orbit = campaignEnt.Comp.Orbit;
        // Сначала snap на конец пути (пока TransitPath ещё жив), потом сброс state.
        MoveCarrierAlongTransit(campaignEnt, _timing.CurTime, progress: 1f);

        orbit.CruiseUntil = null;
        orbit.CruiseBusy = false;
        _orbit.ClearTransitPath(campaignEnt, campaignEnt.Comp);
        _orbit.SetAngularRate(campaignEnt, 0f, campaignEnt.Comp);

        if (orbit.EngageOrbitOnArrival)
        {
            orbit.EngageOrbitOnArrival = false;
            EngageOrbit(campaignEnt);
            return;
        }

        orbit.OrbitEngaged = false;
        orbit.Mode = DHCarrierOrbitMode.ParkedExternal;
        orbit.OverSector = null;
    }

    /// <summary>Встать на орбиту выбранного тела: кольцо на карте + HighOrbit / SectorStation.</summary>
    private void EngageOrbit(Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        var orbit = campaignEnt.Comp.Orbit;
        orbit.OrbitEngaged = true;
        orbit.EngageOrbitOnArrival = false;
        orbit.Mode = DHCarrierOrbitMode.HighOrbit;
        _orbit.RefreshOverSector(campaignEnt.Comp);
    }

    #endregion

    #region Глушение / трастеры

    private static DHCarrierCompartmentKind KindOf(DHCarrierEngineClass engineClass) =>
        engineClass == DHCarrierEngineClass.Maneuver
            ? DHCarrierCompartmentKind.ManeuverEngines
            : DHCarrierCompartmentKind.CruiseEngines;

    /// <summary>
    /// Класс глушится, если в его машинном зале выбито оборудование, либо нет ни одного
    /// питаемого и целого трастера этого класса на корпусе/палубах.
    /// </summary>
    public bool EngineSilenced(EntityUid? hull, DHCarrierEngineClass engineClass)
    {
        if (hull == null || !Exists(hull.Value))
            return true;

        if (_carrierDamage.Damaged(hull, KindOf(engineClass)))
            return true;

        CountThrusters(hull.Value, engineClass, out var working, out var total);
        return total == 0 || working == 0;
    }

    private void CountThrusters(EntityUid hull, DHCarrierEngineClass engineClass, out int working, out int total)
    {
        working = 0;
        total = 0;
        var query = EntityQueryEnumerator<DHCarrierEngineThrusterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var thruster, out var xform))
        {
            if (thruster.Class != engineClass || xform.GridUid == null)
                continue;

            if (_decks.HullOf(xform.GridUid.Value) != hull)
                continue;

            total++;
            if (ThrusterOnline(uid))
                working++;
        }
    }

    private bool ThrusterOnline(EntityUid uid)
    {
        if (HasComp<DHCarrierDamagedComponent>(uid))
            return false;

        if (!Transform(uid).Anchored)
            return false;

        if (TryComp<ApcPowerReceiverComponent>(uid, out var power) && !power.Powered)
            return false;

        return true;
    }

    private bool ConsolePowered(EntityUid uid)
    {
        return !TryComp<ApcPowerReceiverComponent>(uid, out var power) || power.Powered;
    }

    private void UpdateThrusterVisuals()
    {
        if (!_orbit.TryGetCampaign(out var campaignEnt))
        {
            var idle = EntityQueryEnumerator<DHCarrierEngineThrusterComponent>();
            while (idle.MoveNext(out var uid, out _))
                _appearance.SetData(uid, DHCarrierEngineThrusterVisuals.Burning, false);
            return;
        }

        var orbit = campaignEnt.Comp.Orbit;
        var query = EntityQueryEnumerator<DHCarrierEngineThrusterComponent>();
        while (query.MoveNext(out var uid, out var thruster))
        {
            var burning = ThrusterOnline(uid) && thruster.Class switch
            {
                DHCarrierEngineClass.Maneuver => orbit.ManeuverBusy || orbit.EvasionUntil != null,
                DHCarrierEngineClass.Cruise => orbit.CruiseBusy || MathF.Abs(orbit.AngularRate) > 1e-6f,
                _ => false,
            };
            _appearance.SetData(uid, DHCarrierEngineThrusterVisuals.Burning, burning);
        }
    }

    #endregion

    #region Манёвр BUI

    private void OnManeuverOpened(Entity<DHCarrierManeuverConsoleComponent> ent, ref BoundUIOpenedEvent args) =>
        UpdateManeuverUi(ent);

    private void OnManeuverAdjust(Entity<DHCarrierManeuverConsoleComponent> ent, ref DHCarrierManeuverAdjustMessage args)
    {
        if (!TryBeginManeuver(ent, out var campaignEnt))
            return;

        var delta = Math.Clamp(args.DeltaDegrees, -90f, 90f);
        if (MathF.Abs(delta) < 0.5f)
            return;

        var orbit = campaignEnt.Comp.Orbit;
        var from = orbit.ManeuverTargetAngle ?? orbit.OrbitAngle;
        var target = DHCarrierOrbitMath.Normalize(from + DHCarrierOrbitMath.ToRadians(delta));
        orbit.ManeuverTargetAngle = target;
        orbit.ManeuverBusy = true;
        UpdateManeuverUi(ent);
    }

    private void OnManeuverDodge(Entity<DHCarrierManeuverConsoleComponent> ent, ref DHCarrierManeuverDodgeMessage args)
    {
        if (!TryBeginManeuver(ent, out var campaignEnt))
            return;

        var orbit = campaignEnt.Comp.Orbit;
        var now = _timing.CurTime;
        if (orbit.EvasionUntil is { } until && until > now)
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-dodge-active"), ent, args.Actor);
            return;
        }

        orbit.EvasionUntil = now + DodgeDuration;
        orbit.ManeuverBusy = true;
        // Лёгкий сдвиг долготы при уклонении.
        var nudge = DHCarrierOrbitMath.ToRadians(8f);
        orbit.ManeuverTargetAngle = DHCarrierOrbitMath.Normalize(orbit.OrbitAngle + nudge);
        UpdateManeuverUi(ent);
    }

    private bool TryBeginManeuver(EntityUid console, out Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        campaignEnt = default;
        if (!ConsolePowered(console))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-unpowered"), console);
            return false;
        }

        if (HasComp<DHCarrierDamagedComponent>(console))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-console-damaged"), console);
            return false;
        }

        if (!_orbit.TryGetCampaign(out campaignEnt))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-no-campaign"), console);
            return false;
        }

        var hull = campaignEnt.Comp.CarrierHull ?? _decks.HullOf(Transform(console).GridUid ?? console);
        if (EngineSilenced(hull, DHCarrierEngineClass.Maneuver))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-maneuver-silenced"), console);
            return false;
        }

        var orbit = campaignEnt.Comp.Orbit;
        if (orbit.ManeuverBusy && orbit.ManeuverTargetAngle != null)
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-maneuver-busy"), console);
            return false;
        }

        return true;
    }

    private void UpdateManeuverUi(EntityUid uid)
    {
        if (!_ui.IsUiOpen(uid, DHCarrierManeuverUiKey.Key))
            return;

        var powered = ConsolePowered(uid);
        var hull = _decks.HullOf(Transform(uid).GridUid ?? uid);
        CountThrusters(hull, DHCarrierEngineClass.Maneuver, out var working, out var total);
        var silenced = EngineSilenced(hull, DHCarrierEngineClass.Maneuver) || HasComp<DHCarrierDamagedComponent>(uid);

        float longitude = 0f;
        var mode = nameof(DHCarrierOrbitMode.HighOrbit);
        string? over = null;
        var busy = false;
        var evading = false;
        var evasionLeft = 0f;
        string status;
        string? overflightSector = null;
        string? overflightPath = null;
        string? overflightTiming = null;

        if (_orbit.TryGetCampaign(out var campaignEnt))
        {
            var orbit = campaignEnt.Comp.Orbit;
            longitude = DHCarrierOrbitMath.ToDegrees(orbit.OrbitAngle);
            mode = orbit.Mode.ToString();
            over = orbit.OverSector;
            busy = orbit.ManeuverBusy;
            if (orbit.EvasionUntil is { } until)
            {
                evasionLeft = (float) (until - _timing.CurTime).TotalSeconds;
                evading = evasionLeft > 0f;
                evasionLeft = MathF.Max(0f, evasionLeft);
            }

            overflightSector = DHCarrierOverflight.FormatSectorLabel(over, DHCarrierOverflight.LocalizeSectorId);
            overflightPath = DHCarrierOverflight.FormatPath(orbit.AngularRate, DHCarrierOverflight.LocalizeSectorId);
            overflightTiming = DHCarrierOverflight.FormatTiming(orbit.OrbitAngle, orbit.AngularRate);

            status = silenced
                ? Loc.GetString("dh-carrier-engine-status-silenced")
                : !powered
                    ? Loc.GetString("dh-carrier-engine-status-unpowered")
                    : busy
                        ? Loc.GetString("dh-carrier-engine-status-maneuver-busy")
                        : Loc.GetString("dh-carrier-engine-status-ready");
        }
        else
        {
            status = Loc.GetString("dh-carrier-engine-status-no-campaign");
        }

        _ui.SetUiState(uid, DHCarrierManeuverUiKey.Key,
            new DHCarrierManeuverState(longitude, mode, over, busy, silenced, powered, evading, evasionLeft, working,
                total, status, overflightSector, overflightPath, overflightTiming));
    }

    #endregion

    #region Марш BUI

    private void OnCruiseOpened(Entity<DHCarrierCruiseConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        ent.Comp.ViewedSystem = null;
        UpdateCruiseUi(ent);
    }

    private void OnCruiseSetRate(Entity<DHCarrierCruiseConsoleComponent> ent, ref DHCarrierCruiseSetRateMessage args)
    {
        if (!TryBeginCruise(ent, allowBusy: false, out var campaignEnt))
            return;

        var rate = Math.Clamp(args.DegreesPerSecond, -MaxCruiseRateDeg, MaxCruiseRateDeg);
        _orbit.SetAngularRate(campaignEnt, rate, campaignEnt.Comp);
        var orbit = campaignEnt.Comp.Orbit;
        // Угловая скорость имеет смысл только когда уже «на орбите».
        if (MathF.Abs(rate) > 0.01f && orbit.OrbitEngaged)
        {
            if (orbit.Mode is DHCarrierOrbitMode.ParkedExternal or DHCarrierOrbitMode.HighOrbit)
            {
                orbit.Mode = DHCarrierOrbitMode.SectorStation;
                _orbit.RefreshOverSector(campaignEnt.Comp);
            }
        }

        UpdateCruiseUi(ent);
    }

    private void OnCruisePark(Entity<DHCarrierCruiseConsoleComponent> ent, ref DHCarrierCruiseParkMessage args)
    {
        if (!TryBeginCruise(ent, allowBusy: false, out var campaignEnt))
            return;

        // «Park here» without a body: drop orbit engagement, stay where we are.
        if (args.BodyId == null)
        {
            AbortCruise(campaignEnt);
            campaignEnt.Comp.Orbit.OrbitEngaged = false;
            campaignEnt.Comp.Orbit.EngageOrbitOnArrival = false;
            campaignEnt.Comp.Orbit.Mode = DHCarrierOrbitMode.ParkedExternal;
            campaignEnt.Comp.Orbit.OverSector = null;
            UpdateCruiseUi(ent);
            return;
        }

        var systemId = ResolveHullSystem(campaignEnt.Comp) ?? campaignEnt.Comp.System;
        if (!TryResolveBody(campaignEnt.Comp, args.BodyId, out var body, systemId))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-unknown-body"), ent, args.Actor);
            return;
        }

        if (!_proto.TryIndex<DHStarSystemPrototype>(systemId, out var system))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-no-campaign"), ent, args.Actor);
            return;
        }

        campaignEnt.Comp.Body = body.Id;
        var from = ResolveHullLocal(campaignEnt.Comp, systemId, body, campaignEnt.Comp.Orbit);
        var insertionAngle = InsertionAngle(from, body);
        var to = DHCarrierOrbitMath.OrbitMarkerPosition(body.Position, body.Radius,
            campaignEnt.Comp.Orbit.DisplayOrbitAltitude, insertionAngle);
        var distance = (to - from).Length();

        // Уже у точки входа — сразу «встать на орбиту».
        if (distance <= DHCarrierTransitPath.NearInsertionMeters)
        {
            AbortCruise(campaignEnt);
            campaignEnt.Comp.Orbit.OrbitAngle = insertionAngle;
            if (campaignEnt.Comp.CarrierHull is { } hull && Exists(hull) &&
                TryGetSystemOrigin(campaignEnt.Comp, out var origin, out var systemMap) &&
                _decks.BaseMap(Transform(hull).MapUid) == systemMap)
            {
                _decks.SetGroupWorldPosition(hull, origin + to);
            }

            EngageOrbit(campaignEnt);
            UpdateCruiseUi(ent);
            return;
        }

        // Далеко — сначала дуга к точке входа, потом EngageOrbit в FinishTransit.
        StartTransit(campaignEnt, system, from, to, body.Id, engageOrbitOnArrival: true);
        campaignEnt.Comp.Orbit.OrbitAngle = insertionAngle;
        UpdateCruiseUi(ent);
    }

    private void OnCruiseTransit(Entity<DHCarrierCruiseConsoleComponent> ent, ref DHCarrierCruiseTransitMessage args)
    {
        if (!TryBeginCruise(ent, allowBusy: false, out var campaignEnt))
            return;

        var systemId = ResolveHullSystem(campaignEnt.Comp) ?? campaignEnt.Comp.System;
        if (!TryResolveBody(campaignEnt.Comp, args.BodyId, out var body, systemId))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-unknown-body"), ent, args.Actor);
            return;
        }

        if (!_proto.TryIndex<DHStarSystemPrototype>(systemId, out var system))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-no-campaign"), ent, args.Actor);
            return;
        }

        var orbit = campaignEnt.Comp.Orbit;
        var from = ResolveHullLocal(campaignEnt.Comp, systemId, body, orbit);
        var insertionAngle = InsertionAngle(from, body);
        var to = DHCarrierOrbitMath.OrbitMarkerPosition(body.Position, body.Radius, orbit.DisplayOrbitAltitude,
            insertionAngle);

        // Transit alone: relocate without engaging the orbit ring.
        StartTransit(campaignEnt, system, from, to, body.Id, engageOrbitOnArrival: false);
        orbit.OrbitAngle = insertionAngle;
        UpdateCruiseUi(ent);
    }

    private void StartTransit(Entity<DHPlanetCampaignStateComponent> campaignEnt, DHStarSystemPrototype system,
        Vector2 from, Vector2 to, string bodyId, bool engageOrbitOnArrival)
    {
        var orbit = campaignEnt.Comp.Orbit;
        var path = DHCarrierTransitPath.Build(from, to, system.Bodies);
        var duration = TransitDurationForPath(path);

        campaignEnt.Comp.Body = bodyId;
        orbit.OrbitEngaged = false;
        orbit.EngageOrbitOnArrival = engageOrbitOnArrival;
        _orbit.SetAngularRate(campaignEnt, 0f, campaignEnt.Comp);
        _orbit.SetTransitPath(campaignEnt, path, campaignEnt.Comp);
        orbit.CruiseBusy = true;
        orbit.CruiseUntil = _timing.CurTime + duration;
        MoveCarrierAlongTransit(campaignEnt, _timing.CurTime, progress: 0f);
    }

    private Vector2 ResolveHullLocal(DHPlanetCampaignStateComponent campaign, string systemId, DHCelestialBody targetBody,
        DHCarrierOrbitState orbit)
    {
        // Физический старт — с реальной позиции корпуса; иначе маркер текущей (или целевой) орбиты.
        if (campaign.CarrierHull is { } hull && Exists(hull) &&
            _celestial.GetSystemMap(systemId) is { } systemMap &&
            _celestial.TryGetSystem(systemMap, out _, out var origin) &&
            _decks.BaseMap(Transform(hull).MapUid) == systemMap)
        {
            return _xform.GetWorldPosition(hull) - origin;
        }

        if (_proto.TryIndex<DHStarSystemPrototype>(systemId, out var system))
        {
            var current = system.Bodies.Find(b => b.Id == campaign.Body) ?? targetBody;
            return DHCarrierOrbitMath.OrbitMarkerPosition(current.Position, current.Radius, orbit.DisplayOrbitAltitude,
                orbit.OrbitAngle);
        }

        return DHCarrierOrbitMath.OrbitMarkerPosition(targetBody.Position, targetBody.Radius, orbit.DisplayOrbitAltitude,
            orbit.OrbitAngle);
    }

    private static float InsertionAngle(Vector2 from, DHCelestialBody body)
    {
        var offset = from - body.Position;
        if (offset.LengthSquared() < 1f)
            return 0f;
        return MathF.Atan2(offset.Y, offset.X);
    }

    /// <summary>
    /// Длительность марша по длине пунктирного пути. <c>CruiseBusy</c> / пунктир держатся весь интервал до
    /// <see cref="FinishTransit"/>.
    /// </summary>
    public static TimeSpan TransitDurationForPath(IReadOnlyList<Vector2> path)
    {
        var distance = PathLength(path);
        var seconds = distance / TransitSpeedMetersPerSecond;
        seconds = Math.Clamp(seconds, TransitMinSeconds, TransitMaxSeconds);
        return TimeSpan.FromSeconds(seconds);
    }

    private static float PathLength(IReadOnlyList<Vector2> path)
    {
        var length = 0f;
        for (var i = 1; i < path.Count; i++)
            length += (path[i] - path[i - 1]).Length();
        return length;
    }

    private bool TryBeginCruise(EntityUid console, bool allowBusy, out Entity<DHPlanetCampaignStateComponent> campaignEnt)
    {
        campaignEnt = default;
        if (!ConsolePowered(console))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-unpowered"), console);
            return false;
        }

        if (HasComp<DHCarrierDamagedComponent>(console))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-console-damaged"), console);
            return false;
        }

        if (!_orbit.TryGetCampaign(out campaignEnt))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-no-campaign"), console);
            return false;
        }

        var hull = campaignEnt.Comp.CarrierHull ?? _decks.HullOf(Transform(console).GridUid ?? console);
        if (EngineSilenced(hull, DHCarrierEngineClass.Cruise))
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-cruise-silenced"), console);
            return false;
        }

        if (!allowBusy && campaignEnt.Comp.Orbit.CruiseBusy)
        {
            _popup.PopupEntity(Loc.GetString("dh-carrier-engine-cruise-busy"), console);
            return false;
        }

        return true;
    }

    private bool TryResolveBody(DHPlanetCampaignStateComponent campaign, string bodyId, out DHCelestialBody body,
        string? systemId = null)
    {
        body = default!;
        systemId ??= ResolveHullSystem(campaign) ?? campaign.System;
        if (!_proto.TryIndex<DHStarSystemPrototype>(systemId, out var system))
            return false;

        var found = system.Bodies.Find(b => b.Id == bodyId);
        if (found == null)
            return false;

        body = found;
        return true;
    }

    private void UpdateCruiseUi(EntityUid uid)
    {
        if (!_ui.IsUiOpen(uid, DHCarrierCruiseUiKey.Key))
            return;

        var powered = ConsolePowered(uid);
        var hull = _decks.HullOf(Transform(uid).GridUid ?? uid);
        CountThrusters(hull, DHCarrierEngineClass.Cruise, out var working, out var total);
        var silenced = EngineSilenced(hull, DHCarrierEngineClass.Cruise) || HasComp<DHCarrierDamagedComponent>(uid);

        float longitude = 0f;
        float rateDeg = 0f;
        var mode = nameof(DHCarrierOrbitMode.HighOrbit);
        string? over = null;
        var systemId = string.Empty;
        var bodyId = string.Empty;
        var busy = false;
        var bodies = new List<DHCarrierCruiseBodyEntry>();
        var grids = new List<DHRiftNavGrid>();
        var path = new List<Vector2>();
        string status;
        string? overflightSector = null;
        string? overflightPath = null;
        string? overflightTiming = null;
        DHRiftNavOrbitOverlay? orbitOverlay = null;

        if (_orbit.TryGetCampaign(out var campaignEnt))
        {
            var campaign = campaignEnt.Comp;
            var orbit = campaign.Orbit;
            longitude = DHCarrierOrbitMath.ToDegrees(orbit.OrbitAngle);
            rateDeg = orbit.AngularRate * (180f / MathF.PI);
            mode = orbit.Mode.ToString();
            over = orbit.OverSector;
            // Hull's current star system (prep = StartSystem), not campaign TargetSystem.
            systemId = ResolveHullSystem(campaign) ?? campaign.System;
            if (TryComp(uid, out DHCarrierCruiseConsoleComponent? cruise) && cruise.ViewedSystem is { } viewed)
                systemId = viewed;
            bodyId = campaign.Body;
            busy = orbit.CruiseBusy;
            path = systemId == campaign.System ? new List<Vector2>(orbit.TransitPath) : new List<Vector2>();

            overflightSector = DHCarrierOverflight.FormatSectorLabel(over, DHCarrierOverflight.LocalizeSectorId);
            overflightPath = DHCarrierOverflight.FormatPath(orbit.AngularRate, DHCarrierOverflight.LocalizeSectorId);
            overflightTiming = DHCarrierOverflight.FormatTiming(orbit.OrbitAngle, orbit.AngularRate);

            if (_proto.TryIndex<DHStarSystemPrototype>(systemId, out var system))
            {
                foreach (var body in system.Bodies)
                {
                    bodies.Add(new DHCarrierCruiseBodyEntry(body.Id, Loc.GetString(body.Name), body.Position,
                        body.Radius, body.Color));
                }

                if (_celestial.GetSystemMap(systemId) is { } map &&
                    _celestial.TryGetSystem(map, out _, out var origin))
                {
                    CollectGrids(map, origin, campaign.CarrierHull, grids);
                }

                orbitOverlay = _orbit.BuildNavOverlay(system, systemId);
            }

            status = silenced
                ? Loc.GetString("dh-carrier-engine-status-silenced")
                : !powered
                    ? Loc.GetString("dh-carrier-engine-status-unpowered")
                    : busy
                        ? Loc.GetString("dh-carrier-engine-status-cruise-busy")
                        : Loc.GetString("dh-carrier-engine-status-ready");
        }
        else
        {
            status = Loc.GetString("dh-carrier-engine-status-no-campaign");
        }

        _ui.SetUiState(uid, DHCarrierCruiseUiKey.Key,
            new DHCarrierCruiseState(longitude, rateDeg, mode, over, systemId, bodyId, busy, silenced, powered,
                working, total, bodies, grids, path, status, overflightSector, overflightPath, overflightTiming,
                orbitOverlay));
    }

    /// <summary>
    /// Star system of the carrier hull's current map (deck BaseMap → <see cref="DHStarSystemMapComponent"/>).
    /// </summary>
    private string? ResolveHullSystem(DHPlanetCampaignStateComponent campaign)
    {
        var hull = campaign.CarrierHull;
        if (hull is not { } h || !Exists(h))
            return null;

        var map = _decks.BaseMap(Transform(h).MapUid);
        if (map != null && TryComp<DHStarSystemMapComponent>(map, out var star) && star.System != null)
            return star.System.Value.Id;

        return null;
    }

    private void CollectGrids(EntityUid map, Vector2 origin, EntityUid? carrierHull, List<DHRiftNavGrid> grids)
    {
        var query = EntityQueryEnumerator<MapGridComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var meta))
        {
            if (xform.MapUid != map || grids.Count >= 64)
                continue;

            var hull = _decks.HullOf(uid);
            var self = carrierHull != null && hull == carrierHull;
            // На карте марша достаточно корпуса авианосца и прочих самостоятельных гридов.
            if (!self && hull != uid)
                continue;

            var world = _xform.GetWorldPosition(uid) - origin;
            var color = self ? Color.FromHex("#F0C040") : Color.FromHex("#8FA6C8");
            grids.Add(new DHRiftNavGrid(meta.EntityName, world, color, self));
        }
    }

    #endregion

    private void RefreshOpenUis()
    {
        var maneuver = EntityQueryEnumerator<DHCarrierManeuverConsoleComponent>();
        while (maneuver.MoveNext(out var uid, out _))
        {
            if (_ui.IsUiOpen(uid, DHCarrierManeuverUiKey.Key))
                UpdateManeuverUi(uid);
        }

        var cruise = EntityQueryEnumerator<DHCarrierCruiseConsoleComponent>();
        while (cruise.MoveNext(out var uid, out _))
        {
            if (_ui.IsUiOpen(uid, DHCarrierCruiseUiKey.Key))
                UpdateCruiseUi(uid);
        }
    }
}
