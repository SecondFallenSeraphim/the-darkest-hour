using System.Numerics;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Shuttles.Rift;

/// <summary>
/// Asteroid map icons become collidable rocks when a ship flies close.
/// Tracks one embodiment per (system, bodyId).
/// </summary>
public sealed class DHSpaceAsteroidSystem : EntitySystem
{
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private readonly Dictionary<(string System, string Body), EntityUid> _spawned = new();
    private float _accum;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accum += frameTime;
        if (_accum < 1f)
            return;
        _accum = 0f;

        PruneDead();

        var maps = EntityQueryEnumerator<DHStarSystemMapComponent, MapComponent>();
        while (maps.MoveNext(out var mapUid, out var star, out _))
        {
            if (star.System is not { } systemId || !_proto.TryIndex(systemId, out DHStarSystemPrototype? system))
                continue;

            if (!_celestial.TryGetSystem(mapUid, out _, out var origin))
                continue;

            foreach (var body in system.Bodies)
            {
                if (body.Kind != DHCelestialKind.Asteroid)
                    continue;

                var key = (system.ID, body.Id);
                var worldPos = origin + body.Position;
                var nearest = NearestShipDistance(mapUid, worldPos);

                if (_spawned.TryGetValue(key, out var existing))
                {
                    if (!Exists(existing))
                    {
                        _spawned.Remove(key);
                    }
                    else if (nearest > DHSpaceAsteroid.DespawnRangeMeters)
                    {
                        QueueDel(existing);
                        _spawned.Remove(key);
                    }

                    continue;
                }

                if (nearest <= DHSpaceAsteroid.SpawnRangeMeters)
                    SpawnRock(key, mapUid, worldPos, body);
            }
        }
    }

    private void SpawnRock((string System, string Body) key, EntityUid mapUid, Vector2 worldPos, DHCelestialBody body)
    {
        if (!TryComp(mapUid, out MapComponent? map))
            return;

        var rock = Spawn(DHSpaceAsteroid.RockProto, new MapCoordinates(worldPos, map.MapId));
        var asteroid = EnsureComp<DHSpaceAsteroidComponent>(rock);
        asteroid.BodyId = body.Id;
        asteroid.SystemId = key.System;
        _meta.SetEntityName(rock, Loc.GetString(body.Name));
        _spawned[key] = rock;
    }

    private float NearestShipDistance(EntityUid mapUid, Vector2 worldPos)
    {
        var best = float.MaxValue;
        var query = EntityQueryEnumerator<ShuttleComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;
            var d = (_xform.GetWorldPosition(xform) - worldPos).Length();
            if (d < best)
                best = d;
        }

        return best;
    }

    private void PruneDead()
    {
        List<(string, string)>? dead = null;
        foreach (var (key, uid) in _spawned)
        {
            if (Exists(uid))
                continue;
            dead ??= new List<(string, string)>();
            dead.Add(key);
        }

        if (dead == null)
            return;

        foreach (var key in dead)
            _spawned.Remove(key);
    }
}
