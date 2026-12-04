using System;
using System.Threading;
using System.Threading.Tasks;

namespace Windowsill.Mvux;

public enum FeedStatus
{
    None,
    Loading,
    Data,
    Error
}

/// <summary>What a feed currently holds: its status, the last good value and any error.</summary>
public sealed record FeedSnapshot<T>(FeedStatus Status, T? Value, string? Error) where T : class;

/// <summary>
/// An asynchronous source of data. Each refresh cancels the one before it,
/// so only the latest request can publish a result.
/// </summary>
public sealed class Feed<T> where T : class
{
    private readonly Func<CancellationToken, Task<T>> _load;
    private CancellationTokenSource? _cts;

    public Feed(Func<CancellationToken, Task<T>> load) => _load = load;

    public FeedSnapshot<T> Current { get; private set; } = new(FeedStatus.None, null, null);

    public event Action<FeedSnapshot<T>>? Changed;

    public async Task RefreshAsync()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();

        Publish(new FeedSnapshot<T>(FeedStatus.Loading, Current.Value, null));

        try
        {
            var value = await _load(cts.Token);
            if (!cts.IsCancellationRequested)
                Publish(new FeedSnapshot<T>(FeedStatus.Data, value, null));
        }
        catch (OperationCanceledException)
        {
            // A newer refresh replaced this one.
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested)
                Publish(new FeedSnapshot<T>(FeedStatus.Error, Current.Value, ex.Message));
        }
    }

    private void Publish(FeedSnapshot<T> snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(snapshot);
    }
}
