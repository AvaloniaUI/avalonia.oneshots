using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HarborRadar.Models;

namespace HarborRadar.Services;

/// <summary>What the station gets back when it connects.</summary>
public sealed record HarborSession(HarborSnapshot Snapshot, StationSettings Settings, bool Restored, string StoreName);

/// <summary>One second of traffic. <see cref="SavedUtc"/> is set on the frames where the state was written to the store.</summary>
public sealed record HarborFrame(DateTime Utc, IReadOnlyList<VesselReport> Reports, DateTime? SavedUtc);

/// <summary>The harbour traffic service the view models talk to.</summary>
public interface IHarborBackend
{
    IReadOnlyList<VesselInfo> Fleet { get; }

    /// <summary>Loads the stored harbour state, or starts a new one.</summary>
    Task<HarborSession> ConnectAsync();

    /// <summary>Live position reports, about one frame a second.</summary>
    IAsyncEnumerable<HarborFrame> StreamAsync(CancellationToken cancellationToken);

    /// <summary>Writes the current state to the store and returns the full picture, tracks included.</summary>
    Task<HarborSnapshot> RefreshAsync();

    Task SaveSettingsAsync(StationSettings settings);
}
