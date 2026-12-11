using Content.Shared._DarkestHour.HeavyGuns;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.HeavyGuns;

[UsedImplicitly]
public sealed class DHSpaceTurretFccBoundUserInterface : BoundUserInterface
{
    private DHSpaceTurretFccWindow? _window;

    public DHSpaceTurretFccBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHSpaceTurretFccWindow>();
        _window.OnSelectBody += body => SendMessage(new DHSpaceTurretFccSelectBodyMessage(body));
        _window.OnSelectTarget += target => SendMessage(new DHSpaceTurretFccSelectTargetMessage(target));
        _window.OnSetDomain += domain => SendMessage(new DHSpaceTurretFccSetDomainMessage(domain));
        _window.OnSetSolution += solution => SendMessage(new DHSpaceTurretFccSetSolutionMessage(solution));
        _window.OnSetCoords += (body, position, code) =>
            SendMessage(new DHSpaceTurretFccSetCoordsMessage(body, position, code));
        _window.OnFire += (body, position, code, target, fireNow) =>
            SendMessage(new DHSpaceTurretFccFireMessage(body, position, code, target, fireNow));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHSpaceTurretFccState fcc)
            _window?.UpdateState(fcc);
    }
}
