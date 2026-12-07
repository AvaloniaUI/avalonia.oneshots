using System;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using FerroDue.ViewModels;

namespace FerroDue.Views;

public partial class ShotPanel : UserControl
{
    private static readonly IBrush Copper = Brush.Parse("#E6B18B"), Green = Brush.Parse("#AFCEA9"), Fault = Brush.Parse("#F4A89B"),
        Pale = Brush.Parse("#E7B18A"), Brown = Brush.Parse("#392F26"), Sage = Brush.Parse("#29382C"),
        Red = Brush.Parse("#462F2C"), Dark = Brush.Parse("#241F19"), CopperEdge = Brush.Parse("#7A5A42"), Edge = Brush.Parse("#41443B");
    public GroupHead? Head { get; set; }
    public Action<GroupHead>? SelectRecipe { get; set; }
    public Action<GroupHead>? ToggleShot { get; set; }
    public Action? Changed { get; set; }
    public ShotPanel() => InitializeComponent();
    public void Refresh()
    {
        if (Head is not { } h) return;
        HeadLabel.Text = $"GROUP {h.Number:00}";
        PhaseText.Text = h.Phase;
        var ink = h.State == HeadState.Fault ? Fault : h.Available ? Green : Copper;
        PhaseText.Foreground = Lamp.Fill = ink;
        PhasePill.Background = h.State == HeadState.Fault ? Red : h.Available ? Sage : Brown;
        Frame.BorderBrush = h.Active ? CopperEdge : Edge;
        RecipeName.Text = h.Recipe.Name;
        RecipeButton.IsEnabled = true;
        AutomationProperties.SetName(RecipeButton, $"{(h.Available ? "Select" : "View")} recipe for group {h.Number}");
        ElapsedText.Text = h.Elapsed.ToString("00.0");
        YieldText.Text = h.Delivered.ToString("0.0");
        TargetText.Text = $"of {h.Recipe.Yield:0.#} g target";
        RemainingText.Text = h.State == HeadState.Cleaning ? $"{h.ServiceRemaining:0} s flush left"
            : h.Active && h.Automatic ? $"{Math.Ceiling(h.Recipe.Seconds - h.Elapsed):0} s remaining"
            : $"{h.Recipe.Seconds:0} s target";
        Progress.Value = Math.Clamp(h.Elapsed / h.Recipe.Seconds, 0, 1);
        ShotLabel.Text = h.Active ? "Stop shot" : "Start shot";
        AutomationProperties.SetName(ShotButton, $"{ShotLabel.Text} on group {h.Number}");
        ShotButton.Classes.Set("primary", !h.Active);
        ShotButton.Classes.Set("stop", h.Active);
        ShotIcon.Kind = h.Active ? "stop" : "play";
        ShotIcon.Ink = h.Active ? Pale : Dark;
        ShotButton.IsEnabled = h.Active || h.Available;
        FlushButton.IsEnabled = h.Available;
    }
    private void Pick(object? sender, RoutedEventArgs e) { if (Head is { } h) SelectRecipe?.Invoke(h); }
    private void Shot(object? sender, RoutedEventArgs e) { if (Head is { } h) ToggleShot?.Invoke(h); }
    private void Flush(object? sender, RoutedEventArgs e) { Head?.Flush(5); Changed?.Invoke(); }
}
