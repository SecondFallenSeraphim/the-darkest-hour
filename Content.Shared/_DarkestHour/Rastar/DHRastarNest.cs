using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Rastar;

/// <summary>
/// Поверхность для гнезда на стенном наросте (аналог RuCM/RMC <c>XenoNestSurface</c>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHRastarNestSurfaceComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId Nest = "DHRastarNest";

    [DataField, AutoNetworkedField]
    public TimeSpan DoAfter = TimeSpan.FromSeconds(8);

    /// <summary>Активное гнездо на этом наросте (один слот — lean v1).</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? NestEntity;
}

/// <summary>Визуальное гнездо, удерживающее жертву на наросте.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHRastarNestComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Surface;

    [DataField, AutoNetworkedField]
    public EntityUid? Nested;

    [DataField]
    public TimeSpan UnnestDelay = TimeSpan.FromSeconds(5);
}

/// <summary>Жертва, закреплённая в гнезде — без движения и действий.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHRastarNestedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Nest;

    [ViewVariables]
    public bool Detached;
}

[Serializable, NetSerializable]
public sealed partial class DHRastarNestDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHRastarUnnestDoAfterEvent : SimpleDoAfterEvent;
