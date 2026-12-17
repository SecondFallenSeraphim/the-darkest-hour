using Content.Client._DarkestHour.UI;
using System.Numerics;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Shuttles.Rift;

/// <summary>
/// Naval Plot — rift navigation: systems rail, plot table, exit readout + Jump.
/// </summary>
public sealed partial class DHRiftNavWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<string>? OnViewSystem;
    public event Action<string, Vector2>? OnJump;

    private readonly BoxContainer _systems = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
    };
    private readonly Label _jumpClass = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly Label _carrierSnap = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly DHSystemMapControl _map = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MinSize = new Vector2(520, 420),
    };
    private readonly Label _status = DHNavalPlot.AmberLabel();
    private readonly Label _target = new() { FontColorOverride = DHNavalPlot.Steel, HorizontalExpand = true };
    private readonly Button _jump = new() { HorizontalExpand = true, MinWidth = 160f };
    private readonly Button _fit = new() { MinWidth = 64f };

    private DHRiftNavState? _state;

    public DHRiftNavWindow()
    {
        DHFonts.RegisterTerminal(this);
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("dh-rift-nav-title");
        MinSize = new Vector2(860, 620);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        root.AddChild(DHNavalPlot.StatusStrip(_status));

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalExpand = true,
        };

        var leftInner = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        leftInner.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-rift-nav-systems")));
        leftInner.AddChild(_systems);
        leftInner.AddChild(_jumpClass);
        leftInner.AddChild(_carrierSnap);
        body.AddChild(DHNavalPlot.SideRail(leftInner, 220f));
        body.AddChild(DHNavalPlot.PlotTable(_map));
        root.AddChild(body);

        var footer = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        footer.AddChild(_target);
        _fit.Text = Loc.GetString("dh-rift-nav-fit");
        _fit.OnPressed += _ => _map.Fit();
        footer.AddChild(_fit);
        footer.AddChild(_jump);
        root.AddChild(footer);

        Contents.AddChild(root);

        _map.OnTargetSelected += _ => UpdateTarget();
        _jump.OnPressed += _ =>
        {
            if (_state != null && _map.Target is { } target)
                OnJump?.Invoke(_state.ViewedSystem, target);
        };

        UpdateTarget();
    }

    public void UpdateState(DHRiftNavState state)
    {
        _state = state;

        _systems.RemoveAllChildren();
        foreach (var entry in state.Systems)
        {
            var text = entry.Current
                ? Loc.GetString("dh-rift-nav-system-current", ("name", entry.Name))
                : entry.Name;
            var button = new Button
            {
                Text = text,
                ToggleMode = true,
                Pressed = entry.Id == state.ViewedSystem,
                HorizontalExpand = true,
                ModulateSelfOverride = entry.Id == state.ViewedSystem ? DHNavalPlot.Amber : null,
            };
            var id = entry.Id;
            button.OnPressed += _ => OnViewSystem?.Invoke(id);
            _systems.AddChild(button);
        }

        _jumpClass.Text = Loc.GetString(state.Rift ? "dh-rift-nav-class-rift" : "dh-rift-nav-class-local");
        if (state.Orbit is { } orbit && orbit.ShowOrbitRing)
        {
            _carrierSnap.Text = Loc.GetString("dh-rift-nav-carrier-snap",
                ("name", orbit.CarrierName),
                ("longitude", orbit.LongitudeDegrees.ToString("0.0")),
                ("rate", orbit.AngularRateDegPerSec.ToString("0.##")));
        }
        else
        {
            _carrierSnap.Text = string.Empty;
        }

        _proto.TryIndex<DHStarSystemPrototype>(state.ViewedSystem, out var system);
        _map.SetSystem(system);
        _map.Grids = state.Grids;
        _map.CarrierOrbit = state.Orbit;
        _map.Shells = state.Shells;

        _status.Text = state.Status;
        _status.FontColorOverride = state.CanJump ? DHNavalPlot.Ready : DHNavalPlot.Caution;

        UpdateTarget();
    }

    private void UpdateTarget()
    {
        if (_map.Target is not { } target)
        {
            _target.Text = Loc.GetString("dh-rift-nav-no-target");
            _jump.Text = Loc.GetString("dh-rift-nav-jump");
            _jump.Disabled = true;
            return;
        }

        var nearest = string.Empty;
        var nearestDistance = float.MaxValue;
        if (_map.StarSystem != null)
        {
            foreach (var body in _map.StarSystem.Bodies)
            {
                var surface = Vector2.Distance(target, body.Position) - body.Radius;
                if (surface < nearestDistance)
                {
                    nearestDistance = surface;
                    nearest = Loc.GetString(body.Name);
                }
            }
        }

        _target.Text = nearest.Length > 0
            ? Loc.GetString("dh-rift-nav-target", ("x", (target.X / 1000f).ToString("0.0")), ("y", (target.Y / 1000f).ToString("0.0")),
                ("body", nearest), ("distance", DHCelestial.FormatDistance(nearestDistance)))
            : Loc.GetString("dh-rift-nav-target-empty", ("x", (target.X / 1000f).ToString("0.0")), ("y", (target.Y / 1000f).ToString("0.0")));

        _jump.Text = Loc.GetString(_state?.Rift == true ? "dh-rift-nav-jump-rift" : "dh-rift-nav-jump");
        _jump.Disabled = _state is not { CanJump: true };
    }
}
