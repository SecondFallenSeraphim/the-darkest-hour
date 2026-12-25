using Content.Server.Administration;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Administration;
using System.Linq;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using System.Numerics;

namespace Content.Server._DarkestHour.Levels;

/// <summary>Проверяет стопку Z-уровней на ошибки маппинга, не изменяя её.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZCheckCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLadderSystem _ladders = default!;
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "dhzcheck";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player ||
            EntityManager.GetComponent<TransformComponent>(player).MapUid is not { } map)
        {
            shell.WriteError(Loc.GetString("cmd-dhzcheck-no-map"));
            return;
        }

        if (args.Length != 0 || !_z.TryGetLevel(map, out var here))
        {
            shell.WriteError(Loc.GetString(args.Length == 0 ? "cmd-dhzlevel-no-stack" : "cmd-dhzcheck-help"));
            return;
        }

        var levels = _z.Levels(here.Stack);
        var errors = 0;
        var warnings = 0;
        var seen = new HashSet<int>();

        foreach (var (levelMap, level) in levels)
        {
            if (level < DHZLevelComponent.MinLevel || level > DHZLevelComponent.MaxLevel)
            {
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-invalid-level", ("level", level)));
                errors++;
            }

            if (!seen.Add(level))
            {
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-duplicate-level", ("level", level)));
                errors++;
            }

            var grids = EntityManager.HasComponent<MapGridComponent>(levelMap) ? 1 : 0;
            var gridQuery = EntityManager.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var gridUid, out _, out var gridXform))
            {
                if (gridUid != levelMap && gridXform.MapUid == levelMap)
                    grids++;
            }

            if (grids == 0 && !EntityManager.HasComponent<DHZAirLevelComponent>(levelMap))
            {
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-empty-level", ("level", level)));
                warnings++;
            }
            else if (grids > 1)
            {
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-many-grids", ("level", level), ("count", grids)));
                warnings++;
            }
        }

        if (!seen.Contains(0))
        {
            shell.WriteLine(Loc.GetString("cmd-dhzcheck-missing-ground"));
            errors++;
        }

        CheckMapLinks(levels, shell, ref errors, ref warnings);
        CheckRoofCoverage(here.Stack, levels, shell, ref warnings);

        var ladderQuery = EntityManager.AllEntityQueryEnumerator<DHZLadderComponent, TransformComponent>();
        while (ladderQuery.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == null || !_z.TryGetLevel(xform.MapUid, out var ladderLevel) ||
                ladderLevel.Stack != here.Stack)
            {
                continue;
            }

            var above = _ladders.Neighbour(uid, 1);
            var below = _ladders.Neighbour(uid, -1);
            if (above == null && below == null)
            {
                var at = _transform.GetMapCoordinates(uid);
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-disconnected-ladder",
                    ("level", ladderLevel.Level), ("x", at.Position.X), ("y", at.Position.Y)));
                warnings++;
                continue;
            }

            if (above is { } upper && !_transit.CanStand(_transform.GetMapCoordinates(upper)))
            {
                var at = _transform.GetMapCoordinates(uid);
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-blocked-ladder",
                    ("direction", Loc.GetString("dh-zladder-verb-up")), ("level", ladderLevel.Level),
                    ("x", at.Position.X), ("y", at.Position.Y)));
                warnings++;
            }

            if (below is { } lower && !_transit.CanStand(_transform.GetMapCoordinates(lower)))
            {
                var at = _transform.GetMapCoordinates(uid);
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-blocked-ladder",
                    ("direction", Loc.GetString("dh-zladder-verb-down")), ("level", ladderLevel.Level),
                    ("x", at.Position.X), ("y", at.Position.Y)));
                warnings++;
            }
        }

        shell.WriteLine(Loc.GetString("cmd-dhzcheck-summary", ("errors", errors), ("warnings", warnings)));
    }

    private void CheckMapLinks(List<(EntityUid Map, int Level)> levels, IConsoleShell shell,
        ref int errors, ref int warnings)
    {
        var explicitLinks = levels.Any(entry =>
            _z.TryGetLevel(entry.Map, out var level) &&
            (!string.IsNullOrWhiteSpace(level.MapKey) ||
             !string.IsNullOrWhiteSpace(level.MapAboveKey) ||
             !string.IsNullOrWhiteSpace(level.MapBelowKey)));

        var keys = new Dictionary<string, (EntityUid Map, int Level)>(StringComparer.Ordinal);
        var ambiguousKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (map, level) in levels)
        {
            if (!_z.TryGetLevel(map, out var comp))
                continue;

            if (explicitLinks && string.IsNullOrWhiteSpace(comp.MapKey))
            {
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-missing-key", ("level", level)));
                errors++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(comp.MapKey))
                continue;

            if (ambiguousKeys.Contains(comp.MapKey))
                continue;

            if (!keys.TryAdd(comp.MapKey, (map, level)))
            {
                keys.Remove(comp.MapKey);
                ambiguousKeys.Add(comp.MapKey);
                shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-duplicate-key", ("key", comp.MapKey)));
                errors++;
            }
        }

        if (explicitLinks)
        {
            foreach (var (map, level) in levels)
            {
                if (!_z.TryGetLevel(map, out var comp) || string.IsNullOrWhiteSpace(comp.MapKey))
                    continue;

                CheckExplicitReference(comp, level, comp.MapAboveKey, true, keys, shell, ref errors);
                CheckExplicitReference(comp, level, comp.MapBelowKey, false, keys, shell, ref errors);
            }
        }

        var reachable = new HashSet<EntityUid>();
        var roots = levels.Where(entry => !_z.TryGetAdjacentMap(entry.Map, -1, out _)).ToList();
        foreach (var (root, _) in roots)
        {
            var current = root;
            reachable.Add(current);
            while (_z.TryGetAdjacentMap(current, 1, out var next))
            {
                if (!reachable.Add(next))
                {
                    shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-cycle"));
                    errors++;
                    break;
                }

                current = next;
            }
        }

        if (reachable.Count == levels.Count)
            return;

        var cycleFound = false;
        foreach (var (map, _) in levels)
        {
            if (reachable.Contains(map))
                continue;

            var path = new HashSet<EntityUid>();
            var current = map;
            while (true)
            {
                if (!path.Add(current))
                {
                    if (!cycleFound)
                    {
                        shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-cycle"));
                        errors++;
                        cycleFound = true;
                    }

                    break;
                }

                if (!_z.TryGetAdjacentMap(current, 1, out var next))
                    break;

                current = next;
            }
        }

        foreach (var (map, level) in levels)
        {
            if (reachable.Contains(map))
                continue;

            shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-disconnected", ("level", level)));
            warnings++;
        }
    }

    private void CheckExplicitReference(DHZLevelComponent source, int sourceLevel, string key, bool above,
        Dictionary<string, (EntityUid Map, int Level)> keys, IConsoleShell shell, ref int errors)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        if (!keys.TryGetValue(key, out var target) || target.Map == source.Owner)
        {
            shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-target",
                ("key", source.MapKey), ("target", key)));
            errors++;
            return;
        }

        if (!_z.TryGetLevel(target.Map, out var targetComp))
            return;

        var reciprocal = above ? targetComp.MapBelowKey : targetComp.MapAboveKey;
        if (reciprocal != source.MapKey)
        {
            shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-reciprocal",
                ("key", source.MapKey), ("target", key)));
            errors++;
        }

        if (above ? target.Level <= sourceLevel : target.Level >= sourceLevel)
        {
            shell.WriteLine(Loc.GetString("cmd-dhzcheck-link-height",
                ("key", source.MapKey), ("target", key)));
            errors++;
        }
    }

    private void CheckRoofCoverage(int stack, List<(EntityUid Map, int Level)> levels, IConsoleShell shell,
        ref int warnings)
    {
        var gridsByMap = new Dictionary<EntityUid, List<(EntityUid Grid, MapGridComponent Component)>>();
        var gridQuery = EntityManager.AllEntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (gridQuery.MoveNext(out var gridUid, out var grid, out var xform))
        {
            if (xform.MapUid is not { } map ||
                !_z.TryGetLevel(map, out var level) || level.Stack != stack)
            {
                continue;
            }

            if (!gridsByMap.TryGetValue(map, out var grids))
            {
                grids = new List<(EntityUid, MapGridComponent)>();
                gridsByMap.Add(map, grids);
            }

            grids.Add((gridUid, grid));
        }

        var missing = new Dictionary<(int Upper, int Lower), (int Count, Vector2 First)>();
        foreach (var (upperMap, upperLevel) in levels)
        {
            if (upperLevel <= 0 || !gridsByMap.TryGetValue(upperMap, out var upperGrids))
                continue;

            foreach (var (gridUid, grid) in upperGrids)
            {
                foreach (var tile in _map.GetAllTiles(gridUid, grid))
                {
                    var center = _map.GridTileToWorldPos(gridUid, grid, tile.GridIndices);
                    foreach (var (lowerMap, lowerLevel) in levels)
                    {
                        if (lowerLevel < 0 || lowerLevel >= upperLevel)
                            continue;

                        var point = new MapCoordinates(center, _transform.GetMapId(lowerMap));
                        if (!_z.HasFloor(point) || _z.HasRoofFlag(point))
                            continue;

                        var key = (upperLevel, lowerLevel);
                        var current = missing.GetValueOrDefault(key);
                        missing[key] = (current.Count + 1, current.Count == 0 ? center : current.First);
                    }
                }
            }
        }

        foreach (var ((upper, lower), (count, first)) in missing)
        {
            shell.WriteLine(Loc.GetString("cmd-dhzcheck-missing-roof-coverage",
                ("upper", upper), ("lower", lower), ("count", count), ("x", first.X), ("y", first.Y)));
            warnings++;
        }
    }
}
