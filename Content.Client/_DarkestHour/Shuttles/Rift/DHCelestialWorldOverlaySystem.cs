using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Shuttles.Rift;

/// <summary>
/// Monolith-style planets in space: textured disks at each celestial body's world position on star-system maps,
/// above the starfield parallax and below grids/ships. Reads <see cref="DHStarSystemMapComponent"/> + proto bodies.
/// </summary>
public sealed partial class DHCelestialWorldOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private DHCelestialWorldOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new DHCelestialWorldOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    public void DrawBodies(DrawingHandleWorld handle, MapId mapId, Box2 worldBounds)
    {
        if (mapId == MapId.Nullspace)
            return;

        var mapUid = _map.GetMapOrInvalid(mapId);
        if (!TryComp<DHStarSystemMapComponent>(mapUid, out var star) ||
            star.System == null ||
            !_proto.TryIndex(star.System.Value, out var system))
        {
            return;
        }

        var origin = star.Origin;
        foreach (var body in system.Bodies)
        {
            var radius = DHCelestial.EffectiveVisualRadius(body);
            if (radius <= 0f)
                continue;

            // Texture covers a soft glow around the disk; size so the opaque disk matches VisualRadius.
            var texWorld = radius / DHCelestial.SpriteDiskRadiusFraction;
            var half = texWorld * 0.5f;
            var center = origin + body.Position;
            var box = Box2.CenteredAround(center, new Vector2(texWorld, texWorld));
            if (!worldBounds.Intersects(box.Enlarged(half * 0.1f)))
                continue;

            var texture = _sprite.Frame0(DHCelestial.SpriteFor(body));
            // Soft tint toward body.Color so YAML colors still read without washing out the art.
            var modulate = Color.InterpolateBetween(Color.White, body.Color, 0.28f);
            if (body.Kind == DHCelestialKind.Star)
                modulate = Color.InterpolateBetween(Color.White, body.Color, 0.45f);

            handle.DrawTextureRect(texture, box, modulate);
        }
    }
}

public sealed class DHCelestialWorldOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    private readonly DHCelestialWorldOverlaySystem _system;

    public DHCelestialWorldOverlay(DHCelestialWorldOverlaySystem system)
    {
        _system = system;
        // Above Default starfield, below ship grids (same band as gas-layer back).
        ZIndex = ParallaxSystem.ParallaxZIndex + 1;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.MapId != MapId.Nullspace;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _system.DrawBodies(args.WorldHandle, args.MapId, args.WorldAABB);
    }
}
