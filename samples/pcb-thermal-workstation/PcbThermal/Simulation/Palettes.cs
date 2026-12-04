using System;
using Avalonia.Media;

namespace PcbThermal.Simulation;

/// <summary>Thermal colour maps as 256-entry lookup tables (0xAARRGGBB, which is BGRA in memory).</summary>
public static class Palettes
{
    public static readonly string[] Names = ["Ironbow", "Inferno", "Rainbow", "Greyscale"];

    private static readonly (double P, uint C)[][] Stops =
    [
        [(0, 0x000014), (0.14, 0x23087A), (0.30, 0x7A0F96), (0.46, 0xC0267A), (0.60, 0xE8532E), (0.74, 0xF98C0A), (0.87, 0xFCC92C), (1, 0xFFFFE0)],
        [(0, 0x000004), (0.13, 0x1B0C41), (0.25, 0x4A0C6B), (0.38, 0x781C6D), (0.50, 0xA52C60), (0.63, 0xCF4446), (0.75, 0xED6925), (0.87, 0xFB9B06), (0.95, 0xF7D13D), (1, 0xFCFFA4)],
        [(0, 0x30123B), (0.10, 0x4662D7), (0.20, 0x36AAF9), (0.30, 0x1AE4B6), (0.40, 0x72FE5E), (0.50, 0xC7EF34), (0.60, 0xFABA39), (0.70, 0xF66B19), (0.80, 0xCB2A04), (0.90, 0xA51403), (1, 0x7A0403)],
        [(0, 0x0B0D10), (1, 0xF5F7F9)],
    ];

    private static readonly (double P, uint C)[] DivergingStops =
        [(0, 0x1D4E9E), (0.25, 0x6FA3D8), (0.5, 0xF2F4F6), (0.75, 0xE58A5A), (1, 0xB2182B)];

    private static readonly uint[]?[] Cache = new uint[]?[4];
    private static uint[]? _diverging;

    public static uint[] Get(int index)
    {
        index = Math.Clamp(index, 0, Stops.Length - 1);
        return Cache[index] ??= Build(Stops[index]);
    }

    public static uint[] Diverging => _diverging ??= Build(DivergingStops);

    private static uint[] Build((double P, uint C)[] stops)
    {
        var lut = new uint[256];
        int s = 0;
        for (int i = 0; i < 256; i++)
        {
            double t = i / 255.0;
            while (s < stops.Length - 2 && t > stops[s + 1].P) s++;
            var (p0, c0) = stops[s];
            var (p1, c1) = stops[s + 1];
            double f = Math.Clamp((t - p0) / Math.Max(1e-9, p1 - p0), 0, 1);
            uint r = Mix((c0 >> 16) & 255, (c1 >> 16) & 255, f);
            uint g = Mix((c0 >> 8) & 255, (c1 >> 8) & 255, f);
            uint b = Mix(c0 & 255, c1 & 255, f);
            lut[i] = 0xFF000000u | (r << 16) | (g << 8) | b;
        }
        return lut;
    }

    private static uint Mix(uint a, uint b, double f) => (uint)Math.Clamp(Math.Round(a + ((double)b - a) * f), 0, 255);

    public static Color ColorAt(uint[] lut, double t)
        => Color.FromUInt32(lut[Math.Clamp((int)(t * 255 + 0.5), 0, 255)]);

    /// <summary>Black or white, whichever reads better on top of the given colour.</summary>
    public static Color Contrast(Color c)
        => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 150 ? Color.FromRgb(0x14, 0x1C, 0x28) : Colors.White;
}
