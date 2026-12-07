using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Controls;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

public sealed record PlanKindOption(ProcedureKind Kind, string Label, string Hint);

public sealed record PlanPractitionerOption(int Id, string Name, string Detail);

public sealed record PlanDayOption(DateTime Day, string Weekday, string Date);

public sealed record PlanToothChip(int Fdi, string Name, IRelayCommand Remove);

public sealed record PlanTotalRow(IBrush Brush, bool Dashed, string Label, string Count, string Amount);

/// <summary>One surface of the selected step, as a toggle.</summary>
public partial class PlanSurfaceOption : ObservableObject
{
    private readonly Action<PlanSurfaceOption> _changed;

    [ObservableProperty] private bool _isOn;
    [ObservableProperty] private string _label = "";

    public PlanSurfaceOption(Surfaces surface, Action<PlanSurfaceOption> changed)
    {
        Surface = surface;
        _changed = changed;
    }

    public Surfaces Surface { get; }

    partial void OnIsOnChanged(bool value) => _changed(this);
}

/// <summary>
/// The treatment plan of the patient in focus: the sequence of steps, the editor for the selected step
/// (teeth, cost, appointment, completion, position in the sequence) and the form that adds a step.
/// </summary>
public partial class TreatmentPlanViewModel : ViewModelBase
{
    private Procedure? _selected;
    private bool _loading;
    private bool _addCostEdited;

    // ── Sequence and progress ──
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(NoSelection))]
    private int? _selectedId;

    [ObservableProperty] private string _progressTitle = "";
    [ObservableProperty] private string _progressAmount = "";
    [ObservableProperty] private double _completedShare;
    [ObservableProperty] private double _bookedShare;
    [ObservableProperty] private string _planTitle = "";
    [ObservableProperty] private bool _hasSteps;

    // ── Chart ──
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChartMode))]
    private int _modeIndex;

    [ObservableProperty] private bool _showRecorded = true;
    [ObservableProperty] private bool _showPlanned = true;
    [ObservableProperty] private bool _multiSelect;
    [ObservableProperty] private IReadOnlyList<int>? _highlightTeeth;
    [ObservableProperty] private string _chartHint = "";

    // ── Step editor ──
    [ObservableProperty] private string _stepEyebrow = "";
    [ObservableProperty] private string _stepTitle = "";
    [ObservableProperty] private string _stepStatusLine = "";
    [ObservableProperty] private PlanKindOption? _selectedKind;
    [ObservableProperty] private PlanPractitionerOption? _selectedPractitioner;
    [ObservableProperty] private bool _hasTeeth;
    [ObservableProperty] private string _useChartLabel = "";
    [ObservableProperty] private bool _showSurfaces;
    [ObservableProperty] private string _costText = "";
    [ObservableProperty] private string _typicalCostLabel = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private bool _isProposed;
    [ObservableProperty] private bool _isScheduled;
    [ObservableProperty] private bool _isCompleted;
    [ObservableProperty] private bool _isOpenStep;
    [ObservableProperty] private PlanDayOption? _selectedDay;
    [ObservableProperty] private string _slotHint = "";
    [ObservableProperty] private string _bookedTitle = "";
    [ObservableProperty] private string _bookedDetail = "";
    [ObservableProperty] private string _completedLine = "";
    [ObservableProperty] private string _moveHint = "";

    // ── Add a step ──
    [ObservableProperty] private PlanKindOption? _addKind;
    [ObservableProperty] private string _addCostText = "";
    [ObservableProperty] private string _addNote = "";
    [ObservableProperty] private string _addTeethLabel = "";

    public TreatmentPlanViewModel(AppState state)
    {
        State = state;
        Kinds = Enum.GetValues<ProcedureKind>()
            .Select(k => new PlanKindOption(k, Labels.Of(k), $"Typically {Labels.TypicalMinutes(k)} minutes · {Labels.TypicalCost(k):N0} kr"))
            .ToList();
        SurfaceOptions = Teeth.SurfaceOrder.Select(s => new PlanSurfaceOption(s, OnSurfaceToggled)).ToList();
        _addKind = Kinds.First(k => k.Kind == ProcedureKind.CompositeFilling);
        _multiSelect = state.MultiSelect;
        state.Changed += OnStateChanged;
        Rebuild();
        ResetAddForm();
    }

    public AppState State { get; }
    public IReadOnlyList<PlanKindOption> Kinds { get; }
    public IReadOnlyList<PlanSurfaceOption> SurfaceOptions { get; }
    public ObservableCollection<PlanPractitionerOption> Practitioners { get; } = new();
    public ObservableCollection<PlanToothChip> TeethChips { get; } = new();
    public ObservableCollection<PlanDayOption> Days { get; } = new();
    public ObservableCollection<PlanTotalRow> Totals { get; } = new();

    public bool HasSelection => SelectedId is not null;
    public bool NoSelection => SelectedId is null;
    public ChartMode ChartMode => ModeIndex == 1 ? ChartMode.Odontogram : ChartMode.Anatomical;

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Patient | Change.Data)) != 0)
        {
            SelectedId = null;
            _addCostEdited = false;
            AddNote = "";
        }
        if ((what & (Change.Plan | Change.Chart | Change.Patient | Change.Selection | Change.Schedule | Change.Data)) == 0) return;
        Rebuild();
        if (!_addCostEdited) ResetAddForm();
        else UpdateAddTeeth();
    }

    partial void OnSelectedIdChanged(int? value) => Rebuild();
    partial void OnMultiSelectChanged(bool value) => State.MultiSelect = value;

    /// <summary>The chart's "select several" toggle follows the session while this workspace is open.</summary>
    public void SyncMultiSelect() => MultiSelect = State.MultiSelect;

    // ───────────────────────────── Reading the plan ─────────────────────────────

    private void Rebuild()
    {
        var pid = State.CurrentPatient.Id;
        var steps = PlanSequence.Ordered(State, pid);
        _selected = SelectedId is { } id ? steps.FirstOrDefault(p => p.Id == id) : null;
        if (_selected is null && SelectedId is not null)
        {
            SelectedId = null;
            return;
        }

        var done = steps.Where(p => p.Status == ProcedureStatus.Completed).ToList();
        var booked = steps.Where(p => p.Status == ProcedureStatus.Scheduled).ToList();
        var proposed = steps.Where(p => p.Status == ProcedureStatus.Proposed).ToList();
        var total = steps.Sum(p => p.Cost);
        HasSteps = steps.Count > 0;
        ProgressTitle = steps.Count == 0
            ? "No steps in the plan yet"
            : $"{done.Count} of {steps.Count} step{(steps.Count == 1 ? "" : "s")} completed";
        ProgressAmount = steps.Count == 0 ? "" : $"{done.Sum(p => p.Cost):N0} kr of {total:N0} kr";
        CompletedShare = steps.Count == 0 ? 0 : (double)done.Count / steps.Count;
        BookedShare = steps.Count == 0 ? 0 : (double)booked.Count / steps.Count;
        PlanTitle = steps.Count == 0 ? "Nothing planned" : $"{steps.Count} step{(steps.Count == 1 ? "" : "s")} · {total:N0} kr";

        Totals.Clear();
        Totals.Add(Total(ProcedureStatus.Completed, "Completed", done));
        Totals.Add(Total(ProcedureStatus.Scheduled, "Booked", booked));
        Totals.Add(Total(ProcedureStatus.Proposed, "Proposed, not yet booked", proposed));

        var chart = State.SelectedTeeth.OrderBy(Teeth.Index).ToList();
        ChartHint = chart.Count == 0
            ? "Select teeth on the chart to associate them with a step."
            : (chart.Count == 1 ? "Tooth " : "Teeth ") + string.Join(", ", chart) + " selected on the chart.";

        LoadEditor(steps);
        BookCommand.NotifyCanExecuteChanged();
        UseChartTeethCommand.NotifyCanExecuteChanged();
        MoveCommand.NotifyCanExecuteChanged();
        CompleteCommand.NotifyCanExecuteChanged();
    }

    private static PlanTotalRow Total(ProcedureStatus status, string label, List<Procedure> steps) =>
        new(Palette.Brush(Palette.Of(status)), status == ProcedureStatus.Proposed, label,
            steps.Count == 1 ? "1 step" : steps.Count + " steps", $"{steps.Sum(p => p.Cost):N0} kr");

    private void LoadEditor(List<Procedure> steps)
    {
        var p = _selected;
        var teeth = p?.Teeth.ToList();
        if (!(HighlightTeeth ?? Array.Empty<int>()).SequenceEqual(teeth ?? new List<int>()))
            HighlightTeeth = teeth is { Count: > 0 } ? teeth : null;
        if (p is null) return;

        _loading = true;
        var index = steps.IndexOf(p);
        IsProposed = p.Status == ProcedureStatus.Proposed;
        IsScheduled = p.Status == ProcedureStatus.Scheduled;
        IsCompleted = p.Status == ProcedureStatus.Completed;
        IsOpenStep = !IsCompleted;
        StepEyebrow = $"STEP {index + 1} OF {steps.Count} · {PlanSequence.Stage(p.Status).ToUpperInvariant()}";
        StepTitle = Labels.Of(p.Kind);
        StepStatusLine = PlanSequence.TeethText(p) + $" · {p.Cost:N0} kr";

        SelectedKind = Kinds.First(k => k.Kind == p.Kind);

        var people = State.Data.Practitioners.Select(x => new PlanPractitionerOption(x.Id, x.Name, x.Role + " · " + x.Room)).ToList();
        if (!Practitioners.SequenceEqual(people))
        {
            Practitioners.Clear();
            foreach (var x in people) Practitioners.Add(x);
        }
        SelectedPractitioner = Practitioners.FirstOrDefault(x => x.Id == p.PractitionerId);

        TeethChips.Clear();
        foreach (var t in p.Teeth)
        {
            var fdi = t;
            TeethChips.Add(new PlanToothChip(fdi, Teeth.Name(fdi), new RelayCommand(() => RemoveTooth(fdi), () => _selected is { Status: not ProcedureStatus.Completed })));
        }
        HasTeeth = TeethChips.Count > 0;
        var chart = State.SelectedTeeth.OrderBy(Teeth.Index).ToList();
        UseChartLabel = chart.Count == 0
            ? "Use the teeth selected on the chart"
            : "Use " + (chart.Count == 1 ? "tooth " : "teeth ") + string.Join(", ", chart) + " from the chart";

        ShowSurfaces = Labels.Outcome(p.Kind) is { } outcome && Labels.IsSurfaceBased(outcome);
        var sample = p.Teeth.Count > 0 ? p.Teeth[0] : 16;
        foreach (var s in SurfaceOptions)
        {
            s.Label = Teeth.SurfaceName(s.Surface, sample);
            s.IsOn = p.Surfaces.HasFlag(s.Surface);
        }

        if (!TryParseCost(CostText, out var shown) || Math.Abs(shown - p.Cost) > 0.001)
            CostText = p.Cost.ToString("0", CultureInfo.InvariantCulture);
        TypicalCostLabel = $"Typical {TypicalFor(p.Kind, p.Teeth.Count):N0} kr";
        if (Note != p.Note) Note = p.Note;

        // Arranging the appointment.
        if (IsProposed)
        {
            var previous = SelectedDay?.Day;
            Days.Clear();
            var day = State.Today.AddDays(1);
            while (Days.Count < 10)
            {
                if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                    Days.Add(new PlanDayOption(day, day.ToString("ddd"), day.ToString("d MMM")));
                day = day.AddDays(1);
            }
            SelectedDay = Days.FirstOrDefault(d => d.Day == previous);
        }
        UpdateSlotHint();

        var who = State.PractitionerOf(p.PractitionerId);
        if (IsScheduled)
        {
            var appt = p.AppointmentId is { } aid ? State.Data.Appointments.FirstOrDefault(a => a.Id == aid) : null;
            var start = appt?.Start ?? p.Date ?? State.Today;
            var minutes = appt?.Minutes ?? Labels.TypicalMinutes(p.Kind);
            var room = appt is null ? who : State.PractitionerOf(appt.PractitionerId);
            BookedTitle = start.ToString("dddd d MMMM 'at' HH:mm");
            BookedDetail = $"{minutes} minutes · {room.Name} · {room.Room}";
        }
        CompletedLine = IsCompleted
            ? (p.Date is { } d ? $"Completed on {d:d MMMM yyyy} by {who.Name}." : $"Completed by {who.Name}.") +
              (Labels.Outcome(p.Kind) is not null && p.Teeth.Count > 0 ? " The outcome is recorded on the dental chart." : "")
            : "";

        var proposed = steps.Where(x => x.Status == ProcedureStatus.Proposed).ToList();
        MoveHint = IsProposed
            ? (proposed.Count > 1 ? $"Position {proposed.IndexOf(p) + 1} of {proposed.Count} among the proposed steps." : "The only proposed step.")
            : IsScheduled ? "Booked steps follow the dates of their appointments." : "Completed steps follow the dates they were carried out.";
        _loading = false;
    }

    private static double TypicalFor(ProcedureKind kind, int teeth) =>
        Labels.TypicalCost(kind) * (kind is ProcedureKind.Examination or ProcedureKind.Hygiene or ProcedureKind.Whitening ? 1 : Math.Max(1, teeth));

    private static bool TryParseCost(string? text, out double value)
    {
        var cleaned = new string((text ?? "").Where(c => !char.IsWhiteSpace(c) && c != ',').ToArray());
        return double.TryParse(cleaned, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value >= 0 && value < 1_000_000;
    }

    private void UpdateSlotHint()
    {
        if (_selected is not { Status: ProcedureStatus.Proposed } p)
        {
            SlotHint = "";
            return;
        }
        var minutes = Labels.TypicalMinutes(p.Kind);
        var who = State.PractitionerOf(p.PractitionerId);
        if (SelectedDay is not { } day)
        {
            SlotHint = $"Choose a day. The first free {minutes} minutes with {who.Name} will be reserved.";
            return;
        }
        var slot = State.FirstFreeSlot(p.PractitionerId, day.Day, minutes);
        SlotHint = slot.Date == day.Day.Date
            ? $"First free time with {who.Name}: {slot:HH:mm}, {minutes} minutes, {who.Room}."
            : $"{who.Name} has no free time that day. The first is {slot:ddd d MMM 'at' HH:mm}.";
    }

    // ───────────────────────────── Editing the selected step ─────────────────────────────

    partial void OnSelectedKindChanged(PlanKindOption? value)
    {
        if (_loading || _selected is not { Status: ProcedureStatus.Proposed } p || value is null || value.Kind == p.Kind) return;
        var followedTypical = Math.Abs(p.Cost - TypicalFor(p.Kind, p.Teeth.Count)) < 0.5;
        p.Kind = value.Kind;
        if (followedTypical) p.Cost = TypicalFor(p.Kind, p.Teeth.Count);
        State.PlanChanged();
    }

    partial void OnSelectedPractitionerChanged(PlanPractitionerOption? value)
    {
        if (_loading || _selected is not { Status: ProcedureStatus.Proposed } p || value is null || value.Id == p.PractitionerId) return;
        p.PractitionerId = value.Id;
        State.PlanChanged();
    }

    partial void OnCostTextChanged(string value)
    {
        if (_loading || _selected is not { } p || !TryParseCost(value, out var cost) || Math.Abs(cost - p.Cost) < 0.001) return;
        p.Cost = Math.Round(cost);
        State.PlanChanged();
    }

    partial void OnNoteChanged(string value)
    {
        if (_loading || _selected is not { } p || p.Note == value) return;
        p.Note = value ?? "";
        State.MarkDirty();
    }

    partial void OnSelectedDayChanged(PlanDayOption? value)
    {
        if (_loading) return;
        UpdateSlotHint();
        BookCommand.NotifyCanExecuteChanged();
    }

    private void OnSurfaceToggled(PlanSurfaceOption option)
    {
        if (_loading || _selected is not { Status: not ProcedureStatus.Completed } p) return;
        var set = Surfaces.None;
        foreach (var s in SurfaceOptions)
            if (s.IsOn) set |= s.Surface;
        if (set == p.Surfaces) return;
        p.Surfaces = set;
        State.PlanChanged();
    }

    private void RemoveTooth(int fdi)
    {
        if (_selected is not { Status: not ProcedureStatus.Completed } p || !p.Teeth.Remove(fdi)) return;
        State.PlanChanged();
    }

    private bool CanUseChartTeeth() => _selected is { Status: not ProcedureStatus.Completed } && State.SelectedTeeth.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUseChartTeeth))]
    private void UseChartTeeth()
    {
        if (_selected is not { } p) return;
        var followedTypical = Math.Abs(p.Cost - TypicalFor(p.Kind, p.Teeth.Count)) < 0.5;
        p.Teeth = State.SelectedTeeth.OrderBy(Teeth.Index).ToList();
        if (followedTypical) p.Cost = TypicalFor(p.Kind, p.Teeth.Count);
        State.PlanChanged();
    }

    [RelayCommand]
    private void ResetCost()
    {
        if (_selected is not { } p) return;
        p.Cost = TypicalFor(p.Kind, p.Teeth.Count);
        State.PlanChanged();
    }

    private bool CanBook() => _selected is { Status: ProcedureStatus.Proposed } && SelectedDay is not null;

    [RelayCommand(CanExecute = nameof(CanBook))]
    private void Book()
    {
        if (_selected is { } p && SelectedDay is { } day) State.Schedule(p, day.Day);
    }

    [RelayCommand]
    private void Unbook()
    {
        if (_selected is { Status: ProcedureStatus.Scheduled } p) State.Unschedule(p);
    }

    [RelayCommand]
    private void OpenDiary() => State.Navigate(Workspace.Appointments);

    private bool CanComplete() => _selected is { Status: not ProcedureStatus.Completed };

    [RelayCommand(CanExecute = nameof(CanComplete))]
    private void Complete()
    {
        if (_selected is { } p) State.Complete(p);
    }

    private bool CanMove(string? direction)
    {
        if (_selected is not { Status: ProcedureStatus.Proposed } p) return false;
        var proposed = PlanSequence.Ordered(State, p.PatientId).Where(x => x.Status == ProcedureStatus.Proposed).ToList();
        var i = proposed.IndexOf(p);
        return direction == "later" ? i < proposed.Count - 1 : i > 0;
    }

    /// <summary>Moves the selected proposed step one place earlier or later among the proposed steps.</summary>
    [RelayCommand(CanExecute = nameof(CanMove))]
    private void Move(string? direction)
    {
        if (_selected is not { Status: ProcedureStatus.Proposed } p) return;
        var proposed = PlanSequence.Ordered(State, p.PatientId).Where(x => x.Status == ProcedureStatus.Proposed).ToList();
        var i = proposed.IndexOf(p);
        var j = direction == "later" ? i + 1 : i - 1;
        if (i < 0 || j < 0 || j >= proposed.Count) return;
        var first = proposed.Min(x => x.Order);
        (proposed[i], proposed[j]) = (proposed[j], proposed[i]);
        for (var k = 0; k < proposed.Count; k++) proposed[k].Order = first + k;
        State.PlanChanged();
    }

    [RelayCommand]
    private void Remove()
    {
        if (_selected is not { } p) return;
        SelectedId = null;
        State.RemoveProcedure(p);
    }

    [RelayCommand]
    private void Deselect() => SelectedId = null;

    // ───────────────────────────── Adding a step ─────────────────────────────

    private static bool AppliesToTeeth(ProcedureKind kind) =>
        kind is not (ProcedureKind.Examination or ProcedureKind.Hygiene or ProcedureKind.Whitening);

    partial void OnAddKindChanged(PlanKindOption? value)
    {
        _addCostEdited = false;
        ResetAddForm();
    }

    partial void OnAddCostTextChanged(string value)
    {
        if (!_loading) _addCostEdited = true;
        AddCommand.NotifyCanExecuteChanged();
    }

    private List<int> AddTeeth() =>
        AddKind is { } k && AppliesToTeeth(k.Kind) ? State.SelectedTeeth.OrderBy(Teeth.Index).ToList() : new List<int>();

    private void ResetAddForm()
    {
        if (AddKind is { } k)
        {
            var was = _loading;
            _loading = true;
            AddCostText = TypicalFor(k.Kind, AddTeeth().Count).ToString("0", CultureInfo.InvariantCulture);
            _loading = was;
        }
        UpdateAddTeeth();
    }

    private void UpdateAddTeeth()
    {
        if (AddKind is not { } k) AddTeethLabel = "Choose what the step is.";
        else if (!AppliesToTeeth(k.Kind)) AddTeethLabel = "Applies to the whole mouth; no teeth are associated.";
        else
        {
            var teeth = AddTeeth();
            AddTeethLabel = teeth.Count == 0
                ? "No tooth is selected. Select teeth on the chart to associate them, or add the step and associate them later."
                : (teeth.Count == 1 ? "Tooth " : "Teeth ") + string.Join(", ", teeth) + ", taken from the chart selection.";
        }
        AddCommand.NotifyCanExecuteChanged();
    }

    private bool CanAdd() => AddKind is not null && TryParseCost(AddCostText, out _);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (AddKind is not { } k || !TryParseCost(AddCostText, out var cost)) return;
        var p = State.AddProcedure(k.Kind, AddTeeth(), State.SelectedSurfaces, Math.Round(cost), AddNote.Trim());
        AddNote = "";
        _addCostEdited = false;
        SelectedId = p.Id;
    }
}
