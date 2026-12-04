using System;
using System.Collections.Generic;

namespace BedsideMonitor.Simulation;

/// <summary>
/// Synthetic patient. A beat scheduler produces R-wave times; the ECG leads,
/// the arterial pressure pulse and the plethysmograph are all derived from
/// those beats, so rhythm changes show up consistently in every channel.
/// Nothing here is a physiological model fit for clinical use.
/// </summary>
public sealed class VitalsEngine
{
    public const int Fs = 200;
    public const int BufferSeconds = 150;
    private const double Dt = 1.0 / Fs;
    private const double TwoPi = Math.PI * 2;

    private readonly Random _rng = new();

    public SignalBuffer EcgI { get; } = NewBuffer();
    public SignalBuffer EcgII { get; } = NewBuffer();
    public SignalBuffer EcgIII { get; } = NewBuffer();
    public SignalBuffer EcgV1 { get; } = NewBuffer();
    public SignalBuffer Pleth { get; } = NewBuffer();
    public SignalBuffer Art { get; } = NewBuffer();
    public SignalBuffer Resp { get; } = NewBuffer();

    private static SignalBuffer NewBuffer() => new(Fs * BufferSeconds);

    public IEnumerable<SignalBuffer> AllBuffers
    {
        get
        {
            yield return EcgI;
            yield return EcgII;
            yield return EcgIII;
            yield return EcgV1;
            yield return Pleth;
            yield return Art;
            yield return Resp;
        }
    }

    // ---- time ---------------------------------------------------------
    public DateTime StartWall { get; }
    public double Time { get; private set; }
    public DateTime Now => StartWall.AddSeconds(Time);
    private long _sample;
    private double _accumulator;

    // ---- underlying state (drifts towards the scenario targets) --------
    private double _hr, _spo2, _sys, _dia, _rr, _temp, _perf;
    private double _nHr, _nSpo2, _nSys, _nDia, _nRr, _nTemp;
    private double _afAmp;
    private double _plethAmp = 1, _v1Amp = 1;
    private double _spo2OffFor, _spo2OnFor = 100, _v1OffFor;
    private double _plethArtifactAt = -100, _v1ArtifactAt = -100;

    public Scenario Scenario { get; private set; } = Scenario.Stable;
    private double _scenarioAt;
    private double _startHr, _startSpo2, _startSys, _startRr;

    /// <summary>0..1, how far the vitals have moved towards the active scenario.</summary>
    public double ScenarioProgress { get; private set; } = 1;

    // ---- displayed numerics (refreshed once a second) ------------------
    public VitalSnapshot Current { get; private set; }
    public double PerfusionIndex { get; private set; }
    public string RhythmLabel { get; private set; } = "SINUS RHYTHM";
    public List<VitalSnapshot> History { get; }

    /// <summary>Sim time of the most recent R wave; drives the heartbeat indicator.</summary>
    public double LastBeatTime { get; private set; } = -10;

    public event Action? SecondElapsed;

    // ---- beats ---------------------------------------------------------
    private struct BeatInfo
    {
        public double T;
        public double Prev;
        public bool Pvc;
        public double Strength;
        public bool Fired;
    }

    private readonly List<BeatInfo> _beats = new();
    private double _lastBeatT;
    private bool _pauseNext;
    private readonly double[] _intervals = new double[12];
    private int _intervalCount;

    private readonly PulseGenerator _artPulse = new(delay: 0.10, notch: 0.42, bump: 0.085, tau: 0.50);
    private readonly PulseGenerator _plethPulse = new(delay: 0.24, notch: 0.52, bump: 0.035, tau: 0.42);
    private double _plethLp;

    // ---- breathing -----------------------------------------------------
    private double _breathStart, _breathPeriod = 4.2, _breathAmp = 1;
    private readonly double[] _breaths = new double[4];
    private int _breathCount;

    private double _noise1, _noise2, _noise3;

    public VitalsEngine(DateTime startWall, List<VitalSnapshot> seededHistory)
    {
        StartWall = startWall;
        History = seededHistory;

        var s = Scenario.Stable;
        _hr = s.Hr;
        _spo2 = s.Spo2;
        _sys = s.Sys;
        _dia = s.Dia;
        _rr = s.Rr;
        _temp = s.Temp;
        _perf = s.Perfusion;
        if (seededHistory.Count > 0)
        {
            var last = seededHistory[^1];
            _hr = last.Hr;
            _spo2 = last.Spo2;
            _sys = last.Sys;
            _dia = last.Dia;
            _rr = last.Rr;
            _temp = last.Temp;
        }

        _breathPeriod = 60.0 / _rr;
        for (var i = 0; i < _intervals.Length; i++) _intervals[i] = 60.0 / _hr;
        _intervalCount = _intervals.Length;
        for (var i = 0; i < _breaths.Length; i++) _breaths[i] = _breathPeriod;
        _breathCount = _breaths.Length;
        RememberScenarioStart();
        Current = BuildSnapshot();
    }

    public void SetScenario(Scenario scenario)
    {
        if (ReferenceEquals(scenario, Scenario)) return;
        if (scenario.Spo2SensorOff != Scenario.Spo2SensorOff) _plethArtifactAt = Time;
        if (scenario.V1LeadOff != Scenario.V1LeadOff) _v1ArtifactAt = Time;
        Scenario = scenario;
        RememberScenarioStart();
        ScenarioProgress = 0;
    }

    private void RememberScenarioStart()
    {
        _scenarioAt = Time;
        _startHr = _hr;
        _startSpo2 = _spo2;
        _startSys = _sys;
        _startRr = _rr;
    }

    // ---- stepping --------------------------------------------------------

    public void Advance(double seconds)
    {
        if (seconds <= 0) return;

        // The page was hidden or the app stalled: keep the numerics, history and
        // alarms on the wall clock, but do not synthesise the missed waveform.
        if (seconds > 1.5)
        {
            var whole = (int)(seconds - 0.25);
            SkipAhead(whole);
            seconds -= whole;
        }

        _accumulator += seconds;
        var n = (int)(_accumulator * Fs);
        _accumulator -= n * Dt;
        for (var i = 0; i < n; i++) Step();
    }

    private void SkipAhead(int seconds)
    {
        for (var s = 0; s < seconds; s++)
        {
            StepState(1.0);
            for (var k = 0; k < 10; k++) StepNoise(0.1);
            StepSensors(1.0);
            Time += 1.0;
            _sample += Fs;
            SecondTick();
        }

        _beats.Clear();
        _lastBeatT = Time;
        _pauseNext = false;
        _breathStart = Time;
        for (var i = 0; i < _intervals.Length; i++) _intervals[i] = 60.0 / Math.Max(25, _hr);
    }

    private void Step()
    {
        var t = Time;

        StepState(Dt);
        if (_sample % 20 == 0) StepNoise(0.1);
        StepSensors(Dt);
        ScheduleBeats(t);

        for (var i = 0; i < _beats.Count; i++)
        {
            var b = _beats[i];
            if (b.Fired || t < b.T) continue;
            b.Fired = true;
            _beats[i] = b;
            LastBeatTime = b.T;
            _intervals[_intervalCount % _intervals.Length] = b.Prev;
            _intervalCount++;
        }

        // --- respiration ---------------------------------------------------
        var resp = RespValue(t);
        var respPhase = TwoPi * (t - _breathStart) / _breathPeriod;

        // --- ECG -----------------------------------------------------------
        double l1 = 0, l2 = 0, v1 = 0;
        for (var i = 0; i < _beats.Count; i++)
        {
            var x = t - _beats[i].T;
            if (x > -0.45 && x < 0.80) AddBeat(ref l1, ref l2, ref v1, x, _beats[i]);
        }

        var fw = _afAmp * (0.045 * Math.Sin(TwoPi * 6.3 * t + 1.3 * Math.Sin(TwoPi * 0.31 * t))
                           + 0.028 * Math.Sin(TwoPi * 8.7 * t + 0.9 * Math.Sin(TwoPi * 0.23 * t)));
        var wander = 0.045 * (resp - 0.4);
        _noise1 = 0.55 * _noise1 + 0.45 * Gauss() * 0.011;
        _noise2 = 0.55 * _noise2 + 0.45 * Gauss() * 0.012;
        _noise3 = 0.55 * _noise3 + 0.45 * Gauss() * 0.012;

        var e1 = l1 + 0.5 * fw + 0.6 * wander + _noise1;
        var e2 = l2 + fw + wander + _noise2;
        var ev = (v1 + 1.5 * fw + 0.3 * wander) * _v1Amp + _noise3 * (0.4 + 0.6 * _v1Amp);
        var va = t - _v1ArtifactAt;
        if (va is >= 0 and < 1.2) ev += 1.1 * Math.Exp(-va / 0.14) * Math.Sin(TwoPi * 9 * va);

        EcgI.Add((float)e1);
        EcgII.Add((float)e2);
        EcgIII.Add((float)(e2 - e1));
        EcgV1.Add((float)ev);

        // --- pulse waves -----------------------------------------------------
        var meanInterval = 60.0 / Math.Max(25, _hr);
        var scale = Math.Clamp(Math.Sqrt(meanInterval / 0.83), 0.72, 1.12);

        _artPulse.TryStart(_beats, t);
        var av = _artPulse.Eval(t, scale);
        var aBase = _artPulse.SteadyTrough(meanInterval, scale);
        var aNorm = Math.Max(-0.12, (av - aBase) / (1 - aBase));
        var sys = _sys + _nSys;
        var dia = _dia + _nDia;
        var pressure = dia + (sys - dia) * aNorm + 1.8 * Math.Sin(respPhase) + Gauss() * 0.15;
        Art.Add((float)pressure);

        _plethPulse.TryStart(_beats, t);
        var pv = _plethPulse.Eval(t, scale);
        _plethLp += (pv - _plethLp) * 0.16;
        var pBase = _plethPulse.SteadyTrough(meanInterval, scale);
        var pNorm = (_plethLp - pBase) / (1 - pBase);
        var pleth = (0.08 + 0.84 * pNorm * (0.55 + 0.45 * _perf) * (1 + 0.05 * Math.Sin(respPhase))) * _plethAmp
                    + 0.5 * (1 - _plethAmp)
                    + Gauss() * (0.003 + 0.006 * (1 - _plethAmp));
        var pa = t - _plethArtifactAt;
        if (pa is >= 0 and < 1.5) pleth += 0.55 * Math.Exp(-pa / 0.22) * Math.Sin(TwoPi * 3.1 * pa);
        Pleth.Add((float)pleth);

        Resp.Add((float)(resp + 0.012 * pNorm + Gauss() * 0.002));

        _sample++;
        Time += Dt;
        if (_sample % Fs == 0) SecondTick();
    }

    private void StepState(double dt)
    {
        var s = Scenario;
        Lag(ref _hr, s.Hr, 7, dt);
        Lag(ref _spo2, s.Spo2, 14, dt);
        Lag(ref _sys, s.Sys, 9, dt);
        Lag(ref _dia, s.Dia, 9, dt);
        Lag(ref _rr, s.Rr, 8, dt);
        Lag(ref _temp, s.Temp, 70, dt);
        Lag(ref _perf, s.Perfusion, 6, dt);
        Lag(ref _afAmp, s.Afib ? 1 : 0, 1.2, dt);
    }

    private void StepSensors(double dt)
    {
        var s = Scenario;
        Lag(ref _plethAmp, s.Spo2SensorOff ? 0 : 1, s.Spo2SensorOff ? 0.12 : 0.9, dt);
        Lag(ref _v1Amp, s.V1LeadOff ? 0 : 1, s.V1LeadOff ? 0.08 : 0.5, dt);

        if (s.Spo2SensorOff)
        {
            _spo2OffFor += dt;
            _spo2OnFor = 0;
        }
        else
        {
            _spo2OnFor += dt;
            _spo2OffFor = 0;
        }

        _v1OffFor = s.V1LeadOff ? _v1OffFor + dt : 0;
    }

    private void StepNoise(double dt)
    {
        Ou(ref _nHr, 1.1, 18, dt);
        Ou(ref _nSpo2, 0.32, 22, dt);
        Ou(ref _nSys, 1.7, 16, dt);
        Ou(ref _nDia, 1.1, 16, dt);
        Ou(ref _nRr, 0.45, 20, dt);
        Ou(ref _nTemp, 0.035, 150, dt);
    }

    private static void Lag(ref double value, double target, double tau, double dt)
        => value += (target - value) * (1 - Math.Exp(-dt / tau));

    private void Ou(ref double n, double sigma, double tau, double dt)
        => n += -n * dt / tau + sigma * Math.Sqrt(2 * dt / tau) * Gauss();

    private double Gauss()
    {
        var u1 = 1.0 - _rng.NextDouble();
        var u2 = _rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(TwoPi * u2);
    }

    // ---- beats -----------------------------------------------------------

    private void ScheduleBeats(double t)
    {
        while (_lastBeatT < t + 1.2)
        {
            var baseInterval = 60.0 / Math.Max(25, _hr + _nHr);
            double interval;
            var pvc = false;

            if (_pauseNext)
            {
                interval = baseInterval * 1.42;
                _pauseNext = false;
            }
            else if (Scenario.PvcRate > 0 && _afAmp > 0.5 && _rng.NextDouble() < Scenario.PvcRate)
            {
                pvc = true;
                interval = baseInterval * 0.58;
                _pauseNext = true;
            }
            else if (_afAmp > 0.5)
            {
                interval = baseInterval * Math.Clamp(Math.Exp(0.27 * Gauss()), 0.55, 1.8);
            }
            else
            {
                var phase = TwoPi * (_lastBeatT - _breathStart) / _breathPeriod;
                interval = baseInterval * (1 + 0.03 * Math.Sin(phase) + 0.012 * Gauss());
            }

            interval = Math.Max(0.27, interval);
            var strength = Math.Clamp(0.30 + 0.70 * interval / baseInterval, 0.30, 1.12);
            if (pvc) strength *= 0.5;

            _lastBeatT += interval;
            _beats.Add(new BeatInfo { T = _lastBeatT, Prev = interval, Pvc = pvc, Strength = strength });
        }

        while (_beats.Count > 0 && _beats[0].T < t - 1.6) _beats.RemoveAt(0);
    }

    private void AddBeat(ref double l1, ref double l2, ref double v1, double x, in BeatInfo b)
    {
        if (b.Pvc)
        {
            var r = G(x, 0.034);
            var s = G(x - 0.085, 0.045);
            var tw = G(x - 0.33, 0.085);
            l1 += 0.55 * r - 0.25 * s - 0.22 * tw;
            l2 += 1.35 * r - 0.55 * s - 0.48 * tw;
            v1 += -1.15 * r + 0.35 * s + 0.30 * tw;
            return;
        }

        var rr = Math.Clamp(b.Prev, 0.35, 1.4);
        var pr = 0.115 + 0.05 * Math.Min(1, rr);
        var p = (1 - _afAmp) * G(x + pr, 0.024);
        var q = G(x + 0.024, 0.0085);
        var rWave = G(x, 0.0098);
        var sWave = G(x - 0.026, 0.0105);
        var tOffset = 0.17 + 0.135 * Math.Sqrt(rr);
        var tWidth = (x < tOffset ? 0.062 : 0.042) * (0.75 + 0.3 * rr);
        var t = G(x - tOffset, tWidth);

        l1 += 0.085 * p - 0.045 * q + 0.64 * rWave - 0.10 * sWave + 0.19 * t;
        l2 += 0.15 * p - 0.09 * q + 1.18 * rWave - 0.17 * sWave + 0.33 * t;
        v1 += 0.05 * p + 0.20 * G(x + 0.012, 0.009) - 1.02 * G(x - 0.014, 0.013) - 0.09 * t;
    }

    private static double G(double x, double width)
    {
        var z = x / width;
        var zz = z * z;
        return zz > 24 ? 0 : Math.Exp(-0.5 * zz);
    }

    /// <summary>
    /// One arterial pulse: fast upstroke, systolic decline to the dicrotic notch,
    /// a small dicrotic wave, then exponential run-off. Each pulse starts from
    /// wherever the previous one left off, so the trace is always continuous.
    /// </summary>
    private sealed class PulseGenerator(double delay, double notch, double bump, double tau)
    {
        private double _startT = -100, _v0, _peak = 1, _lastBeatT = -100, _value;

        public void TryStart(List<BeatInfo> beats, double t)
        {
            for (var i = 0; i < beats.Count; i++)
            {
                var b = beats[i];
                if (b.T <= _lastBeatT + 1e-9 || t < b.T + delay) continue;
                _v0 = _value;
                _peak = Math.Max(b.Strength, _v0 + 0.22 * b.Strength);
                _startT = b.T + delay;
                _lastBeatT = b.T;
            }
        }

        public double Eval(double t, double scale)
        {
            var x = t - _startT;
            var rise = 0.11 * scale;
            var toNotch = 0.30 * scale;
            double v;
            if (x < 0)
            {
                v = _value;
            }
            else if (x < rise)
            {
                var q = Math.Sin(Math.PI / 2 * x / rise);
                v = _v0 + (_peak - _v0) * q * q;
            }
            else if (x < toNotch)
            {
                var q = Math.Sin(Math.PI / 2 * (x - rise) / (toNotch - rise));
                v = _peak - (_peak - notch * _peak) * q * q;
            }
            else
            {
                v = notch * _peak * Math.Exp(-(x - toNotch) / tau);
                var xb = (x - toNotch) / (0.12 * scale);
                if (xb < 1)
                {
                    var q = Math.Sin(Math.PI * xb);
                    v += bump * _peak * q * q;
                }
            }

            _value = v;
            return v;
        }

        public double SteadyTrough(double meanInterval, double scale)
            => notch * Math.Exp(-Math.Max(0, meanInterval - 0.30 * scale) / tau);
    }

    // ---- breathing ---------------------------------------------------------

    private double RespValue(double t)
    {
        var x = t - _breathStart;
        if (x >= _breathPeriod)
        {
            _breaths[_breathCount % _breaths.Length] = _breathPeriod;
            _breathCount++;
            _breathStart += _breathPeriod;
            var rate = Math.Max(4, _rr + _nRr);
            _breathPeriod = 60.0 / rate * Math.Clamp(1 + 0.07 * Gauss(), 0.8, 1.25);
            _breathAmp = Math.Clamp(1 + 0.08 * Gauss(), 0.75, 1.2);
            x = t - _breathStart;
        }

        var ti = 0.38 * _breathPeriod;
        var te = 0.47 * _breathPeriod;
        if (x < ti)
        {
            var q = Math.Sin(Math.PI / 2 * x / ti);
            return _breathAmp * q * q;
        }

        if (x < ti + te)
        {
            var q = Math.Cos(Math.PI / 2 * (x - ti) / te);
            return _breathAmp * q * q;
        }

        return 0;
    }

    // ---- once a second -------------------------------------------------------

    private void SecondTick()
    {
        UpdateScenarioProgress();
        Current = BuildSnapshot();
        History.Add(Current);
        SecondElapsed?.Invoke();
    }

    private VitalSnapshot BuildSnapshot()
    {
        // Heart rate and irregularity come from measured R-R intervals, the way
        // a monitor derives them, not from the hidden target value.
        var n = Math.Min(_intervalCount, _intervals.Length);
        var recent = Math.Min(n, 8);
        double sum = 0;
        for (var i = 0; i < recent; i++)
            sum += _intervals[(_intervalCount - 1 - i + _intervals.Length * 2) % _intervals.Length];
        var hr = recent > 0 ? (int)Math.Round(60.0 / (sum / recent)) : (int)Math.Round(_hr);

        var irregular = false;
        if (n >= 8)
        {
            double mean = 0;
            for (var i = 0; i < n; i++) mean += _intervals[i];
            mean /= n;
            double variance = 0;
            for (var i = 0; i < n; i++) variance += (_intervals[i] - mean) * (_intervals[i] - mean);
            irregular = Math.Sqrt(variance / n) / mean > 0.115;
        }

        var bn = Math.Min(_breathCount, _breaths.Length);
        double bsum = 0;
        for (var i = 0; i < bn; i++) bsum += _breaths[i];
        var rr = bn > 0 ? (int)Math.Round(60.0 / (bsum / bn)) : (int)Math.Round(_rr);

        var sys = (int)Math.Round(_sys + _nSys);
        var dia = (int)Math.Round(_dia + _nDia);
        var map = (int)Math.Round(dia + (sys - dia) / 3.0);
        var spo2 = (int)Math.Clamp(Math.Round(_spo2 + _nSpo2), 50, 100);
        var spo2Valid = Scenario.Spo2SensorOff ? _spo2OffFor < 2.5 : _spo2OnFor > 4;
        var v1Off = Scenario.V1LeadOff && _v1OffFor > 1.5;
        var temp = Math.Round((_temp + _nTemp) * 10) / 10;

        PerfusionIndex = Math.Round(Math.Max(0.2, 2.9 * _perf + _nSpo2 * 0.2) * 10) / 10;
        RhythmLabel = irregular ? (_afAmp > 0.5 ? "IRREGULAR  A-FIB PATTERN" : "IRREGULAR")
            : hr > 100 ? "SINUS TACHYCARDIA"
            : hr < 60 ? "SINUS BRADYCARDIA"
            : "SINUS RHYTHM";

        return new VitalSnapshot(Now, hr, spo2, spo2Valid, sys, dia, map, rr, temp, v1Off, irregular);
    }

    private void UpdateScenarioProgress()
    {
        var s = Scenario;
        double worst = 0;
        var any = false;
        Consider(_hr, _startHr, s.Hr, 3);
        Consider(_spo2, _startSpo2, s.Spo2, 1.5);
        Consider(_sys, _startSys, s.Sys, 4);
        Consider(_rr, _startRr, s.Rr, 2);
        var byTime = Math.Clamp((Time - _scenarioAt) / 5.0, 0, 1);
        ScenarioProgress = any ? Math.Min(byTime, Math.Clamp(1 - worst, 0, 1)) : byTime;
        if (ScenarioProgress > 0.96) ScenarioProgress = 1;
        return;

        void Consider(double value, double start, double target, double minimum)
        {
            var span = Math.Abs(start - target);
            if (span < minimum) return;
            any = true;
            worst = Math.Max(worst, Math.Abs(value - target) / span);
        }
    }
}
