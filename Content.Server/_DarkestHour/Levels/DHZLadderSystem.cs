using Content.Shared._DarkestHour.Levels;
using System.Linq;
using System.Numerics;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Levels;

/// <summary>
/// Универсальная лестница (решение автора 2026-11-27): вместо лестничных маршей, проёмов, отдельных «лестниц наверх»
/// и «люков вниз» — одна лестница в одной точке на каждом уровне. Куда она ведёт, видно по соседям: лестница в той же
/// точке уровнем выше — можно подняться, уровнем ниже — спуститься. Спрайт (RMC-14) — по соединениям: низ, сквозная,
/// верх с проёмом.
/// </summary>
public sealed partial class DHZLadderSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _zTransit = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;

    private static readonly SoundSpecifier ClimbSound = new SoundCollectionSpecifier("FootstepCatwalk");

    /// <summary>Насколько точно лестница на соседнем уровне должна стоять над/под этой.</summary>
    private const float MatchRange = 0.6f;

    /// <summary>
    /// Лестницы на кораблях (авианосец, челнок) переезжают между картами вместе с гридом — их спрайты изредка
    /// пересчитываются по соседям.
    /// </summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(10);

    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHZLadderComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DHZLadderComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<DHZLadderComponent, InteractHandEvent>(OnInteract);
        SubscribeLocalEvent<DHZLadderComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<DHZLadderComponent, DHZLadderDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<DHZLadderComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DHZLadderKitComponent, AfterInteractEvent>(OnKitAfterInteract);
        SubscribeLocalEvent<DHZLadderKitComponent, DHZLadderDeployDoAfterEvent>(OnKitDeploy);
        SubscribeLocalEvent<DHZLadderComponent, DHZLadderFoldDoAfterEvent>(OnFold);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + RefreshInterval;
        var query = EntityQueryEnumerator<DHZLadderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            // Только на подвижных гридах (у корабля есть физика); лестницы городов и бункеров не меняются.
            if (xform.GridUid is { } grid && grid != xform.MapUid && HasComp<Content.Shared.Shuttles.Components.ShuttleComponent>(grid) ||
                xform.GridUid is { } deck && HasComp<Content.Server._DarkestHour.Carrier.DHCarrierDeckComponent>(deck))
            {
                UpdateVisuals(uid);
            }
        }
    }

    #region Соединения

    /// <summary>Лестница в той же точке на уровень выше (+1) или ниже (−1).</summary>
    public EntityUid? Neighbour(EntityUid ladder, int step, EntityUid? ignore = null)
    {
        var here = _transform.GetMapCoordinates(ladder);
        var map = _map.GetMapOrInvalid(here.MapId);
        if (!_z.TryGetAdjacentMap(map, step, out var adjacent))
            return null;

        // Лестница из набора: второй конец — у края на соседнем уровне.
        if (TryComp<DHZLadderComponent>(ladder, out var comp) && comp.Linked is { } linked && linked != ignore &&
            !TerminatingOrDeleted(linked) && Transform(linked).MapUid == adjacent)
        {
            return linked;
        }

        var there = new MapCoordinates(here.Position, Transform(adjacent).MapID);
        foreach (var other in _lookup.GetEntitiesInRange<DHZLadderComponent>(there, MatchRange,
                     LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate))
        {
            if (other.Owner != ladder && other.Owner != ignore)
                return other.Owner;
        }

        return null;
    }

    private void UpdateVisuals(EntityUid ladder, EntityUid? ignore = null)
    {
        var up = Neighbour(ladder, 1, ignore) != null;
        var down = Neighbour(ladder, -1, ignore) != null;
        var state = up && down ? DHZLadderConnections.Both
            : up ? DHZLadderConnections.Up
            : down ? DHZLadderConnections.Down
            : DHZLadderConnections.None;
        _appearance.SetData(ladder, DHZLadderVisuals.Connections, state);
    }

    public void RefreshStack(int stack)
    {
        var ladders = AllEntityQuery<DHZLadderComponent, TransformComponent>();
        while (ladders.MoveNext(out var uid, out _, out var xform))
        {
            if (_z.TryGetLevel(xform.MapUid, out var level) && level.Stack == stack)
                UpdateVisuals(uid);
        }
    }

    /// <summary>Уровни грузятся по очереди: появившаяся лестница обновляет и себя, и соседей.</summary>
    private void OnMapInit(Entity<DHZLadderComponent> ent, ref MapInitEvent args)
    {
        UpdateVisuals(ent);
        if (Neighbour(ent, 1) is { } above)
            UpdateVisuals(above);
        if (Neighbour(ent, -1) is { } below)
            UpdateVisuals(below);
    }

    private void OnShutdown(Entity<DHZLadderComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(Transform(ent).MapUid))
            return;

        // Сломали лестницу — соседи перестают к ней вести.
        if (Neighbour(ent, 1) is { } above)
            UpdateVisuals(above, ent);
        if (Neighbour(ent, -1) is { } below)
            UpdateVisuals(below, ent);
    }

    /// <summary>Куда встаёт поднявшийся/спустившийся: на лестницу соседнего уровня, если там можно стоять.</summary>
    public MapCoordinates? Destination(EntityUid ladder, int step)
    {
        if (!TryComp<DHZLadderComponent>(ladder, out var comp) || !Allows(comp, step))
            return null;

        if (Neighbour(ladder, step) is { } other)
        {
            var to = _transform.GetMapCoordinates(other);
            if (_zTransit.CanStand(to))
                return to;
        }

        // Универсальная: в ту же точку соседнего уровня, если там есть на чём стоять.
        if (!comp.Universal)
            return null;

        var here = _transform.GetMapCoordinates(ladder);
        if (!_z.TryGetAdjacentMap(_map.GetMapOrInvalid(here.MapId), step, out var adjacent))
            return null;

        return Landing(here, Transform(adjacent).MapID);
    }

    /// <summary>
    /// Где встать на соседнем уровне у универсальной лестницы: в той же точке, а если там стена (лестница на стене,
    /// спуск с крыши над стеной) — на соседней свободной клетке, сначала с открытой стороны (где на своём уровне
    /// нет пола — снаружи у края крыши).
    /// </summary>
    private MapCoordinates? Landing(MapCoordinates here, MapId target)
    {
        var same = new MapCoordinates(here.Position, target);
        if (_zTransit.CanStand(same) && !IsBlocked(same))
            return same;

        MapCoordinates? fallback = null;
        foreach (var offset in new[] { new Vector2(0, -1), new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1) })
        {
            var point = new MapCoordinates(here.Position + offset, target);
            if (!_zTransit.CanStand(point) || IsBlocked(point))
                continue;

            if (!_z.HasFloor(new MapCoordinates(here.Position + offset, here.MapId)))
                return point;

            fallback ??= point;
        }

        return fallback;
    }

    private static bool Allows(DHZLadderComponent comp, int step)
    {
        return step > 0 ? comp.CanUp : step < 0 && comp.CanDown;
    }

    /// <summary>
    /// Ведёт ли лестница в эту сторону (для действий): обычная — есть пара; универсальная — есть соседний уровень
    /// (смотреть туда можно, даже если встать негде).
    /// </summary>
    private bool Leads(Entity<DHZLadderComponent> ent, int step)
    {
        if (!Allows(ent.Comp, step))
            return false;

        if (!ent.Comp.Universal)
            return Neighbour(ent, step) != null;

        var here = _transform.GetMapCoordinates(ent);
        return _z.TryGetAdjacentMap(_map.GetMapOrInvalid(here.MapId), step, out _);
    }

    #endregion

    #region Deployable ladder kits

    private void OnKitAfterInteract(Entity<DHZLadderKitComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        args.Handled = true;
        var clicked = _transform.ToMapCoordinates(args.ClickLocation);
        if (!TryGetKitPlacement(clicked, args.User, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("dh-zladder-kit-blocked"), ent, args.User, PopupType.SmallCaution);
            return;
        }

        var coordinates = GetNetCoordinates(_transform.ToCoordinates(clicked));
        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.DeployTime,
                new DHZLadderDeployDoAfterEvent(coordinates), ent, used: ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            }))
        {
            _popup.PopupEntity(Loc.GetString("dh-zladder-kit-deploying"), ent, args.User);
        }
    }

    private void OnKitDeploy(Entity<DHZLadderKitComponent> ent, ref DHZLadderDeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var clicked = _transform.ToMapCoordinates(GetCoordinates(args.Coordinates));
        if (!TryDeploy(ent, clicked, args.User))
        {
            _popup.PopupEntity(Loc.GetString("dh-zladder-kit-blocked"), ent, args.User, PopupType.SmallCaution);
            return;
        }

        _popup.PopupEntity(Loc.GetString("dh-zladder-kit-deployed"), args.User, args.User, PopupType.Medium);
    }

    /// <summary>
    /// Ставит лестницу из набора: нижний и верхний концы на соседних уровнях. Вверх — к краю пола уровня выше
    /// (над самой точкой должно быть открыто, сквозь потолок нельзя); вниз — с края в открытый проём. Под землю
    /// (ниже уровня 0) набором не спуститься.
    /// </summary>
    public bool TryDeploy(Entity<DHZLadderKitComponent> kit, MapCoordinates clicked, EntityUid? user = null)
    {
        if (!TryGetKitPlacement(clicked, user, out var here, out var there))
            return false;

        var first = Spawn(kit.Comp.Deployed, here);
        var second = Spawn(kit.Comp.Deployed, there);
        var folds = MetaData(kit).EntityPrototype?.ID is { } id ? new EntProtoId(id) : (EntProtoId?) null;
        if (TryComp<DHZLadderComponent>(first, out var firstComp))
        {
            firstComp.Linked = second;
            firstComp.FoldsInto = folds;
        }

        if (TryComp<DHZLadderComponent>(second, out var secondComp))
        {
            secondComp.Linked = first;
            secondComp.FoldsInto = folds;
        }

        UpdateVisuals(first);
        UpdateVisuals(second);
        QueueDel(kit);
        return true;
    }

    private bool TryGetKitPlacement(MapCoordinates clicked, EntityUid? user, out MapCoordinates here,
        out MapCoordinates there)
    {
        here = default;
        there = default;
        var map = _map.GetMapOrInvalid(clicked.MapId);
        if (!_z.TryGetLevel(map, out _) || Snap(clicked) is not { } snapped)
            return false;

        here = snapped;
        if (!_zTransit.CanStand(here) || IsBlocked(here) || HasLadderAt(here))
            return false;

        // Сначала сторона, куда смотрит ставящий (лестницу приставляют к стене перед собой).
        var facing = user != null ? here.Position - _transform.GetMapCoordinates(user.Value).Position : Vector2.Zero;
        var offsets = new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) }
            .OrderByDescending(o => Vector2.Dot(o, facing)).ToArray();

        // Вверх: над точкой открыто, рядом на уровне выше — край пола.
        if (_z.TryGetAdjacentMap(map, 1, out var upper))
        {
            var upperId = Transform(upper).MapID;
            if (!_z.HasFloor(new MapCoordinates(here.Position, upperId)))
            {
                foreach (var offset in offsets)
                {
                    if (Snap(new MapCoordinates(here.Position + offset, upperId)) is not { } top ||
                        !_z.HasFloor(top) || IsBlocked(top) || HasLadderAt(top))
                    {
                        continue;
                    }

                    there = top;
                    return true;
                }
            }
        }

        // Вниз: рядом на своём уровне пустота (край крыши, проём), под ней есть где встать.
        if (_z.TryGetAdjacentMap(map, -1, out var lower) && _z.TryGetLevel(lower, out var lowerLevel) &&
            lowerLevel.Level >= 0)
        {
            var lowerId = Transform(lower).MapID;
            foreach (var offset in offsets)
            {
                var edge = new MapCoordinates(here.Position + offset, here.MapId);
                if (_z.HasFloor(edge) ||
                    Snap(new MapCoordinates(edge.Position, lowerId)) is not { } bottom ||
                    !_zTransit.CanStand(bottom) || IsBlocked(bottom) || HasLadderAt(bottom))
                {
                    continue;
                }

                there = bottom;
                return true;
            }
        }

        return false;
    }

    /// <summary>Центр клетки грида в точке (null — грида нет).</summary>
    private MapCoordinates? Snap(MapCoordinates coords)
    {
        if (!_map.TryFindGridAt(coords, out var gridUid, out var grid))
            return null;

        var indices = _map.TileIndicesFor(gridUid, grid, coords);
        return new MapCoordinates(_map.GridTileToWorldPos(gridUid, grid, indices), coords.MapId);
    }

    private bool HasLadderAt(MapCoordinates coordinates)
    {
        foreach (var ladder in _lookup.GetEntitiesInRange<DHZLadderComponent>(coordinates, MatchRange,
                     LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate))
        {
            return true;
        }

        return false;
    }

    private bool IsBlocked(MapCoordinates coordinates)
    {
        if (!_map.TryFindGridAt(coordinates, out var gridUid, out var grid))
            return false;

        var indices = _map.TileIndicesFor(gridUid, grid, coordinates);
        return _turf.IsTileBlocked(gridUid, indices,
            CollisionGroup.Impassable | CollisionGroup.MidImpassable, grid);
    }

    #endregion

    #region Подъём и спуск

    private void OnInteract(Entity<DHZLadderComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        // Клик — наверх, если есть куда; иначе вниз. Обе стороны — в альтернативных действиях.
        var step = Destination(ent, 1) != null ? 1 : Destination(ent, -1) != null ? -1 : 0;
        if (step == 0)
        {
            _popup.PopupEntity(Loc.GetString("dh-ladder-blocked"), ent, args.User);
            return;
        }

        StartClimb(ent, args.User, step);
    }

    public void StartClimb(Entity<DHZLadderComponent> ent, EntityUid user, int step)
    {
        if (Destination(ent, step) == null)
        {
            _popup.PopupEntity(Loc.GetString("dh-ladder-blocked"), ent, user);
            return;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Delay,
            new DHZLadderDoAfterEvent(step), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            BlockDuplicate = true,
        });

        if (started)
        {
            _popup.PopupEntity(Loc.GetString(step < 0 ? "dh-ladder-start-down" : "dh-ladder-start-up",
                ("user", user)), ent, PopupType.Small);
        }
    }

    private void OnDoAfter(Entity<DHZLadderComponent> ent, ref DHZLadderDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || Destination(ent, args.Step) is not { } destination)
            return;

        args.Handled = true;
        var user = args.User;

        if (TryComp<DHZViewerComponent>(user, out var viewer))
            _zTransit.StopViewing((user, viewer), false);

        // Раненого, которого тащишь, берёшь с собой.
        _audio.PlayPvs(ClimbSound, ent);
        _zTransit.MoveTo(user, destination);
        _audio.PlayPvs(ClimbSound, user);
        _popup.PopupEntity(Loc.GetString(args.Step < 0 ? "dh-ladder-arrived-down" : "dh-ladder-arrived-up",
            ("user", user)), user, PopupType.Small);
    }

    private void OnVerbs(Entity<DHZLadderComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (ent.Comp.FoldsInto != null)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-zladder-verb-fold"),
                Priority = 0,
                Act = () => StartFold(ent, user),
            });
        }

        var viewer = CompOrNull<DHZViewerComponent>(user);
        foreach (var step in new[] { 1, -1 })
        {
            if (!Leads(ent, step))
                continue;

            var s = step;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString(s > 0 ? "dh-zladder-verb-up" : "dh-zladder-verb-down"),
                Icon = new SpriteSpecifier.Texture(new ResPath(s > 0
                    ? "/Textures/Interface/VerbIcons/eject.svg.192dpi.png"
                    : "/Textures/Interface/VerbIcons/insert.svg.192dpi.png")),
                Priority = s > 0 ? 3 : 2,
                Act = () => StartClimb(ent, user, s),
            });

            if (viewer == null)
                continue;

            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString(s > 0 ? "dh-zladder-verb-look-up" : "dh-zladder-verb-look-down"),
                Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_DarkestHour/Interface/Actions/zlevels.rsi"),
                    s > 0 ? "look_up" : "look_down"),
                Priority = 1,
                Act = () => _zTransit.Look((user, viewer), s),
            });
        }
    }

    private void StartFold(Entity<DHZLadderComponent> ent, EntityUid user)
    {
        if (_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.FoldTime,
                new DHZLadderFoldDoAfterEvent(), ent, target: ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
                BlockDuplicate = true,
            }))
        {
            _popup.PopupEntity(Loc.GetString("dh-zladder-folding"), ent, user);
        }
    }

    /// <summary>Сложить лестницу из набора: убираются оба конца, набор — в руки.</summary>
    private void OnFold(Entity<DHZLadderComponent> ent, ref DHZLadderFoldDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.FoldsInto is not { } kit)
            return;

        args.Handled = true;
        if (ent.Comp.Linked is { } linked && !TerminatingOrDeleted(linked))
            QueueDel(linked);

        var folded = Spawn(kit, _transform.GetMapCoordinates(args.User));
        _hands.PickupOrDrop(args.User, folded);
        QueueDel(ent);
        _popup.PopupEntity(Loc.GetString("dh-zladder-folded"), args.User, args.User);
    }

    private void OnExamined(Entity<DHZLadderComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        foreach (var step in new[] { 1, -1 })
        {
            if (Destination(ent, step) is not { } there || !_z.TryGetLevel(there.MapId, out var level))
                continue;

            args.PushMarkup(Loc.GetString(step > 0 ? "dh-ladder-examine-up" : "dh-ladder-examine-down",
                ("where", FormattedMessage.EscapeText(DHZTransitSystem.LevelName(level.Level)))));
        }
    }

    #endregion
}
