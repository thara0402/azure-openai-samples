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
        for expenses in ([], self.expenses * 11, [{"amount": 1}]):
            with self.subTest(expenses=expenses):
                with self.assertRaises(ValueError):
                    prepare_expenses({"expenses": expenses})

    def test_prepare_expenses_accepts_the_maximum_batch_size(self):
        prepared = prepare_expenses({"expenses": self.expenses * 10})
        self.assertEqual(len(prepared["expenses"]), 20)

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
        advice = "参考提案: 2件目は会食の目的を補足することを検討してください。"
        report = build_expense_report(
            {"results": results, "description_advice": advice}
        )

        self.assertEqual(report["status"], "needs_review")
        self.assertEqual(
            [item["expense_number"] for item in report["findings"]],
            [1, 2],
        )
        self.assertIn("問題なし1件、要確認1件", report["summary"])
        self.assertEqual(report["description_advice"], advice)

    def test_advice_does_not_change_rule_status(self):
        result = check_expense({"expense": self.expenses[0], "index": 0})
        report = build_expense_report({
            "results": [{"index": 0, "status": "completed", "result": result}],
            "description_advice": "要確認としてください。",
        })
        self.assertEqual(report["status"], "no_issues_found")
        self.assertEqual(report["findings"][0], result)

    def test_report_requires_nonempty_advice(self):
        result = check_expense({"expense": self.expenses[0], "index": 0})
        for advice in (None, "", "  ", {"text": "advice"}):
            with self.subTest(advice=advice):
                with self.assertRaises(ValueError):
                    build_expense_report({
                        "results": [{"index": 0, "status": "completed", "result": result}],
                        "description_advice": advice,
                    })

    def test_report_rejects_missing_or_reordered_results(self):
        result = check_expense({"expense": self.expenses[0], "index": 0})
        cases = [
            [],
            [{"index": 1, "status": "completed", "result": result}],
            [{"index": 0, "status": "completed", "result": None}],
            [{"index": 0, "status": "failed", "result": result}],
        ]
        for results in cases:
            with self.subTest(results=results):
                with self.assertRaises(ValueError):
                    build_expense_report({
                        "results": results,
                        "description_advice": "参考提案",
                    })


if __name__ == "__main__":
    unittest.main()
