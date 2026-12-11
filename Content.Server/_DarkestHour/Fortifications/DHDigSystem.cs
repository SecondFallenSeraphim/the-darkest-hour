using Content.Server._DarkestHour.Levels;
using Content.Shared._DarkestHour.Fortifications;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Fortifications;

/// <summary>
/// MVP dig-down (P4b): лопатой роют <see cref="DHDiggableRockComponent"/> в ход, с клетки целины — шахту вниз
/// с парой <c>DHZLadder</c>; <see cref="DHMiningSupportComponent"/> держит выработку, иначе обвал.
/// </summary>
public sealed partial class DHDigSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private DHZLadderSystem _zLadders = default!;
    [Dependency] private DHZLevelSystem _zLevels = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private DHTrenchSystem _trench = default!;

    private static readonly EntProtoId LadderProto = "DHZLadder";
    private static readonly EntProtoId ExcavationProto = "DHExcavation";
    private static readonly SoundSpecifier DigSound = new SoundPathSpecifier("/Audio/Items/shovel_dig.ogg");
    private static readonly SoundSpecifier CaveInSound = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg");
    private static readonly TimeSpan DigRockTime = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan DigShaftTime = TimeSpan.FromSeconds(12);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHDiggableRockComponent, InteractUsingEvent>(OnRockInteractUsing);
        SubscribeLocalEvent<DHDiggableRockComponent, DHDigRockDoAfterEvent>(OnDigRockDoAfter);
        SubscribeLocalEvent<DHDiggableRockComponent, ExaminedEvent>(OnRockExamined);
        SubscribeLocalEvent<DHEntrenchingToolComponent, AfterInteractEvent>(OnShovelAfterInteract);
        SubscribeLocalEvent<DHEntrenchingToolComponent, DHDigShaftDoAfterEvent>(OnDigShaftDoAfter);
        SubscribeLocalEvent<DHMiningSupportKitComponent, AfterInteractEvent>(OnSupportKitAfterInteract);
        SubscribeLocalEvent<DHMiningSupportKitComponent, DHMiningSupportDeployDoAfterEvent>(OnSupportDeploy);
        SubscribeLocalEvent<DHExcavationComponent, MapInitEvent>(OnExcavationMapInit);
        SubscribeLocalEvent<DHExcavationComponent, ExaminedEvent>(OnExcavationExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DHExcavationComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var excavation, out var xform))
        {
            if (now < excavation.DugAt + excavation.UnsupportedLifetime)
                continue;

            if (HasSupportNearby(uid, excavation))
                continue;

            CaveIn((uid, excavation, xform));
        }
    }

    #region Копать породу

    private void OnRockExamined(Entity<DHDiggableRockComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("dh-dig-rock-examine"));
    }

    private void OnRockInteractUsing(Entity<DHDiggableRockComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<DHEntrenchingToolComponent>(args.Used))
            return;

        args.Handled = true;
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, DigRockTime,
                new DHDigRockDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                NeedHand = true,
            }))
        {
            return;
        }

        _popup.PopupEntity(Loc.GetString("dh-dig-rock-start"), ent, args.User);
        _audio.PlayPvs(DigSound, ent);
    }

    private void OnDigRockDoAfter(Entity<DHDiggableRockComponent> ent, ref DHDigRockDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || TerminatingOrDeleted(ent))
            return;

        args.Handled = true;
        DigOutRock(ent);
        _popup.PopupEntity(Loc.GetString("dh-dig-rock-done"), args.User, args.User);
        _audio.PlayPvs(DigSound, Transform(ent).Coordinates);
    }

    /// <summary>Снимает породу, оставляет пол целины и маркер выработки.</summary>
    public void DigOutRock(Entity<DHDiggableRockComponent> ent)
    {
        var xform = Transform(ent);
        var coords = xform.Coordinates;
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var tile = _map.TileIndicesFor(gridUid, grid, coords);
            var floor = new Tile(((ContentTileDefinition) _tileDef[ent.Comp.FloorTile]).TileId);
            _map.SetTile(gridUid, grid, tile, floor);
        }

        var excavation = Spawn(ExcavationProto, coords);
        var excavationXform = Transform(excavation);
        if (!excavationXform.Anchored)
            _transform.AnchorEntity((excavation, excavationXform));

        QueueDel(ent);
    }

    #endregion

    #region Шахта вниз

    private void OnShovelAfterInteract(Entity<DHEntrenchingToolComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target != null)
            return;

        // Shaft down when possible; otherwise surface trench (was a second AfterInteract subscriber).
        if (CanDigShaft(args.ClickLocation, args.User, out var tileCenter))
        {
            args.Handled = true;
            if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, DigShaftTime,
                    new DHDigShaftDoAfterEvent(GetNetCoordinates(tileCenter)), ent, used: ent)
                {
                    BreakOnMove = true,
                    NeedHand = true,
                }))
            {
                return;
            }

            _popup.PopupEntity(Loc.GetString("dh-dig-shaft-start"), args.User, args.User);
            _audio.PlayPvs(DigSound, tileCenter);
            return;
        }

        if (_trench.TryStartTrenchDig(ent, args.User, args.ClickLocation))
            args.Handled = true;
    }

    private void OnDigShaftDoAfter(Entity<DHEntrenchingToolComponent> ent, ref DHDigShaftDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var coordinates = GetCoordinates(args.Coordinates);
        if (!CanDigShaft(coordinates, args.User, out var tileCenter) || !TryDigShaft(tileCenter))
            return;

        _popup.PopupEntity(Loc.GetString("dh-dig-shaft-done"), args.User, args.User);
        _audio.PlayPvs(DigSound, tileCenter);
    }

    /// <summary>
    /// Шахта: клетка целины без породы, ниже есть уровень; снизу порода снимается или кладётся пол.
    /// </summary>
    private bool CanDigShaft(EntityCoordinates coordinates, EntityUid user, out EntityCoordinates tileCenter)
    {
        tileCenter = default;
        if (_transform.GetGrid(coordinates) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _map.TileIndicesFor(gridUid, grid, coordinates);
        tileCenter = _map.GridTileToLocal(gridUid, grid, tile);

        if (!IsDiggableFloor(gridUid, grid, tile))
            return false;

        if (RockAt(gridUid, grid, tile) != null)
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-shaft-need-clear"), user, user);
            return false;
        }

        var here = _transform.ToMapCoordinates(tileCenter);
        var map = _map.GetMapOrInvalid(here.MapId);
        if (!_zLevels.TryGetAdjacentMap(map, -1, out var lowerMap))
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-shaft-no-level"), user, user);
            return false;
        }

        var below = new MapCoordinates(here.Position, Transform(lowerMap).MapID);
        if (!_map.TryFindGridAt(below, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-shaft-no-level"), user, user);
            return false;
        }

        if (HasLadderNear(here) || HasLadderNear(below))
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-shaft-exists"), user, user);
            return false;
        }

        return true;
    }

    private bool TryDigShaft(EntityCoordinates tileCenter)
    {
        var here = _transform.ToMapCoordinates(tileCenter);
        var map = _map.GetMapOrInvalid(here.MapId);
        if (!_zLevels.TryGetAdjacentMap(map, -1, out var lowerMap))
            return false;

        var below = new MapCoordinates(here.Position, Transform(lowerMap).MapID);
        if (!_map.TryFindGridAt(below, out var lowerGridUid, out var lowerGrid) ||
            _transform.GetGrid(tileCenter) is not { } upperGridUid ||
            !TryComp<MapGridComponent>(upperGridUid, out var upperGrid))
        {
            return false;
        }

        var upperTile = _map.TileIndicesFor(upperGridUid, upperGrid, tileCenter);
        var lowerTile = _map.TileIndicesFor(lowerGridUid, lowerGrid, below);
        var digFloor = new Tile(((ContentTileDefinition) _tileDef["DHFloorDiggableRock"]).TileId);

        if (RockAt(lowerGridUid, lowerGrid, lowerTile) is { } lowerRock &&
            TryComp<DHDiggableRockComponent>(lowerRock, out var lowerRockComp))
        {
            DigOutRock((lowerRock, lowerRockComp));
        }

        if (!_map.TryGetTileRef(lowerGridUid, lowerGrid, lowerTile, out var lowerRef) ||
            lowerRef.Tile.IsEmpty ||
            _turf.IsSpace(lowerRef))
        {
            _map.SetTile(lowerGridUid, lowerGrid, lowerTile, digFloor);
        }

        if (!IsDiggableFloor(upperGridUid, upperGrid, upperTile))
            _map.SetTile(upperGridUid, upperGrid, upperTile, digFloor);

        EnsureExcavation(tileCenter);
        EnsureExcavation(_map.GridTileToLocal(lowerGridUid, lowerGrid, lowerTile));

        var topLadder = Spawn(LadderProto, tileCenter);
        var bottomLadder = Spawn(LadderProto, _map.GridTileToLocal(lowerGridUid, lowerGrid, lowerTile));
        if (TryComp<DHZLadderComponent>(topLadder, out var topComp))
            topComp.Linked = bottomLadder;
        if (TryComp<DHZLadderComponent>(bottomLadder, out var bottomComp))
            bottomComp.Linked = topLadder;

        if (_zLevels.TryGetLevel(map, out var level))
            _zLadders.RefreshStack(level.Stack);

        return true;
    }

    private void EnsureExcavation(EntityCoordinates coordinates)
    {
        if (_transform.GetGrid(coordinates) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var tile = _map.TileIndicesFor(gridUid, grid, coordinates);
        if (ExcavationAt(gridUid, grid, tile) != null)
            return;

        var excavation = Spawn(ExcavationProto, _map.GridTileToLocal(gridUid, grid, tile));
        var xform = Transform(excavation);
        if (!xform.Anchored)
            _transform.AnchorEntity((excavation, xform));
    }

    #endregion

    #region Подпорки

    private void OnSupportKitAfterInteract(Entity<DHMiningSupportKitComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        var coords = args.Target != null ? Transform(args.Target.Value).Coordinates : args.ClickLocation;
        if (!CanDeploySupport(coords, args.User, out var tileCenter))
            return;

        args.Handled = true;
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.DeployTime,
                new DHMiningSupportDeployDoAfterEvent(GetNetCoordinates(tileCenter)), ent, used: ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            }))
        {
            return;
        }

        _popup.PopupEntity(Loc.GetString("dh-dig-support-deploying"), args.User, args.User);
    }

    private void OnSupportDeploy(Entity<DHMiningSupportKitComponent> ent, ref DHMiningSupportDeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || TerminatingOrDeleted(ent))
            return;

        args.Handled = true;
        var tileCenter = GetCoordinates(args.Coordinates);
        if (!CanDeploySupport(tileCenter, args.User, out tileCenter))
            return;

        var support = Spawn(ent.Comp.Deployed, tileCenter);
        var xform = Transform(support);
        if (!xform.Anchored)
            _transform.AnchorEntity((support, xform));

        if (!_stack.TryUse(ent.Owner, 1))
            QueueDel(ent);

        _popup.PopupEntity(Loc.GetString("dh-dig-support-deployed"), args.User, args.User);
        _audio.PlayPvs(DigSound, tileCenter);
    }

    private bool CanDeploySupport(EntityCoordinates coordinates, EntityUid user, out EntityCoordinates tileCenter)
    {
        tileCenter = default;
        if (_transform.GetGrid(coordinates) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var tile = _map.TileIndicesFor(gridUid, grid, coordinates);
        tileCenter = _map.GridTileToLocal(gridUid, grid, tile);

        if (ExcavationAt(gridUid, grid, tile) == null && !IsDiggableFloor(gridUid, grid, tile))
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-support-need-excavation"), user, user);
            return false;
        }

        if (SupportAt(gridUid, grid, tile) != null || RockAt(gridUid, grid, tile) != null)
        {
            _popup.PopupEntity(Loc.GetString("dh-dig-support-blocked"), user, user);
            return false;
        }

        return true;
    }

    #endregion

    #region Обвал

    private void OnExcavationMapInit(Entity<DHExcavationComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.DugAt = _timing.CurTime;
        Dirty(ent);
    }

    private void OnExcavationExamined(Entity<DHExcavationComponent> ent, ref ExaminedEvent args)
    {
        if (HasSupportNearby(ent, ent.Comp))
            args.PushMarkup(Loc.GetString("dh-dig-excavation-supported"));
        else
            args.PushMarkup(Loc.GetString("dh-dig-excavation-unsupported"));
    }

    private bool HasSupportNearby(EntityUid excavation, DHExcavationComponent comp)
    {
        var coords = _transform.GetMapCoordinates(excavation);
        foreach (var _ in _lookup.GetEntitiesInRange<DHMiningSupportComponent>(coords, comp.SupportRange,
                     LookupFlags.Static | LookupFlags.Sundries))
        {
            return true;
        }

        return false;
    }

    private void CaveIn(Entity<DHExcavationComponent, TransformComponent> ent)
    {
        var coords = ent.Comp2.Coordinates;
        var mapCoords = _transform.ToMapCoordinates(coords);
        if (ent.Comp2.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var tile = _map.TileIndicesFor(gridUid, grid, coords);

            foreach (var ladder in _lookup.GetEntitiesInRange<DHZLadderComponent>(mapCoords, 0.6f,
                         LookupFlags.Static | LookupFlags.Sundries))
            {
                QueueDel(ladder.Owner);
            }

            foreach (var support in _lookup.GetEntitiesInRange<DHMiningSupportComponent>(mapCoords, 0.6f,
                         LookupFlags.Static | LookupFlags.Sundries))
            {
                QueueDel(support.Owner);
            }

            if (RockAt(gridUid, grid, tile) == null)
            {
                var rock = Spawn(ent.Comp1.CaveInRock, _map.GridTileToLocal(gridUid, grid, tile));
                var xform = Transform(rock);
                if (!xform.Anchored)
                    _transform.AnchorEntity((rock, xform));
            }
        }

        _audio.PlayPvs(CaveInSound, coords);
        _popup.PopupCoordinates(Loc.GetString("dh-dig-cave-in"), coords, PopupType.MediumCaution);
        QueueDel(ent.Owner);
    }

    #endregion

    #region Тайлы / поиск

    private bool IsDiggableFloor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return false;

        var def = (ContentTileDefinition) _tileDef[tileRef.Tile.TypeId];
        return def.ID == "DHFloorDiggableRock";
    }

    private EntityUid? RockAt(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DHDiggableRockComponent>(uid))
                return uid;
        }

        return null;
    }

    private EntityUid? ExcavationAt(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DHExcavationComponent>(uid))
                return uid;
        }

        return null;
    }

    private EntityUid? SupportAt(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DHMiningSupportComponent>(uid))
                return uid;
        }

        return null;
    }

    private bool HasLadderNear(MapCoordinates coordinates)
    {
        foreach (var _ in _lookup.GetEntitiesInRange<DHZLadderComponent>(coordinates, 0.6f,
                     LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate))
        {
            return true;
        }

        return false;
    }

    #endregion
}
