using System.Buffers.Binary;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Threading;
using Sonarada.Learning;
using static Sonarada.Views.Design;
namespace Sonarada.Views;

public partial class MainView
{
    private int caseIndex = -1, soundIndex;
    private bool caseQuiz, listening, heard, answeredSound;
    private void OpenCase(int i) { Go("Grammar cases"); caseIndex = i; Render(); }
    private void Grammar()
    {
        Heading("Grammar cases", "Explore the fourteen Estonian cases through one familiar word.", "KÄÄNDED");
        var select = new ComboBox { ItemsSource = Course.Cases.Select(c => c.Name + " · " + c.Native).ToArray(), SelectedIndex = caseIndex, PlaceholderText = "Choose a case", HorizontalAlignment = HorizontalAlignment.Stretch };
        select.SelectionChanged += (_, _) => { if (select.SelectedIndex >= 0) { caseIndex = select.SelectedIndex; caseQuiz = false; feedback = ""; Render(); } };
        var top = Stack(12, Eyebrow("CASE LESSON", Green), select);
        if (caseIndex >= 0)
        {
            var c = Course.Cases[caseIndex]; top.Children.Add(T(c.Name, 26, Ink, true));
            if (!caseQuiz)
            {
                top.Children.Add(T($"{c.Native}  ·  {c.Form}", 19, Green, true)); top.Children.Add(T(c.Meaning, 15, Muted));
                top.Children.Add(Rule()); top.Children.Add(Stack(4, T(c.Example, 17), T(c.Translation, 14, Muted)));
                top.Children.Add(ActionButton("Practise this case", () => { caseQuiz = true; feedback = ""; Render(); }, "arrow"));
            }
            else
            {
                top.Children.Add(T("What does the case express in this sentence?", 14, Muted)); top.Children.Add(T(c.Example, 19, Ink, true));
                foreach (var idx in new[] { caseIndex, (caseIndex + 3) % 14, (caseIndex + 8) % 14 }.OrderBy(i => (i * 7) % 13))
                    top.Children.Add(ActionButton(Course.Cases[idx].Meaning, () => { if (idx == caseIndex) { if (J.Cases.Add(c.Name)) J.Step(); Model.Save(); caseQuiz = false; feedback = "Õige! This case is marked as studied."; } else feedback = "Try again. Read the sentence and think about its meaning."; Render(); }, secondary: true));
            }
            if (feedback.Length > 0) top.Children.Add(T(feedback, 13, Green));
        }
        else top.Children.Add(T("Select a case for a worked example and a short exercise.", 14, Muted));
        var source = new FlatTreeDataGridSource<CaseForm>(Course.Cases).WithTextColumn("Case", c => c.Name).WithTextColumn("Form", c => c.Form).WithTextColumn("Meaning", c => c.Meaning);
        var table = new TreeDataGrid { Source = source, Height = 445, FontSize = 13, Background = Brush(White) };
        table.SelectionChanged += (_, _) =>
        {
            if (table.SelectedItem is not CaseForm selected) return;
            caseIndex = Array.IndexOf(Course.Cases, selected);
            caseQuiz = false;
            feedback = "";
            Dispatcher.UIThread.Post(() => { Render(); Scroller.ScrollToHome(); });
        };
        Page.Children.Add(Columns(Stack(12, Box(top), Box(Stack(9, T("Case table", 22, Ink, true), T("maja  ·  house  ·  singular", 13, Muted), table), White, 12)), Stack(12, Box(Stack(8, Eyebrow("REFERENCE", Green), T("Three core forms", 20, Ink, true), T("Learn the nominative, genitive and partitive with each noun. For maja all three look alike. For raamat they are raamat, raamatu and raamatut.", 14, Muted)), "#ECF0E4"), Box(Stack(6, Eyebrow("CASE MASTERY", Green), T($"{J.Cases.Count} of 14 studied", 21, Ink, true))))));
    }
    private static (double Duration, PlotPoint[] High, PlotPoint[] Low) Wave(string key)
    {
        using var input = AssetLoader.Open(new Uri($"avares://Sonarada/Assets/Audio/{key}.wav"));
        using var buffer = new MemoryStream(); input.CopyTo(buffer); var bytes = buffer.ToArray();
        int rate = 22050, offset = 12, length = 0;
        while (offset + 8 <= bytes.Length)
        {
            var tag = System.Text.Encoding.ASCII.GetString(bytes, offset, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 4)); offset += 8;
            if (tag == "fmt ") rate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 4));
            if (tag == "data") { length = Math.Min(size, bytes.Length - offset) / 2; break; }
            offset += size + (size & 1);
        }
        const int bins = 160; var hi = new PlotPoint[bins]; var lo = new PlotPoint[bins];
        for (int i = 0; i < bins; i++)
        {
            int high = 0, low = 0;
            for (int j = i * length / bins; j < (i + 1) * length / bins; j++)
            { int sample = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(offset + 2 * j)); high = Math.Max(high, sample); low = Math.Min(low, sample); }
            hi[i] = new(i.ToString(), high / 32768.0); lo[i] = new(i.ToString(), low / 32768.0);
        }
        return ((double)length / rate, hi, lo);
    }
    private void Pronunciation()
    {
        Heading("Pronunciation lab", "Listen closely, follow the waveform and practise the sounds of Estonian.", "HÄÄLDUS");
        var sound = Course.Sounds[soundIndex];
        var data = Wave(sound.Key); var range = Math.Max(.05, Math.Max(data.High.Max(x => x.Value), -data.Low.Min(x => x.Value)));
        var chart = new CartesianChart
        {
            Height = 105,
            Padding = new(0),
            Background = Brush("#E9EFE7"),
            ShowLegend = false,
            IsAnimationEnabled = false,
            IsTooltipEnabled = false,
            HorizontalAxis = new CategoryAxis { ShowAxisLine = false, ShowGridLines = false, ShowTickLines = false, ShowLabels = false },
            VerticalAxis = new NumericalAxis { Minimum = -range, Maximum = range, ShowAxisLine = false, ShowGridLines = false, ShowTickLines = false, ShowLabels = false }
        };
        foreach (var trace in new[] { data.High, data.Low }) chart.Series.Add(new AreaSeries { ItemsSource = trace, ValuePath = nameof(PlotPoint.Value), CategoryPath = nameof(PlotPoint.Label), Fill = Brush("#477968"), Stroke = Brush("#477968"), FillOpacity = 1, StrokeThickness = 1 });
        var cursor = new Border { Width = 2, Background = Brush("#A94F31"), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        var surface = new Panel { Background = Brush("#E9EFE7"), ClipToBounds = true }; surface.Children.Add(chart); surface.Children.Add(cursor);
        var time = T($"0.00 / {data.Duration:0.00} s", 11, Muted);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        void Play(double fraction, double speed)
        {
            timer.Stop(); heard = true; LocalJournal.Play(sound.Key, fraction, speed); var clock = Stopwatch.StartNew();
            void Tick(object? sender, EventArgs e)
            {
                if (!surface.IsLoaded) { timer.Stop(); return; }
                double pos = Math.Min(data.Duration, fraction * data.Duration + clock.Elapsed.TotalSeconds * speed);
                cursor.Margin = new Thickness(Math.Max(0, (surface.Bounds.Width - 2) * pos / data.Duration), 0, 0, 0);
                time.Text = $"{pos:0.00} / {data.Duration:0.00} s"; if (pos >= data.Duration) timer.Stop();
            }
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; timer.Tick += Tick; timer.Start();
        }
        surface.PointerPressed += (_, e) => Play(Math.Clamp(e.GetPosition(surface).X / Math.Max(1, surface.Bounds.Width), 0, .99), 1);
        var contents = Stack(12, Eyebrow(listening ? "LISTENING EXERCISE" : "SOUND STUDY", Green));
        if (listening)
        {
            contents.Children.Add(T("Which sound do you hear?", 25, Ink, true)); contents.Children.Add(T("Listen to the word, then choose its first vowel or initial loan consonant.", 13, Muted));
        }
        else { contents.Children.Add(T($"{sound.Letter}   ·   {sound.Word}", 34, Ink, true)); contents.Children.Add(T(sound.Meaning, 16, Muted)); }
        contents.Children.Add(surface); contents.Children.Add(Pair(T("Tap the waveform to listen from that point.", 11, Muted), time));
        contents.Children.Add(Flow(ActionButton("Play word", () => Play(0, 1), "play"), ActionButton("Play slowly", () => Play(0, .75), "speaker", secondary: true)));
        if (!listening) contents.Children.Add(ActionButton("Try a listening exercise", () => { LocalJournal.Stop(); soundIndex = Random.Shared.Next(Course.Sounds.Length); listening = true; heard = false; answeredSound = false; feedback = ""; Render(); }, "arrow", secondary: true));
        else
        {
            if (!answeredSound)
            {
                var options = new[] { soundIndex, (soundIndex + 1) % 11, (soundIndex + 4) % 11 }.OrderBy(i => (i * 5) % 11).Select(i => (Control)ActionButton(Course.Sounds[i].Letter, () =>
                {
                    if (!heard) feedback = "Play the word first.";
                    else if (i == soundIndex) { answeredSound = true; J.Sounds.Add(sound.Letter); J.Step(); Model.Save(); feedback = $"Õige! {sound.Word} means {sound.Meaning}."; }
                    else feedback = "Listen again and try another sound."; Render();
                }, secondary: true)).ToArray(); contents.Children.Add(Flow(options));
            }
            if (feedback.Length > 0) contents.Children.Add(T(feedback, 14, Green));
            if (answeredSound) contents.Children.Add(ActionButton("Next sound", () => { soundIndex = (soundIndex + Random.Shared.Next(1, 11)) % 11; answeredSound = false; heard = false; feedback = ""; Render(); }, "arrow"));
        }
        var side = Stack(10, Eyebrow("SOUND LIBRARY", Green), T("Vowels & loan sounds", 20, Ink, true),
            Flow(Course.Sounds.Select((s, i) => (Control)ActionButton(s.Letter, () => { LocalJournal.Stop(); soundIndex = i; listening = false; heard = false; feedback = ""; Render(); }, secondary: true)).ToArray()));
        if (!listening) side.Children.Add(T(sound.Note, 14, Muted));
        Page.Children.Add(Columns(Box(contents, White, 22), Box(side, "#ECF0E4")));
    }
}
