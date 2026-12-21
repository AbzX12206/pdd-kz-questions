"""Tests of road sections, panels and question figures (scripts/scenes/section.py, schema.py, validate.py)."""
from __future__ import annotations

import copy
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
sys.path.insert(0, str(ROOT / "scripts" / "scenes"))
sys.path.insert(0, str(ROOT / "scripts"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import render  # noqa: E402
import schema  # noqa: E402
import section  # noqa: E402
import validate  # noqa: E402
from common import build_ref_index  # noqa: E402
from test_scenes import check_subset  # noqa: E402

QUESTIONS = {q["id"]: q for q in json.loads((ROOT / "data" / "questions.json").read_text(encoding="utf-8"))["questions"]}
PANEL_Q = "obshchie-058"     # a question with panels and shuffle_options false
FIG_Q = "perekrestki-121"    # a question with two scene figures

SW, G, SH = {"kind": "sidewalk"}, {"kind": "grass"}, {"kind": "shoulder"}
ALL = {"strips": [SW, {"kind": "bike_path"}, G,
                  {"kind": "carriageway", "lanes": ["S", "S:bike", "N", "N:bus"], "center_line": "double",
                   "edge_lines": True, "arrows": True, "island": {"at": 0}},
                  {"kind": "median", "style": "barrier"}, {"kind": "carriageway", "lanes": ["N"]}, SW,
                  {"kind": "tram", "bed": "level"}, {"kind": "fence"}, {"kind": "railway"}, SH, {"kind": "ground"}],
       "crosswalk": {"at": 0}, "stop": {"strip": 5, "side": "right", "at": 6},
       "vehicles": [{"kind": "bus", "strip": 5, "lane": 1, "at": 4}, {"kind": "tram", "strip": 7, "lane": 2, "at": -3, "heading": "S"},
                    {"kind": "bicycle", "strip": 1, "at": -8, "heading": "N"}],
       "pedestrians": [{"strip": 0, "at": 2, "pos": 0.3, "heading": "E"}]}
PANELS = {
    "schema_version": 1, "question": PANEL_Q, "scene_check": "Проверка всех элементов участка дороги на панелях.",
    "panels": [{"label": "1", "scene_check": "Все элементы участка дороги сразу.", "section": ALL},
               {"label": "2", "scene_check": "Переезд со шлагбаумами и обочины.",
                "section": {"strips": [SH, {"kind": "carriageway", "lanes": ["S", "N"], "lane_line": "solid"},
                                       {"kind": "median", "style": "kerb"}, {"kind": "carriageway", "lanes": ["N"]}, SH],
                            "railway_crossing": {"at": 1, "barrier": "closed"}}},
               {"label": "3", "scene_check": "Газон между проезжими частями.",
                "section": {"strips": [SW, {"kind": "carriageway", "lanes": ["S"]}, {"kind": "median"},
                                       {"kind": "carriageway", "lanes": ["N"]}, SW],
                            "railway_crossing": {"at": 0, "barrier": "open"}}}],
    "scene_verified": False,
}


def errs(scene, name=PANEL_Q, questions=None):
    return schema.check_scene(scene, name, questions or QUESTIONS)


class SectionFormatTests(unittest.TestCase):
    def test_full_panels_scene_is_valid_and_in_the_subset(self):
        self.assertEqual(errs(PANELS), [])
        svg = render.render(PANELS)
        check_subset(self, svg)
        self.assertEqual(svg, render.render(copy.deepcopy(PANELS)))
        for n in (2, 4):
            sc = copy.deepcopy(PANELS)
            sc["panels"] = [copy.deepcopy(p) for p in (sc["panels"] * 2)[:n]]
            for i, p in enumerate(sc["panels"]):
                p["label"] = str(i + 1)
            self.assertEqual(errs(sc), [], n)
            check_subset(self, render.render(sc))

    def test_panel_captions_are_digits(self):
        svg = render.render(PANELS)
        for k in ("1", "2", "3"):
            self.assertIn(f'fill="#111111">{k}</text>', svg)

    def test_panel_labels_in_order(self):
        sc = copy.deepcopy(PANELS)
        sc["panels"][0]["label"], sc["panels"][1]["label"] = "2", "1"
        self.assertTrue(any("1..3 in order" in e for e in errs(sc)))

    def test_panels_need_fixed_order(self):
        qs = dict(QUESTIONS)
        qs[PANEL_Q] = {k: v for k, v in QUESTIONS[PANEL_Q].items() if k != "shuffle_options"}
        self.assertTrue(any("shuffle_options false" in e for e in errs(PANELS, questions=qs)))

    def test_one_kind_of_scene(self):
        sc = copy.deepcopy(PANELS)
        sc["road"] = {"type": "cross", "arms": {"N": {}, "E": {}, "S": {}, "W": {}}}
        self.assertTrue(any("exactly one of" in e for e in errs(sc)))

    def test_section_is_a_figure_with_its_file_name(self):
        sc = {"schema_version": 1, "question": FIG_Q, "scene_check": "Один участок дороги как рисунок.",
              "section": {"strips": [SW, {"kind": "carriageway", "lanes": ["S", "N"]}, SW]}, "scene_verified": False}
        self.assertTrue(any("set figure" in e for e in errs(sc, FIG_Q)))
        sc["figure"] = "1"
        self.assertTrue(any("differs from" in e for e in errs(sc, FIG_Q)))
        self.assertEqual(errs(sc, f"{FIG_Q}-1"), [])
        sc["figure"] = "3"
        self.assertTrue(any("no figure 3" in e for e in errs(sc, f"{FIG_Q}-3")))

    def test_strip_references_and_kinds(self):
        bad = [
            ({"stop": {"strip": 0}}, "is not a carriageway"),
            ({"stop": {"strip": 1, "side": "left"}, "strips": [G, {"kind": "carriageway", "lanes": ["S"]}, SW]}, "shelter"),
            ({"vehicles": [{"kind": "car", "strip": 9}]}, "does not exist"),
            ({"vehicles": [{"kind": "tram", "strip": 1}]}, "tram"),
            ({"vehicles": [{"kind": "car", "strip": 0}]}, "vehicles stand on"),
            ({"vehicles": [{"kind": "car", "strip": 1, "lane": 3}]}, "lane 3"),
            ({"vehicles": [{"kind": "car", "strip": 1, "at": 14}]}, "inside its panel"),
            ({"vehicles": [{"kind": "car", "strip": 1}, {"kind": "car", "strip": 1, "at": 2}]}, "overlap"),
            ({"strips": [SW, {"kind": "carriageway", "lanes": ["N", "S"]}, SW]}, "south come first"),
            ({"strips": [SW, {"kind": "carriageway", "lanes": ["S"], "width": 4}, SW]}, "no width"),
            ({"strips": [{"kind": "sidewalk", "style": "kerb"}, {"kind": "carriageway", "lanes": ["S", "N"]}]}, "only for a median"),
            ({"strips": [{"kind": "grass", "lanes": ["S"]}, {"kind": "carriageway", "lanes": ["S", "N"]}]}, "only for a carriageway"),
            ({"strips": [SW, {"kind": "carriageway", "lanes": ["S", "S"], "island": {}}]}, "both directions"),
            ({"railway_crossing": {"at": 5, "barrier": "open"}}, "1.5 m"),
        ]
        for patch, expect in bad:
            sc = copy.deepcopy(PANELS)
            sec = {"strips": [SW, {"kind": "carriageway", "lanes": ["S", "N"]}, SW]}
            sec.update(patch)
            sc["panels"][1]["section"] = sec
            self.assertTrue(any(expect in e for e in errs(sc)), (patch, errs(sc)))

    def test_every_element_has_a_definition_in_the_rules(self):
        refs = build_ref_index()
        all_refs = [r for r, _ in section.ELEMENTS.values()] + list(section.LANE_REFS.values()) + list(section.OVERLAY_REFS.values())
        for r in all_refs:
            self.assertIn(r, refs, r)
        kinds = schema.SCHEMA["definitions"]["strip"]["properties"]["kind"]["enum"]
        self.assertEqual(sorted(kinds), sorted(section.ELEMENTS))
        doc = (ROOT / "docs" / "SCENE_FORMAT.md").read_text(encoding="utf-8")
        for k in kinds:
            self.assertIn(f"`{k}`", doc, k)


class FigureValidationTests(unittest.TestCase):
    def run_check(self, q):
        rep = validate.Report()
        validate.check_figures(q, rep)
        return rep.errors

    def test_real_figure_question_passes(self):
        self.assertEqual(self.run_check(QUESTIONS[FIG_Q]), [])
        self.assertEqual(self.run_check(QUESTIONS[PANEL_Q]), [])

    def test_figure_rules(self):
        q = copy.deepcopy(QUESTIONS[FIG_Q])
        q.pop("shuffle_options")
        self.assertTrue(any("shuffle_options false" in e for e in self.run_check(q)))
        q = copy.deepcopy(QUESTIONS[FIG_Q])
        q["shuffle_options"] = True
        self.assertTrue(any("only as false" in e for e in self.run_check(q)))
        q = copy.deepcopy(QUESTIONS[FIG_Q])
        q["figures"][0]["ref"] = "perekrestki-999-1"
        self.assertTrue(any("data/scenes/perekrestki-121-1.json" in e for e in self.run_check(q)))
        q = copy.deepcopy(QUESTIONS[FIG_Q])
        q["figures"] = [{"label": "1", "kind": "sign", "ref": "2.1"}, {"label": "3", "kind": "marking", "ref": "9.9"}]
        e = self.run_check(q)
        self.assertTrue(any("in order" in x for x in e) and any("marking 9.9" in x for x in e), e)
        q = copy.deepcopy(QUESTIONS[FIG_Q])
        q["options"] = q["options"] + ["3-сурет"]
        self.assertTrue(any("does not exist" in e for e in self.run_check(q)))

    def test_options_naming_pictures_need_pictures(self):
        q = copy.deepcopy(QUESTIONS["obshchie-001"])
        q["options"] = ["1-сурет", "2-сурет", "Екеуінде де"]
        e = self.run_check(q)
        self.assertTrue(any("set shuffle_options false" in x for x in e) and any("no figures" in x for x in e), e)
        q = copy.deepcopy(QUESTIONS["speczignaly-034"])   # «Ешқайсысында қосылмайды» does not name a picture
        self.assertEqual(self.run_check(q), [])


if __name__ == "__main__":
    unittest.main()
