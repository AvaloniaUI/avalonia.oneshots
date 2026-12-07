using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TheatreOps.Models;

/// <summary>The fixed colour system shared by XAML resources and custom drawing.</summary>
public static class Palette
{
    public static readonly Color Chalk = Color.Parse("#F8F7F2");
    public static readonly Color Paper = Color.Parse("#FFFFFF");
    public static readonly Color Cobalt = Color.Parse("#1638B4");
    public static readonly Color CobaltDeep = Color.Parse("#0E2580");
    public static readonly Color CobaltMid = Color.Parse("#3D5DD3");
    public static readonly Color Cornflower = Color.Parse("#DCE4FA");
    public static readonly Color CornflowerLight = Color.Parse("#ECF0FC");
    public static readonly Color CornflowerDeep = Color.Parse("#B8C8F3");
    public static readonly Color Rule = Color.Parse("#C7D2F0");
    public static readonly Color RuleFaint = Color.Parse("#E2E8F7");
    public static readonly Color Apricot = Color.Parse("#F29E5C");
    public static readonly Color ApricotSoft = Color.Parse("#FCE3CF");
    public static readonly Color ApricotDeep = Color.Parse("#D9782F");
    public static readonly Color Alert = Color.Parse("#D23A52");
    public static readonly Color AlertSoft = Color.Parse("#FADDE2");
    public static readonly Color Ink = Color.Parse("#14224F");
    public static readonly Color Muted = Color.Parse("#6A77A3");
    public static readonly Color Graphite = Color.Parse("#8C93A8");

    public static readonly IImmutableSolidColorBrush ChalkBrush = new ImmutableSolidColorBrush(Chalk);
    public static readonly IImmutableSolidColorBrush PaperBrush = new ImmutableSolidColorBrush(Paper);
    public static readonly IImmutableSolidColorBrush CobaltBrush = new ImmutableSolidColorBrush(Cobalt);
    public static readonly IImmutableSolidColorBrush CobaltDeepBrush = new ImmutableSolidColorBrush(CobaltDeep);
    public static readonly IImmutableSolidColorBrush CornflowerBrush = new ImmutableSolidColorBrush(Cornflower);
    public static readonly IImmutableSolidColorBrush CornflowerLightBrush = new ImmutableSolidColorBrush(CornflowerLight);
    public static readonly IImmutableSolidColorBrush RuleBrush = new ImmutableSolidColorBrush(Rule);
    public static readonly IImmutableSolidColorBrush RuleFaintBrush = new ImmutableSolidColorBrush(RuleFaint);
    public static readonly IImmutableSolidColorBrush ApricotBrush = new ImmutableSolidColorBrush(Apricot);
    public static readonly IImmutableSolidColorBrush ApricotSoftBrush = new ImmutableSolidColorBrush(ApricotSoft);
    public static readonly IImmutableSolidColorBrush AlertBrush = new ImmutableSolidColorBrush(Alert);
    public static readonly IImmutableSolidColorBrush MutedBrush = new ImmutableSolidColorBrush(Muted);
    public static readonly IImmutableSolidColorBrush InkBrush = new ImmutableSolidColorBrush(Ink);

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (byte)Math.Round(a.A + (b.A - a.A) * t),
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color WithAlpha(Color c, double alpha) => Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), c.R, c.G, c.B);

    public static Color StatusColor(TheatreStatus s) => s switch
    {
        TheatreStatus.Available => Paper,
        TheatreStatus.Turnaround => Color.Parse("#EEF2FC"),
        TheatreStatus.Preparing => Color.Parse("#C9D6F7"),
        TheatreStatus.InSurgery => Color.Parse("#7F97E6"),
        TheatreStatus.Handover => Color.Parse("#B5C4F1"),
        TheatreStatus.Cleaning => ApricotSoft,
        TheatreStatus.Closed => Color.Parse("#EDEDEA"),
        _ => Paper
    };

    public static Color StatusInk(TheatreStatus s) => s switch
    {
        TheatreStatus.InSurgery => Paper,
        TheatreStatus.Cleaning => ApricotDeep,
        TheatreStatus.Closed => Graphite,
        _ => Cobalt
    };

    public static string StatusLabel(TheatreStatus s) => s switch
    {
        TheatreStatus.Available => "Available",
        TheatreStatus.Turnaround => "Turnaround",
        TheatreStatus.Preparing => "Preparing",
        TheatreStatus.InSurgery => "In surgery",
        TheatreStatus.Handover => "Recovery handover",
        TheatreStatus.Cleaning => "Cleaning",
        TheatreStatus.Closed => "Closed",
        _ => s.ToString()
    };

    public static Color EquipmentStateColor(EquipmentState s) => s switch
    {
        EquipmentState.Available => Paper,
        EquipmentState.Reserved => Color.Parse("#C9D6F7"),
        EquipmentState.InUse => Cobalt,
        EquipmentState.Cleaning => Apricot,
        EquipmentState.Maintenance => Color.Parse("#9AA0B2"),
        _ => Paper
    };

    public static string EquipmentStateLabel(EquipmentState s) => s switch
    {
        EquipmentState.Available => "Available",
        EquipmentState.Reserved => "Reserved",
        EquipmentState.InUse => "In use",
        EquipmentState.Cleaning => "Reprocessing",
        EquipmentState.Maintenance => "Maintenance",
        _ => s.ToString()
    };

    private static readonly Dictionary<Color, IImmutableSolidColorBrush> BrushCache = new();

    public static IImmutableSolidColorBrush Brush(Color c)
    {
        if (!BrushCache.TryGetValue(c, out var b))
        {
            b = new ImmutableSolidColorBrush(c);
            if (BrushCache.Count < 4000) BrushCache[c] = b;
        }
        return b;
    }
}
