using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SpatialGallery.ViewModels;

/// <summary>One collection filter chip. Index -1 is "All".</summary>
public partial class CollectionChipViewModel : ViewModelBase
{
    public CollectionChipViewModel(int index, string name, string blurb, IBrush accent, int count)
    {
        Index = index;
        Name = name;
        Blurb = blurb;
        Accent = accent;
        Count = count;
    }

    public int Index { get; }

    public string Name { get; }

    public string Blurb { get; }

    public IBrush Accent { get; }

    [ObservableProperty]
    public partial int Count { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}
