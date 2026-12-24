using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry.Hosting;

var settings = AgentSettings.FromEnvironment();
var credential = new DefaultAzureCredential();

AIAgent agent = new AIProjectClient(settings.ProjectEndpoint, credential)
    .AsAIAgent(
        model: settings.ModelDeployment,
        name: "fabric-data-agent-assistant",
        description: "公開済み Fabric Data Agent にサーバーとバックアップの質問を行います。",
        instructions: """
            あなたは Microsoft Fabric Data Agent を利用するサーバー監視アシスタントです。
            CPU 使用率、バックアップ実行件数、拠点、サーバー、日付に関する質問は、
            利用可能な Fabric IQ / Fabric Data Agent のツールを使用してください。

            次の定義を使用してください。
            - 平均 CPU 使用率は対象となる計測行の単純平均です。最新値ではありません。
            - バックアップ実行件数は対象となるバックアップ実行行の件数です。
            - 成功・失敗はバックアップの result で区別します。
            - 拠点は dim_server の site を使用します。
            - CPU は計測日、バックアップは実行日で絞ります。
            - 日付は日付表現ではなく必要に応じて YYYYMMDD の整数として扱います。

            回答は日本語で簡潔に示してください。数値と対象条件を明記し、
            集計条件や参照した公開済み Data Agent の範囲が不明な場合は推測せず確認してください。
            このハンズオンの架空データだけで、CPU 上昇とバックアップ失敗の因果関係や
            業務障害の原因を断定しないでください。
            """);

var builder = WebApplication.CreateBuilder(args);
builder.AddFoundryResponses(agent);
builder.Services.AddFoundryToolboxes(credential, settings.ToolboxName);

var app = builder.Build();
app.MapFoundryResponses();
app.Run();
