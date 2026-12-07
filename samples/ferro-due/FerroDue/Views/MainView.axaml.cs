using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FerroDue.ViewModels;

namespace FerroDue.Views;

public partial class MainView : UserControl
{
    private static readonly IBrush Copper = Brush.Parse("#E5AD83"), Green = Brush.Parse("#A9C9A4"), Red = Brush.Parse("#F0A095");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch _clock = new();
    private MainViewModel Machine => (MainViewModel)DataContext!;
    private double _lastTick;
    private int _trace, _lastSample = -1, _wand = -1;
    private GroupHead? _pickHead;
    private TextBlock? _wandFeedback;
    private Button? _steamAction, _purgeAction, _backflush, _restart, _fault;
    private bool _loaded;
    private string _storageMessage = "";

    public MainView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => {
            double now = _clock.Elapsed.TotalSeconds;
            Machine.Tick(Math.Clamp(now - _lastTick, 0, 1));
            _lastTick = now;
            Refresh();
        };
        Loaded += async (_, _) => {
            if (DataContext is not MainViewModel) DataContext = new MainViewModel();
            if (!_loaded && TopLevel.GetTopLevel(this) is { } top)
            {
                _loaded = true;
                try { Machine.Restore(await RecipeStorage.Read(top)); }
                catch (Exception) { _storageMessage = "Saved recipes could not be loaded on this device."; }
            }
            Configure(Head1, Machine.Heads[0]); Configure(Head2, Machine.Heads[1]);
            NavConsole.Classes.Set("chosen", true);
            _clock.Start();
            _lastTick = _clock.Elapsed.TotalSeconds;
            _timer.Start();
            Refresh();
        };
        Unloaded += (_, _) => { _timer.Stop(); _clock.Stop(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && Overlay.IsVisible) { HideModal(); e.Handled = true; } };
        SizeChanged += (_, _) => { ModalScroll.MaxHeight = Math.Max(95, Bounds.Height - 145); };
    }

    private void Configure(ShotPanel panel, GroupHead head)
    {
        panel.Head = head;
        panel.Changed = Refresh;
        panel.SelectRecipe = ShowPicker;
        panel.ToggleShot = h => {
            if (h.Active) h.Stop();
            else if (h.Available)
            {
                var saved = Machine.Recipes.First(r => r.Id == h.Recipe.Id);
                if (saved != h.Recipe) h.Select(saved);
                h.Start(Machine.Automatic);
                _trace = h.Number - 1;
                _lastSample = -1;
            }
            Refresh();
        };
    }

    private void Refresh()
    {
        var m = Machine;
        Head1.Refresh(); Head2.Refresh();
        var head = m.Heads[_trace];
        LocalClock.Text = DateTime.Now.ToString("HH:mm:ss");
        SystemText.Text = $"Machine {m.Status.ToLowerInvariant()}";
        StateLamp.Fill = m.Faulted ? Red : m.Status == "Ready" ? Green : Copper;
        PumpReading.Text = $"{m.Pump:0.0} bar";
        SteamReading.Text = $"{m.SteamBoiler:0.0} °C";
        WaterReading.Text = $"{m.Water:0}%";
        AlertReading.Text = m.Alert ?? "Up to date";
        AlertReading.Foreground = m.Faulted ? Red : m.Alert == null ? Green : Copper;
        AutoMode.Classes.Set("chosen", m.Automatic); ManualMode.Classes.Set("chosen", !m.Automatic);
        BrewDial.Value = head.Pressure; BoilerDial.Value = head.Temperature;
        BrewDialValue.Text = head.Pressure.ToString("0.0"); BoilerDialValue.Text = head.Temperature.ToString("0.0");
        DialSource.Text = $"GROUP {head.Number:00}";
        Tank.Value = m.Water;
        TankLabel.Text = $"{m.Water:0}%   /   8 L";
        double steamBar = 1.32 + (m.SteamBoiler - 125.4) * .10;
        SteamPressure.Text = $"{steamBar:0.00} BAR";
        UpdateWand(0, WandState0, Wand0); UpdateWand(1, WandState1, Wand1);
        Trace1.Classes.Set("chosen", _trace == 0); Trace2.Classes.Set("chosen", _trace == 1);
        var sample = (int)(m.Clock * 2);
        if (_lastSample != sample && ConsolePage.IsVisible)
        {
            _lastSample = sample;
            var t = head.Trace[^1].Second;
            var points = head.Trace.Select(p => new TracePoint(p.Second - t, p.Pressure, p.Temperature)).ToArray();
            PressureLine.ItemsSource = points;
            TempLine.ItemsSource = points;
        }
        if (ServicePage.IsVisible)
        {
            ServiceAlert.Text = m.Alert ?? "All service checks clear.";
            if (_backflush != null) _backflush.IsEnabled = m.Idle;
            if (_restart != null) _restart.IsEnabled = (m.Faulted || m.Idle) && m.Water > 5;
            if (_fault != null) _fault.IsEnabled = !m.Faulted;
        }
        if (Overlay.IsVisible && _wand >= 0) RefreshWandDialog();
        if (Overlay.IsVisible && _pickHead is { Available: false }) HideModal();
    }

    private void UpdateWand(int i, TextBlock text, Button button)
    {
        var w = Machine.Wands[i];
        text.Text = Machine.Faulted ? "Fault · locked" : w.Busy ? $"{w.Phase} · {Math.Ceiling(w.Remaining):0} s" : Machine.Heads[i].State == HeadState.Warming ? "Warm-up" : "Ready to steam";
        text.Foreground = Machine.Faulted ? Red : w.Busy ? Copper : Green;
        button.IsEnabled = !Machine.Faulted && Machine.Heads[i].State != HeadState.Warming;
    }
    private void ModeClick(object? sender, RoutedEventArgs e) { Machine.Automatic = sender == AutoMode; Refresh(); }
    private void TraceClick(object? sender, RoutedEventArgs e) { _trace = sender == Trace1 ? 0 : 1; _lastSample = -1; Refresh(); }
    private void NavClick(object? sender, RoutedEventArgs e)
    {
        HideModal();
        ConsolePage.IsVisible = sender == NavConsole; RecipesPage.IsVisible = sender == NavRecipes; ServicePage.IsVisible = sender == NavService;
        foreach (var b in new[] { NavConsole, NavRecipes, NavService }) b.Classes.Set("chosen", sender == b);
        if (RecipesPage.IsVisible) ShowBook();
        if (ServicePage.IsVisible) ShowService();
        Scroller.Offset = default; Refresh();
    }
    private void Modal(string label, string title)
    {
        ModalContent.Children.Clear(); _pickHead = null; _wand = -1;
        ModalTitle.Text = title; ModalLabel.Text = label;
        Overlay.IsVisible = true; ModalScroll.Offset = default; Scroller.IsEnabled = false;
        NavConsole.IsEnabled = NavRecipes.IsEnabled = NavService.IsEnabled = false;
        CloseDialog.Focus();
    }
    private void HideModal()
    {
        Overlay.IsVisible = false; _pickHead = null; _wand = -1; Scroller.IsEnabled = true;
        NavConsole.IsEnabled = NavRecipes.IsEnabled = NavService.IsEnabled = true;
    }
    private void CloseClick(object? sender, RoutedEventArgs e) => HideModal();
    private static TextBlock Words(string text, double size = 14, string? style = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (style != null) block.Classes.Add(style);
        return block;
    }
    private static Button ActionButton(string label, Action action, bool primary = false)
    {
        var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (primary) button.Classes.Add("primary");
        button.Click += (_, _) => action();
        return button;
    }
    private static Border PanelRow(string title, string detail, Button action)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        var words = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Words(title, 17)); words.Children.Add(Words(detail, 12, "soft"));
        row.Children.Add(words); Grid.SetColumn(action, 1); row.Children.Add(action);
        var border = new Border { Padding = new Thickness(15, 12), Child = row }; border.Classes.Add("panel");
        return border;
    }
    private void ShowPicker(GroupHead head)
    {
        if (!head.Available)
        {
            var r = head.Recipe;
            Modal($"GROUP {head.Number:00}   /   {head.Phase.ToUpperInvariant()}", r.Name);
            ModalContent.Children.Add(Words(r.Summary, 18));
            ModalContent.Children.Add(Words($"Pre-infusion   {r.Infusion:0} s at {r.InfusionPressure:0.0} bar"));
            ModalContent.Children.Add(Words($"Brew boiler   {r.Temperature:0.0} °C"));
            ModalContent.Children.Add(Words("Recipe selection opens when this group is ready.", 13, "soft"));
            return;
        }
        Modal($"GROUP {head.Number:00}", "Select recipe"); _pickHead = head;
        foreach (var recipe in Machine.Recipes)
        {
            var r = recipe;
            var button = ActionButton(r.Id == head.Recipe.Id ? "Selected" : "Select", () => { head.Select(r); HideModal(); Refresh(); }, r.Id == head.Recipe.Id);
            ModalContent.Children.Add(PanelRow(r.Name, r.Summary, button));
        }
    }
    private void ShowBook()
    {
        RecipeList.Children.Clear();
        if (_storageMessage.Length > 0) RecipeList.Children.Add(Words(_storageMessage, 13, "copper"));
        foreach (var r in Machine.Recipes)
            RecipeList.Children.Add(PanelRow(r.Name, r.Summary + $"   ·   {r.Temperature:0.#} °C", ActionButton("Edit recipe", () => Editor(r, false))));
    }
    private void NewRecipe(object? sender, RoutedEventArgs e) => Editor(Machine.Recipes[0] with { Id = Guid.NewGuid().ToString("N"), Name = "Custom espresso" }, true);

    private void Editor(Recipe recipe, bool isNew)
    {
        Modal("RECIPE MEMORY", isNew ? "Create recipe" : "Edit recipe");
        ModalContent.Children.Add(Words("Drink name", 12, "soft"));
        var name = new TextBox { Text = recipe.Name, MaxLength = 30 };
        AutomationProperties.SetName(name, "Drink name");
        ModalContent.Children.Add(name);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), ColumnSpacing = 12, RowSpacing = 8 };
        ModalContent.Children.Add(grid);
        var inputs = new List<NumericUpDown>();
        void Field(string title, double value, int min, int max, decimal step)
        {
            var input = new NumericUpDown { Minimum = min, Maximum = max, Increment = step, Value = (decimal)value, FormatString = step < 1 ? "0.0" : "0", HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(input, title);
            var wrap = new StackPanel { Spacing = 4 };
            wrap.Children.Add(Words(title, 12, "soft")); wrap.Children.Add(input);
            Grid.SetColumn(wrap, inputs.Count % 2); Grid.SetRow(wrap, inputs.Count / 2); grid.Children.Add(wrap); inputs.Add(input);
        }
        Field("Dose (g)", recipe.Dose, 6, 30, .1m); Field("Target yield (g)", recipe.Yield, 8, 180, .5m);
        Field("Extraction (s)", recipe.Seconds, 10, 90, 1); Field("Brew boiler (°C)", recipe.Temperature, 85, 99, .1m);
        Field("Pre-infusion (s)", recipe.Infusion, 0, 12, 1); Field("Infusion (bar)", recipe.InfusionPressure, 1, 5, .1m);
        Field("Milk target (°C)", recipe.MilkTemperature, 45, 75, 1); Field("Steam time (s)", recipe.SteamSeconds, 3, 60, 1);
        var message = Words("", 13, "copper"); message.IsVisible = false; ModalContent.Children.Add(message);
        var save = new Button { Content = "Save recipe", HorizontalAlignment = HorizontalAlignment.Stretch };
        save.Classes.Add("primary"); ModalContent.Children.Add(save);
        save.Click += async (_, _) => {
            double V(int i) => (double)(inputs[i].Value ?? -1);
            var edited = new Recipe(recipe.Id, name.Text?.Trim() ?? "", V(0), V(1), V(2), V(4), V(5), V(3), V(6), V(7));
            if (!edited.Valid)
            {
                message.Text = "Enter a drink name and leave more than two seconds after pre-infusion."; message.IsVisible = true; return;
            }
            if (TopLevel.GetTopLevel(this) is not { } top) return;
            save.IsEnabled = false;
            try
            {
                var updated = Machine.Recipes.ToList();
                var index = updated.FindIndex(r => r.Id == edited.Id);
                if (index < 0) updated.Add(edited); else updated[index] = edited;
                var data = System.Text.Json.JsonSerializer.Serialize(updated, RecipeJson.Default.ListRecipe);
                await RecipeStorage.Write(top, data);
                Machine.Update(edited); _storageMessage = $"Saved {edited.Name} on this device."; ShowBook(); HideModal(); Refresh();
            }
            catch (Exception) { message.Text = "Device storage is unavailable. Try saving again."; message.IsVisible = true; save.IsEnabled = true; }
        };
    }
    private void OpenWand(object? sender, RoutedEventArgs e)
    {
        int i = sender == Wand0 ? 0 : 1;
        Modal("STEAM STATION", i == 0 ? "Left steam wand" : "Right steam wand"); _wand = i;
        var head = Machine.Heads[i]; var w = Machine.Wands[i];
        ModalContent.Children.Add(Words($"{head.Recipe.Name}  ·  Group {i + 1:00}", 17));
        ModalContent.Children.Add(Words($"Milk target {head.Recipe.MilkTemperature:0} °C  /  {head.Recipe.SteamSeconds:0} s steam cycle", 13, "soft"));
        _wandFeedback = Words("", 16, "copper"); ModalContent.Children.Add(_wandFeedback);
        _steamAction = ActionButton("Start steaming", () => { if (w.Busy) w.Stop(); else w.Start(head.Recipe, false); Refresh(); }, true);
        _purgeAction = ActionButton("Purge wand · 3 s", () => { w.Start(head.Recipe, true); Refresh(); });
        ModalContent.Children.Add(_steamAction); ModalContent.Children.Add(_purgeAction); RefreshWandDialog();
    }
    private void RefreshWandDialog()
    {
        var w = Machine.Wands[_wand];
        _wandFeedback!.Text = w.Busy ? $"{w.Phase}  ·  {Math.Ceiling(w.Remaining):0} s left" + (w.Phase == "Steaming" ? $"  ·  {w.Milk:0} °C milk" : "") : "Ready";
        _steamAction!.Content = w.Busy ? "Stop wand" : "Start steaming";
        _purgeAction!.IsEnabled = !w.Busy && !Machine.Faulted; _steamAction.IsEnabled = !Machine.Faulted;
    }
    private void ShowService()
    {
        ServiceList.Children.Clear();
        _backflush = ActionButton("Backflush", () => { Machine.Backflush(); Refresh(); });
        ServiceList.Children.Add(PanelRow("Group backflush", "Runs a 12-second cleaning cycle on both idle groups.", _backflush));
        ServiceList.Children.Add(PanelRow("Water reservoir", "Refill the 8 L supply tank.", ActionButton("Refill", () => { Machine.Refill(); Refresh(); })));
        _restart = ActionButton("Restart", () => { Machine.Restart(); Refresh(); });
        ServiceList.Children.Add(PanelRow("Boiler warm-up", "Restart the idle machine or recover after a sensor fault.", _restart));
        _fault = ActionButton("Test fault", () => { Machine.Trip(); Refresh(); });
        ServiceList.Children.Add(PanelRow("Pressure sensor test", "Simulate a sensor fault. Shots and steam stop immediately.", _fault));
    }
}
