using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Enlarged cabinet-oblique cutaway of one theatre: cut walls with poché, operating table,
/// light heads and beam, anaesthesia workstation, trolleys, the case's equipment and the
/// team in position. Contents follow the theatre's live phase.
/// </summary>
public sealed class TheatreCutaway : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<TheatreCutaway, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<TheatreCutaway, double>(nameof(Now));
    public static readonly StyledProperty<Theatre?> TheatreProperty = AvaloniaProperty.Register<TheatreCutaway, Theatre?>(nameof(Theatre));

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public double Now { get => GetValue(NowProperty); set => SetValue(NowProperty, value); }
    public Theatre? Theatre { get => GetValue(TheatreProperty); set => SetValue(TheatreProperty, value); }

    static TheatreCutaway()
    {
        AffectsRender<TheatreCutaway>(TheatreProperty, HospitalProperty);
    }

    // World: x across (0..W), y depth (0..D, away from viewer), z height.
    private const double RoomW = 440;
    private const double RoomD = 300;
    private const double WallH = 150;
    private const double Ob = 0.42; // oblique factor
    private const double DesignW = RoomW + RoomD * Ob + 150;
    private const double DesignH = WallH + RoomD * Ob + 120;

    private double _s = 1;
    private Point _o;
    private readonly DateTime _epoch = DateTime.UtcNow;
    private bool _frameRequested;
    private double _appear = 1;
    private Theatre? _shown;
    private double _appearStart;

    private double T => (DateTime.UtcNow - _epoch).TotalSeconds;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NowProperty || change.Property == TheatreProperty) RequestFrame();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (_frameRequested || !IsEffectivelyVisible) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) { InvalidateVisual(); return; }
        _frameRequested = true;
        top.RequestAnimationFrame(_ => { _frameRequested = false; InvalidateVisual(); });
    }

    private Point P(double x, double y, double z) =>
        new(_o.X + (x + y * Ob) * _s, _o.Y + (WallH + RoomD * Ob - z - y * Ob) * _s);

    private StreamGeometry Quad(Point a, Point b, Point c, Point d)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(a, true);
        ctx.LineTo(b);
        ctx.LineTo(c);
        ctx.LineTo(d);
        ctx.EndFigure(true);
        return g;
    }

    /// <summary>Axis-aligned box drawn with three visible faces (front, top, right).</summary>
    private void Box(DrawingContext dc, double x, double y, double z, double w, double d, double h, Color fill, Color? top = null, double stroke = 1.2)
    {
        var pen = Draw.Pen(Palette.Cobalt, stroke);
        var front = Quad(P(x, y, z), P(x + w, y, z), P(x + w, y, z + h), P(x, y, z + h));
        var right = Quad(P(x + w, y, z), P(x + w, y + d, z), P(x + w, y + d, z + h), P(x + w, y, z + h));
        var topG = Quad(P(x, y, z + h), P(x + w, y, z + h), P(x + w, y + d, z + h), P(x, y + d, z + h));
        dc.DrawGeometry(Palette.Brush(fill), pen, front);
        dc.DrawGeometry(Palette.Brush(Palette.Mix(fill, Palette.Cobalt, 0.12)), pen, right);
        dc.DrawGeometry(Palette.Brush(top ?? Palette.Mix(fill, Palette.Paper, 0.45)), pen, topG);
    }

    private readonly List<(Point Anchor, string Title, string Sub, Color Accent, double Dx, double Dy)> _labels = new();

    // Labels are queued while the room is drawn, then laid out together so they never
    // overlap each other or run past the control's edge.
    private void Label(DrawingContext dc, Point anchor, string title, string sub, Color accent, double dx, double dy)
        => _labels.Add((anchor, title, sub, accent, dx, dy));

    private void FlushLabels(DrawingContext dc)
    {
        var placed = new List<Rect>();
        var fs = Math.Clamp(11 * _s, 9, 13);
        var bw = Bounds.Width;
        var bh = Bounds.Height;
        foreach (var l in _labels)
        {
            var tag = new Point(l.Anchor.X + l.Dx * _s, l.Anchor.Y + l.Dy * _s);
            var t1 = Draw.Text(l.Title, fs, Palette.Ink, FontWeight.Bold);
            var t2 = Draw.Text(l.Sub, fs - 1.5, Palette.Muted);
            var w = Math.Max(t1.Width, t2.Width) + 12;
            var h = t1.Height + t2.Height + 6;
            var x = Math.Clamp(l.Dx < 0 ? tag.X - w : tag.X, 2, Math.Max(2, bw - w - 2));
            var y = Math.Clamp(tag.Y - h / 2, 2, Math.Max(2, bh - h - 2));
            var r = new Rect(x, y, w, h);
            for (var guard = 0; guard < 12; guard++)
            {
                var hit = placed.FirstOrDefault(p => p.Intersects(r.Inflate(2)));
                if (hit == default) break;
                var down = hit.Bottom + 4;
                r = down + h < bh - 2 ? r.WithY(down) : r.WithY(Math.Max(2, hit.Top - h - 4));
            }
            placed.Add(r);
            var edge = new Point(Math.Clamp(l.Anchor.X, r.Left, r.Right), Math.Clamp(l.Anchor.Y, r.Top, r.Bottom));
            dc.DrawLine(Draw.Pen(Palette.Ink, 0.8), l.Anchor, edge);
            dc.DrawEllipse(Palette.Brush(l.Accent), null, l.Anchor, 2.6, 2.6);
            dc.DrawRectangle(Palette.PaperBrush, Draw.Pen(Palette.Rule, 1), r);
            Draw.Fill(dc, new Rect(r.X, r.Y, 3, r.Height), l.Accent);
            dc.DrawText(t1, new Point(r.X + 7, r.Y + 3));
            dc.DrawText(t2, new Point(r.X + 7, r.Y + 3 + t1.Height));
        }
        _labels.Clear();
    }

    private void Person(DrawingContext dc, double x, double y, Color c, bool gowned, double sway)
    {
        var baseP = P(x, y, 0);
        var shoulder = P(x, y, 56);
        var head = P(x + sway, y, 70);
        var bodyW = 13 * _s;
        dc.DrawEllipse(Palette.Brush(Palette.WithAlpha(Palette.Cobalt, 0.12)), null, baseP, bodyW * 1.1, bodyW * 0.45);
        var body = new Rect(baseP.X - bodyW / 2, shoulder.Y, bodyW, baseP.Y - shoulder.Y);
        dc.DrawRectangle(Palette.Brush(gowned ? Palette.Mix(c, Palette.Paper, 0.25) : c), Draw.Pen(Palette.CobaltDeep, 1), body, bodyW / 2, bodyW / 2);
        dc.DrawEllipse(Palette.Brush(Palette.Mix(c, Palette.Paper, 0.6)), Draw.Pen(Palette.CobaltDeep, 1), head, 7.5 * _s, 7.5 * _s);
        // Cap
        dc.DrawGeometry(Palette.Brush(c), null, Cap(head, 7.5 * _s));
    }

    private static StreamGeometry Cap(Point head, double r)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new Point(head.X - r, head.Y), true);
        ctx.ArcTo(new Point(head.X + r, head.Y), new Size(r, r), 0, false, SweepDirection.Clockwise);
        ctx.EndFigure(true);
        return g;
    }

    public override void Render(DrawingContext dc)
    {
        var h = Hospital;
        var th = Theatre;
        var size = Bounds.Size;
        if (h == null || th == null || size.Width < 60 || size.Height < 60) return;
        var t = T;
        if (!ReferenceEquals(th, _shown)) { _shown = th; _appearStart = t; }
        _appear = Draw.Ease((t - _appearStart) / 0.6);

        _s = Math.Min(size.Width / DesignW, size.Height / DesignH);
        _o = new Point((size.Width - DesignW * _s) / 2 + 85 * _s, (size.Height - DesignH * _s) / 2 + 70 * _s);
        var now = Now;
        var snap = h.Snapshot(th, now);
        var c = snap.Current;
        var phase = c?.PhaseAt(now) ?? CasePhase.Complete;
        var spec = th.Speciality.Color;
        var animate = false;

        using var fade = dc.PushOpacity(0.35 + 0.65 * _appear);

        // Floor
        var floor = Quad(P(0, 0, 0), P(RoomW, 0, 0), P(RoomW, RoomD, 0), P(0, RoomD, 0));
        var floorColor = phase == CasePhase.Cleaning ? Palette.Mix(Palette.CornflowerLight, Palette.ApricotSoft, 0.6) : Palette.CornflowerLight;
        dc.DrawGeometry(Palette.Brush(floorColor), Draw.Pen(Palette.Cobalt, 1.4), floor);
        var tile = Draw.Pen(Palette.WithAlpha(Palette.CornflowerDeep, 0.7), 0.6);
        for (double gx = 40; gx < RoomW; gx += 40) dc.DrawLine(tile, P(gx, 0, 0), P(gx, RoomD, 0));
        for (double gy = 40; gy < RoomD; gy += 40) dc.DrawLine(tile, P(0, gy, 0), P(RoomW, gy, 0));
        // Laminar-flow ceiling footprint
        var laminar = Quad(P(140, 80, 0), P(320, 80, 0), P(320, 230, 0), P(140, 230, 0));
        dc.DrawGeometry(null, Draw.Pen(Palette.CobaltMid, 1, true), laminar);

        // Back wall (y = D) and left wall (x = 0), cut at WallH with poché.
        var back = Quad(P(0, RoomD, 0), P(RoomW, RoomD, 0), P(RoomW, RoomD, WallH), P(0, RoomD, WallH));
        dc.DrawGeometry(Palette.PaperBrush, Draw.Pen(Palette.Cobalt, 1.4), back);
        var left = Quad(P(0, 0, 0), P(0, RoomD, 0), P(0, RoomD, WallH), P(0, 0, WallH));
        dc.DrawGeometry(Palette.Brush(Palette.Mix(Palette.Paper, Palette.Cornflower, 0.5)), Draw.Pen(Palette.Cobalt, 1.4), left);
        var cutPen = Draw.Pen(Palette.CobaltDeep, 1);
        dc.DrawGeometry(Palette.CobaltDeepBrush, cutPen, Quad(P(0, RoomD, WallH), P(RoomW, RoomD, WallH), P(RoomW + 12, RoomD + 12, WallH), P(-12, RoomD + 12, WallH)));
        dc.DrawGeometry(Palette.CobaltDeepBrush, cutPen, Quad(P(-12, 0, WallH), P(0, 0, WallH), P(0, RoomD, WallH), P(-12, RoomD + 12, WallH)));

        // Wall furniture: viewing screens, clock, pendant columns
        Box(dc, 40, RoomD - 4, 60, 110, 4, 60, Palette.Paper, Palette.Cornflower);
        Draw.Hatch(dc, new Rect(P(48, RoomD - 4, 112), P(142, RoomD - 4, 68)), Palette.WithAlpha(Palette.CobaltMid, 0.35), 6, 0.6);
        Box(dc, 290, RoomD - 4, 70, 100, 4, 50, Palette.Paper, Palette.Cornflower);
        var clock = P(220, RoomD - 2, 110);
        dc.DrawEllipse(Palette.PaperBrush, Draw.Pen(Palette.Cobalt, 1.2), clock, 11 * _s, 11 * _s);
        var ang = (now % 60) / 60 * Math.PI * 2 - Math.PI / 2;
        dc.DrawLine(Draw.Pen(Palette.Apricot, 1.4), clock, new Point(clock.X + Math.Cos(ang) * 8 * _s, clock.Y + Math.Sin(ang) * 8 * _s));
        var hAng = (now / 60 % 12) / 12 * Math.PI * 2 - Math.PI / 2;
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.6), clock, new Point(clock.X + Math.Cos(hAng) * 5.5 * _s, clock.Y + Math.Sin(hAng) * 5.5 * _s));
        // Door on the left wall
        var door = Quad(P(0, 40, 0), P(0, 110, 0), P(0, 110, 95), P(0, 40, 95));
        dc.DrawGeometry(Palette.Brush(Palette.Cornflower), Draw.Pen(Palette.Cobalt, 1.2), door);
        dc.DrawLine(Draw.Pen(Palette.Apricot, 2), P(0, 70, 55), P(0, 80, 55));

        var actors = new List<(double Depth, Action Paint)>();
        var inCase = c != null && phase is CasePhase.Preparing or CasePhase.InSurgery or CasePhase.Handover;

        // Operating table
        actors.Add((150, () =>
        {
            Box(dc, 205, 135, 0, 50, 30, 10, Palette.Cornflower);
            Box(dc, 220, 142, 10, 20, 16, 34, Palette.CornflowerDeep);
            Box(dc, 150, 128, 44, 160, 44, 10, Palette.Paper, Palette.Cornflower, 1.4);
            if (inCase)
            {
                // Drape and patient silhouette
                var drapeColor = Palette.Mix(spec, Palette.Paper, 0.55);
                Box(dc, 158, 126, 54, 146, 48, 8, drapeColor, Palette.Mix(spec, Palette.Paper, 0.35), 1);
                var headPt = P(172, 150, 66);
                dc.DrawEllipse(Palette.Brush(Palette.Mix(Palette.Apricot, Palette.Paper, 0.55)), Draw.Pen(Palette.Cobalt, 1), headPt, 9 * _s, 6 * _s);
                // Sterile field marker
                var field = P(240, 150, 63);
                dc.DrawEllipse(null, Draw.Pen(Palette.Apricot, 1.6), field, 18 * _s, 7 * _s);
            }
        }));

        // Anaesthesia workstation at the head end (left of the table)
        actors.Add((190, () =>
        {
            Box(dc, 70, 160, 0, 52, 40, 80, Palette.Paper, Palette.Cornflower);
            Box(dc, 76, 170, 80, 40, 6, 32, Palette.Ink);
            var a = P(80, 170, 104);
            var b = P(112, 170, 88);
            var screen = new Rect(a, b).Normalize();
            using (dc.PushClip(screen))
            {
                var live = phase is CasePhase.Preparing or CasePhase.InSurgery or CasePhase.Handover;
                var pen = Draw.Pen(live ? Palette.Apricot : Palette.Muted, 1.2);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    var step = screen.Width / 40;
                    var mid = screen.Center.Y;
                    var scroll = live ? (t * 30) % screen.Width : 0;
                    ctx.BeginFigure(new Point(screen.X, mid), false);
                    for (var i = 1; i <= 40; i++)
                    {
                        var x = screen.X + i * step;
                        var phaseX = (x - screen.X + scroll) % (screen.Width / 2);
                        var spike = live && phaseX > screen.Width * 0.18 && phaseX < screen.Width * 0.24 ? -screen.Height * 0.38 : 0;
                        ctx.LineTo(new Point(x, mid + spike));
                    }
                    ctx.EndFigure(false);
                }
                dc.DrawGeometry(null, pen, g);
            }
            if (inCase) animate = true;
        }));

        // Instrument trolleys on the scrub side
        actors.Add((70, () =>
        {
            Box(dc, 300, 58, 36, 90, 34, 6, Palette.Paper, Palette.Cornflower);
            dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.2), P(304, 60, 0), P(304, 60, 36));
            dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.2), P(386, 60, 0), P(386, 60, 36));
            if (inCase)
                for (var i = 0; i < 6; i++)
                    dc.DrawLine(Draw.Pen(Palette.Muted, 1.4), P(310 + i * 12, 70, 42), P(316 + i * 12, 82, 42));
        }));
        actors.Add((250, () => Box(dc, 330, 246, 0, 70, 30, 60, Palette.Paper, Palette.CornflowerLight)));

        // Equipment for the case (current or next)
        var eqCase = c ?? snap.Next;
        var slots = new (double X, double Y, double W, double D, double H)[]
        {
            (360, 150, 46, 40, 70), (100, 240, 46, 36, 76), (270, 220, 40, 36, 62), (40, 100, 34, 30, 64)
        };
        var equipment = eqCase?.Equipment.Where(e => e.Kind != EquipmentKind.Anaesthesia && e.Kind != EquipmentKind.SurgicalLight && e.Kind != EquipmentKind.OperatingTable).Take(slots.Length).ToList() ?? new List<EquipmentItem>();
        for (var i = 0; i < equipment.Count; i++)
        {
            var e = equipment[i];
            var sl = slots[i];
            var present = c != null && phase != CasePhase.Cleaning;
            var conflict = eqCase!.ConflictNotes.Any(n => n.Contains(e.Id));
            actors.Add((sl.Y + sl.D / 2, () =>
            {
                var fill = conflict ? Palette.AlertSoft : present ? Palette.Mix(Palette.Apricot, Palette.Paper, 0.6) : Palette.Paper;
                Box(dc, sl.X, sl.Y, 0, sl.W, sl.D, sl.H, fill, null, present ? 1.4 : 1);
                if (!present) dc.DrawGeometry(null, Draw.Pen(Palette.Muted, 1, true), Quad(P(sl.X - 4, sl.Y - 4, 0), P(sl.X + sl.W + 4, sl.Y - 4, 0), P(sl.X + sl.W + 4, sl.Y + sl.D + 4, 0), P(sl.X - 4, sl.Y + sl.D + 4, 0)));
            }));
        }

        // Staff in position
        var sway = Math.Sin(t * 1.3) * 1.2;
        if (c != null && phase != CasePhase.Complete)
        {
            var team = new List<(double X, double Y, Color Color, string Title, string Sub, double Dx, double Dy, bool Present)>
            {
                (230, 100, Palette.Cobalt, c.Surgeon.ShortName, "Surgeon", -70, 60, phase == CasePhase.InSurgery),
                (300, 104, spec, c.Scrub.ShortName, "Scrub", 70, 70, phase is CasePhase.InSurgery or CasePhase.Preparing),
                (120, 140, Palette.CobaltMid, c.Anaesthetist.ShortName, "Anaesthetist", -60, -110, phase is CasePhase.Preparing or CasePhase.InSurgery or CasePhase.Handover),
                (380, 230, Palette.Apricot, c.Circulating.ShortName, "Circulating", 50, -100, phase != CasePhase.Cleaning),
            };
            foreach (var m in team.Where(m => m.Present))
            {
                var mm = m;
                actors.Add((mm.Y, () => Person(dc, mm.X, mm.Y, mm.Color, mm.Title != c.Circulating.ShortName, sway)));
            }
            if (phase == CasePhase.Cleaning)
                actors.Add((120, () => Person(dc, 160 + Math.Sin(t * 0.6) * 60, 90, Palette.Graphite, false, 0)));
            if (phase is CasePhase.InSurgery or CasePhase.Cleaning) animate = true;
        }

        foreach (var a in actors.OrderByDescending(a => a.Depth)) a.Paint();

        // Light arms and heads (drawn last: they hang in front)
        var lightsOn = inCase;
        var pulse = phase == CasePhase.InSurgery ? 0.75 + 0.25 * Math.Sin(t * 2.2) : 1;
        foreach (var (lx, ly) in new[] { (205.0, 160.0), (265.0, 135.0) })
        {
            var hub = P(232, 150, 230);
            var head = P(lx, ly, 150);
            dc.DrawLine(Draw.Pen(Palette.Cobalt, 3), hub, P(lx, ly, 190));
            dc.DrawLine(Draw.Pen(Palette.Cobalt, 2.2), P(lx, ly, 190), head);
            if (lightsOn)
            {
                var beam = new StreamGeometry();
                using (var ctx = beam.Open())
                {
                    ctx.BeginFigure(new Point(head.X - 22 * _s, head.Y), true);
                    ctx.LineTo(new Point(head.X + 22 * _s, head.Y));
                    var target = P(235, 150, 60);
                    ctx.LineTo(new Point(target.X + 26 * _s, target.Y));
                    ctx.LineTo(new Point(target.X - 26 * _s, target.Y));
                    ctx.EndFigure(true);
                }
                dc.DrawGeometry(Palette.Brush(Palette.WithAlpha(Palette.Apricot, 0.13 * pulse)), null, beam);
            }
            dc.DrawEllipse(Palette.Brush(lightsOn ? Palette.ApricotSoft : Palette.Cornflower), Draw.Pen(Palette.Cobalt, 1.4), head, 24 * _s, 8 * _s);
            dc.DrawEllipse(Palette.Brush(lightsOn ? Palette.Apricot : Palette.CornflowerDeep), null, head, 9 * _s, 3 * _s);
        }
        dc.DrawEllipse(Palette.CobaltBrush, null, P(232, 150, 230), 5 * _s, 5 * _s);
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 3), P(232, 150, 230), P(232, 150, 262));

        // Cleaning sweep: animated band across the floor
        if (phase == CasePhase.Cleaning)
        {
            var sweep = (t * 50) % RoomW;
            var band = Quad(P(sweep, 0, 0), P(Math.Min(RoomW, sweep + 30), 0, 0), P(Math.Min(RoomW, sweep + 30), RoomD, 0), P(sweep, RoomD, 0));
            dc.DrawGeometry(Palette.Brush(Palette.WithAlpha(Palette.Apricot, 0.25)), null, band);
        }

        // Labels
        if (c != null && phase != CasePhase.Complete)
        {
            if (phase == CasePhase.InSurgery)
                Label(dc, P(230, 100, 70), c.Surgeon.ShortName, "Operating surgeon", Palette.Cobalt, -80, 40);
            if (phase is CasePhase.InSurgery or CasePhase.Preparing)
                Label(dc, P(300, 104, 70), c.Scrub.ShortName, "Scrub practitioner", spec, 90, 46);
            if (phase is CasePhase.Preparing or CasePhase.InSurgery or CasePhase.Handover)
                Label(dc, P(120, 140, 70), c.Anaesthetist.ShortName, "Anaesthetist", Palette.CobaltMid, -70, -60);
            if (phase != CasePhase.Cleaning)
                Label(dc, P(380, 230, 70), c.Circulating.ShortName, "Circulating / ODP", Palette.Apricot, 60, -50);
            else
                Label(dc, P(160, 90, 50), "Domestic team", $"Clean until {Clock.Format(c.EffectiveEnd)}", Palette.Graphite, -60, 70);
        }
        for (var i = 0; i < equipment.Count; i++)
        {
            var e = equipment[i];
            var sl = slots[i];
            var conflict = eqCase!.ConflictNotes.Any(n => n.Contains(e.Id));
            var anchor = P(sl.X + sl.W / 2, sl.Y + sl.D / 2, sl.H);
            var dx = sl.X > 250 ? 60 : -60;
            var present = c != null && phase != CasePhase.Cleaning;
            Label(dc, anchor, e.Id, conflict ? "Conflict · double booked" : present ? e.KindLabel : $"{e.KindLabel} · arriving", conflict ? Palette.Alert : Palette.Apricot, dx, -38 - i * 6);
        }
        Label(dc, P(110, 180, 112), "Anaesthesia", "Workstation & monitoring", Palette.Cobalt, -40, -70);

        // Dimension line along the front edge
        var d0 = P(0, -18, 0);
        var d1 = P(RoomW, -18, 0);
        dc.DrawLine(Draw.Pen(Palette.Muted, 0.8), d0, d1);
        dc.DrawLine(Draw.Pen(Palette.Muted, 0.8), new Point(d0.X, d0.Y - 4), new Point(d0.X, d0.Y + 4));
        dc.DrawLine(Draw.Pen(Palette.Muted, 0.8), new Point(d1.X, d1.Y - 4), new Point(d1.X, d1.Y + 4));
        Draw.TextAt(dc, $"{th.Name.ToUpperInvariant()} · 7.2 m × 6.4 m · {th.Wing.ToUpperInvariant()}", (d0.X + d1.X) / 2, d0.Y + 4, Math.Clamp(10 * _s, 8, 12), Palette.Muted, FontWeight.SemiBold, align: TextAlignment.Center);

        FlushLabels(dc);

        if (animate || _appear < 1) RequestFrame();
    }
}
