using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RelayDesk.Models;
using static RelayDesk.Views.UI;

namespace RelayDesk.Views;

public partial class MainView
{
    private void CloseOverlay()
    {
        Overlay.Children.Clear();
        Overlay.IsVisible = false;
        TopBar.IsEnabled = true;
        Side.IsEnabled = true;
        Center.IsEnabled = true;
        BottomBar.IsEnabled = true;
    }

    private void ShowDialog(string title, Control content, double width = 570)
    {
        Overlay.Children.Clear();
        Overlay.IsVisible = true;
        TopBar.IsEnabled = false;
        Side.IsEnabled = false;
        Center.IsEnabled = false;
        BottomBar.IsEnabled = false;
        var close = Tool("close", "Close dialog", () =>
        {
            CloseOverlay();
            Draw();
        });
        var header = Grid("*,Auto");
        header.Put(Label(title, 17, Text, true));
        header.Put(close, 1);
        var g = Grid("*", "Auto,*");
        g.Put(Box(header, PanelBg, new(16, 10), new(0, 0, 0, 1)));
        g.Put(Scroll(content), 0, 1);
        var panel = Box(g, Bg, edge: new(1), stroke: "#424B59", corners: 6);
        panel.Width = width;
        panel.MaxWidth = Math.Max(1, Bounds.Width - 24);
        panel.MaxHeight = Math.Max(1, Bounds.Height - 40);
        panel.VerticalAlignment = VerticalAlignment.Center;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        Overlay.Children.Add(panel);
        close.Focus();
    }

    private void OpenLayout()
    {
        var form = V(14);
        form.Margin = new(18);
        form.Children.Add(Label("Editor arrangement", 12, Muted, true));
        form.Children.Add(
            Choose(
                ["Side by side", "Stacked"],
                stacked ? "Stacked" : "Side by side",
                v =>
                {
                    stacked = v == "Stacked";
                    Draw();
                },
                "Editor arrangement"
            )
        );
        void Toggle(string name, bool value, Action<bool> change)
        {
            var cb = new CheckBox { Content = name, IsChecked = value };
            cb.IsCheckedChanged += (_, _) =>
            {
                change(cb.IsChecked == true);
                Draw();
            };
            form.Children.Add(cb);
        }
        Toggle("Show timing and webhook activity", !hideTiming, v => hideTiming = !v);
        if (!Mobile)
            Toggle("Show collections sidebar", !sidebarHidden, v => sidebarHidden = !v);
        form.Children.Add(
            Label("Ctrl/⌘ Enter  Send     Ctrl/⌘ K  Collections", 10, Dim, false, true)
        );
        ShowDialog("Workspace layout", form, 390);
    }

    private void NewRequest()
    {
        string name = "",
            group = active.Collection;
        var title = Field("", "Request name", s => name = s, false);
        var save = Btn(
            H(5, Icon("plus", 14, Text), Label("Create request", 12, Text, true)),
            () =>
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    title.Focus();
                    return;
                }
                var req = new Request(group, name.Trim(), "GET", "/v1/payments");
                workspace.Requests.Add(req);
                expanded.Add(group);
                OpenRequest(req);
            },
            "Create request",
            "#406FE7"
        );
        var form = V(
            10,
            Label("Name", 12, Muted, true),
            title,
            Label("Collection", 12, Muted, true),
            Choose(
                workspace.Requests.Select(x => x.Collection).Distinct(),
                group,
                s => group = s,
                "Collection"
            ),
            save
        );
        ShowDialog("New request", Box(form, pad: new(18)), 380);
        title.Focus();
    }

    private void OpenEnvironments()
    {
        var form = V(13);
        form.Margin = new(16);
        form.Children.Add(Label("Active environment", 12, Muted, true));
        form.Children.Add(
            Choose(
                workspace.Environments.Select(e => e.Name),
                environment.Name,
                s =>
                {
                    environment = workspace.Environments.First(e => e.Name == s);
                    model.StatusMessage = "Switched to " + s;
                    Draw();
                    OpenEnvironments();
                },
                "Select environment"
            )
        );
        var bar = Grid("*,Auto");
        bar.Put(Label("Variables", 13, Text, true));
        bar.Put(
            Btn(
                Label("+ Add variable", 11, Blue),
                () =>
                {
                    environment.Variables.Add(new("", ""));
                    OpenEnvironments();
                },
                "Add variable"
            ),
            1
        );
        form.Children.Add(bar);
        form.Children.Add(PairEditor(environment.Variables, OpenEnvironments));
        form.Children.Add(
            Label("Use {{variable}} in URLs, headers, credentials and bodies.", 11, Muted)
        );
        form.Children.Add(
            Btn(
                Label("Done", 12, Text, true),
                () =>
                {
                    CloseOverlay();
                    Draw();
                },
                "Done",
                "#355FAF",
                new(14, 6)
            )
        );
        ShowDialog("Environments", form, 550);
    }

    private void OpenHistory()
    {
        var list = V(0);
        foreach (var h in workspace.History)
        {
            var grid = Grid("Auto,*,Auto");
            grid.ColumnSpacing = 10;
            grid.Put(Tag(h.Request.Method, MethodColor(h.Request.Method), "#252B32"));
            grid.Put(
                V(
                    3,
                    Label(h.Request.Name, 13, Text, true),
                    Label(
                        $"{h.Reply.Time:HH:mm:ss}  ·  {h.Reply.Env}  ·  {h.Reply.Duration} ms",
                        10,
                        Dim,
                        false,
                        true
                    )
                ),
                1
            );
            grid.Put(Label(h.Reply.Code.ToString(), 12, CodeColor(h.Reply.Code), true, true), 2);
            var b = Btn(
                grid,
                () => OpenRequest(h.Request.Snapshot()),
                "Restore " + h.Request.Name,
                pad: new(12, 10)
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            list.Children.Add(Box(b, edge: new(0, 0, 0, 1)));
        }
        ShowDialog("Request history", list);
    }

    private void OpenCompare()
    {
        var items = workspace.History.ToList();
        if (items.Count == 0)
        {
            ShowDialog("Compare responses", Empty("Send a request to record a response."));
            return;
        }
        int left = Math.Min(1, items.Count - 1),
            right = 0;
        var matching =
            active.Response == null ? -1 : items.FindIndex(h => h.Reply == active.Response);
        if (matching >= 0)
        {
            right = matching;
            left = matching == 0 ? Math.Min(1, items.Count - 1) : matching - 1;
        }
        var choices = items
            .Select((e, i) => $"{i + 1} · {e.Request.Name} · {e.Reply.Code}")
            .ToArray();
        void Render()
        {
            Control Column(int index, bool first)
            {
                var r = items[index].Reply;
                var g = Grid("*", "Auto,Auto,*,Auto");
                g.Margin = new(5);
                g.Put(
                    Choose(
                        choices,
                        choices[index],
                        s =>
                        {
                            if (first)
                                left = Array.IndexOf(choices, s);
                            else
                                right = Array.IndexOf(choices, s);
                            Render();
                        },
                        first ? "Baseline response" : "Comparison response"
                    )
                );
                g.Put(
                    Box(
                        Label(
                            $"{r.Code} {r.Status}  ·  {r.Duration} ms",
                            11,
                            CodeColor(r.Code),
                            false,
                            true
                        ),
                        pad: new(4, 8)
                    ),
                    0,
                    1
                );
                g.Put(CodeEditor(r.Json, null, true), 0, 2);
                g.Put(Footer(r.Env, $"{r.Bytes} B"), 0, 3);
                return g;
            }
            var cols = Grid("*,*");
            cols.Height = Math.Clamp(Bounds.Height - 230, 210, 490);
            cols.Put(Column(left, true));
            cols.Put(Column(right, false), 1);
            int delta = items[right].Reply.Duration - items[left].Reply.Duration;
            var footer = Label(
                $"Latency Δ {delta:+0;-0;0} ms   ·   Size Δ {items[right].Reply.Bytes - items[left].Reply.Bytes:+0;-0;0} B",
                11,
                Blue,
                false,
                true
            );
            ShowDialog("Compare responses", Box(V(7, cols, footer), pad: new(8)), 980);
        }
        Render();
    }

    private Control LivePanel()
    {
        var g = Grid("*", "41,*,27");
        liveRows = V(0);
        g.Put(
            Heading(
                "hook",
                "Webhook stream",
                H(
                    6,
                    Dot(paused ? Dim : Mint, 5),
                    Label(paused ? "PAUSED" : "LIVE", 9, paused ? Dim : Mint, true, true)
                )
            )
        );
        g.Put(Scroll(liveRows), 0, 1);
        var foot = Grid("*,Auto");
        foot.Put(Label("Inbound events", 10, Dim));
        foot.Put(
            Btn(
                H(5, Label("Open inspector", 10, Blue, true), Icon("arrow", 11, Blue)),
                () =>
                {
                    hooksPage = true;
                    Draw();
                },
                "Open webhook inspector",
                pad: new(3, 0)
            ),
            1
        );
        g.Put(Box(foot, PanelBg, new(12, 0), new(0, 1, 0, 0)), 0, 2);
        FillLive();
        return Box(g, Bg, edge: new(0, 1, 0, 0));
    }

    private void FillLive()
    {
        if (liveRows == null)
            return;
        liveRows.Children.Clear();
        foreach (var ev in workspace.Hooks.Take(5))
        {
            var delivery = ev.Deliveries[^1];
            var g = Grid("Auto,*,Auto");
            g.ColumnSpacing = 12;
            g.Put(Label(ev.Time.ToString("HH:mm:ss"), 10, Dim, false, true));
            g.Put(Label(ev.Event, 11, "#C4CDD9", false, true), 1);
            g.Put(
                H(
                    5,
                    Dot(CodeColor(delivery.Code), 4),
                    Label(delivery.Code.ToString(), 10, CodeColor(delivery.Code), false, true)
                ),
                2
            );
            var b = Btn(
                g,
                () =>
                {
                    selectedHook = ev;
                    hooksPage = true;
                    Draw();
                },
                "Inspect " + ev.Event,
                pad: new(14, 6)
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            liveRows.Children.Add(Box(b, edge: new(0, 0, 0, 1), stroke: "#222831"));
        }
    }

    private void UpdateStream()
    {
        FillLive();
        FillEventRows();
        if (liveCount != null)
            liveCount.Text = workspace.Hooks.Count + " events";
    }

    private Control WebhookWorkspace()
    {
        var g = Grid("*", "Auto,*");
        var title = Grid("*,Auto");
        title.Put(
            V(
                6,
                H(6, Icon("hook", 13, Blue), Label("Event monitor", 11, Muted)),
                Label("Webhook inspector", Phone ? 20 : 23, Text, true)
            )
        );
        title.Put(
            Btn(
                H(
                    6,
                    Dot(paused ? Amber : Mint),
                    Label(paused ? "Resume" : "Pause stream", 11, Text)
                ),
                () =>
                {
                    paused = !paused;
                    Draw();
                },
                paused ? "Resume stream" : "Pause stream",
                "#252B35"
            ),
            1
        );
        g.Put(Box(title, Bg, new(16, 17), new(0, 0, 0, 1)));
        var list = Grid("*", "41,Auto,*");
        liveCount = Label(workspace.Hooks.Count + " events", 10, Dim, false, true);
        list.Put(Heading("hook", "Incoming requests", liveCount));
        var filter = Grid("*,Auto");
        filter.ColumnSpacing = 6;
        filter.Put(
            Field(
                hookQuery,
                "Search events…",
                s =>
                {
                    hookQuery = s;
                    FillEventRows();
                },
                false
            )
        );
        filter.Put(
            Choose(
                ["All events", "Payments", "Orders", "Sessions", "Failed deliveries"],
                hookFilter,
                s =>
                {
                    hookFilter = s;
                    FillEventRows();
                },
                "Event filter"
            ),
            1
        );
        list.Put(Box(filter, pad: new(10, 8), edge: new(0, 0, 0, 1)), 0, 1);
        eventRows = V(0);
        list.Put(Scroll(eventRows), 0, 2);
        FillEventRows();
        var details = HookDetail();
        if (Single)
        {
            var stack = Grid("*", "275,Auto");
            stack.Put(list);
            stack.Put(details, 0, 1);
            g.Put(Scroll(stack), 0, 1);
        }
        else
            g.Put(PanePair(list, details), 0, 1);
        return g;
    }

    private void FillEventRows()
    {
        if (eventRows == null)
            return;
        eventRows.Children.Clear();
        var rows = workspace.Hooks.Where(h =>
            (h.Id + " " + h.Event + " " + h.Path).Contains(
                hookQuery,
                StringComparison.OrdinalIgnoreCase
            )
            && (
                hookFilter switch
                {
                    "Payments" => h.Event.StartsWith("payment."),
                    "Orders" => h.Event.StartsWith("order."),
                    "Sessions" => h.Event.StartsWith("session."),
                    "Failed deliveries" => h.Deliveries.Any(d => d.Code >= 400),
                    _ => true,
                }
            )
        );
        foreach (var hook in rows)
        {
            var d = hook.Deliveries[^1];
            var grid = Grid("*,Auto");
            grid.Put(
                V(
                    4,
                    H(6, Dot(CodeColor(d.Code)), Label(hook.Event, 12, Text, true, true)),
                    Label(hook.Path + "  ·  " + hook.Id, 10, Dim, false, true)
                )
            );
            grid.Put(
                V(
                    4,
                    Label(hook.Time.ToString("HH:mm:ss"), 11, Muted, false, true),
                    Label(d.Code + "  ·  " + d.Duration + " ms", 10, CodeColor(d.Code), false, true)
                ),
                1
            );
            var b = Btn(
                grid,
                () =>
                {
                    selectedHook = hook;
                    Draw();
                },
                hook.Event + " " + hook.Id,
                selectedHook == hook ? "#222D41" : null,
                new(13, 10)
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            eventRows.Children.Add(Box(b, edge: new(0, 0, 0, 1)));
        }
        if (eventRows.Children.Count == 0)
            eventRows.Children.Add(Empty("No matching events."));
    }

    private readonly HashSet<string> collapsedPayloads = [];
    private readonly HashSet<string> replaying = [];

    private Control HookDetail()
    {
        var hook = selectedHook;
        if (hook == null)
            return Empty("Select an event to inspect its deliveries.");
        var content = V(0);
        var bar = Grid("*,Auto");
        bar.Put(H(6, Tag("POST", Amber, "#352B1F"), Label(hook.Path, 12, Text, false, true)));
        var replay = Btn(
            H(
                5,
                Icon("send", 13, Text),
                Label(replaying.Contains(hook.Id) ? "Replaying…" : "Replay", 12, Text, true)
            ),
            () => _ = Replay(hook),
            "Replay webhook",
            "#3D67CE"
        );
        replay.IsEnabled = !replaying.Contains(hook.Id);
        bar.Put(replay, 1);
        content.Children.Add(Box(bar, PanelBg, new(12, 10), new(0, 0, 0, 1)));
        content.Children.Add(
            Box(
                V(
                    5,
                    Label(hook.Event, 16, Text, true),
                    Label(hook.Id + "  ·  " + hook.Time.ToString("HH:mm:ss"), 11, Dim, false, true)
                ),
                pad: new(14, 12)
            )
        );
        bool open = !collapsedPayloads.Contains(hook.Id);
        content.Children.Add(
            Btn(
                H(
                    6,
                    Icon(open ? "chevron" : "right", 13),
                    Icon("json", 14, Blue),
                    Label("Event payload", 12, Text, true)
                ),
                () =>
                {
                    if (!collapsedPayloads.Remove(hook.Id))
                        collapsedPayloads.Add(hook.Id);
                    Draw();
                },
                "Toggle event payload",
                PanelBg,
                new(12, 7)
            )
        );
        if (open)
        {
            var code = CodeEditor(hook.Json, null, true);
            code.Height = 240;
            content.Children.Add(code);
        }
        content.Children.Add(
            Box(
                H(8, Icon("history", 14), Label("Delivery history", 13, Text, true)),
                PanelBg,
                new(12, 10),
                new(0, 1)
            )
        );
        foreach (var d in hook.Deliveries.AsEnumerable().Reverse())
        {
            var line = Grid("Auto,*,Auto");
            line.ColumnSpacing = 10;
            line.Put(
                Tag(d.Code.ToString(), CodeColor(d.Code), d.Code < 300 ? "#1B302A" : "#38272C")
            );
            line.Put(Label(d.Time.ToString("HH:mm:ss.fff"), 11, Muted, false, true), 1);
            line.Put(Label(d.Duration + " ms", 11, Dim, false, true), 2);
            content.Children.Add(Box(line, pad: new(12, 8), edge: new(0, 0, 0, 1)));
        }
        return Single ? content : Scroll(content);
    }

    private async Task Replay(Hook hook)
    {
        if (!replaying.Add(hook.Id))
            return;
        Draw();
        await Workspace.ReplayAsync(hook);
        replaying.Remove(hook.Id);
        model.StatusMessage = "Replayed " + hook.Id;
        Draw();
    }
}
