using Xunit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;
using VoiceSynthPlayer.Services;

namespace VoiceSynthPlayer.Tests;

public class AudioCacheManagerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AudioCacheManager _cache;

    public AudioCacheManagerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"vv-test-{Guid.NewGuid():N}");
        _cache = new AudioCacheManager(
            Options.Create(new CacheSettings
            {
                Directory = _tempDir,
                Enabled = true,
                RetentionDays = 7
            }),
            NullLogger<AudioCacheManager>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void TryGetCached_NoFile_ReturnsNull()
    {
        Assert.Null(_cache.TryGetCached("NONEXISTENT"));
    }

    [Fact]
    public void Store_ThenTryGetCached_ReturnsPath()
    {
        var data = new byte[] { 0x52, 0x49, 0x46, 0x46 }; // RIFF header
        var key = "ABCDEF1234567890";

        var path = _cache.Store(key, data);
        Assert.True(File.Exists(path));

        var cached = _cache.TryGetCached(key);
        Assert.Equal(path, cached);
    }

    [Fact]
    public void CleanExpired_RemovesOldFiles()
    {
        var data = new byte[] { 0x00 };
        var key = "EXPIRED_KEY_01234";
        var path = _cache.Store(key, data);

        // 最終アクセスを 30 日前に設定
        File.SetLastAccessTimeUtc(path, DateTime.UtcNow.AddDays(-30));

        _cache.CleanExpired();
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void CleanExpired_KeepsRecentFiles()
    {
        var data = new byte[] { 0x00 };
        var key = "RECENT_KEY_01234";
        var path = _cache.Store(key, data);

        _cache.CleanExpired();
        Assert.True(File.Exists(path));
    }
}
