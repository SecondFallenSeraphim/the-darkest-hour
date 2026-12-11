using System.Numerics;
using Content.Server._DarkestHour.Fortifications;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._DarkestHour.Fortifications;
using Content.Shared.Atmos;
using Content.Shared.Maps;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._DarkestHour.Levels;

/// <summary>P4a/P4b smoke: diggable rock dig-out + breathable outside mix on Z-style grids.</summary>
[TestFixture]
public sealed class DHTerminusDigAtmosTest : GameTest
{
    [Test]
    public async Task DiggableRockClearsToExcavation()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            mapSystem.CreateMap(out var mapId);
            var grid = mapSystem.CreateGridEntity(mapId);
            var digTile = new Tile(((ContentTileDefinition) tileDef["DHFloorDiggableRock"]).TileId);
            mapSystem.SetTile(grid, new Vector2i(0, 0), digTile);

            var rock = entityManager.SpawnEntity("DHDiggableRock",
                new MapCoordinates(new Vector2(0.5f, 0.5f), mapId));
            Assert.That(entityManager.HasComponent<DHDiggableRockComponent>(rock), Is.True);

            server.System<DHDigSystem>().DigOutRock((rock, entityManager.GetComponent<DHDiggableRockComponent>(rock)));

            var foundExcavation = false;
            var query = entityManager.EntityQueryEnumerator<DHExcavationComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.MapID == mapId)
                    foundExcavation = true;
            }

            Assert.That(foundExcavation, Is.True);
            Assert.That(mapSystem.GetTileRef(grid, new Vector2i(0, 0)).Tile.TypeId,
                Is.EqualTo(digTile.TypeId));
        });
    }

    [Test]
    public async Task BunkerOutsideMixIsNotVacuum()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();

        await server.WaitAssertion(() =>
        {
            var map = mapSystem.CreateMap(out var mapId);
            var grid = mapSystem.CreateGridEntity(mapId);

            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.82f;
            moles[(int) Gas.Nitrogen] = 82.10f;
            var mix = new GasMixture(moles, 308f);
            atmos.SetMapAtmosphere(map, false, mix);
            atmos.SetGridOutsideMixture(grid.Owner, mix);

            Assert.That(entityManager.TryGetComponent<DHGridMapAtmosphereComponent>(grid.Owner, out var outside),
                Is.True);
            Assert.That(outside!.Mixture, Is.Not.Null);
            Assert.That(outside.Mixture!.Pressure, Is.GreaterThan(Atmospherics.WarningLowPressure));
            Assert.That(outside.Mixture.GetMoles(Gas.Oxygen), Is.GreaterThan(1f));
        });
    }
}
