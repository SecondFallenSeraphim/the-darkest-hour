using Content.Server._DarkestHour.Assault;
using Content.Server.GameTicking;
using Content.Shared._DarkestHour.Assault;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Audio;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Announcements;

/// <summary>
/// Roundstart / conflict-choice wake announcements from faction AIs
/// (Empire Black Queen, Republic S.A.L.I.Z.A.I.N., ONC M.A.R.S.).
/// Real faction announces (same channel as other Assault side announces) — not antag briefings.
/// Fires once for each participating side ~10s after round start.
/// </summary>
public sealed partial class DHFactionWakeAnnounceSystem : EntitySystem
{
    [Dependency] private DHAssaultRuleSystem _assault = default!;
    [Dependency] private DHWaldenConflictSystem _walden = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private static readonly TimeSpan WakeDelay = TimeSpan.FromSeconds(10);

    private static readonly SoundSpecifier BlackQueenSound =
        new SoundPathSpecifier("/Audio/_DarkestHour/Announcements/AI/black_queen_online.ogg");

    private static readonly SoundSpecifier SalizainSound =
        new SoundPathSpecifier("/Audio/_DarkestHour/Announcements/AI/salizain_online.ogg");

    private static readonly SoundSpecifier MarsSound =
        new SoundPathSpecifier("/Audio/_DarkestHour/Announcements/AI/mars_online.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<DHAssaultRuleComponent, DHWaldenConflictRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var rule, out _, out var walden, out var gameRule))
        {
            if (!_ticker.IsGameRuleActive((rule, gameRule)))
                continue;

            // Conflict must already be applied in Assault Started via ApplyPendingOrDefault.
            if (!_walden.TryGetSelected(rule, out _, walden))
                continue;

            walden.WakeFired = false;
            walden.WakeAt = _timing.CurTime + WakeDelay;
        }
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent ev)
    {
        var query = EntityQueryEnumerator<DHWaldenConflictRuleComponent>();
        while (query.MoveNext(out _, out var walden))
        {
            walden.WakeAt = null;
            walden.WakeFired = false;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DHAssaultRuleComponent, DHWaldenConflictRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out var rule, out _, out var walden, out var gameRule))
        {
            if (walden.WakeFired || walden.WakeAt is not { } at || now < at)
                continue;

            if (!_ticker.IsGameRuleActive((rule, gameRule)))
                continue;

            if (!_walden.TryGetSelected(rule, out var conflict, walden))
            {
                walden.WakeAt = null;
                continue;
            }

            walden.WakeFired = true;
            walden.WakeAt = null;

            AnnounceWake(conflict.Attacker, conflict.ID);
            AnnounceWake(conflict.Defender, conflict.ID);
        }
    }

    private void AnnounceWake(DHAssaultFaction faction, string conflictId)
    {
        if (!TryGetWakeLocale(faction, conflictId, out var senderKey, out var textKey))
            return;

        var sender = Loc.GetString(senderKey);
        var text = Loc.GetString(textKey);
        // Faction radio + sting + on-screen — same path as overwatch / command announces, not SendBriefing.
        _assault.AnnounceToFaction(faction, sender, text, SoundOf(faction), onScreen: true);
    }

    private static bool TryGetWakeLocale(DHAssaultFaction faction, string conflictId,
        out string senderKey, out string textKey)
    {
        senderKey = SenderKey(faction);
        textKey = conflictId switch
        {
            "DHWaldenVAL18" => faction switch
            {
                DHAssaultFaction.Empire => "dh-wake-empire-val18",
                DHAssaultFaction.Expedition => "dh-wake-onc-val18",
                _ => string.Empty,
            },
            "DHWaldenVAL7" => faction switch
            {
                DHAssaultFaction.Empire => "dh-wake-empire-val7",
                DHAssaultFaction.Republic => "dh-wake-republic-val7",
                _ => string.Empty,
            },
            "DHWaldenVAL24" => faction switch
            {
                DHAssaultFaction.Expedition => "dh-wake-onc-val24",
                DHAssaultFaction.Republic => "dh-wake-republic-val24",
                _ => string.Empty,
            },
            _ => string.Empty,
        };

        return textKey.Length > 0;
    }

    private static string SenderKey(DHAssaultFaction faction)
    {
        return faction switch
        {
            DHAssaultFaction.Republic => "dh-wake-sender-salizain",
            DHAssaultFaction.Expedition => "dh-wake-sender-mars",
            _ => "dh-wake-sender-black-queen",
        };
    }

    private static SoundSpecifier SoundOf(DHAssaultFaction faction)
    {
        return faction switch
        {
            DHAssaultFaction.Republic => SalizainSound,
            DHAssaultFaction.Expedition => MarsSound,
            _ => BlackQueenSound,
        };
    }
}
