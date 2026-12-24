using System.Linq;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.Supply;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Intel;
using Content.Shared._DarkestHour.Skills;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Intel;

/// <summary>
/// Разведка штаба (CMU/RMC-паттерн): чтение папок → ключи дисков / пароли терминалов; сдача на intel-компьютер
/// или homeworld-релей даёт очки командования (<see cref="DHCommandPointsSystem"/>).
/// Каталог улик / View Intel / сканер документов — как CMU/RMC ViewIntelObjectives.
/// </summary>
public sealed partial class DHIntelSystem : SharedDHIntelSystem
{
    private static readonly ProtoId<DHSkillPrototype> IntelSkill = "DHSkillIntel";

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private DHCommandPointsSystem _commandPoints = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DHSkillsSystem _skills = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly char[] CodeAlphabet =
        "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();

    private bool _paired;
    private TimeSpan _pairAt = TimeSpan.MaxValue;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);

        SubscribeLocalEvent<DHIntelReadableComponent, UseInHandEvent>(OnReadableUse);
        SubscribeLocalEvent<DHIntelReadableComponent, DHIntelReadDoAfterEvent>(OnReadableRead);
        SubscribeLocalEvent<DHIntelReadableComponent, ExaminedEvent>(OnReadableExamined);

        SubscribeLocalEvent<DHIntelItemComponent, ExaminedEvent>(OnItemExamined);

        SubscribeLocalEvent<DHIntelComputerComponent, InteractUsingEvent>(OnComputerUsing);
        SubscribeLocalEvent<DHIntelComputerComponent, DHIntelSubmitDoAfterEvent>(OnComputerSubmit);
        SubscribeLocalEvent<DHIntelComputerComponent, BoundUIOpenedEvent>(OnComputerReviewOpened);

        SubscribeLocalEvent<DHViewIntelComponent, MapInitEvent>(OnViewIntelMapInit);
        SubscribeLocalEvent<DHViewIntelComponent, ComponentShutdown>(OnViewIntelShutdown);
        SubscribeLocalEvent<DHViewIntelComponent, DHViewIntelActionEvent>(OnViewIntelAction);
        SubscribeLocalEvent<DHViewIntelComponent, InteractHandEvent>(OnViewIntelHand);
        SubscribeLocalEvent<DHViewIntelComponent, BoundUIOpenedEvent>(OnViewIntelReviewOpened);

        SubscribeLocalEvent<DHDocumentScannerComponent, AfterInteractEvent>(OnScannerAfterInteract);
        SubscribeLocalEvent<DHDocumentScannerComponent, DHIntelScanDoAfterEvent>(OnScannerScan);

        SubscribeLocalEvent<DHHomeworldRelayComponent, InteractUsingEvent>(OnRelayUsing);
        SubscribeLocalEvent<DHHomeworldRelayComponent, DHIntelSubmitDoAfterEvent>(OnRelaySubmit);
        SubscribeLocalEvent<DHHomeworldRelayComponent, GetVerbsEvent<AlternativeVerb>>(OnRelayVerbs);
        SubscribeLocalEvent<DHHomeworldRelayComponent, DHHomeworldRelayFoldDoAfterEvent>(OnRelayFolded);

        SubscribeLocalEvent<DHHomeworldRelayFoldedComponent, UseInHandEvent>(OnRelayFoldedUse);
        SubscribeLocalEvent<DHHomeworldRelayFoldedComponent, DHHomeworldRelayDeployDoAfterEvent>(OnRelayDeployed);

        SubscribeLocalEvent<DHIntelDiskReaderComponent, MapInitEvent>(OnDiskReaderMapInit);
        SubscribeLocalEvent<DHIntelDiskReaderComponent, InteractUsingEvent>(OnDiskReaderUsing);
        SubscribeLocalEvent<DHIntelDiskReaderComponent, InteractHandEvent>(OnDiskReaderHand);

        SubscribeLocalEvent<DHIntelDataTerminalComponent, MapInitEvent>(OnTerminalMapInit);
        SubscribeLocalEvent<DHIntelDataTerminalComponent, InteractHandEvent>(OnTerminalHand);
        SubscribeLocalEvent<DHIntelDataTerminalComponent, DHIntelUploadDoAfterEvent>(OnTerminalUpload);

        SubscribeLocalEvent<DHIntelDiskComponent, MapInitEvent>(OnDiskMapInit);

        Subs.BuiEvents<DHIntelDiskReaderComponent>(DHIntelPasswordUiKey.Key, subs =>
        {
            subs.Event<DHIntelPasswordMessage>(OnDiskReaderPassword);
        });

        Subs.BuiEvents<DHIntelDataTerminalComponent>(DHIntelPasswordUiKey.Key, subs =>
        {
            subs.Event<DHIntelPasswordMessage>(OnTerminalPassword);
        });

        Subs.BuiEvents<DHViewIntelComponent>(DHIntelReviewUiKey.Key, subs =>
        {
            subs.Event<DHIntelReviewRefreshMessage>(OnViewIntelReviewRefresh);
        });

        Subs.BuiEvents<DHIntelComputerComponent>(DHIntelReviewUiKey.Key, subs =>
        {
            subs.Event<DHIntelReviewRefreshMessage>(OnComputerReviewRefresh);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_paired || _pairAt == TimeSpan.MaxValue || _timing.CurTime < _pairAt)
            return;

        PairIntel();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _paired = false;
        _pairAt = TimeSpan.MaxValue;
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        _paired = false;
        // Карты и размещённые intel-объекты появляются чуть позже старта.
        _pairAt = _timing.CurTime + TimeSpan.FromSeconds(3);
    }

    /// <summary>Связывает папки с дисками и терминалами (пароли совпадают).</summary>
    public void PairIntel()
    {
        _paired = true;
        _pairAt = TimeSpan.MaxValue;

        var folders = new List<EntityUid>();
        var folderQuery = EntityQueryEnumerator<DHIntelReadableComponent, DHIntelFolderComponent>();
        while (folderQuery.MoveNext(out var uid, out var readable, out _))
        {
            if (string.IsNullOrEmpty(readable.RevealedCode))
                folders.Add(uid);
        }

        var disks = new List<EntityUid>();
        var diskQuery = EntityQueryEnumerator<DHIntelDiskComponent>();
        while (diskQuery.MoveNext(out var uid, out _))
            disks.Add(uid);

        var candidates = new List<EntityUid>();
        var candQuery = EntityQueryEnumerator<DHIntelDataTerminalCandidateComponent>();
        while (candQuery.MoveNext(out var uid, out _))
        {
            if (!HasComp<DHIntelDataTerminalComponent>(uid))
                candidates.Add(uid);
        }

        _random.Shuffle(candidates);
        var activate = Math.Min(candidates.Count, Math.Max(1, candidates.Count / 3));
        for (var i = 0; i < activate; i++)
        {
            var terminal = EnsureComp<DHIntelDataTerminalComponent>(candidates[i]);
            if (string.IsNullOrEmpty(terminal.Password))
                terminal.Password = GenerateCode(4);
            Dirty(candidates[i], terminal);
        }

        var terminals = new List<EntityUid>();
        var termQuery = EntityQueryEnumerator<DHIntelDataTerminalComponent>();
        while (termQuery.MoveNext(out var uid, out var terminal))
        {
            if (string.IsNullOrEmpty(terminal.Password))
            {
                terminal.Password = GenerateCode(4);
                Dirty(uid, terminal);
            }

            terminals.Add(uid);
        }

        _random.Shuffle(folders);
        _random.Shuffle(disks);
        _random.Shuffle(terminals);

        var di = 0;
        var ti = 0;
        foreach (var folderUid in folders)
        {
            if (!TryComp(folderUid, out DHIntelReadableComponent? readable))
                continue;

            if (di < disks.Count && TryComp(disks[di], out DHIntelDiskComponent? disk))
            {
                var key = GenerateCode(5);
                disk.EncryptionKey = key;
                Dirty(disks[di], disk);
                readable.RevealedCode = key;
                readable.Clue ??= "dh-intel-clue-disk";
                Dirty(folderUid, readable);
                di++;
                continue;
            }

            if (ti < terminals.Count && TryComp(terminals[ti], out DHIntelDataTerminalComponent? terminal))
            {
                readable.RevealedCode = terminal.Password;
                readable.Clue ??= "dh-intel-clue-terminal";
                Dirty(folderUid, readable);
                ti++;
            }
        }

        for (; di < disks.Count; di++)
        {
            if (!TryComp(disks[di], out DHIntelDiskComponent? disk))
                continue;

            if (string.IsNullOrEmpty(disk.EncryptionKey) || disk.EncryptionKey.StartsWith("TMP-", StringComparison.Ordinal))
                disk.EncryptionKey = GenerateCode(5);

            if (string.IsNullOrEmpty(disk.TerminalPassword) && ti < terminals.Count &&
                TryComp(terminals[ti], out DHIntelDataTerminalComponent? terminal))
            {
                disk.TerminalPassword = terminal.Password;
                ti++;
            }

            Dirty(disks[di], disk);
        }
    }

    private void EnsurePaired()
    {
        if (!_paired)
            PairIntel();
    }

    #region Reading

    private void OnReadableUse(Entity<DHIntelReadableComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.IsRead)
            return;

        EnsurePaired();
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("dh-intel-reading-start", ("thing", Name(ent))), ent, args.User);
        var delay = _skills.ScaleDelay(args.User, IntelSkill, ent.Comp.Delay);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, delay,
            new DHIntelReadDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnReadableRead(Entity<DHIntelReadableComponent> ent, ref DHIntelReadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        FinishReadableProcessing(ent, args.User);
    }

    /// <summary>Чтение рукой или сканером: пометить прочитанным, сдать-готовым, записать улику.</summary>
    private void FinishReadableProcessing(Entity<DHIntelReadableComponent> ent, EntityUid user)
    {
        EnsurePaired();

        ent.Comp.IsRead = true;
        Dirty(ent);

        if (TryComp(ent, out DHIntelItemComponent? item) && ent.Comp.SubmitAfterRead)
        {
            item.ReadyToSubmit = true;
            Dirty(ent.Owner, item);
        }

        _popup.PopupEntity(Loc.GetString("dh-intel-reading-finished", ("thing", Name(ent))), ent, user);

        if (!string.IsNullOrEmpty(ent.Comp.RevealedCode))
        {
            var clue = ent.Comp.Clue is { } loc
                ? Loc.GetString(loc, ("code", ent.Comp.RevealedCode))
                : Loc.GetString("dh-intel-clue-generic", ("code", ent.Comp.RevealedCode));
            _popup.PopupEntity(Loc.GetString("dh-intel-clue-found", ("clue", clue)), ent, user, PopupType.Medium);
            RecordClue(user, ClassifyClue(ent.Comp.Clue), Name(ent), ent.Comp.RevealedCode, Name(ent));
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-reading-no-code"), ent, user);
            RecordClue(user, DHIntelClueKind.Document, Name(ent), string.Empty, Name(ent));
        }
    }

    private void OnReadableExamined(Entity<DHIntelReadableComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.IsRead || string.IsNullOrEmpty(ent.Comp.RevealedCode))
            return;

        args.PushMarkup(Loc.GetString("dh-intel-examine-code", ("code", ent.Comp.RevealedCode)));
    }

    private void OnItemExamined(Entity<DHIntelItemComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Submitted)
            args.PushMarkup(Loc.GetString("dh-intel-examine-submitted"));
        else if (ent.Comp.ReadyToSubmit)
            args.PushMarkup(Loc.GetString("dh-intel-examine-ready"));
        else if (HasComp<DHIntelReadableComponent>(ent) || HasComp<DHIntelDiskComponent>(ent))
            args.PushMarkup(Loc.GetString("dh-intel-examine-locked"));
    }

    #endregion

    #region Deposit

    private void OnComputerUsing(Entity<DHIntelComputerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!TryBeginSubmit(args.User, args.Used, ent.Comp.Delay, ent, ent.Comp.Faction))
            return;

        args.Handled = true;
    }

    private void OnRelayUsing(Entity<DHHomeworldRelayComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!TryBeginSubmit(args.User, args.Used, ent.Comp.Delay, ent, ent.Comp.Faction))
            return;

        args.Handled = true;
    }

    private bool TryBeginSubmit(EntityUid user, EntityUid used, TimeSpan delay, EntityUid target,
        DHAssaultFaction? requiredFaction)
    {
        if (!TryComp(used, out DHIntelItemComponent? item))
            return false;

        if (item.Submitted)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-already"), target, user);
            return true;
        }

        if (!item.ReadyToSubmit)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-not-ready"), target, user);
            return true;
        }

        if (!TryGetFaction(user, out var faction))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-no-faction"), target, user);
            return true;
        }

        if (requiredFaction is { } req && req != faction)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-wrong-faction"), target, user);
            return true;
        }

        _popup.PopupEntity(Loc.GetString("dh-intel-submit-start"), target, user);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, delay, new DHIntelSubmitDoAfterEvent(),
            target, target, used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        return true;
    }

    private void OnComputerSubmit(Entity<DHIntelComputerComponent> ent, ref DHIntelSubmitDoAfterEvent args)
    {
        FinishSubmit(ent, ent.Comp.Faction, ref args);
    }

    private void OnRelaySubmit(Entity<DHHomeworldRelayComponent> ent, ref DHIntelSubmitDoAfterEvent args)
    {
        FinishSubmit(ent, ent.Comp.Faction, ref args);
    }

    private void FinishSubmit(EntityUid target, DHAssaultFaction? requiredFaction, ref DHIntelSubmitDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (args.Used is not { } used || !TryComp(used, out DHIntelItemComponent? item))
            return;

        if (item.Submitted || !item.ReadyToSubmit)
            return;

        if (!TryGetFaction(args.User, out var faction))
            return;

        if (requiredFaction is { } req && req != faction)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-wrong-faction"), target, args.User);
            return;
        }

        item.Submitted = true;
        Dirty(used, item);
        _commandPoints.Add(faction, item.Points);
        _popup.PopupEntity(
            Loc.GetString("dh-intel-submit-done", ("points", item.Points)),
            target,
            args.User,
            PopupType.Medium);
    }

    #endregion

    #region Disk reader

    private void OnDiskReaderMapInit(Entity<DHIntelDiskReaderComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.ContainerId);
    }

    private void OnDiskReaderUsing(Entity<DHIntelDiskReaderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<DHIntelDiskComponent>(args.Used))
            return;

        EnsurePaired();
        args.Handled = true;
        var container = _container.GetContainer(ent, ent.Comp.ContainerId);
        if (container.ContainedEntities.Count > 0)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-occupied"), ent, args.User);
            return;
        }

        if (!_container.Insert(args.Used, container))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-insert-failed"), ent, args.User);
            return;
        }

        OpenPasswordUi(ent, args.User, Loc.GetString("dh-intel-disk-reader-key-prompt"));
    }

    private void OnDiskReaderHand(Entity<DHIntelDiskReaderComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        var container = _container.GetContainer(ent, ent.Comp.ContainerId);
        if (container.ContainedEntities.Count == 0)
            return;

        args.Handled = true;
        OpenPasswordUi(ent, args.User, Loc.GetString("dh-intel-disk-reader-key-prompt"));
    }

    private void OnDiskReaderPassword(Entity<DHIntelDiskReaderComponent> ent, ref DHIntelPasswordMessage args)
    {
        if (!TryGetDisk(ent, out var disk))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-empty"), ent, args.Actor);
            return;
        }

        if (disk.Comp.Decrypted)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-already"), ent, args.Actor);
            EjectDisk(ent, disk, args.Actor);
            return;
        }

        if (!string.Equals(args.Password.Trim(), disk.Comp.EncryptionKey, StringComparison.OrdinalIgnoreCase))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-wrong-key"), ent, args.Actor, PopupType.MediumCaution);
            EjectDisk(ent, disk, args.Actor);
            return;
        }

        disk.Comp.Decrypted = true;
        Dirty(disk);

        if (TryComp(disk.Owner, out DHIntelItemComponent? item))
        {
            item.ReadyToSubmit = true;
            Dirty(disk.Owner, item);
        }

        RecordClue(args.Actor, DHIntelClueKind.DiskKey, Name(disk), disk.Comp.EncryptionKey, Name(disk));

        if (!string.IsNullOrEmpty(disk.Comp.TerminalPassword))
        {
            _popup.PopupEntity(
                Loc.GetString("dh-intel-disk-reader-terminal-clue", ("code", disk.Comp.TerminalPassword)),
                ent,
                args.Actor,
                PopupType.Medium);
            RecordClue(args.Actor, DHIntelClueKind.TerminalPassword, Name(disk), disk.Comp.TerminalPassword, Name(disk));
        }

        _popup.PopupEntity(Loc.GetString("dh-intel-disk-reader-finished"), ent, args.Actor, PopupType.Medium);
        EjectDisk(ent, disk, args.Actor);
        _ui.CloseUi(ent.Owner, DHIntelPasswordUiKey.Key, args.Actor);
    }

    private bool TryGetDisk(Entity<DHIntelDiskReaderComponent> reader, out Entity<DHIntelDiskComponent> disk)
    {
        disk = default;
        var container = _container.GetContainer(reader, reader.Comp.ContainerId);
        foreach (var contained in container.ContainedEntities)
        {
            if (TryComp(contained, out DHIntelDiskComponent? diskComp))
            {
                disk = (contained, diskComp);
                return true;
            }
        }

        return false;
    }

    private void EjectDisk(Entity<DHIntelDiskReaderComponent> reader, Entity<DHIntelDiskComponent> disk, EntityUid user)
    {
        var container = _container.GetContainer(reader, reader.Comp.ContainerId);
        _container.Remove(disk.Owner, container);
        _hands.PickupOrDrop(user, disk.Owner);
    }

    #endregion

    #region Data terminals

    private void OnTerminalMapInit(Entity<DHIntelDataTerminalComponent> ent, ref MapInitEvent args)
    {
        if (string.IsNullOrEmpty(ent.Comp.Password))
        {
            ent.Comp.Password = GenerateCode(4);
            Dirty(ent);
        }
    }

    private void OnTerminalHand(Entity<DHIntelDataTerminalComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        EnsurePaired();
        args.Handled = true;
        if (ent.Comp.Completed)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-data-terminal-complete"), ent, args.User);
            return;
        }

        OpenPasswordUi(ent, args.User, Loc.GetString("dh-intel-data-terminal-password-prompt"));
    }

    private void OnTerminalPassword(Entity<DHIntelDataTerminalComponent> ent, ref DHIntelPasswordMessage args)
    {
        if (ent.Comp.Completed)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-data-terminal-complete"), ent, args.Actor);
            return;
        }

        if (!string.Equals(args.Password.Trim(), ent.Comp.Password, StringComparison.OrdinalIgnoreCase))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-data-terminal-wrong-password"), ent, args.Actor,
                PopupType.MediumCaution);
            return;
        }

        _ui.CloseUi(ent.Owner, DHIntelPasswordUiKey.Key, args.Actor);
        _popup.PopupEntity(Loc.GetString("dh-intel-data-terminal-started"), ent, args.Actor);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.Actor, ent.Comp.UploadDelay,
            new DHIntelUploadDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = false,
        });
    }

    private void OnTerminalUpload(Entity<DHIntelDataTerminalComponent> ent, ref DHIntelUploadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Completed)
            return;

        if (!TryGetFaction(args.User, out var faction))
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-submit-no-faction"), ent, args.User);
            return;
        }

        ent.Comp.Completed = true;
        Dirty(ent);
        _commandPoints.Add(faction, ent.Comp.Points);
        _popup.PopupEntity(
            Loc.GetString("dh-intel-data-terminal-finished", ("points", ent.Comp.Points)),
            ent,
            args.User,
            PopupType.Medium);
    }

    #endregion

    #region Homeworld relay

    private void OnRelayFoldedUse(Entity<DHHomeworldRelayFoldedComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.DeployTime,
            new DHHomeworldRelayDeployDoAfterEvent(), ent, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnRelayDeployed(Entity<DHHomeworldRelayFoldedComponent> ent, ref DHHomeworldRelayDeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        var userXform = Transform(args.User);
        if (userXform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            _popup.PopupEntity(Loc.GetString("dh-relay-portable-no-ground"), args.User, args.User);
            return;
        }

        args.Handled = true;
        var coordinates = _map.GridTileToLocal(grid, gridComp, _map.TileIndicesFor(grid, gridComp, userXform.Coordinates));
        var relay = Spawn(ent.Comp.Deployed, coordinates);
        _transform.AnchorEntity(relay, Transform(relay));
        _popup.PopupEntity(Loc.GetString("dh-intel-homeworld-deployed", ("user", args.User)), relay, PopupType.Medium);
        QueueDel(ent);
    }

    private void OnRelayVerbs(Entity<DHHomeworldRelayComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("dh-intel-homeworld-fold-verb"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.FoldTime,
                new DHHomeworldRelayFoldDoAfterEvent(), ent, target: ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            }),
        });
    }

    private void OnRelayFolded(Entity<DHHomeworldRelayComponent> ent, ref DHHomeworldRelayFoldDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var folded = Spawn(ent.Comp.Folded, _transform.GetMapCoordinates(ent));
        _hands.PickupOrDrop(args.User, folded);
        QueueDel(ent);
    }

    #endregion

    #region View Intel / catalog / scanner

    private void OnViewIntelMapInit(Entity<DHViewIntelComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.AddAction)
            _actions.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);
    }

    private void OnViewIntelShutdown(Entity<DHViewIntelComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.Action);
        ent.Comp.Action = null;
    }

    private void OnViewIntelAction(Entity<DHViewIntelComponent> ent, ref DHViewIntelActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        OpenReviewUi(ent.Owner, args.Performer);
    }

    private void OnViewIntelHand(Entity<DHViewIntelComponent> ent, ref InteractHandEvent args)
    {
        // На intel-компьютере (AddAction=false): пустая рука открывает каталог, как RMC database console.
        if (args.Handled || ent.Comp.AddAction)
            return;

        // SIGINT со вставленным диском — не перехватывать (сработает ввод ключа).
        if (TryComp(ent, out DHIntelDiskReaderComponent? reader) &&
            _container.TryGetContainer(ent, reader.ContainerId, out var container) &&
            container.ContainedEntities.Count > 0)
        {
            return;
        }

        args.Handled = true;
        OpenReviewUi(ent.Owner, args.User);
    }

    private void OnViewIntelReviewOpened(Entity<DHViewIntelComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(DHIntelReviewUiKey.Key))
            return;

        RefreshReviewUi(ent.Owner, args.Actor);
    }

    private void OnComputerReviewOpened(Entity<DHIntelComputerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(DHIntelReviewUiKey.Key))
            return;

        RefreshReviewUi(ent.Owner, args.Actor);
    }

    private void OnViewIntelReviewRefresh(Entity<DHViewIntelComponent> ent, ref DHIntelReviewRefreshMessage args)
    {
        RefreshReviewUi(ent.Owner, args.Actor);
    }

    private void OnComputerReviewRefresh(Entity<DHIntelComputerComponent> ent, ref DHIntelReviewRefreshMessage args)
    {
        RefreshReviewUi(ent.Owner, args.Actor);
    }

    private void OpenReviewUi(EntityUid target, EntityUid actor)
    {
        RefreshReviewUi(target, actor);
        _ui.OpenUi(target, DHIntelReviewUiKey.Key, actor);
    }

    private void RefreshReviewUi(EntityUid target, EntityUid actor)
    {
        var clues = TryComp(actor, out DHIntelKnowledgeComponent? knowledge)
            ? knowledge.Clues.ToList()
            : new List<DHIntelClueEntry>();
        _ui.SetUiState(target, DHIntelReviewUiKey.Key, new DHIntelReviewState(clues));
    }

    private void OnScannerAfterInteract(Entity<DHDocumentScannerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (!TryComp(target, out DHIntelReadableComponent? readable))
            return;

        args.Handled = true;

        if (readable.IsRead)
        {
            _popup.PopupEntity(Loc.GetString("dh-intel-scanner-already"), target, args.User);
            return;
        }

        if (_skills.Restricted(args.User) &&
            !_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.MinSkillLevel))
        {
            _skills.PopupMissing(args.User, ent.Comp.Skill, ent.Comp.MinSkillLevel);
            return;
        }

        EnsurePaired();
        var delay = _skills.ScaleDelay(args.User, ent.Comp.Skill, ent.Comp.Delay);
        _popup.PopupEntity(Loc.GetString("dh-intel-scanner-start", ("thing", Name(target))), target, args.User);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, delay,
            new DHIntelScanDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnScannerScan(Entity<DHDocumentScannerComponent> ent, ref DHIntelScanDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (!TryComp(target, out DHIntelReadableComponent? readable) || readable.IsRead)
            return;

        FinishReadableProcessing((target, readable), args.User);
        _popup.PopupEntity(Loc.GetString("dh-intel-scanner-finished", ("thing", Name(target))), target, args.User,
            PopupType.Medium);
    }

    private void RecordClue(EntityUid user, DHIntelClueKind kind, string title, string code, string source)
    {
        var knowledge = EnsureComp<DHIntelKnowledgeComponent>(user);
        foreach (var existing in knowledge.Clues)
        {
            if (existing.Kind == kind &&
                string.Equals(existing.Code, code, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.Source, source, StringComparison.Ordinal))
            {
                return;
            }
        }

        knowledge.Clues.Add(new DHIntelClueEntry
        {
            Kind = kind,
            Title = title,
            Code = code,
            Source = source,
        });
        Dirty(user, knowledge);
    }

    private static DHIntelClueKind ClassifyClue(LocId? clue)
    {
        if (clue is not { } loc)
            return DHIntelClueKind.Document;

        var id = (string) loc;
        if (id.Contains("disk", StringComparison.OrdinalIgnoreCase))
            return DHIntelClueKind.DiskKey;
        if (id.Contains("terminal", StringComparison.OrdinalIgnoreCase))
            return DHIntelClueKind.TerminalPassword;
        if (id.Contains("research", StringComparison.OrdinalIgnoreCase))
            return DHIntelClueKind.Research;
        return DHIntelClueKind.Document;
    }

    #endregion

    private void OnDiskMapInit(Entity<DHIntelDiskComponent> ent, ref MapInitEvent args)
    {
        if (string.IsNullOrEmpty(ent.Comp.EncryptionKey))
        {
            // Временный ключ до PairIntel; папки получат финальный.
            ent.Comp.EncryptionKey = "TMP-" + GenerateCode(4);
            Dirty(ent);
        }
    }

    private void OpenPasswordUi(EntityUid target, EntityUid user, string prompt)
    {
        _ui.SetUiState(target, DHIntelPasswordUiKey.Key, new DHIntelPasswordState(prompt));
        _ui.OpenUi(target, DHIntelPasswordUiKey.Key, user);
    }

    private bool TryGetFaction(EntityUid user, out DHAssaultFaction faction)
    {
        if (TryComp(user, out DHAssaultFighterComponent? fighter))
        {
            faction = fighter.Faction;
            return faction is DHAssaultFaction.Republic or DHAssaultFaction.Empire or DHAssaultFaction.Expedition;
        }

        faction = default;
        return false;
    }

    private string GenerateCode(int length)
    {
        Span<char> chars = stackalloc char[length];
        for (var i = 0; i < length; i++)
            chars[i] = _random.Pick(CodeAlphabet);
        return new string(chars);
    }
}
