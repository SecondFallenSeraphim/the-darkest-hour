using System.Linq;
using System.Numerics;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared._DarkestHour.Roles;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Content.Shared.Weapons.Melee;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Rastar;

[RegisterComponent]
public sealed partial class DHRastarHumanAppearanceComponent : Component
{
    public string Name = string.Empty;
    public Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>? Profiles;
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>? Markings;
}

public sealed partial class DHRastarSystem
{
    private static readonly EntProtoId EvolutionMenuAction = "DHActionRastarEvolutionMenu";
    private static readonly EntProtoId RushAction = "DHActionRastarRush";
    private static readonly EntProtoId SlamAction = "DHActionRastarSlam";
    private static readonly EntProtoId SporeShotAction = "DHActionRastarSporeShot";
    private static readonly EntProtoId InfectiveSpitAction = "DHActionRastarSpitInfective";
    private static readonly EntProtoId SporePulseAction = "DHActionRastarSporePulse";
    private static readonly EntProtoId DegradeAction = "DHActionRastarDegrade";
    private static readonly TimeSpan EvolutionDuration = TimeSpan.FromSeconds(3);
    [Dependency] private MetaDataSystem _meta = default!;

    private void InitializeEvolution()
    {
        SubscribeLocalEvent<DHRastarEvolutionComponent, ComponentStartup>(OnEvolutionStartup);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarEvolutionMenuActionEvent>(OnEvolutionMenu);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarDegradeActionEvent>(OnDegrade);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarRushActionEvent>(OnRush);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSporePulseActionEvent>(OnSporePulse);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarHunterMarkActionEvent>(OnHunterMark);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarBreachActionEvent>(OnBreach);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSlamActionEvent>(OnSlam);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSporeShotActionEvent>(OnSporeShot);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSpitActionEvent>(OnSpit);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSubclassActionEvent>(OnSubclassAction);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSubclassShotActionEvent>(OnSubclassShot);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarRushDoAfterEvent>(OnRushDoAfter);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSlamDoAfterEvent>(OnSlamDoAfter);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarSporeShotDoAfterEvent>(OnSporeShotDoAfter);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarEvolutionDoAfterEvent>(OnEvolutionDoAfter);
        Subs.BuiEvents<DHRastarEvolutionComponent>(DHRastarEvolutionUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnEvolutionOpened);
            subs.Event<DHRastarEvolutionSelectMessage>(OnEvolutionSelected);
        });
    }

    private void OnEvolutionStartup(Entity<DHRastarEvolutionComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<DHRastarPersonalBiomassComponent>(ent);
        if (!_ui.HasUi(ent, DHRastarEvolutionUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarEvolutionUiKey.Key, new InterfaceData("DHRastarEvolutionBoundUserInterface"));

        _actions.AddAction(ent, EvolutionMenuAction);
        _actions.AddAction(ent, RushAction);
        _actions.AddAction(ent, SporePulseAction);
        if (ent.Comp.Stage != DHRastarEvolutionStage.Stricken)
            _actions.AddAction(ent, DegradeAction);
        switch (ent.Comp.Form)
        {
            case DHRastarForm.Ram:
                _actions.AddAction(ent, SlamAction);
                break;
            case DHRastarForm.Hunter:
                EnsureHunterActions(ent);
                break;
            case DHRastarForm.Sprayer:
                _actions.AddAction(ent, SporeShotAction);
                _actions.AddAction(ent, InfectiveSpitAction);
                break;
        }

        if (ent.Comp.Stage is DHRastarEvolutionStage.Upgraded or DHRastarEvolutionStage.TierThreeUpgraded)
            AddSubclassAction(ent);

        // DarkestHour: T3 personal biomass regen +1 vs T2 baseline; Sidestep on Sprayer/Sporebearer.
        if (ent.Comp.Stage is DHRastarEvolutionStage.TierThree or DHRastarEvolutionStage.TierThreeUpgraded)
        {
            var personal = EnsureComp<DHRastarPersonalBiomassComponent>(ent);
            personal.Regen = Math.Max(personal.Regen, 3f);
            personal.CoverRegen = Math.Max(personal.CoverRegen, 5f);
            Dirty(ent.Owner, personal);
            EnsureTierThreeCombatActions(ent);
        }
    }

    private void OnEvolutionMenu(Entity<DHRastarEvolutionComponent> ent, ref DHRastarEvolutionMenuActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent))
            return;

        args.Handled = true;
        _ui.OpenUi(ent.Owner, DHRastarEvolutionUiKey.Key, ent.Owner);
    }

    private void OnEvolutionOpened(Entity<DHRastarEvolutionComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.Actor != ent.Owner)
        {
            _ui.CloseUi(ent.Owner, DHRastarEvolutionUiKey.Key, args.Actor);
            return;
        }

        UpdateEvolutionUi(ent);
    }

    private void UpdateEvolutionUi(Entity<DHRastarEvolutionComponent> ent)
    {
        var mind = GetMind();
        _processors.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, EvolveRange, _processors);
        CountRastarTiers(out var total, out var tierTwo, out var tierThree);
        _ui.SetUiState(ent.Owner, DHRastarEvolutionUiKey.Key,
            new DHRastarEvolutionState(ent.Comp.Stage, ent.Comp.Form, ent.Comp.Upgrade,
                mind?.Comp.Points ?? 0, mind != null, _processors.Count > 0, ent.Comp.PreviousForm,
                DHRastarEvolution.CanEvolveToTierTwo(total, tierTwo, tierThree),
                DHRastarEvolution.CanEvolveToTierThree(total, tierTwo, tierThree), ent.Comp.Evolving,
                mind?.Comp.Unlocks ?? DHRastarUnlockFlags.None));
    }

    private void UpdateEvolutionMenus()
    {
        var query = EntityQueryEnumerator<DHRastarEvolutionComponent>();
        while (query.MoveNext(out var uid, out var evolution))
        {
            if (_ui.IsUiOpen(uid, DHRastarEvolutionUiKey.Key))
                UpdateEvolutionUi((uid, evolution));
        }
    }

    private void OnEvolutionSelected(Entity<DHRastarEvolutionComponent> ent, ref DHRastarEvolutionSelectMessage args)
    {
        if (args.Actor != ent.Owner || !_mobState.IsAlive(ent))
            return;

        var choice = args.Choice;
        if (ent.Comp.Evolving || !CanEvolveChoice(ent, choice, out var cost))
            return;

        _processors.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, EvolveRange, _processors);
        if (_processors.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-evolve-no-processor"), ent, ent);
            return;
        }

        if ((ent.Comp.Stage is DHRastarEvolutionStage.Mature or DHRastarEvolutionStage.Specialized or DHRastarEvolutionStage.TierThree) &&
            !_mind.TryGetMind(ent, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-evolution-no-player-mind"), ent, ent);
            return;
        }

        if (GetMind() is not { } sharedMind || sharedMind.Comp.Points < cost)
        {
            UpdateEvolutionUi(ent);
            return;
        }

        ent.Comp.Evolving = true;
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, EvolutionDuration,
                new DHRastarEvolutionDoAfterEvent(choice), ent.Owner)
            { BreakOnMove = true, BreakOnDamage = true }))
        {
            ent.Comp.Evolving = false;
            return;
        }

        UpdateEvolutionUi(ent);
    }

    private bool CanEvolveChoice(Entity<DHRastarEvolutionComponent> ent, DHRastarEvolutionChoice choice, out int cost)
    {
        cost = 0;
        if (!DHRastarEvolution.TryGetCost(ent.Comp.Stage, choice, out cost))
            return false;

        // T2/T3 касты выращивает Сознание (Grow Body), не метаморфоз у переработчика.
        if (choice is DHRastarEvolutionChoice.Ram or DHRastarEvolutionChoice.Hunter or
            DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer)
            return false;

        var unlocks = GetMind()?.Comp.Unlocks ?? DHRastarUnlockFlags.None;
        if (choice == DHRastarEvolutionChoice.Mature &&
            !DHRastarUnlocks.Has(unlocks, DHRastarUnlockFlags.Mature))
            return false;

        if (choice == DHRastarEvolutionChoice.Power &&
            !DHRastarUnlocks.Has(unlocks, DHRastarUnlockFlags.Power))
            return false;

        if (choice == DHRastarEvolutionChoice.Resilience &&
            !DHRastarUnlocks.Has(unlocks, DHRastarUnlockFlags.Resilience))
            return false;

        return true;
    }

    private void CountRastarTiers(out int total, out int tierTwo, out int tierThree)
    {
        total = 0;
        tierTwo = 0;
        tierThree = 0;
        var query = EntityQueryEnumerator<DHRastarEvolutionComponent, DHRastarStrickenComponent>();
        while (query.MoveNext(out var uid, out var evolution, out _))
        {
            if (!_mobState.IsAlive(uid))
                continue;

            total++;
            if (evolution.Stage is DHRastarEvolutionStage.Specialized or DHRastarEvolutionStage.Upgraded or
                DHRastarEvolutionStage.TierThree or DHRastarEvolutionStage.TierThreeUpgraded)
                tierTwo++;
            if (evolution.Stage is DHRastarEvolutionStage.TierThree or DHRastarEvolutionStage.TierThreeUpgraded)
                tierThree++;
        }
    }

    private void OnEvolutionDoAfter(Entity<DHRastarEvolutionComponent> ent, ref DHRastarEvolutionDoAfterEvent args)
    {
        ent.Comp.Evolving = false;
        if (args.Cancelled || args.Handled || !_mobState.IsAlive(ent) ||
            (ent.Comp.Stage != DHRastarEvolutionStage.Stricken && !_mind.TryGetMind(ent, out _, out _)) ||
            !CanEvolveChoice(ent, args.Choice, out var cost))
        {
            UpdateEvolutionUi(ent);
            return;
        }

        _processors.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, EvolveRange, _processors);
        if (_processors.Count == 0 || !TrySpend(cost, ent))
        {
            UpdateEvolutionUi(ent);
            return;
        }

        args.Handled = true;
        switch (ent.Comp.Stage)
        {
            case DHRastarEvolutionStage.Stricken:
                MatureStricken(ent);
                UpdateEvolutionUi(ent);
                break;
            case DHRastarEvolutionStage.Mature:
            case DHRastarEvolutionStage.Specialized when args.Choice is DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer:
                EvolveBody(ent, args.Choice);
                break;
            case DHRastarEvolutionStage.Specialized:
            case DHRastarEvolutionStage.TierThree:
                UpgradeBody(ent, args.Choice);
                UpdateEvolutionUi(ent);
                break;
        }
    }

    private void OnDegrade(Entity<DHRastarEvolutionComponent> ent, ref DHRastarDegradeActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent))
            return;

        args.Handled = TryDegrade(ent.Owner);
    }

    public bool TryDegrade(EntityUid target)
    {
        if (!TryComp<DHRastarEvolutionComponent>(target, out var evolution) ||
            evolution.Evolving || evolution.Stage == DHRastarEvolutionStage.Stricken || !_mobState.IsAlive(target))
            return false;

        if (evolution.Stage == DHRastarEvolutionStage.Mature && HasComp<DHRastarHumanComponent>(target))
        {
            evolution.Stage = DHRastarEvolutionStage.Stricken;
            if (_visualBody.TryGatherMarkingsData(target, null, out var profiles, out _, out _))
                _visualBody.ApplyProfiles(target, profiles.ToDictionary(pair => pair.Key,
                    pair => pair.Value with { SkinColor = StrickenSkin, EyeColor = StrickenEyes }));
            var melee = Comp<MeleeWeaponComponent>(target);
            melee.Damage = new DamageSpecifier { DamageDict = { ["Slash"] = 6, ["Piercing"] = 2 } };
            Dirty(target, melee);
            EnsureComp<DHRastarInfectiveMeleeComponent>(target).Chance = 0.05f;
            RemComp<PryingComponent>(target);
            foreach (var action in _actions.GetActions(target).ToArray())
            {
                if (MetaData(action.Owner).EntityPrototype?.ID == DegradeAction.Id)
                    _actions.RemoveAction(target, action.Owner);
            }
            UpdateEvolutionUi((target, evolution));
            _popup.PopupEntity(Loc.GetString("dh-rastar-degraded", ("target", target)), target, PopupType.LargeCaution);
            return true;
        }

        var oldBiomass = TryComp<DHRastarPersonalBiomassComponent>(target, out var biomass)
            ? biomass.Amount / Math.Max(1f, biomass.Maximum)
            : 1f;
        var oldDamage = HasComp<DamageableComponent>(target) ? _damageable.GetAllDamage(target) : null;
        TryComp<DHRastarHumanAppearanceComponent>(target, out var appearance);
        var coordinates = Transform(target).Coordinates;
        var mind = _mind.TryGetMind(target, out var mindUid, out _) ? mindUid : (EntityUid?) null;
        EntityUid body;

        if (evolution.Stage is DHRastarEvolutionStage.Upgraded or DHRastarEvolutionStage.TierThreeUpgraded)
        {
            EntProtoId? prototype = evolution.Form switch
            {
                DHRastarForm.Ram => "DHRastarRam",
                DHRastarForm.Hunter => "DHRastarHunter",
                DHRastarForm.Sprayer => "DHRastarSprayer",
                DHRastarForm.Sporebearer => "DHRastarSporebearer",
                _ => null,
            };
            if (prototype is not { } id)
                return false;

            body = Spawn(id, coordinates);
            var nextEvolution = Comp<DHRastarEvolutionComponent>(body);
            nextEvolution.Stage = evolution.Stage == DHRastarEvolutionStage.Upgraded
                ? DHRastarEvolutionStage.Specialized
                : DHRastarEvolutionStage.TierThree;
            nextEvolution.PreviousForm = evolution.PreviousForm;
        }
        else if (evolution.Stage == DHRastarEvolutionStage.TierThree)
        {
            var previousForm = evolution.PreviousForm;
            if (previousForm is not (DHRastarForm.Ram or DHRastarForm.Hunter))
                return false;

            body = Spawn(previousForm == DHRastarForm.Ram ? "DHRastarRam" : "DHRastarHunter", coordinates);
            var nextEvolution = Comp<DHRastarEvolutionComponent>(body);
            nextEvolution.Stage = DHRastarEvolutionStage.Specialized;
            nextEvolution.Form = previousForm;
            nextEvolution.Upgrade = DHRastarUpgrade.None;
        }
        else
        {
            body = Spawn("MobHuman", coordinates);
            if (appearance != null)
            {
                _meta.SetEntityName(body, appearance.Name);
                if (appearance.Profiles != null)
                    _visualBody.ApplyProfiles(body, appearance.Profiles);
                if (appearance.Markings != null)
                    _visualBody.ApplyMarkings(body, appearance.Markings);
            }
            if (mind is { } humanMind)
                _mind.TransferTo(humanMind, body, ghostCheckOverride: true);

            MakeStricken(body);
            if (evolution.Stage == DHRastarEvolutionStage.Specialized)
                MatureStricken((body, Comp<DHRastarEvolutionComponent>(body)));
        }

        if (mind is { } currentMind && !HasComp<DHRastarHumanComponent>(body))
            _mind.TransferTo(currentMind, body, ghostCheckOverride: true);

        if (appearance != null && !HasComp<DHRastarHumanComponent>(body))
            CopyHumanAppearance(body, appearance);
        if (oldDamage != null)
            _damageable.TryChangeDamage(body, oldDamage, ignoreResistances: true);

        if (TryComp<DHRastarPersonalBiomassComponent>(body, out var newBiomass))
        {
            newBiomass.Amount = oldBiomass * newBiomass.Maximum;
            Dirty(body, newBiomass);
        }

        _popup.PopupEntity(Loc.GetString("dh-rastar-degraded", ("target", body)), body, PopupType.LargeCaution);
        QueueDel(target);
        return true;
    }

    private void MatureStricken(Entity<DHRastarEvolutionComponent> ent)
    {
        ent.Comp.Stage = DHRastarEvolutionStage.Mature;
        _actions.AddAction(ent, DegradeAction);
        if (_visualBody.TryGatherMarkingsData(ent.Owner, null, out var profiles, out _, out _))
        {
            var mature = profiles.ToDictionary(pair => pair.Key,
                pair => pair.Value with { SkinColor = DHRastarEvolution.MatureSkin });
            _visualBody.ApplyProfiles(ent.Owner, mature);
        }

        var melee = EnsureComp<MeleeWeaponComponent>(ent);
        melee.Damage = new DamageSpecifier { DamageDict = { ["Slash"] = 12, ["Piercing"] = 4 } };
        Dirty(ent.Owner, melee);
        EnsureComp<DHRastarInfectiveMeleeComponent>(ent).Chance = 0.15f;
        var pry = EnsureComp<PryingComponent>(ent);
        pry.SpeedModifier = 0.75f;
        pry.PryPowered = true;
        pry.Force = true;
        Dirty(ent.Owner, pry);
        _popup.PopupEntity(Loc.GetString("dh-rastar-matured"), ent, ent);
    }

    private void EvolveBody(Entity<DHRastarEvolutionComponent> ent, DHRastarEvolutionChoice choice)
    {
        EntProtoId proto = choice switch
        {
            DHRastarEvolutionChoice.Ram => "DHRastarRam",
            DHRastarEvolutionChoice.Hunter => "DHRastarHunter",
            DHRastarEvolutionChoice.Sprayer => "DHRastarSprayer",
            DHRastarEvolutionChoice.Sporebearer => "DHRastarSporebearer",
            _ => throw new ArgumentOutOfRangeException(nameof(choice)),
        };

        var body = Spawn(proto, Transform(ent).Coordinates);
        if (TryComp<DHRastarHumanAppearanceComponent>(ent, out var appearance))
            CopyHumanAppearance(body, appearance);
        else if (HasComp<DHRastarHumanComponent>(ent) &&
                 _visualBody.TryGatherMarkingsData(ent.Owner, null, out var profiles, out _, out var markings))
        {
            var saved = EnsureComp<DHRastarHumanAppearanceComponent>(body);
            saved.Name = Name(ent);
            saved.Profiles = profiles;
            saved.Markings = markings;
        }
        if (choice is DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer)
            EnsureComp<DHRastarEvolutionComponent>(body).PreviousForm = ent.Comp.Form;
        else
            EnsureComp<DHRastarEvolutionComponent>(body).Stage = DHRastarEvolutionStage.Specialized;

        var evolution = Comp<DHRastarEvolutionComponent>(body);
        if (choice is DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer)
            evolution.Stage = DHRastarEvolutionStage.TierThree;
        evolution.Upgrade = DHRastarUpgrade.None;
        if (TryComp<DHRastarPersonalBiomassComponent>(ent, out var oldBiomass) &&
            TryComp<DHRastarPersonalBiomassComponent>(body, out var newBiomass))
        {
            var fraction = oldBiomass.Maximum > 0f ? Math.Clamp(oldBiomass.Amount / oldBiomass.Maximum, 0f, 1f) : 0f;
            newBiomass.Amount = fraction * newBiomass.Maximum;
            Dirty(body, newBiomass);
        }
        if (_mind.TryGetMind(ent, out var mind, out _))
            _mind.TransferTo(mind, body, ghostCheckOverride: true);

        if (HasComp<DHRastarHumanComponent>(ent))
        {
            _hands.DropAll(ent.Owner, checkActionBlocker: false);
            var slots = new List<string>();
            var enumerator = _inventory.GetSlotEnumerator(ent.Owner);
            while (enumerator.NextItem(out _, out var slot))
                slots.Add(slot.Name);
            foreach (var slot in slots)
                _inventory.TryUnequip(ent, slot, true, true);
        }

        _popup.PopupEntity(Loc.GetString("dh-rastar-evolved", ("target", body)), body, PopupType.LargeCaution);
        QueueDel(ent);
        Broadcast(Loc.GetString("dh-rastar-evolved-broadcast", ("target", body)));
    }

    private void CopyHumanAppearance(EntityUid body, DHRastarHumanAppearanceComponent appearance)
    {
        var saved = EnsureComp<DHRastarHumanAppearanceComponent>(body);
        saved.Name = appearance.Name;
        saved.Profiles = appearance.Profiles;
        saved.Markings = appearance.Markings;
    }

    private void UpgradeBody(Entity<DHRastarEvolutionComponent> ent, DHRastarEvolutionChoice choice)
    {
        ent.Comp.Stage = ent.Comp.Stage == DHRastarEvolutionStage.TierThree
            ? DHRastarEvolutionStage.TierThreeUpgraded
            : DHRastarEvolutionStage.Upgraded;
        if (choice == DHRastarEvolutionChoice.Resilience)
        {
            ent.Comp.Upgrade = DHRastarUpgrade.Resilience;
            var threshold = _thresholds.GetThresholdForState(ent, MobState.Dead);
            _thresholds.SetMobStateThreshold(ent, threshold + threshold / 4, MobState.Dead);
        }
        else
        {
            ent.Comp.Upgrade = DHRastarUpgrade.Power;
            if (ent.Comp.Form == DHRastarForm.Ram && TryComp<MeleeWeaponComponent>(ent, out var melee))
            {
                melee.Damage *= 1.25f;
                Dirty(ent.Owner, melee);
            }
            else if (ent.Comp.Form == DHRastarForm.Hunter &&
                     TryComp<DHRastarInfectiveMeleeComponent>(ent, out var infection))
            {
                infection.Chance = 0.30f; // DarkestHour: was 0.5 — infection balance P4
            }
        }

        AddSubclassAction(ent);
        _popup.PopupEntity(Loc.GetString("dh-rastar-upgraded"), ent, ent);
    }

    private void OnRush(Entity<DHRastarEvolutionComponent> ent, ref DHRastarRushActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || !HasPersonalBiomass(ent, 10f))
            return;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, TimeSpan.FromSeconds(1),
                new DHRastarRushDoAfterEvent(), ent.Owner) { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-rush-prepare"), ent, PopupType.MediumCaution);
    }

    private void OnRushDoAfter(Entity<DHRastarEvolutionComponent> ent, ref DHRastarRushDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_mobState.IsAlive(ent) || !SpendPersonalBiomass(ent, 10f))
            return;

        args.Handled = true;
        var stance = EnsureComp<DHCombatStanceComponent>(ent);
        var speed = ent.Comp.Form == DHRastarForm.Hunter ? 1.3f : 1.2f;
        var end = _timing.CurTime + TimeSpan.FromSeconds(3);
        if (stance.End <= _timing.CurTime)
        {
            stance.SpeedMultiplier = speed;
            stance.End = end;
        }
        else
        {
            stance.SpeedMultiplier = Math.Max(stance.SpeedMultiplier, speed);
            if (stance.End < end)
                stance.End = end;
        }
        Dirty(ent.Owner, stance);
        _speed.RefreshMovementSpeedModifiers(ent.Owner);
        _popup.PopupEntity(Loc.GetString("dh-rastar-rush"), ent, PopupType.MediumCaution);
    }

    private void OnSlam(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSlamActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || HasComp<DHRastarComponent>(args.Target) ||
            !HasComp<DamageableComponent>(args.Target) ||
            !HasPersonalBiomass(ent, 20f))
            return;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, TimeSpan.FromSeconds(1),
                new DHRastarSlamDoAfterEvent(), ent.Owner, target: args.Target)
            { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-slam-prepare"), ent, PopupType.MediumCaution);
    }

    private void OnSlamDoAfter(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSlamDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_mobState.IsAlive(ent) || args.Target is not { } target ||
            TerminatingOrDeleted(target) || HasComp<DHRastarComponent>(target) ||
            !HasComp<DamageableComponent>(target) ||
            !_interaction.InRangeUnobstructed(ent.Owner, target, 1.5f, popup: true) ||
            !SpendPersonalBiomass(ent, 20f))
            return;

        args.Handled = true;
        var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 25, ["Structural"] = 50 } };
        if (ent.Comp.Upgrade == DHRastarUpgrade.Power)
            damage *= 1.25f;
        _damageable.TryChangeDamage(target, damage, origin: ent.Owner);
        _popup.PopupEntity(Loc.GetString("dh-rastar-slam"), ent, PopupType.MediumCaution);
    }

    private void OnSporeShot(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSporeShotActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || !HasPersonalBiomass(ent, 25f))
            return;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, TimeSpan.FromSeconds(1),
                new DHRastarSporeShotDoAfterEvent(GetNetCoordinates(args.Target)), ent.Owner)
            { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-spore-shot-prepare"), ent, PopupType.MediumCaution);
    }

    private void OnSpit(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSpitActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) ||
            !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 8f, popup: true) ||
            !TryGetSpitConfiguration(ent, args.Type, out var projectile, out var cost) ||
            !SpendPersonalBiomass(ent, cost))
            return;

        var source = _transform.ToMapCoordinates(Transform(ent).Coordinates);
        var target = _transform.ToMapCoordinates(args.Target);
        var shot = Spawn(projectile, Transform(ent).Coordinates);
        _guns.ShootProjectile(shot, target.Position - source.Position, Vector2.Zero, ent.Owner, ent.Owner, 20f);
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString($"dh-rastar-spit-fired-{args.Type.ToString().ToLowerInvariant()}"),
            ent, PopupType.Medium);
    }

    private static bool TryGetSpitConfiguration(
        Entity<DHRastarEvolutionComponent> ent,
        DHRastarSpitType type,
        out EntProtoId projectile,
        out float cost)
    {
        (string id, float amount) = (ent.Comp.Form, ent.Comp.Stage, ent.Comp.Upgrade, type) switch
        {
            (DHRastarForm.Sprayer, DHRastarEvolutionStage.TierThree, DHRastarUpgrade.None, DHRastarSpitType.Infective) =>
                ("DHRastarSpit", 12f),
            (DHRastarForm.Sprayer, DHRastarEvolutionStage.TierThreeUpgraded, DHRastarUpgrade.Power, DHRastarSpitType.Caustic) =>
                ("DHRastarCausticSpit", 20f),
            (DHRastarForm.Sprayer, DHRastarEvolutionStage.TierThreeUpgraded, DHRastarUpgrade.Resilience, DHRastarSpitType.Paralyzing) =>
                ("DHRastarParalyzingSpit", 25f),
            (DHRastarForm.Hunter, DHRastarEvolutionStage.Upgraded, DHRastarUpgrade.Power, DHRastarSpitType.Paralyzing) =>
                ("DHRastarParalyzingSpit", 25f),
            (DHRastarForm.Hunter, DHRastarEvolutionStage.Upgraded, DHRastarUpgrade.Resilience, DHRastarSpitType.Caustic) =>
                ("DHRastarCausticSpit", 20f),
            _ => ("DHRastarSpit", 0f),
        };
        projectile = id;
        cost = amount;
        return cost > 0;
    }

    private void OnSporeShotDoAfter(Entity<DHRastarEvolutionComponent> ent, ref DHRastarSporeShotDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_mobState.IsAlive(ent))
            return;

        if (!TryGetEntity(args.Coordinates.NetEntity, out var anchor) || TerminatingOrDeleted(anchor))
            return;

        var target = GetCoordinates(args.Coordinates);
        if (!_interaction.InRangeUnobstructed(ent.Owner, target, 6f, popup: true) || !SpendPersonalBiomass(ent, 25f))
            return;

        args.Handled = true;
        var artillery = ent.Comp.Upgrade == DHRastarUpgrade.Power;
        SporeCloud(target, artillery ? 2.5f : 1.5f, moles: artillery ? 18f : 10f);
        _popup.PopupEntity(Loc.GetString("dh-rastar-spore-shot"), ent, PopupType.MediumCaution);
    }
}
