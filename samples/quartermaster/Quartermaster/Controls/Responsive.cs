using Avalonia;
using Avalonia.Controls;

namespace Quartermaster.Controls;

/// <summary>
/// Breakpoint flags for the whole view. The container queries run on one probe element in MainView and set
/// AtWide and AtMid there; the shell copies them into the inherited Wide and Mid, so every control can react
/// to its own copy without subscribing to the container's size events.
/// </summary>
public static class Responsive
{
    /// <summary>True from 900 px: two-pane layouts.</summary>
    public static readonly AttachedProperty<bool> WideProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Wide", typeof(Responsive), false, inherits: true);

    /// <summary>True from 620 px: secondary columns and labels appear.</summary>
    public static readonly AttachedProperty<bool> MidProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Mid", typeof(Responsive), false, inherits: true);

    /// <summary>
    /// What the probe's container queries set. These do not inherit: the shell copies them into Wide and Mid, and
    /// if the probe wrote the inherited flags itself it would read its own value back from the shell and latch on.
    /// </summary>
    public static readonly AttachedProperty<bool> AtWideProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("AtWide", typeof(Responsive));
    public static readonly AttachedProperty<bool> AtMidProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("AtMid", typeof(Responsive));

    /// <summary>Shows the control only at one size class: wide, mid, narrow (under 900) or tiny (under 620).</summary>
    public static readonly AttachedProperty<string?> OnlyProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Only", typeof(Responsive));

    /// <summary>A fixed height used while the layout is stacked; released when panes sit side by side.</summary>
    public static readonly AttachedProperty<double> NarrowHeightProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("NarrowHeight", typeof(Responsive), double.NaN);

    /// <summary>A height cap used while the layout is stacked.</summary>
    public static readonly AttachedProperty<double> NarrowMaxHeightProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("NarrowMaxHeight", typeof(Responsive), double.NaN);

    static Responsive()
    {
        WideProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        MidProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        OnlyProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        NarrowHeightProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        NarrowMaxHeightProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
    }

    public static bool GetAtWide(Control c) => c.GetValue(AtWideProperty);
    public static void SetAtWide(Control c, bool value) => c.SetValue(AtWideProperty, value);
    public static bool GetAtMid(Control c) => c.GetValue(AtMidProperty);
    public static void SetAtMid(Control c, bool value) => c.SetValue(AtMidProperty, value);
    public static bool GetWide(Control c) => c.GetValue(WideProperty);
    public static void SetWide(Control c, bool value) => c.SetValue(WideProperty, value);
    public static bool GetMid(Control c) => c.GetValue(MidProperty);
    public static void SetMid(Control c, bool value) => c.SetValue(MidProperty, value);
    public static string? GetOnly(Control c) => c.GetValue(OnlyProperty);
    public static void SetOnly(Control c, string? value) => c.SetValue(OnlyProperty, value);
    public static double GetNarrowHeight(Control c) => c.GetValue(NarrowHeightProperty);
    public static void SetNarrowHeight(Control c, double value) => c.SetValue(NarrowHeightProperty, value);
    public static double GetNarrowMaxHeight(Control c) => c.GetValue(NarrowMaxHeightProperty);
    public static void SetNarrowMaxHeight(Control c, double value) => c.SetValue(NarrowMaxHeightProperty, value);

    static void Apply(Control c)
    {
        bool wide = GetWide(c), mid = GetMid(c);
        string? only = GetOnly(c);
        if (only != null)
            c.IsVisible = only switch { "wide" => wide, "mid" => mid, "narrow" => !wide, "tiny" => !mid, _ => true };
        double h = GetNarrowHeight(c);
        if (!double.IsNaN(h)) c.Height = wide ? double.NaN : h;
        double mh = GetNarrowMaxHeight(c);
        if (!double.IsNaN(mh)) c.MaxHeight = wide ? double.PositiveInfinity : mh;
    }
}
