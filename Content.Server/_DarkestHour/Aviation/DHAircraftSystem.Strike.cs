using System.Linq;
using System.Numerics;
using Content.Server._DarkestHour.Assault;
using Content.Server._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Atmos.Fire;
using Content.Shared._DarkestHour.Aviation;
using static Content.Shared._DarkestHour.Aviation.DHAircraftBallistics;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Recon;
using Content.Shared._DarkestHour.Vehicles;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._DarkestHour.Aviation;

/// <summary>
/// Удары из атмосферы и остальные бомбы (этап 3, решения автора 2026-11-12).
/// <list type="bullet">
/// <item>РЛС штурмовика раз в несколько секунд снимает сигнатуры противника на поле боя — бронетехнику, грузовики и
/// скопления пехоты — с разбросом (запаздывают и неточны).</item>
/// <item>Цель выбирается правым кликом по карте в режиме «Цель»: метка ЛЦУ, сигнатура или просто координаты.</item>
/// <item>Управляемая бомба — по любой точке; ракеты — только по сигнатуре техники (наводятся на саму машину) или по
/// метке; по пехоте ракету навести только через метку с земли. Подлетающие боеприпасы может перехватить ПВО.</item>
/// <item>Свободнопадающие на бреющем: фугасная, кассетная (россыпь вдоль курса), напалм (сплошная полоса огня),
/// магниевая (химический огонь очагами, прожигает броню).</item>
/// </list>
/// </summary>
public sealed partial class DHAircraftSystem
{
    private const string FireExplosion = "DHArtilleryFire";

    /// <summary>
    /// Сколько горит земля после зажигательных бомб, с — как после зажигательного ОБ (DHHeavyGunSystem: 15 + калибр/10,
    /// не больше 45 с; у каждого тайла ×0.7–1.2). Решение автора 2026-11-14.
    /// </summary>
    private const float IncendiaryBurn = 45f;

    private static readonly ProtoId<DHFlammableReagentPrototype> NapalmFuel = "Napalm";
    private static readonly ProtoId<DHFlammableReagentPrototype> MagnesiumFuel = "DHMagnesium";

    [Dependency] private DHHeavyGunSystem _heavyGuns = default!;

    private static readonly ProtoId<DamageTypePrototype> StructuralType = "Structural";
    private static readonly ProtoId<DamageTypePrototype> HeatType = "Heat";

    /// <summary>ПРР: в каком радиусе от цели ищется ЭМ-источник.</summary>
    private const float ArmSeekRadius = 10f;

    /// <summary>ПРР, потерявшая цель, ложится с таким разбросом.</summary>
    private const float ArmLostSpread = 8f;

    /// <summary>Контейнер РЭБ: радиус и время помех под самолётом.</summary>
    private const float JamPodRadius = 20f;

    private static readonly TimeSpan JamPodTime = TimeSpan.FromSeconds(20);

    /// <summary>Контейнер разведки: радиус снимка под самолётом и интервал.</summary>
    private const float ReconPodRadius = 12f;

    private static readonly TimeSpan ReconPodInterval = TimeSpan.FromSeconds(3);

    [Dependency] private Content.Server._DarkestHour.Recon.DHScanSystem _scan = default!;

    /// <summary>Радиус, в котором правый клик «цепляет» метку или сигнатуру.</summary>
    private const float PickRadius = 6f;

    /// <summary>Сколько бойцов рядом — уже «скопление пехоты».</summary>
    private const int InfantryCluster = 4;

    private const float InfantryClusterRadius = 5f;

    private readonly List<PendingStrike> _strikes = new();

    private sealed class PendingStrike
    {
        public MapCoordinates Target;
        public EntityUid? Homing;
        public TimeSpan Impact;
        public DHAircraftMunition Kind;
        public EntityUid Aircraft;
    }

    #region Дисплей управления вооружением

    private void OnToggleHardpoint(Entity<DHAircraftComponent> ent, ref DHAircraftToggleHardpointMessage args)
    {
        if (!IsPilot(ent, args.Actor) || args.Slot < 0 || args.Slot >= ent.Comp.Hardpoints.Count)
            return;

        if (!ent.Comp.SelectedHardpoints.Remove(args.Slot))
        {
            if (ent.Comp.Hardpoints[args.Slot] == DHAircraftMunition.None)
                return;

            ent.Comp.SelectedHardpoints.Add(args.Slot);
            ent.Comp.SelectedHardpoints.Sort();
        }

        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnSelectAll(Entity<DHAircraftComponent> ent, ref DHAircraftSelectAllMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        ent.Comp.SelectedHardpoints.Clear();
        if (args.Select)
        {
            for (var i = 0; i < ent.Comp.Hardpoints.Count; i++)
            {
                if (ent.Comp.Hardpoints[i] != DHAircraftMunition.None)
                    ent.Comp.SelectedHardpoints.Add(i);
            }
        }

        Dirty(ent);
        UpdateUi(ent);
    }

    private void OnClearTarget(Entity<DHAircraftComponent> ent, ref DHAircraftClearTargetMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        ClearTarget(ent.Comp);
        Dirty(ent);
        UpdateUi(ent);
    }

    private static void ClearTarget(DHAircraftComponent comp)
    {
        comp.TargetPoint = null;
        comp.TargetLabel = null;
        comp.TargetEntity = null;
        comp.TargetIsMark = false;
        comp.TargetIsInfantry = false;
    }

    /// <summary>Правый клик по карте управления вооружением: ближайшая метка, затем сигнатура, иначе — координаты.</summary>
    private void OnTarget(Entity<DHAircraftComponent> ent, ref DHAircraftTargetMessage args)
    {
        if (!IsPilot(ent, args.Actor))
            return;

        var comp = ent.Comp;
        ClearTarget(comp);

        if (NearestMark(args.Point, SurfaceUnderCraft(ent)) is { } mark)
        {
            comp.TargetPoint = mark.Position;
            comp.TargetIsMark = true;
            comp.TargetLabel = Loc.GetString("dh-aircraft-target-mark", ("code", mark.Code));
        }
        else if (NearestSignature(comp, args.Point) is { } signature)
        {
            comp.TargetPoint = signature.Position;
            comp.TargetLabel = Loc.GetString("dh-aircraft-target-signature",
                ("kind", Loc.GetString("dh-aircraft-signature-" + signature.Kind.ToString().ToLowerInvariant())));
            if (signature.Kind == DHAircraftSignatureKind.Infantry)
                comp.TargetIsInfantry = true;
            else if (comp.SignatureSources.TryGetValue(signature.Id, out var source))
                comp.TargetEntity = source;
        }
        else
        {
            comp.TargetPoint = args.Point;
            comp.TargetLabel = Loc.GetString("dh-aircraft-target-coordinates", ("x", (int) args.Point.X), ("y", (int) args.Point.Y));
        }

        Dirty(ent);
        UpdateUi(ent);
    }

    private (Vector2 Position, int Code)? NearestMark(Vector2 point, EntityUid? preferredSurface = null)
    {
        if ((preferredSurface ?? _tacmap.GetSurfaceMap()) is not { } surface)
            return null;

        (Vector2, int)? best = null;
        var bestDistance = PickRadius;
        var marks = EntityQueryEnumerator<DHLaserMarkComponent, TransformComponent>();
        while (marks.MoveNext(out _, out var mark, out var xform))
        {
            if (xform.MapUid != surface || mark.Faction is { } faction && faction != DHAssaultFaction.Empire)
                continue;

            var position = _transform.GetWorldPosition(xform);
            var distance = Vector2.Distance(position, point);
            if (distance > bestDistance)
                continue;

            bestDistance = distance;
            best = (position, mark.Code);
        }

        return best;
    }

    private static DHAircraftSignature? NearestSignature(DHAircraftComponent comp, Vector2 point)
    {
        DHAircraftSignature? best = null;
        var bestDistance = PickRadius;
        foreach (var signature in comp.Signatures)
        {
            var distance = Vector2.Distance(signature.Position, point);
            if (distance > bestDistance)
                continue;

            bestDistance = distance;
            best = signature;
        }

        return best;
    }

    private void OnFireMessage(Entity<DHAircraftComponent> ent, ref DHAircraftFireMessage args)
    {
        if (IsPilot(ent, args.Actor))
            FireSelected(ent);
    }

    /// <summary>
    /// «Огонь»: все выбранные узлы сразу. Свободнопадающие бомбы уходят серией (только на бреющем), управляемые — залпом
    /// по цели (только из атмосферы), пушечные контейнеры взводятся и бьют по курсу на бреющем. Что не может сработать
    /// сейчас — остаётся на подвеске, пилот получает одну сводку.
    /// </summary>
    private void FireSelected(Entity<DHAircraftComponent> ent)
    {
        var comp = ent.Comp;
        var slots = comp.SelectedHardpoints.FindAll(s => s >= 0 && s < comp.Hardpoints.Count && comp.Hardpoints[s] != DHAircraftMunition.None);
        if (slots.Count == 0)
        {
            Notify(ent, Loc.GetString("dh-aircraft-fire-empty"), true);
            return;
        }

        // В космосе — только сброс ПТБ; оружие и контейнеры молчат.
        if (IsSpaceborne(ent))
        {
            var tanks = 0;
            foreach (var slot in slots)
            {
                if (comp.Hardpoints[slot] != DHAircraftMunition.DropTank)
                    continue;
                comp.Hardpoints[slot] = DHAircraftMunition.None;
                comp.SelectedHardpoints.Remove(slot);
                SetPodAmmo(comp, slot, 0);
                tanks++;
            }

            if (tanks > 0)
            {
                Dirty(ent);
                Notify(ent, Loc.GetString("dh-aircraft-drop-tank-jettisoned", ("count", tanks)));
            }
            else
                Notify(ent, Loc.GetString("dh-aircraft-fire-space-disabled"), true);

            UpdateUi(ent);
            return;
        }

        var dropped = 0;
        var launched = 0;
        var jettisoned = 0;
        var pods = false;
        var problems = new HashSet<string>();

        foreach (var slot in slots)
        {
            var kind = comp.Hardpoints[slot];
            // ПТБ: «Огонь» — сбросить бак (решение автора 2026-11-26), на палубе не сбрасывается.
            if (kind == DHAircraftMunition.DropTank)
            {
                if (comp.State == DHAircraftState.Parked)
                    continue;

                comp.Hardpoints[slot] = DHAircraftMunition.None;
                comp.SelectedHardpoints.Remove(slot);
                SetPodAmmo(comp, slot, 0);
                Dirty(ent);
                jettisoned++;
                continue;
            }

            // Контейнеры (решение автора 2026-12-03): разведка работает сама, РЭБ ставит помехи под самолётом.
            if (kind == DHAircraftMunition.ReconPod)
            {
                problems.Add(Loc.GetString("dh-aircraft-recon-pod-passive"));
                continue;
            }

            if (kind == DHAircraftMunition.JammerPod)
            {
                if (JamFromPod(ent, slot) is { } jamProblem)
                    problems.Add(jamProblem);
                else
                    launched++;
                continue;
            }

            if (IsFreeFall(kind))
            {
                if (comp.State != DHAircraftState.Pass)
                {
                    problems.Add(Loc.GetString("dh-aircraft-drop-not-pass"));
                    continue;
                }

                DropSlot(ent, slot, dropped++);
            }
            else if (kind == DHAircraftMunition.CannonPod)
            {
                pods = true;
            }
            else if (GuidedBlocker(ent, kind) is { } blocker)
            {
                problems.Add(blocker);
            }
            else
            {
                Launch(ent, slot, launched++);
            }
        }

        if (pods && !comp.CannonOn)
            SetCannon(ent, true);

        if (jettisoned > 0)
            Notify(ent, Loc.GetString("dh-aircraft-drop-tank-jettisoned", ("count", jettisoned)));
        if (dropped > 0)
            Notify(ent, Loc.GetString("dh-aircraft-drop-salvo", ("count", dropped)));
        if (launched > 0)
        {
            _audio.PlayPvs(comp.MissileSound, ent);
            Notify(ent, Loc.GetString("dh-aircraft-fire-salvo", ("count", launched)));
        }

        foreach (var problem in problems)
        {
            Notify(ent, problem, dropped + launched + jettisoned == 0 && !pods);
        }

        UpdateUi(ent);
    }

    /// <summary>Почему управляемый боеприпас нельзя пустить сейчас (текст) или null.</summary>
    private string? GuidedBlocker(Entity<DHAircraftComponent> ent, DHAircraftMunition kind)
    {
        var comp = ent.Comp;
        if (IsSpaceborne(ent) || comp.State == DHAircraftState.Space)
            return Loc.GetString("dh-aircraft-fire-space-disabled");
        if (comp.State is not (DHAircraftState.Airborne or DHAircraftState.Returning))
            return Loc.GetString("dh-aircraft-fire-atmosphere-only");

        if (comp.TargetPoint is not { } point || SurfaceUnderCraft(ent) == null && _tacmap.GetSurfaceMap() == null)
            return Loc.GetString("dh-aircraft-fire-no-target");

        if (Vector2.Distance(_transform.GetWorldPosition(Transform(ent)), point) > comp.LaunchRange)
            return Loc.GetString("dh-aircraft-fire-out-of-range", ("range", (int) comp.LaunchRange));

        // ПРР наводится не на машину, а на работающий ЭМ-источник у цели.
        if (kind == DHAircraftMunition.AntiRadiation)
        {
            return ArmTarget(point, SurfaceUnderCraft(ent)) == null
                ? Loc.GetString("dh-aircraft-fire-arm-no-emitter")
                : null;
        }

        // Планирующая кассетная — только по метке ЛЦУ или свежей отметке РЭР (по пустой точке её не тратят).
        if (kind == DHAircraftMunition.GlideCluster && !comp.TargetIsMark && comp.TargetEntity == null &&
            !_scan.HasContactNear(DHAssaultFaction.Empire, point, PickRadius))
        {
            return Loc.GetString("dh-aircraft-fire-glide-needs-data");
        }

        if (RequiresMissileLock(kind) && comp.TargetEntity == null && !comp.TargetIsMark)
            return Loc.GetString(comp.TargetIsInfantry ? "dh-aircraft-fire-infantry-needs-mark" : "dh-aircraft-fire-needs-lock");

        return null;
    }

    /// <summary>Пуск управляемого с узла по выбранной цели; <paramref name="index"/> — номер в залпе.</summary>
    private void Launch(Entity<DHAircraftComponent> ent, int slot, int index)
    {
        var comp = ent.Comp;
        if (comp.TargetPoint is not { } point ||
            (SurfaceUnderCraft(ent) ?? _tacmap.GetSurfaceMap()) is not { } surface ||
            !TryComp<MapComponent>(surface, out var surfaceMap))
        {
            return;
        }

        var kind = comp.Hardpoints[slot];
        var missile = IsMissile(kind);
        comp.Hardpoints[slot] = DHAircraftMunition.None;
        comp.SelectedHardpoints.Remove(slot);
        Dirty(ent);

        var homing = kind == DHAircraftMunition.AntiRadiation ? ArmTarget(point, surface) :
            RequiresMissileLock(kind) ? comp.TargetEntity : null;
        var flight = kind switch
        {
            DHAircraftMunition.GlideCluster => 12f, // планирует дольше бомбы
            DHAircraftMunition.Thermobaric => 6f,   // ракета, но по точке (без захвата)
            _ when missile => 4f,
            _ => 8f,
        };

        _strikes.Add(new PendingStrike
        {
            Target = new MapCoordinates(point, surfaceMap.MapId),
            Homing = homing,
            Impact = _timing.CurTime + TimeSpan.FromSeconds(flight + index * GuidedSalvoInterval),
            Kind = kind,
            Aircraft = ent,
        });
    }

    #endregion

    /// <summary>ЭМ-источник противника у точки цели (для ПРР).</summary>
    private EntityUid? ArmTarget(Vector2 point, EntityUid? preferredSurface = null)
    {
        var surface = preferredSurface ?? _tacmap.GetSurfaceMap();
        return surface is { } map
            ? _scan.EmitterNear(DHAssaultFaction.Empire, map, point, ArmSeekRadius)
            : null;
    }

    /// <summary>Самолёт над полем боя (в атмосфере или на бреющем): точка на поверхности под ним.</summary>
    private (EntityUid Surface, Vector2 Position)? OverField(Entity<DHAircraftComponent> ent)
    {
        if (ent.Comp.State is not (DHAircraftState.Airborne or DHAircraftState.Returning or DHAircraftState.Pass))
            return null;

        if (SurfaceUnderCraft(ent) is not { } surface)
            return null;

        return (surface, _transform.GetWorldPosition(Transform(ent)));
    }

    /// <summary>Контейнер РЭБ: помехи ПВО и рациям противника под самолётом; тратит одну постановку.</summary>
    private string? JamFromPod(Entity<DHAircraftComponent> ent, int slot)
    {
        if (OverField(ent) is not { } over)
            return Loc.GetString("dh-aircraft-jam-pod-not-airborne");

        if (PodAmmo(ent.Comp, slot) <= 0)
            return Loc.GetString("dh-aircraft-jam-pod-empty");

        SetPodAmmo(ent.Comp, slot, PodAmmo(ent.Comp, slot) - 1);
        if (_ewLaunches.Ground(over.Surface) is { } ground)
            _ewLaunches.AddJam(DHAssaultFaction.Empire, ground, over.Position, JamPodRadius, JamPodTime);

        Dirty(ent);
        Notify(ent, Loc.GetString("dh-aircraft-jam-pod-on", ("seconds", (int) JamPodTime.TotalSeconds),
            ("left", PodAmmo(ent.Comp, slot))));
        return null;
    }

    /// <summary>Контейнер разведки: снимок полосы под самолётом для РЭР раз в несколько секунд.</summary>
    private void UpdateReconPod(Entity<DHAircraftComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.NextRecon || !ent.Comp.Hardpoints.Contains(DHAircraftMunition.ReconPod) ||
            OverField(ent) is not { } over)
        {
            return;
        }

        ent.Comp.NextRecon = now + ReconPodInterval;
        _scan.AirRecon(DHAssaultFaction.Empire, over.Surface, over.Position, ReconPodRadius);
    }

    #region Попадание, перехват, разрывы

    private void UpdateStrikes(TimeSpan now)
    {
        for (var i = _strikes.Count - 1; i >= 0; i--)
        {
            var strike = _strikes[i];
            if (now < strike.Impact)
                continue;

            _strikes.RemoveAt(i);

            // ПРР: источник замолчал — ракета теряет цель и уходит в последнюю точку с разбросом.
            var target = strike.Target;
            if (strike.Kind == DHAircraftMunition.AntiRadiation && strike.Homing is { } emitter && !_scan.Emitting(emitter))
            {
                if (!TerminatingOrDeleted(emitter) && _transform.GetMapCoordinates(emitter) is { } last &&
                    last.MapId == target.MapId)
                {
                    target = last;
                }

                target = new MapCoordinates(target.Position + RandomInDisc(ArmLostSpread), target.MapId);
                strike.Homing = null;
                if (TryComp<DHAircraftComponent>(strike.Aircraft, out var armPlane))
                    Notify((strike.Aircraft, armPlane), Loc.GetString("dh-aircraft-arm-lost"));
            }

            // Ракета наводится на машину до самого попадания.
            if (strike.Homing is { } homing && !TerminatingOrDeleted(homing))
            {
                var coords = _transform.GetMapCoordinates(homing);
                if (coords.MapId == target.MapId)
                    target = coords;
            }

            if (TryIntercept(strike, target, now))
                continue;

            Detonate(strike.Kind, target, Vector2.UnitY, strike.Homing);
        }
    }

    /// <summary>ПВО противника у точки попадания пытается сбить подлетающий боеприпас (ракету — вдвое труднее).</summary>
    private bool TryIntercept(PendingStrike strike, MapCoordinates target, TimeSpan now)
    {
        var missile = IsMissile(strike.Kind);
        var query = EntityQueryEnumerator<DHInterceptorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var interceptor, out var xform))
        {
            if (xform.MapID != target.MapId || !xform.Anchored || interceptor.Ammo <= 0 || now < interceptor.NextReady ||
                TryComp<DHScanTargetComponent>(uid, out var scan) && scan.Faction == DHAssaultFaction.Empire ||
                Vector2.Distance(_transform.GetWorldPosition(xform), target.Position) > interceptor.Radius)
            {
                continue;
            }

            interceptor.Ammo--;
            interceptor.NextReady = now + interceptor.Cooldown;
            if (!_random.Prob(missile ? interceptor.Chance * 0.5f : interceptor.Chance))
                continue;

            _audio.PlayPvs(new SoundPathSpecifier("/Audio/_DarkestHour/Aviation/airburst.ogg"), uid,
                AudioParams.Default.WithMaxDistance(40f));
            if (TryComp<DHAircraftComponent>(strike.Aircraft, out var aircraft))
                Notify((strike.Aircraft, aircraft), Loc.GetString("dh-aircraft-fire-intercepted"), true);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Бетонобойная бомба (решение автора 2026-12-03): проламывает крышу или перекрытие верхнего пола над точкой и рвётся
    /// уровнем ниже — в доме этажом ниже, на земле — в подвале или бункере под ней (если он есть).
    /// </summary>
    private void BunkerBust(MapCoordinates target)
    {
        var impact = _zLevels.ImpactPoint(target, out _);
        _battlefield.RoofStrike(impact, Content.Server._DarkestHour.Battlefield.DHBattlefieldSystem.RoofHit.Heavy, 2f);
        _explosion.QueueExplosion(impact, HeavyExplosion, 120f, 8f, 30f, null);

        var below = impact;
        if (_map.TryGetMap(impact.MapId, out var impactMap) &&
            _zLevels.TryGetAdjacentMap(impactMap.Value, -1, out var lower))
        {
            below = new MapCoordinates(impact.Position, Transform(lower).MapID);
        }

        _heavyGuns.PrepareGround(below, 6f);
        _explosion.QueueExplosion(below, HeavyExplosion, 420f, 12f, 70f, null);
    }

    /// <summary>
    /// Термобарическая ракета (решение автора 2026-12-03): по зданию — проламывает лёгкую крышу и рвётся этажом ниже,
    /// на открытом — на земле. Объёмный взрыв: широкий и слабый на клетку (по пехоте и укрытиям, броне — мало), поджигает.
    /// </summary>
    private void Thermobaric(MapCoordinates target)
    {
        var impact = _zLevels.ImpactPoint(target, out var level);
        var blast = impact;
        if (level > 0)
        {
            _battlefield.RoofStrike(impact, Content.Server._DarkestHour.Battlefield.DHBattlefieldSystem.RoofHit.Light,
                2f, out var penetrated);
            if (penetrated && _map.TryGetMap(impact.MapId, out var roofMap) &&
                _zLevels.TryGetAdjacentMap(roofMap.Value, -1, out var floorBelow))
            {
                blast = new MapCoordinates(impact.Position, Transform(floorBelow).MapID);
            }
        }

        _heavyGuns.PrepareGround(blast, 9f);
        _explosion.QueueExplosion(blast, FireExplosion, 520f, 2.5f, 16f, null, canCreateVacuum: false);
        _heavyGuns.Ignite(blast, 3f, IncendiaryBurn * 0.5f, NapalmFuel, 0.6f);
    }

    /// <summary>Разрыв боеприпаса в точке; <paramref name="course"/> — курс самолёта (кассеты и напалм ложатся вдоль него).</summary>
    /// <summary>
    /// Тяжёлая бомба (разрушаемость, решение автора 2026-11-19): ломает любую крышу с завалами, на открытой земле
    /// оставляет воронку.
    /// </summary>
    private void HeavyImpact(MapCoordinates target)
    {
        var impact = _battlefield.RoofStrike(target, Content.Server._DarkestHour.Battlefield.DHBattlefieldSystem.RoofHit.Heavy, 2.5f);
        if (_zLevels.TryGetLevel(impact.MapId, out var level) && level.Level != 0)
            return;

        if (!_zLevels.HasRoofFlag(impact))
            _battlefield.SpawnCrater(impact, 1);
    }

    private void Detonate(DHAircraftMunition kind, MapCoordinates target, Vector2 course, EntityUid? hit)
    {
        var side = new Vector2(-course.Y, course.X);

        // Грунт планеты есть только вокруг живых игроков: без него взрыву нечего ломать и огню негде гореть
        // (как у тяжёлых орудий — ставим грунт биома в зоне поражения).
        _heavyGuns.PrepareGround(target, kind == DHAircraftMunition.BombCluster ? 9f : 7f);

        switch (kind)
        {
            case DHAircraftMunition.BombHE:
                _explosion.QueueExplosion(target, HeavyExplosion, 320f, 10f, 60f, null);
                HeavyImpact(target);
                break;

            case DHAircraftMunition.BombCluster:
                // Россыпь суббоеприпасов в эллипсе вдоль курса: широко и слабо, по пехоте на открытом.
                for (var i = 0; i < 10; i++)
                {
                    var along = (_random.NextFloat() * 2f - 1f) * 7f;
                    var across = (_random.NextFloat() * 2f - 1f) * 3f;
                    var point = target.Position + course * along + side * across;
                    _explosion.QueueExplosion(new MapCoordinates(point, target.MapId), CannonExplosion, 28f, 6f, 9f, null,
                        canCreateVacuum: false);
                }

                break;

            case DHAircraftMunition.BombNapalm:
                // Сплошная полоса огня вдоль курса: вспышка и горящая земля на время зажигательного ОБ.
                for (var i = -2; i <= 2; i++)
                {
                    var point = new MapCoordinates(target.Position + course * (i * NapalmStep), target.MapId);
                    _explosion.QueueExplosion(point, FireExplosion, 90f, 3f, 14f, null, canCreateVacuum: false);
                    _heavyGuns.Ignite(point, 1.8f, IncendiaryBurn, NapalmFuel, 0.9f);
                }

                break;

            case DHAircraftMunition.BombMagnesium:
                // Химический огонь отдельными очагами; прожигает броню — по технике рядом с очагом напрямую.
                for (var i = 0; i < 6; i++)
                {
                    var point = target.Position + RandomInDisc(MagnesiumRadius);
                    var coordinates = new MapCoordinates(point, target.MapId);
                    _explosion.QueueExplosion(coordinates, FireExplosion, 30f, 4f, 10f, null, canCreateVacuum: false);
                    // Очаг магния: свой ослепительно-белый огонь, жарче напалма, вода его почти не берёт.
                    _heavyGuns.Ignite(coordinates, 1.3f, IncendiaryBurn, MagnesiumFuel, 0.85f);
                    foreach (var vehicle in _lookup.GetEntitiesInRange<DHVehicleComponent>(coordinates, 2f))
                    {
                        _damage.TryChangeDamage(vehicle.Owner,
                            new DamageSpecifier(_proto.Index(HeatType), FixedPoint2.New(220)), ignoreResistances: true);
                    }
                }

                break;

            case DHAircraftMunition.GuidedBomb:
                _explosion.QueueExplosion(target, HeavyExplosion, 360f, 10f, 60f, null);
                HeavyImpact(target);
                break;

            case DHAircraftMunition.MissileHE:
                _explosion.QueueExplosion(target, HeavyExplosion, 180f, 8f, 35f, null);
                // Ракета проламывает лёгкую крышу, бетонную — нет.
                _battlefield.RoofStrike(target, Content.Server._DarkestHour.Battlefield.DHBattlefieldSystem.RoofHit.Light, 1.5f);
                break;

            case DHAircraftMunition.AntiRadiation:
                // Осколочная БЧ по излучателю: РЛС, генератор, пост выходят из строя.
                _explosion.QueueExplosion(target, HeavyExplosion, 140f, 8f, 30f, null);
                if (hit is { } emitterUid && !TerminatingOrDeleted(emitterUid) &&
                    (_transform.GetMapCoordinates(emitterUid).Position - target.Position).Length() < 2.5f)
                {
                    _damage.TryChangeDamage(emitterUid,
                        new DamageSpecifier(_proto.Index(StructuralType), FixedPoint2.New(400)));
                }

                break;

            case DHAircraftMunition.BunkerBuster:
                BunkerBust(target);
                break;

            case DHAircraftMunition.Thermobaric:
                Thermobaric(target);
                break;

            case DHAircraftMunition.GlideCluster:
                // Суббоеприпасы по квадрату ~8×8.
                for (var i = 0; i < 16; i++)
                {
                    var point = target.Position + new Vector2(_random.NextFloat(-4f, 4f), _random.NextFloat(-4f, 4f));
                    _explosion.QueueExplosion(new MapCoordinates(point, target.MapId), CannonExplosion, 26f, 6f, 9f, null,
                        canCreateVacuum: false);
                }

                break;

            case DHAircraftMunition.MissileAT:
                // Кумулятивная: небольшой разрыв, но по машине — пробитие.
                _explosion.QueueExplosion(target, HeavyExplosion, 60f, 8f, 25f, null);
                if (hit is { } vehicleUid && !TerminatingOrDeleted(vehicleUid) &&
                    (_transform.GetMapCoordinates(vehicleUid).Position - target.Position).Length() < 2.5f)
                {
                    _damage.TryChangeDamage(vehicleUid,
                        new DamageSpecifier(_proto.Index(StructuralType), FixedPoint2.New(600)));
                }

                break;
        }
    }

    #endregion

    #region РЛС: сигнатуры

    /// <summary>Снимок РЛС: техника и скопления пехоты Республики на поле боя, с разбросом.</summary>
    private void UpdateRadar(Entity<DHAircraftComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        if (now < comp.NextScan)
            return;

        comp.NextScan = now + comp.ScanInterval;
        comp.Signatures.Clear();
        comp.SignatureSources.Clear();

        // Без РЛС в отсеке сигнатур нет: цели — только по меткам ЛЦУ и координатам.
        if (!HasModule(comp, DHAircraftModule.Radar))
            return;

        if (SurfaceUnderCraft(ent) is not { } surface)
            return;

        var id = 0;
        var vehicles = EntityQueryEnumerator<DHVehicleComponent, TransformComponent>();
        while (vehicles.MoveNext(out var uid, out var vehicle, out var xform))
        {
            // В маскировочном поле стоящая машина сигнатуры не даёт (план осады п. 9, поле — 2026-12-03).
            // Заглушённый двигатель — тоже нет сигнатуры (засада, план осады п. 5).
            if (vehicle.Faction != DHAssaultFaction.Republic || xform.MapUid != surface || !vehicle.EngineRunning ||
                HasComp<Content.Shared._DarkestHour.Recon.DHCamoHiddenComponent>(uid))
            {
                continue;
            }

            var proto = MetaData(uid).EntityPrototype?.ID ?? string.Empty;
            var kind = proto.Contains("Truck") ? DHAircraftSignatureKind.Truck : DHAircraftSignatureKind.Armor;
            AddSignature(comp, ++id, kind, _transform.GetWorldPosition(xform), uid);
        }

        // Скопления пехоты: жадная кластеризация живых бойцов Республики.
        var fighters = new List<Vector2>();
        var query = EntityQueryEnumerator<DHAssaultFighterComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out _, out var fighter, out var mob, out var xform))
        {
            if (fighter.Faction == DHAssaultFaction.Republic && mob.CurrentState == MobState.Alive && xform.MapUid == surface)
                fighters.Add(_transform.GetWorldPosition(xform));
        }

        var used = new bool[fighters.Count];
        for (var i = 0; i < fighters.Count; i++)
        {
            if (used[i])
                continue;

            var group = new List<int>();
            for (var j = 0; j < fighters.Count; j++)
            {
                if (!used[j] && Vector2.Distance(fighters[i], fighters[j]) <= InfantryClusterRadius)
                    group.Add(j);
            }

            if (group.Count < InfantryCluster)
                continue;

            foreach (var j in group)
            {
                used[j] = true;
            }

            var center = group.Aggregate(Vector2.Zero, (sum, j) => sum + fighters[j]) / group.Count;
            AddSignature(comp, ++id, DHAircraftSignatureKind.Infantry, center, null);
        }
    }

    private void AddSignature(DHAircraftComponent comp, int id, DHAircraftSignatureKind kind, Vector2 position, EntityUid? source)
    {
        comp.Signatures.Add(new DHAircraftSignature
        {
            Id = id,
            Kind = kind,
            Position = position + RandomInDisc(comp.ScanJitter),
        });

        if (source is { } uid)
            comp.SignatureSources[id] = uid;
    }

    #endregion
}
