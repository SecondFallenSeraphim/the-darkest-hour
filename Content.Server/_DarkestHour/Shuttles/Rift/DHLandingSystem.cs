using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Parallax;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Shuttles.Rift;

/// <summary>Корабль сел на тело: куда вернуть его при взлёте.</summary>
[RegisterComponent]
public sealed partial class DHLandedComponent : Component
{
    [DataField]
    public string System = string.Empty;

    [DataField]
    public string Body = string.Empty;

    /// <summary>Точка орбиты в координатах системы, откуда корабль начал посадку.</summary>
    [DataField]
    public Vector2 OrbitPosition;
}

/// <summary>
/// Консоль посадки (орбита → атмосфера → поверхность и обратно; переходы — DHLandingSystem.Atmosphere), прыжки
/// с парашютом из кораблей в атмосфере и газозаборник (набор газа в верхних слоях газовых гигантов).
/// </summary>
public sealed partial class DHLandingSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private DHGroundSystem _ground = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private NodeContainerSystem _nodes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private DHRiftSystem _rift = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    /// <summary>Высота над поверхностью, на которую корабль выходит при взлёте без сохранённой орбиты, м.</summary>
    private const float AscentAltitude = 1500f;

    private const int MaxGrids = 32;

    private readonly Dictionary<(string System, string Body), EntityUid> _surfaces = new();
    /// <summary>Поверхности секторов ops-zone (Siege 3×3), ключ — id сектора.</summary>
    private readonly Dictionary<string, EntityUid> _sectorSurfaces = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<DHGasScoopComponent, AtmosDeviceUpdateEvent>(OnScoopUpdate);

        Subs.BuiEvents<DHLandingConsoleComponent>(DHLandingUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<DHLandingSelectBodyMessage>(OnSelectBody);
            subs.Event<DHLandingDescendMessage>(OnDescend);
            subs.Event<DHLandingAscendMessage>(OnAscend);
            subs.Event<DHLandingLandMessage>(OnLand);
        });

        InitializeAtmosphere();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _surfaces.Clear();
        _sectorSurfaces.Clear();
        _atmospheres.Clear();
        _sectorAtmospheres.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        UpdateAtmosphere(now);

        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;

        var query = EntityQueryEnumerator<DHLandingConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, DHLandingUiKey.Key))
                UpdateUi((uid, comp));
        }
    }

    #region Карты

    private EntityUid? SystemMap(string system)
    {
        return _celestial.GetSystemMap(system);
    }

    /// <summary>
    /// Готовая карта становится поверхностью тела (например, карта военной базы «Штурма»): посадка на это тело
    /// ведёт на неё, а не на новую карту.
    /// </summary>
    public void RegisterSurface(string system, string body, EntityUid map, string? sector = null)
    {
        var surface = EnsureComp<DHPlanetSurfaceMapComponent>(map);
        surface.System = system;
        surface.Body = body;
        surface.Sector = sector;
        Dirty(map, surface);

        // Legacy / default body surface: первая регистрация без сектора или явный «хаб».
        if (sector == null || !_surfaces.ContainsKey((system, body)))
            _surfaces[(system, body)] = map;

        if (sector != null)
            _sectorSurfaces[sector] = map;
    }

    /// <summary>Карта поверхности тела (если уже есть). При Siege — хаб / первая поверхность, не ячейка ops-zone.</summary>
    public EntityUid? GetSurface(string system, string body)
    {
        return _surfaces.TryGetValue((system, body), out var map) && !TerminatingOrDeleted(map) ? map : null;
    }

    /// <summary>Поверхность сектора ops-zone (3×3).</summary>
    public EntityUid? GetSurfaceForSector(string sector)
    {
        return _sectorSurfaces.TryGetValue(sector, out var map) && !TerminatingOrDeleted(map) ? map : null;
    }

    /// <summary>
    /// Поверхность «под» картой craft/sky: по <see cref="DHPlanetAtmosphereMapComponent.Sector"/> /
    /// <see cref="DHPlanetSurfaceMapComponent.Sector"/>, иначе legacy <see cref="GetSurface"/>.
    /// </summary>
    public EntityUid? GetSurfaceUnder(EntityUid? map)
    {
        if (map == null || TerminatingOrDeleted(map.Value))
            return null;

        if (TryComp<DHPlanetSurfaceMapComponent>(map, out var surface))
        {
            if (surface.Sector is { } sector && GetSurfaceForSector(sector) is { } sectorSurface)
                return sectorSurface;
            return map;
        }

        if (TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere))
        {
            if (atmosphere.Sector is { } sector && GetSurfaceForSector(sector) is { } sectorSurface)
                return sectorSurface;
            return GetSurface(atmosphere.System, atmosphere.Body);
        }

        return null;
    }

    /// <summary>Карта поверхности тела; создаётся при первой посадке.</summary>
    private EntityUid? GetOrCreateSurface(DHStarSystemPrototype system, DHCelestialBody body)
    {
        if (_surfaces.TryGetValue((system.ID, body.Id), out var existing) && !TerminatingOrDeleted(existing))
            return existing;

        if (body.Biome == null || !_proto.TryIndex(body.Biome.Value, out var biome))
            return null;

        var mapUid = _map.CreateMap(out _);
        _meta.SetEntityName(mapUid, Loc.GetString(body.Name));
        _biome.EnsurePlanet(mapUid, biome, mapLight: body.SurfaceLight);

        if (body.SurfaceGases.Count > 0)
        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            foreach (var (gas, amount) in body.SurfaceGases)
            {
                moles[(int) gas] = amount;
            }

            _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(moles, body.SurfaceTemperature));
        }
        else
        {
            _atmos.SetMapAtmosphere(mapUid, true, GasMixture.SpaceGas);
        }

        var surface = EnsureComp<DHPlanetSurfaceMapComponent>(mapUid);
        surface.System = system.ID;
        surface.Body = body.Id;
        Dirty(mapUid, surface);

        _surfaces[(system.ID, body.Id)] = mapUid;
        return mapUid;
    }

    private bool TryGetBody(string system, string body, out DHStarSystemPrototype proto, out DHCelestialBody found)
    {
        found = default!;
        proto = default!;
        if (!_proto.TryIndex<DHStarSystemPrototype>(system, out var indexed))
            return false;

        proto = indexed;

        var match = indexed.Bodies.Find(b => b.Id == body);
        if (match == null)
            return false;

        found = match;
        return true;
    }

    #endregion

    #region Интерфейс

    private void OnUiOpened(Entity<DHLandingConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    private void OnSelectBody(Entity<DHLandingConsoleComponent> ent, ref DHLandingSelectBodyMessage args)
    {
        ent.Comp.SelectedBody = args.Body;
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<DHLandingConsoleComponent> ent)
    {
        var shuttle = _rift.ShipOf(ent);
        var map = shuttle != null ? Transform(shuttle.Value).MapUid : null;
        var bodies = new List<DHLandingBodyEntry>();
        var grids = new List<DHRiftNavGrid>();
        string? surfaceName = null;
        string status;
        var canAct = false;

        string? atmosphereName = null;

        if (shuttle != null && TryComp<DHAtmosphereTransitComponent>(shuttle, out var transit))
        {
            status = Loc.GetString(transit.Status, ("seconds", Math.Max(0, (int) (transit.At - _timing.CurTime).TotalSeconds)));
        }
        else if (map != null && TryComp<DHPlanetSurfaceMapComponent>(map, out var surface))
        {
            surfaceName = TryGetBody(surface.System, surface.Body, out _, out var body)
                ? Loc.GetString(body.Name)
                : MetaData(map.Value).EntityName;

            CollectGrids(map.Value, shuttle, grids);
            canAct = CanFly(shuttle, out status);
            if (canAct)
                status = Loc.GetString("dh-landing-ready-take-off");
        }
        else if (map != null && shuttle != null && TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere))
        {
            atmosphereName = TryGetBody(atmosphere.System, atmosphere.Body, out _, out var body)
                ? Loc.GetString(body.Name)
                : MetaData(map.Value).EntityName;

            // Поверхность под кораблём и сам корабль (координаты слоя атмосферы — те же, что на поверхности).
            if (GetSurface(atmosphere.System, atmosphere.Body) is { } surfaceMap)
                CollectGrids(surfaceMap, null, grids);

            TryComp<IFFComponent>(shuttle, out var iff);
            grids.Add(new DHRiftNavGrid(_shuttle.GetIFFLabel(shuttle.Value, true, iff) ?? string.Empty,
                _transform.GetWorldPosition(shuttle.Value), _shuttle.GetIFFColor(shuttle.Value, true, iff), true));

            canAct = CanFly(shuttle, out status);
            if (canAct)
                status = Loc.GetString("dh-landing-ready-hover");
        }
        else if (_celestial.TryGetSystem(map, out var system, out var origin) && shuttle != null)
        {
            var position = _transform.GetWorldPosition(shuttle.Value) - origin;
            foreach (var body in system.Bodies)
            {
                if (!body.Landable || body.Biome == null)
                    continue;

                var altitude = Vector2.Distance(position, body.Position) - body.Radius;
                bodies.Add(new DHLandingBodyEntry(body.Id, Loc.GetString(body.Name), altitude,
                    altitude <= ent.Comp.LandingRange));
            }

            bodies.Sort((a, b) => a.Altitude.CompareTo(b.Altitude));

            if (ent.Comp.SelectedBody == null || bodies.Find(b => b.Id == ent.Comp.SelectedBody) == null)
                ent.Comp.SelectedBody = bodies.Count > 0 ? bodies[0].Id : null;

            var selected = bodies.Find(b => b.Id == ent.Comp.SelectedBody);
            if (selected != null &&
                _surfaces.TryGetValue((system.ID, selected.Id), out var surfaceMap) &&
                !TerminatingOrDeleted(surfaceMap))
            {
                CollectGrids(surfaceMap, shuttle, grids);
            }

            if (selected == null)
            {
                status = Loc.GetString("dh-landing-no-bodies");
            }
            else if (!selected.InRange)
            {
                status = Loc.GetString("dh-landing-out-of-range",
                    ("body", selected.Name), ("range", DHCelestial.FormatDistance(ent.Comp.LandingRange)));
            }
            else
            {
                canAct = CanFly(shuttle, out status);
                if (canAct)
                    status = Loc.GetString("dh-landing-ready-descend", ("body", selected.Name));
            }
        }
        else
        {
            status = shuttle == null ? Loc.GetString("dh-rift-nav-no-shuttle") : Loc.GetString("dh-landing-no-bodies");
        }

        _ui.SetUiState(ent.Owner, DHLandingUiKey.Key, new DHLandingState(surfaceName, atmosphereName, bodies,
            ent.Comp.SelectedBody, grids, ent.Comp.ZoneSize, ent.Comp.LandingRange, status, canAct));
    }

    private void CollectGrids(EntityUid map, EntityUid? self, List<DHRiftNavGrid> grids)
    {
        var query = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            // Сама карта поверхности — тоже грид.
            if (uid == map || xform.MapUid != map || grids.Count >= MaxGrids)
                continue;

            var isSelf = uid == self;
            TryComp<IFFComponent>(uid, out var iff);
            var label = _shuttle.GetIFFLabel(uid, isSelf, iff);
            if (label == null && !isSelf)
                continue;

            grids.Add(new DHRiftNavGrid(label ?? string.Empty, _transform.GetWorldPosition(xform),
                _shuttle.GetIFFColor(uid, isSelf, iff), isSelf));
        }
    }

    private bool CanFly(EntityUid? shuttle, out string status)
    {
        if (shuttle == null || !TryComp<ShuttleComponent>(shuttle, out var comp) || !comp.Enabled)
        {
            status = Loc.GetString("dh-rift-nav-no-shuttle");
            return false;
        }

        if (HasComp<DHAtmosphereTransitComponent>(shuttle))
        {
            status = Loc.GetString("dh-landing-in-transit");
            return false;
        }

        if (!_shuttle.CanFTL(shuttle.Value, out var reason))
        {
            status = reason;
            return false;
        }

        status = string.Empty;
        return true;
    }

    #endregion

    #region Посадка и взлёт

    private void OnDescend(Entity<DHLandingConsoleComponent> ent, ref DHLandingDescendMessage args)
    {
        var shuttle = _rift.ShipOf(ent);
        if (!CanFly(shuttle, out var status))
        {
            _popup.PopupEntity(status, ent, PopupType.MediumCaution);
            return;
        }

        var map = Transform(shuttle!.Value).MapUid;
        if (!_celestial.TryGetSystem(map, out var system, out var origin))
            return;

        var bodyId = args.Body; // ref-параметр нельзя захватывать в лямбде
        var body = system.Bodies.Find(b => b.Id == bodyId);
        if (body == null || !body.Landable ||
            !float.IsFinite(args.Position.X) || !float.IsFinite(args.Position.Y) ||
            MathF.Abs(args.Position.X) > ent.Comp.ZoneSize || MathF.Abs(args.Position.Y) > ent.Comp.ZoneSize)
        {
            return;
        }

        var position = _transform.GetWorldPosition(shuttle.Value) - origin;
        if (Vector2.Distance(position, body.Position) - body.Radius > ent.Comp.LandingRange)
        {
            _popup.PopupEntity(Loc.GetString("dh-landing-out-of-range",
                ("body", Loc.GetString(body.Name)), ("range", DHCelestial.FormatDistance(ent.Comp.LandingRange))),
                ent, PopupType.MediumCaution);
            return;
        }

        // Поверхность создаётся заранее: из атмосферы видно, что внизу, и на неё прыгают с парашютом.
        if (GetOrCreateSurface(system, body) == null || GetOrCreateAtmosphere(system, body) is not { } atmosphereMap)
            return;

        var coordinates = new EntityCoordinates(atmosphereMap, args.Position);
        if (!_rift.ExitFree(shuttle.Value, coordinates))
        {
            _popup.PopupEntity(Loc.GetString("dh-rift-nav-exit-blocked"), ent, PopupType.MediumCaution);
            return;
        }

        var landed = EnsureComp<DHLandedComponent>(shuttle.Value);
        landed.System = system.ID;
        landed.Body = body.Id;
        landed.OrbitPosition = position;

        StartTransit(shuttle.Value, coordinates, DescentTime, "dh-landing-transit-descent");
        _popup.PopupEntity(Loc.GetString("dh-landing-descending", ("body", Loc.GetString(body.Name))), ent, PopupType.Medium);
        UpdateUi(ent);
    }

    private void OnAscend(Entity<DHLandingConsoleComponent> ent, ref DHLandingAscendMessage args)
    {
        var shuttle = _rift.ShipOf(ent);
        if (!CanFly(shuttle, out var status))
        {
            _popup.PopupEntity(status, ent, PopupType.MediumCaution);
            return;
        }

        var map = Transform(shuttle!.Value).MapUid;

        // С поверхности — взлёт в атмосферу над тем же местом.
        if (TryComp<DHPlanetSurfaceMapComponent>(map, out var surface))
        {
            if (!TryGetBody(surface.System, surface.Body, out var surfaceSystem, out var surfaceBody) ||
                GetOrCreateAtmosphere(surfaceSystem, surfaceBody) is not { } atmosphereMap)
            {
                return;
            }

            var above = new EntityCoordinates(atmosphereMap, ShuttleCenter(shuttle.Value));
            if (!_rift.ExitFree(shuttle.Value, above))
            {
                _popup.PopupEntity(Loc.GetString("dh-rift-nav-exit-blocked"), ent, PopupType.MediumCaution);
                return;
            }

            StartTransit(shuttle.Value, above, TakeOffTime, "dh-landing-transit-take-off");
            _popup.PopupEntity(Loc.GetString("dh-landing-taking-off"), ent, PopupType.Medium);
            UpdateUi(ent);
            return;
        }

        // Из атмосферы — на орбиту.
        if (!TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere) ||
            !TryGetBody(atmosphere.System, atmosphere.Body, out var system, out var body) ||
            SystemMap(system.ID) is not { } systemMap ||
            !_celestial.TryGetSystem(systemMap, out _, out var origin))
        {
            return;
        }

        // Назад на ту же орбиту; без неё — над телом со стороны начала отсчёта системы.
        Vector2 orbit;
        if (TryComp<DHLandedComponent>(shuttle, out var landed) && landed.System == system.ID && landed.Body == body.Id)
        {
            orbit = landed.OrbitPosition;
        }
        else
        {
            var dir = body.Position.LengthSquared() > 1f ? -Vector2.Normalize(body.Position) : Vector2.UnitY;
            orbit = body.Position + dir * (body.Radius + AscentAltitude);
        }

        var coordinates = new EntityCoordinates(systemMap, origin + orbit);
        if (!_rift.ExitFree(shuttle.Value, coordinates))
        {
            _popup.PopupEntity(Loc.GetString("dh-rift-nav-exit-blocked"), ent, PopupType.MediumCaution);
            return;
        }

        RemComp<DHLandedComponent>(shuttle.Value);
        StartTransit(shuttle.Value, coordinates, ClimbTime, "dh-landing-transit-climb");
        _popup.PopupEntity(Loc.GetString("dh-landing-ascending"), ent, PopupType.Medium);
        UpdateUi(ent);
    }

    /// <summary>Из атмосферы — посадка на поверхность под кораблём.</summary>
    private void OnLand(Entity<DHLandingConsoleComponent> ent, ref DHLandingLandMessage args)
    {
        var shuttle = _rift.ShipOf(ent);
        if (!CanFly(shuttle, out var status))
        {
            _popup.PopupEntity(status, ent, PopupType.MediumCaution);
            return;
        }

        // «Штурм»: авианосец не садится — на поверхность ходят челноки (решение автора 2026-10-25).
        if (HasComp<DHNoSurfaceLandingComponent>(shuttle))
        {
            _popup.PopupEntity(Loc.GetString("dh-landing-no-surface-landing"), ent, PopupType.MediumCaution);
            return;
        }

        if (!TryComp<DHPlanetAtmosphereMapComponent>(Transform(shuttle!.Value).MapUid, out var atmosphere) ||
            !TryGetBody(atmosphere.System, atmosphere.Body, out var system, out var body) ||
            GetOrCreateSurface(system, body) is not { } surfaceMap)
        {
            return;
        }

        var below = new EntityCoordinates(surfaceMap, ShuttleCenter(shuttle.Value));
        // Нарисованная вручную поверхность конечна: за её краем садиться некуда.
        if (!_ground.HasSurfaceAt(surfaceMap, below.Position))
        {
            _popup.PopupEntity(Loc.GetString("dh-landing-site-off-map"), ent, PopupType.MediumCaution);
            return;
        }

        if (!_rift.ExitFree(shuttle.Value, below))
        {
            _popup.PopupEntity(Loc.GetString("dh-landing-site-blocked"), ent, PopupType.MediumCaution);
            return;
        }

        StartTransit(shuttle.Value, below, LandTime, "dh-landing-transit-land");
        _popup.PopupEntity(Loc.GetString("dh-landing-landing", ("body", Loc.GetString(body.Name))), ent, PopupType.Medium);
        UpdateUi(ent);
    }

    #endregion

    #region Газозаборник

    private void OnScoopUpdate(Entity<DHGasScoopComponent> ent, ref AtmosDeviceUpdateEvent args)
    {
        var working = false;
        ent.Comp.LastMolesPerSecond = 0f;

        var xform = Transform(ent);
        if (xform.Anchored &&
            xform.GridUid is { } grid &&
            (!TryComp<ApcPowerReceiverComponent>(ent, out var power) || power.Powered) &&
            _celestial.TryGetSystem(xform.MapUid, out var system, out var origin) &&
            _nodes.TryGetNode(ent.Owner, ent.Comp.OutletNode, out PipeNode? outlet) &&
            outlet.Air.Pressure < ent.Comp.MaxOutputPressure)
        {
            var position = _transform.GetWorldPosition(grid) - origin;
            foreach (var body in system.Bodies)
            {
                if (body.LayerGases.Count == 0)
                    continue;

                var distance = Vector2.Distance(position, body.Position);
                if (!DHCelestial.InGasLayer(body, distance))
                    continue;

                var depth = Math.Clamp((body.Radius - distance) / body.EnterableDepth, 0f, 1f);
                var amount = ent.Comp.MolesPerSecond * (0.25f + 0.75f * depth) * args.dt;

                var total = 0f;
                foreach (var fraction in body.LayerGases.Values)
                {
                    total += fraction;
                }

                if (total <= 0f)
                    break;

                var mix = new GasMixture(outlet.Air.Volume) { Temperature = body.LayerTemperature };
                foreach (var (gas, fraction) in body.LayerGases)
                {
                    mix.AdjustMoles(gas, amount * fraction / total);
                }

                _atmos.Merge(outlet.Air, mix);
                ent.Comp.LastMolesPerSecond = amount / MathF.Max(args.dt, 0.001f);
                working = true;
                break;
            }
        }

        _appearance.SetData(ent, DHGasScoopVisuals.Working, working);
    }

    #endregion
}

/// <summary>Корабль не садится на поверхность (только спуск в атмосферу), например авианосец «Штурма».</summary>
[RegisterComponent]
public sealed partial class DHNoSurfaceLandingComponent : Component
{
}
