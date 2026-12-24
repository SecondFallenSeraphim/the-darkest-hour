using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Station.Systems;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Server._DarkestHour.Shuttles.Rift;
using Content.Server._DarkestHour.Walden;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._DarkestHour.Assault;

/// <summary>
/// Walden sector conflict selection: lobby vote (VAL-18-E / VAL-7-B / VAL-24-2f) and lore Atk/Def lookup.
/// Also wires campaign / cruise / planet-base star-system defaults away from legacy REP-27.
/// </summary>
public sealed partial class DHWaldenConflictSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private DHCarrierOrbitSystem _orbit = default!;
    [Dependency] private DHLandingSystem _landing = default!;
    [Dependency] private DHWaldenSectorMapSystem _plot = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ServerStationSystem _station = default!;
    [Dependency] private IVoteManager _votes = default!;

    /// <summary>Default conflict when no vote has run (VAL-7: Imp atk / Rep def — matches current Military Base).</summary>
    public static readonly ProtoId<DHWaldenConflictPrototype> DefaultConflict = "DHWaldenVAL7";

    /// <summary>Conflict chosen in PreRoundLobby; applied when the Assault rule starts.</summary>
    public ProtoId<DHWaldenConflictPrototype>? PendingConflict { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PreRoundLobby)
            PendingConflict = null;
    }

    public bool TryGetSelected(EntityUid rule, out DHWaldenConflictPrototype conflict,
        DHWaldenConflictRuleComponent? comp = null)
    {
        conflict = default!;
        if (!Resolve(rule, ref comp, false))
            return false;

        var id = comp.Conflict ?? PendingConflict ?? DefaultConflict;
        return _proto.TryIndex(id, out conflict!);
    }

    /// <summary>Apply lobby vote result (or default) onto the Assault rule when the round starts.</summary>
    public void ApplyPendingOrDefault(EntityUid rule, DHWaldenConflictRuleComponent? comp = null)
    {
        if (!Resolve(rule, ref comp, false))
            return;

        if (comp.Conflict == null)
        {
            var id = PendingConflict ?? DefaultConflict;
            comp.Conflict = id;
            Dirty(rule, comp);
            RaiseLocalEvent(new DHWaldenConflictSelectedEvent(id));
        }

        if (!_proto.TryIndex(comp.Conflict.Value, out DHWaldenConflictPrototype? conflict))
            return;

        WireAssaultSystems(rule, conflict);
    }

    /// <summary>Legacy alias for <see cref="ApplyPendingOrDefault"/>.</summary>
    public void EnsureDefault(EntityUid rule, DHWaldenConflictRuleComponent? comp = null)
        => ApplyPendingOrDefault(rule, comp);

    /// <summary>Whether <paramref name="faction"/> is defending in the selected conflict.</summary>
    public bool IsDefending(EntityUid rule, DHAssaultFaction faction, DHWaldenConflictRuleComponent? comp = null)
    {
        return TryGetSelected(rule, out var conflict, comp) && conflict.Defender == faction;
    }

    /// <summary>
    /// Starts the PreRoundLobby Walden conflict vote (CMU-style framed cards on the client).
    /// Returns false if voting is disabled, already decided, or there is nothing to vote on.
    /// </summary>
    public bool TryStartLobbyVote()
    {
        if (!_cfg.GetCVar(DHCVars.WaldenConflictVote))
            return false;

        if (PendingConflict != null)
            return false;

        var conflicts = _proto.EnumeratePrototypes<DHWaldenConflictPrototype>()
            .OrderBy(c => c.ID, StringComparer.Ordinal)
            .ToList();

        if (conflicts.Count == 0)
            return false;

        if (conflicts.Count == 1)
        {
            SelectConflict(conflicts[0].ID);
            return false;
        }

        var duration = TimeSpan.FromSeconds(_cfg.GetCVar(DHCVars.WaldenConflictVoteTimer));
        var options = new VoteOptions
        {
            Title = Loc.GetString("dh-walden-conflict-vote-title"),
            Duration = duration,
            DisplayVotes = true,
        };
        options.SetInitiatorOrServer(null);

        foreach (var conflict in conflicts)
        {
            var title = Loc.GetString(conflict.Name);
            var text = conflict.Description is { } desc
                ? $"{title}\n{Loc.GetString(desc)}"
                : title;
            options.Options.Add((text, conflict.ID));
        }

        var vote = _votes.CreateVote(options);
        RaiseLocalEvent(new DHWaldenConflictVoteStartedEvent(conflicts.Select(c => c.ID).ToList()));

        vote.OnFinished += (_, args) =>
        {
            string picked;
            if (args.Winner == null)
            {
                picked = (string) _random.Pick(args.Winners);
                _chat.DispatchServerAnnouncement(
                    Loc.GetString("dh-walden-conflict-vote-tie", ("picked", ConflictDisplayName(picked))));
            }
            else
            {
                picked = (string) args.Winner;
                _chat.DispatchServerAnnouncement(
                    Loc.GetString("dh-walden-conflict-vote-win", ("winner", ConflictDisplayName(picked))));
            }

            SelectConflict(picked);
            _adminLogger.Add(LogType.Vote, LogImpact.Medium, $"Walden conflict vote finished: {picked}");
        };

        vote.OnCancelled += _ =>
        {
            // Leave Pending null so ApplyPendingOrDefault falls back to DefaultConflict.
            _adminLogger.Add(LogType.Vote, LogImpact.Low, $"Walden conflict vote cancelled");
        };

        return true;
    }

    public void SelectConflict(ProtoId<DHWaldenConflictPrototype> conflictId)
    {
        if (!_proto.HasIndex(conflictId))
            conflictId = DefaultConflict;

        PendingConflict = conflictId;
        RaiseLocalEvent(new DHWaldenConflictSelectedEvent(conflictId));
    }

    /// <summary>
    /// Push conflict System/Body/StartSystem onto the Assault rule, campaign orbit state,
    /// planet-base surface registration, and Walden sector-plot active conflict.
    /// </summary>
    private void WireAssaultSystems(EntityUid rule, DHWaldenConflictPrototype conflict)
    {
        if (TryComp<DHAssaultRuleComponent>(rule, out var assault))
        {
            assault.TargetSystem = conflict.System;
            assault.TargetBody = conflict.Body;
            assault.StartSystem = conflict.StartSystem;
            if (conflict.CarrierPath is { } carrierPath)
                assault.CarrierPath = carrierPath;
            if (conflict.CarrierStation is { } carrierStation)
                assault.CarrierStation = carrierStation;
            if (conflict.CarrierName is { } carrierName)
                assault.CarrierName = carrierName;
            if (conflict.DropshipPath is { } dropshipPath)
                assault.DropshipPath = dropshipPath;
            if (conflict.DropshipNames is { } dropshipNames)
                assault.DropshipNames = dropshipNames;
        }

        _orbit.EnsureCampaign(rule, conflict.System.Id, conflict.Body);

        var bases = EntityQueryEnumerator<DHPlanetBaseComponent>();
        while (bases.MoveNext(out var baseUid, out var planetBase))
        {
            planetBase.System = conflict.System;
            planetBase.Body = conflict.Body;

            if (_station.GetLargestGrid(baseUid) is { } grid &&
                Transform(grid).MapUid is { } map)
            {
                _landing.RegisterSurface(conflict.System.Id, conflict.Body, map);
            }
        }

        _plot.ActiveConflictId = conflict.PlotId;
    }

    private string ConflictDisplayName(string conflictId)
    {
        return _proto.TryIndex<DHWaldenConflictPrototype>(conflictId, out var proto)
            ? Loc.GetString(proto.Name)
            : conflictId;
    }
}
