# C# 仕様書: ローカル音声合成キューイング再生サービス

## 1. 文書の目的

本書は、Windows 11 上でローカル音声合成エンジンを利用し、複数の発話要求を受け付けて `.wav` を生成し、順次または重畳で再生する C# 製サービスの仕様を定義する。

本システムの主目的は、音声再生そのものよりも、**音声合成エンジンの入口が同時要求に弱い**という制約を吸収し、呼び出し元から見た応答性と運用安定性を確保することである。

---

## 2. 背景

現状の単発スクリプトでは、1 件の発話要求ごとに以下を直列実行している。

1. テキストを作成
2. `/audio_query` 呼び出し
3. `speedScale` 等の編集
4. `/synthesis` 呼び出し
5. `.wav` 保存
6. 再生

この方式では、複数要求が短時間に到着した場合、合成 API 呼び出しが集中し、入口で詰まりやすい。
そのため、本システムでは以下の分離を行う。

- **受付**: 即時応答
- **合成**: 少数ワーカーで直列または低並列処理
- **再生**: 合成完了後に別管理

---

## 3. スコープ

### 3.1 対象

- Windows 11 上で動作するローカル常駐アプリケーションまたはサービス
- ローカル HTTP API の音声合成エンジンを利用した `.wav` 生成
- 生成済み `.wav` の再生
- 発話要求のキューイング
- 同一内容のキャッシュ再利用

### 3.2 対象外

- クラウド音声合成
- 分散処理
- 複数端末への配信
- GUI の詳細デザイン
- 高度な音声編集機能
- 音声認識

---

## 4. 想定環境

| 項目 | 内容 |
|---|---|
| OS | Windows 11 |
| 実装言語 | C# |
| 想定ランタイム | .NET 8 以上 |
| 音声合成エンジン | ローカル HTTP API 対応エンジン |
| 合成 API 既定URL | `http://127.0.0.1:50021` |
| 音声再生 | NAudio 利用想定 |
| 文字コード | UTF-8 |

---

## 5. 設計方針

### 5.1 基本方針

本システムは、**合成処理をボトルネック**として扱う。
再生性能を先に詰めるのではなく、まず入口集中を避けるための構成を採用する。

### 5.2 採用方針

- 発話要求は即時にキューへ投入する
- 合成ワーカー数は少数に制限する
- 再生は合成処理と独立させる
- 同一パラメータの発話はキャッシュ再利用する
- 重畳再生の可否を設定で切り替える
- 実装初期は可読性と保守性を優先する

### 5.3 非採用方針

- 呼び出し元から直接 `/audio_query` と `/synthesis` を毎回同期実行する構成
- PowerShell スクリプトを中心に複雑な再試行・並列制御を積み増す構成
- 初期段階から過度な排他制御や複数エンジン分散を行う構成

---

## 6. システム概要

### 6.1 全体構成

```mermaid
flowchart TD
    A["【1】呼び出し元"] --> B["【2】受付API / Speak要求"]
    B --> C["【3】SpeechJob Queue"]
    C --> D["【4】Synthesis Worker"]
    D --> E["【5】Audio Query 呼び出し"]
    E --> F["【6】Query 調整"]
    F --> G["【7】Synthesis 呼び出し"]
    G --> H["【8】WAV生成 / キャッシュ保存"]
    H --> I["【9】Playback Queue"]
    I --> J["【10】Playback Manager"]
    J --> K["【11】音声出力"]
```

### 6.2 処理分離の要点

- 受付処理は軽く保つ
- 合成処理はワーカーで制御する
- 再生は別キューまたは別管理で行う
- 失敗しても他要求への影響を局所化する

---

## 7. 機能要件

### 7.1 発話要求受付

システムは、外部からの発話要求を受け付け、内部キューへ登録できなければならない。

#### 入力項目

| 項目 | 型 | 必須 | 内容 |
|---|---|---:|---|
| text | string | ○ | 読み上げ対象文字列 |
| speaker | int | ○ | 話者ID |
| speedScale | decimal | - | 再生速度倍率 |
| volumeScale | decimal | - | 音量倍率 |
| pitchScale | decimal | - | 音高倍率 |
| intonationScale | decimal | - | 抑揚倍率 |
| allowOverlap | bool | - | 他音声との重畳可否 |
| priority | int | - | 優先度 |
| correlationId | string | - | 呼び出し元追跡用ID |

#### 受付結果

- 正常時はジョブIDを返却する
- 異常時はエラー内容を返却する
- 受付成功時点では、再生完了は保証しない

### 7.2 ジョブキュー管理

システムは、受付済みジョブを内部キューで管理し、先入れ先出しを基本としつつ、必要に応じて優先度制御を行えるものとする。

### 7.3 音声合成実行

システムは、キューから取得したジョブについて、音声合成エンジンに対して以下の順で呼び出しを行う。

1. `/audio_query`
2. 必要パラメータ編集
3. `/synthesis`

### 7.4 キャッシュ利用

システムは、同一条件の発話要求に対して生成済み `.wav` を再利用できるものとする。

キャッシュキーは以下を基本構成とする。

- text
- speaker
- speedScale
- volumeScale
- pitchScale
- intonationScale

### 7.5 音声再生

システムは、生成済み `.wav` を再生できなければならない。

再生モードは以下をサポートする。

- **逐次再生モード**: 1 件ずつ順番に再生
- **重畳再生モード**: 複数音声を並行再生

### 7.6 状態管理

システムは、各ジョブの状態を保持する。

#### ジョブ状態

- Queued
- Synthesizing
- Synthesized
- Playing
- Completed
- Failed
- Cancelled

### 7.7 ログ出力

システムは、以下のイベントをログ出力する。

- ジョブ受付
- 合成開始
- 合成完了
- 再生開始
- 再生完了
- エラー発生
- キャッシュヒット
- キャッシュミス

---

## 8. 非機能要件

### 8.1 応答性

- 受付 API は、合成完了を待たず速やかに応答すること
- 呼び出し元は、音声合成処理時間の影響を直接受けにくいこと

### 8.2 安定性

- 合成失敗時に他ジョブの処理継続を妨げないこと
- 再生失敗時もプロセス全体が停止しないこと

### 8.3 保守性

- 受付、合成、再生、キャッシュを別責務として分離すること
- 実装クラスは単一責務を意識すること

### 8.4 拡張性

- 将来的に音声合成エンジン差し替えが可能な構成とすること
- 将来的に複数ワーカー数調整が容易な構成とすること

---

## 9. コンポーネント仕様

### 9.1 `SpeechRequestReceiver`

#### 役割

- 外部からの発話要求受付
- 入力値バリデーション
- `SpeechJob` 生成
- ジョブキュー投入

#### 主な責務

- 空文字拒否
- 長文制限
- 既定値補完
- 受付レスポンス返却

### 9.2 `SpeechJobQueue`

#### 役割

- 発話要求の待機列管理

#### 主な責務

- enqueue / dequeue
- 件数把握
- 優先度付き取り出し対応
- シャットダウン時の停止制御

### 9.3 `SynthesisWorker`

#### 役割

- キューからジョブを取得し合成実行

#### 主な責務

- キャッシュ照会
- エンジン API 呼び出し
- query パラメータ編集
- wav 保存
- 次段キュー引き渡し

### 9.4 `VoiceSynthesisClient`

#### 役割

- ローカル音声合成エンジン HTTP API 通信

#### 主な責務

- `/audio_query` 呼び出し
- `/synthesis` 呼び出し
- タイムアウト制御
- HTTP エラーハンドリング

### 9.5 `AudioCacheManager`

#### 役割

- 生成済み wav の保存と再利用

#### 主な責務

- キャッシュキー計算
- ファイル存在確認
- 保存期限管理
- キャッシュ削除

### 9.6 `PlaybackQueue`

#### 役割

- 再生待ち音声の管理

### 9.7 `PlaybackManager`

#### 役割

- `.wav` 再生制御

#### 主な責務

- 順次再生
- 重畳再生
- 再生完了通知
- 再生失敗時の処理

---

## 10. クラス設計案

```text
SpeechJob
SpeechRequestReceiver
SpeechJobQueue
SynthesisWorker
VoiceSynthesisClient
AudioCacheManager
PlaybackQueue
PlaybackManager
PlaybackSession
AppSettings
JobStatusStore
```

### 10.1 `SpeechJob`

| プロパティ | 型 | 内容 |
|---|---|---|
| JobId | Guid | ジョブ識別子 |
| Text | string | 読み上げ文字列 |
| Speaker | int | 話者ID |
| SpeedScale | decimal | 速度倍率 |
| VolumeScale | decimal | 音量倍率 |
| PitchScale | decimal | 音高倍率 |
| IntonationScale | decimal | 抑揚倍率 |
| AllowOverlap | bool | 重畳可否 |
| Priority | int | 優先度 |
| CorrelationId | string? | 追跡ID |
| Status | JobStatus | 状態 |
| EnqueuedAt | DateTimeOffset | 受付時刻 |
| StartedAt | DateTimeOffset? | 合成開始時刻 |
| CompletedAt | DateTimeOffset? | 完了時刻 |
| CacheKey | string | キャッシュキー |
| WavPath | string? | 生成ファイルパス |
| ErrorMessage | string? | エラー内容 |

---

## 11. API 仕様案

### 11.1 発話要求受付 API

#### エンドポイント

`POST /speak`

#### リクエスト例

```json
{
  "text": "こんにちは、音声合成の世界へようこそ",
  "speaker": 1,
  "speedScale": 1.5,
  "volumeScale": 1.0,
  "pitchScale": 0.0,
  "intonationScale": 1.0,
  "allowOverlap": true,
  "priority": 0,
  "correlationId": "req-20260315-0001"
}
```

#### レスポンス例

```json
{
  "jobId": "4f4f9459-8618-4c72-b79f-2144721e0db4",
  "status": "Queued"
}
```

### 11.2 ジョブ状態照会 API

#### エンドポイント

`GET /jobs/{jobId}`

#### レスポンス例

```json
{
  "jobId": "4f4f9459-8618-4c72-b79f-2144721e0db4",
  "status": "Playing",
  "wavPath": "cache\\e4a1...\\audio.wav",
  "errorMessage": null
}
```

### 11.3 キュー統計照会 API

#### エンドポイント

`GET /stats`

#### レスポンス例

```json
{
  "queuedCount": 3,
  "synthesizingCount": 1,
  "playingCount": 2,
  "cacheHitRate": 0.37
}
```

---

## 12. 外部エンジン連携仕様

### 12.1 `/audio_query`

- メソッド: `POST`
- クエリ: `speaker`, `text`
- 戻り値: query JSON

### 12.2 query 編集

編集対象の例:

- `speedScale`
- `volumeScale`
- `pitchScale`
- `intonationScale`

### 12.3 `/synthesis`

- メソッド: `POST`
- クエリ: `speaker`
- ボディ: query JSON
- 戻り値: wav バイナリ

### 12.4 通信要件

- `HttpClient` は使い回すこと
- タイムアウトを設定すること
- 一時的失敗時の再試行回数は少数に限定すること
- HTTP ステータス異常時はジョブ失敗とすること

---

## 13. キュー制御仕様

### 13.1 合成ワーカー数

初期値は **1** とする。

理由は以下の通り。

- 合成エンジン入口が詰まりやすい
- 過剰並列は逆効果の可能性が高い
- まずは安定性優先

必要に応じて設定で `2` まで拡張可能とするが、初期実装では `1` を推奨する。

### 13.2 再生キュー制御

#### 重畳再生無効時

- `PlaybackQueue` を FIFO とし、1 件ずつ再生する

#### 重畳再生有効時

- 合成完了後に即再生開始可能
- 再生インスタンス数の上限を設定可能とする

### 13.3 キューあふれ対策

以下のいずれかを選択可能とする。

- 最大件数超過で受付拒否
- 最大件数超過で低優先度ジョブ破棄
- 最大件数超過でも待機させる

初期実装では **最大件数超過で受付拒否** を推奨する。

---

## 14. キャッシュ仕様

### 14.1 保存方針

- 生成した wav をキャッシュディレクトリへ保存する
- ファイル名はキャッシュキーを利用する

### 14.2 キャッシュキー

以下を連結し、ハッシュ化して求める。

- text
- speaker
- speedScale
- volumeScale
- pitchScale
- intonationScale

### 14.3 保存先例

```text
cache/
  7F/
    7F1A0B1F4E....wav
```

### 14.4 期限管理

- 最終アクセス日時を保持する
- 起動時または定期的に期限切れキャッシュを削除する

---

## 15. 再生仕様

### 15.1 採用方針

再生は NAudio により実装する。
初期実装では、**生成済み wav をファイル再生する構成**を採用する。

### 15.2 理由

- 初期実装が単純
- 障害切り分けがしやすい
- キャッシュと相性が良い

### 15.3 将来拡張

必要に応じて、メモリストリーム再生へ拡張可能とする。

### 15.4 重畳再生

- `allowOverlap = true` の場合は別再生セッションを開始可能
- 同時再生数には上限値を設ける

### 15.5 再生完了検知

- 再生完了イベントでジョブ状態を `Completed` に更新する
- 再生失敗時は `Failed` に更新する

---

## 16. エラー処理仕様

### 16.1 入力エラー

| 条件 | 対応 |
|---|---|
| text が空 | 受付拒否 |
| text が長すぎる | 受付拒否 |
| speaker が不正 | 受付拒否 |
| speedScale が範囲外 | 受付拒否 |

### 16.2 合成エラー

| 条件 | 対応 |
|---|---|
| `/audio_query` 失敗 | ジョブ失敗 |
| `/synthesis` 失敗 | ジョブ失敗 |
| HTTP タイムアウト | ジョブ失敗または再試行 |
| 不正 JSON | ジョブ失敗 |

### 16.3 再生エラー

| 条件 | 対応 |
|---|---|
| wav 読み込み失敗 | ジョブ失敗 |
| 出力デバイスエラー | ジョブ失敗 |
| 再生中例外 | ログ出力して失敗扱い |

---

## 17. 設定ファイル仕様

### 17.1 例

```json
{
  "Engine": {
    "BaseUrl": "http://127.0.0.1:50021",
    "TimeoutSeconds": 30,
    "MaxRetryCount": 1
  },
  "Synthesis": {
    "WorkerCount": 1,
    "DefaultSpeaker": 1,
    "DefaultSpeedScale": 1.5
  },
  "Playback": {
    "AllowOverlapDefault": true,
    "MaxConcurrentPlaybacks": 4
  },
  "Queue": {
    "MaxQueuedJobs": 100
  },
  "Cache": {
    "Directory": "cache",
    "Enabled": true,
    "RetentionDays": 7
  },
  "Logging": {
    "Directory": "logs",
    "Level": "Information"
  }
}
```

---

## 18. シーケンス仕様

### 18.1 キャッシュヒット時

```mermaid
sequenceDiagram
    participant C as 呼び出し元
    participant R as 受付
    participant Q as JobQueue
    participant W as Worker
    participant CA as Cache
    participant P as Playback

    C->>R: 発話要求
    R->>Q: ジョブ登録
    R-->>C: Queued 応答
    W->>Q: ジョブ取得
    W->>CA: キャッシュ照会
    CA-->>W: HIT
    W->>P: 再生依頼
    P-->>W: 再生開始
```

### 18.2 キャッシュミス時

```mermaid
sequenceDiagram
    participant C as 呼び出し元
    participant R as 受付
    participant Q as JobQueue
    participant W as Worker
    participant V as SynthesisEngine
    participant CA as Cache
    participant P as Playback

    C->>R: 発話要求
    R->>Q: ジョブ登録
    R-->>C: Queued 応答
    W->>Q: ジョブ取得
    W->>CA: キャッシュ照会
    CA-->>W: MISS
    W->>V: /audio_query
    V-->>W: query JSON
    W->>W: speedScale 等編集
    W->>V: /synthesis
    V-->>W: wav
    W->>CA: wav 保存
    W->>P: 再生依頼
    P-->>W: 再生開始
```

---

## 19. 状態遷移

```mermaid
stateDiagram-v2
    [*] --> Queued
    Queued --> Synthesizing
    Synthesizing --> Synthesized
    Synthesized --> Playing
    Playing --> Completed
    Queued --> Cancelled
    Synthesizing --> Failed
    Synthesized --> Failed
    Playing --> Failed
```

---

## 20. 実装上の推奨事項

### 20.1 推奨技術

- Web API: ASP.NET Core Minimal API または Controller API
- バックグラウンド処理: `BackgroundService`
- キュー: `Channel<T>` または `ConcurrentQueue<T>`
- HTTP: `HttpClientFactory`
- JSON: `System.Text.Json`
- 再生: NAudio
- ログ: `Microsoft.Extensions.Logging`

### 20.2 推奨理由

- .NET 標準機能でまとまりやすい
- Windows 常駐プロセスとの相性が良い
- 将来サービス化しやすい

---

## 21. 初期実装方針

### 21.1 第1段階

- `POST /speak` 実装
- キュー投入
- ワーカー 1 本
- キャッシュ保存
- wav ファイル再生
- 状態照会 API 実装

### 21.2 第2段階

- 優先度制御
- キャンセル機能
- キャッシュ清掃
- 重畳数上限制御

### 21.3 第3段階

- サービス常駐化
- GUI またはトレイ常駐
- 複数エンジン切替

---

## 22. 受入条件

以下を満たした場合、本仕様の初期実装として受け入れ可能とする。

1. 発話要求を受け付けてキュー投入できること
2. 複数要求を投入しても合成処理が破綻しないこと
3. ワーカー数 1 で安定動作すること
4. 同一条件要求でキャッシュヒットすること
5. `.wav` を再生できること
6. 重畳再生の有効・無効を切り替えられること
7. ジョブ状態を照会できること
8. 異常時にログへ記録されること

---

## 23. 補足

本システムの本質は、音声再生ライブラリの選定よりも、**音声合成要求を即時受付し、少数ワーカーで安定的にさばく制御構造**にある。

したがって、初期段階では過度な最適化よりも、以下の順で優先する。

1. 受付と合成の分離
2. キューによる平準化
3. キャッシュ再利用
4. 再生モード切替
5. 監視と障害切り分け

---

## 24. ファイル構成例

```text
src/
  VoiceSynthPlayer.Api/
    Program.cs
    appsettings.json
    Controllers/
    Services/
      SpeechRequestReceiver.cs
      SpeechJobQueue.cs
      SynthesisWorker.cs
      VoiceSynthesisClient.cs
      AudioCacheManager.cs
      PlaybackManager.cs
    Models/
      SpeechJob.cs
      SpeakRequest.cs
      JobStatusResponse.cs
cache/
logs/
```

---

## 25. 実装メモ

- 初期実装では wav を一時ファイルとして扱う
- まずは安定動作を優先し、メモリ再生最適化は後段とする
- ワーカー数を増やす前に、エンジン側の実測を取る
- 再生順と重畳可否は業務要件で分ける
- 長文分割読み上げが必要な場合は別機能として切り出す
