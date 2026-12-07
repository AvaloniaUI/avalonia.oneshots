using System.Numerics;
using SkiaSharp;
using Astrarium.ViewModels;
using static System.Math;
using static Astrarium.ViewModels.MainViewModel;

namespace Astrarium.Rendering;

internal static class SpacecraftScene
{
    sealed record Face(Vector3[] Points, SKColor Paint, int Part, bool Seam=true);
    static readonly Dictionary<(int,int,int),List<Face>> Geometry=[];
    static Vector3 V(double x,double y,double z)=>new((float)x,(float)y,(float)z);
    static SKColor Mix(SKColor a,SKColor b,float t) => new((byte)(a.Red+(b.Red-a.Red)*t),(byte)(a.Green+(b.Green-a.Green)*t),(byte)(a.Blue+(b.Blue-a.Blue)*t));
    static SKColor C(string hex)=>SKColor.Parse(hex);
    static List<Face> Build(int craft, int articulation, int expansion)
    {
        var faces=new List<Face>();float ex=expansion/15f;
        SKColor gold=C("#BA9257"), panel=C("#355B88"), steel=C("#B6C4C8"), black=C("#334151");
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,SKColor color,int part,bool seam=true)=>faces.Add(new([a,b,c,d],color,part,seam));
        void Box(Vector3 center,Vector3 size,SKColor color,int part)
        {
            Vector3[] p=new Vector3[8];
            for(int i=0;i<8;i++)p[i]=center+size*new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)*.5f;
            Quad(p[0],p[4],p[6],p[2],color,part);Quad(p[1],p[3],p[7],p[5],color,part);
            Quad(p[0],p[1],p[5],p[4],color,part);Quad(p[2],p[6],p[7],p[3],color,part);
            Quad(p[0],p[2],p[3],p[1],color,part);Quad(p[4],p[5],p[7],p[6],color,part);
        }
        void Cylinder(Vector3 basePt,float radius,float height,SKColor color,int part,bool optic=false)
        {
            const int count=24;var rim=new Vector3[count];
            for(int j=0;j<count;j++){
                double a=j*Tau/count,b=(j+1)*Tau/count;
                var p=basePt+V(radius*Cos(a),0,radius*Sin(a));var q=basePt+V(radius*Cos(b),0,radius*Sin(b));
                var up=V(0,height,0);Quad(p,q,q+up,p+up,color,part,false);rim[j]=p+up;
            }
            faces.Add(new(rim,optic?C("#183D58"):color,part));
            if(optic && height>.04f)Cylinder(basePt+V(0,height+.002,0),radius*.72f,.012f,C("#528195"),part,true);
        }
        float bodyW=craft==2?.66f:craft==3?1.12f:.91f, bodyH=craft==1?.65f:1.02f;
        // Thermal foil has raised triangular folds, alternating trapezoids and lap seams.
        Box(V(0,-.02,0),V(bodyW,bodyH,.86),black,2);
        var rng=new Random(191+craft);
        for(int side=-1;side<=1;side+=2){
            for(int row=0;row<4;row++)for(int col=0;col<4;col++){
                float x0=bodyW*(-.5f+col*.25f),x1=x0+bodyW*.25f,y0=bodyH*(-.5f+row*.25f)-.02f,y1=y0+bodyH*.25f;
                Vector3 a=V(x0,y0,side*(.433+ex*.48)),b=V(x1,y0,side*(.433+ex*.48)),d=V(x0,y1,side*(.433+ex*.48)),e=V(x1,y1,side*(.433+ex*.48));
                var mid=(a+b+d+e)*.25f+V(.03*rng.NextDouble(),0,side* (.012+.04*rng.NextDouble()));
                foreach(var pair in new[]{(a,b),(b,e),(e,d),(d,a)}){
                    var tone=(float)(.76+rng.NextDouble()*.36);
                    faces.Add(new([pair.Item1,pair.Item2,mid],new((byte)(gold.Red*tone),(byte)(gold.Green*tone),(byte)(gold.Blue*tone)),2,false));
                }
            }
            Box(V(side*(bodyW*.51+ex*.45),0,0),V(.045,bodyH,.86),steel,2);
            for(int k=0;k<5;k++)Box(V(side*(bodyW*.52+ex*.45),-.32+k*.15,0),V(.046,.025,.78),black,2);
        }
        Box(V(0,bodyH*.5+.015+ex*.43,0),V(bodyW*1.08,.07,.92),steel,5);
        Box(V(0,-bodyH*.5-.02-ex*.44,0),V(bodyW*1.06,.13,.94),steel,0);
        Box(V(-.22,-.59-ex*.95,.21),V(.38,.28,.31),C("#526B76"),0);
        Box(V(.2,.22+ex*.91,.12),V(.34,.13,.32),C("#547F71"),5);
        for(int k=0;k<4;k++)Box(V(.07+k*.08,.28+ex*.91,.12),V(.052,.027,.11),black,5);
        Cylinder(V(.21,-.43-ex*.9,.07),.21f,.10f,black,4);
        Cylinder(V(.21,-.34-ex*.9,.07),.14f,.03f,steel,4);
        float tip=bodyH*.5f+.08f+ex*.74f;
        if(craft is 0 or 2){Cylinder(V(-.13,tip,.03),craft==0?.28f:.18f,.36f,gold,6);
            Cylinder(V(-.13,tip+.34,.03),craft==0?.31f:.20f,.17f,black,6,true);}
        else {Box(V(-.14,tip+.15,0),V(.48,.28,.45),gold,6);Cylinder(V(-.14,tip+.29,0),.17f,.08f,black,6,true);}
        // The relay carries two parabolic reflectors, the weather bus a broad cross-track scanner.
        int dishes=craft==3?2:1;
        for(int d=0;d<dishes;d++){
            float x=d==0?.38f:-.5f,z=d==0?-.28f:.25f,radius=craft==3?.47f:.28f;
            var basePt=V(x,tip+.05+ex*.25,z);
            Cylinder(basePt,.034f,.37f,steel,3);
            for(int s=0;s<20;s++){
                double a=s*Tau/20,b=(s+1)*Tau/20;
                Vector3 Dish(double angle,float r)=>basePt+V(r*Cos(angle),.31+.14*Pow(r/radius,2)+.22*r*Cos(angle),r*Sin(angle));
                Quad(Dish(a,.01f),Dish(b,.01f),Dish(b,radius),Dish(a,radius),s%3==0?C("#D2DADB"):steel,3);
            }
            Cylinder(basePt+V(0,.33,0),.012f,.24f,gold,3);
        }
        if(craft==1)Cylinder(V(0,tip,.34),.36f,.1f,steel,6);
        if(craft==2)Box(V(0,tip+.62,-.24),V(.025,1.2,.025),steel,6);
        for(int sign=-1;sign<=1;sign+=2){
            int panels=craft==3?4:craft==2?2:3;
            double length=craft==1?.49:.46,depth=craft==1?.85:.62;
            double tilt=(articulation-6)*.035+.12,root=bodyW*.5+.27+ex*.6;
            Box(V(sign*(root*.6),0,0),V(root*.94,.065,.07),steel,1);
            Vector3 Cell(double u,double v,double raised=0)=> V(sign*(root+u), v*Sin(tilt)+raised,v*Cos(tilt));
            for(int k=0;k<panels;k++){
                double start=k*(length+.035);
                // Chamfered photovoltaic wafers and plated rails, visible from either side.
                for(int a=0;a<3;a++)for(int b=0;b<8;b++){
                    double u=start+.012+a*(length-.02)/3,z=-depth+.018+b*(2*depth-.035)/8;
                    double du=(length-.02)/3-.006,dz=(2*depth-.035)/8-.009,corner=.012;
                    var wafer=((a+b+k)%5) switch{0=>C("#4B729C"),1=>C("#335888"),2=>C("#45668F"),_=>C("#365B8B")};
                    faces.Add(new([Cell(u+corner,z),Cell(u+du-corner,z),Cell(u+du,z+corner),Cell(u+du,z+dz-corner),Cell(u+du-corner,z+dz),Cell(u+corner,z+dz),Cell(u,z+dz-corner),Cell(u,z+corner)],wafer,1));
                }
                foreach(double edge in new[]{start,start+length})
                    Quad(Cell(edge-.006,-depth),Cell(edge+.006,-depth),Cell(edge+.006,depth),Cell(edge-.006,depth),steel,1,false);
                foreach(double edge in new[]{-depth,depth})
                    Quad(Cell(start,edge-.009),Cell(start+length,edge-.009),Cell(start+length,edge+.009),Cell(start,edge+.009),gold,1,false);
            }
        }
        return faces;
    }
    internal sealed record PickFace(SKPoint[] Points,int Part,double Temperature)
    {
        public bool Contains(SKPoint point){
            bool inside=false;
            for(int i=0,j=Points.Length-1;i<Points.Length;j=i++){
                var a=Points[i];var b=Points[j];
                if((a.Y>point.Y)!=(b.Y>point.Y) && point.X<(b.X-a.X)*(point.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;
            }
            return inside;
        }
    }
    readonly record struct ImageKey(SKPoint Center,float Scale,int Id,int Yaw,int Pitch,int Arrays,int Expansion,
        int Selection,bool Thermal,bool Shadow,int Legend,int HeatTime,bool Interactive);
    sealed record ModelImage(SKPicture Drawing,List<(SKPoint,int)> Centers,List<PickFace> Surfaces);
    static readonly Dictionary<ImageKey,ModelImage> Images=[];
    internal static void Draw(SKCanvas c,SKPoint center,float size,int id,double yaw,double pitch,double time,
        double explosion=0,int selectedPart=-1,bool thermal=false,bool shadow=false,double legend=70,List<(SKPoint,int)>? hits=null,List<PickFace>? surfaces=null)
    {
        var key=new ImageKey(center,size,id,(int)Round(yaw*350),(int)Round(pitch*350),(int)(6+5*Sin(time/64)),
            (int)Round(explosion*15),selectedPart,thermal,shadow,(int)legend,thermal?(int)(time/10):0,hits!=null);
        if(!Images.TryGetValue(key,out var image)){
            if(Images.Count>=48){
                foreach(var cached in Images.Values)cached.Drawing.Dispose();
                Images.Clear();
            }
            using var recorder=new SKPictureRecorder();
            var canvas=recorder.BeginRecording(new SKRect(center.X-size*5,center.Y-size*4,center.X+size*5,center.Y+size*4));
            var centers=new List<(SKPoint,int)>();var faces=new List<PickFace>();
            DrawMesh(canvas,center,size,id,yaw,pitch,time,explosion,selectedPart,thermal,shadow,legend,
                hits==null?null:centers,surfaces==null?null:faces);
            image=new(recorder.EndRecording(),centers,faces);Images[key]=image;
        }
        c.DrawPicture(image.Drawing);hits?.AddRange(image.Centers);surfaces?.AddRange(image.Surfaces);
    }
    static void DrawMesh(SKCanvas c,SKPoint center,float size,int id,double yaw,double pitch,double time,
        double explosion=0,int selectedPart=-1,bool thermal=false,bool shadow=false,double legend=70,List<(SKPoint,int)>? hits=null,List<PickFace>? surfaces=null)
    {
        var key=(id,(int)(6+5*Sin(time/64)),(int)Round(explosion*15));
        if(!Geometry.TryGetValue(key,out var mesh)){if(Geometry.Count>220)Geometry.Clear();mesh=Geometry[key]=Build(key.id,key.Item2,key.Item3);}
        var rot=Matrix4x4.CreateRotationY((float)yaw)*Matrix4x4.CreateRotationX((float)pitch);
        var projected=mesh.Select(f=>{
            var pos=f.Points.Select(p=>Vector3.Transform(p,rot)).ToArray();
            return (Face:f,Points:pos,Depth:pos.Average(p=>p.Z));}).OrderBy(f=>f.Depth);
        var centers=new Vector3[7];var count=new int[7];
        foreach(var f in projected){
            var p=f.Points;var n=Vector3.Normalize(Vector3.Cross(p[1]-p[0],p[2]-p[0]));
            if(n.Z<0)n=-n;
            float light=.62f+.38f*Max(0,Vector3.Dot(n,new(-.32f,.76f,.55f)));
            SKColor color=f.Face.Paint;
            if(thermal){
                double temp=Temperature(f.Face.Part,shadow,time,p.Average(pt=>pt.Y));
                color=ThermalColor(temp,legend);
            } else if(f.Face.Part==selectedPart)color=Mix(color,Ink.Aqua,.45f);
            color=new((byte)(color.Red*light),(byte)(color.Green*light),(byte)(color.Blue*light));
            var pts=p.Select(v=>new SKPoint(center.X+v.X*size,center.Y-v.Y*size)).ToArray();
            using var shape=new SKPath();shape.AddPoly(pts,true);
            using var cover=Ink.Paint(color);
            var bounds=shape.Bounds;
            if(size>28 && bounds.Width>3 && bounds.Height>3){
                using var gradient=SKShader.CreateLinearGradient(new(bounds.Left,bounds.Top),new(bounds.Right,bounds.Bottom),
                    [Mix(color,thermal?ThermalColor(Temperature(f.Face.Part,shadow,time,p.Max(v=>v.Y)) + 4,legend):Ink.Paper,thermal?.5f:.13f),color,Mix(color,new(8,17,32),.23f)],[0,.48f,1],SKShaderTileMode.Clamp);
                cover.Shader=gradient;c.DrawPath(shape,cover);
            }else c.DrawPath(shape,cover);
            if(surfaces!=null)surfaces.Add(new(pts,f.Face.Part,Temperature(f.Face.Part,shadow,time,p.Average(v=>v.Y))));
            if(f.Face.Seam && size>20)c.Path(pts,new(10,18,33,145),f.Face.Part==1?.55f:.48f,true);
            foreach(var v in p){centers[f.Face.Part]+=v;count[f.Face.Part]++;}
        }
        if(hits!=null)for(int j=0;j<count.Length;j++)if(count[j]>0){
            var v=centers[j]/count[j];hits.Add((new(center.X+size*v.X,center.Y-size*v.Y),j));
        }
    }
    public static double Temperature(int part,bool shadow,double time,double y)=>(shadow?-24:12)+part*2.6+9*y+3*Sin(time/700+part);
    public static SKColor ThermalColor(double temp,double span)
    {
        float a=(float)Clamp((temp+span*.5)/span,0,1);
        SKColor[] stops=[C("#535AA8"),C("#37AEB9"),C("#A6D19D"),C("#E6BD69"),C("#E66A48")];
        float v=a*3.999f;return Mix(stops[(int)v],stops[(int)v+1],v%1);
    }
    public static void Assembly(SKCanvas c,float w,float h,SceneView v)
    {
        var m=v.Model;OrbitalScene.Sky(c,w,h);float scale=Min(w*.175f,h*.265f)*(float)(1-.17*v.Explosion);
        var middle=new SKPoint(w*.5f,h*.53f);
        for(int i=1;i<=3;i++)c.Dot(middle.X,middle.Y,scale*(.85f+i*.58f),Ink.Rule.WithAlpha(80),true);
        c.Line(0,middle.Y,w,middle.Y,Ink.Rule.WithAlpha(68));c.Line(middle.X,0,middle.X,h,Ink.Rule.WithAlpha(68));
        bool thermal=m.Mode==Analysis.Thermal;
        void Model(bool shadow,bool interactive)=>Draw(c,middle,scale,m.Selected,v.ModelYaw+.035*Sin(m.Time/81),v.ModelPitch+.016*Cos(m.Time/74),m.Time,v.Explosion,m.Subsystem,thermal,shadow,m.ThermalSpan,interactive?v.HitPoints:null,interactive?v.FaceBuffer:null);
        if(thermal){
            float split=(float)m.Divider*w;
            c.Save();c.ClipRect(new(0,0,split,h));Model(false,true);c.Restore();
            c.Save();c.ClipRect(new(split,0,w,h));Model(true,false);c.Restore();
            c.Line(split,0,split,h,Ink.Paper);c.Dot(split,h*.5f,7,Ink.Paper);
            c.Label("SUNLIT",12,24,11,Ink.Copper);c.Label("SHADOW",w-12,24,11,Ink.Aqua,null,SKTextAlign.Right);
            float x=(float)m.ProbeX*w,y=(float)m.ProbeY*h;c.Dot(x,y,6,Ink.Paper,true);c.Line(x-10,y,x+10,y,Ink.Paper);c.Line(x,y-10,x,y+10,Ink.Paper);
            var surface=v.FaceBuffer.LastOrDefault(f=>f.Contains(new(x,y)));
            if(surface!=null){
                double temp=surface.Temperature-(x>=split?36:0);
                c.Label($"{temp:F1} °C",Clamp(x+12,8,Max(9,w-73)),Clamp(y-8,22,h-16),12,Ink.Paper);
            }
            for(int i=0;i<100;i++)c.Box(new(12+i, h-18,13+i,h-12),ThermalColor(m.ThermalSpan*(i/99.0-.5),m.ThermalSpan));
            c.Label($"{-m.ThermalSpan/2:0} … {m.ThermalSpan/2:0} °C",120,h-10,10,Ink.Muted);
        }else{
            Model(false,true);
            int advisory=m.Condition switch{Scenario.LinkLoss=>3,Scenario.LowGeneration=>1,Scenario.Anomaly=>2,_=>-1};
            if(advisory>=0){
                foreach(var surface in v.FaceBuffer.Where(f=>f.Part==advisory))
                    c.Path(surface.Points,Ink.Copper.WithAlpha(46),1,true,true);
            }
            var hit=v.HitPoints.FirstOrDefault(p=>p.Index==m.Subsystem);float lx=w*.10f,ly=h*.22f;
            c.Path([hit.Point,new(lx+48,ly+5),new(lx,ly+5)],Ink.Copper);
            c.Dot(hit.Point.X,hit.Point.Y,3,Ink.Copper);
            c.Label(m.SubsystemNames[m.Subsystem].ToUpperInvariant(),lx,ly-3,12,Ink.Paper,Ink.Technical);
            c.Label((advisory==m.Subsystem?"ADVISORY":"NOMINAL")+"  /  "+m.Reading(PartChannel(m.Subsystem),m.Time),lx,ly+19,9,advisory==m.Subsystem?Ink.Copper:Ink.Aqua);
            c.Label(m.Exploded?"EXPLODED ASSEMBLY":"ASSEMBLED VIEW",15,h-15,10,Ink.Muted);
        }
    }
}
