using System.Numerics;
using Content.Shared._DarkestHour.Assault;
using Content.Shared.Roles;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._DarkestHour.Walden;

/// <summary>
/// Настольная / тактическая карта сектора Вальден (порт идеи CMU tacmap canvas).
/// Отдельный компьютер — без Overwatch: нет списка бойцов, камер и приказов по отрядам.
/// Холст с линиями и подписями синхронизируется между консолями одной стороны.
/// Туман войны и маркеры разведки — для офицера разведки (§7 / §12.6 плана осады).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHWaldenSectorMapComponent : Component
{
    [DataField]
    public DHAssaultFaction Faction = DHAssaultFaction.Republic;

    /// <summary>Можно ли рисовать и публиковать холст с этой консоли.</summary>
    [DataField]
    public bool CanDraw = true;

    /// <summary>Можно ли с этой консоли раскрывать системы и ставить маркеры разведки.</summary>
    [DataField]
    public bool CanIntel = true;

    /// <summary>
    /// Если true — ставить маркеры / раскрывать системы могут только должности из <see cref="IntelJobs"/>.
    /// Ложные по умолчанию, пока роли офицера разведки не вмержены из лобби-PR.
    /// </summary>
    [DataField]
    public bool RestrictIntelToJobs;

    /// <summary>Должности офицера разведки (Имп / Респ / ОНК).</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> IntelJobs = new()
    {
        "DHCarrierScoutOfficer",
        "DHGarrisonScoutOfficer",
        "DHEKScoutOfficer",
    };

    [DataField]
    public ProtoId<DHWaldenSectorPrototype> Sector = "DHWaldenSector";

    [DataField]
    public TimeSpan PublishCooldown = TimeSpan.FromSeconds(8);

    [DataField]
    public int MaxLines = 256;

    [DataField]
    public int MaxLabels = 64;

    [DataField]
    public int MaxLabelLength = 48;

    [DataField]
    public int MaxMarkers = 32;

    [DataField]
    public int MaxMarkerLabelLength = 32;

    /// <summary>Очки командования за первое раскрытие системы для стороны.</summary>
    [DataField]
    public float RevealPoints = 75f;

    /// <summary>Через сколько контактный маркер становится «устаревшим» (бледным).</summary>
    [DataField]
    public TimeSpan ContactStaleAfter = TimeSpan.FromMinutes(5);

    [ViewVariables]
    public TimeSpan NextPublish;
}

/// <summary>Сектор Вальден: системы и межсистемные связи для настольной карты.</summary>
[Prototype("dhWaldenSector")]
public sealed partial class DHWaldenSectorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public List<DHWaldenSystemEntry> Systems = new();

    [DataField]
    public List<DHWaldenSystemLink> Links = new();
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHWaldenSystemEntry
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public LocId? Body;

    [DataField]
    public LocId? Blurb;

    /// <summary>Положение на холсте карты (нормализовано 0…1).</summary>
    [DataField(required: true)]
    public Vector2 Position;

    [DataField]
    public Color Color = Color.FromHex("#8FA6C8");

    [DataField]
    public LocId? Attacker;

    [DataField]
    public LocId? Defender;
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class DHWaldenSystemLink
{
    [DataField(required: true)]
    public string From = string.Empty;

    [DataField(required: true)]
    public string To = string.Empty;

    [DataField]
    public LocId? Label;
}

[DataRecord, Serializable, NetSerializable]
public readonly partial record struct DHWaldenMapLine(Vector2 Start, Vector2 End, Color Color, float Thickness = 2f);

/// <summary>Маркер разведки на секторной карте (не Overwatch / не поверхностный tacmap).</summary>
[Serializable, NetSerializable]
public sealed class DHWaldenIntelMarker
{
    public int Id;
    public string? SystemId;
    public Vector2 Position;
    public DHWaldenIntelMarkerKind Kind;
    public string Label = string.Empty;
    public bool Stale;
}

[Serializable, NetSerializable]
public enum DHWaldenIntelMarkerKind : byte
{
    Hostile,
    Friendly,
    Objective,
    Contact,
    Waypoint,
}

[Serializable, NetSerializable]
public enum DHWaldenSectorMapUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum DHWaldenMapTool : byte
{
    Pan,
    Draw,
    Write,
    Mark,
}

[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapState : BoundUserInterfaceState
{
    public string SectorId;
    public string SectorName;
    public List<DHWaldenSystemEntry> Systems;
    public List<DHWaldenSystemLink> Links;
    public List<DHWaldenMapLine> Lines;
    /// <summary>Подписи в координатах холста 0…1000 (как CMU tactical labels).</summary>
    public Dictionary<Vector2i, string> Labels;
    public string? ActiveConflictId;
    public string? ActiveConflictLabel;
    public bool CanDraw;
    public bool CanIntel;
    public TimeSpan NextPublish;
    public DHAssaultFaction Faction;
    /// <summary>Системы, раскрытые разведкой этой стороны (активный конфликт всегда раскрыт).</summary>
    public HashSet<string> RevealedSystems;
    public List<DHWaldenIntelMarker> Markers;

    public DHWaldenSectorMapState(
        string sectorId,
        string sectorName,
        List<DHWaldenSystemEntry> systems,
        List<DHWaldenSystemLink> links,
        List<DHWaldenMapLine> lines,
        Dictionary<Vector2i, string> labels,
        string? activeConflictId,
        string? activeConflictLabel,
        bool canDraw,
        bool canIntel,
        TimeSpan nextPublish,
        DHAssaultFaction faction,
        HashSet<string> revealedSystems,
        List<DHWaldenIntelMarker> markers)
    {
        SectorId = sectorId;
        SectorName = sectorName;
        Systems = systems;
        Links = links;
        Lines = lines;
        Labels = labels;
        ActiveConflictId = activeConflictId;
        ActiveConflictLabel = activeConflictLabel;
        CanDraw = canDraw;
        CanIntel = canIntel;
        NextPublish = nextPublish;
        Faction = faction;
        RevealedSystems = revealedSystems;
        Markers = markers;
    }
}

[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapPublishMessage : BoundUserInterfaceMessage
{
    public List<DHWaldenMapLine> Lines;
    public Dictionary<Vector2i, string> Labels;

    public DHWaldenSectorMapPublishMessage(List<DHWaldenMapLine> lines, Dictionary<Vector2i, string> labels)
    {
        Lines = lines;
        Labels = labels;
    }
}

[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapClearMessage : BoundUserInterfaceMessage;

/// <summary>Офицер разведки раскрывает систему — снимает туман войны для стороны.</summary>
[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapRevealMessage : BoundUserInterfaceMessage
{
    public string SystemId;

    public DHWaldenSectorMapRevealMessage(string systemId)
    {
        SystemId = systemId;
    }
}

/// <summary>Поставить маркер разведки (на систему или в точку холста 0…1).</summary>
[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapPlaceMarkerMessage : BoundUserInterfaceMessage
{
    public DHWaldenIntelMarkerKind Kind;
    public Vector2 Position;
    public string? SystemId;
    public string Label;

    public DHWaldenSectorMapPlaceMarkerMessage(DHWaldenIntelMarkerKind kind, Vector2 position, string? systemId, string label)
    {
        Kind = kind;
        Position = position;
        SystemId = systemId;
        Label = label;
    }
}

[Serializable, NetSerializable]
public sealed class DHWaldenSectorMapClearMarkersMessage : BoundUserInterfaceMessage;
