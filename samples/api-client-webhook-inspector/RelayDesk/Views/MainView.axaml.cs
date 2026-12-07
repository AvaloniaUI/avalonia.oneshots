using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RelayDesk.Models;
using static RelayDesk.Views.UI;

namespace RelayDesk.Views;

public partial class MainView : UserControl
{
    private readonly ViewModels.MainViewModel model = new();
    private Workspace workspace => model.Workspace;
    private readonly List<Request> tabs = [];
    private readonly HashSet<string> expanded =
    [
        "Payments",
        "Authentication",
        "Weather",
        "Commerce",
    ];
    private readonly HashSet<Request> sending = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(7) };
    private Request active;
    private ApiEnvironment environment;
    private Hook? selectedHook;
    private bool hooksPage,
        paused,
        hideTiming,
        stacked,
        sidebarHidden;
    private string requestTab = "Body",
        responseTab = "Body",
        collectionQuery = "",
        hookQuery = "",
        hookFilter = "All events",
        headerQuery = "";
    private TextBox? searchBox;
    private StackPanel? collectionRows,
        liveRows,
        eventRows;
    private TextBlock? liveCount;
    private int sizeTier = -1,
        heightTier = -1;
    private double editorFraction = .5,
        activityFraction = .5;
    private bool Mobile => Bounds.Width > 0 && Bounds.Width < 820;
    private bool Phone => Bounds.Width > 0 && Bounds.Width < 560;
    private bool Single => Bounds.Width > 0 && Bounds.Width < 1060 || stacked;
    private const string Rail = "#171A20";

    private TopLevel? host;

    public MainView()
    {
        InitializeComponent();
        DataContext = model;
        active = workspace.Requests[0];
        environment = workspace.Environments[0];
        tabs.Add(active);
        tabs.Add(workspace.Requests[1]);
        selectedHook = workspace.Hooks[0];
        timer.Tick += (_, _) =>
        {
            if (!paused)
            {
                workspace.Incoming(DateTime.Now);
                UpdateStream();
            }
        };
        Focusable = true;
        AttachedToVisualTree += (_, _) =>
        {
            host = TopLevel.GetTopLevel(this);
            host?.AddHandler(
                KeyDownEvent,
                Shortcuts,
                Avalonia.Interactivity.RoutingStrategies.Tunnel
            );
            timer.Start();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            timer.Stop();
            host?.RemoveHandler(KeyDownEvent, Shortcuts);
            host = null;
        };
        SizeChanged += (_, e) =>
        {
            if (Overlay.IsVisible && Overlay.Children.FirstOrDefault() is Border dialog)
            {
                dialog.MaxWidth = Math.Max(1, e.NewSize.Width - 24);
                dialog.MaxHeight = Math.Max(1, e.NewSize.Height - 40);
            }
            int w = e.NewSize.Width switch
            {
                < 560 => 0,
                < 820 => 1,
                < 1060 => 2,
                _ => 3,
            };
            int h = e.NewSize.Height < 740 ? 0 : 1;
            if (w != sizeTier || h != heightTier)
            {
                sizeTier = w;
                heightTier = h;
                CloseOverlay();
                Draw();
            }
        };
        Draw();
    }

    private void Shortcuts(object? sender, KeyEventArgs e)
    {
        bool cmd =
            e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.Escape && Overlay.IsVisible)
        {
            CloseOverlay();
            Draw();
            e.Handled = true;
        }
        else if (cmd && e.Key == Key.Enter && !hooksPage && !Overlay.IsVisible)
        {
            _ = Send();
            e.Handled = true;
        }
        else if (cmd && e.Key == Key.K)
        {
            if (Overlay.IsVisible)
            {
                CloseOverlay();
                Draw();
            }
            if (Mobile || sidebarHidden)
                OpenCollections();
            searchBox?.Focus();
            e.Handled = true;
        }
        else if (cmd && e.Key == Key.B)
        {
            if (Mobile)
                OpenCollections();
            else
            {
                sidebarHidden = !sidebarHidden;
                Draw();
            }
            e.Handled = true;
        }
    }

    private void Draw()
    {
        TopBar.Child = Header();
        Side.Width = sidebarHidden ? 0 : 234;
        Side.Child = Sidebar();
        Center.Children.Clear();
        liveRows = null;
        eventRows = null;
        liveCount = null;
        Center.Children.Add(hooksPage ? WebhookWorkspace() : ClientWorkspace());
        if (!Overlay.IsVisible && host?.FocusManager?.GetFocusedElement() is null)
            Focus();
    }

    private Control Header()
    {
        var g = Grid("Auto,Auto,*,Auto");
        g.Margin = new(Phone ? 9 : 18, 0);
        var logo = Box(Icon("logo", 27, "#F5F8FF"), "#476FE7", new(2), corners: 7);
        var brand = H(9, logo, Label("RelayDesk", 19, Text, true));
        brand.VerticalAlignment = VerticalAlignment.Center;
        if (Phone)
            brand.Children.RemoveAt(1);
        g.Put(brand);
        var nav = H(5);
        nav.Margin = new(Phone ? 9 : 34, 0, 0, 0);
        nav.VerticalAlignment = VerticalAlignment.Center;
        nav.Children.Add(Nav("client", Phone ? "Client" : "API Client", !hooksPage, () =>
            {
                hooksPage = false;
                Draw();
            }));
        nav.Children.Add(Nav("hook", "Webhooks", hooksPage, () =>
            {
                hooksPage = true;
                Draw();
            }));
        g.Put(nav, 1);
        var right = H(9);
        right.VerticalAlignment = VerticalAlignment.Center;
        if (!Mobile)
            right.Children.Add(H(7, Dot(Mint), Label("Engine online", 12, Muted)));
        var envButton = Btn(
            H(
                7,
                Icon("layers", 15, Mint),
                Label(Phone ? "Env" : environment.Name, 12),
                Icon("chevron", 12)
            ),
            OpenEnvironments,
            "Manage environments",
            "#20252E",
            new(10, 6)
        );
        envButton.BorderBrush = Ink(Line);
        envButton.BorderThickness = new(1);
        right.Children.Add(envButton);
        right.Children.Add(Tool("layout", "Workspace layout", OpenLayout));
        g.Put(right, 3);
        return g;
    }

    private Button Nav(string icon, string text, bool selected, Action click) =>
        Btn(
            H(
                7,
                Icon(icon, 15, selected ? Blue : Muted),
                Label(text, 12, selected ? Text : Muted, true)
            ),
            click,
            text,
            selected ? "#293244" : null,
            new(10, 7)
        );

    private Control Sidebar()
    {
        var g = Grid("*", "Auto,Auto,Auto,*,Auto");
        var title = H(
            9,
            Box(Icon("layers", 18, Blue), "#222B40", new(6), corners: 5),
            V(2, Label("WORKSPACE", 9, Dim, true, true), Label("Platform sandbox", 14, Text, true))
        );
        g.Put(Box(title, Rail, new(16, 18), new(0, 0, 0, 1)));
        var collectionHeading = Grid("*,Auto");
        collectionHeading.Put(H(8, Icon("folders", 16), Label("Collections", 13, Text, true)));
        collectionHeading.Put(Tool("plus", "New request", NewRequest), 1);
        g.Put(Box(collectionHeading, pad: new(16, 10, 8, 2)), 0, 1);
        var input = Field(
            collectionQuery,
            "Filter collections…",
            s =>
            {
                collectionQuery = s;
                FillCollections();
            },
            false
        );
        searchBox = input;
        input.BorderThickness = new(0);
        input.Background = Ink("Transparent");
        input.MinHeight = 26;
        input.Padding = new(0, 3);
        var search = Grid("Auto,*,Auto");
        search.Put(Icon("search", 14));
        search.Put(input, 1);
        search.Put(Label("⌘ K", 10, Dim, false, true), 2);
        var sb = Box(search, Inset, new(8, 1), new(1), corners: 4);
        sb.Margin = new(14, 0, 14, 10);
        g.Put(sb, 0, 2);
        collectionRows = V(1);
        FillCollections();
        g.Put(Scroll(collectionRows), 0, 3);
        var foot = V(
            2,
            Btn(
                H(9, Icon("history"), Label("Request history", 12, Muted)),
                OpenHistory,
                "Request history"
            ),
            Btn(
                H(9, Icon("layers"), Label("Environments", 12, Muted)),
                OpenEnvironments,
                "Environments"
            ),
            Btn(
                H(9, Icon("sliders"), Label("Workspace layout", 12, Muted)),
                OpenLayout,
                "Workspace layout"
            )
        );
        g.Put(Box(foot, Rail, new(10, 9), new(0, 1, 0, 0)), 0, 4);
        return g;
    }

    private void FillCollections()
    {
        if (collectionRows == null)
            return;
        collectionRows.Children.Clear();
        foreach (var group in workspace.Requests.GroupBy(r => r.Collection))
        {
            bool matches(string text) =>
                text.Contains(collectionQuery, StringComparison.OrdinalIgnoreCase);
            var rows = group
                .Where(r =>
                    matches(r.Name) || matches(r.Collection) || matches(r.Method) || matches(r.Url)
                )
                .ToList();
            if (rows.Count == 0)
                continue;
            bool open = expanded.Contains(group.Key) || collectionQuery.Length > 0;
            var heading = Grid("*,Auto");
            heading.Put(
                H(
                    7,
                    Icon(open ? "chevron" : "right", 11),
                    Icon("folder", 15, "#8F9AB0"),
                    Label(group.Key, 12.5, Text, true)
                )
            );
            heading.Put(Label(rows.Count.ToString("00"), 10, Dim, false, true), 1);
            heading.ColumnSpacing = 8;
            var b = Btn(
                heading,
                () =>
                {
                    if (!expanded.Remove(group.Key))
                        expanded.Add(group.Key);
                    FillCollections();
                },
                group.Key,
                pad: new(12, 6)
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            collectionRows.Children.Add(b);
            if (open)
                foreach (var r in rows)
                {
                    bool current = r == active && !hooksPage;
                    var method = Label(r.Method, 9.5, MethodColor(r.Method), true, true);
                    method.Width = 38;
                    var row = H(
                        6,
                        method,
                        Label(r.Name, 12, current ? "#E1E9FF" : "#B5BDCA", current)
                    );
                    var btn = Btn(
                        row,
                        () => OpenRequest(r),
                        r.Method + " " + r.Name,
                        current ? "#243149" : null,
                        new(12, 5)
                    );
                    btn.HorizontalAlignment = HorizontalAlignment.Stretch;
                    btn.CornerRadius = new(3);
                    var area = Box(
                        btn,
                        current ? "#243149" : "Transparent",
                        edge: new(2, 0, 0, 0),
                        stroke: current ? Blue : "#30353F",
                        corners: 2
                    );
                    area.Margin = new(23, 0, 9, 0);
                    collectionRows.Children.Add(area);
                }
        }
        if (collectionRows.Children.Count == 0)
            collectionRows.Children.Add(Box(Label("No matching requests", 12, Dim), pad: new(16)));
    }

    private void OpenRequest(Request r)
    {
        active = r;
        if (!tabs.Contains(r))
            tabs.Add(r);
        hooksPage = false;
        requestTab = r.Body.Length == 0 ? "Params" : "Body";
        responseTab = "Body";
        headerQuery = "";
        CloseOverlay();
        Draw();
    }

    private void CloseTab(Request r)
    {
        if (tabs.Count == 1)
        {
            model.StatusMessage = "Keep one request open";
            return;
        }
        int i = tabs.IndexOf(r);
        tabs.Remove(r);
        if (active == r)
            active = tabs[Math.Max(0, i - 1)];
        Draw();
    }

    private Control TabStrip()
    {
        var tabRow = H(0);
        var browse = Tool("menu", "Browse collections", OpenCollections);
        browse.Classes.Add("mobileNav");
        tabRow.Children.Add(browse);
        foreach (var r in tabs)
        {
            bool current = active == r;
            var t = H(
                3,
                Btn(
                    H(
                        7,
                        Label(r.Method, 10, MethodColor(r.Method), true, true),
                        Label(r.Name, 12, current ? Text : Dim)
                    ),
                    () => OpenRequest(r),
                    "Open " + r.Name,
                    pad: new(9, 3)
                )
            );
            if (current)
                t.Children.Add(
                    Btn(Icon("close", 11), () => CloseTab(r), "Close " + r.Name, pad: new(3))
                );
            var tab = Box(
                t,
                current ? Bg : "#191C22",
                new(4, 0),
                new(0, current ? 2 : 0, 1, 0),
                current ? "#739AFF" : Line
            );
            if (current)
                tab.Loaded += (_, _) => tab.BringIntoView();
            tabRow.Children.Add(tab);
        }
        tabRow.Children.Add(Tool("plus", "New request", NewRequest));
        return Box(
            new ScrollViewer
            {
                Content = tabRow,
                HorizontalScrollBarVisibility = Avalonia
                    .Controls
                    .Primitives
                    .ScrollBarVisibility
                    .Hidden,
                VerticalScrollBarVisibility = Avalonia
                    .Controls
                    .Primitives
                    .ScrollBarVisibility
                    .Disabled,
            },
            Rail,
            edge: new(0, 0, 0, 1)
        );
    }

    private Control ClientWorkspace()
    {
        var shell = Grid("*", "38,Auto,*");
        shell.Put(TabStrip());
        var titleRow = Grid("*,Auto");
        titleRow.Put(
            V(
                5,
                H(
                    6,
                    Icon("folder", 12, Dim),
                    Label("Collections", 11, Dim),
                    Icon("right", 10, Dim),
                    Label(active.Collection, 11, Muted)
                ),
                Label(active.Name, Phone ? 20 : 23, Text, true)
            )
        );
        if (!Phone)
            titleRow.Put(
                Btn(
                    H(6, Icon("compare", 14), Label("Compare", 12, Muted)),
                    OpenCompare,
                    "Compare responses"
                ),
                1
            );
        var method = Choose(
            ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"],
            active.Method,
            s =>
            {
                active.Method = s;
                Draw();
            },
            "HTTP method"
        );
        method.FontFamily = Mono;
        method.Foreground = Ink(MethodColor(active.Method));
        method.FontWeight = FontWeight.Bold;
        method.MinWidth = Phone ? 72 : 84;
        method.Height = 34;
        var address = Field(active.Url, "Request URL", s => active.Url = s);
        address.Height = 34;
        var send = Btn(
            H(
                7,
                Icon("send", 15, "#FFFFFF"),
                Label(sending.Contains(active) ? "Sending…" : "Send", 13, "#FFFFFF", true)
            ),
            () => _ = Send(),
            "Send request",
            "#406FE7",
            new(Phone ? 10 : 16, 5)
        );
        send.IsEnabled = !sending.Contains(active);
        send.Height = 34;
        var addressRow = Grid("Auto,*,Auto");
        addressRow.ColumnSpacing = 6;
        addressRow.Put(method);
        addressRow.Put(address, 1);
        addressRow.Put(send, 2);
        shell.Put(
            Box(
                V(13, titleRow, addressRow),
                Bg,
                new(Phone ? 12 : 20, 15, Phone ? 12 : 20, 16),
                new(0, 0, 0, 1)
            ),
            0,
            1
        );
        var editor = PanePair(RequestPanel(), ResponsePanel());
        var bottom = PanePair(TimingPanel(), LivePanel(), true);
        if (Single || heightTier == 0)
        {
            var content = V(0);
            editor.MinHeight = Single ? 600 : 315;
            content.Children.Add(editor);
            if (!hideTiming)
                content.Children.Add(bottom);
            shell.Put(Scroll(content), 0, 2);
        }
        else
        {
            var area = Grid("*", hideTiming ? "*" : "*,238");
            area.Put(editor);
            if (!hideTiming)
                area.Put(bottom, 0, 1);
            shell.Put(area, 0, 2);
        }
        return shell;
    }

    private Control PanePair(Control a, Control b, bool lower = false)
    {
        if (Single)
        {
            var g = Grid("*", lower ? "215,220" : "325,365");
            g.Put(a);
            g.Put(b, 0, 1);
            return g;
        }
        double fraction = lower ? activityFraction : editorFraction;
        var split = Grid("*,4,*");
        split.ColumnDefinitions[0].Width = new GridLength(fraction, GridUnitType.Star);
        split.ColumnDefinitions[2].Width = new GridLength(1 - fraction, GridUnitType.Star);
        split.ColumnDefinitions[0].MinWidth = 250;
        split.ColumnDefinitions[2].MinWidth = 250;
        split.Put(a);
        split.Put(b, 2);
        var handle = split.Put(
            new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Columns,
                Background = Ink("#282D36"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            },
            1
        );
        handle.DragCompleted += (_, _) =>
        {
            double left = split.ColumnDefinitions[0].ActualWidth,
                right = split.ColumnDefinitions[2].ActualWidth;
            if (left + right <= 0)
                return;
            if (lower)
                activityFraction = left / (left + right);
            else
                editorFraction = left / (left + right);
        };
        return split;
    }

    private async Task Send()
    {
        var target = active;
        if (!sending.Add(target))
            return;
        var snapshot = target.Snapshot();
        var env = environment;
        Draw();
        try
        {
            var reply = workspace.Run(snapshot, env, DateTime.Now);
            await Task.Delay(reply.Duration);
            workspace.Remember(snapshot, reply);
            target.Response = reply;
            if (reply.Code < 300 && snapshot.Method == "POST")
            {
                string eventName = new Uri(reply.Address).AbsolutePath.TrimEnd('/') switch
                {
                    "/v1/payments" => "payment.succeeded",
                    "/v1/orders" => "order.created",
                    "/auth/token" => "session.created",
                    var path when path.EndsWith("/refunds") => "payment.refunded",
                    _ => "request.completed",
                };
                workspace.Incoming(
                    DateTime.Now,
                    eventName,
                    System.Text.Json.Nodes.JsonNode.Parse(reply.Json)
                );
            }
            model.StatusMessage = $"{snapshot.Method} completed · {reply.Code} {reply.Status}";
        }
        finally
        {
            sending.Remove(target);
            Draw();
        }
    }

    private void OpenCollections()
    {
        ShowDialog("Collections", Sidebar(), 310);
        searchBox?.Focus();
    }
}
