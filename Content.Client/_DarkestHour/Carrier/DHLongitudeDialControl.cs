using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Assault;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._DarkestHour.Carrier;

/// <summary>
/// λ compass dial for the maneuver computer: ring, 45° ticks, ship wedge, cyan ops arc.
/// </summary>
public sealed class DHLongitudeDialControl : Control
{
    private readonly Font _font;
    private float _longitudeDegrees;
    private string? _overSector;

    public DHLongitudeDialControl()
    {
        MinSize = new Vector2(220, 220);
        HorizontalExpand = true;
        VerticalExpand = true;
        _font = DHFonts.Terminal(IoCManager.Resolve<IResourceCache>(), 11);
    }

    public void SetReadout(float longitudeDegrees, string? overSector)
    {
        _longitudeDegrees = longitudeDegrees;
        _overSector = overSector;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = (Vector2) PixelSize;
        handle.DrawRect(new UIBox2(Vector2.Zero, size), DHNavalPlot.VoidBlack);

        var center = size / 2f;
        var radius = MathF.Min(size.X, size.Y) * 0.38f;
        handle.DrawCircle(center, radius, DHNavalPlot.Steel.WithAlpha(0.35f), false);
        handle.DrawCircle(center, radius * 0.05f, DHNavalPlot.Amber);

        // 45° tick marks (screen Y flipped vs math angle).
        for (var deg = 0; deg < 360; deg += 45)
        {
            var rad = deg * (MathF.PI / 180f);
            var dir = new Vector2(MathF.Cos(rad), -MathF.Sin(rad));
            var outer = center + dir * radius;
            var inner = center + dir * (radius - (deg % 90 == 0 ? 12f : 7f));
            handle.DrawLine(inner, outer, DHNavalPlot.Steel.WithAlpha(0.75f));
        }

        // Ops overflight arc around λ=0 when over a 3×3 sector.
        if (!string.IsNullOrEmpty(_overSector))
        {
            var half = DHCarrierOpsZone.OpsArcHalfWidth;
            const int steps = 28;
            Vector2? prev = null;
            for (var i = 0; i <= steps; i++)
            {
                var t = -half + 2f * half * (i / (float) steps);
                var p = center + new Vector2(MathF.Cos(t), -MathF.Sin(t)) * (radius - 4f);
                if (prev is { } a)
                    handle.DrawLine(a, p, DHNavalPlot.Steel);
                prev = p;
            }
        }

        // Ship wedge at current λ.
        var shipRad = _longitudeDegrees * (MathF.PI / 180f);
        var tip = center + new Vector2(MathF.Cos(shipRad), -MathF.Sin(shipRad)) * (radius - 18f);
        var left = center + new Vector2(MathF.Cos(shipRad + 2.5f), -MathF.Sin(shipRad + 2.5f)) * (radius * 0.2f);
        var right = center + new Vector2(MathF.Cos(shipRad - 2.5f), -MathF.Sin(shipRad - 2.5f)) * (radius * 0.2f);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, new[] { tip, left, right }, DHNavalPlot.Amber);

        var label = Loc.GetString("dh-carrier-maneuver-ui-dial-lambda",
            ("longitude", MathF.Round(_longitudeDegrees, 1)));
        var dims = handle.GetDimensions(_font, label, 1f);
        handle.DrawString(_font, new Vector2((size.X - dims.X) * 0.5f, size.Y - dims.Y - 6f), label, DHNavalPlot.Amber);
    }
}
