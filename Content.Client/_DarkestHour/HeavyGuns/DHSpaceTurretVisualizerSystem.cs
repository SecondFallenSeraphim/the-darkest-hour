using Content.Shared._DarkestHour.HeavyGuns;
using Robust.Client.GameObjects;

namespace Content.Client._DarkestHour.HeavyGuns;

/// <summary>
/// Placeholder: башня поворачивается по Traverse (градусы). Elevation — только в UI до art pass.
/// </summary>
public sealed partial class DHSpaceTurretVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<DHSpaceTurretComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var turret, out var sprite))
        {
            // 0° traverse — «вперёд» спрайта; положительный — против часовой.
            var rotation = Angle.FromDegrees(-turret.Traverse);
            if (_sprite.LayerMapTryGet((uid, sprite), "turret", out var index, false))
                _sprite.LayerSetRotation((uid, sprite), index, rotation);
            else
                _sprite.SetRotation((uid, sprite), rotation);
        }
    }
}
