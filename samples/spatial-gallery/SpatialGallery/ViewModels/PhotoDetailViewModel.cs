using System.Collections.Generic;
using Avalonia.Media;
using SpatialGallery.Space;

namespace SpatialGallery.ViewModels;

/// <summary>One colour from a photo's palette.</summary>
public sealed class SwatchViewModel
{
    public SwatchViewModel(uint rgb)
    {
        Fill = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        Hex = $"#{rgb:X6}";
    }

    public IBrush Fill { get; }

    public string Hex { get; }
}

/// <summary>What the detail card shows for the framed photo.</summary>
public sealed class PhotoDetailViewModel
{
    public PhotoDetailViewModel(Tile tile, IBrush accent)
    {
        var photo = tile.Photo;
        Author = photo.Author;
        IdText = $"#{photo.Id:0000}";
        CollectionName = photo.Collection.Name;
        Accent = accent;
        SizeText = $"{photo.Width} × {photo.Height}";
        Orientation = char.ToUpperInvariant(photo.Orientation[0]) + photo.Orientation[1..];
        Position = $"{tile.Index + 1} of {tile.Cluster.Tiles.Count} in {tile.Cluster.Info.Name}";
        SourceUrl = $"https://unsplash.com/photos/{photo.Slug}";

        var swatches = new List<SwatchViewModel>(photo.Palette.Length);
        foreach (var rgb in photo.Palette)
            swatches.Add(new SwatchViewModel(rgb));
        Swatches = swatches;
    }

    public string Author { get; }

    public string IdText { get; }

    public string CollectionName { get; }

    public IBrush Accent { get; }

    public string SizeText { get; }

    public string Orientation { get; }

    public string Position { get; }

    public string SourceUrl { get; }

    public IReadOnlyList<SwatchViewModel> Swatches { get; }
}
