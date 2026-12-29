import json, sys, cairosvg, shutil
from pathlib import Path
R=Path('/home/claude/pdd-kz-questions'); B=Path('/home/claude/blind')
qs=json.load(open(R/'data/questions.json'))['questions']
import re
from collections import defaultdict
byc=defaultdict(list)
for s in json.load(open(R/'data/signs.json'))['signs']: byc[s['code']].append(s)
def resolve(q,code):
    L=byc.get(code)
    if not L: return None
    if len(L)==1: return L[0]
    rr=q.get('rule_ref') or ''; tail=r'(?![\d.]*\d)'
    m1=bool(re.search('1-қосымша,\\s*'+re.escape(code)+tail,rr)); m2=bool(re.search('2-қосымша,\\s*'+re.escape(code)+tail,rr))
    kind='marking' if (m2 and not m1) else 'sign' if (m1 and not m2) else ('marking' if q['topic']=='razmetka' else 'sign')
    return next((s for s in L if (s.get('kind')=='marking')==(kind=='marking')), L[0])
_sc=json.load(open(R/'data/scenes/index.json'))['scenes']
scenes={s['question']:s for s in _sc if 'figure' not in s}
figscenes={s['id']:s for s in _sc if 'figure' in s}
def topng(src,dst):
    if src.suffix=='.svg': cairosvg.svg2png(url=str(src),write_to=str(dst),output_width=900)
    else: shutil.copy(src,dst)
    return dst
order=sorted(json.load(open(R/'data/config.json'))['topics'].items(), key=lambda kv:-kv[1])
SIZE=30
plan=[]
for topic,w in order:
    tq=[q for q in qs if q['topic']==topic]
    nb=max(1,round(len(tq)/SIZE)); per=-(-len(tq)//nb)
    for b in range(nb):
        items=[]
        for q in tq[b*per:(b+1)*per]:
            imgs=[]; k=0
            seen=[]
            for code in q['sign_codes']:
                s=resolve(q,code)
                if s is None or id(s) in seen: continue
                seen.append(id(s))
                if not s or not s.get('verified'): continue
                img=s.get('image') or s.get('svg')
                for v in s.get('variants',[]):
                    if q['id'] in v['questions']: img=v['image']
                if not img: continue
                k+=1; src=R/'data'/img
                dst=B/'images'/f"{q['id']}_{k}{'.png' if src.suffix=='.svg' else src.suffix}"
                imgs.append(str(topng(src,dst)))
            sc=scenes.get(q['id'])
            if sc and sc['verified']:
                k+=1; imgs.append(str(topng(R/'data'/sc['svg'],B/'images'/f"{q['id']}_{k}.png")))
            for f in q.get('figures',[]):
                sc=figscenes.get(f['ref'])
                if sc and sc['verified']:
                    k+=1; imgs.append(str(topng(R/'data'/sc['svg'],B/'images'/f"{q['id']}_fig{f['label']}.png")))
            item={'id':q['id'],'question':q['question'],'options':{str(i):o for i,o in enumerate(q['options'])},'images':imgs}
            if q.get('figures'): item['figure_labels']=[f['label'] for f in q['figures']]
            items.append(item)
        name=f"{topic}_{b+1:02d}"
        json.dump(items,open(B/'batches'/f'{name}.json','w'),ensure_ascii=False,indent=1)
        plan.append({'batch':name,'topic':topic,'weight':w,'n':len(items)})
json.dump(plan,open('/home/claude/work/plan.json','w'),ensure_ascii=False,indent=1)
print(len(plan), sum(p['n'] for p in plan))
for p in plan: print(p['batch'],p['weight'],p['n'])
