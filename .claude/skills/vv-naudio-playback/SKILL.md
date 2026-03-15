---
name: vv-naudio-playback
description: |
  VoiceSynthPlayer用 NAudio による wav 再生パターン。
  逐次再生、重畳再生、再生完了検知、デバイスエラーハンドリング。
  PlaybackManager と PlaybackWorker の実装ガイド。
  Triggers: NAudio, playback, 再生, wav, audio, overlap, 重畳, PlaybackManager
invocable: false
tags: [naudio, audio, playback, wav]
---

# VoiceSynthPlayer NAudio 再生パターン

## このスキルの適用場面

- PlaybackManager / PlaybackWorker の実装時
- wav ファイル再生の実装時
- 逐次再生 / 重畳再生の切り替え実装時
- 再生完了検知・エラーハンドリング時

---

## NAudio 基本: wav ファイル再生

```csharp
using NAudio.Wave;

// 最小限の wav 再生
using var reader = new AudioFileReader("path/to/audio.wav");
using var outputDevice = new WaveOutEvent();
outputDevice.Init(reader);
outputDevice.Play();

// 再生完了まで待機
var tcs = new TaskCompletionSource();
outputDevice.PlaybackStopped += (_, e) =>
{
    if (e.Exception is not null)
        tcs.SetException(e.Exception);
    else
        tcs.SetResult();
};
await tcs.Task;
```

---

## PlaybackSession: 単一再生セッション

```csharp
public sealed class PlaybackSession : IDisposable
{
    private readonly AudioFileReader _reader;
    private readonly WaveOutEvent _outputDevice;
    private readonly TaskCompletionSource _completion = new();

    public Guid JobId { get; }
    public Task Completion => _completion.Task;

    public PlaybackSession(Guid jobId, string wavPath)
    {
        JobId = jobId;
        _reader = new AudioFileReader(wavPath);
        _outputDevice = new WaveOutEvent();
        _outputDevice.Init(_reader);
        _outputDevice.PlaybackStopped += OnPlaybackStopped;
    }

    public void Start()
    {
        _outputDevice.Play();
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
            _completion.TrySetException(e.Exception);
        else
            _completion.TrySetResult();
    }

    public void Dispose()
    {
        _outputDevice.PlaybackStopped -= OnPlaybackStopped;
        _outputDevice.Dispose();
        _reader.Dispose();
    }
}
```

---

## PlaybackManager: 再生制御

```csharp
public sealed class PlaybackManager
{
    private readonly IOptions<PlaybackSettings> _settings;
    private readonly JobStatusStore _statusStore;
    private readonly ILogger<PlaybackManager> _logger;
    private readonly SemaphoreSlim _overlapSemaphore;

    public PlaybackManager(
        IOptions<PlaybackSettings> settings,
        JobStatusStore statusStore,
        ILogger<PlaybackManager> logger)
    {
        _settings = settings;
        _statusStore = statusStore;
        _logger = logger;
        _overlapSemaphore = new SemaphoreSlim(settings.Value.MaxConcurrentPlaybacks);
    }

    /// <summary>wav を再生し、完了まで待機する。</summary>
    public async Task PlayAsync(SpeechJob job, CancellationToken ct)
    {
        if (job.WavPath is null)
            throw new InvalidOperationException("WavPath is not set");

        await _overlapSemaphore.WaitAsync(ct);
        try
        {
            _statusStore.UpdateStatus(job.JobId, JobStatus.Playing);
            _logger.LogInformation("Playing job {JobId}: {WavPath}", job.JobId, job.WavPath);

            using var session = new PlaybackSession(job.JobId, job.WavPath);
            session.Start();

            // 再生完了またはキャンセルを待機
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var completionTask = session.Completion;
            var cancelTask = Task.Delay(Timeout.Infinite, cts.Token);

            var finished = await Task.WhenAny(completionTask, cancelTask);

            if (finished == completionTask)
            {
                await completionTask; // 例外があれば再スロー
                _statusStore.UpdateStatus(job.JobId, JobStatus.Completed);
                _logger.LogInformation("Playback completed for job {JobId}", job.JobId);
            }
            else
            {
                _statusStore.UpdateStatus(job.JobId, JobStatus.Cancelled);
            }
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
}
```

---

## PlaybackWorker: 再生ワーカー

```csharp
public sealed class PlaybackWorker : BackgroundService
{
    private readonly PlaybackQueue _queue;
    private readonly PlaybackManager _playbackManager;
    private readonly IOptions<PlaybackSettings> _settings;
    private readonly ILogger<PlaybackWorker> _logger;

    public PlaybackWorker(
        PlaybackQueue queue,
        PlaybackManager playbackManager,
        IOptions<PlaybackSettings> settings,
        ILogger<PlaybackWorker> logger)
    {
        _queue = queue;
        _playbackManager = playbackManager;
        _settings = settings;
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
                    // 重畳再生: 非同期で並行実行（セマフォで上限制御）
                    _ = _playbackManager.PlayAsync(job, stoppingToken);
                }
                else
                {
                    // 逐次再生: 完了まで待機してから次へ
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
}
```

---

## 逐次再生 vs 重畳再生

### 逐次再生 (`AllowOverlap = false`)

```
Job A: [████████████]
Job B:               [████████████]
Job C:                             [████████████]
```

- PlaybackWorker が `await PlayAsync()` で完了まで待機
- 次のジョブは前のジョブ完了後に開始

### 重畳再生 (`AllowOverlap = true`)

```
Job A: [████████████]
Job B:    [████████████]
Job C:        [████████████]
```

- PlaybackWorker が `_ = PlayAsync()` で fire-and-forget
- `SemaphoreSlim` で同時再生数を `MaxConcurrentPlaybacks` に制限
- 上限到達時は `WaitAsync` で空きまで待機

---

## NAudio の注意点

### Windows ネイティブ必須

NAudio は Windows Audio API (WASAPI, WaveOut 等) を使用するため、
WSL 上では動作しない。必ず Windows ネイティブプロセスとして実行すること。

### WaveOutEvent vs WasapiOut

| 機能 | WaveOutEvent | WasapiOut |
|------|-------------|-----------|
| レイテンシ | 高め | 低い |
| 安定性 | 高い | 高い |
| 共有/排他 | 共有のみ | 共有/排他 |
| 推奨場面 | 一般的な再生 | 低レイテンシ要求時 |

初期実装では **WaveOutEvent** を推奨（安定性優先）。

### リソース解放

```csharp
// 必ず Dispose すること
using var reader = new AudioFileReader(path);
using var device = new WaveOutEvent();

// PlaybackStopped イベントハンドラの解除も忘れずに
device.PlaybackStopped -= handler;
```

### 再生エラーの種類

| エラー | 原因 | 対処 |
|--------|------|------|
| `MmException` | オーディオデバイスエラー | ジョブ Failed、ログ出力 |
| `FileNotFoundException` | wav ファイル消失 | ジョブ Failed、キャッシュ無効化 |
| `InvalidOperationException` | フォーマット不一致 | ジョブ Failed、ログ出力 |

---

## fire-and-forget の安全な実装

```csharp
// BAD: 例外が握り潰される
_ = PlayAsync(job, ct);

// GOOD: 例外をログに記録
_ = PlayWithLoggingAsync(job, ct);

private async Task PlayWithLoggingAsync(SpeechJob job, CancellationToken ct)
{
    try
    {
        await _playbackManager.PlayAsync(job, ct);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Background playback failed for job {JobId}", job.JobId);
    }
}
```
