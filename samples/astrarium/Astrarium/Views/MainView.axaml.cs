using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Astrarium.Rendering;
using Astrarium.ViewModels;
using static Astrarium.ViewModels.MainViewModel;
using static System.Math;

namespace Astrarium.Views;

public partial class MainView : UserControl
{
    readonly MainViewModel m=new();
    static readonly FontFamily Serif=Font("Spectral"), Tech=Font("Barlow Condensed"), Mono=Font("IBM Plex Mono");
    static FontFamily Font(string name)=>new("avares://Astrarium/Assets/Fonts#"+name);
    static readonly IBrush White=Brush("#E5E5DE"),Muted=Brush("#9AA7B8"),Copper=Brush("#D3A682"),Aqua=Brush("#7ADAC9"),Rule=Brush("#363E4E");
    static IBrush Brush(string hex)=>new SolidColorBrush(Color.Parse(hex));
    SceneView orbit=null!,timeline=null!;
    readonly List<SceneView> activeScenes=[];
    readonly List<(int Channel,TextBlock Text)> live=[];
    readonly List<(int Channel,TextBlock Text)> cursorValues=[];
    readonly List<(Button Button,Workspace Page)> navigation=[];
    DispatcherTimer? timer;
    readonly Stopwatch elapsed=new();
    double last,labelsAt,graphsAt,edgeUntil;
    bool nearEdge;
    Button play=null!,speed=null!;
    StackPanel floatControls=null!;
    TextBlock timeLabel=null!;
    string sheet="";
    static readonly int[] Rates=[1,10,60,240];
    public MainView()
    {
        InitializeComponent();DataContext=m;
        BrandMark.Content=Scene(SceneKind.Emblem);
        foreach(var (page,label) in new[]{(Workspace.Orbit,"Observatory"),(Workspace.Spacecraft,"Spacecraft"),(Workspace.Telemetry,"Telemetry"),(Workspace.Network,"Network"),(Workspace.Journal,"Journal")}){
            var btn=B(label,()=>Navigate(page),"nav");WideNav.Children.Add(btn);navigation.Add((btn,page));
        }
        HeaderActions.Children.Add(B("Menu",()=>Open("Navigation"),"compact","outline"));
        HeaderActions.Children.Add(B("Sim lab",()=>Open("Simulation lab"),"copper"));
        timeLabel=T("",14,Copper,Mono);Transport.Children.Add(timeLabel);
        play=B("Pause",TogglePlay,"outline");speed=B("1×",CycleSpeed,"outline");
        Transport.Children.Add(play);Transport.Children.Add(speed);
        timeline=Scene(SceneKind.Timeline);timeline.Changed+=TickReadouts;TimelineHost.Children.Add(timeline);
        Dismiss.Click+=(_,_)=>CloseSheet();
        Overlay.PointerPressed+=(_,e)=>{if(e.Source==Overlay)CloseSheet();};
        orbit=Scene(SceneKind.Orbit);orbit.Pick+=SelectCraft;orbit.Changed+=TickReadouts;
        orbit.Motion+=p=>{
            if(!m.Immersive)return;
            nearEdge=p.X<70 || p.Y<70 || p.X>orbit.Bounds.Width-70 || p.Y>orbit.Bounds.Height-70;
            if(nearEdge){edgeUntil=elapsed.Elapsed.TotalSeconds+2.6;floatControls.IsVisible=true;}
        };
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){if(Overlay.IsVisible)CloseSheet();else if(m.Immersive)Immersive(false);e.Handled=true;}};
        ContentArea.Transitions = new Avalonia.Animation.Transitions {
            new Avalonia.Animation.DoubleTransition { Property=OpacityProperty, Duration=TimeSpan.FromMilliseconds(175) }
        };
        BuildFleet();BuildInspector();BuildPage();
        AttachedToVisualTree+=(_,_)=>{
            elapsed.Restart();last=labelsAt=graphsAt=0;timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
            timer.Tick+=Tick;timer.Start();
        };
        DetachedFromVisualTree+=(_,_)=>{timer?.Stop();timer=null;};
    }
    static TextBlock T(string text,double size,IBrush? color=null,FontFamily? face=null)
        =>new(){Text=text,FontSize=size,Foreground=color??White,FontFamily=face??Tech,VerticalAlignment=VerticalAlignment.Center};
    static TextBlock Section(string text){var t=T(text.ToUpperInvariant(),12,Copper);t.LetterSpacing=1.65;return t;}
    static Border Line()=>new(){Height=1,Background=Rule,Margin=new(0,3)};
    static StackPanel Row(int spacing=6)=>new(){Orientation=Orientation.Horizontal,Spacing=spacing,VerticalAlignment=VerticalAlignment.Center};
    static Button B(string text,Action action,params string[] classes){
        var button=new Button{Content=text};foreach(string c in classes)button.Classes.Add(c);
        AutomationProperties.SetName(button,text);button.Click+=(_,_)=>action();return button;
    }
    static void Active(Button b,bool selected){b.Classes.Set("selected",selected);}
    static void Add(Grid g,Control v,int col=0,int row=0){Grid.SetColumn(v,col);Grid.SetRow(v,row);g.Children.Add(v);}
    static Grid Pair(Control left, Control right){
        var grid=new Grid{ColumnDefinitions=new("*,Auto")};Add(grid,left);Add(grid,right,1);return grid;
    }
    static Grid KV(string label,TextBlock val)=>Pair(T(label,15,Muted),val);
    SceneView Scene(SceneKind kind)=>new(){Kind=kind,Model=m};
    SceneView Moving(SceneKind kind){var s=Scene(kind);activeScenes.Add(s);return s;}
    static void Clear(Panel p)=>p.Children.Clear();
    void Tick(object? sender,EventArgs args)
    {
        double now=elapsed.Elapsed.TotalSeconds,dt=Max(0,now-last);last=now;
        if(m.Playing)m.Time=Wrap(m.Time+dt*m.Rate,Duration);
        foreach(var s in activeScenes)s.Animate(Min(dt,.15));
        if(m.Immersive && !nearEdge && !floatControls.IsPointerOver && now>edgeUntil)floatControls.IsVisible=false;
        if(now>=labelsAt){TickReadouts();labelsAt=now+.25;}
        if(now>=graphsAt){RefreshPlots();graphsAt=now+1.5;}
    }
    void TickReadouts()
    {
        timeLabel.Text=Clock(m.Time)+" UTC";play.Content=m.Playing?"Pause":"Play";speed.Content=m.Rate+"×";
        Status.Text="●  "+(m.Playing?"Simulation running":"Simulation paused")+"    /    "+m.Ship.Code;
        foreach(var entry in live)entry.Text.Text=m.Reading(entry.Channel,m.Time);
        foreach(var pair in cursorValues)pair.Text.Text=m.Reading(pair.Channel,CursorTime);
        if(networkStatus!=null){
            var ct=m.Contacts[m.Selected].FirstOrDefault(c=>m.Time>=c.Start && m.Time<c.End);
            networkStatus.Text=m.Condition==Scenario.LinkLoss?"Interrupted":ct==null?"Between contacts":"Connected · "+Stations[ct.StationIndex].Name;
        }
        timeline.InvalidateVisual();
    }
    void TogglePlay(){m.Playing=!m.Playing;TickReadouts();if(sheet=="Simulation lab")Open(sheet);}
    void CycleSpeed(){m.Rate=Rates[(Array.IndexOf(Rates,(int)m.Rate)+1)%Rates.Length];TickReadouts();if(sheet=="Simulation lab")Open(sheet);}
    void SelectCraft(int index){
        m.Selected=index;
        if(m.Immersive){m.Camera=Perspective.Spacecraft;BuildFleet();BuildInspector();return;}
        CloseSheet();BuildFleet();BuildInspector();BuildPage();
    }
    void Navigate(Workspace page){
        CloseSheet();m.Page=page;BuildPage();BuildInspector();
        ContentArea.Opacity=.65;
        Dispatcher.UIThread.Post(()=>ContentArea.Opacity=1,DispatcherPriority.Background);
    }
    void Subsystem(int part){m.Subsystem=part;BuildPage();BuildInspector();}
    void BuildFleet(){
        Clear(FleetRail);PopulateFleet(FleetRail);
    }
    void PopulateFleet(StackPanel root){
        root.Children.Add(Pair(Section("Constellation"),T("04",12,Muted,Mono)));
        foreach(var (craft,i) in Fleet.Select((s,i)=>(s,i))){
            var b=B(craft.Name,()=>SelectCraft(i),"fleet");Active(b,m.Selected==i);
            var g=new Grid{ColumnDefinitions=new("44,*,Auto")};
            var pic=Scene(SceneKind.Portrait);pic.PortraitId=i;pic.Width=43;pic.Height=37;Add(g,pic);
            var title=new StackPanel{Spacing=1,Margin=new(6,0,0,0)};
            title.Children.Add(T(craft.Name,20,White,Serif));title.Children.Add(T(craft.Role,13,Muted));Add(g,title,1);
            Add(g,T("•",17,Brush(craft.Color)),2);b.Content=g;root.Children.Add(b);
        }
        root.Children.Add(Line());root.Children.Add(Section("Orbital layers"));
        void Toggle(string label,Func<bool> get,Action toggle){
            var check=new CheckBox{Content=label,IsChecked=get(),FontFamily=Tech,FontSize=15,Foreground=Muted,MinHeight=26,Padding=new(4,0)};
            check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==get())return;toggle();orbit.InvalidateVisual();};root.Children.Add(check);
        }
        Toggle("Orbital paths",()=>m.Tracks,()=>m.Tracks=!m.Tracks);
        Toggle("Spacecraft labels",()=>m.Markers,()=>m.Markers=!m.Markers);
        Toggle("Reference grid",()=>m.Grid,()=>m.Grid=!m.Grid);
        Toggle("Selected orbital plane",()=>m.ShowPlane,()=>m.ShowPlane=!m.ShowPlane);
        Toggle("Highlight constellation",()=>m.HighlightFleet,()=>m.HighlightFleet=!m.HighlightFleet);
        Toggle("Isolate spacecraft",()=>m.Isolate,()=>m.Isolate=!m.Isolate);
        root.Children.Add(Line());root.Children.Add(Section("Reference frame"));
        foreach(var (frame,name) in new[]{(Perspective.Earth,"Earth-centred"),(Perspective.Spacecraft,"Spacecraft-following"),(Perspective.Plane,"Orbital plane")}){
            var b=B(name,()=>{m.Camera=frame;if(frame==Perspective.Earth)orbit.CenterCamera();m.GroundTrack=false;Navigate(Workspace.Orbit);BuildFleet();});
            b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Content=(m.Camera==frame?"●  ":"○  ")+name;root.Children.Add(b);
        }
    }
    void BuildInspector(){live.Clear();Clear(InspectorRail);PopulateInspector(InspectorRail);}
    void PopulateInspector(StackPanel root){
        root.Children.Add(Pair(Section("Selected spacecraft"),T(m.Ship.Code,10,Copper,Mono)));
        var portraitHost=new Grid{Height=111,Background=Brush("#101727"),ClipToBounds=true};
        var portrait=Scene(SceneKind.Portrait);portraitHost.Children.Add(portrait);root.Children.Add(portraitHost);
        root.Children.Add(Pair(T(m.Ship.Name,30,White,Serif),T("● "+m.Health,13,m.Condition is Scenario.Routine or Scenario.Eclipse?Aqua:Copper)));
        root.Children.Add(T(m.Ship.Role+"  /  Plane "+m.Ship.Plane,15,Muted));
        var inspect=B("Inspect spacecraft  →",()=>{m.Mode=Analysis.Structure;Navigate(Workspace.Spacecraft);},"outline");
        inspect.HorizontalAlignment=HorizontalAlignment.Stretch;root.Children.Add(inspect);root.Children.Add(Line());
        root.Children.Add(Section("Orbital elements"));
        foreach(var (title,val) in new[]{("Mean altitude",$"{m.Ship.Altitude:N0} km"),("Inclination",$"{m.Ship.Inclination:F1}°"),("Period",$"{m.Ship.Period/60:F2} min"),("Velocity",$"{Sqrt(398600.44/(6371+m.Ship.Altitude)):F2} km/s")})
            root.Children.Add(KV(title,T(val,12,White,Mono)));
        root.Children.Add(Line());root.Children.Add(Section("Live telemetry"));
        foreach(int i in new[]{0,1,2,3}){
            var t=T(m.Reading(i,m.Time),12,i==0?Aqua:White,Mono);live.Add((i,t));root.Children.Add(KV(ChannelNames[i],t));
        }
    }
    void BuildPage()
    {
        foreach(var n in navigation)Active(n.Button,n.Page==m.Page);
        Clear(ContentArea);Clear(PageTools);Clear(PageActions);activeScenes.Clear();plots.Clear();cursorValues.Clear();eventMarks.Clear();networkStatus=null;inspectionStamp=null;
        PageTitle.Text=m.Page switch{Workspace.Orbit=>m.GroundTrack?"Ground tracks":"Orbital observatory",Workspace.Spacecraft=>m.Ship.Name+" inspection",Workspace.Network=>"Contact network",Workspace.Telemetry=>"Telemetry analysis",_=>"Mission journal"};
        PageSub.Text=m.Page switch{Workspace.Orbit=>m.GroundTrack?"EARTH-FIXED  /  GEOGRAPHIC PROJECTION":"EARTH ORBIT  /  "+(m.Isolate?"1 SPACECRAFT":"4 SPACECRAFT"),Workspace.Spacecraft=>m.Ship.Code+"  /  "+m.Ship.Instrument.ToUpperInvariant(),Workspace.Network=>m.Ship.Code+"  /  6 GROUND STATIONS",Workspace.Telemetry=>m.Ship.Code+"  /  SYNCHRONISED CHANNELS",_=>"18 JUNE 2032  /  MISSION RECORD"};
        PageActions.Children.Add(B("Details",()=>Open("Spacecraft details"),"inspectCompact","outline"));
        if(m.Page==Workspace.Orbit){
            activeScenes.Add(orbit);ContentArea.Children.Add(orbit);
            var chip=new Border{Background=Brush("#CE121B2A"),BorderBrush=Rule,BorderThickness=new(1),Padding=new(7,3),Margin=new(13,12),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false,Child=T("●  "+(m.GroundTrack?"GROUND TRACK":"ORBITAL VIEW"),11,Aqua,Mono)};
            chip.IsVisible=!m.Immersive;ContentArea.Children.Add(chip);
            var globe=B("Globe",()=>{m.GroundTrack=false;BuildPage();},"outline");
            var map=B("Ground track",()=>{m.GroundTrack=true;BuildPage();},"outline");Active(globe,!m.GroundTrack);Active(map,m.GroundTrack);
            Tools(globe,map);
            if(!m.GroundTrack){Tools(B("−",()=>orbit.Magnify(.83),"outline"),B("+",()=>orbit.Magnify(1.2),"outline"),B("Recenter",()=>{m.Camera=Perspective.Earth;orbit.CenterCamera();BuildFleet();}));}
            Tools(B("Observe",()=>Immersive(true),"copper"));
            ToolTip.SetTip(orbit,m.Immersive?null:"Drag to rotate · Shift-drag or right-drag to pan · Scroll to zoom");
        }else if(m.Page==Workspace.Spacecraft)BuildSpacecraft();
        else if(m.Page==Workspace.Telemetry)BuildTelemetry();
        else if(m.Page==Workspace.Network)BuildNetwork();
        else BuildJournal();
        TickReadouts();RefreshPlots();
    }
    void Tools(params Button[] items){foreach(var b in items){b.Margin=new(0,2,5,2);PageTools.Children.Add(b);}}
    void Immersive(bool enabled)
    {
        if(m.Immersive==enabled)return;
        m.Immersive=enabled;nearEdge=false;m.GroundTrack=false;
        if(TopLevel.GetTopLevel(this) is Window win)win.WindowState=enabled?WindowState.FullScreen:WindowState.Normal;
        if(TopLevel.GetTopLevel(this) is { } top && top is not Window)BrowserImmersion?.Invoke(enabled,()=>{if(m.Immersive)Immersive(false);});
        Mast.IsVisible=TimeBand.IsVisible=StatusBand.IsVisible=PageHeader.IsVisible=ToolStrip.IsVisible=!enabled;
        if(enabled){
            LeftRail.IsVisible=RightRail.IsVisible=false;BuildPage();
            floatControls=Row(4);
            floatControls.HorizontalAlignment=HorizontalAlignment.Right;floatControls.VerticalAlignment=VerticalAlignment.Top;floatControls.Margin=new(10);
            var next=B("Next spacecraft",()=>{m.Selected=(m.Selected+1)%Fleet.Length;m.Camera=Perspective.Spacecraft;BuildFleet();BuildInspector();},"outline");
            floatControls.Children.Add(next);
            floatControls.Children.Add(B("Planet",()=>{m.Camera=Perspective.Earth;orbit.CenterCamera();},"outline"));
            floatControls.Children.Add(B("Exit observation",()=>Immersive(false),"outline"));
            ContentArea.Children.Add(floatControls);
            edgeUntil=elapsed.Elapsed.TotalSeconds+2.6;Focus();
        }else{LeftRail.ClearValue(IsVisibleProperty);RightRail.ClearValue(IsVisibleProperty);BuildPage();}
    }
    public static Action<bool,Action>? BrowserImmersion {get;set;}
    void CloseSheet(){Overlay.IsVisible=false;sheet="";BuildInspector();}
    void Open(string name){
        sheet=name;SheetTitle.Text=name;Clear(SheetBody);Overlay.IsVisible=true;
        if(name=="Navigation"){
            foreach(var nav in navigation){var b=B(nav.Button.Content?.ToString()??"",()=>Navigate(nav.Page),"outline");Active(b,nav.Page==m.Page);SheetBody.Children.Add(b);}
            SheetBody.Children.Add(Line());PopulateFleet(SheetBody);
        }else if(name=="Spacecraft details"){BuildInspector();PopulateInspector(SheetBody);}
        else{
            SheetBody.Children.Add(Section("Demonstration scenario"));
            for(int i=0;i<Scenarios.Length;i++){int index=i;var b=B(Scenarios[i],()=>{m.SelectScenario((Scenario)index);BuildPage();BuildInspector();Open(name);},"outline");Active(b,(int)m.Condition==i);SheetBody.Children.Add(b);}
            SheetBody.Children.Add(Line());SheetBody.Children.Add(Section("Simulation clock"));
            SheetBody.Children.Add(B(m.Playing?"Pause simulation":"Resume simulation",TogglePlay,"outline"));SheetBody.Children.Add(B("Time acceleration   "+m.Rate+"×",CycleSpeed,"outline"));
            SheetBody.Children.Add(B("Reset simulation",()=>{m.Reset();BuildPage();BuildInspector();Open(name);},"copper"));
        }
    }
}
