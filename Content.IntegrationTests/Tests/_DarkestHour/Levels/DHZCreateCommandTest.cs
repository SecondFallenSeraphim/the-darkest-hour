using Content.Server._DarkestHour.Levels;
using Content.Server._DarkestHour.Mapping;
using Content.IntegrationTests.Fixtures;
using Content.Shared._DarkestHour.Levels;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._DarkestHour.Levels;

/// <summary>
/// Mapping loads paused single-Z maps. Creating the next Z must keep that surface as level 0.
/// </summary>
[TestFixture]
public sealed class DHZCreateCommandTest : GameTest
{
    [Test]
    public async Task PausedMapCreateMinusOneLinksStackAndSavemapKeepsGround()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var loader = entityManager.System<MapLoaderSystem>();
        var console = server.ResolveDependency<IConsoleHost>();
        var resources = server.ResolveDependency<IResourceManager>();

        MapId surfaceId = default;
        EntityUid surface = default;
        EntityUid lower = default;
        MapId lowerId = default;

        await server.WaitAssertion(() =>
        {
            var opts = DeserializationOptions.Default with { InitializeMaps = false };
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/_DarkestHour/Walden/val18e_hermetic.yml"),
                out var loaded, out _, opts), Is.True);
            surface = loaded!.Value.Owner;
            surfaceId = entityManager.GetComponent<TransformComponent>(surface).MapID;
            Assert.That(mapSystem.IsPaused(surfaceId), Is.True, "Mapping maps load paused.");

            console.ExecuteCommand($"dhzcreate {surfaceId} -1");

            var z = server.System<DHZLevelSystem>();
            Assert.That(z.TryGetLevel(surface, out var ground), Is.True);
            Assert.That(ground.Level, Is.EqualTo(0));
            Assert.That(ground.Stack, Is.GreaterThan(0));

            var levels = z.Levels(ground.Stack);
            Assert.That(levels.Exists(entry => entry.Level == 0 && entry.Map == surface), Is.True,
                "Paused surface must stay level 0. Levels: " +
                string.Join(", ", levels.ConvertAll(e =>
                    $"{e.Level}:{entityManager.GetComponent<TransformComponent>(e.Map).MapID}")));

            lower = z.LevelMap(ground.Stack, -1)!.Value;
            lowerId = entityManager.GetComponent<TransformComponent>(lower).MapID;
            Assert.That(mapSystem.IsPaused(lowerId), Is.True, "New mapping level stays paused with the surface.");
            Assert.That(z.TryGetAdjacentMap(surface, -1, out var down), Is.True);
            Assert.That(down, Is.EqualTo(lower));
            Assert.That(z.TryGetAdjacentMap(lower, 1, out var up), Is.True);
            Assert.That(up, Is.EqualTo(surface));

            mapSystem.CreateGridEntity(lowerId);
        });

        await server.WaitAssertion(() =>
        {
            var ghost = entityManager.Spawn("MobObserver", new MapCoordinates(0.5f, 0.5f, surfaceId));
            var transit = server.System<DHZTransitSystem>();
            Assert.That(transit.StepLevel(ghost, -1), Is.True, "Down from surface to -1");
            Assert.That(entityManager.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(lower));
            Assert.That(transit.StepLevel(ghost, 1), Is.True, "Up from -1 to surface");
            Assert.That(entityManager.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(surface));
        });

        var primary = new ResPath("/Maps/Test/DHCreateZPaused.yml");
        var under = new ResPath("/Maps/Test/DHCreateZPaused_m1.yml");
        await server.WaitAssertion(() =>
        {
            resources.UserData.CreateDir(primary.Directory);
            Assert.That(server.System<DHMapSaveSystem>().TrySaveWithLinked(surfaceId, primary), Is.True);
            Assert.That(resources.UserData.Exists(primary), Is.True, "Surface file must be written");
            Assert.That(resources.UserData.Exists(under), Is.True, "Companion _m1 must be written");
        });
    }

    [Test]
    public async Task PausedMapCreatePlusOneThroughPlusFourStayLinked()
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var loader = entityManager.System<MapLoaderSystem>();
        var console = server.ResolveDependency<IConsoleHost>();
        var resources = server.ResolveDependency<IResourceManager>();

        await server.WaitAssertion(() =>
        {
            var opts = DeserializationOptions.Default with { InitializeMaps = false };
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/_DarkestHour/Walden/val18e_hermetic.yml"),
                out var loaded, out _, opts), Is.True);
            var surface = loaded!.Value.Owner;
            var surfaceId = entityManager.GetComponent<TransformComponent>(surface).MapID;
            var z = server.System<DHZLevelSystem>();

            foreach (var level in new[] { 1, 2, 3, 4 })
            {
                console.ExecuteCommand($"dhzcreate {surfaceId} +{level}");
                Assert.That(z.TryGetLevel(surface, out var ground), Is.True);
                Assert.That(ground.Level, Is.EqualTo(0));
                var created = z.LevelMap(ground.Stack, level);
                Assert.That(created, Is.Not.Null, $"Missing +{level}");
                mapSystem.CreateGridEntity(entityManager.GetComponent<TransformComponent>(created!.Value).MapID);
            }

            Assert.That(z.TryGetLevel(surface, out var stack), Is.True);
            Assert.That(z.Levels(stack.Stack).ConvertAll(entry => entry.Level), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));

            var ghost = entityManager.Spawn("MobObserver", new MapCoordinates(0.5f, 0.5f, surfaceId));
            var transit = server.System<DHZTransitSystem>();
            for (var i = 0; i < 4; i++)
                Assert.That(transit.StepLevel(ghost, 1), Is.True, $"Up step {i}");
            for (var i = 0; i < 4; i++)
                Assert.That(transit.StepLevel(ghost, -1), Is.True, $"Down step {i}");
            Assert.That(entityManager.GetComponent<TransformComponent>(ghost).MapUid, Is.EqualTo(surface));

            var primary = new ResPath("/Maps/Test/DHCreateZPausedUp.yml");
            resources.UserData.CreateDir(primary.Directory);
            Assert.That(server.System<DHMapSaveSystem>().TrySaveWithLinked(surfaceId, primary), Is.True);
            Assert.That(resources.UserData.Exists(primary), Is.True);
            foreach (var level in new[] { 1, 2, 3, 4 })
            {
                Assert.That(resources.UserData.Exists(new ResPath($"/Maps/Test/DHCreateZPausedUp_p{level}.yml")),
                    Is.True, $"Missing companion _p{level}");
            }
        });
    }
}
