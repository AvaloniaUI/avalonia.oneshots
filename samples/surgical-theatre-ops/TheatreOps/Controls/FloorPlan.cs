using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Architectural plan of the surgical floor: two rows of six theatres either side of a clean
/// corridor, anaesthetic rooms, scrub bays, recovery, holding, stores and staff base.
/// Rooms are coloured by live occupancy and fade between states.
/// </summary>
public sealed class FloorPlan : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<FloorPlan, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<FloorPlan, double>(nameof(Now));
    public static readonly StyledProperty<Theatre?> SelectedTheatreProperty = AvaloniaProperty.Register<FloorPlan, Theatre?>(nameof(SelectedTheatre));
    public static readonly StyledProperty<ICommand?> SelectCommandProperty = AvaloniaProperty.Register<FloorPlan, ICommand?>(nameof(SelectCommand));
    public static readonly StyledProperty<bool> ShowAnnotationsProperty = AvaloniaProperty.Register<FloorPlan, bool>(nameof(ShowAnnotations), true);

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public double Now { get => GetValue(NowProperty); set => SetValue(NowProperty, value); }
    public Theatre? SelectedTheatre { get => GetValue(SelectedTheatreProperty); set => SetValue(SelectedTheatreProperty, value); }
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }
    public bool ShowAnnotations { get => GetValue(ShowAnnotationsProperty); set => SetValue(ShowAnnotationsProperty, value); }

    static FloorPlan()
    {
        AffectsRender<FloorPlan>(SelectedTheatreProperty, ShowAnnotationsProperty);
    }

    private const double W = 1500;
    private const double H = 790;
    private const double ModuleW = 175;
    private const double Left0 = 245;
    private const double TheatreH = 200;
    private const double StripH = 80;
    private const double TopY = 50;
    private const double CorridorTop = TopY + TheatreH + StripH; // 330
    private const double CorridorH = 100;
    private const double SouthStrip = CorridorTop + CorridorH; // 430
    private const double SouthTheatre = SouthStrip + StripH; // 510

    private sealed class RoomAnim
    {
        public Color Current;
        public Color Target;
        public TheatreStatus Status;
        public double ChangedAt = -10;
        public bool Known;
    }

    private readonly Dictionary<int, RoomAnim> _rooms = new();
    private readonly DateTime _epoch = DateTime.UtcNow;
    private double Seconds => (DateTime.UtcNow - _epoch).TotalSeconds;
    private bool _frameRequested;
    private int _hover = -1;

    private double _scale = 1;
    private Point _origin;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NowProperty || change.Property == HospitalProperty)
        {
            if (change.Property == HospitalProperty) _rooms.Clear();
            RequestFrame();
        }
    }

    private void RequestFrame()
    {
        if (_frameRequested || !IsEffectivelyVisible) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) { InvalidateVisual(); return; }
        _frameRequested = true;
        top.RequestAnimationFrame(_ => { _frameRequested = false; InvalidateVisual(); });
    }

    public static Rect TheatreRect(int number)
    {
        var i = (number - 1) % 6;
        var north = number <= 6;
        var x = Left0 + i * ModuleW;
        return north ? new Rect(x, TopY, ModuleW, TheatreH) : new Rect(x, SouthTheatre, ModuleW, TheatreH);
    }

    private Point P(double x, double y) => new(_origin.X + x * _scale, _origin.Y + y * _scale);
    private Rect R(Rect r) => new(P(r.X, r.Y), new Size(r.Width * _scale, r.Height * _scale));

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        var h = Hospital;
        if (h == null || bounds.Width < 20) return;
        _scale = Math.Min(bounds.Width / W, bounds.Height / H);
        _origin = new Point((bounds.Width - W * _scale) / 2, (bounds.Height - H * _scale) / 2);
        var s = _scale;
        var now = Now;
        var t0 = Seconds;
        var animating = false;

        // Paper and grid
        var paper = R(new Rect(0, 0, W, H));
        dc.FillRectangle(Palette.PaperBrush, paper);
        var gridPen = Draw.Pen(Palette.WithAlpha(Palette.Cornflower, 0.55), 0.6);
        for (double gx = 0; gx <= W; gx += 25)
            dc.DrawLine(gridPen, P(gx, 0), P(gx, H));
        for (double gy = 0; gy <= H; gy += 25)
            dc.DrawLine(gridPen, P(0, gy), P(W, gy));

        // Building shadow (subtle dimensional shading)
        var envelope = new Rect(10, 15, W - 20, H - 40);
        dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.CornflowerDeep, 0.45)), R(envelope.Translate(new Vector(7, 7))));
        dc.FillRectangle(Palette.Brush(Palette.Chalk), R(envelope));

        // Service corridors
        Room(dc, new Rect(Left0, 20, ModuleW * 6, 30), Palette.Chalk, null, "SERVICE CORRIDOR", small: true);
        Room(dc, new Rect(Left0, SouthTheatre + TheatreH, ModuleW * 6, 30), Palette.Chalk, null, "SERVICE CORRIDOR", small: true);

        // Clean corridor
        var corridor = new Rect(Left0 - 25, CorridorTop, ModuleW * 6 + 50, CorridorH);
        dc.FillRectangle(Palette.Brush(Palette.CornflowerLight), R(corridor));
        var flowPen = Draw.Pen(Palette.WithAlpha(Palette.Cobalt, 0.35), Math.Max(0.6, 1.2 * s), dashed: true);
        dc.DrawLine(flowPen, P(corridor.Left + 10, corridor.Center.Y), P(corridor.Right - 10, corridor.Center.Y));
        for (var i = 0; i < 7; i++)
        {
            var ax = corridor.Left + 60 + i * 175;
            Arrow(dc, ax, corridor.Center.Y, Palette.WithAlpha(Palette.Cobalt, 0.4));
        }
        Label(dc, "CLEAN CORRIDOR · PATIENT FLOW", corridor.Center.X, corridor.Top + 14, 11, Palette.Cobalt, center: true, bold: true);

        // West block: recovery, holding, reception
        var recovery = new Rect(25, 40, 205, 440);
        var holding = new Rect(25, 495, 205, 150);
        var reception = new Rect(25, 660, 205, 95);
        Room(dc, recovery, Palette.Paper, "RECOVERY · PACU", null);
        Room(dc, holding, Palette.Paper, "HOLDING BAY", null);
        Room(dc, reception, Palette.Chalk, "RECEPTION", "Patient entry");

        var inRecovery = h.Procedures.Where(p => now >= p.SurgeryEnd && now < p.HandoverEnd + 70).OrderBy(p => p.SurgeryEnd).Take(8).ToList();
        for (var b = 0; b < 8; b++)
        {
            var col = b % 2;
            var row = b / 2;
            var bed = new Rect(recovery.X + 22 + col * 95, recovery.Y + 50 + row * 95, 70, 70);
            var occupant = b < inRecovery.Count ? inRecovery[b] : null;
            var fill = occupant == null ? Palette.Paper : Palette.Mix(Palette.Paper, occupant.Speciality.Color, 0.22);
            dc.DrawRectangle(Palette.Brush(fill), Draw.Pen(Palette.Cobalt, Math.Max(0.6, 1 * s)), R(bed), 3 * s, 3 * s);
            var bedInner = new Rect(bed.X + 22, bed.Y + 8, 26, 54);
            dc.DrawRectangle(Palette.Brush(occupant == null ? Palette.Chalk : Palette.Mix(Palette.Paper, occupant.Speciality.Color, 0.45)), Draw.Pen(Palette.Rule, 0.8), R(bedInner), 4 * s, 4 * s);
            if (occupant != null && ShowAnnotations)
                Label(dc, occupant.Patient.Initials, bed.Center.X, bed.Bottom - 15, 9, Palette.Ink, center: true, bold: true);
            Label(dc, $"B{b + 1}", bed.X + 4, bed.Y + 4, 8, Palette.Muted);
        }
        Label(dc, $"{inRecovery.Count}/8 bays occupied", recovery.X + 12, recovery.Bottom - 22, 10, Palette.Cobalt, bold: true);

        var waiting = h.Procedures.Where(p => now >= p.EffectiveStart - 30 && now < p.EffectiveStart).ToList();
        for (var i = 0; i < 6; i++)
        {
            var chair = new Rect(holding.X + 18 + i * 31, holding.Y + 55, 24, 34);
            var occ = i < waiting.Count ? waiting[i] : null;
            dc.DrawRectangle(Palette.Brush(occ == null ? Palette.Paper : Palette.Mix(Palette.Paper, occ.Speciality.Color, 0.35)), Draw.Pen(Palette.Cobalt, Math.Max(0.5, 0.9 * s)), R(chair), 3 * s, 3 * s);
        }
        Label(dc, $"{waiting.Count} waiting", holding.X + 12, holding.Bottom - 26, 10, Palette.Cobalt, bold: true);

        // East block: stores, CSSD link, coordination
        var eastX = Left0 + ModuleW * 6 + 30;
        var north = new Rect(eastX, 40, W - eastX - 25, 200);
        var imaging = new Rect(eastX, 250, W - eastX - 25, 70);
        var coord = new Rect(eastX, 335, W - eastX - 25, 90);
        var south = new Rect(eastX, 440, W - eastX - 25, 200);
        var cssd = new Rect(eastX, 655, W - eastX - 25, 100);
        Room(dc, north, Palette.Paper, "NORTH EQUIPMENT STORE", null);
        Room(dc, imaging, Palette.Paper, "IMAGING BAY", null);
        Room(dc, coord, Palette.CornflowerLight, "COORDINATION", "Theatre control desk");
        Room(dc, south, Palette.Paper, "SOUTH EQUIPMENT STORE", null);
        Room(dc, cssd, Palette.Chalk, "STERILE SERVICES LINK", "Dirty / clean hatch");
        StoreContents(dc, h, now, north, "North equipment store");
        StoreContents(dc, h, now, south, "South equipment store");
        StoreContents(dc, h, now, imaging, "Imaging bay");

        // Theatre modules
        for (var n = 1; n <= 12; n++)
        {
            var t = h.Theatres[n - 1];
            var snap = h.Snapshot(t, now);
            if (!_rooms.TryGetValue(n, out var anim))
            {
                anim = new RoomAnim();
                _rooms[n] = anim;
            }
            var target = Palette.StatusColor(snap.Status);
            if (!anim.Known)
            {
                anim.Current = anim.Target = target;
                anim.Status = snap.Status;
                anim.Known = true;
            }
            else if (anim.Status != snap.Status)
            {
                anim.Status = snap.Status;
                anim.Target = target;
                anim.ChangedAt = t0;
            }

            if (anim.Current != anim.Target)
            {
                anim.Current = Palette.Mix(anim.Current, anim.Target, 0.12);
                if (Math.Abs(anim.Current.R - anim.Target.R) + Math.Abs(anim.Current.G - anim.Target.G) + Math.Abs(anim.Current.B - anim.Target.B) < 4)
                    anim.Current = anim.Target;
                animating = true;
            }

            DrawModule(dc, t, snap, anim, now, t0);
            if (t0 - anim.ChangedAt < 1.4) animating = true;
        }

        // Dimension line along the top
        if (ShowAnnotations)
        {
            var dimY = 8.0;
            var dp = Draw.Pen(Palette.Muted, Math.Max(0.5, 0.8 * s));
            dc.DrawLine(dp, P(Left0, dimY), P(Left0 + ModuleW * 6, dimY));
            for (var i = 0; i <= 6; i++)
            {
                var x = Left0 + i * ModuleW;
                dc.DrawLine(dp, P(x - 3, dimY + 3), P(x + 3, dimY - 3));
                if (i < 6) Label(dc, "7.2 m", x + ModuleW / 2, dimY - 7, 8, Palette.Muted, center: true);
            }
            // North arrow
            var na = P(W - 45, H - 40);
            var r = 13 * s;
            dc.DrawEllipse(null, Draw.Pen(Palette.Cobalt, Math.Max(0.6, s)), na, r, r);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(na.X, na.Y - r), true);
                ctx.LineTo(new Point(na.X + r * 0.4, na.Y + r * 0.5));
                ctx.LineTo(new Point(na.X, na.Y + r * 0.2));
                ctx.LineTo(new Point(na.X - r * 0.4, na.Y + r * 0.5));
                ctx.EndFigure(true);
            }
            dc.DrawGeometry(Palette.CobaltBrush, null, g);
            Label(dc, "N", W - 45, H - 40 - 30, 9, Palette.Cobalt, center: true, bold: true);
            Label(dc, "LEVEL 2 · SURGICAL FLOOR · SCALE 1:200", Left0, H - 22, 9, Palette.Muted, bold: true);
        }

        if (animating) RequestFrame();
    }

    private void DrawModule(DrawingContext dc, Theatre t, TheatreSnapshot snap, RoomAnim anim, double now, double t0)
    {
        var s = _scale;
        var n = t.Number;
        var north = n <= 6;
        var room = TheatreRect(n);
        var stripY = north ? room.Bottom : SouthStrip;
        var prep = new Rect(room.X, stripY, 100, StripH);
        var scrub = new Rect(room.X + 100, stripY, ModuleW - 100, StripH);

        // Theatre room fill
        var rr = R(room);
        dc.FillRectangle(Palette.Brush(anim.Current), rr);
        if (snap.Status == TheatreStatus.Cleaning)
            Draw.Hatch(dc, rr, Palette.WithAlpha(Palette.Apricot, 0.5), Math.Max(4, 9 * s), Math.Max(0.5, s));
        if (snap.Status == TheatreStatus.Closed)
            Draw.Hatch(dc, rr, Palette.WithAlpha(Palette.Graphite, 0.25), Math.Max(4, 9 * s), Math.Max(0.5, s), reverse: true);

        // Progress strip along the corridor-side wall
        if (snap.Current != null)
        {
            var prog = snap.Current.Progress(now);
            var py = north ? room.Bottom - 8 : room.Top + 2;
            dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.Paper, 0.7)), R(new Rect(room.X + 6, py, room.Width - 12, 6)));
            dc.FillRectangle(Palette.Brush(snap.Current.Speciality.Color), R(new Rect(room.X + 6, py, (room.Width - 12) * prog, 6)));
        }

        // Ultra-clean canopy and table
        var canopy = new Rect(room.Center.X - 45, room.Center.Y - 50, 90, 100);
        dc.DrawRectangle(null, Draw.Pen(Palette.WithAlpha(Palette.Cobalt, 0.35), Math.Max(0.5, 0.8 * s), dashed: true), R(canopy));
        var table = new Rect(room.Center.X - 12, room.Center.Y - 34, 24, 68);
        var tableFill = snap.Status is TheatreStatus.InSurgery or TheatreStatus.Preparing or TheatreStatus.Handover
            ? Palette.Mix(Palette.Paper, (snap.Current?.Speciality.Color) ?? Palette.Cobalt, 0.4)
            : Palette.Paper;
        dc.DrawRectangle(Palette.Brush(tableFill), Draw.Pen(Palette.Cobalt, Math.Max(0.6, 1.1 * s)), R(table), 4 * s, 4 * s);
        foreach (var off in new[] { -22.0, 22.0 })
            dc.DrawEllipse(null, Draw.Pen(Palette.WithAlpha(Palette.Cobalt, 0.5), Math.Max(0.5, 0.8 * s)), P(room.Center.X + off, room.Center.Y + (north ? -6 : 6)), 13 * s, 13 * s);

        // Walls
        var wall = Draw.Pen(Palette.Ink, Math.Max(1.2, 3.2 * s));
        var thin = Draw.Pen(Palette.Ink, Math.Max(0.6, 1.4 * s));
        dc.DrawRectangle(null, wall, rr);
        dc.DrawRectangle(Palette.Brush(Palette.Paper), thin, R(prep));
        dc.DrawRectangle(Palette.Brush(Palette.Chalk), thin, R(scrub));

        // Door openings with swing arcs
        var doorWallY = north ? room.Bottom : room.Top;
        var gap = new Rect(prep.X + 30, doorWallY - 3, 40, 6);
        dc.FillRectangle(Palette.Brush(anim.Current), R(gap));
        Swing(dc, prep.X + 30, doorWallY, 40, north ? 1 : -1);
        var corridorWallY = north ? prep.Bottom : prep.Top;
        dc.FillRectangle(Palette.Brush(Palette.Paper), R(new Rect(prep.X + 40, corridorWallY - 3, 42, 6)));
        Swing(dc, prep.X + 40, corridorWallY, 42, north ? 1 : -1);
        // Scrub sink
        var sink = new Rect(scrub.X + 14, north ? scrub.Y + 10 : scrub.Bottom - 26, scrub.Width - 28, 16);
        dc.DrawRectangle(Palette.Brush(Palette.CornflowerLight), Draw.Pen(Palette.Cobalt, Math.Max(0.5, 0.8 * s)), R(sink), 6 * s, 6 * s);

        Label(dc, "ANAES.", prep.X + 6, north ? prep.Bottom - 16 : prep.Top + 5, 8, Palette.Muted, bold: true);
        Label(dc, "SCRUB", scrub.X + 6, north ? scrub.Bottom - 16 : scrub.Top + 30, 8, Palette.Muted, bold: true);
        if (snap.Status == TheatreStatus.Preparing)
        {
            dc.FillRectangle(Palette.Brush(Palette.WithAlpha(Palette.CobaltMid, 0.18)), R(prep));
        }

        // Typography inside the room
        var ink = Palette.StatusInk(snap.Status);
        var numberY = north ? room.Y + 8 : room.Y + 14;
        Label(dc, t.Code, room.X + 10, numberY, 34, ink, display: true, light: true);
        Label(dc, t.Speciality.Code, room.X + 12, numberY + 44, 10, ink == Palette.Paper ? Palette.Paper : t.Speciality.Color, bold: true);
        if (ShowAnnotations)
        {
            Label(dc, Palette.StatusLabel(snap.Status).ToUpperInvariant(), room.Right - 10, numberY + 6, 8.5, ink, bold: true, right: true);
            if (snap.Current != null)
                Label(dc, $"free {Clock.Format(snap.AvailableAt)}", room.Right - 10, numberY + 20, 8.5, ink, right: true);
        }

        // Speciality band
        dc.FillRectangle(Palette.Brush(t.Speciality.Color), R(new Rect(room.X, north ? room.Y : room.Bottom - 5, room.Width, 5)));

        // Status change ripple
        var e = (t0 - anim.ChangedAt) / 1.3;
        if (e >= 0 && e < 1)
            dc.DrawRectangle(null, Draw.Pen(Palette.WithAlpha(Palette.Cobalt, 0.7 * (1 - e)), Math.Max(1, 3 * s)), R(room.Inflate(3 + Draw.Ease(e) * 12)));

        if (SelectedTheatre == t)
        {
            dc.DrawRectangle(null, Draw.Pen(Palette.Cobalt, Math.Max(2, 4 * s)), R(room.Inflate(5)));
            dc.DrawRectangle(null, Draw.Pen(Palette.Apricot, Math.Max(1, 2 * s)), R(room.Inflate(9)));
        }
        else if (_hover == n)
        {
            dc.DrawRectangle(null, Draw.Pen(Palette.CobaltMid, Math.Max(1, 2 * s)), R(room.Inflate(4)));
        }
    }

    private void StoreContents(DrawingContext dc, Hospital h, double now, Rect room, string location)
    {
        var items = h.Equipment.Where(e => e.HomeLocation == location).ToList();
        var x = room.X + 12;
        var y = room.Y + 40;
        foreach (var e in items)
        {
            var st = h.EquipmentStateAt(e, now, now);
            var present = st is EquipmentState.Available or EquipmentState.Reserved or EquipmentState.Maintenance;
            var cell = new Rect(x, y, 15, 15);
            dc.DrawRectangle(Palette.Brush(present ? Palette.EquipmentStateColor(st) : Palette.Chalk), Draw.Pen(Palette.Cobalt, Math.Max(0.4, 0.7 * _scale), dashed: !present), R(cell));
            x += 19;
            if (x > room.Right - 24) { x = room.X + 12; y += 19; }
            if (y > room.Bottom - 20) break;
        }
        var avail = items.Count(e => h.EquipmentStateAt(e, now, now) == EquipmentState.Available);
        if (room.Height > 100)
            Label(dc, $"{avail} of {items.Count} items on shelf", room.X + 12, room.Bottom - 22, 9.5, Palette.Cobalt, bold: true);
    }

    private void Room(DrawingContext dc, Rect r, Color fill, string? title, string? subtitle, bool small = false)
    {
        var s = _scale;
        dc.DrawRectangle(Palette.Brush(fill), Draw.Pen(Palette.Ink, Math.Max(small ? 0.6 : 1.2, (small ? 1.2 : 3) * s)), R(r));
        if (title != null)
        {
            if (small) Label(dc, title, r.Center.X, r.Y + 9, 8, Palette.Muted, center: true, bold: true);
            else Label(dc, title, r.X + 12, r.Y + 12, 10, Palette.Cobalt, bold: true);
        }
        if (subtitle != null && !small)
            Label(dc, subtitle, r.X + 12, r.Y + 27, 9, Palette.Muted);
    }

    private void Swing(DrawingContext dc, double x, double y, double width, int dir)
    {
        var s = _scale;
        var pen = Draw.Pen(Palette.WithAlpha(Palette.Ink, 0.6), Math.Max(0.4, 0.8 * s));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(x, y), false);
            ctx.LineTo(P(x, y + dir * width));
            ctx.ArcTo(P(x + width, y), new Size(width * s, width * s), 0, false, dir > 0 ? SweepDirection.CounterClockwise : SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, g);
    }

    private void Arrow(DrawingContext dc, double x, double y, Color c)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(x, y - 5), true);
            ctx.LineTo(P(x + 9, y));
            ctx.LineTo(P(x, y + 5));
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(Palette.Brush(c), null, g);
    }

    private void Label(DrawingContext dc, string text, double x, double y, double size, Color color, bool center = false, bool bold = false, bool display = false, bool light = false, bool right = false)
    {
        var px = size * _scale;
        if (px < 5.5) return;
        var p = P(x, y);
        var weight = light ? FontWeight.Light : bold ? FontWeight.Bold : FontWeight.Normal;
        Draw.TextAt(dc, text, p.X, p.Y, px, color, weight, display, 0, center ? TextAlignment.Center : right ? TextAlignment.Right : TextAlignment.Left);
    }

    private int HitTheatre(Point p)
    {
        var x = (p.X - _origin.X) / _scale;
        var y = (p.Y - _origin.Y) / _scale;
        for (var n = 1; n <= 12; n++)
            if (TheatreRect(n).Contains(new Point(x, y))) return n;
        return -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var n = HitTheatre(e.GetPosition(this));
        if (n != _hover)
        {
            _hover = n;
            Cursor = n > 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var n = HitTheatre(e.GetPosition(this));
        if (n > 0 && Hospital?.FindTheatre(n) is { } t)
            SelectCommand?.Execute(t);
    }
}
