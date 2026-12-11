using Content.Shared._DarkestHour.Carrier;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Carrier;

[UsedImplicitly]
public sealed class DHCarrierManeuverBoundUserInterface : BoundUserInterface
{
    private DHCarrierManeuverWindow? _window;

    public DHCarrierManeuverBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<DHCarrierManeuverWindow>();
        _window.OnAdjust += delta => SendMessage(new DHCarrierManeuverAdjustMessage(delta));
        _window.OnDodge += () => SendMessage(new DHCarrierManeuverDodgeMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is DHCarrierManeuverState maneuver)
            _window?.UpdateState(maneuver);
    }
}
