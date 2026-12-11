using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.Shared._DarkestHour.Rastar;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Rastar;

[UsedImplicitly]
public sealed class DHRastarUnlockMenuBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DHRastarUnlockWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHRastarUnlockWindow>();
        _window.OnChoose += choice => SendMessage(new DHRastarUnlockSelectMessage(choice));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHRastarUnlockMenuState unlock)
            _window?.UpdateState(unlock);
    }
}

public sealed class DHRastarUnlockWindow : DefaultWindow
{
    public event Action<DHRastarUnlockChoice>? OnChoose;
    private readonly BoxContainer _list = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly Label _points = new();

    public DHRastarUnlockWindow()
    {
        Title = Loc.GetString("dh-rastar-unlock-title");
        MinSize = new System.Numerics.Vector2(360, 420);
        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        root.AddChild(_points);
        root.AddChild(new ScrollContainer { VerticalExpand = true, Children = { _list } });
        Contents.AddChild(root);
    }

    public void UpdateState(DHRastarUnlockMenuState state)
    {
        _points.Text = Loc.GetString("dh-rastar-unlock-points", ("points", state.Points));
        _list.RemoveAllChildren();
        foreach (var choice in Enum.GetValues<DHRastarUnlockChoice>())
        {
            var flag = DHRastarUnlocks.Flag(choice);
            var cost = DHRastarUnlocks.UnlockCost(choice);
            var owned = DHRastarUnlocks.Has(state.Unlocks, flag);
            var gated = !DHRastarUnlocks.RequirementsMet(state.Unlocks, choice);
            var name = Loc.GetString($"dh-rastar-unlock-{choice.ToString().ToLowerInvariant()}");
            var label = owned
                ? Loc.GetString("dh-rastar-unlock-owned", ("name", name))
                : gated
                    ? Loc.GetString("dh-rastar-unlock-locked", ("name", name))
                    : Loc.GetString("dh-rastar-unlock-option", ("name", name), ("cost", cost));
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
            row.AddChild(new Label
            {
                Text = label,
                HorizontalExpand = true,
            });
            var button = new Button
            {
                Text = owned
                    ? Loc.GetString("dh-rastar-unlock-done-short")
                    : gated
                        ? Loc.GetString("dh-rastar-evolution-state-locked")
                        : Loc.GetString("dh-rastar-unlock-buy"),
                Disabled = owned || gated || state.Points < cost,
                ToolTip = gated ? Loc.GetString("dh-rastar-unlock-requires") : null,
            };
            var picked = choice;
            button.OnPressed += _ => OnChoose?.Invoke(picked);
            row.AddChild(button);
            _list.AddChild(row);
        }
    }
}

[UsedImplicitly]
public sealed class DHRastarGrowBodyMenuBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SimpleRadialMenu? _menu;
    private DHRastarGrowBodyMenuState? _state;

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<SimpleRadialMenu>();
        _menu.Track(Owner);
        Refresh();
        _menu.OpenOverMouseScreenPosition();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not DHRastarGrowBodyMenuState grow)
            return;
        _state = grow;
        Refresh();
    }

    private void Refresh()
    {
        if (_menu == null)
            return;

        _menu.SetButtons(GrowOptions.Select(option =>
            (RadialMenuOptionBase) new RadialMenuActionOption<DHRastarGrowChoice>(Select, option.Choice)
            {
                IconSpecifier = RadialMenuIconSpecifier.With(new EntProtoId(option.Prototype)),
                ToolTip = Tooltip(option.Choice, option.Tooltip),
                BackgroundColor = _state?.Unavailable.ContainsKey(option.Choice) == true
                    ? Color.FromHex("#753b3bcc")
                    : null,
                Order = option.Order,
            }));
    }

    private string Tooltip(DHRastarGrowChoice choice, string tooltip)
    {
        var status = _state == null
            ? Loc.GetString("dh-rastar-build-checking")
            : _state.Unavailable.TryGetValue(choice, out var error)
                ? Loc.GetString(error)
                : Loc.GetString("dh-rastar-build-available");
        return $"{Loc.GetString(tooltip)}\n{status}";
    }

    private void Select(DHRastarGrowChoice choice) => SendMessage(new DHRastarGrowBodySelectMessage(choice));

    private static readonly (DHRastarGrowChoice Choice, string Prototype, string Tooltip, int Order)[] GrowOptions =
    [
        (DHRastarGrowChoice.Ram, "DHRastarRam", "dh-rastar-grow-menu-ram", 0),
        (DHRastarGrowChoice.Hunter, "DHRastarHunter", "dh-rastar-grow-menu-hunter", 1),
        (DHRastarGrowChoice.Sprayer, "DHRastarSprayer", "dh-rastar-grow-menu-sprayer", 2),
        (DHRastarGrowChoice.Sporebearer, "DHRastarSporebearer", "dh-rastar-grow-menu-sporebearer", 3),
    ];
}

[UsedImplicitly]
public sealed class DHRastarWordBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DHRastarTextPromptWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHRastarTextPromptWindow>();
        _window.Title = Loc.GetString("dh-rastar-word-title");
        _window.OnSubmit += text => SendMessage(new DHRastarWordMessage(text));
    }
}

[UsedImplicitly]
public sealed class DHRastarWhisperBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DHRastarTextPromptWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHRastarTextPromptWindow>();
        _window.Title = Loc.GetString("dh-rastar-whisper-title");
        _window.OnSubmit += text => SendMessage(new DHRastarWhisperMessage(text));
    }
}

public sealed class DHRastarTextPromptWindow : DefaultWindow
{
    public event Action<string>? OnSubmit;
    private readonly LineEdit _input = new() { MinWidth = 320 };

    public DHRastarTextPromptWindow()
    {
        MinSize = new System.Numerics.Vector2(380, 120);
        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        root.AddChild(_input);
        var send = new Button { Text = Loc.GetString("dh-rastar-text-send") };
        send.OnPressed += _ => OnSubmit?.Invoke(_input.Text);
        _input.OnTextEntered += args => OnSubmit?.Invoke(args.Text);
        root.AddChild(send);
        Contents.AddChild(root);
    }
}
