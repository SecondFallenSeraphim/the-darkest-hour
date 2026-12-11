using System.Numerics;
using Content.Server.Administration;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Carrier;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Administration;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Console;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.HeavyGuns;

/// <summary>
/// Админ: заспавнить тестовый республиканский эсминец (два уровня + турели RAO-400/700)
/// рядом с имперским авианосцем на карте системы.
/// Usage: dhrepublicdestroyer [offsetMeters]
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class DHRepublicDestroyerCommand : LocalizedEntityCommands
{
    public static readonly ResPath HullPath = new("/Maps/_DarkestHour/Shuttles/republic_destroyer.yml");

    /// <summary>Смещение от авианосца по умолчанию (метры мировых координат системы).</summary>
    public const float DefaultOffset = 350f;

    [Dependency] private DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "dhrepublicdestroyer";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var offset = DefaultOffset;
        if (args.Length >= 1 &&
            (!float.TryParse(args[0], System.Globalization.NumberStyles.Float,
                 System.Globalization.CultureInfo.InvariantCulture, out offset) ||
             offset < 50f || offset > 5000f))
        {
            shell.WriteError(Loc.GetString("cmd-dhrepublicdestroyer-help"));
            return;
        }

        if (!TryFindSystemMap(shell, out var systemMap, out var systemId))
        {
            shell.WriteError(Loc.GetString("cmd-dhrepublicdestroyer-no-system"));
            return;
        }

        if (!EntityManager.TryGetComponent<MapComponent>(systemMap, out var mapComp))
        {
            shell.WriteError(Loc.GetString("cmd-dhrepublicdestroyer-no-system"));
            return;
        }

        var spawnAt = FindSpawnPosition(systemMap, offset);
        if (!_loader.TryLoadGrid(mapComp.MapId, HullPath, out var grid, offset: spawnAt))
        {
            shell.WriteError(Loc.GetString("cmd-dhrepublicdestroyer-load-failed", ("path", HullPath.ToString())));
            return;
        }

        var name = Loc.GetString("dh-republic-destroyer-name");
        _meta.SetEntityName(grid.Value, name);

        // Верхняя палуба (*_deck.yml) — тот же механизм, что у авианосца.
        _carrierDecks.LoadDecks(grid.Value, HullPath, station: null);

        if (!EntityManager.HasComponent<ShuttleComponent>(grid.Value))
            EntityManager.EnsureComponent<ShuttleComponent>(grid.Value);

        shell.WriteLine(Loc.GetString("cmd-dhrepublicdestroyer-done",
            ("name", name),
            ("offset", offset.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)),
            ("system", systemId),
            ("x", spawnAt.X.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)),
            ("y", spawnAt.Y.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))));
    }

    private bool TryFindSystemMap(IConsoleShell shell, out EntityUid systemMap, out string systemId)
    {
        systemMap = default;
        systemId = string.Empty;

        if (shell.Player?.AttachedEntity is { } player &&
            EntityManager.GetComponent<TransformComponent>(player).MapUid is { } playerMap &&
            _celestial.TryGetSystem(playerMap, out var playerSystem, out _))
        {
            systemMap = playerMap;
            systemId = playerSystem.ID;
            return true;
        }

        var maps = EntityManager.EntityQueryEnumerator<DHStarSystemMapComponent>();
        while (maps.MoveNext(out var uid, out var comp))
        {
            if (comp.System == null || !_celestial.TryGetSystem(uid, out var proto, out _))
                continue;

            systemMap = uid;
            systemId = proto.ID;
            return true;
        }

        return false;
    }

    private Vector2 FindSpawnPosition(EntityUid systemMap, float offset)
    {
        // Предпочтительно рядом с авианосцем Осады.
        var carriers = EntityManager.EntityQueryEnumerator<DHAssaultCarrierComponent, TransformComponent>();
        while (carriers.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != systemMap)
                continue;

            var pos = _transform.GetWorldPosition(xform);
            return pos + new Vector2(offset, 0f);
        }

        // Иначе — любой шаттл с палубами (корпус авианосца / уже заспавненный эсминец).
        var decks = EntityManager.EntityQueryEnumerator<DHCarrierDecksComponent, TransformComponent>();
        while (decks.MoveNext(out var hull, out _, out var xform))
        {
            if (xform.MapUid != systemMap || EntityManager.HasComponent<DHCarrierDeckComponent>(hull))
                continue;

            var pos = _transform.GetWorldPosition(xform);
            return pos + new Vector2(offset, 0f);
        }

        // Иначе — позиция игрока на карте системы.
        // (shell недоступен здесь — ищем любого игрока на этой карте через Transform не нужно;
        // fallback: начало координат карты / рядом с первым телом.)
        if (_celestial.TryGetSystem(systemMap, out var system, out var origin) &&
            system.Bodies.Count > 0)
        {
            var body = system.Bodies[0];
            return origin + body.Position + new Vector2(body.Radius * 1.2f + offset, 0f);
        }

        return new Vector2(offset, 0f);
    }
}
