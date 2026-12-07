using Avalonia.Platform;
using SkiaSharp;

namespace Astrarium.Rendering;

internal static class Ink
{
    internal static readonly SKColor Paper = SKColor.Parse("#E5E5DD"), Muted = SKColor.Parse("#91A1B5"),
        Copper = SKColor.Parse("#C99D76"), Aqua = SKColor.Parse("#72D9C7"), Rule = SKColor.Parse("#394456");
    internal static Stream Resource(string name) => AssetLoader.Open(new Uri("avares://Astrarium/Assets/"+name));
    static SKTypeface Typeface(string name){using var s=Resource("Fonts/"+name+".ttf");return SKTypeface.FromStream(s);}
    internal static readonly SKTypeface Technical=Typeface("BarlowCondensed-Medium"), Mono=Typeface("IBMPlexMono-Regular"), Serif=Typeface("Spectral-Regular");
    internal static SKPaint Paint(SKColor color,bool stroke=false,float width=1) => new(){Color=color, IsAntialias=true,Style=stroke?SKPaintStyle.Stroke:SKPaintStyle.Fill,StrokeWidth=width};
    internal static void Line(this SKCanvas c,float x,float y,float u,float v,SKColor color,float width=1)
    {using var p=Paint(color,true,width);c.DrawLine(x,y,u,v,p);}
    internal static void Label(this SKCanvas c,string text,float x,float y,float size,SKColor color,SKTypeface? face=null,SKTextAlign align=SKTextAlign.Left)
    {using var p=Paint(color);using var font=new SKFont(face??Mono,size);c.DrawText(text,x,y,align,font,p);}
    internal static void Dot(this SKCanvas c,float x,float y,float r,SKColor color,bool outline=false)
    {using var p=Paint(color,outline);c.DrawCircle(x,y,r,p);}
    internal static void Box(this SKCanvas c,SKRect rect,SKColor color,bool outline=false)
    {using var p=Paint(color,outline);c.DrawRect(rect,p);}
    internal static void Path(this SKCanvas c,IReadOnlyList<SKPoint> points,SKColor color,float width=1,bool close=false,bool fill=false)
    {
        if(points.Count<2)return;
        using var path=new SKPath();path.MoveTo(points[0]);
        for(int i=1;i<points.Count;i++)path.LineTo(points[i]);
        if(close)path.Close();
        using var paint=Paint(color,!fill,width);c.DrawPath(path,paint);
    }
}
