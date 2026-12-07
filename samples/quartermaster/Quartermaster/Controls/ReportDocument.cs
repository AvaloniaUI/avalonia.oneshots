using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.Controls;

public enum RKind { Title, Heading, Para, KeyVals, TableHead, TableRow, Illus, Gap, Sign }

/// <summary>One block of a report. The document control flows these onto pages.</summary>
public sealed class RItem
{
    public RKind Kind { get; init; }
    public string[] T { get; init; } = Array.Empty<string>();
    public double[] Wt { get; init; } = Array.Empty<double>();
    public int[] Align { get; init; } = Array.Empty<int>();
    public EquipModel[] Models { get; init; } = Array.Empty<EquipModel>();
    public bool Alt { get; init; }
}

/// <summary>
/// A report preview laid out as printed sheets: stencilled headings, ruled tables, illustrations, sheet numbering.
/// Tables that run over a sheet repeat their heading row on the next one.
/// </summary>
public class ReportDocument : Control
{
    public static readonly StyledProperty<IReadOnlyList<RItem>?> ItemsProperty =
        AvaloniaProperty.Register<ReportDocument, IReadOnlyList<RItem>?>(nameof(Items));
    public static readonly StyledProperty<string?> DocNoProperty = AvaloniaProperty.Register<ReportDocument, string?>(nameof(DocNo));

    const double PW = 794, PH = 1123, MX = 56, Top = 92, Bottom = 64, CW = PW - MX * 2, PageGap = 16;
    List<List<RItem>> _pages = new();

    static ReportDocument()
    {
        AffectsRender<ReportDocument>(ItemsProperty, DocNoProperty);
        AffectsMeasure<ReportDocument>(ItemsProperty);
    }

    public IReadOnlyList<RItem>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
    public string? DocNo { get => GetValue(DocNoProperty); set => SetValue(DocNoProperty, value); }

    static FormattedText Para(string s) => new(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ink.CondReg, 14, Ink.Charcoal) { MaxTextWidth = CW };

    static double HeightOf(RItem it) => it.Kind switch
    {
        RKind.Title => 112,
        RKind.Heading => 36,
        RKind.Para => Para(it.T[0]).Height + 8,
        RKind.KeyVals => Math.Ceiling(it.T.Length / 4.0) * 18 + 6,
        RKind.TableHead => 22,
        RKind.TableRow => 17,
        RKind.Illus => 124,
        RKind.Sign => 92,
        _ => 12,
    };

    void Paginate()
    {
        _pages = new List<List<RItem>>();
        var items = Items;
        if (items == null) return;
        var page = new List<RItem>();
        double y = 0, room = PH - Top - Bottom;
        RItem? head = null;
        foreach (var it in items)
        {
            double hgt = HeightOf(it);
            double need = it.Kind == RKind.Heading ? hgt + 60 : it.Kind == RKind.TableHead ? hgt + 34 : hgt;
            if (y + need > room && page.Count > 0)
            {
                _pages.Add(page);
                page = new List<RItem>();
                y = 0;
                if (it.Kind == RKind.TableRow && head != null) { page.Add(head); y += HeightOf(head); }
            }
            if (it.Kind == RKind.TableHead) head = it;
            else if (it.Kind != RKind.TableRow) head = null;
            if (it.Kind == RKind.Gap && page.Count == 0) continue;
            page.Add(it);
            y += hgt;
        }
        if (page.Count > 0) _pages.Add(page);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Paginate();
        double w = double.IsInfinity(availableSize.Width) ? PW : Math.Min(PW, availableSize.Width);
        double k = w / PW;
        return new Size(w, Math.Max(1, _pages.Count) * (PH * k + PageGap) - PageGap);
    }

    public override void Render(DrawingContext dc)
    {
        double k = Bounds.Width / PW;
        if (k <= 0) return;
        for (int p = 0; p < _pages.Count; p++)
            using (dc.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(0, p * (PH * k + PageGap))))
                DrawPage(dc, _pages[p], p + 1, _pages.Count);
    }

    void DrawPage(DrawingContext dc, List<RItem> items, int no, int of)
    {
        dc.DrawRectangle(Ink.B("#3023251F"), null, new Rect(4, 4, PW, PH));
        dc.DrawRectangle(Ink.PaperTexture, Ink.Pen(Ink.Faint, 1), new Rect(0, 0, PW, PH));
        Stencil.Draw(dc, "ALDERMARK JOINT MATERIEL AGENCY", MX, 34, 17, Ink.OliveDark);
        dc.Text("CENTRAL DEPOT 04 · HOLLOWAY RIDGE", MX, 57, Ink.MonoReg, 9.5, Ink.Muted);
        dc.Text(DocNo ?? "", PW - MX, 36, Ink.MonoSemi, 11, Ink.Charcoal, 1);
        dc.Text($"SHEET {no} OF {of}", PW - MX, 55, Ink.MonoReg, 9.5, Ink.Muted, 1);
        dc.DrawLine(Ink.Pen(Ink.OliveDark, 2.5), new Point(MX, 74), new Point(PW - MX, 74));
        dc.DrawLine(Ink.Pen(Ink.OliveDark, 1), new Point(MX, 78.5), new Point(PW - MX, 78.5));
        dc.DrawLine(Ink.Pen(Ink.OliveDark, 1), new Point(MX, PH - 50.5), new Point(PW - MX, PH - 50.5));
        dc.Text("FICTIONAL DEMONSTRATION RECORD · NOT AN OPERATIONAL DOCUMENT", MX, PH - 44, Ink.MonoReg, 8.5, Ink.Muted);
        dc.Text($"PRINTED {DataStore.Today:dd MMM yyyy}".ToUpperInvariant(), PW - MX, PH - 44, Ink.MonoReg, 8.5, Ink.Muted, 1);

        double y = Top;
        foreach (var it in items)
        {
            switch (it.Kind)
            {
                case RKind.Title:
                    Stencil.Draw(dc, it.T[0], MX, y + 8, 34, Ink.Charcoal);
                    dc.Text(it.T.Length > 1 ? it.T[1] : "", MX, y + 56, Ink.CondMed, 17, Ink.OliveDark);
                    dc.Text(it.T.Length > 2 ? it.T[2] : "", MX, y + 82, Ink.MonoReg, 10, Ink.Muted);
                    dc.DrawRectangle(Ink.Orange, null, new Rect(MX, y + 102, 64, 4));
                    break;
                case RKind.Heading:
                    Stencil.Draw(dc, it.T[0], MX, y + 9, 18, Ink.OliveDark);
                    dc.DrawLine(Ink.Pen(Ink.Olive, 1), new Point(MX, y + 33.5), new Point(PW - MX, y + 33.5));
                    break;
                case RKind.Para:
                    dc.DrawText(Para(it.T[0]), new Point(MX, y + 2));
                    break;
                case RKind.KeyVals:
                    for (int i = 0; i + 1 < it.T.Length; i += 2)
                    {
                        double x = MX + (i / 2 % 2) * (CW / 2), ky = y + (i / 4) * 18;
                        dc.Text(it.T[i], x, ky + 2, Ink.MonoReg, 9.5, Ink.Muted);
                        dc.Text(it.T[i + 1], x + CW / 2 - 18, ky, Ink.CondSemi, 14, Ink.Charcoal, 1);
                        dc.DrawLine(Ink.Pen(Ink.B("#40404A2A"), 1, true), new Point(x, ky + 17.5), new Point(x + CW / 2 - 14, ky + 17.5));
                    }
                    break;
                case RKind.TableHead:
                case RKind.TableRow:
                {
                    bool head = it.Kind == RKind.TableHead;
                    double hgt = head ? 22 : 17, sum = 0;
                    foreach (double wgt in it.Wt) sum += wgt;
                    if (head) dc.DrawRectangle(Ink.Olive, null, new Rect(MX, y, CW, hgt));
                    else if (it.Alt) dc.DrawRectangle(Ink.B("#14404A2A"), null, new Rect(MX, y, CW, hgt));
                    double x = MX;
                    for (int i = 0; i < it.T.Length && i < it.Wt.Length; i++)
                    {
                        double cw = CW * it.Wt[i] / sum;
                        int al = i < it.Align.Length ? it.Align[i] : -1;
                        var tf = head ? Ink.CondSemi : i == 0 ? Ink.MonoMed : Ink.CondReg;
                        double size = head ? 12.5 : i == 0 ? 10 : 12.5;
                        string s = Ink.Trim(it.T[i], tf, size, cw - 8);
                        dc.Text(s, al > 0 ? x + cw - 5 : al == 0 ? x + cw / 2 : x + 5, y + (head ? 4 : i == 0 ? 3 : 1), tf, size, head ? Ink.White : Ink.Charcoal, al);
                        x += cw;
                    }
                    if (!head) dc.DrawLine(Ink.Pen(Ink.B("#30404A2A"), 1), new Point(MX, y + hgt - .5), new Point(PW - MX, y + hgt - .5));
                    break;
                }
                case RKind.Illus:
                {
                    int n = Math.Max(1, it.Models.Length);
                    double cw = CW / 4;
                    for (int i = 0; i < it.Models.Length; i++)
                    {
                        var m = it.Models[i];
                        var cell = new Rect(MX + i * cw + 3, y + 2, cw - 6, 96);
                        dc.DrawRectangle(Ink.B("#50F6F1DF"), Ink.Pen(Ink.Faint, 1), cell);
                        using (dc.PushClip(cell)) Ink.Grid(dc, cell, 8);
                        double s = Math.Min((cell.Width - 10) / EquipmentArt.FrameW, (cell.Height - 12) / EquipmentArt.FrameH);
                        EquipmentArt.Draw(new Art(dc, s, cell.X + (cell.Width - m.Length * s) / 2, cell.Bottom - 7, ArtMode.Profile, m.Category), m);
                        dc.Text(m.Code, cell.X + 2, cell.Bottom + 3, Ink.MonoSemi, 9.5, Ink.Charcoal);
                        dc.Text(i < it.T.Length ? it.T[i] : "", cell.Right - 2, cell.Bottom + 3, Ink.MonoReg, 9.5, Ink.Muted, 1);
                    }
                    break;
                }
                case RKind.Sign:
                    for (int i = 0; i < it.T.Length && i < 3; i++)
                    {
                        double x = MX + i * (CW / 3);
                        dc.DrawLine(Ink.Pen(Ink.Charcoal, 1), new Point(x, y + 58.5), new Point(x + CW / 3 - 22, y + 58.5));
                        dc.Text(it.T[i], x, y + 62, Ink.MonoReg, 9.5, Ink.Muted);
                    }
                    dc.DrawRectangle(null, Ink.Pen(Ink.OrangeDark, 2), new Rect(PW - MX - 150, y + 6, 150, 40));
                    Stencil.Draw(dc, "RECORD COPY", PW - MX - 75, y + 15, 17, Ink.OrangeDark, 0);
                    break;
            }
            y += HeightOf(it);
        }
    }
}
