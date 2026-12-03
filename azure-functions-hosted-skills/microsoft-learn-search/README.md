# Microsoft Learn Search API

This sample uses Azure Functions hosted skills and the public Microsoft Learn MCP server.
It accepts questions at HTTP POST `/api/microsoft-learn-search`, searches Learn, and answers in Japanese.
It also fetches pages when search results are insufficient. No MCP server setup or MCP credentials are required.

```text
HTTP POST -> Hosted Skill -> Microsoft Learn MCP (search / fetch)
                         -> Japanese answer and sources (JSON)
```

```json
{"question":"Azure Functions の Flex Consumption プランについて教えて"}
```

The response has the form `{"answer":"<Japanese answer>","sources":[{"title":"<document title>","url":"https://learn.microsoft.com/..."}]}`.
When no relevant information is found, `sources` is empty and the answer says so. When information is insufficient, the answer states that limitation.
Actual answers and sources vary with the search results and model.

## Configuration and behavior

- [mcp.json](src/mcp.json), in the Functions project root, enables only `microsoft_docs_search` and
  `microsoft_docs_fetch` over `http` (Streamable HTTP) at `https://learn.microsoft.com/api/mcp`.
  See the [Learn MCP overview](https://learn.microsoft.com/training/support/mcp),
  [tool names](https://learn.microsoft.com/training/support/mcp-developer-reference), and
  [Hosted Skills MCP configuration](https://learn.microsoft.com/azure/azure-functions/functions-hosted-skills-reference#mcp-server-configuration-mcpjson).
- The `input_schema` and `response_schema` in the [agent definition](src/microsoft-learn-search.agent.md) use JSON Schema.
  The HTTP trigger in [function_app.py](src/function_app.py) invokes the agent through a
  [Hosted Skill binding](https://learn.microsoft.com/azure/azure-functions/functions-hosted-skills-bindings)
  so that it can check tool-call evidence.
- `question` must be a nonblank string of 1–2,000 characters. Extra properties or invalid JSON return HTTP 400.
  A missing, failed, or incomplete search call, or unverifiable sources, returns HTTP 502.
  Model and connection exceptions are not treated as successful answers. The handler checks that each source URL
  appears in the search results and its title matches that result or the fetched page heading. If result or page
  formats change, the handler may return HTTP 502 as a precaution. These checks do not guarantee semantic accuracy.

Hosted Skills is in preview. MCP is free and requires no authentication, but Functions, storage, and the Foundry model require separate access and incur charges.

## Prerequisites

- Python 3.13, Azure Functions Core Tools 4.x, Azurite, Azure CLI, and Azure Developer CLI (`azd`).
- An accessible Microsoft Foundry project and model, with the required permissions.
- To deploy to Azure, a subscription with permission to create resources and role assignments.
- To use the sample requests, the VS Code REST Client extension.

## Deploy to Azure

Run these commands in PowerShell from the sample directory. Check region and model availability and quota first.

```powershell
cd azure-functions-hosted-skills\microsoft-learn-search
az login
azd auth login
az account set --subscription "<subscription-id>"
azd env new learn-search-demo
azd env set AZURE_SUBSCRIPTION_ID "<subscription-id>"
azd env set AZURE_LOCATION eastus2
azd provision --preview
azd up
```

As in the original sample, deployment creates a Flex Consumption Function App, storage, Foundry, a managed identity,
Application Insights, and other resources. See [main.parameters.json](infra/main.parameters.json) for model defaults
and configurable parameters. Use `azd deploy` after code-only changes.

## Run locally

1. Sign in with `az login` using an account with Foundry access, and start Azurite.
   For example, with Docker Desktop, run this in a separate terminal:

   ```powershell
   docker run --rm -it -p 10000:10000 -p 10001:10001 -p 10002:10002 -v c:/azurite:/data mcr.microsoft.com/azure-storage/azurite:3.38.0
   ```
2. Create `src\local.settings.json` or add the required values to it. Do not commit secrets to Git.

   ```json
   {
     "IsEncrypted": false,
     "Values": {
       "FUNCTIONS_WORKER_RUNTIME": "python",
       "AzureWebJobsStorage": "UseDevelopmentStorage=true",
       "AZURE_FUNCTIONS_AGENTS_PROVIDER": "foundry",
       "FOUNDRY_PROJECT_ENDPOINT": "https://<foundry-account>.services.ai.azure.com/api/projects/<project>",
       "FOUNDRY_MODEL": "<model-deployment-name>"
     }
   }
   ```

3. Run the following from the project root:

   ```powershell
   cd src
   python -m venv .venv
   .venv\Scripts\Activate.ps1
   pip install -r requirements.txt
   func start
   ```

4. Send the Local request in [microsoft-learn-search.http](src/microsoft-learn-search.http).
   A function key is normally not required locally. Stop Functions and Azurite when finished.

## Tests

From the project root, run the tests in a Python environment with the `src` dependencies installed:

```powershell
python -m unittest discover -s tests -v
```

To test search, fetch, and source verification against the real MCP server with a simulated model,
set `$env:LEARN_MCP_LIVE = "1"` and run the same command.

To also run the HTTP integration test, set the full URL of the running API. For Azure, also set a function key.
This test accesses Learn MCP and the model; results vary.

```powershell
$env:LEARN_SEARCH_URL = "http://localhost:7071/api/microsoft-learn-search"
# Azure only: $env:AZURE_FUNCTION_KEY = "<function-key>"
python -m unittest discover -s tests -v
```

For the Azure REST Client request, set `AZURE_FUNCTION_URL` and `AZURE_FUNCTION_KEY` in `src\.env`.
The key is not encrypted; do not share or commit it.

## Troubleshooting and cleanup

- 401: Check the function key and `x-functions-key` header.
- 502: Check Functions logs or Application Insights for MCP communication or evidence verification failures.
- Model connection failure: Check the Foundry endpoint, model name, sign-in, and access permissions.
- Remove an unneeded Azure environment with `azd down`. Verify the target environment and resources before deletion.
