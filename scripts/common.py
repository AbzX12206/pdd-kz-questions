"""Shared helpers for the PDD RK (Kazakh) question base scripts."""
from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "data"
SOURCE_KK = DATA / "sources" / "pdd_text_kk.md"

KAZAKH_SPECIFIC = set("әғқңөұүһіӘҒҚҢӨҰҮҺІ")
CATEGORIES = {"all", "A1", "A", "B1", "B", "C1", "C", "D1", "D", "BE", "C1E", "CE", "D1E", "DE", "Tb", "Tm"}
QTYPES = {"norm", "situation", "sign"}

POINT_RE = re.compile(r"^(\d+(?:-\d+)?)\. ")
SUB_RE = re.compile(r"^(\d+(?:-\d+)?)\) ")
CODE = r"\d+\.\d+(?:\.\d+)*"
CODE_GROUP_RE = re.compile(rf"^({CODE}(?:\s*(?:,|-|–|және)\s*{CODE})*)\.?(?=[\s\-–(\"])")


def load_json(path: Path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def load_config():
    return load_json(DATA / "config.json")


def _sections(lines):
    """Split the source into named sections by '# ' headings."""
    bounds = {}
    current = None
    for i, line in enumerate(lines):
        if line.startswith("# "):
            title = line[2:].strip()
            if title == "Жол жүрісі қағидалары":
                current = "main"
            elif title == "Жол белгілері":
                current = "signs"
            elif title.startswith("Жол таңбасы"):
                current = "marking"
            elif title.startswith("Көлік құралдарын пайдалануға рұқсат беру"):
                current = "basic"
            elif title.startswith("4-сурет"):
                current = "basic"  # the Basic provisions continue after figure 4
            elif title.startswith("Көлік құралдарын пайдалануға тыйым салынатын"):
                current = "faults"
            else:
                current = None
        if current:
            bounds.setdefault(current, []).append(line)
    return bounds


def build_ref_index(path: Path = SOURCE_KK):
    """Return the set of valid rule_ref strings found in the cached official text.

    Formats:
      "п. N"                 point N of the Rules
      "п. N M)"              subpoint M) of point N
      "1-қосымша, X.Y"       road sign (Appendix 1)
      "2-қосымша, X.Y"       road marking (Appendix 2)
      "Негізгі ережелер, N"  Basic provisions on admission of vehicles
      "Ақаулар тізбесі, N"   List of faults
    """
    lines = path.read_text(encoding="utf-8").splitlines()
    secs = _sections(lines)
    refs = set()
    point = None
    for line in secs.get("main", []):
        if line.startswith("## "):
            continue
        m = POINT_RE.match(line)
        if m:
            base = int(m.group(1).split("-")[0])
            if point is not None and base < int(point.split("-")[0]):
                # e.g. point 73 lists its subpoints as "1.", "2." in the official text
                refs.add(f"п. {point} {m.group(1)})")
                continue
            point = m.group(1)
            refs.add(f"п. {point}")
            continue
        m = SUB_RE.match(line)
        if m and point:
            refs.add(f"п. {point} {m.group(1)})")
    for sec, prefix in (("signs", "1-қосымша"), ("marking", "2-қосымша")):
        for line in secs.get(sec, []):
            for code in leading_codes(line):
                refs.add(f"{prefix}, {code}")
            pairs = re.findall(rf'({CODE})\.?\s+"[^"]+"', line)
            if len(pairs) > 1 and line.startswith(pairs[0]):
                for code in pairs:
                    refs.add(f"{prefix}, {code}")
    for sec, prefix in (("basic", "Негізгі ережелер"), ("faults", "Ақаулар тізбесі")):
        for line in secs.get(sec, []):
            m = POINT_RE.match(line)
            if m:
                refs.add(f"{prefix}, {m.group(1)}")
    return refs


def rule_text(ref: str, path: Path = SOURCE_KK) -> str:
    """The official text of one rule_ref: a point ("п. N", with its subpoints), a subpoint ("п. N M)") or the
    lines of a sign or marking ("1-қосымша, X", "2-қосымша, X"). "" if it is not found."""
    lines = path.read_text(encoding="utf-8").splitlines()
    secs = _sections(lines)
    m = re.match(r"п\. (\d+(?:-\d+)?)(?: (\d+(?:-\d+)?)\))?$", ref)
    if m:
        point, sub = m.group(1), m.group(2)
        out, inside, in_sub = [], False, False
        for line in secs.get("main", []):
            if line.startswith("#"):
                continue
            pm = POINT_RE.match(line)
            if pm:
                if inside and pm.group(1) != point and int(pm.group(1).split("-")[0]) > int(point.split("-")[0]):
                    break
                if pm.group(1) == point and not inside:
                    inside = True
                    if sub is None:
                        out.append(line)
                    continue
            if not inside:
                continue
            if sub is None:
                out.append(line)
                continue
            sm = SUB_RE.match(line)
            if sm:
                in_sub = sm.group(1) == sub
            elif pm:   # some points number their subpoints "1.", "2." (e.g. point 73), as in build_ref_index
                in_sub = pm.group(1) == sub
            if in_sub:
                out.append(line)
        return "\n".join(x for x in out if x.strip())
    m = re.match(r"([12])-қосымша, (.+)$", ref)
    if m:
        sec = "signs" if m.group(1) == "1" else "marking"
        code = m.group(2)
        found = [line for line in secs.get(sec, []) if code in leading_codes(line)]
        if not found:   # several codes with their names on one line (as in build_ref_index)
            found = [line for line in secs.get(sec, []) if re.search(rf'(?<![\d.]){re.escape(code)}\.?\s+"', line)]
        return "\n".join(found)
    m = re.match(r"(Негізгі ережелер|Ақаулар тізбесі), (\d+)$", ref)
    if m:
        sec = "basic" if m.group(1) == "Негізгі ережелер" else "faults"
        out, inside = [], False
        for line in secs.get(sec, []):
            pm = POINT_RE.match(line)
            if pm:
                inside = pm.group(1) == m.group(2)
            if inside and not line.startswith("#"):
                out.append(line)
        return "\n".join(x for x in out if x.strip())
    return ""


def leading_codes(line: str):
    """Sign/marking codes a line starts with, expanding ranges like 1.16.1 - 1.16.3."""
    # The official text sometimes ends a code with a dot: "5.19.1. - 5.19.3. "Тұйық""
    line = re.sub(rf"^({CODE})\.(\s*[-–,]\s*)({CODE})\.(?=\s)", r"\1\2\3", line)
    m = CODE_GROUP_RE.match(line)
    if not m:
        return []
    group = m.group(1)
    codes = re.findall(CODE, group)
    seps = re.findall(rf"{CODE}\s*(,|-|–|және)?", group)
    out = []
    for i, code in enumerate(codes):
        out.append(code)
        if i + 1 < len(codes) and seps[i] in ("-", "–"):
            a, b = code.split("."), codes[i + 1].split(".")
            if len(a) == len(b) and a[:-1] == b[:-1]:
                for n in range(int(a[-1]) + 1, int(b[-1])):
                    out.append(".".join(a[:-1] + [str(n)]))
    return out


def split_refs(rule_ref: str):
    return [r.strip() for r in rule_ref.split(";") if r.strip()]


def normalize(text: str) -> str:
    text = text.lower().replace("ё", "е")
    text = re.sub(r"[^\w\s]", " ", text)
    return re.sub(r"\s+", " ", text).strip()


def load_questions(path: Path | None = None):
    path = path or DATA / "questions.json"
    if not path.exists():
        return []
    data = load_json(path)
    return data["questions"] if isinstance(data, dict) else data


def letters_stats(text: str):
    letters = [c for c in text if c.isalpha()]
    cyr = [c for c in letters if "\u0400" <= c <= "\u04ff"]
    kz = [c for c in letters if c in KAZAKH_SPECIFIC]
    return len(letters), len(cyr), len(kz)


# ---------------------------------------------------------------- first aid sources (topic pervaya_pomosch)

FIRST_AID_DIR = DATA / "sources" / "first_aid"
FIRST_AID_DOCS = {  # rule_ref prefix (first word) → source_doc value
    "ДСМ-269": "ҚР ДСМ-269/2020",
    "ДСМ-138": "ҚР ДСМ-138/2020",
    "ДСМ-118": "ҚР ДСМ-118/2020",
}
FA_REF_RE = re.compile(r"^<!-- ref: (.+?) -->$")
FA_POINT_RE = re.compile(r"^(\d+)\. ")
FA_SUB_RE = re.compile(r"^(\d+)\) ")


def build_first_aid_index(folder: Path = FIRST_AID_DIR):
    """rule_ref keys of the first aid sources → text of the line.

    In each data/sources/first_aid/*.md, a comment "<!-- ref: PREFIX -->" starts a section; a line "N. …" is
    "PREFIX, N" and a line "M) …" under it is "PREFIX, N M)". Other lines ("- …", headings) belong to the last point
    and are added to its text (and to the text of the last subpoint, when they follow one).
    """
    index = {}
    for path in sorted(folder.glob("*.md")):
        prefix = point = sub = None
        for line in path.read_text(encoding="utf-8").splitlines():
            m = FA_REF_RE.match(line)
            if m:
                prefix, point, sub = m.group(1), None, None
                continue
            if not prefix or not line.strip() or line.startswith("#"):
                continue
            m = FA_POINT_RE.match(line)
            if m:
                point, sub = f"{prefix}, {m.group(1)}", None
                index[point] = line
                continue
            m = FA_SUB_RE.match(line)
            if m and point:
                sub = f"{point} {m.group(1)})"
                index[sub] = line
                index[point] += "\n" + line
                continue
            if point:
                index[point] += "\n" + line
                if sub:
                    index[sub] += "\n" + line
    return index


def first_aid_doc(ref: str):
    """"ДСМ-269 Стандарт, 7 3)" → "ҚР ДСМ-269/2020" (None for other references)."""
    return FIRST_AID_DOCS.get(ref.split(" ", 1)[0])
