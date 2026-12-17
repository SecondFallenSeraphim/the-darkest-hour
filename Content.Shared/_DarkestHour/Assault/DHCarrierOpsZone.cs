namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Каноническая 3×3 ops-zone на кольце орбиты: contiguous longitude belts → cells,
/// вне дуги → <see cref="DHCarrierOrbitState.OverSector"/> = null (OutsideOps).
/// Layout MilitaryBase (1,1) — как PR #35 / docs/siege-ops-zone-3x3.md.
/// When <see cref="DHSiegeOpsLattice.LiveMultiCell"/> is false, the whole ops arc maps to
/// MilitaryBase only (orbit kept; multi-cell overflight idle).
/// </summary>
public static class DHCarrierOpsZone
{
    public const int OpsSize = 3;
    public const string CenterSector = "MilitaryBase";

    /// <summary>Центр ops-дуги (радианы). 0 = +X (восток карты поверхности).</summary>
    public const float OpsArcCenter = 0f;

    /// <summary>Полуширина всей ops-дуги: ±90° → 180° над зоной, 180° OutsideOps.</summary>
    public const float OpsArcHalfWidth = MathF.PI / 2f;

    /// <summary>Полуширина пояса одной ячейки (9 × 20° = 180°).</summary>
    public const float CellHalfWidth = OpsArcHalfWidth / 9f;

    /// <summary>Максимум непрерывного AtmosphereHover до premature crash.</summary>
    public static readonly TimeSpan AtmosphereHoverLimit = TimeSpan.FromMinutes(6);

    /// <summary>
    /// Порядок поясов по возрастанию λ (запад→восток по OpsX, юг→север по OpsY внутри колонки).
    /// 0…2 grid (MilitaryBase center). South row lock: OilRig | CoastDam | FieldVillage.
    /// Explicit array/list inits — collection expressions fail client ModLoader typecheck.
    /// </summary>
    public static readonly OpsCellDef[] Cells =
    {
        new("OilRig", 0, 0, "dh-operation-map-sector-oil-rig"),
        new("Forest", 0, 1, "dh-operation-map-sector-forest"),
        new("Mountains", 0, 2, "dh-operation-map-sector-mountains"),
        new("CoastDam", 1, 0, "dh-operation-map-sector-coast-dam"),
        new("MilitaryBase", 1, 1, "dh-operation-map-sector-military-base"),
        new("FoothillsPko", 1, 2, "dh-operation-map-sector-foothills-pko"),
        new("FieldVillage", 2, 0, "dh-operation-map-sector-field-village"),
        new("Spaceport", 2, 1, "dh-operation-map-sector-spaceport"),
        new("DesertRls", 2, 2, "dh-operation-map-sector-desert-rls"),
    };

    /// <summary>Road/tunnel neighbors — ONLY MB↔Spaceport, MB↔DesertRls, MB↔FoothillsPko.</summary>
    private static readonly Dictionary<string, string[]> Neighbors = new()
    {
        ["MilitaryBase"] = new[] { "Spaceport", "DesertRls", "FoothillsPko" },
        ["Spaceport"] = new[] { "MilitaryBase" },
        ["CoastDam"] = Array.Empty<string>(),
        ["OilRig"] = Array.Empty<string>(),
        ["Forest"] = Array.Empty<string>(),
        ["FieldVillage"] = Array.Empty<string>(),
        ["DesertRls"] = new[] { "MilitaryBase" },
        ["FoothillsPko"] = new[] { "MilitaryBase" },
        ["Mountains"] = Array.Empty<string>(),
    };

    public readonly record struct OpsCellDef(string Id, int OpsX, int OpsY, string NameLocId);

    /// <summary>CenterAngle пояса ячейки (радианы) по индексу 0…8 в <see cref="Cells"/>.</summary>
    public static float CellCenterAngle(int index)
    {
        // Индекс 0 у западного края дуги, 8 у восточного; центр дуги = OpsArcCenter.
        var step = CellHalfWidth * 2f;
        var first = OpsArcCenter - OpsArcHalfWidth + CellHalfWidth;
        return DHCarrierOrbitMath.Normalize(first + index * step);
    }

    public static bool InOpsArc(float orbitAngleRad) =>
        DHCarrierOrbitMath.InArc(orbitAngleRad, OpsArcCenter, OpsArcHalfWidth);

    /// <summary>λ → id сектора или null (OutsideOps).</summary>
    public static string? SectorAtLongitude(float orbitAngleRad)
    {
        if (!InOpsArc(orbitAngleRad))
            return null;

        // One-map live path: entire 180° ops arc is MilitaryBase (no phantom neighbor cells).
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return CenterSector;

        for (var i = 0; i < Cells.Length; i++)
        {
            if (DHCarrierOrbitMath.InArc(orbitAngleRad, CellCenterAngle(i), CellHalfWidth))
                return Cells[i].Id;
        }

        return null;
    }

    public static bool TryGetOpsCell(string sectorId, out int opsX, out int opsY)
    {
        foreach (var cell in Cells)
        {
            if (cell.Id != sectorId)
                continue;
            opsX = cell.OpsX;
            opsY = cell.OpsY;
            return true;
        }

        opsX = 0;
        opsY = 0;
        return false;
    }

    /// <summary>
    /// Заполняет/обновляет пояса CenterAngle/HalfWidth и OpsX/OpsY на списке секторов.
    /// Пустой список: one-map → только MilitaryBase; multi-cell → 9 stub-узлов 3×3.
    /// </summary>
    public static void ApplyBelts(List<DHPlanetSectorEntry> sectors, Func<string, string>? localize = null)
    {
        localize ??= static id => id;

        if (sectors.Count == 0)
        {
            if (!DHSiegeOpsLattice.LiveMultiCell)
            {
                var center = CenterCell();
                sectors.Add(MakeEntry(center, localize(center.NameLocId), oneMap: true));
                return;
            }

            foreach (var cell in Cells)
                sectors.Add(MakeEntry(cell, localize(cell.NameLocId)));

            return;
        }

        var byId = new Dictionary<string, DHPlanetSectorEntry>(sectors.Count);
        foreach (var sector in sectors)
            byId[sector.Id] = sector;

        var oneMap = !DHSiegeOpsLattice.LiveMultiCell || sectors.Count < 5;
        for (var i = 0; i < Cells.Length; i++)
        {
            var cell = Cells[i];
            if (!byId.TryGetValue(cell.Id, out var sector))
                continue;

            // Entry/UI lattice is −1…+1; belt cells are 0…2.
            sector.OpsX = (sbyte)(cell.OpsX - 1);
            sector.OpsY = (sbyte)(cell.OpsY - 1);
            sector.LayoutX = cell.OpsX - 1;
            sector.LayoutY = cell.OpsY - 1;
            if (oneMap)
            {
                // Whole ops arc belongs to the sole live surface.
                sector.CenterAngle = OpsArcCenter;
                sector.HalfWidth = OpsArcHalfWidth;
                sector.Neighbors = new List<string>();
            }
            else
            {
                sector.CenterAngle = CellCenterAngle(i);
                sector.HalfWidth = CellHalfWidth;
                if (sector.Neighbors.Count == 0 && Neighbors.TryGetValue(cell.Id, out var n))
                    sector.Neighbors = new List<string>(n);
            }

            if (sector.OrbitSlots.Count == 0)
                sector.OrbitSlots = new List<string> { cell.Id };
        }
    }

    private static OpsCellDef CenterCell()
    {
        foreach (var cell in Cells)
        {
            if (cell.Id == CenterSector)
                return cell;
        }

        return new OpsCellDef(CenterSector, 1, 1, "dh-operation-map-sector-military-base");
    }

    private static DHPlanetSectorEntry MakeEntry(OpsCellDef cell, string name, bool oneMap = false)
    {
        var index = Array.FindIndex(Cells, c => c.Id == cell.Id);
        Neighbors.TryGetValue(cell.Id, out var n);
        var multiNeighbors = !oneMap && n != null;
        return new DHPlanetSectorEntry
        {
            Id = cell.Id,
            Name = name,
            Neighbors = multiNeighbors ? new List<string>(n!) : new List<string>(),
            OpsX = (sbyte)(cell.OpsX - 1),
            OpsY = (sbyte)(cell.OpsY - 1),
            LayoutX = cell.OpsX - 1,
            LayoutY = cell.OpsY - 1,
            OrbitSlots = new List<string> { cell.Id },
            CenterAngle = oneMap ? OpsArcCenter : CellCenterAngle(index),
            HalfWidth = oneMap ? OpsArcHalfWidth : CellHalfWidth,
        };
    }

    /// <summary>Оставшееся время AtmosphereHover; null если не в режиме.</summary>
    public static TimeSpan? HoverRemaining(DHCarrierOrbitState orbit)
    {
        if (orbit.Mode != DHCarrierOrbitMode.AtmosphereHover)
            return null;

        var left = AtmosphereHoverLimit - orbit.AtmosphereHoverElapsed;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }
}
