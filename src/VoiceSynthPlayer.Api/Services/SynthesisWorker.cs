using VoiceSynthPlayer.Models;

namespace VoiceSynthPlayer.Services;

public sealed class SynthesisWorker : BackgroundService
{
    private readonly SpeechJobQueue _jobQueue;
    private readonly VoiceSynthesisClient _synthesisClient;
    private readonly AudioCacheManager _cacheManager;
    private readonly PlaybackQueue _playbackQueue;
    private readonly JobStatusStore _statusStore;
    private readonly ILogger<SynthesisWorker> _logger;

    public SynthesisWorker(
        SpeechJobQueue jobQueue,
        VoiceSynthesisClient synthesisClient,
        AudioCacheManager cacheManager,
        PlaybackQueue playbackQueue,
        JobStatusStore statusStore,
        ILogger<SynthesisWorker> logger)
    {
        _jobQueue = jobQueue;
        _synthesisClient = synthesisClient;
        _cacheManager = cacheManager;
        _playbackQueue = playbackQueue;
        _statusStore = statusStore;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SynthesisWorker started");

        // 起動時にキャッシュクリーンアップ
        try { _cacheManager.CleanExpired(); }
        catch (Exception ex) { _logger.LogWarning(ex, "Cache cleanup failed"); }

        while (!stoppingToken.IsCancellationRequested)
        {
            var job = await _jobQueue.DequeueAsync(stoppingToken);
            if (job is null) break;

            // Check if job was cancelled while in queue
            var currentJob = _statusStore.TryGet(job.JobId);
            if (currentJob?.Status == JobStatus.Cancelled)
            {
                _logger.LogInformation("Job {JobId} was cancelled, skipping", job.JobId);
                continue;
            }

            try
            {
                await ProcessJobAsync(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Job {JobId} failed during synthesis", job.JobId);
                _statusStore.UpdateStatus(job.JobId, JobStatus.Failed, ex.Message);
            }
        }

        _logger.LogInformation("SynthesisWorker stopped");
    }

    private async Task ProcessJobAsync(SpeechJob job, CancellationToken ct)
    {
        _statusStore.UpdateStatus(job.JobId, JobStatus.Synthesizing);

        // キャッシュ照会
        var cachedPath = _cacheManager.TryGetCached(job.CacheKey);
        if (cachedPath is not null)
        {
            _logger.LogInformation("Cache HIT for job {JobId} (key: {CacheKey})",
                job.JobId, job.CacheKey[..8]);
            _statusStore.RecordCacheHit();
            _statusStore.UpdateWavPath(job.JobId, cachedPath);
            _statusStore.UpdateStatus(job.JobId, JobStatus.Synthesized);
            _playbackQueue.Enqueue(job with { WavPath = cachedPath, Status = JobStatus.Synthesized });
            return;
        }

        _logger.LogInformation("Cache MISS for job {JobId}, synthesizing...", job.JobId);
        _statusStore.RecordCacheMiss();

        // 合成実行
        var wavData = await _synthesisClient.SynthesizeAsync(job, ct);
        var wavPath = _cacheManager.Store(job.CacheKey, wavData);

        _statusStore.UpdateWavPath(job.JobId, wavPath);
        _statusStore.UpdateStatus(job.JobId, JobStatus.Synthesized);
        _logger.LogInformation("Synthesis completed for job {JobId} ({Size} bytes)",
            job.JobId, wavData.Length);

        _playbackQueue.Enqueue(job with { WavPath = wavPath, Status = JobStatus.Synthesized });
    }
}
