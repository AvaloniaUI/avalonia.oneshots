using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Astrarium.ViewModels;
using static System.Math;
using static Astrarium.ViewModels.MainViewModel;

namespace Astrarium.Rendering;
public enum SceneKind { Orbit, Assembly, Schematic, Shadow, Map, Timeline, Emblem, Portrait }
public sealed class SceneView : Control
{
    public SceneKind Kind;
    public MainViewModel Model = null!;
    public int PortraitId=-1;
    public double Longitude=.29, Latitude=.28, Zoom=1, PanX, PanY, ModelYaw=-.61, ModelPitch=.49, Explosion;
    double targetLon=.29,targetLat=.28,targetZoom=1;
    Point down,previous;
    bool held,pan,divider,wasPlaying,gesture;
    readonly Dictionary<int,Point> touches=[];
    (Point Mid,double Distance) TouchPair(){
        var a=touches.Values.First();var b=touches.Values.Last();
        return (new((a.X+b.X)/2,(a.Y+b.Y)/2),Max(1,Point.Distance(a,b)));
    }
    internal readonly List<(SKPoint Point,int Index)> HitPoints=[];
    (SKPoint Point,int Index)[] published=[];
    internal readonly List<SpacecraftScene.PickFace> FaceBuffer=[];
    SpacecraftScene.PickFace[] faces=[];
    public event Action<int>? Pick;
    public event Action? Changed;
    public event Action<int,Point>? ChannelDropped;
    public event Action<Point>? Motion;
    public void Magnify(double delta) => targetZoom=Clamp(targetZoom*delta,.55,2.7);
    public void CenterCamera(){targetLon=.29;targetLat=.28;targetZoom=1;PanX=PanY=0;}
    public void Animate(double seconds)
    {
        if(Kind==SceneKind.Orbit && Model.Camera!=Perspective.Earth){
            var (lat,lon)=GroundPosition(Model.Selected,Model.Time);
            targetLon=Model.Camera==Perspective.Spacecraft?lon*Rad+Rotation(Model.Time):Model.Ship.Node*Rad+PI/2;
            targetLat=Model.Camera==Perspective.Spacecraft?lat*Rad:(Model.Ship.Inclination-90)*Rad;
        }
        double t=1-Exp(-seconds*10);
        Longitude+=(Wrap(targetLon-Longitude+PI,Tau)-PI)*t;Latitude+=(targetLat-Latitude)*t;Zoom+=(targetZoom-Zoom)*t;
        if(Model!=null)Explosion+=((Model.Exploded?1:0)-Explosion)*t;
        InvalidateVisual();
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if(Kind==SceneKind.Orbit && !Model.GroundTrack){Magnify(Pow(1.10,e.Delta.Y));e.Handled=true;}
    }
    int Hit(Point p,double range)=>published.Where(x=>Pow(x.Point.X-p.X,2)+Pow(x.Point.Y-p.Y,2)<range*range)
        .OrderBy(x=>Pow(x.Point.X-p.X,2)+Pow(x.Point.Y-p.Y,2)).Select(x=>x.Index).DefaultIfEmpty(-1).First();
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if(Kind is SceneKind.Portrait or SceneKind.Emblem)return;
        var pos=e.GetPosition(this);Motion?.Invoke(pos);
        if(Kind==SceneKind.Orbit && e.Pointer.Type==PointerType.Touch){
            touches[e.Pointer.Id]=pos;
            if(touches.Count>=2){gesture=true;e.Pointer.Capture(this);e.Handled=true;return;}
        }
        down=previous=pos;held=true;pan=e.KeyModifiers.HasFlag(KeyModifiers.Shift)||e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
        divider=Kind==SceneKind.Assembly && Model.Mode==Analysis.Thermal && Abs(down.X-Bounds.Width*Model.Divider)<18;
        if(Kind is SceneKind.Timeline or SceneKind.Shadow){wasPlaying=Model.Playing;Model.Playing=false;Scrub(down);}
        e.Pointer.Capture(this);e.Handled=true;
    }
    void Scrub(Point p)
    {
        if(Kind==SceneKind.Shadow){
            var half=Model.Ship.Period*.5;double x=p.X-Bounds.Width*.5,y=p.Y-Bounds.Height*.5;
            double target=Atan2(y,x),best=double.MaxValue,instant=Model.Time;
            double rev=Floor(Model.Time/Model.Ship.Period)*Model.Ship.Period;
            for(int step=0;step<240;step++){
                double t=rev+step*half/120;var pos=Position(Model.Selected,t);
                double dot=System.Numerics.Vector3.Dot(pos,Sun);
                double next=System.Numerics.Vector3.Dot(Position(Model.Selected,t+1),Sun);
                double angle=Atan2((next>dot?1:-1)*Sqrt(Max(0,1-dot*dot)),-dot);
                double delta=Abs(Wrap(angle-target+PI,Tau)-PI);
                if(delta<best){best=delta;instant=t;}
            }
            Model.Time=Clamp(instant,0,Duration);Changed?.Invoke();return;
        }
        double start=Bounds.Width>640?91:0;
        Model.Time=Clamp((p.X-start)/Max(1,Bounds.Width-start-10),0,1)*Duration;Changed?.Invoke();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p=e.GetPosition(this);Motion?.Invoke(p);
        if(Kind==SceneKind.Assembly && Model.Mode==Analysis.Thermal && !divider){Model.ProbeX=Clamp(p.X/Bounds.Width,0,1);Model.ProbeY=Clamp(p.Y/Bounds.Height,0,1);}
        if(touches.ContainsKey(e.Pointer.Id)){
            var before=TouchPair();touches[e.Pointer.Id]=p;
            if(gesture && touches.Count>=2){
                var after=TouchPair();Magnify(after.Distance/before.Distance);
                PanX=Clamp(PanX+after.Mid.X-before.Mid.X,-Bounds.Width*.44,Bounds.Width*.44);
                PanY=Clamp(PanY+after.Mid.Y-before.Mid.Y,-Bounds.Height*.44,Bounds.Height*.44);
                return;
            }
        }
        if(!held)return;
        var delta=p-previous;previous=p;
        if(Kind is SceneKind.Timeline or SceneKind.Shadow)Scrub(p);
        else if(Kind==SceneKind.Orbit && !Model.GroundTrack && Point.Distance(p,down)>3){
            Model.Camera=Perspective.Earth;
            if(pan){PanX=Clamp(PanX+delta.X,-Bounds.Width*.44,Bounds.Width*.44);PanY=Clamp(PanY+delta.Y,-Bounds.Height*.44,Bounds.Height*.44);}
            else{targetLon-=delta.X*.006/Zoom;targetLat=Clamp(targetLat+delta.Y*.006/Zoom,-1.48,1.48);}
        }else if(Kind==SceneKind.Assembly){
            if(divider)Model.Divider=Clamp(p.X/Bounds.Width,.04,.96);
            else{ModelYaw+=delta.X*.012;ModelPitch=Clamp(ModelPitch+delta.Y*.012,-1.5,1.5);}
        }
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        touches.Remove(e.Pointer.Id);
        if(gesture){gesture=touches.Count>0;held=false;e.Pointer.Capture(null);return;}
        if(!held)return;
        var p=e.GetPosition(this);held=false;divider=false;e.Pointer.Capture(null);
        if(Kind is SceneKind.Timeline or SceneKind.Shadow){Scrub(p);Model.Playing=wasPlaying;Changed?.Invoke();return;}
        int hit=Kind==SceneKind.Assembly?faces.LastOrDefault(f=>f.Contains(new((float)down.X,(float)down.Y)))?.Part??-1:Hit(down,29);
        if(Kind==SceneKind.Schematic && Point.Distance(p,down)>8 && hit>=0)ChannelDropped?.Invoke(PartChannel(hit),p);
        else if(Point.Distance(p,down)<7 && hit>=0)Pick?.Invoke(hit);
        Changed?.Invoke();
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if(held && Kind is (SceneKind.Timeline or SceneKind.Shadow))Model.Playing=wasPlaying;
        touches.Remove(e.Pointer.Id);gesture=gesture && touches.Count>0;held=false;divider=false;base.OnPointerCaptureLost(e);
    }
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds=new Rect(Bounds.Size);context.FillRectangle(Brushes.Transparent,bounds);
        context.Custom(new Operation(this,bounds));
    }
    sealed class Operation(SceneView view,Rect bounds):ICustomDrawOperation
    {
        public Rect Bounds=>bounds;
        public bool HitTest(Point p)=>bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other)=>false;
        public void Dispose(){}
        public void Render(ImmediateDrawingContext context){
            var api=context.TryGetFeature<ISkiaSharpApiLeaseFeature>();if(api==null)return;
            using var lease=api.Lease();var c=lease.SkCanvas;
            float w=(float)bounds.Width,h=(float)bounds.Height;if(w<=1||h<=1)return;
            c.Save();c.ClipRect(new(0,0,w,h));view.HitPoints.Clear();view.FaceBuffer.Clear();
            switch(view.Kind){
                case SceneKind.Emblem:Instruments.Emblem(c,w,h);break;
                case SceneKind.Portrait:
                    int i=view.PortraitId<0?view.Model.Selected:view.PortraitId;
                    SpacecraftScene.Draw(c,new(w*.5f,h*.54f),Min(w*.20f,h*.48f),i,-.62-i*.09,.50+i*.03,view.Model.Time);
                    break;
                case SceneKind.Orbit:
                    if(view.Model.GroundTrack)OrbitalScene.Ground(c,w,h,view);else OrbitalScene.Globe(c,w,h,view);
                    break;
                case SceneKind.Map:OrbitalScene.Ground(c,w,h,view,true);break;
                case SceneKind.Assembly:SpacecraftScene.Assembly(c,w,h,view);break;
                case SceneKind.Schematic:Instruments.Schematic(c,w,h,view);break;
                case SceneKind.Shadow:Instruments.Shadow(c,w,h,view);break;
                case SceneKind.Timeline:Instruments.Timeline(c,w,h,view);break;
            }
            view.published=view.HitPoints.ToArray();view.faces=view.FaceBuffer.ToArray();c.Restore();
        }
    }
}
