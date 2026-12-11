using Content.Shared.Access.Components;
using Content.Shared.Body.Components;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Shared.Random;

namespace Content.Shared._DarkestHour.Medical.Blood;

/// <summary>
/// DarkestHour CMU-polish: группа крови при спавне (как CM-SS13), на жетонах/ID и при осмотре/сканере.
/// </summary>
public sealed partial class DHBloodTypeSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();

        // BloodstreamSystem already owns BloodstreamComponent+MapInitEvent (one subscription per
        // component+event). Use Startup so we still attach blood type after bloodstream exists.
        SubscribeLocalEvent<BloodstreamComponent, ComponentStartup>(OnBloodstreamStartup);
        SubscribeLocalEvent<DHBloodTypeComponent, MapInitEvent>(OnBloodTypeMapInit);
        SubscribeLocalEvent<DHBloodTypeComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<IdCardComponent, GotEquippedEvent>(OnIdEquipped);
    }

    private void OnBloodstreamStartup(Entity<BloodstreamComponent> ent, ref ComponentStartup args)
    {
        var blood = EnsureComp<DHBloodTypeComponent>(ent.Owner);
        if (string.IsNullOrEmpty(blood.BloodType))
        {
            blood.BloodType = DHBloodTypes.Pick(_random);
            Dirty(ent.Owner, blood);
        }

        TryStampWornId((ent.Owner, blood));
    }

    private void OnBloodTypeMapInit(Entity<DHBloodTypeComponent> ent, ref MapInitEvent args)
    {
        // Компонент мог быть добавлен вручную без Bloodstream (тесты / прототипы).
        if (!string.IsNullOrEmpty(ent.Comp.BloodType))
            return;

        ent.Comp.BloodType = DHBloodTypes.Pick(_random);
        Dirty(ent);
        TryStampWornId(ent);
    }

    private void OnExamined(Entity<DHBloodTypeComponent> ent, ref ExaminedEvent args)
    {
        if (string.IsNullOrEmpty(ent.Comp.BloodType) || !args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("dh-blood-type-examine", ("bloodtype", ent.Comp.BloodType)));
    }

    private void OnIdEquipped(Entity<IdCardComponent> card, ref GotEquippedEvent args)
    {
        if (args.Slot != "id" && args.Slot != "neck")
            return;

        if (!TryComp<DHBloodTypeComponent>(args.EquipTarget, out var blood) || string.IsNullOrEmpty(blood.BloodType))
            return;

        if (card.Comp.BloodType == blood.BloodType)
            return;

        card.Comp.BloodType = blood.BloodType;
        Dirty(card);
    }

    /// <summary>Проставить группу на уже надетых жетонах/ID.</summary>
    private void TryStampWornId(Entity<DHBloodTypeComponent> ent)
    {
        if (string.IsNullOrEmpty(ent.Comp.BloodType))
            return;

        if (_inventory.TryGetSlotEntity(ent.Owner, "id", out var id) && TryComp<IdCardComponent>(id, out var idComp))
        {
            idComp.BloodType = ent.Comp.BloodType;
            Dirty(id.Value, idComp);
        }

        // Жетоны часто в слоте neck (RMC dogtags).
        if (_inventory.TryGetSlotEntity(ent.Owner, "neck", out var neck) && TryComp<IdCardComponent>(neck, out var neckId))
        {
            neckId.BloodType = ent.Comp.BloodType;
            Dirty(neck.Value, neckId);
        }
    }

    public string? GetBloodType(EntityUid uid)
    {
        return TryComp<DHBloodTypeComponent>(uid, out var blood) && !string.IsNullOrEmpty(blood.BloodType)
            ? blood.BloodType
            : null;
    }
}
