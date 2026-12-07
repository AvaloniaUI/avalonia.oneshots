using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>
/// Session progress drawn as a precision graduated scale with stage marks, an index needle
/// and a vernier that resolves the reading to a tenth of a division.
/// </summary>
public sealed class GraduatedScale : SessionControl
{
    private double _shown = double.NaN;
    private double _target;
    private bool _frame;

    private SensorSession? _watched;

    public GraduatedScale() { Height = 52; }

    protected override void OnSessionSwapped()
    {
        _shown = double.NaN;
        if (_watched != null) _watched.PropertyChanged -= OnSessionProperty;
        _watched = Session;
        if (_watched != null) _watched.PropertyChanged += OnSessionProperty;
    }

    private void OnSessionProperty(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SensorSession.ActiveStep) or nameof(SensorSession.Progress)) Animate();
    }

    protected override void OnChanged(ChangeKind kind) => Animate();
    protected override void OnViewChanged() { }

    private void Animate()
    {
        var s = Session;
        if (s == null) return;
        _target = s.Progress * 100;
        if (double.IsNaN(_shown)) { _shown = _target; InvalidateVisual(); return; }
        if (_frame) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) { _shown = _target; InvalidateVisual(); return; }
        _frame = true;
        top.RequestAnimationFrame(_ =>
        {
            _frame = false;
            _shown += (_target - _shown) * 0.16;
            if (Math.Abs(_target - _shown) < 0.02) _shown = _target;
            InvalidateVisual();
            if (_shown != _target) Animate();
        });
    }

    public override void Render(DrawingContext dc)
    {
        var s = Session;
        if (s == null) return;
        if (double.IsNaN(_shown)) _shown = s.Progress * 100;
        var w = Bounds.Width;
        const double left = 8, right = 8;
        var x0 = left;
        var x1 = w - right;
        double X(double pct) => x0 + (x1 - x0) * pct / 100;
        var baseY = 26.5;

        // Stage marks above the scale.
        var n = s.Steps.Count;
        for (var i = 0; i < n; i++)
        {
            var pct = (i + 1) * 100.0 / n;
            var x = Math.Round(X(pct)) - 0.5;
            var st = s.Steps[i];
            var r = new Rect(x - 2.5, 3, 5, 5);
            if (st.State == StepState.Captured) dc.DrawRectangle(Palette.GraphiteBrush, null, r);
            else if (st.State == StepState.Settling) dc.DrawRectangle(Palette.BurgundyBrush, null, r);
            else dc.DrawRectangle(null, Palette.P(Palette.Ink3, 0.8), r);
        }

        // Filled portion of the scale.
        dc.DrawRectangle(Palette.B(Palette.Burgundy, 0.10), null, new Rect(x0, 11, Math.Max(0, X(_shown) - x0), baseY - 11));

        // Graduations.
        var tickPen = Palette.P(Palette.Graphite, 0.7);
        var spacing = (x1 - x0) / 100;
        for (var i = 0; i <= 100; i++)
        {
            var x = Math.Round(X(i)) + 0.5;
            var h = i % 10 == 0 ? 13 : i % 5 == 0 ? 9 : 5;
            if (i % 10 != 0 && i % 5 != 0 && spacing < 2.2) continue;
            dc.DrawLine(tickPen, new Point(x, baseY - h), new Point(x, baseY));
            if (i % 10 == 0 && (spacing > 3.2 || i % 20 == 0))
                Palette.DrawText(dc, i.ToString(Palette.Inv), Palette.Mono, 8.5, Palette.Ink2Brush, new Point(x, baseY + 2), 0.5, 0);
        }
        dc.DrawLine(Palette.P(Palette.Graphite, 1), new Point(x0, baseY + 0.5), new Point(x1, baseY + 0.5));

        // Vernier: ten divisions spanning nine scale divisions, anchored at the needle.
        var nx = X(_shown);
        if (spacing > 3)
        {
            var vPen = Palette.P(Palette.Burgundy, 0.7);
            var vy = baseY + 14;
            for (var k = 0; k <= 10; k++)
            {
                var x = nx + k * spacing * 0.9;
                if (x > x1) break;
                dc.DrawLine(vPen, new Point(x, vy), new Point(x, vy + (k % 5 == 0 ? 7 : 4)));
            }
            dc.DrawLine(vPen, new Point(nx, vy), new Point(Math.Min(x1, nx + spacing * 9), vy));
        }

        // Needle.
        var needle = new StreamGeometry();
        using (var g = needle.Open())
        {
            g.BeginFigure(new Point(nx - 4.5, 9), true);
            g.LineTo(new Point(nx + 4.5, 9));
            g.LineTo(new Point(nx, 15));
            g.EndFigure(true);
        }
        dc.DrawLine(Palette.P(Palette.Burgundy, 1.4), new Point(nx, 13), new Point(nx, baseY + 13));
        dc.DrawGeometry(Palette.BurgundyBrush, null, needle);
    }
}

/// <summary>A small graduated bar that fills as a reading settles.</summary>
public sealed class StabilityMeter : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<StabilityMeter, double>(nameof(Value));
    public static readonly StyledProperty<bool> DoneProperty = AvaloniaProperty.Register<StabilityMeter, bool>(nameof(Done));
    public static readonly StyledProperty<bool> ActiveProperty = AvaloniaProperty.Register<StabilityMeter, bool>(nameof(Active));

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public bool Done { get => GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    public bool Active { get => GetValue(ActiveProperty); set => SetValue(ActiveProperty, value); }

    static StabilityMeter() => AffectsRender<StabilityMeter>(ValueProperty, DoneProperty, ActiveProperty);

    public StabilityMeter() { Width = 66; Height = 14; }

    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width - 12;
        var v = Done ? 1 : Value;
        const int n = 10;
        var cw = w / n;
        for (var i = 0; i < n; i++)
        {
            var r = new Rect(Math.Round(i * cw) + 0.5, 3.5, Math.Max(1, Math.Round(cw) - 2), 7);
            var lit = v * n > i + 0.25;
            var c = Done ? Palette.Graphite : Active ? (v >= 0.98 ? Palette.Ok : Palette.Burgundy) : Palette.Ink4;
            if (lit) dc.DrawRectangle(Palette.B(c), null, r);
            else dc.DrawRectangle(null, Palette.P(Palette.Ink4, 0.7), r);
        }
        // Lamp.
        var lamp = new Point(Bounds.Width - 4, 7);
        var lc = Done ? Palette.Graphite : Active ? (v >= 0.98 ? Palette.Ok : Palette.Burgundy) : Palette.Ink4;
        dc.DrawEllipse(Palette.B(lc), null, lamp, 3, 3);
        if (Active && v >= 0.98) dc.DrawEllipse(Palette.B(Palette.Ok, 0.25), null, lamp, 5.5, 5.5);
    }
}

/// <summary>Inherited breakpoint flags, set by container queries on a probe element.</summary>
public sealed class Responsive
{
    public static readonly AttachedProperty<bool> WideProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Wide", false, inherits: true);
    public static readonly AttachedProperty<bool> MediumProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Medium", false, inherits: true);

    public static bool GetWide(Control c) => c.GetValue(WideProperty);
    public static void SetWide(Control c, bool v) => c.SetValue(WideProperty, v);
    public static bool GetMedium(Control c) => c.GetValue(MediumProperty);
    public static void SetMedium(Control c, bool v) => c.SetValue(MediumProperty, v);
}

public enum Breakpoint { Wide, Medium, MediumOnly }

/// <summary>
/// Lays children out side by side with star weights when its breakpoint flag is set,
/// otherwise stacks them vertically at full width.
/// </summary>
public sealed class AdaptiveColumns : Panel
{
    public static readonly StyledProperty<string> WeightsProperty = AvaloniaProperty.Register<AdaptiveColumns, string>(nameof(Weights), "1,1");
    public static readonly StyledProperty<double> GapProperty = AvaloniaProperty.Register<AdaptiveColumns, double>(nameof(Gap), 12);
    public static readonly StyledProperty<Breakpoint> BreakpointProperty = AvaloniaProperty.Register<AdaptiveColumns, Breakpoint>(nameof(Breakpoint));
    public static readonly StyledProperty<bool> StretchHeightProperty = AvaloniaProperty.Register<AdaptiveColumns, bool>(nameof(StretchHeight), true);

    public string Weights { get => GetValue(WeightsProperty); set => SetValue(WeightsProperty, value); }
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public Breakpoint Breakpoint { get => GetValue(BreakpointProperty); set => SetValue(BreakpointProperty, value); }
    public bool StretchHeight { get => GetValue(StretchHeightProperty); set => SetValue(StretchHeightProperty, value); }

    static AdaptiveColumns()
    {
        AffectsMeasure<AdaptiveColumns>(WeightsProperty, GapProperty, BreakpointProperty, Responsive.WideProperty, Responsive.MediumProperty);
    }

    private bool Horizontal => Breakpoint switch
    {
        Breakpoint.Wide => GetValue(Responsive.WideProperty),
        Breakpoint.MediumOnly => GetValue(Responsive.MediumProperty) && !GetValue(Responsive.WideProperty),
        _ => GetValue(Responsive.MediumProperty)
    };

    private double[] ParseWeights(int n)
    {
        var parts = Weights.Split(',');
        var w = new double[n];
        for (var i = 0; i < n; i++)
            w[i] = i < parts.Length && double.TryParse(parts[i], System.Globalization.NumberStyles.Float, Palette.Inv, out var v) ? v : 1;
        return w;
    }

    private (Control c, double w)[] Visible()
    {
        var list = new System.Collections.Generic.List<Control>();
        foreach (var c in Children) if (c.IsVisible) list.Add(c);
        var weights = ParseWeights(Children.Count);
        var res = new (Control, double)[list.Count];
        for (var i = 0; i < list.Count; i++) res[i] = (list[i], weights[Children.IndexOf(list[i])]);
        return res;
    }

    protected override Size MeasureOverride(Size available)
    {
        var items = Visible();
        if (items.Length == 0) return default;
        if (Horizontal && !double.IsInfinity(available.Width))
        {
            var total = 0.0;
            foreach (var (_, w) in items) total += w;
            var free = available.Width - Gap * (items.Length - 1);
            double h = 0;
            foreach (var (c, w) in items)
            {
                c.Measure(new Size(Math.Max(0, free * w / total), available.Height));
                h = Math.Max(h, c.DesiredSize.Height);
            }
            return new Size(available.Width, h);
        }
        double height = 0, width = 0;
        foreach (var (c, _) in items)
        {
            c.Measure(new Size(available.Width, double.PositiveInfinity));
            height += c.DesiredSize.Height;
            width = Math.Max(width, c.DesiredSize.Width);
        }
        height += Gap * (items.Length - 1);
        return new Size(double.IsInfinity(available.Width) ? width : available.Width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var items = Visible();
        if (items.Length == 0) return final;
        if (Horizontal)
        {
            var total = 0.0;
            foreach (var (_, w) in items) total += w;
            var free = final.Width - Gap * (items.Length - 1);
            var x = 0.0;
            foreach (var (c, w) in items)
            {
                var cw = free * w / total;
                var h = StretchHeight ? final.Height : c.DesiredSize.Height;
                c.Arrange(new Rect(x, 0, Math.Max(0, cw), h));
                x += cw + Gap;
            }
            return final;
        }
        var y = 0.0;
        foreach (var (c, _) in items)
        {
            c.Arrange(new Rect(0, y, final.Width, c.DesiredSize.Height));
            y += c.DesiredSize.Height + Gap;
        }
        return final;
    }
}

/// <summary>A faint ruled-paper background for structural surfaces.</summary>
public sealed class RuledBackground : Control
{
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<RuledBackground, double>(nameof(Spacing), 8);
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    public override void Render(DrawingContext dc)
    {
        var minor = Palette.P(Palette.WithA(Palette.RuleDark, 18), 0.5);
        var major = Palette.P(Palette.WithA(Palette.RuleDark, 34), 0.5);
        var sp = Spacing;
        var i = 0;
        for (var x = 0.5; x < Bounds.Width; x += sp, i++) dc.DrawLine(i % 5 == 0 ? major : minor, new Point(x, 0), new Point(x, Bounds.Height));
        i = 0;
        for (var y = 0.5; y < Bounds.Height; y += sp, i++) dc.DrawLine(i % 5 == 0 ? major : minor, new Point(0, y), new Point(Bounds.Width, y));
    }
}
