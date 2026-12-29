"""Shared helpers for road signs (Appendix 1) and road markings (Appendix 2).

A code such as 1.13 can be both a sign and a marking. The kind used by a question
is resolved from its rule_ref ("1-қосымша, X" = sign, "2-қосымша, X" = marking),
then from its topic, otherwise it is a sign (questions say "белгі" for signs).
The app uses the same rule (PddTest.Core/Signs/SignCatalog.cs).
"""
from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data"
SIGNS_JSON = DATA / "signs.json"
SIGNS_DIR = DATA / "signs"
SVG_DIR = SIGNS_DIR / "svg"
# Pictures drawn for one question each (data/signs/variants.json, "drawn": true): <code>-<id>.svg
DRAWN_DIR = SIGNS_DIR / "drawn"

GROUP_KEYS = {
    ("sign", "1"): "sign-1", ("sign", "2"): "sign-2", ("sign", "3"): "sign-3", ("sign", "4"): "sign-4",
    ("sign", "5"): "sign-5", ("sign", "6"): "sign-6", ("sign", "7"): "sign-7",
    ("marking", "1"): "marking-1", ("marking", "2"): "marking-2",
}


def load_questions():
    q = json.loads((DATA / "questions.json").read_text(encoding="utf-8"))
    return q["questions"] if isinstance(q, dict) else q


def load_signs():
    return json.loads(SIGNS_JSON.read_text(encoding="utf-8"))["signs"]


def group_key(kind: str, group: str) -> str:
    m = re.match(r"\s*(\d+)", group or "")
    return GROUP_KEYS.get((kind, m.group(1) if m else ""), f"{kind}-?")


def svg_name(kind: str, code: str) -> str:
    """File name of a picture: signs use the bare code (3.24.svg), markings get a prefix (m1.14.1.svg)."""
    return f"{code}.svg" if kind == "sign" else f"m{code}.svg"


def kinds_by_code(signs):
    out = {}
    for s in signs:
        out.setdefault(s["code"], set()).add(s["kind"])
    return out


def resolve_kind(question: dict, code: str, kinds: dict):
    """Kind ("sign"/"marking") a question means by code; None if the code is in neither appendix."""
    k = kinds.get(code)
    if not k:
        return None
    if len(k) == 1:
        return next(iter(k))
    rr = question.get("rule_ref") or ""
    tail = r"(?![\d.]*\d)"
    m1 = re.search(r"1-қосымша,\s*" + re.escape(code) + tail, rr) is not None
    m2 = re.search(r"2-қосымша,\s*" + re.escape(code) + tail, rr) is not None
    if m2 and not m1:
        return "marking"
    if m1 and not m2:
        return "sign"
    if question.get("topic") == "razmetka":
        return "marking"
    return "sign"
