using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quartermaster.Models;

/// <summary>One recorded user change. The saved state is the list of changes, replayed over the generated baseline.</summary>
public sealed class Cmd
{
    public string K { get; set; } = "";
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public string T { get; set; } = "";
}

[JsonSerializable(typeof(List<Cmd>))]
public partial class StateJson : JsonSerializerContext
{
}

/// <summary>Local persistence, implemented per head (browser local storage, desktop file).</summary>
public interface IStateStore
{
    string? Load();
    void Save(string json);
}

public static class AppServices
{
    public static IStateStore? State { get; set; }
}

public sealed class DataStore
{
    public static readonly DateTime Today = new(2026, 12, 7);
    public static readonly string[] MonthLabels = { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };

    public List<Facility> Facilities { get; } = new();
    public List<EquipModel> Models { get; } = new();
    public List<Technician> Techs { get; } = new();
    public List<Supplier> Suppliers { get; } = new();
    public List<Part> Parts { get; } = new();
    public List<StorageLocation> Locations { get; } = new();
    public List<Asset> Assets { get; } = new();
    public List<MaintTask> Tasks { get; } = new();
    public List<PurchaseRequest> Requests { get; } = new();
    public List<StockMove> Moves { get; } = new();

    readonly Dictionary<string, MaintTask> _taskById = new();
    readonly Dictionary<string, Asset> _assetById = new();
    readonly List<Cmd> _log = new();
    int _woSeq, _prSeq;

    public event Action? Changed;
    public int ChangeCount => _log.Count;
    public DateTime LastSaved { get; private set; } = DateTime.Now;

    public DataStore()
    {
        Generate();
        try
        {
            var json = AppServices.State?.Load();
            if (!string.IsNullOrEmpty(json))
            {
                var saved = JsonSerializer.Deserialize(json, StateJson.Default.ListCmd);
                if (saved != null)
                    foreach (var c in saved)
                        if (Apply(c)) _log.Add(c);
            }
        }
        catch (Exception)
        {
            _log.Clear();
            Generate();
        }
    }

    public Asset? AssetById(string id) => _assetById.GetValueOrDefault(id);
    public Facility MaintFacility(Facility f) => f.Maintenance ? f : f.Code == "SSD-02" ? Facilities[1] : Facilities[2];

    // ───────────────────────────── generation ─────────────────────────────

    void Generate()
    {
        Facilities.Clear(); Models.Clear(); Techs.Clear(); Suppliers.Clear(); Parts.Clear(); Locations.Clear();
        Assets.Clear(); Tasks.Clear(); Requests.Clear(); Moves.Clear(); _taskById.Clear(); _assetById.Clear();
        _woSeq = 0; _prSeq = 0;
        BuildFacilities(); BuildModels(); BuildTechs(); BuildSuppliers(); BuildLocations(); BuildParts();
        BuildAssets(); BuildRequests(); BuildBaysAndDocks();
        Moves.Sort((a, b) => b.Date.CompareTo(a.Date));
    }

    void BuildFacilities()
    {
        Facilities.Add(new Facility { Code = "CD-04", Name = "Central Depot 04", Place = "Holloway Ridge", Maintenance = true, Storage = true });
        Facilities.Add(new Facility { Code = "FMW-11", Name = "Field Maintenance Workshop 11", Place = "Brackenfell", Maintenance = true });
        Facilities.Add(new Facility { Code = "FMW-17", Name = "Field Maintenance Workshop 17", Place = "Tarn Quay", Maintenance = true });
        Facilities.Add(new Facility { Code = "SSD-02", Name = "Supply Sub-Depot 02", Place = "Eastmere", Storage = true });
        Facilities.Add(new Facility { Code = "SSD-09", Name = "Supply Sub-Depot 09", Place = "Vantry Cross", Storage = true });
    }

    void BuildModels()
    {
        void M(string code, string name, string maker, EquipCategory c, int v, double l, double h, int mass, int kw, params (string, string)[] extra)
        {
            var specs = new List<(string, string)>
            {
                ("MANUFACTURER", maker), ("TYPE DESIGNATION", code), ("OVERALL LENGTH", $"{l:0.00} m"), ("OVERALL HEIGHT", $"{h:0.00} m"),
                ("KERB MASS", $"{mass:N0} kg"), ("RATED POWER", $"{kw} kW"),
            };
            specs.AddRange(extra);
            Models.Add(new EquipModel { Code = code, Name = name, Maker = maker, Category = c, Variant = v, Length = l, Height = h, MassKg = mass, PowerKw = kw, Specs = specs.ToArray() });
        }
        M("HT-8", "HT-8 Cargo 6x6", "Halvard Nutzfahrzeuge", EquipCategory.Transport, 0, 7.8, 3.15, 11800, 240, ("PAYLOAD", "8 000 kg"), ("DRIVE", "6x6 selectable"), ("FUEL CAPACITY", "300 L"), ("TYRES", "395/85 R20"));
        M("HT-12", "HT-12 Heavy 8x8", "Halvard Nutzfahrzeuge", EquipCategory.Transport, 1, 9.4, 3.2, 17600, 330, ("PAYLOAD", "15 000 kg"), ("DRIVE", "8x8 permanent"), ("FUEL CAPACITY", "400 L"), ("LOAD SYSTEM", "Hook-lift flatrack"));
        M("K4-T", "K4 Bulk Fuel Tanker 6x6", "Brenner Karosserie", EquipCategory.Transport, 2, 8.1, 3.0, 12900, 240, ("TANK VOLUME", "9 000 L"), ("DRIVE", "6x6 selectable"), ("PUMP RATE", "600 L/min"), ("COMPARTMENTS", "3"));
        M("LU-2", "LU-2 Hardtop 4x4", "Osric Motor Works", EquipCategory.Utility, 0, 4.65, 2.05, 2350, 110, ("SEATS", "5"), ("PAYLOAD", "900 kg"), ("DRIVE", "4x4, low range"), ("FUEL CAPACITY", "90 L"));
        M("LU-3", "LU-3 Pickup 4x4", "Osric Motor Works", EquipCategory.Utility, 1, 5.1, 1.95, 2280, 110, ("SEATS", "2 + 2"), ("PAYLOAD", "1 150 kg"), ("DRIVE", "4x4, low range"), ("LOAD BED", "2.3 m"));
        M("EX-21", "EX-21 Tracked Excavator", "Tolland Plant", EquipCategory.Engineering, 0, 7.6, 3.2, 21400, 122, ("BUCKET", "1.1 m3"), ("DIG DEPTH", "6.4 m"), ("TRACK WIDTH", "600 mm"), ("HYD. FLOW", "2 x 210 L/min"));
        M("WL-14", "WL-14 Wheel Loader", "Tolland Plant", EquipCategory.Engineering, 1, 7.3, 3.3, 13900, 129, ("BUCKET", "2.4 m3"), ("TIPPING LOAD", "9 600 kg"), ("TYRES", "20.5 R25"), ("STEERING", "Articulated, 40 deg"));
        M("PG-40", "PG-40 Trailer Generator", "Varga Energetika", EquipCategory.Generator, 0, 4.4, 2.3, 1650, 36, ("OUTPUT", "40 kVA / 32 kW"), ("VOLTAGE", "400/230 V 50 Hz"), ("AUTONOMY", "14 h at 75 %"), ("NOISE", "64 dB(A) at 7 m"));
        M("PG-150", "PG-150 Twin-Axle Generator", "Varga Energetika", EquipCategory.Generator, 1, 5.9, 2.65, 3900, 132, ("OUTPUT", "150 kVA / 120 kW"), ("VOLTAGE", "400/230 V 50 Hz"), ("AUTONOMY", "11 h at 75 %"), ("PARALLEL", "Up to 4 sets"));
        M("FA-4", "FA-4 Field Ambulance 4x4", "Osric Motor Works", EquipCategory.Ambulance, 0, 5.7, 2.9, 3950, 130, ("STRETCHERS", "2 + 1 seated"), ("DRIVE", "4x4, low range"), ("COMPARTMENT", "3.1 x 1.9 m"), ("CLIMATE", "Heating + A/C"));
        M("FA-4L", "FA-4L Long-Body Ambulance", "Osric Motor Works", EquipCategory.Ambulance, 1, 6.3, 2.9, 4300, 130, ("STRETCHERS", "4 or 2 + 4 seated"), ("DRIVE", "4x4, low range"), ("COMPARTMENT", "3.7 x 1.9 m"), ("CLIMATE", "Heating + A/C"));
        M("CS-7", "CS-7 Comms Shelter Vehicle", "Lindqvist Systemteknik", EquipCategory.Comms, 0, 6.6, 3.1, 9200, 180, ("MAST", "12 m pneumatic"), ("SHELTER", "ISO 10 ft, shielded"), ("WORKSTATIONS", "3"), ("POWER", "8 kVA on-board"));
        M("ST-2", "ST-2 Satellite Terminal Trailer", "Lindqvist Systemteknik", EquipCategory.Comms, 1, 4.7, 3.3, 1480, 6, ("REFLECTOR", "2.4 m"), ("DEPLOY TIME", "20 min, 2 persons"), ("POWER", "2 kVA external"), ("STOWED HEIGHT", "2.45 m"));
        M("FS-20", "FS-20 Field Shelter 20 ft", "Brenner Karosserie", EquipCategory.Infrastructure, 0, 6.06, 2.9, 3100, 9, ("FLOOR AREA", "13.9 m2"), ("INSULATION", "60 mm sandwich"), ("POWER INLET", "32 A 3-phase"), ("CLIMATE", "5 kW heat pump"));
        M("WB-5", "WB-5 Water Bowser 5000 L", "Varga Energetika", EquipCategory.Infrastructure, 1, 5.3, 2.35, 1900, 4, ("TANK VOLUME", "5 000 L potable"), ("PUMP", "2 in, 400 L/min"), ("AXLES", "Tandem, braked"), ("LINING", "Food-grade epoxy"));
    }

    void BuildTechs()
    {
        var rng = new Random(9001);
        string[] names =
        {
            "I. Marcenko", "T. Hallberg", "S. Okonkwo", "M. Dufresne", "K. Vasilakis", "J. Thornbury", "E. Nowak", "R. Castellanos",
            "H. Brandvold", "L. Petrescu", "A. Kowalczyk", "D. Meinhardt", "F. O'Rourke", "N. Soerensen", "P. Albrecht", "C. Marchetti"
        };
        string[] trades =
        {
            "Inspector (QA)", "Vehicle Mechanic", "Vehicle Mechanic", "Plant Fitter", "Auto Electrician", "Comms Technician", "Vehicle Mechanic",
            "Inspector (QA)", "Vehicle Mechanic", "Plant Fitter", "Auto Electrician", "Vehicle Mechanic",
            "Inspector (QA)", "Vehicle Mechanic", "Auto Electrician", "Plant Fitter"
        };
        string[] certs =
        {
            "Vehicle inspection authority", "HV electrical safety", "Hydraulic systems Cat. B", "Lifting equipment examiner",
            "Welding EN ISO 9606", "Air-conditioning F-gas", "RF safety awareness", "Workshop first aid"
        };
        for (int i = 0; i < names.Length; i++)
        {
            var fac = i < 7 ? Facilities[0] : i < 12 ? Facilities[1] : Facilities[2];
            var t = new Technician { Id = $"T{i + 1:D2}", Name = names[i], Trade = trades[i], Grade = $"Grade {new[] { "II", "III", "IV" }[rng.Next(3)]}", Facility = fac };
            int n = 2 + rng.Next(2), start = rng.Next(certs.Length);
            for (int k = 0; k < n; k++)
                t.Certs.Add(new Cert { Name = certs[(start + k * 3) % certs.Length], Expiry = Today.AddDays(rng.Next(-25, 520)) });
            Techs.Add(t);
        }
    }

    void BuildSuppliers()
    {
        void S(string name, string city, string country, string spec, string contact, int lead, int onTime) =>
            Suppliers.Add(new Supplier
            {
                Id = $"S-{Suppliers.Count + 1:D2}", Name = name, City = city, Country = country, Speciality = spec, Contact = contact,
                LeadDays = lead, OnTimePct = onTime, Contract = $"FA/{2023 + Suppliers.Count % 3}/{417 + Suppliers.Count * 37}"
            });
        S("Brennholt Antriebstechnik GmbH", "Kassel", "DE", "Driveline & braking", "U. Brennholt", 12, 94);
        S("Kessler & Vane Hydraulics Ltd", "Sheffield", "UK", "Hydraulics", "M. Vane", 16, 88);
        S("Nordlys Filtration AS", "Tromsoe", "NO", "Filtration", "A. Nordlys", 9, 97);
        S("Atelier Mecanique Roussel SARL", "Clermont-Ferrand", "FR", "Gaskets & machined parts", "C. Roussel", 14, 91);
        S("Tavira Elastomeros S.A.", "Zaragoza", "ES", "Belts, hoses & seals", "J. Tavira", 11, 93);
        S("Ostrava Loziska a.s.", "Ostrava", "CZ", "Bearings", "P. Dvorak", 10, 96);
        S("Lindqvist Elektro AB", "Vaesteraas", "SE", "Electrical components", "S. Lindqvist", 8, 95);
        S("Calder Marsh Tyres Ltd", "Carlisle", "UK", "Tyres", "R. Calder", 18, 84);
        S("Van der Meer Kabeltechniek B.V.", "Eindhoven", "NL", "Cables & harnesses", "L. van der Meer", 13, 92);
        S("Sorrento Batterie S.p.A.", "Salerno", "IT", "Batteries", "G. Sorrento", 15, 89);
    }

    void BuildLocations()
    {
        var rng = new Random(7007);
        string[] rowHolds = { "FILTERS & BELTS", "RUNNING GEAR", "ELECTRICAL", "SEALS, GASKETS & HOSES" };
        for (int r = 0; r < 4; r++)
            for (int i = 0; i < 6; i++)
                Locations.Add(new StorageLocation
                {
                    Code = $"{(char)('A' + r)}-{i + 1:D2}", Kind = LocKind.Rack, Zone = $"RACKING AISLE {(char)('A' + r)}", Holds = rowHolds[r], Capacity = 60,
                    TempC = Math.Round(14 + rng.NextDouble() * 5, 1), Humidity = rng.Next(40, 56), X = 3 + i * 3.1, Y = 3 + r * 4.2, W = 2.9, D = 1.3, H = 4.2
                });
        Locations.Add(new StorageLocation { Code = "K-01", Kind = LocKind.Cage, Zone = "CLIMATE-CONTROLLED CAGE", Holds = "BATTERIES", Capacity = 150, TempC = 18.4, Humidity = 41, X = 24, Y = 3, W = 5, D = 4.6, H = 3.2 });
        Locations.Add(new StorageLocation { Code = "K-02", Kind = LocKind.Cage, Zone = "CLIMATE-CONTROLLED CAGE", Holds = "ELECTRONICS & COMMS", Capacity = 90, TempC = 21.8, Humidity = 44, X = 24, Y = 9.4, W = 5, D = 4.6, H = 3.2 });
        string[] cHolds = { "TYRES", "TYRES", "TYRES", "PUMPS & ASSEMBLIES", "PUMPS & ASSEMBLIES", "INJECTION EQUIPMENT", "BULK / OVERFLOW", "BULK / OVERFLOW" };
        for (int i = 0; i < 8; i++)
            Locations.Add(new StorageLocation
            {
                Code = $"C-{i + 1:D2}", Kind = LocKind.Container, Zone = "CONTAINER YARD", Holds = cHolds[i], Capacity = 190,
                TempC = Math.Round(9 + rng.NextDouble() * 20, 1), Humidity = rng.Next(48, 78), X = i < 4 ? 32 : 39.2, Y = 2 + (i % 4) * 3.3, W = 6.1, D = 2.44, H = 2.6
            });
        for (int i = 0; i < 10; i++)
            Locations.Add(new StorageLocation
            {
                Code = $"E-{i + 1:D2}", Kind = LocKind.Bay, Zone = "EQUIPMENT BAYS", Holds = "EQUIPMENT ASSET", Capacity = 1,
                TempC = Math.Round(11 + rng.NextDouble() * 4, 1), Humidity = rng.Next(52, 66), X = 2 + i * 3.9, Y = 21, W = 3.5, D = 7.5, H = 0
            });
        for (int i = 0; i < 3; i++)
            Locations.Add(new StorageLocation
            {
                Code = $"L-{i + 1:D2}", Kind = LocKind.Dock, Zone = "LOADING AREA", Holds = "GOODS IN / OUT", Capacity = 1,
                TempC = 8.5, Humidity = 71, X = 42, Y = 17 + i * 4.2, W = 4.5, D = 3.4, H = 1.1
            });
    }

    void BuildParts()
    {
        var rng = new Random(5150);
        (string n, PartKind k, SubKind s, string cats, double cost, int sup)[] t =
        {
            ("Oil filter element, spin-on", PartKind.Filter, SubKind.Engine, "TUEGAC", 18.4, 2), ("Fuel filter / water separator", PartKind.Filter, SubKind.Fuel, "TUEGAC", 31.2, 2),
            ("Air filter, primary element", PartKind.Filter, SubKind.Engine, "TEG", 64.0, 2), ("Air filter, cabin & shelter", PartKind.Filter, SubKind.Hvac, "ACP", 22.5, 2),
            ("Hydraulic return filter", PartKind.Filter, SubKind.Hydraulics, "EP", 47.9, 2), ("V-belt, alternator drive", PartKind.Belt, SubKind.Engine, "TUA", 14.9, 4),
            ("Serpentine belt, 8-rib", PartKind.Belt, SubKind.Cooling, "TEGC", 38.6, 4), ("Fan belt set, matched pair", PartKind.Belt, SubKind.Cooling, "UGA", 27.3, 4),
            ("Battery 12 V 170 Ah", PartKind.Battery, SubKind.Electrical, "TEGC", 214.0, 9), ("Battery 12 V 95 Ah AGM", PartKind.Battery, SubKind.Electrical, "UAP", 168.0, 9),
            ("Brake pad set, front axle", PartKind.BrakePad, SubKind.Brakes, "TUA", 96.5, 0), ("Brake lining kit, rear bogie", PartKind.BrakePad, SubKind.Brakes, "TC", 142.0, 0),
            ("Brake disc, ventilated", PartKind.BrakePad, SubKind.Brakes, "UA", 88.0, 0), ("Wheel bearing kit, hub", PartKind.Bearing, SubKind.Axle, "TUAC", 73.2, 5),
            ("Kingpin bearing set", PartKind.Bearing, SubKind.Axle, "TA", 119.0, 5), ("Slew drive bearing", PartKind.Bearing, SubKind.Transmission, "E", 412.0, 5),
            ("Track roller, lower", PartKind.Bearing, SubKind.Tracks, "E", 186.0, 5), ("Trailer hub bearing kit", PartKind.Bearing, SubKind.Axle, "GCP", 41.0, 5),
            ("Coolant hose, upper radiator", PartKind.Hose, SubKind.Cooling, "TUEGA", 29.8, 4), ("Hydraulic hose assembly 1/2 in", PartKind.Hose, SubKind.Hydraulics, "EP", 58.0, 1),
            ("Fuel line, braided", PartKind.Hose, SubKind.Fuel, "TUEGAC", 24.6, 4), ("Tyre 395/85 R20 MPT", PartKind.Tyre, SubKind.Axle, "T", 612.0, 7),
            ("Tyre 255/85 R16 AT", PartKind.Tyre, SubKind.Axle, "UA", 248.0, 7), ("Tyre 195 R14 C trailer", PartKind.Tyre, SubKind.Axle, "GCP", 94.0, 7),
            ("Injector nozzle, common-rail", PartKind.Injector, SubKind.Engine, "TUEA", 238.0, 0), ("Injector, genset 4-cyl", PartKind.Injector, SubKind.Engine, "GC", 196.0, 0),
            ("Headlamp unit, LED", PartKind.Lamp, SubKind.Electrical, "TUA", 132.0, 6), ("Work lamp, flood 24 V", PartKind.Lamp, SubKind.Electrical, "EGP", 58.0, 6),
            ("Beacon, rotating amber", PartKind.Lamp, SubKind.Electrical, "EA", 87.0, 6), ("Head gasket set", PartKind.Gasket, SubKind.Engine, "TUEGA", 164.0, 3),
            ("Gearbox gasket & seal kit", PartKind.Gasket, SubKind.Transmission, "TUEA", 77.0, 3), ("Exhaust manifold gasket", PartKind.Gasket, SubKind.Engine, "GC", 21.0, 3),
            ("Coolant pump assembly", PartKind.Pump, SubKind.Cooling, "TUEGA", 205.0, 0), ("Fuel lift pump", PartKind.Pump, SubKind.Fuel, "TUEGAC", 118.0, 0),
            ("Hydraulic gear pump", PartKind.Pump, SubKind.Hydraulics, "EP", 742.0, 1), ("Water transfer pump, 2 in", PartKind.Pump, SubKind.Pump, "P", 389.0, 1),
            ("Fuse kit, blade 24 V", PartKind.Fuse, SubKind.Electrical, "TUEGACP", 12.0, 6), ("AVR module, 3-phase", PartKind.Fuse, SubKind.Alternator, "G", 276.0, 6),
            ("Relay, starter 24 V", PartKind.Fuse, SubKind.Electrical, "TUEA", 34.0, 6), ("Distribution breaker 63 A", PartKind.Fuse, SubKind.Panel, "GCP", 49.0, 6),
            ("Tank level sender unit", PartKind.Fuse, SubKind.Fuel, "TGP", 37.0, 6), ("Harness, trailer socket", PartKind.Cable, SubKind.Electrical, "TGP", 52.0, 8),
            ("RF coax jumper, N-type", PartKind.Cable, SubKind.Rack, "C", 44.0, 8), ("Mast guy line set", PartKind.Cable, SubKind.Mast, "C", 96.0, 8),
            ("Antenna feed cable, 10 m", PartKind.Cable, SubKind.Dish, "C", 128.0, 8), ("Power inlet cable 32 A", PartKind.Cable, SubKind.Panel, "GCP", 71.0, 8),
            ("Hydraulic cylinder seal kit", PartKind.Seal, SubKind.Hydraulics, "EP", 66.0, 1), ("Axle shaft seal", PartKind.Seal, SubKind.Axle, "TUA", 17.5, 3),
            ("Mast section seal kit", PartKind.Seal, SubKind.Mast, "C", 58.0, 1), ("Door seal, shelter & enclosure", PartKind.Seal, SubKind.Frame, "GACP", 39.0, 4),
            ("Stretcher bearer rail kit", PartKind.Bearing, SubKind.Medical, "A", 143.0, 3), ("HVAC blower motor", PartKind.Pump, SubKind.Hvac, "ACP", 187.0, 6),
            ("Alternator bearing, drive end", PartKind.Bearing, SubKind.Alternator, "G", 46.0, 5), ("Control panel gauge cluster", PartKind.Lamp, SubKind.Panel, "GC", 164.0, 6),
            ("Clutch friction plate", PartKind.BrakePad, SubKind.Transmission, "TU", 221.0, 0),
        };
        double[] vol = { .5, .3, 2.2, .8, .5, .6, 4, .3, .7, .3, 2.5, .1, .6, .2 };
        var counters = new Dictionary<string, int>();
        for (int i = 0; i < t.Length; i++)
        {
            var d = t[i];
            var p = new Part
            {
                PartNo = $"{4400 + (int)d.k * 37 + i:D4}-{rng.Next(100, 999)}-{(char)('A' + rng.Next(6))}", Name = d.n, Kind = d.k, Sub = d.s, Cats = d.cats, UnitCost = d.cost,
                Supplier = Suppliers[d.sup], Stock = rng.Next(5, 58), Reorder = rng.Next(6, 20), Volume = vol[(int)d.k]
            };
            if (i % 9 == 4) p.Stock = Math.Max(1, p.Reorder - rng.Next(2, 5));
            string group = d.k switch
            {
                PartKind.Filter or PartKind.Belt => "A", PartKind.Bearing or PartKind.BrakePad => "B",
                PartKind.Battery => "K1", PartKind.Tyre => "C1", PartKind.Pump => "C4", PartKind.Injector => "C6",
                PartKind.Seal or PartKind.Gasket or PartKind.Hose => "D",
                _ => d.s is SubKind.Rack or SubKind.Dish or SubKind.Mast or SubKind.Panel ? "K2" : "C"
            };
            int n = counters[group] = counters.GetValueOrDefault(group) + 1;
            string code = group switch
            {
                "K1" => "K-01", "K2" => "K-02", "C1" => $"C-{1 + (n - 1) % 3:D2}", "C4" => $"C-{4 + (n - 1) % 2:D2}", "C6" => "C-06",
                _ => $"{group}-{1 + (n - 1) % 6:D2}"
            };
            p.Location = Locations.First(l => l.Code == code);
            p.Location.Parts.Add(p);
            Parts.Add(p);
        }
    }

    static readonly string[] Pools =
    {
        "Transport Pool", "Utility Vehicle Pool", "Engineer Plant Park", "Power & Utilities Pool", "Medical Support Pool", "Signals Support Pool", "Infrastructure Reserve"
    };

    void BuildAssets()
    {
        int[] counts = { 62, 58, 30, 36, 24, 26, 24 };
        for (int c = 0; c < counts.Length; c++)
        {
            var cat = (EquipCategory)c;
            var models = Models.Where(m => m.Category == cat).ToList();
            for (int i = 0; i < counts[c]; i++)
            {
                int seed = 1000 + c * 500 + i;
                var rng = new Random(seed);
                var model = models[rng.Next(models.Count)];
                int year = 2009 + rng.Next(17);
                double fr = rng.NextDouble();
                var fac = Facilities[fr < .38 ? 0 : fr < .54 ? 1 : fr < .68 ? 2 : fr < .85 ? 3 : 4];
                int age = 2026 - year;
                double score = Math.Clamp(97 - age * 2.2 + rng.Next(-11, 9), 24, 98);
                bool hours = cat is EquipCategory.Engineering or EquipCategory.Generator or EquipCategory.Infrastructure;
                var a = new Asset
                {
                    Id = $"{Catalog.CatCode(cat)}-{101 + i * 3 + rng.Next(3):D4}",
                    Serial = $"{model.Maker[..3].ToUpperInvariant()}{model.Code.Replace("-", "")}-{year % 100:D2}-{rng.Next(1000, 999999):D6}",
                    Model = model, Facility = fac, Pool = Pools[c], Year = year, Seed = seed, Score = score,
                    Usage = Math.Round((age + .4) * (hours ? rng.Next(180, 520) : rng.Next(6000, 14000))),
                    SubCond = Enumerable.Range(0, 8).Select(_ => Math.Clamp(score + rng.Next(-18, 15), 8, 99)).ToArray(),
                    Location = $"HS-{(char)('P' + rng.Next(6))}{rng.Next(1, 40):D2}"
                };
                Assets.Add(a);
                _assetById[a.Id] = a;

                int n = rng.Next(3, 7);
                for (int k = 0; k < n; k++)
                {
                    double tr = rng.NextDouble();
                    var type = tr < .46 ? TaskType.Service : tr < .76 ? TaskType.Inspection : tr < .95 ? TaskType.Repair : TaskType.Overhaul;
                    int days = DaysFor(type, rng);
                    NewTask(a, type, Today.AddDays(-rng.Next(days + 2, 338)), days, TaskState.Completed, rng);
                }
                // every asset is inspected at least once a year, so every dossier has an inspection record
                if (a.Inspections.Count == 0)
                    NewTask(a, TaskType.Inspection, Today.AddDays(-rng.Next(20, 330)), 1, TaskState.Completed, rng);

                double r = rng.NextDouble();
                if (r < .09)
                    NewTask(a, TaskType.Inspection, Today.AddDays(-rng.Next(0, 2)), rng.Next(2, 4), TaskState.InProgress, rng);
                else if (r < .20)
                {
                    var cands = Parts.Where(p => p.Fits(cat)).OrderBy(p => p.PartNo).ToList();
                    var part = cands[(c * 3 + rng.Next(2)) % cands.Count];
                    part.Stock = 0;
                    NewTask(a, TaskType.Repair, Today.AddDays(-rng.Next(2, 12)), rng.Next(3, 7), TaskState.AwaitingParts, rng, part);
                }
                else if (r < .37)
                {
                    int off = rng.Next(-1, 13);
                    NewTask(a, rng.NextDouble() < .75 ? TaskType.Service : TaskType.Repair, Today.AddDays(off), rng.Next(1, 5), off <= 0 ? TaskState.InProgress : TaskState.Planned, rng);
                }
                else
                {
                    if (rng.NextDouble() < .42) NewTask(a, TaskType.Service, Today.AddDays(rng.Next(16, 44)), rng.Next(1, 4), TaskState.Planned, rng);
                    if (rng.NextDouble() < .22) NewTask(a, TaskType.Inspection, Today.AddDays(rng.Next(2, 30)), 1, TaskState.Planned, rng);
                }
                if (rng.NextDouble() < .2) NewTask(a, TaskType.Milestone, Today.AddDays(rng.Next(3, 40)), 1, TaskState.Planned, rng);
                a.Tasks.Sort((x, y) => x.Start.CompareTo(y.Start));
                a.Inspections.Sort((x, y) => y.Date.CompareTo(x.Date));
            }
        }
    }

    static int DaysFor(TaskType t, Random rng) => t switch
    {
        TaskType.Service => rng.Next(1, 4), TaskType.Inspection => rng.Next(1, 3), TaskType.Repair => rng.Next(2, 7),
        TaskType.Overhaul => rng.Next(8, 15), _ => 1
    };

    static string RepairTitle(SubKind k) => k switch
    {
        SubKind.Engine => "Oil leak rectification", SubKind.Transmission => "Gear selection fault", SubKind.Cooling => "Coolant loss rectification",
        SubKind.Electrical => "Charging fault rectification", SubKind.Axle => "Hub play rectification", SubKind.Brakes => "Brake imbalance rectification",
        SubKind.Fuel => "Fuel delivery fault", SubKind.Hydraulics => "Hydraulic leak rectification", SubKind.Tracks => "Track roller replacement",
        SubKind.Alternator => "Output voltage instability", SubKind.Panel => "Control fault rectification", SubKind.Mast => "Mast extension fault",
        SubKind.Rack => "Equipment rack fault", SubKind.Dish => "Feed alignment correction", SubKind.Hvac => "Climate unit fault",
        SubKind.Medical => "Casualty fit repair", SubKind.Frame => "Structure & seal repair", _ => "Pump output fault"
    };

    MaintTask NewTask(Asset a, TaskType type, DateTime start, int days, TaskState state, Random rng, Part? forcePart = null, int forceSub = -1)
    {
        var subs = Catalog.SubsOf(a.Category);
        int sub = forceSub >= 0 ? forceSub : rng.Next(subs.Length);
        if (forcePart != null)
        {
            int idx = Array.FindIndex(subs, s => s.Kind == forcePart.Sub);
            if (idx >= 0) sub = idx;
        }
        var fac = MaintFacility(a.Facility);
        var crew = Techs.Where(t => t.Facility == fac).ToList();
        var inspectors = crew.Where(t => t.Trade.StartsWith("Inspector")).ToList();
        var fitters = crew.Where(t => !t.Trade.StartsWith("Inspector")).ToList();
        var tech = type == TaskType.Inspection && inspectors.Count > 0 ? inspectors[rng.Next(inspectors.Count)] : fitters[rng.Next(fitters.Count)];
        bool hours = a.Category is EquipCategory.Engineering or EquipCategory.Generator or EquipCategory.Infrastructure;
        string subName = subs[sub].Name.ToLowerInvariant();
        string title = type switch
        {
            TaskType.Service => (hours ? new[] { "250 h service", "500 h service", "1 000 h service", "Annual service" } : new[] { "5 000 km service", "15 000 km service", "Annual service", "Winterisation service" })[rng.Next(4)] + " · " + subName,
            TaskType.Inspection => new[] { "Periodic technical inspection", "Safety inspection", "Pre-issue inspection", "Acceptance inspection" }[rng.Next(4)],
            TaskType.Repair => RepairTitle(subs[sub].Kind) + " · " + subName,
            TaskType.Overhaul => "Base overhaul · " + subName,
            _ => "Certificate renewal due"
        };
        int checks = Catalog.Checklists[(int)type].Length;
        var t = new MaintTask
        {
            Id = $"WO-26-{++_woSeq:D5}", Asset = a, Type = type, Title = title, Start = start, Days = days, Facility = fac, Tech = tech, State = state, Sub = sub,
            LabourHours = type switch { TaskType.Service => rng.Next(3, 12), TaskType.Inspection => rng.Next(2, 6), TaskType.Repair => rng.Next(4, 22), TaskType.Overhaul => rng.Next(60, 140), _ => 0.5 },
            DelayDays = state == TaskState.Completed && rng.NextDouble() < .17 ? rng.Next(1, 5) : 0,
            Checks = Enumerable.Range(0, checks).Select(i => state == TaskState.Completed || (state == TaskState.InProgress && i < 2)).ToArray()
        };
        if (forcePart != null) t.Parts.Add(new PartNeed(forcePart, rng.Next(1, 3)));
        else if (type is TaskType.Service or TaskType.Repair or TaskType.Overhaul)
        {
            var cands = Parts.Where(p => p.Fits(a.Category) && p.Sub == subs[sub].Kind).ToList();
            if (cands.Count == 0) cands = Parts.Where(p => p.Fits(a.Category)).ToList();
            int n = Math.Min(cands.Count, type == TaskType.Overhaul ? rng.Next(2, 4) : rng.Next(1, 3));
            foreach (var p in cands.OrderBy(_ => rng.Next()).Take(n))
                t.Parts.Add(new PartNeed(p, p.Kind == PartKind.Tyre ? rng.Next(1, 5) : rng.Next(1, 4)));
        }
        a.Tasks.Add(t);
        Tasks.Add(t);
        _taskById[t.Id] = t;
        if (state == TaskState.Completed)
        {
            foreach (var p in t.Parts)
                Moves.Add(new StockMove { Date = t.End, Part = p.Part, Qty = -p.Qty, Kind = "ISSUE", Ref = t.Id });
            if (type == TaskType.Inspection)
            {
                double o = rng.NextDouble();
                a.Inspections.Add(new InspectionRecord
                {
                    Date = t.End, Ref = $"IR-{t.Id[6..]}", Inspector = tech.Name,
                    Outcome = o < .70 ? "PASS" : o < .92 ? "PASS WITH REMARKS" : "FAIL - REINSPECT",
                    Remarks = o < .70 ? "No defects recorded. Plates and documentation verified." : o < .92
                        ? $"Wear noted on {subs[rng.Next(subs.Length)].Name.ToLowerInvariant()}; monitor at next service."
                        : $"Defect on {subs[rng.Next(subs.Length)].Name.ToLowerInvariant()} raised for corrective repair."
                });
            }
        }
        return t;
    }

    void BuildRequests()
    {
        var rng = new Random(3303);
        string[] requesters = { "B. Whitlow, Stores Supervisor", "O. Ferreira, Parts Controller", "V. Antonescu, Workshop Planner", "G. Hartmann, Stores Supervisor" };
        string[] why =
        {
            "Routine replenishment to restore stock above reorder level.", "Consumption forecast for scheduled services in the coming quarter.",
            "Stock held below reorder level following corrective repairs.", "Replacement of items issued against open work orders."
        };
        PurchaseRequest Make(DateTime raised, Supplier s)
        {
            var pr = new PurchaseRequest { Id = $"PR-26-{++_prSeq:D4}", Raised = raised, Supplier = s, Requester = requesters[rng.Next(requesters.Length)], Justification = why[rng.Next(why.Length)] };
            Requests.Add(pr);
            return pr;
        }
        for (int m = 0; m < 12; m++)
        {
            int n = 3 + rng.Next(2);
            var days = Enumerable.Range(0, n).Select(_ => rng.Next(1, 28)).OrderBy(d => d).ToList();
            foreach (int day in days)
            {
                var raised = new DateTime(2026, m + 1, day);
                if (raised >= Today) continue;
                var s = Suppliers[rng.Next(Suppliers.Count)];
                var pr = Make(raised, s);
                var stock = Parts.Where(p => p.Supplier == s && p.Stock > 0).OrderBy(_ => rng.Next()).Take(rng.Next(2, 5)).ToList();
                foreach (var p in stock)
                    pr.Lines.Add(new PrLine(p, p.UnitCost > 300 ? rng.Next(2, 8) : p.UnitCost > 100 ? rng.Next(4, 16) : rng.Next(10, 48), p.UnitCost));
                double age = (Today - raised).TotalDays;
                if (age > 34)
                {
                    if (rng.NextDouble() < .06) { pr.State = PrState.Rejected; continue; }
                    pr.State = PrState.Delivered; pr.Stage = 2;
                    pr.ApprovedOn = raised.AddDays(rng.Next(1, 5)); pr.OrderedOn = pr.ApprovedOn.Value.AddDays(rng.Next(1, 3));
                    pr.DispatchedOn = pr.OrderedOn.Value.AddDays(Math.Max(1, s.LeadDays - rng.Next(3, 6)));
                    pr.ReceivedOn = pr.OrderedOn.Value.AddDays(s.LeadDays + (rng.Next(100) < s.OnTimePct ? 0 : rng.Next(2, 9)));
                    foreach (var l in pr.Lines)
                    {
                        Moves.Add(new StockMove { Date = pr.ReceivedOn.Value, Part = l.Part, Qty = l.Qty, Kind = "RECEIPT", Ref = pr.Id });
                        l.Part.Replen.Add(new Replenishment(pr.ReceivedOn.Value, l.Qty, pr.Id, "RECEIVED"));
                    }
                }
                else
                {
                    double r = rng.NextDouble();
                    if (r < .34) { pr.State = PrState.Submitted; pr.Stage = rng.Next(2); }
                    else
                    {
                        pr.Stage = 2; pr.ApprovedOn = raised.AddDays(rng.Next(1, 4)); pr.State = PrState.Approved;
                        if (r > .52) { pr.State = PrState.Ordered; pr.OrderedOn = pr.ApprovedOn.Value.AddDays(1); }
                        if (r > .76) { pr.State = PrState.InTransit; pr.DispatchedOn = pr.OrderedOn!.Value.AddDays(2); }
                    }
                    foreach (var l in pr.Lines) l.Part.Replen.Add(new Replenishment(pr.Eta, l.Qty, pr.Id, Catalog.PrStateName(pr.State)));
                }
            }
        }
        // every part that work orders are waiting for is on an outstanding order
        int k = 0;
        foreach (var g in Parts.Where(p => p.Stock == 0).GroupBy(p => p.Supplier))
        {
            var raised = Today.AddDays(-rng.Next(7, 20));
            var pr = Make(raised, g.Key);
            pr.Stage = 2; pr.ApprovedOn = raised.AddDays(1); pr.OrderedOn = raised.AddDays(2); pr.State = PrState.Ordered;
            if (k++ % 3 != 2) { pr.State = PrState.InTransit; pr.DispatchedOn = raised.AddDays(4); }
            foreach (var p in g)
            {
                pr.Lines.Add(new PrLine(p, p.UnitCost > 300 ? 6 : 24, p.UnitCost));
                p.Replen.Add(new Replenishment(pr.Eta, pr.Lines[^1].Qty, pr.Id, Catalog.PrStateName(pr.State)));
            }
        }
        foreach (var p in Parts) p.Replen.Sort((a, b) => b.Date.CompareTo(a.Date));
        Requests.Sort((a, b) => b.Raised.CompareTo(a.Raised));
    }

    void BuildBaysAndDocks()
    {
        var bays = Locations.Where(l => l.Kind == LocKind.Bay).ToList();
        var held = Assets.Where(a => a.Facility == Facilities[0] && a.Status != AdminStatus.Available)
            .OrderBy(a => a.Seed % 7).ThenBy(a => a.Id).Take(8).ToList();
        int[] slots = { 0, 1, 2, 4, 5, 6, 8, 9 };
        for (int i = 0; i < held.Count; i++)
        {
            bays[slots[i]].Occupant = held[i];
            held[i].Location = bays[slots[i]].Code;
        }
        var docks = Locations.Where(l => l.Kind == LocKind.Dock).ToList();
        var inbound = Requests.Where(r => r.State == PrState.InTransit).OrderBy(r => r.Eta).FirstOrDefault();
        docks[0].DockNote = inbound != null ? $"INBOUND · {inbound.Id} · {inbound.Supplier.Name}" : "INBOUND · scheduled delivery";
        docks[2].DockNote = "OUTBOUND · stores transfer to FMW-11 Brackenfell";
    }

    // ───────────────────────────── changes ─────────────────────────────

    void Run(string k, string a = "", string b = "", double x = 0, double y = 0, string t = "")
    {
        var c = new Cmd { K = k, A = a, B = b, X = x, Y = y, T = t };
        if (!Apply(c)) return;
        _log.Add(c);
        if (_batching) return;
        Persist();
        Changed?.Invoke();
    }

    bool _batching;

    /// <summary>Applies several changes as one: a single save and a single change notification.</summary>
    public void Batch(Action changes)
    {
        _batching = true;
        try { changes(); }
        finally { _batching = false; }
        Persist();
        Changed?.Invoke();
    }

    void Persist()
    {
        LastSaved = DateTime.Now;
        try { AppServices.State?.Save(JsonSerializer.Serialize(_log, StateJson.Default.ListCmd)); }
        catch (Exception) { /* storage unavailable: changes stay in memory */ }
    }

    public void MoveTask(MaintTask t, DateTime start, int days) => Run("move", t.Id, x: (start - Today).TotalDays, y: days);
    public void SetTaskState(MaintTask t, TaskState s) => Run("state", t.Id, x: (int)s);
    public void ToggleCheck(MaintTask t, int i) => Run("check", t.Id, x: i);
    public void AssignTech(MaintTask t, Technician tech) => Run("tech", t.Id, tech.Id);
    public void AddTask(Asset a, TaskType type, int startOffset, int days) => Run("add", a.Id, x: (int)type, y: startOffset, t: days.ToString());
    public void AddFinding(Asset a, int sub, int severity, string text) => Run("finding", a.Id, x: sub, y: severity, t: text);
    public void AddPin(Asset a, double x, double y, string text) => Run("pin", a.Id, x: x, y: y, t: text);
    public void RemovePin(Asset a, int index) => Run("unpin", a.Id, x: index);
    public void PrAction(PurchaseRequest pr, string action) => Run("pr", pr.Id, action);
    public void RaiseRequest(Part p, int qty) => Run("raise", p.PartNo, x: qty);
    public void SetLeave(Technician t, bool onLeave) => Run("leave", t.Id, x: onLeave ? 1 : 0);
    public void RenewCert(Technician t, int index) => Run("cert", t.Id, x: index);

    public void Reset()
    {
        _log.Clear();
        Generate();
        Persist();
        Changed?.Invoke();
    }

    /// <summary>Marks the local store as synchronised now (the demonstration has no remote service).</summary>
    public void Touch()
    {
        Persist();
        Changed?.Invoke();
    }

    bool Apply(Cmd c)
    {
        switch (c.K)
        {
            case "move":
            {
                if (!_taskById.TryGetValue(c.A, out var t) || t.State == TaskState.Completed) return false;
                t.Start = Today.AddDays(Math.Round(c.X));
                t.Days = Math.Clamp((int)c.Y, 1, 60);
                t.Asset.Tasks.Sort((x, y) => x.Start.CompareTo(y.Start));
                return true;
            }
            case "state":
            {
                if (!_taskById.TryGetValue(c.A, out var t) || t.State == TaskState.Completed) return false;
                var s = (TaskState)(int)c.X;
                if (s == TaskState.InProgress)
                {
                    if (t.State == TaskState.AwaitingParts) return false;
                    if (t.Start > Today) t.Start = Today;
                    if (t.End <= Today) t.Days = (int)(Today - t.Start).TotalDays + 1;
                }
                t.State = s;
                if (s == TaskState.Completed) Complete(t);
                return true;
            }
            case "check":
            {
                if (!_taskById.TryGetValue(c.A, out var t) || t.State == TaskState.Completed) return false;
                int i = (int)c.X;
                if (i < 0 || i >= t.Checks.Length) return false;
                t.Checks[i] = !t.Checks[i];
                return true;
            }
            case "tech":
            {
                var tech = Techs.FirstOrDefault(x => x.Id == c.B);
                if (!_taskById.TryGetValue(c.A, out var t) || tech == null) return false;
                t.Tech = tech;
                return true;
            }
            case "add":
            {
                if (!_assetById.TryGetValue(c.A, out var a)) return false;
                var rng = new Random(a.Seed * 31 + a.Tasks.Count);
                NewTask(a, (TaskType)(int)c.X, Today.AddDays((int)c.Y), int.TryParse(c.T, out int d) ? d : 1, TaskState.Planned, rng);
                a.Tasks.Sort((x, y) => x.Start.CompareTo(y.Start));
                return true;
            }
            case "finding":
            {
                if (!_assetById.TryGetValue(c.A, out var a)) return false;
                int sub = Math.Clamp((int)c.X, 0, 7), sev = Math.Clamp((int)c.Y, 0, 3);
                a.Findings.Insert(0, new Finding { Date = Today, Sub = sub, Severity = sev, Text = c.T });
                a.Score = Math.Max(5, a.Score - new[] { 0, 2, 7, 14 }[sev]);
                a.SubCond[sub] = Math.Max(4, a.SubCond[sub] - new[] { 2, 9, 22, 40 }[sev]);
                if (sev >= 2)
                {
                    var rng = new Random(a.Seed * 17 + a.Tasks.Count);
                    var t = NewTask(a, TaskType.Repair, Today.AddDays(sev == 3 ? 1 : 3), 3, TaskState.Planned, rng, forceSub: sub);
                    if (t.Parts.Any(p => p.Part.Stock < p.Qty)) t.State = TaskState.AwaitingParts;
                    a.Tasks.Sort((x, y) => x.Start.CompareTo(y.Start));
                }
                return true;
            }
            case "pin":
            {
                if (!_assetById.TryGetValue(c.A, out var a)) return false;
                a.Pins.Add(new Pin { X = c.X, Y = c.Y, Text = c.T });
                return true;
            }
            case "unpin":
            {
                if (!_assetById.TryGetValue(c.A, out var a) || c.X < 0 || c.X >= a.Pins.Count) return false;
                a.Pins.RemoveAt((int)c.X);
                return true;
            }
            case "pr":
            {
                var pr = Requests.FirstOrDefault(r => r.Id == c.A);
                return pr != null && ApplyPr(pr, c.B);
            }
            case "raise":
            {
                var p = Parts.FirstOrDefault(x => x.PartNo == c.A);
                if (p == null) return false;
                var pr = new PurchaseRequest
                {
                    Id = $"PR-26-{++_prSeq:D4}", Raised = Today, Supplier = p.Supplier, Requester = "B. Whitlow, Stores Supervisor",
                    Justification = "Replenishment request raised from the spare-parts catalogue.", State = PrState.Submitted
                };
                pr.Lines.Add(new PrLine(p, Math.Max(1, (int)c.X), p.UnitCost));
                Requests.Insert(0, pr);
                p.Replen.Insert(0, new Replenishment(pr.Eta, pr.Lines[0].Qty, pr.Id, Catalog.PrStateName(pr.State)));
                return true;
            }
            case "leave":
            {
                var t = Techs.FirstOrDefault(x => x.Id == c.A);
                if (t == null) return false;
                t.OnLeave = c.X > 0;
                return true;
            }
            case "cert":
            {
                var t = Techs.FirstOrDefault(x => x.Id == c.A);
                if (t == null || c.X < 0 || c.X >= t.Certs.Count) return false;
                t.Certs[(int)c.X].Expiry = Today.AddYears(2);
                return true;
            }
        }
        return false;
    }

    void Complete(MaintTask t)
    {
        for (int i = 0; i < t.Checks.Length; i++) t.Checks[i] = true;
        if (t.Start > Today) t.Start = Today;
        t.Days = Math.Max(1, (int)(Today - t.Start).TotalDays + 1);
        foreach (var p in t.Parts)
        {
            p.Part.Stock = Math.Max(0, p.Part.Stock - p.Qty);
            Moves.Insert(0, new StockMove { Date = Today, Part = p.Part, Qty = -p.Qty, Kind = "ISSUE", Ref = t.Id });
        }
        var a = t.Asset;
        a.Score = Math.Min(98, a.Score + t.Type switch { TaskType.Overhaul => 18, TaskType.Repair => 9, TaskType.Service => 5, _ => 1 });
        if (t.Type != TaskType.Inspection && t.Type != TaskType.Milestone) a.SubCond[t.Sub] = Math.Min(99, a.SubCond[t.Sub] + 26);
        if (t.Type == TaskType.Inspection)
            a.Inspections.Insert(0, new InspectionRecord
            {
                Date = Today, Ref = $"IR-{t.Id[6..]}", Inspector = t.Tech.Name,
                Outcome = a.Findings.Any(f => f.Date == Today && f.Severity >= 2) ? "PASS WITH REMARKS" : "PASS",
                Remarks = a.Findings.Count > 0 ? $"{a.Findings.Count} finding(s) on record; see inspection findings." : "No defects recorded. Plates and documentation verified."
            });
    }

    bool ApplyPr(PurchaseRequest pr, string action)
    {
        switch (action)
        {
            case "approve" when pr.State == PrState.Submitted:
                if (++pr.Stage >= 2) { pr.State = PrState.Approved; pr.ApprovedOn = Today; }
                break;
            case "reject" when pr.State == PrState.Submitted:
                pr.State = PrState.Rejected;
                break;
            case "resubmit" when pr.State == PrState.Rejected:
                pr.State = PrState.Submitted; pr.Stage = 0;
                break;
            case "order" when pr.State == PrState.Approved:
                pr.State = PrState.Ordered; pr.OrderedOn = Today;
                break;
            case "dispatch" when pr.State == PrState.Ordered:
                pr.State = PrState.InTransit; pr.DispatchedOn = Today;
                break;
            case "receive" when pr.State == PrState.InTransit:
                pr.State = PrState.Delivered; pr.ReceivedOn = Today;
                foreach (var l in pr.Lines)
                {
                    l.Part.Stock += l.Qty;
                    Moves.Insert(0, new StockMove { Date = Today, Part = l.Part, Qty = l.Qty, Kind = "RECEIPT", Ref = pr.Id });
                }
                foreach (var t in Tasks)
                    if (t.State == TaskState.AwaitingParts && t.Parts.All(p => p.Part.Stock >= p.Qty))
                    {
                        t.State = TaskState.Planned;
                        if (t.Start <= Today) t.Start = Today.AddDays(1);
                    }
                foreach (var d in Locations.Where(l => l.Kind == LocKind.Dock))
                    if (d.DockNote != null && d.DockNote.Contains(pr.Id)) d.DockNote = null;
                break;
            default:
                return false;
        }
        foreach (var l in pr.Lines)
        {
            int i = l.Part.Replen.FindIndex(r => r.Ref == pr.Id);
            var rec = new Replenishment(pr.ReceivedOn ?? pr.Eta, l.Qty, pr.Id, pr.State == PrState.Delivered ? "RECEIVED" : Catalog.PrStateName(pr.State));
            if (i >= 0) l.Part.Replen[i] = rec; else l.Part.Replen.Insert(0, rec);
        }
        return true;
    }

    // ───────────────────────────── aggregates ─────────────────────────────

    public double[] MonthlyCost(EquipCategory? c)
    {
        var v = new double[12];
        foreach (var t in Tasks)
            if (t.State == TaskState.Completed && t.End.Year == 2026 && (c == null || t.Asset.Category == c))
                v[t.End.Month - 1] += t.Cost / 1000.0;
        return v;
    }

    public double[] MonthlyCondition(EquipCategory c)
    {
        var set = Assets.Where(a => a.Category == c).ToList();
        double now = set.Average(a => a.Score);
        var v = new double[12];
        var rng = new Random(77 + (int)c);
        for (int m = 0; m < 12; m++)
            v[m] = Math.Round(Math.Clamp(now + (11 - m) * .45 + (m == 11 ? 0 : rng.NextDouble() * 3.2 - 1.6), 0, 100), 1);
        return v;
    }

    public (double[] Issued, double[] Received) MonthlyTurnover()
    {
        double[] i = new double[12], r = new double[12];
        foreach (var m in Moves)
            if (m.Date.Year == 2026)
            {
                if (m.Qty < 0) i[m.Date.Month - 1] -= m.Qty; else r[m.Date.Month - 1] += m.Qty;
            }
        return (i, r);
    }

    public (double[] Done, double[] OnTimePct) MonthlyCompletion(EquipCategory? c)
    {
        double[] d = new double[12], ok = new double[12];
        foreach (var t in Tasks)
            if (t.State == TaskState.Completed && t.End.Year == 2026 && (c == null || t.Asset.Category == c))
            {
                d[t.End.Month - 1]++;
                if (t.DelayDays == 0) ok[t.End.Month - 1]++;
            }
        for (int m = 0; m < 12; m++) ok[m] = d[m] > 0 ? Math.Round(100 * ok[m] / d[m], 1) : 0;
        return (d, ok);
    }

    public double[] MonthlySpend()
    {
        var v = new double[12];
        foreach (var r in Requests)
            if (r.State != PrState.Rejected && r.Raised.Year == 2026) v[r.Raised.Month - 1] += r.Total / 1000.0;
        return v;
    }
}
