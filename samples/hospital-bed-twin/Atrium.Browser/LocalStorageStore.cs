using System.Runtime.InteropServices.JavaScript;
using Atrium.Models;

/// <summary>
/// The browser's localStorage, reached through small functions that main.js puts on globalThis.
/// They swallow storage errors (private browsing, a full quota), so a failed write only means nothing was kept.
/// </summary>
internal sealed partial class LocalStorageStore : IStateStore
{
    const string Key = "atrium.session.v1";

    public string? Load() => Get(Key);
    public void Save(string json) => Set(Key, json);
    public void Clear() => Remove(Key);

    [JSImport("globalThis.atriumStore.get")]
    private static partial string? Get(string key);

    [JSImport("globalThis.atriumStore.set")]
    private static partial bool Set(string key, string value);

    [JSImport("globalThis.atriumStore.remove")]
    private static partial void Remove(string key);

    [JSImport("globalThis.atriumStore.fullscreen")]
    internal static partial void FullScreen(bool on);
}
