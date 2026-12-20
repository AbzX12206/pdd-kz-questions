#!/usr/bin/env python3
"""Build data/signs.json from the cached official text (Appendix 1 signs, Appendix 2 markings).

Names and descriptions are copied from data/sources/pdd_text_kk.md as they are.
Usage: python scripts/build_signs.py
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import DATA, SOURCE_KK, _sections, leading_codes  # noqa: E402
from signs_common import SIGNS_DIR, SVG_DIR, group_key, svg_name  # noqa: E402

DRAWN_SOURCE = "Кодпен салынған (scripts/draw_signs.py), бөгде суреттер жоқ"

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
            # The official text has '("зебра" (ала) -' with one closing bracket missing: close the inner one.
            if name.count("(") > name.count(")"):
                name += ")"
        rest = rest.lstrip("-– ").strip()
        for code in codes:
            if ("marking", code) in seen:
                continue
            seen.add(("marking", code))
            signs.append({"code": code, "kind": "marking", "group": group, "name_kk": name,
                          "description_kk": rest, "rule_ref": f"2-қосымша, {code}"})
    verification = json.loads((SIGNS_DIR / "verification.json").read_text(encoding="utf-8"))["entries"]
    off_index = SIGNS_DIR / "official" / "index.json"
    official = json.loads(off_index.read_text(encoding="utf-8")) if off_index.exists() else {"images": {}, "source": ""}
    for s in signs:
        s["group_key"] = group_key(s["kind"], s["group"])
        s["group_name_kk"] = s["group"]
        if not s["name_kk"]:
            # Appendix 2 gives no separate name for this marking: "1.1 таңбасы" is how the text refers to it
            s["name_kk"] = f"{s['code']} таңбасы"
            s["name_from_code"] = True
        s["related_rule_ref"] = s["rule_ref"]
        f = svg_name(s["kind"], s["code"])
        has = (SVG_DIR / f).exists()
        s["svg"] = f"signs/svg/{f}" if has else None  # drawn picture: fallback when there is no official one
        v = verification.get(f"{s['kind']}:{s['code']}") or {}
        # a drawn picture is verified only while the file is the one that was checked (svg_sha256 in verification.json)
        same = has and v.get("svg_sha256") == hashlib.sha256((SVG_DIR / f).read_bytes()).hexdigest()
        drawn_ok = bool(has and v.get("verified") and same)
        off = official["images"].get(s["code"]) if s["kind"] == "sign" else None
        if off and (DATA / off["file"]).exists() and \
                hashlib.sha256((DATA / off["file"]).read_bytes()).hexdigest() == off["sha256"]:
            s["image"], s["image_format"] = off["file"], off["format"]
            s["source"] = official["source"]
            s["verified"] = True
            s["verified_basis"] = (f"Рисунок взят из официального файла (казахский PDF, стр. {off['pdf_page']}); код совпадает "
                                    f"с сопоставлением по русскому PDF (стр. {off['pdf_page_ru']}), см. docs/SIGNS_OFFICIAL.md")
        else:
            s["image"] = s["svg"]
            s["image_format"] = "svg" if has else None
            s["source"] = DRAWN_SOURCE if has else None
            s["verified"] = drawn_ok
            s["verified_basis"] = v.get("basis") if drawn_ok else None
    out = {"description": "Жол белгілері (1-қосымша) және жол таңбасы (2-қосымша). Атаулар мен сипаттамалар "
                          "ресми мәтіннен (data/sources/pdd_text_kk.md) өзгертусіз алынды. Сурет (image): ресми "
                          "қосымшадағы сурет (data/signs/official, image_format: jpeg) немесе кодпен салынған SVG "
                          "(data/signs/svg). verified: true — ресми сурет немесе ресми суретпен салыстырылған SVG.",
           "schema_version": 3,
           "signs": signs}
    with open(DATA / "signs.json", "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"signs: {sum(s['kind'] == 'sign' for s in signs)}, markings: {sum(s['kind'] == 'marking' for s in signs)}")


if __name__ == "__main__":
    main()
