using System.Collections.Generic;
using System.Threading.Tasks;

namespace HarborRadar.Services;

/// <summary>Where the backend keeps its data. Each platform head supplies its own.</summary>
public interface IKeyValueStore
{
    /// <summary>Shown in the status line, for example "BROWSER STORAGE".</summary>
    string Name { get; }

    Task<string?> ReadAsync(string key);

    Task WriteAsync(string key, string value);
}

/// <summary>Keeps data for the life of the process only.</summary>
public sealed class InMemoryStore : IKeyValueStore
{
    private readonly Dictionary<string, string> _values = [];

    public string Name => "SESSION MEMORY";

    public Task<string?> ReadAsync(string key) =>
        Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);

    public Task WriteAsync(string key, string value)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }
}
