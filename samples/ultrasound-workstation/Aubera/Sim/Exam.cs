using System;
using System.Collections.Generic;
using Avalonia.Media.Imaging;

namespace Aubera.Sim;

/// <summary>Everything needed to paint one imaging pane: live from the scanner or stored in the exam.</summary>
public class Shot
{
    public Field F = null!;
    public Rep Rep;
    public int Tint;
    public WriteableBitmap Image = null!;
    public WriteableBitmap? Trace;
    public int TraceCursor = -1;
    public List<Measure> Measures = new();
    public string ProbeModel = "", PresetName = "", PresetKey = "";
    public double Gain, Freq, DynRange, Focus, ColorScale, ColorOpacity, Fps;
    public double MLineU, GateU, GateR, BoxU0, BoxU1, BoxR0, BoxR1;
    public double T, HeartRate, PwPsv, PwEdv;
    public bool Frozen;
    public int FrameIndex, FrameCount;

    public string ModeName => Rep switch { Rep.Color => "COLOUR", Rep.M => "M-MODE", Rep.Pw => "PW DOPPLER", _ => "B-MODE" };
    public string ModeShort => Rep switch { Rep.Color => "CF", Rep.M => "M", Rep.Pw => "PW", _ => "B" };
}

/// <summary>A stored still image or short sequence in the examination record.</summary>
public sealed unsafe class Capture : Shot
{
    public int Id;
    public DateTime Time;
    public CineFrame[] Frames = Array.Empty<CineFrame>();
    public int Index;
    public bool Include = true;
    public bool IsClip => Frames.Length > 1;

    /// <summary>Scan-converts the current frame of the capture into its own display bitmap.</summary>
    public void Render()
    {
        if (Frames.Length == 0) return;
        Index = Math.Clamp(Index, 0, Frames.Length - 1);
        var fr = Frames[Index];
        bool col = Rep == Rep.Color && fr.HasCol;
        F.Blit(fr.Gray, col ? fr.Col : null, Palettes.Gray[Tint], Palettes.Flow, (int)(Math.Clamp(ColorOpacity, 0, 1) * 256), Image);
        T = fr.T; FrameIndex = Index; FrameCount = Frames.Length;
    }

    public static WriteableBitmap CopyBitmap(WriteableBitmap src)
    {
        var dst = Field.NewBitmap(src.PixelSize.Width, src.PixelSize.Height);
        using var a = src.Lock();
        using var b = dst.Lock();
        long n = (long)Math.Min(a.RowBytes, b.RowBytes) * a.Size.Height;
        Buffer.MemoryCopy((void*)a.Address, (void*)b.Address, n, n);
        return dst;
    }
}

public sealed class Exam
{
    public readonly List<Capture> Items = new();
    public readonly string Id = "SIM-0417";
    public readonly string Subject = "Phantom, Demo";
    public readonly DateTime Started = DateTime.Now;
    public int NextId = 1;
}
