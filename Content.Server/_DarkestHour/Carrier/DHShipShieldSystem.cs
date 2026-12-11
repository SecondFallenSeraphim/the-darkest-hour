using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server.Power.Components;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Carrier;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Carrier;

/// <summary>
/// Результат попытки поглотить кинетическую энергию снаряда корабельным щитом.
/// </summary>
public readonly record struct DHShipShieldAbsorbResult(
    bool AnyShield,
    bool FullyBlocked,
    float RemainingHullDamage,
    DHShipShieldSegment? Segment,
    bool EmitterBurned);

/// <summary>
/// Корабельный энергетический щит: сегменты, генераторы, консоль, перезарядка, поглощение ударов ПКО/ПВО и
/// сгорание излучателя при мгновенной перегрузке.
/// </summary>
public sealed partial class DHShipShieldSystem : EntitySystem
{
    [Dependency] private DHAssaultRuleSystem _assault = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DHCarrierDecksSystem _decks = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly EntProtoId SparksProto = "EffectSparks";
    private static readonly SoundSpecifier UpSound = new SoundPathSpecifier("/Audio/_DarkestHour/Effects/shield-up.ogg");
    private static readonly SoundSpecifier DownSound = new SoundPathSpecifier("/Audio/_DarkestHour/Effects/shield-down.ogg");
    private static readonly SoundSpecifier BurnSound = new SoundPathSpecifier("/Audio/Effects/sparks4.ogg");
    private static readonly SoundSpecifier AbsorbSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Hits/energy_meat1.ogg");

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpdate;

    private static readonly DHShipShieldSegment[] AllSegments =
    {
        DHShipShieldSegment.Bow,
        DHShipShieldSegment.Stern,
        DHShipShieldSegment.Port,
        DHShipShieldSegment.Starboard,
        DHShipShieldSegment.Dorsal,
        DHShipShieldSegment.Ventral,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHShipShieldConsoleComponent, MapInitEvent>(OnConsoleMapInit);
        SubscribeLocalEvent<DHShipShieldConsoleComponent, BoundUIOpenedEvent>(OnConsoleOpened);
        SubscribeLocalEvent<DHShipShieldGeneratorComponent, MapInitEvent>(OnGeneratorMapInit);
        SubscribeLocalEvent<DHShipShieldGeneratorComponent, ExaminedEvent>(OnGeneratorExamined);
        SubscribeLocalEvent<DHShipShieldGeneratorComponent, InteractUsingEvent>(OnGeneratorInteractUsing);
        SubscribeLocalEvent<DHShipShieldGeneratorComponent, DHShipShieldReplaceEmitterDoAfterEvent>(OnEmitterReplaced);

        Subs.BuiEvents<DHShipShieldConsoleComponent>(DHShipShieldUiKey.Key, subs =>
        {
            subs.Event<DHShipShieldToggleRaisedMessage>(OnToggleRaised);
            subs.Event<DHShipShieldToggleSegmentMessage>(OnToggleSegment);
        });
    }

    /// <summary>
    /// Поглотить кинетическую энергию удара по корпусу. <paramref name="hullDamage"/> — уже с учётом типа БЧ.
    /// <paramref name="from"/> — откуда пришёл удар (для выбора сегмента); null → Ventral (ПВО снизу) или случайный.
    /// </summary>
    public DHShipShieldAbsorbResult TryAbsorb(EntityUid targetGrid, float hullDamage, MapCoordinates? from = null,
        bool fromBelow = false)
    {
        if (hullDamage <= 0f)
            return new DHShipShieldAbsorbResult(false, false, hullDamage, null, false);

        var hull = _decks.HullOf(targetGrid);
        if (!TryComp<DHShipShieldComponent>(hull, out var shield) || !shield.Raised)
            return new DHShipShieldAbsorbResult(false, false, hullDamage, null, false);

        EnsureSegments(shield);

        var segment = fromBelow
            ? DHShipShieldSegment.Ventral
            : PickSegment(hull, from);

        if (!TryGetSegment(shield, segment, out var index))
            return new DHShipShieldAbsorbResult(false, false, hullDamage, null, false);

        var state = shield.Segments[index];
        if (!state.Enabled || state.Charge <= 0f)
            return new DHShipShieldAbsorbResult(true, false, hullDamage, segment, false);

        if (!GeneratorReady(hull, segment, out var generator))
            return new DHShipShieldAbsorbResult(true, false, hullDamage, segment, false);

        var absorbed = MathF.Min(state.Charge, hullDamage);
        var remaining = hullDamage - absorbed;
        var overload = remaining > 0.01f; // удар сильнее остатка — мгновенная перегрузка
        state.Charge = MathF.Max(0f, state.Charge - absorbed);

        var burned = false;
        if (overload && generator is { } gen &&
            _random.Prob(shield.InstantOverloadBurnChance))
        {
            BurnEmitter(gen);
            burned = true;
        }

        if (absorbed > 0f)
        {
            _audio.PlayPvs(AbsorbSound, new EntityCoordinates(hull, Vector2.Zero),
                AudioParams.Default.WithVolume(-2f).WithMaxDistance(40f));

            // Если сегмент полностью сел — короткий «щит упал» на этом борту.
            if (state.Charge <= 0.01f)
                _audio.PlayPvs(DownSound, new EntityCoordinates(hull, Vector2.Zero),
                    AudioParams.Default.WithVolume(-4f).WithMaxDistance(30f));
        }

        return new DHShipShieldAbsorbResult(true, remaining <= 0.01f, MathF.Max(0f, remaining), segment, burned);
    }

    #region Init / segments

    private void OnConsoleMapInit(Entity<DHShipShieldConsoleComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).GridUid is not { } grid)
            return;

        EnsureShield(_decks.HullOf(grid));
    }

    private void OnGeneratorMapInit(Entity<DHShipShieldGeneratorComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).GridUid is not { } grid)
            return;

        var shield = EnsureShield(_decks.HullOf(grid));
        EnsureSegments(shield);
        if (!TryGetSegment(shield, ent.Comp.Segment, out _))
        {
            shield.Segments.Add(new DHShipShieldSegmentState
            {
                Segment = ent.Comp.Segment,
                Charge = 40f,
                MaxCharge = 40f,
                Enabled = true,
            });
        }
    }

    private DHShipShieldComponent EnsureShield(EntityUid hull)
    {
        var shield = EnsureComp<DHShipShieldComponent>(hull);
        EnsureSegments(shield);
        return shield;
    }

    private static void EnsureSegments(DHShipShieldComponent shield)
    {
        if (shield.Segments.Count > 0)
            return;

        foreach (var segment in AllSegments)
        {
            shield.Segments.Add(new DHShipShieldSegmentState
            {
                Segment = segment,
                Charge = 40f,
                MaxCharge = 40f,
                Enabled = true,
            });
        }
    }

    private static bool TryGetSegment(DHShipShieldComponent shield, DHShipShieldSegment segment, out int index)
    {
        for (var i = 0; i < shield.Segments.Count; i++)
        {
            if (shield.Segments[i].Segment == segment)
            {
                index = i;
                return true;
            }
        }

        index = -1;
        return false;
    }

    private DHShipShieldSegment PickSegment(EntityUid hull, MapCoordinates? from)
    {
        if (from is not { } origin)
            return _random.Pick(AllSegments);

        var center = _transform.GetWorldPosition(hull);
        var delta = origin.Position - center;
        if (delta.LengthSquared() < 0.01f)
            return _random.Pick(AllSegments);

        // Локальные оси корпуса: направление удара в координатах грида (нос / борт).
        var local = (-_transform.GetWorldRotation(hull)).RotateVec(delta);
        var ax = MathF.Abs(local.X);
        var ay = MathF.Abs(local.Y);

        // Вертикаль в мире (Z) у нас плоская — «сверху/снизу» задаётся отдельно (fromBelow).
        // Из горизонтали: преобладающая ось.
        if (ax >= ay)
            return local.X >= 0f ? DHShipShieldSegment.Bow : DHShipShieldSegment.Stern;

        return local.Y >= 0f ? DHShipShieldSegment.Port : DHShipShieldSegment.Starboard;
    }

    #endregion

    #region Generators / emitters

    private bool GeneratorReady(EntityUid hull, DHShipShieldSegment segment,
        out Entity<DHShipShieldGeneratorComponent>? generator)
    {
        generator = null;
        var query = EntityQueryEnumerator<DHShipShieldGeneratorComponent, TransformComponent, ApcPowerReceiverComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform, out _))
        {
            if (comp.Segment != segment || xform.GridUid is not { } grid || _decks.HullOf(grid) != hull)
                continue;

            if (HasComp<DHCarrierDamagedComponent>(uid))
                continue;

            if (!comp.EmitterInstalled || comp.EmitterBurned)
                continue;

            if (!_power.IsPowered(uid))
                continue;

            generator = (uid, comp);
            return true;
        }

        return false;
    }

    private void BurnEmitter(Entity<DHShipShieldGeneratorComponent> gen)
    {
        if (gen.Comp.EmitterBurned)
            return;

        gen.Comp.EmitterBurned = true;
        gen.Comp.EmitterInstalled = false;
        Spawn(SparksProto, Transform(gen).Coordinates);
        _audio.PlayPvs(BurnSound, gen);
        _popup.PopupEntity(Loc.GetString("dh-ship-shield-emitter-burned"), gen, PopupType.LargeCaution);

        if (Transform(gen).GridUid is { } grid)
        {
            _assault.AnnounceToFaction(DHAssaultFaction.Empire, Loc.GetString("dh-ship-shield-sender"),
                Loc.GetString("dh-ship-shield-announce-burned",
                    ("segment", Loc.GetString(DHShipShieldSegmentLoc.Id(gen.Comp.Segment)))));
        }
    }

    private void OnGeneratorExamined(Entity<DHShipShieldGeneratorComponent> ent, ref ExaminedEvent args)
    {
        var segment = Loc.GetString(DHShipShieldSegmentLoc.Id(ent.Comp.Segment));
        if (ent.Comp.EmitterBurned || !ent.Comp.EmitterInstalled)
            args.PushMarkup(Loc.GetString("dh-ship-shield-generator-examine-burned", ("segment", segment)));
        else if (!_power.IsPowered(ent.Owner) || HasComp<DHCarrierDamagedComponent>(ent))
            args.PushMarkup(Loc.GetString("dh-ship-shield-generator-examine-offline", ("segment", segment)));
        else
            args.PushMarkup(Loc.GetString("dh-ship-shield-generator-examine-ok", ("segment", segment)));
    }

    private void OnGeneratorInteractUsing(Entity<DHShipShieldGeneratorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<DHShipShieldEmitterSpareComponent>(args.Used))
            return;

        args.Handled = true;
        if (ent.Comp.EmitterInstalled && !ent.Comp.EmitterBurned)
        {
            _popup.PopupEntity(Loc.GetString("dh-ship-shield-emitter-already"), ent, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.ReplaceTime,
            new DHShipShieldReplaceEmitterDoAfterEvent(), ent, ent, args.Used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnEmitterReplaced(Entity<DHShipShieldGeneratorComponent> ent,
        ref DHShipShieldReplaceEmitterDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (args.Used is not { } used || !HasComp<DHShipShieldEmitterSpareComponent>(used) ||
            TerminatingOrDeleted(used))
            return;

        QueueDel(used);
        ent.Comp.EmitterInstalled = true;
        ent.Comp.EmitterBurned = false;
        _popup.PopupEntity(Loc.GetString("dh-ship-shield-emitter-replaced"), ent, args.User);
        _audio.PlayPvs(UpSound, ent);
    }

    #endregion

    #region Console UI

    private void OnConsoleOpened(Entity<DHShipShieldConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateConsole(ent);
    }

    private void OnToggleRaised(Entity<DHShipShieldConsoleComponent> ent, ref DHShipShieldToggleRaisedMessage args)
    {
        if (Transform(ent).GridUid is not { } grid)
            return;

        var hull = _decks.HullOf(grid);
        var shield = EnsureShield(hull);
        if (shield.Raised == args.Raised)
        {
            UpdateConsole(ent);
            return;
        }

        shield.Raised = args.Raised;
        _audio.PlayPvs(args.Raised ? UpSound : DownSound, ent);
        _popup.PopupEntity(
            Loc.GetString(args.Raised ? "dh-ship-shield-raised" : "dh-ship-shield-lowered"),
            ent, args.Actor);
        UpdateConsole(ent);
    }

    private void OnToggleSegment(Entity<DHShipShieldConsoleComponent> ent, ref DHShipShieldToggleSegmentMessage args)
    {
        if (Transform(ent).GridUid is not { } grid)
            return;

        var hull = _decks.HullOf(grid);
        var shield = EnsureShield(hull);
        if (!TryGetSegment(shield, args.Segment, out var index))
            return;

        shield.Segments[index].Enabled = args.Enabled;
        UpdateConsole(ent);
    }

    private void UpdateConsoles()
    {
        var query = EntityQueryEnumerator<DHShipShieldConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (_ui.IsUiOpen(uid, DHShipShieldUiKey.Key))
                UpdateConsole((uid, console));
        }
    }

    private void UpdateConsole(Entity<DHShipShieldConsoleComponent> ent)
    {
        if (Transform(ent).GridUid is not { } grid)
            return;

        var hull = _decks.HullOf(grid);
        var shield = EnsureShield(hull);
        EnsureSegments(shield);

        var powered = !TryComp<ApcPowerReceiverComponent>(ent, out var receiver) ||
                      _power.IsPowered(ent.Owner);
        var rows = new List<DHShipShieldSegmentRow>(shield.Segments.Count);
        foreach (var state in shield.Segments)
        {
            var online = GeneratorReady(hull, state.Segment, out var gen);
            var burned = false;
            var installed = true;
            if (FindGenerator(hull, state.Segment) is { } found)
            {
                burned = found.Comp.EmitterBurned;
                installed = found.Comp.EmitterInstalled;
            }

            rows.Add(new DHShipShieldSegmentRow(state.Segment, state.Charge, state.MaxCharge, state.Enabled,
                online, burned, installed));
        }

        _ui.SetUiState(ent.Owner, DHShipShieldUiKey.Key, new DHShipShieldState(shield.Raised, powered, rows));
    }

    private Entity<DHShipShieldGeneratorComponent>? FindGenerator(EntityUid hull, DHShipShieldSegment segment)
    {
        var query = EntityQueryEnumerator<DHShipShieldGeneratorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Segment == segment && xform.GridUid is { } grid && _decks.HullOf(grid) == hull)
                return (uid, comp);
        }

        return null;
    }

    #endregion

    #region Recharge

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var shields = EntityQueryEnumerator<DHShipShieldComponent>();
        while (shields.MoveNext(out var hull, out var shield))
        {
            if (!shield.Raised)
                continue;

            EnsureSegments(shield);
            foreach (var state in shield.Segments)
            {
                if (!state.Enabled || state.Charge >= state.MaxCharge)
                    continue;

                if (!GeneratorReady(hull, state.Segment, out _))
                    continue;

                state.Charge = MathF.Min(state.MaxCharge, state.Charge + shield.RechargePerSecond * seconds);
            }
        }

        UpdateConsoles();
    }

    #endregion

}
