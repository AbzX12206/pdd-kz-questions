"""Checks of a scene file: the JSON Schema subset of scene.schema.json, then the rules a schema cannot say.

Schema keywords supported: type, enum, required, properties, additionalProperties: false, items,
minItems, maxItems, uniqueItems, minimum, maximum, minLength, pattern, $ref (#/definitions/...).
Unknown keywords in the schema file make the check fail, so the schema cannot silently promise more.

Rules (semantic):
- file name = question id; the question exists; schema_version 1;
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
    out = [f"{n} is not fully inside the picture (move it or set view.center / view.width)"
           for n, b in items if b[0] < frame[0] or b[1] < frame[1] or b[2] > frame[2] or b[3] > frame[3]]
    items = [it for it in items if not it[0].startswith("vehicles")]
    for i in range(len(items)):
        for j in range(i + 1, len(items)):
            (na, a), (nb, b) = items[i], items[j]
            if a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3]:
                out.append(f"{na} and {nb} overlap (move the sign with dist)")
    return out


def check_scene(scene: dict, name: str, questions: dict) -> list[str]:
    errors: list[str] = []
    check_schema(scene, SCHEMA, "scene", errors)
    if errors:
        return errors
    qid = scene["question"]
    if name != qid:
        errors.append(f"file name {name} differs from question {qid}")
    q = questions.get(qid)
    if q is None:
        return errors + [f"question {qid} not found"]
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
            if move not in ("none", "straight"):
                errors.append(f"{p}: trams only go straight in format 1")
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

    lights = scene.get("lights") or []
    if len({x["arm"] for x in lights}) != len(lights):
        errors.append("more than one traffic light on an arm")
    for x in lights:
        if x["arm"] not in arms:
            errors.append(f"light on missing arm {x['arm']}")
    for i, s in enumerate(scene.get("signs") or []):
        p = f"signs[{i}]"
        code, a = s["code"], s["arm"]
        if a not in arms:
            errors.append(f"{p}: arm {a} missing")
        if not (SIGN_SVG_DIR / f"{code}.svg").exists():
            errors.append(f"{p}: no drawn picture data/signs/svg/{code}.svg for sign {code}")
        if code in ("2.1",) or code.startswith("2.3."):
            if a not in main:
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
