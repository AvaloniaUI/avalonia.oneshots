using System;
using System.Collections.Generic;
using Avalonia;
using RefineryConsole.Models;

namespace RefineryConsole.Simulation;

/// <summary>
/// Shared state between the view models and the custom-drawn controls: the simulator, the step being shown
/// (live or a replayed moment), the selection and a per-step summary of alarms.
/// </summary>
public sealed class ConsoleContext
{
    public Simulator Sim { get; } = new();
    public Plant Plant => Sim.Plant;
    public long ViewStep { get; private set; }
    public bool Replay { get; private set; }
    public Equipment? Selected { get; private set; }

    /// <summary>Data at the view step changed.</summary>
    public event Action? Tick;
    public event Action? SelectionChanged;
    /// <summary>Ask the process diagram to frame a region of the plant.</summary>
    public event Action<Rect>? NavigateRequested;

    private readonly Dictionary<Equipment, (Severity Sev, bool Unacked)> _eqAlarm = new();
    private readonly Dictionary<Area, (Severity Sev, bool Unacked)> _areaAlarm = new();
    public int Critical { get; private set; }
    public int Warning { get; private set; }
    public int Advisory { get; private set; }
    public int Unacked { get; private set; }
    public AlarmEvent? Latest { get; private set; }

    public ConsoleContext()
    {
        ViewStep = Sim.Latest;
        Summarise();
    }

    public DateTime Time => Sim.TimeAt(ViewStep);

    public double V(Tag t) => Sim.ValueAt(t, ViewStep);

    public EqState State(Equipment e) => Sim.StateAt(e, ViewStep);

    /// <summary>0..1 running factor used for animation speed.</summary>
    public double Run(Equipment e) => Replay ? (State(e) == EqState.Running ? 1 : 0) : e.RunFactor;

    public bool CommFault(Area a) => Sim.CommFaultAt(a, ViewStep);

    /// <summary>Flow through a line as a fraction of nominal; NaN when the measurement is unavailable.</summary>
    public double FlowFrac(Pipe p)
    {
        if (p.FlowTag == null) return 0;
        double v = V(p.FlowTag);
        if (double.IsNaN(v)) return double.NaN;
        return Math.Clamp(v / p.Nominal, 0, 2.5);
    }

    public bool TryAlarm(Equipment e, out Severity sev, out bool unacked)
    {
        if (_eqAlarm.TryGetValue(e, out var a)) { sev = a.Sev; unacked = a.Unacked; return true; }
        sev = Severity.Advisory; unacked = false;
        return false;
    }

    public bool TryAlarm(Area a, out Severity sev, out bool unacked)
    {
        if (_areaAlarm.TryGetValue(a, out var x)) { sev = x.Sev; unacked = x.Unacked; return true; }
        sev = Severity.Advisory; unacked = false;
        return false;
    }

    /// <summary>Limit state of one measurement at the view step: 0 normal, 1 warning, 2 critical, -1 bad.</summary>
    public int Limit(Tag t)
    {
        double v = V(t);
        if (double.IsNaN(v)) return -1;
        if (t.HiHi.HasValue && v >= t.HiHi.Value) return 2;
        if (t.Hi.HasValue && v >= t.Hi.Value) return 1;
        if (t.Lo.HasValue && v <= t.Lo.Value) return 1;
        return 0;
    }

    public void Select(Equipment? e)
    {
        if (Selected == e) return;
        Selected = e;
        SelectionChanged?.Invoke();
    }

    public void Navigate(Rect world) => NavigateRequested?.Invoke(world);

    public void SetView(long step, bool replay)
    {
        ViewStep = Math.Clamp(step, Sim.Oldest, Sim.Latest);
        Replay = replay;
        Summarise();
        Tick?.Invoke();
    }

    public void Refresh()
    {
        Summarise();
        Tick?.Invoke();
    }

    private void Summarise()
    {
        _eqAlarm.Clear();
        _areaAlarm.Clear();
        Critical = Warning = Advisory = Unacked = 0;
        Latest = null;
        foreach (var ev in Sim.Events)
        {
            if (ev.Step > ViewStep) continue;
            // an alarm that returned to normal before anyone acknowledged it still waits for an acknowledgement
            bool un = !ev.AckedAt(ViewStep);
            if (un) Unacked++;
            if (!ev.ActiveAt(ViewStep)) continue;
            switch (ev.Severity)
            {
                case Severity.Critical: Critical++; break;
                case Severity.Warning: Warning++; break;
                default: Advisory++; break;
            }
            if (Latest == null || ev.Severity > Latest.Severity || (ev.Severity == Latest.Severity && ev.Step >= Latest.Step))
                Latest = ev;
            if (ev.Equipment != null)
            {
                if (!_eqAlarm.TryGetValue(ev.Equipment, out var cur) || ev.Severity > cur.Sev)
                    _eqAlarm[ev.Equipment] = (ev.Severity, un || (cur.Unacked && _eqAlarm.ContainsKey(ev.Equipment)));
                else if (un) _eqAlarm[ev.Equipment] = (cur.Sev, true);
            }
            if (ev.Area != null)
            {
                if (!_areaAlarm.TryGetValue(ev.Area, out var cur) || ev.Severity > cur.Sev)
                    _areaAlarm[ev.Area] = (ev.Severity, un || (cur.Unacked && _areaAlarm.ContainsKey(ev.Area)));
                else if (un) _areaAlarm[ev.Area] = (cur.Sev, true);
            }
        }
    }
}
