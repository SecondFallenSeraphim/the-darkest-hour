using System.Numerics;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Rastar;

/// <summary>Pounce: короткий рывок-бросок Охотника.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class DHRastarPounceComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;

    [ViewVariables]
    public Dictionary<string, int> DisabledMasks = new();
}

/// <summary>Hide: частичная скрытность Охотника на покрове.</summary>
[RegisterComponent]
public sealed partial class DHRastarHideComponent : Component;

public sealed partial class DHRastarSystem
{
    private static readonly EntProtoId PounceAction = "DHActionRastarPounce";
    private static readonly EntProtoId HideAction = "DHActionRastarHide";

    private void InitializeHunter()
    {
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarPounceActionEvent>(OnPounce);
        SubscribeLocalEvent<DHRastarEvolutionComponent, DHRastarHideActionEvent>(OnHide);
        SubscribeLocalEvent<DHRastarPounceComponent, StartCollideEvent>(OnPounceCollision);
        SubscribeLocalEvent<DHRastarPounceComponent, ComponentShutdown>(OnPounceShutdown);
        SubscribeLocalEvent<DHRastarHideComponent, ComponentShutdown>(OnHideShutdown);
        SubscribeLocalEvent<DHRastarHideComponent, DamageChangedEvent>(OnHideDamaged);
    }

    private void EnsureHunterActions(Entity<DHRastarEvolutionComponent> ent)
    {
        if (ent.Comp.Form != DHRastarForm.Hunter)
            return;

        _actions.AddAction(ent, PounceAction);
        _actions.AddAction(ent, HideAction);
    }

    private void OnPounce(Entity<DHRastarEvolutionComponent> ent, ref DHRastarPounceActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || ent.Comp.Form != DHRastarForm.Hunter)
            return;

        if (!_interaction.InRangeUnobstructed(ent.Owner, args.Target, 7f, popup: true) ||
            !HasPersonalBiomass(ent, 20f))
            return;

        var from = _transform.GetWorldPosition(ent);
        var to = _transform.ToMapCoordinates(args.Target).Position;
        var direction = to - from;
        if (direction.LengthSquared() < 0.25f)
            return;

        if (!_throwing.TryThrow(ent.Owner, direction, 10f, recoil: false, playSound: false, doSpin: false))
            return;

        if (!SpendPersonalBiomass(ent, 20f))
            return;

        args.Handled = true;
        // Leave Hide when pouncing — Pathogen-style break stealth.
        EndHide(ent.Owner);

        var pounce = EnsureComp<DHRastarPounceComponent>(ent);
        pounce.Until = _timing.CurTime + TimeSpan.FromSeconds(1.25);
        ApplyMobPhasing(ent.Owner, pounce.DisabledMasks);
        _popup.PopupEntity(Loc.GetString("dh-rastar-pounce"), ent, PopupType.MediumCaution);
    }

    private void OnPounceCollision(Entity<DHRastarPounceComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OtherFixture.Hard || _timing.CurTime >= ent.Comp.Until)
            return;

        var target = args.OtherEntity;
        if (!HasComp<MobStateComponent>(target) || HasComp<DHRastarComponent>(target) || !_mobState.IsAlive(target))
            return;

        RemCompDeferred<DHRastarPounceComponent>(ent);
        _damageable.TryChangeDamage(target,
            new DamageSpecifier { DamageDict = { ["Slash"] = 12, ["Piercing"] = 4 } }, origin: ent.Owner);
        _stun.TryKnockdown(target, TimeSpan.FromSeconds(2));
        _popup.PopupEntity(Loc.GetString("dh-rastar-pounce-hit"), ent, PopupType.MediumCaution);
    }

    private void OnPounceShutdown(Entity<DHRastarPounceComponent> ent, ref ComponentShutdown args)
    {
        RestoreMobPhasing(ent.Owner, ent.Comp.DisabledMasks);
    }

    private void ExpirePounces(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DHRastarPounceComponent>();
        while (query.MoveNext(out var uid, out var pounce))
        {
            if (pounce.Until <= now)
                RemCompDeferred<DHRastarPounceComponent>(uid);
        }
    }

    private void OnHide(Entity<DHRastarEvolutionComponent> ent, ref DHRastarHideActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent) || ent.Comp.Form != DHRastarForm.Hunter)
            return;

        if (HasComp<DHRastarHideComponent>(ent))
        {
            args.Handled = true;
            EndHide(ent.Owner);
            _popup.PopupEntity(Loc.GetString("dh-rastar-hide-off"), ent, PopupType.Small);
            return;
        }

        if (!OnCover(ent))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-hide-need-cover"), ent, ent);
            return;
        }

        args.Handled = true;
        EnsureComp<DHRastarHideComponent>(ent);
        var stealth = EnsureComp<StealthComponent>(ent);
        // EnabledOnDeath is Access(SharedStealthSystem)-only; leave default.
        _stealth.SetEnabled(ent.Owner, true, stealth);
        // Partial invis — not full Camouflage bloom; examinable at close range.
        _stealth.SetVisibility(ent.Owner, -0.35f, stealth);
        _popup.PopupEntity(Loc.GetString("dh-rastar-hide-on"), ent, PopupType.Small);
    }

    private void EndHide(EntityUid uid)
    {
        if (!HasComp<DHRastarHideComponent>(uid))
            return;
        RemCompDeferred<DHRastarHideComponent>(uid);
    }

    private void OnHideShutdown(Entity<DHRastarHideComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<StealthComponent>(ent, out var stealth))
        {
            _stealth.SetEnabled(ent.Owner, false, stealth);
            // Don't leave a permanent StealthComponent on hunters unless Camouflage bloom owns it.
            if (!HasComp<DHRastarFadeComponent>(ent))
                RemCompDeferred<StealthComponent>(ent.Owner);
        }
    }

    private void OnHideDamaged(Entity<DHRastarHideComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.DamageDelta != null && args.DamageDelta.GetTotal() > 0)
            EndHide(ent.Owner);
    }

    private void UpdateHunterHide()
    {
        var query = EntityQueryEnumerator<DHRastarHideComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (!OnCover(uid) || !_mobState.IsAlive(uid))
                EndHide(uid);
        }
    }

}
