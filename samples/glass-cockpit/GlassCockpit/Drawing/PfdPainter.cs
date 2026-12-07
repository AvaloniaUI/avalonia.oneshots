using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using GlassCockpit.Sim;

namespace GlassCockpit.Drawing;

/// <summary>
/// The Primary Flight Display: attitude (conventional or synthetic vision), speed and altitude
/// tapes, vertical speed, horizontal situation indicator and mode annunciations.
/// Everything is recomputed from the simulation state on every frame.
/// </summary>
public sealed class PfdPainter
{
    readonly SvsBitmap _svs = new();
    readonly MapPainter _inset = new();

    double _symSize;
    StreamGeometry? _aircraft, _director;

    static readonly ImmutableSolidColorBrush Panel = Gfx.B(0x05080B);
    static readonly ImmutableSolidColorBrush GroundBand = Gfx.B(0x8A5A1E, 130);
    static readonly ImmutableSolidColorBrush Runway = Gfx.B(0x26292C);
    static readonly ImmutableSolidColorBrush InsetVeil = Gfx.B(0x000000, 80);
    static readonly ImmutablePen White12 = Gfx.P(Gfx.White, 1.2);
    static readonly ImmutablePen BugLead = Gfx.Dash(Gfx.Cyan, 1.2, 4, 4);
    static readonly ImmutablePen CentreDash = Gfx.Dash(Gfx.White, 1.4, 6, 6);
    static readonly ImmutablePen ApproachDash = Gfx.Dash(Gfx.Magenta, 1.4, 5, 5);
    static readonly string[] RoseLabels = { "N", "3", "6", "E", "12", "15", "S", "21", "24", "W", "30", "33" };
    static readonly int[] RollMarks = { -60, -45, -30, -20, -10, 10, 20, 30, 45, 60 };

    double _k;

    public void Render(DrawingContext c, Rect r, Deck deck)
    {
        var s = deck.Sim;
        var ui = deck.Ui;
        double w = r.Width, h = r.Height, x0 = r.X, y0 = r.Y;
        if (w < 120 || h < 160) return;

        double k = _k = Math.Clamp(Math.Min(w / 470, h / 500), 0.74, 1.22);
        bool rev = ui.Reversion;
        double fmaH = Math.Round(24 * k);
        double engH = rev ? Math.Round(36 * k) : 0;
        double attTop = y0 + fmaH + engH;
        double attH = Math.Round((h - fmaH - engH) * (rev ? 0.54 : 0.59));
        double hsiTop = attTop + attH;
        double hsiH = y0 + h - hsiTop;
        double m = 5 * k;
        double spdW = Math.Clamp(w * 0.15, 52, 88), altW = Math.Clamp(w * 0.195, 66, 108), vsiW = Math.Clamp(w * 0.07, 24, 38);
        double spdX = x0 + m, vsiX = x0 + w - m - vsiW, altX = vsiX - altW - 2;
        double cx = (spdX + spdW + altX) / 2, cy = attTop + attH * 0.5;
        double p = attH / 38;
        var att = new Rect(x0, attTop, w, attH);

        using (c.PushClip(r))
        {
            Attitude(c, s, ui, att, cx, cy, p, k);
            double tapeH = attH * 0.78;
            SpeedTape(c, s, ui, new Rect(spdX, cy - tapeH / 2, spdW, tapeH), cy, k);
            AltTape(c, s, ui, new Rect(altX, cy - tapeH / 2, altW, tapeH), cy, k);
            Vsi(c, s, ui, new Rect(vsiX, cy - tapeH * 0.41, vsiW, tapeH * 0.82), cy, k);
            ApproachScales(c, s, att, cx, cy, altX, k);

            c.DrawRectangle(Panel, null, new Rect(x0, hsiTop, w, hsiH));
            Gfx.Line(c, Gfx.FaintThin, x0, hsiTop + 0.5, x0 + w, hsiTop + 0.5);
            Hsi(c, s, ui, new Rect(x0, hsiTop, w, hsiH), cx, k, rev);

            Fma(c, s, new Rect(x0, y0, w, fmaH), k);
            if (rev) EngineRow(c, s, new Rect(x0, y0 + fmaH, w, engH), k);

            if (s.Message.Length > 0 && s.Time < s.MessageUntil)
            {
                var ft = Gfx.T(s.Message, 10.5 * k, Gfx.Amber, true);
                var box = new Rect(cx - ft.Width / 2 - 6, attTop + attH - 20 * k, ft.Width + 12, 16 * k);
                c.DrawRectangle(Gfx.Black, Gfx.Amber15, box, 2, 2);
                c.DrawText(ft, new Point(box.X + 6, box.Center.Y - ft.Height / 2));
            }
        }
    }

    // ------------------------------------------------------------------ attitude

    void Attitude(DrawingContext c, FlightSim s, DisplayState ui, Rect att, double cx, double cy, double p, double k)
    {
        double roll = s.Roll, pitch = s.Pitch, attH = att.Height;
        double big = att.Width + attH;
        var horizon = Matrix.CreateTranslation(0, pitch * p) * Gfx.Rot(-roll) * Matrix.CreateTranslation(cx, cy);
        var rolled = Gfx.Rot(-roll) * Matrix.CreateTranslation(cx, cy);

        using (c.PushClip(att))
        {
            if (ui.Svs)
            {
                _svs.Update(s, ui.UiTime);
                using (c.PushTransform(horizon))
                {
                    c.DrawRectangle(Gfx.B((uint)_svs.ZenithColour), null, new Rect(-big, -2 * big, 2 * big, 2 * big));
                    c.DrawRectangle(Gfx.B((uint)_svs.GroundHaze), null, new Rect(-big, 0, 2 * big, 2 * big));
                }
                // The raster was drawn for a slightly older attitude: slide it to the current one.
                double dp = (pitch - _svs.Pitch) * p, dh = Geo.Wrap180(s.Heading - _svs.Heading) * p;
                double iw = SvsBitmap.W * SvsBitmap.DegPerPx * p, ih = SvsBitmap.Hh * SvsBitmap.DegPerPx * p;
                using (c.PushTransform(Matrix.CreateTranslation(-dh, dp) * rolled))
                using (c.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    c.DrawImage(_svs.Bitmap, new Rect(0, 0, SvsBitmap.W, SvsBitmap.Hh), new Rect(-iw / 2, -ih / 2, iw, ih));

                using (c.PushTransform(rolled))
                {
                    Runways(c, s, p, pitch, k);
                    Gfx.Line(c, Gfx.Black3, -big, pitch * p, big, pitch * p);
                    Gfx.Line(c, White12, -big, pitch * p, big, pitch * p);
                }
            }
            else
            {
                using (c.PushTransform(horizon))
                {
                    c.DrawRectangle(Gfx.Sky, null, new Rect(-big, -2 * big, 2 * big, 2 * big));
                    c.DrawRectangle(Gfx.Ground, null, new Rect(-big, 0, 2 * big, 2 * big));
                    Gfx.Line(c, Gfx.White15, -big, 0, big, 0);
                }
            }

            // Pitch ladder, clipped to a window so it never runs under the roll scale or tapes.
            var ladder = new Rect(cx - attH * 0.37, att.Y + attH * 0.17, attH * 0.74, attH * 0.69);
            using (c.PushClip(ladder))
            using (c.PushTransform(horizon))
            {
                int first = (int)Math.Floor((pitch - 21) / 2.5), last = (int)Math.Ceiling((pitch + 21) / 2.5);
                for (int i = first; i <= last; i++)
                {
                    if (i == 0 || Math.Abs(i) > 36) continue;
                    double y = -i * 2.5 * p;
                    double half = i % 4 == 0 ? attH * 0.15 : i % 2 == 0 ? attH * 0.075 : attH * 0.036;
                    if (ui.Svs) Gfx.Line(c, Gfx.Black3, -half, y, half, y);
                    Gfx.Line(c, Gfx.White15, -half, y, half, y);
                    if (i % 4 == 0)
                    {
                        string t = Gfx.I(Math.Abs(i * 2.5));
                        Gfx.Text(c, t, -half - 9 * k, y, 10.5 * k, Gfx.White, 0, true);
                        Gfx.Text(c, t, half + 9 * k, y, 10.5 * k, Gfx.White, 0, true);
                    }
                }
            }

            // Bank scale turns with the horizon; the pointer below it is fixed to the aircraft.
            double rr = attH * 0.44;
            using (c.PushTransform(rolled))
            {
                foreach (int a in RollMarks)
                {
                    int abs = Math.Abs(a);
                    double len = abs == 30 || abs == 60 ? 11 * k : abs == 45 ? 5 * k : 6.5 * k;
                    double sa = Math.Sin(a * Geo.D2R), ca = Math.Cos(a * Geo.D2R);
                    Gfx.Line(c, Gfx.White15, rr * sa, -rr * ca, (rr + len) * sa, -(rr + len) * ca);
                }
                Gfx.Fill(c, Gfx.White, null, 0, -rr, -6 * k, -rr - 10 * k, 6 * k, -rr - 10 * k);
            }
            bool steep = Math.Abs(roll) > 33;
            Gfx.Fill(c, steep ? Gfx.Amber : null, steep ? Gfx.Amber15 : Gfx.White15,
                cx, cy - rr + 1.5, cx - 6 * k, cy - rr + 11 * k, cx + 6 * k, cy - rr + 11 * k);
            double slip = cx + Math.Clamp(s.Slip, -1, 1) * 9 * k;
            c.DrawRectangle(steep ? Gfx.Amber : Gfx.White, null, new Rect(slip - 6.5 * k, cy - rr + 12.5 * k, 13 * k, 3 * k));

            // Flight path marker in synthetic vision: where the aircraft is actually going.
            if (ui.Svs)
            {
                using (c.PushTransform(rolled))
                {
                    double fx = Math.Clamp(Geo.Wrap180(s.Track - s.Heading), -12, 12) * p, fy = (pitch - s.Fpa) * p;
                    double q = 5 * k;
                    c.DrawEllipse(null, Gfx.Green15, new Point(fx, fy), q, q);
                    Gfx.Line(c, Gfx.Green15, fx - q, fy, fx - q * 2.6, fy);
                    Gfx.Line(c, Gfx.Green15, fx + q, fy, fx + q * 2.6, fy);
                    Gfx.Line(c, Gfx.Green15, fx, fy - q, fx, fy - q * 2);
                }
            }

            // Flight director cue and fixed aircraft reference.
            double size = attH * 0.185, drop = attH * 0.052;
            if (_aircraft == null || Math.Abs(_symSize - size) > 0.01)
            {
                _symSize = size;
                _aircraft = Wings(size, drop, 1, 0.5, 1);
                _director = Wings(size, drop, 1.13, 1.13, 0.58);
            }
            if (s.FdOn)
            {
                double dPitch = Math.Clamp(s.FdPitch - pitch, -9, 9) * p;
                double dRoll = Math.Clamp(s.FdRoll - roll, -32, 32);
                using (c.PushTransform(Gfx.Rot(dRoll) * Matrix.CreateTranslation(cx, cy - dPitch)))
                    c.DrawGeometry(Gfx.Magenta, Gfx.Black1, _director!);
            }
            using (c.PushTransform(Matrix.CreateTranslation(cx, cy)))
                c.DrawGeometry(Gfx.Amber, Gfx.Black1, _aircraft);
            c.DrawRectangle(Gfx.Amber, Gfx.Black1, new Rect(cx - 2.5 * k, cy - 2.5 * k, 5 * k, 5 * k));

            if (s.RadarAlt < 2500)
                Gfx.Text(c, "RA " + Gfx.I(Math.Round(s.RadarAlt / 10) * 10), cx, cy + attH * 0.30, 12 * k, Gfx.Green, 0, true);

            if (s.TerrainWarn && ((int)(ui.UiTime * 3) & 1) == 0)
            {
                bool pull = s.RadarAlt < 450;
                var ft = Gfx.T(pull ? "PULL UP" : "TERRAIN", 14 * k, Gfx.Black, true);
                var box = new Rect(cx - ft.Width / 2 - 8, cy + attH * 0.16, ft.Width + 16, 20 * k);
                c.DrawRectangle(pull ? Gfx.Red : Gfx.Amber, null, box, 2, 2);
                c.DrawText(ft, new Point(box.X + 8, box.Center.Y - ft.Height / 2));
            }
        }
    }

    /// <summary>Two mirrored wedges: outer x, outer-lower y and outer-upper y are scaled per symbol.</summary>
    static StreamGeometry Wings(double size, double drop, double span, double inner, double upper)
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        foreach (int sign in new[] { -1, 1 })
        {
            ctx.BeginFigure(new Point(0, 0), true);
            if (upper < 1)
            {
                // Director: thin wedge lying on top of the aircraft wing.
                ctx.LineTo(new Point(sign * size * span, drop * span));
                ctx.LineTo(new Point(sign * size * span, drop * upper));
            }
            else
            {
                ctx.LineTo(new Point(sign * size * span, drop));
                ctx.LineTo(new Point(sign * size * inner, drop));
            }
            ctx.EndFigure(true);
        }
        return g;
    }

    /// <summary>Projects a ground point into the rolled attitude frame used by synthetic vision.</summary>
    static bool Project(FlightSim s, double wx, double wy, double elev, double p, double pitch, out Point pt)
    {
        double dx = wx - s.X, dy = wy - s.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double az = Geo.Wrap180(Math.Atan2(dx, dy) * Geo.R2D - s.Heading);
        pt = default;
        if (dist < 0.08 || Math.Abs(az) > 48) return false;
        pt = new Point(az * p, pitch * p - 57.2958 * p * (elev - s.Alt) / (dist * Geo.FtPerNm));
        return true;
    }

    void Runways(DrawingContext c, FlightSim s, double p, double pitch, double k)
    {
        foreach (var a in s.Nav.Airports)
        {
            double d = Geo.Dist(s.X, s.Y, a.X, a.Y);
            if (d > 34) continue;
            var (tx, ty) = a.Threshold;
            var (ex, ey) = a.FarEnd;
            double hd = a.RwyHdg * Geo.D2R;
            double px = Math.Cos(hd) * 0.032, py = -Math.Sin(hd) * 0.032;
            bool ok = Project(s, tx - px, ty - py, a.Elev, p, pitch, out var p1)
                      & Project(s, tx + px, ty + py, a.Elev, p, pitch, out var p2)
                      & Project(s, ex + px, ey + py, a.Elev, p, pitch, out var p3)
                      & Project(s, ex - px, ey - py, a.Elev, p, pitch, out var p4);
            if (ok)
            {
                Gfx.Fill(c, Runway, Gfx.White15, p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y, p4.X, p4.Y);
                var m1 = new Point((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2);
                var m2 = new Point((p3.X + p4.X) / 2, (p3.Y + p4.Y) / 2);
                c.DrawLine(CentreDash, m1, m2);
            }
            if (Project(s, a.X, a.Y, a.Elev, p, pitch, out var flag) && d > 4)
            {
                Gfx.Line(c, Gfx.Cyan15, flag.X, flag.Y, flag.X, flag.Y - 16 * k);
                Gfx.Text(c, a.Id, flag.X, flag.Y - 23 * k, 10.5 * k, Gfx.Cyan, 0, true);
            }

            // Extended centreline for the armed approach.
            if (s.AprArmed && s.Plan.Count > 0 && s.Plan.Wpts[^1] == a)
            {
                Point? prev = null;
                for (int i = 0; i <= 12; i++)
                {
                    double wx = tx - Math.Sin(hd) * i, wy = ty - Math.Cos(hd) * i;
                    if (Project(s, wx, wy, a.Elev, p, pitch, out var q))
                    {
                        if (prev != null) c.DrawLine(ApproachDash, prev.Value, q);
                        prev = q;
                    }
                    else prev = null;
                }
            }
        }
    }

    // ------------------------------------------------------------------ tapes

    void SelectedBox(DrawingContext c, Rect box, string text, bool touched, double size)
    {
        c.DrawRectangle(touched ? Gfx.Cyan : Gfx.Black, touched ? null : Gfx.FaintThin, box, 2, 2);
        Gfx.Text(c, text, box.Center.X, box.Center.Y, size, touched ? Gfx.Black : Gfx.Cyan, 0, true);
    }

    void SpeedTape(DrawingContext c, FlightSim s, DisplayState ui, Rect t, double cy, double k)
    {
        c.DrawRectangle(Gfx.TapeBack, Gfx.FaintThin, t);
        double ppk = t.Height / 84.0, ias = s.Ias;
        using (c.PushClip(t))
        {
            int v0 = (int)Math.Floor((ias - 46) / 10) * 10;
            for (int v = v0; v <= ias + 46; v += 10)
            {
                if (v < 40) continue;
                double y = cy - (v - ias) * ppk;
                Gfx.Line(c, Gfx.White15, t.Right - 8 * k, y, t.Right, y);
                if (v % 20 == 0) Gfx.Text(c, Gfx.I(v), t.Right - 11 * k, y, 12 * k, Gfx.White, 1);
            }
            double yVmo = cy - (FlightSim.Vmo - ias) * ppk;
            if (yVmo > t.Y) c.DrawRectangle(Gfx.Red, null, new Rect(t.Right - 4, t.Y, 4, yVmo - t.Y));
            double yMin = cy - (FlightSim.Vmin - ias) * ppk, yCaution = cy - (FlightSim.Vmin + 16 - ias) * ppk;
            if (yCaution < t.Bottom) c.DrawRectangle(Gfx.Amber, null, new Rect(t.Right - 4, yCaution, 4, Math.Min(yMin, t.Bottom) - yCaution));
            if (yMin < t.Bottom) c.DrawRectangle(Gfx.Red, null, new Rect(t.Right - 4, yMin, 4, t.Bottom - yMin));

            double trend = Math.Clamp(s.IasAccel * 8, -40, 40);
            if (Math.Abs(trend) > 1.5) Gfx.Line(c, Gfx.Magenta2, t.Right - 6.5, cy, t.Right - 6.5, cy - trend * ppk);
        }

        double by = Math.Clamp(cy - (s.SelIas - ias) * ppk, t.Y + 4, t.Bottom - 4);
        Gfx.Fill(c, Gfx.Cyan, Gfx.Black1, t.Right + 1, by, t.Right + 6 * k, by - 5 * k, t.Right + 10 * k, by - 5 * k,
            t.Right + 10 * k, by + 5 * k, t.Right + 6 * k, by + 5 * k);

        double bh = 30 * k;
        var win = new Rect(t.X + 2, cy - bh / 2, t.Width - 11 * k, bh);
        Gfx.Fill(c, Gfx.Black, Gfx.White15, win.Right - 1, cy - 5 * k, win.Right + 6 * k, cy, win.Right - 1, cy + 5 * k);
        c.DrawRectangle(Gfx.Black, Gfx.White15, win, 2, 2);
        var numBrush = ias > FlightSim.Vmo || ias < FlightSim.Vmin ? Gfx.Red : Gfx.White;
        using (c.PushClip(win.Deflate(1.5)))
            Gfx.Drum(c, ias, 3, win.Right - 4 * k, cy, 11 * k, 21 * k, 18 * k, numBrush);

        SelectedBox(c, new Rect(t.X, t.Y - 21 * k, t.Width, 18 * k), Gfx.I(s.SelIas), ui.Touched(0), 13 * k);
        string under = s.Mach >= 0.45
            ? "M " + s.Mach.ToString(".000", CultureInfo.InvariantCulture)
            : "GS " + Gfx.I(s.Gs);
        Gfx.Text(c, under, t.Center.X, t.Bottom + 11 * k, 11.5 * k, Gfx.White, 0, true);
    }

    void AltTape(DrawingContext c, FlightSim s, DisplayState ui, Rect t, double cy, double k)
    {
        c.DrawRectangle(Gfx.TapeBack, Gfx.FaintThin, t);
        double ppf = t.Height / 1000.0, alt = s.Alt;
        using (c.PushClip(t))
        {
            double yG = cy - (s.GroundElev - alt) * ppf;
            if (yG < t.Bottom)
            {
                double top = Math.Max(yG, t.Y);
                c.DrawRectangle(GroundBand, null, new Rect(t.X, top, t.Width, t.Bottom - top));
                Gfx.Line(c, Gfx.Amber15, t.X, top, t.Right, top);
            }
            int a0 = (int)Math.Floor((alt - 540) / 100) * 100;
            for (int a = a0; a <= alt + 540; a += 100)
            {
                double y = cy - (a - alt) * ppf;
                Gfx.Line(c, Gfx.White15, t.X, y, t.X + (a % 500 == 0 ? 10 : 6) * k, y);
                if (a % 200 == 0 && a >= 0) Gfx.Text(c, Gfx.I(a), t.Right - 5 * k, y, 11 * k, Gfx.White, 1);
            }
            double trend = Math.Clamp(s.Vs / 10, -460, 460);
            if (Math.Abs(trend) > 15) Gfx.Line(c, Gfx.Magenta2, t.X + 2.5, cy, t.X + 2.5, cy - trend * ppf);
        }

        double by = Math.Clamp(cy - (s.SelAlt - alt) * ppf, t.Y + 4, t.Bottom - 4);
        Gfx.Fill(c, Gfx.Cyan, Gfx.Black1, t.X - 1, by, t.X - 6 * k, by - 5 * k, t.X - 10 * k, by - 5 * k,
            t.X - 10 * k, by + 5 * k, t.X - 6 * k, by + 5 * k);

        double bh = 30 * k;
        var win = new Rect(t.X + 7 * k, cy - bh / 2, t.Width - 7 * k, bh);
        Gfx.Fill(c, Gfx.Black, Gfx.White15, win.X + 1, cy - 5 * k, win.X - 6 * k, cy, win.X + 1, cy + 5 * k);
        c.DrawRectangle(Gfx.Black, Gfx.White15, win, 2, 2);
        using (c.PushClip(win.Deflate(1.5)))
        {
            // Twenty-foot drum on the right, hundreds and thousands to its left.
            double drumW = 19 * k, lineH = 20 * k;
            double baseV = Math.Floor(alt / 20) * 20;
            for (int j = -1; j <= 2; j++)
            {
                double v = baseV + j * 20;
                if (v < 0) continue;
                string label = ((int)v % 100).ToString("00", CultureInfo.InvariantCulture);
                Gfx.Text(c, label, win.Right - 3 * k, cy - (v - alt) / 20 * lineH, 12.5 * k, Gfx.White, 1, true);
            }
            double rem = alt - Math.Floor(alt / 100) * 100;
            double hundreds = Math.Floor(alt / 100) + Math.Clamp((rem - 80) / 20, 0, 1);
            Gfx.Drum(c, hundreds, 3, win.Right - 3 * k - drumW, cy, 10.5 * k, 21 * k, 17.5 * k, Gfx.White);
        }

        SelectedBox(c, new Rect(t.X, t.Y - 21 * k, t.Width, 18 * k), Gfx.I(s.SelAlt), ui.Touched(2), 13 * k);
        Gfx.Text(c, "29.92 IN", t.Center.X, t.Bottom + 11 * k, 11 * k, Gfx.Cyan, 0, true);
    }

    void Vsi(DrawingContext c, FlightSim s, DisplayState ui, Rect v, double cy, double k)
    {
        c.DrawRectangle(Gfx.TapeBack, Gfx.FaintThin, v);
        double half = v.Height / 2 - 7 * k;

        double Y(double fpm)
        {
            double a = Math.Abs(fpm);
            double f = a <= 1000 ? a / 1000 * 0.46 : a <= 2000 ? 0.46 + (a - 1000) / 1000 * 0.27 : 0.73 + Math.Min(a - 2000, 2000) / 2000 * 0.27;
            return cy - Math.Sign(fpm) * f * half;
        }

        Gfx.Line(c, Gfx.White15, v.X, cy, v.X + 8 * k, cy);
        foreach (int mark in new[] { 500, 1000, 2000, 4000 })
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                double y = Y(mark * sign);
                Gfx.Line(c, Gfx.WhiteThin, v.X, y, v.X + (mark == 500 ? 3 : 6) * k, y);
                if (mark != 500) Gfx.Text(c, Gfx.I(mark / 1000), v.X + 12 * k, y, 9.5 * k, Gfx.White);
            }
        }
        if (s.Vert == VertMode.Vs)
            c.DrawRectangle(Gfx.Cyan, null, new Rect(v.X, Y(s.SelVs) - 3, 4.5, 6));
        using (c.PushClip(v.Deflate(1)))
            Gfx.Line(c, Gfx.White2, v.Right + 14 * k, cy, v.X + 5 * k, Y(s.Vs));

        if (s.Vert == VertMode.Vs)
            SelectedBox(c, new Rect(v.X - 6 * k, v.Y - 21 * k, v.Width + 6 * k, 18 * k), Gfx.I(s.SelVs), ui.Touched(3), 10.5 * k);
        double shown = Math.Round(s.Vs / 50) * 50;
        if (Math.Abs(shown) >= 100)
            Gfx.Text(c, Gfx.I(Math.Abs(shown)), v.Right, v.Bottom + 11 * k, 11 * k, Gfx.White, 1, true);
    }

    void ApproachScales(DrawingContext c, FlightSim s, Rect att, double cx, double cy, double altX, double k)
    {
        if (!(s.Lat == LatMode.Loc || (s.AprArmed && s.LocValid))) return;
        double span = att.Height * 0.15;

        // Localiser: the diamond shows where the centreline is relative to the aircraft.
        double ly = att.Bottom - 34 * k;
        for (int i = -2; i <= 2; i++)
            if (i != 0) c.DrawEllipse(null, Gfx.WhiteThin, new Point(cx + i * span / 2, ly), 2.2 * k, 2.2 * k);
        Gfx.Line(c, Gfx.White15, cx, ly - 5 * k, cx, ly + 5 * k);
        double lx = cx - Math.Clamp(s.LocDev / 0.3, -1.25, 1.25) * span;
        Gfx.Fill(c, s.Lat == LatMode.Loc ? Gfx.Magenta : null, Gfx.Magenta15, lx, ly - 5 * k, lx + 5 * k, ly, lx, ly + 5 * k, lx - 5 * k, ly);

        // Glidepath.
        double gx = altX - 20 * k;
        for (int i = -2; i <= 2; i++)
            if (i != 0) c.DrawEllipse(null, Gfx.WhiteThin, new Point(gx, cy + i * span / 2), 2.2 * k, 2.2 * k);
        Gfx.Line(c, Gfx.White15, gx - 5 * k, cy, gx + 5 * k, cy);
        double gy = cy + Math.Clamp(s.GpDev / 260, -1.25, 1.25) * span;
        Gfx.Fill(c, s.Vert == VertMode.Gp ? Gfx.Magenta : null, Gfx.Magenta15, gx, gy - 5 * k, gx + 5 * k, gy, gx, gy + 5 * k, gx - 5 * k, gy);
    }

    // ------------------------------------------------------------------ annunciations

    void Fma(DrawingContext c, FlightSim s, Rect f, double k)
    {
        c.DrawRectangle(Panel, null, f);
        Gfx.Line(c, Gfx.FaintThin, f.X, f.Bottom - 0.5, f.Right, f.Bottom - 0.5);
        double cw = f.Width / 5;
        for (int i = 1; i < 5; i++) Gfx.Line(c, Gfx.FaintThin, f.X + cw * i, f.Y + 3, f.X + cw * i, f.Bottom - 3);

        void Cell(int i, string text, IBrush brush, double changed, double size)
        {
            if (text.Length == 0) return;
            double mx = f.X + cw * (i + 0.5);
            var ft = Gfx.T(text, size, brush, true);
            if (s.Time - changed < 4)
                c.DrawRectangle(null, Gfx.WhiteThin, new Rect(mx - ft.Width / 2 - 4, f.Y + 2.5, ft.Width + 8, f.Height - 6), 1.5, 1.5);
            c.DrawText(ft, new Point(Math.Round(mx - ft.Width / 2), Math.Round(f.Center.Y - ft.Height / 2)));
        }

        Cell(0, s.AtLabel, Gfx.Green, s.AtChangedT, 13 * k);
        Cell(1, s.LatLabel, Gfx.Green, s.LatChangedT, 13 * k);
        if (s.ApOn) Cell(2, "AP", Gfx.Green, s.ApChangedT, 13 * k);
        else if (s.Time - s.ApDisconnectT < 3.5)
        {
            if (((int)(s.Time * 4) & 1) == 0) Cell(2, "AP", Gfx.Red, -99, 13 * k);
        }
        else if (s.FdOn) Cell(2, "FD", Gfx.White, -99, 13 * k);
        string vert = s.Vert == VertMode.Vs ? "VS " + Gfx.I(s.SelVs) : s.VertLabel;
        Cell(3, vert, Gfx.Green, s.VertChangedT, (s.Vert == VertMode.Vs ? 11.5 : 13) * k);
        Cell(4, s.ArmedLabel, Gfx.White, -99, 11 * k);
    }

    /// <summary>Compact engine line shown on the PFD in reversion mode.</summary>
    void EngineRow(DrawingContext c, FlightSim s, Rect e, double k)
    {
        c.DrawRectangle(Panel, null, e);
        Gfx.Line(c, Gfx.FaintThin, e.X, e.Bottom - 0.5, e.Right, e.Bottom - 0.5);
        double cw = e.Width / 4;

        void Group(int i, string title, string left, string right, IBrush brush)
        {
            double gx = e.X + cw * i + 5 * k;
            Gfx.Text(c, title, gx, e.Y + 9 * k, 9 * k, Gfx.Dim, -1, true);
            Gfx.Text(c, left, gx, e.Y + 24 * k, 12 * k, brush, -1, true);
            if (right.Length > 0) Gfx.Text(c, right, e.X + cw * (i + 1) - 6 * k, e.Y + 24 * k, 12 * k, brush, 1, true);
            if (i > 0) Gfx.Line(c, Gfx.FaintThin, e.X + cw * i, e.Y + 4, e.X + cw * i, e.Bottom - 4);
        }

        Group(0, "N1 %", Gfx.F1(s.Eng[0].N1), Gfx.F1(s.Eng[1].N1), Gfx.Green);
        Group(1, "ITT °C", Gfx.I(s.Eng[0].Itt), Gfx.I(s.Eng[1].Itt), s.Eng[0].Itt > 825 ? Gfx.Amber : Gfx.Green);
        Group(2, "FF PPH", Gfx.I(s.Eng[0].Ff / 10) + "0", Gfx.I(s.Eng[1].Ff / 10) + "0", Gfx.Green);
        double fuel = s.FuelL + s.FuelR;
        Group(3, "FUEL LB", Gfx.I(fuel / 10) + "0", "", fuel < 900 ? Gfx.Amber : Gfx.Green);
    }

    // ------------------------------------------------------------------ horizontal situation

    void Hsi(DrawingContext c, FlightSim s, DisplayState ui, Rect a, double cx, double k, bool rev)
    {
        double hr = Math.Min(a.Width * 0.255, (a.Height - 38 * k) / 2);
        if (hr < 24) return;
        double hx = cx, hy = a.Y + 29 * k + hr;
        double hdg = s.Heading;

        if (rev)
        {
            // Reversion: the moving map is folded into the compass rose.
            using (c.PushGeometryClip(new EllipseGeometry(new Rect(hx - hr, hy - hr, hr * 2, hr * 2))))
            {
                var view = new Rect(hx - hr, hy - hr, hr * 2, hr * 2);
                _inset.SetView(hx, hy, hr / ui.RangeNm, hdg, s.X, s.Y);
                _inset.DrawTerrain(c, s, view);
                c.DrawRectangle(InsetVeil, null, view);
                _inset.DrawRoute(c, s);
                _inset.DrawSymbols(c, s, ui, view, 9 * k, false, true);
            }
            Gfx.Text(c, Gfx.I(ui.RangeNm) + " NM", hx + hr * 0.72, hy + hr * 0.86, 9.5 * k, Gfx.Cyan, 0, true);
        }

        var rose = Gfx.Rot(-hdg) * Matrix.CreateTranslation(hx, hy);
        using (c.PushTransform(rose))
        {
            for (int i = 0; i < 72; i++)
            {
                double ang = i * 5 * Geo.D2R, sa = Math.Sin(ang), ca = Math.Cos(ang);
                double len = (i % 2 == 0 ? 9 : 5) * k;
                Gfx.Line(c, White12, sa * hr, -ca * hr, sa * (hr - len), -ca * (hr - len));
            }
            for (int i = 0; i < 12; i++)
                using (c.PushTransform(Gfx.Rot(i * 30)))
                    Gfx.Text(c, RoseLabels[i], 0, -(hr - 19 * k), (i % 3 == 0 ? 14 : 12) * k, Gfx.White, 0, true);

            // Course pointer with cross-track deviation bar.
            bool loc = s.Lat == LatMode.Loc || (s.AprArmed && s.LocValid);
            if (loc || s.HasNav)
            {
                double crs = loc ? s.LocCourse : s.Course;
                double dev = Math.Clamp(loc ? s.LocDev / 0.3 : s.Xte / 2.0, -1.25, 1.25);
                double span = hr * 0.34;
                using (c.PushTransform(Gfx.Rot(crs)))
                {
                    Gfx.Line(c, Gfx.Magenta2, 0, -hr * 0.80, 0, -hr * 0.45);
                    Gfx.Fill(c, Gfx.Magenta, null, 0, -hr * 0.88, -5 * k, -hr * 0.74, 5 * k, -hr * 0.74);
                    Gfx.Line(c, Gfx.Magenta2, 0, hr * 0.45, 0, hr * 0.84);
                    for (int i = -2; i <= 2; i++)
                        if (i != 0) c.DrawEllipse(null, Gfx.WhiteThin, new Point(i * span / 2, 0), 2 * k, 2 * k);
                    Gfx.Line(c, Gfx.Magenta2, -dev * span, -hr * 0.41, -dev * span, hr * 0.41);
                }
            }

            using (c.PushTransform(Gfx.Rot(s.Track)))
                Gfx.Fill(c, null, Gfx.Green15, 0, -hr + 1, 4 * k, -hr + 7 * k, 0, -hr + 13 * k, -4 * k, -hr + 7 * k);

            using (c.PushTransform(Gfx.Rot(s.SelHdg)))
            {
                if (ui.Touched(1)) Gfx.Line(c, BugLead, 0, 0, 0, -hr);
                Gfx.Fill(c, Gfx.Cyan, Gfx.Black1, -7 * k, -hr - 1, -7 * k, -hr - 8 * k, -3 * k, -hr - 8 * k, 0, -hr - 3 * k,
                    3 * k, -hr - 8 * k, 7 * k, -hr - 8 * k, 7 * k, -hr - 1);
            }
        }

        // Fixed parts: lubber mark, reference ticks, aircraft.
        Gfx.Fill(c, Gfx.White, null, hx, hy - hr + 1, hx - 5 * k, hy - hr - 8 * k, hx + 5 * k, hy - hr - 8 * k);
        for (int i = 1; i < 8; i++)
        {
            double ang = i * 45 * Geo.D2R, sa = Math.Sin(ang), ca = Math.Cos(ang);
            Gfx.Line(c, Gfx.White15, hx + sa * (hr + 3), hy - ca * (hr + 3), hx + sa * (hr + 9 * k), hy - ca * (hr + 9 * k));
        }
        Gfx.Line(c, Gfx.White2, hx, hy - 9 * k, hx, hy + 10 * k);
        Gfx.Line(c, Gfx.White2, hx - 9 * k, hy, hx + 9 * k, hy);
        Gfx.Line(c, Gfx.White2, hx - 4 * k, hy + 8 * k, hx + 4 * k, hy + 8 * k);

        var box = new Rect(hx - 23 * k, a.Y + 3 * k, 46 * k, 20 * k);
        c.DrawRectangle(Gfx.Black, Gfx.White15, box, 2, 2);
        using (c.PushClip(box.Deflate(1.5)))
            Gfx.Drum(c, Geo.Wrap360(hdg), 3, box.Right - 7 * k, box.Center.Y, 10.5 * k, 18 * k, 15 * k, Gfx.White, false);

        // Data blocks either side of the rose.
        double lx = a.X + 6 * k, rx = a.Right - 6 * k, y = a.Y + 13 * k, lh = 16 * k;
        Gfx.Text(c, "HDG", lx, y, 9.5 * k, Gfx.Dim, -1, true);
        if (ui.Touched(1)) c.DrawRectangle(Gfx.Cyan, null, new Rect(lx + 27 * k, y - 8 * k, 34 * k, 16 * k), 2, 2);
        Gfx.Text(c, Gfx.Hdg(s.SelHdg) + "°", lx + 30 * k, y, 13 * k, ui.Touched(1) ? Gfx.Black : Gfx.Cyan, -1, true);
        y += lh;
        Gfx.Text(c, "CRS", lx, y, 9.5 * k, Gfx.Dim, -1, true);
        Gfx.Text(c, s.HasNav ? Gfx.Hdg(s.Course) + "°" : "---", lx + 30 * k, y, 13 * k, Gfx.Magenta, -1, true);

        double by = a.Bottom - 10 * k;
        Gfx.Text(c, "TAS", lx, by, 9.5 * k, Gfx.Dim, -1, true);
        Gfx.Text(c, Gfx.I(s.Tas), lx + 30 * k, by, 12.5 * k, Gfx.White, -1, true);
        by -= lh;
        Gfx.Text(c, "GS", lx, by, 9.5 * k, Gfx.Dim, -1, true);
        Gfx.Text(c, Gfx.I(s.Gs), lx + 30 * k, by, 12.5 * k, Gfx.White, -1, true);
        by -= lh + 2 * k;
        // Wind arrow points the way the air is moving, relative to the nose.
        using (c.PushTransform(Gfx.Rot(s.WindDir + 180 - hdg) * Matrix.CreateTranslation(lx + 8 * k, by)))
        {
            Gfx.Line(c, Gfx.White15, 0, 8 * k, 0, -8 * k);
            Gfx.Line(c, Gfx.White15, 0, -8 * k, -4 * k, -3 * k);
            Gfx.Line(c, Gfx.White15, 0, -8 * k, 4 * k, -3 * k);
        }
        Gfx.Text(c, Gfx.Hdg(s.WindDir) + "°/" + Gfx.I(s.WindSpd), lx + 20 * k, by, 11 * k, Gfx.White, -1, true);

        y = a.Y + 13 * k;
        var to = s.Plan.To;
        Gfx.Text(c, to?.Id ?? "-----", rx, y, 13.5 * k, Gfx.Magenta, 1, true);
        y += lh;
        Gfx.Text(c, to != null ? Gfx.F1(s.DistToGo) + " NM" : "", rx, y, 11.5 * k, Gfx.White, 1, true);
        y += lh;
        if (to != null) Gfx.Text(c, Clock(s.EteSec), rx, y, 11.5 * k, Gfx.White, 1, true);

        by = a.Bottom - 10 * k;
        Gfx.Text(c, Clock(s.Time), rx, by, 11 * k, Gfx.Dim, 1, true);
        by -= lh;
        Gfx.Text(c, "SAT " + Gfx.I(s.Oat) + "°C", rx, by, 11 * k, Gfx.White, 1, true);
    }

    public static string Clock(double seconds)
    {
        int t = (int)Math.Max(0, seconds);
        return t >= 3600
            ? (t / 3600).ToString("00", CultureInfo.InvariantCulture) + ":" + (t / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (t % 60).ToString("00", CultureInfo.InvariantCulture)
            : (t / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (t % 60).ToString("00", CultureInfo.InvariantCulture);
    }
}
