#!/usr/bin/env python3
"""Assemble data/parts/<topic>.json files into data/questions.json.

Questions are ordered by topic (as in data/config.json) and then by id.
Usage: python scripts/build.py
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import DATA, load_config, load_json  # noqa: E402


def main():
    cfg = load_config()
    order = {t: i for i, t in enumerate(cfg["topics"])}
    items = []
    for path in sorted((DATA / "parts").glob("*.json")):
        data = load_json(path)
        items.extend(data["questions"] if isinstance(data, dict) else data)
    items.sort(key=lambda q: (order.get(q.get("topic"), 999), q.get("id", "")))
    out = {
        "schema_version": 1,
        "lang": "kk",
        "pdd_edition": cfg["pdd_edition"],
        "source_url": cfg["source_url"],
        "license": "CC BY-SA 4.0",
        "count": len(items),
        "questions": items,
    }
    with open(DATA / "questions.json", "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"Wrote data/questions.json with {len(items)} questions")


if __name__ == "__main__":
    main()
