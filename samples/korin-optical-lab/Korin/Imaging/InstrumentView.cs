using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Korin.ViewModels;
using SkiaSharp;

namespace Korin.Imaging;

public sealed class InstrumentView : Control
{
    public required MainViewModel Model { get; init; }
    public Plate Plate { get; init; }
    public int Eye { get; init; }
    public int Visit { get; init; }
    public bool Thumbnail { get; init; }
    public Action? Changed { get; init; }
    private Point previous;
    private Mark? editing;
    private int handle;
    private bool dragging, divider, newOutline;
    private double zoomTarget;
    private float aperture = 1;
    private DispatcherTimer? animation;
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width < 1 || Bounds.Height < 1) return;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(SKRect.Create((float)Bounds.Width, (float)Bounds.Height));
        Optics.Draw(canvas, Plate, Model, Eye, Visit, (float)Bounds.Width, (float)Bounds.Height, Thumbnail, aperture);
        context.Custom(new Picture(new Rect(Bounds.Size), recorder.EndRecording()));
    }
    private sealed class Picture(Rect bounds, SKPicture image) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            lease?.SkCanvas.DrawPicture(image);
        }
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() => image.Dispose();
    }
    public void OpenAperture()
    {
        if (Thumbnail || Plate != Plate.Fundus) return;
        aperture = .82f; RunAnimation();
    }
    private void RunAnimation()
    {
        if (animation != null) return;
        animation = new() { Interval = TimeSpan.FromMilliseconds(16) };
        animation.Tick += (_, _) =>
        {
            aperture = Math.Min(1, aperture + .035f);
            if (zoomTarget > 0)
            {
                var pose = (Model.Page == Station.Archive ? Model.Record : Model.Get(Visit)).Eyes[Eye];
                double z = pose.Zoom + (zoomTarget - pose.Zoom) * .32;
                if (Math.Abs(z - zoomTarget) < .006) { z = zoomTarget; zoomTarget = 0; }
                Model.UpdatePose(Eye, p => p.Zoom = z); Changed?.Invoke();
            }
            InvalidateVisual();
            if (aperture >= 1 && zoomTarget == 0) { animation?.Stop(); animation = null; }
        }; animation.Start();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { animation?.Stop(); animation = null; base.OnDetachedFromVisualTree(e); }
    private (float X, float Y, float R) Frame => Optics.Frame((float)Bounds.Width, (float)Bounds.Height, Thumbnail);
    private Point Normal(Point p) { var f = Frame; return new((p.X - f.X) / f.R, (p.Y - f.Y) / f.R); }
    private Point ImagePoint(Point p) { var f = Frame; return Optics.Project(p, (Model.Page == Station.Archive ? Model.Record : Model.Get(Visit)).Eyes[Eye], f.X, f.Y, f.R, true); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Thumbnail || Plate != Plate.Fundus) return;
        Model.Eye = Eye; zoomTarget = Math.Clamp((zoomTarget > 0 ? zoomTarget : (Model.Page == Station.Archive ? Model.Record : Model.Get(Visit)).Eyes[Eye].Zoom) * Math.Exp(e.Delta.Y * .12), 1, 4);
        RunAnimation(); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Thumbnail) return;
        base.OnPointerPressed(e); var pos = e.GetPosition(this); var u = Normal(pos); var rec = Model.Get(Visit);
        if (Plate is Plate.Fundus or Plate.Field or Plate.Iris && u.X * u.X + u.Y * u.Y > 1.08) return;
        Model.Eye = Eye; previous = pos;
        if (Plate == Plate.Fundus)
        {
            divider = Model.Compare && Math.Abs((u.X + 1) * .5 - Model.Divider) * Frame.R * 2 < 15;
            if (Model.Page == Station.Tomography) rec.Scan = Math.Clamp((u.Y + 1) / 2, .02, .98);
            else if (!divider && Model.Page == Station.Retina)
            {
                var p = ImagePoint(pos);
                foreach (var mark in rec.Marks[Eye].AsEnumerable().Reverse())
                {
                    int idx = mark.Points.FindIndex(a => ((Vector)(a - p)).Length * Frame.R * rec.Eyes[Eye].Zoom < 7);
                    if (idx >= 0) { editing = mark; handle = idx; break; }
                }
                if (editing == null && Model.Tool != Tool.Pan)
                {
                    newOutline = Model.Tool == Tool.Outline; editing = new(Model.Tool, p, Model.Tool == Tool.Label ? Model.Label : "Landmark"); rec.Marks[Eye].Add(editing); handle = 1;
                }
            }
        }
        else if (Plate == Plate.Field) Model.Region = MainViewModel.Sites.MinBy(a => ((Vector)(a - u)).Length);
        else if (Plate == Plate.Iris) Model.Beam = Math.Clamp((u.X + 1) / 2, 0, 1);
        else if (Plate == Plate.Anatomy)
        {
            float s = Math.Min((float)Bounds.Width / 510, (float)Bounds.Height / 310);
            var a = -Model.ModelAngle * .42 * Math.PI / 180; var dx = (pos.X - Bounds.Width * .51) / s; var dy = (pos.Y - Bounds.Height * .5) / s;
            var test = new Point(dx * Math.Cos(a) - dy * Math.Sin(a), dx * Math.Sin(a) + dy * Math.Cos(a));
            Point[] structures = [new(-163, -12), new(-82, -30), new(105, -56), new(172, 68)]; Model.Structure = Enumerable.Range(0, 4).MinBy(i => ((Vector)(structures[i] - test)).Length);
        }
        else return;
        dragging = true; e.Pointer.Capture(this); Changed?.Invoke(); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (!dragging) return;
        var pos = e.GetPosition(this); var u = Normal(pos); var rec = Model.Get(Visit);
        if (Plate == Plate.Fundus)
        {
            if (Model.Page == Station.Tomography) rec.Scan = Math.Clamp((u.Y + 1) / 2, .02, .98);
            else if (divider) Model.Divider = Math.Clamp((u.X + 1) / 2, .04, .96);
            else if (editing != null)
            {
                var point = ImagePoint(pos);
                if (editing.Kind == Tool.Outline && newOutline) editing.Points.Add(point);
                else if (editing.Kind is Tool.Label or Tool.Point) { editing.Points[0] = point; editing.Points[1] = point; }
                else editing.Points[handle] = point;
            }
            else Model.UpdatePose(Eye, p => { p.PanX = Math.Clamp(p.PanX + (pos.X - previous.X) / Frame.R, -.8, .8); p.PanY = Math.Clamp(p.PanY + (pos.Y - previous.Y) / Frame.R, -.8, .8); });
        }
        else if (Plate == Plate.Iris) Model.Beam = Math.Clamp((u.X + 1) / 2, 0, 1);
        previous = pos; Changed?.Invoke(); e.Handled = true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    { if (!dragging) return; dragging = false; newOutline = false; editing = null; e.Pointer.Capture(null); Changed?.Invoke(); e.Handled = true; }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { dragging = false; newOutline = false; editing = null; base.OnPointerCaptureLost(e); }
}
