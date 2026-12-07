using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Korin.Imaging;
using Korin.ViewModels;
using static Korin.Views.Ui;

namespace Korin.Views;

public partial class MainView : UserControl
{
    private readonly MainViewModel vm = new();
    private readonly List<InstrumentView> plates = [];
    private readonly List<Action> readouts = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(85) };
    private double elapsed;
    private bool updating;
    private string filter = "", journalType = "All records";
    private static readonly string[] Titles = ["Retinal imaging", "Visual field", "Perimetry simulator", "Optical tomography", "Refraction", "Anterior segment", "Examination archive", "Patient journal", "Consultation", "Examination report"];
    private static readonly string[] Icons = ["retina", "field", "perimeter", "oct", "refraction", "iris", "archive", "journal", "consult", "report"];
    private static readonly string[] Descriptions = ["Bilateral colour fundus photography", "Paired threshold sensitivity maps", "Synthetic threshold examination", "Spectral-domain retinal cross-section", "Illustrative binocular lens system", "Slit-lamp biomicroscopy", "Longitudinal photographic record", "Observations and administrative notes", "Interactive anatomical study", "Synthetic examination summary"];
    public MainView()
    {
        InitializeComponent(); DataContext = vm;
        Brand.Children.Add(Icon("logo", Accent, 33));
        var brandSub = Cap("OPTICAL LAB", Muted); brandSub.Classes.Add("brandWide");
        var smallSub = Cap("SIMULATION", Accent); smallSub.Classes.Add("brandSmall");
        Brand.Children.Add(Stack(0, new TextBlock { Text = "KŌRIN", FontSize = 22, FontWeight = FontWeight.Bold, LetterSpacing = 2.6, Foreground = Brush(Ink) }, brandSub, smallSub));
        MenuButton.Content = Icon("menu"); AutomationProperties.SetName(MenuButton, "Open navigation"); MenuButton.Click += (_, _) => ShowMenu();
        RailFoot.Children.Add(Row(7, new Border { Width = 7, Height = 7, CornerRadius = new(4), Background = Brush("#528878") }, T("Local simulation", 12, Ink, FontWeight.SemiBold)));
        RailFoot.Children.Add(T("Illustrative · Non-clinical", 10, Muted));
        timer.Tick += (_, _) => Tick(); AttachedToVisualTree += (_, _) => timer.Start(); DetachedFromVisualTree += (_, _) => timer.Stop();
        KeyDown += (_, e) => { if (e.Key == Key.Escape && Overlay.IsVisible) CloseOverlay(); };
        Build();
    }
    private void Tick()
    {
        if (Overlay.IsVisible) return;
        if (vm.Page == Station.Perimeter && vm.Running)
        {
            vm.Phase += .085 * vm.Speed; elapsed += .085 * vm.Speed;
            if (elapsed > .68) { elapsed = 0; vm.Progress++; if (vm.Progress >= MainViewModel.Sites.Length) vm.Running = false; }
            Refresh();
        }
        if (vm.Page is Station.Consultation or Station.Refraction) { vm.Phase += .085; foreach (var v in plates.Where(v => v.Plate == Plate.Rays)) v.InvalidateVisual(); }
    }
    private void Go(Station station)
    {
        vm.Page = station; vm.Running = false; CloseOverlay(); Scroller.Offset = default; Build();
    }
    private void Build()
    {
        plates.Clear(); readouts.Clear(); ContentStack.Children.Clear(); Navigation.Children.Clear(); HeaderActions.Children.Clear();
        BuildNav(Navigation, false);
        var sim = Row(6, new Border { Width = 6, Height = 6, CornerRadius = new(3), Background = Brush("#BB583C") }, Cap("SIMULATION", Accent)); sim.Classes.Add("wide"); HeaderActions.Children.Add(sim);
        var patient = Btn(vm.Patient.Name, () => PatientPicker(), null, false, "flat");
        patient.Content = Row(8, Box(T(vm.Patient.Initials, 11, Muted, FontWeight.Bold, true), "#E5EDED", new Thickness(6), false), T(vm.Patient.Name, 13, Ink, FontWeight.SemiBold), Icon("chev", Muted, 12));
        HeaderActions.Children.Add(patient);
        var cat = vm.Page switch { Station.Archive or Station.Journal => "PATIENT RECORD", Station.Report or Station.Consultation => "PRESENTATION", _ => "EXAMINATION" };
        var section = Cap(cat + "   /   " + vm.Patient.Id); section.Margin = new Thickness(0, 0, 0, 3);
        var title = T(Titles[(int)vm.Page], 34, Ink, FontWeight.SemiBold); title.LetterSpacing = -1.25;
        var sub = T(Descriptions[(int)vm.Page] + "   ·   " + vm.Patient.Date(vm.Visit).ToString("dd MMM yyyy"), 12, Muted);
        var report = Btn("Preview report", () => Go(Station.Report), "report"); report.Classes.Add("wide"); report.VerticalAlignment = VerticalAlignment.Center;
        var heading = Stack(4, section, title, sub);
        ContentStack.Children.Add(vm.Page == Station.Report ? heading : Ends(heading, report));
        if (vm.Page <= Station.Anterior) BuildInstrument();
        else if (vm.Page == Station.Archive) BuildArchive();
        else if (vm.Page == Station.Journal) BuildJournal();
        else if (vm.Page == Station.Consultation) BuildConsultation();
        else BuildReport();
        Refresh();
    }
    private void BuildNav(StackPanel nav, bool compact)
    {
        for (int i = 0; i < Titles.Length; i++)
        {
            if (i is 0 or 6 or 8)
            {
                var cap = Cap(i == 0 ? "INSTRUMENTS" : i == 6 ? "PATIENT RECORD" : "PRESENTATION");
                cap.Margin = new Thickness(9, i == 0 ? 3 : 20, 0, 8); nav.Children.Add(cap);
            }
            var id = (Station)i; bool active = vm.Page == id;
            string title = i switch { 2 => "Perimetry", 3 => "OCT imaging", 6 => "Exam archive", 9 => "Report preview", _ => Titles[i] };
            var b = Btn(title, () => Go(id), Icons[i], active, "flat"); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 8); b.Margin = new Thickness(0, 1);
            if (active) { b.Background = Brush("#DDE7E7"); b.Content = Row(9, Icon(Icons[i], Accent), T(title, 13, Ink, FontWeight.SemiBold)); }
            nav.Children.Add(b);
        }
    }
    private void CloseOverlay() { Overlay.IsVisible = false; Overlay.Children.Clear(); }
    private void Modal(string title, Control content, double width = 440)
    {
        Overlay.Children.Clear();
        var header = Ends(T(title, 21, Ink, FontWeight.SemiBold), IconButton("Close", "close", CloseOverlay));
        var body = new Grid { RowDefinitions = new("Auto,*") }; header.Margin = new Thickness(18); body.Children.Add(header);
        var scroll = new ScrollViewer { Content = content, Padding = new Thickness(18, 0, 18, 18), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1); body.Children.Add(scroll);
        var panel = Box(body); panel.MaxWidth = width; panel.MaxHeight = Math.Max(240, Bounds.Height - 48); panel.Margin = new Thickness(12); panel.VerticalAlignment = VerticalAlignment.Center; panel.HorizontalAlignment = HorizontalAlignment.Stretch;
        Overlay.Children.Add(panel); Overlay.IsVisible = true;
    }
    private void ShowMenu() { var list = Stack(0); BuildNav(list, true); Modal("Workspaces", list, 340); }
    private void PatientPicker()
    {
        var search = new TextBox { PlaceholderText = "Search name or patient ID" }; var list = Stack(4);
        void Results()
        {
            list.Children.Clear(); foreach (var p in Patient.All.Where(p => (p.Name + " " + p.Id).Contains(search.Text ?? "", StringComparison.OrdinalIgnoreCase)))
            {
                var b = Btn(p.Name, () => { vm.SetPatient(p); filter = ""; CloseOverlay(); Build(); }, null, p == vm.Patient, "flat"); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Content = Ends(Row(10, Box(T(p.Initials, 11, Muted, FontWeight.Medium, true), "#E2EBE9", new Thickness(7), false), Stack(2, T(p.Name, 14), T(p.Id + "  ·  " + p.Age + " years", 11, Muted, FontWeight.Normal, true))), Icon("arrow", Muted, 14)); list.Children.Add(b);
            }
            if (list.Children.Count == 0) list.Children.Add(T("No matching patients.", 13, Muted));
        }
        search.TextChanged += (_, _) => Results(); Results(); Modal("Patient directory", Stack(10, search, list)); search.Focus();
    }
    private void Refresh()
    {
        updating = true;
        try { foreach (var v in plates) v.InvalidateVisual(); foreach (var action in readouts) action(); } finally { updating = false; }
    }
    private TextBlock Live(Func<string> value, double size = 12, string color = Ink, bool mono = true)
    { var t = T(value(), size, color, null, mono); readouts.Add(() => t.Text = value()); return t; }
    private InstrumentView View(Plate p, int eye, int visit, bool thumb = false)
    {
        var view = new InstrumentView { Model = vm, Plate = p, Eye = eye, Visit = visit, Thumbnail = thumb, Changed = Refresh, IsHitTestVisible = !thumb, Cursor = new Cursor(p is Plate.Fundus or Plate.Iris ? StandardCursorType.Hand : StandardCursorType.Cross) };
        plates.Add(view); if (!thumb) view.OpenAperture(); return view;
    }
    private Control Tile(Plate p, int eye, string code, string name, string foot, int? visit = null)
    {
        var inside = Stack(0); inside.Background = Brush(Dark);
        var heading = Row(9, Box(T(code, 12, "#D5E4E1", FontWeight.Medium, true), "#304044", new Thickness(5, 2), false), T(name, 14, "#EDF3EF", FontWeight.Medium));
        heading.Margin = new Thickness(14, 12, 8, 0); inside.Children.Add(heading);
        var view = View(p, eye, visit ?? vm.Visit); view.Height = p is Plate.Fundus or Plate.Field or Plate.Iris or Plate.Bowl ? 390 : 290; inside.Children.Add(view);
        var meta = Ends(Cap(foot, Light), Live(() => p == Plate.Fundus ? $"{(vm.Page == Station.Archive ? vm.Record : vm.Get(visit ?? vm.Visit)).Eyes[eye].Zoom:F2}×" : "", 10, Light)); meta.Margin = new Thickness(13, 0, 13, 12); inside.Children.Add(meta);
        return new Border { Child = inside, Background = Brush(Dark), Margin = new Thickness(.5), ClipToBounds = true };
    }
    private Control Pair(string title, Control first, Control second, string? badge = null)
    {
        var stage = Stack(0); var mark = new Border { Width = 5, Height = 13, Background = Brush("#EC6B49") };
        var h = Ends(Row(8, mark, Cap(title, "#E4EEEB")), Cap(badge ?? "DUAL CHANNEL", Light));
        stage.Children.Add(Box(h, "#243439", new Thickness(14, 10), false));
        var pair = Tiles("eyes"); pair.Background = Brush("#3D4E50"); pair.Children.Add(first); pair.Children.Add(second); stage.Children.Add(pair);
        return Box(stage, Dark, null, false);
    }
    private Control SliderRow(string label, double min, double max, Func<double> get, Action<double> set, Func<double, string> format, double step = .01)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(get(), min, max), SmallChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Height = 30, MinHeight = 30, Padding = new Thickness(0), Foreground = Brush(Accent) };
        AutomationProperties.SetName(slider, label); var value = Live(() => format(get()), 11, Accent);
        slider.ValueChanged += (_, _) => { if (updating) return; set(slider.Value); Refresh(); };
        readouts.Add(() => { if (Math.Abs(slider.Value - get()) > .0001) slider.Value = Math.Clamp(get(), min, max); });
        return Stack(2, Ends(T(label, 12), value), slider);
    }
    private CheckBox Check(string name, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Content = name, IsChecked = get(), FontSize = 12, MinHeight = 28, Padding = new Thickness(3, 0) };
        c.IsCheckedChanged += (_, _) => { if (!updating) { set(c.IsChecked == true); Refresh(); } }; readouts.Add(() => c.IsChecked = get()); return c;
    }
    private Control Options(string[] options, Func<int> get, Action<int> set)
    {
        var wrap = new WrapPanel();
        for (int i = 0; i < options.Length; i++)
        {
            int idx = i; var b = Btn(options[i], () => { set(idx); Refresh(); }, null, false); b.FontSize = 11; b.Padding = new Thickness(7, 5); b.Margin = new Thickness(0, 0, 4, 3);
            readouts.Add(() => b.Classes.Set("active", get() == idx)); wrap.Children.Add(b);
        }
        return wrap;
    }
    private Border Inspector(string title, StackPanel controls)
    {
        var header = Row(7, Icon("sliders"), T(title, 16, Ink, FontWeight.SemiBold));
        var b = Box(Stack(12, header, Hr(), controls), Paper, new Thickness(14)); b.Classes.Add("inspector"); b.VerticalAlignment = VerticalAlignment.Top; return b;
    }
    private void WithInspector(Control body, Border inspector)
    {
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto") }; grid.Children.Add(body); grid.Children.Add(inspector); ContentStack.Children.Add(grid);
    }
}
