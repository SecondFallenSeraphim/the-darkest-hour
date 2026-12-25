using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server._DarkestHour.Carrier;
using Content.Server._DarkestHour.Levels;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Gravity;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Mapping;

/// <summary>
/// Makes plain <c>savemap</c> persist every Z-level and carrier deck linked to the target map.
/// Path is the primary (level 0 / hull) file; siblings use <c>_pN</c>/<c>_mN</c> or <c>_deck</c>/<c>_island</c>.
/// <c>loadmap</c> and mapping loads restore those siblings onto a fresh stack so leftover maps cannot reattach.
/// </summary>
public sealed partial class DHMapSaveSystem : EntitySystem
{
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private DHZLadderSystem _ladders = default!;
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;

    private bool _initializingStack;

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
        ReplaceLoadMapCommand();
        SubscribeLocalEvent<DHZLevelComponent, MapInitEvent>(OnZLevelMapInit);
    }

    public override void Shutdown()
    {
        // Leave the replaced command callbacks registered; engine auto-commands were removed at init.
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
        var query = AllEntityQuery<DHCarrierDecksComponent, TransformComponent>();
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
        var decks = AllEntityQuery<DHCarrierDeckComponent, TransformComponent>();
        while (decks.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != levelMap || uid == levelMap)
                continue;

            grid ??= uid;
            count++;
        }

        if (grid != null)
            return true;

        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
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

    /// <summary>
    /// After <c>loadmap</c> / mapping load: remint the Z-stack so leftover maps cannot reattach,
    /// then load <c>_pN</c>/<c>_mN</c> siblings written by <c>savemap</c>.
    /// Production round-start loads must not call this; planet-base prototypes already load those files.
    /// </summary>
    public bool TryRestoreLinkedMaps(MapId mapId, ResPath primaryPath, IConsoleShell? shell = null)
    {
        if (!_map.TryGetMap(mapId, out var mapUid) || mapUid == null)
            return false;

        if (!HasComp<DHZLevelComponent>(mapUid.Value))
            return true;

        var stack = _z.IsolateLoadedMap(mapUid.Value);
        if (!_z.TryGetLevel(mapUid.Value, out var surface))
            return false;

        var stem = Stem(primaryPath);
        var keyed = !string.IsNullOrWhiteSpace(surface.MapKey) ||
                    !string.IsNullOrWhiteSpace(surface.MapAboveKey) ||
                    !string.IsNullOrWhiteSpace(surface.MapBelowKey);

        for (var level = 1; level <= DHZLevelComponent.MaxLevel; level++)
            TryRestoreCompanion(mapUid.Value, mapId, stack, level, new ResPath($"{stem}_p{level}.yml"), keyed, shell);

        for (var level = -1; level >= DHZLevelComponent.MinLevel; level--)
            TryRestoreCompanion(mapUid.Value, mapId, stack, level, new ResPath($"{stem}_m{-level}.yml"), keyed, shell);

        ApplyRestoredKeys(stack, keyed);
        _z.RebuildMapLinks(stack);
        _transit.SyncRoofs(stack);
        _ladders.RefreshStack(stack);
        return true;
    }

    private void TryRestoreCompanion(EntityUid surface, MapId primaryId, int stack, int level, ResPath path,
        bool keyed, IConsoleShell? shell)
    {
        if (!LinkedFileExists(path) || _z.LevelMap(stack, level) != null)
            return;

        var sourceReady = _map.IsInitialized(primaryId) && !_map.IsPaused(primaryId);
        var companion = _map.CreateMap(out var companionId, runMapInit: false);
        if (!sourceReady)
            _map.SetPaused(companionId, true);

        _meta.SetEntityName(companion, level > 0
            ? Loc.GetString("dh-zlevel-map-up", ("level", level))
            : Loc.GetString("dh-zlevel-map-down", ("level", -level)));

        var comp = EnsureComp<DHZLevelComponent>(companion);
        comp.Stack = stack;
        comp.Level = level;
        if (keyed)
            comp.MapKey = MapKey(level);
        Dirty(companion, comp);

        var gravity = EnsureComp<GravityComponent>(companion);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(companion, gravity);

        _transit.CopyZMapBackdrop(surface, companion, copyParallax: level > 0);

        if (!_loader.TryLoadGrid(companionId, path, out _))
        {
            shell?.WriteError(Loc.GetString("cmd-dhzload-failed"));
            _map.DeleteMap(companionId);
            return;
        }

        if (level < 0)
            EnsureComp<DHUndergroundMapComponent>(companion);

        MatchCompanionState(primaryId, companionId);
        shell?.WriteLine(Loc.GetString("cmd-dhzload-done", ("level", level), ("map", companionId.ToString())));
    }

    private void ApplyRestoredKeys(int stack, bool keyed)
    {
        if (!keyed)
            return;

        var levels = _z.Levels(stack);
        foreach (var (map, level) in levels)
        {
            if (!TryComp(map, out DHZLevelComponent? comp))
                continue;

            if (string.IsNullOrWhiteSpace(comp.MapKey))
            {
                comp.MapKey = MapKey(level);
                Dirty(map, comp);
            }
        }

        for (var i = 0; i < levels.Count; i++)
        {
            var (map, _) = levels[i];
            if (!TryComp(map, out DHZLevelComponent? comp))
                continue;

            comp.MapBelowKey = i > 0 && TryComp(levels[i - 1].Map, out DHZLevelComponent? below) && below != null
                ? below.MapKey
                : string.Empty;
            comp.MapAboveKey = i + 1 < levels.Count && TryComp(levels[i + 1].Map, out DHZLevelComponent? above) &&
                               above != null
                ? above.MapKey
                : string.Empty;
            Dirty(map, comp);
        }
    }

    private void MatchCompanionState(MapId primaryId, MapId companionId)
    {
        if (_map.IsInitialized(primaryId))
        {
            if (!_map.IsInitialized(companionId))
                _map.InitializeMap(companionId, unpause: !_map.IsPaused(primaryId));
            _map.SetPaused(companionId, _map.IsPaused(primaryId));
            return;
        }

        _map.SetPaused(companionId, true);
    }

    private bool LinkedFileExists(ResPath path)
    {
        var rooted = path.ToRootedPath();
        return _resources.UserData.Exists(path) ||
               _resources.UserData.Exists(rooted) ||
               _resources.ContentFileExists(rooted);
    }

    private bool RemoveCommand(string command)
    {
        if (_console.AvailableCommands is Dictionary<string, IConsoleCommand> commands)
        {
            commands.Remove(command);
            return true;
        }

        if (_console.AvailableCommands.ContainsKey(command))
        {
            Log.Error($"Could not replace {command}: AvailableCommands is not mutable");
            return false;
        }

        return true;
    }

    private void ReplaceLoadMapCommand()
    {
        if (!RemoveCommand("loadmap"))
            return;

        _console.RegisterCommand(
            "loadmap",
            Loc.GetString("cmd-loadmap-desc"),
            Loc.GetString("cmd-loadmap-help"),
            LoadMapCommand,
            LoadMapCompletions);
    }

    private void LoadMapCommand(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2 || args.Length > 6)
        {
            shell.WriteLine(Loc.GetString("cmd-loadmap-help", ("command", "loadmap")));
            return;
        }

        if (!int.TryParse(args[0], out var intMapId))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-integer", ("arg", args[0])));
            return;
        }

        var mapId = new MapId(intMapId);
        if (mapId == MapId.Nullspace)
        {
            shell.WriteError(Loc.GetString("cmd-loadmap-nullspace"));
            return;
        }

        if (_map.MapExists(mapId))
        {
            shell.WriteError(Loc.GetString("cmd-loadmap-exists", ("mapId", mapId)));
            return;
        }

        float x = 0;
        if (args.Length >= 3 && !float.TryParse(args[2], out x))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-float", ("arg", args[2])));
            return;
        }

        float y = 0;
        if (args.Length >= 4 && !float.TryParse(args[3], out y))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-float", ("arg", args[3])));
            return;
        }

        float rotation = 0;
        if (args.Length >= 5 && !float.TryParse(args[4], out rotation))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-float", ("arg", args[4])));
            return;
        }

        var storeUids = false;
        if (args.Length >= 6 && !bool.TryParse(args[5], out storeUids))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-bool", ("arg", args[5])));
            return;
        }

        var opts = new DeserializationOptions { StoreYamlUids = storeUids };
        var path = new ResPath(args[1]);
        _loader.TryLoadMapWithId(mapId, path, out _, out _, opts, new Vector2(x, y), new Angle(rotation));

        if (!_map.MapExists(mapId))
        {
            shell.WriteLine(Loc.GetString("cmd-loadmap-error", ("path", args[1])));
            return;
        }

        TryRestoreLinkedMaps(mapId, path, shell);
        shell.WriteLine(Loc.GetString("cmd-loadmap-success", ("mapId", mapId), ("path", args[1])));
    }

    private CompletionResult LoadMapCompletions(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-savemap-id"));
            case 2:
                var opts = CompletionHelper.UserFilePath(args[1], _resources.UserData)
                    .Concat(CompletionHelper.ContentFilePath(args[1], _resources));
                return CompletionResult.FromHintOptions(opts, Loc.GetString("cmd-hint-savemap-path"));
            case 3:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-loadmap-x-position"));
            case 4:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-loadmap-y-position"));
            case 5:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-loadmap-rotation"));
            case 6:
                return CompletionResult.FromHint(Loc.GetString("cmd-hint-loadmap-uids"));
        }

        return CompletionResult.Empty;
    }

    /// <summary>
    /// <c>mapinit</c> is registered after entity systems start, so this cascades from the map that was initialized
    /// instead of replacing the engine command. Companion Z-maps stay frozen if only the surface is initialized.
    /// </summary>
    private void OnZLevelMapInit(Entity<DHZLevelComponent> ent, ref MapInitEvent args)
    {
        if (_initializingStack || ent.Comp.Stack <= 0)
            return;

        _initializingStack = true;
        try
        {
            foreach (var (levelMap, _) in _z.Levels(ent.Comp.Stack))
            {
                if (levelMap == ent.Owner)
                    continue;

                var mapId = Transform(levelMap).MapID;
                if (!_map.MapExists(mapId))
                    continue;

                if (!_map.IsInitialized(mapId))
                    _map.InitializeMap(mapId);
                else if (_map.IsPaused(mapId))
                    _map.SetPaused(mapId, false);
            }

            _transit.InheritStackAtmosphere(ent.Comp.Stack);
        }
        finally
        {
            _initializingStack = false;
        }
    }
}
