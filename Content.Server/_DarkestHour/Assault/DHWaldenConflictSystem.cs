using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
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
/// </summary>
public sealed class DHWaldenConflictSystem : EntitySystem
{
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IVoteManager _votes = default!;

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

        if (comp.Conflict != null)
            return;

        var id = PendingConflict ?? DefaultConflict;
        comp.Conflict = id;
        Dirty(rule, comp);
        RaiseLocalEvent(new DHWaldenConflictSelectedEvent(id));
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
            _adminLogger.Add(LogType.Vote, LogImpact.Low, "Walden conflict vote cancelled");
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

    private string ConflictDisplayName(string conflictId)
    {
        return _proto.TryIndex<DHWaldenConflictPrototype>(conflictId, out var proto)
            ? Loc.GetString(proto.Name)
            : conflictId;
    }
}
