using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Windowsill.Models;
using Windowsill.Mvux;
using Windowsill.Presentation;
using Windowsill.Services;

namespace Windowsill.ViewModels;

/// <summary>
/// The bindable face of <see cref="MainModel"/>. It holds no logic of its own:
/// it mirrors the model's states into observable properties and turns commands into state updates.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly MainModel _model;
    private IReadOnlyList<string> _headlines = [];

    public MainViewModel(MainModel model)
    {
        _model = model;

        LightOptions =
        [
            new ChoiceViewModel("Low light", (int)IndoorLight.Low),
            new ChoiceViewModel("Bright indirect", (int)IndoorLight.BrightIndirect),
            new ChoiceViewModel("Sunny sill", (int)IndoorLight.SunnySill)
        ];

        WateredOptions =
        [
            new ChoiceViewModel("Today", (int)LastWatered.Today),
            new ChoiceViewModel("A few days ago", (int)LastWatered.FewDaysAgo),
            new ChoiceViewModel("About a week", (int)LastWatered.AboutAWeek),
            new ChoiceViewModel("Two weeks or more", (int)LastWatered.TwoWeeksPlus)
        ];

        SyncChoices(model.Profile.Value);

        model.Profile.Changed += SyncChoices;
        model.Briefing.Changed += briefing =>
        {
            if (briefing is not null)
                Apply(briefing);
        };
        model.HeadlineTick.Changed += _ => ShowHeadline();
        model.Weather.Changed += _ => UpdateStatus();
        model.IsLocating.Changed += _ => UpdateStatus();
        model.LocationDetected.Changed += _ => UpdateStatus();
        model.Matches.Changed += ApplyMatches;
    }

    public IReadOnlyList<ChoiceViewModel> LightOptions { get; }

    public IReadOnlyList<ChoiceViewModel> WateredOptions { get; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    [ObservableProperty]
    public partial bool HasBriefing { get; set; }

    [ObservableProperty]
    public partial string StatusNote { get; set; } = "";

    [ObservableProperty]
    public partial bool HasStatusNote { get; set; }

    [ObservableProperty]
    public partial string LocationName { get; set; } = "Locating";

    [ObservableProperty]
    public partial string LocationDetail { get; set; } = "";

    [ObservableProperty]
    public partial CareTier Tier { get; set; } = CareTier.RestEasy;

    [ObservableProperty]
    public partial string TierName { get; set; } = "";

    [ObservableProperty]
    public partial string SeasonLabel { get; set; } = "";

    [ObservableProperty]
    public partial string Headline { get; set; } = "";

    [ObservableProperty]
    public partial string WhyLine { get; set; } = "";

    [ObservableProperty]
    public partial SkyKind Sky { get; set; } = SkyKind.PartlyCloudy;

    [ObservableProperty]
    public partial string SkySummary { get; set; } = "";

    [ObservableProperty]
    public partial string DaylightSummary { get; set; } = "";

    [ObservableProperty]
    public partial string AirSummary { get; set; } = "";

    [ObservableProperty]
    public partial int MoistureLevel { get; set; } = 2;

    [ObservableProperty]
    public partial string SoilSummary { get; set; } = "";

    [ObservableProperty]
    public partial double PlantDroop { get; set; }

    [ObservableProperty]
    public partial double PlantMoisture { get; set; } = 0.6;

    [ObservableProperty]
    public partial bool ShowMist { get; set; }

    [ObservableProperty]
    public partial bool IsSummaryOpen { get; set; } = true;

    [ObservableProperty]
    public partial string SummaryCaption { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ChecklistItemViewModel> Checklist { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> SoilNotes { get; set; } = [];

    [ObservableProperty]
    public partial string HeroTip { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ReminderViewModel> Reminders { get; set; } = [];

    [ObservableProperty]
    public partial string AlertTitle { get; set; } = "";

    [ObservableProperty]
    public partial string AlertBody { get; set; } = "";

    [ObservableProperty]
    public partial bool IsAlertSwing { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ViewModelBase> WeekTiles { get; set; } = [];

    [ObservableProperty]
    public partial bool IsLocationOpen { get; set; }

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial string SearchHint { get; set; } = "";

    [ObservableProperty]
    public partial bool HasSearchHint { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PlaceChoiceViewModel> Matches { get; set; } = [];

    /// <summary>Kicks off the automatic location lookup and the headline rotation.</summary>
    public void Start() => _model.Start();

    partial void OnQueryChanged(string value) => _model.Query.Set(value);

    [RelayCommand]
    private void OpenLocation()
    {
        Query = "";
        Matches = [];
        IsLocationOpen = true;
    }

    [RelayCommand]
    private void CloseLocation() => IsLocationOpen = false;

    [RelayCommand]
    private void PickPlace(PlaceChoiceViewModel choice)
    {
        IsLocationOpen = false;
        _model.ChoosePlace(choice.Place);
    }

    [RelayCommand]
    private Task UseMyLocationAsync()
    {
        IsLocationOpen = false;
        return _model.LocateAsync();
    }

    [RelayCommand]
    private void SelectLight(ChoiceViewModel choice) => _model.SetLight((IndoorLight)choice.Value);

    [RelayCommand]
    private void SelectWatered(ChoiceViewModel choice) => _model.SetWatered((LastWatered)choice.Value);

    [RelayCommand]
    private void ToggleSummary() => IsSummaryOpen = !IsSummaryOpen;

    [RelayCommand]
    private void Shuffle() => _model.Reshuffle();

    private void SyncChoices(CareProfile profile)
    {
        foreach (var option in LightOptions)
            option.IsSelected = option.Value == (int)profile.Light;
        foreach (var option in WateredOptions)
            option.IsSelected = option.Value == (int)profile.Watered;
    }

    private void UpdateStatus()
    {
        var weather = _model.Weather.Current;
        IsLoading = _model.IsLocating.Value || weather.Status is FeedStatus.Loading or FeedStatus.None;

        if (weather is { Status: FeedStatus.Data, Value.IsLive: false })
            StatusNote = "The weather service can't be reached right now, so this is a typical week for the season.";
        else if (!_model.LocationDetected.Value)
            StatusNote = "Your location couldn't be found, so this is London. Use the location pill to search for your city.";
        else
            StatusNote = "";

        HasStatusNote = StatusNote.Length > 0;
    }

    private void Apply(CareBriefing briefing)
    {
        LocationName = briefing.Place.Name;
        LocationDetail = briefing.Place.Detail;

        Tier = briefing.Tier;
        TierName = CareEngine.TierName(briefing.Tier);
        SeasonLabel = briefing.SeasonLabel;
        WhyLine = briefing.WhyLine;

        Sky = briefing.Sky;
        SkySummary = briefing.SkySummary;
        DaylightSummary = briefing.DaylightSummary;
        AirSummary = briefing.AirSummary;

        MoistureLevel = briefing.MoistureLevel;
        SoilSummary = briefing.SoilSummary;
        PlantDroop = briefing.Droop;
        PlantMoisture = briefing.MoistureLevel / 3d;
        ShowMist = briefing.Tier == CareTier.MistOnly;

        _headlines = briefing.Headlines;
        ShowHeadline();

        var checklist = briefing.Checklist.Select(entry => new ChecklistItemViewModel(entry)).ToList();
        foreach (var item in checklist)
            item.PropertyChanged += (_, _) => UpdateSummaryCaption();
        Checklist = checklist;
        UpdateSummaryCaption();

        SoilNotes = briefing.SoilNotes;
        HeroTip = briefing.HeroTip;

        Reminders = briefing.Reminders.Select((reminder, i) => new ReminderViewModel(reminder, i)).ToList();

        AlertTitle = briefing.Alert.Title;
        AlertBody = briefing.Alert.Body;
        IsAlertSwing = briefing.Alert.IsSwing;

        var tiles = new List<ViewModelBase>();
        tiles.AddRange(briefing.Week.Select((plan, i) => new DayCardViewModel(plan, i)));
        tiles.Add(new TipTileViewModel(briefing.WeekTip));
        WeekTiles = tiles;

        HasBriefing = true;
    }

    private void ShowHeadline()
    {
        if (_headlines.Count > 0)
            Headline = _headlines[_model.HeadlineTick.Value % _headlines.Count];
    }

    private void UpdateSummaryCaption()
    {
        var done = Checklist.Count(item => item.IsDone);
        var essential = Checklist.Count(item => item.Necessity == Necessity.Essential);

        SummaryCaption = done > 0
            ? $"{done} of {Checklist.Count} done"
            : $"{Checklist.Count} things today · {essential} essential";
    }

    private void ApplyMatches(FeedSnapshot<PlaceList> snapshot)
    {
        var query = _model.Query.Value.Trim();
        IsSearching = snapshot.Status == FeedStatus.Loading && query.Length >= 2;

        if (snapshot.Status == FeedStatus.Data && snapshot.Value is { } list)
            Matches = list.Items.Select(place => new PlaceChoiceViewModel(place)).ToList();

        SearchHint = snapshot.Status switch
        {
            FeedStatus.Error => "Search isn't available right now. Try again in a moment.",
            FeedStatus.Data when query.Length >= 2 && Matches.Count == 0 => $"No places found for \"{query}\".",
            _ => ""
        };
        HasSearchHint = SearchHint.Length > 0;
    }
}
