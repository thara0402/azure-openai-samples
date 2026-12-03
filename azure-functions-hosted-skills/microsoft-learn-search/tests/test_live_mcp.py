"""Optional live MCP test with a simulated model and no Foundry credentials."""

import json
import os
import unittest
from types import SimpleNamespace
from unittest.mock import AsyncMock, patch

from agent_framework import BaseChatClient, ChatResponse, Content, FunctionInvocationLayer, Message
from azure_functions_agents.harness._provider_config import InferenceTarget
from azure_functions_agents.harness.agent_framework import _maf_execution
from azure_functions_agents.harness.agent_framework._maf_mcp import _MAF_MCP_TOOLS_CACHE

from test_learn_search import microsoft_learn_search
from function_app import _search_results


class SearchModel(FunctionInvocationLayer, BaseChatClient):
    def __init__(self):
        super().__init__()
        self.calls = 0
        self.source = None

    def _inner_get_response(self, *, messages, stream, options, **kwargs):
        async def respond():
            self.calls += 1
            if self.calls == 1:
                content = Content.from_function_call(
                    "search-1", "microsoft_docs_search",
                    arguments={"query": "Azure Functions Flex Consumption plan"},
                )
                return ChatResponse(messages=Message("assistant", [content]), finish_reason="tool_calls")
            if self.calls == 2:
                results = [item.result for message in messages for item in message.contents
                           if item.type == "function_result" and item.call_id == "search-1"]
                entries = _search_results(results[0])
                self.source = next({"title": entry["title"], "url": entry["contentUrl"]}
                                   for entry in entries
                                   if entry["contentUrl"].startswith("https://learn.microsoft.com/"))
                content = Content.from_function_call(
                    "fetch-1", "microsoft_docs_fetch", arguments={"url": self.source["url"]}
                )
                return ChatResponse(messages=Message("assistant", [content]), finish_reason="tool_calls")
            return ChatResponse(messages=Message("assistant", [Content.from_text(
                json.dumps({"answer": "Microsoft Learn のドキュメントを参照しました。",
                            "sources": [self.source]}, ensure_ascii=False)
            )]))

        return respond()


@unittest.skipUnless(os.environ.get("LEARN_MCP_LIVE") == "1", "Set LEARN_MCP_LIVE=1 for live MCP")
class LiveMcpTests(unittest.IsolatedAsyncioTestCase):
    async def test_real_search_through_hosted_skill(self):
        client = SearchModel()
        request = SimpleNamespace(json=AsyncMock(return_value={"question": "Flex Consumption"}))
        with patch.object(_maf_execution, "build_chat_client", return_value=(client, InferenceTarget())), \
             patch.object(_maf_execution, "_build_history_provider", return_value=None):
            try:
                response = await microsoft_learn_search(request)
            finally:
                for _, tool in list(_MAF_MCP_TOOLS_CACHE.values()):
                    await tool.close()
        self.assertEqual(response.status_code, 200)
        self.assertEqual(client.calls, 3)
        self.assertEqual(json.loads(response.body)["sources"], [client.source])


if __name__ == "__main__":
    unittest.main()
