using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Carrier;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.Carrier;

/// <summary>
/// Консоль манёвровых двигателей: долгота на кольце планеты и уклонение.
/// </summary>
public sealed class DHCarrierManeuverWindow : DefaultWindow
{
    public event Action<float>? OnAdjust;
    public event Action? OnDodge;

    private readonly Label _status = new();
    private readonly Label _longitude = new();
    private readonly Label _mode = new();
    private readonly Label _overflight = new();
    private readonly Label _path = new();
    private readonly Label _timing = new();
    private readonly Label _thrusters = new();
    private readonly Label _evasion = new();
    private readonly Button _dodge = new() { HorizontalExpand = true };
    private readonly List<Button> _adjust = new();

    public DHCarrierManeuverWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-carrier-maneuver-ui-title");
        MinSize = new Vector2(480, 340);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        root.AddChild(new Label
        {
            Text = Loc.GetString("dh-carrier-maneuver-ui-help"),
            FontColorOverride = Color.FromHex("#8FA6C8"),
        });
        root.AddChild(_status);
        root.AddChild(_longitude);
        root.AddChild(_mode);
        root.AddChild(_overflight);
        root.AddChild(_path);
        root.AddChild(_timing);
        root.AddChild(_thrusters);
        root.AddChild(_evasion);

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
        };
        foreach (var (text, delta) in new (string, float)[]
                 {
                     ("-45", -45f), ("-15", -15f), ("-5", -5f), ("+5", 5f), ("+15", 15f), ("+45", 45f),
                 })
        {
            var button = AdjustButton(text, delta);
            _adjust.Add(button);
            row.AddChild(button);
        }

        root.AddChild(row);

        _dodge.Text = Loc.GetString("dh-carrier-maneuver-ui-dodge");
        _dodge.OnPressed += _ => OnDodge?.Invoke();
        root.AddChild(_dodge);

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
        _status.Text = state.Status;
        _longitude.Text = Loc.GetString("dh-carrier-maneuver-ui-longitude",
            ("longitude", MathF.Round(state.LongitudeDegrees, 1)));
        _mode.Text = Loc.GetString("dh-carrier-maneuver-ui-mode",
            ("mode", Loc.GetString($"dh-carrier-orbit-mode-{state.Mode.ToLowerInvariant()}")),
            ("sector", state.OverSector ?? "—"));
        _overflight.Text = Loc.GetString("dh-carrier-maneuver-ui-overflight",
            ("sector", state.OverflightSector ?? Loc.GetString("dh-operation-map-over-none")));
        _path.Text = Loc.GetString("dh-carrier-maneuver-ui-path",
            ("path", state.OverflightPath ?? "—"));
        _timing.Text = Loc.GetString("dh-carrier-maneuver-ui-timing",
            ("timing", state.OverflightTiming ?? "—"));
        _thrusters.Text = Loc.GetString("dh-carrier-engine-ui-thrusters",
            ("working", state.ThrustersWorking), ("total", state.ThrustersTotal));
        _evasion.Text = state.Evading
            ? Loc.GetString("dh-carrier-maneuver-ui-evasion", ("seconds", MathF.Round(state.EvasionSeconds, 1)))
            : Loc.GetString("dh-carrier-maneuver-ui-evasion-none");

        var locked = state.Silenced || !state.Powered || state.Busy;
        foreach (var button in _adjust)
            button.Disabled = locked;

        _dodge.Disabled = locked || state.Evading;
    }
}
