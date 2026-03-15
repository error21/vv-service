using System.Collections.Concurrent;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class JobStatusStore
{
    private readonly ConcurrentDictionary<Guid, SpeechJob> _jobs = new();
    private long _cacheHits;
    private long _cacheMisses;

    public void Register(SpeechJob job) => _jobs[job.JobId] = job;

    public SpeechJob? TryGet(Guid jobId) =>
        _jobs.TryGetValue(jobId, out var job) ? job : null;

    public void UpdateStatus(Guid jobId, JobStatus status, string? errorMessage = null)
    {
        if (!_jobs.TryGetValue(jobId, out var current))
            return;

        var updated = current with
        {
            Status = status,
            ErrorMessage = errorMessage ?? current.ErrorMessage,
            StartedAt = status == JobStatus.Synthesizing ? DateTimeOffset.UtcNow : current.StartedAt,
            CompletedAt = status is JobStatus.Completed or JobStatus.Failed or JobStatus.Cancelled
                ? DateTimeOffset.UtcNow
                : current.CompletedAt
        };

        _jobs[jobId] = updated;
    }

    public void UpdateWavPath(Guid jobId, string wavPath)
    {
        if (_jobs.TryGetValue(jobId, out var current))
        {
            _jobs[jobId] = current with { WavPath = wavPath };
        }
    }

    public void RecordCacheHit() => Interlocked.Increment(ref _cacheHits);
    public void RecordCacheMiss() => Interlocked.Increment(ref _cacheMisses);

    public QueueStatsResponse GetStats(int queuedCount, int activePlaybackCount, int maxConcurrentPlaybacks)
    {
        var jobs = _jobs.Values;
        var synthesizingCount = jobs.Count(j => j.Status == JobStatus.Synthesizing);
        var playingCount = jobs.Count(j => j.Status == JobStatus.Playing);

        var totalLookups = Interlocked.Read(ref _cacheHits) + Interlocked.Read(ref _cacheMisses);
        var hitRate = totalLookups > 0
            ? (double)Interlocked.Read(ref _cacheHits) / totalLookups
            : 0.0;

        return new QueueStatsResponse(queuedCount, synthesizingCount, playingCount, Math.Round(hitRate, 2),
            activePlaybackCount, maxConcurrentPlaybacks);
    }
}
