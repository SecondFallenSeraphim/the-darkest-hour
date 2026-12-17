using System.Linq;
using System.Numerics;
using Content.Server.Popups;
using Content.Server._DarkestHour.Supply;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Walden;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Walden;

/// <summary>
/// Настольная карта сектора Вальден: публикация линий/подписей, туман войны и маркеры разведки.
/// Намеренно без Overwatch — только секторный холст, межсистемные связи и intel FOW.
/// </summary>
public sealed class DHWaldenSectorMapSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly DHCommandPointsSystem _commandPoints = default!;

    private readonly Dictionary<DHAssaultFaction, List<DHWaldenMapLine>> _lines = new();
    private readonly Dictionary<DHAssaultFaction, Dictionary<Vector2i, string>> _labels = new();
    private readonly Dictionary<DHAssaultFaction, HashSet<string>> _revealed = new();
    private readonly Dictionary<DHAssaultFaction, List<MarkerEntry>> _markers = new();
    private readonly Dictionary<DHAssaultFaction, HashSet<string>> _rewardedReveals = new();

    private int _nextMarkerId = 1;

    /// <summary>Активный конфликт раунда (stub; голосование — отдельно).</summary>
    public string? ActiveConflictId { get; set; } = "VAL-7";

    private sealed class MarkerEntry
    {
        public int Id;
        public string? SystemId;
        public Vector2 Position;
        public DHWaldenIntelMarkerKind Kind;
        public string Label = string.Empty;
        public TimeSpan Placed;
    }

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<DHWaldenSectorMapComponent>(DHWaldenSectorMapUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<DHWaldenSectorMapPublishMessage>(OnPublish);
            subs.Event<DHWaldenSectorMapClearMessage>(OnClear);
            subs.Event<DHWaldenSectorMapRevealMessage>(OnReveal);
            subs.Event<DHWaldenSectorMapPlaceMarkerMessage>(OnPlaceMarker);
            subs.Event<DHWaldenSectorMapClearMarkersMessage>(OnClearMarkers);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var dirty = false;

        foreach (var (faction, list) in _markers)
        {
            foreach (var marker in list)
            {
                if (marker.Kind != DHWaldenIntelMarkerKind.Contact)
                    continue;

                // Stale flag is computed at UI pack time; refresh UIs when contacts age past threshold.
                var console = FirstConsole(faction);
                if (console == null)
                    continue;

                var age = now - marker.Placed;
                if (age >= console.Value.Comp.ContactStaleAfter &&
                    age - TimeSpan.FromSeconds(frameTime) < console.Value.Comp.ContactStaleAfter)
                {
                    dirty = true;
                }
            }
        }

        if (!dirty)
            return;

        foreach (var faction in _markers.Keys.ToList())
            RefreshFaction(faction);
    }

    private void OnOpened(Entity<DHWaldenSectorMapComponent> ent, ref BoundUIOpenedEvent args)
    {
        EnsureActiveConflictRevealed(ent.Comp.Faction);
        UpdateUi(ent);
    }

    private void OnPublish(Entity<DHWaldenSectorMapComponent> ent, ref DHWaldenSectorMapPublishMessage args)
    {
        if (!ent.Comp.CanDraw)
            return;

        var time = _timing.CurTime;
        if (time < ent.Comp.NextPublish)
        {
            var wait = (int) Math.Ceiling((ent.Comp.NextPublish - time).TotalSeconds);
            _popup.PopupEntity(Loc.GetString("dh-walden-map-publish-cooldown", ("seconds", wait)), args.Actor, args.Actor, PopupType.SmallCaution);
            return;
        }

        var lines = args.Lines;
        if (lines.Count > ent.Comp.MaxLines)
            lines = lines.Take(ent.Comp.MaxLines).ToList();

        var labels = new Dictionary<Vector2i, string>();
        foreach (var (pos, text) in args.Labels)
        {
            if (labels.Count >= ent.Comp.MaxLabels)
                break;

            var cleaned = text.Trim();
            if (cleaned.Length == 0)
                continue;

            if (cleaned.Length > ent.Comp.MaxLabelLength)
                cleaned = cleaned[..ent.Comp.MaxLabelLength];

            labels[ClampCanvas(pos)] = cleaned;
        }

        var faction = ent.Comp.Faction;
        _lines[faction] = new List<DHWaldenMapLine>(lines);
        _labels[faction] = labels;

        var next = time + ent.Comp.PublishCooldown;
        var query = EntityQueryEnumerator<DHWaldenSectorMapComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Faction != faction)
                continue;

            console.NextPublish = next;
            UpdateUi((uid, console));
        }

        _popup.PopupEntity(Loc.GetString("dh-walden-map-published"), args.Actor, args.Actor, PopupType.Medium);
    }

    private void OnClear(Entity<DHWaldenSectorMapComponent> ent, ref DHWaldenSectorMapClearMessage args)
    {
        if (!ent.Comp.CanDraw)
            return;

        var faction = ent.Comp.Faction;
        _lines[faction] = new List<DHWaldenMapLine>();
        _labels[faction] = new Dictionary<Vector2i, string>();
        RefreshFaction(faction);
    }

    private void OnReveal(Entity<DHWaldenSectorMapComponent> ent, ref DHWaldenSectorMapRevealMessage args)
    {
        if (!TryAuthorizeIntel(ent, args.Actor))
            return;

        if (!_prototypes.TryIndex(ent.Comp.Sector, out DHWaldenSectorPrototype? sector))
            return;

        var system = sector.Systems.FirstOrDefault(s => s.Id == args.SystemId);
        if (system == null)
            return;

        var faction = ent.Comp.Faction;
        var revealed = RevealedSet(faction);
        if (!revealed.Add(system.Id))
        {
            _popup.PopupEntity(Loc.GetString("dh-walden-map-already-revealed"), args.Actor, args.Actor, PopupType.Small);
            UpdateUi(ent);
            return;
        }

        var rewarded = RewardedSet(faction);
        if (rewarded.Add(system.Id) && ent.Comp.RevealPoints > 0)
        {
            _commandPoints.Add(faction, ent.Comp.RevealPoints);
            _popup.PopupEntity(Loc.GetString("dh-walden-map-reveal-reward",
                    ("system", Loc.GetString(system.Name)),
                    ("points", (int) ent.Comp.RevealPoints)),
                args.Actor, args.Actor, PopupType.Medium);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("dh-walden-map-revealed",
                    ("system", Loc.GetString(system.Name))),
                args.Actor, args.Actor, PopupType.Medium);
        }

        RefreshFaction(faction);
    }

    private void OnPlaceMarker(Entity<DHWaldenSectorMapComponent> ent, ref DHWaldenSectorMapPlaceMarkerMessage args)
    {
        if (!TryAuthorizeIntel(ent, args.Actor))
            return;

        if (!_prototypes.TryIndex(ent.Comp.Sector, out DHWaldenSectorPrototype? sector))
            return;

        var faction = ent.Comp.Faction;
        var list = MarkerList(faction);
        if (list.Count >= ent.Comp.MaxMarkers)
        {
            _popup.PopupEntity(Loc.GetString("dh-walden-map-markers-full"), args.Actor, args.Actor, PopupType.SmallCaution);
            return;
        }

        string? systemId = args.SystemId;
        var position = ClampNorm(args.Position);

        if (systemId != null)
        {
            var system = sector.Systems.FirstOrDefault(s => s.Id == systemId);
            if (system == null)
                return;

            position = system.Position;
            // Pinning a marker on a system also reveals it (intel contact).
            if (RevealedSet(faction).Add(system.Id))
            {
                var rewarded = RewardedSet(faction);
                if (rewarded.Add(system.Id) && ent.Comp.RevealPoints > 0)
                    _commandPoints.Add(faction, ent.Comp.RevealPoints);
            }
        }

        var label = args.Label.Trim();
        if (label.Length > ent.Comp.MaxMarkerLabelLength)
            label = label[..ent.Comp.MaxMarkerLabelLength];

        list.Add(new MarkerEntry
        {
            Id = _nextMarkerId++,
            SystemId = systemId,
            Position = position,
            Kind = args.Kind,
            Label = label,
            Placed = _timing.CurTime,
        });

        _popup.PopupEntity(Loc.GetString("dh-walden-map-marker-placed"), args.Actor, args.Actor, PopupType.Small);
        RefreshFaction(faction);
    }

    private void OnClearMarkers(Entity<DHWaldenSectorMapComponent> ent, ref DHWaldenSectorMapClearMarkersMessage args)
    {
        if (!TryAuthorizeIntel(ent, args.Actor))
            return;

        _markers[ent.Comp.Faction] = new List<MarkerEntry>();
        _popup.PopupEntity(Loc.GetString("dh-walden-map-markers-cleared"), args.Actor, args.Actor, PopupType.Small);
        RefreshFaction(ent.Comp.Faction);
    }

    private bool TryAuthorizeIntel(Entity<DHWaldenSectorMapComponent> ent, EntityUid actor)
    {
        if (!ent.Comp.CanIntel)
        {
            _popup.PopupEntity(Loc.GetString("dh-walden-map-intel-denied"), actor, actor, PopupType.SmallCaution);
            return false;
        }

        if (!ent.Comp.RestrictIntelToJobs || ent.Comp.IntelJobs.Count == 0)
            return true;

        if (_mind.TryGetMind(actor, out var mindId, out _) &&
            _jobs.MindTryGetJobId(mindId, out var jobId) &&
            jobId is { } id &&
            ent.Comp.IntelJobs.Contains(id))
        {
            return true;
        }

        _popup.PopupEntity(Loc.GetString("dh-walden-map-intel-officer-only"), actor, actor, PopupType.SmallCaution);
        return false;
    }

    private void EnsureActiveConflictRevealed(DHAssaultFaction faction)
    {
        if (ActiveConflictId is not { } active)
            return;

        RevealedSet(faction).Add(active);
    }

    private void RefreshFaction(DHAssaultFaction faction)
    {
        var query = EntityQueryEnumerator<DHWaldenSectorMapComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Faction != faction)
                continue;

            UpdateUi((uid, console));
        }
    }

    private void UpdateUi(Entity<DHWaldenSectorMapComponent> ent)
    {
        if (!_prototypes.TryIndex(ent.Comp.Sector, out DHWaldenSectorPrototype? sector))
            return;

        EnsureActiveConflictRevealed(ent.Comp.Faction);

        var faction = ent.Comp.Faction;
        if (!_lines.TryGetValue(faction, out var lines))
            lines = new List<DHWaldenMapLine>();
        if (!_labels.TryGetValue(faction, out var labels))
            labels = new Dictionary<Vector2i, string>();

        string? conflictLabel = null;
        if (ActiveConflictId is { } active)
        {
            var system = sector.Systems.FirstOrDefault(s => s.Id == active);
            if (system != null)
            {
                conflictLabel = Loc.GetString("dh-walden-map-conflict-active",
                    ("system", Loc.GetString(system.Name)),
                    ("attacker", system.Attacker is { } atk ? Loc.GetString(atk) : "?"),
                    ("defender", system.Defender is { } def ? Loc.GetString(def) : "?"));
            }
        }

        // CanIntel in BUI state is console capability only; job gate is enforced on messages
        // (shared UI state cannot be per-actor when multiple people share a console).
        var revealed = new HashSet<string>(RevealedSet(faction));
        var markers = PackMarkers(faction, ent.Comp.ContactStaleAfter);

        var state = new DHWaldenSectorMapState(
            sector.ID,
            Loc.GetString(sector.Name),
            sector.Systems.ToList(),
            sector.Links.ToList(),
            new List<DHWaldenMapLine>(lines),
            new Dictionary<Vector2i, string>(labels),
            ActiveConflictId,
            conflictLabel,
            ent.Comp.CanDraw,
            ent.Comp.CanIntel,
            ent.Comp.NextPublish,
            faction,
            revealed,
            markers);

        _ui.SetUiState(ent.Owner, DHWaldenSectorMapUiKey.Key, state);
    }

    private List<DHWaldenIntelMarker> PackMarkers(DHAssaultFaction faction, TimeSpan staleAfter)
    {
        var now = _timing.CurTime;
        var packed = new List<DHWaldenIntelMarker>();
        foreach (var entry in MarkerList(faction))
        {
            packed.Add(new DHWaldenIntelMarker
            {
                Id = entry.Id,
                SystemId = entry.SystemId,
                Position = entry.Position,
                Kind = entry.Kind,
                Label = entry.Label,
                Stale = entry.Kind == DHWaldenIntelMarkerKind.Contact && now - entry.Placed >= staleAfter,
            });
        }

        return packed;
    }

    private HashSet<string> RevealedSet(DHAssaultFaction faction)
    {
        if (!_revealed.TryGetValue(faction, out var set))
        {
            set = new HashSet<string>();
            _revealed[faction] = set;
        }

        return set;
    }

    private HashSet<string> RewardedSet(DHAssaultFaction faction)
    {
        if (!_rewardedReveals.TryGetValue(faction, out var set))
        {
            set = new HashSet<string>();
            _rewardedReveals[faction] = set;
        }

        return set;
    }

    private List<MarkerEntry> MarkerList(DHAssaultFaction faction)
    {
        if (!_markers.TryGetValue(faction, out var list))
        {
            list = new List<MarkerEntry>();
            _markers[faction] = list;
        }

        return list;
    }

    private Entity<DHWaldenSectorMapComponent>? FirstConsole(DHAssaultFaction faction)
    {
        var query = EntityQueryEnumerator<DHWaldenSectorMapComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Faction == faction)
                return (uid, console);
        }

        return null;
    }

    private static Vector2i ClampCanvas(Vector2i pos)
    {
        return new Vector2i(
            Math.Clamp(pos.X, 0, 1000),
            Math.Clamp(pos.Y, 0, 1000));
    }

    private static Vector2 ClampNorm(Vector2 pos)
    {
        return new Vector2(
            Math.Clamp(pos.X, 0f, 1f),
            Math.Clamp(pos.Y, 0f, 1f));
    }
}
