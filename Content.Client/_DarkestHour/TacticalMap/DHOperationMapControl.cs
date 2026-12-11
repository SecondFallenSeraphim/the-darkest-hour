using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Assault;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.TacticalMap;

/// <summary>
/// «Карта операции»: граф секторов, владение, мачты online/offline, дуга покрытия авианосца на орбитальном кольце.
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

    private readonly Font _font;
    private readonly Font _fontSmall;
    private DHOperationMapState? _state;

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

        var center = new Vector2(PixelSize.X, PixelSize.Y) * 0.5f;
        var ringRadius = MathF.Min(PixelSize.X, PixelSize.Y) * 0.40f;
        var graphScale = ringRadius * 0.55f;

        // Орбитальное кольцо + дуга покрытия (непрерывный OrbitAngle).
        handle.DrawCircle(center, ringRadius, RingColor, false);
        DrawCoverageArc(handle, center, ringRadius, _state.Orbit);
        DrawCarrierMarker(handle, center, ringRadius, _state.Orbit);

        // Рёбра графа (тоннели).
        var positions = new Dictionary<string, Vector2>(_state.Sectors.Count);
        foreach (var sector in _state.Sectors)
            positions[sector.Id] = SectorPixel(center, graphScale, sector);

        foreach (var sector in _state.Sectors)
        {
            if (!positions.TryGetValue(sector.Id, out var from))
                continue;

            foreach (var neighbor in sector.Neighbors)
            {
                if (!positions.TryGetValue(neighbor, out var to))
                    continue;

                // Рисуем ребро один раз (id порядка).
                if (string.CompareOrdinal(sector.Id, neighbor) > 0)
                    continue;

                handle.DrawLine(from, to, EdgeColor);
            }
        }

        // Узлы секторов (карточки).
        foreach (var sector in _state.Sectors)
        {
            if (!positions.TryGetValue(sector.Id, out var p))
                continue;

            DrawSectorCard(handle, p, sector, IsCovered(sector, _state.Orbit));
        }

        DrawLegend(handle);
        handle.DrawString(_fontSmall, new Vector2(10, PixelSize.Y - 18), _state.StatusText, NeutralColor);
    }

    private void DrawSectorCard(DrawingHandleScreen handle, Vector2 center, DHPlanetSectorEntry sector, bool covered)
    {
        var ownerColor = FactionColor(sector.Owner);
        var mastLines = Math.Clamp(sector.Masts.Count, 1, 6);
        var width = 150f;
        var height = 28f + mastLines * 12f + (sector.Masts.Count > 6 ? 12f : 0f);
        var topLeft = center - new Vector2(width, height) * 0.5f;
        var box = new UIBox2(topLeft, topLeft + new Vector2(width, height));

        if (covered)
        {
            var glow = new UIBox2(box.Left - 4f, box.Top - 4f, box.Right + 4f, box.Bottom + 4f);
            handle.DrawRect(glow, CoveredFill);
        }

        handle.DrawRect(box, Color.Black.WithAlpha(0.78f));
        handle.DrawRect(box, ownerColor, false);
        handle.DrawString(_font, topLeft + new Vector2(6f, 4f), sector.Name, ownerColor);

        if (sector.Masts.Count == 0)
        {
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f),
                Loc.GetString("dh-operation-map-no-masts"), NeutralColor.WithAlpha(0.7f));
            return;
        }

        var max = Math.Min(sector.Masts.Count, 6);
        for (var i = 0; i < max; i++)
        {
            var mast = sector.Masts[i];
            var color = mast.Online ? OnlineColor : OfflineColor;
            var mark = mast.Online ? "+" : "-";
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f + i * 12f),
                $"{mark} {ShortName(mast.Name)}", color);
        }

        if (sector.Masts.Count > max)
        {
            handle.DrawString(_fontSmall, topLeft + new Vector2(6f, 22f + max * 12f),
                Loc.GetString("dh-operation-map-masts-more", ("count", sector.Masts.Count - max)), NeutralColor);
        }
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

        // Заливка сектора дуги — веером к центру (лёгкая).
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
        handle.DrawCircle(p, 7f, CarrierColor);
        handle.DrawCircle(p, 7f, Color.Black, false);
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

    private void DrawLegend(DrawingHandleScreen handle)
    {
        var x = 10f;
        var y = 10f;
        handle.DrawString(_font, new Vector2(x, y), Loc.GetString("dh-operation-map-legend"), NeutralColor);
        y += 16f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-owner"), NeutralColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-masts"), NeutralColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-coverage"), CoverageColor);
        y += 12f;
        handle.DrawString(_fontSmall, new Vector2(x, y), Loc.GetString("dh-operation-map-legend-carrier"), CarrierColor);
    }

    private static Vector2 SectorPixel(Vector2 center, float scale, DHPlanetSectorEntry sector)
    {
        // LayoutY вверх экрана.
        return center + new Vector2(sector.LayoutX, -sector.LayoutY) * scale;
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

        // Соседний слот — слабое покрытие (подсветка мягче за счёт той же дуги; узел тоже помечаем).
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

    private static string ShortName(string name)
    {
        return name.Length <= 18 ? name : name[..16] + "…";
    }
}
