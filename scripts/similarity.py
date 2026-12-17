#!/usr/bin/env python3
"""Find near-duplicate questions.

Similarity is difflib's ratio over the normalized text "question + correct answer".
Pairs above the threshold in data/config.json (0.85 by default) count as duplicates.

Usage: python scripts/similarity.py [--threshold 0.85] [--top 20] [--file data/questions.json]
"""
from __future__ import annotations

import argparse
import sys
from difflib import SequenceMatcher
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import load_config, load_questions, normalize  # noqa: E402


def key_text(q: dict) -> str:
    try:
        answer = q["options"][q["correct"]]
    except (KeyError, IndexError, TypeError):
        answer = ""
    return normalize(f"{q.get('question', '')} {answer}")


def similar_pairs(questions, threshold: float):
    """Yield (score, id_a, id_b) for pairs whose similarity is >= threshold."""
    items = [(q.get("id", "?"), key_text(q)) for q in questions]
    items.sort(key=lambda x: len(x[1]))
    n = len(items)
    for i in range(n):
        id_a, a = items[i]
        if not a:
            continue
        sm = SequenceMatcher(None, autojunk=False)
        sm.set_seq2(a)
        for j in range(i + 1, n):
            id_b, b = items[j]
            # ratio <= 2*min/(len_a+len_b); items are sorted by length
            if 2 * len(a) / (len(a) + len(b)) < threshold:
                break
            sm.set_seq1(b)
            if sm.real_quick_ratio() < threshold or sm.quick_ratio() < threshold:
                continue
            r = sm.ratio()
            if r >= threshold:
                yield r, id_a, id_b


def main(argv=None):
    cfg = load_config()
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--threshold", type=float, default=cfg["similarity_threshold"])
    ap.add_argument("--file", type=Path, default=None)
    ap.add_argument("--top", type=int, default=50)
    args = ap.parse_args(argv)
    pairs = sorted(similar_pairs(load_questions(args.file), args.threshold), reverse=True)
    for r, a, b in pairs[: args.top]:
        print(f"{r:.3f}  {a}  {b}")
    print(f"Pairs >= {args.threshold}: {len(pairs)}")
    return 1 if pairs else 0


if __name__ == "__main__":
    sys.exit(main())
