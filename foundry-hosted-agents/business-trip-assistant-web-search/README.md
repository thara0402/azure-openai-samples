# Part 2: Business Trip Planning Assistant with Web Search

This sample adds web search through a Foundry toolbox to the C# Hosted Agent from [Part 1](../business-trip-assistant). The model is instructed to search for public information about the destination and cite its sources. The model may decide not to search, and sources may not always be available.

```text
Client → Responses API → Hosted Agent → Foundry model
                              └→ Toolbox → Web search
```

Transportation and accommodation costs are **fictional estimates**, not actual prices or availability. The agent cannot make reservations. Search results and answers are not guaranteed to be accurate or current; check official sources before making actual travel arrangements.

## Structure

| Path | Description |
|---|---|
| `setup-toolbox/` | Creates a toolbox containing web search using the C# SDK |
| `src/` | Hosted Agent that uses the toolbox |
| `src/local.http` | Checks local readiness and sends a Responses API request |
| `azure.yaml` | Configuration for deployment to an existing project |
| `tests/` | Agent configuration tests |

Run `setup-toolbox` explicitly as a preparation step; the agent does not create the toolbox on startup. Agent Framework's `AddFoundryToolboxes` uses `TOOLBOX_NAME` to load the project's toolbox through MCP. Web search in a toolbox uses **Grounding with Bing Search**; general web search does not require a separate Bing connection.

## Prerequisites and considerations

- .NET 10 SDK, ASP.NET Core 10 runtime, Azure CLI, and VS Code with the REST Client extension.
- A Foundry project that supports Hosted Agents and a deployed model that supports the Responses API. See the [official documentation](https://learn.microsoft.com/azure/foundry/agents/how-to/deploy-hosted-agent-code) for supported regions and models.
- Access to the project and toolbox for your local development identity. When deploying, also grant the Hosted Agent's runtime identity the required access. See [authentication](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/tool-authentication) and [agent identity](https://learn.microsoft.com/azure/foundry/agents/concepts/agent-identity).
- Azure deployment requires Azure Developer CLI (`azd`), the Foundry extensions, and permissions to manage the target project.
- This sample uses preview versions of the SDK and Agent Framework. The model, Hosted Agent, and web search may incur charges.
- **Search queries are sent to Bing and processed outside Azure's compliance and geographic boundaries.** Do not enter confidential or personal information. Review the [web search terms and considerations](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/web-search) first.

The following examples use PowerShell. Run them from this folder and replace `<...>` with your own values.

## 1. Create the toolbox

```powershell
az login
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:TOOLBOX_NAME = "business-trip-tools"
$env:AZURE_TOKEN_CREDENTIALS = "dev"
dotnet run --project .\setup-toolbox\SetupToolbox.csproj
```

This command creates or modifies resources in Foundry. Before running it, verify that `business-trip-tools` is not used for another purpose. The same name can be used for tools added in Part 3 and later. **Running the command again with an existing name creates a new version.** The first version automatically becomes the default, but subsequent versions do not. If using an existing toolbox, review the impact and, if necessary, review and promote the new version to default in the portal. The agent uses the default version.

After creation, verify the toolbox name, default version, and web search tool in the Foundry portal.

## 2. Run locally

In the same terminal, set the model **deployment name**. `AZURE_TOKEN_CREDENTIALS=dev` is for local development; do not set it on the Hosted Agent in Azure.

```powershell
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<model-deployment-name>"
$env:ASPNETCORE_URLS = "http://localhost:8088"
dotnet run --project .\src\BusinessTripAssistant.csproj
```

Open `src/local.http` in VS Code. First verify that `/readiness` succeeds, then send the Responses API request. Check that the cited URLs actually support the answer. The response text alone does not prove that a search was performed, so check logs or traces for the tool call if needed. If search or tool loading fails, check the toolbox name, default version, and permissions.

The local HTTP endpoint does not provide authentication. Do not expose it to untrusted networks. To stop the server, press `Ctrl+C`.

## 3. Deploy to Foundry

This source code deployment uses an existing Foundry project and model, and the toolbox created above. `azd provision` and `azd deploy` may modify Azure resources and incur charges.

1. [Install azd](https://learn.microsoft.com/azure/developer/azure-developer-cli/install-azd), install the extensions, and sign in.

   ```powershell
   azd extension install microsoft.foundry
   azd extension install azure.ai.agents
   azd auth login
   ```

2. Initialize the sample in an empty working directory to avoid modifying the original. Set `<project-resource-id>` to the Foundry **project's Azure resource ID**, not its endpoint.

   ```powershell
   $manifest = (Resolve-Path .\azure.yaml).Path
   $work = Join-Path $env:TEMP "business-trip-web-search-work"
   New-Item -ItemType Directory -Path $work
   Set-Location $work
   azd ai agent init -m $manifest -p "<project-resource-id>" -d "<model-deployment-name>" --deploy-mode code
   ```

3. Deploy from the generated folder. Set `TOOLBOX_NAME` to the name created in step 1.

   ```powershell
   Set-Location .\business-trip-assistant-web-search
   azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME "<model-deployment-name>"
   azd env set TOOLBOX_NAME "business-trip-tools"
   azd provision
   azd deploy
   ```

4. Verify that the Hosted Agent's runtime identity has the required access to the project and toolbox, then send a request like the one in `src/local.http` from the Playground in the Foundry portal. A successful local test does not guarantee that the deployed identity has the correct permissions. Check the answer and sources, and verify the tool call in logs or traces.

## Tests and cleanup

```powershell
dotnet test .\tests\BusinessTripAssistant.Tests.csproj
```

When no longer needed, identify and delete the Hosted Agent, its versions, and the toolbox created specifically for this sample in the Foundry portal. Do not delete shared projects or models, or toolboxes used by other agents. If related Azure resources are also no longer needed, review and delete them individually, then confirm that charges have stopped.

## References

- [Create and manage a toolbox](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/toolbox)
- [Use a toolbox with a Hosted Agent](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/use-toolbox-hosted-agent)
- [Web search tool](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/web-search)
- [C# Hosted Toolbox sample](https://github.com/microsoft/agent-framework/tree/main/dotnet/samples/04-hosting/FoundryHostedAgents/responses/Hosted-Toolbox)
