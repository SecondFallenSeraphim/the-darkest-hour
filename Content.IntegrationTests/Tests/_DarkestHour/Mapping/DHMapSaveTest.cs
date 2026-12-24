using Content.Server._DarkestHour.Mapping;
using Content.IntegrationTests.Fixtures;
using Content.Shared._DarkestHour.Levels;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._DarkestHour.Mapping;

[TestFixture]
public sealed class DHMapSaveTest : GameTest
{
    [Test]
    public async Task OnkCarrierDeckLoads()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var loader = entityManager.System<MapLoaderSystem>();

        await server.WaitAssertion(() =>
        {
            var map = mapSystem.CreateMap(out var mapId);
            try
            {
                Assert.That(loader.TryLoadGrid(mapId, new ResPath("/Maps/_DarkestHour/Distress/onk_carrier_deck.yml"), out _), Is.True);
            }
            finally
            {
                entityManager.DeleteEntity(map);
            }
        });
    }

    [Test]
    public async Task SavemapPersistsLinkedZLevelsBesidePrimary()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var primary = new ResPath("/Maps/Test/DHColony.yml");
        var upperPath = new ResPath("/Maps/Test/DHColony_p1.yml");

        await server.WaitAssertion(() =>
        {
            resources.UserData.CreateDir(primary.Directory);

            var ground = mapSystem.CreateMap(out var groundMapId);
            var upper = mapSystem.CreateMap(out var upperMapId);
            mapSystem.CreateGridEntity(groundMapId);
            mapSystem.CreateGridEntity(upperMapId);

            var groundLevel = entityManager.AddComponent<DHZLevelComponent>(ground);
            groundLevel.Stack = 42;
            groundLevel.Level = 0;
            groundLevel.MapKey = "ground";
            groundLevel.MapAboveKey = "level-1";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 42;
            upperLevel.Level = 1;
            upperLevel.MapKey = "level-1";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(42);

            Assert.That(server.System<DHMapSaveSystem>().TrySaveWithLinked(groundMapId, primary), Is.True);
            Assert.That(resources.UserData.Exists(primary), Is.True);
            Assert.That(resources.UserData.Exists(upperPath), Is.True);

            // Saving from an upper-level map id still writes the ground file as primary.
            Assert.That(server.System<DHMapSaveSystem>().TrySaveWithLinked(upperMapId, primary), Is.True);
            Assert.That(resources.UserData.Exists(primary), Is.True);
            Assert.That(resources.UserData.Exists(upperPath), Is.True);
        });
    }

    [Test]
    public async Task SavemapWithoutStackRemainsSingleFile()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var path = new ResPath("/Maps/Test/DHPlain.yml");

        await server.WaitAssertion(() =>
        {
            resources.UserData.CreateDir(path.Directory);
            mapSystem.CreateMap(out var mapId);
            mapSystem.CreateGridEntity(mapId);

            Assert.That(server.System<DHMapSaveSystem>().TrySaveWithLinked(mapId, path), Is.True);
            Assert.That(resources.UserData.Exists(path), Is.True);
            Assert.That(resources.UserData.Exists(new ResPath("/Maps/Test/DHPlain_p1.yml")), Is.False);
        });
    }
}
