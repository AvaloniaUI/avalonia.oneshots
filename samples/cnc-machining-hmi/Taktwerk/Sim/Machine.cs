using System;
using System.Collections.Generic;

namespace Taktwerk.Sim;

public enum MachineStatus
{
    Ready,
    Running,
    FeedHold,
    ToolChange,
    Complete,
    Warning,
    Alarm,
    Interrupted
}

public sealed class MachineEvent
{
    /// <summary>0 information, 1 warning, 2 alarm, 3 confirmation.</summary>
    public int Severity { get; init; }

    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public double Time { get; init; }
}

public struct Readings
{
    public double Load, Power, Vib, Temp, Feed, Rpm;
}

/// <summary>
/// The simulated machine: a programme clock, the tool position on it, the workpiece height field
/// kept in step with that clock, and the fault scenarios. Nothing here talks to real hardware.
/// </summary>
public sealed class Machine
{
    private static readonly Dictionary<ProjectDef, (Programme Prog, Telemetry Tele)> Cache = new();

    private int _fieldMove;
    private double _fieldFrac;
    private double _stopAt = double.MaxValue;
    private double _wearRemaining0;
    private bool _wearWarned;
    private bool _vibration;

    // Manual tool call: a tool change outside the programme, played on its own short clock.
    private const double ManualTravel = 0.9, ManualSwap = 3.4;
    private int _manualFrom, _manualTo, _manualTool, _programmeTool = 12;
    private double _manualT = -1, _manualNose0;
    private bool _manualResume;
    private Vec3 _manualPos0;

    public ProjectDef Project { get; private set; } = ProjectDef.All[0];
    public Programme Prog { get; private set; } = new();
    public Telemetry Tele { get; private set; } = null!;
    public HeightField Field { get; private set; } = null!;

    public double Time { get; private set; }
    public double Speed { get; set; } = 5;
    public bool Playing { get; private set; }
    public bool SingleBlock { get; set; }
    public double LoadScale { get; set; } = 1;

    public int MoveIndex { get; private set; }
    public double MoveFrac { get; private set; }
    public MoveKind Kind { get; private set; }
    public Vec3 ToolPos { get; private set; }
    public double NoseZ { get; private set; }
    public int OpIndex { get; private set; }
    public int Tool { get; private set; } = 12;
    public int ChangeFrom { get; private set; } = 12;
    public int ChangeTo { get; private set; } = 12;
    public double ChangePhase { get; private set; } = -1;
    public bool Cutting { get; private set; }

    public bool Alarmed { get; private set; }
    public bool Interrupted { get; private set; }
    public bool WearScenario { get; private set; }
    public int WearTool { get; private set; }
    public double WearProgress { get; private set; }
    public int Revision { get; private set; }

    public event Action<MachineEvent>? Event;

    public bool Halted => Alarmed || Interrupted;

    /// <summary>True while a manually called tool change is moving.</summary>
    public bool ManualBusy => _manualT >= 0;

    /// <summary>True while the spindle holds a tool the programme did not ask for.</summary>
    public bool ManualTool => _manualTool != 0 || _manualT >= 0;
    public Operation Op => Prog.Ops[OpIndex];
    public double Total => Prog.Total;
    public bool AtEnd => Time >= Prog.Total - 1e-6;

    public bool VibrationScenario
    {
        get => _vibration;
        set
        {
            if (_vibration == value) return;
            _vibration = value;
            Raise(value ? 1 : 3, value ? "EXCESSIVE VIBRATION" : "VIBRATION NORMAL",
                value ? "Accelerometer above 4.5 mm/s · feed override reduced to 75 %" : "Feed override restored to 100 %");
        }
    }

    public double FeedOverride => _vibration ? 0.75 : 1;

    public MachineStatus Status
    {
        get
        {
            if (Alarmed) return MachineStatus.Alarm;
            if (Interrupted) return MachineStatus.Interrupted;
            if (_manualT >= 0) return MachineStatus.ToolChange;
            if (AtEnd) return MachineStatus.Complete;
            if (!Playing) return Time <= 0 ? MachineStatus.Ready : MachineStatus.FeedHold;
            if (Kind == MoveKind.ToolChange) return MachineStatus.ToolChange;
            if (_vibration || (WearScenario && WearProgress > 0.6) || Tele.SpanAt(Time) != null) return MachineStatus.Warning;
            return MachineStatus.Running;
        }
    }

    public static (Programme Prog, Telemetry Tele) Build(ProjectDef p)
    {
        if (Cache.TryGetValue(p, out var hit)) return hit;
        var cam = new CamBuilder(p);
        p.Plan(cam);
        var prog = cam.Finish();
        var built = (prog, new Telemetry(p, prog));
        Cache[p] = built;
        return built;
    }

    public void Load(ProjectDef p)
    {
        var (prog, tele) = Build(p);
        Project = p;
        Prog = prog;
        Tele = tele;
        Field = new HeightField(p.SizeX, p.SizeY, 1.0, -(p.SizeZ - p.Grip) + 0.5);
        Field.MarkAllDirty();
        Playing = false;
        Alarmed = Interrupted = false;
        WearScenario = false;
        WearProgress = 0;
        _fieldMove = 0;
        _fieldFrac = 0;
        _stopAt = double.MaxValue;
        _manualT = -1;
        _manualTool = 0;
        _manualResume = false;
        Time = 0;
        Revision++;
        Update();
    }

    // ---------------------------------------------------------------- operator controls

    public void Start()
    {
        if (Halted)
        {
            Raise(1, "RESET REQUIRED", "Acknowledge the active alarm with RESET before cycle start");
            return;
        }

        if (_manualT >= 0) return;
        if (AtEnd) Seek(0);
        if (_manualTool != 0)
        {
            // Put the programme's tool back and return to the work before the cycle continues.
            bool swap = _manualTool != _programmeTool;
            _manualFrom = _manualTool;
            _manualTo = _programmeTool;
            _manualResume = true;
            _manualT = swap ? ManualTravel : ManualTravel + ManualSwap;
            if (swap)
            {
                var back = ToolLibrary.T(_programmeTool);
                Raise(0, "TOOL RESTORE", $"{back.Label} {back.Short} returned to spindle for N{Op.Number}");
            }

            Update();
            return;
        }

        if (SingleBlock)
        {
            StepBlock();
            return;
        }

        _stopAt = double.MaxValue;
        Playing = true;
    }

    public void Hold()
    {
        _manualResume = false;
        Playing = false;
        _stopAt = double.MaxValue;
    }

    public void StepBlock()
    {
        if (Halted || AtEnd) return;
        int idx = MoveIndex;
        if (Time >= Prog.Moves[idx].T1 - 1e-9 && idx < Prog.Moves.Length - 1) idx++;
        _stopAt = Prog.Moves[idx].T1;
        Playing = true;
    }

    /// <summary>Clears an active alarm, or rewinds the programme when there is none.</summary>
    public void Reset()
    {
        if (Halted)
        {
            bool wear = Alarmed;
            Alarmed = Interrupted = false;
            WearScenario = false;
            WearProgress = 0;
            Raise(3, "ALARM CLEARED", wear
                ? $"Sister tool loaded for T{WearTool:00} · press START to resume"
                : "Door interlock closed · press START to resume");
            return;
        }

        Playing = false;
        Seek(0);
        Raise(0, "PROGRAMME RESET", $"O{Project.ProgrammeNo} rewound to block 1");
    }

    public void Interrupt()
    {
        if (Halted) return;
        Playing = false;
        Interrupted = true;
        Raise(2, "MACHINING INTERRUPTED", $"Door interlock opened at N{Op.Number} · axes stopped, spindle off");
    }

    public void StartWearScenario()
    {
        if (Halted || WearScenario) return;
        WearScenario = true;
        WearTool = Tool;
        WearProgress = 0;
        _wearWarned = false;
        var t = ToolLibrary.T(Tool);
        _wearRemaining0 = Math.Max(1, t.LifeMinutes - UsedMinutes(t));
        Raise(1, "ACCELERATED TOOL WEAR", $"{t.Label} {t.Short} · flank wear rising, life is being consumed");
    }

    /// <summary>Brings a tool from the magazine into the spindle outside the programme.</summary>
    public bool CallTool(int number)
    {
        if (Halted || Prog.Moves.Length == 0 || _manualT >= 0 || number == Tool) return false;
        Playing = false;
        _stopAt = double.MaxValue;
        _manualFrom = Tool;
        _manualTo = number;
        _manualResume = false;
        _manualPos0 = ToolPos;
        _manualNose0 = NoseZ;
        _manualT = _manualTool != 0 ? ManualTravel : 0;
        var t = ToolLibrary.T(number);
        Raise(0, "MANUAL TOOL CALL", $"T{number} M6 · {t.Short} from pocket {number}");
        Update();
        return true;
    }

    public void Seek(double t)
    {
        _manualT = -1;
        _manualTool = 0;
        _manualResume = false;
        Time = Math.Clamp(t, 0, Prog.Total);
        _stopAt = double.MaxValue;
        Update();
    }

    /// <summary>Moves the programme clock on by a slice of real time. Returns true when anything changed.</summary>
    public bool Advance(double dtReal)
    {
        if (_manualT >= 0)
        {
            if (Halted) return false;
            _manualT += dtReal;
            if (_manualT >= ManualTravel + ManualSwap + (_manualResume ? ManualTravel : 0))
            {
                _manualT = -1;
                if (_manualResume)
                {
                    _manualResume = false;
                    _manualTool = 0;
                    Update();
                    if (SingleBlock) StepBlock();
                    else Playing = true;
                }
                else
                {
                    _manualTool = _manualTo;
                    Update();
                    var t = ToolLibrary.T(_manualTo);
                    Raise(3, "TOOL IN SPINDLE", $"{t.Label} {t.Short} · press START to restore the programme tool and resume");
                }
            }
            else
            {
                Update();
            }

            return true;
        }

        if (!Playing) return false;
        double t0 = Time;
        double t1 = Math.Min(Prog.Total, t0 + dtReal * Speed * FeedOverride);
        if (t1 >= _stopAt)
        {
            t1 = _stopAt;
            Playing = false;
            _stopAt = double.MaxValue;
        }

        Time = t1;
        Update();
        EmitEvents(t0, t1);

        if (WearScenario)
        {
            WearProgress = Math.Min(1, WearProgress + dtReal / 24);
            var tool = ToolLibrary.T(WearTool);
            if (!_wearWarned && WearProgress >= 0.6)
            {
                _wearWarned = true;
                Raise(1, "TOOL WEAR LIMIT 90 %", $"{tool.Label} {tool.Short} · cutting forces rising");
            }

            if (WearProgress >= 1)
            {
                Playing = false;
                Alarmed = true;
                Raise(2, "TOOL LIFE EXPIRED", $"{tool.Label} {tool.Short} · feed hold, spindle stop");
            }
        }

        if (AtEnd)
        {
            Playing = false;
            Raise(3, "PROGRAMME COMPLETE", $"O{Project.ProgrammeNo} · cycle time {Geo.Clock(Prog.Total)}");
        }

        return true;
    }

    // ---------------------------------------------------------------- derived state

    public double UsedMinutes(ToolDef t)
    {
        double used = t.UsedMinutes;
        foreach (var op in Prog.Ops)
            if (op.Tool.Number == t.Number)
                used += Math.Clamp(Time - op.T0, 0, op.Duration) / 60;
        if (WearScenario && t.Number == WearTool) used += WearProgress * _wearRemaining0;
        return Math.Min(used, t.LifeMinutes);
    }

    public double WearFraction(ToolDef t) => Math.Clamp(UsedMinutes(t) / t.LifeMinutes, 0, 1);

    /// <summary>Process values at a programme time. Live values include the active scenarios.</summary>
    public Readings Read(double t, bool live)
    {
        var r = new Readings
        {
            Load = Telemetry.At(Tele.Load, t) * LoadScale,
            Vib = Telemetry.At(Tele.Vib, t),
            Temp = Telemetry.At(Tele.Temp, t),
            Feed = Telemetry.At(Tele.Feed, t),
            Rpm = Telemetry.At(Tele.Rpm, t)
        };
        if (live)
        {
            if (Halted)
            {
                r.Load = 0;
                r.Feed = 0;
                r.Rpm = 0;
                r.Vib = 0.03;
            }
            else
            {
                if (WearScenario && r.Rpm > 50)
                {
                    r.Load *= 1 + 0.4 * WearProgress;
                    r.Vib *= 1 + 0.7 * WearProgress;
                    r.Temp += 3.5 * WearProgress;
                }

                if (_vibration && r.Rpm > 50)
                {
                    r.Vib = r.Vib * 2.4 + 1.6;
                    r.Feed *= 0.75;
                }
            }
        }

        r.Load = Math.Clamp(r.Load, 0, 125);
        r.Power = 0.9 * r.Rpm / 12000 + r.Load / 100 * 18.5;
        return r;
    }

    private void Update()
    {
        var moves = Prog.Moves;
        if (moves.Length == 0) return;
        int idx = Prog.FindMove(Time);
        ref readonly var m = ref moves[idx];
        double f = m.T1 > m.T0 ? Math.Clamp((Time - m.T0) / (m.T1 - m.T0), 0, 1) : 1;
        MoveIndex = idx;
        MoveFrac = f;
        Kind = m.Kind;
        OpIndex = m.Op;
        ToolPos = Vec3.Lerp(m.A, m.B, f);
        Cutting = m.IsCutting && Playing;

        if (m.Kind == MoveKind.ToolChange)
        {
            ChangeFrom = idx > 0 ? moves[idx - 1].Tool : Prog.InitialTool;
            ChangeTo = m.Tool;
            ChangePhase = f;
            Tool = f < 0.5 ? ChangeFrom : ChangeTo;
            NoseZ = CamBuilder.NoseZAtc;
        }
        else
        {
            ChangePhase = -1;
            Tool = m.Tool;
            ChangeFrom = ChangeTo = Tool;
            NoseZ = ToolPos.Z + ToolLibrary.Gauge(ToolLibrary.T(Tool));
        }

        _programmeTool = Tool;
        if (_manualT >= 0) ManualPose();
        else if (_manualTool != 0)
        {
            Tool = ChangeFrom = ChangeTo = _manualTool;
            ChangePhase = -1;
            Kind = MoveKind.Dwell;
            Cutting = false;
            NoseZ = CamBuilder.NoseZAtc;
            ToolPos = new Vec3(CamBuilder.AtcX, CamBuilder.AtcY, NoseZ - ToolLibrary.Gauge(ToolLibrary.T(Tool)));
        }

        SyncField(idx, f);
    }

    /// <summary>Head position and changer state during a manual tool call: travel, swap, optional return.</summary>
    private void ManualPose()
    {
        var work = ToolPos;
        double workNose = NoseZ, t = _manualT, x, y, nose;
        if (t < ManualTravel)
        {
            double u = Geo.Smooth(0, 1, t / ManualTravel);
            Tool = ChangeFrom = ChangeTo = _manualFrom;
            ChangePhase = -1;
            nose = Geo.Lerp(_manualNose0, CamBuilder.NoseZAtc, Math.Min(1, u * 2));
            double v = Math.Max(0, u * 2 - 1);
            x = Geo.Lerp(_manualPos0.X, CamBuilder.AtcX, v);
            y = Geo.Lerp(_manualPos0.Y, CamBuilder.AtcY, v);
            Kind = MoveKind.Rapid;
        }
        else if (t < ManualTravel + ManualSwap)
        {
            double f = (t - ManualTravel) / ManualSwap;
            ChangeFrom = _manualFrom;
            ChangeTo = _manualTo;
            ChangePhase = f;
            Tool = f < 0.5 ? _manualFrom : _manualTo;
            nose = CamBuilder.NoseZAtc;
            x = CamBuilder.AtcX;
            y = CamBuilder.AtcY;
            Kind = MoveKind.ToolChange;
        }
        else
        {
            double u = Geo.Smooth(0, 1, (t - ManualTravel - ManualSwap) / ManualTravel);
            Tool = ChangeFrom = ChangeTo = _manualTo;
            ChangePhase = -1;
            double v = Math.Min(1, u * 2);
            x = Geo.Lerp(CamBuilder.AtcX, work.X, v);
            y = Geo.Lerp(CamBuilder.AtcY, work.Y, v);
            nose = Geo.Lerp(CamBuilder.NoseZAtc, workNose, Math.Max(0, u * 2 - 1));
            Kind = MoveKind.Rapid;
        }

        Cutting = false;
        NoseZ = nose;
        ToolPos = new Vec3(x, y, nose - ToolLibrary.Gauge(ToolLibrary.T(Tool)));
    }

    /// <summary>Brings the height field to the programme clock: forwards by cutting, backwards from a keyframe.</summary>
    private void SyncField(int idx, double frac)
    {
        var moves = Prog.Moves;
        bool behind = idx < _fieldMove || (idx == _fieldMove && frac < _fieldFrac - 1e-9);
        int key = moves[idx].Op;
        if (behind || Prog.Ops[key].FirstMove > _fieldMove)
        {
            var op = Prog.Ops[key];
            if (idx >= moves.Length - 1 && frac >= 1 && Prog.FinalH.Length == Field.H.Length)
            {
                Field.Load(Prog.FinalH, Prog.FinalTag);
                _fieldMove = idx;
                _fieldFrac = 1;
                return;
            }

            Field.Load(op.KeyH, op.KeyTag);
            _fieldMove = op.FirstMove;
            _fieldFrac = 0;
        }

        while (_fieldMove < idx || (_fieldMove == idx && _fieldFrac < frac))
        {
            ref readonly var m = ref moves[_fieldMove];
            double to = _fieldMove == idx ? frac : 1;
            if (m.IsCutting && m.Removed > 0)
            {
                var tool = ToolLibrary.T(m.Tool);
                var kind = Prog.Ops[m.Op].Kind;
                Field.StampMove(tool, m.A, m.B, _fieldFrac, to, (byte)((int)kind + 1), Programme.Clamped(kind) ? Prog.Limit : null,
                    Programme.Flatten(kind, tool));
            }

            if (_fieldMove == idx)
            {
                _fieldFrac = to;
                break;
            }

            _fieldMove++;
            _fieldFrac = 0;
        }
    }

    private void EmitEvents(double t0, double t1)
    {
        if (Event == null || t1 <= t0) return;
        foreach (var op in Prog.Ops)
        {
            if (!(op.T0 > t0 || (t0 == 0 && op.T0 == 0)) || op.T0 > t1) continue;
            string cut = op.Rpm > 0 ? $"S{op.Rpm} · F{op.Feed:0}" : "probing cycle";
            Raise(0, $"N{op.Number} {op.Title}", $"{op.Tool.Label} {op.Tool.Short} · {cut}");
        }

        int a = Prog.FindMove(t0), b = Prog.FindMove(t1);
        for (int i = a; i <= b; i++)
        {
            ref readonly var m = ref Prog.Moves[i];
            if (m.Kind != MoveKind.ToolChange || m.T0 <= t0 || m.T0 > t1) continue;
            var tool = ToolLibrary.T(m.Tool);
            Raise(0, "TOOL CHANGE", $"{tool.Label} {tool.Short} to spindle from pocket {tool.Number}");
        }

        foreach (var s in Tele.Spans)
            if (s.T0 > t0 && s.T0 <= t1)
                Raise(1, s.Def.Title, $"N{Prog.Ops[s.OpIndex].Number} · {s.Def.Detail}");
    }

    private void Raise(int severity, string title, string detail) =>
        Event?.Invoke(new MachineEvent { Severity = severity, Title = title, Detail = detail, Time = Time });
}
