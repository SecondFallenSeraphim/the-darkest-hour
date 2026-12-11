using Content.Shared._DarkestHour.Carrier;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Carrier;

public sealed class DHShipShieldBoundUserInterface : BoundUserInterface
{
    private DHShipShieldWindow? _window;

    public DHShipShieldBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHShipShieldWindow>();
        _window.OnToggleRaised += raised => SendMessage(new DHShipShieldToggleRaisedMessage(raised));
        _window.OnToggleSegment += (segment, enabled) =>
            SendMessage(new DHShipShieldToggleSegmentMessage(segment, enabled));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is DHShipShieldState shield)
            _window?.UpdateState(shield);
    }
}
