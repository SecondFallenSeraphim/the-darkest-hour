using System.Numerics;
using Content.Shared._DarkestHour.Medical.Trauma;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._DarkestHour.Medical.HealthAnalyzer;

/// <summary>
/// Кукла медсканера: зоны тела кликабельны, цвет по повреждению
/// (зелёный / жёлтый / красный / чёрный). Правая сторона тела — слева на экране.
/// </summary>
public sealed class DHHealthAnalyzerDoll : Control
{
    public event Action<string>? OnZoneSelected;

    private const float Scale = 2.4f;
    private static readonly Vector2 DollSize = new(32, 58);

    private static readonly (string Zone, Box2 Rect)[] Zones =
    {
        ("Head", new Box2(12, 1, 20, 10)),
        ("Torso", new Box2(10, 11, 22, 30)),
        ("ArmRight", new Box2(5, 11, 9, 26)),
        ("HandRight", new Box2(4, 27, 9, 32)),
        ("ArmLeft", new Box2(23, 11, 27, 26)),
        ("HandLeft", new Box2(23, 27, 28, 32)),
        ("LegRight", new Box2(10, 31, 15, 51)),
        ("FootRight", new Box2(8, 52, 15, 57)),
        ("LegLeft", new Box2(17, 31, 22, 51)),
        ("FootLeft", new Box2(17, 52, 24, 57)),
    };

    private static readonly Color Ok = Color.FromHex("#2f8f4a");
    private static readonly Color Moderate = Color.FromHex("#c9a035");
    private static readonly Color Severe = Color.FromHex("#b03838");
    private static readonly Color Missing = Color.FromHex("#141414");
    private static readonly Color Unknown = Color.FromHex("#3a3f44");
    private static readonly Color Border = Color.FromHex("#8a9098");
    private static readonly Color SelectedBorder = Color.FromHex("#e8d08a");
    private static readonly Color HoverTint = Color.FromHex("#ffffff40");

    public string Selection = "Torso";

    private readonly Dictionary<string, DHAnalyzerPartSeverity> _severities = new();
    private string? _hovered;

    public DHHealthAnalyzerDoll()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = DollSize * Scale;
        ToolTip = Loc.GetString("health-analyzer-window-body-model-tooltip");
    }

    public void SetSeverities(IReadOnlyList<DHAnalyzerPartStatus> parts)
    {
        _severities.Clear();
        foreach (var part in parts)
            _severities[part.Category] = part.Severity;
    }

    public void ClearSeverities()
    {
        _severities.Clear();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return DollSize * Scale;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = Scale * UIScale;
        var cursor = UserInterfaceManager.MousePositionScaled.Position * UIScale - GlobalPixelPosition;
        _hovered = null;

        foreach (var (zone, rect) in Zones)
        {
            var box = new UIBox2(rect.Left * scale, rect.Bottom * scale, rect.Right * scale, rect.Top * scale);
            var hovered = box.Contains(cursor);
            if (hovered)
                _hovered = zone;

            var fill = SeverityColor(zone);
            handle.DrawRect(box, fill);
            if (hovered)
                handle.DrawRect(box, HoverTint);

            handle.DrawRect(box, zone == Selection ? SelectedBorder : Border, filled: false);
        }
    }

    private Color SeverityColor(string zone)
    {
        if (!_severities.TryGetValue(zone, out var severity))
            return Unknown;

        return severity switch
        {
            DHAnalyzerPartSeverity.Ok => Ok,
            DHAnalyzerPartSeverity.Moderate => Moderate,
            DHAnalyzerPartSeverity.Severe => Severe,
            DHAnalyzerPartSeverity.Missing => Missing,
            _ => Unknown,
        };
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Handled || args.Function != EngineKeyFunctions.UIClick || _hovered == null)
            return;

        Selection = _hovered;
        OnZoneSelected?.Invoke(_hovered);
        UserInterfaceManager.ClickSound();
        args.Handle();
    }
}
