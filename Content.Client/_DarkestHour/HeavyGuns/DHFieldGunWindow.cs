using Content.Client._DarkestHour.TacticalMap;
using Content.Client._DarkestHour.UI;
using System.Globalization;
using System.Numerics;
using Content.Shared._DarkestHour.HeavyGuns;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.HeavyGuns;

/// <summary>
/// Место наводчика пехотной пушки: горизонтальный угол и угол возвышения, режим огня, расчётная дальность
/// заряженного снаряда, таблица стрельб по всем снарядам калибра, метки ЛЦУ с подсказкой углов, выстрел.
/// Справа — тактическая карта: сектор обстрела, предельная дальность, линия наводки и точка падения; правый клик по
/// карте — вычислитель сам ставит углы (настильно, если достаёт, иначе навесом). Снизу — неисправности и снаряды
/// в ящике рядом (зарядить прямо из него).
/// </summary>
public sealed class DHFieldGunWindow : DefaultWindow
{
    public event Action<float, float, string?>? OnAim;
    public event Action? OnFire;
    public event Action<string>? OnLoadCrate;

    private static readonly Color Ok = Color.FromHex("#8FD66B");
    private static readonly Color Warn = Color.FromHex("#E8B04A");
    private static readonly Color Bad = Color.FromHex("#E05050");
    private static readonly Color Dim = Color.FromHex("#8A8A8A");

    private readonly Label _status = new();
    private readonly Label _loaded = new();
    private readonly Label _mode = new();
    private readonly Label _range = new();
    private readonly LineEdit _azimuth = new() { MinWidth = 70 };
    private readonly LineEdit _elevation = new() { MinWidth = 70 };
    private readonly Label _limits = new() { FontColorOverride = Dim };
    private readonly OptionButton _sector = new() { MinWidth = 200 };
    private readonly GridContainer _table = new() { HSeparationOverride = 10, VSeparationOverride = 2 };
    private readonly BoxContainer _marks = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly Button _fire = new() { HorizontalExpand = true };
    private readonly Label _faults = new();
    private readonly BoxContainer _crate = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly DHTacticalMapControl _map = new() { HorizontalExpand = true, VerticalExpand = true, MinWidth = 420, MinHeight = 420 };
    private readonly Label _computer = new() { FontColorOverride = Dim };

    private static readonly Color SectorColor = Color.FromHex("#E8B04A");
    private static readonly Color AimColor = Color.FromHex("#FF5A3C");

    private bool _filled;
    private bool _centered;
    private bool _sectorFilled;
    private DHFieldGunState? _state;
    private readonly List<string?> _sectorIds = new();

    public DHFieldGunWindow()
    {
        DHFonts.RegisterTerminal(this); // DarkestHour: терминальный шрифт
        Title = Loc.GetString("dh-field-gun-ui-title");
        MinSize = new Vector2(980, 600);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };

        root.AddChild(_status);
        root.AddChild(_loaded);

        root.AddChild(Header("dh-field-gun-ui-aim"));
        root.AddChild(AngleRow("dh-field-gun-ui-azimuth", _azimuth, new[] { -5f, -1f, -0.5f }, new[] { 0.5f, 1f, 5f }));
        root.AddChild(AngleRow("dh-field-gun-ui-elevation", _elevation, new[] { -5f, -1f, -0.5f }, new[] { 0.5f, 1f, 5f }));
        root.AddChild(_limits);

        var sectorRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        sectorRow.AddChild(new Label { Text = Loc.GetString("dh-field-gun-ui-sector"), MinWidth = 120 });
        sectorRow.AddChild(_sector);
        _sector.OnItemSelected += args =>
        {
            _sector.SelectId(args.Id);
            Aim();
        };
        root.AddChild(sectorRow);

        var set = new Button { Text = Loc.GetString("dh-field-gun-ui-set") };
        set.OnPressed += _ => Aim();
        root.AddChild(set);
        root.AddChild(_mode);
        root.AddChild(_range);

        _fire.Text = Loc.GetString("dh-field-gun-ui-fire");
        _fire.OnPressed += _ => OnFire?.Invoke();
        root.AddChild(_fire);

        root.AddChild(Header("dh-field-gun-ui-table"));
        root.AddChild(_table);

        root.AddChild(Header("dh-field-gun-ui-marks"));
        root.AddChild(_marks);

        root.AddChild(Header("dh-field-gun-ui-crate"));
        root.AddChild(_crate);

        root.AddChild(Header("dh-field-gun-ui-faults"));
        root.AddChild(_faults);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, MinWidth = 520 };
        scroll.AddChild(root);

        var mapBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Margin = new Thickness(8),
            HorizontalExpand = true,
        };
        mapBox.AddChild(Header("dh-field-gun-ui-map"));
        mapBox.AddChild(_map);
        mapBox.AddChild(_computer);
        _computer.Text = Loc.GetString("dh-field-gun-ui-map-hint");
        _map.Overlay = DrawComputer;
        _map.OnWorldClick += SolveFor;

        var split = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        split.AddChild(scroll);
        split.AddChild(mapBox);
        Contents.AddChild(split);
    }

    private static Label Header(string loc)
    {
        return new Label { Text = Loc.GetString(loc), FontColorOverride = Warn };
    }

    private BoxContainer AngleRow(string loc, LineEdit edit, float[] down, float[] up)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        row.AddChild(new Label { Text = Loc.GetString(loc), MinWidth = 120 });
        foreach (var delta in down)
            row.AddChild(Nudge(edit, delta));
        row.AddChild(edit);
        foreach (var delta in up)
            row.AddChild(Nudge(edit, delta));
        return row;
    }

    private Button Nudge(LineEdit edit, float delta)
    {
        var text = delta > 0 ? "+" + delta.ToString("0.#", CultureInfo.InvariantCulture) : delta.ToString("0.#", CultureInfo.InvariantCulture);
        var button = new Button { Text = text, MinWidth = 38 };
        button.OnPressed += _ =>
        {
            edit.Text = (Parse(edit.Text) + delta).ToString("0.#", CultureInfo.InvariantCulture);
            Aim();
        };
        return button;
    }

    private static float Parse(string text)
    {
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0f;
    }

    private void Aim()
    {
        string? sector = null;
        if (_sector.SelectedId >= 0 && _sector.SelectedId < _sectorIds.Count)
            sector = _sectorIds[_sector.SelectedId];
        OnAim?.Invoke(Parse(_azimuth.Text), Parse(_elevation.Text), sector);
    }

    public void UpdateState(DHFieldGunState state)
    {
        _state = state;
        if (state.Map is { } map)
            _map.SetState(map);
        if (!_centered)
        {
            _map.CenterOn(state.Position, 3f);
            _centered = true;
        }

        _faults.Text = state.Faults.Count == 0
            ? Loc.GetString("dh-field-gun-ui-no-faults")
            : string.Join(", ", state.Faults);
        _faults.FontColorOverride = state.Faults.Count == 0 ? Ok : Bad;

        _crate.RemoveAllChildren();
        foreach (var entry in state.Crate)
        {
            var proto = entry.Proto;
            var button = new Button
            {
                Text = Loc.GetString("dh-field-gun-ui-crate-load", ("shell", entry.Name), ("count", entry.Count)),
                Disabled = state.Loaded != null,
            };
            button.OnPressed += _ => OnLoadCrate?.Invoke(proto);
            _crate.AddChild(button);
        }

        if (state.Crate.Count == 0)
            _crate.AddChild(new Label { Text = Loc.GetString("dh-field-gun-ui-crate-none"), FontColorOverride = Dim });

        _status.Text = state.Status;
        _status.FontColorOverride = state.Ready ? state.Unanchored ? Warn : Ok : Bad;
        _loaded.Text = state.Loaded == null
            ? Loc.GetString("dh-field-gun-ui-empty")
            : Loc.GetString("dh-field-gun-ui-loaded", ("shell", state.Loaded));

        if (!_filled)
        {
            _azimuth.Text = state.Azimuth.ToString("0.#", CultureInfo.InvariantCulture);
            _elevation.Text = state.Elevation.ToString("0.#", CultureInfo.InvariantCulture);
            _filled = true;
        }

        FillSectors(state);

        _limits.Text = Loc.GetString("dh-field-gun-ui-limits", ("traverse", (int) state.Traverse),
            ("min", (int) state.MinElevation), ("max", (int) state.MaxElevation), ("direct", (int) state.DirectMax),
            ("current", state.Azimuth.ToString("0.#", CultureInfo.InvariantCulture)),
            ("elevation", state.Elevation.ToString("0.#", CultureInfo.InvariantCulture)));

        var direct = state.Elevation <= state.DirectMax;
        var cross = !string.IsNullOrEmpty(state.TargetSector) && state.TargetSector != state.CurrentSector;
        _mode.Text = Loc.GetString(direct
            ? cross ? "dh-field-gun-ui-mode-direct-sector" : "dh-field-gun-ui-mode-direct"
            : cross ? "dh-field-gun-ui-mode-indirect-sector" : "dh-field-gun-ui-mode-indirect");
        _mode.FontColorOverride = direct ? Ok : Warn;
        _range.Text = state.PredictedRange is { } range
            ? Loc.GetString("dh-field-gun-ui-range", ("range", range))
            : Loc.GetString("dh-field-gun-ui-range-unknown");
        _fire.Disabled = !state.Ready;

        // Таблица стрельб.
        _table.RemoveAllChildren();
        _table.Columns = state.TableAngles.Count + 1;
        _table.AddChild(new Label { Text = Loc.GetString("dh-field-gun-ui-table-shell"), FontColorOverride = Dim });
        foreach (var angle in state.TableAngles)
            _table.AddChild(new Label { Text = $"{angle}°", FontColorOverride = Dim });

        foreach (var row in state.Table)
        {
            _table.AddChild(new Label { Text = row.Name, ClipText = true, MaxWidth = 170 });
            foreach (var value in row.Ranges)
                _table.AddChild(new Label { Text = value < 0 ? "—" : value.ToString(CultureInfo.InvariantCulture) });
        }

        // Метки ЛЦУ: углы для заряженного снаряда (настильно и навесом). LC optional.
        _marks.RemoveAllChildren();
        foreach (var mark in state.Marks)
        {
            var inTraverse = MathF.Abs(mark.Azimuth) <= state.Traverse;
            var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            var markText = mark.Sector == null
                ? Loc.GetString("dh-field-gun-ui-mark", ("code", mark.Code), ("distance", (int) mark.Distance),
                    ("azimuth", mark.Azimuth.ToString("0.#", CultureInfo.InvariantCulture)))
                : Loc.GetString("dh-field-gun-ui-mark-sector", ("code", mark.Code), ("sector", mark.Sector),
                    ("distance", (int) mark.Distance),
                    ("azimuth", mark.Azimuth.ToString("0.#", CultureInfo.InvariantCulture)));
            line.AddChild(new Label
            {
                Text = markText,
                FontColorOverride = inTraverse ? null : Bad,
                HorizontalExpand = true,
            });

            if (inTraverse && state.LoadedMaxRange is { } maxRange)
            {
                AddSolution(line, "dh-field-gun-ui-mark-low", mark, maxRange, false, state);
                AddSolution(line, "dh-field-gun-ui-mark-high", mark, maxRange, true, state);
            }

            _marks.AddChild(line);
        }

        if (state.Marks.Count == 0)
            _marks.AddChild(new Label { Text = Loc.GetString("dh-field-gun-ui-no-marks"), FontColorOverride = Dim });
    }

    private void FillSectors(DHFieldGunState state)
    {
        var needRebuild = !_sectorFilled || _sectorIds.Count != state.NeighborSectors.Count + 1;
        if (!needRebuild)
        {
            for (var i = 0; i < state.NeighborSectors.Count; i++)
            {
                if (_sectorIds[i + 1] != state.NeighborSectors[i].Id)
                {
                    needRebuild = true;
                    break;
                }
            }
        }

        if (needRebuild)
        {
            var previous = _sector.SelectedId >= 0 && _sector.SelectedId < _sectorIds.Count
                ? _sectorIds[_sector.SelectedId]
                : state.TargetSector;
            _sector.Clear();
            _sectorIds.Clear();
            _sector.AddItem(Loc.GetString("dh-field-gun-ui-sector-local"));
            _sectorIds.Add(null);
            foreach (var entry in state.NeighborSectors)
            {
                _sector.AddItem(entry.Name);
                _sectorIds.Add(entry.Id);
            }

            var selected = 0;
            var want = previous ?? state.TargetSector;
            if (!string.IsNullOrEmpty(want))
            {
                for (var i = 0; i < _sectorIds.Count; i++)
                {
                    if (_sectorIds[i] != want)
                        continue;
                    selected = i;
                    break;
                }
            }

            _sector.SelectId(selected);
            _sectorFilled = true;
        }

        _sector.Disabled = state.NeighborSectors.Count == 0;
    }

    private void AddSolution(BoxContainer line, string loc, DHFieldGunMarkEntry mark, float maxRange, bool high,
        DHFieldGunState state)
    {
        var elevation = DHFieldGunBallistics.ElevationFor(maxRange, mark.Distance, high);
        if (elevation is not { } value || value > state.LoadedMaxElevation || value > state.MaxElevation)
            return;

        var button = new Button { Text = Loc.GetString(loc, ("elevation", value.ToString("0.#", CultureInfo.InvariantCulture))) };
        var azimuth = mark.Azimuth;
        var sector = mark.Sector;
        button.OnPressed += _ => SetAngles(azimuth, value, sector);
        line.AddChild(button);
    }

    private void SetAngles(float azimuth, float elevation, string? targetSector = null)
    {
        _azimuth.Text = azimuth.ToString("0.#", CultureInfo.InvariantCulture);
        _elevation.Text = elevation.ToString("0.#", CultureInfo.InvariantCulture);
        if (targetSector != null)
        {
            for (var i = 0; i < _sectorIds.Count; i++)
            {
                if (_sectorIds[i] != targetSector)
                    continue;
                _sector.SelectId(i);
                break;
            }
        }

        Aim();
    }

    #region Вычислитель на карте

    /// <summary>Направление ствола в мире при горизонтальном угле (как на сервере: лафет минус угол).</summary>
    private static Vector2 Direction(DHFieldGunState state, float azimuth)
    {
        return (new Angle(state.Facing) - Angle.FromDegrees(azimuth)).ToWorldVec();
    }

    private void DrawComputer(DrawingHandleScreen handle)
    {
        if (_state is not { } state || _map.Zoom <= 0f)
            return;

        var origin = state.Position;
        var reach = state.LoadedMaxRange ?? 60f;
        var gun = _map.WorldToPixel(origin);

        // Сектор: края и дуга предельной дальности заряженного снаряда.
        handle.DrawLine(gun, _map.WorldToPixel(origin + Direction(state, -state.Traverse) * reach), SectorColor.WithAlpha(0.7f));
        handle.DrawLine(gun, _map.WorldToPixel(origin + Direction(state, state.Traverse) * reach), SectorColor.WithAlpha(0.7f));
        const int steps = 24;
        var previous = _map.WorldToPixel(origin + Direction(state, -state.Traverse) * reach);
        for (var i = 1; i <= steps; i++)
        {
            var az = -state.Traverse + 2f * state.Traverse * i / steps;
            var next = _map.WorldToPixel(origin + Direction(state, az) * reach);
            handle.DrawLine(previous, next, SectorColor.WithAlpha(0.5f));
            previous = next;
        }

        // Линия наводки и расчётная точка падения.
        var aim = Direction(state, state.Azimuth);
        if (state.PredictedRange is { } range)
        {
            var impact = _map.WorldToPixel(origin + aim * range);
            DashedLine(handle, gun, impact, AimColor, 4f);
            handle.DrawCircle(impact, 5f, AimColor, false);
            handle.DrawLine(impact + new Vector2(-8, 0), impact + new Vector2(8, 0), AimColor);
            handle.DrawLine(impact + new Vector2(0, -8), impact + new Vector2(0, 8), AimColor);
        }
        else
        {
            DashedLine(handle, gun, _map.WorldToPixel(origin + aim * 20f), AimColor.WithAlpha(0.5f), 4f);
        }

        handle.DrawCircle(gun, 4f, Ok);
    }

    private static void DashedLine(DrawingHandleScreen handle, Vector2 a, Vector2 b, Color color, float dash)
    {
        var length = Vector2.Distance(a, b);
        if (length < 0.5f)
            return;

        var dir = (b - a) / length;
        for (var t = 0f; t < length; t += dash * 2f)
        {
            handle.DrawLine(a + dir * t, a + dir * MathF.Min(t + dash, length), color);
        }
    }

    /// <summary>Правый клик по карте: углы на точку для заряженного снаряда.</summary>
    private void SolveFor(Vector2 point)
    {
        if (_state is not { } state)
            return;

        var offset = point - state.Position;
        var distance = offset.Length();
        if (distance < 0.5f)
            return;

        var bearing = Angle.FromWorldVec(offset);
        var azimuth = (float) -(bearing - new Angle(state.Facing)).Degrees;
        azimuth = ((azimuth + 180f) % 360f + 360f) % 360f - 180f;
        if (MathF.Abs(azimuth) > state.Traverse)
        {
            _computer.Text = Loc.GetString("dh-field-gun-ui-map-outside", ("azimuth", azimuth.ToString("0.#", CultureInfo.InvariantCulture)));
            _computer.FontColorOverride = Bad;
            return;
        }

        if (state.LoadedMaxRange is not { } maxRange)
        {
            _computer.Text = Loc.GetString("dh-field-gun-ui-map-load");
            _computer.FontColorOverride = Warn;
            SetAngles(azimuth, Parse(_elevation.Text));
            return;
        }

        var limit = MathF.Min(state.LoadedMaxElevation, state.MaxElevation);
        var low = DHFieldGunBallistics.ElevationFor(maxRange, distance, false);
        var high = DHFieldGunBallistics.ElevationFor(maxRange, distance, true);
        float? elevation = low is { } l && l <= limit ? l : high is { } h && h <= limit ? h : null;
        if (elevation is not { } value)
        {
            _computer.Text = Loc.GetString("dh-field-gun-ui-map-range", ("distance", (int) distance), ("max", (int) maxRange));
            _computer.FontColorOverride = Bad;
            return;
        }

        _computer.Text = Loc.GetString("dh-field-gun-ui-map-solution", ("distance", (int) distance),
            ("azimuth", azimuth.ToString("0.#", CultureInfo.InvariantCulture)),
            ("elevation", value.ToString("0.#", CultureInfo.InvariantCulture)));
        _computer.FontColorOverride = Ok;
        SetAngles(azimuth, value);
    }

    #endregion
}
