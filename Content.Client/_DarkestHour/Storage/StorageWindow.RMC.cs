using Content.Shared._DarkestHour.Storage;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

// ReSharper disable CheckNamespace

namespace Content.Client.UserInterface.Systems.Storage.Controls;

/// <summary>
/// RMC/CMU storage chrome helpers.
/// Slot cell borders (WrapBorders) are intentionally disabled so FixedItemSize
/// boards read as a continuous ribbed strip/grid without boxed cells.
/// </summary>
public sealed partial class StorageWindow
{
    /// <summary>
    /// Previously drew 1px black hairlines between FixedItemSize cells (RMC port).
    /// Disabled to match the ideal CMU open-bag look without visible cell/grid lines.
    /// Hit targets and slot sizes are unchanged — only the separator chrome is omitted.
    /// </summary>
    private PanelContainer? WrapBorders(Control control, int? fixedSizeX, int x, int right)
    {
        return null;
    }

    private int? GetFixedSlotWidth()
    {
        return _entity.GetComponentOrNull<DHFixedItemSizeStorageComponent>(StorageEntity)?.Size.X;
    }
}
