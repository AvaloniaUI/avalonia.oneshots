using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.ViewModels;

// ───────────────────────────── Screens ─────────────────────────────

/// <summary>One screen of the patient-facing presentation.</summary>
public abstract partial class ConsultationScreen : ObservableObject
{
    [ObservableProperty] private bool _isCurrent;

    protected ConsultationScreen(string label)
    {
        Label = label;
    }

    /// <summary>Short name shown when a progress dot is hovered.</summary>
    public string Label { get; }
}

public sealed class WelcomeScreen : ConsultationScreen
{
    public WelcomeScreen() : base("Welcome") { }
    public string Greeting { get; init; } = "";
    public string With { get; init; } = "";
    public string Date { get; init; } = "";
    public string Intro { get; init; } = "";
    public int Seed { get; init; }
    public int Presentation { get; init; }
    public int Age { get; init; }
}

/// <summary>A condition in the legend, in everyday words.</summary>
public sealed record LegendLine(Condition Condition, string Text);

public sealed class TeethScreen : ConsultationScreen
{
    public TeethScreen(AppState state) : base("Your teeth today")
    {
        State = state;
    }

    public AppState State { get; }
    public string Summary { get; init; } = "";
    public IReadOnlyList<LegendLine> Legend { get; init; } = Array.Empty<LegendLine>();
    public bool HasLegend => Legend.Count > 0;
    /// <summary>The teeth that have a screen of their own later in the presentation.</summary>
    public IReadOnlyList<int> Highlight { get; init; } = Array.Empty<int>();
    public bool HasHighlight => Highlight.Count > 0;
    public string HighlightNote { get; init; } = "";
}

public sealed class ToothScreen : ConsultationScreen
{
    public ToothScreen(AppState state, int fdi, string label) : base(label)
    {
        State = state;
        Tooth = fdi;
        Where = new[] { fdi };
    }

    public AppState State { get; }
    public int? Tooth { get; }
    public IReadOnlyList<int> Where { get; }
    public string Eyebrow { get; init; } = "";
    public string Title { get; init; } = "";
    public string Recorded { get; init; } = "";
    public string Discussed { get; init; } = "";
    public bool HasDiscussed => Discussed.Length > 0;
}

/// <summary>A step of the plan in everyday words. Completed steps carry a tick instead of a number.</summary>
public sealed record PlanStep(string Number, string Name, string Detail, string Cost, bool IsDone)
{
    public bool IsToCome => !IsDone;
}

public sealed class PlanScreen : ConsultationScreen
{
    public PlanScreen() : base("Your plan") { }
    public string Intro { get; init; } = "";
    public IReadOnlyList<PlanStep> Steps { get; init; } = Array.Empty<PlanStep>();
    public bool HasSteps => Steps.Count > 0;
    public string Total { get; init; } = "";
    public bool HasTotal => Total.Length > 0;
    public string Earlier { get; init; } = "";
    public bool HasEarlier => Earlier.Length > 0;
}

public sealed record ProgressFact(string Figure, string Label);

public sealed record ProgressLine(string When, string What);

public sealed class ProgressScreen : ConsultationScreen
{
    public ProgressScreen() : base("Your progress") { }
    public string Intro { get; init; } = "";
    public IReadOnlyList<ProgressFact> Facts { get; init; } = Array.Empty<ProgressFact>();
    public IReadOnlyList<ProgressLine> Completed { get; init; } = Array.Empty<ProgressLine>();
    public bool HasCompleted => Completed.Count > 0;
    public string Next { get; init; } = "";
}

public sealed class CloseScreen : ConsultationScreen
{
    public CloseScreen() : base("Any questions?") { }
    public string Thanks { get; init; } = "";
    public string Practice { get; init; } = "";
}

// ───────────────────────────── The presentation ─────────────────────────────

/// <summary>
/// The patient-facing consultation: a short sequence of large, quiet screens built from the current patient's
/// records. The wording is descriptive only. It says what is recorded and what has been discussed, never what
/// ought to be done.
/// </summary>
public partial class ConsultationViewModel : ViewModelBase
{
    private const int MaxToothScreens = 6;

    [ObservableProperty] private IReadOnlyList<ConsultationScreen> _screens = Array.Empty<ConsultationScreen>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(PositionText), nameof(NextLabel), nameof(IsLast))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand))]
    private int _index;

    /// <summary>True while moving towards the start, so the screens slide the other way.</summary>
    [ObservableProperty] private bool _isReversed;

    public ConsultationViewModel(AppState state)
    {
        State = state;
        state.Changed += what =>
        {
            // Begin() rebuilds for whatever has been charted since; a different patient needs new screens straight away.
            if ((what & (Change.Patient | Change.Data)) != 0) Build(false);
        };
        Build(false);
    }

    public AppState State { get; }

    /// <summary>Raised when the presentation asks to be closed.</summary>
    public event Action? Closed;

    public ConsultationScreen? Current => Index >= 0 && Index < Screens.Count ? Screens[Index] : null;
    public bool IsLast => Index >= Screens.Count - 1;
    public string PositionText => Screens.Count == 0 ? "" : $"{Index + 1} of {Screens.Count}";
    public string NextLabel => IsLast ? "Finish" : "Next";

    /// <summary>Starts the presentation from its first screen for the current patient.</summary>
    public void Begin() => Build(false);

    public void Close() => Closed?.Invoke();

    partial void OnIndexChanged(int value) => MarkCurrent();

    private void MarkCurrent()
    {
        for (var i = 0; i < Screens.Count; i++) Screens[i].IsCurrent = i == Index;
    }

    /// <summary>Moves to a screen by position. Out-of-range positions are clamped.</summary>
    public void Show(int position)
    {
        if (Screens.Count == 0) return;
        position = Math.Clamp(position, 0, Screens.Count - 1);
        if (position == Index) return;
        IsReversed = position < Index;
        Index = position;
    }

    /// <summary>Forward by one screen without closing at the end; used for swipes.</summary>
    public void Advance() => Show(Index + 1);

    [RelayCommand]
    private void Next()
    {
        if (IsLast) Close();
        else Show(Index + 1);
    }

    private bool CanGoBack() => Index > 0;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Show(Index - 1);

    [RelayCommand]
    private void GoTo(ConsultationScreen? screen)
    {
        if (screen is null) return;
        for (var i = 0; i < Screens.Count; i++)
            if (ReferenceEquals(Screens[i], screen)) Show(i);
    }

    [RelayCommand]
    private void First() => Show(0);

    [RelayCommand]
    private void Last() => Show(Screens.Count - 1);

    [RelayCommand]
    private void Finish() => Close();

    // ───────────────────────────── Building the screens ─────────────────────────────

    private void Build(bool keepPlace)
    {
        var p = State.CurrentPatient;
        var pid = p.Id;
        var today = State.Today;
        var doctor = State.PractitionerOf(p.PractitionerId);
        var states = Teeth.All.ToDictionary(t => t, t => State.StateOf(pid, t));
        var procedures = State.ProceduresFor(pid).ToList();
        var pending = procedures.Where(x => x.Status != ProcedureStatus.Completed).ToList();
        var done = procedures.Where(x => x.Status == ProcedureStatus.Completed).OrderBy(x => x.Date ?? DateTime.MinValue).ToList();

        var chosen = ChooseTeeth(states, pending);
        var list = new List<ConsultationScreen>();

        // 1. Welcome
        list.Add(new WelcomeScreen
        {
            Greeting = "Hello, " + p.First,
            With = "With " + doctor.Name,
            Date = today.ToString("dddd d MMMM yyyy"),
            Intro = "Over the next few screens we will look at your teeth together: what is recorded today, what you and your dentist have talked about, and how things have gone so far.",
            Seed = p.PortraitSeed,
            Presentation = p.Presentation,
            Age = p.AgeOn(today)
        });

        // 2. Your teeth today
        list.Add(new TeethScreen(State)
        {
            Summary = Words.MouthSummary(states.Values.ToList()),
            Legend = Words.Legend(states.Values.ToList()),
            Highlight = chosen,
            HighlightNote = chosen.Count == 1
                ? "The tooth ringed in copper is the one we will look at more closely."
                : "The teeth ringed in copper are the ones we will look at more closely."
        });

        // 3. One screen for each selected tooth
        for (var i = 0; i < chosen.Count; i++)
        {
            var fdi = chosen[i];
            var friendly = Teeth.FriendlyName(fdi);
            var records = State.RecordsFor(pid, fdi).ToList();
            list.Add(new ToothScreen(State, fdi, Words.Capitalise(friendly))
            {
                Eyebrow = chosen.Count == 1 ? "A CLOSER LOOK" : $"A CLOSER LOOK · {i + 1} OF {chosen.Count}",
                Title = Words.Capitalise(friendly),
                Recorded = Words.Recorded(fdi, states[fdi], records),
                Discussed = Words.Discussed(pending.Where(x => x.Teeth.Contains(fdi)).OrderBy(x => x.Order).ToList(), today)
            });
        }

        // 4. Your plan
        list.Add(BuildPlan(pending, done, today));

        // 5. Progress
        list.Add(BuildProgress(p, done, today));

        // 6. Close
        list.Add(new CloseScreen
        {
            Thanks = $"Thank you for looking through this with us, {p.First}. Your dentist is glad to go over any part of it again.",
            Practice = "Linnea Dental Atelier"
        });

        var place = keepPlace ? Math.Clamp(Index, 0, list.Count - 1) : 0;
        IsReversed = false;
        Screens = list;
        if (Index != place) Index = place;
        else
        {
            // Same position, new screens: the bindings still need to hear about it.
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(PositionText));
            OnPropertyChanged(nameof(NextLabel));
            OnPropertyChanged(nameof(IsLast));
            BackCommand.NotifyCanExecuteChanged();
        }
        MarkCurrent();
    }

    /// <summary>
    /// The teeth worth a screen of their own: open findings first, then teeth with planned treatment,
    /// then notable existing work. At most six, in the order they will be shown.
    /// </summary>
    private static List<int> ChooseTeeth(Dictionary<int, ToothState> states, List<Procedure> pending)
    {
        var chosen = new List<int>();
        void Take(IEnumerable<int> teeth)
        {
            foreach (var t in teeth)
                if (chosen.Count < MaxToothScreens && Teeth.IsValid(t) && !chosen.Contains(t)) chosen.Add(t);
        }

        Take(Teeth.All.Where(t => states[t].HasSurface(Condition.Caries)));
        Take(Teeth.All.Where(t => states[t].Fracture));
        Take(Teeth.All.Where(t => states[t].Watch));
        Take(pending.OrderBy(x => x.Order).SelectMany(x => x.Teeth));
        Take(Teeth.All.Where(t => states[t].Implant));
        Take(Teeth.All.Where(t => states[t].Crown && !states[t].Implant));
        Take(Teeth.All.Where(t => states[t].RootCanal));
        Take(Teeth.All.Where(t => states[t].Veneer));
        if (chosen.Count < 2)
            Take(Teeth.All.Where(t => states[t].HasSurface(Condition.Composite) || states[t].HasSurface(Condition.Amalgam))
                .OrderByDescending(t => states[t].Surface.Count(s => s is not null)).Take(2 - chosen.Count));
        return chosen;
    }

    private static PlanScreen BuildPlan(List<Procedure> pending, List<Procedure> done, DateTime today)
    {
        const int doneShown = 2;
        var steps = new List<PlanStep>();
        foreach (var x in done.Skip(Math.Max(0, done.Count - doneShown)))
            steps.Add(Step(x, "", x.Date is { } d ? $"Done on {d:d MMMM yyyy}" : "Done", true));
        var n = 1;
        foreach (var x in pending.OrderBy(x => x.Status == ProcedureStatus.Scheduled ? 0 : 1).ThenBy(x => x.Date ?? DateTime.MaxValue).ThenBy(x => x.Order))
        {
            var when = x.Status == ProcedureStatus.Scheduled && x.Date is { } d
                ? (d.Date == today ? $"Booked for today at {d:HH:mm}" : $"Booked for {d:dddd d MMMM} at {d:HH:mm}")
                : "No date set yet";
            steps.Add(Step(x, (n++).ToString(), when, false));
        }

        var earlier = done.Count - Math.Min(done.Count, doneShown);
        var total = pending.Sum(x => x.Cost);
        return new PlanScreen
        {
            Intro = pending.Count == 0
                ? (done.Count == 0
                    ? "There is nothing on your plan at the moment. If anything is added after a visit, it will appear here."
                    : "Everything on your plan so far has been completed, and nothing further is listed at the moment.")
                : pending.Count == 1
                    ? "One step has been discussed with your dentist. It is shown here with its date, if one is booked, and its estimated cost."
                    : $"{Words.Capitalise(Words.Number(pending.Count))} steps have been discussed with your dentist. They are shown here in order, each with its date, if one is booked, and its estimated cost.",
            Steps = steps,
            Total = pending.Count == 0 ? "" : $"{total:N0} kr",
            Earlier = earlier <= 0 ? "" : earlier == 1 ? "One earlier step was completed before these." : $"{Words.Capitalise(Words.Number(earlier))} earlier steps were completed before these."
        };
    }

    private static PlanStep Step(Procedure x, string number, string when, bool isDone)
    {
        var where = x.Teeth.Count == 1 ? Words.Capitalise(Teeth.FriendlyName(x.Teeth[0])) : x.Teeth.Count > 1 ? $"{Words.Capitalise(Words.Number(x.Teeth.Count))} teeth" : "";
        return new PlanStep(number, Words.Everyday(x.Kind), where.Length > 0 ? where + " · " + when : when, $"{x.Cost:N0} kr", isDone);
    }

    private ProgressScreen BuildProgress(Patient p, List<Procedure> done, DateTime today)
    {
        var pid = p.Id;
        var exams = State.ExamsFor(pid).ToList();
        var days = new HashSet<DateTime>();
        foreach (var e in exams) days.Add(e.Date.Date);
        foreach (var x in done)
            if (x.Date is { } d) days.Add(d.Date);
        foreach (var a in State.AppointmentsFor(pid))
            if (a.Status == AppointmentStatus.Completed && a.Start.Date <= today) days.Add(a.Start.Date);

        var since = days.Count > 0 ? days.Min() : p.Since;
        if (p.Since < since) since = p.Since;
        var facts = new List<ProgressFact>
        {
            new(days.Count.ToString(), days.Count == 1 ? "visit recorded" : "visits recorded"),
            new(done.Count.ToString(), done.Count == 1 ? "step completed" : "steps completed"),
            new(since.ToString("yyyy"), "the year you first came to us")
        };

        var completed = done.OrderByDescending(x => x.Date ?? DateTime.MinValue).Take(5)
            .Select(x => new ProgressLine(x.Date is { } d ? d.ToString("MMMM yyyy") : "",
                Words.Everyday(x.Kind) + (x.Teeth.Count == 1 ? ", " + Teeth.FriendlyName(x.Teeth[0]) : x.Teeth.Count > 1 ? $", {Words.Number(x.Teeth.Count)} teeth" : "")))
            .ToList();

        var next = State.NextAppointment(pid);
        var nextText = next is null
            ? "No visit is booked at the moment."
            : $"Your next visit is {(next.Start.Date == today ? "today" : "on " + next.Start.ToString("dddd d MMMM"))} at {next.Start:HH:mm}, with {State.PractitionerOf(next.PractitionerId).Name}.";

        return new ProgressScreen
        {
            Intro = done.Count == 0
                ? "This is where completed steps are listed as time goes on. Nothing has been completed yet."
                : "Here is what has been completed so far, most recent first.",
            Facts = facts,
            Completed = completed,
            Next = nextText
        };
    }

    // ───────────────────────────── Everyday words ─────────────────────────────

    /// <summary>Plain-language wording for the consultation. Descriptive only: no advice, urgency or outlook.</summary>
    private static class Words
    {
        private static readonly string[] Numbers =
            { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

        public static string Number(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();

        public static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

        public static string Everyday(ProcedureKind k) => k switch
        {
            ProcedureKind.Examination => "A check-up",
            ProcedureKind.Hygiene => "A cleaning visit with the hygienist",
            ProcedureKind.CompositeFilling => "A tooth-coloured filling",
            ProcedureKind.Crown => "A crown, which is a cap that covers the tooth",
            ProcedureKind.RootCanalTreatment => "Root canal treatment, which is care for the inside of the tooth",
            ProcedureKind.Extraction => "Removing a tooth",
            ProcedureKind.ImplantPlacement => "An implant, which stands in for a missing tooth",
            ProcedureKind.FissureSealant => "A protective coating on the biting surface",
            ProcedureKind.Veneer => "A veneer, which is a thin facing on the front of the tooth",
            _ => "A whitening course"
        };

        public static string Friendly(Condition c) => c switch
        {
            Condition.Caries => "Area of decay",
            Condition.Composite => "Tooth-coloured filling",
            Condition.Amalgam => "Silver-coloured filling",
            Condition.Crown => "Crown",
            Condition.Implant => "Implant",
            Condition.Missing => "Tooth not present",
            Condition.RootCanal => "Root canal filling",
            Condition.Sealant => "Protective coating",
            Condition.Veneer => "Veneer",
            Condition.Fracture => "Crack or chip",
            _ => "Area we are watching"
        };

        private static bool Has(ToothState s, Condition c) => c switch
        {
            Condition.Missing => s.Missing,
            Condition.Implant => s.Implant,
            Condition.Crown => s.Crown && !s.Implant,
            Condition.RootCanal => s.RootCanal,
            Condition.Veneer => s.Veneer,
            Condition.Fracture => s.Fracture,
            Condition.Watch => s.Watch,
            _ => s.HasSurface(c)
        };

        /// <summary>The legend, limited to what this patient actually has.</summary>
        public static List<LegendLine> Legend(List<ToothState> states)
        {
            var order = new[]
            {
                Condition.Composite, Condition.Amalgam, Condition.Crown, Condition.Implant, Condition.RootCanal, Condition.Veneer,
                Condition.Sealant, Condition.Caries, Condition.Fracture, Condition.Watch, Condition.Missing
            };
            return order.Where(c => states.Any(s => Has(s, c))).Select(c => new LegendLine(c, Friendly(c))).ToList();
        }

        public static string MouthSummary(List<ToothState> states)
        {
            var own = states.Count(s => !s.Missing && !s.Implant);
            var implants = states.Count(s => s.Implant);
            var restored = states.Count(s => !s.Missing && !s.Implant &&
                                             (s.Crown || s.Veneer || s.RootCanal || s.HasSurface(Condition.Composite) || s.HasSurface(Condition.Amalgam) || s.HasSurface(Condition.Sealant)));
            var noted = states.Count(s => s.HasSurface(Condition.Caries) || s.Fracture || s.Watch);

            var parts = new List<string>
            {
                implants == 0
                    ? $"You have {own} of your own teeth."
                    : $"You have {own} of your own teeth and {Number(implants)} {(implants == 1 ? "implant" : "implants")}."
            };
            parts.Add(restored == 0
                ? "None of them has a filling or a crown."
                : restored == 1 ? "One of them has been restored." : $"{Capitalise(Number(restored))} of them have been restored.");
            parts.Add(noted == 0
                ? "No area is noted for discussion today."
                : noted == 1 ? "One area has been noted to talk through today." : $"{Capitalise(Number(noted))} areas have been noted to talk through today.");
            return string.Join(" ", parts);
        }

        private static string Surface(Surfaces s, int fdi) => s switch
        {
            Surfaces.Mesial => "the side nearest the front of the mouth",
            Surfaces.Distal => "the side nearest the back of the mouth",
            Surfaces.Occlusal => Teeth.IsAnterior(fdi) ? "the biting edge" : "the biting surface",
            Surfaces.Buccal => Teeth.IsAnterior(fdi) ? "the lip side" : "the cheek side",
            _ => Teeth.IsUpper(fdi) ? "the side facing the roof of the mouth" : "the tongue side"
        };

        private static string SurfaceList(Surfaces set, int fdi)
        {
            var names = Teeth.SurfaceOrder.Where(s => set.HasFlag(s)).Select(s => Surface(s, fdi)).ToList();
            return names.Count switch
            {
                0 => "the tooth",
                1 => names[0],
                5 => "every surface of the tooth",
                _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1]
            };
        }

        /// <summary>One or two short sentences saying what the chart holds for this tooth.</summary>
        public static string Recorded(int fdi, ToothState st, List<ToothRecord> records)
        {
            var parts = new List<string>();
            if (st.Missing)
            {
                parts.Add("This tooth is recorded as not present. The space is shown as an outline on the chart.");
            }
            else
            {
                if (st.Implant) parts.Add("An implant with a crown is recorded here. It stands in for a tooth that is no longer there.");
                else if (st.Crown) parts.Add("A crown is recorded on this tooth. A crown is a cap that covers the whole tooth.");
                if (st.RootCanal) parts.Add("A root canal filling is recorded, which means the inside of the tooth has been treated and sealed.");
                if (st.Veneer) parts.Add("A veneer, a thin facing, is recorded on the front of this tooth.");
                Add(Condition.Caries, "An area of decay is recorded on ");
                Add(Condition.Composite, "A tooth-coloured filling is recorded on ");
                Add(Condition.Amalgam, "A silver-coloured filling is recorded on ");
                Add(Condition.Sealant, "A protective coating is recorded on ");
                if (st.Fracture) parts.Add("A fine crack line is recorded on this tooth.");
                if (st.Watch) parts.Add("This tooth is marked as an area we are watching from visit to visit.");
                if (parts.Count == 0) parts.Add("Nothing is recorded on this tooth. It is shown as sound.");
            }

            var latest = records.Count > 0 ? records.Max(r => r.Date) : (DateTime?)null;
            if (latest is { } d) parts.Add($"The most recent note here is from {d:MMMM yyyy}.");
            return string.Join(" ", parts);

            void Add(Condition c, string lead)
            {
                var set = st.SurfacesWith(c);
                if (set != Surfaces.None) parts.Add(lead + SurfaceList(set, fdi) + ".");
            }
        }

        /// <summary>What has been talked about for this tooth, or an empty string when nothing is planned.</summary>
        public static string Discussed(List<Procedure> pending, DateTime today)
        {
            if (pending.Count == 0) return "";
            var parts = new List<string>();
            foreach (var x in pending)
            {
                var what = Everyday(x.Kind);
                what = char.ToLowerInvariant(what[0]) + what[1..];
                var sentence = $"You and your dentist have talked about {what}.";
                if (x.Status == ProcedureStatus.Scheduled && x.Date is { } d)
                    sentence += d.Date == today ? $" It is booked for today at {d:HH:mm}." : $" It is booked for {d:dddd d MMMM}.";
                else
                    sentence += " No date has been set for it yet.";
                parts.Add(sentence);
            }
            parts.Add("On the illustration, the copper outline shows what was talked about.");
            return string.Join(" ", parts);
        }
    }
}
