using Xunit;
using VoiceSynthPlayer.Models;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Tests;

public class JobStatusStoreTests
{
    private static SpeechJob CreateJob() =>
        new() { Text = "test", Speaker = 1 };

    [Fact]
    public void Register_ThenTryGet_ReturnsJob()
    {
        var store = new JobStatusStore();
        var job = CreateJob();
        store.Register(job);

        var result = store.TryGet(job.JobId);
        Assert.NotNull(result);
        Assert.Equal(job.JobId, result.JobId);
    }

    [Fact]
    public void TryGet_UnknownId_ReturnsNull()
    {
        var store = new JobStatusStore();
        Assert.Null(store.TryGet(Guid.NewGuid()));
    }

    [Fact]
    public void UpdateStatus_ChangesStatusAndTimestamps()
    {
        var store = new JobStatusStore();
        var job = CreateJob();
        store.Register(job);

        store.UpdateStatus(job.JobId, JobStatus.Synthesizing);
        var updated = store.TryGet(job.JobId)!;
        Assert.Equal(JobStatus.Synthesizing, updated.Status);
        Assert.NotNull(updated.StartedAt);

        store.UpdateStatus(job.JobId, JobStatus.Completed);
        var completed = store.TryGet(job.JobId)!;
        Assert.Equal(JobStatus.Completed, completed.Status);
        Assert.NotNull(completed.CompletedAt);
    }

    [Fact]
    public void UpdateStatus_WithError_SetsErrorMessage()
    {
        var store = new JobStatusStore();
        var job = CreateJob();
        store.Register(job);

        store.UpdateStatus(job.JobId, JobStatus.Failed, "Engine timeout");
        var result = store.TryGet(job.JobId)!;
        Assert.Equal(JobStatus.Failed, result.Status);
        Assert.Equal("Engine timeout", result.ErrorMessage);
    }

    [Fact]
    public void UpdateWavPath_SetsPath()
    {
        var store = new JobStatusStore();
        var job = CreateJob();
        store.Register(job);

        store.UpdateWavPath(job.JobId, "/tmp/test.wav");
        var result = store.TryGet(job.JobId)!;
        Assert.Equal("/tmp/test.wav", result.WavPath);
    }

    [Fact]
    public void GetStats_ReturnsCorrectCounts()
    {
        var store = new JobStatusStore();

        var job1 = CreateJob();
        var job2 = CreateJob();
        store.Register(job1);
        store.Register(job2);

        store.UpdateStatus(job1.JobId, JobStatus.Synthesizing);
        store.UpdateStatus(job2.JobId, JobStatus.Playing);

        store.RecordCacheHit();
        store.RecordCacheMiss();
        store.RecordCacheMiss();

        var stats = store.GetStats(queuedCount: 5, activePlaybackCount: 2, maxConcurrentPlaybacks: 3);
        Assert.Equal(5, stats.QueuedCount);
        Assert.Equal(1, stats.SynthesizingCount);
        Assert.Equal(1, stats.PlayingCount);
        Assert.Equal(0.33, stats.CacheHitRate);
        Assert.Equal(2, stats.ActivePlaybackCount);
        Assert.Equal(3, stats.MaxConcurrentPlaybacks);
    }
}
