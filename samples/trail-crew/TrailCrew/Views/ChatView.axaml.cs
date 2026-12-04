using System;
using Avalonia.Controls;
using Avalonia.Threading;
using TrailCrew.ViewModels;

namespace TrailCrew.Views;

public partial class ChatView : UserControl
{
    private ChatViewModel? _viewModel;

    public ChatView()
    {
        InitializeComponent();
    }

    // View-only behaviour: keep the newest message in sight.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
            _viewModel.MessagesChanged -= ScrollToNewest;
        _viewModel = DataContext as ChatViewModel;
        if (_viewModel is not null)
            _viewModel.MessagesChanged += ScrollToNewest;
    }

    private void ScrollToNewest() =>
        Dispatcher.UIThread.Post(() => Scroller.ScrollToEnd(), DispatcherPriority.Background);
}
