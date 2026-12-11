using System.Linq;
using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Carrier;
using Content.Server._DarkestHour.Levels;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Aviation;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Levels;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.HeavyGuns;

/// <summary>
/// Космические турели авианосца (Siege S3): интерьер, лестница, FCC/TCC, расход 2/3 снарядов за залп,
/// гибридное наведение (авто / ручное).
/// </summary>
public sealed partial class DHSpaceTurretSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private Content.Server._DarkestHour.Aviation.DHAircraftSystem _aircraft = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private DHHeavyGunSystem _heavyGuns = default!;
    [Dependency] private DHLandingSystem _landing = default!;
    [Dependency] private DHZLadderSystem _ladders = default!;
    [Dependency] private DHZTransitSystem _zTransit = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private Robust.Shared.EntitySerialization.Systems.MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private Robust.Shared.Physics.Systems.SharedPhysicsSystem _physics = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan UiInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan AccessLinkInterval = TimeSpan.FromSeconds(1);
    private const float AccessLadderRange = 2.25f;
    private TimeSpan _nextUi;
    private TimeSpan _nextAccessLink;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHSpaceTurretComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DHSpaceTurretComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<DHSpaceTurretComponent, InteractHandEvent>(OnTurretInteract);
        SubscribeLocalEvent<DHSpaceTurretComponent, DHSpaceTurretEnterDoAfterEvent>(OnEnterDoAfter);
        SubscribeLocalEvent<DHSpaceTurretComponent, ExaminedEvent>(OnTurretExamined);

        SubscribeLocalEvent<DHSpaceTurretHatchComponent, InteractHandEvent>(OnHatchInteract);
        SubscribeLocalEvent<DHSpaceTurretHatchComponent, ExaminedEvent>(OnHatchExamined);
        SubscribeLocalEvent<DHSpaceTurretLadderComponent, DHZLadderDoAfterEvent>(OnTurretLadderDoAfter,
            before: [typeof(DHZLadderSystem)]);

        SubscribeLocalEvent<DHSpaceTurretAmmoCrateComponent, ComponentInit>(OnAmmoInit);
        SubscribeLocalEvent<DHSpaceTurretAmmoCrateComponent, InteractUsingEvent>(OnAmmoInteractUsing);
        SubscribeLocalEvent<DHSpaceTurretAmmoCrateComponent, DHSpaceTurretAmmoLoadDoAfterEvent>(OnAmmoLoaded);
        SubscribeLocalEvent<DHSpaceTurretAmmoCrateComponent, ExaminedEvent>(OnAmmoExamined);

        Subs.BuiEvents<DHSpaceTurretFccComponent>(DHSpaceTurretFccUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnFccOpened);
            subs.Event<DHSpaceTurretFccSelectBodyMessage>(OnFccSelectBody);
            subs.Event<DHSpaceTurretFccSelectTargetMessage>(OnFccSelectTarget);
            subs.Event<DHSpaceTurretFccSetDomainMessage>(OnFccSetDomain);
            subs.Event<DHSpaceTurretFccSetSolutionMessage>(OnFccSetSolution);
            subs.Event<DHSpaceTurretFccSetModeMessage>(OnFccSetMode);
            subs.Event<DHSpaceTurretFccSetCoordsMessage>(OnFccSetCoords);
            subs.Event<DHSpaceTurretFccFireMessage>(OnFccFire);
        });

        Subs.BuiEvents<DHSpaceTurretTccComponent>(DHSpaceTurretTccUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnTccOpened);
            subs.Event<DHSpaceTurretTccSetAnglesMessage>(OnTccSetAngles);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var turrets = EntityQueryEnumerator<DHSpaceTurretComponent>();
        while (turrets.MoveNext(out var uid, out var comp))
        {
            Slew((uid, comp), frameTime);
        }

        if (now >= _nextAccessLink)
        {
            _nextAccessLink = now + AccessLinkInterval;
            var access = EntityQueryEnumerator<DHSpaceTurretComponent>();
            while (access.MoveNext(out var uid, out var comp))
            {
                if (comp.HullLadder == null || comp.ExteriorLadder == null ||
                    TerminatingOrDeleted(comp.HullLadder.Value) ||
                    TerminatingOrDeleted(comp.ExteriorLadder.Value))
                {
                    LinkAccess((uid, comp));
                }
            }
        }

        if (now < _nextUi)
            return;

        _nextUi = now + UiInterval;

        var fccs = EntityQueryEnumerator<DHSpaceTurretFccComponent>();
        while (fccs.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, DHSpaceTurretFccUiKey.Key))
                UpdateFccUi((uid, comp));
        }

        var tccs = EntityQueryEnumerator<DHSpaceTurretTccComponent>();
        while (tccs.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, DHSpaceTurretTccUiKey.Key))
                UpdateTccUi((uid, comp));
        }
    }

    #region Появление / интерьер

    private void OnMapInit(Entity<DHSpaceTurretComponent> ent, ref MapInitEvent args)
    {
        CreateInterior(ent);
        LinkAccess(ent);
    }

    private void CreateInterior(Entity<DHSpaceTurretComponent> ent)
    {
        if (!_proto.TryIndex(ent.Comp.Interior, out var layout))
        {
            Log.Error($"{ToPrettyString(ent)}: unknown space turret interior {ent.Comp.Interior}");
            return;
        }

        var mapUid = _map.CreateMap(out var mapId);

        var gravity = EnsureComp<GravityComponent>(mapUid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(mapUid, gravity);

        // Vacuum outside; sealed grid holds breathable air (same pattern as Midway decks).
        _atmos.SetMapAtmosphere(mapUid, true, GasMixture.SpaceGas);

        var light = EnsureComp<MapLightComponent>(mapUid);
        light.AmbientLightColor = layout.Light;
        Dirty(mapUid, light);

        Entity<MapGridComponent> grid;
        if (layout.Map is { } path)
        {
            if (!_loader.TryLoadGrid(mapId, path, out var loaded))
            {
                Log.Error($"{ToPrettyString(ent)}: failed to load space turret interior {path}");
                return;
            }

            grid = loaded.Value;
        }
        else
        {
            grid = _map.CreateGridEntity(mapId);
            BuildBox(grid, layout);
        }

        // Spawn airtight hatches / wallmounts BEFORE filling air — RebuildGridAtmosphere
        // samples anchored Airtight on each tile; early rebuild left viewport holes as vents.
        foreach (var entry in layout.Entities)
        {
            if (!_proto.HasIndex(entry.Proto))
            {
                Log.Error($"Space turret interior {layout.ID}: unknown prototype {entry.Proto}, skipped");
                continue;
            }

            var position = entry.At ?? new Vector2(entry.Pos.X + 0.5f, entry.Pos.Y + 0.5f);
            var uid = Spawn(entry.Proto, new EntityCoordinates(grid.Owner, position));
            if (entry.Rot != 0f)
                _transform.SetLocalRotation(uid, Angle.FromDegrees(entry.Rot));
        }

        SealPerimeter(grid, layout);

        var gridAtmos = EnsureComp<GridAtmosphereComponent>(grid.Owner);
        EnsureComp<GasTileOverlayComponent>(grid.Owner);
        _atmos.RebuildGridAtmosphere((grid.Owner, gridAtmos, grid.Comp));

        var children = Transform(grid.Owner).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (TryComp<DHSpaceTurretHatchComponent>(uid, out var hatch))
            {
                hatch.Turret = ent;
                // Legacy YAML `exit: true/false` → Destination, if still present.
                if (hatch.Exit is { } legacyExit)
                {
                    hatch.Destination = legacyExit
                        ? DHSpaceTurretHatchDestination.Exterior
                        : DHSpaceTurretHatchDestination.Enter;
                    hatch.Exit = null;
                }

                Dirty(uid, hatch);
            }

            if (TryComp<DHSpaceTurretAmmoCrateComponent>(uid, out var crate))
            {
                crate.Turret = ent;
                Dirty(uid, crate);
                ent.Comp.AmmoCrate = uid;
            }

            if (TryComp<DHSpaceTurretFccComponent>(uid, out var fcc))
            {
                fcc.Turret = ent;
                Dirty(uid, fcc);
                ent.Comp.Fcc = uid;
            }

            if (TryComp<DHSpaceTurretTccComponent>(uid, out var tcc))
            {
                tcc.Turret = ent;
                Dirty(uid, tcc);
                ent.Comp.Tcc = uid;
            }

            // Смотровые щели: взгляд на наружную башню (reuse periscope eye target).
            if (TryComp<DHVehiclePeriscopeComponent>(uid, out var scope))
            {
                scope.Vehicle = ent;
                Dirty(uid, scope);
            }
        }

        // Чтобы periскоп, если не проставлен на сущности, нашёл башню через грид.
        var vehicleInterior = EnsureComp<DHVehicleInteriorComponent>(grid.Owner);
        vehicleInterior.Vehicle = ent;

        var interior = EnsureComp<DHSpaceTurretInteriorComponent>(grid.Owner);
        interior.Turret = ent;

        ent.Comp.InteriorMap = mapUid;
        ent.Comp.InteriorGrid = grid.Owner;
        ent.Comp.InteriorEntry = layout.EntryPoint ?? new Vector2(layout.Entry.X + 0.5f, layout.Entry.Y + 0.5f);
    }

    private void BuildBox(Entity<MapGridComponent> grid, DHVehicleInteriorPrototype layout)
    {
        // Floor only on the cabin footprint. Perimeter wall tiles still get floor under the
        // wall entity (SS14 standard); no floor is placed outside Size.
        var floor = new Tile(((ContentTileDefinition) _tileDef[layout.Floor]).TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < layout.Size.X; x++)
        {
            for (var y = 0; y < layout.Size.Y; y++)
                tiles.Add((new Vector2i(x, y), floor));
        }

        _map.SetTiles(grid.Owner, grid.Comp, tiles);

        // Wall-replacing entities (hatches without onWall) skip the plastitanium wall.
        // Wallmounts (onWall) keep the airtight wall underneath.
        var occupied = new HashSet<Vector2i>();
        foreach (var entry in layout.Entities)
        {
            if (!entry.OnWall)
                occupied.Add(entry.Pos);
        }

        for (var x = 0; x < layout.Size.X; x++)
        {
            for (var y = 0; y < layout.Size.Y; y++)
            {
                if ((x == 0 || y == 0 || x == layout.Size.X - 1 || y == layout.Size.Y - 1) &&
                    !occupied.Contains(new Vector2i(x, y)))
                {
                    Spawn(layout.Wall, new EntityCoordinates(grid.Owner, x + 0.5f, y + 0.5f));
                }
            }
        }
    }

    /// <summary>
    /// Any perimeter tile without an airtight entity gets a wall. Catches layout mistakes
    /// (e.g. non-airtight viewport replacing a wall) so the cabin cannot vent to map space.
    /// </summary>
    private void SealPerimeter(Entity<MapGridComponent> grid, DHVehicleInteriorPrototype layout)
    {
        if (layout.Size.X <= 0 || layout.Size.Y <= 0)
            return;

        for (var x = 0; x < layout.Size.X; x++)
        {
            for (var y = 0; y < layout.Size.Y; y++)
            {
                if (x != 0 && y != 0 && x != layout.Size.X - 1 && y != layout.Size.Y - 1)
                    continue;

                var indices = new Vector2i(x, y);
                var sealedTile = false;
                foreach (var uid in _map.GetAnchoredEntities(grid.Owner, grid.Comp, indices))
                {
                    if (HasComp<AirtightComponent>(uid))
                    {
                        sealedTile = true;
                        break;
                    }
                }

                if (sealedTile)
                    continue;

                Log.Warning(
                    $"Space turret interior {layout.ID}: perimeter {indices} lacked Airtight; spawning {layout.Wall}");
                Spawn(layout.Wall, new EntityCoordinates(grid.Owner, x + 0.5f, y + 0.5f));
            }
        }
    }

    private void OnShutdown(Entity<DHSpaceTurretComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.InteriorMap is { } map && !TerminatingOrDeleted(map))
            QueueDel(map);

        ent.Comp.InteriorMap = null;
        ent.Comp.InteriorGrid = null;
    }

    #endregion

    #region Вход / выход

    /// <summary>
    /// Привязывает лестницы у башни: подъём/спуск по ним ведёт в интерьер;
    /// люки интерьера выводят к корпусной или крышевой лестнице.
    /// </summary>
    private void LinkAccess(Entity<DHSpaceTurretComponent> ent)
    {
        var exterior = FindNearestLadder(ent) ?? ent.Comp.ExteriorLadder;
        if (exterior is not { } roof || TerminatingOrDeleted(roof))
            return;

        BindLadder(roof, ent);
        ent.Comp.ExteriorLadder = roof;

        if (_ladders.Neighbour(roof, -1) is { } hull && !TerminatingOrDeleted(hull))
        {
            BindLadder(hull, ent);
            ent.Comp.HullLadder = hull;
        }
        else if (ent.Comp.HullLadder is { } existingHull && !TerminatingOrDeleted(existingHull))
        {
            BindLadder(existingHull, ent);
        }
    }

    private void BindLadder(EntityUid ladder, EntityUid turret)
    {
        var access = EnsureComp<DHSpaceTurretLadderComponent>(ladder);
        access.Turret = turret;
        Dirty(ladder, access);
    }

    private EntityUid? FindNearestLadder(Entity<DHSpaceTurretComponent> ent)
    {
        var xform = Transform(ent);
        var rotation = _transform.GetWorldRotation(xform);
        var exitWorld = _transform.GetWorldPosition(xform) + rotation.RotateVec(ent.Comp.ExitOffset);
        if (xform.MapUid == null)
            return null;

        var mapId = _transform.GetMapId(ent.Owner);
        EntityUid? best = null;
        var bestDist = float.MaxValue;
        foreach (var origin in new[] { exitWorld, _transform.GetWorldPosition(xform) })
        {
            foreach (var ladder in _lookup.GetEntitiesInRange<DHZLadderComponent>(
                         new MapCoordinates(origin, mapId), AccessLadderRange,
                         LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate))
            {
                var dist = ( _transform.GetWorldPosition(ladder.Owner) - exitWorld).LengthSquared();
                if (dist >= bestDist)
                    continue;
                bestDist = dist;
                best = ladder.Owner;
            }
        }

        return best;
    }

    private void OnTurretInteract(Entity<DHSpaceTurretComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.InteriorGrid == null)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-space-turret-entering", ("turret", ent.Owner)), ent, args.User);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.EnterTime,
            new DHSpaceTurretEnterDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = 2.5f,
        });
    }

    private void OnEnterDoAfter(Entity<DHSpaceTurretComponent> ent, ref DHSpaceTurretEnterDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.InteriorGrid is not { } grid)
            return;

        args.Handled = true;
        MoveWithPulled(args.User, new EntityCoordinates(grid, ent.Comp.InteriorEntry));
    }

    private void OnTurretLadderDoAfter(Entity<DHSpaceTurretLadderComponent> ent, ref DHZLadderDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (ent.Comp.Turret is not { } turret ||
            !TryComp<DHSpaceTurretComponent>(turret, out var turComp) ||
            turComp.InteriorGrid is not { } grid)
        {
            return;
        }

        args.Handled = true;

        if (TryComp<DHZViewerComponent>(args.User, out var viewer))
            _zTransit.StopViewing((args.User, viewer), false);

        _popup.PopupEntity(Loc.GetString("dh-space-turret-entering", ("turret", turret)), ent, args.User);
        MoveWithPulled(args.User, new EntityCoordinates(grid, turComp.InteriorEntry));
    }

    private void OnHatchInteract(Entity<DHSpaceTurretHatchComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Turret is not { } turret || !TryComp<DHSpaceTurretComponent>(turret, out var comp))
            return;

        // Resolve legacy exit flag if still set on a live entity.
        var destination = ent.Comp.Destination;
        if (ent.Comp.Exit is { } legacyExit)
            destination = legacyExit ? DHSpaceTurretHatchDestination.Exterior : DHSpaceTurretHatchDestination.Enter;

        args.Handled = true;
        switch (destination)
        {
            case DHSpaceTurretHatchDestination.Enter:
                if (comp.InteriorGrid is { } grid)
                    MoveWithPulled(args.User, new EntityCoordinates(grid, comp.InteriorEntry));
                break;

            case DHSpaceTurretHatchDestination.Hull:
                if (ResolveExitLadder((turret, comp), hull: true) is { } hullCoords)
                {
                    _popup.PopupEntity(Loc.GetString("dh-space-turret-exit-hull"), ent, args.User);
                    MoveWithPulled(args.User, hullCoords);
                }
                else
                {
                    _popup.PopupEntity(Loc.GetString("dh-space-turret-exit-blocked"), ent, args.User);
                }

                break;

            case DHSpaceTurretHatchDestination.Exterior:
            default:
                if (ResolveExitLadder((turret, comp), hull: false) is { } exteriorCoords)
                {
                    _popup.PopupEntity(Loc.GetString("dh-space-turret-exit-exterior"), ent, args.User);
                    MoveWithPulled(args.User, exteriorCoords);
                }
                else
                {
                    MoveWithPulled(args.User, ExitCoordinates((turret, comp)));
                }

                break;
        }
    }

    private void OnHatchExamined(Entity<DHSpaceTurretHatchComponent> ent, ref ExaminedEvent args)
    {
        var destination = ent.Comp.Destination;
        if (ent.Comp.Exit is { } legacyExit)
            destination = legacyExit ? DHSpaceTurretHatchDestination.Exterior : DHSpaceTurretHatchDestination.Enter;

        var key = destination switch
        {
            DHSpaceTurretHatchDestination.Hull => "dh-space-turret-hatch-examine-hull",
            DHSpaceTurretHatchDestination.Enter => "dh-space-turret-hatch-examine-enter",
            _ => "dh-space-turret-hatch-examine-exterior",
        };
        args.PushMarkup(Loc.GetString(key));
    }

    private EntityCoordinates? ResolveExitLadder(Entity<DHSpaceTurretComponent> turret, bool hull)
    {
        if (turret.Comp.HullLadder == null || turret.Comp.ExteriorLadder == null)
            LinkAccess(turret);

        var ladder = hull ? turret.Comp.HullLadder : turret.Comp.ExteriorLadder;
        if (ladder is not { } uid || TerminatingOrDeleted(uid))
            return null;

        return _transform.GetMoverCoordinates(uid);
    }

    private EntityCoordinates ExitCoordinates(Entity<DHSpaceTurretComponent> turret)
    {
        var xform = Transform(turret);
        var rotation = _transform.GetWorldRotation(xform);
        var position = _transform.GetWorldPosition(xform) + rotation.RotateVec(turret.Comp.ExitOffset);
        var mapUid = xform.MapUid ?? EntityUid.Invalid;
        return new EntityCoordinates(mapUid, position);
    }

    private void MoveWithPulled(EntityUid user, EntityCoordinates target)
    {
        EntityUid? pulled = null;
        if (TryComp<PullerComponent>(user, out var puller) && puller.Pulling is { } pulling &&
            TryComp<PullableComponent>(pulling, out var pullable))
        {
            pulled = pulling;
            _pulling.TryStopPull(pulling, pullable, user);
        }

        Teleport(user, target);
        if (pulled is { } other)
            Teleport(other, target);
    }

    private void Teleport(EntityUid uid, EntityCoordinates target)
    {
        _buckle.Unbuckle(uid, null);
        _transform.SetCoordinates(uid, target);
        _transform.AttachToGridOrMap(uid);
        if (TryComp<PhysicsComponent>(uid, out var physics))
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
    }

    #endregion

    #region Боекомплект

    private void OnAmmoInit(Entity<DHSpaceTurretAmmoCrateComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.Container);
    }

    private void OnAmmoInteractUsing(Entity<DHSpaceTurretAmmoCrateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<DHHeavyShellComponent>(args.Used, out var shell))
            return;

        if (ent.Comp.Turret is not { } turret || !TryComp<DHSpaceTurretComponent>(turret, out var turretComp))
            return;

        args.Handled = true;
        if (shell.Caliber != turretComp.Caliber)
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-wrong-caliber", ("caliber", turretComp.Caliber)), ent,
                args.User);
            return;
        }

        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            return;

        if (container.Count >= ent.Comp.MaxShells)
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-ammo-full"), ent, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.LoadTime,
            new DHSpaceTurretAmmoLoadDoAfterEvent(), ent, ent, args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnAmmoLoaded(Entity<DHSpaceTurretAmmoCrateComponent> ent, ref DHSpaceTurretAmmoLoadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } shell)
            return;

        args.Handled = true;
        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container) ||
            container.Count >= ent.Comp.MaxShells ||
            !TryComp<DHHeavyShellComponent>(shell, out _))
        {
            return;
        }

        if (!_container.Insert(shell, container))
            return;

        _popup.PopupEntity(Loc.GetString("dh-space-turret-ammo-loaded"), ent, args.User);
    }

    private void OnAmmoExamined(Entity<DHSpaceTurretAmmoCrateComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var count = 0;
        if (_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            count = container.Count;

        args.PushMarkup(Loc.GetString("dh-space-turret-ammo-examine", ("ammo", count), ("max", ent.Comp.MaxShells)));
    }

    private int AmmoCount(Entity<DHSpaceTurretComponent> turret)
    {
        if (turret.Comp.AmmoCrate is not { } crate ||
            !TryComp<DHSpaceTurretAmmoCrateComponent>(crate, out var crateComp) ||
            !_container.TryGetContainer(crate, crateComp.Container, out var container))
        {
            return 0;
        }

        return container.Count;
    }

    private bool TryTakeShells(Entity<DHSpaceTurretComponent> turret, int count, out List<(EntityUid Uid, DHHeavyShellComponent Comp)> shells)
    {
        shells = new();
        if (turret.Comp.AmmoCrate is not { } crate ||
            !TryComp<DHSpaceTurretAmmoCrateComponent>(crate, out var crateComp) ||
            !_container.TryGetContainer(crate, crateComp.Container, out var container))
        {
            return false;
        }

        foreach (var uid in container.ContainedEntities)
        {
            if (!TryComp<DHHeavyShellComponent>(uid, out var shell) || shell.Caliber != turret.Comp.Caliber)
                continue;

            shells.Add((uid, shell));
            if (shells.Count >= count)
                break;
        }

        if (shells.Count < count)
        {
            shells.Clear();
            return false;
        }

        foreach (var (uid, _) in shells)
            _container.Remove(uid, container);

        return true;
    }

    #endregion

    #region Наведение

    private void Slew(Entity<DHSpaceTurretComponent> ent, float frameTime)
    {
        if (ent.Comp.AutoTraverseTarget is not { } targetT || ent.Comp.AutoElevationTarget is not { } targetE)
            return;

        var rate = ent.Comp.AutoSlewRate * frameTime;
        ent.Comp.Traverse = ApproachAngle(ent.Comp.Traverse, targetT, rate);
        ent.Comp.Elevation = Approach(ent.Comp.Elevation, targetE, rate);
        Dirty(ent);

        if (AngleError(ent.Comp.Traverse, targetT) <= ent.Comp.AutoReadyTolerance &&
            MathF.Abs(ent.Comp.Elevation - targetE) <= ent.Comp.AutoReadyTolerance)
        {
            ent.Comp.Traverse = NormalizeDegrees(targetT);
            ent.Comp.Elevation = targetE;
            ent.Comp.AutoTraverseTarget = null;
            ent.Comp.AutoElevationTarget = null;
            Dirty(ent);
        }
    }

    private static float Approach(float current, float target, float step)
    {
        var delta = target - current;
        if (MathF.Abs(delta) <= step)
            return target;
        return current + MathF.Sign(delta) * step;
    }

    private static float ApproachAngle(float current, float target, float step)
    {
        var error = DeltaDegrees(current, target);
        if (MathF.Abs(error) <= step)
            return NormalizeDegrees(target);
        return NormalizeDegrees(current + MathF.Sign(error) * step);
    }

    private static float DeltaDegrees(float from, float to)
    {
        var d = NormalizeDegrees(to) - NormalizeDegrees(from);
        if (d > 180f)
            d -= 360f;
        if (d < -180f)
            d += 360f;
        return d;
    }

    private static float AngleError(float a, float b) => MathF.Abs(DeltaDegrees(a, b));

    private static float NormalizeDegrees(float degrees)
    {
        degrees %= 360f;
        if (degrees < 0f)
            degrees += 360f;
        return degrees;
    }

    /// <summary>
    /// Ground: азимут к точке поверхности, elevation по дальности.
    /// Space: traverse+elevation от мировой позы башни к (упреждённой) точке цели.
    /// </summary>
    private bool TrySolveGround(Entity<DHSpaceTurretComponent> turret, string? bodyId, Vector2 position, string planetaryCode,
        DHSpaceTurretSolution solution, out float traverse, out float elevation, out MapCoordinates impact, out string? error)
    {
        traverse = 0f;
        elevation = 45f;
        impact = default;
        error = null;

        var bodies = ArtilleryBodies(turret);
        var reachable = bodies.Find(r => r.Body.Id == bodyId);
        if (bodyId == null || reachable.Body == null ||
            _landing.GetSurface(reachable.System.ID, reachable.Body.Id) is not { } surface ||
            !float.IsFinite(position.X) || !float.IsFinite(position.Y) ||
            MathF.Abs(position.X) > turret.Comp.TargetZone || MathF.Abs(position.Y) > turret.Comp.TargetZone)
        {
            error = Loc.GetString("dh-heavy-gun-bad-target");
            return false;
        }

        impact = new MapCoordinates(position, Transform(surface).MapID);

        traverse = NormalizeDegrees(MathF.Atan2(position.Y, position.X) * 180f / MathF.PI);
        var range = position.Length();
        elevation = Math.Clamp(25f + range / turret.Comp.TargetZone * 45f, 15f, 75f);

        if (solution == DHSpaceTurretSolution.Laser && IsMovingFast(turret))
        {
            // Laser на грунте тоже деградирует в движении: сдвигаем решение.
            traverse = NormalizeDegrees(traverse + 12f);
            elevation = Math.Clamp(elevation + 8f, 15f, 85f);
        }

        if (!string.IsNullOrWhiteSpace(planetaryCode))
        {
            var parts = planetaryCode.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 1 &&
                !parts[0].Equals(bodyId, StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("local", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals("A", StringComparison.OrdinalIgnoreCase) &&
                !parts[0].Equals(Loc.GetString(reachable.Body.Name), StringComparison.OrdinalIgnoreCase))
            {
                traverse = NormalizeDegrees(traverse + 90f);
            }
        }

        return true;
    }

    private bool TrySolveSpace(
        Entity<DHSpaceTurretComponent> turret,
        EntityUid targetGrid,
        DHSpaceTurretSolution solution,
        out float traverse,
        out float elevation,
        out Vector2 systemOrigin,
        out Vector2 systemTarget,
        out string systemId,
        out string? error)
    {
        traverse = 0f;
        elevation = 45f;
        systemOrigin = default;
        systemTarget = default;
        systemId = string.Empty;
        error = null;

        if (!TryGetSystemPose(turret, out var systemMap, out var mapOrigin, out systemId))
        {
            error = Loc.GetString("dh-space-turret-not-in-system");
            return false;
        }

        if (!Exists(targetGrid) || !HasComp<MapGridComponent>(targetGrid) ||
            Transform(targetGrid).MapUid != systemMap)
        {
            error = Loc.GetString("dh-heavy-gun-bad-target");
            return false;
        }

        var turretPos = _transform.GetWorldPosition(turret);
        var targetPos = _transform.GetWorldPosition(targetGrid);
        var ownVel = GridVelocity(Transform(turret).GridUid);
        var targetVel = GridVelocity(targetGrid);
        var flightSec = (float) turret.Comp.FlightTime.TotalSeconds;

        var aim = targetPos;
        switch (solution)
        {
            case DHSpaceTurretSolution.Lead:
                aim = targetPos + (targetVel - ownVel) * flightSec;
                break;
            case DHSpaceTurretSolution.Laser:
                if (IsMovingFast(turret))
                {
                    error = Loc.GetString("dh-space-turret-laser-blocked",
                        ("speed", OwnSpeed(turret).ToString("0.0")));
                    return false;
                }

                aim = targetPos; // точная текущая точка, только стоя
                break;
            case DHSpaceTurretSolution.Direct:
            case DHSpaceTurretSolution.Manual:
            default:
                aim = targetPos;
                break;
        }

        var delta = aim - turretPos;
        var range = delta.Length();
        if (range > turret.Comp.SpaceRange || range < 1f)
        {
            error = Loc.GetString("dh-heavy-gun-bad-target");
            return false;
        }

        // Traverse относительно мировой ориентации башни (нос = local +X после world rot).
        var worldRot = _transform.GetWorldRotation(turret);
        var local = (-worldRot).RotateVec(delta);
        traverse = NormalizeDegrees(MathF.Atan2(local.Y, local.X) * 180f / MathF.PI);
        // Elevation: ближе — ниже, дальше — выше (плоская карта; «высота» эмулируется дальностью).
        elevation = Math.Clamp(20f + range / turret.Comp.SpaceRange * 50f, 10f, 80f);

        systemOrigin = turretPos - mapOrigin;
        systemTarget = aim - mapOrigin;
        return true;
    }

    private bool TryGetSystemPose(Entity<DHSpaceTurretComponent> turret, out EntityUid systemMap, out Vector2 origin,
        out string systemId)
    {
        systemMap = default;
        origin = default;
        systemId = string.Empty;

        var shipMap = _carrierDecks.BaseMap(Transform(turret).MapUid);
        if (shipMap == null || !_celestial.TryGetSystem(shipMap.Value, out var system, out origin))
            return false;

        systemMap = shipMap.Value;
        systemId = system.ID;
        return true;
    }

    private Vector2 GridVelocity(EntityUid? grid)
    {
        // Physics LinearVelocity — на #29 Transit тоже ползёт медленно; порог Laser ловит оба случая.
        return grid is { } g && TryComp<PhysicsComponent>(g, out var physics)
            ? physics.LinearVelocity
            : Vector2.Zero;
    }

    private float OwnSpeed(Entity<DHSpaceTurretComponent> turret) =>
        GridVelocity(Transform(turret).GridUid).Length();

    private bool IsMovingFast(Entity<DHSpaceTurretComponent> turret) =>
        OwnSpeed(turret) >= turret.Comp.LaserMotionBlockSpeed;

    private List<(DHStarSystemPrototype System, DHCelestialBody Body, float Altitude)> ArtilleryBodies(
        Entity<DHSpaceTurretComponent> ent)
    {
        var result = new List<(DHStarSystemPrototype, DHCelestialBody, float)>();
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid)
            return result;

        var shipMap = _carrierDecks.BaseMap(xform.MapUid);
        if (TryComp<DHPlanetAtmosphereMapComponent>(shipMap, out var atmosphere) &&
            _celestial.GetSystemMap(atmosphere.System) is { } atmosphereSystemMap &&
            _celestial.TryGetSystem(atmosphereSystemMap, out var atmosphereSystem, out _) &&
            atmosphereSystem.Bodies.Find(b => b.Id == atmosphere.Body) is { } below &&
            _landing.GetSurface(atmosphereSystem.ID, below.Id) != null)
        {
            result.Add((atmosphereSystem, below, DHLandingSystem.HoverAltitude));
            return result;
        }

        if (!_celestial.TryGetSystem(shipMap, out var system, out var origin))
            return result;

        var position = _transform.GetWorldPosition(grid) - origin;
        foreach (var body in system.Bodies)
        {
            if (_landing.GetSurface(system.ID, body.Id) == null)
                continue;

            var altitude = Vector2.Distance(position, body.Position) - body.Radius;
            if (altitude <= ent.Comp.ArtilleryRange)
                result.Add((system, body, altitude));
        }

        return result;
    }

    private bool Aimed(Entity<DHSpaceTurretComponent> ent)
    {
        if (ent.Comp.AutoTraverseTarget is not { } t || ent.Comp.AutoElevationTarget is not { } e)
            return true; // нет активного авто — текущие углы «как есть»

        return AngleError(ent.Comp.Traverse, t) <= ent.Comp.AutoReadyTolerance &&
               MathF.Abs(ent.Comp.Elevation - e) <= ent.Comp.AutoReadyTolerance;
    }

    #endregion

    #region FCC / TCC UI

    private static bool IsSeated(EntityUid user, IEntityManager entMan)
    {
        return entMan.TryGetComponent<BuckleComponent>(user, out var buckle) && buckle.Buckled;
    }

    private bool AnySeated(EntityUid console)
    {
        foreach (var actor in _ui.GetActors(console, DHSpaceTurretFccUiKey.Key)
                     .Concat(_ui.GetActors(console, DHSpaceTurretTccUiKey.Key)))
        {
            if (IsSeated(actor, EntityManager))
                return true;
        }

        return false;
    }

    private void OnFccOpened(Entity<DHSpaceTurretFccComponent> ent, ref BoundUIOpenedEvent args) => UpdateFccUi(ent);

    private void OnTccOpened(Entity<DHSpaceTurretTccComponent> ent, ref BoundUIOpenedEvent args) => UpdateTccUi(ent);

    private void OnFccSelectBody(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSelectBodyMessage args)
    {
        ent.Comp.SelectedBody = args.Body;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private void OnFccSelectTarget(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSelectTargetMessage args)
    {
        if (TryGetEntity(args.Target, out var target))
            ent.Comp.SelectedTarget = target;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private void OnFccSetDomain(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSetDomainMessage args)
    {
        ent.Comp.Domain = args.Domain;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private void OnFccSetSolution(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSetSolutionMessage args)
    {
        ent.Comp.Solution = args.Solution;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private void OnFccSetMode(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSetModeMessage args)
    {
        // Совместимость: Auto → Direct, Manual → Manual.
        ent.Comp.Solution = args.Mode == DHSpaceTurretAimMode.Manual
            ? DHSpaceTurretSolution.Manual
            : DHSpaceTurretSolution.Direct;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private void OnFccSetCoords(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccSetCoordsMessage args)
    {
        if (args.Body != null)
            ent.Comp.SelectedBody = args.Body;
        ent.Comp.PlanetaryCode = args.PlanetaryCode ?? string.Empty;
        Dirty(ent);
        UpdateFccUi(ent);
    }

    private static bool NeedsSlew(DHSpaceTurretSolution solution) =>
        solution is DHSpaceTurretSolution.Direct or DHSpaceTurretSolution.Laser or DHSpaceTurretSolution.Lead;

    private void OnTccSetAngles(Entity<DHSpaceTurretTccComponent> ent, ref DHSpaceTurretTccSetAnglesMessage args)
    {
        if (ent.Comp.Turret is not { } turret || !TryComp<DHSpaceTurretComponent>(turret, out var turretComp))
            return;

        // Ручной ввод на TCC отменяет авто-доворот.
        turretComp.AutoTraverseTarget = null;
        turretComp.AutoElevationTarget = null;
        turretComp.Traverse = NormalizeDegrees(args.Traverse);
        turretComp.Elevation = Math.Clamp(args.Elevation, 0f, 90f);
        Dirty(turret, turretComp);
        UpdateTccUi(ent);
        if (turretComp.Fcc is { } fcc && TryComp<DHSpaceTurretFccComponent>(fcc, out var fccComp))
            UpdateFccUi((fcc, fccComp));
    }

    private void OnFccFire(Entity<DHSpaceTurretFccComponent> ent, ref DHSpaceTurretFccFireMessage args)
    {
        if (ent.Comp.Turret is not { } turretUid || !TryComp<DHSpaceTurretComponent>(turretUid, out var turretComp))
            return;

        var turret = (turretUid, turretComp);

        if (!IsSeated(args.Actor, EntityManager))
        {
            _popup.PopupEntity(Loc.GetString("dh-heavy-gun-need-seat"), ent, args.Actor);
            return;
        }

        if (args.Body != null)
            ent.Comp.SelectedBody = args.Body;
        ent.Comp.PlanetaryCode = args.PlanetaryCode ?? string.Empty;
        if (args.Target is { } targetNet && TryGetEntity(targetNet, out var selected))
            ent.Comp.SelectedTarget = selected;
        Dirty(ent);

        if (ent.Comp.Domain == DHSpaceTurretDomain.Space)
        {
            HandleSpaceFire(ent, turret, args.Actor, args.FireNow);
            return;
        }

        if (!TrySolveGround(turret, ent.Comp.SelectedBody, args.Position, ent.Comp.PlanetaryCode, ent.Comp.Solution,
                out var solutionTraverse, out var solutionElevation, out var impact, out var error))
        {
            _popup.PopupEntity(error ?? Loc.GetString("dh-heavy-gun-bad-target"), ent, args.Actor);
            return;
        }

        if (NeedsSlew(ent.Comp.Solution) && !args.FireNow)
        {
            turretComp.AutoTraverseTarget = solutionTraverse;
            turretComp.AutoElevationTarget = solutionElevation;
            Dirty(turretUid, turretComp);
            _popup.PopupEntity(Loc.GetString("dh-space-turret-auto-slewing",
                ("traverse", solutionTraverse.ToString("0.0")),
                ("elevation", solutionElevation.ToString("0.0"))), ent, args.Actor);
            UpdateFccUi(ent);
            return;
        }

        if (NeedsSlew(ent.Comp.Solution) && args.FireNow)
        {
            var stillSlewing = turretComp.AutoTraverseTarget != null;
            var offSolution = AngleError(turretComp.Traverse, solutionTraverse) > turretComp.AutoReadyTolerance ||
                              MathF.Abs(turretComp.Elevation - solutionElevation) > turretComp.AutoReadyTolerance;
            if (stillSlewing || offSolution)
            {
                _popup.PopupEntity(Loc.GetString("dh-space-turret-not-aimed"), ent, args.Actor);
                UpdateFccUi(ent);
                return;
            }
        }

        FireGroundSalvo(turret, ent, args.Actor, impact, solutionTraverse, solutionElevation, ent.Comp.Solution);
        UpdateFccUi(ent);
    }

    private void HandleSpaceFire(Entity<DHSpaceTurretFccComponent> ent, Entity<DHSpaceTurretComponent> turret,
        EntityUid actor, bool fireNow)
    {
        if (ent.Comp.SelectedTarget is not { } target || !Exists(target))
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-no-ship-target"), ent, actor);
            return;
        }

        if (!TrySolveSpace(turret, target, ent.Comp.Solution,
                out var solutionTraverse, out var solutionElevation,
                out var systemOrigin, out var systemTarget, out var systemId, out var error))
        {
            _popup.PopupEntity(error ?? Loc.GetString("dh-heavy-gun-bad-target"), ent, actor);
            return;
        }

        if (NeedsSlew(ent.Comp.Solution) && !fireNow)
        {
            turret.Comp.AutoTraverseTarget = solutionTraverse;
            turret.Comp.AutoElevationTarget = solutionElevation;
            Dirty(turret);
            _popup.PopupEntity(Loc.GetString("dh-space-turret-auto-slewing",
                ("traverse", solutionTraverse.ToString("0.0")),
                ("elevation", solutionElevation.ToString("0.0"))), ent, actor);
            UpdateFccUi(ent);
            return;
        }

        if (NeedsSlew(ent.Comp.Solution) && fireNow)
        {
            var stillSlewing = turret.Comp.AutoTraverseTarget != null;
            var offSolution = AngleError(turret.Comp.Traverse, solutionTraverse) > turret.Comp.AutoReadyTolerance ||
                              MathF.Abs(turret.Comp.Elevation - solutionElevation) > turret.Comp.AutoReadyTolerance;
            if (stillSlewing || offSolution)
            {
                _popup.PopupEntity(Loc.GetString("dh-space-turret-not-aimed"), ent, actor);
                UpdateFccUi(ent);
                return;
            }
        }

        FireSpaceSalvo(turret, ent, actor, target, solutionTraverse, solutionElevation, ent.Comp.Solution,
            systemId, systemOrigin, systemTarget);
        UpdateFccUi(ent);
    }

    private void FireGroundSalvo(
        Entity<DHSpaceTurretComponent> turret,
        EntityUid fcc,
        EntityUid actor,
        MapCoordinates impact,
        float solutionTraverse,
        float solutionElevation,
        DHSpaceTurretSolution solution)
    {
        if (_timing.CurTime < turret.Comp.NextShot)
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-reloading"), fcc, actor);
            return;
        }

        if (!TryTakeShells(turret, turret.Comp.ShellsPerSalvo, out var shells))
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-not-enough-ammo",
                ("need", turret.Comp.ShellsPerSalvo), ("have", AmmoCount(turret))), fcc, actor);
            return;
        }

        var traverseError = AngleError(turret.Comp.Traverse, solutionTraverse);
        var elevationError = MathF.Abs(turret.Comp.Elevation - solutionElevation);
        var miss = solution == DHSpaceTurretSolution.Manual &&
                   (traverseError > turret.Comp.ManualMissTolerance || elevationError > turret.Comp.ManualMissTolerance);
        var intoSpace = miss && turret.Comp.Elevation > solutionElevation + turret.Comp.ManualMissTolerance * 2f;

        var faction = _heavyGuns.FactionOf(actor);
        var fired = 0;
        for (var i = 0; i < shells.Count; i++)
        {
            var (shellUid, shellComp) = shells[i];
            if (intoSpace)
            {
                Del(shellUid);
                fired++;
                continue;
            }

            var target = impact;
            var spread = turret.Comp.Spread;
            if (miss)
            {
                var dir = Angle.FromDegrees(turret.Comp.Traverse).ToVec();
                target = new MapCoordinates(impact.Position + dir * turret.Comp.ManualMissSpread, impact.MapId);
                spread = turret.Comp.Spread * 4f;
            }

            _heavyGuns.EnqueueArtilleryStrike(
                shellComp.Warhead,
                turret.Comp.Caliber,
                target,
                turret.Comp.FlightTime + TimeSpan.FromSeconds(fired * 0.4),
                spread,
                faction,
                fcc,
                fired == 0 ? turret.Owner : null);

            Del(shellUid);
            fired++;
        }

        turret.Comp.NextShot = _timing.CurTime + turret.Comp.ReloadTime;
        Dirty(turret);

        if (intoSpace)
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-fired-space", ("count", fired)), fcc, actor);
            return;
        }

        _popup.PopupEntity(miss
            ? Loc.GetString("dh-space-turret-fired-miss", ("count", fired))
            : Loc.GetString("dh-space-turret-fired", ("count", fired)), fcc, actor);
    }

    private void FireSpaceSalvo(
        Entity<DHSpaceTurretComponent> turret,
        EntityUid fcc,
        EntityUid actor,
        EntityUid targetGrid,
        float solutionTraverse,
        float solutionElevation,
        DHSpaceTurretSolution solution,
        string systemId,
        Vector2 systemOrigin,
        Vector2 systemTarget)
    {
        if (_timing.CurTime < turret.Comp.NextShot)
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-reloading"), fcc, actor);
            return;
        }

        if (!TryTakeShells(turret, turret.Comp.ShellsPerSalvo, out var shells))
        {
            _popup.PopupEntity(Loc.GetString("dh-space-turret-not-enough-ammo",
                ("need", turret.Comp.ShellsPerSalvo), ("have", AmmoCount(turret))), fcc, actor);
            return;
        }

        var traverseError = AngleError(turret.Comp.Traverse, solutionTraverse);
        var elevationError = MathF.Abs(turret.Comp.Elevation - solutionElevation);
        var miss = solution == DHSpaceTurretSolution.Manual &&
                   (traverseError > turret.Comp.ManualMissTolerance || elevationError > turret.Comp.ManualMissTolerance);
        var intoSpace = miss && turret.Comp.Elevation > solutionElevation + turret.Comp.ManualMissTolerance * 2f;

        var hitChance = turret.Comp.HitChance;
        if (solution == DHSpaceTurretSolution.Lead)
            hitChance = MathF.Min(0.95f, hitChance + 0.15f);
        else if (solution == DHSpaceTurretSolution.Direct && IsMovingFast(turret))
            hitChance *= 0.55f;
        else if (solution == DHSpaceTurretSolution.Manual)
            hitChance *= miss ? 0.15f : 0.7f;

        if (miss && !intoSpace)
        {
            // Промах ручного: снаряд уходит «мимо» — RegisterSystemMapShell в пустоту, без урона.
            intoSpace = true;
        }

        var faction = _heavyGuns.FactionOf(actor);
        var friendly = faction != DHAssaultFaction.Republic;
        var fired = 0;
        for (var i = 0; i < shells.Count; i++)
        {
            var (shellUid, shellComp) = shells[i];
            var flight = turret.Comp.FlightTime + TimeSpan.FromSeconds(fired * 0.4);

            // След на карте системы всегда (в т.ч. ушедший в космос — чуть мимо цели).
            var trailTarget = intoSpace
                ? systemTarget + Angle.FromDegrees(turret.Comp.Traverse).ToVec() * 4000f
                : systemTarget;
            var shellId = _heavyGuns.RegisterSystemMapShell(systemId, systemOrigin, trailTarget, flight, friendly);

            if (!intoSpace)
            {
                _heavyGuns.EnqueueShipStrike(
                    shellComp.Warhead,
                    turret.Comp.Caliber,
                    targetGrid,
                    turret.Comp.HullDamage,
                    hitChance,
                    flight,
                    faction,
                    fcc,
                    fired == 0 ? turret.Owner : null,
                    shellId);
            }

            Del(shellUid);
            fired++;
        }

        turret.Comp.NextShot = _timing.CurTime + turret.Comp.ReloadTime;
        Dirty(turret);

        _popup.PopupEntity(intoSpace
            ? Loc.GetString("dh-space-turret-fired-space", ("count", fired))
            : Loc.GetString("dh-space-turret-fired-ship", ("count", fired)), fcc, actor);
    }

    private List<DHSpaceTurretShipEntry> SpaceTargets(Entity<DHSpaceTurretComponent> turret)
    {
        var result = new List<DHSpaceTurretShipEntry>();
        if (!TryGetSystemPose(turret, out var systemMap, out var origin, out _))
            return result;

        var selfGrid = Transform(turret).GridUid;
        var selfGroup = selfGrid != null
            ? _carrierDecks.Group(selfGrid.Value).ToHashSet()
            : null;
        var query = EntityQueryEnumerator<ShuttleComponent, TransformComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out _))
        {
            if (xform.MapUid != systemMap || uid == selfGrid)
                continue;

            // Не целимся в собственные палубы авианосца.
            if (selfGroup != null && selfGroup.Contains(uid))
                continue;

            // Тяжёлый истребитель в космосе вне досягаемости ПКО / космических турелей.
            if (TryComp<DHAircraftComponent>(uid, out var plane) && _aircraft.IsSpaceborne((uid, plane)))
                continue;

            var delta = _transform.GetWorldPosition(xform) - _transform.GetWorldPosition(turret);
            var range = delta.Length();
            if (range > turret.Comp.SpaceRange)
                continue;

            var label = _shuttle.GetIFFLabel(uid) ?? Name(uid);
            result.Add(new DHSpaceTurretShipEntry(GetNetEntity(uid), label, range));
        }

        result.Sort((a, b) => a.Range.CompareTo(b.Range));
        return result;
    }

    private void UpdateFccUi(Entity<DHSpaceTurretFccComponent> ent)
    {
        if (ent.Comp.Turret is not { } turretUid || !TryComp<DHSpaceTurretComponent>(turretUid, out var turretComp))
            return;

        var turret = (turretUid, turretComp);
        var bodies = ArtilleryBodies(turret)
            .Select(b => new DHSpaceTurretBodyEntry(b.Body.Id, Loc.GetString(b.Body.Name), b.Altitude))
            .ToList();
        var ships = SpaceTargets(turret);

        if (ent.Comp.SelectedBody == null && bodies.Count > 0)
            ent.Comp.SelectedBody = bodies[0].Id;

        if (ent.Comp.SelectedTarget == null && ships.Count > 0 &&
            TryGetEntity(ships[0].Target, out var firstShip))
            ent.Comp.SelectedTarget = firstShip;

        float solutionT = turretComp.Traverse;
        float solutionE = turretComp.Elevation;
        if (ent.Comp.Domain == DHSpaceTurretDomain.Space && ent.Comp.SelectedTarget is { } ship)
        {
            TrySolveSpace(turret, ship, ent.Comp.Solution, out solutionT, out solutionE, out _, out _, out _, out _);
        }
        else
        {
            TrySolveGround(turret, ent.Comp.SelectedBody, Vector2.Zero, ent.Comp.PlanetaryCode, ent.Comp.Solution,
                out solutionT, out solutionE, out _, out _);
        }

        var ammo = AmmoCount(turret);
        var max = 0;
        if (turretComp.AmmoCrate is { } crate && TryComp<DHSpaceTurretAmmoCrateComponent>(crate, out var crateComp))
            max = crateComp.MaxShells;

        var laserBlocked = ent.Comp.Solution == DHSpaceTurretSolution.Laser && IsMovingFast(turret);
        var ownSpeed = OwnSpeed(turret);

        string status;
        if (ent.Comp.Domain == DHSpaceTurretDomain.Space)
        {
            if (ships.Count == 0)
                status = Loc.GetString("dh-space-turret-no-ships");
            else if (laserBlocked)
                status = Loc.GetString("dh-space-turret-laser-blocked", ("speed", ownSpeed.ToString("0.0")));
            else if (ammo < turretComp.ShellsPerSalvo)
                status = Loc.GetString("dh-space-turret-status-ammo", ("ammo", ammo), ("need", turretComp.ShellsPerSalvo));
            else if (_timing.CurTime < turretComp.NextShot)
                status = Loc.GetString("dh-space-turret-status-reloading");
            else if (NeedsSlew(ent.Comp.Solution) && turretComp.AutoTraverseTarget != null)
                status = Loc.GetString("dh-space-turret-status-slewing");
            else if (NeedsSlew(ent.Comp.Solution))
                status = Loc.GetString("dh-space-turret-status-auto-ready");
            else
                status = Loc.GetString("dh-space-turret-status-manual");
        }
        else if (bodies.Count == 0)
            status = Loc.GetString("dh-heavy-gun-not-in-orbit");
        else if (ammo < turretComp.ShellsPerSalvo)
            status = Loc.GetString("dh-space-turret-status-ammo", ("ammo", ammo), ("need", turretComp.ShellsPerSalvo));
        else if (_timing.CurTime < turretComp.NextShot)
            status = Loc.GetString("dh-space-turret-status-reloading");
        else if (NeedsSlew(ent.Comp.Solution) && turretComp.AutoTraverseTarget != null)
            status = Loc.GetString("dh-space-turret-status-slewing");
        else if (NeedsSlew(ent.Comp.Solution))
            status = Loc.GetString("dh-space-turret-status-auto-ready");
        else
            status = Loc.GetString("dh-space-turret-status-manual");

        var ready = ammo >= turretComp.ShellsPerSalvo && _timing.CurTime >= turretComp.NextShot && !laserBlocked &&
                    (!NeedsSlew(ent.Comp.Solution) ||
                     (turretComp.AutoTraverseTarget == null && Aimed(turret)));

        NetEntity? selectedNet = ent.Comp.SelectedTarget is { } t ? GetNetEntity(t) : null;

        _ui.SetUiState(ent.Owner, DHSpaceTurretFccUiKey.Key, new DHSpaceTurretFccState(
            AnySeated(ent) || IsOperatorSeatedNear(ent),
            turretComp.Caliber,
            turretComp.Barrels,
            turretComp.ShellsPerSalvo,
            ammo,
            max,
            turretComp.Traverse,
            turretComp.Elevation,
            turretComp.AutoTraverseTarget,
            turretComp.AutoElevationTarget,
            Aimed(turret) && turretComp.AutoTraverseTarget == null,
            ready,
            status,
            ent.Comp.Domain,
            ent.Comp.Solution,
            bodies,
            ent.Comp.SelectedBody,
            ships,
            selectedNet,
            turretComp.TargetZone,
            ent.Comp.PlanetaryCode,
            solutionT,
            solutionE,
            laserBlocked,
            ownSpeed));
    }

    private void UpdateTccUi(Entity<DHSpaceTurretTccComponent> ent)
    {
        if (ent.Comp.Turret is not { } turretUid || !TryComp<DHSpaceTurretComponent>(turretUid, out var turretComp))
            return;

        var status = turretComp.AutoTraverseTarget != null
            ? Loc.GetString("dh-space-turret-status-slewing")
            : Loc.GetString("dh-space-turret-tcc-idle");

        _ui.SetUiState(ent.Owner, DHSpaceTurretTccUiKey.Key, new DHSpaceTurretTccState(
            turretComp.Traverse,
            turretComp.Elevation,
            turretComp.AutoTraverseTarget,
            turretComp.AutoElevationTarget,
            status));
    }

    /// <summary>Сидит рядом с консолью (как у ОБ): не только актёр UI.</summary>
    private bool IsOperatorSeatedNear(EntityUid console)
    {
        var xform = Transform(console);
        if (xform.GridUid == null)
            return false;

        var consoles = EntityQueryEnumerator<BuckleComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out var buckle, out var buckleXform))
        {
            if (!buckle.Buckled || buckleXform.GridUid != xform.GridUid)
                continue;
            if ((_transform.GetWorldPosition(buckleXform) - _transform.GetWorldPosition(xform)).LengthSquared() <= 2.25f)
                return IsSeated(uid, EntityManager);
        }

        return false;
    }

    private void OnTurretExamined(Entity<DHSpaceTurretComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("dh-space-turret-examine",
            ("caliber", ent.Comp.Caliber),
            ("barrels", ent.Comp.Barrels),
            ("traverse", ent.Comp.Traverse.ToString("0.0")),
            ("elevation", ent.Comp.Elevation.ToString("0.0")),
            ("ammo", AmmoCount(ent))));
    }

    #endregion
}
