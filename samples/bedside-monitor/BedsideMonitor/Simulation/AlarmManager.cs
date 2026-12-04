using System;
using System.Collections.Generic;
using System.Linq;

namespace BedsideMonitor.Simulation;

public enum AlarmPriority
{
    None = 0,
    Technical = 1,
    Medium = 2,
    High = 3
}

public enum LogKind
{
    Alarm,
    Resolved,
    Acknowledge,
    Audio,
    Scenario,
    Mark,
    System
}

public sealed record AlarmLogEntry(DateTime Time, AlarmPriority Priority, LogKind Kind, string Text);

public sealed class AlarmCondition
{
    internal AlarmCondition(string label, VitalParam param, Func<VitalSnapshot, (AlarmPriority, string)> rule)
    {
        Label = label;
        Param = param;
        Rule = rule;
    }

    public string Label { get; }
    public VitalParam Param { get; }
    public AlarmPriority Priority { get; internal set; }
    public string Text { get; internal set; } = "";
    public bool Active { get; internal set; }
    public bool Acknowledged { get; internal set; }
    public DateTime Since { get; internal set; }

    internal Func<VitalSnapshot, (AlarmPriority, string)> Rule { get; }
    internal int OnCount, OffCount, LowerCount;
}

/// <summary>
/// Evaluates the demonstration alarm limits once a second and keeps the
/// timestamped history. Purely time-injected, so the same code replays the
/// seeded past and runs the live session.
/// </summary>
public sealed class AlarmManager
{
    // Demonstration limits. Shown beside each numeric.
    public const int HrHigh = 120, HrHighCritical = 150, HrLow = 50, HrLowCritical = 40;
    public const int Spo2Low = 92, Spo2LowCritical = 88;
    public const int SysHigh = 160, SysHighCritical = 185, SysLow = 90, SysLowCritical = 75;
    public const int MapLowCritical = 60;
    public const int RrHigh = 28, RrHighCritical = 40, RrLow = 8;
    public const double TempHigh = 38.5, TempLow = 35.5;

    private static readonly (AlarmPriority, string) Ok = (AlarmPriority.None, "");

    private readonly List<AlarmCondition> _conditions = new();
    private readonly List<AlarmLogEntry> _entries = new();

    public AlarmManager()
    {
        Add("HR HIGH", VitalParam.Hr, s =>
            s.Hr > HrHighCritical ? (AlarmPriority.High, $"HR HIGH  {s.Hr} > {HrHighCritical}")
            : s.Hr > HrHigh ? (AlarmPriority.Medium, $"HR HIGH  {s.Hr} > {HrHigh}")
            : Ok);
        Add("HR LOW", VitalParam.Hr, s =>
            s.Hr < HrLowCritical ? (AlarmPriority.High, $"HR LOW  {s.Hr} < {HrLowCritical}")
            : s.Hr < HrLow ? (AlarmPriority.Medium, $"HR LOW  {s.Hr} < {HrLow}")
            : Ok);
        Add("IRREGULAR RHYTHM", VitalParam.Hr, s =>
            s.Irregular ? (AlarmPriority.Medium, "IRREGULAR RHYTHM  R-R VARIABILITY") : Ok);
        Add("ECG LEAD V1 OFF", VitalParam.Hr, s =>
            s.V1LeadOff ? (AlarmPriority.Technical, "ECG LEAD V1 OFF  CHECK ELECTRODE") : Ok);
        Add("SpO2 LOW", VitalParam.Spo2, s =>
            !s.Spo2Valid ? Ok
            : s.Spo2 < Spo2LowCritical ? (AlarmPriority.High, $"SpO2 LOW  {s.Spo2} < {Spo2LowCritical}")
            : s.Spo2 < Spo2Low ? (AlarmPriority.Medium, $"SpO2 LOW  {s.Spo2} < {Spo2Low}")
            : Ok);
        Add("SpO2 SENSOR OFF", VitalParam.Spo2, s =>
            !s.Spo2Valid ? (AlarmPriority.Technical, "SpO2 SENSOR OFF  CHECK PROBE") : Ok);
        Add("ART SYS HIGH", VitalParam.Art, s =>
            s.Sys > SysHighCritical ? (AlarmPriority.High, $"ART SYS HIGH  {s.Sys} > {SysHighCritical}")
            : s.Sys > SysHigh ? (AlarmPriority.Medium, $"ART SYS HIGH  {s.Sys} > {SysHigh}")
            : Ok);
        Add("ART SYS LOW", VitalParam.Art, s =>
            s.Sys < SysLowCritical ? (AlarmPriority.High, $"ART SYS LOW  {s.Sys} < {SysLowCritical}")
            : s.Sys < SysLow ? (AlarmPriority.Medium, $"ART SYS LOW  {s.Sys} < {SysLow}")
            : Ok);
        Add("ART MAP LOW", VitalParam.Art, s =>
            s.Map < MapLowCritical ? (AlarmPriority.High, $"ART MAP LOW  {s.Map} < {MapLowCritical}") : Ok);
        Add("RESP HIGH", VitalParam.Resp, s =>
            s.Rr > RrHighCritical ? (AlarmPriority.High, $"RESP HIGH  {s.Rr} > {RrHighCritical}")
            : s.Rr > RrHigh ? (AlarmPriority.Medium, $"RESP HIGH  {s.Rr} > {RrHigh}")
            : Ok);
        Add("RESP LOW", VitalParam.Resp, s =>
            s.Rr < RrLow ? (AlarmPriority.High, $"RESP LOW  {s.Rr} < {RrLow}") : Ok);
        Add("TEMP HIGH", VitalParam.Temp, s =>
            s.Temp > TempHigh ? (AlarmPriority.Medium, $"TEMP HIGH  {s.Temp:0.0} > {TempHigh:0.0}") : Ok);
        Add("TEMP LOW", VitalParam.Temp, s =>
            s.Temp < TempLow ? (AlarmPriority.Medium, $"TEMP LOW  {s.Temp:0.0} < {TempLow:0.0}") : Ok);
    }

    private void Add(string label, VitalParam param, Func<VitalSnapshot, (AlarmPriority, string)> rule)
        => _conditions.Add(new AlarmCondition(label, param, rule));

    public IReadOnlyList<AlarmCondition> Conditions => _conditions;

    /// <summary>Every entry, oldest first.</summary>
    public IReadOnlyList<AlarmLogEntry> Entries => _entries;

    public event Action<AlarmLogEntry>? Logged;

    public void Evaluate(in VitalSnapshot s)
    {
        foreach (var c in _conditions)
        {
            var (priority, text) = c.Rule(s);
            if (priority != AlarmPriority.None)
            {
                c.OffCount = 0;
                c.OnCount++;
                if (!c.Active)
                {
                    if (c.OnCount < (priority == AlarmPriority.Technical ? 1 : 2)) continue;
                    c.Active = true;
                    c.Acknowledged = false;
                    c.Priority = priority;
                    c.Text = text;
                    c.Since = s.Time;
                    c.LowerCount = 0;
                    Log(s.Time, priority, LogKind.Alarm, text);
                }
                else
                {
                    c.Text = text;
                    if (priority > c.Priority)
                    {
                        c.Priority = priority;
                        c.Acknowledged = false;
                        c.LowerCount = 0;
                        Log(s.Time, priority, LogKind.Alarm, text + "  ESCALATED");
                    }
                    else if (priority < c.Priority)
                    {
                        // Step down only once the value has stayed lower for a while.
                        if (++c.LowerCount >= 5)
                        {
                            c.Priority = priority;
                            c.LowerCount = 0;
                        }
                    }
                    else
                    {
                        c.LowerCount = 0;
                    }
                }
            }
            else
            {
                c.OnCount = 0;
                if (!c.Active) continue;
                if (++c.OffCount < 3) continue;
                c.Active = false;
                c.Acknowledged = false;
                c.Priority = AlarmPriority.None;
                Log(s.Time, AlarmPriority.None, LogKind.Resolved, c.Label + " RESOLVED");
            }
        }
    }

    /// <summary>Acknowledges everything currently active. Returns how many alarms that was.</summary>
    public int Acknowledge(DateTime time)
    {
        var pending = _conditions.Where(c => c.Active && !c.Acknowledged).ToList();
        if (pending.Count == 0) return 0;
        foreach (var c in pending) c.Acknowledged = true;
        Log(time, AlarmPriority.None, LogKind.Acknowledge,
            "ACKNOWLEDGED  " + string.Join(", ", pending.Select(c => c.Label)));
        return pending.Count;
    }

    public void Log(DateTime time, AlarmPriority priority, LogKind kind, string text)
    {
        var entry = new AlarmLogEntry(time, priority, kind, text);
        _entries.Add(entry);
        Logged?.Invoke(entry);
    }

    public int ActiveCount => _conditions.Count(c => c.Active);

    public bool AnyUnacknowledged => _conditions.Any(c => c.Active && !c.Acknowledged);

    /// <summary>The alarm the status strip should show: unacknowledged first, then by priority.</summary>
    public AlarmCondition? Top => _conditions
        .Where(c => c.Active)
        .OrderByDescending(c => !c.Acknowledged)
        .ThenByDescending(c => c.Priority)
        .ThenByDescending(c => c.Since)
        .FirstOrDefault();

    public AlarmPriority TopUnacknowledgedPriority => _conditions
        .Where(c => c.Active && !c.Acknowledged)
        .Select(c => c.Priority)
        .DefaultIfEmpty(AlarmPriority.None)
        .Max();

    public AlarmPriority LevelFor(VitalParam param) => _conditions
        .Where(c => c.Active && c.Param == param)
        .Select(c => c.Priority)
        .DefaultIfEmpty(AlarmPriority.None)
        .Max();

    public bool UnacknowledgedFor(VitalParam param)
        => _conditions.Any(c => c.Active && !c.Acknowledged && c.Param == param);
}
