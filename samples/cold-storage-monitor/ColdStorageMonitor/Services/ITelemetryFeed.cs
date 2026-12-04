using System.Collections.Generic;
using System.Threading;
using ColdStorageMonitor.Models;

namespace ColdStorageMonitor.Services;

/// <summary>Source of site telemetry. The app only ever talks to this interface.</summary>
public interface ITelemetryFeed
{
    FacilitySpec Facility { get; }

    /// <summary>Samples recorded before the app connected, oldest first.</summary>
    IReadOnlyList<TelemetryFrame> ReadHistory();

    /// <summary>Live samples, one per sample interval, until cancelled.</summary>
    IAsyncEnumerable<TelemetryFrame> StreamAsync(CancellationToken cancellationToken);
}
