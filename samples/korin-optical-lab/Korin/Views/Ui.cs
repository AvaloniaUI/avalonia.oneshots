using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Automation;
using Path = Avalonia.Controls.Shapes.Path;

namespace Korin.Views;

internal static class Ui
{
    internal const string Ink = "#203136", Muted = "#607378", Accent = "#CB4E32", Rule = "#CDD8D8", Paper = "#FCFDFB", Dark = "#142125", Light = "#A7BABB";
    internal static IBrush Brush(string c) => new SolidColorBrush(Color.Parse(c));
    internal static FontFamily Mono { get; } = new("avares://Korin/Assets/Fonts#IBM Plex Mono");
    internal static TextBlock T(string value, double size = 13, string color = Ink, FontWeight? weight = null, bool mono = false)
        => new() { Text = value, FontSize = size, Foreground = Brush(color), FontWeight = weight ?? FontWeight.Normal, FontFamily = mono ? Mono : new FontFamily("fonts:Inter#Inter"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    internal static TextBlock Cap(string value, string color = Muted) => new() { Text = value, FontFamily = Mono, FontSize = 10, LetterSpacing = 1.15, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center };
    internal static StackPanel Stack(double spacing, params Control[] items) { var s = new StackPanel { Spacing = spacing }; foreach (var a in items) s.Children.Add(a); return s; }
    internal static StackPanel Row(double spacing, params Control[] items) { var s = Stack(spacing, items); s.Orientation = Orientation.Horizontal; s.VerticalAlignment = VerticalAlignment.Center; return s; }
    internal static Grid Ends(Control first, Control last)
    { var g = new Grid { ColumnDefinitions = new("*,Auto") }; g.Children.Add(first); Grid.SetColumn(last, 1); g.Children.Add(last); return g; }
    internal static Border Box(Control child, string color = Paper, Thickness? pad = null, bool border = true) => new() { Child = child, Background = Brush(color), Padding = pad ?? new Thickness(0), BorderBrush = Brush(Rule), BorderThickness = new Thickness(border ? 1 : 0), CornerRadius = new CornerRadius(4), ClipToBounds = true };
    internal static Border Hr(string color = Rule) => new() { Height = 1, Background = Brush(color) };
    internal static UniformGrid Tiles(string cls) { var g = new UniformGrid(); g.Classes.Add(cls); return g; }
    internal static WrapPanel Wrap(params Control[] controls) { var p = new WrapPanel(); foreach (var c in controls) { c.Margin = new Thickness(0, 0, 5, 5); p.Children.Add(c); } return p; }
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["retina"] = "M2,12 C5,6 8,4.5 12,4.5 C16,4.5 19,6 22,12 C19,18 16,19.5 12,19.5 C8,19.5 5,18 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12",
        ["field"] = "M12,2 V22 M2,12 H22 M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12",
        ["perimeter"] = "M3,16 A9,10 0 0 1 21,16 Z M5,20 H19 M12,16 L16,9 M6,13 L8,12",
        ["oct"] = "M2,7 Q6,4 10,8 T22,7 M2,12 Q6,9 10,13 T22,12 M2,17 Q6,14 10,18 T22,17",
        ["refraction"] = "M3,8 L8,6 L16,6 L21,8 M3,12 L2,16 L5,20 L9,20 L12,16 L15,20 L19,20 L22,16 L21,12 L16,10 L12,13 L8,10 Z",
        ["iris"] = "M20,12 A8,8 0 1 1 4,12 A8,8 0 1 1 20,12 M12,3 L9,9 L12,12 L18,10 M5,16 L11,16 L14,12 L13,6 M17,19 L16,14",
        ["archive"] = "M3,6 H21 V10 H3 Z M5,10 V20 H19 V10 M9,14 H15",
        ["journal"] = "M5,3 H19 V21 H5 Z M8,3 V21 M11,8 H16 M11,12 H16 M11,16 H15",
        ["consult"] = "M3,4 H21 V16 H3 Z M12,16 V21 M7,22 L12,19 L17,22",
        ["report"] = "M5,2 H14 L19,7 V22 H5 Z M14,2 V8 H19 M8,12 H16 M8,16 H16",
        ["link"] = "M9,14 L15,8 M8,17 L6,19 C2,21 0,16 3,13 L7,9 C9,7 11,7 13,9 M11,15 C13,17 15,16 17,14 L21,10 C24,6 20,2 17,5 L15,7",
        ["menu"] = "M3,6 H21 M3,12 H21 M3,18 H21",
        ["chev"] = "M6,9 L12,15 L18,9",
        ["arrow"] = "M4,12 H20 M14,6 L20,12 L14,18",
        ["reset"] = "M4,8 A8,8 0 1 1 4,16 M4,3 V9 H10",
        ["sliders"] = "M3,6 H10 M14,6 H21 M3,12 H15 M19,12 H21 M3,18 H6 M10,18 H21 M10,3 V9 M16,9 V15 M7,15 V21",
        ["pan"] = "M7,12 V7 Q8,4 10,7 V11 V4 Q12,1 13,5 V11 V5 Q16,3 16,6 V11 V8 Q19,6 19,9 V15 Q19,21 14,21 H11 Q9,21 7,18 L4,13 Q3,10 6,11 Z",
        ["distance"] = "M3,18 L17,4 L21,8 L7,22 Z M14,7 L17,10 M10,11 L12,13 M6,15 L9,18",
        ["ellipse"] = "M21,12 A9,6 0 1 1 3,12 A9,6 0 1 1 21,12",
        ["outline"] = "M2,17 Q7,4 10,6 T9,16 Q11,21 16,12 T22,11",
        ["point"] = "M12,2 V8 M12,16 V22 M2,12 H8 M16,12 H22 M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12",
        ["label"] = "M4,5 H20 M12,5 V20 M8,20 H16",
        ["close"] = "M5,5 L19,19 M19,5 L5,19",
        ["clock"] = "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,6 V12 L17,15",
        ["export"] = "M12,2 V15 M7,10 L12,15 L17,10 M3,15 V21 H21 V15",
        ["layers"] = "M2,8 L12,3 L22,8 L12,13 Z M3,13 L12,18 L21,13 M3,17 L12,22 L21,17",
        ["compare"] = "M3,4 H21 V20 H3 Z M12,2 V22",
        ["user"] = "M15,7 A3,3 0 1 1 9,7 A3,3 0 1 1 15,7 M4,21 C4,12 20,12 20,21",
        ["logo"] = "M12,1 L21.5,6.5 V17.5 L12,23 L2.5,17.5 V6.5 Z M12,1 L17.7,11 H11.4 M21.5,6.5 L15.5,17 H10 M21.5,17.5 H10 L7,12 M12,23 L6.3,13 L9.4,7.5 M2.5,17.5 L8.5,7 H14 M2.5,6.5 H14 L17,12"
    };
    internal static Control Icon(string key, string color = Muted, double size = 17)
    {
        var path = new Path { Data = Geometry.Parse(Paths[key]), Stroke = Brush(color), StrokeThickness = key == "logo" ? 1.9 : 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round };
        var canvas = new Canvas { Width = 24, Height = 24 }; canvas.Children.Add(path);
        return new Viewbox { Child = canvas, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
    }
    internal static Button Btn(string title, Action action, string? icon = null, bool selected = false, string style = "outline")
    {
        var b = new Button { Content = icon == null ? (object)title : Row(7, Icon(icon, selected ? Accent : Muted), T(title, 12, selected ? Accent : Ink, FontWeight.Medium)) }; b.Classes.Add(style); if (selected) b.Classes.Add("active");
        b.Click += (_, _) => action(); AutomationProperties.SetName(b, title); return b;
    }
    internal static Button IconButton(string title, string icon, Action act, bool selected = false)
    {
        var b = Btn(title, act, null, selected); b.Content = Icon(icon, selected ? Accent : Muted, 16); b.Padding = new Thickness(7); ToolTip.SetTip(b, title); return b;
    }
}
