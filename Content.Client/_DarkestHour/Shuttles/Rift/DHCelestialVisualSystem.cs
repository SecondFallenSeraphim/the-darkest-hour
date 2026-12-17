using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Shuttles.Rift;

/// <summary>
/// Wires RSI state/tint onto <see cref="DHCelestialVisualComponent"/> marker entities.
/// Km-scale disks are drawn by <see cref="DHCelestialWorldOverlaySystem"/>; markers stay sprite-invisible in play.
/// </summary>
public sealed partial class DHCelestialVisualSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DHCelestialVisualComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<DHCelestialVisualComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<DHCelestialVisualComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnState(Entity<DHCelestialVisualComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent);
    }

    private void Apply(Entity<DHCelestialVisualComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (!TryResolveBody(ent, out var body))
            return;

        _sprite.LayerSetSprite((ent.Owner, sprite), 0, DHCelestial.SpriteFor(body));
        var tint = Color.InterpolateBetween(Color.White, body.Color, 0.28f);
        _sprite.LayerSetColor((ent.Owner, sprite), 0, tint);
    }

    private bool TryResolveBody(Entity<DHCelestialVisualComponent> ent, out DHCelestialBody body)
    {
        body = default!;
        var xform = Transform(ent);
        if (xform.MapUid is not { } mapUid ||
            !TryComp<DHStarSystemMapComponent>(mapUid, out var star) ||
            star.System == null ||
            !_proto.TryIndex(star.System.Value, out var system))
        {
            return false;
        }

        foreach (var candidate in system.Bodies)
        {
            if (candidate.Id != ent.Comp.BodyId)
                continue;
            body = candidate;
            return true;
        }

        return false;
    }
}
