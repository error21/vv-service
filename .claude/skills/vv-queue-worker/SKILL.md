---
name: vv-queue-worker
description: |
  VoiceSynthPlayer用 Channel<T> + BackgroundService によるキュー・ワーカーパターン。
  合成キュー(SpeechJobQueue)、合成ワーカー(SynthesisWorker)、再生キュー(PlaybackQueue)の実装ガイド。
  .NET 8 対応。
  Triggers: queue, worker, Channel, BackgroundService, キュー, ワーカー, producer consumer
invocable: false
tags: [concurrency, channel, backgroundservice, queue]
---

# VoiceSynthPlayer キュー・ワーカーパターン (.NET 8)

## このスキルの適用場面

- SpeechJobQueue / PlaybackQueue の実装時
- SynthesisWorker の実装時
- Channel<T> の Bounded/Unbounded 選択時
- BackgroundService のライフサイクル管理時

---

## アーキテクチャ概要

```
受付 → [SpeechJobQueue (Channel<SpeechJob>)] → SynthesisWorker → [PlaybackQueue] → PlaybackManager
```

- **受付**: 即座にキューへ投入して応答を返す
- **合成ワーカー**: BackgroundService で Channel から消費、少数ワーカーで直列処理
- **再生**: 合成完了後に別キューで管理

---

## 1. SpeechJobQueue: BoundedChannel パターン

```csharp
public sealed class SpeechJobQueue
{
    private readonly Channel<SpeechJob> _channel;

    public SpeechJobQueue(IOptions<QueueSettings> options)
    {
        _channel = Channel.CreateBounded<SpeechJob>(new BoundedChannelOptions(options.Value.MaxQueuedJobs)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,  // ワーカー数拡張に対応
            SingleWriter = false   // 複数受付スレッドから書き込み可能
        });
    }

    /// <summary>キューに追加。満杯時は即座に false を返す。</summary>
    public bool TryEnqueue(SpeechJob job)
    {
        return _channel.Writer.TryWrite(job);
    }

    /// <summary>ワーカーがジョブを取り出す。キャンセルまで待機。</summary>
    public async ValueTask<SpeechJob> DequeueAsync(CancellationToken ct)
    {
        return await _channel.Reader.ReadAsync(ct);
    }

    /// <summary>ワーカーループ用。キャンセルされるまで列挙。</summary>
    public IAsyncEnumerable<SpeechJob> ReadAllAsync(CancellationToken ct)
    {
        return _channel.Reader.ReadAllAsync(ct);
    }

    public int Count => _channel.Reader.Count;

    public void Complete() => _channel.Writer.Complete();
}
```

### キューあふれ制御

仕様では初期実装は「最大件数超過で受付拒否」を推奨:

```csharp
// 受付側で TryWrite を使用（ブロックしない）
if (!_queue.TryEnqueue(job))
{
    return Results.Problem("Queue is full", statusCode: 503);
}
```

`FullMode = BoundedChannelFullMode.Wait` は `WriteAsync` 使用時のみ効く。
`TryWrite` なら即座に `false` が返るので受付拒否パターンに最適。

---

## 2. SynthesisWorker: BackgroundService パターン

```csharp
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

        await foreach (var job in _jobQueue.ReadAllAsync(stoppingToken))
        {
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
                _logger.LogError(ex, "Job {JobId} failed", job.JobId);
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
            _logger.LogInformation("Cache HIT for job {JobId}", job.JobId);
            job = job with { WavPath = cachedPath };
            _statusStore.UpdateStatus(job.JobId, JobStatus.Synthesized);
            _playbackQueue.Enqueue(job);
            return;
        }

        _logger.LogInformation("Cache MISS for job {JobId}, synthesizing", job.JobId);

        // 合成実行
        var wavPath = await _synthesisClient.SynthesizeAsync(job, ct);
        _cacheManager.Store(job.CacheKey, wavPath);

        job = job with { WavPath = wavPath };
        _statusStore.UpdateStatus(job.JobId, JobStatus.Synthesized);
        _playbackQueue.Enqueue(job);
    }
}
```

### ワーカー数制御

初期値はワーカー1本。設定で2まで拡張可能:

```csharp
// Program.cs でワーカー数分 AddHostedService
for (var i = 0; i < synthesisSettings.WorkerCount; i++)
{
    builder.Services.AddHostedService<SynthesisWorker>();
}
```

---

## 3. PlaybackQueue: 再生待ちキュー

```csharp
public sealed class PlaybackQueue
{
    private readonly Channel<SpeechJob> _channel;

    public PlaybackQueue()
    {
        // 再生キューは unbounded（合成済みなので溜まりにくい）
        _channel = Channel.CreateUnbounded<SpeechJob>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
    }

    public void Enqueue(SpeechJob job)
    {
        _channel.Writer.TryWrite(job);
    }

    public IAsyncEnumerable<SpeechJob> ReadAllAsync(CancellationToken ct)
    {
        return _channel.Reader.ReadAllAsync(ct);
    }
}
```

---

## 重要な設計指針

### CancellationToken を常に受け取る

```csharp
// GOOD: シャットダウン時にグレースフルに停止
await foreach (var job in _queue.ReadAllAsync(stoppingToken))

// BAD: キャンセルできない
await foreach (var job in _queue.ReadAllAsync(default))
```

### 失敗の局所化

```csharp
// GOOD: 1ジョブの失敗が他ジョブに影響しない
await foreach (var job in _queue.ReadAllAsync(ct))
{
    try { await ProcessJobAsync(job, ct); }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
    catch (Exception ex) { _logger.LogError(ex, "Job failed"); }
}

// BAD: 1ジョブの失敗でワーカー停止
await foreach (var job in _queue.ReadAllAsync(ct))
{
    await ProcessJobAsync(job, ct); // 例外でループ脱出
}
```

### async/await を全経路で使う

```csharp
// BAD: ブロッキング → デッドロックリスク
var result = _client.SynthesizeAsync(job).Result;

// GOOD: async all the way
var result = await _client.SynthesizeAsync(job, ct);
```

---

## アンチパターン

| パターン | 問題 | 代替 |
|---------|------|------|
| `new Thread()` | スレッド管理が煩雑 | `BackgroundService` |
| `Task.Run` + 無限ループ | ライフサイクル管理が困難 | `BackgroundService.ExecuteAsync` |
| `lock` でキュー保護 | Channel が内部で処理済み | `Channel<T>` |
| `ConcurrentQueue` + ポーリング | CPU 浪費 | `Channel<T>` (await で待機) |
| `BlockingCollection` | async 非対応 | `Channel<T>` |
