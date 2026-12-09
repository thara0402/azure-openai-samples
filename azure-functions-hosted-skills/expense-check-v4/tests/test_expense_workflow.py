import unittest

from src.tools.expense_workflow import (
    build_expense_report,
    check_expense,
    prepare_expenses,
)


class ExpenseWorkflowTests(unittest.TestCase):
    def setUp(self):
        self.expenses = [
            {
                "date": "2026-11-20",
                "category": "meal",
                "description": "昼食",
                "amount": 2400,
                "receipt_attached": True,
            },
            {
                "date": "2026-11-21",
                "category": "meal",
                "description": "夕食",
                "amount": 3800,
                "receipt_attached": False,
            },
        ]

    def test_prepare_expenses_preserves_items_in_order(self):
        self.assertEqual(
            prepare_expenses({"expenses": self.expenses})["expenses"],
            self.expenses,
        )

    def test_prepare_expenses_rejects_empty_or_invalid_batch(self):
        for expenses in ([], self.expenses * 26, [{"amount": 1}]):
            with self.subTest(expenses=expenses):
                with self.assertRaises(ValueError):
                    prepare_expenses({"expenses": expenses})

    def test_prepare_expenses_accepts_the_maximum_batch_size(self):
        prepared = prepare_expenses({"expenses": self.expenses * 25})
        self.assertEqual(len(prepared["expenses"]), 50)

    def test_check_expense_applies_sample_rules(self):
        first = check_expense({"expense": self.expenses[0], "index": 0})
        second = check_expense({"expense": self.expenses[1], "index": 1})

        self.assertEqual(
            first,
            {
                "expense_number": 1,
                "status": "no_issues_found",
                "reasons": [],
            },
        )
        self.assertEqual(
            second,
            {
                "expense_number": 2,
                "status": "needs_review",
                "reasons": [
                    "食事代の上限を800円超過しています。",
                    "領収書未添付です。",
                ],
            },
        )

    def test_non_meal_without_sample_limit_needs_review(self):
        expense = {
            **self.expenses[0],
            "category": "transportation",
        }
        result = check_expense({"expense": expense, "index": 0})
        self.assertEqual(result["status"], "needs_review")
        self.assertIn("上限額が定められていません", result["reasons"][0])

    def test_report_aggregates_findings_and_preserves_input_order(self):
        results = [
            {"index": 0, "status": "completed", "result": check_expense(
                {"expense": self.expenses[0], "index": 0}
            )},
            {"index": 1, "status": "completed", "result": check_expense(
                {"expense": self.expenses[1], "index": 1}
            )},
        ]
        report = build_expense_report({"results": results})

        self.assertEqual(report["status"], "needs_review")
        self.assertEqual(
            [item["expense_number"] for item in report["findings"]],
            [1, 2],
        )
        self.assertIn("問題なし1件、要確認1件", report["summary"])

    def test_report_rejects_missing_or_reordered_results(self):
        result = check_expense({"expense": self.expenses[0], "index": 0})
        cases = [
            [],
            [{"index": 1, "status": "completed", "result": result}],
            [{"index": 0, "status": "completed", "result": None}],
        ]
        for results in cases:
            with self.subTest(results=results):
                with self.assertRaises(ValueError):
                    build_expense_report({"results": results})


if __name__ == "__main__":
    unittest.main()
