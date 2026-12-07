using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using RelayDesk.Models;
using static RelayDesk.Views.UI;

namespace RelayDesk.Views;

public partial class MainView
{
    private static readonly string[] PhaseNames =
    [
        "DNS resolution",
        "TCP connection",
        "TLS negotiation",
        "Server processing",
        "Content transfer",
    ];
    private static readonly string[] PhaseColors = [Purple, Blue, "#63BFD4", Amber, Mint];
    private static readonly Regex tokens = new(
        "(\"(?:\\\\.|[^\"\\\\])*\"\\s*(?=:))|(\"(?:\\\\.|[^\"\\\\])*\")|(-?\\b\\d+(?:\\.\\d+)?\\b)|(\\b(?:true|false|null)\\b)",
        RegexOptions.CultureInvariant
    );

    private static Control Heading(string icon, string title, Control? accessory = null)
    {
        var g = Grid("*,Auto");
        g.Put(H(8, Icon(icon, 15, "#9CAABD"), Label(title, 13, Text, true)));
        if (accessory != null)
            g.Put(accessory, 1);
        return Box(g, PanelBg, new(15, 0), new(0, 0, 0, 1));
    }

    private Control Tabbar(
        IEnumerable<(string Name, string Label)> items,
        string selected,
        Action<string> change
    )
    {
        var row = H(4);
        foreach (var item in items)
        {
            bool on = selected == item.Name;
            var btn = Btn(
                Label(item.Label, 11.5, on ? Text : Muted, on),
                () => change(item.Name),
                item.Name,
                pad: new(7, 5)
            );
            row.Children.Add(Box(btn, edge: new(0, 0, 0, 2), stroke: on ? Blue : "Transparent"));
        }
        var sc = new ScrollViewer
        {
            Content = row,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };
        return Box(sc, PanelBg, new(8, 0), new(0, 0, 0, 1));
    }

    private Control RequestPanel()
    {
        var g = Grid("*", "42,35,34,*,27");
        g.Put(
            Heading(
                "client",
                "Request",
                H(5, Icon("layers", 12, Dim), Label(environment.Name, 10, Dim, false, true))
            )
        );
        g.Put(
            Tabbar(
                [
                    ("Body", "Body"),
                    (
                        "Params",
                        "Params" + (active.Params.Count > 0 ? $"  {active.Params.Count}" : "")
                    ),
                    ("Headers", $"Headers  {active.Headers.Count}"),
                    ("Auth", "Auth"),
                    ("Options", "Options"),
                ],
                requestTab,
                s =>
                {
                    requestTab = s;
                    Draw();
                }
            ),
            0,
            1
        );
        var tools = Grid("*,Auto");
        if (requestTab == "Body")
        {
            var format = Choose(
                ["JSON", "Form", "Text", "None"],
                active.Format,
                s =>
                {
                    active.Format = s;
                    Draw();
                },
                "Body format"
            );
            format.MinHeight = 23;
            format.Height = 25;
            format.FontSize = 10.5;
            format.BorderThickness = new(0);
            format.Background = Ink("Transparent");
            format.Foreground = Ink(Blue);
            tools.Put(H(5, Icon("json", 13, Blue), format));
            tools.Put(
                Btn(
                    H(4, Icon("sliders", 12), Label("Format", 11, Muted)),
                    FormatBody,
                    "Format JSON"
                ),
                1
            );
            g.Put(
                active.Format == "None"
                    ? Empty("This request has no body.")
                    : CodeEditor(active.Body, s => active.Body = s, active.Format == "JSON"),
                0,
                3
            );
        }
        else
        {
            string title = requestTab switch
            {
                "Params" => "Query parameters",
                "Headers" => "Request headers",
                "Auth" => "Authentication",
                _ => "Simulation options",
            };
            tools.Put(Label(title, 11, Muted, true));
            if (requestTab is "Headers" or "Params")
            {
                var entries = requestTab == "Headers" ? active.Headers : active.Params;
                tools.Put(
                    Btn(
                        Label("+ Add", 11, Blue),
                        () =>
                        {
                            entries.Add(new("", ""));
                            Draw();
                        },
                        "Add " + title
                    ),
                    1
                );
                g.Put(Scroll(PairEditor(entries, Draw)), 0, 3);
            }
            else if (requestTab == "Auth")
            {
                var auth = V(
                    10,
                    Label("Type", 12, Muted),
                    Choose(
                        ["Bearer token", "API key", "No auth"],
                        active.Auth,
                        s =>
                        {
                            active.Auth = s;
                            Draw();
                        },
                        "Authentication type"
                    )
                );
                if (active.Auth != "No auth")
                {
                    auth.Children.Add(
                        Label(active.Auth == "API key" ? "API key" : "Token", 12, Muted)
                    );
                    auth.Children.Add(
                        Field(active.Credential, "Credential or {{variable}}", s =>
                            active.Credential = s
                        )
                    );
                }
                g.Put(Scroll(Box(auth, pad: new(16))), 0, 3);
            }
            else
                g.Put(
                    Box(
                        V(
                            9,
                            Label("Response scenario", 12, Muted),
                            Choose(
                                ["Automatic", "Validation error", "Server failure"],
                                active.Scenario,
                                s => active.Scenario = s,
                                "Response scenario"
                            )
                        ),
                        pad: new(16)
                    ),
                    0,
                    3
                );
        }
        g.Put(Box(tools, "#15191F", new(12, 0), new(0, 0, 0, 1)), 0, 2);
        g.Put(
            Footer(
                requestTab == "Body" ? MediaType(active.Format) : requestTab.ToLowerInvariant(),
                "UTF-8"
            ),
            0,
            4
        );
        return Box(g, Inset);
    }

    private static string MediaType(string format) =>
        format switch
        {
            "Form" => "application/x-www-form-urlencoded",
            "Text" => "text/plain",
            "None" => "empty body",
            _ => "application/json",
        };

    private async Task Copy(string text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard == null)
            return;
        try
        {
            await clipboard.SetTextAsync(text);
            model.StatusMessage = "Copied to clipboard";
        }
        catch (Exception)
        {
            model.StatusMessage = "Clipboard unavailable in this browser";
        }
    }

    private void FormatBody()
    {
        try
        {
            var json = JsonNode.Parse(active.Body);
            if (json != null)
            {
                active.Body = Workspace.Pretty(json);
                model.StatusMessage = "JSON formatted";
            }
        }
        catch (JsonException)
        {
            model.StatusMessage = "Invalid JSON · check brackets, commas and quotes";
        }
        Draw();
    }

    private Control PairEditor(List<Entry> items, Action refresh)
    {
        var pane = V(7);
        pane.Margin = new(12, 10);
        if (items.Count == 0)
            pane.Children.Add(Label("No entries. Use + Add to create one.", 12, Dim));
        foreach (var entry in items)
        {
            var row = Grid("Auto,*,*,Auto");
            row.ColumnSpacing = 5;
            var check = new CheckBox
            {
                IsChecked = entry.Enabled,
                MinWidth = 20,
                MinHeight = 24,
            };
            AutomationProperties.SetName(check, "Enable " + entry.Key);
            check.IsCheckedChanged += (_, _) => entry.Enabled = check.IsChecked == true;
            row.Put(check);
            row.Put(Field(entry.Key, "Key", s => entry.Key = s), 1);
            row.Put(Field(entry.Value, "Value", s => entry.Value = s), 2);
            row.Put(Tool("close", "Remove " + entry.Key, () =>
                {
                    items.Remove(entry);
                    refresh();
                }), 3);
            pane.Children.Add(row);
        }
        return pane;
    }

    private Control ResponsePanel()
    {
        var reply = active.Response;
        var g = Grid("*", "42,35,34,*,27");
        g.Put(
            Heading(
                "down",
                "Response",
                reply == null
                    ? null
                    : H(
                        10,
                        Label(reply.Duration + " ms", 10, Dim, false, true),
                        Tag(
                            $"{reply.Code} {reply.Status}",
                            CodeColor(reply.Code),
                            reply.Code < 300 ? "#1D342D" : "#3B2D29"
                        )
                    )
            )
        );
        g.Put(
            Tabbar(
                [
                    ("Body", "Body"),
                    ("Tree", "Tree"),
                    ("Headers", "Headers" + (reply != null ? $"  {reply.Headers.Count}" : "")),
                    ("Compare", "Compare"),
                ],
                responseTab,
                s =>
                {
                    if (s == "Compare")
                    {
                        OpenCompare();
                        return;
                    }
                    responseTab = s;
                    Draw();
                }
            ),
            0,
            1
        );
        var bar = Grid("*,Auto");
        bar.Put(
            H(
                6,
                Dot(reply == null ? Dim : Mint, 5),
                Label(
                    reply == null
                        ? "Awaiting request"
                        : reply.Env + "  /  " + (responseTab == "Headers" ? "Headers" : "JSON"),
                    10.5,
                    Muted,
                    false,
                    true
                )
            )
        );
        if (reply != null)
            bar.Put(Btn(Icon("copy", 13), () => _ = Copy(reply.Json), "Copy response body"), 1);
        g.Put(Box(bar, "#15191F", new(13, 0), new(0, 0, 0, 1)), 0, 2);
        if (reply == null)
            g.Put(Empty("Send the request to inspect its response."), 0, 3);
        else if (responseTab == "Headers")
            g.Put(HeadersGrid(reply), 0, 3);
        else if (responseTab == "Tree")
            g.Put(JsonTree(reply.Json), 0, 3);
        else
            g.Put(CodeEditor(reply.Json, null, true), 0, 3);
        g.Put(
            Footer(
                reply == null ? "—" : $"{reply.Duration} ms    ·    {reply.Bytes} B",
                reply == null ? "" : "application/json"
            ),
            0,
            4
        );
        return Box(g, Inset);
    }

    private Control HeadersGrid(Reply reply)
    {
        var area = Grid("*", "Auto,*");
        var table = new TreeDataGrid { FontSize = 11, FontFamily = Mono };
        void Filter(string query)
        {
            headerQuery = query;
            table.Source = new FlatTreeDataGridSource<Entry>(
                reply
                    .Headers.Where(e =>
                        (e.Key + " " + e.Value).Contains(query, StringComparison.OrdinalIgnoreCase)
                    )
                    .ToList()
            )
                .WithTextColumn("Header", e => e.Key)
                .WithTextColumn("Value", e => e.Value);
        }
        var field = Field(headerQuery, "Search response headers…", Filter);
        Filter(headerQuery);
        area.Put(Box(field, pad: new(10, 6)));
        area.Put(table, 0, 1);
        return area;
    }

    private static Control Footer(string left, string right)
    {
        var g = Grid("*,Auto");
        g.Put(Label(left, 9.5, Dim, false, true));
        g.Put(Label(right, 9.5, Dim, false, true), 1);
        return Box(g, "#15191F", new(13, 0), new(0, 1, 0, 0));
    }

    private static Control Empty(string text) => Box(Label(text, 12, Dim), pad: new(16));

    private static void Colorize(TextBlock text, string code, bool json)
    {
        var runs = text.Inlines!;
        runs.Clear();
        if (!json)
        {
            runs.Add(new Run(code));
            return;
        }
        int at = 0;
        foreach (Match m in tokens.Matches(code))
        {
            if (m.Index > at)
                runs.Add(new Run(code[at..m.Index]));
            string color =
                m.Groups[1].Success ? "#9BB7F5"
                : m.Groups[2].Success ? "#94C9A4"
                : m.Groups[3].Success ? "#E7B77F"
                : "#BCA4EC";
            runs.Add(new Run(m.Value) { Foreground = Ink(color) });
            at = m.Index + m.Length;
        }
        if (at < code.Length)
            runs.Add(new Run(code[at..]));
    }

    private Control CodeEditor(string source, Action<string>? edit, bool json)
    {
        const double lineHeight = 21;
        var lines = Label("", 11, "#667180", false, true);
        lines.TextAlignment = TextAlignment.Right;
        lines.LineHeight = lineHeight;
        lines.VerticalAlignment = VerticalAlignment.Top;
        var code = new SelectableTextBlock
        {
            FontFamily = Mono,
            FontSize = 13,
            LineHeight = lineHeight,
            Foreground = Ink("#ADB5C3"),
            VerticalAlignment = VerticalAlignment.Top,
        };
        var column = new Panel();
        var grid = Grid("43,*");
        var outer = Box(grid, Inset, new(0, 13, 12, 10));
        grid.Put(Box(lines, pad: new(0, 0, 9, 0)));
        grid.Put(column, 1);
        void Update(string s)
        {
            lines.Text = string.Join("\n", Enumerable.Range(1, 1 + s.Count(c => c == '\n')));
            Colorize(code, s, json);
        }
        Update(source);
        column.Children.Add(code);
        var viewport = Scroll(outer, true);
        if (edit != null)
        {
            viewport.SizeChanged += (_, e) =>
            {
                outer.MinHeight = e.NewSize.Height;
                outer.MinWidth = e.NewSize.Width;
            };
            var input = new TextBox
            {
                Text = source,
                FontFamily = Mono,
                FontSize = 13,
                LineHeight = lineHeight,
                AcceptsReturn = true,
                AcceptsTab = false,
                TextWrapping = TextWrapping.NoWrap,
                Foreground = Brushes.Transparent,
                CaretBrush = Ink(Text),
                SelectionBrush = Ink("#485C7F"),
                Background = Brushes.Transparent,
                BorderThickness = new(0),
                Padding = new(0),
                MinHeight = 40,
                VerticalContentAlignment = VerticalAlignment.Top,
            };
            AutomationProperties.SetName(input, "Request body editor");
            input.TextChanged += (_, _) =>
            {
                string s = input.Text ?? "";
                edit(s);
                Update(s);
            };
            column.Children.Insert(0, input);
            code.IsHitTestVisible = false;
        }
        return viewport;
    }

    private static Control JsonTree(string json)
    {
        var tree = new TreeView { FontFamily = Mono, FontSize = 12 };
        TreeViewItem Node(string key, JsonNode? val, int depth)
        {
            var t = new TreeViewItem { IsExpanded = depth == 0 || depth == 1 };
            if (val is JsonObject obj)
            {
                t.Header = H(
                    8,
                    Label(key, 12, Blue, false, true),
                    Label($"{{ {obj.Count} }}", 11, Dim, false, true)
                );
                foreach (var p in obj)
                    t.Items.Add(Node(p.Key, p.Value, depth + 1));
            }
            else if (val is JsonArray a)
            {
                t.Header = Label($"{key}  [{a.Count}]", 12, Blue, false, true);
                for (int i = 0; i < a.Count; i++)
                    t.Items.Add(Node(i.ToString(), a[i], depth + 1));
            }
            else
                t.Header = H(
                    8,
                    Label(key, 12, Blue, false, true),
                    Label(val?.ToJsonString() ?? "null", 12, Mint, false, true)
                );
            return t;
        }
        tree.Items.Add(Node("response", JsonNode.Parse(json), 0));
        return Scroll(tree, true);
    }

    public sealed class TimingPoint
    {
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TimingPoint))]
        public TimingPoint(int elapsed, int lane)
        {
            Elapsed = elapsed;
            Lane = lane;
        }

        public int Elapsed { get; }
        public int Lane { get; }
    }

    private Control TimingPanel()
    {
        var reply = active.Response;
        var g = Grid("*", "41,*,25");
        g.Put(
            Heading(
                "network",
                "Latency waterfall",
                reply == null ? null : Label($"{reply.Duration} ms", 12, Text, true, true)
            )
        );
        if (reply == null)
        {
            g.Put(Empty("Timing is recorded when you send a request."), 0, 1);
            return g;
        }
        var body = Grid("Auto,*,Auto");
        body.Margin = new(15, 9, 13, 4);
        var names = Grid("*", "*,*,*,*,*");
        var durations = Grid("*", "*,*,*,*,*");
        var chart = new CartesianChart
        {
            IsAnimationEnabled = false,
            ShowLegend = false,
            IsTooltipEnabled = false,
            Padding = new(0),
            Background = Ink(Bg),
            PlotAreaBackground = Ink("#161B22"),
            HorizontalAxis = new NumericalAxis
            {
                Minimum = 0,
                Maximum = reply.Duration,
                MajorStep = reply.Duration / 4d,
                ShowLabels = false,
                ShowGridLines = true,
                GridLineBrush = Ink("#2B323D"),
                ShowTickLines = false,
                ShowAxisLine = false,
            },
            VerticalAxis = new NumericalAxis
            {
                Minimum = 0.5,
                Maximum = 5.5,
                MajorStep = 1,
                ShowLabels = false,
                ShowGridLines = false,
                ShowTickLines = false,
                ShowAxisLine = false,
            },
        };
        int start = 0;
        for (int i = 0; i < 5; i++)
        {
            string color = PhaseColors[i];
            int end = start + reply.Stages[i];
            names.Put(H(7, Dot(color, 6), Label(PhaseNames[i], 10.5, Muted)), 0, i);
            durations.Put(Label(reply.Stages[i] + " ms", 10.5, Muted, false, true), 0, i);
            var series = new LineSeries
            {
                Title = PhaseNames[i],
                ItemsSource = new[] { new TimingPoint(start, 5 - i), new TimingPoint(end, 5 - i) },
                CategoryPath = nameof(TimingPoint.Elapsed),
                ValuePath = nameof(TimingPoint.Lane),
                Stroke = Ink(color),
                StrokeThickness = 8,
                StrokeLineCap = PenLineCap.Flat,
                ShowMarkers = false,
                ShowLabels = false,
            };
            chart.Series.Add(series);
            start = end;
        }
        body.ColumnSpacing = 10;
        body.Put(names);
        body.Put(chart, 1);
        body.Put(durations, 2);
        g.Put(body, 0, 1);
        g.Put(Footer("0 ms", $"{reply.Duration} ms elapsed"), 0, 2);
        return Box(g, Bg, edge: new(0, 1, 0, 0));
    }
}
