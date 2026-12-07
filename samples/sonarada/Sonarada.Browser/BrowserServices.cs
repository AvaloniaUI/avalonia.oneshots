using System.Runtime.InteropServices.JavaScript;
using Sonarada.Learning;

internal static partial class BrowserServices
{
    [JSImport("globalThis.study.load")] private static partial string? Load();
    [JSImport("globalThis.study.save")] private static partial void Save(string value);
    [JSImport("globalThis.study.play")] private static partial void Play(string key, double fraction, double rate);
    [JSImport("globalThis.study.stop")] private static partial void Stop();
    internal static void Connect()
    {
        LocalJournal.Load = Load; LocalJournal.Save = Save;
        LocalJournal.Play = Play; LocalJournal.Stop = Stop;
    }
}
