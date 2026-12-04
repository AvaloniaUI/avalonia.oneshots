using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HarborRadar.Models;

namespace HarborRadar.Services;

/// <summary>
/// Stands in for a harbour traffic service. It moves each vessel along its passage plan, reports
/// positions once a second, and keeps the whole state in an <see cref="IKeyValueStore"/> so that a
/// restart picks up where the last session stopped.
/// </summary>
public sealed class SimulatedHarborBackend : IHarborBackend
{
    /// <summary>Harbour traffic is slow, so the simulation runs this many times faster than the clock.</summary>
    public const int TimeCompression = 10;

    private const int SchemaVersion = 1;
    private const string SnapshotKey = "harbor-radar.v1.snapshot";
    private const string SettingsKey = "harbor-radar.v1.settings";
    private const double FixEverySimSeconds = 60;
    private const int TrackLength = 30;
    private const int SaveEveryTicks = 5;
    private const double WarmupSimSeconds = 1800;

    private readonly IKeyValueStore _store;
    private readonly List<SimVessel> _fleet;
    private double _simSeconds;
    private int _ticks;

    public SimulatedHarborBackend(IKeyValueStore store)
    {
        _store = store;
        _fleet = FleetCatalog.Build().Select(entry => new SimVessel(entry)).ToList();
        Fleet = _fleet.Select(v => v.Info).ToArray();
    }

    public IReadOnlyList<VesselInfo> Fleet { get; }

    public async Task<HarborSession> ConnectAsync()
    {
        var settings = Parse(await _store.ReadAsync(SettingsKey), HarborJsonContext.Default.StationSettings)
                       ?? new StationSettings();
        var stored = Parse(await _store.ReadAsync(SnapshotKey), HarborJsonContext.Default.HarborSnapshot);

        var restored = stored is not null && TryRestore(stored);
        if (!restored)
        {
            Seed();
            await SaveAsync();
        }

        return new HarborSession(Snapshot(), settings, restored, _store.Name);
    }

    public async IAsyncEnumerable<HarborFrame> StreamAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var now = DateTime.UtcNow;
            var fixes = Advance(TimeCompression, ToUnixMs(now));

            DateTime? saved = null;
            if (++_ticks % SaveEveryTicks == 0)
            {
                await SaveAsync();
                saved = now;
            }

            var reports = new VesselReport[_fleet.Count];
            for (var i = 0; i < reports.Length; i++)
            {
                var v = _fleet[i];
                reports[i] = new VesselReport(
                    v.Info.Mmsi, v.X, v.Y, v.Sog, v.Cog, v.Hdg, v.Status, fixes ? v.Track[^1] : null);
            }

            yield return new HarborFrame(now, reports, saved);
        }
    }

    public async Task<HarborSnapshot> RefreshAsync()
    {
        // A real service would be a network round trip; keep the wait so the refresh is visible.
        await Task.Delay(900);
        await SaveAsync();
        return Snapshot();
    }

    public Task SaveSettingsAsync(StationSettings settings) =>
        _store.WriteAsync(SettingsKey, JsonSerializer.Serialize(settings, HarborJsonContext.Default.StationSettings));

    private static T? Parse<T>(string? json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (JsonException)
        {
            // Stored by an older build or damaged: start again rather than fail to load.
            return null;
        }
    }

    private static long ToUnixMs(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();

    private Task SaveAsync() =>
        _store.WriteAsync(SnapshotKey, JsonSerializer.Serialize(Snapshot(), HarborJsonContext.Default.HarborSnapshot));

    private HarborSnapshot Snapshot() => new()
    {
        Version = SchemaVersion,
        SavedAt = ToUnixMs(DateTime.UtcNow),
        SimSeconds = Math.Round(_simSeconds, 1),
        Vessels = _fleet.Select(v => new VesselRecord
        {
            Mmsi = v.Info.Mmsi,
            X = Math.Round(v.X, 5),
            Y = Math.Round(v.Y, 5),
            Sog = Math.Round(v.Sog, 2),
            Cog = Math.Round(v.Cog, 1),
            Hdg = Math.Round(v.Hdg, 1),
            Status = v.Status,
            Leg = v.Leg,
            LegClock = Math.Round(v.LegClock, 1),
            Track = v.Track.Select(Copy).ToList(),
        }).ToList(),
    };

    private static TrackPoint Copy(TrackPoint p) => new() { T = p.T, X = p.X, Y = p.Y, Sog = p.Sog, Cog = p.Cog };

    private bool TryRestore(HarborSnapshot snapshot)
    {
        if (snapshot.Version != SchemaVersion || snapshot.Vessels.Count != _fleet.Count)
        {
            return false;
        }

        var records = snapshot.Vessels.ToDictionary(r => r.Mmsi);
        if (_fleet.Any(v => !records.TryGetValue(v.Info.Mmsi, out var r) || r.Leg < 0 || r.Leg >= v.Plan.Length))
        {
            return false;
        }

        _simSeconds = snapshot.SimSeconds;
        foreach (var v in _fleet)
        {
            var r = records[v.Info.Mmsi];
            v.X = r.X;
            v.Y = r.Y;
            v.Sog = r.Sog;
            v.Cog = r.Cog;
            v.Hdg = r.Hdg;
            v.Status = r.Status;
            v.Leg = r.Leg;
            v.LegClock = r.LegClock;
            v.LastDistance = double.MaxValue;
            v.Track.Clear();
            v.Track.AddRange(r.Track.TakeLast(TrackLength).Select(Copy));
        }

        return true;
    }

    /// <summary>First run: put every vessel at the start of its plan, then run half an hour of traffic to build tracks.</summary>
    private void Seed()
    {
        _simSeconds = 0;
        foreach (var v in _fleet)
        {
            var first = v.Plan[0];
            var start = first.Kind == LegKind.Sail ? v.Plan[^1] : first;
            v.X = start.X;
            v.Y = start.Y;
            v.Leg = 0;
            v.LegClock = 0;
            v.LastDistance = double.MaxValue;
            v.Cog = first.Kind == LegKind.Sail ? Geo.Bearing(first.X - v.X, first.Y - v.Y) : first.Heading;
            v.Hdg = v.Cog;
            v.Sog = first.Kind == LegKind.Sail ? first.Speed : 0;
            v.Track.Clear();
        }

        // Back-date the warm-up fixes so the track history reads as the half hour before now.
        var startMs = ToUnixMs(DateTime.UtcNow) - (long)(WarmupSimSeconds / TimeCompression * 1000);
        for (var t = 0; t < WarmupSimSeconds; t += TimeCompression)
        {
            Advance(TimeCompression, startMs + (long)((t + TimeCompression) * 1000.0 / TimeCompression));
        }
    }

    /// <summary>Moves the harbour on by whole simulated seconds. Returns true if a track fix was recorded.</summary>
    private bool Advance(int simSeconds, long fixTimeMs)
    {
        var recorded = false;
        for (var i = 0; i < simSeconds; i++)
        {
            var before = Math.Floor(_simSeconds / FixEverySimSeconds);
            _simSeconds += 1;
            foreach (var v in _fleet)
            {
                Step(v, 1);
            }

            if (Math.Floor(_simSeconds / FixEverySimSeconds) > before)
            {
                recorded = true;
                foreach (var v in _fleet)
                {
                    v.Track.Add(new TrackPoint
                    {
                        T = fixTimeMs,
                        X = Math.Round(v.X, 5),
                        Y = Math.Round(v.Y, 5),
                        Sog = Math.Round(v.Sog, 2),
                        Cog = Math.Round(v.Cog, 1),
                    });
                    if (v.Track.Count > TrackLength)
                    {
                        v.Track.RemoveAt(0);
                    }
                }
            }
        }

        return recorded;
    }

    private void Step(SimVessel v, double dt)
    {
        var leg = v.Plan[v.Leg];
        var fromX = v.X;
        var fromY = v.Y;
        v.LegClock += dt;

        switch (leg.Kind)
        {
            case LegKind.Sail:
                Sail(v, leg, dt);
                return;

            case LegKind.Moor:
                v.Status = VesselStatus.Moored;
                v.X = leg.X;
                v.Y = leg.Y;
                v.Sog = 0;
                v.Hdg = leg.Heading;
                v.Cog = leg.Heading;
                break;

            case LegKind.Anchor:
            {
                // The ship swings on its cable as the tide turns, bow towards the anchor.
                v.Status = VesselStatus.Anchored;
                var swing = (v.Phase * 360) + (50 * Math.Sin((_simSeconds / 700) + (v.Phase * 6))) + (_simSeconds / 60);
                var radians = swing * Math.PI / 180;
                var cable = 0.035 * Math.Min(1, v.LegClock / 180);
                v.X = leg.X + (cable * Math.Sin(radians));
                v.Y = leg.Y + (cable * Math.Cos(radians));
                v.Hdg = Geo.Normalize(swing + 180);
                Drifted(v, fromX, fromY, dt, 0.4);
                break;
            }

            case LegKind.Drift:
                // Not under command: carried round by the tide, yawing slowly.
                v.Status = VesselStatus.Distress;
                v.X = leg.X + (0.35 * Math.Sin((_simSeconds / 900) + v.Phase));
                v.Y = leg.Y + (0.22 * Math.Sin((_simSeconds / 620) + (v.Phase * 2)));
                v.Hdg = Geo.Normalize((_simSeconds * 0.12) + (v.Phase * 57));
                Drifted(v, fromX, fromY, dt, 2.5);
                break;
        }

        if (v.LegClock >= leg.Seconds)
        {
            Next(v);
        }
    }

    private void Sail(SimVessel v, Leg leg, double dt)
    {
        v.Status = VesselStatus.Underway;
        var dx = leg.X - v.X;
        var dy = leg.Y - v.Y;
        var distance = Geo.Distance(dx, dy);
        var stopping = v.Plan[(v.Leg + 1) % v.Plan.Length].Kind != LegKind.Sail;

        // Arrived, or passed as close as this turn was going to get.
        var reach = stopping ? 0.02 : v.Reach;
        if (distance < reach || (distance < 0.3 && distance > v.LastDistance + 1e-6))
        {
            Next(v);
            return;
        }

        v.LastDistance = distance;

        var turn = Geo.Turn(v.Cog, Geo.Bearing(dx, dy));
        v.Cog = Geo.Normalize(v.Cog + Math.Clamp(turn, -v.TurnRate * dt, v.TurnRate * dt));

        var target = leg.Speed * (1 + (0.03 * Math.Sin((_simSeconds / 31) + (v.Phase * 9))));
        if (stopping && distance < 0.35)
        {
            target = Math.Max(1.2, leg.Speed * distance / 0.35);
        }

        v.Sog += Math.Clamp(target - v.Sog, -v.Acceleration * dt, v.Acceleration * dt);

        var radians = v.Cog * Math.PI / 180;
        var step = v.Sog / 3600 * dt;
        v.X += Math.Sin(radians) * step;
        v.Y += Math.Cos(radians) * step;

        // The bow never points exactly along the track: a little yaw and leeway.
        v.Hdg = Geo.Normalize(v.Cog + (2.5 * Math.Sin((_simSeconds / 47) + (v.Phase * 5))));
    }

    private static void Drifted(SimVessel v, double fromX, double fromY, double dt, double maxKnots)
    {
        var moved = Geo.Distance(v.X - fromX, v.Y - fromY);
        v.Sog = Math.Min(maxKnots, moved / dt * 3600);
        if (moved > 1e-7)
        {
            v.Cog = Geo.Bearing(v.X - fromX, v.Y - fromY);
        }
    }

    private static void Next(SimVessel v)
    {
        v.Leg = (v.Leg + 1) % v.Plan.Length;
        v.LegClock = 0;
        v.LastDistance = double.MaxValue;
    }

    private sealed class SimVessel
    {
        public SimVessel(FleetEntry entry)
        {
            Info = entry.Info;
            Plan = entry.Plan;
            Phase = entry.Info.Mmsi % 97 / 97.0;

            // Big ships turn and gather way slowly; small craft are nimble.
            (TurnRate, Acceleration, Reach) = entry.Info.Kind switch
            {
                VesselKind.Cargo or VesselKind.Tanker => (1.6, 0.04, 0.12),
                VesselKind.Ferry => (2.5, 0.08, 0.1),
                _ => (5.0, 0.25, 0.05),
            };
        }

        public VesselInfo Info { get; }

        public Leg[] Plan { get; }

        public double Phase { get; }

        /// <summary>Degrees per second.</summary>
        public double TurnRate { get; }

        /// <summary>Knots per second.</summary>
        public double Acceleration { get; }

        /// <summary>How close counts as rounding a waypoint, in nautical miles.</summary>
        public double Reach { get; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Sog { get; set; }

        public double Cog { get; set; }

        public double Hdg { get; set; }

        public VesselStatus Status { get; set; }

        public int Leg { get; set; }

        public double LegClock { get; set; }

        public double LastDistance { get; set; } = double.MaxValue;

        public List<TrackPoint> Track { get; } = [];
    }
}
