using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Taktwerk.Controls;

/// <summary>Shared palette, fonts and drawing helpers for the custom drawn controls.</summary>
public static class Ui
{
    public const uint Graphite0 = 0xFF111315, Graphite1 = 0xFF15171A, Graphite2 = 0xFF1C1F23, Graphite3 = 0xFF23272C,
        Graphite4 = 0xFF2B3036, Graphite5 = 0xFF353B42, Line = 0xFF3D444C, Dim = 0xFF7E8791, Fg = 0xFFE4E8EC,
        Alu = 0xFFC9CED3, AluDark = 0xFFAEB4BA, Orange = 0xFFFF6A13, Ice = 0xFFBFE6F5, IceDeep = 0xFF9FD8E8,
        Cyan = 0xFF2FD6F0, Amber = 0xFFFFB020, Green = 0xFF3DDC84, Red = 0xFFFF3B30;

    private static readonly Dictionary<uint, IImmutableSolidColorBrush> BrushCache = new();
    private static readonly Dictionary<ulong, ImmutablePen> Pens = new();
    private static readonly Dictionary<int, Typeface> Faces = new();

    public static readonly FontFamily MonoFamily = new("avares://Taktwerk/Assets/Fonts#IBM Plex Mono");
    public static readonly FontFamily DisplayFamily = new("avares://Taktwerk/Assets/Fonts#Barlow Condensed");

    public static IImmutableSolidColorBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
        {
            b = new ImmutableSolidColorBrush(Color.FromUInt32(argb));
            BrushCache[argb] = b;
        }

        return b;
    }

    public static IImmutableSolidColorBrush Brush(uint rgb, double alpha) =>
        Brush((rgb & 0x00FFFFFF) | ((uint)(alpha * 255) << 24));

    public static ImmutablePen Pen(uint argb, double thickness)
    {
        ulong key = ((ulong)argb << 16) | (uint)(thickness * 100);
        if (!Pens.TryGetValue(key, out var p))
        {
            p = new ImmutablePen(Brush(argb), thickness);
            Pens[key] = p;
        }

        return p;
    }

    public static Typeface Mono(FontWeight weight = FontWeight.Normal) => Face(MonoFamily, weight, 0);
    public static Typeface Display(FontWeight weight = FontWeight.SemiBold) => Face(DisplayFamily, weight, 1);

    private static Typeface Face(FontFamily family, FontWeight weight, int slot)
    {
        int key = slot * 10000 + (int)weight;
        if (!Faces.TryGetValue(key, out var f))
        {
            f = new Typeface(family, FontStyle.Normal, weight);
            Faces[key] = f;
        }

        return f;
    }

    public static FormattedText Text(string text, Typeface face, double size, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);

    public static StreamGeometry Polygon(params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], true);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(true);
        return g;
    }

    public static uint Mix(uint a, uint b, double t)
    {
        uint Ch(int shift) => (uint)(((a >> shift) & 255) + (((b >> shift) & 255) - (double)((a >> shift) & 255)) * t);
        return 0xFF000000 | (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }
}
