using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Atmos.Fire;
using Content.Server._DarkestHour.Distress;
using Content.Server._DarkestHour.Levels;
using Content.Server._DarkestHour.Rastar;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Server.GameTicking;
using Content.Server.Cargo.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Damage.Systems;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Distress;
using Content.Shared._DarkestHour.Levels;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared._DarkestHour.Announcements;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared._DarkestHour.Squads;
using Content.Shared.CCVar;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Spawners.Components;
using Content.Shared.UserInterface;
using Content.Shared.Trigger.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests;

public sealed class DHExpeditionObjectivesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true, Dirty = true };

    [Test]
    public async Task SalternKeepsItsOwnSurfaceAndBriefings()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var colony = Server.System<MapSystem>().GetMapOrInvalid(rule.ColonyMap);
            Assert.That(rule.System, Is.EqualTo("DHSystemDistress"));
            Assert.That(rule.Body, Is.EqualTo("Saltern"));
            Assert.That(rule.ExpeditionBriefing, Is.EqualTo((LocId) "dh-distress-briefing-ek"));
            Assert.That(rule.SurvivorBriefing, Is.EqualTo((LocId) "dh-distress-briefing-survivor"));
            Assert.That(Server.System<DHLandingSystem>().GetSurface(rule.System, rule.Body), Is.EqualTo(colony));
        });
    }

    [Test]
    public async Task DelareyUsesItsOwnSurfaceAndEitherLandingZone()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressDelarey");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        EntityUid firstZone = default;
        EntityUid secondZone = default;
        TimeSpan firstHeldSince = default;
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var colony = Server.System<MapSystem>().GetMapOrInvalid(rule.ColonyMap);
            Assert.That(rule.System, Is.EqualTo("DHSystemDistressDelarey"));
            Assert.That(rule.Body, Is.EqualTo("Delarey"));
            Assert.That(rule.ExpeditionBriefing, Is.EqualTo((LocId) "dh-distress-briefing-delarey-ek"));
            Assert.That(rule.SurvivorBriefing, Is.EqualTo((LocId) "dh-distress-briefing-delarey-survivor"));
            Assert.That(Server.System<DHLandingSystem>().GetSurface(rule.System, rule.Body), Is.EqualTo(colony));

            var levels = Server.System<DHZLevelSystem>();
            Assert.That(levels.TryGetLevel(colony, out var ground), Is.True);
            Assert.That(ground.Level, Is.Zero);
            Assert.That(levels.TryGetAdjacentMap(colony, 1, out var upper), Is.True);
            Assert.That(levels.TryGetAdjacentMap(upper, 1, out var roof), Is.True);
            Assert.That(levels.TryGetAdjacentMap(roof, -1, out var fromRoof), Is.True);
            Assert.That(fromRoof, Is.EqualTo(upper));
            Assert.That(levels.Levels(ground.Stack).Select(level => level.Level), Is.EqualTo(new[] { 0, 1, 2 }));
            var ladders = SEntMan.EntityQuery<DHZLadderComponent>()
                .Where(ladder => SEntMan.GetComponent<TransformComponent>(ladder.Owner).MapUid == colony)
                .Select(ladder => ladder.Owner).ToArray();
            Assert.That(ladders, Has.Length.EqualTo(12));
            var ladderSystem = Server.System<DHZLadderSystem>();
            foreach (var ladder in ladders)
            {
                var middle = ladderSystem.Neighbour(ladder, 1);
                Assert.That(middle, Is.Not.Null);
                var top = ladderSystem.Neighbour(middle!.Value, 1);
                Assert.That(top, Is.Not.Null);
                Assert.That(ladderSystem.Destination(ladder, 1), Is.Not.Null);
                Assert.That(ladderSystem.Destination(middle.Value, -1), Is.Not.Null);
                Assert.That(ladderSystem.Destination(middle.Value, 1), Is.Not.Null);
                Assert.That(ladderSystem.Destination(top!.Value, -1), Is.Not.Null);
            }

            var core = Server.System<DHRastarSystem>().FindCore()!.Value;
            var coreTransform = SEntMan.GetComponent<TransformComponent>(core);
            Assert.That(coreTransform.MapUid, Is.EqualTo(colony));
            Assert.That(coreTransform.LocalPosition.X, Is.InRange(52, 102));
            Assert.That(coreTransform.LocalPosition.Y, Is.InRange(59, 102));
            var spawnPoints = SEntMan.EntityQuery<SpawnPointComponent>()
                .Where(s => SEntMan.GetComponent<TransformComponent>(s.Owner).MapUid == colony)
                .ToArray();
            Assert.That(spawnPoints.Count(s => s.Job?.Id == "DHDistressSurvivor"), Is.EqualTo(3));
            Assert.That(spawnPoints.Count(s => s.Job?.Id == "DHDistressRastarMind"), Is.EqualTo(1));
            Assert.That(spawnPoints.Count(s => s.Job?.Id == "DHDistressStricken"), Is.EqualTo(4));

            var zones = SEntMan.EntityQuery<DHLandingZoneComponent>()
                .Where(z => !z.Temporary && SEntMan.GetComponent<TransformComponent>(z.Owner).MapUid == colony)
                .Select(z => z.Owner).ToArray();
            Assert.That(zones, Has.Length.EqualTo(2));
            var ship = SEntMan.EntityQuery<DHDropshipComponent>()
                .First(s => s.Carrier == rule.Carrier).Owner;
            foreach (var zone in zones)
            {
                var location = SEntMan.GetComponent<TransformComponent>(zone).Coordinates;
                Assert.That(Server.System<DHRiftSystem>().ExitFree(ship, location), Is.True);
            }
            firstZone = zones[0];
            secondZone = zones[1];
            var coords = SEntMan.GetComponent<TransformComponent>(secondZone).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(ServerSession!.AttachedEntity!.Value, coords);
            Server.System<GodmodeSystem>().EnableGodmode(ServerSession.AttachedEntity.Value);
            typeof(DHDistressRuleComponent).GetField(nameof(DHDistressRuleComponent.LandingHoldTime))!
                .SetValue(rule, TimeSpan.FromSeconds(10));
        });

        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.LandingHeldZone, Is.EqualTo(secondZone));
            Assert.That(rule.LandingHeldSince, Is.Not.Null);
            firstHeldSince = rule.LandingHeldSince!.Value;
            var coords = SEntMan.GetComponent<TransformComponent>(firstZone).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(ServerSession!.AttachedEntity!.Value, coords);
        });

        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.LandingHeldZone, Is.EqualTo(firstZone));
            Assert.That(rule.LandingHeldSince, Is.GreaterThan(firstHeldSince));
            Assert.That(rule.LandingComplete, Is.False);
            var coords = SEntMan.GetComponent<TransformComponent>(secondZone).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(ServerSession!.AttachedEntity!.Value, coords);
        });

        await Pair.RunTicksSync(400);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.LandingHeldZone, Is.EqualTo(secondZone));
            Assert.That(rule.LandingComplete, Is.True);
        });
    }

    [Test]
    public async Task DelareyTorpedoHitsAllColonyLevels()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressDelarey");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        var victims = new List<EntityUid>();
        EntityUid outside = default;
        EntityUid upperNode = default;
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var colony = Server.System<MapSystem>().GetMapOrInvalid(rule.ColonyMap);
            var levels = Server.System<DHZLevelSystem>();
            Assert.That(levels.TryGetAdjacentMap(colony, 1, out var upper), Is.True);
            Assert.That(levels.TryGetAdjacentMap(upper, 1, out _), Is.True);
            var ladderSystem = Server.System<DHZLadderSystem>();
            var ladder = SEntMan.EntityQuery<DHZLadderComponent>()
                .First(component => SEntMan.GetComponent<TransformComponent>(component.Owner).MapUid == colony).Owner;
            var middle = ladderSystem.Neighbour(ladder, 1)!.Value;
            var top = ladderSystem.Neighbour(middle, 1)!.Value;
            foreach (var levelLadder in new[] { ladder, middle, top })
                victims.Add(SSpawnAtPosition("MobHuman",
                    SEntMan.GetComponent<TransformComponent>(levelLadder).Coordinates.Offset(new Vector2(1, 0))));
            upperNode = SSpawnAtPosition("DHRastarNode",
                SEntMan.GetComponent<TransformComponent>(middle).Coordinates.Offset(new Vector2(2, 0)));
            outside = SSpawnAtPosition("MobHuman",
                SEntMan.GetComponent<TransformComponent>(rule.Carrier!.Value).Coordinates);
            typeof(DHDistressRuleComponent).GetField(nameof(DHDistressRuleComponent.TorpedoAt))!
                .SetValue(rule, TimeSpan.Zero);
            typeof(DHDistressRuleComponent).GetField(nameof(DHDistressRuleComponent.NextCheck))!
                .SetValue(rule, TimeSpan.Zero);
        });

        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var mobs = Server.System<Content.Shared.Mobs.Systems.MobStateSystem>();
            Assert.That(victims.All(uid => mobs.IsDead(uid)), Is.True);
            Assert.That(mobs.IsDead(outside), Is.False);
            Assert.That(SEntMan.Deleted(upperNode), Is.True);
        });
    }

    [Test]
    public async Task ObservedTargetsRequireExpeditionDamageAndPayOnce()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(20);

        await Server.WaitAssertion(() =>
        {
            var soldier = ServerSession!.AttachedEntity!.Value;
            Assert.That(SEntMan.GetComponent<DHAssaultFighterComponent>(soldier).Faction,
                Is.EqualTo(DHAssaultFaction.Expedition));
            Assert.That(SEntMan.HasComponent<DHSquadMemberComponent>(soldier), Is.True);
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var account = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value);
            var core = Server.System<DHRastarSystem>().FindCore()!.Value;
            var coords = SEntMan.GetComponent<TransformComponent>(core).Coordinates;
            var damage = Server.System<DamageableSystem>();
            var initial = account.Points;

            var colonyMap = SEntMan.GetComponent<TransformComponent>(core).MapUid!.Value;
            var colonyLevel = SEntMan.EnsureComponent<DHZLevelComponent>(colonyMap);
            colonyLevel.Stack = 0;
            var upperMap = Server.System<MapSystem>().CreateMap(out _);
            var upperLevel = SEntMan.AddComponent<DHZLevelComponent>(upperMap);
            var upperNode = SSpawnAtPosition("DHRastarNode", new EntityCoordinates(upperMap, Vector2.Zero));
            SEntMan.EventBus.RaiseLocalEvent(upperNode,
                new ExaminedEvent(new FormattedMessage(), upperNode, soldier, true, true));
            Assert.That(rule.KnownNodes, Does.Not.Contain(upperNode));
            var stack = Server.System<DHZLevelSystem>().NewStack();
            colonyLevel.Stack = stack;
            upperLevel.Stack = stack;
            upperLevel.Level = 1;
            SEntMan.EventBus.RaiseLocalEvent(upperNode,
                new ExaminedEvent(new FormattedMessage(), upperNode, soldier, true, true));
            Assert.That(rule.KnownNodes, Does.Contain(upperNode));
            SEntMan.DeleteEntity(upperNode);

            var unseen = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(2, 0)));
            damage.TryChangeDamage(unseen, new DamageSpecifier { DamageDict = { ["Heat"] = 1000 } },
                ignoreResistances: true, origin: soldier);
            Assert.That(account.Points, Is.EqualTo(initial));

            var target = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(3, 0)));
            SEntMan.EventBus.RaiseLocalEvent(target,
                new ExaminedEvent(new FormattedMessage(), target, soldier, true, true));
            damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Heat"] = 1000 } },
                ignoreResistances: true, origin: core);
            Assert.That(account.Points, Is.EqualTo(initial));
            Assert.That(rule.NodeComplete, Is.False);

            var burning = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(6, 0)));
            SEntMan.EventBus.RaiseLocalEvent(burning,
                new ExaminedEvent(new FormattedMessage(), burning, soldier, true, true));
            var fireSystem = Server.System<FlammableSystem>();
            fireSystem.AdjustFireStacks(burning, 5);
            fireSystem.Ignite(burning, soldier);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(burning).OnFire, Is.True);
            SEntMan.AddComponent<DHFireInstigatorComponent>(burning).Instigator = soldier;
            damage.TryChangeDamage(burning, new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } },
                ignoreResistances: true);
            Assert.That(account.Points, Is.EqualTo(initial));
            Assert.That(rule.NodeComplete, Is.False);

            var credited = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(4, 0)));
            SEntMan.EventBus.RaiseLocalEvent(credited,
                new ExaminedEvent(new FormattedMessage(), credited, soldier, true, true));
            var flame = SSpawnAtPosition("DHTileFire", coords.Offset(new Vector2(4, 0)));
            SEntMan.AddComponent<DHFireInstigatorComponent>(flame).Instigator = soldier;
            damage.TryChangeDamage(credited, new DamageSpecifier { DamageDict = { ["Heat"] = 1000 } },
                ignoreResistances: true, origin: flame);
            Assert.That(rule.NodeComplete, Is.True);
            Assert.That(account.Points, Is.EqualTo(initial + rule.NodeReward));

            var duplicate = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(5, 0)));
            SEntMan.EventBus.RaiseLocalEvent(duplicate,
                new ExaminedEvent(new FormattedMessage(), duplicate, soldier, true, true));
            damage.TryChangeDamage(duplicate, new DamageSpecifier { DamageDict = { ["Heat"] = 1000 } },
                ignoreResistances: true, origin: soldier);
            Assert.That(account.Points, Is.EqualTo(initial + rule.NodeReward));

            var discoveredCore = SSpawnAtPosition("DHRastarCore", coords.Offset(new Vector2(7, 0)));
            SEntMan.EventBus.RaiseLocalEvent(discoveredCore,
                new ExaminedEvent(new FormattedMessage(), discoveredCore, soldier, true, true));
            damage.TryChangeDamage(discoveredCore, new DamageSpecifier { DamageDict = { ["Heat"] = 2000 } },
                ignoreResistances: true, origin: soldier);
            Assert.That(rule.CoreComplete, Is.True);
            Assert.That(account.Points, Is.EqualTo(initial + rule.NodeReward + rule.CoreReward));
        });
    }

    [Test]
    public async Task FireDamageCreditsTheIgniter()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        var initial = 0;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            var soldier = ServerSession!.AttachedEntity!.Value;
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            initial = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value).Points;
            var core = Server.System<DHRastarSystem>().FindCore()!.Value;
            var map = SEntMan.GetComponent<TransformComponent>(core).MapUid!.Value;
            var atmosphere = new GasMixture(2500) { Temperature = Atmospherics.T20C };
            atmosphere.AdjustMoles(Gas.Oxygen, 100);
            atmosphere.AdjustMoles(Gas.Nitrogen, 300);
            Server.System<AtmosphereSystem>().SetMapAtmosphere(map, false, atmosphere);
            target = SSpawnAtPosition("DHRastarNode", new EntityCoordinates(map, new Vector2(1000, 1000)));
            SEntMan.EventBus.RaiseLocalEvent(target,
                new ExaminedEvent(new FormattedMessage(), target, soldier, true, true));
            Server.System<DamageableSystem>().TryChangeDamage(target,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 195 } }, ignoreResistances: true, origin: core);
            var fire = Server.System<FlammableSystem>();
            fire.AdjustFireStacks(target, 10);
            fire.Ignite(target, soldier);
            SEntMan.AddComponent<DHFireInstigatorComponent>(target).Instigator = soldier;
        });

        await Pair.RunTicksSync(90);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.NodeComplete, Is.True, SEntMan.EntityExists(target)
                ? $"Damage: {Server.System<DamageableSystem>().GetTotalDamage(target)}, fire: {SEntMan.GetComponent<FlammableComponent>(target).OnFire}"
                : "Target destroyed without credit");
            Assert.That(SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value).Points,
                Is.EqualTo(initial + rule.NodeReward));
        });
    }

    [Test]
    public async Task ArmedC4CreditsExpeditionForObservedNode()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        var initial = 0;
        await Server.WaitAssertion(() =>
        {
            var soldier = ServerSession!.AttachedEntity!.Value;
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            initial = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value).Points;
            var core = Server.System<DHRastarSystem>().FindCore()!.Value;
            var coords = SEntMan.GetComponent<TransformComponent>(core).Coordinates.Offset(new Vector2(4, 0));
            var target = SSpawnAtPosition("DHRastarNode", coords);
            SEntMan.EventBus.RaiseLocalEvent(target,
                new ExaminedEvent(new FormattedMessage(), target, soldier, true, true));
            Server.System<DamageableSystem>().TryChangeDamage(target,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 199 } }, ignoreResistances: true, origin: core);
            var charge = SSpawnAtPosition("C4", coords);
            Assert.That(Server.System<TriggerSystem>().ActivateTimerTrigger(charge, soldier), Is.True);
        });

        await Pair.RunTicksSync(480);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.NodeComplete, Is.True);
            Assert.That(SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value).Points,
                Is.EqualTo(initial + rule.NodeReward));
        });
    }

    [Test]
    public async Task OrdersSpendPointsAndRejectInsufficientBalance()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKQuartermaster", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(60);

        EntityUid console = default;
        EntityUid lift = default;
        EntityUid station = default;
        Content.Shared.Cargo.CargoOrderData delivered = null;
        await Server.WaitAssertion(() =>
        {
            var quartermaster = ServerSession!.AttachedEntity!.Value;
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            station = rule.CarrierStationUid!.Value;
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(station);
            var orders = SEntMan.GetComponent<StationCargoOrderDatabaseComponent>(station);
            console = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHEKComputerCargoOrders").Owner;
            lift = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHEKCargoLift").Owner;
            var telepad = SEntMan.GetComponent<CargoTelepadComponent>(lift);
            Assert.That(Server.System<AccessReaderSystem>().IsAllowed(quartermaster, console), Is.True);
            Assert.That(points.Points, Is.EqualTo(8000));

            var request = new CargoConsoleAddOrderMessage("EC", "test", "DHEKRAS", 2) { Actor = quartermaster };
            SEntMan.EventBus.RaiseLocalEvent(console, request);
            var order = orders.Orders["Cargo"].Single();
            SEntMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleApproveOrderMessage(order.OrderId) { Actor = quartermaster });
            Assert.That(points.Points, Is.EqualTo(6800));
            Assert.That(telepad.CurrentOrders, Has.Count.EqualTo(1));
            delivered = telepad.CurrentOrders.Single();

            points.Points = 0;
            SEntMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleAddOrderMessage("EC", "test", "DHEKRAS", 1) { Actor = quartermaster });
            var rejected = orders.Orders["Cargo"].Single();
            SEntMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleApproveOrderMessage(rejected.OrderId) { Actor = quartermaster });
            Assert.That(points.Points, Is.Zero);
            Assert.That(rejected.Approved, Is.False);
            Assert.That(telepad.CurrentOrders, Has.Count.EqualTo(1));
        });

        await Pair.RunTicksSync(360);
        await Server.WaitAssertion(() =>
        {
            var quartermaster = ServerSession!.AttachedEntity!.Value;
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(station);
            var orders = SEntMan.GetComponent<StationCargoOrderDatabaseComponent>(station);
            var telepad = SEntMan.GetComponent<CargoTelepadComponent>(lift);
            Assert.That(points.Points, Is.Zero);
            Assert.That(delivered!.NumDispatched, Is.EqualTo(2));
            Assert.That(telepad.CurrentOrders, Is.Empty);

            points.Points = 1000;
            Server.System<DeviceLinkSystem>().RemoveSinkFromSource(console, lift);
            var rejected = orders.Orders["Cargo"].Single();
            SEntMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleApproveOrderMessage(rejected.OrderId) { Actor = quartermaster });
            Assert.That(points.Points, Is.EqualTo(1000));
            Assert.That(rejected.Approved, Is.False);
            Assert.That(telepad.CurrentOrders, Is.Empty);

            var ui = Server.System<UserInterfaceSystem>();
            var coords = SEntMan.GetComponent<TransformComponent>(quartermaster).Coordinates;
            var tablet = SSpawnAtPosition("DHCommandTabletExpedition", coords);
            var authorized = new ActivatableUIOpenAttemptEvent(quartermaster, true);
            SEntMan.EventBus.RaiseLocalEvent(tablet, authorized);
            Assert.That(authorized.Cancelled, Is.False);
            var civilian = SSpawnAtPosition("MobHuman", coords);
            var unauthorized = new ActivatableUIOpenAttemptEvent(civilian, true);
            SEntMan.EventBus.RaiseLocalEvent(tablet, unauthorized);
            Assert.That(unauthorized.Cancelled, Is.True);
            var objectives = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHComputerExpeditionObjectives").Owner;
            var squads = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHComputerSquadsExpedition").Owner;
            var overwatch = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHComputerOverwatchExpedition").Owner;
            ui.OpenUi(console, Content.Shared.Cargo.CargoConsoleUiKey.Orders, quartermaster);
            ui.OpenUi(objectives, DHExpeditionObjectivesUiKey.Key, quartermaster);
            ui.OpenUi(squads, DHSquadConsoleUiKey.Key, quartermaster);
            ui.OpenUi(overwatch, DHOverwatchUiKey.Key, quartermaster);
            ui.OpenUi(tablet, DHFactionAnnouncerUiKey.Key, quartermaster);
            Assert.That(ui.IsUiOpen(console, Content.Shared.Cargo.CargoConsoleUiKey.Orders, quartermaster), Is.True);
            Server.System<DHRastarSystem>().MakeStricken(quartermaster);
            Assert.That(ui.IsUiOpen(console, Content.Shared.Cargo.CargoConsoleUiKey.Orders, quartermaster), Is.False);
            Assert.That(ui.IsUiOpen(objectives, DHExpeditionObjectivesUiKey.Key, quartermaster), Is.False);
            Assert.That(ui.IsUiOpen(squads, DHSquadConsoleUiKey.Key, quartermaster), Is.False);
            Assert.That(ui.IsUiOpen(overwatch, DHOverwatchUiKey.Key, quartermaster), Is.False);
            Assert.That(ui.IsUiOpen(tablet, DHFactionAnnouncerUiKey.Key, quartermaster), Is.False);
            Assert.That(SEntMan.HasComponent<DHAssaultFighterComponent>(quartermaster), Is.False);
            foreach (var target in new[] { console, objectives, squads, overwatch, tablet })
            {
                var openAttempt = new ActivatableUIOpenAttemptEvent(quartermaster, true);
                SEntMan.EventBus.RaiseLocalEvent(target, openAttempt);
                Assert.That(openAttempt.Cancelled, Is.True);
            }
        });
    }

    [Test]
    public async Task LandingRequiresContinuousUncontestedPresence()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        EntityUid enemy = default;
        var initial = 0;
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value);
            initial = points.Points;
            var zone = SEntMan.EntityQuery<DHLandingZoneComponent>()
                .Single(z => z.Indoor && !z.Temporary).Owner;
            var coords = SEntMan.GetComponent<TransformComponent>(zone).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(ServerSession!.AttachedEntity!.Value, coords);
            Server.System<GodmodeSystem>().EnableGodmode(ServerSession.AttachedEntity.Value);
        });

        await Pair.RunTicksSync(240);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value);
            Assert.That(rule.ReconComplete, Is.True);
            Assert.That(rule.LandingHeldSince, Is.Not.Null);
            Assert.That(points.Points, Is.EqualTo(initial + rule.ReconReward));
            var zone = SEntMan.EntityQuery<DHLandingZoneComponent>()
                .Single(z => z.Indoor && !z.Temporary).Owner;
            var coords = SEntMan.GetComponent<TransformComponent>(zone).Coordinates;
            enemy = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(1, 0)));
            SEntMan.AddComponent<DHRastarComponent>(enemy);
        });

        await Pair.RunTicksSync(240);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value);
            Assert.That(rule.ReconComplete, Is.True);
            Assert.That(rule.LandingComplete, Is.False);
            Assert.That(rule.LandingHeldSince, Is.Null);
            Assert.That(points.Points, Is.EqualTo(initial + rule.ReconReward));
            SEntMan.DeleteEntity(enemy);
        });

        await Pair.RunTicksSync(2880);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var points = SEntMan.GetComponent<DHExpeditionPointsComponent>(rule.CarrierStationUid!.Value);
            Assert.That(rule.LandingComplete, Is.True);
            Assert.That(points.Points, Is.EqualTo(initial + rule.ReconReward + rule.LandingReward));
        });
    }

    [Test]
    public async Task LateJoinAssignsExpeditionSquadAndLeader()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var session = ServerSession!;
            var original = session.AttachedEntity!.Value;
            var firstSquad = SEntMan.GetComponent<DHSquadMemberComponent>(original).Squad;
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            var ticker = Server.System<ServerGameTicker>();
            ticker.Respawn(session);
            ticker.MakeJoinGame(session, rule.CarrierStationUid!.Value, "DHEKRifleman", silent: true);

            var late = session.AttachedEntity!.Value;
            Assert.That(late, Is.Not.EqualTo(original));
            Assert.That(SEntMan.GetComponent<DHAssaultFighterComponent>(late).Faction,
                Is.EqualTo(DHAssaultFaction.Expedition));
            var member = SEntMan.GetComponent<DHSquadMemberComponent>(late);
            Assert.That(member.Squad, Is.Not.EqualTo(firstSquad));
            Assert.That(member.Leader, Is.False);
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(late, "ears", out var headset), Is.True);
            var holder = SEntMan.GetComponent<EncryptionKeyHolderComponent>(headset!.Value);
            var squad = Server.ResolveDependency<IPrototypeManager>().Index(member.Squad);
            Assert.That(holder.KeyContainer.ContainedEntities.Any(key =>
                SEntMan.GetComponent<MetaDataComponent>(key).EntityPrototype?.ID == squad.Key.Id), Is.True);

            ticker.Respawn(session);
            ticker.MakeJoinGame(session, rule.CarrierStationUid.Value, "DHEKSergeant", silent: true);
            var leader = SEntMan.GetComponent<DHSquadMemberComponent>(session.AttachedEntity!.Value);
            Assert.That(leader.Leader, Is.True);
            Assert.That(leader.Squad.Id, Is.AnyOf("Foxtrot", "Omicron"));
            Server.System<DHRastarSystem>().MakeStricken(late);
            Assert.That(SEntMan.HasComponent<DHSquadMemberComponent>(late), Is.False);
            Assert.That(holder.KeyContainer.ContainedEntities.Any(key =>
                SEntMan.GetComponent<MetaDataComponent>(key).EntityPrototype?.ID == squad.Key.Id), Is.False);
        });
    }

    [Test]
    public async Task SpreadStagesRespectThresholdsDelaysAndColonyBoundary()
    {
        Server.CfgMan.SetCVar(CCVars.GameMap, "DHDistressSaltern");
        await Pair.SetJobPriority("DHEKRifleman", JobPriority.High);
        await Pair.WaitCommand("setgamepreset DHDistressSignal");
        await Server.WaitPost(() => Server.System<ServerGameTicker>().ToggleReadyAll(true));
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(30);

        // DarkestHour: thresholds raised 2026-12-10 (3/140 spreading, 5/280 critical, 4min rise).
        // Tick waits scaled from prior 90s-rise calibration (~36.7 ticks/s effective).
        const int risePendingTicks = 7200;
        const int riseCommitTicks = 2400;
        const int fallPendingTicks = 5100;
        const int fallCommitTicks = 900;

        var newNodes = new List<EntityUid>();
        var initialNodes = new List<EntityUid>();
        var carrierEntities = new List<EntityUid>();
        EntityUid upperMap = default;
        EntityUid colonyMap = default;
        var spreadNodes = 3;
        var spreadCover = 140;
        var criticalNodes = 5;
        var criticalCover = 280;
        await Server.WaitAssertion(() =>
        {
            Server.System<GodmodeSystem>().EnableGodmode(ServerSession!.AttachedEntity!.Value);
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            spreadNodes = rule.SpreadNodes;
            spreadCover = rule.SpreadCover;
            criticalNodes = rule.CriticalNodes;
            criticalCover = rule.CriticalCover;
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Local));

            foreach (var source in SEntMan.EntityQuery<DHRastarSourceComponent>())
            {
                source.GrowthPerTick = 0;
                if (!source.Core)
                    initialNodes.Add(source.Owner);
            }
            // Starter maps are map-dependent (Saltern ships 1 non-core node in yml).
            Assert.That(initialNodes, Has.Count.GreaterThanOrEqualTo(1));
            Assert.That(initialNodes.Count, Is.LessThan(spreadNodes),
                "Starter node count should stay below Spreading threshold so round opens Local.");
            Assert.That(initialNodes.All(node => SEntMan.GetComponent<TransformComponent>(node).Anchored), Is.True);
            foreach (var cover in SEntMan.EntityQuery<DHRastarCoverComponent>().ToArray())
                SEntMan.DeleteEntity(cover.Owner);

            var carrierCoords = SEntMan.GetComponent<TransformComponent>(ServerSession.AttachedEntity.Value).Coordinates;
            for (var i = 0; i < criticalCover; i++)
            {
                var cover = SSpawnAtPosition(null, carrierCoords);
                SEntMan.AddComponent<DHRastarCoverComponent>(cover);
                carrierEntities.Add(cover);
            }
            for (var i = 0; i < criticalNodes; i++)
            {
                var node = SSpawnAtPosition("DHRastarNode", carrierCoords.Offset(new Vector2(i + 1, 0)));
                SEntMan.GetComponent<DHRastarSourceComponent>(node).GrowthPerTick = 0;
                Assert.That(SEntMan.GetComponent<TransformComponent>(node).Anchored, Is.True);
                carrierEntities.Add(node);
            }
        });

        await Pair.RunTicksSync(360);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Local));
            Assert.That(rule.SpreadCandidateSince, Is.Null);
            foreach (var entity in carrierEntities)
                SEntMan.DeleteEntity(entity);

            colonyMap = Server.System<MapSystem>().GetMapOrInvalid(rule.ColonyMap);
            SEntMan.EnsureComponent<DHZLevelComponent>(colonyMap).Stack = 0;
            upperMap = Server.System<MapSystem>().CreateMap(out _);
            SEntMan.AddComponent<DHZLevelComponent>(upperMap);
            var upperCover = SSpawnAtPosition(null, new EntityCoordinates(upperMap, Vector2.Zero));
            SEntMan.AddComponent<DHRastarCoverComponent>(upperCover);
            var coords = SEntMan.GetComponent<TransformComponent>(initialNodes[0]).Coordinates;
            // Cover alone must not raise stage without enough nodes.
            for (var i = 0; i < spreadCover; i++)
            {
                var cover = SSpawnAtPosition(null, coords);
                SEntMan.AddComponent<DHRastarCoverComponent>(cover);
            }
        });

        await Pair.RunTicksSync(360);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Local));
            Assert.That(rule.SpreadCandidateSince, Is.Null);
            var stack = Server.System<DHZLevelSystem>().NewStack();
            SEntMan.GetComponent<DHZLevelComponent>(colonyMap).Stack = stack;
            var upper = SEntMan.GetComponent<DHZLevelComponent>(upperMap);
            upper.Stack = stack;
            upper.Level = 1;
            Server.System<DHZLevelSystem>().RebuildMapLinks(stack);

            // Now meet Spreading node threshold on colony stack.
            var coords = SEntMan.GetComponent<TransformComponent>(initialNodes[0]).Coordinates;
            var need = spreadNodes - initialNodes.Count;
            for (var i = 0; i < need; i++)
            {
                var node = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(i + 1, 0)));
                SEntMan.GetComponent<DHRastarSourceComponent>(node).GrowthPerTick = 0;
                Assert.That(SEntMan.GetComponent<TransformComponent>(node).Anchored, Is.True);
                newNodes.Add(node);
            }
        });

        await Pair.RunTicksSync(risePendingTicks);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityQuery<DHDistressRuleComponent>().Single().SpreadStage,
                Is.EqualTo(DHDistressSpreadStage.Local)));
        await Pair.RunTicksSync(riseCommitTicks);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Spreading));
            var coords = SEntMan.GetComponent<TransformComponent>(initialNodes[0]).Coordinates;
            for (var i = 0; i < criticalCover - spreadCover; i++)
            {
                var cover = SSpawnAtPosition(null, coords);
                SEntMan.AddComponent<DHRastarCoverComponent>(cover);
            }
            var haveNodes = initialNodes.Count + newNodes.Count;
            for (var i = 0; i < criticalNodes - haveNodes; i++)
            {
                var node = SSpawnAtPosition("DHRastarNode", coords.Offset(new Vector2(i + 10, 0)));
                SEntMan.GetComponent<DHRastarSourceComponent>(node).GrowthPerTick = 0;
                Assert.That(SEntMan.GetComponent<TransformComponent>(node).Anchored, Is.True);
                newNodes.Add(node);
            }
        });

        await Pair.RunTicksSync(risePendingTicks);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityQuery<DHDistressRuleComponent>().Single().SpreadStage,
                Is.EqualTo(DHDistressSpreadStage.Spreading)));
        await Pair.RunTicksSync(riseCommitTicks);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Critical));
            foreach (var node in newNodes)
                SEntMan.DeleteEntity(node);
            newNodes.Clear();
        });

        await Pair.RunTicksSync(fallPendingTicks);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityQuery<DHDistressRuleComponent>().Single().SpreadStage,
                Is.EqualTo(DHDistressSpreadStage.Critical)));
        await Pair.RunTicksSync(fallCommitTicks);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.EntityQuery<DHDistressRuleComponent>().Single();
            // Starter non-core nodes alone are below Spreading (SpreadNodes=3) → fall to Local.
            Assert.That(rule.SpreadStage, Is.EqualTo(DHDistressSpreadStage.Local));
            foreach (var node in initialNodes)
                SEntMan.DeleteEntity(node);
        });

        await Pair.RunTicksSync(360);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityQuery<DHDistressRuleComponent>().Single().SpreadStage,
                Is.EqualTo(DHDistressSpreadStage.Local)));
    }
}
