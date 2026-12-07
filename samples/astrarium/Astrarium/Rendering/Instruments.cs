using SkiaSharp;
using Astrarium.ViewModels;
using static System.Math;
using static Astrarium.ViewModels.MainViewModel;

namespace Astrarium.Rendering;

internal static class Instruments
{
    public static void Emblem(SKCanvas c,float w,float h)
    {
        float s=Min(w,h)/44; c.Save();c.Translate(w/2,h/2);c.Scale(s);
        c.Dot(0,0,16,Ink.Copper,true);c.Dot(0,0,12,Ink.Copper.WithAlpha(155),true);
        c.Save();c.RotateDegrees(-34);
        using(var p=Ink.Paint(Ink.Copper,true,1.25f))c.DrawOval(new SKRect(-21,-7,21,7),p);
        c.Restore();c.Line(0,-20,0,20,Ink.Copper.WithAlpha(145));c.Line(-20,0,20,0,Ink.Copper.WithAlpha(145));
        c.Path([new(0,-11),new(2,-2),new(8,0),new(2,2),new(0,11),new(-2,2),new(-8,0),new(-2,-2)],Ink.Copper,1,true,true);
        c.Dot(13,-9,2,Ink.Paper);c.Restore();
    }
    public static void Schematic(SKCanvas c,float w,float h,SceneView v)
    {
        var m=v.Model;OrbitalScene.Sky(c,w,h);
        bool power=m.Mode==Analysis.Power && m.Page==Workspace.Spacecraft;
        int[] parts=power?[1,0,5,6]:m.Selected switch{1=>[6,2,5,3,1,0,4],2=>[6,5,2,1,0,4,3],3=>[3,6,5,0,1,2,4],_=>[1,0,2,3,4,5,6]};
        var center=new SKPoint(w*.5f,h*.5f);
        float rx=Min(w*.34f,270),ry=Max(15,Min(h*.32f,h*.5f-47));
        c.Dot(center.X,center.Y,Min(rx,ry)*.65f,Ink.Rule,true);
        for(int k=0;k<parts.Length;k++){
            int part=parts[k];double a=k*Tau/parts.Length-PI*.5;
            float px=center.X+rx*(float)Cos(a),py=center.Y+ry*(float)Sin(a);var p=new SKPoint(px,py);
            var bend=new SKPoint(center.X+(px-center.X)*.65f,py);
            bool warning=(m.Condition==Scenario.Anomaly && part==2)||(m.Condition==Scenario.LinkLoss && part==3)||(m.Condition==Scenario.LowGeneration && part==1);
            var color=warning?Ink.Copper:Ink.Aqua;
            c.Path([center,bend,p],color.WithAlpha(115),1.3f);
            float frac=(float)Wrap(m.Time/(8+k)+k*.17,1);
            var dot=frac<.65?new SKPoint(center.X+(bend.X-center.X)*frac/.65f,center.Y+(bend.Y-center.Y)*frac/.65f):new(bend.X+(px-bend.X)*(frac-.65f)/.35f,py);
            c.Dot(dot.X,dot.Y,2.7f,color);
            c.Dot(px,py,13,new(18,32,47));c.Dot(px,py,13,color,true);c.Label((part+1).ToString("00"),px,py+4,10,color,null,SKTextAlign.Center);
            c.Label(m.SubsystemNames[part],px,py+29,w<400?12:16,Ink.Paper,Ink.Technical,SKTextAlign.Center);
            c.Label(m.Reading(PartChannel(part),m.Time),px,py+43,9,color,null,SKTextAlign.Center);v.HitPoints.Add((p,part));
        }
        SpacecraftScene.Draw(c,center,Min(rx,ry)*.23f,m.Selected,-.67,.44,m.Time);
        if(power){
            float x=16,y=16;double illum=Light(m.Selected,m.Time);
            c.Dot(x+6,y+5,5,illum>.5?Ink.Copper:Ink.Muted);c.Label(illum>.5?"SUNLIT ARC":"EARTH SHADOW",x+18,y+9,10,Ink.Paper);
            c.Label($"{illum*100:0}% ILLUMINATION",x,y+26,9,Ink.Muted);
        }
    }
    public static void Timeline(SKCanvas c,float w,float h,SceneView v)
    {
        var m=v.Model;float label=w>640?91:0,end=w-10,plot=end-label;
        float X(double time)=>label+(float)(time/Duration)*plot;
        float lane=(h-23)/3f;
        int steps=w<550?4:w<900?8:16;
        for(int i=0;i<=steps;i++){
            float x=label+plot*i/steps;c.Line(x,16,x,h,Ink.Rule.WithAlpha(135));
            if(i<steps)c.Label(Clock(Duration*i/steps,true),x+4,10,9,Ink.Muted);
        }
        string[] names=["ORBIT","ECLIPSE","CONTACT"];
        for(int j=0;j<3;j++){
            float y=21+j*lane;
            if(label>0)c.Label(names[j],2,y+lane*.67f,9,Ink.Muted);
            c.Box(new(label,y+2,end,y+lane-2),new(34,45,61,160));
        }
        for(double t=0;t<Duration;t+=m.Ship.Period){
            float x=X(t),x2=X(Min(Duration,t+m.Ship.Period));c.Box(new(x+1,23,x2-1,19+lane),new(49,78,84));
            c.Label("REV "+(4821+(int)(t/m.Ship.Period)),x+4,21+lane*.72f,9,Ink.Aqua);
        }
        for(int i=0;i<240;i++){
            double t=i*Duration/240;
            if(Light(m.Selected,t)<.5)c.Box(new(X(t),23+lane,X(t+Duration/240)+.2f,19+2*lane),new(92,81,120));
        }
        foreach(var ct in m.Contacts[m.Selected]){
            float x=X(ct.Start),x2=X(ct.End);c.Box(new(x,23+2*lane,x2,19+3*lane),new(129,93,69));
            if(x2-x>23)c.Label(Stations[ct.StationIndex].Code,x+3,21+lane*2.73f,9,Ink.Paper);
        }
        float cursor=X(m.Time);c.Line(cursor,1,cursor,h,Ink.Copper,1.6f);c.Path([new(cursor-4,0),new(cursor+4,0),new(cursor,6)],Ink.Copper,1,true,true);
    }
    public static void Shadow(SKCanvas c,float w,float h,SceneView v)
    {
        var m=v.Model; OrbitalScene.Sky(c,w,h);
        float cx=w*.50f,cy=h*.5f,r=Min(w*.1f,h*.34f);
        float radius=r*(float)((6371+m.Ship.Altitude)/6371);
        c.Box(new(cx,cy-r,w,cy+r),new(58,52,78,145));
        for(int j=-2;j<=2;j++)c.Line(8,cy+j*r*.36f,cx-r,cy+j*r*.36f,Ink.Copper.WithAlpha(125));
        c.Dot(cx,cy,radius,Ink.Muted,true);
        var east=-Sun;
        var pole=System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(east,System.Numerics.Vector3.UnitY));
        var north=System.Numerics.Vector3.Cross(pole,east);
        OrbitalScene.Earth(c,new(new(cx,cy),r,east,north,pole),m.Time);
        var position=Position(m.Selected,m.Time);
        double cosine=System.Numerics.Vector3.Dot(position,Sun);
        var later=Position(m.Selected,m.Time+1);
        double sense=System.Numerics.Vector3.Dot(later,Sun)>cosine?1:-1;
        float px=cx-(float)cosine*radius,py=cy+(float)(sense*Sqrt(Max(0,1-cosine*cosine)))*radius;
        c.Dot(px,py,5,Ink.Aqua);c.Label(m.Ship.Code,Clamp(px+9,12,Max(13,w-65)),py-5,10,Ink.Aqua);
        c.Label("SUNLIGHT",12,16,10,Ink.Copper);c.Label("UMBRA",w-12,16,10,Ink.Muted,null,SKTextAlign.Right);
    }
}
