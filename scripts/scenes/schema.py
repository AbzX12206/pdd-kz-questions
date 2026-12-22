"""Checks of a scene file: the JSON Schema subset of scene.schema.json, then the rules a schema cannot say.

Schema keywords supported: type, enum, required, properties, additionalProperties: false, items,
minItems, maxItems, uniqueItems, minimum, maximum, minLength, pattern, $ref (#/definitions/...).
Unknown keywords in the schema file make the check fail, so the schema cannot silently promise more.

Rules (semantic):
- file name = question id (a figure scene: <question id>-<figure>); the question exists; schema_version 1;
- exactly one of road, section (a figure: the question lists it in figures), panels (labels 1..n in order;
  the question has shuffle_options false and no figures); strips, stops, vehicles and pedestrians of a
  section refer to existing strips of the right kind; vehicles inside their panel and not overlapping;
- arms match the road type (cross 4, tee 3, straight 2 opposite, roundabout 3-4); main arms exist;
- vehicles: their arm exists; lane within the lanes; the target of the move exists and has lanes out;
  trams only on arms with tram tracks and only straight; no moves on a roundabout; at most one "you";
- vehicles do not overlap one another;
- labels are unique; a letter label must be used as a word in the question text;
- signs: a drawn picture exists (data/signs/svg/<code>.svg); priority signs agree with road.main
  (2.1 and 2.3.x on main arms, 2.4 and 2.5 not on main arms, none of them on equal roads);
  plate 7.13 needs road.main; one traffic light per arm;
- scene_verified true needs verified_sha256 equal to the current hash of the scene and of the question.
"""
from __future__ import annotations

import hashlib
import json
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
SCHEMA = json.loads((HERE / "scene.schema.json").read_text(encoding="utf-8"))
SIGN_SVG_DIR = ROOT / "data" / "signs" / "svg"

KNOWN = {"$schema", "$id", "title", "description", "type", "enum", "required", "properties", "additionalProperties",
         "items", "minItems", "maxItems", "uniqueItems", "minimum", "maximum", "minLength", "pattern", "$ref", "definitions"}
TYPES = {"object": dict, "array": list, "string": str, "boolean": bool}
REVIEW_KEYS = ("scene_verified", "verified_sha256", "review_note")
OPP = {"N": "S", "S": "N", "E": "W", "W": "E"}


def _resolve(node):
    while "$ref" in node:
        name = node["$ref"].split("/")[-1]
        extra = {k: v for k, v in node.items() if k not in ("$ref", "description")}
        node = dict(SCHEMA["definitions"][name], **extra)
    return node


def check_schema(value, node, path, errors):
    node = _resolve(node)
    bad = set(node) - KNOWN
    if bad:
        raise ValueError(f"schema uses unsupported keywords {sorted(bad)}")
    t = node.get("type")
    if t:
        if t == "integer":
            ok = isinstance(value, int) and not isinstance(value, bool)
        elif t == "number":
            ok = isinstance(value, (int, float)) and not isinstance(value, bool)
        else:
            ok = isinstance(value, TYPES[t]) and not (t != "boolean" and isinstance(value, bool))
        if not ok:
            errors.append(f"{path}: expected {t}")
            return
    if "enum" in node and value not in node["enum"]:
        errors.append(f"{path}: {value!r} not one of {node['enum']}")
    if isinstance(value, str):
        if len(value) < node.get("minLength", 0):
            errors.append(f"{path}: too short")
        if "pattern" in node and not re.search(node["pattern"], value):
            errors.append(f"{path}: {value!r} does not match {node['pattern']}")
    if isinstance(value, (int, float)) and not isinstance(value, bool):
        if "minimum" in node and value < node["minimum"]:
            errors.append(f"{path}: {value} < {node['minimum']}")
        if "maximum" in node and value > node["maximum"]:
            errors.append(f"{path}: {value} > {node['maximum']}")
    if isinstance(value, list):
        if len(value) < node.get("minItems", 0):
            errors.append(f"{path}: fewer than {node['minItems']} items")
        if "maxItems" in node and len(value) > node["maxItems"]:
            errors.append(f"{path}: more than {node['maxItems']} items")
        if node.get("uniqueItems") and len({json.dumps(v, sort_keys=True) for v in value}) != len(value):
            errors.append(f"{path}: items repeat")
        if "items" in node:
            for i, v in enumerate(value):
                check_schema(v, node["items"], f"{path}[{i}]", errors)
    if isinstance(value, dict):
        props = node.get("properties", {})
        for k in node.get("required", []):
            if k not in value:
                errors.append(f"{path}: missing {k}")
        for k, v in value.items():
            if k in props:
                check_schema(v, props[k], f"{path}.{k}", errors)
            elif node.get("additionalProperties") is False:
                errors.append(f"{path}: unknown key {k}")


def scene_hash(scene: dict, question: dict) -> str:
    """sha256 of the scene (without the review keys), the question text, options, answer and the rendered SVG."""
    body = {k: v for k, v in scene.items() if k not in REVIEW_KEYS}
    q = {k: question.get(k) for k in ("id", "question", "options", "correct")}
    import render  # the picture itself is part of what was checked: a change in the generator needs a new check
    svg = hashlib.sha256(render.render(scene).encode("utf-8")).hexdigest()
    data = json.dumps({"scene": body, "question": q, "svg": svg}, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(data.encode("utf-8")).hexdigest()


def _letter_used(letter: str, text: str) -> bool:
    return re.search(r"(?<![0-9A-Za-zА-Яа-яӘәҒғҚқҢңӨөҰұҮүҺһІі])" + re.escape(letter) + r"(?![0-9A-Za-zА-Яа-яӘәҒғҚқҢңӨөҰұҮүҺһІі])", text) is not None


def _overlaps(scene: dict) -> list[str]:
    import render  # same geometry as the picture
    L = render.Layout(scene["road"])
    boxes = []
    for v in scene.get("vehicles") or []:
        (cx, cy), heading, _ = render.vehicle_pose(L, v)
        length, width = render.SIZE[v["kind"]]
        hx, hy = (width / 2, length / 2) if heading in ("N", "S") else (length / 2, width / 2)
        boxes.append((cx - hx, cy - hy, cx + hx, cy + hy))
    out = []
    for i in range(len(boxes)):
        for j in range(i + 1, len(boxes)):
            a, b = boxes[i], boxes[j]
            if a[0] < b[2] - 0.2 and b[0] < a[2] - 0.2 and a[1] < b[3] - 0.2 and b[1] < a[3] - 0.2:
                out.append(f"vehicles[{i}] and vehicles[{j}] overlap")
    return out


def _picture_overlaps(scene: dict) -> list[str]:
    """Signs and traffic lights must not cover each other; vehicles, signs and lights must be inside the picture."""
    import render
    L = render.Layout(scene["road"])
    items = []
    for i, s in enumerate(scene.get("signs") or []):
        if s["arm"] in L.arms:
            items.append((f"signs[{i}]", render.picture_box(render.sign_centre(L, s), render.sign_extent(s))))
    for i, lt in enumerate(scene.get("lights") or []):
        if lt["arm"] in L.arms:
            items.append((f"lights[{i}]", render.picture_box(render.light_centre(L, lt), render.light_extent(lt))))
    for i, v in enumerate(scene.get("vehicles") or []):
        if v["arm"] in L.arms:
            # a long vehicle may come in from the edge: its centre and its front must be in the picture
            (cx, cy), heading, _ = render.vehicle_pose(L, v)
            length, _ = render.SIZE[v["kind"]]
            u = render.U[heading]
            fx, fy = cx + u[0] * length / 2, cy + u[1] * length / 2
            items.append((f"vehicles[{i}]", (min(cx, fx), min(cy, fy), max(cx, fx), max(cy, fy))))
    view = scene.get("view") or {}
    w = float(view.get("width", 44))
    c = view.get("center", [0, 0])
    frame = (c[0] - w / 2, c[1] - w * 0.3125, c[0] + w / 2, c[1] + w * 0.3125)
    ctl = scene.get("controller") or {}
    if ctl.get("panel") and (scene.get("railway") or {}).get("panel"):
        out_panel = ["controller.panel and railway.panel: one left panel only"]
    else:
        out_panel = []
    if (scene.get("railway") or {}).get("panel"):
        import controller
        frame = (frame[0] + controller.PANEL_W * w / 440, frame[1], frame[2], frame[3])
        if scene["railway"].get("signal", "none") == "none":
            out_panel.append("railway.panel needs a signal (off, red_flashing or white_flashing)")
    if ctl.get("panel"):
        # the pose panel covers the left PANEL_W px; the controller on the road must stay visible too
        import controller
        frame = (frame[0] + controller.PANEL_W * w / 440, frame[1], frame[2], frame[3])
        items.append(("controller", (-2.0, -2.0, 2.0, 2.0)))
    out = [f"{n} is not fully inside the picture (move it or set view.center / view.width)"
           for n, b in items if b[0] < frame[0] or b[1] < frame[1] or b[2] > frame[2] or b[3] > frame[3]]
    out += out_panel
    items = [it for it in items if not it[0].startswith("vehicles")]
    for i in range(len(items)):
        for j in range(i + 1, len(items)):
            (na, a), (nb, b) = items[i], items[j]
            if a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3]:
                out.append(f"{na} and {nb} overlap (move the sign with dist)")
    return out


def check_sections(scene: dict, q: dict) -> list[str]:
    """Rules for section and panels scenes (scripts/scenes/section.py)."""
    import section as sec_mod
    errors = []
    if "panels" in scene:
        labels = [p["label"] for p in scene["panels"]]
        if labels != [str(k + 1) for k in range(len(labels))]:
            errors.append(f"panel labels must be 1..{len(labels)} in order")
        if q.get("shuffle_options", True) is not False:
            errors.append("a question with panels needs shuffle_options false (its options name the panels)")
        if q.get("figures"):
            errors.append("a question has panels or figures, not both")
        secs = [(f"panels[{i}].section", p["section"]) for i, p in enumerate(scene["panels"])]
    else:
        secs = [("section", scene["section"])]
    for path, sec in secs:
        strips = sec["strips"]
        n = len(strips)

        def strip(i, what):
            if i >= n:
                errors.append(f"{path}.{what}: strip {i} does not exist")
                return None
            return strips[i]

        for i, s in enumerate(strips):
            k = s["kind"]
            p = f"{path}.strips[{i}]"
            if k == "carriageway":
                if "width" in s or "lanes" not in s:
                    errors.append(f"{p}: a carriageway has lanes and no width")
                if "island" in s and len({sec_mod.lane_spec(c)[0] for c in s.get("lanes", [])}) < 2:
                    errors.append(f"{p}: an island needs both directions")
                dirs = [sec_mod.lane_spec(c)[0] for c in s.get("lanes", [])]
                if (len(dirs) >= 4 and len(set(dirs)) == 2
                        and s.get("center_line", "solid") != "double"):
                    errors.append(f"{p}: four or more lanes with both directions need center_line double (1.3)")
                if "island" in s and s.get("center_line", "solid") == "dashed":
                    errors.append(f"{p}: the centre line goes round an island: solid or double, not dashed")
                if any(a == "N" and b == "S" for a, b in zip(dirs, dirs[1:])):
                    errors.append(f"{p}: lanes to the south come first (traffic keeps to the right)")
                for key in ("style", "bed"):
                    if key in s:
                        errors.append(f"{p}: {key} is not for a carriageway")
            else:
                for key in ("lanes", "center_line", "lane_line", "edge_lines", "island", "arrows"):
                    if key in s:
                        errors.append(f"{p}: {key} is only for a carriageway")
                if "style" in s and k != "median":
                    errors.append(f"{p}: style is only for a median")
                if "bed" in s and k != "tram":
                    errors.append(f"{p}: bed is only for tram tracks")
            if k == "sidewalk" and i > 0 and strips[i - 1]["kind"] == "sidewalk":
                errors.append(f"{p}: two sidewalks side by side")
        st = sec.get("stop")
        if st:
            s = strip(st["strip"], "stop")
            if s is not None and s["kind"] != "carriageway":
                errors.append(f"{path}.stop: strip {st['strip']} is not a carriageway")
            elif s is not None and st.get("shelter", True):
                j = st["strip"] + (1 if st.get("side", "right") == "right" else -1)
                if not (0 <= j < n and strips[j]["kind"] == "sidewalk"):
                    errors.append(f"{path}.stop: the shelter needs a sidewalk next to the stop lane")
        if sec.get("crosswalk") and not any(s["kind"] == "carriageway" for s in strips):
            errors.append(f"{path}.crosswalk: no carriageway")
        rc = sec.get("railway_crossing")
        if rc and rc.get("barrier", "none") != "none" and abs(float(rc.get("at", 0))) > 1.5:
            errors.append(f"{path}.railway_crossing: with barriers keep at within 1.5 m of the middle")
        for i, v in enumerate(sec.get("vehicles") or []):
            p = f"{path}.vehicles[{i}]"
            s = strip(v["strip"], f"vehicles[{i}]")
            if s is None:
                continue
            k = s["kind"]
            if k == "carriageway":
                if "heading" in s or "heading" in v:
                    errors.append(f"{p}: on a carriageway the lane gives the heading")
                if int(v.get("lane", 1)) > len(s["lanes"]):
                    errors.append(f"{p}: lane {v.get('lane', 1)} does not exist")
                elif v["kind"] == "tram":
                    errors.append(f"{p}: a tram goes on tram tracks")
            elif k == "tram":
                if v["kind"] != "tram":
                    errors.append(f"{p}: only a tram on tram tracks")
            elif k == "bike_path":
                if v["kind"] != "bicycle":
                    errors.append(f"{p}: only a bicycle on a cycle path")
            else:
                errors.append(f"{p}: vehicles stand on carriageways, tram tracks or cycle paths")
        for i, pd in enumerate(sec.get("pedestrians") or []):
            strip(pd["strip"], f"pedestrians[{i}]")
    if not errors:
        for pi, vi, b, frame in sec_mod.vehicle_boxes(scene):
            if b[0] < frame[0] or b[1] < frame[1] + 0.5 or b[2] > frame[2] or b[3] > frame[3] - 0.5:
                errors.append(f"section {pi}: vehicles[{vi}] is not fully inside its panel")
        boxes = sec_mod.vehicle_boxes(scene)
        for a in range(len(boxes)):
            for c in range(a + 1, len(boxes)):
                (pa, va, ba, _), (pc, vc, bc, _) = boxes[a], boxes[c]
                if pa == pc and ba[0] < bc[2] - 0.2 and bc[0] < ba[2] - 0.2 and ba[1] < bc[3] - 0.2 and bc[1] < ba[3] - 0.2:
                    errors.append(f"section {pa}: vehicles[{va}] and vehicles[{vc}] overlap")
    return errors


CLOSEUP_LAMPS = {"vehicle": {"red", "yellow", "green"}, "bicycle": {"red", "yellow", "green"},
                 "bicycle_small": {"red", "yellow", "green"}, "pedestrian": {"red", "green"},
                 "reversible": {"x", "yellow", "arrow_down"}, "tram": {"left", "middle", "right", "bottom"}}


def check_closeup(c: dict) -> list[str]:
    """Rules of a closeup beyond the JSON schema: lamps of the kind, options of the kind only, the sides of the
    additional sections."""
    errors = []
    for i, lt in enumerate(c["lights"]):
        p = f"closeup.lights[{i}]"
        k = lt["kind"]
        lamps = CLOSEUP_LAMPS[k] - ({"yellow"} if k == "reversible" and not lt.get("yellow") else set())
        for key in lt.get("lamps") or {}:
            if key not in lamps:
                errors.append(f"{p}: a {k} light has no lamp {key}")
        for key in ("orient", "symbols", "sections", "plus"):
            if key in lt and k != "vehicle":
                errors.append(f"{p}: {key} only for a vehicle light")
        if "yellow" in lt and k != "reversible":
            errors.append(f"{p}: yellow only for a reversible light")
        sides = [s["side"] for s in lt.get("sections") or []]
        if len(sides) != len(set(sides)):
            errors.append(f"{p}: two additional sections on one side")
        if lt.get("plus") and lt.get("orient") == "horizontal":
            errors.append(f"{p}: the green + signal is drawn next to a vertical light")
    return errors


def check_tram_turns(road: dict) -> list[str]:
    errors = []
    opp = {"N": "S", "S": "N", "E": "W", "W": "E"}
    for a, b in road.get("tram_turns") or []:
        for arm in (a, b):
            if not (road["arms"].get(arm) or {}).get("tram"):
                errors.append(f"tram_turns {a}->{b}: arm {arm} has no tram tracks")
        if a == b or opp[a] == b:
            errors.append(f"tram_turns {a}->{b}: a turn goes to a side arm")
    if road.get("tram_turns") and road["type"] == "roundabout":
        errors.append("tram_turns: not at a roundabout")
    return errors


MARKING_OPTIONS = {"1.9": {"lights", "you_lane"}, "1.10": {"variant"}, "1.14.3": {"variant"},
                   "1.18": {"arrows", "you_lane"}, "1.22": {"number"}}
MARKING_VARIANTS = {"1.10": {"plain", "taxi"}, "1.14.3": {"plain", "finishing", "jam"}}


def check_marking(m: dict, q: dict) -> list[str]:
    """A marking scene draws the marking its question is about (sign_codes or rule_ref), with options of that
    code only."""
    errors = []
    extra = set(m) - {"code"} - MARKING_OPTIONS.get(m["code"], set())
    if extra:
        errors.append(f"marking {m['code']}: options {sorted(extra)} do not apply")
    codes = set(q.get("sign_codes") or []) | {r.split(", ")[-1] for r in str(q.get("rule_ref", "")).split("; ")
                                               if r.startswith("2-қосымша")}
    if m["code"] not in codes:
        errors.append(f"marking {m['code']} is not the marking of the question ({sorted(codes)})")
    if "variant" in m and m["variant"] not in MARKING_VARIANTS.get(m["code"], set()):
        errors.append(f"marking {m['code']}: variant {m['variant']} does not apply")
    if m["code"] == "1.9" and m.get("you_lane") and not 1 <= m["you_lane"] <= 5:
        errors.append("marking 1.9: you_lane is 1..5 (south to north)")
    if m["code"] == "1.18" and m.get("you_lane") and not 1 <= m["you_lane"] <= len(m.get("arrows") or [1, 2, 3]):
        errors.append("marking 1.18: you_lane is one of the lanes, from the left")
    return errors


SPECIAL_RULES = {"hand": "п. 48", "oversize_load": "Негізгі ережелер, 9", "beacon_roadside": "п. 42", "slope": "п. 83",
                 "narrow": "п. 83", "four_lanes": "1-қосымша, 5.8.7", "reversible": "1-қосымша, 5.8.7",
                 "lane_ban": "1-қосымша, 5.8.7", "middle_lane_start": "1-қосымша, 5.8.4", "extra_lane_end": "1-қосымша, 5.8.5"}
SPECIAL_OPTIONS = {"hand": {"hands", "stop_lamp"}, "slope": {"obstacle"}}


def check_special(sp: dict, q: dict) -> list[str]:
    """A special drawing belongs to the rule its question is about, with options of that drawing only."""
    errors = []
    code = sp["code"]
    extra = set(sp) - {"code"} - SPECIAL_OPTIONS.get(code, set())
    if extra:
        errors.append(f"special {code}: options {sorted(extra)} do not apply")
    if SPECIAL_RULES[code] not in str(q.get("rule_ref", "")).split("; "):
        errors.append(f"special {code} needs a question with rule_ref {SPECIAL_RULES[code]}")
    if code == "hand" and len(sp.get("hands") or []) not in (1, 4):
        errors.append("special hand: one figure or four")
    return errors


def check_scene(scene: dict, name: str, questions: dict) -> list[str]:
    errors: list[str] = []
    check_schema(scene, SCHEMA, "scene", errors)
    if errors:
        return errors
    qid = scene["question"]
    fig = scene.get("figure")
    want = f"{qid}-{fig}" if fig else qid
    if name != want:
        errors.append(f"file name {name} differs from {want} (question id, and -N for figure N)")
    q = questions.get(qid)
    if q is None:
        return errors + [f"question {qid} not found"]
    kinds = [k for k in ("road", "section", "panels", "closeup", "marking", "special") if k in scene]
    if len(kinds) != 1:
        return errors + ["a scene has exactly one of road, section, panels, closeup, marking, special"]
    if kinds[0] in ("closeup", "marking", "special"):
        if fig:
            errors.append(f"a {kinds[0]} scene is the picture of its question, not a numbered figure")
        if kinds[0] == "closeup":
            errors += check_closeup(scene["closeup"])
        elif kinds[0] == "marking":
            errors += check_marking(scene["marking"], q)
        else:
            errors += check_special(scene["special"], q)
        if not errors and scene.get("scene_verified") and scene.get("verified_sha256") != scene_hash(scene, q):
            errors.append("scene_verified is true but the scene or the question changed after the check "
                          "(verified_sha256 differs): check the scene again")
        return errors
    if fig and kinds[0] == "panels":
        errors.append("a figure scene is one picture: road or section, not panels")
    if "section" in scene and not fig:
        errors.append("a section scene is a figure of its question: set figure")
    if fig:
        refs = [x for x in q.get("figures") or [] if x.get("label") == fig]
        if not refs or refs[0].get("kind") != "scene" or refs[0].get("ref") != name:
            errors.append(f"question {qid} has no figure {fig} of kind scene with ref {name}")
    if kinds[0] == "road" and fig and q.get("shuffle_options", True) is not False:
        errors.append("the question of a figure scene needs shuffle_options false")
    if kinds[0] != "road":
        errors += check_sections(scene, q)
        if not errors and scene.get("scene_verified"):
            if scene.get("verified_sha256") != scene_hash(scene, q):
                errors.append("scene_verified is true but the scene or the question changed after the check "
                              "(verified_sha256 differs): check the scene again")
        return errors
    road = scene["road"]
    arms = road["arms"]
    t = road["type"]
    n = len(arms)
    if t == "cross" and n != 4 or t == "tee" and n != 3 or t == "roundabout" and n not in (3, 4):
        errors.append(f"road type {t} with {n} arms")
    if t == "straight" and (n != 2 or set(arms) not in ({"N", "S"}, {"E", "W"})):
        errors.append("straight road needs two opposite arms (N+S or E+W)")
    main = road.get("main") or []
    for a in main:
        if a not in arms:
            errors.append(f"main arm {a} missing")
    if main and t == "straight":
        errors.append("main road on a straight road")
    if "island_radius" in road and t != "roundabout":
        errors.append("island_radius only for a roundabout")

    def lanes(a, key, default):
        return int(arms[a].get(key, default))

    labels = []
    you = 0
    for i, v in enumerate(scene.get("vehicles") or []):
        p = f"vehicles[{i}]"
        a = v["arm"]
        if a not in arms:
            errors.append(f"{p}: arm {a} missing")
            continue
        lane = int(v.get("lane", 1))
        if v.get("outgoing"):
            if lane > lanes(a, "lanes_out", 1):
                errors.append(f"{p}: lane {lane} > lanes_out")
            if v.get("move", "none") != "none":
                errors.append(f"{p}: an outgoing vehicle has no move arrow")
        elif lane > lanes(a, "lanes_in", 1):
            errors.append(f"{p}: lane {lane} > lanes_in")
        move = v.get("move", "none")
        if t == "roundabout" and move != "none":
            errors.append(f"{p}: moves on a roundabout are drawn with arrows")
        if v["kind"] == "tram":
            if not arms[a].get("tram"):
                errors.append(f"{p}: tram on an arm without tracks")
            turns = [tuple(x) for x in road.get("tram_turns") or []]
            order = "NESW"
            side = {"left": order[(order.index(a) + 1) % 4], "right": order[(order.index(a) + 3) % 4]}.get(move)
            if move == "u_turn" or side and (a, side) not in turns:
                errors.append(f"{p}: trams only go straight without a turning track (road.tram_turns {a}->{side})")
            if move == "straight" and not arms.get(OPP[a], {}).get("tram"):
                errors.append(f"{p}: no tracks on the opposite arm")
        if move in ("straight", "left", "right") and t != "roundabout":
            h = {"N": (0, -1), "S": (0, 1), "E": (-1, 0), "W": (1, 0)}[a]
            r = (h[1], -h[0])
            want = {"straight": h, "right": r, "left": (-r[0], -r[1])}[move]
            target = {(0, 1): "N", (1, 0): "E", (0, -1): "S", (-1, 0): "W"}[want]
            if target not in arms:
                errors.append(f"{p}: move {move} leads to missing arm {target}")
            elif lanes(target, "lanes_out", 1) < 1:
                errors.append(f"{p}: move {move} into one-way arm {target}")
        if move == "u_turn" and lanes(a, "lanes_out", 1) < 1:
            errors.append(f"{p}: u-turn on a one-way arm")
        if v.get("role") == "you":
            you += 1
        if v.get("label"):
            labels.append(v["label"])
    for p in scene.get("pedestrians") or []:
        if p.get("label"):
            labels.append(p["label"])
    if you > 1:
        errors.append("more than one vehicle with role you")
    if len(set(labels)) != len(labels):
        errors.append("labels repeat")
    for lab in labels:
        if not lab.isdigit() and not _letter_used(lab, q["question"]):
            errors.append(f"label {lab} is not used as a word in the question text")

    if not errors and t != "roundabout":
        errors += _overlaps(scene)
    if not errors and t != "roundabout":
        errors += _picture_overlaps(scene)
        errors += check_tram_turns(scene["road"])

    if road.get("solid_through") and (t != "tee" or any(
            arms[a].get("center_line") != "solid" for a in arms if OPP[a] in arms)):
        errors.append("solid_through: a tee whose through road has a solid centre line")
    for i, v in enumerate(scene.get("vehicles") or []):
        if v.get("tight") and (v.get("move") != "left" or v["kind"] == "tram"):
            errors.append(f"vehicles[{i}]: tight only with a left turn, not a tram")
    if scene.get("houses") and scene["houses"] not in arms:
        errors.append("houses on a missing arm")
    lights = scene.get("lights") or []
    if len({(x["arm"], bool(x.get("exit"))) for x in lights}) != len(lights):
        errors.append("more than one traffic light on an arm")
    if any(x.get("stop_line") and not x.get("exit") for x in lights):
        errors.append("lights: stop_line only with exit (else arms.stop_line)")
    for x in lights:
        if x["arm"] not in arms:
            errors.append(f"light on missing arm {x['arm']}")
    for i, s in enumerate(scene.get("signs") or []):
        p = f"signs[{i}]"
        code, a = s["code"], s["arm"]
        if "number" in s and code != "3.24":
            errors.append(f"{p}: number only on 3.24")
        if a not in arms:
            errors.append(f"{p}: arm {a} missing")
        if not (SIGN_SVG_DIR / f"{code}.svg").exists():
            errors.append(f"{p}: no drawn picture data/signs/svg/{code}.svg for sign {code}")
        if code in ("2.1",) or code.startswith("2.3."):
            # on a straight road there is no junction to give main arms to: 2.1 alone names the road
            if a not in main and not (t == "straight" and code == "2.1"):
                errors.append(f"{p}: {code} stands on the main road, {a} is not in road.main")
        if code in ("2.4", "2.5") and (not main or a in main):
            errors.append(f"{p}: {code} stands on a secondary road; road.main must exist and not contain {a}")
        if "7.13" in (s.get("plates") or []) and not main:
            errors.append(f"{p}: plate 7.13 needs road.main")
    if scene.get("railway") and scene["railway"]["arm"] not in arms:
        errors.append("railway on a missing arm")

    if scene.get("scene_verified"):
        h = scene_hash(scene, q)
        if scene.get("verified_sha256") != h:
            errors.append("scene_verified is true but the scene or the question changed after the check "
                          "(verified_sha256 differs): check the scene again")
    return errors
