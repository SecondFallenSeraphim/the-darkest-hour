using System.Numerics;
using Content.Server._DarkestHour.Recon;
using Content.Shared._DarkestHour.AntiTank;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Vehicles;

/// <summary>
/// Бортовой EW suite (MVP РЭБ 2026-12-10): LWR — popup экипажу о пуске пехотного ПТУР в секторе и один авто-дым.
/// Не полный бортовой jammer.
/// </summary>
public sealed partial class DHVehicleServerSystem
{
    private static readonly TimeSpan LwrPopupCooldown = TimeSpan.FromSeconds(8);

    private readonly Dictionary<EntityUid, TimeSpan> _lwrPopupCooldown = new();

    private void InitializeEw()
    {
        SubscribeLocalEvent<DHArtilleryFiredEvent>(OnEwArtilleryFired);
    }

    private void OnEwArtilleryFired(DHArtilleryFiredEvent args)
    {
        // Только пехотный ПТУР (проводной) — vehicle F&F не ломается jam’ом, но LWR ловит ATGM launch.
        if (!HasComp<DHATGMComponent>(args.Gun))
            return;

        var gunXform = Transform(args.Gun);
        var gunPos = _transform.GetWorldPosition(gunXform);
        var gunMap = gunXform.MapUid;
        var now = _timing.CurTime;

        var vehicles = EntityQueryEnumerator<DHVehicleComponent, TransformComponent>();
        while (vehicles.MoveNext(out var vehicleUid, out var vehicle, out var xform))
        {
            if (!vehicle.EwSuite || TerminatingOrDeleted(vehicleUid) || xform.MapUid != gunMap)
                continue;

            // Свой пуск не предупреждает.
            if (args.Faction is { } launchFaction && launchFaction == vehicle.Faction)
                continue;

            var vehiclePos = _transform.GetWorldPosition(xform);
            var offset = gunPos - vehiclePos;
            var distance = offset.Length();
            if (distance > vehicle.EwLwrRange || distance < 0.5f)
                continue;

            var facing = _transform.GetWorldRotation(xform).ToWorldVec();
            if (facing.LengthSquared() < 0.0001f)
                continue;

            var toLaunch = offset / distance;
            var cos = MathF.Cos(MathHelper.DegreesToRadians(vehicle.EwLwrHalfAngle));
            if (Vector2.Dot(Vector2.Normalize(facing), toLaunch) < cos)
                continue;

            WarnCrewLwr(vehicleUid, vehicle, now);
            TryAutoSmoke((vehicleUid, vehicle));
        }
    }

    private void WarnCrewLwr(EntityUid vehicleUid, DHVehicleComponent vehicle, TimeSpan now)
    {
        if (_lwrPopupCooldown.TryGetValue(vehicleUid, out var next) && next > now)
            return;

        _lwrPopupCooldown[vehicleUid] = now + LwrPopupCooldown;
        var text = Loc.GetString("dh-vehicle-ew-lwr-atgm");

        var stations = EntityQueryEnumerator<DHVehicleStationComponent>();
        var warned = false;
        while (stations.MoveNext(out var stationUid, out var station))
        {
            if (station.Vehicle != vehicleUid || station.User is not { } user)
                continue;

            _popup.PopupEntity(text, stationUid, user, PopupType.LargeCaution);
            warned = true;
        }

        // Если никто не за пультом — popup у люка/корпуса, чтобы было слышно в отсеке рядом.
        if (!warned)
        {
            if (vehicle.InteriorGrid is { } grid && Exists(grid))
                _popup.PopupCoordinates(text, new EntityCoordinates(grid, vehicle.InteriorEntry), PopupType.LargeCaution);
            else
                _popup.PopupEntity(text, vehicleUid, PopupType.LargeCaution);
        }
    }

    private void TryAutoSmoke(Entity<DHVehicleComponent> ent)
    {
        if (!TryComp<DHVehicleHardpointsComponent>(ent, out var hardpoints) ||
            GetModule((ent.Owner, hardpoints), DHHardpointSlot.Support) is not { } module ||
            !module.Comp.EwSuite || module.Comp.Broken || module.Comp.AutoSmokeRemaining <= 0)
        {
            return;
        }

        module.Comp.AutoSmokeRemaining--;
        Dirty(module.Owner, module.Comp);

        var center = _transform.GetMapCoordinates(ent);
        // Один заряд с кормы (не полный кольцевой залп дымовых гранатомётов).
        var back = -_transform.GetWorldRotation(ent).ToWorldVec();
        if (back.LengthSquared() < 0.0001f)
            back = new Vector2(0f, -1f);
        else
            back = Vector2.Normalize(back);

        Spawn(SmokeCharge, new MapCoordinates(center.Position + back * 3f, center.MapId));
        Spawn(SmokeCharge, new MapCoordinates(center.Position + back * 3f +
            new Vector2(-back.Y, back.X) * 1.5f, center.MapId));
        Spawn(SmokeCharge, new MapCoordinates(center.Position + back * 3f +
            new Vector2(back.Y, -back.X) * 1.5f, center.MapId));

        var stations = EntityQueryEnumerator<DHVehicleStationComponent>();
        while (stations.MoveNext(out var stationUid, out var station))
        {
            if (station.Vehicle != ent.Owner || station.User is not { } user)
                continue;

            _popup.PopupEntity(Loc.GetString("dh-vehicle-ew-auto-smoke"), stationUid, user, PopupType.Medium);
        }
    }
}
