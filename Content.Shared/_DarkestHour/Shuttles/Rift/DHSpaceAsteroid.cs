using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._DarkestHour.Shuttles.Rift;

/// <summary>
/// Physical rock spawned near a celestial <see cref="DHCelestialKind.Asteroid"/> map icon
/// when a ship flies close. Collidable; despawned when everyone leaves the proximity.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DHSpaceAsteroidComponent : Component
{
    /// <summary>Id of the <see cref="DHCelestialBody"/> this rock embodies.</summary>
    [DataField]
    public string BodyId = string.Empty;

    [DataField]
    public string SystemId = string.Empty;
}

/// <summary>Prototype used for near-field asteroid embodiment.</summary>
public static class DHSpaceAsteroid
{
    public static readonly EntProtoId RockProto = "DHSpaceAsteroidRock";

    /// <summary>Spawn physical rock when a ship is closer than this (meters).</summary>
    public const float SpawnRangeMeters = 8_000f;

    /// <summary>Despawn when nearest ship is farther than this (meters).</summary>
    public const float DespawnRangeMeters = 14_000f;
}
