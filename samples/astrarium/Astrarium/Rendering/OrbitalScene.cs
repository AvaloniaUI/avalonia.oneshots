using System.Numerics;
using Astrarium.ViewModels;
using SkiaSharp;
using static System.Math;
using static Astrarium.ViewModels.MainViewModel;

namespace Astrarium.Rendering;

internal static class OrbitalScene
{
    static SKBitmap Load(string file){using var s=Ink.Resource(file);return SKBitmap.Decode(s);}
    static readonly SKBitmap Surface=Load("Earth.jpg"), Night=Load("Lights.png"), Map=Load("Atlas.jpg");
    static readonly SKShader DayShader=Surface.ToShader(SKShaderTileMode.Repeat,SKShaderTileMode.Clamp,new SKSamplingOptions(SKFilterMode.Linear)),
        NightShader=Night.ToShader(SKShaderTileMode.Repeat,SKShaderTileMode.Clamp,new SKSamplingOptions(SKFilterMode.Linear));
    // The pixel shader maps a unit disc onto a sphere. The same inertial basis projects every orbit.
    static readonly SKRuntimeEffect GlobeShader=SKRuntimeEffect.CreateShader("""
        uniform shader surface;
        uniform shader night;
        uniform float3 east;
        uniform float3 north;
        uniform float3 pole;
        uniform float3 solar;
        uniform float rotation;
        half4 main(float2 p) {
            float z = sqrt(max(0.0, 1.0-dot(p,p)));
            float3 n = normalize(east*p.x - north*p.y + pole*z);
            float lon = atan(n.z,n.x)-rotation;
            float2 uv = float2((lon/6.2831853+.5)*2048., (.5-asin(clamp(n.y,-1.,1.))/3.14159265)*1024.);
            half3 terrain = surface.eval(uv).rgb;
            float light = dot(n,solar);
            float day = smoothstep(-.13,.52,light);
            half3 col = terrain*(.075+.96*day) + half3(.012,.022,.046)*(1.-day);
            col += half3(.99,.66,.30)*night.eval(uv).r*(1.-day)*1.1;
            float air = pow(1.-z,3.6)*(.28+.55*smoothstep(-.5,.6,light));
            return half4(mix(col,half3(.37,.67,.92),air),1.);
        }
        """,out var shaderError) ?? throw new InvalidOperationException(shaderError);
    static readonly SKRuntimeEffectChildren Children = new(GlobeShader){["surface"]=DayShader,["night"]=NightShader};
    static readonly (float X,float Y,float R,byte Alpha)[] Stars=MakeStars();
    static (float,float,float,byte)[] MakeStars()
    {
        var rng=new Random(331);
        return Enumerable.Range(0,560).Select(_=>((float)rng.NextDouble(),(float)rng.NextDouble(),(float)(.27+Pow(rng.NextDouble(),4)*.85),(byte)rng.Next(34,160))).ToArray();
    }
    public static void Sky(SKCanvas c,float w,float h)
    {
        using var gradient=SKShader.CreateRadialGradient(new(w*.47f,h*.53f),Max(w*.78f,h),[new(22,32,51),new(10,15,30),new(9,13,24)],[0,.63f,1],SKShaderTileMode.Clamp);
        using var fill=new SKPaint{Shader=gradient};c.DrawRect(0,0,w,h,fill);
        using var dot=Ink.Paint(Ink.Paper);
        foreach(var s in Stars){dot.Color=new SKColor(191,207,220,s.Alpha);c.DrawCircle(s.X*w,s.Y*h,s.R,dot);}
    }
    internal readonly record struct Frame(SKPoint Center,float R,Vector3 East,Vector3 North,Vector3 Pole)
    {
        public Vector3 Project(Vector3 p) => new(Center.X+Vector3.Dot(p,East)*R,Center.Y-Vector3.Dot(p,North)*R,Vector3.Dot(p,Pole));
    }
    internal static Frame Camera(float w,float h,SceneView v)
    {
        float a=(float)v.Longitude,b=(float)v.Latitude;
        Vector3 north=new(-MathF.Cos(a)*MathF.Sin(b),MathF.Cos(b),-MathF.Sin(a)*MathF.Sin(b));
        Vector3 pole=new(MathF.Cos(a)*MathF.Cos(b),MathF.Sin(b),MathF.Sin(a)*MathF.Cos(b));
        return new(new(w*.5f+(float)v.PanX,h*.51f+(float)v.PanY),Min(w*.355f,h*.376f)*(float)v.Zoom,new(-MathF.Sin(a),0,MathF.Cos(a)),north,pole);
    }
    static float[] Components(Vector3 v)=>[v.X,v.Y,v.Z];
    internal static void Earth(SKCanvas c,Frame f,double t)
    {
        var pt=f.Center;float r=f.R;
        using var bloom=SKShader.CreateRadialGradient(pt,r*1.10f,[new(57,104,171,0),new(80,146,210,65),new(55,103,163,18),new(38,65,110,0)],[0,.906f,.926f,1],SKShaderTileMode.Clamp);
        using(var p=new SKPaint{Shader=bloom})c.DrawCircle(pt,r*1.1f,p);
        using var uniforms=new SKRuntimeEffectUniforms(GlobeShader) {["east"]=Components(f.East),["north"]=Components(f.North),["pole"]=Components(f.Pole),["solar"]=Components(Sun),["rotation"]=(float)Rotation(t)};
        using var shader=GlobeShader.ToShader(uniforms,Children);
        c.Save();c.Translate(pt.X,pt.Y);c.Scale(r);
        using var paint=new SKPaint{Shader=shader,IsAntialias=true};c.DrawCircle(0,0,1,paint);c.Restore();
    }
    static Vector3 Geo(double lon,double lat) => new((float)(Cos(lat)*Cos(lon)),(float)Sin(lat),(float)(Cos(lat)*Sin(lon)));
    static void Curve(SKCanvas c,Frame f,Func<double,Vector3> point,double from,double to,int steps,SKColor color,float width=1)
    {
        using var path=new SKPath();bool pen=false;
        for(int j=0;j<=steps;j++){
            var p=f.Project(point(from+(to-from)*j/steps));
            float dx=(p.X-f.Center.X)/f.R,dy=(p.Y-f.Center.Y)/f.R;
            if(p.Z<0 && dx*dx+dy*dy<1){pen=false;continue;}
            if(pen)path.LineTo(p.X,p.Y);else path.MoveTo(p.X,p.Y);pen=true;
        }
        using var ink=Ink.Paint(color,true,width);c.DrawPath(path,ink);
    }
    static float OrbitScale(int i)=>(float)(1.23+Fleet[i].Altitude/3800);
    public static void Globe(SKCanvas c,float w,float h,SceneView v)
    {
        var m=v.Model;var f=Camera(w,h,v);var center=f.Center;float r=f.R;
        Sky(c,w,h);
        // Etched plate surrounding the sphere.
        float ring=r*1.62f;
        for(int i=0;i<180;i++){
            double a=i*Tau/180;float cs=(float)Cos(a),sn=(float)Sin(a),len=i%15==0?8:i%5==0?5:2;
            c.Line(center.X+cs*ring,center.Y+sn*ring,center.X+cs*(ring+len),center.Y+sn*(ring+len),Ink.Rule.WithAlpha((byte)(i%5==0?145:82)));
        }
        c.Dot(center.X,center.Y,ring,Ink.Rule.WithAlpha(80),true);
        if(m.ShowPlane){
            var boundary=Enumerable.Range(0,120).Select(k=>f.Project(Position(m.Selected,m.Time+m.Ship.Period*k/120)*OrbitScale(m.Selected))).Select(p=>new SKPoint(p.X,p.Y)).ToArray();
            c.Path(boundary,SKColor.Parse(m.Ship.Color).WithAlpha(32),1,true,true);
        }
        Earth(c,f,m.Time);
        if(m.Grid){
            for(int lat=-60;lat<90;lat+=30){double b=lat*Rad;Curve(c,f,x=>Geo(x,b)*1.004f,0,Tau,160,Ink.Muted.WithAlpha((byte)(lat==0?145:72)));}
            for(int lon=-180;lon<180;lon+=30){double a=lon*Rad+Rotation(m.Time);Curve(c,f,x=>Geo(a,x)*1.004f,-PI/2,PI/2,80,Ink.Muted.WithAlpha(60));}
        }
        var labels=new List<SKRect>();
        for(int i=0;i<Fleet.Length;i++){
            if(m.Isolate && m.Selected!=i)continue;
            var craft=Fleet[i];float scale=OrbitScale(i);var color=SKColor.Parse(craft.Color);
            double period=craft.Period,time=m.Time;
            Vector3 P(double t)=>Position(i,t)*scale;
            bool selected=m.Selected==i;
            if(m.Tracks || m.ShowPlane && selected){
                Curve(c,f,P,time-period*.5,time+period*.5,240,color.WithAlpha((byte)(m.HighlightFleet?225:selected?172:110)),m.HighlightFleet?2:selected?1.5f:1);
                Curve(c,f,P,time-period*.17,time,64,color.WithAlpha(225),selected?2.2f:1.45f);
                for(int j=1;j<=8;j++){
                    var proj=f.Project(P(time+j*period*.025));
                    if(proj.Z>0)c.Dot(proj.X,proj.Y,j==4?2.2f:1.2f,color.WithAlpha(160));
                }
                var arrow=f.Project(P(time+period*.12));var next=f.Project(P(time+period*.121));
                if(arrow.Z>0){var dir=Vector2.Normalize(new(next.X-arrow.X,next.Y-arrow.Y));var side=new Vector2(-dir.Y,dir.X);c.Path([new(arrow.X-dir.X*6+side.X*2,arrow.Y-dir.Y*6+side.Y*2),new(arrow.X,arrow.Y),new(arrow.X-dir.X*6-side.X*2,arrow.Y-dir.Y*6-side.Y*2)],color);}
            }
            var p=f.Project(P(time));float dx=p.X-center.X,dy=p.Y-center.Y;
            if(p.Z<0 && dx*dx+dy*dy<r*r)continue;
            if(m.ShowPlane && selected){
                var foot=f.Project(Position(i,time));c.Line(p.X,p.Y,foot.X,foot.Y,Ink.Copper);
                c.Label(craft.Altitude+" km",foot.X+4,foot.Y,10,Ink.Paper);
            }
            v.HitPoints.Add((new(p.X,p.Y),i));
            c.Dot(p.X,p.Y,m.HighlightFleet?11:selected?10:6,color.WithAlpha(45));c.Dot(p.X,p.Y,selected?5:3,color);c.Dot(p.X,p.Y,selected?8:5,color.WithAlpha(190),true);
            if(!m.Markers)continue;
            float labelW=selected?96:77;
            float lx=Clamp(p.X+(p.X>w*.76?-labelW-16:16),5,Max(6,w-labelW-5)),ly=Clamp(p.Y-24,20,h-18);
            SKRect rect=new(lx-5,ly-13,lx+labelW,ly+6);
            if(labels.Any(other=>other.IntersectsWith(rect))){ly+=36;rect.Offset(0,36);}
            labels.Add(rect);c.Line(p.X,p.Y,lx+4,ly,color.WithAlpha(150));
            c.Box(rect,new(13,23,38,235));c.Box(rect,color.WithAlpha(82),true);
            c.Label(craft.Name.ToUpperInvariant(),lx+3,ly+1,selected?12:11,color,Ink.Technical);
            c.Label(craft.Plane,lx+labelW-8,ly+1,9,Ink.Muted,null,SKTextAlign.Right);
        }
        if(!m.Immersive){
            c.Label("ECI  /  J2000",16,h-15,9,Ink.Muted);
            if(w>540){
                var sub=GroundPosition(m.Selected,m.Time);
                c.Label($"{Abs(sub.Lat):F2}° {(sub.Lat<0?"S":"N")}   {Abs(sub.Lon):F2}° {(sub.Lon<0?"W":"E")}",16,h-31,10,Ink.Paper);
            }
            c.Label("ORBIT RADII ENLARGED",w-16,h-15,9,Ink.Muted,null,SKTextAlign.Right);
        }
    }
    static SKPoint MapPoint(double lat,double lon,SKRect rect)=>new(rect.Left+(float)((lon+180)/360)*rect.Width,rect.Top+(float)((90-lat)/180)*rect.Height);
    public static void Ground(SKCanvas c,float w,float h,SceneView v,bool network=false)
    {
        var m=v.Model;Sky(c,w,h);
        float mapH=Min(h*.82f,w*.60f);var rect=new SKRect(0,(h-mapH)/2,w,(h+mapH)/2);
        c.DrawBitmap(Map,rect);
        for(int a=-150;a<180;a+=30){var pt=MapPoint(0,a,rect);c.Line(pt.X,rect.Top,pt.X,rect.Bottom,Ink.Muted.WithAlpha(45));c.Label(a+"°",pt.X+3,rect.Bottom-5,9,Ink.Muted);}
        for(int b=-60;b<=60;b+=30){var pt=MapPoint(b,0,rect);c.Line(0,pt.Y,w,pt.Y,Ink.Muted.WithAlpha(65));c.Label(b+"°",3,pt.Y-3,9,Ink.Muted);}
        c.Save();c.ClipRect(rect);
        for(int i=0;i<Fleet.Length;i++){
            if(m.Isolate && i!=m.Selected)continue;
            var color=SKColor.Parse(Fleet[i].Color);SKPoint? last=null;
            if(m.Tracks)for(int k=-80;k<=80;k++){
                var pos=GroundPosition(i,m.Time+k*Fleet[i].Period/120);var pt=MapPoint(pos.Lat,pos.Lon,rect);
                if(last is SKPoint l && Abs(pt.X-l.X)<w/2)c.Line(l.X,l.Y,pt.X,pt.Y,color.WithAlpha((byte)(k<0?145:82)),i==m.Selected?1.8f:1);
                last=pt;
            }
            var now=GroundPosition(i,m.Time);var p=MapPoint(now.Lat,now.Lon,rect);
            double cap=Acos(6371/(6371+Fleet[i].Altitude)),lat=now.Lat*Rad;
            var footprint=new List<SKPoint>();
            for(int k=0;k<=72;k++){
                double a=k*Tau/72,b=Asin(Sin(lat)*Cos(cap)+Cos(lat)*Sin(cap)*Cos(a));
                double lon=now.Lon+Atan2(Sin(a)*Sin(cap)*Cos(lat),Cos(cap)-Sin(lat)*Sin(b))/Rad;
                footprint.Add(MapPoint(b/Rad,lon,rect));
            }
            for(int shift=-1;shift<=1;shift++){c.Save();c.Translate(shift*w,0);c.Path(footprint,color.WithAlpha(18),1,true,true);c.Path(footprint,color.WithAlpha(110),1,true);c.Restore();}
            c.Dot(p.X,p.Y,4,color);v.HitPoints.Add((p,i));
            if(m.Markers)c.Label(Fleet[i].Name,p.X+7,p.Y-5,12,color,Ink.Technical);
        }
        foreach(var s in Stations){
            var p=MapPoint(s.Latitude,s.Longitude,rect);c.Box(new(p.X-2,p.Y-2,p.X+2,p.Y+2),Ink.Copper);
            if(network)c.Label(s.Code,p.X+5,p.Y+11,10,Ink.Copper);
        }
        c.Restore();
    }
}
