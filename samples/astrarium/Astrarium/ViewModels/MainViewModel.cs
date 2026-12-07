using System.Numerics;
using static System.Math;

namespace Astrarium.ViewModels;

public enum Workspace { Orbit, Spacecraft, Telemetry, Network, Journal }
public enum Analysis { Structure, Systems, Power, Thermal }
public enum Perspective { Earth, Spacecraft, Plane }
public enum Scenario { Routine, Eclipse, LinkLoss, LowGeneration, Anomaly }
public record Craft(string Name, string Code, string Role, string Instrument, double Altitude, double Inclination,
    double Node, double Phase, double ArrayWatts, string Color, string Plane)
{
    public double Period => 2 * PI * Sqrt(Pow(6371 + Altitude, 3) / 398600.44);
}
public record Station(string Name, string Code, double Latitude, double Longitude);
public record Contact(double Start, double End, int StationIndex);
public record MissionEvent(double Time, int CraftIndex, Scenario Scenario, string Title, string Detail, int Channel);
public class MainViewModel : ViewModelBase
{
    public static readonly Craft[] Fleet = [
        new("Aurelia", "AUR–01", "Earth observation", "Multispectral imager", 584, 52.4, -25, -27, 1240, "#74DECD", "A"),
        new("Cirrus", "CIR–02", "Weather monitoring", "Atmospheric sounder", 812, 72.6, -58, 46, 930, "#D9A074", "B"),
        new("Vesper", "VES–03", "Scientific research", "Field spectrometer", 1154, 39.8, 106, 134, 1080, "#A29ACE", "C"),
        new("Meridian", "MER–04", "Communications", "Relay transponder", 946, 63.1, -113, -156, 1680, "#99BCDE", "D")];
    public static readonly Station[] Stations = [
        new("Cape Aster", "CAS", 27, -15), new("Nordhaven", "NDH", 57, 12), new("Isla Nacre", "NCR", -17, -69),
        new("Tern Sound", "TRN", -39, 148), new("Kestrel Ridge", "KST", 37, -111), new("Ilex Bay", "ILX", 16, 90)];
    public static readonly string[] ChannelNames = ["Battery charge", "Solar generation", "Bus temperature", "Downlink signal", "Attitude offset", "Compute load", "Net power", "Payload activity"];
    public static readonly string[] Units = ["%", "W", "°C", "dBm", "°", "%", "W", "%"];
    static readonly string[][] Architectures = [
        ["Power storage", "Imager arrays", "Thermal control", "X-band radio", "Wheel cluster", "Image processor", "Optical payload"],
        ["Battery bank", "Scan arrays", "Cold plate", "Weather downlink", "Scan stabiliser", "Sounder processor", "Sounder head"],
        ["Science battery", "Science arrays", "Thermal jacket", "Science downlink", "Reaction wheels", "Instrument bus", "Field sensor"],
        ["Relay battery", "Relay arrays", "Bus radiators", "Antenna pair", "Pointing assembly", "Packet processor", "Transponder"]
    ];
    public string[] SubsystemNames=>Architectures[Selected];
    public static int PartChannel(int part)=>part==6?7:part;
    public static readonly string[] Scenarios = ["Routine operations", "Eclipse passage", "Temporary link loss", "Reduced solar generation", "Telemetry anomaly"];
    public const double Duration = 14400, InitialTime = 8718, Rad = PI / 180;
    public double Time = InitialTime, Rate = 1;
    public bool Playing = true, Tracks = true, Grid = false, Markers = true, Isolate, HighlightFleet, GroundTrack, Immersive, Exploded, ShowPlane;
    public int Selected, Subsystem, HistoryMinutes = 45;
    public double Divider = .53, ThermalSpan = 70, ProbeX = .5, ProbeY = .5, Cursor = .78;
    public Workspace Page;
    public Analysis Mode;
    public Perspective Camera;
    public Scenario Condition;
    public Craft Ship => Fleet[Selected];
    public bool[] Channels = [true, true, false, false, false, false, false, false];
    public readonly List<Contact>[] Contacts = new List<Contact>[Fleet.Length];
    public readonly List<MissionEvent> Events = [];
    public MainViewModel()
    {
        for (int i = 0; i < Fleet.Length; i++)
        {
            Contacts[i] = [];
            for (int s = 0; s < Stations.Length; s++)
            {
                double? start = null;
                for (double t = 0; t <= Duration; t += 15)
                {
                    bool visible = Elevation(i, s, t) > 5;
                    if (visible && start == null) start = t;
                    if (start is double begin && (!visible || t == Duration))
                    {
                        Contacts[i].Add(new(begin, t, s));
                        start = null;
                    }
                }
            }
            Contacts[i].Sort((a,b) => a.Start.CompareTo(b.Start));
            for (double t = 60; t <= Duration; t += 60)
            {
                if ((Light(i,t) < .12) != (Light(i,t-60) < .12))
                    Events.Add(new(t,i,Scenario.Routine, Light(i,t)<.12 ? "Umbra entry" : "Sunlight reacquired", "The array illumination crossed the eclipse boundary.",1));
            }
            foreach (var contact in Contacts[i])
                Events.Add(new(contact.Start,i,Scenario.Routine,"Acquisition of signal",Stations[contact.StationIndex].Name + " entered the spacecraft footprint.",3));
            Events.Add(new(6200+i*590,i,Scenario.Anomaly,"Thermal excursion","A synthetic temperature excursion was recorded on the avionics bus.",2));
            Events.Add(new(4680+i*365,i,Scenario.LowGeneration,"Array output reduced","The simulated array regulator entered its reduced-output state.",1));
        }
        Events.Sort((a,b) => b.Time.CompareTo(a.Time));
    }
    public static string Clock(double seconds, bool shortForm = false) => TimeSpan.FromSeconds(43200 + Clamp(seconds,0,Duration)).ToString(shortForm ? @"hh\:mm" : @"hh\:mm\:ss");
    public static Vector3 Position(int i, double time)
    {
        var c = Fleet[i];
        double u = (time-InitialTime) * Tau/c.Period + c.Phase*Rad, n = c.Node*Rad, inc = c.Inclination*Rad;
        return new((float)(Cos(n)*Cos(u)-Sin(n)*Sin(u)*Cos(inc)),(float) (Sin(u)*Sin(inc)),(float)(Sin(n)*Cos(u)+Cos(n)*Sin(u)*Cos(inc)));
    }
    public static double Rotation(double time) => (time-InitialTime) * Tau / 86164;
    public static (double Lat,double Lon) GroundPosition(int i,double time)
    {
        var v=Position(i,time);
        return (Asin(v.Y)/Rad, Wrap(Atan2(v.Z,v.X)/Rad-Rotation(time)/Rad+180,360)-180);
    }
    public static double Wrap(double value,double length) => (value%length+length)%length;
    public static Vector3 Sun => Vector3.Normalize(new(.41f,.52f,-.75f));
    public static double Light(int i,double t)
    {
        double dot = Vector3.Dot(Position(i,t),Sun);
        double tangent = Sqrt(1-Pow(6371/(6371+Fleet[i].Altitude),2));
        return Clamp((dot+tangent)*14+.5,0,1);
    }
    public static double Elevation(int i,int station,double t)
    {
        var s=Stations[station]; var p=GroundPosition(i,t);
        double angle=Sin(p.Lat*Rad)*Sin(s.Latitude*Rad)+Cos(p.Lat*Rad)*Cos(s.Latitude*Rad)*Cos((p.Lon-s.Longitude)*Rad);
        return Atan2(angle-6371/(6371+Fleet[i].Altitude),Sqrt(Max(0,1-angle*angle)))/Rad;
    }
    public double Value(int ch,double t,int? spacecraft=null, bool reference=false)
    {
        int i=spacecraft??Selected;
        var condition=reference?Scenario.Routine:Condition;
        double p=t*Tau/Fleet[i].Period, light=Light(i,t), oscillation=Sin(p*9+i)+.4*Sin(p*27-.4);
        double regulatorEvent = 4680 + i * 365;
        double Regulator(double instant) => condition == Scenario.LowGeneration || instant >= regulatorEvent && instant < regulatorEvent + 320 ? .46 : 1;
        double factor = Regulator(t);
        double excursion = 17 * Exp(-Pow((t-(6200+i*590))/92,2));
        if(ch==0)
        {
            // A bounded charge history integrates a solar-dependent charge/discharge rate.
            double balance=0;
            for(int k=0;k<48;k++) { double instant=t-k*Fleet[i].Period/72; balance+=Light(i,instant)*Regulator(instant); }
            return Clamp(60+i*2+balance*.67,0,100);
        }
        if(ch==1)return Fleet[i].ArrayWatts*light*factor*(.95+.04*Cos(p*2)+.006*oscillation);
        if(ch==2)return 9+22*Light(i,t-290)+3*Sin(p)+i*1.7+Max(excursion,condition==Scenario.Anomaly?17+4*oscillation:0);
        if(ch==3)return condition==Scenario.LinkLoss?-118:-99+Clamp(Stations.Select((s,j)=>Elevation(i,j,t)).Max()+8,0,75)*.38+oscillation*.45;
        if(ch==4)return .18+i*.04+.07*oscillation+(condition==Scenario.Anomaly?.26:0);
        if(ch==7)return 43+15*Sin(p*(i+1)+i)+13*light+3*oscillation;
        if(ch==6)return Value(1,t,i,reference) - (Fleet[i].ArrayWatts*(.49+.07*Sin(p*2)+.012*oscillation));
        return 31+i*5+9*Sin(p*2)+3*oscillation+(condition==Scenario.Anomaly?23:0);
    }
    public string Reading(int ch,double t) => Value(ch,t).ToString(ch is 1 or 5 ? "0" : ch==4?"0.00":"0.0")+" "+Units[ch];
    public string Health => Condition switch { Scenario.LinkLoss=>"Link interrupted",Scenario.LowGeneration=>"Power advisory", Scenario.Anomaly=>"Thermal advisory", _=>"Nominal" };
    public void SelectScenario(Scenario scenario)
    {
        Condition=scenario;
        if(scenario==Scenario.Eclipse)
            for(int k=0;k<(int)Ship.Period;k+=10)
            {
                double instant=Wrap(Time+k,Duration);
                if(Light(Selected,instant)<.1 && Light(Selected,instant-60)>.8){Time=Max(0,instant-45);break;}
            }
    }
    public void Reset(){Time=InitialTime;Rate=1;Playing=true;Condition=Scenario.Routine;}
}
