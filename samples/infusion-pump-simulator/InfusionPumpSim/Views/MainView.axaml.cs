using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using InfusionPumpSim.ViewModels;

namespace InfusionPumpSim.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Focus();
    }

    /// <summary>
    /// Keyboard access to the device. Keys a focused control has already used (Space on a button,
    /// arrows on a timeline) arrive here marked as handled and are left alone.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || DataContext is not MainViewModel vm) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta) ||
            e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            return;

        bool used = true;
        if (vm.HasAlarm && e.Key is Key.Enter or Key.Escape)
        {
            vm.AcknowledgeAlarmCommand.Execute(null);
        }
        else
        {
            string? pad = vm.SelectedScreen == 1 ? KeypadKey(e.Key) : null;
            if (pad != null)
            {
                vm.KeypadKeyCommand.Execute(pad);
            }
            else
            {
                switch (e.Key)
                {
                    case Key.Space: vm.ToggleRunCommand.Execute(null); break;
                    case Key.PageDown: vm.NextScreenCommand.Execute(null); break;
                    case Key.PageUp: vm.PrevScreenCommand.Execute(null); break;
                    case Key.A: vm.ChannelKeyCommand.Execute("0"); break;
                    case Key.B: vm.ChannelKeyCommand.Execute("1"); break;
                    case Key.S: vm.ToggleSoundCommand.Execute(null); break;
                    case Key.M: vm.ToggleMainsCommand.Execute(null); break;
                    case Key.L: vm.ToggleLandscapeCommand.Execute(null); break;
                    case Key.D1 or Key.NumPad1: vm.GoScreenCommand.Execute("0"); break;
                    case Key.D2 or Key.NumPad2: vm.GoScreenCommand.Execute("1"); break;
                    case Key.D3 or Key.NumPad3: vm.GoScreenCommand.Execute("2"); break;
                    case Key.D4 or Key.NumPad4: vm.GoScreenCommand.Execute("3"); break;
                    case Key.D5 or Key.NumPad5: vm.GoScreenCommand.Execute("4"); break;
                    default: used = false; break;
                }
            }
        }
        e.Handled = used;
    }

    /// <summary>On the profile screen the number keys drive the on-screen keypad.</summary>
    private static string? KeypadKey(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((int)key - (int)Key.D0).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => ((int)key - (int)Key.NumPad0).ToString(),
        Key.OemPeriod or Key.Decimal => ".",
        Key.Back => "back",
        Key.Delete => "clear",
        Key.Enter => "apply",
        _ => null,
    };
}
