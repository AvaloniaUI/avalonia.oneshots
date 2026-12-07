using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.Controls;

/// <summary>
/// The wallboard's architectural section: all seven storeys cut open side by side, every bed drawn in elevation
/// at its place along the building, with working lifts and a light for each status change.
/// </summary>
public sealed class SectionView : AnimatedControl
{
    public static readonly StyledProperty<Simulation?> SimulationProperty =
        AvaloniaProperty.Register<SectionView, Simulation?>(nameof(Simulation));
    public static readonly StyledProperty<int> CurrentLevelProperty =
        AvaloniaProperty.Register<SectionView, int>(nameof(CurrentLevel), -1);
    public Simulation? Simulation { get => GetValue(SimulationProperty); set => SetValue(SimulationProperty, value); }
    public int CurrentLevel { get => GetValue(CurrentLevelProperty); set => SetValue(CurrentLevelProperty, value); }

    public event Action<int>? FloorClicked;

    protected override int FrameDivider => 2;
    readonly double[] _grow = new double[7];
    static readonly Cursor Hand = new(StandardCursorType.Hand);

    double Gutter => Bounds.Width < 640 ? 34 : 76;
    double RightGutter => Bounds.Width < 640 ? 44 : 92;

    /// <summary>Band heights: the current floor gets a little more room.</summary>
    (double Top, double Height)[] Bands()
    {
        double roof = Math.Max(26, Bounds.Height * 0.07), ground = Math.Max(22, Bounds.Height * 0.06);
        double avail = Bounds.Height - roof - ground;
        double total = 7 + _grow.Sum() * 0.8;
        var res = new (double, double)[7];
        double y = roof;
        for (int lv = 6; lv >= 0; lv--)
        {
            double h = avail * (1 + _grow[lv] * 0.8) / total;
            res[lv] = (y, h);
            y += h;
        }
        return res;
    }

    protected override bool Animate()
    {
        for (int i = 0; i < 7; i++)
        {
            double target = i == CurrentLevel ? 1 : 0;
            _grow[i] += (target - _grow[i]) * 0.18;
        }
        return true;
    }

    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        if (w < 10 || h < 10) return;
        dc.FillRectangle(Palette.Brush(Palette.Paper), new Rect(0, 0, w, h));
        if (Simulation is not { } sim) return;
        double t = Environment.TickCount64 / 1000.0;
        long now = Environment.TickCount64;
        double left = Gutter, right = w - RightGutter;
        double sx = (right - left) / Hospital.Width;
        var bands = Bands();
        var ink = Palette.Ink;
        var hair = Palette.Pen(Palette.WithAlpha(ink, 0.35), 1);
        var line = Palette.Pen(ink, 1.6);

        // sky hatching and ground
        double groundY = bands[0].Top + bands[0].Height;
        dc.FillRectangle(Palette.Brush(Palette.Lawn), new Rect(0, groundY, w, h - groundY));
        dc.DrawLine(Palette.Pen(ink, 2), new Point(0, groundY), new Point(w, groundY));
        for (double x = 8; x < w; x += 14) dc.DrawLine(hair, new Point(x, groundY + 6), new Point(x - 6, h));
        // trees either side
        foreach (var tx in new[] { left * 0.45, w - RightGutter * 0.45 })
        {
            dc.FillRectangle(Palette.Brush(Palette.Ink2), new Rect(tx - 1, groundY - 16, 2, 16));
            dc.DrawEllipse(Palette.Brush(Palette.Tree), Palette.Pen(Palette.TreeDeep, 1), new Point(tx, groundY - 22), 11, 13);
        }

        // roof plant and helipad
        double roofY = bands[6].Top;
        dc.FillRectangle(Palette.Brush(Palette.ButterDeep), new Rect(left - 4, roofY - 6, right - left + 8, 6));
        dc.DrawRectangle(Palette.Brush(Palette.Facility), line, new Rect(left + sx * 35, roofY - 20, sx * 6, 14));
        dc.DrawEllipse(null, Palette.Pen(ink, 1.2), new Point(left + sx * 60, roofY - 8), sx * 4, 2.5);
        Text.Draw(dc, "H", Palette.JostSemi, 10, ink, new Point(left + sx * 60, roofY - 13), 0.5, 0.5);
        dc.DrawLine(Palette.Pen(ink, 1), new Point(left + sx * 12, roofY - 6), new Point(left + sx * 12, roofY - 22));
        dc.DrawEllipse(Palette.Brush(Palette.MarkerOf(BedStatus.Maintenance)), null, new Point(left + sx * 12, roofY - 23), 2 + Math.Sin(t * 3), 2 + Math.Sin(t * 3));

        for (int lv = 6; lv >= 0; lv--)
        {
            var (top, bh) = bands[lv];
            var floor = sim.Hospital.Floors[lv];
            bool current = lv == CurrentLevel;
            var bandRect = new Rect(left, top, right - left, bh);
            dc.FillRectangle(Palette.Brush(current ? Palette.ButterPale : Palette.Ivory), bandRect);

            // department tints along the section, by room x extent
            foreach (var room in floor.Rooms.Where(r => r.Department is not null && r.HasBeds))
            {
                var rr = new Rect(left + room.Bounds.Left * sx, top + (room.North ? 3 : bh * 0.5), room.Bounds.Width * sx, bh * 0.5 - 3);
                dc.FillRectangle(Palette.Brush(room.Department!.Tint, current ? 0.55 : 0.35), rr.Deflate(new Thickness(1, 0)));
            }
            // structural grid
            for (int gx = 0; gx <= 76; gx += 8)
                dc.DrawLine(Palette.Pen(Palette.WithAlpha(ink, 0.10), 1), new Point(left + gx * sx, top), new Point(left + gx * sx, top + bh));

            // beds in elevation, back rows first
            double bedScale = Math.Clamp(Math.Min(sx * 1.9, bh * 0.22) / 1.9, 2, 14);
            foreach (var b in floor.Beds.OrderBy(b => SubRow(b)))
            {
                int row = SubRow(b);
                double baseY = top + bh * (row switch { 0 => 0.30, 1 => 0.44, 2 => 0.80, _ => 0.94 }) - 2;
                DrawBed(dc, new Point(left + b.Position.X * sx, baseY), bedScale, b, now, row % 2 == 0 ? 0.75 : 1);
            }

            // slab
            dc.FillRectangle(Palette.Brush(current ? Palette.ButterDeep : Palette.Butter), new Rect(left - 4, top + bh - 4, right - left + 8, 4));
            dc.DrawLine(line, new Point(left - 4, top + bh), new Point(right + 4, top + bh));
            dc.DrawLine(hair, new Point(left, top), new Point(left, top + bh));
            dc.DrawLine(hair, new Point(right, top), new Point(right, top + bh));

            // numeral and occupancy
            double big = Math.Clamp(bh * 0.52, 14, 64);
            Text.Draw(dc, floor.Numeral, current ? Palette.JostSemi : Palette.JostLight, big, current ? ink : Palette.Ink2, new Point(left - 10, top + bh / 2), 1, 0.5);
            double occ = sim.Occupancy(floor.Beds);
            Text.Draw(dc, $"{occ:P0}", Palette.JostMedium, Math.Clamp(bh * 0.32, 11, 34), ink, new Point(right + 10, top + bh / 2 - (Bounds.Width < 640 ? 0 : 6)), 0, 0.5);
            if (Bounds.Width >= 640)
            {
                int free = floor.Beds.Count(b => b.Status == BedStatus.Available);
                Text.Draw(dc, $"{free} free", Palette.Fira, 11, Palette.Ink2, new Point(right + 10, top + bh / 2 + Math.Clamp(bh * 0.2, 9, 22)), 0, 0.5);
            }
            if (current)
            {
                dc.DrawRectangle(null, Palette.Pen(ink, 2.2), bandRect.Inflate(new Thickness(6, 1)));
                Text.Draw(dc, floor.Title.ToUpperInvariant(), Palette.JostMedium, Math.Clamp(bh * 0.14, 9, 13), ink, new Point(left + 8, top + 10), 0, 0.5);
            }
        }

        // lift shafts, with cars moving between floors
        for (int l = 0; l < 2; l++)
        {
            double x0 = left + (35.6 + l * 2.8) * sx, x1 = x0 + 2.2 * sx;
            dc.FillRectangle(Palette.Brush(Palette.Facility), new Rect(x0, bands[6].Top, x1 - x0, groundY - bands[6].Top));
            dc.DrawLine(hair, new Point(x0, bands[6].Top), new Point(x0, groundY));
            dc.DrawLine(hair, new Point(x1, bands[6].Top), new Point(x1, groundY));
            double lvF = HospitalModel.LiftLevel(l, t);
            int lo = (int)Math.Floor(lvF), hi = Math.Min(6, lo + 1);
            double f = lvF - lo;
            double yLo = bands[lo].Top + bands[lo].Height, yHi = bands[hi].Top + bands[hi].Height;
            double carBottom = yLo + (yHi - yLo) * f;
            double carH = Math.Min(bands[lo].Height, bands[hi].Height) * 0.7;
            var car = new Rect(x0 + 1, carBottom - carH - 2, x1 - x0 - 2, carH);
            dc.DrawRectangle(Palette.Brush(Palette.Butter), Palette.Pen(ink, 1.2), car, 2, 2);
            dc.DrawLine(Palette.Pen(Palette.WithAlpha(ink, 0.5), 1), new Point(car.Center.X, bands[6].Top), new Point(car.Center.X, car.Top));
        }
    }

    /// <summary>0/1 = north rooms (back, front), 2/3 = south rooms (back, front).</summary>
    static int SubRow(Bed b) => b.Position.Y < Hospital.CorridorTop ? (b.Position.Y < 5.5 ? 0 : 1) : (b.Position.Y < 20.5 ? 2 : 3);

    static void DrawBed(DrawingContext dc, Point foot, double s, Bed b, long now, double alpha)
    {
        double w = 1.9 * s;
        double x = foot.X - w / 2, y = foot.Y;
        var frame = Palette.Brush(Palette.Ink2, alpha);
        dc.FillRectangle(frame, new Rect(x + 0.1 * s, y - 0.45 * s, Math.Max(1, 0.08 * s), 0.45 * s));
        dc.FillRectangle(frame, new Rect(x + w - 0.2 * s, y - 0.45 * s, Math.Max(1, 0.08 * s), 0.45 * s));
        dc.FillRectangle(frame, new Rect(x, y - 0.55 * s, w, Math.Max(1, 0.1 * s)));
        double tChange = BedPainter.ChangeProgress(b, now);
        var bedding = BedPainter.Bedding(b, tChange);
        dc.FillRectangle(Palette.Brush(Colors.White, alpha), new Rect(x + 0.05 * s, y - 0.85 * s, w - 0.1 * s, 0.3 * s));
        if (b.Status != BedStatus.Available)
            dc.FillRectangle(Palette.Brush(bedding, alpha), new Rect(x + 0.55 * s, y - 0.9 * s, w - 0.65 * s, 0.32 * s));
        if (b.Status == BedStatus.Occupied)
            dc.DrawEllipse(Palette.Brush(Color.Parse("#E7C3A2"), alpha), null, new Point(x + 0.32 * s, y - 0.98 * s), 0.18 * s, 0.18 * s);
        dc.FillRectangle(frame, new Rect(x - 0.02 * s, y - 1.05 * s, Math.Max(1, 0.1 * s), 0.6 * s));
        // status light
        var m = Palette.MarkerOf(b.Status);
        var at = new Point(foot.X + w * 0.3, y - 1.35 * s);
        if (tChange < 1)
        {
            double r = (0.3 + tChange * 1.6) * s;
            dc.DrawEllipse(null, Palette.Pen(Palette.WithAlpha(m, 1 - tChange), 1.4), at, r, r);
        }
        if (s > 4) dc.DrawEllipse(BedPainter.Glow(m), null, at, 0.5 * s, 0.5 * s);
        dc.DrawEllipse(Palette.Brush(m, alpha), null, at, Math.Max(1.2, 0.16 * s), Math.Max(1.2, 0.16 * s));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        var bands = Bands();
        for (int lv = 0; lv < 7; lv++)
            if (p.Y >= bands[lv].Top && p.Y < bands[lv].Top + bands[lv].Height) { FloorClicked?.Invoke(lv); return; }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var b = Bands();
        Cursor = e.GetPosition(this).Y > b[6].Top && e.GetPosition(this).Y < b[0].Top + b[0].Height ? Hand : Cursor.Default;
    }
}
