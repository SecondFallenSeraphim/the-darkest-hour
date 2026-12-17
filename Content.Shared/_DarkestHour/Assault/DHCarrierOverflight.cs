namespace Content.Shared._DarkestHour.Assault;

/// <summary>
/// Сводка пролёта ops-зоны по непрерывной долготе λ и <see cref="DHCarrierOrbitState.AngularRate"/>.
/// Пояса — <see cref="DHCarrierOpsZone"/> (180° ops / 180° OutsideOps, 9×20° when multi-cell).
/// One-map live path collapses the ops arc to MilitaryBase only.
/// </summary>
public static class DHCarrierOverflight
{
    /// <summary>Макс. |угловой скорости| марша, °/с (консоль cruise).</summary>
    public const float MaxCruiseRateDegPerSec = 8f;

    /// <summary>Полная ширина одного пояса, градусы.</summary>
    public static float CellWidthDegrees =>
        DHCarrierOpsZone.CellHalfWidth * 2f * (180f / MathF.PI);

    /// <summary>Полуширина ops-дуги, градусы (±).</summary>
    public static float OpsArcHalfDegrees =>
        DHCarrierOpsZone.OpsArcHalfWidth * (180f / MathF.PI);

    public static float ToDegreesPerSec(float angularRateRad) => angularRateRad * (180f / MathF.PI);

    public static float PeriodSeconds(float absRateDegPerSec) =>
        absRateDegPerSec < 1e-6f ? float.PositiveInfinity : 360f / absRateDegPerSec;

    public static float OpsPassSeconds(float absRateDegPerSec) =>
        absRateDegPerSec < 1e-6f ? float.PositiveInfinity : 180f / absRateDegPerSec;

    public static float CellDwellSeconds(float absRateDegPerSec) =>
        absRateDegPerSec < 1e-6f ? float.PositiveInfinity : CellWidthDegrees / absRateDegPerSec;

    /// <summary>Индекс пояса 0…8 или −1 (OutsideOps). One-map: 0 inside ops arc, else −1.</summary>
    public static int BeltIndexAt(float orbitAngleRad)
    {
        if (!DHCarrierOpsZone.InOpsArc(orbitAngleRad))
            return -1;

        if (!DHSiegeOpsLattice.LiveMultiCell)
            return 0;

        for (var i = 0; i < DHCarrierOpsZone.Cells.Length; i++)
        {
            if (DHCarrierOrbitMath.InArc(orbitAngleRad, DHCarrierOpsZone.CellCenterAngle(i),
                    DHCarrierOpsZone.CellHalfWidth))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Остаток текущего пояса (или OutsideOps-дуги) по знаку скорости, секунды.
    /// Null — скорость ≈ 0.
    /// </summary>
    public static float? RemainingSeconds(float orbitAngleRad, float angularRateRad)
    {
        var rateDeg = MathF.Abs(ToDegreesPerSec(angularRateRad));
        if (rateDeg < 1e-6f)
            return null;

        var lonDeg = DHCarrierOrbitMath.ToDegrees(orbitAngleRad);
        // Нормализуем в (−180, 180] относительно центра ops (0°).
        var signed = lonDeg;
        if (signed > 180f)
            signed -= 360f;

        float remainingDeg;
        var belt = BeltIndexAt(orbitAngleRad);
        if (belt >= 0)
        {
            float center;
            float half;
            if (!DHSiegeOpsLattice.LiveMultiCell)
            {
                center = 0f;
                half = OpsArcHalfDegrees;
            }
            else
            {
                center = DHCarrierOrbitMath.ToDegrees(DHCarrierOpsZone.CellCenterAngle(belt));
                if (center > 180f)
                    center -= 360f;
                half = CellWidthDegrees * 0.5f;
            }

            var lo = center - half;
            var hi = center + half;
            remainingDeg = angularRateRad >= 0f ? hi - signed : signed - lo;
        }
        else
        {
            // OutsideOps: дуга от +90° через 180°/−180° к −90° (и обратно при −rate).
            if (angularRateRad >= 0f)
            {
                remainingDeg = signed >= OpsArcHalfDegrees
                    ? 360f - signed - OpsArcHalfDegrees
                    : -OpsArcHalfDegrees - signed;
            }
            else
            {
                remainingDeg = signed <= -OpsArcHalfDegrees
                    ? signed + 360f - OpsArcHalfDegrees
                    : signed - OpsArcHalfDegrees;
            }
        }

        remainingDeg = MathF.Max(0f, remainingDeg);
        return remainingDeg / rateDeg;
    }

    /// <summary>Порядок секторов по направлению ротации (W→E при +rate).</summary>
    public static IReadOnlyList<string> PathIds(float angularRateRad)
    {
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return new[] { DHCarrierOpsZone.CenterSector };

        var cells = DHCarrierOpsZone.Cells;
        if (angularRateRad >= 0f)
        {
            var forward = new string[cells.Length];
            for (var i = 0; i < cells.Length; i++)
                forward[i] = cells[i].Id;
            return forward;
        }

        var reverse = new string[cells.Length];
        for (var i = 0; i < cells.Length; i++)
            reverse[i] = cells[cells.Length - 1 - i].Id;
        return reverse;
    }

    public static string FormatSectorLabel(string? overSector, Func<string, string>? localize = null)
    {
        if (string.IsNullOrEmpty(overSector))
            return "OutsideOps";

        var name = localize?.Invoke(overSector) ?? overSector;
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return name;

        if (!DHCarrierOpsZone.TryGetOpsCell(overSector, out var x, out var y))
            return overSector;

        return $"{name} (ops {x},{y})";
    }

    public static string FormatPath(float angularRateRad, Func<string, string>? localize = null)
    {
        var ids = PathIds(angularRateRad);
        localize ??= static id => id;
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return localize(ids[0]);

        var dir = angularRateRad >= 0f ? "W→E" : "E→W";
        var parts = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
            parts[i] = localize(ids[i]);
        return $"{dir}: {string.Join(" → ", parts)}";
    }

    public static string FormatTiming(float orbitAngleRad, float angularRateRad)
    {
        var rateDeg = MathF.Abs(ToDegreesPerSec(angularRateRad));
        if (rateDeg < 1e-6f)
            return "rate 0 °/s · parked on λ";

        var ops = OpsPassSeconds(rateDeg);
        var period = PeriodSeconds(rateDeg);
        var remain = RemainingSeconds(orbitAngleRad, angularRateRad);
        var remainText = remain is { } r ? $" · remain ~{r:0.#}s" : string.Empty;
        if (!DHSiegeOpsLattice.LiveMultiCell)
            return $"ops pass ~{ops:0.#}s · period ~{period:0.#}s{remainText}";

        var cell = CellDwellSeconds(rateDeg);
        return $"cell ~{cell:0.#}s · ops pass ~{ops:0.#}s · period ~{period:0.#}s{remainText}";
    }

    /// <summary>Локализованное имя сектора по id (Loc keys из ops zone).</summary>
    public static string LocalizeSectorId(string sectorId)
    {
        foreach (var cell in DHCarrierOpsZone.Cells)
        {
            if (cell.Id == sectorId)
                return Loc.GetString(cell.NameLocId);
        }

        return sectorId;
    }
}
