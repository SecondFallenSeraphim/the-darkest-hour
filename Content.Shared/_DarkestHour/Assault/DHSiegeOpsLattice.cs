namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Каноническая 3×3 ops-решётка Осады (docs/siege-ops-zone-3x3.md): Military Base в центре.
/// Runtime индексы −1…+1 (центр 0,0); прототипы/пояса хранят 0…2 (MilitaryBase = 1,1).
/// Live play (2026-12-17): <see cref="LiveMultiCell"/> = false — одна карта MilitaryBase;
/// полный 3×3 остаётся в словарях для позднего re-enable, но живой путь его не строит.
/// </summary>
public static class DHSiegeOpsLattice
{
    public const string CenterSectorId = "MilitaryBase";
    public const string GraphId = "DHSiegeSectorGraph";

    /// <summary>
    /// Hard-gate: live ops path must not assume a filled 3×3 lattice.
    /// Keep orbit; overflight/tacmap collapse to MilitaryBase until multi-map returns.
    /// Readonly (not const) so gated multi-cell branches stay compilable for re-enable.
    /// </summary>
    public static readonly bool LiveMultiCell = false;

    /// <summary>
    /// Ячейки: OpsX −1…+1 (W→E), OpsY −1…+1 (S→N). Центр (0,0) = MilitaryBase.
    /// Южный ряд: OilRig | CoastDam | FieldVillage.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (sbyte X, sbyte Y)> Cells =
        new Dictionary<string, (sbyte, sbyte)>
        {
            ["Mountains"] = (-1, 1),
            ["FoothillsPko"] = (0, 1),
            ["DesertRls"] = (1, 1),
            ["Forest"] = (-1, 0),
            ["MilitaryBase"] = (0, 0),
            ["Spaceport"] = (1, 0),
            ["OilRig"] = (-1, -1),
            ["CoastDam"] = (0, -1),
            ["FieldVillage"] = (1, -1),
        };

    /// <summary>
    /// Road/tunnel neighbors — ONLY MB↔Spaceport, MB↔DesertRls, MB↔FoothillsPko.
    /// OilRig has no road/tunnel links (shuttle only).
    /// new[] — not collection expressions: client ModLoader sandbox / ILVerify rejects those.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> CardinalNeighbors =
        new Dictionary<string, string[]>
        {
            ["Mountains"] = Array.Empty<string>(),
            ["FoothillsPko"] = new[] { "MilitaryBase" },
            ["DesertRls"] = new[] { "MilitaryBase" },
            ["Forest"] = Array.Empty<string>(),
            ["MilitaryBase"] = new[] { "FoothillsPko", "Spaceport", "DesertRls" },
            ["Spaceport"] = new[] { "MilitaryBase" },
            ["OilRig"] = Array.Empty<string>(),
            ["CoastDam"] = Array.Empty<string>(),
            ["FieldVillage"] = Array.Empty<string>(),
        };

    public static bool TryGetCell(string sectorId, out sbyte opsX, out sbyte opsY)
    {
        if (Cells.TryGetValue(sectorId, out var cell))
        {
            opsX = cell.X;
            opsY = cell.Y;
            return true;
        }

        opsX = 0;
        opsY = 0;
        return false;
    }

    public static void EnsureOpsIndices(DHPlanetSectorEntry sector)
    {
        if (sector.HasOpsCell)
            return;

        if (!TryGetCell(sector.Id, out var x, out var y))
            return;

        sector.OpsX = x;
        sector.OpsY = y;
        sector.LayoutX = x;
        sector.LayoutY = y;
    }

    /// <summary>Live UI/orbit may draw the 3×3 grid only when the gate is on and enough cells are present.</summary>
    public static bool ShouldDrawLattice(int sectorCount) => LiveMultiCell && sectorCount >= 5;
}
