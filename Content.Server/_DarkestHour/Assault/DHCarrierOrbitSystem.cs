using System.Numerics;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// Орбита авианосца Осады на <see cref="DHPlanetCampaignStateComponent"/>:
/// тик AngularRate → λ / OverSector (ops-zone belts), AtmosphereHover timer → crash,
/// API двигателей (TDH-28), покрытие для ОБ/ПКО/РЭБ, оверлей карты разрыва.
/// </summary>
public sealed class DHCarrierOrbitSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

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
            SyncModeFromCarrier(campaign);
            TickAtmosphereHover(uid, campaign, dt);

            var orbit = campaign.Orbit;
            if (MathF.Abs(orbit.AngularRate) < 1e-8f)
            {
                // Даже без вращения держим OverSector согласованным с Mode.
                if (orbit.Mode is not (DHCarrierOrbitMode.Transit or DHCarrierOrbitMode.ParkedExternal))
                    RefreshOverSector(campaign);
                continue;
            }

            SetOrbitAngle(uid, orbit.OrbitAngle + orbit.AngularRate * dt, campaign);
        }
    }

    /// <summary>Кампания на сущности правила; сидит 3×3 ops belts если секторы ещё пусты.</summary>
    public Entity<DHPlanetCampaignStateComponent> EnsureCampaign(EntityUid rule, string? system = null,
        string? body = null)
    {
        var campaign = EnsureComp<DHPlanetCampaignStateComponent>(rule);
        if (system != null)
            campaign.System = system;
        if (body != null)
            campaign.Body = body;

        if (campaign.Orbit.CoverageHalfAngle <= 0f)
            campaign.Orbit.CoverageHalfAngle = MathF.PI / 2f;

        EnsureOpsZoneBelts(campaign);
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

        EnsureOpsZoneBelts(campaign);
        SyncModeFromCarrier(campaign);
        RefreshOverSector(campaign);
    }

    /// <summary>Назначить / обновить CenterAngle±HalfWidth и OpsX/OpsY по канону <see cref="DHCarrierOpsZone"/>.</summary>
    public void EnsureOpsZoneBelts(DHPlanetCampaignStateComponent campaign)
    {
        DHCarrierOpsZone.ApplyBelts(campaign.Sectors, static id => Loc.GetString(id));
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

    /// <summary>API: режим орбиты (атмосфера / высокая / станция…). Сброс hover-таймера при уходе из атмосферы.</summary>
    public void SetOrbitMode(EntityUid ruleOrCampaign, DHCarrierOrbitMode mode,
        DHPlanetCampaignStateComponent? campaign = null)
    {
        if (!Resolve(ruleOrCampaign, ref campaign))
            return;

        ApplyMode(campaign, mode);
        RefreshOverSector(campaign);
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

        if (campaign.Orbit.Mode != DHCarrierOrbitMode.AtmosphereHover)
            campaign.Orbit.AtmosphereHoverElapsed = TimeSpan.Zero;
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

        EnsureOpsZoneBelts(campaign);

        if (campaign.Sectors.Count > 0)
        {
            // Вне поясов ops-zone → null (OutsideOps). Не подставляем sectors[0].
            orbit.OverSector = DHCarrierOrbitMath.SectorAt(campaign.Sectors, orbit.OrbitAngle);
        }
        else
        {
            orbit.OverSector = DHCarrierOpsZone.SectorAtLongitude(orbit.OrbitAngle);
        }

        if (orbit.Mode == DHCarrierOrbitMode.AtmosphereHover)
            return;

        if (orbit.OverSector != null)
            orbit.Mode = DHCarrierOrbitMode.SectorStation;
        else if (orbit.Mode == DHCarrierOrbitMode.SectorStation)
            orbit.Mode = DHCarrierOrbitMode.HighOrbit;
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
        var marker = DHCarrierOrbitMath.OrbitMarkerPosition(body.Position, body.Radius, orbit.DisplayOrbitAltitude,
            orbit.OrbitAngle);
        var path = orbit.TransitPath.Count > 0 ? new List<Vector2>(orbit.TransitPath) : null;
        var name = campaign.CarrierHull is { } hull && Exists(hull)
            ? MetaData(hull).EntityName
            : Loc.GetString("dh-assault-carrier-name");

        return new DHRiftNavOrbitOverlay(
            body.Id,
            body.Position,
            body.Radius + orbit.DisplayOrbitAltitude,
            DHCarrierOrbitMath.ToDegrees(orbit.OrbitAngle),
            name,
            marker,
            path);
    }

    private void SyncModeFromCarrier(DHPlanetCampaignStateComponent campaign)
    {
        if (campaign.CarrierHull is not { } hull || !Exists(hull) || TerminatingOrDeleted(hull))
            return;

        if (!TryComp<DHAssaultCarrierComponent>(hull, out var carrier))
            return;

        if (carrier.Downed)
        {
            ApplyMode(campaign, DHCarrierOrbitMode.ParkedExternal);
            campaign.Orbit.OverSector = null;
            return;
        }

        var orbit = campaign.Orbit;
        if (orbit.Mode is DHCarrierOrbitMode.Transit)
            return;

        var map = Transform(hull).MapUid;
        var inAtmosphere = map != null &&
                           (HasComp<DHPlanetAtmosphereMapComponent>(map) ||
                            HasComp<DHPlanetSurfaceMapComponent>(map));

        if (inAtmosphere)
            ApplyMode(campaign, DHCarrierOrbitMode.AtmosphereHover);
        else if (orbit.Mode == DHCarrierOrbitMode.AtmosphereHover)
            ApplyMode(campaign, orbit.OverSector != null
                ? DHCarrierOrbitMode.SectorStation
                : DHCarrierOrbitMode.HighOrbit);
    }

    private void ApplyMode(DHPlanetCampaignStateComponent campaign, DHCarrierOrbitMode mode)
    {
        var orbit = campaign.Orbit;
        if (orbit.Mode == mode)
            return;

        if (orbit.Mode == DHCarrierOrbitMode.AtmosphereHover && mode != DHCarrierOrbitMode.AtmosphereHover)
            orbit.AtmosphereHoverElapsed = TimeSpan.Zero;

        orbit.Mode = mode;
    }

    private void TickAtmosphereHover(EntityUid campaignUid, DHPlanetCampaignStateComponent campaign, float dt)
    {
        var orbit = campaign.Orbit;
        if (orbit.Mode != DHCarrierOrbitMode.AtmosphereHover)
            return;

        if (campaign.CarrierHull is not { } hull || !Exists(hull))
            return;

        if (!TryComp<DHAssaultCarrierComponent>(hull, out var carrier) || carrier.Downed || carrier.CrashAt != null)
            return;

        orbit.AtmosphereHoverElapsed += TimeSpan.FromSeconds(dt);
        if (orbit.AtmosphereHoverElapsed < DHCarrierOpsZone.AtmosphereHoverLimit)
            return;

        orbit.AtmosphereHoverElapsed = DHCarrierOpsZone.AtmosphereHoverLimit;
        // Premature crash через существующий pipeline Assault (Down → CrashAt → Impact).
        var ev = new DHCarrierAtmosphereTimeoutEvent();
        RaiseLocalEvent(hull, ref ev);
    }
}
