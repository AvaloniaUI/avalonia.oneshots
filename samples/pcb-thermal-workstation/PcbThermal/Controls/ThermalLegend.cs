using System;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PcbThermal.Rendering;
using PcbThermal.Simulation;
using PcbThermal.ViewModels;
using Ui = PcbThermal.Rendering.Theme;

namespace PcbThermal.Controls;

/// <summary>Vertical temperature legend. Drag the upper or lower bound, drag between them to shift the window, double-click to fit.</summary>
public sealed class ThermalLegend : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<ThermalLegend, MainViewModel?>(nameof(Model));

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Cursor Resize = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor Arrow = new(StandardCursorType.Arrow);
    private MainViewModel? _vm;
    private int _drag; // 0 none, 1 max, 2 min, 3 both
    private double _pressTemp, _pressMin, _pressMax;

    public ThermalLegend() => ClipToBounds = true;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.FrameUpdated -= InvalidateVisual;
        }
        _vm = change.GetNewValue<MainViewModel?>();
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.FrameUpdated += InvalidateVisual;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private const double Top = 30, BarX = 9, BarW = 15;
    private double Bottom => Bounds.Height - 16;

    private double YOf(double temp)
    {
        var vm = _vm!;
        return Bottom - (temp - vm.DomainMin) / Math.Max(1, vm.DomainMax - vm.DomainMin) * (Bottom - Top);
    }

    private double TempAt(double y)
    {
        var vm = _vm!;
        return vm.DomainMin + (Bottom - y) / Math.Max(1, Bottom - Top) * (vm.DomainMax - vm.DomainMin);
    }

    private int HitTest(double y)
    {
        var vm = _vm!;
        double yMax = YOf(vm.ScaleMax), yMin = YOf(vm.ScaleMin);
        if (Math.Abs(y - yMax) <= 9 && Math.Abs(y - yMax) <= Math.Abs(y - yMin)) return 1;
        if (Math.Abs(y - yMin) <= 9) return 2;
        return y > yMax && y < yMin ? 3 : 0;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = _vm;
        if (vm == null) return;
        if (e.ClickCount == 2)
        {
            vm.AutoScale = false;
            vm.FitScaleToData();
            return;
        }
        double y = e.GetPosition(this).Y;
        _drag = HitTest(y);
        if (_drag == 0) return;
        vm.AutoScale = false;
        _pressTemp = TempAt(y);
        _pressMin = vm.ScaleMin;
        _pressMax = vm.ScaleMax;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = _vm;
        if (vm == null) return;
        double y = e.GetPosition(this).Y;
        if (_drag == 0)
        {
            Cursor = HitTest(y) != 0 ? Resize : Arrow;
            return;
        }
        double t = Math.Round(TempAt(y) * 2) / 2;
        switch (_drag)
        {
            case 1: vm.ScaleMax = Math.Clamp(t, vm.ScaleMin + 2, vm.DomainMax); break;
            case 2: vm.ScaleMin = Math.Clamp(t, vm.DomainMin, vm.ScaleMax - 2); break;
            default:
            {
                double span = _pressMax - _pressMin;
                double lo = Math.Clamp(Math.Round((_pressMin + TempAt(y) - _pressTemp) * 2) / 2, vm.DomainMin, vm.DomainMax - span);
                if (lo > vm.ScaleMin) { vm.ScaleMax = lo + span; vm.ScaleMin = lo; }
                else { vm.ScaleMin = lo; vm.ScaleMax = lo + span; }
                break;
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = 0;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext ctx)
    {
        var vm = _vm;
        if (vm == null || Bounds.Height < 80) return;
        var lut = vm.Lut;
        double top = Top, bottom = Bottom, yMax = YOf(vm.ScaleMax), yMin = YOf(vm.ScaleMin);
        var ink = Ui.B(Ui.Ink);
        var soft = Ui.B(Ui.InkSoft);

        var title = Ui.Text("°C", Ui.LabelBold, 13, ink);
        ctx.DrawText(title, new Point(BarX, 7));

        // Colour bar: saturated above and below the window, mapped in between.
        ctx.FillRectangle(Ui.B(Palettes.ColorAt(lut, 1)), new Rect(BarX, top, BarW, Math.Max(0, yMax - top)));
        ctx.FillRectangle(Ui.B(Palettes.ColorAt(lut, 0)), new Rect(BarX, yMin, BarW, Math.Max(0, bottom - yMin)));
        double span = Math.Max(1, yMin - yMax);
        int strips = (int)Math.Clamp(span / 2, 8, 128);
        for (int i = 0; i < strips; i++)
        {
            double y0 = yMax + span * i / strips;
            ctx.FillRectangle(Ui.B(Palettes.ColorAt(lut, 1 - (i + 0.5) / strips)), new Rect(BarX, y0, BarW, span / strips + 0.7));
        }
        ctx.DrawRectangle(null, Ui.P(Ui.DividerStrong, 1), new Rect(BarX - 0.5, top - 0.5, BarW + 1, bottom - top + 1));

        // Scale ticks.
        double range = vm.DomainMax - vm.DomainMin;
        double step = (bottom - top) / range * 10 >= 22 ? 10 : (bottom - top) / range * 20 >= 22 ? 20 : 50;
        var tick = Ui.P(Ui.DividerStrong, 1);
        for (double t = Math.Ceiling(vm.DomainMin / step) * step; t <= vm.DomainMax + 0.01; t += step)
        {
            double y = Math.Round(YOf(t)) + 0.5;
            ctx.DrawLine(tick, new Point(BarX + BarW, y), new Point(BarX + BarW + 4, y));
            if (Math.Abs(y - yMax) < 13 || Math.Abs(y - yMin) < 13) continue;
            var tt = Ui.Text(t.ToString("0", Inv), Ui.Mono, 9.5, soft);
            ctx.DrawText(tt, new Point(BarX + BarW + 7, y - tt.Height / 2));
        }

        // Data extent and live markers on the left edge.
        double dMin = YOf(Math.Clamp(vm.Engine.FrameA.Min, vm.DomainMin, vm.DomainMax)), dMax = YOf(Math.Clamp(vm.Engine.FrameA.Max, vm.DomainMin, vm.DomainMax));
        var bracket = Ui.P(Ui.Ink, 1.2);
        ctx.DrawLine(bracket, new Point(3.5, dMax), new Point(3.5, dMin));
        ctx.DrawLine(bracket, new Point(3.5, dMax), new Point(7, dMax));
        ctx.DrawLine(bracket, new Point(3.5, dMin), new Point(7, dMin));
        if (!double.IsNaN(vm.SelTemp)) Marker(ctx, YOf(Math.Clamp(vm.SelTemp, vm.DomainMin, vm.DomainMax)), false);
        if (!double.IsNaN(vm.HoverTemp)) Marker(ctx, YOf(Math.Clamp(vm.HoverTemp, vm.DomainMin, vm.DomainMax)), true);

        Handle(ctx, yMax, vm.ScaleMax);
        Handle(ctx, yMin, vm.ScaleMin);
    }

    private void Marker(DrawingContext ctx, double y, bool hover)
    {
        y = Math.Round(y) + 0.5;
        ctx.DrawLine(Ui.P(Colors.White, 3), new Point(BarX - 1, y), new Point(BarX + BarW + 1, y));
        ctx.DrawLine(hover ? Ui.P(Ui.Ink, 1.2) : Ui.Dashed(Ui.Ink, 1.2, 2, 1.5), new Point(BarX - 2, y), new Point(BarX + BarW + 2, y));
    }

    private void Handle(DrawingContext ctx, double y, double value)
    {
        y = Math.Round(y) + 0.5;
        var text = Ui.Text(value.ToString("0.#", Inv), Ui.MonoBold, 10.5, Ui.B(Colors.White));
        double w = Math.Max(26, text.Width + 9);
        ctx.DrawLine(Ui.P(Colors.White, 3.5), new Point(BarX - 3, y), new Point(BarX + BarW + 3, y));
        ctx.DrawLine(Ui.P(Ui.Accent, 1.6), new Point(BarX - 3, y), new Point(BarX + BarW + 5, y));
        var r = new Rect(BarX + BarW + 5, y - 9, Math.Min(w, Bounds.Width - BarX - BarW - 6), 18);
        ctx.DrawRectangle(Ui.B(Ui.Accent), null, r, 1.5, 1.5);
        ctx.DrawText(text, new Point(r.X + (r.Width - text.Width) / 2, y - text.Height / 2));
    }
}
