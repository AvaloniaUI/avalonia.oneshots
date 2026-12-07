using System;
using System.Collections.Generic;
using System.Linq;

namespace TheatreOps.Models;

public enum Scenario
{
    QuietMorning,
    FullDepartment,
    Delays,
    EquipmentOutage,
    EndOfDay
}

public sealed record ConflictInfo(Procedure Procedure, string Kind, string Text);

public sealed class TheatreSnapshot
{
    public required Theatre Theatre { get; init; }
    public required TheatreStatus Status { get; init; }
    public Procedure? Current { get; init; }
    public Procedure? Next { get; init; }
    public double AvailableAt { get; init; }
    public int Completed { get; init; }
    public int Remaining { get; init; }
}

public sealed class HistoryTheatreDay
{
    public required int Theatre { get; init; }
    public double ProcedureMinutes { get; set; }
    public double PrepMinutes { get; set; }
    public double TurnaroundMinutes { get; set; }
    public double IdleMinutes { get; set; }
    public int Cases { get; set; }
    public List<(double Start, double End, int Kind, Speciality Spec)> Segments { get; } = new();
}

public sealed class HistoryDay
{
    public required DateTime Date { get; init; }
    public List<HistoryTheatreDay> Theatres { get; } = new();
    public List<(Speciality Spec, double Minutes)> Durations { get; } = new();
    public List<(Speciality Spec, double Minutes)> Turnarounds { get; } = new();
    public double MedianTurnaround { get; set; }
    public int Cases => Theatres.Sum(t => t.Cases);
    public string Note { get; set; } = "";
}

/// <summary>
/// The single scheduling model. Every workspace reads from it so occupancy, equipment,
/// personnel and statistics stay in step.
/// </summary>
public sealed class Hospital
{
    public const double DayStart = 7 * 60;
    public const double DayEnd = 21 * 60;
    public const double SessionEnd = 20 * 60;

    public required Scenario Scenario { get; init; }
    public required double ScenarioStart { get; init; }
    public required DateTime Date { get; init; }
    public required List<Speciality> Specialities { get; init; }
    public required List<Theatre> Theatres { get; init; }
    public required List<StaffMember> Staff { get; init; }
    public required List<SurgicalTeam> Teams { get; init; }
    public required List<EquipmentItem> Equipment { get; init; }
    public required List<Procedure> Procedures { get; init; }
    public required List<HistoryDay> History { get; init; }
    public required List<FeedEvent> ScriptedEvents { get; init; }

    public List<ConflictInfo> Conflicts { get; } = new();
    /// <summary>Bumped on every edit to the schedule.</summary>
    public int Version { get; private set; }
    /// <summary>Bumped on every recompute, including the clock revealing overruns.</summary>
    public int Revision { get; private set; }
    public double ModelTime { get; private set; } = DayStart;
    public bool HasHiddenDelays => Procedures.Any(p => p.OverrunMinutes > 0 || p.LateStartMinutes > 0);

    public event Action? Changed;

    /// <summary>Re-evaluate overruns and late arrivals at a new clock time.</summary>
    public void AdvanceTo(double now)
    {
        ModelTime = now;
        if (HasHiddenDelays) Recompute(notify: false, structural: false);
    }

    public void Recompute(bool notify = true, bool structural = true)
    {
        var now = ModelTime;
        foreach (var t in Theatres)
        {
            t.Cases.Sort((a, b) => a.Start.CompareTo(b.Start));
            double prevEnd = double.MinValue;
            Procedure? prev = null;
            foreach (var c in t.Cases)
            {
                c.ConflictNotes.Clear();
                c.HasTheatreConflict = false;
                c.HasTeamConflict = false;
                c.HasEquipmentConflict = false;
                c.RevealedLate = now <= c.Start ? 0 : Math.Min(c.LateStartMinutes, now - c.Start);
                c.EffectiveStart = Math.Max(c.Start + c.RevealedLate, prevEnd);
                var plannedSurgeryEnd = c.EffectiveStart + c.PrepMinutes + c.DurationMinutes;
                c.RevealedOverrun = now <= plannedSurgeryEnd ? 0 : Math.Min(c.OverrunMinutes, now - plannedSurgeryEnd);
                prevEnd = c.EffectiveEnd;
                prev = c;
            }
        }

        foreach (var t in Theatres)
        {
            for (var i = 1; i < t.Cases.Count; i++)
            {
                var a = t.Cases[i - 1];
                var b = t.Cases[i];
                if (b.Start < a.PlannedEnd - 0.5)
                {
                    var overlap = a.PlannedEnd - b.Start;
                    a.HasTheatreConflict = b.HasTheatreConflict = true;
                    a.ConflictNotes.Add($"Overlaps {b.Id} in {t.Name} by {Clock.Duration(overlap)}");
                    b.ConflictNotes.Add($"Overlaps {a.Id} in {t.Name} by {Clock.Duration(overlap)}");
                }
            }
        }

        // Overlapping personnel assignments.
        var byStaff = new Dictionary<StaffMember, List<Procedure>>();
        foreach (var p in Procedures)
        foreach (var s in p.Staff)
        {
            if (!byStaff.TryGetValue(s, out var list)) byStaff[s] = list = new List<Procedure>();
            list.Add(p);
        }

        foreach (var (staff, list) in byStaff)
        {
            list.Sort((a, b) => a.EffectiveStart.CompareTo(b.EffectiveStart));
            for (var i = 0; i < list.Count; i++)
            for (var j = i + 1; j < list.Count; j++)
            {
                var a = list[i];
                var b = list[j];
                if (b.EffectiveStart >= a.SurgeryEnd) break;
                a.HasTeamConflict = b.HasTeamConflict = true;
                a.ConflictNotes.Add($"{staff.ShortName} also assigned to {b.Id} ({b.Theatre.Name})");
                b.ConflictNotes.Add($"{staff.ShortName} also assigned to {a.Id} ({a.Theatre.Name})");
            }
        }

        // Equipment double bookings and outages.
        foreach (var item in Equipment)
        {
            item.Reservations.Clear();
        }
        foreach (var p in Procedures)
        foreach (var e in p.Equipment)
            e.Reservations.Add(p);

        foreach (var item in Equipment)
        {
            var list = item.Reservations;
            list.Sort((a, b) => a.EffectiveStart.CompareTo(b.EffectiveStart));
            for (var i = 0; i < list.Count; i++)
            {
                var a = list[i];
                for (var j = i + 1; j < list.Count; j++)
                {
                    var b = list[j];
                    if (b.EffectiveStart >= a.SurgeryEnd + item.ReprocessMinutes) break;
                    a.HasEquipmentConflict = b.HasEquipmentConflict = true;
                    a.ConflictNotes.Add($"{item.Id} double-booked with {b.Id}");
                    b.ConflictNotes.Add($"{item.Id} double-booked with {a.Id}");
                }

                foreach (var o in item.Outages)
                {
                    if (o.Start < a.SurgeryEnd && o.End > a.EffectiveStart)
                    {
                        a.HasEquipmentConflict = true;
                        a.ConflictNotes.Add($"{item.Id} unavailable {Clock.Format(o.Start)}–{Clock.Format(o.End)}: {o.Reason}");
                    }
                }
            }
        }

        Conflicts.Clear();
        foreach (var p in Procedures.OrderBy(p => p.EffectiveStart))
        {
            foreach (var note in p.ConflictNotes.Distinct())
            {
                var kind = note.StartsWith("Overlaps") ? "Theatre" : note.Contains("assigned") ? "Team" : "Equipment";
                Conflicts.Add(new ConflictInfo(p, kind, note));
            }
        }

        if (structural) Version++;
        Revision++;
        if (notify) Changed?.Invoke();
    }

    public int ConflictedCaseCount => Procedures.Count(p => p.HasConflict);

    public TheatreSnapshot Snapshot(Theatre t, double now)
    {
        Procedure? current = null;
        Procedure? next = null;
        var completed = 0;
        foreach (var c in t.Cases.OrderBy(c => c.EffectiveStart))
        {
            if (now >= c.EffectiveEnd) { completed++; continue; }
            if (now >= c.EffectiveStart && current == null) { current = c; continue; }
            if (now < c.EffectiveStart && next == null) next = c;
        }

        TheatreStatus status;
        double availableAt;
        if (current != null)
        {
            status = current.PhaseAt(now) switch
            {
                CasePhase.Preparing => TheatreStatus.Preparing,
                CasePhase.InSurgery => TheatreStatus.InSurgery,
                CasePhase.Handover => TheatreStatus.Handover,
                CasePhase.Cleaning => TheatreStatus.Cleaning,
                _ => TheatreStatus.Available
            };
            availableAt = current.EffectiveEnd;
        }
        else if (next != null)
        {
            status = next.EffectiveStart - now <= 30 ? TheatreStatus.Turnaround : TheatreStatus.Available;
            availableAt = now;
        }
        else
        {
            status = now >= SessionEnd || (t.Cases.Count > 0 && completed == t.Cases.Count && now > 17 * 60) ? TheatreStatus.Closed : TheatreStatus.Available;
            availableAt = now;
        }

        return new TheatreSnapshot
        {
            Theatre = t,
            Status = status,
            Current = current,
            Next = next,
            AvailableAt = availableAt,
            Completed = completed,
            Remaining = t.Cases.Count - completed
        };
    }

    public EquipmentState EquipmentStateAt(EquipmentItem item, double t, double now)
    {
        foreach (var o in item.Outages)
            if (t >= o.Start && t < o.End) return EquipmentState.Maintenance;

        foreach (var r in item.Reservations)
        {
            if (t >= r.EffectiveStart && t < r.SurgeryEnd)
                return t <= now ? EquipmentState.InUse : EquipmentState.Reserved;
            if (t >= r.SurgeryEnd && t < r.SurgeryEnd + item.ReprocessMinutes)
                return EquipmentState.Cleaning;
        }

        return EquipmentState.Available;
    }

    public bool EquipmentConflicted(EquipmentItem item) => item.Reservations.Any(r => r.HasEquipmentConflict && r.ConflictNotes.Any(n => n.Contains(item.Id)));

    public Procedure? NextReservation(EquipmentItem item, double now) =>
        item.Reservations.Where(r => r.SurgeryEnd > now).OrderBy(r => r.EffectiveStart).FirstOrDefault();

    public IEnumerable<Procedure> AssignmentsFor(StaffMember s) =>
        Procedures.Where(p => p.Staff.Contains(s)).OrderBy(p => p.EffectiveStart);

    public string StaffActivityAt(StaffMember s, double now, out Procedure? procedure)
    {
        procedure = null;
        if (now < s.ShiftStart || now >= s.ShiftEnd) return "Off shift";
        foreach (var b in s.Breaks)
            if (now >= b.Start && now < b.End) return b.Label;
        foreach (var p in AssignmentsFor(s))
        {
            if (now >= p.EffectiveStart && now < p.HandoverEnd)
            {
                procedure = p;
                return $"{p.Theatre.Name} · {p.PhaseAt(now) switch { CasePhase.Preparing => "preparing", CasePhase.InSurgery => "in surgery", CasePhase.Handover => "handover", _ => "on duty" }}";
            }
        }
        return "Available";
    }

    public Procedure? Find(string id) => Procedures.FirstOrDefault(p => p.Id == id);
    public Theatre? FindTheatre(int number) => Theatres.FirstOrDefault(t => t.Number == number);
    public EquipmentItem? FindEquipment(string id) => Equipment.FirstOrDefault(e => e.Id == id);

    // ----- Edits -----

    public void MoveCase(Procedure p, Theatre theatre, double start)
    {
        if (p.Theatre != theatre)
        {
            p.Theatre.Cases.Remove(p);
            theatre.Cases.Add(p);
            p.Theatre = theatre;
        }
        p.Start = start;
        Recompute();
    }

    public void SetDuration(Procedure p, double minutes)
    {
        p.DurationMinutes = Math.Max(10, minutes);
        Recompute();
    }

    public void SetEquipment(Procedure p, EquipmentItem item, bool assigned)
    {
        if (assigned && !p.Equipment.Contains(item)) p.Equipment.Add(item);
        if (!assigned) p.Equipment.Remove(item);
        Recompute();
    }

    public void SetOutage(EquipmentItem item, (double, double, string)? outage, (double, double, string)? remove)
    {
        if (remove is { } r) item.Outages.Remove(r);
        if (outage is { } o) item.Outages.Add(o);
        Recompute();
    }

    // ----- Feed -----

    public List<FeedEvent> FeedUpTo(double now, int max = 60)
    {
        var events = new List<FeedEvent>(256);
        foreach (var p in Procedures)
        {
            var spec = p.Speciality.Color;
            void Add(double t, string cat, string title, string detail, FeedKind kind, string target, Avalonia.Media.Color c)
            {
                if (t <= now) events.Add(new FeedEvent { Time = t, Category = cat, Title = title, Detail = detail, Kind = kind, TargetId = target, Accent = c });
            }

            Add(p.EffectiveStart, "Preparation", $"{p.Theatre.Name} · anaesthesia started", $"{p.Id} {p.Name} · {p.Anaesthetist.ShortName}", FeedKind.Procedure, p.Id, Palette.CobaltMid);
            Add(p.SurgeryStart, "Procedure", $"{p.Name} under way", $"{p.Id} · {p.Theatre.Name} · {p.Surgeon.ShortName}", FeedKind.Procedure, p.Id, spec);
            if (p.SlipMinutes >= 10)
                Add(p.Start + 10, "Delay", $"{p.Id} delayed {Clock.Duration(p.SlipMinutes)}", $"{p.Theatre.Name} · {p.DelayReason ?? "previous case running long"}", FeedKind.Procedure, p.Id, Palette.Alert);
            var plannedSurgeryEnd = p.SurgeryStart + p.DurationMinutes;
            if (p.OverrunMinutes >= 10)
                Add(plannedSurgeryEnd + 5, "Delay", $"{p.Theatre.Name} running over", $"{p.Id} {p.Name} past estimate · revised finish {Clock.Format(p.SurgeryEnd)}", FeedKind.Theatre, p.Theatre.Number.ToString(), Palette.Alert);
            Add(p.SurgeryEnd, "Procedure", $"{p.Id} complete", $"{p.Name} · {p.Theatre.Name} · {Clock.Duration(p.ActualDuration)}", FeedKind.Procedure, p.Id, spec);
            Add(p.HandoverEnd, "Recovery", $"Handed to recovery", $"{p.Id} from {p.Theatre.Name} to Recovery bay {1 + (p.Theatre.Number * 3 + p.Patient.Age) % 8}", FeedKind.Procedure, p.Id, Palette.CobaltMid);
            var nextCase = p.Theatre.Cases.FirstOrDefault(c => c.EffectiveStart >= p.EffectiveEnd - 0.1 && c != p);
            var availability = nextCase == null ? "list complete" : $"next {nextCase.Id} at {Clock.Format(nextCase.EffectiveStart)}";
            Add(p.EffectiveEnd, "Cleaning", $"{p.Theatre.Name} cleaned · available", $"Turnaround clean complete · {availability}", FeedKind.Theatre, p.Theatre.Number.ToString(), Palette.ApricotDeep);
        }

        foreach (var item in Equipment)
        foreach (var o in item.Outages)
        {
            if (o.Start <= now)
                events.Add(new FeedEvent { Time = o.Start, Category = "Equipment", Title = $"{item.Id} unavailable", Detail = $"{item.Model} · {o.Reason}", Kind = FeedKind.Equipment, TargetId = item.Id, Accent = Palette.Alert });
            if (o.End <= now)
                events.Add(new FeedEvent { Time = o.End, Category = "Equipment", Title = $"{item.Id} back in service", Detail = $"{item.Model} released by clinical engineering", Kind = FeedKind.Equipment, TargetId = item.Id, Accent = Palette.CobaltMid });
        }

        foreach (var e in ScriptedEvents)
            if (e.Time <= now) events.Add(e);

        events.Sort((a, b) => b.Time.CompareTo(a.Time));
        if (events.Count > max) events.RemoveRange(max, events.Count - max);
        return events;
    }
}
