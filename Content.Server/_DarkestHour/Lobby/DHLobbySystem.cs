using System.Linq;
using Content.Server._DarkestHour.Assault;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared._DarkestHour.CCVar;
using Content.Shared._DarkestHour.Lobby;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Voting;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Lobby;

/// <summary>
/// Лобби «Осады»:
/// <list type="bullet">
/// <item>сообщает клиентам режим и карту — для меню входа (<see cref="DHLobbyInfoEvent"/>);</item>
/// <item>при открытии лобби сам запускает голосования: Preset → Map → Walden conflict
/// (<c>dh.lobby_auto_vote</c> / <c>dh.walden_conflict_vote</c>).</item>
/// </list>
/// </summary>
public sealed partial class DHLobbySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameMapManager _maps = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IVoteManager _votes = default!;

    private static readonly TimeSpan InfoInterval = TimeSpan.FromSeconds(5);

    private TimeSpan? _autoVoteAt;
    private TimeSpan _nextInfo;
    private (string Mode, string Map)? _lastInfo;

    /// <summary>
    /// Deferred follow-up votes so we do not mutate <see cref="IVoteManager"/> while finishing one.
    /// </summary>
    private bool _pendingMapVote;
    private bool _pendingConflictVote;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        _autoVoteAt = ev.New == GameRunLevel.PreRoundLobby
            ? _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(DHCVars.LobbyAutoVoteDelay))
            : null;
        _pendingMapVote = false;
        _pendingConflictVote = false;
        _lastInfo = null;
    }

    private void OnPlayerJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        var (mode, map) = CurrentInfo();
        RaiseNetworkEvent(new DHLobbyInfoEvent(mode, map), ev.PlayerSession);
    }

    private (string Mode, string Map) CurrentInfo()
    {
        var preset = _ticker.CurrentPreset ?? _ticker.Preset;
        var map = _maps.GetSelectedMap()?.MapName ?? string.Empty;
        return (preset?.ModeTitle ?? string.Empty, map);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now >= _nextInfo)
        {
            _nextInfo = now + InfoInterval;
            var info = CurrentInfo();
            if (_lastInfo != info)
            {
                _lastInfo = info;
                RaiseNetworkEvent(new DHLobbyInfoEvent(info.Mode, info.Map));
            }
        }

        if (_pendingMapVote)
        {
            _pendingMapVote = false;
            if (CanAutoVote())
                TryStartMapVote();
        }

        if (_pendingConflictVote)
        {
            _pendingConflictVote = false;
            if (CanAutoVote())
                TryStartWaldenConflictVote();
        }

        if (_autoVoteAt is not { } at || now < at)
            return;

        _autoVoteAt = null;
        if (!CanAutoVote())
            return;

        TryStartPresetThenMapVotes();
    }

    private bool CanAutoVote()
    {
        return _ticker.RunLevel == GameRunLevel.PreRoundLobby &&
               _cfg.GetCVar(DHCVars.LobbyAutoVote) &&
               _players.PlayerCount > 0;
    }

    /// <summary>
    /// Sequential lobby votes: Preset → Map → Walden conflict (Assault only).
    /// </summary>
    private void TryStartPresetThenMapVotes()
    {
        var presets = _proto.EnumeratePrototypes<GamePresetPrototype>().Count(p =>
            p.ShowInVote &&
            _players.PlayerCount >= (p.MinPlayers ?? int.MinValue) &&
            _players.PlayerCount <= (p.MaxPlayers ?? int.MaxValue));

        if (presets > 1)
        {
            _votes.CreateStandardVote(null, StandardVoteType.Preset);
            var presetVote = _votes.ActiveVotes.OrderByDescending(v => v.Id).FirstOrDefault();
            if (presetVote != null)
            {
                // VoteManager already sets the winning preset in its own OnFinished handler.
                presetVote.OnFinished += OnPresetAutoVoteFinished;
                presetVote.OnCancelled += OnPresetAutoVoteCancelled;
                return;
            }
        }

        TryStartMapVote();
    }

    private void OnPresetAutoVoteFinished(IVoteHandle _, VoteFinishedEventArgs __)
    {
        _pendingMapVote = true;
    }

    private void OnPresetAutoVoteCancelled(IVoteHandle _)
    {
        // Preset unchanged; still offer a map vote from the current preset's pool.
        _pendingMapVote = true;
    }

    private void TryStartMapVote()
    {
        if (_maps.CurrentlyEligibleMaps().Count() > 1)
        {
            _votes.CreateStandardVote(null, StandardVoteType.Map);
            var mapVote = _votes.ActiveVotes.OrderByDescending(v => v.Id).FirstOrDefault();
            if (mapVote != null)
            {
                mapVote.OnFinished += OnMapAutoVoteFinished;
                mapVote.OnCancelled += OnMapAutoVoteCancelled;
                return;
            }
        }

        TryStartWaldenConflictVote();
    }

    private void OnMapAutoVoteFinished(IVoteHandle _, VoteFinishedEventArgs __)
    {
        _pendingConflictVote = true;
    }

    private void OnMapAutoVoteCancelled(IVoteHandle _)
    {
        _pendingConflictVote = true;
    }

    private void TryStartWaldenConflictVote()
    {
        if (!IsAssaultPresetSelected())
            return;

        EntityManager.System<DHWaldenConflictSystem>().TryStartLobbyVote();
    }

    private bool IsAssaultPresetSelected()
    {
        var preset = _ticker.CurrentPreset ?? _ticker.Preset;
        if (preset == null)
            return false;

        if (preset.ID == "DHAssault")
            return true;

        foreach (var alias in preset.Alias)
        {
            if (alias is "assault" or "siege" or "osada" or "shturm")
                return true;
        }

        return false;
    }
}
