using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Sonarada.Learning;
using static Sonarada.Views.Design;
namespace Sonarada.Views;

public partial class MainView
{
    private int historyDays = 7;
    private static CartesianChart Plot(PlotPoint[] points, bool bars, bool percentage)
    {
        var chart = new CartesianChart
        {
            Height = 137,
            ShowLegend = false,
            IsAnimationEnabled = false,
            Background = Brush(White),
            Padding = new Thickness(0),
            HorizontalAxis = new CategoryAxis { ShowAxisLine = false, ShowGridLines = false, ShowTickLines = false, LabelForeground = Brush(Muted), LabelFontSize = 10 },
            VerticalAxis = new NumericalAxis
            {
                Minimum = 0,
                Maximum = percentage ? 100 : Math.Max(5, Math.Ceiling(points.Max(p => p.Value) / 5) * 5),
                MajorStep = percentage ? 50 : 5,
                ShowGridLines = true,
                GridLineBrush = Brush("#DEE4D9"),
                ShowAxisLine = false,
                ShowTickLines = false,
                LabelForeground = Brush(Muted),
                LabelFontSize = 10
            }
        };
        if (bars) chart.Series.Add(new BarSeries { ItemsSource = points, ValuePath = nameof(PlotPoint.Value), CategoryPath = nameof(PlotPoint.Label), Fill = Brush("#688967"), BarCornerRadius = new(2) });
        else chart.Series.Add(new AreaSeries { ItemsSource = points, ValuePath = nameof(PlotPoint.Value), CategoryPath = nameof(PlotPoint.Label), Fill = Brush("#B6D0B6"), FillOpacity = .48, Stroke = Brush(Green), StrokeThickness = 2.5 });
        return chart;
    }
    private Control RetentionCard()
    {
        var points = Enumerable.Range(1 - historyDays, historyDays).Select(i =>
        {
            var day = DateTime.Today.AddDays(i); return new PlotPoint(day.ToString(historyDays == 7 ? "ddd" : "dd", English), J.Retention(day));
        }).ToArray();
        var toggle = Click(Chip(historyDays == 7 ? "7 days  ›" : "14 days  ›", "#EEF0E8", Muted), () => { historyDays = historyDays == 7 ? 14 : 7; Render(); }, "Change retention chart period");
        int retention = J.Retention(DateTime.Today);
        return Box(Stack(7, Pair(Row(7, Icon("chart", 17, Green), Eyebrow("VOCABULARY RETENTION", Green)), toggle),
            Row(9, T(retention + "%", 30, Ink, true), T("rolling recall rate", 12, Muted)), Plot(points, false, true)), White, 16);
    }
    private Control RhythmCard()
    {
        int steps = J.On(DateTime.Today).Steps; int streak = J.Streak();
        var ring = new ProgressDonutChart
        {
            Width = 65,
            Height = 65,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Value = Math.Min(steps, J.Goal),
            MaxValue = J.Goal,
            RingThickness = 5,
            TrackBrush = Brush("#E4E9D9"),
            ValueBrush = Brush("#65805A"),
            ShowPercentage = false,
            ShowLegend = false,
            ShowGlow = false,
            IsAnimationEnabled = false,
            IsValueAnimationEnabled = false
        };
        var ringGrid = new Panel { Width = 65, Height = 65 }; ringGrid.Children.Add(ring); ringGrid.Children.Add(Icon("sun", 25, Green));
        var weekdays = new UniformGrid { Columns = 7 };
        for (int i = -6; i <= 0; i++)
        {
            var date = DateTime.Today.AddDays(i); bool active = J.On(date).Steps > 0;
            var label = T(date.ToString("ddd", English)[..1], 10, Muted); label.HorizontalAlignment = HorizontalAlignment.Center;
            var circle = Box(active ? Icon("check", 12, White) : T("·", 12, Muted), active ? (i == 0 ? "#799264" : Green) : "#E9EBE2", 0, null, 20); circle.Width = 21; circle.Height = 21;
            weekdays.Children.Add(Stack(4, circle, label));
        }
        return Box(Stack(10, Row(8, Icon("sun", 16, Green), Eyebrow("STUDY RHYTHM", Green)),
            Pair(ringGrid, Stack(3, T($"{streak}-day streak", 21, Ink, true), T($"{steps} of {J.Goal} daily steps", 12, Muted)), true, 14),
            Rule(), weekdays), White, 16);
    }
    private void ProgressPage()
    {
        Heading("Your progress", "Review your study history, vocabulary mastery and milestones.", "EDUSAMMUD");
        var points = Enumerable.Range(-6, 7).Select(i => new PlotPoint(DateTime.Today.AddDays(i).ToString("ddd", English), J.On(DateTime.Today.AddDays(i)).Steps)).ToArray();
        Page.Children.Add(Columns(Stack(14, RetentionCard(), Box(Stack(9, T("Weekly activity", 21, Ink, true), T("Completed study steps per day", 12, Muted), Plot(points, true, false))), MasteryCard()),
            Stack(14, RhythmCard(), MilestoneCard())));
    }
    private Control MasteryCard()
    {
        var mastery = Stack(10, Eyebrow("VOCABULARY MASTERY", Green));
        foreach (var group in Course.Words.GroupBy(w => w.Collection))
        {
            int n = group.Count(w => J.Cards.GetValueOrDefault(w.Et)?.Successes >= 3);
            mastery.Children.Add(Stack(5, Pair(T(group.Key, 13), T($"{n} / {group.Count()}", 12, Muted)), new ProgressBar { Minimum = 0, Maximum = group.Count(), Value = n, Height = 4, Foreground = Brush(Green), Background = Brush("#E2E8DB") }));
        }
        return Box(mastery);
    }
    private Control MilestoneCard()
    {
        var milestones = Stack(12, Eyebrow("MILESTONES", Green));
        foreach (var (label, done) in new[] { ("First flashcard review", J.Cards.Count > 0), ("Seven-day study streak", LongestStreak() >= 7), ("Finish a conversation", J.Lessons.Values.Any(v => v >= 4)), ("Explore all fourteen cases", J.Cases.Count >= 14), ("Recognise nine vowels", Course.Sounds.Take(9).All(s => J.Sounds.Contains(s.Letter))) })
            milestones.Children.Add(Row(8, Icon(done ? "check" : "target", 15, done ? Green : Muted), T(label, 12, done ? Green : Muted)));
        return Box(milestones);
    }
    private int LongestStreak()
    {
        int best = 0, run = 0; DateTime previous = DateTime.MinValue;
        foreach (var k in J.Activity.Where(x => x.Value.Steps > 0).Select(x => x.Key).Order())
        { var day = DateTime.ParseExact(k, "yyyy-MM-dd", English); run = day == previous.AddDays(1) ? run + 1 : 1; best = Math.Max(best, run); previous = day; }
        return best;
    }
    private void Settings()
    {
        Heading("Your journal", "Choose a name and a daily goal for this browser.");
        var name = new TextBox { Text = J.Name, MaxLength = 28, PlaceholderText = "First name" }; var goal = new NumericUpDown { Minimum = 1, Maximum = 100, Increment = 1, Value = J.Goal, FormatString = "0" };
        var status = T("", 13, Green);
        Page.Children.Add(Box(Stack(12, T("Learner profile", 22, Ink, true), T("First name", 12, Muted), name, T("Daily study steps", 12, Muted), goal,
            ActionButton("Save profile", () => { if (string.IsNullOrWhiteSpace(name.Text)) { status.Text = "Enter your name."; return; } J.Name = name.Text.Trim(); J.Goal = (int)(goal.Value ?? 10); Model.Save(); Go("Overview"); }), status)));
        if (J.IsExample)
        {
            var fresh = new TextBox { PlaceholderText = "Your first name", MaxLength = 28 }; var note = T("", 12, Muted);
            Page.Children.Add(Box(Stack(9, T("Start a personal journal", 21, Ink, true), T("The example journal includes practice history. Begin with an empty journal to track your own learning.", 14, Muted), fresh,
                ActionButton("Start my journal", () => { if (string.IsNullOrWhiteSpace(fresh.Text)) { note.Text = "Enter a first name for your journal."; return; } Model.StartJournal(fresh.Text.Trim(), (int)(goal.Value ?? 10)); Go("Overview"); }, "arrow", secondary: true), note)));
        }
    }
}
