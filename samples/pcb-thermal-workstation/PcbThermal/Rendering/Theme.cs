using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;

namespace PcbThermal.Rendering;

/// <summary>Colours, fonts and cached drawing primitives shared by every custom-drawn surface.</summary>
public static class Theme
{
    public static readonly FontFamily LabelFamily = new("avares://PcbThermal/Assets/Fonts#Barlow Condensed");
    public static readonly FontFamily MonoFamily = new("avares://PcbThermal/Assets/Fonts#IBM Plex Mono");
    public static readonly FontFamily DisplayFamily = new("avares://PcbThermal/Assets/Fonts#Poppins");

    public static readonly Typeface Label = new(LabelFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface LabelBold = new(LabelFamily, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface Mono = new(MonoFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface MonoBold = new(MonoFamily, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface Display = new(DisplayFamily, FontStyle.Normal, FontWeight.Bold);

    public static readonly Color Canvas = Color.Parse("#E7EBEF");
    public static readonly Color Paper = Color.Parse("#F3F5F7");
    public static readonly Color Ink = Color.Parse("#2A3B52");
    public static readonly Color InkSoft = Color.Parse("#5A6B82");
    public static readonly Color InkFaint = Color.Parse("#8494A8");
    public static readonly Color Divider = Color.Parse("#A9B3BF");
    public static readonly Color DividerStrong = Color.Parse("#8492A3");
    public static readonly Color Accent = Color.Parse("#2F4460");
    public static readonly Color Ok = Color.Parse("#2E8B6A");
    public static readonly Color Warm = Color.Parse("#D9A21B");
    public static readonly Color Hot = Color.Parse("#E0672B");
    public static readonly Color Crit = Color.Parse("#C92A2A");

    private static readonly Dictionary<uint, ImmutableSolidColorBrush> Brushes = new();
    private static readonly Dictionary<(uint, int, int), IPen> Pens = new();
    private static readonly Dictionary<(string, int, uint), FormattedText> Texts = new();

    public static ImmutableSolidColorBrush B(Color c)
    {
        uint k = c.ToUInt32();
        if (!Brushes.TryGetValue(k, out var b)) Brushes[k] = b = new ImmutableSolidColorBrush(c);
        return b;
    }

    public static ImmutableSolidColorBrush B(uint argb) => B(Color.FromUInt32(argb));

    public static ImmutableSolidColorBrush B(Color c, double opacity) => B(Color.FromArgb((byte)Math.Clamp(opacity * 255, 0, 255), c.R, c.G, c.B));

    /// <summary>Cached pen; <paramref name="cap"/> 0 = flat, 1 = round.</summary>
    public static IPen P(Color c, double width, int cap = 0)
    {
        var k = (c.ToUInt32(), (int)Math.Round(width * 10000), cap);
        if (!Pens.TryGetValue(k, out var p))
        {
            if (Pens.Count > 4000) Pens.Clear();
            Pens[k] = p = new ImmutablePen(B(c), width, null, cap == 1 ? PenLineCap.Round : PenLineCap.Flat,
                cap == 1 ? PenLineJoin.Round : PenLineJoin.Miter);
        }
        return p;
    }

    public static IPen P(uint argb, double width, int cap = 0) => P(Color.FromUInt32(argb), width, cap);

    public static IPen Dashed(Color c, double width, double on, double off, double offset = 0)
        => new ImmutablePen(B(c), width, new ImmutableDashStyle([on, off], offset));

    private static int Id(Typeface t) => t.Equals(Label) ? 0 : t.Equals(LabelBold) ? 1 : t.Equals(Mono) ? 2 : t.Equals(MonoBold) ? 3 : 4;

    /// <summary>Screen-space text at a real pixel size (not cached: values change every frame).</summary>
    public static FormattedText Text(string s, Typeface face, double size, IBrush brush)
        => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);

    /// <summary>Text laid out once at a 32-unit em size and scaled by the caller: used for everything printed on the board.</summary>
    public static FormattedText Cached(string s, Typeface face, Color color)
    {
        var k = (s, Id(face), color.ToUInt32());
        if (!Texts.TryGetValue(k, out var t))
        {
            if (Texts.Count > 6000) Texts.Clear();
            Texts[k] = t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 32, B(color));
        }
        return t;
    }

    public const double CachedEm = 32;

    /// <summary>Draws board-space text centred (or aligned) on a point, rotated in 90° steps.</summary>
    public static void BoardText(DrawingContext ctx, string s, double x, double y, double size, Color color,
        Typeface face, int rotation = 0, int align = 0)
    {
        if (string.IsNullOrEmpty(s)) return;
        var t = Cached(s, face, color);
        double k = size / CachedEm;
        var m = Matrix.CreateScale(k, k) * Matrix.CreateRotation(rotation * Math.PI / 180) * Matrix.CreateTranslation(x, y);
        using (ctx.PushTransform(m))
        {
            double ox = align < 0 ? 0 : align > 0 ? -t.Width : -t.Width / 2;
            ctx.DrawText(t, new Point(ox, -t.Height / 2));
        }
    }

    public static Color Mix(Color a, Color b, double f) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * f), (byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));

    public static Color StatusColor(int level) => level switch { 0 => Ok, 1 => Warm, 2 => Hot, _ => Crit };

    /// <summary>0 nominal, 1 warm, 2 hot, 3 over the rated maximum.</summary>
    public static int StatusLevel(double temp, double tmax)
        => temp >= tmax ? 3 : temp >= tmax * 0.85 ? 2 : temp >= tmax * 0.65 ? 1 : 0;

    public static string StatusName(int level) => level switch { 0 => "NOMINAL", 1 => "WARM", 2 => "HOT", _ => "OVER LIMIT" };

    /// <summary>A tiling brushed-aluminium texture: horizontal streaks, generated once in code.</summary>
    public static IBrush CreateAluminiumBrush(int seed, byte baseLevel)
    {
        const int w = 256, h = 96;
        var px = new int[w * h];
        var rng = new Random(seed);
        for (int y = 0; y < h; y++)
        {
            double row = (rng.NextDouble() - 0.5) * 9;
            double run = 0;
            for (int x = 0; x < w; x++)
            {
                run = run * 0.94 + (rng.NextDouble() - 0.5) * 1.6;
                int v = (int)Math.Clamp(baseLevel + row + run, 0, 255);
                int r = Math.Clamp(v - 4, 0, 255), g = Math.Clamp(v - 1, 0, 255), b = Math.Clamp(v + 4, 0, 255);
                px[y * w + x] = unchecked((int)(0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b));
            }
        }
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = bmp.Lock())
        {
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, fb.Address + y * fb.RowBytes, w);
        }
        return new ImageBrush(bmp)
        {
            TileMode = TileMode.Tile,
            // Fill, not None: with None a HiDPI browser canvas draws the bitmap at device pixels, centred in a
            // tile twice its size, which leaves untextured gaps.
            Stretch = Stretch.Fill,
            DestinationRect = new RelativeRect(0, 0, w, h, RelativeUnit.Absolute),
        };
    }
}
