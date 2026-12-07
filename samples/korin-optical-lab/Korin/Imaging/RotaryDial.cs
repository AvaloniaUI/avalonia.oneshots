using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using static Korin.Views.Ui;

namespace Korin.Imaging;

internal sealed class RotaryDial : Control
{
    private readonly double min, max, step;
    private readonly Func<double> get;
    private readonly Action<double> set;
    private double origin, start;
    private bool dragging;
    public RotaryDial(string name, double min, double max, double step, Func<double> get, Action<double> set)
    {
        this.min = min; this.max = max; this.step = step; this.get = get; this.set = set;
        Width = 58; Height = 58; Focusable = true; Cursor = new Cursor(StandardCursorType.SizeNorthSouth); AutomationProperties.SetName(this, name + " adjustment dial");
    }
    public override void Render(DrawingContext c)
    {
        base.Render(c); Point center = new(29, 29); var rim = new Pen(Brush("#819696"), 1);
        c.DrawEllipse(Brush("#D3DDDA"), rim, center, 25, 25); c.DrawEllipse(Brush("#F2F4EF"), rim, center, 19, 19);
        for (int i = 0; i < 30; i++)
        {
            double a = (i * 9 - 220) * Math.PI / 180; double dx = Math.Cos(a), dy = Math.Sin(a);
            c.DrawLine(rim, new(29 + dx * 21, 29 + dy * 21), new(29 + dx * 24, 29 + dy * 24));
        }
        var angle = (-220 + 270 * (get() - min) / (max - min)) * Math.PI / 180;
        c.DrawLine(new Pen(Brush(Accent), 2.5), new(29 + 9 * Math.Cos(angle), 29 + 9 * Math.Sin(angle)), new(29 + 18 * Math.Cos(angle), 29 + 18 * Math.Sin(angle)));
    }
    private void Adjust(double value) => set(Math.Clamp(Math.Round(value / step) * step, min, max));
    protected override void OnPointerPressed(PointerPressedEventArgs e) { Focus(); start = get(); origin = e.GetPosition(this).Y; dragging = true; e.Pointer.Capture(this); e.Handled = true; }
    protected override void OnPointerMoved(PointerEventArgs e) { if (dragging) Adjust(start + (origin - e.GetPosition(this).Y) * step * .32); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { dragging = false; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { dragging = false; }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { Adjust(get() + Math.Sign(e.Delta.Y) * step); e.Handled = true; }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.Key is Key.Up or Key.Right or Key.Down or Key.Left) { Adjust(get() + (e.Key is Key.Up or Key.Right ? step : -step)); e.Handled = true; } }
}
