using System.Diagnostics.CodeAnalysis;
using Content.Shared.Actions;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
using Content.Shared._DarkestHour.Medical.Surgery;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._DarkestHour.Clothing.ModularArmor;

/// <summary>
/// Модульная броня: слоты модулей, установка и снятие (с задержкой; тяжёлые без стойки — долго), скорость, спецсистема
/// (оружие, хранилище; автоаптечка — на сервере), ремонт сваркой. Защита по частям тела — на сервере.
/// </summary>
public sealed partial class DHModularArmorSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private Content.Shared._DarkestHour.Squads.DHOrdersSystem _orders = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    private static readonly ProtoId<ToolQualityPrototype> Welding = "Welding";
    private static readonly ProtoId<ToolQualityPrototype> Cutting = "Cutting";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHModularArmorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DHModularArmorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<DHModularArmorComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<DHModularArmorComponent, GetVerbsEvent<EquipmentVerb>>(OnGetEquipmentVerbs);
        SubscribeLocalEvent<DHModularArmorComponent, DHArmorModuleInsertDoAfterEvent>(OnInsertDoAfter);
        SubscribeLocalEvent<DHModularArmorComponent, DHArmorModuleRemoveDoAfterEvent>(OnRemoveDoAfter);
        SubscribeLocalEvent<DHModularArmorComponent, InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnRefreshSpeed);
        SubscribeLocalEvent<DHModularArmorComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<DHModularArmorComponent, DHArmorSpecialActionEvent>(OnSpecialAction);
        SubscribeLocalEvent<DHModularArmorComponent, ClothingGotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<DHModularArmorComponent, ClothingGotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<DHModularArmorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DHModularArmorComponent, EntInsertedIntoContainerMessage>(OnContentsChanged);
        SubscribeLocalEvent<DHModularArmorComponent, EntRemovedFromContainerMessage>(OnContentsRemoved);

        SubscribeLocalEvent<DHArmorModuleComponent, AfterInteractEvent>(OnModuleAfterInteract);
        SubscribeLocalEvent<DHArmorModuleComponent, InteractUsingEvent>(OnModuleInteractUsing);
        SubscribeLocalEvent<DHArmorModuleComponent, DHArmorModuleRepairDoAfterEvent>(OnRepairDoAfter);
        SubscribeLocalEvent<DHArmorModuleComponent, DHArmorExtractBulletDoAfterEvent>(OnModuleExtractDoAfter);
        SubscribeLocalEvent<DHArmorModuleComponent, ExaminedEvent>(OnModuleExamined);
        SubscribeLocalEvent<DHPartArmorComponent, ExaminedEvent>(OnPartArmorExamined);

        SubscribeLocalEvent<DHArmorSpecialComponent, MapInitEvent>(OnSpecialMapInit);
        SubscribeLocalEvent<DHArmorSpecialComponent, ComponentShutdown>(OnSpecialShutdown);
        SubscribeLocalEvent<DHArmorSpecialComponent, AccessibleOverrideEvent>(OnSpecialAccessible);
    }

    #region Корпус и модули

    private void OnMapInit(Entity<DHModularArmorComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.SpecialActionEntity, ent.Comp.SpecialAction);
        if (TryComp<DHExoskeletonComponent>(ent, out var exoskeleton) && exoskeleton.SpecialSlots >= 2)
            _actions.AddAction(ent, ref ent.Comp.SpecialAction2Entity, ent.Comp.SpecialAction2);

        foreach (var slot in DHModularArmor.Slots)
        {
            var container = _container.EnsureContainer<ContainerSlot>(ent, DHModularArmor.ContainerId(slot));
            if (_net.IsClient || container.ContainedEntity != null ||
                !ent.Comp.StartingModules.TryGetValue(slot, out var proto))
            {
                continue;
            }

            var module = Spawn(proto, Transform(ent).Coordinates);
            if (!_container.Insert(module, container, force: true))
                QueueDel(module);
        }

        Dirty(ent);
    }

    public EntityUid? GetModule(EntityUid suit, DHArmorSlot slot)
    {
        return _container.TryGetContainer(suit, DHModularArmor.ContainerId(slot), out var container) &&
               container is ContainerSlot { ContainedEntity: { } module }
            ? module
            : null;
    }

    public IEnumerable<(DHArmorSlot Slot, EntityUid Module, DHArmorModuleComponent? Comp)> GetModules(EntityUid suit)
    {
        foreach (var slot in DHModularArmor.Slots)
        {
            if (GetModule(suit, slot) is { } module)
                yield return (slot, module, CompOrNull<DHArmorModuleComponent>(module));
        }
    }

    /// <summary>Спецсистемы в обоих слотах.</summary>
    public IEnumerable<EntityUid> GetSpecials(EntityUid suit)
    {
        foreach (var slot in DHModularArmor.SpecialSlots)
        {
            if (GetModule(suit, slot) is { } module)
                yield return module;
        }
    }

    /// <summary>Стоит ли модуль в одном из слотов спецсистем этого корпуса.</summary>
    public bool IsSpecialOf(EntityUid suit, EntityUid module)
    {
        foreach (var special in GetSpecials(suit))
        {
            if (special == module)
                return true;
        }

        return false;
    }

    /// <summary>Кто носит корпус (null — лежит или в руках).</summary>
    public EntityUid? GetWearer(EntityUid suit)
    {
        if (!_container.TryGetContainingContainer((suit, null, null), out var container))
            return null;

        return _inventory.TryGetSlotEntity(container.Owner, "outerClothing", out var worn) && worn == suit
            ? container.Owner
            : null;
    }

    private bool NearRack(EntityUid suit, EntityUid user)
    {
        foreach (var rack in _lookup.GetEntitiesInRange<DHArmorRackComponent>(Transform(user).Coordinates, 2.5f))
        {
            return true;
        }

        return false;
    }

    private bool CanSwap(Entity<DHModularArmorComponent> ent, DHArmorModuleComponent module, EntityUid user,
        [NotNullWhen(false)] out string? reason)
    {
        if (module.Faction != string.Empty && module.Faction != ent.Comp.Faction)
        {
            reason = Loc.GetString("dh-armor-module-wrong-faction");
            return false;
        }

        if (TryComp<DHExoskeletonComponent>(ent, out var exo))
        {
            if (DHModularArmor.IsSpecial(module.Slot) && !exo.Special)
            {
                reason = Loc.GetString("dh-exo-no-special");
                return false;
            }

            if (!DHModularArmor.IsSpecial(module.Slot) && !exo.Plates.Contains(module.Class))
            {
                reason = Loc.GetString("dh-exo-wrong-plate",
                    ("plate", Loc.GetString("dh-armor-class-" + module.Class.ToString().ToLowerInvariant())),
                    ("exo", Loc.GetString("dh-exo-class-" + exo.Class.ToString().ToLowerInvariant())));
                return false;
            }
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// Задержка установки/снятия. Тяжёлые модули (решение автора 2026-11-18) ставятся и без стойки, но долго; у стойки
    /// обслуживания — быстро.
    /// </summary>
    private float SwapTime(Entity<DHModularArmorComponent> ent, DHArmorModuleComponent module, EntityUid user)
    {
        var time = module.Class == DHArmorClass.Heavy && !NearRack(ent, user)
            ? ent.Comp.HeavyFieldSwapTime
            : ent.Comp.SwapTime.TryGetValue(module.Class, out var t) ? t : 4f;

        // Ранец пластин на спине (решение автора 2026-12-03): запасные пластины под рукой — меняются быстрее.
        if (_inventory.TryGetSlotEntity(user, "back", out var back) &&
            TryComp<DHArmorModulePackComponent>(back, out var pack))
        {
            time *= pack.SwapMultiplier;
        }

        return time;
    }

    private void TryStartInsert(Entity<DHModularArmorComponent> ent, Entity<DHArmorModuleComponent> module, EntityUid user)
    {
        var slot = module.Comp.Slot;
        // Первый слот спецсистемы занят — во второй, если он есть (ЭМБ-5).
        if (slot == DHArmorSlot.Special && GetModule(ent, slot) != null &&
            TryComp<DHExoskeletonComponent>(ent, out var exo) && exo.SpecialSlots >= 2 &&
            GetModule(ent, DHArmorSlot.Special2) == null)
        {
            slot = DHArmorSlot.Special2;
        }

        if (GetModule(ent, slot) != null)
        {
            _popup.PopupClient(Loc.GetString("dh-armor-module-slot-taken"), ent, user);
            return;
        }

        if (!CanSwap(ent, module.Comp, user, out var reason))
        {
            _popup.PopupClient(reason, ent, user);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, SwapTime(ent, module.Comp, user),
            new DHArmorModuleInsertDoAfterEvent(slot), ent, target: ent, used: module)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnInteractUsing(Entity<DHModularArmorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Инструмент по корпусу: извлечение пуль / сварка модулей, пока они стоят в слотах.
        if (IsExtractTool(args.Used) || _tool.HasQuality(args.Used, Welding))
        {
            foreach (var slot in DHModularArmor.Slots)
            {
                if (DHModularArmor.IsSpecial(slot) || GetModule(ent, slot) is not { } moduleUid ||
                    !TryComp<DHArmorModuleComponent>(moduleUid, out var moduleComp))
                {
                    continue;
                }

                if (moduleComp.StuckBullets > 0 && IsExtractTool(args.Used))
                {
                    var extract = new DoAfterArgs(EntityManager, args.User, 5f,
                        new DHArmorExtractBulletDoAfterEvent(), moduleUid, target: moduleUid, used: args.Used)
                    {
                        BreakOnMove = true,
                        BreakOnDamage = true,
                        NeedHand = true,
                    };
                    args.Handled = _doAfter.TryStartDoAfter(extract);
                    return;
                }

                if (moduleComp.StuckBullets > 0 && _tool.HasQuality(args.Used, Welding))
                {
                    _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-block-repair",
                        ("count", moduleComp.StuckBullets)), ent, args.User);
                    args.Handled = true;
                    return;
                }

                if (moduleComp.Integrity < moduleComp.MaxIntegrity && moduleComp.StuckBullets <= 0 &&
                    _tool.UseTool(args.Used, args.User, moduleUid, 4f, Welding,
                        new DHArmorModuleRepairDoAfterEvent(), fuel: 5f))
                {
                    args.Handled = true;
                    return;
                }
            }
        }

        if (!TryComp<DHArmorModuleComponent>(args.Used, out var module))
            return;

        args.Handled = true;
        TryStartInsert(ent, (args.Used, module), args.User);
    }

    /// <summary>Модуль можно ставить, щёлкнув по себе или напарнику в этой броне.</summary>
    private void OnModuleAfterInteract(Entity<DHArmorModuleComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!_inventory.TryGetSlotEntity(target, "outerClothing", out var suit) ||
            !TryComp<DHModularArmorComponent>(suit, out var armor))
        {
            return;
        }

        args.Handled = true;
        TryStartInsert((suit.Value, armor), ent, args.User);
    }

    private void OnInsertDoAfter(Entity<DHModularArmorComponent> ent, ref DHArmorModuleInsertDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used ||
            !TryComp<DHArmorModuleComponent>(used, out var module) ||
            !_container.TryGetContainer(ent, DHModularArmor.ContainerId(args.Slot), out var container) ||
            GetModule(ent, args.Slot) != null ||
            !CanSwap(ent, module, args.User, out _))
        {
            return;
        }

        args.Handled = true;
        if (_container.TryGetContainingContainer((used, null, null), out var current))
            _container.Remove(used, current, force: true);
        _container.Insert(used, container, force: true);
        _popup.PopupClient(Loc.GetString("dh-armor-module-installed", ("module", Name(used))), ent, args.User);
    }

    private void StartRemove(Entity<DHModularArmorComponent> ent, DHArmorSlot slot, EntityUid user)
    {
        if (GetModule(ent, slot) is not { } module)
            return;

        if (TryComp<DHArmorModuleComponent>(module, out var comp) && !CanSwap(ent, comp, user, out var reason))
        {
            _popup.PopupClient(reason, ent, user);
            return;
        }

        var time = comp != null ? SwapTime(ent, comp, user) : 3f;
        var doAfter = new DoAfterArgs(EntityManager, user, time, new DHArmorModuleRemoveDoAfterEvent(slot), ent,
            target: ent, used: module)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnRemoveDoAfter(Entity<DHModularArmorComponent> ent, ref DHArmorModuleRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || GetModule(ent, args.Slot) is not { } module ||
            !_container.TryGetContainer(ent, DHModularArmor.ContainerId(args.Slot), out var container))
        {
            return;
        }

        args.Handled = true;
        RetractWeapon(module);
        _container.Remove(module, container, force: true);
        _hands.PickupOrDrop(args.User, module);
    }

    private void AddRemoveVerbs(Entity<DHModularArmorComponent> ent, EntityUid user, SortedSet<Verb> verbs)
    {
        foreach (var (slot, module, _) in GetModules(ent))
        {
            var s = slot;
            verbs.Add(new Verb
            {
                Text = Loc.GetString("dh-armor-verb-remove", ("module", Name(module))),
                Category = VerbCategory.Eject,
                Act = () => StartRemove(ent, s, user),
                Priority = -1,
            });
        }
    }

    private void OnGetVerbs(Entity<DHModularArmorComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        AddRemoveVerbs(ent, args.User, args.Verbs);
    }

    private void OnGetEquipmentVerbs(Entity<DHModularArmorComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        foreach (var (slot, module, _) in GetModules(ent))
        {
            var s = slot;
            var user = args.User;
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("dh-armor-verb-remove", ("module", Name(module))),
                Act = () => StartRemove(ent, s, user),
            });
        }
    }

    private void OnContentsChanged(Entity<DHModularArmorComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        Refresh(ent);
        if (GetWearer(ent) is { } wearer)
            RefreshCovers(ent, wearer);

        // Ком-модуль в слоте спецсистемы надетой брони — приказы носителю (план осады п. 26).
        if (args.Container.ID == DHModularArmor.ContainerId(DHArmorSlot.Special) ||
            args.Container.ID == DHModularArmor.ContainerId(DHArmorSlot.Special2))
        {
            _orders.Sync(args.Entity, GetWearer(ent));
        }
    }

    private void OnContentsRemoved(Entity<DHModularArmorComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        Refresh(ent);
        if (GetWearer(ent) is { } wearer)
            RefreshCovers(ent, wearer);

        _orders.Sync(args.Entity, null);
        if (TryComp<DHArmorSpecialComponent>(args.Entity, out var special))
            SetLifeSupport((args.Entity, special), false);
    }

    /// <summary>Модули поменялись: скорость и внешний вид носителя.</summary>
    public void Refresh(EntityUid suit)
    {
        _item.VisualsChanged(suit);
        if (GetWearer(suit) is { } wearer)
            _movement.RefreshMovementSpeedModifiers(wearer);
    }

    private void OnRefreshSpeed(Entity<DHModularArmorComponent> ent, ref InventoryRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
    {
        // Экзоскелет несёт пластины сам: скорость задаёт только его класс.
        if (TryComp<DHExoskeletonComponent>(ent, out var exo))
        {
            args.Args.ModifySpeed(exo.Speed, exo.Speed);
            return;
        }

        var speed = 1f;
        foreach (var (_, _, module) in GetModules(ent))
        {
            if (module != null)
                speed *= module.Speed;
        }

        args.Args.ModifySpeed(speed, speed);
    }

    private void OnExamined(Entity<DHModularArmorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("dh-armor-comment-suit"));

        using (args.PushGroup(nameof(DHModularArmorComponent)))
        {
            if (TryComp<DHExoskeletonComponent>(ent, out var exo))
            {
                var plates = new List<string>();
                foreach (var plate in exo.Plates)
                {
                    plates.Add(Loc.GetString("dh-armor-class-" + plate.ToString().ToLowerInvariant()));
                }

                args.PushMarkup(Loc.GetString("dh-exo-examine",
                    ("exo", Loc.GetString("dh-exo-class-" + exo.Class.ToString().ToLowerInvariant())),
                    ("plates", string.Join(", ", plates)),
                    ("speed", MathF.Abs(exo.Speed - 1f) < 0.005f
                        ? Loc.GetString("dh-exo-speed-same")
                        : ((int) MathF.Round((exo.Speed - 1f) * 100f)).ToString("+0;-0") + "%"),
                    ("load", (int) MathF.Round((1f - exo.LoadFactor) * 100f)),
                    ("melee", (int) MathF.Round((exo.MeleeMultiplier - 1f) * 100f)),
                    ("blunt", (int) MathF.Round(exo.MeleeBluntBonus))));
            }

            var any = false;
            foreach (var (slot, module, comp) in GetModules(ent))
            {
                any = true;
                if (comp == null || DHModularArmor.IsSpecial(slot))
                {
                    args.PushMarkup(Loc.GetString("dh-armor-examine-special", ("module", Name(module))));
                    if (TryComp<DHArmorSpecialComponent>(module, out var special))
                        PushSpecialStatus((module, special), ref args);
                    continue;
                }

                args.PushMarkup(Loc.GetString("dh-armor-examine-module", ("module", Name(module)),
                    ("percent", (int) MathF.Round(comp.Integrity / MathF.Max(1f, comp.MaxIntegrity) * 100f))));
                if (comp.StuckBullets > 0)
                {
                    args.PushMarkup(Loc.GetString("dh-armor-stuck-bullets-examine",
                        ("count", comp.StuckBullets)));
                }
            }

            if (!any)
                args.PushMarkup(Loc.GetString("dh-armor-examine-empty"));
        }
    }

    #endregion

    #region Модуль: осмотр и ремонт

    private void OnPartArmorExamined(Entity<DHPartArmorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.MaxClass() <= 0)
            return;

        args.PushMarkup(Loc.GetString("dh-armor-comment-part", ("level", ent.Comp.MaxClass())));
        args.PushMarkup(Loc.GetString("dh-armor-part-examine-class", ("level", ent.Comp.MaxClass())));
    }

    private void OnModuleExamined(Entity<DHArmorModuleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (DHModularArmor.IsSpecial(ent.Comp.Slot))
        {
            if (TryComp<DHArmorSpecialComponent>(ent, out var special))
                PushSpecialStatus((ent, special), ref args);
            return;
        }

        var commentKey = "dh-armor-comment-" + ent.Comp.Class.ToString().ToLowerInvariant();
        if (Loc.TryGetString(commentKey, out var comment))
            args.PushMarkup(comment);
        else
            args.PushMarkup(Loc.GetString("dh-armor-comment-generic"));

        args.PushMarkup(Loc.GetString("dh-armor-module-examine-class",
            ("class", Loc.GetString("dh-armor-class-" + ent.Comp.Class.ToString().ToLowerInvariant())),
            ("level", DHModularArmor.Level(ent.Comp.Class))));
        args.PushMarkup(ent.Comp.Broken
            ? Loc.GetString("dh-armor-module-examine-broken")
            : Loc.GetString("dh-armor-module-examine-integrity",
                ("percent", (int) MathF.Round(ent.Comp.Integrity / MathF.Max(1f, ent.Comp.MaxIntegrity) * 100f))));
        if (ent.Comp.StuckBullets > 0)
        {
            args.PushMarkup(Loc.GetString("dh-armor-stuck-bullets-examine",
                ("count", ent.Comp.StuckBullets)));
        }
    }

    /// <summary>
    /// Спецсистема лежит в слоте корпуса, а не прямо в инвентаре носителя — для движка она «недоступна», и окно
    /// хранилища сразу закрылось бы. Носитель корпуса до своей спецсистемы дотягивается.
    /// </summary>
    private void OnSpecialAccessible(Entity<DHArmorSpecialComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Target != ent.Owner ||
            !_container.TryGetContainingContainer((ent.Owner, null, null), out var container) ||
            container.ID != DHModularArmor.ContainerId(DHArmorSlot.Special) &&
            container.ID != DHModularArmor.ContainerId(DHArmorSlot.Special2) ||
            GetWearer(container.Owner) != args.User)
        {
            return;
        }

        args.Handled = true;
        args.Accessible = true;
    }

    /// <summary>Что внутри спецсистемы и готова ли она: лекарство автоаптечки, вещи в хранилище, встроенное оружие.</summary>
    private void PushSpecialStatus(Entity<DHArmorSpecialComponent> ent, ref ExaminedEvent args)
    {
        switch (ent.Comp.Kind)
        {
            case DHArmorSpecialKind.AutoMed:
            {
                if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution))
                    break;

                var doses = (int) MathF.Floor(solution.Volume.Float() / MathF.Max(1f, ent.Comp.Dose));
                args.PushMarkup(Loc.GetString("dh-armor-automed-examine-volume",
                    ("volume", solution.Volume.Int()), ("max", solution.MaxVolume.Int()), ("doses", doses)));

                foreach (var reagent in solution.Contents)
                {
                    var name = _proto.TryIndex<ReagentPrototype>(reagent.Reagent.Prototype, out var proto)
                        ? proto.LocalizedName
                        : reagent.Reagent.Prototype.ToString();
                    args.PushMarkup(Loc.GetString("dh-armor-automed-examine-reagent",
                        ("reagent", name), ("amount", reagent.Quantity.Int())));
                }

                var left = ent.Comp.NextUse - _timing.CurTime;
                args.PushMarkup(doses == 0
                    ? Loc.GetString("dh-armor-automed-examine-empty")
                    : left > TimeSpan.Zero
                        ? Loc.GetString("dh-armor-automed-examine-cooldown", ("seconds", (int) MathF.Ceiling((float) left.TotalSeconds)))
                        : Loc.GetString("dh-armor-automed-examine-ready", ("threshold", (int) ent.Comp.Threshold)));
                break;
            }
            case DHArmorSpecialKind.Storage:
            {
                if (_container.TryGetContainer(ent.Owner, "storagebase", out var storage))
                    args.PushMarkup(Loc.GetString("dh-armor-storage-examine", ("count", storage.ContainedEntities.Count)));
                break;
            }
            case DHArmorSpecialKind.Shield:
            {
                if (!TryComp<DHInfantryShieldComponent>(ent, out var shield))
                    break;

                args.PushMarkup(shield.Burned
                    ? Loc.GetString("dh-infantry-shield-examine-burned")
                    : Loc.GetString("dh-infantry-shield-examine", ("charges", shield.Charges), ("max", shield.MaxCharges),
                        ("integrity", (int) MathF.Ceiling(shield.EmitterIntegrity / shield.EmitterMaxIntegrity * 100f))));
                break;
            }
            case DHArmorSpecialKind.LifeSupport:
            case DHArmorSpecialKind.Camo:
            {
                var seconds = (int) MathF.Ceiling(ent.Comp.Reserve);
                var key = ent.Comp.Kind == DHArmorSpecialKind.Camo ? "dh-armor-camo" : "dh-armor-lifesupport";
                args.PushMarkup(Loc.GetString(ent.Comp.Active
                        ? key + "-examine-on"
                        : key + "-examine-off",
                    ("minutes", seconds / 60), ("seconds", seconds % 60),
                    ("percent", (int) (100f * ent.Comp.Reserve / MathF.Max(1f, ent.Comp.MaxReserve)))));
                break;
            }
            case DHArmorSpecialKind.Weapon:
            {
                if (ent.Comp.WeaponEntity is { } weapon && Exists(weapon))
                {
                    args.PushMarkup(_container.TryGetContainer(ent.Owner, ent.Comp.WeaponContainer, out var slot) &&
                                    slot.Contains(weapon)
                        ? Loc.GetString("dh-armor-weapon-examine-stowed", ("weapon", Name(weapon)))
                        : Loc.GetString("dh-armor-weapon-examine-out", ("weapon", Name(weapon))));
                }
                break;
            }
        }
    }

    private void OnModuleInteractUsing(Entity<DHArmorModuleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || DHModularArmor.IsSpecial(ent.Comp.Slot))
            return;

        // Сначала извлечь застрявшие пули (этап ремонта), потом варить.
        if (ent.Comp.StuckBullets > 0 && IsExtractTool(args.Used))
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

        if (_tool.UseTool(args.Used, args.User, ent, 4f, Welding, new DHArmorModuleRepairDoAfterEvent(), fuel: 5f))
            args.Handled = true;
    }

    private void OnRepairDoAfter(Entity<DHArmorModuleComponent> ent, ref DHArmorModuleRepairDoAfterEvent args)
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
        _popup.PopupClient(Loc.GetString("dh-armor-module-repaired"), ent, args.User);
    }

    private void OnModuleExtractDoAfter(Entity<DHArmorModuleComponent> ent, ref DHArmorExtractBulletDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.StuckBullets <= 0)
            return;

        args.Handled = true;
        var count = ent.Comp.StuckBullets;
        ent.Comp.StuckBullets = 0;
        Dirty(ent);
        DropExtractedBullets(args.User, count);
        _popup.PopupClient(Loc.GetString("dh-armor-stuck-bullets-extracted", ("count", count)), ent, args.User);
    }

    /// <summary>Гемостат или режущий инструмент — как шаг извлечения осколков в хирургии.</summary>
    public bool IsExtractTool(EntityUid tool)
    {
        if (TryComp<DHSurgicalToolComponent>(tool, out var surgical) &&
            surgical.Kind is DHSurgicalToolKind.Hemostat or DHSurgicalToolKind.MicroForceps)
        {
            return true;
        }

        return _tool.HasQuality(tool, Cutting);
    }

    /// <summary>Выдать хирургу/ремонтнику извлечённые пули предметами.</summary>
    public void DropExtractedBullets(EntityUid user, int count)
    {
        if (_net.IsClient || count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var bullet = Spawn(DHModularArmor.ExtractedBulletProto, Transform(user).Coordinates);
            _hands.PickupOrDrop(user, bullet);
        }
    }

    #endregion

    #region Спецсистема

    private void OnSpecialMapInit(Entity<DHArmorSpecialComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Kind != DHArmorSpecialKind.Weapon || ent.Comp.Weapon == null)
            return;

        var slot = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.WeaponContainer);
        if (_net.IsClient || ent.Comp.WeaponEntity != null)
            return;

        var weapon = Spawn(ent.Comp.Weapon.Value, Transform(ent).Coordinates);
        EnsureComp<DHArmorWeaponItemComponent>(weapon).Module = ent;
        _container.Insert(weapon, slot, force: true);
        ent.Comp.WeaponEntity = weapon;
        Dirty(ent);
    }

    private void OnSpecialShutdown(Entity<DHArmorSpecialComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer && ent.Comp.WeaponEntity is { } weapon && !TerminatingOrDeleted(weapon))
            QueueDel(weapon);
    }

    private void OnGetActions(Entity<DHModularArmorComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags is not { } slots || (slots & SlotFlags.OUTERCLOTHING) == 0)
            return;

        if (GetModule(ent, DHArmorSlot.Special) != null)
            args.AddAction(ent.Comp.SpecialActionEntity);
        if (GetModule(ent, DHArmorSlot.Special2) != null && ent.Comp.SpecialAction2Entity != null)
            args.AddAction(ent.Comp.SpecialAction2Entity);
    }

    private void OnSpecialAction(Entity<DHModularArmorComponent> ent, ref DHArmorSpecialActionEvent args)
    {
        if (args.Handled || GetModule(ent, args.Slot) is not { } module ||
            !TryComp<DHArmorSpecialComponent>(module, out var special))
        {
            return;
        }

        args.Handled = true;
        var user = args.Performer;

        switch (special.Kind)
        {
            case DHArmorSpecialKind.Storage:
                if (_net.IsServer)
                    _storage.OpenStorageUI(module, user, silent: false);
                break;
            case DHArmorSpecialKind.Weapon:
                ToggleWeapon((module, special), user);
                break;
            case DHArmorSpecialKind.AutoMed:
                _popup.PopupClient(Loc.GetString("dh-armor-automed-status"), user, user);
                break;
            case DHArmorSpecialKind.Comms:
                _popup.PopupClient(Loc.GetString("dh-armor-comms-status"), user, user);
                break;
            case DHArmorSpecialKind.LifeSupport:
            case DHArmorSpecialKind.Camo:
                ToggleLifeSupport((module, special), user);
                break;
            case DHArmorSpecialKind.Shield:
                _popup.PopupClient(Loc.GetString("dh-infantry-shield-status"), user, user);
                break;
        }
    }

    /// <summary>
    /// Жизнеобеспечение МБ-4КП и модуль маскировки: включить (если есть запас) или выключить. Расход и действие — на
    /// сервере (DHLifeSupportSystem, DHCamoModuleSystem).
    /// </summary>
    private void ToggleLifeSupport(Entity<DHArmorSpecialComponent> module, EntityUid user)
    {
        var key = module.Comp.Kind == DHArmorSpecialKind.Camo ? "dh-armor-camo" : "dh-armor-lifesupport";
        if (!module.Comp.Active && module.Comp.Reserve <= 0f)
        {
            _popup.PopupClient(Loc.GetString(key + "-empty"), user, user);
            return;
        }

        SetLifeSupport(module, !module.Comp.Active);
        _popup.PopupClient(Loc.GetString(module.Comp.Active ? key + "-on" : key + "-off"), user, user);
    }

    public void SetLifeSupport(Entity<DHArmorSpecialComponent> module, bool active)
    {
        if (module.Comp.Active == active)
            return;

        module.Comp.Active = active;
        Dirty(module);
    }

    private void ToggleWeapon(Entity<DHArmorSpecialComponent> module, EntityUid user)
    {
        if (_net.IsClient || module.Comp.WeaponEntity is not { } weapon || TerminatingOrDeleted(weapon) ||
            !_container.TryGetContainer(module, module.Comp.WeaponContainer, out var slot))
        {
            return;
        }

        if (slot.Contains(weapon))
        {
            _container.Remove(weapon, slot, force: true);
            if (!_hands.TryPickupAnyHand(user, weapon, checkActionBlocker: false))
            {
                _container.Insert(weapon, slot, force: true);
                _popup.PopupEntity(Loc.GetString("dh-suit-weapon-no-hand"), user, user);
            }

            return;
        }

        RetractWeapon(module);
    }

    /// <summary>Убирает встроенное оружие спецсистемы обратно в модуль.</summary>
    public void RetractWeapon(EntityUid module)
    {
        if (_net.IsClient || !TryComp<DHArmorSpecialComponent>(module, out var special) ||
            special.WeaponEntity is not { } weapon || TerminatingOrDeleted(weapon) ||
            !_container.TryGetContainer(module, special.WeaponContainer, out var slot) ||
            slot.Contains(weapon))
        {
            return;
        }

        if (_container.TryGetContainingContainer((weapon, null, null), out var current))
            _container.Remove(weapon, current, force: true);
        _container.Insert(weapon, slot, force: true);
    }

    private void OnEquipped(Entity<DHModularArmorComponent> ent, ref ClothingGotEquippedEvent args)
    {
        RefreshCovers(ent, args.Wearer);
        foreach (var module in GetSpecials(ent))
        {
            _orders.Sync(module, GetWearer(ent));
        }
    }

    /// <summary>
    /// Модули рук и ног надетого корпуса занимают слоты правой/левой руки и ноги (по одному модулю на слот); нет
    /// модуля — слот свободен. Что было в слоте — снимается в руки или под ноги.
    /// </summary>
    private void RefreshCovers(Entity<DHModularArmorComponent> ent, EntityUid? wearer)
    {
        if (_net.IsClient)
            return;

        foreach (var slot in DHModularArmor.Slots)
        {
            if (DHModularArmor.InventorySlot(slot) is not { } inventorySlot)
                continue;

            var wanted = wearer != null && GetModule(ent, slot) != null &&
                         ent.Comp.Covers.TryGetValue(slot, out _);
            var current = ent.Comp.CoverEntities.TryGetValue(slot, out var cover) && !TerminatingOrDeleted(cover)
                ? cover
                : (EntityUid?) null;

            if (!wanted)
            {
                if (current is { } stale)
                    QueueDel(stale);
                ent.Comp.CoverEntities.Remove(slot);
                continue;
            }

            if (current != null)
                continue;

            if (EquipCover(ent, wearer!.Value, inventorySlot, ent.Comp.Covers[slot], slot) is { } equipped)
                ent.Comp.CoverEntities[slot] = equipped;
        }
    }

    private EntityUid? EquipCover(Entity<DHModularArmorComponent> suit, EntityUid wearer, string inventorySlot,
        EntProtoId proto, DHArmorSlot slot)
    {
        if (!_inventory.HasSlot(wearer, inventorySlot))
            return null;

        if (_inventory.TryGetSlotEntity(wearer, inventorySlot, out _))
        {
            if (!_inventory.TryUnequip(wearer, inventorySlot, out var removed, silent: true, force: true))
                return null;

            _hands.PickupOrDrop(wearer, removed.Value);
        }

        var cover = Spawn(proto, Transform(wearer).Coordinates);
        var coverComp = EnsureComp<DHArmorLimbCoverComponent>(cover);
        coverComp.Suit = suit;
        coverComp.Slots = new List<DHArmorSlot> { slot };
        Dirty(cover, coverComp);

        if (_inventory.TryEquip(wearer, cover, inventorySlot, silent: true, force: true))
            return cover;

        QueueDel(cover);
        return null;
    }

    private void RemoveCovers(Entity<DHModularArmorComponent> ent)
    {
        RefreshCovers(ent, null);
    }

    private void OnUnequipped(Entity<DHModularArmorComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        RemoveCovers(ent);

        foreach (var module in GetSpecials(ent))
        {
            RetractWeapon(module);
            _orders.Sync(module, null);
            if (TryComp<DHArmorSpecialComponent>(module, out var special))
                SetLifeSupport((module, special), false);
        }

        _movement.RefreshMovementSpeedModifiers(args.Wearer);
    }

    #endregion
}
