using System;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>
/// Reading and editing periodontal measurements, shared by the periodontal chart and its side panel.
/// A site is addressed by a key: the FDI number times ten plus the site index (0 mesio-buccal, 1 buccal,
/// 2 disto-buccal, 3 mesio-lingual, 4 lingual, 5 disto-lingual). Zero means no site.
/// </summary>
public static class PerioEditing
{
    public const int MinDepth = 1;
    public const int MaxDepth = 9;
    public const int MaxRecession = 6;

    /// <summary>Red-brown used for bleeding on probing, on the chart, in the key and in the history chart.</summary>
    public static readonly Color BleedingColour = Palette.Of(Condition.Fracture);

    public static int Key(int fdi, int site) => fdi * 10 + site;
    public static int ToothOf(int key) => key / 10;
    public static int SiteOf(int key) => key % 10;
    public static bool IsKey(int key) => key > 0 && Teeth.IsValid(key / 10) && key % 10 < 6;

    /// <summary>True when the record holds a complete set of measurements.</summary>
    public static bool IsComplete(Exam? exam) =>
        exam is not null && exam.Perio.Depths.Length == PerioRecord.Sites &&
        exam.Perio.Recession.Length == PerioRecord.Sites && exam.Perio.Bleeding.Length == PerioRecord.Sites;

    /// <summary>True when the tooth was in the mouth at the examination, so it has measurements.</summary>
    public static bool IsPresent(AppState state, Exam exam, int fdi) => !state.StateOf(exam.PatientId, fdi, exam.Date).Missing;

    public static string SiteName(int fdi, int site)
    {
        var inner = Teeth.IsUpper(fdi) ? "palatal" : "lingual";
        return site switch
        {
            0 => "Mesio-buccal",
            1 => "Buccal",
            2 => "Disto-buccal",
            3 => "Mesio-" + inner,
            4 => Teeth.IsUpper(fdi) ? "Palatal" : "Lingual",
            _ => "Disto-" + inner
        };
    }

    // ───────────── Editing ─────────────

    public static bool SetDepth(AppState state, Exam exam, int key, int mm)
    {
        if (!CanEdit(state, exam, key)) return false;
        var (fdi, site) = (ToothOf(key), SiteOf(key));
        mm = Math.Clamp(mm, MinDepth, MaxDepth);
        if (exam.Perio.Depth(fdi, site) == mm) return false;
        exam.Perio.SetDepth(fdi, site, mm);
        state.PerioChanged();
        return true;
    }

    public static bool SetRecession(AppState state, Exam exam, int key, int mm)
    {
        if (!CanEdit(state, exam, key)) return false;
        var (fdi, site) = (ToothOf(key), SiteOf(key));
        mm = Math.Clamp(mm, 0, MaxRecession);
        if (exam.Perio.Recede(fdi, site) == mm) return false;
        exam.Perio.SetRecession(fdi, site, mm);
        state.PerioChanged();
        return true;
    }

    public static bool SetBleeding(AppState state, Exam exam, int key, bool on)
    {
        if (!CanEdit(state, exam, key)) return false;
        var (fdi, site) = (ToothOf(key), SiteOf(key));
        if (exam.Perio.Bleeds(fdi, site) == on) return false;
        exam.Perio.SetBleeding(fdi, site, on);
        state.PerioChanged();
        return true;
    }

    public static bool CanEdit(AppState state, Exam? exam, int key) =>
        exam is not null && IsComplete(exam) && IsKey(key) && IsPresent(state, exam, ToothOf(key));

    // ───────────── Moving between sites ─────────────

    /// <summary>
    /// The neighbouring site along the arch as it is drawn (viewer's left to right), on the same aspect,
    /// skipping teeth that were not present. Returns the same key at the end of the arch.
    /// </summary>
    public static int Step(AppState state, Exam exam, int key, int direction)
    {
        if (!IsKey(key)) return key;
        var (fdi, site) = (ToothOf(key), SiteOf(key));
        var arch = Teeth.IsUpper(fdi) ? Teeth.Upper : Teeth.Lower;
        var aspect = site / 3;
        var linear = Array.IndexOf(arch, fdi) * 3 + VisualPosition(fdi, site % 3);
        while (true)
        {
            linear += direction;
            if (linear < 0 || linear >= arch.Length * 3) return key;
            var tooth = arch[linear / 3];
            if (IsPresent(state, exam, tooth)) return Key(tooth, aspect * 3 + VisualPosition(tooth, linear % 3));
        }
    }

    /// <summary>The same site on the next tooth that was present, upper arch first then lower. Returns the same key at the end.</summary>
    public static int StepTooth(AppState state, Exam exam, int key, int direction)
    {
        if (!IsKey(key)) return key;
        var i = Teeth.Index(ToothOf(key));
        while (true)
        {
            i += direction;
            if (i < 0 || i >= Teeth.All.Length) return key;
            if (IsPresent(state, exam, Teeth.All[i])) return Key(Teeth.All[i], SiteOf(key));
        }
    }

    /// <summary>The first site to select when nothing is selected yet.</summary>
    public static int First(AppState state, Exam exam, int aspect)
    {
        if (state.PrimaryTooth is { } p && IsPresent(state, exam, p)) return Key(p, aspect * 3 + 1);
        foreach (var t in Teeth.All)
            if (IsPresent(state, exam, t)) return Key(t, aspect * 3 + 1);
        return 0;
    }

    /// <summary>
    /// Mesial, middle and distal are stored in that order; on screen the mesial site faces the midline.
    /// Converts between the stored index (0..2) and the position from the viewer's left (0..2); it is its own inverse.
    /// </summary>
    public static int VisualPosition(int fdi, int index) => Teeth.IsPatientRight(fdi) ? 2 - index : index;

    // ───────────── Summaries ─────────────

    public readonly record struct Summary(int Teeth, int Sites, double MeanDepth, int Bleeding, int Deep, int Deepest)
    {
        public double BleedingPercent => Sites == 0 ? 0 : Bleeding * 100.0 / Sites;
    }

    public static Summary Summarise(AppState state, Exam exam)
    {
        if (!IsComplete(exam)) return default;
        int teeth = 0, sites = 0, total = 0, bleeding = 0, deep = 0, deepest = 0;
        foreach (var t in Teeth.All)
        {
            if (!IsPresent(state, exam, t)) continue;
            teeth++;
            for (var s = 0; s < 6; s++)
            {
                var d = exam.Perio.Depth(t, s);
                sites++;
                total += d;
                if (d >= 6) deep++;
                if (d > deepest) deepest = d;
                if (exam.Perio.Bleeds(t, s)) bleeding++;
            }
        }
        return new Summary(teeth, sites, sites == 0 ? 0 : (double)total / sites, bleeding, deep, deepest);
    }

    /// <summary>The deepest of the six sites on a tooth, or null when the tooth was not present.</summary>
    public static int? Deepest(AppState state, Exam exam, int fdi)
    {
        if (!IsComplete(exam) || !IsPresent(state, exam, fdi)) return null;
        var max = 0;
        for (var s = 0; s < 6; s++) max = Math.Max(max, exam.Perio.Depth(fdi, s));
        return max;
    }
}
