using System.Collections.Generic;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LogicAnalyser.Models;

namespace LogicAnalyser.Controls;

/// <summary>Shared drawing resources for the custom-drawn instrument surfaces.</summary>
internal static class Ui
{
    public const string MonoFamily = "avares://LogicAnalyser/Assets/Fonts#IBM Plex Mono";
    public const string SansFamily = "avares://LogicAnalyser/Assets/Fonts#Barlow Condensed";

    private static readonly Typeface[] Faces =
    {
        new(new FontFamily(MonoFamily)),
        new(new FontFamily(MonoFamily), FontStyle.Normal, FontWeight.Medium),
        new(new FontFamily(SansFamily), FontStyle.Normal, FontWeight.Medium),
        new(new FontFamily(SansFamily), FontStyle.Normal, FontWeight.SemiBold),
    };

    public const int Mono = 0, MonoMedium = 1, Sans = 2, SansBold = 3;

    public static readonly Color AccentColor = Color.Parse("#5CE1FF");
    public static readonly Color CursorAColor = Color.Parse("#5CE1FF");
    public static readonly Color CursorBColor = Color.Parse("#FF7EB6");
    public static readonly Color AmberColor = Color.Parse("#FFC857");
    public static readonly Color RedColor = Color.Parse("#FF4D6D");

    public static readonly IBrush Bg0 = B("#070D1C");
    public static readonly IBrush Bg1 = B("#0A1226");
    public static readonly IBrush Panel = B("#16233B");
    public static readonly IBrush PanelHi = B("#1D2D4A");
    public static readonly IBrush Recess = B("#0B1528");
    public static readonly IBrush Line = B("#2A3C5E");
    public static readonly IBrush LineHi = B("#3B5380");
    public static readonly IBrush Text = B("#C9D6EA");
    public static readonly IBrush TextBright = B("#F2F7FF");
    public static readonly IBrush TextDim = B("#7F93B5");
    public static readonly IBrush TextFaint = B("#55698C");
    public static readonly IBrush Dark = B("#070D1C");
    public static readonly IBrush Accent = new ImmutableSolidColorBrush(AccentColor);
    public static readonly IBrush Amber = new ImmutableSolidColorBrush(AmberColor);
    public static readonly IBrush Red = new ImmutableSolidColorBrush(RedColor);
    public static readonly IBrush CursorA = new ImmutableSolidColorBrush(CursorAColor);
    public static readonly IBrush CursorB = new ImmutableSolidColorBrush(CursorBColor);

    public static readonly Pen GridMajor = new(new ImmutableSolidColorBrush(Color.Parse("#2A3C5E"), 0.75), 1);
    public static readonly Pen GridMinor = new(new ImmutableSolidColorBrush(Color.Parse("#2A3C5E"), 0.28), 1);
    public static readonly Pen RowLine = new(new ImmutableSolidColorBrush(Color.Parse("#22324F"), 0.9), 1);
    public static readonly Pen LinePen = new(Line, 1);
    public static readonly Pen LineHiPen = new(LineHi, 1);
    public static readonly Pen TickPen = new(TextFaint, 1);

    private static readonly Color[] KindColors =
    {
        Color.Parse("#3DDC97"), // Start
        Color.Parse("#9BE564"), // RepStart
        Color.Parse("#FF8A5C"), // Stop
        Color.Parse("#FFC857"), // Address
        Color.Parse("#4CC9F0"), // Data
        Color.Parse("#34A77F"), // Ack
        Color.Parse("#FF4D6D"), // Nack
        Color.Parse("#C77DFF"), // Command
        Color.Parse("#FF3B5C"), // Error
        Color.Parse("#6F84A8"), // StartBit
        Color.Parse("#6F84A8"), // StopBit
        Color.Parse("#8FA3C8"), // Parity
        Color.Parse("#7FB7FF"), // Bus
        Color.Parse("#4C5F82"), // Idle
    };

    public sealed class KindStyle
    {
        public Color Color;
        public IBrush Solid = Brushes.Transparent;
        public IBrush[] Fill = new IBrush[3];
        public Pen Stroke = new();
        public Pen Hatch = new();
    }

    public static readonly KindStyle[] Kinds = BuildKinds();

    private static KindStyle[] BuildKinds()
    {
        var list = new KindStyle[KindColors.Length];
        for (int i = 0; i < list.Length; i++)
        {
            var c = KindColors[i];
            bool error = i == (int)SegKind.Error || i == (int)SegKind.Nack;
            list[i] = new KindStyle
            {
                Color = c,
                Solid = new ImmutableSolidColorBrush(c),
                Fill = new IBrush[]
                {
                    new ImmutableSolidColorBrush(c, error ? 0.34 : 0.20),
                    new ImmutableSolidColorBrush(c, error ? 0.50 : 0.36),
                    new ImmutableSolidColorBrush(c, 0.62),
                },
                Stroke = new Pen(new ImmutableSolidColorBrush(c, 0.95), 1),
                Hatch = new Pen(new ImmutableSolidColorBrush(c, 0.55), 1),
            };
        }
        return list;
    }

    public sealed class TraceStyle
    {
        public IBrush Solid = Brushes.Transparent;
        public IBrush Fill = Brushes.Transparent;
        public IBrush Dense = Brushes.Transparent;
        public IBrush Band = Brushes.Transparent;
        public Pen Core = new();
        public Pen Glow = new();
        public Pen GlowStrong = new();
        public Pen Dim = new();
    }

    private static readonly Dictionary<Color, TraceStyle> Traces = new();

    public static TraceStyle Trace(Color c)
    {
        if (Traces.TryGetValue(c, out var s)) return s;
        s = new TraceStyle
        {
            Solid = new ImmutableSolidColorBrush(c),
            Fill = new ImmutableSolidColorBrush(c, 0.075),
            Dense = new ImmutableSolidColorBrush(c, 0.26),
            Band = new ImmutableSolidColorBrush(c, 0.085),
            Core = new Pen(new ImmutableSolidColorBrush(c), 1.3),
            Glow = new Pen(new ImmutableSolidColorBrush(c, 0.20), 3.6),
            GlowStrong = new Pen(new ImmutableSolidColorBrush(c, 0.38), 5),
            Dim = new Pen(new ImmutableSolidColorBrush(c, 0.35), 1, new DashStyle(new double[] { 2, 4 }, 0)),
        };
        Traces[c] = s;
        return s;
    }

    public static IBrush B(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));

    public static IBrush B(Color c, double opacity) => new ImmutableSolidColorBrush(c, opacity);

    private static readonly Dictionary<(string, IBrush, double, int), FormattedText> TextCache = new();

    public static FormattedText Txt(string s, IBrush brush, double size = 11, int face = Mono)
    {
        var key = (s, brush, size, face);
        if (TextCache.TryGetValue(key, out var ft)) return ft;
        if (TextCache.Count > 6000) TextCache.Clear();
        ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Faces[face], size, brush);
        TextCache[key] = ft;
        return ft;
    }
}
