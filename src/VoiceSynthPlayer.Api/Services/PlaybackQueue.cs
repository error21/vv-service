using System.Threading.Channels;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class PlaybackQueue
{
    private readonly Channel<SpeechJob> _channel;

    public PlaybackQueue()
    {
        _channel = Channel.CreateUnbounded<SpeechJob>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
    }

    public void Enqueue(SpeechJob job) => _channel.Writer.TryWrite(job);

    public IAsyncEnumerable<SpeechJob> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}
