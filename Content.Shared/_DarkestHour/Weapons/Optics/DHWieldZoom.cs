using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._DarkestHour.Weapons.Optics;

/// <summary>
/// Крупный прицел (осада P1a): при удержании двумя руками отдаляет камеру через ContentEye
/// (как crewZoom техники), а не только сдвигает взгляд к курсору.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHWieldZoomComponent : Component
{
    /// <summary>Множитель отдаления камеры (&gt;1 — видно дальше). 1 — не трогать ContentEye.</summary>
    [DataField]
    public float Zoom = 1f;

    /// <summary>Кому сейчас выставлен этот зум (снимаем при unwield / снятии обвеса).</summary>
    [ViewVariables]
    public EntityUid? User;

    /// <summary>Предел MaxZoom до применения — вернуть при снятии.</summary>
    [ViewVariables]
    public Vector2? PreviousMaxZoom;
}
