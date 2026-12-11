using Content.Server.Ghost.Roles.Components;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._DarkestHour.Rastar;

public sealed partial class DHRastarSystem
{
    private readonly Dictionary<EntityUid, EntityCoordinates> _pendingGrowTargets = new();
    private EntityUid? _whisperTarget;

    private void InitializeUnlockGrow()
    {
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarUnlockMenuActionEvent>(OnUnlockMenu);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarGrowBodyMenuActionEvent>(OnGrowBodyMenu);
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarUnlockMenuUiKey.Key, subs =>
            subs.Event<DHRastarUnlockSelectMessage>(OnUnlockSelected));
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarGrowBodyMenuUiKey.Key, subs =>
            subs.Event<DHRastarGrowBodySelectMessage>(OnGrowBodySelected));
        // BoundUIClosedEvent on DHRastarMindComponent: single subscription in InitializeMind (UiKey dispatch).
    }

    private void EnsureUnlockGrowUis(Entity<DHRastarMindComponent> ent)
    {
        if (!_ui.HasUi(ent, DHRastarUnlockMenuUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarUnlockMenuUiKey.Key, new InterfaceData("DHRastarUnlockMenuBoundUserInterface"));
        if (!_ui.HasUi(ent, DHRastarGrowBodyMenuUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarGrowBodyMenuUiKey.Key, new InterfaceData("DHRastarGrowBodyMenuBoundUserInterface"));
    }

    private void OnUnlockMenu(Entity<DHRastarMindComponent> ent, ref DHRastarUnlockMenuActionEvent args)
    {
        if (args.Handled)
            return;

        EnsureUnlockGrowUis(ent);
        _ui.SetUiState(ent.Owner, DHRastarUnlockMenuUiKey.Key,
            new DHRastarUnlockMenuState(ent.Comp.Unlocks, ent.Comp.Points));
        _ui.OpenUi(ent.Owner, DHRastarUnlockMenuUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private void OnUnlockSelected(Entity<DHRastarMindComponent> ent, ref DHRastarUnlockSelectMessage args)
    {
        if (args.Actor != ent.Owner)
            return;

        var flag = DHRastarUnlocks.Flag(args.Choice);
        if (flag == DHRastarUnlockFlags.None)
            return;

        if (DHRastarUnlocks.Has(ent.Comp.Unlocks, flag))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-unlock-already"), ent, ent);
            return;
        }

        if (!DHRastarUnlocks.RequirementsMet(ent.Comp.Unlocks, args.Choice))
        {
            _popup.PopupEntity(Loc.GetString("dh-rastar-unlock-requires"), ent, ent);
            return;
        }

        var cost = DHRastarUnlocks.UnlockCost(args.Choice);
        if (!TrySpend(cost, ent))
            return;

        ent.Comp.Unlocks |= flag;
        Dirty(ent);
        // Mind announce on caste / evolution unlock (Assault-style filtered announcement).
        AnnounceHive(Loc.GetString(UnlockAnnounceKey(args.Choice),
            ("name", Loc.GetString($"dh-rastar-unlock-{args.Choice.ToString().ToLowerInvariant()}"))));
        _popup.PopupEntity(Loc.GetString("dh-rastar-unlock-done",
            ("name", Loc.GetString($"dh-rastar-unlock-{args.Choice.ToString().ToLowerInvariant()}")),
            ("points", ent.Comp.Points)), ent, ent);
        _ui.SetUiState(ent.Owner, DHRastarUnlockMenuUiKey.Key,
            new DHRastarUnlockMenuState(ent.Comp.Unlocks, ent.Comp.Points));
        UpdateEvolutionMenus();
    }

    private static string UnlockAnnounceKey(DHRastarUnlockChoice choice) => choice switch
    {
        DHRastarUnlockChoice.Ram or DHRastarUnlockChoice.Hunter or DHRastarUnlockChoice.Sprayer
            or DHRastarUnlockChoice.Sporebearer => "dh-rastar-unlock-caste-announce",
        DHRastarUnlockChoice.Mature => "dh-rastar-unlock-form-announce",
        _ => "dh-rastar-unlock-broadcast",
    };

    private void OnGrowBodyMenu(Entity<DHRastarMindComponent> ent, ref DHRastarGrowBodyMenuActionEvent args)
    {
        if (args.Handled || !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 12f, popup: true))
            return;

        EnsureUnlockGrowUis(ent);
        _pendingGrowTargets[ent.Owner] = args.Target;
        UpdateGrowBodyMenu(ent, args.Target);
        _ui.OpenUi(ent.Owner, DHRastarGrowBodyMenuUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private void UpdateGrowBodyMenu(Entity<DHRastarMindComponent> ent, EntityCoordinates target)
    {
        var unavailable = new Dictionary<DHRastarGrowChoice, string>();
        foreach (var choice in Enum.GetValues<DHRastarGrowChoice>())
        {
            var error = GrowBodyError(ent, target, choice);
            if (error != null)
                unavailable[choice] = error;
        }

        _ui.SetUiState(ent.Owner, DHRastarGrowBodyMenuUiKey.Key, new DHRastarGrowBodyMenuState(unavailable));
    }

    private string? GrowBodyError(Entity<DHRastarMindComponent> ent, EntityCoordinates target, DHRastarGrowChoice choice)
    {
        if (!Exists(target.EntityId) || !_interaction.InRangeUnobstructed(ent.Owner, target, 12f))
            return "dh-rastar-build-out-of-range";

        if (!TryTile(target, out var grid, out var tile) || !HasCover(grid, tile))
            return "dh-rastar-build-no-cover";

        if (!DHRastarUnlocks.Has(ent.Comp.Unlocks, DHRastarUnlocks.Flag(choice)))
            return "dh-rastar-grow-locked";

        if (ent.Comp.Points < DHRastarUnlocks.GrowCost(choice))
            return "dh-rastar-build-insufficient";

        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<DHRastarComponent>(other.Value) && !HasComp<DHRastarCoverComponent>(other.Value))
                return "dh-rastar-build-occupied";
        }

        return null;
    }

    private void OnGrowBodySelected(Entity<DHRastarMindComponent> ent, ref DHRastarGrowBodySelectMessage args)
    {
        if (args.Actor != ent.Owner || !_pendingGrowTargets.Remove(ent.Owner, out var target))
            return;

        if (GrowBodyError(ent, target, args.Choice) is { } error)
        {
            _popup.PopupEntity(Loc.GetString(error), ent, ent);
            _ui.CloseUi(ent.Owner, DHRastarGrowBodyMenuUiKey.Key, args.Actor);
            return;
        }

        if (!TryTile(target, out var grid, out var tile) ||
            !TrySpend(DHRastarUnlocks.GrowCost(args.Choice), ent))
        {
            _ui.CloseUi(ent.Owner, DHRastarGrowBodyMenuUiKey.Key, args.Actor);
            return;
        }

        var coords = _map.GridTileToLocal(grid, grid, tile);
        var body = Spawn(DHRastarUnlocks.BodyPrototype(args.Choice), coords);
        EnsureComp<DHRastarEvolutionComponent>(body);
        var ghostRole = EnsureComp<GhostRoleComponent>(body);
        EnsureComp<GhostTakeoverAvailableComponent>(body);
        ghostRole.RoleName = Loc.GetString($"dh-rastar-role-grown-{args.Choice.ToString().ToLowerInvariant()}");
        ghostRole.RoleDescription = Loc.GetString($"dh-rastar-role-grown-{args.Choice.ToString().ToLowerInvariant()}-desc");
        ghostRole.RoleRules = Loc.GetString("dh-rastar-role-rules");

        _audio.PlayPvs(BuildSound, coords);
        Broadcast(Loc.GetString("dh-rastar-grow-broadcast",
            ("name", Loc.GetString($"dh-rastar-unlock-{args.Choice.ToString().ToLowerInvariant()}"))));
        _popup.PopupEntity(Loc.GetString("dh-rastar-grow-done", ("points", ent.Comp.Points)), ent, ent);
        _ui.CloseUi(ent.Owner, DHRastarGrowBodyMenuUiKey.Key, args.Actor);
    }
}
