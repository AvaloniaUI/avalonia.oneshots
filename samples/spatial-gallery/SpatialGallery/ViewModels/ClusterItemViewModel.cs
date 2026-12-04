using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SpatialGallery.Space;

namespace SpatialGallery.ViewModels;

/// <summary>A nearby cluster the camera can fly to.</summary>
public partial class ClusterItemViewModel : ViewModelBase
{
    public ClusterItemViewModel(NearbyCluster cluster, IBrush accent)
    {
        Info = cluster.Info;
        Name = cluster.Info.Name;
        Accent = accent;
        Subtitle = string.Empty;
        Distance = string.Empty;
        Update(cluster, accent);
    }

    public ClusterInfo Info { get; }

    public string Name { get; }

    [ObservableProperty]
    public partial IBrush Accent { get; set; }

    [ObservableProperty]
    public partial string Subtitle { get; set; }

    [ObservableProperty]
    public partial string Distance { get; set; }

    public void Update(NearbyCluster cluster, IBrush accent)
    {
        Accent = accent;
        Subtitle = $"{cluster.Collection.Name} · {cluster.Count} {(cluster.Count == 1 ? "photo" : "photos")}";
        Distance = cluster.Distance < GallerySession.HereDistance ? "here" : $"{cluster.Distance / 1000:0.0}k";
    }
}
