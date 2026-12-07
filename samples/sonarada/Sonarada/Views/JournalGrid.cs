using Avalonia;
using Avalonia.Controls;
namespace Sonarada.Views;

public sealed class JournalGrid : Grid
{
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<JournalGrid, bool>(nameof(Compact));
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    private readonly bool feature;
    public JournalGrid(bool isFeature)
    {
        feature = isFeature;
        Classes.Add(feature ? "feature" : "columns");
        Reflow();
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CompactProperty) Reflow();
    }
    private void Reflow()
    {
        ColumnDefinitions = new(Compact ? "*" : feature ? "1.02*,1*" : "2.14*,1*");
        RowDefinitions = new(Compact ? (feature ? "135,Auto" : "Auto,Auto") : "Auto");
        ColumnSpacing = feature || Compact ? 0 : 20;
        RowSpacing = !feature && Compact ? 18 : 0;
    }
}
