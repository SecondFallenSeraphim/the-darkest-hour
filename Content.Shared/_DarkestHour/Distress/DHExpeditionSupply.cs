using Robust.Shared.GameStates;

namespace Content.Shared._DarkestHour.Distress;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHExpeditionPointsComponent : Component
{
    [DataField, AutoNetworkedField]
    /// <summary>Стартовый запас до sync с каталогом; держим как у Империи (150).</summary>
    public int Points = 150;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class DHExpeditionSupplyConsoleComponent : Component;
