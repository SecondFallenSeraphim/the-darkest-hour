using System.Numerics;
using System.Text;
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
/// Список целей — тела системы (+ контакты на карте; транзит к чужим гридам — отдельный API).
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
    private readonly BoxContainer _destinations = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 2,
    };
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
    private readonly List<(Button Button, string? BodyId)> _destinationButtons = new();

    private DHCarrierCruiseState? _state;
    private float _rateValue;
    private string? _selectedBody;
    private string? _destFingerprint;
    private bool _selectionInitialized;

    public DHCarrierCruiseWindow()
    {
        DHFonts.RegisterTerminal(this);
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("dh-carrier-cruise-ui-title");
        MinSize = new Vector2(820, 600);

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
            MinWidth = 260,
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

        left.AddChild(new Label { Text = Loc.GetString("dh-carrier-cruise-ui-destinations") });
        left.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            MinHeight = 160,
            Children = { _destinations },
        });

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

        SelectBody(best?.Id, panMap: false);
    }

    private void SelectBody(string? bodyId, bool panMap)
    {
        _selectedBody = bodyId;
        if (_state != null && bodyId != null)
        {
            var body = _state.Bodies.Find(b => b.Id == bodyId);
            if (body != null)
            {
                _map.Target = body.Position;
                if (panMap)
                    _map.CenterOn(body.Position);
            }
        }
        else if (_state is not { TransitPath.Count: > 0 })
        {
            _map.Target = null;
        }

        UpdateTargetLabel();
        RefreshDestinationPressed();
        UpdateActionLocks();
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

    private void RebuildDestinations(DHCarrierCruiseState state)
    {
        var fingerprint = DestinationFingerprint(state);
        if (fingerprint == _destFingerprint)
        {
            RefreshDestinationPressed();
            return;
        }

        _destFingerprint = fingerprint;
        _destinations.RemoveAllChildren();
        _destinationButtons.Clear();

        AddDestinationButton(
            Loc.GetString("dh-carrier-cruise-ui-dest-park-here"),
            bodyId: null,
            current: false);

        _destinations.AddChild(new Label
        {
            Text = Loc.GetString("dh-carrier-cruise-ui-dest-bodies"),
            FontColorOverride = Color.FromHex("#8FA6C8"),
        });

        DHStarSystemPrototype? system = null;
        _proto.TryIndex(state.SystemId, out system);

        Vector2? selfPos = null;
        foreach (var grid in state.Grids)
        {
            if (!grid.Self)
                continue;
            selfPos = grid.Position;
            break;
        }

        foreach (var body in state.Bodies)
        {
            var kind = system?.Bodies.Find(b => b.Id == body.Id)?.Kind ?? DHCelestialKind.Planet;
            var current = body.Id == state.BodyId;
            var currentTag = current
                ? Loc.GetString("dh-carrier-cruise-ui-dest-current")
                : string.Empty;
            var distance = selfPos is { } from
                ? Loc.GetString("dh-carrier-cruise-ui-dest-distance",
                    ("distance", DHCelestial.FormatDistance((body.Position - from).Length())))
                : string.Empty;
            var label = Loc.GetString("dh-carrier-cruise-ui-dest-body",
                ("name", body.Name),
                ("kind", Loc.GetString($"dh-carrier-cruise-ui-kind-{kind.ToString().ToLowerInvariant()}")),
                ("current", currentTag),
                ("distance", distance));

            AddDestinationButton(label, body.Id, current);
        }

        if (state.Grids.Count == 0)
        {
            RefreshDestinationPressed();
            return;
        }

        _destinations.AddChild(new Label
        {
            Text = Loc.GetString("dh-carrier-cruise-ui-dest-contacts"),
            FontColorOverride = Color.FromHex("#8FA6C8"),
        });

        foreach (var grid in state.Grids)
        {
            var text = grid.Self
                ? Loc.GetString("dh-carrier-cruise-ui-dest-own", ("name", grid.Name))
                : Loc.GetString("dh-carrier-cruise-ui-dest-contact", ("name", grid.Name));
            _destinations.AddChild(new Button
            {
                Text = text,
                HorizontalExpand = true,
                Disabled = true,
                ToolTip = Loc.GetString("dh-carrier-cruise-ui-dest-contact-hint"),
            });
        }

        RefreshDestinationPressed();
    }

    private void AddDestinationButton(string text, string? bodyId, bool current)
    {
        var button = new Button
        {
            Text = text,
            HorizontalExpand = true,
            ToggleMode = true,
            ModulateSelfOverride = current ? Color.FromHex("#D8C070") : null,
        };
        button.OnPressed += _ => SelectBody(bodyId, panMap: bodyId != null);
        _destinations.AddChild(button);
        _destinationButtons.Add((button, bodyId));
    }

    private static string DestinationFingerprint(DHCarrierCruiseState state)
    {
        var sb = new StringBuilder(state.SystemId.Length + state.Bodies.Count * 24 + state.Grids.Count * 24);
        sb.Append(state.SystemId).Append('|').Append(state.BodyId).Append('|');
        foreach (var body in state.Bodies)
            sb.Append(body.Id).Append(':').Append(body.Name).Append(';');
        sb.Append('#');
        foreach (var grid in state.Grids)
        {
            sb.Append(grid.Self ? '1' : '0').Append(':').Append(grid.Name);
            // Coarse self position so distance labels refresh while crawling in transit.
            if (grid.Self)
            {
                sb.Append('@')
                    .Append((int) (grid.Position.X / 5000f))
                    .Append(',')
                    .Append((int) (grid.Position.Y / 5000f));
            }

            sb.Append(';');
        }

        return sb.ToString();
    }

    private void RefreshDestinationPressed()
    {
        foreach (var (button, bodyId) in _destinationButtons)
            button.Pressed = bodyId == _selectedBody;
    }

    private void UpdateActionLocks()
    {
        if (_state == null)
            return;

        var locked = _state.Silenced || !_state.Powered || _state.Busy;
        foreach (var button in _rateButtons)
            button.Disabled = locked;
        _stop.Disabled = locked;
        _park.Disabled = locked;
        _transit.Disabled = locked || _selectedBody == null;
    }

    public void UpdateState(DHCarrierCruiseState state)
    {
        var previousSystem = _state?.SystemId;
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

        if (previousSystem != null && previousSystem != state.SystemId)
        {
            // Viewing another star system: drop selection and re-default.
            _selectedBody = null;
            _selectionInitialized = false;
            _destFingerprint = null;
        }

        if (_proto.TryIndex<DHStarSystemPrototype>(state.SystemId, out var system))
            _map.SetSystem(system);

        _map.Grids = state.Grids;
        _map.CarrierOrbit = state.Orbit;
        if (state.TransitPath.Count > 0)
            _map.Target = state.TransitPath[^1];
        else if (_selectedBody != null)
        {
            var selected = state.Bodies.Find(b => b.Id == _selectedBody);
            if (selected != null)
                _map.Target = selected.Position;
        }

        if (_selectedBody != null && state.Bodies.TrueForAll(b => b.Id != _selectedBody))
            _selectedBody = null;

        // One-shot default to campaign body so Transit is usable without hunting the map.
        // Do not re-force after the player picks «park here» (null) or another body.
        if (!_selectionInitialized)
        {
            if (!string.IsNullOrEmpty(state.BodyId) && state.Bodies.Exists(b => b.Id == state.BodyId))
                _selectedBody = state.BodyId;
            _selectionInitialized = true;
        }

        RebuildDestinations(state);
        UpdateTargetLabel();
        UpdateActionLocks();
    }
}
