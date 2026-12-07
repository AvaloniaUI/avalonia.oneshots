using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CorVellum.Views;

internal static class Ink
{
    public const string Wine = "#582B32", Text = "#302C2B", Sub = "#746C66", Rule = "#CEC6B9", Blue = "#325C91", Paper = "#FBF8F0";
    public static readonly FontFamily Serif = new("avares://CorVellum/Assets/Fonts#Spectral");
    public static readonly FontFamily Mono = new("avares://CorVellum/Assets/Fonts#IBM Plex Mono");
    public static readonly FontFamily Sans = new("fonts:Inter#Inter");
    private static readonly Dictionary<string, IBrush> Brushes = [];
    private static readonly Dictionary<(string, double), Pen> Pens = [];
    private static readonly Dictionary<string, Geometry> Paths = [];
    public static IBrush B(string color) => Brushes.TryGetValue(color, out var v) ? v : Brushes[color] = new SolidColorBrush(Color.Parse(color));
    public static Pen P(string color, double width = 1) => Pens.TryGetValue((color, width), out var v) ? v : Pens[(color, width)] = new(B(color), width);
    public static Geometry G(string path) => Paths.TryGetValue(path, out var v) ? v : Paths[path] = Geometry.Parse(path);
    public static void Line(DrawingContext c, double x, double y, double x2, double y2, string color, double width = 1) =>
        c.DrawLine(P(color, width), new(x, y), new(x2, y2));
    public static void Label(DrawingContext c, string text, double x, double y, double size = 10, string color = Sub, FontFamily? font = null)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font ?? Mono), size, B(color));
        c.DrawText(ft, new(x, y));
    }
    public static void Stroke(DrawingContext c, IEnumerable<Point> points, string color, double width = 1)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            bool first = true;
            foreach (var p in points)
            {
                if (first) { ctx.BeginFigure(p, false); first = false; } else ctx.LineTo(p);
            }
            if (!first) ctx.EndFigure(false);
        }
        c.DrawGeometry(null, P(color, width), g);
    }
    public static readonly Dictionary<string, string> Symbols = new()
    {
        ["ecg"] = "M1,12 L5,12 8,5 11,19 14,9 16,12 21,12",
        ["beats"] = "M2,16 C5,16 6,16 8,6 C10,23 12,13 14,13 L20,13 M2,12 C5,12 6,12 8,3 C11,18 12,9 15,9 L20,9",
        ["holter"] = "M3,4 H19 V18 H3 Z M5,9 H9 L11,6 13,12 15,9 H18 M6,15 H11",
        ["hrv"] = "M3,3 V18 H20 M6,14 L10,10 13,12 19,5",
        ["axis"] = "M19,11 A8,8 0 1 1 3,11 A8,8 0 1 1 19,11 M11,2 V5 M11,17 V20 M2,11 H5 M17,11 H20 M7,15 L15,6 14,10",
        ["archive"] = "M3,6 H19 V10 H3 Z M4.5,10 V18 H17.5 V10 M8,13 H14",
        ["journal"] = "M4,3 H17 V19 H4 Z M7,3 V19 M10,8 H14 M10,11 H14",
        ["report"] = "M5,2 H14 L18,6 V19 H5 Z M14,2 V7 H18 M8,10 H14 M8,14 H14",
        ["lab"] = "M3,6 H9 M13,6 H19 M3,15 H6 M10,15 H19 M9,3 V9 M6,12 V18",
        ["play"] = "M6,3 L18,11 6,19 Z",
        ["pause"] = "M7,4 V18 M15,4 V18",
        ["menu"] = "M3,5 H19 M3,11 H19 M3,17 H19",
        ["close"] = "M5,5 L17,17 M17,5 L5,17",
        ["measure"] = "M3,6 H19 M5,3 V13 L8,16 M17,3 V13 L14,16",
        ["left"] = "M14,5 L8,11 14,17",
        ["right"] = "M8,5 L14,11 8,17",
        ["bookmark"] = "M5,3 H17 V19 L11,15 5,19 Z",
        ["rotate"] = "M3,8 C5,1 16,1 19,8 M15,8 H19 V4 M19,14 C16,21 6,21 3,14 M3,18 V14 H7",
        ["plus"] = "M4,11 H18 M11,4 V18",
        ["minus"] = "M4,11 H18",
        ["mark"] = "M3,16 L4,12 14,2 18,6 8,16 3,17 Z M12,4 L16,8",
        ["arrow"] = "M3,11 H18 M13,6 L18,11 13,16",
        ["zoom"] = "M15,9 A6,6 0 1 1 3,9 A6,6 0 1 1 15,9 M14,14 L20,20 M6,9 H12 M9,6 V12",
        ["heart"] = "M11,18 C8,15 2,11 2,7 C2,2 8,1 11,6 C15,0 21,3 20,8 C19,12 15,15 11,18 Z",
        ["clock"] = "M19,11 A8,8 0 1 1 3,11 A8,8 0 1 1 19,11 M11,6 V11 L15,13",
        ["down"] = "M5,8 L11,14 17,8"
    };
}
public sealed class Glyph : Control
{
    public string Symbol { get; set; } = "ecg";
    public string Color { get; set; } = Ink.Wine;
    public Glyph() { Width = 18; Height = 18; IsHitTestVisible = false; }
    public override void Render(DrawingContext context)
    {
        if (!Ink.Symbols.TryGetValue(Symbol, out var path)) return;
        using (context.PushTransform(Matrix.CreateScale(Bounds.Width / 22, Bounds.Height / 22)))
            context.DrawGeometry(null, Ink.P(Color, 1.5), Ink.G(path));
    }
}

