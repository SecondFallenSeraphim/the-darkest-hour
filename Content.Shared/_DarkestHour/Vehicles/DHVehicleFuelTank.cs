using Robust.Shared.GameStates;

namespace Content.Shared._DarkestHour.Vehicles;

/// <summary>
/// Переносная канистра / бак горючего для техники (Siege P2b): клик по машине или «Заправить из бака рядом».
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHVehicleFuelTankComponent : Component;
