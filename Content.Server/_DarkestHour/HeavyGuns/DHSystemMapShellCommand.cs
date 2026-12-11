using System.Numerics;
using Content.Server.Administration;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map.Components;

namespace Content.Server._DarkestHour.HeavyGuns;

/// <summary>
/// Тестовый выстрел на карте системы: снаряд + траектория на rift map без реального Strike.
/// Usage: dhmapshell [seconds]
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class DHSystemMapShellCommand : LocalizedEntityCommands
{
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private DHHeavyGunSystem _heavyGuns = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "dhmapshell";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var seconds = 20f;
        if (args.Length >= 1 &&
            (!float.TryParse(args[0], System.Globalization.NumberStyles.Float,
                 System.Globalization.CultureInfo.InvariantCulture, out seconds) ||
             seconds <= 0f || seconds > 600f))
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-help"));
            return;
        }

        DHStarSystemPrototype? system = null;
        Vector2 origin = default;
        EntityUid? systemMap = null;

        if (shell.Player?.AttachedEntity is { } player &&
            EntityManager.GetComponent<TransformComponent>(player).MapUid is { } playerMap &&
            _celestial.TryGetSystem(playerMap, out var playerSystem, out var playerOrigin))
        {
            system = playerSystem;
            origin = playerOrigin;
            systemMap = playerMap;
        }
        else
        {
            var maps = EntityManager.EntityQueryEnumerator<DHStarSystemMapComponent>();
            while (maps.MoveNext(out var uid, out var comp))
            {
                if (comp.System == null || !_celestial.TryGetSystem(uid, out var proto, out var o))
                    continue;

                system = proto;
                origin = o;
                systemMap = uid;
                break;
            }
        }

        if (system == null || systemMap == null)
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-no-system"));
            return;
        }

        var body = system.Bodies.Count > 0 ? system.Bodies[0] : null;
        Vector2 shellOrigin;
        if (shell.Player?.AttachedEntity is { } attached &&
            EntityManager.GetComponent<TransformComponent>(attached).GridUid is { } grid &&
            EntityManager.HasComponent<MapGridComponent>(grid) &&
            EntityManager.GetComponent<TransformComponent>(grid).MapUid == systemMap)
        {
            shellOrigin = _transform.GetWorldPosition(grid) - origin;
        }
        else if (body != null)
        {
            shellOrigin = body.Position + Vector2.UnitX * (body.Radius * 1.08f);
        }
        else
        {
            shell.WriteError(Loc.GetString("cmd-dhmapshell-no-body"));
            return;
        }

        Vector2 shellTarget;
        if (body != null)
        {
            var radial = shellOrigin - body.Position;
            shellTarget = radial.LengthSquared() > 1f
                ? body.Position - Vector2.Normalize(radial) * body.Radius
                : body.Position + Vector2.UnitX * body.Radius;
        }
        else
        {
            shellTarget = shellOrigin + new Vector2(8000f, 0f);
        }

        var id = _heavyGuns.RegisterSystemMapShell(system.ID, shellOrigin, shellTarget, TimeSpan.FromSeconds(seconds),
            friendly: true);
        shell.WriteLine(Loc.GetString("cmd-dhmapshell-done",
            ("id", id),
            ("seconds", seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)),
            ("system", system.ID)));
    }
}
