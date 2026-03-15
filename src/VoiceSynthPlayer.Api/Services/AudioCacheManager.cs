using Microsoft.Extensions.Options;
using VoiceSynthPlayer.Configuration;

namespace VoiceSynthPlayer.Services;

public sealed class AudioCacheManager
{
    private readonly CacheSettings _settings;
    private readonly string _cacheDir;
    private readonly ILogger<AudioCacheManager> _logger;

    public AudioCacheManager(IOptions<CacheSettings> settings, ILogger<AudioCacheManager> logger)
    {
        _settings = settings.Value;
        _cacheDir = Path.GetFullPath(_settings.Directory);
        _logger = logger;

        if (_settings.Enabled)
        {
            System.IO.Directory.CreateDirectory(_cacheDir);
        }
    }

    public string? TryGetCached(string cacheKey)
    {
        if (!_settings.Enabled) return null;

        var path = GetCachePath(cacheKey);
        if (!File.Exists(path)) return null;

        // 最終アクセス日時更新
        File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
        return path;
    }

    public string Store(string cacheKey, byte[] wavData)
    {
        var path = GetCachePath(cacheKey);
        var dir = Path.GetDirectoryName(path)!;
        System.IO.Directory.CreateDirectory(dir);

        File.WriteAllBytes(path, wavData);
        _logger.LogDebug("Cached wav: {Path} ({Size} bytes)", path, wavData.Length);

        return path;
    }

    public void CleanExpired()
    {
        if (!_settings.Enabled || _settings.RetentionDays <= 0) return;

        var cutoff = DateTime.UtcNow.AddDays(-_settings.RetentionDays);
        var dir = new DirectoryInfo(_cacheDir);
        if (!dir.Exists) return;

        var deleted = 0;
        foreach (var file in dir.EnumerateFiles("*.wav", SearchOption.AllDirectories))
        {
            if (file.LastAccessTimeUtc < cutoff)
            {
                file.Delete();
                deleted++;
            }
        }

        if (deleted > 0)
        {
            _logger.LogInformation("Cleaned {Count} expired cache files", deleted);
        }

        // 空ディレクトリ削除
        foreach (var subDir in dir.EnumerateDirectories("*", SearchOption.AllDirectories))
        {
            if (subDir.Exists && !subDir.EnumerateFileSystemInfos().Any())
            {
                subDir.Delete();
            }
        }
    }

    private string GetCachePath(string cacheKey)
    {
        // cacheKey の先頭2文字をサブディレクトリにする (分散)
        var prefix = cacheKey.Length >= 2 ? cacheKey[..2] : cacheKey;
        return Path.Combine(_cacheDir, prefix, $"{cacheKey}.wav");
    }
}
