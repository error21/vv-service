namespace VoiceSynthPlayer.Models;

public sealed record SpeakResponse(
    Guid JobId,
    string Status);

public sealed record JobStatusResponse(
    Guid JobId,
    string Status,
    string? WavPath,
    string? ErrorMessage);

public sealed record QueueStatsResponse(
    int QueuedCount,
    int SynthesizingCount,
    int PlayingCount,
    double CacheHitRate,
    int ActivePlaybackCount,
    int MaxConcurrentPlaybacks);

public sealed record CancelResponse(Guid JobId, string Status, string? Message = null);
