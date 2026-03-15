using Xunit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Tests;

public sealed class CacheCleanupWorkerTests : IDisposable
{
    private readonly string _tempDir;

    public CacheCleanupWorkerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"vv-cleanup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ExecuteAsync_RunsCleanupOnStartup()
    {
        // Arrange - create an expired cache file
        var cacheSettings = Options.Create(new CacheSettings
        {
            Directory = _tempDir,
            Enabled = true,
            RetentionDays = 1,
            CleanupIntervalMinutes = 60
        });
        var cacheManager = new AudioCacheManager(cacheSettings, NullLogger<AudioCacheManager>.Instance);

        // Store a file and make it old
        var key = "test-cleanup-key";
        var wavData = new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00 };
        var path = cacheManager.Store(key, wavData);
        File.SetLastAccessTimeUtc(path, DateTime.UtcNow.AddDays(-30));

        // Verify file exists before cleanup
        Assert.True(File.Exists(path));

        var worker = new CacheCleanupWorker(
            cacheManager,
            cacheSettings,
            NullLogger<CacheCleanupWorker>.Instance);

        // Act - start worker briefly
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            await worker.StartAsync(cts.Token);
            await Task.Delay(200, CancellationToken.None);
            await worker.StopAsync(CancellationToken.None);
        }
        catch (OperationCanceledException) { }

        // Assert - expired file should be cleaned
        Assert.False(File.Exists(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
