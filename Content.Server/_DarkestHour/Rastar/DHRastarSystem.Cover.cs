using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Rastar;

public sealed partial class DHRastarSystem
{
    private static readonly EntProtoId CoverProto = "DHRastarCover";

    /// <summary>Урон отмирания клетке без узла рядом, за такт.</summary>
    private static readonly DamageSpecifier Wither = new() { DamageDict = { ["Cellular"] = 4 } };

    /// <summary>Лечение тел Растара на покрове, за такт.</summary>
    private static readonly DamageSpecifier Mend = new()
    {
        DamageDict =
        {
            ["Blunt"] = -2, ["Slash"] = -2, ["Piercing"] = -2, ["Heat"] = -1.5, ["Caustic"] = -1, ["Cellular"] = -1,
        },
    };

    private readonly List<(EntityUid Grid, Vector2 Position, float Radius, bool Boosted)> _sources = new();
    private readonly Queue<(Vector2i Tile, int Depth)> _bfs = new();
    private readonly HashSet<Vector2i> _visited = new();

    private void UpdateCover()
    {
        _sources.Clear();
        var sources = EntityQueryEnumerator<DHRastarSourceComponent, TransformComponent>();
        while (sources.MoveNext(out var uid, out var source, out var xform))
        {
            if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            _sources.Add((gridUid, xform.LocalPosition, source.Radius + 0.5f, source.BoostUntil > _timing.CurTime));
            Grow((gridUid, grid), _map.TileIndicesFor(gridUid, grid, xform.Coordinates), source);
        }

        // Клетки без ядра или узла рядом отмирают.
        var covers = EntityQueryEnumerator<DHRastarCoverComponent, TransformComponent>();
        while (covers.MoveNext(out var uid, out _, out var xform))
        {
            if (!Fed(xform))
                _damageable.TryChangeDamage(uid, Wither, ignoreResistances: true, interruptsDoAfters: false);
        }

        // Тела Растара на покрове заживают.
        var bodies = EntityQueryEnumerator<DHRastarComponent, MobStateComponent, DamageableComponent>();
        while (bodies.MoveNext(out var uid, out _, out _, out _))
        {
            if (_mobState.IsDead(uid) || !OnCover(uid))
                continue;

            _damageable.TryChangeDamage(uid, Mend, ignoreResistances: true, interruptsDoAfters: false);
            var xform = Transform(uid);
            // Resin walker (Sporebearer) / Barkplate cover mend — refresh each growth tick.
            if (TryComp<DHRastarEvolutionComponent>(uid, out var evo) && evo.Form == DHRastarForm.Sporebearer)
                _speed.RefreshMovementSpeedModifiers(uid);
            if (TryComp<DHRastarGuardComponent>(uid, out var bark) &&
                bark.SpeedMultiplier < 1f && _timing.CurTime < bark.Until)
                _damageable.TryChangeDamage(uid, Mend, ignoreResistances: true, interruptsDoAfters: false);
            foreach (var (grid, position, _, boosted) in _sources)
            {
                if (!boosted || xform.GridUid != grid || Vector2.DistanceSquared(xform.LocalPosition, position) > 16f)
                    continue;

                _damageable.TryChangeDamage(uid, Mend, ignoreResistances: true, interruptsDoAfters: false);
                break;
            }
        }
    }

    private bool Fed(TransformComponent xform)
    {
        foreach (var (grid, position, radius, _) in _sources)
        {
            if (xform.GridUid == grid && Vector2.DistanceSquared(xform.LocalPosition, position) <= radius * radius)
                return true;
        }

        return false;
    }

    /// <summary>Волна от источника: ближайшие свободные клетки без покрова зарастают первыми.</summary>
    private void Grow(Entity<MapGridComponent> grid, Vector2i origin, DHRastarSourceComponent source)
    {
        _bfs.Clear();
        _visited.Clear();
        _bfs.Enqueue((origin, 0));
        _visited.Add(origin);

        var grown = 0;
        while (_bfs.TryDequeue(out var current) && grown < source.GrowthPerTick)
        {
            var (tile, depth) = current;
            if (!HasCover(grid, tile))
            {
                Spawn(CoverProto, _map.GridTileToLocal(grid, grid, tile));
                grown++;
            }

            if (depth >= source.Radius)
                continue;

            foreach (var next in new[] { tile + Vector2i.Up, tile + Vector2i.Down, tile + Vector2i.Left, tile + Vector2i.Right })
            {
                if ((next - origin).LengthSquared > source.Radius * source.Radius || !_visited.Add(next) ||
                    !Passable(grid, next))
                {
                    continue;
                }

                _bfs.Enqueue((next, depth + 1));
            }
        }
    }

    /// <summary>Покров не растёт в космос и сквозь стены и закрытые двери.</summary>
    private bool Passable(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return false;

        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (TryComp<AirtightComponent>(ent.Value, out var airtight) && airtight.AirBlocked)
                return false;
        }

        return true;
    }
}
