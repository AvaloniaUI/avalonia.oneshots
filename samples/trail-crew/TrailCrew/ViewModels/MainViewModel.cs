using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

/// <summary>The shell: navigation, language, connection state, and the five sections.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IClubCloud _cloud;
    private ClubData? _data;

    public MainViewModel() : this(new SimulatedCloud())
    {
    }

    public MainViewModel(IClubCloud cloud)
    {
        _cloud = cloud;
        Runs = new RunsViewModel(cloud, Sync);
        Events = new EventsViewModel(cloud, Sync);
        Chat = new ChatViewModel(cloud, Sync);
        Duty = new DutyViewModel(cloud, Sync);
        Challenge = new ChallengeViewModel(cloud, Sync);

        LanguageIndex = Loc.Index;
        Loc.Changed += OnLanguageChanged;
        Sync.PropertyChanged += (_, _) => RaiseStatus();
        Chat.UnreadChanged += RaiseBadges;

        _ = StartAsync();
    }

    public SyncTracker Sync { get; } = new();
    public RunsViewModel Runs { get; }
    public EventsViewModel Events { get; }
    public ChatViewModel Chat { get; }
    public DutyViewModel Duty { get; }
    public ChallengeViewModel Challenge { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRuns), nameof(IsEvents), nameof(IsChat), nameof(IsDuty), nameof(IsChallenge))]
    public partial string Section { get; set; } = "runs";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive), nameof(IsSyncing), nameof(IsBusy))]
    public partial bool IsConnecting { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnglish), nameof(IsSpanish), nameof(IsFrench))]
    public partial int LanguageIndex { get; set; }

    public bool IsRuns => Section == "runs";
    public bool IsEvents => Section == "events";
    public bool IsChat => Section == "chat";
    public bool IsDuty => Section == "duty";
    public bool IsChallenge => Section == "challenge";

    public bool IsEnglish => LanguageIndex == 0;
    public bool IsSpanish => LanguageIndex == 1;
    public bool IsFrench => LanguageIndex == 2;

    public bool IsSyncing => !IsConnecting && Sync.Pending > 0;
    public bool IsLive => !IsConnecting && Sync.Pending == 0;
    public bool IsBusy => !IsLive;

    public string OnlineText => _data is null ? "" : Loc.F("OnlineFmt", _data.Online);

    public string MeName => _data?.Me.Name ?? "";
    public string MeInitials => _data?.Me.Initials ?? "";
    public IBrush MeBrush => Palette.Avatar(_data?.Me.ColorIndex ?? 0);

    public bool HasChatUnread => Chat.TotalUnread > 0;
    public string ChatUnreadText => Chat.TotalUnread.ToString();
    public bool HasDutyOpen => Duty.OpenCount > 0;
    public string DutyOpenText => Duty.OpenCount.ToString();

    [RelayCommand]
    private void Go(string section) => Section = section;

    [RelayCommand]
    private void SetLanguage(string index)
    {
        LanguageIndex = int.Parse(index);
        if (Application.Current is { } app)
            Loc.Apply(app, LanguageIndex);
    }

    partial void OnSectionChanged(string value) => Chat.IsActive = value == "chat";

    private async Task StartAsync()
    {
        _data = await _cloud.ConnectAsync();
        Runs.Load(_data);
        Events.Load(_data);
        Chat.Load(_data);
        Duty.Load(_data);
        Challenge.Load(_data);
        Chat.IsActive = IsChat;

        IsConnecting = false;
        RefreshAll();

        _cloud.Changed += OnCloudEvent;
        _ = _cloud.ListenAsync();
        _ = RunClockAsync();
    }

    /// <summary>Statuses and countdowns depend on the time of day, so re-evaluate them regularly.</summary>
    private async Task RunClockAsync()
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(20));
            Runs.Refresh();
            Events.Refresh();
        }
    }

    private void OnCloudEvent(CloudEvent cloudEvent)
    {
        switch (cloudEvent.Kind)
        {
            case CloudEventKind.RunChanged:
                Runs.OnRunChanged(cloudEvent.Id!);
                break;
            case CloudEventKind.EventChanged:
                Events.OnEventChanged(cloudEvent.Id!);
                break;
            case CloudEventKind.MessageAdded:
                Chat.OnMessageAdded(cloudEvent.Message!);
                break;
            case CloudEventKind.MessageUpdated:
                Chat.OnMessageUpdated(cloudEvent.Message!);
                break;
            case CloudEventKind.TypingChanged:
                Chat.OnTyping(cloudEvent.Id!, cloudEvent.MemberId);
                break;
            case CloudEventKind.PresenceChanged:
                OnPropertyChanged(nameof(OnlineText));
                break;
            case CloudEventKind.DutyChanged:
                Duty.Refresh();
                RaiseBadges();
                break;
            case CloudEventKind.ChallengeChanged:
                Challenge.Refresh();
                break;
        }
    }

    private void OnLanguageChanged()
    {
        Runs.Refresh();
        Events.Refresh();
        Chat.Refresh();
        Duty.Refresh();
        Challenge.Refresh();
        OnPropertyChanged(nameof(OnlineText));
    }

    private void RaiseStatus()
    {
        OnPropertyChanged(nameof(IsSyncing));
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(IsBusy));
    }

    private void RaiseBadges()
    {
        OnPropertyChanged(nameof(HasChatUnread));
        OnPropertyChanged(nameof(ChatUnreadText));
        OnPropertyChanged(nameof(HasDutyOpen));
        OnPropertyChanged(nameof(DutyOpenText));
    }
}
