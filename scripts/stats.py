#!/usr/bin/env python3
"""Print statistics for data/questions.json (Markdown tables).

Usage: python scripts/stats.py [--file data/questions.json]
"""
from __future__ import annotations

import argparse
import sys
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import load_config, load_questions  # noqa: E402

QTYPE_NAMES = {"norm": "нормалар мен сандар", "situation": "жағдаяттар", "sign": "белгілер мен таңбалар"}


def table(title, rows, total):
    print(f"\n### {title}\n")
    print("| | Саны | Үлесі |")
    print("|---|---:|---:|")
    for k, v in rows:
        print(f"| {k} | {v} | {v / total:.1%} |" if total else f"| {k} | {v} | - |")


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--file", type=Path, default=None)
    args = ap.parse_args(argv)
    cfg = load_config()
    items = load_questions(args.file)
    n = len(items)
    ok = [q for q in items if q.get("status") == "ok"]
    print(f"Барлық сұрақ: {n}; ok: {len(ok)}; needs_review: {n - len(ok)}")
    print("\n### Тақырыптар\n")
    print("| Тақырып | ok | needs_review | Квота |")
    print("|---|---:|---:|---:|")
    t_ok = Counter(q["topic"] for q in ok)
    t_all = Counter(q["topic"] for q in items)
    for t, quota in cfg["topics"].items():
        print(f"| {t} | {t_ok[t]} | {t_all[t] - t_ok[t]} | {quota} |")
    table("Қиындық", sorted(Counter(q["difficulty"] for q in items).items()), n)
    table("Түрі", [(QTYPE_NAMES.get(k, k), v) for k, v in sorted(Counter(q["qtype"] for q in items).items())], n)
    table("Жауап нұсқаларының саны", sorted(Counter(len(q["options"]) for q in items).items()), n)
    print("\n### Дұрыс жауаптың орны\n")
    print("| Нұсқа саны | " + " | ".join(str(i + 1) for i in range(6)) + " |")
    print("|---|" + "---:|" * 6)
    for k in range(3, 7):
        c = Counter(q["correct"] for q in items if len(q["options"]) == k)
        tot = sum(c.values())
        if tot:
            cells = [f"{c[i] / tot:.0%}" if i < k else "" for i in range(6)]
            print(f"| {k} | " + " | ".join(cells) + " |")
    table("Сурет қажет", sorted(Counter(q["needs_image"] for q in items).items()), n)


if __name__ == "__main__":
    main()
