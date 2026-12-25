using Robust.Shared.GameObjects;

namespace Content.Server.Atmos;

/// <summary>
/// Raised on a map after <see cref="EntitySystems.AtmosphereSystem.SetMapAtmosphere"/>.
/// </summary>
[ByRefEvent]
public readonly record struct MapAtmosphereChangedEvent(EntityUid Map);
