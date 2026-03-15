using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class SpeechJobQueue
{
    private readonly object _lock = new();
    private readonly SortedSet<SpeechJob> _set;
    private readonly SemaphoreSlim _signal = new(0);
    private readonly int _maxQueuedJobs;
    private bool _completed;

    public SpeechJobQueue(IOptions<QueueSettings> options)
    {
        _maxQueuedJobs = options.Value.MaxQueuedJobs;
        _set = new SortedSet<SpeechJob>(SpeechJobPriorityComparer.Instance);
    }

    public bool TryEnqueue(SpeechJob job)
    {
        lock (_lock)
        {
            if (_completed || _set.Count >= _maxQueuedJobs)
                return false;

            _set.Add(job);
        }

        _signal.Release();
        return true;
    }

    public async Task<SpeechJob?> DequeueAsync(CancellationToken ct)
    {
        try
        {
            await _signal.WaitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        lock (_lock)
        {
            if (_set.Count == 0)
                return null; // completed signal with no items

            var job = _set.Min!; // highest priority (comparer sorts highest-first)
            _set.Remove(job);
            return job;
        }
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _set.Count;
            }
        }
    }

    public bool TryCancel(Guid jobId)
    {
        lock (_lock)
        {
            var job = _set.FirstOrDefault(j => j.JobId == jobId);
            if (job is null) return false;
            _set.Remove(job);
            return true;
        }
    }

    public void Complete()
    {
        lock (_lock)
        {
            _completed = true;
        }

        _signal.Release(); // unblock any waiting DequeueAsync
    }

    /// <summary>
    /// Comparer: Priority descending (higher = first), then EnqueuedAt ascending (older = first), then JobId as tiebreaker.
    /// SortedSet.Min returns the "smallest" element, so we define "smallest" = highest priority.
    /// </summary>
    private sealed class SpeechJobPriorityComparer : IComparer<SpeechJob>
    {
        public static readonly SpeechJobPriorityComparer Instance = new();

        public int Compare(SpeechJob? x, SpeechJob? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;

            // Priority descending: higher priority value comes first (= "smaller" in sort order)
            int cmp = y.Priority.CompareTo(x.Priority);
            if (cmp != 0) return cmp;

            // EnqueuedAt ascending: older comes first (= "smaller" in sort order)
            cmp = x.EnqueuedAt.CompareTo(y.EnqueuedAt);
            if (cmp != 0) return cmp;

            // JobId as tiebreaker
            return x.JobId.CompareTo(y.JobId);
        }
    }
}
