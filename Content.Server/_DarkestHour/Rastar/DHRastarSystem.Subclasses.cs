using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared._DarkestHour.Movement;
using Content.Shared._DarkestHour.Roles;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Rastar;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarGuardComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;

    /// <summary>Множитель входящего урона (0.5 = −50%).</summary>
    [DataField]
    public float IncomingMultiplier = 0.6f;

    /// <summary>Rooted Hide: замедление на время защиты.</summary>
    [DataField]
    public float SpeedMultiplier = 1f;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarBreachComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Извилистый рост / Twining Growth: скорость, soft evade, лёгкий проход сквозь мобов.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarSidestepComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;

    [DataField]
    public float CrowdRange = 2.5f;

    /// <summary>Снятые MidImpassable маски фикстур для phasing; восстанавливаются по окончании.</summary>
    [ViewVariables]
    public Dictionary<string, int> DisabledMasks = new();
}

/// <summary>Camouflage bloom (Hunter Resilience): Hide + Pursuit на покрове.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarFadeComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;
}

public sealed partial class DHRastarSystem
{
    private readonly HashSet<Entity<MobStateComponent>> _subclassTargets = new();
    private readonly HashSet<Entity<DHRastarSourceComponent>> _subclassSources = new();
    private static readonly EntProtoId ParalyzingSpitAction = "DHActionRastarSpitParalyzing";
    private static readonly EntProtoId CausticSpitAction = "DHActionRastarSpitCaustic";
    private static readonly EntProtoId HunterMarkAction = "DHActionRastarHunterMark";
    private static readonly EntProtoId BreachAction = "DHActionRastarBreach";
    private static readonly EntProtoId SidestepAction = "DHActionRastarSidestep";
    private static readonly EntProtoId VineLashAction = "DHActionRastarVineLash";
    private static readonly int MobPhaseGroup = (int) CollisionGroup.MidImpassable;

    /// <summary>Лёгкий phasing: снять MidImpassable с mask (проход сквозь мобов). Shared Sidestep/Pounce.</summary>
    private void ApplyMobPhasing(EntityUid uid, Dictionary<string, int> store)
    {
        RestoreMobPhasing(uid, store);
        if (!TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var (name, fixture) in fixtures.Fixtures)
        {
            if (!fixture.Hard || (fixture.CollisionMask & MobPhaseGroup) == 0)
                continue;
            store[name] = fixture.CollisionMask & MobPhaseGroup;
            _physics.SetCollisionMask(uid, name, fixture, fixture.CollisionMask & ~MobPhaseGroup, fixtures);
        }
    }

    private void RestoreMobPhasing(EntityUid uid, Dictionary<string, int> store)
    {
        if (store.Count == 0 || !TryComp<FixturesComponent>(uid, out var fixtures))
        {
            store.Clear();
            return;
        }

        foreach (var (name, mask) in store)
        {
            if (!fixtures.Fixtures.TryGetValue(name, out var fixture))
                continue;
            _physics.SetCollisionMask(uid, name, fixture, fixture.CollisionMask | mask, fixtures);
        }

        store.Clear();
    }

    private void InitializeSubclasses()
    {
        SubscribeLocalEvent<DHRastarGuardComponent, DamageModifyEvent>(OnGuardDamage);
        SubscribeLocalEvent<DHRastarGuardComponent, RefreshMovementSpeedModifiersEvent>(OnGuardSpeed);
        SubscribeLocalEvent<DHRastarPheromoneBuffComponent, DamageModifyEvent>(OnPheromoneDamage);
        SubscribeLocalEvent<MeleeWeaponComponent, MeleeHitEvent>(OnPheromoneMeleeHit);
        SubscribeLocalEvent<DHRastarPheromoneBuffComponent, RefreshMovementSpeedModifiersEvent>(OnPheromoneSpeed);
        SubscribeLocalEvent<DHRastarBreachComponent, StartCollideEvent>(OnBreachCollision);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSidestepActionEvent>(OnSidestep);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarImpaleActionEvent>(OnVineLash);
        SubscribeLocalEvent<DHRastarSidestepComponent, DamageModifyEvent>(OnSidestepDamage);
        SubscribeLocalEvent<DHRastarSidestepComponent, RefreshMovementSpeedModifiersEvent>(OnSidestepSpeed);
        SubscribeLocalEvent<DHRastarSidestepComponent, ComponentShutdown>(OnSidestepShutdown);
        SubscribeLocalEvent<DHRastarFadeComponent, RefreshMovementSpeedModifiersEvent>(OnFadeSpeed);
        SubscribeLocalEvent<DHRastarFadeComponent, ComponentShutdown>(OnFadeShutdown);
    }

    private void EnsureTierThreeCombatActions(Entity<DHRastarEvolutionComponent> ent)
    {
        if (ent.Comp.Form is not (DHRastarForm.Sprayer or DHRastarForm.Sporebearer))
            return;

        _actions.AddAction(ent, SidestepAction);
    }

    private void AddSubclassAction(Entity<DHRastarEvolutionComponent> ent)
    {
        EntProtoId? action = (ent.Comp.Form, ent.Comp.Upgrade) switch
        {
            (DHRastarForm.Ram, DHRastarUpgrade.Power) => "DHActionRastarBrute", // Root Spike
            (DHRastarForm.Ram, DHRastarUpgrade.Resilience) => "DHActionRastarGuardian", // Barkplate
            (DHRastarForm.Hunter, DHRastarUpgrade.Power) => null, // Vine Lash via dedicated action
            (DHRastarForm.Hunter, DHRastarUpgrade.Resilience) => "DHActionRastarTracker", // Camouflage bloom
            (DHRastarForm.Sprayer, DHRastarUpgrade.Power) => "DHActionRastarArtillery", // Spore Mortar
            (DHRastarForm.Sprayer, DHRastarUpgrade.Resilience) => "DHActionRastarPoisoner", // Choking Bloom
            (DHRastarForm.Sporebearer, DHRastarUpgrade.Power) => "DHActionRastarHealer", // Mycelial Graft
            (DHRastarForm.Sporebearer, DHRastarUpgrade.Resilience) => "DHActionRastarGardener", // Garden Pulse
            _ => null,
        };
        if (action is { } id)
            _actions.AddAction(ent, id);

        switch ((ent.Comp.Form, ent.Comp.Upgrade))
        {
            case (DHRastarForm.Ram, DHRastarUpgrade.Power):
                _actions.AddAction(ent, BreachAction);
                break;
            case (DHRastarForm.Hunter, DHRastarUpgrade.Power):
                _actions.AddAction(ent, VineLashAction);
                _actions.AddAction(ent, ParalyzingSpitAction);
                break;
            case (DHRastarForm.Hunter, DHRastarUpgrade.Resilience):
                _actions.AddAction(ent, CausticSpitAction);
                _actions.AddAction(ent, HunterMarkAction);
                break;
            case (DHRastarForm.Sprayer, DHRastarUpgrade.Power):
                ReplaceSpitAction(ent.Owner, "DHActionRastarSpitInfective", "DHActionRastarSpitCaustic"); // Acid Vine
                break;
            case (DHRastarForm.Sprayer, DHRastarUpgrade.Resilience):
                ReplaceSpitAction(ent.Owner, "DHActionRastarSpitInfective", "DHActionRastarSpitParalyzing");
                // Resilience Sprayer drops shared Rush / Spore pulse.
                RemoveActionsByProto(ent.Owner, RushAction, SporePulseAction);
                break;
        }
    }

    private void RemoveActionsByProto(EntityUid user, params EntProtoId[] protos)
    {
        var ids = protos.Select(p => p.Id).ToHashSet();
        foreach (var action in _actions.GetActions(user).ToArray())
        {
            if (MetaData(action.Owner).EntityPrototype?.ID is { } id && ids.Contains(id))
                _actions.RemoveAction(user, action.Owner);
        }
    }

    private void OnBreach(Entity<DHRastarEvolutionComponent> ent, ref DHRastarBreachActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Form != DHRastarForm.Ram || ent.Comp.Stage != DHRastarEvolutionStage.Upgraded ||
            ent.Comp.Upgrade != DHRastarUpgrade.Power || HasComp<DHRastarComponent>(args.Target) ||
            !_mobState.IsAlive(args.Target) ||
            !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 5f, popup: true) ||
            !HasPersonalBiomass(ent, 30f))
            return;

        var direction = _transform.GetWorldPosition(args.Target) - _transform.GetWorldPosition(ent);
        if (direction.LengthSquared() < 1f ||
            !_throwing.TryThrow(ent.Owner, direction, 8f, recoil: false, playSound: false, doSpin: false))
            return;

        EnsureComp<DHRastarBreachComponent>(ent).Until = _timing.CurTime + TimeSpan.FromSeconds(1);
        SpendPersonalBiomass(ent, 30f);
        args.Handled = true;
    }

    private void OnBreachCollision(Entity<DHRastarBreachComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OtherFixture.Hard || _timing.CurTime >= ent.Comp.Until)
            return;

        RemCompDeferred<DHRastarBreachComponent>(ent);
        var target = args.OtherEntity;
        if (HasComp<DHRastarComponent>(target) || !_mobState.IsAlive(target))
            return;

        _damageable.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, origin: ent.Owner);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(1));
        var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(ent);
        if (direction.LengthSquared() > 0.0001f)
            _throwing.TryThrow(target, Vector2.Normalize(direction) * 2f, 5f, ent.Owner,
                recoil: false, playSound: false, doSpin: false);
    }

    private void ExpireBreaches(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DHRastarBreachComponent>();
        while (query.MoveNext(out var uid, out var charge))
        {
            if (charge.Until <= now)
                RemCompDeferred<DHRastarBreachComponent>(uid);
        }
    }

    private void OnSporePulse(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSporePulseActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent))
            return;

        _subclassTargets.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 3f, _subclassTargets);
        var targets = _subclassTargets.Where(target => target.Owner != ent.Owner &&
            !HasComp<DHRastarComponent>(target) && _mobState.IsAlive(target) &&
            _interaction.InRangeUnobstructed(ent.Owner, target.Owner, 3f)).ToArray();
        if (targets.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-no-target"), ent, ent);
            return;
        }

        if (!SpendPersonalBiomass(ent, 15f))
            return;

        var slow = EntityManager.System<DHTimedSlowSystem>();
        foreach (var target in targets)
            slow.Slow(target.Owner, 0.75f, TimeSpan.FromSeconds(3));
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-spore-pulse-used"), ent, PopupType.Medium);
    }

    private void OnHunterMark(Entity<DHRastarEvolutionComponent> ent, ref DHRastarHunterMarkActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Form != DHRastarForm.Hunter || ent.Comp.Stage != DHRastarEvolutionStage.Upgraded ||
            ent.Comp.Upgrade != DHRastarUpgrade.Resilience ||
            HasComp<DHRastarComponent>(args.Target) || !_mobState.IsAlive(args.Target) ||
            !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 8f, popup: true) ||
            !SpendPersonalBiomass(ent, 10f))
            return;

        Spawn("DHRastarHuntMark", new EntityCoordinates(args.Target, Vector2.Zero));
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-hunter-mark-used"), ent, PopupType.Medium);
    }

    private void ReplaceSpitAction(EntityUid user, EntProtoId oldAction, EntProtoId newAction)
    {
        foreach (var action in _actions.GetActions(user).ToArray())
        {
            if (MetaData(action.Owner).EntityPrototype?.ID == oldAction.Id)
                _actions.RemoveAction(user, action.Owner);
        }

        _actions.AddAction(user, newAction);
    }

    private void OnGuardDamage(Entity<DHRastarGuardComponent> ent, ref DamageModifyEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
            return;

        args.Damage = args.Damage.Clone();
        foreach (var type in args.Damage.DamageDict.Keys.ToArray())
        {
            if (args.Damage.DamageDict[type] > 0)
                args.Damage.DamageDict[type] *= ent.Comp.IncomingMultiplier;
        }
    }

    private void OnGuardSpeed(Entity<DHRastarGuardComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_timing.CurTime < ent.Comp.Until && ent.Comp.SpeedMultiplier < 1f)
            args.ModifySpeed(ent.Comp.SpeedMultiplier, ent.Comp.SpeedMultiplier);
    }

    private void OnSidestep(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSidestepActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Form is not (DHRastarForm.Sprayer or DHRastarForm.Sporebearer) ||
            !SpendPersonalBiomass(ent, args.Cost > 0 ? args.Cost : 28f))
            return;

        args.Handled = true;
        var buff = EnsureComp<DHRastarSidestepComponent>(ent);
        buff.Until = _timing.CurTime + TimeSpan.FromSeconds(args.Duration > 0 ? args.Duration : 7f);
        buff.CrowdRange = args.CrowdRange > 0 ? args.CrowdRange : 2.5f;
        ApplyMobPhasing(ent.Owner, buff.DisabledMasks);
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
        _popup.PopupEntity(Loc.GetString("dh-rastar-sidestep"), ent, PopupType.MediumCaution);
    }

    private void OnSidestepShutdown(Entity<DHRastarSidestepComponent> ent, ref ComponentShutdown args)
    {
        RestoreMobPhasing(ent.Owner, ent.Comp.DisabledMasks);
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnSidestepDamage(Entity<DHRastarSidestepComponent> ent, ref DamageModifyEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
            return;

        args.Damage = args.Damage.Clone();
        foreach (var type in args.Damage.DamageDict.Keys.ToArray())
        {
            if (args.Damage.DamageDict[type] > 0)
                args.Damage.DamageDict[type] *= 0.75f;
        }
    }

    private void OnSidestepSpeed(Entity<DHRastarSidestepComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
            return;

        var baseSpeed = 1.35f;
        var crowdSpeed = 1.75f;
        if (TryComp<DHRastarEvolutionComponent>(ent, out var evo) &&
            evo.Form == DHRastarForm.Sporebearer && OnCover(ent))
        {
            baseSpeed = 1.5f;
            crowdSpeed = 2.0f;
        }

        var crowd = false;
        _subclassTargets.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.CrowdRange, _subclassTargets);
        foreach (var mob in _subclassTargets)
        {
            if (mob.Owner == ent.Owner || HasComp<DHRastarComponent>(mob) || !_mobState.IsAlive(mob) ||
                _standing.IsDown(mob.Owner))
                continue;
            crowd = true;
            break;
        }

        var mult = crowd ? crowdSpeed : baseSpeed;
        args.ModifySpeed(mult, mult);
    }

    private void OnVineLash(Entity<DHRastarEvolutionComponent> ent, ref DHRastarImpaleActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Form != DHRastarForm.Hunter ||
            ent.Comp.Stage is not (DHRastarEvolutionStage.Upgraded or DHRastarEvolutionStage.TierThreeUpgraded) ||
            ent.Comp.Upgrade != DHRastarUpgrade.Power ||
            HasComp<DHRastarComponent>(args.Target) || !_mobState.IsAlive(args.Target) ||
            !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 2f, popup: true) ||
            !SpendPersonalBiomass(ent, 30f))
            return;

        args.Handled = true;
        var damage = new DamageSpecifier { DamageDict = { ["Slash"] = 20, ["Piercing"] = 15 } };
        _damageable.TryChangeDamage(args.Target, damage, origin: ent.Owner);
        _stun.TryKnockdown(args.Target, TimeSpan.FromSeconds(1.5));
        _popup.PopupEntity(Loc.GetString("dh-rastar-vine-lash"), ent, PopupType.MediumCaution);
    }

    private void OnFadeSpeed(Entity<DHRastarFadeComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_timing.CurTime >= ent.Comp.Until)
            return;

        if (!OnCover(ent))
        {
            RemCompDeferred<DHRastarFadeComponent>(ent);
            return;
        }

        args.ModifySpeed(1.45f, 1.45f);
    }

    private void OnFadeShutdown(Entity<DHRastarFadeComponent> ent, ref ComponentShutdown args)
    {
        // Keep stealth if base Hunter Hide is still active.
        if (!HasComp<DHRastarHideComponent>(ent) && TryComp<StealthComponent>(ent, out var stealth))
            _stealth.SetEnabled(ent.Owner, false, stealth);
        else if (HasComp<DHRastarHideComponent>(ent) && TryComp<StealthComponent>(ent, out var hideStealth))
            _stealth.SetVisibility(ent.Owner, -0.35f, hideStealth);
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnPheromoneDamage(Entity<DHRastarPheromoneBuffComponent> ent, ref DamageModifyEvent args)
    {
        if (ent.Comp.Mode != DHRastarPheromoneMode.Ward || _timing.CurTime >= ent.Comp.Until)
            return;

        args.Damage = args.Damage.Clone();
        foreach (var type in args.Damage.DamageDict.Keys.ToArray())
        {
            if (args.Damage.DamageDict[type] > 0)
                args.Damage.DamageDict[type] *= 0.85f;
        }
    }

    private void OnPheromoneMeleeHit(Entity<MeleeWeaponComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        // Attacking breaks Hunter Hide (Pathogen-style).
        if (HasComp<DHRastarHideComponent>(args.User))
            EndHide(args.User);

        if (!TryComp<DHRastarPheromoneBuffComponent>(args.User, out var buff) ||
            buff.Mode != DHRastarPheromoneMode.Frenzy || _timing.CurTime >= buff.Until)
            return;

        args.BonusDamage.DamageDict["Slash"] =
            args.BonusDamage.DamageDict.GetValueOrDefault("Slash") + 2;
    }

    private void OnPheromoneSpeed(Entity<DHRastarPheromoneBuffComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Mode == DHRastarPheromoneMode.Frenzy && _timing.CurTime < ent.Comp.Until)
            args.ModifySpeed(1.1f, 1.1f);
    }

    private void ExpirePheromones(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DHRastarPheromoneBuffComponent>();
        while (query.MoveNext(out var uid, out var buff))
        {
            if (now < buff.Until)
                continue;

            RemCompDeferred<DHRastarPheromoneBuffComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
        }

        var guards = EntityQueryEnumerator<DHRastarGuardComponent>();
        while (guards.MoveNext(out var uid, out var guard))
        {
            if (now < guard.Until)
                continue;
            RemCompDeferred<DHRastarGuardComponent>(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
        }

        var steps = EntityQueryEnumerator<DHRastarSidestepComponent>();
        while (steps.MoveNext(out var uid, out var step))
        {
            if (now < step.Until)
            {
                // Crowd speed can change as enemies move — refresh periodically.
                _speed.RefreshMovementSpeedModifiers(uid);
                continue;
            }

            RemCompDeferred<DHRastarSidestepComponent>(uid);
        }

        var fades = EntityQueryEnumerator<DHRastarFadeComponent>();
        while (fades.MoveNext(out var uid, out var fade))
        {
            if (now < fade.Until && OnCover(uid))
            {
                _speed.RefreshMovementSpeedModifiers(uid);
                continue;
            }

            RemCompDeferred<DHRastarFadeComponent>(uid);
        }
    }

    private void OnSubclassAction(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSubclassActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Stage is not (DHRastarEvolutionStage.Upgraded or DHRastarEvolutionStage.TierThreeUpgraded))
            return;

        const float cost = 35f;
        var variant = (ent.Comp.Form, ent.Comp.Upgrade);
        if (variant is (DHRastarForm.Ram, DHRastarUpgrade.Resilience))
        {
            // Barkplate
            if (!SpendPersonalBiomass(ent, cost))
                return;
            var bark = EnsureComp<DHRastarGuardComponent>(ent);
            bark.Until = _timing.CurTime + TimeSpan.FromSeconds(5);
            bark.IncomingMultiplier = 0.5f;
            bark.SpeedMultiplier = 0.55f;
            _speed.RefreshMovementSpeedModifiers(ent.Owner);
        }
        else if (variant is (DHRastarForm.Hunter, DHRastarUpgrade.Resilience))
        {
            // Camouflage bloom — Hide + Pursuit on cover
            if (!OnCover(ent))
            {
                _popup.PopupEntity(Loc.GetString("dh-rastar-camouflage-need-cover"), ent, ent);
                return;
            }
            if (!SpendPersonalBiomass(ent, 25f))
                return;
            EnsureComp<DHRastarFadeComponent>(ent).Until = _timing.CurTime + TimeSpan.FromSeconds(6);
            var stealth = EnsureComp<StealthComponent>(ent);
            _stealth.SetEnabled(ent.Owner, true, stealth);
            _stealth.SetVisibility(ent.Owner, -0.4f, stealth);
            _speed.RefreshMovementSpeedModifiers(ent.Owner);
        }
        else if (variant is (DHRastarForm.Ram, DHRastarUpgrade.Power))
        {
            // Root Spike — knockdown + structural to nearby airtight
            _subclassTargets.Clear();
            _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 2f, _subclassTargets);
            var targets = _subclassTargets.Where(target => target.Owner != ent.Owner &&
                !HasComp<DHRastarComponent>(target) && _mobState.IsAlive(target) &&
                _interaction.InRangeUnobstructed(ent.Owner, target.Owner, 2f) &&
                CanSubclassKnockdown(target.Owner, 3)).ToArray();
            if (targets.Length == 0)
            {
                _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-no-target"), ent, ent);
                return;
            }
            if (!SpendPersonalBiomass(ent, cost))
                return;
            foreach (var target in targets)
                _stun.TryKnockdown(target.Owner, TimeSpan.FromSeconds(3));

            var structural = new DamageSpecifier { DamageDict = { ["Structural"] = 40 } };
            foreach (var nearby in _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 2f))
            {
                if (nearby == ent.Owner || !TryComp<AirtightComponent>(nearby, out var airtight) || !airtight.AirBlocked)
                    continue;
                if (HasComp<DamageableComponent>(nearby))
                    _damageable.TryChangeDamage(nearby, structural, origin: ent.Owner);
            }
        }
        else if (variant is (DHRastarForm.Sprayer, DHRastarUpgrade.Resilience))
        {
            // Choking Bloom
            _subclassTargets.Clear();
            _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 2f, _subclassTargets);
            var targets = _subclassTargets.Where(target => target.Owner != ent.Owner &&
                !HasComp<DHRastarComponent>(target) && _mobState.IsAlive(target) &&
                _interaction.InRangeUnobstructed(ent.Owner, target.Owner, 2f)).ToArray();
            if (targets.Length == 0)
            {
                _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-no-target"), ent, ent);
                return;
            }
            if (!SpendPersonalBiomass(ent, cost))
                return;
            foreach (var target in targets)
            {
                var damage = new DamageSpecifier { DamageDict = { ["Caustic"] = 10 * (1f - SporeProtection(target)) } };
                _damageable.TryChangeDamage(target.Owner, damage, origin: ent.Owner);
                Expose(target);
                SporeCloud(Transform(target).Coordinates, 1.25f, moles: 6f);
            }
        }
        else if (variant is (DHRastarForm.Sporebearer, DHRastarUpgrade.Power))
        {
            // Mycelial Graft — heal + brief ally DR
            if (!SpendPersonalBiomass(ent, cost))
                return;
            var heal = new DamageSpecifier
            {
                DamageDict = { ["Blunt"] = -12, ["Slash"] = -12, ["Piercing"] = -12, ["Heat"] = -12, ["Caustic"] = -12 },
            };
            _mendTargets.Clear();
            _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 3f, _mendTargets);
            foreach (var target in _mendTargets)
            {
                if (!HasComp<MobStateComponent>(target) || _mobState.IsDead(target) ||
                    !_interaction.InRangeUnobstructed(ent.Owner, target.Owner, 3f))
                    continue;
                _damageable.TryChangeDamage(target.Owner, heal, ignoreResistances: true);
                var graft = EnsureComp<DHRastarGuardComponent>(target.Owner);
                graft.Until = _timing.CurTime + TimeSpan.FromSeconds(3);
                graft.IncomingMultiplier = 0.7f;
                graft.SpeedMultiplier = 1f;
            }
        }
        else if (variant is (DHRastarForm.Sporebearer, DHRastarUpgrade.Resilience))
        {
            // Garden Pulse
            _subclassSources.Clear();
            _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 3f, _subclassSources);
            var position = _transform.GetWorldPosition(ent);
            var source = _subclassSources
                .Where(candidate => Transform(candidate).Anchored &&
                    candidate.Comp.BoostUntil <= _timing.CurTime &&
                    _interaction.InRangeUnobstructed(ent.Owner, candidate.Owner, 3f))
                .OrderBy(candidate => Vector2.DistanceSquared(position, _transform.GetWorldPosition(candidate)))
                .FirstOrDefault();
            if (source == default)
            {
                _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-no-source"), ent, ent);
                return;
            }
            if (!SpendPersonalBiomass(ent, cost))
                return;
            source.Comp.BoostUntil = _timing.CurTime + TimeSpan.FromSeconds(20);
        }
        else
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-used"), ent, PopupType.Medium);
    }

    private bool CanSubclassKnockdown(EntityUid target, int seconds)
    {
        TimeSpan? duration = TimeSpan.FromSeconds(seconds);
        var autoStand = true;
        var drop = true;
        return _stun.CanKnockdown(target, ref duration, ref autoStand, ref drop);
    }

    private void OnSubclassShot(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSubclassShotActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            ent.Comp.Stage is not (DHRastarEvolutionStage.Upgraded or DHRastarEvolutionStage.TierThreeUpgraded) ||
            ent.Comp.Form != DHRastarForm.Sprayer || ent.Comp.Upgrade != DHRastarUpgrade.Power ||
            !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 8f, popup: true) ||
            !SpendPersonalBiomass(ent, 35f))
            return;

        args.Handled = true;
        SporeCloud(args.Target, 3f, moles: 22f); // Artillery: larger gas dump
        _popup.PopupEntity(Loc.GetString("dh-rastar-subclass-used"), ent, PopupType.Medium);
    }
}
