using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Atmos;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._DarkestHour.Rastar;

public sealed partial class DHRastarSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    private static readonly Vector2i[] CardinalDirs =
        [Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right];

    private TimeSpan _nextWallGrowth;
    private static readonly TimeSpan WallGrowthTick = TimeSpan.FromSeconds(4);

    private void InitializeGasWallsMindChat()
    {
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarExpandWeedsActionEvent>(OnExpandWeeds);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarWordOfMindActionEvent>(OnWordOfMind);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarPsychicWhisperActionEvent>(OnPsychicWhisper);
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarWordUiKey.Key, subs =>
            subs.Event<DHRastarWordMessage>(OnWordSubmitted));
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarWhisperUiKey.Key, subs =>
            subs.Event<DHRastarWhisperMessage>(OnWhisperSubmitted));
        SubscribeLocalEvent<DHRastarEvolutionComponent, RefreshMovementSpeedModifiersEvent>(OnResinWalkerSpeed);
    }

    private void EnsureWordWhisperUis(Entity<DHRastarMindComponent> ent)
    {
        if (!_ui.HasUi(ent, DHRastarWordUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarWordUiKey.Key, new InterfaceData("DHRastarWordBoundUserInterface"));
        if (!_ui.HasUi(ent, DHRastarWhisperUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarWhisperUiKey.Key, new InterfaceData("DHRastarWhisperBoundUserInterface"));
    }

    /// <summary>Впрыск газовых спор в клетки + короткое VFX; заражение — через газ и мгновенный burst.</summary>
    public void ReleaseSporeGas(EntityCoordinates coords, float radius, float moles, EntProtoId? cloud = null, bool burstExpose = true)
    {
        Spawn(cloud ?? "DHRastarSporeCloud", coords);
        if (!TryTile(coords, out var grid, out var origin))
            return;

        var r = Math.Max(1, (int)MathF.Ceiling(radius));
        var tiles = 0;
        for (var x = -r; x <= r; x++)
        for (var y = -r; y <= r; y++)
        {
            if (x * x + y * y > radius * radius)
                continue;
            tiles++;
        }

        tiles = Math.Max(1, tiles);
        var perTile = moles / tiles;
        for (var x = -r; x <= r; x++)
        for (var y = -r; y <= r; y++)
        {
            if (x * x + y * y > radius * radius)
                continue;

            var tile = origin + new Vector2i(x, y);
            var mix = _atmosphere.GetTileMixture(grid.Owner, null, tile, excite: true);
            if (mix == null || mix.Immutable)
                continue;

            // Вакуум / нулевое давление — споры не держатся.
            if (mix.TotalMoles <= 0.1f || mix.Pressure < 5f)
                continue;

            mix.AdjustMoles(Gas.RastarSpores, perTile);
        }

        if (!burstExpose)
            return;

        _sporeTargets.Clear();
        _lookup.GetEntitiesInRange(coords, radius, _sporeTargets);
        // DarkestHour infection balance P1: no hard 15% floor; softer curve vs moles.
        foreach (var target in _sporeTargets)
            Expose(target, chance: Math.Clamp(moles * 0.025f, 0f, 0.35f));
    }

    /// <summary>Период тика газового заражения (было каждую секунду — слишком быстро).</summary>
    private static readonly TimeSpan SporeExposureTick = TimeSpan.FromSeconds(2);
    private TimeSpan _nextSporeExposure;

    private void UpdateSporeGasExposure()
    {
        var now = _timing.CurTime;
        if (now < _nextSporeExposure)
            return;
        _nextSporeExposure = now + SporeExposureTick;

        var query = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mob, out var xform))
        {
            if (mob.CurrentState == Shared.Mobs.MobState.Dead || !CanInfect(uid))
                continue;

            var mix = _atmosphere.GetTileMixture((uid, xform), excite: false);
            if (mix == null)
                continue;

            var moles = mix.GetMoles(Gas.RastarSpores);
            // P1: higher threshold; weaker per-tick chance (every 2s).
            if (moles < 1.2f)
                continue;

            Expose(uid, chance: Math.Clamp(moles * 0.015f, 0.01f, 0.12f));
        }
    }

    private void UpdateWallGrowths()
    {
        var covers = EntityQueryEnumerator<DHRastarCoverComponent, TransformComponent>();
        while (covers.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
                continue;

            Entity<MapGridComponent> grid = (gridUid, gridComp);
            var tile = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
            var boosted = FedBoosted(xform);
            // Без буста — ~50% шанс на соседнюю стену за тик; с Nourish/Boost — всегда.
            foreach (var dir in CardinalDirs)
            {
                var wallTile = tile + dir;
                if (!IsWallAttachSurface(grid, wallTile))
                    continue;
                if (HasWallGrowth(grid, wallTile))
                    continue;
                if (!boosted && !_random.Prob(0.5f))
                    continue;

                Spawn("DHRastarWallGrowth", _map.GridTileToLocal(grid, grid, wallTile));
            }
        }

        // Наросты без соседнего живого покрова отмирают.
        var growths = EntityQueryEnumerator<DHRastarWallGrowthMarkerComponent, TransformComponent>();
        while (growths.MoveNext(out var uid, out _, out var gx))
        {
            if (!TryTile(gx.Coordinates, out var grid, out var tile))
            {
                QueueDel(uid);
                continue;
            }

            var fed = false;
            foreach (var dir in CardinalDirs)
            {
                if (HasCover(grid, tile + dir))
                {
                    fed = true;
                    break;
                }
            }

            if (!fed)
                _damageable.TryChangeDamage(uid, Wither, ignoreResistances: true, interruptsDoAfters: false);
        }
    }

    private bool FedBoosted(TransformComponent xform)
    {
        foreach (var (grid, position, radius, boosted) in _sources)
        {
            if (!boosted || xform.GridUid != grid)
                continue;
            if (Vector2.DistanceSquared(xform.LocalPosition, position) <= radius * radius)
                return true;
        }

        return false;
    }

    private bool IsWallAttachSurface(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return false;

        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (TryComp<AirtightComponent>(ent.Value, out var airtight) && airtight.AirBlocked)
                return true;
        }

        return false;
    }

    private bool HasWallGrowth(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (HasComp<DHRastarWallGrowthMarkerComponent>(ent.Value))
                return true;
        }

        return false;
    }

    private void OnExpandWeeds(Entity<DHRastarMindComponent> ent, ref DHRastarExpandWeedsActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryTile(args.Target, out var grid, out var origin) || !HasCover(grid, origin))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-build-no-cover"), ent, ent);
            return;
        }

        if (!TrySpend(args.Cost, ent))
            return;

        args.Handled = true;
        var r = (int)MathF.Ceiling(args.Radius);
        var grown = 0;
        for (var x = -r; x <= r; x++)
        for (var y = -r; y <= r; y++)
        {
            if (x * x + y * y > args.Radius * args.Radius)
                continue;

            var coverTile = origin + new Vector2i(x, y);
            if (!HasCover(grid, coverTile))
                continue;

            foreach (var dir in CardinalDirs)
            {
                var wallTile = coverTile + dir;
                if (!IsWallAttachSurface(grid, wallTile) || HasWallGrowth(grid, wallTile))
                    continue;

                Spawn("DHRastarWallGrowth", _map.GridTileToLocal(grid, grid, wallTile));
                grown++;
            }
        }

        _audio.PlayPvs(BuildSound, args.Target);
        _popup.PopupEntity(Loc.GetString("dh-rastar-expand-weeds-done", ("count", grown), ("points", ent.Comp.Points)),
            ent, ent);
    }

    private void OnWordOfMind(Entity<DHRastarMindComponent> ent, ref DHRastarWordOfMindActionEvent args)
    {
        if (args.Handled)
            return;

        EnsureWordWhisperUis(ent);
        _ui.OpenUi(ent.Owner, DHRastarWordUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private void OnWordSubmitted(Entity<DHRastarMindComponent> ent, ref DHRastarWordMessage args)
    {
        if (args.Actor != ent.Owner)
            return;

        var text = args.Text.Trim();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200)
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-word-invalid"), ent, ent);
            return;
        }

        if (!TrySpend(40, ent))
            return;

        var wrapped = Loc.GetString("dh-rastar-word-format", ("message", FormattedMessage.EscapeText(text)));
        Broadcast(wrapped, PopupType.LargeCaution);
        var query = EntityQueryEnumerator<DHRastarComponent, ActorComponent>();
        while (query.MoveNext(out _, out _, out var actor))
            _chat.DispatchServerMessage(actor.PlayerSession, wrapped);

        _ui.CloseUi(ent.Owner, DHRastarWordUiKey.Key, args.Actor);
        _popup.PopupEntity(Loc.GetString("dh-rastar-word-sent", ("points", ent.Comp.Points)), ent, ent);
    }

    private void OnPsychicWhisper(Entity<DHRastarMindComponent> ent, ref DHRastarPsychicWhisperActionEvent args)
    {
        if (args.Handled)
            return;

        if (!HasComp<DHRastarComponent>(args.Target) || args.Target == ent.Owner)
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-whisper-invalid"), ent, ent);
            return;
        }

        EnsureWordWhisperUis(ent);
        _whisperTarget = args.Target;
        _ui.OpenUi(ent.Owner, DHRastarWhisperUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private void OnWhisperSubmitted(Entity<DHRastarMindComponent> ent, ref DHRastarWhisperMessage args)
    {
        if (args.Actor != ent.Owner)
            return;

        var text = args.Text.Trim();
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200 ||
            _whisperTarget is not { } target || TerminatingOrDeleted(target) ||
            !HasComp<DHRastarComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-whisper-invalid"), ent, ent);
            _whisperTarget = null;
            _ui.CloseUi(ent.Owner, DHRastarWhisperUiKey.Key, args.Actor);
            return;
        }

        var wrapped = Loc.GetString("dh-rastar-whisper-format", ("message", FormattedMessage.EscapeText(text)));
        if (TryComp<ActorComponent>(target, out var actor))
            _chat.DispatchServerMessage(actor.PlayerSession, wrapped);
        else
            _popup.PopupEntity(wrapped, target, PopupType.Medium);

        _popup.PopupEntity(Loc.GetString("dh-rastar-whisper-sent"), ent, ent);
        _whisperTarget = null;
        _ui.CloseUi(ent.Owner, DHRastarWhisperUiKey.Key, args.Actor);
    }

    private void OnResinWalkerSpeed(Entity<DHRastarEvolutionComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Form != DHRastarForm.Sporebearer || !OnCover(ent))
            return;

        args.ModifySpeed(1.25f, 1.25f);
    }
}
