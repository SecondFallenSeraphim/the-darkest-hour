using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.ControlPoints;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Server._DarkestHour.Supply;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Station.Events;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Comms;
using Content.Shared._DarkestHour.ControlPoints;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Sectors;

/// <summary>
/// Граф секторов Осады: заполняет <see cref="DHPlanetCampaignStateComponent"/> (PR #22),
/// грузит карты / stubs, флагштоки, мачты, тоннели. Id совпадают с #20/#21.
/// </summary>
public sealed partial class DHSectorSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DHCarrierOrbitSystem _carrierOrbit = default!;
    [Dependency] private DHCommandPointsSystem _commandPoints = default!;
    [Dependency] private DHControlPointSystem _controlPoints = default!;
    [Dependency] private DHLandingSystem _landing = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public const string FlagpoleProto = "DHSectorFlagpole";
    public const string TunnelStubProto = "DHSectorTunnelStub";
    public const string MastRepublicProto = "DHCommsRelayPortableRepublic";
    public const string FloorTile = "FloorPlanetDirt";
    public const int TunnelWidth = 10;
    public const int OpsSize = 3;
    public const string CenterSector = "MilitaryBase";

    /// <summary>
    /// Размер ячейки ops-lattice в мировых единицах для резолва XY→sector на общем (legacy) слое атмосферы.
    /// Per-sector atmo maps — основной путь; lattice — запасной (idle while
    /// <see cref="DHSiegeOpsLattice.LiveMultiCell"/> is false).
    /// </summary>
    public const float OpsCellSize = 256f;

    private EntityUid? _campaign;
    private TimeSpan _nextSnapshot;
    private static readonly TimeSpan SnapshotInterval = TimeSpan.FromSeconds(2);
    private readonly Dictionary<(int X, int Y), string> _opsCells = new();

    public override void Initialize()
    {
        base.Initialize();

        // StationPostInit for DHPlanetBaseComponent is owned by DHPlanetBaseSystem (calls EnsureCampaign).
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<DHSectorCommsMastComponent, MapInitEvent>(OnMastMapInit);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextSnapshot)
            return;
        _nextSnapshot = _timing.CurTime + SnapshotInterval;
        if (SectorScoringActive())
            RefreshCampaignSnapshot();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _campaign = null;
        _opsCells.Clear();
    }

    private void OnMastMapInit(Entity<DHSectorCommsMastComponent> ent, ref MapInitEvent args)
    {
        if (!string.IsNullOrEmpty(ent.Comp.Sector))
            return;

        if (Transform(ent).MapUid is { } map && TryComp<DHSectorMapComponent>(map, out var sectorMap))
            ent.Comp.Sector = sectorMap.Sector;
    }

    #region API

    public EntityUid? CampaignEntity =>
        _campaign != null && Exists(_campaign) ? _campaign :
        EntityQueryEnumerator<DHPlanetCampaignStateComponent>().MoveNext(out var uid, out _) ? uid : null;

    public bool SectorScoringActive()
    {
        if (CampaignEntity is not { } campaign ||
            !TryComp<DHPlanetCampaignStateComponent>(campaign, out var comp))
            return false;

        return comp.SectorScoring && comp.Loaded && comp.Sectors.Count > 0;
    }

    public bool TryGetSectorMap(string sector, out EntityUid map)
    {
        map = default;
        if (_landing.GetSurfaceForSector(sector) is { } registered && !TerminatingOrDeleted(registered))
        {
            map = registered;
            return true;
        }

        var query = EntityQueryEnumerator<DHSectorMapComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Sector != sector)
                continue;
            map = uid;
            return true;
        }

        return false;
    }

    public bool TryGetSectorOfMap(EntityUid map, out string sector)
    {
        if (TryComp<DHSectorMapComponent>(map, out var comp) && !string.IsNullOrEmpty(comp.Sector))
        {
            sector = comp.Sector;
            return true;
        }

        sector = string.Empty;
        return false;
    }

    public bool TryGetSectorOfEntity(EntityUid uid, out string sector)
    {
        sector = string.Empty;
        return Transform(uid).MapUid is { } map && TryGetSectorOfMap(map, out sector);
    }

    /// <summary>Соседи сектора из кампании; если кампании нет — из прототипа.</summary>
    public IReadOnlyList<string> NeighborsOf(string sector)
    {
        if (CampaignEntity is { } campaign &&
            TryComp<DHPlanetCampaignStateComponent>(campaign, out var state))
        {
            foreach (var entry in state.Sectors)
            {
                if (entry.Id == sector)
                    return entry.Neighbors;
            }
        }

        if (_proto.TryIndex<DHPlanetSectorPrototype>(sector, out var proto))
            return proto.Neighbors;

        return Array.Empty<string>();
    }

    public bool AreNeighbors(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == b)
            return false;

        var neighbors = NeighborsOf(a);
        for (var i = 0; i < neighbors.Count; i++)
        {
            if (neighbors[i] == b)
                return true;
        }

        return false;
    }

    /// <summary>Карта соседнего сектора (ровно один hop по графу).</summary>
    public bool TryResolveAdjacentSectorMap(string fromSector, string toSector, out EntityUid map)
    {
        map = default;
        return AreNeighbors(fromSector, toSector) && TryGetSectorMap(toSector, out map);
    }

    /// <summary>
    /// Точка выхода тоннеля на целевом секторе (для прямой наводки / map-hop снаряда).
    /// </summary>
    public bool TryGetTunnelExit(string fromSector, string toSector, out Vector2 exitWorld, out Vector2 inwardDir)
    {
        exitWorld = default;
        inwardDir = default;

        var stubs = EntityQueryEnumerator<DHSectorTunnelStubComponent, TransformComponent>();
        while (stubs.MoveNext(out _, out var stub, out _))
        {
            if (stub.FromSector != fromSector || stub.Neighbor != toSector)
                continue;
            if (stub.Pair is not { } pair || !Exists(pair) ||
                !TryComp<DHSectorTunnelStubComponent>(pair, out var pairStub))
            {
                continue;
            }

            var pairPos = _transform.GetWorldPosition(pair);
            inwardDir = pairStub.Direction.ToUpperInvariant() switch
            {
                "N" => new Vector2(0f, -1f),
                "S" => new Vector2(0f, 1f),
                "E" => new Vector2(-1f, 0f),
                "W" => new Vector2(1f, 0f),
                _ => new Vector2(1f, 0f),
            };
            exitWorld = pairPos + inwardDir * 1.5f;
            return true;
        }

        return false;
    }

    /// <summary>Сектор в ячейке 3×3 (0…2), или null.</summary>
    public string? SectorAtOps(int opsX, int opsY)
    {
        return _opsCells.TryGetValue((opsX, opsY), out var id) ? id : null;
    }

    public bool TryGetOpsCell(string sector, out int opsX, out int opsY)
    {
        opsX = 0;
        opsY = 0;
        foreach (var ((x, y), id) in _opsCells)
        {
            if (id != sector)
                continue;
            opsX = x;
            opsY = y;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Поверхность под craft/sky: секторный тег атмосферы/поверхности, иначе XY→ops-ячейка на legacy-слое,
    /// иначе хаб MilitaryBase / <see cref="DHLandingSystem.GetSurface"/>.
    /// </summary>
    public EntityUid? SurfaceUnder(EntityUid? map, Vector2? worldPosition = null)
    {
        if (map == null || TerminatingOrDeleted(map.Value))
            return null;

        if (TryComp<DHSectorMapComponent>(map, out var sectorMap) && TryGetSectorMap(sectorMap.Sector, out var fromMarker))
            return fromMarker;

        if (TryComp<DHPlanetSurfaceMapComponent>(map, out var surface))
        {
            if (surface.Sector is { } sectorId && TryGetSectorMap(sectorId, out var fromSurface))
                return fromSurface;
            return map.Value;
        }

        if (!TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere))
            return null;

        if (atmosphere.Sector is { } atmoSector && TryGetSectorMap(atmoSector, out var fromAtmo))
            return fromAtmo;

        // Multi-cell XY lattice only when live 3×3 is enabled; otherwise hub / tagged atmo.
        if (DHSiegeOpsLattice.LiveMultiCell &&
            worldPosition is { } pos &&
            TryResolveOpsFromWorld(pos, out _, out _, out var cellSector) &&
            TryGetSectorMap(cellSector, out var fromCell))
            return fromCell;

        if (TryGetSectorMap(CenterSector, out var hub))
            return hub;

        return _landing.GetSurface(atmosphere.System, atmosphere.Body);
    }

    /// <summary>Мировые XY на общем слое атмосферы → ячейка 3×3 и id сектора (idle when one-map).</summary>
    public bool TryResolveOpsFromWorld(Vector2 worldPosition, out int opsX, out int opsY, out string sector)
    {
        opsX = 0;
        opsY = 0;
        sector = string.Empty;
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return false;

        opsX = Math.Clamp((int) MathF.Floor(worldPosition.X / OpsCellSize), 0, OpsSize - 1);
        opsY = Math.Clamp((int) MathF.Floor(worldPosition.Y / OpsCellSize), 0, OpsSize - 1);
        if (_opsCells.TryGetValue((opsX, opsY), out var id))
        {
            sector = id;
            return true;
        }

        return false;
    }

    /// <summary>Атмосфера сектора (создаётся при загрузке кампании).</summary>
    public EntityUid? AtmosphereOf(string sector)
    {
        return _landing.GetAtmosphereForSector(sector);
    }

    public DHAssaultFaction? HolderOf(string sector)
    {
        var query = EntityQueryEnumerator<DHSectorFlagpoleComponent, DHControlPointComponent>();
        while (query.MoveNext(out _, out var flagpole, out var point))
        {
            if (flagpole.Sector == sector)
                return point.Holder;
        }

        return null;
    }

    public bool IsLinked(string sector)
    {
        if (!TryGetSectorMap(sector, out var map))
            return false;

        var relays = EntityQueryEnumerator<DHCommsRelayComponent, TransformComponent>();
        while (relays.MoveNext(out var uid, out var relay, out var xform))
        {
            if (!relay.Active || xform.MapUid != map)
                continue;
            if (HasComp<DHPortableRelayComponent>(uid) && !xform.Anchored)
                continue;
            return true;
        }

        return false;
    }

    /// <summary>Обновляет Owner/Masts в <see cref="DHPlanetCampaignStateComponent"/> для tacmap.</summary>
    public void RefreshCampaignSnapshot()
    {
        if (CampaignEntity is not { } campaign ||
            !TryComp<DHPlanetCampaignStateComponent>(campaign, out var state))
            return;

        foreach (var entry in state.Sectors)
        {
            entry.Owner = HolderOf(entry.Id);
            entry.Masts.Clear();

            if (!TryGetSectorMap(entry.Id, out var map))
                continue;

            var masts = EntityQueryEnumerator<DHSectorCommsMastComponent, DHCommsRelayComponent, TransformComponent>();
            while (masts.MoveNext(out var uid, out var mast, out var relay, out var xform))
            {
                if (xform.MapUid != map)
                    continue;
                if (mast.Sector != null && mast.Sector != entry.Id)
                    continue;

                entry.Masts.Add(new DHPlanetSectorMast
                {
                    Id = $"mast-{entry.Id}-{uid}",
                    Name = Name(uid),
                    Online = relay.Active && (!HasComp<DHPortableRelayComponent>(uid) || xform.Anchored),
                    Owner = entry.Owner,
                });
            }

            // Флагшток тоже как «мачта» инфраструктуры на карте операции.
            var poles = EntityQueryEnumerator<DHSectorFlagpoleComponent, DHControlPointComponent, TransformComponent>();
            while (poles.MoveNext(out _, out var pole, out var point, out var px))
            {
                if (pole.Sector != entry.Id || px.MapUid != map)
                    continue;
                entry.Masts.Add(new DHPlanetSectorMast
                {
                    Id = $"flag-{entry.Id}",
                    Name = Loc.GetString(point.PointName),
                    Online = point.Holder != null && !point.Paused,
                    Owner = point.Holder,
                });
            }
        }
    }

    #endregion

    #region Load

    public void EnsureCampaign(string system, string body, ProtoId<DHPlanetSectorGraphPrototype>? graphId = null)
    {
        var existing = CampaignEntity;
        if (existing is { } existingUid &&
            TryComp<DHPlanetCampaignStateComponent>(existingUid, out var existingComp) &&
            existingComp.Loaded)
        {
            return;
        }

        EntityUid campaign;
        if (existing is { } campaignUid)
        {
            campaign = campaignUid;
        }
        else
        {
            campaign = EntityUid.Invalid;
            var bases = EntityQueryEnumerator<DHPlanetBaseComponent>();
            if (bases.MoveNext(out var baseUid, out _))
                campaign = baseUid;

            if (campaign == EntityUid.Invalid)
            {
                Log.Error("Assault sectors: no planet base to attach campaign state");
                return;
            }
        }

        _campaign = campaign;
        var comp = EnsureComp<DHPlanetCampaignStateComponent>(campaign);
        if (graphId != null)
            comp.Graph = graphId.Value;

        comp.System = system;
        comp.Body = body;
        comp.Sectors.Clear();
        _opsCells.Clear();

        if (!_proto.TryIndex(comp.Graph, out var graph))
        {
            Log.Error($"Assault sectors: unknown graph {comp.Graph}");
            return;
        }

        foreach (var sectorId in graph.Sectors)
        {
            if (!_proto.TryIndex(sectorId, out var sector))
            {
                Log.Error($"Assault sectors: unknown sector {sectorId}");
                continue;
            }

            RegisterOpsCell(sectorId, sector);

            if (TryGetSectorMap(sectorId, out _))
            {
                EnsureSectorAtmosphere(sectorId, sector, system, body);
                AppendCampaignEntry(comp, sectorId, sector);
                continue;
            }

            LoadSector(sectorId, sector, system, body);
            AppendCampaignEntry(comp, sectorId, sector);
        }

        if (!DHSiegeOpsLattice.LiveMultiCell)
            StripUnloadedNeighbors(comp);

        LinkTunnelPairs();
        DHCarrierOpsZone.ApplyBelts(comp.Sectors, Loc.GetString);
        _carrierOrbit.RefreshOverSector(comp);
        RefreshCampaignSnapshot();
        comp.Loaded = true;
        Log.Info(
            $"Assault sectors: loaded {comp.Sectors.Count} sector(s) from {comp.Graph} for {system}/{body}" +
            (DHSiegeOpsLattice.LiveMultiCell ? " (ops 3×3)" : " (one-map; 3×3 lattice gated)"));
    }

    /// <summary>Drop road/tunnel edges to sectors that are not in the active campaign graph.</summary>
    private static void StripUnloadedNeighbors(DHPlanetCampaignStateComponent campaign)
    {
        var loaded = new HashSet<string>(campaign.Sectors.Count);
        foreach (var entry in campaign.Sectors)
            loaded.Add(entry.Id);

        foreach (var entry in campaign.Sectors)
        {
            if (entry.Neighbors.Count == 0)
                continue;

            entry.Neighbors.RemoveAll(n => !loaded.Contains(n));
        }
    }

    private void RegisterOpsCell(ProtoId<DHPlanetSectorPrototype> sectorId, DHPlanetSectorPrototype sector)
    {
        var x = Math.Clamp(sector.OpsX, 0, OpsSize - 1);
        var y = Math.Clamp(sector.OpsY, 0, OpsSize - 1);
        if (_opsCells.TryGetValue((x, y), out var existing) && existing != sectorId)
            Log.Warning($"Assault sectors: ops cell ({x},{y}) already has {existing}, overwriting with {sectorId}");
        _opsCells[(x, y)] = sectorId;
    }

    private void EnsureSectorAtmosphere(
        ProtoId<DHPlanetSectorPrototype> sectorId,
        DHPlanetSectorPrototype sector,
        string system,
        string body)
    {
        _landing.EnsureAtmosphereForSector(system, body, sectorId);
    }

    private void AppendCampaignEntry(
        DHPlanetCampaignStateComponent campaign,
        ProtoId<DHPlanetSectorPrototype> sectorId,
        DHPlanetSectorPrototype sector)
    {
        var opsX = Math.Clamp(sector.OpsX, 0, OpsSize - 1);
        var opsY = Math.Clamp(sector.OpsY, 0, OpsSize - 1);
        // Campaign/UI lattice is −1…+1; prototype ops cells are 0…2.
        var latticeX = (sbyte)(opsX - 1);
        var latticeY = (sbyte)(opsY - 1);
        campaign.Sectors.Add(new DHPlanetSectorEntry
        {
            Id = sectorId,
            Name = Loc.GetString(sector.Name),
            Neighbors = new List<string>(sector.Neighbors),
            OpsX = latticeX,
            OpsY = latticeY,
            LayoutX = sector.LayoutX != 0 ? sector.LayoutX : latticeX,
            LayoutY = sector.LayoutY != 0 ? sector.LayoutY : latticeY,
            Owner = sector.DefaultHolder,
            OrbitSlots = [sectorId],
            Masts = [],
        });
    }

    private void LoadSector(
        ProtoId<DHPlanetSectorPrototype> sectorId,
        DHPlanetSectorPrototype sector,
        string system,
        string body)
    {
        EntityUid map;
        var mapped = false;
        if (sector.MapPath is { } path && TryLoadMappedSector(path, system, body, out var loaded))
        {
            map = loaded;
            mapped = true;
        }
        else
        {
            map = CreateStubSector(sectorId, sector, system, body);
        }

        var marker = EnsureComp<DHSectorMapComponent>(map);
        marker.Sector = sectorId;
        Dirty(map, marker);
        _meta.SetEntityName(map, Loc.GetString(sector.Name));

        _landing.RegisterSurface(system, body, map, sectorId);
        EnsureSectorAtmosphere(sectorId, sector, system, body);

        if (mapped)
            WireMappedSector(sectorId, map, sector);
    }

    private bool TryLoadMappedSector(ResPath path, string system, string body, out EntityUid map)
    {
        map = default;
        var mapUid = _map.CreateMap(out var mapId);
        if (!_loader.TryLoadGrid(mapId, path, out var grid))
        {
            Log.Warning($"Assault sectors: failed to load {path}, falling back to stub");
            Del(mapUid);
            return false;
        }

        // Поверхность сектора — грид на новой карте; помечаем систему для челноков.
        var surfaceMap = Transform(grid.Value).MapUid ?? mapUid;
        var surface = EnsureComp<DHPlanetSurfaceMapComponent>(surfaceMap);
        surface.System = system;
        surface.Body = body;
        Dirty(surfaceMap, surface);

        map = surfaceMap;
        return true;
    }

    /// <summary>После загрузки нарисованной карты (#20/#21): флагшток + FromSector на тоннелях.</summary>
    private void WireMappedSector(string sectorId, EntityUid map, DHPlanetSectorPrototype sector)
    {
        var poles = EntityQueryEnumerator<DHControlPointComponent, TransformComponent>();
        var foundPole = false;
        while (poles.MoveNext(out var uid, out var point, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            var flag = EnsureComp<DHSectorFlagpoleComponent>(uid);
            flag.Sector = sectorId;
            // PointId сектора для очков — стабильный id прототипа.
            if (point.PointId is "military_base" or "spaceport" or "sector-stub" ||
                string.IsNullOrEmpty(point.PointId))
            {
                point.PointId = sectorId;
                point.PointName = sector.Name;
                point.PointsPerMinute = sector.PointsPerMinute;
                point.CaptureBonus = sector.CaptureBonus;
                Dirty(uid, point);
            }

            if (sector.DefaultHolder is { } holder && point.Holder == null)
            {
                _controlPoints.SetOwner((uid, point), holder);
                _commandPoints.HeldFromStart(point, holder);
            }

            foundPole = true;
            break;
        }

        if (!foundPole)
        {
            var pole = Spawn(FlagpoleProto, new EntityCoordinates(map, Vector2.Zero));
            if (TryComp<DHSectorFlagpoleComponent>(pole, out var flagpole))
                flagpole.Sector = sectorId;
            if (TryComp<DHControlPointComponent>(pole, out var point))
            {
                point.PointId = sectorId;
                point.PointName = sector.Name;
                point.PointsPerMinute = sector.PointsPerMinute;
                point.CaptureBonus = sector.CaptureBonus;
                Dirty(pole, point);
                _controlPoints.SetOwner((pole, point), sector.DefaultHolder);
                if (sector.DefaultHolder is { } holder)
                    _commandPoints.HeldFromStart(point, holder);
            }
        }

        var tunnels = EntityQueryEnumerator<DHSectorTunnelStubComponent, TransformComponent>();
        while (tunnels.MoveNext(out _, out var tunnel, out var tx))
        {
            if (tx.MapUid != map)
                continue;
            if (string.IsNullOrEmpty(tunnel.FromSector))
                tunnel.FromSector = sectorId;
        }

        if (sector.PreDeployRepublicMast && !IsLinked(sectorId))
        {
            var mast = Spawn(MastRepublicProto, new EntityCoordinates(map, new Vector2(3f, 0f)));
            EnsureComp<DHSectorCommsMastComponent>(mast).Sector = sectorId;
            _transform.AnchorEntity(mast, Transform(mast));
        }
    }

    private EntityUid CreateStubSector(
        ProtoId<DHPlanetSectorPrototype> sectorId,
        DHPlanetSectorPrototype sector,
        string system,
        string body)
    {
        var mapUid = _map.CreateMap(out _);
        var surface = EnsureComp<DHPlanetSurfaceMapComponent>(mapUid);
        surface.System = system;
        surface.Body = body;
        Dirty(mapUid, surface);

        var gravity = EnsureComp<GravityComponent>(mapUid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(mapUid, gravity);

        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = Atmospherics.OxygenMolesStandard;
        moles[(int) Gas.Nitrogen] = Atmospherics.NitrogenMolesStandard;
        _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(moles, Atmospherics.T20C));

        var light = EnsureComp<MapLightComponent>(mapUid);
        light.AmbientLightColor = Color.FromHex("#D8C8A0");
        Dirty(mapUid, light);

        EnsureComp<MapGridComponent>(mapUid);
        var mapped = EnsureComp<DHMappedSurfaceComponent>(mapUid);
        mapped.GroundTile = FloorTile;
        mapped.GroundTiles = new HashSet<ProtoId<ContentTileDefinition>> { FloorTile };

        var grid = new Entity<MapGridComponent>(mapUid, Comp<MapGridComponent>(mapUid));
        var size = Math.Max(sector.StubSize, TunnelWidth + 4);
        var floor = new Tile(((ContentTileDefinition) _tiles[FloorTile]).TileId);
        var tiles = new List<(Vector2i, Tile)>(size * size);
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
                tiles.Add((new Vector2i(x, y), floor));
        }

        _map.SetTiles(grid.Owner, grid.Comp, tiles);

        var center = new Vector2(size / 2f + 0.5f, size / 2f + 0.5f);

        var pole = Spawn(FlagpoleProto, new EntityCoordinates(mapUid, center));
        if (TryComp<DHSectorFlagpoleComponent>(pole, out var flagpole))
            flagpole.Sector = sectorId;

        if (TryComp<DHControlPointComponent>(pole, out var point))
        {
            point.PointId = sectorId;
            point.PointName = sector.Name;
            point.PointsPerMinute = sector.PointsPerMinute;
            point.CaptureBonus = sector.CaptureBonus;
            Dirty(pole, point);
            _controlPoints.SetOwner((pole, point), sector.DefaultHolder);
            if (sector.DefaultHolder is { } holder)
                _commandPoints.HeldFromStart(point, holder);
        }

        if (sector.LandingZoneName is { } lzName)
        {
            var zone = _landing.SpawnOnGround("DHLandingZonePad", mapUid, center + new Vector2(0f, 4f));
            var zoneComp = EnsureComp<DHLandingZoneComponent>(zone);
            zoneComp.ZoneName = Loc.GetString(lzName);
            _meta.SetEntityName(zone, zoneComp.ZoneName);
        }

        if (sector.PreDeployRepublicMast)
        {
            var mast = Spawn(MastRepublicProto, new EntityCoordinates(mapUid, center + new Vector2(3f, 0f)));
            EnsureComp<DHSectorCommsMastComponent>(mast).Sector = sectorId;
            _transform.AnchorEntity(mast, Transform(mast));
        }

        PlaceStubTunnels(sectorId, sector, mapUid, size);
        return mapUid;
    }

    private void PlaceStubTunnels(
        ProtoId<DHPlanetSectorPrototype> sectorId,
        DHPlanetSectorPrototype sector,
        EntityUid mapUid,
        int size)
    {
        // Счётчики по сторонам: несколько соседей в одном направлении смещаем вдоль края.
        var edgeSlot = new Dictionary<string, int> { ["N"] = 0, ["E"] = 0, ["S"] = 0, ["W"] = 0 };

        foreach (var neighbor in sector.Neighbors)
        {
            var dir = TunnelDirectionToward(sector, neighbor);
            var slot = edgeSlot[dir]++;
            var pos = TunnelMouthPosition(size, dir, slot);

            var portal = Spawn(TunnelStubProto, new EntityCoordinates(mapUid, pos));
            if (!TryComp<DHSectorTunnelStubComponent>(portal, out var tunnel))
                continue;

            tunnel.FromSector = sectorId;
            tunnel.Neighbor = neighbor;
            tunnel.Direction = dir;
            tunnel.Width = TunnelWidth;
        }
    }

    /// <summary>Кардиналь устья к соседу по Δops (граф neighbors сохраняем как есть).</summary>
    private string TunnelDirectionToward(DHPlanetSectorPrototype from, string neighborId)
    {
        if (!_proto.TryIndex<DHPlanetSectorPrototype>(neighborId, out var neighbor))
            return "N";

        var dx = neighbor.OpsX - from.OpsX;
        var dy = neighbor.OpsY - from.OpsY;
        if (Math.Abs(dx) >= Math.Abs(dy))
            return dx >= 0 ? "E" : "W";
        return dy >= 0 ? "N" : "S";
    }

    private static Vector2 TunnelMouthPosition(int size, string dir, int slot)
    {
        var mid = size / 2f + 0.5f;
        // 0 → центр края; 1,2,… → ±spread от центра.
        var spread = Math.Min(TunnelWidth, size / 3f);
        var offset = slot == 0 ? 0f : (slot % 2 == 1 ? 1 : -1) * ((slot + 1) / 2) * spread;

        return dir switch
        {
            "N" => new Vector2(mid + offset, size - 0.5f),
            "E" => new Vector2(size - 0.5f, mid + offset),
            "S" => new Vector2(mid + offset, 0.5f),
            "W" => new Vector2(0.5f, mid + offset),
            _ => new Vector2(mid, mid),
        };
    }

    private void LinkTunnelPairs()
    {
        var portals = new List<Entity<DHSectorTunnelStubComponent>>();
        var query = EntityQueryEnumerator<DHSectorTunnelStubComponent>();
        while (query.MoveNext(out var uid, out var tunnel))
        {
            // Подтянуть FromSector с карты, если маппер не проставил.
            if (string.IsNullOrEmpty(tunnel.FromSector) &&
                Transform(uid).MapUid is { } map &&
                TryComp<DHSectorMapComponent>(map, out var sectorMap))
            {
                tunnel.FromSector = sectorMap.Sector;
            }

            portals.Add((uid, tunnel));
        }

        foreach (var (uid, tunnel) in portals)
        {
            if (tunnel.Pair != null && Exists(tunnel.Pair))
                continue;

            foreach (var (otherUid, other) in portals)
            {
                if (otherUid == uid || other.Pair != null && Exists(other.Pair))
                    continue;

                if (other.FromSector != tunnel.Neighbor || other.Neighbor != tunnel.FromSector)
                    continue;

                tunnel.Pair = otherUid;
                other.Pair = uid;
                break;
            }
        }
    }

    #endregion
}
