using Content.Client._DarkestHour.TacticalMap;
using Content.Shared._DarkestHour.Overwatch;
using Content.Shared._DarkestHour.Recon;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.Recon;

/// <summary>Пост РЭР: офицер РЭР авианосца или радиотехник Республики.</summary>
public sealed partial class DHEWConsoleBoundUserInterface : BoundUserInterface
{
    [Dependency] private IGameTiming _timing = default!;

    private DHEWConsoleWindow? _window;
    private DHTacticalMapSystem? _terrain;
    private TimeSpan _nextRequest;

    public DHEWConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _terrain = EntMan.System<DHTacticalMapSystem>();
        _window = this.CreateWindow<DHEWConsoleWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.OnAction += (action, point) => SendMessage(new DHEWActionMessage(action, point));
        _window.OnStopPoint += () => SendMessage(new DHEWStopPointMessage());
        _window.OnPassive += enabled => SendMessage(new DHEWPassiveMessage(enabled));
        _window.OnJamTier += () => SendMessage(new DHEWJamTierMessage());
        _window.OnLevelSelected += map => SendMessage(new DHTacticalMapRequestMessage { Map = map });

        if (State is DHEWConsoleState state)
            UpdateState(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_window == null || state is not DHEWConsoleState cast)
            return;

        _window.UpdateState(cast);

        // Местность тактической карты кэшируется на клиенте по версии — запрашиваем, если её нет.
        if (cast.Map is { TacticalMap: { } ground } map && _terrain != null && !_terrain.Has(ground, map.TerrainVersion) &&
            _timing.RealTime >= _nextRequest)
        {
            _nextRequest = _timing.RealTime + TimeSpan.FromSeconds(3);
            SendMessage(new DHTacticalMapRequestMessage { Map = null });
        }
    }
}
