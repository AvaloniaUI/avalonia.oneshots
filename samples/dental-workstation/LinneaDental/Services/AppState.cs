using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Threading;
using LinneaDental.Models;

namespace LinneaDental.Services;

/// <summary>Where the clinic snapshot is kept between sessions. Each head supplies its own.</summary>
public interface IStateStore
{
    string? Load();
    void Save(string json);
    void Clear();
}

public static class StateStoreProvider
{
    /// <summary>Set by the platform head before the app starts. Null means changes live for the session only.</summary>
    public static IStateStore? Current { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ClinicData))]
internal partial class ClinicJsonContext : JsonSerializerContext
{
}

[Flags]
public enum Change
{
    None = 0,
    Patient = 1,
    Selection = 2,
    Chart = 4,
    Plan = 8,
    Schedule = 16,
    Imaging = 32,
    Perio = 64,
    /// <summary>Everything was replaced (demo data reset).</summary>
    Data = 128,
    All = 255
}

public enum Workspace { Patients, Examination, Appointments, Treatment, Imaging, Practice }

/// <summary>
/// The session: the clinic data, the patient in focus, the tooth selection, and every mutation.
/// All workspaces read and write through this object, which is what keeps the chart, the journal,
/// the plan and the calendar in step with each other.
/// </summary>
public sealed class AppState
{
    public const int DataVersion = 4;

    private readonly Dictionary<int, List<ToothRecord>> _recordsByPatient = new();
    private readonly Dictionary<(int patient, int tooth), ToothState> _stateCache = new();
    private readonly DispatcherTimer _saveTimer;
    private Patient _currentPatient = null!;

    public AppState()
    {
        Today = DateTime.Today;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };
        Data = LoadOrGenerate();
        Reindex();
        _currentPatient = Data.Patients[0];
    }

    public ClinicData Data { get; private set; }
    public DateTime Today { get; }
    public bool PersistenceAvailable => StateStoreProvider.Current is not null;

    /// <summary>Raised after any change, with flags describing what changed.</summary>
    public event Action<Change>? Changed;

    /// <summary>Raised when one workspace asks the shell to show another.</summary>
    public event Action<Workspace>? NavigationRequested;

    /// <summary>Raised when consultation mode should open for the current patient.</summary>
    public event Action? ConsultationRequested;

    public void Notify(Change what)
    {
        if ((what & (Change.Chart | Change.Patient | Change.Data)) != 0) _stateCache.Clear();
        Changed?.Invoke(what);
    }

    public void Navigate(Workspace w) => NavigationRequested?.Invoke(w);
    public void OpenConsultation() => ConsultationRequested?.Invoke();

    // ───────────── Patient in focus ─────────────

    public Patient CurrentPatient
    {
        get => _currentPatient;
        set
        {
            if (ReferenceEquals(_currentPatient, value) || value is null) return;
            _currentPatient = value;
            SelectedTeeth.Clear();
            SelectedSurfaces = Surfaces.None;
            FocusImageId = null;
            Notify(Change.Patient | Change.Selection);
        }
    }

    public Practitioner PractitionerOf(int id) => Data.Practitioners.First(p => p.Id == id);
    public Patient PatientOf(int id) => Data.Patients.First(p => p.Id == id);
    public Practitioner CurrentPractitioner => PractitionerOf(CurrentPatient.PractitionerId);

    // ───────────── Selection ─────────────

    /// <summary>Selected FDI numbers in the order they were picked. The last one is the primary tooth.</summary>
    public List<int> SelectedTeeth { get; } = new();
    public int? PrimaryTooth => SelectedTeeth.Count > 0 ? SelectedTeeth[^1] : null;
    public Surfaces SelectedSurfaces { get; private set; }
    /// <summary>When true a click adds to or removes from the selection (touch-friendly multi-select).</summary>
    public bool MultiSelect { get; set; }
    /// <summary>Image the imaging workspace should open next, set by links from other workspaces.</summary>
    public int? FocusImageId { get; set; }

    public void SelectTooth(int fdi, bool additive = false)
    {
        if (additive || MultiSelect)
        {
            if (!SelectedTeeth.Remove(fdi)) SelectedTeeth.Add(fdi);
        }
        else
        {
            var only = SelectedTeeth.Count == 1 && SelectedTeeth[0] == fdi;
            SelectedTeeth.Clear();
            if (!only) SelectedTeeth.Add(fdi);
        }
        SelectedSurfaces = Surfaces.None;
        Notify(Change.Selection);
    }

    public void SetSelection(IEnumerable<int> teeth)
    {
        SelectedTeeth.Clear();
        SelectedTeeth.AddRange(teeth.Where(Teeth.IsValid).Distinct());
        SelectedSurfaces = Surfaces.None;
        Notify(Change.Selection);
    }

    public void ClearSelection()
    {
        if (SelectedTeeth.Count == 0 && SelectedSurfaces == Surfaces.None) return;
        SelectedTeeth.Clear();
        SelectedSurfaces = Surfaces.None;
        Notify(Change.Selection);
    }

    public void ToggleSurface(Surfaces s)
    {
        SelectedSurfaces ^= s;
        Notify(Change.Selection);
    }

    public void SetSurfaces(Surfaces s)
    {
        SelectedSurfaces = s;
        Notify(Change.Selection);
    }

    // ───────────── Chart queries ─────────────

    public IReadOnlyList<ToothRecord> RecordsFor(int patientId) =>
        _recordsByPatient.TryGetValue(patientId, out var l) ? l : Array.Empty<ToothRecord>();

    public IEnumerable<ToothRecord> RecordsFor(int patientId, int fdi) =>
        RecordsFor(patientId).Where(r => r.Tooth == fdi).OrderBy(r => r.Date).ThenBy(r => r.Id);

    /// <summary>The state of a tooth today, or as it stood on <paramref name="asOf"/>.</summary>
    public ToothState StateOf(int patientId, int fdi, DateTime? asOf = null)
    {
        if (asOf is null && _stateCache.TryGetValue((patientId, fdi), out var cached)) return cached;
        var st = new ToothState();
        foreach (var r in RecordsFor(patientId, fdi))
        {
            if (asOf is { } d && r.Date.Date > d.Date) continue;
            st.Apply(r.Condition, r.Surfaces);
        }
        if (asOf is null) _stateCache[(patientId, fdi)] = st;
        return st;
    }

    public ToothState StateOf(int fdi) => StateOf(CurrentPatient.Id, fdi);

    /// <summary>Proposed and scheduled procedures that involve the tooth.</summary>
    public IEnumerable<Procedure> PendingFor(int patientId, int fdi) =>
        Data.Procedures.Where(p => p.PatientId == patientId && p.Status != ProcedureStatus.Completed && p.Teeth.Contains(fdi));

    /// <summary>What the tooth would look like once every pending procedure is carried out, or null when nothing is planned.</summary>
    public ToothState? PlannedStateOf(int patientId, int fdi)
    {
        ToothState? planned = null;
        foreach (var p in PendingFor(patientId, fdi).OrderBy(p => p.Order))
        {
            if (Labels.Outcome(p.Kind) is not { } outcome) continue;
            planned ??= StateOf(patientId, fdi).Clone();
            planned.Apply(outcome, p.Surfaces);
        }
        return planned;
    }

    public IEnumerable<Exam> ExamsFor(int patientId) => Data.Exams.Where(e => e.PatientId == patientId).OrderBy(e => e.Date);
    public IEnumerable<ImageAsset> ImagesFor(int patientId) => Data.Images.Where(i => i.PatientId == patientId).OrderByDescending(i => i.Date).ThenBy(i => i.Kind);
    public IEnumerable<Procedure> ProceduresFor(int patientId) => Data.Procedures.Where(p => p.PatientId == patientId).OrderBy(p => p.Order);
    public IEnumerable<Appointment> AppointmentsFor(int patientId) => Data.Appointments.Where(a => a.PatientId == patientId).OrderBy(a => a.Start);
    public IEnumerable<Letter> LettersFor(int patientId) => Data.Letters.Where(l => l.PatientId == patientId).OrderByDescending(l => l.Date);

    /// <summary>Dates on which the tooth's records changed, oldest first. Drives the tooth timeline.</summary>
    public IReadOnlyList<DateTime> TimelineFor(int patientId, int fdi)
    {
        var dates = new SortedSet<DateTime>();
        foreach (var e in ExamsFor(patientId)) dates.Add(e.Date.Date);
        foreach (var r in RecordsFor(patientId, fdi)) dates.Add(r.Date.Date);
        return dates.ToList();
    }

    public Appointment? NextAppointment(int patientId) =>
        Data.Appointments.Where(a => a.PatientId == patientId && a.Start >= Today && a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow or AppointmentStatus.Completed))
            .OrderBy(a => a.Start).FirstOrDefault();

    // ───────────── Chart mutations ─────────────

    public int NewId() => Data.NextId++;

    /// <summary>Records a condition on each tooth. Returns the entries that were added.</summary>
    public List<ToothRecord> Record(Condition c, IEnumerable<int> teeth, Surfaces surfaces, string note = "", bool isTreatment = false, DateTime? date = null)
    {
        var added = new List<ToothRecord>();
        foreach (var t in teeth)
        {
            var r = new ToothRecord
            {
                Id = NewId(),
                PatientId = CurrentPatient.Id,
                Tooth = t,
                Condition = c,
                Surfaces = Labels.IsSurfaceBased(c) ? (surfaces == Surfaces.None ? Surfaces.Occlusal : surfaces) : Surfaces.None,
                Date = date ?? Today,
                PractitionerId = CurrentPatient.PractitionerId,
                Note = note,
                IsTreatment = isTreatment || c is Condition.Composite or Condition.Crown or Condition.Implant or Condition.RootCanal or Condition.Sealant or Condition.Veneer
            };
            Data.Records.Add(r);
            Bucket(r.PatientId).Add(r);
            added.Add(r);
        }
        if (added.Count > 0)
        {
            Notify(Change.Chart);
            MarkDirty();
        }
        return added;
    }

    public void RemoveRecord(ToothRecord r)
    {
        if (!Data.Records.Remove(r)) return;
        Bucket(r.PatientId).Remove(r);
        Notify(Change.Chart);
        MarkDirty();
    }

    // ───────────── Treatment plan mutations ─────────────

    public Procedure AddProcedure(ProcedureKind kind, IEnumerable<int> teeth, Surfaces surfaces, double? cost = null, string note = "")
    {
        var list = teeth.ToList();
        var p = new Procedure
        {
            Id = NewId(),
            PatientId = CurrentPatient.Id,
            Kind = kind,
            Teeth = list,
            Surfaces = surfaces,
            Cost = cost ?? Labels.TypicalCost(kind) * Math.Max(1, kind is ProcedureKind.Examination or ProcedureKind.Hygiene or ProcedureKind.Whitening ? 1 : list.Count),
            Status = ProcedureStatus.Proposed,
            PractitionerId = CurrentPatient.PractitionerId,
            Note = note,
            Order = Data.Procedures.Where(x => x.PatientId == CurrentPatient.Id).Select(x => x.Order).DefaultIfEmpty(0).Max() + 1
        };
        Data.Procedures.Add(p);
        Notify(Change.Plan);
        MarkDirty();
        return p;
    }

    public void RemoveProcedure(Procedure p)
    {
        if (!Data.Procedures.Remove(p)) return;
        if (p.AppointmentId is { } id && p.Status == ProcedureStatus.Scheduled)
        {
            var others = Data.Procedures.Any(x => x.AppointmentId == id);
            if (!others) Data.Appointments.RemoveAll(a => a.Id == id);
        }
        Notify(Change.Plan | Change.Schedule);
        MarkDirty();
    }

    /// <summary>Books an appointment for the procedure at the first free slot on or after <paramref name="day"/>.</summary>
    public Appointment Schedule(Procedure p, DateTime day)
    {
        var minutes = Labels.TypicalMinutes(p.Kind);
        var start = FirstFreeSlot(p.PractitionerId, day, minutes);
        var a = new Appointment
        {
            Id = NewId(),
            PatientId = p.PatientId,
            PractitionerId = p.PractitionerId,
            Start = start,
            Minutes = minutes,
            Type = Labels.AppointmentFor(p.Kind),
            Status = AppointmentStatus.Booked,
            Note = Labels.Of(p.Kind) + (p.Teeth.Count > 0 ? " · " + string.Join(", ", p.Teeth) : "")
        };
        Data.Appointments.Add(a);
        p.AppointmentId = a.Id;
        p.Status = ProcedureStatus.Scheduled;
        p.Date = start;
        Notify(Change.Plan | Change.Schedule);
        MarkDirty();
        return a;
    }

    /// <summary>Returns a scheduled procedure to the proposed stage and removes its appointment.</summary>
    public void Unschedule(Procedure p)
    {
        if (p.AppointmentId is { } id)
        {
            var shared = Data.Procedures.Any(x => x != p && x.AppointmentId == id);
            if (!shared) Data.Appointments.RemoveAll(a => a.Id == id);
        }
        p.AppointmentId = null;
        p.Date = null;
        p.Status = ProcedureStatus.Proposed;
        Notify(Change.Plan | Change.Schedule);
        MarkDirty();
    }

    /// <summary>Marks the procedure done and writes its outcome into the chart.</summary>
    public void Complete(Procedure p)
    {
        p.Status = ProcedureStatus.Completed;
        p.Date = Today;
        if (p.AppointmentId is { } id && Data.Appointments.FirstOrDefault(a => a.Id == id) is { } appt)
            appt.Status = AppointmentStatus.Completed;
        var what = Change.Plan | Change.Schedule;
        if (Labels.Outcome(p.Kind) is { } outcome && p.Teeth.Count > 0)
        {
            foreach (var t in p.Teeth)
            {
                var r = new ToothRecord
                {
                    Id = NewId(), PatientId = p.PatientId, Tooth = t, Condition = outcome,
                    Surfaces = Labels.IsSurfaceBased(outcome) ? (p.Surfaces == Surfaces.None ? Surfaces.Occlusal : p.Surfaces) : Surfaces.None,
                    Date = Today, PractitionerId = p.PractitionerId, IsTreatment = true,
                    Note = Labels.Of(p.Kind) + " completed"
                };
                Data.Records.Add(r);
                Bucket(r.PatientId).Add(r);
            }
            what |= Change.Chart;
        }
        Notify(what);
        MarkDirty();
    }

    public void PlanChanged()
    {
        Notify(Change.Plan);
        MarkDirty();
    }

    // ───────────── Schedule mutations ─────────────

    public const int DayStartHour = 8;
    public const int DayEndHour = 18;

    public IEnumerable<Appointment> AppointmentsOn(DateTime day, int? practitionerId = null) =>
        Data.Appointments.Where(a => a.Start.Date == day.Date && (practitionerId is null || a.PractitionerId == practitionerId));

    public DateTime FirstFreeSlot(int practitionerId, DateTime from, int minutes)
    {
        var day = from.Date < Today.AddDays(1) ? Today.AddDays(1) : from.Date;
        for (var guard = 0; guard < 60; guard++, day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            var busy = AppointmentsOn(day, practitionerId).Where(a => a.Status != AppointmentStatus.Cancelled).OrderBy(a => a.Start).ToList();
            var t = day.AddHours(DayStartHour + 1);
            var end = day.AddHours(DayEndHour - 1);
            while (t.AddMinutes(minutes) <= end)
            {
                var clash = busy.FirstOrDefault(a => a.Start < t.AddMinutes(minutes) && a.End > t);
                if (clash is null) return t;
                t = clash.End;
            }
        }
        return day.AddHours(DayStartHour + 1);
    }

    public void MoveAppointment(Appointment a, DateTime start, int practitionerId)
    {
        a.Start = start;
        a.PractitionerId = practitionerId;
        foreach (var p in Data.Procedures.Where(p => p.AppointmentId == a.Id && p.Status == ProcedureStatus.Scheduled))
        {
            p.Date = start;
            p.PractitionerId = practitionerId;
        }
        Notify(Change.Schedule | Change.Plan);
        MarkDirty();
    }

    public void ResizeAppointment(Appointment a, int minutes)
    {
        a.Minutes = Math.Clamp(minutes, 15, 240);
        Notify(Change.Schedule);
        MarkDirty();
    }

    public void SetAppointmentStatus(Appointment a, AppointmentStatus s)
    {
        a.Status = s;
        Notify(Change.Schedule);
        MarkDirty();
    }

    public Appointment AddAppointment(int patientId, int practitionerId, DateTime start, int minutes, AppointmentType type, string note = "")
    {
        var a = new Appointment
        {
            Id = NewId(), PatientId = patientId, PractitionerId = practitionerId, Start = start,
            Minutes = minutes, Type = type, Status = AppointmentStatus.Booked, Note = note
        };
        Data.Appointments.Add(a);
        Notify(Change.Schedule);
        MarkDirty();
        return a;
    }

    public void RemoveAppointment(Appointment a)
    {
        Data.Appointments.Remove(a);
        foreach (var p in Data.Procedures.Where(p => p.AppointmentId == a.Id && p.Status == ProcedureStatus.Scheduled))
        {
            p.AppointmentId = null;
            p.Date = null;
            p.Status = ProcedureStatus.Proposed;
        }
        Notify(Change.Schedule | Change.Plan);
        MarkDirty();
    }

    // ───────────── Imaging and periodontal mutations ─────────────

    public void ImagingChanged()
    {
        Notify(Change.Imaging);
        MarkDirty();
    }

    public void PerioChanged()
    {
        Notify(Change.Perio);
        MarkDirty();
    }

    // ───────────── Persistence ─────────────

    public void MarkDirty()
    {
        if (StateStoreProvider.Current is null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        try
        {
            if (StateStoreProvider.Current is not { } store) return;
            store.Save(Pack(JsonSerializer.SerializeToUtf8Bytes(Data, ClinicJsonContext.Default.ClinicData)));
        }
        catch (Exception)
        {
            // Storage full or unavailable: the session carries on without persistence.
        }
    }

    // The snapshot is a megabyte and a half of JSON. Deflated and base64-encoded it is about a tenth of that,
    // which keeps it well inside a browser's local storage allowance.
    private const string PackPrefix = "z1:";

    private static string Pack(byte[] json)
    {
        using var buffer = new MemoryStream();
        using (var deflate = new DeflateStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
            deflate.Write(json, 0, json.Length);
        return PackPrefix + Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static byte[] Unpack(string stored)
    {
        using var source = new MemoryStream(Convert.FromBase64String(stored.Substring(PackPrefix.Length)));
        using var deflate = new DeflateStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        deflate.CopyTo(result);
        return result.ToArray();
    }

    /// <summary>Discards every change and regenerates the fictional practice.</summary>
    public void ResetDemo()
    {
        _saveTimer.Stop();
        try { StateStoreProvider.Current?.Clear(); } catch (Exception) { }
        Data = DataGenerator.Create(Today);
        Reindex();
        _currentPatient = Data.Patients[0];
        SelectedTeeth.Clear();
        SelectedSurfaces = Surfaces.None;
        FocusImageId = null;
        Notify(Change.All);
    }

    private ClinicData LoadOrGenerate()
    {
        try
        {
            var stored = StateStoreProvider.Current?.Load();
            if (!string.IsNullOrEmpty(stored) && stored.StartsWith(PackPrefix, StringComparison.Ordinal))
            {
                var data = JsonSerializer.Deserialize(Unpack(stored), ClinicJsonContext.Default.ClinicData);
                // A stored snapshot is kept while its calendar still surrounds today.
                if (data is { Version: DataVersion } && data.Patients.Count > 0 && Math.Abs((Today - data.Anchor).TotalDays) <= 13)
                    return data;
            }
        }
        catch (Exception)
        {
            // Unreadable snapshot: fall through to a fresh practice.
        }
        return DataGenerator.Create(Today);
    }

    private void Reindex()
    {
        _recordsByPatient.Clear();
        _stateCache.Clear();
        foreach (var r in Data.Records) Bucket(r.PatientId).Add(r);
    }

    private List<ToothRecord> Bucket(int patientId)
    {
        if (!_recordsByPatient.TryGetValue(patientId, out var l))
            _recordsByPatient[patientId] = l = new List<ToothRecord>();
        return l;
    }
}
