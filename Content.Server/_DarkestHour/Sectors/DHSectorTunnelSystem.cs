using System.Numerics;
using Content.Server._DarkestHour.Levels;
using Content.Shared._DarkestHour.Assault;
using Content.Shared.Ghost.Components;
using Content.Shared.Movement.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Server._DarkestHour.Sectors;

/// <summary>
/// Дорожный тоннель 10 тайлов по <see cref="DHSectorTunnelStubComponent"/> (#21):
/// столкновение → map-hop на парный stub с сохранением поперечного смещения.
/// </summary>
public sealed partial class DHSectorTunnelSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DHZTransitSystem _zTransit = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DHSectorTunnelStubComponent, StartCollideEvent>(OnStartCollide);
    }

    private void OnStartCollide(Entity<DHSectorTunnelStubComponent> portal, ref StartCollideEvent args)
    {
        var entity = args.OtherEntity;
        if (!HasComp<InputMoverComponent>(entity) && !HasComp<MobMoverComponent>(entity) &&
            !HasComp<GhostComponent>(entity))
            return;

        TryHop(entity, portal);
    }

    public bool TryHop(EntityUid entity, Entity<DHSectorTunnelStubComponent> portal)
    {
        var now = _timing.CurTime;
        if (TryComp<DHSectorTunnelCooldownComponent>(entity, out var cool) && cool.Until > now)
            return false;

        if (portal.Comp.Pair is not { } pairUid || !Exists(pairUid) ||
            !TryComp<DHSectorTunnelStubComponent>(pairUid, out var pair))
            return false;

        var entityPos = _transform.GetWorldPosition(entity);
        var portalPos = _transform.GetWorldPosition(portal);
        var pairPos = _transform.GetWorldPosition(pairUid);

        var crossAxisY = IsNorthSouth(portal.Comp.Direction);
        var delta = entityPos - portalPos;
        var cross = crossAxisY ? delta.X : delta.Y;
        var half = portal.Comp.Width / 2f;
        cross = Math.Clamp(cross, -half, half);

        var dest = IsNorthSouth(pair.Direction)
            ? new Vector2(pairPos.X + cross, pairPos.Y)
            : new Vector2(pairPos.X, pairPos.Y + cross);

        dest += InwardOffset(pair);

        var mapId = Transform(pairUid).MapID;
        _zTransit.MoveTo(entity, new MapCoordinates(dest, mapId));

        EnsureComp<DHSectorTunnelCooldownComponent>(entity).Until = now + TimeSpan.FromSeconds(1.5);
        return true;
    }

    private static bool IsNorthSouth(string direction) =>
        direction.Equals("N", StringComparison.OrdinalIgnoreCase) ||
        direction.Equals("S", StringComparison.OrdinalIgnoreCase);

    private static Vector2 InwardOffset(DHSectorTunnelStubComponent tunnel) =>
        tunnel.Direction.ToUpperInvariant() switch
        {
            "N" => new Vector2(0f, -1.5f),
            "S" => new Vector2(0f, 1.5f),
            "E" => new Vector2(-1.5f, 0f),
            "W" => new Vector2(1.5f, 0f),
            _ => new Vector2(1.5f, 0f),
        };
}
