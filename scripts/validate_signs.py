#!/usr/bin/env python3
"""Check data/signs.json, data/signs/svg and data/signs/official.

- every SVG parses, uses only the subset the app can draw, has no scripts, event handlers or links;
- (kind, code) pairs are unique and every record has a Kazakh name;
- every svg path in signs.json exists and every SVG file belongs to a record;
- official pictures: listed in data/signs/official/index.json with the sha256 of the file, real JPEG/PNG data (checked
  by magic bytes, no other content), at most 64 KB each, every file belongs to a record; doubtful codes have none;
- a second official picture of a code (variants): the same file checks; every question in data/signs/variants.json exists,
  has the code in sign_codes and is listed once per code; signs.json agrees with variants.json;
- a picture drawn for single questions (variants with "drawn": true, data/signs/drawn/<code>-<id>.svg): the SVG checks,
  a check with a basis and the sha256 of the checked file; every file in data/signs/drawn belongs to an entry;
- verified: true only with a picture, a basis and the checked file's sha256 in data/signs/verification.json;
- every code from sign_codes in questions.json has a record (or is listed in data/signs/no_record.txt).

Usage: python scripts/validate_signs.py   (exit code 1 on errors)
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from signs_common import DATA, DRAWN_DIR, SIGNS_DIR, SVG_DIR, kinds_by_code, load_questions, load_signs, resolve_kind, svg_name  # noqa: E402

NS = "{http://www.w3.org/2000/svg}"
MAX_BYTES = 8 * 1024
ALLOWED = {
    "svg": {"xmlns", "viewBox", "width", "height"},
    "g": {"fill", "stroke", "stroke-width", "transform"},
    "rect": {"x", "y", "width", "height", "rx", "fill", "stroke", "stroke-width", "transform"},
    "circle": {"cx", "cy", "r", "fill", "stroke", "stroke-width"},
    "polygon": {"points", "fill", "stroke", "stroke-width", "stroke-linejoin", "transform"},
    "path": {"d", "fill", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "transform"},
    "text": {"x", "y", "font-size", "font-family", "font-weight", "text-anchor", "fill"},
}
COLOR_RE = re.compile(r"^(#[0-9A-Fa-f]{6}|none)$")
TRANSFORM_RE = re.compile(r"^(\s*(rotate|translate|scale)\([-\d.,\s]+\)\s*)+$")
PATH_RE = re.compile(r"^[MLHVQCZmlhvqcz\d\s.,-]+$")
NUM = {"x", "y", "width", "height", "rx", "cx", "cy", "r", "stroke-width", "font-size"}


def check_svg(f: Path, errors: list):
    raw = f.read_bytes()
    if len(raw) > MAX_BYTES:
        errors.append(f"{f.name}: {len(raw)} bytes, limit {MAX_BYTES}")
    low = raw.decode("utf-8", "replace").lower()
    for bad in ("<script", "<!doctype", "<!entity", "href", "url(", "javascript:", "<foreignobject", "<image"):
        if bad in low:
            errors.append(f"{f.name}: forbidden content {bad!r}")
    try:
        root = ET.fromstring(raw)
    except ET.ParseError as e:
        errors.append(f"{f.name}: not well-formed XML: {e}")
        return
    if root.tag != NS + "svg":
        errors.append(f"{f.name}: root element is not <svg>")
    vb = (root.get("viewBox") or "").split()
    if len(vb) != 4 or not all(re.fullmatch(r"-?\d+(\.\d+)?", v) for v in vb):
        errors.append(f"{f.name}: missing or bad viewBox")
    for el in root.iter():
        tag = el.tag.replace(NS, "")
        if tag not in ALLOWED:
            errors.append(f"{f.name}: element <{tag}> is not in the supported subset")
            continue
        for a, v in el.attrib.items():
            if a not in ALLOWED[tag]:
                errors.append(f"{f.name}: <{tag}> attribute {a!r} is not supported")
            elif a.startswith("on"):
                errors.append(f"{f.name}: event handler {a}")
            elif a in ("fill", "stroke") and not COLOR_RE.match(v):
                errors.append(f"{f.name}: <{tag}> {a}={v!r} is not #RRGGBB or none")
            elif a == "transform" and not TRANSFORM_RE.match(v):
                errors.append(f"{f.name}: transform {v!r} not supported")
            elif a == "d" and not PATH_RE.match(v):
                errors.append(f"{f.name}: path data uses unsupported commands")
            elif a in NUM and not re.fullmatch(r"-?\d+(\.\d+)?", v):
                errors.append(f"{f.name}: <{tag}> {a}={v!r} is not a number")
        if tag == "text" and not (el.text or "").strip():
            errors.append(f"{f.name}: empty <text>")


def check_variants(signs, official, errors):
    path = SIGNS_DIR / "variants.json"
    chosen = json.loads(path.read_text(encoding="utf-8"))["variants"] if path.exists() else []
    questions = {q["id"]: q for q in load_questions()}
    seen = set()
    expected = {}
    drawn_expected = {}
    drawn_files = set()
    for c in chosen:
        where = f"variants.json: {c['code']} {c['id']}"
        if c.get("drawn"):
            f = DRAWN_DIR / f"{c['code']}-{c['id']}.svg"
            drawn_files.add(f.name)
            if not f.exists():
                errors.append(f"{where}: {f.name} is missing (run scripts/draw_signs.py)")
                continue
            check_svg(f, errors)
            chk = c.get("check") or {}
            if not (chk.get("verified") and chk.get("basis") and chk.get("date")):
                errors.append(f"{where}: the drawn picture has not been checked (check: verified, basis, date)")
            elif chk.get("svg_sha256") != hashlib.sha256(f.read_bytes()).hexdigest():
                errors.append(f"{where}: {f.name} changed after the check, check it again")
            pic = {"file": f"signs/drawn/{f.name}", "format": "svg"}
            target = drawn_expected
        else:
            pic = next((p for p in official["images"].get(c["code"], {}).get("variants", []) if p["id"] == c["id"]), None)
            target = expected
        if pic is None:
            errors.append(f"{where}: no such picture in official/index.json")
            continue
        if not c["questions"]:
            errors.append(f"{where}: no questions")
        for qid in c["questions"]:
            if c["code"] not in (questions.get(qid, {}).get("sign_codes") or []):
                errors.append(f"{where}: question {qid} is missing or has no such sign code")
            if (c["code"], qid) in seen:
                errors.append(f"{where}: question {qid} is listed twice for this code")
            seen.add((c["code"], qid))
        target.setdefault(c["code"], []).append(
            {"id": c["id"], "image": pic["file"], "image_format": pic["format"], "questions": c["questions"]})
    for code, lst in drawn_expected.items():
        expected[code] = expected.get(code, []) + lst
    for f in DRAWN_DIR.glob("*"):
        if f.name not in drawn_files:
            errors.append(f"drawn/{f.name}: no entry in variants.json uses this file")
    actual = {s["code"]: s["variants"] for s in signs if s["kind"] == "sign" and s.get("variants")}
    if actual != expected:
        errors.append("signs.json: variants differ from variants.json (run scripts/build_signs.py)")


def main():
    errors = []
    signs = load_signs()
    seen = set()
    for s in signs:
        key = (s["kind"], s["code"])
        if key in seen:
            errors.append(f"duplicate record {key}")
        seen.add(key)
        if not (s.get("name_kk") or "").strip():
            errors.append(f"{key}: no name_kk")
        for field in ("group_key", "group_name_kk", "related_rule_ref", "verified"):
            if field not in s:
                errors.append(f"{key}: missing field {field}")
        if s.get("svg"):
            if not (DATA / s["svg"]).exists():
                errors.append(f"{key}: svg {s['svg']} does not exist")
            if not s.get("source"):
                errors.append(f"{key}: picture without source")
        img = s.get("image")
        if img:
            if not (DATA / img).exists():
                errors.append(f"{key}: image {img} does not exist")
            fmt = {".svg": "svg", ".jpg": "jpeg", ".png": "png"}.get(Path(img).suffix.lower())
            if fmt != s.get("image_format"):
                errors.append(f"{key}: image_format {s.get('image_format')!r} does not match {img}")
            if not img.startswith(("signs/svg/", "signs/official/")):
                errors.append(f"{key}: image outside data/signs: {img}")
            if not s.get("source"):
                errors.append(f"{key}: image without source")
        if s.get("verified") and not (img and s.get("verified_basis")):
            errors.append(f"{key}: verified without a picture or a basis")
    official_dir = SIGNS_DIR / "official"
    idx_path = official_dir / "index.json"
    official = json.loads(idx_path.read_text(encoding="utf-8")) if idx_path.exists() else {"images": {}, "doubtful": {}}
    used_images = {s["image"] for s in signs if s.get("image")}
    used_images |= {v["image"] for s in signs for v in s.get("variants", [])}
    all_official = [(c, x) for c, e in official["images"].items() for x in [e, *e.get("variants", [])]]
    check_variants(signs, official, errors)
    for code, e in all_official:
        f = DATA / e["file"]
        if not f.exists():
            errors.append(f"official/index.json: {code}: {e['file']} missing")
            continue
        raw = f.read_bytes()
        if hashlib.sha256(raw).hexdigest() != e["sha256"]:
            errors.append(f"official/index.json: {code}: {f.name} differs from the extracted file (sha256)")
        if e["format"] == "jpeg" and not (raw.startswith(b"\xff\xd8\xff") and raw.rstrip(b"\x00").endswith(b"\xff\xd9")):
            errors.append(f"{f.name}: not a complete JPEG")
        if e["format"] == "png" and not raw.startswith(b"\x89PNG\r\n\x1a\n"):
            errors.append(f"{f.name}: not a PNG")
        if len(raw) > 64 * 1024:
            errors.append(f"{f.name}: {len(raw)} bytes, more than 64 KB")
        if e.get("kk_code", code) != code or e.get("ru_code", code) != code:
            errors.append(f"official/index.json: {code}: the Kazakh and Russian matchings disagree")
        if e["file"] not in used_images:
            errors.append(f"{f.name}: no record in signs.json uses this file (run scripts/build_signs.py)")
    shas = [e["sha256"] for _, e in all_official]
    if len(shas) != len(set(shas)):
        errors.append("official/index.json: the same picture is used for several codes")
    for f in official_dir.glob("*"):
        if f.name != "index.json" and f.name not in {Path(e["file"]).name for _, e in all_official}:
            errors.append(f"official/{f.name}: not listed in official/index.json")
    for code in official.get("doubtful", {}):
        if code in official["images"]:
            errors.append(f"official: doubtful code {code} has a picture")
    referenced = {Path(s["svg"]).name for s in signs if s.get("svg")}
    files = sorted(SVG_DIR.glob("*.svg"))
    for f in files:
        check_svg(f, errors)
        if f.name not in referenced:
            errors.append(f"{f.name}: no record in signs.json uses this file (run scripts/build_signs.py)")
    ver = json.loads((SIGNS_DIR / "verification.json").read_text(encoding="utf-8"))["entries"]
    for k, v in ver.items():
        kind, _, code = k.partition(":")
        if (kind, code) not in seen:
            errors.append(f"verification.json: unknown record {k}")
        if v.get("verified") and not v.get("basis"):
            errors.append(f"verification.json: {k} verified without basis")
        if v.get("verified"):
            f = SVG_DIR / svg_name(kind, code)
            if not f.exists():
                errors.append(f"verification.json: {k} verified but {f.name} is missing")
            elif v.get("svg_sha256") != hashlib.sha256(f.read_bytes()).hexdigest():
                errors.append(f"verification.json: {k}: {f.name} changed after the check, verify it again "
                              "(or set verified: false)")

    allowed_missing = set()
    nr = SIGNS_DIR / "no_record.txt"
    if nr.exists():
        allowed_missing = {ln.split("#")[0].strip() for ln in nr.read_text(encoding="utf-8").splitlines()} - {""}
    kinds = kinds_by_code(signs)
    by_key = {(s["kind"], s["code"]): s for s in signs}
    used = set()
    for q in load_questions():
        for c in q.get("sign_codes") or []:
            k = resolve_kind(q, c, kinds)
            if k is None:
                if c not in allowed_missing:
                    errors.append(f"{q['id']}: sign code {c} has no record in signs.json")
                continue
            used.add((k, c))
    with_pic = sorted(k for k in used if by_key[k].get("svg"))
    verified = sorted(k for k in used if by_key[k].get("verified"))
    for e in errors:
        print("ERROR:", e)
    # Owner-approved corrections (data/signs_overrides.json) are in signs.json, each with its source.
    ov_path = DATA / "signs_overrides.json"
    if ov_path.exists():
        recs = {f"{s['kind']}:{s['code']}": s for s in signs}
        for o in json.loads(ov_path.read_text(encoding="utf-8"))["overrides"]:
            r = recs.get(o["key"])
            if r is None:
                errors.append(f"signs_overrides.json: {o['key']} not in signs.json")
                continue
            if not o.get("source") or r.get("override_source") != o["source"]:
                errors.append(f"signs_overrides.json: {o['key']} without the source in signs.json")
            for field, value in o["fields"].items():
                if r.get(field) != value:
                    errors.append(f"signs_overrides.json: {o['key']}.{field} is not applied (run build_signs.py)")
        for r in signs:
            if r.get("override_fields") and f"{r['kind']}:{r['code']}" not in {o["key"] for o in json.loads(ov_path.read_text(encoding="utf-8"))["overrides"]}:
                errors.append(f"{r['kind']}:{r['code']}: override_fields without an entry in signs_overrides.json")
    print(f"records: {len(signs)}, svg files: {len(files)}, verified: {sum(bool(s.get('verified')) for s in signs)}")
    print(f"codes used by questions: {len(used)}, with picture: {len(with_pic)}, verified: {len(verified)}")
    print(f"Errors: {len(errors)}")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
