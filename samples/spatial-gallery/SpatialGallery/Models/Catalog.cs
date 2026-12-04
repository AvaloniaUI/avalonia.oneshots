using System;
using System.Collections.Generic;
using System.Globalization;

namespace SpatialGallery.Models;

/// <summary>The full set of photos and the colour collections they belong to.</summary>
public sealed class Catalog
{
    private static readonly PhotoCollection[] s_collections =
    [
        new(0, "Ember", "Reds and burnt orange", 0xFF6A4D),
        new(1, "Sand", "Warm, sunlit neutrals", 0xF0C27B),
        new(2, "Umber", "Deep browns and amber", 0xB8804F),
        new(3, "Moss", "Greens and foliage", 0x7CCB86),
        new(4, "Tide", "Blues, sea and sky", 0x56B4FF),
        new(5, "Dusk", "Violet, indigo and pink", 0xB693FF),
        new(6, "Mist", "Pale and airy", 0xE8ECF4),
        new(7, "Mono", "Greys and black-and-white", 0xA9B0BD),
        new(8, "Noir", "Dark and low-key", 0x66769C),
    ];

    private Catalog(Photo[] photos)
    {
        Photos = photos;
    }

    public IReadOnlyList<Photo> Photos { get; }

    public IReadOnlyList<PhotoCollection> Collections => s_collections;

    /// <summary>
    /// Parses the catalogue text. One photo per line:
    /// <c>id|width|height|slug|collection|palette(24 hex)|tags|author</c>.
    /// </summary>
    public static Catalog Parse(string text)
    {
        var photos = new List<Photo>(1024);
        var invariant = CultureInfo.InvariantCulture;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            var parts = line.Split('|', 8);
            if (parts.Length < 8 || parts[5].Length != 24)
                continue;

            if (!int.TryParse(parts[0], NumberStyles.Integer, invariant, out var id) ||
                !int.TryParse(parts[1], NumberStyles.Integer, invariant, out var width) ||
                !int.TryParse(parts[2], NumberStyles.Integer, invariant, out var height) ||
                !int.TryParse(parts[4], NumberStyles.Integer, invariant, out var collection) ||
                collection < 0 || collection >= s_collections.Length)
                continue;

            var palette = new uint[4];
            var valid = true;
            for (var i = 0; i < 4 && valid; i++)
                valid = uint.TryParse(parts[5].AsSpan(i * 6, 6), NumberStyles.HexNumber, invariant, out palette[i]);
            if (!valid)
                continue;

            photos.Add(new Photo(photos.Count, id, parts[7], width, height, parts[3], palette,
                s_collections[collection], parts[6]));
        }

        return new Catalog(photos.ToArray());
    }

    /// <summary>Finds the photos matching a search query and an optional collection (-1 for all).</summary>
    public CatalogFilter Filter(string? query, int collection)
    {
        var normalised = (query ?? string.Empty).Trim().ToLowerInvariant();
        var tokens = normalised.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var byCollection = new List<int>[s_collections.Length];
        for (var i = 0; i < byCollection.Length; i++)
            byCollection[i] = new List<int>();

        var total = 0;
        foreach (var photo in Photos)
        {
            var match = true;
            foreach (var token in tokens)
            {
                if (!photo.SearchText.Contains(token, StringComparison.Ordinal))
                {
                    match = false;
                    break;
                }
            }

            if (!match)
                continue;

            byCollection[photo.Collection.Index].Add(photo.Index);
            total++;
        }

        var counts = new int[s_collections.Length];
        var pools = new int[s_collections.Length][];
        for (var i = 0; i < pools.Length; i++)
        {
            counts[i] = byCollection[i].Count;
            pools[i] = byCollection[i].ToArray();
        }

        // With a collection chosen, every cluster shows that collection.
        if (collection >= 0 && collection < pools.Length)
        {
            var chosen = pools[collection];
            for (var i = 0; i < pools.Length; i++)
                pools[i] = chosen;
        }
        else
        {
            collection = -1;
        }

        return new CatalogFilter(normalised, collection, pools, counts, total);
    }
}

/// <summary>The result of applying a search query and collection to the catalogue.</summary>
public sealed class CatalogFilter
{
    public CatalogFilter(string query, int collection, int[][] pools, int[] matchesByCollection, int queryMatches)
    {
        Query = query;
        Collection = collection;
        Pools = pools;
        MatchesByCollection = matchesByCollection;
        QueryMatches = queryMatches;
    }

    public string Query { get; }

    /// <summary>Chosen collection index, or -1 for all.</summary>
    public int Collection { get; }

    /// <summary>For each cluster home collection, the photo indices that cluster draws from.</summary>
    public int[][] Pools { get; }

    /// <summary>How many photos match the query in each collection.</summary>
    public int[] MatchesByCollection { get; }

    /// <summary>How many photos match the query across all collections.</summary>
    public int QueryMatches { get; }

    /// <summary>How many photos are on show with both the query and the collection applied.</summary>
    public int MatchCount => Collection < 0 ? QueryMatches : MatchesByCollection[Collection];
}
