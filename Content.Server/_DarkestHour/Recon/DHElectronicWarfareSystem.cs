using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Levels;
using Content.Shared._DarkestHour.Recon;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Recon;

/// <summary>
/// Радиоэлектронная обстановка поля боя (решения автора 2026-12-03 / MVP углубления 2026-12-10): зоны РЭБ с уровнями
/// RadioOnly → RadarNoise → HardJam (глушат рации; HardJam ещё слепит РЛС; RadarNoise портит блитпы), ложные цели,
/// засечённые сканы и перехваченные радиопередачи. Ставят их посты РЭР (DHScanSystem).
/// Координаты — мировые, карта — земля стопки Z-уровней (уровни одной поверхности считаются одним полем боя).
/// </summary>
public sealed partial class DHElectronicWarfareSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHZLevelSystem _zLevels = default!;

    /// <summary>Сколько помнится радиопередача для перехвата.</summary>
    private static readonly TimeSpan TransmissionMemory = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan JamPopupCooldown = TimeSpan.FromSeconds(5);

    public sealed class Zone
    {
        /// <summary>Кто глушит.</summary>
        public DHAssaultFaction By;

        public EntityUid Ground;
        public Vector2 Center;
        public float Radius;
        public TimeSpan Until;

        /// <summary>Уровень помех (мягкая деградация вместо бинарного jam).</summary>
        public DHJamTier Tier = DHJamTier.HardJam;
    }

    public sealed class Decoy
    {
        /// <summary>Кто поставил обманку (видит её противник).</summary>
        public DHAssaultFaction By;

        public EntityUid Ground;
        public List<Vector2> Points = new();
        public TimeSpan Until;
    }

    /// <summary>Скан противника, засечённый стороной <see cref="DetectedBy"/>.</summary>
    public sealed class ScanSector
    {
        public DHAssaultFaction DetectedBy;
        public EntityUid Ground;
        public Vector2 Center;
        public float Radius;
        public string Label = string.Empty;
        public TimeSpan Until;
    }

    /// <summary>Пуск ПВО или ПКО (для скана атмосферы, решение автора 2026-12-03).</summary>
    public sealed class Launch
    {
        public DHAssaultFaction? Faction;
        public EntityUid Source;
        public EntityUid Ground;
        public Vector2 Position;
        public bool AntiOrbital;
        public TimeSpan Time;
    }

    public sealed class Transmission
    {
        public DHAssaultFaction Faction;
        public EntityUid Source;
        public EntityUid Ground;
        public Vector2 Position;
        public TimeSpan Time;
    }

    private readonly List<Zone> _zones = new();
    private readonly List<Decoy> _decoys = new();
    private readonly List<ScanSector> _sectors = new();
    private readonly List<Transmission> _transmissions = new();
    private readonly List<Launch> _launches = new();
    private readonly Dictionary<EntityUid, TimeSpan> _jamPopups = new();

    public IReadOnlyList<Zone> Zones => _zones;
    public IReadOnlyList<Decoy> Decoys => _decoys;
    public IReadOnlyList<ScanSector> Sectors => _sectors;
    public IReadOnlyList<Transmission> Transmissions => _transmissions;
    public IReadOnlyList<Launch> Launches => _launches;

    /// <summary>Сколько помнится пуск ПВО/ПКО для скана атмосферы.</summary>
    public static readonly TimeSpan LaunchMemory = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RadioSendAttemptEvent>(OnRadioSend);
    }

    /// <summary>Земля стопки Z-уровней карты (без стопки — сама карта).</summary>
    public EntityUid? Ground(EntityUid? map)
    {
        if (map is not { } m)
            return null;

        if (_zLevels.TryGetLevel(m, out var level))
            return _zLevels.LevelMap(level.Stack, 0) ?? m;

        return m;
    }

    #region РЭБ

    public void AddJam(DHAssaultFaction by, EntityUid ground, Vector2 center, float radius, TimeSpan duration,
        DHJamTier tier = DHJamTier.HardJam)
    {
        if (tier <= DHJamTier.None)
            tier = DHJamTier.HardJam;

        _zones.Add(new Zone
        {
            By = by,
            Ground = ground,
            Center = center,
            Radius = radius,
            Until = _timing.CurTime + duration,
            Tier = tier,
        });
    }

    /// <summary>
    /// Сущность стороны <paramref name="victim"/> в зоне РЭБ противника любого уровня (RadioOnly+).
    /// Для раций и «есть ли помехи здесь»; для слепого РЛС/ПВО используйте <see cref="HardJammed"/>.
    /// </summary>
    public bool Jammed(EntityUid uid, DHAssaultFaction? victim)
    {
        return JamTierAt(uid, victim) >= DHJamTier.RadioOnly;
    }

    /// <summary>HardJam: слепит РЛС и бьёт по проводному ПТУР (прежнее поведение бинарного jam).</summary>
    public bool HardJammed(EntityUid uid, DHAssaultFaction? victim)
    {
        return JamTierAt(uid, victim) >= DHJamTier.HardJam;
    }

    /// <summary>Наивысший уровень помех противника в точке сущности (или <see cref="DHJamTier.None"/>).</summary>
    public DHJamTier JamTierAt(EntityUid uid, DHAssaultFaction? victim)
    {
        if (_zones.Count == 0 || !Exists(uid))
            return DHJamTier.None;

        var xform = Transform(uid);
        if (Ground(xform.MapUid) is not { } ground)
            return DHJamTier.None;

        return JamTierAt(ground, _transform.GetWorldPosition(xform), victim);
    }

    /// <summary>Наивысший уровень помех противника в мировой точке на земле стопки.</summary>
    public DHJamTier JamTierAt(EntityUid ground, Vector2 position, DHAssaultFaction? victim)
    {
        var best = DHJamTier.None;
        var now = _timing.CurTime;
        foreach (var zone in _zones)
        {
            if (zone.Until <= now || zone.Ground != ground || zone.By == victim ||
                Vector2.Distance(zone.Center, position) > zone.Radius)
            {
                continue;
            }

            if (zone.Tier > best)
                best = zone.Tier;
        }

        return best;
    }

    /// <summary>Сторона говорящего: сам источник радио или тот, на ком он надет.</summary>
    public DHAssaultFaction? SpeakerFaction(EntityUid radio)
    {
        if (TryComp<DHAssaultFighterComponent>(radio, out var fighter))
            return fighter.Faction;

        var parent = Transform(radio).ParentUid;
        if (parent.IsValid() && TryComp<DHAssaultFighterComponent>(parent, out var holder))
            return holder.Faction;

        return null;
    }

    private void OnRadioSend(ref RadioSendAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var source = args.RadioSource;
        if (SpeakerFaction(source) is not { } faction)
            return;

        var now = _timing.CurTime;
        if (Jammed(source, faction))
        {
            args.Cancelled = true;
            var speaker = Transform(source).ParentUid;
            if (!speaker.IsValid())
                speaker = source;

            if (!_jamPopups.TryGetValue(speaker, out var next) || next <= now)
            {
                _jamPopups[speaker] = now + JamPopupCooldown;
                _popup.PopupEntity(Loc.GetString("dh-ew-radio-jammed"), speaker, speaker, PopupType.SmallCaution);
            }

            return;
        }

        // Для перехвата: одна запись на источник, последняя передача.
        var xform = Transform(source);
        if (Ground(xform.MapUid) is not { } ground)
            return;

        _transmissions.RemoveAll(t => t.Source == source);
        _transmissions.Add(new Transmission
        {
            Faction = faction,
            Source = source,
            Ground = ground,
            Position = _transform.GetWorldPosition(xform),
            Time = now,
        });
    }

    #endregion

    #region Пуски

    /// <summary>Пуск ПВО (зенитка, ПЗРК) или ПКО с поверхности: его видит скан атмосферы противника.</summary>
    public void RecordLaunch(EntityUid source, DHAssaultFaction? faction, bool antiOrbital)
    {
        var xform = Transform(source);
        if (Ground(xform.MapUid) is not { } ground)
            return;

        _launches.RemoveAll(l => l.Source == source);
        _launches.Add(new Launch
        {
            Faction = faction,
            Source = source,
            Ground = ground,
            Position = _transform.GetWorldPosition(xform),
            AntiOrbital = antiOrbital,
            Time = _timing.CurTime,
        });
    }

    #endregion

    #region Ложные цели и засечки

    public void AddDecoy(DHAssaultFaction by, EntityUid ground, List<Vector2> points, TimeSpan duration)
    {
        _decoys.Add(new Decoy
        {
            By = by,
            Ground = ground,
            Points = points,
            Until = _timing.CurTime + duration,
        });
    }

    public void AddSector(DHAssaultFaction detectedBy, EntityUid ground, Vector2 center, float radius, string label,
        TimeSpan duration)
    {
        var until = _timing.CurTime + duration;

        // Тот же скан (точечный держится) — обновляем, а не плодим круги.
        foreach (var sector in _sectors)
        {
            if (sector.DetectedBy != detectedBy || sector.Ground != ground ||
                Vector2.Distance(sector.Center, center) > radius * 0.5f)
            {
                continue;
            }

            sector.Until = until;
            return;
        }

        _sectors.Add(new ScanSector
        {
            DetectedBy = detectedBy,
            Ground = ground,
            Center = center,
            Radius = radius,
            Label = label,
            Until = until,
        });
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        _zones.RemoveAll(z => z.Until <= now);
        _decoys.RemoveAll(d => d.Until <= now);
        _sectors.RemoveAll(s => s.Until <= now);
        _transmissions.RemoveAll(t => now - t.Time > TransmissionMemory);
        _launches.RemoveAll(l => now - l.Time > LaunchMemory);

        if (_jamPopups.Count > 64)
        {
            foreach (var (speaker, next) in new List<KeyValuePair<EntityUid, TimeSpan>>(_jamPopups))
            {
                if (next <= now)
                    _jamPopups.Remove(speaker);
            }
        }
    }
}
