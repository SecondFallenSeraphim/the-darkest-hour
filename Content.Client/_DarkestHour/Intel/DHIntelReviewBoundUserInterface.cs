using System.Linq;
using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Intel;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._DarkestHour.Intel;

/// <summary>Каталог найденных разведданных (CMU/RMC View Intel): вкладки документов / ключей / паролей.</summary>
[UsedImplicitly]
public sealed class DHIntelReviewBoundUserInterface : BoundUserInterface
{
    private DHIntelReviewWindow? _window;

    public DHIntelReviewBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DHIntelReviewWindow>();
        _window.OnRefresh += () => SendMessage(new DHIntelReviewRefreshMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DHIntelReviewState review)
            _window?.UpdateState(review);
    }
}

public sealed class DHIntelReviewWindow : DefaultWindow
{
    public event Action? OnRefresh;

    private readonly TabContainer _tabs = new() { VerticalExpand = true };
    private readonly Label _empty = new() { FontColorOverride = Color.Gray };
    private List<DHIntelClueEntry> _clues = new();

    private readonly BoxContainer _documents = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly BoxContainer _diskKeys = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly BoxContainer _passwords = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
    private readonly BoxContainer _research = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };

    public DHIntelReviewWindow()
    {
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-intel-review-ui-title");
        MinSize = new Vector2(480, 360);

        var refresh = new Button { Text = Loc.GetString("dh-intel-review-ui-refresh") };
        refresh.OnPressed += _ => OnRefresh?.Invoke();

        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        top.AddChild(_empty);
        top.AddChild(new Control { HorizontalExpand = true });
        top.AddChild(refresh);

        AddScrollTab(_documents, "dh-intel-review-tab-documents");
        AddScrollTab(_diskKeys, "dh-intel-review-tab-disks");
        AddScrollTab(_passwords, "dh-intel-review-tab-passwords");
        AddScrollTab(_research, "dh-intel-review-tab-research");

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };
        root.AddChild(top);
        root.AddChild(_tabs);
        Contents.AddChild(root);
    }

    private void AddScrollTab(BoxContainer list, string titleLoc)
    {
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VScrollEnabled = true,
            VerticalExpand = true,
            Children = { list },
        };
        TabContainer.SetTabTitle(scroll, Loc.GetString(titleLoc));
        _tabs.AddChild(scroll);
    }

    public void UpdateState(DHIntelReviewState state)
    {
        _clues = state.Clues;
        Rebuild();
    }

    private void Rebuild()
    {
        Fill(_documents, DHIntelClueKind.Document);
        Fill(_diskKeys, DHIntelClueKind.DiskKey);
        Fill(_passwords, DHIntelClueKind.TerminalPassword);
        Fill(_research, DHIntelClueKind.Research);
        _empty.Text = Loc.GetString("dh-intel-review-ui-count", ("count", _clues.Count));
    }

    private void Fill(BoxContainer list, DHIntelClueKind kind)
    {
        list.RemoveAllChildren();
        var entries = _clues
            .Where(c => c.Kind == kind)
            .OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (entries.Count == 0)
        {
            list.AddChild(new Label
            {
                Text = Loc.GetString("dh-intel-review-ui-empty-tab"),
                FontColorOverride = Color.Gray,
            });
            return;
        }

        var alt = false;
        foreach (var entry in entries)
        {
            var text = string.IsNullOrEmpty(entry.Code)
                ? Loc.GetString("dh-intel-review-row-no-code", ("title", entry.Title), ("source", entry.Source))
                : Loc.GetString("dh-intel-review-row",
                    ("title", entry.Title),
                    ("code", entry.Code),
                    ("source", entry.Source));

            var row = new PanelContainer { HorizontalExpand = true };
            row.PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = alt ? Color.FromHex("#232328") : Color.FromHex("#2A2A30"),
            };
            row.AddChild(new RichTextLabel
            {
                Text = text,
                Margin = new Thickness(4, 2),
            });
            list.AddChild(row);
            alt = !alt;
        }
    }
}
