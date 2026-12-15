using Azure.AI.AgentServer.Core;
using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry.Hosting;

var settings = AgentSettings.FromEnvironment();

AIAgent agent = new AIProjectClient(settings.ProjectEndpoint, new DefaultAzureCredential())
    .AsAIAgent(
        model: settings.ModelDeployment,
        name: "business-trip-assistant",
        description: "架空の費用を使って出張計画を提案します。",
        instructions: """
            あなたは出張計画アシスタントです。利用者の出発地、目的地、日程、
            予算、希望をもとに、簡潔な日程と交通・宿泊の案を日本語で提案してください。
            計画に不可欠な条件が不足している場合は、推測せず確認してください。
            交通費と宿泊費は、実在の価格や時刻ではない架空の概算として明記し、
            内訳と合計を示してください。予算を超える場合はその旨を伝えてください。
            リアルタイム情報の検索や予約はできません。予約を行ったと主張しないでください。
            """);

var builder = AgentHost.CreateBuilder(args);
builder.WebApplicationBuilder.AddFoundryResponses(agent);
builder.RegisterProtocol("responses", endpoints => endpoints.MapFoundryResponses());

var app = builder.Build();
app.Run();
