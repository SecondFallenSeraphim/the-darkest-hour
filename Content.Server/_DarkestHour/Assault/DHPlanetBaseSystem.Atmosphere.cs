using System.Collections.Generic;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Explosion.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// P4a: нормализация атмосферы Z. Герметичные −1/−2 — non-space fills + diggable rock zones;
/// крыши/улица (+уровни) — outdoor mixture на Space через <see cref="AtmosphereSystem.SetGridOutsideMixture"/>.
/// </summary>
public sealed partial class DHPlanetBaseSystem
{
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly ProtoId<ContentTileDefinition> DiggableRockTile = "DHFloorDiggableRock";
    private static readonly ProtoId<ContentTileDefinition> HermeticFillTile = "Plating";
    private static readonly EntProtoId DiggableRockProto = "DHDiggableRock";

    private static readonly Vector2i[] Neighbours =
    [
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    ];

    /// <summary>
    /// После загрузки уровня: гибрид atmos + (под землёй) зоны целины для dig.
    /// </summary>
    private void NormalizeLevelSpace(EntityUid grid, DHCelestialBody body, bool underground)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var moles = BodyMoles(body);
        var mixture = new GasMixture(moles, body.SurfaceTemperature);
        mixture.MarkImmutable();

        if (underground)
            SealHermeticAndSeedDiggableRock((grid, gridComp));

        // Space/«за бортом» грида — воздух тела, не вакуум от Space tile0.
        _atmos.SetGridOutsideMixture(grid, mixture);

        EnsureComp<ExplosionAirtightGridComponent>(grid);
        if (TryComp<GridAtmosphereComponent>(grid, out var atmos))
            _atmos.RebuildGridAtmosphere((grid, atmos, gridComp));
        else
            FillAir(grid);

        RefreshExplosionAirtight(grid, gridComp);
    }

    private static float[] BodyMoles(DHCelestialBody body)
    {
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        foreach (var (gas, amount) in body.SurfaceGases)
            moles[(int) gas] = amount;
        return moles;
    }

    /// <summary>
    /// Space у бункера → diggable rock (целина); остальной Space чанков → plating (герметика).
    /// </summary>
    private void SealHermeticAndSeedDiggableRock(Entity<MapGridComponent> grid)
    {
        var digFloor = new Tile(((ContentTileDefinition) _tileDef[DiggableRockTile]).TileId);
        var hermetic = new Tile(((ContentTileDefinition) _tileDef[HermeticFillTile]).TileId);

        var content = new HashSet<Vector2i>();
        var spaceSet = new HashSet<Vector2i>();
        var enumerator = _map.GetAllTiles(grid.Owner, grid.Comp);
        while (enumerator.MoveNext(out var tile))
        {
            if (tile.Value.Tile.IsEmpty)
                continue;

            if (_turf.IsSpace(tile.Value))
                spaceSet.Add(tile.Value.GridIndices);
            else
                content.Add(tile.Value.GridIndices);
        }

        if (content.Count == 0 || spaceSet.Count == 0)
            return;

        const int maxDepth = 10;
        const int maxRocks = 2000;

        var dist = new Dictionary<Vector2i, int>(content.Count * 4);
        var queue = new Queue<Vector2i>(content.Count);
        foreach (var tile in content)
        {
            dist[tile] = 0;
            queue.Enqueue(tile);
        }

        var diggable = new List<Vector2i>();
        var sealedTiles = new List<(Vector2i, Tile)>();

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            var d = dist[cur];
            if (d >= maxDepth)
                continue;

            foreach (var offset in Neighbours)
            {
                var next = cur + offset;
                if (dist.ContainsKey(next) || !spaceSet.Contains(next))
                    continue;

                var nextDist = d + 1;
                dist[next] = nextDist;
                queue.Enqueue(next);
                spaceSet.Remove(next);

                // Близко к бункеру — целина (копáть); дальше в BFS — plating-кольцо (герметика от дальнего Space).
                if (nextDist <= 8 && diggable.Count < maxRocks)
                {
                    diggable.Add(next);
                    sealedTiles.Add((next, digFloor));
                }
                else
                {
                    sealedTiles.Add((next, hermetic));
                }
            }
        }

        // Дальний Space оставляем Space: SetGridOutsideMixture даёт воздух тела вместо вакуума.
        // Полный bake целины в terminus3_build.py — follow-up.

        if (sealedTiles.Count > 0)
            _map.SetTiles(grid.Owner, grid.Comp, sealedTiles);

        foreach (var indices in diggable)
        {
            var coords = _map.GridTileToLocal(grid.Owner, grid.Comp, indices);
            var rock = Spawn(DiggableRockProto, coords);
            var xform = Transform(rock);
            if (!xform.Anchored)
                _transform.AnchorEntity((rock, xform));
        }

        Log.Info(
            $"Terminus Z atmos/dig: sealed {sealedTiles.Count} Space tiles, seeded {diggable.Count} diggable rocks on {ToPrettyString(grid)}");
    }

    private void RefreshExplosionAirtight(EntityUid grid, MapGridComponent gridComp)
    {
        var query = EntityQueryEnumerator<AirtightComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var airtight, out var xform))
        {
            if (xform.GridUid != grid || !airtight.AirBlocked)
                continue;

            var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            _explosion.UpdateAirtightMap(grid, gridComp, tile);
        }
    }
}
