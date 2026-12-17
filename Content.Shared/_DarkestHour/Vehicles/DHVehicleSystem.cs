using Robust.Shared.Containers;
using Content.Shared._DarkestHour.Weapons.Ranged.Emplacements;
using Content.Shared.Actions;
using System.Numerics;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;

using Content.Shared._DarkestHour.Skills;
using Content.Shared._DarkestHour.Weapons.Optics;
using Robust.Shared.Prototypes;

namespace Content.Shared._DarkestHour.Vehicles;

/// <summary>
/// Посты экипажа в отсеке (механик-водитель ведёт машину, наводчик и командир управляют орудиями и видят то, что
/// вокруг машины), точка выстрела орудий и поворот башни за прицелом наводчика.
/// </summary>
public sealed partial class DHVehicleSystem : EntitySystem
{
    private static readonly ProtoId<DHSkillPrototype> VehicleSkill = "DHSkillVehicles";

    [Dependency] private DHSkillsSystem _skills = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private Content.Shared.Damage.Systems.DamageableSystem _damageable = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private DHWeaponMountSystem _mount = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DHSightZoomSystem _sightZoom = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private Content.Shared.Vehicle.Systems.VehicleSystem _vehicle = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHVehicleStationComponent, InteractHandEvent>(OnStationInteract);
        SubscribeLocalEvent<DHVehicleStationComponent, ComponentShutdown>(OnStationShutdown);
        SubscribeLocalEvent<DHVehicleStationComponent, StrappedEvent>(OnStationStrapped);
        SubscribeLocalEvent<DHVehicleCrewComponent, UnbuckledEvent>(OnCrewUnbuckled);
        SubscribeLocalEvent<DHVehicleCrewComponent, MobStateChangedEvent>(OnCrewMobState);
        SubscribeLocalEvent<DHVehicleComponent, PreventCollideEvent>(OnVehiclePreventCollide);
        SubscribeLocalEvent<DHVehicleComponent, ExaminedEvent>(OnVehicleExamined);
        SubscribeLocalEvent<DHVehicleGunComponent, DHGunShotOriginEvent>(OnGunShotOrigin);
        SubscribeLocalEvent<DHVehicleGunComponent, AttemptShootEvent>(OnGunAttemptShoot);
        SubscribeLocalEvent<DHVehicleGunComponent, GunRefreshModifiersEvent>(OnGunRefreshModifiers);
        SubscribeNetworkEvent<DHVehicleTurretAimEvent>(OnTurretAim);
    }

    #region Посты экипажа

    private void OnStationInteract(Entity<DHVehicleStationComponent> ent, ref InteractHandEvent args)
    {
        // Пост-кресло (отсеки RMC/CMU): управление берут, просто сев в него.
        if (args.Handled || HasComp<StrapComponent>(ent))
            return;

        args.Handled = true;
        if (_net.IsServer)
            ToggleStation(ent, args.User);
    }

    /// <summary>
    /// Сел в кресло водителя, стрелка или командира — сразу управляешь (план осады п. 5, решение автора 2026-11-19);
    /// встал — управление отпущено (<see cref="OnCrewUnbuckled"/>).
    /// </summary>
    private void OnStationStrapped(Entity<DHVehicleStationComponent> ent, ref StrappedEvent args)
    {
        if (_net.IsServer && ent.Comp.User != args.Buckle.Owner)
            ToggleStation(ent, args.Buckle.Owner);
    }

    /// <summary>Сесть за пульт (если сидишь в кресле рядом) или отпустить его.</summary>
    public void ToggleStation(Entity<DHVehicleStationComponent> ent, EntityUid user)
    {
        if (ent.Comp.User == user)
        {
            ReleaseStation(ent);
            return;
        }

        if (ent.Comp.User is { } other && Exists(other))
        {
            _popup.PopupEntity(Loc.GetString("dh-vehicle-station-occupied"), ent, user);
            return;
        }

        if (!TryComp<BuckleComponent>(user, out var buckle) || buckle.BuckledTo is not { } seat ||
            !_transform.InRange(Transform(seat).Coordinates, Transform(ent).Coordinates, ent.Comp.Range))
        {
            _popup.PopupEntity(Loc.GetString("dh-vehicle-station-sit"), ent, user);
            return;
        }

        // Танк и БТР — только экипажам (навык «Бронетехника», план осады п. 12).
        if (ent.Comp.Role != DHVehicleSeatRole.Passenger && ent.Comp.Vehicle is { } crewed &&
            TryComp<DHVehicleComponent>(crewed, out var crewedComp) && crewedComp.CrewSkillLevel > 0 &&
            !_skills.HasSkill(user, VehicleSkill, crewedComp.CrewSkillLevel))
        {
            _skills.PopupMissing(user, VehicleSkill, crewedComp.CrewSkillLevel);
            return;
        }

        // Механик-водитель заводит машину ключом.
        if (ent.Comp.Role == DHVehicleSeatRole.Driver && ent.Comp.Vehicle is { } keyed &&
            TryComp<DHVehicleComponent>(keyed, out var keyedComp) && keyedComp.Key is { } key && !HasKey(user, key))
        {
            _popup.PopupEntity(Loc.GetString("dh-vehicle-key-required"), ent, user);
            return;
        }

        if (TryComp<DHVehicleCrewComponent>(user, out var crew) && crew.Station is { } previous &&
            TryComp<DHVehicleStationComponent>(previous, out var previousComp))
        {
            ReleaseStation((previous, previousComp));
        }

        TakeStation(ent, user);
    }

    /// <summary>Есть ли у бойца при себе ключ (в руках, на теле, в карманах и сумках — до 4 уровней вложенности).</summary>
    public bool HasKey(EntityUid uid, string key, int depth = 0)
    {
        if (depth > 0 && TryComp<DHVehicleKeyComponent>(uid, out var found) && found.Key == key)
            return true;

        if (depth >= 4 || !TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in manager.Containers.Values)
        {
            foreach (var child in container.ContainedEntities)
            {
                if (HasKey(child, key, depth + 1))
                    return true;
            }
        }

        return false;
    }

    private void TakeStation(Entity<DHVehicleStationComponent> ent, EntityUid user)
    {
        if (ent.Comp.Vehicle is not { } vehicle || !TryComp<DHVehicleComponent>(vehicle, out var vehicleComp))
            return;

        ent.Comp.User = user;
        Dirty(ent);
        var crew = EnsureComp<DHVehicleCrewComponent>(user);
        crew.Station = ent;
        Dirty(user, crew);

        switch (ent.Comp.Role)
        {
            case DHVehicleSeatRole.Driver:
                if (TryComp<VehicleComponent>(vehicle, out var driven))
                    _vehicle.TrySetOperator((vehicle, driven), user);
                break;
            case DHVehicleSeatRole.Gunner:
                if (ent.Comp.Weapon is { } slot && TryGetWeapon((vehicle, vehicleComp), slot, out var weapon))
                    _mount.SetController(user, weapon);
                _eye.SetTarget(user, vehicle);
                break;
        }

        if (ent.Comp.Role is DHVehicleSeatRole.Driver or DHVehicleSeatRole.Gunner &&
            TryComp<ContentEyeComponent>(user, out var contentEye))
        {
            // Артиллерийский модуль: наводчик видит дальше (gunnerZoomBonus).
            // ПТУР HJ-35/TOW: не ниже SightZoom — без перетирания артиллерийского бонуса (max).
            var crewZoom = vehicleComp.CrewZoom;
            if (ent.Comp.Role == DHVehicleSeatRole.Gunner &&
                TryComp<DHVehicleHardpointsComponent>(vehicle, out var hardpoints))
            {
                crewZoom += hardpoints.GunnerZoomBonus;
            }

            DHSightModeComponent? sight = null;
            if (ent.Comp.Role == DHVehicleSeatRole.Gunner &&
                ent.Comp.Weapon is { } sightSlot &&
                TryGetWeapon((vehicle, vehicleComp), sightSlot, out var sightWeapon))
            {
                TryComp(sightWeapon, out sight);
            }

            if (sight != null)
                crewZoom = MathF.Max(crewZoom, sight.Zoom);

            var zoom = new Vector2(crewZoom);
            ent.Comp.PreviousMaxZoom = contentEye.MaxZoom;
            _contentEye.SetMaxZoom(user, Vector2.Max(contentEye.MaxZoom, zoom), contentEye);
            _contentEye.SetZoom(user, zoom, eye: contentEye);
            _eye.SetPvsScale(user, crewZoom);

            if (sight is { ShowReticle: true })
            {
                _sightZoom.MarkOperator(user, true);
                _popup.PopupEntity(Loc.GetString("dh-vehicle-missile-sight"), ent, user);
            }
        }

        if (ent.Comp.SmokeControl && vehicleComp.Smoke)
            _actions.AddAction(user, ref ent.Comp.SmokeActionEntity, vehicleComp.SmokeAction, vehicle);

        // Механик-водитель: двигатель, гудок и фары.
        if (ent.Comp.Role == DHVehicleSeatRole.Driver)
        {
            _actions.AddAction(user, ref ent.Comp.EngineActionEntity, vehicleComp.EngineAction, vehicle);
            _actions.AddAction(user, ref ent.Comp.HornActionEntity, vehicleComp.HornAction, vehicle);
            _actions.AddAction(user, ref ent.Comp.LightsActionEntity, vehicleComp.LightsAction, vehicle);
            if (!vehicleComp.EngineRunning)
                _popup.PopupEntity(Loc.GetString("dh-vehicle-engine-hint"), ent, user);
        }

        // Водитель и командир запирают люки изнутри.
        if (ent.Comp.LockControl)
            _actions.AddAction(user, ref ent.Comp.LockActionEntity, vehicleComp.LockAction, vehicle);

        _popup.PopupEntity(Loc.GetString("dh-vehicle-station-taken", ("station", ent.Owner)), ent, user);
    }

    public void ReleaseStation(Entity<DHVehicleStationComponent> ent)
    {
        if (ent.Comp.User is not { } user)
            return;

        ent.Comp.User = null;
        Dirty(ent);

        if (!TerminatingOrDeleted(user))
        {
            if (TryComp<DHVehicleCrewComponent>(user, out var crew) && crew.Station == ent.Owner)
                RemComp<DHVehicleCrewComponent>(user);

            if (ent.Comp.Vehicle is { } vehicle && TryComp<DHVehicleComponent>(vehicle, out var vehicleComp))
            {
                switch (ent.Comp.Role)
                {
                    case DHVehicleSeatRole.Driver:
                        if (TryComp<VehicleComponent>(vehicle, out var driven) && driven.Operator == user)
                            _vehicle.TryRemoveOperator((vehicle, driven));
                        break;
                    case DHVehicleSeatRole.Gunner:
                        if (ent.Comp.Weapon is { } slot && TryGetWeapon((vehicle, vehicleComp), slot, out var weapon))
                            _mount.ClearController(user, weapon);
                        _eye.SetTarget(user, null);
                        break;
                }
            }

            if (ent.Comp.PreviousMaxZoom is { } previousZoom && TryComp<ContentEyeComponent>(user, out var contentEye))
            {
                _contentEye.SetMaxZoom(user, previousZoom, contentEye);
                _contentEye.ResetZoom(user, contentEye);
            }

            // Сетка ПТУР: зум уже вернул пульт выше.
            _sightZoom.ClearOperator(user);

            if (ent.Comp.SmokeActionEntity is { } action)
                _actions.RemoveAction(user, action);

            if (ent.Comp.HornActionEntity is { } horn)
                _actions.RemoveAction(user, horn);

            if (ent.Comp.LightsActionEntity is { } lights)
                _actions.RemoveAction(user, lights);

            if (ent.Comp.EngineActionEntity is { } engine)
                _actions.RemoveAction(user, engine);

            if (ent.Comp.LockActionEntity is { } lockAction)
                _actions.RemoveAction(user, lockAction);
        }

        ent.Comp.PreviousMaxZoom = null;
        ent.Comp.SmokeActionEntity = null;
        ent.Comp.HornActionEntity = null;
        ent.Comp.LightsActionEntity = null;
        ent.Comp.EngineActionEntity = null;
        ent.Comp.LockActionEntity = null;
    }

    private void ReleaseCrew(EntityUid user)
    {
        if (!_net.IsServer || !TryComp<DHVehicleCrewComponent>(user, out var crew) || crew.Station is not { } station ||
            !TryComp<DHVehicleStationComponent>(station, out var stationComp))
        {
            return;
        }

        ReleaseStation((station, stationComp));
    }

    private void OnCrewUnbuckled(Entity<DHVehicleCrewComponent> ent, ref UnbuckledEvent args)
    {
        ReleaseCrew(ent);
    }

    private void OnCrewMobState(Entity<DHVehicleCrewComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            ReleaseCrew(ent);
    }

    private void OnStationShutdown(Entity<DHVehicleStationComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer)
            ReleaseStation(ent);
    }

    /// <summary>Целостность корпуса при осмотре (как в RMC-14) — видно издалека.</summary>
    private void OnVehicleExamined(Entity<DHVehicleComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.MaxIntegrity > 0 && TryComp<DamageableComponent>(ent, out var damageable))
        {
            var percent = (int) MathF.Round(Math.Clamp(1f - _damageable.GetTotalDamage((ent.Owner, damageable)).Float() / ent.Comp.MaxIntegrity, 0f, 1f) * 100f);
            var color = percent switch
            {
                > 75 => "green",
                > 50 => "yellow",
                > 25 => "orange",
                _ => "red",
            };

            args.PushMarkup(Loc.GetString("dh-vehicle-examine-integrity", ("percent", percent), ("color", color)), 10);
        }

        // Server fuel examine (one ExaminedEvent subscription per component).
        var fuelEv = new DHVehicleExaminedEvent(args);
        RaiseLocalEvent(ent, ref fuelEv);
    }

    /// <summary>Снаряды своих орудий не задевают саму машину.</summary>
    private void OnVehiclePreventCollide(Entity<DHVehicleComponent> ent, ref PreventCollideEvent args)
    {
        // Сидящие на открытой машине (лодке) не упираются в её корпус.
        if (!args.Cancelled && TryComp<BuckleComponent>(args.OtherEntity, out var rider) &&
            rider.BuckledTo is { } seat && Transform(seat).ParentUid == ent.Owner)
        {
            args.Cancelled = true;
            return;
        }

        if (args.Cancelled || !TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) ||
            projectile.Weapon is not { } weapon || !TryComp<DHVehicleGunComponent>(weapon, out var gun))
        {
            return;
        }

        if (gun.Vehicle == ent.Owner)
            args.Cancelled = true;
    }

    /// <summary>Орудие места <paramref name="slot"/>: сначала по записи машины, иначе — среди орудий, привязанных к ней.</summary>
    public bool TryGetWeapon(Entity<DHVehicleComponent> vehicle, string slot, out EntityUid weapon)
    {
        if (vehicle.Comp.WeaponEntities.TryGetValue(slot, out weapon) && Exists(weapon))
            return true;

        // Клиент не знает записи — ищет орудие с этим местом среди орудий машины.
        var query = EntityQueryEnumerator<DHVehicleGunComponent>();
        while (query.MoveNext(out var uid, out var gun))
        {
            if (gun.Vehicle == vehicle.Owner && gun.Slot == slot)
            {
                weapon = uid;
                return true;
            }
        }

        weapon = default;
        return false;
    }

    #endregion

    #region Стрельба

    private void OnGunShotOrigin(Entity<DHVehicleGunComponent> ent, ref DHGunShotOriginEvent args)
    {
        if (ent.Comp.Vehicle is not { } vehicle || !TryComp<GunComponent>(ent, out var gun) ||
            gun.ShootCoordinates is not { } aim)
        {
            return;
        }

        var xform = Transform(vehicle);
        var center = _transform.GetMapCoordinates(vehicle, xform);
        if (!TryComp<DHVehicleComponent>(vehicle, out var vehicleComp))
            return;

        Vector2 direction;
        // Башенное орудие стреляет вдоль ствола (текущий TurretAngle), а не в курсор —
        // иначе медленный traverse не чувствуется.
        if (ent.Comp.Turret)
        {
            direction = (_transform.GetWorldRotation(xform) + vehicleComp.TurretAngle).ToWorldVec();
        }
        else
        {
            var target = _transform.ToMapCoordinates(aim);
            if (target.MapId != center.MapId)
                return;

            direction = target.Position - center.Position;
            if (direction.LengthSquared() < 0.01f)
                direction = _transform.GetWorldRotation(xform).ToWorldVec();
        }

        // Снаряд появляется за краем корпуса в сторону цели (по диагонали корпус «длиннее», чем вылет ствола),
        // иначе он рвётся о собственную броню.
        direction = direction.Normalized();
        var distance = ent.Comp.MuzzleOffset;
        var local = (-_transform.GetWorldRotation(xform)).RotateVec(direction);
        var half = vehicleComp.HullHalfSize;
        var exitX = MathF.Abs(local.X) > 0.001f ? half.X / MathF.Abs(local.X) : float.MaxValue;
        var exitY = MathF.Abs(local.Y) > 0.001f ? half.Y / MathF.Abs(local.Y) : float.MaxValue;
        distance = MathF.Max(distance, MathF.Min(exitX, exitY) + 0.6f);

        var muzzle = center.Position + direction * distance;
        args.Origin = _transform.ToCoordinates(vehicle, new Robust.Shared.Map.MapCoordinates(muzzle, center.MapId));
    }

    /// <summary>Модули поддержки машины (сенсорный блок): темп и разброс всех её орудий.</summary>
    private void OnGunRefreshModifiers(Entity<DHVehicleGunComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.Vehicle is not { } vehicle || !TryComp<DHVehicleHardpointsComponent>(vehicle, out var hardpoints))
            return;

        args.FireRate *= hardpoints.GunFireRateMultiplier;
        args.MinAngle *= hardpoints.GunSpreadMultiplier;
        args.MaxAngle *= hardpoints.GunSpreadMultiplier;
    }

    private void OnGunAttemptShoot(Entity<DHVehicleGunComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled)
            return;

        // Разбитый модуль орудия не стреляет.
        if (ent.Comp.Disabled)
        {
            args.Cancelled = true;
            return;
        }

        // Сектор обстрела: бортовой порт бьёт только в свой борт.
        if (ent.Comp.Arc < 360f && ent.Comp.Vehicle is { } arcVehicle && TryComp<GunComponent>(ent, out var arcGun) &&
            arcGun.ShootCoordinates is { } arcAim &&
            TryGetTurretAngle(arcVehicle, _transform.ToMapCoordinates(arcAim), out var relative))
        {
            var off = (relative - Angle.FromDegrees(ent.Comp.ArcCenter)).Reduced().Theta;
            if (off > Math.PI)
                off -= 2 * Math.PI;

            if (Math.Abs(off) > Angle.FromDegrees(ent.Comp.Arc / 2f).Theta)
            {
                args.Cancelled = true;
                return;
            }
        }
    }

    /// <summary>Угол башни к корпусу, при котором она смотрит на <paramref name="target"/>.</summary>
    public bool TryGetTurretAngle(EntityUid vehicle, MapCoordinates target, out Angle angle)
    {
        angle = Angle.Zero;
        var xform = Transform(vehicle);
        if (xform.MapID != target.MapId)
            return false;

        var (center, rotation) = _transform.GetWorldPositionRotation(xform);
        var direction = target.Position - center;
        if (direction.LengthSquared() < 0.01f)
            return false;

        // Угол 0 — «на юг», как и спрайт корпуса.
        angle = (Angle.FromWorldVec(direction) - rotation).Reduced();
        return true;
    }

    /// <summary>Мгновенно ставит башню (обломки и т.п.) и синхронизирует желаемый угол.</summary>
    public void SetTurretAngle(Entity<DHVehicleComponent> vehicle, Angle angle)
    {
        angle = angle.Reduced();
        vehicle.Comp.TurretDesiredAngle = angle;
        if (Math.Abs((angle - vehicle.Comp.TurretAngle).Reduced().Theta) < 0.02)
            return;

        vehicle.Comp.TurretAngle = angle;
        Dirty(vehicle);
    }

    /// <summary>Наведение наводчика: башня доворачивается со скоростью <see cref="DHVehicleComponent.TurretMaxAngleSpeedDegrees"/>.</summary>
    public void SetTurretDesiredAngle(Entity<DHVehicleComponent> vehicle, Angle angle)
    {
        vehicle.Comp.TurretDesiredAngle = angle.Reduced();
        if (vehicle.Comp.TurretMaxAngleSpeedDegrees <= 0f)
            SetTurretAngle(vehicle, angle);
    }

    private static Angle ApproachTurretAngle(Angle current, Angle target, Angle maxStep)
    {
        var delta = (target - current).Reduced();
        if (Math.Abs(delta.Theta) <= maxStep.Theta)
            return target.Reduced();

        return (current + Math.Sign(delta.Theta) * maxStep).Reduced();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<DHVehicleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.TurretMaxAngleSpeedDegrees <= 0f)
                continue;

            var delta = (comp.TurretDesiredAngle - comp.TurretAngle).Reduced();
            if (Math.Abs(delta.Theta) < 0.01)
                continue;

            var step = Angle.FromDegrees(comp.TurretMaxAngleSpeedDegrees * frameTime);
            var next = ApproachTurretAngle(comp.TurretAngle, comp.TurretDesiredAngle, step);
            if (Math.Abs((next - comp.TurretAngle).Reduced().Theta) < 0.001)
                continue;

            comp.TurretAngle = next;
            Dirty(uid, comp);
        }
    }

    /// <summary>Наводчик башенного орудия: за каким пультом какой машины он работает.</summary>
    public bool TryGetTurretGunner(EntityUid user, out Entity<DHVehicleComponent> vehicle)
    {
        vehicle = default;
        if (!TryComp<DHVehicleCrewComponent>(user, out var crew) || crew.Station is not { } stationUid ||
            !TryComp<DHVehicleStationComponent>(stationUid, out var station) || station.User != user ||
            station.Role != DHVehicleSeatRole.Gunner || station.Weapon is not { } slot ||
            station.Vehicle is not { } vehicleUid || !TryComp<DHVehicleComponent>(vehicleUid, out var vehicleComp) ||
            !TryGetWeapon((vehicleUid, vehicleComp), slot, out var weapon) ||
            !TryComp<DHVehicleGunComponent>(weapon, out var gun) || !gun.Turret)
        {
            return false;
        }

        vehicle = (vehicleUid, vehicleComp);
        return true;
    }

    private void OnTurretAim(DHVehicleTurretAimEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || !TryTurretGunner(user, ev, out var vehicle))
            return;

        SetTurretDesiredAngle(vehicle, ev.Angle);
    }

    private bool TryTurretGunner(EntityUid user, DHVehicleTurretAimEvent ev, out Entity<DHVehicleComponent> vehicle)
    {
        return TryGetTurretGunner(user, out vehicle) && GetNetEntity(vehicle.Owner) == ev.Vehicle;
    }

    #endregion
}
