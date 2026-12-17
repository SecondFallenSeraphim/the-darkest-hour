using Content.Server._DarkestHour.Assault;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.ControlPoints;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.ControlPoints;

/// <summary>
/// Снимок «Карты операции» для tacmap / авиаконсолей: читает <see cref="DHPlanetCampaignStateComponent"/>,
/// иначе one-map stub (MilitaryBase) + мачты из зон захвата. Full 3×3 stub only if
/// <see cref="DHSiegeOpsLattice.LiveMultiCell"/> is re-enabled.
/// </summary>
public sealed partial class DHOperationMapSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    public DHOperationMapState Build(string? activeSectorId = null)
    {
        if (TryGetCampaign(out var campaign) && campaign.Sectors.Count > 0)
            return FromCampaign(campaign, activeSectorId);

        return BuildStub(activeSectorId);
    }

    private bool TryGetCampaign([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DHPlanetCampaignStateComponent? campaign)
    {
        var query = EntityQueryEnumerator<DHPlanetCampaignStateComponent>();
        if (query.MoveNext(out _, out campaign))
            return true;

        campaign = null;
        return false;
    }

    private DHOperationMapState FromCampaign(DHPlanetCampaignStateComponent campaign, string? activeSectorId)
    {
        var sectors = new List<DHPlanetSectorEntry>(campaign.Sectors.Count);
        foreach (var sector in campaign.Sectors)
        {
            var clone = CloneSector(sector);
            DHSiegeOpsLattice.EnsureOpsIndices(clone);
            sectors.Add(clone);
        }

        return new DHOperationMapState
        {
            Sectors = sectors,
            Orbit = CloneOrbit(campaign.Orbit),
            IsStub = false,
            StatusText = Loc.GetString("dh-operation-map-status-live"),
            ActiveSectorId = activeSectorId,
        };
    }

    private DHOperationMapState BuildStub(string? activeSectorId)
    {
        var masts = CollectControlPointMasts(out var centerOwner);
        var sectors = new List<DHPlanetSectorEntry>();

        if (DHSiegeOpsLattice.LiveMultiCell)
        {
            sectors.Capacity = DHSiegeOpsLattice.Cells.Count;
            foreach (var (id, cell) in DHSiegeOpsLattice.Cells)
            {
                var isCenter = id == DHSiegeOpsLattice.CenterSectorId;
                DHSiegeOpsLattice.CardinalNeighbors.TryGetValue(id, out var neighbors);
                sectors.Add(new DHPlanetSectorEntry
                {
                    Id = id,
                    Name = Loc.GetString($"dh-operation-map-sector-{id.ToLowerInvariant()}"),
                    Neighbors = neighbors != null ? new List<string>(neighbors) : [],
                    LayoutX = cell.X,
                    LayoutY = cell.Y,
                    OpsX = cell.X,
                    OpsY = cell.Y,
                    Owner = isCenter ? centerOwner : null,
                    Masts = isCenter ? masts : [],
                    OrbitSlots = [id],
                });
            }
        }
        else
        {
            // One-map live path: never emit a hollow 3×3 stub.
            DHSiegeOpsLattice.TryGetCell(DHSiegeOpsLattice.CenterSectorId, out var cx, out var cy);
            sectors.Add(new DHPlanetSectorEntry
            {
                Id = DHSiegeOpsLattice.CenterSectorId,
                Name = Loc.GetString("dh-operation-map-sector-military-base"),
                Neighbors = [],
                LayoutX = cx,
                LayoutY = cy,
                OpsX = cx,
                OpsY = cy,
                Owner = centerOwner,
                Masts = masts,
                OrbitSlots = [DHSiegeOpsLattice.CenterSectorId],
            });
        }

        var orbit = InferOrbitStub();
        DHCarrierOpsZone.ApplyBelts(sectors, Loc.GetString);
        orbit.OverSector = DHCarrierOpsZone.SectorAtLongitude(orbit.OrbitAngle);

        return new DHOperationMapState
        {
            Sectors = sectors,
            Orbit = orbit,
            IsStub = true,
            StatusText = Loc.GetString(DHSiegeOpsLattice.LiveMultiCell
                ? "dh-operation-map-status-stub-3x3"
                : "dh-operation-map-status-stub-one-map"),
            ActiveSectorId = activeSectorId ?? DHSiegeOpsLattice.CenterSectorId,
        };
    }

    private List<DHPlanetSectorMast> CollectControlPointMasts(out DHAssaultFaction? sectorOwner)
    {
        var masts = new List<DHPlanetSectorMast>();
        var owners = new Dictionary<DHAssaultFaction, int>();
        sectorOwner = null;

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

        if (owners.Count == 0)
            return masts;

        var best = -1;
        foreach (var (faction, count) in owners)
        {
            if (count <= best)
                continue;
            best = count;
            sectorOwner = faction;
        }

        return masts;
    }

    private DHCarrierOrbitState InferOrbitStub()
    {
        // Stub demo rate ≈ 0.08 rad/s ≈ 4.58 °/s (UI preview only; live orbit starts at 0).
        const float stubRateRad = 0.08f;
        var orbit = new DHCarrierOrbitState
        {
            Mode = DHCarrierOrbitMode.HighOrbit,
            CoverageHalfAngle = DHCarrierOpsZone.OpsArcHalfWidth,
            OrbitAngle = OrbitAngleFromTime(stubRateRad),
            AngularRate = stubRateRad,
        };
        orbit.OverSector = DHCarrierOpsZone.SectorAtLongitude(orbit.OrbitAngle);

        var carriers = EntityQueryEnumerator<DHAssaultCarrierComponent, TransformComponent>();
        while (carriers.MoveNext(out var uid, out var carrier, out var xform))
        {
            if (carrier.Downed)
            {
                orbit.Mode = DHCarrierOrbitMode.ParkedExternal;
                orbit.OverSector = null;
                orbit.AngularRate = 0f;
                break;
            }

            if (xform.MapUid is { } map)
            {
                if (HasComp<DHPlanetAtmosphereMapComponent>(map) || HasComp<DHPlanetSurfaceMapComponent>(map))
                {
                    orbit.Mode = DHCarrierOrbitMode.AtmosphereHover;
                    orbit.CoverageHalfAngle = 0.9f;
                }
                else
                {
                    orbit.Mode = orbit.OverSector != null
                        ? DHCarrierOrbitMode.SectorStation
                        : DHCarrierOrbitMode.HighOrbit;
                    orbit.CoverageHalfAngle = DHCarrierOpsZone.OpsArcHalfWidth;
                }
            }

            orbit.Attitude = (float) _xform.GetWorldRotation(uid).Theta;
            break;
        }

        return orbit;
    }

    private float OrbitAngleFromTime(float rateRadPerSec)
    {
        var t = (float) _timing.CurTime.TotalSeconds;
        return DHCarrierOrbitMath.Normalize(t * rateRadPerSec);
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
