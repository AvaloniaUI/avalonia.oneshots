using System;
using System.Collections.Generic;
using System.Linq;

namespace Quartermaster.Models;

public enum EquipCategory { Transport, Utility, Engineering, Generator, Ambulance, Comms, Infrastructure }
public enum AdminStatus { Available, Inspection, Maintenance, AwaitingParts }
public enum TaskType { Service, Inspection, Repair, Overhaul, Milestone }
public enum TaskState { Planned, InProgress, AwaitingParts, Completed }
public enum SubKind { Engine, Transmission, Cooling, Electrical, Axle, Brakes, Fuel, Hydraulics, Tracks, Alternator, Panel, Mast, Rack, Dish, Hvac, Medical, Frame, Pump }
public enum PartKind { Filter, Belt, Battery, BrakePad, Bearing, Hose, Tyre, Injector, Lamp, Gasket, Pump, Fuse, Cable, Seal }
public enum PrState { Submitted, Approved, Ordered, InTransit, Delivered, Rejected }
public enum LocKind { Rack, Container, Bay, Dock, Cage }

/// <summary>A mechanical subsystem, placed as fractions of the model's length and height.</summary>
public sealed record SubDef(string Name, SubKind Kind, double X, double Y, double W, double H);

public sealed class Facility
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Place { get; init; }
    public bool Maintenance { get; init; }
    public bool Storage { get; init; }
    public string Full => $"{Name} · {Place}";
    public override string ToString() => Code;
}

public sealed class EquipModel
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Maker { get; init; }
    public EquipCategory Category { get; init; }
    public int Variant { get; init; }
    public double Length { get; init; }
    public double Height { get; init; }
    public int MassKg { get; init; }
    public int PowerKw { get; init; }
    public required (string Label, string Value)[] Specs { get; init; }
    public override string ToString() => Name;
}

public sealed class Technician
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Trade { get; init; }
    public required string Grade { get; init; }
    public required Facility Facility { get; init; }
    public bool OnLeave { get; set; }
    public List<Cert> Certs { get; } = new();
    public override string ToString() => Name;
}

public sealed class Cert
{
    public required string Name { get; init; }
    public DateTime Expiry { get; set; }
}

public sealed class Supplier
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string City { get; init; }
    public required string Country { get; init; }
    public required string Speciality { get; init; }
    public required string Contact { get; init; }
    public required string Contract { get; init; }
    public int LeadDays { get; init; }
    public int OnTimePct { get; init; }
    public override string ToString() => Name;
}

public sealed record Replenishment(DateTime Date, int Qty, string Ref, string State);

public sealed class Part
{
    public required string PartNo { get; init; }
    public required string Name { get; init; }
    public PartKind Kind { get; init; }
    public SubKind Sub { get; init; }
    public required string Cats { get; init; }
    public double UnitCost { get; init; }
    public required Supplier Supplier { get; init; }
    public int Stock { get; set; }
    public int Reorder { get; init; }
    public double Volume { get; init; }
    public StorageLocation Location { get; set; } = null!;
    public List<Replenishment> Replen { get; } = new();
    public bool Fits(EquipCategory c) => Cats.Contains(Catalog.CatLetter(c));
    public override string ToString() => PartNo;
}

public sealed record PartNeed(Part Part, int Qty);

public sealed class StockMove
{
    public DateTime Date { get; init; }
    public required Part Part { get; init; }
    public int Qty { get; init; }
    public required string Kind { get; init; }
    public required string Ref { get; init; }
}

public sealed class StorageLocation
{
    public required string Code { get; init; }
    public LocKind Kind { get; init; }
    public required string Zone { get; init; }
    public required string Holds { get; init; }
    public double Capacity { get; init; }
    public double TempC { get; init; }
    public double Humidity { get; init; }
    // isometric placement in metres on the depot floor
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double D { get; init; }
    public double H { get; init; }
    public List<Part> Parts { get; } = new();
    public Asset? Occupant { get; set; }
    public string? DockNote { get; set; }
    public double Used => Kind switch
    {
        LocKind.Bay => Occupant != null ? 1 : 0,
        LocKind.Dock => DockNote != null ? 1 : 0,
        _ => Parts.Sum(p => p.Stock * p.Volume)
    };
    public double Occupancy => Capacity <= 0 ? 0 : Math.Clamp(Used / Capacity, 0, 1);
    public bool ConditionWatch => Kind == LocKind.Cage ? TempC > 21 || Humidity > 55 : TempC > 27 || Humidity > 70;
    public override string ToString() => Code;
}

public sealed class InspectionRecord
{
    public DateTime Date { get; init; }
    public required string Ref { get; init; }
    public required string Inspector { get; init; }
    public required string Outcome { get; init; }
    public required string Remarks { get; init; }
}

public sealed class Finding
{
    public DateTime Date { get; init; }
    public int Sub { get; init; }
    public int Severity { get; init; }
    public required string Text { get; init; }
    public static readonly string[] SeverityNames = { "OBSERVATION", "MINOR", "MAJOR", "CRITICAL" };
}

public sealed class Pin
{
    public double X { get; init; }
    public double Y { get; init; }
    public required string Text { get; init; }
}

public sealed class MaintTask
{
    public required string Id { get; init; }
    public required Asset Asset { get; init; }
    public TaskType Type { get; init; }
    public required string Title { get; init; }
    public DateTime Start { get; set; }
    public int Days { get; set; }
    public required Facility Facility { get; init; }
    public required Technician Tech { get; set; }
    public TaskState State { get; set; }
    public int Sub { get; init; }
    public List<PartNeed> Parts { get; } = new();
    public double LabourHours { get; init; }
    public int DelayDays { get; init; }
    public bool[] Checks { get; init; } = Array.Empty<bool>();
    public DateTime End => Start.AddDays(Days);
    public double PartsCost => Parts.Sum(p => p.Qty * p.Part.UnitCost);
    public double Cost => LabourHours * 62 + PartsCost;
    public bool Covers(DateTime d) => Start <= d && d < End;
    public override string ToString() => Id;
}

public sealed class Asset
{
    public required string Id { get; init; }
    public required string Serial { get; init; }
    public required EquipModel Model { get; init; }
    public required Facility Facility { get; init; }
    public required string Pool { get; init; }
    public int Year { get; init; }
    public double Usage { get; init; }
    public string Location { get; set; } = "";
    public double Score { get; set; }
    public required double[] SubCond { get; init; }
    public int Seed { get; init; }
    public List<MaintTask> Tasks { get; } = new();
    public List<InspectionRecord> Inspections { get; } = new();
    public List<Finding> Findings { get; } = new();
    public List<Pin> Pins { get; } = new();
    public EquipCategory Category => Model.Category;
    public string UsageText => Category is EquipCategory.Engineering or EquipCategory.Generator or EquipCategory.Infrastructure
        ? $"{Usage:N0} h" : $"{Usage:N0} km";
    public string Grade => Score >= 80 ? "A" : Score >= 62 ? "B" : Score >= 45 ? "C" : "D";
    public string GradeText => Grade switch
    {
        "A" => "SERVICEABLE", "B" => "SERVICEABLE · LIMITATIONS", "C" => "DEGRADED", _ => "UNSERVICEABLE"
    };

    public AdminStatus Status
    {
        get
        {
            bool insp = false, maint = false;
            var today = DataStore.Today;
            foreach (var t in Tasks)
            {
                if (t.State == TaskState.Completed || t.Type == TaskType.Milestone) continue;
                if (t.State == TaskState.AwaitingParts) return AdminStatus.AwaitingParts;
                if (t.Type == TaskType.Inspection) { if (t.Covers(today)) insp = true; }
                else if (t.Start <= today.AddDays(14) && t.End > today) maint = true;
            }
            return insp ? AdminStatus.Inspection : maint ? AdminStatus.Maintenance : AdminStatus.Available;
        }
    }

    public MaintTask? LastCompleted => Tasks.Where(t => t.State == TaskState.Completed).OrderByDescending(t => t.Start).FirstOrDefault();
    public MaintTask? NextOpen => Tasks.Where(t => t.State != TaskState.Completed).OrderBy(t => t.Start).FirstOrDefault();
    public override string ToString() => Id;
}

public sealed record PrLine(Part Part, int Qty, double UnitCost)
{
    public double Total => Qty * UnitCost;
}

public sealed class PurchaseRequest
{
    public required string Id { get; init; }
    public DateTime Raised { get; init; }
    public required Supplier Supplier { get; init; }
    public required string Requester { get; init; }
    public required string Justification { get; init; }
    public List<PrLine> Lines { get; } = new();
    public PrState State { get; set; }
    /// <summary>0 = awaiting supply officer, 1 = awaiting finance controller, 2 = fully approved.</summary>
    public int Stage { get; set; }
    public DateTime? ApprovedOn { get; set; }
    public DateTime? OrderedOn { get; set; }
    public DateTime? DispatchedOn { get; set; }
    public DateTime? ReceivedOn { get; set; }
    public double Total => Lines.Sum(l => l.Total);
    public DateTime Eta => (OrderedOn ?? ApprovedOn ?? Raised.AddDays(4)).AddDays(Supplier.LeadDays);
    public bool Outstanding => State is PrState.Ordered or PrState.InTransit;
    public override string ToString() => Id;
}

/// <summary>Static reference tables shared by the data generator and the illustrations.</summary>
public static class Catalog
{
    public static readonly EquipCategory[] Categories = Enum.GetValues<EquipCategory>();
    public static readonly AdminStatus[] Statuses = Enum.GetValues<AdminStatus>();

    public static char CatLetter(EquipCategory c) => "TUEGACP"[(int)c];
    public static string CatCode(EquipCategory c) => new[] { "TT", "UV", "EE", "GN", "AM", "CM", "PI" }[(int)c];
    public static string CatName(EquipCategory c) => new[]
    {
        "TRANSPORT TRUCKS", "UTILITY VEHICLES", "ENGINEERING EQUIPMENT", "MOBILE GENERATORS",
        "FIELD AMBULANCES", "COMMUNICATIONS EQUIPMENT", "PORTABLE INFRASTRUCTURE"
    }[(int)c];
    public static string CatShort(EquipCategory c) => new[]
    {
        "TRANSPORT", "UTILITY", "ENGINEERING", "GENERATORS", "AMBULANCES", "COMMS", "INFRASTRUCTURE"
    }[(int)c];
    public static string StatusName(AdminStatus s) => new[]
    {
        "AVAILABLE", "UNDERGOING INSPECTION", "SCHEDULED FOR MAINTENANCE", "AWAITING REPLACEMENT PARTS"
    }[(int)s];
    public static string StatusShort(AdminStatus s) => new[] { "AVAILABLE", "INSPECTION", "MAINTENANCE", "AWAITING PARTS" }[(int)s];
    public static string TaskTypeName(TaskType t) => new[]
    {
        "SCHEDULED SERVICE", "INSPECTION", "CORRECTIVE REPAIR", "BASE OVERHAUL", "SERVICE MILESTONE"
    }[(int)t];
    public static string TaskStateName(TaskState s) => new[] { "PLANNED", "IN PROGRESS", "AWAITING PARTS", "COMPLETED" }[(int)s];
    public static string PrStateName(PrState s) => new[]
    {
        "PENDING APPROVAL", "APPROVED", "ORDER PLACED", "IN TRANSIT", "DELIVERED", "REJECTED"
    }[(int)s];

    public static readonly string[][] Checklists =
    {
        new[] { "Work order opened, asset isolated and tagged", "Fluids and filters replaced per schedule", "Torque values recorded on service sheet", "Function test completed", "Parts consumption booked to work order", "Supervisor sign-off" },
        new[] { "Asset presented clean and accessible", "Documentation and plates verified", "Subsystem checks recorded", "Defects classified and entered", "Inspection certificate issued" },
        new[] { "Fault confirmed and isolated", "Replacement parts drawn from stores", "Repair carried out to technical instruction", "Function test and leak check", "Parts consumption booked to work order", "Supervisor sign-off" },
        new[] { "Strip report raised", "Major assemblies exchanged or rebuilt", "Wiring and pipework renewed", "Run-in and load test completed", "Paint and plates restored", "Acceptance inspection passed" },
        new[] { "Certificate reviewed", "Record updated in asset register" },
    };

    static SubDef S(string n, SubKind k, double x, double y, double w, double h) => new(n, k, x, y, w, h);

    public static readonly SubDef[][] Subsystems =
    {
        new[] // transport
        {
            S("Engine", SubKind.Engine, .715, .27, .13, .23), S("Gearbox & transfer case", SubKind.Transmission, .57, .25, .12, .16),
            S("Cooling pack", SubKind.Cooling, .875, .27, .06, .25), S("Batteries & electrics", SubKind.Electrical, .445, .16, .09, .11),
            S("Front axle & steering", SubKind.Axle, .735, .07, .17, .13), S("Rear bogie", SubKind.Axle, .10, .07, .20, .13),
            S("Brake assemblies", SubKind.Brakes, .325, .08, .08, .17), S("Fuel system", SubKind.Fuel, .44, .30, .12, .12),
        },
        new[] // utility
        {
            S("Engine", SubKind.Engine, .70, .36, .16, .26), S("Gearbox & transfer case", SubKind.Transmission, .52, .30, .15, .18),
            S("Cooling pack", SubKind.Cooling, .885, .36, .06, .26), S("Battery & electrics", SubKind.Electrical, .60, .64, .09, .13),
            S("Front axle & steering", SubKind.Axle, .69, .12, .19, .15), S("Rear axle", SubKind.Axle, .11, .12, .19, .15),
            S("Brake assemblies", SubKind.Brakes, .335, .13, .09, .20), S("Fuel system", SubKind.Fuel, .33, .36, .15, .14),
        },
        new[] // engineering
        {
            S("Engine", SubKind.Engine, .10, .40, .15, .22), S("Main hydraulic pump", SubKind.Hydraulics, .27, .38, .10, .17),
            S("Work hydraulics", SubKind.Hydraulics, .62, .52, .15, .12), S("Cooling pack", SubKind.Cooling, .035, .38, .055, .25),
            S("Batteries & electrics", SubKind.Electrical, .40, .58, .08, .11), S("Undercarriage", SubKind.Tracks, .10, .04, .40, .17),
            S("Slew & travel drive", SubKind.Transmission, .27, .22, .12, .14), S("Fuel system", SubKind.Fuel, .40, .36, .10, .16),
        },
        new[] // generator
        {
            S("Prime mover", SubKind.Engine, .34, .40, .19, .30), S("Alternator", SubKind.Alternator, .16, .42, .16, .24),
            S("Control panel", SubKind.Panel, .56, .46, .10, .30), S("Cooling pack", SubKind.Cooling, .685, .40, .06, .34),
            S("Fuel tank", SubKind.Fuel, .20, .29, .34, .09), S("Starter battery", SubKind.Electrical, .56, .30, .09, .12),
            S("Running gear", SubKind.Axle, .33, .06, .22, .15), S("Enclosure & chassis", SubKind.Frame, .09, .72, .20, .12),
        },
        new[] // ambulance
        {
            S("Engine", SubKind.Engine, .745, .30, .13, .22), S("Gearbox & transfer case", SubKind.Transmission, .60, .25, .12, .15),
            S("Batteries & electrics", SubKind.Electrical, .47, .18, .09, .11), S("Axles & suspension", SubKind.Axle, .71, .08, .18, .13),
            S("Brake assemblies", SubKind.Brakes, .17, .09, .09, .18), S("Casualty compartment fit", SubKind.Medical, .10, .40, .30, .20),
            S("Climate unit", SubKind.Hvac, .44, .68, .12, .16), S("Fuel system", SubKind.Fuel, .32, .22, .12, .11),
        },
        new[] // comms
        {
            S("Prime power unit", SubKind.Engine, .58, .30, .13, .20), S("Mast assembly", SubKind.Mast, .07, .50, .06, .42),
            S("Radio equipment rack", SubKind.Rack, .22, .40, .11, .32), S("Antenna & feed", SubKind.Dish, .34, .70, .16, .22),
            S("Operator console", SubKind.Panel, .36, .40, .11, .22), S("Batteries & electrics", SubKind.Electrical, .47, .18, .09, .11),
            S("Shelter climate unit", SubKind.Hvac, .15, .78, .12, .13), S("Running gear", SubKind.Axle, .12, .07, .22, .13),
        },
        new[] // infrastructure
        {
            S("Structure & seals", SubKind.Frame, .07, .68, .22, .14), S("Climate unit", SubKind.Hvac, .80, .50, .13, .24),
            S("Power distribution", SubKind.Panel, .62, .44, .11, .28), S("Lighting & electrics", SubKind.Electrical, .33, .70, .12, .12),
            S("Transfer pump", SubKind.Pump, .45, .36, .13, .20), S("Tank & level sensing", SubKind.Fuel, .14, .36, .26, .17),
            S("Levelling jacks", SubKind.Hydraulics, .05, .08, .09, .22), S("Running gear", SubKind.Axle, .38, .06, .22, .14),
        },
    };

    public static SubDef[] SubsOf(EquipCategory c) => Subsystems[(int)c];
}

/// <summary>A monthly aggregate plotted by the analysis charts. The charts read these properties by name.</summary>
public sealed class MonthPoint
{
    [System.Diagnostics.CodeAnalysis.DynamicDependency(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, typeof(MonthPoint))]
    public MonthPoint(string label, double a, double b)
    {
        Label = label; A = a; B = b;
    }
    public string Label { get; }
    public double A { get; }
    public double B { get; }
}
