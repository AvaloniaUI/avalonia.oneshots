using Avalonia;
using Avalonia.Controls;

namespace LinneaDental.Controls;

/// <summary>
/// The shell's breakpoints as inherited flags. The container queries themselves live on one small probe
/// element in MainView; the stage beside it copies the probe's flags, and every control below inherits them,
/// so a style anywhere can select on its own value: <c>Border#Side[(c|Responsive.Compact)=True]</c>.
/// </summary>
public sealed class Responsive
{
    private Responsive()
    {
    }

    /// <summary>At most 1400 px: the patient header folds its details away.</summary>
    public static readonly AttachedProperty<bool> MediumProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Medium", typeof(Responsive), false, inherits: true);

    /// <summary>At most 1080 px: side panels stack under the main area and the page scrolls.</summary>
    public static readonly AttachedProperty<bool> CompactProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Compact", typeof(Responsive), false, inherits: true);

    /// <summary>At most 860 px: wide drawings show half at a time.</summary>
    public static readonly AttachedProperty<bool> SlimProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Slim", typeof(Responsive), false, inherits: true);

    /// <summary>At most 720 px: a phone-sized layout.</summary>
    public static readonly AttachedProperty<bool> NarrowProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Narrow", typeof(Responsive), false, inherits: true);

    public static bool GetMedium(Control control) => control.GetValue(MediumProperty);

    public static void SetMedium(Control control, bool value) => control.SetValue(MediumProperty, value);

    public static bool GetCompact(Control control) => control.GetValue(CompactProperty);

    public static void SetCompact(Control control, bool value) => control.SetValue(CompactProperty, value);

    public static bool GetSlim(Control control) => control.GetValue(SlimProperty);

    public static void SetSlim(Control control, bool value) => control.SetValue(SlimProperty, value);

    public static bool GetNarrow(Control control) => control.GetValue(NarrowProperty);

    public static void SetNarrow(Control control, bool value) => control.SetValue(NarrowProperty, value);
}
