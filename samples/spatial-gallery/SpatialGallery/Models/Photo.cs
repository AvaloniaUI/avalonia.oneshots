using System;

namespace SpatialGallery.Models;

/// <summary>One photo in the catalogue, with the colour data the gallery needs before the image loads.</summary>
public sealed class Photo
{
    public Photo(int index, int id, string author, int width, int height, string slug,
        uint[] palette, PhotoCollection collection, string tags)
    {
        Index = index;
        Id = id;
        Author = author;
        Width = width;
        Height = height;
        Slug = slug;
        Palette = palette;
        Collection = collection;

        var ratio = height > 0 ? width / (double)height : 1.5;
        Aspect = Math.Clamp(ratio, 0.66, 1.6);
        Orientation = ratio > 1.9 ? "panorama" : ratio > 1.08 ? "landscape" : ratio < 0.92 ? "portrait" : "square";
        SearchText = $"{author} {collection.Name} {tags} {Temperature(tags)} {Orientation} #{id}".ToLowerInvariant();
    }

    // Lets "warm" and "cool" find photos by the colour names they were tagged with.
    private static string Temperature(string tags)
    {
        var warm = tags.Contains("orange") || tags.Contains("red") || tags.Contains("yellow") || tags.Contains("pink");
        var cool = tags.Contains("blue") || tags.Contains("teal") || tags.Contains("green") || tags.Contains("purple");
        return warm == cool ? string.Empty : warm ? "warm" : "cool";
    }

    /// <summary>Position in <see cref="Catalog.Photos"/>.</summary>
    public int Index { get; }

    /// <summary>Lorem Picsum photo id.</summary>
    public int Id { get; }

    public string Author { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Unsplash photo slug, for the link back to the original.</summary>
    public string Slug { get; }

    /// <summary>Four dominant colours as 0xRRGGBB, most common first.</summary>
    public uint[] Palette { get; }

    public PhotoCollection Collection { get; }

    /// <summary>Display aspect ratio, clamped so tiles stay a sensible shape.</summary>
    public double Aspect { get; }

    public string Orientation { get; }

    /// <summary>Lower-case text that search tokens are matched against.</summary>
    public string SearchText { get; }
}
