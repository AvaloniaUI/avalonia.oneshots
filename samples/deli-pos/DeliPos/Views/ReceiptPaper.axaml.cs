using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeliPos.Models;

namespace DeliPos.Views;

/// <summary>A stored receipt, typeset as the paper slip. Lines become tappable when a command is supplied.</summary>
public partial class ReceiptPaper : UserControl
{
    public static readonly StyledProperty<ICommand?> LineCommandProperty =
        AvaloniaProperty.Register<ReceiptPaper, ICommand?>(nameof(LineCommand));
    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<ReceiptPaper, bool>(nameof(IsInteractive));

    public ReceiptPaper()
    {
        InitializeComponent();
    }

    // Handled here rather than through a Command binding: a Button whose Command binding has ever
    // failed to resolve stays disabled, and a printed slip has no command at all.
    private void OnLineClick(object? sender, RoutedEventArgs e)
    {
        if (!IsInteractive || sender is not Button { DataContext: ReceiptLine line }) return;
        if (LineCommand?.CanExecute(line) == true) LineCommand.Execute(line);
    }

    public ICommand? LineCommand { get => GetValue(LineCommandProperty); set => SetValue(LineCommandProperty, value); }
    public bool IsInteractive { get => GetValue(IsInteractiveProperty); set => SetValue(IsInteractiveProperty, value); }
}
