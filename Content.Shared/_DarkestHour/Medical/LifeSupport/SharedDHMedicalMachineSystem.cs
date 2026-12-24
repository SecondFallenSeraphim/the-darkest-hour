using Content.Shared._DarkestHour.Medical.Trauma;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared._DarkestHour.Medical.LifeSupport;

/// <summary>
/// Подключение ИВЛ / жизнеобеспечения как у капельницы: перетащить аппарат на пациента или отключить кликом / глаголом.
/// </summary>
public abstract partial class SharedDHMedicalMachineSystem : EntitySystem
{
    [Dependency] protected SharedTransformSystem TransformSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHMedicalMachineComponent, CanDragEvent>(OnCanDrag);
        SubscribeLocalEvent<DHMedicalMachineComponent, CanDropDraggedEvent>(OnCanDropDragged);
        SubscribeLocalEvent<DHMedicalMachineComponent, DragDropDraggedEvent>(OnDragDropDragged);
        SubscribeLocalEvent<DHMedicalMachineComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<DHMedicalMachineComponent, GetVerbsEvent<AlternativeVerb>>(OnGetMachineVerbs);

        SubscribeLocalEvent<DHTraumaComponent, CanDropTargetEvent>(OnTraumaCanDropTarget);
        SubscribeLocalEvent<MobStateComponent, CanDropTargetEvent>(OnMobCanDropTarget);
    }

    private void OnCanDrag(Entity<DHMedicalMachineComponent> ent, ref CanDragEvent args)
    {
        args.Handled = true;
    }

    private void OnCanDropDragged(Entity<DHMedicalMachineComponent> ent, ref CanDropDraggedEvent args)
    {
        if (!IsAttachTarget(args.Target) || !InRange(ent, args.Target, ent.Comp.Range))
            return;

        args.Handled = true;
        args.CanDrop = true;
    }

    private void OnTraumaCanDropTarget(Entity<DHTraumaComponent> patient, ref CanDropTargetEvent args)
    {
        AllowDropOnPatient(patient.Owner, ref args);
    }

    private void OnMobCanDropTarget(Entity<MobStateComponent> patient, ref CanDropTargetEvent args)
    {
        // Без травм тоже можно (на всякий случай), если цель — моб.
        AllowDropOnPatient(patient.Owner, ref args);
    }

    private void AllowDropOnPatient(EntityUid patient, ref CanDropTargetEvent args)
    {
        if (!TryComp(args.Dragged, out DHMedicalMachineComponent? machine) ||
            !InRange(args.Dragged, patient, machine.Range))
        {
            return;
        }

        args.Handled = true;
        args.CanDrop = true;
    }

    private void OnDragDropDragged(Entity<DHMedicalMachineComponent> ent, ref DragDropDraggedEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Patient == null)
            TryAttach(ent, args.User, args.Target);
        else
            TryDetach(ent, args.User);
    }

    private void OnInteractHand(Entity<DHMedicalMachineComponent> ent, ref InteractHandEvent args)
    {
        if (ent.Comp.Patient == null)
            return;

        args.Handled = true;
        TryDetach(ent, args.User);
    }

    private void OnGetMachineVerbs(Entity<DHMedicalMachineComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (ent.Comp.Patient != null)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-machine-disconnect-verb"),
                Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
                Act = () => TryDetach(ent, user),
            });
            return;
        }

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("dh-machine-connect-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/plus.svg.192dpi.png")),
            Act = () => TryAttachNearest(ent, user),
        });
    }

    protected bool IsAttachTarget(EntityUid uid)
    {
        return HasComp<DHTraumaComponent>(uid) || HasComp<MobStateComponent>(uid);
    }

    protected bool InRange(EntityUid a, EntityUid b, float range)
    {
        return TransformSystem.InRange(Transform(a).Coordinates, Transform(b).Coordinates, range);
    }

    /// <summary>Подключить к указанному пациенту (drag-drop, как капельница).</summary>
    protected abstract void TryAttach(Entity<DHMedicalMachineComponent> machine, EntityUid user, EntityUid target);

    /// <summary>Подключить к ближайшему пациенту в радиусе (глагол, совместимость со старым UX).</summary>
    protected abstract void TryAttachNearest(Entity<DHMedicalMachineComponent> machine, EntityUid user);

    protected abstract void TryDetach(Entity<DHMedicalMachineComponent> machine, EntityUid? user);
}
