using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FerroDue.Views;

public sealed class Symbol : Control
{
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<Symbol, string>(nameof(Kind), "head");
    public static readonly StyledProperty<IBrush> InkProperty = AvaloniaProperty.Register<Symbol, IBrush>(nameof(Ink), Brushes.Bisque);
    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public IBrush Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    private static readonly Dictionary<string, string> Paths = new()
    {
        ["mark"] = "M2,17 L12,2 22,17 18,22 12,13 6,22 Z M7,14 L12,6 17,14 M10,17 12,14 15,19",
        ["console"] = "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z",
        ["book"] = "M3,4 H9 Q11,4 12,6 Q13,4 15,4 H21 V19 H15 Q13,19 12,21 Q11,19 9,19 H3 Z M12,6 V20",
        ["service"] = "M14,4 Q17,1 21,3 L17,7 18,10 21,11 24,7 Q24,14 17,15 L8,23 4,19 13,11 Q11,7 14,4",
        ["clock"] = "M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12 M12,6 V12 L16,15",
        ["head"] = "M3,5 H16 V8 H3 Z M5,8 V11 Q9,15 14,11 V8 M14,9 H21 Q23,9 23,11 H15 M7,16 V19 M11,16 V21",
        ["steam"] = "M5,20 Q1,17 5,13 Q8,10 5,6 M12,19 Q8,16 12,12 Q16,8 12,4 M19,20 Q15,17 19,13 Q22,10 19,6",
        ["water"] = "M12,2 C10,6 4,12 4,15 A8,8 0 1 0 20,15 C20,11 14,4 12,2 Z M8,15 Q8,18 11,19",
        ["pulse"] = "M1,13 H6 L10,4 14,20 17,11 H23",
        ["gauge"] = "M3,18 A10,10 0 1 1 21,18 M12,14 L18,7 M4,13 H6 M6,7 L8,9 M12,4 V7",
        ["dial"] = "M2,17 A10,10 0 1 1 22,17 M12,14 L16,8",
        ["arrow"] = "M5,12 H19 M14,7 L19,12 14,17",
        ["down"] = "M5,9 L12,16 19,9",
        ["play"] = "M6,3 L21,12 6,21 Z",
        ["stop"] = "M5,5 H19 V19 H5 Z",
        ["flush"] = "M4,9 A8,8 0 0 1 18,6 L21,9 M21,3 V9 H15 M20,15 A8,8 0 0 1 6,18 L3,15 M3,21 V15 H9",
        ["alert"] = "M12,3 L22,21 H2 Z M12,9 V14 M12,17 V18",
        ["close"] = "M5,5 L19,19 M19,5 L5,19",
        ["plus"] = "M12,4 V20 M4,12 H20",
        ["temp"] = "M9,14 V5 A3,3 0 1 1 15,5 V14 A5,5 0 1 1 9,14 M12,9 V17",
        ["cup"] = "M3,7 H16 V13 Q16,19 10,19 H9 Q3,19 3,13 Z M16,8 H18 A3,3 0 0 1 18,14 H16 M2,22 H19",
        ["list"] = "M4,6 H20 M4,12 H20 M4,18 H16",
        ["wave"] = "M2,11 Q5,6 9,11 Q13,16 17,11 Q20,8 22,11 M2,17 Q5,12 9,17 Q13,22 17,17 Q20,14 22,17"
    };
    private static readonly Dictionary<string, Geometry> Cache = new();
    static Symbol() => AffectsRender<Symbol>(KindProperty, InkProperty);
    public override void Render(DrawingContext context)
    {
        if (!Paths.TryGetValue(Kind, out var path)) return;
        if (!Cache.TryGetValue(Kind, out var geo)) Cache[Kind] = geo = StreamGeometry.Parse(path);
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 24, Bounds.Height / 24));
        context.DrawGeometry(Kind is "play" or "stop" ? Ink : null, new Pen(Ink, 1.65, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
    }
}
