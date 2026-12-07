using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Sonarada.Learning;
using Sonarada.ViewModels;
using static Sonarada.Views.Design;

namespace Sonarada.Views;

public partial class MainView : UserControl
{
    private MainViewModel Model => (MainViewModel)DataContext!;
    private Journal J => Model.Journal;
    private string section = "Overview";
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");
    private static readonly (string Page, string Icon)[] Nav = [
        ("Overview","overview"),("Lessons","book"),("Vocabulary","words"),("Progress","chart"),
        ("Flashcards","cards"),("Sentence builder","tiles"),("Pronunciation","sound"),("Grammar cases","grammar")];
    private static readonly Lazy<Bitmap> Tallinn = new(() => new Bitmap(AssetLoader.Open(new Uri("avares://Sonarada/Assets/tallinn.jpg"))));
    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { if (DataContext is MainViewModel) Render(); };
    }
    private void Go(string page)
    {
        LocalJournal.Stop(); section = page; feedback = ""; caseIndex = -1; caseQuiz = false; heard = false; answeredSound = false; listening = false;
        if (page == "Flashcards") StartReview(null, false);
        if (page == "Sentence builder") StartSentence();
        Render(); Scroller.ScrollToHome();
    }
    private void Render()
    {
        Side.Child = Sidebar(); Bottom.Child = MobileNav();
        CompactBrand.Child = Pair(Brand(true), Click(Row(7, Icon("settings", 17, "#E3EBDB"), T(J.Name, 13, "#E3EBDB")), () => Go("Journal settings"), "Journal settings"));
        Page.Children.Clear();
        var crumb = section == "Lesson" ? Course.Lessons[lessonIndex].Title : section;
        var calendar = Row(7, Icon("calendar", 14, Muted), T(DateTime.Today.ToString("ddd, d MMM yyyy", English), 12, Muted));
        Page.Children.Add(Pair(Row(8, Icon("book", 15, Green), T("Study journal", 12, Muted), Icon("chevron", 10, Muted), T(crumb, 12, Ink)), new Border { Child = calendar, Classes = { "wideOnly" } }));
        switch (section)
        {
            case "Overview": Dashboard(); break;
            case "Progress": ProgressPage(); break;
            case "Lessons": LessonLibrary(); break;
            case "Lesson": LessonPage(); break;
            case "Vocabulary": Vocabulary(); break;
            case "Flashcards": Flashcards(); break;
            case "Sentence builder": SentencePage(); break;
            case "Pronunciation": Pronunciation(); break;
            case "Grammar cases": Grammar(); break;
            case "Journal settings": Settings(); break;
            case "Practice": Heading("Practice studio", "Choose a way to practise Estonian."); Page.Children.Add(PracticeCards()); break;
            default: Heading("Journal menu", "Learning tools and your profile."); Page.Children.Add(Stack(8, Nav.Select(n => (Control)MenuEntry(n.Page, n.Icon)).Append(MenuEntry("Journal settings", "settings")).ToArray())); break;
        }
    }
    private Control Brand(bool compact = false) => Row(10, Icon("star", compact ? 25 : 34, Gold),
        compact ? T("Sõnarada", 23, "#F7F1DE", true) : Stack(1, T("Sõnarada", 28, "#F7F1DE", true), T("Estonian study journal", 10, "#BCCBC0")));
    private Control Sidebar()
    {
        var grid = new Grid { RowDefinitions = new("Auto,*,Auto") };
        grid.Children.Add(new Border { Child = Brand(), Padding = new Thickness(18, 29, 10, 27) });
        var p = Stack(4);
        foreach (var (page, icon) in Nav)
        {
            if (page is "Overview" or "Flashcards" or "Grammar cases")
            {
                if (page != "Overview") p.Children.Add(new Border { Height = 12 });
                p.Children.Add(new Border { Child = Eyebrow(page == "Overview" ? "WORKSPACE" : page == "Flashcards" ? "PRACTICE" : "REFERENCE", "#9DB6A7"), Padding = new Thickness(13, 3, 0, 6) });
            }
            bool selected = page == section || page == "Lessons" && section == "Lesson";
            string color = selected ? "#FFF9E9" : "#D0DED2";
            var cell = Box(Row(12, Icon(icon, 17, color), T(page, 13, color, bold: selected)), selected ? "#365849" : Pine, 0, null, 5); cell.Padding = new(12, 10);
            p.Children.Add(Click(cell, () => Go(page), page));
        }
        var navScroller = new ScrollViewer { Content = p, Margin = new(10, 0), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(navScroller, 1); grid.Children.Add(navScroller);
        var avatar = Box(T(J.Name[..1].ToUpperInvariant(), 18, Pine, true), "#D7DFC3", 0, null, 30);
        avatar.Width = 34; avatar.Height = 34; ((TextBlock)avatar.Child!).HorizontalAlignment = HorizontalAlignment.Center;
        var profile = Stack(12, Rule("#406050"), Pair(Row(10, avatar, Stack(1, T(J.Name, 13, "#FBF9EB", bold: true), T(J.IsExample ? "Example journal" : "Personal journal", 10, "#BDCEC1"))), Icon("settings", 16, "#BCCEC0")));
        var foot = Click(new Border { Child = profile, Padding = new Thickness(17, 12, 17, 17) }, () => Go("Journal settings"), "Journal settings"); Grid.SetRow(foot, 2); grid.Children.Add(foot);
        return grid;
    }
    private Control MobileNav()
    {
        var p = new UniformGrid { Columns = 5 };
        foreach (var (label, page, icon) in new[] { ("Journal", "Overview", "overview"), ("Lessons", "Lessons", "book"), ("Practice", "Practice", "cards"), ("Words", "Vocabulary", "words"), ("More", "More", "more") })
        {
            bool selected = section == page || page == "Practice" && section is "Flashcards" or "Sentence builder" or "Pronunciation" || page == "Lessons" && section == "Lesson" || page == "More" && section is "Grammar cases" or "Journal settings" or "Progress";
            var color = selected ? Green : Muted; var t = T(label, 10, color, bold: selected); t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Click(Box(Stack(3, Icon(icon, 17, color), t), selected ? "#E8EEE3" : White, 5, null, 5), () => Go(page), label); b.MinHeight = 45; p.Children.Add(b);
        }
        return p;
    }
    private Control MenuEntry(string title, string icon) => Click(Box(Pair(Row(12, Icon(icon, 20, Green), T(title, 16, Ink, true)), Icon("chevron", 14, Muted))), () => Go(title), title);
    private void Heading(string title, string sub, string? eyebrow = null)
    {
        var heading = T(title, 36, Ink, true); heading.ClearValue(TextBlock.FontSizeProperty); heading.Classes.Add("welcome"); var stack = Stack(5);
        if (eyebrow != null) stack.Children.Add(Eyebrow(eyebrow, Green));
        stack.Children.Add(heading); stack.Children.Add(T(sub, 14, Muted)); Page.Children.Add(stack);
    }
    private void Dashboard()
    {
        Heading($"Tere, {J.Name}!", "Welcome back to your Estonian study journal.");
        Page.Children.Add(Feature());
        var practice = Stack(12, Pair(T("Practice studio", 25, Ink, true), T("Harjutused", 12, Muted)), PracticeCards());
        Page.Children.Add(Columns(Stack(19, practice, RetentionCard(), DailyWord(), MasteryCard()), Stack(15, RhythmCard(), GrammarNote(), MilestoneCard())));
    }
    private Control Feature()
    {
        var i = Math.Clamp(J.CurrentLesson, 0, Course.Lessons.Length - 1); var lesson = Course.Lessons[i];
        var start = J.Lessons.GetValueOrDefault(lesson.Title);
        var hero = new JournalGrid(true) { Background = Brush("#254D3E") };
        var art = new Image { Source = Tallinn.Value, Stretch = Stretch.UniformToFill, MaxHeight = 270, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        hero.Children.Add(art);
        var content = Stack(9, Row(8, Icon("book", 15, "#D7C490"), Eyebrow("FEATURED LESSON", "#E1D1A6")),
            T(lesson.Title, 32, "#FFF9E8", true), T(lesson.Native, 15, "#D1DDCC", true),
            T(lesson.Introduction, 13, "#DDE7D8"),
            Row(9, Chip(lesson.Level, "#456653", "#FAF5DC"), T("Conversation", 12, "#E6EADA"), T("·", 12, "#D9E0D0"), T("4 exercises", 12, "#E6EADA")),
            new Border { Height = 2 }, ActionButton(start is > 0 and < 4 ? "Continue lesson" : start >= 4 ? "Revisit lesson" : "Start lesson", () => OpenLesson(i), "arrow", true));
        content.VerticalAlignment = VerticalAlignment.Center;
        var copy = new Border { Classes = { "featureText" }, Background = Brush("#254D3E"), Child = content };
        hero.Children.Add(copy);
        return new Border { CornerRadius = new(10), ClipToBounds = true, Child = hero };
    }
    private Control PracticeCards()
    {
        var p = new UniformGrid { Classes = { "practice" }, ColumnSpacing = 10, RowSpacing = 8 };
        var specs = new[]{("Flashcards","cards","Spaced repetition","#E4EDD9","#486845", $"{J.Queue(null).Count()} to review"),
            ("Sentence builder","tiles","Word order","#E0EAF0","#466D80","Build a sentence"),
            ("Pronunciation","sound","Listening & vowels","#F4E7D6","#91683F","Train your ear")};
        foreach (var (title, icon, sub, tint, ink, cta) in specs)
        {
            var symbol = Box(Icon(icon, 22, ink), tint, 8, null, 8); symbol.HorizontalAlignment = HorizontalAlignment.Left;
            var card = Box(Stack(7, symbol, T(title, 17, Ink, true), T(sub, 11, Muted), Rule(), Pair(T(cta, 11, ink, bold: true), Icon("arrow", 13, ink))), White, 13);
            p.Children.Add(Click(card, () => Go(title), title));
        }
        return p;
    }
    private static Control DailyWord()
    {
        var words = Course.Words.Where(w => Course.AudioKeys.ContainsKey(w.Et)).ToArray();
        var word = words[DateOnly.FromDateTime(DateTime.Today).DayNumber % words.Length];
        return Box(Stack(8, Row(7, Icon("words", 16, Blue), Eyebrow("WORD OF THE DAY", Blue)),
            Pair(T(word.Et, 25, Ink, true), ListenButton(Course.AudioKeys[word.Et])), T(word.En, 14, Muted), T(word.Example + "   ·   " + word.Translation, 13, Ink)), "#EAF0F0", 16, "#D4DFDD");
    }
    private Control GrammarNote()
    {
        var c = Course.Cases[4];
        return Box(Stack(8, Row(7, Icon("leaf", 15, Green), Eyebrow("GRAMMAR NOTE", Green)), T("A sense of place", 20, Ink, true),
            T("The ending -s tells you where something is.", 13, Muted),
            T("maja  →  majas", 17, Green, true), T("house  →  in a house", 11, Muted), Link("Explore the inessive", () => OpenCase(4))), "#ECF0E4", 17, "#D5DFCB");
    }
}
