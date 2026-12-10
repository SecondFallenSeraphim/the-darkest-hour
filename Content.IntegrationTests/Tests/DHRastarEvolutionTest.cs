using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Content.Client._DarkestHour.Rastar;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Server._DarkestHour.Rastar;
using Content.Server.Atmos.Components;
using Content.Server.Mind;
using Content.Server.Gravity;
using Content.Server.NPC.HTN;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared._DarkestHour.Movement;
using Content.Shared._DarkestHour.Roles;
using Content.Shared.Actions;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Content.Shared.Standing;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffect;
using Content.Shared.Gravity;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests;

public sealed class DHRastarEvolutionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task BreachHitsOnlyAfterCollision()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        EntityUid ram = default;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(Pair.TestMap.Grid);
            Server.System<GravitySystem>().EnableGravity(Pair.TestMap.Grid, gravity);
            var map = Server.System<SharedMapSystem>();
            for (var x = 0; x <= 5; x++)
                map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, coords.Offset(new Vector2(x, 0)), Pair.TestMap.Tile.Tile);
            ram = SSpawnAtPosition("DHRastarRam", coords);
            SEntMan.RemoveComponent<HTNComponent>(ram);
            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(ram);
            evolution.Stage = DHRastarEvolutionStage.Upgraded;
            evolution.Upgrade = DHRastarUpgrade.Power;
            target = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(3f, 0)));
            SEntMan.RemoveComponent<BarotraumaComponent>(target);
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var breach = new DHRastarBreachActionEvent { Target = target };
            SEntMan.EventBus.RaiseLocalEvent(ram, breach);
            Assert.That(breach.Handled, Is.True);
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(target).Float(), Is.Zero);
            Assert.That(SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(ram).Amount, Is.EqualTo(70f));
        });
        await Pair.RunTicksSync(25);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<DamageableSystem>().GetAllDamage(target).DamageDict.GetValueOrDefault("Blunt").Float(), Is.GreaterThan(0)));
    }

    [TestCase("WallSolid")]
    [TestCase("DHRastarHunter")]
    public async Task BreachRespectsWallsAndDoesNotHarmAllies(string obstaclePrototype)
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        EntityUid target = default;
        EntityUid obstacle = default;
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(Pair.TestMap.Grid);
            Server.System<GravitySystem>().EnableGravity(Pair.TestMap.Grid, gravity);
            var map = Server.System<SharedMapSystem>();
            for (var x = 0; x <= 5; x++)
                map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, coords.Offset(new Vector2(x, 0)), Pair.TestMap.Tile.Tile);
            var ram = SSpawnAtPosition("DHRastarRam", coords);
            SEntMan.RemoveComponent<HTNComponent>(ram);
            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(ram);
            evolution.Stage = DHRastarEvolutionStage.Upgraded;
            evolution.Upgrade = DHRastarUpgrade.Power;
            target = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(3f, 0)));
            SEntMan.RemoveComponent<BarotraumaComponent>(target);
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(ram);
            personal.Amount = 29;
            var exhausted = new DHRastarBreachActionEvent { Target = target };
            SEntMan.EventBus.RaiseLocalEvent(ram, exhausted);
            Assert.That(exhausted.Handled, Is.False);
            personal.Amount = 100;
            var breach = new DHRastarBreachActionEvent { Target = target };
            SEntMan.EventBus.RaiseLocalEvent(ram, breach);
            Assert.That(breach.Handled, Is.True);
            obstacle = SSpawnAtPosition(obstaclePrototype, coords.Offset(new Vector2(1.5f, 0)));
            SEntMan.RemoveComponent<HTNComponent>(obstacle);
        });
        await Pair.RunTicksSync(25);
        await Server.WaitAssertion(() =>
        {
            var damage = Server.System<DamageableSystem>();
            if (obstaclePrototype == "WallSolid")
                Assert.That(damage.GetAllDamage(target).DamageDict.GetValueOrDefault("Blunt").Float(), Is.Zero);
            else
                Assert.That(damage.GetAllDamage(obstacle).DamageDict.GetValueOrDefault("Blunt").Float(), Is.Zero);
        });
    }

    [Test]
    public async Task CommonPulseSlowsEnemiesAndHunterMarkFollowsTarget()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var hunter = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(hunter);
            var target = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(1f, 0)));
            var ally = SSpawnAtPosition("DHRastarHunter", coords.Offset(new Vector2(1f, 1f)));
            SEntMan.RemoveComponent<HTNComponent>(ally);
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(hunter);
            personal.Amount = 100;
            var pulse = new DHRastarSporePulseActionEvent();
            SEntMan.EventBus.RaiseLocalEvent(hunter, pulse);
            Assert.That(pulse.Handled, Is.True);
            Assert.That(personal.Amount, Is.EqualTo(85));
            Assert.That(SEntMan.GetComponent<DHTimedSlowComponent>(target).Multiplier, Is.EqualTo(0.75f));
            Assert.That(SEntMan.HasComponent<DHTimedSlowComponent>(ally), Is.False);

            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(hunter);
            evolution.Stage = DHRastarEvolutionStage.Upgraded;
            evolution.Upgrade = DHRastarUpgrade.Resilience;
            var mark = new DHRastarHunterMarkActionEvent { Target = target };
            SEntMan.EventBus.RaiseLocalEvent(hunter, mark);
            Assert.That(mark.Handled, Is.True);
            Assert.That(personal.Amount, Is.EqualTo(75));
            var markers = SEntMan.EntityQuery<MetaDataComponent, TransformComponent>()
                .Where(pair => pair.Item1.EntityPrototype?.ID == "DHRastarHuntMark")
                .Select(pair => pair.Item2)
                .ToArray();
            Assert.That(markers, Has.Length.EqualTo(1));
            Assert.That(markers[0].ParentUid, Is.EqualTo(target));
        });
    }

    [TestCase("DHRastarHunter", DHRastarEvolutionStage.Upgraded, DHRastarEvolutionStage.Specialized)]
    [TestCase("DHRastarSprayer", DHRastarEvolutionStage.TierThreeUpgraded, DHRastarEvolutionStage.TierThree)]
    public async Task DegradationReturnsToPreviousStageAndPreservesBodyState(
        string prototype, DHRastarEvolutionStage stage, DHRastarEvolutionStage expected)
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition(prototype, Pair.TestMap!.GridCoords);
            SEntMan.RemoveComponent<HTNComponent>(body);
            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(body);
            evolution.Stage = stage;
            evolution.Upgrade = DHRastarUpgrade.Power;
            evolution.PreviousForm = DHRastarForm.Hunter;
            SEntMan.AddComponent<DHRastarHumanAppearanceComponent>(body).Name = "Test identity";
            var minds = Server.System<MindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId, "Test identity");
            minds.TransferTo(mind, body, ghostCheckOverride: true);
            var damage = Server.System<DamageableSystem>();
            damage.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, ignoreResistances: true);
            var before = damage.GetTotalDamage(body).Float();
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(body);
            personal.Amount = personal.Maximum / 2;
            var rastar = Server.System<DHRastarSystem>();
            Assert.That(rastar.TryDegrade(body), Is.True);
            body = ServerSession.AttachedEntity!.Value;
            var previous = SEntMan.GetComponent<DHRastarEvolutionComponent>(body);
            Assert.That(previous.Stage, Is.EqualTo(expected));
            Assert.That(previous.Upgrade, Is.EqualTo(DHRastarUpgrade.None));
            Assert.That(previous.PreviousForm, Is.EqualTo(DHRastarForm.Hunter));
            Assert.That(SEntMan.GetComponent<DHRastarHumanAppearanceComponent>(body).Name, Is.EqualTo("Test identity"));
            Assert.That(damage.GetTotalDamage(body).Float(), Is.EqualTo(before));
            personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(body);
            Assert.That(personal.Amount / personal.Maximum, Is.EqualTo(0.5f));
            if (stage == DHRastarEvolutionStage.TierThreeUpgraded)
            {
                Assert.That(rastar.TryDegrade(body), Is.True);
                body = ServerSession.AttachedEntity!.Value;
                Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Form, Is.EqualTo(DHRastarForm.Hunter));
            }
            Assert.That(rastar.TryDegrade(body), Is.True);
            body = ServerSession.AttachedEntity!.Value;
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage, Is.EqualTo(DHRastarEvolutionStage.Mature));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(body).EntityName, Is.EqualTo("Test identity"));
            Assert.That(damage.GetTotalDamage(body).Float(), Is.EqualTo(before));
        });
    }

    [Test]
    public async Task EvolutionRechecksBiomassAndCancelsOnMovement()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var minds = Server.System<MindSystem>();
        var rastar = Server.System<DHRastarSystem>();
        EntityUid body = default;
        DHRastarMindComponent biomass = default!;
        await Server.WaitAssertion(() =>
        {
            var shared = SSpawnAtPosition("DHRastarMindPlayer", coords);
            biomass = SEntMan.GetComponent<DHRastarMindComponent>(shared);
            biomass.Points = 100;
            biomass.Regen = 0;
            SSpawnAtPosition("DHRastarProcessor", coords);
            body = SSpawnAtPosition("MobHuman", coords);
            minds.MakeSentient(body);
            var mind = minds.CreateMind(ServerSession!.UserId, "Evolution interruption");
            minds.TransferTo(mind, body);
            rastar.MakeStricken(body);
            Server.System<UserInterfaceSystem>().OpenUi(body, DHRastarEvolutionUiKey.Key, body);
        });
        await Pair.RunTicksSync(15);
        var net = SEntMan.GetNetEntity(body);
        async Task BeginEvolution()
        {
            await Client.WaitAssertion(() =>
            {
                var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(CEntMan.GetEntity(net));
                interfaces.ClientOpenInterfaces[DHRastarEvolutionUiKey.Key]
                    .SendMessage(new DHRastarEvolutionSelectMessage(DHRastarEvolutionChoice.Mature));
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Evolving, Is.True));
        }

        await BeginEvolution();
        await Server.WaitPost(() => biomass.Points = 0);
        await Pair.RunTicksSync(110);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Stricken));
            Assert.That(biomass.Points, Is.Zero);
            biomass.Points = 100;
        });
        await BeginEvolution();
        await Server.WaitPost(() =>
            Server.System<SharedTransformSystem>().SetCoordinates(body, coords.Offset(new Vector2(1f, 0f))));
        await Pair.RunTicksSync(110);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Stricken));
            Assert.That(biomass.Points, Is.EqualTo(100));
        });
    }

    [Test]
    public async Task SpitHitsApplyTheirEffectsWithoutParalyzingRastar()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var target = SSpawnAtPosition("MobHuman", coords);
            var ally = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(ally);
            var infectious = SSpawnAtPosition("DHRastarSpit", coords);
            SEntMan.GetComponent<DHRastarSporeProjectileComponent>(infectious).Chance = 1f;
            var infectionHit = new ProjectileHitEvent(new DamageSpecifier(), target);
            SEntMan.EventBus.RaiseLocalEvent(infectious, ref infectionHit);
            Assert.That(SEntMan.HasComponent<DHRastarInfectedComponent>(target), Is.True);

            var paralyzing = SSpawnAtPosition("DHRastarParalyzingSpit", coords);
            var humanHit = new ProjectileHitEvent(new DamageSpecifier(), target);
            SEntMan.EventBus.RaiseLocalEvent(paralyzing, ref humanHit);
            var allyHit = new ProjectileHitEvent(new DamageSpecifier(), ally);
            SEntMan.EventBus.RaiseLocalEvent(paralyzing, ref allyHit);
            var status = Server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
            Assert.That(status.HasStatusEffect(target, SharedStunSystem.StunId), Is.True);
            Assert.That(status.HasStatusEffect(ally, SharedStunSystem.StunId), Is.False);
        });
    }

    [TestCase("DHRastarSprayer", DHRastarEvolutionStage.TierThree, DHRastarUpgrade.None,
        DHRastarSpitType.Infective, DHRastarSpitType.Caustic, "DHRastarSpit", 12f)]
    [TestCase("DHRastarSprayer", DHRastarEvolutionStage.TierThreeUpgraded, DHRastarUpgrade.Power,
        DHRastarSpitType.Caustic, DHRastarSpitType.Infective, "DHRastarCausticSpit", 20f)]
    [TestCase("DHRastarHunter", DHRastarEvolutionStage.Upgraded, DHRastarUpgrade.Power,
        DHRastarSpitType.Paralyzing, DHRastarSpitType.Caustic, "DHRastarParalyzingSpit", 25f)]
    public async Task SpitConsumesBiomassAndRejectsUnavailableTypes(string prototype,
        DHRastarEvolutionStage stage, DHRastarUpgrade upgrade, DHRastarSpitType allowed,
        DHRastarSpitType unavailable, string projectile, float cost)
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var body = SSpawnAtPosition(prototype, coords);
            SEntMan.RemoveComponent<HTNComponent>(body);
            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(body);
            evolution.Stage = stage;
            evolution.Upgrade = upgrade;
            var biomass = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(body);
            biomass.Amount = 100f;
            var rejected = new DHRastarSpitActionEvent { Target = coords.Offset(new Vector2(1, 0)), Type = unavailable };
            SEntMan.EventBus.RaiseLocalEvent(body, rejected);
            Assert.That(rejected.Handled, Is.False);
            Assert.That(biomass.Amount, Is.EqualTo(100f));
            var shot = new DHRastarSpitActionEvent { Target = coords.Offset(new Vector2(1, 0)), Type = allowed };
            SEntMan.EventBus.RaiseLocalEvent(body, shot);
            Assert.That(shot.Handled, Is.True);
            Assert.That(biomass.Amount, Is.EqualTo(100f - cost));
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta =>
                meta.EntityPrototype?.ID == projectile), Is.True);
            biomass.Amount = cost - 1;
            var exhausted = new DHRastarSpitActionEvent { Target = coords.Offset(new Vector2(1, 0)), Type = allowed };
            SEntMan.EventBus.RaiseLocalEvent(body, exhausted);
            Assert.That(exhausted.Handled, Is.False);
            Assert.That(biomass.Amount, Is.EqualTo(cost - 1));
        });
    }

    [Test]
    public void TierLimitsAndUpgradedBranches()
    {
        Assert.That(DHRastarEvolution.CanEvolveToTierTwo(1, 0, 0), Is.True);
        Assert.That(DHRastarEvolution.CanEvolveToTierTwo(2, 0, 0), Is.False);
        Assert.That(DHRastarEvolution.CanEvolveToTierTwo(3, 0, 0), Is.True);
        Assert.That(DHRastarEvolution.CanEvolveToTierTwo(5, 1, 0), Is.False);
        Assert.That(DHRastarEvolution.CanEvolveToTierTwo(6, 1, 0), Is.True);
        Assert.That(DHRastarEvolution.CanEvolveToTierThree(1, 1, 0), Is.True);
        Assert.That(DHRastarEvolution.CanEvolveToTierThree(6, 2, 0), Is.False);
        Assert.That(DHRastarEvolution.CanEvolveToTierThree(9, 3, 0), Is.True);
        Assert.That(DHRastarEvolution.CanEvolveToTierThree(9, 3, 1), Is.False);
        Assert.That(DHRastarEvolution.TryGetCost(DHRastarEvolutionStage.Upgraded,
            DHRastarEvolutionChoice.Sprayer, out _), Is.False);
        Assert.That(DHRastarEvolution.TryGetCost(DHRastarEvolutionStage.Specialized,
            DHRastarEvolutionChoice.Sprayer, out _), Is.True);
    }

    [Test]
    public async Task ForcedDegradationHasServerCooldown()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var coords = Pair.TestMap!.GridCoords;
            var mind = SSpawnAtPosition("DHRastarMindPlayer", coords);
            var firstBody = SSpawnAtPosition("DHRastarHunter", coords);
            var secondBody = SSpawnAtPosition("DHRastarHunter", coords);
            var first = new DHRastarForcedDegradeActionEvent { Target = firstBody };
            SEntMan.EventBus.RaiseLocalEvent(mind, first);
            Assert.That(first.Handled, Is.True);
            var second = new DHRastarForcedDegradeActionEvent { Target = secondBody };
            SEntMan.EventBus.RaiseLocalEvent(mind, second);
            Assert.That(second.Handled, Is.False);
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(secondBody).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Specialized));
        });
    }

    [TestCase(DHRastarEvolutionChoice.Ram, DHRastarForm.Ram, "DHRastarRam", "DHActionRastarSlam", DHRastarEvolutionChoice.Resilience, "DHActionRastarGuardian")]
    [TestCase(DHRastarEvolutionChoice.Ram, DHRastarForm.Ram, "DHRastarRam", "DHActionRastarSlam", DHRastarEvolutionChoice.Power, "DHActionRastarBrute")]
    [TestCase(DHRastarEvolutionChoice.Hunter, DHRastarForm.Hunter, "DHRastarHunter", "DHActionRastarRush", DHRastarEvolutionChoice.Power, "DHActionRastarVineLash")]
    [TestCase(DHRastarEvolutionChoice.Hunter, DHRastarForm.Hunter, "DHRastarHunter", "DHActionRastarRush", DHRastarEvolutionChoice.Resilience, "DHActionRastarTracker")]
    [TestCase(DHRastarEvolutionChoice.Sprayer, DHRastarForm.Sprayer, "DHRastarSprayer", "DHActionRastarSporeShot", DHRastarEvolutionChoice.Power, "DHActionRastarArtillery")]
    [TestCase(DHRastarEvolutionChoice.Sprayer, DHRastarForm.Sprayer, "DHRastarSprayer", "DHActionRastarSporeShot", DHRastarEvolutionChoice.Resilience, "DHActionRastarPoisoner")]
    [TestCase(DHRastarEvolutionChoice.Sporebearer, DHRastarForm.Sporebearer, "DHRastarSporebearer", "DHActionRastarMend", DHRastarEvolutionChoice.Power, "DHActionRastarHealer")]
    [TestCase(DHRastarEvolutionChoice.Sporebearer, DHRastarForm.Sporebearer, "DHRastarSporebearer", "DHActionRastarMend", DHRastarEvolutionChoice.Resilience, "DHActionRastarGardener")]
    public async Task EvolutionRequiresStagesAndSpendsBiomass(
        DHRastarEvolutionChoice specialization, DHRastarForm form, string bodyProto, string ability,
        DHRastarEvolutionChoice upgrade, string subclassAbility)
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var rastar = Server.System<DHRastarSystem>();
        var minds = Server.System<MindSystem>();
        var actions = Server.System<SharedActionsSystem>();
        var ui = Server.System<UserInterfaceSystem>();
        EntityUid body = default;
        EntityUid processor = default;
        DHRastarMindComponent biomass = default!;

        await Server.WaitAssertion(() =>
        {
            var biomassEntity = SSpawnAtPosition("DHRastarMindPlayer", coords);
            biomass = SEntMan.GetComponent<DHRastarMindComponent>(biomassEntity);
            biomass.Points = 400;
            biomass.Regen = 0;
            biomass.Unlocks = DHRastarUnlockFlags.Mature | DHRastarUnlockFlags.Ram | DHRastarUnlockFlags.Hunter |
                              DHRastarUnlockFlags.Sprayer | DHRastarUnlockFlags.Sporebearer |
                              DHRastarUnlockFlags.Power | DHRastarUnlockFlags.Resilience;
            body = SSpawnAtPosition("MobHuman", coords);
            minds.MakeSentient(body);
            var mind = minds.CreateMind(ServerSession!.UserId, "Rastar test");
            minds.TransferTo(mind, body);
            rastar.MakeStricken(body);
            Assert.That(actions.GetActions(body).Count(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarEvolutionMenu"),
                Is.EqualTo(1));
            Assert.That(actions.GetActions(body).Any(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarRush"),
                Is.True);
            ui.OpenUi(body, DHRastarEvolutionUiKey.Key, body);
        });
        await Pair.RunTicksSync(15);
        await AssertVisibleActions("DHActionRastarEvolutionMenu");
        if (form == DHRastarForm.Hunter && upgrade == DHRastarEvolutionChoice.Power)
        {
            var net = SEntMan.GetNetEntity(body);
            await Client.WaitAssertion(() =>
            {
                var clientBody = CEntMan.GetEntity(net);
                var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(clientBody);
                var bui = interfaces.ClientOpenInterfaces[DHRastarEvolutionUiKey.Key];
                var window = typeof(DHRastarEvolutionBoundUserInterface).GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bui)!;
                var preview = (BoxContainer) typeof(DHRastarEvolutionWindow).GetField("_preview", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                var sprite = (SpriteView) preview.Children.Single();
                Assert.That(sprite.Entity, Is.Not.Null);
                var visual = Client.System<SharedVisualBodySystem>();
                Assert.That(visual.TryGatherMarkingsData(sprite.Entity!.Value.Owner, null, out var profiles, out _, out _), Is.True);
                Assert.That(profiles, Is.Not.Empty);
                Assert.That(profiles!.Values.All(profile => profile.SkinColor == DHRastarEvolution.MatureSkin), Is.True);
                var inventory = Client.System<InventorySystem>();
                Assert.That(inventory.TryGetSlotEntity(sprite.Entity.Value.Owner, "head", out var bloom), Is.True);
                Assert.That(CEntMan.GetComponent<MetaDataComponent>(bloom!.Value).EntityPrototype?.ID, Is.EqualTo("DHRastarBloom"));
            });
        }
        await SendChoice(body, DHRastarEvolutionChoice.Mature);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Stricken));
            Assert.That(biomass.Points, Is.EqualTo(400));
            processor = SSpawnAtPosition("DHRastarProcessor", coords);
        });

        // T2/T3 metamorphosis demoted — Hunter choice must not transform the stricken.
        await SendChoice(body, DHRastarEvolutionChoice.Hunter);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Stricken));
            Assert.That(biomass.Points, Is.EqualTo(400));
            biomass.Points = 0;
        });

        await SendChoice(body, DHRastarEvolutionChoice.Mature);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Stricken));
            Assert.That(biomass.Points, Is.Zero);
            biomass.Points = 400;
        });

        await SendChoice(body, DHRastarEvolutionChoice.Mature);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Stage,
                Is.EqualTo(DHRastarEvolutionStage.Mature));
            Assert.That(actions.GetActions(body).Count(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarRush"),
                Is.EqualTo(1));
            Assert.That(biomass.Points, Is.EqualTo(340));
        });

        if (form == DHRastarForm.Hunter)
        {
            await Server.WaitPost(() =>
            {
                var rush = actions.GetActions(body).Single(action =>
                    SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarRush");
                actions.PerformAction(body, rush);
                Assert.That(SEntMan.HasComponent<DHCombatStanceComponent>(body), Is.False);
            });
            await Pair.RunTicksSync(40);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.HasComponent<DHCombatStanceComponent>(body), Is.True));
        }

        var tierThree = form is DHRastarForm.Sprayer or DHRastarForm.Sporebearer;
        // Grow Body path: spawn caste plant and transfer the player (processor metamorphosis demoted).
        await Server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(body, out var mindUid, out _), Is.True);
            var grown = SSpawnAtPosition(bodyProto, coords);
            if (tierThree)
                SEntMan.GetComponent<DHRastarEvolutionComponent>(grown).PreviousForm = DHRastarForm.Hunter;
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(grown);
            personal.Amount = 40f;
            personal.Regen = 0f;
            personal.CoverRegen = 0f;
            minds.TransferTo(mindUid, grown, ghostCheckOverride: true);
            SDeleteNow(body);
            body = grown;
            Assert.That(SEntMan.GetComponent<DHRastarEvolutionComponent>(body).Form, Is.EqualTo(form));
            Assert.That(actions.GetActions(body).Any(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == ability), Is.True);
            Assert.That(biomass.Points, Is.EqualTo(340));
            ui.OpenUi(body, DHRastarEvolutionUiKey.Key, body);
        });

        var newBody = SEntMan.GetNetEntity(body);
        await Client.WaitAssertion(() =>
        {
            var clientBody = CEntMan.GetEntity(newBody);
            Assert.That(CEntMan.GetComponent<DHRastarPersonalBiomassComponent>(clientBody).Amount,
                Is.InRange(40f, 44f));
        });

        if (form is DHRastarForm.Ram or DHRastarForm.Sprayer or DHRastarForm.Sporebearer)
        {
            EntityUid target = default;
            var damage = Server.System<DamageableSystem>();
            var before = 0f;
            await Server.WaitPost(() =>
            {
                var action = actions.GetActions(body).Single(candidate =>
                    SEntMan.GetComponent<MetaDataComponent>(candidate.Owner).EntityPrototype?.ID == ability);
                if (form == DHRastarForm.Ram)
                {
                    target = SSpawnAtPosition("MobHuman", coords.Offset(new Vector2(1f, 0f)));
                    actions.PerformAction(body, action, new DHRastarSlamActionEvent { Target = target });
                    Assert.That(damage.GetTotalDamage(target).Float(), Is.Zero);
                }
                else if (form == DHRastarForm.Sprayer)
                {
                    actions.PerformAction(body, action, new DHRastarSporeShotActionEvent { Target = coords });
                    Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta =>
                        meta.EntityPrototype?.ID == "DHRastarSporeCloud"), Is.False);
                }
                else
                {
                    damage.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 30 } });
                    before = damage.GetTotalDamage(body).Float();
                    actions.PerformAction(body, action);
                    Assert.That(damage.GetTotalDamage(body).Float(), Is.EqualTo(before));
                }
            });
            await Pair.RunTicksSync(40);
            await Server.WaitAssertion(() =>
            {
                if (form == DHRastarForm.Ram)
                    Assert.That(damage.GetTotalDamage(target).Float(), Is.GreaterThan(0));
                else if (form == DHRastarForm.Sprayer)
                    Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta =>
                        meta.EntityPrototype?.ID == "DHRastarSporeCloud"), Is.True);
                else
                    Assert.That(damage.GetTotalDamage(body).Float(), Is.LessThan(before));
            });
        }

        await Pair.RunTicksSync(15);
        await AssertVisibleActions("DHActionRastarEvolutionMenu", ability);
        var thresholds = Server.System<MobThresholdSystem>();
        var previousThreshold = 0f;
        if (upgrade == DHRastarEvolutionChoice.Resilience)
            await Server.WaitPost(() => previousThreshold = thresholds.GetThresholdForState(body, MobState.Dead).Float());
        await SendChoice(body, upgrade);
        await SendChoice(body, upgrade == DHRastarEvolutionChoice.Power
            ? DHRastarEvolutionChoice.Resilience
            : DHRastarEvolutionChoice.Power);
        await Server.WaitAssertion(() =>
        {
            var evolution = SEntMan.GetComponent<DHRastarEvolutionComponent>(body);
            Assert.That(evolution.Stage, Is.EqualTo(tierThree
                ? DHRastarEvolutionStage.TierThreeUpgraded : DHRastarEvolutionStage.Upgraded));
            Assert.That(evolution.Upgrade, Is.EqualTo(upgrade == DHRastarEvolutionChoice.Power
                ? DHRastarUpgrade.Power
                : DHRastarUpgrade.Resilience));
            Assert.That(ui.TryGetUiState<DHRastarEvolutionState>(body, DHRastarEvolutionUiKey.Key, out var state), Is.True);
            Assert.That(state!.Form, Is.EqualTo(form));
            Assert.That(state.Upgrade, Is.EqualTo(evolution.Upgrade));
            Assert.That(state.NearProcessor, Is.True);
            if (form == DHRastarForm.Hunter && upgrade == DHRastarEvolutionChoice.Power)
                Assert.That(SEntMan.GetComponent<DHRastarInfectiveMeleeComponent>(body).Chance, Is.EqualTo(0.5f));
            if (upgrade == DHRastarEvolutionChoice.Resilience)
                Assert.That(thresholds.GetThresholdForState(body, MobState.Dead).Float(),
                    Is.EqualTo(previousThreshold * 1.25f));
            Assert.That(biomass.Points, Is.EqualTo(240));
            Assert.That(actions.GetActions(body).Count(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == subclassAbility),
                Is.EqualTo(1));
            var actionIds = actions.GetActions(body)
                .Select(action => SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID)
                .ToArray();
            // Sprayer Resilience drops Rush / Spore pulse; other branches keep pulse.
            if (!(form == DHRastarForm.Sprayer && upgrade == DHRastarEvolutionChoice.Resilience))
                Assert.That(actionIds, Does.Contain("DHActionRastarSporePulse"));
            if (form == DHRastarForm.Ram && upgrade == DHRastarEvolutionChoice.Power)
                Assert.That(actionIds, Does.Contain("DHActionRastarBreach"));
            if (form == DHRastarForm.Hunter && upgrade == DHRastarEvolutionChoice.Resilience)
                Assert.That(actionIds, Does.Contain("DHActionRastarHunterMark"));
            if (form is DHRastarForm.Sprayer or DHRastarForm.Sporebearer)
                Assert.That(actionIds, Does.Contain("DHActionRastarSidestep"));
            SDeleteNow(processor);
        });

        EntityUid enemy = default;
        EntityUid? node = null;
        await Server.WaitPost(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(Pair.TestMap!.Grid);
            Server.System<GravitySystem>().EnableGravity(Pair.TestMap.Grid, gravity);
            var position = SEntMan.GetComponent<TransformComponent>(body).Coordinates;
            var map = Server.System<SharedMapSystem>();
            map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, position.Offset(new Vector2(1f, 0f)), Pair.TestMap.Tile.Tile);
            map.SetTile(Pair.TestMap.Grid, Pair.TestMap.Grid.Comp, position.Offset(new Vector2(0f, 1f)), Pair.TestMap.Tile.Tile);
            enemy = SSpawnAtPosition("MobHuman", position.Offset(new Vector2(1f, 0f)));
            if (subclassAbility == "DHActionRastarGardener")
                node = SSpawnAtPosition("DHRastarNode", position.Offset(new Vector2(0f, 1f)));
            if (subclassAbility == "DHActionRastarTracker")
                SSpawnAtPosition("DHRastarCover", position);
        });
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var personal = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(body);
            personal.Amount = 0f;
            personal.Regen = 0f;
            personal.CoverRegen = 0f;
            var action = actions.GetActions(body).Single(candidate =>
                SEntMan.GetComponent<MetaDataComponent>(candidate.Owner).EntityPrototype?.ID == subclassAbility);
            var damage = Server.System<DamageableSystem>();
            if (subclassAbility == "DHActionRastarHealer")
                damage.TryChangeDamage(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 30 } });
            var before = damage.GetTotalDamage(body).Float();
            var clouds = SEntMan.EntityQuery<MetaDataComponent>().Count(meta =>
                meta.EntityPrototype?.ID == "DHRastarSporeCloud");
            if (subclassAbility is "DHActionRastarBrute" or "DHActionRastarVineLash")
            {
                Assert.That(SEntMan.HasComponent<StandingStateComponent>(enemy), Is.True, "target must be able to fall");
                Assert.That(SEntMan.HasComponent<CrawlerComponent>(enemy) ||
                    SEntMan.HasComponent<StatusEffectsComponent>(enemy), Is.True, "target must support stun");
                Assert.That(Server.System<SharedInteractionSystem>().InRangeUnobstructed(body, enemy, 2f),
                    Is.True, "target must be reachable");
                var nearby = new HashSet<Entity<MobStateComponent>>();
                Server.System<EntityLookupSystem>().GetEntitiesInRange(
                    SEntMan.GetComponent<TransformComponent>(body).Coordinates, 2f, nearby);
                Assert.That(nearby.Any(candidate => candidate.Owner == enemy), Is.True, "target must be in lookup");
                Assert.That(Server.System<MobStateSystem>().IsAlive(enemy), Is.True);
                Assert.That(SEntMan.HasComponent<DHRastarComponent>(enemy), Is.False);
                TimeSpan? duration = TimeSpan.FromSeconds(2);
                var autoStand = true;
                var drop = true;
                Assert.That(Server.System<SharedStunSystem>().CanKnockdown(enemy, ref duration, ref autoStand, ref drop), Is.True);
            }

            if (subclassAbility == "DHActionRastarArtillery")
                actions.PerformAction(body, action, new DHRastarSubclassShotActionEvent { Target = coords });
            else if (subclassAbility == "DHActionRastarVineLash")
                actions.PerformAction(body, action, new DHRastarImpaleActionEvent { Target = enemy });
            else
                actions.PerformAction(body, action);
            Assert.That(personal.Amount, Is.Zero);

            personal.Amount = 100f;
            float expectedSpend = subclassAbility is "DHActionRastarVineLash" or "DHActionRastarTracker" ? 30f : 35f;
            if (subclassAbility == "DHActionRastarTracker")
                expectedSpend = 25f;
            if (subclassAbility == "DHActionRastarArtillery")
                actions.PerformAction(body, action, new DHRastarSubclassShotActionEvent { Target = coords });
            else if (subclassAbility == "DHActionRastarVineLash")
                actions.PerformAction(body, action, new DHRastarImpaleActionEvent { Target = enemy });
            else
                actions.PerformAction(body, action);
            Assert.That(personal.Amount, Is.EqualTo(100f - expectedSpend));
            switch (subclassAbility)
            {
                case "DHActionRastarGuardian":
                    var guard = SEntMan.GetComponent<DHRastarGuardComponent>(body);
                    var strike = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
                    var damageBefore = damage.GetTotalDamage(body).Float();
                    damage.TryChangeDamage(body, strike);
                    var guardedDamage = damage.GetTotalDamage(body).Float() - damageBefore;
                    guard.Until = TimeSpan.Zero;
                    damage.TryChangeDamage(body, strike);
                    var normalDamage = damage.GetTotalDamage(body).Float() - damageBefore - guardedDamage;
                    Assert.That(normalDamage, Is.GreaterThan(0f));
                    Assert.That(guardedDamage / normalDamage, Is.EqualTo(0.5f).Within(0.02f));
                    break;
                case "DHActionRastarTracker":
                    Assert.That(SEntMan.HasComponent<DHRastarFadeComponent>(body), Is.True);
                    break;
                case "DHActionRastarBrute":
                    Assert.That(SEntMan.HasComponent<KnockedDownComponent>(enemy), Is.True);
                    break;
                case "DHActionRastarVineLash":
                    Assert.That(damage.GetTotalDamage(enemy).Float(), Is.GreaterThan(0f));
                    break;
                case "DHActionRastarArtillery":
                    Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Count(meta =>
                        meta.EntityPrototype?.ID == "DHRastarSporeCloud"), Is.EqualTo(clouds + 1));
                    break;
                case "DHActionRastarPoisoner":
                    Assert.That(damage.GetTotalDamage(enemy).Float(), Is.GreaterThan(0f));
                    break;
                case "DHActionRastarHealer":
                    Assert.That(damage.GetTotalDamage(body).Float(), Is.LessThan(before));
                    break;
                case "DHActionRastarGardener":
                    Assert.That(SEntMan.GetComponent<DHRastarSourceComponent>(node!.Value).BoostUntil,
                        Is.GreaterThan(TimeSpan.Zero));
                    break;
            }
        });
        if (subclassAbility == "DHActionRastarTracker")
        {
            await Server.WaitPost(() =>
            {
                var rush = actions.GetActions(body).Single(candidate =>
                    SEntMan.GetComponent<MetaDataComponent>(candidate.Owner).EntityPrototype?.ID == "DHActionRastarRush");
                actions.PerformAction(body, rush);
            });
            await Pair.RunTicksSync(40);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponent<DHCombatStanceComponent>(body).SpeedMultiplier, Is.EqualTo(1.5f)));
        }
        await Pair.RunTicksSync(100);
        await Server.WaitPost(() =>
        {
            if (SEntMan.HasComponent<KnockedDownComponent>(enemy))
                SEntMan.RemoveComponent<KnockedDownComponent>(enemy);
        });
    }

    [Test]
    public async Task PersonalBiomassRegeneratesAndInterruptedRushDoesNotSpend()
    {
        await Pair.CreateTestMap();
        var coords = Pair.TestMap!.GridCoords;
        var actions = Server.System<SharedActionsSystem>();
        var rastar = Server.System<DHRastarSystem>();
        EntityUid body = default;
        DHRastarPersonalBiomassComponent biomass = default!;

        await Server.WaitPost(() =>
        {
            body = SSpawnAtPosition("DHRastarHunter", coords);
            SEntMan.RemoveComponent<HTNComponent>(body);
            biomass = SEntMan.GetComponent<DHRastarPersonalBiomassComponent>(body);
            biomass.Amount = 0f;
        });
        await Pair.RunTicksSync(61);
        await Server.WaitAssertion(() =>
        {
            Assert.That(rastar.OnCover(body), Is.False);
            Assert.That(biomass.Amount, Is.InRange(2f, 6f));
            biomass.Amount = 0f;
            SSpawnAtPosition("DHRastarCover", coords);
            Assert.That(rastar.OnCover(body), Is.True);
        });
        await Pair.RunTicksSync(61);
        await Server.WaitAssertion(() =>
        {
            Assert.That(biomass.Amount, Is.InRange(4f, 12f));
            biomass.Amount = 99f;
        });
        await Pair.RunTicksSync(61);
        await Server.WaitAssertion(() =>
        {
            Assert.That(biomass.Amount, Is.EqualTo(biomass.Maximum));
            biomass.Amount = 0f;
            biomass.Regen = 0f;
            biomass.CoverRegen = 0f;
            var rush = actions.GetActions(body).Single(action =>
                SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "DHActionRastarRush");
            actions.PerformAction(body, rush);
            Assert.That(biomass.Amount, Is.Zero);
            biomass.Amount = 50f;
            actions.PerformAction(body, rush);
            Server.System<SharedTransformSystem>().SetCoordinates(body, coords.Offset(new Vector2(1f, 0f)));
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            Assert.That(biomass.Amount, Is.EqualTo(50f));
            Assert.That(SEntMan.HasComponent<DHCombatStanceComponent>(body), Is.False);
        });
    }

    private async Task SendChoice(EntityUid body, DHRastarEvolutionChoice choice)
    {
        var net = SEntMan.GetNetEntity(body);
        await Client.WaitAssertion(() =>
        {
            var clientBody = CEntMan.GetEntity(net);
            var interfaces = CEntMan.GetComponent<UserInterfaceComponent>(clientBody);
            Assert.That(interfaces.ClientOpenInterfaces.TryGetValue(DHRastarEvolutionUiKey.Key, out var bui), Is.True);
            Assert.That(bui, Is.TypeOf<DHRastarEvolutionBoundUserInterface>());
            bui!.SendMessage(new DHRastarEvolutionSelectMessage(choice));
        });
        await Pair.RunTicksSync(110);
    }

    private async Task AssertVisibleActions(params string[] expected)
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        await Client.WaitAssertion(() =>
        {
            var bar = ui.GetActiveUIWidgetOrNull<ActionsBar>();
            Assert.That(bar, Is.Not.Null);
            var displayed = bar!.ActionsContainer.GetButtons()
                .Where(button => button.Action != null)
                .Select(button => CEntMan.GetComponent<MetaDataComponent>(button.Action!.Value.Owner)
                    .EntityPrototype?.ID)
                .ToArray();
            Assert.That(displayed, Is.SupersetOf(expected));
        });
    }
}
