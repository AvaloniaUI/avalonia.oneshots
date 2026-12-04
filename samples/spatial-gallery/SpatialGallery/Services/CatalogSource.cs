using System;
using System.IO;
using Avalonia.Platform;
using SpatialGallery.Models;

namespace SpatialGallery.Services;

/// <summary>Loads the photo catalogue that ships inside the app.</summary>
public static class CatalogSource
{
    private static readonly Uri s_catalogUri = new("avares://SpatialGallery/Assets/catalog.txt");

    public static Catalog Load()
    {
        try
        {
            using var stream = AssetLoader.Open(s_catalogUri);
            using var reader = new StreamReader(stream);
            return Catalog.Parse(reader.ReadToEnd());
        }
        catch (Exception)
        {
            // A missing catalogue leaves an empty gallery rather than a crash.
            return Catalog.Parse(string.Empty);
        }
    }
}
