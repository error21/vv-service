---
name: vv-project-setup
description: |
  VoiceSynthPlayer用 .NET 8 プロジェクト構成。ソリューション構成、Directory.Build.props、
  Directory.Packages.props、global.json、appsettings.json のテンプレート。
  Visual Studio 2022 Enterprise + Windows ネイティブビルド。
  Triggers: project setup, プロジェクト構成, solution, ソリューション, 初期構築
invocable: false
tags: [project-structure, dotnet8, setup]
---

# VoiceSynthPlayer プロジェクト構成 (.NET 8)

## このスキルの適用場面

- ソリューション新規作成時
- プロジェクト構成の確認・修正時
- NuGet パッケージバージョン管理時
- ビルド設定の統一時

---

## ファイル構成

```
VoiceSynthPlayer/
├── src/
│   └── VoiceSynthPlayer.Api/
│       ├── VoiceSynthPlayer.Api.csproj
│       ├── Program.cs
│       ├── appsettings.json
│       ├── appsettings.Development.json
│       ├── Models/
│       │   ├── SpeechJob.cs
│       │   ├── SpeakRequest.cs
│       │   ├── JobStatusResponse.cs
│       │   └── QueueStatsResponse.cs
│       ├── Services/
│       │   ├── SpeechRequestReceiver.cs
│       │   ├── SpeechJobQueue.cs
│       │   ├── SynthesisWorker.cs
│       │   ├── VoiceSynthesisClient.cs
│       │   ├── AudioCacheManager.cs
│       │   ├── PlaybackQueue.cs
│       │   ├── PlaybackManager.cs
│       │   └── JobStatusStore.cs
│       └── Configuration/
│           ├── AppSettings.cs
│           └── ServiceCollectionExtensions.cs
├── tests/
│   └── VoiceSynthPlayer.Tests/
│       └── VoiceSynthPlayer.Tests.csproj
├── cache/                    ← .gitignore 対象
├── logs/                     ← .gitignore 対象
├── doc/
│   └── voice_synth_queue_player_spec_csharp.md
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── NuGet.Config
├── VoiceSynthPlayer.sln      ← VS 2022 用
└── .gitignore
```

---

## global.json

```json
{
  "sdk": {
    "version": "8.0.400",
    "rollForward": "latestFeature"
  }
}
```

---

## Directory.Build.props

```xml
<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <NoWarn>$(NoWarn);CS1591</NoWarn>
  </PropertyGroup>

  <PropertyGroup>
    <VersionPrefix>0.1.0</VersionPrefix>
  </PropertyGroup>
</Project>
```

---

## Directory.Packages.props

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>

  <!-- Application Dependencies -->
  <ItemGroup Label="App Dependencies">
    <PackageVersion Include="NAudio" Version="2.2.1" />
    <PackageVersion Include="Microsoft.Extensions.Http" Version="8.0.1" />
  </ItemGroup>

  <!-- Test Dependencies -->
  <ItemGroup Label="Test Dependencies">
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.12.0" />
    <PackageVersion Include="FluentAssertions" Version="7.0.0" />
  </ItemGroup>
</Project>
```

---

## VoiceSynthPlayer.Api.csproj

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <RootNamespace>VoiceSynthPlayer</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="NAudio" />
    <PackageReference Include="Microsoft.Extensions.Http" />
  </ItemGroup>
</Project>
```

---

## appsettings.json テンプレート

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
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  }
}
```

---

## .gitignore 追加項目

```gitignore
# VoiceSynthPlayer specific
cache/
logs/
*.wav
```

---

## Windows ネイティブ開発の注意点

### WSL から Windows パスへのアクセス

```bash
# WSL 上で dotnet コマンドを実行する場合
# Windows 側の dotnet を使用すること
/mnt/c/Program\ Files/dotnet/dotnet.exe build
```

### VS 2022 でのソリューション操作

- `.sln` 形式を使用（VS 2022 は `.slnx` を 17.13 以降でサポート）
- ソリューションは VS 2022 の「ファイル > 開く」から直接開く
- WSL 上のパスは `\\wsl$\Ubuntu\...` でアクセス可能だが、パフォーマンス上 Windows ドライブ (`D:\sound\vv-service`) で作業推奨

### ビルドとデバッグ

- **ビルド**: VS 2022 の通常ビルド (Ctrl+Shift+B) または `dotnet build`
- **デバッグ**: F5 でデバッグ実行、ASP.NET Core のホットリロード対応
- **NAudio**: Windows ネイティブ API を使用するため、WSL 上では動作しない点に注意
