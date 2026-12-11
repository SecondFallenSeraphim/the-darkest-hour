using System.Globalization;
using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.HeavyGuns;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.HeavyGuns;

public sealed class DHSpaceTurretTccWindow : DefaultWindow
{
    public event Action<float, float>? OnSetAngles;

    private static readonly Color Warn = Color.FromHex("#E8B04A");

    private readonly Label _status = new() { HorizontalExpand = true };
    private readonly Label _current = new() { HorizontalExpand = true };
    private readonly Label _auto = new() { HorizontalExpand = true };
    private readonly LineEdit _traverse = new() { Text = "0", MinWidth = 100 };
    private readonly LineEdit _elevation = new() { Text = "45", MinWidth = 100 };

    public DHSpaceTurretTccWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-space-turret-tcc-title");
        MinSize = new Vector2(360, 280);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };

        root.AddChild(_status);
        root.AddChild(_current);
        root.AddChild(_auto);

        root.AddChild(new Label { Text = Loc.GetString("dh-space-turret-tcc-traverse"), FontColorOverride = Warn });
        var rowT = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        rowT.AddChild(Nudge(_traverse, -10));
        rowT.AddChild(Nudge(_traverse, -1));
        rowT.AddChild(_traverse);
        rowT.AddChild(Nudge(_traverse, 1));
        rowT.AddChild(Nudge(_traverse, 10));
        root.AddChild(rowT);

        root.AddChild(new Label { Text = Loc.GetString("dh-space-turret-tcc-elevation"), FontColorOverride = Warn });
        var rowE = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        rowE.AddChild(Nudge(_elevation, -5));
        rowE.AddChild(Nudge(_elevation, -1));
        rowE.AddChild(_elevation);
        rowE.AddChild(Nudge(_elevation, 1));
        rowE.AddChild(Nudge(_elevation, 5));
        root.AddChild(rowE);

        var apply = new Button { Text = Loc.GetString("dh-space-turret-tcc-apply"), HorizontalExpand = true };
        apply.OnPressed += _ =>
        {
            OnSetAngles?.Invoke(ParseOr(_traverse.Text, 0f), ParseOr(_elevation.Text, 45f));
        };
        root.AddChild(apply);

        Contents.AddChild(root);
    }

    private Button Nudge(LineEdit edit, float delta)
    {
        var button = new Button { Text = delta > 0 ? $"+{delta:0}" : delta.ToString("0"), MinWidth = 40 };
        button.OnPressed += _ =>
        {
            edit.Text = (ParseOr(edit.Text, 0f) + delta).ToString("0.###", CultureInfo.InvariantCulture);
        };
        return button;
    }

    private static float ParseOr(string text, float fallback) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    public void UpdateState(DHSpaceTurretTccState state)
    {
        _status.Text = state.Status;
        _current.Text = Loc.GetString("dh-space-turret-tcc-current",
            ("traverse", state.Traverse.ToString("0.0")),
            ("elevation", state.Elevation.ToString("0.0")));
        _auto.Text = state.AutoTraverse is { } at && state.AutoElevation is { } ae
            ? Loc.GetString("dh-space-turret-tcc-auto-target",
                ("traverse", at.ToString("0.0")), ("elevation", ae.ToString("0.0")))
            : Loc.GetString("dh-space-turret-tcc-no-auto");

        _traverse.Text = state.Traverse.ToString("0.###", CultureInfo.InvariantCulture);
        _elevation.Text = state.Elevation.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
