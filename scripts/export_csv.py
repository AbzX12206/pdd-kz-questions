#!/usr/bin/env python3
"""Export data/questions.json to CSV (UTF-8 with BOM, opens correctly in Excel).

Columns: id, topic, qtype, difficulty, question, option_1..option_6, correct (1-based),
explanation, rule_ref, sign_codes, needs_image, applies_to, status, native_reviewed.
Usage: python scripts/export_csv.py [--out questions.csv] [--only-ok]
"""
from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import ROOT, load_questions  # noqa: E402


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out", type=Path, default=ROOT / "questions.csv")
    ap.add_argument("--only-ok", action="store_true")
    args = ap.parse_args(argv)
    items = load_questions()
    if args.only_ok:
        items = [q for q in items if q["status"] == "ok"]
    cols = ["id", "topic", "qtype", "difficulty", "question"] + [f"option_{i}" for i in range(1, 7)] + [
        "correct", "explanation", "rule_ref", "sign_codes", "needs_image", "applies_to", "status", "native_reviewed"]
    with open(args.out, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(cols)
        for q in items:
            opts = q["options"] + [""] * (6 - len(q["options"]))
            w.writerow([q["id"], q["topic"], q["qtype"], q["difficulty"], q["question"], *opts,
                        q["correct"] + 1, q["explanation"], q["rule_ref"], ";".join(q["sign_codes"]),
                        q["needs_image"], ";".join(q["applies_to"]), q["status"], q["native_reviewed"]])
    print(f"Wrote {len(items)} rows to {args.out}")


if __name__ == "__main__":
    main()
