using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.Identity;

string Require(string name) =>
    Environment.GetEnvironmentVariable(name) is { } value &&
    !string.IsNullOrWhiteSpace(value)
        ? value.Trim()
        : throw new InvalidOperationException($"{name} must be set.");

Uri Https(string name) =>
    Uri.TryCreate(Require(name), UriKind.Absolute, out var uri) &&
    uri.Scheme == Uri.UriSchemeHttps
        ? uri
        : throw new InvalidOperationException($"{name} must be an absolute HTTPS URL.");

var endpoint = Https("FOUNDRY_PROJECT_ENDPOINT");
var toolboxName = Require("TOOLBOX_NAME");
var connectionName = Require("FABRIC_IQ_CONNECTION_NAME");
var serverLabel = Require("FABRIC_IQ_SERVER_LABEL");
var serverUrl = Https("FABRIC_IQ_SERVER_URL");

var credential = new DefaultAzureCredential();
var project = new AIProjectClient(endpoint, credential);

var connection = await project.Connections.GetConnectionAsync(connectionName);
#pragma warning disable AAIP001
var fabricTool = new FabricIQPreviewToolboxTool(
    projectConnectionId: connection.Value.Id)
{
    ServerLabel = serverLabel,
    ServerUri = serverUrl
};
#pragma warning restore AAIP001

var toolbox = await project.AgentAdministrationClient.GetAgentToolboxes()
    .CreateVersionAsync(
        toolboxName,
        [fabricTool],
        description: "Published Fabric Data Agent for server monitoring and backup questions");

Console.WriteLine($"Created toolbox '{toolbox.Value.Name}', version '{toolbox.Value.Version}'.");
Console.WriteLine(
    "The first version becomes the default. Review and promote later versions before using them.");
