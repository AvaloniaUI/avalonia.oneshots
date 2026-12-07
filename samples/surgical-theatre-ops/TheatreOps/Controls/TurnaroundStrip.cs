using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Timeline comparison: for each theatre, a chosen historical day (upper lane) above today's
/// plan (lower lane), with preparation, surgery and turnaround segments.
/// </summary>
public sealed class TurnaroundStrip : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<TurnaroundStrip, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<HistoryDay?> DayProperty = AvaloniaProperty.Register<TurnaroundStrip, HistoryDay?>(nameof(Day));

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public HistoryDay? Day { get => GetValue(DayProperty); set => SetValue(DayProperty, value); }

    static TurnaroundStrip()
    {
        AffectsRender<TurnaroundStrip>(HospitalProperty, DayProperty);
    }

    private const double RowH = 30;
    private const double HeaderH = 26;

    protected override Size MeasureOverride(Size availableSize)
    {
        var n = Hospital?.Theatres.Count ?? 12;
        var w = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        return new Size(w, HeaderH + n * RowH + 4);
    }

    public override void Render(DrawingContext dc)
    {
        var h = Hospital;
        var day = Day;
        var size = Bounds.Size;
        if (h == null || day == null || size.Width < 60) return;
        var label = size.Width < 500 ? 38 : 58;
        var start = 7.5 * 60;
        var end = 20.5 * 60;
        var ppm = (size.Width - label - 6) / (end - start);
        double X(double m) => label + (Math.Clamp(m, start, end) - start) * ppm;

        for (var m = 8 * 60.0; m <= 20 * 60; m += 60)
        {
            var x = X(m);
            dc.DrawLine(Draw.Pen(Palette.RuleFaint, 1), new Point(x, HeaderH - 4), new Point(x, size.Height));
            if (ppm * 60 > 34 || ((int)(m / 60)) % 2 == 0)
                Draw.TextAt(dc, Clock.Format(m), x, 4, 10, Palette.Muted, FontWeight.SemiBold, display: true, align: TextAlignment.Center);
        }

        for (var i = 0; i < h.Theatres.Count; i++)
        {
            var t = h.Theatres[i];
            var y = HeaderH + i * RowH;
            Draw.TextAt(dc, $"T{t.Code}", 2, y + 7, 12, Palette.Cobalt, FontWeight.Bold, display: true);
            if (label > 40) Draw.TextAt(dc, t.Speciality.Code, 30, y + 9, 9, Palette.Muted, FontWeight.Bold);

            // Historical day
            var hd = day.Theatres.FirstOrDefault(x => x.Theatre == t.Number);
            if (hd != null && hd.Segments.Count == 0)
                Draw.TextAt(dc, "Closed · weekend list", X(8 * 60) + 4, y + 2, 9.5, Palette.Muted, FontWeight.SemiBold);
            if (hd != null)
                foreach (var seg in hd.Segments)
                {
                    var r = new Rect(X(seg.Start), y + 3, Math.Max(1, X(seg.End) - X(seg.Start)), 11);
                    switch (seg.Kind)
                    {
                        case 0:
                            Draw.Fill(dc, r, Palette.Mix(seg.Spec.Color, Palette.Paper, 0.6));
                            Draw.Hatch(dc, r, Palette.WithAlpha(seg.Spec.Color, 0.8), 4, 0.7);
                            break;
                        case 1:
                            Draw.Fill(dc, r, seg.Spec.Color);
                            break;
                        default:
                            Draw.Fill(dc, r, Palette.Apricot);
                            if (r.Width > 22) Draw.TextAt(dc, $"{seg.End - seg.Start:0}", r.Center.X, r.Y - 0.5, 9, Palette.Ink, FontWeight.Bold, align: TextAlignment.Center);
                            break;
                    }
                }

            // Today's plan
            var cases = t.Cases.OrderBy(c => c.Start).ToList();
            for (var k = 0; k < cases.Count; k++)
            {
                var c = cases[k];
                var c0 = c.Start;
                var prep = new Rect(X(c0), y + 16, Math.Max(1, c.PrepMinutes * ppm), 9);
                var op = new Rect(X(c0 + c.PrepMinutes), y + 16, Math.Max(1, c.DurationMinutes * ppm), 9);
                dc.DrawRectangle(null, Draw.Pen(c.Speciality.Color, 1), prep.Deflate(0.5));
                dc.DrawRectangle(Palette.Brush(Palette.Mix(c.Speciality.Color, Palette.Paper, 0.55)), Draw.Pen(c.Speciality.Color, 1), op.Deflate(0.5));
                var turnStart = c.Start + c.PrepMinutes + c.DurationMinutes;
                var next = k + 1 < cases.Count ? cases[k + 1].Start : turnStart + c.HandoverMinutes + c.CleaningMinutes;
                var tr = new Rect(X(turnStart), y + 16, Math.Max(1, X(next) - X(turnStart)), 9);
                dc.DrawRectangle(null, Draw.Pen(Palette.Apricot, 1, true), tr.Deflate(0.5));
            }

            dc.DrawLine(Draw.Pen(Palette.RuleFaint, 0.8), new Point(0, y + RowH - 1), new Point(size.Width, y + RowH - 1));
        }
    }
}
