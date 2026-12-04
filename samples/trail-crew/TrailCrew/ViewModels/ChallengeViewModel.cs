using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

/// <summary>The club-wide trail challenge: shared distance goal, leaderboard and trail passport.</summary>
public class ChallengeViewModel : ViewModelBase
{
    private const int LeaderRows = 8;

    private readonly IClubCloud _cloud;
    private readonly SyncTracker _sync;
    private ClubData? _data;

    public ChallengeViewModel(IClubCloud cloud, SyncTracker sync)
    {
        _cloud = cloud;
        _sync = sync;
    }

    public ObservableCollection<LeaderVm> Leaders { get; } = [];

    public ObservableCollection<TrailVm> Trails { get; } = [];

    public string Name => _data?.ChallengeName ?? "";

    private double ClubKm => _data?.Km.Values.Sum() ?? 0;
    private double MyKm => _data is null ? 0 : _data.Km[_data.Me.Id];

    public double ClubValue => ClubKm;
    public double GoalValue => _data?.GoalKm ?? 1;
    public string ClubKmText => Loc.Num(ClubKm, 0);
    public string GoalText => Loc.F("GoalFmt", Loc.Num(GoalValue, 0));
    public string PercentText => $"{Math.Min(100, Math.Round(ClubKm / GoalValue * 100))}%";

    public string MyKmText => $"{Loc.Num(MyKm)} km";

    public string MyRankText => _data is null
        ? ""
        : $"{_data.Km.Values.Count(km => km > MyKm) + 1} / {_data.Members.Count}";

    public string DaysLeftText => _data is null ? "" : Math.Max(0, (_data.SeasonEnd - DateTime.Today).Days).ToString();

    public string TrailsText => _data is null ? "" : $"{_data.Trails.Count(t => t.Logged)} / {_data.Trails.Count}";

    public void Load(ClubData data)
    {
        _data = data;
        foreach (var trail in data.Trails)
            Trails.Add(new TrailVm(trail, this));
        BuildLeaders();
        RefreshAll();
    }

    /// <summary>Called when distance changes and on a language switch.</summary>
    public void Refresh()
    {
        foreach (var trail in Trails) trail.RefreshAll();
        BuildLeaders();
        RefreshAll();
    }

    internal void SetLogged(TrailVm trail, bool logged) =>
        _ = _sync.Run(_cloud.SetTrailLoggedAsync(trail.Id, logged));

    private void BuildLeaders()
    {
        if (_data is null) return;
        Leaders.Clear();
        var ranked = _data.Members.OrderByDescending(m => _data.Km[m.Id]).ToList();
        var top = _data.Km[ranked[0].Id];
        for (var i = 0; i < ranked.Count; i++)
        {
            var member = ranked[i];
            var isMe = member.Id == _data.Me.Id;
            if (i < LeaderRows || isMe)
                Leaders.Add(new LeaderVm(i + 1, member, _data.Km[member.Id], top, isMe));
        }
    }
}

public sealed class LeaderVm
{
    public LeaderVm(int rank, Member member, double km, double top, bool isMe)
    {
        Rank = rank.ToString();
        Name = isMe ? $"{member.Name} ({Loc.T("You")})" : member.Name;
        Initials = member.Initials;
        AvatarBrush = Palette.Avatar(member.ColorIndex);
        KmText = $"{Loc.Num(km)} km";
        Km = km;
        Top = top;
        IsLeader = rank == 1;
        RowBackground = isMe ? Palette.TealSoft : Palette.Transparent;
        RankBrush = rank <= 3 ? Palette.Amber : Palette.Muted;
        BarBrush = isMe ? Palette.Teal : rank == 1 ? Palette.Amber : Palette.Muted;
    }

    public string Rank { get; }
    public string Name { get; }
    public string Initials { get; }
    public IBrush AvatarBrush { get; }
    public string KmText { get; }
    public double Km { get; }
    public double Top { get; }
    public bool IsLeader { get; }
    public IBrush RowBackground { get; }
    public IBrush RankBrush { get; }
    public IBrush BarBrush { get; }
}

public partial class TrailVm : ViewModelBase
{
    private readonly TrailSegment _trail;
    private readonly ChallengeViewModel _owner;

    public TrailVm(TrailSegment trail, ChallengeViewModel owner)
    {
        _trail = trail;
        _owner = owner;
    }

    public string Id => _trail.Id;
    public string Name => _trail.Name;
    public bool IsLogged => _trail.Logged;
    public string DistanceText => $"{Loc.Num(_trail.DistanceKm)} km";
    public string ElevationText => $"{_trail.ElevationM} m";
    public string DifficultyText => Loc.T("Diff" + _trail.Difficulty);
    public string ButtonText => Loc.T(_trail.Logged ? "Logged" : "LogIt");

    public IBrush DifficultyFg => _trail.Difficulty switch
    {
        TrailDifficulty.Rolling => Palette.Teal,
        TrailDifficulty.Steep => Palette.Amber,
        _ => Palette.Coral,
    };

    public IBrush DifficultyBg => _trail.Difficulty switch
    {
        TrailDifficulty.Rolling => Palette.TealSoft,
        TrailDifficulty.Steep => Palette.AmberSoft,
        _ => Palette.CoralSoft,
    };

    [RelayCommand]
    private void Toggle() => _owner.SetLogged(this, !_trail.Logged);
}
