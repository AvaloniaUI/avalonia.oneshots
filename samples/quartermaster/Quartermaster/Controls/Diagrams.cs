using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.Controls;

/// <summary>
/// The inspection drawing: the equipment outline as a ghost, its eight subsystems drawn inside it and numbered.
/// Subsystems can be selected, the drawing can be pulled apart into an exploded view, and annotations pinned to it.
/// </summary>
public class InspectionDiagram : Control
{
    public static readonly StyledProperty<Asset?> AssetProperty = AvaloniaProperty.Register<InspectionDiagram, Asset?>(nameof(Asset));
    public static readonly StyledProperty<int> SelectedSubProperty =
        AvaloniaProperty.Register<InspectionDiagram, int>(nameof(SelectedSub), 0, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<bool> ExplodedProperty = AvaloniaProperty.Register<InspectionDiagram, bool>(nameof(Exploded));
    public static readonly StyledProperty<bool> PinModeProperty = AvaloniaProperty.Register<InspectionDiagram, bool>(nameof(PinMode));
    public static readonly StyledProperty<ICommand?> PinCommandProperty = AvaloniaProperty.Register<InspectionDiagram, ICommand?>(nameof(PinCommand));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<InspectionDiagram, int>(nameof(Revision));

    readonly Tween _explode = new(), _pulse = new();
    double _e, _sel = 1;
    readonly Rect[] _rects = new Rect[8];
    readonly Point[] _balloons = new Point[8];
    int _hover = -1;

    static InspectionDiagram() =>
        AffectsRender<InspectionDiagram>(AssetProperty, SelectedSubProperty, PinModeProperty, RevisionProperty);

    public Asset? Asset { get => GetValue(AssetProperty); set => SetValue(AssetProperty, value); }
    public int SelectedSub { get => GetValue(SelectedSubProperty); set => SetValue(SelectedSubProperty, value); }
    public bool Exploded { get => GetValue(ExplodedProperty); set => SetValue(ExplodedProperty, value); }
    public bool PinMode { get => GetValue(PinModeProperty); set => SetValue(PinModeProperty, value); }
    public ICommand? PinCommand { get => GetValue(PinCommandProperty); set => SetValue(PinCommandProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ExplodedProperty)
        {
            double from = _e, to = Exploded ? 1 : 0;
            if (VisualRoot == null) { _e = to; return; }
            _explode.Run(480, p => { _e = from + (to - from) * p; InvalidateVisual(); });
        }
        else if (change.Property == SelectedSubProperty && VisualRoot != null)
            _pulse.Run(260, p => { _sel = p; InvalidateVisual(); });
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _explode.Stop(); _pulse.Stop();
        _e = Exploded ? 1 : 0; _sel = 1;
    }

    (double s, double ox, double ground, double dh) Frame()
    {
        var m = Asset!.Model;
        double w = Bounds.Width, h = Bounds.Height, dh = EquipmentArt.DrawnHeight(m);
        double s = Math.Min((w - 50) / (m.Length * (1 + .42 * _e) + .6), (h - 92) / (dh * (1 + .5 * _e)));
        return (s, (w - m.Length * s) / 2, (h + dh * s) / 2 - 8, dh);
    }

    void Layout()
    {
        var a = Asset;
        if (a == null) return;
        var m = a.Model;
        var (s, ox, ground, dh) = Frame();
        var subs = Catalog.SubsOf(a.Category);
        double mx = ox + m.Length * s / 2, my = ground - dh * s / 2;
        for (int i = 0; i < 8; i++)
        {
            var d = subs[i];
            var r = new Rect(ox + d.X * m.Length * s, ground - (d.Y + d.H) * dh * s, d.W * m.Length * s, d.H * dh * s);
            var c = r.Center;
            _rects[i] = r.Translate(new Vector((c.X - mx) * .42 * _e, (c.Y - my) * .5 * _e));
        }
        // balloons sit in a row above or below the drawing, spaced so they never touch
        double top = ground - dh * s * (1 + .5 * _e) / 2 - dh * s / 2 - 20, bottom = Math.Min(Bounds.Height - 36, ground + dh * s * .25 * _e + 26);   // above the caption line
        top = Math.Max(14, top);
        foreach (bool upper in new[] { true, false })
        {
            var idx = Enumerable.Range(0, 8).Where(i => (_rects[i].Center.Y < my) == upper).OrderBy(i => _rects[i].Center.X).ToList();
            double last = double.MinValue;
            foreach (int i in idx)
            {
                double x = Math.Max(_rects[i].Center.X, last + 26);
                _balloons[i] = new Point(x, upper ? top : bottom);
                last = x;
            }
            double over = last - (Bounds.Width - 14);
            if (over > 0) foreach (int i in idx) _balloons[i] = new Point(_balloons[i].X - over, _balloons[i].Y);
        }
    }

    int Hit(Point p)
    {
        for (int i = 7; i >= 0; i--)
        {
            var b = _balloons[i];
            if ((p.X - b.X) * (p.X - b.X) + (p.Y - b.Y) * (p.Y - b.Y) < 144) return i;
        }
        for (int i = 7; i >= 0; i--)
            if (_rects[i].Inflate(2).Contains(p)) return i;
        return -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Asset == null) return;
        int h = Hit(e.GetPosition(this));
        if (h == _hover) return;
        _hover = h;
        Cursor = new Cursor(h >= 0 ? StandardCursorType.Hand : PinMode ? StandardCursorType.Cross : StandardCursorType.Arrow);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var a = Asset;
        if (a == null) return;
        var p = e.GetPosition(this);
        if (PinMode)
        {
            var (s, ox, ground, dh) = Frame();
            var at = new Point(Math.Clamp((p.X - ox) / (a.Model.Length * s), -.08, 1.08), Math.Clamp((ground - p.Y) / (dh * s), -.05, 1.2));
            if (PinCommand?.CanExecute(at) == true) PinCommand.Execute(at);
            e.Handled = true;
            return;
        }
        int h = Hit(p);
        if (h >= 0) SetCurrentValue(SelectedSubProperty, h);
        e.Handled = true;
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Ink.Paper, null, new Rect(0, 0, w, h));
        Ink.Grid(dc, new Rect(0, 0, w, h), 10);
        Ink.Corners(dc, new Rect(4.5, 4.5, w - 9, h - 9), Ink.Olive);
        var a = Asset;
        if (a == null || w < 60 || h < 60) return;
        var m = a.Model;
        Layout();
        var (s, ox, ground, dh) = Frame();
        var subs = Catalog.SubsOf(a.Category);

        dc.DrawLine(Ink.Pen(Ink.Faint, 1), new Point(14, Math.Round(ground) + .5), new Point(w - 14, Math.Round(ground) + .5));
        using (dc.PushOpacity(1 - .55 * _e))
            EquipmentArt.Draw(new Art(dc, s, ox, ground, ArtMode.Ghost, a.Category), m);

        var pen = Ink.Pen(Ink.Charcoal, 1.1);
        var thin = Ink.Pen(Ink.B("#A023251F"), .8);
        int sel = Math.Clamp(SelectedSub, 0, 7);
        for (int i = 0; i < 8; i++)
        {
            var r = _rects[i];
            if (_e > .02)
            {
                var d = subs[i];
                var home = new Point(ox + (d.X + d.W / 2) * m.Length * s, ground - (d.Y + d.H / 2) * dh * s);
                dc.DrawLine(Ink.Pen(Ink.OliveLight, 1, true), home, r.Center);
                dc.DrawEllipse(Ink.OliveLight, null, home, 2, 2);
            }
            var tone = ((Avalonia.Media.Immutable.ImmutableSolidColorBrush)Ink.Score(a.SubCond[i])).Color;
            ComponentArt.Draw(dc, subs[i].Kind, r, Ink.B(Ink.Shade(tone, 1.45)), pen, thin);
            if (i == _hover && i != sel) dc.DrawRectangle(null, Ink.Pen(Ink.Olive, 1, true), r.Inflate(3));
        }
        var sr = _rects[sel].Inflate(4 + (1 - _sel) * 9);
        dc.DrawRectangle(Ink.B("#18C2551B"), Ink.Pen(Ink.Orange, 1.6), sr);
        Ink.Corners(dc, sr.Inflate(3), Ink.Orange, 7);

        for (int i = 0; i < 8; i++)
        {
            var b = _balloons[i];
            var r = _rects[i];
            bool on = i == sel;
            var target = new Point(Math.Clamp(b.X, r.X + 2, r.Right - 2), b.Y < r.Y ? r.Y : r.Bottom);
            dc.DrawLine(Ink.Pen(on ? Ink.Orange : Ink.Charcoal, on ? 1.5 : .9), new Point(b.X, b.Y + (b.Y < r.Y ? 10 : -10)), target);
            dc.DrawEllipse(on ? Ink.Orange : Ink.Charcoal, null, target, 2, 2);
            dc.DrawEllipse(on ? Ink.Orange : i == _hover ? Ink.OlivePale : Ink.Paper, Ink.Pen(on ? Ink.OrangeDark : Ink.Charcoal, 1.3), b, 10, 10);
            dc.Text($"{i + 1}", b.X, b.Y, Ink.MonoSemi, 11, on ? Ink.White : Ink.Charcoal, 0, true);
        }

        for (int i = 0; i < a.Pins.Count; i++)
        {
            var pin = a.Pins[i];
            var p = new Point(ox + pin.X * m.Length * s, ground - pin.Y * dh * s);
            string tag = $"N{i + 1} {pin.Text}";
            tag = Ink.Trim(tag, Ink.MonoMed, 9.5, 170);
            double tw = Ink.Ft(tag, Ink.MonoMed, 9.5, Ink.White).Width + 10;
            bool left = p.X + tw + 12 > w;
            double tx = left ? p.X - tw - 10 : p.X + 10;
            dc.DrawLine(Ink.Pen(Ink.OrangeDark, 1.2), p, new Point(left ? tx + tw : tx, p.Y - 14));
            dc.DrawEllipse(Ink.Paper, Ink.Pen(Ink.OrangeDark, 1.6), p, 3.5, 3.5);
            dc.DrawRectangle(Ink.OrangeDark, null, new Rect(tx, p.Y - 22, tw, 16));
            dc.Text(tag, tx + 5, p.Y - 21, Ink.MonoMed, 9.5, Ink.White);
        }

        dc.Text($"{a.Id} · {m.Code} · {(_e > .5 ? "EXPLODED ARRANGEMENT" : "CUTAWAY ARRANGEMENT")}", 14, h - 20, Ink.MonoReg, 9.5, Ink.Muted);
        dc.Text(PinMode ? "ANNOTATE: CLICK THE DRAWING TO PLACE A NOTE" : "SCALE 1:" + Math.Round(3780 / Math.Max(1, s)), w - 14, h - 20, Ink.MonoReg, 9.5, PinMode ? Ink.OrangeDark : Ink.Muted, 1);
    }
}

/// <summary>
/// The depot drawn in isometric projection: racking, climate cages, containers, equipment bays and loading docks,
/// shaded by the selected overlay. Every storage location is selectable.
/// </summary>
public class WarehouseIso : Control
{
    public static readonly StyledProperty<IReadOnlyList<StorageLocation>?> LocationsProperty =
        AvaloniaProperty.Register<WarehouseIso, IReadOnlyList<StorageLocation>?>(nameof(Locations));
    public static readonly StyledProperty<int> OverlayProperty = AvaloniaProperty.Register<WarehouseIso, int>(nameof(Overlay));
    public static readonly StyledProperty<StorageLocation?> SelectedProperty =
        AvaloniaProperty.Register<WarehouseIso, StorageLocation?>(nameof(Selected), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<StorageLocation?> MarkedProperty = AvaloniaProperty.Register<WarehouseIso, StorageLocation?>(nameof(Marked));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<WarehouseIso, int>(nameof(Revision));

    const double Cx = .866, Cy = .5, FloorX = 48, FloorY = 30;
    double _s = 1, _ox, _oy;
    readonly List<(Point[] Hull, StorageLocation L)> _hulls = new();
    StorageLocation? _hover;

    static readonly string[] OccRamp = { "#D8D5AC", "#A9B36B", "#C4972B", "#B5461C" };
    static readonly string[] TempRamp = { "#6F8A97", "#9DB0AE", "#C9BA90", "#C98A2B" };
    static readonly (string Holds, string Colour)[] HoldColours =
    {
        ("FILTERS & BELTS", "#B8A45A"), ("RUNNING GEAR", "#6E6B5E"), ("ELECTRICAL", "#5E7480"), ("SEALS, GASKETS & HOSES", "#8E6B55"),
        ("BATTERIES", "#4E7A6A"), ("ELECTRONICS & COMMS", "#7A6E94"), ("TYRES", "#3F4239"), ("PUMPS & ASSEMBLIES", "#A9793A"),
        ("INJECTION EQUIPMENT", "#9B4E3A"), ("BULK / OVERFLOW", "#A99F86"), ("EQUIPMENT ASSET", "#7B8457"), ("GOODS IN / OUT", "#C4972B"),
    };

    static WarehouseIso() => AffectsRender<WarehouseIso>(LocationsProperty, OverlayProperty, SelectedProperty, MarkedProperty, RevisionProperty);

    public IReadOnlyList<StorageLocation>? Locations { get => GetValue(LocationsProperty); set => SetValue(LocationsProperty, value); }
    public int Overlay { get => GetValue(OverlayProperty); set => SetValue(OverlayProperty, value); }
    public StorageLocation? Selected { get => GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }
    public StorageLocation? Marked { get => GetValue(MarkedProperty); set => SetValue(MarkedProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    Point P(double x, double y, double z = 0) => new(_ox + (x - y) * Cx * _s, _oy + (x + y) * Cy * _s - z * _s);

    static StreamGeometry Poly(params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], true);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(true);
        return g;
    }

    static bool Inside(Point[] poly, Point p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if (poly[i].Y > p.Y != poly[j].Y > p.Y && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        return inside;
    }

    StorageLocation? Hit(Point p)
    {
        for (int i = _hulls.Count - 1; i >= 0; i--)
            if (Inside(_hulls[i].Hull, p)) return _hulls[i].L;
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var h = Hit(e.GetPosition(this));
        if (h == _hover) return;
        _hover = h;
        Cursor = h != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var h = Hit(e.GetPosition(this));
        if (h != null) SetCurrentValue(SelectedProperty, h);
    }

    Color Tone(StorageLocation l) => Color.Parse(Overlay switch
    {
        0 => OccRamp[Math.Min(3, (int)(l.Occupancy * 4))],
        1 => HoldColour(l.Holds),
        _ => TempRamp[l.TempC <= 12 ? 0 : l.TempC <= 18 ? 1 : l.TempC <= 24 ? 2 : 3],
    });

    static string HoldColour(string holds)
    {
        foreach (var h in HoldColours)
            if (h.Holds == holds) return h.Colour;
        return "#A99F86";
    }

    void Box(DrawingContext dc, double x, double y, double w, double d, double z0, double z1, Color c, IPen? pen, double opacity = 1)
    {
        using (dc.PushOpacity(opacity))
        {
            dc.DrawGeometry(Ink.B(Ink.Shade(c, .8)), pen, Poly(P(x + w, y, z1), P(x + w, y + d, z1), P(x + w, y + d, z0), P(x + w, y, z0)));
            dc.DrawGeometry(Ink.B(c), pen, Poly(P(x, y + d, z1), P(x + w, y + d, z1), P(x + w, y + d, z0), P(x, y + d, z0)));
            dc.DrawGeometry(Ink.B(Ink.Shade(c, 1.22)), pen, Poly(P(x, y, z1), P(x + w, y, z1), P(x + w, y + d, z1), P(x, y + d, z1)));
        }
    }

    void FloorText(DrawingContext dc, string text, double x, double y, double size)
    {
        // lay the lettering on the floor plane by using the projection itself as the transform
        var m = new Matrix(Cx * _s, Cy * _s, -Cx * _s, Cy * _s, P(x, y).X, P(x, y).Y);
        using (dc.PushTransform(m))
            Stencil.Draw(dc, text, 0, 0, size, Ink.B("#5C4B5330"));
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Ink.Paper, null, new Rect(0, 0, w, h));
        Ink.Grid(dc, new Rect(0, 0, w, h), 10);
        var locs = Locations;
        if (locs == null || w < 80 || h < 80) return;
        _s = Math.Min((w - 16) / ((FloorX + FloorY) * Cx), (h - 44) / ((FloorX + FloorY) * Cy + 5.5));
        _ox = (w - (FloorX + FloorY) * Cx * _s) / 2 + FloorY * Cx * _s;
        _oy = (h - 26 - ((FloorX + FloorY) * Cy + 5.5) * _s) / 2 + 5.5 * _s;
        var line = Ink.Pen(Ink.Charcoal, Math.Clamp(_s / 12, .6, 1.1));
        var fine = Ink.Pen(Ink.B("#7023251F"), .7);

        // floor slab, back walls, floor grid and markings
        dc.DrawGeometry(Ink.B("#D9CFAE"), Ink.Pen(Ink.Olive, 1.2), Poly(P(0, 0), P(FloorX, 0), P(FloorX, FloorY), P(0, FloorY)));
        dc.DrawGeometry(Ink.B("#C4B88F"), line, Poly(P(0, 0, 3.2), P(FloorX, 0, 3.2), P(FloorX, 0), P(0, 0)));
        dc.DrawGeometry(Ink.B("#B5A97F"), line, Poly(P(0, 0, 3.2), P(0, 16, 3.2), P(0, 16), P(0, 0)));
        for (double gx = 6; gx < FloorX; gx += 6) dc.DrawLine(Ink.Pen(Ink.B("#22404A2A"), 1), P(gx, 0), P(gx, FloorY));
        for (double gy = 6; gy < FloorY; gy += 6) dc.DrawLine(Ink.Pen(Ink.B("#22404A2A"), 1), P(0, gy), P(FloorX, gy));
        var lane = Ink.Pen(Ink.B("#C4972B"), Math.Max(1, _s * .16), true);
        dc.DrawLine(lane, P(1, 18.6), P(46, 18.6));
        dc.DrawLine(lane, P(30.4, 1), P(30.4, 18.6));
        if (_s > 5.5)
        {
            FloorText(dc, "RACKING", 3, 18.4, 1.9);
            FloorText(dc, "CONTAINER YARD", 32, 15.6, 1.5);
            FloorText(dc, "EQUIPMENT BAYS", 2, 29.4, 1.5);
        }

        _hulls.Clear();
        foreach (var l in locs.OrderBy(l => l.X + l.W / 2 + l.Y + l.D / 2))
        {
            var c = Tone(l);
            double z = l.H;
            switch (l.Kind)
            {
                case LocKind.Rack:
                    Box(dc, l.X, l.Y, l.W, l.D, 0, z, c, line);
                    for (int lv = 1; lv < 4; lv++)
                    {
                        dc.DrawLine(fine, P(l.X, l.Y + l.D, z * lv / 4), P(l.X + l.W, l.Y + l.D, z * lv / 4));
                        dc.DrawLine(fine, P(l.X + l.W, l.Y, z * lv / 4), P(l.X + l.W, l.Y + l.D, z * lv / 4));
                    }
                    int crates = (int)Math.Round(l.Occupancy * 12);
                    for (int k = 0; k < crates; k++)
                    {
                        double bx = l.X + .15 + (k % 3) * (l.W - .3) / 3, bz = z * (k / 3) / 4 + .06;
                        dc.DrawGeometry(Ink.B(Ink.Shade(c, .62)), null, Poly(P(bx, l.Y + l.D, bz + z / 4 * .62), P(bx + (l.W - .3) / 3 - .14, l.Y + l.D, bz + z / 4 * .62),
                            P(bx + (l.W - .3) / 3 - .14, l.Y + l.D, bz), P(bx, l.Y + l.D, bz)));
                    }
                    break;
                case LocKind.Cage:
                    Box(dc, l.X, l.Y, l.W, l.D, 0, .5, Ink.Shade(c, .8), line);
                    Box(dc, l.X + .5, l.Y + .5, l.W - 1.4, l.D - 1.4, .5, .5 + (z - .9) * Math.Max(.15, l.Occupancy), Ink.Shade(c, .9), fine);
                    Box(dc, l.X, l.Y, l.W, l.D, .5, z, c, line, .38);
                    for (double mx = .5; mx < l.W; mx += .5) dc.DrawLine(fine, P(l.X + mx, l.Y + l.D, .5), P(l.X + mx, l.Y + l.D, z));
                    for (double my = .5; my < l.D; my += .5) dc.DrawLine(fine, P(l.X + l.W, l.Y + my, .5), P(l.X + l.W, l.Y + my, z));
                    break;
                case LocKind.Container:
                    Box(dc, l.X, l.Y, l.W, l.D, 0, z, c, line);
                    for (double mx = .3; mx < l.W; mx += .3) dc.DrawLine(fine, P(l.X + mx, l.Y + l.D, .12), P(l.X + mx, l.Y + l.D, z - .12));
                    dc.DrawLine(line, P(l.X + l.W, l.Y + l.D / 2, .1), P(l.X + l.W, l.Y + l.D / 2, z - .1));
                    break;
                case LocKind.Bay:
                    dc.DrawGeometry(Ink.B(Color.FromArgb(120, c.R, c.G, c.B)), Ink.Pen(Ink.Olive, 1.2, true), Poly(P(l.X, l.Y), P(l.X + l.W, l.Y), P(l.X + l.W, l.Y + l.D), P(l.X, l.Y + l.D)));
                    if (l.Occupant != null)
                    {
                        var m = l.Occupant.Model;
                        var body = Ink.CatColor(m.Category);
                        double len = Math.Min(l.D - .6, m.Length * .82), hh = Math.Min(2.9, m.Height * .8), y0 = l.Y + (l.D - len) / 2;
                        Box(dc, l.X + .55, y0, l.W - 1.1, len, .35, hh * .62, body, line);
                        Box(dc, l.X + .7, y0 + len * .62, l.W - 1.4, len * .3, hh * .62, hh, Ink.Shade(body, 1.1), line);
                    }
                    break;
                default:
                    Box(dc, l.X, l.Y, l.W, l.D, 0, z, c, line);
                    if (l.DockNote != null)
                    {
                        Box(dc, l.X + .5, l.Y + .5, 1.2, 1.2, z, z + 1.0, Color.Parse("#A9793A"), line);
                        Box(dc, l.X + 2.1, l.Y + .8, 1.4, 1.1, z, z + .7, Color.Parse("#8E6B55"), line);
                        Box(dc, l.X + 2.2, l.Y + .9, 1.1, .9, z + .7, z + 1.3, Color.Parse("#A9793A"), line);
                    }
                    break;
            }
            if (Overlay == 2 && l.ConditionWatch)
            {
                var top = P(l.X + l.W / 2, l.Y + l.D / 2, z + .3);
                dc.DrawGeometry(Ink.B("#9E2F1F"), Ink.Pen(Ink.White, 1), Poly(new Point(top.X, top.Y - 15), new Point(top.X + 8, top.Y - 1), new Point(top.X - 8, top.Y - 1)));
                dc.DrawLine(Ink.Pen(Ink.White, 1.6), new Point(top.X, top.Y - 10.5), new Point(top.X, top.Y - 5.5));
                dc.DrawRectangle(Ink.White, null, new Rect(top.X - .8, top.Y - 4.2, 1.6, 1.6));
            }
            _hulls.Add((new[] { P(l.X, l.Y, z), P(l.X + l.W, l.Y, z), P(l.X + l.W, l.Y, 0), P(l.X + l.W, l.Y + l.D, 0), P(l.X, l.Y + l.D, 0), P(l.X, l.Y + l.D, z) }, l));
            if (_s > 8.5 || l.Kind is LocKind.Cage or LocKind.Container && _s > 5)
            {
                var tc = P(l.X + l.W / 2, l.Y + l.D / 2, l.Kind == LocKind.Bay ? (l.Occupant != null ? 3.1 : 0) : z);
                dc.Text(l.Code, tc.X, tc.Y - 1, Ink.MonoSemi, Math.Clamp(_s * .95, 8, 10.5), Ink.Charcoal, 0, true);
            }
        }

        foreach (var (hull, l) in _hulls)
        {
            if (l == Marked && l != Selected) dc.DrawGeometry(null, Ink.Pen(Ink.Orange, 2, true), Poly(hull));
            if (l == _hover && l != Selected) dc.DrawGeometry(Ink.B("#30F6F1DF"), Ink.Pen(Ink.Charcoal, 1.6), Poly(hull));
        }
        var sel = Selected;
        if (sel != null)
        {
            var hull = _hulls.FirstOrDefault(x => x.L == sel).Hull;
            if (hull != null)
            {
                dc.DrawGeometry(Ink.B("#26C2551B"), Ink.Pen(Ink.Orange, 2.5), Poly(hull));
                var tip = P(sel.X + sel.W / 2, sel.Y + sel.D / 2, sel.H + .2);
                string tag = $"{sel.Code} · {sel.Occupancy * 100:0}% · {sel.TempC:0.0}C";
                double tw = Ink.Ft(tag, Ink.MonoSemi, 10.5, Ink.White).Width + 12;
                double tx = Math.Clamp(tip.X - tw / 2, 2, Math.Max(2, w - tw - 2)), ty = Math.Max(30, tip.Y - 40);   // stays clear of the plan title
                dc.DrawLine(Ink.Pen(Ink.Orange, 1.5), tip, new Point(tip.X, ty + 18));
                dc.DrawRectangle(Ink.Orange, null, new Rect(tx, ty, tw, 18));
                dc.Text(tag, tx + 6, ty + 2.5, Ink.MonoSemi, 10.5, Ink.White);
            }
        }

        // legend, scale bar
        double lx = 10, ly = h - 20;
        string[] labels = Overlay switch
        {
            0 => new[] { "0-25%", "25-50%", "50-75%", "75-100%" },
            2 => new[] { "<12C", "12-18C", "18-24C", ">24C" },
            _ => Array.Empty<string>(),
        };
        string[] ramp = Overlay == 0 ? OccRamp : TempRamp;
        dc.Text(Overlay switch { 0 => "OCCUPANCY", 1 => "INVENTORY CATEGORY", _ => "STORAGE CONDITIONS" }, lx, ly - 15, Ink.CondSemi, 12.5, Ink.OliveDark);
        if (Overlay == 1)
        {
            double x = lx;
            foreach (var (holds, colour) in HoldColours)
            {
                string t = holds.Length > 12 && w < 900 ? holds[..10] + "." : holds;
                double tw = Ink.Ft(t, Ink.MonoReg, 8.5, Ink.Charcoal).Width;
                if (x + tw + 16 > w - 8) break;
                dc.DrawRectangle(Ink.B(colour), null, new Rect(x, ly + 1, 9, 9));
                dc.Text(t, x + 12, ly, Ink.MonoReg, 8.5, Ink.Charcoal);
                x += tw + 22;
            }
        }
        else
            for (int i = 0; i < 4; i++)
            {
                dc.DrawRectangle(Ink.B(ramp[i]), null, new Rect(lx + i * 68, ly + 1, 9, 9));
                dc.Text(labels[i], lx + i * 68 + 13, ly, Ink.MonoReg, 9, Ink.Charcoal);
            }
        double sb = 10 * _s * Cx;
        dc.DrawLine(Ink.Pen(Ink.Charcoal, 2), new Point(w - 14 - sb, 16), new Point(w - 14, 16));
        dc.DrawLine(Ink.Pen(Ink.Charcoal, 1), new Point(w - 14 - sb, 12), new Point(w - 14 - sb, 20));
        dc.DrawLine(Ink.Pen(Ink.Charcoal, 1), new Point(w - 14, 12), new Point(w - 14, 20));
        dc.Text("10 M", w - 14 - sb / 2, 20, Ink.MonoReg, 9, Ink.Charcoal, 0);
        Stencil.Draw(dc, "DEPOT 04 · STORES HALL B", 12, 8, 15, Ink.OliveDark);
    }
}
