using System.Numerics;
using Content.Server._DarkestHour.Medical.Trauma;
using Content.Server.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Levels;

/// <summary>
/// Z-уровни на сервере: падение с края (нет пола — летишь до первого пола внизу, урон за каждый этаж), взгляд на
/// соседние уровни (кнопки «Посмотреть вверх/вниз»: камера на том уровне, которая идёт следом за бойцом) и пролом
/// крыши ударом с орбиты. Переходы — лестницы (<see cref="DHZLadderSystem"/>), люки и лифты.
/// </summary>
public sealed partial class DHZTransitSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private Content.Server.Atmos.EntitySystems.AtmosphereSystem _atmos = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private Content.Shared._DarkestHour.Clothing.ModularArmor.DHExoskeletonSystem _exo = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHTraumaSystem _trauma = default!;
    [Dependency] private ViewSubscriberSystem _view = default!;
    [Dependency] private DHZLevelSystem _z = default!;

    private const string CameraProto = "DHZLevelCamera";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly string[] FallParts = { "LegLeft", "LegRight", "FootLeft", "FootRight" };
    private static readonly SoundSpecifier FallSound = new SoundPathSpecifier("/Audio/Effects/hit_kick.ogg");

    /// <summary>Урон за каждый пролетевший этаж.</summary>
    private const float FallDamagePerLevel = 20f;

    /// <summary>Насколько близко к лестнице/люку/проёму надо стоять, чтобы посмотреть через него.</summary>
    private const float PassageLookRange = 1.6f;

    private static readonly TimeSpan FallInterval = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan ViewInterval = TimeSpan.FromSeconds(0.25);
    private TimeSpan _nextFall;
    private TimeSpan _nextView;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHZViewerComponent, MapInitEvent>(OnViewerMapInit);
        SubscribeLocalEvent<DHZViewerComponent, ComponentShutdown>(OnViewerShutdown);
        SubscribeLocalEvent<DHZViewerComponent, MobStateChangedEvent>(OnViewerMobState);
        SubscribeLocalEvent<DHZViewerComponent, DHLookUpActionEvent>(OnLookUp);
        SubscribeLocalEvent<DHZViewerComponent, DHLookDownActionEvent>(OnLookDown);
        SubscribeLocalEvent<DHZViewerComponent, DHAimDownActionEvent>(OnAimDown);
        SubscribeLocalEvent<DHZCameraComponent, ComponentShutdown>(OnCameraShutdown);

        SubscribeLocalEvent<DHZGhostMoverComponent, MapInitEvent>(OnGhostMapInit);
        SubscribeLocalEvent<DHZGhostMoverComponent, DHGhostLevelUpActionEvent>(OnGhostUp);
        SubscribeLocalEvent<DHZGhostMoverComponent, DHGhostLevelDownActionEvent>(OnGhostDown);

        SubscribeLocalEvent<GridInitializeEvent>(OnZGridAtmosInit);
        SubscribeLocalEvent<MapComponent, MapAtmosphereChangedEvent>(OnMapAtmosphereChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        FollowViewers();

        if (now >= _nextFall)
        {
            _nextFall = now + FallInterval;
            UpdateFalling();
        }

        if (now >= _nextView)
        {
            _nextView = now + ViewInterval;
            UpdateViewers();
        }
    }

    #region Перемещение между уровнями

    /// <summary>Переносит сущность (и того, кого она тащит) в точку на другом уровне.</summary>
    public void MoveTo(EntityUid uid, MapCoordinates destination)
    {
        EntityUid? pulled = TryComp<PullerComponent>(uid, out var puller) ? puller.Pulling : null;

        _transform.SetMapCoordinates(uid, destination);
        if (pulled != null && Exists(pulled))
            _transform.SetMapCoordinates(pulled.Value, destination);
    }

    /// <summary>Можно ли встать в точке: есть пол (на земле — всегда).</summary>
    public bool CanStand(MapCoordinates coords)
    {
        return _z.TryGetLevel(coords.MapId, out var level) && level.Level == 0 || _z.HasFloor(coords);
    }

    #endregion

    #region Падение

    /// <summary>
    /// На этаже без пола под ногами (шагнул с края крыши, пол проломан) — падаешь до первого пола внизу.
    /// Вне гридов на картах этажей — пустота: всё, что прямо на карте, падает.
    /// </summary>
    private void UpdateFalling()
    {
        var falling = new List<(EntityUid Uid, int Level, EntityUid Map)>();
        var levels = AllEntityQuery<DHZLevelComponent, TransformComponent>();
        while (levels.MoveNext(out var mapUid, out var level, out var mapXform))
        {
            if (level.Level <= 0)
                continue;

            var children = mapXform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (ShouldFall(child))
                    falling.Add((child, level.Level, mapUid));
            }
        }

        foreach (var (uid, level, map) in falling)
        {
            Fall(uid, level, map);
        }
    }

    private bool ShouldFall(EntityUid uid)
    {
        if (HasComp<MapGridComponent>(uid) || HasComp<DHZCameraComponent>(uid) || HasComp<ProjectileComponent>(uid) ||
            HasComp<ThrownItemComponent>(uid))
        {
            return false;
        }

        if (!HasComp<MobStateComponent>(uid) && !HasComp<ItemComponent>(uid))
            return false;

        return !Transform(uid).Anchored;
    }

    private void Fall(EntityUid uid, int fromLevel, EntityUid fromMap)
    {
        var position = _transform.GetWorldPosition(uid);
        var currentMap = fromMap;
        while (_z.TryGetAdjacentMap(currentMap, -1, out var map) &&
               _z.TryGetLevel(map, out var level) && level.Level >= 0)
        {
            currentMap = map;

            var point = new MapCoordinates(position, Transform(map).MapID);
            if (level.Level != 0 && !_z.HasFloor(point))
                continue;

            _transform.SetMapCoordinates(uid, point);
            Landed(uid, fromLevel - level.Level);
            return;
        }
    }

    private void Landed(EntityUid uid, int levels)
    {
        _audio.PlayPvs(FallSound, uid);
        if (!HasComp<MobStateComponent>(uid))
            return;

        // Гермокостюм пилота МБ-4КП гасит удар (решение автора 2026-12-03).
        var multiplier = _exo.FallDamageMultiplier(uid);
        var perPart = new DamageSpecifier(_proto.Index(Blunt), FallDamagePerLevel * levels * multiplier / FallParts.Length);
        foreach (var part in FallParts)
        {
            _trauma.SetPendingHitPart(uid, part);
            _damageable.TryChangeDamage(uid, perPart, true);
        }

        if (levels * multiplier >= 2f)
            _trauma.BreakBone(uid, "LegLeft");
        if (levels >= 4)
            _trauma.BreakBone(uid, "LegRight");

        _stun.TryKnockdown(uid, TimeSpan.FromSeconds(Math.Min(2 + levels, 8)), true);
        _popup.PopupEntity(Loc.GetString("dh-zlevel-fell", ("levels", levels)), uid, uid, PopupType.LargeCaution);
    }

    #endregion

    #region Взгляд на другой уровень

    private void OnViewerMapInit(Entity<DHZViewerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.LookUpActionEntity, ent.Comp.LookUpAction);
        // Глобальной кнопки «посмотреть вниз» больше нет — только verb на вертикальной лестнице.
        _actions.AddAction(ent.Owner, ref ent.Comp.AimDownActionEntity, ent.Comp.AimDownAction);
    }

    private void OnViewerShutdown(Entity<DHZViewerComponent> ent, ref ComponentShutdown args)
    {
        StopViewing(ent, false);
        ClearAim(ent, false);
    }

    private void OnViewerMobState(Entity<DHZViewerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
        {
            StopViewing(ent, false);
            ClearAim(ent, false);
        }
    }

    private void OnCameraShutdown(Entity<DHZCameraComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<DHZViewerComponent>(ent.Comp.Viewer, out var viewer) && viewer.Camera == ent.Owner)
            StopViewing((ent.Comp.Viewer, viewer), false);
    }

    private void OnLookUp(Entity<DHZViewerComponent> ent, ref DHLookUpActionEvent args)
    {
        args.Handled = true;
        Look(ent, 1);
    }

    private void OnLookDown(Entity<DHZViewerComponent> ent, ref DHLookDownActionEvent args)
    {
        // Глобальная кнопка снята: если событие всё же пришло — требуем лестницу через Look().
        args.Handled = true;
        Look(ent, -1);
    }

    private void OnAimDown(Entity<DHZViewerComponent> ent, ref DHAimDownActionEvent args)
    {
        args.Handled = true;
        AimDown(ent);
    }

    /// <summary>
    /// Кнопка «Посмотреть вверх» (+1) или «вниз» (−1), как в Monolith — переключатель: не смотришь — смотришь на
    /// соседний уровень; смотришь в ту же сторону — глубже, если позволяет прицел, иначе перестаёшь; смотришь в другую
    /// сторону — шаг обратно (до своего уровня — перестаёшь).
    /// </summary>
    public void Look(Entity<DHZViewerComponent> ent, int step)
    {
        var mapCoords = _transform.GetMapCoordinates(ent);
        if (step is not (-1 or 1) || !_z.TryGetLevel(mapCoords.MapId, out var own))
        {
            _popup.PopupEntity(Loc.GetString("dh-zlevel-look-nothing"), ent, ent);
            return;
        }

        ClearAim(ent, false);

        var viewing = ent.Comp.Camera != null;
        var currentMap = viewing && ent.Comp.Camera is { } camera && Exists(camera)
            ? Transform(camera).MapUid
            : _map.GetMapOrInvalid(mapCoords.MapId);
        if (currentMap is not { } currentMapUid ||
            !_z.TryGetLevel(currentMapUid, out var currentLevel))
        {
            StopViewing(ent, false);
            return;
        }

        // Смотришь вверх, а уровня над тобой нет (решение автора 2026-12-03) — он создаётся пустым: небо над головой
        // (крыши, верхушки, самолёты) — тоже уровень.
        if (step > 0 && !_z.TryGetAdjacentMap(currentMapUid, 1, out _) &&
            currentLevel.Level + 1 <= DHZLevelComponent.MaxLevel)
        {
            CreateEmptyLevel(currentMapUid, currentLevel.Level + 1, out _);
        }

        if (!_z.TryGetAdjacentMap(currentMapUid, step, out var targetMap) ||
            !_z.TryGetLevel(targetMap, out var targetLevel))
        {
            var lookingFurther = viewing && Math.Sign(currentLevel.Level - own.Level) == step;
            if (lookingFurther)
            {
                StopViewing(ent, true);
                return;
            }

            _popup.PopupEntity(Loc.GetString(step > 0 ? "dh-zlevel-look-nothing-up" : "dh-zlevel-look-nothing-down"),
                ent, ent);
            return;
        }

        var next = targetLevel.Level;
        if (next == own.Level)
        {
            StopViewing(ent, true);
            return;
        }

        // Уже смотришь в эту сторону: глубже, только если хватает прицела, иначе — переключатель выключается.
        var further = viewing && Math.Sign(currentLevel.Level - own.Level) == step;
        var depth = Math.Abs(targetLevel.Level - own.Level);
        var up = next > own.Level;

        if (!CanLook(ent, mapCoords, own, up, depth, out var reason))
        {
            if (further)
            {
                StopViewing(ent, true);
                return;
            }

            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return;
        }

        StartViewing(ent, targetMap, next, mapCoords.Position);
    }

    /// <summary>Боевое наведение вниз без переноса глаза (через проёмы).</summary>
    public void AimDown(Entity<DHZViewerComponent> ent)
    {
        var mapCoords = _transform.GetMapCoordinates(ent);
        if (!_z.TryGetLevel(mapCoords.MapId, out var own))
        {
            _popup.PopupEntity(Loc.GetString("dh-zlevel-look-nothing"), ent, ent);
            return;
        }

        StopViewing(ent, false);

        if (ent.Comp.AimLevel is { } current)
        {
            var nextDepth = own.Level - current + 1;
            if (nextDepth <= _z.SightDepth(ent) &&
                _z.LevelMap(own.Stack, own.Level - nextDepth) is { } deeperMap &&
                _z.TryGetLevel(deeperMap, out var deeper))
            {
                ent.Comp.AimLevel = deeper.Level;
                Dirty(ent);
                _popup.PopupEntity(Loc.GetString("dh-zlevel-aim-start", ("level", LevelName(deeper.Level))), ent, ent);
                return;
            }

            ClearAim(ent, true);
            return;
        }

        if (_z.LevelMap(own.Stack, own.Level - 1) is not { } below || !_z.TryGetLevel(below, out var belowLevel))
        {
            _popup.PopupEntity(Loc.GetString("dh-zlevel-look-nothing-down"), ent, ent);
            return;
        }

        ent.Comp.AimLevel = belowLevel.Level;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("dh-zlevel-aim-start", ("level", LevelName(belowLevel.Level))), ent, ent);
    }

    public void ClearAim(Entity<DHZViewerComponent> ent, bool notify)
    {
        if (ent.Comp.AimLevel == null)
            return;

        ent.Comp.AimLevel = null;
        if (!TerminatingOrDeleted(ent) && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            Dirty(ent);

        if (notify)
            _popup.PopupEntity(Loc.GetString("dh-zlevel-aim-stop"), ent, ent);
    }

    /// <summary>
    /// Через лестницу, люк, проём или лифт рядом — на соседний уровень. С края (рядом нет пола) — вниз, под открытым
    /// небом — вверх, на 1 уровень, а с прицелом в двух руках — на глубину прицела.
    /// </summary>
    private bool CanLook(EntityUid user, MapCoordinates at, DHZLevelComponent own, bool up, int depth, out string reason)
    {
        reason = "dh-zlevel-look-too-far";
        if (depth == 1 && NearPassage(at, up))
            return true;

        var open = up ? !_z.IsCovered(at) : NearEdge(at);
        if (!open)
        {
            reason = up ? "dh-zlevel-look-covered" : "dh-zlevel-look-no-edge";
            return false;
        }

        return depth <= _z.SightDepth(user);
    }

    private bool NearPassage(MapCoordinates at, bool up)
    {
        foreach (var uid in _lookup.GetEntitiesInRange(at, PassageLookRange, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (TryComp<DHLadderComponent>(uid, out var ladder) && ladder.Down != up ||
                HasComp<DHZLadderComponent>(uid) ||
                HasComp<DHLiftComponent>(uid))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Рядом (в клетке от бойца) нет пола — край крыши, пролом, провал.</summary>
    private bool NearEdge(MapCoordinates at)
    {
        if (!_z.TryGetLevel(at.MapId, out var level) || level.Level <= 0 && !_z.HasFloor(at))
            return false;

        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                if (!_z.HasFloor(new MapCoordinates(at.Position + new Vector2(x, y), at.MapId)))
                    return true;
            }
        }

        return false;
    }

    private void StartViewing(Entity<DHZViewerComponent> ent, EntityUid targetMap, int level, Vector2 position)
    {
        StopViewing(ent, false);

        var camera = Spawn(CameraProto, new MapCoordinates(position, Transform(targetMap).MapID));
        EnsureComp<DHZCameraComponent>(camera).Viewer = ent;

        ent.Comp.Camera = camera;
        ent.Comp.ViewLevel = level;
        Dirty(ent);

        _eye.SetTarget(ent, camera);
        if (TryComp<ActorComponent>(ent, out var actor))
            _view.AddViewSubscriber(camera, actor.PlayerSession);

        _popup.PopupEntity(Loc.GetString("dh-zlevel-look-start", ("level", LevelName(level))), ent, ent);
    }

    public void StopViewing(Entity<DHZViewerComponent> ent, bool notify)
    {
        if (ent.Comp.Camera is not { } camera)
            return;

        ent.Comp.Camera = null;
        if (!TerminatingOrDeleted(ent))
        {
            if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
                Dirty(ent);

            _eye.SetTarget(ent, null);
        }

        if (Exists(camera))
        {
            if (TryComp<ActorComponent>(ent, out var actor))
                _view.RemoveViewSubscriber(camera, actor.PlayerSession);

            if (!TerminatingOrDeleted(camera))
                QueueDel(camera);
        }

        if (notify)
            _popup.PopupEntity(Loc.GetString("dh-zlevel-look-stop"), ent, ent);
    }

    /// <summary>Камера взгляда каждый тик стоит над/под бойцом: смотреть вверх или вниз можно на ходу.</summary>
    private void FollowViewers()
    {
        var query = EntityQueryEnumerator<DHZViewerComponent, TransformComponent>();
        while (query.MoveNext(out _, out var viewer, out var xform))
        {
            if (viewer.Camera is not { } camera || TerminatingOrDeleted(camera))
                continue;

            var cameraXform = Transform(camera);
            var position = _transform.GetWorldPosition(xform);
            if ((_transform.GetWorldPosition(cameraXform) - position).LengthSquared() > 0.0001f)
                _transform.SetWorldPosition(camera, position);
        }
    }

    private void UpdateViewers()
    {
        var stop = new List<Entity<DHZViewerComponent>>();
        var query = EntityQueryEnumerator<DHZViewerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var viewer, out var xform))
        {
            if (viewer.Camera == null)
                continue;

            // Ушёл на другой уровень, зашёл под крышу (вверх) или отошёл от края (вниз), опустил прицел —
            // взгляд сбрасывается. Ходить, глядя вверх или вниз, можно (как в Monolith).
            if (!_z.TryGetLevel(xform.MapUid, out var own) || own.Level == viewer.ViewLevel ||
                _z.LevelMap(own.Stack, viewer.ViewLevel) != Transform(viewer.Camera.Value).MapUid ||
                !CanLook(uid, _transform.GetMapCoordinates(xform), own, viewer.ViewLevel > own.Level,
                    Math.Abs(viewer.ViewLevel - own.Level), out _))
            {
                stop.Add((uid, viewer));
            }
        }

        foreach (var ent in stop)
        {
            StopViewing(ent, true);
        }
    }

    public static string LevelName(int level)
    {
        return level switch
        {
            0 => Robust.Shared.Localization.Loc.GetString("dh-zlevel-name-ground"),
            > 0 => Robust.Shared.Localization.Loc.GetString("dh-zlevel-name-up", ("level", level)),
            _ => Robust.Shared.Localization.Loc.GetString("dh-zlevel-name-down", ("level", -level)),
        };
    }

    #endregion

    #region Призраки

    private void OnGhostMapInit(Entity<DHZGhostMoverComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent.Owner, ref ent.Comp.UpActionEntity, ent.Comp.UpAction);
        _actions.AddAction(ent.Owner, ref ent.Comp.DownActionEntity, ent.Comp.DownAction);
    }

    private void OnGhostUp(Entity<DHZGhostMoverComponent> ent, ref DHGhostLevelUpActionEvent args)
    {
        args.Handled = true;
        StepLevel(ent, 1);
    }

    private void OnGhostDown(Entity<DHZGhostMoverComponent> ent, ref DHGhostLevelDownActionEvent args)
    {
        args.Handled = true;
        StepLevel(ent, -1);
    }

    /// <summary>
    /// Сразу на ближайший существующий уровень выше/ниже в той же точке (призраки, админы, маппинг).
    /// </summary>
    public bool StepLevel(EntityUid uid, int step)
    {
        var at = _transform.GetMapCoordinates(uid);
        if (!_z.TryGetLevel(at.MapId, out var own))
        {
            _popup.PopupEntity(Loc.GetString("dh-zlevel-look-nothing"), uid, uid);
            return false;
        }

        if (step is not (-1 or 1))
            return false;

        if (_z.TryGetAdjacentMap(_map.GetMapOrInvalid(at.MapId), step, out var map) &&
            _z.TryGetLevel(map, out var level) &&
            level.Level >= DHZLevelComponent.MinLevel && level.Level <= DHZLevelComponent.MaxLevel)
        {
            _transform.SetMapCoordinates(uid, new MapCoordinates(at.Position, Transform(map).MapID));
            _popup.PopupEntity(Loc.GetString("dh-zlevel-moved", ("level", LevelName(level.Level))), uid, uid);
            return true;
        }

        _popup.PopupEntity(Loc.GetString(step > 0 ? "dh-zlevel-look-nothing-up" : "dh-zlevel-look-nothing-down"),
            uid, uid);
        return false;
    }

    #endregion

    #region Крыши

    /// <summary>
    /// Флаги крыши под этажами: каждый тайл пола на уровне выше земли накрывает тайлы всех уровней ниже (до земли),
    /// там нет солнца и погоды. Ставится при загрузке уровней и командой маппинга.
    /// </summary>
    public int SyncRoofs(int stack)
    {
        var levels = _z.Levels(stack);
        var set = 0;
        foreach (var (lowerMap, lowerLevel) in levels)
        {
            if (lowerLevel < 0)
                continue;

            var lowerGrids = new List<Entity<MapGridComponent>>();
            var lowerQuery = AllEntityQuery<MapGridComponent, TransformComponent>();
            while (lowerQuery.MoveNext(out var gridUid, out var grid, out var xform))
            {
                if (xform.MapUid == lowerMap)
                    lowerGrids.Add((gridUid, grid));
            }

            foreach (var (gridUid, grid) in lowerGrids)
            {
                foreach (var tile in _map.GetAllTiles(gridUid, grid))
                {
                    if (tile.Tile.IsEmpty)
                        continue;

                    var center = _map.GridTileToWorldPos(gridUid, grid, tile.GridIndices);
                    var lowerPoint = new MapCoordinates(center, Transform(lowerMap).MapID);
                    if (_z.HasRoofFlag(lowerPoint))
                        continue;

                    var covered = false;
                    foreach (var (upperMap, upperLevel) in levels)
                    {
                        if (upperLevel <= lowerLevel)
                            continue;

                        if (_z.HasFloor(new MapCoordinates(center, Transform(upperMap).MapID)))
                        {
                            covered = true;
                            break;
                        }
                    }

                    if (!covered ||
                        !_map.TryFindGridAt(lowerPoint, out var lowerGrid, out var lowerComp))
                    {
                        continue;
                    }

                    var roof = EnsureComp<RoofComponent>(lowerGrid);
                    _roof.SetRoof((lowerGrid, lowerComp, roof), _map.TileIndicesFor(lowerGrid, lowerComp, lowerPoint), true);
                    set++;
                }
            }
        }

        return set;
    }

    #endregion

    #region Новые уровни

    /// <summary>
    /// Пустой уровень над/под картой <paramref name="anyLevelMap"/> (для маппинга: построить этаж и сохранить грид).
    /// Карта без стопки становится уровнем 0 новой стопки. Тяжесть, воздух и свет — как у земли; под землёй темно.
    /// </summary>
    public EntityUid? CreateEmptyLevel(EntityUid anyLevelMap, int level, out string? error)
    {
        error = null;
        if (level < DHZLevelComponent.MinLevel || level > DHZLevelComponent.MaxLevel || level == 0)
        {
            error = "range";
            return null;
        }

        if (!_z.TryGetLevel(anyLevelMap, out var here))
        {
            here = EnsureComp<DHZLevelComponent>(anyLevelMap);
            here.Stack = _z.NewStack();
            here.Level = 0;
            Dirty(anyLevelMap, here);
        }

        if (_z.LevelMap(here.Stack, level) != null)
        {
            error = "exists";
            return null;
        }

        var ground = _z.LevelMap(here.Stack, 0) ?? anyLevelMap;
        var sourceMapId = Transform(anyLevelMap).MapID;
        var sourceReady = _map.IsInitialized(sourceMapId) && !_map.IsPaused(sourceMapId);
        // Mapping maps are paused and uninitialized. CreateMap() would map-init the new floor, so a later
        // mapinit reports "already initialized" while the floor can still sit paused.
        var map = _map.CreateMap(out var createdMapId, runMapInit: sourceReady);
        if (!sourceReady)
            _map.SetPaused(createdMapId, true);
        _meta.SetEntityName(map, level > 0
            ? Loc.GetString("dh-zlevel-map-up", ("level", level))
            : Loc.GetString("dh-zlevel-map-down", ("level", -level)));

        var comp = EnsureComp<DHZLevelComponent>(map);
        comp.Stack = here.Stack;
        comp.Level = level;
        Dirty(map, comp);
        if (!_z.InsertGeneratedMap(map))
        {
            QueueDel(map);
            Log.Error($"Failed to insert generated Z-level {level} into stack {here.Stack}: authored map links are incomplete or not ordered by height.");
            error = "network";
            return null;
        }

        var gravity = EnsureComp<Content.Shared.Gravity.GravityComponent>(map);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(map, gravity);

        CopyZMapBackdrop(ground, map, copyParallax: level > 0);
        // The mapper may be standing on a companion whose air is already set, while ground is still vacuum.
        if (anyLevelMap != ground)
            InheritBreathableAtmosphere(anyLevelMap, map);

        var light = EnsureComp<MapLightComponent>(map);
        light.AmbientLightColor = level < 0
            ? Color.FromHex("#0d0c0b")
            : TryComp<MapLightComponent>(ground, out var groundLight) ? groundLight.AmbientLightColor : Color.White;
        Dirty(map, light);

        if (level < 0)
            EnsureComp<Content.Shared._DarkestHour.HeavyGuns.DHUndergroundMapComponent>(map);

        return map;
    }

    /// <summary>
    /// Copy map atmosphere (always) and parallax (for +Z) from <paramref name="source"/> onto an existing or new
    /// stack map. Used when creating empty levels and when carrier deck maps are reused so Default/DHSky stay in sync.
    /// </summary>
    public void CopyZMapBackdrop(EntityUid source, EntityUid target, bool copyParallax)
    {
        CopyZMapAtmosphere(source, target);

        if (!copyParallax ||
            !TryComp<Content.Shared.Parallax.ParallaxComponent>(source, out var sourceParallax))
            return;

        // Already present and matching — skip Dirty (LevelAbove calls this every Sync tick).
        if (TryComp<Content.Shared.Parallax.ParallaxComponent>(target, out var existing) &&
            existing.Parallax == sourceParallax.Parallax)
            return;

        var parallax = EnsureComp<Content.Shared.Parallax.ParallaxComponent>(target);
        parallax.Parallax = sourceParallax.Parallax;
        Dirty(target, parallax);
    }

    /// <summary>
    /// Copy the source map's outside air onto a Z companion. Breathable surface air is applied even when it
    /// lives on grid outside-mixture or empty tiles instead of <see cref="MapAtmosphereComponent"/>.
    /// Space sources stay vacuum: empty tiles keep space gas and low pressure.
    /// </summary>
    private void CopyZMapAtmosphere(EntityUid source, EntityUid target)
    {
        if (!TryResolveOutsideAtmosphere(source, out var space, out var mixture))
            return;

        _atmos.SetMapAtmosphere(target, space, new GasMixture(mixture));
    }

    /// <summary>
    /// Give a mapping Z map the surface atmosphere when that surface is breathable and the Z map is still vacuum.
    /// Space Z maps are left alone.
    /// </summary>
    private void InheritBreathableAtmosphere(EntityUid source, EntityUid target)
    {
        if (source == target || MapHasBreathableAtmosphere(target))
            return;

        if (!TryResolveOutsideAtmosphere(source, out var space, out var mixture) || space)
            return;

        _atmos.SetMapAtmosphere(target, false, new GasMixture(mixture));
    }

    /// <summary>
    /// After a Z stack map-inits, copy breathable ground air onto companions that are still vacuum.
    /// Space stacks stay vacuum.
    /// </summary>
    public void InheritStackAtmosphere(int stack)
    {
        if (stack <= 0)
            return;

        var ground = _z.LevelMap(stack, 0);
        if (ground is not { } groundMap)
            return;

        foreach (var (levelMap, level) in _z.Levels(stack))
        {
            if (level != 0)
                InheritBreathableAtmosphere(groundMap, levelMap);
        }
    }

    private void OnZGridAtmosInit(GridInitializeEvent ev)
    {
        if (Transform(ev.EntityUid).MapUid is { } map)
            InheritStackAtmosphere(map);
    }

    private void OnMapAtmosphereChanged(Entity<MapComponent> ent, ref MapAtmosphereChangedEvent args)
    {
        if (!_z.TryGetLevel(ent.Owner, out var level) || level.Level != 0)
            return;

        if (!TryResolveOutsideAtmosphere(ent.Owner, out var space, out _) || space)
            return;

        foreach (var (levelMap, _) in _z.Levels(level.Stack))
        {
            if (levelMap != ent.Owner)
                InheritBreathableAtmosphere(ent.Owner, levelMap);
        }
    }

    private void InheritStackAtmosphere(EntityUid map)
    {
        if (!_z.TryGetLevel(map, out var level) || level.Level == 0)
            return;

        var ground = _z.LevelMap(level.Stack, 0);
        if (ground is { } groundMap)
            InheritBreathableAtmosphere(groundMap, map);
    }

    private bool MapHasBreathableAtmosphere(EntityUid map)
    {
        return TryComp<MapAtmosphereComponent>(map, out var air) &&
               !air.Space &&
               air.Mixture.Pressure > Atmospherics.WarningLowPressure;
    }

    /// <summary>
    /// Outside air for a map: explicit non-space <see cref="MapAtmosphereComponent"/>, otherwise breathable
    /// grid-outside or empty-tile air. Space maps resolve to space gas.
    /// </summary>
    private bool TryResolveOutsideAtmosphere(EntityUid source, out bool space, out GasMixture mixture)
    {
        space = true;
        mixture = GasMixture.SpaceGas;

        if (TryComp<MapAtmosphereComponent>(source, out var air) && !air.Space)
        {
            space = false;
            mixture = air.Mixture;
            return true;
        }

        // Space maps keep vacuum unless a grid already carries breathable outside air.
        // Empty-tile sampling is only for maps with no MapAtmosphere, and only at inherit time.
        if (TryGetBreathableGridOutside(source, out mixture))
        {
            space = false;
            return true;
        }

        if (air == null && TrySampleBreathableEmptyTile(source, out mixture))
        {
            space = false;
            return true;
        }

        if (TryComp(source, out air) && air.Space)
        {
            space = true;
            mixture = air.Mixture;
            return true;
        }

        return false;
    }

    private bool TryGetBreathableGridOutside(EntityUid source, out GasMixture mixture)
    {
        mixture = GasMixture.SpaceGas;
        var query = AllEntityQuery<DHGridMapAtmosphereComponent, TransformComponent>();
        while (query.MoveNext(out _, out var outside, out var xform))
        {
            if (xform.MapUid != source || outside.Mixture is not { } gridAir)
                continue;

            if (gridAir.Pressure <= Atmospherics.WarningLowPressure)
                continue;

            mixture = gridAir;
            return true;
        }

        return false;
    }

    private bool TrySampleBreathableEmptyTile(EntityUid source, out GasMixture mixture)
    {
        mixture = GasMixture.SpaceGas;
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var gridUid, out var grid, out var xform))
        {
            if (xform.MapUid != source)
                continue;

            foreach (var tile in _map.GetAllTiles(gridUid, grid))
            {
                if (!tile.Tile.IsEmpty)
                    continue;

                var sampled = _atmos.GetTileMixture(gridUid, source, tile.GridIndices, excite: false);
                if (sampled == null || sampled.Pressure <= Atmospherics.WarningLowPressure)
                    continue;

                mixture = sampled;
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Пролом крыши

    /// <summary>
    /// Удар с орбиты пришёлся в крышу: пол верхнего уровня в радиусе проломлен (всё незакреплённое на нём падает вниз,
    /// закреплённое рушится), флаги крыши под проломом снимаются на всех уровнях ниже.
    /// </summary>
    public void BreakRoof(MapCoordinates center, float radius)
    {
        var box = Box2.CenteredAround(center.Position, new Vector2(radius * 2f));
        var circle = new Circle(center.Position, radius);

        if (_z.TryGetLevel(center.MapId, out var level) && level.Level > 0)
        {
            // Сначала — всё, что стоит на проломе.
            var onRoof = new List<EntityUid>();
            foreach (var uid in _lookup.GetEntitiesIntersecting(center.MapId, box, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries))
            {
                if (HasComp<MapGridComponent>(uid) || Vector2.Distance(_transform.GetWorldPosition(uid), center.Position) > radius)
                    continue;

                onRoof.Add(uid);
            }

            var grids = new List<Entity<MapGridComponent>>();
            _map.FindGridsIntersecting(center.MapId, box, ref grids);
            foreach (var grid in grids)
            {
                var tiles = new List<(Vector2i, Robust.Shared.Map.Tile)>();
                foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, circle, ignoreEmpty: true))
                {
                    tiles.Add((tile.GridIndices, Robust.Shared.Map.Tile.Empty));
                }

                _map.SetTiles(grid.Owner, grid.Comp, tiles);
            }

            foreach (var uid in onRoof)
            {
                if (TerminatingOrDeleted(uid))
                    continue;

                if (Transform(uid).Anchored)
                    QueueDel(uid);
                else
                    Fall(uid, level.Level, _map.GetMapOrInvalid(center.MapId));
            }

            foreach (var (map, lvl) in _z.Levels(level.Stack))
            {
                if (lvl < level.Level)
                    ClearRoofFlags(new MapCoordinates(center.Position, Transform(map).MapID), radius);
            }

            return;
        }

        ClearRoofFlags(center, radius);
    }

    /// <summary>Снимает флаг крыши с тайлов грида в радиусе.</summary>
    public void ClearRoofFlags(MapCoordinates center, float radius)
    {
        var box = Box2.CenteredAround(center.Position, new Vector2(radius * 2f));
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(center.MapId, box, ref grids);
        foreach (var grid in grids)
        {
            if (!TryComp<RoofComponent>(grid, out var roof))
                continue;

            foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, new Circle(center.Position, radius), ignoreEmpty: false))
            {
                _roof.SetRoof((grid.Owner, grid.Comp, roof), tile.GridIndices, false);
            }
        }
    }

    #endregion
}
