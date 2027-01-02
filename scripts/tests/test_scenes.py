"""Tests of the scene generator (scripts/scenes): format checks, SVG subset, committed files up to date."""
from __future__ import annotations

import copy
import json
import re
import subprocess
import sys
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
sys.path.insert(0, str(ROOT / "scripts" / "scenes"))

import render  # noqa: E402
import schema  # noqa: E402

QUESTIONS = {q["id"]: q for q in json.loads((ROOT / "data" / "questions.json").read_text(encoding="utf-8"))["questions"]}
SCENES = ROOT / "data" / "scenes"

# The subset SvgLite.cs reads (app/src/PddTest.Core/Signs/SvgLite.cs).
ELEMENTS = {"svg", "g", "rect", "circle", "polygon", "path", "text"}
ATTRS = {"xmlns", "viewBox", "width", "height", "x", "y", "rx", "cx", "cy", "r", "points", "d", "fill", "stroke",
         "stroke-width", "stroke-linecap", "stroke-linejoin", "transform", "font-size", "font-weight", "font-family",
         "text-anchor"}
PATH_RE = re.compile(r"^[MLHVQCZmlhvqcz0-9\s.,\-]+$")
TRANSFORM_RE = re.compile(r"^((rotate|translate|scale)\([^)]*\)\s*)+$")
COLOR_RE = re.compile(r"^(#[0-9A-Fa-f]{6}|none)$")

BASE = {
    "schema_version": 1, "question": "perekrestki-040",
    "scene_check": "Две машины на перекрёстке равнозначных дорог, Б справа от А.",
    "road": {"type": "cross", "arms": {"N": {}, "E": {}, "S": {}, "W": {}}},
    "vehicles": [{"kind": "car", "label": "А", "arm": "S", "move": "straight"},
                 {"kind": "car", "label": "Б", "arm": "E", "move": "straight"}],
    "scene_verified": False,
}

FULL = {
    "schema_version": 1, "question": "perekrestki-040", "scene_check": "Проверка всех элементов формата сцены.",
    "view": {"center": [0, 2], "width": 80},
    "road": {"type": "cross", "main": ["S", "W"], "arms": {
        "N": {"give_way_line": True, "tram": True}, "E": {"lanes_in": 2, "lanes_out": 2, "center_line": "solid", "stop_line": True, "lane_arrows": ["r", "sl"]},
        "S": {"crosswalk": True, "tram": True, "center_line": "double"}, "W": {"lanes_in": 2, "lane_line": "solid"}}},
    "vehicles": [{"kind": "car", "role": "you", "arm": "S", "move": "left", "signal": "left", "label": "1"},
                 {"kind": "truck", "arm": "N", "move": "right", "signal": "right", "label": "2"},
                 {"kind": "bus", "arm": "E", "lane": 2, "move": "u_turn", "signal": "hazard"},
                 {"kind": "motorcycle", "arm": "W", "move": "straight"},
                 {"kind": "tram", "arm": "N", "move": "straight", "dist": 12},
                 {"kind": "ambulance", "arm": "E", "outgoing": True, "beacon": "blue_red"},
                 {"kind": "police", "arm": "E", "lane": 2, "outgoing": True, "dist": 10, "beacon": "blue"},
                 {"kind": "bicycle", "arm": "S", "dist": 12}],
    "signs": [{"code": "2.1", "arm": "S", "plates": ["7.13"]}, {"code": "2.4", "arm": "N", "plates": ["7.13"]},
              {"code": "2.5", "arm": "E", "dist": 10}],
    "lights": [{"arm": "E", "signal": "red", "section": "right_on"}, {"arm": "W", "signal": "yellow_flashing"}],
    "controller": {"facing": "S", "pose": "arms_side"},
    "pedestrians": [{"at": [-6, -10], "heading": "E", "label": "4"}],
    "railway": {"arm": "N", "dist": 20, "barrier": "closed", "signal": "red_flashing"},
    "arrows": [{"points": [[0, -20], [5, -15], [5, -8]], "color": "white"}],
    "scene_verified": False,
}


def errors_of(scene):
    return schema.check_scene(scene, scene["question"], QUESTIONS)


def check_subset(testcase, svg_text):
    root = ET.fromstring(svg_text)
    for e in root.iter():
        tag = e.tag.split("}")[-1]
        testcase.assertIn(tag, ELEMENTS, tag)
        for k, v in e.attrib.items():
            testcase.assertIn(k, ATTRS, k)
            if k == "d":
                testcase.assertRegex(v, PATH_RE)
            if k == "transform":
                testcase.assertRegex(v, TRANSFORM_RE)
            if k in ("fill", "stroke"):
                testcase.assertRegex(v, COLOR_RE)
        if tag == "text":
            testcase.assertRegex((e.text or "").strip(), r"^([0-9]{1,2}|[А-ЯӘҒҚҢӨҰҮҺІA-Z]|STOP)$", "only labels and sign text")


class FormatTests(unittest.TestCase):
    def test_base_and_full_scenes_are_valid(self):
        self.assertEqual(errors_of(BASE), [])
        self.assertEqual(errors_of(FULL), [])

    def test_unknown_key_and_bad_enum(self):
        s = copy.deepcopy(BASE)
        s["vehicles"][0]["speed"] = 60
        s["road"]["type"] = "star"
        e = " ".join(errors_of(s))
        self.assertIn("unknown key speed", e)
        self.assertIn("star", e)

    def test_letter_label_must_be_in_question(self):
        s = copy.deepcopy(BASE)
        s["vehicles"][1]["label"] = "Ж"
        self.assertTrue(any("not used as a word" in e for e in errors_of(s)))

    def test_priority_signs_agree_with_main_road(self):
        s = copy.deepcopy(BASE)
        s["signs"] = [{"code": "2.4", "arm": "S"}]
        self.assertTrue(any("secondary road" in e for e in errors_of(s)))
        s["road"]["main"] = ["S", "N"]
        self.assertTrue(any("secondary road" in e for e in errors_of(s)))
        s["signs"] = [{"code": "2.1", "arm": "E"}]
        self.assertTrue(any("main road" in e for e in errors_of(s)))

    def test_sign_without_drawn_picture(self):
        s = copy.deepcopy(BASE)
        s["signs"] = [{"code": "1.6", "arm": "S"}]
        self.assertTrue(any("no drawn picture" in e for e in errors_of(s)))

    def test_lanes_moves_and_trams(self):
        s = copy.deepcopy(BASE)
        s["vehicles"][0]["lane"] = 2
        s["vehicles"].append({"kind": "tram", "arm": "N", "move": "left"})
        e = " ".join(errors_of(s))
        self.assertIn("lane 2 > lanes_in", e)
        self.assertIn("tram on an arm without tracks", e)
        self.assertIn("trams only go straight", e)
        o = copy.deepcopy(BASE)
        o["road"]["arms"]["W"] = {"lanes_out": 0}
        o["vehicles"][1]["move"] = "straight"   # from E straight = into W, which is one-way towards the junction
        self.assertTrue(any("one-way arm W" in x for x in errors_of(o)))
        t = copy.deepcopy(BASE)
        t["road"] = {"type": "tee", "arms": {"E": {}, "S": {}, "W": {}}}
        t["vehicles"][1]["move"] = "left"   # from E turning left = to S: fine; straight from S: no N arm
        self.assertTrue(any("missing arm N" in x for x in errors_of(t)))

    def test_vehicles_must_not_overlap(self):
        s = copy.deepcopy(BASE)
        s["vehicles"].append({"kind": "truck", "arm": "S", "dist": 5})
        self.assertTrue(any("overlap" in e for e in errors_of(s)))

    def test_road_type_and_arms(self):
        s = copy.deepcopy(BASE)
        s["road"] = {"type": "straight", "arms": {"N": {}, "E": {}}}
        s["vehicles"] = []
        self.assertTrue(any("two opposite arms" in e for e in errors_of(s)))

    def test_verified_needs_current_hash(self):
        s = copy.deepcopy(BASE)
        s["scene_verified"] = True
        self.assertTrue(any("verified_sha256" in e for e in errors_of(s)))
        s["verified_sha256"] = schema.scene_hash(s, QUESTIONS["perekrestki-040"])
        self.assertEqual(errors_of(s), [])
        s["vehicles"][0]["move"] = "left"
        self.assertTrue(any("changed after the check" in e for e in errors_of(s)))

    def test_hash_covers_the_question(self):
        q = copy.deepcopy(QUESTIONS["perekrestki-040"])
        h1 = schema.scene_hash(BASE, q)
        q["correct"] = (q["correct"] + 1) % len(q["options"])
        self.assertNotEqual(h1, schema.scene_hash(BASE, q))
        review = dict(BASE, review_note="ok", scene_verified=True)
        self.assertEqual(schema.scene_hash(review, QUESTIONS["perekrestki-040"]), h1)

    def test_pictures_must_be_inside_and_apart(self):
        s = copy.deepcopy(FULL)
        s["lights"][1]["arm"] = "N"          # the N light stands where the N sign 2.4 is
        self.assertTrue(any("signs[1] and lights[1] overlap" in e for e in errors_of(s)))
        s = copy.deepcopy(BASE)
        s["view"] = {"center": [0, 0], "width": 30}
        s["vehicles"][0]["dist"] = 12        # the car far down the south arm is out of the frame
        self.assertTrue(any("vehicles[0] is not fully inside" in e for e in errors_of(s)))
        s = copy.deepcopy(BASE)
        s["signs"] = [{"code": "2.4", "arm": "S", "dist": 30}]
        s["road"]["main"] = ["E", "W"]
        self.assertTrue(any("signs[0] is not fully inside" in e for e in errors_of(s)))

    def test_vehicle_may_stand_in_the_junction(self):
        s = copy.deepcopy(BASE)
        s["vehicles"][1]["dist"] = -2.5
        self.assertEqual(errors_of(s), [])
        s["vehicles"][1]["dist"] = -20
        self.assertTrue(errors_of(s))

    def test_hash_covers_the_picture(self):
        # Same scene and question, different drawing code: the hash must change, so a verified scene whose
        # picture changed has to be checked again.
        q = QUESTIONS["perekrestki-040"]
        h1 = schema.scene_hash(BASE, q)
        orig = render.render
        try:
            render.render = lambda scene: orig(scene).replace("</svg>", "<rect x=\"0\" y=\"0\" width=\"1\" height=\"1\" fill=\"#000000\"/></svg>")
            self.assertNotEqual(h1, schema.scene_hash(BASE, q))
        finally:
            render.render = orig
        self.assertEqual(h1, schema.scene_hash(BASE, q))


class RenderTests(unittest.TestCase):
    def test_full_scene_uses_only_the_svglite_subset(self):
        check_subset(self, render.render(FULL))

    def test_deterministic(self):
        self.assertEqual(render.render(FULL), render.render(copy.deepcopy(FULL)))

    def test_view_size(self):
        root = ET.fromstring(render.render(BASE))
        self.assertEqual(root.get("viewBox"), "0 0 440 275")

    def test_plate_713_is_drawn_as_the_driver_sees_it(self):
        # Main road from the south turning west. A driver coming from the north (heading south) sees the main road
        # straight ahead (up) and to the right; one from the south sees it behind (down) and to the left.
        L = render.Layout({"type": "cross", "main": ["S", "W"], "arms": {"N": {}, "E": {}, "S": {}, "W": {}}})
        def thick(arm):
            out = render.plate_713(L, arm, 0, 0, 40, 30)
            dirs = set()
            for m in re.finditer(r'd="M0 0 L(-?[\d.]+) (-?[\d.]+)" fill="none" stroke="#1A1A1A" stroke-width="4.5"', out):
                x, y = float(m.group(1)), float(m.group(2))
                dirs.add("right" if x > 0 else "left" if x < 0 else "down" if y > 0 else "up")
            return dirs
        self.assertEqual(thick("N"), {"up", "right"})
        self.assertEqual(thick("S"), {"down", "left"})

    def test_traffic_lights(self):
        def light(**kw):
            sc = copy.deepcopy(BASE)
            sc["lights"] = [dict({"arm": "S", "signal": "green"}, **kw)]
            return render.render(sc)
        plain = light()
        check_subset(self, plain)
        flashing = light(signal="yellow_flashing")
        self.assertGreater(flashing.count("stroke-linecap"), plain.count("stroke-linecap"), "flashing rays drawn")
        on, off = light(signal="red", section="right_on"), light(signal="red", section="right_off")
        self.assertNotEqual(on, off)
        self.assertNotEqual(light(signal="red", section="left_on"), on, "left and right arrows differ")
        self.assertNotEqual(light(signal="off"), plain)
        for svg in (flashing, on, off):
            check_subset(self, svg)

    def test_letter_and_digit_labels_are_text(self):
        svg = render.render(BASE)
        self.assertIn(">А</text>", svg)
        self.assertIn(">Б</text>", svg)


CLOSEUP = {
    "schema_version": 1, "question": "svetofor-003", "scene_check": "Все виды светофоров крупным планом.",
    "closeup": {"lights": [
        {"kind": "vehicle", "lamps": {"red": "on", "yellow": "flash"}, "plus": "on",
         "symbols": {"red": "contour:left", "yellow": "arrow:up", "green": "round"},
         "sections": [{"side": "left", "arrow": "left", "state": "off"}, {"side": "right", "arrow": "right", "state": "on"}]},
        {"kind": "vehicle", "orient": "horizontal", "lamps": {"green": "on"}},
        {"kind": "pedestrian", "lamps": {"red": "on"}},
        {"kind": "reversible", "yellow": "down_left", "lamps": {"yellow": "on"}}]},
    "scene_verified": False,
}


class CloseupTests(unittest.TestCase):
    def test_closeup_is_valid_and_in_the_subset(self):
        self.assertEqual(errors_of(CLOSEUP), [])
        check_subset(self, render.render(CLOSEUP))
        for kind in ("bicycle", "bicycle_small", "tram"):
            sc = copy.deepcopy(CLOSEUP)
            sc["closeup"]["lights"] = [{"kind": kind, "lamps": {}}]
            self.assertEqual(errors_of(sc), [], kind)
            check_subset(self, render.render(sc))

    def test_closeup_errors(self):
        def bad(light):
            sc = copy.deepcopy(CLOSEUP)
            sc["closeup"]["lights"] = [light]
            return errors_of(sc)
        self.assertTrue(bad({"kind": "tram", "lamps": {"red": "on"}}), "a tram light has no red lamp")
        self.assertTrue(bad({"kind": "vehicle", "lamps": {}, "yellow": "down_left"}), "yellow arrow only on a reversible")
        self.assertTrue(bad({"kind": "pedestrian", "lamps": {}, "plus": "on"}), "plus only on a vehicle light")
        self.assertTrue(bad({"kind": "vehicle", "orient": "horizontal", "lamps": {}, "plus": "on"}))
        self.assertTrue(bad({"kind": "vehicle", "lamps": {}, "sections": [
            {"side": "right", "arrow": "right", "state": "on"}, {"side": "right", "arrow": "up", "state": "off"}]}))
        sc = copy.deepcopy(CLOSEUP)
        sc["road"] = BASE["road"]
        self.assertTrue(errors_of(sc), "a closeup is not also a road")

    def test_lit_off_and_flash_differ(self):
        def one(state):
            sc = copy.deepcopy(CLOSEUP)
            sc["closeup"]["lights"] = [{"kind": "vehicle", "lamps": {"yellow": state}}]
            return render.render(sc)
        on, off, flash = one("on"), one("off"), one("flash")
        self.assertNotEqual(on, off)
        self.assertGreater(flash.count("stroke-linecap"), on.count("stroke-linecap"), "flashing rays drawn")


class ControllerPanelTests(unittest.TestCase):
    def scene(self, **ctl):
        sc = copy.deepcopy(BASE)
        sc["view"] = {"center": [-9.8, 0], "width": 48}
        sc["vehicles"] = [{"kind": "car", "arm": "E", "dist": 3}]
        sc["controller"] = dict({"facing": "S", "pose": "arms_side", "panel": True, "tool": "baton"}, **ctl)
        return sc

    def test_every_pose_and_tool_is_in_the_subset(self):
        seen = set()
        for pose in ("arms_down", "arms_side", "arm_up", "right_arm_forward"):
            for tool in ("none", "baton", "lantern", "disc"):
                sc = self.scene(pose=pose, tool=tool)
                self.assertEqual(errors_of(sc), [], (pose, tool))
                svg = render.render(sc)
                check_subset(self, svg)
                seen.add(svg)
        self.assertEqual(len(seen), 16, "every pose and tool is drawn differently")

    def test_nothing_under_the_panel(self):
        sc = self.scene()
        sc["vehicles"] = [{"kind": "car", "arm": "W", "dist": 12}]
        self.assertTrue(any("inside the picture" in e for e in errors_of(sc)))
        sc = self.scene()
        sc["view"] = {"center": [5, 0], "width": 48}
        self.assertTrue(any("controller" in e for e in errors_of(sc)), "the controller must not be under the panel")


class TramTurnTests(unittest.TestCase):
    def scene(self, arms, turns):
        sc = copy.deepcopy(BASE)
        sc["road"] = {"type": "cross", "arms": {a: ({"tram": True} if a in arms else {}) for a in "NESW"},
                      "tram_turns": turns}
        sc["vehicles"] = [{"kind": "tram", "arm": "E", "dist": 3}]
        return sc

    def test_turn_is_drawn_as_curved_rails(self):
        sc = self.scene("ESW", [["E", "S"]])
        self.assertEqual(errors_of(sc), [])
        svg = render.render(sc)
        check_subset(self, svg)
        self.assertEqual(len(re.findall(r'd="M[^"]* Q', svg)), 2, "two rails of the turning track")

    def test_turn_needs_tracks_on_both_arms_and_a_side_arm(self):
        self.assertTrue(errors_of(self.scene("EW", [["E", "S"]])))
        self.assertTrue(errors_of(self.scene("EW", [["E", "W"]])))


class CrossingPanelTests(unittest.TestCase):
    def scene(self, signal):
        sc = copy.deepcopy(BASE)
        sc["view"] = {"center": [-9.8, 4], "width": 48}
        sc["road"] = {"type": "straight", "arms": {"N": {}, "S": {}}}
        sc["vehicles"] = [{"kind": "car", "arm": "S", "dist": 3}]
        sc["railway"] = {"arm": "N", "dist": 10, "barrier": "none", "signal": signal, "panel": True}
        return sc

    def test_signals_differ_and_are_in_the_subset(self):
        seen = set()
        for sig in ("off", "red_flashing", "white_flashing"):
            sc = self.scene(sig)
            self.assertEqual(errors_of(sc), [], sig)
            svg = render.render(sc)
            check_subset(self, svg)
            seen.add(svg)
        self.assertEqual(len(seen), 3)

    def test_panel_needs_a_signal_and_is_the_only_panel(self):
        self.assertTrue(errors_of(self.scene("none")))
        sc = self.scene("off")
        sc["controller"] = {"facing": "S", "pose": "arms_side", "panel": True}
        self.assertTrue(errors_of(sc))


class MarkingTests(unittest.TestCase):
    def scene(self, qid, **m):
        return {"schema_version": 1, "question": qid, "scene_check": "Разметка крупно, вид сверху: проверка формата.",
                "marking": m, "scene_verified": False}

    def test_every_code_is_drawn_in_the_subset(self):
        import marking
        seen = set()
        for code in marking.DRAW:
            svg = render.render({"marking": {"code": code}})
            check_subset(self, svg)
            seen.add(svg)
        self.assertEqual(len(seen), len(marking.DRAW), "every marking is drawn differently")

    def test_marking_must_be_the_question_marking(self):
        self.assertEqual(errors_of(self.scene("razmetka-009", code="1.9")), [])
        self.assertTrue(errors_of(self.scene("razmetka-009", code="1.10")), "1.10 is not the marking of the question")

    def test_options_of_the_code_only(self):
        self.assertTrue(errors_of(self.scene("razmetka-009", code="1.9", variant="taxi")))
        self.assertEqual(errors_of(self.scene("razmetka-009", code="1.9", lights="off", you_lane=3)), [])
        self.assertTrue(errors_of(self.scene("perekrestki-074", code="1.18", arrows=["left"], you_lane=2)))

    def test_variant_of_the_code_only(self):
        self.assertEqual(errors_of(self.scene("perekhody-005", code="1.14.3", variant="finishing")), [])
        self.assertTrue(errors_of(self.scene("perekhody-005", code="1.14.3", variant="taxi")))
        self.assertTrue(errors_of(self.scene("razmetka-070", code="1.10", variant="jam")))

    def test_vertical_markings_are_front_views(self):
        import marking
        for code in ("2.1", "2.2", "2.3", "2.4", "2.5", "2.6", "2.7"):
            self.assertIn(code, marking.VIEW)
            svg = render.render({"marking": {"code": code}})
            self.assertIn(marking.BLACK, svg, code + ": black and white pattern")

    def test_deadend_arrow_differs_from_the_turn(self):
        a = render.render({"marking": {"code": "1.18", "arrows": ["left", "straight", "right"]}})
        b = render.render({"marking": {"code": "1.18", "arrows": ["left", "straight", "right_deadend"]}})
        self.assertNotEqual(a, b)


class SpecialTests(unittest.TestCase):
    """Hand signals, the oversize load plate, road situations (scene key "special", from 0.5.0-pre10)."""

    def scene(self, qid, **sp):
        return {"schema_version": 1, "question": qid, "scene_check": "Особый рисунок: проверка формата и содержания.",
                "special": sp, "scene_verified": False}

    def test_every_drawing_is_in_the_subset(self):
        import special
        seen = set()
        for code in list(special.TOP) + list(special.OWN):
            sp = {"code": code}
            if code == "hand":
                sp["hands"] = [{"arm": "left", "pose": "out"}]
            svg = render.render({"special": sp})
            check_subset(self, svg)
            seen.add(svg)
        self.assertEqual(len(seen), len(special.TOP) + len(special.OWN))
        self.assertEqual(set(special.TOP) | set(special.OWN), set(schema.SPECIAL_RULES))

    def test_belongs_to_the_rule_of_the_question(self):
        left = [{"arm": "left", "pose": "out"}]
        self.assertEqual(errors_of(self.scene("manevrirovanie-005", code="hand", hands=left)), [])
        self.assertTrue(errors_of(self.scene("manevrirovanie-005", code="oversize_load")))
        self.assertTrue(errors_of(self.scene("manevrirovanie-005", code="hand", hands=left * 2)), "one figure or four")
        self.assertTrue(errors_of(self.scene("perevozki-056", code="oversize_load", obstacle="middle")))

    def test_hand_signals_differ_and_match_the_question(self):
        """The signalling arm is on its own side (seen from behind: left = left) and reaches as far as п. 48 says."""
        import special
        seen = {special._arm(sd, pose) for sd in (-1, 1) for pose in ("out", "bent_up", "up")}
        self.assertEqual(len(seen), 6)
        want = {"manevrirovanie-005": ("left", "out"), "manevrirovanie-006": ("right", "bent_up"),
                "manevrirovanie-007": ("left", "bent_up"), "manevrirovanie-008": ("right", "out")}
        for qid, (arm, pose) in want.items():
            sc = json.loads((SCENES / f"{qid}.json").read_text(encoding="utf-8"))
            self.assertEqual(sc["special"]["hands"], [{"arm": arm, "pose": pose}], qid)
            self.assertIn("сол қол" if arm == "left" else "оң қол", QUESTIONS[qid]["question"].lower(), qid)

    def test_oversize_plate_has_stripes_of_50_mm(self):
        """Eight stripe widths across = one side of the plate (400 / 50 mm): 11 bands along the diagonal."""
        import special
        reds = special._plate(0, 0, 400).count("<polygon")
        self.assertIn(reds, (6, 7))


class StageFRoadTests(unittest.TestCase):
    def test_tram_turns_only_along_its_track(self):
        s = json.loads((SCENES / "perekrestki-027.json").read_text(encoding="utf-8"))
        s["scene_verified"] = False
        self.assertEqual(errors_of(s), [])
        s["vehicles"][0]["move"] = "right"
        self.assertTrue(errors_of(s), "no turning track to the right")

    def test_solid_through_needs_a_tee_with_a_solid_centre_line(self):
        s = json.loads((SCENES / "ostanovka-041.json").read_text(encoding="utf-8"))
        s["scene_verified"] = False
        self.assertEqual(errors_of(s), [])
        s["road"]["arms"]["W"]["center_line"] = "dashed"
        self.assertTrue(errors_of(s))

    def test_exit_light_and_inner_stop_line(self):
        s = json.loads((SCENES / "perekrestki-029.json").read_text(encoding="utf-8"))
        s["scene_verified"] = False
        self.assertFalse(any(x.get("stop_line") for x in s["lights"]), "the question says there is no inner stop line")
        s["lights"][0]["stop_line"] = True
        self.assertTrue(errors_of(s), "stop_line only with exit")

    def test_two_left_turns_do_not_cross(self):
        """п. 95-1: the oncoming left-turner stays on the right: its path is on the other side of the middle."""
        s = json.loads((SCENES / "perekrestki-024.json").read_text(encoding="utf-8"))
        L = render.Layout(s["road"])
        for v, sign in zip(s["vehicles"], (-1, 1)):
            cmds = render.move_path(L, v)
            p0, (c1, c2, p3) = cmds[1][1][-1], cmds[2][1]
            for k in range(11):
                t = k / 10
                x, y = (sum(w * p[i] for w, p in zip(((1 - t) ** 3, 3 * t * (1 - t) ** 2, 3 * t * t * (1 - t), t ** 3),
                                                     (p0, c1, c2, p3))) for i in (0, 1))
                self.assertLess((x + y) * -sign, 0.0, (x, y))


class CommittedScenesTests(unittest.TestCase):
    def test_build_check_passes(self):
        r = subprocess.run([sys.executable, str(ROOT / "scripts" / "scenes" / "build_scenes.py"), "--check"],
                           capture_output=True, text=True, encoding="utf-8")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

    def test_every_scene_has_a_picture_in_the_subset(self):
        index = json.loads((SCENES / "index.json").read_text(encoding="utf-8"))
        self.assertGreaterEqual(len(index["scenes"]), 12)
        for item in index["scenes"]:
            p = ROOT / "data" / item["svg"]
            self.assertTrue(p.exists(), p)
            check_subset(self, p.read_text(encoding="utf-8"))

    def test_prototype_covers_perekrestki(self):
        ids = [p.stem for p in SCENES.glob("perekrestki-*.json") if p.stem in QUESTIONS]
        self.assertGreaterEqual(len(ids), 12)
        diffs = {QUESTIONS[i]["difficulty"] for i in ids}
        self.assertGreaterEqual(len(diffs), 3)


if __name__ == "__main__":
    unittest.main()
