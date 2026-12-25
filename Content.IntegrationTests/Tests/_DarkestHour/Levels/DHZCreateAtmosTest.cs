using Content.Server._DarkestHour.Levels;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.Console;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._DarkestHour.Levels;

/// <summary>
/// Mapping +1 of a breathable surface must keep that surface air on empty tiles.
/// Space Z levels stay vacuum.
/// </summary>
[TestFixture]
public sealed class DHZCreateAtmosTest : GameTest
{
    [Test]
    public async Task MappingPlusOneCopiesBreathableSurfaceAtmosphere()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var console = server.ResolveDependency<IConsoleHost>();

        EntityUid emptyMarker = default;
        MapId upperId = default;

        await server.WaitAssertion(() =>
        {
            var ground = mapSystem.CreateMap(out var groundMapId, runMapInit: false);
            mapSystem.SetPaused(groundMapId, true);
            var groundGrid = mapSystem.CreateGridEntity(groundMapId);
            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));

            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.82f;
            moles[(int) Gas.Nitrogen] = 82.10f;
            atmos.SetMapAtmosphere(ground, false, new GasMixture(moles, Atmospherics.T20C));

            var created = server.System<DHZTransitSystem>().CreateEmptyLevel(ground, 1, out var error);
            Assert.That(created, Is.Not.Null, error);
            var upper = created.Value;
            upperId = entityManager.GetComponent<TransformComponent>(upper).MapID;
            var upperGrid = mapSystem.CreateGridEntity(upperId);
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            Assert.That(entityManager.HasComponent<MapAtmosphereComponent>(upper), Is.True,
                "New mapping +1 of a breathable surface must receive map atmosphere.");

            emptyMarker = entityManager.Spawn("MobObserver", new MapCoordinates(1.5f, 0.5f, upperId));
            AssertBreathable(atmos, emptyMarker, "empty mapping +1 tile before mapinit");

            console.ExecuteCommand($"mapinit {groundMapId}");
            Assert.That(mapSystem.IsInitialized(upperId), Is.True);
            Assert.That(mapSystem.IsPaused(upperId), Is.False);
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            AssertBreathable(atmos, emptyMarker, "empty mapping +1 tile after mapinit");
        });
    }

    [Test]
    public async Task MappingPlusOneOfSpaceMapStaysVacuum()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var console = server.ResolveDependency<IConsoleHost>();

        EntityUid emptyMarker = default;

        await server.WaitAssertion(() =>
        {
            var ground = mapSystem.CreateMap(out var groundMapId, runMapInit: false);
            mapSystem.SetPaused(groundMapId, true);
            var groundGrid = mapSystem.CreateGridEntity(groundMapId);
            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));
            atmos.SetMapAtmosphere(ground, true, GasMixture.SpaceGas);

            var created = server.System<DHZTransitSystem>().CreateEmptyLevel(ground, 1, out var error);
            Assert.That(created, Is.Not.Null, error);
            var upper = created.Value;
            var upperId = entityManager.GetComponent<TransformComponent>(upper).MapID;
            var upperGrid = mapSystem.CreateGridEntity(upperId);
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            emptyMarker = entityManager.Spawn("MobObserver", new MapCoordinates(1.5f, 0.5f, upperId));
            AssertVacuum(atmos, emptyMarker, "empty space +1 tile before mapinit");

            console.ExecuteCommand($"mapinit {groundMapId}");
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            AssertVacuum(atmos, emptyMarker, "empty space +1 tile after mapinit");
        });
    }

    [Test]
    public async Task MappingLoadLostAngelsThenCreatePlusOneKeepsBreathableAir()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var loader = entityManager.System<MapLoaderSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var console = server.ResolveDependency<IConsoleHost>();

        EntityUid emptyMarker = default;

        await server.WaitAssertion(() =>
        {
            var opts = DeserializationOptions.Default with { InitializeMaps = false };
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/_DarkestHour/Uprising/lost_angels.yml"),
                out var loaded, out _, opts), Is.True);
            var surface = loaded.Value.Owner;
            var surfaceId = entityManager.GetComponent<TransformComponent>(surface).MapID;
            Assert.That(mapSystem.IsPaused(surfaceId), Is.True);
            Assert.That(entityManager.HasComponent<MapAtmosphereComponent>(surface), Is.True,
                "Lost Angels mapping map should load with MapAtmosphere.");

            var created = server.System<DHZTransitSystem>().CreateEmptyLevel(surface, 1, out var error);
            Assert.That(created, Is.Not.Null, error);
            var upper = created.Value;
            var upperId = entityManager.GetComponent<TransformComponent>(upper).MapID;
            var upperGrid = mapSystem.CreateGridEntity(upperId);
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            emptyMarker = entityManager.Spawn("MobObserver", new MapCoordinates(1.5f, 0.5f, upperId));
            AssertBreathable(atmos, emptyMarker, "empty Lost Angels +1 tile before mapinit");

            console.ExecuteCommand($"mapinit {surfaceId}");
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            AssertBreathable(atmos, emptyMarker, "empty Lost Angels +1 tile after mapinit");
        });
    }

    [Test]
    public async Task MappingPlusOneCreatedBeforeSurfaceAtmosInheritsAirOnMapInit()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var console = server.ResolveDependency<IConsoleHost>();

        EntityUid emptyMarker = default;

        await server.WaitAssertion(() =>
        {
            var ground = mapSystem.CreateMap(out var groundMapId, runMapInit: false);
            mapSystem.SetPaused(groundMapId, true);
            var groundGrid = mapSystem.CreateGridEntity(groundMapId);
            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));

            var created = server.System<DHZTransitSystem>().CreateEmptyLevel(ground, 1, out var error);
            Assert.That(created, Is.Not.Null, error);
            var upper = created.Value;
            var upperId = entityManager.GetComponent<TransformComponent>(upper).MapID;

            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.82f;
            moles[(int) Gas.Nitrogen] = 82.10f;
            atmos.SetMapAtmosphere(ground, false, new GasMixture(moles, Atmospherics.T20C));

            var upperGrid = mapSystem.CreateGridEntity(upperId);
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));
            emptyMarker = entityManager.Spawn("MobObserver", new MapCoordinates(1.5f, 0.5f, upperId));

            console.ExecuteCommand($"mapinit {groundMapId}");
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            AssertBreathable(atmos, emptyMarker,
                "mapping +1 created before surface setmapatmos must inherit breathable air");
        });
    }

    [Test]
    public async Task MappingLoadVal18ePlusOneStaysVacuum()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var loader = entityManager.System<MapLoaderSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var console = server.ResolveDependency<IConsoleHost>();

        EntityUid emptyMarker = default;

        await server.WaitAssertion(() =>
        {
            var opts = DeserializationOptions.Default with { InitializeMaps = false };
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/_DarkestHour/Walden/val18e_hermetic.yml"),
                out var loaded, out _, opts), Is.True);
            var surface = loaded.Value.Owner;
            var surfaceId = entityManager.GetComponent<TransformComponent>(surface).MapID;
            Assert.That(entityManager.HasComponent<MapAtmosphereComponent>(surface), Is.False);

            var created = server.System<DHZTransitSystem>().CreateEmptyLevel(surface, 1, out var error);
            Assert.That(created, Is.Not.Null, error);
            var upper = created.Value;
            var upperId = entityManager.GetComponent<TransformComponent>(upper).MapID;
            var upperGrid = mapSystem.CreateGridEntity(upperId);
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));
            emptyMarker = entityManager.Spawn("MobObserver", new MapCoordinates(1.5f, 0.5f, upperId));

            console.ExecuteCommand($"mapinit {surfaceId}");
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            AssertVacuum(atmos, emptyMarker, "val18e +1 empty tile stays vacuum like the surface");
        });
    }

    private static void AssertBreathable(AtmosphereSystem atmos, EntityUid marker, string because)
    {
        var mix = atmos.GetTileMixture(marker, excite: false);
        Assert.That(mix, Is.Not.Null, because);
        Assert.That(mix.Pressure, Is.GreaterThan(Atmospherics.WarningLowPressure), because);
        Assert.That(mix.GetMoles(Gas.Oxygen), Is.GreaterThan(1f), because);
    }

    private static void AssertVacuum(AtmosphereSystem atmos, EntityUid marker, string because)
    {
        var mix = atmos.GetTileMixture(marker, excite: false);
        Assert.That(mix, Is.Not.Null, because);
        Assert.That(mix.GetMoles(Gas.Oxygen), Is.EqualTo(0f), because);
        Assert.That(mix.Pressure, Is.LessThan(Atmospherics.WarningLowPressure), because);
    }
}
