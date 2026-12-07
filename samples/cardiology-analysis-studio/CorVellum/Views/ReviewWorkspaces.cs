using System.Net;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CorVellum.Model;

namespace CorVellum.Views;

public partial class MainView
{
    private Preset? _pendingSettings;
    private readonly bool[] _reportFields = [true, true, true, true, true];
    private static readonly string[] ReportSections = ["Waveform strips", "Measurements", "Historical comparison", "Anatomical plate", "Examination notes"];
    private string _reportStatus = "";
    private double _reportBeatTime;
    private void ShowLab()
    {
        var p = Stack(13); var settings = _pendingSettings ?? Rec.Settings;
        Add(p, Caption("DEMONSTRATION RECORDING"),
            Combo(Preset.Examples.Select(x => x.Name).ToArray(), Array.FindIndex(Preset.Examples, x => x.Name == settings.Name), i =>
            {
                _pendingSettings = Preset.Examples[i]; _labDelay.Stop(); ApplyLab(); ShowLab();
            }, "Demonstration recording"), Rule());
        void Parameter(string title, double min, double max, double value, double increment, string unit, Func<Preset, double, Preset> change)
        {
            var val = T(value.ToString("0.##") + " " + unit, 12, Ink.Blue, Ink.Mono);
            var slider = SliderFor(min, max, value, increment, v =>
            {
                val.Text = v.ToString("0.##") + " " + unit;
                _pendingSettings = change(_pendingSettings ?? Rec.Settings, v); _labDelay.Stop(); _labDelay.Start();
            }, title);
            Add(p, Ends(Caption(title.ToUpperInvariant()), val), slider);
        }
        Parameter("Heart rate", 38, 145, settings.Rate, 1, "bpm", (s, v) => s with { Rate = v });
        Parameter("Interval variation", 0, .28, settings.Variation, .005, "", (s, v) => s with { Variation = v });
        Parameter("Electrical orientation", -180, 180, settings.Axis, 1, "°", (s, v) => s with { Axis = v });
        Parameter("Waveform amplitude", .35, 2, settings.Gain, .05, "×", (s, v) => s with { Gain = v });
        Parameter("Baseline noise", 0, .25, settings.Noise, .002, "mV", (s, v) => s with { Noise = v });
        Add(p, Rule(), T("All leads, intervals and anatomical activity share this synthetic source.", 12, Ink.Sub),
            Btn("Reset to preset", () => { _pendingSettings = Preset.Examples.First(x => x.Name == settings.Name); _labDelay.Stop(); ApplyLab(); ShowLab(); }));
        ShowOverlay("Signal laboratory", p);
    }
    private void ApplyLab()
    {
        if (_pendingSettings == null) return;
        var preset = _pendingSettings; _pendingSettings = null;
        Studio.Load(Rec.Exam, preset); _paper.Record = Rec; _paper.Range(_paper.Mode, Studio.Playhead); _heart.Axis = preset.Axis;
        if (Studio.Page == "Electrical axis" && !Overlay.IsVisible && _axisSeries != null)
        {
            _axisSeries.ItemsSource = LeadAmplitudes();
            _heart.InvalidateVisual();
        }
        else RenderPage(false);
    }
    private void ShowNote(string kind, double? position = null)
    {
        double a = position ?? (_paper.Calipers ? Math.Min(_paper.First, _paper.Second) : Studio.Playhead);
        double b = position.HasValue ? a + 1 : _paper.Calipers ? Math.Max(_paper.First, _paper.Second) : a;
        int lead = _paper.SelectedLead;
        var p = Stack(13); var note = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 88, PlaceholderText = "Write an observation…" };
        var types = new[] { "Observation", "Measurement", "Marked beat", "Bookmark" };
        var options = Combo(types, Math.Max(0, Array.IndexOf(types, kind)), i => kind = types[i], "Journal entry type");
        var error = T("", 11, Ink.Wine);
        Add(p, Caption(Rec.Exam.Id + "  /  LEAD " + Recording.Leads[lead]), T(Recording.Clock(a) + "  ·  " + ((b - a) * 1000).ToString("0") + " ms", 14, Ink.Blue, Ink.Mono),
            Field("ENTRY TYPE", options), Field("EXAMINATION NOTE", note), error,
            Btn("Save to journal", () =>
            {
                double from = a, to = b;
                if (kind == "Marked beat") { int i = Rec.Nearest(a); from = Rec.Peak(i); to = from; }
                string message = (note.Text ?? "").Trim();
                if (message.Length == 0 && kind == "Observation") { error.Text = "Enter an observation to save."; return; }
                if (message.Length == 0) message = kind == "Measurement" ? $"{_paper.Mode} · {Math.Abs(to - from) * 1000:0} ms" : kind + " at " + Recording.Clock(from);
                var entry = new Observation(Rec.Exam, Rec.Settings, from, to, _paper.Zoom, lead, message, kind, position.HasValue ? "Free" : _paper.Mode);
                Studio.Journal.Add(entry);
                _paper.Highlight = entry;
                CloseOverlay(); RenderPage(false);
            }, "journal", "primary"));
        ShowOverlay(kind == "Bookmark" ? "Bookmark segment" : "Add observation", p);
    }
    private void OpenNote(Observation n)
    {
        _labDelay.Stop(); _pendingSettings = null; Studio.Load(n.Exam, n.Settings);
        _paper.Record = Rec; _paper.Zoom = n.Zoom; _paper.SelectedLead = n.Lead; _paper.Expanded = -1; _paper.Channels = 12; _paper.Highlight = n;
        _paper.First = n.Start; _paper.Second = n.End; _paper.Calipers = n.End > n.Start;
        _paper.Mode = n.Mode;
        Studio.Position = Math.Max(0, n.Start - 1.1 / n.Zoom); Studio.Playhead = n.Start;
        _paper.Start = Studio.Position; Navigate(Pages[0].Page);
    }
    private Control JournalList(bool local = false)
    {
        var p = Stack(9);
        var search = new TextBox { PlaceholderText = "Search annotations and bookmarks…" };
        Avalonia.Automation.AutomationProperties.SetName(search, "Search annotations");
        var list = Stack(0);
        void Populate()
        {
            list.Children.Clear(); string query = (search.Text ?? "").Trim();
            var entries = Studio.Journal.Where(n => (!local || n.Exam == Rec.Exam) && (n.Text + " " + n.Kind + " " + n.Exam.Id + " " + Recording.Clock(n.Start)).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => Array.IndexOf(Examination.Library, n.Exam) * -1).ThenBy(n => n.Start);
            foreach (var n in entries)
            {
                var body = Stack(2); Add(body, Caption(n.Kind.ToUpperInvariant() + "  /  " + n.Exam.Id), T(n.Text, 16, Ink.Wine, Ink.Serif), T(Recording.Clock(n.Start) + "   ·   Lead " + Recording.Leads[n.Lead] + "   ·   " + n.Zoom.ToString("0.##") + "×", 10, Ink.Sub, Ink.Mono));
                var b = Btn(n.Text, () => OpenNote(n), null, "flat"); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(6, 9);
                b.Content = Ends(body, new Glyph { Symbol = "right" }); Add(list, b, Rule());
            }
            if (list.Children.Count == 0) list.Children.Add(T("No entries match this search.", 12, Ink.Sub));
        }
        search.TextChanged += (_, _) => Populate(); Populate();
        Add(p, Ends(SectionHeader(local ? "MONITOR LOG" : "REVIEW LOG", local ? "Event markers" : "Chronological journal"), Btn("Add entry", () => ShowNote("Observation"), "plus", "flat")), search, list); return p;
    }
    private void BuildJournal() => Add(ContentStack, Rule(), JournalList());
    private void BuildArchive()
    {
        Add(ContentStack, Rule());
        var compare = Stack(7);
        var selected = Examination.Library.Where(e => _selectedRecords.Contains(e.Id)).ToArray();
        Add(compare, SectionHeader("SYNCHRONISED REVIEW", "Recording comparison"));
        if (selected.Length >= 2)
        {
            var mode = Segments(["Side by side", "Overlay"], _overlayRecords ? 1 : 0, i => { _overlayRecords = i == 1; RenderPage(false); }); compare.Children.Add(mode);
            var strips = new List<StripPlate>();
            if (_overlayRecords)
            {
                var plate = new StripPlate { Records = selected.Select(Archived).ToArray(), Duration = 4, Start = _compareTime, Overlay = true, Height = 145, Labels = false }; strips.Add(plate); compare.Children.Add(plate);
            }
            else
            {
                var row = new Grid { ColumnDefinitions = new(string.Join(",", selected.Select(_ => "*"))), ColumnSpacing = 3 };
                for (int i = 0; i < selected.Length; i++)
                {
                    var plate = new StripPlate { Records = [Archived(selected[i])], Start = _compareTime, Duration = 3, Height = 124, Labels = false };
                    strips.Add(plate); var s = Stack(2); Add(s, T(selected[i].Id, 10, StripPlate.Colors[i], Ink.Mono), plate); Put(row, s, i);
                }
                compare.Children.Add(row);
            }
            var time = T("", 11, Ink.Blue, Ink.Mono);
            void Sync(double value) { _compareTime = value; time.Text = Recording.Clock(value); foreach (var plate in strips) { plate.Start = value; plate.InvalidateVisual(); } }
            var slider = SliderFor(0, Recording.Duration - 5, _compareTime, .2, Sync, "Synchronized archive position"); Sync(_compareTime);
            Add(compare, Ends(Caption("SHARED RECORDING POSITION"), time), slider);
            if (_overlayRecords) compare.Children.Add(T(string.Join("    ", selected.Select((s, i) => s.Id + " · " + new[] { "oxblood", "cobalt", "olive", "ochre" }[i])), 11, Ink.Sub));
        }
        else compare.Children.Add(T("Select at least two examinations to compare their waveforms.", 12, Ink.Sub));
        Add(ContentStack, Frame(compare), Caption("PATIENT FILE   /   MARA ELLISON"));
        foreach (var e in Examination.Library)
        {
            var body = Stack(7); var date = T(e.Date, 19, Ink.Wine, Ink.Serif);
            var check = new CheckBox { Content = "Compare", IsChecked = _selectedRecords.Contains(e.Id), FontSize = 12 };
            check.IsCheckedChanged += (_, _) => { if (check.IsChecked == true) _selectedRecords.Add(e.Id); else _selectedRecords.Remove(e.Id); RenderPage(false); };
            Add(body, Ends(date, check), T(e.Id + "  ·  24 h  ·  " + e.Preset.Name, 11, Ink.Sub, Ink.Mono),
                new StripPlate { Records = [Archived(e)], Height = 40, Duration = 7, Labels = false }, T(e.Note, 13, Ink.Text, Ink.Serif),
                Btn("Open examination", () => { Studio.Load(e, e.Preset); Studio.Position = 0; Studio.Playhead = 2; _paper.Record = Rec; _paper.Highlight = null; _paper.Start = 0; _paper.Range("QT", 2); Navigate(Pages[0].Page); }, "arrow", "flat"));
            ContentStack.Children.Add(Frame(body));
        }
    }
    private void BuildReport()
    {
        _reportBeatTime = Studio.Playhead;
        var options = Wrap();
        for (int i = 0; i < ReportSections.Length; i++)
        {
            int n = i; var check = new CheckBox { Content = ReportSections[n], IsChecked = _reportFields[n], FontSize = 12, Margin = new Thickness(0, 0, 14, 0) };
            check.IsCheckedChanged += (_, _) => { _reportFields[n] = check.IsChecked == true; RenderPage(false); }; options.Children.Add(check);
        }
        var export = Btn("Export report", () => { }, "report", "primary");
        export.Click += async (_, _) => await ExportReport(export);
        Add(ContentStack, Rule(), Caption("REPORT COMPOSITION"), options, export);
        if (_reportStatus.Length > 0) ContentStack.Children.Add(T(_reportStatus, 12, Ink.Blue));
        var paper = Stack(12);
        Add(paper, Caption("COR VELLUM  /  EXAMINATION RECORD"), T("Electrophysiology study", 31, Ink.Wine, Ink.Serif), Rule(), T("Mara Ellison", 23, Ink.Wine, Ink.Serif),
            T(Rec.Exam.Id + "   ·   " + Rec.Exam.Date + "   ·   " + Rec.Settings.Name, 11, Ink.Sub, Ink.Mono));
        if (_reportFields[0]) Add(paper, T("Selected waveform", 20, Ink.Wine, Ink.Serif), new StripPlate { Records = [Rec], Lead = _paper.SelectedLead, Start = Studio.Position, Duration = 5, Height = 85, Labels = false, Calipers = _paper.Calipers && _reportFields[1] ? (_paper.First, _paper.Second) : null },
            T($"Lead {Recording.Leads[_paper.SelectedLead]}   ·   {Recording.Clock(Studio.Position)}   ·   5 seconds", 10, Ink.Sub, Ink.Mono));
        if (_reportFields[1]) Add(paper, T("Measured intervals", 20, Ink.Wine, Ink.Serif), T(ReportMeasures(), 12, Ink.Blue, Ink.Mono));
        if (_reportFields[2])
        {
            var comparison = ComparisonRecords(); Add(paper, T("Historical comparison", 20, Ink.Wine, Ink.Serif),
                new StripPlate { Records = comparison, Lead = _paper.SelectedLead, Start = Studio.Position, Duration = 5, Height = 100, Overlay = true, Labels = false },
                T(string.Join("   /   ", comparison.Select(r => r.Exam.Id)), 10, Ink.Sub, Ink.Mono));
        }
        if (_reportFields[3]) Add(paper, T("Anatomical plate", 20, Ink.Wine, Ink.Serif), new HeartPlate { Height = 200, Phase = _heart.Phase, Electrical = _heart.Electrical, Axis = Rec.Settings.Axis });
        if (_reportFields[4]) { Add(paper, T("Examination notes", 20, Ink.Wine, Ink.Serif), T(Rec.Exam.Note, 14, Ink.Text, Ink.Serif)); foreach (var n in Studio.Journal.Where(n => n.Exam == Rec.Exam).OrderBy(n => n.Start)) paper.Children.Add(T(Recording.Clock(n.Start) + "  ·  " + n.Text, 12, Ink.Sub)); }
        Add(paper, Rule(), Caption("ILLUSTRATIVE STUDY  /  NON-CLINICAL"));
        ContentStack.Children.Add(Frame(paper, new Thickness(20)));
    }
    private Recording[] ComparisonRecords()
    {
        var shared = Examination.Library.Where(e => _selectedRecords.Contains(e.Id)).Select(Archived).ToArray();
        return shared.Length >= 2 ? shared : [Rec, Archived(Examination.Library.First(e => e != Rec.Exam))];
    }
    private string ReportMeasures()
    {
        int i = Rec.Nearest(_reportBeatTime);
        return string.Join("    ", new[] { "PR", "QRS", "QT", "RR" }.Select(m => { var f = Rec.Measure(m, i); return $"{m}  {(f.B - f.A) * 1000:0} ms"; }))
            + (_paper.Calipers ? $"\nCalipers · Lead {Recording.Leads[_paper.SelectedLead]} · {Math.Abs(_paper.Second - _paper.First) * 1000:0} ms" : "");
    }
    private string ReportStrip(Recording[] records)
    {
        var s = new StringBuilder("<svg viewBox='0 0 760 118' xmlns='http://www.w3.org/2000/svg'><defs><pattern id='grid' width='8' height='8' patternUnits='userSpaceOnUse'><path d='M8 0H0V8' stroke='#DBB6AA' fill='none'/></pattern></defs><rect width='760' height='118' fill='url(#grid)'/>");
        for (int i = 0; i < records.Length; i++)
        {
            s.Append("<polyline fill='none' stroke='").Append(StripPlate.Colors[i]).Append("' stroke-width='1.55' points='");
            for (int j = 0; j <= 1520; j++) { double v = records[i].Voltage(_paper.SelectedLead, Studio.Position + j * 5 / 1520d); s.Append(FormattableString.Invariant($"{j * .5:0.0},{72 - v * 42:0.0} ")); }
            s.Append("'/>");
        }
        if (records.Length == 1 && _reportFields[1] && _paper.Calipers)
        {
            double a = (_paper.First - Studio.Position) * 152, b = (_paper.Second - Studio.Position) * 152;
            if (Math.Min(a, b) < 760 && Math.Max(a, b) > 0)
            {
                s.Append(FormattableString.Invariant($"<path d='M{a:F2} 10v85 M{b:F2} 10v85 M{a:F2} 16H{b:F2}' stroke='#325C91' fill='none'/><text x='{Math.Clamp(Math.Max(a, b) + 4, 4, 685):F2}' y='14' font-size='11' fill='#325C91'>{Math.Abs(_paper.Second - _paper.First) * 1000:0} ms</text>"));
            }
        }
        return s.Append("</svg>").ToString().Replace("grid", "grid" + records.Length);
    }
    private async Task ExportReport(Button button)
    {
        var top = TopLevel.GetTopLevel(this); if (top == null) return;
        button.IsEnabled = false;
        try
        {
            var target = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export illustrative examination",
                SuggestedFileName = Rec.Exam.Id + "-report.html",
                DefaultExtension = "html",
                FileTypeChoices = [new FilePickerFileType("Self-contained HTML report") { Patterns = ["*.html"], MimeTypes = ["text/html"] }]
            });
            if (target == null) return;
            string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
            var html = new StringBuilder("<!doctype html><html lang='en'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Cor Vellum examination</title><style>body{max-width:760px;margin:3em auto;padding:0 1.5em;background:#fbf8f0;color:#582b32;font:17px Georgia,serif}header,footer{border-block:1px solid #bdab99;padding:1em 0}small,pre{font:12px monospace;white-space:pre-wrap}h1{font-weight:400;font-size:42px}svg,img{max-width:100%}section{break-inside:avoid}img{height:240px}h2{font-size:22px}p{line-height:1.55}</style>");
            html.Append("<header><small>COR VELLUM / ELECTROPHYSIOLOGY STUDIO</small><h1>Electrophysiology study</h1><h2>Mara Ellison</h2><small>").Append(Rec.Exam.Id + " · " + Rec.Exam.Date + " · " + Enc(Rec.Settings.Name)).Append("</small></header>");
            if (_reportFields[0]) html.Append("<section><h2>Selected waveform</h2>").Append(ReportStrip([Rec])).Append("<small>Lead " + Recording.Leads[_paper.SelectedLead] + " · " + Recording.Clock(Studio.Position) + " · 5 seconds</small></section>");
            if (_reportFields[1]) html.Append("<section><h2>Measured intervals</h2><pre>" + Enc(ReportMeasures()) + "</pre></section>");
            if (_reportFields[2]) { var r = ComparisonRecords(); html.Append("<section><h2>Historical comparison</h2>").Append(ReportStrip(r)).Append("<small>" + string.Join(" / ", r.Select(x => x.Exam.Id)) + "</small></section>"); }
            if (_reportFields[3])
            {
                var art = new HeartPlate { Phase = _heart.Phase, Electrical = _heart.Electrical, Axis = Rec.Settings.Axis };
                art.Measure(new Size(400, 400)); art.Arrange(new Rect(0, 0, 400, 400));
                using var bitmap = new RenderTargetBitmap(new PixelSize(400, 400)); bitmap.Render(art);
                using var png = new MemoryStream(); bitmap.Save(png, PngBitmapEncoderOptions.Default);
                html.Append("<section><h2>Anatomical plate</h2><img alt='Illustrative anterior cardiac plate' src='data:image/png;base64,").Append(Convert.ToBase64String(png.ToArray())).Append("'></section>");
            }
            if (_reportFields[4])
            {
                html.Append("<section><h2>Examination notes</h2><p>" + Enc(Rec.Exam.Note) + "</p>");
                foreach (var n in Studio.Journal.Where(n => n.Exam == Rec.Exam).OrderBy(n => n.Start)) html.Append("<p><small>" + Recording.Clock(n.Start) + "</small> · " + Enc(n.Text) + "</p>");
                html.Append("</section>");
            }
            html.Append("<footer><small>Fictional patient · Synthetic recording · Illustrative, non-clinical demonstration</small></footer></html>");
            await using (var stream = await target.OpenWriteAsync()) { if (stream.CanSeek) stream.SetLength(0); await using var writer = new StreamWriter(stream); await writer.WriteAsync(html.ToString()); }
            _reportStatus = "Exported " + target.Name; RenderPage(false);
        }
        catch (Exception ex) { _reportStatus = "Export could not finish. " + ex.Message; RenderPage(false); }
        finally { button.IsEnabled = true; }
    }
}

