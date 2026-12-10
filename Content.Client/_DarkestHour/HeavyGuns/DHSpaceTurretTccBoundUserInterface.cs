using Content.Shared._DarkestHour.HeavyGuns;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.HeavyGuns;

[UsedImplicitly]
public sealed class DHSpaceTurretTccBoundUserInterface : BoundUserInterface
{
    private DHSpaceTurretTccWindow? _window;

    public DHSpaceTurretTccBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHSpaceTurretTccWindow>();
        _window.OnSetAngles += (traverse, elevation) =>
            SendMessage(new DHSpaceTurretTccSetAnglesMessage(traverse, elevation));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHSpaceTurretTccState tcc)
            _window?.UpdateState(tcc);
    }
}
