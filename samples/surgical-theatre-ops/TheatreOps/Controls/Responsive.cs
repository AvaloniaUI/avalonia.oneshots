using Avalonia;
using Avalonia.Controls;

namespace TheatreOps.Controls;

/// <summary>
/// Inherited layout flags. Container-query styles on a zero-size probe set these; the main
/// view copies them into the view model so templates and code can react to the width.
/// </summary>
public sealed class Responsive : AvaloniaObject
{
    public static readonly AttachedProperty<bool> NarrowProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Narrow", inherits: true);

    public static readonly AttachedProperty<bool> CompactProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Compact", inherits: true);

    public static bool GetNarrow(Control c) => c.GetValue(NarrowProperty);
    public static void SetNarrow(Control c, bool v) => c.SetValue(NarrowProperty, v);
    public static bool GetCompact(Control c) => c.GetValue(CompactProperty);
    public static void SetCompact(Control c, bool v) => c.SetValue(CompactProperty, v);
}
