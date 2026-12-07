using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace FerroDue.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    public List<Recipe> Recipes { get; private set; } = Recipe.Factory();
    public GroupHead[] Heads { get; }
    public SteamWand[] Wands { get; } = [new(), new()];
    public bool Automatic { get; set; } = true;
    public double Water { get; private set; } = 78.5;
    public double Clock { get; private set; }
    public int FlushesDue { get; private set; } = 1;
    public bool Faulted => Heads[0].State == HeadState.Fault;
    public double Pump => Heads.Max(h => h.Pressure) + (Heads.Any(h => h.Active || h.State == HeadState.Cleaning) ? .27 : 0);
    public double SteamBoiler => 125.4 + .25 * Math.Sin(Clock * .13) - Wands.Sum(w => w.Busy ? .8 : 0);
    public string Status => Faulted ? "Fault" : Heads.Any(h => h.State == HeadState.Warming) ? "Warm-up"
        : Heads.Any(h => h.Active) ? "Brewing" : Wands.Any(w => w.Busy) ? "Steaming"
        : Heads.Any(h => h.State == HeadState.Cleaning) ? "Cleaning" : "Ready";
    public string? Alert => Faulted ? (Water <= 5 ? "Low water · refill required" : "Pressure sensor fault")
        : Water < 22 ? "Water reserve low" : FlushesDue > 0 ? "Backflush due" : null;
    private int _lastSample;
    private bool _backflushing;

    public MainViewModel()
    {
        Heads = [new(1, Recipes[0]), new(2, Recipes[4])];
        // Prime both channels with the end of the previous service minute.
        for (int i = -120; i <= 0; i++)
        {
            double t = i * .5;
            if (i is -111 or -24) Heads[0].Start(true);
            if (i == -99) Heads[1].Start(true);
            foreach (var h in Heads) { h.Tick(.5, t); h.Sample(t); }
        }
        Heads[1].Select(Recipes[4]);
    }

    public void Tick(double dt)
    {
        Clock += dt;
        foreach (var h in Heads) h.Tick(dt, Clock);
        foreach (var w in Wands) w.Tick(dt);
        double use = Heads.Sum(h => h.Active ? .035 : h.State == HeadState.Cleaning ? .18 : 0)
            + Wands.Sum(w => w.Busy ? .045 : 0);
        Water = Math.Max(0, Water - dt * use);
        if (Water <= 5 && !Faulted) Trip();
        if (_backflushing && Heads.All(h => h.Available))
        {
            FlushesDue = 0;
            _backflushing = false;
        }
        int sample = (int)(Clock * 2);
        if (sample == _lastSample) return;
        _lastSample = sample;
        foreach (var h in Heads) h.Sample(Clock);
    }

    public void Trip()
    {
        _backflushing = false;
        foreach (var head in Heads) head.Fault();
        foreach (var wand in Wands) wand.Stop();
    }

    public void Restart()
    {
        if (Water <= 5) return;
        foreach (var head in Heads) head.Warm();
        foreach (var wand in Wands) wand.Stop();
        _backflushing = false;
    }

    public bool Idle => Heads.All(h => h.Available) && Wands.All(w => !w.Busy);
    public void Backflush()
    {
        if (!Idle) return;
        _backflushing = true;
        foreach (var head in Heads) head.Flush(12);
    }

    public void Refill() => Water = 100;

    public void Restore(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var saved = JsonSerializer.Deserialize(json, RecipeJson.Default.ListRecipe);
            if (saved is null || saved.Count > 200 || saved.Any(r => r is null || !r.Valid)) return;
            foreach (var r in saved) Update(r);
        }
        catch (JsonException) { }
    }

    public string Serialize() => JsonSerializer.Serialize(Recipes, RecipeJson.Default.ListRecipe);
    public void Update(Recipe recipe)
    {
        int i = Recipes.FindIndex(r => r.Id == recipe.Id);
        if (i < 0) Recipes.Add(recipe); else Recipes[i] = recipe;
        foreach (var h in Heads.Where(h => h.Available && h.Recipe.Id == recipe.Id)) h.Select(recipe);
    }
}

public sealed class SteamWand
{
    public string Phase { get; private set; } = "Ready";
    public double Remaining { get; private set; }
    public bool Busy => Remaining > 0;
    public double Milk { get; private set; }
    private double _target, _duration;
    public void Start(Recipe recipe, bool purge)
    {
        if (Busy) return;
        Phase = purge ? "Purging" : "Steaming";
        _duration = Remaining = purge ? 3 : recipe.SteamSeconds;
        Milk = 8;
        _target = recipe.MilkTemperature;
    }
    public void Stop() { Remaining = 0; Phase = "Ready"; }
    public void Tick(double dt)
    {
        if (!Busy) return;
        Remaining = Math.Max(0, Remaining - dt);
        Milk = 8 + (_target - 8) * (1 - Remaining / _duration);
        if (!Busy) Stop();
    }
}
