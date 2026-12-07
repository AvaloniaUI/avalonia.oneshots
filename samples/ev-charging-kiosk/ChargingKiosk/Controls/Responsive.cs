using Avalonia;
using Avalonia.Controls;

namespace ChargingKiosk.Controls;

/// <summary>
/// The kiosk's breakpoints as inherited flags. The container queries in MainView are evaluated
/// once, on a single probe element, and their results flow down the tree through these
/// properties. Styles then select on a control's own flag, for example
/// <c>[(c|Responsive.Wide)=True]</c>.
/// A container query placed above the whole tree would instead give every control beneath it a
/// listener on the container's size events, and tearing a screen down would have to remove
/// thousands of them from one shared list.
/// </summary>
public sealed class Responsive
{
    /// <summary>At least 600 wide: tablets and up.</summary>
    public static readonly AttachedProperty<bool> RoomyProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Roomy", inherits: true);

    /// <summary>At least 1180 wide: big displays.</summary>
    public static readonly AttachedProperty<bool> BigProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Big", inherits: true);

    /// <summary>Big and at least 900 tall: room for the largest type.</summary>
    public static readonly AttachedProperty<bool> GrandProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Grand", inherits: true);

    /// <summary>Landscape: wider than tall, two columns side by side.</summary>
    public static readonly AttachedProperty<bool> WideProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Wide", inherits: true);

    private Responsive()
    {
    }

    public static bool GetRoomy(Control control) => control.GetValue(RoomyProperty);
    public static void SetRoomy(Control control, bool value) => control.SetValue(RoomyProperty, value);

    public static bool GetBig(Control control) => control.GetValue(BigProperty);
    public static void SetBig(Control control, bool value) => control.SetValue(BigProperty, value);

    public static bool GetGrand(Control control) => control.GetValue(GrandProperty);
    public static void SetGrand(Control control, bool value) => control.SetValue(GrandProperty, value);

    public static bool GetWide(Control control) => control.GetValue(WideProperty);
    public static void SetWide(Control control, bool value) => control.SetValue(WideProperty, value);
}
