using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// The place at the left of a page where the open section's list of pages goes. Every page has one; the main window moves the
/// section's single list into whichever page is showing.
/// </summary>
public sealed class TabSlot : ContentControl
{
    public TabSlot()
    {
        Focusable = false;
        SetResourceReference(StyleProperty, "SideList");
    }
}
