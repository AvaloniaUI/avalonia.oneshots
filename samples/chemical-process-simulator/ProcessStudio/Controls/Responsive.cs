using Avalonia;
using Avalonia.Controls;

namespace ProcessStudio.Controls;

/// <summary>
/// Breakpoint flags. Container queries set them on one zero-size probe element in <c>MainView</c>; the shell copies
/// them and every control below inherits the value, so ordinary styles can select on it.
/// </summary>
public sealed class Responsive
{
    /// <summary>Narrower than 1180: the inspector becomes a drawer over the drawing.</summary>
    public static readonly AttachedProperty<bool> MediumProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Medium", inherits: true);

    /// <summary>Narrower than 760: one column, compact header and a bottom-sheet inspector.</summary>
    public static readonly AttachedProperty<bool> NarrowProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Narrow", inherits: true);

    private Responsive()
    {
    }

    public static bool GetMedium(Control control) => control.GetValue(MediumProperty);
    public static void SetMedium(Control control, bool value) => control.SetValue(MediumProperty, value);
    public static bool GetNarrow(Control control) => control.GetValue(NarrowProperty);
    public static void SetNarrow(Control control, bool value) => control.SetValue(NarrowProperty, value);
}
