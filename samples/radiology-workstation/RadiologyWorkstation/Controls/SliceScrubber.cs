using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RadiologyWorkstation.Imaging;
using RadiologyWorkstation.ViewModels;

namespace RadiologyWorkstation.Controls;

/// <summary>The cine strip's slice track: drag to scrub, hover for a thumbnail of the slice under the pointer.</summary>
public sealed class SliceScrubber : Control
{
    public static readonly StyledProperty<MainViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<SliceScrubber, MainViewModel?>(nameof(ViewModel));

    public static readonly StyledProperty<Visual?> PreviewHostProperty =
        AvaloniaProperty.Register<SliceScrubber, Visual?>(nameof(PreviewHost));

    private const double Pad = 7;
    private const double PreviewWidth = 112;

    private MainViewModel? _hooked;
    private bool _attached, _dragging;
    private int _previewIndex = -1;
    private double? _hoverX;

    public SliceScrubber()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        MinHeight = 28;
    }

    public MainViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>The panel the thumbnail preview is positioned in.</summary>
    public Visual? PreviewHost
    {
        get => GetValue(PreviewHostProperty);
        set => SetValue(PreviewHostProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewModelProperty) Hook(_attached ? change.NewValue as MainViewModel : null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(ViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
    }

    private void Hook(MainViewModel? vm)
    {
        if (ReferenceEquals(_hooked, vm)) return;
        if (_hooked is not null) _hooked.Redraw -= InvalidateVisual;
        _hooked = vm;
        if (vm is not null) vm.Redraw += InvalidateVisual;
        InvalidateVisual();
    }

    private double Track => Math.Max(1, Bounds.Width - 2 * Pad);

    private double XOf(int index, int count) => Pad + (index + 0.5) / count * Track;

    private int IndexAt(double x, int count) => Math.Clamp((int)Math.Floor((x - Pad) / Track * count), 0, count - 1);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Ui.HitArea, new Rect(0, 0, w, h));
        var vm = ViewModel;
        if (vm is null || w < 2 * Pad + 4) return;
        var vp = vm.ActiveViewport;
        int n = vm.SliceCount(vp), index = vm.SliceIndex(vp);
        double mid = Ui.Snap(h / 2);
        bool enabled = vm.Volume is not null && n > 1;

        ctx.DrawLine(Ui.DividerBrightPen, new Point(Pad, mid), new Point(w - Pad, mid));
        if (!enabled) return;

        double step = Track / n;
        int every = step * 10 >= 5 ? 10 : 50;
        for (int i = 0; i <= n; i += every)
        {
            double x = Ui.Snap(Pad + i * step);
            ctx.DrawLine(Ui.DividerBrightPen, new Point(x, mid - 4), new Point(x, mid + 4));
        }

        string key = vm.CurrentStudy.Key;
        foreach (var a in vm.Annotations)
        {
            if (a.StudyKey != key || a.Orientation != vp.Orientation) continue;
            double x = Math.Round(XOf(a.Slice, n)) - 1;
            ctx.FillRectangle(a.IsSelected ? Ui.Cyan : a.IsCompleted ? Ui.Green : Ui.Amber, new Rect(x, mid - 9, 2, 5));
        }

        double hx = XOf(index, n);
        ctx.DrawLine(Ui.TextPen, new Point(Pad, mid), new Point(hx, mid));
        if (_hoverX is { } hover && !_dragging)
        {
            double x = Ui.Snap(Math.Clamp(hover, Pad, w - Pad));
            ctx.DrawLine(Ui.DimPen, new Point(x, 4), new Point(x, h - 4));
        }
        ctx.FillRectangle(Ui.Cyan, new Rect(Math.Round(hx) - 1.5, 4, 3, h - 8));
    }

    private void Preview(MainViewModel vm, int index, int count)
    {
        if (index == _previewIndex && vm.IsScrubPreviewVisible) return;
        _previewIndex = index;
        double x = XOf(index, count);
        var host = PreviewHost;
        if (host is not null)
        {
            x = (this.TranslatePoint(new Point(x, 0), host) ?? new Point(x, 0)).X;
            x = Math.Clamp(x - PreviewWidth / 2, 4, Math.Max(4, host.Bounds.Width - PreviewWidth - 4));
        }
        vm.ShowScrubPreview(index, x);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = ViewModel;
        if (vm?.Volume is null) return;
        var vp = vm.ActiveViewport;
        int n = vm.SliceCount(vp);
        if (n <= 1) return;
        e.Handled = true;
        e.Pointer.Capture(this);
        _dragging = true;
        vm.IsPlaying = false;
        int index = IndexAt(e.GetPosition(this).X, n);
        vm.SetSlice(vp, index);
        Preview(vm, index, n);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = ViewModel;
        if (vm?.Volume is null) return;
        var vp = vm.ActiveViewport;
        int n = vm.SliceCount(vp);
        if (n <= 1) return;
        double x = e.GetPosition(this).X;
        _hoverX = x;
        int index = IndexAt(x, n);
        if (_dragging) vm.SetSlice(vp, index);
        Preview(vm, index, n);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        if (e.Pointer.Type != PointerType.Mouse || !new Rect(Bounds.Size).Contains(e.GetPosition(this))) EndHover();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (!_dragging) EndHover();
    }

    private void EndHover()
    {
        _hoverX = null;
        _previewIndex = -1;
        ViewModel?.HideScrubPreview();
        InvalidateVisual();
    }
}

/// <summary>
/// Sits in the histogram's plot area: shades what the window clips, marks its two boundaries and the
/// level, and lets all three be dragged. Also draws the Hounsfield scale under the bars.
/// </summary>
public sealed class WindowRangeOverlay : Control
{
    public static readonly StyledProperty<MainViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<WindowRangeOverlay, MainViewModel?>(nameof(ViewModel));

    private enum Grip { None, Low, High, Both }

    private readonly TextCache _text = new();
    private MainViewModel? _hooked;
    private bool _attached;
    private Grip _grip;
    private double _lastHu;

    public WindowRangeOverlay()
    {
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        ClipToBounds = true;
    }

    public MainViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewModelProperty) Hook(_attached ? change.NewValue as MainViewModel : null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(ViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
    }

    private void Hook(MainViewModel? vm)
    {
        if (ReferenceEquals(_hooked, vm)) return;
        if (_hooked is not null) _hooked.Redraw -= InvalidateVisual;
        _hooked = vm;
        if (vm is not null) vm.Redraw += InvalidateVisual;
        InvalidateVisual();
    }

    private double XOf(double hu) => (hu - MainViewModel.HistMin) / (MainViewModel.HistMax - MainViewModel.HistMin) * Bounds.Width;

    private double HuAt(double x) => MainViewModel.HistMin + x / Math.Max(1, Bounds.Width) * (MainViewModel.HistMax - MainViewModel.HistMin);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        ctx.FillRectangle(Ui.HitArea, new Rect(0, 0, w, h));
        var vm = ViewModel;
        if (vm is null || w < 20 || h < 20) return;

        // The value axis tops out above the tallest possible bar, which leaves a strip along the
        // top of the plot free for the Hounsfield scale.
        double top = Math.Round(h * (MainViewModel.HistAxisMax - MainViewModel.HistPeak) / MainViewModel.HistAxisMax);
        var vp = vm.ActiveViewport;
        double lo = vp.WindowCenter - vp.WindowWidth / 2, hi = vp.WindowCenter + vp.WindowWidth / 2;
        double xl = Math.Clamp(XOf(lo), 0, w), xh = Math.Clamp(XOf(hi), 0, w);

        if (xl > 0) ctx.FillRectangle(Ui.Veil, new Rect(0, top, xl, h - top));
        if (xh < w) ctx.FillRectangle(Ui.Veil, new Rect(xh, top, w - xh, h - top));
        if (xh > xl) ctx.FillRectangle(Ui.CyanFaint, new Rect(xl, top, xh - xl, h - top));

        double xc = Ui.Snap(Math.Clamp(XOf(vp.WindowCenter), 0, w - 1));
        for (double y = top + 2; y < h - 10; y += 6) ctx.DrawLine(Ui.CyanSoftPen, new Point(xc, y), new Point(xc, y + 3));

        foreach (double x in new[] { xl, xh })
        {
            double sx = Ui.Snap(Math.Clamp(x, 0, w - 1));
            ctx.DrawLine(Ui.CyanPen, new Point(sx, top), new Point(sx, h));
            ctx.FillRectangle(Ui.Cyan, new Rect(Math.Clamp(sx - 3.5, 0, w - 7), h - 9, 7, 9));
        }

        ctx.DrawLine(Ui.DividerBrightPen, new Point(0, top + 0.5), new Point(w, top + 0.5));
        for (int hu = -1000; hu <= 1500; hu += 500)
        {
            double x = Ui.Snap(XOf(hu));
            ctx.DrawLine(Ui.DividerBrightPen, new Point(x, top - 3), new Point(x, top));
            string label = hu.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var ft = _text.Get(label, Ui.TextDim, 9);
            ctx.DrawText(ft, new Point(Math.Clamp(x - ft.Width / 2, 1, w - ft.Width - 1), top - 3 - ft.Height));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = ViewModel;
        if (vm?.Volume is null) return;
        double x = e.GetPosition(this).X, w = Bounds.Width;
        var vp = vm.ActiveViewport;
        double xl = Math.Clamp(XOf(vp.WindowCenter - vp.WindowWidth / 2), 0, w);
        double xh = Math.Clamp(XOf(vp.WindowCenter + vp.WindowWidth / 2), 0, w);
        double dl = Math.Abs(x - xl), dh = Math.Abs(x - xh);
        if (dl <= 9 || dh <= 9) _grip = dl <= dh ? Grip.Low : Grip.High;
        else if (x > xl && x < xh) _grip = Grip.Both;
        else _grip = x <= xl ? Grip.Low : Grip.High;
        _lastHu = HuAt(x);
        e.Pointer.Capture(this);
        e.Handled = true;
        if (_grip != Grip.Both) Apply(vm, _lastHu);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = ViewModel;
        if (vm is null || _grip == Grip.None) return;
        Apply(vm, HuAt(e.GetPosition(this).X));
    }

    private void Apply(MainViewModel vm, double hu)
    {
        var vp = vm.ActiveViewport;
        double lo = vp.WindowCenter - vp.WindowWidth / 2, hi = vp.WindowCenter + vp.WindowWidth / 2;
        switch (_grip)
        {
            case Grip.Low: lo = Math.Min(hu, hi - 2); break;
            case Grip.High: hi = Math.Max(hu, lo + 2); break;
            case Grip.Both: lo += hu - _lastHu; hi += hu - _lastHu; break;
        }
        _lastHu = hu;
        vm.SetActiveWindow(hi - lo, (hi + lo) / 2);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grip = Grip.None;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _grip = Grip.None;
    }
}
