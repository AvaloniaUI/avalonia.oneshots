using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using GlassCockpit.Sim;

namespace GlassCockpit.Drawing;

/// <summary>
/// Draws the plan-view map: terrain raster, rivers, route and navigation symbology.
/// One world-to-screen transform (scale, rotate about the aircraft, translate) serves all of it,
/// which is what makes map rotation and range changes smooth.
/// </summary>
public sealed class MapPainter
{
    readonly MapBitmap _bmp = new();
    StreamGeometry? _rivers;

    double _ownX, _ownY, _ppn, _cwx, _cwy, _cos, _sin, _rot;

    /// <summary>Screen positions of selectable symbols from the last frame.</summary>
    public readonly List<(Waypoint w, Point p)> Hits = new();

    static readonly ImmutablePenCache RiverPens = new(Gfx.Water);
    static readonly Avalonia.Media.Immutable.ImmutablePen RouteDone = Gfx.P(Gfx.Dim, 1.6, true);
    static readonly Avalonia.Media.Immutable.ImmutablePen RouteGlow = Gfx.P(Gfx.B(0x000000, 150), 4.6, true);

    public void SetView(double ownX, double ownY, double pxPerNm, double rotDeg, double centreWx, double centreWy)
    {
        _ownX = ownX;
        _ownY = ownY;
        _ppn = pxPerNm;
        _rot = rotDeg;
        _cwx = centreWx;
        _cwy = centreWy;
        double a = -rotDeg * Geo.D2R;
        _cos = Math.Cos(a);
        _sin = Math.Sin(a);
    }

    public Point ToScreen(double wx, double wy)
    {
        double lx = (wx - _cwx) * _ppn, ly = -(wy - _cwy) * _ppn;
        return new Point(_ownX + lx * _cos - ly * _sin, _ownY + lx * _sin + ly * _cos);
    }

    public void DrawTerrain(DrawingContext c, FlightSim s, Rect view)
    {
        // Farthest corner of the view from the map centre decides how much raster is needed.
        double far = 0;
        foreach (var p in new[] { view.TopLeft, view.TopRight, view.BottomLeft, view.BottomRight })
            far = Math.Max(far, Math.Sqrt((p.X - _ownX) * (p.X - _ownX) + (p.Y - _ownY) * (p.Y - _ownY)));
        _bmp.Ensure(s.Terrain, _cwx, _cwy, far / _ppn + 0.5);

        var m = Matrix.CreateTranslation(-_cwx, _cwy) * Matrix.CreateScale(_ppn, _ppn)
                * Gfx.Rot(-_rot) * Matrix.CreateTranslation(_ownX, _ownY);
        using (c.PushTransform(m))
        {
            using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            {
                c.DrawImage(_bmp.Bitmap, new Rect(0, 0, MapBitmap.Size, MapBitmap.Size),
                    new Rect(_bmp.CentreX - _bmp.Half, -(_bmp.CentreY + _bmp.Half), _bmp.Half * 2, _bmp.Half * 2));
            }
            _rivers ??= BuildRivers(s.Terrain);
            c.DrawGeometry(null, RiverPens.Get(1.5 / _ppn), _rivers);
        }
    }

    static StreamGeometry BuildRivers(Terrain t)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        foreach (var r in t.Rivers)
        {
            ctx.BeginFigure(new Point(r[0], -r[1]), false);
            for (int i = 2; i < r.Length; i += 2) ctx.LineTo(new Point(r[i], -r[i + 1]));
            ctx.EndFigure(false);
        }
        return g;
    }

    public void DrawRoute(DrawingContext c, FlightSim s)
    {
        var plan = s.Plan;
        if (plan.Count == 0) return;
        for (int i = 1; i < plan.Count; i++)
        {
            var a = ToScreen(plan.Wpts[i - 1].X, plan.Wpts[i - 1].Y);
            var b = ToScreen(plan.Wpts[i].X, plan.Wpts[i].Y);
            bool flown = i < plan.Active || (i == plan.Active && plan.HasDirect);
            if (!flown) c.DrawLine(RouteGlow, a, b);
            c.DrawLine(flown ? RouteDone : Gfx.Magenta2, a, b);
        }
        if (plan.HasDirect && plan.To != null)
        {
            var a = ToScreen(plan.DirX, plan.DirY);
            var b = ToScreen(plan.To.X, plan.To.Y);
            c.DrawLine(RouteGlow, a, b);
            c.DrawLine(Gfx.Magenta2, a, b);
        }
    }

    public void DrawSymbols(DrawingContext c, FlightSim s, DisplayState ui, Rect view, double fs, bool allLabels, bool planOnly = false)
    {
        Hits.Clear();
        var plan = s.Plan;
        var to = plan.To;
        foreach (var w in s.Nav.All)
        {
            bool inPlan = plan.Contains(w);
            if (planOnly && !inPlan) continue;
            var p = ToScreen(w.X, w.Y);
            if (p.X < view.X - 8 || p.Y < view.Y - 8 || p.X > view.Right + 8 || p.Y > view.Bottom + 8) continue;
            Hits.Add((w, p));

            var brush = w == to ? Gfx.Magenta : inPlan ? Gfx.White : w.IsAirport ? Gfx.Cyan : Gfx.Dim;
            var pen = w == to ? Gfx.Magenta15 : inPlan ? Gfx.White15 : w.IsAirport ? Gfx.Cyan15 : Gfx.DimThin;
            if (w.IsAirport)
            {
                c.DrawEllipse(Gfx.Shadow, pen, p, 5.5, 5.5);
                double a = (w.RwyHdg - _rot) * Geo.D2R;
                double dx = Math.Sin(a) * 9, dy = -Math.Cos(a) * 9;
                c.DrawLine(pen, new Point(p.X - dx, p.Y - dy), new Point(p.X + dx, p.Y + dy));
            }
            else
            {
                Gfx.Fill(c, Gfx.Shadow, pen, p.X, p.Y - 5.5, p.X + 5, p.Y + 3.5, p.X - 5, p.Y + 3.5);
            }

            if (allLabels || inPlan || w.IsAirport)
            {
                var ft = Gfx.T(w.Id, fs, brush, true);
                var o = new Point(Math.Round(p.X + 9), Math.Round(p.Y - ft.Height - 1));
                c.DrawRectangle(Gfx.Shadow, null, new Rect(o.X - 2, o.Y, ft.Width + 4, ft.Height));
                c.DrawText(ft, o);
            }

            if (w == ui.Selected)
            {
                const double q = 11, k = 4;
                var pn = Gfx.Cyan15;
                Gfx.Line(c, pn, p.X - q, p.Y - q, p.X - q + k, p.Y - q);
                Gfx.Line(c, pn, p.X - q, p.Y - q, p.X - q, p.Y - q + k);
                Gfx.Line(c, pn, p.X + q, p.Y - q, p.X + q - k, p.Y - q);
                Gfx.Line(c, pn, p.X + q, p.Y - q, p.X + q, p.Y - q + k);
                Gfx.Line(c, pn, p.X - q, p.Y + q, p.X - q + k, p.Y + q);
                Gfx.Line(c, pn, p.X - q, p.Y + q, p.X - q, p.Y + q - k);
                Gfx.Line(c, pn, p.X + q, p.Y + q, p.X + q - k, p.Y + q);
                Gfx.Line(c, pn, p.X + q, p.Y + q, p.X + q, p.Y + q - k);
            }
        }
    }

    static readonly StreamGeometry Jet = Gfx.Poly(true,
        0, -11, 2, -6, 2, -2, 11, 4, 11, 6.5, 2, 4, 1.6, 8.5, 5, 11, 5, 12.5, 0, 11.4,
        -5, 12.5, -5, 11, -1.6, 8.5, -2, 4, -11, 6.5, -11, 4, -2, -2, -2, -6);

    /// <summary>Own-aircraft symbol with a slow breathing halo so the eye finds it at once.</summary>
    public void DrawOwnship(DrawingContext c, FlightSim s, double uiTime, double scale = 1)
    {
        var p = ToScreen(s.X, s.Y);
        double pulse = 0.5 + 0.5 * Math.Sin(uiTime * 2.4);
        c.DrawEllipse(null, Gfx.P(Gfx.B(0xFFFFFF, (byte)(40 + 70 * pulse)), 1.2), p, (15 + 6 * pulse) * scale, (15 + 6 * pulse) * scale);
        using (c.PushTransform(Matrix.CreateScale(scale, scale) * Gfx.Rot(s.Heading - _rot) * Matrix.CreateTranslation(p.X, p.Y)))
            c.DrawGeometry(Gfx.White, Gfx.Black1, Jet);
    }

    /// <summary>Dashed track line projected two minutes ahead.</summary>
    public void DrawTrackVector(DrawingContext c, FlightSim s)
    {
        double a = s.Track * Geo.D2R, d = s.Gs / 30.0;
        var p0 = ToScreen(s.X, s.Y);
        var p1 = ToScreen(s.X + Math.Sin(a) * d, s.Y + Math.Cos(a) * d);
        c.DrawLine(TrackPen, p0, p1);
    }

    static readonly Avalonia.Media.Immutable.ImmutablePen TrackPen = Gfx.Dash(Gfx.White, 1.2, 5, 4);
}

/// <summary>Pens whose thickness must be given in world units, cached by rounded size.</summary>
sealed class ImmutablePenCache
{
    readonly IImmutableBrush _brush;
    readonly Dictionary<int, Avalonia.Media.Immutable.ImmutablePen> _pens = new();

    public ImmutablePenCache(IImmutableBrush brush) => _brush = brush;

    public Avalonia.Media.Immutable.ImmutablePen Get(double thickness)
    {
        int key = (int)(thickness * 4000);
        if (_pens.TryGetValue(key, out var p)) return p;
        if (_pens.Count > 400) _pens.Clear();
        p = Gfx.P(_brush, thickness, true);
        _pens[key] = p;
        return p;
    }
}
