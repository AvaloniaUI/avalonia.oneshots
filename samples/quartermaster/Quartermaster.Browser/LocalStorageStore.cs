using System.Runtime.InteropServices.JavaScript;
using Quartermaster.Models;

/// <summary>
/// The browser's localStorage, reached through two small functions that main.js puts on globalThis.
/// They catch storage errors (private browsing, a full quota), so a failed write just means nothing was kept.
/// </summary>
internal sealed partial class LocalStorageStore : IStateStore
{
    const string Key = "quartermaster.changes.v1";

    public string? Load() => Get(Key);
    public void Save(string json) => Set(Key, json);

    [JSImport("globalThis.quartermasterStore.get")]
    private static partial string? Get(string key);

    [JSImport("globalThis.quartermasterStore.set")]
    private static partial bool Set(string key, string value);
}
