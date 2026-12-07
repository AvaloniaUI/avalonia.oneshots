using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using FauveBank.Services;

namespace FauveBank.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        AppServices.Store = new FileStateStore();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = new[] { new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") } }
            })
            .LogToTrace();
}

/// <summary>Keeps the user's changes in a small file in the local application data folder.</summary>
internal sealed class FileStateStore : IStateStore
{
    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FauveBank");

    private static readonly string FilePath = Path.Combine(Folder, "state.json");

    public string? Load()
    {
        try
        {
            return File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Save(string json)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, json);
        }
        catch (Exception)
        {
            // Persistence is best effort; the session carries on in memory.
        }
    }
}
