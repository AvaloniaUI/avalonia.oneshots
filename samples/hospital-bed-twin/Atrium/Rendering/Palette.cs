using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Atrium.Models;

namespace Atrium.Rendering;

/// <summary>The scale-model palette: warm ivory paper, ink-blue linework, butter-yellow structure, pastel departments.</summary>
public static class Palette
{
    public static readonly Color Ivory = Color.Parse("#F7F2E5");
    public static readonly Color Paper = Color.Parse("#FBF8F0");
    public static readonly Color Ink = Color.Parse("#1C2A4E");
    public static readonly Color Ink2 = Color.Parse("#4A5677");
    public static readonly Color Ink3 = Color.Parse("#8A90A5");
    public static readonly Color Butter = Color.Parse("#F5E4A6");
    public static readonly Color ButterPale = Color.Parse("#FBF1CF");
    public static readonly Color ButterDeep = Color.Parse("#E3C978");
    public static readonly Color ButterEdge = Color.Parse("#D2B45F");
    public static readonly Color Corridor = Color.Parse("#F3EBD6");
    public static readonly Color Lawn = Color.Parse("#E5E8CC");
    public static readonly Color LawnDeep = Color.Parse("#CED7AE");
    public static readonly Color Path = Color.Parse("#F1EBDA");
    public static readonly Color Tree = Color.Parse("#A9C49A");
    public static readonly Color TreeDeep = Color.Parse("#86A87A");
    public static readonly Color Glass = Color.Parse("#BFD8E6");
    public static readonly Color Facility = Color.Parse("#EFE9DA");

    public static Color BeddingOf(BedStatus s) => s switch
    {
        BedStatus.Occupied => Color.Parse("#7690CB"),
        BedStatus.Available => Color.Parse("#FFFFFF"),
        BedStatus.Reserved => Color.Parse("#F0C25C"),
        BedStatus.Cleaning => Color.Parse("#CBBBE4"),
        BedStatus.Maintenance => Color.Parse("#CDC6B6"),
        BedStatus.Unavailable => Color.Parse("#9C9DAB"),
        _ => Colors.White,
    };

    public static Color MarkerOf(BedStatus s) => s switch
    {
        BedStatus.Occupied => Color.Parse("#2E4E9E"),
        BedStatus.Available => Color.Parse("#3FA672"),
        BedStatus.Reserved => Color.Parse("#D8901A"),
        BedStatus.Cleaning => Color.Parse("#8660C2"),
        BedStatus.Maintenance => Color.Parse("#DD6446"),
        BedStatus.Unavailable => Color.Parse("#666B7E"),
        _ => Colors.Gray,
    };

    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    public static Color Shade(Color c, double k) =>
        Color.FromArgb(c.A, (byte)Math.Clamp(c.R * k, 0, 255), (byte)Math.Clamp(c.G * k, 0, 255), (byte)Math.Clamp(c.B * k, 0, 255));

    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

    /// <summary>A room's floor colour: its department tint washed into ivory, so the model stays light.</summary>
    public static Color RoomFloor(Room r)
    {
        if (r.Department is null || !r.HasBeds)
            return r.Kind switch
            {
                RoomKind.NurseStation => Color.Parse("#EEE3C4"),
                RoomKind.LiftCore => Color.Parse("#E7E0CF"),
                RoomKind.Reception or RoomKind.Cafe or RoomKind.Pharmacy => Color.Parse("#F2E9D2"),
                _ => Facility,
            };
        return Lerp(Ivory, r.Department.Tint, r.Kind is RoomKind.IcuBay or RoomKind.BirthSuite ? 0.62 : 0.5);
    }

    static readonly Dictionary<uint, ImmutableSolidColorBrush> _brushes = new();
    public static IBrush Brush(Color c)
    {
        uint key = c.ToUInt32();
        if (!_brushes.TryGetValue(key, out var b)) _brushes[key] = b = new ImmutableSolidColorBrush(c);
        return b;
    }

    public static IBrush Brush(Color c, double alpha) => Brush(WithAlpha(c, alpha * c.A / 255.0));

    static readonly Dictionary<(uint, int, int), IPen> _pens = new();
    /// <summary>Cached pens; thickness is quantised to 1/200 so per-frame zoom compensation stays cacheable.</summary>
    public static IPen Pen(Color c, double thickness, int dash = 0)
    {
        int q = (int)Math.Round(thickness * 200);
        var key = (c.ToUInt32(), q, dash);
        if (!_pens.TryGetValue(key, out var p))
        {
            if (_pens.Count > 4000) _pens.Clear();
            var t = q / 200.0;
            ImmutableDashStyle? ds = dash switch
            {
                1 => new ImmutableDashStyle([2.0, 2.2], 0),
                2 => new ImmutableDashStyle([0.1, 2.6], 0),
                3 => new ImmutableDashStyle([5.0, 3.0], 0),
                _ => null,
            };
            _pens[key] = p = new ImmutablePen(c.ToUInt32(), t, ds, dash == 2 ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round);
        }
        return p;
    }

    public static readonly FontFamily Geometric = new("avares://Atrium/Assets/Fonts#Jost");
    public static readonly FontFamily Humanist = new("avares://Atrium/Assets/Fonts#Fira Sans");
    public static readonly Typeface JostLight = new(Geometric, FontStyle.Normal, FontWeight.Light);
    public static readonly Typeface JostRegular = new(Geometric, FontStyle.Normal, FontWeight.Normal);
    public static readonly Typeface JostMedium = new(Geometric, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface JostSemi = new(Geometric, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface Fira = new(Humanist, FontStyle.Normal, FontWeight.Normal);
    public static readonly Typeface FiraMedium = new(Humanist, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface FiraSemi = new(Humanist, FontStyle.Normal, FontWeight.SemiBold);
}

/// <summary>A small cache of formatted text so labels drawn every frame are laid out once.</summary>
public static class Text
{
    static readonly Dictionary<(string, Typeface, double, uint), FormattedText> _cache = new();

    public static FormattedText Get(string s, Typeface tf, double size, Color color)
    {
        size = Math.Round(size * 2) / 2;
        var key = (s, tf, size, color.ToUInt32());
        if (!_cache.TryGetValue(key, out var ft))
        {
            if (_cache.Count > 3000) _cache.Clear();
            ft = new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, Palette.Brush(color));
            _cache[key] = ft;
        }
        return ft;
    }

    public static void Draw(DrawingContext dc, string s, Typeface tf, double size, Color color, Point at, double alignX = 0, double alignY = 0)
    {
        var ft = Get(s, tf, size, color);
        dc.DrawText(ft, new Point(at.X - ft.Width * alignX, at.Y - ft.Height * alignY));
    }
}
