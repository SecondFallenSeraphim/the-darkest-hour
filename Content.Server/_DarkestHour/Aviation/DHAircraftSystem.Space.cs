using System.Numerics;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Aviation;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._DarkestHour.Aviation;

/// <summary>
/// Космический полёт тяжёлого истребителя (2026-12-11): взлёт с палубы в вакууме, набор из атмосферы и спуск
/// обратно. В <see cref="DHAircraftState.Space"/> оружие молчит, ПВО/ПКО цель не берут.
/// </summary>
public sealed partial class DHAircraftSystem
{
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private DHLandingSystem _landing = default!;

    /// <summary>Высота над телом при наборе без авианосца рядом, м.</summary>
    private const float SpaceAscentAltitude = 1500f;

    /// <summary>Самолёт в вакууме звёздной системы (явное состояние или возврат на палубу в космосе).</summary>
    public bool IsSpaceborne(Entity<DHAircraftComponent> ent)
    {
        return IsSpaceborne(ent.Comp, Transform(ent).MapUid);
    }

    public bool IsSpaceborne(DHAircraftComponent comp, EntityUid? map)
    {
        if (comp.State == DHAircraftState.Space)
            return true;

        // Возврат на палубу в космосе: Returning на карте системы тоже «в космосе» для оружия и ПВО.
        if (comp.State == DHAircraftState.Returning && map != null)
            return !HasComp<DHPlanetAtmosphereMapComponent>(map);

        return false;
    }

    private string? ClimbBlocker(Entity<DHAircraftComponent> ent)
    {
        if (!ent.Comp.CanSpace)
            return "dh-aircraft-blocker-no-space";
        if (ent.Comp.State is not (DHAircraftState.Airborne or DHAircraftState.Returning))
            return "dh-aircraft-climb-blocker-state";
        if (GetFuel(ent, out _) < ent.Comp.SpaceClimbFuel)
            return "dh-aircraft-climb-blocker-fuel";
        if (!TryComp<DHPlanetAtmosphereMapComponent>(Transform(ent).MapUid, out _))
            return "dh-aircraft-climb-blocker-atmosphere";
        return null;
    }

    private string? DescendBlocker(Entity<DHAircraftComponent> ent)
    {
        if (!ent.Comp.CanSpace)
            return "dh-aircraft-blocker-no-space";
        if (ent.Comp.State != DHAircraftState.Space)
            return "dh-aircraft-descend-blocker-state";
        if (GetFuel(ent, out _) < ent.Comp.SpaceDescendFuel)
            return "dh-aircraft-descend-blocker-fuel";
        if (ResolveDescendTarget(ent) == null)
            return "dh-aircraft-descend-blocker-body";
        return null;
    }

    private void OnClimbMessage(Entity<DHAircraftComponent> ent, ref DHAircraftClimbMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        if (ClimbBlocker(ent) is { } blocker)
        {
            Notify(ent, Loc.GetString(blocker), true);
            return;
        }

        if (!TryClimbToSpace(ent))
            Notify(ent, Loc.GetString("dh-aircraft-climb-failed"), true);
    }

    private void OnDescendMessage(Entity<DHAircraftComponent> ent, ref DHAircraftDescendMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        if (DescendBlocker(ent) is { } blocker)
        {
            Notify(ent, Loc.GetString(blocker), true);
            return;
        }

        if (!TryDescendToAtmosphere(ent))
            Notify(ent, Loc.GetString("dh-aircraft-descend-failed"), true);
    }

    /// <summary>Атмосфера → космос: сохранить точку, выйти на карту системы рядом с телом или авианосцем.</summary>
    private bool TryClimbToSpace(Entity<DHAircraftComponent> ent)
    {
        var xform = Transform(ent);
        if (!TryComp<DHPlanetAtmosphereMapComponent>(xform.MapUid, out var atmosphere) ||
            _celestial.GetSystemMap(atmosphere.System) is not { } systemMap ||
            !_celestial.TryGetSystem(systemMap, out var system, out var origin))
        {
            return false;
        }

        var body = system.Bodies.Find(b => b.Id == atmosphere.Body);
        if (body == null)
            return false;

        if (!BurnFuel(ent, ent.Comp.SpaceClimbFuel))
            return false;

        ent.Comp.SpaceSystem = atmosphere.System;
        ent.Comp.SpaceBody = atmosphere.Body;
        ent.Comp.SpaceAtmospherePoint = _transform.GetWorldPosition(xform);

        var world = SpaceExitPoint(ent, systemMap, origin, body);
        PlaceInSpace(ent, systemMap, world, _transform.GetWorldRotation(xform));
        Notify(ent, Loc.GetString("dh-aircraft-climbed"));
        UpdateUi(ent);
        return true;
    }

    /// <summary>Космос → атмосфера: к телу в досягаемости (сохранённому или ближайшему).</summary>
    private bool TryDescendToAtmosphere(Entity<DHAircraftComponent> ent)
    {
        if (ResolveDescendTarget(ent) is not { } target)
            return false;

        if (!BurnFuel(ent, ent.Comp.SpaceDescendFuel))
            return false;

        var point = ent.Comp.SpaceAtmospherePoint ?? CarrierAtmospherePoint(target.Atmosphere)
                    ?? Vector2.Zero;
        PlaceInAtmosphere(ent, target.Atmosphere, point);
        Notify(ent, Loc.GetString("dh-aircraft-descended"));
        UpdateUi(ent);
        return true;
    }

    private (EntityUid Atmosphere, string System, string Body)? ResolveDescendTarget(Entity<DHAircraftComponent> ent)
    {
        var xform = Transform(ent);
        if (!_celestial.TryGetSystem(xform.MapUid, out var system, out var origin))
            return null;

        var position = _transform.GetWorldPosition(xform) - origin;

        // Сначала тело, с которого ушли (если ещё в диапазоне).
        if (ent.Comp.SpaceSystem == system.ID && ent.Comp.SpaceBody is { } remembered)
        {
            var body = system.Bodies.Find(b => b.Id == remembered);
            if (body is { Landable: true } &&
                Vector2.Distance(position, body.Position) - body.Radius <= ent.Comp.SpaceDescendRange &&
                _landing.EnsureAtmosphere(system.ID, body.Id) is { } rememberedAtmo)
            {
                return (rememberedAtmo, system.ID, body.Id);
            }
        }

        DHCelestialBody? best = null;
        var bestAltitude = float.MaxValue;
        foreach (var body in system.Bodies)
        {
            if (!body.Landable)
                continue;

            var altitude = Vector2.Distance(position, body.Position) - body.Radius;
            if (altitude > ent.Comp.SpaceDescendRange || altitude >= bestAltitude)
                continue;

            best = body;
            bestAltitude = altitude;
        }

        if (best == null || _landing.EnsureAtmosphere(system.ID, best.Id) is not { } atmosphere)
            return null;

        return (atmosphere, system.ID, best.Id);
    }

    /// <summary>Точка выхода в космос: у авианосца на карте системы, иначе над телом.</summary>
    private Vector2 SpaceExitPoint(Entity<DHAircraftComponent> ent, EntityUid systemMap, Vector2 origin, DHCelestialBody body)
    {
        if (ent.Comp.Lift is { } lift && Exists(lift))
        {
            var liftMap = _carrierDecks.BaseMap(Transform(lift).MapUid);
            if (liftMap == systemMap)
            {
                var liftXform = Transform(lift);
                return _transform.GetWorldPosition(liftXform) +
                       liftXform.LocalRotation.RotateVec(Vector2.UnitY) * 8f;
            }
        }

        EntityUid? nearest = null;
        var nearestDist = float.MaxValue;
        var bodyWorld = origin + body.Position;
        var shuttles = EntityQueryEnumerator<ShuttleComponent, TransformComponent, MapGridComponent>();
        while (shuttles.MoveNext(out var uid, out _, out var cx, out _))
        {
            if (cx.MapUid != systemMap)
                continue;

            var world = _transform.GetWorldPosition(cx);
            var dist = Vector2.Distance(world, bodyWorld);
            if (dist >= nearestDist)
                continue;

            nearest = uid;
            nearestDist = dist;
        }

        if (nearest != null)
            return _transform.GetWorldPosition(nearest.Value) + Vector2.UnitY * 12f;

        var dir = body.Position.LengthSquared() > 1f ? -Vector2.Normalize(body.Position) : Vector2.UnitY;
        return origin + body.Position + dir * (body.Radius + SpaceAscentAltitude);
    }

    private Vector2? CarrierAtmospherePoint(EntityUid atmosphereMap)
    {
        var lifts = EntityQueryEnumerator<DHAircraftLiftComponent, TransformComponent>();
        while (lifts.MoveNext(out _, out _, out var xform))
        {
            if (_carrierDecks.BaseMap(xform.MapUid) == atmosphereMap)
                return _transform.GetWorldPosition(xform);
        }

        return null;
    }

    private void PlaceInSpace(Entity<DHAircraftComponent> ent, EntityUid systemMap, Vector2 world, Angle rotation)
    {
        _transform.SetCoordinates(ent, new EntityCoordinates(systemMap, world));
        _transform.SetWorldRotation(ent, rotation);
        _physics.SetCanCollide(ent, false);
        ent.Comp.Heading = rotation;
        ent.Comp.State = DHAircraftState.Space;
        Dirty(ent);
        SetControl(ent, true);
    }

    private void PlaceInAtmosphere(Entity<DHAircraftComponent> ent, EntityUid atmosphere, Vector2 point)
    {
        var rotation = ent.Comp.Heading;
        _transform.SetCoordinates(ent, new EntityCoordinates(atmosphere, point));
        _transform.SetWorldRotation(ent, rotation);
        _physics.SetCanCollide(ent, false);
        ent.Comp.State = DHAircraftState.Airborne;
        ent.Comp.SpaceAtmospherePoint = null;
        Dirty(ent);
        SetControl(ent, true);
    }

    /// <summary>Состояние полёта после отмены автопилота: космос или атмосфера по карте.</summary>
    private DHAircraftState CruiseStateForMap(EntityUid? map)
    {
        return HasComp<DHPlanetAtmosphereMapComponent>(map) ? DHAircraftState.Airborne : DHAircraftState.Space;
    }
}
