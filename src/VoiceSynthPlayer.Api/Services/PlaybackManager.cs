using Microsoft.Extensions.Options;
using NAudio.Wave;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class PlaybackManager
{
    private readonly PlaybackSettings _settings;
    private readonly JobStatusStore _statusStore;
    private readonly ILogger<PlaybackManager> _logger;
    private readonly SemaphoreSlim _overlapSemaphore;

    public PlaybackManager(
        IOptions<PlaybackSettings> settings,
        JobStatusStore statusStore,
        ILogger<PlaybackManager> logger)
    {
        _settings = settings.Value;
        _statusStore = statusStore;
        _logger = logger;
        _overlapSemaphore = new SemaphoreSlim(_settings.MaxConcurrentPlaybacks);
    }

    public int ActivePlaybackCount => _settings.MaxConcurrentPlaybacks - _overlapSemaphore.CurrentCount;
    public int MaxConcurrentPlaybacks => _settings.MaxConcurrentPlaybacks;

    public async Task PlayAsync(SpeechJob job, CancellationToken ct)
    {
        if (job.WavPath is null)
            throw new InvalidOperationException($"WavPath is not set for job {job.JobId}");

        await _overlapSemaphore.WaitAsync(ct);
        try
        {
            _statusStore.UpdateStatus(job.JobId, JobStatus.Playing);
            _logger.LogInformation("Playing job {JobId}: {WavPath}", job.JobId, job.WavPath);

            await PlayWavFileAsync(job.WavPath, ct);

            _statusStore.UpdateStatus(job.JobId, JobStatus.Completed);
            _logger.LogInformation("Playback completed for job {JobId}", job.JobId);
        }
        catch (OperationCanceledException)
        {
            _statusStore.UpdateStatus(job.JobId, JobStatus.Cancelled);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Playback failed for job {JobId}", job.JobId);
            _statusStore.UpdateStatus(job.JobId, JobStatus.Failed, ex.Message);
        }
        finally
        {
            _overlapSemaphore.Release();
        }
    }

    private static async Task PlayWavFileAsync(string wavPath, CancellationToken ct)
    {
        using var reader = new AudioFileReader(wavPath);
        using var outputDevice = new WaveOutEvent();

        var tcs = new TaskCompletionSource();
        outputDevice.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is not null)
                tcs.TrySetException(e.Exception);
            else
                tcs.TrySetResult();
        };

        outputDevice.Init(reader);
        outputDevice.Play();

        // 再生完了またはキャンセルを待機
        using var registration = ct.Register(() => tcs.TrySetCanceled(ct));
        await tcs.Task;
    }
}
