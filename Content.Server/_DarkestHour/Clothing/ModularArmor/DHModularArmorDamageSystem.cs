using Content.Server._DarkestHour.Medical.Trauma;
using Content.Shared._DarkestHour.Clothing.ModularArmor;
using Content.Shared._DarkestHour.Medical.Trauma;
using Content.Shared._DarkestHour.Weapons.Ballistics;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Clothing.ModularArmor;

/// <summary>
/// Модульная броня на сервере: защита той части тела, куда пришёлся удар (часть выбирают травмы до брони), износ и
/// поломка модулей, броня шлема только для головы, автоаптечка.
/// </summary>
public sealed partial class DHModularArmorDamageSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DHInfantryShieldSystem _shield = default!;
    [Dependency] private DHModularArmorSystem _armor = default!;
    [Dependency] private DHVestPlateSystem _vestPlates = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DHTraumaSystem _trauma = default!;

    private static readonly SoundSpecifier BreakSound = new SoundCollectionSpecifier("MetalBreak");
    private static readonly SoundSpecifier InjectSound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");

    private TimeSpan _nextAutoMed;

    private static readonly HashSet<ProtoId<DamageTypePrototype>> PhysicalTypes = new() { "Blunt", "Slash", "Piercing" };
    private static readonly ProtoId<DamageTypePrototype> BluntType = "Blunt";
    // outerClothing — бронежилет; armLeft/armRight/legLeft/legRight — наплечники и наколенники (DHLimbPads)
    private static readonly string[] PartArmorSlots =
        { "head", "shoes", "gloves", "outerClothing", "armLeft", "armRight", "legLeft", "legRight" };

    /// <summary>Цели, чей урон в этом тике уже посчитан по классам брони (попадание пули).</summary>
    private readonly Dictionary<EntityUid, GameTick> _bulletHandled = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHModularArmorComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnSuitDamageModify);
        SubscribeLocalEvent<DHPartArmorComponent, InventoryRelayedEvent<DamageModifyEvent>>(OnPartArmorDamageModify);
        SubscribeLocalEvent<DHTraumaComponent, DHBulletHitEvent>(OnBulletHit);
    }

    /// <summary>Часть тела этого удара: выбирается один раз (первым, кто спросит) и запоминается травмами.</summary>
    private string HitPart(EntityUid target, EntityUid? origin)
    {
        return _trauma.PickHitPart(target, origin);
    }

    /// <summary>
    /// Броня части тела: модуль корпуса, жилетная пластина или шлем.
    /// Жилет/модуль без пластины своего класса = 0. Нет брони DH вообще — <c>false</c>.
    /// </summary>
    private bool TryGetPartArmor(EntityUid target, string part, out int level,
        out Entity<DHArmorModuleComponent>? module, out Entity<DHArmorPlateComponent>? vestPlate)
    {
        level = 0;
        module = null;
        vestPlate = null;
        var any = false;

        if (_inventory.TryGetSlotEntity(target, "outerClothing", out var suit))
        {
            if (TryComp<DHModularArmorComponent>(suit, out _))
            {
                any = true;
                if (DHModularArmor.SlotFor(part) is { } slot &&
                    _armor.GetModule(suit.Value, slot) is { } moduleUid &&
                    TryComp<DHArmorModuleComponent>(moduleUid, out var moduleComp) &&
                    !moduleComp.Broken)
                {
                    level = DHModularArmor.Level(moduleComp.Class);
                    module = (moduleUid, moduleComp);
                }
            }

            // Мягкий жилет: только при совпадающей целой пластине (осада 2026-12-17).
            if (TryComp<DHVestPlateCarrierComponent>(suit, out var carrier) &&
                TryComp<DHPartArmorComponent>(suit, out var vestArmor) &&
                (vestArmor.Parts.Contains(part) || vestArmor.Classes.ContainsKey(part)))
            {
                any = true;
                var vestLevel = _vestPlates.EffectiveArmorClass(suit.Value, carrier);
                if (vestLevel > level &&
                    _vestPlates.TryGetPlate(suit.Value, out var plateEnt) &&
                    !plateEnt.Comp.Broken)
                {
                    level = vestLevel;
                    vestPlate = plateEnt;
                    module = null;
                }
            }
        }

        // Шлем, ботинки, перчатки, наплечники.
        foreach (var slotId in PartArmorSlots)
        {
            if (slotId == "outerClothing")
                continue;

            if (!_inventory.TryGetSlotEntity(target, slotId, out var item) ||
                !TryComp<DHPartArmorComponent>(item, out var partArmor))
            {
                continue;
            }

            any = true;
            level = Math.Max(level, partArmor.ClassFor(part));
        }

        return any;
    }

    /// <summary>
    /// Пуля по бойцу в модульной броне или шлеме: класс бронепробития пули против класса брони части тела.
    /// Пробила — полный урон, не пробила — малая доля тупым уроном (заброневая травма), модуль изнашивается.
    /// </summary>
    private void OnBulletHit(Entity<DHTraumaComponent> ent, ref DHBulletHitEvent args)
    {
        if (args.Handled)
            return;

        var part = PeekOrPick(ent, args.Shooter);
        if (!TryGetPartArmor(ent, part, out var level, out var module, out var vestPlate))
            return;

        var ballistics = args.Ballistics;
        var physical = PhysicalTotal(args.Damage);
        var pen = ballistics.PenetrationClass;

        // Пехотный щит ЭМБ-5 гасит пулю раньше брони.
        if (_shield.TryAbsorbBullet(ent, part, physical, pen >= level))
        {
            args.Damage = new DamageSpecifier();
            args.Outcome = DHBulletArmorOutcome.Blocked;
            args.Handled = true;
            _bulletHandled[ent] = _timing.CurTick;
            return;
        }

        if (level <= 0)
        {
            args.Damage = args.Damage * ballistics.UnarmoredMultiplier;
            args.Outcome = DHBulletArmorOutcome.Unarmored;
        }
        else if (pen >= level)
        {
            args.Damage = args.Damage * ballistics.ArmoredMultiplier;
            args.Outcome = DHBulletArmorOutcome.Penetrated;
            WearModule(ent, module, physical * DHModularArmor.PenetratedWear);
            WearVestPlate(ent, vestPlate, physical * DHModularArmor.PenetratedWear);
            TryLodgeBullet(module, vestPlate, DHModularArmor.StuckOnPenChance);
        }
        else
        {
            // Непробитие (осада 2026-12-17): through% и износ % прочности пластины от классов P/A.
            var through = DHModularArmor.BlockedThroughFraction(pen, level);
            args.Damage = ConvertPhysical(args.Damage, through, toBlunt: true);
            args.Outcome = DHBulletArmorOutcome.Blocked;
            var wearFrac = DHModularArmor.BlockedWearFraction(pen, level);
            WearModulePercent(ent, module, wearFrac);
            WearVestPlatePercent(ent, vestPlate, wearFrac);
            TryLodgeBullet(module, vestPlate, DHModularArmor.StuckOnBlockChance);
            if (_random.Prob(DHModularArmor.BlockedFractureChance(physical)))
                _trauma.TryBreakBoneFromImpact(ent, part);
        }

        args.Handled = true;
        _bulletHandled[ent] = _timing.CurTick;
    }

    private void OnSuitDamageModify(Entity<DHModularArmorComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        var target = args.Owner;
        if (BulletHandledNow(target))
            return;

        var part = PeekOrPick(target, args.Args.Origin);
        if (DHModularArmor.SlotFor(part) is not { } slot ||
            _armor.GetModule(ent, slot) is not { } module ||
            !TryComp<DHArmorModuleComponent>(module, out var comp) ||
            comp.Broken)
        {
            return;
        }

        // Не пуля (холодное оружие, взрыв, осколки): броня смягчает физический урон, огонь/кислота/радиация проходят.
        var before = PhysicalTotal(args.Args.Damage);
        args.Args.Damage = ConvertPhysical(args.Args.Damage, DHModularArmor.NonBulletFraction, toBlunt: false);
        WearModule(target, (module, comp), before - PhysicalTotal(args.Args.Damage));
    }

    private void OnPartArmorDamageModify(Entity<DHPartArmorComponent> ent, ref InventoryRelayedEvent<DamageModifyEvent> args)
    {
        if (BulletHandledNow(args.Owner))
            return;

        var part = PeekOrPick(args.Owner, args.Args.Origin);
        var level = ent.Comp.ClassFor(part);

        // Жилет без пластины — 0 защиты и от не-пуль.
        if (TryComp<DHVestPlateCarrierComponent>(ent, out var carrier))
            level = _vestPlates.EffectiveArmorClass(ent, carrier);

        if (level > 0)
            args.Args.Damage = ConvertPhysical(args.Args.Damage, DHModularArmor.NonBulletFraction, toBlunt: false);
    }

    private bool BulletHandledNow(EntityUid target)
    {
        return _bulletHandled.TryGetValue(target, out var tick) && tick == _timing.CurTick;
    }

    private static float PhysicalTotal(DamageSpecifier damage)
    {
        var total = 0f;
        foreach (var (type, value) in damage.DamageDict)
        {
            if (PhysicalTypes.Contains(type) && value > FixedPoint2.Zero)
                total += value.Float();
        }

        return total;
    }

    /// <summary>Физический урон (только положительный) ×<paramref name="fraction"/>; при toBlunt весь он — тупой.</summary>
    private static DamageSpecifier ConvertPhysical(DamageSpecifier damage, float fraction, bool toBlunt)
    {
        var result = new DamageSpecifier();
        var blunt = FixedPoint2.Zero;
        foreach (var (type, value) in damage.DamageDict)
        {
            if (!PhysicalTypes.Contains(type) || value <= FixedPoint2.Zero)
            {
                result.DamageDict[type] = result.DamageDict.GetValueOrDefault(type) + value;
                continue;
            }

            if (toBlunt)
                blunt += value * fraction;
            else
                result.DamageDict[type] = result.DamageDict.GetValueOrDefault(type) + value * fraction;
        }

        if (blunt > FixedPoint2.Zero)
            result.DamageDict[BluntType] = result.DamageDict.GetValueOrDefault(BluntType) + blunt;

        return result;
    }

    /// <summary>Износ модуля абсолютной величиной; разбитый перестаёт защищать.</summary>
    private void WearModule(EntityUid wearer, Entity<DHArmorModuleComponent>? module, float amount)
    {
        if (module is not { } m || amount <= 0f || m.Comp.Broken)
            return;

        m.Comp.Integrity = MathF.Max(0f, m.Comp.Integrity - amount);
        Dirty(m);
        NotifyModuleBroken(wearer, m);
    }

    /// <summary>Износ модуля долей от MaxIntegrity (непробитие, осада 2026-12-17).</summary>
    private void WearModulePercent(EntityUid wearer, Entity<DHArmorModuleComponent>? module, float fraction)
    {
        if (module is not { } m || fraction <= 0f || m.Comp.Broken)
            return;

        WearModule(wearer, m, m.Comp.MaxIntegrity * fraction);
    }

    private void WearVestPlate(EntityUid wearer, Entity<DHArmorPlateComponent>? plate, float amount)
    {
        if (plate is not { } p || amount <= 0f || p.Comp.Broken)
            return;

        p.Comp.Integrity = MathF.Max(0f, p.Comp.Integrity - amount);
        Dirty(p);

        if (!p.Comp.Broken)
            return;

        _audio.PlayPvs(BreakSound, wearer);
        _popup.PopupEntity(Loc.GetString("dh-armor-plate-broken", ("plate", Name(p))), wearer, wearer,
            PopupType.LargeCaution);

        // Жилет без целой пластины — класс 0.
        if (_container.TryGetContainingContainer((p.Owner, null, null), out var container) &&
            TryComp<DHVestPlateCarrierComponent>(container.Owner, out var carrier))
        {
            _vestPlates.SyncPartArmor((container.Owner, carrier));
        }
    }

    private void WearVestPlatePercent(EntityUid wearer, Entity<DHArmorPlateComponent>? plate, float fraction)
    {
        if (plate is not { } p || fraction <= 0f || p.Comp.Broken)
            return;

        WearVestPlate(wearer, p, p.Comp.MaxIntegrity * fraction);
    }

    /// <summary>Пуля может застрять в модуле или жилетной пластине — извлечение до сварки.</summary>
    private void TryLodgeBullet(Entity<DHArmorModuleComponent>? module, Entity<DHArmorPlateComponent>? vestPlate,
        float chance)
    {
        if (!_random.Prob(chance))
            return;

        if (module is { } m && m.Comp.StuckBullets < DHModularArmor.MaxStuckBullets)
        {
            m.Comp.StuckBullets++;
            Dirty(m);
            return;
        }

        if (vestPlate is { } p && p.Comp.StuckBullets < DHModularArmor.MaxStuckBullets)
        {
            p.Comp.StuckBullets++;
            Dirty(p);
        }
    }

    private void NotifyModuleBroken(EntityUid wearer, Entity<DHArmorModuleComponent> module)
    {
        if (!module.Comp.Broken)
            return;

        _audio.PlayPvs(BreakSound, wearer);
        _popup.PopupEntity(Loc.GetString("dh-armor-module-broken", ("module", Name(module))), wearer, wearer,
            PopupType.LargeCaution);
    }

    /// <summary>
    /// Шлем и корпус спрашивают часть тела в одном и том же ударе: выбирается один раз за тик.
    /// </summary>
    private string PeekOrPick(EntityUid target, EntityUid? origin)
    {
        if (TryComp<DHTraumaComponent>(target, out var trauma) &&
            trauma.PendingHitPart != null && trauma.PendingHitTick == _timing.CurTick)
        {
            return trauma.PendingHitPart;
        }

        return HitPart(target, origin);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Попадание и урон идут одним вызовом, отметки прошлых тиков не нужны.
        _bulletHandled.Clear();

        var now = _timing.CurTime;
        if (now < _nextAutoMed)
            return;

        _nextAutoMed = now + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<DHArmorSpecialComponent>();
        while (query.MoveNext(out var module, out var special))
        {
            if (special.Kind != DHArmorSpecialKind.AutoMed || now < special.NextUse)
                continue;

            // модуль в слоте корпуса, корпус надет
            if (!TryGetSuitOf(module, out var suit) || _armor.GetWearer(suit) is not { } wearer ||
                !TryComp<DamageableComponent>(wearer, out var damageable) ||
                _damageable.GetTotalDamage((wearer, damageable)).Float() < special.Threshold)
            {
                continue;
            }

            TryInjectAutoMed((module, special), wearer);
        }
    }

    /// <summary>Автоаптечка вводит дозу носителю (порог ранений проверяет вызывающий; перезарядка — здесь).</summary>
    public bool TryInjectAutoMed(Entity<DHArmorSpecialComponent> module, EntityUid wearer)
    {
        var special = module.Comp;
        var now = _timing.CurTime;
        if (special.Kind != DHArmorSpecialKind.AutoMed || now < special.NextUse ||
            !_solutions.TryGetSolution(module.Owner, special.Solution, out var solutionEnt, out var solution) ||
            solution.Volume <= 0)
        {
            return false;
        }

        var dose = _solutions.SplitSolution(solutionEnt.Value, FixedPoint2.New(special.Dose));
        if (!_bloodstream.TryAddToBloodstream(wearer, dose))
            return false;

        special.NextUse = now + special.Cooldown;
        Dirty(module);
        _audio.PlayPvs(InjectSound, wearer);
        _popup.PopupEntity(Loc.GetString("dh-armor-automed-injected"), wearer, wearer, PopupType.Medium);
        return true;
    }

    private bool TryGetSuitOf(EntityUid module, out EntityUid suit)
    {
        suit = default;
        var parent = Transform(module).ParentUid;
        if (!HasComp<DHModularArmorComponent>(parent) || !_armor.IsSpecialOf(parent, module))
            return false;

        suit = parent;
        return true;
    }
}
