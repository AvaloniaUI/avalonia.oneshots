using System;
using System.Collections.Generic;
using System.Linq;
using RefineryConsole.Models;

namespace RefineryConsole.Simulation;

public enum ScenarioId { Stable, Inventory, Maintenance, SensorFailure, Anomaly }

public sealed record ScenarioInfo(ScenarioId Id, string Code, string Name, string Description);

/// <summary>
/// An illustrative plant model. It is not a process simulation: each tag follows a lagged target with noise,
/// tanks integrate their receipts and dispatches, and scenarios push disturbances through that structure so
/// that readings, storage levels, equipment states and the event history stay consistent with each other.
/// </summary>
public sealed class Simulator
{
    public const int Cap = 4096;
    public const double StepSeconds = 20;
    public const int Preroll = 1080; // six hours of history before the session starts
    public static readonly DateTime Epoch = new(2031, 3, 14, 6, 0, 0);

    public static readonly ScenarioInfo[] Scenarios =
    {
        new(ScenarioId.Stable, "S1", "STABLE PRODUCTION", "All units at design throughput with normal process noise."),
        new(ScenarioId.Inventory, "S2", "INVENTORY MOVEMENTS", "Crude parcel discharge, a pipeline receipt into kerosene storage and a marine diesel loading."),
        new(ScenarioId.Maintenance, "S3", "SCHEDULED MAINTENANCE", "Charge pump changeover, a rundown cooler isolated for cleaning and a transmitter calibration."),
        new(ScenarioId.SensorFailure, "S4", "SENSOR FAILURE", "A frozen then failed temperature transmitter, a remote I/O link outage and a drifting flow meter."),
        new(ScenarioId.Anomaly, "S5", "TELEMETRY ANOMALY", "Rising vibration on the wet gas compressor leading to a trip, flaring and a restart.")
    };

    public Plant Plant { get; }
    public long Step { get; private set; }
    public long Latest => Step - 1;
    public long Oldest => Math.Max(0, Step - Cap);
    public List<AlarmEvent> Events { get; } = new();
    public ScenarioId Scenario { get; private set; } = ScenarioId.Stable;
    public double Throughput { get; private set; } = 1;
    public long EventVersion { get; private set; }

    private readonly Dictionary<Equipment, double> _initialLevel = new();
    private readonly Dictionary<string, AlarmEvent> _held = new();
    private readonly HashSet<string> _fired = new();
    private Random _rng = new(7411);
    private double _thrTarget = 1;
    private double _scenarioSeconds;
    private long _eventId;
    private bool _preroll;

    // tank farm overrides set by scenarios
    private double _importRate = 480, _keroReceipt, _marineRate, _slopIn = 4;
    private bool _keroBlocked;

    private readonly Equipment _tk701, _tk702, _tk703, _tk704, _tk705, _tk706, _tk707, _tk708, _tk709, _tk710, _tk711, _tk712;
    private readonly Equipment _p701, _p702;
    private readonly Equipment[] _rowA, _rowB;

    public Simulator()
    {
        Plant = PlantBuilder.Build();
        Equipment Q(string id) => Plant.Eq[id];
        _tk701 = Q("TK-701"); _tk702 = Q("TK-702"); _tk703 = Q("TK-703"); _tk704 = Q("TK-704"); _tk705 = Q("TK-705");
        _tk706 = Q("TK-706"); _tk707 = Q("TK-707"); _tk708 = Q("TK-708"); _tk709 = Q("TK-709"); _tk710 = Q("TK-710");
        _tk711 = Q("TK-711"); _tk712 = Q("TK-712"); _p701 = Q("P-701"); _p702 = Q("P-702");
        _rowA = new[] { _tk703, _tk705, _tk706, _tk707, _tk710 };
        _rowB = new[] { _tk704, _tk709, _tk712, _tk708, _tk711 };
        foreach (var e in Plant.Equipment)
        {
            e.StateHist = new byte[Cap];
            if (e.Tank != null) _initialLevel[e] = e.Tank.Level;
        }
        foreach (var t in Plant.Tags) t.Hist = new float[Cap];
        foreach (var a in Plant.Areas) a.CommHist = new byte[Cap];
        Reset();
    }

    public DateTime TimeAt(long step) => Epoch.AddSeconds(step * StepSeconds);
    public double ScenarioMinutes => _scenarioSeconds / 60.0;

    public double ValueAt(Tag t, long step)
    {
        if (step < Oldest || step > Latest) return double.NaN;
        return t.Hist[step % Cap];
    }

    public EqState StateAt(Equipment e, long step) =>
        step < Oldest || step > Latest ? e.State : (EqState)e.StateHist[step % Cap];

    public bool CommFaultAt(Area a, long step) =>
        step >= Oldest && step <= Latest && a.CommHist[step % Cap] != 0;

    // ------------------------------------------------------------------ control

    /// <summary>Rebuilds six hours of history and restarts the current scenario.</summary>
    public void Reset()
    {
        _rng = new Random(7411);
        Events.Clear();
        _held.Clear();
        _eventId = 0;
        Step = 0;
        Throughput = 1;
        foreach (var e in Plant.Equipment)
        {
            e.State = e.DefaultState;
            e.RunFactor = e.State == EqState.Running ? 1 : 0;
            e.Health = e.HealthBase;
            if (e.Tank != null)
            {
                e.Tank.Level = _initialLevel[e];
                e.Tank.Dispatching = false;
            }
        }
        _tk701.Tank!.Filling = true; _tk702.Tank!.Filling = false;
        _tk707.Tank!.Filling = true; _tk708.Tank!.Filling = false;
        _tk710.Tank!.Filling = true; _tk711.Tank!.Filling = false;
        foreach (var t in Plant.Tags)
        {
            t.Value = t.Smooth = t.Base;
            t.NoiseState = 0;
            t.WarnAlarm = t.CritAlarm = null;
        }
        ClearDisturbances();
        var chosen = Scenario;
        Scenario = ScenarioId.Stable;
        _preroll = true;
        for (int i = 0; i < Preroll; i++) Advance();
        _preroll = false;
        SetScenario(chosen);
    }

    public void SetScenario(ScenarioId id)
    {
        ClearDisturbances();
        Scenario = id;
        _scenarioSeconds = 0;
        _fired.Clear();
        var info = Scenarios.First(s => s.Id == id);
        Note("SIM", $"Scenario {info.Code} started: {info.Name.ToLowerInvariant()}", null);
    }

    private void ClearDisturbances()
    {
        _thrTarget = 1;
        foreach (var a in Plant.Areas) { a.LoadTarget = 1; a.CommFault = false; }
        foreach (var e in Plant.Equipment)
            if (e != _p701 && e != _p702) e.State = e.DefaultState;
        foreach (var t in Plant.Tags) { t.Bias = 0; t.Fault = false; t.Frozen = false; }
        _importRate = 480; _keroReceipt = 0; _marineRate = 0; _slopIn = 4; _keroBlocked = false;
        foreach (var key in _held.Keys.ToList()) Release(key);
    }

    public void Ack(AlarmEvent e)
    {
        if (e.AckedStep < 0) { e.AckedStep = Latest; EventVersion++; }
    }

    public void AckAll()
    {
        foreach (var e in Events) if (e.AckedStep < 0) e.AckedStep = Latest;
        EventVersion++;
    }

    // ------------------------------------------------------------------ stepping

    public void Advance()
    {
        _scenarioSeconds += StepSeconds;
        if (_preroll) HistoryScript(); else ApplyScenario();

        Throughput += (_thrTarget - Throughput) * 0.08;
        foreach (var a in Plant.Areas) a.Load += (a.LoadTarget - a.Load) * 0.08;
        foreach (var e in Plant.Equipment)
        {
            double target = e.State == EqState.Running ? 1 : 0;
            e.RunFactor += (target - e.RunFactor) * 0.3;
            if (e.State == EqState.Running) e.RunHours += StepSeconds / 3600.0;
        }

        foreach (var t in Plant.Tags)
        {
            if (t.Derived) continue;
            double gate = t.Gate?.Invoke() ?? t.Eq.RunFactor;
            double load = Throughput * t.Eq.Area.Load;
            double nominal = t.Base * (1 + t.Gain * (load - 1));
            double target = t.Off + (nominal - t.Off) * gate + t.Bias;
            t.Smooth += (target - t.Smooth) * t.Lag;
            t.NoiseState = t.NoiseState * 0.82 + Gauss() * t.Noise * 0.55;
            if (!t.Frozen) t.Value = t.Smooth + t.NoiseState * (0.25 + 0.75 * Math.Min(1, gate + 0.2));
        }

        UpdateTanks();

        int idx = (int)(Step % Cap);
        foreach (var a in Plant.Areas) a.CommHist[idx] = a.CommFault ? (byte)1 : (byte)0;
        foreach (var e in Plant.Equipment) e.StateHist[idx] = (byte)e.State;
        foreach (var t in Plant.Tags)
        {
            t.Bad = t.Fault || t.Eq.Area.CommFault;
            t.Hist[idx] = t.Bad ? float.NaN : (float)t.Value;
        }
        Step++;
        EvaluateLimits();
        UpdateHealth();
        if (Events.Count > 420) Events.RemoveRange(0, Events.Count - 380);
    }

    private double Gauss()
    {
        double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    // ------------------------------------------------------------------ tanks

    private void UpdateTanks()
    {
        double dt = StepSeconds / 3600.0;
        double V(string id) => Math.Max(0, Plant.Tag[id].Value);
        foreach (var e in Plant.Equipment)
            if (e.Tank != null) { e.Tank.In = 0; e.Tank.Out = 0; }

        // crude: one tank feeds the unit while the other receives the import parcel
        var recv = _tk701.Tank!.Filling ? _tk701 : _tk702;
        var feed = recv == _tk701 ? _tk702 : _tk701;
        feed.Tank!.Out = V("FI-101");
        recv.Tank!.In = recv.Tank.Level < 0.88 ? _importRate : 0;
        if (feed.Tank.Level < 0.15 && recv.Tank.Level > 0.35)
        {
            recv.Tank.Filling = false; feed.Tank.Filling = true;
            Note(recv.Id, $"Crude feed swung to {recv.Id}; {feed.Id} lined up for import", recv);
        }

        Single(_tk703, Math.Max(0, V("FI-202") - V("FI-207")), 120, 0.70, 0.30);
        Single(_tk704, V("FI-502"), 260, 0.76, 0.30);
        Single(_tk705, V("FI-403"), 240, 0.78, 0.32);
        Single(_tk709, V("FI-303") + V("FI-405"), 420, 0.74, 0.28);
        Single(_tk712, _slopIn, 90, 0.72, 0.18);

        // kerosene, with an optional pipeline receipt and a blocked dispatch
        _tk706.Tank!.In = V("FI-203") + (_tk706.Tank.Level < 0.94 ? _keroReceipt : 0);
        if (_keroBlocked) _tk706.Tank.Dispatching = false;
        else Hyst(_tk706, 300, 0.72, 0.28);

        Pair(_tk707, _tk708, V("FI-204"), _marineRate > 0 ? _marineRate : 380, 0.86);
        Pair(_tk710, _tk711, V("FI-404"), 90, 0.82);

        double road = 0, marine = 0;
        foreach (var e in Plant.Equipment)
        {
            var k = e.Tank;
            if (k == null) continue;
            k.Level = Math.Clamp(k.Level + (k.In - k.Out) * dt / k.Capacity, 0.005, 0.995);
            k.LevelTag.Value = k.LevelTag.Smooth = k.Level * 100 + Gauss() * 0.03;
            k.InTag.Value = k.InTag.Smooth = k.In;
            k.OutTag.Value = k.OutTag.Smooth = k.Out;
            if (Array.IndexOf(_rowA, e) >= 0) road += k.Out;
            if (Array.IndexOf(_rowB, e) >= 0) marine += k.Out;
        }
        Loading(_p701, "FI-701", road);
        Loading(_p702, "FI-702", marine);
    }

    private void Loading(Equipment pump, string tagId, double flow)
    {
        var t = Plant.Tag[tagId];
        t.Value = t.Smooth = flow > 0 ? flow + Gauss() * 1.5 : 0;
        if (pump.State != EqState.Maintenance) pump.State = flow > 1 ? EqState.Running : EqState.Standby;
    }

    private void Single(Equipment e, double inflow, double rate, double hi, double lo)
    {
        e.Tank!.In = inflow;
        Hyst(e, rate, hi, lo);
    }

    private void Hyst(Equipment e, double rate, double hi, double lo)
    {
        var k = e.Tank!;
        if (!k.Dispatching && k.Level > hi)
        {
            k.Dispatching = true;
            Note(e.Id, $"Dispatch started from {e.Id} ({k.Product.ToLowerInvariant()})", e);
        }
        else if (k.Dispatching && k.Level < lo)
        {
            k.Dispatching = false;
            Note(e.Id, $"Dispatch complete from {e.Id}", e);
        }
        k.Out = k.Dispatching ? rate : 0;
    }

    private void Pair(Equipment a, Equipment b, double inflow, double rate, double swing)
    {
        var fill = a.Tank!.Filling ? a : b;
        var other = fill == a ? b : a;
        fill.Tank!.In = inflow;
        var o = other.Tank!;
        if (!o.Dispatching && o.Level > 0.30) o.Dispatching = true;
        else if (o.Dispatching && o.Level < 0.12)
        {
            o.Dispatching = false;
            Note(other.Id, $"Dispatch complete from {other.Id}", other);
        }
        o.Out = o.Dispatching ? rate : 0;
        fill.Tank.Dispatching = false;
        if (fill.Tank.Level > swing && o.Level < 0.5)
        {
            fill.Tank.Filling = false; o.Filling = true;
            Note(other.Id, $"Rundown swung from {fill.Id} to {other.Id}", other);
        }
    }

    // ------------------------------------------------------------------ alarms

    private AlarmEvent Raise(Severity sev, string source, string message, Equipment? eq, bool momentary = false, Area? area = null)
    {
        var ev = new AlarmEvent
        {
            Id = ++_eventId, Step = Step, Severity = sev, Source = source, Message = message, Equipment = eq,
            Area = area ?? eq?.Area, Momentary = momentary
        };
        if (_preroll || momentary) ev.AckedStep = Step;
        if (momentary) ev.ClearedStep = Step;
        Events.Add(ev);
        EventVersion++;
        return ev;
    }

    private void Note(string source, string message, Equipment? eq) =>
        Raise(Severity.Advisory, source, message, eq, true);

    private void Hold(string key, Severity sev, string source, string message, Equipment? eq, Area? area = null)
    {
        if (!_held.ContainsKey(key)) _held[key] = Raise(sev, source, message, eq, false, area);
    }

    private void Release(string key)
    {
        if (_held.Remove(key, out var ev) && ev.ClearedStep < 0)
        {
            ev.ClearedStep = Step;
            EventVersion++;
        }
    }

    private bool Once(string key) => _fired.Add(key);

    private void EvaluateLimits()
    {
        foreach (var t in Plant.Tags)
        {
            if (t.Hi == null && t.Lo == null) continue;
            if (t.Bad) continue;
            double v = t.Value;
            double db = Math.Max(Math.Abs(t.Hi ?? t.Lo ?? 1) * 0.012, 1e-6);

            bool crit = t.HiHi.HasValue && v >= t.HiHi.Value;
            bool critClear = !t.HiHi.HasValue || v < t.HiHi.Value - db;
            if (crit && t.CritAlarm == null)
                t.CritAlarm = Raise(Severity.Critical, t.Id, $"{t.Description} high-high ({t.Text(v)} {t.Unit})", t.Eq);
            else if (critClear && t.CritAlarm != null) { t.CritAlarm.ClearedStep = Step; t.CritAlarm = null; EventVersion++; }

            bool hi = t.Hi.HasValue && v >= t.Hi.Value;
            bool lo = t.Lo.HasValue && v <= t.Lo.Value;
            bool warnClear = (!t.Hi.HasValue || v < t.Hi.Value - db) && (!t.Lo.HasValue || v > t.Lo.Value + db);
            if ((hi || lo) && t.WarnAlarm == null)
                t.WarnAlarm = Raise(Severity.Warning, t.Id, $"{t.Description} {(hi ? "high" : "low")} ({t.Text(v)} {t.Unit})", t.Eq);
            else if (warnClear && t.WarnAlarm != null) { t.WarnAlarm.ClearedStep = Step; t.WarnAlarm = null; EventVersion++; }
        }
    }

    private void UpdateHealth()
    {
        foreach (var e in Plant.Equipment)
        {
            double target = e.HealthBase;
            foreach (var t in e.Tags)
            {
                if (t.WarnAlarm != null) target -= 12;
                if (t.CritAlarm != null) target -= 26;
                if (t.Kind == TagKind.Vibration) target -= Math.Max(0, t.Value - t.Base) * 6;
                if (t.Fault) target -= 8;
            }
            if (e.State == EqState.Tripped) target -= 25;
            e.Health += (Math.Clamp(target, 5, 100) - e.Health) * 0.1;
        }
    }

    // ------------------------------------------------------------------ scripts

    private static double Ramp(double t, double t0, double t1) => Math.Clamp((t - t0) / (t1 - t0), 0, 1);

    /// <summary>Two small excursions in the pre-rolled history so the historian has something to show.</summary>
    private void HistoryScript()
    {
        var ti105 = Plant.Tag["TI-105"];
        ti105.Bias = Step is >= 380 and < 450 ? 11 : 0;
        var pi201 = Plant.Tag["PI-201"];
        pi201.Bias = Step is >= 700 and < 760 ? 0.38 : 0;
        _thrTarget = Step is >= 520 and < 640 ? 0.93 : 1.0;
    }

    private void ApplyScenario()
    {
        double t = ScenarioMinutes;
        Tag G(string id) => Plant.Tag[id];
        Equipment Q(string id) => Plant.Eq[id];

        switch (Scenario)
        {
            case ScenarioId.Stable:
                break;

            case ScenarioId.Inventory:
                if (t >= 1)
                {
                    _importRate = 1600;
                    if (Once("import")) Note("TK-701", "Crude parcel discharge commenced at 1 600 m³/h", null);
                }
                if (t >= 2)
                {
                    _marineRate = 1400;
                    if (Once("marine")) Note("P-702", "Marine loading commenced: diesel to jetty berth 2", Q("P-702"));
                }
                if (t >= 3 && t < 40)
                {
                    _keroBlocked = true;
                    _keroReceipt = _tk706.Tank!.Level < 0.94 ? 1500 : 0;
                    if (Once("kero")) Note("TK-706", "Pipeline receipt into TK-706 at 1 500 m³/h; dispatch held", _tk706);
                    if (_keroReceipt == 0 && Once("kerofull")) Note("TK-706", "Pipeline receipt stopped: TK-706 at maximum working level", _tk706);
                }
                if (t >= 40)
                {
                    _keroBlocked = false; _keroReceipt = 0;
                    if (Once("kerogo")) Note("TK-706", "Kerosene dispatch released from TK-706", _tk706);
                }
                if (t >= 60) Loop();
                break;

            case ScenarioId.Maintenance:
                if (t >= 0.5)
                {
                    Q("P-101A").State = EqState.Maintenance;
                    Q("P-101B").State = EqState.Running;
                    if (Once("p101")) Note("P-101A", "P-101A isolated for mechanical seal replacement (WO-48213); P-101B in service", Q("P-101A"));
                    _thrTarget = t < 3 ? 0.9 : 0.96;
                }
                if (t >= 3)
                {
                    Q("E-202").State = EqState.Maintenance;
                    G("TI-207").Bias = 15 * Ramp(t, 3, 7);
                    if (Once("e202")) Note("E-202", "E-202 isolated for tube bundle cleaning (WO-48240); rundown on bypass", Q("E-202"));
                }
                if (t >= 6)
                {
                    G("TI-601").Bias = 2.2 * Ramp(t, 6, 10);
                    G("TI-602").Bias = 2.0 * Ramp(t, 6, 10);
                    if (Once("ct")) Note("CT-601", "CT-601 cell C fan isolated for gearbox inspection (WO-48251)", Q("CT-601"));
                }
                if (t >= 9 && t < 14)
                {
                    var li = G("LI-501");
                    li.Frozen = true;
                    double f = Ramp(t, 9, 14);
                    li.Value = f < 0.4 ? 100 * f / 0.4 : f < 0.6 ? 100 : 100 * (1 - (f - 0.6) / 0.4);
                    Hold("li501", Severity.Advisory, "LI-501", "LI-501 calibration in progress: reading is a test signal", Q("V-501"));
                }
                else if (t >= 14)
                {
                    G("LI-501").Frozen = false;
                    Release("li501");
                }
                break;

            case ScenarioId.SensorFailure:
                var ti = G("TI-201");
                ti.Frozen = t >= 2 && t < 6;
                ti.Fault = t >= 6 && t < 22;
                if (t >= 4 && t < 6) Hold("ti201f", Severity.Advisory, "TI-201", "TI-201 has not changed for 2 min: suspected frozen signal", Q("C-201"));
                else Release("ti201f");
                if (ti.Fault) Hold("ti201", Severity.Warning, "TI-201", "TI-201 bad quality: transmitter open circuit", Q("C-201"));
                else Release("ti201");
                if (t >= 22 && Once("ti201ok")) Note("TI-201", "TI-201 restored after transmitter replacement", Q("C-201"));

                var a300 = Plant.Areas.First(a => a.Id == "A300");
                a300.CommFault = t >= 9 && t < 17;
                if (a300.CommFault) Hold("rio3", Severity.Warning, "RIO-3", "RIO-3 communication lost: Area 300 data is stale", null, a300);
                else Release("rio3");
                if (t >= 17 && Once("rio3ok")) Note("RIO-3", "RIO-3 link restored", null);

                G("FI-203").Bias = t >= 12 ? 11 * Ramp(t, 12, 20) : 0;
                if (t >= 18) Hold("fi203", Severity.Advisory, "FI-203", "FI-203 deviates from the unit material balance by more than 8 %", Q("E-201"));
                if (t >= 40) Loop();
                break;

            case ScenarioId.Anomaly:
                var k401 = Q("K-401");
                var a400 = Plant.Areas.First(a => a.Id == "A400");
                if (t < 10)
                {
                    G("VI-401").Bias = 5.9 * Ramp(t, 2, 9.5);
                    G("TI-405").Bias = 24 * Ramp(t, 3, 10);
                }
                else if (t < 24)
                {
                    k401.State = EqState.Tripped;
                    G("VI-401").Bias = 0; G("TI-405").Bias = 6;
                    Hold("k401", Severity.Critical, "K-401", "K-401 tripped on high-high shaft vibration", k401);
                    a400.LoadTarget = 0.55;
                    G("PI-403").Bias = 0.85 * Ramp(t, 10, 12);
                    G("FI-604").Bias = 6.6 * Ramp(t, 10, 11.5);
                    G("LI-603").Bias = 22 * Ramp(t, 10, 16);
                    _slopIn = 60;
                    if (Once("flare")) Note("FL-601", "Flaring in progress: wet gas routed to the flare header", Q("FL-601"));
                }
                else
                {
                    k401.State = EqState.Running;
                    Release("k401");
                    a400.LoadTarget = 1;
                    G("VI-401").Bias = 0.5 * (1 - Ramp(t, 24, 34));
                    G("TI-405").Bias = 6 * (1 - Ramp(t, 24, 30));
                    G("PI-403").Bias = 0.85 * (1 - Ramp(t, 24, 26));
                    G("FI-604").Bias = 6.6 * (1 - Ramp(t, 24, 25.5));
                    G("LI-603").Bias = 22 * (1 - Ramp(t, 24, 34));
                    _slopIn = 4;
                    if (Once("restart")) Note("K-401", "K-401 restarted; vibration within limits", k401);
                }
                if (t >= 45) Loop();
                break;
        }
    }

    private void Loop()
    {
        _scenarioSeconds = 0;
        _fired.Clear();
    }
}
