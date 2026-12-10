using System.Linq;
using System.Numerics;
using Content.Client._DarkestHour.TacticalMap;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Recon;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Recon;

/// <summary>
/// Пост РЭР (решения автора 2026-12-03). Слева — запас мощности, режимы и журнал; справа — тактическая карта стороны:
/// правый клик — точка для секторного и точечного скана, целеуказания, РЭБ и ложных целей. Поверх карты — круги
/// выбранного действия и идущего точечного скана.
/// </summary>
public sealed partial class DHEWConsoleWindow : DefaultWindow
{
    private static readonly Color HeaderColor = Color.FromHex("#c9a26b");
    private static readonly Color PointColor = Color.FromHex("#ff5fd2");
    private static readonly Color SectorColor = Color.FromHex("#6fc3ff");
    private static readonly Color JamColor = Color.FromHex("#b98cff");

    public event Action<DHEWAbility, Vector2>? OnAction;
    public event Action? OnStopPoint;
    public event Action<bool>? OnPassive;
    public event Action? OnJamTier;
    public event Action<NetEntity?>? OnLevelSelected;

    private readonly Label _status = new();
    private readonly ProgressBar _power = new() { MinValue = 0, MaxValue = 100, MinHeight = 18, HorizontalExpand = true };
    private readonly Label _powerText = new();
    private readonly Label _target = new();
    private readonly Button _wide = new() { HorizontalExpand = true };
    private readonly Button _sector = new() { HorizontalExpand = true };
    private readonly Button _point = new() { HorizontalExpand = true };
    private readonly Button _stopPoint = new() { HorizontalExpand = true };
    private readonly Label _breach = new();
    private readonly Button _passive = new() { HorizontalExpand = true, ToggleMode = true };
    private readonly Button _designate = new() { HorizontalExpand = true };
    private readonly Button _jamTier = new() { HorizontalExpand = true };
    private readonly Button _jam = new() { HorizontalExpand = true };
    private readonly Button _decoy = new() { HorizontalExpand = true };
    private readonly BoxContainer _log = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly BoxContainer _levels = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal,
        SeparationOverride = 4,
        Visible = false,
    };

    private readonly DHTacticalMapControl _map = new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        MinWidth = 420,
        MinHeight = 420,
    };

    private readonly Label _activeHeader = Header("dh-ew-ui-active");
    private readonly Label _supportHeader = Header("dh-ew-ui-support");

    private DHEWConsoleState? _state;
    private Vector2? _selected;
    private string _levelsKey = string.Empty;

    public DHEWConsoleWindow()
    {
        DHFonts.RegisterTerminal(this);
        MinSize = new Vector2(820, 560);
        SetSize = new Vector2(1060, 720);

        var left = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            MinWidth = 320,
            MaxWidth = 360,
        };

        left.AddChild(_status);
        left.AddChild(Header("dh-ew-ui-power"));
        left.AddChild(_power);
        left.AddChild(_powerText);
        left.AddChild(Header("dh-ew-ui-target"));
        left.AddChild(_target);

        left.AddChild(_activeHeader);
        left.AddChild(_wide);
        left.AddChild(_sector);
        var point = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        point.AddChild(_point);
        point.AddChild(_stopPoint);
        left.AddChild(point);
        left.AddChild(_breach);
        left.AddChild(_passive);

        left.AddChild(_supportHeader);
        left.AddChild(_designate);
        left.AddChild(_jamTier);
        left.AddChild(_jam);
        left.AddChild(_decoy);

        left.AddChild(Header("dh-ew-ui-log"));
        left.AddChild(_log);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, MinWidth = 330 };
        scroll.AddChild(left);

        var right = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true };
        var hint = new Label { Text = Loc.GetString("dh-ew-ui-hint"), FontColorOverride = Color.Gray };
        right.AddChild(hint);
        right.AddChild(_levels);
        right.AddChild(_map);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8, Margin = new Thickness(6) };
        root.AddChild(scroll);
        root.AddChild(right);
        Contents.AddChild(root);

        _map.OnWorldClick += world =>
        {
            _selected = world;
            _map.Target = world;
            Refresh();
        };
        _map.Overlay = DrawOverlay;

        _wide.OnPressed += _ => OnAction?.Invoke(DHEWAbility.Wide, Vector2.Zero);
        _sector.OnPressed += _ => Act(DHEWAbility.Sector);
        _point.OnPressed += _ => Act(DHEWAbility.Point);
        _stopPoint.OnPressed += _ => OnStopPoint?.Invoke();
        _passive.OnToggled += args => OnPassive?.Invoke(args.Pressed);
        _designate.OnPressed += _ => Act(DHEWAbility.Designate);
        _jamTier.OnPressed += _ => OnJamTier?.Invoke();
        _jam.OnPressed += _ => Act(DHEWAbility.Jam);
        _decoy.OnPressed += _ => Act(DHEWAbility.Decoy);
        _stopPoint.Text = Loc.GetString("dh-ew-ui-point-stop");
    }

    private void Act(DHEWAbility action)
    {
        if (_selected is { } point)
            OnAction?.Invoke(action, point);
    }

    private static Label Header(string loc)
    {
        return new Label { Text = Loc.GetString(loc), FontColorOverride = HeaderColor, Margin = new Thickness(0, 6, 0, 0) };
    }

    public void UpdateState(DHEWConsoleState state)
    {
        _state = state;
        if (state.Map != null)
        {
            _map.SetState(state.Map);
            RebuildLevels(state);
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_state is not { } state)
            return;

        bool Has(DHEWAbility ability) => (state.Abilities & ability) != 0;
        var hasPoint = _selected != null;

        _status.Text = state.Status;
        _power.MaxValue = state.MaxPower;
        _power.Value = state.Power;
        _powerText.Text = Loc.GetString("dh-ew-ui-power-value", ("power", (int) state.Power),
            ("max", (int) state.MaxPower), ("regen", state.Regen.ToString("0.#")));
        _target.Text = _selected is { } selected
            ? Loc.GetString("dh-ew-ui-target-point", ("x", (int) MathF.Round(selected.X)), ("y", (int) MathF.Round(selected.Y)))
            : Loc.GetString("dh-ew-ui-target-none");

        _activeHeader.Visible = Has(DHEWAbility.Wide) || Has(DHEWAbility.Sector) || Has(DHEWAbility.Point) ||
                                Has(DHEWAbility.Passive);
        _supportHeader.Visible = Has(DHEWAbility.Designate) || Has(DHEWAbility.Jam) || Has(DHEWAbility.Decoy);

        Setup(_wide, DHEWAbility.Wide, "dh-ew-ui-wide", state.WideCost, true);
        Setup(_sector, DHEWAbility.Sector, "dh-ew-ui-sector", state.SectorCost, hasPoint);
        Setup(_point, DHEWAbility.Point, state.Point != null ? "dh-ew-ui-point-move" : "dh-ew-ui-point",
            state.Point != null ? 0f : state.PointStartCost, hasPoint);
        _stopPoint.Visible = Has(DHEWAbility.Point);
        _stopPoint.Disabled = state.Point == null;
        _breach.Visible = state.Breach != null;
        _breach.Text = state.Breach ?? string.Empty;

        _passive.Visible = Has(DHEWAbility.Passive);
        _passive.Disabled = !state.Working;
        _passive.Pressed = state.Passive;
        _passive.Text = Loc.GetString(state.Passive ? "dh-ew-ui-passive-on" : "dh-ew-ui-passive-off");

        Setup(_designate, DHEWAbility.Designate, "dh-ew-ui-designate", state.DesignateCost, hasPoint);
        var hasJam = Has(DHEWAbility.Jam);
        _jamTier.Visible = hasJam;
        _jamTier.Disabled = !state.Working;
        _jamTier.Text = Loc.GetString("dh-ew-ui-jam-tier", ("tier", Loc.GetString(JamTierLoc(state.SelectedJamTier))));
        Setup(_jam, DHEWAbility.Jam, "dh-ew-ui-jam", state.JamCost, hasPoint);
        Setup(_decoy, DHEWAbility.Decoy, "dh-ew-ui-decoy", state.DecoyCost, hasPoint);

        _log.RemoveAllChildren();
        if (state.Log.Count == 0)
            _log.AddChild(new Label { Text = Loc.GetString("dh-ew-ui-log-empty"), FontColorOverride = Color.Gray });

        foreach (var line in state.Log)
        {
            var label = new RichTextLabel { HorizontalExpand = true };
            var msg = new FormattedMessage();
            msg.AddText(line);
            label.SetMessage(msg);
            _log.AddChild(label);
        }

        void Setup(Button button, DHEWAbility ability, string loc, float cost, bool ready)
        {
            button.Visible = Has(ability);
            button.Text = cost > 0f ? Loc.GetString(loc, ("cost", (int) cost)) : Loc.GetString(loc, ("cost", 0));
            button.Disabled = !state.Working || !ready || state.Power < cost;
        }
    }

    private static string JamTierLoc(DHJamTier tier)
    {
        return tier switch
        {
            DHJamTier.RadioOnly => "dh-ew-tier-radio",
            DHJamTier.RadarNoise => "dh-ew-tier-noise",
            _ => "dh-ew-tier-hard",
        };
    }

    private void RebuildLevels(DHEWConsoleState state)
    {
        var levels = state.Map!.Levels;
        var key = string.Join(",", levels.Select(l => l.Level));
        if (key == _levelsKey)
            return;

        _levelsKey = key;
        _levels.RemoveAllChildren();
        _levels.Visible = levels.Count > 1;
        if (!_levels.Visible)
        {
            _map.SelectedLevel = 0;
            return;
        }

        if (levels.All(l => l.Level != _map.SelectedLevel))
            _map.SelectedLevel = 0;

        _levels.AddChild(new Label { Text = Loc.GetString("dh-tacmap-level") });
        var group = new ButtonGroup();
        foreach (var level in levels.OrderByDescending(l => l.Level))
        {
            var number = level.Level;
            var button = new Button
            {
                Text = number switch
                {
                    0 => Loc.GetString("dh-tacmap-level-ground"),
                    > 0 => $"+{number}",
                    _ => number.ToString(),
                },
                ToggleMode = true,
                Group = group,
                Pressed = number == _map.SelectedLevel,
            };
            var map = level.Map;
            button.OnPressed += _ =>
            {
                _map.SelectedLevel = number;
                OnLevelSelected?.Invoke(map);
            };
            _levels.AddChild(button);
        }
    }

    /// <summary>Круги поверх карты: идущий точечный скан и охват действий у выбранной точки.</summary>
    private void DrawOverlay(DrawingHandleScreen handle)
    {
        if (_state is not { } state)
            return;

        var zoom = _map.Zoom;
        if (state.Point is { } active)
        {
            var p = _map.WorldToPixel(active);
            handle.DrawCircle(p, state.PointRadius * zoom, PointColor.WithAlpha(0.15f));
            handle.DrawCircle(p, state.PointRadius * zoom, PointColor, false);
        }

        if (_selected is not { } selected)
            return;

        var s = _map.WorldToPixel(selected);
        if ((state.Abilities & DHEWAbility.Sector) != 0)
            handle.DrawCircle(s, state.SectorRadius * zoom, SectorColor.WithAlpha(0.5f), false);
        if ((state.Abilities & DHEWAbility.Point) != 0)
            handle.DrawCircle(s, state.PointRadius * zoom, PointColor.WithAlpha(0.5f), false);
        if ((state.Abilities & DHEWAbility.Jam) != 0)
            handle.DrawCircle(s, state.JamRadius * zoom, JamColor.WithAlpha(0.35f), false);
    }
}
