using System.Collections.Generic;

namespace Content.Shared._DarkestHour.HeavyGuns;

/// <summary>
/// Правила огня полевых пушек / миномётов по графу секторов (Siege S4).
/// Миномёты — <see cref="SameSectorOnly"/>; 75/90 — только в соседний сектор, не через 2+.
/// </summary>
public static class DHSectorFire
{
    /// <summary>Навес в соседний сектор: дольше летит.</summary>
    public const float CrossSectorFlightFactor = 1.35f;

    /// <summary>Навес / прямая в соседний: больше разброс.</summary>
    public const float CrossSectorSpreadFactor = 1.5f;

    /// <summary>
    /// Можно ли бить из <paramref name="fromSector"/> в <paramref name="targetSector"/>.
    /// Пустой / совпадающий target = тот же сектор. При <paramref name="sameSectorOnly"/> — только он.
    /// Иначе target обязан быть в <paramref name="neighbors"/> (ровно один hop).
    /// </summary>
    public static bool AllowsTarget(
        string? fromSector,
        string? targetSector,
        IReadOnlyList<string>? neighbors,
        bool sameSectorOnly)
    {
        if (string.IsNullOrEmpty(targetSector) ||
            (!string.IsNullOrEmpty(fromSector) && targetSector == fromSector))
        {
            return true;
        }

        if (sameSectorOnly)
            return false;

        if (string.IsNullOrEmpty(fromSector) || neighbors == null)
            return false;

        for (var i = 0; i < neighbors.Count; i++)
        {
            if (neighbors[i] == targetSector)
                return true;
        }

        return false;
    }

    public static bool IsCrossSector(string? fromSector, string? targetSector)
    {
        return !string.IsNullOrEmpty(fromSector) &&
               !string.IsNullOrEmpty(targetSector) &&
               fromSector != targetSector;
    }
}
