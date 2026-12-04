using System;
using Avalonia.Controls;

namespace FlightDispatch.Controls;

/// <summary>
/// A list box for chips and segmented toggles. A list box asks to be scrolled into view whenever
/// its selection changes; here that request stops at the list, so picking a chip (or the initial
/// selection on load) never scrolls the page.
/// </summary>
public class ChipList : ListBox
{
    public ChipList()
    {
        AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled = true);
    }

    protected override Type StyleKeyOverride => typeof(ListBox);
}
