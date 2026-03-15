namespace VoiceSynthPlayer.Models;

public sealed record SpeechJob
{
    public Guid JobId { get; init; } = Guid.NewGuid();
    public required string Text { get; init; }
    public required int Speaker { get; init; }
    public decimal SpeedScale { get; init; } = 1.5m;
    public decimal VolumeScale { get; init; } = 1.0m;
    public decimal PitchScale { get; init; } = 0.0m;
    public decimal IntonationScale { get; init; } = 1.0m;
    public bool AllowOverlap { get; init; } = true;
    public int Priority { get; init; }
    public string? CorrelationId { get; init; }
    public JobStatus Status { get; init; } = JobStatus.Queued;
    public DateTimeOffset EnqueuedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string CacheKey { get; init; } = string.Empty;
    public string? WavPath { get; init; }
    public string? ErrorMessage { get; init; }
}

public enum JobStatus
{
    Queued,
    Synthesizing,
    Synthesized,
    Playing,
    Completed,
    Failed,
    Cancelled
}
