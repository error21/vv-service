# VoiceSynthPlayer

Windows 11 上で動作するローカル音声合成キューイング再生サービス。

音声合成エンジン（[VOICEVOX](https://voicevox.hiroshiba.jp/) 等）の HTTP API に対する同時要求集中を吸収し、安定的に再生します。

## 特徴

- **即時受付** — 発話要求を受け付けて即座に応答。合成完了を待たない
- **優先度付きキュー** — 高優先度のジョブを先に処理
- **キャッシュ再利用** — 同一パラメータの発話は wav を再利用（SHA256 ハッシュキー）
- **重畳再生** — 複数音声の並行再生に対応（同時再生数上限あり）
- **ジョブキャンセル** — キュー内のジョブを取り消し可能
- **自動キャッシュ清掃** — 期限切れ wav を定期削除

## アーキテクチャ

受付・合成・再生を 3 段に分離し、合成エンジンをボトルネックとして扱います。

```
呼び出し元
  ↓ POST /speak
受付 (SpeechRequestReceiver)  ← バリデーション + 即時応答
  ↓
合成キュー (SpeechJobQueue)   ← SortedSet 優先度キュー
  ↓
合成ワーカー (SynthesisWorker) ← BackgroundService × N
  ├─ キャッシュ HIT → 再生キューへ
  └─ キャッシュ MISS → VOICEVOX Engine → wav 保存 → 再生キューへ
        ↓
再生キュー (PlaybackQueue)
  ↓
再生 (PlaybackManager)        ← NAudio / SemaphoreSlim 重畳制御
  ↓
音声出力
```

### ジョブ状態遷移

```
Queued → Synthesizing → Synthesized → Playing → Completed
                                              → Failed
Queued → Cancelled
```

## 技術スタック

| 項目 | 技術 |
|------|------|
| ランタイム | .NET 8 |
| API | ASP.NET Core Minimal API |
| キュー | `SortedSet<T>` + `SemaphoreSlim` (優先度付き) |
| ワーカー | `BackgroundService` |
| HTTP クライアント | `HttpClientFactory` |
| 音声再生 | [NAudio](https://github.com/naudio/NAudio) |
| JSON | System.Text.Json (Source Generator) |
| テスト | xUnit + WebApplicationFactory |

## 前提条件

- Windows 11
- .NET 8 SDK 以上
- [VOICEVOX Engine](https://github.com/VOICEVOX/voicevox_engine) が `http://127.0.0.1:50021` で起動済み

## セットアップ

```bash
git clone https://github.com/error21/vv-service.git
cd vv-service
dotnet build
```

## 起動

```bash
# 1. VOICEVOX Engine を起動
#    (例: D:\sound\windows-nvidia\run.exe)

# 2. サービスを起動
dotnet run --project src/VoiceSynthPlayer.Api
```

既定で `http://localhost:5000` で待ち受けます。

## API

### POST /speak — 発話要求

```bash
curl -X POST http://localhost:5000/speak \
  -H "Content-Type: application/json" \
  -d '{
    "text": "こんにちは",
    "speaker": 1,
    "speedScale": 1.5,
    "priority": 0
  }'
```

```json
{ "jobId": "4f4f9459-...", "status": "Queued" }
```

| パラメータ | 型 | 必須 | 既定値 | 説明 |
|-----------|------|:---:|-------|------|
| text | string | ○ | — | 読み上げ文字列（最大 1000 文字） |
| speaker | int | — | 1 | 話者 ID（0 以上） |
| speedScale | decimal | — | 1.5 | 速度倍率（0.5〜2.0） |
| volumeScale | decimal | — | 1.0 | 音量倍率（0.0〜2.0） |
| pitchScale | decimal | — | 0.0 | 音高（-0.15〜0.15） |
| intonationScale | decimal | — | 1.0 | 抑揚倍率（0.0〜2.0） |
| allowOverlap | bool | — | true | 重畳再生を許可 |
| priority | int | — | 0 | 優先度（大きいほど優先） |
| correlationId | string | — | null | 呼び出し元追跡用 ID |

### GET /jobs/{jobId} — ジョブ状態照会

```bash
curl http://localhost:5000/jobs/4f4f9459-...
```

```json
{ "jobId": "4f4f9459-...", "status": "Completed", "wavPath": "cache/7f/7f1a...wav" }
```

### POST /jobs/{jobId}/cancel — ジョブキャンセル

```bash
curl -X POST http://localhost:5000/jobs/4f4f9459-.../cancel
```

- `200 OK` — キャンセル成功
- `404 Not Found` — ジョブが存在しない
- `409 Conflict` — 処理中または完了済み

### GET /stats — キュー統計

```bash
curl http://localhost:5000/stats
```

```json
{
  "queuedCount": 3,
  "synthesizingCount": 1,
  "playingCount": 2,
  "cacheHitRate": 0.37,
  "activePlaybackCount": 2,
  "maxConcurrentPlaybacks": 4
}
```

## 設定

`appsettings.json` で各種パラメータを調整できます。

```json
{
  "Engine": {
    "BaseUrl": "http://127.0.0.1:50021",
    "TimeoutSeconds": 30,
    "MaxRetryCount": 1
  },
  "Synthesis": { "WorkerCount": 1 },
  "Playback": { "MaxConcurrentPlaybacks": 4 },
  "Queue": { "MaxQueuedJobs": 100 },
  "Cache": { "RetentionDays": 7, "CleanupIntervalMinutes": 60 }
}
```

## テスト

```bash
dotnet test
```

27 件のテスト（ユニットテスト + 結合テスト）が含まれています。

## ライセンス

[MIT License](LICENSE)

## 謝辞

このプロジェクトは以下のソフトウェアを利用しています。制作者の皆さまに感謝いたします。

- **[VOICEVOX](https://voicevox.hiroshiba.jp/)** / **[VOICEVOX Engine](https://github.com/VOICEVOX/voicevox_engine)** — ヒホ ([@Hiroshiba](https://github.com/Hiroshiba)) 氏による無料の音声合成ソフトウェア。本プロジェクトは VOICEVOX Engine の HTTP API を利用しています
- **[NAudio](https://github.com/naudio/NAudio)** — Mark Heath ([@markheath](https://github.com/markheath)) 氏による .NET 向けオーディオライブラリ (MIT License)
- **[xUnit.net](https://github.com/xunit/xunit)** — .NET 向けテスティングフレームワーク (Apache 2.0)
- **[ASP.NET Core](https://github.com/dotnet/aspnetcore)** — Microsoft による Web フレームワーク (MIT License)
