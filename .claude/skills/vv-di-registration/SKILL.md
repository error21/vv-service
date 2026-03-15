---
name: vv-di-registration
description: |
  VoiceSynthPlayer用 DI登録パターン。サービス登録の拡張メソッド構成、
  HttpClientFactory、Options パターン、BackgroundService のスコープ管理。
  .NET 8 対応。
  Triggers: DI, dependency injection, 依存性注入, service registration, サービス登録
invocable: false
tags: [di, dependency-injection, service-registration]
---

# VoiceSynthPlayer DI 登録パターン (.NET 8)

## このスキルの適用場面

- Program.cs のサービス登録構成時
- HttpClientFactory の設定時
- Options パターンによる設定バインド時
- BackgroundService 内でスコープ付きサービスを使う時

---

## Program.cs 構成

```csharp
var builder = WebApplication.CreateBuilder(args);

// サービス登録（拡張メソッドで整理）
builder.Services
    .AddVoiceSynthConfiguration(builder.Configuration)
    .AddVoiceSynthServices()
    .AddVoiceSynthWorkers(builder.Configuration);

var app = builder.Build();

// エンドポイント
app.MapSpeechEndpoints();

app.Run();
```

---

## 拡張メソッド: 設定バインド

```csharp
public static class ServiceCollectionExtensions
{
    /// <summary>appsettings.json の各セクションを Options にバインド</summary>
    public static IServiceCollection AddVoiceSynthConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<EngineSettings>(configuration.GetSection("Engine"));
        services.Configure<SynthesisSettings>(configuration.GetSection("Synthesis"));
        services.Configure<PlaybackSettings>(configuration.GetSection("Playback"));
        services.Configure<QueueSettings>(configuration.GetSection("Queue"));
        services.Configure<CacheSettings>(configuration.GetSection("Cache"));

        return services;
    }

    /// <summary>アプリケーションサービスの登録</summary>
    public static IServiceCollection AddVoiceSynthServices(
        this IServiceCollection services)
    {
        // Singleton: ステートレスまたはスレッドセーフなサービス
        services.AddSingleton<SpeechJobQueue>();
        services.AddSingleton<PlaybackQueue>();
        services.AddSingleton<JobStatusStore>();
        services.AddSingleton<AudioCacheManager>();

        // Transient: 受付処理（リクエストごとに生成）
        services.AddTransient<SpeechRequestReceiver>();

        // HttpClientFactory for VoiceSynthesisClient
        services.AddHttpClient<VoiceSynthesisClient>((sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<EngineSettings>>().Value;
            client.BaseAddress = new Uri(settings.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        });

        // PlaybackManager（NAudio リソース管理のため Singleton）
        services.AddSingleton<PlaybackManager>();

        return services;
    }

    /// <summary>BackgroundService ワーカーの登録</summary>
    public static IServiceCollection AddVoiceSynthWorkers(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var workerCount = configuration.GetValue("Synthesis:WorkerCount", 1);

        for (var i = 0; i < workerCount; i++)
        {
            services.AddHostedService<SynthesisWorker>();
        }

        services.AddHostedService<PlaybackWorker>();

        return services;
    }
}
```

---

## 設定クラス（Options パターン）

```csharp
public sealed class EngineSettings
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:50021";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxRetryCount { get; set; } = 1;
}

public sealed class SynthesisSettings
{
    public int WorkerCount { get; set; } = 1;
    public int DefaultSpeaker { get; set; } = 1;
    public decimal DefaultSpeedScale { get; set; } = 1.5m;
}

public sealed class PlaybackSettings
{
    public bool AllowOverlapDefault { get; set; } = true;
    public int MaxConcurrentPlaybacks { get; set; } = 4;
}

public sealed class QueueSettings
{
    public int MaxQueuedJobs { get; set; } = 100;
}

public sealed class CacheSettings
{
    public string Directory { get; set; } = "cache";
    public bool Enabled { get; set; } = true;
    public int RetentionDays { get; set; } = 7;
}
```

---

## HttpClientFactory の使い方

```csharp
// VoiceSynthesisClient は型付き HttpClient で DI される
public sealed class VoiceSynthesisClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<VoiceSynthesisClient> _logger;

    // HttpClient は HttpClientFactory が管理するのでコンストラクタで受け取るだけ
    public VoiceSynthesisClient(HttpClient httpClient, ILogger<VoiceSynthesisClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }
}
```

### HttpClient のライフタイムルール

| パターン | 推奨度 | 理由 |
|---------|--------|------|
| `AddHttpClient<T>()` | ◎ | ソケット枯渇回避、DNS更新対応 |
| `new HttpClient()` を手動管理 | × | ソケット枯渇リスク |
| `static HttpClient` | △ | DNS更新されない |

---

## BackgroundService 内でのスコープ管理

SynthesisWorker は Singleton (BackgroundService) だが、
将来的にスコープ付きサービスを使う必要がある場合:

```csharp
public sealed class SynthesisWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SynthesisWorker(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // 各ジョブ処理でスコープを作成
        using var scope = _scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IScopedService>();
    }
}
```

**注意**: 現在の設計ではキュー・ステータスストア等すべて Singleton なので
スコープ管理は不要。将来 DB アクセス等を追加する際に必要になる。

---

## ライフタイム一覧

| サービス | ライフタイム | 理由 |
|---------|-------------|------|
| SpeechJobQueue | Singleton | Channel は長期間保持 |
| PlaybackQueue | Singleton | 同上 |
| JobStatusStore | Singleton | 全リクエストから参照 |
| AudioCacheManager | Singleton | ファイルシステム操作、スレッドセーフ |
| VoiceSynthesisClient | Transient* | HttpClientFactory が管理 |
| SpeechRequestReceiver | Transient | リクエストごとの処理 |
| PlaybackManager | Singleton | NAudio デバイス管理 |
| SynthesisWorker | Hosted | BackgroundService |
| PlaybackWorker | Hosted | BackgroundService |

*型付き HttpClient は HttpClientFactory の Transient ライフタイムで管理される

---

## アンチパターン

### Singleton に Scoped を注入

```csharp
// BAD: Singleton が Scoped サービスをキャプチャ
public class JobStatusStore  // Singleton
{
    private readonly DbContext _db;  // Scoped → 古いインスタンスが残る！
}
```

### Program.cs に全部書く

```csharp
// BAD: 100行以上の登録コード
builder.Services.AddSingleton<SpeechJobQueue>();
builder.Services.AddSingleton<PlaybackQueue>();
// ... 延々と続く

// GOOD: 拡張メソッドで整理
builder.Services.AddVoiceSynthServices();
```
