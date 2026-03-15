---
name: vv-minimal-api
description: |
  VoiceSynthPlayer用 ASP.NET Core Minimal API パターン。
  POST /speak、GET /jobs/{id}、GET /stats エンドポイント設計。
  System.Text.Json Source Generator、バリデーション、エラーレスポンス。
  .NET 8 対応。
  Triggers: API, endpoint, Minimal API, エンドポイント, REST, speak, jobs, stats
invocable: false
tags: [aspnet, minimal-api, rest, json]
---

# VoiceSynthPlayer Minimal API パターン (.NET 8)

## このスキルの適用場面

- POST /speak エンドポイント実装時
- GET /jobs/{id} エンドポイント実装時
- GET /stats エンドポイント実装時
- リクエスト/レスポンスモデル設計時
- System.Text.Json Source Generator 設定時

---

## エンドポイントマッピング

```csharp
public static class SpeechEndpoints
{
    public static void MapSpeechEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/")
            .WithOpenApi();

        group.MapPost("/speak", HandleSpeak);
        group.MapGet("/jobs/{jobId:guid}", HandleGetJob);
        group.MapGet("/stats", HandleGetStats);
    }

    private static IResult HandleSpeak(
        SpeakRequest request,
        SpeechRequestReceiver receiver)
    {
        // バリデーション
        if (string.IsNullOrWhiteSpace(request.Text))
            return Results.BadRequest(new { error = "text is required" });

        if (request.Text.Length > 1000)
            return Results.BadRequest(new { error = "text exceeds maximum length (1000)" });

        // 受付処理
        var result = receiver.Accept(request);

        return result.IsSuccess
            ? Results.Ok(new SpeakResponse(result.JobId, "Queued"))
            : Results.Problem(result.ErrorMessage, statusCode: 503);
    }

    private static IResult HandleGetJob(
        Guid jobId,
        JobStatusStore statusStore)
    {
        var job = statusStore.TryGet(jobId);
        if (job is null)
            return Results.NotFound();

        return Results.Ok(new JobStatusResponse(
            job.JobId,
            job.Status.ToString(),
            job.WavPath,
            job.ErrorMessage));
    }

    private static IResult HandleGetStats(
        SpeechJobQueue jobQueue,
        JobStatusStore statusStore)
    {
        var stats = statusStore.GetStats(jobQueue.Count);
        return Results.Ok(stats);
    }
}
```

---

## リクエスト/レスポンスモデル

```csharp
// --- Request ---

public sealed record SpeakRequest(
    string Text,
    int Speaker = 1,
    decimal? SpeedScale = null,
    decimal? VolumeScale = null,
    decimal? PitchScale = null,
    decimal? IntonationScale = null,
    bool? AllowOverlap = null,
    int Priority = 0,
    string? CorrelationId = null);

// --- Responses ---

public sealed record SpeakResponse(
    Guid JobId,
    string Status);

public sealed record JobStatusResponse(
    Guid JobId,
    string Status,
    string? WavPath,
    string? ErrorMessage);

public sealed record QueueStatsResponse(
    int QueuedCount,
    int SynthesizingCount,
    int PlayingCount,
    double CacheHitRate);
```

---

## System.Text.Json Source Generator

```csharp
[JsonSerializable(typeof(SpeakRequest))]
[JsonSerializable(typeof(SpeakResponse))]
[JsonSerializable(typeof(JobStatusResponse))]
[JsonSerializable(typeof(QueueStatsResponse))]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
public partial class AppJsonContext : JsonSerializerContext { }
```

### Program.cs での登録

```csharp
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});
```

---

## SpeechJob モデル

```csharp
public sealed record SpeechJob
{
    public Guid JobId { get; init; } = Guid.NewGuid();
    public required string Text { get; init; }
    public required int Speaker { get; init; }
    public decimal SpeedScale { get; init; } = 1.5m;
    public decimal VolumeScale { get; init; } = 1.0m;
    public decimal PitchScale { get; init; } = 0.0m;
    public decimal IntonationScale { get; init; } = 1.0m;
    public bool AllowOverlap { get; init; } = true;
    public int Priority { get; init; }
    public string? CorrelationId { get; init; }
    public JobStatus Status { get; init; } = JobStatus.Queued;
    public DateTimeOffset EnqueuedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string CacheKey { get; init; } = string.Empty;
    public string? WavPath { get; init; }
    public string? ErrorMessage { get; init; }
}

public enum JobStatus
{
    Queued,
    Synthesizing,
    Synthesized,
    Playing,
    Completed,
    Failed,
    Cancelled
}
```

---

## バリデーションルール

| 項目 | ルール | HTTP レスポンス |
|------|--------|----------------|
| text が空 | 拒否 | 400 Bad Request |
| text が 1000 文字超 | 拒否 | 400 Bad Request |
| speaker が負 | 拒否 | 400 Bad Request |
| speedScale が範囲外 | 拒否 | 400 Bad Request |
| キュー満杯 | 拒否 | 503 Service Unavailable |

---

## SpeechRequestReceiver

```csharp
public sealed class SpeechRequestReceiver
{
    private readonly SpeechJobQueue _queue;
    private readonly JobStatusStore _statusStore;
    private readonly IOptions<SynthesisSettings> _synthesisSettings;
    private readonly IOptions<PlaybackSettings> _playbackSettings;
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
        _synthesisSettings = synthesisSettings;
        _playbackSettings = playbackSettings;
        _logger = logger;
    }

    public AcceptResult Accept(SpeakRequest request)
    {
        var job = new SpeechJob
        {
            Text = request.Text,
            Speaker = request.Speaker,
            SpeedScale = request.SpeedScale ?? _synthesisSettings.Value.DefaultSpeedScale,
            VolumeScale = request.VolumeScale ?? 1.0m,
            PitchScale = request.PitchScale ?? 0.0m,
            IntonationScale = request.IntonationScale ?? 1.0m,
            AllowOverlap = request.AllowOverlap ?? _playbackSettings.Value.AllowOverlapDefault,
            Priority = request.Priority,
            CorrelationId = request.CorrelationId,
            CacheKey = ComputeCacheKey(request),
        };

        if (!_queue.TryEnqueue(job))
        {
            _logger.LogWarning("Queue full, rejecting job for text: {TextPreview}",
                request.Text[..Math.Min(20, request.Text.Length)]);
            return AcceptResult.Failure("Queue is full");
        }

        _statusStore.Register(job);
        _logger.LogInformation("Job {JobId} accepted", job.JobId);

        return AcceptResult.Success(job.JobId);
    }

    private static string ComputeCacheKey(SpeakRequest request)
    {
        var raw = $"{request.Text}|{request.Speaker}|{request.SpeedScale}|{request.VolumeScale}|{request.PitchScale}|{request.IntonationScale}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash);
    }
}

public readonly record struct AcceptResult(bool IsSuccess, Guid JobId, string? ErrorMessage)
{
    public static AcceptResult Success(Guid jobId) => new(true, jobId, null);
    public static AcceptResult Failure(string message) => new(false, Guid.Empty, message);
}
```

---

## エラーレスポンスの統一

```csharp
// Minimal API の Results を使ったパターン
Results.BadRequest(new { error = "message" })   // 400
Results.NotFound()                                // 404
Results.Problem("message", statusCode: 503)       // 503
```

RFC 7807 Problem Details を使いたい場合は `Results.Problem()` が自動的に対応する。
