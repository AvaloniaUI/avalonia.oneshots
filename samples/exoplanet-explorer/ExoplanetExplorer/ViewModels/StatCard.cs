namespace ExoplanetExplorer.ViewModels;

/// <summary>One figure in the inspector: a label, a headline value with its unit, and a secondary reading.</summary>
public sealed record StatCard(string Label, string Value, string Unit, string Caption);
