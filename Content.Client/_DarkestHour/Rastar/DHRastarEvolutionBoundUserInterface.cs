using System.Linq;
using System.Numerics;
using Content.Shared._DarkestHour.Rastar;
using Content.Shared.Body;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Rastar;

public sealed class DHRastarEvolutionBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DHRastarEvolutionWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHRastarEvolutionWindow>();
        _window.SetOwner(Owner);
        _window.OnChoose += choice => SendMessage(new DHRastarEvolutionSelectMessage(choice));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHRastarEvolutionState evolution)
            _window?.UpdateState(evolution);
    }
}

internal sealed record EvolutionNode(string Key, string? Parent, DHRastarEvolutionStage? RequiredStage,
    DHRastarEvolutionChoice? Choice, DHRastarForm Form, DHRastarUpgrade Upgrade, int Column, float Row,
    bool Category = false);

internal enum EvolutionNodeStatus : byte
{
    Opened,
    Available,
    Locked,
    Blocked,
}

public sealed class DHRastarEvolutionWindow : DefaultWindow
{
    private static readonly EvolutionNode[] Nodes =
    [
        new("stricken", null, null, null, DHRastarForm.None, DHRastarUpgrade.None, 0, 3.5f),
        new("mature", "stricken", DHRastarEvolutionStage.Stricken, DHRastarEvolutionChoice.Mature, DHRastarForm.None, DHRastarUpgrade.None, 1, 3.5f),
        new("tier2", "mature", null, null, DHRastarForm.None, DHRastarUpgrade.None, 2, 3.5f, true),
        new("ram", "tier2", DHRastarEvolutionStage.Mature, DHRastarEvolutionChoice.Ram, DHRastarForm.Ram, DHRastarUpgrade.None, 3, 1.5f),
        new("hunter", "tier2", DHRastarEvolutionStage.Mature, DHRastarEvolutionChoice.Hunter, DHRastarForm.Hunter, DHRastarUpgrade.None, 3, 5.5f),
        new("tier3", "tier2", null, null, DHRastarForm.None, DHRastarUpgrade.None, 3, 3.5f, true),
        new("sprayer", "tier3", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Sprayer, DHRastarForm.Sprayer, DHRastarUpgrade.None, 4, 2.5f),
        new("sporebearer", "tier3", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Sporebearer, DHRastarForm.Sporebearer, DHRastarUpgrade.None, 4, 4.5f),
        new("brute", "ram", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Power, DHRastarForm.Ram, DHRastarUpgrade.Power, 4, 0),
        new("guardian", "ram", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Resilience, DHRastarForm.Ram, DHRastarUpgrade.Resilience, 4, 1),
        new("trapper", "hunter", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Power, DHRastarForm.Hunter, DHRastarUpgrade.Power, 4, 6),
        new("tracker", "hunter", DHRastarEvolutionStage.Specialized, DHRastarEvolutionChoice.Resilience, DHRastarForm.Hunter, DHRastarUpgrade.Resilience, 4, 7),
        new("artillery", "sprayer", DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Power, DHRastarForm.Sprayer, DHRastarUpgrade.Power, 5, 1.5f),
        new("poisoner", "sprayer", DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Resilience, DHRastarForm.Sprayer, DHRastarUpgrade.Resilience, 5, 2.5f),
        new("healer", "sporebearer", DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Power, DHRastarForm.Sporebearer, DHRastarUpgrade.Power, 5, 4.5f),
        new("gardener", "sporebearer", DHRastarEvolutionStage.TierThree, DHRastarEvolutionChoice.Resilience, DHRastarForm.Sporebearer, DHRastarUpgrade.Resilience, 5, 5.5f),
    ];

    public event Action<DHRastarEvolutionChoice>? OnChoose;

    private readonly Label _status = new();
    private readonly DHRastarEvolutionCanvas _canvas = new();
    private readonly BoxContainer _details = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
    private readonly BoxContainer _preview = new() { MinSize = new Vector2(120, 120) };
    private DHRastarEvolutionState? _state;
    private string? _selected;
    private string? _previewKey;
    private EntityUid _owner;

    public DHRastarEvolutionWindow()
    {
        Title = Loc.GetString("dh-rastar-evolution-title");
        MinSize = new Vector2(1050, 650);
        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        root.AddChild(_status);
        root.AddChild(new Label { Text = Loc.GetString("dh-rastar-evolution-requirement") });
        var split = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalExpand = true, SeparationOverride = 8 };
        var scroll = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(_canvas);
        split.AddChild(scroll);
        var side = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, MinWidth = 250, MaxWidth = 250, SeparationOverride = 4 };
        side.AddChild(_preview);
        var detailsScroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        detailsScroll.AddChild(_details);
        side.AddChild(detailsScroll);
        split.AddChild(side);
        root.AddChild(split);
        Contents.AddChild(root);
        _canvas.OnSelect += key => { _selected = key; Refresh(); };
    }

    public void SetOwner(EntityUid owner) => _owner = owner;

    public void UpdateState(DHRastarEvolutionState state)
    {
        _state = state;
        _status.Text = state.HasMind
            ? Loc.GetString("dh-rastar-evolution-status", ("tier", DHRastarEvolution.GetTier(state.Stage)), ("biomass", state.Biomass))
            : Loc.GetString("dh-rastar-evolution-no-mind", ("tier", DHRastarEvolution.GetTier(state.Stage)));
        _selected ??= state.Stage switch
        {
            DHRastarEvolutionStage.Stricken => "mature",
            DHRastarEvolutionStage.Mature => "tier2",
            DHRastarEvolutionStage.Specialized or DHRastarEvolutionStage.Upgraded => "tier3",
            DHRastarEvolutionStage.TierThree or DHRastarEvolutionStage.TierThreeUpgraded =>
                Nodes.FirstOrDefault(n => n.Form == state.Form && n.Upgrade == DHRastarUpgrade.None)?.Key ?? "tier3",
            _ => "mature",
        };
        Refresh();
    }

    private static EvolutionNodeStatus Status(EvolutionNode node, DHRastarEvolutionState state)
    {
        if (node.Key == "stricken")
            return EvolutionNodeStatus.Opened;

        if (node.Key == "mature" && state.Stage >= DHRastarEvolutionStage.Mature ||
            node.Key == "tier2" && state.Stage >= DHRastarEvolutionStage.Specialized ||
            node.Key == "tier3" && state.Stage >= DHRastarEvolutionStage.TierThree)
            return EvolutionNodeStatus.Opened;

        if (node.Category)
        {
            // T2/T3 bodies are grown by the Mind, not evolved at a processor.
            return EvolutionNodeStatus.Locked;
        }

        if (node.Upgrade == DHRastarUpgrade.None && node.Key == "mature" && state.Stage == DHRastarEvolutionStage.Stricken)
        {
            if (state.Evolving)
                return EvolutionNodeStatus.Locked;
            if (!DHRastarUnlocks.Has(state.Unlocks, DHRastarUnlockFlags.Mature) ||
                !DHRastarEvolution.TryGetCost(state.Stage, DHRastarEvolutionChoice.Mature, out var matureCost) ||
                state.Biomass < matureCost || !state.HasMind || !state.NearProcessor)
                return EvolutionNodeStatus.Locked;
            return EvolutionNodeStatus.Available;
        }

        // T2/T3 metamorphosis demoted — show as locked (Mind Grow Body).
        if (node.Upgrade == DHRastarUpgrade.None &&
            (node.Form is DHRastarForm.Ram or DHRastarForm.Hunter or DHRastarForm.Sprayer or DHRastarForm.Sporebearer) &&
            node.Choice is DHRastarEvolutionChoice.Ram or DHRastarEvolutionChoice.Hunter
                or DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer)
        {
            if (state.Stage >= DHRastarEvolutionStage.Specialized && state.Form == node.Form)
                return EvolutionNodeStatus.Opened;
            if (state.Stage >= DHRastarEvolutionStage.TierThree && state.PreviousForm == node.Form &&
                node.Form is DHRastarForm.Ram or DHRastarForm.Hunter)
                return EvolutionNodeStatus.Opened;
            return EvolutionNodeStatus.Locked;
        }

        if (node.Upgrade == DHRastarUpgrade.None &&
            node.Form is DHRastarForm.Ram or DHRastarForm.Hunter)
        {
            if (state.Stage >= DHRastarEvolutionStage.TierThree)
                return state.PreviousForm == node.Form ? EvolutionNodeStatus.Opened : EvolutionNodeStatus.Blocked;
            if (state.Stage >= DHRastarEvolutionStage.Specialized)
                return state.Form == node.Form ? EvolutionNodeStatus.Opened : EvolutionNodeStatus.Blocked;
        }
        else if (node.Upgrade == DHRastarUpgrade.None &&
                 node.Form is DHRastarForm.Sprayer or DHRastarForm.Sporebearer)
        {
            if (state.Stage >= DHRastarEvolutionStage.TierThree)
                return state.Form == node.Form ? EvolutionNodeStatus.Opened : EvolutionNodeStatus.Blocked;
        }

        if (node.Upgrade != DHRastarUpgrade.None)
        {
            var upgradedStage = node.RequiredStage == DHRastarEvolutionStage.TierThree
                ? DHRastarEvolutionStage.TierThreeUpgraded
                : DHRastarEvolutionStage.Upgraded;
            if (state.Stage == upgradedStage && state.Form == node.Form && state.Upgrade == node.Upgrade)
                return EvolutionNodeStatus.Opened;
            if (state.Stage == DHRastarEvolutionStage.Upgraded && node.RequiredStage == DHRastarEvolutionStage.TierThree ||
                state.Stage >= DHRastarEvolutionStage.TierThree && node.RequiredStage == DHRastarEvolutionStage.Specialized)
                return EvolutionNodeStatus.Blocked;
            var unlockFlag = node.Choice == DHRastarEvolutionChoice.Power
                ? DHRastarUnlockFlags.Power
                : DHRastarUnlockFlags.Resilience;
            if (state.Stage == node.RequiredStage && state.Form == node.Form &&
                state.HasMind && state.NearProcessor && !state.Evolving &&
                DHRastarUnlocks.Has(state.Unlocks, unlockFlag) &&
                DHRastarEvolution.TryGetCost(state.Stage, node.Choice!.Value, out var upgradeCost) &&
                state.Biomass >= upgradeCost)
                return EvolutionNodeStatus.Available;
        }

        if (node.RequiredStage == null)
            return EvolutionNodeStatus.Locked;

        if (node.Form != DHRastarForm.None && state.Stage >= DHRastarEvolutionStage.Specialized &&
            node.Upgrade == DHRastarUpgrade.None && state.Form != node.Form)
            return EvolutionNodeStatus.Blocked;

        return EvolutionNodeStatus.Locked;
    }

    private void Refresh()
    {
        if (_state is not { } state || _selected is not { } key)
            return;

        _canvas.SetNodes(Nodes, state, key, Status);
        var node = Nodes.First(n => n.Key == key);
        if (_previewKey != key)
        {
            _previewKey = key;
            _preview.RemoveAllChildren();
            if (node.Key == "mature")
                _preview.AddChild(new DHRastarMaturePreview(_owner) { HorizontalExpand = true, VerticalExpand = true });
            else if (node.Form != DHRastarForm.None)
            {
                var preview = new EntityPrototypeView { HorizontalExpand = true, VerticalExpand = true };
                preview.SetPrototype(node.Form switch
                {
                    DHRastarForm.Ram => "DHRastarRam",
                    DHRastarForm.Hunter => "DHRastarHunter",
                    DHRastarForm.Sprayer => "DHRastarSprayer",
                    DHRastarForm.Sporebearer => "DHRastarSporebearer",
                    _ => null,
                });
                _preview.AddChild(preview);
            }
        }

        _details.RemoveAllChildren();
        var status = Status(node, state);
        _details.AddChild(new Label { Text = Loc.GetString($"dh-rastar-evolution-{node.Key}"), FontColorOverride = DHRastarEvolutionCanvas.StatusColor(status), StyleClasses = { "LabelBig" } });
        var description = new RichTextLabel();
        description.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString($"dh-rastar-evolution-{node.Key}-desc")));
        _details.AddChild(description);
        _details.AddChild(new Label { Text = Loc.GetString($"dh-rastar-evolution-state-{status.ToString().ToLowerInvariant()}"), FontColorOverride = DHRastarEvolutionCanvas.StatusColor(status) });

        if (node.RequiredStage is not { } stage || node.Choice is not { } choice ||
            !DHRastarEvolution.TryGetCost(stage, choice, out var cost) || status is EvolutionNodeStatus.Opened or EvolutionNodeStatus.Blocked)
            return;

        if (state.Evolving)
        {
            _details.AddChild(new Label { Text = Loc.GetString("dh-rastar-evolution-in-progress") });
            return;
        }

        if (choice is DHRastarEvolutionChoice.Ram or DHRastarEvolutionChoice.Hunter
            or DHRastarEvolutionChoice.Sprayer or DHRastarEvolutionChoice.Sporebearer)
        {
            var growHint = new RichTextLabel();
            growHint.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("dh-rastar-evolution-grow-hint")));
            _details.AddChild(growHint);
            return;
        }

        if (stage == state.Stage)
        {
            var reason = !state.HasMind ? "dh-rastar-evolution-no-mind-short" :
                !state.NearProcessor ? "dh-rastar-evolve-no-processor" :
                choice == DHRastarEvolutionChoice.Mature &&
                !DHRastarUnlocks.Has(state.Unlocks, DHRastarUnlockFlags.Mature) ? "dh-rastar-evolution-unlock-mature" :
                choice == DHRastarEvolutionChoice.Power &&
                !DHRastarUnlocks.Has(state.Unlocks, DHRastarUnlockFlags.Power) ? "dh-rastar-evolution-unlock-power" :
                choice == DHRastarEvolutionChoice.Resilience &&
                !DHRastarUnlocks.Has(state.Unlocks, DHRastarUnlockFlags.Resilience) ? "dh-rastar-evolution-unlock-resilience" :
                state.Biomass < cost ? "dh-rastar-evolution-not-enough" : null;
            if (reason != null)
            {
                var reasonLabel = new RichTextLabel();
                reasonLabel.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString(reason)));
                _details.AddChild(reasonLabel);
            }
        }

        var button = new Button { Text = Loc.GetString("dh-rastar-evolution-choice", ("name", Loc.GetString($"dh-rastar-evolution-{node.Key}")), ("cost", cost)), Disabled = status != EvolutionNodeStatus.Available || state.Evolving };
        button.OnPressed += _ => OnChoose?.Invoke(choice);
        _details.AddChild(button);
    }
}

internal sealed class DHRastarEvolutionCanvas : LayoutContainer
{
    private const float CardWidth = 165;
    private const float CardHeight = 56;
    private const float GapX = 45;
    private const float GapY = 18;
    private readonly Dictionary<string, UIBox2> _boxes = new();
    private readonly Dictionary<string, EvolutionNodeStatus> _statuses = new();
    private IReadOnlyList<EvolutionNode> _nodes = [];
    public event Action<string>? OnSelect;

    public static Color StatusColor(EvolutionNodeStatus status) => status switch
    {
        EvolutionNodeStatus.Opened => Color.FromHex("#7fd890"),
        EvolutionNodeStatus.Available => Color.FromHex("#e8c35a"),
        EvolutionNodeStatus.Blocked => Color.FromHex("#a04848"),
        _ => Color.FromHex("#9a9a9a"),
    };

    public void SetNodes(IReadOnlyList<EvolutionNode> nodes, DHRastarEvolutionState state, string selected,
        Func<EvolutionNode, DHRastarEvolutionState, EvolutionNodeStatus> status)
    {
        _nodes = nodes;
        _boxes.Clear();
        _statuses.Clear();
        RemoveAllChildren();
        foreach (var node in nodes)
        {
            var position = new Vector2(10 + node.Column * (CardWidth + GapX), 10 + node.Row * (CardHeight + GapY));
            _boxes[node.Key] = UIBox2.FromDimensions(position, new Vector2(CardWidth, CardHeight));
            var nodeStatus = status(node, state);
            _statuses[node.Key] = nodeStatus;
            var color = StatusColor(nodeStatus);
            var button = new ContainerButton();
            var panel = new PanelContainer { PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color.WithAlpha(node.Key == selected ? 0.3f : 0.1f),
                BorderColor = color,
                BorderThickness = new Thickness(node.Key == selected ? 2 : 1),
            } };
            var text = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6, 3) };
            text.AddChild(new Label { Text = Loc.GetString($"dh-rastar-evolution-{node.Key}"), ClipText = true });
            text.AddChild(new Label { Text = Loc.GetString($"dh-rastar-evolution-state-{nodeStatus.ToString().ToLowerInvariant()}"), FontColorOverride = color, ClipText = true });
            panel.AddChild(text);
            button.AddChild(panel);
            button.OnPressed += _ => OnSelect?.Invoke(node.Key);
            AddChild(button);
            SetPosition(button, position);
            button.SetSize = new Vector2(CardWidth, CardHeight);
        }
        MinSize = new Vector2(6 * CardWidth + 5 * GapX + 20, 8 * CardHeight + 7 * GapY + 20);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        foreach (var node in _nodes)
        {
            if (node.Parent is not { } parent || !_boxes.TryGetValue(parent, out var from) || !_boxes.TryGetValue(node.Key, out var to))
                continue;
            var color = StatusColor(_statuses[parent]).WithAlpha(0.8f);
            var a = new Vector2(from.Right, from.Center.Y) * UIScale;
            var b = new Vector2(to.Left, to.Center.Y) * UIScale;
            var middle = (a.X + b.X) / 2;
            handle.DrawLine(a, new Vector2(middle, a.Y), color);
            handle.DrawLine(new Vector2(middle, a.Y), new Vector2(middle, b.Y), color);
            handle.DrawLine(new Vector2(middle, b.Y), b, color);
        }
    }
}

internal sealed class DHRastarMaturePreview(EntityUid owner) : SpriteView
{
    private EntityUid? _dummy;

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _dummy = EntMan.SpawnEntity("AppearanceHuman", MapCoordinates.Nullspace);
        var visual = EntMan.System<SharedVisualBodySystem>();
        if (!visual.TryGatherMarkingsData(owner, null, out var profiles, out _, out var markings) || profiles.Count == 0)
            visual.TryGatherMarkingsData(_dummy.Value, null, out profiles, out _, out markings);
        if (profiles != null)
            visual.ApplyProfiles(_dummy.Value, profiles.ToDictionary(pair => pair.Key,
                pair => pair.Value with { SkinColor = DHRastarEvolution.MatureSkin }));
        if (markings != null)
            visual.ApplyMarkings(_dummy.Value, markings);
        var bloom = EntMan.SpawnEntity("DHRastarBloom", MapCoordinates.Nullspace);
        if (!EntMan.System<InventorySystem>().TryEquip(_dummy.Value, bloom, "head", true, true))
            EntMan.DeleteEntity(bloom);
        EntMan.System<SpriteSystem>().ForceUpdate(_dummy.Value);
        SetEntity(_dummy);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        EntMan.TryQueueDeleteEntity(_dummy);
        _dummy = null;
    }
}
