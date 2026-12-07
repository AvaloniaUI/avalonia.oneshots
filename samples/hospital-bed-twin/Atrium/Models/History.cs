using System;
using System.Collections.Generic;
using System.Linq;

namespace Atrium.Models;

/// <summary>
/// Six weeks of synthetic history, generated bed by bed so that every aggregate agrees with the beds:
/// a ward's hourly occupancy is the count of its beds that were mid-stay in that hour, and the patient
/// flows are the stays that ended. The live simulation keeps appending to the same series.
/// </summary>
public sealed class History
{
    public const int Days = 42;
    public DateTime Start { get; }
    public DateTime End { get; }
    public List<Episode> Episodes { get; } = new();
    public Dictionary<Bed, List<Episode>> ByBed { get; } = new();

    /// <summary>Per ward, per hour since Start: occupied beds, beds in turnover, beds out of use.</summary>
    public Dictionary<Ward, List<float>> Occupied { get; } = new();
    public Dictionary<Ward, List<float>> Turnover { get; } = new();
    public Dictionary<Ward, List<float>> OutOfUse { get; } = new();

    /// <summary>Completed stays per day (index from Start), for flows and admission/discharge counts.</summary>
    public List<List<Episode>> DischargesByDay { get; } = new();
    public List<List<Episode>> AdmissionsByDay { get; } = new();

    public int Hours => Occupied.Count == 0 ? 0 : Occupied.Values.First().Count;

    public History(DateTime end)
    {
        End = end;
        Start = end.Date.AddDays(-Days);
    }

    public void Add(Episode e)
    {
        Episodes.Add(e);
        if (!ByBed.TryGetValue(e.Bed, out var list)) ByBed[e.Bed] = list = new List<Episode>();
        list.Add(e);
    }

    public IReadOnlyList<Episode> For(Bed bed) => ByBed.TryGetValue(bed, out var l) ? l : Array.Empty<Episode>();

    /// <summary>Builds the hourly series and the daily lists from the episodes, up to <see cref="End"/>.</summary>
    public void Aggregate(Hospital h)
    {
        int hours = (int)Math.Floor((End - Start).TotalHours) + 1;
        foreach (var w in h.Wards)
        {
            Occupied[w] = new List<float>(new float[hours]);
            Turnover[w] = new List<float>(new float[hours]);
            OutOfUse[w] = new List<float>(new float[hours]);
        }
        int days = (int)Math.Ceiling((End - Start).TotalDays) + 1;
        for (int d = 0; d < days; d++) { DischargesByDay.Add(new()); AdmissionsByDay.Add(new()); }

        foreach (var e in Episodes)
        {
            var series = e.Kind switch
            {
                EpisodeKind.Stay => Occupied[e.Bed.Ward],
                EpisodeKind.Turnover => Turnover[e.Bed.Ward],
                _ => OutOfUse[e.Bed.Ward],
            };
            int h0 = Math.Max(0, (int)Math.Ceiling((e.Start - Start).TotalHours));
            var end = e.End > End ? End : e.End;
            int h1 = Math.Min(hours - 1, (int)Math.Floor((end - Start).TotalHours - 1e-9));
            for (int i = h0; i <= h1; i++) series[i] += 1;

            if (e.Kind == EpisodeKind.Stay)
            {
                if (e.Start >= Start)
                {
                    int ad = (int)(e.Start - Start).TotalDays;
                    if (ad >= 0 && ad < days) AdmissionsByDay[ad].Add(e);
                }
                if (e.End <= End && e.End >= Start)
                {
                    int dd = (int)(e.End - Start).TotalDays;
                    if (dd >= 0 && dd < days) DischargesByDay[dd].Add(e);
                }
            }
        }
    }

    int DayIndex(DateTime t) => (int)Math.Floor((t - Start).TotalDays);

    /// <summary>Records a completed stay from the live simulation so flows include today's activity.</summary>
    public void RecordDischarge(Episode e)
    {
        if (!ByBed.TryGetValue(e.Bed, out var list) || !list.Contains(e)) Add(e);
        int d = DayIndex(e.End);
        while (DischargesByDay.Count <= d) { DischargesByDay.Add(new()); AdmissionsByDay.Add(new()); }
        if (d >= 0) DischargesByDay[d].Add(e);
    }

    public void RecordAdmission(Episode e)
    {
        int d = DayIndex(e.Start);
        while (AdmissionsByDay.Count <= d) { DischargesByDay.Add(new()); AdmissionsByDay.Add(new()); }
        if (d >= 0) AdmissionsByDay[d].Add(e);
    }

    /// <summary>Appends one hourly sample per ward from the live bed states.</summary>
    public void AppendSample(Hospital h)
    {
        foreach (var w in h.Wards)
        {
            int occ = 0, turn = 0, out_ = 0;
            foreach (var b in w.Beds)
            {
                switch (b.Status)
                {
                    case BedStatus.Occupied: occ++; break;
                    case BedStatus.Cleaning: turn++; break;
                    case BedStatus.Maintenance:
                    case BedStatus.Unavailable: out_++; break;
                }
            }
            Occupied[w].Add(occ);
            Turnover[w].Add(turn);
            OutOfUse[w].Add(out_);
        }
    }

    public DateTime HourTime(int hourIndex) => Start.AddHours(hourIndex);

    // ------------------------------------------------------------------ generation

    static (double Median, double Spread, double Base) Profile(Bed b) => (b.Department.Code, b.Room.Kind) switch
    {
        ("SRU", RoomKind.RecoveryBay) => (0.22, 0.45, 0.72),
        ("SRU", _) => (2.0, 0.55, 0.84),
        ("AAU", _) => (0.9, 0.55, 0.86),
        ("ICU", _) => (3.6, 0.6, 0.88),
        ("HDU", _) => (2.6, 0.55, 0.86),
        ("MED", _) => (4.8, 0.6, 0.9),
        ("CAR", _) => (3.6, 0.55, 0.86),
        ("ORT", _) => (4.2, 0.5, 0.85),
        ("MAT", RoomKind.BirthSuite) => (0.45, 0.5, 0.6),
        ("MAT", _) => (1.8, 0.45, 0.78),
        ("PAE", _) => (2.0, 0.6, 0.74),
        _ => (3.0, 0.5, 0.82),
    };

    public static int PickSource(Rng r, Department d)
    {
        double x = r.NextDouble();
        return d.Code switch
        {
            "MAT" => x < 0.78 ? 3 : x < 0.92 ? 2 : 4,
            "SRU" => x < 0.72 ? 1 : x < 0.92 ? 0 : 4,
            "ORT" => x < 0.45 ? 1 : x < 0.85 ? 0 : x < 0.95 ? 2 : 4,
            "ICU" => x < 0.5 ? 0 : x < 0.82 ? 1 : 4,
            "HDU" => x < 0.45 ? 0 : x < 0.8 ? 1 : 4,
            "AAU" => x < 0.72 ? 0 : x < 0.96 ? 2 : 4,
            "PAE" => x < 0.58 ? 0 : x < 0.8 ? 2 : x < 0.95 ? 1 : 4,
            _ => x < 0.6 ? 0 : x < 0.85 ? 2 : x < 0.95 ? 1 : 4,
        };
    }

    public static int PickDestination(Rng r, Department d)
    {
        double x = r.NextDouble();
        return d.Code switch
        {
            "ORT" => x < 0.45 ? 0 : x < 0.65 ? 1 : x < 0.9 ? 2 : x < 0.97 ? 3 : 4,
            "MAT" or "PAE" => x < 0.9 ? 0 : x < 0.97 ? 1 : 4,
            "ICU" or "HDU" => x < 0.35 ? 0 : x < 0.55 ? 1 : x < 0.7 ? 2 : x < 0.85 ? 3 : 4,
            "MED" => x < 0.5 ? 0 : x < 0.75 ? 1 : x < 0.85 ? 2 : x < 0.96 ? 3 : 4,
            _ => x < 0.68 ? 0 : x < 0.85 ? 1 : x < 0.92 ? 2 : x < 0.97 ? 3 : 4,
        };
    }

    /// <summary>
    /// Generates the episodes for every bed. <paramref name="target"/> is the occupancy the scenario ends on;
    /// the last five days drift from each ward's normal level towards it, so the history leads into the scenario.
    /// </summary>
    public static History Generate(Hospital h, Scenario sc)
    {
        var hist = new History(sc.Start);
        var rng = new Rng((ulong)(0xA7F1 + sc.Seed * 7919));
        foreach (var bed in h.Beds)
        {
            var (median, spread, baseOcc) = Profile(bed);
            var t = hist.Start.AddDays(-rng.Range(2, 6));
            bool closedWard = sc.ClosedWard is not null && bed.Ward.Code == sc.ClosedWard;
            var closeAt = sc.Start.AddDays(-1.6);
            while (true)
            {
                if (closedWard && t >= closeAt)
                {
                    hist.Add(new Episode { Bed = bed, Kind = EpisodeKind.Closed, Start = t, End = sc.Start.AddDays(3) });
                    break;
                }
                if (t >= sc.Start) break;

                double occ = TargetAt(baseOcc, sc, t);
                // Idle gap before the next admission, sized so the long-run share of time occupied matches occ.
                double turnoverDays = 0.07;
                double gapMean = Math.Max(0.02, median * (1 - occ) / Math.Max(0.4, occ) - turnoverDays);
                double gap = rng.Exp(gapMean);
                var admit = t.AddDays(gap);
                // Most admissions happen in the day.
                if (admit.Hour < 7 && rng.Chance(0.7)) admit = admit.Date.AddHours(rng.Range(7.5, 11));
                if (admit < t) admit = t.AddMinutes(10);

                if (rng.Chance(0.012))
                {
                    var mEnd = admit.AddHours(rng.Range(5, 26));
                    hist.Add(new Episode { Bed = bed, Kind = EpisodeKind.Maintenance, Start = admit, End = mEnd });
                    t = mEnd;
                    continue;
                }
                if (closedWard && admit >= closeAt) { t = closeAt; continue; }
                if (admit >= sc.Start) { t = admit; break; }

                double stay = Math.Clamp(rng.LogNormal(median, spread), median * 0.2, median * 4);
                var discharge = admit.AddDays(stay);
                // Discharges cluster around late morning and afternoon.
                if (stay > 0.6 && rng.Chance(0.8))
                {
                    var day = discharge.Date;
                    var slot = day.AddHours(rng.Range(10, 17.5));
                    discharge = slot > admit.AddHours(6) ? slot : day.AddDays(1).AddHours(rng.Range(10, 17.5));
                }
                if (closedWard && discharge > closeAt) discharge = closeAt.AddHours(-rng.Range(1, 8));
                if (discharge <= admit) discharge = admit.AddHours(4);

                hist.Add(new Episode
                {
                    Bed = bed, Kind = EpisodeKind.Stay, Start = admit, End = discharge,
                    PatientId = Names.PatientId(rng), PatientName = Names.Person(rng),
                    Source = PickSource(rng, bed.Department), Destination = PickDestination(rng, bed.Department),
                });
                if (discharge >= sc.Start) break; // still in the bed when the scenario opens
                var ready = discharge.AddMinutes(rng.LogNormal(sc.HousekeepingMinutes + 25, 0.3));
                hist.Add(new Episode { Bed = bed, Kind = EpisodeKind.Turnover, Start = discharge, End = ready });
                t = ready;
            }
        }
        hist.Episodes.Sort((a, b) => a.Start.CompareTo(b.Start));
        return hist;
    }

    static double TargetAt(double baseOcc, Scenario sc, DateTime t)
    {
        double days = (t - sc.Start).TotalDays; // negative in the past
        double weekly = t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? -0.05 : 0.02;
        double wave = 0.035 * Math.Sin(2 * Math.PI * t.Ticks / TimeSpan.FromDays(16.5).Ticks);
        double occ = baseOcc + weekly + wave;
        if (days > -5)
        {
            double k = Math.Clamp((days + 5) / 5, 0, 1);
            occ = occ * (1 - k) + sc.TargetOccupancy * k;
        }
        return Math.Clamp(occ, 0.35, 0.995);
    }
}
