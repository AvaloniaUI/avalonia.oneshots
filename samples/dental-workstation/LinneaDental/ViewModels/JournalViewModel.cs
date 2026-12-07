using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

public enum JournalKind { Examination, Treatment, Imagery, Appointment, Correspondence }

/// <summary>A year heading in the journal's date margin.</summary>
public sealed record JournalYearRow(string Year);

/// <summary>One appointment inside a week's appointment summary.</summary>
public sealed record JournalVisitRow(IBrush Dot, IBrush DotStroke, string Title, string Detail);

public sealed record JournalRecordRow(Condition Condition, string Title, string Meta, string Note, bool HasNote);

public sealed record JournalFact(string Label, string Value);

public sealed record JournalImageRow(Bitmap Thumb, string Title, string Caption, IReadOnlyList<string> Annotations, bool HasAnnotations, IRelayCommand Open);

/// <summary>A filter chip: an entry kind, a practitioner or an appointment type.</summary>
public partial class JournalFilterOption : ObservableObject
{
    private readonly Action _changed;

    [ObservableProperty] private bool _isOn;

    public JournalFilterOption(string key, string label, string count, IBrush? dot, Action changed)
    {
        Key = key;
        Label = label;
        Count = count;
        Dot = dot ?? Brushes.Transparent;
        HasDot = dot is not null;
        _changed = changed;
    }

    public string Key { get; }
    public string Label { get; }
    public string Count { get; }
    public IBrush Dot { get; }
    public bool HasDot { get; }

    partial void OnIsOnChanged(bool value) => _changed();
}

/// <summary>One entry of the clinical journal. Built once per patient; filtering only chooses which are listed.</summary>
public partial class JournalEntry : ObservableObject
{
    private Func<IReadOnlyList<JournalImageRow>>? _imageSource;
    private IReadOnlyList<JournalImageRow>? _images;

    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private double _dateOpacity = 1;
    /// <summary>The entry itself once it has been opened: the detail is only built when it is first needed.</summary>
    [ObservableProperty] private JournalEntry? _detail;

    public JournalEntry()
    {
        Toggle = new RelayCommand(() => IsExpanded = !IsExpanded);
    }

    public string Key { get; init; } = "";
    public JournalKind Kind { get; init; }
    public DateTime Date { get; init; }
    public int Order { get; init; }
    public string Eyebrow { get; init; } = "";
    public string Title { get; init; } = "";
    public string Summary { get; init; } = "";
    public bool HasSummary => Summary.Length > 0;
    public string Initials { get; init; } = "";
    public string Practitioner { get; init; } = "";
    public HashSet<int> PractitionerIds { get; init; } = new();
    public HashSet<int> Teeth { get; init; } = new();
    public AppointmentType? Type { get; init; }
    public bool IsUpcoming { get; init; }
    public IBrush Mark { get; init; } = Brushes.Transparent;
    public IBrush MarkStroke { get; init; } = Brushes.Transparent;

    public string DayMonth => Date.ToString("d MMM");
    public string Weekday => Date.ToString("ddd");

    // ── Shown when the entry is expanded ──
    public string Body { get; init; } = "";
    public bool IsLetter { get; init; }
    /// <summary>The full text is only repeated below the heading when the two-line summary cannot hold it.</summary>
    public bool ShowPlainBody => Body.Length > 0 && !IsLetter && (Summary.Length > 150 || Body.Contains('\n'));
    public string LetterDate => Date.ToString("d MMMM yyyy");
    public IReadOnlyList<JournalFact> Facts { get; init; } = Array.Empty<JournalFact>();
    public bool HasFacts => Facts.Count > 0;
    public IReadOnlyList<JournalRecordRow> Records { get; init; } = Array.Empty<JournalRecordRow>();
    public bool HasRecords => Records.Count > 0;
    public string RecordsHeading { get; init; } = "";
    public IReadOnlyList<JournalVisitRow> Visits { get; init; } = Array.Empty<JournalVisitRow>();
    public bool HasVisits => Visits.Count > 0;
    public bool IsImagery => Kind == JournalKind.Imagery;
    public IRelayCommand Toggle { get; }
    public IRelayCommand? ShowOnChart { get; init; }
    public bool CanShowOnChart => ShowOnChart is not null;
    public IRelayCommand? Link { get; init; }
    public string LinkLabel { get; init; } = "";
    public bool HasLink => Link is not null;
    /// <summary>Everything the entry says, lower-cased, for the search field.</summary>
    public string Search { get; set; } = "";

    public Func<IReadOnlyList<JournalImageRow>>? ImageSource
    {
        init => _imageSource = value;
    }

    /// <summary>Thumbnails are rendered the first time the entry is opened.</summary>
    public IReadOnlyList<JournalImageRow> Images => _images ??= _imageSource?.Invoke() ?? Array.Empty<JournalImageRow>();

    partial void OnIsExpandedChanged(bool value)
    {
        if (value && Detail is null) Detail = this;
    }
}

/// <summary>
/// The clinical journal of the patient in focus: examination notes, treatment records, annotated imagery,
/// appointment summaries and correspondence in one chronology, newest first, with search and filters.
/// </summary>
public partial class JournalViewModel : ViewModelBase
{
    private const string NoteSubject = "Note to file";

    /// <summary>An appointment of the patient, with what the filters need to know about it.</summary>
    private sealed record Visit(Appointment A, Practitioner Who, HashSet<int> Teeth, List<Procedure> Steps, bool Upcoming, string Search);

    private List<JournalEntry> _all = new();
    private List<Visit> _visits = new();
    private Dictionary<string, JournalEntry> _summaries = new();
    private int _patientId = -1;
    private bool _stale = true;
    private bool _active;
    private bool _refilter;
    private bool _adding;
    private bool _settingFilters;

    [ObservableProperty] private string _query = "";
    [ObservableProperty] private IReadOnlyList<object> _rows = Array.Empty<object>();
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _emptyText = "";
    [ObservableProperty] private string _toothTitle = "All teeth";
    [ObservableProperty] private string _toothDetail = "";
    [ObservableProperty] private bool _hasToothFilter;
    [ObservableProperty] private bool _hasFilters;
    [ObservableProperty] private string _filterLabel = "Filters";
    [ObservableProperty] private bool _filtersOpen;
    [ObservableProperty] private bool _isComposing;
    [ObservableProperty] private string _noteDraft = "";

    public JournalViewModel(AppState state)
    {
        State = state;
        state.Changed += OnStateChanged;
    }

    public AppState State { get; }
    public ObservableCollection<JournalFilterOption> KindOptions { get; } = new();
    public ObservableCollection<JournalFilterOption> PractitionerOptions { get; } = new();
    public ObservableCollection<JournalFilterOption> TypeOptions { get; } = new();

    /// <summary>The view calls this as it is shown and hidden; the journal is only rebuilt while it is on screen.</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (!active) return;
        if (_stale || _patientId != State.CurrentPatient.Id) Rebuild();
        else if (_refilter) ApplyFilters();
    }

    private void OnStateChanged(Change what)
    {
        if ((what & (Change.Patient | Change.Data)) != 0 && !_adding)
        {
            _stale = true;
            _patientId = -1;
        }
        else if ((what & (Change.Chart | Change.Plan | Change.Schedule | Change.Imaging | Change.Perio | Change.Data)) != 0)
            _stale = true;
        if ((what & Change.Selection) != 0) _refilter = true;
        if (!_active) return;
        if (_stale) Rebuild();
        else if (_refilter) ApplyFilters();
    }

    partial void OnQueryChanged(string value)
    {
        if (!_settingFilters) ApplyFilters();
    }

    private void OnFilterToggled()
    {
        if (!_settingFilters) ApplyFilters();
    }

    // ───────────────────────────── Building the entries ─────────────────────────────

    private void Rebuild()
    {
        _stale = false;
        var patient = State.CurrentPatient;
        var samePatient = patient.Id == _patientId;
        var expanded = samePatient ? _all.Where(e => e.IsExpanded).Select(e => e.Key).ToHashSet() : new HashSet<string>();
        if (!samePatient) _summaries.Clear();
        _patientId = patient.Id;

        var entries = new List<JournalEntry>();
        AddExaminations(entries, patient);
        AddTreatment(entries, patient);
        AddImagery(entries, patient);
        AddCorrespondence(entries, patient);
        BuildVisits(patient);
        foreach (var e in entries)
        {
            if (expanded.Contains(e.Key)) e.IsExpanded = true;
            FinishSearchText(e);
        }
        _all = entries.OrderByDescending(e => e.Date.Date).ThenBy(e => e.Order).ThenByDescending(e => e.Date).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();

        _settingFilters = true;
        if (!samePatient)
        {
            Query = "";
            IsComposing = false;
            NoteDraft = "";
        }
        BuildOptions(samePatient);
        _settingFilters = false;
        ApplyFilters();
    }

    private IBrush MarkOf(JournalKind kind) => kind switch
    {
        JournalKind.Examination => Palette.SageDeepBrush,
        JournalKind.Treatment => Palette.ForestBrush,
        JournalKind.Imagery => Palette.Brush(Color.Parse("#7F97B2")),
        JournalKind.Correspondence => Palette.Brush(Color.Parse("#C4AE5E")),
        _ => Palette.SageStrongBrush
    };

    private static string Initials(IEnumerable<Practitioner> people) => string.Join(" · ", people.Select(p => p.Initials).Distinct());

    private IRelayCommand ChartLink(IEnumerable<int> teeth)
    {
        var list = teeth.OrderBy(Teeth.Index).ToList();
        return new RelayCommand(() =>
        {
            State.SetSelection(list);
            State.Navigate(Workspace.Examination);
        });
    }

    private static string TeethList(IEnumerable<int> teeth)
    {
        var list = teeth.Distinct().OrderBy(Teeth.Index).ToList();
        return list.Count switch
        {
            0 => "",
            1 => "tooth " + list[0],
            <= 6 => "teeth " + string.Join(", ", list),
            _ => list.Count + " teeth"
        };
    }

    private JournalRecordRow RecordRow(ToothRecord r)
    {
        var surfaces = r.Surfaces == Surfaces.None ? "" : " " + Teeth.SurfaceCode(r.Surfaces);
        return new JournalRecordRow(r.Condition, r.Tooth + " · " + Labels.Of(r.Condition) + surfaces,
            Teeth.Name(r.Tooth) + " · " + State.PractitionerOf(r.PractitionerId).Initials, r.Note, !string.IsNullOrWhiteSpace(r.Note));
    }

    private static string PerioLine(PerioRecord perio)
    {
        if (perio.Depths.Length < PerioRecord.Sites) return "";
        var sites = 0;
        var sum = 0;
        var deep = 0;
        var bleeding = 0;
        for (var i = 0; i < PerioRecord.Sites; i++)
        {
            var mm = perio.Depths[i] - '0';
            if (mm <= 0) continue;
            sites++;
            sum += mm;
            if (mm >= 4) deep++;
            if (i < perio.Bleeding.Length && perio.Bleeding[i] == '1') bleeding++;
        }
        if (sites == 0) return "";
        return $"{sites} sites charted · mean probing depth {(double)sum / sites:0.0} mm · {deep} at 4 mm or more · bleeding recorded at {bleeding}";
    }

    private void AddExaminations(List<JournalEntry> entries, Patient patient)
    {
        var findings = State.RecordsFor(patient.Id).Where(r => !r.IsTreatment).GroupBy(r => r.Date.Date).ToDictionary(g => g.Key, g => g.OrderBy(r => Teeth.Index(r.Tooth)).ToList());
        var examDates = new HashSet<DateTime>();
        foreach (var exam in State.ExamsFor(patient.Id))
        {
            examDates.Add(exam.Date.Date);
            var who = State.PractitionerOf(exam.PractitionerId);
            var recs = findings.TryGetValue(exam.Date.Date, out var list) ? list : new List<ToothRecord>();
            var stop = exam.Summary.IndexOf(". ", StringComparison.Ordinal);
            var title = stop > 0 ? exam.Summary[..stop] : exam.Summary.TrimEnd('.');
            var rest = stop > 0 ? exam.Summary[(stop + 2)..] : "";
            var facts = new List<JournalFact> { new("Examined by", who.Name + ", " + who.Role.ToLowerInvariant()) };
            var perio = PerioLine(exam.Perio);
            if (perio.Length > 0) facts.Add(new JournalFact("Periodontal record", perio));
            var teeth = recs.Select(r => r.Tooth).ToHashSet();
            entries.Add(new JournalEntry
            {
                Key = "exam:" + exam.Id, Kind = JournalKind.Examination, Date = exam.Date, Order = 0,
                Eyebrow = "EXAMINATION NOTE", Title = title, Summary = rest,
                Initials = who.Initials, Practitioner = who.Name, PractitionerIds = { who.Id }, Teeth = teeth,
                Type = AppointmentType.Examination, Mark = MarkOf(JournalKind.Examination),
                Body = exam.Summary, Facts = facts,
                Records = recs.Select(RecordRow).ToList(),
                RecordsHeading = recs.Count == 1 ? "ONE ENTRY CHARTED AT THIS EXAMINATION" : recs.Count + " ENTRIES CHARTED AT THIS EXAMINATION",
                ShowOnChart = teeth.Count > 0 ? ChartLink(teeth) : null
            });
        }

        // Findings charted between examinations stand as entries of their own.
        foreach (var (date, recs) in findings.Where(kv => !examDates.Contains(kv.Key)))
        {
            var people = recs.Select(r => State.PractitionerOf(r.PractitionerId)).DistinctBy(p => p.Id).ToList();
            var teeth = recs.Select(r => r.Tooth).ToHashSet();
            entries.Add(new JournalEntry
            {
                Key = "find:" + date.ToString("yyyyMMdd"), Kind = JournalKind.Examination, Date = date, Order = 1,
                Eyebrow = "FINDING", Title = Phrase(recs), Summary = string.Join(" ", recs.Select(r => r.Note).Where(n => n.Length > 0).Distinct()),
                Initials = Initials(people), Practitioner = string.Join(", ", people.Select(p => p.Name)), PractitionerIds = people.Select(p => p.Id).ToHashSet(),
                Teeth = teeth, Mark = MarkOf(JournalKind.Examination),
                Records = recs.Select(RecordRow).ToList(), RecordsHeading = "CHARTED",
                ShowOnChart = ChartLink(teeth)
            });
        }
    }

    /// <summary>For example "Composite on 36 and crown on 46".</summary>
    private static string Phrase(List<ToothRecord> recs)
    {
        var parts = recs.GroupBy(r => r.Condition)
            .Select(g => Labels.Of(g.Key) + " on " + string.Join(", ", g.Select(r => r.Tooth).Distinct().OrderBy(Teeth.Index)))
            .ToList();
        if (parts.Count == 0) return "";
        var text = parts[0] + string.Concat(parts.Skip(1).Select((p, i) => (i == parts.Count - 2 ? " and " : ", ") + char.ToLowerInvariant(p[0]) + p[1..]));
        return text;
    }

    private void AddTreatment(List<JournalEntry> entries, Patient patient)
    {
        var completed = State.ProceduresFor(patient.Id).Where(p => p.Status == ProcedureStatus.Completed && p.Date is not null).ToList();
        foreach (var group in State.RecordsFor(patient.Id).Where(r => r.IsTreatment).GroupBy(r => r.Date.Date))
        {
            var recs = group.OrderBy(r => Teeth.Index(r.Tooth)).ToList();
            var people = recs.Select(r => State.PractitionerOf(r.PractitionerId)).DistinctBy(p => p.Id).ToList();
            var teeth = recs.Select(r => r.Tooth).ToHashSet();
            var facts = new List<JournalFact> { new("Carried out by", string.Join(", ", people.Select(p => p.Name))) };
            var steps = completed.Where(p => p.Date!.Value.Date == group.Key && p.Teeth.Any(teeth.Contains)).ToList();
            if (steps.Count > 0)
                facts.Add(new JournalFact("Plan", string.Join(", ", steps.Select(p => Labels.Of(p.Kind)).Distinct()) + $" · fee recorded {steps.Sum(p => p.Cost):N0} kr"));
            entries.Add(new JournalEntry
            {
                Key = "treat:" + group.Key.ToString("yyyyMMdd"), Kind = JournalKind.Treatment, Date = group.Key, Order = 2,
                Eyebrow = "TREATMENT RECORD", Title = Phrase(recs), Summary = string.Join(" ", recs.Select(r => r.Note).Where(n => n.Length > 0).Distinct()),
                Initials = Initials(people), Practitioner = string.Join(", ", people.Select(p => p.Name)), PractitionerIds = people.Select(p => p.Id).ToHashSet(),
                Teeth = teeth, Mark = MarkOf(JournalKind.Treatment), Facts = facts,
                Records = recs.Select(RecordRow).ToList(), RecordsHeading = recs.Count == 1 ? "TOOTH RECORD" : "TOOTH RECORDS",
                ShowOnChart = ChartLink(teeth)
            });
        }
    }

    private static readonly string[] NumberWords = { "No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve" };

    private static string Count(int n, string singular, string plural) =>
        (n < NumberWords.Length ? NumberWords[n] : n.ToString()) + " " + (n == 1 ? singular : plural);

    private void AddImagery(List<JournalEntry> entries, Patient patient)
    {
        var exams = State.ExamsFor(patient.Id).ToList();
        foreach (var group in State.ImagesFor(patient.Id).GroupBy(i => i.Date.Date))
        {
            var images = group.OrderBy(i => i.Kind).ToList();
            var exam = exams.FirstOrDefault(e => e.Date.Date == group.Key);
            var who = State.PractitionerOf(exam?.PractitionerId ?? patient.PractitionerId);
            var radiographs = images.Count(i => Labels.IsRadiograph(i.Kind));
            var photographs = images.Count - radiographs;
            var title = images.Count == 1
                ? Labels.Of(images[0].Kind)
                : radiographs > 0 && photographs > 0
                    ? Count(radiographs, "radiograph", "radiographs") + " and " + Count(photographs, "photograph", "photographs").ToLowerInvariant()
                    : radiographs > 0 ? Count(radiographs, "radiograph", "radiographs") : Count(photographs, "photograph", "photographs");
            var notes = images.Sum(i => i.Annotations.Count);
            var summary = string.Join(" · ", images.Select(i => i.Caption).Where(c => c.Length > 0).Distinct());
            var teeth = images.SelectMany(i => Labels.TeethShown(i.Kind)).ToHashSet();
            var captured = images;
            entries.Add(new JournalEntry
            {
                Key = "img:" + group.Key.ToString("yyyyMMdd"), Kind = JournalKind.Imagery, Date = group.Key, Order = 3,
                Eyebrow = notes > 0 ? "ANNOTATED IMAGERY · " + (notes == 1 ? "1 ANNOTATION" : notes + " ANNOTATIONS") : "IMAGERY",
                Title = title, Summary = summary,
                Initials = who.Initials, Practitioner = who.Name, PractitionerIds = { who.Id }, Teeth = teeth,
                Mark = MarkOf(JournalKind.Imagery),
                ImageSource = () => captured.Select(ImageRow).ToList(),
                Search = string.Join(" ", images.SelectMany(i => i.Annotations.Select(a => a.Text).Prepend(Labels.Of(i.Kind))))
            });
        }
    }

    private JournalImageRow ImageRow(ImageAsset image)
    {
        var notes = image.Annotations
            .Select(a => (a.Kind switch { AnnotationKind.Measure => "Measurement", AnnotationKind.Note => "Note", _ => "Marker" }) + (a.Text.Length > 0 ? " · " + a.Text : ""))
            .ToList();
        return new JournalImageRow(ImageSynth.Thumbnail(State, image), Labels.Of(image.Kind), image.Caption, notes, notes.Count > 0,
            new RelayCommand(() =>
            {
                State.FocusImageId = image.Id;
                State.Navigate(Workspace.Imaging);
                State.Notify(Change.Imaging);
            }));
    }

    private void BuildVisits(Patient patient)
    {
        var linked = State.ProceduresFor(patient.Id).Where(p => p.AppointmentId is not null).ToLookup(p => p.AppointmentId!.Value);
        _visits = new List<Visit>();
        foreach (var a in State.AppointmentsFor(patient.Id))
        {
            var who = State.PractitionerOf(a.PractitionerId);
            var upcoming = a.Start >= State.Today && a.Status is not (AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow);
            var steps = linked[a.Id].ToList();
            var teeth = steps.SelectMany(p => p.Teeth).ToHashSet();
            var search = string.Join(" ", "appointment", upcoming ? "forthcoming" : "", Labels.Of(a.Type), a.Note, who.Name, who.Room, Labels.Of(a.Status),
                a.Start.ToString("d MMMM yyyy dddd HH:mm"), string.Join(" ", teeth.Select(t => "tooth " + t))).ToLowerInvariant();
            _visits.Add(new Visit(a, who, teeth, steps, upcoming, search));
        }
    }

    private static DateTime WeekOf(DateTime day)
    {
        var d = day.Date;
        return d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    }

    /// <summary>
    /// Appointments are summarised week by week: a single appointment stands as its own entry, several in
    /// one week share an entry that lists them. Only the appointments that pass the filters take part.
    /// </summary>
    private List<JournalEntry> SummariseVisits(List<Visit> visits)
    {
        var result = new List<JournalEntry>();
        var previous = _summaries;
        _summaries = new Dictionary<string, JournalEntry>();
        foreach (var group in visits.GroupBy(v => (Week: WeekOf(v.A.Start), v.Upcoming)))
        {
            var list = group.OrderByDescending(v => v.A.Start).ToList();
            var upcoming = group.Key.Upcoming;
            var people = list.Select(v => v.Who).DistinctBy(p => p.Id).ToList();
            var teeth = list.SelectMany(v => v.Teeth).ToHashSet();
            var key = $"week:{group.Key.Week:yyyyMMdd}:{(upcoming ? "ahead" : "past")}:{string.Join(",", list.Select(v => v.A.Id))}";
            JournalEntry entry;
            if (list.Count == 1)
            {
                var v = list[0];
                var a = v.A;
                var colour = Palette.Of(a.Type);
                var facts = new List<JournalFact>
                {
                    new("Time", $"{a.Start:dddd d MMMM yyyy}, {a.Start:HH:mm} to {a.End:HH:mm} ({a.Minutes} minutes)"),
                    new("With", v.Who.Name + ", " + v.Who.Role.ToLowerInvariant()),
                    new("Room", v.Who.Room),
                    new("Type", Labels.Of(a.Type) + " · shown in " + Palette.BotanicalName(a.Type).ToLowerInvariant() + " in the diary"),
                    new("Status", upcoming ? Labels.Of(a.Status) + " · still to come" : Labels.Of(a.Status))
                };
                if (a.Note.Length > 0) facts.Add(new JournalFact("Note", a.Note));
                if (v.Steps.Count > 0) facts.Add(new JournalFact("Plan", string.Join(", ", v.Steps.Select(p => Labels.Of(p.Kind) + (p.Teeth.Count > 0 ? " " + string.Join(", ", p.Teeth) : "")))));
                entry = new JournalEntry
                {
                    Key = key, Kind = JournalKind.Appointment, Date = a.Start, Order = 5,
                    Eyebrow = (upcoming ? "FORTHCOMING APPOINTMENT · " : "APPOINTMENT · ") + Labels.Of(a.Type).ToUpperInvariant(),
                    Title = a.Note.Length > 0 ? a.Note : Labels.Of(a.Type),
                    Summary = $"{a.Start:HH:mm} to {a.End:HH:mm} · {v.Who.Name} · {v.Who.Room} · {Labels.Of(a.Status)}",
                    Initials = v.Who.Initials, Practitioner = v.Who.Name, PractitionerIds = { v.Who.Id }, Teeth = teeth,
                    Type = a.Type, IsUpcoming = upcoming,
                    Mark = upcoming ? Palette.PorcelainBrush : Palette.Brush(colour),
                    MarkStroke = upcoming ? Palette.CopperBrush : Palette.Brush(colour),
                    Facts = facts,
                    Link = new RelayCommand(() => State.Navigate(Workspace.Appointments)), LinkLabel = "Open the diary",
                    ShowOnChart = teeth.Count > 0 ? ChartLink(teeth) : null
                };
            }
            else
            {
                var statuses = list.GroupBy(v => v.A.Status).OrderByDescending(g => g.Count())
                    .Select(g => g.Count() == list.Count ? "all " + Labels.Of(g.Key).ToLowerInvariant() : g.Count() + " " + Labels.Of(g.Key).ToLowerInvariant());
                var what = list.AsEnumerable().Reverse().GroupBy(v => v.A.Note.Length > 0 ? v.A.Note : Labels.Of(v.A.Type))
                    .Select(g => g.Count() > 1 ? $"{g.Key} ({g.Count()})" : g.Key);
                entry = new JournalEntry
                {
                    Key = key, Kind = JournalKind.Appointment, Date = list[0].A.Start, Order = 5,
                    Eyebrow = (upcoming ? "FORTHCOMING · WEEK OF " : "APPOINTMENTS · WEEK OF ") + group.Key.Week.ToString("d MMMM").ToUpperInvariant(),
                    Title = Count(list.Count, "visit", "visits") + (upcoming ? " booked" : " to the practice"),
                    Summary = string.Join(" · ", what) + " · " + string.Join(", ", statuses),
                    Initials = Initials(people), Practitioner = string.Join(", ", people.Select(p => p.Name)), PractitionerIds = people.Select(p => p.Id).ToHashSet(),
                    Teeth = teeth, IsUpcoming = upcoming,
                    Mark = upcoming ? Palette.PorcelainBrush : Palette.SageStrongBrush,
                    MarkStroke = upcoming ? Palette.CopperBrush : Palette.SageStrongBrush,
                    Visits = list.AsEnumerable().Reverse().Select(v => new JournalVisitRow(
                        v.Upcoming ? Palette.PorcelainBrush : Palette.Brush(Palette.Of(v.A.Type)), Palette.Brush(Palette.Of(v.A.Type)),
                        $"{v.A.Start:ddd d MMM} · {v.A.Start:HH:mm} · {(v.A.Note.Length > 0 ? v.A.Note : Labels.Of(v.A.Type))}",
                        $"{Labels.Of(v.A.Type)} · {v.A.Minutes} minutes · {v.Who.Name} · {v.Who.Room} · {Labels.Of(v.A.Status)}")).ToList(),
                    Link = new RelayCommand(() => State.Navigate(Workspace.Appointments)), LinkLabel = "Open the diary",
                    ShowOnChart = teeth.Count > 0 ? ChartLink(teeth) : null
                };
            }
            if (previous.TryGetValue(key, out var before) && before.IsExpanded) entry.IsExpanded = true;
            _summaries[key] = entry;
            result.Add(entry);
        }
        return result;
    }

    private void AddCorrespondence(List<JournalEntry> entries, Patient patient)
    {
        foreach (var letter in State.LettersFor(patient.Id))
        {
            var who = State.PractitionerOf(letter.PractitionerId);
            var note = letter.Subject == NoteSubject;
            var paragraphs = letter.Body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
            var summary = note || paragraphs.Length < 2 ? letter.Body : paragraphs[1];
            entries.Add(new JournalEntry
            {
                Key = "letter:" + letter.Id, Kind = JournalKind.Correspondence, Date = letter.Date, Order = 4,
                Eyebrow = "CORRESPONDENCE · " + (note ? "NOTE TO FILE" : Labels.Of(letter.Kind).ToUpperInvariant()),
                Title = letter.Subject, Summary = summary.Replace('\n', ' '),
                Initials = who.Initials, Practitioner = who.Name, PractitionerIds = { who.Id },
                Mark = MarkOf(JournalKind.Correspondence),
                Body = letter.Body, IsLetter = !note,
                Facts = new List<JournalFact> { new(note ? "Written by" : "Sent by", who.Name + ", " + who.Role.ToLowerInvariant()) }
            });
        }
    }

    private static void FinishSearchText(JournalEntry e)
    {
        var sb = new StringBuilder(e.Search);
        sb.Append(' ').Append(e.Eyebrow).Append(' ').Append(e.Title).Append(' ').Append(e.Summary).Append(' ').Append(e.Body)
            .Append(' ').Append(e.Practitioner).Append(' ').Append(e.Date.ToString("d MMMM yyyy dddd"));
        foreach (var f in e.Facts) sb.Append(' ').Append(f.Value);
        foreach (var r in e.Records) sb.Append(' ').Append(r.Title).Append(' ').Append(r.Meta).Append(' ').Append(r.Note);
        foreach (var t in e.Teeth.Count <= 12 ? e.Teeth : Enumerable.Empty<int>()) sb.Append(" tooth ").Append(t);
        e.Search = sb.ToString().ToLowerInvariant();
    }

    // ───────────────────────────── Filters ─────────────────────────────

    private void BuildOptions(bool keep)
    {
        static HashSet<string> On(IEnumerable<JournalFilterOption> options) => options.Where(o => o.IsOn).Select(o => o.Key).ToHashSet();
        var kinds = keep ? On(KindOptions) : new HashSet<string>();
        var people = keep ? On(PractitionerOptions) : new HashSet<string>();
        var types = keep ? On(TypeOptions) : new HashSet<string>();

        KindOptions.Clear();
        foreach (var (kind, label) in new[]
                 {
                     (JournalKind.Examination, "Examination notes"), (JournalKind.Treatment, "Treatment"), (JournalKind.Imagery, "Imagery"),
                     (JournalKind.Appointment, "Appointments"), (JournalKind.Correspondence, "Correspondence")
                 })
        {
            var n = kind == JournalKind.Appointment ? _visits.Count : _all.Count(e => e.Kind == kind);
            KindOptions.Add(new JournalFilterOption(kind.ToString(), label, n.ToString(), kind == JournalKind.Appointment ? null : MarkOf(kind), OnFilterToggled)
                { IsOn = kinds.Contains(kind.ToString()) });
        }

        PractitionerOptions.Clear();
        foreach (var p in State.Data.Practitioners)
        {
            var n = _all.Count(e => e.PractitionerIds.Contains(p.Id)) + _visits.Count(v => v.Who.Id == p.Id);
            if (n == 0) continue;
            PractitionerOptions.Add(new JournalFilterOption(p.Id.ToString(), p.Name, n.ToString(), null, OnFilterToggled) { IsOn = people.Contains(p.Id.ToString()) });
        }

        TypeOptions.Clear();
        foreach (var t in Enum.GetValues<AppointmentType>())
        {
            var n = _all.Count(e => e.Type == t) + _visits.Count(v => v.A.Type == t);
            if (n == 0) continue;
            TypeOptions.Add(new JournalFilterOption(t.ToString(), Labels.Of(t), n.ToString(), Palette.Brush(Palette.Of(t)), OnFilterToggled) { IsOn = types.Contains(t.ToString()) });
        }
    }

    private void ApplyFilters()
    {
        _refilter = false;
        var terms = Query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var teeth = State.SelectedTeeth.ToList();
        var kinds = KindOptions.Where(o => o.IsOn).Select(o => o.Key).ToHashSet();
        var people = PractitionerOptions.Where(o => o.IsOn).Select(o => int.Parse(o.Key)).ToHashSet();
        var types = TypeOptions.Where(o => o.IsOn).Select(o => o.Key).ToHashSet();

        bool Match(JournalEntry e) =>
            (kinds.Count == 0 || kinds.Contains(e.Kind.ToString())) &&
            (people.Count == 0 || e.PractitionerIds.Overlaps(people)) &&
            (types.Count == 0 || (e.Type is { } t && types.Contains(t.ToString()))) &&
            (teeth.Count == 0 || e.Teeth.Overlaps(teeth)) &&
            terms.All(e.Search.Contains);

        bool MatchVisit(Visit v) =>
            (kinds.Count == 0 || kinds.Contains(nameof(JournalKind.Appointment))) &&
            (people.Count == 0 || people.Contains(v.Who.Id)) &&
            (types.Count == 0 || types.Contains(v.A.Type.ToString())) &&
            (teeth.Count == 0 || v.Teeth.Overlaps(teeth)) &&
            terms.All(v.Search.Contains);

        var listed = _all.Where(Match)
            .Concat(SummariseVisits(_visits.Where(MatchVisit).ToList()))
            .OrderByDescending(e => e.Date.Date).ThenBy(e => e.Order).ThenByDescending(e => e.Date).ThenBy(e => e.Key, StringComparer.Ordinal)
            .ToList();

        var rows = new List<object>(listed.Count + 6);
        var year = -1;
        DateTime? day = null;
        foreach (var e in listed)
        {
            if (e.Date.Year != year)
            {
                year = e.Date.Year;
                rows.Add(new JournalYearRow(year.ToString()));
                day = null;
            }
            e.DateOpacity = day == e.Date.Date ? 0 : 1;
            day = e.Date.Date;
            rows.Add(e);
        }
        Rows = rows;

        var filtered = kinds.Count + people.Count + types.Count + teeth.Count + terms.Length > 0;
        CountText = (listed.Count == 1 ? "1 entry" : listed.Count + " entries") + (filtered ? " match" + (listed.Count == 1 ? "es" : "") : "");
        IsEmpty = listed.Count == 0;

        HasToothFilter = teeth.Count > 0;
        var ordered = teeth.OrderBy(Teeth.Index).ToList();
        ToothTitle = ordered.Count switch
        {
            0 => "All teeth",
            1 => "Tooth " + ordered[0],
            <= 5 => "Teeth " + string.Join(", ", ordered),
            _ => ordered.Count + " teeth"
        };
        ToothDetail = ordered.Count switch
        {
            0 => "Choose a tooth to read only what concerns it. The filter follows the tooth selected elsewhere in the record.",
            1 => Teeth.Name(ordered[0]) + ". Entries that concern this tooth.",
            _ => "Entries that concern any of these teeth."
        };

        var active = kinds.Count + people.Count + types.Count + (teeth.Count > 0 ? 1 : 0);
        HasFilters = active > 0 || terms.Length > 0;
        FilterLabel = active == 0 ? "Filters" : $"Filters · {active}";
        EmptyText = _all.Count + _visits.Count == 0 ? "Nothing has been written in this journal yet." : "No entry matches the search and the filters.";
        ClearFiltersCommand.NotifyCanExecuteChanged();
    }

    // ───────────────────────────── Commands ─────────────────────────────

    [RelayCommand]
    private void ToggleFilters() => FiltersOpen = !FiltersOpen;

    [RelayCommand]
    private void ClearTooth() => State.ClearSelection();

    private bool CanClearFilters() => HasFilters;

    [RelayCommand(CanExecute = nameof(CanClearFilters))]
    private void ClearFilters()
    {
        _settingFilters = true;
        Query = "";
        foreach (var o in KindOptions.Concat(PractitionerOptions).Concat(TypeOptions)) o.IsOn = false;
        _settingFilters = false;
        if (State.SelectedTeeth.Count > 0) State.ClearSelection();
        else ApplyFilters();
    }

    [RelayCommand]
    private void ExpandAll()
    {
        foreach (var e in Rows.OfType<JournalEntry>()) e.IsExpanded = true;
    }

    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var e in _all.Concat(_summaries.Values)) e.IsExpanded = false;
    }

    [RelayCommand]
    private void Compose() => IsComposing = !IsComposing;

    private bool CanAddNote() => !string.IsNullOrWhiteSpace(NoteDraft);

    partial void OnNoteDraftChanged(string value) => AddNoteCommand.NotifyCanExecuteChanged();

    /// <summary>Files a short note dated today. It is kept with the correspondence as a note to file.</summary>
    [RelayCommand(CanExecute = nameof(CanAddNote))]
    private void AddNote()
    {
        var text = NoteDraft.Trim();
        if (text.Length == 0) return;
        var patient = State.CurrentPatient;
        var letter = new Letter
        {
            Id = State.NewId(), PatientId = patient.Id, Kind = LetterKind.Aftercare, Date = State.Today,
            PractitionerId = patient.PractitionerId, Subject = NoteSubject, Body = text
        };
        State.Data.Letters.Add(letter);
        NoteDraft = "";
        IsComposing = false;
        _adding = true;
        try
        {
            State.Notify(Change.Data);
        }
        finally
        {
            _adding = false;
        }
        State.MarkDirty();
        if (_stale) Rebuild();

        var key = "letter:" + letter.Id;
        var added = _all.FirstOrDefault(e => e.Key == key);
        if (added is null) return;
        added.IsExpanded = true;
        // Make sure the new note is on the page even if the filters would have hidden it.
        if (!Rows.Contains(added)) ClearFilters();
    }
}
