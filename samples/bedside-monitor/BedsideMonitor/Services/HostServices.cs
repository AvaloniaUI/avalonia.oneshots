using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace BedsideMonitor.Services;

/// <summary>
/// The two things that differ per head: going full screen and making a sound.
/// The browser head swaps in an implementation backed by the Fullscreen and
/// Web Audio APIs.
/// </summary>
public interface IHostServices
{
    /// <summary>True when alarm tones are actually audible on this platform.</summary>
    bool HasAudio { get; }

    void ToggleFullScreen();

    /// <param name="priority">1 technical, 2 medium, 3 high.</param>
    void PlayAlarmTone(int priority);
}

public static class Host
{
    public static IHostServices Services { get; set; } = new DesktopHostServices();
}

internal sealed class DesktopHostServices : IHostServices
{
    public bool HasAudio => false;

    public void ToggleFullScreen()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
            window.WindowState = window.WindowState == WindowState.FullScreen
                ? WindowState.Normal
                : WindowState.FullScreen;
    }

    public void PlayAlarmTone(int priority)
    {
        // No portable audio output without native dependencies; the alarm
        // strip's sounder indicator carries the cue on desktop.
    }
}
