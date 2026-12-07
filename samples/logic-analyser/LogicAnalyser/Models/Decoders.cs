using System;
using System.Collections.Generic;
using System.Globalization;

namespace LogicAnalyser.Models;

public enum SegKind
{
    Start, RepStart, Stop, Address, Data, Ack, Nack, Command, Error, StartBit, StopBit, Parity, Bus, Idle
}

/// <summary>One decoded annotation drawn beneath the signals.</summary>
public sealed class Segment
{
    public int Start, End;
    public SegKind Kind;
    public int Lane;
    public long Value;
    public int Bits;                 // > 0: numeric label formatted in the current radix
    public string Text = "";         // fixed label when Bits == 0
    public string Prefix = "";
    public string Suffix = "";
    public string Title = "";
    public string Detail = "";
    public bool IsError;
    public Transaction? Tx;

    private string? _full, _compact;
    private bool _cachedHex;

    public string Label(bool hex, bool compact)
    {
        if (Bits == 0) return Text;
        if (_full == null || _cachedHex != hex)
        {
            _cachedHex = hex;
            _full = Prefix + Fmt.Value(Value, Bits, hex, true) + Suffix;
            _compact = Fmt.Value(Value, Bits, hex, false);
        }
        return compact ? _compact! : _full;
    }
}

/// <summary>One row of the inspection table.</summary>
public sealed class Transaction
{
    public int Index;
    public int Start, End;
    public string Source = "";
    public string Protocol = "";
    public string Event = "";
    public long Address = -1;
    public int AddressBits = 8;
    public List<int> Data = new();
    public int DataBits = 8;
    public string Info = "";
    public bool IsError;
    public int[] Channels = Array.Empty<int>();
    public object? Owner;
}

public sealed class DecodeResult
{
    public readonly string[] LaneNames;
    public readonly List<Segment>[] Lanes;
    public readonly List<Transaction> Transactions = new();
    public string Status = "";

    public DecodeResult(params string[] laneNames)
    {
        LaneNames = laneNames;
        Lanes = new List<Segment>[laneNames.Length];
        for (int i = 0; i < Lanes.Length; i++) Lanes[i] = new List<Segment>();
    }
}

/// <summary>Protocol decoders. Each works only from the sampled edges of a capture.</summary>
public static class Decoders
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Hex(long v, int digits = 2) => "0x" + v.ToString("X" + digits, Inv);

    // ───────────────────────── I2C ─────────────────────────

    public static DecodeResult I2c(Capture c, int sclCh, int sdaCh, bool annotate, string source)
    {
        var res = new DecodeResult("I2C");
        if (sclCh < 0 || sdaCh < 0 || sclCh == sdaCh) { res.Status = "ASSIGN SCL AND SDA"; return res; }
        var scl = c.Channels[sclCh];
        var sda = c.Channels[sdaCh];
        var lane = res.Lanes[0];

        int i = 0, j = 0;
        bool sclLvl = scl.Initial, sdaLvl = sda.Initial;
        bool inFrame = false, first = false, ackBit = false, read = false, pointerNext = false;
        int bit = 0, cur = 0, byteStart = 0, ackStart = 0, lastRise = 0;
        Segment? pendingStart = null;
        Transaction? tx = null;

        void Finish(Transaction t, int end, bool truncated)
        {
            t.End = end;
            if (t.IsError) return;
            if (truncated) { t.Info = "CAPTURE ENDS MID-FRAME"; return; }
            if (annotate && t.Address >= 0x48 && t.Address <= 0x4B)
            {
                if (t.Event == "WRITE+READ" && t.Data.Count == 3 && t.Data[0] == 0)
                {
                    int raw = (short)((t.Data[1] << 8) | t.Data[2]) >> 4;
                    t.Info = "TEMP " + (raw * 0.0625).ToString("0.0000", Inv) + " °C";
                    return;
                }
                if (t.Event == "WRITE" && t.Data.Count == 3 && t.Data[0] == 1)
                {
                    t.Info = "CONFIG = 0x" + t.Data[1].ToString("X2", Inv) + t.Data[2].ToString("X2", Inv);
                    return;
                }
            }
            t.Info = t.Data.Count + (t.Data.Count == 1 ? " BYTE · ACK" : " BYTES · ACK");
        }

        while (i < scl.Edges.Length || j < sda.Edges.Length)
        {
            bool takeScl = j >= sda.Edges.Length || (i < scl.Edges.Length && scl.Edges[i] <= sda.Edges[j]);
            if (takeScl)
            {
                int s = scl.Edges[i++];
                sclLvl = !sclLvl;
                if (sclLvl)
                {
                    lastRise = s;
                    if (inFrame)
                    {
                        if (bit < 8) { cur = (cur << 1) | (sdaLvl ? 1 : 0); bit++; }
                        else { bit = 9; ackBit = sdaLvl; }
                    }
                }
                else
                {
                    if (pendingStart != null) { pendingStart.End = s; pendingStart = null; byteStart = s; }
                    if (!inFrame || tx == null) continue;
                    if (bit == 8) ackStart = s;
                    else if (bit == 9)
                    {
                        bool ack = !ackBit;
                        if (first)
                        {
                            int addr = cur >> 1;
                            read = (cur & 1) != 0;
                            lane.Add(new Segment
                            {
                                Start = byteStart, End = ackStart, Kind = SegKind.Address, Value = addr, Bits = 7,
                                Suffix = read ? " R" : " W", Title = "I2C ADDRESS", Tx = tx, IsError = !ack,
                                Detail = "7-bit address " + Hex(addr) + (read ? " · READ" : " · WRITE") + "\nwire byte " + Hex(cur),
                            });
                            if (tx.Address < 0)
                            {
                                tx.Address = addr;
                                tx.AddressBits = 7;
                                tx.Event = read ? "READ" : "WRITE";
                            }
                            else tx.Event += read ? "+READ" : "+WRITE";
                            pointerNext = !read;
                            if (!ack) { tx.IsError = true; tx.Info = "ADDRESS NACK · NO DEVICE"; }
                        }
                        else
                        {
                            bool isPointer = annotate && pointerNext;
                            lane.Add(new Segment
                            {
                                Start = byteStart, End = ackStart, Kind = isPointer ? SegKind.Command : SegKind.Data,
                                Value = cur, Bits = 8, Prefix = isPointer ? "REG " : "", Tx = tx,
                                Title = isPointer ? "I2C REGISTER POINTER" : read ? "I2C DATA (READ)" : "I2C DATA (WRITE)",
                                Detail = "byte " + (tx.Data.Count + 1) + " · " + Hex(cur) + " · " + cur.ToString(Inv),
                            });
                            tx.Data.Add(cur);
                            pointerNext = false;
                            if (!ack && !read && !tx.IsError) { tx.IsError = true; tx.Info = "DATA NACK"; }
                        }
                        bool nackIsError = !ack && (first || !read);
                        lane.Add(new Segment
                        {
                            Start = ackStart, End = s, Kind = ack ? SegKind.Ack : SegKind.Nack, Text = ack ? "A" : "N",
                            Title = ack ? "ACKNOWLEDGE" : "NOT ACKNOWLEDGE", Tx = tx, IsError = nackIsError,
                            Detail = ack ? "receiver pulled SDA low" : nackIsError ? "nobody acknowledged this byte" : "master ends the read",
                        });
                        first = false;
                        bit = 0;
                        cur = 0;
                        byteStart = s;
                    }
                }
            }
            else
            {
                int s = sda.Edges[j++];
                sdaLvl = !sdaLvl;
                if (!sclLvl) continue;
                if (!sdaLvl)
                {
                    bool rep = inFrame && tx != null;
                    if (!rep)
                    {
                        tx = new Transaction { Start = s, Source = source, Protocol = "I2C", Channels = new[] { sclCh, sdaCh } };
                        res.Transactions.Add(tx);
                    }
                    var seg = new Segment
                    {
                        Start = s, End = s + 1, Kind = rep ? SegKind.RepStart : SegKind.Start, Text = rep ? "Sr" : "S",
                        Title = rep ? "REPEATED START" : "START CONDITION", Tx = tx,
                        Detail = "SDA falls while SCL is high",
                    };
                    lane.Add(seg);
                    pendingStart = seg;
                    inFrame = true;
                    first = true;
                    bit = 0;
                    cur = 0;
                }
                else if (inFrame && tx != null)
                {
                    int end = s + Math.Max(1, s - lastRise);
                    lane.Add(new Segment
                    {
                        Start = lastRise, End = end, Kind = SegKind.Stop, Text = "P", Title = "STOP CONDITION", Tx = tx,
                        Detail = "SDA rises while SCL is high",
                    });
                    Finish(tx, end, false);
                    tx = null;
                    inFrame = false;
                    pendingStart = null;
                }
            }
        }

        if (tx != null) Finish(tx, c.SampleCount, true);
        return res;
    }

    // ───────────────────────── SPI ─────────────────────────

    private static string FlashOpcode(int op) => op switch
    {
        0x9F => "JEDEC ID",
        0x05 => "RDSR",
        0x01 => "WRSR",
        0x06 => "WREN",
        0x04 => "WRDI",
        0x02 => "PAGE PROG",
        0x03 => "READ",
        0x0B => "FAST READ",
        0x20 => "SECTOR ERASE",
        0xD8 => "BLOCK ERASE",
        0xC7 => "CHIP ERASE",
        0xAB => "RELEASE PD",
        0xB9 => "POWER DOWN",
        _ => "",
    };

    public static DecodeResult Spi(Capture c, int csCh, int sckCh, int mosiCh, int misoCh, int mode, bool lsbFirst, bool annotate, string source)
    {
        var res = new DecodeResult("MOSI", "MISO");
        if (csCh < 0 || sckCh < 0 || (mosiCh < 0 && misoCh < 0)) { res.Status = "ASSIGN CS, SCK AND DATA"; return res; }
        var cs = c.Channels[csCh];
        var sck = c.Channels[sckCh];
        var mo = mosiCh >= 0 ? c.Channels[mosiCh] : null;
        var mi = misoCh >= 0 ? c.Channels[misoCh] : null;
        bool cpol = (mode & 2) != 0, cpha = (mode & 1) != 0;
        bool sampleRising = cpol == cpha;
        var channels = new List<int> { csCh, sckCh };
        if (mosiCh >= 0) channels.Add(mosiCh);
        if (misoCh >= 0) channels.Add(misoCh);
        var chArr = channels.ToArray();

        bool lvl = cs.Initial;
        int a = 0;
        for (int e = 0; e <= cs.Edges.Length; e++)
        {
            int s = e < cs.Edges.Length ? cs.Edges[e] : c.SampleCount;
            if (!lvl && s > a) Frame(a, s, e == cs.Edges.Length);
            lvl = !lvl;
            a = s;
        }
        return res;

        void Frame(int from, int to, bool truncated)
        {
            var tx = new Transaction { Start = from, End = to, Source = source, Protocol = "SPI", Channels = chArr };
            var segMo = new List<Segment>();
            var segMi = new List<Segment>();
            int k = sck.LowerBound(from);
            bool sl = sck.LevelBefore(k);
            int bits = 0, vmo = 0, vmi = 0, wordStart = from;

            while (k < sck.Edges.Length && sck.Edges[k] < to)
            {
                int s = sck.Edges[k++];
                sl = !sl;
                if (sl != sampleRising) continue;
                int bm = mo != null && mo.LevelAt(s) ? 1 : 0;
                int bi = mi != null && mi.LevelAt(s) ? 1 : 0;
                if (lsbFirst) { vmo |= bm << bits; vmi |= bi << bits; }
                else { vmo = (vmo << 1) | bm; vmi = (vmi << 1) | bi; }
                if (++bits < 8) continue;

                int end = k < sck.Edges.Length && sck.Edges[k] < to ? sck.Edges[k] : to;
                segMo.Add(new Segment { Start = wordStart, End = end, Lane = 0, Kind = SegKind.Data, Value = vmo, Bits = 8, Tx = tx, Title = "SPI MOSI" });
                segMi.Add(new Segment { Start = wordStart, End = end, Lane = 1, Kind = SegKind.Data, Value = vmi, Bits = 8, Tx = tx, Title = "SPI MISO" });
                wordStart = end;
                bits = 0;
                vmo = 0;
                vmi = 0;
            }

            if (segMo.Count == 0 && bits == 0) return;

            if (bits > 0 && !truncated)
            {
                segMo.Add(new Segment
                {
                    Start = wordStart, End = to, Lane = 0, Kind = SegKind.Error, Text = bits + "/8 BITS", IsError = true, Tx = tx,
                    Title = "INCOMPLETE WORD", Detail = "chip select released after " + bits + " of 8 clocks",
                });
                tx.IsError = true;
            }

            int n = segMo.Count - (tx.IsError ? 1 : 0);
            int op = n > 0 ? (int)segMo[0].Value : -1;
            string name = annotate && op >= 0 ? FlashOpcode(op) : "";

            if (annotate && n > 0)
            {
                bool addressed = op is 0x02 or 0x03 or 0x0B or 0x20 or 0xD8;
                bool readsBack = op is 0x03 or 0x0B or 0x9F or 0x05 or 0xAB;
                int header = 1 + (addressed ? 3 : 0) + (op == 0x0B ? 1 : 0);

                segMo[0].Kind = SegKind.Command;
                segMo[0].Prefix = name.Length > 0 ? name + " " : "CMD ";
                segMo[0].Title = "FLASH COMMAND";
                segMo[0].Detail = (name.Length > 0 ? name : "unknown opcode") + " · opcode " + Hex(op);

                long addr = 0;
                for (int b = 0; b < n; b++)
                {
                    if (addressed && b >= 1 && b <= 3)
                    {
                        segMo[b].Kind = SegKind.Address;
                        segMo[b].Title = "FLASH ADDRESS";
                        segMo[b].Detail = "address bits A" + (23 - (b - 1) * 8) + "..A" + (16 - (b - 1) * 8);
                        addr = (addr << 8) | (uint)segMo[b].Value;
                        if (b == 3) { tx.Address = addr; tx.AddressBits = 24; }
                    }
                    else if (b >= 1 && b < header)
                    {
                        segMo[b].Kind = SegKind.Idle;
                        segMo[b].Title = "DUMMY BYTE";
                    }
                    else if (b >= header)
                    {
                        if (readsBack) { segMo[b].Kind = SegKind.Idle; segMo[b].Title = "MOSI (DON'T CARE)"; tx.Data.Add((int)segMi[b].Value); }
                        else tx.Data.Add((int)segMo[b].Value);
                        int pos = b - header + 1;
                        var payload = readsBack ? segMi[b] : segMo[b];
                        payload.Detail = "payload byte " + pos + " · " + Hex(payload.Value) + " · " + payload.Value.ToString(Inv);
                    }
                    if (b < header || !readsBack)
                    {
                        segMi[b].Kind = SegKind.Idle;
                        segMi[b].Title = "MISO (HIGH-Z / DON'T CARE)";
                    }
                }

                tx.Event = name.Length > 0 ? name : "CMD " + Hex(op);
                if (tx.IsError) tx.Info = "CS RELEASED MID-WORD · " + bits + "/8 BITS";
                else if (op == 0x9F && tx.Data.Count >= 3)
                    tx.Info = "MFR " + Hex(tx.Data[0]) + " · DEVICE " + Hex((tx.Data[1] << 8) | tx.Data[2], 4);
                else if (op == 0x05 && tx.Data.Count >= 1)
                {
                    int st = tx.Data[0];
                    tx.Info = st == 0 ? "STATUS READY" : "STATUS" + ((st & 1) != 0 ? " BUSY" : "") + ((st & 2) != 0 ? " WEL" : "");
                }
                else if (tx.Data.Count > 0) tx.Info = tx.Data.Count + " BYTES · \"" + SignalGenerator.Escape(tx.Data, 24) + "\"";
                else tx.Info = addressed ? "NO PAYLOAD" : "COMMAND ONLY";
            }
            else
            {
                for (int b = 0; b < n; b++) tx.Data.Add((int)segMo[b].Value);
                tx.Event = "TRANSFER";
                tx.Info = tx.IsError ? "CS RELEASED MID-WORD · " + bits + "/8 BITS" : n + " WORDS";
            }

            if (truncated && !tx.IsError) tx.Info += " · CAPTURE ENDS";
            res.Lanes[0].AddRange(segMo);
            res.Lanes[1].AddRange(segMi);
            res.Transactions.Add(tx);
        }
    }

    // ───────────────────────── UART ─────────────────────────

    public static DecodeResult Uart(Capture c, int txCh, int rxCh, int baud, int parity, string source)
    {
        var names = new List<string>();
        var chans = new List<int>();
        if (txCh >= 0) { names.Add("TX"); chans.Add(txCh); }
        if (rxCh >= 0 && rxCh != txCh) { names.Add("RX"); chans.Add(rxCh); }
        if (chans.Count == 0)
        {
            var empty = new DecodeResult("UART") { Status = "ASSIGN A DATA LINE" };
            return empty;
        }

        var res = new DecodeResult(names.ToArray());
        double bs = c.SampleRate / baud;
        if (bs < 3) { res.Status = "SAMPLE RATE TOO LOW FOR " + baud + " BAUD"; return res; }
        int stopIndex = parity != 0 ? 10 : 9;
        string format = baud + " baud 8" + (parity == 0 ? "N" : parity == 1 ? "E" : "O") + "1";

        for (int l = 0; l < chans.Count; l++)
        {
            var d = c.Channels[chans[l]];
            var lane = res.Lanes[l];
            int pos = 0, k = 0, lastEnd = -1;
            Transaction? tx = null;

            while (true)
            {
                k = d.LowerBound(pos, k);
                while (k < d.Edges.Length && !d.LevelBefore(k)) k++;
                if (k >= d.Edges.Length) break;
                int s0 = d.Edges[k];
                int end = (int)(s0 + (stopIndex + 1) * bs);
                if (end >= c.SampleCount) break;
                if (d.LevelAt((int)(s0 + 0.5 * bs))) { pos = s0 + 1; k++; continue; }

                int v = 0, ones = 0;
                for (int b = 0; b < 8; b++)
                    if (d.LevelAt((int)(s0 + (1.5 + b) * bs))) { v |= 1 << b; ones++; }

                bool parityError = false;
                if (parity != 0)
                {
                    if (d.LevelAt((int)(s0 + 9.5 * bs))) ones++;
                    parityError = parity == 1 ? (ones & 1) != 0 : (ones & 1) == 0;
                }
                bool framingError = !d.LevelAt((int)(s0 + (stopIndex + 0.5) * bs));

                if (tx == null || s0 - lastEnd > 15 * bs || tx.Data.Count >= 80)
                {
                    tx = new Transaction { Start = s0, Source = source, Protocol = "UART", Event = names[l], Channels = new[] { chans[l] } };
                    res.Transactions.Add(tx);
                }
                tx.Data.Add(v);
                tx.End = end;
                if (framingError || parityError) tx.IsError = true;
                lastEnd = end;

                string glyph = v == '\r' ? " CR" : v == '\n' ? " LF" : v >= 33 && v < 127 ? " '" + (char)v + "'" : v == 32 ? " SP" : "";
                int dataStart = (int)(s0 + bs), dataEnd = (int)(s0 + 9 * bs), stopStart = (int)(s0 + stopIndex * bs);
                lane.Add(new Segment { Start = s0, End = dataStart, Lane = l, Kind = SegKind.StartBit, Text = "ST", Title = "START BIT", Tx = tx, Detail = names[l] + " · " + format });
                lane.Add(new Segment
                {
                    Start = dataStart, End = dataEnd, Lane = l, Kind = SegKind.Data, Value = v, Bits = 8, Suffix = glyph, Tx = tx,
                    Title = "UART DATA", Detail = names[l] + " · " + format + "\n" + Hex(v) + " · " + v.ToString(Inv) + glyph,
                });
                if (parity != 0)
                    lane.Add(new Segment
                    {
                        Start = dataEnd, End = stopStart, Lane = l, Kind = parityError ? SegKind.Error : SegKind.Parity, Text = parityError ? "PE" : "PAR",
                        IsError = parityError, Tx = tx, Title = parityError ? "PARITY ERROR" : "PARITY BIT", Detail = names[l] + " · " + format,
                    });
                lane.Add(new Segment
                {
                    Start = stopStart, End = end, Lane = l, Kind = framingError ? SegKind.Error : SegKind.StopBit, Text = framingError ? "FRAMING" : "SP",
                    IsError = framingError, Tx = tx, Title = framingError ? "FRAMING ERROR" : "STOP BIT",
                    Detail = framingError ? "stop bit sampled low: line noise or wrong baud rate" : names[l] + " · " + format,
                });

                pos = (int)(s0 + (stopIndex + 0.5) * bs);
                if (framingError)
                {
                    int r = d.LowerBound(pos);
                    pos = r < d.Edges.Length ? d.Edges[r] : c.SampleCount;
                }
            }
        }

        foreach (var t in res.Transactions)
        {
            string text = "\"" + SignalGenerator.Escape(t.Data, 48) + "\"";
            t.Info = t.IsError ? "FRAMING ERROR · " + text : text;
        }
        return res;
    }

    // ───────────────────────── Parallel bus with timing checks ─────────────────────────

    public static DecodeResult Parallel(Capture c, int[] dataCh, string[] dataNames, int clkCh, int enCh, bool risingEdge, double setupNs, double holdNs, string source)
    {
        if (clkCh < 0 || dataCh.Length == 0) return BusValues(c, dataCh);
        var res = new DecodeResult("BUS");
        var lane = res.Lanes[0];
        var clk = c.Channels[clkCh];
        var en = enCh >= 0 ? c.Channels[enCh] : null;
        double nsPerSample = 1e9 / c.SampleRate;
        int bitsWide = dataCh.Length;
        var involved = new List<int>(dataCh) { clkCh };
        if (enCh >= 0) involved.Add(enCh);
        var chArr = involved.ToArray();

        Segment? prev = null;
        Transaction? burst = null;
        int prevEdge = -1;

        // The clock period is the shortest spacing between sampling edges; a longer gap ends a burst.
        int period = int.MaxValue, lastSame = -1;
        for (int k = 0; k < clk.Edges.Length; k++)
        {
            if (!clk.LevelBefore(k) != risingEdge) continue;
            if (lastSame >= 0) period = Math.Min(period, clk.Edges[k] - lastSame);
            lastSame = clk.Edges[k];
        }
        if (period == int.MaxValue) period = 1;
        period = Math.Max(1, period);

        for (int k = 0; k < clk.Edges.Length; k++)
        {
            bool after = !clk.LevelBefore(k);
            if (after != risingEdge) continue;
            int e = clk.Edges[k];
            if (en != null && en.LevelAt(e)) continue;

            long value = 0;
            int minSetup = int.MaxValue, minHold = int.MaxValue, setupLine = -1, holdLine = -1, glitchLine = -1;
            for (int i = 0; i < bitsWide; i++)
            {
                var d = c.Channels[dataCh[i]];
                value = (value << 1) | (d.LevelAt(e - 1) ? 1L : 0L);
                int idx = d.LowerBound(e);
                if (idx > 0 && e - d.Edges[idx - 1] < minSetup) { minSetup = e - d.Edges[idx - 1]; setupLine = i; }
                if (idx < d.Edges.Length && d.Edges[idx] - e < minHold) { minHold = d.Edges[idx] - e; holdLine = i; }
                if (prevEdge >= 0 && idx - d.LowerBound(prevEdge) >= 2) glitchLine = i;
            }

            bool sameBurst = prev != null && e - prev.Start <= 2.5 * period;
            if (prev != null) prev.End = sameBurst ? e : prev.Start + period;
            if (!sameBurst || burst == null)
            {
                burst = new Transaction { Start = e, Source = source, Protocol = "PARALLEL", Event = "WRITE BURST", DataBits = bitsWide, Channels = chArr };
                res.Transactions.Add(burst);
            }
            burst.Data.Add((int)value);
            burst.End = e + period;
            burst.Info = burst.Data.Count + " WORDS";

            var seg = new Segment
            {
                Start = e, End = e + period, Kind = SegKind.Data, Value = value, Bits = bitsWide, Tx = burst,
                Title = "BUS WORD", Detail = "word " + burst.Data.Count + " of burst · sampled on " + (risingEdge ? "rising" : "falling") + " clock edge",
            };
            lane.Add(seg);

            // A glitch seen since the previous sampling edge belongs to the previous word's interval.
            if (glitchLine >= 0 && sameBurst && prev != null && !prev.IsError)
                Fault(prev, "GLITCH", "runt pulse on " + dataNames[glitchLine] + " between clock edges");

            double setup = minSetup == int.MaxValue ? double.MaxValue : minSetup * nsPerSample;
            double hold = minHold == int.MaxValue ? double.MaxValue : minHold * nsPerSample;
            if (setup < setupNs)
                Fault(seg, "SETUP VIOLATION", "t_su " + setup.ToString("0", Inv) + " ns < " + setupNs.ToString("0", Inv) + " ns on " + dataNames[setupLine]);
            else if (hold < holdNs)
                Fault(seg, "HOLD VIOLATION", "t_h " + hold.ToString("0", Inv) + " ns < " + holdNs.ToString("0", Inv) + " ns on " + dataNames[holdLine]);

            prev = seg;
            prevEdge = e;
        }
        return res;

        void Fault(Segment seg, string what, string why)
        {
            var parent = seg.Tx;
            var fault = new Transaction
            {
                Start = seg.Start, End = Math.Max(seg.End, seg.Start + 1), Source = source, Protocol = "PARALLEL", Event = what,
                DataBits = bitsWide, Info = why, IsError = true, Channels = chArr,
            };
            fault.Data.Add((int)seg.Value);
            res.Transactions.Add(fault);
            if (parent != null && !parent.Info.Contains("FAULT")) parent.Info += " · CONTAINS FAULT";
            seg.Kind = SegKind.Error;
            seg.IsError = true;
            seg.Title = what;
            seg.Detail = why;
            seg.Prefix = "! ";
            seg.Tx = fault;
        }
    }

    // ───────────────────────── Plain bus value (no clock) ─────────────────────────

    public static DecodeResult BusValues(Capture c, int[] dataCh)
    {
        var res = new DecodeResult("BUS");
        int n = dataCh.Length;
        if (n == 0) return res;
        var lane = res.Lanes[0];
        var idx = new int[n];
        var lvl = new bool[n];
        long value = 0;
        for (int i = 0; i < n; i++)
        {
            lvl[i] = c.Channels[dataCh[i]].Initial;
            value = (value << 1) | (lvl[i] ? 1L : 0L);
        }

        int start = 0;
        while (true)
        {
            int next = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var d = c.Channels[dataCh[i]];
                if (idx[i] < d.Edges.Length && d.Edges[idx[i]] < next) next = d.Edges[idx[i]];
            }
            if (next == int.MaxValue) break;
            if (next > start)
                lane.Add(new Segment { Start = start, End = next, Kind = SegKind.Bus, Value = value, Bits = n, Title = "BUS VALUE", Detail = n + "-bit bus, first member is the MSB" });
            for (int i = 0; i < n; i++)
            {
                var d = c.Channels[dataCh[i]];
                if (idx[i] < d.Edges.Length && d.Edges[idx[i]] == next)
                {
                    idx[i]++;
                    lvl[i] = !lvl[i];
                    value ^= 1L << (n - 1 - i);
                }
            }
            start = next;
        }
        if (c.SampleCount > start)
            lane.Add(new Segment { Start = start, End = c.SampleCount, Kind = SegKind.Bus, Value = value, Bits = n, Title = "BUS VALUE", Detail = n + "-bit bus, first member is the MSB" });
        return res;
    }
}
