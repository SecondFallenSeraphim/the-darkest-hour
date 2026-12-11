using System.Numerics;
using Content.Shared._DarkestHour.Distress;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.Distress;

/// <summary>
/// Компьютер задач Экспедиционного Корпуса ОНК: список заданий с прогрессом, статусом и наградой ОК.
/// </summary>
[UsedImplicitly]
public sealed class DHExpeditionObjectivesBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DHExpeditionObjectivesWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHExpeditionObjectivesWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHExpeditionObjectivesState objectives)
            _window?.UpdateState(objectives);
    }
}

public sealed class DHExpeditionObjectivesWindow : DefaultWindow
{
    private static readonly Color Dim = Color.FromHex("#8a9098");
    private static readonly Color Accent = Color.FromHex("#5fb0ff");
    private static readonly Color Ok = Color.FromHex("#7fdc6f");
    private static readonly Color Warn = Color.FromHex("#e8a24a");
    private static readonly Color Money = Color.FromHex("#c9a35a");

    private readonly Label _points = new() { FontColorOverride = Money };
    private readonly Label _progress = new() { FontColorOverride = Dim };
    private readonly BoxContainer _list = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 8,
    };

    public DHExpeditionObjectivesWindow()
    {
        Title = Loc.GetString("dh-expedition-objectives-title");
        MinSize = new Vector2(560, 420);
        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(12),
        };
        root.AddChild(new Label
        {
            Text = Loc.GetString("dh-expedition-objectives-subtitle"),
            FontColorOverride = Dim,
        });
        root.AddChild(_points);
        root.AddChild(_progress);
        root.AddChild(new Label
        {
            Text = Loc.GetString("dh-expedition-objectives-list"),
            FontColorOverride = Accent,
        });
        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_list);
        root.AddChild(scroll);
        Contents.AddChild(root);
    }

    public void UpdateState(DHExpeditionObjectivesState state)
    {
        _points.Text = state.Points is { } points
            ? Loc.GetString("dh-expedition-objectives-balance", ("points", points))
            : Loc.GetString("dh-expedition-points-unavailable");

        var done = (state.Recon ? 1 : 0) + (state.Node ? 1 : 0) + (state.Landing ? 1 : 0) + (state.Core ? 1 : 0);
        _progress.Text = Loc.GetString("dh-expedition-objectives-progress", ("done", done), ("total", 4));

        _list.RemoveAllChildren();
        _list.AddChild(ObjectiveCard(
            "dh-expedition-objective-recon",
            "dh-expedition-objective-recon-desc",
            state.Recon,
            state.ReconReward,
            Loc.GetString("dh-expedition-objective-pending")));
        _list.AddChild(ObjectiveCard(
            "dh-expedition-objective-node",
            "dh-expedition-objective-node-desc",
            state.Node,
            state.NodeReward,
            Loc.GetString(state.NodeKnown
                ? "dh-expedition-objective-node-known"
                : "dh-expedition-objective-search")));
        var landingStatus = state.Holding
            ? Loc.GetString("dh-expedition-objective-holding", ("seconds", state.HoldSeconds))
            : Loc.GetString("dh-expedition-objective-pending");
        _list.AddChild(ObjectiveCard(
            "dh-expedition-objective-landing",
            "dh-expedition-objective-landing-desc",
            state.Landing,
            state.LandingReward,
            landingStatus));
        _list.AddChild(ObjectiveCard(
            "dh-expedition-objective-core",
            "dh-expedition-objective-core-desc",
            state.Core,
            state.CoreReward,
            Loc.GetString(state.CoreKnown
                ? "dh-expedition-objective-core-known"
                : "dh-expedition-objective-search")));
    }

    private static Control ObjectiveCard(string name, string desc, bool completed, int reward, string status)
    {
        var panel = new PanelContainer();
        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Margin = new Thickness(8, 6),
        };
        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        header.AddChild(new Label
        {
            Text = Loc.GetString(name),
            FontColorOverride = completed ? Ok : Accent,
            HorizontalExpand = true,
        });
        header.AddChild(new Label
        {
            Text = completed
                ? Loc.GetString("dh-expedition-objective-complete")
                : status,
            FontColorOverride = completed ? Ok : Warn,
        });
        box.AddChild(header);
        box.AddChild(new Label
        {
            Text = Loc.GetString(desc),
            FontColorOverride = Dim,
            HorizontalExpand = true,
        });
        box.AddChild(new Label
        {
            Text = Loc.GetString("dh-expedition-objective-reward", ("reward", reward)),
            FontColorOverride = Money,
        });
        panel.AddChild(box);
        return panel;
    }
}
