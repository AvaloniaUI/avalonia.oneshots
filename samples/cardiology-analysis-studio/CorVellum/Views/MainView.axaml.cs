using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CorVellum.Model;
using CorVellum.ViewModels;

namespace CorVellum.Views;

public partial class MainView : UserControl
{
    private MainViewModel Studio => (MainViewModel)DataContext!;
    private Recording Rec => Studio.Recording;
    private readonly EcgPaper _paper = new() { ClipToBounds = true };
    private readonly HeartPlate _heart = new() { Height = 305 };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(72) };
    private readonly DispatcherTimer _labDelay = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private DateTime _lastTick;
    private TextBlock? _time, _measurement, _zoom, _pulse;
    private Button? _transport;
    private readonly Dictionary<string, TextBlock> _intervalLabels = [];
    private readonly List<Button> _navButtons = [];
    private readonly Dictionary<string, Recording> _archive = new();
    private static readonly (string Page, string Icon)[] Pages = [
        ("Electrocardiogram","ecg"),("Beat comparison","beats"),("Holter monitor","holter"),("Heart rate variability","hrv"),("Electrical axis","axis"),
        ("Recording archive","archive"),("Examination journal","journal"),("Examination report","report")];
    private static readonly string[] Descriptions = [
        "Synchronous twelve-lead acquisition and waveform inspection.",
        "Aligned cardiac cycles and their morphological variation.",
        "Continuous ambulatory recording across twenty-four hours.",
        "Interval dynamics, spectral power and successive-beat relationships.",
        "Frontal-plane orientation and its projection onto the limb leads.",
        "Longitudinal examinations from the same fictional patient.",
        "Measurements, marked beats and observations in recording order.",
        "A composed record of the current illustrative examination."];
    private bool _initialized;
    public MainView()
    {
        InitializeComponent();
        BrandIcon.Children.Add(new Glyph { Symbol = "ecg", Color = "#FFF1DF", Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        MenuButton.Content = new Glyph { Symbol = "menu" };
        MenuButton.Click += (_, _) => ShowMenu();
        LabButton.Content = ButtonContent("Signal lab", "lab", "#FCF7EF");
        LabButton.Click += (_, _) => ShowLab();
        _paper.Changed += () => { if (DataContext is MainViewModel) { Studio.Position = _paper.Start; UpdateReadout(); } };
        _paper.Picked += t => { Studio.Playhead = t; UpdateReadout(); };
        _paper.LeadExpanded += () => RenderPage(false);
        _clock.Tick += (_, _) => Tick();
        _labDelay.Tick += (_, _) => { _labDelay.Stop(); ApplyLab(); };
        AttachedToVisualTree += (_, _) => { _lastTick = DateTime.UtcNow; _clock.Start(); };
        DetachedFromVisualTree += (_, _) => { _clock.Stop(); _labDelay.Stop(); };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel) { _initialized = true; _paper.Record = Rec; _paper.Range("QT", 2.0); RenderPage(); }
        };
        SizeChanged += (_, _) =>
        {
            if (Overlay.IsVisible && Overlay.Children.LastOrDefault() is Border panel) panel.Width = Math.Min(410, Bounds.Width);
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseOverlay(); };
    }
    private static TextBlock T(string text, double size = 13, string color = Ink.Text, FontFamily? family = null)
        => new() { Text = text, FontSize = size, Foreground = Ink.B(color), FontFamily = family ?? Ink.Sans, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private static TextBlock Caption(string s)
    { var t = T(s, 9.5, Ink.Sub, Ink.Mono); t.LetterSpacing = 1.05; return t; }
    private static StackPanel Stack(double spacing = 0) => new() { Spacing = spacing };
    private static StackPanel Row(double spacing = 5) => new() { Orientation = Orientation.Horizontal, Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
    private static WrapPanel Wrap() => new() { Orientation = Orientation.Horizontal };
    private static void Add(Panel p, params Control[] controls) { foreach (var c in controls) p.Children.Add(c); }
    private static void Put(Grid g, Control c, int col, int row = 0) { Grid.SetColumn(c, col); Grid.SetRow(c, row); g.Children.Add(c); }
    private static Border Rule() => new() { Height = 1, Background = Ink.B(Ink.Rule) };
    private static Grid Ends(Control left, Control right)
    {
        var g = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        Put(g, left, 0); Put(g, right, 1); return g;
    }
    private static object ButtonContent(string title, string? icon, string color = Ink.Wine)
    {
        if (icon == null) return title;
        var p = Row(7); p.Children.Add(new Glyph { Symbol = icon, Color = color, Width = 16, Height = 16 });
        if (title.Length > 0) p.Children.Add(T(title, 12, color));
        return p;
    }
    private static Button Btn(string title, Action click, string? icon = null, string classes = "", string? hint = null)
    {
        var b = new Button { Content = ButtonContent(title, icon, classes.Contains("primary") ? "#FCF7EF" : Ink.Wine) };
        foreach (var s in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) b.Classes.Add(s);
        string name = hint ?? title;
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        if (hint != null) ToolTip.SetTip(b, hint);
        b.Click += (_, _) => click(); return b;
    }
    private static ComboBox Combo(string[] options, int index, Action<int> changed, string name)
    {
        var box = new ComboBox { ItemsSource = options, SelectedIndex = index, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) changed(box.SelectedIndex); }; return box;
    }
    private static Border Frame(Control c, Thickness? padding = null)
        => new() { Child = c, Padding = padding ?? new Thickness(14), BorderBrush = Ink.B(Ink.Rule), BorderThickness = new Thickness(1), Background = Ink.B(Ink.Paper) };
    private static Border SectionHeader(string cap, string title)
    {
        var p = Stack(1); Add(p, Caption(cap), T(title, 23, Ink.Wine, Ink.Serif)); return new Border { Child = p };
    }
    private void BuildNav(Panel host, bool flyout)
    {
        host.Children.Clear(); if (!flyout) _navButtons.Clear();
        void Group(string s) { var l = Caption(s); l.Margin = new Thickness(12, host.Children.Count == 0 ? 0 : 24, 0, 9); host.Children.Add(l); }
        for (int i = 0; i < Pages.Length; i++)
        {
            if (i == 0) Group("ANALYSIS"); if (i == 5) Group("EXAMINATION");
            var entry = Pages[i];
            var b = Btn(entry.Page, () => { CloseOverlay(); Navigate(entry.Page); }, entry.Icon, "nav");
            b.Classes.Set("active", entry.Page == Studio.Page); b.Margin = new Thickness(0, 1);
            host.Children.Add(b); if (!flyout) _navButtons.Add(b);
        }
    }
    private async void Navigate(string page)
    {
        Studio.Page = page; RenderPage();
        var fade = new Avalonia.Animation.Animation
        {
            Duration = TimeSpan.FromMilliseconds(150),
            Children ={
                new Avalonia.Animation.KeyFrame{Cue=new Avalonia.Animation.Cue(0),Setters={new Avalonia.Styling.Setter(OpacityProperty,.62)}},
                new Avalonia.Animation.KeyFrame{Cue=new Avalonia.Animation.Cue(1),Setters={new Avalonia.Styling.Setter(OpacityProperty,1d)}}
            }
        };
        await fade.RunAsync(ContentStack);
    }
    private void RenderPage(bool top = true)
    {
        if (!_initialized) return;
        // Detach reusable interactive instruments before rebuilding their surrounding paper layout.
        if (_paper.Parent is Panel pp) pp.Children.Remove(_paper);
        if (_heart.Parent is Panel hp) hp.Children.Remove(_heart);
        ContentStack.Children.Clear(); _time = _measurement = _zoom = _pulse = null; _transport = null;
        _linkedPlots.Clear(); _holter = null; _axisDiagram = null;
        BuildNav(NavItems, false);
        var record = Rec.Exam;
        var breadcrumb = Row(8);
        Add(breadcrumb, Caption("EXAMINATION"), T("/", 10, "#AF9F90", Ink.Mono), Caption(record.Id));
        var date = Caption(record.Date); date.LetterSpacing = .65;
        Add(ContentStack, Ends(breadcrumb, date));
        var h = Stack(0);
        var title = T(Studio.Page, 43, Ink.Wine, Ink.Serif);
        title.ClearValue(TextBlock.FontSizeProperty); title.Classes.Add("pageTitle");
        int index = Array.FindIndex(Pages, p => p.Page == Studio.Page);
        Add(h, title, T(index == 0 ? Rec.Settings.Name + "   ·   500 Hz acquisition   ·   Limb and precordial leads" : Descriptions[index], 12.5, Ink.Sub));
        var patient = Stack(1); patient.Classes.Add("wideOnly"); patient.VerticalAlignment = VerticalAlignment.Center;
        patient.Margin = new Thickness(10, 0, 6, 0); Add(patient, Caption("FICTIONAL PATIENT"), T("Mara Ellison", 22, Ink.Wine, Ink.Serif), T("38 Y   /   CV-P017", 9, Ink.Sub, Ink.Mono));
        Add(ContentStack, Ends(h, patient));
        switch (index)
        {
            case 0: BuildEcg(); break;
            case 1: BuildBeats(); break;
            case 2: BuildHolter(); break;
            case 3: BuildHrv(); break;
            case 4: BuildAxis(); break;
            case 5: BuildArchive(); break;
            case 6: BuildJournal(); break;
            case 7: BuildReport(); break;
        }
        var foot = Row(8); Add(foot, new Glyph { Symbol = "ecg", Width = 14, Height = 14 }, T("Synthetic signals and fictional records  ·  Illustrative, non-clinical demonstration", 10, Ink.Sub));
        Add(ContentStack, foot);
        if (top) PageScroll.Offset = new Vector(0, 0);
    }
    private void Tick()
    {
        var now = DateTime.UtcNow; double dt = Math.Min(.22, (now - _lastTick).TotalSeconds); _lastTick = now;
        if (!_initialized || !Studio.Playing) return;
        Studio.Playhead += dt;
        double span = Math.Max(1, _paper.VisibleSeconds);
        if (Studio.Playhead > Studio.Position + span || Studio.Playhead < Studio.Position) Studio.Playhead = Studio.Position;
        _heart.Phase = Rec.Phase(Studio.Playhead);
        _heart.Activation = Rec.Activation(Studio.Playhead);
        if (_heart.IsEffectivelyVisible) _heart.InvalidateVisual();
        if (Studio.Page == Pages[0].Page)
        {
            if (!_paper.Inspecting) _paper.CursorTime = Studio.Playhead;
            _paper.InvalidateVisual();
            if (_time != null) _time.Text = Recording.Clock(Studio.Playhead);
            int beat = Rec.Nearest(Studio.Playhead);
            if (_pulse != null) _pulse.Text = (60 / Rec.RR(beat)).ToString("0");
            foreach (var (mode, label) in _intervalLabels)
            {
                var f = Rec.Measure(mode, beat); label.Text = ((f.B - f.A) * 1000).ToString("0");
            }
        }
        if (_axisDiagram != null) { _axisDiagram.Phase = _heart.Phase; _axisDiagram.InvalidateVisual(); }
    }
    private void TogglePlay()
    {
        Studio.Playing = !Studio.Playing;
        if (_transport != null) _transport.Content = ButtonContent(Studio.Playing ? "Pause" : "Play", Studio.Playing ? "pause" : "play");
        UpdateReadout();
    }
    private Control Metrics()
    {
        int i = Rec.Nearest(Studio.Playhead);
        var g = new UniformGrid { Columns = 4 };
        void Metric(string title, string value, string unit, bool pulse = false)
        {
            var p = Stack(1); var num = T(value, 25, Ink.Wine, Ink.Serif);
            if (pulse) _pulse = num; else _intervalLabels[title] = num;
            var row = Row(4); Add(row, num, T(unit, 9, Ink.Sub, Ink.Mono));
            Add(p, Caption(title), row);
            var b = new Border { Child = p, Padding = new Thickness(8, 5), BorderBrush = Ink.B(Ink.Rule), BorderThickness = new Thickness(g.Children.Count == 0 ? 0 : 1, 0, 0, 0) };
            g.Children.Add(b);
        }
        Metric("RATE", (60 / Rec.RR(i)).ToString("0"), "bpm", true);
        foreach (string name in new[] { "PR", "QRS", "QT" }) { var f = Rec.Measure(name, i); Metric(name, (1000 * (f.B - f.A)).ToString("0"), "ms"); }
        return new Border { Child = g, BorderBrush = Ink.B(Ink.Rule), BorderThickness = new Thickness(0, 1), Padding = new Thickness(0, 5) };
    }
    private void BuildEcg()
    {
        Add(ContentStack, Metrics());
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto") }; grid.Classes.Add("instrument");
        var sheet = Stack(0);
        var switches = Row(2);
        foreach (int n in new[] { 3, 6, 12 })
        {
            var b = Btn(n.ToString(), () => { _paper.Channels = n; _paper.Expanded = -1; _paper.SelectedLead = Math.Min(_paper.SelectedLead, n - 1); RenderPage(false); }, null, "segment", n + " channels");
            b.Classes.Set("active", _paper.Channels == n && _paper.Expanded < 0); switches.Children.Add(b);
        }
        var header = Ends(SectionHeader("WAVEFORM PLATE", _paper.Expanded >= 0 ? "Lead " + Recording.Leads[_paper.Expanded] : $"{_paper.Channels}-lead tracing"), switches);
        header.Margin = new Thickness(12, 9, 12, 8);
        var toolbar = Wrap(); toolbar.Margin = new Thickness(8, 2, 6, 4);
        string[] modes = ["PR", "QRS", "QT", "RR", "Amplitude", "Free"];
        var mode = Combo(modes, Array.IndexOf(modes, _paper.Mode), i => { _paper.Range(modes[i]); UpdateReadout(); }, "Measurement mode");
        var toggle = Btn("Calipers", () => { _paper.Calipers = !_paper.Calipers; _paper.InvalidateVisual(); RenderPage(false); }, "measure", "flat"); toggle.Classes.Set("active", _paper.Calipers);
        Add(toolbar, toggle, mode);
        Add(toolbar, Btn("", () => _paper.Magnify(1 / 1.25), "minus", "flat", "Zoom out"),
            Btn("", () => _paper.Magnify(1.25), "plus", "flat", "Zoom in"));
        _zoom = T("", 10, Ink.Sub, Ink.Mono); _zoom.Margin = new Thickness(4, 0); toolbar.Children.Add(_zoom);
        if (_paper.Expanded >= 0) toolbar.Children.Add(Btn("All leads", () => { _paper.Expanded = -1; RenderPage(false); }, null, "flat"));
        var speed = Combo(["12.5 mm/s", "25 mm/s", "50 mm/s"], Array.IndexOf(new[] { 12.5, 25, 50 }, _paper.Speed), i => { _paper.Speed = new[] { 12.5, 25, 50 }[i]; _paper.InvalidateVisual(); UpdateReadout(); }, "Paper speed");
        var gain = Combo(["5 mm/mV", "10 mm/mV", "20 mm/mV"], Array.IndexOf(new[] { 5d, 10, 20 }, _paper.Gain), i => { _paper.Gain = new[] { 5d, 10, 20 }[i]; _paper.InvalidateVisual(); }, "Display gain");
        var controls = Wrap(); controls.Margin = new Thickness(8, 7); Add(controls, speed, gain);
        _transport = Btn(Studio.Playing ? "Pause" : "Play", TogglePlay, Studio.Playing ? "pause" : "play", "flat");
        _time = T("", 10, Ink.Blue, Ink.Mono); _time.Margin = new Thickness(5, 0);
        Add(controls, _transport, _time);
        _paper.Record = Rec; _paper.Start = Studio.Position;
        Add(sheet, header, Rule(), toolbar, _paper, controls);
        var enclosed = Frame(sheet, new Thickness(0)); enclosed.VerticalAlignment = VerticalAlignment.Top;
        Put(grid, enclosed, 0);
        var atlas = Atlas(); atlas.Classes.Add("atlas"); grid.Children.Add(atlas);
        Add(ContentStack, grid);
        var selection = Wrap(); _measurement = T("", 12, Ink.Blue, Ink.Mono); _measurement.Margin = new Thickness(0, 2, 12, 2);
        Add(selection, _measurement, Btn("Add observation", () => ShowNote("Observation"), "mark", "flat"), Btn("Inspect lead", () => { _paper.Expanded = _paper.Expanded >= 0 ? -1 : _paper.SelectedLead; RenderPage(false); }, "zoom", "flat"));
        var review = Stack(4); Add(review, Caption("INSPECTION"), selection);
        Add(ContentStack, Rule(), review); UpdateReadout();
    }
    private Border Atlas()
    {
        var p = Stack(0);
        var heading = SectionHeader("ANATOMICAL PLATE", "Cardiac atlas"); heading.Margin = new Thickness(13, 9, 13, 8);
        _heart.Axis = Rec.Settings.Axis; _heart.ShowAxis = Studio.Page == "Electrical axis";
        var seg = Row(2); seg.Margin = new Thickness(9, 7);
        foreach (var (label, value) in new[] { ("Anatomy", false), ("Conduction", true) })
        {
            var b = Btn(label, () => { _heart.Electrical = value; RenderPage(false); }, null, "segment"); b.Classes.Set("active", _heart.Electrical == value); seg.Children.Add(b);
        }
        string[] structures = ["All structures", "Left ventricle", "Right ventricle", "Left atrium", "Right atrium", "Aorta", "Pulmonary trunk", "Pulmonary veins", "Venae cavae", "Coronary vessels"];
        var controls = Wrap(); controls.Margin = new Thickness(8, 6);
        Add(controls, Btn("", () => _heart.Rotate(_heart.Angle - 15), "left", "flat", "Rotate left"), Combo(structures, Array.IndexOf(structures, _heart.Structure), i => { _heart.Structure = structures[i]; _heart.InvalidateVisual(); }, "Isolate structure"), Btn("", () => _heart.Rotate(_heart.Angle + 15), "right", "flat", "Rotate right"));
        var legend = Row(7); legend.Margin = new Thickness(12, 6, 8, 8);
        Add(legend, new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = Ink.B("#AC8255") }, T("Synchronous electrical activity", 10, Ink.Sub));
        Add(p, heading, Rule(), seg, _heart, controls, Rule(), legend);
        if (Studio.Page == Pages[0].Page)
        {
            var axisLink = Btn("Electrical axis", () => Navigate("Electrical axis"), null, "flat");
            axisLink.HorizontalAlignment = HorizontalAlignment.Stretch;
            axisLink.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            axisLink.Padding = new Thickness(13, 8);
            axisLink.Content = Ends(Caption("FRONTAL AXIS"), T(Rec.Settings.Axis.ToString("+0;-0;0") + "°  →", 13, Ink.Blue, Ink.Mono));
            Add(p, Rule(), axisLink);
        }
        var frame = Frame(p, new Thickness(0)); frame.VerticalAlignment = VerticalAlignment.Top; return frame;
    }
    private void UpdateReadout()
    {
        if (_zoom != null) _zoom.Text = _paper.Zoom.ToString("0.##") + "×";
        if (_time != null) _time.Text = Recording.Clock(Studio.Playhead);
        if (_measurement != null)
        {
            var dv = Rec.Voltage(_paper.SelectedLead, _paper.Second) - Rec.Voltage(_paper.SelectedLead, _paper.First);
            _measurement.Text = _paper.Calipers ? $"Lead {Recording.Leads[_paper.SelectedLead]}   ·   {_paper.Mode} {Math.Abs(_paper.Second - _paper.First) * 1000:0} ms   ·   Δ {dv:+0.000;-0.000;0.000} mV" : $"Lead {Recording.Leads[_paper.SelectedLead]}   ·   {Recording.Clock(Studio.Playhead)}";
        }
    }
    private void CloseOverlay() { Overlay.IsVisible = false; Overlay.Children.Clear(); }
    private void ShowOverlay(string title, Control body)
    {
        CloseOverlay(); Overlay.IsVisible = true;
        var shade = new Border { Background = Ink.B("#68523F36") }; shade.PointerPressed += (_, _) => CloseOverlay(); Overlay.Children.Add(shade);
        var heading = Ends(T(title, 26, Ink.Wine, Ink.Serif), Btn("", CloseOverlay, "close", "flat", "Close panel"));
        var layout = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new Thickness(18), RowSpacing = 12 };
        Put(layout, heading, 0); Put(layout, new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, 0, 1);
        var shell = Frame(layout, new Thickness(0)); shell.HorizontalAlignment = HorizontalAlignment.Right; shell.MaxWidth = 410;
        shell.Width = Math.Min(410, Bounds.Width); Overlay.Children.Add(shell);
    }
    private void ShowMenu() { var s = Stack(1); BuildNav(s, true); ShowOverlay("Workspaces", s); }
}

