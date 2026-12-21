"""First aid topic (pervaya_pomosch): sources and questions. Run: python -m unittest discover -s scripts/tests"""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(SCRIPTS))
from common import (  # noqa: E402
    FIRST_AID_DOCS, build_first_aid_index, first_aid_doc, load_config, load_questions, split_refs,
)

INDEX = build_first_aid_index()
QUESTIONS = [q for q in load_questions() if q["topic"] == "pervaya_pomosch"]


class Sources(unittest.TestCase):
    def test_index_has_the_points_the_questions_rely_on(self):
        self.assertIn("бір сызықта", INDEX["ДСМ-269 Стандарт, 8"])
        self.assertIn("10-15 минут", INDEX["ДСМ-269 Стандарт, 7 3)"])
        self.assertIn("103 нөмірі", INDEX["ДСМ-269 Қағидалар, 16"])
        self.assertIn("Құтқару көрпесі", INDEX["ДСМ-118 Құрамы, 14"])

    def test_nested_lists_of_point_8_are_not_subpoints(self):
        subs = sorted(k for k in INDEX if k.startswith("ДСМ-269 Стандарт, 8 "))
        self.assertEqual(subs, ["ДСМ-269 Стандарт, 8 1)", "ДСМ-269 Стандарт, 8 2)"])

    def test_every_prefix_maps_to_a_document(self):
        for key in INDEX:
            self.assertIn(first_aid_doc(key), FIRST_AID_DOCS.values(), key)


class Questions(unittest.TestCase):
    def test_minimum_count(self):
        minimum = load_config()["topic_min_questions"]["pervaya_pomosch"]
        ok = [q for q in QUESTIONS if q["status"] == "ok"]
        self.assertGreaterEqual(len(ok), minimum)

    def test_every_rule_ref_exists_in_the_source_and_its_document_is_named(self):
        for q in QUESTIONS:
            docs = split_refs(q["source_doc"])
            for r in split_refs(q["rule_ref"]):
                self.assertIn(r, INDEX, f"{q['id']}: {r}")
                self.assertIn(first_aid_doc(r), docs, f"{q['id']}: {r}")

    def test_excluded_material_is_not_asked(self):
        # activated charcoal (medicine), p. 5 3) (contradictory), p. 6 3) (no predicate in Kazakh), p. 14 (chest pain)
        for q in QUESTIONS:
            text = " ".join([q["question"], *q["options"], q["explanation"]]).lower()
            self.assertNotIn("көмір", text, q["id"])
            self.assertNotIn("дефибриллятор", text, q["id"])
            for r in split_refs(q["rule_ref"]):
                self.assertNotIn(r, ("ДСМ-269 Стандарт, 5 3)", "ДСМ-269 Стандарт, 6 3)", "ДСМ-269 Стандарт, 14",
                                     "ДСМ-269 Стандарт, 10 1)", "ДСМ-269 Стандарт, 10 2)"), q["id"])


if __name__ == "__main__":
    unittest.main()
