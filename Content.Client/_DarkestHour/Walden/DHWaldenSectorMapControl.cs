using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Walden;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.Walden;

/// <summary>
/// Холст сектора Вальден: системы, межсистемные связи, рисование, подписи, туман войны и маркеры разведки.
/// </summary>
public sealed class DHWaldenSectorMapControl : Control
{
    private static readonly Color VoidBlack = Color.FromHex("#05080D");
    private static readonly Color GridColor = Color.FromHex("#8FA6C8").WithAlpha(0.12f);
    private static readonly Color LinkColor = Color.FromHex("#8FA6C8").WithAlpha(0.55f);
    private static readonly Color Amber = Color.FromHex("#E3A440");
    private static readonly Color Cyan = Color.FromHex("#8FA6C8");
    private static readonly Color ActiveRing = Color.FromHex("#7CF0A0");
    private static readonly Color Caution = Color.FromHex("#F07860");
    private static readonly Color Fog = Color.FromHex("#1A2230");
    private static readonly Color Friendly = Color.FromHex("#7CF0A0");
    private static readonly Color Hostile = Color.FromHex("#F07860");
    private static readonly Color Objective = Color.FromHex("#E3A440");
    private static readonly Color Contact = Color.FromHex("#6B8CFF");
    private static readonly Color Waypoint = Color.FromHex("#E8E2D4");

    public event Action<string>? OnSystemSelected;
    public event Action<Vector2i>? OnWriteAt;
    public event Action<Vector2, string?>? OnMarkAt;

    public DHWaldenMapTool Tool { get; set; } = DHWaldenMapTool.Pan;
    public Color DrawColor { get; set; } = Amber;
    public float DrawThickness { get; set; } = 2.5f;
    public bool CanDraw { get; set; } = true;
    public bool CanIntel { get; set; } = true;

    public List<DHWaldenSystemEntry> Systems { get; private set; } = new();
    public List<DHWaldenSystemLink> Links { get; private set; } = new();
    public List<DHWaldenMapLine> Lines { get; } = new();
    public Dictionary<Vector2i, string> Labels { get; } = new();
    public HashSet<string> RevealedSystems { get; private set; } = new();
    public List<DHWaldenIntelMarker> Markers { get; private set; } = new();
    public string? ActiveConflictId { get; set; }
    public string? SelectedSystemId { get; private set; }

    private readonly Font _font;
    private readonly Font _fontSmall;
    private readonly IGameTiming _timing;

    private Vector2 _pan;
    private float _zoom = 1f;
    private bool _dragging;
    private bool _drawing;
    private bool _panning;
    private Vector2? _draftStart;
    private Vector2? _draftEnd;
    private float _dragDistance;

    private const float MinZoom = 0.55f;
    private const float MaxZoom = 2.8f;
    private const int CanvasSize = 1000;
    private const float ClickTolerance = 5f;

    public DHWaldenSectorMapControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        var res = IoCManager.Resolve<IResourceCache>();
        _font = DHFonts.Terminal(res, 12, true);
        _fontSmall = DHFonts.Terminal(res, 10);
        _timing = IoCManager.Resolve<IGameTiming>();
    }

    public void SetLayout(List<DHWaldenSystemEntry> systems, List<DHWaldenSystemLink> links)
    {
        Systems = systems;
        Links = links;
    }

    public void SetCanvas(List<DHWaldenMapLine> lines, Dictionary<Vector2i, string> labels)
    {
        Lines.Clear();
        Lines.AddRange(lines);
        Labels.Clear();
        foreach (var (pos, text) in labels)
            Labels[pos] = text;
    }

    public void SetIntel(HashSet<string> revealed, List<DHWaldenIntelMarker> markers)
    {
        RevealedSystems = revealed;
        Markers = markers;
    }

    public bool IsRevealed(string systemId) =>
        RevealedSystems.Contains(systemId) || systemId == ActiveConflictId;

    public void ResetView()
    {
        _pan = Vector2.Zero;
        _zoom = 1f;
    }

    public void ClearLocalCanvas()
    {
        Lines.Clear();
        Labels.Clear();
        _draftStart = null;
        _draftEnd = null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var size = PixelSize;
        if (size.X < 2 || size.Y < 2)
            return;

        handle.DrawRect(PixelSizeBox, VoidBlack);

        DrawGrid(handle);
        DrawLinks(handle);
        DrawUserLines(handle);
        DrawSystems(handle);
        DrawMarkers(handle);
        DrawLabels(handle);
        DrawDraft(handle);
        DrawHud(handle);
    }

    private void DrawGrid(DrawingHandleScreen handle)
    {
        const int steps = 10;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float) steps;
            var a = ToPixel(new Vector2(t, 0f));
            var b = ToPixel(new Vector2(t, 1f));
            handle.DrawLine(a, b, GridColor);
            a = ToPixel(new Vector2(0f, t));
            b = ToPixel(new Vector2(1f, t));
            handle.DrawLine(a, b, GridColor);
        }

        // Sector frame
        var tl = ToPixel(new Vector2(0.04f, 0.04f));
        var br = ToPixel(new Vector2(0.96f, 0.96f));
        handle.DrawRect(new UIBox2(tl, br), Cyan.WithAlpha(0.08f), false);
    }

    private void DrawLinks(DrawingHandleScreen handle)
    {
        foreach (var link in Links)
        {
            var from = Systems.Find(s => s.Id == link.From);
            var to = Systems.Find(s => s.Id == link.To);
            if (from == null || to == null)
                continue;

            var fromKnown = IsRevealed(from.Id);
            var toKnown = IsRevealed(to.Id);
            var color = fromKnown && toKnown
                ? LinkColor
                : LinkColor.WithAlpha(0.22f);

            var a = ToPixel(from.Position);
            var b = ToPixel(to.Position);
            DrawThickLine(handle, a, b, color, 1.6f);

            if (!fromKnown || !toKnown)
                continue;

            var mid = (a + b) * 0.5f;
            var dir = b - a;
            if (dir.LengthSquared() < 1f)
                continue;
            dir = Vector2.Normalize(dir);
            var side = new Vector2(-dir.Y, dir.X);
            handle.DrawLine(mid - side * 5f, mid + side * 5f, Cyan.WithAlpha(0.7f));

            if (link.Label is { } label)
            {
                var text = Loc.GetString(label);
                var dims = handle.GetDimensions(_fontSmall, text, 1f);
                handle.DrawString(_fontSmall, mid + new Vector2(-dims.X * 0.5f, -14f), text, Cyan.WithAlpha(0.85f));
            }
        }
    }

    private void DrawUserLines(DrawingHandleScreen handle)
    {
        foreach (var line in Lines)
        {
            var a = ToPixel(line.Start);
            var b = ToPixel(line.End);
            DrawThickLine(handle, a, b, line.Color, line.Thickness);
        }
    }

    private void DrawDraft(DrawingHandleScreen handle)
    {
        if (_draftStart is not { } start || _draftEnd is not { } end)
            return;

        DrawThickLine(handle, ToPixel(start), ToPixel(end), DrawColor.WithAlpha(0.55f), DrawThickness);
    }

    private void DrawSystems(DrawingHandleScreen handle)
    {
        var pulse = 0.5f + 0.5f * MathF.Sin((float) _timing.CurTime.TotalSeconds * 2.2f);

        foreach (var system in Systems)
        {
            var p = ToPixel(system.Position);
            var active = system.Id == ActiveConflictId;
            var selected = system.Id == SelectedSystemId;
            var revealed = IsRevealed(system.Id);
            var radius = (selected ? 18f : 15f) * _zoom;

            if (!revealed)
            {
                handle.DrawCircle(p, radius + 10f, Fog.WithAlpha(0.55f));
                handle.DrawCircle(p, radius + 4f, Cyan.WithAlpha(0.08f));
                handle.DrawCircle(p, radius, Cyan.WithAlpha(0.35f), false);
                handle.DrawCircle(p, radius * 0.25f, Fog);

                var fogTitle = Loc.GetString("dh-walden-map-fogged-system");
                var fogDims = handle.GetDimensions(_font, fogTitle, 1f);
                handle.DrawString(_font, p + new Vector2(-fogDims.X * 0.5f, radius + 6f), fogTitle, Cyan.WithAlpha(0.55f));
                continue;
            }

            handle.DrawCircle(p, radius + 4f, system.Color.WithAlpha(0.18f));
            handle.DrawCircle(p, radius, system.Color.WithAlpha(0.9f), false);
            handle.DrawCircle(p, radius * 0.35f, system.Color);

            if (active)
            {
                handle.DrawCircle(p, radius + 7f + pulse * 3f, ActiveRing.WithAlpha(0.35f + pulse * 0.35f), false);
                handle.DrawCircle(p, radius + 10f, Caution.WithAlpha(0.25f), false);
            }

            var title = Loc.GetString(system.Name);
            var titleDims = handle.GetDimensions(_font, title, 1f);
            handle.DrawString(_font, p + new Vector2(-titleDims.X * 0.5f, radius + 6f), title, Amber);

            if (system.Body is { } body)
            {
                var bodyText = Loc.GetString(body);
                var bodyDims = handle.GetDimensions(_fontSmall, bodyText, 1f);
                handle.DrawString(_fontSmall, p + new Vector2(-bodyDims.X * 0.5f, radius + 20f), bodyText, Cyan);
            }
        }
    }

    private void DrawMarkers(DrawingHandleScreen handle)
    {
        foreach (var marker in Markers)
        {
            var p = ToPixel(marker.Position);
            var color = MarkerColor(marker.Kind);
            if (marker.Stale)
                color = color.WithAlpha(0.4f);

            var size = 7f * _zoom;
            switch (marker.Kind)
            {
                case DHWaldenIntelMarkerKind.Hostile:
                    DrawDiamond(handle, p, size, color, filled: !marker.Stale);
                    break;
                case DHWaldenIntelMarkerKind.Friendly:
                    handle.DrawCircle(p, size, color, !marker.Stale);
                    if (!marker.Stale)
                        handle.DrawCircle(p, size, Color.Black, false);
                    break;
                case DHWaldenIntelMarkerKind.Objective:
                    DrawTriangle(handle, p, size, color, filled: !marker.Stale);
                    break;
                case DHWaldenIntelMarkerKind.Contact:
                    handle.DrawCircle(p, size, color, false);
                    handle.DrawCircle(p, size * 0.45f, color.WithAlpha(marker.Stale ? 0.35f : 0.85f));
                    break;
                default:
                    handle.DrawRect(new UIBox2(p - new Vector2(size), p + new Vector2(size)), color, !marker.Stale);
                    break;
            }

            if (string.IsNullOrWhiteSpace(marker.Label))
                continue;

            var dims = handle.GetDimensions(_fontSmall, marker.Label, 1f);
            handle.DrawString(_fontSmall, p + new Vector2(-dims.X * 0.5f, size + 4f), marker.Label,
                color.WithAlpha(marker.Stale ? 0.45f : 0.9f));
        }
    }

    private static Color MarkerColor(DHWaldenIntelMarkerKind kind) => kind switch
    {
        DHWaldenIntelMarkerKind.Hostile => Hostile,
        DHWaldenIntelMarkerKind.Friendly => Friendly,
        DHWaldenIntelMarkerKind.Objective => Objective,
        DHWaldenIntelMarkerKind.Contact => Contact,
        _ => Waypoint,
    };

    private static void DrawDiamond(DrawingHandleScreen handle, Vector2 p, float size, Color color, bool filled)
    {
        var top = p + new Vector2(0f, -size);
        var right = p + new Vector2(size, 0f);
        var bottom = p + new Vector2(0f, size);
        var left = p + new Vector2(-size, 0f);
        if (filled)
        {
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, new[] { p, top, right, bottom, left, top }, color);
        }
        else
        {
            handle.DrawLine(top, right, color);
            handle.DrawLine(right, bottom, color);
            handle.DrawLine(bottom, left, color);
            handle.DrawLine(left, top, color);
        }
    }

    private static void DrawTriangle(DrawingHandleScreen handle, Vector2 p, float size, Color color, bool filled)
    {
        var a = p + new Vector2(0f, -size);
        var b = p + new Vector2(size * 0.9f, size * 0.7f);
        var c = p + new Vector2(-size * 0.9f, size * 0.7f);
        if (filled)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, new[] { a, b, c }, color);
        else
        {
            handle.DrawLine(a, b, color);
            handle.DrawLine(b, c, color);
            handle.DrawLine(c, a, color);
        }
    }

    private void DrawLabels(DrawingHandleScreen handle)
    {
        foreach (var (pos, text) in Labels)
        {
            var p = ToPixel(new Vector2(pos.X / (float) CanvasSize, pos.Y / (float) CanvasSize));
            var dims = handle.GetDimensions(_fontSmall, text, 1f);
            var box = new UIBox2(p + new Vector2(-4f, -2f), p + new Vector2(dims.X + 4f, dims.Y + 2f));
            handle.DrawRect(box, VoidBlack.WithAlpha(0.72f));
            handle.DrawRect(box, Amber.WithAlpha(0.35f), false);
            handle.DrawString(_fontSmall, p, text, Amber);
        }
    }

    private void DrawHud(DrawingHandleScreen handle)
    {
        var tool = Tool switch
        {
            DHWaldenMapTool.Draw => Loc.GetString("dh-walden-map-tool-draw"),
            DHWaldenMapTool.Write => Loc.GetString("dh-walden-map-tool-write"),
            DHWaldenMapTool.Mark => Loc.GetString("dh-walden-map-tool-mark"),
            _ => Loc.GetString("dh-walden-map-tool-pan"),
        };
        handle.DrawString(_fontSmall, new Vector2(10f, 8f), tool, Cyan.WithAlpha(0.9f));
    }

    private static void DrawThickLine(DrawingHandleScreen handle, Vector2 a, Vector2 b, Color color, float thickness)
    {
        handle.DrawLine(a, b, color);
        if (thickness <= 1.2f)
            return;

        var dir = b - a;
        if (dir.LengthSquared() < 0.01f)
            return;
        dir = Vector2.Normalize(dir);
        var side = new Vector2(-dir.Y, dir.X) * (thickness * 0.35f);
        handle.DrawLine(a + side, b + side, color.WithAlpha(color.A * 0.55f));
        handle.DrawLine(a - side, b - side, color.WithAlpha(color.A * 0.55f));
    }

    private Vector2 ToPixel(Vector2 normalized)
    {
        var mid = (Vector2) PixelSize * 0.5f;
        var local = (normalized - new Vector2(0.5f)) * CanvasSize;
        return mid + (local + _pan) * _zoom;
    }

    private Vector2 FromPixel(Vector2 pixel)
    {
        var mid = (Vector2) PixelSize * 0.5f;
        var local = (pixel - mid) / _zoom - _pan;
        return local / CanvasSize + new Vector2(0.5f);
    }

    private Vector2i ToCanvasKey(Vector2 normalized)
    {
        return new Vector2i(
            Math.Clamp((int) MathF.Round(normalized.X * CanvasSize), 0, CanvasSize),
            Math.Clamp((int) MathF.Round(normalized.Y * CanvasSize), 0, CanvasSize));
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Handled)
            return;

        if (args.Function == EngineKeyFunctions.UIRightClick ||
            (args.Function == EngineKeyFunctions.UIClick && Tool == DHWaldenMapTool.Pan))
        {
            _dragging = true;
            _panning = true;
            _drawing = false;
            _dragDistance = 0f;
            args.Handle();
            return;
        }

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _dragging = true;
        _panning = false;
        _dragDistance = 0f;
        _drawing = Tool == DHWaldenMapTool.Draw && CanDraw;

        if (_drawing)
        {
            _draftStart = FromPixel(args.RelativePixelPosition);
            _draftEnd = _draftStart;
        }

        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (!_dragging)
            return;

        if (args.Function is not (EngineKeyFunctions.UIClick or EngineKeyFunctions.UIRightClick))
            return;

        var end = args.RelativePixelPosition;
        var wasDrawing = _drawing;
        var draft = _draftStart;

        _dragging = false;
        _drawing = false;
        _panning = false;
        _draftStart = null;
        _draftEnd = null;

        if (wasDrawing && draft is { } start)
        {
            Lines.Add(new DHWaldenMapLine(start, FromPixel(end), DrawColor, DrawThickness));
            args.Handle();
            return;
        }

        if (_dragDistance > ClickTolerance)
        {
            args.Handle();
            return;
        }

        if (Tool == DHWaldenMapTool.Write && CanDraw && args.Function == EngineKeyFunctions.UIClick)
            OnWriteAt?.Invoke(ToCanvasKey(FromPixel(end)));
        else if (Tool == DHWaldenMapTool.Mark && CanIntel && args.Function == EngineKeyFunctions.UIClick)
        {
            var pos = FromPixel(end);
            OnMarkAt?.Invoke(pos, HitSystem(pos));
        }
        else if (args.Function == EngineKeyFunctions.UIClick)
            TrySelectSystem(FromPixel(end));

        args.Handle();
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (!_dragging)
            return;

        var delta = args.Relative * UIScale;
        _dragDistance += delta.Length();

        if (_drawing && _draftStart is not null)
        {
            _draftEnd = FromPixel(args.RelativePixelPosition);
            return;
        }

        if (_panning || Tool == DHWaldenMapTool.Pan)
            _pan += delta / _zoom;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        var cursor = args.RelativePixelPosition;
        var before = FromPixel(cursor);
        _zoom = Math.Clamp(_zoom * (args.Delta.Y > 0 ? 1.12f : 0.9f), MinZoom, MaxZoom);
        _pan += (before - FromPixel(cursor)) * CanvasSize;
        args.Handle();
    }

    private string? HitSystem(Vector2 normalized)
    {
        string? best = null;
        var bestDist = 0.045f;
        foreach (var system in Systems)
        {
            var d = Vector2.Distance(system.Position, normalized);
            if (d < bestDist)
            {
                bestDist = d;
                best = system.Id;
            }
        }

        return best;
    }

    private void TrySelectSystem(Vector2 normalized)
    {
        var best = HitSystem(normalized);
        if (best == null)
            return;

        SelectedSystemId = best;
        OnSystemSelected?.Invoke(best);
    }
}
