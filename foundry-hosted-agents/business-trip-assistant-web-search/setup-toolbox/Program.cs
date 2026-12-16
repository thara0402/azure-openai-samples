using Azure.AI.Projects;
using Azure.AI.Projects.Agents;
using Azure.Identity;

var endpoint = Environment.GetEnvironmentVariable("FOUNDRY_PROJECT_ENDPOINT");
if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var projectEndpoint) || projectEndpoint.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("FOUNDRY_PROJECT_ENDPOINT must be an absolute HTTPS project endpoint.");
}

var toolboxName = Environment.GetEnvironmentVariable("TOOLBOX_NAME");
if (string.IsNullOrWhiteSpace(toolboxName))
{
    throw new InvalidOperationException("TOOLBOX_NAME must be set to a toolbox name.");
}

var project = new AIProjectClient(projectEndpoint, new DefaultAzureCredential());
var toolbox = await project.AgentAdministrationClient.GetAgentToolboxes().CreateVersionAsync(
    name: toolboxName,
    tools: [new WebSearchToolboxTool()],
    description: "Web search for the business trip assistant");

Console.WriteLine($"Created toolbox '{toolbox.Value.Name}', version '{toolbox.Value.Version}'.");
Console.WriteLine("The first version becomes the default. For an existing toolbox, review and promote the new version before using it.");
