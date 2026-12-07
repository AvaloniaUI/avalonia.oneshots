using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using Etalon.Core;

namespace Etalon.ViewModels;

public partial class MainViewModel
{
    public IReadOnlyList<Measurement> ReportRows =>
        Session.Measurements.Where(m => ShowExcluded || !m.Excluded)
            .OrderBy(m => m.Dir == Direction.Down).ThenBy(m => m.Dir == Direction.Down ? -m.Reference : m.Reference).ThenBy(m => m.Id).ToList();

    public string IssueDate => "7 December 2026";
    public string CertificateTitle => $"Calibration of a {Session.Spec.Name.ToLowerInvariant()}";
    public string RangeStatement => $"{Session.RangeText}, {Session.Steps.Count} stages ascending and descending";
    public string UncertaintyStatement =>
        $"The expanded uncertainty U = {Session.ExpandedText} is the combined standard uncertainty u(y) = {Session.UcText} multiplied by the coverage factor " +
        $"{Session.KText}, which for a normal distribution corresponds to a coverage probability of approximately {Session.CoverageText}. " +
        "It was evaluated following the principles of the GUM and applies to a single corrected reading within the calibrated range.";

    partial void OnShowExcludedChanged(bool value) => OnPropertyChanged(nameof(ReportRows));

    private void RaiseReport()
    {
        OnPropertyChanged(nameof(ReportRows));
        OnPropertyChanged(nameof(CertificateTitle));
        OnPropertyChanged(nameof(RangeStatement));
        OnPropertyChanged(nameof(UncertaintyStatement));
    }

    public string BuildCsv()
    {
        var s = Session;
        var sb = new StringBuilder();
        sb.AppendLine("# Etalon CW-6 simulated calibration data - synthetic, not a certified calibration");
        sb.AppendLine($"# {CertificateNumber},{s.Spec.Code},{s.Spec.Serial},{s.ModelText}");
        sb.AppendLine($"id,direction,observation,reference_{s.Spec.Unit},reading_{s.Spec.Unit},deviation,residual,expanded_u,status");
        foreach (var m in s.Measurements.OrderBy(m => m.Id))
            sb.AppendLine(string.Join(",", m.Id.ToString(Palette.Inv), m.Dir, m.Observation.ToString(Palette.Inv),
                m.Reference.ToString("R", Palette.Inv), m.Reading.ToString("R", Palette.Inv),
                (m.Reading - m.Reference).ToString("G6", Palette.Inv), m.Residual.ToString("G6", Palette.Inv),
                m.Expanded.ToString("G6", Palette.Inv), m.StatusText));
        return sb.ToString();
    }

    public string BuildHtml()
    {
        var s = Session;
        string E(string t) => WebUtility.HtmlEncode(t);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>").Append(E(CertificateNumber)).Append("</title>");
        sb.Append("<style>body{font-family:Georgia,serif;color:#22272B;background:#FBF8F1;max-width:820px;margin:40px auto;padding:0 24px}");
        sb.Append("h1{font-weight:600;font-size:22px;margin:0}h2{font-size:15px;border-bottom:1px solid #7F8E86;padding-bottom:4px;margin-top:28px}");
        sb.Append("table{border-collapse:collapse;width:100%;font-family:Menlo,monospace;font-size:12px}td,th{border-bottom:1px solid #D6DCD7;padding:4px 6px;text-align:right}");
        sb.Append("th{font-family:Helvetica,sans-serif;font-size:10px;color:#6E767C;letter-spacing:1px}.stamp{color:#7A1D2C;border:2px solid #7A1D2C;padding:6px 10px;display:inline-block;letter-spacing:2px;font:bold 12px Helvetica,sans-serif}</style></head><body>");
        sb.Append("<div class=\"stamp\">SPECIMEN · SYNTHETIC DATA · NOT A CERTIFIED CALIBRATION</div>");
        sb.Append("<p>").Append(E(LabName)).Append(" (fictional) · ").Append(E(LabId)).Append("</p>");
        sb.Append("<h1>Calibration certificate ").Append(E(CertificateNumber)).Append("</h1>");
        sb.Append("<p>").Append(E(CertificateTitle)).Append(" · issued ").Append(E(IssueDate)).Append("</p>");
        sb.Append("<h2>1 · Identification</h2><p>Device under test: ").Append(E($"{s.Spec.Name}, {s.Spec.Model}, S/N {s.Spec.Serial}"))
          .Append("<br>Customer: ").Append(E(Customer)).Append("<br>Reference: ").Append(E(s.Spec.Reference)).Append("<br>Range: ").Append(E(RangeStatement)).Append("</p>");
        if (ShowEnvironment)
            sb.Append("<h2>2 · Environment</h2><p>").Append(E($"Ambient {AmbientTText} °C, {AmbientRhText} %RH, {AmbientPText} hPa")).Append("</p>");
        if (ShowTable)
        {
            sb.Append("<h2>3 · Results</h2><table><tr><th>#</th><th>DIR</th><th>REFERENCE</th><th>READING</th><th>DEVIATION</th><th>U (k)</th><th>RESULT</th></tr>");
            foreach (var m in ReportRows)
                sb.Append("<tr><td>").Append(m.IdText).Append("</td><td>").Append(E(m.DirText)).Append("</td><td>").Append(E(s.Spec.Format(m.Reference)))
                  .Append("</td><td>").Append(E(s.Spec.Format(m.Reading))).Append("</td><td>").Append(E(m.DeviationText)).Append("</td><td>")
                  .Append(E(m.UText)).Append("</td><td>").Append(m.StatusText).Append("</td></tr>");
            sb.Append("</table><p>Values in ").Append(E(s.Spec.Unit)).Append(".</p>");
        }
        if (ShowCoefficients)
        {
            sb.Append("<h2>4 · Calibration function</h2><p>").Append(E(s.ModelText)).Append("</p><table>");
            foreach (var c in s.CoefRows) sb.Append("<tr><td style=\"text-align:left\">").Append(E(c.Symbol)).Append("</td><td style=\"text-align:left\">").Append(E(c.Name)).Append("</td><td>").Append(E(c.Text)).Append("</td></tr>");
            sb.Append("</table>");
        }
        if (ShowUncertainty) sb.Append("<h2>5 · Uncertainty</h2><p>").Append(E(UncertaintyStatement)).Append("</p>");
        sb.Append("<h2>6 · Statement</h2><p>").Append(E(s.VerdictText)).Append(" · ").Append(E(s.SummaryText)).Append("</p><p>").Append(E(Remarks)).Append("</p>");
        if (ShowApproval) sb.Append("<p>Approved: Dr. A. Haldimann (fictional), Head of Laboratory · ").Append(E(IssueDate)).Append("</p>");
        sb.Append("<p style=\"color:#6E767C;font-size:11px\">Generated by the Etalon CW-6 simulation. All instruments, laboratories, persons and values are fictional and illustrative; this document has no metrological validity.</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }
}
