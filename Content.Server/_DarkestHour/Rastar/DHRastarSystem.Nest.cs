using Content.Shared._DarkestHour.Rastar;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Physics.Events;

namespace Content.Server._DarkestHour.Rastar;

public sealed partial class DHRastarSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private PullingSystem _pulling = default!;

    private void InitializeNest()
    {
        SubscribeLocalEvent<DHRastarNestSurfaceComponent, InteractHandEvent>(OnNestSurfaceInteractHand);
        SubscribeLocalEvent<DHRastarNestSurfaceComponent, CanDropTargetEvent>(OnNestSurfaceCanDrop);
        SubscribeLocalEvent<DHRastarNestSurfaceComponent, DragDropTargetEvent>(OnNestSurfaceDragDrop);
        SubscribeLocalEvent<DHRastarNestSurfaceComponent, DHRastarNestDoAfterEvent>(OnNestDoAfter);
        SubscribeLocalEvent<DHRastarNestSurfaceComponent, EntityTerminatingEvent>(OnNestSurfaceTerminating);

        SubscribeLocalEvent<DHRastarNestComponent, ComponentRemove>(OnNestRemoved);
        SubscribeLocalEvent<DHRastarNestComponent, EntityTerminatingEvent>(OnNestTerminating);
        SubscribeLocalEvent<DHRastarNestComponent, GetVerbsEvent<InteractionVerb>>(OnNestGetVerbs);
        SubscribeLocalEvent<DHRastarNestComponent, DHRastarUnnestDoAfterEvent>(OnUnnestDoAfter);

        SubscribeLocalEvent<DHRastarNestedComponent, ComponentStartup>(OnNestedStartup);
        SubscribeLocalEvent<DHRastarNestedComponent, ComponentRemove>(OnNestedRemoved);
        SubscribeLocalEvent<DHRastarNestedComponent, PreventCollideEvent>(OnNestedPreventCollide);
        SubscribeLocalEvent<DHRastarNestedComponent, PullAttemptEvent>(OnNestedPullAttempt);
        SubscribeLocalEvent<DHRastarNestedComponent, InteractionAttemptEvent>(OnNestedCancelInteract);
        SubscribeLocalEvent<DHRastarNestedComponent, UpdateCanMoveEvent>(OnNestedCancelMove);
        SubscribeLocalEvent<DHRastarNestedComponent, UseAttemptEvent>(OnNestedCancelUse);
        SubscribeLocalEvent<DHRastarNestedComponent, ThrowAttemptEvent>(OnNestedCancelThrow);
        SubscribeLocalEvent<DHRastarNestedComponent, PickupAttemptEvent>(OnNestedCancelPickup);
        SubscribeLocalEvent<DHRastarNestedComponent, AttackAttemptEvent>(OnNestedCancelAttack);
        SubscribeLocalEvent<DHRastarNestedComponent, ChangeDirectionAttemptEvent>(OnNestedCancelDirection);
        SubscribeLocalEvent<DHRastarNestedComponent, DownAttemptEvent>(OnNestedCancelDown);
        SubscribeLocalEvent<DHRastarNestedComponent, IsEquippingAttemptEvent>(OnNestedCancelEquip);
        SubscribeLocalEvent<DHRastarNestedComponent, IsUnequippingAttemptEvent>(OnNestedCancelUnequip);
    }

    private void OnNestSurfaceInteractHand(Entity<DHRastarNestSurfaceComponent> ent, ref InteractHandEvent args)
    {
        if (CompOrNull<PullerComponent>(args.User)?.Pulling is not { } pulling)
            return;

        args.Handled = true;
        TryStartNesting(args.User, ent, pulling);
    }

    private void OnNestSurfaceCanDrop(Entity<DHRastarNestSurfaceComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled)
            return;

        args.CanDrop = CanNest(args.User, args.Dragged, ent, silent: true);
        args.Handled = true;
    }

    private void OnNestSurfaceDragDrop(Entity<DHRastarNestSurfaceComponent> ent, ref DragDropTargetEvent args)
    {
        args.Handled = true;
        TryStartNesting(args.User, ent, args.Dragged);
    }

    private bool TryStartNesting(EntityUid user, Entity<DHRastarNestSurfaceComponent> surface, EntityUid victim)
    {
        if (!CanNest(user, victim, surface, silent: false))
            return false;

        var doAfter = new DoAfterArgs(EntityManager, user, surface.Comp.DoAfter,
            new DHRastarNestDoAfterEvent(), surface, victim)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        _popup.PopupEntity(
            Loc.GetString("dh-rastar-nest-pin-self", ("target", Identity.Name(victim, EntityManager, user))),
            user, user);
        _popup.PopupEntity(
            Loc.GetString("dh-rastar-nest-pin-target", ("user", Identity.Name(user, EntityManager, victim))),
            user, victim, PopupType.MediumCaution);
        return true;
    }

    private bool CanNest(EntityUid user, EntityUid victim, Entity<DHRastarNestSurfaceComponent> surface, bool silent)
    {
        if (!HasComp<DHRastarComponent>(user) || HasComp<DHRastarMindComponent>(user) ||
            !_mobState.IsAlive(user) || HasComp<DHRastarNestedComponent>(user))
        {
            if (!silent)
                _popup.PopupEntity(Loc.GetString("dh-rastar-nest-failed-user"), surface, user);
            return false;
        }

        if (!HasComp<MobStateComponent>(victim) || HasComp<DHRastarComponent>(victim) ||
            HasComp<DHRastarNestedComponent>(victim) || !_mobState.IsAlive(victim))
        {
            if (!silent)
                _popup.PopupEntity(Loc.GetString("dh-rastar-nest-failed", ("target", Identity.Name(victim, EntityManager, user))),
                    surface, user);
            return false;
        }

        if (!_standing.IsDown(victim))
        {
            if (!silent)
                _popup.PopupEntity(
                    Loc.GetString("dh-rastar-nest-failed-resisting", ("target", Identity.Name(victim, EntityManager, user))),
                    victim, user, PopupType.MediumCaution);
            return false;
        }

        if (surface.Comp.NestEntity is { } existing && !TerminatingOrDeleted(existing))
        {
            if (!silent)
                _popup.PopupEntity(Loc.GetString("dh-rastar-nest-failed-occupied"), surface, user);
            return false;
        }

        return true;
    }

    private void OnNestDoAfter(Entity<DHRastarNestSurfaceComponent> ent, ref DHRastarNestDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } victim)
            return;

        if (!CanNest(args.User, victim, ent, silent: false))
            return;

        args.Handled = true;

        if (TryComp(victim, out PullableComponent? pullable))
            _pulling.TryStopPull(victim, pullable);

        var coords = Transform(ent).Coordinates;
        var nest = Spawn(ent.Comp.Nest, coords);
        _transform.SetCoordinates(nest, coords);

        // Offset slightly into the open face opposite the wall growth rotation.
        var rot = _transform.GetWorldRotation(ent);
        var offset = rot.ToWorldVec() * -0.35f;
        if (offset.LengthSquared() > 0.0001f)
            _transform.SetCoordinates(nest, coords.Offset(offset));

        ent.Comp.NestEntity = nest;
        Dirty(ent);

        var nestComp = EnsureComp<DHRastarNestComponent>(nest);
        nestComp.Surface = ent.Owner;
        nestComp.Nested = victim;
        Dirty(nest, nestComp);

        var nested = EnsureComp<DHRastarNestedComponent>(victim);
        nested.Nest = nest;
        Dirty(victim, nested);

        _transform.SetCoordinates(victim, Transform(nest).Coordinates);
        _transform.SetLocalRotation(victim, Angle.Zero);
        _standing.Stand(victim, force: true);
        _actionBlocker.UpdateCanMove(victim);

        _popup.PopupEntity(
            Loc.GetString("dh-rastar-nest-securing-self", ("target", Identity.Name(victim, EntityManager, args.User))),
            args.User, args.User);
        _popup.PopupEntity(
            Loc.GetString("dh-rastar-nest-securing-target", ("user", Identity.Name(args.User, EntityManager, victim))),
            args.User, victim, PopupType.MediumCaution);
    }

    private void OnNestSurfaceTerminating(Entity<DHRastarNestSurfaceComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.NestEntity is { } nest && !TerminatingOrDeleted(nest))
            QueueDel(nest);
    }

    private void OnNestRemoved(Entity<DHRastarNestComponent> ent, ref ComponentRemove args) =>
        DetachNested(ent.Owner, ent.Comp.Nested);

    private void OnNestTerminating(Entity<DHRastarNestComponent> ent, ref EntityTerminatingEvent args) =>
        DetachNested(ent.Owner, ent.Comp.Nested);

    private void OnNestGetVerbs(Entity<DHRastarNestComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Nested is null)
            return;
        if (!HasComp<DHRastarComponent>(args.User) || HasComp<DHRastarMindComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("dh-rastar-nest-unnest-verb"),
            Act = () => TryStartUnnest(user, ent),
        });
    }

    private void TryStartUnnest(EntityUid user, Entity<DHRastarNestComponent> nest)
    {
        if (nest.Comp.Nested is not { } nested)
            return;

        var doAfter = new DoAfterArgs(EntityManager, user, nest.Comp.UnnestDelay,
            new DHRastarUnnestDoAfterEvent(), nest.Owner, nest.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupEntity(
            Loc.GetString("dh-rastar-nest-unnest-start", ("target", Identity.Name(nested, EntityManager, user))),
            user, user);
    }

    private void OnUnnestDoAfter(Entity<DHRastarNestComponent> ent, ref DHRastarUnnestDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Nested is not { } nested)
            return;

        args.Handled = true;
        DetachNested(ent.Owner, nested);
        QueueDel(ent.Owner);
    }

    private void OnNestedStartup(Entity<DHRastarNestedComponent> ent, ref ComponentStartup args) =>
        _actionBlocker.UpdateCanMove(ent);

    private void OnNestedRemoved(Entity<DHRastarNestedComponent> ent, ref ComponentRemove args)
    {
        DetachNested(null, ent.Owner);
        _actionBlocker.UpdateCanMove(ent);

        if (HasComp<KnockedDownComponent>(ent) || _mobState.IsIncapacitated(ent))
            _standing.Down(ent, changeCollision: true);
    }

    private void OnNestedPreventCollide(Entity<DHRastarNestedComponent> ent, ref PreventCollideEvent args) =>
        args.Cancelled = true;

    private void OnNestedPullAttempt(Entity<DHRastarNestedComponent> ent, ref PullAttemptEvent args) =>
        args.Cancelled = true;

    private void OnNestedCancelInteract(Entity<DHRastarNestedComponent> ent, ref InteractionAttemptEvent args) =>
        args.Cancelled = true;

    private void OnNestedCancelMove(Entity<DHRastarNestedComponent> ent, ref UpdateCanMoveEvent args) =>
        args.Cancel();

    private void OnNestedCancelUse(Entity<DHRastarNestedComponent> ent, ref UseAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelThrow(Entity<DHRastarNestedComponent> ent, ref ThrowAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelPickup(Entity<DHRastarNestedComponent> ent, ref PickupAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelAttack(Entity<DHRastarNestedComponent> ent, ref AttackAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelDirection(Entity<DHRastarNestedComponent> ent, ref ChangeDirectionAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelDown(Entity<DHRastarNestedComponent> ent, ref DownAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelEquip(Entity<DHRastarNestedComponent> ent, ref IsEquippingAttemptEvent args) =>
        args.Cancel();

    private void OnNestedCancelUnequip(Entity<DHRastarNestedComponent> ent, ref IsUnequippingAttemptEvent args) =>
        args.Cancel();

    private void DetachNested(EntityUid? nest, EntityUid? nestedNullable)
    {
        if (nestedNullable is not { } nested || TerminatingOrDeleted(nested) ||
            !TryComp(nested, out TransformComponent? xform))
            return;

        if (TryComp(nested, out DHRastarNestedComponent? nestedComp))
        {
            nest ??= nestedComp.Nest;
            if (nestedComp.Detached)
                return;

            nestedComp.Detached = true;
            Dirty(nested, nestedComp);

            if (TryComp(nest, out DHRastarNestComponent? nestComp) &&
                nestComp.Surface is { } surface &&
                TryComp(surface, out DHRastarNestSurfaceComponent? surfaceComp) &&
                surfaceComp.NestEntity == nest)
            {
                surfaceComp.NestEntity = null;
                Dirty(surface, surfaceComp);
            }
        }

        var position = xform.LocalPosition;
        _transform.SetLocalPosition(nested, position + xform.LocalRotation.ToWorldVec() / 5f);
        _transform.AttachToGridOrMap(nested, xform);
        RemCompDeferred<DHRastarNestedComponent>(nested);
    }
}
