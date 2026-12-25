# Hosted Agent Using a Fabric Data Agent

This sample uses a published Fabric Data Agent through Microsoft Foundry **Fabric IQ (preview)** and a **Toolbox** from a .NET Hosted Agent. It assumes that you have already created a Data Agent in a hands-on exercise.

```text
User
  -> Foundry Responses API
  -> Hosted Agent
  -> Foundry Toolbox
  -> Fabric IQ (Fabric Data Agent MCP)
  -> Published Fabric Data Agent
  -> Semantic model / Lakehouse
```

## Structure

| Path | Description |
|---|---|
| `setup-toolbox/` | Creates a Toolbox version that references the Fabric IQ connection |
| `src/` | Hosted Agent that loads the Toolbox |
| `src/local.http` | Checks local readiness and sends questions to the Data Agent |
| `tests/` | Validates environment variables and configuration |
| `azure.yaml` | Configures code deployment to Foundry |

## Prerequisites

- A Data Agent created and published on Fabric
- A paid F2 or larger Fabric capacity, or Power BI Premium P1 or larger with Fabric enabled
- A Foundry project and a deployed chat model
- .NET 10 SDK, Azure CLI, and Azure Developer CLI (`azd`)
- Permission to create connections in the Foundry project and permission to use Fabric
- The user must have access to the Data Agent and its underlying data

Fabric IQ is in preview. Fabric capacity, licensing, and tenant settings may be required to run it. To preserve per-user permissions, configure the connection with Microsoft Entra user delegation.

## 1. Gather the required values

Open the published Data Agent in Fabric and gather the following values:

- `FABRIC_WORKSPACE_ID`
- `FABRIC_DATA_AGENT_ID`
- The Data Agent MCP URL obtained from OneLake Catalog or endpoint discovery
- The authentication audience for the MCP URL

A commonly used MCP URL pattern for an existing published Data Agent is:

```text
https://api.fabric.microsoft.com/v1/mcp/workspaces/<workspace-id>/dataagents/<data-agent-id>/agent
```

The URL may vary based on the workspace network configuration or OneLake discovery results. If you need to specify the delegation scope, use:

```text
https://analysis.windows.net/powerbi/api/DataAgent.Execute.All
```

When using a workspace-level private link, do not use `api.fabric.microsoft.com`. Use the workspace-specific host returned by OneLake endpoint discovery or the Foundry connection page instead.

## 2. Create a Microsoft Entra user-delegation connection

The following example uses `fabric-data-agent-read` as the connection name.

```powershell
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:FABRIC_IQ_CONNECTION_NAME = "fabric-data-agent-read"
$env:FABRIC_IQ_SERVER_URL = "<complete-data-agent-mcp-url-from-endpoint-discovery>"
$env:FABRIC_IQ_AUDIENCE = "https://analysis.windows.net/powerbi/api"

azd ai connection create $env:FABRIC_IQ_CONNECTION_NAME `
  --kind remote-tool `
  --target $env:FABRIC_IQ_SERVER_URL `
  --auth-type user-entra-token `
  --audience $env:FABRIC_IQ_AUDIENCE `
  --project-endpoint $env:FOUNDRY_PROJECT_ENDPOINT
```

`UserEntraToken` passes the Microsoft Entra context of the user who calls the Agent request to Fabric. Each user must have access to the Data Agent and its underlying data.

Using a shared service identity instead of user delegation is not recommended for this sample. Doing so may prevent RLS/CLS permissions from being preserved for individual users.

After creating the connection, verify the connection name, target, and authentication type in the Foundry portal.

## 3. Create the Toolbox

```powershell
$env:TOOLBOX_NAME = "fabric-data-agent-tools"
$env:FABRIC_IQ_SERVER_LABEL = "fabric-data-agent"
az login
dotnet run --project .\setup-toolbox\FabricDataAgentSetupToolbox.csproj
```

This command creates a new Toolbox version:

- The first version becomes the default version.
- If you run the command again with an existing Toolbox name, the new version might not become the default.
- After the update, verify the behavior in the Foundry portal and promote it to the default version if necessary.

Use dedicated connection and Toolbox names rather than names shared by other resources.

## 4. Run locally

```powershell
$env:AZURE_TOKEN_CREDENTIALS = "dev"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<model-deployment-name>"
$env:ASPNETCORE_URLS = "http://localhost:8088"
dotnet run --project .\src\FabricDataAgentAssistant.csproj
```

Open `src/local.http` in Visual Studio Code with the REST Client extension. First check `/readiness`, and then send a representative hands-on question.

```text
What were the average CPU usage and the number of backups executed for Tokyo headquarters on April 1, 2026?
```

In addition to the answer, verify the Fabric IQ and Data Agent tool calls in the execution log or trace. A local test uses the developer's connection and permissions, so it does not guarantee user delegation for the deployed Agent.

The local HTTP endpoint starts without authentication. Do not expose it on an untrusted network.

## 5. Deploy to Foundry

Run the following commands from this sample folder. Reuse `TOOLBOX_NAME` and `AZURE_AI_MODEL_DEPLOYMENT_NAME` from steps 3 and 4 in the same PowerShell session. If you use a different session, set both values again.

Deployment requires the Azure resource ID of the project, not the project endpoint. Obtain the ID of the same project that was used for `FOUNDRY_PROJECT_ENDPOINT` in step 2 from the Foundry portal or another Azure resource page, and set it as follows:

```powershell
$env:AZURE_AI_PROJECT_ID = "<existing-foundry-project-resource-id>"
```

Initialize the deployment in an empty temporary folder. Capture the absolute path of `azure.yaml` before changing directories. If the target folder already exists, use another working path instead of overwriting it.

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

After deployment, verify the following in the Foundry portal:

1. The Hosted Agent runtime identity can access the Foundry project and Toolbox.
2. The user can call the Foundry Agent.
3. The user can access the Data Agent and its underlying data.
4. Data Agent results and tool calls can be confirmed in traces.

Test with two users who have different permissions. If only one user can retrieve data, including RLS/CLS behavior, user delegation is working as intended.

## Test

```powershell
dotnet test .\tests\FabricDataAgentAssistant.Tests.csproj
```

## Cleanup

When it is no longer needed, first delete the sample-specific Hosted Agent, Toolbox version, and Fabric IQ connection from Foundry. Do not delete shared resources.

## References

- [Share and publish a Fabric Data Agent](https://learn.microsoft.com/fabric/data-science/data-agent-sharing)
- [Connect to Fabric IQ](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/fabric-iq)
- [Use a Toolbox with a Hosted Agent](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/use-toolbox-hosted-agent)
- [Toolbox authentication](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/tool-authentication)
