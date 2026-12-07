using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.ViewModels;

/// <summary>Keeps an observable collection in step with a list of keys, reusing row objects so selection and scroll survive.</summary>
public static class ListSync
{
    public static void Sync<TKey, TRow>(ObservableCollection<TRow> target, IList<TKey> keys, Func<TRow, TKey> keyOf, Func<TKey, TRow> create)
        where TKey : notnull
    {
        var wanted = new HashSet<TKey>(keys);
        for (int i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(keyOf(target[i]))) target.RemoveAt(i);
        var existing = target.ToDictionary(keyOf);
        for (int i = 0; i < keys.Count; i++)
        {
            var k = keys[i];
            if (existing.TryGetValue(k, out var row))
            {
                int at = target.IndexOf(row);
                if (at != i) target.Move(at, i);
            }
            else target.Insert(i, create(k));
        }
    }
}

public abstract class RowBase : ObservableObject
{
    /// <summary>Tells every binding on this row to read again.</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class StatusCount : RowBase
{
    public required BedStatus Status { get; init; }
    public string Label => StatusText.Of(Status);
    public int Count { get; set; }
    public IBrush Bedding => Palette.Brush(Status == BedStatus.Available ? Color.Parse("#FFFFFF") : Palette.BeddingOf(Status));
    public IBrush Marker => Palette.Brush(Palette.MarkerOf(Status));
}

public sealed class DeptChip : RowBase
{
    public required Department Department { get; init; }
    public string Name => Department.Name;
    public string Code => Department.Code;
    public IBrush Tint => Department.TintBrush;
    public IBrush Deep => Department.DeepBrush;
    public int Free { get; set; }
    public int Total { get; set; }
    public string FreeText => $"{Free} free";
    public bool IsSelected { get; set; }
}

/// <summary>A floor in the building directory: its departments, capacity and occupancy.</summary>
public sealed class FloorRow : RowBase
{
    public required Floor Floor { get; init; }
    public required Simulation Sim { get; init; }
    public string Numeral => Floor.Numeral;
    public string Title => Floor.Title;
    public List<DeptChip> Departments { get; init; } = new();
    public int Capacity => Floor.Beds.Count;
    public int Occupied => Floor.Beds.Count(b => b.Status == BedStatus.Occupied);
    public int Available => Floor.Beds.Count(b => b.Status == BedStatus.Available);
    public string CapacityText => $"{Occupied}/{Capacity}";
    public string OccupancyText => $"{Sim.Occupancy(Floor.Beds):P0}";
    public string AvailableText => Available == 1 ? "1 bed free" : $"{Available} beds free";
    public bool IsCurrent { get; set; }
    public int Revision { get; set; }

    public void Update(int focus)
    {
        IsCurrent = focus == Floor.Level;
        foreach (var c in Departments)
        {
            c.Total = c.Department.Wards.Sum(w => w.Beds.Count);
            c.Free = Sim.FreeBeds(c.Department).Count();
            c.Refresh();
        }
        Revision++;
        Refresh();
    }
}

public sealed class PatientRow : RowBase
{
    public required Patient Patient { get; init; }
    public required Simulation Sim { get; init; }
    public string Id => Patient.Id;
    public string Name => Patient.Name;
    public string Initials => Patient.Initials;
    public string AgeText => $"{Patient.Age} y";
    public string Department => Patient.Department.Name;
    public IBrush Tint => Patient.Department.TintBrush;
    public IBrush Deep => Patient.Department.DeepBrush;
    public string BedText => Patient.Bed?.Code ?? "—";
    public string WardText => Patient.Bed is { } b ? b.Ward.Name : "No bed assigned";
    public string Source => Patient.Source;
    public string Transport => Patient.Transport switch { TransportNeed.Walking => "Walking", TransportNeed.Wheelchair => "Wheelchair", TransportNeed.Stretcher => "Stretcher", _ => "Cot" };
    public string StateText => Patient.State switch
    {
        PatientState.Expected => "Expected",
        PatientState.Arrived => "Arrived",
        PatientState.AwaitingBed => "Awaiting bed",
        PatientState.Admitted => "Admitted",
        PatientState.InTransit => "In transit",
        PatientState.Discharging => "Discharging",
        PatientState.Departed => "Departed",
        _ => "Cancelled",
    };
    public string ArrivalTime => Patient.ScheduledArrival?.ToString("HH:mm") ?? "--:--";
    public string DischargeTime => Patient.State == PatientState.Departed ? Patient.DepartedAt?.ToString("HH:mm") ?? "--:--" : Patient.ExpectedDischarge?.ToString("HH:mm") ?? "--:--";
    public string DischargeDay => Patient.ExpectedDischarge is { } d && d.Date != Sim.Now.Date ? d.ToString("ddd") : "";
    public string Destination => Patient.DischargeDestination ?? "—";
    public string DepartureStatus => Patient.DepartureStatus;
    public string StayText => Patient.AdmittedAt is { } a ? Fmt.Duration(Sim.Now - a) : "—";
    public bool CanAssign => Patient.State is PatientState.Expected or PatientState.AwaitingBed or PatientState.Arrived;
    public bool CanArrive => Patient.State == PatientState.Expected;
    public bool CanAdmit => Patient.State is PatientState.Arrived or PatientState.Expected && Patient.Bed is not null;
    public bool CanDelay => Patient.State == PatientState.Expected;
    public bool CanCancel => Patient.State is PatientState.Expected or PatientState.AwaitingBed or PatientState.Arrived;
    public bool CanDischarge => Patient.State == PatientState.Admitted && Sim.ActiveTransfer(Patient) is null;
    public bool CanConfirm => Patient.State == PatientState.Admitted && Patient.DepartureStatus == "Planned";
    public bool CanBook => Patient.State == PatientState.Admitted && Patient.DepartureStatus != "Transport booked";
    public bool IsDone => Patient.State is PatientState.Departed or PatientState.Cancelled;
    public IBrush StateBrush => Palette.Brush(Patient.State switch
    {
        PatientState.AwaitingBed => Color.Parse("#C2532F"),
        PatientState.Arrived => Color.Parse("#D8901A"),
        PatientState.Admitted => Color.Parse("#3FA672"),
        PatientState.InTransit => Color.Parse("#2E4E9E"),
        PatientState.Departed => Color.Parse("#8A90A5"),
        PatientState.Cancelled => Color.Parse("#8A90A5"),
        _ => Color.Parse("#4A5677"),
    });
    public int Revision { get; set; } = -1;
}

public sealed class TransferRow : RowBase
{
    public required Transfer Transfer { get; init; }
    public string Id => Transfer.Id;
    public string Patient => $"{Transfer.Patient.Id} · {Transfer.Patient.Name}";
    public string Initials => Transfer.Patient.Initials;
    public string From => Transfer.From.Code;
    public string To => Transfer.To.Code;
    public string FromWard => Transfer.From.Ward.Name;
    public string ToWard => Transfer.To.Ward.Name;
    public string StateText => Transfer.State switch
    {
        TransferState.Reserved => "Bed reserved",
        TransferState.InTransit => $"Moving · {Transfer.Progress:P0}",
        TransferState.Completed => "Settled",
        TransferState.Cancelled => "Cancelled",
        _ => "Proposed",
    };
    public double Progress => Transfer.State == TransferState.Completed ? 1 : Transfer.Progress;
    public bool CanStart => Transfer.State == TransferState.Reserved;
    public bool CanCancel => Transfer.State is TransferState.Reserved or TransferState.InTransit;
    public bool IsActive => Transfer.State is TransferState.Reserved or TransferState.InTransit;
    public IBrush StateBrush => Palette.Brush(Transfer.State switch
    {
        TransferState.Reserved => Palette.MarkerOf(BedStatus.Reserved),
        TransferState.InTransit => Palette.Ink,
        TransferState.Completed => Palette.MarkerOf(BedStatus.Available),
        _ => Palette.Ink3,
    });
}

public sealed class LogRow
{
    public required LogEntry Entry { get; init; }
    public string Time => Entry.TimeText;
    public string Kind => Entry.KindText;
    public string Text => Entry.Text;
}

public sealed class ScenarioCard : RowBase
{
    public required Scenario Scenario { get; init; }
    public string Title => Scenario.Title;
    public string Summary => Scenario.Summary;
    public string Glyph => Scenario.Glyph;
    public string StartText => Scenario.Start.ToString("ddd d MMM · HH:mm");
    public bool IsCurrent { get; set; }
}

public sealed class InventoryRow
{
    public required string Item { get; init; }
    public required string Asset { get; init; }
    public required string State { get; init; }
    public bool Attention => State != "In service";
}

public sealed class ActivityRow
{
    public required RoomActivity Activity { get; init; }
    public string Time => Activity.TimeText;
    public string Kind => Activity.Kind;
    public string Text => Activity.Text;
    public string By => Activity.By;
}

public sealed class Choice<T>
{
    public required string Label { get; init; }
    public required T Value { get; init; }
    public override string ToString() => Label;
}

public static class Fmt
{
    public static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalMinutes < 60) return $"{(int)t.TotalMinutes} min";
        if (t.TotalHours < 48) return $"{(int)t.TotalHours} h {t.Minutes:00} m";
        return $"{(int)t.TotalDays} d {t.Hours} h";
    }

    public static string Until(DateTime now, DateTime? t) => t is null ? "—" : t <= now ? "now" : "in " + Duration(t.Value - now);
}

// ---- chart data. Charts read these by property path, so the trimmer must keep their getters.

public sealed class SankeyLink
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(SankeyLink))]
    public SankeyLink() { }
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public double Value { get; set; }
}

public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint() { }
    public string Label { get; set; } = "";
    public double Value { get; set; }
    public IBrush? Brush { get; set; }
}

public sealed class HeatCell
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HeatCell))]
    public HeatCell() { }
    public string Row { get; set; } = "";
    public string Column { get; set; } = "";
    public double Value { get; set; }
}
