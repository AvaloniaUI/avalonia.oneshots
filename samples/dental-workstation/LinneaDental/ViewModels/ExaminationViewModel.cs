using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Controls;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

public sealed record ConditionOption(Condition Condition, string Label, string Hint);

public sealed record LegendRow(Condition Condition, string Label, string Count, bool HasAny, IRelayCommand Select);

public sealed record RecordRow(ToothRecord Record, Condition Condition, string Title, string Meta, string Note, bool HasNote, double Opacity, IRelayCommand Remove);

public sealed record PlanRow(Procedure Procedure, string Title, string Meta, string Status, bool IsScheduled);

public sealed record ImageRow(ImageAsset Image, Bitmap Thumb, string Title, string Date, IRelayCommand Open);

/// <summary>
/// Dental examinations: the chart, the charting palette and the inspection panel for the selected tooth.
/// The periodontal chart is a second tab with a view model of its own.
/// </summary>
public partial class ExaminationViewModel : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChartTab), nameof(IsPerioTab))]
    private int _tabIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChartMode), nameof(IsToothMode), nameof(ShowInspectorIllustration))]
    private int _modeIndex;

    [ObservableProperty] private bool _showRecorded = true;
    [ObservableProperty] private bool _showPlanned = true;
    [ObservableProperty] private bool _multiSelect;
    [ObservableProperty] private DateTime? _asOf;
    [ObservableProperty] private ConditionOption? _selectedCondition;
    [ObservableProperty] private string _note = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInspectorIllustration))]
    private bool _hasSelection;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInspectorIllustration))]
    private bool _isSingle;

    [ObservableProperty] private string _toothEyebrow = "";
    [ObservableProperty] private string _toothTitle = "";
    [ObservableProperty] private string _toothStatus = "";
    [ObservableProperty] private string _asOfLabel = "Today";
    [ObservableProperty] private string _chartingHint = "";
    [ObservableProperty] private string _summaryTitle = "";
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private string _summaryMeta = "";
    [ObservableProperty] private bool _hasRecords;
    [ObservableProperty] private bool _hasPlanned;
    [ObservableProperty] private bool _hasImages;

    public ExaminationViewModel(AppState state)
    {
        State = state;
        Perio = new PerioViewModel(state);
        Conditions = Enum.GetValues<Condition>().Select(c => new ConditionOption(c, Labels.Of(c), Labels.Describe(c))).ToList();
        state.Changed += OnStateChanged;
        Rebuild();
    }

    public AppState State { get; }
    public PerioViewModel Perio { get; }
    public IReadOnlyList<ConditionOption> Conditions { get; }
    public ObservableCollection<LegendRow> Legend { get; } = new();
    public ObservableCollection<RecordRow> Records { get; } = new();
    public ObservableCollection<PlanRow> Planned { get; } = new();
    public ObservableCollection<ImageRow> Images { get; } = new();

    public bool IsChartTab => TabIndex == 0;
    public bool IsPerioTab => TabIndex == 1;
    public ChartMode ChartMode => ModeIndex == 1 ? ChartMode.Odontogram : ChartMode.Anatomical;
    public bool IsToothMode => ModeIndex == 2;
    /// <summary>The inspector carries its own illustration unless the chart area is already showing the tooth.</summary>
    public bool ShowInspectorIllustration => HasSelection && IsSingle && !IsToothMode;

    private void OnStateChanged(Change what)
    {
        if ((what & Change.Patient) != 0) AsOf = null;
        if ((what & Change.Selection) != 0 && State.SelectedTeeth.Count != 1) AsOf = null;
        Rebuild();
        // The single tooth view always has a tooth to show.
        if (IsToothMode && State.PrimaryTooth is null)
            Avalonia.Threading.Dispatcher.UIThread.Post(EnsureTooth);
    }

    private void EnsureTooth()
    {
        if (!IsToothMode || State.PrimaryTooth is not null) return;
        var pid = State.CurrentPatient.Id;
        State.SelectTooth(Teeth.All.FirstOrDefault(t => !State.StateOf(pid, t).IsSound && !State.StateOf(pid, t).Missing, 16));
    }

    partial void OnMultiSelectChanged(bool value) => State.MultiSelect = value;

    partial void OnModeIndexChanged(int value)
    {
        // The single tooth view needs a tooth: open on the first one with something to see.
        if (value == 2) EnsureTooth();
    }

    partial void OnAsOfChanged(DateTime? value) => Rebuild();
    partial void OnSelectedConditionChanged(ConditionOption? value)
    {
        UpdateHint();
        RecordCommand.NotifyCanExecuteChanged();
    }

    private void Rebuild()
    {
        var pid = State.CurrentPatient.Id;
        var selected = State.SelectedTeeth.ToList();
        HasSelection = selected.Count > 0;
        IsSingle = selected.Count == 1;

        BuildSummary(pid);

        Records.Clear();
        Planned.Clear();
        Images.Clear();
        if (HasSelection)
        {
            if (IsSingle)
            {
                var fdi = selected[0];
                var st = State.StateOf(pid, fdi, AsOf);
                ToothEyebrow = $"TOOTH {fdi}";
                ToothTitle = Teeth.Name(fdi);
                ToothStatus = st.Describe();
                AsOfLabel = AsOf is { } d ? $"As recorded on {d:d MMMM yyyy}" : "As it is today";
            }
            else
            {
                ToothEyebrow = $"{selected.Count} TEETH SELECTED";
                ToothTitle = string.Join(", ", selected.OrderBy(Teeth.Index));
                ToothStatus = "A finding or a proposal applies to all of them.";
                AsOfLabel = "";
            }

            foreach (var r in selected.SelectMany(t => State.RecordsFor(pid, t)).OrderByDescending(r => r.Date).ThenByDescending(r => r.Id))
            {
                var surfaces = r.Surfaces == Surfaces.None ? "" : " · " + Teeth.SurfaceCode(r.Surfaces);
                var prefix = IsSingle ? "" : r.Tooth + " · ";
                var who = State.PractitionerOf(r.PractitionerId);
                var later = AsOf is { } cut && r.Date.Date > cut;
                var captured = r;
                Records.Add(new RecordRow(r, r.Condition, prefix + Labels.Of(r.Condition) + surfaces,
                    $"{r.Date:d MMM yyyy} · {who.Initials} · {(r.IsTreatment ? "treatment" : "finding")}",
                    r.Note, !string.IsNullOrWhiteSpace(r.Note), later ? 0.38 : 1.0,
                    new RelayCommand(() => State.RemoveRecord(captured))));
            }

            foreach (var p in State.ProceduresFor(pid).Where(p => p.Status != ProcedureStatus.Completed && p.Teeth.Any(selected.Contains)))
            {
                var teeth = p.Teeth.Count == 0 ? "" : " · " + string.Join(", ", p.Teeth);
                var when = p.Status == ProcedureStatus.Scheduled && p.Date is { } date ? $"Booked for {date:d MMM}" : "Proposed, not yet booked";
                Planned.Add(new PlanRow(p, Labels.Of(p.Kind) + teeth, $"{when} · {p.Cost:N0} kr", Labels.Of(p.Status), p.Status == ProcedureStatus.Scheduled));
            }

            foreach (var img in State.ImagesFor(pid).Where(i => selected.Any(t => Labels.TeethShown(i.Kind).Contains(t))).Take(6))
            {
                var captured = img;
                Images.Add(new ImageRow(img, ImageSynth.Thumbnail(State, img), Labels.Of(img.Kind), img.Date.ToString("d MMM yyyy"),
                    new RelayCommand(() =>
                    {
                        State.FocusImageId = captured.Id;
                        State.Navigate(Workspace.Imaging);
                        State.Notify(Change.Imaging);
                    })));
            }
        }
        HasRecords = Records.Count > 0;
        HasPlanned = Planned.Count > 0;
        HasImages = Images.Count > 0;
        UpdateHint();
        RecordCommand.NotifyCanExecuteChanged();
        ProposeCommand.NotifyCanExecuteChanged();
    }

    private void BuildSummary(int pid)
    {
        var states = Teeth.All.ToDictionary(t => t, t => State.StateOf(pid, t));
        var present = states.Values.Count(s => !s.Missing || s.Implant);
        var restored = states.Values.Count(s => s.Crown || s.Implant || s.Veneer || s.RootCanal || s.HasSurface(Condition.Composite) || s.HasSurface(Condition.Amalgam) || s.HasSurface(Condition.Sealant));
        var open = states.Values.Count(s => s.HasSurface(Condition.Caries) || s.Fracture);
        SummaryTitle = $"{present} teeth present, {restored} restored";
        var exam = State.ExamsFor(pid).LastOrDefault();
        SummaryText = exam?.Summary ?? "No examination has been recorded yet.";
        SummaryMeta = exam is null ? "" : $"Examined {exam.Date:d MMMM yyyy} by {State.PractitionerOf(exam.PractitionerId).Name}" + (open > 0 ? $" · {open} open finding{(open == 1 ? "" : "s")}" : "");

        Legend.Clear();
        foreach (var c in Enum.GetValues<Condition>())
        {
            var teeth = states.Where(kv => Has(kv.Value, c)).Select(kv => kv.Key).ToList();
            Legend.Add(new LegendRow(c, Labels.Of(c), teeth.Count == 0 ? "" : teeth.Count.ToString(), teeth.Count > 0,
                new RelayCommand(() => State.SetSelection(teeth), () => teeth.Count > 0)));
        }
    }

    private static bool Has(ToothState s, Condition c) => c switch
    {
        Condition.Missing => s.Missing && !s.Implant,
        Condition.Implant => s.Implant,
        Condition.Crown => s.Crown && !s.Implant,
        Condition.RootCanal => s.RootCanal,
        Condition.Veneer => s.Veneer,
        Condition.Fracture => s.Fracture,
        Condition.Watch => s.Watch,
        _ => s.HasSurface(c)
    };

    private void UpdateHint()
    {
        var teeth = State.SelectedTeeth;
        if (teeth.Count == 0) ChartingHint = "Select a tooth on the chart, then choose what to record.";
        else if (SelectedCondition is null) ChartingHint = $"Choose what to record on {Describe(teeth)}.";
        else
        {
            var surfaces = Labels.IsSurfaceBased(SelectedCondition.Condition)
                ? " " + Teeth.SurfaceCode(State.SelectedSurfaces == Surfaces.None ? Surfaces.Occlusal : State.SelectedSurfaces)
                : "";
            ChartingHint = $"{SelectedCondition.Label} on {Describe(teeth)}{surfaces}";
        }
    }

    private static string Describe(IReadOnlyList<int> teeth) =>
        teeth.Count == 1 ? "tooth " + teeth[0] : teeth.Count <= 4 ? "teeth " + string.Join(", ", teeth) : teeth.Count + " teeth";

    private bool CanRecord() => State.SelectedTeeth.Count > 0 && SelectedCondition is not null;

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void Record()
    {
        if (SelectedCondition is null) return;
        AsOf = null;
        State.Record(SelectedCondition.Condition, State.SelectedTeeth.ToList(), State.SelectedSurfaces, Note.Trim());
        Note = "";
    }

    private bool CanPropose(ProcedureKind kind) => State.SelectedTeeth.Count > 0;

    [RelayCommand(CanExecute = nameof(CanPropose))]
    private void Propose(ProcedureKind kind) => State.AddProcedure(kind, State.SelectedTeeth.ToList(), State.SelectedSurfaces);

    [RelayCommand]
    private void ClearSelection() => State.ClearSelection();

    [RelayCommand]
    private void StepTooth(string direction)
    {
        var current = State.PrimaryTooth ?? 18;
        var i = Array.IndexOf(Teeth.All, current);
        var n = Teeth.All.Length;
        State.SelectTooth(Teeth.All[((i + (direction == "next" ? 1 : -1)) % n + n) % n]);
    }

    [RelayCommand]
    private void OpenPlan() => State.Navigate(Workspace.Treatment);
}
