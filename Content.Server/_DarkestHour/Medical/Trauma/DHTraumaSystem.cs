using System.Linq;
using Content.Server._DarkestHour.Medical.Surgery;
using Content.Server.Chat.Systems;
using Content.Shared._DarkestHour.Clothing.ModularArmor;
using Content.Shared._DarkestHour.Medical.Trauma;
using Content.Shared._DarkestHour.Medical.Omnireazin;
using Content.Shared.Alert;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Wieldable.Components;
using Content.Server.Movement.Components;
using Content.Shared.Movement.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Medical.Trauma;

/// <summary>
/// Травмы: распределяет полученный урон по частям тела (по выбранной атакующим зоне или случайно), из этого — переломы,
/// внутреннее кровотечение, осколки, повреждение органов, отрыв конечностей и боль. Раз в секунду применяет последствия:
/// потерю крови, замедление, выпадение предметов из сломанной руки, болевой шок и потерю сознания.
/// </summary>
public sealed partial class DHTraumaSystem : EntitySystem
{
    // Навык «Медицина» (план осады п. 12): жгут, шина, игла, повязки — быстрее у обученных.
    private static readonly ProtoId<Content.Shared._DarkestHour.Skills.DHSkillPrototype> MedicalSkill = "DHSkillMedical";

    [Dependency] private Content.Shared._DarkestHour.Skills.DHSkillsSystem _skills = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DetachableOrganSystem _detachable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private DHPainVoiceSystem _painVoice = default!;
    [Dependency] private Content.Server._DarkestHour.Medical.Stims.DHCombatStimSystem _stims = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHVitalOrgansSystem _vital = default!;
    [Dependency] private Content.Server._DarkestHour.Medical.Implants.DHImplantSystem _implants = default!;

    [Dependency] private EntityQuery<OrganComponent> _organQuery = default!;

    private static readonly string[] BruteTypes = { "Blunt", "Slash", "Piercing" };
    private static readonly string[] BurnTypes = { "Heat", "Cold", "Shock", "Caustic" };

    /// <summary>
    /// Случайное попадание (решение автора 2026-11-06): голова 10 %, руки с кистями 23 %, ноги со стопами 25 %,
    /// торс — остальное. Издалека прицелиться в голову, минуя броню, нельзя — только повысить шанс прицелом.
    /// </summary>
    private static readonly (string Part, float Weight)[] RandomWeights =
    {
        ("Torso", 42f), ("Head", 10f),
        ("ArmLeft", 9f), ("ArmRight", 9f), ("HandLeft", 2.5f), ("HandRight", 2.5f),
        ("LegLeft", 10f), ("LegRight", 10f), ("FootLeft", 2.5f), ("FootRight", 2.5f),
    };

    /// <summary>С какого расстояния (тайлов) прицельная зона перестаёт работать «напрямую» и попадание случайное.</summary>
    private const float AimedRange = 4f;

    private static readonly SoundSpecifier FractureSound = new SoundPathSpecifier("/Audio/Effects/bone_rattle.ogg");
    private static readonly SoundSpecifier SeverSound = new SoundCollectionSpecifier("gib");
    private static readonly EntProtoId ForcedSleep = "StatusEffectForcedSleeping";
    private static readonly ProtoId<AlertPrototype> PainAlert = "DHPain";
    private static readonly ProtoId<AlertPrototype> FractureAlert = "DHFracture";
    private static readonly ProtoId<AlertPrototype> InternalBleedingAlert = "DHInternalBleeding";
    private static readonly ProtoId<AlertPrototype> ShrapnelAlert = "DHShrapnel";
    private static readonly ProtoId<AlertPrototype> TourniquetAlert = "DHTourniquet";
    private static readonly ProtoId<AlertPrototype> OrganFailureAlert = "DHOrganFailure";
    private static readonly ProtoId<AlertPrototype> PainSuppressedAlert = "DHPainSuppressed";
    private static readonly ProtoId<AlertPrototype> OmnireazinAlert = "DHOmnireazin";
    private static readonly ProtoId<AlertPrototype> PhantomPainAlert = "DHPhantomPain";
    private static readonly ProtoId<AlertPrototype> OverdoseAlert = "DHOverdose";

    private const float MeleeRange = 1.6f;
    private const float MeleeAccuracy = 0.85f;
    private const float RangedAccuracy = 0.6f;

    public const float PainMild = 30f;
    public const float PainModerate = 60f;
    public const float PainShock = 90f;
    public const float PainUnconscious = 120f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHTraumaComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<DHTraumaComponent, OrganRemovedFromEvent>(OnOrganRemoved);
        SubscribeLocalEvent<DHTraumaComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<DHSplintComponent, AfterInteractEvent>(OnSplintAfterInteract);
        SubscribeLocalEvent<DHTraumaComponent, DHSplintDoAfterEvent>(OnSplintDoAfter);

        InitializeFieldMedicine();
        InitializeGore();
        InitializeBrain();
        InitializeBreathing();
        InitializeProsthetics();
    }

    #region Damage

    private void OnDamageChanged(Entity<DHTraumaComponent> ent, ref DamageChangedEvent args)
    {
        // Вскрики при попадании. Отдельная подписка на (DHTrauma, DamageChanged) в другой системе запрещена движком,
        // а широковещательную DamageChangedEvent не получает (событие направленное) — поэтому вызов отсюда.
        _painVoice.OnDamaged(ent, args);

        if (args.DamageDelta is not { } delta)
            return;

        var brute = Positive(delta, BruteTypes);
        var burn = Positive(delta, BurnTypes);

        // Смертельный урон после обезглавливания травм не добавляет.
        if (args.DamageIncreased && brute + burn > 0.5f && !_killing)
        {
            ApplyHit(ent, delta, brute, burn, args.Origin);

            // Урон от взрыва, задевшего тело в этот тик: может оторвать конечность или голову.
            if (ent.Comp.ExplosionTick == _timing.CurTick && !TerminatingOrDeleted(ent))
            {
                TryBlastBrainInjury(ent, brute);
                TryExplosionSever(ent, brute);
            }
        }

        Sync(ent);
    }

    private static float Positive(DamageSpecifier delta, string[] types)
    {
        var sum = 0f;
        foreach (var type in types)
        {
            if (delta.DamageDict.TryGetValue(type, out var value) && value > 0)
                sum += value.Float();
        }

        return sum;
    }

    private static float Get(DamageSpecifier delta, string type)
    {
        return delta.DamageDict.TryGetValue(type, out var value) && value > 0 ? value.Float() : 0f;
    }

    private void ApplyHit(Entity<DHTraumaComponent> ent, DamageSpecifier delta, float brute, float burn, EntityUid? origin)
    {
        var organs = GetOrgans(ent);
        var far = origin is { } o && o != ent.Owner &&
                  !_transform.InRange(Transform(o).Coordinates, Transform(ent).Coordinates, MeleeRange);

        var picked = ent.Comp.PendingHitPart != null && ent.Comp.PendingHitTick == _timing.CurTick
            ? ent.Comp.PendingHitPart
            : PickPart(ent, origin, far);
        ent.Comp.PendingHitPart = null;
        var category = ResolvePresent(picked, organs);
        if (category == null)
            return;

        // Куда пришёлся удар — для пятен крови на снаряжении (DHBloodStainSystem).
        var hitEv = new DHPartHitEvent(category, brute, origin);
        RaiseLocalEvent(ent, ref hitEv);

        var part = GetPart(ent.Comp, category);
        var maxBefore = MaxOf(ent.Comp, category);
        var overflow = MathF.Max(0f, part.Brute + brute - maxBefore) - MathF.Max(0f, part.Brute - maxBefore);
        part.Brute += brute;
        part.Burn += burn;

        // Удар по конечности отдаётся в тело (решение автора 2026-10-30): часть урона — в торс и голову, а всё, что
        // сверх прочности конечности, — почти целиком. Отстрелить руку или ногу без последствий нельзя.
        if (category != "Torso" && category != "Head")
            TransferFromLimb(ent, organs, brute, overflow);

        // Протез: удар отдаётся в тело, но сам не кровит, не ломается и не болит (план осады п. 18).
        if (IsProsthetic(organs, category))
            return;

        var blunt = Get(delta, "Blunt");
        var slash = Get(delta, "Slash");
        var piercing = Get(delta, "Piercing");
        var max = MaxOf(ent.Comp, category);
        var partName = PartName(category);

        var fracturedBefore = part.Fracture;

        // Перелом: от тупых ударов, пуль и уже сильно избитой части.
        if (!part.Fracture && brute >= 8f)
        {
            var chance = blunt / 50f + piercing / 120f + (part.Brute > max ? 0.15f : 0f);
            if (_random.Prob(Math.Clamp(chance, 0f, 0.7f)))
            {
                part.Fracture = true;
                part.Splinted = false;
                _audio.PlayPvs(FractureSound, ent);
                _popup.PopupEntity(Loc.GetString("dh-trauma-fracture-self", ("part", partName)), ent, ent, PopupType.LargeCaution);
            }
        }

        // Внутреннее кровотечение: сильные тупые и проникающие удары.
        if (brute >= 12f)
        {
            var chance = blunt * 0.012f + piercing * 0.015f + slash * 0.006f;
            if (_random.Prob(Math.Clamp(chance, 0f, 0.6f)))
                part.InternalBleeding = MathF.Min(2f, part.InternalBleeding + 0.4f);
        }

        // Осколки и пули остаются в теле при попадании издалека.
        if (far && piercing >= 10f && part.Shrapnel < 5 && _random.Prob(0.3f))
            part.Shrapnel++;

        // Органы внутри головы и торса.
        if (brute >= 10f && DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
        {
            var chance = piercing * 0.02f + blunt * 0.008f + slash * 0.006f;
            var present = inside.Where(c => organs.ContainsKey(c)).ToList();
            if (present.Count > 0 && _random.Prob(Math.Clamp(chance, 0f, 0.7f)))
                DamageOrgan(ent, _random.Pick(present), brute * 0.6f);
        }

        ent.Comp.PainSpike = MathF.Min(100f, ent.Comp.PainSpike + brute * 0.8f + burn * 0.6f);

        // Черепно-мозговая травма, нервы, спинной мозг (план осады п. 18).
        if (category == "Head")
            TryBrainInjury(ent, part, brute, blunt, piercing, part.Fracture);
        TryNerveDamage(ent, category, part, slash, piercing, part.Fracture && !fracturedBefore);
        TrySpinalInjury(ent, category, brute, blunt, piercing, ent.Comp.ExplosionTick == _timing.CurTick);
        TryChestInjury(ent, category, piercing, blunt, part.Fracture && !fracturedBefore);
        TryDeepBurn(ent, category, part, burn);
        TryFaceInjury(ent, category, part, brute, burn);

        // Неразорвавшийся боеприпас: застрять от взрыва или сдетонировать от удара (план осады п. 18).
        var explosion = ent.Comp.ExplosionTick == _timing.CurTick;
        if (!TryJoltUnexploded(ent, category, part, blunt, explosion))
            TryUnexploded(ent, category, part, brute, explosion);
        TryAirwayInjury(ent, category, part, brute, burn, blunt, slash);

        // Обезглавливание: тяжёлый рубящий или дробящий удар по разбитой голове (редко).
        if (category == "Head" && ShouldDecapitate(part, max, slash, blunt) &&
            organs.TryGetValue(category, out var head))
        {
            Sever(ent, category, head);
            return;
        }

        // Отрыв конечности: часть разбита вдвое сверх прочности и удар рубящий или очень тяжёлый.
        if (category != "Torso" && category != "Head" &&
            part.Brute >= max * 2f && (slash >= 15f || blunt >= 25f) && _random.Prob(0.25f) &&
            organs.TryGetValue(category, out var limb))
        {
            Sever(ent, category, limb);
        }
    }

    /// <summary>Доля урона конечности, уходящая в тело, и доля урона сверх её прочности.</summary>
    private const float LimbTransfer = 0.3f;
    private const float LimbOverflowTransfer = 0.6f;

    /// <summary>
    /// Перенос урона с конечности на торс (80%) и голову (20%): учёт по частям (общий урон тела уже нанесён) и броски
    /// травм торса — внутреннее кровотечение и органы.
    /// </summary>
    private void TransferFromLimb(Entity<DHTraumaComponent> ent, Dictionary<string, EntityUid> organs, float brute, float overflow)
    {
        var amount = (brute - overflow) * LimbTransfer + overflow * LimbOverflowTransfer;
        if (amount < 1f)
            return;

        if (organs.ContainsKey("Torso"))
        {
            var torsoAmount = amount * 0.8f;
            var torso = GetPart(ent.Comp, "Torso");
            torso.Brute += torsoAmount;

            if (torsoAmount >= 8f && _random.Prob(Math.Clamp(torsoAmount * 0.01f, 0f, 0.3f)))
                torso.InternalBleeding = MathF.Min(2f, torso.InternalBleeding + 0.2f);

            if (torsoAmount >= 10f && DHTraumaConstants.OrgansIn.TryGetValue("Torso", out var inside))
            {
                var present = inside.Where(c => organs.ContainsKey(c)).ToList();
                if (present.Count > 0 && _random.Prob(Math.Clamp(torsoAmount * 0.01f, 0f, 0.3f)))
                    DamageOrgan(ent, _random.Pick(present), torsoAmount * 0.4f);
            }
        }

        if (organs.ContainsKey("Head"))
            GetPart(ent.Comp, "Head").Brute += amount * 0.2f;
    }

    /// <summary>
    /// Выбирает часть тела для удара заранее, до брони (модульная броня защищает часть, в которую попали), и
    /// запоминает её: травмы этого же удара придутся туда же. Без травм — просто случайная часть.
    /// </summary>
    public string PickHitPart(EntityUid target, EntityUid? origin)
    {
        var far = origin is { } o && o != target && Exists(o) &&
                  !_transform.InRange(Transform(o).Coordinates, Transform(target).Coordinates, MeleeRange);

        if (!TryComp<DHTraumaComponent>(target, out var trauma))
            return PickPart((target, null!), origin, far);

        var part = PickPart((target, trauma), origin, far);
        part = ResolvePresent(part, GetOrgans(target)) ?? part;
        trauma.PendingHitPart = part;
        trauma.PendingHitTick = _timing.CurTick;
        return part;
    }

    /// <summary>
    /// Куда пришёлся удар. Вблизи (рукопашная и стрельба ближе <see cref="AimedRange"/> тайлов) — в выбранную атакующим
    /// зону с точностью, иначе случайно. Дальше — случайно по <see cref="RandomWeights"/>, но вес выбранной зоны
    /// умножается прицелом оружия в руках (<see cref="AimMultiplier"/>): без прицела голова — 10 %.
    /// </summary>
    private string PickPart(Entity<DHTraumaComponent> ent, EntityUid? origin, bool far)
    {
        string? aimed = null;
        var multiplier = 1f;
        if (origin is { } attacker && attacker != ent.Owner && Exists(attacker) &&
            TryComp<DHTargetingComponent>(attacker, out var targeting))
        {
            var close = !far || _transform.InRange(Transform(attacker).Coordinates, Transform(ent).Coordinates, AimedRange);
            if (close)
            {
                if (_random.Prob(far ? RangedAccuracy : MeleeAccuracy))
                    return targeting.Target;
            }
            else
            {
                aimed = targeting.Target;
                multiplier = AimMultiplier(attacker);
            }
        }

        var total = 0f;
        foreach (var (part, weight) in RandomWeights)
        {
            total += part == aimed ? weight * multiplier : weight;
        }

        var roll = _random.NextFloat() * total;
        foreach (var (part, weight) in RandomWeights)
        {
            roll -= part == aimed ? weight * multiplier : weight;
            if (roll <= 0f)
                return part;
        }

        return "Torso";
    }

    /// <summary>
    /// Во сколько раз прицел повышает шанс попасть в выбранную зону издалека: по смещению обзора прицела в руках
    /// (если прицел требует хвата двумя руками — только в двух руках). Коллиматор ×1,4, 3x ×1,9, 4x ×2,6, 8x ×3,6,
    /// 16x ×4,6; без прицела ×1.
    /// </summary>
    private float AimMultiplier(EntityUid attacker)
    {
        var best = 1f;
        foreach (var held in _hands.EnumerateHeld(attacker))
        {
            if (!TryComp<EyeCursorOffsetComponent>(held, out var optic))
                continue;

            if (HasComp<CursorOffsetRequiresWieldComponent>(held) &&
                (!TryComp<WieldableComponent>(held, out var wield) || !wield.Wielded))
            {
                continue;
            }

            best = MathF.Max(best, 1f + 0.4f * optic.MaxOffset);
        }

        return best;
    }

    /// <summary>Если части тела нет (отрублена), удар приходится на ближайшую родительскую.</summary>
    private static string? ResolvePresent(string category, Dictionary<string, EntityUid> organs)
    {
        var current = category;
        for (var i = 0; i < 4; i++)
        {
            if (organs.ContainsKey(current))
                return current;

            if (!DHTraumaConstants.ParentOf.TryGetValue(current, out var parent))
                return null;

            current = parent;
        }

        return null;
    }

    /// <summary>Урон частей тела не может превышать общий урон тела (лечение уменьшает его пропорционально).</summary>
    private void Sync(Entity<DHTraumaComponent> ent)
    {
        var groups = _damageable.GetDamagePerGroup(ent.Owner);
        var totalBrute = groups.TryGetValue("Brute", out var b) ? b.Float() : 0f;
        var totalBurn = groups.TryGetValue("Burn", out var u) ? u.Float() : 0f;

        var sumBrute = ent.Comp.Parts.Values.Sum(p => p.Brute);
        var sumBurn = ent.Comp.Parts.Values.Sum(p => p.Burn);

        if (sumBrute > totalBrute + 0.01f)
        {
            var k = sumBrute > 0f ? totalBrute / sumBrute : 0f;
            foreach (var part in ent.Comp.Parts.Values)
                part.Brute *= k;
        }

        if (sumBurn > totalBurn + 0.01f)
        {
            var k = sumBurn > 0f ? totalBurn / sumBurn : 0f;
            foreach (var part in ent.Comp.Parts.Values)
                part.Burn *= k;
        }

        foreach (var (category, part) in ent.Comp.Parts.ToList())
        {
            if (part.IsEmpty)
                ent.Comp.Parts.Remove(category);
        }
    }

    private void DamageOrgan(Entity<DHTraumaComponent> ent, string organ, float amount)
    {
        var before = ent.Comp.Organs.TryGetValue(organ, out var b0) ? b0 : 0f;
        var after = MathF.Min(ent.Comp.OrganMaxDamage, before + amount);
        ent.Comp.Organs[organ] = after;

        if (before < ent.Comp.OrganMaxDamage && after >= ent.Comp.OrganMaxDamage)
        {
            _popup.PopupEntity(Loc.GetString("dh-trauma-organ-failing-self"), ent, ent, PopupType.LargeCaution);
            _vital.Recalculate(ent.Owner);
        }
    }

    private void Sever(Entity<DHTraumaComponent> ent, string category, EntityUid limb)
    {
        if (_detachable.Detach(limb) is not { } detached)
            return;

        _audio.PlayPvs(SeverSound, ent);
        _popup.PopupEntity(Loc.GetString("dh-trauma-severed", ("target", ent.Owner), ("part", PartName(category))),
            ent, PopupType.LargeCaution);
        _bloodstream.TryModifyBleedAmount(ent.Owner, 5f);
        ent.Comp.PainSpike = 100f;

        // Отлетает в сторону.
        _transform.SetCoordinates(detached, Transform(ent).Coordinates.Offset(_random.NextVector2(0.6f)));
        AfterSever(ent, category, detached);
    }

    private void OnOrganRemoved(Entity<DHTraumaComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (!_organQuery.TryComp(args.Organ, out var organ) || organ.Category is not { } category)
            return;

        // Вместе с органом или конечностью уходят и их повреждения; новый (пересаженный) орган — целый.
        ent.Comp.Organs.Remove(category);
        if (category == "Eyes")
            ent.Comp.EyesLost = true;
        ent.Comp.Parts.Remove(category);
    }

    #endregion

    #region Update

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DHTraumaComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextUpdate)
                continue;

            comp.NextUpdate = now + comp.Interval;
            UpdateReviveState((uid, comp));

            if (comp.Parts.Count == 0 && comp.Organs.Count == 0 && !comp.BrainInjury && comp.Spinal == DHSpinalInjury.None &&
                comp.FireRateModifier >= 1f && comp.Pneumothorax <= 0f && !comp.AirwayBlocked && comp.EyeMinApplied < 0 && !comp.EyesLost && comp.PainSpike <= 0f && MathF.Abs(comp.SpeedModifier - 1f) < 0.01f &&
                comp.ExtraPain <= 0f && comp.PhantomPain <= 0f)
            {
                comp.Pain = 0f;
                UpdateSummary((uid, comp));
                continue;
            }

            if (!_mobState.IsDead(uid))
                Tick((uid, comp), now);

            UpdateSummary((uid, comp));
        }
    }

    /// <summary>Алерты: боль по степеням (лёгкая → без сознания) и перелом (с шиной / без).</summary>
    private void UpdateAlerts(Entity<DHTraumaComponent> ent)
    {
        var comp = ent.Comp;
        short? pain = comp.Pain switch
        {
            >= PainUnconscious => 3,
            >= PainShock => 2,
            >= PainModerate => 1,
            >= PainMild => 0,
            _ => null,
        };

        if (pain is { } painSeverity && !_mobState.IsDead(ent))
            _alerts.ShowAlert(ent.Owner, PainAlert, painSeverity);
        else
            _alerts.ClearAlert(ent.Owner, PainAlert);

        var fractured = false;
        var unsplinted = false;
        foreach (var part in comp.Parts.Values)
        {
            if (!part.Fracture)
                continue;

            fractured = true;
            unsplinted |= !part.Splinted;
        }

        if (fractured)
            _alerts.ShowAlert(ent.Owner, FractureAlert, (short) (unsplinted ? 1 : 0));
        else
            _alerts.ClearAlert(ent.Owner, FractureAlert);

        var dead = _mobState.IsDead(ent);
        var now = _timing.CurTime;

        // Внутреннее кровотечение: сколько частей кровоточит (1, 2, 3+).
        var bleeding = comp.Parts.Values.Count(p => p.InternalBleeding > 0f);
        Toggle(ent, InternalBleedingAlert, bleeding > 0 && !dead, (short) Math.Min(2, bleeding - 1));

        // Осколки: 1, 2–3, 4+.
        var shrapnel = comp.Parts.Values.Sum(p => p.Shrapnel);
        Toggle(ent, ShrapnelAlert, shrapnel > 0 && !dead, (short) (shrapnel >= 4 ? 2 : shrapnel >= 2 ? 1 : 0));

        // Жгут: таймер до отмирания по самому раннему жгуту.
        TimeSpan? since = null;
        foreach (var part in comp.Parts.Values)
        {
            if (part.Tourniquet != null && (since == null || part.TourniquetSince < since))
                since = part.TourniquetSince;
        }

        if (since is { } start && !dead)
            _alerts.ShowAlert(ent.Owner, TourniquetAlert, cooldown: (start, start + TourniquetSafe));
        else
            _alerts.ClearAlert(ent.Owner, TourniquetAlert);

        // Отказ органа.
        var failing = comp.Organs.Values.Any(d => d >= comp.OrganMaxDamage);
        Toggle(ent, OrganFailureAlert, failing && !dead);

        // Обезболен (морфин, кетамин, омниреазин…) — пока действует подавление.
        Toggle(ent, PainSuppressedAlert, !dead && comp.PainSuppression > 0f && now < comp.PainSuppressionUntil);

        // Омниреазин: действует / откат боли.
        var omniActive = TryComp<DHOmnireazinComponent>(ent, out var omni) && omni.Active;
        if (!dead && omniActive)
            _alerts.ShowAlert(ent.Owner, OmnireazinAlert, 0);
        else if (!dead && comp.ExtraPain > 5f && omni != null)
            _alerts.ShowAlert(ent.Owner, OmnireazinAlert, 1);
        else
            _alerts.ClearAlert(ent.Owner, OmnireazinAlert);

        Toggle(ent, PhantomPainAlert, !dead && comp.PhantomPain > 0f);

        // Передозировка: любой реагент в крови выше своего порога.
        Toggle(ent, OverdoseAlert, !dead && Overdosed(ent));
    }

    private void Toggle(EntityUid uid, ProtoId<AlertPrototype> alert, bool show, short? severity = null)
    {
        if (show)
            _alerts.ShowAlert(uid, alert, severity);
        else
            _alerts.ClearAlert(uid, alert);
    }

    private bool Overdosed(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood) ||
            !_solutions.TryGetSolution(uid, blood.BloodSolutionName, out _, out var solution))
        {
            return false;
        }

        foreach (var reagent in solution.Contents)
        {
            if (_proto.TryIndex<ReagentPrototype>(reagent.Reagent.Prototype, out var proto) &&
                proto.DHOverdose is { } limit && reagent.Quantity >= limit)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Снимок для медсканера: кукла по зонам + глобальные строки (боль, реанимация…).
    /// Находки по частям уходят в <see cref="DHTraumaComponent.AnalyzerParts"/>, а не в общий список.
    /// </summary>
    private void UpdateSummary(Entity<DHTraumaComponent> ent)
    {
        UpdateAlerts(ent);
        var comp = ent.Comp;
        var lines = new List<string>();
        var organs = GetOrgans(ent);
        var analyzerParts = new List<DHAnalyzerPartStatus>(DHTraumaConstants.Parts.Length);

        foreach (var category in DHTraumaConstants.Parts)
        {
            var present = organs.ContainsKey(category);
            var findings = new List<string>();
            DHPartTrauma? part = null;
            if (comp.Parts.TryGetValue(category, out var stored))
                part = stored;

            if (part != null)
            {
                if (part.Brute >= 1f || part.Burn >= 1f)
                {
                    findings.Add(Loc.GetString("dh-trauma-desc-damage",
                        ("brute", (int) part.Brute), ("burn", (int) part.Burn)));
                }

                if (part.Fracture)
                    findings.Add(Loc.GetString(part.Splinted ? "dh-trauma-desc-fracture-splinted" : "dh-trauma-desc-fracture"));
                if (part.InternalBleeding > 0f)
                    findings.Add(Loc.GetString("dh-trauma-desc-internal-bleeding"));
                if (part.Shrapnel > 0)
                    findings.Add(Loc.GetString("dh-trauma-desc-shrapnel", ("count", part.Shrapnel)));
                if (part.Nerve)
                    findings.Add(Loc.GetString("dh-trauma-desc-nerve"));
                if (part.DeepBurn)
                    findings.Add(Loc.GetString("dh-trauma-desc-deep-burn"));
                if (part.Unexploded)
                    findings.Add(Loc.GetString("dh-trauma-desc-unexploded"));
                AddTourniquetFindings(part, findings);
            }

            if (category == "Head" && comp.BrainInjury)
                findings.Add(Loc.GetString("dh-trauma-desc-brain-injury"));
            if (category == "Head" && comp.Disfigured)
                findings.Add(Loc.GetString("dh-trauma-desc-disfigured"));
            if (category == "Torso" && comp.Spinal != DHSpinalInjury.None)
                findings.Add(SpinalFinding(comp));
            AddBreathingFindings(comp, category, findings);

            if (DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
            {
                foreach (var organ in inside)
                {
                    if (!comp.Organs.TryGetValue(organ, out var damage) || damage < 1f)
                        continue;

                    var organName = Loc.TryGetString($"dh-trauma-organ-{organ}", out var n) ? n : organ;
                    findings.Add(Loc.GetString(damage >= comp.OrganMaxDamage ? "dh-trauma-desc-organ-failing" : "dh-trauma-desc-organ-damaged",
                        ("organ", organName), ("percent", (int) (damage / comp.OrganMaxDamage * 100f))));
                }
            }

            if (!present)
                findings.Insert(0, Loc.GetString("dh-trauma-desc-missing"));

            analyzerParts.Add(new DHAnalyzerPartStatus
            {
                Category = category,
                Severity = ClassifyAnalyzerSeverity(comp, category, part, present),
                Brute = part?.Brute ?? 0f,
                Burn = part?.Burn ?? 0f,
                Findings = findings,
            });
        }

        var painKey = comp.Pain switch
        {
            >= PainUnconscious => "dh-trauma-analyzer-pain-unconscious",
            >= PainShock => "dh-trauma-analyzer-pain-shock",
            >= PainModerate => "dh-trauma-analyzer-pain-moderate",
            >= PainMild => "dh-trauma-analyzer-pain-mild",
            _ => null,
        };
        if (painKey != null)
            lines.Add(Loc.GetString(painKey));

        AddReviveSummary(ent, lines);
        _implants.AddSummary(ent, lines);
        _stims.AddSummary(ent, lines);

        if (lines.SequenceEqual(comp.Summary) && AnalyzerPartsEqual(comp.AnalyzerParts, analyzerParts))
            return;

        comp.Summary = lines;
        comp.AnalyzerParts = analyzerParts;
        Dirty(ent);
    }

    private static bool AnalyzerPartsEqual(List<DHAnalyzerPartStatus> a, List<DHAnalyzerPartStatus> b)
    {
        if (a.Count != b.Count)
            return false;

        for (var i = 0; i < a.Count; i++)
        {
            var left = a[i];
            var right = b[i];
            if (left.Category != right.Category ||
                left.Severity != right.Severity ||
                MathF.Abs(left.Brute - right.Brute) > 0.5f ||
                MathF.Abs(left.Burn - right.Burn) > 0.5f ||
                !left.Findings.SequenceEqual(right.Findings))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Цвет зоны на кукле: отсутствует / тяжёлая / умеренная / здоровая.</summary>
    private static DHAnalyzerPartSeverity ClassifyAnalyzerSeverity(
        DHTraumaComponent comp,
        string category,
        DHPartTrauma? part,
        bool present)
    {
        if (!present)
            return DHAnalyzerPartSeverity.Missing;

        var max = MaxOf(comp, category);
        var damage = (part?.Brute ?? 0f) + (part?.Burn ?? 0f);
        var ratio = max > 0f ? damage / max : 0f;

        var severeInjury =
            part is { Fracture: true, Splinted: false } ||
            part is { InternalBleeding: > 0.5f } ||
            part is { DeepBurn: true } ||
            part is { Unexploded: true } ||
            (category == "Head" && comp.BrainInjury) ||
            (category == "Head" && comp.AirwayBlocked) ||
            (category == "Torso" && comp.Pneumothorax >= 0.45f) ||
            (category == "Torso" && comp.Spinal != DHSpinalInjury.None) ||
            OrganFailingIn(comp, category);

        if (ratio >= 0.6f || severeInjury)
            return DHAnalyzerPartSeverity.Severe;

        var moderateInjury =
            part is { Fracture: true } ||
            part is { InternalBleeding: > 0f } ||
            part is { Shrapnel: > 0 } ||
            part is { Nerve: true } ||
            part is { Tourniquet: not null } ||
            (category == "Head" && comp.Disfigured) ||
            (category == "Torso" && comp.Pneumothorax > 0f) ||
            OrganDamagedIn(comp, category);

        if (ratio >= 0.2f || moderateInjury)
            return DHAnalyzerPartSeverity.Moderate;

        return DHAnalyzerPartSeverity.Ok;
    }

    private static bool OrganDamagedIn(DHTraumaComponent comp, string category)
    {
        if (!DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
            return false;

        foreach (var organ in inside)
        {
            if (comp.Organs.TryGetValue(organ, out var damage) && damage >= 1f)
                return true;
        }

        return false;
    }

    private static bool OrganFailingIn(DHTraumaComponent comp, string category)
    {
        if (!DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
            return false;

        foreach (var organ in inside)
        {
            if (comp.Organs.TryGetValue(organ, out var damage) && damage >= comp.OrganMaxDamage)
                return true;
        }

        return false;
    }

    private void Tick(Entity<DHTraumaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;

        // Кровопотеря: внутреннее кровотечение и осколки.
        // Под жгутом конечность (и её кисть/стопа) не кровоточит.
        var bloodLoss = 0f;
        foreach (var (category, part) in comp.Parts)
        {
            if (Compressed(comp, category))
                continue;

            bloodLoss += part.InternalBleeding + part.Shrapnel * 0.05f;
        }

        TickTourniquets(ent, now);
        TickBloodCough(ent, now);

        if (now < comp.BleedingSlowedUntil)
            bloodLoss *= 0.25f;

        // Имплант «Гемостат» (план осады п. 29).
        bloodLoss *= _implants.BleedFactor(ent, bloodLoss > 0f);

        if (bloodLoss > 0f)
            _bloodstream.TryModifyBloodLevel(ent.Owner, FixedPoint2.New(-bloodLoss));

        // Боль.
        comp.PainSpike = MathF.Max(0f, comp.PainSpike - 8f);
        comp.ExtraPain = MathF.Max(0f, comp.ExtraPain - comp.ExtraPainDecay * (float) comp.Interval.TotalSeconds);
        var pain = CalculatePain(comp) + TourniquetPain(comp, now) + comp.ExtraPain;
        // Имплант «Тишина»: боль до порога не чувствуется (план осады п. 29).
        pain = MathF.Max(0f, pain - _implants.PainSuppression(ent, pain));
        if (now < comp.PainSuppressionUntil)
            pain = MathF.Max(0f, pain - comp.PainSuppression);
        // Фантомная боль (омниреазин) обезболиванию не поддаётся.
        comp.Pain = pain + comp.PhantomPain;

        var incapacitated = _mobState.IsIncapacitated(ent);
        TickBrain(ent, incapacitated);
        TickNerves(ent, incapacitated);
        TickBreathing(ent, now, incapacitated);
        TickBurns(ent);

        // Переломы и нервы ног — замедление; рук — выпадают предметы; черепа — головокружение.
        var speed = 1f;
        speed *= SideSpeed(comp, "LegLeft", "FootLeft");
        speed *= SideSpeed(comp, "LegRight", "FootRight");
        TickSpinal(ent, now, ref speed);
        speed *= _implants.SpeedBonus(ent, comp.Spinal == DHSpinalInjury.None);

        if (!incapacitated)
        {
            DropFromBrokenHand(ent, "ArmLeft", "HandLeft", "left");
            DropFromBrokenHand(ent, "ArmRight", "HandRight", "right");

            if (comp.Parts.TryGetValue("Head", out var head) && head.Fracture && _random.Prob(0.05f))
            {
                _jitter.DoJitter(ent, TimeSpan.FromSeconds(3), true);
                _popup.PopupEntity(Loc.GetString("dh-trauma-skull-dizzy"), ent, ent, PopupType.SmallCaution);
            }

            ApplyPainEffects(ent, pain);
        }

        if (pain >= PainModerate)
            speed *= 0.85f;

        if (MathF.Abs(speed - comp.SpeedModifier) > 0.01f)
        {
            comp.SpeedModifier = speed;
            Dirty(ent);
            _movement.RefreshMovementSpeedModifiers(ent.Owner);
        }
    }

    private float CalculatePain(DHTraumaComponent comp)
    {
        var pain = comp.PainSpike;
        foreach (var (category, part) in comp.Parts)
        {
            // Нерв повреждён — боль из этой части не доходит (можно незаметно истечь кровью).
            if (part.Nerve)
                continue;

            pain += DeepBurnPainOf(part);
            if (part.Unexploded)
                pain += UnexplodedPain;

            var max = MaxOf(comp, category);
            pain += MathF.Min(part.Brute * 0.5f + part.Burn * 0.7f, max);
            if (part.Fracture)
                pain += part.Splinted ? 8f : 25f;
            if (part.InternalBleeding > 0f)
                pain += 10f;
            pain += part.Shrapnel * 6f;
        }

        foreach (var damage in comp.Organs.Values)
        {
            pain += damage * 0.3f;
        }

        return pain;
    }

    private static float SideSpeed(DHTraumaComponent comp, string leg, string foot)
    {
        var worst = 1f;
        foreach (var category in new[] { leg, foot })
        {
            if (!comp.Parts.TryGetValue(category, out var part))
                continue;

            if (part.Fracture)
                worst = MathF.Min(worst, part.Splinted ? 0.85f : 0.6f);
            if (part.Nerve)
                worst = MathF.Min(worst, NerveLegSpeed);
        }

        return worst;
    }

    private void DropFromBrokenHand(Entity<DHTraumaComponent> ent, string arm, string hand, string handId)
    {
        var broken = (ent.Comp.Parts.TryGetValue(arm, out var a) && a.Fracture && !a.Splinted) ||
                     (ent.Comp.Parts.TryGetValue(hand, out var h) && h.Fracture && !h.Splinted);

        if (!broken || !_random.Prob(0.04f))
            return;

        if (_hands.TryDrop(ent.Owner, handId))
            _popup.PopupEntity(Loc.GetString("dh-trauma-hand-drop"), ent, ent, PopupType.SmallCaution);
    }

    private void ApplyPainEffects(Entity<DHTraumaComponent> ent, float pain)
    {
        if (pain >= PainUnconscious)
        {
            // Потеря сознания от боли: держится, пока боль не спадёт (обезболивание, лечение).
            if (!_status.HasEffectComp<ForcedSleepingStatusEffectComponent>(ent))
                _popup.PopupEntity(Loc.GetString("dh-trauma-pain-faint"), ent, ent, PopupType.LargeCaution);

            _status.TryUpdateStatusEffectDuration(ent, ForcedSleep, TimeSpan.FromSeconds(3));
            return;
        }

        if (pain >= PainShock)
        {
            if (_random.Prob(0.12f))
            {
                _stun.TryKnockdown(ent.Owner, TimeSpan.FromSeconds(2));
                _jitter.DoJitter(ent, TimeSpan.FromSeconds(2), true);
                _popup.PopupEntity(Loc.GetString("dh-trauma-pain-shock"), ent, ent, PopupType.LargeCaution);
            }

            if (_random.Prob(0.05f))
                _chat.TryEmoteWithChat(ent, "DHPainScream");
            return;
        }

        if (pain >= PainModerate)
        {
            if (_random.Prob(0.08f))
                _popup.PopupEntity(Loc.GetString("dh-trauma-pain-moderate"), ent, ent, PopupType.MediumCaution);
            return;
        }

        if (pain >= PainMild && _random.Prob(0.05f))
            _popup.PopupEntity(Loc.GetString("dh-trauma-pain-mild"), ent, ent, PopupType.Small);
    }

    #endregion

    #region API

    /// <summary>Повредить внутренний орган (боевые стимуляторы: сердце, лёгкие, мозг).</summary>
    public void InjureOrgan(EntityUid uid, string organ, float amount)
    {
        if (amount > 0f && TryComp<DHTraumaComponent>(uid, out var comp))
            DamageOrgan((uid, comp), organ, amount);
    }

    /// <summary>Открыть пневмоторакс, если его ещё нет (передозировка O⁴ обжигает лёгкие).</summary>
    public void CausePneumothorax(EntityUid uid)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp) || comp.Pneumothorax > 0f)
            return;

        comp.Pneumothorax = 0.1f;
        comp.ChestSealed = false;
        _popup.PopupEntity(Loc.GetString("dh-trauma-pneumothorax-self"), uid, uid, PopupType.MediumCaution);
    }

    /// <summary>Кратковременная боль (операция без наркоза и т.п.).</summary>
    public void AddPain(EntityUid uid, float amount)
    {
        if (TryComp<DHTraumaComponent>(uid, out var comp))
            comp.PainSpike = MathF.Min(150f, comp.PainSpike + amount);
    }

    public bool HasFracture(EntityUid uid, string category) =>
        TryComp<DHTraumaComponent>(uid, out var comp) && comp.Parts.TryGetValue(category, out var p) && p.Fracture;

    public bool HasInternalBleeding(EntityUid uid, string category) =>
        TryComp<DHTraumaComponent>(uid, out var comp) && comp.Parts.TryGetValue(category, out var p) && p.InternalBleeding > 0f;

    public bool HasShrapnel(EntityUid uid, string category) =>
        TryComp<DHTraumaComponent>(uid, out var comp) && comp.Parts.TryGetValue(category, out var p) && p.Shrapnel > 0;

    public bool HasOrganDamage(EntityUid uid, string category)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp) || !DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
            return false;

        return inside.Any(o => comp.Organs.TryGetValue(o, out var d) && d > 0f);
    }

    /// <summary>
    /// Следующий урон в этот же тик придётся в указанную часть тела (падение, удар о землю и т.п.).
    /// </summary>
    public void SetPendingHitPart(EntityUid uid, string category)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp))
            return;

        comp.PendingHitPart = category;
        comp.PendingHitTick = _timing.CurTick;
    }

    /// <summary>Перелом части тела без броска шанса (приземление без парашюта).</summary>
    public void BreakBone(EntityUid uid, string category)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp))
            return;

        var part = GetPart(comp, category);
        part.Fracture = true;
        part.Splinted = false;
        Sync((uid, comp));
    }

    /// <summary>
    /// Перелом от удара (заброневая травма пули): с хрустом и сообщением. Уже сломанную кость не трогает.
    /// </summary>
    public bool TryBreakBoneFromImpact(EntityUid uid, string category)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp))
            return false;

        var part = GetPart(comp, category);
        if (part.Fracture)
            return false;

        part.Fracture = true;
        part.Splinted = false;
        Sync((uid, comp));
        _audio.PlayPvs(FractureSound, uid);
        _popup.PopupEntity(Loc.GetString("dh-trauma-fracture-self", ("part", PartName(category))), uid, uid,
            PopupType.LargeCaution);
        return true;
    }

    public void FixFracture(EntityUid uid, string category)
    {
        if (TryComp<DHTraumaComponent>(uid, out var comp) && comp.Parts.TryGetValue(category, out var p))
        {
            p.Fracture = false;
            p.Splinted = false;
        }
    }

    public void StopInternalBleeding(EntityUid uid, string category)
    {
        if (TryComp<DHTraumaComponent>(uid, out var comp) && comp.Parts.TryGetValue(category, out var p))
            p.InternalBleeding = 0f;
    }

    /// <summary>
    /// Извлечь осколки/пули из части тела. Хирургу в руки падают предметы <c>DHExtractedBullet</c>
    /// (тот же предмет, что при извлечении из бронепластины).
    /// </summary>
    public void RemoveShrapnel(EntityUid uid, string category, EntityUid? surgeon = null)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp) || !comp.Parts.TryGetValue(category, out var p))
            return;

        var count = p.Shrapnel;
        p.Shrapnel = 0;
        if (count <= 0 || surgeon is not { } user)
            return;

        for (var i = 0; i < count; i++)
        {
            var bullet = Spawn(DHModularArmor.ExtractedBulletProto, Transform(user).Coordinates);
            _hands.PickupOrDrop(user, bullet);
        }

        _popup.PopupEntity(Loc.GetString("dh-armor-stuck-bullets-extracted", ("count", count)), uid, user);
    }

    public void RepairOrgans(EntityUid uid, string category)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp) || !DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
            return;

        foreach (var organ in inside)
        {
            comp.Organs.Remove(organ);
        }

        _vital.Recalculate(uid);
    }

    /// <summary>Органы, отказавшие от повреждений (для <see cref="DHVitalOrgansSystem"/>).</summary>
    public IEnumerable<string> FailingOrgans(EntityUid uid)
    {
        if (!TryComp<DHTraumaComponent>(uid, out var comp))
            yield break;

        foreach (var (organ, damage) in comp.Organs)
        {
            if (damage >= comp.OrganMaxDamage)
                yield return organ;
        }
    }

    /// <summary>Описание травм части тела для окна хирургии.</summary>
    public List<string> DescribePart(EntityUid uid, string category)
    {
        var result = new List<string>();
        if (!TryComp<DHTraumaComponent>(uid, out var comp))
            return result;

        if (comp.Parts.TryGetValue(category, out var part))
        {
            if (part.Brute >= 1f || part.Burn >= 1f)
                result.Add(Loc.GetString("dh-trauma-desc-damage", ("brute", (int) part.Brute), ("burn", (int) part.Burn)));
            if (part.Fracture)
                result.Add(Loc.GetString(part.Splinted ? "dh-trauma-desc-fracture-splinted" : "dh-trauma-desc-fracture"));
            if (part.InternalBleeding > 0f)
                result.Add(Loc.GetString("dh-trauma-desc-internal-bleeding"));
            if (part.Shrapnel > 0)
                result.Add(Loc.GetString("dh-trauma-desc-shrapnel", ("count", part.Shrapnel)));
        }

        if (category == "Head" && comp.BrainInjury)
            result.Add(Loc.GetString("dh-trauma-desc-brain-injury"));
        if (category == "Head" && comp.Disfigured)
            result.Add(Loc.GetString("dh-trauma-desc-disfigured"));
        if (part?.Nerve == true)
            result.Add(Loc.GetString("dh-trauma-desc-nerve"));
        if (part?.DeepBurn == true)
            result.Add(Loc.GetString("dh-trauma-desc-deep-burn"));
        if (part?.Unexploded == true)
            result.Add(Loc.GetString("dh-trauma-desc-unexploded"));
        if (category == "Torso" && comp.Spinal != DHSpinalInjury.None)
            result.Add(SpinalFinding(comp));
        AddBreathingFindings(comp, category, result);

        if (DHTraumaConstants.OrgansIn.TryGetValue(category, out var inside))
        {
            foreach (var organ in inside)
            {
                var damage = comp.Organs.TryGetValue(organ, out var d) ? d : 0f;
                if (damage <= 0f)
                    continue;

                var organName = Loc.TryGetString($"dh-trauma-organ-{organ}", out var n) ? n : organ;
                result.Add(Loc.GetString(damage >= comp.OrganMaxDamage ? "dh-trauma-desc-organ-failing" : "dh-trauma-desc-organ-damaged",
                    ("organ", organName), ("percent", (int) (damage / comp.OrganMaxDamage * 100f))));
            }
        }

        return result;
    }

    #endregion

    #region Splint and examine

    private void OnSplintAfterInteract(Entity<DHSplintComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !TryComp<DHTraumaComponent>(target, out var trauma))
            return;

        args.Handled = true;
        if (FindSplintTarget(args.User, trauma) == null)
        {
            _popup.PopupEntity(Loc.GetString("dh-trauma-splint-nothing"), target, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, _skills.ScaleDelay(args.User, MedicalSkill, ent.Comp.Delay), new DHSplintDoAfterEvent(),
            target, target: target, used: ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnSplintDoAfter(Entity<DHTraumaComponent> ent, ref DHSplintDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } splint)
            return;

        args.Handled = true;
        if (FindSplintTarget(args.User, ent.Comp) is not { } category)
            return;

        ent.Comp.Parts[category].Splinted = true;
        _popup.PopupEntity(Loc.GetString("dh-trauma-splint-done", ("user", args.User), ("target", ent.Owner),
            ("part", PartName(category))), ent, PopupType.Small);
        QueueDel(splint);
    }

    /// <summary>Сломанная конечность без шины: сначала выбранная зона накладывающего, иначе любая.</summary>
    private string? FindSplintTarget(EntityUid user, DHTraumaComponent trauma)
    {
        if (TryComp<DHTargetingComponent>(user, out var targeting) &&
            targeting.Target.Id is not "Torso" and not "Head" &&
            trauma.Parts.TryGetValue(targeting.Target, out var chosen) && chosen.Fracture && !chosen.Splinted)
        {
            return targeting.Target;
        }

        foreach (var (category, part) in trauma.Parts)
        {
            if (category.Id is not "Torso" and not "Head" && part.Fracture && !part.Splinted)
                return category;
        }

        return null;
    }

    private void OnExamined(Entity<DHTraumaComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        foreach (var (category, part) in ent.Comp.Parts)
        {
            var partName = PartName(category);
            if (part.Fracture && category.Id is not "Torso")
            {
                args.PushMarkup(Loc.GetString(part.Splinted ? "dh-trauma-examine-splinted" : "dh-trauma-examine-fracture",
                    ("target", ent.Owner), ("part", partName)));
            }

            if (part.Shrapnel > 0)
                args.PushMarkup(Loc.GetString("dh-trauma-examine-shrapnel", ("target", ent.Owner), ("part", partName)));
            if (part.Unexploded)
                args.PushMarkup(Loc.GetString("dh-trauma-examine-unexploded", ("target", ent.Owner), ("part", partName)));
        }

        ExamineTourniquets(ent, args);

        if (ent.Comp.Pain >= PainShock && !_mobState.IsIncapacitated(ent))
            args.PushMarkup(Loc.GetString("dh-trauma-examine-pain", ("target", ent.Owner)));
    }

    #endregion

    private static float MaxOf(DHTraumaComponent comp, string category)
    {
        return comp.PartMax.TryGetValue(category, out var max) ? max : 60f;
    }

    private static DHPartTrauma GetPart(DHTraumaComponent comp, string category)
    {
        if (!comp.Parts.TryGetValue(category, out var part))
        {
            part = new DHPartTrauma();
            comp.Parts[category] = part;
        }

        return part;
    }

    private Dictionary<string, EntityUid> GetOrgans(EntityUid uid)
    {
        var result = new Dictionary<string, EntityUid>();
        if (!_container.TryGetContainer(uid, BodyComponent.ContainerID, out var container))
            return result;

        foreach (var organ in container.ContainedEntities)
        {
            if (_organQuery.TryComp(organ, out var comp) && comp.Category is { } category)
                result.TryAdd(category, organ);
        }

        return result;
    }

    private string PartName(string category)
    {
        return Loc.TryGetString($"dh-surgery-part-{category}", out var name) && name != null ? name.ToLowerInvariant() : category;
    }
}

/// <summary>Удар пришёлся в часть тела <paramref name="Part"/> (после выбора зоны травмами).</summary>
[ByRefEvent]
public readonly record struct DHPartHitEvent(string Part, float Brute, EntityUid? Origin);
