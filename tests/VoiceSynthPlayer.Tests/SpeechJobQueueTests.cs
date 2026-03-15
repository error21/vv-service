using Xunit;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Tests;

public class SpeechJobQueueTests
{
    private static SpeechJobQueue CreateQueue(int maxJobs = 10) =>
        new(Options.Create(new QueueSettings { MaxQueuedJobs = maxJobs }));

    private static SpeechJob CreateJob(string text = "test", int priority = 0, DateTimeOffset? enqueuedAt = null) =>
        new()
        {
            Text = text,
            Speaker = 1,
            Priority = priority,
            EnqueuedAt = enqueuedAt ?? DateTimeOffset.UtcNow
        };

    [Fact]
    public void TryEnqueue_WithinCapacity_ReturnsTrue()
    {
        var queue = CreateQueue();
        Assert.True(queue.TryEnqueue(CreateJob()));
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void TryEnqueue_ExceedsCapacity_ReturnsFalse()
    {
        var queue = CreateQueue(maxJobs: 2);
        Assert.True(queue.TryEnqueue(CreateJob("a")));
        Assert.True(queue.TryEnqueue(CreateJob("b")));
        Assert.False(queue.TryEnqueue(CreateJob("c")));
    }

    [Fact]
    public async Task DequeueAsync_ReturnsEnqueuedJobs()
    {
        var queue = CreateQueue();
        var job = CreateJob();
        queue.TryEnqueue(job);
        queue.Complete();

        var result = await queue.DequeueAsync(CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(job.JobId, result.JobId);

        // After Complete + all items consumed, next dequeue returns null
        var nullResult = await queue.DequeueAsync(CancellationToken.None);
        Assert.Null(nullResult);
    }

    [Fact]
    public async Task DequeueAsync_ReturnsHigherPriorityFirst()
    {
        var queue = CreateQueue();
        var lowPriority = CreateJob("low", priority: 0);
        var highPriority = CreateJob("high", priority: 10);

        queue.TryEnqueue(lowPriority);
        queue.TryEnqueue(highPriority);

        var first = await queue.DequeueAsync(CancellationToken.None);
        var second = await queue.DequeueAsync(CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(highPriority.JobId, first.JobId);
        Assert.Equal(lowPriority.JobId, second.JobId);
    }

    [Fact]
    public async Task DequeueAsync_SamePriority_ReturnsFifoOrder()
    {
        var queue = CreateQueue();
        var earlier = DateTimeOffset.UtcNow;
        var later = earlier.AddSeconds(1);

        var firstJob = CreateJob("first", priority: 5, enqueuedAt: earlier);
        var secondJob = CreateJob("second", priority: 5, enqueuedAt: later);

        queue.TryEnqueue(secondJob); // enqueue later-timestamped first (order shouldn't matter)
        queue.TryEnqueue(firstJob);

        var first = await queue.DequeueAsync(CancellationToken.None);
        var second = await queue.DequeueAsync(CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(firstJob.JobId, first.JobId);   // earlier EnqueuedAt comes first
        Assert.Equal(secondJob.JobId, second.JobId);
    }
}
