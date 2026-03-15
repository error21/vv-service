using System.Threading.Channels;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class SpeechJobQueue
{
    private readonly Channel<SpeechJob> _channel;

    public SpeechJobQueue(IOptions<QueueSettings> options)
    {
        _channel = Channel.CreateBounded<SpeechJob>(new BoundedChannelOptions(options.Value.MaxQueuedJobs)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false
        });
    }

    public bool TryEnqueue(SpeechJob job) => _channel.Writer.TryWrite(job);

    public IAsyncEnumerable<SpeechJob> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);

    public int Count => _channel.Reader.Count;

    public void Complete() => _channel.Writer.Complete();
}
