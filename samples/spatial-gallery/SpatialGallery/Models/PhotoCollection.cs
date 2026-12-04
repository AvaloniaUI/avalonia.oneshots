namespace SpatialGallery.Models;

/// <summary>A colour mood that photos are grouped under.</summary>
public sealed class PhotoCollection
{
    public PhotoCollection(int index, string name, string blurb, uint accent)
    {
        Index = index;
        Name = name;
        Blurb = blurb;
        Accent = accent;
    }

    public int Index { get; }

    public string Name { get; }

    public string Blurb { get; }

    /// <summary>Accent colour as 0xRRGGBB.</summary>
    public uint Accent { get; }
}
