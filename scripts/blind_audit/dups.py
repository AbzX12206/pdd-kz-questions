#!/usr/bin/env python3
"""Candidate duplicate and near-duplicate pairs for the blind audit (docs/blind_audit/dup_candidates.json)."""
import json, sys, hashlib
from difflib import SequenceMatcher
from pathlib import Path
R = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(R / 'scripts'))
from common import normalize
qs = json.load(open(R / 'data/questions.json', encoding='utf-8'))['questions']
def qa(q): return normalize(q['question'] + ' ' + q['options'][q['correct']])
def qo(q): return normalize(q['question'])
def ans(q): return normalize(q['options'][q['correct']])
tri = lambda s: {s[i:i + 4] for i in range(max(0, len(s) - 3))}
T = [(q, qa(q), qo(q), ans(q), tri(qa(q))) for q in qs]
pairs = []
for i in range(len(T)):
    for j in range(i + 1, len(T)):
        a, b = T[i], T[j]
        jac = len(a[4] & b[4]) / max(1, len(a[4] | b[4]))
        if jac < 0.30: continue
        r_qa = SequenceMatcher(None, a[1], b[1], autojunk=False).ratio()
        r_q = SequenceMatcher(None, a[2], b[2], autojunk=False).ratio()
        r_a = SequenceMatcher(None, a[3], b[3], autojunk=False).ratio()
        if r_qa >= 0.72 or r_q >= 0.82:
            pairs.append({'a': a[0]['id'], 'b': b[0]['id'], 'qa': round(r_qa, 3), 'q': round(r_q, 3), 'ans': round(r_a, 3)})
pairs.sort(key=lambda p: -max(p['qa'], p['q']))
json.dump(pairs, open(R / 'docs/blind_audit/dup_candidates.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(len(pairs))
