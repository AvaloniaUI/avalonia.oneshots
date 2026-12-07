using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace LinneaDental.Views;

public partial class PatientsView : UserControl
{
    public PatientsView()
    {
        InitializeComponent();
        List.Tapped += (_, _) => ShowProfile();
        List.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) ShowProfile();
        };
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // Open on the patient in focus rather than at the top of the register.
        // Stacked, the register scrolls with the page, and the page should open at its top with the search field.
        if (!Split.Stacked && List.SelectedItem is { } item) List.ScrollIntoView(item);
    }

    /// <summary>
    /// On a stacked layout the profile sits below the register, so choosing someone brings it into view.
    /// Side by side there is nothing to do: the profile is already next to the list.
    /// </summary>
    private void ShowProfile()
    {
        if (!Split.Stacked || List.SelectedItem is null) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (Profile.TranslatePoint(new Point(0, 0), Split) is { } top)
                Page.Offset = new Vector(0, top.Y);
        }, DispatcherPriority.Background);
    }

    private void OnBackToRegister(object? sender, RoutedEventArgs e)
    {
        // Return to the row that was chosen, with a little of the register above it.
        var y = 0.0;
        if (List.SelectedItem is { } item && List.ContainerFromItem(item) is { } row && row.TranslatePoint(new Point(0, 0), Split) is { } p)
            y = System.Math.Max(0, p.Y - 150);
        Page.Offset = new Vector(0, y);
        List.Focus();
    }
}
