"""rule_text: the official text of every rule_ref (used by the contact sheets and the reviewers' material)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from common import build_ref_index, rule_text  # noqa: E402


class RuleTextTests(unittest.TestCase):
    def test_every_valid_ref_has_text(self):
        missing = sorted(r for r in build_ref_index() if not rule_text(r))
        self.assertEqual(missing, [])

    def test_point_subpoint_sign_marking(self):
        self.assertTrue(rule_text("п. 23").startswith("23. "))
        self.assertTrue(rule_text("п. 36 3)").startswith("3) "))
        self.assertNotIn("4) ", rule_text("п. 36 3)"))
        self.assertTrue(rule_text("п. 2 33)").startswith("33) жол қиылысы"))
        self.assertTrue(rule_text("п. 73 2)").startswith("2. "))       # subpoints numbered "1.", "2."
        self.assertIn("Тоқтау сызығы", rule_text("1-қосымша, 5.33"))
        self.assertIn("зебра", rule_text("2-қосымша, 1.14.1"))

    def test_point_does_not_run_into_the_next(self):
        self.assertNotIn("\n24. ", rule_text("п. 23"))

    def test_unknown(self):
        self.assertEqual(rule_text("п. 999"), "")
        self.assertEqual(rule_text("что-то"), "")


if __name__ == "__main__":
    unittest.main()
