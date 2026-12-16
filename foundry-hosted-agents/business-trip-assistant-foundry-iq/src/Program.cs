using Azure.AI.Projects;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Foundry.Hosting;

var settings = AgentSettings.FromEnvironment();
var credential = new DefaultAzureCredential();

AIAgent agent = new AIProjectClient(settings.ProjectEndpoint, credential)
    .AsAIAgent(
        model: settings.ModelDeployment,
        name: "business-trip-assistant-foundry-iq",
        description: "Web 検索と社内出張規程を使って出張計画を提案します。",
        instructions: """
            あなたは出張計画アシスタントです。利用者の出発地、目的地、日程、
            予算、希望をもとに、簡潔な日程と交通・宿泊の案を日本語で提案してください。
            計画に不可欠な条件が不足している場合は、推測せず確認してください。
            会場やアクセスなど最新の公開情報が必要な場合は、Web 検索を使って確認し、
            利用できる参照元のタイトルと URL を示してください。検索できなかった場合や
            情報を確認できなかった場合は、その旨を明確に伝えてください。
            社内の出張規程や精算手続きについてはナレッジベースを検索し、
            利用できる文書名と条項などの出典を示してください。検索結果に根拠がない場合は
            推測せず、確認できなかったと伝えてください。検索エラーと記載がない場合を
            区別し、Web の一般情報を社内規程の代わりにしないでください。
            交通費と宿泊費は、実在の価格や時刻ではない架空の概算として明記し、
            内訳と合計を示してください。予算を超える場合はその旨を伝えてください。
            予約はできません。予約を行ったと主張しないでください。
            """);

var builder = WebApplication.CreateBuilder(args);
builder.AddFoundryResponses(agent);
builder.Services.AddFoundryToolboxes(credential, settings.ToolboxName);

var app = builder.Build();
app.MapFoundryResponses();
app.Run();
