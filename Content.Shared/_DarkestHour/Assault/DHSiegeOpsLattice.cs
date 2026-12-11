namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Каноническая 3×3 ops-решётка Осады (docs/siege-ops-zone-3x3.md): Military Base в центре.
/// Ids совпадают с <c>DHSiegeSectorGraph</c> / sectors.yml (#23). UI и atmo-slice читают OpsX/OpsY.
/// </summary>
public static class DHSiegeOpsLattice
{
    public const string CenterSectorId = "MilitaryBase";
    public const string GraphId = "DHSiegeSectorGraph";

    /// <summary>
    /// Ячейки: OpsX −1…+1 (W→E), OpsY −1…+1 (S→N). Центр (0,0) = MilitaryBase.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (sbyte X, sbyte Y)> Cells =
        new Dictionary<string, (sbyte, sbyte)>
        {
            // NW / N / NE
            ["Mountains"] = (-1, 1),
            ["FoothillsPko"] = (0, 1),
            ["DesertRls"] = (1, 1),
            // W / C / E
            ["Forest"] = (-1, 0),
            ["MilitaryBase"] = (0, 0),
            ["Spaceport"] = (1, 0),
            // SW / S / SE
            ["CoastDam"] = (-1, -1),
            ["FieldVillage"] = (0, -1),
            ["OilRig"] = (1, -1),
        };

    /// <summary>Соседи по рёбрам 3×3 (не диагонали) — согласовано с кольцом вокруг базы + побережье.</summary>
    // new[] — not collection expressions: client ModLoader sandbox / ILVerify rejects those.
    public static readonly IReadOnlyDictionary<string, string[]> CardinalNeighbors =
        new Dictionary<string, string[]>
        {
            ["Mountains"] = new[] { "FoothillsPko", "Forest" },
            ["FoothillsPko"] = new[] { "Mountains", "DesertRls", "MilitaryBase" },
            ["DesertRls"] = new[] { "FoothillsPko", "Spaceport" },
            ["Forest"] = new[] { "Mountains", "MilitaryBase", "CoastDam" },
            ["MilitaryBase"] = new[] { "FoothillsPko", "Spaceport", "FieldVillage", "Forest" },
            ["Spaceport"] = new[] { "DesertRls", "MilitaryBase", "OilRig" },
            ["CoastDam"] = new[] { "Forest", "FieldVillage" },
            ["FieldVillage"] = new[] { "CoastDam", "MilitaryBase", "OilRig" },
            ["OilRig"] = new[] { "FieldVillage", "Spaceport" },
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

    /// <summary>Заполняет OpsX/OpsY и LayoutX/Y = Ops, если ячейка известна и Ops ещё не заданы.</summary>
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
}
