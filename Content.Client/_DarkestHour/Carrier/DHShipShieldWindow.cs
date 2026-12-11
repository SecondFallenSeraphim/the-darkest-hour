using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Carrier;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.Carrier;

/// <summary>Консоль корабельного щита: поднять/опустить поле и состояние сегментов. Без XAML.</summary>
public sealed class DHShipShieldWindow : DefaultWindow
{
    private static readonly Color Ok = Color.FromHex("#7fd890");
    private static readonly Color Warn = Color.FromHex("#e8c04a");
    private static readonly Color Bad = Color.FromHex("#e8604a");

    private readonly Label _status = new();
    private readonly Button _raise = new() { Text = Loc.GetString("dh-ship-shield-ui-raise") };
    private readonly Button _lower = new() { Text = Loc.GetString("dh-ship-shield-ui-lower") };
    private readonly BoxContainer _list = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 2,
    };

    public Action<bool>? OnToggleRaised;
    public Action<DHShipShieldSegment, bool>? OnToggleSegment;

    public DHShipShieldWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-ship-shield-ui-title");
        MinSize = new System.Numerics.Vector2(480, 420);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        root.AddChild(_status);

        var controls = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        _raise.OnPressed += _ => OnToggleRaised?.Invoke(true);
        _lower.OnPressed += _ => OnToggleRaised?.Invoke(false);
        controls.AddChild(_raise);
        controls.AddChild(_lower);
        root.AddChild(controls);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_list);
        root.AddChild(scroll);
        Contents.AddChild(root);
    }

    public void UpdateState(DHShipShieldState state)
    {
        _status.Text = Loc.GetString(state.Raised
            ? state.Powered ? "dh-ship-shield-ui-status-raised" : "dh-ship-shield-ui-status-unpowered"
            : "dh-ship-shield-ui-status-lowered");
        _status.FontColorOverride = !state.Powered ? Bad : state.Raised ? Ok : Warn;
        _raise.Disabled = state.Raised || !state.Powered;
        _lower.Disabled = !state.Raised;

        _list.RemoveAllChildren();
        foreach (var row in state.Rows)
        {
            var line = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 6,
            };

            var name = Loc.GetString(DHShipShieldSegmentLoc.Id(row.Segment));
            line.AddChild(new Label { Text = name, MinWidth = 100, ClipText = true });

            var percent = row.MaxCharge > 0f ? row.Charge / row.MaxCharge : 0f;
            var charge = Loc.GetString("dh-ship-shield-ui-charge", ("pct", (int) MathF.Round(percent * 100f)));
            var chargeColor = percent > 0.6f ? Ok : percent > 0.2f ? Warn : Bad;
            line.AddChild(new Label
            {
                Text = charge,
                FontColorOverride = chargeColor,
                MinWidth = 70,
            });

            string detail;
            Color detailColor;
            if (row.EmitterBurned || !row.EmitterInstalled)
            {
                detail = Loc.GetString("dh-ship-shield-ui-burned");
                detailColor = Bad;
            }
            else if (!row.GeneratorOnline)
            {
                detail = Loc.GetString("dh-ship-shield-ui-offline");
                detailColor = Warn;
            }
            else if (!row.Enabled)
            {
                detail = Loc.GetString("dh-ship-shield-ui-disabled");
                detailColor = Warn;
            }
            else
            {
                detail = Loc.GetString("dh-ship-shield-ui-ok");
                detailColor = Ok;
            }

            line.AddChild(new Label
            {
                Text = detail,
                FontColorOverride = detailColor,
                HorizontalExpand = true,
                ClipText = true,
            });

            var toggle = new Button
            {
                Text = Loc.GetString(row.Enabled ? "dh-ship-shield-ui-disable" : "dh-ship-shield-ui-enable"),
                Disabled = !state.Powered,
            };
            var segment = row.Segment;
            var enable = !row.Enabled;
            toggle.OnPressed += _ => OnToggleSegment?.Invoke(segment, enable);
            line.AddChild(toggle);

            _list.AddChild(line);
        }
    }
}
