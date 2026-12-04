using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FlightDispatch.ViewModels;

namespace FlightDispatch.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _viewModel;

    public MainView()
    {
        InitializeComponent();
        Header.SectionRequested += ScrollToSection;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as MainViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void ScrollToSection(int index)
    {
        Control target = index switch
        {
            1 => Turnaround,
            2 => Insights,
            3 => Sidebar.BulletinCard,
            _ => Hero
        };

        Scroller.Offset = new Vector(Scroller.Offset.X, index == 0 ? 0 : OffsetOf(target));
    }

    private double OffsetOf(Control target) =>
        (target.TranslatePoint(default, Page)?.Y ?? 0) + Page.Margin.Top - 18;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Side by side, the timeline is next to whatever picked the flight. Stacked, it can be
        // a screen or two away, so picking a flight has to bring it into view.
        if (e.PropertyName == nameof(MainViewModel.SelectedFlight)
            && _viewModel?.SelectedFlight is not null
            && Columns.IsStacked)
        {
            Dispatcher.UIThread.Post(RevealTimeline, DispatcherPriority.Loaded);
        }
    }

    private void RevealTimeline()
    {
        var top = OffsetOf(Turnaround);
        var current = Scroller.Offset.Y;

        // Leave the page alone when the top of the card is already on screen.
        if (top < current || top > current + Scroller.Viewport.Height * 0.5)
        {
            Scroller.Offset = new Vector(Scroller.Offset.X, top);
        }
    }
}
