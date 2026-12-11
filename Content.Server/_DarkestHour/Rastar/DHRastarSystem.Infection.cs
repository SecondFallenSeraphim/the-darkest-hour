using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Radio.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._DarkestHour.Rastar;

/// <summary>Плевок Распылителя и подобное: попадание — споры в рану.</summary>
[RegisterComponent]
public sealed partial class DHRastarSporeProjectileComponent : Component
{
    /// <summary>Шанс заражения при попадании (infective spit). Баланс 2026-12-10: 0.20 (было 0.35).</summary>
    [DataField]
    public float Chance = 0.20f;

    [DataField("spitType")]
    public DHRastarSpitType Type = DHRastarSpitType.Infective;
}

public sealed partial class DHRastarSystem
{
    private static readonly ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype> RastarFaction = "DHRastar";
    private static readonly ProtoId<Content.Shared.Radio.RadioChannelPrototype> RastarChannel = "DHRastarMind";
    private static readonly EntProtoId BloomProto = "DHRastarBloom";
    private static readonly ProtoId<DamageModifierSetPrototype> StrickenModifiers = "DHRastarStricken";
    private static readonly Color StrickenSkin = Color.FromHex("#6f7f4a");
    private static readonly Color StrickenEyes = Color.FromHex("#e8a7d8");

    private static readonly string[] Symptoms =
        ["dh-rastar-symptom-itch", "dh-rastar-symptom-cough", "dh-rastar-symptom-taste", "dh-rastar-symptom-skin",
         "dh-rastar-symptom-voices"];

    private void InitializeInfection()
    {
        SubscribeLocalEvent<DHRastarInfectiveMeleeComponent, MeleeHitEvent>(OnInfectiveHit);
        SubscribeLocalEvent<DHRastarSporeProjectileComponent, ProjectileHitEvent>(OnSporeProjectileHit);
        SubscribeLocalEvent<DHRastarInfectedComponent, ExaminedEvent>(OnInfectedExamined);
        SubscribeLocalEvent<DHRastarHumanComponent, ExaminedEvent>(OnStrickenExamined);
        SubscribeLocalEvent<DHRastarComponent, DHRastarSporeBurstActionEvent>(OnSporeBurst);
        SubscribeLocalEvent<DHRastarComponent, DHRastarMendActionEvent>(OnMend);
        SubscribeLocalEvent<DHRastarComponent, DHRastarSupportDoAfterEvent>(OnSupportDoAfter);
    }

    // ---------------------------------------------------------------- заражение

    /// <summary>Может ли сущность заразиться (живой человек, не Растар, ещё не заражён).</summary>
    public bool CanInfect(EntityUid uid)
    {
        return HasComp<HumanoidProfileComponent>(uid) && !HasComp<DHRastarComponent>(uid) &&
               !HasComp<DHRastarInfectedComponent>(uid) && HasComp<MobStateComponent>(uid);
    }

    /// <summary>Заразить напрямую (рана, удар): защита не помогает.</summary>
    public void Infect(EntityUid uid)
    {
        if (!CanInfect(uid))
            return;

        var infected = AddComp<DHRastarInfectedComponent>(uid);
        infected.Start = _timing.CurTime;
        infected.NextSymptom = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(30f, 60f));
    }

    /// <summary>Споры в воздухе: противогаз, ОЗК и прочая биозащита снижают шанс.</summary>
    public void Expose(EntityUid uid, float chance = 0.6f)
    {
        if (!CanInfect(uid) || !_random.Prob(chance * (1f - SporeProtection(uid))))
            return;

        Infect(uid);
    }

    /// <summary>
    /// Защита от спор 0..1: полная у <see cref="DHRastarSporeProtectionComponent"/>, иначе по биозащите от болезней
    /// (1 − Π(1 − p) по надетому, как у DHBioProtection).
    /// </summary>
    public float SporeProtection(EntityUid uid)
    {
        var through = 1f;
        var slots = _inventory.GetSlotEnumerator(uid, Content.Shared.Inventory.SlotFlags.WITHOUT_POCKET);
        while (slots.NextItem(out var item))
        {
            if (HasComp<DHRastarSporeProtectionComponent>(item))
                return 1f;

            if (TryComp<Content.Shared._DarkestHour.Medical.Disease.DHBioProtectionComponent>(item, out var bio))
                through *= 1f - Math.Clamp(bio.Airborne, 0f, 1f);
        }

        return Math.Min(0.95f, 1f - through);
    }

    private void OnInfectiveHit(Entity<DHRastarInfectiveMeleeComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (_random.Prob(ent.Comp.Chance))
                Infect(hit);
        }
    }

    private void OnSporeProjectileHit(Entity<DHRastarSporeProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        switch (ent.Comp.Type)
        {
            case DHRastarSpitType.Infective when _random.Prob(ent.Comp.Chance):
                Infect(args.Target);
                break;
            case DHRastarSpitType.Paralyzing when !HasComp<DHRastarComponent>(args.Target) &&
                                                   _mobState.IsAlive(args.Target):
                _stun.TryUpdateParalyzeDuration(args.Target, TimeSpan.FromSeconds(1.5));
                break;
        }
    }

    private void OnInfectedExamined(Entity<DHRastarInfectedComponent> ent, ref ExaminedEvent args)
    {
        // Поздняя стадия видна со стороны: прорастающая кожа.
        if (Progress(ent.Comp) >= 0.6f && args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("dh-rastar-examine-infected"));
    }

    private void OnStrickenExamined(Entity<DHRastarHumanComponent> ent, ref ExaminedEvent args)
    {
        var mature = TryComp<DHRastarEvolutionComponent>(ent, out var evolution) &&
                     evolution.Stage == DHRastarEvolutionStage.Mature;
        args.PushMarkup(Loc.GetString(mature ? "dh-rastar-examine-mature" : "dh-rastar-examine-stricken"));
    }

    private float Progress(DHRastarInfectedComponent infected)
    {
        return (float) ((_timing.CurTime - infected.Start).TotalSeconds / infected.Incubation);
    }

    private void UpdateInfection(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DHRastarInfectedComponent>();
        var ready = new List<EntityUid>();
        while (query.MoveNext(out var uid, out var infected))
        {
            if (Progress(infected) >= 1f)
            {
                ready.Add(uid);
                continue;
            }

            if (now < infected.NextSymptom || _mobState.IsDead(uid))
                continue;

            infected.NextSymptom = now + TimeSpan.FromSeconds(_random.NextFloat(40f, 80f));
            _popup.PopupEntity(Loc.GetString(_random.Pick(Symptoms)), uid, uid, PopupType.SmallCaution);
        }

        foreach (var uid in ready)
        {
            MakeStricken(uid);
        }
    }

    // ---------------------------------------------------------------- Поражённый

    /// <summary>
    /// Превратить человека в Поражённого: живой или мёртвый — встаёт уже телом Растара. Игрок остаётся в теле;
    /// если тело без игрока — становится ролью призрака.
    /// </summary>
    public void MakeStricken(EntityUid target)
    {
        RemComp<DHRastarInfectedComponent>(target);
        if (HasComp<DHRastarComponent>(target) || !TryComp<MobStateComponent>(target, out var mobState))
            return;

        EnsureComp<DHRastarComponent>(target);
        EnsureComp<DHRastarStrickenComponent>(target);
        EnsureComp<DHRastarHumanComponent>(target);
        EnsureComp<DHRastarInfectiveMeleeComponent>(target).Chance = 0.05f;
        if (TryComp<Content.Server._DarkestHour.Assault.DHAssaultFighterComponent>(target, out var fighter) &&
            fighter.Faction == Content.Shared._DarkestHour.Assault.DHAssaultFaction.Expedition)
        {
            RemComp<Content.Server._DarkestHour.Assault.DHAssaultFighterComponent>(target);
            if (HasComp<Content.Shared._DarkestHour.Squads.DHSquadMemberComponent>(target))
                EntityManager.System<Content.Server._DarkestHour.Squads.DHSquadSystem>().Assign(target, null);
            var consoles = EntityQueryEnumerator<Content.Shared._DarkestHour.Overwatch.DHOverwatchConsoleComponent>();
            while (consoles.MoveNext(out var console, out var overwatch))
            {
                if (overwatch.Faction != Content.Shared._DarkestHour.Assault.DHAssaultFaction.Expedition)
                    continue;

                _ui.CloseUi(console, Content.Shared._DarkestHour.Overwatch.DHOverwatchUiKey.Key, target);
                _ui.CloseUi(console, Content.Shared._DarkestHour.Announcements.DHFactionAnnouncerUiKey.Key, target);
            }

            var squadConsoles = EntityQueryEnumerator<Content.Shared._DarkestHour.Squads.DHSquadConsoleComponent>();
            while (squadConsoles.MoveNext(out var console, out var squadConsole))
            {
                if (squadConsole.Faction == Content.Shared._DarkestHour.Assault.DHAssaultFaction.Expedition)
                    _ui.CloseUi(console, Content.Shared._DarkestHour.Squads.DHSquadConsoleUiKey.Key, target);
            }
            var objectiveConsoles = EntityQueryEnumerator<Content.Shared._DarkestHour.Distress.DHExpeditionObjectivesConsoleComponent>();
            while (objectiveConsoles.MoveNext(out var console, out _))
                _ui.CloseUi(console, Content.Shared._DarkestHour.Distress.DHExpeditionObjectivesUiKey.Key, target);
            var supplyConsoles = EntityQueryEnumerator<Content.Shared._DarkestHour.Distress.DHExpeditionSupplyConsoleComponent>();
            while (supplyConsoles.MoveNext(out var console, out _))
                _ui.CloseUi(console, Content.Shared._DarkestHour.Supply.DHSupplyUiKey.Key, target);
            var treeConsoles = EntityQueryEnumerator<Content.Shared._DarkestHour.Supply.DHCommandTreeConsoleComponent>();
            while (treeConsoles.MoveNext(out var console, out var tree))
            {
                if (tree.Faction == Content.Shared._DarkestHour.Assault.DHAssaultFaction.Expedition)
                    _ui.CloseUi(console, Content.Shared._DarkestHour.Supply.DHCommandTreeUiKey.Key, target);
            }
        }

        // Споры живут и в вакууме: тело больше не дышит, не голодает и не боится давления.
        RemComp<RespiratorComponent>(target);
        RemComp<BarotraumaComponent>(target);
        RemComp<SatiationComponent>(target);

        // Облик: позеленевшая кожа, цветок на голове.
        if (_visualBody.TryGatherMarkingsData(target, null, out var profiles, out _, out _))
        {
            var stricken = profiles.ToDictionary(pair => pair.Key,
                pair => pair.Value with { SkinColor = StrickenSkin, EyeColor = StrickenEyes });
            _visualBody.ApplyProfiles(target, stricken);
        }

        // Оружие людей — из рук, связь и перчатки — долой.
        foreach (var held in _hands.EnumerateHeld(target).ToList())
        {
            if (HasComp<GunComponent>(held))
                _hands.TryDrop(target, held, checkActionBlocker: false);
        }

        _inventory.TryUnequip(target, "ears", true, true);
        _inventory.TryUnequip(target, "gloves", true, true);
        _inventory.TryUnequip(target, "head", true, true);
        var bloom = Spawn(BloomProto, Transform(target).Coordinates);
        if (!_inventory.TryEquip(target, bloom, "head", true, true))
            QueueDel(bloom);

        // Когти слабой начальной формы.
        var combat = EnsureComp<CombatModeComponent>(target);
        var melee = EnsureComp<MeleeWeaponComponent>(target);
        melee.Damage = new DamageSpecifier { DamageDict = { ["Slash"] = 6, ["Piercing"] = 2 } };
        melee.Animation = "WeaponArcClaw";
        melee.WideAnimation = "WeaponArcClaw";
        melee.AltDisarm = false;
        melee.Range = 1.3f;
        Dirty(target, melee);
        Dirty(target, combat);

        _damageable.SetDamageModifierSetId(target, StrickenModifiers);

        // Общий разум.
        EnsureComp<IntrinsicRadioReceiverComponent>(target);
        var transmitter = EnsureComp<IntrinsicRadioTransmitterComponent>(target);
        transmitter.Channels.Clear();
        transmitter.Channels.Add(RastarChannel);
        var radio = EnsureComp<ActiveRadioComponent>(target);
        radio.Channels.Clear();
        radio.Channels.Add(RastarChannel);

        _faction.ClearFactions(target, dirty: false);
        _faction.AddFaction(target, RastarFaction);

        EnsureComp<DHRastarEvolutionComponent>(target);

        _damageable.ClearAllDamage(target);
        if (mobState.CurrentState != MobState.Alive)
            _mobState.ChangeMobState(target, MobState.Alive, mobState);

        _speed.RefreshMovementSpeedModifiers(target);
        _popup.PopupEntity(Loc.GetString("dh-rastar-turned", ("target", target)), target, PopupType.LargeCaution);

        if (TryComp<ActorComponent>(target, out var actor))
        {
            _chat.DispatchServerMessage(actor.PlayerSession, Loc.GetString("dh-rastar-stricken-greeting"));
        }
        else
        {
            var ghostRole = EnsureComp<GhostRoleComponent>(target);
            EnsureComp<GhostTakeoverAvailableComponent>(target);
            ghostRole.RoleName = Loc.GetString("dh-rastar-role-stricken");
            ghostRole.RoleDescription = Loc.GetString("dh-rastar-role-stricken-desc");
            ghostRole.RoleRules = Loc.GetString("dh-rastar-role-rules");
        }

        Broadcast(Loc.GetString("dh-rastar-new-body"));
    }

    // ---------------------------------------------------------------- споры

    private void UpdateSporangia(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DHRastarSporangiumComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sporangium, out var xform))
        {
            if (now < sporangium.NextBurst)
                continue;

            sporangium.NextBurst = now + TimeSpan.FromSeconds(sporangium.Interval);
            SporeCloud(xform.Coordinates, sporangium.Radius, sporangium.Cloud);
        }
    }

    private readonly HashSet<Entity<HumanoidProfileComponent>> _sporeTargets = new();

    /// <summary>Облако спор: VFX + газовые споры (scrubbers чистят) + заражение в зоне.</summary>
    public void SporeCloud(Robust.Shared.Map.EntityCoordinates coords, float radius, EntProtoId? cloud = null, float moles = 8f)
    {
        ReleaseSporeGas(coords, radius, moles, cloud);
    }

    private void OnSporeBurst(Entity<DHRastarComponent> ent, ref DHRastarSporeBurstActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || !HasPersonalBiomass(ent, 20f))
            return;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, TimeSpan.FromSeconds(1),
                new DHRastarSupportDoAfterEvent(false, args.Radius), ent.Owner)
            { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-spore-shot-prepare"), ent, PopupType.MediumCaution);
    }

    private readonly HashSet<Entity<DHRastarComponent>> _mendTargets = new();

    private void OnMend(Entity<DHRastarComponent> ent, ref DHRastarMendActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || !HasPersonalBiomass(ent, 30f))
            return;

        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent.Owner, TimeSpan.FromSeconds(1),
                new DHRastarSupportDoAfterEvent(true, args.Radius, args.Heal), ent.Owner)
            { BreakOnMove = true, BreakOnDamage = true }))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-rastar-mend-prepare"), ent, PopupType.MediumCaution);
    }

    private void OnSupportDoAfter(Entity<DHRastarComponent> ent, ref DHRastarSupportDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_mobState.IsAlive(ent))
            return;

        if (!SpendPersonalBiomass(ent, args.Mend ? 30f : 20f))
            return;

        args.Handled = true;
        if (!args.Mend)
        {
            SporeCloud(Transform(ent).Coordinates, args.Radius, moles: 16f); // Sporebearer burst
            return;
        }

        var amount = TryComp<DHRastarEvolutionComponent>(ent, out var evolution) &&
                     evolution.Upgrade == DHRastarUpgrade.Power ? args.Heal * 1.5f : args.Heal;
        var heal = new DamageSpecifier
        {
            DamageDict =
            {
                ["Blunt"] = -amount / 3, ["Slash"] = -amount / 3, ["Piercing"] = -amount / 3,
                ["Caustic"] = -amount / 3, ["Heat"] = -amount / 3,
            },
        };

        _mendTargets.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, args.Radius, _mendTargets);
        foreach (var target in _mendTargets)
        {
            if (HasComp<MobStateComponent>(target) && !_mobState.IsDead(target))
                _damageable.TryChangeDamage(target.Owner, heal, ignoreResistances: true);
        }

        _popup.PopupEntity(Loc.GetString("dh-rastar-mend"), ent, PopupType.Medium);
    }
}
