#!/usr/bin/env python3
"""Build data/signs.json from the cached official text (Appendix 1 signs, Appendix 2 markings).

Names and descriptions are copied from data/sources/pdd_text_kk.md as they are.
Usage: python scripts/build_signs.py
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import DATA, SOURCE_KK, _sections, leading_codes  # noqa: E402

NAME_RE = re.compile(r'^\S+\s+"([^"]+)"\.?\s*(.*)$')


def main():
    lines = SOURCE_KK.read_text(encoding="utf-8").splitlines()
    secs = _sections(lines)
    signs = []
    seen = set()
    group = None
    for line in secs["signs"]:
        if line.startswith("## "):
            group = line[3:].strip().rstrip(".")
            continue
        pairs = re.findall(r'(\d+\.\d+(?:\.\d+)*)\.?\s+"([^"]+)"', line)
        if len(pairs) > 1 and line.startswith(pairs[0][0]):
            last = list(re.finditer(r'(\d+\.\d+(?:\.\d+)*)\.?\s+"([^"]+)"', line))[-1]
            tail = line[last.end():].lstrip(".").strip()
            for code, name in pairs:
                if ("sign", code) not in seen:
                    seen.add(("sign", code))
                    signs.append({"code": code, "kind": "sign", "group": group, "name_kk": name.strip(),
                                  "description_kk": tail, "rule_ref": f"1-қосымша, {code}"})
            continue
        codes = leading_codes(line)
        m = re.match(r'^(?:[\d.,\s\-–]|және)+"([^"]+)"\.?\s*(.*)$', line)
        if not codes or not m:
            continue
        for code in codes:
            if ("sign", code) in seen:
                continue
            seen.add(("sign", code))
            signs.append({"code": code, "kind": "sign", "group": group, "name_kk": m.group(1).strip(),
                          "description_kk": m.group(2).strip(), "rule_ref": f"1-қосымша, {code}"})
    for line in secs["marking"]:
        if line.startswith("## "):
            group = line[3:].strip().rstrip(".")
            continue
        codes = leading_codes(line)
        if not codes:
            continue
        rest = re.sub(r"^[\d.,\s\-–]+(?:және\s+[\d.]+\s*)?", "", line).strip()
        name = None
        mm = re.match(r"^\(([^)]*(?:\([^)]*\)[^)]*)?)\)\s*[-–]?\s*(.*)$", rest)
        if mm:
            name, rest = mm.group(1), mm.group(2)
        rest = rest.lstrip("-– ").strip()
        for code in codes:
            if ("marking", code) in seen:
                continue
            seen.add(("marking", code))
            signs.append({"code": code, "kind": "marking", "group": group, "name_kk": name,
                          "description_kk": rest, "rule_ref": f"2-қосымша, {code}"})
    out = {"description": "Жол белгілері (1-қосымша) және жол таңбасы (2-қосымша). Атаулар мен сипаттамалар "
                          "ресми мәтіннен (data/sources/pdd_text_kk.md) өзгертусіз алынды. Суреттер жоқ.",
           "signs": signs}
    with open(DATA / "signs.json", "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"signs: {sum(s['kind'] == 'sign' for s in signs)}, markings: {sum(s['kind'] == 'marking' for s in signs)}")


if __name__ == "__main__":
    main()
