using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Quartermaster.Drawing;

namespace Quartermaster.Controls;

/// <summary>
/// Hosts a main pane (first child) and a side pane (second child). When wide, they sit side by side with a
/// draggable grip between them; when not, they stack at their natural height. A breakpoint style flips IsWide.
/// </summary>
public class SplitPanel : Panel
{
    public static readonly StyledProperty<bool> IsWideProperty = AvaloniaProperty.Register<SplitPanel, bool>(nameof(IsWide));
    public static readonly StyledProperty<double> SideWidthProperty = AvaloniaProperty.Register<SplitPanel, double>(nameof(SideWidth), 380);
    /// <summary>Puts the side pane on the left when wide and on top when stacked. The side pane is still the second child.</summary>
    public static readonly StyledProperty<bool> SideFirstProperty = AvaloniaProperty.Register<SplitPanel, bool>(nameof(SideFirst));

    const double GripW = 9, Gap = 10;
    readonly Grip _grip;

    static SplitPanel()
    {
        AffectsMeasure<SplitPanel>(IsWideProperty, SideWidthProperty, SideFirstProperty);
        AffectsArrange<SplitPanel>(IsWideProperty, SideWidthProperty, SideFirstProperty);
    }

    public SplitPanel()
    {
        // Panel.Render is sealed, so the grip is a visual child of its own. It is added first and the panes are
        // inserted before it, which keeps it last in the visual list and on top.
        _grip = new Grip(this);
        VisualChildren.Add(_grip);
    }

    public bool IsWide { get => GetValue(IsWideProperty); set => SetValue(IsWideProperty, value); }
    public double SideWidth { get => GetValue(SideWidthProperty); set => SetValue(SideWidthProperty, value); }
    public bool SideFirst { get => GetValue(SideFirstProperty); set => SetValue(SideFirstProperty, value); }

    bool Wide(Size s) => IsWide && Children.Count > 1 && !double.IsInfinity(s.Width);
    double Side(double width) => Math.Clamp(SideWidth, 240, Math.Max(240, width - 320));

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count == 0) return default;
        if (Wide(availableSize))
        {
            double side = Side(availableSize.Width);
            Children[0].Measure(new Size(Math.Max(0, availableSize.Width - side - GripW), availableSize.Height));
            Children[1].Measure(new Size(side, availableSize.Height));
            _grip.Measure(new Size(GripW, availableSize.Height));
            double h = double.IsInfinity(availableSize.Height) ? Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height) : availableSize.Height;
            return new Size(availableSize.Width, h);
        }
        double total = 0, w = 0;
        foreach (var c in Children)
        {
            c.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            if (!c.IsVisible) continue;
            total += c.DesiredSize.Height + (total > 0 ? Gap : 0);
            w = Math.Max(w, c.DesiredSize.Width);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? w : availableSize.Width, total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count == 0) return finalSize;
        if (Wide(finalSize))
        {
            double side = Side(finalSize.Width), main = Math.Max(0, finalSize.Width - side - GripW);
            Children[0].Arrange(new Rect(SideFirst ? side + GripW : 0, 0, main, finalSize.Height));
            Children[1].Arrange(new Rect(SideFirst ? 0 : finalSize.Width - side, 0, side, finalSize.Height));
            _grip.IsVisible = true;
            _grip.Arrange(new Rect(SideFirst ? side : main, 0, GripW, finalSize.Height));
            return finalSize;
        }
        _grip.IsVisible = false;
        double y = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            var c = Children[SideFirst && Children.Count > 1 && i < 2 ? 1 - i : i];
            if (!c.IsVisible) continue;
            c.Arrange(new Rect(0, y, finalSize.Width, c.DesiredSize.Height));
            y += c.DesiredSize.Height + Gap;
        }
        return finalSize;
    }

    void DragTo(double x) =>
        SetCurrentValue(SideWidthProperty, Math.Clamp(SideFirst ? x - GripW / 2 : Bounds.Width - x - GripW / 2, 240, Math.Max(240, Bounds.Width - 320)));

    sealed class Grip : Control
    {
        readonly SplitPanel _owner;
        bool _drag;

        public Grip(SplitPanel owner)
        {
            _owner = owner;
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            _drag = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_drag) _owner.DragTo(e.GetPosition(_owner).X);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _drag = false;
            e.Pointer.Capture(null);
            InvalidateVisual();
        }

        protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); InvalidateVisual(); }
        protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); InvalidateVisual(); }

        public override void Render(DrawingContext dc)
        {
            bool hot = _drag || IsPointerOver;
            var size = Bounds.Size;
            // a filled rectangle makes the whole strip hit-testable
            dc.DrawRectangle(hot ? Ink.B("#40C2551B") : Brushes.Transparent, null, new Rect(size));
            double cx = size.Width / 2;
            dc.DrawLine(Ink.Pen(Ink.Olive, 1), new Point(cx, 0), new Point(cx, size.Height));
            for (int i = -2; i <= 2; i++)
                dc.DrawRectangle(hot ? Ink.Orange : Ink.Olive, null, new Rect(cx - 2.5, size.Height / 2 + i * 7 - 1.5, 5, 3));
        }
    }
}
