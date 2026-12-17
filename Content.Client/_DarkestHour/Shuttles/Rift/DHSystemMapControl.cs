using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.Shuttles.Rift;

/// <summary>
/// Карта звёздной системы (Naval Plot): тела, орбиты, радиация, корабли, shells, точка выхода.
/// Колесо — масштаб, перетаскивание — сдвиг, щелчок — точка выхода.
/// </summary>
public sealed class DHSystemMapControl : Control
{
    private static readonly Color Background = DHNavalPlot.VoidBlack;
    private static readonly Color OrbitColor = DHNavalPlot.Steel.WithAlpha(0.3f);
    private static readonly Color CarrierOrbitColor = DHNavalPlot.Amber.WithAlpha(0.85f);
    private static readonly Color OpsArcColor = DHNavalPlot.Steel.WithAlpha(0.9f);
    private static readonly Color RadiationColor = Color.FromHex("#E8D44D").WithAlpha(0.4f);
    private static readonly Color TargetColor = DHNavalPlot.Amber;
    private static readonly Color TextColor = DHNavalPlot.Steel;
    private static readonly Color FriendlyShellColor = DHNavalPlot.Ready;
    private static readonly Color HostileShellColor = DHNavalPlot.Caution;
    private static readonly Color SelfGridColor = DHNavalPlot.Amber;

    private const float MinBodyPixels = 3f;
    private const float ClickTolerance = 4f;

    public event Action<Vector2>? OnTargetSelected;

    public DHStarSystemPrototype? StarSystem { get; private set; }
    public List<DHRiftNavGrid> Grids = new();
    public Vector2? Target;

    /// <summary>Пунктирная орбита авианосца Осады (с консоли разрыва).</summary>
    public DHRiftNavOrbitOverlay? CarrierOrbit;

    /// <summary>Живые снаряды ОБ / ПКО / турелей (предсказанные следы в координатах системы).</summary>
    public List<DHSystemMapShell> Shells = new();

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();

    /// <summary>
    /// Квадрат с половиной стороны ZoneHalfSize вокруг начала координат: зона, в которой можно выбрать точку
    /// (зона посадки). 0 — без ограничений.
    /// </summary>
    public float ZoneHalfSize;

    private readonly Font _font;
    private readonly List<Vector2> _buffer = new();

    private Vector2 _center;
    private float _scale = 0.001f;
    private bool _needsFit = true;

    private bool _dragging;
    private float _dragDistance;

    public DHSystemMapControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        _font = new VectorFont(IoCManager.Resolve<IResourceCache>().GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), 11);
    }

    public void SetSystem(DHStarSystemPrototype? system)
    {
        if (StarSystem?.ID == system?.ID)
            return;

        StarSystem = system;
        Target = null;
        _needsFit = true;
    }

    public void Fit()
    {
        _needsFit = true;
    }

    /// <summary>Сдвинуть вид к точке в координатах системы (список целей марша / клик по телу).</summary>
    public void CenterOn(Vector2 world)
    {
        _center = world;
        _needsFit = false;
    }

    #region Координаты

    private Vector2 ToPixel(Vector2 world)
    {
        var mid = (Vector2) PixelSize / 2f;
        var d = (world - _center) * _scale;
        return mid + new Vector2(d.X, -d.Y);
    }

    private Vector2 FromPixel(Vector2 pixel)
    {
        var mid = (Vector2) PixelSize / 2f;
        var d = pixel - mid;
        return _center + new Vector2(d.X, -d.Y) / _scale;
    }

    private void DoFit()
    {
        var size = (Vector2) PixelSize;
        if (size.X < 1f || size.Y < 1f)
            return;

        _needsFit = false;

        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        var any = false;

        if (ZoneHalfSize > 0f)
        {
            min = new Vector2(-ZoneHalfSize);
            max = new Vector2(ZoneHalfSize);
            any = true;
        }

        if (StarSystem != null)
        {
            foreach (var body in StarSystem.Bodies)
            {
                min = Vector2.Min(min, body.Position - new Vector2(body.Radius));
                max = Vector2.Max(max, body.Position + new Vector2(body.Radius));
                any = true;
            }
        }

        foreach (var grid in Grids)
        {
            min = Vector2.Min(min, grid.Position);
            max = Vector2.Max(max, grid.Position);
            any = true;
        }

        if (CarrierOrbit is { } orbitFit)
        {
            var r = new Vector2(orbitFit.OrbitRadius);
            min = Vector2.Min(min, orbitFit.BodyPosition - r);
            max = Vector2.Max(max, orbitFit.BodyPosition + r);
            min = Vector2.Min(min, orbitFit.CarrierMarker);
            max = Vector2.Max(max, orbitFit.CarrierMarker);
            any = true;
        }

        if (!any)
        {
            _center = Vector2.Zero;
            _scale = 0.001f;
            return;
        }

        _center = (min + max) / 2f;
        var extent = Vector2.Max(max - min, new Vector2(2000f));
        _scale = MathF.Min(size.X / extent.X, size.Y / extent.Y) * 0.9f;
    }

    #endregion

    #region Ввод

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _dragging = true;
        _dragDistance = 0f;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick || !_dragging)
            return;

        _dragging = false;
        if (_dragDistance > ClickTolerance)
            return;

        var target = FromPixel(args.RelativePixelPosition);
        if (ZoneHalfSize > 0f)
            target = Vector2.Clamp(target, new Vector2(-ZoneHalfSize), new Vector2(ZoneHalfSize));

        Target = target;
        OnTargetSelected?.Invoke(target);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (!_dragging)
            return;

        var delta = args.Relative * UIScale;
        _dragDistance += delta.Length();
        if (_dragDistance <= ClickTolerance)
            return;

        _center -= new Vector2(delta.X, -delta.Y) / _scale;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        var cursor = args.RelativePixelPosition;
        var before = FromPixel(cursor);
        _scale = Math.Clamp(_scale * MathF.Pow(1.25f, args.Delta.Y), 1e-6f, 2f);
        _center += before - FromPixel(cursor);
        args.Handle();
    }

    #endregion

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_needsFit)
            DoFit();

        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), Background);

        if (StarSystem != null)
            DrawSystem(handle, StarSystem, size);

        if (ZoneHalfSize > 0f)
            DrawZone(handle);

        DrawCarrierOrbit(handle, size);
        DrawShells(handle);
        DrawGrids(handle);
        DrawTarget(handle);
        DrawScale(handle, size);
        DrawLegend(handle, size);
    }

    private void DrawShells(DrawingHandleScreen handle)
    {
        if (Shells.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var shell in Shells)
        {
            var duration = shell.ImpactAt - shell.FiredAt;
            if (duration <= TimeSpan.Zero || now >= shell.ImpactAt)
                continue;

            var t = (float) ((now - shell.FiredAt) / duration);
            t = Math.Clamp(t, 0f, 1f);
            var position = Vector2.Lerp(shell.Origin, shell.Target, t);
            var color = shell.Friendly ? FriendlyShellColor : HostileShellColor;

            // Полная траектория (пунктир) + хвост уже пройденного участка сплошной линией.
            var full = new List<Vector2> { ToPixel(shell.Origin), ToPixel(shell.Target) };
            DHCelestialDraw.DashedPolyline(handle, full, color.WithAlpha(0.45f), dashPixels: 6f, gapPixels: 5f);
            handle.DrawLine(ToPixel(shell.Origin), ToPixel(position), color.WithAlpha(0.85f));

            var p = ToPixel(position);
            handle.DrawCircle(p, 4.5f, color);
            handle.DrawCircle(p, 4.5f, Color.White.WithAlpha(0.7f), false);
        }
    }

    private void DrawCarrierOrbit(DrawingHandleScreen handle, Vector2 size)
    {
        if (CarrierOrbit is not { } orbit)
            return;

        var center = ToPixel(orbit.BodyPosition);
        var radiusPx = orbit.OrbitRadius * _scale;

        if (orbit.ShowOrbitRing)
        {
            DHCelestialDraw.DashedCircle(handle, center, radiusPx, size, CarrierOrbitColor, _buffer);

            // Ops arc (±90° around λ=0): solid cyan segment on the same ring.
            DrawOrbitArc(handle, center, radiusPx,
                -DHCarrierOpsZone.OpsArcHalfWidth,
                DHCarrierOpsZone.OpsArcHalfWidth,
                OpsArcColor);
        }

        if (orbit.TransitPath is { Count: > 1 } path)
        {
            var pixels = new List<Vector2>(path.Count);
            foreach (var p in path)
                pixels.Add(ToPixel(p));
            DHCelestialDraw.DashedPolyline(handle, pixels, CarrierOrbitColor.WithAlpha(0.7f));
        }

        var marker = ToPixel(orbit.CarrierMarker);
        var verts = new[]
        {
            marker + new Vector2(0f, -9f),
            marker + new Vector2(7f, 0f),
            marker + new Vector2(0f, 9f),
            marker + new Vector2(-7f, 0f),
        };
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, verts, CarrierOrbitColor);
        handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip,
            new[] { verts[0], verts[1], verts[2], verts[3], verts[0] }, Color.White);

        if (!orbit.ShowOrbitRing)
            return;

        if (!string.IsNullOrEmpty(orbit.CarrierName))
        {
            var label = Loc.GetString("dh-rift-nav-carrier-orbit", ("name", orbit.CarrierName),
                ("longitude", orbit.LongitudeDegrees.ToString("0")));
            handle.DrawString(_font, marker + new Vector2(10f, -10f), label, CarrierOrbitColor);
        }

        var over = string.IsNullOrEmpty(orbit.OverSector)
            ? Loc.GetString("dh-operation-map-over-none")
            : Loc.GetString("dh-operation-map-over-sector", ("sector", orbit.OverSector));
        handle.DrawString(_font, marker + new Vector2(10f, 4f), over, OpsArcColor);

        if (!string.IsNullOrEmpty(orbit.OverflightPath))
        {
            handle.DrawString(_font, marker + new Vector2(10f, 18f),
                Loc.GetString("dh-rift-nav-carrier-path", ("path", ShortPath(orbit.OverflightPath))),
                TextColor.WithAlpha(0.85f));
        }

        if (MathF.Abs(orbit.AngularRateDegPerSec) > 1e-3f)
        {
            handle.DrawString(_font, marker + new Vector2(10f, 32f),
                Loc.GetString("dh-rift-nav-carrier-rate",
                    ("rate", orbit.AngularRateDegPerSec.ToString("0.##"))),
                TextColor.WithAlpha(0.85f));
        }
    }

    private void DrawOrbitArc(DrawingHandleScreen handle, Vector2 center, float radiusPx, float startRad,
        float endRad, Color color)
    {
        var steps = Math.Max(12, (int) (MathF.Abs(endRad - startRad) * 24f));
        Vector2? prev = null;
        for (var i = 0; i <= steps; i++)
        {
            var t = startRad + (endRad - startRad) * (i / (float) steps);
            var p = center + new Vector2(MathF.Cos(t), -MathF.Sin(t)) * radiusPx;
            if (prev is { } a)
                handle.DrawLine(a, p, color);
            prev = p;
        }
    }

    private static string ShortPath(string path)
    {
        // Path strings are long; keep UI readable on the map marker.
        return path.Length <= 64 ? path : path[..61] + "…";
    }

    private void DrawSystem(DrawingHandleScreen handle, DHStarSystemPrototype system, Vector2 size)
    {
        foreach (var body in system.Bodies)
        {
            if (body.OrbitParent == null)
                continue;

            var parent = system.Bodies.Find(b => b.Id == body.OrbitParent);
            if (parent == null)
                continue;

            var radius = Vector2.Distance(parent.Position, body.Position) * _scale;
            DHCelestialDraw.Circle(handle, ToPixel(parent.Position), radius, size, OrbitColor, null, _buffer);
        }

        foreach (var body in system.Bodies)
        {
            var center = ToPixel(body.Position);

            if (body.Radiation > 0f && body.RadiationFalloff > 0f)
            {
                DHCelestialDraw.Circle(handle, center, (body.Radius + body.RadiationFalloff) * _scale, size,
                    RadiationColor, RadiationColor.WithAlpha(0.05f), _buffer);
            }

            // Радиационный пояс гиганта: кольцо по краям пояса (пик — между ними).
            if (body.BeltRadiation > 0f)
            {
                var beltColor = RadiationColor.WithAlpha(0.6f);
                DHCelestialDraw.Circle(handle, center, (body.Radius + body.BeltAltitude + body.BeltWidth) * _scale, size,
                    beltColor, null, _buffer);
                DHCelestialDraw.Circle(handle, center,
                    (body.Radius + MathF.Max(0f, body.BeltAltitude - body.BeltWidth)) * _scale, size, beltColor, null,
                    _buffer);
            }

            var radius = body.Radius * _scale;
            if (radius < MinBodyPixels || body.Kind == DHCelestialKind.Asteroid)
            {
                var r = body.Kind == DHCelestialKind.Asteroid ? MathF.Max(MinBodyPixels, 4f) : MinBodyPixels;
                handle.DrawCircle(center, r, body.Color);
            }
            else
            {
                var fill = body.Color.WithAlpha(body.Kind == DHCelestialKind.Star ? 0.6f : 0.35f);
                DHCelestialDraw.Circle(handle, center, radius, size, body.Color, fill, _buffer);

                if (body.EnterableDepth > 0f)
                {
                    DHCelestialDraw.Circle(handle, center, DHCelestial.SolidRadius(body) * _scale, size,
                        body.Color.WithAlpha(0.5f), null, _buffer);
                }
            }

            // Kind glyph tick next to the disk.
            var glyph = DHNavalPlot.KindGlyph(body.Kind);
            handle.DrawString(_font, center + new Vector2(MathF.Max(radius, MinBodyPixels) + 3f, -6f), glyph,
                TextColor.WithAlpha(0.85f));
        }

        foreach (var body in system.Bodies)
        {
            var center = ToPixel(body.Position);
            var radius = MathF.Max(body.Radius * _scale, MinBodyPixels);
            var text = Loc.GetString(body.Name);
            var dims = handle.GetDimensions(_font, text, 1f);
            var position = center + new Vector2(-dims.X / 2f, radius + 2f);

            if (position.X > size.X || position.Y > size.Y || position.X + dims.X < 0f || position.Y + dims.Y < 0f)
                continue;

            handle.DrawString(_font, position, text, body.Color);
        }
    }

    private void DrawZone(DrawingHandleScreen handle)
    {
        var a = ToPixel(new Vector2(-ZoneHalfSize, ZoneHalfSize));
        var b = ToPixel(new Vector2(ZoneHalfSize, -ZoneHalfSize));
        var box = new UIBox2(Vector2.Min(a, b), Vector2.Max(a, b));
        handle.DrawRect(box, OrbitColor.WithAlpha(0.06f));
        handle.DrawRect(box, OrbitColor, false);

        // Сетка по 500 м.
        const float step = 500f;
        for (var x = -ZoneHalfSize + step; x < ZoneHalfSize; x += step)
        {
            handle.DrawLine(ToPixel(new Vector2(x, -ZoneHalfSize)), ToPixel(new Vector2(x, ZoneHalfSize)), OrbitColor.WithAlpha(0.12f));
            handle.DrawLine(ToPixel(new Vector2(-ZoneHalfSize, x)), ToPixel(new Vector2(ZoneHalfSize, x)), OrbitColor.WithAlpha(0.12f));
        }
    }

    private void DrawGrids(DrawingHandleScreen handle)
    {
        foreach (var grid in Grids)
        {
            var p = ToPixel(grid.Position);
            if (grid.Self)
            {
                var verts = new[]
                {
                    p + new Vector2(0f, -7f),
                    p + new Vector2(5f, 0f),
                    p + new Vector2(0f, 7f),
                    p + new Vector2(-5f, 0f),
                };
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, verts, SelfGridColor);
                handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip,
                    new[] { verts[0], verts[1], verts[2], verts[3], verts[0] }, Color.White.WithAlpha(0.7f));
            }
            else
            {
                // Cyan outline diamond for contacts.
                var outline = new[]
                {
                    p + new Vector2(0f, -6f),
                    p + new Vector2(5f, 0f),
                    p + new Vector2(0f, 6f),
                    p + new Vector2(-5f, 0f),
                    p + new Vector2(0f, -6f),
                };
                handle.DrawPrimitives(DrawPrimitiveTopology.LineStrip, outline, grid.Color);
            }

            if (!string.IsNullOrEmpty(grid.Name))
                handle.DrawString(_font, p + new Vector2(8f, -8f), grid.Name, grid.Self ? SelfGridColor : grid.Color);
        }
    }

    private void DrawTarget(DrawingHandleScreen handle)
    {
        if (Target == null)
            return;

        var p = ToPixel(Target.Value);

        foreach (var grid in Grids)
        {
            if (grid.Self)
                handle.DrawLine(ToPixel(grid.Position), p, TargetColor.WithAlpha(0.4f));
        }

        handle.DrawCircle(p, 7f, TargetColor, false);
        handle.DrawLine(p - new Vector2(11f, 0f), p - new Vector2(4f, 0f), TargetColor);
        handle.DrawLine(p + new Vector2(4f, 0f), p + new Vector2(11f, 0f), TargetColor);
        handle.DrawLine(p - new Vector2(0f, 11f), p - new Vector2(0f, 4f), TargetColor);
        handle.DrawLine(p + new Vector2(0f, 4f), p + new Vector2(0f, 11f), TargetColor);
    }

    private void DrawScale(DrawingHandleScreen handle, Vector2 size)
    {
        const float bar = 100f;
        var meters = bar / _scale;
        var from = new Vector2(10f, size.Y - 12f);
        handle.DrawLine(from, from + new Vector2(bar, 0f), TextColor);
        handle.DrawLine(from, from - new Vector2(0f, 4f), TextColor);
        handle.DrawLine(from + new Vector2(bar, 0f), from + new Vector2(bar, -4f), TextColor);
        handle.DrawString(_font, from + new Vector2(0f, -18f), DHCelestial.FormatDistance(meters), TextColor);
    }

    private void DrawLegend(DrawingHandleScreen handle, Vector2 size)
    {
        var line = Loc.GetString("dh-system-map-legend");
        var dims = handle.GetDimensions(_font, line, 1f);
        var pos = new Vector2(size.X - dims.X - 10f, size.Y - dims.Y - 10f);
        if (pos.X < 120f)
            return;
        handle.DrawString(_font, pos, line, TextColor.WithAlpha(0.7f));
    }
}
