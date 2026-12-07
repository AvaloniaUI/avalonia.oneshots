using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using ShapePath = Avalonia.Controls.Shapes.Path;
using HA = Avalonia.Layout.HorizontalAlignment;
using VA = Avalonia.Layout.VerticalAlignment;

namespace Sonarada.Views;

internal static class Design
{
    internal const string Ink = "#223D32", Muted = "#637166", Pine = "#183D32", Green = "#38674E", Paper = "#F8F7F2", White = "#FFFEF9", Line = "#DADDD2", Gold = "#D4B779", Blue = "#42697A";
    internal static readonly FontFamily Serif = new("avares://Sonarada/Assets/Fonts#Lora");
    internal static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
    internal static TextBlock T(string text, double size = 14, string color = Ink, bool serif = false, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, Foreground = Brush(color), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VA.Center };
        if (serif) t.FontFamily = Serif;
        if (bold) t.FontWeight = FontWeight.SemiBold;
        return t;
    }
    internal static TextBlock Eyebrow(string text, string color = Muted)
    {
        var t = T(text, 10, color, bold: true); t.LetterSpacing = 1.45; return t;
    }
    internal static StackPanel Stack(double gap, params Control[] items)
    {
        var p = new StackPanel { Spacing = gap };
        foreach (var c in items) p.Children.Add(c);
        return p;
    }
    internal static StackPanel Row(double gap, params Control[] items)
    {
        var p = Stack(gap, items); p.Orientation = Orientation.Horizontal; p.VerticalAlignment = VA.Center; return p;
    }
    internal static Border Box(Control child, string fill = White, double pad = 18, string? outline = Line, double radius = 9)
        => new()
        {
            Child = child,
            Background = Brush(fill),
            Padding = new Thickness(pad),
            CornerRadius = new CornerRadius(radius),
            BorderBrush = outline == null ? null : Brush(outline),
            BorderThickness = new Thickness(outline == null ? 0 : 1)
        };
    internal static Control Rule(string color = Line) => new Border { Height = 1, Background = Brush(color) };
    internal static Grid Pair(Control left, Control right, bool naturalLeft = false, double gap = 9)
    {
        var grid = new Grid { ColumnDefinitions = new(naturalLeft ? "Auto,*" : "*,Auto"), ColumnSpacing = gap };
        grid.Children.Add(left); Grid.SetColumn(right, 1); grid.Children.Add(right); return grid;
    }
    internal static Grid Columns(Control left, Control right)
    {
        var grid = new JournalGrid(false);
        var r = new ContentControl { Content = right, HorizontalContentAlignment = HA.Stretch, VerticalContentAlignment = VA.Top }; r.Classes.Add("right");
        grid.Children.Add(new ContentControl { Content = left, HorizontalContentAlignment = HA.Stretch, VerticalContentAlignment = VA.Top });
        grid.Children.Add(r); return grid;
    }
    internal static Button Click(Control content, Action action, string label)
    {
        var b = new Button { Content = content, HorizontalAlignment = HA.Stretch }; b.Classes.Add("surface");
        AutomationProperties.SetName(b, label); b.Click += (_, _) => action(); return b;
    }
    internal static Button ActionButton(string label, Action action, string? icon = null, bool light = false, bool secondary = false)
    {
        var color = light ? Pine : secondary ? Green : White;
        var text = T(label, 13, color, bold: true);
        Control content = icon == null ? text : Row(9, text, Icon(icon, 15, color));
        var box = Box(content, light ? "#F4EAD0" : secondary ? "#E8EEE3" : Green, 0, null, 5); box.Padding = new Thickness(15, 10);
        var b = Click(box, action, label); b.HorizontalAlignment = HA.Left; b.MinHeight = 40; return b;
    }
    internal static Button Link(string text, Action action) => Click(Row(5, T(text, 12, Green, bold: true), Icon("arrow", 13, Green)), action, text);
    internal static Control Chip(string text, string fill = "#E6EDDF", string ink = Green)
    {
        var b = Box(T(text, 10, ink, bold: true), fill, 0, null, 4); b.Padding = new Thickness(7, 4); b.HorizontalAlignment = HA.Left; return b;
    }
    internal static Control Icon(string name, double size = 20, string color = Ink)
    {
        string data = name switch
        {
            "star" => "M12 1 L13.8 8.2 L19.8 4.2 L15.8 10.2 L23 12 L15.8 13.8 L19.8 19.8 L13.8 15.8 L12 23 L10.2 15.8 L4.2 19.8 L8.2 13.8 L1 12 L8.2 10.2 L4.2 4.2 L10.2 8.2 Z",
            "overview" => "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z",
            "book" => "M12 6 Q7 2 2 4 V18 Q7 16 12 20 Q17 16 22 18 V4 Q17 2 12 6 Z M12 6 V20",
            "words" => "M4 4 V20 M8 4 V20 M12 3 V20 M16 5 L20 19 M3 21 H22",
            "cards" => "M7 5 L17 2 L20 10 M4 8 L15 6 L17 10 M5 11 H20 Q21 11 21 12 V20 H5 Z",
            "tiles" => "M2 5 H12 V11 H2 Z M15 5 H22 V11 H15 Z M5 14 H13 V20 H5 Z M16 14 H21 V20 H16 Z",
            "sound" => "M2 10 V14 M6 6 V18 M10 3 V21 M14 7 V17 M18 5 V19 M22 10 V14",
            "chart" => "M3 4 V20 H22 M6 15 L11 10 L15 12 L21 6",
            "arrow" => "M3 12 H20 M14 6 L20 12 L14 18",
            "upRight" => "M5 19 L19 5 M7 5 H19 V17",
            "chevron" => "M8 5 L15 12 L8 19",
            "speaker" => "M3 9 H7 L12 5 V19 L7 15 H3 Z M16 8 Q20 12 16 16 M19 5 Q26 12 19 19",
            "calendar" => "M3 6 H21 V21 H3 Z M7 3 V8 M17 3 V8 M3 11 H21",
            "clock" => "M12 2 A10 10 0 1 1 11.99 2 M12 6 V12 L16 14",
            "check" => "M4 12 L9 17 L20 6",
            "pin" => "M12 22 Q3 13 4 9 A8 8 0 1 1 20 9 Q21 13 12 22 Z M12 7 A3 3 0 1 1 11.99 7",
            "leaf" => "M4 20 Q7 10 20 4 M5 16 Q1 5 21 3 Q21 20 7 18",
            "grammar" => "M3 19 L9 4 L15 19 M5.5 13 H12.5 M17 11 H22 M17 15 H21 M17 19 H22",
            "target" => "M12 2 A10 10 0 1 1 11.99 2 M12 6 A6 6 0 1 1 11.99 6 M12 10 A2 2 0 1 1 11.99 10",
            "play" => "M7 4 L20 12 L7 20 Z",
            "more" => "M4 11 A1 1 0 1 1 3.99 11 M12 11 A1 1 0 1 1 11.99 11 M20 11 A1 1 0 1 1 19.99 11",
            "settings" => "M4 6 H20 M4 12 H20 M4 18 H20 M8 3 V9 M16 9 V15 M10 15 V21",
            "sun" => "M2 18 H22 M5 21 H19 M6 15 A6 6 0 0 1 18 15 M12 2 V5 M3 7 L6 9 M21 7 L18 9",
            _ => "M5 12 H19 M12 5 V19"
        };
        var path = new ShapePath
        {
            Data = Geometry.Parse(data),
            Stroke = Brush(color),
            StrokeThickness = name == "star" ? 0 : 1.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Fill = name == "star" ? Brush(color) : null
        };
        var canvas = new Canvas { Width = 24, Height = 24 }; canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VA.Center };
    }
}
