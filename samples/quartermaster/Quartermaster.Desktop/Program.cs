using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Quartermaster.Models;

namespace Quartermaster.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        AppServices.State = new FileStateStore();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // Same fallback as the browser head, so both heads render identically.
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
            })
            .LogToTrace();
}

/// <summary>Desktop persistence: the change log as one JSON file in the user's local application data.</summary>
sealed class FileStateStore : IStateStore
{
    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quartermaster", "changes.json");

    public string? Load()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null; }
        catch (Exception) { return null; }
    }

    public void Save(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);
    }
}
