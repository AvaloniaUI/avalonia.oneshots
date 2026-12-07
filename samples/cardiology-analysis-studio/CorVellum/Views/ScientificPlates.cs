using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CorVellum.Model;

namespace CorVellum.Views;

internal sealed class StripPlate : Control
{
    public required Recording[] Records { get; init; }
    public double Start { get; set; }
    public double Duration { get; set; } = 5;
    public bool Overlay { get; set; }
    public bool Labels { get; set; } = true;
    public int Count { get; set; } = 1;
    public int Lead { get; set; } = 1;
    public (double A, double B)? Calipers { get; set; }
    public List<Observation> Marks { get; set; } = [];
    public event Action<double>? Selected;
    public static readonly string[] Colors = [Ink.Wine, Ink.Blue, "#747B4E", "#BD8051", "#817093", "#338383"];
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        double w = Bounds.Width, h = Bounds.Height; if (w < 1 || h < 1) return;
        var p = e.GetPosition(this); int row = Math.Clamp((int)(p.Y / h * Count), 0, Count - 1);
        double margin = Labels ? Math.Min(78, w * .24) : 5;
        Selected?.Invoke(Start + Duration * (row + Math.Clamp((p.X - margin) / (w - margin - 4), 0, 1)) / Count); e.Handled = true;
    }
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height; if (w < 25 || h < 5) return;
        using var clip = c.PushClip(new Rect(Bounds.Size));
        c.FillRectangle(Ink.B("#FBF4EB"), new Rect(Bounds.Size));
        for (int x = 0; x < w; x += 5) Ink.Line(c, x, 0, x, h, x % 25 == 0 ? "#DFBDB0" : "#EBD3C7", x % 25 == 0 ? .75 : .42);
        for (int y = 0; y < h; y += 5) Ink.Line(c, 0, y, w, y, y % 25 == 0 ? "#DFBDB0" : "#EBD3C7", y % 25 == 0 ? .75 : .42);
        int total = Overlay ? Count : Count * Records.Length;
        double rh = h / total;
        for (int j = 0; j < Count; j++)
            for (int i = 0; i < Records.Length; i++)
            {
                int slot = Overlay ? j : j * Records.Length + i;
                double top = rh * slot, t = Start + Duration * j / Count;
                double margin = Labels ? Math.Min(78, w * .24) : 5;
                double scale = (w - margin - 4) / (Duration / Count);
                using var band = c.PushClip(new Rect(0, top, w, rh));
                if (i == 0 || !Overlay)
                {
                    if (top > 0) Ink.Line(c, 0, top, w, top, "#C7AB9C");
                    if (Labels) Ink.Label(c, Count > 1 ? Recording.Clock(t) : Records[i].Exam.Id, 5, top + 3, 9, Ink.Sub);
                }
                EcgPaper.DrawTrace(c, Records[i], Lead, t, margin, w - margin - 4, top + rh * .61, scale, Math.Min(rh * .44, 52), Colors[i % Colors.Length], Count >= 12 ? .8 : 1.3);
                foreach (var m in Marks.Where(m => m.Start >= t && m.Start < t + Duration / Count))
                {
                    double x = margin + (m.Start - t) * scale; Ink.Line(c, x, top, x, top + rh, Ink.Blue, 1.3);
                    c.FillRectangle(Ink.B(Ink.Blue), new Rect(x, top, 5, 5));
                }
            }
        if (Calipers is { } span)
        {
            double scale = (w - 9) / Duration;
            double a = 5 + (span.A - Start) * scale, b = 5 + (span.B - Start) * scale;
            if (Math.Min(a, b) < w && Math.Max(a, b) > 0)
            {
                Ink.Line(c, a, 7, a, h - 5, Ink.Blue); Ink.Line(c, b, 7, b, h - 5, Ink.Blue); Ink.Line(c, a, 14, b, 14, Ink.Blue);
                Ink.Label(c, ((int)Math.Round(Math.Abs(span.B - span.A) * 1000)) + " ms", Math.Clamp(Math.Max(a, b) + 4, 2, w - 60), 1, 10, Ink.Blue);
            }
        }

    }
}

internal sealed class InspectionLine : Control
{
    public double Fraction { get; set; } = double.NaN;
    public override void Render(DrawingContext c)
    {
        if (double.IsNaN(Fraction)) return;
        var x = Math.Clamp(Fraction, 0, 1) * Bounds.Width;
        for (double y = 4; y < Bounds.Height; y += 7) Ink.Line(c, x, y, x, y + 4, "#8D355C9A", 1);
    }
}

internal sealed class AxisPlate : Control
{
    public double Angle { get; set; }
    public double Phase { get; set; }
    public event Action<double>? Selected;
    private void PointAxis(Point p)
    {
        double dx = p.X - Bounds.Width / 2, dy = p.Y - Bounds.Height / 2;
        Selected?.Invoke(Math.Round(Math.Atan2(dy, dx) * 180 / Math.PI));
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { PointAxis(e.GetPosition(this)); e.Handled = true; }
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height;
        c.FillRectangle(Ink.B("#F6F0E5"), new Rect(Bounds.Size));
        double radius = Math.Min(w * .36, h * .35); if (radius < 5) return;
        using var transform = c.PushTransform(Matrix.CreateTranslation(w * .5, h * .5));
        for (int i = 1; i <= 4; i++) c.DrawEllipse(null, Ink.P("#C4B6A8", .7), new(), radius * i / 4, radius * i / 4);
        for (int d = -180; d < 180; d += 10)
        {
            double a = d * Math.PI / 180; var end = new Point(radius * Math.Cos(a), radius * Math.Sin(a));
            c.DrawLine(Ink.P(d % 30 == 0 ? "#B09588" : "#C9B6A8", d % 30 == 0 ? .9 : .6), d % 30 == 0 ? new() : new(end.X * .95, end.Y * .95), end);
        }
        (string lead, double angle)[] axes = [("I", 0), ("II", 60), ("III", 120), ("aVR", -150), ("aVL", -30), ("aVF", 90)];
        foreach (var (lead, d) in axes)
        {
            var a = d * Math.PI / 180; double x = (radius + 12) * Math.Cos(a), y = (radius + 12) * Math.Sin(a);
            Ink.Label(c, lead, x - 7, y - 6, 10, Ink.Wine);
        }
        double rad = Angle * Math.PI / 180;
        double length = radius * (.67 + .2 * Math.Exp(-Math.Pow(Math.Min(Phase, 1 - Phase) * 9, 2)));
        double xx = length * Math.Cos(rad), yy = length * Math.Sin(rad);
        Ink.Line(c, 0, 0, xx, yy, Ink.Blue, 2.8);
        Ink.Stroke(c, [new(xx - 10 * Math.Cos(rad - .45), yy - 10 * Math.Sin(rad - .45)), new(xx, yy), new(xx - 10 * Math.Cos(rad + .45), yy - 10 * Math.Sin(rad + .45))], Ink.Blue, 2.2);
        c.DrawEllipse(Ink.B(Ink.Blue), Ink.P(Ink.Paper, 1.5), new(), 4, 4);
        Ink.Label(c, Angle.ToString("+0;-0;0") + "°", 10, -19, 13, Ink.Blue);
    }
}

