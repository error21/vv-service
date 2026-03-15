using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class SpeechRequestReceiver
{
    private readonly SpeechJobQueue _queue;
    private readonly JobStatusStore _statusStore;
    private readonly SynthesisSettings _synthesisSettings;
    private readonly PlaybackSettings _playbackSettings;
    private readonly ILogger<SpeechRequestReceiver> _logger;

    public SpeechRequestReceiver(
        SpeechJobQueue queue,
        JobStatusStore statusStore,
        IOptions<SynthesisSettings> synthesisSettings,
        IOptions<PlaybackSettings> playbackSettings,
        ILogger<SpeechRequestReceiver> logger)
    {
        _queue = queue;
        _statusStore = statusStore;
        _synthesisSettings = synthesisSettings.Value;
        _playbackSettings = playbackSettings.Value;
        _logger = logger;
    }

    public AcceptResult Accept(SpeakRequest request)
    {
        var speedScale = request.SpeedScale ?? _synthesisSettings.DefaultSpeedScale;
        var volumeScale = request.VolumeScale ?? 1.0m;
        var pitchScale = request.PitchScale ?? 0.0m;
        var intonationScale = request.IntonationScale ?? 1.0m;
        var speaker = request.Speaker >= 0 ? request.Speaker : _synthesisSettings.DefaultSpeaker;

        var job = new SpeechJob
        {
            Text = request.Text,
            Speaker = speaker,
            SpeedScale = speedScale,
            VolumeScale = volumeScale,
            PitchScale = pitchScale,
            IntonationScale = intonationScale,
            AllowOverlap = request.AllowOverlap ?? _playbackSettings.AllowOverlapDefault,
            Priority = request.Priority,
            CorrelationId = request.CorrelationId,
            CacheKey = ComputeCacheKey(request.Text, speaker, speedScale, volumeScale, pitchScale, intonationScale),
        };

        if (!_queue.TryEnqueue(job))
        {
            _logger.LogWarning("Queue full, rejecting job for text: {TextPreview}",
                request.Text[..Math.Min(20, request.Text.Length)]);
            return AcceptResult.Failure("Queue is full");
        }

        _statusStore.Register(job);
        _logger.LogInformation("Job {JobId} accepted (correlation: {CorrelationId})",
            job.JobId, job.CorrelationId ?? "-");

        return AcceptResult.Success(job.JobId);
    }

    private static string ComputeCacheKey(
        string text, int speaker, decimal speed, decimal volume, decimal pitch, decimal intonation)
    {
        var raw = $"{text}|{speaker}|{speed}|{volume}|{pitch}|{intonation}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash);
    }
}
