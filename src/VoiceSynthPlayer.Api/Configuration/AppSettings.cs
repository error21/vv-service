namespace VoiceSynthPlayer.Configuration;

public sealed class EngineSettings
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:50021";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxRetryCount { get; set; } = 1;
}

public sealed class SynthesisSettings
{
    public int WorkerCount { get; set; } = 1;
    public int DefaultSpeaker { get; set; } = 1;
    public decimal DefaultSpeedScale { get; set; } = 1.5m;
}

public sealed class PlaybackSettings
{
    public bool AllowOverlapDefault { get; set; } = true;
    public int MaxConcurrentPlaybacks { get; set; } = 4;
}

public sealed class QueueSettings
{
    public int MaxQueuedJobs { get; set; } = 100;
}

public sealed class CacheSettings
{
    public string Directory { get; set; } = "cache";
    public bool Enabled { get; set; } = true;
    public int RetentionDays { get; set; } = 7;
    public int CleanupIntervalMinutes { get; init; } = 60;
}
