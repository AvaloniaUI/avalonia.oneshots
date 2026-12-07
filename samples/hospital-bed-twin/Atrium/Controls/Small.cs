using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.Controls;

/// <summary>
/// Breakpoint flags. Container queries in <c>MainView</c> set them on a probe element; code copies them on to the
/// layout root, where they inherit down so ordinary styles can select on them.
/// </summary>
public sealed class Responsive
{
    /// <summary>Narrower than 1100 px: the floor directory becomes a drawer and the inspector an overlay.</summary>
    public static readonly AttachedProperty<bool> MediumProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Medium", inherits: true);
    /// <summary>Narrower than 720 px: single column, compact header.</summary>
    public static readonly AttachedProperty<bool> NarrowProperty =
        AvaloniaProperty.RegisterAttached<Responsive, Control, bool>("Narrow", inherits: true);

    Responsive() { }
    public static bool GetMedium(Control c) => c.GetValue(MediumProperty);
    public static void SetMedium(Control c, bool v) => c.SetValue(MediumProperty, v);
    public static bool GetNarrow(Control c) => c.GetValue(NarrowProperty);
    public static void SetNarrow(Control c, bool v) => c.SetValue(NarrowProperty, v);
}

/// <summary>A control that redraws on animation frames while it is visible.</summary>
public abstract class AnimatedControl : Control
{
    bool _requested;
    int _frame;
    protected virtual int FrameDivider => 2;
    protected long Now => Environment.TickCount64;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Request();
    }

    void Request()
    {
        if (_requested || TopLevel.GetTopLevel(this) is not { } top) return;
        _requested = true;
        top.RequestAnimationFrame(_ =>
        {
            _requested = false;
            if (TopLevel.GetTopLevel(this) is null) return;
            if (IsEffectivelyVisible && Bounds.Width > 0 && ++_frame % FrameDivider == 0 && Animate()) InvalidateVisual();
            Request();
        });
    }

    /// <summary>Advances any animation; return true to redraw.</summary>
    protected virtual bool Animate() => true;
}

/// <summary>A miniature axonometric silhouette of one floor, with department tints and a dot per bed.</summary>
public sealed class FloorSilhouette : Control
{
    public static readonly StyledProperty<Floor?> FloorProperty = AvaloniaProperty.Register<FloorSilhouette, Floor?>(nameof(Floor));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<FloorSilhouette, int>(nameof(Revision));
    public static readonly StyledProperty<bool> IsCurrentProperty = AvaloniaProperty.Register<FloorSilhouette, bool>(nameof(IsCurrent));
    public Floor? Floor { get => GetValue(FloorProperty); set => SetValue(FloorProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    public bool IsCurrent { get => GetValue(IsCurrentProperty); set => SetValue(IsCurrentProperty, value); }
    static FloorSilhouette() => AffectsRender<FloorSilhouette>(FloorProperty, RevisionProperty, IsCurrentProperty);

    static readonly Proj Pr = new(18, 48);

    public override void Render(DrawingContext dc)
    {
        if (Floor is not { } f) return;
        var corners = new[] { Pr.P(0, 0, 0), Pr.P(Hospital.Width, 0, 0), Pr.P(Hospital.Width, Hospital.Depth, 0), Pr.P(0, Hospital.Depth, 0), Pr.P(0, Hospital.Depth, -2.2), Pr.P(Hospital.Width, Hospital.Depth, -2.2) };
        double minX = corners.Min(p => p.X), maxX = corners.Max(p => p.X), minY = corners.Min(p => p.Y), maxY = corners.Max(p => p.Y);
        double s = Math.Min((Bounds.Width - 2) / (maxX - minX), (Bounds.Height - 2) / (maxY - minY));
        var m = Matrix.CreateTranslation(-minX, -minY) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(1, 1);
        using var t = dc.PushTransform(m);
        double px = 1 / s;
        var b = new Batch();
        var foot = new Rect(0, 0, Hospital.Width, Hospital.Depth);
        b.Box(Pr, foot, -2.2, 0, Palette.Corridor, Palette.ButterDeep, IsCurrent ? Palette.ButterDeep : Palette.Butter, Palette.WithAlpha(Palette.Ink, 0.75), 0.8);
        foreach (var r in f.Rooms)
            Geo.Top(b.Ctx(r.Department is { } d && r.HasBeds ? Palette.Lerp(Palette.Ivory, d.Tint, 0.75) : Palette.Facility, Palette.WithAlpha(Palette.Ink, 0.35), 0.5), Pr, r.Bounds.Deflate(0.25), 0.01);
        var ops = new List<ArtOp>();
        b.Close(ops);
        foreach (var o in ops) dc.DrawGeometry(o.Fill, o.PenPx > 0 ? Palette.Pen(o.Pen, o.PenPx * px) : null, o.Geometry);
        foreach (var bed in f.Beds)
            dc.DrawEllipse(Palette.Brush(Palette.MarkerOf(bed.Status)), null, Pr.P(bed.Position, 0.02), 0.85, 0.85);
    }
}

/// <summary>A segmented occupancy indicator: one segment per bed, grouped by ward.</summary>
public sealed class SegmentBar : Control
{
    public static readonly StyledProperty<Floor?> FloorProperty = AvaloniaProperty.Register<SegmentBar, Floor?>(nameof(Floor));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<SegmentBar, int>(nameof(Revision));
    public Floor? Floor { get => GetValue(FloorProperty); set => SetValue(FloorProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }
    static SegmentBar() => AffectsRender<SegmentBar>(FloorProperty, RevisionProperty);

    public override void Render(DrawingContext dc)
    {
        if (Floor is not { } f || f.Beds.Count == 0) return;
        double gap = 3;
        int n = f.Beds.Count;
        double w = (Bounds.Width - gap * (f.Wards.Count - 1)) / n;
        double x = 0;
        foreach (var ward in f.Wards)
        {
            foreach (var b in ward.Beds.OrderBy(b => b.Status))
            {
                var c = b.Status == BedStatus.Available ? Palette.MarkerOf(BedStatus.Available) : b.Status == BedStatus.Occupied ? Palette.Ink2 : Palette.MarkerOf(b.Status);
                dc.FillRectangle(Palette.Brush(c, b.Status == BedStatus.Occupied ? 0.8 : 1), new Rect(x, 0, Math.Max(0.5, w - (w > 3 ? 0.8 : 0.3)), Bounds.Height));
                x += w;
            }
            x += gap;
        }
    }
}

/// <summary>An enlarged illustration of one room, with its furniture and beds at full detail.</summary>
public sealed class RoomIllustration : AnimatedControl
{
    public static readonly StyledProperty<Room?> RoomProperty = AvaloniaProperty.Register<RoomIllustration, Room?>(nameof(Room));
    public static readonly StyledProperty<Bed?> SelectedBedProperty = AvaloniaProperty.Register<RoomIllustration, Bed?>(nameof(SelectedBed));
    public Room? Room { get => GetValue(RoomProperty); set => SetValue(RoomProperty, value); }
    public Bed? SelectedBed { get => GetValue(SelectedBedProperty); set => SetValue(SelectedBedProperty, value); }
    public event Action<Bed>? BedClicked;

    static readonly Proj Pr = new(28, 44);
    List<ArtOp>? _under, _over;
    Room? _built;
    readonly Dictionary<Bed, BedArt> _beds = new();
    Matrix _m = Matrix.Identity;
    double _scale = 1;

    protected override int FrameDivider => 3;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RoomProperty || change.Property == SelectedBedProperty) InvalidateVisual();
    }

    void Build(Room r)
    {
        var under = new Batch(); var over = new Batch();
        FloorArt.BuildRoom(r, Pr, under, over);
        _under = new(); _over = new();
        under.Close(_under); over.Close(_over);
        _beds.Clear();
        foreach (var b in r.Beds) _beds[b] = BedArt.Build(b, Pr);
        _built = r;
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Palette.Brush(Palette.Paper), new Rect(Bounds.Size));
        if (Room is not { } r) return;
        if (_built != r) Build(r);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (x, y) in new[] { (r.Bounds.Left, r.Bounds.Top), (r.Bounds.Right, r.Bounds.Top), (r.Bounds.Left, r.Bounds.Bottom), (r.Bounds.Right, r.Bounds.Bottom) })
            foreach (var z in new[] { 0.0, FloorArt.WallBack })
            {
                var p = Pr.P(x, y, z);
                minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
            }
        double pad = 14;
        _scale = Math.Min((Bounds.Width - pad * 2) / (maxX - minX), (Bounds.Height - pad * 2) / (maxY - minY));
        double ox = (Bounds.Width - (maxX - minX) * _scale) / 2, oy = (Bounds.Height - (maxY - minY) * _scale) / 2;
        _m = Matrix.CreateTranslation(-minX, -minY) * Matrix.CreateScale(_scale, _scale) * Matrix.CreateTranslation(ox, oy);
        double px = 1 / _scale;
        long now = Now;
        using (dc.PushTransform(_m))
        {
            foreach (var o in _under!) dc.DrawGeometry(o.Fill, o.PenPx > 0 && o.Pen.A > 0 ? Palette.Pen(o.Pen, o.PenPx * px) : null, o.Geometry);
            foreach (var b in r.Beds.OrderBy(b => Pr.Depth(b.Position.X, b.Position.Y)))
                BedPainter.Draw(dc, _beds[b], _scale, 2, now, Pr.CosP, false);
            foreach (var o in _over!) dc.DrawGeometry(o.Fill, o.PenPx > 0 && o.Pen.A > 0 ? Palette.Pen(o.Pen, o.PenPx * px) : null, o.Geometry);
            if (SelectedBed is { } sb && _beds.TryGetValue(sb, out var sa))
                dc.DrawGeometry(null, Palette.Pen(Palette.Ink, 2 * px), sa.Mattress);
        }
        foreach (var b in r.Beds)
        {
            var top = _m.Transform(_beds[b].Top);
            BedPainter.DrawBadge(dc, top, b.Status, 16);
            Text.Draw(dc, b.Code[^1..], Palette.JostSemi, 10, Palette.Ink, top + new Vector(12, -1), 0, 0.5);
        }
    }

    protected override bool Animate() => Room?.Beds.Any(b => Now - b.ChangedTick < BedPainter.AnimMs + 200) ?? false || Room?.HasBeds == true;

    protected override void OnPointerReleased(Avalonia.Input.PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Room is null || !_m.TryInvert(out var inv)) return;
        var u = inv.Transform(e.GetPosition(this));
        var w = Pr.Inverse(u, BedArt.MattressH);
        foreach (var b in Room.Beds)
        {
            Vector d = w - b.Position;
            if (Math.Abs(Vector.Dot(d, b.HeadDir)) < b.Length / 2 + 0.3 && Math.Abs(Vector.Dot(d, new Vector(-b.HeadDir.Y, b.HeadDir.X))) < b.Width / 2 + 0.4)
            {
                BedClicked?.Invoke(b);
                return;
            }
        }
    }
}

/// <summary>Seven days of a bed's history as a strip: stays, turnovers and time out of use.</summary>
public sealed class BedHistoryStrip : Control
{
    public static readonly StyledProperty<Bed?> BedProperty = AvaloniaProperty.Register<BedHistoryStrip, Bed?>(nameof(Bed));
    public static readonly StyledProperty<Simulation?> SimulationProperty = AvaloniaProperty.Register<BedHistoryStrip, Simulation?>(nameof(Simulation));
    public Bed? Bed { get => GetValue(BedProperty); set => SetValue(BedProperty, value); }
    public Simulation? Simulation { get => GetValue(SimulationProperty); set => SetValue(SimulationProperty, value); }
    static BedHistoryStrip() => AffectsRender<BedHistoryStrip>(BedProperty, SimulationProperty);

    public override void Render(DrawingContext dc)
    {
        if (Bed is not { } bed || Simulation is not { } sim) return;
        var end = sim.Now;
        var start = end.AddDays(-7);
        double w = Bounds.Width, h = Bounds.Height;
        double span = (end - start).TotalMinutes;
        dc.FillRectangle(Palette.Brush(Palette.Ivory), new Rect(0, 0, w, h));
        foreach (var e in sim.History.For(bed))
        {
            if (e.End < start || e.Start > end) continue;
            var a = e.Start < start ? start : e.Start;
            var b = e.End > end ? end : e.End;
            double x0 = (a - start).TotalMinutes / span * w, x1 = (b - start).TotalMinutes / span * w;
            var c = e.Kind switch
            {
                EpisodeKind.Stay => Palette.BeddingOf(BedStatus.Occupied),
                EpisodeKind.Turnover => Palette.MarkerOf(BedStatus.Cleaning),
                EpisodeKind.Maintenance => Palette.MarkerOf(BedStatus.Maintenance),
                _ => Palette.BeddingOf(BedStatus.Unavailable),
            };
            dc.FillRectangle(Palette.Brush(c), new Rect(x0, 1, Math.Max(1, x1 - x0), h - 2));
        }
        var tick = Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.35), 1);
        for (int d = 1; d < 7; d++)
        {
            double x = (start.Date.AddDays(d + 1) - start).TotalMinutes / span * w;
            if (x > 0 && x < w) dc.DrawLine(tick, new Point(x, 0), new Point(x, h));
        }
        dc.DrawRectangle(null, Palette.Pen(Palette.WithAlpha(Palette.Ink, 0.4), 1), new Rect(0.5, 0.5, w - 1, h - 1));
    }
}
