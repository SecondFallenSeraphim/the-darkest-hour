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
/// Naval Plot — cruise engines: drive status, rate, destinations, Park/Transit, system plot.
/// </summary>
public sealed partial class DHCarrierCruiseWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<float>? OnSetRate;
    public event Action<string?>? OnPark;
    public event Action<string>? OnTransit;

    private readonly Label _status = DHNavalPlot.AmberLabel();
    private readonly Label _driveMeta = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly Label _rateLabel = new()
    {
        HorizontalExpand = true,
        Align = Label.AlignMode.Center,
        FontColorOverride = DHNavalPlot.Amber,
    };
    private readonly Label _footer = new() { FontColorOverride = DHNavalPlot.Steel, HorizontalExpand = true };
    private readonly Label _target = new() { FontColorOverride = DHNavalPlot.Steel };
    private readonly BoxContainer _destinations = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 2,
    };
    private readonly DHSystemMapControl _map = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MinSize = new Vector2(520, 400),
    };
    private readonly Button _park = new() { HorizontalExpand = true };
    private readonly Button _transit = new() { HorizontalExpand = true };
    private readonly Button _stop = new() { MinWidth = 56f };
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
        MinSize = new Vector2(900, 640);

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

        leftInner.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-cruise-ui-drive-status")));
        leftInner.AddChild(_driveMeta);
        leftInner.AddChild(_rateLabel);

        var rateRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
        };
        foreach (var (text, delta) in new (string, float)[] { ("−2", -2f), ("−0.5", -0.5f) })
        {
            var button = RateButton(text, delta);
            _rateButtons.Add(button);
            rateRow.AddChild(button);
        }

        _stop.Text = Loc.GetString("dh-carrier-cruise-ui-rate-zero-short");
        _stop.OnPressed += _ => OnSetRate?.Invoke(0f);
        rateRow.AddChild(_stop);
        foreach (var (text, delta) in new (string, float)[] { ("+0.5", 0.5f), ("+2", 2f) })
        {
            var button = RateButton(text, delta);
            _rateButtons.Add(button);
            rateRow.AddChild(button);
        }

        leftInner.AddChild(rateRow);

        leftInner.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-cruise-ui-destinations")));
        leftInner.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            MinHeight = 180,
            Children = { _destinations },
        });

        leftInner.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-cruise-ui-actions")));
        leftInner.AddChild(_target);
        _park.Text = Loc.GetString("dh-carrier-cruise-ui-park");
        _park.OnPressed += _ => OnPark?.Invoke(_selectedBody);
        leftInner.AddChild(_park);
        _transit.Text = Loc.GetString("dh-carrier-cruise-ui-transit");
        _transit.OnPressed += _ =>
        {
            if (_selectedBody != null)
                OnTransit?.Invoke(_selectedBody);
        };
        leftInner.AddChild(_transit);

        body.AddChild(DHNavalPlot.SideRail(leftInner, 260f));
        body.AddChild(DHNavalPlot.PlotTable(_map));
        root.AddChild(body);

        var footer = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        footer.AddChild(_footer);
        var fit = new Button { Text = Loc.GetString("dh-rift-nav-fit"), MinWidth = 64f };
        fit.OnPressed += _ => _map.Fit();
        footer.AddChild(fit);
        root.AddChild(footer);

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
            current: false,
            glyph: "✛");

        _destinations.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-cruise-ui-dest-bodies")));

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

            AddDestinationButton(label, body.Id, current, DHNavalPlot.KindGlyph(kind));
        }

        if (state.Grids.Count == 0)
        {
            RefreshDestinationPressed();
            return;
        }

        _destinations.AddChild(DHNavalPlot.SectionHeader(Loc.GetString("dh-carrier-cruise-ui-dest-contacts")));

        foreach (var grid in state.Grids)
        {
            var text = grid.Self
                ? Loc.GetString("dh-carrier-cruise-ui-dest-own", ("name", grid.Name))
                : Loc.GetString("dh-carrier-cruise-ui-dest-contact", ("name", grid.Name));
            _destinations.AddChild(new Button
            {
                Text = "◆ " + text,
                HorizontalExpand = true,
                Disabled = true,
                ToolTip = Loc.GetString("dh-carrier-cruise-ui-dest-contact-hint"),
            });
        }

        RefreshDestinationPressed();
    }

    private void AddDestinationButton(string text, string? bodyId, bool current, string glyph)
    {
        var button = new Button
        {
            Text = $"{glyph} {text}",
            HorizontalExpand = true,
            ToggleMode = true,
            ModulateSelfOverride = current ? DHNavalPlot.Amber : null,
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
        _status.FontColorOverride = DHNavalPlot.StatusColor(state.Silenced, state.Powered, state.Busy);
        _driveMeta.Text = Loc.GetString("dh-carrier-cruise-ui-drive-meta",
            ("working", state.ThrustersWorking),
            ("total", state.ThrustersTotal),
            ("rate", MathF.Round(state.AngularRateDegPerSec, 2)));
        _rateLabel.Text = Loc.GetString("dh-carrier-cruise-ui-rate-value",
            ("rate", MathF.Round(state.AngularRateDegPerSec, 2)));
        _footer.Text = Loc.GetString("dh-carrier-cruise-ui-footer",
            ("longitude", MathF.Round(state.LongitudeDegrees, 1)),
            ("mode", Loc.GetString($"dh-carrier-orbit-mode-{state.Mode.ToLowerInvariant()}")),
            ("sector", state.OverflightSector ?? Loc.GetString("dh-operation-map-over-none")),
            ("path", state.OverflightPath ?? "—"),
            ("timing", state.OverflightTiming ?? "—"));

        if (previousSystem != null && previousSystem != state.SystemId)
        {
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
