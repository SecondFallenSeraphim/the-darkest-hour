using System.Numerics;
using Content.Server._DarkestHour.ControlPoints;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._DarkestHour.PowerLoader;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Aviation;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Aviation;

/// <summary>
/// Штурмовик: лифт, катапульта, полёт в слое атмосферы, автопилот посадки, ЛТЦ, ПВО, крушение и катапультирование.
/// См. <see cref="DHAircraftComponent"/>.
/// </summary>
public sealed partial class DHAircraftSystem : EntitySystem
{
    [Dependency] private Content.Server._DarkestHour.Recon.DHElectronicWarfareSystem _ewLaunches = default!;
    [Dependency] private Content.Server._DarkestHour.PowerLoader.DHPowerLoaderSystem _powerLoader = default!;
    [Dependency] private Content.Server._DarkestHour.Battlefield.DHBattlefieldSystem _battlefield = default!;
    [Dependency] private Content.Server._DarkestHour.Carrier.DHCarrierDecksSystem _carrierDecks = default!;
    [Dependency] private Content.Shared._DarkestHour.Clothing.ModularArmor.DHExoskeletonSystem _exo = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private Content.Server._DarkestHour.Sectors.DHSectorSystem _sectors = default!;
    [Dependency] private DHTacticalMapSystem _tacmap = default!;
    [Dependency] private DHOperationMapSystem _operationMap = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private Content.Server._DarkestHour.Assault.DHFlareEffectsServerSystem _flareEffects = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<ToolQualityPrototype> WeldingQuality = "Welding";
    private static readonly ProtoId<DamageTypePrototype> BluntType = "Blunt";
    private static readonly TimeSpan UiInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Ниже этой прочности катапульта не выпускает самолёт.</summary>
    private const float MinLaunchIntegrity = 30f;

    private TimeSpan _nextUi;

    /// <summary>Катапультирование и крушение отстёгивают пилота сами, в обход запрета «в воздухе не отстегнуться».</summary>
    private bool _forceUnbuckle;

    public override void Initialize()
    {
        base.Initialize();
        InitializeAirborne();

        SubscribeLocalEvent<DHAircraftComponent, MapInitEvent>(OnAircraftMapInit);
        SubscribeLocalEvent<DHAircraftComponent, ComponentShutdown>(OnAircraftShutdown);
        SubscribeLocalEvent<DHAircraftComponent, ExaminedEvent>(OnAircraftExamined);
        SubscribeLocalEvent<DHAircraftComponent, InteractUsingEvent>(OnAircraftInteractUsing);
        SubscribeLocalEvent<DHAircraftComponent, DHAircraftRepairDoAfterEvent>(OnRepairDoAfter);
        SubscribeLocalEvent<DHAircraftComponent, DHAircraftLoadDoAfterEvent>(OnLoadDoAfter);
        SubscribeLocalEvent<DHAircraftComponent, GetVerbsEvent<AlternativeVerb>>(OnAircraftVerbs);

        SubscribeLocalEvent<DHAircraftSeatComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<DHAircraftSeatComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<DHAircraftSeatComponent, UnstrapAttemptEvent>(OnUnstrapAttempt);

        SubscribeLocalEvent<DHAircraftPilotComponent, DHAircraftFlightActionEvent>(OnFlightAction);
        SubscribeLocalEvent<DHAircraftPilotComponent, DHAircraftEjectActionEvent>(OnEjectAction);

        // Оба окна (полёт и вооружение): местность карты и высота бреющего — без фильтра по ключу.
        SubscribeLocalEvent<DHAircraftComponent, DHTacticalMapRequestMessage>(OnTerrainRequest);
        SubscribeLocalEvent<DHAircraftComponent, DHAircraftAltitudeMessage>(OnAltitude);

        Subs.BuiEvents<DHAircraftComponent>(DHAircraftUiKey.Flight, subs =>
        {
            subs.Event<DHAircraftHookMessage>(OnHookMessage);
            subs.Event<DHAircraftLaunchMessage>(OnLaunchMessage);
            subs.Event<DHAircraftReturnMessage>(OnReturnMessage);
            subs.Event<DHAircraftSpeedMessage>(OnSpeedMessage);
            subs.Event<DHAircraftControlMessage>(OnControlMessage);
            subs.Event<DHAircraftPassPointMessage>(OnPassPoint);
            subs.Event<DHAircraftClearPassMessage>(OnClearPass);
            subs.Event<DHAircraftStartPassMessage>(OnStartPass);
            subs.Event<DHAircraftFlaresMessage>(OnFlaresMessage);
            subs.Event<DHAircraftOpenWeaponsMessage>(OnOpenWeapons);
            subs.Event<DHAircraftClimbMessage>(OnClimbMessage);
            subs.Event<DHAircraftDescendMessage>(OnDescendMessage);
        });

        // Управление вооружением (решение автора 2026-11-13): подвески, цель, огонь, баллистический вычислитель.
        Subs.BuiEvents<DHAircraftComponent>(DHAircraftUiKey.Weapons, subs =>
        {
            subs.Event<DHAircraftToggleHardpointMessage>(OnToggleHardpoint);
            subs.Event<DHAircraftSelectAllMessage>(OnSelectAll);
            subs.Event<DHAircraftTargetMessage>(OnTarget);
            subs.Event<DHAircraftClearTargetMessage>(OnClearTarget);
            subs.Event<DHAircraftFireMessage>(OnFireMessage);
            subs.Event<DHAircraftCannonMessage>(OnCannonMessage);
        });

        SubscribeLocalEvent<DHAircraftLiftComponent, MapInitEvent>(OnLiftMapInit);
        SubscribeLocalEvent<DHAircraftLiftComponent, GetVerbsEvent<AlternativeVerb>>(OnLiftVerbs);
        SubscribeLocalEvent<DHAircraftLiftComponent, ExaminedEvent>(OnLiftExamined);

        InitializeManpads();
        InitializeCockpit();
        InitializeLiftConsole();
    }

    #region Корпус и кресло

    private void OnAircraftMapInit(Entity<DHAircraftComponent> ent, ref MapInitEvent args)
    {
        var seat = SpawnAttachedTo(ent.Comp.SeatPrototype, new EntityCoordinates(ent, ent.Comp.SeatOffset));
        ent.Comp.Seat = seat;
        EnsureComp<DHAircraftSeatComponent>(seat).Aircraft = ent;

        // Фонарь кабины — поверх пилота, стекло полупрозрачное.
        ent.Comp.Canopy = SpawnAttachedTo(ent.Comp.CanopyPrototype, new EntityCoordinates(ent, Vector2.Zero));

        // Самолёт, поставленный на палубу (картой или вручную), а не выданный лифтом, — стоит, а не в ангаре.
        // Лифт, выдающий самолёт, сразу убирает его в ангар (Stow) после спавна.
        if (ent.Comp.State == DHAircraftState.Stowed && Transform(ent).GridUid != null)
        {
            ent.Comp.State = DHAircraftState.Parked;
            Dirty(ent);
        }
    }

    private void OnAircraftShutdown(Entity<DHAircraftComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.CockpitAudio = _audio.Stop(ent.Comp.CockpitAudio); // гул кабины не должен пережить самолёт
        if (ent.Comp.Seat is { } seat && !TerminatingOrDeleted(seat))
            QueueDel(seat);
        if (ent.Comp.Canopy is { } canopy && !TerminatingOrDeleted(canopy))
            QueueDel(canopy);
        RemoveShadow(ent);
    }

    private void OnStrapped(Entity<DHAircraftSeatComponent> ent, ref StrappedEvent args)
    {
        if (ent.Comp.Aircraft is not { } aircraft)
            return;

        var pilot = args.Buckle.Owner;
        var comp = EnsureComp<DHAircraftPilotComponent>(pilot);
        comp.Aircraft = aircraft;
        Dirty(pilot, comp);

        ent.Comp.ActionEntities.Clear();
        foreach (var action in ent.Comp.Actions)
        {
            if (_actions.AddAction(pilot, action, ent) is { } added)
                ent.Comp.ActionEntities.Add(added);
        }

        if (TryComp<DHAircraftComponent>(aircraft, out var plane))
        {
            // Пилот внутри — фонарь закрыт (план осады п. 16).
            plane.Occupied = true;
            Dirty(aircraft, plane);
            if (plane.Control)
                _mover.SetRelay(pilot, aircraft);
        }
    }

    private void OnUnstrapped(Entity<DHAircraftSeatComponent> ent, ref UnstrappedEvent args)
    {
        var pilot = args.Buckle.Owner;
        foreach (var action in ent.Comp.ActionEntities)
        {
            _actions.RemoveAction(pilot, action);
        }

        ent.Comp.ActionEntities.Clear();
        RemComp<DHAircraftPilotComponent>(pilot);
        RemComp<RelayInputMoverComponent>(pilot);
        RemComp<DHAirborneComponent>(pilot); // катапультировался — дальше уязвим, как все

        if (ent.Comp.Aircraft is { } aircraft)
        {
            _ui.CloseUi(aircraft, DHAircraftUiKey.Flight, pilot);
            _ui.CloseUi(aircraft, DHAircraftUiKey.Weapons, pilot);

            if (TryComp<DHAircraftComponent>(aircraft, out var occupied))
            {
                occupied.Occupied = false;
                Dirty(aircraft, occupied);
            }

            // Вылез на палубе — встаёт рядом с кабиной, а не внутри твёрдого фюзеляжа.
            if (TryComp<DHAircraftComponent>(aircraft, out var plane) &&
                plane.State is DHAircraftState.Parked or DHAircraftState.Stowed && Transform(aircraft).GridUid != null)
            {
                var (position, rotation) = _transform.GetWorldPositionRotation(aircraft);
                var side = rotation.RotateVec(new Vector2(0.85f, plane.SeatOffset.Y));
                _transform.SetWorldPosition(pilot, position + side);
            }
        }
    }

    /// <summary>В воздухе и на разгоне из кресла не выйти — только катапультироваться.</summary>
    private void OnUnstrapAttempt(Entity<DHAircraftSeatComponent> ent, ref UnstrapAttemptEvent args)
    {
        if (_forceUnbuckle || ent.Comp.Aircraft is not { } aircraft || !TryComp<DHAircraftComponent>(aircraft, out var comp))
            return;

        if (comp.State is DHAircraftState.Parked or DHAircraftState.Stowed)
            return;

        args.Cancelled = true;
        if (args.Popup && args.User is { } user)
            _popup.PopupEntity(Loc.GetString("dh-aircraft-cannot-unbuckle"), user, user);
    }

    private EntityUid? Pilot(DHAircraftComponent comp)
    {
        if (comp.Seat is not { } seat || !TryComp<StrapComponent>(seat, out var strap))
            return null;

        foreach (var buckled in strap.BuckledEntities)
        {
            return buckled;
        }

        return null;
    }

    private void Notify(Entity<DHAircraftComponent> ent, string message, bool warning = false)
    {
        if (Pilot(ent.Comp) is not { } pilot)
            return;

        _popup.PopupEntity(message, pilot, pilot, warning ? PopupType.LargeCaution : PopupType.Medium);
        if (warning)
            _audio.PlayEntity(ent.Comp.WarningSound, pilot, pilot);
    }

    #endregion

    #region Топливо, ремонт, ЛТЦ на палубе

    public float GetFuel(Entity<DHAircraftComponent> ent, out float max)
    {
        max = 0f;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out _, out var solution))
            return 0f;

        max = solution.MaxVolume.Float();
        var fuel = solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent).Float();
        // ПТБ на узлах подвески — тоже топливо.
        for (var i = 0; i < ent.Comp.Hardpoints.Count; i++)
        {
            if (ent.Comp.Hardpoints[i] != DHAircraftMunition.DropTank)
                continue;

            max += ent.Comp.DropTankCapacity;
            fuel += PodAmmo(ent.Comp, i);
        }

        return fuel;
    }

    /// <summary>Сжечь из ПТБ (сначала из них); false — в подвесных баках пусто.</summary>
    private bool BurnDropTanks(Entity<DHAircraftComponent> ent, float amount)
    {
        var comp = ent.Comp;
        var any = false;
        for (var i = 0; i < comp.Hardpoints.Count; i++)
        {
            if (comp.Hardpoints[i] == DHAircraftMunition.DropTank && PodAmmo(comp, i) > 0)
                any = true;
        }

        if (!any)
            return false;

        comp.DropTankBurnDebt += amount;
        while (comp.DropTankBurnDebt >= 1f)
        {
            var slot = -1;
            for (var i = 0; i < comp.Hardpoints.Count; i++)
            {
                if (comp.Hardpoints[i] == DHAircraftMunition.DropTank && PodAmmo(comp, i) > 0)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0)
                break;

            comp.DropTankBurnDebt -= 1f;
            SetPodAmmo(comp, slot, PodAmmo(comp, slot) - 1);
            Dirty(ent);
        }

        return true;
    }

    private bool BurnFuel(Entity<DHAircraftComponent> ent, float amount)
    {
        if (BurnDropTanks(ent, amount))
            return true;

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out var soln, out var solution))
            return false;

        if (solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent) <= FixedPoint2.Zero)
            return false;

        _solutions.RemoveReagent(soln.Value, ent.Comp.FuelReagent, FixedPoint2.New(amount));
        return solution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent) > FixedPoint2.Zero;
    }

    private void OnAircraftExamined(Entity<DHAircraftComponent> ent, ref ExaminedEvent args)
    {
        var fuel = GetFuel(ent, out var max);
        using (args.PushGroup(nameof(DHAircraftComponent)))
        {
            args.PushMarkup(Loc.GetString("dh-aircraft-examine",
                ("fuel", (int) fuel), ("max", (int) max),
                ("integrity", (int) ent.Comp.Integrity), ("maxIntegrity", (int) ent.Comp.MaxIntegrity),
                ("flares", ent.Comp.Flares), ("maxFlares", ent.Comp.MaxFlares)));
        }
    }

    private void OnAircraftInteractUsing(Entity<DHAircraftComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<DHAircraftFlareCassetteComponent>(args.Used, out var cassette))
        {
            args.Handled = true;
            if (!CheckParkedForLoad(ent, args.User))
                return;

            if (!HasModule(ent.Comp, DHAircraftModule.FlareDispenser))
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-flares-no-module"), ent, args.User);
                return;
            }

            if (ent.Comp.Flares >= ent.Comp.MaxFlares)
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-flares-full"), ent, args.User);
                return;
            }

            ent.Comp.Flares = Math.Min(ent.Comp.MaxFlares, ent.Comp.Flares + cassette.Flares);
            Dirty(ent);
            QueueDel(args.Used);
            _popup.PopupEntity(Loc.GetString("dh-aircraft-flares-loaded", ("flares", ent.Comp.Flares)), ent, args.User);
            return;
        }

        if (TryComp<DHAircraftCannonAmmoComponent>(args.Used, out var ammo))
        {
            args.Handled = true;
            if (!CheckParkedForLoad(ent, args.User))
                return;

            // Короб — в самый пустой пушечный контейнер.
            var pod = -1;
            for (var i = 0; i < ent.Comp.Hardpoints.Count; i++)
            {
                if (ent.Comp.Hardpoints[i] != DHAircraftMunition.CannonPod || PodAmmo(ent.Comp, i) >= ent.Comp.PodCapacity)
                    continue;

                if (pod < 0 || PodAmmo(ent.Comp, i) < PodAmmo(ent.Comp, pod))
                    pod = i;
            }

            if (pod < 0)
            {
                _popup.PopupEntity(Loc.GetString(ent.Comp.CannonPods == 0 ? "dh-aircraft-cannon-no-pod" : "dh-aircraft-cannon-full"),
                    ent, args.User);
                return;
            }

            SetPodAmmo(ent.Comp, pod, Math.Min(ent.Comp.PodCapacity, PodAmmo(ent.Comp, pod) + ammo.Rounds));
            Dirty(ent);
            QueueDel(args.Used);
            _popup.PopupEntity(Loc.GetString("dh-aircraft-cannon-loaded", ("slot", pod + 1), ("rounds", PodAmmo(ent.Comp, pod))),
                ent, args.User);
            return;
        }

        if (TryComp<DHAircraftModuleComponent>(args.Used, out var module))
        {
            args.Handled = true;
            if (!CheckParkedForLoad(ent, args.User))
                return;

            if (HasModule(ent.Comp, module.Kind))
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-module-already"), ent, args.User);
                return;
            }

            if (!ent.Comp.Modules.Contains(DHAircraftModule.None))
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-modules-full"), ent, args.User);
                return;
            }

            StartLoad(ent, args.User, args.Used);
            return;
        }

        if (HasComp<DHAircraftMunitionComponent>(args.Used))
        {
            args.Handled = true;
            if (!CheckParkedForLoad(ent, args.User))
                return;

            if (!ent.Comp.Hardpoints.Contains(DHAircraftMunition.None))
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-hardpoints-full"), ent, args.User);
                return;
            }

            // Штурмовику — только бреющее, тяжёлому истребителю — только высокоточное (решение автора 2026-12-03).
            if (TryComp<DHAircraftMunitionComponent>(args.Used, out var offered) && !MunitionAllowed(ent.Comp, offered.Kind))
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-munition-not-allowed",
                    ("munition", Loc.GetString("dh-aircraft-munition-name-" + offered.Kind.ToString().ToLowerInvariant()))),
                    ent, args.User);
                return;
            }

            StartLoad(ent, args.User, args.Used);
            return;
        }

        if (!_tool.HasQuality(args.Used, WeldingQuality) || ent.Comp.State != DHAircraftState.Parked)
            return;

        args.Handled = true;
        if (ent.Comp.Integrity >= ent.Comp.MaxIntegrity)
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-repair-full"), ent, args.User);
            return;
        }

        _tool.UseTool(args.Used, args.User, ent, 4f, WeldingQuality, new DHAircraftRepairDoAfterEvent(), fuel: 5);
    }

    /// <summary>Заряжать можно только стоящий на палубе самолёт — иначе подсказка, а не молчание.</summary>
    private bool CheckParkedForLoad(Entity<DHAircraftComponent> ent, EntityUid user)
    {
        if (ent.Comp.State == DHAircraftState.Parked)
            return true;

        _popup.PopupEntity(Loc.GetString("dh-aircraft-load-not-parked"), ent, user);
        return false;
    }

    private void StartLoad(Entity<DHAircraftComponent> ent, EntityUid user, EntityUid used)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.LoadTime, new DHAircraftLoadDoAfterEvent(),
            ent.Owner, ent.Owner, used)
        {
            BreakOnMove = true,
            NeedHand = true,
        }.AllowPowerLoader(EntityManager));
    }

    public static bool MunitionAllowed(DHAircraftComponent comp, DHAircraftMunition kind)
    {
        return comp.AllowedMunitions.Count == 0 || comp.AllowedMunitions.Contains(kind);
    }

    public static bool HasModule(DHAircraftComponent comp, DHAircraftModule module)
    {
        return comp.Modules.Contains(module);
    }

    private static int PodAmmo(DHAircraftComponent comp, int slot)
    {
        return slot >= 0 && slot < comp.HardpointAmmo.Count ? comp.HardpointAmmo[slot] : 0;
    }

    private static void SetPodAmmo(DHAircraftComponent comp, int slot, int rounds)
    {
        while (comp.HardpointAmmo.Count < comp.Hardpoints.Count)
        {
            comp.HardpointAmmo.Add(0);
        }

        comp.HardpointAmmo[slot] = Math.Max(0, rounds);
    }

    private void OnRepairDoAfter(Entity<DHAircraftComponent> ent, ref DHAircraftRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Integrity = Math.Min(ent.Comp.MaxIntegrity, ent.Comp.Integrity + ent.Comp.RepairAmount);
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("dh-aircraft-repaired", ("integrity", (int) ent.Comp.Integrity)), ent, args.User);
    }

    private void OnLoadDoAfter(Entity<DHAircraftComponent> ent, ref DHAircraftLoadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used || ent.Comp.State != DHAircraftState.Parked)
            return;

        if (TryComp<DHAircraftModuleComponent>(used, out var module))
        {
            var bay = ent.Comp.Modules.IndexOf(DHAircraftModule.None);
            if (bay < 0 || HasModule(ent.Comp, module.Kind))
                return;

            args.Handled = true;
            ent.Comp.Modules[bay] = module.Kind;
            if (module.Kind == DHAircraftModule.FlareDispenser)
                ent.Comp.Flares = Math.Min(ent.Comp.MaxFlares, module.Flares);

            Dirty(ent);
            QueueDel(used);
            _popup.PopupEntity(Loc.GetString("dh-aircraft-module-installed", ("bay", bay + 1),
                ("module", Loc.GetString("dh-aircraft-module-" + module.Kind.ToString().ToLowerInvariant()))), ent, args.User);
            return;
        }

        if (!TryComp<DHAircraftMunitionComponent>(used, out var munition) || !MunitionAllowed(ent.Comp, munition.Kind))
            return;

        var slot = ent.Comp.Hardpoints.IndexOf(DHAircraftMunition.None);
        if (slot < 0)
            return;

        args.Handled = true;
        ent.Comp.Hardpoints[slot] = munition.Kind;
        SetPodAmmo(ent.Comp, slot, munition.Kind switch
        {
            DHAircraftMunition.CannonPod => Math.Min(ent.Comp.PodCapacity, munition.Rounds),
            DHAircraftMunition.DropTank => Math.Min(ent.Comp.DropTankCapacity, munition.Rounds),
            DHAircraftMunition.JammerPod => Math.Min(ent.Comp.JammerPodCharges, munition.Rounds),
            _ => 0,
        });
        Dirty(ent);
        QueueDel(used);
        _popup.PopupEntity(Loc.GetString("dh-aircraft-munition-loaded", ("slot", slot + 1)), ent, args.User);
    }

    /// <summary>Снять с узла подвески то, что на нём висит (на палубе): боеприпас или пушечный контейнер с остатком снарядов.</summary>
    private void Unload(Entity<DHAircraftComponent> ent, int slot, EntityUid user)
    {
        if (ent.Comp.State != DHAircraftState.Parked || slot < 0 || slot >= ent.Comp.Hardpoints.Count)
            return;

        var kind = ent.Comp.Hardpoints[slot];
        if (kind == DHAircraftMunition.None || !ent.Comp.MunitionPrototypes.TryGetValue(kind, out var proto))
            return;

        // Снимают только погрузчиком: груз сразу в клешни.
        if (!_powerLoader.TryGetFreeLoaderNear(user, ent, out var loader))
            return;

        var item = Spawn(proto, Transform(loader).Coordinates);
        if (!_powerLoader.TryHold(loader, item))
        {
            Del(item);
            return;
        }

        if (TryComp<DHAircraftMunitionComponent>(item, out var munition))
            munition.Rounds = kind is DHAircraftMunition.CannonPod or DHAircraftMunition.DropTank or DHAircraftMunition.JammerPod
                ? PodAmmo(ent.Comp, slot)
                : munition.Rounds;

        ent.Comp.Hardpoints[slot] = DHAircraftMunition.None;
        ent.Comp.SelectedHardpoints.Remove(slot);
        SetPodAmmo(ent.Comp, slot, 0);
        if (ent.Comp.CannonOn && ent.Comp.CannonPods == 0)
            ent.Comp.CannonOn = false;

        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("dh-aircraft-munition-unloaded", ("slot", slot + 1)), ent, user);
        UpdateUi(ent);
    }

    /// <summary>Снять модуль спецсистемы из отсека (на палубе). Блок ЛТЦ уносит с собой оставшиеся патроны.</summary>
    private void RemoveModule(Entity<DHAircraftComponent> ent, int bay, EntityUid user)
    {
        if (ent.Comp.State != DHAircraftState.Parked || bay < 0 || bay >= ent.Comp.Modules.Count)
            return;

        var kind = ent.Comp.Modules[bay];
        if (kind == DHAircraftModule.None || !ent.Comp.ModulePrototypes.TryGetValue(kind, out var proto))
            return;

        if (!_powerLoader.TryGetFreeLoaderNear(user, ent, out var loader))
            return;

        var item = Spawn(proto, Transform(loader).Coordinates);
        if (!_powerLoader.TryHold(loader, item))
        {
            Del(item);
            return;
        }

        if (kind == DHAircraftModule.FlareDispenser)
        {
            if (TryComp<DHAircraftModuleComponent>(item, out var module))
                module.Flares = ent.Comp.Flares;

            ent.Comp.Flares = 0;
        }

        if (kind == DHAircraftModule.Radar)
        {
            ent.Comp.Signatures.Clear();
            ent.Comp.SignatureSources.Clear();
        }

        ent.Comp.Modules[bay] = DHAircraftModule.None;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("dh-aircraft-module-removed", ("bay", bay + 1)), ent, user);
        UpdateUi(ent);
    }

    /// <summary>Заправка из бака с горючим поблизости (бак подкатывают к самолёту).</summary>
    private void OnAircraftVerbs(Entity<DHAircraftComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || ent.Comp.State != DHAircraftState.Parked)
            return;

        var user = args.User;
        if (args.CanAccess)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-aircraft-verb-refuel"),
                Act = () => Refuel(ent, user),
            });
        }

        // Боеприпасы и модули снимают только из погрузчика (он достаёт до самолёта дальше, чем рука).
        if (!_powerLoader.TryGetLoader(user, out _))
            return;

        for (var i = 0; i < ent.Comp.Hardpoints.Count; i++)
        {
            var kind = ent.Comp.Hardpoints[i];
            if (kind == DHAircraftMunition.None)
                continue;

            var slot = i;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-aircraft-verb-unload", ("slot", slot + 1),
                    ("munition", Loc.GetString("dh-aircraft-munition-" + kind.ToString().ToLowerInvariant()))),
                Priority = -1 - slot,
                Act = () => Unload(ent, slot, user),
            });
        }

        for (var i = 0; i < ent.Comp.Modules.Count; i++)
        {
            var kind = ent.Comp.Modules[i];
            if (kind == DHAircraftModule.None)
                continue;

            var bay = i;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-aircraft-verb-remove-module", ("bay", bay + 1),
                    ("module", Loc.GetString("dh-aircraft-module-" + kind.ToString().ToLowerInvariant()))),
                Priority = -10 - bay,
                Act = () => RemoveModule(ent, bay, user),
            });
        }
    }

    private void Refuel(Entity<DHAircraftComponent> ent, EntityUid user)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.FuelSolution, out var target, out var targetSolution))
            return;

        var space = targetSolution.AvailableVolume;
        var tankSpace = 0;
        for (var i = 0; i < ent.Comp.Hardpoints.Count; i++)
        {
            if (ent.Comp.Hardpoints[i] == DHAircraftMunition.DropTank)
                tankSpace += ent.Comp.DropTankCapacity - PodAmmo(ent.Comp, i);
        }

        if (space <= FixedPoint2.Zero && tankSpace <= 0)
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-refuel-full"), ent, user);
            return;
        }

        foreach (var tank in _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 3f))
        {
            if (tank == ent.Owner || !HasComp<ReagentTankComponent>(tank) ||
                !_solutions.TryGetSolution(tank, "tank", out var source, out var sourceSolution))
            {
                continue;
            }

            var available = sourceSolution.GetTotalPrototypeQuantity(ent.Comp.FuelReagent);
            if (available <= FixedPoint2.Zero)
                continue;

            var amount = FixedPoint2.Min(available, space + tankSpace);
            _solutions.RemoveReagent(source.Value, ent.Comp.FuelReagent, amount);
            var toMain = FixedPoint2.Min(amount, space);
            if (toMain > FixedPoint2.Zero)
                _solutions.TryAddReagent(target.Value, ent.Comp.FuelReagent, toMain, out _);

            // Остаток — в ПТБ на узлах подвески.
            var rest = (int) (amount - toMain).Float();
            for (var i = 0; i < ent.Comp.Hardpoints.Count && rest > 0; i++)
            {
                if (ent.Comp.Hardpoints[i] != DHAircraftMunition.DropTank)
                    continue;

                var add = Math.Min(rest, ent.Comp.DropTankCapacity - PodAmmo(ent.Comp, i));
                SetPodAmmo(ent.Comp, i, PodAmmo(ent.Comp, i) + add);
                rest -= add;
            }

            Dirty(ent);
            _popup.PopupEntity(Loc.GetString("dh-aircraft-refueled", ("amount", (int) amount.Float())), ent, user);
            return;
        }

        _popup.PopupEntity(Loc.GetString("dh-aircraft-refuel-no-tank"), ent, user);
    }

    #endregion

    #region Лифт

    private void OnLiftMapInit(Entity<DHAircraftLiftComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Hangar.Count == 0 && ent.Comp.StartingAircraft == null)
            return;

        SpawnHangar(ent);
        SetLiftMode(ent, DHAircraftLiftMode.Lowered);
    }

    /// <summary>
    /// Ангар лифта (решение автора 2026-12-03): по машине каждого типа из <see cref="DHAircraftLiftComponent.Hangar"/>
    /// (или одна стартовая) — сразу в ангар. Поднимается та, что выбрана на компьютере лифта.
    /// </summary>
    private void SpawnHangar(Entity<DHAircraftLiftComponent> ent)
    {
        ent.Comp.StartingSpawned = true;
        var protos = ent.Comp.Hangar.Count > 0
            ? ent.Comp.Hangar
            : ent.Comp.StartingAircraft is { } starting ? new List<EntProtoId> { starting } : new List<EntProtoId>();

        foreach (var proto in protos)
        {
            SpawnStarting(ent, proto);
        }

        if (ent.Comp.Fleet.Count > 0)
            ent.Comp.Aircraft = ent.Comp.Fleet[0];
    }

    /// <summary>Выдать лифту самолёт — сразу в ангар.</summary>
    private void SpawnStarting(Entity<DHAircraftLiftComponent> ent, EntProtoId proto)
    {
        ent.Comp.StartingSpawned = true;
        var aircraft = Spawn(proto, Transform(ent).Coordinates);
        if (!TryComp<DHAircraftComponent>(aircraft, out var comp))
        {
            Del(aircraft);
            return;
        }

        comp.Lift = ent;
        ent.Comp.Aircraft = aircraft;
        if (!ent.Comp.Fleet.Contains(aircraft))
            ent.Comp.Fleet.Add(aircraft);
        Stow((aircraft, comp));
    }

    /// <summary>Машины лифта, которые ещё существуют (сбитые — уже нет).</summary>
    public List<Entity<DHAircraftComponent>> Fleet(Entity<DHAircraftLiftComponent> ent)
    {
        var result = new List<Entity<DHAircraftComponent>>();
        ent.Comp.Fleet.RemoveAll(uid => TerminatingOrDeleted(uid));
        if (ent.Comp.Aircraft is { } current && !TerminatingOrDeleted(current) && !ent.Comp.Fleet.Contains(current))
            ent.Comp.Fleet.Add(current);

        foreach (var uid in ent.Comp.Fleet)
        {
            if (TryComp<DHAircraftComponent>(uid, out var comp))
                result.Add((uid, comp));
        }

        return result;
    }

    /// <summary>Машина лифта на палубе или в воздухе: пока она не в ангаре, другую не поднять (в воздухе — одна).</summary>
    public EntityUid? FleetOut(Entity<DHAircraftLiftComponent> ent)
    {
        foreach (var aircraft in Fleet(ent))
        {
            if (aircraft.Comp.State != DHAircraftState.Stowed)
                return aircraft;
        }

        return null;
    }

    /// <summary>Стоящий на лифте самолёт (не в полёте).</summary>
    private Entity<DHAircraftComponent>? ParkedOnLift(EntityUid lift)
    {
        foreach (var aircraft in _lookup.GetEntitiesInRange<DHAircraftComponent>(Transform(lift).Coordinates, 0.75f))
        {
            if (aircraft.Comp.State == DHAircraftState.Parked && OnLift(aircraft, lift))
                return aircraft;
        }

        return null;
    }

    /// <summary>
    /// Сверить лифт с тем, что на нём стоит: самолёт, поставленный на опущенный лифт вручную или севший мимо учёта,
    /// лифт «принимает» — считается поднятым, его можно опустить и прицепить к катапульте.
    /// </summary>
    private void SyncLift(Entity<DHAircraftLiftComponent> ent)
    {
        if (ent.Comp.Mode != DHAircraftLiftMode.Lowered || ParkedOnLift(ent) is not { } parked)
            return;

        // Свой самолёт этого лифта уже в ангаре — второй на лифт не берём.
        if (ent.Comp.Aircraft is { } own && own != parked.Owner && Exists(own))
            return;

        ent.Comp.Aircraft = parked;
        parked.Comp.Lift = ent;
        Dirty(parked);
        SetLiftMode(ent, DHAircraftLiftMode.Raised);
    }

    private void Stow(Entity<DHAircraftComponent?> aircraft)
    {
        _transform.DetachEntity(aircraft, Transform(aircraft));
        if (Resolve(aircraft, ref aircraft.Comp, false))
        {
            aircraft.Comp.State = DHAircraftState.Stowed;
            aircraft.Comp.Hooked = false;
            Dirty(aircraft.Owner, aircraft.Comp);
        }
    }

    private void SetLiftMode(Entity<DHAircraftLiftComponent> ent, DHAircraftLiftMode mode)
    {
        ent.Comp.Mode = mode;
        Dirty(ent);
        _appearance.SetData(ent, DHAircraftLiftVisuals.Mode, mode);
    }

    private void OnLiftExamined(Entity<DHAircraftLiftComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("dh-aircraft-lift-examine-" + ent.Comp.Mode.ToString().ToLowerInvariant()));
    }

    private void OnLiftVerbs(Entity<DHAircraftLiftComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        SyncLift(ent);
        var user = args.User;
        if (ent.Comp.Mode == DHAircraftLiftMode.Lowered)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-aircraft-lift-verb-raise"),
                Act = () => TryRaise(ent, user),
            });
        }
        else if (ent.Comp.Mode == DHAircraftLiftMode.Raised)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("dh-aircraft-lift-verb-lower"),
                Act = () => TryLower(ent, user),
            });
        }
    }

    private void TryRaise(Entity<DHAircraftLiftComponent> ent, EntityUid user, EntityUid? choice = null)
    {
        if (ent.Comp.Mode != DHAircraftLiftMode.Lowered)
            return;

        // Лифт поставлен без инициализации карты (маппинг, спавн на паузе) — ангар выдаётся сейчас.
        if ((ent.Comp.Aircraft is not { } existing || !Exists(existing)) && !ent.Comp.StartingSpawned)
            SpawnHangar(ent);

        // В воздухе (и на палубе) — одна машина: пока другая не в ангаре, выбрать нельзя.
        if (choice is { } chosen && chosen != ent.Comp.Aircraft)
        {
            if (FleetOut(ent) is { } outside && outside != chosen)
            {
                _popup.PopupEntity(Loc.GetString("dh-aircraft-lift-one-out", ("aircraft", Name(outside))), ent, user);
                return;
            }

            if (!ent.Comp.Fleet.Contains(chosen))
                return;

            ent.Comp.Aircraft = chosen;
        }

        if (ent.Comp.Aircraft is not { } aircraft || !Exists(aircraft) ||
            !TryComp<DHAircraftComponent>(aircraft, out var comp))
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-lift-empty"), ent, user);
            return;
        }

        // Машина закрыта древом командования (истребители — узлами ветки «Авиация»).
        if (MetaData(aircraft).EntityPrototype is { } aircraftProto && _commandPoints.EquipmentNode(aircraftProto.ID) is { } node)
        {
            _popup.PopupEntity(Loc.GetString("dh-equipment-locked", ("node", Loc.GetString(node.Name))), ent, user);
            return;
        }

        // Поднять можно только самолёт, который в ангаре (не в полёте и не на палубе).
        if (comp.State != DHAircraftState.Stowed)
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-lift-not-stowed"), ent, user);
            return;
        }

        SetLiftMode(ent, DHAircraftLiftMode.Raising);
        ent.Comp.MoveEnd = _timing.CurTime + ent.Comp.MoveTime;
        _audio.PlayPvs(ent.Comp.MoveSound, ent);
    }

    private void TryLower(Entity<DHAircraftLiftComponent> ent, EntityUid user)
    {
        if (ent.Comp.Mode != DHAircraftLiftMode.Raised)
            return;

        if (ent.Comp.Aircraft is not { } aircraft || !TryComp<DHAircraftComponent>(aircraft, out var comp) ||
            comp.State != DHAircraftState.Parked || !OnLift((aircraft, comp), ent))
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-lift-not-parked"), ent, user);
            return;
        }

        if (Pilot(comp) != null)
        {
            _popup.PopupEntity(Loc.GetString("dh-aircraft-lift-occupied"), ent, user);
            return;
        }

        SetLiftMode(ent, DHAircraftLiftMode.Lowering);
        ent.Comp.MoveEnd = _timing.CurTime + ent.Comp.MoveTime;
        _audio.PlayPvs(ent.Comp.MoveSound, ent);
    }

    private bool OnLift(Entity<DHAircraftComponent> aircraft, EntityUid lift)
    {
        var a = Transform(aircraft);
        var l = Transform(lift);
        return a.ParentUid == l.ParentUid && Vector2.Distance(a.LocalPosition, l.LocalPosition) < 1f;
    }

    private void UpdateLift(Entity<DHAircraftLiftComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.MoveEnd)
            return;

        switch (ent.Comp.Mode)
        {
            case DHAircraftLiftMode.Raising:
                SetLiftMode(ent, DHAircraftLiftMode.Raised);
                if (ent.Comp.Aircraft is { } aircraft && TryComp<DHAircraftComponent>(aircraft, out var comp))
                    Park((aircraft, comp), ent);
                break;
            case DHAircraftLiftMode.Lowering:
                SetLiftMode(ent, DHAircraftLiftMode.Lowered);
                if (ent.Comp.Aircraft is { } lowered)
                    Stow(lowered);
                break;
        }
    }

    /// <summary>Поставить самолёт на лифт носом по ВПП.</summary>
    private void Park(Entity<DHAircraftComponent> ent, EntityUid lift)
    {
        var liftXform = Transform(lift);
        _transform.SetCoordinates(ent, new EntityCoordinates(liftXform.ParentUid, liftXform.LocalPosition));
        _transform.SetLocalRotation(ent, liftXform.LocalRotation);
        _physics.SetCanCollide(ent, true);
        ent.Comp.State = DHAircraftState.Parked;
        ent.Comp.Hooked = false;
        ent.Comp.Control = false;
        Dirty(ent);
        if (Pilot(ent.Comp) is { } pilot)
            RemComp<RelayInputMoverComponent>(pilot);
    }

    #endregion

    #region Интерфейс полёта и способности

    private void OnFlightAction(Entity<DHAircraftPilotComponent> ent, ref DHAircraftFlightActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ui.TryToggleUi(ent.Comp.Aircraft, DHAircraftUiKey.Flight, ent);
        if (TryComp<DHAircraftComponent>(ent.Comp.Aircraft, out var aircraft))
            UpdateUi((ent.Comp.Aircraft, aircraft));
    }

    /// <summary>Кнопка «Вооружение» в интерфейсе полёта: открыть (или закрыть) управление вооружением.</summary>
    private void OnOpenWeapons(Entity<DHAircraftComponent> ent, ref DHAircraftOpenWeaponsMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        _ui.TryToggleUi(ent.Owner, DHAircraftUiKey.Weapons, args.Actor);
        UpdateUi(ent);
    }

    private void OnControlMessage(Entity<DHAircraftComponent> ent, ref DHAircraftControlMessage args)
    {
        if (IsPilot(ent, args.Actor))
            SetControl(ent, args.Control);
    }

    private void SetControl(Entity<DHAircraftComponent> ent, bool control)
    {
        ent.Comp.Control = control;
        Dirty(ent);
        if (Pilot(ent.Comp) is { } pilot)
        {
            if (control)
                _mover.SetRelay(pilot, ent);
            else
                RemComp<RelayInputMoverComponent>(pilot);

            _popup.PopupEntity(Loc.GetString(control ? "dh-aircraft-control-on" : "dh-aircraft-control-off"), pilot, pilot);
        }

        UpdateUi(ent);
    }

    private bool IsPilot(Entity<DHAircraftComponent> ent, EntityUid user)
    {
        return Pilot(ent.Comp) == user;
    }

    private void OnSpeedMessage(Entity<DHAircraftComponent> ent, ref DHAircraftSpeedMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        ent.Comp.Speed = Math.Clamp(args.Speed, 0f, 1f);
        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnHookMessage(Entity<DHAircraftComponent> ent, ref DHAircraftHookMessage args)
    {
        if (!IsPilot(ent, args.Actor) || ent.Comp.State != DHAircraftState.Parked)
            return;

        // Самолёт поставлен на лифт мимо учёта (вручную) — лифт принимает его.
        if (args.Hook)
        {
            foreach (var nearLift in _lookup.GetEntitiesInRange<DHAircraftLiftComponent>(Transform(ent).Coordinates, 0.75f))
            {
                SyncLift(nearLift);
            }
        }

        if (args.Hook && (ent.Comp.Lift is not { } lift || !TryComp<DHAircraftLiftComponent>(lift, out var liftComp) ||
                          liftComp.Mode != DHAircraftLiftMode.Raised || !OnLift(ent, lift)))
        {
            Notify(ent, Loc.GetString("dh-aircraft-blocker-lift"));
            return;
        }

        ent.Comp.Hooked = args.Hook;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.HookSound, ent);
        Notify(ent, Loc.GetString(args.Hook ? "dh-aircraft-hooked" : "dh-aircraft-unhooked"));
        UpdateUi(ent);
    }

    /// <summary>Почему катапульта не выпустит самолёт (ключ локализации) или null.</summary>
    private string? LaunchBlocker(Entity<DHAircraftComponent> ent)
    {
        if (ent.Comp.State != DHAircraftState.Parked)
            return "dh-aircraft-blocker-state";
        if (!ent.Comp.Hooked)
            return "dh-aircraft-blocker-hook";
        if (GetFuel(ent, out _) < ent.Comp.TakeoffFuel)
            return "dh-aircraft-blocker-fuel";
        if (ent.Comp.Integrity < MinLaunchIntegrity)
            return "dh-aircraft-blocker-damage";
        // Палубы авианосца — отдельные карты над картой корпуса: атмосфера или (для тяжёлого) космос системы.
        var baseMap = _carrierDecks.BaseMap(Transform(ent).MapUid);
        if (HasComp<DHPlanetAtmosphereMapComponent>(baseMap))
            return null;
        if (ent.Comp.CanSpace && HasComp<DHStarSystemMapComponent>(baseMap))
            return null;
        return "dh-aircraft-blocker-orbit";
    }

    private void OnLaunchMessage(Entity<DHAircraftComponent> ent, ref DHAircraftLaunchMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        if (LaunchBlocker(ent) is { } blocker)
        {
            Notify(ent, Loc.GetString(blocker));
            return;
        }

        var xform = Transform(ent);
        var direction = xform.LocalRotation.RotateVec(Vector2.UnitY);
        var length = TryComp<DHAircraftLiftComponent>(ent.Comp.Lift, out var lift) ? lift.RunwayLength : 50f;
        ent.Comp.PathStart = xform.LocalPosition;
        ent.Comp.PathEnd = xform.LocalPosition + direction * length;
        ent.Comp.Progress = 0f;
        ent.Comp.Hooked = false;
        ent.Comp.State = DHAircraftState.Launching;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.LaunchSound, ent);
        UpdateUi(ent);
    }

    private void OnReturnMessage(Entity<DHAircraftComponent> ent, ref DHAircraftReturnMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        if (ent.Comp.State is DHAircraftState.Airborne or DHAircraftState.Space)
        {
            if (ApproachPoint(ent) == null)
            {
                Notify(ent, Loc.GetString("dh-aircraft-no-carrier"));
                return;
            }

            ent.Comp.State = DHAircraftState.Returning;
            Notify(ent, Loc.GetString("dh-aircraft-returning"));
        }
        else if (ent.Comp.State == DHAircraftState.Returning)
        {
            ent.Comp.State = CruiseStateForMap(Transform(ent).MapUid);
            Notify(ent, Loc.GetString("dh-aircraft-return-cancelled"));
        }

        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnFlaresMessage(Entity<DHAircraftComponent> ent, ref DHAircraftFlaresMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        var aircraft = ent.Comp;
        var plane = ent;
        if (aircraft.State is not (DHAircraftState.Airborne or DHAircraftState.Returning or DHAircraftState.Pass
                or DHAircraftState.Space))
        {
            Notify(plane, Loc.GetString("dh-aircraft-flares-ground"));
            return;
        }

        if (!HasModule(aircraft, DHAircraftModule.FlareDispenser))
        {
            Notify(plane, Loc.GetString("dh-aircraft-flares-no-module"), true);
            return;
        }

        if (aircraft.Flares <= 0)
        {
            Notify(plane, Loc.GetString("dh-aircraft-flares-empty"), true);
            return;
        }

        var now = _timing.CurTime;
        // Не чаще раза в 2 с (как была задержка у способности): двойной клик не тратит две кассеты.
        if (now < aircraft.FlaresUntil - aircraft.FlareDuration + TimeSpan.FromSeconds(2))
            return;

        aircraft.Flares--;
        aircraft.FlaresUntil = now + aircraft.FlareDuration;
        Dirty(ent);
        _audio.PlayPvs(aircraft.FlareSound, ent);
        SpawnFlareEffects(ent);
        Notify(plane, Loc.GetString("dh-aircraft-flares-fired", ("left", aircraft.Flares)));
        UpdateUi(plane);
    }

    private void OnEjectAction(Entity<DHAircraftPilotComponent> ent, ref DHAircraftEjectActionEvent args)
    {
        if (args.Handled || !TryComp<DHAircraftComponent>(ent.Comp.Aircraft, out var aircraft))
            return;

        args.Handled = true;
        if (aircraft.State is DHAircraftState.Airborne or DHAircraftState.Returning or DHAircraftState.Pass
            or DHAircraftState.Space)
            Crash((ent.Comp.Aircraft, aircraft), ejected: true);
        else
            StartExit((ent.Comp.Aircraft, aircraft), ent); // на палубе — просто вылезти (по таймеру)
    }

    private void UpdateUi(Entity<DHAircraftComponent> ent)
    {
        var flight = _ui.IsUiOpen(ent.Owner, DHAircraftUiKey.Flight);
        var weapons = _ui.IsUiOpen(ent.Owner, DHAircraftUiKey.Weapons);
        if (!flight && !weapons)
            return;

        var fuel = GetFuel(ent, out var max);
        var blocker = LaunchBlocker(ent);
        var airborne = ent.Comp.State is DHAircraftState.Airborne or DHAircraftState.Returning or DHAircraftState.Pass
            or DHAircraftState.Space;
        var passBlocker = PassBlocker(ent);
        var climbBlocker = ClimbBlocker(ent);
        var descendBlocker = DescendBlocker(ent);
        var xform = Transform(ent);
        var state = new DHAircraftBuiState
        {
            State = ent.Comp.State,
            Fuel = fuel,
            FuelMax = max,
            TakeoffFuel = ent.Comp.TakeoffFuel,
            Speed = ent.Comp.Speed,
            Integrity = ent.Comp.Integrity,
            MaxIntegrity = ent.Comp.MaxIntegrity,
            Flares = ent.Comp.Flares,
            MaxFlares = ent.Comp.MaxFlares,
            FlaresActive = _timing.CurTime < ent.Comp.FlaresUntil,
            Hooked = ent.Comp.Hooked,
            Control = ent.Comp.Control,
            CanLaunch = blocker == null,
            LaunchBlocker = blocker,
            Position = airborne ? _transform.GetWorldPosition(xform) : null,
            HeadingDegrees = (float) ent.Comp.Heading.Degrees,
            Map = MapState(ent),
            PassStart = ent.Comp.PassStart,
            PassEnd = ent.Comp.PassEnd,
            CanPass = passBlocker == null,
            PassBlocker = passBlocker,
            Altitude = ent.Comp.Altitude,
            CannonAmmo = ent.Comp.CannonAmmo,
            MaxCannonAmmo = ent.Comp.CannonPods * ent.Comp.PodCapacity,
            CannonOn = ent.Comp.CannonOn,
            Hardpoints = new List<DHAircraftMunition>(ent.Comp.Hardpoints),
            HardpointAmmo = new List<int>(ent.Comp.HardpointAmmo),
            Modules = new List<DHAircraftModule>(ent.Comp.Modules),
            SelectedHardpoints = new List<int>(ent.Comp.SelectedHardpoints),
            TargetPoint = ent.Comp.TargetPoint,
            TargetLabel = ent.Comp.TargetLabel,
            TargetLocked = ent.Comp.TargetEntity != null || ent.Comp.TargetIsMark,
            TargetInfantry = ent.Comp.TargetIsInfantry,
            LaunchRange = ent.Comp.LaunchRange,
            Signatures = new List<DHAircraftSignature>(ent.Comp.Signatures),
            CanSpace = ent.Comp.CanSpace,
            InSpace = IsSpaceborne(ent),
            CanClimb = climbBlocker == null,
            ClimbBlocker = climbBlocker,
            CanDescend = descendBlocker == null,
            DescendBlocker = descendBlocker,
        };

        // Оба окна читают одно состояние: каждое берёт своё.
        if (flight)
            _ui.SetUiState(ent.Owner, DHAircraftUiKey.Flight, state);
        if (weapons)
            _ui.SetUiState(ent.Owner, DHAircraftUiKey.Weapons, state);
    }

    private void OnTerrainRequest(Entity<DHAircraftComponent> ent, ref DHTacticalMapRequestMessage args)
    {
        var surface = SurfaceUnderCraft(ent) ?? _tacmap.GetSurfaceMap();
        if (surface is { } map && TryComp<ActorComponent>(args.Actor, out var actor))
            _tacmap.SendTerrain(map, actor.PlayerSession);
    }

    private DHOverwatchState? MapState(Entity<DHAircraftComponent>? craft = null)
    {
        var surface = craft is { } ent
            ? SurfaceUnderCraft(ent) ?? _tacmap.GetSurfaceMap()
            : _tacmap.GetSurfaceMap();
        if (surface is not { } map)
            return null;

        return new DHOverwatchState(DHAssaultFaction.Empire, new List<DHOverwatchEntry>(), new Dictionary<NetEntity, NetEntity>(),
            GetNetEntity(map), _tacmap.TerrainVersion(map), _tacmap.Markers(DHAssaultFaction.Empire, map));
    }

    /// <summary>
    /// Сектор под штурмовиком (когда есть <see cref="DHSectorMapComponent"/> на карте);
    /// иначе центр ops-решётки — MilitaryBase (stub до atmo-per-cell).
    /// </summary>
    private string? ActiveSectorId(Entity<DHAircraftComponent> ent)
    {
        var map = Transform(ent).MapUid;
        if (map != null && TryComp<DHSectorMapComponent>(map.Value, out var sector) &&
            !string.IsNullOrEmpty(sector.Sector))
            return sector.Sector;

        // Атмосфера / hover над поверхностью: пока один слой — центральная ячейка.
        if (map != null &&
            (HasComp<DHPlanetAtmosphereMapComponent>(map.Value) || HasComp<DHPlanetSurfaceMapComponent>(map.Value)))
            return DHSiegeOpsLattice.CenterSectorId;

        return null;
    }

    #endregion

    #region Полёт

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var lifts = EntityQueryEnumerator<DHAircraftLiftComponent>();
        while (lifts.MoveNext(out var uid, out var lift))
        {
            if (lift.Mode is DHAircraftLiftMode.Raising or DHAircraftLiftMode.Lowering)
                UpdateLift((uid, lift), now);
        }

        UpdateBombs(now);
        UpdateStrikes(now);
        UpdateManpads(now);
        UpdateAirborne();

        var refreshUi = now >= _nextUi;
        if (refreshUi)
            _nextUi = now + UiInterval;
        if (refreshUi)
            UpdateLiftConsoles();

        var query = EntityQueryEnumerator<DHAircraftComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);
            switch (comp.State)
            {
                case DHAircraftState.Launching:
                    UpdateLaunch(ent, frameTime);
                    break;
                case DHAircraftState.Airborne:
                case DHAircraftState.Returning:
                case DHAircraftState.Space:
                    UpdateFlight(ent, frameTime, now);
                    break;
                case DHAircraftState.Landing:
                    UpdateLanding(ent, frameTime);
                    break;
                case DHAircraftState.Pass:
                    UpdatePass(ent, frameTime, now);
                    break;
            }

            if (TerminatingOrDeleted(uid))
                continue;

            if (comp.PassShadow != null && comp.State != DHAircraftState.Pass)
                RemoveShadow(ent);

            if (comp.State is DHAircraftState.Airborne or DHAircraftState.Returning or DHAircraftState.Pass)
            {
                UpdateRadar(ent, now);
                UpdateReconPod(ent, now);
            }

            if (refreshUi)
                UpdateUi(ent);
        }
    }

    private void UpdateLaunch(Entity<DHAircraftComponent> ent, float frameTime)
    {
        ent.Comp.Progress = Math.Min(1f, ent.Comp.Progress + frameTime / ent.Comp.LaunchTime);
        var t = ent.Comp.Progress * ent.Comp.Progress; // разгон
        var xform = Transform(ent);
        _transform.SetLocalPosition(ent, Vector2.Lerp(ent.Comp.PathStart, ent.Comp.PathEnd, t), xform);
        RunOver(ent);

        if (ent.Comp.Progress < 1f)
            return;

        // Конец ВПП: с полётной палубы — на карту корпуса (атмосфера или звёздная система).
        if (_carrierDecks.BaseMap(xform.MapUid) is not { } map)
            return;

        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        _transform.SetCoordinates(ent, new EntityCoordinates(map, position));
        _transform.SetWorldRotation(ent, rotation);
        _physics.SetCanCollide(ent, false);
        ent.Comp.Heading = rotation;
        var intoSpace = HasComp<DHStarSystemMapComponent>(map);
        ent.Comp.State = intoSpace ? DHAircraftState.Space : DHAircraftState.Airborne;
        if (intoSpace && _celestial.TryGetSystem(map, out var system, out var origin))
        {
            ent.Comp.SpaceSystem = system.ID;
            // Ближайшее посадочное тело — запасной ориентир для спуска.
            DHCelestialBody? nearest = null;
            var best = float.MaxValue;
            foreach (var body in system.Bodies)
            {
                if (!body.Landable)
                    continue;
                var alt = Vector2.Distance(position - origin, body.Position) - body.Radius;
                if (alt >= best)
                    continue;
                best = alt;
                nearest = body;
            }

            if (nearest != null)
                ent.Comp.SpaceBody = nearest.Id;
        }

        Dirty(ent);
        SetControl(ent, true);
        Notify(ent, Loc.GetString(intoSpace ? "dh-aircraft-spaceborne" : "dh-aircraft-airborne"));
    }

    /// <summary>Кто стоит на ВПП перед разгоняющимся самолётом — сбит с ног и ранен.</summary>
    private void RunOver(Entity<DHAircraftComponent> ent)
    {
        var pilot = Pilot(ent.Comp);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, 1.6f))
        {
            if (mob.Owner == pilot || Transform(mob).ParentUid == ent.Comp.Seat)
                continue;

            var damage = new DamageSpecifier(_proto.Index(BluntType), FixedPoint2.New(8));
            _damage.TryChangeDamage(mob.Owner, damage);
        }
    }

    private void UpdateFlight(Entity<DHAircraftComponent> ent, float frameTime, TimeSpan now)
    {
        var comp = ent.Comp;
        var xform = Transform(ent);

        // Топливо: на максимальной скорости вдвое больше, чем на минимальной.
        if (!BurnFuel(ent, comp.FuelPerSecond * (1f + comp.Speed) * frameTime))
        {
            Notify(ent, Loc.GetString("dh-aircraft-no-fuel"), true);
            Crash(ent, ejected: false);
            return;
        }

        var fuel = GetFuel(ent, out var max);
        if (max > 0f && fuel / max < 0.2f && now >= comp.NextWarning)
        {
            comp.NextWarning = now + TimeSpan.FromSeconds(15);
            Notify(ent, Loc.GetString("dh-aircraft-low-fuel"), true);
        }

        var position = _transform.GetWorldPosition(xform);
        Vector2? desired = null;
        float speed;

        if (comp.State == DHAircraftState.Returning)
        {
            if (ApproachPoint(ent) is not { } approach)
            {
                comp.State = CruiseStateForMap(xform.MapUid);
                Dirty(ent);
                Notify(ent, Loc.GetString("dh-aircraft-no-carrier"), true);
                return;
            }

            var toApproach = approach.Point - position;
            if (toApproach.Length() < 2f)
            {
                BeginLanding(ent, approach.Lift);
                return;
            }

            desired = toApproach;
            speed = comp.MaxSpeed;
        }
        else
        {
            if (comp.Control && TryComp<InputMoverComponent>(ent, out var mover))
            {
                var buttons = mover.HeldMoveButtons;
                var input = Vector2.Zero;
                if ((buttons & MoveButtons.Up) != 0)
                    input.Y += 1f;
                if ((buttons & MoveButtons.Down) != 0)
                    input.Y -= 1f;
                if ((buttons & MoveButtons.Right) != 0)
                    input.X += 1f;
                if ((buttons & MoveButtons.Left) != 0)
                    input.X -= 1f;

                if (input != Vector2.Zero)
                    desired = input;
            }

            speed = comp.MinSpeed + (comp.MaxSpeed - comp.MinSpeed) * comp.Speed;
        }

        // В космосе намеренно медленнее (рассинхрон карт системы).
        if (comp.State is DHAircraftState.Space ||
            (comp.State == DHAircraftState.Returning && IsSpaceborne(comp, xform.MapUid)))
            speed *= comp.SpaceSpeedFactor;

        if (desired is { } want)
        {
            // Нос = Heading.RotateVec((0, 1)) = (-sin, cos).
            var target = new Angle(MathF.Atan2(-want.X, want.Y));
            var diff = Angle.ShortestDistance(comp.Heading, target).Theta;
            var maxTurn = MathHelper.DegreesToRadians(comp.TurnRate) * frameTime;
            comp.Heading = new Angle(comp.Heading.Theta + Math.Clamp(diff, -maxTurn, maxTurn));
        }

        var nose = comp.Heading.RotateVec(Vector2.UnitY);
        _transform.SetWorldPosition(ent, position + nose * speed * frameTime);
        _transform.SetWorldRotation(ent, comp.Heading);
    }

    /// <summary>Точка захода на посадку: торец ВПП своего лифта (в мире) — если авианосец в том же небе.</summary>
    private (Vector2 Point, EntityUid Lift)? ApproachPoint(Entity<DHAircraftComponent> ent)
    {
        if (ent.Comp.Lift is not { } lift || !TryComp<DHAircraftLiftComponent>(lift, out var liftComp))
            return null;

        var liftXform = Transform(lift);
        if (_carrierDecks.BaseMap(liftXform.MapUid) != Transform(ent).MapUid)
            return null;

        var (position, rotation) = _transform.GetWorldPositionRotation(liftXform);
        return (position + rotation.RotateVec(Vector2.UnitY) * liftComp.RunwayLength, lift);
    }

    /// <summary>Касание у торца ВПП: самолёт снова на палубе и катится к лифту.</summary>
    private void BeginLanding(Entity<DHAircraftComponent> ent, EntityUid lift)
    {
        var liftXform = Transform(lift);
        if (!TryComp<DHAircraftLiftComponent>(lift, out var liftComp))
            return;

        var direction = liftXform.LocalRotation.RotateVec(Vector2.UnitY);
        ent.Comp.PathStart = liftXform.LocalPosition + direction * liftComp.RunwayLength;
        ent.Comp.PathEnd = liftXform.LocalPosition;
        ent.Comp.Progress = 0f;
        _transform.SetCoordinates(ent, new EntityCoordinates(liftXform.ParentUid, ent.Comp.PathStart));
        _transform.SetLocalRotation(ent, liftXform.LocalRotation + Angle.FromDegrees(180));
        _physics.SetCanCollide(ent, true); // снова на палубе — твёрдый
        ent.Comp.State = DHAircraftState.Landing;
        Dirty(ent);
        SetControl(ent, false);
        Notify(ent, Loc.GetString("dh-aircraft-touchdown"));
    }

    private void UpdateLanding(Entity<DHAircraftComponent> ent, float frameTime)
    {
        ent.Comp.Progress = Math.Min(1f, ent.Comp.Progress + frameTime / ent.Comp.LandingRollTime);
        var t = 1f - (1f - ent.Comp.Progress) * (1f - ent.Comp.Progress); // торможение
        _transform.SetLocalPosition(ent, Vector2.Lerp(ent.Comp.PathStart, ent.Comp.PathEnd, t));
        RunOver(ent);
        if (ent.Comp.Progress < 1f)
            return;

        if (ent.Comp.Lift is { } lift)
            Park(ent, lift);
        Notify(ent, Loc.GetString("dh-aircraft-parked"));
    }

    #endregion

    #region ПВО, крушение

    /// <summary>Самолёт над точкой <paramref name="position"/> в небе <paramref name="sky"/> в пределах дальности и без ЛТЦ.</summary>
    public EntityUid? FindAirTarget(EntityUid sky, Vector2 position, float range)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DHAircraftComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.State is not (DHAircraftState.Airborne or DHAircraftState.Returning) ||
                IsSpaceborne(comp, xform.MapUid) ||
                xform.MapUid != sky ||
                now < comp.FlaresUntil || Vector2.Distance(_transform.GetWorldPosition(xform), position) > range)
            {
                continue;
            }

            return uid;
        }

        return null;
    }

    /// <summary>Предупреждение пилоту: его захватила ПВО (выстрел ещё может промахнуться).</summary>
    public void WarnLocked(EntityUid aircraft)
    {
        if (TryComp<DHAircraftComponent>(aircraft, out var comp))
            Notify((aircraft, comp), Loc.GetString("dh-aircraft-aa-lock"), true);
    }

    public void Hit(EntityUid aircraft, float damage)
    {
        if (!TryComp<DHAircraftComponent>(aircraft, out var comp))
            return;

        comp.Integrity -= damage;
        Dirty(aircraft, comp);
        var ent = (aircraft, comp);
        if (comp.Integrity <= 0f)
        {
            Crash(ent, ejected: false);
            return;
        }

        Notify(ent, Loc.GetString("dh-aircraft-hit", ("integrity", (int) comp.Integrity)), true);
        if (Pilot(comp) is { } pilot)
            _audio.PlayEntity(comp.HitSound, pilot, pilot);
    }

    /// <summary>Самолёт потерян: пилот катапультируется (или падает с ним) на поверхность под точкой полёта.</summary>
    private void Crash(Entity<DHAircraftComponent> ent, bool ejected)
    {
        // Итоги раунда «Осады» (план п. 6): потерянные штурмовики.
        RaiseLocalEvent(new Content.Server._DarkestHour.Assault.DHAircraftLostEvent(ent));

        var xform = Transform(ent);
        var position = _transform.GetWorldPosition(xform);
        var pilot = Pilot(ent.Comp);
        // На бреющем самолёт над поверхностью на уровне воздуха — падает на поверхность под заходом.
        var surface = ent.Comp.PassSurface is { } passSurface && !TerminatingOrDeleted(passSurface) ? passSurface
            : HasComp<DHPlanetSurfaceMapComponent>(xform.MapUid) ? xform.MapUid : SurfaceUnderCraft(ent);
        RemoveShadow(ent);

        if (pilot is { } p)
        {
            _forceUnbuckle = true;
            _buckle.TryUnbuckle(p, p, popup: false);
            _forceUnbuckle = false;
            RemComp<RelayInputMoverComponent>(p);
            if (surface is { } map)
            {
                var landing = position + new Angle(_random.NextFloat() * MathF.Tau).RotateVec(new Vector2(3f + _random.NextFloat() * 5f, 0f));
                _transform.SetCoordinates(p, new EntityCoordinates(map, landing));
                _transform.AttachToGridOrMap(p);
            }

            // Гермокостюм пилота МБ-4КП: урон от аварии вдвое меньше (решение автора 2026-12-03).
            var damage = new DamageSpecifier(_proto.Index(BluntType),
                FixedPoint2.New((ejected ? 15 : 45) * _exo.FallDamageMultiplier(p)));
            _damage.TryChangeDamage(p, damage);
            _popup.PopupEntity(Loc.GetString(ejected ? "dh-aircraft-ejected" : "dh-aircraft-crashed"), p, p, PopupType.LargeCaution);
            if (ejected)
                _audio.PlayEntity(ent.Comp.EjectSound, p, p);
        }

        if (surface is { } surfaceMap && TryComp<MapComponent>(surfaceMap, out var mapComp))
            _explosion.QueueExplosion(new MapCoordinates(position, mapComp.MapId), "Default", 160f, 5f, 25f, null);

        if (ent.Comp.Lift is { } lift && TryComp<DHAircraftLiftComponent>(lift, out var liftComp))
            liftComp.Aircraft = null;

        QueueDel(ent);
    }

    /// <summary>
    /// ЛТЦ видно (план осады п. 8): у самолёта ловушки разлетаются со шлейфом, на поверхности под ним — падают и
    /// догорают на земле.
    /// </summary>
    private void SpawnFlareEffects(Entity<DHAircraftComponent> ent)
    {
        var xform = Transform(ent);
        _flareEffects.AirBurst(_transform.GetMapCoordinates(ent.Owner, xform));

        var surface = ent.Comp.PassSurface is { } passSurface && !TerminatingOrDeleted(passSurface) ? passSurface
            : SurfaceUnderCraft(ent);
        if (surface is { } map && map != xform.MapUid)
            _flareEffects.FallBelow(new MapCoordinates(_transform.GetWorldPosition(xform), Transform(map).MapID));
    }

    /// <summary>
    /// Карта поверхности под craft: сектор ops-zone ячейки атмосферы (Siege 3×3), иначе legacy system/body.
    /// </summary>
    private EntityUid? SurfaceBelow(EntityUid? sky, Vector2? worldPosition = null)
    {
        if (sky == null || TerminatingOrDeleted(sky.Value))
            return null;

        return _sectors.SurfaceUnder(sky, worldPosition) ?? _tacmap.GetSurfaceMap();
    }

    /// <summary>Поверхность под конкретным самолётом (атмосфера сектора или XY→ops-ячейка).</summary>
    private EntityUid? SurfaceUnderCraft(EntityUid craft)
    {
        var xform = Transform(craft);
        var map = _carrierDecks.BaseMap(xform.MapUid);
        var world = _transform.GetWorldPosition(xform);
        return SurfaceBelow(map, world);
    }

    #endregion
}
