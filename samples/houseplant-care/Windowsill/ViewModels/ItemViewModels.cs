using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Windowsill.Models;
using Windowsill.Services;

namespace Windowsill.ViewModels;

/// <summary>One option in a row of filter chips.</summary>
public partial class ChoiceViewModel(string label, int value) : ViewModelBase
{
    public string Label { get; } = label;

    public int Value { get; } = value;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public partial class ChecklistItemViewModel(ChecklistEntry entry) : ViewModelBase
{
    public string Text { get; } = entry.Text;

    public Necessity Necessity { get; } = entry.Necessity;

    public string NecessityLabel { get; } = entry.Necessity switch
    {
        Necessity.Essential => "Essential",
        Necessity.Helpful => "Helpful",
        _ => "Optional"
    };

    [ObservableProperty]
    public partial bool IsDone { get; set; }
}

/// <summary>A hanging tag in the reminders strip.</summary>
public sealed class ReminderViewModel(CareReminder reminder, int index) : ViewModelBase
{
    public ReminderKind Kind { get; } = reminder.Kind;

    public string Title { get; } = reminder.Title;

    public string When { get; } = reminder.When.ToUpperInvariant();

    public string Note { get; } = reminder.Note;

    // Three sway rhythms, dealt in turn, so neighbouring tags never move in step.
    public bool SwayA { get; } = index % 3 == 0;

    public bool SwayB { get; } = index % 3 == 1;

    public bool SwayC { get; } = index % 3 == 2;
}

/// <summary>One of the seven flippable day cards.</summary>
public partial class DayCardViewModel(DayPlan plan, int index) : ViewModelBase
{
    public string DayName { get; } = index == 0
        ? "Today"
        : plan.Weather.Date.ToString("ddd", CultureInfo.InvariantCulture);

    public string DateLabel { get; } = plan.Weather.Date.ToString("d MMM", CultureInfo.InvariantCulture);

    public SkyKind Sky { get; } = plan.Weather.Sky;

    public string Temperatures { get; } =
        $"{CareEngine.Degrees(plan.Weather.High)} / {CareEngine.Degrees(plan.Weather.Low)}";

    public CareTier Tier { get; } = plan.Tier;

    public string TierName { get; } = CareEngine.TierName(plan.Tier);

    public int MoistureLevel { get; } = plan.MoistureLevel;

    public string Note { get; } = plan.Note;

    public string LightLine { get; } = plan.LightLine;

    public bool IsToday { get; } = plan.IsToday;

    [ObservableProperty]
    public partial bool IsFlipped { get; set; }
}

/// <summary>The handwritten tip that fills the eighth tile of the week grid.</summary>
public sealed class TipTileViewModel(string tip) : ViewModelBase
{
    public string Tip { get; } = tip;
}

public sealed class PlaceChoiceViewModel(Place place) : ViewModelBase
{
    public Place Place { get; } = place;

    public string Name { get; } = place.Name;

    public string Detail { get; } = place.Detail;
}
