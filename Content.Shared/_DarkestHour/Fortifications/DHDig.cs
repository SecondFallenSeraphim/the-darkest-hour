using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Fortifications;

/// <summary>
/// Копаемая порода на −1/−2 (P4b): не путать с непроходимым <c>DHRockMass</c> на поверхности.
/// Лопатой (<see cref="DHEntrenchingToolComponent"/>) роют ход или шахту вниз.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHDiggableRockComponent : Component
{
    /// <summary>Тайл пола, который остаётся после выемки.</summary>
    [DataField]
    public ProtoId<Content.Shared.Maps.ContentTileDefinition> FloorTile = "DHFloorDiggableRock";
}

/// <summary>Свежая выработка: без <see cref="DHMiningSupportComponent"/> рядом осыпается.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DHExcavationComponent : Component
{
    /// <summary>Когда выкопали (сервер ставит на MapInit).</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan DugAt;

    /// <summary>Через сколько без подпорки обвал.</summary>
    [DataField]
    public TimeSpan UnsupportedLifetime = TimeSpan.FromMinutes(3);

    /// <summary>Прототип породы при обвале.</summary>
    [DataField]
    public EntProtoId CaveInRock = "DHDiggableRock";

    /// <summary>Радиус поиска подпорки (метры).</summary>
    [DataField]
    public float SupportRange = 1.6f;
}

/// <summary>Подпорка туннеля: удерживает соседние <see cref="DHExcavationComponent"/>.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHMiningSupportComponent : Component;

/// <summary>Набор подпорок: ставится лопаткой/рукой в выработку.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHMiningSupportKitComponent : Component
{
    [DataField]
    public EntProtoId Deployed = "DHMiningSupport";

    [DataField]
    public TimeSpan DeployTime = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class DHDigRockDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DHDigShaftDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetCoordinates Coordinates;

    private DHDigShaftDoAfterEvent()
    {
    }

    public DHDigShaftDoAfterEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class DHMiningSupportDeployDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetCoordinates Coordinates;

    private DHMiningSupportDeployDoAfterEvent()
    {
    }

    public DHMiningSupportDeployDoAfterEvent(NetCoordinates coordinates)
    {
        Coordinates = coordinates;
    }

    public override DoAfterEvent Clone() => this;
}
