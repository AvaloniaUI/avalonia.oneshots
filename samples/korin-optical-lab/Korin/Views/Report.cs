using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Korin.Imaging;
using Korin.ViewModels;
using static Korin.Views.Ui;

namespace Korin.Views;

public partial class MainView
{
    private static readonly string[] PartNames = ["Fundus photographs", "Visual field maps", "Historical comparison", "Measurements", "Examination notes"];
    private void BuildReport()
    {
        var report = Stack(14);
        report.Children.Add(Ends(Row(8, Icon("logo", Accent, 26), Cap("KŌRIN OPTICAL LAB")), Cap("EXAMINATION RECORD")));
        report.Children.Add(Hr()); report.Children.Add(Stack(5, Cap(vm.Patient.Id + "    /    " + vm.Patient.Date(vm.Visit).ToString("yyyy.MM.dd")), T(vm.Patient.Name, 32, Ink, FontWeight.Light), T("Bilateral ophthalmic study", 15, Muted)));
        for (int i = 0; i < 5; i++)
        {
            if (!vm.ReportParts[i]) continue;
            report.Children.Add(Hr()); report.Children.Add(T(PartNames[i], 17, Ink, FontWeight.SemiBold));
            if (i < 3)
            {
                var pair = Tiles("eyes"); foreach (var (p, e, v, caption) in Figures(i))
                {
                    var image = View(p, e, v); image.Height = 194; image.IsHitTestVisible = false;
                    pair.Children.Add(Stack(4, image, T(caption, 11, Muted, null, true)));
                }
                report.Children.Add(pair);
            }
            else if (i == 3) { foreach (var s in Measurements()) report.Children.Add(T(s, 12, Ink, null, true)); }
            else report.Children.Add(T(Notes(), 14));
        }
        report.Children.Add(Hr()); report.Children.Add(T("Fictional patient · Illustrative simulation. For demonstration use only.", 11, Muted));
        var options = Stack(8, Cap("INCLUDE IN REPORT"));
        for (int i = 0; i < 5; i++) { int idx = i; var cb = new CheckBox { Content = PartNames[i], IsChecked = vm.ReportParts[i], FontSize = 12, MinHeight = 28 }; cb.IsCheckedChanged += (_, _) => { vm.ReportParts[idx] = cb.IsChecked == true; Build(); }; options.Children.Add(cb); }
        options.Children.Add(Hr()); var message = T("", 12, Muted);
        var export = Btn("Export summary", () => { }, "export"); export.Click += async (_, _) => { export.IsEnabled = false; try { message.Text = await Export(); } catch (Exception ex) { message.Text = "Export failed. " + ex.Message; } finally { export.IsEnabled = true; } }; options.Children.Add(export); options.Children.Add(message);
        WithInspector(Box(report, "#FFFEF8", new Thickness(21)), Inspector("Composition", options));
    }
    private IEnumerable<(Plate, int, int, string)> Figures(int part)
    {
        if (part == 2)
        {
            yield return (Plate.Fundus, vm.Eye, vm.Reference, vm.Patient.Date(vm.Reference).ToString("dd MMM yyyy") + "  ·  " + vm.EyeName);
            yield return (Plate.Fundus, vm.Eye, vm.Visit, vm.Patient.Date(vm.Visit).ToString("dd MMM yyyy") + "  ·  " + vm.EyeName);
        }
        else for (int e = 0; e < 2; e++) yield return (part == 0 ? Plate.Fundus : Plate.Field, e, vm.Visit, e == 0 ? "OD  /  Right eye" : "OS  /  Left eye");
    }
    private IEnumerable<string> Measurements()
    {
        for (int e = 0; e < 2; e++)
        {
            string label = e == 0 ? "OD" : "OS"; yield return $"{label}   {vm.Patient.Thickness(e, vm.Visit)} µm retinal thickness   ·   {vm.Patient.Field(0, 0, e, vm.Visit):F1} dB central sensitivity";
            yield return $"{label}   Lens settings   {vm.Refraction[e, 0]:F2} D sphere   ·   {vm.Refraction[e, 1]:F2} D cylinder   ·   {vm.Refraction[e, 2]:F0}° axis";
            foreach (var m in vm.Record.Marks[e]) yield return m.Kind == Tool.Distance ? $"{label}   Distance   {((Vector)(m.Points[^1] - m.Points[0])).Length * 4.5:F2} mm" : $"{label}   {m.Kind}   {m.Label}";
        }
    }
    private string Notes() => vm.Patient.Note(vm.Visit) + (vm.Record.Note.Length > 0 ? "\n\n" + vm.Record.Note : "");
    private async Task<string> Export()
    {
        var top = TopLevel.GetTopLevel(this); if (top == null) return "File picker unavailable.";
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Export synthetic examination", SuggestedFileName = $"Korin-{vm.Patient.Id}-{vm.Patient.Date(vm.Visit):yyyy-MM-dd}.html", DefaultExtension = "html", FileTypeChoices = [new FilePickerFileType("HTML examination summary") { Patterns = ["*.html"], MimeTypes = ["text/html"] }] });
        if (file == null) return "Export cancelled.";
        string E(string s) => WebUtility.HtmlEncode(s);
        var html = new StringBuilder("<!doctype html><html lang='en'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>Kōrin examination summary</title><style>body{font:16px system-ui;color:#223238;background:#fffef8;max-width:840px;margin:48px auto;padding:0 24px}header,section,footer{border-top:1px solid #bdcecb;padding:16px 0}header{border-top:4px solid #c35438}small,figcaption{font:12px monospace}h1{font-weight:400}figure{margin:0;flex:1 1 200px}img{width:100%}.pair{display:flex;gap:12px;flex-wrap:wrap}section{break-inside:avoid}p{white-space:pre-line}</style><header><small>KŌRIN OPTICAL LAB · EXAMINATION RECORD</small><h1>");
        html.Append(E(vm.Patient.Name)).Append("</h1><p>").Append(E($"{vm.Patient.Id} · {vm.Patient.Date(vm.Visit):dd MMM yyyy} · Bilateral ophthalmic study")).Append("</p></header>");
        for (int i = 0; i < 5; i++)
        {
            if (!vm.ReportParts[i]) continue; html.Append("<section><h2>").Append(PartNames[i]).Append("</h2>");
            if (i < 3) { html.Append("<div class='pair'>"); foreach (var (p, e, v, label) in Figures(i)) html.Append("<figure><img alt='Synthetic examination image' src='").Append(Optics.Encode(p, vm, e, v)).Append("'><figcaption>").Append(E(label)).Append("</figcaption></figure>"); html.Append("</div>"); }
            else if (i == 3) foreach (var m in Measurements()) html.Append("<p>").Append(E(m)).Append("</p>");
            else html.Append("<p>").Append(E(Notes())).Append("</p>");
            html.Append("</section>");
        }
        html.Append("<footer>Fictional patient · Illustrative simulation. For demonstration use only.</footer></html>");
        await using var stream = await file.OpenWriteAsync(); if (stream.CanSeek) stream.SetLength(0);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false)); await writer.WriteAsync(html.ToString());
        return "Summary exported.";
    }
}
