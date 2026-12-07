using Avalonia.Controls.Primitives;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using Avalonia.Media;
using Korin.Imaging;
using Korin.ViewModels;
using static Korin.Views.Ui;

namespace Korin.Views;

public partial class MainView
{
    private int trendMetric;
    private void BuildArchive()
    {
        ContentStack.Children.Add(T("Select examinations to compare their images and measurements.", 13, Muted));
        var sheet = Tiles("eyes");
        for (int i = 0; i < 4; i++)
        {
            int v = i; var b = Btn(vm.Patient.Date(v).ToString("dd MMM yyyy"), () => { if (!vm.Selection.Remove(v)) vm.Selection.Add(v); Build(); }, null, vm.Selection.Contains(v));
            b.Margin = new Thickness(0, 0, 7, 7); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var photos = new UniformGrid { Columns = 3 };
            foreach (var p in new[] { Plate.Fundus, Plate.Section, Plate.Field }) { var image = View(p, 0, v, true); image.Height = 74; photos.Children.Add(image); }
            b.Content = Stack(7, Ends(T(vm.Patient.Date(v).ToString("dd MMM yyyy"), 14, Ink, FontWeight.SemiBold), Cap(vm.Selection.Contains(v) ? "SELECTED" : "SELECT")), photos, T($"OD  {vm.Patient.Thickness(0, v)} µm     OS  {vm.Patient.Thickness(1, v)} µm", 11, Muted, null, true));
            sheet.Children.Add(b);
        }
        ContentStack.Children.Add(sheet);
        if (vm.Selection.Count == 0) { ContentStack.Children.Add(T("Choose a contact sheet to display its examination.")); return; }
        ContentStack.Children.Add(Row(8, Icon("link", Accent), T("Synchronised comparison", 19, Ink, FontWeight.SemiBold)));
        var eyeChoice = EyeChoice(); ContentStack.Children.Add(eyeChoice);
        var viewers = Tiles("eyes");
        foreach (int v in vm.Selection.Order()) { var tile = Tile(Plate.Fundus, vm.Eye, vm.EyeName, vm.Patient.Date(v).ToString("dd MMM yyyy"), "REGISTERED COLOUR FUNDUS", v); viewers.Children.Add(tile); }
        ContentStack.Children.Add(viewers);
        ContentStack.Children.Add(Options(["Retinal thickness", "Central sensitivity", "Sphere"], () => trendMetric, i => { trendMetric = i; Build(); }));
        string[] metric = ["Retinal thickness", "Central sensitivity", "Sphere"]; string[] unit = ["µm", "dB", "D"];
        var chart = new CartesianChart { Title = metric[trendMetric], HorizontalAxis = new CategoryAxis { Title = "Examination" }, VerticalAxis = new NumericalAxis { Title = unit[trendMetric] }, IsAnimationEnabled = false, Height = 265 };
        for (int e = 0; e < 2; e++)
        {
            int eye = e; chart.Series.Add(new LineSeries
            {
                Title = eye == 0 ? "OD" : "OS",
                ItemsSource = vm.Selection.OrderDescending().Select(v => new TracePoint(vm.Patient.Date(v).ToString("MMM yy"), trendMetric switch { 0 => vm.Patient.Thickness(eye, v), 1 => vm.Patient.Field(0, 0, eye, v), _ => vm.Patient.Sphere(eye, v) })).ToList(),
                ValuePath = nameof(TracePoint.Value),
                CategoryPath = nameof(TracePoint.Label),
                IsSelectionEnabled = true,
                ShowLabels = true,
                Stroke = Brush(e == 0 ? Accent : "#3E878B")
            });
        }
        ContentStack.Children.Add(Box(chart, Paper, new Thickness(8)));
    }
    private void BuildJournal()
    {
        ContentStack.Children.Add(Box(Stack(5, Cap("FICTIONAL PATIENT"), T(vm.Patient.Name, 24, Ink, FontWeight.SemiBold), T($"{vm.Patient.Id}   ·   {vm.Patient.Age} years   ·   4 examinations", 13, Muted)), Paper, new Thickness(18)));
        var list = Stack(10); var q = new TextBox { PlaceholderText = "Search observations, dates or notes", Text = filter, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch };
        string[] filters = ["All records", "Fundus", "OCT", "Field", "Anterior", "Refraction", "Perimetry simulator"];
        void Results()
        {
            list.Children.Clear();
            for (int i = 0; i < 4; i++)
            {
                var v = i; var record = vm.Get(v); var name = record.Station switch { Station.Tomography => "OCT", Station.Retina => "Fundus", Station.Field => "Field", Station.Anterior => "Anterior", _ => Titles[(int)record.Station] }; var date = vm.Patient.Date(v).ToString("dd MMM yyyy");
                if ((journalType != "All records" && journalType != name) || !(date + " " + name + " " + vm.Patient.Note(v) + " " + record.Note).Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var obs = Stack(6, Cap(date.ToUpperInvariant() + "   /   " + name.ToUpperInvariant()), T(vm.Patient.Note(v), 14), T($"Retinal thickness  {vm.Patient.Thickness(0, v)} / {vm.Patient.Thickness(1, v)} µm  ·  {record.Marks.Sum(a => a.Count)} annotations", 12, Muted));
                if (record.Note.Length > 0) obs.Children.Add(T(record.Note, 13, Muted));
                obs.Children.Add(Wrap(Btn("Restore observation", () => { vm.Restore(v); Go(record.Station); }, "clock"), Btn("Edit note", () => EditNote(v), "journal")));
                var imageKind = record.Station switch { Station.Tomography => Plate.Section, Station.Field => Plate.Field, Station.Anterior => Plate.Iris, Station.Refraction => Plate.Phoropter, _ => Plate.Fundus };
                var image = new InstrumentView { Model = vm, Plate = imageKind, Eye = record.SavedEye, Visit = v, Thumbnail = true, Height = 80, IsHitTestVisible = false };
                var card = new Grid { ColumnDefinitions = new("82,*") }; card.Children.Add(image); image.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(obs, 1); obs.Margin = new Thickness(12, 0, 0, 0); card.Children.Add(obs);
                list.Children.Add(Box(card, Paper, new Thickness(12)));
            }
            if (list.Children.Count == 0) list.Children.Add(T("No observations match this search.", 13, Muted));
        }
        q.TextChanged += (_, _) => { filter = q.Text ?? ""; Results(); };
        ContentStack.Children.Add(Stack(8, q, Options(filters, () => Array.IndexOf(filters, journalType), i => { journalType = filters[i]; Results(); })));
        Results(); ContentStack.Children.Add(list);
    }
    private void EditNote(int visit)
    {
        var input = new TextBox { Text = vm.Get(visit).Note, PlaceholderText = "Administrative or examination note", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100 };
        Modal("Examination note", Stack(10, T(vm.Patient.Name + "   ·   " + vm.Patient.Date(visit).ToString("dd MMM yyyy"), 12, Muted), input, Btn("Save note", () => { vm.Get(visit).Note = input.Text?.Trim() ?? ""; CloseOverlay(); Build(); })));
    }
    private void BuildConsultation()
    {
        var anatomy = View(Plate.Anatomy, vm.Eye, vm.Visit); anatomy.Height = 330;
        var rays = View(Plate.Rays, vm.Eye, vm.Visit); rays.Height = 155;
        var controls = Stack(10, Cap("EXPLORE THE EYE"), Options(Optics.AnatomyNames, () => vm.Structure, i => vm.Structure = i), SliderRow("Viewing angle", -65, 65, () => vm.ModelAngle, v => vm.ModelAngle = v, v => $"{v:F0}°", 1),
            Live(() => new[] { "The clear front surface bends incoming light.", "The lens brings light toward a focus.", "The inner lining receives the focused image.", "The optic nerve carries visual signals from the eye." }[vm.Structure], 13, Muted, false));
        WithInspector(Stack(6, Box(anatomy), Box(rays)), Inspector("Anatomy guide", controls));
        var priorOptions = Enumerable.Range(0, 4).Where(v => v != vm.Visit).ToArray();
        ContentStack.Children.Add(Stack(6, T("Across two visits", 20, Ink, FontWeight.SemiBold), Options(priorOptions.Select(v => vm.Patient.Date(v).ToString("MMM yyyy")).ToArray(), () => Array.IndexOf(priorOptions, vm.Reference), i => { vm.Reference = priorOptions[i]; Build(); })));
        var paired = Pair("RETINAL COMPARISON", Tile(Plate.Fundus, vm.Eye, "A", vm.Patient.Date(vm.Reference).ToString("MMM yyyy"), "EARLIER STUDY", vm.Reference), Tile(Plate.Fundus, vm.Eye, "B", vm.Patient.Date(vm.Visit).ToString("MMM yyyy"), "SELECTED STUDY")); ContentStack.Children.Add(paired);
    }
}
