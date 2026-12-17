using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Assault;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.TacticalMap;

/// <summary>
/// «Карта операции»: 3×3 ops-решётка (когда <see cref="DHSiegeOpsLattice.LiveMultiCell"/>)
/// или свободный / one-map граф; владение, мачты, дуга покрытия авианосца.
/// <see cref="Large"/> — крупный вид для авиаконсолей.
/// </summary>
public sealed class DHOperationMapControl : Control
{
    private static readonly Color RepublicColor = Color.FromHex("#7fcf4f");
    private static readonly Color EmpireColor = Color.FromHex("#e8604a");
    private static readonly Color NeutralColor = Color.FromHex("#d0d0d0");
    private static readonly Color RingColor = Color.FromHex("#3a4550");
    private static readonly Color CoverageColor = Color.FromHex("#6fc3ff");
    private static readonly Color CarrierColor = Color.FromHex("#ffe066");
    private static readonly Color OnlineColor = Color.FromHex("#7fcf4f");
    private static readonly Color OfflineColor = Color.FromHex("#a05050");
    private static readonly Color EdgeColor = Color.FromHex("#5a6a78");
    private static readonly Color CoveredFill = Color.FromHex("#6fc3ff").WithAlpha(0.18f);
    private static readonly Color ActiveFill = Color.FromHex("#ffe066").WithAlpha(0.22f);
    private static readonly Color OverflyFill = Color.FromHex("#ffe066").WithAlpha(0.35f);
    private static readonly Color OpsBeltColor = Color.FromHex("#6fc3ff").WithAlpha(0.55f);
    private static readonly Color OpsBeltActive = Color.FromHex("#ffe066").WithAlpha(0.95f);
    private static readonly Color GridLine = Color.FromHex("#2a333c");

    private readonly Font _font;
    private readonly Font _fontSmall;
    private DHOperationMapState? _state;

    /// <summary>Крупная карта операции для пилота (flight / weapons).</summary>
    public bool Large;

    public DHOperationMapControl()
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        _font = DHFonts.Terminal(cache, 11);
        _fontSmall = DHFonts.Terminal(cache, 9);
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void SetState(DHOperationMapState? state)
    {
        _state = state;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Color.FromHex("#0b0d0f"));

        if (_state == null || _state.Sectors.Count == 0)
        {
            handle.DrawString(_font, new Vector2(12, 12), Loc.GetString("dh-operation-map-empty"), NeutralColor);
            return;
        }

        if (UseLattice(_state))
            DrawLattice(handle, _state);
        else
            DrawFreeGraph(handle, _state);

        DrawLegend(handle, Large);
        // Status + overflight HUD share the bottom strip (drawn in DrawOverflightHud).
    }

    private static bool UseLattice(DHOperationMapState state)
    {
        if (!DHSiegeOpsLattice.ShouldDrawLattice(state.Sectors.Count))
            return false;

        var withOps = 0;
        foreach (var sector in state.Sectors)
        {
            if (sector.HasOpsCell || DHSiegeOpsLattice.Cells.ContainsKey(sector.Id))
                withOps++;
        }

        return withOps >= 5;
    }

    private void DrawLattice(DrawingHandleScreen handle, DHOperationMapState state)
    {
        var margin = Large ? 56f : 48f;
        var legendPad = Large ? 72f : 56f;
        var bottomPad = Large ? 72f : 60f;
        var left = margin;
        var top = legendPad;
        var size = MathF.Min(PixelSize.X - margin * 2f, PixelSize.Y - legendPad - bottomPad);
        left = (PixelSize.X - size) * 0.5f;
        var cell = size / 3f;

        // Сетка 3×3.
        for (var i = 0; i <= 3; i++)
        {
            var t = i / 3f;
            handle.DrawLine(new Vector2(left, top + t * size), new Vector2(left + size, top + t * size), GridLine);
            handle.DrawLine(new Vector2(left + t * size, top), new Vector2(left + t * size, top + size), GridLine);
        }

        // Орбитальное кольцо вокруг решётки + авианосец.
        var center = new Vector2(left + size * 0.5f, top + size * 0.5f);
        var ringRadius = size * 0.58f;
        handle.DrawCircle(center, ringRadius, RingColor.WithAlpha(0.55f), false);
        DrawOpsBelts(handle, center, ringRadius, state.Orbit);
        DrawCoverageArc(handle, center, ringRadius, state.Orbit);
        DrawCarrierMarker(handle, center, ringRadius, state.Orbit);
        DrawOverflightHud(handle, state.Orbit);

        var byCell = new Dictionary<(sbyte, sbyte), DHPlanetSectorEntry>();
        foreach (var sector in state.Sectors)
        {
            var (x, y) = ResolveOps(sector);
            byCell[(x, y)] = sector;
        }

        for (sbyte oy = 1; oy >= -1; oy--)
        {
            for (sbyte ox = -1; ox <= 1; ox++)
            {
                var cx = left + (ox + 1) * cell + cell * 0.5f;
                var cy = top + (1 - oy) * cell + cell * 0.5f;
                if (!byCell.TryGetValue((ox, oy), out var sector))
                {
                    handle.DrawString(_fontSmall, new Vector2(cx - 20f, cy - 6f), "—", NeutralColor.WithAlpha(0.35f));
                    continue;
                }

                var covered = IsCovered(sector, state.Orbit);
                var overflying = IsOverflying(sector, state.Orbit);
                var active = state.ActiveSectorId != null &&
                             string.Equals(state.ActiveSectorId, sector.Id, StringComparison.Ordinal);
                DrawSectorCard(handle, new Vector2(cx, cy), sector, covered, active, Large ? cell * 0.88f : cell * 0.82f,
                    overflying);
            }
        }
    }

    private void DrawFreeGraph(DrawingHandleScreen handle, DHOperationMapState state)
    {
        var center = new Vector2(PixelSize.X, PixelSize.Y) * 0.5f;
        var ringRadius = MathF.Min(PixelSize.X, PixelSize.Y) * 0.40f;
        var graphScale = ringRadius * 0.55f;

        handle.DrawCircle(center, ringRadius, RingColor, false);
        DrawOpsBelts(handle, center, ringRadius, state.Orbit);
        DrawCoverageArc(handle, center, ringRadius, state.Orbit);
        DrawCarrierMarker(handle, center, ringRadius, state.Orbit);
        DrawOverflightHud(handle, state.Orbit);

        var positions = new Dictionary<string, Vector2>(state.Sectors.Count);
        foreach (var sector in state.Sectors)
            positions[sector.Id] = center + new Vector2(sector.LayoutX, -sector.LayoutY) * graphScale;

        foreach (var sector in state.Sectors)
        {
            if (!positions.TryGetValue(sector.Id, out var from))
                continue;

            foreach (var neighbor in sector.Neighbors)
            {
                if (!positions.TryGetValue(neighbor, out var to))
                    continue;
                if (string.CompareOrdinal(sector.Id, neighbor) > 0)
                    continue;
                handle.DrawLine(from, to, EdgeColor);
            }
        }

        foreach (var sector in state.Sectors)
        {
            if (!positions.TryGetValue(sector.Id, out var p))
                continue;
            var active = state.ActiveSectorId != null &&
                         string.Equals(state.ActiveSectorId, sector.Id, StringComparison.Ordinal);
            DrawSectorCard(handle, p, sector, IsCovered(sector, state.Orbit), active, 150f,
                IsOverflying(sector, state.Orbit));
        }
    }

    private static (sbyte X, sbyte Y) ResolveOps(DHPlanetSectorEntry sector)
    {
        if (sector.HasOpsCell)
            return (sector.OpsX!.Value, sector.OpsY!.Value);

        if (DHSiegeOpsLattice.TryGetCell(sector.Id, out var x, out var y))
            return (x, y);

        return ((sbyte) Math.Clamp((int) MathF.Round(sector.LayoutX), -1, 1),
            (sbyte) Math.Clamp((int) MathF.Round(sector.LayoutY), -1, 1));
    }

    private void DrawSectorCard(
        DrawingHandleScreen handle,
        Vector2 center,
        DHPlanetSectorEntry sector,
        bool covered,
        bool active,
        float maxWidth,
        bool overflying = false)
    {
        var ownerColor = FactionColor(sector.Owner);
        var mastLines = Math.Clamp(sector.Masts.Count, sector.Masts.Count == 0 ? 1 : 0, Large ? 8 : 5);
        if (sector.Masts.Count == 0)
            mastLines = 1;
        else
            mastLines = Math.Min(sector.Masts.Count, Large ? 8 : 5);

        var width = Math.Clamp(maxWidth - 8f, 96f, Large ? 210f : 150f);
        var height = 26f + mastLines * (Large ? 13f : 11f) + (sector.Masts.Count > mastLines ? 12f : 0f);
        height = MathF.Min(height, maxWidth - 8f);
        var topLeft = center - new Vector2(width, height) * 0.5f;
        var box = new UIBox2(topLeft, topLeft + new Vector2(width, height));

        if (overflying)
        {
            var glow = new UIBox2(box.Left - 6f, box.Top - 6f, box.Right + 6f, box.Bottom + 6f);
            handle.DrawRect(glow, OverflyFill);
        }
        else if (active)
        {
            var glow = new UIBox2(box.Left - 5f, box.Top - 5f, box.Right + 5f, box.Bottom + 5f);
            handle.DrawRect(glow, ActiveFill);
        }
        else if (covered)
        {
            var glow = new UIBox2(box.Left - 4f, box.Top - 4f, box.Right + 4f, box.Bottom + 4f);
            handle.DrawRect(glow, CoveredFill);
        }

        handle.DrawRect(box, Color.Black.WithAlpha(0.82f));
        handle.DrawRect(box, active ? CarrierColor : ownerColor, false);
        handle.DrawString(_font, topLeft + new Vector2(6f, 4f), ShortName(sector.Name, Large ? 22 : 16), ownerColor);

        if (sector.Masts.Count == 0)
        {
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f),
                Loc.GetString("dh-operation-map-no-masts"), NeutralColor.WithAlpha(0.7f));
            return;
        }

        var max = Math.Min(sector.Masts.Count, Large ? 8 : 5);
        for (var i = 0; i < max; i++)
        {
            var mast = sector.Masts[i];
            var color = mast.Online ? OnlineColor : OfflineColor;
            var mark = mast.Online ? "+" : "-";
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f + i * (Large ? 13f : 11f)),
                $"{mark} {ShortName(mast.Name, Large ? 20 : 14)}", color);
        }

        if (sector.Masts.Count > max)
        {
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f + max * (Large ? 13f : 11f)),
                Loc.GetString("dh-operation-map-masts-more", ("count", sector.Masts.Count - max)), NeutralColor);
        }
    }

    private void DrawOpsBelts(DrawingHandleScreen handle, Vector2 center, float radius, DHCarrierOrbitState orbit)
    {
        var current = DHCarrierOpsZone.SectorAtLongitude(orbit.OrbitAngle);
        if (!DHSiegeOpsLattice.LiveMultiCell)
        {
            // One contiguous ops arc → MilitaryBase; no 9-cell lattice paint.
            var color = current != null ? OpsBeltActive : OpsBeltColor;
            DrawArcSegment(handle, center, radius,
                DHCarrierOpsZone.OpsArcCenter - DHCarrierOpsZone.OpsArcHalfWidth,
                DHCarrierOpsZone.OpsArcCenter + DHCarrierOpsZone.OpsArcHalfWidth,
                color);
        }
        else
        {
            for (var i = 0; i < DHCarrierOpsZone.Cells.Length; i++)
            {
                var cell = DHCarrierOpsZone.Cells[i];
                var mid = DHCarrierOpsZone.CellCenterAngle(i);
                var half = DHCarrierOpsZone.CellHalfWidth;
                var color = string.Equals(cell.Id, current, StringComparison.Ordinal)
                    ? OpsBeltActive
                    : OpsBeltColor;
                DrawArcSegment(handle, center, radius, mid - half, mid + half, color);
            }
        }

        // OutsideOps arc (dim).
        DrawArcSegment(handle, center, radius,
            DHCarrierOpsZone.OpsArcCenter + DHCarrierOpsZone.OpsArcHalfWidth,
            DHCarrierOpsZone.OpsArcCenter + MathF.PI + DHCarrierOpsZone.OpsArcHalfWidth,
            RingColor.WithAlpha(0.35f));

        // Direction tick from carrier along rate.
        if (MathF.Abs(orbit.AngularRate) > 1e-6f)
        {
            var dir = orbit.AngularRate >= 0f ? 1f : -1f;
            var tipAngle = orbit.OrbitAngle + dir * 0.18f;
            var from = center + new Vector2(MathF.Cos(orbit.OrbitAngle), -MathF.Sin(orbit.OrbitAngle)) * radius;
            var to = center + new Vector2(MathF.Cos(tipAngle), -MathF.Sin(tipAngle)) * (radius + 10f);
            handle.DrawLine(from, to, CarrierColor);
        }
    }

    private static void DrawArcSegment(DrawingHandleScreen handle, Vector2 center, float radius, float start,
        float end, Color color)
    {
        var steps = Math.Max(6, (int) (MathF.Abs(end - start) * 28f));
        Vector2? prev = null;
        for (var i = 0; i <= steps; i++)
        {
            var t = start + (end - start) * (i / (float) steps);
            var p = center + new Vector2(MathF.Cos(t), -MathF.Sin(t)) * radius;
            if (prev is { } a)
                handle.DrawLine(a, p, color);
            prev = p;
        }
    }

    private void DrawOverflightHud(DrawingHandleScreen handle, DHCarrierOrbitState orbit)
    {
        var sector = DHCarrierOverflight.FormatSectorLabel(orbit.OverSector, DHCarrierOverflight.LocalizeSectorId);
        var path = DHCarrierOverflight.FormatPath(orbit.AngularRate, DHCarrierOverflight.LocalizeSectorId);
        var timing = DHCarrierOverflight.FormatTiming(orbit.OrbitAngle, orbit.AngularRate);
        var x = 10f;
        var y = PixelSize.Y - (Large ? 58f : 46f);
        if (_state is { StatusText: { Length: > 0 } status })
        {
            handle.DrawString(_fontSmall, new Vector2(x, y), status, NeutralColor);
            y += 12f;
        }

        handle.DrawString(_fontSmall, new Vector2(x, y),
            Loc.GetString("dh-operation-map-overflight", ("sector", sector)), CarrierColor);
        handle.DrawString(_fontSmall, new Vector2(x, y + 12f),
            Loc.GetString("dh-operation-map-path", ("path", ShortName(path, Large ? 72 : 48))), NeutralColor);
        handle.DrawString(_fontSmall, new Vector2(x, y + 24f),
            Loc.GetString("dh-operation-map-timing", ("timing", timing)), CoverageColor);
    }

    private void DrawCoverageArc(DrawingHandleScreen handle, Vector2 center, float radius, DHCarrierOrbitState orbit)
    {
        var half = Math.Clamp(orbit.CoverageHalfAngle, 0.05f, MathF.PI);
        var start = orbit.OrbitAngle - half;
        var end = orbit.OrbitAngle + half;
        var steps = Math.Max(8, (int) (half * 24f));
        Vector2? prev = null;
        for (var i = 0; i <= steps; i++)
        {
            var t = start + (end - start) * (i / (float) steps);
            var p = center + new Vector2(MathF.Cos(t), -MathF.Sin(t)) * radius;
            if (prev is { } a)
                handle.DrawLine(a, p, CoverageColor.WithAlpha(0.85f));
            prev = p;
        }

        for (var i = 0; i < steps; i++)
        {
            var t0 = start + (end - start) * (i / (float) steps);
            var t1 = start + (end - start) * ((i + 1) / (float) steps);
            var p0 = center + new Vector2(MathF.Cos(t0), -MathF.Sin(t0)) * radius;
            var p1 = center + new Vector2(MathF.Cos(t1), -MathF.Sin(t1)) * radius;
            handle.DrawLine(center, p0, CoverageColor.WithAlpha(0.08f));
            handle.DrawLine(p0, p1, CoverageColor.WithAlpha(0.12f));
        }
    }

    private void DrawCarrierMarker(DrawingHandleScreen handle, Vector2 center, float radius, DHCarrierOrbitState orbit)
    {
        var p = center + new Vector2(MathF.Cos(orbit.OrbitAngle), -MathF.Sin(orbit.OrbitAngle)) * radius;
        handle.DrawCircle(p, Large ? 8f : 7f, CarrierColor);
        handle.DrawCircle(p, Large ? 8f : 7f, Color.Black, false);
        var mode = Loc.GetString(orbit.Mode switch
        {
            DHCarrierOrbitMode.HighOrbit => "dh-operation-map-orbit-high",
            DHCarrierOrbitMode.SectorStation => "dh-operation-map-orbit-station",
            DHCarrierOrbitMode.AtmosphereHover => "dh-operation-map-orbit-hover",
            DHCarrierOrbitMode.Transit => "dh-operation-map-orbit-transit",
            DHCarrierOrbitMode.ParkedExternal => "dh-operation-map-orbit-parked",
            _ => "dh-operation-map-orbit-high",
        });
        var over = string.IsNullOrEmpty(orbit.OverSector)
            ? Loc.GetString("dh-operation-map-over-none")
            : Loc.GetString("dh-operation-map-over-sector", ("sector", orbit.OverSector));
        handle.DrawString(_fontSmall, p + new Vector2(10, -8), mode, CarrierColor);
        handle.DrawString(_fontSmall, p + new Vector2(10, 4), over, NeutralColor);

        if (DHCarrierOpsZone.HoverRemaining(orbit) is { } remain)
        {
            var secs = Math.Max(0, (int) Math.Ceiling(remain.TotalSeconds));
            var mm = secs / 60;
            var ss = secs % 60;
            var hover = Loc.GetString("dh-operation-map-hover-remain",
                ("minutes", mm), ("seconds", ss.ToString("00")));
            handle.DrawString(_fontSmall, p + new Vector2(10, 16), hover, EmpireColor);
        }
    }

    private void DrawLegend(DrawingHandleScreen handle, bool large)
    {
        var x = 10f;
        var y = 10f;
        handle.DrawString(_font, new Vector2(x, y), Loc.GetString(large ? "dh-operation-map-legend-pilot" : "dh-operation-map-legend"), NeutralColor);
        y += 16f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-owner"), NeutralColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-masts"), NeutralColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-coverage"), CoverageColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-carrier"), CarrierColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-overfly"), CarrierColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-belts"), OpsBeltColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-active"), CarrierColor);
    }

    private static bool IsOverflying(DHPlanetSectorEntry sector, DHCarrierOrbitState orbit)
    {
        return orbit.OverSector is { } over &&
               string.Equals(sector.Id, over, StringComparison.Ordinal);
    }

    private static bool IsCovered(DHPlanetSectorEntry sector, DHCarrierOrbitState orbit)
    {
        if (orbit.Mode is DHCarrierOrbitMode.Transit or DHCarrierOrbitMode.ParkedExternal)
            return false;

        // HighOrbit / OutsideOps: OverSector null — без подсветки ячеек (дуга покрытия всё ещё на кольце).
        if (orbit.OverSector is not { } over)
            return false;

        if (sector.Id == over)
            return true;

        return sector.Neighbors.Contains(over);
    }

    private static Color FactionColor(DHAssaultFaction? faction)
    {
        return faction switch
        {
            DHAssaultFaction.Republic => RepublicColor,
            DHAssaultFaction.Empire => EmpireColor,
            _ => NeutralColor,
        };
    }

    private static string ShortName(string name, int max)
    {
        return name.Length <= max ? name : name[..Math.Max(1, max - 1)] + "…";
    }
}
