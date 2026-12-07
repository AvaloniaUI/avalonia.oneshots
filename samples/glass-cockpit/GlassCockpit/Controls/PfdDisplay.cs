using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Drawing;

namespace GlassCockpit.Controls;

/// <summary>Hosts the primary flight display painter.</summary>
public sealed class PfdDisplay : Control
{
    public static readonly StyledProperty<Deck?> DeckProperty =
        AvaloniaProperty.Register<PfdDisplay, Deck?>(nameof(Deck));

    public Deck? Deck
    {
        get => GetValue(DeckProperty);
        set => SetValue(DeckProperty, value);
    }

    readonly PfdPainter _painter = new();

    public PfdDisplay() => ClipToBounds = true;

    public override void Render(DrawingContext c)
    {
        var r = new Rect(Bounds.Size);
        c.DrawRectangle(Gfx.Black, null, r);
        var deck = Deck;
        if (deck == null) return;
        _painter.Render(c, r, deck);
        if (deck.Ui.PfdFade > 0.01)
            c.DrawRectangle(new ImmutableSolidColorBrush(Colors.Black, Math.Min(1, deck.Ui.PfdFade)), null, r);
    }
}
