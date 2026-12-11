using System.Numerics;
using Content.Client._DarkestHour.Shuttles.Rift;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Assault;
using Content.Shared._DarkestHour.Carrier;
using Content.Shared._DarkestHour.Shuttles.Rift;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._DarkestHour.Carrier;

/// <summary>
/// Консоль маршевых двигателей: угловая скорость, парковка и транзит к телам по карте разрыва.
/// </summary>
public sealed partial class DHCarrierCruiseWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<float>? OnSetRate;
    public event Action<string?>? OnPark;
    public event Action<string>? OnTransit;

    private readonly Label _status = new();
    private readonly Label _longitude = new();
    private readonly Label _rate = new();
    private readonly Label _mode = new();
    private readonly Label _overflight = new();
    private readonly Label _path = new();
    private readonly Label _timing = new();
    private readonly Label _thrusters = new();
    private readonly Label _target = new();
    private readonly DHSystemMapControl _map = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MinSize = new Vector2(480, 360),
    };
    private readonly Button _park = new() { HorizontalExpand = true };
    private readonly Button _transit = new() { HorizontalExpand = true };
    private readonly Button _stop = new() { HorizontalExpand = true };
    private readonly Label _rateLabel = new() { HorizontalExpand = true, Align = Label.AlignMode.Center };
    private readonly List<Button> _rateButtons = new();

    private DHCarrierCruiseState? _state;
    private float _rateValue;
    private string? _selectedBody;

    public DHCarrierCruiseWindow()
    {
        DHFonts.RegisterTerminal(this);
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("dh-carrier-cruise-ui-title");
        MinSize = new Vector2(760, 560);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Margin = new Thickness(6),
        };

        var left = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            MinWidth = 220,
        };
        left.AddChild(new Label
        {
            Text = Loc.GetString("dh-carrier-cruise-ui-help"),
            FontColorOverride = Color.FromHex("#8FA6C8"),
        });
        left.AddChild(_status);
        left.AddChild(_longitude);
        left.AddChild(_mode);
        left.AddChild(_overflight);
        left.AddChild(_path);
        left.AddChild(_timing);
        left.AddChild(_thrusters);
        left.AddChild(_rate);

        var rateRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
        };
        foreach (var (text, delta) in new (string, float)[] { ("-2", -2f), ("-0.5", -0.5f) })
        {
            var button = RateButton(text, delta);
            _rateButtons.Add(button);
            rateRow.AddChild(button);
        }

        rateRow.AddChild(_rateLabel);
        foreach (var (text, delta) in new (string, float)[] { ("+0.5", 0.5f), ("+2", 2f) })
        {
            var button = RateButton(text, delta);
            _rateButtons.Add(button);
            rateRow.AddChild(button);
        }

        left.AddChild(rateRow);

        _stop.Text = Loc.GetString("dh-carrier-cruise-ui-rate-zero");
        _stop.OnPressed += _ => OnSetRate?.Invoke(0f);
        left.AddChild(_stop);

        left.AddChild(_target);
        _park.Text = Loc.GetString("dh-carrier-cruise-ui-park");
        _park.OnPressed += _ => OnPark?.Invoke(_selectedBody);
        left.AddChild(_park);
        _transit.Text = Loc.GetString("dh-carrier-cruise-ui-transit");
        _transit.OnPressed += _ =>
        {
            if (_selectedBody != null)
                OnTransit?.Invoke(_selectedBody);
        };
        left.AddChild(_transit);

        root.AddChild(left);

        var right = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            HorizontalExpand = true,
        };
        right.AddChild(new Label { Text = Loc.GetString("dh-carrier-cruise-ui-map") });
        right.AddChild(_map);
        var fit = new Button { Text = Loc.GetString("dh-rift-nav-fit"), HorizontalExpand = true };
        fit.OnPressed += _ => _map.Fit();
        right.AddChild(fit);
        root.AddChild(right);

        Contents.AddChild(root);

        _map.OnTargetSelected += OnMapClick;
    }

    private Button RateButton(string text, float delta)
    {
        var button = new Button { Text = text, MinWidth = 48f };
        button.OnPressed += _ => OnSetRate?.Invoke(Math.Clamp(_rateValue + delta,
            -DHCarrierOverflight.MaxCruiseRateDegPerSec,
            DHCarrierOverflight.MaxCruiseRateDegPerSec));
        return button;
    }

    private void OnMapClick(Vector2 world)
    {
        if (_state == null || _state.Bodies.Count == 0)
            return;

        DHCarrierCruiseBodyEntry? best = null;
        var bestDist = float.MaxValue;
        foreach (var body in _state.Bodies)
        {
            var dist = (body.Position - world).Length();
            var hit = MathF.Max(body.Radius * 0.15f, 2000f);
            if (dist < hit && dist < bestDist)
            {
                best = body;
                bestDist = dist;
            }
        }

        _selectedBody = best?.Id;
        UpdateTargetLabel();
    }

    private void UpdateTargetLabel()
    {
        if (_selectedBody == null)
        {
            _target.Text = Loc.GetString("dh-carrier-cruise-ui-no-target");
            return;
        }

        var name = _state?.Bodies.Find(b => b.Id == _selectedBody)?.Name ?? _selectedBody;
        _target.Text = Loc.GetString("dh-carrier-cruise-ui-target", ("body", name));
    }

    public void UpdateState(DHCarrierCruiseState state)
    {
        _state = state;
        _rateValue = state.AngularRateDegPerSec;

        _status.Text = state.Status;
        _longitude.Text = Loc.GetString("dh-carrier-cruise-ui-longitude",
            ("longitude", MathF.Round(state.LongitudeDegrees, 1)));
        _mode.Text = Loc.GetString("dh-carrier-cruise-ui-mode",
            ("mode", Loc.GetString($"dh-carrier-orbit-mode-{state.Mode.ToLowerInvariant()}")),
            ("body", state.BodyId),
            ("sector", state.OverSector ?? "—"));
        _overflight.Text = Loc.GetString("dh-carrier-cruise-ui-overflight",
            ("sector", state.OverflightSector ?? Loc.GetString("dh-operation-map-over-none")));
        _path.Text = Loc.GetString("dh-carrier-cruise-ui-path",
            ("path", state.OverflightPath ?? "—"));
        _timing.Text = Loc.GetString("dh-carrier-cruise-ui-timing",
            ("timing", state.OverflightTiming ?? "—"));
        _thrusters.Text = Loc.GetString("dh-carrier-engine-ui-thrusters",
            ("working", state.ThrustersWorking), ("total", state.ThrustersTotal));
        _rate.Text = Loc.GetString("dh-carrier-cruise-ui-rate",
            ("rate", MathF.Round(state.AngularRateDegPerSec, 2)));
        _rateLabel.Text = Loc.GetString("dh-carrier-cruise-ui-rate-value",
            ("rate", MathF.Round(state.AngularRateDegPerSec, 2)));

        if (_proto.TryIndex<DHStarSystemPrototype>(state.SystemId, out var system))
            _map.SetSystem(system);

        _map.Grids = state.Grids;
        _map.CarrierOrbit = state.Orbit;
        if (state.TransitPath.Count > 0)
            _map.Target = state.TransitPath[^1];

        UpdateTargetLabel();

        var locked = state.Silenced || !state.Powered || state.Busy;
        foreach (var button in _rateButtons)
            button.Disabled = locked;
        _stop.Disabled = locked;
        _park.Disabled = locked;
        _transit.Disabled = locked || _selectedBody == null;
    }
}
