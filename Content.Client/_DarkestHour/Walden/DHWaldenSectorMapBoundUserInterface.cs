using Content.Shared._DarkestHour.Walden;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Walden;

[UsedImplicitly]
public sealed class DHWaldenSectorMapBoundUserInterface : BoundUserInterface
{
    private DHWaldenSectorMapWindow? _window;

    public DHWaldenSectorMapBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<DHWaldenSectorMapWindow>();
        _window.OnPublish += (lines, labels) => SendMessage(new DHWaldenSectorMapPublishMessage(lines, labels));
        _window.OnClear += () => SendMessage(new DHWaldenSectorMapClearMessage());
        _window.OnReveal += systemId => SendMessage(new DHWaldenSectorMapRevealMessage(systemId));
        _window.OnPlaceMarker += (kind, pos, systemId, label) =>
            SendMessage(new DHWaldenSectorMapPlaceMarkerMessage(kind, pos, systemId, label));
        _window.OnClearMarkers += () => SendMessage(new DHWaldenSectorMapClearMarkersMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is DHWaldenSectorMapState map)
            _window?.UpdateState(map);
    }
}
