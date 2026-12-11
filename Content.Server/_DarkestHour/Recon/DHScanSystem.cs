using System.Linq;
using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Carrier;
using Content.Server._DarkestHour.ControlPoints;
using Content.Server._DarkestHour.HeavyGuns;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Carrier;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Levels;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared._DarkestHour.Recon;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared._DarkestHour.Vehicles;
using Content.Server.GameTicking;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Recon;

/// <summary>
/// Пост РЭР (решения автора 2026-12-03, claude/scan-camo-design.md). Империя — офицер РЭР на мостике авианосца:
/// <list type="bullet">
/// <item><b>широкий скан</b> — вся поверхность под авианосцем, грубо: база, ПКО, техника с заведённым двигателем,
/// орудия, крупные скопления пехоты; отчёт — по радио стороне;</item>
/// <item><b>секторный</b> — круг, точнее: пехота поодиночке, заглушённая техника, «аномалии» сильных полей;</item>
/// <item><b>точечный</b> — держится на месте и тратит мощность, пока включён: точные позиции, а маскировочное поле в
/// круге пробивается накоплением (15 / 30 / 60 с по мощности поля, из атмосферы — вдвое быстрее);</item>
/// <item><b>пассивный перехват</b> — ЭМ-источники противника: РЛС, генераторы полей, глушилки, включённые
/// сканеры, радиопередачи (направление);</item>
/// <item>целеуказание (метка для орбитального удара и штурмовика), РЭБ (рации и РЛС противника в круге), ложные
/// сигнатуры на РЛС противника.</item>
/// </list>
/// Из атмосферы скан сильнее и точнее, с орбиты — слабее; повреждённый мостик — разброс вдвое больше, мощность
/// восстанавливается вдвое медленнее. Подземные уровни сверху не видно, крыша прячет пехоту от широкого и
/// секторного скана (технику — от широкого). Активный скан засекает РЛС противника: сектор и направление.
/// Республика — радиотехник у РЛС: перехват, РЭБ, ложные цели, без своего активного скана.
/// </summary>
public sealed partial class DHScanSystem : EntitySystem
{
    [Dependency] private DHAssaultRuleSystem _assault = default!;
    [Dependency] private ServerGameTicker _gameTicker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DHCarrierDamageSystem _carrierDamage = default!;
    [Dependency] private DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private DHCarrierOrbitSystem _carrierOrbit = default!;
    [Dependency] private DHCelestialSystem _celestial = default!;
    [Dependency] private DHElectronicWarfareSystem _ew = default!;
    [Dependency] private DHCamoFieldSystem _fields = default!;
    [Dependency] private DHHeavyGunSystem _guns = default!;
    [Dependency] private DHLandingSystem _landing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DHPocketScannerSystem _pocket = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DHTacticalMapSystem _tacmap = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private DHZLevelSystem _zLevels = default!;

    private const string LaserMarkProto = "DHLaserMark";

    private static readonly SoundSpecifier ScanSound = new SoundPathSpecifier("/Audio/Machines/scan_finish.ogg");

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PassiveInterval = TimeSpan.FromSeconds(5);

    /// <summary>Сколько засечка скана противника держится на тактической карте.</summary>
    private static readonly TimeSpan SectorLifetime = TimeSpan.FromSeconds(30);

    /// <summary>Объявлять о засечённом точечном скане не чаще этого.</summary>
    private static readonly TimeSpan PointAnnounceCooldown = TimeSpan.FromSeconds(20);

    /// <summary>Сколько держится метка точечного скана (обновляется каждую секунду, пока скан идёт).</summary>
    private static readonly TimeSpan PointContactLifetime = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan PassiveContactLifetime = TimeSpan.FromSeconds(30);

    /// <summary>Целеуказание: ближе этого к свежему контакту (или в круге точечного скана).</summary>
    private const float DesignateReach = 4f;

    /// <summary>Пробитие поля без скана спадает на столько в секунду.</summary>
    private const float BreachDecay = 0.5f;

    private const int LogSize = 12;

    private TimeSpan _nextUpdate;
    private readonly Dictionary<DHAssaultFaction, TimeSpan> _nextPointAnnounce = new();
    private readonly HashSet<EntityUid> _scannedFields = new();
    private readonly Dictionary<EntityUid, TimeSpan> _warned = new();

    /// <summary>Предупреждать бойца о скане не чаще этого.</summary>
    private static readonly TimeSpan WarnCooldown = TimeSpan.FromSeconds(20);

    #region Контакты

    /// <summary>Отметка скана на тактической карте стороны.</summary>
    public sealed class Contact
    {
        public DHAssaultFaction? Side;
        public EntityUid Map;
        public Vector2 Position;

        /// <summary>Не точка, а «где-то в круге».</summary>
        public float Radius;

        public string Label = string.Empty;

        /// <summary>Одиночный боец: точка без подписи.</summary>
        public bool Blip;

        /// <summary>Что засечено (точечный скан обновляет ту же отметку).</summary>
        public EntityUid? Source;

        public TimeSpan Seen;
        public TimeSpan Lifetime;

        public TimeSpan Until => Seen + Lifetime;

        /// <summary>Старше половины срока — бледная («последний раз видели здесь»).</summary>
        public bool Stale(TimeSpan now) => now - Seen > Lifetime / 2;
    }

    private readonly List<Contact> _contacts = new();

    public IReadOnlyList<Contact> Contacts => _contacts;

    private void AddContact(DHAssaultFaction? side, EntityUid map, Vector2 position, float radius, string label,
        bool blip, TimeSpan lifetime, EntityUid? source = null)
    {
        var now = _timing.CurTime;
        if (source != null)
        {
            foreach (var existing in _contacts)
            {
                if (existing.Source != source || existing.Side != side)
                    continue;

                existing.Map = map;
                existing.Position = position;
                existing.Radius = radius;
                existing.Label = label;
                existing.Blip = blip;
                existing.Seen = now;
                existing.Lifetime = lifetime;
                return;
            }
        }

        _contacts.Add(new Contact
        {
            Side = side,
            Map = map,
            Position = position,
            Radius = radius,
            Label = label,
            Blip = blip,
            Source = source,
            Seen = now,
            Lifetime = lifetime,
        });
    }

    #endregion

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHEWConsoleComponent, MapInitEvent>(OnMapInit);
        Subs.BuiEvents<DHEWConsoleComponent>(DHEWConsoleUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<DHEWActionMessage>(OnAction);
            subs.Event<DHEWStopPointMessage>(OnStopPoint);
            subs.Event<DHEWPassiveMessage>(OnPassive);
            subs.Event<DHEWJamTierMessage>(OnJamTier);
            subs.Event<DHTacticalMapRequestMessage>(OnTerrainRequest);
        });
    }

    private void OnMapInit(Entity<DHEWConsoleComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Power < 0f)
            ent.Comp.Power = ent.Comp.MaxPower;
    }

    #region Где пост и что видит

    /// <summary>Условия работы поста.</summary>
    private readonly record struct Situation(
        EntityUid? Surface,
        EntityUid? Ground,
        DHAssaultFaction? Side,
        bool Atmosphere,
        bool Damaged,
        string Status)
    {
        public bool Working => Ground != null;
    }

    private Situation Situate(Entity<DHEWConsoleComponent> ent)
    {
        var side = ent.Comp.Faction ?? _guns.FactionOf(ent);
        var damaged = Transform(ent).GridUid is { } grid && HasComp<DHCarrierCompartmentsComponent>(grid) &&
                      _carrierDamage.Damaged(grid, DHCarrierCompartmentKind.Bridge);

        // Республика: пост у РЛС, работает, пока работает РЛС; поле — поверхность, где стоит РЛС.
        if (ent.Comp.NeedsRadar)
        {
            var ground = _ew.Ground(Transform(ent).MapUid);
            if (ground == null)
                return new Situation(null, null, side, false, false, Loc.GetString("dh-ew-status-no-radar"));

            var radars = EntityQueryEnumerator<DHRadarComponent, TransformComponent>();
            while (radars.MoveNext(out var radarUid, out var radar, out var radarXform))
            {
                if (side == null || radar.Faction != side || _ew.Ground(radarXform.MapUid) != ground ||
                    !_guns.RadarWorking(radarUid, radar))
                    continue;

                return new Situation(ground, ground, side, false, false, Loc.GetString("dh-ew-status-radar"));
            }

            return new Situation(null, null, side, false, false, Loc.GetString("dh-ew-status-no-radar"));
        }

        if (ScanSurface(ent) is not { } surface)
            return new Situation(null, null, side, false, damaged, Loc.GetString("dh-ew-status-no-surface"));

        var atmosphere = HasComp<DHPlanetAtmosphereMapComponent>(_carrierDecks.BaseMap(Transform(ent).MapUid));
        var status = Loc.GetString(atmosphere ? "dh-ew-status-atmosphere" : "dh-ew-status-orbit",
            ("surface", Name(surface)));
        if (damaged)
            status += "\n" + Loc.GetString("dh-ew-status-damaged");

        if (Transform(ent).GridUid is { } ewGrid &&
            HasComp<DHAssaultCarrierComponent>(_carrierDecks.HullOf(ewGrid)) &&
            _carrierOrbit.TryGetOrbit(out var ewOrbit))
        {
            status += "\n" + Loc.GetString("dh-ew-status-orbit-arc",
                ("longitude", DHCarrierOrbitMath.ToDegrees(ewOrbit.OrbitAngle).ToString("0")),
                ("arc", (DHCarrierOrbitMath.ToDegrees(ewOrbit.CoverageHalfAngle) * 2f).ToString("0")));
        }

        return new Situation(surface, _ew.Ground(surface), side, atmosphere, damaged, status);
    }

    /// <summary>РЭБ с авианосца: точка в покрытии орбиты. Пост без орбиты (Республика у РЛС) — всегда ок.</summary>
    private bool OrbitCoversPoint(EntityUid console, Vector2 surfacePoint)
    {
        if (!_carrierOrbit.HasLiveOrbit())
            return true;

        if (Transform(console).GridUid is not { } grid ||
            !HasComp<DHAssaultCarrierComponent>(_carrierDecks.HullOf(grid)))
            return true;

        return _carrierOrbit.CoversSurfacePoint(surfacePoint);
    }

    /// <summary>Поверхность, которую видно с места поста: тело, в атмосфере которого висим, иначе любая в системе.</summary>
    private EntityUid? ScanSurface(EntityUid console)
    {
        // Палубы авианосца — отдельные карты над картой корпуса.
        var map = _carrierDecks.BaseMap(Transform(console).MapUid);
        if (TryComp<DHPlanetAtmosphereMapComponent>(map, out var atmosphere))
            return _landing.GetSurface(atmosphere.System, atmosphere.Body);

        if (!_celestial.TryGetSystem(map, out var system, out _))
            return null;

        var surfaces = EntityQueryEnumerator<DHPlanetSurfaceMapComponent>();
        while (surfaces.MoveNext(out var uid, out var surface))
        {
            if (surface.System == system.ID)
                return uid;
        }

        return null;
    }

    /// <summary>Уровень Z карты поверхности (без стопки — 0); null — не эта поверхность.</summary>
    private int? LevelOn(EntityUid ground, EntityUid? map)
    {
        if (map is not { } m || _ew.Ground(m) != ground)
            return null;

        return _zLevels.TryGetLevel(m, out var level) ? level.Level : 0;
    }

    #endregion

    #region Скан

    private enum Mode : byte
    {
        Wide,
        Sector,
        Point,
    }

    /// <summary>Что и насколько точно видит режим.</summary>
    private readonly record struct Quality(
        float Spread,
        int ClusterMin,
        bool Singles,
        bool InfantryUnderRoof,
        bool VehiclesUnderRoof,
        bool EngineOffVehicles,
        DHCamoFieldPower AnomalyFrom,
        TimeSpan Lifetime);

    private Quality QualityOf(Mode mode, Situation where)
    {
        var spread = mode switch
        {
            Mode.Wide => where.Atmosphere ? 3f : 6f,
            Mode.Sector => where.Atmosphere ? 1f : 2f,
            _ => where.Atmosphere ? 0f : 0.5f,
        };

        if (where.Damaged)
            spread = spread * 2f + 0.5f;

        return mode switch
        {
            Mode.Wide => new Quality(spread, where.Atmosphere ? 4 : 6, false, false, false, false,
                DHCamoFieldPower.High, TimeSpan.FromSeconds(90)),
            Mode.Sector => new Quality(spread, 0, true, false, true, true, DHCamoFieldPower.Medium,
                TimeSpan.FromSeconds(60)),
            _ => new Quality(spread, 0, true, true, true, true, DHCamoFieldPower.Low, PointContactLifetime),
        };
    }

    /// <summary>Находка скана.</summary>
    private sealed class Finding
    {
        public EntityUid? Source;
        public EntityUid Map;
        public Vector2 Position;
        public string Label = string.Empty;
        public bool Infantry;
        public float Radius;
    }

    /// <summary>
    /// Прочесать круг (или всю поверхность) и поставить отметки стороне. Возвращает строки отчёта.
    /// </summary>
    private List<string> Sweep(Situation where, Mode mode, Vector2? center, float radius,
        EntityUid? orbitConsole = null)
    {
        var lines = new List<string>();
        if (where.Ground is not { } ground)
            return lines;

        var side = where.Side;
        var quality = QualityOf(mode, where);

        bool InArea(Vector2 position)
        {
            if (center is { } c && Vector2.Distance(c, position) > radius)
                return false;

            // Широкий / точечный скан с авианосца: вне дуги орбиты не засекаем.
            if (orbitConsole is { } console && !OrbitCoversPoint(console, position))
                return false;

            return true;
        }

        // Глушилки в зоне скана: под ними — только «помехи».
        var jammed = new List<DHCamoFieldSystem.Field>();
        foreach (var field in _fields.Fields)
        {
            if (field.Jammer && field.Ground == ground &&
                (center is not { } c || Vector2.Distance(c, field.Position) <= radius + field.Radius))
            {
                jammed.Add(field);
            }
        }

        bool Jammed(int level, Vector2 position) =>
            jammed.Any(j => Math.Abs(j.Level - level) <= 1 && Vector2.Distance(j.Position, position) <= j.Radius);

        var findings = new List<Finding>();
        var infantry = new List<Finding>();

        // Пехота.
        var mobs = EntityQueryEnumerator<DHAssaultFighterComponent, MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out var fighter, out var mob, out var xform))
        {
            if (side != null && fighter.Faction == side || !_mobState.IsAlive(uid, mob) ||
                LevelOn(ground, xform.MapUid) is not { } level || level < 0 || HasComp<DHCamoHiddenComponent>(uid))
            {
                continue;
            }

            var position = _transform.GetWorldPosition(xform);
            if (!InArea(position) || Jammed(level, position) ||
                !quality.InfantryUnderRoof && _zLevels.IsCovered(new MapCoordinates(position, xform.MapID)))
            {
                continue;
            }

            infantry.Add(new Finding { Source = uid, Map = xform.MapUid!.Value, Position = position, Infantry = true });
        }

        // Обманки противника: для скана — как пехота.
        foreach (var decoy in _ew.Decoys)
        {
            if (decoy.By == side || decoy.Ground != ground)
                continue;

            foreach (var point in decoy.Points)
            {
                if (InArea(point) && !Jammed(0, point))
                    infantry.Add(new Finding { Map = ground, Position = point, Infantry = true });
            }
        }

        // Техника.
        var vehicles = EntityQueryEnumerator<DHVehicleComponent, TransformComponent>();
        while (vehicles.MoveNext(out var uid, out var vehicle, out var xform))
        {
            if (side != null && vehicle.Faction == side || LevelOn(ground, xform.MapUid) is not { } level ||
                level < 0 || HasComp<DHCamoHiddenComponent>(uid))
            {
                continue;
            }

            var position = _transform.GetWorldPosition(xform);
            var moving = TryComp<PhysicsComponent>(uid, out var physics) && physics.LinearVelocity.Length() > 0.2f;
            if (!InArea(position) || Jammed(level, position) ||
                !quality.EngineOffVehicles && !vehicle.EngineRunning && !moving ||
                !quality.VehiclesUnderRoof && _zLevels.IsCovered(new MapCoordinates(position, xform.MapID)))
            {
                continue;
            }

            findings.Add(new Finding { Source = uid, Map = xform.MapUid!.Value, Position = position, Label = Name(uid) });
        }

        // Орудия, зенитки, база, ПКО.
        var targets = EntityQueryEnumerator<DHScanTargetComponent, TransformComponent>();
        while (targets.MoveNext(out var uid, out var target, out var xform))
        {
            if (HasComp<DHVehicleComponent>(uid) || LevelOn(ground, xform.MapUid) is not { } level || level < 0)
                continue;

            var owner = _guns.ScanFactionOf(uid, target);
            if (side != null && owner == side)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (!InArea(position) || !target.AlwaysVisible && (HasComp<DHCamoHiddenComponent>(uid) || Jammed(level, position)))
                continue;

            var label = target.Kind switch
            {
                DHScanTargetKind.AntiOrbital => Loc.GetString("dh-scan-kind-anti-orbital"),
                DHScanTargetKind.Base => Loc.GetString("dh-scan-kind-base"),
                DHScanTargetKind.AntiAir => Loc.GetString("dh-scan-kind-anti-air"),
                _ => Name(uid),
            };

            // Одинаковые объекты рядом (бункер ПКО из нескольких орудий) — одной отметкой.
            if (findings.Any(f => f.Label == label && Vector2.Distance(f.Position, position) <= 25f))
                continue;

            findings.Add(new Finding { Source = uid, Map = xform.MapUid!.Value, Position = position, Label = label });
        }

        // Маскировочные поля — «аномалией» без содержимого (сильные видно издалека, слабые — только точечным).
        foreach (var field in _fields.Fields)
        {
            if (field.Ground != ground || field.Level < 0 || !InArea(field.Position))
                continue;

            if (field.Jammer)
            {
                findings.Add(new Finding
                {
                    Source = field.Generator, Map = ground, Position = field.Position, Radius = field.Radius + 3f,
                    Label = Loc.GetString("dh-scan-kind-jamming"),
                });
                continue;
            }

            if (field.Breached || field.Power < quality.AnomalyFrom ||
                TryComp<DHCamoFieldGeneratorComponent>(field.Generator, out var gen) && gen.Faction == side && side != null)
            {
                continue;
            }

            findings.Add(new Finding
            {
                Source = field.Generator, Map = ground, Position = field.Position, Radius = field.Radius + 3f,
                Label = Loc.GetString("dh-scan-kind-anomaly"),
            });
        }

        // Скан атмосферы (решение автора 2026-12-03): воздушные цели и недавние пуски ПВО/ПКО.
        SweepAir(where, findings, InArea);

        // Пехота: поодиночке или только скопления.
        if (quality.Singles)
        {
            findings.AddRange(infantry);
        }
        else
        {
            var assigned = new bool[infantry.Count];
            for (var i = 0; i < infantry.Count; i++)
            {
                if (assigned[i])
                    continue;

                var members = new List<int>();
                for (var j = 0; j < infantry.Count; j++)
                {
                    if (!assigned[j] && Vector2.Distance(infantry[i].Position, infantry[j].Position) <= 10f)
                        members.Add(j);
                }

                if (members.Count < quality.ClusterMin)
                    continue;

                var sum = Vector2.Zero;
                foreach (var j in members)
                {
                    assigned[j] = true;
                    sum += infantry[j].Position;
                }

                findings.Add(new Finding
                {
                    Map = ground,
                    Position = sum / members.Count,
                    Radius = 8f,
                    Label = Loc.GetString("dh-scan-kind-infantry", ("count", members.Count)),
                });
            }
        }

        // Отметки и отчёт.
        var infantryCount = 0;
        foreach (var finding in findings)
        {
            var point = Jitter(finding.Position, quality.Spread);
            if (finding.Infantry)
            {
                infantryCount++;
                AddContact(side, finding.Map, point, 0f, string.Empty, true, quality.Lifetime,
                    mode == Mode.Point ? finding.Source : null);
                continue;
            }

            AddContact(side, finding.Map, point, finding.Radius, finding.Label, false, quality.Lifetime,
                mode == Mode.Point ? finding.Source : null);
            if (mode != Mode.Point)
            {
                lines.Add(Loc.GetString("dh-scan-line", ("name", finding.Label), ("x", (int) MathF.Round(point.X)),
                    ("y", (int) MathF.Round(point.Y))));
            }
        }

        if (infantryCount > 0 && mode != Mode.Point)
            lines.Add(Loc.GetString("dh-scan-line-infantry", ("count", infantryCount)));

        return lines;
    }

    /// <summary>
    /// Атмосфера над полем боя: корабли и челноки противника в небе и на уровнях воздуха, пуски ПВО и ПКО за последние
    /// 30 с (пуск выдаёт и замаскированную батарею).
    /// </summary>
    private void SweepAir(Situation where, List<Finding> findings, Func<Vector2, bool> inArea)
    {
        if (where.Ground is not { } ground)
            return;

        var side = where.Side;
        foreach (var launch in _ew.Launches)
        {
            if (launch.Ground != ground || launch.Faction == side && side != null || !inArea(launch.Position))
                continue;

            findings.Add(new Finding
            {
                Source = launch.Source,
                Map = ground,
                Position = launch.Position,
                Radius = 4f,
                Label = Loc.GetString(launch.AntiOrbital ? "dh-scan-kind-launch-ao" : "dh-scan-kind-launch-aa"),
            });
        }

        EntityUid? sky = null;
        if (TryComp<DHPlanetSurfaceMapComponent>(where.Surface, out var surface))
            sky = _landing.GetAtmosphere(surface.System, surface.Body);

        var grids = EntityQueryEnumerator<ShuttleComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out _, out var xform))
        {
            var inSky = sky != null && xform.MapUid == sky;
            var overField = !inSky && LevelOn(ground, xform.MapUid) is not null &&
                            _zLevels.IsAirLevel(xform.MapID);
            if (!inSky && !overField)
                continue;

            var owner = HasComp<DHDropshipComponent>(uid) ? DHAssaultFaction.Empire : _guns.FactionOf(uid);
            if (owner == null || owner == side)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (TryComp<PhysicsComponent>(uid, out var physics))
                position += _transform.GetWorldRotation(xform).RotateVec(physics.LocalCenter);

            if (!inArea(position))
                continue;

            findings.Add(new Finding
            {
                Source = uid,
                Map = ground,
                Position = position,
                Radius = 6f,
                Label = Loc.GetString("dh-scan-kind-air", ("name", Name(uid))),
            });
        }
    }

    /// <summary>Бойцы противника в круге скана слышат треск помех: «район сканируют».</summary>
    private void WarnScanned(Situation where, Vector2 center, float radius)
    {
        if (where.Ground is not { } ground)
            return;

        var now = _timing.CurTime;
        var fighters = EntityQueryEnumerator<DHAssaultFighterComponent, TransformComponent>();
        while (fighters.MoveNext(out var uid, out var fighter, out var xform))
        {
            if (where.Side != null && fighter.Faction == where.Side || LevelOn(ground, xform.MapUid) is not { } level ||
                level < 0 || Vector2.Distance(_transform.GetWorldPosition(xform), center) > radius ||
                _warned.TryGetValue(uid, out var next) && next > now)
            {
                continue;
            }

            _warned[uid] = now + WarnCooldown;
            _popup.PopupEntity(Loc.GetString("dh-ew-being-scanned"), uid, uid, PopupType.SmallCaution);
        }
    }

    private Vector2 Jitter(Vector2 position, float spread)
    {
        if (spread <= 0f)
            return position;

        return position + new Vector2(_random.NextFloat(-spread, spread), _random.NextFloat(-spread, spread));
    }

    /// <summary>РЛС противника засекла активный скан: сектор на её тактическую карту и сообщение по радио.</summary>
    private void Detected(Situation where, Mode mode, Vector2? center, float radius)
    {
        if (where.Side is not { } side || where.Ground is not { } ground)
            return;

        var enemy = side == DHAssaultFaction.Empire ? DHAssaultFaction.Republic : DHAssaultFaction.Empire;
        if (WorkingRadar(enemy, ground) is not { } radar)
            return;

        var modeName = Loc.GetString("dh-ew-mode-" + mode.ToString().ToLowerInvariant());
        if (center is not { } c)
        {
            AnnounceEnemy(enemy, Loc.GetString("dh-ew-detected-wide", ("mode", modeName)));
            return;
        }

        // Засечка — с ошибкой: центр сдвинут, круг шире.
        var shown = c + _random.NextAngle().ToVec() * _random.NextFloat(0f, 6f);
        _ew.AddSector(enemy, ground, shown, radius + 10f, modeName, SectorLifetime);

        var now = _timing.CurTime;
        if (mode == Mode.Point)
        {
            if (_nextPointAnnounce.TryGetValue(enemy, out var next) && next > now)
                return;

            _nextPointAnnounce[enemy] = now + PointAnnounceCooldown;
        }

        var offset = shown - radar.Position;
        AnnounceEnemy(enemy, Loc.GetString("dh-ew-detected-sector", ("mode", modeName),
            ("x", (int) MathF.Round(shown.X)), ("y", (int) MathF.Round(shown.Y)),
            ("direction", Loc.GetString("dh-ew-direction-" + Compass(offset))),
            ("distance", (int) MathF.Round(offset.Length() / 10f) * 10)));
    }

    /// <summary>Сообщение стороне о засечке: по радио и в журнал её постов РЭР.</summary>
    private void AnnounceEnemy(DHAssaultFaction enemy, string text)
    {
        _assault.AnnounceToFaction(enemy, Loc.GetString("dh-ew-radar-sender"), text);
        var consoles = EntityQueryEnumerator<DHEWConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if ((console.Faction ?? _guns.FactionOf(uid)) == enemy)
                AddLog((uid, console), text);
        }
    }

    private (EntityUid Uid, Vector2 Position)? WorkingRadar(DHAssaultFaction faction, EntityUid ground)
    {
        var radars = EntityQueryEnumerator<DHRadarComponent, TransformComponent>();
        while (radars.MoveNext(out var uid, out var radar, out var xform))
        {
            if (radar.Faction == faction && _ew.Ground(xform.MapUid) == ground && _guns.RadarWorking(uid, radar))
                return (uid, _transform.GetWorldPosition(xform));
        }

        return null;
    }

    /// <summary>Сторона света: n, ne, e, se, s, sw, w, nw (север — +Y).</summary>
    private static string Compass(Vector2 offset)
    {
        if (offset.LengthSquared() < 1f)
            return "here";

        var angle = MathF.Atan2(offset.X, offset.Y) * 180f / MathF.PI;
        if (angle < 0f)
            angle += 360f;

        var names = new[] { "n", "ne", "e", "se", "s", "sw", "w", "nw" };
        return names[(int) MathF.Round(angle / 45f) % 8];
    }

    #endregion

    #region Действия поста

    private void OnAction(Entity<DHEWConsoleComponent> ent, ref DHEWActionMessage args)
    {
        var comp = ent.Comp;
        var where = Situate(ent);
        if (!where.Working || (comp.Abilities & args.Action) == 0 || where.Ground is not { } ground)
        {
            UpdateUi(ent);
            return;
        }

        var point = args.Point;
        switch (args.Action)
        {
            case DHEWAbility.Wide:
            {
                if (!Spend(ent, comp.WideCost))
                    break;

                // Широкий скан: с орбиты режем находки вне дуги покрытия (мягкий гейт долготы).
                var lines = Sweep(where, Mode.Wide, null, 0f, ent);
                var report = lines.Count == 0
                    ? Loc.GetString("dh-scan-report-empty")
                    : string.Join("; ", lines);
                AddLog(ent, Loc.GetString("dh-ew-log-wide", ("report", report)));
                if (where.Side is { } faction)
                    _assault.AnnounceToFaction(faction, Loc.GetString("dh-scan-sender"), report);
                _audio.PlayPvs(ScanSound, ent.Owner);
                Detected(where, Mode.Wide, null, 0f);
                break;
            }
            case DHEWAbility.Sector:
            {
                if (!OrbitCoversPoint(ent, point))
                {
                    AddLog(ent, Loc.GetString("dh-ew-log-orbit-out-of-arc"));
                    _popup.PopupEntity(Loc.GetString("dh-ew-orbit-out-of-arc"), ent, args.Actor);
                    break;
                }

                if (!Spend(ent, comp.SectorCost))
                    break;

                var lines = Sweep(where, Mode.Sector, point, comp.SectorRadius, ent);
                AddLog(ent, Loc.GetString("dh-ew-log-sector", ("x", (int) point.X), ("y", (int) point.Y),
                    ("report", lines.Count == 0 ? Loc.GetString("dh-scan-report-empty") : string.Join("; ", lines))));
                _audio.PlayPvs(ScanSound, ent.Owner);
                Detected(where, Mode.Sector, point, comp.SectorRadius);
                WarnScanned(where, point, comp.SectorRadius);
                break;
            }
            case DHEWAbility.Point:
            {
                if (!OrbitCoversPoint(ent, point))
                {
                    AddLog(ent, Loc.GetString("dh-ew-log-orbit-out-of-arc"));
                    _popup.PopupEntity(Loc.GetString("dh-ew-orbit-out-of-arc"), ent, args.Actor);
                    break;
                }

                if (comp.Point == null && !Spend(ent, comp.PointStartCost))
                    break;

                comp.Point = point;
                AddLog(ent, Loc.GetString("dh-ew-log-point", ("x", (int) point.X), ("y", (int) point.Y)));
                Sweep(where, Mode.Point, point, comp.PointRadius, ent);
                Detected(where, Mode.Point, point, comp.PointRadius);
                WarnScanned(where, point, comp.PointRadius);
                break;
            }
            case DHEWAbility.Designate:
                if (!OrbitCoversPoint(ent, point))
                {
                    AddLog(ent, Loc.GetString("dh-ew-log-orbit-out-of-arc"));
                    _popup.PopupEntity(Loc.GetString("dh-ew-orbit-out-of-arc"), ent, args.Actor);
                    break;
                }

                Designate(ent, where, point);
                break;
            case DHEWAbility.Jam:
            {
                if (!OrbitCoversPoint(ent, point))
                {
                    AddLog(ent, Loc.GetString("dh-ew-log-orbit-out-of-arc"));
                    _popup.PopupEntity(Loc.GetString("dh-ew-orbit-out-of-arc"), ent, args.Actor);
                    break;
                }

                var tier = comp.SelectedJamTier <= DHJamTier.None ? DHJamTier.HardJam : comp.SelectedJamTier;
                var jamCost = JamCostOf(comp, tier);
                if (where.Side is not { } faction || !Spend(ent, jamCost))
                    break;

                _ew.AddJam(faction, ground, point, comp.JamRadius, comp.JamTime, tier);
                AddLog(ent, Loc.GetString("dh-ew-log-jam", ("x", (int) point.X), ("y", (int) point.Y),
                    ("seconds", (int) comp.JamTime.TotalSeconds),
                    ("tier", Loc.GetString(JamTierLoc(tier)))));
                break;
            }
            case DHEWAbility.Decoy:
            {
                if (!OrbitCoversPoint(ent, point))
                {
                    AddLog(ent, Loc.GetString("dh-ew-log-orbit-out-of-arc"));
                    _popup.PopupEntity(Loc.GetString("dh-ew-orbit-out-of-arc"), ent, args.Actor);
                    break;
                }

                if (where.Side is not { } faction || !Spend(ent, comp.DecoyCost))
                    break;

                var points = new List<Vector2>();
                for (var i = 0; i < 6; i++)
                {
                    points.Add(point + _random.NextAngle().ToVec() * _random.NextFloat(0f, 6f));
                }

                _ew.AddDecoy(faction, ground, points, comp.DecoyTime);
                AddLog(ent, Loc.GetString("dh-ew-log-decoy", ("x", (int) point.X), ("y", (int) point.Y)));
                break;
            }
        }

        UpdateUi(ent);
    }

    private void OnStopPoint(Entity<DHEWConsoleComponent> ent, ref DHEWStopPointMessage args)
    {
        if (ent.Comp.Point != null)
        {
            ent.Comp.Point = null;
            AddLog(ent, Loc.GetString("dh-ew-log-point-stop"));
        }

        UpdateUi(ent);
    }

    private void OnPassive(Entity<DHEWConsoleComponent> ent, ref DHEWPassiveMessage args)
    {
        if ((ent.Comp.Abilities & DHEWAbility.Passive) != 0)
        {
            ent.Comp.Passive = args.Enabled;
            ent.Comp.NextPassive = _timing.CurTime;
        }

        UpdateUi(ent);
    }

    private void OnJamTier(Entity<DHEWConsoleComponent> ent, ref DHEWJamTierMessage args)
    {
        if ((ent.Comp.Abilities & DHEWAbility.Jam) == 0)
            return;

        ent.Comp.SelectedJamTier = ent.Comp.SelectedJamTier switch
        {
            DHJamTier.RadioOnly => DHJamTier.RadarNoise,
            DHJamTier.RadarNoise => DHJamTier.HardJam,
            _ => DHJamTier.RadioOnly,
        };
        UpdateUi(ent);
    }

    private static float JamCostOf(DHEWConsoleComponent comp, DHJamTier tier)
    {
        return tier switch
        {
            DHJamTier.RadioOnly => comp.JamRadioCost,
            DHJamTier.RadarNoise => comp.JamNoiseCost,
            _ => comp.JamCost,
        };
    }

    public static string JamTierLoc(DHJamTier tier)
    {
        return tier switch
        {
            DHJamTier.RadioOnly => "dh-ew-tier-radio",
            DHJamTier.RadarNoise => "dh-ew-tier-noise",
            _ => "dh-ew-tier-hard",
        };
    }

    private bool Spend(Entity<DHEWConsoleComponent> ent, float cost)
    {
        if (ent.Comp.Power < cost)
            return false;

        ent.Comp.Power -= cost;
        return true;
    }

    private void AddLog(Entity<DHEWConsoleComponent> ent, string text)
    {
        var time = _gameTicker.RoundDuration();
        ent.Comp.Log.Insert(0, $"[{(int) time.TotalMinutes:00}:{time.Seconds:00}] {text}");
        if (ent.Comp.Log.Count > LogSize)
            ent.Comp.Log.RemoveRange(LogSize, ent.Comp.Log.Count - LogSize);
    }

    /// <summary>
    /// Целеуказание: метка ЛЦУ для орбитального удара и штурмовика — только по данным скана (рядом со свежей
    /// отметкой своей стороны или в круге идущего точечного скана).
    /// </summary>
    private void Designate(Entity<DHEWConsoleComponent> ent, Situation where, Vector2 point)
    {
        var comp = ent.Comp;
        if (where.Surface is not { } surface || where.Side is not { } faction)
            return;

        var now = _timing.CurTime;
        var backed = comp.Point is { } scan && Vector2.Distance(scan, point) <= comp.PointRadius;
        foreach (var contact in _contacts)
        {
            if (backed)
                break;

            if (contact.Side == faction && !contact.Stale(now) &&
                Vector2.Distance(contact.Position, point) <= DesignateReach + contact.Radius)
            {
                backed = true;
            }
        }

        if (!backed)
        {
            AddLog(ent, Loc.GetString("dh-ew-log-designate-no-data"));
            return;
        }

        if (!Spend(ent, comp.DesignateCost))
            return;

        // Метка — на верхнем полу над точкой (крыша дома), как туда придёт удар сверху.
        var target = _zLevels.ImpactPoint(new MapCoordinates(point, Transform(surface).MapID), out _);
        var mark = Spawn(LaserMarkProto, target);
        var markComp = EnsureComp<DHLaserMarkComponent>(mark);
        markComp.Code = _guns.NewLaserCode();
        markComp.Faction = faction;
        EnsureComp<TimedDespawnComponent>(mark).Lifetime = (float) comp.MarkTime.TotalSeconds;

        var x = (int) MathF.Round(point.X);
        var y = (int) MathF.Round(point.Y);
        AddLog(ent, Loc.GetString("dh-ew-log-designate", ("code", markComp.Code), ("x", x), ("y", y)));
        _assault.AnnounceToFaction(faction, Loc.GetString("dh-ew-sender"),
            Loc.GetString("dh-laser-announce", ("code", markComp.Code), ("x", x), ("y", y)));
    }

    #endregion

    #region Обновление

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + Interval;
        _contacts.RemoveAll(c => c.Until <= now || TerminatingOrDeleted(c.Map));
        if (_warned.Count > 256)
        {
            foreach (var (uid, next) in new List<KeyValuePair<EntityUid, TimeSpan>>(_warned))
            {
                if (next <= now)
                    _warned.Remove(uid);
            }
        }
        _scannedFields.Clear();

        var seconds = (float) Interval.TotalSeconds;
        var consoles = EntityQueryEnumerator<DHEWConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);
            if (comp.Power < 0f)
                comp.Power = comp.MaxPower;

            var where = Situate(ent);
            if (!where.Working)
            {
                comp.Point = null;
                if (_ui.IsUiOpen(uid, DHEWConsoleUiKey.Key))
                    UpdateUi(ent, where);
                continue;
            }

            var regen = comp.Regen * (where.Damaged ? 0.5f : 1f);
            if (comp.Passive)
                regen -= comp.PassiveDrain;
            if (comp.Point != null)
                regen -= comp.PointDrain;

            comp.Power = Math.Clamp(comp.Power + regen * seconds, 0f, comp.MaxPower);

            if (comp.Point is { } point)
            {
                if (comp.Power <= 0f)
                {
                    comp.Point = null;
                    AddLog(ent, Loc.GetString("dh-ew-log-point-power"));
                }
                else
                {
                    Sweep(where, Mode.Point, point, comp.PointRadius);
                    Detected(where, Mode.Point, point, comp.PointRadius);
                    WarnScanned(where, point, comp.PointRadius);
                    Breach(ent, where, point, seconds);
                }
            }

            if (comp.Passive && now >= comp.NextPassive)
            {
                comp.NextPassive = now + PassiveInterval;
                Intercept(where);
            }

            if (_ui.IsUiOpen(uid, DHEWConsoleUiKey.Key))
                UpdateUi(ent, where);
        }

        // Пробитие спадает у полей, на которых сейчас никто не держит скан.
        var generators = EntityQueryEnumerator<DHCamoFieldGeneratorComponent>();
        while (generators.MoveNext(out var uid, out var gen))
        {
            if (gen.Breach > 0f && !_scannedFields.Contains(uid))
                gen.Breach = MathF.Max(0f, gen.Breach - BreachDecay * seconds);
        }
    }

    /// <summary>Точечный скан держится на поле: накопление пробития.</summary>
    private void Breach(Entity<DHEWConsoleComponent> ent, Situation where, Vector2 point, float seconds)
    {
        var rate = (where.Atmosphere ? 2f : 1f) * (where.Damaged ? 0.5f : 1f);
        foreach (var field in _fields.Fields)
        {
            if (field.Jammer || field.Breached || field.Ground != where.Ground ||
                Vector2.Distance(field.Position, point) > field.Radius + ent.Comp.PointRadius ||
                !TryComp<DHCamoFieldGeneratorComponent>(field.Generator, out var gen) ||
                where.Side is { } fieldFaction && gen.Faction == fieldFaction)
            {
                continue;
            }

            _scannedFields.Add(field.Generator);
            gen.Breach += rate * seconds;
            if (gen.Breach < gen.BreachTime.TotalSeconds)
                continue;

            _fields.SetBreached(field.Generator);
            var x = (int) MathF.Round(field.Position.X);
            var y = (int) MathF.Round(field.Position.Y);
            AddLog(ent, Loc.GetString("dh-ew-log-breached", ("x", x), ("y", y)));
            if (where.Side is { } faction)
            {
                _assault.AnnounceToFaction(faction, Loc.GetString("dh-ew-sender"),
                    Loc.GetString("dh-ew-breached-announce", ("x", x), ("y", y)));
            }
        }
    }

    /// <summary>Пассивный перехват: ЭМ-источники и радиопередачи противника на поле боя.</summary>
    private void Intercept(Situation where)
    {
        if (where.Ground is not { } ground)
            return;

        var side = where.Side;

        var radars = EntityQueryEnumerator<DHRadarComponent, TransformComponent>();
        while (radars.MoveNext(out var uid, out var radar, out var xform))
        {
            if (radar.Faction == side || LevelOn(ground, xform.MapUid) is not { } level || level < 0 ||
                !_guns.RadarWorking(uid, radar))
            {
                continue;
            }

            AddContact(side, xform.MapUid!.Value, Jitter(_transform.GetWorldPosition(xform), 6f), 10f,
                Loc.GetString("dh-ew-emitter-radar"), false, PassiveContactLifetime, uid);
        }

        foreach (var field in _fields.Fields)
        {
            if (field.Ground != ground || field.Level < 0 || !field.Jammer && field.Power == DHCamoFieldPower.Low ||
                TryComp<DHCamoFieldGeneratorComponent>(field.Generator, out var gen) && gen.Faction == side && side != null)
            {
                continue;
            }

            AddContact(side, ground, Jitter(field.Position, 5f), 10f,
                Loc.GetString(field.Jammer ? "dh-ew-emitter-jammer" : "dh-ew-emitter-field"), false,
                PassiveContactLifetime, field.Generator);
        }

        foreach (var (holder, position) in _pocket.ActiveScanners())
        {
            if (!TryComp<DHAssaultFighterComponent>(holder, out var fighter) || fighter.Faction == side ||
                LevelOn(ground, Transform(holder).MapUid) is not { } level || level < 0)
            {
                continue;
            }

            AddContact(side, Transform(holder).MapUid!.Value, Jitter(position, 6f), 10f,
                Loc.GetString("dh-ew-emitter-scanner"), false, PassiveContactLifetime, holder);
        }

        foreach (var launch in _ew.Launches)
        {
            if (launch.Ground != ground || launch.Faction == side && side != null)
                continue;

            AddContact(side, ground, Jitter(launch.Position, 4f), 8f,
                Loc.GetString(launch.AntiOrbital ? "dh-scan-kind-launch-ao" : "dh-scan-kind-launch-aa"), false,
                PassiveContactLifetime, launch.Source);
        }

        foreach (var transmission in _ew.Transmissions)
        {
            if (transmission.Faction == side || transmission.Ground != ground)
                continue;

            AddContact(side, ground, Jitter(transmission.Position, 12f), 20f,
                Loc.GetString("dh-ew-emitter-radio"), false, PassiveContactLifetime, transmission.Source);
        }
    }

    #endregion

    #region Для авиации

    /// <summary>
    /// Контейнер разведки самолёта (решение автора 2026-12-03): снимок круга под самолётом — как секторный скан, отметки
    /// уходят стороне; поля не пробивает.
    /// </summary>
    public void AirRecon(DHAssaultFaction side, EntityUid surface, Vector2 center, float radius)
    {
        if (_ew.Ground(surface) is not { } ground)
            return;

        var where = new Situation(surface, ground, side, false, false, string.Empty);
        Sweep(where, Mode.Sector, center, radius);
    }

    /// <summary>
    /// Ближайший к точке работающий ЭМ-источник противника стороны <paramref name="side"/> (для ПРР): РЛС, генератор
    /// поля или глушилка, пост РЭР противника у РЛС, включённый карманный сканер.
    /// </summary>
    public EntityUid? EmitterNear(DHAssaultFaction side, EntityUid surface, Vector2 point, float radius)
    {
        if (_ew.Ground(surface) is not { } ground)
            return null;

        EntityUid? best = null;
        var bestDistance = radius;

        void Consider(EntityUid uid, Vector2 position)
        {
            var distance = Vector2.Distance(position, point);
            if (distance > bestDistance)
                return;

            bestDistance = distance;
            best = uid;
        }

        var radars = EntityQueryEnumerator<DHRadarComponent, TransformComponent>();
        while (radars.MoveNext(out var uid, out var radar, out var xform))
        {
            if (radar.Faction != side && LevelOn(ground, xform.MapUid) is >= 0 && _guns.RadarWorking(uid, radar))
                Consider(uid, _transform.GetWorldPosition(xform));
        }

        foreach (var field in _fields.Fields)
        {
            if (field.Ground == ground && field.Level >= 0 &&
                !(TryComp<DHCamoFieldGeneratorComponent>(field.Generator, out var gen) && gen.Faction == side))
            {
                Consider(field.Generator, field.Position);
            }
        }

        foreach (var (holder, position) in _pocket.ActiveScanners())
        {
            if (TryComp<DHAssaultFighterComponent>(holder, out var fighter) && fighter.Faction != side &&
                LevelOn(ground, Transform(holder).MapUid) is >= 0)
            {
                Consider(holder, position);
            }
        }

        return best;
    }

    /// <summary>ЭМ-источник ещё излучает (ПРР теряет цель, если его выключили).</summary>
    public bool Emitting(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return false;

        if (TryComp<DHRadarComponent>(uid, out var radar))
            return _guns.RadarWorking(uid, radar);

        if (TryComp<DHCamoFieldGeneratorComponent>(uid, out var gen))
            return gen.Active;

        foreach (var (holder, _) in _pocket.ActiveScanners())
        {
            if (holder == uid)
                return true;
        }

        return false;
    }

    /// <summary>Есть ли у стороны свежая отметка скана рядом с точкой (для планирующей кассетной).</summary>
    public bool HasContactNear(DHAssaultFaction side, Vector2 point, float radius)
    {
        var now = _timing.CurTime;
        foreach (var contact in _contacts)
        {
            if (contact.Side == side && !contact.Stale(now) &&
                Vector2.Distance(contact.Position, point) <= radius + contact.Radius)
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Интерфейс

    private void OnUiOpened(Entity<DHEWConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    private void OnTerrainRequest(Entity<DHEWConsoleComponent> ent, ref DHTacticalMapRequestMessage args)
    {
        if (!TryComp<ActorComponent>(args.Actor, out var actor))
            return;

        if (args.Map is { } level && TryGetEntity(level, out var levelMap))
        {
            _tacmap.SendTerrain(levelMap.Value, actor.PlayerSession);
            return;
        }

        if (Situate(ent).Surface is { } surface)
            _tacmap.SendTerrain(surface, actor.PlayerSession);
    }

    private void UpdateUi(Entity<DHEWConsoleComponent> ent)
    {
        UpdateUi(ent, Situate(ent));
    }

    private void UpdateUi(Entity<DHEWConsoleComponent> ent, Situation where)
    {
        var comp = ent.Comp;
        DHOverwatchState? map = null;
        if (where.Surface is { } surface && where.Side is { } side)
        {
            map = new DHOverwatchState(side, new List<DHOverwatchEntry>(), new Dictionary<NetEntity, NetEntity>(),
                GetNetEntity(surface), _tacmap.TerrainVersion(surface), _tacmap.Markers(side, surface));

            var levels = _tacmap.Levels(surface);
            if (levels.Count > 1)
            {
                foreach (var (levelMap, level) in levels)
                {
                    map.Levels.Add(new DHTacticalLevel
                    {
                        Level = level,
                        Map = GetNetEntity(levelMap),
                        Version = _tacmap.TerrainVersion(levelMap),
                    });
                }
            }
        }

        string? breach = null;
        if (comp.Point is { } point && where.Ground is { } ground)
        {
            foreach (var field in _fields.Fields)
            {
                if (field.Jammer || field.Ground != ground ||
                    Vector2.Distance(field.Position, point) > field.Radius + comp.PointRadius ||
                    !TryComp<DHCamoFieldGeneratorComponent>(field.Generator, out var gen) ||
                    where.Side is { } fieldFaction && gen.Faction == fieldFaction)
                {
                    continue;
                }

                breach = field.Breached
                    ? Loc.GetString("dh-ew-breach-done")
                    : Loc.GetString("dh-ew-breach-progress",
                        ("percent", (int) (100f * gen.Breach / (float) gen.BreachTime.TotalSeconds)));
                break;
            }
        }

        var state = new DHEWConsoleState
        {
            Map = map,
            Abilities = comp.Abilities,
            Power = comp.Power,
            MaxPower = comp.MaxPower,
            Regen = comp.Regen * (where.Damaged ? 0.5f : 1f),
            Status = where.Status,
            Working = where.Working,
            Point = comp.Point,
            Breach = breach,
            Passive = comp.Passive,
            SectorRadius = comp.SectorRadius,
            PointRadius = comp.PointRadius,
            JamRadius = comp.JamRadius,
            WideCost = comp.WideCost,
            SectorCost = comp.SectorCost,
            PointStartCost = comp.PointStartCost,
            PointDrain = comp.PointDrain,
            DesignateCost = comp.DesignateCost,
            JamCost = JamCostOf(comp, comp.SelectedJamTier <= DHJamTier.None ? DHJamTier.HardJam : comp.SelectedJamTier),
            JamRadioCost = comp.JamRadioCost,
            JamNoiseCost = comp.JamNoiseCost,
            DecoyCost = comp.DecoyCost,
            SelectedJamTier = comp.SelectedJamTier <= DHJamTier.None ? DHJamTier.HardJam : comp.SelectedJamTier,
            Log = new List<string>(comp.Log),
        };

        _ui.SetUiState(ent.Owner, DHEWConsoleUiKey.Key, state);
    }

    #endregion
}
