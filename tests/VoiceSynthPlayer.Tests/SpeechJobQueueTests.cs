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

    private static SpeechJob CreateJob(string text = "test") =>
        new() { Text = text, Speaker = 1 };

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
    public async Task ReadAllAsync_ReturnsEnqueuedJobs()
    {
        var queue = CreateQueue();
        var job = CreateJob();
        queue.TryEnqueue(job);
        queue.Complete();

        var results = new List<SpeechJob>();
        await foreach (var j in queue.ReadAllAsync(CancellationToken.None))
        {
            results.Add(j);
        }

        Assert.Single(results);
        Assert.Equal(job.JobId, results[0].JobId);
    }
}
