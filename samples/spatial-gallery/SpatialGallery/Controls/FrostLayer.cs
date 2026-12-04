using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SpatialGallery.Controls;

/// <summary>
/// The back of a glass panel. It repaints the part of the gallery that lies behind it, and a
/// blur effect on the layer turns that into frosted glass. Avalonia has no backdrop blur for
/// content drawn inside the app, so the panel carries its own copy of what is underneath.
/// </summary>
public sealed class FrostLayer : Control
{
    /// <summary>The gallery to mirror. Set once on a common ancestor; it inherits down the tree.</summary>
    public static readonly AttachedProperty<GalleryCanvas?> SceneProperty =
        AvaloniaProperty.RegisterAttached<FrostLayer, Control, GalleryCanvas?>("Scene", inherits: true);

    private GalleryCanvas? _scene;
    private bool _attached;

    public FrostLayer()
    {
        IsHitTestVisible = false;
    }

    public static GalleryCanvas? GetScene(Control control) => control.GetValue(SceneProperty);

    public static void SetScene(Control control, GalleryCanvas? value) => control.SetValue(SceneProperty, value);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SceneProperty)
            Subscribe();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Subscribe();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Subscribe();
    }

    private void Subscribe()
    {
        var scene = _attached ? GetScene(this) : null;
        if (ReferenceEquals(scene, _scene))
            return;

        if (_scene is not null)
            _scene.FrameAdvanced -= OnFrameAdvanced;

        _scene = scene;
        if (_scene is not null)
            _scene.FrameAdvanced += OnFrameAdvanced;

        InvalidateVisual();
    }

    private void OnFrameAdvanced(object? sender, EventArgs e)
    {
        if (IsEffectivelyVisible)
            InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var scene = _scene;
        var size = Bounds.Size;
        if (scene is null || size.Width < 1 || size.Height < 1)
            return;

        var origin = this.TranslatePoint(default, scene);
        if (origin is null)
            return;

        using (context.PushClip(new Rect(size)))
        using (context.PushTransform(Matrix.CreateTranslation(-origin.Value.X, -origin.Value.Y)))
            scene.PaintScene(context, new Rect(origin.Value, size), simple: true);
    }
}
