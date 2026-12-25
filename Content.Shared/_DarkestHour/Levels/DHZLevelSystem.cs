using System.Numerics;
using System.Linq;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;

namespace Content.Shared._DarkestHour.Levels;

/// <summary>
/// Общие правила Z-уровней: какая карта на каком уровне, есть ли пол в точке, крыша над головой (свой флаг крыши
/// грида или пол уровнем выше), куда падает снаряд сверху (на самый верхний пол в точке), выстрелы между уровнями.
/// </summary>
public sealed partial class DHZLevelSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    /// <summary>Насколько дальше края выносится пуля, вылетающая на другом уровне (чтобы не бить в стену под ногами).</summary>
    private const float CrossLevelMuzzle = 1.2f;
    private const int MaxOpeningLosChecks = 24;

    /// <summary>Рядом с вертикальной лестницей/люком (не ступени, не лифт) — для look вниз и обхода пола у шахты.</summary>
    public const float VerticalLadderRange = 1.6f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHZViewerComponent, DHCrossLevelShotEvent>(OnCrossLevelShot);
        SubscribeLocalEvent<DHZLevelComponent, ComponentStartup>(OnLevelStartup);
        SubscribeLocalEvent<DHZLevelComponent, ComponentShutdown>(OnLevelShutdown);
    }

    #region Стопка

    public bool TryGetLevel(EntityUid? map, out DHZLevelComponent level)
    {
        level = default!;
        if (map == null || !TryComp(map, out DHZLevelComponent? comp))
            return false;

        level = comp;
        return true;
    }

    public bool TryGetLevel(MapId mapId, out DHZLevelComponent level)
    {
        return TryGetLevel(_map.GetMapOrInvalid(mapId), out level);
    }

    /// <summary>Карта уровня <paramref name="level"/> стопки <paramref name="stack"/>.</summary>
    public EntityUid? LevelMap(int stack, int level)
    {
        // Mapping maps stay paused; default queries skip them and drop those levels from the stack.
        var query = AllEntityQuery<DHZLevelComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Stack == stack && comp.Level == level)
                return uid;
        }

        return null;
    }

    /// <summary>Все уровни стопки по возрастанию.</summary>
    public List<(EntityUid Map, int Level)> Levels(int stack)
    {
        var result = new List<(EntityUid, int)>();
        var query = AllEntityQuery<DHZLevelComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Stack == stack)
                result.Add((uid, comp.Level));
        }

        result.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        return result;
    }

    /// <summary>
    /// Rebuild runtime adjacency. Keyed maps use their serialized neighbor keys; legacy stacks are ordered by height.
    /// </summary>
    public void RebuildMapLinks(int stack, EntityUid? excluded = null)
    {
        if (stack <= 0)
            return;

        var maps = Levels(stack);
        if (excluded is { } excludedMap)
            maps.RemoveAll(entry => entry.Map == excludedMap);

        var explicitLinks = maps.Any(entry =>
            TryComp(entry.Map, out DHZLevelComponent? level) && level != null &&
            (!string.IsNullOrWhiteSpace(level.MapKey) ||
             !string.IsNullOrWhiteSpace(level.MapAboveKey) ||
             !string.IsNullOrWhiteSpace(level.MapBelowKey)));
        if (explicitLinks)
        {
            RebuildExplicitMapLinks(maps);
            return;
        }

        for (var i = 0; i < maps.Count; i++)
        {
            var (map, _) = maps[i];
            if (!TryComp(map, out DHZLevelComponent? level))
                continue;

            var below = i > 0 ? maps[i - 1].Map : (EntityUid?) null;
            var above = i + 1 < maps.Count ? maps[i + 1].Map : (EntityUid?) null;
            if (level.MapBelow == below && level.MapAbove == above)
                continue;

            level.MapBelow = below;
            level.MapAbove = above;
            Dirty(map, level);
        }
    }

    private void RebuildExplicitMapLinks(List<(EntityUid Map, int Level)> maps)
    {
        var keyedMaps = new Dictionary<string, EntityUid>(StringComparer.Ordinal);
        var ambiguousKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (map, _) in maps)
        {
            if (!TryComp(map, out DHZLevelComponent? level) || level == null ||
                string.IsNullOrWhiteSpace(level.MapKey))
                continue;

            if (ambiguousKeys.Contains(level.MapKey))
                continue;

            if (!keyedMaps.TryAdd(level.MapKey, map))
            {
                keyedMaps.Remove(level.MapKey);
                ambiguousKeys.Add(level.MapKey);
            }
        }

        foreach (var (map, _) in maps)
        {
            if (!TryComp(map, out DHZLevelComponent? level))
                continue;

            EntityUid? above = ResolveKey(level.MapAboveKey);
            EntityUid? below = ResolveKey(level.MapBelowKey);
            if (level.MapAbove == above && level.MapBelow == below)
                continue;

            level.MapAbove = above;
            level.MapBelow = below;
            Dirty(map, level);
        }

        EntityUid? ResolveKey(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && keyedMaps.TryGetValue(key, out var map)
                ? map
                : null;
        }
    }

    /// <summary>
    /// Inserts a newly generated map into an explicitly keyed, height-ordered chain. Legacy stacks remain automatic.
    /// Returns false rather than silently rewriting an authored chain that is incomplete or not ordered by height.
    /// </summary>
    public bool InsertGeneratedMap(EntityUid map)
    {
        if (!TryComp(map, out DHZLevelComponent? inserted) || inserted.Stack <= 0)
            return false;

        var existing = Levels(inserted.Stack).Where(entry => entry.Map != map).ToList();
        var explicitLinks = existing.Any(entry =>
            TryComp(entry.Map, out DHZLevelComponent? level) && level != null &&
            (!string.IsNullOrWhiteSpace(level.MapKey) ||
             !string.IsNullOrWhiteSpace(level.MapAboveKey) ||
             !string.IsNullOrWhiteSpace(level.MapBelowKey)));
        if (!explicitLinks)
        {
            RebuildMapLinks(inserted.Stack);
            return true;
        }

        existing.Sort((a, b) => a.Level.CompareTo(b.Level));
        var existingKeys = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < existing.Count; i++)
        {
            if (!TryComp(existing[i].Map, out DHZLevelComponent? level) || level == null ||
                string.IsNullOrWhiteSpace(level.MapKey) || !existingKeys.Add(level.MapKey) ||
                existing[i].Level == inserted.Level)
            {
                return false;
            }

            if ((i > 0 && level.MapBelowKey != GetMapKey(existing[i - 1].Map)) ||
                (i + 1 < existing.Count && level.MapAboveKey != GetMapKey(existing[i + 1].Map)))
                return false;
        }

        if (existing.Count > 0)
        {
            if (!TryComp(existing[0].Map, out DHZLevelComponent? firstLevel) || firstLevel == null ||
                !string.IsNullOrWhiteSpace(firstLevel.MapBelowKey) ||
                !TryComp(existing[^1].Map, out DHZLevelComponent? lastLevel) || lastLevel == null ||
                !string.IsNullOrWhiteSpace(lastLevel.MapAboveKey))
                return false;
        }

        var key = $"runtime-{map.Id}";
        if (existingKeys.Contains(key))
            return false;

        var index = existing.FindIndex(entry => entry.Level > inserted.Level);
        if (index < 0)
            index = existing.Count;

        var below = index > 0 ? existing[index - 1].Map : (EntityUid?) null;
        var above = index < existing.Count ? existing[index].Map : (EntityUid?) null;
        var belowKey = below is { } belowMap && TryComp(belowMap, out DHZLevelComponent? belowLevel)
            ? belowLevel.MapKey
            : string.Empty;
        var aboveKey = above is { } aboveMap && TryComp(aboveMap, out DHZLevelComponent? aboveLevel)
            ? aboveLevel.MapKey
            : string.Empty;

        if ((below is { } previous && TryComp(previous, out DHZLevelComponent? previousLevel) &&
             previousLevel.MapAboveKey != aboveKey) ||
            (above is { } next && TryComp(next, out DHZLevelComponent? nextLevel) &&
             nextLevel.MapBelowKey != belowKey))
            return false;

        inserted.MapKey = key;
        inserted.MapBelowKey = belowKey;
        inserted.MapAboveKey = aboveKey;
        Dirty(map, inserted);

        if (below is { } prev && TryComp(prev, out DHZLevelComponent? prevLevel))
        {
            prevLevel.MapAboveKey = key;
            Dirty(prev, prevLevel);
        }

        if (above is { } nextMap && TryComp(nextMap, out DHZLevelComponent? nextMapLevel))
        {
            nextMapLevel.MapBelowKey = key;
            Dirty(nextMap, nextMapLevel);
        }

        RebuildMapLinks(inserted.Stack);
        return true;

        string GetMapKey(EntityUid uid)
        {
            if (!TryComp(uid, out DHZLevelComponent? level) || level == null)
                return string.Empty;

            return level.MapKey;
        }
    }

    /// <summary>Find the explicit adjacent map in the requested direction (-1 below, +1 above).</summary>
    public bool TryGetAdjacentMap(EntityUid map, int direction, out EntityUid adjacent)
    {
        adjacent = default;
        if (direction is not (-1 or 1) || !TryComp(map, out DHZLevelComponent? level) || level.Stack <= 0)
            return false;

        var sourceKey = level.MapKey;
        var sourceLink = direction > 0 ? level.MapAboveKey : level.MapBelowKey;
        var candidate = direction > 0 ? level.MapAbove : level.MapBelow;
        if (candidate is { } target && Exists(target) &&
            TryComp(target, out DHZLevelComponent? other) && other.Stack == level.Stack && other.Stack > 0)
        {
            var reciprocal = direction > 0 ? other.MapBelow : other.MapAbove;
            var targetLink = direction > 0 ? other.MapBelowKey : other.MapAboveKey;
            if (reciprocal == map ||
                !string.IsNullOrWhiteSpace(sourceKey) &&
                sourceLink == other.MapKey &&
                targetLink == sourceKey)
            {
                adjacent = target;
                return true;
            }
        }

        // Runtime references are derived from serialized keys and can be absent while maps are loading
        // or after topology changes. Resolve from the stack only when the fast runtime path is unavailable.
        if (string.IsNullOrWhiteSpace(sourceKey) || string.IsNullOrWhiteSpace(sourceLink))
        {
            // Unkeyed mapping stacks are ordered by height.
            if (LevelMap(level.Stack, level.Level + direction) is { } byHeight)
            {
                adjacent = byHeight;
                return true;
            }

            return false;
        }

        EntityUid? match = null;
        var levels = AllEntityQuery<DHZLevelComponent>();
        while (levels.MoveNext(out var candidateMap, out var candidateLevel))
        {
            if (candidateMap == map || candidateLevel.Stack != level.Stack ||
                candidateLevel.MapKey != sourceLink)
            {
                continue;
            }

            var reciprocalKey = direction > 0 ? candidateLevel.MapBelowKey : candidateLevel.MapAboveKey;
            if (reciprocalKey != sourceKey || match != null)
                return false;

            match = candidateMap;
        }

        if (match is not { } resolved)
            return false;

        adjacent = resolved;
        return true;
    }

    /// <summary>Height delta (to minus from), only meaningful within the same Z network.</summary>
    public bool TryGetRelativeHeight(EntityUid from, EntityUid to, out int height)
    {
        height = 0;
        if (!TryComp(from, out DHZLevelComponent? fromLevel) ||
            !TryComp(to, out DHZLevelComponent? toLevel) ||
            fromLevel.Stack <= 0 || fromLevel.Stack != toLevel.Stack)
            return false;

        height = toLevel.Level - fromLevel.Level;
        return true;
    }

    /// <summary>Свободный номер для новой стопки.</summary>
    public int NewStack()
    {
        var max = 0;
        var query = AllEntityQuery<DHZLevelComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            max = Math.Max(max, comp.Stack);
        }

        return max + 1;
    }

    /// <summary>
    /// Gives a just-loaded map a fresh runtime stack so serialized stack IDs cannot reattach leftover maps
    /// from a previous mapping session.
    /// </summary>
    public int IsolateLoadedMap(EntityUid map)
    {
        var newStack = NewStack();
        if (!TryComp(map, out DHZLevelComponent? level))
        {
            level = AddComp<DHZLevelComponent>(map);
            level.Level = 0;
            if (string.IsNullOrWhiteSpace(level.MapKey))
                level.MapKey = "ground";
        }

        var oldStack = level.Stack;
        level.Stack = newStack;
        Dirty(map, level);

        if (oldStack > 0 && oldStack != newStack)
            RebuildMapLinks(oldStack);

        RebuildMapLinks(newStack);
        return newStack;
    }

    /// <summary>Уровень воздуха (штурмовик на бреющем): оттуда видно всю стопку до земли, здания — крышами.</summary>
    public bool IsAirLevel(MapId mapId)
    {
        return HasComp<DHZAirLevelComponent>(_map.GetMapOrInvalid(mapId));
    }

    /// <summary>
    /// На сколько уровней вниз видно с карты: обычно <paramref name="normal"/> (настройка, не больше трёх), с уровня
    /// воздуха — до самой земли.
    /// </summary>
    public int ViewDepth(MapId mapId, int normal)
    {
        return IsAirLevel(mapId) ? int.MaxValue : normal;
    }

    public MapCoordinates? OnLevel(MapCoordinates coords, int level)
    {
        if (!TryGetLevel(coords.MapId, out var here) || LevelMap(here.Stack, level) is not { } map)
            return null;

        return new MapCoordinates(coords.Position, Transform(map).MapID);
    }

    private void OnLevelStartup(Entity<DHZLevelComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Stack > 0)
            RebuildMapLinks(ent.Comp.Stack);
    }

    private void OnLevelShutdown(Entity<DHZLevelComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Stack <= 0)
            return;

        if (!string.IsNullOrWhiteSpace(ent.Comp.MapKey))
        {
            var maps = Levels(ent.Comp.Stack);
            maps.RemoveAll(entry => entry.Map == ent.Owner);
            var below = FindMapByKey(maps, ent.Comp.MapBelowKey);
            var above = FindMapByKey(maps, ent.Comp.MapAboveKey);

            if (below is { } belowMap && TryComp(belowMap, out DHZLevelComponent? belowLevel) &&
                belowLevel.MapAboveKey == ent.Comp.MapKey)
            {
                belowLevel.MapAboveKey = above is { } upper && TryComp(upper, out DHZLevelComponent? upperLevel)
                    ? upperLevel.MapKey
                    : string.Empty;
                Dirty(belowMap, belowLevel);
            }

            if (above is { } aboveMap && TryComp(aboveMap, out DHZLevelComponent? aboveLevel) &&
                aboveLevel.MapBelowKey == ent.Comp.MapKey)
            {
                aboveLevel.MapBelowKey = below is { } lower && TryComp(lower, out DHZLevelComponent? lowerLevel)
                    ? lowerLevel.MapKey
                    : string.Empty;
                Dirty(aboveMap, aboveLevel);
            }
        }

        RebuildMapLinks(ent.Comp.Stack, ent.Owner);
    }

    private EntityUid? FindMapByKey(List<(EntityUid Map, int Level)> maps, string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        EntityUid? found = null;
        foreach (var (map, _) in maps)
        {
            if (!TryComp(map, out DHZLevelComponent? level) || level.MapKey != key)
                continue;

            if (found != null)
                return null;

            found = map;
        }

        return found;
    }

    /// <summary>
    /// Какие нижние уровни на самом деле видны вокруг точки: берутся клетки без пола на своём уровне в радиусе
    /// <paramref name="radius"/> (через <paramref name="step"/>), отбрасываются проёмы без прямой видимости, затем
    /// уровни вниз перебираются не глубже <paramref name="maxDepth"/>. Берутся только уровни, у которых под
    /// видимыми проёмами есть пол; клетка, накрытая полом, дальше вниз не смотрит. Результат — по возрастанию
    /// (первым самый нижний). Число LOS-проверок ограничено, чтобы поиск оставался предсказуемым по стоимости.
    /// </summary>
    /// <returns>
    /// Остались дыры, под которыми в пределах глубины пола нет (вниз дальше трёх этажей, край крыши) — там клиент
    /// рисует дымку неба вместо уровней ниже.
    /// </returns>
    public bool VisibleLowerLevels(MapCoordinates at, int radius, int step, int maxDepth,
        List<(EntityUid Map, int Level)> result)
    {
        return VisibleLowerLevels(at, radius, step, maxDepth, result, out _);
    }

    public bool VisibleLowerLevels(MapCoordinates at, int radius, int step, int maxDepth,
        List<(EntityUid Map, int Level)> result, out int losChecks)
    {
        result.Clear();
        losChecks = 0;
        if (!TryGetLevel(at.MapId, out var own) || own.Level == 0)
            return false;

        var holes = new List<Vector2>();
        var center = new Vector2(MathF.Floor(at.Position.X) + 0.5f, MathF.Floor(at.Position.Y) + 0.5f);
        for (var x = -radius; x <= radius; x += step)
        {
            for (var y = -radius; y <= radius; y += step)
            {
                var point = center + new Vector2(x, y);
                if (!HasFloor(new MapCoordinates(point, at.MapId)))
                    holes.Add(point);
            }
        }

        if (holes.Count == 0)
            return false;

        holes.Sort((a, b) => Vector2.DistanceSquared(at.Position, a).CompareTo(
            Vector2.DistanceSquared(at.Position, b)));
        for (var i = 0; i < holes.Count;)
        {
            if (losChecks >= MaxOpeningLosChecks)
            {
                holes.RemoveRange(i, holes.Count - i);
                break;
            }

            var hole = new MapCoordinates(holes[i], at.MapId);
            losChecks++;
            if (_examine.InRangeUnOccluded(at, hole, 0f, null))
            {
                i++;
                continue;
            }

            holes.RemoveAt(i);
        }

        if (holes.Count == 0)
            return false;

        var currentMap = _map.GetMapOrInvalid(at.MapId);
        var depth = 0;
        while (holes.Count > 0 && depth < maxDepth && TryGetAdjacentMap(currentMap, -1, out var lowerMap))
        {
            currentMap = lowerMap;
            depth++;
            if (!TryComp(lowerMap, out DHZLevelComponent? lowerLevel))
                break;

            var level = lowerLevel.Level;
            if (level >= own.Level)
                continue;

            if (own.Level > 0 && level < 0)
                break;

            // Уровень виден, только если под какой-то дырой у него есть пол; пустой (воздух у края башни) — пропуск.
            var mapId = Transform(lowerMap).MapID;
            if (holes.RemoveAll(point => HasFloor(new MapCoordinates(point, mapId))) > 0)
                result.Add((lowerMap, level));
        }

        result.Reverse();
        return holes.Count > 0;
    }

    #endregion

    #region Пол и крыша

    /// <summary>Есть ли пол (тайл грида) в точке.</summary>
    public bool HasFloor(MapCoordinates coords)
    {
        if (!_map.TryFindGridAt(coords, out var gridUid, out var grid))
            return false;

        var tile = _map.GetTileRef(gridUid, grid, coords);
        return !tile.Tile.IsEmpty;
    }

    /// <summary>Флаг крыши на гриде в точке (крыша одноэтажной постройки, нарисованная на карте).</summary>
    public bool HasRoofFlag(MapCoordinates coords)
    {
        if (!_map.TryFindGridAt(coords, out var gridUid, out var grid) || !TryComp<RoofComponent>(gridUid, out var roof))
            return false;

        return _roof.IsRooved((gridUid, grid, roof), _map.TileIndicesFor(gridUid, grid, coords));
    }

    /// <summary>Над точкой крыша: флаг крыши или пол на любом уровне выше. Под крышей не стреляют миномёты и т. п.</summary>
    public bool IsCovered(MapCoordinates coords)
    {
        if (HasRoofFlag(coords))
            return true;

        if (!TryGetLevel(coords.MapId, out var here))
            return false;

        foreach (var (map, level) in Levels(here.Stack))
        {
            if (level > here.Level && HasFloor(new MapCoordinates(coords.Position, Transform(map).MapID)))
                return true;
        }

        return false;
    }

    public bool IsCovered(EntityUid uid)
    {
        return IsCovered(_transform.GetMapCoordinates(uid));
    }

    /// <summary>
    /// Куда приходит удар сверху (мина, навесной снаряд, удар с орбиты) в точку XY: на самый верхний пол среди
    /// наземных уровней (крыша дома), иначе — на землю. Под землю сверху не попасть.
    /// </summary>
    public MapCoordinates ImpactPoint(MapCoordinates target, out int level)
    {
        level = 0;
        if (!TryGetLevel(target.MapId, out var here))
            return target;

        var levels = Levels(here.Stack);
        for (var i = levels.Count - 1; i >= 0; i--)
        {
            var (map, lvl) = levels[i];
            if (lvl < 0)
                break;

            var point = new MapCoordinates(target.Position, Transform(map).MapID);
            if (lvl == 0 || HasFloor(point))
            {
                level = lvl;
                return point;
            }
        }

        return target;
    }

    /// <summary>
    /// Как <see cref="ImpactPoint"/>, но если на земле (0) в точке нет пола (открытый люк/шахта), удар может
    /// уйти на −1 при наличии пола там. Глубже −1 и сквозь бетон нельзя. Для пехотной пушки (осада P4c / CMU-polish);
    /// корабельная артиллерия и миномёты по-прежнему используют <see cref="ImpactPoint"/>.
    /// </summary>
    public MapCoordinates ImpactPointThroughOpenShaft(MapCoordinates target, out int level)
    {
        var surface = ImpactPoint(target, out level);
        if (level != 0 || HasFloor(surface) || !TryGetLevel(target.MapId, out var here))
            return surface;

        if (LevelMap(here.Stack, -1) is not { } underground)
            return surface;

        var under = new MapCoordinates(target.Position, Transform(underground).MapID);
        if (!HasFloor(under))
            return surface;

        level = -1;
        return under;
    }

    #endregion

    #region Прицел

    /// <summary>На сколько уровней видно с края: 1, с прицелом в двух руках — по прицелу (x8 — 3, x16 — все).</summary>
    public int SightDepth(EntityUid user)
    {
        var depth = 1;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!TryComp<DHZSightComponent>(held, out var sight))
                continue;

            if (TryComp<WieldableComponent>(held, out var wield) && !wield.Wielded)
                continue;

            depth = Math.Max(depth, sight.Depth);
        }

        return depth;
    }

    #endregion

    #region Стрельба между уровнями

    private void OnCrossLevelShot(Entity<DHZViewerComponent> ent, ref DHCrossLevelShotEvent args)
    {
        var from = _transform.ToMapCoordinates(args.Origin);
        var to = _transform.ToMapCoordinates(args.Target);
        if (!TryGetLevel(from.MapId, out var shooterLevel))
            return;

        var direction = to.Position - from.Position;
        var muzzle = direction.LengthSquared() > 0.01f
            ? from.Position + Vector2.Normalize(direction) * MathF.Min(CrossLevelMuzzle, direction.Length() * 0.5f)
            : from.Position;

        // 1) Полный look: глаз на другом уровне стопки (лестница вверх/вниз).
        if (from.MapId != to.MapId &&
            TryGetLevel(to.MapId, out var lookTarget) &&
            shooterLevel.Stack == lookTarget.Stack &&
            ent.Comp.Camera is { } camera && Transform(camera).MapID == to.MapId)
        {
            var lookingDown = lookTarget.Level < shooterLevel.Level;
            if (lookingDown &&
                !CanFireDownThrough(from.MapId, to.MapId, muzzle) &&
                !NearVerticalLadder(from))
            {
                return;
            }

            args.Origin = new EntityCoordinates(_map.GetMapOrInvalid(to.MapId), muzzle);
            return;
        }

        // 2) Aim-down: клик на своём уровне, проём в точке прицела → пуля на наведённом нижнем уровне.
        if (from.MapId != to.MapId || ent.Comp.AimLevel is not { } aimLevel)
            return;

        if (aimLevel >= shooterLevel.Level)
            return;

        var maxDepth = SightDepth(ent);
        if (shooterLevel.Level - aimLevel > maxDepth)
            aimLevel = shooterLevel.Level - maxDepth;

        if (!TryResolveFireDownMap(from.MapId, shooterLevel, to.Position, aimLevel, out var destMap))
            return;

        args.Origin = new EntityCoordinates(destMap, muzzle);
        args.Target = new EntityCoordinates(destMap, to.Position);
    }

    /// <summary>
    /// Вертикальная лестница или люк рядом (не <see cref="DHZStairsComponent"/>, не лифт).
    /// </summary>
    public bool NearVerticalLadder(MapCoordinates at, float range = VerticalLadderRange)
    {
        foreach (var uid in _lookup.GetEntitiesInRange(at, range, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<DHZLadderComponent>(uid) || HasComp<DHLadderComponent>(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Можно ли провести выстрел/удар вниз с карты <paramref name="fromMapId"/> на <paramref name="toMapId"/> в точке XY
    /// через проёмы (без сплошного пола на пути). Лестничная шахта с полом под лестницей этим не покрывается —
    /// для look используйте <see cref="NearVerticalLadder"/>.
    /// </summary>
    public bool CanFireDownThrough(MapId fromMapId, MapId toMapId, Vector2 xy)
    {
        if (!TryGetLevel(fromMapId, out var fromLevel) || !TryGetLevel(toMapId, out var toLevel) ||
            fromLevel.Stack != toLevel.Stack || toLevel.Level >= fromLevel.Level)
        {
            return false;
        }

        return TryResolveFireDownMap(fromMapId, fromLevel, xy, toLevel.Level, out var dest) &&
               Transform(dest).MapID == toMapId;
    }

    /// <summary>
    /// Куда уходит выстрел/удар вниз через проём в <paramref name="xy"/> (RuCM/CMU): не глубже
    /// <paramref name="aimLevel"/>, останавливается на первом полу ниже проёма. Сквозь сплошной пол — нельзя.
    /// </summary>
    public bool TryResolveFireDownMap(MapId fromMapId, DHZLevelComponent shooterLevel, Vector2 xy, int aimLevel,
        out EntityUid destMap)
    {
        destMap = default;

        if (aimLevel >= shooterLevel.Level)
            return false;

        // Точка на уровне стрелка должна быть проёмом — иначе это удар по своему полу.
        if (HasFloor(new MapCoordinates(xy, fromMapId)))
            return false;

        var currentMap = _map.GetMapOrInvalid(fromMapId);

        while (TryGetAdjacentMap(currentMap, -1, out var lowerMap) &&
               TryComp(lowerMap, out DHZLevelComponent? lower))
        {
            currentMap = lowerMap;
            var point = new MapCoordinates(xy, Transform(lowerMap).MapID);

            // Первый пол ниже проёма — сюда удар; дальше сквозь бетон нельзя.
            // Либо достигли уровня наведения (даже без пола — край/воздух).
            if (HasFloor(point) || lower.Level <= aimLevel)
            {
                destMap = lowerMap;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Точка разрыва снаряда прямой наводки: если под ней проём (нет пола), удар уходит на первый пол ниже
    /// (или не глубже <paramref name="maxDepth"/> уровней). Сквозь сплошной пол — нельзя.
    /// <paramref name="maxDepth"/> 0 — остаёмся на карте удара; без лимита — как CMU «первый пол».
    /// Для попаданий в сущность на своей карте вызывающий не должен проваливать удар.
    /// </summary>
    public MapCoordinates ResolveOpeningImpact(MapCoordinates at, int maxDepth = int.MaxValue)
    {
        if (maxDepth <= 0 || HasFloor(at) || !TryGetLevel(at.MapId, out var here))
            return at;

        // aimLevel: сколько уровней вниз разрешено углом возвышения (градус), не плоский single-step.
        var aimLevel = maxDepth == int.MaxValue ? int.MinValue : here.Level - maxDepth;
        if (!TryResolveFireDownMap(at.MapId, here, at.Position, aimLevel, out var dest))
            return at;

        return new MapCoordinates(at.Position, Transform(dest).MapID);
    }

    /// <summary>
    /// Сколько Z-уровней вниз может пройти снаряд пехотной пушки через проёмы при данном угле возвышения
    /// (градусы). CMU/RuCM-стиль: низкий угол — мелко, высокий — глубже / шахта на −1.
    /// </summary>
    public static int FieldGunOpeningTransitDepth(float elevation, float directFireMaxElevation = 10f)
    {
        if (elevation <= directFireMaxElevation)
            return 1; // прямая наводка: один проём вниз при падении над дырой

        if (elevation < 25f)
            return 1;

        if (elevation < 40f)
            return 2;

        return 3; // крутой навес: глубокий колодец + OpenShaft на −1
    }

    /// <summary>
    /// Навес достаточно крутой, чтобы бить по −1 через открытую шахту (не сквозь бетон).
    /// </summary>
    public static bool FieldGunAllowsOpenShaft(float elevation, float directFireMaxElevation = 10f)
    {
        return elevation > MathF.Max(directFireMaxElevation, 25f);
    }

    #endregion
}
