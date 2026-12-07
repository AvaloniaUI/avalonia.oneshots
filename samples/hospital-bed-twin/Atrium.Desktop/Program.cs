using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Atrium.Models;

namespace Atrium.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        AppServices.Store = new FileStore();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // Same fallback as the browser build, so a missing glyph looks the same on both.
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
            })
            .LogToTrace();
}

/// <summary>The live session as a JSON file in the user's local application data folder.</summary>
sealed class FileStore : IStateStore
{
    readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atrium", "session.json");

    public string? Load()
    {
        try { return File.Exists(_path) ? File.ReadAllText(_path) : null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }

    public void Save(string json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, json);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Clear()
    {
        try { if (File.Exists(_path)) File.Delete(_path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
