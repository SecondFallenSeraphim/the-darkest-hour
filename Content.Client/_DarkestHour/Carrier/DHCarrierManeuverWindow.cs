using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Carrier;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.Carrier;

/// <summary>
/// Naval Plot — maneuver engines: status, overflight column, λ dial, adjust / evasion.
/// </summary>
public sealed class DHCarrierManeuverWindow : DefaultWindow
{
    public event Action<float>? OnAdjust;
    public event Action? OnDodge;

    private readonly Label _status = DHNavalPlot.AmberLabel();
    private readonly Label _overSector = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly Label _overPath = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly Label _overTiming = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly Label _evasion = new() { FontColorOverride = DHNavalPlot.Steel, Align = Label.AlignMode.Center };
    private readonly DHLongitudeDialControl _dial = new();
    private readonly Button _dodge = new() { HorizontalExpand = true, MinHeight = 36f };
    private readonly List<Button> _adjust = new();

    public DHCarrierManeuverWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-carrier-maneuver-ui-title");
        MinSize = new Vector2(520, 480);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        root.AddChild(DHNavalPlot.StatusStrip(_status));

        var mid = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalExpand = true,
        };

        var overInner = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };
        overInner.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-maneuver-ui-overflight-header")));
        overInner.AddChild(_overSector);
        overInner.AddChild(_overPath);
        overInner.AddChild(_overTiming);
        mid.AddChild(DHNavalPlot.SideRail(overInner, 160f));

        var dialWrap = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        dialWrap.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-maneuver-ui-dial-header")));
        dialWrap.AddChild(DHNavalPlot.PlotTable(_dial));
        mid.AddChild(dialWrap);
        root.AddChild(mid);

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
        };
        foreach (var (text, delta) in new (string, float)[]
                 {
                     ("−45", -45f), ("−15", -15f), ("−5", -5f),
                 })
        {
            var button = AdjustButton(text, delta);
            _adjust.Add(button);
            row.AddChild(button);
        }

        _dodge.Text = Loc.GetString("dh-carrier-maneuver-ui-dodge");
        _dodge.OnPressed += _ => OnDodge?.Invoke();
        row.AddChild(_dodge);

        foreach (var (text, delta) in new (string, float)[]
                 {
                     ("+5", 5f), ("+15", 15f), ("+45", 45f),
                 })
        {
            var button = AdjustButton(text, delta);
            _adjust.Add(button);
            row.AddChild(button);
        }

        root.AddChild(row);
        root.AddChild(_evasion);
        Contents.AddChild(root);
    }

    private Button AdjustButton(string text, float delta)
    {
        var button = new Button { Text = text, MinWidth = 48f, HorizontalExpand = true };
        button.OnPressed += _ => OnAdjust?.Invoke(delta);
        return button;
    }

    public void UpdateState(DHCarrierManeuverState state)
    {
        _status.Text = Loc.GetString("dh-carrier-maneuver-ui-status-strip",
            ("status", state.Status),
            ("working", state.ThrustersWorking),
            ("total", state.ThrustersTotal),
            ("longitude", MathF.Round(state.LongitudeDegrees, 1)),
            ("mode", Loc.GetString($"dh-carrier-orbit-mode-{state.Mode.ToLowerInvariant()}")));
        _status.FontColorOverride = DHNavalPlot.StatusColor(state.Silenced, state.Powered, state.Busy);

        _overSector.Text = Loc.GetString("dh-carrier-maneuver-ui-overflight",
            ("sector", state.OverflightSector ?? Loc.GetString("dh-operation-map-over-none")));
        _overPath.Text = Loc.GetString("dh-carrier-maneuver-ui-path",
            ("path", state.OverflightPath ?? "—"));
        _overTiming.Text = Loc.GetString("dh-carrier-maneuver-ui-timing",
            ("timing", state.OverflightTiming ?? "—"));

        _dial.SetReadout(state.LongitudeDegrees, state.OverSector);
        _evasion.Text = state.Evading
            ? Loc.GetString("dh-carrier-maneuver-ui-evasion", ("seconds", MathF.Round(state.EvasionSeconds, 1)))
            : Loc.GetString("dh-carrier-maneuver-ui-evasion-none");
        _evasion.FontColorOverride = state.Evading ? DHNavalPlot.Caution : DHNavalPlot.Steel;

        var locked = state.Silenced || !state.Powered || state.Busy;
        foreach (var button in _adjust)
            button.Disabled = locked;

        _dodge.Disabled = locked || state.Evading;
    }
}
