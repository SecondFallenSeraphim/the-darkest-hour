using System.Globalization;
using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.HeavyGuns;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.HeavyGuns;

public sealed class DHSpaceTurretFccWindow : DefaultWindow
{
    public event Action<string>? OnSelectBody;
    public event Action<NetEntity>? OnSelectTarget;
    public event Action<DHSpaceTurretDomain>? OnSetDomain;
    public event Action<DHSpaceTurretSolution>? OnSetSolution;
    public event Action<string?, Vector2, string>? OnSetCoords;
    public event Action<string?, Vector2, string, NetEntity?, bool>? OnFire;

    private static readonly Color Ok = Color.FromHex("#8FD66B");
    private static readonly Color Warn = Color.FromHex("#E8B04A");
    private static readonly Color Bad = Color.FromHex("#E05050");

    private readonly Label _status = new() { HorizontalExpand = true };
    private readonly Label _seat = new() { HorizontalExpand = true };
    private readonly Label _gun = new() { HorizontalExpand = true };
    private readonly Label _ammo = new() { HorizontalExpand = true };
    private readonly Label _angles = new() { HorizontalExpand = true };
    private readonly Label _solution = new() { HorizontalExpand = true };
    private readonly Label _motion = new() { HorizontalExpand = true };
    private readonly OptionButton _domain = new() { HorizontalExpand = true };
    private readonly OptionButton _fireSolution = new() { HorizontalExpand = true };
    private readonly OptionButton _body = new() { HorizontalExpand = true };
    private readonly OptionButton _ship = new() { HorizontalExpand = true };
    private readonly BoxContainer _groundBox = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly BoxContainer _spaceBox = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly LineEdit _x = new() { Text = "0", MinWidth = 80 };
    private readonly LineEdit _y = new() { Text = "0", MinWidth = 80 };
    private readonly LineEdit _code = new() { Text = "", HorizontalExpand = true, PlaceHolder = "SECTOR:X:Y" };
    private readonly Label _zone = new();
    private readonly Button _slewing = new() { HorizontalExpand = true };
    private readonly Button _fire = new() { HorizontalExpand = true };

    private readonly List<string> _bodyIds = new();
    private readonly List<NetEntity> _shipIds = new();
    private DHSpaceTurretFccState? _state;

    public DHSpaceTurretFccWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-space-turret-fcc-title");
        MinSize = new Vector2(500, 620);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };

        root.AddChild(_status);
        root.AddChild(_seat);
        root.AddChild(_gun);
        root.AddChild(_ammo);
        root.AddChild(_angles);
        root.AddChild(_solution);
        root.AddChild(_motion);

        root.AddChild(Header("dh-space-turret-fcc-domain"));
        _domain.AddItem(Loc.GetString("dh-space-turret-domain-ground"), 0);
        _domain.AddItem(Loc.GetString("dh-space-turret-domain-space"), 1);
        _domain.OnItemSelected += args =>
        {
            _domain.SelectId(args.Id);
            OnSetDomain?.Invoke(args.Id == 0 ? DHSpaceTurretDomain.Ground : DHSpaceTurretDomain.Space);
        };
        root.AddChild(_domain);

        root.AddChild(Header("dh-space-turret-fcc-solution-header"));
        _fireSolution.AddItem(Loc.GetString("dh-space-turret-solution-direct"), 0);
        _fireSolution.AddItem(Loc.GetString("dh-space-turret-solution-laser"), 1);
        _fireSolution.AddItem(Loc.GetString("dh-space-turret-solution-lead"), 2);
        _fireSolution.AddItem(Loc.GetString("dh-space-turret-solution-manual"), 3);
        _fireSolution.OnItemSelected += args =>
        {
            _fireSolution.SelectId(args.Id);
            OnSetSolution?.Invoke(args.Id switch
            {
                1 => DHSpaceTurretSolution.Laser,
                2 => DHSpaceTurretSolution.Lead,
                3 => DHSpaceTurretSolution.Manual,
                _ => DHSpaceTurretSolution.Direct,
            });
        };
        root.AddChild(_fireSolution);

        root.AddChild(Header("dh-space-turret-fcc-target"));

        _groundBox.AddChild(_body);
        _body.OnItemSelected += args =>
        {
            _body.SelectId(args.Id);
            if (args.Id >= 0 && args.Id < _bodyIds.Count)
                OnSelectBody?.Invoke(_bodyIds[args.Id]);
        };

        var coords = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        coords.AddChild(new Label { Text = "X" });
        coords.AddChild(Nudge(_x, -50));
        coords.AddChild(Nudge(_x, -10));
        coords.AddChild(_x);
        coords.AddChild(Nudge(_x, 10));
        coords.AddChild(Nudge(_x, 50));
        _groundBox.AddChild(coords);

        var coordsY = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        coordsY.AddChild(new Label { Text = "Y" });
        coordsY.AddChild(Nudge(_y, -50));
        coordsY.AddChild(Nudge(_y, -10));
        coordsY.AddChild(_y);
        coordsY.AddChild(Nudge(_y, 10));
        coordsY.AddChild(Nudge(_y, 50));
        _groundBox.AddChild(coordsY);
        _groundBox.AddChild(_zone);
        _groundBox.AddChild(Header("dh-space-turret-fcc-planetary"));
        _groundBox.AddChild(_code);
        var apply = new Button { Text = Loc.GetString("dh-space-turret-fcc-apply-coords"), HorizontalExpand = true };
        apply.OnPressed += _ => PushCoords();
        _groundBox.AddChild(apply);
        root.AddChild(_groundBox);

        _ship.OnItemSelected += args =>
        {
            _ship.SelectId(args.Id);
            if (args.Id >= 0 && args.Id < _shipIds.Count)
                OnSelectTarget?.Invoke(_shipIds[args.Id]);
        };
        _spaceBox.AddChild(_ship);
        root.AddChild(_spaceBox);

        _slewing.Text = Loc.GetString("dh-space-turret-fcc-auto-slew");
        _slewing.OnPressed += _ => Fire(false);
        root.AddChild(_slewing);

        _fire.Text = Loc.GetString("dh-space-turret-fcc-fire");
        _fire.OnPressed += _ => Fire(true);
        root.AddChild(_fire);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        scroll.AddChild(root);
        Contents.AddChild(scroll);
    }

    private static Label Header(string loc) => new() { Text = Loc.GetString(loc), FontColorOverride = Warn };

    private Button Nudge(LineEdit edit, int delta)
    {
        var button = new Button { Text = delta > 0 ? $"+{delta}" : delta.ToString(), MinWidth = 40 };
        button.OnPressed += _ =>
        {
            var value = ParseOr(edit.Text, 0f) + delta;
            var zone = _state?.TargetZone ?? 1500f;
            edit.Text = Math.Clamp(value, -zone, zone).ToString("0", CultureInfo.InvariantCulture);
        };
        return button;
    }

    private static float ParseOr(string text, float fallback) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private void PushCoords()
    {
        if (_state == null)
            return;
        OnSetCoords?.Invoke(_state.SelectedBody, new Vector2(ParseOr(_x.Text, 0f), ParseOr(_y.Text, 0f)), _code.Text);
    }

    private void Fire(bool fireNow)
    {
        if (_state == null)
            return;
        OnFire?.Invoke(_state.SelectedBody, new Vector2(ParseOr(_x.Text, 0f), ParseOr(_y.Text, 0f)), _code.Text,
            _state.SelectedTarget, fireNow);
    }

    public void UpdateState(DHSpaceTurretFccState state)
    {
        _state = state;
        _status.Text = state.Status;
        _seat.Text = Loc.GetString(state.Seated ? "dh-heavy-gun-ui-seated" : "dh-heavy-gun-ui-not-seated");
        _seat.FontColorOverride = state.Seated ? Ok : Bad;
        _gun.Text = Loc.GetString("dh-space-turret-fcc-gun",
            ("caliber", state.Caliber), ("barrels", state.Barrels), ("salvo", state.ShellsPerSalvo));
        _ammo.Text = Loc.GetString("dh-space-turret-fcc-ammo", ("ammo", state.Ammo), ("max", state.AmmoMax));
        _ammo.FontColorOverride = state.Ammo >= state.ShellsPerSalvo ? Ok : Bad;
        _angles.Text = Loc.GetString("dh-space-turret-fcc-angles",
            ("traverse", state.Traverse.ToString("0.0")),
            ("elevation", state.Elevation.ToString("0.0")));
        _solution.Text = Loc.GetString("dh-space-turret-fcc-solution",
            ("traverse", state.SolutionTraverse.ToString("0.0")),
            ("elevation", state.SolutionElevation.ToString("0.0")));
        _motion.Text = Loc.GetString("dh-space-turret-fcc-motion", ("speed", state.OwnSpeed.ToString("0.0")));
        _motion.FontColorOverride = state.LaserBlocked ? Bad : Ok;
        _zone.Text = Loc.GetString("dh-heavy-gun-ui-zone", ("zone", state.TargetZone.ToString("0")));

        if (_code.Text.Length == 0 && !string.IsNullOrEmpty(state.PlanetaryCode))
            _code.Text = state.PlanetaryCode;

        _domain.SelectId(state.Domain == DHSpaceTurretDomain.Ground ? 0 : 1);
        _fireSolution.SelectId(state.Solution switch
        {
            DHSpaceTurretSolution.Laser => 1,
            DHSpaceTurretSolution.Lead => 2,
            DHSpaceTurretSolution.Manual => 3,
            _ => 0,
        });

        var ground = state.Domain == DHSpaceTurretDomain.Ground;
        _groundBox.Visible = ground;
        _spaceBox.Visible = !ground;

        _bodyIds.Clear();
        _body.Clear();
        var selectedBody = 0;
        for (var i = 0; i < state.Bodies.Count; i++)
        {
            var body = state.Bodies[i];
            _bodyIds.Add(body.Id);
            _body.AddItem(Loc.GetString("dh-heavy-gun-ui-body-entry", ("name", body.Name),
                ("altitude", body.Altitude.ToString("0"))), i);
            if (body.Id == state.SelectedBody)
                selectedBody = i;
        }

        if (_bodyIds.Count > 0)
            _body.SelectId(selectedBody);

        _shipIds.Clear();
        _ship.Clear();
        var selectedShip = 0;
        for (var i = 0; i < state.Ships.Count; i++)
        {
            var ship = state.Ships[i];
            _shipIds.Add(ship.Target);
            _ship.AddItem(Loc.GetString("dh-space-turret-fcc-ship-entry",
                ("name", ship.Name), ("range", ship.Range.ToString("0"))), i);
            if (state.SelectedTarget is { } sel && ship.Target == sel)
                selectedShip = i;
        }

        if (_shipIds.Count > 0)
            _ship.SelectId(selectedShip);

        var needsSlew = state.Solution is DHSpaceTurretSolution.Direct or DHSpaceTurretSolution.Laser
            or DHSpaceTurretSolution.Lead;
        _slewing.Disabled = !needsSlew || state.LaserBlocked;
        _fire.Disabled = (!state.Ready && needsSlew) || state.LaserBlocked;
        _fire.Text = needsSlew
            ? Loc.GetString("dh-space-turret-fcc-fire-auto")
            : Loc.GetString("dh-space-turret-fcc-fire");
    }
}
