using Content.Shared._DarkestHour.Carrier;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Carrier;

[UsedImplicitly]
public sealed class DHCarrierCruiseBoundUserInterface : BoundUserInterface
{
    private DHCarrierCruiseWindow? _window;

    public DHCarrierCruiseBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<DHCarrierCruiseWindow>();
        _window.OnSetRate += rate => SendMessage(new DHCarrierCruiseSetRateMessage(rate));
        _window.OnPark += body => SendMessage(new DHCarrierCruiseParkMessage(body));
        _window.OnTransit += body => SendMessage(new DHCarrierCruiseTransitMessage(body));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is DHCarrierCruiseState cruise)
            _window?.UpdateState(cruise);
    }
}
