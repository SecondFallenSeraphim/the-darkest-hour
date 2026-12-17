using System.Linq;
using System.Numerics;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Paradrop;
using Content.Shared._DarkestHour.Supply;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Supply;

/// <summary>
/// Лифт техники (план осады п. 4, решения автора 2026-11-19 и 2026-11-26): платформа 5×5, у каждой стороны тяжёлый
/// (танк) и лёгкий (БТР, заказанные хамви); поддон сброса поднимается либо поддоном, либо распакованной машиной. В трюме — поддоны
/// сброса (со старта — танк и БТР) и опущенная туда техника; компьютер поднимает выбранное и опускает то, что стоит на
/// поднятой платформе (поддоны, машины без экипажа, орудия). Пока ангар повреждён (п. 19), лифт стоит.
/// </summary>
public sealed partial class DHVehicleLiftSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private DHCommandPointsSystem _commandPoints = default!;
    [Dependency] private Content.Server._DarkestHour.Vehicles.DHVehicleServerSystem _vehicles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    /// <summary>Vehicle key string → key entity proto (tank keys are not in commander loadouts).</summary>
    private static readonly Dictionary<string, EntProtoId> TankKeyProtos = new()
    {
        ["TankRepublic"] = "DHVehicleKeyTankRepublic",
        ["TankEmpire"] = "DHVehicleKeyTankEmpire",
        ["TankExpedition"] = "DHVehicleKeyTankExpedition",
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHVehicleLiftComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DHVehicleLiftComponent, ComponentShutdown>(OnShutdown);

        Subs.BuiEvents<DHVehicleLiftConsoleComponent>(DHVehicleLiftUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<DHVehicleLiftRaiseMessage>(OnRaise);
            subs.Event<DHVehicleLiftLowerMessage>(OnLower);
            subs.Event<DHVehicleLiftModuleMessage>(OnModule);
        });
    }

    #region Лифт

    private void OnMapInit(Entity<DHVehicleLiftComponent> ent, ref MapInitEvent args)
    {
        foreach (var proto in ent.Comp.Starting)
        {
            ent.Comp.Stored.Add(Spawn(proto, MapCoordinates.Nullspace));
        }

        SetMode(ent, ent.Comp.Mode);
    }

    private void OnShutdown(Entity<DHVehicleLiftComponent> ent, ref ComponentShutdown args)
    {
        foreach (var stored in ent.Comp.Stored)
        {
            QueueDel(stored);
        }

        ent.Comp.Stored.Clear();

        foreach (var rider in ent.Comp.Riders)
        {
            QueueDel(rider);
        }

        ent.Comp.Riders.Clear();
    }

    /// <summary>People and loose items ride the platform into the hold (and back up on raise).</summary>
    private bool IsRider(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) ||
               (HasComp<ItemComponent>(uid) && !Transform(uid).Anchored);
    }

    private void SetMode(Entity<DHVehicleLiftComponent> ent, DHSupplyElevatorMode mode)
    {
        ent.Comp.Mode = mode;
        Dirty(ent);
        _appearance.SetData(ent, DHSupplyElevatorVisuals.Mode, mode);

        // Пока платформа не наверху, в яму не въехать.
        if (_fixtures.GetFixtureOrNull(ent, ent.Comp.PitFixture) is { } pit)
            _physics.SetHard(ent, pit, mode != DHSupplyElevatorMode.Raised);
    }

    private IEnumerable<EntityUid> OnPlatform(Entity<DHVehicleLiftComponent> ent)
    {
        var xform = Transform(ent);
        var center = _transform.GetWorldPosition(xform);
        var half = ent.Comp.Radius + 0.45f;
        var box = new Box2(center - new Vector2(half, half), center + new Vector2(half, half));
        foreach (var uid in _lookup.GetEntitiesIntersecting(xform.MapID, box,
                     LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Static))
        {
            if (uid != ent.Owner && Transform(uid).ParentUid == xform.ParentUid)
                yield return uid;
        }
    }

    /// <summary>Что лифт может опустить в трюм: поддоны, техника, орудия.</summary>
    private bool Liftable(EntityUid uid)
    {
        return HasComp<DHVehicleComponent>(uid) || HasComp<DHDropPalletComponent>(uid) ||
               HasComp<DHParadroppableComponent>(uid);
    }

    /// <summary>В машине кто-то есть (экипаж в отсеке).</summary>
    private bool Crewed(EntityUid uid)
    {
        if (!TryComp<DHVehicleComponent>(uid, out var vehicle) || vehicle.InteriorMap is not { } interior)
            return false;

        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == interior)
                return true;
        }

        return false;
    }

    private string Blocked(EntityUid uid)
    {
        // С 2026-12-04 попадания по ангару лифт не блокируют (живучесть авианосца, переделка).
        return string.Empty;
    }

    /// <summary>Название в трюме: у поддона — машина, которая в нём.</summary>
    private string StoredName(EntityUid uid)
    {
        if (TryComp<DHDropPalletComponent>(uid, out var pallet) &&
            _prototypes.TryIndex(pallet.Spawn, out var proto))
            return proto.Name;

        return Name(uid);
    }

    /// <summary>Лифт стороны нужного типа (для заказанной техники).</summary>
    public Entity<DHVehicleLiftComponent>? FindLift(DHAssaultFaction faction, DHVehicleLiftKind kind)
    {
        var query = EntityQueryEnumerator<DHVehicleLiftComponent>();
        while (query.MoveNext(out var uid, out var lift))
        {
            if (lift.Faction == faction && lift.Kind == kind)
                return (uid, lift);
        }

        return null;
    }

    /// <summary>Положить в трюм (сущность уходит с карты).</summary>
    public void Store(Entity<DHVehicleLiftComponent> lift, EntityUid thing)
    {
        _transform.DetachEntity(thing, Transform(thing));
        lift.Comp.Stored.Add(thing);
        UpdateAllConsoles();
    }

    #endregion

    #region Компьютер

    private Entity<DHVehicleLiftComponent>? FindLift(Entity<DHVehicleLiftConsoleComponent> console)
    {
        var xform = Transform(console);
        Entity<DHVehicleLiftComponent>? best = null;
        var bestDistance = console.Comp.LiftRange;
        var query = EntityQueryEnumerator<DHVehicleLiftComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var lift, out var liftXform))
        {
            if (liftXform.GridUid != xform.GridUid || liftXform.GridUid == null)
                continue;

            var distance = (liftXform.LocalPosition - xform.LocalPosition).Length();
            if (distance > bestDistance)
                continue;

            best = (uid, lift);
            bestDistance = distance;
        }

        return best;
    }

    private void OnUiOpened(Entity<DHVehicleLiftConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<DHVehicleLiftConsoleComponent> ent)
    {
        var state = new DHVehicleLiftState();
        if (FindLift(ent) is { } lift)
        {
            state.HasLift = true;
            state.Mode = lift.Comp.Mode;
            state.Kind = lift.Comp.Kind;
            state.AllowPallet = lift.Comp.AllowPallet;
            state.Blocked = Blocked(lift);
            state.Stored = lift.Comp.Stored
                .Where(uid => Exists(uid))
                .Select(uid => new DHVehicleLiftRow
                {
                    Entity = GetNetEntity(uid),
                    Name = StoredName(uid),
                    Pallet = HasComp<DHDropPalletComponent>(uid),
                    LockedBy = LockedBy(lift.Comp.Faction, uid),
                    Slots = SlotRows(uid, lift.Comp.Faction),
                })
                .ToList();

            if (lift.Comp.Mode == DHSupplyElevatorMode.Raised)
                state.OnPlatform = OnPlatform(lift)
                    .Where(uid => Liftable(uid) || IsRider(uid))
                    .Select(uid => Name(uid))
                    .ToList();

            state.Riders = lift.Comp.Riders.Count(Exists);
        }

        _ui.SetUiState(ent.Owner, DHVehicleLiftUiKey.Key, state);
    }

    private void UpdateAllConsoles()
    {
        var consoles = EntityQueryEnumerator<DHVehicleLiftConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (_ui.IsUiOpen(uid, DHVehicleLiftUiKey.Key))
                UpdateUi((uid, console));
        }
    }

    /// <summary>Модули машины в трюме: у машины — с неё самой, у поддона — из прототипа машины и выбора на лифте.</summary>
    private bool TryGetHardpoints(EntityUid cargo, out DHVehicleHardpointsComponent hardpoints, out DHDropPalletComponent? pallet)
    {
        pallet = null;
        if (TryComp<DHVehicleHardpointsComponent>(cargo, out var own))
        {
            hardpoints = own;
            return true;
        }

        hardpoints = default!;
        if (!TryComp(cargo, out pallet) || !_prototypes.TryIndex(pallet.Spawn, out var proto) ||
            !proto.TryGetComponent<DHVehicleHardpointsComponent>(out var fromProto, _componentFactory))
        {
            return false;
        }

        hardpoints = fromProto;
        return true;
    }

    /// <summary>Варианты модулей на лифте: только открытые узлом командования (сток всегда виден).</summary>
    private List<DHVehicleLiftSlotRow> SlotRows(EntityUid cargo, DHAssaultFaction faction)
    {
        var rows = new List<DHVehicleLiftSlotRow>();
        if (!TryGetHardpoints(cargo, out var hardpoints, out var pallet))
            return rows;

        foreach (var (slot, options) in hardpoints.Options)
        {
            var available = options.Where(o => _vehicles.HardpointAvailable(faction, o)).ToList();
            if (available.Count < 2)
                continue;

            var row = new DHVehicleLiftSlotRow { Slot = slot };
            foreach (var option in available)
            {
                row.Options.Add(option.Id);
                row.Names.Add(_prototypes.TryIndex(option, out var proto) ? proto.Name : option.Id);
            }

            string selected;
            if (pallet != null)
            {
                selected = pallet.Loadout.TryGetValue(slot, out var chosen) && available.Contains(chosen)
                    ? chosen.Id
                    : hardpoints.Starting.TryGetValue(slot, out var starting) ? starting.Id
                    : string.Empty;
            }
            else
            {
                selected = _vehicles.ModuleProto(cargo, slot) ?? string.Empty;
                if (available.All(o => o.Id != selected))
                    selected = hardpoints.Starting.TryGetValue(slot, out var starting) ? starting.Id : string.Empty;
            }

            row.Selected = selected;
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Выбор модуля в слот машины в трюме: у поддона — запомнить, у машины — сразу поменять.</summary>
    private void OnModule(Entity<DHVehicleLiftConsoleComponent> ent, ref DHVehicleLiftModuleMessage args)
    {
        if (FindLift(ent) is not { } lift || !TryGetEntity(args.Cargo, out var cargo) ||
            !lift.Comp.Stored.Contains(cargo.Value) ||
            !TryGetHardpoints(cargo.Value, out var hardpoints, out var pallet) ||
            !hardpoints.Options.TryGetValue(args.Slot, out var options))
        {
            return;
        }

        // args — ref-параметр: в лямбде его использовать нельзя (CS1628), берём копию.
        var module = args.Module;
        var choice = options.FirstOrDefault(o => o.Id == module);
        if (choice.Id != module || !_vehicles.HardpointAvailable(lift.Comp.Faction, choice))
            return;

        if (pallet != null)
        {
            if (hardpoints.Starting.TryGetValue(args.Slot, out var starting) && starting == choice)
                pallet.Loadout.Remove(args.Slot);
            else
                pallet.Loadout[args.Slot] = choice;
        }
        else if (!_vehicles.SwapModule(cargo.Value, args.Slot, choice, lift.Comp.Faction))
        {
            return;
        }

        UpdateAllConsoles();
    }

    /// <summary>Узел древа, который закрывает эту технику в трюме (ключ названия), или null.</summary>
    private string? LockedBy(Content.Shared._DarkestHour.Assault.DHAssaultFaction faction, EntityUid stored)
    {
        if (MetaData(stored).EntityPrototype is not { } proto || !_commandPoints.EquipmentLocked(faction, proto.ID))
            return null;

        return _commandPoints.EquipmentNode(proto.ID)?.Name.Id;
    }

    private void OnRaise(Entity<DHVehicleLiftConsoleComponent> ent, ref DHVehicleLiftRaiseMessage args)
    {
        if (FindLift(ent) is not { } lift || lift.Comp.Mode != DHSupplyElevatorMode.Lowered)
            return;

        if (Blocked(lift) is { Length: > 0 } blocked)
        {
            _popup.PopupEntity(blocked, ent, args.Actor);
            return;
        }

        // Empty raise: bring riders back up when the hold has no selected cargo.
        // Keep TryGetEntity in the if so cargo is definitely assigned on the cargo path (CS0165).
        if (args.Cargo == NetEntity.Invalid || !TryGetEntity(args.Cargo, out var cargo))
        {
            if (!lift.Comp.Riders.Any(Exists))
                return;

            lift.Comp.Cargo = null;
            lift.Comp.UnpackCargo = false;
            lift.Comp.RaisedBy = args.Actor;
            lift.Comp.DoneAt = _timing.CurTime + lift.Comp.RaiseTime;
            SetMode(lift, DHSupplyElevatorMode.Raising);
            _audio.PlayPvs(lift.Comp.RaisingSound, lift);
            UpdateAllConsoles();
            return;
        }

        if (!lift.Comp.Stored.Contains(cargo.Value))
            return;

        // Техника, закрытая древом командования (самолёты и т.п. — ветка equipment).
        if (LockedBy(lift.Comp.Faction, cargo.Value) is { } node)
        {
            _popup.PopupEntity(Loc.GetString("dh-equipment-locked", ("node", Loc.GetString(node))), ent, args.Actor);
            return;
        }

        // Поддон поднимается либо поддоном (дальше — сброс на маяк), либо уже распакованной машиной.
        var pallet = HasComp<DHDropPalletComponent>(cargo.Value);
        if (args.AsPallet && (!pallet || !lift.Comp.AllowPallet))
            return;

        // Сбросить с лоадаута закрытые обвесы (на случай старого выбора до ребаланса узлов).
        if (TryComp<DHDropPalletComponent>(cargo.Value, out var dropPallet))
        {
            foreach (var (slot, proto) in dropPallet.Loadout.ToList())
            {
                if (!_vehicles.HardpointAvailable(lift.Comp.Faction, proto))
                    dropPallet.Loadout.Remove(slot);
            }
        }

        lift.Comp.Stored.Remove(cargo.Value);
        lift.Comp.Cargo = cargo;
        lift.Comp.UnpackCargo = pallet && !args.AsPallet;
        lift.Comp.RaisedBy = args.Actor;
        lift.Comp.DoneAt = _timing.CurTime + lift.Comp.RaiseTime;
        SetMode(lift, DHSupplyElevatorMode.Raising);
        _audio.PlayPvs(lift.Comp.RaisingSound, lift);
        UpdateAllConsoles();
    }

    private void OnLower(Entity<DHVehicleLiftConsoleComponent> ent, ref DHVehicleLiftLowerMessage args)
    {
        if (FindLift(ent) is not { } lift || lift.Comp.Mode != DHSupplyElevatorMode.Raised)
            return;

        if (Blocked(lift) is { Length: > 0 } blocked)
        {
            _popup.PopupEntity(blocked, ent, args.Actor);
            return;
        }

        foreach (var uid in OnPlatform(lift))
        {
            if (Liftable(uid) && Crewed(uid))
            {
                _popup.PopupEntity(Loc.GetString("dh-vehicle-lift-crewed", ("vehicle", uid)), ent, args.Actor);
                return;
            }

            // People and loose items ride down; other large junk must be cleared.
            if (!Liftable(uid) && !IsRider(uid) && !Transform(uid).Anchored)
            {
                _popup.PopupEntity(Loc.GetString("dh-vehicle-lift-clear", ("thing", uid)), ent, args.Actor);
                return;
            }
        }

        lift.Comp.DoneAt = _timing.CurTime + lift.Comp.LowerTime;
        SetMode(lift, DHSupplyElevatorMode.Lowering);
        _audio.PlayPvs(lift.Comp.LoweringSound, lift);
        UpdateAllConsoles();
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DHVehicleLiftComponent>();
        while (query.MoveNext(out var uid, out var lift))
        {
            if (lift.DoneAt is not { } done || now < done)
                continue;

            lift.DoneAt = null;
            var ent = new Entity<DHVehicleLiftComponent>(uid, lift);
            if (lift.Mode == DHSupplyElevatorMode.Raising)
            {
                SetMode(ent, DHSupplyElevatorMode.Raised);
                var xform = Transform(uid);
                var coordinates = new EntityCoordinates(xform.ParentUid, xform.LocalPosition);
                EntityUid? raisedVehicle = null;
                if (lift.Cargo is { } cargo && Exists(cargo))
                {
                    if (lift.UnpackCargo && HasComp<DHDropPalletComponent>(cargo))
                    {
                        var vehicle = _vehicles.SpawnFromPallet(cargo, coordinates, lift.Faction); // с выбранными модулями
                        _transform.SetLocalRotation(vehicle, xform.LocalRotation);
                        Del(cargo);
                        raisedVehicle = vehicle;
                    }
                    else
                    {
                        _transform.SetCoordinates(cargo, coordinates);
                        _transform.SetLocalRotation(cargo, xform.LocalRotation);
                        raisedVehicle = cargo;
                    }
                }

                if (raisedVehicle is { } vehicleUid)
                    TryGrantTankKey(ent, vehicleUid, lift.RaisedBy);

                // Riders return with the platform (same pad coords, slight offset so they don't stack).
                var riders = lift.Riders.Where(Exists).ToList();
                lift.Riders.Clear();
                for (var i = 0; i < riders.Count; i++)
                {
                    var rider = riders[i];
                    var offset = new Vector2((i % 3) - 1, (i / 3) - 1) * 0.35f;
                    _transform.SetCoordinates(rider,
                        new EntityCoordinates(xform.ParentUid, xform.LocalPosition + offset));
                    _transform.SetLocalRotation(rider, xform.LocalRotation);
                }

                lift.Cargo = null;
                lift.UnpackCargo = false;
                lift.RaisedBy = null;
            }
            else if (lift.Mode == DHSupplyElevatorMode.Lowering)
            {
                // Vehicles/pallets → hold; people and loose items ride down as Riders.
                foreach (var thing in OnPlatform(ent).ToList())
                {
                    if (Liftable(thing))
                    {
                        var thingXform = Transform(thing);
                        if (thingXform.Anchored)
                            _transform.Unanchor(thing, thingXform);

                        _transform.DetachEntity(thing, thingXform);
                        lift.Stored.Add(thing);
                    }
                    else if (IsRider(thing))
                    {
                        _transform.DetachEntity(thing, Transform(thing));
                        lift.Riders.Add(thing);
                    }
                }

                SetMode(ent, DHSupplyElevatorMode.Lowered);
            }

            UpdateAllConsoles();
        }
    }

    /// <summary>
    /// Siege overhaul §15: tank commander no longer starts with a tank key — grant it when the tank is raised.
    /// </summary>
    private void TryGrantTankKey(Entity<DHVehicleLiftComponent> lift, EntityUid vehicle, EntityUid? recipient)
    {
        if (!TryComp<DHVehicleComponent>(vehicle, out var vehicleComp) || vehicleComp.Key is not { } keyId)
            return;

        if (!TankKeyProtos.TryGetValue(keyId, out var keyProto))
            return;

        var coords = Transform(vehicle).Coordinates;
        var key = Spawn(keyProto, coords);
        if (recipient is { } user && Exists(user))
            _hands.PickupOrDrop(user, key);
        else
            _popup.PopupCoordinates(Loc.GetString("dh-vehicle-lift-tank-key-spawned"), coords);
    }
}
