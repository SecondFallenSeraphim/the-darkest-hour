using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._DarkestHour.Clothing.ModularArmor;

/// <summary>
/// Жилетные пластины классов 1–3: без совпадающей целой пластины жилет не даёт броню (осада 2026-12-17).
/// </summary>
public sealed partial class DHVestPlateSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private DHModularArmorSystem _modular = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private static readonly ProtoId<ToolQualityPrototype> Welding = "Welding";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHVestPlateCarrierComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, DHVestPlateInsertDoAfterEvent>(OnInsertDoAfter);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, DHVestPlateRemoveDoAfterEvent>(OnRemoveDoAfter);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, GetVerbsEvent<EquipmentVerb>>(OnGetEquipmentVerbs);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, ExaminedEvent>(OnCarrierExamined);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, EntInsertedIntoContainerMessage>(OnPlateInserted);
        SubscribeLocalEvent<DHVestPlateCarrierComponent, EntRemovedFromContainerMessage>(OnPlateRemoved);

        SubscribeLocalEvent<DHArmorPlateComponent, AfterInteractEvent>(OnPlateAfterInteract);
        SubscribeLocalEvent<DHArmorPlateComponent, InteractUsingEvent>(OnPlateInteractUsing);
        SubscribeLocalEvent<DHArmorPlateComponent, DHArmorExtractBulletDoAfterEvent>(OnPlateExtractDoAfter);
        SubscribeLocalEvent<DHArmorPlateComponent, DHArmorPlateRepairDoAfterEvent>(OnPlateRepairDoAfter);
        SubscribeLocalEvent<DHArmorPlateComponent, ExaminedEvent>(OnPlateExamined);
    }

    public EntityUid? GetPlate(EntityUid vest)
    {
        return _container.TryGetContainer(vest, DHModularArmor.VestPlateContainerId, out var container) &&
               container is ContainerSlot { ContainedEntity: { } plate }
            ? plate
            : null;
    }

    /// <summary>
    /// Рабочий класс жилета: пластина своего класса и не разбита — её класс, иначе 0.
    /// </summary>
    public int EffectiveArmorClass(EntityUid vest, DHVestPlateCarrierComponent? carrier = null)
    {
        if (!Resolve(vest, ref carrier, logMissing: false))
            return 0;

        if (GetPlate(vest) is not { } plate ||
            !TryComp<DHArmorPlateComponent>(plate, out var plateComp) ||
            plateComp.Broken ||
            plateComp.PlateClass != carrier.RequiredPlateClass)
        {
            return 0;
        }

        return plateComp.PlateClass;
    }

    public bool TryGetPlate(EntityUid vest, out Entity<DHArmorPlateComponent> plate)
    {
        plate = default;
        if (GetPlate(vest) is not { } uid || !TryComp<DHArmorPlateComponent>(uid, out var comp))
            return false;

        plate = (uid, comp);
        return true;
    }

    private void OnMapInit(Entity<DHVestPlateCarrierComponent> ent, ref MapInitEvent args)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, DHModularArmor.VestPlateContainerId);
        if (_net.IsClient || slot.ContainedEntity != null || ent.Comp.StartingPlate is not { } proto)
            return;

        var plate = Spawn(proto, Transform(ent).Coordinates);
        if (!_container.Insert(plate, slot, force: true))
            QueueDel(plate);

        SyncPartArmor(ent);
    }

    private void OnPlateInserted(Entity<DHVestPlateCarrierComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == DHModularArmor.VestPlateContainerId)
            SyncPartArmor(ent);
    }

    private void OnPlateRemoved(Entity<DHVestPlateCarrierComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == DHModularArmor.VestPlateContainerId)
            SyncPartArmor(ent);
    }

    /// <summary>DHPartArmor.ArmorClass = эффективный класс (0 без пластины).</summary>
    public void SyncPartArmor(Entity<DHVestPlateCarrierComponent> ent)
    {
        if (!TryComp<DHPartArmorComponent>(ent, out var partArmor))
            return;

        var level = EffectiveArmorClass(ent, ent.Comp);
        if (partArmor.ArmorClass == level)
            return;

        partArmor.ArmorClass = level;
        Dirty(ent.Owner, partArmor);
    }

    private void OnInteractUsing(Entity<DHVestPlateCarrierComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Инструмент по жилету с пластиной: извлечение пуль / сварка пластины на месте.
        if (TryGetPlate(ent, out var seated))
        {
            if (seated.Comp.StuckBullets > 0 && _modular.IsExtractTool(args.Used))
            {
                var extract = new DoAfterArgs(EntityManager, args.User, 5f,
                    new DHArmorExtractBulletDoAfterEvent(), seated.Owner, target: seated.Owner, used: args.Used)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    NeedHand = true,
                };
                args.Handled = _doAfter.TryStartDoAfter(extract);
                return;
            }

            if (seated.Comp.StuckBullets > 0 && _tool.HasQuality(args.Used, Welding))
            {
                _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-block-repair",
                    ("count", seated.Comp.StuckBullets)), ent, args.User);
                args.Handled = true;
                return;
            }

            if (seated.Comp.Integrity < seated.Comp.MaxIntegrity &&
                _tool.UseTool(args.Used, args.User, seated.Owner, 4f, Welding,
                    new DHArmorPlateRepairDoAfterEvent(), fuel: 5f))
            {
                args.Handled = true;
                return;
            }
        }

        if (!TryComp<DHArmorPlateComponent>(args.Used, out var plate))
            return;

        args.Handled = true;
        TryStartInsert(ent, (args.Used, plate), args.User);
    }

    private void OnPlateAfterInteract(Entity<DHArmorPlateComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        // Пластину можно ставить в жилет в руках/на полу или на надетый жилет напарника.
        EntityUid? vest = null;
        if (TryComp<DHVestPlateCarrierComponent>(target, out _))
            vest = target;
        else if (_inventory.TryGetSlotEntity(target, "outerClothing", out var worn) &&
                 TryComp<DHVestPlateCarrierComponent>(worn, out _))
            vest = worn;

        if (vest is not { } vestUid || !TryComp<DHVestPlateCarrierComponent>(vestUid, out var carrier))
            return;

        args.Handled = true;
        TryStartInsert((vestUid, carrier), ent, args.User);
    }

    private void TryStartInsert(Entity<DHVestPlateCarrierComponent> vest, Entity<DHArmorPlateComponent> plate,
        EntityUid user)
    {
        if (GetPlate(vest) != null)
        {
            _popup.PopupClient(Loc.GetString("dh-vest-plate-slot-taken"), vest, user);
            return;
        }

        if (plate.Comp.PlateClass != vest.Comp.RequiredPlateClass)
        {
            _popup.PopupClient(Loc.GetString("dh-vest-plate-wrong-class",
                ("need", vest.Comp.RequiredPlateClass), ("have", plate.Comp.PlateClass)), vest, user);
            return;
        }

        if (plate.Comp.Broken)
        {
            _popup.PopupClient(Loc.GetString("dh-vest-plate-broken"), vest, user);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, vest.Comp.SwapTime,
            new DHVestPlateInsertDoAfterEvent(), vest, target: vest, used: plate)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnInsertDoAfter(Entity<DHVestPlateCarrierComponent> ent, ref DHVestPlateInsertDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used ||
            !TryComp<DHArmorPlateComponent>(used, out var plate) ||
            GetPlate(ent) != null ||
            plate.PlateClass != ent.Comp.RequiredPlateClass ||
            plate.Broken ||
            !_container.TryGetContainer(ent, DHModularArmor.VestPlateContainerId, out var container))
        {
            return;
        }

        args.Handled = true;
        if (_container.TryGetContainingContainer((used, null, null), out var current))
            _container.Remove(used, current, force: true);

        _container.Insert(used, container, force: true);
        _popup.PopupClient(Loc.GetString("dh-vest-plate-installed", ("plate", Name(used))), ent, args.User);
    }

    private void StartRemove(Entity<DHVestPlateCarrierComponent> ent, EntityUid user)
    {
        if (GetPlate(ent) is not { } plate)
            return;

        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.SwapTime,
            new DHVestPlateRemoveDoAfterEvent(), ent, target: ent, used: plate)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnRemoveDoAfter(Entity<DHVestPlateCarrierComponent> ent, ref DHVestPlateRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || GetPlate(ent) is not { } plate ||
            !_container.TryGetContainer(ent, DHModularArmor.VestPlateContainerId, out var container))
        {
            return;
        }

        args.Handled = true;
        _container.Remove(plate, container, force: true);
        _hands.PickupOrDrop(args.User, plate);
        _popup.PopupClient(Loc.GetString("dh-vest-plate-removed", ("plate", Name(plate))), ent, args.User);
    }

    private void OnGetVerbs(Entity<DHVestPlateCarrierComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || GetPlate(ent) is not { } plate)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("dh-vest-plate-verb-remove", ("plate", Name(plate))),
            Category = VerbCategory.Eject,
            Act = () => StartRemove(ent, args.User),
            Priority = -1,
        });
    }

    private void OnGetEquipmentVerbs(Entity<DHVestPlateCarrierComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || GetPlate(ent) is not { })
            return;

        var user = args.User;
        args.Verbs.Add(new EquipmentVerb
        {
            Text = Loc.GetString("dh-vest-plate-verb-remove-short"),
            Act = () => StartRemove(ent, user),
        });
    }

    private void OnCarrierExamined(Entity<DHVestPlateCarrierComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var level = EffectiveArmorClass(ent, ent.Comp);
        if (GetPlate(ent) is { } plate && TryComp<DHArmorPlateComponent>(plate, out var plateComp))
        {
            args.PushMarkup(Loc.GetString("dh-vest-plate-examine",
                ("level", level),
                ("required", ent.Comp.RequiredPlateClass),
                ("percent", (int) MathF.Round(plateComp.Integrity / MathF.Max(1f, plateComp.MaxIntegrity) * 100f))));
            if (plateComp.StuckBullets > 0)
            {
                args.PushMarkup(Loc.GetString("dh-armor-stuck-bullets-examine",
                    ("count", plateComp.StuckBullets)));
            }
        }
        else
        {
            args.PushMarkup(Loc.GetString("dh-vest-plate-examine-empty",
                ("required", ent.Comp.RequiredPlateClass)));
        }
    }

    private void OnPlateExamined(Entity<DHArmorPlateComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("dh-armor-plate-examine-class", ("level", ent.Comp.PlateClass)));
        args.PushMarkup(ent.Comp.Broken
            ? Loc.GetString("dh-armor-plate-examine-broken")
            : Loc.GetString("dh-armor-plate-examine-integrity",
                ("percent", (int) MathF.Round(ent.Comp.Integrity / MathF.Max(1f, ent.Comp.MaxIntegrity) * 100f))));
        if (ent.Comp.StuckBullets > 0)
        {
            args.PushMarkup(Loc.GetString("dh-armor-stuck-bullets-examine",
                ("count", ent.Comp.StuckBullets)));
        }
    }

    private void OnPlateInteractUsing(Entity<DHArmorPlateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.StuckBullets > 0 && _modular.IsExtractTool(args.Used))
        {
            var extract = new DoAfterArgs(EntityManager, args.User, 5f,
                new DHArmorExtractBulletDoAfterEvent(), ent, target: ent, used: args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            };
            args.Handled = _doAfter.TryStartDoAfter(extract);
            return;
        }

        if (ent.Comp.Integrity >= ent.Comp.MaxIntegrity)
            return;

        if (ent.Comp.StuckBullets > 0)
        {
            _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-block-repair",
                ("count", ent.Comp.StuckBullets)), ent, args.User);
            args.Handled = true;
            return;
        }

        if (_tool.UseTool(args.Used, args.User, ent, 4f, Welding, new DHArmorPlateRepairDoAfterEvent(), fuel: 5f))
            args.Handled = true;
    }

    private void OnPlateExtractDoAfter(Entity<DHArmorPlateComponent> ent, ref DHArmorExtractBulletDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.StuckBullets <= 0)
            return;

        args.Handled = true;
        var count = ent.Comp.StuckBullets;
        ent.Comp.StuckBullets = 0;
        Dirty(ent);
        _modular.DropExtractedBullets(args.User, count);
        _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-extracted", ("count", count)), ent, args.User);
    }

    private void OnPlateRepairDoAfter(Entity<DHArmorPlateComponent> ent, ref DHArmorPlateRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (ent.Comp.StuckBullets > 0)
        {
            _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-block-repair",
                ("count", ent.Comp.StuckBullets)), ent, args.User);
            return;
        }

        args.Handled = true;
        ent.Comp.Integrity = MathF.Min(ent.Comp.MaxIntegrity, ent.Comp.Integrity + ent.Comp.RepairAmount);
        Dirty(ent);

        // Жилет снова даёт класс, если пластина была разбита.
        if (_container.TryGetContainingContainer((ent.Owner, null, null), out var container) &&
            TryComp<DHVestPlateCarrierComponent>(container.Owner, out var carrier))
        {
            SyncPartArmor((container.Owner, carrier));
        }

        _popup.PopupClient(Loc.GetString("dh-armor-module-repaired"), ent, args.User);
    }
}
