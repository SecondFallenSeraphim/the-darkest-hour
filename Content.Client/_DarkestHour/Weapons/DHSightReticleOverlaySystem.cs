using System.Numerics;
using Content.Shared._DarkestHour.Weapons.Optics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._DarkestHour.Weapons;

/// <summary>
/// Прицельная сетка в режиме ПТУР / ракетной пусковой (осада P1b). Без тяжёлого scope-mask.
/// </summary>
public sealed partial class DHSightReticleOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;

    private DHSightReticleOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new DHSightReticleOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    public bool TryGetActive(out bool showReticle)
    {
        showReticle = false;
        if (_player.LocalEntity is not { } local ||
            !TryComp<DHSightOperatorComponent>(local, out var op))
        {
            return false;
        }

        showReticle = op.ShowReticle;
        return showReticle;
    }
}

public sealed class DHSightReticleOverlay(DHSightReticleOverlaySystem system) : Overlay
{
    private static readonly Color Cross = Color.FromHex("#c8e6a0").WithAlpha(0.85f);
    private static readonly Color Tick = Color.FromHex("#9cbc70").WithAlpha(0.7f);

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return system.TryGetActive(out _);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!system.TryGetActive(out _))
            return;

        var handle = args.ScreenHandle;
        var center = args.ViewportBounds.Center;
        const float arm = 22f;
        const float gap = 6f;
        const float tick = 5f;

        // Перекрестье с зазором у центра (как у прицела ПТУР).
        handle.DrawLine(center + new Vector2(-arm, 0), center + new Vector2(-gap, 0), Cross);
        handle.DrawLine(center + new Vector2(gap, 0), center + new Vector2(arm, 0), Cross);
        handle.DrawLine(center + new Vector2(0, -arm), center + new Vector2(0, -gap), Cross);
        handle.DrawLine(center + new Vector2(0, gap), center + new Vector2(0, arm), Cross);

        // Короткие риски по осям.
        foreach (var d in new[] { 12f, 18f })
        {
            handle.DrawLine(center + new Vector2(-d, -tick), center + new Vector2(-d, tick), Tick);
            handle.DrawLine(center + new Vector2(d, -tick), center + new Vector2(d, tick), Tick);
            handle.DrawLine(center + new Vector2(-tick, -d), center + new Vector2(tick, -d), Tick);
            handle.DrawLine(center + new Vector2(-tick, d), center + new Vector2(tick, d), Tick);
        }

        handle.DrawCircle(center, 1.5f, Cross);
    }
}
