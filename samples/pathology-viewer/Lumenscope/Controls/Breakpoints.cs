using Avalonia;
using Avalonia.Controls;

namespace Lumenscope.Controls;

/// <summary>
/// Width classes for the whole app. Container queries style a single zero-size probe in MainView, setting
/// <c>ProbeWide</c>/<c>ProbeMid</c>; the shell binds the inherited <c>Wide</c>/<c>Mid</c> to them, and any control
/// can then read its inherited copy in a selector or hide itself with <c>Show</c>.
/// Wide is 1100 px and up (docked instrument panel); Mid is 720 px and up (labels, two columns).
/// </summary>
public static class Breakpoints
{
    public static readonly AttachedProperty<bool> WideProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Wide", typeof(Breakpoints), false, inherits: true);
    public static readonly AttachedProperty<bool> MidProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Mid", typeof(Breakpoints), false, inherits: true);

    // Written only by the probe's container queries. Not inherited, so the probe never reads back the shell's value.
    public static readonly AttachedProperty<bool> ProbeWideProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("ProbeWide", typeof(Breakpoints));
    public static readonly AttachedProperty<bool> ProbeMidProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("ProbeMid", typeof(Breakpoints));

    /// <summary>"wide", "narrow" (under 1100), "mid" (720 and up) or "compact" (under 720).</summary>
    public static readonly AttachedProperty<string?> ShowProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Show", typeof(Breakpoints));

    static Breakpoints()
    {
        WideProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        MidProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        ShowProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
    }

    public static bool GetWide(Control c) => c.GetValue(WideProperty);
    public static void SetWide(Control c, bool v) => c.SetValue(WideProperty, v);
    public static bool GetMid(Control c) => c.GetValue(MidProperty);
    public static void SetMid(Control c, bool v) => c.SetValue(MidProperty, v);
    public static bool GetProbeWide(Control c) => c.GetValue(ProbeWideProperty);
    public static void SetProbeWide(Control c, bool v) => c.SetValue(ProbeWideProperty, v);
    public static bool GetProbeMid(Control c) => c.GetValue(ProbeMidProperty);
    public static void SetProbeMid(Control c, bool v) => c.SetValue(ProbeMidProperty, v);
    public static string? GetShow(Control c) => c.GetValue(ShowProperty);
    public static void SetShow(Control c, string? v) => c.SetValue(ShowProperty, v);

    static void Apply(Control c)
    {
        var show = c.GetValue(ShowProperty);
        if (show == null) return;
        bool wide = c.GetValue(WideProperty), mid = c.GetValue(MidProperty);
        c.IsVisible = show switch
        {
            "wide" => wide,
            "narrow" => !wide,
            "mid" => mid,
            "compact" => !mid,
            _ => true
        };
    }
}
