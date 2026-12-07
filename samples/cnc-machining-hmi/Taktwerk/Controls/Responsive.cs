using System;
using Avalonia;
using Avalonia.Controls;

namespace Taktwerk.Controls;

/// <summary>
/// Breakpoint flags. Container queries set them on one probe element; the layout root copies them
/// and, because they inherit, every control below can select on its own value.
/// </summary>
public sealed class Responsive : AvaloniaObject
{
    public static readonly AttachedProperty<bool> WideProperty =
        AvaloniaProperty.RegisterAttached<Responsive, StyledElement, bool>("Wide", inherits: true);

    public static readonly AttachedProperty<bool> NarrowProperty =
        AvaloniaProperty.RegisterAttached<Responsive, StyledElement, bool>("Narrow", inherits: true);

    public static bool GetWide(StyledElement e) => e.GetValue(WideProperty);
    public static void SetWide(StyledElement e, bool value) => e.SetValue(WideProperty, value);
    public static bool GetNarrow(StyledElement e) => e.GetValue(NarrowProperty);
    public static void SetNarrow(StyledElement e, bool value) => e.SetValue(NarrowProperty, value);
}

/// <summary>
/// Arranges the three work areas (side panel, workspace, readouts). Wide: three columns filling the
/// height. Medium: workspace beside the readouts with the side panel underneath. Narrow: one column.
/// </summary>
public sealed class BodyPanel : Avalonia.Controls.Panel
{
    public static readonly StyledProperty<int> LayoutProperty = AvaloniaProperty.Register<BodyPanel, int>(nameof(Layout), 1);
    public static readonly StyledProperty<bool> SideCollapsedProperty = AvaloniaProperty.Register<BodyPanel, bool>(nameof(SideCollapsed));
    public static readonly StyledProperty<double> SideWidthProperty = AvaloniaProperty.Register<BodyPanel, double>(nameof(SideWidth), 340);
    public static readonly StyledProperty<double> ReadoutWidthProperty = AvaloniaProperty.Register<BodyPanel, double>(nameof(ReadoutWidth), 332);

    private Rect _side, _work, _read;

    static BodyPanel()
    {
        AffectsMeasure<BodyPanel>(LayoutProperty, SideCollapsedProperty, SideWidthProperty, ReadoutWidthProperty);
    }

    /// <summary>0 wide, 1 medium, 2 narrow.</summary>
    public int Layout
    {
        get => GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    public bool SideCollapsed
    {
        get => GetValue(SideCollapsedProperty);
        set => SetValue(SideCollapsedProperty, value);
    }

    public double SideWidth
    {
        get => GetValue(SideWidthProperty);
        set => SetValue(SideWidthProperty, value);
    }

    public double ReadoutWidth
    {
        get => GetValue(ReadoutWidthProperty);
        set => SetValue(ReadoutWidthProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        if (Children.Count < 3) return default;
        Control side = Children[0], work = Children[1], read = Children[2];
        double w = double.IsInfinity(available.Width) ? 1200 : available.Width;
        const double gap = 6;
        if (Layout == 0)
        {
            double h = double.IsInfinity(available.Height) ? 640 : available.Height;
            double sw = SideCollapsed ? 44 : SideWidth, rw = ReadoutWidth;
            _side = new Rect(0, 0, sw, h);
            _read = new Rect(w - rw, 0, rw, h);
            _work = new Rect(sw + gap, 0, Math.Max(40, w - sw - rw - gap * 2), h);
        }
        else if (Layout == 1)
        {
            // The row is as tall as the readouts want, within limits, so the column is not cut mid-instrument.
            double rw = Math.Min(ReadoutWidth, w * 0.44);
            read.Measure(new Size(rw, double.PositiveInfinity));
            double top = Math.Clamp(read.DesiredSize.Height, 440, 690);
            _work = new Rect(0, 0, w - rw - gap, top);
            _read = new Rect(w - rw, 0, rw, top);
            side.Measure(new Size(w, SideCollapsed ? double.PositiveInfinity : 440));
            _side = new Rect(0, top + gap, w, SideCollapsed ? side.DesiredSize.Height : 440);
        }
        else
        {
            double top = Math.Clamp(w * 0.92, 320, 430);
            _work = new Rect(0, 0, w, top);
            read.Measure(new Size(w, double.PositiveInfinity));
            _read = new Rect(0, top + gap, w, read.DesiredSize.Height);
            side.Measure(new Size(w, SideCollapsed ? double.PositiveInfinity : 470));
            _side = new Rect(0, _read.Bottom + gap, w, SideCollapsed ? side.DesiredSize.Height : 470);
        }

        side.Measure(_side.Size);
        work.Measure(_work.Size);
        read.Measure(_read.Size);
        return new Size(w, Math.Max(_work.Bottom, Math.Max(_side.Bottom, _read.Bottom)));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (Children.Count < 3) return final;
        if (Layout == 0)
        {
            // Fill whatever height the page gives in the fitted layout.
            _side = _side.WithHeight(final.Height);
            _work = _work.WithHeight(final.Height);
            _read = _read.WithHeight(final.Height);
        }

        Children[0].Arrange(_side);
        Children[1].Arrange(_work);
        Children[2].Arrange(_read);
        return final;
    }
}
