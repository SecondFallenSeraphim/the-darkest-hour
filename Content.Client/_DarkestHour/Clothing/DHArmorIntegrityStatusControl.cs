using Content.Client.Items.UI;
using Content.Client.Message;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._DarkestHour.Clothing.ModularArmor;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._DarkestHour.Clothing;

/// <summary>
/// Hand ItemStatus: integrity % strip + lodged-bullet count for vest plates and modular plates.
/// </summary>
public sealed class DHArmorIntegrityStatusControl : PollingItemStatusControl<DHArmorIntegrityStatusControl.Data>
{
    private readonly EntityUid _uid;
    private readonly IEntityManager _entities;
    private readonly RichTextLabel _label;
    private readonly SegmentedBarChart _bar;

    private static readonly Color IntactColor = Color.FromHex("#4CAF50");
    private static readonly Color WornColor = Color.FromHex("#FF9800");
    private static readonly Color CriticalColor = Color.FromHex("#F44336");
    private static readonly Color EmptyColor = Color.FromHex("#424242");

    public DHArmorIntegrityStatusControl(EntityUid uid, IEntityManager entities)
    {
        _uid = uid;
        _entities = entities;

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
        };

        _bar = new SegmentedBarChart
        {
            HorizontalExpand = true,
            MinHeight = 12,
            Capacity = 1f,
            ShowRuler = false,
            ShowBackground = true,
        };
        _label = new RichTextLabel { StyleClasses = { StyleClass.ItemStatus } };

        box.AddChild(_bar);
        box.AddChild(_label);
        AddChild(box);
    }

    protected override Data PollData()
    {
        if (_entities.TryGetComponent(_uid, out DHArmorPlateComponent? plate))
        {
            return new Data(
                plate.Integrity / MathF.Max(1f, plate.MaxIntegrity),
                plate.Broken,
                plate.StuckBullets);
        }

        if (_entities.TryGetComponent(_uid, out DHArmorModuleComponent? module) &&
            !DHModularArmor.IsSpecial(module.Slot))
        {
            return new Data(
                module.Integrity / MathF.Max(1f, module.MaxIntegrity),
                module.Broken,
                module.StuckBullets);
        }

        return default;
    }

    protected override void Update(in Data data)
    {
        if (data.Fraction < 0f)
        {
            Visible = false;
            return;
        }

        Visible = true;
        var fraction = Math.Clamp(data.Fraction, 0f, 1f);
        var percent = (int) MathF.Round(fraction * 100f);
        var fill = data.Broken ? CriticalColor : fraction switch
        {
            < 0.35f => CriticalColor,
            < 0.7f => WornColor,
            _ => IntactColor,
        };

        _bar.Clear();
        if (fraction > 0f)
            _bar.SetEntry("integrity", fraction, fill);
        if (fraction < 1f)
            _bar.SetEntry("empty", 1f - fraction, EmptyColor);

        var markup = data.Broken
            ? Loc.GetString("dh-armor-status-broken")
            : Loc.GetString("dh-armor-status-integrity", ("percent", percent));

        if (data.StuckBullets > 0)
        {
            markup += "\n" + Loc.GetString("dh-armor-status-stuck", ("count", data.StuckBullets));
        }

        _label.SetMarkup(markup);
    }

    public readonly record struct Data(float Fraction, bool Broken, int StuckBullets)
    {
        public Data() : this(-1f, false, 0)
        {
        }
    }
}
