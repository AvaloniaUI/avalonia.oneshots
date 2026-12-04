using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using HarborRadar.Controls;
using HarborRadar.Models;

namespace HarborRadar.ViewModels;

/// <summary>One line of the recent track: where the vessel was and what it was doing.</summary>
public sealed record TrackRow(string Time, string Bearing, string Range, string Speed, string Course);

/// <summary>A tracked vessel: a contact on the scope, a row in the list and the subject of the inspector.</summary>
public partial class VesselViewModel : ViewModelBase, IRadarContact
{
    private const int RecentRows = 8;
    private readonly List<TrackPoint> _track = [];

    public VesselViewModel(VesselInfo info)
    {
        Mmsi = info.Mmsi;
        Name = info.Name;
        KindText = info.Kind.ToString().ToUpperInvariant();
        DetailText = $"{KindText} · {info.LengthM.ToString(CultureInfo.InvariantCulture)} M";
        IdText = $"MMSI {info.Mmsi.ToString(CultureInfo.InvariantCulture)} · {info.CallSign}";
    }

    public int Mmsi { get; }

    public string Name { get; }

    public string KindText { get; }

    public string DetailText { get; }

    public string IdText { get; }

    public double X { get; private set; }

    public double Y { get; private set; }

    public double SpeedKn { get; private set; }

    public double CourseDeg { get; private set; }

    public double HeadingDeg { get; private set; }

    public double DistanceNm { get; private set; }

    public IReadOnlyList<TrackPoint> Track => _track;

    public ObservableCollection<TrackRow> RecentTrack { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsDistress), nameof(IsUnderway), nameof(IsAnchored), nameof(IsMoored))]
    public partial VesselStatus Status { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string SpeedText { get; set; } = "0.0";

    [ObservableProperty]
    public partial string CourseText { get; set; } = "000°";

    [ObservableProperty]
    public partial string HeadingText { get; set; } = "000°";

    [ObservableProperty]
    public partial string DistanceText { get; set; } = "0.00";

    [ObservableProperty]
    public partial string BearingText { get; set; } = "000°";

    public string StatusText => Format.Status(Status);

    public bool IsDistress => Status == VesselStatus.Distress;

    public bool IsUnderway => Status == VesselStatus.Underway;

    public bool IsAnchored => Status == VesselStatus.Anchored;

    public bool IsMoored => Status == VesselStatus.Moored;

    /// <summary>Takes a live position report.</summary>
    public void Apply(in VesselReport report)
    {
        Update(report.X, report.Y, report.Sog, report.Cog, report.Hdg, report.Status);
        if (report.Fix is { } fix)
        {
            AddFix(fix);
        }
    }

    /// <summary>Replaces everything with the backend's stored record, track included.</summary>
    public void Load(VesselRecord record)
    {
        Update(record.X, record.Y, record.Sog, record.Cog, record.Hdg, record.Status);
        _track.Clear();
        RecentTrack.Clear();
        foreach (var fix in record.Track)
        {
            AddFix(fix);
        }
    }

    private void Update(double x, double y, double sog, double cog, double hdg, VesselStatus status)
    {
        X = x;
        Y = y;
        SpeedKn = sog;
        CourseDeg = cog;
        HeadingDeg = hdg;
        DistanceNm = Geo.Distance(x, y);
        Status = status;

        SpeedText = Format.Knots(sog);
        CourseText = Format.Degrees(cog);
        HeadingText = Format.Degrees(hdg);
        DistanceText = Format.Miles(DistanceNm);
        BearingText = Format.Degrees(Geo.Bearing(x, y));
    }

    private void AddFix(TrackPoint fix)
    {
        _track.Add(fix);
        if (_track.Count > 30)
        {
            _track.RemoveAt(0);
        }

        RecentTrack.Insert(0, new TrackRow(
            Format.Clock(fix.T),
            Format.Degrees(Geo.Bearing(fix.X, fix.Y)),
            Format.Miles(Geo.Distance(fix.X, fix.Y)),
            Format.Knots(fix.Sog),
            Format.Degrees(fix.Cog)));
        if (RecentTrack.Count > RecentRows)
        {
            RecentTrack.RemoveAt(RecentTrack.Count - 1);
        }
    }
}
