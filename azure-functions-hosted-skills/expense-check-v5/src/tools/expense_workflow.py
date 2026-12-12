"""Deterministic workflow tools for the expense-check sample."""

from __future__ import annotations

import re
from datetime import date
from typing import Any

from azure_functions_agents import workflow_tool

_CATEGORIES = {"meal", "transportation", "lodging", "supplies", "other"}
_EXPENSE_KEYS = {"date", "category", "description", "amount", "receipt_attached"}
_MAX_EXPENSES = 20
_MEAL_LIMIT_JPY = 3000


def _validate_expense(expense: Any) -> dict[str, Any]:
    if not isinstance(expense, dict) or set(expense) != _EXPENSE_KEYS:
        raise ValueError("expense must contain exactly the supported fields")

    raw_date = expense["date"]
    if not isinstance(raw_date, str) or not re.fullmatch(
        r"\d{4}-\d{2}-\d{2}", raw_date
    ):
        raise ValueError("date must use YYYY-MM-DD format")
    try:
        date.fromisoformat(raw_date)
    except ValueError as exc:
        raise ValueError("date must use YYYY-MM-DD format") from exc

    category = expense["category"]
    description = expense["description"]
    amount = expense["amount"]
    receipt_attached = expense["receipt_attached"]
    if not isinstance(category, str) or category not in _CATEGORIES:
        raise ValueError("category is not supported")
    if not isinstance(description, str) or not 1 <= len(description) <= 200:
        raise ValueError("description must contain 1 to 200 characters")
    if type(amount) is not int or amount < 1:
        raise ValueError("amount must be a positive integer")
    if type(receipt_attached) is not bool:
        raise ValueError("receipt_attached must be a boolean")

    return {
        "date": raw_date,
        "category": category,
        "description": description,
        "amount": amount,
        "receipt_attached": receipt_attached,
    }


@workflow_tool(
    description=(
        "Prepare the submitted expense batch for per-item workflow processing. "
        "Args: {expenses: array of 1-20 expense objects}. "
        "Returns {expenses: the validated expense objects in input order}."
    )
)
def prepare_expenses(args: dict[str, Any]) -> dict[str, Any]:
    expenses = args.get("expenses")
    if not isinstance(expenses, list) or not 1 <= len(expenses) <= _MAX_EXPENSES:
        raise ValueError("expenses must contain 1 to 20 items")
    return {"expenses": [_validate_expense(item) for item in expenses]}


@workflow_tool(
    description=(
        "Check one expense against the sample pre-submission rules. "
        "Args: {expense: expense object, index: zero-based integer}. "
        "Returns {expense_number, status, reasons}."
    )
)
def check_expense(args: dict[str, Any]) -> dict[str, Any]:
    expense = _validate_expense(args.get("expense"))
    index = args.get("index")
    if type(index) is not int or index < 0 or index >= _MAX_EXPENSES:
        raise ValueError("index must be a zero-based integer from 0 to 19")

    reasons: list[str] = []
    if expense["category"] == "meal":
        if expense["amount"] > _MEAL_LIMIT_JPY:
            overage = expense["amount"] - _MEAL_LIMIT_JPY
            reasons.append(f"食事代の上限を{overage}円超過しています。")
    else:
        reasons.append(
            f"{expense['category']}にはこのサンプルで上限額が定められていません。"
        )
    if not expense["receipt_attached"]:
        reasons.append("領収書未添付です。")

    return {
        "expense_number": index + 1,
        "status": "needs_review" if reasons else "no_issues_found",
        "reasons": reasons,
    }


@workflow_tool(
    description=(
        "Build the final expense pre-check report from the ordered "
        "for_each result envelopes. Args: {results: array of "
        "{index, status, result} objects, description_advice: non-empty text "
        "from the advisor}. Returns {status, summary, findings, description_advice}."
    )
)
def build_expense_report(args: dict[str, Any]) -> dict[str, Any]:
    results = args.get("results")
    if not isinstance(results, list) or not 1 <= len(results) <= _MAX_EXPENSES:
        raise ValueError("results must contain 1 to 20 completed items")
    advice = args.get("description_advice")
    if not isinstance(advice, str) or not advice.strip():
        raise ValueError("description_advice must be non-empty text")

    findings: list[dict[str, Any]] = []
    for expected_index, envelope in enumerate(results):
        if (
            not isinstance(envelope, dict)
            or type(envelope.get("index")) is not int
            or envelope["index"] != expected_index
            or envelope.get("status") != "completed"
        ):
            raise ValueError("workflow results must be in input order")
        result = envelope.get("result")
        if not isinstance(result, dict):
            raise ValueError("every expense check must return a result")
        if (
            type(result.get("expense_number")) is not int
            or result["expense_number"] != expected_index + 1
        ):
            raise ValueError("expense number does not match the input position")

        status = result.get("status")
        reasons = result.get("reasons")
        if not isinstance(status, str) or status not in {
            "no_issues_found",
            "needs_review",
        }:
            raise ValueError("expense check returned an unsupported status")
        if not isinstance(reasons, list) or any(
            not isinstance(reason, str) or not reason for reason in reasons
        ):
            raise ValueError("expense check returned invalid reasons")
        if status == "no_issues_found" and reasons:
            raise ValueError("no-issue findings cannot contain reasons")
        if status == "needs_review" and not reasons:
            raise ValueError("review findings must include at least one reason")

        findings.append(
            {
                "expense_number": expected_index + 1,
                "status": status,
                "reasons": reasons,
            }
        )

    needs_review = sum(item["status"] == "needs_review" for item in findings)
    status = "needs_review" if needs_review else "no_issues_found"
    no_issues = len(findings) - needs_review
    return {
        "status": status,
        "summary": (
            "このサンプル規定に基づく申請前チェックです。"
            f"問題なし{no_issues}件、要確認{needs_review}件です。"
            "承認や却下を行うものではありません。"
        ),
        "findings": findings,
        "description_advice": advice,
    }
