using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.Identity;
using OpenAI.Responses;

string Require(string name) =>
    Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value.Trim() : throw new InvalidOperationException($"{name} must be set.");

Uri Https(string name) =>
    Uri.TryCreate(Require(name), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        ? uri : throw new InvalidOperationException($"{name} must be an absolute HTTPS URL.");

var endpoint = Https("FOUNDRY_PROJECT_ENDPOINT");
var mcpEndpoint = Https("KB_MCP_ENDPOINT");
var connection = Require("KB_CONNECTION_NAME");
var toolboxName = Require("TOOLBOX_NAME");
var project = new AIProjectClient(endpoint, new DefaultAzureCredential());
var knowledge = new MCPToolboxTool("knowledge_base")
{
    Name = "knowledge_base",
    ServerUri = mcpEndpoint,
    ProjectConnectionId = connection,
#pragma warning disable OPENAI001
    ToolCallApprovalPolicy = new McpToolCallApprovalPolicy(DefaultMcpToolCallApprovalPolicy.NeverRequireApproval)
#pragma warning restore OPENAI001
};
var toolbox = await project.AgentAdministrationClient.GetAgentToolboxes().CreateVersionAsync(
    toolboxName,
    [knowledge, new WebSearchToolboxTool { Name = "web_search" }],
    description: "Search the fictional travel policy and the public web");
Console.WriteLine($"Created toolbox '{toolbox.Value.Name}', version '{toolbox.Value.Version}'.");
Console.WriteLine("Only the first version becomes the default automatically. Review and promote later versions.");
