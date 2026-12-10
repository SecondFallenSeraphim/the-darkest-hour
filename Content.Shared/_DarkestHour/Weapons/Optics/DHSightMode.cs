using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._DarkestHour.Weapons.Optics;

/// <summary>
/// Прицельный режим ПТУР / ракетной пусковой (осада P1b): zoom + сетка при управлении орудием.
/// Баллистика F&amp;F у техники не меняется — только UX.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHSightModeComponent : Component
{
    /// <summary>Минимальное отдаление камеры в прицеле (берётся max с crewZoom / gunnerZoomBonus).</summary>
    [DataField]
    public float Zoom = 2.5f;

    /// <summary>Рисовать прицельную сетку у оператора.</summary>
    [DataField]
    public bool ShowReticle = true;
}

/// <summary>
/// Активный прицельный режим на операторе (сеть → клиентский оверлей сетки).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHSightOperatorComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool ShowReticle = true;

    /// <summary>Предел MaxZoom до входа в прицел (вернуть при выходе).</summary>
    [ViewVariables]
    public Vector2? PreviousMaxZoom;
}
