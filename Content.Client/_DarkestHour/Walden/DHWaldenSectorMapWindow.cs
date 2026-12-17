using System.Linq;
using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Walden;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._DarkestHour.Walden;

/// <summary>
/// Окно настольной карты сектора Вальден: Naval Plot chrome, Draw/Write, intel FOW/маркеры, без Overwatch.
/// </summary>
public sealed class DHWaldenSectorMapWindow : DefaultWindow
{
    private static readonly Color Amber = Color.FromHex("#E3A440");
    private static readonly Color Cyan = Color.FromHex("#8FA6C8");
    private static readonly Color Ready = Color.FromHex("#7CF0A0");
    private static readonly Color Caution = Color.FromHex("#F07860");
    private static readonly Color Panel = Color.FromHex("#12161C");

    private static readonly Color[] Palette =
    {
        Color.FromHex("#E3A440"),
        Color.FromHex("#7CF0A0"),
        Color.FromHex("#8FA6C8"),
        Color.FromHex("#F07860"),
        Color.FromHex("#E8E2D4"),
        Color.FromHex("#6B8CFF"),
    };

    public event Action<List<DHWaldenMapLine>, Dictionary<Vector2i, string>>? OnPublish;
    public event Action? OnClear;
    public event Action<string>? OnReveal;
    public event Action<DHWaldenIntelMarkerKind, Vector2, string?, string>? OnPlaceMarker;
    public event Action? OnClearMarkers;

    private readonly Label _status = new();
    private readonly Label _systemReadout = new() { HorizontalExpand = true };
    private readonly Label _hint = new();
    private readonly LineEdit _labelEdit = new()
    {
        PlaceHolder = Loc.GetString("dh-walden-map-label-placeholder"),
        HorizontalExpand = true,
        Visible = false,
    };
    private readonly Button _labelCommit = new()
    {
        Text = Loc.GetString("dh-walden-map-label-commit"),
        Visible = false,
    };
    private readonly LineEdit _markerLabel = new()
    {
        PlaceHolder = Loc.GetString("dh-walden-map-marker-placeholder"),
        HorizontalExpand = true,
    };
    private readonly DHWaldenSectorMapControl _map = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MinSize = new Vector2(520, 480),
    };

    private readonly ButtonGroup _toolGroup = new();
    private readonly ButtonGroup _markerKindGroup = new();
    private readonly Button _draw;
    private readonly Button _write;
    private readonly Button _mark;
    private readonly Button _publish;
    private readonly Button _clearLocal;
    private readonly Button _clearAll;
    private readonly Button _reveal;
    private readonly Button _clearMarkers;
    private readonly BoxContainer _intelRail = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
    };
    private readonly List<Button> _colorButtons = new();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();

    private Vector2i? _pendingLabel;
    private DHWaldenSectorMapState? _state;
    private DHWaldenIntelMarkerKind _markerKind = DHWaldenIntelMarkerKind.Contact;

    public DHWaldenSectorMapWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-walden-map-title");
        MinSize = new Vector2(900, 640);
        SetSize = new Vector2(1000, 720);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        root.AddChild(StatusStrip());

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalExpand = true,
            HorizontalExpand = true,
        };

        var rail = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            MinWidth = 160,
        };

        rail.AddChild(Section(Loc.GetString("dh-walden-map-section-tools")));
        rail.AddChild(MakeToolButton(Loc.GetString("dh-walden-map-tool-pan"), DHWaldenMapTool.Pan, pressed: true));
        _draw = MakeToolButton(Loc.GetString("dh-walden-map-tool-draw"), DHWaldenMapTool.Draw);
        rail.AddChild(_draw);
        _write = MakeToolButton(Loc.GetString("dh-walden-map-tool-write"), DHWaldenMapTool.Write);
        rail.AddChild(_write);
        _mark = MakeToolButton(Loc.GetString("dh-walden-map-tool-mark"), DHWaldenMapTool.Mark);
        rail.AddChild(_mark);

        rail.AddChild(Section(Loc.GetString("dh-walden-map-section-ink")));
        rail.AddChild(ColorRow());

        rail.AddChild(Section(Loc.GetString("dh-walden-map-section-canvas")));
        _publish = new Button { Text = Loc.GetString("dh-walden-map-publish"), HorizontalExpand = true };
        _publish.OnPressed += _ => OnPublish?.Invoke(_map.Lines.ToList(), new Dictionary<Vector2i, string>(_map.Labels));
        rail.AddChild(_publish);

        _clearLocal = new Button { Text = Loc.GetString("dh-walden-map-clear-local"), HorizontalExpand = true };
        _clearLocal.OnPressed += _ => _map.ClearLocalCanvas();
        rail.AddChild(_clearLocal);

        _clearAll = new Button { Text = Loc.GetString("dh-walden-map-clear-all"), HorizontalExpand = true };
        _clearAll.OnPressed += _ => OnClear?.Invoke();
        rail.AddChild(_clearAll);

        BuildIntelRail();
        rail.AddChild(_intelRail);

        rail.AddChild(Section(Loc.GetString("dh-walden-map-section-note")));
        rail.AddChild(new Label
        {
            Text = Loc.GetString("dh-walden-map-no-overwatch"),
            FontColorOverride = Caution.WithAlpha(0.9f),
            MaxWidth = 150,
        });

        _labelEdit.OnTextEntered += args => CommitLabel(args.Text);
        _labelCommit.OnPressed += _ => CommitLabel(_labelEdit.Text);
        rail.AddChild(_labelEdit);
        rail.AddChild(_labelCommit);

        body.AddChild(rail);
        body.AddChild(PlotWell());
        root.AddChild(body);

        _hint.Text = Loc.GetString("dh-walden-map-hint");
        _hint.FontColorOverride = Cyan.WithAlpha(0.85f);
        root.AddChild(_hint);

        var footer = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        footer.AddChild(_systemReadout);
        var fit = new Button { Text = Loc.GetString("dh-walden-map-fit") };
        fit.OnPressed += _ => _map.ResetView();
        footer.AddChild(fit);
        root.AddChild(footer);

        Contents.AddChild(root);

        _map.OnSystemSelected += ShowSystem;
        _map.OnWriteAt += pos =>
        {
            _pendingLabel = pos;
            _labelEdit.Visible = true;
            _labelCommit.Visible = true;
            _labelEdit.Text = _map.Labels.GetValueOrDefault(pos, string.Empty);
            _labelEdit.GrabKeyboardFocus();
        };
        _map.OnMarkAt += (pos, systemId) =>
        {
            OnPlaceMarker?.Invoke(_markerKind, pos, systemId, _markerLabel.Text);
        };
    }

    private void BuildIntelRail()
    {
        _intelRail.AddChild(Section(Loc.GetString("dh-walden-map-section-intel")));

        _reveal = new Button { Text = Loc.GetString("dh-walden-map-reveal"), HorizontalExpand = true };
        _reveal.OnPressed += _ =>
        {
            if (_map.SelectedSystemId is { } id)
                OnReveal?.Invoke(id);
        };
        _intelRail.AddChild(_reveal);

        _intelRail.AddChild(MakeMarkerKindButton(Loc.GetString("dh-walden-map-marker-hostile"), DHWaldenIntelMarkerKind.Hostile));
        _intelRail.AddChild(MakeMarkerKindButton(Loc.GetString("dh-walden-map-marker-friendly"), DHWaldenIntelMarkerKind.Friendly));
        _intelRail.AddChild(MakeMarkerKindButton(Loc.GetString("dh-walden-map-marker-objective"), DHWaldenIntelMarkerKind.Objective));
        _intelRail.AddChild(MakeMarkerKindButton(Loc.GetString("dh-walden-map-marker-contact"), DHWaldenIntelMarkerKind.Contact, pressed: true));
        _intelRail.AddChild(MakeMarkerKindButton(Loc.GetString("dh-walden-map-marker-waypoint"), DHWaldenIntelMarkerKind.Waypoint));

        _intelRail.AddChild(_markerLabel);

        _clearMarkers = new Button { Text = Loc.GetString("dh-walden-map-clear-markers"), HorizontalExpand = true };
        _clearMarkers.OnPressed += _ => OnClearMarkers?.Invoke();
        _intelRail.AddChild(_clearMarkers);
    }

    private Control StatusStrip()
    {
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Panel,
                BorderColor = Amber.WithAlpha(0.35f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
        };
        panel.AddChild(_status);
        return panel;
    }

    private Control ColorRow()
    {
        var colors = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 3,
        };

        foreach (var color in Palette)
        {
            var swatch = color;
            var button = new Button
            {
                MinSize = new Vector2(22, 22),
                MaxSize = new Vector2(22, 22),
                ToolTip = swatch.ToHex(),
            };
            button.OnPressed += _ =>
            {
                _map.DrawColor = swatch;
                RefreshColorSelection();
            };
            button.ModulateSelfOverride = swatch;
            _colorButtons.Add(button);
            colors.AddChild(button);
        }

        RefreshColorSelection();
        return colors;
    }

    private Button MakeToolButton(string text, DHWaldenMapTool tool, bool pressed = false)
    {
        var button = new Button
        {
            Text = text,
            ToggleMode = true,
            Group = _toolGroup,
            Pressed = pressed,
            HorizontalExpand = true,
        };
        button.OnPressed += _ =>
        {
            _map.Tool = tool;
            HideLabelEditor();
        };
        return button;
    }

    private Button MakeMarkerKindButton(string text, DHWaldenIntelMarkerKind kind, bool pressed = false)
    {
        var button = new Button
        {
            Text = text,
            ToggleMode = true,
            Group = _markerKindGroup,
            Pressed = pressed,
            HorizontalExpand = true,
        };
        button.OnPressed += _ =>
        {
            _markerKind = kind;
            _map.Tool = DHWaldenMapTool.Mark;
            _mark.Pressed = true;
            HideLabelEditor();
        };
        return button;
    }

    private Control PlotWell()
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#0A0C10"),
                BorderColor = Cyan.WithAlpha(0.25f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 2,
                ContentMarginRightOverride = 2,
                ContentMarginTopOverride = 2,
                ContentMarginBottomOverride = 2,
            },
        };
        panel.AddChild(_map);
        return panel;
    }

    private static Label Section(string text) => new()
    {
        Text = text,
        FontColorOverride = Cyan,
        Margin = new Thickness(0, 6, 0, 0),
    };

    private void RefreshColorSelection()
    {
        foreach (var button in _colorButtons)
            button.Disabled = button.ModulateSelfOverride == _map.DrawColor;
    }

    private void CommitLabel(string text)
    {
        if (_pendingLabel is not { } pos)
            return;

        var cleaned = text.Trim();
        if (cleaned.Length == 0)
            _map.Labels.Remove(pos);
        else
            _map.Labels[pos] = cleaned.Length > 48 ? cleaned[..48] : cleaned;

        HideLabelEditor();
    }

    private void HideLabelEditor()
    {
        _pendingLabel = null;
        _labelEdit.Visible = false;
        _labelCommit.Visible = false;
        _labelEdit.Text = string.Empty;
    }

    private void ShowSystem(string id)
    {
        if (_state == null)
            return;

        var system = _state.Systems.FirstOrDefault(s => s.Id == id);
        if (system == null)
            return;

        var revealed = _map.IsRevealed(id);
        if (!revealed)
        {
            _systemReadout.Text = Loc.GetString("dh-walden-map-fogged-readout",
                ("hint", Loc.GetString("dh-walden-map-fogged-hint")));
            _systemReadout.FontColorOverride = Cyan.WithAlpha(0.75f);
            return;
        }

        var parts = new List<string> { Loc.GetString(system.Name) };
        if (system.Body is { } body)
            parts.Add(Loc.GetString(body));
        if (system.Blurb is { } blurb)
            parts.Add(Loc.GetString(blurb));
        if (system.Attacker is { } atk && system.Defender is { } def)
        {
            parts.Add(Loc.GetString("dh-walden-map-stance",
                ("attacker", Loc.GetString(atk)),
                ("defender", Loc.GetString(def))));
        }

        _systemReadout.Text = string.Join(" · ", parts);
        _systemReadout.FontColorOverride = Amber;
    }

    public void UpdateState(DHWaldenSectorMapState state)
    {
        _state = state;
        Title = Loc.GetString("dh-walden-map-title-named", ("sector", state.SectorName));
        _map.SetLayout(state.Systems, state.Links);
        _map.SetCanvas(state.Lines, state.Labels);
        _map.SetIntel(state.RevealedSystems, state.Markers);
        _map.ActiveConflictId = state.ActiveConflictId;
        _map.CanDraw = state.CanDraw;
        _map.CanIntel = state.CanIntel;

        _draw.Disabled = !state.CanDraw;
        _write.Disabled = !state.CanDraw;
        _publish.Disabled = !state.CanDraw;
        _clearLocal.Disabled = !state.CanDraw;
        _clearAll.Disabled = !state.CanDraw;

        _intelRail.Visible = true;
        _mark.Disabled = !state.CanIntel;
        _reveal.Disabled = !state.CanIntel;
        _clearMarkers.Disabled = !state.CanIntel;
        _markerLabel.Editable = state.CanIntel;
        foreach (var child in _intelRail.Children)
        {
            if (child is Button button && button != _reveal && button != _clearMarkers)
                button.Disabled = !state.CanIntel;
        }

        var conflict = state.ActiveConflictLabel ?? Loc.GetString("dh-walden-map-conflict-none");
        var cool = state.NextPublish > _timing.CurTime
            ? Loc.GetString("dh-walden-map-status-cooldown",
                ("seconds", (int) Math.Ceiling((state.NextPublish - _timing.CurTime).TotalSeconds)))
            : Loc.GetString("dh-walden-map-status-ready");
        var intel = Loc.GetString("dh-walden-map-status-intel",
            ("revealed", state.RevealedSystems.Count),
            ("markers", state.Markers.Count));

        _status.Text = Loc.GetString("dh-walden-map-status",
            ("conflict", conflict),
            ("ready", cool)) + " · " + intel;
        _status.FontColorOverride = state.NextPublish > _timing.CurTime ? Caution : Ready;

        if (_map.SelectedSystemId is { } selected)
            ShowSystem(selected);
        else if (state.ActiveConflictId is { } active)
            ShowSystem(active);
        else if (state.Systems.Count > 0)
            ShowSystem(state.Systems[0].Id);
    }
}
