using System;

namespace LinneaDental.Controls;

/// <summary>
/// Where an image viewer is looking: a zoom factor (1 shows the whole image) and the point of the
/// image, in normalised coordinates, that sits in the middle of the view. It lives outside the
/// control so that two viewers can be linked and so the view survives a change of workspace.
/// </summary>
public sealed class ImageViewport
{
    public const double MaxZoom = 8;

    public double Zoom { get; private set; } = 1;
    public double CentreX { get; private set; } = 0.5;
    public double CentreY { get; private set; } = 0.5;

    /// <summary>Whether a viewer should ease to the latest position or take it up at once.</summary>
    public bool Animate { get; private set; } = true;

    public bool IsFit => Zoom <= 1.0005;

    /// <summary>Raised whenever the position changes.</summary>
    public event Action<ImageViewport>? Changed;

    public void Set(double zoom, double centreX, double centreY, bool animate = true)
    {
        zoom = Math.Clamp(zoom, 1, MaxZoom);
        if (zoom <= 1.0005)
        {
            zoom = 1;
            centreX = centreY = 0.5;
        }
        centreX = Math.Clamp(centreX, 0, 1);
        centreY = Math.Clamp(centreY, 0, 1);
        if (Math.Abs(zoom - Zoom) < 1e-6 && Math.Abs(centreX - CentreX) < 1e-6 && Math.Abs(centreY - CentreY) < 1e-6) return;
        Zoom = zoom;
        CentreX = centreX;
        CentreY = centreY;
        Animate = animate;
        Changed?.Invoke(this);
    }

    public void ZoomBy(double factor) => Set(Zoom * factor, CentreX, CentreY);

    public void Fit() => Set(1, 0.5, 0.5);

    public void CopyFrom(ImageViewport other) => Set(other.Zoom, other.CentreX, other.CentreY, other.Animate);
}
