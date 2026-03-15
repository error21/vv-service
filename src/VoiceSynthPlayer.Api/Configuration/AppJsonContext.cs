using System.Text.Json.Serialization;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Configuration;

[JsonSerializable(typeof(SpeakRequest))]
[JsonSerializable(typeof(SpeakResponse))]
[JsonSerializable(typeof(JobStatusResponse))]
[JsonSerializable(typeof(QueueStatsResponse))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class AppJsonContext : JsonSerializerContext;
