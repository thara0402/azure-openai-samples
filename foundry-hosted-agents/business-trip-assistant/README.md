# 第1回: 出張計画アシスタント

Microsoft Foundry Hosted Agent の入門用サンプルです。出発地、目的地、日程、予算などを日本語で入力すると、簡単な出張計画を提案します。交通費・宿泊費はモデルが作る**架空の概算**で、実際の価格、空席、時刻は確認しません。予約機能もありません。回答や計算の正確性は保証されないため、実際の手配には使用しないでください。

## 構成

```text
クライアント
  └─ Responses API → Agent Framework の Responses ホスト
                       └─ 出張計画エージェント → Foundry のモデル
```

| ファイル | 内容 |
|---|---|
| `src/Program.cs` | エージェントの指示と Responses ホスト |
| `src/AgentSettings.cs` | 必須環境変数の検証 |
| `azure.yaml` | Foundry プロジェクトと Hosted Agent のデプロイ設定 |
| `src/business-trip-assistant.http` | REST Client 用のローカル / Azure リクエスト |
| `tests/` | 設定検証のテスト |

**Hosted Agent** は Foundry 上でカスタムコードをホストし、エンドポイントや実行環境を提供するサービスです。**Microsoft Agent Framework** は、このサンプルのエージェント作成、モデル連携、Responses プロトコルのホスト実装に使うライブラリです。モデルへの問い合わせは、ローカル実行時も Azure に送信されます。第1回ではカスタムツール、実際の予約、会話履歴の利用は扱いません。

## 前提条件

- .NET 10 SDK 以降と .NET 10 / ASP.NET Core 10 ランタイム。
- [Visual Studio Code](https://code.visualstudio.com/) と [REST Client 拡張機能](https://marketplace.visualstudio.com/items?itemName=humao.rest-client)。
- Hosted Agent を利用できる Foundry プロジェクトと、Responses API 対応モデルのデプロイ。対応リージョンやモデルは[公式ドキュメント](https://learn.microsoft.com/azure/foundry/agents/how-to/deploy-hosted-agent-code)を確認してください。
- Azure CLI と、モデルを呼び出す権限のあるアカウント。ローカル実行前に `az login` でサインインします。
- デプロイには Azure Developer CLI (`azd`) と Foundry 拡張機能、対象プロジェクトの **Foundry Project Manager** ロールなどが必要です。[必要なアクセス許可](https://learn.microsoft.com/azure/foundry/agents/how-to/deploy-hosted-agent#required-permissions)を確認してください。

以下は PowerShell の例です。環境変数は各ターミナルで設定してください。`<...>` は自身の値に置き換えます。プロジェクトエンドポイントは Foundry ポータルで確認する `https://<account>.services.ai.azure.com/api/projects/<project>` 形式で、モデルデプロイ名はモデル名と異なる場合があります。

## ローカル実行

このフォルダーから実行します。

```powershell
az login
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<model-deployment-name>"
$env:AZURE_TOKEN_CREDENTIALS = "dev"
dotnet run --project .\src\BusinessTripAssistant.csproj
```

`AZURE_TOKEN_CREDENTIALS=dev` はローカル開発用で、`DefaultAzureCredential` に開発者資格情報を使わせます。Hosted Agent には設定しません。サーバーは既定でポート `8088` を使用します。

VS Codeで `src/business-trip-assistant.http` を開き、ローカル用の各リクエストの上に表示される **Send Request** をクリックします。まず準備状態を確認し、次に出張計画を依頼します。`/readiness` が正常応答を返し、Responses の JSON に計画が含まれることを確認します。出力内容は毎回変わります。

ローカルの HTTP エンドポイントは認証を提供しません。信頼できないネットワークへ公開しないでください。終了はサーバー側で `Ctrl+C` を押します。

## Azure へデプロイ

以下は、既存の Foundry プロジェクトとモデルデプロイを使う**ソースコードデプロイ**です。Docker やコンテナーレジストリは不要です。`azd` がソースをアップロードし、Foundry が依存関係を復元してビルド・実行します。実際の Azure リソースの作成・変更と課金を伴うため、内容を確認してから実行してください。

1. [azd のインストール](https://learn.microsoft.com/azure/developer/azure-developer-cli/install-azd)後、Foundry 拡張機能をインストールし、サインインします。

   ```powershell
   azd extension install microsoft.foundry
   azd extension install azure.ai.agents
   azd auth login
   ```

   公式 Hello World サンプルは `azd` 1.27.1 以降と `azure.ai.agents` 1.0.0-beta.16 以降を要求しています。インストール済みの場合も `azd extension list --installed` で確認し、古ければ `azd extension update azure.ai.agents` で更新してください。

2. 元のサンプルを変更しないよう、空の作業ディレクトリでローカルの `azure.yaml` を指定して初期化します。`<project-resource-id>` には Foundry **プロジェクトの Azure リソース ID** を指定します。エンドポイント URL ではありません。`-d` は既存のモデル**デプロイ名**です。リソース ID は Azure portal のプロジェクトのプロパティなどで確認してください。

   ```powershell
   # このサンプルのフォルダーから実行
   $manifest = (Resolve-Path .\azure.yaml).Path
   $work = Join-Path $env:TEMP "business-trip-agent-work"
   New-Item -ItemType Directory -Path $work
   Set-Location $work
   azd ai agent init -m $manifest -p "<project-resource-id>" -d "<model-deployment-name>" --deploy-mode code
   ```

   初期化後、作成された `business-trip-assistant` フォルダーへ移動します。初期化時の表示も確認してください。

3. 設定を確認してモデルデプロイ名を指定し、リソースの準備とデプロイを行います。`azd provision` は既存プロジェクトを選んだ場合も、設定に応じた Azure リソースを変更する可能性があります。`azd deploy` は同名エージェントが存在すると新しいバージョンを作ります。

   ```powershell
   Set-Location .\business-trip-assistant
   azd env get-values
   azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME "<model-deployment-name>"
   azd provision
   azd deploy
   azd ai agent show
   ```

4. VS Codeで元のサンプルの `src/business-trip-assistant.http` を開きます。`projectEndpoint` を実際のFoundryプロジェクトエンドポイントに、必要に応じて `agentName` をデプロイした名前に変更します。エンドポイントは `azd ai agent show` 等でも確認できます。`.http` ファイルは `.agentignore` によりデプロイ対象から除外されます。

   Azure用リクエストの `Authorization` 行の `00000000-0000-0000-0000-000000000000` を対象の Microsoft Entra テナント ID に置き換え、そのリクエストの **Send Request** をクリックします。REST Clientの案内に従い、エージェントを呼び出す権限のあるアカウントでサインインしてください。`$aadToken` が `https://ai.azure.com` 向けのトークンを取得し、Authorization ヘッダーに設定します。`new` により送信のたびに再認証します。

   REST Clientはサインイン時にトークンをクリップボードにコピーする場合があります。共有や貼り付けに注意し、必要ならクリップボードを消去してください。トークンを `.http` ファイル、ソースコード、ログに保存しないでください。REST Clientのリクエスト履歴やレスポンスにも機密情報を残さないよう注意してください。エンドポイントと認証は[公式デプロイ手順](https://learn.microsoft.com/azure/foundry/agents/how-to/deploy-hosted-agent)、拡張機能の認証方法は[REST Clientの説明](https://github.com/Huachao/vscode-restclient#system-variables)を参照してください。

## テストと確認状況

```powershell
dotnet test .\tests\BusinessTripAssistant.Tests.csproj
```

2026-12-14 の確認環境では、Windows、.NET SDK **11.0.100**、.NET / ASP.NET Core ランタイム **10.0.15**、`Microsoft.Agents.AI.Foundry` および `Microsoft.Agents.AI.Foundry.Hosting` **1.27.0-preview.261030.1** でビルドし、設定テスト8件、ローカル `/readiness` と不正な Responses リクエストの拒否を確認しました。解決された主な依存は `Azure.AI.Projects` **3.0.0-beta.5**、`Azure.AI.AgentServer.Core` **1.0.0-beta.30**、`Azure.Identity` **1.21.0** です。プレビュー版には互換性変更の可能性があります。

**未確認:** REST Clientからの送信とAzure認証、実際のモデル呼び出し、計画の生成品質、Azure へのデプロイ、デプロイ済みエンドポイントへの呼び出し、`azd` による初期化・プロビジョニング。上記のローカル待受確認はダミーのプロジェクト URL とモデル名で実施しており、Azure 接続の成功を示しません。

## 費用と後片付け

ローカル実行でもモデルへの実際の問い合わせは課金対象です。デプロイ後は Hosted Agent の計算リソース、モデル、必要に応じて監視などにも費用が発生します。[料金情報](https://azure.microsoft.com/pricing/details/ai-foundry/)と利用状況を確認してください。機密情報や個人情報を入力しないでください。

不要になったら、対象を確認したうえで Foundry ポータルからこのエージェントと不要なバージョンを削除してください。公式サンプルでは `azd down` だけでは Hosted Agent が残る場合があると注意しています。共有プロジェクト、既存のモデルやリソースグループを誤って削除しないようにしてください。今回専用に作った Azure リソースも不要なら個別に削除し、課金が停止したことを確認します。ローカル作業用フォルダーも不要なら削除できます。

## 参考資料

- [Foundry の C# Hello World サンプル](https://github.com/microsoft-foundry/foundry-samples/tree/main/samples/csharp/hosted-agents/agent-framework/hello-world)
- [Agent Framework の Responses サンプル](https://github.com/microsoft/agent-framework/tree/main/dotnet/samples/04-hosting/FoundryHostedAgents/responses/Hosted-ChatClientAgent)
- [Agent Framework: Foundry Hosted Agents](https://learn.microsoft.com/agent-framework/hosting/foundry-hosted-agent)
- [ソースから Hosted Agent をデプロイ](https://learn.microsoft.com/azure/foundry/agents/how-to/deploy-hosted-agent-code)
