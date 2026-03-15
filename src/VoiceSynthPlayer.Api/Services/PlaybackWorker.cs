using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class PlaybackWorker : BackgroundService
{
    private readonly PlaybackQueue _queue;
    private readonly PlaybackManager _playbackManager;
    private readonly ILogger<PlaybackWorker> _logger;

    public PlaybackWorker(
        PlaybackQueue queue,
        PlaybackManager playbackManager,
        ILogger<PlaybackWorker> logger)
    {
        _queue = queue;
        _playbackManager = playbackManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PlaybackWorker started");

        await foreach (var job in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (job.AllowOverlap)
                {
                    // 重畳再生: fire-and-forget（セマフォで上限制御）
                    _ = PlayWithLoggingAsync(job, stoppingToken);
                }
                else
                {
                    // 逐次再生: 完了まで待機
                    await _playbackManager.PlayAsync(job, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PlaybackWorker error for job {JobId}", job.JobId);
            }
        }

        _logger.LogInformation("PlaybackWorker stopped");
    }

    private async Task PlayWithLoggingAsync(SpeechJob job, CancellationToken ct)
    {
        try
        {
            await _playbackManager.PlayAsync(job, ct);
        }
        catch (OperationCanceledException)
        {
            // シャットダウン時は静かに終了
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Background playback failed for job {JobId}", job.JobId);
        }
    }
}
