using System.Linq;
using System.Numerics;
using Content.Client._DarkestHour.UI;
using Content.Shared._DarkestHour.Supply;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._DarkestHour.Supply;

/// <summary>
/// Окно компьютера штаба (решение автора 2026-12-03): графическое древо командования. Ветки — полосы сверху вниз,
/// ступени — столбцы слева направо; линии — требования (пунктир — «хотя бы один из»). Цвет карточки — состояние:
/// открыт, доступен, нужны другие узлы, закрыт выбранной доктриной. Клик по карточке — подробности справа и кнопка
/// «Открыть». Собрано кодом, без XAML.
/// </summary>
public sealed partial class DHCommandTreeWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;

    public static readonly Color OpenedColor = Color.FromHex("#7fd890");
    public static readonly Color AvailableColor = Color.FromHex("#e8c35a");
    public static readonly Color LockedColor = Color.FromHex("#7a7a7a");
    public static readonly Color BlockedColor = Color.FromHex("#a04848");
    private static readonly Color BranchColor = Color.FromHex("#9fd6a0");
    private static readonly Color Dim = Color.FromHex("#9a9a9a");

    public event Action<string>? OnUnlock;

    private readonly Label _points = new();
    private readonly DHCommandTreeCanvas _canvas = new();
    private readonly BoxContainer _details = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 6,
        Margin = new Thickness(8),
    };

    private DHCommandTreeState? _state;
    private string? _selected;

    public DHCommandTreeWindow()
    {
        IoCManager.InjectDependencies(this);
        DHFonts.RegisterTerminal(this);
        Title = Loc.GetString("dh-command-tree-ui-title");
        MinSize = new Vector2(1180, 680);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
        };

        var top = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 14 };
        _points.HorizontalExpand = true;
        top.AddChild(_points);
        top.AddChild(Legend(OpenedColor, "dh-command-tree-ui-legend-opened"));
        top.AddChild(Legend(AvailableColor, "dh-command-tree-ui-legend-available"));
        top.AddChild(Legend(LockedColor, "dh-command-tree-ui-legend-locked"));
        top.AddChild(Legend(BlockedColor, "dh-command-tree-ui-legend-blocked"));
        root.AddChild(top);

        var split = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            VerticalExpand = true,
            SeparationOverride = 6,
        };

        var scroll = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(_canvas);
        split.AddChild(scroll);

        var side = new PanelContainer
        {
            MinWidth = 320,
            MaxWidth = 320,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#14181a"),
                BorderColor = Color.FromHex("#3a4a40"),
                BorderThickness = new Thickness(1),
            },
        };
        var sideScroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        sideScroll.AddChild(_details);
        side.AddChild(sideScroll);
        split.AddChild(side);

        root.AddChild(split);
        Contents.AddChild(root);

        _canvas.OnSelect += id =>
        {
            _selected = id;
            Refresh();
        };
    }

    private static Control Legend(Color color, string key)
    {
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        box.AddChild(new PanelContainer
        {
            MinSize = new Vector2(12, 12),
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = color },
        });
        box.AddChild(new Label { Text = Loc.GetString(key), FontColorOverride = Dim });
        return box;
    }

    public void UpdateState(DHCommandTreeState state)
    {
        _state = state;
        _points.Text = Loc.GetString("dh-command-tree-ui-points", ("points", state.Points), ("income", state.Income));
        Refresh();
    }

    private void Refresh()
    {
        if (_state is not { } state)
            return;

        _selected ??= state.Nodes.FirstOrDefault(n => n.State == DHCommandTreeNodeState.Available)?.Id;
        _canvas.SetNodes(state.Nodes, _selected);
        FillDetails(state);
    }

    private static Color StateColor(DHCommandTreeNodeState state)
    {
        return state switch
        {
            DHCommandTreeNodeState.Opened => OpenedColor,
            DHCommandTreeNodeState.Available => AvailableColor,
            DHCommandTreeNodeState.Blocked => BlockedColor,
            _ => LockedColor,
        };
    }

    private void FillDetails(DHCommandTreeState state)
    {
        _details.RemoveAllChildren();
        var node = state.Nodes.FirstOrDefault(n => n.Id == _selected);
        if (node == null)
        {
            _details.AddChild(new Label { Text = Loc.GetString("dh-command-tree-ui-select"), FontColorOverride = Dim });
            return;
        }

        _details.AddChild(new Label
        {
            Text = Loc.GetString(node.Name),
            StyleClasses = { "LabelBig" },
            FontColorOverride = StateColor(node.State),
        });
        _details.AddChild(new Label
        {
            Text = Loc.GetString(node.Doctrine ? "dh-command-tree-ui-where-doctrine" : "dh-command-tree-ui-where",
                ("branch", Loc.GetString(node.Branch)), ("tier", node.Tier)),
            FontColorOverride = Dim,
        });

        if (node.Description is { } description)
            AddText(Loc.GetString(description), Color.White);

        var effects = Effects(node);
        if (effects.Count > 0)
        {
            _details.AddChild(new Label { Text = Loc.GetString("dh-command-tree-ui-effects"), FontColorOverride = BranchColor });
            foreach (var effect in effects)
            {
                AddText("• " + effect, Color.FromHex("#d8d8d8"));
            }
        }

        if (node.Requires.Count > 0)
        {
            AddText(Loc.GetString("dh-command-tree-ui-requires",
                ("nodes", string.Join(", ", node.Requires.Select(r => Loc.GetString(r))))), Dim);
        }

        if (node.RequiresAny.Count > 0)
        {
            AddText(Loc.GetString("dh-command-tree-ui-requires-any",
                ("nodes", string.Join(", ", node.RequiresAny.Select(r => Loc.GetString(r))))), Dim);
        }

        if (node.Doctrine)
            AddText(Loc.GetString("dh-command-tree-ui-doctrine-note"), AvailableColor);

        switch (node.State)
        {
            case DHCommandTreeNodeState.Opened:
                _details.AddChild(new Label { Text = Loc.GetString("dh-command-tree-ui-opened"), FontColorOverride = OpenedColor });
                break;
            case DHCommandTreeNodeState.Blocked:
                _details.AddChild(new Label { Text = Loc.GetString("dh-command-tree-ui-blocked"), FontColorOverride = BlockedColor });
                break;
            default:
                var id = node.Id;
                var button = new Button
                {
                    Text = Loc.GetString("dh-command-tree-ui-open", ("cost", node.Cost)),
                    Disabled = node.State != DHCommandTreeNodeState.Available || node.Cost > state.Points,
                    MinHeight = 32,
                };
                button.OnPressed += _ => OnUnlock?.Invoke(id);
                _details.AddChild(button);
                break;
        }
    }

    private void AddText(string text, Color color)
    {
        var message = new FormattedMessage();
        message.PushColor(color);
        message.AddText(text);
        message.Pop();
        var label = new RichTextLabel();
        label.SetMessage(message);
        _details.AddChild(label);
    }

    private string EntityName(string proto)
    {
        return _proto.TryIndex<EntityPrototype>(proto, out var entity) ? entity.Name : proto;
    }

    /// <summary>Что даёт узел — строками.</summary>
    private List<string> Effects(DHCommandTreeNodeRow node)
    {
        var effects = new List<string>();
        if (node.Unlocks.Count > 0)
        {
            effects.Add(Loc.GetString("dh-command-tree-ui-unlocks",
                ("items", string.Join(", ", node.Unlocks.Select(EntityName)))));
        }

        if (node.Equipment.Count > 0)
        {
            effects.Add(Loc.GetString("dh-command-tree-ui-equipment",
                ("items", string.Join(", ", node.Equipment.Select(EntityName)))));
        }

        if (node.Hardpoints.Count > 0)
        {
            effects.Add(Loc.GetString("dh-command-tree-ui-hardpoints",
                ("items", string.Join(", ", node.Hardpoints.Select(EntityName)))));
        }

        if (node.IncomeBonus > 0f)
            effects.Add(Loc.GetString("dh-command-tree-ui-income", ("percent", (int) MathF.Round(node.IncomeBonus * 100))));

        if (node.MaxBonus > 0f)
            effects.Add(Loc.GetString("dh-command-tree-ui-max", ("percent", (int) MathF.Round(node.MaxBonus * 100))));

        if (node.ElevatorTime < 1f)
        {
            effects.Add(Loc.GetString("dh-command-tree-ui-elevator",
                ("percent", (int) MathF.Round((1f - node.ElevatorTime) * 100))));
        }

        if (node.Discount > 0f)
        {
            var percent = (int) MathF.Round(node.Discount * 100);
            effects.Add(node.DiscountCategory is { } category
                ? Loc.GetString("dh-command-tree-ui-discount", ("percent", percent), ("category", Loc.GetString(category)))
                : Loc.GetString("dh-command-tree-ui-discount-all", ("percent", percent)));
        }

        return effects;
    }
}

/// <summary>Полотно древа: карточки узлов по веткам и ступеням и линии требований между ними.</summary>
public sealed class DHCommandTreeCanvas : LayoutContainer
{
    private const float LabelWidth = 150f;
    private const float CardWidth = 200f;
    private const float CardHeight = 58f;
    private const float ColumnGap = 56f;
    private const float RowGap = 10f;
    private const float BranchGap = 22f;
    private const float Pad = 10f;

    public event Action<string>? OnSelect;

    /// <summary>Прямоугольник карточки каждого узла (в виртуальных единицах окна).</summary>
    private readonly Dictionary<string, UIBox2> _boxes = new();
    private List<DHCommandTreeNodeRow> _nodes = new();

    public void SetNodes(List<DHCommandTreeNodeRow> nodes, string? selected)
    {
        _nodes = nodes;
        _boxes.Clear();
        RemoveAllChildren();

        var maxTier = nodes.Count == 0 ? 1 : nodes.Max(n => n.Tier);
        var y = Pad;
        foreach (var branch in nodes.Select(n => n.Branch).Distinct())
        {
            var inBranch = nodes.Where(n => n.Branch == branch).ToList();

            // Строки ветки: явный Slot, иначе по порядку внутри ступени.
            var rows = new Dictionary<string, int>();
            foreach (var tier in inBranch.GroupBy(n => n.Tier))
            {
                var used = new HashSet<int>();
                foreach (var node in tier.OrderBy(n => n.Slot))
                {
                    var row = node.Slot;
                    while (!used.Add(row))
                    {
                        row++;
                    }

                    rows[node.Id] = row;
                }
            }

            var rowCount = rows.Count == 0 ? 1 : rows.Values.Max() + 1;
            var height = rowCount * CardHeight + (rowCount - 1) * RowGap;

            var label = new Label
            {
                Text = Loc.GetString(branch),
                FontColorOverride = Color.FromHex("#9fd6a0"),
                StyleClasses = { "LabelBig" },
                MaxWidth = LabelWidth - 10,
            };
            AddChild(label);
            SetPosition(label, new Vector2(Pad, y + height / 2f - 12f));

            foreach (var node in inBranch)
            {
                var x = Pad + LabelWidth + (node.Tier - 1) * (CardWidth + ColumnGap);
                var top = y + rows[node.Id] * (CardHeight + RowGap);
                var box = UIBox2.FromDimensions(new Vector2(x, top), new Vector2(CardWidth, CardHeight));
                _boxes[node.Id] = box;

                var card = Card(node, node.Id == selected);
                AddChild(card);
                SetPosition(card, box.TopLeft);
                card.SetSize = box.Size;
            }

            y += height + BranchGap;
        }

        MinSize = new Vector2(Pad * 2 + LabelWidth + maxTier * CardWidth + (maxTier - 1) * ColumnGap, y + Pad);
    }

    private Control Card(DHCommandTreeNodeRow node, bool selected)
    {
        var color = node.State switch
        {
            DHCommandTreeNodeState.Opened => DHCommandTreeWindow.OpenedColor,
            DHCommandTreeNodeState.Available => DHCommandTreeWindow.AvailableColor,
            DHCommandTreeNodeState.Blocked => DHCommandTreeWindow.BlockedColor,
            _ => DHCommandTreeWindow.LockedColor,
        };

        var button = new ContainerButton { ToggleMode = false };
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color.WithAlpha(selected ? 0.3f : node.State == DHCommandTreeNodeState.Opened ? 0.18f : 0.08f),
                BorderColor = color.WithAlpha(selected ? 1f : 0.75f),
                BorderThickness = new Thickness(selected ? 2 : 1),
            },
        };

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(8, 4) };
        box.AddChild(new Label
        {
            Text = (node.Doctrine ? "» " : string.Empty) + Loc.GetString(node.Name),
            FontColorOverride = node.State == DHCommandTreeNodeState.Locked ? Color.FromHex("#b0b0b0") : Color.White,
            ClipText = true,
        });
        box.AddChild(new Label
        {
            Text = node.State == DHCommandTreeNodeState.Opened
                ? Loc.GetString("dh-command-tree-ui-opened")
                : node.State == DHCommandTreeNodeState.Blocked
                    ? Loc.GetString("dh-command-tree-ui-legend-blocked")
                    : Loc.GetString("dh-command-tree-ui-cost", ("cost", node.Cost)),
            FontColorOverride = color,
        });
        panel.AddChild(box);
        button.AddChild(panel);

        var id = node.Id;
        button.OnPressed += _ => OnSelect?.Invoke(id);
        return button;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        foreach (var node in _nodes)
        {
            if (!_boxes.TryGetValue(node.Id, out var to))
                continue;

            foreach (var required in node.RequiresIds)
            {
                DrawLink(handle, required, to, false);
            }

            foreach (var required in node.RequiresAnyIds)
            {
                DrawLink(handle, required, to, true);
            }
        }
    }

    private void DrawLink(DrawingHandleScreen handle, string fromId, UIBox2 to, bool dashed)
    {
        if (!_boxes.TryGetValue(fromId, out var from))
            return;

        var opened = _nodes.FirstOrDefault(n => n.Id == fromId)?.State == DHCommandTreeNodeState.Opened;
        var color = (opened ? DHCommandTreeWindow.OpenedColor : DHCommandTreeWindow.LockedColor).WithAlpha(0.8f);

        // Из правого края требования в левый край узла, ломаной через середину промежутка.
        var a = new Vector2(from.Right, from.Center.Y) * UIScale;
        var b = new Vector2(to.Left, to.Center.Y) * UIScale;
        if (to.Left <= from.Right)
        {
            // Тот же столбец (вершина над узлом другой ветки) — из нижнего края в верхний.
            a = new Vector2(from.Center.X, from.Bottom) * UIScale;
            b = new Vector2(to.Center.X, to.Top) * UIScale;
            Segment(handle, a, b, color, dashed);
            return;
        }

        var midX = b.X - ColumnGap * 0.5f * UIScale;
        Segment(handle, a, new Vector2(midX, a.Y), color, dashed);
        Segment(handle, new Vector2(midX, a.Y), new Vector2(midX, b.Y), color, dashed);
        Segment(handle, new Vector2(midX, b.Y), b, color, dashed);
    }

    private static void Segment(DrawingHandleScreen handle, Vector2 a, Vector2 b, Color color, bool dashed)
    {
        if (!dashed)
        {
            handle.DrawLine(a, b, color);
            return;
        }

        var length = Vector2.Distance(a, b);
        if (length < 0.5f)
            return;

        var dir = (b - a) / length;
        for (var t = 0f; t < length; t += 10f)
        {
            handle.DrawLine(a + dir * t, a + dir * MathF.Min(t + 5f, length), color);
        }
    }
}
