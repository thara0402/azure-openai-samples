"""Validation and tool-evidence tests for the Learn search API."""

import json
import os
import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock

src = Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(src))
os.environ.setdefault("AZURE_FUNCTIONS_AGENTS_APP_ROOT", str(src))
os.environ.setdefault("FOUNDRY_MODEL", "test-model")
os.environ.setdefault("AZURE_OPENAI_ENDPOINT", "https://example.openai.azure.com")
os.environ.setdefault("AZURE_OPENAI_DEPLOYMENT", "test-model")

from function_app import app, microsoft_learn_search, verified_response


URL = "https://learn.microsoft.com/en-us/azure/azure-functions/flex-consumption-plan"
TITLE = "Azure Functions Flex Consumption plan hosting"
RESULT = json.dumps({"results": [{"title": TITLE, "contentUrl": URL, "content": "Flex Consumption"}]})
SEARCH = {"tool_name": "microsoft_docs_search", "success": True, "result": RESULT}
OUTPUT = {"answer": "Flex Consumption は Azure Functions のプランです。", "sources": [
    {"title": TITLE, "url": URL}
]}


class EvidenceTests(unittest.TestCase):
    def test_accepts_search_and_optional_fetch(self):
        fetch = {"tool_name": "microsoft_docs_fetch", "success": True,
                 "arguments": {"url": URL}, "result": "# " + TITLE}
        self.assertEqual(verified_response([SEARCH, fetch], json.dumps(OUTPUT)), OUTPUT)
        self.assertEqual(verified_response([{**SEARCH, "result": RESULT + "\n" + RESULT}],
                                           json.dumps(OUTPUT)), OUTPUT)

    def test_rejects_missing_failed_or_incomplete_calls(self):
        for calls in ([], [{**SEARCH, "success": False}], [{**SEARCH, "result": None}],
                      [SEARCH, {"tool_name": "microsoft_docs_fetch", "success": False}],
                      [{**SEARCH, "result": '{"isError": true}'}],
                      [{**SEARCH, "success": True, "result": "Error: search failed"}],
                      [SEARCH, {"tool_name": "microsoft_docs_fetch", "success": True,
                                "arguments": {"url": URL}, "result": "Error: fetch failed"}]):
            with self.subTest(calls=calls), self.assertRaises(ValueError):
                verified_response(calls, json.dumps(OUTPUT))

    def test_rejects_fabricated_sources(self):
        for source in ({"title": TITLE, "url": URL + "-fabricated"},
                       {"title": "架空のタイトル", "url": URL},
                       {"title": TITLE, "url": "https://example.com/doc"}):
            with self.subTest(source=source), self.assertRaises(ValueError):
                verified_response([SEARCH], json.dumps({**OUTPUT, "sources": [source]}))

    def test_empty_sources_cannot_return_an_unverified_answer(self):
        result = verified_response([SEARCH], json.dumps({"answer": "架空の回答", "sources": []}))
        self.assertIn("十分な根拠を確認できませんでした", result["answer"])

    def test_empty_search_results_are_supported(self):
        result = verified_response([{**SEARCH, "result": '{"results": []}'}],
                                   json.dumps({"answer": "情報なし", "sources": []}))
        self.assertIn("十分な根拠を確認できませんでした", result["answer"])


class HandlerTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.skill = SimpleNamespace(run=AsyncMock(return_value=SimpleNamespace(
            content=json.dumps(OUTPUT), tool_calls=[SEARCH],
        )))
        self.handler = microsoft_learn_search._function.get_user_function().__wrapped__

    def test_route_and_auth(self):
        bindings = json.loads(app.get_functions()[0].get_function_json())["bindings"]
        self.assertEqual((bindings[0]["route"], bindings[0]["authLevel"]),
                         ("microsoft-learn-search", "FUNCTION"))

    async def test_valid_request(self):
        request = SimpleNamespace(json=AsyncMock(return_value={"question": "プランについて"}))
        response = await self.handler(request, self.skill)
        self.assertEqual(response.status_code, 200)
        self.assertEqual(json.loads(response.body), OUTPUT)

    async def test_invalid_requests_do_not_invoke_agent(self):
        for body in ({}, {"question": ""}, {"question": "  \n"}, {"question": 5},
                     {"question": "x", "extra": 1}, {"question": "x" * 2001}, []):
            request = SimpleNamespace(json=AsyncMock(return_value=body))
            with self.subTest(body=body):
                response = await self.handler(request, self.skill)
                self.assertEqual(response.status_code, 400)
        self.skill.run.assert_not_awaited()

    async def test_invalid_json_and_failed_search(self):
        request = SimpleNamespace(json=AsyncMock(side_effect=ValueError()))
        self.assertEqual((await self.handler(request, self.skill)).status_code, 400)
        request = SimpleNamespace(json=AsyncMock(return_value={"question": "質問"}))
        self.skill.run.return_value.tool_calls = [{**SEARCH, "success": False}]
        response = await self.handler(request, self.skill)
        self.assertEqual(response.status_code, 502)
        self.assertNotIn("answer", json.loads(response.body))


if __name__ == "__main__":
    unittest.main()
