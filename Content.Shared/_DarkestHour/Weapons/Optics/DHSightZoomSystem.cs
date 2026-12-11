using System.Numerics;
using Content.Shared.Hands.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Network;

namespace Content.Shared._DarkestHour.Weapons.Optics;

/// <summary>
/// Общий ContentEye zoom для крупной оптики (wield) и прицела ПТУР.
/// Не трогает высотный zoom: DHHeightViewSystem не перебивает TargetZoom ≠ DefaultZoom.
/// Артиллерийский gunnerZoomBonus учитывается снаружи (max с SightZoom).
/// </summary>
public sealed partial class DHSightZoomSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DHWieldZoomComponent, ItemWieldedEvent>(OnWielded);
        SubscribeLocalEvent<DHWieldZoomComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<DHWieldZoomComponent, ComponentStartup>(OnWieldZoomStartup);
        SubscribeLocalEvent<DHWieldZoomComponent, ComponentShutdown>(OnWieldZoomShutdown);
    }

    private void OnWielded(Entity<DHWieldZoomComponent> ent, ref ItemWieldedEvent args)
    {
        ApplyWieldZoom(ent, args.User);
    }

    private void OnUnwielded(Entity<DHWieldZoomComponent> ent, ref ItemUnwieldedEvent args)
    {
        ClearWieldZoom(ent, args.User);
    }

    private void OnWieldZoomStartup(Entity<DHWieldZoomComponent> ent, ref ComponentStartup args)
    {
        // Обвес повесили на уже взятое в две руки оружие.
        if (!TryComp<WieldableComponent>(ent, out var wield) || !wield.Wielded)
            return;

        var parent = Transform(ent).ParentUid;
        if (!parent.IsValid() || !HasComp<HandsComponent>(parent))
            return;

        ApplyWieldZoom(ent, parent);
    }

    private void OnWieldZoomShutdown(Entity<DHWieldZoomComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.User is { } user)
            ClearWieldZoom(ent, user);
    }

    private void ApplyWieldZoom(Entity<DHWieldZoomComponent> ent, EntityUid user)
    {
        if (_net.IsClient || ent.Comp.Zoom <= 1.001f)
            return;

        if (ent.Comp.User == user)
            return;

        if (ent.Comp.User is { } previous)
            ClearWieldZoom(ent, previous);

        if (!TryComp<ContentEyeComponent>(user, out var eye))
            return;

        // Уже в прицеле ПТУР / за пультом — не перебиваем их MaxZoom-стек.
        if (HasComp<DHSightOperatorComponent>(user))
            return;

        ent.Comp.User = user;
        ent.Comp.PreviousMaxZoom = eye.MaxZoom;
        var zoom = new Vector2(ent.Comp.Zoom);
        _contentEye.SetMaxZoom(user, Vector2.Max(eye.MaxZoom, zoom), eye);
        _contentEye.SetZoom(user, zoom, eye: eye);
        // PVS увеличивает EyeCursorOffset.pvsIncrease (WieldableSystem); здесь только ContentEye.
    }

    private void ClearWieldZoom(Entity<DHWieldZoomComponent> ent, EntityUid user)
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.User != user)
            return;

        if (ent.Comp.PreviousMaxZoom is { } previous &&
            TryComp<ContentEyeComponent>(user, out var eye) &&
            !HasComp<DHSightOperatorComponent>(user))
        {
            _contentEye.SetMaxZoom(user, previous, eye);
            _contentEye.ResetZoom(user, eye);
        }

        ent.Comp.User = null;
        ent.Comp.PreviousMaxZoom = null;
    }

    /// <summary>
    /// Только флаг сетки (зум уже выставил caller — пульт техники со своим PreviousMaxZoom).
    /// </summary>
    public void MarkOperator(EntityUid user, bool showReticle)
    {
        if (_net.IsClient)
            return;

        var op = EnsureComp<DHSightOperatorComponent>(user);
        op.ShowReticle = showReticle;
        Dirty(user, op);
    }

    /// <summary>Снять флаг сетки без сброса камеры (камера — у пульта техники).</summary>
    public void ClearOperator(EntityUid user)
    {
        if (_net.IsClient)
            return;

        RemComp<DHSightOperatorComponent>(user);
    }

    /// <summary>Полный прицельный режим: zoom + сетка (пехотный ПТУР).</summary>
    public void EnterSight(EntityUid user, DHSightModeComponent sight, float zoom)
    {
        if (_net.IsClient || zoom <= 1.001f)
            return;

        if (!TryComp<ContentEyeComponent>(user, out var eye))
            return;

        var op = EnsureComp<DHSightOperatorComponent>(user);
        if (op.PreviousMaxZoom == null)
            op.PreviousMaxZoom = eye.MaxZoom;

        op.ShowReticle = sight.ShowReticle;
        Dirty(user, op);

        var z = new Vector2(zoom);
        _contentEye.SetMaxZoom(user, Vector2.Max(eye.MaxZoom, z), eye);
        _contentEye.SetZoom(user, z, eye: eye);
        _eye.SetPvsScale(user, zoom);
    }

    /// <summary>Выйти из прицела; камеру сбрасываем только если EnterSight её ставил.</summary>
    public void ExitSight(EntityUid user)
    {
        if (_net.IsClient || !TryComp<DHSightOperatorComponent>(user, out var op))
            return;

        if (op.PreviousMaxZoom is { } previous && TryComp<ContentEyeComponent>(user, out var eye))
        {
            _contentEye.SetMaxZoom(user, previous, eye);
            _contentEye.ResetZoom(user, eye);
        }

        RemComp<DHSightOperatorComponent>(user);
    }
}
