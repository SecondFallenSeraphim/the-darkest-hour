using System.Linq;
using System.Numerics;
using Content.Shared._DarkestHour.PowerLoader;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Levels;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared._DarkestHour.Recon;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.HeavyGuns;

/// <summary>
/// Пехотные пушки: наводка двумя углами, заряжание расчётом из 1–2 человек, прямая наводка (снаряд летит снарядом)
/// и навесной огонь (падает в расчётной точке тем же путём, что мины и снаряды артиллерии).
/// </summary>
public sealed partial class DHHeavyGunSystem
{
    [Dependency] private IPrototypeManager _protoManager = default!;
    [Dependency] private SharedGunSystem _guns = default!;

    private static readonly SoundSpecifier FieldGunFireSound = new SoundPathSpecifier("/Audio/_DarkestHour/HeavyGuns/cannon_fire.ogg");
    private static readonly SoundSpecifier FieldGunLoadSound = new SoundPathSpecifier("/Audio/Weapons/Guns/MagIn/batrifle_magin.ogg");

    /// <summary>Углы таблицы стрельб в окне наводчика.</summary>
    private static readonly List<int> TableAngles = new() { 0, 5, 10, 15, 20, 30, 45, 60 };

    private void InitializeFieldGun()
    {
        SubscribeLocalEvent<DHFieldGunComponent, InteractUsingEvent>(OnFieldGunInteractUsing);
        SubscribeLocalEvent<DHFieldGunComponent, DHFieldGunLoadDoAfterEvent>(OnFieldGunLoaded);
        SubscribeLocalEvent<DHFieldGunComponent, ExaminedEvent>(OnFieldGunExamined);
        SubscribeLocalEvent<DHFieldShellProjectileComponent, ProjectileHitEvent>(OnFieldShellHit);
        InitializeFieldGunPhysics();

        Subs.BuiEvents<DHFieldGunComponent>(DHFieldGunUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnFieldGunUiOpened);
            subs.Event<DHFieldGunAimMessage>(OnFieldGunAim);
            subs.Event<DHFieldGunFireMessage>(OnFieldGunFire);
            subs.Event<DHFieldGunLoadCrateMessage>(OnFieldGunLoadCrate);
            subs.Event<DHTacticalMapRequestMessage>(OnFieldGunTerrainRequest);
        });
    }

    #region Заряжание

    private void OnFieldGunInteractUsing(Entity<DHFieldGunComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartFieldGunRepair(ent, args))
        {
            args.Handled = true;
            return;
        }

        if (!TryComp<DHFieldGunShellComponent>(args.Used, out var shell))
            return;

        args.Handled = true;
        if (shell.Caliber != ent.Comp.Caliber)
        {
            _popup.PopupEntity(Loc.GetString("dh-field-gun-wrong-caliber", ("caliber", ent.Comp.Caliber)), ent, args.User);
            return;
        }

        if (ent.Comp.Loaded != null)
        {
            _popup.PopupEntity(Loc.GetString("dh-field-gun-already-loaded"), ent, args.User);
            return;
        }

        if (_timing.CurTime < ent.Comp.NextLoad)
        {
            _popup.PopupEntity(Loc.GetString("dh-field-gun-recoiling"), ent, args.User);
            return;
        }

        // Расчёт: за прицелом кто-то другой — заряжающий не отвлекается, быстрее.
        var loader = args.User;
        var crew = _ui.GetActors(ent.Owner, DHFieldGunUiKey.Key).Any(a => a != loader);
        var delay = crew ? ent.Comp.LoadTime : ent.Comp.SoloLoadTime;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, delay, new DHFieldGunLoadDoAfterEvent(), ent,
            target: ent, used: args.Used)
        {
            BreakOnMove = true,
            NeedHand = true,
        }.AllowPowerLoader(EntityManager));
    }

    private void OnFieldGunLoaded(Entity<DHFieldGunComponent> ent, ref DHFieldGunLoadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } shell || ent.Comp.Loaded != null ||
            MetaData(shell).EntityPrototype is not { } proto)
        {
            return;
        }

        args.Handled = true;
        ent.Comp.Loaded = proto.ID;
        QueueDel(shell);
        _audio.PlayPvs(FieldGunLoadSound, ent);
        UpdateFieldGunUi(ent);
    }

    private void OnFieldGunExamined(Entity<DHFieldGunComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(ent.Comp.Loaded is { } loaded && _protoManager.TryIndex(loaded, out var proto)
            ? Loc.GetString("dh-field-gun-examine-loaded", ("shell", proto.Name))
            : Loc.GetString("dh-field-gun-examine-empty"));
        args.PushMarkup(Loc.GetString("dh-field-gun-examine-aim", ("azimuth", ent.Comp.Azimuth.ToString("0.#")),
            ("elevation", ent.Comp.Elevation.ToString("0.#"))));
        var faults = FieldGunFaults(ent.Comp);
        args.PushMarkup(faults.Count == 0
            ? Loc.GetString("dh-field-gun-examine-intact")
            : Loc.GetString("dh-field-gun-examine-faults", ("parts", string.Join(", ", faults))));
    }

    #endregion

    #region Наводка

    private void OnFieldGunUiOpened(Entity<DHFieldGunComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateFieldGunUi(ent);
    }

    private void OnFieldGunAim(Entity<DHFieldGunComponent> ent, ref DHFieldGunAimMessage args)
    {
        if (!float.IsFinite(args.Azimuth) || !float.IsFinite(args.Elevation))
            return;

        ent.Comp.Azimuth = Math.Clamp(args.Azimuth, -ent.Comp.Traverse, ent.Comp.Traverse);
        ent.Comp.Elevation = Math.Clamp(args.Elevation, ent.Comp.MinElevation, ent.Comp.MaxElevation);

        var targetSector = string.IsNullOrWhiteSpace(args.TargetSector) ? null : args.TargetSector;
        if (targetSector != null &&
            _sectors.TryGetSectorOfEntity(ent, out var fromSector) &&
            !DHSectorFire.AllowsTarget(fromSector, targetSector, _sectors.NeighborsOf(fromSector), sameSectorOnly: false))
        {
            _popup.PopupEntity(Loc.GetString("dh-field-gun-sector-not-adjacent", ("sector", (object) targetSector)), ent,
                args.Actor);
            targetSector = null;
        }

        if (targetSector != null &&
            _sectors.TryGetSectorOfEntity(ent, out var own) &&
            targetSector == own)
        {
            targetSector = null;
        }

        ent.Comp.TargetSector = targetSector;
        Dirty(ent);
        UpdateFieldGunUi(ent);
    }

    /// <summary>Направление ствола в мире: направление лафета плюс горизонтальный угол (вправо — по часовой).</summary>
    private Angle FieldGunDirection(Entity<DHFieldGunComponent> ent)
    {
        return _transform.GetWorldRotation(ent) - Angle.FromDegrees(ent.Comp.Azimuth);
    }

    private DHFieldGunShellComponent? LoadedShellComp(DHFieldGunComponent gun)
    {
        if (gun.Loaded is not { } loaded || !_protoManager.TryIndex(loaded, out var proto) ||
            !proto.TryGetComponent<DHFieldGunShellComponent>(out var shell, EntityManager.ComponentFactory))
        {
            return null;
        }

        return shell;
    }

    private bool FieldGunReady(Entity<DHFieldGunComponent> ent, out string status)
    {
        var xform = Transform(ent);
        if (ent.Comp.BarrelBroken)
            status = Loc.GetString("dh-field-gun-status-barrel-broken");
        else if (HasComp<DHUndergroundMapComponent>(xform.MapUid))
            status = Loc.GetString("dh-field-gun-status-underground");
        else if (ent.Comp.Elevation > ent.Comp.DirectFireMaxElevation && _zLevels.IsCovered(ent.Owner))
            status = Loc.GetString("dh-field-gun-status-covered");
        else if (LoadedShellComp(ent.Comp) is not { } shell)
            status = Loc.GetString("dh-field-gun-status-empty");
        else if (ent.Comp.Elevation > shell.MaxElevation)
            status = Loc.GetString("dh-field-gun-status-too-high", ("max", (int) shell.MaxElevation));
        else
        {
            // Без закрепления стрелять можно: откатит и разброс больше.
            status = Loc.GetString(xform.Anchored ? "dh-field-gun-status-ready" : "dh-field-gun-status-ready-unanchored");
            return true;
        }

        return false;
    }

    private void UpdateFieldGunUi(Entity<DHFieldGunComponent> ent)
    {
        var ready = FieldGunReady(ent, out var status);
        var shell = LoadedShellComp(ent.Comp);
        string? loadedName = ent.Comp.Loaded is { } loaded && _protoManager.TryIndex(loaded, out var loadedProto)
            ? loadedProto.Name
            : null;
        int? predicted = shell == null
            ? null
            : (int) MathF.Round(DHFieldGunBallistics.Range(shell.MaxRange, ent.Comp.Elevation));

        // Таблица стрельб: все снаряды этого калибра.
        var table = new List<DHFieldGunTableRow>();
        foreach (var proto in _protoManager.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryGetComponent<DHFieldGunShellComponent>(out var row, EntityManager.ComponentFactory) ||
                row.Caliber != ent.Comp.Caliber)
            {
                continue;
            }

            var ranges = TableAngles
                .Select(a => a <= row.MaxElevation ? (int) MathF.Round(DHFieldGunBallistics.Range(row.MaxRange, a)) : -1)
                .ToList();
            table.Add(new DHFieldGunTableRow(proto.Name, row.MaxElevation, ranges));
        }

        table.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));

        // Метки ЛЦУ: дистанция и горизонтальный угол до метки относительно лафета.
        // LC optional: метки с соседних секторов тоже показываем (тот же XY-конвент stub-карт).
        var marks = new List<DHFieldGunMarkEntry>();
        var xform = Transform(ent);
        string? currentSector = null;
        var neighbors = new List<DHFieldGunSectorEntry>();
        if (xform.MapUid is { } map)
        {
            var position = _transform.GetWorldPosition(xform);
            var facing = _transform.GetWorldRotation(xform);
            var side = FactionOf(ent);
            AddFieldGunMarks(marks, map, null, side, position, facing, 200f);

            if (_sectors.TryGetSectorOfMap(map, out currentSector))
            {
                foreach (var neighborId in _sectors.NeighborsOf(currentSector))
                {
                    var name = _protoManager.TryIndex<Content.Shared._DarkestHour.Assault.DHPlanetSectorPrototype>(
                                   neighborId, out var proto)
                        ? Loc.GetString(proto.Name)
                        : neighborId;
                    neighbors.Add(new DHFieldGunSectorEntry(neighborId, name));
                    if (_sectors.TryGetSectorMap(neighborId, out var neighborMap))
                        AddFieldGunMarks(marks, neighborMap, neighborId, side, position, facing, 200f);
                }
            }
        }

        _ui.SetUiState(ent.Owner, DHFieldGunUiKey.Key, new DHFieldGunState(ent.Comp.Caliber, ent.Comp.Azimuth,
            ent.Comp.Elevation, ent.Comp.Traverse, ent.Comp.MinElevation, ent.Comp.MaxElevation,
            ent.Comp.DirectFireMaxElevation, loadedName, shell?.MaxRange, shell?.MaxElevation ?? ent.Comp.MaxElevation,
            predicted, xform.Anchored, ready, status, TableAngles, table,
            marks)
        {
            Position = _transform.GetWorldPosition(xform),
            Facing = (float) _transform.GetWorldRotation(xform).Theta,
            Map = FieldGunMapState(ent, xform.MapUid),
            Crate = CrateEntries(ent),
            Faults = FieldGunFaults(ent.Comp),
            Unanchored = !xform.Anchored,
            CurrentSector = currentSector,
            TargetSector = ent.Comp.TargetSector,
            NeighborSectors = neighbors,
        });
    }

    private void AddFieldGunMarks(
        List<DHFieldGunMarkEntry> marks,
        EntityUid map,
        string? sector,
        DHAssaultFaction? side,
        Vector2 from,
        Angle facing,
        float maxDistance)
    {
        var found = new List<DHLaserMarkEntry>();
        CollectMarks(map, side, from, null, maxDistance, found);
        foreach (var mark in found)
        {
            var toMark = mark.Position - from;
            var bearing = Angle.FromWorldVec(toMark);
            var azimuth = -(bearing - facing).Degrees;
            azimuth = ((azimuth + 180) % 360 + 360) % 360 - 180;
            marks.Add(new DHFieldGunMarkEntry(mark.Code, mark.Distance, (float) azimuth, sector));
        }
    }

    /// <summary>Тактическая карта для окна наводчика: только если пушка на поверхности планеты.</summary>
    private DHOverwatchState? FieldGunMapState(Entity<DHFieldGunComponent> ent, EntityUid? map)
    {
        if (map == null || _tacmap.GetSurfaceMap() is not { } surface || surface != map)
            return null;

        var faction = _ui.GetActors(ent.Owner, DHFieldGunUiKey.Key).Select(a => FactionOf(a)).FirstOrDefault(f => f != null)
                      ?? (TryComp<DHScanTargetComponent>(ent, out var scan) ? ScanFactionOf(ent, scan) : null)
                      ?? DHAssaultFaction.Republic;
        return new DHOverwatchState(faction, new List<DHOverwatchEntry>(), new Dictionary<NetEntity, NetEntity>(),
            GetNetEntity(surface), _tacmap.TerrainVersion(surface), _tacmap.Markers(faction, surface));
    }

    private void OnFieldGunTerrainRequest(Entity<DHFieldGunComponent> ent, ref DHTacticalMapRequestMessage args)
    {
        if (_tacmap.GetSurfaceMap() is { } surface && TryComp<ActorComponent>(args.Actor, out var actor))
            _tacmap.SendTerrain(surface, actor.PlayerSession);
    }

    #endregion

    #region Выстрел

    private void OnFieldGunFire(Entity<DHFieldGunComponent> ent, ref DHFieldGunFireMessage args)
    {
        if (!FieldGunReady(ent, out var status) || LoadedShellComp(ent.Comp) is not { } shell)
        {
            _popup.PopupEntity(status, ent, args.Actor);
            return;
        }

        if (!TryResolveFieldGunFireMap(ent, out var fireMapId, out var fromSector, out var targetSector,
                out var crossSector, out var sectorError))
        {
            _popup.PopupEntity(sectorError, ent, args.Actor);
            return;
        }

        // Картечь только локально — конус на соседнюю карту не переносим.
        if (shell.Pellets > 0 && crossSector)
        {
            _popup.PopupEntity(Loc.GetString("dh-field-gun-sector-no-canister"), ent, args.Actor);
            return;
        }

        ent.Comp.Loaded = null;
        ent.Comp.NextLoad = _timing.CurTime + ent.Comp.ReloadTime;
        ent.Comp.Shots++;
        Dirty(ent);

        var xform = Transform(ent);
        var anchored = xform.Anchored;
        var origin = _transform.GetWorldPosition(xform);

        // Разбитый прицел — вдвое хуже; без закрепления пушку при выстреле ведёт.
        // Cross-sector: разброс↑ (proposals §5).
        var spread = (ent.Comp.SightBroken ? 2f : 1f) * (anchored ? 1f : ent.Comp.UnanchoredSpread);
        if (crossSector)
            spread *= DHSectorFire.CrossSectorSpreadFactor;
        var azimuthSpread = ent.Comp.AzimuthSpread * spread;
        var rangeSpread = ent.Comp.RangeSpread * spread;
        var direction = FieldGunDirection(ent) + Angle.FromDegrees(_random.NextFloat(-azimuthSpread, azimuthSpread));
        var range = DHFieldGunBallistics.Range(shell.MaxRange, ent.Comp.Elevation) *
                    (1f + _random.NextFloat(-rangeSpread, rangeSpread));
        var dirVec = direction.ToWorldVec();
        var barrelDir = FieldGunDirection(ent).ToWorldVec();

        DropCasing(ent, origin, barrelDir, xform.MapID);
        if (!anchored)
            FieldGunRecoil(ent, barrelDir);

        _audio.PlayPvs(FieldGunFireSound, ent, AudioParams.Default.WithMaxDistance(50f).WithVolume(2f));
        RaiseLocalEvent(new Content.Server._DarkestHour.Recon.DHArtilleryFiredEvent(ent, FactionOf(args.Actor)));
        _hearing.Blast(_transform.GetMapCoordinates(ent), 70f, 8f);
        _distant.Cannon(_transform.GetMapCoordinates(ent), 220f); // план осады п. 20
        foreach (var actor in _lookup.GetEntitiesInRange<ActorComponent>(_transform.GetMapCoordinates(ent), 6f))
        {
            _recoil.KickCamera(actor, -dirVec * 0.5f);
        }

        if (shell.Pellets > 0)
        {
            // Картечь: конус пуль, бьёт пехоту в упор.
            for (var i = 0; i < shell.Pellets; i++)
            {
                var pelletDir = (direction + Angle.FromDegrees(_random.NextFloat(-shell.PelletSpread, shell.PelletSpread)))
                    .ToWorldVec();
                var pellet = Spawn(shell.Projectile, new MapCoordinates(origin + pelletDir * 0.6f, xform.MapID));
                _guns.ShootProjectile(pellet, pelletDir, Vector2.Zero, ent, args.Actor,
                    shell.DirectSpeed * _random.NextFloat(0.85f, 1.1f));
            }
        }
        else if (ent.Comp.Elevation <= ent.Comp.DirectFireMaxElevation)
        {
            // Прямая наводка: снаряд летит снарядом и бьёт в первое препятствие.
            // Глубина проёма при падении — от угла возвышения (градус), не плоский single-step.
            var projectile = Spawn(shell.Projectile, new MapCoordinates(origin + dirVec * 0.6f, xform.MapID));
            var flight = EnsureComp<DHFieldShellProjectileComponent>(projectile);
            flight.Warhead = shell.Warhead;
            flight.Caliber = ent.Comp.Caliber;
            flight.Origin = origin;
            flight.MaxDistance = range;
            flight.Clearance = ent.Comp.Clearance;
            flight.OpeningTransitDepth = DHZLevelSystem.FieldGunOpeningTransitDepth(ent.Comp.Elevation,
                ent.Comp.DirectFireMaxElevation);

            if (TryComp<ProjectileComponent>(projectile, out var projComp) && ent.Comp.Caliber != 75)
                projComp.Damage *= ent.Comp.Caliber / 75f;

            _guns.ShootProjectile(projectile, dirVec, Vector2.Zero, ent, args.Actor, shell.DirectSpeed);
        }
        else
        {
            // Навесной огонь: падает в расчётной точке, по пути не задевает ничего.
            // OpenShaft (−1 через люк) только при достаточно крутом угле (CMU/RuCM по градусу).
            var impact = origin + dirVec * range;
            var flight = DHFieldGunBallistics.FlightTime(range, ent.Comp.Elevation);
            if (crossSector)
                flight *= DHSectorFire.CrossSectorFlightFactor;

            _strikes.Add(new Strike
            {
                Role = DHGunRole.Artillery,
                Mortar = true,
                OpenShaft = DHZLevelSystem.FieldGunAllowsOpenShaft(ent.Comp.Elevation,
                    ent.Comp.DirectFireMaxElevation),
                Faction = FactionOf(args.Actor),
                Warhead = shell.Warhead,
                Caliber = ent.Comp.Caliber,
                Target = new MapCoordinates(impact, fireMapId),
                ImpactAt = _timing.CurTime + TimeSpan.FromSeconds(flight),
            });
        }

        UpdateFieldGunUi(ent);
    }

    /// <summary>
    /// Карта выстрела: свой сектор или соседний (граф). Не соседний / нет карты — отказ до списания снаряда.
    /// </summary>
    private bool TryResolveFieldGunFireMap(
        Entity<DHFieldGunComponent> ent,
        out MapId fireMapId,
        out string? fromSector,
        out string? targetSector,
        out bool crossSector,
        out string error)
    {
        var xform = Transform(ent);
        fireMapId = xform.MapID;
        fromSector = null;
        targetSector = ent.Comp.TargetSector;
        crossSector = false;
        error = string.Empty;

        if (!_sectors.TryGetSectorOfEntity(ent, out var sector))
        {
            // Нет графа секторов — только локальная карта (как до S4).
            if (!string.IsNullOrEmpty(targetSector))
            {
                error = Loc.GetString("dh-field-gun-sector-no-graph");
                return false;
            }

            return true;
        }

        fromSector = sector;
        if (string.IsNullOrEmpty(targetSector) || targetSector == fromSector)
        {
            targetSector = fromSector;
            return true;
        }

        if (!DHSectorFire.AllowsTarget(fromSector, targetSector, _sectors.NeighborsOf(fromSector), sameSectorOnly: false))
        {
            error = Loc.GetString("dh-field-gun-sector-not-adjacent", ("sector", targetSector));
            return false;
        }

        if (!_sectors.TryResolveAdjacentSectorMap(fromSector, targetSector, out var targetMap))
        {
            error = Loc.GetString("dh-field-gun-sector-map-missing", ("sector", targetSector));
            return false;
        }

        fireMapId = Transform(targetMap).MapID;
        crossSector = true;
        return true;
    }

    /// <summary>
    /// Прямая наводка: локально — снаряд с дула; в соседний сектор — map-hop через устье тоннеля
    /// (или fallback: спавн у расчётной точки на целевой карте).
    /// </summary>
    private void FireFieldGunDirect(
        Entity<DHFieldGunComponent> ent,
        DHFieldGunShellComponent shell,
        EntityUid shooter,
        Vector2 origin,
        Vector2 dirVec,
        float range,
        MapId fireMapId,
        string? fromSector,
        string? targetSector,
        bool crossSector)
    {
        Vector2 spawn;
        Vector2 flightDir = dirVec;
        float maxDistance = range;
        Vector2 flightOrigin = origin;

        if (crossSector && fromSector != null && targetSector != null &&
            _sectors.TryGetTunnelExit(fromSector, targetSector, out var exit, out var inward))
        {
            // Map-hop: снаряд появляется у выхода тоннеля на соседней карте и летит внутрь сектора.
            spawn = exit + inward * 0.6f;
            flightDir = inward;
            flightOrigin = exit;
            maxDistance = MathF.Max(range * 0.35f, 8f);
        }
        else if (crossSector)
        {
            // Нет тоннеля: hop снаряда к расчётной точке на целевой карте (те же XY, что навес).
            var impact = origin + dirVec * range;
            spawn = impact - dirVec * MathF.Min(range, 12f);
            flightOrigin = spawn;
            maxDistance = MathF.Min(range, 12f);
        }
        else
        {
            spawn = origin + dirVec * 0.6f;
        }

        var projectile = Spawn(shell.Projectile, new MapCoordinates(spawn, fireMapId));
        var flight = EnsureComp<DHFieldShellProjectileComponent>(projectile);
        flight.Warhead = shell.Warhead;
        flight.Caliber = ent.Comp.Caliber;
        flight.Origin = flightOrigin;
        flight.MaxDistance = maxDistance;
        flight.Clearance = ent.Comp.Clearance;

        if (TryComp<ProjectileComponent>(projectile, out var projComp) && ent.Comp.Caliber != 75)
            projComp.Damage *= ent.Comp.Caliber / 75f;

        _guns.ShootProjectile(projectile, flightDir, Vector2.Zero, ent, shooter, shell.DirectSpeed);
    }

    private void OnFieldShellHit(Entity<DHFieldShellProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        // Подкалиберный прошивает цели сам (пробитие снаряда), остальные рвутся на первой.
        if (ent.Comp.Warhead == DHWarhead.ArmorPiercing)
            return;

        // Попадание в сущность на своей карте — удар здесь, без провала через проём.
        FieldShellBurst(ent, throughOpening: false);
    }

    /// <param name="throughOpening">
    /// true — дальность падения над проёмом: импакт на нижнем Z через отверстие (глубина от угла возвышения).
    /// false — попадание в цель на карте полёта.
    /// </param>
    private void FieldShellBurst(Entity<DHFieldShellProjectileComponent> ent, bool throughOpening)
    {
        if (ent.Comp.Done)
            return;

        ent.Comp.Done = true;
        var at = _transform.GetMapCoordinates(ent);
        if (throughOpening)
            at = _zLevels.ResolveOpeningImpact(at, ent.Comp.OpeningTransitDepth);

        if (ent.Comp.Warhead == DHWarhead.ArmorPiercing)
            ScorchAt(at, 0.5f);
        else
            Detonate(ent.Comp.Warhead, ent.Comp.Caliber, at, 0.8f, false);

        QueueDel(ent);
    }

    /// <summary>Снаряды прямой наводки, долетевшие до дальности падения, — рвутся на земле (или ниже через проём).</summary>
    private void UpdateFieldShells()
    {
        var query = EntityQueryEnumerator<DHFieldShellProjectileComponent, TransformComponent>();
        var landed = new List<Entity<DHFieldShellProjectileComponent>>();
        while (query.MoveNext(out var uid, out var shell, out var xform))
        {
            if (!shell.Done && Vector2.Distance(_transform.GetWorldPosition(xform), shell.Origin) >= shell.MaxDistance)
                landed.Add((uid, shell));
        }

        foreach (var shell in landed)
        {
            FieldShellBurst(shell, throughOpening: true);
        }
    }

    #endregion
}
