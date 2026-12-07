using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Controls;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

/// <summary>One point of a history chart. The chart reads <see cref="Label"/> and <see cref="Value"/> by name.</summary>
public sealed class PerioPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PerioPoint))]
    public PerioPoint(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }
}

public sealed record PerioExamOption(Exam Exam, string Label);

public sealed record PerioHistoryRow(string Date, string Values);

/// <summary>
/// The periodontal chart of the examination workspace: which records are on show, the selected site and
/// its editor, the examination's observations and the history charts.
/// </summary>
public partial class PerioViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<PerioPoint> NoPoints = Array.Empty<PerioPoint>();

    private bool _loading;
    private int _patientId = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentExam))]
    private PerioExamOption? _current;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EarlierExam), nameof(ShowEarlierPicker))]
    private PerioExamOption? _earlier;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEarlierPicker))]
    private bool _compare = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEarlierPicker))]
    private bool _canCompare;

    [ObservableProperty] private double _split = 0.5;
    [ObservableProperty] private int _aspectIndex;
    [ObservableProperty] private int _regionIndex;
    [ObservableProperty] private int _selectedKey;

    // The selected site and its editor.
    [ObservableProperty] private bool _hasSite;
    [ObservableProperty] private bool _hasToothOnly;
    [ObservableProperty] private bool _hasNothing = true;
    [ObservableProperty] private string _siteEyebrow = "";
    [ObservableProperty] private string _siteTitle = "";
    [ObservableProperty] private string _siteNote = "";
    [ObservableProperty] private string _depthText = "";
    [ObservableProperty] private string _recessionText = "";
    [ObservableProperty] private string _attachmentText = "";
    [ObservableProperty] private IBrush _depthBrush = Palette.ForestBrush;
    [ObservableProperty] private bool _bleeds;
    [ObservableProperty] private bool _hasSiteHistory;

    // The examination as a whole.
    [ObservableProperty] private string _examHeading = "";
    [ObservableProperty] private string _examMeta = "";
    [ObservableProperty] private string _examFigures = "";
    [ObservableProperty] private string _observations = "";
    [ObservableProperty] private string _observationsHeading = "OBSERVATIONS";

    // History.
    [ObservableProperty] private IReadOnlyList<PerioPoint> _depthPoints = NoPoints;
    [ObservableProperty] private IReadOnlyList<PerioPoint> _bleedingPoints = NoPoints;
    [ObservableProperty] private IReadOnlyList<PerioPoint> _toothPoints = NoPoints;
    [ObservableProperty] private bool _hasToothTrend;
    [ObservableProperty] private string _toothTrendTitle = "";
    [ObservableProperty] private string _trendCaption = "";

    public PerioViewModel(AppState state)
    {
        State = state;
        state.Changed += OnStateChanged;
        ResetExams();
    }

    public AppState State { get; }
    public ObservableCollection<PerioExamOption> Exams { get; } = new();
    public ObservableCollection<PerioExamOption> EarlierOptions { get; } = new();
    public ObservableCollection<PerioHistoryRow> SiteHistory { get; } = new();

    public Exam? CurrentExam => Current?.Exam;
    public Exam? EarlierExam => Earlier?.Exam;
    public bool ShowEarlierPicker => Compare && CanCompare && Earlier is not null;

    // Colours of the key, taken from the palette the chart draws with.
    public IBrush ShallowBrush { get; } = Palette.Brush(Palette.OfDepth(2));
    public IBrush ModerateBrush { get; } = Palette.Brush(Palette.OfDepth(4));
    public IBrush DeepBrush { get; } = Palette.Brush(Palette.OfDepth(7));
    public IBrush BleedingBrush { get; } = Palette.Brush(PerioEditing.BleedingColour);
    public IBrush GumBrush { get; } = Palette.Brush(Palette.Gum);
    public IBrush PocketBrush { get; } = Palette.Brush(Palette.Mix(Palette.GumShade, Palette.Forest, 0.22));

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Patient | Change.Data)) != 0 || State.CurrentPatient.Id != _patientId)
        {
            ResetExams();
            return;
        }
        if ((what & Change.Selection) != 0 && SelectedKey != 0 && PerioEditing.ToothOf(SelectedKey) != State.PrimaryTooth)
            SelectedKey = 0;
        if ((what & (Change.Selection | Change.Perio | Change.Chart)) == 0) return;
        if (_loading) return;
        RebuildSite();
        if ((what & (Change.Perio | Change.Chart)) != 0)
        {
            RebuildExam();
            RebuildTrends();
        }
        else RebuildToothTrend();
    }

    /// <summary>A new patient: show the latest record against the one before it.</summary>
    private void ResetExams()
    {
        _loading = true;
        _patientId = State.CurrentPatient.Id;
        var exams = State.ExamsFor(_patientId).Where(PerioEditing.IsComplete).ToList();
        Exams.Clear();
        for (var i = exams.Count - 1; i >= 0; i--)
            Exams.Add(new PerioExamOption(exams[i], exams[i].Date.ToString("d MMM yyyy") + (i == exams.Count - 1 ? " · latest" : "")));
        SelectedKey = 0;
        Current = Exams.FirstOrDefault();
        FillEarlierOptions(null);
        _loading = false;
        RebuildAll();
    }

    private void FillEarlierOptions(PerioExamOption? keep)
    {
        EarlierOptions.Clear();
        if (Current is { } c)
            foreach (var o in Exams.Where(o => o.Exam.Date < c.Exam.Date))
                EarlierOptions.Add(o);
        CanCompare = EarlierOptions.Count > 0;
        // Keep the choice when it is still earlier than the record on show; otherwise the one just before it.
        Earlier = keep is not null && EarlierOptions.Contains(keep) ? keep : EarlierOptions.FirstOrDefault();
    }

    partial void OnCurrentChanged(PerioExamOption? value)
    {
        if (_loading) return;
        if (value is null)
        {
            // A list that is being refilled clears the selection for a moment: put it back.
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Current ??= Exams.FirstOrDefault());
            return;
        }
        _loading = true;
        FillEarlierOptions(Earlier);
        if (SelectedKey != 0 && !PerioEditing.IsPresent(State, value.Exam, PerioEditing.ToothOf(SelectedKey))) SelectedKey = 0;
        _loading = false;
        RebuildAll();
    }

    partial void OnEarlierChanged(PerioExamOption? value)
    {
        if (_loading) return;
        if (value is null && EarlierOptions.Count > 0)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Earlier ??= EarlierOptions.FirstOrDefault());
            return;
        }
        RebuildSite();
    }

    partial void OnSelectedKeyChanged(int value)
    {
        if (_loading) return;
        RebuildSite();
        RebuildToothTrend();
    }

    partial void OnAspectIndexChanged(int value)
    {
        // The selected site follows the aspect on show.
        if (_loading || !PerioEditing.IsKey(SelectedKey)) return;
        var site = PerioEditing.SiteOf(SelectedKey);
        if (site / 3 != value) SelectedKey = PerioEditing.Key(PerioEditing.ToothOf(SelectedKey), site % 3 + 3 * Math.Clamp(value, 0, 1));
    }

    partial void OnBleedsChanged(bool value)
    {
        if (_loading || CurrentExam is not { } exam) return;
        PerioEditing.SetBleeding(State, exam, SelectedKey, value);
    }

    partial void OnObservationsChanged(string value)
    {
        if (_loading || CurrentExam is not { } exam || exam.Summary == value) return;
        exam.Summary = value;
        // The dental chart's summary and the journal quote this text.
        _loading = true;
        State.PerioChanged();
        _loading = false;
    }

    private void RebuildAll()
    {
        RebuildExam();
        RebuildSite();
        RebuildTrends();
    }

    private void RebuildExam()
    {
        _loading = true;
        if (CurrentExam is { } exam)
        {
            var s = PerioEditing.Summarise(State, exam);
            var who = State.PractitionerOf(exam.PractitionerId);
            ExamHeading = $"Examination of {exam.Date:d MMMM yyyy}";
            ExamMeta = $"{who.Name} · {s.Sites} sites on {s.Teeth} teeth";
            ExamFigures = $"Mean probing depth {s.MeanDepth:0.0} mm · deepest {s.Deepest} mm · {s.Deep} site{(s.Deep == 1 ? "" : "s")} of 6 mm or more · " +
                          $"{s.Bleeding} site{(s.Bleeding == 1 ? "" : "s")} bleeding ({s.BleedingPercent:0}%)";
            Observations = exam.Summary;
            ObservationsHeading = $"OBSERVATIONS · {exam.Date:d MMM yyyy}".ToUpperInvariant();
        }
        else
        {
            ExamHeading = "No periodontal record";
            ExamMeta = "";
            ExamFigures = "";
            Observations = "";
            ObservationsHeading = "OBSERVATIONS";
        }
        _loading = false;
    }

    private void RebuildSite()
    {
        _loading = true;
        SiteHistory.Clear();
        var exam = CurrentExam;
        var tooth = State.PrimaryTooth;
        var key = exam is not null && PerioEditing.CanEdit(State, exam, SelectedKey) ? SelectedKey : 0;
        HasSite = key != 0;
        HasToothOnly = !HasSite && tooth is not null && State.SelectedTeeth.Count == 1;
        HasNothing = !HasSite && !HasToothOnly;

        if (HasSite && exam is not null)
        {
            var fdi = PerioEditing.ToothOf(key);
            var site = PerioEditing.SiteOf(key);
            var depth = exam.Perio.Depth(fdi, site);
            var recession = exam.Perio.Recede(fdi, site);
            SiteEyebrow = $"TOOTH {fdi} · {PerioEditing.SiteName(fdi, site)} SITE".ToUpperInvariant();
            SiteTitle = Teeth.Name(fdi);
            DepthText = depth + " mm";
            DepthBrush = Palette.Brush(Palette.OfDepth(depth));
            RecessionText = recession + " mm";
            AttachmentText = $"Depth and recession together: {depth + recession} mm";
            Bleeds = exam.Perio.Bleeds(fdi, site);
            SiteNote = Earlier is { } e && Compare && PerioEditing.IsPresent(State, e.Exam, fdi)
                ? Difference(depth - e.Exam.Perio.Depth(fdi, site), e.Exam.Date)
                : $"As measured on {exam.Date:d MMMM yyyy}.";

            foreach (var o in Exams.Where(o => o.Exam.Date < exam.Date))
            {
                var p = o.Exam.Perio;
                SiteHistory.Add(new PerioHistoryRow(o.Exam.Date.ToString("d MMM yyyy"),
                    PerioEditing.IsPresent(State, o.Exam, fdi)
                        ? $"{p.Depth(fdi, site)} mm deep · {p.Recede(fdi, site)} mm recession{(p.Bleeds(fdi, site) ? " · bleeding" : "")}"
                        : "tooth not present"));
            }
        }
        else if (HasToothOnly && tooth is { } t)
        {
            SiteEyebrow = $"TOOTH {t}";
            SiteTitle = Teeth.Name(t);
            SiteNote = exam is not null && !PerioEditing.IsPresent(State, exam, t)
                ? $"Not present at the examination of {exam.Date:d MMMM yyyy}, so it has no measurements."
                : "Select one of its six markers to read or change a measurement.";
        }
        HasSiteHistory = SiteHistory.Count > 0;
        _loading = false;
        ChangeDepthCommand.NotifyCanExecuteChanged();
        ChangeRecessionCommand.NotifyCanExecuteChanged();
        StepSiteCommand.NotifyCanExecuteChanged();
    }

    private static string Difference(int delta, DateTime since) => delta switch
    {
        0 => $"Depth unchanged since {since:d MMMM yyyy}.",
        > 0 => $"{delta} mm deeper than on {since:d MMMM yyyy}.",
        _ => $"{-delta} mm shallower than on {since:d MMMM yyyy}."
    };

    private void RebuildTrends()
    {
        var exams = Exams.Reverse().Select(o => o.Exam).ToList();
        var labels = AxisLabels(exams);
        var depth = new List<PerioPoint>();
        var bleeding = new List<PerioPoint>();
        for (var i = 0; i < exams.Count; i++)
        {
            var s = PerioEditing.Summarise(State, exams[i]);
            depth.Add(new PerioPoint(labels[i], Math.Round(s.MeanDepth, 2)));
            bleeding.Add(new PerioPoint(labels[i], Math.Round(s.BleedingPercent, 1)));
        }
        DepthPoints = depth;
        BleedingPoints = bleeding;
        TrendCaption = exams.Count == 0
            ? ""
            : $"{exams.Count} examinations, {exams[0].Date:MMMM yyyy} to {exams[^1].Date:MMMM yyyy}";
        RebuildToothTrend();
    }

    private void RebuildToothTrend()
    {
        var tooth = State.SelectedTeeth.Count == 1 ? State.PrimaryTooth : null;
        if (tooth is not { } fdi)
        {
            HasToothTrend = false;
            ToothPoints = NoPoints;
            return;
        }
        var exams = Exams.Reverse().Select(o => o.Exam).ToList();
        var labels = AxisLabels(exams);
        var points = new List<PerioPoint>();
        for (var i = 0; i < exams.Count; i++)
            if (PerioEditing.Deepest(State, exams[i], fdi) is { } mm)
                points.Add(new PerioPoint(labels[i], mm));
        ToothPoints = points;
        ToothTrendTitle = $"DEEPEST POCKET AT TOOTH {fdi}, MM";
        HasToothTrend = points.Count > 0;
    }

    /// <summary>Short axis labels, with the day added where two examinations fall in the same month.</summary>
    private static List<string> AxisLabels(List<Exam> exams)
    {
        var labels = exams.Select(e => e.Date.ToString("MMM yy")).ToList();
        if (labels.Distinct().Count() != labels.Count)
            labels = exams.Select(e => e.Date.ToString("d MMM yy")).ToList();
        return labels;
    }

    private bool CanEditSite() => CurrentExam is { } exam && PerioEditing.CanEdit(State, exam, SelectedKey);

    [RelayCommand(CanExecute = nameof(CanEditSite))]
    private void ChangeDepth(string delta)
    {
        if (CurrentExam is not { } exam) return;
        var (fdi, site) = (PerioEditing.ToothOf(SelectedKey), PerioEditing.SiteOf(SelectedKey));
        PerioEditing.SetDepth(State, exam, SelectedKey, exam.Perio.Depth(fdi, site) + int.Parse(delta));
    }

    [RelayCommand(CanExecute = nameof(CanEditSite))]
    private void ChangeRecession(string delta)
    {
        if (CurrentExam is not { } exam) return;
        var (fdi, site) = (PerioEditing.ToothOf(SelectedKey), PerioEditing.SiteOf(SelectedKey));
        PerioEditing.SetRecession(State, exam, SelectedKey, exam.Perio.Recede(fdi, site) + int.Parse(delta));
    }

    [RelayCommand(CanExecute = nameof(CanEditSite))]
    private void StepSite(string direction)
    {
        if (CurrentExam is not { } exam) return;
        var next = PerioEditing.Step(State, exam, SelectedKey, direction == "next" ? 1 : -1);
        if (next == SelectedKey) return;
        SelectedKey = next;
        var fdi = PerioEditing.ToothOf(next);
        if (State.PrimaryTooth != fdi || State.SelectedTeeth.Count != 1) State.SetSelection(new[] { fdi });
    }

    [RelayCommand]
    private void ClearSite()
    {
        SelectedKey = 0;
        State.ClearSelection();
    }
}
