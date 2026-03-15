namespace VoiceSynthPlayer.Models;

public sealed record SpeakRequest(
    string Text,
    int Speaker = 1,
    decimal? SpeedScale = null,
    decimal? VolumeScale = null,
    decimal? PitchScale = null,
    decimal? IntonationScale = null,
    bool? AllowOverlap = null,
    int Priority = 0,
    string? CorrelationId = null);
