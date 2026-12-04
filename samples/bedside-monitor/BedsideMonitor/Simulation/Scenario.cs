using System.Collections.Generic;

namespace BedsideMonitor.Simulation;

/// <summary>A fictional patient state the simulation drifts towards.</summary>
public sealed record Scenario(
    string Id,
    string Name,
    string Summary,
    double Hr,
    double Spo2,
    double Sys,
    double Dia,
    double Rr,
    double Temp,
    double Perfusion,
    bool Afib = false,
    double PvcRate = 0,
    bool Spo2SensorOff = false,
    bool V1LeadOff = false)
{
    public static readonly Scenario Stable = new(
        "stable", "STABLE RECOVERY",
        "Sinus rhythm, all parameters inside limits",
        Hr: 72, Spo2: 98, Sys: 122, Dia: 78, Rr: 14, Temp: 36.9, Perfusion: 1.0);

    public static readonly Scenario Tachycardia = new(
        "tachy", "ELEVATED HEART RATE",
        "Sinus tachycardia with rising temperature",
        Hr: 136, Spo2: 96, Sys: 138, Dia: 88, Rr: 23, Temp: 38.8, Perfusion: 0.85);

    public static readonly Scenario Irregular = new(
        "irregular", "IRREGULAR RHYTHM",
        "Irregular R-R intervals, absent P waves, ectopic beats",
        Hr: 104, Spo2: 95, Sys: 110, Dia: 68, Rr: 18, Temp: 37.1, Perfusion: 0.8,
        Afib: true, PvcRate: 0.05);

    public static readonly Scenario Desaturation = new(
        "desat", "REDUCED OXYGEN SATURATION",
        "Progressive desaturation with compensatory rate rise",
        Hr: 108, Spo2: 84, Sys: 114, Dia: 70, Rr: 27, Temp: 37.0, Perfusion: 0.6);

    public static readonly Scenario SensorOff = new(
        "sensor", "SENSOR DISCONNECTION",
        "SpO2 probe off and chest lead V1 detached",
        Hr: 76, Spo2: 97, Sys: 120, Dia: 76, Rr: 15, Temp: 36.9, Perfusion: 1.0,
        Spo2SensorOff: true, V1LeadOff: true);

    public static readonly IReadOnlyList<Scenario> All =
        [Stable, Tachycardia, Irregular, Desaturation, SensorOff];
}
