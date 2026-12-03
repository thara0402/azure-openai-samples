"""Optional HTTP integration test against a running Learn search app."""

import json
import os
import unittest
from urllib.request import Request, urlopen


URL = os.environ.get("LEARN_SEARCH_URL")


@unittest.skipUnless(URL, "Set LEARN_SEARCH_URL to a running API endpoint")
class LearnSearchIntegrationTests(unittest.TestCase):
    def test_flex_consumption(self):
        headers = {"Content-Type": "application/json"}
        if key := os.environ.get("AZURE_FUNCTION_KEY"):
            headers["x-functions-key"] = key
        request = Request(URL, data=json.dumps({
            "question": "Azure Functions の Flex Consumption プランについて教えて"
        }, ensure_ascii=False).encode("utf-8"), headers=headers, method="POST")
        with urlopen(request, timeout=180) as response:
            result = json.load(response)
        self.assertTrue(result["answer"].strip())
        self.assertTrue(result["sources"])
        for source in result["sources"]:
            self.assertTrue(source["title"].strip())
            self.assertTrue(source["url"].startswith("https://learn.microsoft.com/"))


if __name__ == "__main__":
    unittest.main()
