using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;

const string apiVersion = "2026-10-01";
const string sourceName = "trip-policy-source";
const string kbName = "trip-policy-kb";

// create: 初期作成、refresh: 文書の再取り込み、verify: 検索の確認。
if (args.Length != 1 || args[0] is not ("create" or "refresh" or "verify"))
    throw new ArgumentException("Usage: dotnet run --project setup-knowledge -- create|refresh|verify (from the sample directory).");

var command = args[0];
var settings = Settings.Load();
// 実行者の認証情報を利用する。Foundry IQ が Blob を読む際の ID とは別。
var credential = new DefaultAzureCredential();
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };

// verify は準備済みのナレッジベースを検索し、文書の更新は行わない。
if (command == "verify")
{
    await VerifyKnowledgeBaseAsync();
    return;
}

// create は既存リソースを上書きしないよう事前確認する。
if (command == "create")
    await EnsureResourcesDoNotExistAsync();

// 文書を Blob に配置する。refresh の場合は既存文書を更新する。
await UploadDocumentsAsync();

// 今回の取り込み結果を見分けるため、開始時刻を記録する。
var startedAt = DateTimeOffset.UtcNow;
if (command == "create")
    await CreateKnowledgeSourceAsync();

// ナレッジソースに生成されたインデクサーで、文書の取り込みを確認する。
var indexer = await GetIndexerNameAsync();

// create は自動で取り込みが始まる。refresh は明示的に再実行する。
if (command == "refresh")
{
    startedAt = DateTimeOffset.UtcNow;
    await RunIndexerAsync(indexer);
}

await WaitForIndexingAsync(indexer, startedAt);

// 初期作成時は取り込み完了後、検索用のナレッジベースを作成する。
if (command == "create")
    await CreateKnowledgeBaseAsync();

// 後続の Toolbox 接続に指定する MCP エンドポイントを表示する。
Console.WriteLine($"MCP endpoint: {settings.SearchEndpoint}/knowledgebases/{kbName}/mcp?api-version={apiVersion}");

// Hosted Agent を介さずに検索する。出典の有無だけを確認し、内容は表示結果で確認する。
async Task VerifyKnowledgeBaseAsync()
{
    var query = new
    {
        messages = new[] { new { role = "user", content = new[] { new { type = "text", text = "サンフランシスコへの出張の宿泊費上限と精算に必要な書類は？" } } } },
        retrievalReasoningEffort = new { kind = "low" },
        // 回答文ではなく、エージェントの根拠となる検索結果を取得する。
        outputMode = "extractiveData",
        includeActivity = true
    };
    using var result = await SendAsync(HttpMethod.Post, $"knowledgebases/{kbName}/retrieve", query);
    if (!result.IsSuccessStatusCode) throw new InvalidOperationException("Knowledge base was not found.");
    using var json = JsonDocument.Parse(await result.Content.ReadAsStreamAsync());
    if (!json.RootElement.TryGetProperty("references", out var references)
        || references.ValueKind != JsonValueKind.Array || references.GetArrayLength() == 0)
        throw new InvalidOperationException($"Retrieval returned no references: {json.RootElement}");
    Console.WriteLine(JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = true }));
}

// 既存のナレッジソースやナレッジベースを上書きしない。
async Task EnsureResourcesDoNotExistAsync()
{
    foreach (var path in new[] { $"knowledgesources/{sourceName}", $"knowledgebases/{kbName}" })
    {
        using var existing = await SendAsync(HttpMethod.Get, path);
        if (existing.StatusCode != HttpStatusCode.NotFound)
            throw new InvalidOperationException($"{path} already exists. Refusing to overwrite it.");
    }
}

// create では既存 Blob を保護し、refresh では編集後の文書を上書きする。
async Task UploadDocumentsAsync()
{
    var container = new BlobServiceClient(settings.StorageEndpoint, credential).GetBlobContainerClient("travel-policies");
    foreach (var file in new[] { "business-trip-policy.md", "expense-claim-guide.md" })
    {
        var path = Path.Combine("documents", file);
        await using var stream = File.OpenRead(path);
        await container.GetBlobClient(file).UploadAsync(stream, overwrite: command == "refresh");
        Console.WriteLine($"Uploaded {file}");
    }
}

async Task CreateKnowledgeSourceAsync()
{
    // Blob を検索対象として登録する。取り込み用インデクサーなどは Foundry IQ が生成する。
    var source = new
    {
        name = sourceName,
        kind = "azureBlob",
        description = "架空の国内・海外出張規程と精算手続き",
        azureBlobParameters = new
        {
            // アクセスキーではなく、Foundry IQ のマネージド ID で Storage を読み取る。
            connectionString = $"ResourceId={settings.StorageResourceId}",
            containerName = "travel-policies",
            isADLSGen2 = false,
            ingestionParameters = new
            {
                contentExtractionMode = "minimal",
                // 文書のベクトル化に使用する、既存の埋め込みモデル。
                embeddingModel = new
                {
                    kind = "azureOpenAI",
                    azureOpenAIParameters = new
                    {
                        resourceUri = settings.ModelEndpoint,
                        deploymentId = settings.EmbeddingDeployment,
                        modelName = settings.EmbeddingModel
                    }
                }
            }
        }
    };
    using var result = await SendAsync(HttpMethod.Put, $"knowledgesources/{sourceName}", source);
    if (!result.IsSuccessStatusCode) throw new InvalidOperationException("Failed to create knowledge source.");
}

async Task<string> GetIndexerNameAsync()
{
    using var sourceInfo = await GetRequiredAsync($"knowledgesources/{sourceName}");
    return sourceInfo.RootElement.GetProperty("azureBlobParameters").GetProperty("createdResources").GetProperty("indexer").GetString()
        ?? throw new InvalidOperationException("Knowledge source did not return the generated indexer name.");
}

// 文書を上書きしただけでは検索結果は更新されないため、インデクサーを実行する。
async Task RunIndexerAsync(string indexer)
{
    using var start = await SendAsync(HttpMethod.Post, $"indexers/{Uri.EscapeDataString(indexer)}/run");
    if (!start.IsSuccessStatusCode) throw new InvalidOperationException("Failed to run the indexer.");
}

// 今回のインデクサー実行が完了するまで待ち、失敗やタイムアウトを明示する。
async Task WaitForIndexingAsync(string indexer, DateTimeOffset startedAt)
{
    var deadline = DateTimeOffset.UtcNow.AddMinutes(15);
    var ingested = false;
    while (DateTimeOffset.UtcNow < deadline)
    {
        using var status = await GetRequiredAsync($"indexers/{Uri.EscapeDataString(indexer)}/status");
        var outcome = IndexingStatus.Evaluate(status.RootElement, startedAt, command == "create");
        if (outcome == IndexingOutcome.Success)
        {
            Console.WriteLine("Indexer completed successfully.");
            ingested = true;
            break;
        }
        if (outcome == IndexingOutcome.Failed)
            throw new InvalidOperationException($"Indexer failed or did not ingest the documents: {status.RootElement}");
        await Task.Delay(TimeSpan.FromSeconds(5));
    }
    if (!ingested) throw new TimeoutException($"Indexer '{indexer}' did not finish in 15 minutes. Check its status in Azure.");
}

async Task CreateKnowledgeBaseAsync()
{
    // ナレッジソースを検索対象にし、検索計画にチャットモデルを使用する。
    var kb = new
    {
        name = kbName,
        description = "架空の出張規程と精算マニュアル",
        knowledgeSources = new[] { new { name = sourceName } },
        retrievalReasoningEffort = new { kind = "low" },
        outputMode = "extractiveData",
        models = new[]
        {
            new
            {
                kind = "azureOpenAI",
                azureOpenAIParameters = new { resourceUri = settings.ModelEndpoint, deploymentId = settings.ChatDeployment, modelName = settings.ChatModel }
            }
        }
    };
    using var result = await SendAsync(HttpMethod.Put, $"knowledgebases/{kbName}", kb);
    if (!result.IsSuccessStatusCode) throw new InvalidOperationException("Failed to create knowledge base.");
}

async Task<JsonDocument> GetRequiredAsync(string path)
{
    using var response = await SendAsync(HttpMethod.Get, path);
    if (response.StatusCode == HttpStatusCode.NotFound)
        throw new InvalidOperationException($"{path} does not exist.");
    return JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
}

async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
{
    using var request = new HttpRequestMessage(method, $"{settings.SearchEndpoint}/{path}?api-version={apiVersion}");
    // Foundry IQ のデータプレーン用トークンを付けて REST API を呼び出す。
    var token = await credential.GetTokenAsync(new TokenRequestContext(["https://search.azure.com/.default"]));
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
    if (body is not null) request.Content = JsonContent.Create(body);
    var response = await http.SendAsync(request);
    // 404 は存在確認にも使うため、呼び出し元で判定する。
    if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
    {
        var error = await response.Content.ReadAsStringAsync();
        throw new HttpRequestException($"{method} {path}: HTTP {(int)response.StatusCode}: {error}");
    }
    return response;
}

internal sealed record Settings(
    string SearchEndpoint,
    Uri StorageEndpoint,
    string StorageResourceId,
    string ModelEndpoint,
    string ChatDeployment,
    string ChatModel,
    string EmbeddingDeployment,
    string EmbeddingModel)
{
    // すべてのコマンドで必須の環境変数を検証する。
    public static Settings Load() => new(
        Https("AZURE_SEARCH_ENDPOINT").ToString().TrimEnd('/'),
        Https("AZURE_STORAGE_BLOB_ENDPOINT"),
        Require("AZURE_STORAGE_RESOURCE_ID"),
        Https("AZURE_OPENAI_ENDPOINT").ToString().TrimEnd('/'),
        Require("AZURE_AI_MODEL_DEPLOYMENT_NAME"),
        Require("AZURE_AI_MODEL_NAME"),
        Require("AZURE_EMBEDDING_DEPLOYMENT_NAME"),
        Require("AZURE_EMBEDDING_MODEL_NAME"));

    private static string Require(string name) =>
        Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : throw new InvalidOperationException($"{name} must be set.");

    private static Uri Https(string name)
    {
        var value = Require(name);
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)
            ? uri : throw new InvalidOperationException($"{name} must be an absolute HTTPS URL without a query or fragment.");
    }
}
