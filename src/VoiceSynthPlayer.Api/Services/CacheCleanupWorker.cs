using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;

namespace VoiceSynthPlayer.Services;

public sealed class CacheCleanupWorker : BackgroundService
{
    private readonly AudioCacheManager _cacheManager;
    private readonly int _intervalMinutes;
    private readonly ILogger<CacheCleanupWorker> _logger;

    public CacheCleanupWorker(
        AudioCacheManager cacheManager,
        IOptions<CacheSettings> settings,
        ILogger<CacheCleanupWorker> logger)
    {
        _cacheManager = cacheManager;
        _intervalMinutes = settings.Value.CleanupIntervalMinutes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Run cleanup on startup
        RunCleanup();

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_intervalMinutes));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            RunCleanup();
        }
    }

    private void RunCleanup()
    {
        try
        {
            _cacheManager.CleanExpired();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cache cleanup failed");
        }
    }
}
