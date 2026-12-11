using System.Numerics;
using Content.Shared._DarkestHour.Aviation;
using static Content.Shared._DarkestHour.Aviation.DHAircraftBallistics;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Random;

namespace Content.Server._DarkestHour.Aviation;

/// <summary>
/// ПЗРК Республики: захват и пуск по штурмовику на бреющем (в атмосфере он недосягаем). См. <see cref="DHManpadsComponent"/>.
/// Ракеты ПВО и ПЗРК летят до самолёта 4 с с писком у пилота (решение автора 2026-12-03): <see cref="LaunchAirDefence"/>.
/// </summary>
public sealed partial class DHAircraftSystem
{
    private readonly List<PendingManpads> _manpads = new();

    private sealed class PendingManpads
    {
        public EntityUid Aircraft;
        public TimeSpan Impact;
        public float HitChance;
        public float DecoyChance;
        public float Damage;

        /// <summary>ПЗРК: самолёт, ушедший с бреющего, ракета не догоняет. ПВО бьёт и в атмосфере.</summary>
        public bool RequirePass = true;
    }

    /// <summary>
    /// Подлёт ракеты ПВО или ПЗРК до самолёта (решение автора 2026-12-03): при пуске у пилота писк и предупреждение,
    /// через столько — попадание; ЛТЦ, отстрелянные в это окно, уводят ракету.
    /// </summary>
    public static readonly TimeSpan AirDefenceFlight = TimeSpan.FromSeconds(4);

    /// <summary>Пуск ПВО по самолёту: ракета придёт через <see cref="AirDefenceFlight"/>. В космосе — нет.</summary>
    public void LaunchAirDefence(EntityUid aircraft, float hitChance, float damage, bool requirePass,
        float decoyChance = 0.85f)
    {
        if (!TryComp<DHAircraftComponent>(aircraft, out var comp))
            return;

        // Космос: вне досягаемости всей ПВО и ПКО (предпочтение 2026-12-11).
        if (IsSpaceborne((aircraft, comp)))
            return;

        _manpads.Add(new PendingManpads
        {
            Aircraft = aircraft,
            Impact = _timing.CurTime + AirDefenceFlight,
            HitChance = Math.Min(0.95f, hitChance),
            DecoyChance = decoyChance,
            Damage = damage,
            RequirePass = requirePass,
        });
        Notify((aircraft, comp), Loc.GetString("dh-aircraft-missile-incoming",
            ("seconds", (int) AirDefenceFlight.TotalSeconds)), true);
    }

    private void InitializeManpads()
    {
        SubscribeLocalEvent<DHManpadsComponent, AfterInteractEvent>(OnManpadsAfterInteract);
        SubscribeLocalEvent<DHManpadsComponent, InteractUsingEvent>(OnManpadsInteractUsing);
        SubscribeLocalEvent<DHManpadsComponent, DHManpadsLockDoAfterEvent>(OnManpadsLock);
        SubscribeLocalEvent<DHManpadsComponent, DHManpadsReloadDoAfterEvent>(OnManpadsReload);
        SubscribeLocalEvent<DHManpadsComponent, ExaminedEvent>(OnManpadsExamined);
    }

    private void OnManpadsExamined(Entity<DHManpadsComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Loaded ? "dh-manpads-examine-loaded" : "dh-manpads-examine-empty"));
    }

    /// <summary>Штурмовик на бреющем над стрелком (та же карта, в дальности захвата).</summary>
    private Entity<DHAircraftComponent>? ManpadsTarget(EntityUid user, float range)
    {
        var xform = Transform(user);
        var position = _transform.GetWorldPosition(xform);
        Entity<DHAircraftComponent>? best = null;
        var bestDistance = range;
        var query = EntityQueryEnumerator<DHAircraftComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var planeXform))
        {
            if (comp.State != DHAircraftState.Pass || GroundMapUid(comp, planeXform) != xform.MapUid)
                continue;

            var distance = Vector2.Distance(_transform.GetWorldPosition(planeXform), position);
            if (distance > bestDistance)
                continue;

            bestDistance = distance;
            best = (uid, comp);
        }

        return best;
    }

    private void OnManpadsAfterInteract(Entity<DHManpadsComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        if (!TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded)
        {
            _popup.PopupEntity(Loc.GetString("dh-manpads-not-wielded"), ent, user);
            return;
        }

        if (!ent.Comp.Loaded)
        {
            _popup.PopupEntity(Loc.GetString("dh-manpads-empty"), ent, user);
            return;
        }

        // Только по штурмовику на бреющем: в атмосфере ПЗРК его не достаёт.
        if (ManpadsTarget(user, ent.Comp.Range) is not { } target)
        {
            _popup.PopupEntity(Loc.GetString("dh-manpads-no-target"), ent, user);
            return;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, _skills.ScaleDelay(user, "DHSkillHeavyWeapons", ent.Comp.LockTime) * _fieldRole.ManpadsLockMultiplier(user),
            new DHManpadsLockDoAfterEvent(), ent.Owner, used: ent.Owner)
        {
            BreakOnMove = true,
            NeedHand = true,
            BreakOnDropItem = true,
        });

        if (!started)
            return;

        _audio.PlayEntity(ent.Comp.LockSound, user, user);
        _popup.PopupEntity(Loc.GetString("dh-manpads-locking"), ent, user);
        WarnLocked(target);
    }

    private void OnManpadsLock(Entity<DHManpadsComponent> ent, ref DHManpadsLockDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !ent.Comp.Loaded)
            return;

        args.Handled = true;
        var user = args.User;
        if (!TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded)
            return;

        // Пока держали захват, штурмовик мог уйти с бреющего или из дальности.
        if (ManpadsTarget(user, ent.Comp.Range) is not { } target)
        {
            _popup.PopupEntity(Loc.GetString("dh-manpads-lost"), ent, user);
            return;
        }

        ent.Comp.Loaded = false;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.LaunchSound, user, AudioParams.Default.WithMaxDistance(30f));
        _popup.PopupEntity(Loc.GetString("dh-manpads-launched"), ent, user);
        _ewLaunches.RecordLaunch(user,
            TryComp<Content.Server._DarkestHour.Assault.DHAssaultFighterComponent>(user, out var shooter)
                ? shooter.Faction
                : null, false); // скан атмосферы РЭР

        // Подлёт — всегда 4 с с писком у пилота (решение автора 2026-12-03).
        LaunchAirDefence(target.Owner, ent.Comp.HitChance * AirDefenceFactor(target.Comp.Altitude), ent.Comp.Damage,
            true, ent.Comp.FlareDecoyChance);
    }

    private void UpdateManpads(TimeSpan now)
    {
        for (var i = _manpads.Count - 1; i >= 0; i--)
        {
            var missile = _manpads[i];
            if (now < missile.Impact)
                continue;

            _manpads.RemoveAt(i);
            if (!TryComp<DHAircraftComponent>(missile.Aircraft, out var comp))
                continue;

            var plane = (missile.Aircraft, comp);

            // ПЗРК: ушёл с бреющего — ракета не догнала. Сел или разбился — тоже мимо.
            if (IsSpaceborne((missile.Aircraft, comp)) ||
                (missile.RequirePass
                    ? comp.State != DHAircraftState.Pass
                    : comp.State is not (DHAircraftState.Pass or DHAircraftState.Airborne or DHAircraftState.Returning)))
            {
                continue;
            }

            if (now < comp.FlaresUntil && _random.Prob(missile.DecoyChance))
            {
                Notify(plane, Loc.GetString("dh-aircraft-manpads-decoyed"));
                continue;
            }

            if (!_random.Prob(missile.HitChance))
            {
                Notify(plane, Loc.GetString("dh-aircraft-manpads-missed"));
                continue;
            }

            _audio.PlayPvs(new SoundPathSpecifier("/Audio/_DarkestHour/Aviation/airburst.ogg"), missile.Aircraft,
                AudioParams.Default.WithMaxDistance(40f));
            Hit(missile.Aircraft, missile.Damage);
        }
    }

    private void OnManpadsInteractUsing(Entity<DHManpadsComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<DHManpadsMissileComponent>(args.Used))
            return;

        args.Handled = true;
        if (ent.Comp.Loaded)
        {
            _popup.PopupEntity(Loc.GetString("dh-manpads-already-loaded"), ent, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, _skills.ScaleDelay(args.User, "DHSkillHeavyWeapons", ent.Comp.ReloadTime),
            new DHManpadsReloadDoAfterEvent(), ent.Owner, ent.Owner, args.Used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnManpadsReload(Entity<DHManpadsComponent> ent, ref DHManpadsReloadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Loaded || args.Used is not { } missile ||
            !HasComp<DHManpadsMissileComponent>(missile))
        {
            return;
        }

        args.Handled = true;
        ent.Comp.Loaded = true;
        Dirty(ent);
        QueueDel(missile);
        _audio.PlayPvs(ent.Comp.ReloadSound, ent);
        _popup.PopupEntity(Loc.GetString("dh-manpads-reloaded"), ent, args.User);
    }
}
