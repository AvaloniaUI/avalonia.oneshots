using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;

namespace Atrium.Models;

/// <summary>
/// The fixed architecture of St Aurelia General: seven floors, each a 76 × 26 m slab with a central corridor,
/// a lift core in the middle and four room blocks (north-west, south-west, north-east, south-east).
/// Every room, bed and fixture gets a fixed position here; nothing in the building moves after it is built.
/// </summary>
public sealed class Hospital
{
    public const double Width = 76;
    public const double Depth = 26;
    public const double CorridorTop = 11;
    public const double CorridorBottom = 15;
    public const double CoreLeft = 35;
    public const double CoreRight = 41;
    public static readonly Point LiftPoint = new(38, 13);

    public List<Floor> Floors { get; } = new();
    public List<Department> Departments { get; } = new();
    public List<Ward> Wards { get; } = new();
    public List<Room> Rooms { get; } = new();
    public List<Bed> Beds { get; } = new();
    public Dictionary<string, Bed> BedByCode { get; } = new();
    public Dictionary<string, Department> DeptByCode { get; } = new();

    public string Name => "St Aurelia General";
    public string Group => "Nordhaven Hospital Group";

    public static Hospital Build()
    {
        var h = new Hospital();
        h.Create();
        return h;
    }

    Department Dept(string code, string name, int floor, string tint, string deep, string way)
    {
        var d = new Department { Code = code, Name = name, Floor = floor, Tint = Color.Parse(tint), Deep = Color.Parse(deep), Wayfinding = way };
        Departments.Add(d);
        DeptByCode[code] = d;
        return d;
    }

    static readonly (RoomKind Kind, double W)[] Reception35 = [(RoomKind.Reception, 15), (RoomKind.Cafe, 10), (RoomKind.Pharmacy, 10)];
    static readonly (RoomKind, double)[] AssessG = [(RoomKind.Lounge, 13), (RoomKind.Shared4, 8), (RoomKind.Private, 4), (RoomKind.Private, 4), (RoomKind.Isolation, 6)];
    static readonly (RoomKind, double)[] Open35 = [(RoomKind.OpenWard, 19), (RoomKind.Private, 4), (RoomKind.Private, 4), (RoomKind.Treatment, 4), (RoomKind.Store, 4)];
    static readonly (RoomKind, double)[] Ward35 = [(RoomKind.Private, 4), (RoomKind.Private, 4), (RoomKind.Shared4, 8), (RoomKind.Shared4, 8), (RoomKind.Shared2, 6), (RoomKind.Sluice, 5)];
    static readonly (RoomKind, double)[] Ward35B = [(RoomKind.Shared2, 6), (RoomKind.Shared4, 8), (RoomKind.Private, 4), (RoomKind.Shared4, 8), (RoomKind.Private, 4), (RoomKind.Staff, 5)];
    static readonly (RoomKind, double)[] Recovery35 = [(RoomKind.RecoveryBay, 27), (RoomKind.Store, 4), (RoomKind.Staff, 4)];
    static readonly (RoomKind, double)[] Icu35 = [(RoomKind.IcuBay, 5), (RoomKind.IcuBay, 5), (RoomKind.IcuBay, 5), (RoomKind.IcuBay, 5), (RoomKind.IcuBay, 5), (RoomKind.Isolation, 6), (RoomKind.Store, 4)];
    static readonly (RoomKind, double)[] Hdu35 = [(RoomKind.Shared2, 6), (RoomKind.Shared2, 6), (RoomKind.Shared2, 6), (RoomKind.Shared2, 6), (RoomKind.Shared2, 6), (RoomKind.Store, 5)];
    static readonly (RoomKind, double)[] Birth35 = [(RoomKind.BirthSuite, 6), (RoomKind.BirthSuite, 6), (RoomKind.BirthSuite, 6), (RoomKind.BirthSuite, 6), (RoomKind.BirthSuite, 6), (RoomKind.Store, 5)];
    static readonly (RoomKind, double)[] Postnatal35 = [(RoomKind.Shared4, 8), (RoomKind.Shared4, 8), (RoomKind.Shared4, 8), (RoomKind.Private, 4), (RoomKind.Private, 4), (RoomKind.Sluice, 3)];
    static readonly (RoomKind, double)[] Paeds35 = [(RoomKind.PaedsBay, 8), (RoomKind.PaedsBay, 8), (RoomKind.PaedsBay, 8), (RoomKind.Private, 4), (RoomKind.Private, 4), (RoomKind.Utility, 3)];
    static readonly (RoomKind, double)[] Paeds35B = [(RoomKind.PlayRoom, 11), (RoomKind.PaedsBay, 8), (RoomKind.PaedsBay, 8), (RoomKind.Private, 4), (RoomKind.Private, 4)];

    void Create()
    {
        var aau = Dept("AAU", "Acute Admissions", 0, "#F3BFA6", "#B0532F", "A");
        var sru = Dept("SRU", "Surgical Recovery", 1, "#A9D9C4", "#2F7D5C", "B");
        var icu = Dept("ICU", "Intensive Care", 2, "#A8C5E8", "#33609F", "C");
        var hdu = Dept("HDU", "High Dependency", 2, "#C6C7EF", "#5154A6", "C");
        var med = Dept("MED", "General Medicine", 3, "#CADDA6", "#557528", "D");
        var car = Dept("CAR", "Cardiology", 3, "#9FD6D2", "#25807B", "D");
        var ort = Dept("ORT", "Orthopaedics", 4, "#F4D08F", "#9A6A0E", "E");
        var mat = Dept("MAT", "Maternity", 5, "#F2BDD1", "#A84A72", "F");
        var pae = Dept("PAE", "Paediatrics", 6, "#D6C1EA", "#714CA0", "G");

        var spec = new (string Title, (Department D, string Code, string Name, (RoomKind, double)[] N, (RoomKind, double)[] S)? West, (Department D, string Code, string Name, (RoomKind, double)[] N, (RoomKind, double)[] S) East)[]
        {
            ("Arrivals & Acute Admissions", (aau, "HAR", "Harbour Assessment", Reception35, AssessG), (aau, "LAN", "Lantern Acute Unit", Open35, Ward35)),
            ("Surgical Recovery", (sru, "REC", "Recovery Hall", Recovery35, Recovery35), (sru, "KES", "Kestrel Ward", Ward35, Ward35B)),
            ("Critical Care", (icu, "MER", "Meridian ICU", Icu35, Icu35), (hdu, "AUR", "Aurora HDU", Hdu35, Hdu35)),
            ("Medicine & Cardiology", (med, "LIN", "Linden Ward", Open35, Ward35), (car, "ALD", "Alder Cardiac", Ward35B, Open35)),
            ("Orthopaedics & Trauma", (ort, "BIR", "Birch Ward", Ward35, Open35), (ort, "ELM", "Elm Ward", Open35, Ward35B)),
            ("Women & Birth", (mat, "DEL", "Delivery Suite", Birth35, Birth35), (mat, "POP", "Poppy Postnatal", Postnatal35, Postnatal35)),
            ("Children's Floor", (pae, "WIL", "Willow Ward", Paeds35, Paeds35B), (pae, "JUN", "Juniper Ward", Open35, Ward35)),
        };

        for (int level = 0; level < spec.Length; level++)
        {
            var (title, west, east) = spec[level];
            var floor = new Floor { Level = level, Label = level == 0 ? "G" : level.ToString(), Title = title };
            Floors.Add(floor);
            int roomNo = 1;

            // West wing
            var w = west!.Value;
            var westWard = new Ward { Code = $"{floor.Label}{w.Code}", Name = w.Name, Department = w.D, Floor = level, Wing = 0 };
            Ward? westNorthWard = level == 0 ? null : westWard;
            AddBlock(floor, westNorthWard, level == 0 ? null : w.D, w.N, 0, true, ref roomNo);
            AddBlock(floor, westWard, w.D, w.S, 0, false, ref roomNo);
            // Core
            AddRoom(floor, null, null, RoomKind.LiftCore, new Rect(CoreLeft, 0, CoreRight - CoreLeft, CorridorTop), true, ref roomNo, "L");
            AddRoom(floor, null, null, RoomKind.NurseStation, new Rect(CoreLeft, CorridorBottom, CoreRight - CoreLeft, 5.5), false, ref roomNo, "N");
            AddRoom(floor, null, null, RoomKind.Utility, new Rect(CoreLeft, CorridorBottom + 5.5, CoreRight - CoreLeft, Depth - CorridorBottom - 5.5), false, ref roomNo, "U");
            // East wing
            var e = east;
            var eastWard = new Ward { Code = $"{floor.Label}{e.Code}", Name = e.Name, Department = e.D, Floor = level, Wing = 1 };
            AddBlock(floor, eastWard, e.D, e.N, CoreRight, true, ref roomNo);
            AddBlock(floor, eastWard, e.D, e.S, CoreRight, false, ref roomNo);

            foreach (var ward in new[] { westWard, eastWard })
            {
                floor.Wards.Add(ward);
                Wards.Add(ward);
                ward.Department.Wards.Add(ward);
                if (!floor.Departments.Contains(ward.Department)) floor.Departments.Add(ward.Department);
            }
        }

        int i = 0;
        foreach (var f in Floors)
            foreach (var r in f.Rooms)
                foreach (var b in r.Beds)
                {
                    b.Index = i++;
                    Beds.Add(b);
                    f.Beds.Add(b);
                    r.Ward!.Beds.Add(b);
                    BedByCode[b.Code] = b;
                }
    }

    void AddBlock(Floor floor, Ward? ward, Department? dept, (RoomKind Kind, double W)[] recipe, double x0, bool north, ref int roomNo)
    {
        double x = x0;
        double y0 = north ? 0 : CorridorBottom;
        double h = north ? CorridorTop : Depth - CorridorBottom;
        foreach (var (kind, width) in recipe)
        {
            AddRoom(floor, ward, dept, kind, new Rect(x, y0, width, h), north, ref roomNo, null);
            x += width;
        }
    }

    void AddRoom(Floor floor, Ward? ward, Department? dept, RoomKind kind, Rect bounds, bool north, ref int roomNo, string? fixedCode)
    {
        var code = fixedCode is null ? $"{floor.Label}{(north ? "N" : "S")}{roomNo++:00}" : $"{floor.Label}-{fixedCode}";
        var room = new Room { Code = code, Kind = kind, Floor = floor, Ward = ward, Department = dept, Bounds = bounds, North = north };
        room.DoorX = bounds.X + Math.Min(1.3, bounds.Width / 2);
        Furnish(room);
        floor.Rooms.Add(room);
        Rooms.Add(room);
        if (ward is not null) ward.Rooms.Add(room);
    }

    // ---------------------------------------------------------------- furnishing

    static Point P(Room r, double u, double v) =>
        new(r.Bounds.X + u, r.North ? r.Bounds.Y + v : r.Bounds.Bottom - v);

    static Rect R(Room r, double u0, double v0, double u1, double v1)
    {
        var a = P(r, u0, v0);
        var b = P(r, u1, v1);
        return new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    }

    static Vector Back(Room r) => r.North ? new Vector(0, -1) : new Vector(0, 1);

    static void AddBed(Room r, BedKind kind, double u, double v, Vector head)
    {
        var letter = (char)('A' + r.Beds.Count);
        r.Beds.Add(new Bed { Code = $"{r.Code}-{letter}", Room = r, Kind = kind, Position = P(r, u, v), HeadDir = head });
    }

    static void Fx(Room r, double u0, double v0, double u1, double v1, double h, FixtureRole role) =>
        r.Fixtures.Add(new Fixture(R(r, u0, v0, u1, v1), h, role));

    static void Furnish(Room r)
    {
        double w = r.Bounds.Width;
        var back = Back(r);
        var front = -back;
        switch (r.Kind)
        {
            case RoomKind.Private:
                AddBed(r, BedKind.Standard, 1.7, 1.45, back);
                Fx(r, 0.3, 0.3, 0.9, 0.8, 0.6, FixtureRole.Cabinet);
                Fx(r, 2.6, 3.2, 3.5, 4.1, 0.8, FixtureRole.Soft);
                Fx(r, 2.3, 7.7, w - 0.15, 10.85, 1.3, FixtureRole.Bathroom);
                Fx(r, 0.2, 5.6, 1.0, 6.4, 0.75, FixtureRole.Furniture);
                r.DoorX = r.Bounds.X + 1.1;
                r.Equipment.AddRange(["Profiling bed PB-40", "Bedside locker", "Recliner chair", "Vital signs monitor VS-7", "Ceiling hoist track", "En-suite with assisted shower"]);
                break;
            case RoomKind.Isolation:
                AddBed(r, BedKind.Standard, 2.2, 1.45, back);
                Fx(r, 0.3, 0.3, 0.9, 0.8, 0.6, FixtureRole.Cabinet);
                Fx(r, 3.7, 0.4, 4.4, 1.0, 1.5, FixtureRole.Equipment);
                Fx(r, 0, 7.5, 4.3, 7.62, 1.4, FixtureRole.Glass);
                Fx(r, 4.4, 8.4, w - 0.2, 9.1, 0.9, FixtureRole.Counter);
                Fx(r, 4.4, 3.0, 5.5, 4.0, 0.8, FixtureRole.Soft);
                r.DoorX = r.Bounds.X + 2.0;
                r.Equipment.AddRange(["Profiling bed PB-40", "Negative-pressure lobby", "Vital signs monitor VS-7", "PPE station", "Hand-wash basin"]);
                break;
            case RoomKind.Shared2:
                AddBed(r, BedKind.Standard, 1.6, 1.45, back);
                AddBed(r, BedKind.Standard, 4.4, 1.45, back);
                Fx(r, 2.5, 0.3, 3.1, 0.8, 0.6, FixtureRole.Cabinet);
                Fx(r, 0.3, 3.4, 1.1, 4.2, 0.8, FixtureRole.Soft);
                Fx(r, 4.9, 3.4, 5.7, 4.2, 0.8, FixtureRole.Soft);
                Fx(r, 3.8, 8.6, w - 0.15, 10.85, 1.3, FixtureRole.Bathroom);
                r.DoorX = r.Bounds.X + 1.4;
                r.Equipment.AddRange(["2 × profiling bed PB-40", "Privacy curtain tracks", "Shared vital signs monitor", "2 × bedside locker", "Shared en-suite"]);
                break;
            case RoomKind.Shared4:
                AddBed(r, BedKind.Standard, 1.3, 2.6, new Vector(-1, 0));
                AddBed(r, BedKind.Standard, 1.3, 6.0, new Vector(-1, 0));
                AddBed(r, BedKind.Standard, w - 1.3, 2.6, new Vector(1, 0));
                AddBed(r, BedKind.Standard, w - 1.3, 6.0, new Vector(1, 0));
                Fx(r, 3.2, 3.6, 4.8, 5.0, 0.75, FixtureRole.Furniture);
                Fx(r, 0.3, 0.3, 1.6, 0.9, 0.6, FixtureRole.Cabinet);
                Fx(r, w - 2.6, 8.4, w - 0.15, 10.85, 1.3, FixtureRole.Bathroom);
                r.DoorX = r.Bounds.X + 2.2;
                r.Equipment.AddRange(["4 × profiling bed PB-40", "Bay observation monitor", "4 × bedside locker", "Dining table", "Mobile hoist MH-2", "Shared en-suite"]);
                break;
            case RoomKind.OpenWard:
                for (int i = 0; i < 6; i++) AddBed(r, BedKind.Standard, 1.6 + i * 3.1, 1.45, back);
                for (int i = 0; i < 6; i++) AddBed(r, BedKind.Standard, 1.6 + i * 3.1, 9.3, front);
                Fx(r, 7.6, 4.7, 11.2, 6.1, 1.05, FixtureRole.Desk);
                Fx(r, 13.8, 5.0, 14.6, 5.8, 1.4, FixtureRole.Equipment);
                Fx(r, 3.6, 5.0, 4.4, 5.8, 1.2, FixtureRole.Plant);
                r.DoorX = r.Bounds.X + w - 0.75;
                r.Equipment.AddRange(["12 × profiling bed PB-40", "Ward observation desk", "Resuscitation trolley", "2 × mobile hoist MH-2", "Medication trolley", "12 × bedside locker"]);
                break;
            case RoomKind.IcuBay:
                AddBed(r, BedKind.Icu, 2.5, 1.75, back);
                Fx(r, 0.35, 0.35, 1.25, 1.2, 1.25, FixtureRole.Equipment);
                Fx(r, 3.6, 0.3, 4.6, 0.9, 1.7, FixtureRole.Equipment);
                Fx(r, 3.75, 1.4, 4.4, 2.0, 1.3, FixtureRole.Equipment);
                Fx(r, 0.3, 4.6, 1.2, 5.6, 0.8, FixtureRole.Soft);
                Fx(r, 0, 9.4, w, 9.52, 1.4, FixtureRole.Glass);
                r.DoorX = r.Bounds.X + 2.5;
                r.Equipment.AddRange(["Critical care bed CC-9", "Ventilator VT-5 (fictional)", "Ceiling pendant with monitor", "4 × infusion pump", "Pressure-relief mattress", "Glass sliding front"]);
                break;
            case RoomKind.BirthSuite:
                AddBed(r, BedKind.Delivery, 2.3, 2.0, back);
                Fx(r, 4.3, 1.0, 5.2, 1.8, 0.85, FixtureRole.Soft);
                Fx(r, 3.6, 4.4, 5.6, 6.4, 0.6, FixtureRole.Bathroom);
                Fx(r, 0.2, 8.4, 2.4, 10.85, 1.3, FixtureRole.Bathroom);
                Fx(r, 0.3, 4.8, 1.0, 5.5, 0.5, FixtureRole.Soft);
                r.DoorX = r.Bounds.X + 4.0;
                r.Equipment.AddRange(["Birthing bed BB-3", "Newborn resuscitaire", "Birthing pool", "Cot", "Birthing ball and mat", "En-suite"]);
                break;
            case RoomKind.PaedsBay:
                AddBed(r, BedKind.Cot, 0.95, 2.4, new Vector(-1, 0));
                AddBed(r, BedKind.Cot, 0.95, 5.8, new Vector(-1, 0));
                AddBed(r, BedKind.Cot, w - 0.95, 2.4, new Vector(1, 0));
                AddBed(r, BedKind.Cot, w - 0.95, 5.8, new Vector(1, 0));
                Fx(r, 2.0, 1.8, 2.9, 2.7, 0.8, FixtureRole.Soft);
                Fx(r, 2.0, 5.2, 2.9, 6.1, 0.8, FixtureRole.Soft);
                Fx(r, w - 2.9, 1.8, w - 2.0, 2.7, 0.8, FixtureRole.Soft);
                Fx(r, w - 2.9, 5.2, w - 2.0, 6.1, 0.8, FixtureRole.Soft);
                Fx(r, w - 2.6, 8.4, w - 0.15, 10.85, 1.3, FixtureRole.Bathroom);
                r.DoorX = r.Bounds.X + 2.2;
                r.Equipment.AddRange(["4 × child cot-bed", "4 × parent recliner", "Bay observation monitor", "Wall-mounted play panel", "Shared en-suite"]);
                break;
            case RoomKind.RecoveryBay:
                for (int i = 0; i < 7; i++) AddBed(r, BedKind.Trolley, 1.9 + i * 3.6, 1.35, back);
                for (int i = 0; i < 7; i++) AddBed(r, BedKind.Trolley, 1.9 + i * 3.6, 9.4, front);
                Fx(r, 10.8, 4.5, 16.2, 6.3, 1.05, FixtureRole.Desk);
                Fx(r, 18.5, 5.0, 19.4, 5.9, 1.4, FixtureRole.Equipment);
                Fx(r, 7.0, 5.0, 7.9, 5.9, 1.4, FixtureRole.Equipment);
                r.DoorX = r.Bounds.X + w - 0.8;
                r.Equipment.AddRange(["14 × recovery trolley RT-2", "Central monitoring desk", "2 × anaesthetic workstation", "Warming cabinet", "Resuscitation trolley"]);
                break;
            case RoomKind.Reception:
                Fx(r, 2.0, 6.8, 11.0, 7.8, 1.1, FixtureRole.Counter);
                for (int i = 0; i < 3; i++) Fx(r, 2.5 + i * 3.0, 2.0, 4.6 + i * 3.0, 2.8, 0.6, FixtureRole.Soft);
                Fx(r, 12.6, 1.0, 13.6, 2.0, 1.6, FixtureRole.Plant);
                Fx(r, 0.6, 1.0, 1.6, 2.0, 1.6, FixtureRole.Plant);
                r.DoorX = r.Bounds.X + 7.5;
                r.Equipment.AddRange(["Reception desk", "Self check-in kiosks", "Wayfinding totem", "Visitor seating"]);
                break;
            case RoomKind.Cafe:
                for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++)
                    Fx(r, 1.0 + i * 2.6, 1.5 + j * 2.6, 2.1 + i * 2.6, 2.6 + j * 2.6, 0.75, FixtureRole.Furniture);
                Fx(r, 0.6, 7.6, 8.6, 8.5, 1.1, FixtureRole.Counter);
                Fx(r, 8.6, 1.0, 9.5, 1.9, 1.5, FixtureRole.Plant);
                r.DoorX = r.Bounds.X + 9.0;
                break;
            case RoomKind.Pharmacy:
                Fx(r, 1.0, 6.6, 9.0, 7.4, 1.1, FixtureRole.Counter);
                for (int i = 0; i < 4; i++) Fx(r, 1.0 + i * 2.1, 0.3, 2.6 + i * 2.1, 0.9, 2.0, FixtureRole.Cabinet);
                r.DoorX = r.Bounds.X + 5.0;
                break;
            case RoomKind.Lounge:
                for (int row = 0; row < 3; row++)
                    for (int i = 0; i < 4; i++)
                        Fx(r, 1.0 + i * 2.8, 1.2 + row * 2.4, 2.8 + i * 2.8, 2.0 + row * 2.4, 0.7, FixtureRole.Soft);
                Fx(r, 9.2, 8.2, 12.4, 9.2, 1.1, FixtureRole.Counter);
                r.DoorX = r.Bounds.X + 6.0;
                break;
            case RoomKind.Treatment:
                Fx(r, 0.8, 0.6, 2.8, 1.5, 0.75, FixtureRole.Furniture);
                Fx(r, 0.2, 4.0, 1.0, 7.0, 1.4, FixtureRole.Cabinet);
                Fx(r, 2.9, 4.0, 3.8, 6.0, 0.95, FixtureRole.Counter);
                break;
            case RoomKind.Sluice:
            case RoomKind.Utility:
                Fx(r, 0.2, 0.3, r.Bounds.Width - 0.2, 1.0, 0.95, FixtureRole.Counter);
                Fx(r, 0.2, 2.0, 1.0, 5.0, 1.6, FixtureRole.Cabinet);
                break;
            case RoomKind.Store:
                Fx(r, 0.2, 0.3, r.Bounds.Width - 0.2, 0.9, 2.0, FixtureRole.Cabinet);
                Fx(r, 0.2, 2.0, 0.8, 7.5, 2.0, FixtureRole.Cabinet);
                Fx(r, r.Bounds.Width - 0.8, 2.0, r.Bounds.Width - 0.2, 7.5, 2.0, FixtureRole.Cabinet);
                break;
            case RoomKind.Staff:
                Fx(r, 1.0, 2.0, 3.6, 3.4, 0.75, FixtureRole.Furniture);
                Fx(r, 0.2, 0.3, r.Bounds.Width - 0.2, 0.9, 0.95, FixtureRole.Counter);
                Fx(r, 1.0, 5.5, 3.8, 6.4, 0.7, FixtureRole.Soft);
                break;
            case RoomKind.PlayRoom:
                Fx(r, 1.0, 1.0, 4.0, 4.0, 0.12, FixtureRole.Soft);
                Fx(r, 5.0, 1.5, 7.0, 3.0, 0.55, FixtureRole.Furniture);
                Fx(r, 7.6, 0.4, 10.6, 1.0, 1.2, FixtureRole.Cabinet);
                Fx(r, 1.5, 6.0, 2.5, 7.0, 0.5, FixtureRole.Soft);
                Fx(r, 8.6, 6.0, 9.6, 7.0, 1.6, FixtureRole.Plant);
                r.DoorX = r.Bounds.X + 5.5;
                break;
            case RoomKind.NurseStation:
                Fx(r, 0.6, 1.6, 5.4, 2.5, 1.05, FixtureRole.Desk);
                Fx(r, 0.6, 2.5, 1.5, 4.6, 1.05, FixtureRole.Desk);
                Fx(r, 4.5, 4.2, 5.4, 5.1, 1.5, FixtureRole.Plant);
                r.DoorX = r.Bounds.X + 3.0;
                break;
            case RoomKind.LiftCore:
                Fx(r, 0.4, 0.5, 2.8, 3.1, 2.4, FixtureRole.Lift);
                Fx(r, 3.2, 0.5, 5.6, 3.1, 2.4, FixtureRole.Lift);
                Fx(r, 0.4, 4.2, 5.6, 8.6, 0.25, FixtureRole.Stair);
                r.DoorX = r.Bounds.X + 3.0;
                break;
        }
    }

    /// <summary>The fictional equipment model codes and statuses shown in the room inspector.</summary>
    public static IEnumerable<(string Item, string Asset, string State)> Inventory(Room room)
    {
        int n = 0;
        foreach (var item in room.Equipment)
        {
            n++;
            int hash = Stable.Hash(room.Code + item) % 1000;
            var asset = $"AE-{room.Floor.Level}{hash:000}{n}";
            var state = (hash % 11) switch { 0 => "Service due", 1 => "On loan", _ => "In service" };
            yield return (item, asset, state);
        }
    }
}
