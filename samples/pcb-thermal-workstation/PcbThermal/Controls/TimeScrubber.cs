using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PcbThermal.Rendering;
using PcbThermal.Simulation;
using PcbThermal.ViewModels;
using Ui = PcbThermal.Rendering.Theme;

namespace PcbThermal.Controls;

/// <summary>Draggable position within the recorded simulation history; the right end is live.</summary>
public sealed class TimeScrubber : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<TimeScrubber, MainViewModel?>(nameof(Model));

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private MainViewModel? _vm;
    private bool _dragging;
    private int _lastCount = -1;

    public TimeScrubber()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        MinHeight = 28;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.FrameUpdated -= OnFrame;
        }
        _vm = change.GetNewValue<MainViewModel?>();
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.FrameUpdated += OnFrame;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ScrubValue) or nameof(MainViewModel.IsReview)) InvalidateVisual();
    }

    private void OnFrame()
    {
        int n = _vm?.Engine.History.Count ?? 0;
        if (n == _lastCount) return;
        _lastCount = n;
        InvalidateVisual();
    }

    private const double Pad = 8;

    private void ScrubTo(double x) => _vm?.Scrub(Math.Clamp((x - Pad) / Math.Max(1, Bounds.Width - 2 * Pad), 0, 1));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        ScrubTo(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) ScrubTo(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext ctx)
    {
        var vm = _vm;
        if (vm == null) return;
        double w = Bounds.Width - 2 * Pad, y = Math.Round(Bounds.Height / 2) + 0.5;
        if (w < 20) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var h = vm.Engine.History;
        double v = vm.IsReview ? vm.ScrubValue : 1;
        double x = Pad + w * v;

        ctx.DrawRectangle(Ui.B(Color.Parse("#D5DAE0")), null, new Rect(Pad, y - 2.5, w, 5));
        ctx.DrawRectangle(Ui.B(Ui.Accent), null, new Rect(Pad, y - 2.5, x - Pad, 5));
        ctx.DrawRectangle(null, Ui.P(Ui.DividerStrong, 1), new Rect(Pad - 0.5, y - 3, w + 1, 6));

        // A tick for every simulated minute in the buffer.
        if (h.Count > 1)
        {
            double t0 = h[0].Time, t1 = h[^1].Time, span = Math.Max(1, t1 - t0);
            double every = span > 600 ? 120 : 60;
            var tick = Ui.P(Ui.InkFaint, 1);
            for (double t = Math.Ceiling(t0 / every) * every; t <= t1; t += every)
            {
                double tx = Math.Round(Pad + w * (t - t0) / span) + 0.5;
                ctx.DrawLine(tick, new Point(tx, y + 5), new Point(tx, y + 10));
            }
        }
        ctx.DrawLine(Ui.P(Ui.Ink, 1.4), new Point(Pad + w + 0.5, y - 9), new Point(Pad + w + 0.5, y + 9));

        var handle = new Rect(Math.Round(x) - 4.5, y - 10, 9, 20);
        ctx.DrawRectangle(Ui.B(Colors.White), Ui.P(Ui.Accent, 1.6), handle, 2, 2);
        ctx.DrawLine(Ui.P(Ui.Accent, 1.2), new Point(handle.Center.X, y - 5), new Point(handle.Center.X, y + 5));
    }
}
