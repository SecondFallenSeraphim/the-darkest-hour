using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Levels;
using Content.IntegrationTests.Fixtures;
using Content.Shared._DarkestHour.Levels;
using Content.Shared.Actions.Components;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Physics;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.Markdown.Validation;

namespace Content.IntegrationTests.Tests._DarkestHour.Levels;

[TestFixture]
public sealed class DHZLevelVisibilityTest : GameTest
{
    private static readonly EntProtoId LostAngelsStation = "DHStationLostAngels";
    private static readonly EntProtoId RepublicStation = "DHStationRepublicBase";
    private static readonly EntProtoId Observer = "MobObserver";
    private static readonly EntProtoId GhostLevelUpAction = "DHActionGhostLevelUp";
    private static readonly EntProtoId GhostLevelDownAction = "DHActionGhostLevelDown";
    private static readonly EntProtoId Ladder = "DHZLadder";

    [TestCase(false, 1)]
    [TestCase(true, 0)]
    public async Task LowerLevelRequiresLineOfSight(bool addOccluder, int expectedVisibleLevels)
    {
        var pair = Pair;
        var server = pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            var upperMap = mapSystem.CreateMap(out upperMapId);
            var lowerMap = mapSystem.CreateMap(out var lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);

            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upperMap);
            upperLevel.Stack = 1;
            upperLevel.Level = 1;
            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lowerMap);
            lowerLevel.Stack = 1;
            lowerLevel.Level = 0;
            server.System<DHZLevelSystem>().RebuildMapLinks(1);

            for (var x = -5; x <= 5; x++)
            {
                for (var y = -5; y <= 5; y++)
                {
                    if (x != 4 || y != 0)
                        mapSystem.SetTile(upperGrid, new Vector2i(x, y), new Tile(1));
                }

            }

            mapSystem.SetTile(lowerGrid, new Vector2i(4, 0), new Tile(1));

            if (!addOccluder)
                return;

            var wall = entityManager.SpawnEntity(null,
                new MapCoordinates(new Vector2(2.5f, 0.5f), upperMapId));
            var occluder = entityManager.AddComponent<OccluderComponent>(wall);
            entityManager.System<ServerOccluderSystem>().SetPolygon(wall,
            [
                new(-0.25f, -2f),
                new(0.25f, -2f),
                new(0.25f, 2f),
                new(-0.25f, 2f),
            ], occluder);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var visible = new List<(EntityUid Map, int Level)>();
            server.System<DHZLevelSystem>().VisibleLowerLevels(
                new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId), 14, 2, 1, visible);

            Assert.That(visible, Has.Count.EqualTo(expectedVisibleLevels));
        });
    }

    [Test]
    public async Task SyncRoofsCoversEveryLowerFloorUnderUpperFloors()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        MapId lowerMapId = default;
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            var lowerMap = mapSystem.CreateMap(out lowerMapId);
            var upperMap = mapSystem.CreateMap(out upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lowerMap);
            lowerLevel.Stack = 12;
            lowerLevel.Level = 0;
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upperMap);
            upperLevel.Stack = 12;
            upperLevel.Level = 1;

            mapSystem.SetTile(lowerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(lowerGrid, new Vector2i(1, 0), new Tile(1));
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            var transit = server.System<DHZTransitSystem>();
            Assert.That(transit.SyncRoofs(12), Is.EqualTo(1));
            Assert.That(server.System<DHZLevelSystem>().HasRoofFlag(
                new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId)), Is.True);
            Assert.That(server.System<DHZLevelSystem>().HasRoofFlag(
                new MapCoordinates(new Vector2(1.5f, 0.5f), lowerMapId)), Is.False);
        });
    }

    [Test]
    public async Task LadderKitLeansAgainstEdgeNotThroughCeiling()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lowerLadder = default;
        EntityUid upperLadder = default;

        await server.WaitAssertion(() =>
        {
            var lowerMap = mapSystem.CreateMap(out var lowerMapId);
            var upperMap = mapSystem.CreateMap(out var upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lowerMap);
            lowerLevel.Stack = 13;
            lowerLevel.Level = 0;
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upperMap);
            upperLevel.Stack = 13;
            upperLevel.Level = 1;
            server.System<DHZLevelSystem>().RebuildMapLinks(13);

            mapSystem.SetTile(lowerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(lowerGrid, new Vector2i(1, 0), new Tile(1));
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            // Под полом уровня выше (0, 0) — потолок: сквозь него набор не ставится.
            var blockedKit = entityManager.SpawnEntity("DHZLadderKit",
                new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId));
            var blockedComponent = entityManager.GetComponent<DHZLadderKitComponent>(blockedKit);
            Assert.That(server.System<DHZLadderSystem>().TryDeploy((blockedKit, blockedComponent),
                new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId)), Is.False);

            // Рядом, под открытым небом (1, 0): верхний конец — на краю пола выше (0, 0).
            var kit = entityManager.SpawnEntity("DHZLadderKit",
                new MapCoordinates(new Vector2(1.5f, 0.5f), lowerMapId));
            var kitComponent = entityManager.GetComponent<DHZLadderKitComponent>(kit);
            Assert.That(server.System<DHZLadderSystem>().TryDeploy((kit, kitComponent),
                new MapCoordinates(new Vector2(1.5f, 0.5f), lowerMapId)), Is.True);

            var query = entityManager.EntityQueryEnumerator<DHZLadderComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid == lowerMap)
                    lowerLadder = uid;
                else if (xform.MapUid == upperMap)
                    upperLadder = uid;
            }

            Assert.That(lowerLadder, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(upperLadder, Is.Not.EqualTo(default(EntityUid)));
            var transform = entityManager.System<SharedTransformSystem>();
            Assert.That(transform.GetMapCoordinates(upperLadder).Position, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(server.System<DHZLadderSystem>().Neighbour(lowerLadder, 1), Is.EqualTo(upperLadder));
            Assert.That(server.System<DHZLadderSystem>().Neighbour(upperLadder, -1), Is.EqualTo(lowerLadder));
        });
    }

    [Test]
    public async Task UniversalLadderLeadsWithoutPair()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var lowerMap = mapSystem.CreateMap(out var lowerMapId);
            var upperMap = mapSystem.CreateMap(out var upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lowerMap);
            lowerLevel.Stack = 16;
            lowerLevel.Level = 0;
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upperMap);
            upperLevel.Stack = 16;
            upperLevel.Level = 1;
            server.System<DHZLevelSystem>().RebuildMapLinks(16);

            mapSystem.SetTile(lowerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(upperGrid, new Vector2i(0, 0), new Tile(1));

            var ladders = server.System<DHZLadderSystem>();
            var up = entityManager.SpawnEntity("DHZUniversalLadderUp",
                new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId));
            Assert.That(ladders.Destination(up, 1)?.MapId, Is.EqualTo(upperMapId));
            Assert.That(ladders.Destination(up, -1), Is.Null);

            var down = entityManager.SpawnEntity("DHZUniversalLadderDown3",
                new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId));
            Assert.That(ladders.Destination(down, -1)?.MapId, Is.EqualTo(lowerMapId));
            Assert.That(ladders.Destination(down, 1), Is.Null);
        });
    }

    [Test]
    public async Task StairsLeadBeyondTheFlightAndBack()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var lowerMap = mapSystem.CreateMap(out var lowerMapId);
            var upperMap = mapSystem.CreateMap(out var upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lowerMap);
            lowerLevel.Stack = 17;
            lowerLevel.Level = 0;
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upperMap);
            upperLevel.Stack = 17;
            upperLevel.Level = 1;
            server.System<DHZLevelSystem>().RebuildMapLinks(17);

            mapSystem.SetTile(lowerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(upperGrid, new Vector2i(0, 1), new Tile(1));

            var stairsSystem = server.System<DHZStairsSystem>();
            var up = new Vector2(0f, 1f);
            var bottomAt = new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId);
            var bottom = entityManager.SpawnEntity("DHZStairs", bottomAt);
            var bottomComp = entityManager.GetComponent<DHZStairsComponent>(bottom);
            var toTop = stairsSystem.Destination((bottom, bottomComp), bottomAt, up);
            Assert.That(toTop?.MapId, Is.EqualTo(upperMapId));
            Assert.That(toTop?.Position, Is.EqualTo(new Vector2(0.5f, 1.5f)));

            var topAt = new MapCoordinates(new Vector2(0.5f, 1.5f), upperMapId);
            var top = entityManager.SpawnEntity("DHZStairsTop", topAt);
            var topComp = entityManager.GetComponent<DHZStairsComponent>(top);
            var toBottom = stairsSystem.Destination((top, topComp), topAt, up);
            Assert.That(toBottom?.MapId, Is.EqualTo(lowerMapId));
            Assert.That(toBottom?.Position, Is.EqualTo(new Vector2(0.5f, 0.5f)));
        });
    }

    [Test]
    public async Task LadderKitDoesNotDigUnderground()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var bunkerMap = mapSystem.CreateMap(out var bunkerMapId);
            var groundMap = mapSystem.CreateMap(out var groundMapId);
            var bunkerGrid = mapSystem.CreateGridEntity(bunkerMapId);
            var groundGrid = mapSystem.CreateGridEntity(groundMapId);

            var bunkerLevel = entityManager.AddComponent<DHZLevelComponent>(bunkerMap);
            bunkerLevel.Stack = 15;
            bunkerLevel.Level = -1;
            var groundLevel = entityManager.AddComponent<DHZLevelComponent>(groundMap);
            groundLevel.Stack = 15;
            groundLevel.Level = 0;
            server.System<DHZLevelSystem>().RebuildMapLinks(15);

            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(bunkerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(bunkerGrid, new Vector2i(1, 0), new Tile(1));

            var kit = entityManager.SpawnEntity("DHZLadderKit",
                new MapCoordinates(new Vector2(0.5f, 0.5f), groundMapId));
            var kitComponent = entityManager.GetComponent<DHZLadderKitComponent>(kit);
            Assert.That(server.System<DHZLadderSystem>().TryDeploy((kit, kitComponent),
                new MapCoordinates(new Vector2(0.5f, 0.5f), groundMapId)), Is.False);
        });
    }

    [Test]
    public async Task ExplicitLinksFollowPresentMapsAndStayWithinStack()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower = default;
        EntityUid middle = default;
        EntityUid upper = default;
        EntityUid otherStack = default;
        EntityUid insertedMap = default;
        EntityUid brokenLower = default;
        EntityUid brokenUpper = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out _);
            middle = mapSystem.CreateMap(out _);
            upper = mapSystem.CreateMap(out _);
            otherStack = mapSystem.CreateMap(out _);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 4;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "middle";
            var middleLevel = entityManager.AddComponent<DHZLevelComponent>(middle);
            middleLevel.Stack = 4;
            middleLevel.Level = 3;
            middleLevel.MapKey = "middle";
            middleLevel.MapAboveKey = "roof";
            middleLevel.MapBelowKey = "ground";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 4;
            upperLevel.Level = 8;
            upperLevel.MapKey = "roof";
            upperLevel.MapBelowKey = "middle";
            var otherLevel = entityManager.AddComponent<DHZLevelComponent>(otherStack);
            otherLevel.Stack = 5;
            otherLevel.Level = 4;

            brokenLower = mapSystem.CreateMap(out _);
            brokenUpper = mapSystem.CreateMap(out _);
            var brokenLowerLevel = entityManager.AddComponent<DHZLevelComponent>(brokenLower);
            brokenLowerLevel.Stack = 6;
            brokenLowerLevel.Level = 0;
            brokenLowerLevel.MapKey = "broken-ground";
            brokenLowerLevel.MapAboveKey = "not-present";
            var brokenUpperLevel = entityManager.AddComponent<DHZLevelComponent>(brokenUpper);
            brokenUpperLevel.Stack = 6;
            brokenUpperLevel.Level = 1;
            brokenUpperLevel.MapKey = "broken-upper";
            brokenUpperLevel.MapBelowKey = "broken-ground";

            var levels = server.System<DHZLevelSystem>();
            levels.RebuildMapLinks(4);
            levels.RebuildMapLinks(6);

            insertedMap = mapSystem.CreateMap(out _);
            var insertedLevel = entityManager.AddComponent<DHZLevelComponent>(insertedMap);
            insertedLevel.Stack = 4;
            insertedLevel.Level = 5;
            Assert.That(levels.InsertGeneratedMap(insertedMap), Is.True);
            middleLevel = entityManager.GetComponent<DHZLevelComponent>(middle);
            upperLevel = entityManager.GetComponent<DHZLevelComponent>(upper);
            Assert.That(middleLevel.MapAboveKey, Is.EqualTo(insertedLevel.MapKey));
            Assert.That(upperLevel.MapBelowKey, Is.EqualTo(insertedLevel.MapKey));

            using var writer = new StringWriter();
            Assert.That(entityManager.System<MapLoaderSystem>().TrySaveMap(lower, writer), Is.True);
            Assert.That(writer.ToString(), Does.Contain("mapKey: ground"));
            Assert.That(writer.ToString(), Does.Not.Contain("mapAbove:"));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var levels = server.System<DHZLevelSystem>();
            Assert.That(levels.TryGetAdjacentMap(lower, 1, out var next), Is.True);
            Assert.That(next, Is.EqualTo(middle));
            Assert.That(levels.TryGetAdjacentMap(middle, 1, out next), Is.True);
            Assert.That(next, Is.EqualTo(insertedMap));
            Assert.That(levels.TryGetAdjacentMap(insertedMap, 1, out next), Is.True);
            Assert.That(next, Is.EqualTo(upper));
            Assert.That(levels.TryGetAdjacentMap(middle, -1, out next), Is.True);
            Assert.That(next, Is.EqualTo(lower));
            Assert.That(levels.TryGetAdjacentMap(upper, 1, out _), Is.False);
            Assert.That(levels.TryGetAdjacentMap(otherStack, -1, out _), Is.False);
            Assert.That(levels.TryGetAdjacentMap(brokenLower, 1, out _), Is.False);
            Assert.That(levels.TryGetAdjacentMap(brokenUpper, -1, out _), Is.False);
            Assert.That(levels.TryGetRelativeHeight(middle, upper, out var height), Is.True);
            Assert.That(height, Is.EqualTo(5));
            Assert.That(levels.TryGetRelativeHeight(middle, otherStack, out _), Is.False);

            entityManager.RemoveComponent<DHZLevelComponent>(insertedMap);
            Assert.That(levels.TryGetAdjacentMap(middle, 1, out next), Is.True);
            Assert.That(next, Is.EqualTo(upper));

            var runtimeMiddleLevel = entityManager.GetComponent<DHZLevelComponent>(middle);
            var runtimeUpperLevel = entityManager.GetComponent<DHZLevelComponent>(upper);
            runtimeMiddleLevel.MapAbove = null;
            runtimeUpperLevel.MapBelow = null;
            Assert.That(levels.TryGetAdjacentMap(middle, 1, out next), Is.True);
            Assert.That(next, Is.EqualTo(upper));

            var runtimeLowerLevel = entityManager.GetComponent<DHZLevelComponent>(lower);
            runtimeMiddleLevel.MapBelow = null;
            runtimeLowerLevel.MapAbove = null;
            Assert.That(levels.TryGetAdjacentMap(middle, -1, out next), Is.True);
            Assert.That(next, Is.EqualTo(lower));
        });
    }

    [Test]
    public async Task GhostLevelActionsIgnoreInteractionBlockersAndMoveBetweenLevels()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        var prototypeManager = server.ResolveDependency<IPrototypeManager>();
        var componentFactory = server.ResolveDependency<IComponentFactory>();
        EntityUid lower;
        EntityUid ground;
        EntityUid upper;
        EntityUid ghost = default;
        MapId lowerMapId = default;
        MapId groundMapId = default;
        MapId upperMapId = default;
        var position = new Vector2(17.5f, -3.5f);

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out lowerMapId);
            ground = mapSystem.CreateMap(out groundMapId);
            upper = mapSystem.CreateMap(out upperMapId);
            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 7;
            lowerLevel.Level = -1;
            lowerLevel.MapKey = "lower";
            lowerLevel.MapAboveKey = "ground";
            var groundLevel = entityManager.AddComponent<DHZLevelComponent>(ground);
            groundLevel.Stack = 7;
            groundLevel.Level = 0;
            groundLevel.MapKey = "ground";
            groundLevel.MapAboveKey = "upper";
            groundLevel.MapBelowKey = "lower";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 7;
            upperLevel.Level = 1;
            upperLevel.MapKey = "upper";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(7);

            ghost = entityManager.SpawnEntity(null, new MapCoordinates(position, lowerMapId));

            var observer = prototypeManager.Index<EntityPrototype>(Observer);
            Assert.That(observer.TryComp<DHZGhostMoverComponent>(out _, componentFactory), Is.True);
            foreach (var actionId in new[] { GhostLevelUpAction, GhostLevelDownAction })
            {
                var actionPrototype = prototypeManager.Index<EntityPrototype>(actionId);
                Assert.That(actionPrototype.TryComp<ActionComponent>(out var action, componentFactory), Is.True);
                Assert.That(action!.CheckCanInteract, Is.False);
                Assert.That(action.CheckConsciousness, Is.False);
            }
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<DHZTransitSystem>().StepLevel(ghost, 1), Is.True);
            var moved = entityManager.GetComponent<TransformComponent>(ghost);
            Assert.That(moved.MapID, Is.EqualTo(groundMapId));
            Assert.That(moved.Coordinates.Position, Is.EqualTo(position));

            Assert.That(server.System<DHZTransitSystem>().StepLevel(ghost, 1), Is.True);
            moved = entityManager.GetComponent<TransformComponent>(ghost);
            Assert.That(moved.MapID, Is.EqualTo(upperMapId));
            Assert.That(moved.Coordinates.Position, Is.EqualTo(position));

            Assert.That(server.System<DHZTransitSystem>().StepLevel(ghost, -1), Is.True);
            moved = entityManager.GetComponent<TransformComponent>(ghost);
            Assert.That(moved.MapID, Is.EqualTo(groundMapId));
            Assert.That(moved.Coordinates.Position, Is.EqualTo(position));
        });
    }

    [Test]
    public async Task LadderFindsNeighbourAtSameMapPosition()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower = default;
        EntityUid upper = default;
        EntityUid lowerLadder = default;
        EntityUid upperLadder = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out var lowerMapId);
            upper = mapSystem.CreateMap(out var upperMapId);
            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 9;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "floor";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 9;
            upperLevel.Level = 1;
            upperLevel.MapKey = "floor";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(9);

            var prototypeManager = server.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypeManager.TryIndex(Ladder, out var _), Is.True);
            lowerLadder = entityManager.SpawnEntity(Ladder,
                new MapCoordinates(new Vector2(187.5f, 122.5f),
                    entityManager.GetComponent<TransformComponent>(lower).MapID));
            upperLadder = entityManager.SpawnEntity(Ladder,
                new MapCoordinates(new Vector2(187f, 122f),
                    entityManager.GetComponent<TransformComponent>(upper).MapID));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var ladderSystem = server.System<DHZLadderSystem>();
            Assert.That(ladderSystem.Neighbour(lowerLadder, 1), Is.EqualTo(upperLadder));
            Assert.That(ladderSystem.Neighbour(upperLadder, -1), Is.EqualTo(lowerLadder));
        });
    }

    [Test]
    public async Task ViewerCanLookUpOpenSkyAndLookDownOnlyAtLadder()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower;
        EntityUid upper;
        EntityUid viewer = default;
        EntityUid upperLadder = default;
        MapId lowerMapId = default;
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out lowerMapId);
            upper = mapSystem.CreateMap(out upperMapId);
            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 8;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "floor";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 8;
            upperLevel.Level = 1;
            upperLevel.MapKey = "floor";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(8);

            viewer = entityManager.SpawnEntity(null, new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId));
            entityManager.AddComponent<EyeComponent>(viewer);
            entityManager.AddComponent<DHZViewerComponent>(viewer);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var transit = server.System<DHZTransitSystem>();
            var viewerComponent = entityManager.GetComponent<DHZViewerComponent>(viewer);
            transit.Look((viewer, viewerComponent), 1);
            Assert.That(viewerComponent.Camera, Is.Not.Null);
            Assert.That(entityManager.GetComponent<TransformComponent>(viewerComponent.Camera!.Value).MapID,
                Is.EqualTo(upperMapId));

            transit.StopViewing((viewer, viewerComponent), false);
            entityManager.System<SharedTransformSystem>().SetMapCoordinates(viewer,
                new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId));

            // Край / дыра больше не дают look вниз.
            transit.Look((viewer, viewerComponent), -1);
            Assert.That(viewerComponent.Camera, Is.Null);

            upperLadder = entityManager.SpawnEntity(Ladder,
                new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId));
            entityManager.SpawnEntity(Ladder,
                new MapCoordinates(new Vector2(0.5f, 0.5f), lowerMapId));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var transit = server.System<DHZTransitSystem>();
            var viewerComponent = entityManager.GetComponent<DHZViewerComponent>(viewer);
            Assert.That(entityManager.EntityExists(upperLadder), Is.True);
            transit.Look((viewer, viewerComponent), -1);
            Assert.That(viewerComponent.Camera, Is.Not.Null);
            Assert.That(entityManager.GetComponent<TransformComponent>(viewerComponent.Camera!.Value).MapID,
                Is.EqualTo(lowerMapId));
        });
    }

    [Test]
    public async Task AimDownResolvesFireThroughOpeningNotSolidFloor()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower = default;
        EntityUid upper = default;
        EntityUid viewer = default;
        MapId lowerMapId = default;
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out lowerMapId);
            upper = mapSystem.CreateMap(out upperMapId);
            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 11;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "roof";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 11;
            upperLevel.Level = 1;
            upperLevel.MapKey = "roof";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(11);

            // Пол на земле в точке проёма; на крыше — дыра (пустая карта = нет пола).
            var groundGrid = mapSystem.CreateGridEntity(lowerMapId);
            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));

            viewer = entityManager.SpawnEntity(null, new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId));
            entityManager.AddComponent<EyeComponent>(viewer);
            var viewerComp = entityManager.AddComponent<DHZViewerComponent>(viewer);
            viewerComp.AimLevel = 0;
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var shooter = entityManager.GetComponent<DHZLevelComponent>(upper);
            Assert.That(z.TryResolveFireDownMap(upperMapId, shooter, new Vector2(0.5f, 0.5f), 0, out var dest),
                Is.True);
            Assert.That(dest, Is.EqualTo(lower));

            // Сплошной пол на уровне стрелка — вниз не стреляем.
            var roofGrid = mapSystem.CreateGridEntity(upperMapId);
            mapSystem.SetTile(roofGrid, new Vector2i(2, 2), new Tile(1));
            Assert.That(z.TryResolveFireDownMap(upperMapId, shooter, new Vector2(2.5f, 2.5f), 0, out _),
                Is.False);

            var transit = server.System<DHZTransitSystem>();
            var viewerComponent = entityManager.GetComponent<DHZViewerComponent>(viewer);
            transit.AimDown((viewer, viewerComponent));
            // Уже наведено на 0 — глубже некуда → выключает.
            Assert.That(viewerComponent.AimLevel, Is.Null);
        });
    }

    [Test]
    public async Task PlanetBaseLevelLinksDeserializeFromYamlShape()
    {
        var server = Pair.Server;
        await server.WaitAssertion(() =>
        {
            var node = new MappingDataNode()
                .Add("0", new MappingDataNode()
                    .Add("mapKey", new ValueDataNode("surface"))
                    .Add("mapAboveKey", new ValueDataNode("upper-floor"))
                    .Add("mapBelowKey", new ValueDataNode("bunker")))
                .Add("2", new MappingDataNode()
                    .Add("mapKey", new ValueDataNode("upper-floor"))
                    .Add("mapBelowKey", new ValueDataNode("surface")))
                .Add("-1", new MappingDataNode()
                    .Add("mapKey", new ValueDataNode("bunker"))
                    .Add("mapAboveKey", new ValueDataNode("surface")));

            var serialization = server.ResolveDependency<ISerializationManager>();
            var errors = serialization
                .ValidateNode<Dictionary<int, DHPlanetBaseLevelLinks>>(node)
                .GetErrors();
            Assert.That(errors, Is.Empty);

            var links = serialization.Read<Dictionary<int, DHPlanetBaseLevelLinks>>(node);
            Assert.That(links[0].MapKey, Is.EqualTo("surface"));
            Assert.That(links[0].MapAboveKey, Is.EqualTo("upper-floor"));
            Assert.That(links[0].MapBelowKey, Is.EqualTo("bunker"));
            Assert.That(links[2].MapBelowKey, Is.EqualTo("surface"));
            Assert.That(links[-1].MapAboveKey, Is.EqualTo("surface"));

            var prototype = server.ResolveDependency<IPrototypeManager>().Index<EntityPrototype>(LostAngelsStation);
            Assert.That(prototype.TryComp<DHPlanetBaseComponent>(out var baseComponent,
                server.ResolveDependency<IComponentFactory>()), Is.True);
            Assert.That(baseComponent!.LevelLinks, Has.Count.EqualTo(12));
            Assert.That(baseComponent.LevelLinks[-3].MapAboveKey, Is.EqualTo("level-m2"));
            Assert.That(baseComponent.LevelLinks[0].MapBelowKey, Is.EqualTo("level-m1"));
            Assert.That(baseComponent.LevelLinks[8].MapBelowKey, Is.EqualTo("level-7"));
            AssertReciprocalLinks(baseComponent);

            var republicPrototype = server.ResolveDependency<IPrototypeManager>()
                .Index<EntityPrototype>(RepublicStation);
            Assert.That(republicPrototype.TryComp<DHPlanetBaseComponent>(out var republicBase,
                server.ResolveDependency<IComponentFactory>()), Is.True);
            Assert.That(republicBase!.LevelLinks, Has.Count.EqualTo(5));
            AssertReciprocalLinks(republicBase);
        });
    }

    /// <summary>
    /// Осада P4c: прямой удар пехотной пушки через проём падает на нижний пол; сквозь бетон — нет.
    /// </summary>
    [Test]
    public async Task FieldGunOpeningImpactDropsThroughHoleNotSolidFloor()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower = default;
        EntityUid upper = default;
        MapId lowerMapId = default;
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out lowerMapId);
            upper = mapSystem.CreateMap(out upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 21;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "roof";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 21;
            upperLevel.Level = 1;
            upperLevel.MapKey = "roof";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(21);

            // Пол на земле везде; на крыше — пол кроме проёма (0,0).
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSystem.SetTile(lowerGrid, new Vector2i(x, y), new Tile(1));
                    if (x != 0 || y != 0)
                        mapSystem.SetTile(upperGrid, new Vector2i(x, y), new Tile(1));
                }
            }
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var hole = new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId);
            var solid = new MapCoordinates(new Vector2(2.5f, 2.5f), upperMapId);

            Assert.That(z.HasFloor(hole), Is.False);
            var dropped = z.ResolveOpeningImpact(hole);
            Assert.That(dropped.MapId, Is.EqualTo(lowerMapId));
            Assert.That(z.HasFloor(dropped), Is.True);

            Assert.That(z.HasFloor(solid), Is.True);
            Assert.That(z.ResolveOpeningImpact(solid).MapId, Is.EqualTo(upperMapId));

            Assert.That(z.TryResolveFireDownMap(upperMapId,
                entityManager.GetComponent<DHZLevelComponent>(upper), new Vector2(0.5f, 0.5f), 0, out var dest),
                Is.True);
            Assert.That(dest, Is.EqualTo(lower));
            Assert.That(z.CanFireDownThrough(upperMapId, lowerMapId, new Vector2(0.5f, 0.5f)), Is.True);
            Assert.That(z.CanFireDownThrough(upperMapId, lowerMapId, new Vector2(2.5f, 2.5f)), Is.False);
        });
    }

    /// <summary>
    /// Осада P4c: навес пехотной пушки бьёт по −1 только через открытую шахту; бетон на 0 — стоп.
    /// </summary>
    [Test]
    public async Task FieldGunIndirectOpenShaftHitsMinusOneNotThroughConcrete()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        MapId surfaceMapId = default;
        MapId bunkerMapId = default;
        MapId roofMapId = default;

        await server.WaitAssertion(() =>
        {
            var bunker = mapSystem.CreateMap(out bunkerMapId);
            var surface = mapSystem.CreateMap(out surfaceMapId);
            var roof = mapSystem.CreateMap(out roofMapId);
            var bunkerGrid = mapSystem.CreateGridEntity(bunkerMapId);
            var surfaceGrid = mapSystem.CreateGridEntity(surfaceMapId);
            var roofGrid = mapSystem.CreateGridEntity(roofMapId);

            var bunkerLevel = entityManager.AddComponent<DHZLevelComponent>(bunker);
            bunkerLevel.Stack = 22;
            bunkerLevel.Level = -1;
            bunkerLevel.MapKey = "bunker";
            bunkerLevel.MapAboveKey = "surface";
            var surfaceLevel = entityManager.AddComponent<DHZLevelComponent>(surface);
            surfaceLevel.Stack = 22;
            surfaceLevel.Level = 0;
            surfaceLevel.MapKey = "surface";
            surfaceLevel.MapBelowKey = "bunker";
            surfaceLevel.MapAboveKey = "roof";
            var roofLevel = entityManager.AddComponent<DHZLevelComponent>(roof);
            roofLevel.Stack = 22;
            roofLevel.Level = 1;
            roofLevel.MapKey = "roof";
            roofLevel.MapBelowKey = "surface";
            server.System<DHZLevelSystem>().RebuildMapLinks(22);

            // Пол бункера; на поверхности — шахта в (0,0), бетон в (2,2); крыша с дырой над шахтой.
            mapSystem.SetTile(bunkerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(bunkerGrid, new Vector2i(2, 2), new Tile(1));
            mapSystem.SetTile(surfaceGrid, new Vector2i(2, 2), new Tile(1));
            mapSystem.SetTile(roofGrid, new Vector2i(2, 2), new Tile(1));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var shaft = new MapCoordinates(new Vector2(0.5f, 0.5f), roofMapId);
            var concrete = new MapCoordinates(new Vector2(2.5f, 2.5f), roofMapId);

            var throughShaft = z.ImpactPointThroughOpenShaft(shaft, out var shaftLevel);
            Assert.That(shaftLevel, Is.EqualTo(-1));
            Assert.That(throughShaft.MapId, Is.EqualTo(bunkerMapId));

            // Обычный ImpactPoint не пускает под землю.
            var blocked = z.ImpactPoint(shaft, out var surfaceOnly);
            Assert.That(surfaceOnly, Is.EqualTo(0));
            Assert.That(blocked.MapId, Is.EqualTo(surfaceMapId));

            var onConcrete = z.ImpactPointThroughOpenShaft(concrete, out var concreteLevel);
            Assert.That(concreteLevel, Is.EqualTo(1));
            Assert.That(onConcrete.MapId, Is.EqualTo(roofMapId));
        });
    }

    private static void AssertReciprocalLinks(DHPlanetBaseComponent component)
    {
        var linksByKey = new Dictionary<string, DHPlanetBaseLevelLinks>();
        foreach (var links in component.LevelLinks.Values)
            Assert.That(linksByKey.TryAdd(links.MapKey, links), Is.True);

        foreach (var links in component.LevelLinks.Values)
        {
            if (!string.IsNullOrEmpty(links.MapAboveKey))
            {
                Assert.That(linksByKey.TryGetValue(links.MapAboveKey, out var above), Is.True);
                Assert.That(above!.MapBelowKey, Is.EqualTo(links.MapKey));
            }

            if (!string.IsNullOrEmpty(links.MapBelowKey))
            {
                Assert.That(linksByKey.TryGetValue(links.MapBelowKey, out var below), Is.True);
                Assert.That(below!.MapAboveKey, Is.EqualTo(links.MapKey));
            }
        }
    }

    /// <summary>
    /// Осада P4c: прямой удар пехотной пушки через проём падает на нижний пол; сквозь бетон — нет.
    /// </summary>
    [Test]
    public async Task FieldGunOpeningImpactDropsThroughHoleNotSolidFloor()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        EntityUid lower = default;
        EntityUid upper = default;
        MapId lowerMapId = default;
        MapId upperMapId = default;

        await server.WaitAssertion(() =>
        {
            lower = mapSystem.CreateMap(out lowerMapId);
            upper = mapSystem.CreateMap(out upperMapId);
            var lowerGrid = mapSystem.CreateGridEntity(lowerMapId);
            var upperGrid = mapSystem.CreateGridEntity(upperMapId);

            var lowerLevel = entityManager.AddComponent<DHZLevelComponent>(lower);
            lowerLevel.Stack = 21;
            lowerLevel.Level = 0;
            lowerLevel.MapKey = "ground";
            lowerLevel.MapAboveKey = "roof";
            var upperLevel = entityManager.AddComponent<DHZLevelComponent>(upper);
            upperLevel.Stack = 21;
            upperLevel.Level = 1;
            upperLevel.MapKey = "roof";
            upperLevel.MapBelowKey = "ground";
            server.System<DHZLevelSystem>().RebuildMapLinks(21);

            // Пол на земле везде; на крыше — пол кроме проёма (0,0).
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSystem.SetTile(lowerGrid, new Vector2i(x, y), new Tile(1));
                    if (x != 0 || y != 0)
                        mapSystem.SetTile(upperGrid, new Vector2i(x, y), new Tile(1));
                }
            }
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var hole = new MapCoordinates(new Vector2(0.5f, 0.5f), upperMapId);
            var solid = new MapCoordinates(new Vector2(2.5f, 2.5f), upperMapId);

            Assert.That(z.HasFloor(hole), Is.False);
            var dropped = z.ResolveOpeningImpact(hole);
            Assert.That(dropped.MapId, Is.EqualTo(lowerMapId));
            Assert.That(z.HasFloor(dropped), Is.True);

            Assert.That(z.HasFloor(solid), Is.True);
            Assert.That(z.ResolveOpeningImpact(solid).MapId, Is.EqualTo(upperMapId));

            Assert.That(z.TryResolveFireDownMap(upperMapId,
                entityManager.GetComponent<DHZLevelComponent>(upper), new Vector2(0.5f, 0.5f), 0, out var dest),
                Is.True);
            Assert.That(dest, Is.EqualTo(lower));
            Assert.That(z.CanFireDownThrough(upperMapId, lowerMapId, new Vector2(0.5f, 0.5f)), Is.True);
            Assert.That(z.CanFireDownThrough(upperMapId, lowerMapId, new Vector2(2.5f, 2.5f)), Is.False);
        });
    }

    /// <summary>
    /// Осада P4c: навес пехотной пушки бьёт по −1 только через открытую шахту; бетон на 0 — стоп.
    /// </summary>
    [Test]
    public async Task FieldGunIndirectOpenShaftHitsMinusOneNotThroughConcrete()
    {
        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        MapId surfaceMapId = default;
        MapId bunkerMapId = default;
        MapId roofMapId = default;

        await server.WaitAssertion(() =>
        {
            var bunker = mapSystem.CreateMap(out bunkerMapId);
            var surface = mapSystem.CreateMap(out surfaceMapId);
            var roof = mapSystem.CreateMap(out roofMapId);
            var bunkerGrid = mapSystem.CreateGridEntity(bunkerMapId);
            var surfaceGrid = mapSystem.CreateGridEntity(surfaceMapId);
            var roofGrid = mapSystem.CreateGridEntity(roofMapId);

            var bunkerLevel = entityManager.AddComponent<DHZLevelComponent>(bunker);
            bunkerLevel.Stack = 22;
            bunkerLevel.Level = -1;
            bunkerLevel.MapKey = "bunker";
            bunkerLevel.MapAboveKey = "surface";
            var surfaceLevel = entityManager.AddComponent<DHZLevelComponent>(surface);
            surfaceLevel.Stack = 22;
            surfaceLevel.Level = 0;
            surfaceLevel.MapKey = "surface";
            surfaceLevel.MapBelowKey = "bunker";
            surfaceLevel.MapAboveKey = "roof";
            var roofLevel = entityManager.AddComponent<DHZLevelComponent>(roof);
            roofLevel.Stack = 22;
            roofLevel.Level = 1;
            roofLevel.MapKey = "roof";
            roofLevel.MapBelowKey = "surface";
            server.System<DHZLevelSystem>().RebuildMapLinks(22);

            // Пол бункера; на поверхности — шахта в (0,0), бетон в (2,2); крыша с дырой над шахтой.
            mapSystem.SetTile(bunkerGrid, new Vector2i(0, 0), new Tile(1));
            mapSystem.SetTile(bunkerGrid, new Vector2i(2, 2), new Tile(1));
            mapSystem.SetTile(surfaceGrid, new Vector2i(2, 2), new Tile(1));
            mapSystem.SetTile(roofGrid, new Vector2i(2, 2), new Tile(1));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var shaft = new MapCoordinates(new Vector2(0.5f, 0.5f), roofMapId);
            var concrete = new MapCoordinates(new Vector2(2.5f, 2.5f), roofMapId);

            var throughShaft = z.ImpactPointThroughOpenShaft(shaft, out var shaftLevel);
            Assert.That(shaftLevel, Is.EqualTo(-1));
            Assert.That(throughShaft.MapId, Is.EqualTo(bunkerMapId));

            // Обычный ImpactPoint не пускает под землю.
            var blocked = z.ImpactPoint(shaft, out var surfaceOnly);
            Assert.That(surfaceOnly, Is.EqualTo(0));
            Assert.That(blocked.MapId, Is.EqualTo(surfaceMapId));

            var onConcrete = z.ImpactPointThroughOpenShaft(concrete, out var concreteLevel);
            Assert.That(concreteLevel, Is.EqualTo(1));
            Assert.That(onConcrete.MapId, Is.EqualTo(roofMapId));
        });
    }

    /// <summary>
    /// CMU-polish: глубина проёма зависит от угла возвышения (градус), не от плоского single-step.
    /// </summary>
    [Test]
    public async Task FieldGunOpeningTransitDepthFollowsElevation()
    {
        Assert.That(DHZLevelSystem.FieldGunOpeningTransitDepth(5f), Is.EqualTo(1));
        Assert.That(DHZLevelSystem.FieldGunOpeningTransitDepth(20f), Is.EqualTo(1));
        Assert.That(DHZLevelSystem.FieldGunOpeningTransitDepth(30f), Is.EqualTo(2));
        Assert.That(DHZLevelSystem.FieldGunOpeningTransitDepth(45f), Is.EqualTo(3));
        Assert.That(DHZLevelSystem.FieldGunAllowsOpenShaft(20f), Is.False);
        Assert.That(DHZLevelSystem.FieldGunAllowsOpenShaft(30f), Is.True);

        var server = Pair.Server;
        var entityManager = server.ResolveDependency<IEntityManager>();
        var mapSystem = entityManager.System<SharedMapSystem>();
        MapId midMapId = default;
        MapId topMapId = default;
        MapId groundMapId = default;

        await server.WaitAssertion(() =>
        {
            var ground = mapSystem.CreateMap(out groundMapId);
            var mid = mapSystem.CreateMap(out midMapId);
            var top = mapSystem.CreateMap(out topMapId);
            var groundGrid = mapSystem.CreateGridEntity(groundMapId);
            var midGrid = mapSystem.CreateGridEntity(midMapId);
            var topGrid = mapSystem.CreateGridEntity(topMapId);

            var groundLevel = entityManager.AddComponent<DHZLevelComponent>(ground);
            groundLevel.Stack = 23;
            groundLevel.Level = 0;
            groundLevel.MapKey = "g";
            groundLevel.MapAboveKey = "m";
            var midLevel = entityManager.AddComponent<DHZLevelComponent>(mid);
            midLevel.Stack = 23;
            midLevel.Level = 1;
            midLevel.MapKey = "m";
            midLevel.MapBelowKey = "g";
            midLevel.MapAboveKey = "t";
            var topLevel = entityManager.AddComponent<DHZLevelComponent>(top);
            topLevel.Stack = 23;
            topLevel.Level = 2;
            topLevel.MapKey = "t";
            topLevel.MapBelowKey = "m";
            server.System<DHZLevelSystem>().RebuildMapLinks(23);

            // Сквозной колодец (0,0) с полом только на земле; mid без пола в колодце.
            mapSystem.SetTile(groundGrid, new Vector2i(0, 0), new Tile(1));
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;
                    mapSystem.SetTile(midGrid, new Vector2i(x, y), new Tile(1));
                    mapSystem.SetTile(topGrid, new Vector2i(x, y), new Tile(1));
                }
            }
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var z = server.System<DHZLevelSystem>();
            var hole = new MapCoordinates(new Vector2(0.5f, 0.5f), topMapId);

            // Глубина 1 с крыши (level 2) — только до mid (level 1), даже без пола там.
            var shallow = z.ResolveOpeningImpact(hole, maxDepth: 1);
            Assert.That(shallow.MapId, Is.EqualTo(midMapId));

            // Глубина 2+ — до пола на земле.
            var deep = z.ResolveOpeningImpact(hole, maxDepth: 2);
            Assert.That(deep.MapId, Is.EqualTo(groundMapId));
        });
    }

}
