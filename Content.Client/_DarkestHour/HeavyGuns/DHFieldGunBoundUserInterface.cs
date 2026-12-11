using Content.Client._DarkestHour.TacticalMap;
using Content.Shared._DarkestHour.HeavyGuns;
using Content.Shared._DarkestHour.Overwatch;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.HeavyGuns;

[UsedImplicitly]
public sealed partial class DHFieldGunBoundUserInterface : BoundUserInterface
{
    [Dependency] private IGameTiming _timing = default!;

    private DHFieldGunWindow? _window;
    private DHTacticalMapSystem? _terrain;
    private TimeSpan _nextRequest;

    public DHFieldGunBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _terrain = EntMan.System<DHTacticalMapSystem>();
        _window = this.CreateWindow<DHFieldGunWindow>();
        _window.OnAim += (azimuth, elevation, sector) =>
            SendMessage(new DHFieldGunAimMessage(azimuth, elevation, sector));
        _window.OnFire += () => SendMessage(new DHFieldGunFireMessage());
        _window.OnLoadCrate += proto => SendMessage(new DHFieldGunLoadCrateMessage(proto));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not DHFieldGunState gun)
            return;

        _window?.UpdateState(gun);

        // Местность тактической карты кэшируется на клиенте по версии — запрашиваем, если её нет.
        if (gun.Map is { TacticalMap: { } ground } map && _terrain != null && !_terrain.Has(ground, map.TerrainVersion) &&
            _timing.RealTime >= _nextRequest)
        {
            _nextRequest = _timing.RealTime + TimeSpan.FromSeconds(3);
            SendMessage(new DHTacticalMapRequestMessage { Map = null });
        }
    }
}
