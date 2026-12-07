using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Diagnostics.CodeAnalysis;

namespace Sonarada.Learning;

public sealed record Review(int Interval, DateTime Due, int Successes);
public sealed class Day
{
    public int Steps { get; set; }
    public int Reviews { get; set; }
    public int Recalled { get; set; }
}

public sealed class Journal
{
    public string Name { get; set; } = "Alex";
    public bool IsExample { get; set; } = true;
    public int Goal { get; set; } = 10;
    public Dictionary<string, Review> Cards { get; set; } = [];
    public Dictionary<string, Day> Activity { get; set; } = [];
    public Dictionary<string, int> Lessons { get; set; } = [];
    public HashSet<string> Cases { get; set; } = [];
    public HashSet<string> Sounds { get; set; } = [];
    public int CurrentLesson { get; set; }

    public static string DateKey(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public Day On(DateTime date) => Activity.GetValueOrDefault(DateKey(date)) ?? new();
    public int Streak()
    {
        var day = DateTime.Today;
        if (On(day).Steps == 0) day = day.AddDays(-1);
        int streak = 0;
        while (On(day).Steps > 0) { streak++; day = day.AddDays(-1); }
        return streak;
    }
    public static Journal Example()
    {
        var result = new Journal();
        int[] right = [5, 6, 5, 7, 7, 6, 8, 0, 7, 8, 9, 8, 9, 4];
        for (int i = 0; i < right.Length; i++)
            if (right[i] > 0) result.Activity[DateKey(DateTime.Today.AddDays(i - 13))] =
                new Day { Steps = i == 13 ? 6 : 11 + (i * 3) % 8, Reviews = i == 13 ? 5 : 10, Recalled = right[i] };
        for (int i = 0; i < 44; i++)
            result.Cards[Course.Words[i].Et] = new Review(i % 4 == 0 ? 2 : 8, DateTime.Today.AddDays(i % 4 == 0 ? -1 : 3), i % 4 == 0 ? 1 : 3);
        result.Lessons[Course.Lessons[0].Title] = 1;
        result.Cases.Add("Nominative"); result.Sounds.Add("a");
        return result;
    }
    public void Step()
    {
        var key = DateKey(DateTime.Today);
        if (!Activity.TryGetValue(key, out var day)) Activity[key] = day = new();
        day.Steps++;
    }
    public void Rate(Word word, bool recalled)
    {
        var old = Cards.GetValueOrDefault(word.Et);
        var days = recalled ? Math.Min(120, old is null || old.Interval == 0 ? 1 : old.Interval * 2 + 1) : 0;
        Cards[word.Et] = new Review(days, days == 0 ? DateTime.Now.AddMinutes(10) : DateTime.Today.AddDays(days), recalled ? (old?.Successes ?? 0) + 1 : 0);
        Step();
        var day = On(DateTime.Today); day.Reviews++;
        if (recalled) day.Recalled++;
    }
    public IEnumerable<Word> Queue(string? collection) =>
        Course.Words.Where(w => collection == null || w.Collection == collection)
            .Where(w => !Cards.TryGetValue(w.Et, out var r) || r.Due <= DateTime.Now)
            .OrderBy(w => Cards.TryGetValue(w.Et, out var r) ? r.Due : DateTime.MaxValue);
    public int Retention(DateTime until)
    {
        var days = Enumerable.Range(0, 7).Select(i => On(until.AddDays(-i))).ToArray();
        return (int)Math.Round(100.0 * days.Sum(d => d.Recalled) / Math.Max(1, days.Sum(d => d.Reviews)));
    }
}

public sealed class PlotPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PlotPoint))]
    public PlotPoint(string label, double value) { Label = label; Value = value; }
    public string Label { get; }
    public double Value { get; }
}
[JsonSerializable(typeof(Journal))]
internal partial class JournalJson : JsonSerializerContext { }

public static class LocalJournal
{
    public static Func<string?> Load { get; set; } = () => null;
    public static Action<string> Save { get; set; } = _ => { };
    public static Action<string, double, double> Play { get; set; } = (_, _, _) => { };
    public static Action Stop { get; set; } = () => { };
    public static Journal Open()
    {
        try { if (Load() is { Length: > 0 } data && JsonSerializer.Deserialize(data, JournalJson.Default.Journal) is { } journal) return journal; }
        catch (JsonException) { }
        return Journal.Example();
    }
    public static void Store(Journal state) => Save(JsonSerializer.Serialize(state, JournalJson.Default.Journal));
}
