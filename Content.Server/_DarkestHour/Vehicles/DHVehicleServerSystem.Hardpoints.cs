using System.Linq;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Supply;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Supply;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Vehicles;

/// <summary>
/// Модули техники (hardpoints), как в CM-SS13 / RMC: установка предметом по машине, снятие гаечным ключом,
/// ремонт сваркой, доля урона по машине на каждый модуль, броня забирает часть урона на себя, разбитые модули не
/// работают (колёса — машина стоит, орудие — молчит, гранатомёты — нет дыма). Премиум-варианты закрыты узлами
/// командного древа (<see cref="DHSupplyNodePrototype.Hardpoints"/>).
/// </summary>
public sealed partial class DHVehicleServerSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private DHCommandPointsSystem _commandPoints = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private DHVehicleSystem _vehicleShared = default!;

    private static readonly ProtoId<ToolQualityPrototype> WrenchQuality = "Anchoring";
    private static readonly ProtoId<ToolQualityPrototype> WeldingQuality = "Welding";

    private void InitializeHardpoints()
    {
        SubscribeLocalEvent<DHVehicleHardpointsComponent, MapInitEvent>(OnHardpointsMapInit);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, InteractUsingEvent>(OnHardpointsInteractUsing);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, DHHardpointInstallDoAfterEvent>(OnInstallDoAfter);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, DHHardpointRemoveDoAfterEvent>(OnRemoveDoAfter);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, DHHardpointRepairDoAfterEvent>(OnVehicleRepairDoAfter);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, GetVerbsEvent<Verb>>(OnHardpointVerbs);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, DamageModifyEvent>(OnVehicleDamageModify);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, DamageChangedEvent>(OnVehicleDamaged);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, ProjectileReflectAttemptEvent>(OnVehicleProjectileHit);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<DHVehicleHardpointsComponent, ExaminedEvent>(OnHardpointsExamined);

        SubscribeLocalEvent<DHHardpointComponent, MapInitEvent>(OnModuleMapInit);
        SubscribeLocalEvent<DHHardpointComponent, InteractUsingEvent>(OnModuleInteractUsing);
        SubscribeLocalEvent<DHHardpointComponent, DHHardpointRepairDoAfterEvent>(OnModuleRepairDoAfter);
        SubscribeLocalEvent<DHHardpointComponent, ExaminedEvent>(OnModuleExamined);
    }

    #region Установка и снятие

    private void OnModuleMapInit(Entity<DHHardpointComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.EwSuite && ent.Comp.AutoSmokeRemaining <= 0)
            ent.Comp.AutoSmokeRemaining = Math.Max(1, ent.Comp.AutoSmokeCharges);
    }

    private void OnHardpointsMapInit(Entity<DHVehicleHardpointsComponent> ent, ref MapInitEvent args)
    {
        foreach (var (slot, proto) in ent.Comp.Starting)
        {
            if (!_proto.HasIndex(proto))
            {
                Log.Error($"Vehicle {ToPrettyString(ent)}: unknown hardpoint {proto}, skipped");
                continue;
            }

            var module = Spawn(proto, Transform(ent).Coordinates);
            if (!TryComp<DHHardpointComponent>(module, out var hardpoint) || hardpoint.Slot != slot ||
                !Install(ent, (module, hardpoint)))
            {
                Log.Error($"Vehicle {ToPrettyString(ent)}: hardpoint {proto} does not fit slot {slot}");
                QueueDel(module);
            }
        }

        RefreshHardpoints(ent);
    }

    public Entity<DHHardpointComponent>? GetModule(Entity<DHVehicleHardpointsComponent> ent, DHHardpointSlot slot)
    {
        if (!_container.TryGetContainer(ent, DHHardpoints.Container(slot), out var container) ||
            container.ContainedEntities.Count == 0)
        {
            return null;
        }

        var module = container.ContainedEntities[0];
        return TryComp<DHHardpointComponent>(module, out var comp) ? (module, comp) : null;
    }

    private bool CanInstall(Entity<DHVehicleHardpointsComponent> ent, Entity<DHHardpointComponent> module,
        out string reason, DHAssaultFaction? faction = null)
    {
        reason = string.Empty;
        if (!module.Comp.Families.Contains(ent.Comp.Family) || !ent.Comp.Slots.ContainsKey(module.Comp.Slot))
        {
            reason = Loc.GetString("dh-hardpoint-wrong-vehicle");
            return false;
        }

        if (GetModule(ent, module.Comp.Slot) != null)
        {
            reason = Loc.GetString("dh-hardpoint-slot-taken");
            return false;
        }

        if (faction is { } side &&
            MetaData(module).EntityPrototype is { } proto &&
            _commandPoints.HardpointLocked(side, proto.ID) &&
            _commandPoints.HardpointNode(side, proto.ID) is { } node)
        {
            reason = Loc.GetString("dh-hardpoint-locked", ("node", Loc.GetString(node.Name)));
            return false;
        }

        return true;
    }

    /// <summary>Модуль доступен стороне на лифте / при установке (нет записи в неоткрытом узле древа).</summary>
    public bool HardpointAvailable(DHAssaultFaction faction, EntProtoId proto)
    {
        return !_commandPoints.HardpointLocked(faction, proto.Id);
    }

    private bool Install(Entity<DHVehicleHardpointsComponent> ent, Entity<DHHardpointComponent> module)
    {
        if (!CanInstall(ent, module, out _))
            return false;

        var container = _container.EnsureContainer<ContainerSlot>(ent, DHHardpoints.Container(module.Comp.Slot));
        if (!_container.Insert(module.Owner, container))
            return false;

        if (module.Comp.Gun is { } gunProto && TryComp<DHVehicleComponent>(ent, out var vehicle) &&
            _proto.HasIndex(gunProto))
        {
            var slotName = DHHardpoints.SlotName(module.Comp.Slot);
            var weaponContainer = _container.EnsureContainer<ContainerSlot>(ent, WeaponContainerPrefix + slotName);
            // Вне карты: машина может стоять в трюме лифта (выбор модулей на компьютере лифта).
            var weapon = Spawn(gunProto, Robust.Shared.Map.MapCoordinates.Nullspace);
            var gun = EnsureComp<DHVehicleGunComponent>(weapon);
            gun.Vehicle = ent;
            gun.Slot = slotName;
            gun.Disabled = module.Comp.Broken;
            Dirty(weapon, gun);
            if (!_container.Insert(weapon, weaponContainer))
            {
                // Орудие, оставшееся вне карты, клиенту не приходит: наводчик не может ни стрелять, ни крутить башню.
                Log.Error($"Не удалось поставить орудие {ToPrettyString(weapon)} в {ToPrettyString(ent)} ({slotName})");
                Del(weapon);
                RefreshHardpoints(ent);
                return true;
            }

            _gun.RefreshModifiers(weapon); // модули поддержки (сенсорный блок)
            vehicle.WeaponEntities[slotName] = weapon;

            if (module.Comp.StoredAmmo is { } stored && TryComp<BasicEntityAmmoProviderComponent>(weapon, out var ammo))
                _gun.UpdateBasicEntityAmmoCount((weapon, ammo), Math.Min(stored, ammo.Capacity ?? stored));
        }

        RefreshHardpoints(ent);
        return true;
    }

    private EntityUid? Uninstall(Entity<DHVehicleHardpointsComponent> ent, DHHardpointSlot slot)
    {
        if (GetModule(ent, slot) is not { } module)
            return null;

        var slotName = DHHardpoints.SlotName(slot);
        if (TryComp<DHVehicleComponent>(ent, out var vehicle) &&
            vehicle.WeaponEntities.TryGetValue(slotName, out var weapon))
        {
            // Кто стрелял из этого орудия — отпускает пульт; патроны остаются в модуле.
            var stations = EntityQueryEnumerator<DHVehicleStationComponent>();
            while (stations.MoveNext(out var stationUid, out var station))
            {
                if (station.Vehicle == ent.Owner && station.Weapon == slotName)
                    _vehicleShared.ReleaseStation((stationUid, station));
            }

            if (TryComp<BasicEntityAmmoProviderComponent>(weapon, out var ammo))
                module.Comp.StoredAmmo = ammo.Count;

            vehicle.WeaponEntities.Remove(slotName);
            // Сначала вынуть из гнезда: удаление отложенное, и иначе новое орудие при замене модуля (компьютер лифта)
            // не влезало в занятое гнездо и оставалось вне карты — у наводчика не было ни выстрела, ни башни.
            if (_container.TryGetContainer(ent, WeaponContainerPrefix + slotName, out var weaponContainer))
                _container.Remove(weapon, weaponContainer, force: true);
            QueueDel(weapon);
        }

        var container = _container.GetContainer(ent, DHHardpoints.Container(slot));
        _container.Remove(module.Owner, container);
        RefreshHardpoints(ent);
        return module.Owner;
    }

    /// <summary>Прототип модуля в слоте; пусто — слот пуст.</summary>
    public string? ModuleProto(EntityUid vehicle, DHHardpointSlot slot)
    {
        return TryComp<DHVehicleHardpointsComponent>(vehicle, out var hardpoints) &&
               GetModule((vehicle, hardpoints), slot) is { } module
            ? MetaData(module).EntityPrototype?.ID
            : null;
    }

    /// <summary>
    /// Поставить в слот другой модуль из <see cref="DHVehicleHardpointsComponent.Options"/> (компьютер лифта, машина
    /// в трюме): прежний модуль убирается на склад, запасные боеприпасы нового кладутся в отсек.
    /// </summary>
    public bool SwapModule(EntityUid vehicle, DHHardpointSlot slot, EntProtoId proto,
        DHAssaultFaction? faction = null)
    {
        if (!TryComp<DHVehicleHardpointsComponent>(vehicle, out var hardpoints) ||
            !hardpoints.Options.TryGetValue(slot, out var options) || !options.Contains(proto))
        {
            return false;
        }

        if (faction is { } side && _commandPoints.HardpointLocked(side, proto.Id))
            return false;

        var ent = new Entity<DHVehicleHardpointsComponent>(vehicle, hardpoints);
        if (ModuleProto(vehicle, slot) == proto.Id)
            return true;

        var module = Spawn(proto, Robust.Shared.Map.MapCoordinates.Nullspace);
        if (!TryComp<DHHardpointComponent>(module, out var comp) || comp.Slot != slot)
        {
            Del(module);
            return false;
        }

        if (Uninstall(ent, slot) is { } old)
            QueueDel(old);

        if (!Install(ent, (module, comp)))
        {
            Del(module);
            return false;
        }

        if (TryComp<DHVehicleComponent>(vehicle, out var vehicleComp) && vehicleComp.InteriorGrid is { } grid &&
            Exists(grid))
        {
            foreach (var ammo in comp.SpareAmmo)
            {
                Spawn(ammo, new Robust.Shared.Map.EntityCoordinates(grid, vehicleComp.InteriorEntry));
            }
        }

        return true;
    }

    /// <summary>Распаковать поддон сброса в машину с выбранными на лифте модулями.</summary>
    public EntityUid SpawnFromPallet(EntityUid pallet, Robust.Shared.Map.EntityCoordinates coordinates,
        DHAssaultFaction? faction = null)
    {
        var comp = Comp<Content.Shared._DarkestHour.Paradrop.DHDropPalletComponent>(pallet);
        var vehicle = Spawn(comp.Spawn, coordinates);
        foreach (var (slot, proto) in comp.Loadout)
        {
            SwapModule(vehicle, slot, proto, faction);
        }

        return vehicle;
    }

    private void OnHardpointsInteractUsing(Entity<DHVehicleHardpointsComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<DHHardpointComponent>(args.Used, out var module))
            return;

        args.Handled = true;
        DHAssaultFaction? faction = TryComp<DHAssaultFighterComponent>(args.User, out var fighter)
            ? fighter.Faction
            : null;
        if (!CanInstall(ent, (args.Used, module), out var reason, faction))
        {
            _popup.PopupEntity(reason, ent, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.InstallTime,
            new DHHardpointInstallDoAfterEvent(), ent, ent, args.Used)
        {
            BreakOnMove = true,
            NeedHand = true,
            DistanceThreshold = 3f,
        });
    }

    private void OnInstallDoAfter(Entity<DHVehicleHardpointsComponent> ent, ref DHHardpointInstallDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used ||
            !TryComp<DHHardpointComponent>(used, out var module))
        {
            return;
        }

        args.Handled = true;
        DHAssaultFaction? faction = args.User is { } user &&
                                    TryComp<DHAssaultFighterComponent>(user, out var fighter)
            ? fighter.Faction
            : null;
        if (!CanInstall(ent, (used, module), out var reason, faction))
        {
            if (args.User is { } actor)
                _popup.PopupEntity(reason, ent, actor);
            return;
        }

        if (Install(ent, (used, module)))
            _popup.PopupEntity(Loc.GetString("dh-hardpoint-installed", ("module", used)), ent, args.User);
    }

    private void OnRemoveDoAfter(Entity<DHVehicleHardpointsComponent> ent, ref DHHardpointRemoveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (Uninstall(ent, args.Slot) is { } module)
        {
            _hands.PickupOrDrop(args.User, module);
            _popup.PopupEntity(Loc.GetString("dh-hardpoint-removed", ("module", module)), ent, args.User);
        }
    }

    #endregion

    #region Меню: снять и починить

    private void OnHardpointVerbs(Entity<DHVehicleHardpointsComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using is not { } tool)
            return;

        var user = args.User;
        var wrench = _tool.HasQuality(tool, WrenchQuality.Id);
        var welder = _tool.HasQuality(tool, WeldingQuality.Id);
        if (!wrench && !welder)
            return;

        foreach (var slot in ent.Comp.Slots.Keys)
        {
            if (GetModule(ent, slot) is not { } module)
                continue;

            var slotCopy = slot;
            var name = Name(module);
            if (wrench)
            {
                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("dh-hardpoint-verb-remove", ("module", name)),
                    Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/eject.svg.192dpi.png")),
                    Act = () =>
                    {
                        _tool.UseTool(tool, user, ent, (float) ent.Comp.InstallTime.TotalSeconds, WrenchQuality,
                            new DHHardpointRemoveDoAfterEvent(slotCopy));
                    },
                });
            }

            if (welder && module.Comp.Integrity < module.Comp.MaxIntegrity)
            {
                args.Verbs.Add(new Verb
                {
                    Text = Loc.GetString("dh-hardpoint-verb-repair", ("module", name),
                        ("percent", Percent(module.Comp))),
                    Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/zap.svg.192dpi.png")),
                    Act = () =>
                    {
                        _tool.UseTool(tool, user, ent, (float) ent.Comp.RepairTime.TotalSeconds, WeldingQuality,
                            new DHHardpointRepairDoAfterEvent(slotCopy), fuel: 5);
                    },
                });
            }
        }
    }

    private void OnVehicleRepairDoAfter(Entity<DHVehicleHardpointsComponent> ent, ref DHHardpointRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Slot is not { } slot || GetModule(ent, slot) is not { } module)
            return;

        args.Handled = true;
        RepairModule(module);
        RefreshHardpoints(ent);
        args.Repeat = module.Comp.Integrity < module.Comp.MaxIntegrity;
    }

    /// <summary>Снятый модуль чинят сваркой прямо в руках или на полу.</summary>
    private void OnModuleInteractUsing(Entity<DHHardpointComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, WeldingQuality.Id))
            return;

        args.Handled = true;
        if (ent.Comp.Integrity >= ent.Comp.MaxIntegrity)
        {
            _popup.PopupEntity(Loc.GetString("dh-hardpoint-intact"), ent, args.User);
            return;
        }

        _tool.UseTool(args.Used, args.User, ent, 3f, WeldingQuality, new DHHardpointRepairDoAfterEvent(null), fuel: 5);
    }

    private void OnModuleRepairDoAfter(Entity<DHHardpointComponent> ent, ref DHHardpointRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Slot != null)
            return;

        args.Handled = true;
        RepairModule(ent);
        args.Repeat = ent.Comp.Integrity < ent.Comp.MaxIntegrity;
    }

    private void RepairModule(Entity<DHHardpointComponent> module)
    {
        module.Comp.Integrity = Math.Min(module.Comp.MaxIntegrity, module.Comp.Integrity + module.Comp.RepairPerCycle);
        Dirty(module);
    }

    #endregion

    #region Урон и последствия

    private static float PositiveTotal(DamageSpecifier damage)
    {
        var total = 0f;
        foreach (var value in damage.DamageDict.Values)
        {
            if (value > 0)
                total += value.Float();
        }

        return total;
    }

    /// <summary>Броня забирает свою долю урона на себя — корпусу она не достаётся.</summary>
    private void OnVehicleDamageModify(Entity<DHVehicleHardpointsComponent> ent, ref DamageModifyEvent args)
    {
        if (!ent.Comp.Slots.ContainsKey(DHHardpointSlot.Armor) ||
            GetModule(ent, DHHardpointSlot.Armor) is not { } armor || armor.Comp.Broken || armor.Comp.ArmorAbsorb <= 0f)
        {
            return;
        }

        var total = PositiveTotal(args.Damage);
        if (total <= 0f)
            return;

        var absorbed = MathF.Min(total * armor.Comp.ArmorAbsorb, armor.Comp.Integrity);
        armor.Comp.Integrity = MathF.Max(0f, armor.Comp.Integrity - absorbed);
        Dirty(armor);
        args.Damage *= 1f - absorbed / total;

        if (armor.Comp.Broken)
            _popup.PopupEntity(Loc.GetString("dh-hardpoint-broken", ("module", armor.Owner)), ent, PopupType.MediumCaution);

        RefreshHardpoints(ent); // и повреждения брони на спрайте
    }

    /// <summary>Снаряд попал в машину: запомнить, с какой стороны (урон по модулям придёт в том же тике).</summary>
    private void OnVehicleProjectileHit(Entity<DHVehicleHardpointsComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var vehicle = _transform.GetWorldPosition(ent);
        var offset = _transform.GetWorldPosition(args.ProjUid) - vehicle;
        // Снаряд уже в центре (прошёл насквозь за тик) — сторона по встречному направлению полёта.
        if (offset.LengthSquared() < 0.01f && TryComp<PhysicsComponent>(args.ProjUid, out var physics))
            offset = -physics.LinearVelocity;

        ent.Comp.HitOffset = offset;
        ent.Comp.HitTick = _timing.CurTick;
    }

    /// <summary>
    /// Остальные модули получают урон по машине (зоны модулей, как в RMC-14 / RuCM, решение автора 2026-11-27):
    /// при попадании с понятной стороны (снаряд, удар) урон по модулям достаётся модулю на этой стороне — лоб, корма,
    /// борт, — и его повреждения проступают на спрайте именно там; часть (<see cref="DHVehicleHardpointsComponent.HitSpillover"/>)
    /// уходит случайному другому. Взрыв и урон без стороны — всем модулям по их доле, как раньше. Модуль на нуле разбит
    /// и не работает, пока его не заварят.
    /// </summary>
    private void OnVehicleDamaged(Entity<DHVehicleHardpointsComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;

        var total = PositiveTotal(delta);
        if (total <= 0f)
            return;

        var modules = new List<(DHHardpointSlot Slot, Entity<DHHardpointComponent> Module)>();
        foreach (var slot in ent.Comp.Slots.Keys)
        {
            if (GetModule(ent, slot) is not { } module || module.Comp.Broken || module.Comp.ArmorAbsorb > 0f ||
                module.Comp.DamageShare <= 0f)
            {
                continue;
            }

            modules.Add((slot, module));
        }

        if (modules.Count == 0)
            return;

        var changed = false;
        if (HitApproach(ent, args.Origin) is { } approach)
        {
            // Весь урон по модулям — одной стороне: главному модулю там, часть — случайному другому.
            var budget = 0f;
            foreach (var (_, module) in modules)
            {
                budget += total * module.Comp.DamageShare;
            }

            var bestScore = int.MinValue;
            var best = new List<Entity<DHHardpointComponent>>();
            foreach (var (slot, module) in modules)
            {
                var score = RegionScore(RegionOf(slot, module.Comp), approach);
                if (score > bestScore)
                {
                    bestScore = score;
                    best.Clear();
                }

                if (score == bestScore)
                    best.Add(module);
            }

            var primary = _random.Pick(best);
            var spill = modules.Count > 1 ? Math.Clamp(ent.Comp.HitSpillover, 0f, 1f) : 0f;
            changed |= DamageModule(ent, primary, budget * (1f - spill));
            if (spill > 0f)
            {
                var others = modules.Where(m => m.Module.Owner != primary.Owner).Select(m => m.Module).ToList();
                changed |= DamageModule(ent, _random.Pick(others), budget * spill);
            }
        }
        else
        {
            foreach (var (_, module) in modules)
            {
                changed |= DamageModule(ent, module, total * module.Comp.DamageShare);
            }
        }

        if (changed)
            RefreshHardpoints(ent);
    }

    private bool DamageModule(EntityUid vehicle, Entity<DHHardpointComponent> module, float amount)
    {
        if (amount <= 0f || module.Comp.Broken)
            return false;

        module.Comp.Integrity = Math.Max(0f, module.Comp.Integrity - amount);
        Dirty(module);
        if (module.Comp.Broken)
            _popup.PopupEntity(Loc.GetString("dh-hardpoint-broken", ("module", module.Owner)), vehicle, PopupType.MediumCaution);

        return true;
    }

    /// <summary>
    /// Откуда пришёл удар, в системе машины (вперёд — <see cref="Angle.Zero"/>): по снаряду, попавшему в этом тике,
    /// иначе по положению того, кто бил (как в RuCM). Нет ни того ни другого (взрыв, огонь) — null.
    /// </summary>
    private System.Numerics.Vector2? HitApproach(Entity<DHVehicleHardpointsComponent> ent, EntityUid? origin)
    {
        System.Numerics.Vector2? world = null;
        if (ent.Comp.HitOffset is { } offset && ent.Comp.HitTick == _timing.CurTick)
        {
            world = offset;
        }
        else if (origin is { } source && Exists(source) && source != ent.Owner)
        {
            var here = _transform.GetMapCoordinates(ent);
            var there = _transform.GetMapCoordinates(source);
            if (here.MapId == there.MapId)
                world = there.Position - here.Position;
        }

        ent.Comp.HitOffset = null;
        if (world is not { } w || w.LengthSquared() < 0.0001f)
            return null;

        return (-_transform.GetWorldRotation(ent)).RotateVec(w);
    }

    private static DHHardpointRegion RegionOf(DHHardpointSlot slot, DHHardpointComponent module)
    {
        if (module.Region != DHHardpointRegion.Auto)
            return module.Region;

        return slot switch
        {
            DHHardpointSlot.Armor or DHHardpointSlot.Secondary => DHHardpointRegion.Front,
            DHHardpointSlot.Support => DHHardpointRegion.Rear,
            DHHardpointSlot.Wheels => DHHardpointRegion.Sides,
            DHHardpointSlot.PortLeft => DHHardpointRegion.Left,
            DHHardpointSlot.PortRight => DHHardpointRegion.Right,
            _ => DHHardpointRegion.Exterior,
        };
    }

    /// <summary>Насколько модуль подставлен удару с этой стороны: 2 — его сторона, 1 — снаружи вообще, 0 — внутри.</summary>
    private static int RegionScore(DHHardpointRegion region, System.Numerics.Vector2 approach)
    {
        if (region == DHHardpointRegion.Internal)
            return 0;

        var forward = Angle.Zero.ToWorldVec();
        var along = System.Numerics.Vector2.Dot(approach, forward);
        var across = forward.X * approach.Y - forward.Y * approach.X; // > 0 — слева
        var side = MathF.Abs(across) > MathF.Abs(along);
        return region switch
        {
            DHHardpointRegion.Front when !side && along > 0f => 2,
            DHHardpointRegion.Rear when !side && along < 0f => 2,
            DHHardpointRegion.Sides when side => 2,
            DHHardpointRegion.Left when side && across > 0f => 2,
            DHHardpointRegion.Right when side && across < 0f => 2,
            _ => 1,
        };
    }

    private void OnRefreshSpeed(Entity<DHVehicleHardpointsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var speed = ent.Comp.CanDrive ? ent.Comp.SpeedMultiplier : 0f;
        args.ModifySpeed(speed, speed);
    }

    /// <summary>Пересчитать последствия модулей: езда, орудия, дым, слои спрайта.</summary>
    public void RefreshHardpoints(Entity<DHVehicleHardpointsComponent> ent)
    {
        var canDrive = false;
        var speed = 1f;
        var smoke = false;
        var ewSuite = false;
        var driveBoost = 1f;
        var fireRate = 1f;
        var spread = 1f;
        var zoom = 0f;

        TryComp<DHVehicleComponent>(ent, out var vehicle);
        foreach (var (slot, layer) in ent.Comp.Slots)
        {
            var module = GetModule(ent, slot);
            var state = string.Empty;
            if (module is { } m)
            {
                state = m.Comp.Broken ? m.Comp.DamagedVehicleState ?? m.Comp.VehicleState ?? string.Empty
                    : m.Comp.VehicleState ?? string.Empty;

                if (slot == DHHardpointSlot.Wheels && !m.Comp.Broken)
                {
                    canDrive = true;
                    speed = m.Comp.SpeedMultiplier;
                }

                if (m.Comp.Smoke && !m.Comp.Broken)
                    smoke = true;

                // Модули поддержки работают, пока целы.
                if (!m.Comp.Broken)
                {
                    if (m.Comp.EwSuite)
                        ewSuite = true;

                    driveBoost *= m.Comp.DriveSpeedMultiplier;
                    fireRate *= m.Comp.FireRateMultiplier;
                    spread *= m.Comp.SpreadMultiplier;
                    zoom += m.Comp.GunnerZoomBonus;
                }
            }

            if (vehicle != null &&
                vehicle.WeaponEntities.TryGetValue(DHHardpoints.SlotName(slot), out var weapon) &&
                TryComp<DHVehicleGunComponent>(weapon, out var gun))
            {
                var disabled = module is not { } gm || gm.Comp.Broken;
                if (gun.Disabled != disabled)
                {
                    gun.Disabled = disabled;
                    Dirty(weapon, gun);
                }
            }

            if (!string.IsNullOrEmpty(layer))
                _appearance.SetData(ent, DHHardpoints.Visual(slot), state);

            if (ent.Comp.ExtraLayers.TryGetValue(slot, out var extraLayers))
            {
                var parts = new List<string>();
                foreach (var extra in extraLayers)
                {
                    var extraState = string.Empty;
                    if (module is { } em)
                    {
                        if (!em.Comp.Broken || !em.Comp.DamagedExtraVehicleStates.TryGetValue(extra, out extraState))
                            extraState = em.Comp.ExtraVehicleStates.GetValueOrDefault(extra, string.Empty);
                    }

                    parts.Add(extra + "=" + extraState);
                }

                _appearance.SetData(ent, DHHardpoints.ExtraVisual(slot), string.Join(";", parts));
            }

            // Повреждения модуля на спрайте (DHVehicleDamageVisuals).
            var integrity = module is { } dm && dm.Comp.MaxIntegrity > 0f ? dm.Comp.Integrity / dm.Comp.MaxIntegrity : 1f;
            _appearance.SetData(ent, DHVehicleDamage.Visual(slot), DHVehicleDamage.Quantize(integrity));
        }

        // Без места под колёса (старые машины) — ездит как раньше.
        if (!ent.Comp.Slots.ContainsKey(DHHardpointSlot.Wheels))
            canDrive = true;

        if (vehicle != null && ent.Comp.Slots.ContainsKey(DHHardpointSlot.Support))
        {
            vehicle.Smoke = smoke;
            vehicle.EwSuite = ewSuite;
        }

        speed *= driveBoost;
        if (Math.Abs(ent.Comp.GunFireRateMultiplier - fireRate) > 0.001f ||
            Math.Abs(ent.Comp.GunSpreadMultiplier - spread) > 0.001f ||
            Math.Abs(ent.Comp.GunnerZoomBonus - zoom) > 0.001f)
        {
            ent.Comp.GunFireRateMultiplier = fireRate;
            ent.Comp.GunSpreadMultiplier = spread;
            ent.Comp.GunnerZoomBonus = zoom;
            Dirty(ent);
            if (vehicle != null)
            {
                foreach (var weapon in vehicle.WeaponEntities.Values)
                {
                    _gun.RefreshModifiers(weapon);
                }
            }
        }

        if (ent.Comp.CanDrive != canDrive || Math.Abs(ent.Comp.SpeedMultiplier - speed) > 0.001f)
        {
            ent.Comp.CanDrive = canDrive;
            ent.Comp.SpeedMultiplier = speed;
            Dirty(ent);
            _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
        }
    }

    #endregion

    #region Осмотр

    private static int Percent(DHHardpointComponent module)
    {
        return module.MaxIntegrity <= 0f ? 0 : (int) MathF.Round(module.Integrity / module.MaxIntegrity * 100f);
    }

    private void OnHardpointsExamined(Entity<DHVehicleHardpointsComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DHVehicleHardpointsComponent), -1))
        {
            args.PushMarkup(Loc.GetString("dh-hardpoint-examine-header"));
            foreach (var slot in ent.Comp.Slots.Keys)
            {
                var slotName = Loc.GetString("dh-hardpoint-slot-" + DHHardpoints.SlotName(slot).Replace('_', '-'));
                if (GetModule(ent, slot) is not { } module)
                {
                    args.PushMarkup(Loc.GetString("dh-hardpoint-examine-empty", ("slot", slotName)));
                    continue;
                }

                args.PushMarkup(Loc.GetString("dh-hardpoint-examine-module", ("slot", slotName),
                    ("module", Name(module)), ("percent", Percent(module.Comp)),
                    ("color", PercentColor(Percent(module.Comp)))));
            }
        }
    }

    private void OnModuleExamined(Entity<DHHardpointComponent> ent, ref ExaminedEvent args)
    {
        var percent = Percent(ent.Comp);
        args.PushMarkup(Loc.GetString("dh-hardpoint-examine-integrity", ("percent", percent),
            ("color", PercentColor(percent))));
    }

    private static string PercentColor(int percent)
    {
        return percent switch
        {
            > 75 => "green",
            > 50 => "yellow",
            > 25 => "orange",
            _ => "red",
        };
    }

    #endregion
}
