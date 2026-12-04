using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using HarborRadar.Services;

/// <summary>
/// The browser's localStorage, reached through two small functions that main.js puts on globalThis.
/// They catch storage errors (private browsing, a full quota), so a failed write just means nothing was kept.
/// </summary>
internal sealed partial class LocalStorageStore : IKeyValueStore
{
    public string Name => "BROWSER STORAGE";

    public Task<string?> ReadAsync(string key) => Task.FromResult(Get(key));

    public Task WriteAsync(string key, string value)
    {
        Set(key, value);
        return Task.CompletedTask;
    }

    [JSImport("globalThis.harborStore.get")]
    private static partial string? Get(string key);

    [JSImport("globalThis.harborStore.set")]
    private static partial bool Set(string key, string value);
}
