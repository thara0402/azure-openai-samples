import json
import logging
from pathlib import Path
from urllib.parse import urlsplit

import azure.functions as func
import frontmatter
from azurefunctions.extensions.http.fastapi import JSONResponse, Request
from jsonschema import Draft202012Validator

from azure_functions_agents import HostedSkill, HostedSkillFunctionApp

app = HostedSkillFunctionApp()
_agent = frontmatter.load(Path(__file__).with_name("microsoft-learn-search.agent.md"))
_input_validator = Draft202012Validator(_agent["input_schema"])
_response_validator = Draft202012Validator(_agent["response_schema"])
_tools = {"microsoft_docs_search", "microsoft_docs_fetch"}
_no_information = "Microsoft Learn に関連情報が見つからないか、回答に十分な根拠を確認できませんでした。"


def _contains_error(value):
    if isinstance(value, str):
        try:
            value = json.loads(value)
        except ValueError:
            return False
    if isinstance(value, dict):
        return bool(value.get("isError") or value.get("is_error") or value.get("error")) or any(
            _contains_error(item) for item in value.values()
        )
    if isinstance(value, list):
        return any(_contains_error(item) for item in value)
    return False


def _search_results(value):
    if isinstance(value, str):
        decoder = json.JSONDecoder()
        documents = []
        remaining = value.strip()
        while remaining:
            document, end = decoder.raw_decode(remaining)
            documents.append(document)
            remaining = remaining[end:].strip()
    else:
        documents = [value]
    if not documents:
        raise ValueError("Empty search result")
    results = []
    for document in documents:
        if not isinstance(document, dict) or not isinstance(document.get("results"), list):
            raise ValueError("Invalid search result")
        for item in document["results"]:
            if not isinstance(item, dict) or any(
                not isinstance(item.get(key), str) or not item[key].strip()
                for key in ("title", "contentUrl", "content")
            ):
                raise ValueError("Invalid search result entry")
            results.append(item)
    return results


def verified_response(tool_calls, content):
    calls = [call for call in tool_calls if call.get("tool_name") in _tools]
    if not any(call.get("tool_name") == "microsoft_docs_search" for call in calls):
        raise ValueError("A Microsoft Learn search is required")
    if any(call.get("success") is not True or call.get("result") is None
           or _contains_error(call["result"]) for call in calls):
        raise ValueError("A Microsoft Learn tool call failed or did not complete")

    response = json.loads(content)
    if not _response_validator.is_valid(response):
        raise ValueError("Response does not match response_schema")

    search_results = []
    for call in calls:
        if call["tool_name"] != "microsoft_docs_search":
            continue
        search_results.extend(_search_results(call["result"]))

    fetched = {}
    for call in calls:
        if call["tool_name"] != "microsoft_docs_fetch":
            continue
        arguments = call.get("arguments")
        if isinstance(arguments, str):
            arguments = json.loads(arguments)
        if not isinstance(arguments, dict) or not isinstance(arguments.get("url"), str):
            raise ValueError("Invalid fetch arguments")
        url = arguments["url"]
        if not any(item["contentUrl"] == url for item in search_results):
            raise ValueError("Fetched URL was not returned by search")
        result = call["result"]
        if not isinstance(result, str) or not result.lstrip().startswith("# "):
            raise ValueError("Invalid fetched document")
        fetched[url] = result

    for source in response["sources"]:
        url = source["url"]
        parts = urlsplit(url)
        if parts.scheme != "https" or parts.netloc.lower() != "learn.microsoft.com":
            raise ValueError("Source is not a Microsoft Learn URL")
        matching = [item for item in search_results if item["contentUrl"] == url]
        if not matching:
            raise ValueError("Source URL was not returned by search")
        if not any(item["title"] == source["title"] for item in matching) and (
            url not in fetched or fetched[url].lstrip().splitlines()[0] != "# " + source["title"]
        ):
            raise ValueError("Source title was not returned by a tool")

    if not response["sources"]:
        response["answer"] = _no_information
    return response


@app.function_name(name="microsoft_learn_search")
@app.route(route="microsoft-learn-search", methods=["POST"], auth_level=func.AuthLevel.FUNCTION)
@app.hosted_skill(arg_name="skill", agent_name="microsoft_learn_search")
async def microsoft_learn_search(req: Request, skill: HostedSkill) -> JSONResponse:
    try:
        body = await req.json()
    except (ValueError, UnicodeDecodeError):
        return JSONResponse({"error": "Invalid JSON request"}, status_code=400)

    if not _input_validator.is_valid(body):
        return JSONResponse({"error": "Request does not match input_schema"}, status_code=400)

    result = await skill.run(json.dumps(body, ensure_ascii=False))
    try:
        response = verified_response(result.tool_calls, result.content)
    except (ValueError, TypeError, KeyError):
        logging.exception("Microsoft Learn search did not produce verified tool evidence")
        return JSONResponse({"error": "Unable to verify Microsoft Learn search"}, status_code=502)
    return JSONResponse(response)
