using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>
/// The enlarged tooth illustration as a picture for the patient: no selection, no captions, no keyboard.
/// It hands the tooth to the illustration once the screen is in place, so that the drawing eases in
/// as the screen arrives instead of being there from the first frame.
/// </summary>
public sealed class ConsultationTooth : Decorator
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<ConsultationTooth, AppState?>(nameof(State));

    public static readonly StyledProperty<int?> ToothProperty =
        AvaloniaProperty.Register<ConsultationTooth, int?>(nameof(Tooth));

    private readonly ToothDetailControl _illustration;
    private bool _loaded;

    public ConsultationTooth()
    {
        _illustration = new ToothDetailControl { IsInteractive = false, ShowCaptions = false, Focusable = false };
        Child = _illustration;
    }

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>FDI number of the tooth to show.</summary>
    public int? Tooth
    {
        get => GetValue(ToothProperty);
        set => SetValue(ToothProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) _illustration.State = State;
        else if (change.Property == ToothProperty && _loaded) _illustration.Tooth = Tooth;
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        _loaded = true;
        _illustration.Tooth = Tooth;
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        _loaded = false;
        _illustration.Tooth = null;
    }
}
