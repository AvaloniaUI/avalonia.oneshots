using System;

namespace BedsideMonitor.Simulation;

/// <summary>One second of displayed numerics. Also the unit of trend history.</summary>
public readonly record struct VitalSnapshot(
    DateTime Time,
    int Hr,
    int Spo2,
    bool Spo2Valid,
    int Sys,
    int Dia,
    int Map,
    int Rr,
    double Temp,
    bool V1LeadOff,
    bool Irregular);

public enum VitalParam
{
    Hr,
    Spo2,
    Art,
    Resp,
    Temp
}
