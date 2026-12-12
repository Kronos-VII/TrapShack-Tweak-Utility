using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// The place under a page's title where the open section's tabs go. Every page has one; the main window moves the
/// section's single row of tabs into whichever page is showing. When there isn't room, the tabs drop their counts.
/// </summary>
public sealed class TabSlot : ContentControl
{
    public TabSlot()
    {
        Focusable = false;
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    double _full;   // how wide the tabs are with their counts

    protected override void OnContentChanged(object was, object now)
    {
        base.OnContentChanged(was, now);
        _full = 0;
        NavBadge.SetCompact(this, false);
    }

    protected override Size MeasureOverride(Size room)
    {
        // the counts only go or come back when the room really changes, so the layout always settles
        if (NavBadge.GetCompact(this) && _full > room.Width) return base.MeasureOverride(room);
        NavBadge.SetCompact(this, false);
        var full = base.MeasureOverride(new Size(double.PositiveInfinity, room.Height));
        _full = full.Width;
        if (_full <= room.Width) return full;
        NavBadge.SetCompact(this, true);
        return base.MeasureOverride(room);
    }
}
