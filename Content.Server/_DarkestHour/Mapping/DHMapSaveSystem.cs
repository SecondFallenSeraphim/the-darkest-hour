using System.Linq;
using System.Text;
using Content.Server._DarkestHour.Carrier;
using Content.Shared._DarkestHour.Levels;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Mapping;

/// <summary>
/// Makes plain <c>savemap</c> persist every Z-level and carrier deck linked to the target map.
/// Path is the primary (level 0 / hull) file; siblings use <c>_pN</c>/<c>_mN</c> or <c>_deck</c>/<c>_island</c>.
/// </summary>
public sealed partial class DHMapSaveSystem : EntitySystem
{
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private DHZLevelSystem _z = default!;

    /// <summary>Carrier deck file suffixes next to the hull map, matching <see cref="DHCarrierDecksSystem"/>.</summary>
    private static readonly Dictionary<int, string> CarrierDeckSuffixes = new()
    {
        [1] = "_deck",
        [2] = "_island",
    };

    public override void Initialize()
    {
        base.Initialize();
        ReplaceSaveMapCommand();
    }

    public override void Shutdown()
    {
        // Leave the replaced savemap callback registered; engine auto-command was removed at init.
        base.Shutdown();
    }

    /// <summary>
    /// Save <paramref name="mapId"/> (or its whole Z-stack / carrier decks) to <paramref name="path"/>.
    /// When the map is in a stack, <paramref name="path"/> is always the level-0 / hull file.
    /// </summary>
    public bool TrySaveWithLinked(MapId mapId, ResPath path, IConsoleShell? shell = null)
    {
        if (!_map.TryGetMap(mapId, out var mapUid) || mapUid == null)
        {
            shell?.WriteError(Loc.GetString("cmd-savemap-not-exist"));
            return false;
        }

        if (_z.TryGetLevel(mapUid.Value, out var here) && here.Stack > 0)
            return TrySaveStack(here.Stack, path, shell);

        var ok = _loader.TrySaveMap(mapUid.Value, path);
        if (!ok)
        {
            shell?.WriteError(Loc.GetString("cmd-savemap-error"));
            return false;
        }

        shell?.WriteLine(Loc.GetString("cmd-savemap-success"));
        SaveCarrierDecksBeside(mapUid.Value, path, shell);
        return true;
    }

    /// <summary>
    /// Save every non-air level of a stack. Primary path = level 0 map; other levels = grids beside it.
    /// Also used by <c>dhzsave</c> with <see cref="LinkedPathStyle.LevelFolder"/> naming.
    /// </summary>
    public bool TrySaveStack(int stack, ResPath primaryPath, IConsoleShell? shell = null,
        LinkedPathStyle style = LinkedPathStyle.StemSuffix)
    {
        _z.RebuildMapLinks(stack);
        var levels = _z.Levels(stack);
        if (levels.Count == 0)
        {
            shell?.WriteError(Loc.GetString("cmd-savemap-not-exist"));
            return false;
        }

        if (style == LinkedPathStyle.StemSuffix &&
            !levels.Any(entry => entry.Level == 0 && !HasComp<DHZAirLevelComponent>(entry.Map)))
        {
            shell?.WriteError(Loc.GetString("cmd-dhzcheck-missing-ground"));
        }

        var stem = Stem(primaryPath);
        var folder = style == LinkedPathStyle.LevelFolder
            ? primaryPath.ToString().TrimEnd('/')
            : null;

        var snippet = new StringBuilder("levels:\n");
        var linkSnippet = new StringBuilder("levelLinks:\n");
        var savedMaps = new HashSet<EntityUid>();
        var anyFailure = false;
        var savedSomething = false;

        foreach (var (levelMap, level) in levels)
        {
            if (HasComp<DHZAirLevelComponent>(levelMap))
                continue;

            if (level == 0)
            {
                var path = style == LinkedPathStyle.LevelFolder
                    ? new ResPath($"{folder}/level_0.yml")
                    : primaryPath;

                // Folder style historically skipped ground (savemap handled it); stem style saves ground here.
                if (style == LinkedPathStyle.LevelFolder)
                {
                    savedMaps.Add(levelMap);
                    continue;
                }

                shell?.WriteLine(Loc.GetString("cmd-savemap-attempt",
                    ("mapId", Transform(levelMap).MapID), ("path", path.ToString())));
                if (!_loader.TrySaveMap(levelMap, path))
                {
                    shell?.WriteError(Loc.GetString("cmd-savemap-error"));
                    anyFailure = true;
                    continue;
                }

                shell?.WriteLine(Loc.GetString("cmd-dhzsave-saved", ("level", level), ("path", path.ToString())));
                savedMaps.Add(levelMap);
                savedSomething = true;
                SaveCarrierDecksBeside(levelMap, path, shell);
                continue;
            }

            if (!TryPickGrid(levelMap, out var grid, out var gridCount) || grid is not { } gridUid)
            {
                shell?.WriteLine(Loc.GetString("cmd-dhzsave-empty", ("level", level)));
                continue;
            }

            if (gridCount > 1)
                shell?.WriteLine(Loc.GetString("cmd-dhzsave-many", ("level", level), ("count", gridCount)));

            var gridPath = LinkedGridPath(stem, folder, level, gridUid, style);
            if (!_loader.TrySaveGrid(gridUid, gridPath))
            {
                shell?.WriteError(Loc.GetString("cmd-dhzsave-failed", ("level", level)));
                anyFailure = true;
                continue;
            }

            shell?.WriteLine(Loc.GetString("cmd-dhzsave-saved", ("level", level), ("path", gridPath.ToString())));
            snippet.Append($"  {level}: {gridPath}\n");
            savedMaps.Add(levelMap);
            savedSomething = true;
        }

        foreach (var (levelMap, level) in levels)
        {
            if (!savedMaps.Contains(levelMap) || HasComp<DHZAirLevelComponent>(levelMap))
                continue;

            var aboveKey = FindSavedNeighbourKey(levelMap, 1, savedMaps);
            var belowKey = FindSavedNeighbourKey(levelMap, -1, savedMaps);
            linkSnippet.Append($"  {level}:\n    mapKey: {MapKey(level)}\n");
            if (!string.IsNullOrEmpty(aboveKey))
                linkSnippet.Append($"    mapAboveKey: {aboveKey}\n");
            if (!string.IsNullOrEmpty(belowKey))
                linkSnippet.Append($"    mapBelowKey: {belowKey}\n");
        }

        if (savedSomething || savedMaps.Count > 0)
        {
            shell?.WriteLine(snippet.ToString());
            shell?.WriteLine(Loc.GetString("cmd-dhzsave-links"));
            shell?.WriteLine(linkSnippet.ToString());
            if (!anyFailure && style == LinkedPathStyle.StemSuffix)
                shell?.WriteLine(Loc.GetString("cmd-savemap-success"));
        }

        return !anyFailure && savedSomething;
    }

    /// <summary>How sibling Z-level / deck files are named next to the primary path.</summary>
    public enum LinkedPathStyle : byte
    {
        /// <summary>Production layout: <c>name.yml</c>, <c>name_p1.yml</c>, <c>name_m2.yml</c>, <c>name_deck.yml</c>.</summary>
        StemSuffix,

        /// <summary>Legacy <c>dhzsave</c> folder layout: <c>folder/level_N.yml</c>.</summary>
        LevelFolder,
    }

    private void ReplaceSaveMapCommand()
    {
        // Engine registers LocalizedCommands.SaveMap via reflection into the same dictionary.
        if (_console.AvailableCommands is Dictionary<string, IConsoleCommand> commands)
            commands.Remove("savemap");
        else if (_console.AvailableCommands.ContainsKey("savemap"))
        {
            Log.Error("Could not replace savemap: AvailableCommands is not mutable");
            return;
        }

        _console.RegisterCommand(
            "savemap",
            Loc.GetString("cmd-dhsavemap-desc"),
            Loc.GetString("cmd-dhsavemap-help"),
            SaveMapCommand,
            SaveMapCompletions);
    }

    private void SaveMapCommand(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2)
        {
            shell.WriteLine(Loc.GetString("cmd-dhsavemap-help"));
            return;
        }

        if (!int.TryParse(args[0], out var intMapId))
        {
            shell.WriteLine(Loc.GetString("cmd-dhsavemap-help"));
            return;
        }

        var mapId = new MapId(intMapId);
        if (mapId == MapId.Nullspace)
            return;

        if (!_map.MapExists(mapId))
        {
            shell.WriteError(Loc.GetString("cmd-savemap-not-exist"));
            return;
        }

        if (_map.IsInitialized(mapId) &&
            (args.Length < 3 || !bool.TryParse(args[2], out var force) || !force))
        {
            shell.WriteError(Loc.GetString("cmd-savemap-init-warning"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-savemap-attempt", ("mapId", mapId), ("path", args[1])));
        TrySaveWithLinked(mapId, new ResPath(args[1]), shell);
    }

    private CompletionResult SaveMapCompletions(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return CompletionResult.FromHintOptions(
                    CompletionHelper.MapIds(_entities),
                    Loc.GetString("cmd-hint-savemap-id"));
            case 2:
                return CompletionResult.FromHintOptions(
                    CompletionHelper.UserFilePath(args[1], _resources.UserData),
                    Loc.GetString("cmd-hint-savemap-path"));
            case 3:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-savemap-force"));
        }

        return CompletionResult.Empty;
    }

    private void SaveCarrierDecksBeside(EntityUid mapUid, ResPath primaryPath, IConsoleShell? shell)
    {
        var stem = Stem(primaryPath);
        var query = EntityQueryEnumerator<DHCarrierDecksComponent, TransformComponent>();
        while (query.MoveNext(out var hull, out var decks, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            foreach (var (grid, level) in decks.Decks)
            {
                if (!Exists(grid) || TerminatingOrDeleted(grid))
                    continue;

                if (!CarrierDeckSuffixes.TryGetValue(level, out var suffix))
                    continue;

                var path = new ResPath(stem + suffix + ".yml");
                if (_loader.TrySaveGrid(grid, path))
                    shell?.WriteLine(Loc.GetString("cmd-dhzsave-saved", ("level", level), ("path", path.ToString())));
                else
                    shell?.WriteError(Loc.GetString("cmd-dhzsave-failed", ("level", level)));
            }
        }
    }

    private bool TryPickGrid(EntityUid levelMap, out EntityUid? grid, out int count)
    {
        grid = null;
        count = 0;

        // Prefer an explicit carrier deck grid when present on this level.
        var decks = EntityQueryEnumerator<DHCarrierDeckComponent, TransformComponent>();
        while (decks.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != levelMap || uid == levelMap)
                continue;

            grid ??= uid;
            count++;
        }

        if (grid != null)
            return true;

        var query = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != levelMap || uid == levelMap)
                continue;

            grid ??= uid;
            count++;
        }

        return grid != null;
    }

    private ResPath LinkedGridPath(string stem, string? folder, int level, EntityUid grid, LinkedPathStyle style)
    {
        if (TryComp<DHCarrierDeckComponent>(grid, out var deck) &&
            CarrierDeckSuffixes.TryGetValue(deck.Level, out var carrierSuffix))
        {
            return style == LinkedPathStyle.LevelFolder
                ? new ResPath($"{folder}/level_{level}.yml")
                : new ResPath(stem + carrierSuffix + ".yml");
        }

        if (style == LinkedPathStyle.LevelFolder)
            return new ResPath($"{folder}/level_{level}.yml");

        var suffix = level > 0 ? $"_p{level}" : $"_m{-level}";
        return new ResPath(stem + suffix + ".yml");
    }

    private string FindSavedNeighbourKey(EntityUid mapUid, int direction, HashSet<EntityUid> saved)
    {
        var visited = new HashSet<EntityUid> { mapUid };
        var current = mapUid;
        while (_z.TryGetAdjacentMap(current, direction, out var adjacent) && visited.Add(adjacent))
        {
            if (HasComp<DHZAirLevelComponent>(adjacent))
                return string.Empty;

            current = adjacent;
            if (saved.Contains(current) && _z.TryGetLevel(current, out var adjacentLevel))
                return MapKey(adjacentLevel.Level);
        }

        return string.Empty;
    }

    private static string Stem(ResPath path)
    {
        var text = path.ToString();
        return text.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) ? text[..^4] : text;
    }

    private static string MapKey(int level)
    {
        return level switch
        {
            0 => "ground",
            > 0 => $"level-{level}",
            _ => $"underground-{-level}",
        };
    }
}
