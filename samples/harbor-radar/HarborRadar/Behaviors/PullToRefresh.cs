using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace HarborRadar.Behaviors;

/// <summary>
/// Lets a <see cref="RefreshContainer"/> run a view model command when it is pulled down. The spinner
/// stays up until an asynchronous command has finished.
/// </summary>
public sealed class PullToRefresh
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<PullToRefresh, RefreshContainer, ICommand?>("Command");

    static PullToRefresh()
    {
        CommandProperty.Changed.AddClassHandler<RefreshContainer>(OnCommandChanged);
    }

    private PullToRefresh()
    {
    }

    public static ICommand? GetCommand(RefreshContainer container) => container.GetValue(CommandProperty);

    public static void SetCommand(RefreshContainer container, ICommand? value) =>
        container.SetValue(CommandProperty, value);

    private static void OnCommandChanged(RefreshContainer container, AvaloniaPropertyChangedEventArgs change)
    {
        container.RefreshRequested -= OnRefreshRequested;
        if (change.NewValue is ICommand)
        {
            container.RefreshRequested += OnRefreshRequested;
        }
    }

    private static async void OnRefreshRequested(object? sender, RefreshRequestedEventArgs e)
    {
        if (sender is not RefreshContainer container || GetCommand(container) is not { } command)
        {
            return;
        }

        // Holding the deferral keeps the refresh indicator spinning until the work is done.
        var deferral = e.GetDeferral();
        try
        {
            if (command is IAsyncRelayCommand asynchronous)
            {
                await asynchronous.ExecuteAsync(null);
            }
            else if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }
}
