using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Atrium.Models;
using Atrium.Rendering;
using Atrium.ViewModels;

namespace Atrium.Controls;

/// <summary>
/// The bed turnover track: discharge due → awaiting clean → cleaning → inspection → available.
/// Each bed is a small illustrated cot that slides along the track as its stage changes.
/// </summary>
public sealed class TurnoverTrack : AnimatedControl
{
    public static readonly StyledProperty<TurnoverViewModel?> ModelProperty =
        AvaloniaProperty.Register<TurnoverTrack, TurnoverViewModel?>(nameof(Model));
    public TurnoverViewModel? Model { get => GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    public event Action<Bed>? DueBedClicked;

    static readonly string[] Lanes = ["Discharge due", "Awaiting clean", "Cleaning", "Inspection", "Available"];
    static readonly Color[] LaneTint =
    [
        Palette.MarkerOf(BedStatus.Occupied), Palette.MarkerOf(BedStatus.Reserved), Palette.MarkerOf(BedStatus.Cleaning),
        Palette.MarkerOf(BedStatus.Maintenance), Palette.MarkerOf(BedStatus.Available),
    ];

    static readonly Cursor Hand = new(StandardCursorType.Hand);
    const double CellW = 92, CellH = 74, Head = 40, LaneLabel = 26;
    readonly Dictionary<Bed, Point> _shown = new();
    readonly List<(Rect Box, Bed Bed, TurnoverJob? Job)> _hits = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last;
    double _wantH = 260;
    bool _rows;

    protected override int FrameDivider => 2;

    IEnumerable<(Bed Bed, TurnoverJob? Job, int Lane)> Items()
    {
        if (Model is not { } m) yield break;
        foreach (var b in m.DischargeDue) yield return (b, null, 0);
        foreach (var j in m.Main.Sim.Turnover.OrderBy(j => j.DischargedAt))
            yield return (j.Bed, j, j.Stage switch
            {
                TurnoverStage.AwaitingClean => 1,
                TurnoverStage.Cleaning => 2,
                TurnoverStage.Inspection => 3,
                TurnoverStage.Ready => 4,
                _ => 0,
            });
    }

    /// <summary>Wide: five columns. Narrow: five stacked rows that wrap.</summary>
    (List<Rect> Lanes, Dictionary<Bed, Point> Slots, double Height) Layout(double width)
    {
        var items = Items().ToList();
        var lanes = new List<Rect>();
        var slots = new Dictionary<Bed, Point>();
        _rows = width < 620;
        if (!_rows)
        {
            double cw = width / 5;
            int perRow = Math.Max(1, (int)((cw - 8) / CellW));
            int maxRows = 1;
            for (int l = 0; l < 5; l++)
            {
                var inLane = items.Where(i => i.Lane == l).ToList();
                for (int k = 0; k < inLane.Count; k++)
                {
                    int r = k / perRow, c = k % perRow;
                    double used = Math.Min(perRow, inLane.Count) * CellW;
                    slots[inLane[k].Bed] = new Point(l * cw + (cw - used) / 2 + c * CellW, Head + 10 + r * CellH);
                    maxRows = Math.Max(maxRows, r + 1);
                }
            }
            double h = Head + 10 + maxRows * CellH + 12;
            for (int l = 0; l < 5; l++) lanes.Add(new Rect(l * width / 5, 0, width / 5, h));
            return (lanes, slots, h);
        }
        else
        {
            int perRow = Math.Max(1, (int)((width - 12) / CellW));
            double y = 0;
            for (int l = 0; l < 5; l++)
            {
                var inLane = items.Where(i => i.Lane == l).ToList();
                int rows = Math.Max(1, (inLane.Count + perRow - 1) / perRow);
                for (int k = 0; k < inLane.Count; k++)
                    slots[inLane[k].Bed] = new Point(6 + (k % perRow) * CellW, y + LaneLabel + (k / perRow) * CellH);
                double h = LaneLabel + rows * CellH + 6;
                lanes.Add(new Rect(0, y, width, h));
                y += h;
            }
            return (lanes, slots, y);
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, _wantH);

    protected override bool Animate()
    {
        if (Bounds.Width <= 0) return false;
        var (_, _, h) = Layout(Bounds.Width);
        if (Math.Abs(h - _wantH) > 0.5) { _wantH = h; InvalidateMeasure(); }
        return true;
    }

    public override void Render(DrawingContext dc)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _last, 0, 0.2);
        _last = now;
        if (Model is not { } m) return;
        var sim = m.Main.Sim;
        var (lanes, slots, _) = Layout(Bounds.Width);

        // lanes
        for (int l = 0; l < 5; l++)
        {
            var r = lanes[l];
            dc.FillRectangle(Palette.Brush(l % 2 == 0 ? Palette.Paper : Palette.Ivory), r);
            var line = Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.18), 1);
            if (!_rows)
            {
                if (l > 0) dc.DrawLine(line, r.TopLeft, r.BottomLeft);
                dc.FillRectangle(Palette.Brush(LaneTint[l]), new Rect(r.X + 12, 14, 8, 8));
                Text.Draw(dc, Lanes[l].ToUpperInvariant(), Palette.JostMedium, 11, Palette.Ink, new Point(r.X + 26, 18), 0, 0.5);
                // the track arrow between lanes
                if (l < 4) DrawChevron(dc, new Point(r.Right, 18));
            }
            else
            {
                if (l > 0) dc.DrawLine(line, r.TopLeft, r.TopRight);
                dc.FillRectangle(Palette.Brush(LaneTint[l]), new Rect(8, r.Y + 9, 8, 8));
                Text.Draw(dc, Lanes[l].ToUpperInvariant(), Palette.JostMedium, 11, Palette.Ink, new Point(22, r.Y + 13), 0, 0.5);
            }
        }

        // beds glide to their slots
        double k = 1 - Math.Exp(-dt * 5);
        foreach (var gone in _shown.Keys.Where(b => !slots.ContainsKey(b)).ToList()) _shown.Remove(gone);
        _hits.Clear();
        var items = Items().ToList();
        foreach (var (bed, job, lane) in items)
        {
            if (!slots.TryGetValue(bed, out var target)) continue;
            var p = _shown.TryGetValue(bed, out var s) ? new Point(s.X + (target.X - s.X) * k, s.Y + (target.Y - s.Y) * k) : target;
            _shown[bed] = p;
            var box = new Rect(p.X, p.Y, CellW - 8, CellH - 8);
            _hits.Add((box, bed, job));
            DrawCard(dc, box, bed, job, lane, sim, now, job is not null && job == m.SelectedJob);
        }

        if (items.Count == 0)
            Text.Draw(dc, "No beds in turnover", Palette.Fira, 13, Palette.Ink3, new Point(Bounds.Width / 2, Bounds.Height / 2), 0.5, 0.5);
    }

    static void DrawChevron(DrawingContext dc, Point at)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(at + new Vector(-4, -5), false);
            c.LineTo(at + new Vector(1, 0));
            c.LineTo(at + new Vector(-4, 5));
        }
        dc.DrawGeometry(null, Palette.Pen(Palette.Ink3, 1.4), g);
    }

    static void DrawCard(DrawingContext dc, Rect box, Bed bed, TurnoverJob? job, int lane, Simulation sim, double now, bool selected)
    {
        if (selected)
            dc.DrawRectangle(Palette.Brush(Palette.ButterPale), Palette.Pen(Palette.Ink, 1.4), box.Inflate(2), 6, 6);

        // a small elevation of the bed: legs, frame, mattress, blanket by stage, pillow
        double cx = box.X + box.Width / 2, by = box.Y + 30;
        double w = 50;
        var frame = Palette.Brush(Palette.Ink2);
        dc.FillRectangle(frame, new Rect(cx - w / 2 + 3, by, 2.2, 8));
        dc.FillRectangle(frame, new Rect(cx + w / 2 - 5, by, 2.2, 8));
        dc.FillRectangle(frame, new Rect(cx - w / 2, by - 2, w, 3));
        dc.FillRectangle(frame, new Rect(cx - w / 2 - 1, by - 15, 3, 15));
        var mattress = new Rect(cx - w / 2 + 2, by - 9, w - 4, 7);
        dc.DrawRectangle(Palette.Brush(Colors.White), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.6), 0.8), mattress, 2, 2);
        var blanket = lane switch
        {
            0 => Palette.BeddingOf(BedStatus.Occupied),
            1 => Palette.Shade(Palette.BeddingOf(BedStatus.Cleaning), 0.9),
            2 => Palette.BeddingOf(BedStatus.Cleaning),
            3 => Palette.Lerp(Palette.BeddingOf(BedStatus.Cleaning), Colors.White, 0.5),
            _ => Colors.White,
        };
        if (lane < 4) dc.DrawRectangle(Palette.Brush(blanket), null, new Rect(cx - w / 2 + 14, by - 10, w - 18, 8), 2, 2);
        dc.DrawRectangle(Palette.Brush(Palette.Ivory), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.5), 0.6), new Rect(cx - w / 2 + 3, by - 13, 10, 5), 2, 2);
        if (lane == 0)
            dc.DrawEllipse(Palette.Brush(Color.Parse("#E7B892")), null, new Point(cx - w / 2 + 9, by - 14), 3.4, 3.4);

        // status light, pulsing while work is under way
        var light = LaneTint[lane];
        double pulse = lane is 2 or 3 ? 0.5 + 0.5 * Math.Sin(now * 4 + bed.Code.Length) : 1;
        dc.DrawEllipse(BedPainter.Glow(light), null, new Point(cx + w / 2 - 4, by - 22), 7 + pulse * 2, 7 + pulse * 2);
        dc.DrawEllipse(Palette.Brush(light), Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.6), 0.7), new Point(cx + w / 2 - 4, by - 22), 3.2, 3.2);

        Text.Draw(dc, bed.Code, Palette.JostSemi, 11, Palette.Ink, new Point(box.X + 2, box.Y + 5), 0, 0.5);

        // progress through cleaning or inspection
        if (job is not null && lane is 2 or 3)
        {
            double total = lane == 2 ? job.CleanMinutes : job.InspectMinutes;
            double t = Math.Clamp((sim.Now - job.StageStarted).TotalMinutes / Math.Max(1, total), 0, 1);
            var track = new Rect(box.X + 4, by + 11, box.Width - 8, 3);
            dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.Ink, 0.12)), track);
            dc.FillRectangle(Palette.Brush(light), new Rect(track.X, track.Y, track.Width * t, track.Height));
        }

        // housekeeper token
        if (job?.Housekeeper is { } hk && lane is 1 or 2)
        {
            var at = new Point(box.Right - 9, box.Y + 6);
            dc.DrawEllipse(Palette.Brush(hk.Tint), Palette.Pen(Palette.Ink, 0.8), at, 8, 8);
            Text.Draw(dc, hk.Initials, Palette.JostSemi, 8, Palette.Ink, at, 0.5, 0.5);
        }

        string eta = lane switch
        {
            0 => bed.Patient?.ExpectedDischarge is { } d ? $"due {d:HH:mm}" : "",
            4 => job?.ReadyAt is { } r ? $"ready {r:HH:mm}" : "ready",
            _ => job is null ? "" : $"est. {job.EstimatedReady:HH:mm}",
        };
        Text.Draw(dc, eta, Palette.Fira, 10, Palette.Ink2, new Point(box.X + 2, box.Bottom - 6), 0, 0.5);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Model is not { } m) return;
        var p = e.GetPosition(this);
        foreach (var (box, bed, job) in _hits)
        {
            if (!box.Inflate(2).Contains(p)) continue;
            if (job is not null) m.SelectedJob = job;
            else DueBedClicked?.Invoke(bed);
            InvalidateVisual();
            return;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        Cursor = _hits.Any(h => h.Box.Contains(p)) ? Hand : Cursor.Default;
    }
}
