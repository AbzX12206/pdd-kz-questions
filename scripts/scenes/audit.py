"""Classify questions that need a picture (stage 1 of the scenes work).

A question "needs a picture" if needs_image is true or its text refers to a picture
(сурет/сызба/схема/бейне... used about the situation). Each one gets one type:

  sign, marking            the question is about a sign or a marking (its meaning, its zone);
  scene:<kind>             a road situation: intersection, overtaking, lanes, stopping,
                           railway, controller, traffic_light, other;
  first_aid, other.

Rules are keyword based and deterministic (and approximate: see docs/IMAGES_AUDIT.md).
Usage: python scripts/scenes/audit.py [--json out.json]   prints the counts table of docs/IMAGES_AUDIT.md
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from signs_common import kinds_by_code, load_questions, load_signs, resolve_kind  # noqa: E402

SCENE_KINDS = ["intersection", "overtaking", "lanes", "stopping", "railway", "controller", "traffic_light", "other"]

# A picture reference in the text, about the situation (not "протектор суреті", "сурет түсіру").
PICTURE_RE = re.compile(r"(суретте|суреттегі|сызбада|сызбадағы|схемада|бейнеленген|көрсетілген жағдай)", re.I)

# The question is about a sign or marking itself (its meaning, form, zone), not a situation.
ABOUT_SIGN_RE = re.compile(
    r"(белгісі|белгілері|таңбасы|таңбалары|тақтайшасы|сызығы|белгі|таңба)[^.?]{0,40}"
    r"(нені|не білдіреді|нені білдіреді|нені хабарлайды|нені көрсетеді|қайсы|қандай болады|қалай|қай жерде|қандай|аймағы)",
    re.I)
ASKS_WHICH_SIGN_RE = re.compile(r"(қай белгі|қандай белгі|қай таңба|қандай таңба|белгі қайсы|таңба қайсы)", re.I)

KIND_RULES = [
    ("controller", re.compile(r"реттеуші", re.I)),
    ("railway", re.compile(r"теміржол|өтпе(?!лі|к)|шлагбаум", re.I)),
    ("traffic_light", re.compile(r"бағдаршам|сигнал(ы|ың)? жан|жасыл|сары сигнал|қызыл сигнал|қосымша секция", re.I)),
    ("intersection", re.compile(r"қиылыс|басты жол|екінші дәрежелі|шеңберлі|оңға бұрыл|солға бұрыл|кері бұрыл|жол бер", re.I)),
    ("overtaking", re.compile(r"басып оз|қарсы келіп|айналып өт|қарсы жүру жолағ", re.I)),
    ("stopping", re.compile(r"аялда|тоқтап тұр|тұрақ|тоқтат", re.I)),
    ("lanes", re.compile(r"жолақ|жүру бөлігінің (оң|сол)|қатар|шеткі|орналас", re.I)),
]


def classify(q: dict, kinds: dict) -> str:
    text = q["question"]
    if q["topic"] == "pervaya_pomosch":
        return "first_aid"
    codes = q.get("sign_codes") or []
    code_kinds = [resolve_kind(q, c, kinds) for c in codes]
    about_sign = bool(ABOUT_SIGN_RE.search(text) or ASKS_WHICH_SIGN_RE.search(text)) or q["topic"] in ("znaki", "razmetka")
    if about_sign and codes:
        return "marking" if code_kinds and all(k == "marking" for k in code_kinds) else "sign"
    if about_sign and not codes and q["topic"] in ("znaki", "razmetka") and not any(r.search(text) for _, r in KIND_RULES[:4]):
        return "marking" if q["topic"] == "razmetka" else "sign"
    for kind, rx in KIND_RULES:
        if rx.search(text):
            return "scene:" + kind
    if codes:
        return "marking" if all(k == "marking" for k in code_kinds) else "sign"
    return "scene:other" if q.get("needs_image") else "other"


def needs_picture(q: dict) -> bool:
    return bool(q.get("needs_image")) or bool(PICTURE_RE.search(q["question"]))


def covered_by_signs(q: dict, signs_by: dict, kinds: dict) -> bool:
    """Same rule as SignCatalog.PicturesForQuestion: some sign code resolves to a verified record with a picture."""
    for c in q.get("sign_codes") or []:
        k = resolve_kind(q, c, kinds)
        r = signs_by.get((c, k))
        if r and r.get("verified") and r.get("image"):
            return True
    return False


def audit():
    qs = load_questions()
    signs = load_signs()
    kinds = kinds_by_code(signs)
    signs_by = {(s["code"], s["kind"]): s for s in signs}
    out = []
    for q in qs:
        if not needs_picture(q):
            continue
        out.append({
            "id": q["id"], "topic": q["topic"], "status": q["status"], "needs_image": bool(q.get("needs_image")),
            "type": classify(q, kinds), "sign_codes": q.get("sign_codes") or [],
            "covered_by_signs": covered_by_signs(q, signs_by, kinds), "difficulty": q.get("difficulty"),
            "question": q["question"],
        })
    return out


def verified_scenes() -> set:
    p = Path(__file__).resolve().parents[2] / "data" / "scenes" / "index.json"
    if not p.exists():
        return set()
    return {e["question"] for e in json.loads(p.read_text(encoding="utf-8"))["scenes"] if e.get("verified")}


def table(rows: list) -> str:
    scenes = verified_scenes()
    lines = ["| Тип | Вопросов | С официальным рисунком знака | Со сценой | Без картинки |", "|---|---:|---:|---:|---:|"]
    tot = [0, 0, 0, 0]
    for k in sorted({r["type"] for r in rows}):
        rs = [r for r in rows if r["type"] == k]
        v = [len(rs), sum(r["covered_by_signs"] for r in rs), sum(r["id"] in scenes for r in rs),
             sum(not r["covered_by_signs"] and r["id"] not in scenes for r in rs)]
        tot = [a + b for a, b in zip(tot, v)]
        lines.append(f"| {k} | {v[0]} | {v[1]} | {v[2]} | {v[3]} |")
    lines.append(f"| **всего** | **{tot[0]}** | **{tot[1]}** | **{tot[2]}** | **{tot[3]}** |")
    return "\n".join(lines)


if __name__ == "__main__":
    rows = audit()
    if len(sys.argv) > 2 and sys.argv[1] == "--json":
        Path(sys.argv[2]).write_text(json.dumps(rows, ensure_ascii=False, indent=1), encoding="utf-8")
    print(table(rows))
