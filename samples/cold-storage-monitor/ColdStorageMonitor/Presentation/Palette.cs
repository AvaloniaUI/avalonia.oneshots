using Avalonia.Media;
using Avalonia.Media.Immutable;
using ColdStorageMonitor.Models;

namespace ColdStorageMonitor.Presentation;

/// <summary>Status colours shared by badges, charts and converters.</summary>
public static class Palette
{
    public static readonly IBrush Critical = Solid("#F04438");
    public static readonly IBrush Warning = Solid("#F79009");
    public static readonly IBrush Advisory = Solid("#EAC54F");
    public static readonly IBrush Ok = Solid("#32D583");
    public static readonly IBrush Cold = Solid("#38BDF8");
    public static readonly IBrush Muted = Solid("#5D6B7C");

    public static readonly IBrush CriticalSoft = Solid("#33F04438");
    public static readonly IBrush WarningSoft = Solid("#33F79009");
    public static readonly IBrush AdvisorySoft = Solid("#2BEAC54F");
    public static readonly IBrush OkSoft = Solid("#2232D583");

    public static readonly IBrush OnSolid = Solid("#0A0E13");

    public static IBrush Solid(Priority priority) => priority switch
    {
        Priority.P1 => Critical,
        Priority.P2 => Warning,
        Priority.P3 => Advisory,
        _ => Ok,
    };

    public static IBrush Soft(Priority priority) => priority switch
    {
        Priority.P1 => CriticalSoft,
        Priority.P2 => WarningSoft,
        Priority.P3 => AdvisorySoft,
        _ => OkSoft,
    };

    public static IBrush ForOccupancy(double percent) =>
        percent >= 92 ? Warning
        : percent >= 80 ? Advisory
        : Cold;

    private static IBrush Solid(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
