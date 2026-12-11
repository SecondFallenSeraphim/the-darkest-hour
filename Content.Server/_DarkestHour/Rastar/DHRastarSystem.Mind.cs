using Content.Shared._DarkestHour.Rastar;
using Content.Shared._DarkestHour.Roles;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._DarkestHour.Rastar;

public sealed partial class DHRastarSystem
{
    /// <summary>Сколько Сознание живёт без ядра.</summary>
    private static readonly TimeSpan CorelessTime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PheromoneRefresh = TimeSpan.FromSeconds(2);
    private readonly Dictionary<EntityUid, EntityCoordinates> _pendingBuildTargets = new();
    private readonly HashSet<EntityUid> _pheromoneTargets = new();

    private void InitializeMind()
    {
        SubscribeLocalEvent<DHRastarMindComponent, ComponentStartup>(OnMindStartup);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarBuildActionEvent>(OnBuild);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarBuildMenuActionEvent>(OnBuildMenu);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarPheromoneMenuActionEvent>(OnPheromoneMenu);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarForcedDegradeActionEvent>(OnForcedDegrade);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarToCoreActionEvent>(OnToCore);
        SubscribeLocalEvent<DHRastarMindComponent, DHRastarStatusActionEvent>(OnStatus);
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarBuildMenuUiKey.Key, subs =>
            subs.Event<DHRastarBuildSelectMessage>(OnBuildSelected));
        Subs.BuiEvents<DHRastarMindComponent>(DHRastarPheromoneMenuUiKey.Key, subs =>
            subs.Event<DHRastarPheromoneSelectMessage>(OnPheromoneSelected));
        // One BoundUIClosedEvent subscription per component (UiKey filtered).
        SubscribeLocalEvent<DHRastarMindComponent, BoundUIClosedEvent>(OnRastarMindUiClosed);
    }

    private void OnRastarMindUiClosed(Entity<DHRastarMindComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.Actor != ent.Owner)
            return;

        if (Equals(args.UiKey, DHRastarBuildMenuUiKey.Key))
            _pendingBuildTargets.Remove(ent.Owner);
        else if (Equals(args.UiKey, DHRastarGrowBodyMenuUiKey.Key))
            _pendingGrowTargets.Remove(ent.Owner);
    }

    private void OnMindStartup(Entity<DHRastarMindComponent> ent, ref ComponentStartup args)
    {
        if (!_ui.HasUi(ent, DHRastarBuildMenuUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarBuildMenuUiKey.Key, new InterfaceData("DHRastarBuildMenuBoundUserInterface"));
        if (!_ui.HasUi(ent, DHRastarPheromoneMenuUiKey.Key))
            _ui.SetUi((ent.Owner, null), DHRastarPheromoneMenuUiKey.Key, new InterfaceData("DHRastarPheromoneMenuBoundUserInterface"));
        EnsureUnlockGrowUis(ent);
        EnsureWordWhisperUis(ent);

        EnsureMindActions(ent);
        _eye.RefreshVisibilityMask(ent.Owner);
    }

    internal void EnsureMindActions(Entity<DHRastarMindComponent> ent)
    {
        for (var i = 0; i < ent.Comp.Actions.Count; i++)
        {
            if (i < ent.Comp.ActionEntities.Count &&
                ent.Comp.ActionEntities[i] is { } existing &&
                Exists(existing))
                continue;

            EntityUid? action = null;
            _actions.AddAction(ent, ref action, ent.Comp.Actions[i]);
            if (i < ent.Comp.ActionEntities.Count)
                ent.Comp.ActionEntities[i] = action;
            else
                ent.Comp.ActionEntities.Add(action);
        }
    }

    private void UpdateMind(float frameTime, TimeSpan now)
    {
        var core = FindCore();
        var nodes = 0;
        var sources = EntityQueryEnumerator<DHRastarSourceComponent>();
        while (sources.MoveNext(out var source))
        {
            if (!source.Core)
                nodes++;
        }

        var minds = EntityQueryEnumerator<DHRastarMindComponent>();
        while (minds.MoveNext(out var uid, out var mind))
        {
            mind.PersonalBiomassAccumulator += frameTime * mind.PersonalBiomassRegen;
            if (mind.PersonalBiomass >= mind.MaxPersonalBiomass)
            {
                mind.PersonalBiomassAccumulator = 0f;
            }
            else if (mind.PersonalBiomassAccumulator >= 1f)
            {
                var personalWhole = (int) mind.PersonalBiomassAccumulator;
                mind.PersonalBiomassAccumulator -= personalWhole;
                mind.PersonalBiomass = Math.Min(mind.MaxPersonalBiomass, mind.PersonalBiomass + personalWhole);
                Dirty(uid, mind);
            }

            if (mind.ActivePheromone != DHRastarPheromoneMode.None)
            {
                mind.PheromoneAccumulator += frameTime;
                if (mind.PheromoneAccumulator >= 1f)
                {
                    mind.PheromoneAccumulator -= 1f;
                    if (mind.PersonalBiomass < 3f)
                    {
                        mind.ActivePheromone = DHRastarPheromoneMode.None;
                    }
                    else
                    {
                        mind.PersonalBiomass -= 3f;
                        ApplyPheromone(uid, mind.ActivePheromone, now);
                    }

                    Dirty(uid, mind);
                }
            }
            else
            {
                mind.PheromoneAccumulator = 0f;
            }

            // Биомасса копится сама, быстрее с каждым узлом.
            mind.Accumulator += frameTime * (mind.Regen + 0.5f * nodes);
            if (mind.Accumulator >= 1f)
            {
                var whole = (int) mind.Accumulator;
                mind.Accumulator -= whole;
                if (mind.Points < mind.MaxPoints)
                {
                    mind.Points = Math.Min(mind.MaxPoints, mind.Points + whole);
                    Dirty(uid, mind);
                }
            }

            // Без ядра Сознание угасает.
            if (core == null)
            {
                if (mind.CorelessUntil == null)
                {
                    mind.CorelessUntil = now + CorelessTime;
                    Broadcast(Loc.GetString("dh-rastar-core-lost", ("minutes", (int) CorelessTime.TotalMinutes)),
                        PopupType.LargeCaution);
                }
                else if (now >= mind.CorelessUntil)
                {
                    Broadcast(Loc.GetString("dh-rastar-mind-faded"), PopupType.LargeCaution);
                    QueueDel(uid);
                    continue;
                }
            }
            else
            {
                mind.CorelessUntil = null;
            }

        }
    }

    /// <summary>Ядро Растара, если стоит.</summary>
    public EntityUid? FindCore()
    {
        var sources = EntityQueryEnumerator<DHRastarSourceComponent>();
        while (sources.MoveNext(out var uid, out var source))
        {
            if (source.Core && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    /// <summary>Потратить биомассу Сознания.</summary>
    public bool TrySpend(int cost, EntityUid? notify = null)
    {
        if (GetMind() is not { } mind)
        {
            if (notify is { } who)
                _popup.PopupEntity(Loc.GetString("dh-rastar-no-mind"), who, who);
            return false;
        }

        if (mind.Comp.Points < cost)
        {
            if (notify is { } who)
            {
                _popup.PopupEntity(Loc.GetString("dh-rastar-not-enough",
                    ("have", mind.Comp.Points), ("need", cost)), who, who);
            }

            return false;
        }

        mind.Comp.Points -= cost;
        Dirty(mind);
        return true;
    }

    public void AddPoints(int points)
    {
        if (GetMind() is not { } mind)
            return;

        mind.Comp.Points = Math.Min(mind.Comp.MaxPoints, mind.Comp.Points + points);
        Dirty(mind);
    }

    private void OnBuild(Entity<DHRastarMindComponent> ent, ref DHRastarBuildActionEvent args)
    {
        if (args.Handled)
            return;

        var error = BuildPlacementError(args.Target, args.Structure, args.Spacing, out var coords);
        if (error != null)
        {
            _popup.PopupEntity(Loc.GetString(error), ent, ent);
            return;
        }

        if (!TrySpend(args.Cost, ent))
            return;

        args.Handled = true;
        Spawn(args.Structure, coords);
        _audio.PlayPvs(BuildSound, coords);
        _popup.PopupEntity(Loc.GetString("dh-rastar-build-done", ("points", ent.Comp.Points)), ent, ent);
    }

    private string? BuildPlacementError(EntityCoordinates target, EntProtoId structure, float spacing, out EntityCoordinates coords)
    {
        coords = default;
        if (!Exists(target.EntityId) || !TryTile(target, out var grid, out var tile) || !HasCover(grid, tile))
            return "dh-rastar-build-no-cover";

        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<DHRastarComponent>(other.Value) && !HasComp<DHRastarCoverComponent>(other.Value))
                return "dh-rastar-build-occupied";
        }

        var proto = _proto.Index(structure);
        if (proto.TryGetComponent<DHRastarSourceComponent>(out var source, EntityManager.ComponentFactory) &&
            source.Core && FindCore() != null)
            return "dh-rastar-build-core-exists";

        coords = _map.GridTileToLocal(grid, grid, tile);
        if (spacing > 0f)
        {
            foreach (var near in _lookup.GetEntitiesInRange(coords, spacing))
            {
                if (MetaData(near).EntityPrototype?.ID == structure.Id)
                    return "dh-rastar-build-too-close";
            }
        }

        return null;
    }

    private void OnBuildMenu(Entity<DHRastarMindComponent> ent, ref DHRastarBuildMenuActionEvent args)
    {
        if (args.Handled || !_interaction.InRangeUnobstructed(ent.Owner, args.Target, 12f, popup: true))
            return;

        _pendingBuildTargets[ent.Owner] = args.Target;
        UpdateBuildMenu(ent, args.Target);
        _ui.OpenUi(ent.Owner, DHRastarBuildMenuUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private static (EntProtoId? Structure, int Cost, float Spacing) GetBuildConfiguration(DHRastarBuildChoice choice) =>
        choice switch
        {
            DHRastarBuildChoice.Node => ((EntProtoId?) "DHRastarNode", 60, 0f),
            DHRastarBuildChoice.Sporangium => ((EntProtoId?) "DHRastarSporangium", 80, 4f),
            DHRastarBuildChoice.Processor => ((EntProtoId?) "DHRastarProcessor", 100, 5f),
            DHRastarBuildChoice.Membrane => ((EntProtoId?) "DHRastarMembrane", 15, 0f),
            DHRastarBuildChoice.Core => ((EntProtoId?) "DHRastarCore", 300, 0f),
            DHRastarBuildChoice.Door => ((EntProtoId?) "DHRastarDoor", 25, 0f),
            DHRastarBuildChoice.Trap => ((EntProtoId?) "DHRastarTrap", 30, 0f),
            DHRastarBuildChoice.WallGrowth => ((EntProtoId?) "DHRastarWallGrowth", 20, 0f),
            _ => (null, 0, 0f),
        };

    private void UpdateBuildMenu(Entity<DHRastarMindComponent> ent, EntityCoordinates target)
    {
        var unavailable = new Dictionary<DHRastarBuildChoice, string>();
        foreach (var choice in Enum.GetValues<DHRastarBuildChoice>())
        {
            var (structure, cost, spacing) = GetBuildConfiguration(choice);
            if (structure is not { } prototype)
                continue;
            var error = !Exists(target.EntityId) || !_interaction.InRangeUnobstructed(ent.Owner, target, 12f)
                ? "dh-rastar-build-out-of-range"
                : BuildPlacementError(target, prototype, spacing, out _);
            if (error == null && ent.Comp.Points < cost)
                error = "dh-rastar-build-insufficient";
            if (error != null)
                unavailable[choice] = error;
        }
        _ui.SetUiState(ent.Owner, DHRastarBuildMenuUiKey.Key, new DHRastarBuildMenuState(unavailable));
    }

    private void UpdateBuildMenus()
    {
        foreach (var (uid, target) in _pendingBuildTargets)
        {
            if (TryComp<DHRastarMindComponent>(uid, out var mind) &&
                _ui.IsUiOpen(uid, DHRastarBuildMenuUiKey.Key))
                UpdateBuildMenu((uid, mind), target);
        }
    }

    private void OnBuildSelected(Entity<DHRastarMindComponent> ent, ref DHRastarBuildSelectMessage args)
    {
        if (args.Actor != ent.Owner || !_pendingBuildTargets.Remove(ent.Owner, out var target))
            return;

        var (structure, cost, spacing) = GetBuildConfiguration(args.Choice);

        if (!Exists(target.EntityId))
            _popup.PopupEntity(Loc.GetString("dh-rastar-build-out-of-range"), ent, ent);
        else if (structure is { } prototype &&
                 _interaction.InRangeUnobstructed(ent.Owner, target, 12f, popup: true))
        {
            var build = new DHRastarBuildActionEvent
            {
                Target = target,
                Structure = prototype,
                Cost = cost,
                Spacing = spacing,
            };
            OnBuild(ent, ref build);
        }

        _ui.CloseUi(ent.Owner, DHRastarBuildMenuUiKey.Key, args.Actor);
    }

    private void OnPheromoneMenu(Entity<DHRastarMindComponent> ent, ref DHRastarPheromoneMenuActionEvent args)
    {
        if (args.Handled)
            return;

        _ui.OpenUi(ent.Owner, DHRastarPheromoneMenuUiKey.Key, ent.Owner);
        args.Handled = true;
    }

    private void OnPheromoneSelected(Entity<DHRastarMindComponent> ent, ref DHRastarPheromoneSelectMessage args)
    {
        if (args.Actor != ent.Owner || !Enum.IsDefined(args.Mode))
            return;

        ent.Comp.ActivePheromone = args.Mode;
        ent.Comp.PheromoneAccumulator = 0f;
        Dirty(ent);
        _ui.CloseUi(ent.Owner, DHRastarPheromoneMenuUiKey.Key, args.Actor);
        _popup.PopupEntity(Loc.GetString("dh-rastar-pheromone-selected",
            ("mode", Loc.GetString($"dh-rastar-pheromone-mode-{args.Mode.ToString().ToLowerInvariant()}"))), ent, ent);
    }

    private void OnForcedDegrade(Entity<DHRastarMindComponent> ent, ref DHRastarForcedDegradeActionEvent args)
    {
        var target = args.Target;
        if (args.Handled ||
            ent.Comp.ForcedDegradeReadyAt > _timing.CurTime ||
            !_interaction.InRangeUnobstructed(ent.Owner, target, 8f, popup: true) ||
            !TryDegrade(target))
            return;

        ent.Comp.ForcedDegradeReadyAt = _timing.CurTime + TimeSpan.FromMinutes(5);
        Dirty(ent);
        args.Handled = true;
    }

    private void ApplyPheromone(EntityUid mind, DHRastarPheromoneMode mode, TimeSpan now)
    {
        _pheromoneTargets.Clear();
        _lookup.GetEntitiesInRange(Transform(mind).Coordinates, 8f, _pheromoneTargets);
        foreach (var target in _pheromoneTargets)
        {
            if (!HasComp<DHRastarEvolutionComponent>(target) ||
                !HasComp<MobStateComponent>(target) || _mobState.IsDead(target))
                continue;

            var buff = EnsureComp<DHRastarPheromoneBuffComponent>(target);
            var refreshSpeed = buff.Mode != mode || buff.Until <= now;
            buff.Mode = mode;
            buff.Until = now + PheromoneRefresh;
            if (refreshSpeed)
                _speed.RefreshMovementSpeedModifiers(target);
            if (mode == DHRastarPheromoneMode.Recovery)
            {
                var heal = new DamageSpecifier
                {
                    DamageDict = { ["Blunt"] = -1, ["Slash"] = -1, ["Piercing"] = -1, ["Heat"] = -1, ["Caustic"] = -1 },
                };
                _damageable.TryChangeDamage(target, heal, ignoreResistances: true, interruptsDoAfters: false);
                if (TryComp<DHRastarPersonalBiomassComponent>(target, out var personal) &&
                    personal.Amount < personal.Maximum)
                {
                    personal.Amount = Math.Min(personal.Maximum, personal.Amount + 1f);
                    Dirty(target, personal);
                }
            }
        }
    }

    private void OnToCore(Entity<DHRastarMindComponent> ent, ref DHRastarToCoreActionEvent args)
    {
        if (args.Handled || FindCore() is not { } core)
            return;

        args.Handled = true;
        _transform.SetCoordinates(ent, Transform(core).Coordinates);
    }

    private void OnStatus(Entity<DHRastarMindComponent> ent, ref DHRastarStatusActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var nodes = 0;
        var sources = EntityQueryEnumerator<DHRastarSourceComponent>();
        while (sources.MoveNext(out var source))
        {
            if (!source.Core)
                nodes++;
        }

        var bodies = 0;
        var query = EntityQueryEnumerator<DHRastarStrickenComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_mobState.IsDead(uid))
                bodies++;
        }

        _popup.PopupEntity(Loc.GetString("dh-rastar-status", ("points", ent.Comp.Points),
            ("max", ent.Comp.MaxPoints), ("nodes", nodes), ("bodies", bodies),
            ("core", FindCore() != null ? 1 : 0)), ent, ent, PopupType.Medium);
    }
}
