using System.Linq;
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
/// Лобби «Осады» (план п. 23, решения автора 2026-11-18 и 2026-11-20; polish §12):
/// <list type="bullet">
/// <item>сообщает клиентам режим и карту — для меню входа (<see cref="DHLobbyInfoEvent"/>);</item>
/// <item>при открытии лобби сам запускает голосования: сначала режим (preset), после его
/// завершения — карту из <c>supportedMaps</c> победителя (<c>dh.lobby_auto_vote</c>).</item>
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
    /// Map vote is deferred to the next tick after the preset vote ends so we do not mutate
    /// <see cref="IVoteManager"/> while it is finishing the active vote.
    /// </summary>
    private bool _pendingMapVote;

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
    /// Sequential lobby votes: Preset first; Map only after the winning preset is applied so
    /// <see cref="IGameMapManager.CurrentlyEligibleMaps"/> reads that preset's pool.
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
            _votes.CreateStandardVote(null, StandardVoteType.Map);
    }
}
