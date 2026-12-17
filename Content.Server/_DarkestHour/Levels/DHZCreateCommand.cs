using System.Globalization;
using Content.Server.Administration;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._DarkestHour.Levels;

/// <summary>
/// Admin/debug: create a missing Z-level linked into the source map's stack (same path as
/// <see cref="DHZTransitSystem.CreateEmptyLevel"/> — parallax/map-atmo from ground, roofs via <c>dhzroofs</c>).
/// Savemap-compatible: plain <c>savemap</c> writes the new level beside the primary path.
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZCreateCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public override string Command => "dhcreatez";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        DHZCreateCommandHelper.Execute(shell, args, EntityManager, _z, _transit, _map);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return DHZCreateCommandHelper.GetCompletion(args, EntityManager);
    }
}

/// <summary>Alias for <see cref="DHZCreateCommand"/>.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZCreateAliasCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public override string Command => "dhzcreate";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        DHZCreateCommandHelper.Execute(shell, args, EntityManager, _z, _transit, _map);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return DHZCreateCommandHelper.GetCompletion(args, EntityManager);
    }
}

internal static class DHZCreateCommandHelper
{
    public static void Execute(
        IConsoleShell shell,
        string[] args,
        IEntityManager entities,
        DHZLevelSystem z,
        DHZTransitSystem transit,
        SharedMapSystem mapSystem)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Loc.GetString("cmd-dhcreatez-help"));
            return;
        }

        EntityUid sourceMap;
        string levelToken;

        if (args.Length == 1)
        {
            if (shell.Player?.AttachedEntity is not { } player ||
                entities.GetComponent<TransformComponent>(player).MapUid is not { } playerMap)
            {
                shell.WriteError(Loc.GetString("cmd-dhcreatez-no-map"));
                return;
            }

            sourceMap = playerMap;
            levelToken = args[0];
        }
        else if (!TryResolveMap(args[0], entities, mapSystem, out sourceMap))
        {
            shell.WriteError(Loc.GetString("cmd-dhcreatez-bad-map", ("arg", args[0])));
            return;
        }
        else
        {
            levelToken = args[1];
        }

        if (!TryParseLevel(levelToken, sourceMap, z, out var absolute, out var parseError))
        {
            shell.WriteError(Loc.GetString(parseError));
            return;
        }

        if (transit.CreateEmptyLevel(sourceMap, absolute, out var error) is not { } created)
        {
            shell.WriteError(Loc.GetString(error switch
            {
                "exists" => "cmd-dhzlevel-exists",
                "network" => "cmd-dhzlevel-network-error",
                _ => "cmd-dhzlevel-range",
            }));
            return;
        }

        var createdMapId = entities.GetComponent<TransformComponent>(created).MapID;
        shell.WriteLine(Loc.GetString("cmd-dhcreatez-created",
            ("level", absolute),
            ("map", createdMapId.ToString()),
            ("source", entities.GetComponent<TransformComponent>(sourceMap).MapID.ToString())));
    }

    public static CompletionResult GetCompletion(string[] args, IEntityManager entities)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(
                CompletionHelper.MapIds(entities),
                Loc.GetString("cmd-dhcreatez-hint-map-or-level")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-dhcreatez-hint-level")),
            _ => CompletionResult.Empty,
        };
    }

    /// <summary>
    /// Resolve a MapId integer, a map entity NetEntity, or any entity on a map (uses that entity's MapUid).
    /// </summary>
    public static bool TryResolveMap(string token, IEntityManager entities, SharedMapSystem mapSystem, out EntityUid map)
    {
        map = default;

        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mapInt))
        {
            var mapId = new MapId(mapInt);
            if (!mapSystem.MapExists(mapId) || !mapSystem.TryGetMap(mapId, out var mapUid) || mapUid == null)
                return false;

            map = mapUid.Value;
            return true;
        }

        if (!NetEntity.TryParse(token, out var net) ||
            !entities.TryGetEntity(net, out var entity) ||
            entity is not { } uid ||
            !entities.EntityExists(uid))
        {
            return false;
        }

        if (entities.HasComponent<MapComponent>(uid))
        {
            map = uid;
            return true;
        }

        if (entities.GetComponent<TransformComponent>(uid).MapUid is { } fromEntity)
        {
            map = fromEntity;
            return true;
        }

        return false;
    }

    /// <summary>
    /// <c>+1</c>/<c>-2</c> = relative to the source map's current height (carrier-style).
    /// <c>abs:3</c> / <c>@-1</c> / bare <c>3</c> = absolute stack index (−3..8, not 0).
    /// </summary>
    public static bool TryParseLevel(
        string token,
        EntityUid sourceMap,
        DHZLevelSystem z,
        out int absolute,
        out string errorLoc)
    {
        absolute = 0;
        errorLoc = "cmd-dhcreatez-help";
        var text = token.Trim();
        if (text.Length == 0)
            return false;

        var relative = false;
        if (text.StartsWith("abs:", StringComparison.OrdinalIgnoreCase))
        {
            text = text[4..];
        }
        else if (text.StartsWith('@'))
        {
            text = text[1..];
        }
        else if (text[0] is '+' or '-')
        {
            // Explicit sign → relative offset from the source map (matches DHCarrierDecksSystem.LevelAbove).
            relative = true;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            errorLoc = "cmd-dhcreatez-bad-level";
            return false;
        }

        if (relative)
        {
            var baseLevel = z.TryGetLevel(sourceMap, out var here) ? here.Level : 0;
            absolute = baseLevel + value;
        }
        else
        {
            absolute = value;
        }

        if (absolute < DHZLevelComponent.MinLevel || absolute > DHZLevelComponent.MaxLevel || absolute == 0)
        {
            errorLoc = "cmd-dhzlevel-range";
            return false;
        }

        return true;
    }
}
