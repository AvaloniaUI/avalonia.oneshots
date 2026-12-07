using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Sonarada.Learning;
using static Sonarada.Views.Design;
namespace Sonarada.Views;

public partial class MainView
{
    private int lessonIndex, phraseIndex, reviewIndex, practiceIndex;
    private List<Word> review = [];
    private string? reviewCollection;
    private bool revealed, checkedOK, lessonFinished;
    private string feedback = "", collection = "All collections", search = "";
    private List<string> tiles = [];
    private readonly List<int> chosen = [];
    private void StartReview(string? group, bool navigate = true)
    {
        reviewCollection = group; review = J.Queue(group).Take(10).ToList(); reviewIndex = 0; revealed = false;
        if (navigate) { section = "Flashcards"; Render(); Scroller.ScrollToHome(); }
    }
    private void Flashcards()
    {
        Heading("Flashcards", reviewCollection ?? "Review due words and add new ones to your spaced-repetition schedule.", "SÕNAKAARDID");
        if (reviewIndex >= review.Count)
        {
            Page.Children.Add(Box(Stack(12, Icon("check", 33, Green), T(review.Count == 0 ? "All caught up" : "Review complete", 28, Ink, true),
                T(review.Count == 0 ? "Your next cards will appear when their review intervals are due." : $"You reviewed {review.Count} words. Their next review dates have been saved.", 14, Muted),
                J.Queue(reviewCollection).Any() ? ActionButton("Next review set", () => StartReview(reviewCollection), "arrow") : ActionButton("Explore vocabulary", () => Go("Vocabulary"), "arrow")))); return;
        }
        var w = review[reviewIndex]; var card = Stack(17, Pair(Eyebrow(w.Collection.ToUpperInvariant(), Green), T($"{reviewIndex + 1} / {review.Count}", 12, Muted)), Rule(), T(w.Et, 42, Ink, true));
        if (Course.AudioKeys.TryGetValue(w.Et, out var key)) card.Children.Add(ListenButton(key));
        if (revealed)
        {
            card.Children.Add(T(w.En, 23, Green, true)); card.Children.Add(Stack(4, T(w.Example, 16), T(w.Translation, 13, Muted)));
            card.Children.Add(Rule()); card.Children.Add(T("How well did you remember?", 13, Muted));
            card.Children.Add(Flow(ActionButton("Again · 10 min", () => Rate(false), secondary: true), ActionButton("Remembered", () => Rate(true), "check")));
        }
        else card.Children.Add(ActionButton("Reveal meaning", () => { revealed = true; Render(); }, "arrow"));
        Page.Children.Add(Columns(Box(card, White, 24), Stack(15, Box(Stack(9, Eyebrow("REVIEW METHOD", Green), T("Recall, then reveal", 21, Ink, true), T("Say the English meaning before turning the card. Remembered words return at increasing intervals.", 14, Muted))), RhythmCard())));
    }
    private void Rate(bool ok)
    {
        if (!revealed || reviewIndex >= review.Count) return;
        J.Rate(review[reviewIndex++], ok); revealed = false; Model.Save(); Render();
    }
    private static WrapPanel Flow(params Control[] controls)
    {
        var panel = new WrapPanel(); foreach (var c in controls) { c.Margin = new Thickness(0, 0, 7, 7); panel.Children.Add(c); }
        return panel;
    }
    private static Control ListenButton(string key) => ActionButton("Listen", () => LocalJournal.Play(key, 0, 1), "speaker", secondary: true);

    private void Vocabulary()
    {
        Heading("Vocabulary collections", "Explore everyday Estonian words and review a collection.", "SÕNAVARA");
        var groups = Course.Words.Select(w => w.Collection).Distinct().Prepend("All collections").ToArray();
        var picker = new ComboBox { ItemsSource = groups, SelectedItem = collection, HorizontalAlignment = HorizontalAlignment.Stretch };
        var input = new TextBox { PlaceholderText = "Search Estonian or English", Text = search };
        var rows = Stack(0); var summary = T("", 12, Muted);
        void Filter()
        {
            rows.Children.Clear();
            var words = Course.Words.Where(w => (collection == groups[0] || w.Collection == collection) && (w.Et.Contains(search, StringComparison.OrdinalIgnoreCase) || w.En.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();
            summary.Text = words.Count == 1 ? "1 word" : $"{words.Count} words";
            foreach (var w in words)
            {
                var label = Stack(4, T(w.Et, 19, Ink, true), T(w.En, 13, Muted)); Control right = Course.AudioKeys.TryGetValue(w.Et, out var key) ? ListenButton(key) : Chip(J.Cards.GetValueOrDefault(w.Et)?.Successes >= 3 ? "Mastered" : J.Cards.ContainsKey(w.Et) ? "Learning" : "New");
                var entry = Stack(6, Pair(label, right), T(w.Example + "   ·   " + w.Translation, 12, Muted));
                rows.Children.Add(new Border { Child = entry, Padding = new Thickness(0, 11) }); rows.Children.Add(Rule());
            }
            if (words.Count == 0) rows.Children.Add(T("No matching words. Try a different spelling or collection.", 13, Muted));
        }
        picker.SelectionChanged += (_, _) => { collection = picker.SelectedItem as string ?? groups[0]; Filter(); };
        input.TextChanged += (_, _) => { search = input.Text?.Trim() ?? ""; Filter(); }; Filter();
        var selection = Stack(8, T("Collection", 12, Muted), picker, input, ActionButton("Review collection", () => StartReview(collection == groups[0] ? null : collection), "cards"), summary, rows);
        Page.Children.Add(Columns(Box(selection), Stack(14, GrammarNote(), Box(Stack(9, Eyebrow("CHARACTER GUIDE", Green), T("õ  ä  ö  ü  š  ž", 22, Ink, true), Link("Hear the sounds", () => Go("Pronunciation")))))));
    }

    private void LessonLibrary()
    {
        Heading("Lesson library", "Work through everyday conversations, grammar and sounds at your own pace.", "ÕPPETUNNID");
        var lessons = Stack(10);
        for (int i = 0; i < Course.Lessons.Length; i++)
        {
            var n = i; var l = Course.Lessons[i]; int count = J.Lessons.GetValueOrDefault(l.Title);
            lessons.Children.Add(Click(Box(Pair(Stack(5, Row(9, Chip(l.Level), T(l.Collection, 11, Muted)), T(l.Title, 21, Ink, true), T(l.Native, 13, Muted)), Stack(7, Icon(count >= 4 ? "check" : "arrow", 18, Green), T($"{count} / 4", 11, Muted)))), () => OpenLesson(n), l.Title));
        }
        Page.Children.Add(Columns(lessons, Stack(12, MenuEntry("Grammar cases", "grammar"), MenuEntry("Pronunciation", "sound"), GrammarNote())));
    }
    private void OpenLesson(int i)
    {
        LocalJournal.Stop(); lessonIndex = i; J.CurrentLesson = i; Model.Save(); int done = J.Lessons.GetValueOrDefault(Course.Lessons[i].Title);
        phraseIndex = done >= 4 ? 0 : done; lessonFinished = false; section = "Lesson"; PrepareSentence(); Render(); Scroller.ScrollToHome();
    }
    private void StartSentence()
    {
        int count = Course.Lessons.Sum(l => l.Phrases.Length); practiceIndex %= count;
        lessonIndex = practiceIndex / 4; phraseIndex = practiceIndex % 4; PrepareSentence();
    }
    private Phrase CurrentPhrase => Course.Lessons[lessonIndex].Phrases[phraseIndex];
    private void PrepareSentence()
    {
        chosen.Clear(); feedback = ""; checkedOK = false;
        var phrase = CurrentPhrase.Et.Split(' '); tiles = phrase.OrderBy(_ => Random.Shared.Next()).ToList();
        if (tiles.SequenceEqual(phrase) && tiles.Count > 1) (tiles[0], tiles[1]) = (tiles[1], tiles[0]);
    }
    private void LessonPage()
    {
        var lesson = Course.Lessons[lessonIndex]; Heading(lesson.Title, lesson.Introduction, $"{lesson.Level}   /   {lesson.Native.ToUpperInvariant()}");
        if (lessonFinished)
        {
            Page.Children.Add(Box(Stack(12, Icon("check", 29, Green), T("Õppetund tehtud!", 28, Ink, true), T("Lesson complete. Your progress is saved.", 14, Muted),
                Flow(ActionButton("Lesson library", () => Go("Lessons")), ActionButton("Review these words", () => StartReview(lesson.Collection), "arrow", secondary: true))))); return;
        }
        SentenceWorkspace();
    }
    private void SentencePage()
    {
        Heading("Sentence builder", "Arrange the Estonian words to express the English sentence.", "LAUSEEHITUS"); SentenceWorkspace();
    }
    private void SentenceWorkspace()
    {
        var target = new WrapPanel { MinHeight = 50 }; var bank = new WrapPanel { MinHeight = 50 };
        var answer = Box(target, "#EDF1E8", 10, "#C6D3C0", 6);
        var prompt = CurrentPhrase;
        var help = T(feedback, 13, checkedOK ? Green : "#90603C"); var count = T($"Exercise {phraseIndex + 1} of 4", 12, Muted);
        var check = ActionButton(checkedOK ? (phraseIndex == 3 && section == "Lesson" ? "Finish lesson" : "Next sentence") : "Check answer", () =>
        {
            if (checkedOK)
            {
                if (section == "Lesson") { if (phraseIndex == 3) lessonFinished = true; else { phraseIndex++; PrepareSentence(); } }
                else { practiceIndex++; StartSentence(); }
                Render(); return;
            }
            if (chosen.Count != tiles.Count) { feedback = "Use all the words before checking your sentence."; help.Text = feedback; return; }
            var response = string.Join(" ", chosen.Select(id => tiles[id]));
            checkedOK = prompt.Alternative.Split('|', StringSplitOptions.RemoveEmptyEntries).Append(prompt.Et).Contains(response, StringComparer.OrdinalIgnoreCase);
            feedback = checkedOK ? "Õige!  ·  Correct." : $"Try again. {prompt.Hint}";
            if (checkedOK) { J.Step(); if (section == "Lesson") J.Lessons[Course.Lessons[lessonIndex].Title] = Math.Max(phraseIndex + 1, J.Lessons.GetValueOrDefault(Course.Lessons[lessonIndex].Title)); Model.Save(); }
            Render();
        }, checkedOK ? "arrow" : "check");
        void Move(int id, int at = -1)
        {
            if (checkedOK) return;
            chosen.Remove(id); if (at >= 0) chosen.Insert(Math.Min(at, chosen.Count), id);
            feedback = ""; help.Text = ""; DrawTiles();
        }
        void DrawTiles()
        {
            target.Children.Clear(); bank.Children.Clear();
            if (chosen.Count == 0) target.Children.Add(new Border { Child = T("Place words here", 14, Muted), Padding = new Thickness(6, 12), IsHitTestVisible = false });
            foreach (var id in chosen.Concat(Enumerable.Range(0, tiles.Count).Except(chosen)).ToArray())
            {
                var inAnswer = chosen.Contains(id);
                var b = new Button
                {
                    Content = tiles[id],
                    Margin = new Thickness(2),
                    Padding = new Thickness(12, 8),
                    MinHeight = 40,
                    Background = Brush(inAnswer ? "#DCE7D5" : White),
                    Foreground = Brush(Ink),
                    BorderBrush = Brush("#BECBB9"),
                    BorderThickness = new(1),
                    IsEnabled = !checkedOK
                };
                (inAnswer ? target : bank).Children.Add(b);
                b.Click += (_, _) => Move(id, inAnswer ? -1 : chosen.Count);
                Point origin = default; bool pressed = false, dragging = false;
                b.AddHandler(PointerPressedEvent, (_, e) => { if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return; pressed = true; dragging = false; origin = e.GetPosition(this); }, RoutingStrategies.Tunnel);
                b.AddHandler(PointerMovedEvent, (_, e) => { if (pressed && ((Vector)(e.GetPosition(this) - origin)).Length > 6) { dragging = true; b.Opacity = .55; } }, RoutingStrategies.Tunnel);
                b.AddHandler(PointerReleasedEvent, (_, e) =>
                {
                    if (!pressed) return; pressed = false; b.Opacity = 1; if (!dragging) return; dragging = false;
                    var pos = e.GetPosition(target);
                    e.Handled = true; e.Pointer.Capture(null);
                    if (new Rect(target.Bounds.Size).Contains(pos))
                    {
                        int at = 0;
                        foreach (var child in target.Children.OfType<Button>())
                        {
                            var bounds = child.Bounds;
                            if (pos.Y < bounds.Y || pos.Y <= bounds.Bottom && pos.X < bounds.Center.X) break;
                            if (child != b) at++;
                        }
                        Move(id, at);
                    }
                    else if (inAnswer && new Rect(bank.Bounds.Size).Contains(e.GetPosition(bank))) Move(id);
                }, RoutingStrategies.Tunnel);
            }
        }
        DrawTiles();
        var body = Stack(13, Pair(Eyebrow("TRANSLATE INTO ESTONIAN", Green), count), T(prompt.En, 25, Ink, true),
            T("Tap or drag the word tiles into order.", 13, Muted), answer, bank);
        body.Children.Add(help);
        body.Children.Add(check);
        var reference = Box(Stack(9, Eyebrow("LANGUAGE NOTE", Green), T("A closer look", 21, Ink, true), T(prompt.Hint, 14, Muted), Link("Case reference", () => Go("Grammar cases"))), "#ECF0E4");
        Page.Children.Add(Columns(Box(body, White, 22), Stack(14, reference, Box(Stack(8, Eyebrow("CONVERSATION", Green), T(Course.Lessons[lessonIndex].Native, 20, Ink, true), T(Course.Lessons[lessonIndex].Title, 13, Muted), Link("All lessons", () => Go("Lessons")))))));
    }
}
