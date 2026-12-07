using System;
using System.Collections.Generic;

namespace FerroDue.ViewModels;

public enum HeadState { Ready, Brewing, Cleaning, Warming, Fault }

public sealed class GroupHead
{
    public GroupHead(int number, Recipe recipe)
    {
        Number = number;
        Recipe = recipe;
        Temperature = recipe.Temperature;
    }

    public int Number { get; }
    public Recipe Recipe { get; private set; }
    public HeadState State { get; private set; } = HeadState.Ready;
    public bool Automatic { get; private set; }
    public double Elapsed { get; private set; }
    public double Delivered { get; private set; }
    public double Pressure { get; private set; }
    public double Temperature { get; private set; }
    public double ServiceRemaining { get; private set; }
    public int Shots { get; private set; }
    public List<TracePoint> Trace { get; } = [];
    public bool Active => State == HeadState.Brewing;
    public bool Available => State == HeadState.Ready;
    public string Phase => State switch {
        HeadState.Brewing when Elapsed < Recipe.Infusion => "Pre-infusion",
        HeadState.Brewing => "Brewing", HeadState.Warming => "Warm-up",
        HeadState.Cleaning => "Cleaning", HeadState.Fault => "Fault", _ => "Ready"
    };

    public void Select(Recipe recipe)
    {
        if (!Available) return;
        Recipe = recipe;
        Elapsed = Delivered = 0;
        if (Math.Abs(Temperature - recipe.Temperature) > .7) State = HeadState.Warming;
    }

    public void Start(bool automatic)
    {
        if (!Available) return;
        Automatic = automatic;
        Elapsed = Delivered = Pressure = 0;
        State = HeadState.Brewing;
    }

    public void Stop()
    {
        if (Active && Delivered > 0) Shots++;
        State = HeadState.Ready;
        Pressure = ServiceRemaining = 0;
    }

    public void Flush(double duration)
    {
        if (!Available) return;
        State = HeadState.Cleaning;
        ServiceRemaining = duration;
        Elapsed = Delivered = 0;
    }

    public void Fault()
    {
        Stop();
        State = HeadState.Fault;
    }

    public void Warm()
    {
        Stop();
        Temperature = Recipe.Temperature - 9;
        State = HeadState.Warming;
    }

    public void Tick(double dt, double t)
    {
        if (State == HeadState.Fault) return;
        double setpoint = Recipe.Temperature + .12 * Math.Sin(t * .8 + Number)
            - (Active ? .32 * Math.Exp(-Math.Pow((Elapsed - 6) / 3.2, 2)) : 0);
        Temperature += (setpoint - Temperature) * (1 - Math.Exp(-dt * .55));
        if (State == HeadState.Warming && Math.Abs(Temperature - Recipe.Temperature) < .3)
            State = HeadState.Ready;
        if (State == HeadState.Cleaning)
        {
            ServiceRemaining = Math.Max(0, ServiceRemaining - dt);
            Pressure = 2.8 + .25 * Math.Sin(t * 2);
            if (ServiceRemaining == 0) Stop();
            return;
        }
        if (!Active) return;
        Elapsed += dt;
        if (Automatic) Elapsed = Math.Min(Elapsed, Recipe.Seconds);
        double ramp = Math.Clamp((Elapsed - Recipe.Infusion) / 3.4, 0, 1);
        double low = Recipe.InfusionPressure * Math.Min(1, Elapsed / .9);
        Pressure = low + (9.1 - low) * ramp - .5 * Math.Clamp((Elapsed / Recipe.Seconds - .70) / .30, 0, 1);
        Pressure += (.09 * Math.Sin(Elapsed * 3.2) + .06 * Math.Sin(Elapsed * 1.7)) * ramp;
        double flow = Math.Max(0, (Elapsed - Recipe.Infusion) / (Recipe.Seconds - Recipe.Infusion));
        Delivered = Recipe.Yield * Math.Pow(flow, 1.08);
        if ((Automatic && Elapsed >= Recipe.Seconds) || Elapsed >= 120) Stop();
    }

    public void Sample(double t)
    {
        Trace.Add(new(t, Pressure, Temperature));
        if (Trace.Count > 121) Trace.RemoveAt(0);
    }
}
