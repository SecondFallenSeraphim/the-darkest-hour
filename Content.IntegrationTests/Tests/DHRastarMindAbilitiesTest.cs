using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Reflection;
using Content.Client._DarkestHour.Rastar;
using Content.IntegrationTests.Fixtures;
using Content.Server._DarkestHour.Rastar;
using Content.Server.Doors.Systems;
using Content.Server.Gravity;
using Content.Server.Mind;
using Content.Server.NPC.HTN;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.UserInterface;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests;

public sealed class DHRastarMindAbilitiesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task RecoveryPheromoneRestoresPersonalBiomass()
    {
        await Pair.CreateTestMap();
        EntityUid ally = default;
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var mind = SSpawnAtPosition("DHRastarMindPlayer", coords);
            SEntMan.GetComponent<DHRastarMindComponent>(mind).ActivePheromone = DHRastarPheromoneMode.Recovery;
            ally = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(ally);
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(ally);
            personal.Amount = 0;
            personal.Regen = 0;
            personal.CoverRegen = 0;
        });
        await Pair.RunTicksSync(70);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(ally).Amount, Is.GreaterThan(0)));
    }

    [Test]
    public async Task FrenzyBuffAppliesToHeldWeapons()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var user = SSpawnAtPosition("MobHuman", coords);
            var target = SSpawnAtPosition("MobHuman", coords);
            var weapon = SSpawnAtPosition("Crowbar", coords);
            var buff = SEntMan.AddComponent<DHRastarPheromoneBuffComponent>(user);
            buff.Mode = DHRastarPheromoneMode.Frenzy;
            buff.Until = TimeSpan.MaxValue;
            var hit = new MeleeHitEvent(new HashSet<EntityUid> { target }, user, weapon, new DamageSpecifier(), null);
            SEntMan.EventBus.RaiseLocalEvent(weapon, hit);
            Assert.That(hit.BonusDamage.DamageDict["Slash"].Float(), Is.EqualTo(2f));
        });
    }

    [Test]
    public async Task MindMenusBuildAndUsePersonalBiomass()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var actions = Server.System<SharedActionsSystem>();
        EntityUid mind = default;
        EntityUid ally = default;
        await Server.WaitAssertion(() =>
        {
            mind = SSpawnAtPosition("DHRastarMindPlayer", coords);
            var minds = Server.System<MindSystem>();
            var playerMind = minds.CreateMind(ServerSession!.UserId, "Mind test");
            minds.TransferTo(playerMind, mind, ghostCheckOverride: true);
            SSpawnAtPosition("DHRastarCover", coords);
            ally = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(ally);
            var build = actions.GetActions(mind).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarBuildMenu");
            actions.PerformAction(mind, build, new DHRastarBuildMenuActionEvent { Target = coords });
        });
        await Pair.RunTicksSync(15);
        var netMind = SEntMan.GetNetEntity(mind);
        await Client.WaitAssertion(() =>
        {
            var owner = CEntMan.GetEntity(netMind);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(owner);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarBuildMenuUiKey.Key, out var bui), Is.True);
            var state = typeof(DHRastarBuildMenuBoundUserInterface)
                .GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bui) as DHRastarBuildMenuState;
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.Unavailable.ContainsKey(DHRastarBuildChoice.Door), Is.False);
            Assert.That(state.Unavailable[DHRastarBuildChoice.Core], Is.EqualTo("dh-rastar-build-insufficient"));
        });
        await Server.WaitPost(() => SEntMan.GetComponent<DHRastarMindComponent>(mind).Points = 300);
        await Pair.RunTicksSync(60);
        await Client.WaitAssertion(() =>
        {
            var owner = CEntMan.GetEntity(netMind);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(owner);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarBuildMenuUiKey.Key, out var bui), Is.True);
            var state = typeof(DHRastarBuildMenuBoundUserInterface)
                .GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bui) as DHRastarBuildMenuState;
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.Unavailable.ContainsKey(DHRastarBuildChoice.Core), Is.False);
            bui!.SendMessage(new DHRastarBuildSelectMessage(DHRastarBuildChoice.Door));
        });
        await Server.WaitPost(() => SEntMan.GetComponent<DHRastarMindComponent>(mind).Points = 100);
        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta =>
                meta.EntityPrototype?.ID == "DHRastarDoor"), Is.True);
            var mindState = SEntMan.GetComponent<DHRastarMindComponent>(mind);
            Assert.That(mindState.Points, Is.LessThan(100));
            var aura = actions.GetActions(mind).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarPheromones");
            actions.PerformAction(mind, aura);
        });
        await Pair.RunTicksSync(15);
        await Client.WaitAssertion(() =>
        {
            var owner = CEntMan.GetEntity(netMind);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(owner);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarPheromoneMenuUiKey.Key, out var bui), Is.True);
            bui!.SendMessage(new DHRastarPheromoneSelectMessage(DHRastarPheromoneMode.Ward));
        });
        await Pair.RunTicksSync(70);
        await Server.WaitAssertion(() =>
        {
            var state = SEntMan.GetComponent<DHRastarMindComponent>(mind);
            Assert.That(state.ActivePheromone, Is.EqualTo(DHRastarPheromoneMode.Ward));
            Assert.That(state.PersonalBiomass, Is.LessThan(state.MaxPersonalBiomass));
            Assert.That(SEntMan.GetComponent<DHRastarPheromoneBuffComponent>(ally).Mode,
                Is.EqualTo(DHRastarPheromoneMode.Ward));
        });
    }

    [Test]
    public async Task GrowthMarkTrapAndBiologicalDoor()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var map = Server.System<SharedMapSystem>();
        var doors = Server.System<DoorSystem>();
        var damage = Server.System<DamageableSystem>();
        var actions = Server.System<SharedActionsSystem>();
        EntityUid door = default;
        EntityUid trap = default;
        EntityUid nearBody = default;
        EntityUid farBody = default;
        NetEntity netDoor = default;

        await Server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 6; x++)
                map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, coords.Offset(new Vector2(x, 0)), Pair.TestMap.Tile.Tile);

            var mind = SSpawnAtPosition("DHRastarMindPlayer", coords);
            var biomass = SEntMan.GetComponent<DHRastarMindComponent>(mind);
            biomass.Points = 200;
            biomass.Regen = 0;
            var node = SSpawnAtPosition("DHRastarNode", coords);
            var source = SEntMan.GetComponent<DHRastarSourceComponent>(node);
            Assert.That(damage.TryChangeDamage(node, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }), Is.True);
            Assert.That(damage.GetTotalDamage(node).Float(), Is.GreaterThan(0));
            var nodeCoords = coords;
            var doorCoords = coords.Offset(new Vector2(3, 0));
            var trapCoords = coords.Offset(new Vector2(4, 0));
            SSpawnAtPosition("DHRastarCover", doorCoords);
            SSpawnAtPosition("DHRastarCover", trapCoords);
            SSpawnAtPosition("DHRastarCover", coords.Offset(new Vector2(1, 0)));
            SSpawnAtPosition("DHRastarCover", coords.Offset(new Vector2(5, 0)));

            Entity<ActionComponent> FindAction(string id) => actions.GetActions(mind).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == id);

            var boostAction = FindAction("DHActionRastarBoost");
            var invalid = (DHRastarBoostActionEvent) actions.GetEvent(boostAction)!;
            invalid.Target = doorCoords;
            actions.PerformAction(mind, boostAction);
            Assert.That(invalid.Handled, Is.False);
            Assert.That(biomass.Points, Is.EqualTo(200));

            var boost = invalid;
            boost.Target = nodeCoords;
            actions.PerformAction(mind, boostAction);
            Assert.That(boost.Handled, Is.True);
            Assert.That(actions.IsCooldownActive(boostAction.Comp), Is.True);
            Assert.That(source.BoostUntil, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(biomass.Points, Is.EqualTo(160));
            var duplicate = new DHRastarBoostActionEvent { Target = nodeCoords };
            SEntMan.EventBus.RaiseLocalEvent(mind, duplicate);
            Assert.That(duplicate.Handled, Is.False);
            Assert.That(biomass.Points, Is.EqualTo(160));

            var markAction = FindAction("DHActionRastarMark");
            var mark = (DHRastarMarkActionEvent) actions.GetEvent(markAction)!;
            mark.Target = nodeCoords;
            actions.PerformAction(mind, markAction);
            Assert.That(mark.Handled, Is.True);
            Assert.That(actions.IsCooldownActive(markAction.Comp), Is.True);
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Count(meta =>
                meta.EntityPrototype?.ID == "DHRastarHuntMark"), Is.EqualTo(1));

            Assert.That(actions.GetActions(mind).Any(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarBuildMenu"), Is.True);
            var doorAction = new DHRastarBuildActionEvent { Target = doorCoords, Structure = "DHRastarDoor", Cost = 25 };
            SEntMan.EventBus.RaiseLocalEvent(mind, doorAction);
            Assert.That(doorAction.Handled, Is.True);
            var occupied = new DHRastarBuildActionEvent { Target = doorCoords, Structure = "DHRastarTrap", Cost = 30 };
            SEntMan.EventBus.RaiseLocalEvent(mind, occupied);
            Assert.That(occupied.Handled, Is.False);
            Assert.That(biomass.Points, Is.EqualTo(135));
            door = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHRastarDoor").Owner;
            netDoor = SEntMan.GetNetEntity(door);
            var trapAction = new DHRastarBuildActionEvent { Target = trapCoords, Structure = "DHRastarTrap", Cost = 30 };
            SEntMan.EventBus.RaiseLocalEvent(mind, trapAction);
            Assert.That(trapAction.Handled, Is.True);
            trap = SEntMan.EntityQuery<MetaDataComponent>().Single(meta =>
                meta.EntityPrototype?.ID == "DHRastarTrap").Owner;
            Assert.That(biomass.Points, Is.EqualTo(105));
            Assert.That(SEntMan.GetComponent<TimedDespawnComponent>(trap).Lifetime, Is.EqualTo(60));

            var human = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(6, 0)));
            nearBody = SSpawnAtPosition("DHRastarHunter", coords.Offset(new Vector2(1, 0)));
            farBody = SSpawnAtPosition("DHRastarHunter", coords.Offset(new Vector2(5, 0)));
            SEntMan.RemoveComponent<HTNComponent>(nearBody);
            SEntMan.RemoveComponent<HTNComponent>(farBody);
            Assert.That(doors.CanOpen(door, user: human), Is.False);
            Assert.That(doors.CanOpen(door, user: null), Is.False);
            Server.System<DHRastarSystem>().MakeStricken(human);
            Assert.That(doors.CanOpen(door, user: human), Is.True);
            Assert.That(doors.TryOpen(door, user: nearBody), Is.True);
            damage.TryChangeDamage(nearBody, new DamageSpecifier { DamageDict = { ["Blunt"] = 40 } });
            damage.TryChangeDamage(farBody, new DamageSpecifier { DamageDict = { ["Blunt"] = 40 } });
        });

        await Pair.RunTicksSync(75);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(door).CanCollide, Is.False);
            Assert.That(damage.GetTotalDamage(nearBody).Float(), Is.LessThan(damage.GetTotalDamage(farBody).Float()));
            damage.TryChangeDamage(trap, new DamageSpecifier { DamageDict = { ["Heat"] = 20 } });
            if (SEntMan.EntityExists(trap))
                Assert.That(damage.GetTotalDamage(trap).Float(), Is.GreaterThanOrEqualTo(40));
        });
        await Client.WaitAssertion(() =>
        {
            var clientDoor = CEntMan.GetEntity(netDoor);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientDoor);
            Assert.That(Client.System<SpriteSystem>().LayerGetRsiState((clientDoor, sprite), 0).IsValid, Is.False);
        });

        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(trap), Is.False);
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(door).CanCollide, Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            var clientDoor = CEntMan.GetEntity(netDoor);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientDoor);
            Assert.That(Client.System<SpriteSystem>().LayerGetRsiState((clientDoor, sprite), 0).ToString(),
                Is.EqualTo("membrane"));
        });
    }

    [Test]
    public async Task TrapSlowsEnemiesButNotRastarAndExpires()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var map = Server.System<SharedMapSystem>();
        EntityUid human = default;
        EntityUid humanControl = default;
        EntityUid rastar = default;
        EntityUid rastarControl = default;
        EntityUid trap = default;

        await Server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 6; x++)
                map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, coords.Offset(new Vector2(x, 0)), Pair.TestMap.Tile.Tile);

            var gravity = SEntMan.EnsureComponent<GravityComponent>(Pair.TestMap.Grid);
            Server.System<GravitySystem>().EnableGravity(Pair.TestMap.Grid, gravity);
            trap = SSpawnAtPosition("DHRastarTrap", coords);
            SSpawnAtPosition("DHRastarTrap", coords.Offset(new Vector2(2, 0)));
            human = SSpawnAtPosition("MobHuman", coords);
            rastar = SSpawnAtPosition("DHRastarHunter", coords.Offset(new Vector2(2, 0)));
            humanControl = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(4, 0)));
            rastarControl = SSpawnAtPosition("DHRastarHunter", coords.Offset(new Vector2(6, 0)));
            SEntMan.RemoveComponent<HTNComponent>(rastar);
            SEntMan.RemoveComponent<HTNComponent>(rastarControl);
        });

        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            var slowed = SEntMan.GetComponent<MovementSpeedModifierComponent>(human);
            var normal = SEntMan.GetComponent<MovementSpeedModifierComponent>(humanControl);
            Assert.That(slowed.CurrentWalkSpeed, Is.LessThan(normal.CurrentWalkSpeed));
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(rastar).CurrentWalkSpeed,
                Is.EqualTo(SEntMan.GetComponent<MovementSpeedModifierComponent>(rastarControl).CurrentWalkSpeed));
            SEntMan.GetComponent<TimedDespawnComponent>(trap).Lifetime = 0.1f;
        });

        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(trap), Is.False);
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(human).CurrentWalkSpeed,
                Is.EqualTo(SEntMan.GetComponent<MovementSpeedModifierComponent>(humanControl).CurrentWalkSpeed));
        });
    }

    [Test]
    public async Task DamageAlertsAreThrottledAndCoreHasItsOwnAlert()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var damage = Server.System<DamageableSystem>();
        EntityUid node = default;
        EntityUid core = default;
        var nodeName = string.Empty;
        var coreName = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition("DHRastarMindPlayer", coords);
            var minds = Server.System<MindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId, "Alert test");
            minds.TransferTo(mind, body);
            node = SSpawnAtPosition("DHRastarNode", coords);
            core = SSpawnAtPosition("DHRastarCore", coords);
            nodeName = SEntMan.GetComponent<MetaDataComponent>(node).EntityName;
            coreName = SEntMan.GetComponent<MetaDataComponent>(core).EntityName;
        });
        await Pair.RunTicksSync(15);
        await Server.WaitPost(() => damage.TryChangeDamage(node, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var labels = Client.System<Content.Client.Popups.PopupSystem>().WorldLabels;
            Assert.That(labels.Count(label => label.Type == PopupType.LargeCaution && label.Text.Contains(nodeName)), Is.EqualTo(1));
        });

        await Server.WaitPost(() =>
        {
            damage.TryChangeDamage(node, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } });
            damage.TryChangeDamage(core, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } });
        });
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var labels = Client.System<Content.Client.Popups.PopupSystem>().WorldLabels;
            var alert = labels.Single(label => label.Type == PopupType.LargeCaution && label.Text.Contains(nodeName));
            Assert.That(alert.Repeats, Is.EqualTo(1));
            Assert.That(labels.Count(label => label.Type == PopupType.LargeCaution && label.Text.Contains(coreName)), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CasteUnlockAnnouncesToHive()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var actions = Server.System<SharedActionsSystem>();
        EntityUid mind = default;
        EntityUid ally = default;
        await Server.WaitAssertion(() =>
        {
            mind = SSpawnAtPosition("DHRastarMindPlayer", coords);
            var minds = Server.System<MindSystem>();
            var playerMind = minds.CreateMind(ServerSession!.UserId, "Unlock announce");
            minds.TransferTo(playerMind, mind, ghostCheckOverride: true);
            var biomass = SEntMan.GetComponent<DHRastarMindComponent>(mind);
            biomass.Points = 400;
            biomass.Regen = 0;
            // T2 caste unlocks require Mature (prior tier).
            biomass.Unlocks = DHRastarUnlockFlags.Mature;
            ally = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(ally);
            var unlock = actions.GetActions(mind).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarUnlockMenu");
            actions.PerformAction(mind, unlock);
        });
        await Pair.RunTicksSync(15);
        var netMind = SEntMan.GetNetEntity(mind);
        await Client.WaitAssertion(() =>
        {
            var owner = CEntMan.GetEntity(netMind);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(owner);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarUnlockMenuUiKey.Key, out var bui), Is.True);
            // T3 without both T2 must stay locked.
            bui!.SendMessage(new DHRastarUnlockSelectMessage(DHRastarUnlockChoice.Sprayer));
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarMindComponent>(mind).Unlocks.HasFlag(DHRastarUnlockFlags.Sprayer),
                Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            var owner = CEntMan.GetEntity(netMind);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(owner);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarUnlockMenuUiKey.Key, out var bui), Is.True);
            bui!.SendMessage(new DHRastarUnlockSelectMessage(DHRastarUnlockChoice.Hunter));
        });
        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarMindComponent>(mind).Unlocks.HasFlag(DHRastarUnlockFlags.Hunter),
                Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            var labels = Client.System<Content.Client.Popups.PopupSystem>().WorldLabels;
            Assert.That(labels.Any(label =>
                label.Type == PopupType.LargeCaution &&
                label.Text.Contains("Hunter", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }
}
