# Expense Check with Dynamic Workflows

This sample builds on [expense-check](../expense-check/) and demonstrates the
Dynamic Workflows feature of Azure Functions Hosted Skills. An HTTP request
submits 1–50 expense items. The agent starts a workflow, which checks each item
in parallel and builds a Japanese pre-submission report. It does not approve,
reject, or pay expenses.

```text
HTTP POST /api/expense-check
  -> agent starts a Dynamic Workflow and returns its workflow ID
  -> Durable Functions runs one check task per expense in parallel
  -> a final task combines the findings
  -> the client retrieves the completed report asynchronously
```

The workflow uses one new Python module with three `@workflow_tool` handlers:
`prepare_expenses`, `check_expense`, and `build_expense_report`. The sample
keeps the v1 request shape and sample rules, but moves the rule checks into a
deterministic tool so each workflow activity has a single, reproducible
responsibility. It does not depend on the reusable Skill or total-calculation
tool from later samples.

## What this sample demonstrates

- `workflows.enabled: true` enables Dynamic Workflows for the agent.
- Built-in chat UI and chat API endpoints are enabled, but MCP exposure is
  disabled because this sample does not need it. This avoids requiring the
  `mcpToolTrigger` binding in the Functions extension bundle.
- `for_each` expands the expense array into one workflow task per item.
- Independent checks fan out in parallel; the report task waits for all of
  them and consumes the ordered result envelopes (fan-in).
- `start_workflow` is asynchronous: the HTTP invocation returns a workflow ID,
  not the completed findings. The workflow continues if the caller disconnects.
- The final workflow task returns the same `status` and `findings` shape as v1.

The request schema accepts 1–50 items. Meal expenses up to 3,000 JPY with a
receipt have no issues. Missing receipts and meals over the limit are flagged.
The sample has no limit for transportation, lodging, supplies, or other
categories, so those items are marked for review rather than assumed compliant.

## Prerequisites

- An Azure subscription and permission to create resources and role assignments.
- [Azure Developer CLI](https://learn.microsoft.com/azure/developer/azure-developer-cli/install-azd) (`azd`) and [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) (`az`).
- Python 3.13.
- [Azure Functions Core Tools 4.x](https://learn.microsoft.com/azure/azure-functions/functions-run-local).
- Docker Desktop to run Azurite and the Durable Task Scheduler emulator locally.
  Azurite is still required for the Functions host's storage.
- A region that supports Functions Flex Consumption, Durable Task Scheduler,
  and the configured Microsoft Foundry model, with sufficient model quota.
- VS Code and the [REST Client extension](https://marketplace.visualstudio.com/items?itemName=humao.rest-client) to send the sample request.

Azure Functions Hosted Skills and Dynamic Workflows are preview features.
Azure resources and model usage incur charges.

## Run locally

From the repository root, switch to the sample directory:

```powershell
cd azure-functions-hosted-skills\expense-check-v4
```

1. Sign in to Azure so the Foundry client can use `DefaultAzureCredential`:

   ```powershell
   az login
   ```

2. Start Azurite in a separate terminal:

   ```powershell
   docker run --rm -it -p 10000:10000 -p 10001:10001 -p 10002:10002 -v c:/azurite:/data mcr.microsoft.com/azure-storage/azurite:3.38.0
   ```

3. Start the Durable Task Scheduler emulator in another terminal and leave it
   running:

   ```powershell
   docker run --rm -it -p 8080:8080 -p 8082:8082 mcr.microsoft.com/dts/dts-emulator:v0.0.9
   ```

   The scheduler listens on port 8080 and its dashboard is available at
   [http://localhost:8082](http://localhost:8082). The emulator exposes the
   `default` task hub. Its workflow history is lost when the container stops.

4. Create `src\local.settings.json` if it does not exist, using the example
   below. If it already exists, preserve your existing settings and add the
   two scheduler entries shown below to its `Values` object. Set the endpoint
   and deployment name for a Foundry model you can access:

   ```json
   {
     "IsEncrypted": false,
     "Values": {
       "FUNCTIONS_WORKER_RUNTIME": "python",
       "AzureWebJobsStorage": "UseDevelopmentStorage=true",
       "DURABLE_TASK_SCHEDULER_CONNECTION_STRING": "Endpoint=http://localhost:8080;Authentication=None",
       "TASKHUB_NAME": "default",
       "AZURE_FUNCTIONS_AGENTS_PROVIDER": "foundry",
       "FOUNDRY_PROJECT_ENDPOINT": "https://<foundry-account>.services.ai.azure.com/api/projects/<project>",
       "FOUNDRY_MODEL": "<model-deployment-name>"
     }
   }
   ```

   The DTS provider is configured in `host.json`. Azure uses a managed
   scheduler rather than the local emulator.
   `local.settings.json` is for local use only. Do not commit credentials.

5. Install dependencies and start the Functions host:

   ```powershell
   cd src
   python -m venv .venv
   .venv\Scripts\Activate.ps1
   pip install -r requirements.txt
   func start
   ```

6. In another terminal, open [expense-check.http](src/expense-check.http) in
   VS Code and send the **Local** request. The initial response acknowledges
   the run and includes its `workflow_id`; it does not contain the final report.

7. For a REST invocation, note the `x-ms-session-id` response header and the
   `workflow_id` in the response body. Use the same session ID to retrieve
   workflow state. To use REST Client, add or update these values in `.env`
   beside [expense-check.http](src/expense-check.http), replacing the
   placeholders with the values from your request:

   ```dotenv
   EXPENSE_SESSION_ID=<session-id>
   EXPENSE_WORKFLOW_ID=<workflow-id>
   ```

   Send the **Local workflow status** request in `expense-check.http`.
   If REST Client displays Japanese text as Unicode escape sequences, enable
   **Rest-client: Decode Escaped Unicode Characters** in VS Code settings
   (`"rest-client.decodeEscapedUnicodeCharacters": true`) and resend the request.
   Check `runtime_status` in the response if the report is not yet available;
   resend the request after completion and inspect the host logs if the workflow
   failed. The agent slug `expense_check` is derived from the `.agent.md` filename.

   To inspect the durable steps, open the emulator dashboard, select the
   `default` task hub, and search for the `workflow_id`. The host output should
   also list `agents_workflow_orchestrator`, `agents_workflow_run_tool`, and
   `agents_workflow_run_sub_agent`.

The sample request has two expenses: a 2,400 JPY meal with a receipt and a
3,800 JPY meal without one. The final report should mark the first as
`no_issues_found` and include both the 800 JPY over-limit and missing-receipt
reasons for the second.

### Try the built-in chat UI

As an alternative to the REST request, while the Functions host is running:

1. Open [http://localhost:7071/agents/expense_check/](http://localhost:7071/agents/expense_check/)
   in a browser. `expense_check` is the slug derived from `expense-check.agent.md`.
2. Enter the following message and select **Send**:

   ```text
   次の経費を申請前チェックしてください。

   1. 2026年11月20日、食事代、昼食、2,400円、領収書あり
   2. 2026年11月21日、食事代、夕食、3,800円、領収書なし
   ```

3. The agent acknowledges the start and returns a workflow ID. Watch the
   progress card until it shows completion; the agent then summarizes the
   result in the chat. The second expense should be marked for review for
   both the 800 JPY overage and the missing receipt.

Stop Functions, the scheduler emulator, and Azurite with `Ctrl+C` in their
respective terminals, then deactivate the virtual environment:

```powershell
deactivate
```

## Deploy to Azure

The following example uses PowerShell. Run it from the repository root,
replacing the subscription ID and environment name with your own values.

```powershell
cd azure-functions-hosted-skills\expense-check-v4

az login
azd auth login

$subscriptionId = "<subscription-id>"
az account set --subscription $subscriptionId

azd env new expense-check-v4-demo
azd env set AZURE_SUBSCRIPTION_ID $subscriptionId
azd env set AZURE_LOCATION eastus2

azd provision --preview
azd up
```

`eastus2` is an example. Choose an allowed region from
[main.bicep](infra/main.bicep) and check model availability and quota. Check
the current Durable Task Scheduler regions with:

```powershell
az provider show --namespace Microsoft.DurableTask --query "resourceTypes[?resourceType=='schedulers'].locations | [0]" --output table
```

`azd up` provisions real Azure resources. The deployment includes a Python
3.13 Functions app, storage, a Microsoft Foundry project and model, managed
identity, a Consumption Durable Task Scheduler with an `expenses` task hub,
Application Insights, and Log Analytics. The scheduler permits public network
access (`0.0.0.0/0`); access to workflow data requires Microsoft Entra ID and
the assigned Durable Task Data Contributor role.

Use `azd deploy` after changing only app code, or `azd provision` after changing
infrastructure. When the environment is no longer needed, verify the target
environment and resources before running `azd down`.

To inspect workflow runs, open the URL returned by
`azd env get-value DTS_DASHBOARD_URL` and search for the workflow ID. The
deploying user is assigned Durable Task Data Contributor on the scheduler.
Role assignments can take several minutes to propagate.

## Test the deployed API

1. In the Azure portal, open the Function App and get a function key for the
   `expense_check` function. A host key also works, but grants access to every
   function in the app.
2. Create or update `.env` beside [expense-check.http](src/expense-check.http):

   ```dotenv
   AZURE_FUNCTION_URL=https://<function-app-name>.azurewebsites.net
   AZURE_FUNCTION_KEY=<function-key>
   ```

   REST Client reads these values for the Azure request. `.env` is excluded
   from Git and Functions deployment, but it is not encrypted. Do not share or
   commit the key.
3. Send the **Azure** request in `expense-check.http`. As with the local call,
   the response acknowledges the workflow start; retrieve the final result
   asynchronously using the returned ID.
4. To send **Azure workflow status**, add or update these `.env` values using
   the session ID response header and workflow ID from the Azure request:

   ```dotenv
   EXPENSE_SESSION_ID=<session-id>
   EXPENSE_WORKFLOW_ID=<workflow-id>
   AZURE_FUNCTION_KEY=<host-key>
   ```

   Both Azure requests read `AZURE_FUNCTION_KEY`. Use a host key to authorize
   both functions with the same value; a function-specific key for
   `expense_check` does not authorize the separate workflow-status function.
   Replace the IDs when switching between local and Azure requests.

## Test and customize

Run the workflow-tool unit tests from the sample directory:

```powershell
python -m unittest discover -s tests -v
```

| What to change | File |
|---|---|
| Workflow opt-in, request schema, and agent planning instructions | [expense-check.agent.md](src/expense-check.agent.md) |
| Per-item validation and report assembly | [expense_workflow.py](src/tools/expense_workflow.py) |
| Shared model configuration and timeout | [agents.config.yaml](src/agents.config.yaml) |
| Infrastructure and Functions settings | [infra](infra/) |
| Runtime and test dependencies | [requirements.txt](src/requirements.txt) |

## Important behavior

- The initial HTTP response is asynchronous. Do not expect it to contain the
  completed findings; use the workflow ID to inspect progress and retrieve the
  final result.
- Each task is designed to be deterministic and side-effect-free, so retries
  do not duplicate external actions. Do not use this sample to approve expenses
  or trigger payments.
- The LLM authors the workflow plan from the submitted batch. The sample is
  intended for synthetic data and demonstrates workflow mechanics, not a
  production expense-control system.
- Dynamic Workflows are experimental. See the
  [workflow documentation](https://azure.github.io/azure-functions-agents-runtime/workflows/)
  for current API details and limits.
