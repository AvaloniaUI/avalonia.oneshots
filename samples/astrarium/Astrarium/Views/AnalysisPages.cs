using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Astrarium.Rendering;
using Astrarium.ViewModels;
using static Astrarium.ViewModels.MainViewModel;
using static System.Math;

namespace Astrarium.Views;
public partial class MainView
{
    sealed class Sample
    {
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties,typeof(Sample))]
        public Sample(string label,double value){Label=label;Value=value;}
        public string Label{get;}
        public double Value{get;}
    }
    sealed record Plot(int Channel,LineSeries Series,Border? Cursor,Grid Host, TextBlock? Stamp,double? End,int? Craft,LineSeries? Reference);
    readonly List<Plot> plots=[];
    bool annotations=true,diagramOpen=true,referenceOverlay;
    int journalPage;
    double CursorTime=>Max(0,m.Time-m.HistoryMinutes*60)+(m.Time-Max(0,m.Time-m.HistoryMinutes*60))*m.Cursor;
    static ScrollViewer Scroll(Control c)=>new(){Content=c,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
    static string ColorFor(int channel)=>new[]{"#7CDBCA","#DBA678","#A99BD3","#95BEE1","#D2BB7D","#D297AD","#86C5AD","#90ADB5"}[channel];
    void BuildSpacecraft()
    {
        foreach(var (mode,name) in new[]{(Analysis.Structure,"Assembly"),(Analysis.Systems,"Systems"),(Analysis.Power,"Power"),(Analysis.Thermal,"Thermal")}){
            var b=B(name,()=>{m.Mode=mode;BuildPage();},"outline");Active(b,m.Mode==mode);Tools(b);
        }
        if(m.Mode==Analysis.Power){
            var stack=new StackPanel{Spacing=9,Margin=new(12)};
            stack.Children.Add(Section("Illumination & shadow"));var shadow=Moving(SceneKind.Shadow);shadow.Height=154;shadow.Changed+=()=>{TickReadouts();RefreshPlots();};ToolTip.SetTip(shadow,"Drag around the orbit to inspect illumination at a different time.");stack.Children.Add(shadow);
            stack.Children.Add(Section("Power distribution"));var diagram=Moving(SceneKind.Schematic);diagram.Height=220;diagram.Pick+=i=>{m.Subsystem=i;m.Mode=Analysis.Structure;BuildPage();};stack.Children.Add(diagram);
            stack.Children.Add(PlotPanel(6,128));stack.Children.Add(PlotPanel(0,128));ContentArea.Children.Add(Scroll(stack));return;
        }
        if(m.Mode==Analysis.Systems){
            var panel=new Grid{RowDefinitions=new("*,Auto")};
            var diagram=Moving(SceneKind.Schematic);diagram.Pick+=i=>{m.Subsystem=i;BuildPage();};Add(panel,diagram);
            var footer=new StackPanel{Spacing=5,Margin=new(12,5)};
            footer.Children.Add(T(m.SubsystemNames[m.Subsystem]+"  /  "+m.Health,18,White,Serif));
            int ch=PartChannel(m.Subsystem);
            var target=B("Plot "+ChannelNames[ch]+"  →",()=>{m.Channels[ch]=true;Navigate(Workspace.Telemetry);},"copper");
            footer.Children.Add(target);Add(panel,footer,0,1);
            diagram.ChannelDropped+=(idx,p)=>{var at=diagram.TranslatePoint(p,target);if(at is { } q && new Rect(target.Bounds.Size).Contains(q)){m.Channels[idx]=true;Navigate(Workspace.Telemetry);}};
            ContentArea.Children.Add(panel);return;
        }
        var assembly=Moving(SceneKind.Assembly);assembly.Pick+=Subsystem;ContentArea.Children.Add(assembly);
        if(m.Mode==Analysis.Structure){
            var b=B(m.Exploded?"Reassemble":"Explode model",()=>{m.Exploded=!m.Exploded;BuildPage();},"copper");Tools(b);
            Tools(B(m.SubsystemNames[m.Subsystem]+"  …",()=>OpenSubsystems(),"outline"));
        }else{
            Tools(B("Range ±"+m.ThermalSpan/2+" °C",()=>{m.ThermalSpan=m.ThermalSpan==70?100:m.ThermalSpan==100?50:70;BuildPage();},"copper"));
        }
    }
    void OpenSubsystems(){
        Open("Select subsystem");Clear(SheetBody);
        foreach(var (item,i) in m.SubsystemNames.Select((s,i)=>(s,i))){
            var b=B(item,()=>{CloseSheet();Subsystem(i);},"outline");Active(b,m.Subsystem==i);SheetBody.Children.Add(b);
        }
    }
    void BuildTelemetry(){
        var stack=new StackPanel{Spacing=9,Margin=new(12)};
        var channels=new WrapPanel();
        for(int i=0;i<m.Channels.Length;i++){
            int ch=i;var b=B(ChannelNames[i],()=>{m.Channels[ch]=!m.Channels[ch];BuildPage();},"outline");
            Active(b,m.Channels[ch]);b.Margin=new(0,0,4,4);channels.Children.Add(b);
        }
        stack.Children.Add(channels);
        var plotStack=new StackPanel{Spacing=10,MinHeight=72,Background=Brush("#101726")};
        if(diagramOpen){
            var scheme=Moving(SceneKind.Schematic);scheme.Height=179;stack.Children.Add(scheme);
            scheme.Pick+=i=>{m.Channels[PartChannel(i)]=true;BuildPage();};
            scheme.ChannelDropped+=(idx,p)=>{
                var translated=scheme.TranslatePoint(p,plotStack);
                if(translated is { } q && new Rect(plotStack.Bounds.Size).Contains(q)){m.Channels[idx]=true;BuildPage();}
            };
            stack.Children.Add(T("Drag a subsystem onto the plots to add its channel.",14,Muted));
        }
        stack.Children.Add(plotStack);
        var readout=T("",12,Copper,Mono);inspectionStamp=readout;plotStack.Children.Add(readout);
        for(int i=0;i<m.Channels.Length;i++)if(m.Channels[i])plotStack.Children.Add(PlotPanel(i,128));
        if(!m.Channels.Any(v=>v))plotStack.Children.Add(T("Select a channel or drop a subsystem here.",16,Muted));
        if(annotations){
            var entry=m.Events.Where(e=>e.CraftIndex==m.Selected && e.Time<=m.Time && e.Time>=m.Time-m.HistoryMinutes*60).FirstOrDefault();
            if(entry!=null){var b=B(Clock(entry.Time,true)+"   "+entry.Title+"  →",()=>Restore(entry),"copper");plotStack.Children.Add(b);}
        }
        ContentArea.Children.Add(Scroll(stack));
        Tools(B("Window  "+m.HistoryMinutes+" min",()=>{m.HistoryMinutes=m.HistoryMinutes==45?90:m.HistoryMinutes==90?15:45;BuildPage();},"outline"));
        var a=B("Event marks",()=>{annotations=!annotations;BuildPage();},"outline");Active(a,annotations);
        var d=B("Systems diagram",()=>{diagramOpen=!diagramOpen;BuildPage();},"outline");Active(d,diagramOpen);var reference=B("Nominal overlay",()=>{referenceOverlay=!referenceOverlay;BuildPage();},"outline");Active(reference,referenceOverlay);Tools(a,d,reference);
    }
    TextBlock? inspectionStamp;
    Control PlotPanel(int ch,double height,double? end=null,int? craft=null,bool compact=false)
    {
        var panel=new StackPanel{Spacing=3};
        var caption=T(ChannelNames[ch],compact?13:16,Muted);var value=T("",12,Brush(ColorFor(ch)),Mono);
        panel.Children.Add(Pair(caption,value));
        var host=new Grid{Height=height,Background=Brush("#101726"),ClipToBounds=true};
        var chart=new CartesianChart{
            IsAnimationEnabled=false,ShowLegend=false,Background=Brush("#101726"),PlotAreaBackground=Brush("#151E30"),
            HorizontalAxis=new CategoryAxis{ShowLabels=false,ShowTickLines=false,ShowGridLines=false,ShowAxisLine=false},
            VerticalAxis=new NumericalAxis{ShowLabels=!compact,LabelFontSize=10,LabelForeground=Muted,ShowGridLines=!compact,GridLineBrush=Rule,ShowAxisLine=false,ShowTickLines=false}
        };
        var series=new LineSeries{CategoryPath=nameof(Sample.Label),ValuePath=nameof(Sample.Value),ShowMarkers=false,ShowLabels=false,
            Stroke=Brush(ColorFor(ch)),StrokeThickness=compact?1.3:1.7};
        LineSeries? reference=null;
        if(referenceOverlay && m.Page==Workspace.Telemetry){
            reference=new LineSeries{CategoryPath=nameof(Sample.Label),ValuePath=nameof(Sample.Value),Stroke=Copper,StrokeThickness=3.5,Opacity=.65,ShowMarkers=false,ShowLabels=false};
            chart.Series.Add(reference);
        }
        chart.Series.Add(series);host.Children.Add(chart);
        Border? cursor=null;
        if(end==null && !compact){
            cursor=new Border{Width=1,Background=Copper,HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false};
            host.Children.Add(cursor);
            host.SizeChanged+=(_,_)=>cursor.Margin=new(32+m.Cursor*Max(1,host.Bounds.Width-43),0,0,0);
            var touch=new Border{Background=Brushes.Transparent};host.Children.Add(touch);bool down=false;
            void Move(Point p){m.Cursor=Clamp((p.X-32)/Max(1,host.Bounds.Width-43),0,1);UpdateCursors();}
            touch.PointerPressed+=(_,e)=>{down=true;e.Pointer.Capture(touch);Move(e.GetPosition(host));e.Handled=true;};
            touch.PointerMoved+=(_,e)=>{if(down)Move(e.GetPosition(host));};
            touch.PointerReleased+=(_,e)=>{down=false;e.Pointer.Capture(null);};
            touch.PointerCaptureLost+=(_,_)=>down=false;
            cursorValues.Add((ch,value));
        }
        if(end==null && !compact && m.Page==Workspace.Telemetry && annotations){
            var marks=new Canvas{IsHitTestVisible=false,ClipToBounds=true};host.Children.Add(marks);
            eventMarks.Add((marks,host));
        }
        var stamp=end==null && !compact?T("",10,Muted,Mono):null;
        panel.Children.Add(host);if(stamp!=null)panel.Children.Add(stamp);
        if(end!=null)value.Text=m.Reading(ch,end.Value);
        plots.Add(new(ch,series,cursor,host,stamp,end,craft,reference));
        return panel;
    }
    void RefreshPlots()
    {
        if(plots.Count==0)return;
        foreach(var plot in plots){
            if(plot.End!=null && plot.Series.ItemsSource is Sample[])continue;
            double end=plot.End??m.Time,start=Max(0,end-m.HistoryMinutes*60);
            var pts=new Sample[65];
            for(int i=0;i<pts.Length;i++){
                double t=start+(end-start)*i/(pts.Length-1);
                pts[i]=new(Clock(t),m.Value(plot.Channel,t,plot.Craft));
            }
            plot.Series.ItemsSource=pts;
            if(plot.Reference!=null)plot.Reference.ItemsSource=Enumerable.Range(0,pts.Length).Select(i=>new Sample(pts[i].Label,m.Value(plot.Channel,start+(end-start)*i/(pts.Length-1),plot.Craft,true))).ToArray();
            if(plot.Stamp!=null)plot.Stamp.Text=Clock(start,true)+"  —  "+Clock(end,true)+" UTC";
        }
        foreach(var (marks,host) in eventMarks){
            marks.Children.Clear();
            double start=Max(0,m.Time-m.HistoryMinutes*60);
            foreach(var e in m.Events.Where(e=>e.CraftIndex==m.Selected && e.Time>start && e.Time<=m.Time)){
                double x=32+(e.Time-start)/Max(1,m.Time-start)*Max(1,host.Bounds.Width-43);
                var mark=new Border{Width=1,Height=Max(1,host.Bounds.Height-12),Background=Brush("#577E695A")};
                Canvas.SetLeft(mark,x);marks.Children.Add(mark);
                var tag=new Border{Width=5,Height=3,Background=Copper};Canvas.SetLeft(tag,x-3);marks.Children.Add(tag);
            }
        }
        UpdateCursors();
    }
    readonly List<(Canvas Marks,Grid Host)> eventMarks=[];
    TextBlock? networkStatus;
    void UpdateCursors(){
        foreach(var plot in plots)if(plot.Cursor!=null)plot.Cursor.Margin=new(32+m.Cursor*Max(1,plot.Host.Bounds.Width-43),0,0,0);
        foreach(var val in cursorValues)val.Text.Text=m.Reading(val.Channel,CursorTime);
        if(inspectionStamp!=null)inspectionStamp.Text="INSPECTION  /  "+Clock(CursorTime)+" UTC";
    }
    void BuildNetwork()
    {
        var stack=new StackPanel{Spacing=8,Margin=new(12)};
        var map=Moving(SceneKind.Map);map.Height=236;map.Pick+=SelectCraft;stack.Children.Add(map);
        networkStatus=T("",15,Aqua);
        stack.Children.Add(Pair(Section("Ground contacts"),networkStatus));
        stack.Children.Add(PlotPanel(3,105));
        foreach(var ct in m.Contacts[m.Selected]){
            var s=Stations[ct.StationIndex];
            var b=B(s.Name,()=>{m.Time=ct.Start;m.GroundTrack=true;m.Playing=false;Navigate(Workspace.Orbit);},"fleet","outline");
            var time=T(Clock(ct.Start,true)+"–"+Clock(ct.End,true),11,Copper,Mono);
            b.Content=Pair(T(s.Name+"  /  "+s.Code,17,White),time);stack.Children.Add(b);
        }
        ContentArea.Children.Add(Scroll(stack));Tools(B("Ground track  →",()=>{m.GroundTrack=true;Navigate(Workspace.Orbit);},"outline"));
    }
    void Restore(MissionEvent e){
        m.Selected=e.CraftIndex;m.Time=e.Time;m.Condition=e.Scenario;m.Playing=false;m.Camera=Perspective.Spacecraft;m.GroundTrack=false;m.Channels[e.Channel]=true;
        BuildFleet();Navigate(Workspace.Orbit);
    }
    void BuildJournal()
    {
        var events=m.Events.FindAll(e=>e.CraftIndex==m.Selected);int pageCount=(events.Count+4)/5;journalPage=Clamp(journalPage,0,Max(0,pageCount-1));
        var body=new StackPanel{Spacing=12,Margin=new(17,12)};
        foreach(var e in events.Skip(journalPage*5).Take(5)){
            var button=B(e.Title,()=>Restore(e),"fleet");
            var content=new StackPanel{Spacing=3};
            content.Children.Add(Pair(T(e.Title,22,White,Serif),T(Clock(e.Time,true),12,Copper,Mono)));
            var note=T(e.Detail,15,Muted);note.TextWrapping=TextWrapping.Wrap;content.Children.Add(note);
            content.Children.Add(PlotPanel(e.Channel,35,e.Time,e.CraftIndex,true));button.Content=content;
            body.Children.Add(button);body.Children.Add(Line());
        }
        ContentArea.Children.Add(Scroll(body));
        var prev=B("Newer",()=>{journalPage--;BuildPage();},"outline");prev.IsEnabled=journalPage>0;
        var next=B("Older",()=>{journalPage++;BuildPage();},"outline");next.IsEnabled=journalPage<pageCount-1;Tools(prev,next);
    }
}
