using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using ColdStorageMonitor.Models;

namespace ColdStorageMonitor.Services;

/// <summary>
/// Simulated cold store. Each zone is a small thermal model (leakage, door traffic, defrost and a
/// thermostat with hysteresis) cooled by a compressor, so anomalies such as a compressor trip or a
/// door held open show up in the readings the way they would on a real site.
/// </summary>
public sealed class ColdStoreSimulator : ITelemetryFeed
{
    public static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);
    public const int HistorySamples = 240;

    private const double BaseLoadKw = 21.5;
    private const double DefrostHeaterKw = 12;

    private readonly Random _rng = new(4711);
    private readonly ZoneState[] _zones;
    private readonly CompressorState[] _compressors;
    private readonly DoorState[] _doors;
    private DateTime _clock;
    private int _tick;
    private bool _historyRead;

    public ColdStoreSimulator(DateTime now)
    {
        Facility = BuildFacility(now);
        _clock = now - SampleInterval * HistorySamples;

        _zones = Facility.Zones.Select(spec => new ZoneState(spec, _rng)).ToArray();
        _compressors = Facility.Compressors.Select(spec => new CompressorState(spec)).ToArray();
        _doors = Facility.Doors.Select(spec => new DoorState(spec)).ToArray();

        // Stagger the freezer defrost cycles; the blast freezer does not defrost under load.
        Zone("FZ-01").NextDefrostIn = 62;
        Zone("FZ-02").NextDefrostIn = 395;
        Zone("FZ-03").NextDefrostIn = double.PositiveInfinity;

        // CMP-04 has a worn bearing: it still runs, but hotter and rougher than it should.
        Compressor("CMP-04").Wear = 0.68;
    }

    public FacilitySpec Facility { get; }

    public IReadOnlyList<TelemetryFrame> ReadHistory()
    {
        if (_historyRead)
        {
            return [];
        }

        _historyRead = true;
        var frames = new List<TelemetryFrame>(HistorySamples);
        for (var i = 0; i < HistorySamples; i++)
        {
            frames.Add(Step());
        }

        return frames;
    }

    public async IAsyncEnumerable<TelemetryFrame> StreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(SampleInterval);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            yield return Step();
        }
    }

    private TelemetryFrame Step()
    {
        _tick++;
        _clock += SampleInterval;

        RunSchedule();
        StepDoors();
        StepZones();
        StepCompressors();

        var defrosting = _zones.Count(z => z.DefrostRemaining > 0);
        var total = BaseLoadKw + defrosting * DefrostHeaterKw + _compressors.Sum(c => c.PowerKw) + Noise(0.5);

        return new TelemetryFrame(
            _clock,
            _zones.Select(z => new ZoneReading(
                z.Spec.Id,
                Math.Round(z.Temperature + Noise(0.04), 2),
                Math.Round(z.Humidity, 1),
                z.Calling && z.DefrostRemaining <= 0,
                z.DefrostRemaining > 0,
                OpenDoorsFor(z))).ToArray(),
            _compressors.Select(c => new CompressorReading(
                c.Spec.Id,
                c.Status,
                Math.Round(c.Load * 100, 1),
                Math.Round(c.PowerKw, 1),
                Math.Round(c.Suction, 2),
                Math.Round(c.Discharge, 2),
                Math.Round(c.DischargeTemp, 1),
                Math.Round(c.Oil, 2),
                Math.Round(c.Vibration, 2),
                Math.Round(c.RunHours, 2))).ToArray(),
            _doors.Select(d => new DoorReading(
                d.Spec.Id,
                d.IsOpen,
                d.OpenSeconds,
                d.Trailer,
                !d.HeldOpen)).ToArray(),
            _zones.Select(z => new RackReading(z.Spec.Id, z.Used.ToArray())).ToArray(),
            Math.Round(total, 1));
    }

    // ---- events -----------------------------------------------------------------------------

    private void RunSchedule()
    {
        // A fixed opening scene, so the dashboard always starts with something to investigate.
        switch (_tick)
        {
            case 28: OpenDoor(Door("D-01"), 30, held: false); break;
            case 96: OpenDoor(Door("D-03"), 34, held: false); break;
            case 140: Compressor("CMP-02").FaultRemaining = 165; break;
            case 168: OpenDoor(Door("D-04"), 150, held: true); break;
            case 212: OpenDoor(Door("D-06"), 26, held: false); break;
        }

        if (_tick <= HistorySamples + 150)
        {
            return;
        }

        // After that, faults arrive at random.
        if (_compressors.All(c => c.FaultRemaining <= 0) && _rng.NextDouble() < 1.0 / 420)
        {
            _compressors[_rng.Next(_compressors.Length)].FaultRemaining = _rng.Next(85, 150);
        }

        if (_doors.All(d => !d.HeldOpen) && _rng.NextDouble() < 1.0 / 380)
        {
            var closed = _doors.Where(d => !d.IsOpen).ToArray();
            if (closed.Length > 0)
            {
                OpenDoor(closed[_rng.Next(closed.Length)], _rng.Next(110, 170), held: true);
            }
        }
    }

    private void StepDoors()
    {
        foreach (var door in _doors)
        {
            if (door.IsOpen)
            {
                door.OpenSeconds += SampleInterval.TotalSeconds;
                door.OpenRemaining -= SampleInterval.TotalSeconds;
                if (door.OpenRemaining <= 0)
                {
                    CloseDoor(door);
                }
            }
            else if (_tick > HistorySamples - 20 && _rng.NextDouble() < 1.0 / 230)
            {
                OpenDoor(door, _rng.Next(16, 40), held: false);
            }
        }
    }

    private void OpenDoor(DoorState door, double seconds, bool held)
    {
        door.IsOpen = true;
        door.HeldOpen = held;
        door.OpenRemaining = seconds;
        door.OpenSeconds = 0;
        door.Trailer = $"TRL-{_rng.Next(1000, 9999)}";
        door.Inbound = _rng.NextDouble() < 0.55;
    }

    private void CloseDoor(DoorState door)
    {
        // The load that just crossed the dock changes the rack fill in the lane's zone.
        var zone = Zone(door.Spec.LaneZoneId);
        var aisle = _rng.Next(zone.Used.Length);
        var pallets = _rng.Next(6, 22) * (door.Inbound ? 1 : -1);
        zone.Used[aisle] = Math.Clamp(zone.Used[aisle] + pallets, 0, zone.Spec.Aisles[aisle].Capacity);

        door.IsOpen = false;
        door.HeldOpen = false;
        door.OpenRemaining = 0;
        door.OpenSeconds = 0;
        door.Trailer = null;
    }

    // ---- physics ----------------------------------------------------------------------------

    private void StepZones()
    {
        foreach (var zone in _zones)
        {
            var profile = zone.Profile;
            var compressor = Compressor(zone.Spec.CompressorId);

            // Defrost cycle (freezers only).
            if (zone.DefrostRemaining > 0)
            {
                zone.DefrostRemaining -= 1;
            }
            else if ((zone.NextDefrostIn -= 1) <= 0)
            {
                zone.DefrostRemaining = profile.DefrostSeconds;
                zone.NextDefrostIn = profile.DefrostEvery + _rng.Next(-15, 15);
            }

            // Thermostat with hysteresis.
            if (zone.Temperature > zone.Spec.Setpoint + profile.Band)
            {
                zone.Calling = true;
            }
            else if (zone.Temperature < zone.Spec.Setpoint - profile.Band)
            {
                zone.Calling = false;
            }

            var defrosting = zone.DefrostRemaining > 0;
            var cooling = zone.Calling && !defrosting ? profile.CoolRate * compressor.Capacity : 0;
            var doors = OpenDoorsFor(zone);

            zone.Temperature += profile.LeakRate
                                + doors * profile.DoorLoad
                                + (defrosting ? profile.DefrostHeat : 0)
                                - cooling
                                + Noise(0.006);

            var humidityTarget = profile.Humidity + doors * 6 + (defrosting ? 9 : 0);
            zone.Humidity += (humidityTarget - zone.Humidity) * 0.08 + Noise(0.15);
        }
    }

    private void StepCompressors()
    {
        foreach (var c in _compressors)
        {
            var served = _zones.Where(z => z.Spec.CompressorId == c.Spec.Id).ToArray();
            var faulted = c.FaultRemaining > 0;
            if (faulted)
            {
                c.FaultRemaining -= 1;
            }

            var demand = faulted
                ? 0
                : served.Count(z => z.Calling && z.DefrostRemaining <= 0) / (double)served.Length;
            c.Load += (demand - c.Load) * 0.3;
            if (c.Load < 0.005)
            {
                c.Load = 0;
            }

            c.Status = faulted ? CompressorStatus.Fault
                : c.Load > 0.04 ? CompressorStatus.Running
                : CompressorStatus.Idle;

            var load = c.Load;
            Approach(ref c.Suction, faulted ? c.BaseSuction + 2.4 : c.BaseSuction - 0.35 * load, 0.02);
            Approach(ref c.Discharge, faulted ? 8.1 : 12.5 + 4.5 * load + 1.2 * c.Wear, 0.05);
            Approach(ref c.DischargeTemp, faulted ? 34 : 58 + 24 * load + 14 * c.Wear, 0.25);
            Approach(ref c.Oil, faulted ? 0.4 : 3.3 - 0.25 * load - 0.75 * c.Wear, 0.015);
            Approach(ref c.Vibration, faulted ? 0.1 : 1.6 + 1.6 * load + 4.4 * c.Wear, 0.05);

            c.PowerKw = faulted
                ? 0.3
                : Math.Max(0, c.Spec.RatedKw * (0.10 + 0.90 * load) * (1 + 0.12 * c.Wear) + Noise(0.35));

            if (c.Status == CompressorStatus.Running)
            {
                c.RunHours += SampleInterval.TotalHours;
            }
        }
    }

    private void Approach(ref double value, double target, double noise) =>
        value += (target - value) * 0.2 + Noise(noise);

    private int OpenDoorsFor(ZoneState zone) => zone.Spec.Kind == ZoneKind.Dock
        ? _doors.Count(d => d.IsOpen)
        : _doors.Count(d => d.IsOpen && d.Spec.LaneZoneId == zone.Spec.Id);

    private double Noise(double sigma)
    {
        // Box-Muller: sensor noise is close to normally distributed.
        var u1 = 1.0 - _rng.NextDouble();
        var u2 = _rng.NextDouble();
        return sigma * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private ZoneState Zone(string id) => _zones.First(z => z.Spec.Id == id);
    private CompressorState Compressor(string id) => _compressors.First(c => c.Spec.Id == id);
    private DoorState Door(string id) => _doors.First(d => d.Spec.Id == id);

    // ---- site definition --------------------------------------------------------------------

    private static FacilitySpec BuildFacility(DateTime now)
    {
        static AisleSpec[] Aisles(params (string Name, int Capacity)[] aisles) =>
            aisles.Select(a => new AisleSpec(a.Name, a.Capacity)).ToArray();

        ZoneSpec[] zones =
        [
            new("FZ-01", "Deep Freeze A", ZoneKind.Freezer, -22, -25, -18, "CMP-01",
                Aisles(("A1", 120), ("A2", 120), ("A3", 96), ("A4", 96))),
            new("FZ-02", "Deep Freeze B", ZoneKind.Freezer, -20, -24, -18, "CMP-02",
                Aisles(("B1", 140), ("B2", 140), ("B3", 110))),
            new("FZ-03", "Blast Freezer", ZoneKind.Freezer, -30, -35, -25, "CMP-01",
                Aisles(("X1", 48), ("X2", 48))),
            new("CH-01", "Chill Produce", ZoneKind.Chiller, 3, 1, 5, "CMP-03",
                Aisles(("P1", 90), ("P2", 90), ("P3", 72), ("P4", 72))),
            new("CH-02", "Chill Dairy", ZoneKind.Chiller, 2, 0, 4, "CMP-03",
                Aisles(("D1", 100), ("D2", 100), ("D3", 80))),
            new("CH-03", "Chill Meat", ZoneKind.Chiller, 0, -1.5, 2, "CMP-04",
                Aisles(("M1", 84), ("M2", 84), ("M3", 60))),
            new("PH-01", "Pharma Vault", ZoneKind.Pharma, 5, 2, 8, "CMP-04",
                Aisles(("V1", 36), ("V2", 36))),
            new("DK-01", "Loading Dock", ZoneKind.Dock, 8, 4, 12, "CMP-05",
                Aisles(("S1", 40), ("S2", 40))),
        ];

        CompressorSpec[] compressors =
        [
            new("CMP-01", "Twin screw, low temp", 55, ["FZ-01", "FZ-03"]),
            new("CMP-02", "Twin screw, low temp", 37, ["FZ-02"]),
            new("CMP-03", "Reciprocating, medium temp", 45, ["CH-01", "CH-02"]),
            new("CMP-04", "Reciprocating, medium temp", 30, ["CH-03", "PH-01"]),
            new("CMP-05", "Scroll pack, dock", 22, ["DK-01"]),
        ];

        DoorSpec[] doors =
        [
            new("D-01", "FZ-01"), new("D-02", "FZ-02"), new("D-03", "CH-01"),
            new("D-04", "CH-02"), new("D-05", "CH-03"), new("D-06", "PH-01"),
        ];

        BatchSpec[] batches =
        [
            new("LOT-24117", "Atlantic salmon fillets", "FZ-01", 18, now.AddHours(-3.2)),
            new("LOT-24176", "Cut tulips, cross-dock", "DK-01", 3, now.AddHours(2.4)),
            new("LOT-24163", "Greek yoghurt 500 g", "CH-02", 12, now.AddHours(6.5)),
            new("LOT-24170", "Mixed leaf salad", "CH-01", 9, now.AddHours(19)),
            new("LOT-24155", "Beef primal cuts", "CH-03", 14, now.AddHours(41)),
            new("LOT-24181", "Strawberries, class I", "CH-01", 6, now.AddHours(63)),
            new("LOT-24098", "Insulin pens, 2 to 8 °C", "PH-01", 4, now.AddDays(9)),
            new("LOT-24140", "Salted butter 250 g", "CH-02", 22, now.AddDays(12)),
            new("LOT-24102", "Vaccine vials, 10 dose", "PH-01", 2, now.AddDays(21)),
            new("LOT-24133", "Vanilla ice cream 2 L", "FZ-01", 26, now.AddDays(64)),
            new("LOT-24120", "Garden peas 1 kg", "FZ-02", 40, now.AddDays(118)),
            new("LOT-24149", "Chicken thighs, IQF", "FZ-03", 30, now.AddDays(200)),
        ];

        return new FacilitySpec("Northgate DC", zones, compressors, doors, batches, DemandLimitKw: 165);
    }

    // ---- state ------------------------------------------------------------------------------

    private sealed record ThermalProfile(
        double Band,
        double LeakRate,
        double CoolRate,
        double DoorLoad,
        double Humidity,
        double DefrostEvery,
        double DefrostSeconds,
        double DefrostHeat)
    {
        public static ThermalProfile For(ZoneKind kind) => kind switch
        {
            ZoneKind.Freezer => new(0.6, 0.030, 0.090, 0.030, 62, 210, 22, 0.05),
            ZoneKind.Chiller => new(0.4, 0.020, 0.060, 0.025, 85, double.PositiveInfinity, 0, 0),
            ZoneKind.Pharma => new(0.3, 0.008, 0.030, 0.010, 45, double.PositiveInfinity, 0, 0),
            _ => new(0.5, 0.015, 0.045, 0.040, 58, double.PositiveInfinity, 0, 0),
        };
    }

    private sealed class ZoneState
    {
        public ZoneState(ZoneSpec spec, Random rng)
        {
            Spec = spec;
            Profile = ThermalProfile.For(spec.Kind);
            Temperature = spec.Setpoint + (rng.NextDouble() - 0.5) * Profile.Band;
            Calling = rng.NextDouble() < 0.5;
            Humidity = Profile.Humidity;
            NextDefrostIn = Profile.DefrostEvery;
            Used = spec.Aisles.Select(a => (int)(a.Capacity * (0.42 + rng.NextDouble() * 0.56))).ToArray();
        }

        public ZoneSpec Spec { get; }
        public ThermalProfile Profile { get; }
        public double Temperature { get; set; }
        public double Humidity { get; set; }
        public bool Calling { get; set; }
        public double DefrostRemaining { get; set; }
        public double NextDefrostIn { get; set; }
        public int[] Used { get; }
    }

    private sealed class CompressorState
    {
        public CompressorState(CompressorSpec spec)
        {
            Spec = spec;
            BaseSuction = spec.Id switch
            {
                "CMP-01" or "CMP-02" => 0.95,
                "CMP-05" => 3.6,
                _ => 2.8,
            };
            Suction = BaseSuction;
            RunHours = 4200 + spec.RatedKw * 97;
        }

        public CompressorSpec Spec { get; }
        public double BaseSuction { get; }
        public double Wear { get; set; }
        public double FaultRemaining { get; set; }
        public CompressorStatus Status { get; set; } = CompressorStatus.Idle;
        public double Load { get; set; }
        public double PowerKw { get; set; }
        public double RunHours { get; set; }

        // Fields rather than properties so the smoothing helper can take them by reference.
        public double Suction;
        public double Discharge = 13;
        public double DischargeTemp = 62;
        public double Oil = 3.2;
        public double Vibration = 2;

        public double Capacity => FaultRemaining > 0 ? 0 : 1 - 0.3 * Wear;
    }

    private sealed class DoorState(DoorSpec spec)
    {
        public DoorSpec Spec { get; } = spec;
        public bool IsOpen { get; set; }
        public bool HeldOpen { get; set; }
        public bool Inbound { get; set; }
        public double OpenRemaining { get; set; }
        public double OpenSeconds { get; set; }
        public string? Trailer { get; set; }
    }
}
