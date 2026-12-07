using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using LinneaDental.Services;

namespace LinneaDental.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        StateStoreProvider.Current = new FileStateStore();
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

/// <summary>Keeps the clinic snapshot in the user's application data folder. Desktop head only.</summary>
internal sealed class FileStateStore : IStateStore
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinneaDental");
    private static string FilePath => Path.Combine(Folder, "clinic.json");

    public string? Load() => File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;

    public void Save(string json)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, json);
    }

    public void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}
