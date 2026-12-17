using System.Numerics;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// Орбита авианосца Осады на <see cref="DHPlanetCampaignStateComponent"/>:
/// тик AngularRate, API двигателей (TDH-28), покрытие для ОБ/ПКО/РЭБ, оверлей карты разрыва.
/// </summary>
public sealed partial class DHCarrierOrbitSystem : EntitySystem
{
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private TimeSpan _lastTick;

    public override void Initialize()
    {
        base.Initialize();
        _lastTick = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var dt = (float) (now - _lastTick).TotalSeconds;
        _lastTick = now;
        if (dt <= 0f || dt > 5f)
            return;

        var query = EntityQueryEnumerator<DHPlanetCampaignStateComponent>();
        while (query.MoveNext(out var uid, out var campaign))
        {
            var orbit = campaign.Orbit;
            if (MathF.Abs(orbit.AngularRate) < 1e-8f)
                continue;

            SetOrbitAngle(uid, orbit.OrbitAngle + orbit.AngularRate * dt, campaign);
        }
    }

    /// <summary>Кампания на сущности правила; S0 stub Terminus на весь диск.</summary>
    public Entity<DHPlanetCampaignStateComponent> EnsureCampaign(EntityUid rule, string? system = null,
        string? body = null)
    {
        var campaign = EnsureComp<DHPlanetCampaignStateComponent>(rule);
        if (system != null)
            campaign.System = system;
        if (body != null)
            campaign.Body = body;

        // Sectors могут быть пустыми до sector-graph load; пояса всё равно каноничны через OpsZone.
        if (campaign.Orbit.CoverageHalfAngle <= 0f)
            campaign.Orbit.CoverageHalfAngle = DHCarrierOpsZone.OpsArcHalfWidth;

        if (campaign.Sectors.Count > 0)
            DHCarrierOpsZone.ApplyBelts(campaign.Sectors, Loc.GetString);

        RefreshOverSector(campaign);
        return (rule, campaign);
    }

    /// <summary>Привязать корпус авианосца к кампании (после SetupCarrier).</summary>
    public void BindCarrier(EntityUid rule, EntityUid hull, DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(rule, ref campaign))
            return;

        campaign.CarrierHull = hull;
        if (campaign.Orbit.Mode is DHCarrierOrbitMode.HighOrbit or DHCarrierOrbitMode.SectorStation)
            campaign.Orbit.Mode = DHCarrierOrbitMode.HighOrbit;

        // Осада стартует уже «на орбите» целевого тела; свободный выход с орбиты — через Park here / Transit.
        campaign.Orbit.OrbitEngaged = true;
        RefreshOverSector(campaign);
    }

    /// <summary>API манёвра (TDH-28): долгота в градусах [0, 360) → <see cref="DHCarrierOrbitState.OrbitAngle"/>.</summary>
    public void SetLongitude(EntityUid ruleOrCampaign, float longitudeDegrees,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        SetOrbitAngle(ruleOrCampaign, DHCarrierOrbitMath.ToRadians(longitudeDegrees), campaign);
    }

    /// <summary>API: выставить угол орбиты в радианах.</summary>
    public void SetOrbitAngle(EntityUid ruleOrCampaign, float orbitAngleRadians,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        campaign.Orbit.OrbitAngle = DHCarrierOrbitMath.Normalize(orbitAngleRadians);
        RefreshOverSector(campaign);
    }

    /// <summary>API марша (TDH-28): угловая скорость в °/с.</summary>
    public void SetAngularRate(EntityUid ruleOrCampaign, float degreesPerSecond,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        campaign.Orbit.AngularRate = degreesPerSecond * (MathF.PI / 180f);
    }

    /// <summary>API марша (TDH-28): угловая скорость в рад/с.</summary>
    public void SetAngularRateRadians(EntityUid ruleOrCampaign, float radiansPerSecond,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        campaign.Orbit.AngularRate = radiansPerSecond;
    }

    /// <summary>API марша (TDH-28): пунктирный путь на карте разрыва; null/пусто — сброс.</summary>
    public void SetTransitPath(EntityUid ruleOrCampaign, List<Vector2>? pathWorld,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        campaign.Orbit.TransitPath = pathWorld != null ? new List<Vector2>(pathWorld) : new();
        campaign.Orbit.Mode = campaign.Orbit.TransitPath.Count > 0
            ? DHCarrierOrbitMode.Transit
            : campaign.Orbit.Mode == DHCarrierOrbitMode.Transit
                ? DHCarrierOrbitMode.HighOrbit
                : campaign.Orbit.Mode;
    }

    public void ClearTransitPath(EntityUid ruleOrCampaign, DHPlanetCampaignStateComponent? campaign = null) =>
        SetTransitPath(ruleOrCampaign, null, campaign);

    public bool TryGetCampaign(out Entity<DHPlanetCampaignStateComponent> ent)
    {
        var query = EntityQueryEnumerator<DHPlanetCampaignStateComponent>();
        while (query.MoveNext(out var uid, out var campaign))
        {
            ent = (uid, campaign);
            return true;
        }

        ent = default;
        return false;
    }

    public bool TryGetOrbit(out DHCarrierOrbitState orbit)
    {
        if (TryGetCampaign(out var ent))
        {
            orbit = ent.Comp.Orbit;
            return true;
        }

        orbit = default!;
        return false;
    }

    /// <summary>ОБ / РЭБ: покрытие включает долготу точки поверхности.</summary>
    public bool CoversSurfacePoint(Vector2 surfaceXy)
    {
        return TryGetOrbit(out var orbit) && DHCarrierOrbitMath.CoversPoint(orbit, surfaceXy);
    }

    /// <summary>ПКО / ПВО: авианосец «над» долготой орудия (та же дуга покрытия).</summary>
    public bool CarrierOverGun(Vector2 gunSurfaceXy) => CoversSurfacePoint(gunSurfaceXy);

    /// <summary>
    /// Есть ли живая кампания с орбитой. Если нет — гейт не применяем (не Осада / stub UI only).
    /// </summary>
    public bool HasLiveOrbit() => TryGetCampaign(out _);

    public void RefreshOverSector(DHPlanetCampaignStateComponent campaign)
    {
        var orbit = campaign.Orbit;
        if (orbit.Mode is DHCarrierOrbitMode.Transit or DHCarrierOrbitMode.ParkedExternal)
        {
            orbit.OverSector = null;
            return;
        }

        // Канон: λ → пояс 3×3 или OutsideOps (null). Не падать на sectors[0].
        orbit.OverSector = DHCarrierOpsZone.SectorAtLongitude(orbit.OrbitAngle);

        if (orbit.Mode is DHCarrierOrbitMode.AtmosphereHover)
            return;

        if (orbit.OverSector != null)
        {
            if (orbit.Mode == DHCarrierOrbitMode.HighOrbit)
                orbit.Mode = DHCarrierOrbitMode.SectorStation;
        }
        else if (orbit.Mode == DHCarrierOrbitMode.SectorStation)
        {
            orbit.Mode = DHCarrierOrbitMode.HighOrbit;
        }
    }

    /// <summary>Оверлей орбиты для карты разрыва.</summary>
    public DHRiftNavOrbitOverlay? BuildNavOverlay(DHStarSystemPrototype system, string? viewedSystemId)
    {
        if (!TryGetCampaign(out var ent))
            return null;

        var campaign = ent.Comp;
        if (viewedSystemId != campaign.System || system.ID != campaign.System)
            return null;

        var body = system.Bodies.Find(b => b.Id == campaign.Body);
        if (body == null)
            return null;

        var orbit = campaign.Orbit;
        // Кольцо «на орбите» только после Park/Orbit (OrbitEngaged) и вне чистого Transit/ParkedExternal.
        var showRing = orbit.OrbitEngaged &&
                       orbit.Mode is DHCarrierOrbitMode.HighOrbit
                           or DHCarrierOrbitMode.SectorStation
                           or DHCarrierOrbitMode.AtmosphereHover;
        var hasPath = orbit.TransitPath.Count > 0;
        if (!showRing && !hasPath)
            return null;

        var marker = DHCarrierOrbitMath.OrbitMarkerPosition(body.Position, body.Radius, orbit.DisplayOrbitAltitude,
            orbit.OrbitAngle);

        // Во время / после физического транзита маркер = реальная позиция корпуса в координатах системы.
        if (campaign.CarrierHull is { } hullUid && Exists(hullUid) &&
            _celestial.GetSystemMap(campaign.System) is { } map &&
            _celestial.TryGetSystem(map, out _, out var origin) &&
            (orbit.Mode is DHCarrierOrbitMode.Transit or DHCarrierOrbitMode.ParkedExternal || hasPath || !showRing))
        {
            marker = _transform.GetWorldPosition(hullUid) - origin;
        }

        var path = hasPath ? new List<Vector2>(orbit.TransitPath) : null;
        var name = campaign.CarrierHull is { } namedHull && Exists(namedHull)
            ? MetaData(namedHull).EntityName
            : Loc.GetString("dh-assault-carrier-name");

        var rateDeg = showRing ? DHCarrierOverflight.ToDegreesPerSec(orbit.AngularRate) : 0f;
        string? pathText = showRing
            ? DHCarrierOverflight.FormatPath(orbit.AngularRate, DHCarrierOverflight.LocalizeSectorId)
            : null;

        return new DHRiftNavOrbitOverlay(
            body.Id,
            body.Position,
            body.Radius + orbit.DisplayOrbitAltitude,
            DHCarrierOrbitMath.ToDegrees(orbit.OrbitAngle),
            name,
            marker,
            path,
            showRing ? orbit.OverSector : null,
            rateDeg,
            pathText,
            showOrbitRing: showRing);
    }
}
