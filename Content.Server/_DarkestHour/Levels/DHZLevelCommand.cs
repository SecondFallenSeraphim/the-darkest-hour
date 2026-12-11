using Content.Server.Administration;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._DarkestHour.Levels;

/// <summary>
/// Z-уровни для маппинга: без аргументов — уровни стопки, где стоишь; с номером — пустой уровень в той же стопке
/// (на нём строят этаж и сохраняют грид через savegrid, путь — в Levels базы).
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZLevelCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;

    public override string Command => "dhzlevel";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player || EntityManager.GetComponent<TransformComponent>(player).MapUid is not { } map)
        {
            shell.WriteError(Loc.GetString("cmd-dhzlevel-no-map"));
            return;
        }

        if (args.Length == 0)
        {
            if (!_z.TryGetLevel(map, out var here))
            {
                shell.WriteLine(Loc.GetString("cmd-dhzlevel-no-stack"));
                return;
            }

            foreach (var (levelMap, level) in _z.Levels(here.Stack))
            {
                shell.WriteLine(Loc.GetString("cmd-dhzlevel-entry", ("level", level),
                    ("map", EntityManager.GetComponent<TransformComponent>(levelMap).MapID.ToString())));
            }

            return;
        }

        if (args.Length != 1 || !int.TryParse(args[0], out var number))
        {
            shell.WriteError(Loc.GetString("cmd-dhzlevel-help"));
            return;
        }

        if (_transit.CreateEmptyLevel(map, number, out var error) is not { } created)
        {
            shell.WriteError(Loc.GetString(error switch
            {
                "exists" => "cmd-dhzlevel-exists",
                "network" => "cmd-dhzlevel-network-error",
                _ => "cmd-dhzlevel-range",
            }));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-dhzlevel-created", ("level", number),
            ("map", EntityManager.GetComponent<TransformComponent>(created).MapID.ToString())));
    }
}

/// <summary>Маппинг: перейти на уровень N в той же точке.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZTeleportCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "dhztp";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player || args.Length != 1 || !int.TryParse(args[0], out var level))
        {
            shell.WriteError(Loc.GetString("cmd-dhztp-help"));
            return;
        }

        var at = _transform.GetMapCoordinates(player);
        if (_z.OnLevel(at, level) is not { } destination)
        {
            shell.WriteError(Loc.GetString("cmd-dhztp-no-level"));
            return;
        }

        _transform.SetMapCoordinates(player, destination);
    }
}

/// <summary>Маппинг: загрузить грид в уровень N (уровень создаётся, если его нет) — для правки готового этажа.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZLoadCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;
    [Dependency] private Robust.Shared.EntitySerialization.Systems.MapLoaderSystem _loader = default!;

    public override string Command => "dhzload";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player ||
            EntityManager.GetComponent<TransformComponent>(player).MapUid is not { } map ||
            args.Length != 2 || !int.TryParse(args[0], out var level))
        {
            shell.WriteError(Loc.GetString("cmd-dhzload-help"));
            return;
        }

        EntityUid? levelMap = _z.TryGetLevel(map, out var here) ? _z.LevelMap(here.Stack, level) : null;
        var creationError = (string?) null;
        levelMap ??= _transit.CreateEmptyLevel(map, level, out creationError);
        if (levelMap == null)
        {
            shell.WriteError(Loc.GetString(creationError switch
            {
                "exists" => "cmd-dhzlevel-exists",
                "network" => "cmd-dhzlevel-network-error",
                _ => "cmd-dhzlevel-range",
            }));
            return;
        }

        var mapId = EntityManager.GetComponent<TransformComponent>(levelMap.Value).MapID;
        if (!_loader.TryLoadGrid(mapId, new Robust.Shared.Utility.ResPath(args[1]), out _))
        {
            shell.WriteError(Loc.GetString("cmd-dhzload-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-dhzload-done", ("level", level), ("map", mapId.ToString())));
    }
}

/// <summary>
/// Legacy folder save: non-ground levels as <c>folder/level_N.yml</c>. Prefer plain <c>savemap</c>
/// (saves ground + every linked Z-level / carrier deck beside the primary path).
/// </summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZSaveCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private Content.Server._DarkestHour.Mapping.DHMapSaveSystem _save = default!;

    public override string Command => "dhzsave";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player ||
            EntityManager.GetComponent<TransformComponent>(player).MapUid is not { } map ||
            args.Length != 1 || !_z.TryGetLevel(map, out var here))
        {
            shell.WriteError(Loc.GetString("cmd-dhzsave-help"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-dhzsave-prefer-savemap"));
        _save.TrySaveStack(here.Stack, new Robust.Shared.Utility.ResPath(args[0].TrimEnd('/')), shell,
            Content.Server._DarkestHour.Mapping.DHMapSaveSystem.LinkedPathStyle.LevelFolder);
    }
}

/// <summary>Маппинг: проставить флаги крыши под этажами стопки.</summary>
[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DHZRoofsCommand : LocalizedEntityCommands
{
    [Dependency] private DHZLevelSystem _z = default!;
    [Dependency] private DHZTransitSystem _transit = default!;

    public override string Command => "dhzroofs";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player ||
            EntityManager.GetComponent<TransformComponent>(player).MapUid is not { } map ||
            !_z.TryGetLevel(map, out var here))
        {
            shell.WriteError(Loc.GetString("cmd-dhzlevel-no-stack"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-dhzroofs-done", ("count", _transit.SyncRoofs(here.Stack))));
    }
}
