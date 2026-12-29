using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// The place under a page's title where the open section's tabs go. Every page has one; the main window moves the
/// section's single row of tabs into whichever page is showing.
/// </summary>
public sealed class TabSlot : ContentControl
{
    public TabSlot()
    {
        Focusable = false;
        SetResourceReference(StyleProperty, "PageTabRow");
    }
}
