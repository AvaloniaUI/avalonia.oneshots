using System.Text.Json.Serialization;
using HarborRadar.Models;

namespace HarborRadar.Services;

/// <summary>Source-generated JSON, so the stored state survives trimming in the browser build.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HarborSnapshot))]
[JsonSerializable(typeof(StationSettings))]
internal sealed partial class HarborJsonContext : JsonSerializerContext;
