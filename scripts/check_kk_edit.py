#!/usr/bin/env python3
"""Check an editorial pass over the Kazakh text of data/questions.json.

Compares an old and a new questions.json and fails (exit code 1) when the edit went beyond wording:

  errors
    - a protected field changed (everything except question, option texts and explanation), ids or order changed
      (new questions — a new topic at the end or new ids in existing topics, with the old ids kept in their order —
      are additions: a warning, not checked as an edit; questions listed in data/removed_questions.json may disappear:
      a warning as well);
    - the number of options changed, or options look reordered;
    - the set of numbers (with units) or of number words changed in the question, an option or the explanation;
    - a term of the term table in docs/KK_STYLE_GUIDE.md disappeared from a field, or a forbidden synonym appeared;
    - a pinned option ("Барлығы дұрыс" and the like, same markers as the app) changed, or an option became pinned;
    - the question text grew by more than 25 %;
    - two questions became near-duplicates (similarity >= 0.85, same measure as scripts/similarity.py);
  warnings (manual check)
    - Russian-looking words appeared, or the share of the letters ә ғ қ ң ө ұ ү һ і dropped;
    - a semantic marker (тыйым, рұқсат, емес, тек …) disappeared from a field;
    - option lengths shifted so that the correct option stands out, or a wrong option grew past the correct one;
    - «жол бер…» in the sense "is permitted" was replaced with «рұқсат ет…» (decision R2, docs/KK_STYLE_GUIDE.md).

Content fixes listed in docs/KK_CONTENT_FIXES.md (between <!-- FIXES:BEGIN --> and <!-- FIXES:END -->,
one row "| id | field, field |") are allowed: for those fields the errors above become warnings, so that
a reviewed fix of a question, an option, the correct answer, rule_ref or status can pass the check.

Usage:
  python scripts/check_kk_edit.py --old OLD.json --new data/questions.json
  python scripts/check_kk_edit.py --base origin/main          # old file from a git revision
  python scripts/check_kk_edit.py --base origin/main --json report.json
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from collections import Counter
from difflib import SequenceMatcher
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import KAZAKH_SPECIFIC, ROOT, load_config  # noqa: E402
from similarity import key_text  # noqa: E402

TEXT_FIELDS = ("question", "options", "explanation")
STYLE_GUIDE = ROOT / "docs" / "KK_STYLE_GUIDE.md"
CONTENT_FIXES = ROOT / "docs" / "KK_CONTENT_FIXES.md"
REMOVED = ROOT / "data" / "removed_questions.json"
DATA_CONFIG_CS = ROOT / "app" / "src" / "PddTest.Core" / "Questions" / "DataConfig.cs"
MAX_QUESTION_GROWTH = 0.25
WORD = r"[\wәғқңөұүһіӘҒҚҢӨҰҮҺІ]"

# ---------------------------------------------------------------- numbers and units

UNIT_STEMS = [
    ("км/сағ", "км/сағ"), ("км/с", "км/сағ"), ("километр", "км"), ("км", "км"), ("сантиметр", "см"), ("см", "см"),
    ("миллиметр", "мм"), ("мм", "мм"), ("метр", "м"), ("м", "м"), ("килограмм", "кг"), ("кг", "кг"),
    ("тонна", "т"), ("т", "т"), ("секунд", "с"), ("сек", "с"), ("с", "с"), ("минут", "мин"), ("мин", "мин"),
    ("сағат", "сағ"), ("сағ", "сағ"), ("градус", "°"), ("°", "°"), ("%", "%"), ("пайыз", "%"), ("процент", "%"),
    ("литр", "л"), ("л", "л"), ("жас", "жас"), ("жыл", "жыл"), ("ай", "ай"), ("күн", "күн"), ("тәулік", "тәулік"),
    ("‰", "‰"), ("промилле", "‰"), ("мг", "мг"), ("вольт", "В"), ("ватт", "Вт"), ("кВт", "кВт"), ("см³", "см³"),
]
NUM_RE = re.compile(r"(?<![\w.,])(\d+(?:[.,]\d+)*)(\s*-?\s*)(%|‰|°|[^\W\d_]+(?:/[^\W\d_]+)?)?")

# Number words: stem → allowed endings (whole word must match). Endings are listed so that "үшін" (for),
# "оның" (its), "жетіп" (reaching) or "жүзеге" (into practice) are not taken for numbers.
CASE = ["", "і", "ы", "сі", "сы", "де", "те", "да", "та", "ге", "ке", "ға", "қа", "ден", "тен", "нен", "дан", "тан",
        "нан", "мен", "бен", "пен", "нің", "ның", "дің", "дың", "тің", "тың", "нші", "ншы", "інші", "ыншы", "еу", "ау",
        "уі", "ден-ақ", "ақ"]
NUMBER_WORDS = {
    "екі": CASE, "үш": [e for e in CASE if e not in ("і", "ы")] + ["ке", "тен", "інші", "еу"],
    "төрт": CASE, "бес": CASE, "алты": CASE, "жеті": CASE, "сегіз": CASE, "тоғыз": CASE,
    "он": ["", "ға", "нан", "ыншы", "нан-ақ"], "жиырма": CASE, "отыз": CASE, "қырық": CASE, "елу": CASE,
    "алпыс": CASE, "жетпіс": CASE, "сексен": CASE, "тоқсан": CASE, "жүз": ["", "ге", "ден", "інші", "дің"],
    "мың": ["", "ға", "нан", "ыншы", "ның"], "бірінші": CASE, "жарты": CASE, "екеу": CASE, "үшеу": CASE, "бірнеше": [],
}


def unit_of(token: str | None) -> str:
    if not token:
        return ""
    t = token.strip()
    tl = t.lower()
    for stem, unit in UNIT_STEMS:
        if stem == "ай":
            if re.fullmatch(r"ай(дан|ға|да|лық|ы|ын|ға дейін)?", tl):
                return unit
        elif len(stem) <= 3 and stem not in ("жас", "жыл", "күн"):
            # short units only as whole tokens (a case ending comes after a hyphen: "60 км/сағ-тан", "5 м-ден")
            if tl == stem.lower():
                return unit
        elif tl.startswith(stem.lower()):
            return unit
    return ""


def numbers(text: str) -> Counter:
    out = Counter()
    for m in NUM_RE.finditer(text):
        value = m.group(1).replace(",", ".")
        tok = m.group(3)
        sep = m.group(2)
        unit = unit_of(tok) if tok and ("-" not in sep) else ""
        out[(value, unit)] += 1
    return out


def number_words(text: str) -> Counter:
    out = Counter()
    for w in re.findall(rf"{WORD}+", text.lower()):
        for stem, endings in NUMBER_WORDS.items():
            if w.startswith(stem) and w[len(stem):] in (endings or [""]):
                out[stem] += 1
                break
    return out


# ---------------------------------------------------------------- terms

ALTERNATION = {"к": "[кг]", "г": "[кг]", "қ": "[қғ]", "ғ": "[қғ]", "п": "[пб]", "б": "[пб]"}


def stem_regex(stem: str) -> re.Pattern:
    words = stem.lower().split()
    parts = []
    for w in words:
        # "өтпе!к": the stem «өтпе» not followed by «к» (so the verb «өтпек» is not the term «өтпе»)
        w, _, notnext = w.partition("!")
        body = re.escape(w[:-1]) + ALTERNATION[w[-1]] if w[-1] in ALTERNATION else re.escape(w)
        if notnext:
            body += f"(?![{re.escape(notnext)}])"
        parts.append(body + rf"{WORD}*")
    return re.compile(rf"(?<!{WORD})" + r"[\s\-–]+".join(parts), re.IGNORECASE)


def word_regex(phrase: str) -> re.Pattern:
    return re.compile(rf"(?<!{WORD}){re.escape(phrase.lower())}", re.IGNORECASE)


def load_terms(path: Path = STYLE_GUIDE):
    """Rows of the term table between <!-- TERMS:BEGIN --> and <!-- TERMS:END -->."""
    text = path.read_text(encoding="utf-8")
    m = re.search(r"<!-- TERMS:BEGIN -->(.*?)<!-- TERMS:END -->", text, re.S)
    if not m:
        raise SystemExit(f"{path}: term table markers not found")
    terms = []
    for line in m.group(1).splitlines():
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) != 4 or not cells[1].startswith("`"):
            continue
        avoid = [a.strip() for a in cells[2].split(",") if a.strip() and a.strip() not in ("—", "-")]
        terms.append({"term": cells[0], "stem": cells[1].strip("`"), "re": stem_regex(cells[1].strip("`")),
                      "avoid": [(a, word_regex(a)) for a in avoid]})
    if not terms:
        raise SystemExit(f"{path}: the term table is empty")
    return terms


# A term stem that may give way to another wording: «жол беріледі» used for "is permitted" becomes
# «рұқсат етіледі» (decision R2); the yielding sense «жол беру» stays. Reported as a warning to check by hand.
TERM_SWAPS = {"жол бер": ["рұқсат ет"]}


def load_fixes(path: Path = CONTENT_FIXES):
    """{id: {field, …}} from the table between <!-- FIXES:BEGIN --> and <!-- FIXES:END -->."""
    if not path.exists():
        return {}
    m = re.search(r"<!-- FIXES:BEGIN -->(.*?)<!-- FIXES:END -->", path.read_text(encoding="utf-8"), re.S)
    if not m:
        return {}
    out = {}
    for line in m.group(1).splitlines():
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) != 2 or not re.fullmatch(r"[a-z_]+-\d+", cells[0]):
            continue
        out.setdefault(cells[0], set()).update(f.strip() for f in cells[1].split(",") if f.strip())
    return out


SEMANTIC_MARKERS = ["тыйым", "рұқсат", "міндет", "тек", "ғана", "емес", "жоқ", "кемінде", "асп", "дейін",
                    "кейін", "бұрын", "алдын", "басқа", "барлық", "ешқандай", "кез келген", "немесе", "және"]


# ---------------------------------------------------------------- pinned options (same rules as the app)

def app_default_markers(path: Path = DATA_CONFIG_CS):
    if not path.exists():
        return []
    src = path.read_text(encoding="utf-8")
    m = re.search(r"DefaultPinnedMarkers\s*=\s*new\[\]\s*\{(.*?)\};", src, re.S)
    return re.findall(r'"((?:[^"\\]|\\.)*)"', m.group(1)) if m else []


def normalize_option(s: str) -> str:
    """Port of OptionShuffler.Normalize (C#): lower case, quotes removed, spaces collapsed, edge punctuation trimmed."""
    if not s:
        return ""
    out = []
    space = False
    for ch in s.strip().lower():
        if ch in "«»\"'“”„":
            continue
        if ch.isspace():
            space = len(out) > 0
            continue
        if space:
            out.append(" ")
        space = False
        out.append(ch)
    t = "".join(out)
    i = 0
    while i < len(t) and (not t[i].isalnum() or t[i] == " "):
        i += 1
    return t[i:].rstrip(".! ")


class Pins:
    def __init__(self, markers):
        self.markers = [m for m in dict.fromkeys(normalize_option(x) for x in markers) if m]

    def is_pinned(self, option: str) -> bool:
        n = normalize_option(option)
        return any(n.startswith(m) for m in self.markers)


def load_pins(cfg) -> Pins:
    markers = []
    for key in ("all_correct_markers", "none_correct_markers", "pinned_last_markers"):
        markers += cfg.get(key, [])
    return Pins(markers + app_default_markers())


# ---------------------------------------------------------------- Russian heuristic

RU_WORDS = {
    "и", "в", "во", "на", "с", "со", "по", "для", "или", "при", "что", "это", "если", "как", "до", "за",
    "из", "то", "только", "нельзя", "можно", "должен", "должна", "водитель", "дорога", "дороги", "движение",
    "транспорт", "транспортное", "средство", "пешеход", "перекресток", "перекрёсток", "светофор", "знак",
    "разметка", "остановка", "стоянка", "обгон", "полоса", "обочина", "скорость", "правила", "пункт", "который",
    "которая", "которые", "его", "её", "их", "есть", "быть", "был", "была", "будет", "также", "когда", "где",
}
RU_ENDINGS = re.compile(r"(ться|тся|ого|ому|ыми|ими|ость|ение|ание|ный|ная|ное|ные|ской|ского|щий|щая|ющий)$")


def russian_words(text: str):
    found = []
    for w in re.findall(rf"{WORD}+", text.lower()):
        if any(c in KAZAKH_SPECIFIC for c in w):
            continue
        if w in RU_WORDS or (len(w) > 4 and RU_ENDINGS.search(w)):
            found.append(w)
    return found


def kazakh_share(text: str) -> float:
    letters = [c for c in text if c.isalpha()]
    return sum(c in KAZAKH_SPECIFIC for c in letters) / len(letters) if letters else 0.0


# ---------------------------------------------------------------- the check

def field_texts(q):
    yield "question", q.get("question", "")
    for i, o in enumerate(q.get("options", [])):
        yield f"options[{i}]", o
    yield "explanation", q.get("explanation", "")


def ratio(a: str, b: str) -> float:
    return SequenceMatcher(None, a.lower(), b.lower(), autojunk=False).ratio()


def load_removed(path: Path = REMOVED) -> set:
    """Ids removed from the base on purpose (duplicates), from data/removed_questions.json."""
    if not path.exists():
        return set()
    return {r["id"] for r in json.loads(path.read_text(encoding="utf-8"))["removed"]}


def check(old_doc, new_doc, terms, pins: Pins, threshold: float = 0.85, fixes=None, removed=None):
    errors, warnings = [], []
    fixes = fixes or {}
    old_qs, new_qs = old_doc["questions"], new_doc["questions"]
    # Questions listed in data/removed_questions.json may disappear: they are left out of the comparison.
    new_ids = {q.get("id") for q in new_qs}
    gone = [q.get("id") for q in old_qs if q.get("id") in (removed or set()) and q.get("id") not in new_ids]
    if gone:
        warnings.append(f"{len(gone)} questions removed (data/removed_questions.json), not checked as an edit")
        old_qs = [q for q in old_qs if q.get("id") not in gone]
    # New questions (ids that were not in the old file) are additions, not edits: a new topic appended at the end of
    # the file or new questions placed in existing topics. They are listed as a warning and not compared, provided
    # every old question is still there in the same order; "count" in the header then follows the number of questions.
    old_ids = {q.get("id") for q in old_qs}
    old_topics = {q.get("topic") for q in old_qs}
    added = [q for q in new_qs if q.get("id") not in old_ids]
    kept = [q for q in new_qs if q.get("id") in old_ids]
    if added and [q.get("id") for q in kept] == [q.get("id") for q in old_qs]:
        new_topic = Counter(q.get("topic") for q in added if q.get("topic") not in old_topics)
        in_topics = Counter(q.get("topic") for q in added if q.get("topic") in old_topics)
        if new_topic:
            warnings.append("new topic(s) added, not checked as an edit: "
                            + ", ".join(f"{k} ({v} questions)" for k, v in sorted(new_topic.items())))
        if in_topics:
            warnings.append("new questions added to existing topics, not checked as an edit: "
                            + ", ".join(f"{k} ({v} questions)" for k, v in sorted(in_topics.items())))
        new_qs = kept
    old_meta = {k: v for k, v in old_doc.items() if k != "questions"}
    new_meta = {k: v for k, v in new_doc.items() if k != "questions"}
    if new_meta.get("count") == len(new_doc["questions"]) and old_meta.get("count") == len(old_doc["questions"]):
        old_meta.pop("count", None)
        new_meta.pop("count", None)
    if old_meta != new_meta:
        errors.append(f"file header changed: {sorted(k for k in set(old_meta) | set(new_meta) if old_meta.get(k) != new_meta.get(k))}")
    if [q.get("id") for q in old_qs] != [q.get("id") for q in new_qs]:
        errors.append("the list of ids or their order changed")
        return errors, warnings, []
    changed = []
    for old, new in zip(old_qs, new_qs):
        qid = old["id"]
        fixed = fixes.get(qid, set())

        def err(field, msg):
            # a field listed in KK_CONTENT_FIXES.md: reviewed content fix, report but do not fail
            if field in fixed or (field.startswith("options[") and "options" in fixed):
                warnings.append(f"{msg} [content fix, KK_CONTENT_FIXES.md]")
            else:
                errors.append(msg)
        for k in sorted(set(old) | set(new)):
            if k in TEXT_FIELDS:
                continue
            if old.get(k) != new.get(k):
                err(k, f"{qid}: protected field '{k}' changed ({old.get(k)!r} → {new.get(k)!r})")
        oo, no = old.get("options", []), new.get("options", [])
        if len(oo) != len(no):
            errors.append(f"{qid}: number of options changed ({len(oo)} → {len(no)})")
            continue
        if all(old.get(f) == new.get(f) for f in TEXT_FIELDS):
            continue
        changed.append(qid)
        # options order: an option that is much closer to another old option than to its own
        for i, text in enumerate(no):
            if text == oo[i]:
                continue
            own = ratio(text, oo[i])
            for j, other in enumerate(oo):
                if j != i and ratio(text, other) >= 0.8 and ratio(text, other) - own > 0.2:
                    errors.append(f"{qid}: options[{i}] looks like old options[{j}] (reordered?)")
        old_fields, new_fields = dict(field_texts(old)), dict(field_texts(new))
        for name, before in old_fields.items():
            after = new_fields[name]
            if before == after:
                continue
            nb, na = numbers(before), numbers(after)
            if nb != na:
                err(name, f"{qid}: {name}: numbers/units changed {sorted((nb - na).elements())} → {sorted((na - nb).elements())}")
            wb, wa = number_words(before), number_words(after)
            if wb != wa:
                err(name, f"{qid}: {name}: number words changed {sorted((wb - wa).elements())} → {sorted((wa - wb).elements())}")
            for t in terms:
                if t["re"].search(before) and not t["re"].search(after):
                    swaps = [w for w in TERM_SWAPS.get(t["stem"], [])
                             if len(word_regex(w).findall(after)) > len(word_regex(w).findall(before))]
                    if swaps:
                        warnings.append(f"{qid}: {name}: «{t['stem']}…» replaced with «{swaps[0]}…»; check that it meant "
                                        f"'is permitted', not 'give way'")
                    else:
                        err(name, f"{qid}: {name}: term «{t['term']}» (stem «{t['stem']}») is missing after the edit")
                for word, rx in t["avoid"]:
                    if rx.search(after) and not rx.search(before):
                        err(name, f"{qid}: {name}: «{word}» used instead of the term «{t['term']}»")
            for marker in SEMANTIC_MARKERS:
                rx = word_regex(marker)
                if rx.search(before) and not rx.search(after):
                    warnings.append(f"{qid}: {name}: «{marker}…» disappeared, check that the meaning is the same")
            ru = sorted(set(russian_words(after)) - set(russian_words(before)))
            if ru:
                warnings.append(f"{qid}: {name}: Russian-looking words {ru}")
            if len(after) > 40 and kazakh_share(after) < 0.7 * kazakh_share(before):
                warnings.append(f"{qid}: {name}: share of Kazakh letters dropped {kazakh_share(before):.2f} → {kazakh_share(after):.2f}")
        # pinned options
        for i, (a, b) in enumerate(zip(oo, no)):
            pa, pb = pins.is_pinned(a), pins.is_pinned(b)
            if pa and a != b:
                errors.append(f"{qid}: pinned option options[{i}] changed ({a!r} → {b!r}); keep it as it is")
            elif pb and not pa:
                errors.append(f"{qid}: options[{i}] became a pinned option ({b!r})")
        # verbosity
        lq_old, lq_new = len(old.get("question", "")), len(new.get("question", ""))
        if lq_old and lq_new > lq_old * (1 + MAX_QUESTION_GROWTH):
            err("question", f"{qid}: question grew by {lq_new / lq_old - 1:.0%} ({lq_old} → {lq_new} characters), max {MAX_QUESTION_GROWTH:.0%}")
        # the correct option should not start to stand out by length
        c = old.get("correct", 0)
        if 0 <= c < len(no) and len(no) > 1:
            def stands_out(opts):
                lens = [len(o) for o in opts]
                others = [l for k, l in enumerate(lens) if k != c]
                return lens[c] > 1.3 * max(others)
            if stands_out(no) and not stands_out(oo):
                warnings.append(f"{qid}: the correct option is now much longer than the others")
            for i, (a, b) in enumerate(zip(oo, no)):
                # lengthening a wrong option towards the correct one is fine (balancing); past it, check by hand
                if i != c and len(a) >= 10 and len(b) > 1.5 * len(a) and len(b) > len(no[c]):
                    warnings.append(f"{qid}: wrong option options[{i}] grew by {len(b) / len(a) - 1:.0%} "
                                    f"and is now longer than the correct one")
    # near-duplicates that appeared through the edit
    if changed:
        old_key = {q["id"]: key_text(q) for q in old_qs}
        new_key = {q["id"]: key_text(q) for q in new_qs}
        ids = list(new_key)
        seen = set()
        for a in changed:
            ka = new_key[a]
            sm = SequenceMatcher(None, autojunk=False)
            sm.set_seq2(ka)
            for b in ids:
                if b == a or (b, a) in seen:
                    continue
                kb = new_key[b]
                if not ka or not kb or 2 * min(len(ka), len(kb)) / (len(ka) + len(kb)) < threshold:
                    continue
                sm.set_seq1(kb)
                if sm.real_quick_ratio() < threshold or sm.quick_ratio() < threshold:
                    continue
                r = sm.ratio()
                if r >= threshold:
                    seen.add((a, b))
                    if SequenceMatcher(None, old_key[b], old_key[a], autojunk=False).ratio() < threshold:
                        errors.append(f"{a} and {b}: near-duplicates after the edit (similarity {r:.2f})")
    return errors, warnings, changed


def load_doc(path: str | None, base: str | None):
    if base:
        out = subprocess.run(["git", "-C", str(ROOT), "show", f"{base}:data/questions.json"],
                             check=True, capture_output=True)
        return json.loads(out.stdout.decode("utf-8"))
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    src = ap.add_mutually_exclusive_group(required=True)
    src.add_argument("--old", help="questions.json before the edit")
    src.add_argument("--base", help="git revision whose data/questions.json is the old file")
    ap.add_argument("--new", default=str(ROOT / "data" / "questions.json"))
    ap.add_argument("--style-guide", default=str(STYLE_GUIDE))
    ap.add_argument("--fixes", default=str(CONTENT_FIXES), help="content fixes allowed (docs/KK_CONTENT_FIXES.md)")
    ap.add_argument("--removed", default=str(REMOVED), help="ids allowed to disappear (data/removed_questions.json)")
    ap.add_argument("--json", help="write the report to this file")
    ap.add_argument("-q", "--quiet", action="store_true", help="do not list warnings")
    args = ap.parse_args(argv)
    cfg = load_config()
    old_doc = load_doc(args.old, args.base)
    new_doc = load_doc(args.new, None)
    errors, warnings, changed = check(old_doc, new_doc, load_terms(Path(args.style_guide)), load_pins(cfg),
                                      cfg.get("similarity_threshold", 0.85), load_fixes(Path(args.fixes)),
                                      load_removed(Path(args.removed)))
    if args.json:
        Path(args.json).write_text(json.dumps({"changed": changed, "errors": errors, "warnings": warnings},
                                              ensure_ascii=False, indent=2), encoding="utf-8")
    if not args.quiet:
        for w in warnings:
            print(f"WARNING: {w}")
    for e in errors:
        print(f"ERROR: {e}")
    print(f"Changed questions: {len(changed)}. Errors: {len(errors)}. Warnings: {len(warnings)}.")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
