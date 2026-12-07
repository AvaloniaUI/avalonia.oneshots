using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GlassCockpit.Controls;
using GlassCockpit.Drawing;
using GlassCockpit.Sim;

namespace GlassCockpit.ViewModels;

/// <summary>One sample of the vertical profile. The chart reads these properties by name.</summary>
public sealed class ProfilePoint
{
    public ProfilePoint(double nm, double ft)
    {
        Nm = nm;
        Ft = ft;
    }

    public double Nm { get; }
    public double Ft { get; }
}

/// <summary>
/// Owns the simulation and mirrors its slow-moving state (annunciator lamps, selector windows,
/// gauge values) into bindable properties. The displays read the simulation directly every frame.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    public Deck Deck { get; } = new();

    FlightSim Sim => Deck.Sim;
    DisplayState Ui => Deck.Ui;

    double _slow, _profileAge = 99;
    int _planVersion = -1;
    bool _sync;

    // The chart binds to ProfilePoint.Nm / Ft by name, so the trimmer must keep the getters.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ProfilePoint))]
    public MainViewModel()
    {
        Night = Sim.Tod != TimeOfDay.Day;
        Ui.Night = Night;
        Sync();
        RebuildProfile();
    }

    // ------------------------------------------------------------------ bindable state

    [ObservableProperty] public partial string SpdText { get; set; } = "";
    [ObservableProperty] public partial string HdgText { get; set; } = "";
    [ObservableProperty] public partial string AltText { get; set; } = "";
    [ObservableProperty] public partial string VsText { get; set; } = "";
    [ObservableProperty] public partial bool SpdTouched { get; set; }
    [ObservableProperty] public partial bool HdgTouched { get; set; }
    [ObservableProperty] public partial bool AltTouched { get; set; }
    [ObservableProperty] public partial bool VsTouched { get; set; }

    [ObservableProperty] public partial bool ApLit { get; set; }
    [ObservableProperty] public partial bool FdLit { get; set; }
    [ObservableProperty] public partial bool AtLit { get; set; }
    [ObservableProperty] public partial bool HdgLit { get; set; }
    [ObservableProperty] public partial bool NavLit { get; set; }
    [ObservableProperty] public partial bool AprLit { get; set; }
    [ObservableProperty] public partial bool AltLit { get; set; }
    [ObservableProperty] public partial bool VsLit { get; set; }
    [ObservableProperty] public partial bool FlcLit { get; set; }
    [ObservableProperty] public partial bool LvlLit { get; set; }

    [ObservableProperty] public partial int Page { get; set; }
    [ObservableProperty] public partial bool Svs { get; set; }
    [ObservableProperty] public partial bool Reversion { get; set; }
    [ObservableProperty] public partial bool Night { get; set; }
    [ObservableProperty] public partial bool SimOpen { get; set; }
    [ObservableProperty] public partial bool ShowProfile { get; set; }
    [ObservableProperty] public partial bool ShowEngines { get; set; } = true;
    [ObservableProperty] public partial double Brightness { get; set; } = 1;
    [ObservableProperty] public partial string BrightnessText { get; set; } = "100";
    [ObservableProperty] public partial string RangeText { get; set; } = "40";

    [ObservableProperty] public partial double N1L { get; set; }
    [ObservableProperty] public partial double N1R { get; set; }
    [ObservableProperty] public partial double IttL { get; set; }
    [ObservableProperty] public partial double IttR { get; set; }

    [ObservableProperty] public partial IReadOnlyList<ProfilePoint> ProfileTerrain { get; set; } = Array.Empty<ProfilePoint>();
    [ObservableProperty] public partial IReadOnlyList<ProfilePoint> ProfilePath { get; set; } = Array.Empty<ProfilePoint>();
    [ObservableProperty] public partial IReadOnlyList<ProfilePoint> ProfileAircraft { get; set; } = Array.Empty<ProfilePoint>();
    [ObservableProperty] public partial string ProfileText { get; set; } = "";

    [ObservableProperty] public partial int Scenario { get; set; }
    [ObservableProperty] public partial int Tod { get; set; }
    [ObservableProperty] public partial int Rate { get; set; } = 1;
    [ObservableProperty] public partial bool Paused { get; set; }
    [ObservableProperty] public partial string StatusText { get; set; } = "";
    [ObservableProperty] public partial string ScenarioText { get; set; } = "";

    [ObservableProperty] public partial double PitchCmd { get; set; }
    [ObservableProperty] public partial double RollCmd { get; set; }
    [ObservableProperty] public partial double ThrottleCmd { get; set; }
    [ObservableProperty] public partial double WindDir { get; set; }
    [ObservableProperty] public partial double WindSpd { get; set; }
    [ObservableProperty] public partial double Turbulence { get; set; }
    [ObservableProperty] public partial double Visibility { get; set; }

    // ------------------------------------------------------------------ frame loop

    /// <summary>Called once per rendered frame with the wall-clock time since the last one.</summary>
    public void Tick(double dt)
    {
        dt = Math.Clamp(dt, 0, 0.1);
        Ui.Tick(dt);
        Sim.Step(dt);
        _slow += dt;
        _profileAge += dt;
        if (_slow < 0.1) return;
        _slow = 0;
        Sync();
        if (Ui.MfdPage == 1 && !Ui.Reversion && (_planVersion != Sim.Plan.Version || _profileAge > 1.5)) RebuildProfile();
    }

    void Sync()
    {
        _sync = true;
        var s = Sim;
        SpdText = Gfx.I(s.SelIas);
        HdgText = Gfx.Hdg(s.SelHdg);
        AltText = Gfx.I(s.SelAlt);
        VsText = s.Vert == VertMode.Vs ? (s.SelVs > 0 ? "+" : "") + Gfx.I(s.SelVs) : "- - - -";
        SpdTouched = Ui.Touched(0);
        HdgTouched = Ui.Touched(1);
        AltTouched = Ui.Touched(2);
        VsTouched = Ui.Touched(3);

        ApLit = s.ApOn;
        FdLit = s.FdOn;
        AtLit = s.AtOn;
        HdgLit = s.Lat == LatMode.Hdg;
        NavLit = s.Lat == LatMode.Nav;
        AprLit = s.AprArmed || s.Lat == LatMode.Loc;
        AltLit = s.Vert is VertMode.Alt or VertMode.AltCap;
        VsLit = s.Vert == VertMode.Vs;
        FlcLit = s.Vert == VertMode.Flc;
        LvlLit = s.ApOn && s.Lat == LatMode.Hdg && s.Vert == VertMode.Alt && Math.Abs(s.Roll) < 2 && Math.Abs(s.Vs) < 150;

        Page = Ui.MfdPage;
        RangeText = Gfx.I(Ui.RangeNm);

        N1L = Math.Round(s.Eng[0].N1, 1);
        N1R = Math.Round(s.Eng[1].N1, 1);
        IttL = Math.Round(s.Eng[0].Itt);
        IttR = Math.Round(s.Eng[1].Itt);

        // The faders follow the aircraft while the automatics are flying, like back-driven controls.
        PitchCmd = Math.Round(s.ApOn ? s.BasePitch : s.ManPitch, 1);
        RollCmd = Math.Round(s.ApOn ? s.BaseRoll : s.ManRoll, 1);
        ThrottleCmd = Math.Round(s.Throttle * 100);
        WindDir = Math.Round(s.WindDir);
        WindSpd = Math.Round(s.WindSpd);
        Turbulence = Math.Round(s.Turb * 100);
        Visibility = Math.Round(s.VisNm);
        Tod = (int)s.Tod;
        Paused = s.Paused;
        Scenario = s.Scenario;

        ScenarioText = FlightSim.ScenarioNames[s.Scenario];
        StatusText = s.Paused
            ? "PAUSED  " + PfdPainter.Clock(s.Time)
            : "T+" + PfdPainter.Clock(s.Time) + (s.Rate != 1 ? "  x" + s.Rate.ToString("0.#", CultureInfo.InvariantCulture) : "");
        _sync = false;
    }

    void RebuildProfile()
    {
        var s = Sim;
        var plan = s.Plan;
        _planVersion = plan.Version;
        _profileAge = 0;
        double total = plan.TotalNm;
        if (plan.Count < 2 || total < 1)
        {
            ProfileTerrain = Array.Empty<ProfilePoint>();
            ProfilePath = Array.Empty<ProfilePoint>();
            ProfileAircraft = Array.Empty<ProfilePoint>();
            ProfileText = "NO ROUTE";
            return;
        }

        const int n = 56;
        var terrain = new List<ProfilePoint>(n + 1);
        var path = new List<ProfilePoint>(n + 2);
        double along = s.AlongRouteNm;
        var origin = plan.Wpts[0];
        var dest = plan.Wpts[^1];
        double originElev = origin.IsAirport ? origin.Elev : s.Alt;
        double slope = Math.Clamp(Math.Abs(s.Vs) / Math.Max(s.Gs, 90) * 60, 260, 900);
        double highest = 0;
        bool placed = false;

        for (int i = 0; i <= n; i++)
        {
            double d = total * i / n;
            var (x, y) = PointAlong(plan, d);
            double g = s.Terrain.Ground(x, y);
            highest = Math.Max(highest, g);
            terrain.Add(new ProfilePoint(Math.Round(d, 1), Math.Round(g)));
            if (!placed && d > along)
            {
                path.Add(new ProfilePoint(Math.Round(along, 1), Math.Round(s.Alt)));
                placed = true;
            }
            path.Add(new ProfilePoint(Math.Round(d, 1), Math.Round(Planned(d))));
        }

        double Planned(double d)
        {
            if (d <= along)
                return Math.Min(s.Alt, Math.Max(originElev + 420 * d, s.Alt - 420 * (along - d)));
            double gone = d - along;
            double a = s.SelAlt >= s.Alt ? Math.Min(s.SelAlt, s.Alt + slope * gone) : Math.Max(s.SelAlt, s.Alt - slope * gone);
            if (dest.IsAirport) a = Math.Min(a, dest.Elev + 50 + 318 * (total - d));
            return a;
        }

        var (ax, ay) = PointAlong(plan, along);
        ProfileTerrain = terrain;
        ProfilePath = path;
        ProfileAircraft = new[]
        {
            new ProfilePoint(Math.Round(along, 1), Math.Round(s.Terrain.Ground(ax, ay))),
            new ProfilePoint(Math.Round(along, 1), Math.Round(s.Alt)),
        };
        ProfileText = origin.Id + " - " + dest.Id + "   HIGHEST TERRAIN " + Gfx.I(Math.Round(highest / 10) * 10) + " FT";
    }

    static (double x, double y) PointAlong(FlightPlan plan, double d)
    {
        for (int i = 1; i < plan.Count; i++)
        {
            double leg = plan.LegNm(i);
            if (d <= leg || i == plan.Count - 1)
            {
                double f = leg > 0 ? Math.Clamp(d / leg, 0, 1) : 0;
                var a = plan.Wpts[i - 1];
                var b = plan.Wpts[i];
                return (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
            }
            d -= leg;
        }
        return (plan.Wpts[0].X, plan.Wpts[0].Y);
    }

    // ------------------------------------------------------------------ flight guidance panel

    void Touch(int i) => Ui.SelTouched[i] = Ui.UiTime;

    [RelayCommand] void StepSpd(int steps) { Sim.StepSelIas(steps); Touch(0); Sync(); }
    [RelayCommand] void StepHdg(int steps) { Sim.StepSelHdg(steps); Touch(1); Sync(); }
    [RelayCommand] void StepAlt(int steps) { Sim.StepSelAlt(steps); Touch(2); Sync(); }
    [RelayCommand] void StepVs(int steps) { Sim.StepSelVs(steps); Touch(3); Sync(); }

    [RelayCommand] void PushSpd() { Sim.SelIas = Math.Clamp(Math.Round(Sim.Ias), 120, 330); Touch(0); Sim.Say("SPEED SYNC"); Sync(); }
    [RelayCommand] void PushHdg() { Sim.SyncHdg(); Touch(1); Sim.Say("HEADING SYNC"); Sync(); }
    [RelayCommand] void PushAlt() { Sim.SelAlt = Math.Clamp(Math.Round(Sim.Alt / 100) * 100, 0, 45000); Touch(2); Sim.Say("ALTITUDE SYNC"); Sync(); }

    [RelayCommand]
    void PushVs()
    {
        Sim.StepSelVs(0);
        Sim.SelVs = 0;
        Touch(3);
        Sync();
    }

    [RelayCommand] void Ap() { Sim.ToggleAp(); Sync(); }
    [RelayCommand] void Fd() { Sim.ToggleFd(); Sync(); }
    [RelayCommand] void At() { Sim.ToggleAt(); Sync(); }
    [RelayCommand] void HdgMode() { Sim.PressHdg(); Sync(); }
    [RelayCommand] void NavMode() { Sim.PressNav(); Sync(); }
    [RelayCommand] void AprMode() { Sim.PressApr(); Sync(); }
    [RelayCommand] void AltMode() { Sim.PressAlt(); Sync(); }
    [RelayCommand] void VsMode() { Sim.PressVs(); Touch(3); Sync(); }
    [RelayCommand] void FlcMode() { Sim.PressFlc(); Sync(); }

    /// <summary>Level: engage the autopilot, hold the present heading and the present altitude.</summary>
    [RelayCommand]
    void Lvl()
    {
        if (!Sim.ApOn) Sim.ToggleAp();
        Sim.SyncHdg();
        if (Sim.Lat != LatMode.Hdg) Sim.PressHdg();
        if (Sim.Vert != VertMode.Alt) Sim.PressAlt();
        Touch(1);
        Sim.Say("LEVEL MODE");
        Sync();
    }

    // ------------------------------------------------------------------ display controls

    [RelayCommand]
    void SetPage(string page)
    {
        int p = int.Parse(page, CultureInfo.InvariantCulture);
        bool changed = Ui.MfdPage != p || Ui.Reversion;
        Ui.MfdPage = p;
        if (Ui.Reversion) SetReversion(false);
        if (changed) Ui.MfdFade = 0.85;
        ShowProfile = p == 1;
        if (p == 1) RebuildProfile();
        Sync();
    }

    [RelayCommand]
    void ToggleSvs()
    {
        Svs = !Svs;
        Ui.Svs = Svs;
        Ui.PfdFade = 0.7;
    }

    [RelayCommand] void ToggleReversion() => SetReversion(!Reversion);

    void SetReversion(bool on)
    {
        Reversion = on;
        Ui.Reversion = on;
        Ui.PfdFade = 0.85;
        Ui.MfdFade = 0.85;
        ShowEngines = !on;
        ShowProfile = !on && Ui.MfdPage == 1;
        Sim.Say(on ? "REVERSIONARY DISPLAY" : "NORMAL DISPLAY");
    }

    [RelayCommand]
    void ToggleNight()
    {
        Night = !Night;
        Ui.Night = Night;
        Sim.Lights = Night;
    }

    [RelayCommand] void ToggleSim() => SimOpen = !SimOpen;

    [RelayCommand]
    void StepRange(int steps)
    {
        MfdDisplay.StepRange(Ui, steps);
        Sync();
    }

    [RelayCommand]
    void ToggleOrientation()
    {
        Ui.HdgUp = !Ui.HdgUp;
        Sim.Say(Ui.HdgUp ? "MAP HEADING UP" : "MAP NORTH UP");
    }

    [RelayCommand]
    void StepBrightness(int steps)
    {
        Brightness = Math.Clamp(Math.Round((Brightness + steps * 0.05) * 20) / 20, 0.25, 1);
        Ui.Brightness = Brightness;
        BrightnessText = Gfx.I(Brightness * 100);
    }

    [RelayCommand]
    void ResetBrightness()
    {
        Brightness = 1;
        Ui.Brightness = 1;
        BrightnessText = "100";
    }

    // ------------------------------------------------------------------ simulation panel

    [RelayCommand]
    void LoadScenario(string index)
    {
        int n = int.Parse(index, CultureInfo.InvariantCulture);
        Sim.LoadScenario(n);
        Ui.PfdFade = 1;
        Ui.MfdFade = 1;
        Ui.Selected = null;
        Ui.PlanRow = -1;
        Night = Sim.Tod != TimeOfDay.Day;
        Ui.Night = Night;
        Sim.Rate = RateValue(Rate);
        Sim.Say(FlightSim.ScenarioNames[n]);
        Sync();
        RebuildProfile();
    }

    [RelayCommand]
    void SetTod(string index)
    {
        Sim.Tod = (TimeOfDay)int.Parse(index, CultureInfo.InvariantCulture);
        Sync();
    }

    static double RateValue(int i) => i switch { 0 => 0.5, 2 => 2, 3 => 4, _ => 1 };

    [RelayCommand]
    void SetRate(string index)
    {
        Rate = int.Parse(index, CultureInfo.InvariantCulture);
        Sim.Rate = RateValue(Rate);
        Sync();
    }

    [RelayCommand]
    void TogglePause()
    {
        Sim.Paused = !Sim.Paused;
        Sync();
    }

    partial void OnPitchCmdChanged(double value)
    {
        if (!_sync) Sim.SetManualAttitude(value, RollCmd);
    }

    partial void OnRollCmdChanged(double value)
    {
        if (!_sync) Sim.SetManualAttitude(PitchCmd, value);
    }

    partial void OnThrottleCmdChanged(double value)
    {
        if (!_sync) Sim.SetManualThrottle(value / 100);
    }

    partial void OnWindDirChanged(double value)
    {
        if (!_sync) Sim.WindDir = Geo.Wrap360(value);
    }

    partial void OnWindSpdChanged(double value)
    {
        if (!_sync) Sim.WindSpd = value;
    }

    partial void OnTurbulenceChanged(double value)
    {
        if (!_sync) Sim.Turb = value / 100;
    }

    partial void OnVisibilityChanged(double value)
    {
        if (!_sync) Sim.VisNm = value;
    }
}
