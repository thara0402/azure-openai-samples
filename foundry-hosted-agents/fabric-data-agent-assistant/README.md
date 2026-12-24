# Fabric Data Agent を使用する Hosted Agent

このサンプルは、公開済みの Fabric Data Agent を Microsoft Foundry の **Fabric IQ（プレビュー）** と
**Toolbox** 経由で利用する .NET Hosted Agent です。ハンズオンで作成済みの Data Agent を前提とします。

```text
利用者
  -> Foundry Responses API
  -> Hosted Agent
  -> Foundry Toolbox
  -> Fabric IQ (Fabric Data Agent MCP)
  -> 公開済み Fabric Data Agent
  -> セマンティックモデル / Lakehouse
```

## 構成

| パス | 説明 |
|---|---|
| `setup-toolbox/` | Fabric IQ 接続を参照する Toolbox バージョンを作成 |
| `src/` | Toolbox を読み込む Hosted Agent |
| `src/local.http` | ローカルの準備状態と Data Agent 質問の確認 |
| `tests/` | 環境変数と設定検証 |
| `azure.yaml` | Foundry へのコードデプロイ設定 |

## 前提

- ハンズオンで作成し、Fabric 上で公開済みの Data Agent
- 有料 F2 以上、または Fabric が有効な Power BI Premium P1 以上の容量
- Foundry プロジェクトとデプロイ済みチャットモデル
- .NET 10 SDK、Azure CLI、Azure Developer CLI (`azd`)
- Foundry プロジェクトへの接続作成権限と、Fabric の利用者権限
- 利用者は Data Agent と元データへの権限を持つこと

Fabric IQ はプレビューです。実行には Fabric の容量・ライセンスやテナント設定が必要な場合があります。
利用者ごとの権限を維持するには、接続に Microsoft Entra の利用者委任を設定します。

## 1. 必要な値を確認

Fabric で公開済み Data Agent を開き、次を確認します。

- `FABRIC_WORKSPACE_ID`
- `FABRIC_DATA_AGENT_ID`
- OneLake Catalog またはエンドポイント探索で取得した Data Agent MCP URL
- MCP URL の認証 audience

通常の公開済み Data Agent の既存 MCP パターンは次の形式です。

```text
https://api.fabric.microsoft.com/v1/mcp/workspaces/<workspace-id>/dataagents/<data-agent-id>/agent
```

ワークスペースのネットワーク構成や OneLake の探索結果により URL は異なることがあります。
このハンズオンで確認した Data Agent の MCP URL と Audience は次です。

```text
MCP URL:
https://api.fabric.microsoft.com/v1/mcp/workspaces/c1a30104-2fb5-4d1d-a2de-267e958b43f1/dataagents/0544b7db-57d0-4449-9ae6-7f5bfff87988/agent

Audience:
https://analysis.windows.net/powerbi/api
```

委任スコープを明示する場合は、次を使用します。

```text
https://analysis.windows.net/powerbi/api/DataAgent.Execute.All
```

Workspace-level private link を使用している場合は、`api.fabric.microsoft.com`ではなく
OneLake endpoint discovery または Foundry の接続画面が返す workspace 固有の host を使用します。

## 2. Microsoft Entra の利用者委任接続を作成

次の例では、接続名を `fabric-data-agent-read` とします。

```powershell
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:FABRIC_IQ_CONNECTION_NAME = "fabric-data-agent-read"
$env:FABRIC_IQ_SERVER_URL = "<endpoint-discoveryで取得した完全なData-Agent-MCP-URL>"
$env:FABRIC_IQ_AUDIENCE = "https://analysis.windows.net/powerbi/api"

azd ai connection create $env:FABRIC_IQ_CONNECTION_NAME `
  --kind remote-tool `
  --target $env:FABRIC_IQ_SERVER_URL `
  --auth-type user-entra-token `
  --audience $env:FABRIC_IQ_AUDIENCE `
  --project-endpoint $env:FOUNDRY_PROJECT_ENDPOINT
```

`UserEntraToken` は、Agent リクエストを呼び出した利用者の Microsoft Entra コンテキストを
Fabric に引き継ぐ構成です。利用者ごとに、Data Agent と元データへの権限が必要です。

利用者委任の代わりに共有サービス IDを使う構成は、このサンプルの推奨ではありません。
それを使う場合、利用者ごとの RLS/CLS を維持できない可能性があります。

接続作成後、Foundry ポータルで接続名、ターゲット、認証種別を確認します。

## 3. Toolbox を作成

```powershell
$env:TOOLBOX_NAME = "fabric-data-agent-tools"
$env:FABRIC_IQ_SERVER_LABEL = "fabric-data-agent"
az login
dotnet run --project .\setup-toolbox\FabricDataAgentSetupToolbox.csproj
```

このコマンドは、新しい Toolbox バージョンを作成します。

- 最初のバージョンは既定バージョンになります
- 既存の Toolbox 名に再実行した場合、新しいバージョンは既定にならないことがあります
- 更新後は Foundry ポータルで動作確認し、必要なら既定バージョンへ昇格します

接続名と Toolbox 名は共有リソース名と分け、専用名を使用してください。

## 4. ローカルで実行

```powershell
$env:AZURE_TOKEN_CREDENTIALS = "dev"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<model-deployment-name>"
$env:ASPNETCORE_URLS = "http://localhost:8088"
dotnet run --project .\src\FabricDataAgentAssistant.csproj
```

`src/local.http` を VS Code の REST Client で開きます。まず `/readiness` を確認し、
次にハンズオンの代表質問を送ります。

```text
東京本社の2026年4月1日の平均CPU使用率とバックアップ実行件数は？
```

このサンプルでは、回答だけでなく実行ログまたはトレースで Fabric IQ / Data Agent のツール呼び出しを確認します。
ローカルテストは開発者の接続と権限を使うため、デプロイ済み Agent の利用者委任を保証しません。

ローカル HTTP エンドポイントは認証なしで起動します。信頼できないネットワークに公開しないでください。

## 5. Foundry にデプロイ

このサンプルのフォルダーから実行します。同じ PowerShell セッションで手順 3・4 に設定した
`TOOLBOX_NAME` と `AZURE_AI_MODEL_DEPLOYMENT_NAME` を再利用します。別のセッションを使用する場合は、
先にそれぞれ設定してください。

デプロイにはプロジェクトの**エンドポイントではなく Azure リソース ID** が必要です。
Foundry ポータルなどで手順 2 の `FOUNDRY_PROJECT_ENDPOINT` と同じプロジェクトの ID を確認し、
次の環境変数に設定します。

```powershell
$env:AZURE_AI_PROJECT_ID = "<existing-foundry-project-resource-id>"
```

空の一時フォルダーで初期化します。`azure.yaml` の絶対パスは移動前に取得します。
既存のフォルダーがある場合は上書きせず、別の作業パスを指定してください。

```powershell
$manifest = (Resolve-Path .\azure.yaml -ErrorAction Stop).Path
azd extension install microsoft.foundry
azd auth login

$work = Join-Path $env:TEMP "fabric-data-agent-work"
New-Item -ItemType Directory -Path $work -ErrorAction Stop
Set-Location $work -ErrorAction Stop

azd ai agent init -m $manifest `
  -p $env:AZURE_AI_PROJECT_ID `
  -d $env:AZURE_AI_MODEL_DEPLOYMENT_NAME `
  --deploy-mode code

Set-Location .\fabric-data-agent-assistant -ErrorAction Stop
azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME $env:AZURE_AI_MODEL_DEPLOYMENT_NAME
azd env set TOOLBOX_NAME $env:TOOLBOX_NAME

azd provision
azd deploy
```

デプロイ後、Foundry ポータルで次を確認します。

1. Hosted Agent のランタイム ID が Foundry プロジェクトと Toolbox にアクセスできる
2. 利用者が Foundry Agent を呼び出せる
3. 利用者が Data Agent と元データにアクセスできる
4. Data Agent を使用した結果とツール呼び出しをトレースで確認できる

権限が異なる２人でテストし、片方だけがデータを取得できる場合は RLS/CLS を含めて
利用者委任が正しく動作しています。

## テスト

```powershell
dotnet test .\tests\FabricDataAgentAssistant.Tests.csproj
```

## クリーンアップ

不要になった場合は、まず Foundry からこのサンプル専用の Hosted Agent、Toolbox バージョン、
Fabric IQ 接続を削除します。共有リソースを削除しないでください。

## 参考資料

- [Fabric Data Agent の共有と公開](https://learn.microsoft.com/fabric/data-science/data-agent-sharing)
- [Fabric IQ の接続方法](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/fabric-iq)
- [Hosted Agent で Toolbox を使用](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/use-toolbox-hosted-agent)
- [Toolbox の認証](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/tool-authentication)
