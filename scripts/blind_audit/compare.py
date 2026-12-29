#!/usr/bin/env python3
"""Compare blind answers (docs/blind_audit/raw/*.json) with the base. Writes docs/blind_audit/compare.json."""
import json, re, sys
from pathlib import Path
R = Path(__file__).resolve().parents[2]
RAW = R / 'docs/blind_audit/raw'
qs = {q['id']: q for q in json.load(open(R / 'data/questions.json', encoding='utf-8'))['questions']}

def norm(s):
    s = s.lower()
    s = re.sub(r'[«»"“”„\'’`]', '', s)
    s = re.sub(r'[–—−-]', '-', s)
    s = re.sub(r'[\s*>|_#]+', ' ', s)
    return s.strip()

SRC = {'ПДД': norm((R / 'data/sources/pdd_text_kk.md').read_text(encoding='utf-8'))}
fa = ''.join((R / f'data/sources/first_aid/{n}').read_text(encoding='utf-8') for n in ('dsm269_kk.md', 'dsm138_kk.md', 'dsm118_kk.md'))
SRC['FA'] = norm(fa)
ALL = SRC['ПДД'] + ' ' + SRC['FA']

def quote_found(qt):
    if not qt: return 'missing'
    n = norm(qt)
    parts = [p for p in re.split(r'\s*(?:\.\.\.|…)\s*', n) if len(p) > 15] or [n]
    if all(p in ALL for p in parts): return 'exact'
    # partial: any 60-char window present
    words = n.split()
    for i in range(0, max(1, len(words) - 8)):
        if ' '.join(words[i:i + 8]) in ALL: return 'partial'
    return 'not_found'

def ref_keys(ref):
    keys = set()
    for part in re.split(r'[;,]?\s*(?=п\.|\d-қосымша|Негізгі|ДСМ)|;', ref or ''):
        part = part.strip()
        m = re.match(r'п\.\s*(\d+(?:-\d+)?)', part)
        if m: keys.add('p' + m.group(1)); continue
        m = re.match(r'(\d)-қосымша,?\s*([\d.]+)', part)
        if m: keys.add(f'a{m.group(1)}:' + m.group(2).rstrip('.')); continue
        m = re.match(r'Негізгі ережелер,?\s*(\d+)', part)
        if m: keys.add('ne' + m.group(1)); continue
        m = re.match(r'(ДСМ-\d+)[^,\d]*,?\s*(\d+)?', part)
        if m: keys.add(m.group(1) + ':' + (m.group(2) or '')); continue
    return keys

P832 = {'p1', 'p2', 'p5-1', 'p9', 'p73', 'p88', 'p166', 'p168-1', 'p172-1'} | {f'p{n}' for n in range(190, 200)}

def main():
    latest = {}
    for f in sorted(RAW.glob('*.json'), key=lambda p: (p.stem.endswith('rerun'), p.stem)):
        for r in json.load(open(f, encoding='utf-8')):
            latest[r['id']] = (f, r)
    out = []
    for f, r in latest.values():
        if True:
            q = qs[r['id']]
            ans = sorted(set(int(a) for a in r.get('answer', [])))
            flags = []
            if r.get('verdict') == 'several' or len(ans) > 1: flags.append('several')
            if r.get('verdict') == 'none' or (not ans and r.get('verdict') != 'unclear'): flags.append('none')
            if r.get('verdict') == 'unclear': flags.append('unclear')
            if len(ans) == 1 and ans[0] != q['correct']: flags.append('mismatch')
            if len(ans) > 1 and q['correct'] not in ans: flags.append('mismatch')
            qf = quote_found(r.get('quote'))
            if qf in ('missing', 'not_found'): flags.append('quote_not_found')
            if r.get('confidence') == 'low': flags.append('low_confidence')
            bk, rk = ref_keys(q['rule_ref']), ref_keys(r.get('ref'))
            def loose(k): return k.split(':')[0] + ':' + '.'.join(k.split(':')[1].split('.')[:2]) if ':' in k else k
            if bk and rk and not (bk & rk) and not ({loose(k) for k in bk} & {loose(k) for k in rk}):
                flags.append('ref_differs')
            if (bk | rk) & P832: flags.append('p832')
            out.append({'id': r['id'], 'topic': q['topic'], 'batch': f.stem, 'correct': q['correct'], 'answer': ans,
                        'verdict': r.get('verdict'), 'confidence': r.get('confidence'), 'rule_ref': q['rule_ref'],
                        'ref': r.get('ref'), 'quote': r.get('quote'), 'quote_check': qf, 'note': r.get('note', ''),
                        'status': q['status'], 'flags': flags})
    json.dump(out, open(R / 'docs/blind_audit/compare.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    from collections import Counter
    c = Counter(fl for o in out for fl in o['flags'])
    print(len(out), dict(c))

if __name__ == '__main__':
    main()
