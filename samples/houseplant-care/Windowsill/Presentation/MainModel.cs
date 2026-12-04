using System;
using System.Threading;
using System.Threading.Tasks;
using Windowsill.Models;
using Windowsill.Mvux;
using Windowsill.Services;

namespace Windowsill.Presentation;

/// <summary>
/// The model for the page: a handful of states the visitor can change, feeds that load
/// from the network, and one derived state (the briefing) recomputed whenever any of them moves.
/// </summary>
public sealed class MainModel
{
    private static readonly TimeSpan HeadlineInterval = TimeSpan.FromSeconds(7);

    private readonly IWeatherService _weather;
    private readonly Random _rng = new();
    private bool _started;

    public MainModel(IWeatherService weather)
    {
        _weather = weather;

        Deck = new State<EditorialDeck>(Editorial.Shuffle(_rng));
        Weather = new Feed<WeatherReport>(LoadWeatherAsync);
        Matches = new Feed<PlaceList>(SearchAsync);

        Place.Changed += place => { _ = Weather.RefreshAsync(); };
        Query.Changed += query => { _ = Matches.RefreshAsync(); };
        Weather.Changed += _ => Recompose();
        Profile.Changed += _ => Recompose();
        Deck.Changed += _ => Recompose();
    }

    /// <summary>Where the plants live. Null until the first lookup finishes.</summary>
    public State<Place?> Place { get; } = new(null);

    /// <summary>True when the place came from the automatic lookup rather than a search.</summary>
    public State<bool> IsAutoPlace { get; } = new(false);

    /// <summary>False when the automatic lookup failed and the default city is shown.</summary>
    public State<bool> LocationDetected { get; } = new(true);

    public State<bool> IsLocating { get; } = new(false);

    public State<CareProfile> Profile { get; } = new(new CareProfile(IndoorLight.BrightIndirect, LastWatered.AboutAWeek));

    public State<EditorialDeck> Deck { get; }

    public State<string> Query { get; } = new("");

    /// <summary>Ticks up on a timer; the view model uses it to pick the headline to show.</summary>
    public State<int> HeadlineTick { get; } = new(0);

    public Feed<WeatherReport> Weather { get; }

    public Feed<PlaceList> Matches { get; }

    public State<CareBriefing?> Briefing { get; } = new(null);

    public void Start()
    {
        if (_started)
            return;

        _started = true;
        _ = LocateAsync();
        _ = RotateHeadlinesAsync();
    }

    public async Task LocateAsync()
    {
        IsLocating.Set(true);
        var result = await _weather.LocateAsync(CancellationToken.None);
        IsLocating.Set(false);

        LocationDetected.Set(result.Detected);
        IsAutoPlace.Set(result.Detected);
        Show(result.Place);
    }

    public void ChoosePlace(Place place)
    {
        IsAutoPlace.Set(false);
        LocationDetected.Set(true);
        Show(place);
    }

    public void SetLight(IndoorLight light) => Profile.Update(p => p with { Light = light });

    public void SetWatered(LastWatered watered) => Profile.Update(p => p with { Watered = watered });

    /// <summary>Deals a new hand of headlines, checklists and tips.</summary>
    public void Reshuffle()
    {
        Deck.Set(Editorial.Shuffle(_rng));
        HeadlineTick.Set(0);
    }

    private void Show(Place place)
    {
        if (place == Place.Value)
            _ = Weather.RefreshAsync();
        else
            Place.Set(place);
    }

    private Task<WeatherReport> LoadWeatherAsync(CancellationToken ct) =>
        _weather.GetReportAsync(Place.Value ?? OpenMeteoWeatherService.DefaultPlace, ct);

    private async Task<PlaceList> SearchAsync(CancellationToken ct)
    {
        var query = Query.Value.Trim();
        if (query.Length < 2)
            return new PlaceList([]);

        // Wait for a pause in typing; a newer keystroke cancels this one.
        await Task.Delay(350, ct);
        return await _weather.SearchAsync(query, ct);
    }

    private void Recompose()
    {
        if (Weather.Current is { Status: FeedStatus.Data, Value: { } report })
            Briefing.Set(CareEngine.Compose(report, Profile.Value, Deck.Value));
    }

    private async Task RotateHeadlinesAsync()
    {
        while (true)
        {
            await Task.Delay(HeadlineInterval);
            HeadlineTick.Update(t => t + 1);
        }
    }
}
