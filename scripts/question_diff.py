#!/usr/bin/env python3
"""Show what changed in data/questions.json against a git revision, field by field.

Picture fields (needs_image, sign_codes, figures, shuffle_options) and status are listed apart from the text and
the protected content fields, so that a picture stage can show that old questions changed only where a picture
needed it.

Usage: python scripts/question_diff.py --base v0.5.0-pre3 [--markdown]
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys

from common import DATA, ROOT, load_json

PICTURE_FIELDS = {"needs_image", "sign_codes", "figures", "shuffle_options"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True, help="git revision, e.g. v0.5.0-pre3")
    ap.add_argument("--markdown", action="store_true")
    a = ap.parse_args()
    old = json.loads(subprocess.run(["git", "show", f"{a.base}:data/questions.json"], cwd=ROOT, check=True,
                                    capture_output=True, text=True, encoding="utf-8").stdout)["questions"]
    new = load_json(DATA / "questions.json")["questions"]
    o = {q["id"]: q for q in old}
    n = {q["id"]: q for q in new}
    added = [i for i in n if i not in o]
    removed = [i for i in o if i not in n]
    rows = []
    for i, q in o.items():
        if i not in n:
            continue
        keys = sorted(k for k in set(q) | set(n[i]) if q.get(k) != n[i].get(k))
        if keys:
            rows.append((i, keys, {k: (q.get(k), n[i].get(k)) for k in keys}))
    other = [r for r in rows if set(r[1]) - PICTURE_FIELDS - {"status"}]
    print(f"Base {a.base}: {len(o)} questions, now {len(n)}. Added: {len(added)}, removed: {len(removed)}, "
          f"changed: {len(rows)} (only picture fields or status: {len(rows) - len(other)}, other fields: {len(other)}).")
    if removed:
        print("Removed: " + ", ".join(removed))
    if added:
        print("Added: " + ", ".join(added))
    for i, keys, vals in rows:
        parts = []
        for k in keys:
            ov, nv = vals[k]
            if k in ("question", "explanation") or k == "options":
                parts.append(f"{k}: «{ov}» → «{nv}»")
            else:
                parts.append(f"{k}: {json.dumps(ov, ensure_ascii=False)} → {json.dumps(nv, ensure_ascii=False)}")
        print(("- " if a.markdown else "") + f"{i}: " + "; ".join(parts))
    return 0


if __name__ == "__main__":
    sys.exit(main())
