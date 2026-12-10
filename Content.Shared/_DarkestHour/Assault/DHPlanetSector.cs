using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

// Siege multi-sector planet (author 2026-12-10): sector graph stubs + 10-tile tunnel mouths.
// Runtime transit/graph systems expand this; map generators emit matching ids.

namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Horizontal Siege sector (author 2026-12-10): one surface map (+ Z stack) in the planet graph.
/// Sector graph / tunnel map-hop systems own runtime wiring; map generators place matching ids.
/// </summary>
[Prototype("dhPlanetSector")]
public sealed partial class DHPlanetSectorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId Name = string.Empty;

    [DataField]
    public LocId? Description;

    /// <summary>Surface map path for this sector (Z0). Levels come from the station's DHPlanetBase.</summary>
    [DataField]
    public ResPath? MapPath;

    /// <summary>Neighbor sector prototype ids (tunnel stubs on the map should match these).</summary>
    [DataField]
    public List<string> Neighbors = new();

    /// <summary>Republic garrison spawn / home sector.</summary>
    [DataField]
    public bool RepublicHome;

    /// <summary>Station entity prototype id (e.g. DHStationMilitaryBase).</summary>
    [DataField]
    public string? StationProto;
}

/// <summary>
/// Map marker for a 10-tile-wide inter-sector tunnel mouth. Transit systems resolve Neighbor to a paired stub.
/// </summary>
[RegisterComponent]
public sealed partial class DHSectorTunnelStubComponent : Component
{
    /// <summary>Target sector prototype id (e.g. Spaceport).</summary>
    [DataField(required: true)]
    public string Neighbor = string.Empty;

    /// <summary>Cardinal mouth facing the map edge: N / S / E / W.</summary>
    [DataField]
    public string Direction = string.Empty;
}
