using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;

namespace Atrium.Models;

public sealed class Scenario
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required DateTime Start { get; init; }
    public required double TargetOccupancy { get; init; }
    public required double ArrivalsPerHour { get; init; }
    public required double DischargeActivity { get; init; }
    public required double HousekeepingMinutes { get; init; }
    public double Speed { get; init; } = 30;
    public string? ClosedWard { get; init; }
    public int Seed { get; init; }
    public string Glyph { get; init; } = "";

    public static readonly Scenario[] All =
    [
        new() { Id = "morning", Title = "Routine morning admissions", Glyph = "07:30",
            Summary = "A Monday morning: elective lists arriving, emergency admissions building, few beds free yet.",
            Start = new DateTime(2026, 12, 7, 7, 30, 0), TargetOccupancy = 0.85, ArrivalsPerHour = 9, DischargeActivity = 0.7, HousekeepingMinutes = 45, Seed = 1 },
        new() { Id = "high", Title = "High hospital occupancy", Glyph = "97%",
            Summary = "Every ward close to full. Arrivals wait for beds while turnovers race to keep up.",
            Start = new DateTime(2026, 12, 7, 11, 0, 0), TargetOccupancy = 0.975, ArrivalsPerHour = 11, DischargeActivity = 0.9, HousekeepingMinutes = 55, Seed = 2 },
        new() { Id = "afternoon", Title = "Afternoon discharge activity", Glyph = "14:30",
            Summary = "Discharges peak after the ward rounds. Housekeeping turns beds around for the evening.",
            Start = new DateTime(2026, 12, 7, 14, 30, 0), TargetOccupancy = 0.92, ArrivalsPerHour = 6, DischargeActivity = 1.9, HousekeepingMinutes = 40, Seed = 3 },
        new() { Id = "closure", Title = "Temporary ward closure", Glyph = "ELM",
            Summary = "Elm Ward on Level 4 is closed for refurbishment. Orthopaedics runs on Birch Ward alone.",
            Start = new DateTime(2026, 12, 7, 9, 0, 0), TargetOccupancy = 0.87, ArrivalsPerHour = 8, DischargeActivity = 1.0, HousekeepingMinutes = 45, ClosedWard = "4ELM", Seed = 4 },
        new() { Id = "night", Title = "Overnight operations", Glyph = "23:10",
            Summary = "A quiet night: a skeleton housekeeping team, occasional emergency admissions, no planned discharges.",
            Start = new DateTime(2026, 12, 7, 23, 10, 0), TargetOccupancy = 0.88, ArrivalsPerHour = 3, DischargeActivity = 0.15, HousekeepingMinutes = 60, Speed = 45, Seed = 5 },
    ];
}

public sealed class RoomActivity
{
    public required DateTime Time { get; init; }
    public required string RoomCode { get; init; }
    public string? BedCode { get; init; }
    public required string Kind { get; init; }
    public required string Text { get; init; }
    public string By { get; init; } = "Bed management";
    public string TimeText => Time.ToString("ddd HH:mm");
}

/// <summary>
/// The live, synchronised state of the hospital: beds, patients, arrivals, departures, transfers and turnover.
/// Every view reads from here and every administrative action goes through here, so the model, the boards,
/// the table and the charts can never disagree.
/// </summary>
public sealed class Simulation
{
    public Hospital Hospital { get; }
    public Scenario Scenario { get; private set; }
    public History History { get; private set; } = null!;
    public DateTime Now { get; private set; }
    public bool Paused { get; set; }
    public double Speed { get; set; }
    public double ArrivalsPerHour { get; set; }
    public double DischargeActivity { get; set; }
    public double HousekeepingMinutes { get; set; }
    public bool AutoAssign { get; set; } = true;

    public List<Patient> Patients { get; } = new();
    public List<Transfer> Transfers { get; } = new();
    public List<TurnoverJob> Turnover { get; } = new();
    public List<Housekeeper> Housekeepers { get; } = new();
    public List<RoomActivity> Activities { get; } = new();
    public ObservableCollection<LogEntry> Log { get; } = new();
    public Dictionary<Patient, Episode> OpenStays { get; } = new();
    readonly Dictionary<Patient, DateTime> _admitAt = new();
    readonly Dictionary<Bed, DateTime> _readyHold = new();

    public int Revision { get; private set; }
    /// <summary>Raised after each simulation step that changed anything, and after every administrative action.</summary>
    public event Action? Changed;
    /// <summary>Raised when the simulation is reset or a scenario is loaded: everything should rebind.</summary>
    public event Action? Reloaded;

    Rng _rng;
    int _patientSerial;
    int _transferSerial;
    DateTime _lastSample;

    public Simulation(Hospital hospital, Scenario scenario)
    {
        Hospital = hospital;
        Scenario = scenario;
        _rng = new Rng(1);
        foreach (var (name, ini, zone, tint) in Names.Housekeepers)
            Housekeepers.Add(new Housekeeper { Name = name, Initials = ini, Zone = zone, Tint = Color.Parse(tint) });
        Load(scenario);
    }

    // ================================================================== scenario loading

    public void Load(Scenario sc)
    {
        Scenario = sc;
        _rng = new Rng((ulong)(9000 + sc.Seed * 31));
        Now = sc.Start;
        Speed = sc.Speed;
        ArrivalsPerHour = sc.ArrivalsPerHour;
        DischargeActivity = sc.DischargeActivity;
        HousekeepingMinutes = sc.HousekeepingMinutes;
        Paused = false;
        Patients.Clear();
        Transfers.Clear();
        Turnover.Clear();
        Activities.Clear();
        Log.Clear();
        OpenStays.Clear();
        _admitAt.Clear();
        _readyHold.Clear();
        foreach (var hk in Housekeepers) { hk.Job = null; hk.Completed = 0; }
        foreach (var w in Hospital.Wards) w.IsClosed = sc.ClosedWard == w.Code;

        History = History.Generate(Hospital, sc);
        History.Aggregate(Hospital);
        _lastSample = Now.Date.AddHours(Now.Hour);

        // Read each bed's state at the moment the scenario opens from the end of its history.
        var rng = new Rng((ulong)(400 + sc.Seed));
        foreach (var bed in Hospital.Beds)
        {
            bed.Patient = null;
            bed.ReservedFor = null;
            bed.ReservationNote = null;
            bed.ExpectedFree = null;
            bed.Note = null;
            bed.ChangedTick = -100000;
            var eps = History.For(bed);
            var current = eps.LastOrDefault(e => e.Start <= Now && e.End > Now);
            if (current is null)
            {
                SetInitial(bed, BedStatus.Available, eps.Count > 0 ? eps[^1].End : Now.AddHours(-rng.Range(2, 30)));
                continue;
            }
            switch (current.Kind)
            {
                case EpisodeKind.Stay:
                {
                    var p = NewPatient(bed.Department, rng, current.PatientId, current.PatientName, Names.Sources[current.Source]);
                    p.State = PatientState.Admitted;
                    p.Bed = bed;
                    p.AdmittedAt = current.Start;
                    p.ExpectedDischarge = current.End;
                    p.DischargeDestination = Names.Destinations[current.Destination];
                    Patients.Add(p);
                    OpenStays[p] = current;
                    bed.Patient = p;
                    SetInitial(bed, BedStatus.Occupied, current.Start);
                    break;
                }
                case EpisodeKind.Turnover:
                {
                    SetInitial(bed, BedStatus.Cleaning, current.Start);
                    var job = new TurnoverJob { Bed = bed, DischargedAt = current.Start, StageStarted = current.Start, CleanMinutes = HousekeepingMinutes * rng.Range(0.8, 1.2), InspectMinutes = rng.Range(8, 16) };
                    var prev = eps.LastOrDefault(e => e.Kind == EpisodeKind.Stay && e.End <= current.Start.AddMinutes(1));
                    job.PatientId = prev?.PatientId ?? "";
                    double f = (Now - current.Start).TotalMinutes / Math.Max(1, (current.End - current.Start).TotalMinutes);
                    if (f > 0.3)
                    {
                        var hk = Housekeepers.FirstOrDefault(x => x.Job is null && IsOnShift(x));
                        if (hk is not null)
                        {
                            job.Housekeeper = hk;
                            hk.Job = job;
                            job.Stage = f > 0.82 ? TurnoverStage.Inspection : TurnoverStage.Cleaning;
                            job.CleanStarted = Now.AddMinutes(-job.CleanMinutes * Math.Min(1, (f - 0.3) / 0.5));
                            job.StageStarted = job.CleanStarted.Value;
                            if (job.Stage == TurnoverStage.Inspection)
                            {
                                job.InspectionStarted = Now.AddMinutes(-rng.Range(1, 6));
                                job.StageStarted = job.InspectionStarted.Value;
                                hk.Job = null;
                                job.Housekeeper = hk;
                            }
                        }
                    }
                    Estimate(job);
                    Turnover.Add(job);
                    break;
                }
                case EpisodeKind.Maintenance:
                    SetInitial(bed, BedStatus.Maintenance, current.Start);
                    bed.ExpectedFree = current.End;
                    bed.Note = rng.Pick(MaintenanceJobs);
                    break;
                case EpisodeKind.Closed:
                    SetInitial(bed, BedStatus.Unavailable, current.Start);
                    bed.Note = "Ward closed for refurbishment";
                    break;
            }
        }

        // Discharges due today show up on the departures board as planned or confirmed.
        foreach (var p in Patients.Where(p => p.State == PatientState.Admitted))
            UpdateDepartureStatus(p);

        // A few beds held for patients already expected, and a schedule for the next hours.
        SeedArrivals(rng);
        SeedLog(rng);
        Revision++;
        Reloaded?.Invoke();
        Changed?.Invoke();
    }

    void SetInitial(Bed bed, BedStatus s, DateTime since)
    {
        bed.Status = s;
        bed.PreviousStatus = s;
        bed.StatusSince = since;
        bed.Revision++;
    }

    void SeedArrivals(Rng rng)
    {
        // Patients already here and waiting, patients due in the next six hours, and a few beds already held for them.
        int waiting = Scenario.Id == "high" ? 7 : Scenario.Id == "night" ? 1 : 3;
        for (int i = 0; i < waiting; i++)
        {
            var p = NewArrival(rng, Now.AddMinutes(-rng.Range(15, 140)));
            p.State = PatientState.AwaitingBed;
        }
        double t = 0;
        double rate = Math.Max(1, ArrivalsPerHour);
        while (t < 6 * 60)
        {
            t += rng.Exp(60 / (rate * ArrivalFactor(Now.AddMinutes(t).Hour)));
            if (t >= 6 * 60) break;
            NewArrival(rng, Now.AddMinutes(t));
        }
        // Reserve beds for the soonest arrivals, the way the bed bureau would have overnight.
        foreach (var p in Patients.Where(p => p.State == PatientState.Expected).OrderBy(p => p.ScheduledArrival).Take(Scenario.Id == "high" ? 3 : 7).ToList())
        {
            var bed = FreeBeds(p.Department).OrderBy(_ => rng.Next()).FirstOrDefault();
            if (bed is null) continue;
            bed.ReservedFor = p;
            bed.ReservationNote = "Held for scheduled arrival";
            p.Bed = bed;
            SetInitial(bed, BedStatus.Reserved, Now.AddMinutes(-rng.Range(20, 200)));
        }
    }

    void SeedLog(Rng rng)
    {
        var recent = History.Episodes.Where(e => e.Kind == EpisodeKind.Stay && ((e.End <= Now && e.End > Now.AddHours(-5)) || (e.Start <= Now && e.Start > Now.AddHours(-5))))
            .OrderBy(e => e.Start > Now.AddHours(-5) ? e.Start : e.End).ToList();
        foreach (var e in recent.TakeLast(24))
        {
            bool admitted = e.Start > Now.AddHours(-5) && e.Start <= Now;
            var time = admitted ? e.Start : e.End;
            AddLog(time, admitted ? LogKind.Admission : LogKind.Discharge,
                admitted ? $"{e.PatientId} admitted to {e.Bed.Code}, {e.Bed.Ward.Name}" : $"{e.PatientId} discharged from {e.Bed.Code} to {Names.Destinations[e.Destination].ToLowerInvariant()}",
                e.Bed);
        }
        AddLog(Now, LogKind.System, $"Scenario loaded: {Scenario.Title}", null);
    }

    // ================================================================== helpers

    public static readonly string[] MaintenanceJobs =
    [
        "Bed frame actuator fault", "Call bell not responding", "Mattress pump replaced", "Oxygen outlet check",
        "Overbed light flickering", "Suction unit service", "Side rail latch repair", "Monitor mount loose",
    ];

    public static readonly string[] HousekeepingTasks =
    [
        "Discharge clean", "Deep clean", "Curtain change", "Spot clean", "Isolation terminal clean", "Linen restock",
    ];

    public static readonly string[] MaintenanceTasks =
    [
        "Bed frame repair", "Call bell test", "Mattress replaced", "Oxygen outlet check", "Light fitting repaired", "Electrical safety test",
    ];

    Patient NewPatient(Department d, Rng rng, string? id = null, string? name = null, string? source = null)
    {
        int age = d.Code switch
        {
            "PAE" => rng.Int(0, 17),
            "MAT" => rng.Int(19, 44),
            "ORT" => rng.Int(24, 92),
            _ => rng.Int(19, 94),
        };
        return new Patient
        {
            Id = id ?? Names.PatientId(rng),
            Name = name ?? Names.Person(rng),
            Age = age,
            Department = d,
            CareTeam = Names.Team(rng),
            Source = source ?? Names.Sources[History.PickSource(rng, d)],
            NextOfKin = Names.Kin(rng),
            Transport = d.Code == "PAE" && age < 3 ? TransportNeed.Cot : (rng.NextDouble() switch { < 0.55 => TransportNeed.Walking, < 0.82 => TransportNeed.Wheelchair, _ => TransportNeed.Stretcher }),
            Language = Names.Language(rng),
        };
    }

    Patient NewArrival(Rng rng, DateTime when)
    {
        var d = PickArrivalDepartment(rng);
        var p = NewPatient(d, rng);
        p.State = PatientState.Expected;
        p.ScheduledArrival = when;
        p.ExpectedDischarge = null;
        p.Notes = p.Source switch
        {
            "Elective list" => "Pre-assessment complete. Booked arrival.",
            "Inter-hospital" => "Accepting team confirmed. Ambulance booked.",
            "Maternity triage" => "Referred from maternity triage.",
            _ => "",
        };
        _patientSerial++;
        Patients.Add(p);
        return p;
    }

    Department PickArrivalDepartment(Rng rng)
    {
        // Weighted by open capacity; recovery and critical care see fewer direct arrivals.
        double total = 0;
        var weights = new List<(Department, double)>();
        foreach (var d in Hospital.Departments)
        {
            double cap = d.Wards.Where(w => !w.IsClosed).Sum(w => w.Beds.Count);
            double k = d.Code switch { "ICU" => 0.35, "HDU" => 0.5, "SRU" => 0.8, "AAU" => 1.8, _ => 1 };
            weights.Add((d, cap * k));
            total += cap * k;
        }
        double x = rng.NextDouble() * total;
        foreach (var (d, w) in weights) { x -= w; if (x <= 0) return d; }
        return weights[^1].Item1;
    }

    public IEnumerable<Bed> FreeBeds(Department d) =>
        d.Wards.Where(w => !w.IsClosed).SelectMany(w => w.Beds).Where(b => b.Status == BedStatus.Available);

    public static double ArrivalFactor(int hour) => hour switch
    {
        < 7 => 0.35, 7 => 0.8, < 12 => 1.45, < 17 => 1.15, < 21 => 0.9, _ => 0.5,
    };

    public static double DischargeFactor(int hour) => hour switch
    {
        < 7 => 0.06, < 9 => 0.35, < 12 => 1.0, < 17 => 1.6, < 20 => 0.8, _ => 0.2,
    };

    public bool IsOnShift(Housekeeper hk)
    {
        int h = Now.Hour;
        if (h >= 7 && h < 21) return true;
        int i = Housekeepers.IndexOf(hk);
        return i is 0 or 3 or 7;
    }

    void Estimate(TurnoverJob job)
    {
        var t = Now;
        switch (job.Stage)
        {
            case TurnoverStage.AwaitingClean:
                int queue = Turnover.Count(j => j.Stage == TurnoverStage.AwaitingClean && j.DischargedAt < job.DischargedAt);
                int free = Math.Max(1, Housekeepers.Count(h => IsOnShift(h)));
                t = Now.AddMinutes(12 + queue * HousekeepingMinutes / free + job.CleanMinutes + job.InspectMinutes);
                break;
            case TurnoverStage.Cleaning:
                t = (job.CleanStarted ?? Now).AddMinutes(job.CleanMinutes + job.InspectMinutes);
                break;
            case TurnoverStage.Inspection:
                t = (job.InspectionStarted ?? Now).AddMinutes(job.InspectMinutes);
                break;
            case TurnoverStage.Ready:
                t = job.ReadyAt ?? Now;
                break;
        }
        if (t < Now && job.Stage != TurnoverStage.Ready) t = Now.AddMinutes(2);
        job.EstimatedReady = t;
        job.Bed.ExpectedFree = t;
    }

    public void AddLog(DateTime time, LogKind kind, string text, Bed? bed)
    {
        var entry = new LogEntry { Time = time, Kind = kind, Text = text, BedCode = bed?.Code, DepartmentCode = bed?.Room.Department?.Code };
        int i = 0;
        while (i < Log.Count && Log[i].Time > time) i++;
        Log.Insert(i, entry);
        while (Log.Count > 260) Log.RemoveAt(Log.Count - 1);
    }

    void SetStatus(Bed bed, BedStatus status)
    {
        if (bed.Status == status) return;
        bed.PreviousStatus = bed.Status;
        bed.Status = status;
        bed.StatusSince = Now;
        bed.ChangedTick = Environment.TickCount64;
        bed.Revision++;
    }

    void Notify()
    {
        Revision++;
        Changed?.Invoke();
    }

    // ================================================================== time

    double _carry;

    /// <summary>Advances the simulation by a slice of real time.</summary>
    public void Tick(double realSeconds)
    {
        if (Paused) return;
        double simMinutes = realSeconds * Speed / 60.0 + _carry;
        if (simMinutes < 0.25) { _carry = simMinutes; return; }
        _carry = 0;
        bool changed = false;
        while (simMinutes > 0)
        {
            double step = Math.Min(2, simMinutes);
            simMinutes -= step;
            changed |= Step(step);
        }
        // Transfers in transit move smoothly even when nothing else changes.
        if (changed || Transfers.Any(t => t.State == TransferState.InTransit)) Notify();
    }

    bool Step(double minutes)
    {
        var prevNow = Now;
        Now = Now.AddMinutes(minutes);
        bool changed = false;
        var rng = _rng;

        // Hourly occupancy samples extend the history series that the analysis workspace reads.
        while (Now >= _lastSample.AddHours(1))
        {
            _lastSample = _lastSample.AddHours(1);
            History.AppendSample(Hospital);
        }

        // ---- new arrivals scheduled onto the board
        double rate = ArrivalsPerHour * ArrivalFactor(Now.Hour) / 60.0 * minutes;
        if (rng.Chance(rate))
        {
            var p = NewArrival(rng, Now.AddMinutes(rng.Range(25, 170)));
            changed = true;
        }

        // ---- arrivals reaching the front door
        foreach (var p in Patients.Where(p => p.State == PatientState.Expected && p.ScheduledArrival <= Now).ToList())
        {
            p.State = p.Bed is not null ? PatientState.Arrived : PatientState.AwaitingBed;
            p.Revision++;
            AddLog(Now, LogKind.Arrival, $"{p.Id} arrived via {p.Source.ToLowerInvariant().Replace("gp ", "GP ")} for {p.Department.Name}", p.Bed);
            if (p.Bed is not null) _admitAt[p] = Now.AddMinutes(rng.Range(10, 28));
            changed = true;
        }

        // ---- the simulated bed bureau places waiting arrivals into free beds of their department
        if (AutoAssign)
        {
            foreach (var p in Patients.Where(p => p.State == PatientState.AwaitingBed && p.Bed is null).OrderBy(p => p.ScheduledArrival).ToList())
            {
                if (!rng.Chance(Math.Min(1, 0.12 * minutes))) continue;
                var bed = FreeBeds(p.Department).OrderBy(_ => rng.Next()).FirstOrDefault();
                if (bed is null) continue;
                Reserve(bed, p, "Simulated bed bureau", log: true);
                p.State = PatientState.Arrived;
                _admitAt[p] = Now.AddMinutes(rng.Range(12, 30));
                changed = true;
            }
        }

        // ---- admissions into reserved beds
        foreach (var (p, at) in _admitAt.ToList())
        {
            if (at > Now) continue;
            _admitAt.Remove(p);
            if (p.Bed is null || p.State is PatientState.Cancelled or PatientState.Departed) continue;
            Admit(p, p.Bed);
            changed = true;
        }

        // ---- discharges
        double dRate = 0.035 * DischargeActivity * DischargeFactor(Now.Hour) * minutes;
        double early = Math.Max(0, DischargeActivity - 1) * 10;
        foreach (var bed in Hospital.Beds)
        {
            if (bed.Status != BedStatus.Occupied || bed.Patient is not { } p) continue;
            if (p.ExpectedDischarge is not { } due) continue;
            if (Transfers.Any(t => t.Patient == p && t.State is TransferState.Reserved or TransferState.InTransit)) continue;
            if (due.AddHours(-early) > Now) continue;
            if (!rng.Chance(dRate)) continue;

            // Recovery trolleys and critical care hand patients on to a ward rather than home, when a bed is free.
            if (bed.Department.Code is "SRU" && bed.Room.Kind == RoomKind.RecoveryBay && rng.Chance(0.55))
            {
                var kes = Hospital.Wards.First(w => w.Code == "1KES").Beds.Where(b => b.Status == BedStatus.Available).OrderBy(_ => rng.Next()).FirstOrDefault();
                if (kes is not null) { StartTransfer(CreateTransfer(p, kes, "Recovery porter", "Post-operative step-down (simulated)", simulated: true)); changed = true; continue; }
            }
            if (bed.Department.Code is "ICU" && rng.Chance(0.5))
            {
                var hdu = Hospital.DeptByCode["HDU"].Wards[0].Beds.Where(b => b.Status == BedStatus.Available).OrderBy(_ => rng.Next()).FirstOrDefault();
                if (hdu is not null) { StartTransfer(CreateTransfer(p, hdu, "Critical care escort", "Step-down to HDU (simulated)", simulated: true)); changed = true; continue; }
            }
            Discharge(p);
            changed = true;
        }

        // ---- departure board statuses
        foreach (var p in Patients)
        {
            if (p.State != PatientState.Admitted) continue;
            var before = p.DepartureStatus;
            UpdateDepartureStatus(p);
            if (before != p.DepartureStatus) { p.Revision++; changed = true; }
        }

        // ---- housekeeping
        changed |= StepTurnover(minutes, rng);

        // ---- maintenance appearing and clearing
        if (rng.Chance(0.25 / 60 * minutes))
        {
            var b = Hospital.Beds.Where(b => b.Status == BedStatus.Available).OrderBy(_ => rng.Next()).FirstOrDefault();
            if (b is not null)
            {
                SetStatus(b, BedStatus.Maintenance);
                b.Note = rng.Pick(MaintenanceJobs);
                b.ExpectedFree = Now.AddHours(rng.Range(1.5, 6));
                AddLog(Now, LogKind.Maintenance, $"{b.Code} out of use: {b.Note.ToLowerInvariant()}", b);
                changed = true;
            }
        }
        foreach (var b in Hospital.Beds)
        {
            if (b.Status == BedStatus.Maintenance && b.ExpectedFree is { } free && free <= Now)
            {
                SetStatus(b, b.Ward.IsClosed ? BedStatus.Unavailable : BedStatus.Available);
                AddLog(Now, LogKind.Maintenance, $"{b.Code} back in service ({b.Note?.ToLowerInvariant() ?? "maintenance"} complete)", b);
                b.Note = null;
                b.ExpectedFree = null;
                changed = true;
            }
        }

        // ---- transfers on the move
        foreach (var t in Transfers.Where(t => t.State == TransferState.InTransit).ToList())
        {
            t.Progress = Math.Min(1, t.Progress + minutes / t.DurationMinutes);
            if (t.Progress >= 1) { CompleteTransfer(t); changed = true; }
        }

        // ---- tidy: forget patients who left long ago
        if (Patients.Count > 700)
            Patients.RemoveAll(p => (p.State is PatientState.Departed && p.DepartedAt < Now.AddHours(-12)) || (p.State is PatientState.Cancelled && p.ScheduledArrival < Now.AddHours(-12)));

        return changed;
    }

    void UpdateDepartureStatus(Patient p)
    {
        if (p.ExpectedDischarge is not { } due) return;
        var hours = (due - Now).TotalHours;
        if (p.DepartureStatus is "Departed") return;
        if (p.DepartureStatus == "Transport booked") return;
        if (hours < 1.2 && p.Transport is TransportNeed.Stretcher or TransportNeed.Wheelchair) p.DepartureStatus = "Transport booked";
        else if (hours < 4) p.DepartureStatus = "Confirmed";
        else p.DepartureStatus = "Planned";
    }

    bool StepTurnover(double minutes, Rng rng)
    {
        bool changed = false;
        // Assign waiting jobs to free housekeepers, oldest discharge first.
        foreach (var job in Turnover.Where(j => j.Stage == TurnoverStage.AwaitingClean).OrderBy(j => j.DischargedAt).ToList())
        {
            if (job.Housekeeper is null)
            {
                var hk = Housekeepers.Where(h => h.Job is null && IsOnShift(h)).OrderBy(h => ZoneDistance(h, job.Bed)).FirstOrDefault();
                if (hk is null) break;
                if ((Now - job.DischargedAt).TotalMinutes < 6) continue;
                job.Housekeeper = hk;
                hk.Job = job;
                AddLog(Now, LogKind.Housekeeping, $"{hk.Name} assigned to {job.Bed.Code}", job.Bed);
                changed = true;
            }
            if (job.Housekeeper is not null && job.Housekeeper.Job == job)
            {
                job.Stage = TurnoverStage.Cleaning;
                job.CleanStarted = Now;
                job.StageStarted = Now;
                job.CleanMinutes = HousekeepingMinutes * rng.Range(0.8, 1.25);
                AddLog(Now, LogKind.Housekeeping, $"Cleaning started on {job.Bed.Code} ({job.Housekeeper.Name})", job.Bed);
                changed = true;
            }
        }
        foreach (var job in Turnover.ToList())
        {
            switch (job.Stage)
            {
                case TurnoverStage.Cleaning when job.CleanStarted is { } cs && (Now - cs).TotalMinutes >= job.CleanMinutes:
                    job.Stage = TurnoverStage.Inspection;
                    job.InspectionStarted = Now;
                    job.StageStarted = Now;
                    if (job.Housekeeper is { } hk) { hk.Job = null; hk.Completed++; }
                    AddLog(Now, LogKind.Housekeeping, $"{job.Bed.Code} cleaned, awaiting ward inspection", job.Bed);
                    changed = true;
                    break;
                case TurnoverStage.Inspection when job.InspectionStarted is { } ins && (Now - ins).TotalMinutes >= job.InspectMinutes:
                    job.Stage = TurnoverStage.Ready;
                    job.ReadyAt = Now;
                    job.StageStarted = Now;
                    SetStatus(job.Bed, job.Bed.Ward.IsClosed ? BedStatus.Unavailable : BedStatus.Available);
                    job.Bed.ExpectedFree = null;
                    AddLog(Now, LogKind.Housekeeping, $"{job.Bed.Code} inspected and {(job.Bed.Ward.IsClosed ? "closed with its ward" : "available")}", job.Bed);
                    changed = true;
                    break;
                case TurnoverStage.Ready when job.ReadyAt is { } ra && (Now - ra).TotalMinutes > 40:
                    Turnover.Remove(job);
                    changed = true;
                    break;
            }
            if (job.Stage != TurnoverStage.Ready) Estimate(job);
        }
        return changed;
    }

    static int ZoneDistance(Housekeeper hk, Bed bed)
    {
        int lvl = bed.Floor.Level;
        int zoneStart = hk.Zone switch { "Levels G–1" => 0, "Levels 1–2" => 1, "Levels 2–3" => 2, "Levels 3–4" => 3, "Levels 4–5" => 4, "Levels 5–6" => 5, "Levels 6–G" => 6, _ => 3 };
        return Math.Min(Math.Abs(lvl - zoneStart), Math.Abs(lvl - (zoneStart + 1) % 7));
    }

    // ================================================================== actions

    public void Admit(Patient p, Bed bed)
    {
        if (bed.Patient is not null && bed.Patient != p) return;
        bed.ReservedFor = null;
        bed.ReservationNote = null;
        bed.Patient = p;
        p.Bed = bed;
        p.State = PatientState.Admitted;
        p.AdmittedAt = Now;
        var d = bed.Department;
        p.Department = d;
        var median = d.Code switch { "SRU" when bed.Room.Kind == RoomKind.RecoveryBay => 0.2, "AAU" => 0.9, "ICU" => 3.5, "HDU" => 2.5, "MED" => 4.5, "CAR" => 3.5, "ORT" => 4, "MAT" when bed.Room.Kind == RoomKind.BirthSuite => 0.4, "MAT" => 1.8, "PAE" => 2, _ => 2.5 };
        p.ExpectedDischarge = Now.AddDays(Math.Clamp(_rng.LogNormal(median, 0.5), median * 0.3, median * 3));
        p.DischargeDestination = Names.Destinations[History.PickDestination(_rng, d)];
        p.DepartureStatus = "Planned";
        p.Revision++;
        SetStatus(bed, BedStatus.Occupied);
        var ep = new Episode { Bed = bed, Kind = EpisodeKind.Stay, Start = Now, End = p.ExpectedDischarge.Value, PatientId = p.Id, PatientName = p.Name, Source = Array.IndexOf(Names.Sources, p.Source) is var s && s >= 0 ? s : 0, Destination = Array.IndexOf(Names.Destinations, p.DischargeDestination) };
        History.Add(ep);
        History.RecordAdmission(ep);
        OpenStays[p] = ep;
        AddLog(Now, LogKind.Admission, $"{p.Id} admitted to {bed.Code}, {bed.Ward.Name}", bed);
    }

    public void Discharge(Patient p)
    {
        if (p.Bed is not { } bed) return;
        p.State = PatientState.Departed;
        p.DepartureStatus = "Departed";
        p.DepartedAt = Now;
        p.Bed = null;
        p.Revision++;
        bed.Patient = null;
        if (OpenStays.Remove(p, out var ep))
        {
            ep.End = Now;
            History.RecordDischarge(ep);
        }
        BeginTurnover(bed, p.Id);
        AddLog(Now, LogKind.Discharge, $"{p.Id} discharged from {bed.Code} to {(p.DischargeDestination ?? "home").ToLowerInvariant()}", bed);
    }

    void BeginTurnover(Bed bed, string patientId)
    {
        SetStatus(bed, BedStatus.Cleaning);
        _readyHold.Remove(bed);
        var job = new TurnoverJob
        {
            Bed = bed, DischargedAt = Now, StageStarted = Now, PatientId = patientId,
            CleanMinutes = HousekeepingMinutes * _rng.Range(0.8, 1.25), InspectMinutes = _rng.Range(8, 16),
        };
        Turnover.RemoveAll(j => j.Bed == bed);
        Turnover.Add(job);
        Estimate(job);
    }

    public void Reserve(Bed bed, Patient? p, string note, bool log = true)
    {
        if (bed.Status is not (BedStatus.Available or BedStatus.Reserved)) return;
        if (bed.ReservedFor is { } old && old != p) old.Bed = null;
        bed.ReservedFor = p;
        bed.ReservationNote = note;
        if (p is not null) p.Bed = bed;
        SetStatus(bed, BedStatus.Reserved);
        bed.Revision++;
        if (log) AddLog(Now, LogKind.Reservation, p is null ? $"{bed.Code} held: {note}" : $"{bed.Code} reserved for {p.Id} ({note})", bed);
    }

    public void ReleaseReservation(Bed bed)
    {
        if (bed.Status != BedStatus.Reserved) return;
        if (bed.ReservedFor is { } p)
        {
            if (p.Bed == bed) p.Bed = null;
            if (p.State == PatientState.Arrived) p.State = PatientState.AwaitingBed;
            _admitAt.Remove(p);
            foreach (var t in Transfers.Where(t => t.To == bed && t.State == TransferState.Reserved)) t.State = TransferState.Cancelled;
        }
        bed.ReservedFor = null;
        bed.ReservationNote = null;
        SetStatus(bed, bed.Ward.IsClosed ? BedStatus.Unavailable : BedStatus.Available);
        AddLog(Now, LogKind.Reservation, $"Reservation on {bed.Code} released", bed);
    }

    /// <summary>Statuses an administrator may set directly on this bed (occupied beds change only by discharge or transfer).</summary>
    public static IReadOnlyList<BedStatus> AllowedStatuses(Bed b) => b.Status switch
    {
        BedStatus.Occupied => [BedStatus.Occupied],
        BedStatus.Reserved when b.ReservedFor is not null => [BedStatus.Reserved, BedStatus.Available],
        _ => [BedStatus.Available, BedStatus.Reserved, BedStatus.Cleaning, BedStatus.Maintenance, BedStatus.Unavailable],
    };

    public string? SetBedStatus(Bed bed, BedStatus status, string? note = null)
    {
        if (bed.Status == status) return null;
        if (bed.Status == BedStatus.Occupied) return "Discharge or transfer the patient first.";
        if (bed.Status == BedStatus.Reserved && bed.ReservedFor is not null && status != BedStatus.Available)
            return "Release the reservation first.";
        switch (status)
        {
            case BedStatus.Occupied:
                return "Admit a patient from the arrivals board or the transfer workspace.";
            case BedStatus.Reserved:
                Reserve(bed, null, note ?? "Held by bed management");
                break;
            case BedStatus.Available:
                if (bed.Status == BedStatus.Reserved) { ReleaseReservation(bed); break; }
                Turnover.RemoveAll(j => j.Bed == bed);
                SetStatus(bed, BedStatus.Available);
                bed.Note = null;
                bed.ExpectedFree = null;
                AddLog(Now, LogKind.Status, $"{bed.Code} marked available", bed);
                break;
            case BedStatus.Cleaning:
                BeginTurnover(bed, "");
                AddLog(Now, LogKind.Housekeeping, $"{bed.Code} sent for cleaning", bed);
                break;
            case BedStatus.Maintenance:
                Turnover.RemoveAll(j => j.Bed == bed);
                SetStatus(bed, BedStatus.Maintenance);
                bed.Note = note ?? "Reported by bed management";
                bed.ExpectedFree = Now.AddHours(4);
                AddLog(Now, LogKind.Maintenance, $"{bed.Code} out of use: {bed.Note.ToLowerInvariant()}", bed);
                break;
            case BedStatus.Unavailable:
                Turnover.RemoveAll(j => j.Bed == bed);
                SetStatus(bed, BedStatus.Unavailable);
                bed.Note = note ?? "Temporarily unavailable";
                bed.ExpectedFree = null;
                AddLog(Now, LogKind.Status, $"{bed.Code} made temporarily unavailable", bed);
                break;
        }
        Notify();
        return null;
    }

    public void RecordActivity(Room room, Bed? bed, string kind, string task, string note)
    {
        var text = string.IsNullOrWhiteSpace(note) ? task : $"{task}: {note.Trim()}";
        Activities.Insert(0, new RoomActivity { Time = Now, RoomCode = room.Code, BedCode = bed?.Code, Kind = kind, Text = text });
        AddLog(Now, kind == "Maintenance" ? LogKind.Maintenance : LogKind.Housekeeping, $"{bed?.Code ?? room.Code}: {text}", bed ?? room.Beds.FirstOrDefault());
        Notify();
    }

    public Transfer CreateTransfer(Patient p, Bed to, string escort, string reason, bool simulated = false)
    {
        var from = p.Bed!;
        var t = new Transfer
        {
            Id = $"TR-{++_transferSerial:0000}", Patient = p, From = from, To = to, CreatedAt = Now,
            Escort = escort, Reason = reason,
            HandoverFrom = $"{from.Ward.Name} nurse in charge",
            HandoverTo = $"{to.Ward.Name} nurse in charge",
            DurationMinutes = 10 + Math.Abs(from.Floor.Level - to.Floor.Level) * 2.5 + _rng.Range(2, 8),
        };
        Transfers.Add(t);
        Reserve(to, p, simulated ? reason : $"Transfer {t.Id}", log: false);
        AddLog(Now, LogKind.Transfer, $"{t.Id}: {to.Code} reserved for {p.Id} from {from.Code}{(simulated ? " (simulated)" : "")}", to);
        Notify();
        return t;
    }

    public void StartTransfer(Transfer t)
    {
        if (t.State != TransferState.Reserved) return;
        t.State = TransferState.InTransit;
        t.StartedAt = Now;
        t.Progress = 0;
        t.Patient.State = PatientState.InTransit;
        t.Patient.Revision++;
        AddLog(Now, LogKind.Transfer, $"{t.Id}: {t.Patient.Id} leaving {t.From.Code} for {t.To.Code} with {t.Escort.ToLowerInvariant()}", t.From);
        Notify();
    }

    public void CancelTransfer(Transfer t)
    {
        if (t.State is TransferState.Completed or TransferState.Cancelled) return;
        bool wasMoving = t.State == TransferState.InTransit;
        t.State = TransferState.Cancelled;
        t.Patient.State = PatientState.Admitted;
        t.Patient.Bed = t.From;
        if (t.To.ReservedFor == t.Patient)
        {
            t.To.ReservedFor = null;
            t.To.ReservationNote = null;
            SetStatus(t.To, t.To.Ward.IsClosed ? BedStatus.Unavailable : BedStatus.Available);
        }
        AddLog(Now, LogKind.Transfer, $"{t.Id} cancelled{(wasMoving ? ", patient returned to " + t.From.Code : "")}", t.From);
        Notify();
    }

    void CompleteTransfer(Transfer t)
    {
        var p = t.Patient;
        t.State = TransferState.Completed;
        t.CompletedAt = Now;
        var from = t.From;
        from.Patient = null;
        if (OpenStays.Remove(p, out var ep)) { ep.End = Now; }
        BeginTurnover(from, p.Id);
        // The patient's record continues on the destination ward.
        t.To.ReservedFor = null;
        t.To.ReservationNote = null;
        t.To.Patient = p;
        p.Bed = t.To;
        p.Department = t.To.Department;
        p.State = PatientState.Admitted;
        p.Revision++;
        if (p.ExpectedDischarge is null || p.ExpectedDischarge < Now.AddHours(6)) p.ExpectedDischarge = Now.AddDays(_rng.Range(1, 4));
        SetStatus(t.To, BedStatus.Occupied);
        var ep2 = new Episode { Bed = t.To, Kind = EpisodeKind.Stay, Start = Now, End = p.ExpectedDischarge.Value, PatientId = p.Id, PatientName = p.Name, Source = 4, Destination = 0 };
        History.Add(ep2);
        OpenStays[p] = ep2;
        AddLog(Now, LogKind.Transfer, $"{t.Id} complete: {p.Id} settled in {t.To.Code}, {t.To.Ward.Name}", t.To);
    }

    public void MarkArrived(Patient p)
    {
        if (p.State != PatientState.Expected) return;
        p.ScheduledArrival = Now;
        p.State = p.Bed is not null ? PatientState.Arrived : PatientState.AwaitingBed;
        p.Revision++;
        if (p.Bed is not null) _admitAt[p] = Now.AddMinutes(10);
        AddLog(Now, LogKind.Arrival, $"{p.Id} marked as arrived", p.Bed);
        Notify();
    }

    public void AssignArrival(Patient p, Bed bed)
    {
        if (bed.Status != BedStatus.Available && bed.ReservedFor != p) return;
        if (p.Bed is { } old && old != bed && old.ReservedFor == p) ReleaseReservation(old);
        Reserve(bed, p, "Assigned by bed management");
        if (p.State == PatientState.AwaitingBed) { p.State = PatientState.Arrived; _admitAt[p] = Now.AddMinutes(_rng.Range(8, 20)); }
        p.Revision++;
        Notify();
    }

    public void AdmitNow(Patient p)
    {
        if (p.Bed is null || p.State is PatientState.Admitted) return;
        _admitAt.Remove(p);
        Admit(p, p.Bed);
        Notify();
    }

    public void DelayArrival(Patient p, int minutes)
    {
        if (p.State != PatientState.Expected || p.ScheduledArrival is null) return;
        p.ScheduledArrival = p.ScheduledArrival.Value.AddMinutes(minutes);
        p.Revision++;
        AddLog(Now, LogKind.Arrival, $"{p.Id} arrival moved to {p.ScheduledArrival:HH:mm}", p.Bed);
        Notify();
    }

    public void CancelArrival(Patient p)
    {
        if (p.State is not (PatientState.Expected or PatientState.AwaitingBed or PatientState.Arrived)) return;
        if (p.Bed is { } b && b.ReservedFor == p) ReleaseReservation(b);
        p.Bed = null;
        p.State = PatientState.Cancelled;
        p.Revision++;
        _admitAt.Remove(p);
        AddLog(Now, LogKind.Arrival, $"{p.Id} arrival cancelled", null);
        Notify();
    }

    public void ConfirmDischarge(Patient p)
    {
        if (p.State != PatientState.Admitted) return;
        if (p.ExpectedDischarge is null || p.ExpectedDischarge > Now.AddHours(3)) p.ExpectedDischarge = Now.AddHours(2);
        p.DepartureStatus = "Confirmed";
        p.Revision++;
        AddLog(Now, LogKind.Discharge, $"{p.Id} discharge confirmed for {p.ExpectedDischarge:HH:mm}", p.Bed);
        Notify();
    }

    public void BookTransport(Patient p)
    {
        if (p.State != PatientState.Admitted) return;
        p.DepartureStatus = "Transport booked";
        p.Revision++;
        AddLog(Now, LogKind.Discharge, $"Transport booked for {p.Id} ({p.Transport.ToString().ToLowerInvariant()})", p.Bed);
        Notify();
    }

    public void DischargeNow(Patient p)
    {
        if (p.State != PatientState.Admitted) return;
        if (Transfers.Any(t => t.Patient == p && t.State is TransferState.Reserved or TransferState.InTransit)) return;
        Discharge(p);
        Notify();
    }

    public void AssignHousekeeper(TurnoverJob job, Housekeeper hk)
    {
        if (job.Stage != TurnoverStage.AwaitingClean || !IsOnShift(hk)) return;
        if (hk.Job is { Stage: TurnoverStage.AwaitingClean } other) { other.Housekeeper = null; }
        else if (hk.Job is not null) return;
        if (job.Housekeeper is { } prev && prev.Job == job) prev.Job = null;
        job.Housekeeper = hk;
        hk.Job = job;
        AddLog(Now, LogKind.Housekeeping, $"{hk.Name} assigned to {job.Bed.Code} by bed management", job.Bed);
        StepTurnover(0, _rng);
        Notify();
    }

    public void CompleteInspection(TurnoverJob job)
    {
        if (job.Stage != TurnoverStage.Inspection) return;
        job.InspectMinutes = 0;
        StepTurnover(0, _rng);
        Notify();
    }

    public void SetWardClosed(Ward ward, bool closed)
    {
        if (ward.IsClosed == closed) return;
        ward.IsClosed = closed;
        foreach (var b in ward.Beds)
        {
            if (closed && b.Status is BedStatus.Available or BedStatus.Reserved)
            {
                if (b.ReservedFor is not null) ReleaseReservation(b);
                SetStatus(b, BedStatus.Unavailable);
                b.Note = "Ward temporarily closed";
            }
            else if (!closed && b.Status == BedStatus.Unavailable)
            {
                SetStatus(b, BedStatus.Available);
                b.Note = null;
            }
        }
        AddLog(Now, LogKind.Status, closed ? $"{ward.Name} temporarily closed to admissions" : $"{ward.Name} reopened", ward.Beds.FirstOrDefault());
        Notify();
    }

    public void Touch() => Notify();

    // ================================================================== queries

    public int Count(BedStatus s) => Hospital.Beds.Count(b => b.Status == s);
    public int Count(IEnumerable<Bed> beds, BedStatus s) => beds.Count(b => b.Status == s);
    public double Occupancy(IEnumerable<Bed> beds)
    {
        int open = 0, occ = 0;
        foreach (var b in beds)
        {
            if (b.Status == BedStatus.Unavailable) continue;
            open++;
            if (b.Status is BedStatus.Occupied or BedStatus.Reserved) occ++;
        }
        return open == 0 ? 0 : (double)occ / open;
    }

    public IEnumerable<Patient> Arrivals => Patients.Where(p =>
        p.State is PatientState.Expected or PatientState.Arrived or PatientState.AwaitingBed
        || (p.State == PatientState.Admitted && p.AdmittedAt > Now.AddHours(-3) && p.ScheduledArrival is not null)
        || (p.State == PatientState.Cancelled && p.ScheduledArrival > Now.AddHours(-3)));

    public IEnumerable<Patient> Departures => Patients.Where(p =>
        (p.State is PatientState.Admitted && p.ExpectedDischarge is { } d && d < Now.AddHours(20))
        || (p.State == PatientState.Departed && p.DepartedAt > Now.AddHours(-4)));

    public IEnumerable<Patient> InHouse => Patients.Where(p => p.State is PatientState.Admitted or PatientState.InTransit && p.Bed is not null);

    public Transfer? ActiveTransfer(Patient p) => Transfers.FirstOrDefault(t => t.Patient == p && t.State is TransferState.Reserved or TransferState.InTransit);

    // ================================================================== persistence

    public SimSnapshot Snapshot()
    {
        var s = new SimSnapshot
        {
            Scenario = Scenario.Id, Now = Now, Speed = Speed, Arrivals = ArrivalsPerHour, Discharge = DischargeActivity,
            Housekeeping = HousekeepingMinutes, AutoAssign = AutoAssign, Paused = Paused,
            ClosedWards = Hospital.Wards.Where(w => w.IsClosed).Select(w => w.Code).ToList(),
            PatientSerial = _patientSerial, TransferSerial = _transferSerial,
        };
        var ids = new Dictionary<Patient, int>();
        foreach (var p in Patients)
        {
            ids[p] = s.Patients.Count;
            s.Patients.Add(new PatientDto
            {
                Id = p.Id, Name = p.Name, Age = p.Age, Dept = p.Department.Code, Team = p.CareTeam, Source = p.Source, Kin = p.NextOfKin,
                Transport = (int)p.Transport, Language = p.Language, State = (int)p.State, Bed = p.Bed?.Code, Scheduled = p.ScheduledArrival,
                Admitted = p.AdmittedAt, Expected = p.ExpectedDischarge, Destination = p.DischargeDestination, Departed = p.DepartedAt,
                DepartureStatus = p.DepartureStatus, Notes = p.Notes,
                AdmitAt = _admitAt.TryGetValue(p, out var at) ? at : null,
            });
        }
        foreach (var b in Hospital.Beds)
            s.Beds.Add(new BedDto
            {
                Code = b.Code, Status = (int)b.Status, Since = b.StatusSince, Patient = b.Patient is { } bp && ids.TryGetValue(bp, out var pi) ? pi : -1,
                Reserved = b.ReservedFor is { } rp && ids.TryGetValue(rp, out var ri) ? ri : -1, ReservationNote = b.ReservationNote,
                ExpectedFree = b.ExpectedFree, Note = b.Note,
            });
        foreach (var t in Transfers.Where(t => t.State is TransferState.Reserved or TransferState.InTransit || t.CompletedAt > Now.AddHours(-6)))
        {
            if (!ids.TryGetValue(t.Patient, out var tp)) continue;
            s.Transfers.Add(new TransferDto
            {
                Id = t.Id, Patient = tp, From = t.From.Code, To = t.To.Code, State = (int)t.State, Created = t.CreatedAt, Started = t.StartedAt,
                Completed = t.CompletedAt, Progress = t.Progress, Escort = t.Escort, Notes = t.Notes, Reason = t.Reason, Duration = t.DurationMinutes,
                HandoverFrom = t.HandoverFrom, HandoverTo = t.HandoverTo,
            });
        }
        foreach (var j in Turnover)
            s.Turnover.Add(new TurnoverDto
            {
                Bed = j.Bed.Code, Stage = (int)j.Stage, Discharged = j.DischargedAt, StageStarted = j.StageStarted, CleanStarted = j.CleanStarted,
                InspectionStarted = j.InspectionStarted, Ready = j.ReadyAt, CleanMinutes = j.CleanMinutes, InspectMinutes = j.InspectMinutes,
                Housekeeper = j.Housekeeper is { } hk ? Housekeepers.IndexOf(hk) : -1, PatientId = j.PatientId,
            });
        foreach (var hk in Housekeepers) s.HousekeeperCompleted.Add(hk.Completed);
        foreach (var a in Activities.Take(200)) s.Activities.Add(new ActivityDto { Time = a.Time, Room = a.RoomCode, Bed = a.BedCode, Kind = a.Kind, Text = a.Text });
        foreach (var l in Log.Take(160)) s.Log.Add(new LogDto { Time = l.Time, Kind = (int)l.Kind, Text = l.Text, Bed = l.BedCode });
        return s;
    }

    /// <summary>Restores a saved session: the scenario's history is regenerated, then the saved live state is laid over it.</summary>
    public bool Restore(SimSnapshot s)
    {
        var sc = Scenario.All.FirstOrDefault(x => x.Id == s.Scenario);
        if (sc is null || s.Beds.Count != Hospital.Beds.Count) return false;
        Load(sc);
        Patients.Clear();
        Transfers.Clear();
        Turnover.Clear();
        Activities.Clear();
        Log.Clear();
        OpenStays.Clear();
        _admitAt.Clear();
        foreach (var hk in Housekeepers) hk.Job = null;

        Now = s.Now;
        Speed = s.Speed; ArrivalsPerHour = s.Arrivals; DischargeActivity = s.Discharge; HousekeepingMinutes = s.Housekeeping;
        AutoAssign = s.AutoAssign; Paused = s.Paused;
        _patientSerial = s.PatientSerial; _transferSerial = s.TransferSerial;
        foreach (var w in Hospital.Wards) w.IsClosed = s.ClosedWards.Contains(w.Code);

        var pats = new List<Patient>();
        foreach (var d in s.Patients)
        {
            if (!Hospital.DeptByCode.TryGetValue(d.Dept, out var dept)) dept = Hospital.Departments[0];
            var p = new Patient
            {
                Id = d.Id, Name = d.Name, Age = d.Age, Department = dept, CareTeam = d.Team, Source = d.Source, NextOfKin = d.Kin,
                Transport = (TransportNeed)d.Transport, Language = d.Language, State = (PatientState)d.State, ScheduledArrival = d.Scheduled,
                AdmittedAt = d.Admitted, ExpectedDischarge = d.Expected, DischargeDestination = d.Destination, DepartedAt = d.Departed,
                DepartureStatus = d.DepartureStatus, Notes = d.Notes,
            };
            if (d.Bed is not null && Hospital.BedByCode.TryGetValue(d.Bed, out var pb)) p.Bed = pb;
            if (d.AdmitAt is { } at) _admitAt[p] = at;
            pats.Add(p);
            Patients.Add(p);
        }
        foreach (var bd in s.Beds)
        {
            if (!Hospital.BedByCode.TryGetValue(bd.Code, out var b)) continue;
            b.Status = (BedStatus)bd.Status;
            b.PreviousStatus = b.Status;
            b.StatusSince = bd.Since;
            b.Patient = bd.Patient >= 0 && bd.Patient < pats.Count ? pats[bd.Patient] : null;
            b.ReservedFor = bd.Reserved >= 0 && bd.Reserved < pats.Count ? pats[bd.Reserved] : null;
            b.ReservationNote = bd.ReservationNote;
            b.ExpectedFree = bd.ExpectedFree;
            b.Note = bd.Note;
            b.ChangedTick = -100000;
            b.Revision++;
            if (b.Patient is { } op && b.Status == BedStatus.Occupied)
            {
                var ep = new Episode { Bed = b, Kind = EpisodeKind.Stay, Start = op.AdmittedAt ?? b.StatusSince, End = op.ExpectedDischarge ?? Now.AddDays(1), PatientId = op.Id, PatientName = op.Name };
                History.Add(ep);
                OpenStays[op] = ep;
            }
        }
        foreach (var td in s.Transfers)
        {
            if (td.Patient < 0 || td.Patient >= pats.Count) continue;
            if (!Hospital.BedByCode.TryGetValue(td.From, out var f) || !Hospital.BedByCode.TryGetValue(td.To, out var to)) continue;
            Transfers.Add(new Transfer
            {
                Id = td.Id, Patient = pats[td.Patient], From = f, To = to, State = (TransferState)td.State, CreatedAt = td.Created,
                StartedAt = td.Started, CompletedAt = td.Completed, Progress = td.Progress, Escort = td.Escort, Notes = td.Notes,
                Reason = td.Reason, DurationMinutes = td.Duration, HandoverFrom = td.HandoverFrom, HandoverTo = td.HandoverTo,
            });
        }
        foreach (var jd in s.Turnover)
        {
            if (!Hospital.BedByCode.TryGetValue(jd.Bed, out var b)) continue;
            var job = new TurnoverJob
            {
                Bed = b, Stage = (TurnoverStage)jd.Stage, DischargedAt = jd.Discharged, StageStarted = jd.StageStarted, CleanStarted = jd.CleanStarted,
                InspectionStarted = jd.InspectionStarted, ReadyAt = jd.Ready, CleanMinutes = jd.CleanMinutes, InspectMinutes = jd.InspectMinutes, PatientId = jd.PatientId,
            };
            if (jd.Housekeeper >= 0 && jd.Housekeeper < Housekeepers.Count)
            {
                job.Housekeeper = Housekeepers[jd.Housekeeper];
                if (job.Stage is TurnoverStage.AwaitingClean or TurnoverStage.Cleaning) Housekeepers[jd.Housekeeper].Job = job;
            }
            Turnover.Add(job);
            Estimate(job);
        }
        // The hours between the scenario start and the saved time are filled from the restored bed states.
        while (Now >= _lastSample.AddHours(1)) { _lastSample = _lastSample.AddHours(1); History.AppendSample(Hospital); }
        for (int i = 0; i < s.HousekeeperCompleted.Count && i < Housekeepers.Count; i++) Housekeepers[i].Completed = s.HousekeeperCompleted[i];
        foreach (var a in s.Activities) Activities.Add(new RoomActivity { Time = a.Time, RoomCode = a.Room, BedCode = a.Bed, Kind = a.Kind, Text = a.Text });
        foreach (var l in s.Log) Log.Add(new LogEntry { Time = l.Time, Kind = (LogKind)l.Kind, Text = l.Text, BedCode = l.Bed, DepartmentCode = l.Bed is not null && Hospital.BedByCode.TryGetValue(l.Bed, out var lb) ? lb.Room.Department?.Code : null });
        Revision++;
        Reloaded?.Invoke();
        Changed?.Invoke();
        return true;
    }
}
