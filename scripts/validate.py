#!/usr/bin/env python3
"""Validate data/questions.json against the rules of this repository.

Exit code 0 means no errors. Any error gives exit code 1.

Usage:
  python scripts/validate.py              full check (CI): quotas and distributions are errors
  python scripts/validate.py --partial    while the base is being written: quotas are warnings
  python scripts/validate.py --file data/parts/znaki.json --partial   check one part file
"""
from __future__ import annotations

import argparse
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import (  # noqa: E402
    CATEGORIES, DATA, FIRST_AID_DOCS, QTYPES, build_first_aid_index, build_ref_index, first_aid_doc, letters_stats,
    load_config, load_json, load_questions, split_refs,
)
from similarity import similar_pairs  # noqa: E402

REQUIRED = {
    "id": str, "topic": str, "qtype": str, "question": str, "options": list, "correct": int,
    "explanation": str, "rule_ref": str, "difficulty": int, "sign_codes": list,
    "needs_image": bool, "applies_to": list, "lang": str, "origin": str,
    "pdd_edition": str, "status": str, "native_reviewed": bool,
}
# First aid questions (rule_ref into data/sources/first_aid/*.md) name their document; see SOURCE.md there.
OPTIONAL = {"source_doc": str, "figures": list, "shuffle_options": bool}
# Questions whose options name numbered pictures ("1-сурет", "екеуінде де", ...): their order must stay.
FIGURE_OPTION_RE = re.compile(r"(?<!\w)[1-4]-сурет|(екеуінде|үшеуінде|ешқайсысында|барлығында) (да|де)(?!\w)", re.IGNORECASE)
FIGURE_KINDS = ("scene", "sign", "marking")
ID_RE = re.compile(r"^([a-z_]+)-(\d{3,4})$")
SENT_RE = re.compile(r"[.!?…]+(?:\s|$)")


class Report:
    def __init__(self):
        self.errors, self.warnings = [], []

    def err(self, msg):
        self.errors.append(msg)

    def warn(self, msg):
        self.warnings.append(msg)


def has_marker(text: str, markers) -> bool:
    t = text.lower()
    return any(m in t for m in markers)


def check_item(q, cfg, refs, glossary_avoid, rep: Report, fa_refs=None):
    qid = q.get("id", "<no id>")
    bad = False
    for field, typ in REQUIRED.items():
        if field not in q:
            rep.err(f"{qid}: missing field '{field}'")
            bad = True
        elif (typ is int and isinstance(q[field], bool)) or not isinstance(q[field], typ):
            rep.err(f"{qid}: field '{field}' must be {typ.__name__}")
            bad = True
    for field, typ in OPTIONAL.items():
        if field in q and not isinstance(q[field], typ):
            rep.err(f"{qid}: field '{field}' must be {typ.__name__}")
            bad = True
    extra = set(q) - set(REQUIRED) - set(OPTIONAL)
    if extra:
        rep.err(f"{qid}: unknown fields {sorted(extra)}")
    if bad:
        return
    m = ID_RE.match(q["id"])
    if not m or m.group(1) != q["topic"]:
        rep.err(f"{qid}: id must look like '<topic>-001'")
    if q["topic"] not in cfg["topics"]:
        rep.err(f"{qid}: unknown topic '{q['topic']}'")
    if q["qtype"] not in QTYPES:
        rep.err(f"{qid}: qtype must be one of {sorted(QTYPES)}")
    opts = q["options"]
    if not 3 <= len(opts) <= 6:
        rep.err(f"{qid}: options count {len(opts)} is outside 3..6")
    if any(not isinstance(o, str) or not o.strip() for o in opts):
        rep.err(f"{qid}: empty option")
    elif len({o.strip().lower() for o in opts}) != len(opts):
        rep.err(f"{qid}: repeated option text")
    if not 0 <= q["correct"] < len(opts):
        rep.err(f"{qid}: correct index {q['correct']} out of range")
    if q["difficulty"] not in (1, 2, 3):
        rep.err(f"{qid}: difficulty must be 1, 2 or 3")
    if q["lang"] != "kk":
        rep.err(f"{qid}: lang must be 'kk'")
    if q["origin"] != "original":
        rep.err(f"{qid}: origin must be 'original'")
    if q["pdd_edition"] != cfg["pdd_edition"]:
        rep.err(f"{qid}: pdd_edition must be '{cfg['pdd_edition']}'")
    if q["status"] not in ("ok", "needs_review"):
        rep.err(f"{qid}: status must be 'ok' or 'needs_review'")
    if q["native_reviewed"] is not False and q["native_reviewed"] is not True:
        rep.err(f"{qid}: native_reviewed must be boolean")
    if not q["applies_to"] or any(c not in CATEGORIES for c in q["applies_to"]):
        rep.err(f"{qid}: applies_to must be a non-empty list of {sorted(CATEGORIES)}")
    # rule references
    parts = split_refs(q["rule_ref"])
    if not parts:
        rep.err(f"{qid}: empty rule_ref")
    docs = split_refs(q.get("source_doc", ""))
    for d in docs:
        if d not in FIRST_AID_DOCS.values():
            rep.err(f"{qid}: source_doc '{d}' is not one of {sorted(FIRST_AID_DOCS.values())}")
    for r in parts:
        doc = first_aid_doc(r)
        if doc:
            if fa_refs is None or r not in fa_refs:
                rep.err(f"{qid}: rule_ref '{r}' is not found in data/sources/first_aid/")
            if doc not in docs:
                rep.err(f"{qid}: rule_ref '{r}' is from {doc}, which is not in source_doc")
        elif r not in refs:
            rep.err(f"{qid}: rule_ref '{r}' is not found in data/sources/pdd_text_kk.md")
    if docs and not any(first_aid_doc(r) for r in parts):
        rep.err(f"{qid}: source_doc is only for rule_ref into data/sources/first_aid/")
    if q["topic"] == "pervaya_pomosch" and (not docs or any(not first_aid_doc(r) for r in parts)):
        rep.err(f"{qid}: a first aid question needs source_doc and rule_ref into data/sources/first_aid/ only")
    for code in q["sign_codes"]:
        if f"1-қосымша, {code}" not in refs and f"2-қосымша, {code}" not in refs:
            rep.err(f"{qid}: sign code '{code}' is not in Appendix 1 or 2")
    if q["sign_codes"] and not q["needs_image"]:
        rep.warn(f"{qid}: has sign_codes but needs_image is false")
    check_figures(q, rep)
    # explanation length: 1..3 sentences
    sentences = [s for s in SENT_RE.split(q["explanation"].strip()) if s.strip()]
    if not 1 <= len(sentences) <= 3:
        rep.err(f"{qid}: explanation must have 1-3 sentences (has {len(sentences)})")
    # text checks
    text = " ".join([q["question"], *opts, q["explanation"]])
    low = text.lower()
    for kw in cfg["forbidden_keywords"]:
        if re.search(rf"(?<!\w){re.escape(kw.lower())}", low):
            rep.err(f"{qid}: forbidden keyword '{kw}' (fines and penalties are out of scope)")
    for bad, good in glossary_avoid:
        if re.search(rf"(?<![\w-]){re.escape(bad)}", low):
            rep.err(f"{qid}: use the glossary term '{good}' instead of '{bad}'")
    total, cyr, kz = letters_stats(text)
    if total and cyr / total < 0.9:
        rep.err(f"{qid}: too many non-Cyrillic letters")
    if total and kz / total < 0.01 and len(text) > 40:
        rep.err(f"{qid}: text does not look Kazakh (no Kazakh-specific letters)")
    return parts


_SIGN_CODES = None


def _sign_codes():
    global _SIGN_CODES
    if _SIGN_CODES is None:
        path = DATA / "signs.json"
        _SIGN_CODES = {(s.get("kind"), s.get("code")) for s in load_json(path)["signs"]} if path.exists() else set()
    return _SIGN_CODES


def check_figures(q, rep: Report):
    """figures: [{label "1".."4", kind scene|sign|marking, ref}], at most 4, labels unique;
    a scene ref is a file data/scenes/<ref>.json of this question (figure = label); sign and marking refs are codes
    in data/signs.json. Options naming pictures need shuffle_options false; a scene with panels too."""
    qid = q["id"]
    figs = q.get("figures")
    opts = q["options"]
    fixed = q.get("shuffle_options", True) is False
    if "shuffle_options" in q and q["shuffle_options"] is not False:
        rep.err(f"{qid}: write shuffle_options only as false (true is the default)")
    if figs is not None:
        if not figs or len(figs) > 4:
            rep.err(f"{qid}: figures must have 1-4 items")
        labels = []
        for i, fg in enumerate(figs):
            p = f"{qid}: figures[{i}]"
            if not isinstance(fg, dict) or set(fg) != {"label", "kind", "ref"}:
                rep.err(f"{p} must be an object with label, kind, ref")
                continue
            label, kind, ref = fg["label"], fg["kind"], fg["ref"]
            labels.append(label)
            if label not in ("1", "2", "3", "4"):
                rep.err(f"{p}: label must be 1-4")
            if kind not in FIGURE_KINDS:
                rep.err(f"{p}: kind must be one of {FIGURE_KINDS}")
            elif kind == "scene":
                if ref != f"{qid}-{label}":
                    rep.err(f"{p}: a scene figure is data/scenes/{qid}-{label}.json (ref {qid}-{label})")
                elif not (DATA / "scenes" / f"{ref}.json").exists():
                    rep.err(f"{p}: data/scenes/{ref}.json does not exist")
                elif q["status"] == "ok" and not load_json(DATA / "scenes" / f"{ref}.json").get("scene_verified"):
                    rep.err(f"{p}: status ok needs a verified scene {ref}")
            elif (kind, ref) not in _sign_codes():
                rep.err(f"{p}: {kind} {ref} is not in data/signs.json")
        if labels != [str(k + 1) for k in range(len(labels))]:
            rep.err(f"{qid}: figure labels must be 1..{len(labels)} in order")
        if not fixed:
            rep.err(f"{qid}: a question with figures needs shuffle_options false")
        if q["needs_image"] is not True:
            rep.err(f"{qid}: a question with figures needs needs_image true")
    if any(FIGURE_OPTION_RE.search(o) for o in opts if isinstance(o, str)):
        if not fixed:
            rep.err(f"{qid}: options name pictures; set shuffle_options false")
        n = len(figs or [])
        if not n:
            scene = DATA / "scenes" / f"{qid}.json"
            if scene.exists():
                sc = load_json(scene)
                n = len(sc.get("panels") or [])
                if n and q["status"] == "ok" and not sc.get("scene_verified"):
                    rep.err(f"{qid}: status ok needs a verified scene with panels")
        if not n:
            rep.err(f"{qid}: options name pictures, but the question has no figures and no scene with panels")
        for o in opts:
            m = re.search(r"(?<!\w)([1-4])-сурет", o)
            if m and int(m.group(1)) > n:
                rep.err(f"{qid}: option '{o}' names a picture that does not exist ({n} pictures)")


def check_distributions(items, cfg, rep: Report, strict: bool):
    report = rep.err if strict else rep.warn
    ok = [q for q in items if q.get("status") == "ok"]
    n = len(items)
    if not n:
        return
    if strict and len(ok) < cfg["min_total_ok"]:
        report(f"only {len(ok)} questions with status ok, need at least {cfg['min_total_ok']}")
    by_topic = Counter(q["topic"] for q in ok)
    present = {q["topic"] for q in items}
    for topic, quota in cfg["topics"].items():
        if not strict and topic not in present:
            continue
        if by_topic[topic] < quota:
            report(f"topic '{topic}': {by_topic[topic]} ok questions, quota {quota}")
    # minimum size of a topic, separate from its exam weight ("topics")
    for topic, minimum in cfg.get("topic_min_questions", {}).items():
        if not strict and topic not in present:
            continue
        if by_topic[topic] < minimum:
            report(f"topic '{topic}': {by_topic[topic]} ok questions, minimum {minimum} (topic_min_questions)")
    # options count shares
    oc = Counter(len(q["options"]) for q in items)
    for k, share in cfg["options_count_share"].items():
        real = oc[int(k)] / n
        if abs(real - share) > cfg["options_count_tolerance"]:
            report(f"{k} options: share {real:.1%}, expected {share:.0%} ± {cfg['options_count_tolerance']:.0%}")
    # correct position: per options count, each position within 1/k ± skew
    by_k = defaultdict(list)
    for q in items:
        if q.get("shuffle_options", True) is False:
            continue   # the order of picture options (1-сурет, 2-сурет, ...) follows the pictures
        by_k[len(q["options"])].append(q["correct"])
    for k, pos in sorted(by_k.items()):
        if len(pos) < 30:
            continue
        c = Counter(pos)
        for p in range(k):
            real = c[p] / len(pos)
            if abs(real - 1 / k) > cfg["correct_position_max_skew"]:
                report(f"{k} options: correct answer at position {p + 1} in {real:.1%}, expected {1 / k:.1%} ± 10 pp")
    # difficulty
    dc = Counter(q["difficulty"] for q in items)
    for d, share in cfg["difficulty_share"].items():
        real = dc[int(d)] / n
        if abs(real - share) > cfg["difficulty_tolerance"]:
            report(f"difficulty {d}: share {real:.1%}, expected {share:.0%} ± {cfg['difficulty_tolerance']:.0%}")
    # "all correct" / "none correct" options
    allc = [q for q in items if any(has_marker(o, cfg["all_correct_markers"]) for o in q["options"])]
    nonec = [q for q in items if any(has_marker(o, cfg["none_correct_markers"]) for o in q["options"])]
    if len(allc) / n > cfg["all_correct_max_share"]:
        report(f"'барлығы дұрыс' options in {len(allc) / n:.1%} of questions, max {cfg['all_correct_max_share']:.0%}")
    if allc:
        right = sum(1 for q in allc if has_marker(q["options"][q["correct"]], cfg["all_correct_markers"]))
        if not 0.3 <= right / len(allc) <= 0.7 and len(allc) >= 10:
            rep.warn(f"'барлығы дұрыс' is the correct answer in {right}/{len(allc)} of such questions, aim for about half")
    if len(nonec) / n > cfg["none_correct_max_share"]:
        report(f"'ешқайсысы дұрыс емес' options in {len(nonec) / n:.1%} of questions, max {cfg['none_correct_max_share']:.0%}")


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--file", type=Path, default=None)
    ap.add_argument("--partial", action="store_true", help="quotas and distributions are warnings")
    ap.add_argument("--no-dupes", action="store_true", help="skip the slow near-duplicate check")
    ap.add_argument("-q", "--quiet", action="store_true", help="do not list warnings")
    args = ap.parse_args(argv)
    cfg = load_config()
    refs = build_ref_index()
    fa_refs = build_first_aid_index()
    glossary = load_json(DATA / "glossary_kk.json")
    avoid = [(bad.lower(), g["term"]) for g in glossary["terms"] for bad in g.get("avoid", [])]
    rep = Report()
    items = load_questions(args.file)
    ids = Counter(q.get("id") for q in items)
    for qid, c in ids.items():
        if c > 1:
            rep.err(f"{qid}: duplicate id ({c} times)")
    for q in items:
        check_item(q, cfg, refs, avoid, rep, fa_refs)
    # questions removed as duplicates: their ids are not reused, the kept question is in the exam
    removed_path = DATA / "removed_questions.json"
    if args.file is None and removed_path.exists():
        by_id = {q.get("id"): q for q in items}
        for r in load_json(removed_path)["removed"]:
            if r["id"] in by_id:
                rep.err(f"{r['id']}: listed in removed_questions.json but still in the base")
            kept = by_id.get(r.get("duplicate_of"))
            if kept is None:
                rep.err(f"removed_questions.json: {r['id']}: duplicate_of {r.get('duplicate_of')} is not in the base")
            elif kept.get("status") != "ok":
                rep.warn(f"removed_questions.json: {r['id']}: duplicate_of {kept['id']} has status {kept.get('status')}")
    if not args.no_dupes:
        for r, a, b in similar_pairs(items, cfg["similarity_threshold"]):
            rep.err(f"{a} and {b}: near-duplicates (similarity {r:.2f})")
    if not rep.errors or args.partial:
        check_distributions([q for q in items if isinstance(q.get("options"), list)], cfg, rep, strict=not args.partial)
    # signs.json
    signs_path = DATA / "signs.json"
    if signs_path.exists():
        for s in load_json(signs_path)["signs"]:
            prefix = "1-қосымша" if s.get("kind") == "sign" else "2-қосымша"
            if f"{prefix}, {s.get('code')}" not in refs:
                rep.err(f"signs.json: code {s.get('code')} ({s.get('kind')}) not found in the source text")
    if not args.quiet:
        for w in rep.warnings:
            print(f"WARNING: {w}")
    for e in rep.errors:
        print(f"ERROR: {e}")
    ok = sum(1 for q in items if q.get("status") == "ok")
    print(f"Questions: {len(items)} (ok: {ok}). Errors: {len(rep.errors)}. Warnings: {len(rep.warnings)}.")
    return 1 if rep.errors else 0


if __name__ == "__main__":
    sys.exit(main())
