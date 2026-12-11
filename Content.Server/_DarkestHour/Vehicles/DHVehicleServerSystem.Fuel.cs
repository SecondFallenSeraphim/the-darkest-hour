using System.Numerics;
using Content.Shared._DarkestHour.Atmos.Fire;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Vehicles;

/// <summary>
/// Топливо наземной техники (осада п. 10, P2b): WeldingFuel как у авиации — расход при EngineRunning,
/// заправка из бака рядом / канистры в руках, пустой бак глохнет; крит с кормы — утечка и пожар.
/// </summary>
public sealed partial class DHVehicleServerSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private static readonly ProtoId<DHFlammableReagentPrototype> VehicleFuelFire = "WeldingFuel";

    private void InitializeFuel()
    {
        // ExaminedEvent for DHVehicleComponent is owned by shared DHVehicleSystem.
        SubscribeLocalEvent<DHVehicleComponent, GetVerbsEvent<AlternativeVerb>>(OnFuelVerbs);
        SubscribeLocalEvent<DHVehicleComponent, InteractUsingEvent>(OnFuelInteractUsing);
        SubscribeLocalEvent<DHVehicleComponent, DamageChangedEvent>(OnFuelDamaged);
        SubscribeLocalEvent<DHVehicleComponent, DHVehicleExaminedEvent>(OnFuelExamined);
    }

    public float GetFuel(Entity<DHVehicleComponent> ent, out float max)
    {
        max = 0f;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out _, out var solution))
            return 0f;

        max = solution.MaxVolume.Float();
        return solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent).Float();
    }

    /// <summary>Сжечь топливо; false — бак пуст (после списания или изначально).</summary>
    public bool BurnFuel(Entity<DHVehicleComponent> ent, float amount)
    {
        if (amount <= 0f)
            return GetFuel(ent, out _) > 0f;

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out var soln, out var solution))
            return false;

        if (solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent) <= FixedPoint2.Zero)
            return false;

        _solutions.RemoveReagent(soln.Value, ent.Comp.FuelReagent, FixedPoint2.New(amount));
        return solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent) > FixedPoint2.Zero;
    }

    public bool HasFuel(Entity<DHVehicleComponent> ent)
    {
        if (!ent.Comp.UsesFuel)
            return true;

        return GetFuel(ent, out _) > 0f;
    }

    private void OnFuelExamined(Entity<DHVehicleComponent> ent, ref DHVehicleExaminedEvent args)
    {
        if (!ent.Comp.UsesFuel)
            return;

        var fuel = GetFuel(ent, out var max);
        args.Args.PushMarkup(Loc.GetString("dh-vehicle-examine-fuel", ("fuel", (int) fuel), ("max", (int) max)), 9);
    }

    private void OnFuelVerbs(Entity<DHVehicleComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!ent.Comp.UsesFuel || !args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("dh-vehicle-verb-refuel"),
            Act = () => Refuel(ent, user),
            Priority = 2,
        });
    }

    private void OnFuelInteractUsing(Entity<DHVehicleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.UsesFuel)
            return;

        if (!TryGetFuelSource(args.Used, out _, out var sourceSolution) ||
            sourceSolution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent) <= FixedPoint2.Zero)
        {
            return;
        }

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out _, out var targetSolution))
            return;

        if (targetSolution.AvailableVolume <= FixedPoint2.Zero)
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("dh-vehicle-refuel-full"), ent, args.User);
            return;
        }

        if (!TryDrainFromSource(ent, args.Used, out var amount) || amount <= FixedPoint2.Zero)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-vehicle-refueled", ("amount", (int) amount.Float())), ent, args.User);
    }

    /// <summary>Заправка из бака с горючим рядом (как у штурмовика) или из грузовика-носителя.</summary>
    private void Refuel(Entity<DHVehicleComponent> ent, EntityUid user)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out var target, out var targetSolution))
            return;

        var space = targetSolution.AvailableVolume;
        if (space <= FixedPoint2.Zero)
        {
            _popup.PopupEntity(Loc.GetString("dh-vehicle-refuel-full"), ent, user);
            return;
        }

        foreach (var sourceUid in _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 3.5f))
        {
            if (sourceUid == ent.Owner)
                continue;

            if (!TryGetFuelSource(sourceUid, out var source, out var sourceSolution) ||
                source is not { } fuelSource ||
                target is not { } fuelTarget)
                continue;

            var available = sourceSolution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent);
            if (available <= FixedPoint2.Zero)
                continue;

            var amount = FixedPoint2.Min(available, space);
            _solutions.RemoveReagent(fuelSource, ent.Comp.FuelReagent, amount);
            _solutions.TryAddReagent(fuelTarget, ent.Comp.FuelReagent, amount, out _);
            _popup.PopupEntity(Loc.GetString("dh-vehicle-refueled", ("amount", (int) amount.Float())), ent, user);
            return;
        }

        _popup.PopupEntity(Loc.GetString("dh-vehicle-refuel-no-tank"), ent, user);
    }

    private bool TryDrainFromSource(Entity<DHVehicleComponent> ent, EntityUid sourceUid, out FixedPoint2 amount)
    {
        amount = FixedPoint2.Zero;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out var target, out var targetSolution))
            return false;

        var space = targetSolution.AvailableVolume;
        if (space <= FixedPoint2.Zero)
            return false;

        if (!TryGetFuelSource(sourceUid, out var source, out var sourceSolution) ||
            source is not { } fuelSource ||
            target is not { } fuelTarget)
            return false;

        var available = sourceSolution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent);
        if (available <= FixedPoint2.Zero)
            return false;

        amount = FixedPoint2.Min(available, space);
        _solutions.RemoveReagent(fuelSource, ent.Comp.FuelReagent, amount);
        _solutions.TryAddReagent(fuelTarget, ent.Comp.FuelReagent, amount, out _);
        return true;
    }

    /// <summary>
    /// Источник топлива: мировой бак (<see cref="ReagentTankComponent"/> + раствор tank), канистра техники
    /// или грузовик-носитель (UsesFuel + FuelCarrier).
    /// </summary>
    private bool TryGetFuelSource(
        EntityUid uid,
        out Entity<SolutionComponent>? source,
        out Solution sourceSolution)
    {
        source = null;
        sourceSolution = default!;

        if (HasComp<ReagentTankComponent>(uid) &&
            _solutions.TryGetSolution(uid, "tank", out var tankSoln, out var tankSolution))
        {
            source = tankSoln;
            sourceSolution = tankSolution;
            return true;
        }

        if (HasComp<DHVehicleFuelTankComponent>(uid) &&
            _solutions.TryGetSolution(uid, "tank", out var canSoln, out var canSolution))
        {
            source = canSoln;
            sourceSolution = canSolution;
            return true;
        }

        if (TryComp<DHVehicleComponent>(uid, out var carrier) &&
            carrier.UsesFuel &&
            carrier.FuelCarrier &&
            _solutions.TryGetSolution(uid, carrier.FuelSolution, out var vehicleSoln, out var vehicleSolution))
        {
            source = vehicleSoln;
            sourceSolution = vehicleSolution;
            return true;
        }

        return false;
    }

    private void OnFuelDamaged(Entity<DHVehicleComponent> ent, ref DamageChangedEvent args)
    {
        if (!ent.Comp.UsesFuel || !args.DamageIncreased || args.DamageDelta is null)
            return;

        var total = 0f;
        foreach (var value in args.DamageDelta.DamageDict.Values)
        {
            if (value.Float() > 0f)
                total += value.Float();
        }

        if (total < ent.Comp.FuelLeakDamage)
            return;

        if (!IsRearHit(ent, args.Origin))
            return;

        if (GetFuel(ent, out _) <= 0f)
            return;

        // Утечка: слить часть бака и поджечь корму.
        BurnFuel(ent, ent.Comp.FuelLeakAmount);
        _popup.PopupEntity(Loc.GetString("dh-vehicle-fuel-leak"), ent, PopupType.MediumCaution);
        IgniteFuelLeak(ent);
    }

    private bool IsRearHit(Entity<DHVehicleComponent> ent, EntityUid? origin)
    {
        Vector2? world = null;

        if (TryComp<DHVehicleHardpointsComponent>(ent, out var hardpoints) &&
            hardpoints.HitOffset is { } offset &&
            hardpoints.HitTick == _timing.CurTick)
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

        if (world is not { } w || w.LengthSquared() < 0.0001f)
            return false;

        var local = (-_transform.GetWorldRotation(ent)).RotateVec(w);
        var along = Vector2.Dot(local, Angle.Zero.ToWorldVec());
        var across = MathF.Abs(Angle.Zero.ToWorldVec().X * local.Y - Angle.Zero.ToWorldVec().Y * local.X);
        // Корма: удар сзади сильнее, чем сбоку.
        return along < 0f && MathF.Abs(along) >= across;
    }

    private void IgniteFuelLeak(Entity<DHVehicleComponent> ent)
    {
        if (!_proto.TryIndex(VehicleFuelFire, out var fuel))
            return;

        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        // Корма машины в её локальных координатах (нос — Angle.Zero / юг спрайта).
        var rearLocal = new Vector2(0f, ent.Comp.HullHalfSize.Y + 0.4f);
        var rearCoords = new EntityCoordinates(ent, rearLocal);
        var tile = _map.TileIndicesFor(grid, gridComp, rearCoords);
        _fire.SpawnFire(grid, tile, fuel, _random.NextFloat(12f, 22f));
        if (GetFuel(ent, out _) > 10f)
            _fire.SpawnFire(grid, tile + new Vector2i(0, 1), fuel, _random.NextFloat(8f, 14f));
    }
}
