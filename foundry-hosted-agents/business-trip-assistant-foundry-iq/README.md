# Part 3: Business Trip Assistant with Foundry IQ

This .NET Hosted Agent sample extends the web search from Part 2 with Foundry IQ to search fictional business travel policies.

```text
documents → Blob Storage → Foundry IQ Blob knowledge source → knowledge base
                                                               ↓ MCP
Responses API → Hosted Agent → Foundry Toolbox ─────────────────┘
                                  └→ Web search
```

The documents and amounts are fictional. The sample uses the same trip details as Part 2, but the Microsoft Build dates and location are **fictional assumptions**, not a statement of the actual event. The accuracy of answers and citations is not guaranteed. The agent cannot make reservations.

## Architecture and prerequisites

The Bicep files in `infra/` create Storage and Foundry IQ (Azure AI Search Basic) in a **new, dedicated resource group**. The sample reuses an existing Microsoft Foundry resource, project, and models. `setup-knowledge/` uploads the documents and creates a Blob knowledge source and knowledge base. `setup-toolbox/` creates a Toolbox with web search and an MCP connection. `src/` loads the tools using `AddFoundryToolboxes`, as in Part 2.

- .NET 10 SDK, Azure CLI, Azure Developer CLI (`azd`), and the Foundry extensions `microsoft.foundry`, `azure.ai.agents`, and `azure.ai.connections`.
- An existing Foundry project that supports Hosted Agents and the Responses API. Deploy both a chat model for query planning and an **embedding model** for ingestion. Specify the deployment names and model names separately. Check the [supported models](https://learn.microsoft.com/azure/search/agentic-retrieval-how-to-create-knowledge-base#supported-models) and [regions](https://learn.microsoft.com/azure/search/search-region-support).
- Permission to create resource groups in the subscription and resources and role assignments at each scope. Permission to assign roles on the existing Foundry account is also required.
- This sample uses public endpoints. Blob public access and shared-key authentication are disabled, but this is not a private network configuration. Production networking and per-user document access controls are not included.
- Search, Storage, models, the Hosted Agent, and retrieval can incur charges. The SDK and Toolbox integration include preview features. Web search queries are sent to Bing and processed outside Azure's compliance and geographic boundaries, so do not enter confidential or personal information.

### Foundry IQ search methods

Foundry IQ agentic retrieval can use keyword search, vector search, and hybrid search, which combines both. This sample specifies an embedding model in the Blob knowledge source's `embeddingModel` setting to vectorize ingested documents. Foundry IQ generates the index automatically; the intended configuration supports searches over both text and vectors. Check the index in the Azure portal to see the fields that were actually created.

The code does not fix the retrieval process to one search method. `retrievalReasoningEffort = low` controls LLM-based query planning, not the search method itself. Likewise, `contentExtractionMode = minimal` controls extraction during ingestion, while `outputMode = extractiveData` specifies the retrieval output format. The `verify` response also includes execution information through `includeActivity = true`. Reviewing search results and execution information does not guarantee answer accuracy.

For details, see the [agentic retrieval workflow](https://learn.microsoft.com/azure/search/agentic-retrieval-overview#architecture-and-workflow) and [Blob knowledge sources](https://learn.microsoft.com/azure/search/agentic-knowledge-source-how-to-blob).

The following examples use PowerShell. Run them from this folder and replace the `<...>` placeholders. Confirm the target before making changes in Azure.

## 1. Prepare Azure resources

Sign in to the tenant that owns the existing Foundry project and select its subscription.

```powershell
$tenantId = "<foundry-resource-tenant-id>"
$subscriptionId = "<foundry-resource-subscription-id>"
$env:AZURE_DEV_USER_AGENT = "microsoft_foundry_skill"
az login --tenant $tenantId
if ($LASTEXITCODE -ne 0) { throw "Azure CLI sign-in failed." }
az account set --subscription $subscriptionId
if ($LASTEXITCODE -ne 0) { throw "Subscription selection failed." }
azd auth login --tenant-id $tenantId
if ($LASTEXITCODE -ne 0) { throw "Azure Developer CLI sign-in failed." }
```

```powershell
$sample = (Get-Location).Path
$resourceGroup = "rg-trip-iq-sample"
$location = "japaneast"
$foundryAccountId = "<existing-foundry-account-resource-id>"
$foundryProjectId = "<existing-foundry-project-resource-id>"
$env:FOUNDRY_PROJECT_ENDPOINT = "https://<account>.services.ai.azure.com/api/projects/<project>"
$env:AZURE_OPENAI_ENDPOINT = "https://<existing-foundry-account>.openai.azure.com"
$env:AZURE_AI_MODEL_DEPLOYMENT_NAME = "<chat-deployment-name>"
$env:AZURE_AI_MODEL_NAME = "<chat-model-name>"
$env:AZURE_EMBEDDING_DEPLOYMENT_NAME = "<embedding-deployment-name>"
$env:AZURE_EMBEDDING_MODEL_NAME = "<embedding-model-name>"
$env:AZURE_TOKEN_CREDENTIALS = "dev"
```

The Foundry account ID is the `Microsoft.CognitiveServices/accounts` ID; the project ID is the full `Microsoft.CognitiveServices/accounts/projects` ID. Both must belong to the selected subscription, and the endpoint and models must belong to that account.

Create a dedicated local azd environment before creating the connection. The connections extension uses its subscription to resolve the resource tenant; without an active environment it can use a different tenant and fail with `Tenant provided in token does not match resource token`. The project ID also allows the extension to discover the ARM context when creating the first connection.

```powershell
azd env new trip-iq-local --subscription $subscriptionId
if ($LASTEXITCODE -ne 0) { throw "Could not create the azd environment; choose an unused name and retry." }
azd env set AZURE_SUBSCRIPTION_ID $subscriptionId
if ($LASTEXITCODE -ne 0) { throw "Could not set the azd subscription." }
azd env set AZURE_AI_PROJECT_ID $foundryProjectId
if ($LASTEXITCODE -ne 0) { throw "Could not set the azd project ID." }
```

This creates and selects a local environment; it does not deploy Azure resources. Choose a different name if `trip-iq-local` already exists, rather than changing an unrelated environment.

**Do not reuse an existing resource group.** Run the following check before deploying. Bicep also creates role assignments.

```powershell
if ((az group exists --name $resourceGroup) -ne "false") {
  throw "Resource group already exists or could not be checked."
}
$userId = az ad signed-in-user show --query id -o tsv
if ($LASTEXITCODE -ne 0 -or -not $userId) { throw "Cannot resolve the signed-in user." }
$deployment = "trip-iq-$(Get-Date -Format yyyyMMddHHmmss)"
$json = az deployment sub create --name $deployment --location $location `
  --template-file .\infra\main.bicep `
  --parameters resourceGroupName=$resourceGroup location=$location deployerObjectId=$userId -o json
if ($LASTEXITCODE -ne 0) { throw "Infrastructure deployment failed. Inspect the resource group before retrying." }
$outputs = ($json | ConvertFrom-Json).properties.outputs
$env:AZURE_STORAGE_RESOURCE_ID = $outputs.storageResourceId.value
$env:AZURE_STORAGE_BLOB_ENDPOINT = "https://$($outputs.storageAccountName.value).blob.core.windows.net"
$env:AZURE_SEARCH_ENDPOINT = $outputs.searchEndpoint.value
$searchId = $outputs.searchResourceId.value
$searchPrincipalId = $outputs.searchPrincipalId.value
```

Grant the Foundry IQ identity permission to use models in the existing Foundry account. Both roles are required.

```powershell
az role assignment create --assignee-object-id $searchPrincipalId --assignee-principal-type ServicePrincipal `
  --role "Cognitive Services User" --scope $foundryAccountId
if ($LASTEXITCODE -ne 0) { throw "Failed to grant Cognitive Services User." }
az role assignment create --assignee-object-id $searchPrincipalId --assignee-principal-type ServicePrincipal `
  --role "Cognitive Services OpenAI User" --scope $foundryAccountId
if ($LASTEXITCODE -ne 0) { throw "Failed to grant Cognitive Services OpenAI User." }
```

Role assignments can take time to propagate. If authorization fails, check the identities, scopes, and roles of the user and Search service before retrying.

## 2. Ingest documents and verify retrieval

```powershell
dotnet run --project .\setup-knowledge\SetupKnowledge.csproj -- create
```

This operation does not overwrite an existing knowledge source or knowledge base with the same name. It uploads the documents to Blob Storage and waits up to 15 minutes for the generated indexer to finish. If it fails, inspect the resources already created and the indexer errors in the portal. Inspect and delete any partially created source, base, and blobs dedicated to this sample before retrying `create`.

Save the MCP endpoint from the output. Then verify retrieval directly using your identity.

```powershell
dotnet run --project .\setup-knowledge\SetupKnowledge.csproj -- verify
```

Check that the displayed results and references include the US lodging limit (a fictional ¥35,000 per person per night, including lodging tax) and the supporting information for reimbursement documents. The presence of results or citations alone does not guarantee accuracy.

After editing the documents, run the following to overwrite the two blobs and rerun the indexer. This sample does not configure synchronization of deleted blobs to the search index.

```powershell
dotnet run --project .\setup-knowledge\SetupKnowledge.csproj -- refresh
dotnet run --project .\setup-knowledge\SetupKnowledge.csproj -- verify
```

## 3. Create the MCP connection and Toolbox

Choose dedicated names for the connection and Toolbox. Do not modify an existing shared Toolbox. Set `KB_MCP_ENDPOINT` to the value from the previous step.

```powershell
$env:KB_MCP_ENDPOINT = "<knowledge-base-mcp-endpoint>"
$env:KB_CONNECTION_NAME = "trip-iq-mcp"
$env:TOOLBOX_NAME = "trip-iq-tools"
azd ai connection create $env:KB_CONNECTION_NAME --kind remote-tool `
  --target $env:KB_MCP_ENDPOINT --auth-type agentic-identity `
  --audience "https://search.azure.com" --metadata "ApiType=Azure" `
  --project-endpoint $env:FOUNDRY_PROJECT_ENDPOINT
if ($LASTEXITCODE -ne 0) { throw "Connection creation failed; inspect any existing connection before retrying." }
dotnet run --project .\setup-toolbox\SetupToolbox.csproj
```

The first Toolbox version becomes the default. **If a Toolbox with the same name already exists, this creates a new version that does not automatically become the default.** Review it in the portal and promote it if needed. The MCP tool runs without approval. The connection uses the agent's own identity and does not apply per-user document permissions.

## 4. Deploy the Hosted Agent to an existing Foundry project

Copy only the agent manifest and source files to a temporary directory, then initialize from that copy in a separate empty working directory. Specify the existing **Foundry project resource ID**. The sample's `infra` directory is not copied, so the Storage and Search Bicep from step 1 will not be used by `azd provision`.

```powershell
$work = Join-Path $env:TEMP "business-trip-foundry-iq-work"
$source = Join-Path $work "source"
$init = Join-Path $work "init"
New-Item -ItemType Directory -Path $work -ErrorAction Stop
New-Item -ItemType Directory -Path $source, (Join-Path $source "src"), $init -ErrorAction Stop
Copy-Item -LiteralPath (Join-Path $sample "azure.yaml") -Destination $source -ErrorAction Stop
@(".agentignore", "AgentSettings.cs", "BusinessTripAssistant.csproj", "Program.cs") | ForEach-Object {
  Copy-Item -LiteralPath (Join-Path $sample "src\$_") -Destination (Join-Path $source "src") -ErrorAction Stop
}
$manifest = Join-Path $source "azure.yaml"
Set-Location $init -ErrorAction Stop
azd ai agent init -m $manifest -p $foundryProjectId `
  -d $env:AZURE_AI_MODEL_DEPLOYMENT_NAME --deploy-mode code
if ($LASTEXITCODE -ne 0) { throw "Agent initialization failed." }
Set-Location .\business-trip-assistant-foundry-iq -ErrorAction Stop

azd env set AZURE_AI_MODEL_DEPLOYMENT_NAME $env:AZURE_AI_MODEL_DEPLOYMENT_NAME
azd env set TOOLBOX_NAME $env:TOOLBOX_NAME
azd provision --preview
```

If the temporary working directory already exists, inspect it and choose a different path before retrying. Review the target existing project and changes in the preview before deploying.

```powershell
azd provision
if ($LASTEXITCODE -ne 0) { throw "Provisioning failed." }
azd deploy
```

After deployment, find the agent's object ID under **Identity** in the Foundry portal and assign the role on the Search service.

```powershell
$agentObjectId = "<deployed-agent-identity-object-id>"
az role assignment create --assignee-object-id $agentObjectId --assignee-principal-type ServicePrincipal `
  --role "Search Index Data Reader" --scope $searchId
```

Also verify that the agent has permission to use the Toolbox. Agentic Identity requires the deployed agent's execution context, so the Foundry IQ tool might not work in a local run or a standalone Toolbox call. **Perform final verification with the deployed agent.** `AZURE_TOKEN_CREDENTIALS=dev` is for local development and must not be set on the Hosted Agent.

## 5. Verify and clean up

Send the questions in `src/local.http` in order from the Foundry Playground. First, use the policy-only question to check the US lodging limit and supporting reimbursement documents. Next, combine web-based transportation information with Foundry IQ policy information using the same trip details as Part 2. Finally, ask about something not covered by the policy and check whether the agent answers without guessing.

Check each answer's document names, sections, and web sources against the originals, and use logs or traces to verify that the tools were called. Do not infer the number of nights from the itinerary; check the assumptions and fictional nightly estimate stated in the answer.

```powershell
Set-Location $sample
dotnet test .\tests\BusinessTripAssistant.Tests.csproj
```

When finished, individually delete **this sample's** Hosted Agent, Toolbox, and MCP connection from the existing project. Review and remove the roles granted on the existing Foundry account. Then verify that the dedicated resource group contains no other resources before deleting it. Do not delete the existing Foundry project or models. Do not use `azd down` without reviewing its effects, because it might affect shared resources.

## References

- [Blob knowledge source](https://learn.microsoft.com/azure/search/agentic-knowledge-source-how-to-blob)
- [Hosted Agent with Foundry IQ](https://learn.microsoft.com/azure/foundry/agents/quickstarts/quickstart-foundry-iq-hosted-agent)
- [Use a Toolbox with a Hosted Agent](https://learn.microsoft.com/azure/foundry/agents/how-to/tools/use-toolbox-hosted-agent)
