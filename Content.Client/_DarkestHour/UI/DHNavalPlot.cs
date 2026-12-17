using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._DarkestHour.UI;

/// <summary>
/// Naval Plot Console tokens + chrome helpers (rift nav / system map / cruise / maneuver).
/// Amber phosphor + steel cyan on Void Black — matches redesign docs, not purple neon.
/// </summary>
public static class DHNavalPlot
{
    public static readonly Color Bezel = Color.FromHex("#0A0C10");
    public static readonly Color PanelWell = Color.FromHex("#12161C");
    public static readonly Color VoidBlack = Color.FromHex("#05080D");
    public static readonly Color Amber = Color.FromHex("#E3A440");
    public static readonly Color Steel = Color.FromHex("#8FA6C8");
    public static readonly Color Caution = Color.FromHex("#F07860");
    public static readonly Color Ready = Color.FromHex("#7CF0A0");
    public static readonly Color Hairline = Color.FromHex("#8FA6C8").WithAlpha(0.45f);

    public static StyleBoxFlat PanelStyle(Color? border = null) => new()
    {
        BackgroundColor = PanelWell,
        BorderColor = border ?? Hairline,
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 8,
        ContentMarginRightOverride = 8,
        ContentMarginTopOverride = 6,
        ContentMarginBottomOverride = 6,
    };

    public static StyleBoxFlat PlotFrameStyle() => new()
    {
        BackgroundColor = VoidBlack,
        BorderColor = Hairline,
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 2,
        ContentMarginRightOverride = 2,
        ContentMarginTopOverride = 2,
        ContentMarginBottomOverride = 2,
    };

    public static Label SectionHeader(string text) => new()
    {
        Text = text,
        FontColorOverride = Steel,
        Modulate = Color.White,
    };

    public static Label AmberLabel(string text = "") => new()
    {
        Text = text,
        FontColorOverride = Amber,
    };

    public static PanelContainer StatusStrip(Label status)
    {
        return new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = PanelStyle(Amber.WithAlpha(0.55f)),
            Children = { status },
        };
    }

    public static PanelContainer SideRail(Control content, float minWidth = 240f)
    {
        return new PanelContainer
        {
            MinWidth = minWidth,
            VerticalExpand = true,
            PanelOverride = PanelStyle(),
            Children = { content },
        };
    }

    public static PanelContainer PlotTable(Control map)
    {
        return new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = PlotFrameStyle(),
            Children = { map },
        };
    }

    public static Color StatusColor(bool silenced, bool powered, bool busy, bool readyHint = true)
    {
        if (silenced || !powered)
            return Caution;
        if (busy)
            return Amber;
        return readyHint ? Ready : Steel;
    }

    public static string KindGlyph(DHCelestialKind kind) => kind switch
    {
        DHCelestialKind.Star => "★",
        DHCelestialKind.GasGiant => "◉",
        DHCelestialKind.Moon => "·",
        DHCelestialKind.Asteroid => "✧",
        _ => "○",
    };
}
