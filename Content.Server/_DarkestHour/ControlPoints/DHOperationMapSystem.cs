using Content.Server._DarkestHour.Assault;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.ControlPoints;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.ControlPoints;

/// <summary>
/// Снимок «Карты операции» для tacmap: читает <see cref="DHPlanetCampaignStateComponent"/> /
/// <see cref="DHCarrierOrbitState"/>, иначе stub из зон захвата + эвристика орбиты авианосца.
/// Граф секторов заполнит отдельный PR — имена компонентов/типов уже согласованы с proposals.
/// </summary>
public sealed class DHOperationMapSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    private const string StubSectorId = "terminus";

    public DHOperationMapState Build()
    {
        if (TryGetCampaign(out var campaign) && campaign.Sectors.Count > 0)
            return FromCampaign(campaign);

        // Секторы ещё stub (tacmap), но орбита уже может быть живой (S0 DHCarrierOrbitSystem).
        var stub = BuildStub();
        if (TryGetCampaign(out campaign))
        {
            stub.Orbit = CloneOrbit(campaign.Orbit);
            stub.StatusText = Loc.GetString("dh-operation-map-status-orbit-live");
        }

        return stub;
    }

    private bool TryGetCampaign(out DHPlanetCampaignStateComponent campaign)
    {
        var query = EntityQueryEnumerator<DHPlanetCampaignStateComponent>();
        while (query.MoveNext(out _, out campaign))
            return true;

        campaign = default!;
        return false;
    }

    private DHOperationMapState FromCampaign(DHPlanetCampaignStateComponent campaign)
    {
        var sectors = new List<DHPlanetSectorEntry>(campaign.Sectors.Count);
        foreach (var sector in campaign.Sectors)
        {
            sectors.Add(CloneSector(sector));
        }

        return new DHOperationMapState
        {
            Sectors = sectors,
            Orbit = CloneOrbit(campaign.Orbit),
            IsStub = false,
            StatusText = Loc.GetString("dh-operation-map-status-live"),
        };
    }

    private DHOperationMapState BuildStub()
    {
        var masts = new List<DHPlanetSectorMast>();
        DHAssaultFaction? sectorOwner = null;
        var owners = new Dictionary<DHAssaultFaction, int>();

        var points = EntityQueryEnumerator<DHControlPointComponent>();
        while (points.MoveNext(out _, out var point))
        {
            var online = point.Holder != null && !point.Paused;
            masts.Add(new DHPlanetSectorMast
            {
                Id = point.PointId,
                Name = Loc.GetString(point.PointName),
                Online = online,
                Owner = point.Holder,
            });

            if (point.Holder is { } holder)
                owners[holder] = owners.GetValueOrDefault(holder) + 1;
        }

        if (owners.Count > 0)
        {
            sectorOwner = null;
            var best = -1;
            foreach (var (faction, count) in owners)
            {
                if (count <= best)
                    continue;
                best = count;
                sectorOwner = faction;
            }
        }

        // Пока один реальный сектор (Terminus); пустые соседи-заглушки показывают граф UI.
        var sectors = new List<DHPlanetSectorEntry>
        {
            new()
            {
                Id = StubSectorId,
                Name = Loc.GetString("dh-operation-map-sector-terminus"),
                Neighbors = ["sector-north", "sector-east"],
                LayoutX = 0f,
                LayoutY = 0f,
                Owner = sectorOwner,
                Masts = masts,
                OrbitSlots = [StubSectorId],
            },
            new()
            {
                Id = "sector-north",
                Name = Loc.GetString("dh-operation-map-sector-stub-north"),
                Neighbors = [StubSectorId],
                LayoutX = 0f,
                LayoutY = 2.2f,
                Owner = null,
                Masts = [],
                OrbitSlots = ["sector-north"],
            },
            new()
            {
                Id = "sector-east",
                Name = Loc.GetString("dh-operation-map-sector-stub-east"),
                Neighbors = [StubSectorId],
                LayoutX = 2.2f,
                LayoutY = 0f,
                Owner = null,
                Masts = [],
                OrbitSlots = ["sector-east"],
            },
        };

        var orbit = InferOrbitStub();

        return new DHOperationMapState
        {
            Sectors = sectors,
            Orbit = orbit,
            IsStub = true,
            StatusText = Loc.GetString("dh-operation-map-status-stub"),
        };
    }

    private DHCarrierOrbitState InferOrbitStub()
    {
        var orbit = new DHCarrierOrbitState
        {
            Mode = DHCarrierOrbitMode.HighOrbit,
            OverSector = StubSectorId,
            CoverageHalfAngle = 0.7f,
            OrbitAngle = OrbitAngleFromTime(),
        };

        var carriers = EntityQueryEnumerator<DHAssaultCarrierComponent, TransformComponent>();
        while (carriers.MoveNext(out var uid, out var carrier, out var xform))
        {
            if (carrier.Downed)
            {
                orbit.Mode = DHCarrierOrbitMode.ParkedExternal;
                orbit.OverSector = null;
                break;
            }

            // Эвристика до DHCarrierOrbitSystem: атмосфера/поверхность → hover, иначе высокая орбита над stub-сектором.
            if (xform.MapUid is { } map)
            {
                if (HasComp<DHPlanetAtmosphereMapComponent>(map) || HasComp<DHPlanetSurfaceMapComponent>(map))
                {
                    orbit.Mode = DHCarrierOrbitMode.AtmosphereHover;
                    orbit.OverSector = StubSectorId;
                    orbit.CoverageHalfAngle = 0.9f;
                }
                else
                {
                    orbit.Mode = DHCarrierOrbitMode.HighOrbit;
                    // Широкое слабое покрытие всей операции.
                    orbit.CoverageHalfAngle = MathF.PI;
                    orbit.OverSector = StubSectorId;
                }
            }

            orbit.Attitude = _xform.GetWorldRotation(uid).Theta;
            break;
        }

        return orbit;
    }

    private float OrbitAngleFromTime()
    {
        // Медленное движение маркера по кольцу, пока нет непрерывной орбиты от графа.
        var t = (float) _timing.CurTime.TotalSeconds;
        return t * 0.08f % MathF.Tau;
    }

    private static DHPlanetSectorEntry CloneSector(DHPlanetSectorEntry src)
    {
        var masts = new List<DHPlanetSectorMast>(src.Masts.Count);
        foreach (var mast in src.Masts)
        {
            masts.Add(new DHPlanetSectorMast
            {
                Id = mast.Id,
                Name = mast.Name,
                Online = mast.Online,
                Owner = mast.Owner,
            });
        }

        return new DHPlanetSectorEntry
        {
            Id = src.Id,
            Name = src.Name,
            Neighbors = new List<string>(src.Neighbors),
            OpsX = src.OpsX,
            OpsY = src.OpsY,
            LayoutX = src.LayoutX,
            LayoutY = src.LayoutY,
            Owner = src.Owner,
            Masts = masts,
            OrbitSlots = new List<string>(src.OrbitSlots),
            CenterAngle = src.CenterAngle,
            HalfWidth = src.HalfWidth,
        };
    }

    private static DHCarrierOrbitState CloneOrbit(DHCarrierOrbitState src)
    {
        return new DHCarrierOrbitState
        {
            Mode = src.Mode,
            OverSector = src.OverSector,
            OrbitAngle = src.OrbitAngle,
            AngularRate = src.AngularRate,
            CoverageHalfAngle = src.CoverageHalfAngle,
            DisplayOrbitAltitude = src.DisplayOrbitAltitude,
            TransitPath = new List<System.Numerics.Vector2>(src.TransitPath),
            Attitude = src.Attitude,
            ManeuverBusy = src.ManeuverBusy,
            CruiseBusy = src.CruiseBusy,
            AtmosphereHoverElapsed = src.AtmosphereHoverElapsed,
        };
    }
}
