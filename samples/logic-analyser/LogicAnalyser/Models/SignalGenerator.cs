using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LogicAnalyser.Models;

public enum DemoKind { I2cSensor, SpiFlash, UartSerial, ParallelBus }

public enum DecoderKind { None, I2c, Spi, Uart, Parallel }

public enum TriggerKind { Rising, Falling, Pattern, Auto }

/// <summary>An ideal (continuous-time) digital signal: a start level plus toggle times in seconds.</summary>
public sealed class Wave
{
    public readonly bool Initial;
    public readonly List<double> T = new();
    public bool Level;

    public Wave(bool initial)
    {
        Initial = initial;
        Level = initial;
    }

    public void Set(double t, bool level)
    {
        if (level == Level) return;
        if (T.Count > 0 && t <= T[^1]) t = T[^1] + 1e-12;
        T.Add(t);
        Level = level;
    }

    public void Toggle(double t) => Set(t, !Level);

    public void Pulse(double t, double width)
    {
        Toggle(t);
        Toggle(t + width);
    }

    /// <summary>Number of toggles at or before <paramref name="t"/>.</summary>
    public int CountUpTo(double t)
    {
        int lo = 0, hi = T.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (T[mid] <= t) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    public bool LevelAt(double t) => Initial ^ ((CountUpTo(t) & 1) != 0);
}

public sealed record GroupPreset(
    string Name,
    int[] Channels,
    DecoderKind Decoder,
    int[] Roles,
    bool Collapsed = false,
    int Baud = 115200);

public sealed record DemoPreset(
    DemoKind Kind,
    string Title,
    string[] Names,
    GroupPreset[] Groups,
    double SampleRate,
    int Depth,
    TriggerKind Trigger,
    int TriggerChannel,
    double MinRate,
    string MinRateReason);

public static class Demos
{
    public static readonly DemoPreset[] All =
    {
        new(DemoKind.I2cSensor, "I2C TEMPERATURE SENSOR",
            new[] { "SCL", "SDA", "ALERT", "FAN_PWM", "FAN_TACH", "DBG_TX", "HEARTBT", "nRESET",
                    "T0", "T1", "T2", "T3", "T4", "T5", "T6", "T7" },
            new[]
            {
                new GroupPreset("I2C TMP102", new[] { 0, 1 }, DecoderKind.I2c, new[] { 0, 1 }),
                new GroupPreset("DEBUG UART", new[] { 5 }, DecoderKind.Uart, new[] { 5, -1 }),
                new GroupPreset("TEMP[7:0]", new[] { 15, 14, 13, 12, 11, 10, 9, 8 }, DecoderKind.None, Array.Empty<int>(), true),
            },
            5e6, 500_000, TriggerKind.Falling, 1, 1e6, "I2C SCL 100 kHz, UART 115200"),

        new(DemoKind.SpiFlash, "SPI FLASH MEMORY",
            new[] { "nCS", "SCK", "MOSI", "MISO", "nWP", "nHOLD", "BUSY", "nRESET",
                    "OP0", "OP1", "OP2", "OP3", "OP4", "OP5", "OP6", "OP7" },
            new[]
            {
                new GroupPreset("SPI W25Q128", new[] { 0, 1, 2, 3 }, DecoderKind.Spi, new[] { 0, 1, 2, 3 }),
                new GroupPreset("OPCODE[7:0]", new[] { 15, 14, 13, 12, 11, 10, 9, 8 }, DecoderKind.None, Array.Empty<int>(), true),
            },
            25e6, 500_000, TriggerKind.Falling, 0, 10e6, "SCK 2 MHz"),

        new(DemoKind.UartSerial, "UART SERIAL LINK",
            new[] { "TX", "RX", "nRTS", "nCTS", "GPS_TX", "PPS", "TX_LED", "RX_LED",
                    "nRESET", "PWR_EN", "nDTR", "nDCD", "RI", "CLK_1K", "WAKE", "STATUS" },
            new[]
            {
                new GroupPreset("UART MODEM", new[] { 0, 1 }, DecoderKind.Uart, new[] { 0, 1 }),
                new GroupPreset("GPS NMEA", new[] { 4 }, DecoderKind.Uart, new[] { 4, -1 }, false, 9600),
            },
            2e6, 500_000, TriggerKind.Falling, 0, 1e6, "UART 115200 baud"),

        new(DemoKind.ParallelBus, "PARALLEL BUS / TIMING FAULTS",
            new[] { "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7",
                    "CLK", "nWR", "nCS", "A0", "A1", "nRD", "READY", "nIRQ" },
            new[]
            {
                new GroupPreset("DATA[7:0]", new[] { 7, 6, 5, 4, 3, 2, 1, 0 }, DecoderKind.Parallel, new[] { 8, 9 }),
                new GroupPreset("ADDR[1:0]", new[] { 12, 11 }, DecoderKind.None, Array.Empty<int>(), true),
            },
            50e6, 500_000, TriggerKind.Falling, 15, 20e6, "CLK 1 MHz, 40 ns faults"),
    };
}

/// <summary>Builds coherent ideal signals for each demonstration capture.</summary>
public static class SignalGenerator
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static Wave[] Generate(DemoKind kind, int seed, double span)
    {
        var w = new Wave[Capture.ChannelCount];
        for (int i = 0; i < w.Length; i++) w[i] = new Wave(false);
        var rng = new Random(seed * 7919 + (int)kind * 104729 + 17);
        switch (kind)
        {
            case DemoKind.I2cSensor: I2cSensor(w, rng, span, seed); break;
            case DemoKind.SpiFlash: SpiFlash(w, rng, span, seed); break;
            case DemoKind.UartSerial: UartSerial(w, rng, span, seed); break;
            default: ParallelBus(w, rng, span, seed); break;
        }
        return w;
    }

    // ───────────────────────── UART helpers ─────────────────────────

    private static double UartByte(Wave w, double t, double bit, int value, bool badStop = false)
    {
        w.Set(t, false);
        for (int i = 0; i < 8; i++) w.Set(t + bit * (1 + i), ((value >> i) & 1) != 0);
        if (badStop)
        {
            // Line held low through the stop bit: a framing error, then recovery to idle.
            w.Set(t + bit * 9, false);
            w.Set(t + bit * 11.5, true);
            return t + bit * 13;
        }
        w.Set(t + bit * 9, true);
        return t + bit * 10;
    }

    private static double UartText(Wave w, double t, double bit, string text, int corruptIndex = -1)
    {
        for (int i = 0; i < text.Length; i++)
        {
            bool bad = i == corruptIndex;
            t = UartByte(w, t, bit, bad ? text[i] ^ 0x5A : text[i], bad);
        }
        return t;
    }

    // ───────────────────────── I2C helpers ─────────────────────────

    private sealed class I2cBus
    {
        private readonly Wave _scl, _sda;
        private readonly double _q;

        public I2cBus(Wave scl, Wave sda, double quarterBit)
        {
            _scl = scl;
            _sda = sda;
            _q = quarterBit;
        }

        public double Start(double t)
        {
            _sda.Set(t, false);
            _scl.Set(t + 2 * _q, false);
            return t + 2 * _q;
        }

        private double Bit(double t, bool b)
        {
            _sda.Set(t + _q, b);
            _scl.Set(t + 2 * _q, true);
            _scl.Set(t + 4 * _q, false);
            return t + 4 * _q;
        }

        public double Byte(double t, int value, bool ack)
        {
            for (int i = 7; i >= 0; i--) t = Bit(t, ((value >> i) & 1) != 0);
            return Bit(t, !ack);
        }

        public double Restart(double t)
        {
            _sda.Set(t + _q, true);
            _scl.Set(t + 2 * _q, true);
            _sda.Set(t + 3 * _q, false);
            _scl.Set(t + 4 * _q, false);
            return t + 4 * _q;
        }

        public double Stop(double t)
        {
            _sda.Set(t + _q, false);
            _scl.Set(t + 2 * _q, true);
            _sda.Set(t + 4 * _q, true);
            return t + 4 * _q;
        }
    }

    // ───────────────────────── Demo 1: I2C temperature sensor ─────────────────────────

    private static void I2cSensor(Wave[] w, Random rng, double span, int seed)
    {
        var scl = w[0] = new Wave(true);
        var sda = w[1] = new Wave(true);
        var alert = w[2] = new Wave(true);
        var pwm = w[3];
        var tach = w[4];
        var dbg = w[5] = new Wave(true);
        var heartbeat = w[6];
        w[7] = new Wave(true);

        var bus = new I2cBus(scl, sda, 2.5e-6);          // 100 kHz
        const double baudBit = 1.0 / 115200;
        double period = Math.Max(5e-3, span / 120);
        double phase = seed * 0.37;
        double t = 0.5e-3 + rng.NextDouble() * 0.4e-3;
        int k = 0;
        var temps = new List<(double Time, double Temp)>();

        while (t < span - 2.5e-3)
        {
            double tt;
            if (k % 13 == 7)
            {
                // Poll an address nobody answers: address NACK.
                tt = bus.Start(t);
                tt = bus.Byte(tt, 0x4B << 1, false);
                tt = bus.Stop(tt);
            }
            else if (k % 9 == 4)
            {
                // Write the configuration register.
                tt = bus.Start(t);
                tt = bus.Byte(tt, 0x48 << 1, true);
                tt = bus.Byte(tt, 0x01, true);
                tt = bus.Byte(tt, 0x60, true);
                tt = bus.Byte(tt, 0xA0, true);
                tt = bus.Stop(tt);
            }
            else
            {
                double temp = 24.6 + 2.6 * Math.Sin(phase + k * 0.21) + (rng.NextDouble() - 0.5) * 0.25;
                int raw = ((int)Math.Round(temp / 0.0625) & 0xFFF) << 4;
                temp = (raw >> 4) * 0.0625;

                tt = bus.Start(t);
                tt = bus.Byte(tt, 0x48 << 1, true);
                tt = bus.Byte(tt, 0x00, true);
                tt = bus.Restart(tt);
                tt = bus.Byte(tt, (0x48 << 1) | 1, true);
                tt = bus.Byte(tt, raw >> 8, true);
                tt = bus.Byte(tt, raw & 0xFF, false);
                tt = bus.Stop(tt);

                temps.Add((tt, temp));
                int whole = (int)Math.Round(temp);
                for (int b = 0; b < 8; b++) w[8 + b].Set(tt + 30e-6, ((whole >> b) & 1) != 0);
                alert.Set(tt + 55e-6, temp < 26.0);
                UartText(dbg, tt + 180e-6, baudBit, "T=" + temp.ToString("00.00", Inv) + "C\r\n");
            }

            k++;
            t = Math.Max(tt + 1.6e-3, t + period * (0.92 + rng.NextDouble() * 0.16));
        }

        // Fan PWM (2 kHz) whose duty follows the last temperature read, and a tach that follows the duty.
        const double pwmPeriod = 500e-6;
        int ti = 0;
        double duty = 0.4;
        double tachNext = 0.7e-3;
        for (double p = 0.1e-3; p < span; p += pwmPeriod)
        {
            while (ti < temps.Count && temps[ti].Time <= p)
            {
                duty = Math.Clamp((temps[ti].Temp - 20.0) / 10.0, 0.08, 0.92);
                ti++;
            }
            pwm.Set(p, true);
            pwm.Set(p + duty * pwmPeriod, false);
            while (tachNext < p + pwmPeriod)
            {
                tach.Toggle(tachNext);
                tachNext += 0.5 / (60 + 240 * duty);
            }
        }

        for (double p = 1.3e-3; p < span; p += 5e-3) heartbeat.Toggle(p);
    }

    // ───────────────────────── Demo 2: SPI flash ─────────────────────────

    private static double SpiTransfer(Wave[] w, double t, double half, int[] mosiBytes, int[] misoBytes, int abortBits)
    {
        var cs = w[0];
        var sck = w[1];
        var mosi = w[2];
        var miso = w[3];

        int op = mosiBytes[0];
        for (int b = 0; b < 8; b++) w[8 + b].Set(t - 0.15e-6, ((op >> b) & 1) != 0);

        cs.Set(t, false);
        t += 2 * half;
        int bits = 0;
        for (int i = 0; i < mosiBytes.Length; i++)
        {
            for (int b = 7; b >= 0; b--)
            {
                if (abortBits >= 0 && bits >= abortBits) goto done;
                mosi.Set(t, ((mosiBytes[i] >> b) & 1) != 0);
                miso.Set(t + 0.2 * half, ((misoBytes[i] >> b) & 1) != 0);
                sck.Set(t + half, true);
                sck.Set(t + 2 * half, false);
                t += 2 * half;
                bits++;
            }
        }
        done:
        t += half;
        cs.Set(t, true);
        mosi.Set(t + 0.05e-6, false);
        miso.Set(t + 0.05e-6, false);
        return t + 2 * half;
    }

    private static void SpiFlash(Wave[] w, Random rng, double span, int seed)
    {
        w[0] = new Wave(true);      // nCS
        w[4] = new Wave(true);      // nWP
        w[5] = new Wave(true);      // nHOLD
        var busy = w[6];
        w[7] = new Wave(true);      // nRESET

        const double half = 0.25e-6;    // SCK 2 MHz
        double gap = Math.Max(0.35e-3, span / 320);
        int step = 0, n = 0, seq = seed % 50, busyPolls = 0;
        int addr = 0x001000 + (seed % 16) * 0x100;
        int[] page = new int[8];
        bool abortPending = false;
        double t = 0.15e-3 + rng.NextDouble() * 0.1e-3;

        while (t < span - 0.2e-3)
        {
            int a2 = (addr >> 16) & 0xFF, a1 = (addr >> 8) & 0xFF, a0 = addr & 0xFF;
            if (n % 17 == 11) abortPending = true;
            double tt;
            switch (step)
            {
                case 0:
                    tt = SpiTransfer(w, t, half, new[] { 0x9F, 0, 0, 0 }, new[] { 0, 0xEF, 0x40, 0x18 }, -1);
                    step = 1;
                    break;
                case 1:
                    tt = SpiTransfer(w, t, half, new[] { 0x05, 0 }, new[] { 0, 0x00 }, -1);
                    step = 2;
                    break;
                case 2:
                    tt = SpiTransfer(w, t, half, new[] { 0x06 }, new[] { 0 }, -1);
                    step = 3;
                    break;
                case 3:
                {
                    string text = "LOG" + seq.ToString("0000", Inv) + "\n";
                    var mo = new int[12];
                    mo[0] = 0x02; mo[1] = a2; mo[2] = a1; mo[3] = a0;
                    for (int i = 0; i < 8; i++) { page[i] = text[i]; mo[4 + i] = page[i]; }
                    tt = SpiTransfer(w, t, half, mo, new int[12], -1);
                    busy.Set(tt, true);
                    busyPolls = 2 + rng.Next(2);
                    step = 4;
                    break;
                }
                case 4:
                case 9:
                    if (busyPolls > 0)
                    {
                        tt = SpiTransfer(w, t, half, new[] { 0x05, 0 }, new[] { 0, 0x03 }, -1);
                        busyPolls--;
                    }
                    else
                    {
                        busy.Set(t - 40e-6, false);
                        tt = SpiTransfer(w, t, half, new[] { 0x05, 0 }, new[] { 0, 0x00 }, -1);
                        if (step == 4) step = 5;
                        else
                        {
                            addr += 0x100;
                            seq++;
                            step = seq % 3 == 0 ? 0 : 1;
                        }
                    }
                    break;
                case 5:
                {
                    var mo = new int[12];
                    var mi = new int[12];
                    mo[0] = 0x03; mo[1] = a2; mo[2] = a1; mo[3] = a0;
                    for (int i = 0; i < 8; i++) mi[4 + i] = page[i];
                    int abort = -1;
                    if (abortPending) { abort = 8 * 5 + 5; abortPending = false; }
                    tt = SpiTransfer(w, t, half, mo, mi, abort);
                    step = 6;
                    break;
                }
                case 6:
                {
                    var mo = new int[9];
                    var mi = new int[9];
                    mo[0] = 0x0B; mo[1] = a2; mo[2] = a1; mo[3] = a0 + 4;
                    for (int i = 0; i < 4; i++) mi[5 + i] = page[4 + i];
                    tt = SpiTransfer(w, t, half, mo, mi, -1);
                    step = 7;
                    break;
                }
                case 7:
                    tt = SpiTransfer(w, t, half, new[] { 0x06 }, new[] { 0 }, -1);
                    step = 8;
                    break;
                default:
                    tt = SpiTransfer(w, t, half, new[] { 0x20, a2, a1, a0 }, new int[4], -1);
                    busy.Set(tt, true);
                    busyPolls = 3;
                    step = 9;
                    break;
            }

            n++;
            t = tt + gap * (0.8 + rng.NextDouble() * 0.4);
        }
    }

    // ───────────────────────── Demo 3: UART ─────────────────────────

    private static string Nmea(string body)
    {
        int sum = 0;
        foreach (char c in body) sum ^= c;
        return "$" + body + "*" + sum.ToString("X2", Inv) + "\r\n";
    }

    private static void UartSerial(Wave[] w, Random rng, double span, int seed)
    {
        var tx = w[0] = new Wave(true);
        var rx = w[1] = new Wave(true);
        var cts = w[3];
        var gps = w[4] = new Wave(true);
        var pps = w[5];
        var txLed = w[6];
        var rxLed = w[7];
        w[8] = new Wave(true);      // nRESET
        w[9] = new Wave(true);      // PWR_EN
        var clk = w[13];
        var wake = w[14];
        var status = w[15];

        const double bit = 1.0 / 115200;
        double gap = Math.Max(11e-3, span / 70);
        double t = 1.4e-3 + rng.NextDouble() * 0.5e-3;
        int n = seed % 6;
        int packet = 40 + seed;
        int sec = 31 + seed % 20;

        while (t < span - 9e-3)
        {
            string cmd, resp;
            string? extraTx = null;
            switch (n % 6)
            {
                case 0: cmd = "AT\r"; resp = "\r\nOK\r\n"; break;
                case 1: cmd = "AT+CSQ\r"; resp = "\r\n+CSQ: " + (17 + rng.Next(9)).ToString(Inv) + ",0\r\n\r\nOK\r\n"; break;
                case 2: cmd = "AT+CREG?\r"; resp = "\r\n+CREG: 0,1\r\n\r\nOK\r\n"; break;
                case 3: cmd = "AT+CGATT?\r"; resp = "\r\n+CGATT: 1\r\n\r\nOK\r\n"; break;
                case 4:
                    cmd = "AT+CIPSEND=10\r";
                    resp = "\r\n> ";
                    extraTx = "PING " + (packet++).ToString("0000", Inv) + "\n";
                    break;
                default:
                    cmd = "AT+CCLK?\r";
                    resp = "\r\n+CCLK: \"26/12/04,19:20:" + (sec++ % 60).ToString("00", Inv) + "+00\"\r\n\r\nOK\r\n";
                    break;
            }

            wake.Pulse(t - 0.5e-3, 0.2e-3);
            txLed.Set(t, true);
            double te = UartText(tx, t, bit, cmd);
            txLed.Set(te + 0.4e-3, false);

            double tr = te + 0.6e-3 + rng.NextDouble() * 0.5e-3;
            rxLed.Set(tr, true);
            te = UartText(rx, tr, bit, resp, n % 9 == 5 ? 4 : -1);
            rxLed.Set(te + 0.4e-3, false);

            if (extraTx != null)
            {
                double t2 = te + 0.5e-3;
                txLed.Set(t2, true);
                double te2 = UartText(tx, t2, bit, extraTx);
                txLed.Set(te2 + 0.4e-3, false);
                double tr2 = te2 + 0.9e-3;
                rxLed.Set(tr2, true);
                te = UartText(rx, tr2, bit, "\r\nSEND OK\r\n");
                rxLed.Set(te + 0.4e-3, false);
            }

            if (n % 6 == 3)
            {
                cts.Set(te + 0.6e-3, true);
                cts.Set(te + 2.6e-3, false);
            }

            n++;
            t = Math.Max(te + 3.5e-3, t + gap * (0.85 + rng.NextDouble() * 0.3));
        }

        // GPS at 9600 baud, one sentence every 100 ms, with a PPS pulse.
        const double gpsBit = 1.0 / 9600;
        int fix = 0;
        for (double p = 3e-3; p < span - 75e-3; p += 100e-3, fix++)
        {
            string time = "1920" + ((31 + fix / 10) % 60).ToString("00", Inv) + "." + (fix % 10).ToString(Inv) + "0";
            string body = "GPGGA," + time + ",5926.2210,N,02445.18" + ((40 + fix) % 100).ToString("00", Inv) + ",E,1,08,0.9,34." + (fix % 10).ToString(Inv) + ",M,17.5,M,,";
            UartText(gps, p + 12e-3, gpsBit, Nmea(body));
            pps.Pulse(p, 10e-3);
        }

        for (double p = 0.25e-3; p < span; p += 0.5e-3) clk.Toggle(p);
        for (double p = 7e-3; p < span; p += 25e-3) status.Toggle(p);
    }

    // ───────────────────────── Demo 4: parallel bus with timing faults ─────────────────────────

    private static void ParallelBus(Wave[] w, Random rng, double span, int seed)
    {
        var clk = w[8];
        var nwr = w[9] = new Wave(true);
        var ncs = w[10] = new Wave(true);
        var a0 = w[11];
        var a1 = w[12];
        w[13] = new Wave(true);     // nRD
        var ready = w[14] = new Wave(true);
        var nirq = w[15] = new Wave(true);

        const double T = 1e-6;          // 1 MHz bus clock
        const double tco = 60e-9;
        double gap = Math.Max(140e-6, span / 420);
        double t = 40e-6 + rng.NextDouble() * 30e-6;
        int n = seed % 6;
        int value = (seed * 31) & 0xFF;

        while (t < span - 60e-6)
        {
            int cycles = 8 + rng.Next(3) * 4;
            bool faulty = n % 6 == 3;
            int faultCycle = faulty ? 2 + rng.Next(cycles - 3) : -1;
            int faultType = (n / 6) % 3;            // 0 setup, 1 glitch, 2 hold

            ncs.Set(t, false);
            ready.Set(t + 0.2e-6, false);
            double c = t + 1e-6;
            bool earlyNext = false;
            double prevRise = 0;

            for (int i = 0; i < cycles; i++)
            {
                int old = value;
                value = (value + 1) & 0xFF;
                double td = earlyNext ? prevRise + 15e-9 : c + tco;
                earlyNext = false;
                double rise = c + 0.5 * T;

                int lateBit = -1;
                if (i == faultCycle && faultType == 0)
                {
                    int diff = old ^ value;
                    for (int b = 0; b < 8; b++)
                        if (((diff >> b) & 1) != 0) { lateBit = b; break; }
                }

                for (int b = 0; b < 8; b++)
                    w[b].Set(b == lateBit ? rise - 40e-9 : td, ((value >> b) & 1) != 0);

                a0.Set(td, (i & 1) != 0);
                a1.Set(td, (i & 2) != 0);
                nwr.Set(c + 0.12 * T, false);
                clk.Set(rise, true);

                if (i == faultCycle && faultType == 1)
                {
                    int line = rng.Next(8);
                    w[line].Pulse(rise + 0.14 * T, 40e-9);
                }
                if (i == faultCycle && faultType == 2) earlyNext = true;

                nwr.Set(c + 0.8 * T, true);
                clk.Set(c + T, false);
                prevRise = rise;
                c += T;
            }

            ncs.Set(c + 0.3e-6, true);
            ready.Set(c + 0.5e-6, true);
            if (faulty)
            {
                nirq.Set(c + 2e-6, false);
                nirq.Set(c + 8e-6, true);
            }

            n++;
            t = c + gap * (0.8 + rng.NextDouble() * 0.4);
        }
    }

    // ───────────────────────── Text helper used by decoders ─────────────────────────

    public static string Escape(IReadOnlyList<int> bytes, int max = 64)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < bytes.Count && i < max; i++)
        {
            int b = bytes[i];
            if (b == '\r') sb.Append("\\r");
            else if (b == '\n') sb.Append("\\n");
            else if (b >= 32 && b < 127) sb.Append((char)b);
            else sb.Append("\\x").Append(b.ToString("X2", Inv));
        }
        if (bytes.Count > max) sb.Append("...");
        return sb.ToString();
    }
}

/// <summary>Turns ideal signals into a sampled capture and finds the trigger point.</summary>
public static class Acquisition
{
    public static double? FindTrigger(Wave[] waves, TriggerKind kind, int channel, int[] pattern, bool[] enabled, double tMin, double tMax)
    {
        if (kind == TriggerKind.Auto) return null;

        if (kind == TriggerKind.Rising || kind == TriggerKind.Falling)
        {
            if (channel < 0 || channel >= waves.Length || !enabled[channel]) return null;
            var w = waves[channel];
            bool wantHigh = kind == TriggerKind.Rising;
            for (int i = w.CountUpTo(tMin); i < w.T.Count; i++)
            {
                if (w.T[i] > tMax) break;
                bool after = w.Initial ^ ((i & 1) == 0);
                if (after == wantHigh) return w.T[i];
            }
            return null;
        }

        // Pattern: 0 = don't care, 1 = low, 2 = high. Fires when the pattern becomes true.
        var involved = new List<int>();
        for (int ch = 0; ch < pattern.Length; ch++)
            if (pattern[ch] != 0 && enabled[ch]) involved.Add(ch);
        if (involved.Count == 0) return null;

        var times = new List<double>();
        foreach (int ch in involved)
        {
            var w = waves[ch];
            for (int i = w.CountUpTo(tMin); i < w.T.Count && w.T[i] <= tMax; i++) times.Add(w.T[i]);
        }
        times.Sort();

        bool Match(double t)
        {
            foreach (int ch in involved)
                if (waves[ch].LevelAt(t) != (pattern[ch] == 2)) return false;
            return true;
        }

        bool prev = Match(tMin);
        foreach (double t in times)
        {
            bool m = Match(t);
            if (m && !prev) return t;
            prev = m;
        }
        return null;
    }

    public static Capture Sample(Wave[] waves, double windowStart, double rate, int depth, bool[] enabled)
    {
        var cap = new Capture { SampleRate = rate, SampleCount = depth };
        var list = new List<int>();
        for (int ch = 0; ch < Capture.ChannelCount; ch++)
        {
            if (!enabled[ch]) continue;
            var w = waves[ch];
            int i0 = w.CountUpTo(windowStart);
            bool init = w.Initial ^ ((i0 & 1) != 0);
            list.Clear();
            for (int i = i0; i < w.T.Count; i++)
            {
                double x = (w.T[i] - windowStart) * rate;
                if (x >= depth) break;
                int idx = (int)Math.Ceiling(x - 1e-9);
                if (idx >= depth) break;
                if (idx <= 0) { init = !init; continue; }
                // Two toggles inside one sample period cancel out: the pulse is too short to see.
                if (list.Count > 0 && list[^1] == idx) list.RemoveAt(list.Count - 1);
                else list.Add(idx);
            }
            cap.Channels[ch] = new ChannelData(init, list.ToArray());
        }
        return cap;
    }
}
