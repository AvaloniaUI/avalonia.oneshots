using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RelayDesk.Views;

internal static class UI
{
    public const string Bg = "#12151A",
        PanelBg = "#171B21",
        Inset = "#111419",
        Line = "#30353F",
        Text = "#E5E8EE",
        Muted = "#A2AAB7",
        Dim = "#7F8998",
        Blue = "#729AFF",
        Mint = "#6ED8B0",
        Amber = "#EAB775",
        Purple = "#B69BEF",
        Red = "#F38F90";
    public static readonly FontFamily Mono = new("avares://RelayDesk/Assets/Fonts#IBM Plex Mono");

    public static IBrush Ink(string color) => Brush.Parse(color);

    public static TextBlock Label(
        string text,
        double size = 13,
        string color = Text,
        bool bold = false,
        bool mono = false
    ) =>
        new()
        {
            Text = text,
            FontSize = size,
            Foreground = Ink(color),
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            FontFamily = mono ? Mono : new FontFamily("fonts:Inter#Inter"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

    public static StackPanel H(double gap, params Control[] children) =>
        Stack(Orientation.Horizontal, gap, children);

    public static StackPanel V(double gap, params Control[] children) =>
        Stack(Orientation.Vertical, gap, children);

    private static StackPanel Stack(Orientation o, double gap, Control[] children)
    {
        var p = new StackPanel { Orientation = o, Spacing = gap };
        foreach (var c in children)
            p.Children.Add(c);
        return p;
    }

    public static Grid Grid(string cols = "*", string rows = "*") =>
        new()
        {
            ColumnDefinitions = new ColumnDefinitions(cols),
            RowDefinitions = new RowDefinitions(rows),
        };

    public static T Put<T>(this Grid grid, T c, int col = 0, int row = 0)
        where T : Control
    {
        Avalonia.Controls.Grid.SetColumn(c, col);
        Avalonia.Controls.Grid.SetRow(c, row);
        grid.Children.Add(c);
        return c;
    }

    public static Border Box(
        Control? c,
        string bg = "Transparent",
        Thickness pad = default,
        Thickness edge = default,
        string stroke = Line,
        double corners = 0
    ) =>
        new()
        {
            Child = c,
            Background = Ink(bg),
            Padding = pad,
            BorderThickness = edge,
            BorderBrush = Ink(stroke),
            CornerRadius = new(corners),
        };

    public static Border Dot(string color, double size = 6) =>
        new()
        {
            Width = size,
            Height = size,
            CornerRadius = new(10),
            Background = Ink(color),
            VerticalAlignment = VerticalAlignment.Center,
        };

    public static Border Tag(string text, string color, string bg)
    {
        var badge = Box(Label(text, 11, color, true, true), bg, new(7, 3), corners: 3);
        badge.VerticalAlignment = VerticalAlignment.Center;
        return badge;
    }

    public static Button Btn(
        Control c,
        Action action,
        string name,
        string? background = null,
        Thickness? pad = null
    )
    {
        var b = new Button
        {
            Content = c,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        b.Classes.Add("flat");
        if (c is Grid)
        {
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }
        if (background != null)
            b.Background = Ink(background);
        if (pad != null)
            b.Padding = pad.Value;
        AutomationProperties.SetName(b, name);
        ToolTip.SetTip(b, name);
        b.Click += (_, _) => action();
        return b;
    }

    public static Button Tool(string icon, string name, Action action) =>
        Btn(Icon(icon, 15, Muted), action, name);

    public static ScrollViewer Scroll(Control c, bool both = false) =>
        new()
        {
            Content = c,
            HorizontalScrollBarVisibility = both
                ? ScrollBarVisibility.Auto
                : ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

    public static TextBox Field(string value, string hint, Action<string> change, bool mono = true)
    {
        var t = new TextBox
        {
            Text = value,
            PlaceholderText = hint,
            FontFamily = mono ? Mono : new FontFamily("fonts:Inter#Inter"),
        };
        AutomationProperties.SetName(t, hint);
        t.TextChanged += (_, _) => change(t.Text ?? "");
        return t;
    }

    public static ComboBox Choose(
        IEnumerable<string> options,
        string value,
        Action<string> action,
        string name
    )
    {
        var cb = new ComboBox
        {
            ItemsSource = options.ToArray(),
            SelectedItem = value,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(cb, name);
        cb.SelectionChanged += (_, _) =>
        {
            if (cb.SelectedItem is string s)
                action(s);
        };
        return cb;
    }

    public static string MethodColor(string method) =>
        method switch
        {
            "POST" => Amber,
            "GET" => Mint,
            "DELETE" => Red,
            "PATCH" => Purple,
            _ => Blue,
        };

    public static string CodeColor(int code) =>
        code < 300 ? Mint
        : code < 500 ? Amber
        : Red;

    public static Control Icon(string name, double size = 16, string color = Muted)
    {
        string path = name switch
        {
            "logo" => "M2,12 L9,5 L17,5 L10,12 Z M7,19 L14,12 L22,12 L15,19 Z",
            "client" => "M7,6 L2,12 L7,18 M17,6 L22,12 L17,18 M14,4 L10,20",
            "hook" =>
                "M10,11 L14,4 M12,4 C14,0 20,3 19,7 C19,9 17,10 16,10 M8,11 C3,9 1,16 4,19 C7,22 12,19 12,16 M10,17 L17,17 M16,13 C22,11 24,19 19,21 C17,22 15,21 14,20",
            "folder" => "M2,6 L9,6 L11,8 L21,8 L21,19 L2,19 Z",
            "folders" => "M3,6 L9,6 L11,8 L20,8 L20,18 L3,18 Z M6,3 L12,3 L14,5 L22,5",
            "layers" => "M12,3 L22,8 L12,13 L2,8 Z M3,12 L12,17 L21,12 M3,16 L12,21 L21,16",
            "search" => "M17,17 L22,22 M18,10 A8,8 0 1 1 2,10 A8,8 0 1 1 18,10",
            "clock" => "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,6 L12,12 L16,14",
            "history" => "M3,10 A9,9 0 1 1 4,17 M2,5 L2,10 L7,10 M12,7 L12,12 L16,14",
            "chevron" => "M7,9 L12,14 L17,9",
            "right" => "M9,7 L14,12 L9,17",
            "plus" => "M12,4 L12,20 M4,12 L20,12",
            "send" => "M3,4 L22,12 L3,20 L6,12 Z M6,12 L17,12",
            "close" => "M6,6 L18,18 M6,18 L18,6",
            "layout" => "M3,4 L21,4 L21,20 L3,20 Z M9,4 L9,20 M9,13 L21,13",
            "sliders" =>
                "M4,6 L20,6 M4,12 L20,12 M4,18 L20,18 M8,3 L8,9 M16,9 L16,15 M10,15 L10,21",
            "globe" =>
                "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M3,12 L21,12 M12,3 C6,8 6,16 12,21 C18,16 18,8 12,3",
            "branch" =>
                "M6,5 L6,18 M6,15 Q17,15 17,8 M8,4 A2,2 0 1 1 4,4 A2,2 0 1 1 8,4 M19,6 A2,2 0 1 1 15,6 A2,2 0 1 1 19,6",
            "bolt" => "M13,2 L5,14 L11,14 L10,22 L20,9 L13,9 Z",
            "network" => "M2,13 L6,13 L9,5 L13,19 L16,10 L18,13 L22,13",
            "json" =>
                "M8,3 Q5,3 5,6 L5,9 Q5,12 2,12 Q5,12 5,15 L5,18 Q5,21 8,21 M16,3 Q19,3 19,6 L19,9 Q19,12 22,12 Q19,12 19,15 L19,18 Q19,21 16,21",
            "compare" => "M3,4 L10,4 L10,20 L3,20 Z M14,4 L21,4 L21,20 L14,20 Z",
            "arrow" => "M4,12 L20,12 M14,6 L20,12 L14,18",
            "check" => "M4,12 L9,17 L20,6",
            "terminal" => "M4,6 L9,11 L4,16 M12,17 L20,17",
            "copy" => "M7,7 L20,7 L20,21 L7,21 Z M4,17 L3,17 L3,3 L16,3 L16,5",
            "menu" => "M3,6 L21,6 M3,12 L21,12 M3,18 L21,18",
            "down" => "M12,3 L12,20 M5,13 L12,20 L19,13",
            "collection" => "M3,5 L10,5 L12,7 L21,7 L21,20 L3,20 Z M6,10 L16,10",
            _ => "M3,4 L21,4 L21,20 L3,20 Z",
        };
        var shape = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(path),
            Stroke = name == "logo" ? null : Ink(color),
            Fill = name == "logo" ? Ink(color) : null,
            StrokeThickness = 1.65,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(shape);
        return new Viewbox
        {
            Child = canvas,
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
