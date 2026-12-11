using Content.Client.UserInterface.Systems.Ghost;
using Content.Shared._DarkestHour.Assault;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Assault;

/// <summary>Ghost HUD: Ready for reinforcement wave + countdown until next wave.</summary>
public sealed partial class DHAssaultGhostSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public DHAssaultReinforcementStatusEvent? Status { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<DHAssaultReinforcementStatusEvent>(OnStatus);
    }

    private void OnStatus(DHAssaultReinforcementStatusEvent ev)
    {
        Status = ev;
        _ui.GetUIController<GhostUIController>().UpdateGui();
    }

    public void SetReady(bool ready)
    {
        RaiseNetworkEvent(new DHAssaultReinforcementReadyEvent { Ready = ready });
    }

    public void Clear()
    {
        Status = null;
        _ui.GetUIController<GhostUIController>().UpdateGui();
    }
}
