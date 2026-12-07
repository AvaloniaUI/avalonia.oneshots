using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace FerroDue.ViewModels;

public sealed record Recipe(string Id, string Name, double Dose, double Yield, double Seconds,
    double Infusion, double InfusionPressure, double Temperature, double MilkTemperature, double SteamSeconds)
{
    public string Summary => $"{Dose:0.#} g in  /  {Yield:0.#} g out  /  {Seconds:0} s";
    public string Ratio => $"1 : {Yield / Dose:0.0}";
    public bool Valid => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 30
        && Dose is >= 6 and <= 30 && Yield is >= 8 and <= 180 && Seconds is >= 10 and <= 90
        && Infusion is >= 0 and <= 12 && Infusion < Seconds - 2 && InfusionPressure is >= 1 and <= 5
        && Temperature is >= 85 and <= 99 && MilkTemperature is >= 45 and <= 75 && SteamSeconds is >= 3 and <= 60;
    public static List<Recipe> Factory() => [
        new("espresso", "Espresso", 18, 36, 30, 4, 2.5, 93.5, 62, 18),
        new("ristretto", "Ristretto", 18, 24, 24, 4, 2.5, 93, 60, 14),
        new("lungo", "Lungo", 18, 54, 36, 5, 2.2, 92, 60, 15),
        new("americano", "Americano", 18, 38, 29, 4, 2.5, 94, 62, 18),
        new("cappuccino", "Cappuccino", 18.5, 37, 30, 4, 2.5, 93.5, 64, 22),
        new("custom", "House blend", 19, 40, 32, 5, 2.8, 94, 63, 20)
    ];
}

[JsonSerializable(typeof(List<Recipe>))]
internal partial class RecipeJson : JsonSerializerContext { }

public sealed class TracePoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TracePoint))]
    public TracePoint(double second, double pressure, double temperature)
        => (Second, Pressure, Temperature) = (second, pressure, temperature);
    public double Second { get; }
    public double Pressure { get; }
    public double Temperature { get; }
}
