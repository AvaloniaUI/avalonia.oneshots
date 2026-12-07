using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Threading;
using Quartermaster.Models;

namespace Quartermaster.Drawing;

/// <summary>Palette, pens, typefaces and small drawing helpers shared by every custom-drawn control.</summary>
public static class Ink
{
    static readonly Dictionary<string, IBrush> Brushes = new();
    static readonly Dictionary<(IBrush, double, bool), IPen> Pens = new();

    public static IBrush B(string hex)
    {
        if (!Brushes.TryGetValue(hex, out var b)) Brushes[hex] = b = new ImmutableSolidColorBrush(Color.Parse(hex));
        return b;
    }

    public static IBrush B(Color c) => new ImmutableSolidColorBrush(c);

    public static IPen Pen(IBrush b, double t = 1, bool dash = false)
    {
        if (!Pens.TryGetValue((b, t, dash), out var p))
            Pens[(b, t, dash)] = p = new Pen(b, t) { DashStyle = dash ? new DashStyle(new double[] { 4, 3 }, 0) : null, LineJoin = PenLineJoin.Round, LineCap = PenLineCap.Flat };
        return p;
    }

    public static readonly IBrush Sand = B("#E2D6B4"), Paper = B("#EEE6CD"), PaperDeep = B("#D5C7A0"), SandDark = B("#C9BA90"),
        Olive = B("#4B5330"), OliveDark = B("#33391F"), OliveLight = B("#7B8457"), OlivePale = B("#B7BB93"),
        Charcoal = B("#23251F"), Muted = B("#5F6152"), Faint = B("#8E8C6E"), Orange = B("#C2551B"), OrangeDark = B("#98400F"),
        White = B("#F6F1DF"), Steel = B("#8A9088"), Tyre = B("#2B2D27"), Glass = B("#9DB0AE"), Lamp = B("#E9D58A");

    public static readonly FontFamily Cond = new("avares://Quartermaster/Assets/Fonts#Barlow Condensed");
    public static readonly FontFamily Mono = new("avares://Quartermaster/Assets/Fonts#IBM Plex Mono");
    public static readonly Typeface CondSemi = new(Cond, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface CondMed = new(Cond, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface CondReg = new(Cond);
    public static readonly Typeface MonoReg = new(Mono);
    public static readonly Typeface MonoMed = new(Mono, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface MonoSemi = new(Mono, FontStyle.Normal, FontWeight.SemiBold);

    public static FormattedText Ft(string s, Typeface tf, double size, IBrush b) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, b);

    /// <summary>Draws text; align -1 left, 0 centre, 1 right. Returns the text width.</summary>
    public static double Text(this DrawingContext dc, string s, double x, double y, Typeface tf, double size, IBrush b, int align = -1, bool middle = false)
    {
        var ft = Ft(s, tf, size, b);
        double w = ft.Width;
        dc.DrawText(ft, new Point(align == 0 ? x - w / 2 : align > 0 ? x - w : x, middle ? y - ft.Height / 2 : y));
        return w;
    }

    public static string Trim(string s, Typeface tf, double size, double maxWidth)
    {
        if (maxWidth <= 0) return "";
        if (Ft(s, tf, size, Charcoal).Width <= maxWidth) return s;
        while (s.Length > 1 && Ft(s + "..", tf, size, Charcoal).Width > maxWidth) s = s[..^1];
        return s + "..";
    }

    static readonly IBrush[] StatusBrushes = { B("#5F7A34"), B("#3F6F82"), B("#C4972B"), B("#9E2F1F") };
    public static IBrush Status(AdminStatus s) => StatusBrushes[(int)s];

    public static IBrush Grade(string g) => g switch { "A" => B("#5F7A34"), "B" => B("#9B9C3F"), "C" => B("#C98A2B"), _ => B("#9E2F1F") };

    public static IBrush Score(double score) => Grade(score >= 80 ? "A" : score >= 62 ? "B" : score >= 45 ? "C" : "D");

    static readonly Color[] CatColors =
    {
        Color.Parse("#6C7448"), Color.Parse("#58614A"), Color.Parse("#C7A342"), Color.Parse("#7B8A83"),
        Color.Parse("#D8D0B4"), Color.Parse("#5E7480"), Color.Parse("#A99367")
    };
    public static Color CatColor(EquipCategory c) => CatColors[(int)c];
    public static IBrush Cat(EquipCategory c) => B(CatColors[(int)c].ToString());

    static readonly IBrush[] TaskBrushes = { B("#66783C"), B("#3F6F82"), B("#C2551B"), B("#6E5A3A"), B("#23251F") };
    public static IBrush Task(TaskType t) => TaskBrushes[(int)t];

    public static Color Shade(Color c, double f) =>
        f <= 1 ? Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f))
               : Color.FromRgb((byte)(c.R + (255 - c.R) * (f - 1)), (byte)(c.G + (255 - c.G) * (f - 1)), (byte)(c.B + (255 - c.B) * (f - 1)));

    /// <summary>Finely ruled engineering grid: light minor rules with a heavier rule every fifth line.</summary>
    public static void Grid(DrawingContext dc, Rect r, double step = 8)
    {
        var minor = Pen(B("#16404A2A"), 1);
        var major = Pen(B("#2E404A2A"), 1);
        int i = 0;
        for (double x = r.X; x <= r.Right + .5; x += step, i++)
            dc.DrawLine(i % 5 == 0 ? major : minor, new Point(Math.Round(x) + .5, r.Y), new Point(Math.Round(x) + .5, r.Bottom));
        i = 0;
        for (double y = r.Y; y <= r.Bottom + .5; y += step, i++)
            dc.DrawLine(i % 5 == 0 ? major : minor, new Point(r.X, Math.Round(y) + .5), new Point(r.Right, Math.Round(y) + .5));
    }

    /// <summary>Registration marks in the corners of a drawing frame.</summary>
    public static void Corners(DrawingContext dc, Rect r, IBrush b, double len = 9)
    {
        var p = Pen(b, 1.5);
        foreach (var (x, y, dx, dy) in new[] { (r.X, r.Y, 1, 1), (r.Right, r.Y, -1, 1), (r.X, r.Bottom, 1, -1), (r.Right, r.Bottom, -1, -1) })
        {
            dc.DrawLine(p, new Point(x, y), new Point(x + dx * len, y));
            dc.DrawLine(p, new Point(x, y), new Point(x, y + dy * len));
        }
    }

    static IBrush? _sandTex, _paperTex;
    public static IBrush SandTexture => _sandTex ??= MakePaper(Color.Parse("#E2D6B4"), 11);
    public static IBrush PaperTexture => _paperTex ??= MakePaper(Color.Parse("#EEE6CD"), 29);

    /// <summary>
    /// A subtle tiled paper texture: fibres and speckles blended into a pixel buffer, so the tile is identical on
    /// every rendering backend. The brush stretches the bitmap to fill its tile: with Stretch.None the bitmap is
    /// sized by the surface's pixel density, and on a 2x browser canvas it covers only a quarter of each tile.
    /// </summary>
    static IBrush MakePaper(Color baseColor, int seed)
    {
        try
        {
            const int n = 256;
            var px = new byte[n * n * 4];
            for (int i = 0; i < n * n; i++)
            {
                px[i * 4] = baseColor.B; px[i * 4 + 1] = baseColor.G; px[i * 4 + 2] = baseColor.R; px[i * 4 + 3] = 255;
            }
            void Blend(int x, int y, byte r, byte g, byte b, double a)
            {
                x = ((x % n) + n) % n; y = ((y % n) + n) % n;   // wraps, so the tile has no seam
                int o = (y * n + x) * 4;
                px[o] = (byte)(px[o] + (b - px[o]) * a);
                px[o + 1] = (byte)(px[o + 1] + (g - px[o + 1]) * a);
                px[o + 2] = (byte)(px[o + 2] + (r - px[o + 2]) * a);
            }
            var rng = new Random(seed);
            for (int i = 0; i < 620; i++)
            {
                int x = rng.Next(n), y = rng.Next(n);
                bool dark = rng.NextDouble() < .55;
                byte r = dark ? (byte)70 : (byte)255, g = dark ? (byte)60 : (byte)250, b = dark ? (byte)30 : (byte)230;
                double a = rng.Next(8, 22) / 255.0;
                if (rng.NextDouble() < .3)
                {
                    double ang = rng.NextDouble() * Math.PI, len = 2 + rng.NextDouble() * 5;
                    for (double t = 0; t < len; t += .7)
                        Blend((int)Math.Round(x + Math.Cos(ang) * t), (int)Math.Round(y + Math.Sin(ang) * t), r, g, b, a * .8);
                }
                else
                {
                    Blend(x, y, r, g, b, a);
                    if (rng.NextDouble() < .5) Blend(x + 1, y, r, g, b, a * .6);
                    if (rng.NextDouble() < .3) Blend(x, y + 1, r, g, b, a * .6);
                }
            }
            var bmp = new WriteableBitmap(new PixelSize(n, n), new Vector(96, 96), PixelFormats.Bgra8888, AlphaFormat.Opaque);
            using (var fb = bmp.Lock())
                for (int y = 0; y < n; y++)
                    System.Runtime.InteropServices.Marshal.Copy(px, y * n * 4, fb.Address + y * fb.RowBytes, n * 4);
            return new ImageBrush(bmp) { TileMode = TileMode.Tile, Stretch = Stretch.Fill, DestinationRect = new RelativeRect(0, 0, n, n, RelativeUnit.Absolute) };
        }
        catch (Exception)
        {
            return B(baseColor);
        }
    }
}

/// <summary>A minimal timer-driven tween used for annotation draw-on and profile transitions.</summary>
public sealed class Tween
{
    DispatcherTimer? _timer;
    DateTime _start;

    public void Run(double ms, Action<double> tick)
    {
        _timer?.Stop();
        _start = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) =>
        {
            double t = Math.Min(1, (DateTime.UtcNow - _start).TotalMilliseconds / ms);
            tick(1 - Math.Pow(1 - t, 3));
            if (t >= 1) _timer?.Stop();
        };
        _timer.Start();
        tick(0);
    }

    public void Stop() => _timer?.Stop();
}
