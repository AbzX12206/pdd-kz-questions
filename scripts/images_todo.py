#!/usr/bin/env python3
"""List the questions that need a picture and have none yet, and write docs/IMAGES_TODO.md.

A question "has a picture" exactly as in the app (AppState.RefreshMediaSet and SignCatalog.IsWithoutImage):
  - one of its sign_codes resolves to a verified sign or marking record with a picture, or
  - it has a verified scene (data/scenes/index.json, not a numbered figure), or
  - it has numbered figures (figures) and every one of them can be shown.
A drawn but unverified scene does not count: such a question is listed as "drawn, needs review".

The baseline (questions without a picture when the work on them started, 0.5.0-pre3) is kept in
scripts/images_todo_baseline.json so that every stage shows what was closed and what is left.

Usage: python scripts/images_todo.py            write docs/IMAGES_TODO.md
       python scripts/images_todo.py --check    exit 1 if docs/IMAGES_TODO.md is out of date
       python scripts/images_todo.py --init     (once) write the baseline from the current state
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from collections import Counter, OrderedDict

from common import DATA, ROOT, load_json

BASELINE = ROOT / "scripts" / "images_todo_baseline.json"
OUT = ROOT / "docs" / "IMAGES_TODO.md"
SKIPPED_DOC = ROOT / "docs" / "SCENES_SKIPPED.md"

# Category → stage of the plan (docs/IMAGES_TODO.md). Order matters: the first rule that matches wins.
CATEGORIES = OrderedDict([
    ("controller", ("Регулировщик и дежурный по переезду (фигура человека)", "C")),
    ("crossing", ("Железнодорожный переезд", "D")),
    ("marking", ("Разметка", "E")),
    ("light", ("Светофор крупным планом", "B")),
    ("lanes", ("Обгон, полосы, остановка (знаки 5.8.x, остановка)", "F")),
    ("other", ("Прочее", "F")),
])


def category(q) -> str:
    text = q.get("question", "")
    rr = q.get("rule_ref", "")
    codes = q.get("sign_codes") or []
    if re.search(r"реттеуші|кезекші", text, re.I):
        return "controller"
    if q["topic"] == "pereezdy" or re.search(r"теміржол өтпе|өтпедегі|өтпеге", text, re.I):
        return "crossing"
    if "2-қосымша" in rr:
        return "marking"
    if q["topic"] == "svetofor" or "бағдаршам" in text:
        return "light"
    if q["topic"] in ("obgon", "raspolozhenie", "ostanovka") or any(c.startswith("5.8.") for c in codes):
        return "lanes"
    return "other"


def _resolver(signs):
    by = {}
    for s in signs:
        by.setdefault(s["code"], []).append(s)

    def resolve(q, code):
        recs = by.get(code) or []
        if not recs:
            return None
        if len(recs) == 1:
            return recs[0]
        rr = q.get("rule_ref") or ""
        tail = r"(?![\d.]*\d)"
        m1 = re.search(r"1-қосымша,\s*" + re.escape(code) + tail, rr)
        m2 = re.search(r"2-қосымша,\s*" + re.escape(code) + tail, rr)
        kind = ("marking" if m2 and not m1 else "sign" if m1 and not m2
                else "marking" if q["topic"] == "razmetka" else "sign")
        return next((r for r in recs if r["kind"] == kind), recs[0])
    return resolve


def state(questions, signs, index):
    """id → (has_picture, how) for every question with needs_image."""
    resolve = _resolver(signs)
    usable = lambda r: bool(r and r.get("verified") and (r.get("svg") or r.get("image")))
    scenes = {}
    figures = set()
    for e in index:
        if e.get("figure"):
            if e.get("verified"):
                figures.add(e["id"])
        else:
            scenes[e["question"]] = bool(e.get("verified"))
    out = {}
    for q in questions:
        if not q.get("needs_image"):
            continue
        qid = q["id"]
        if any(usable(resolve(q, c)) for c in q.get("sign_codes") or []):
            out[qid] = (True, "знак")
        elif scenes.get(qid):
            out[qid] = (True, "схема")
        elif q.get("figures") and all(
                f["kind"] != "scene" and usable(resolve(q, f["ref"])) or f["kind"] == "scene" and f["ref"] in figures
                for f in q["figures"]):
            out[qid] = (True, "рисунки")
        elif qid in scenes:
            out[qid] = (False, "схема нарисована, не проверена")
        else:
            out[qid] = (False, "нет")
    return out


def skipped_before():
    """Questions listed in docs/SCENES_SKIPPED.md for a reason (not the "out of stage by decision" list)."""
    res = {}
    section = ""
    for line in SKIPPED_DOC.read_text(encoding="utf-8").splitlines():
        if line.startswith("#"):
            section = line.lstrip("#").strip()
            continue
        if "по решению" in section:
            continue
        for m in re.finditer(r"\b([a-z_]+)-(\d{3})((?:,\s*\d{3})*)", line):
            ids = [f"{m.group(1)}-{m.group(2)}"] + [f"{m.group(1)}-{n}" for n in re.findall(r"\d{3}", m.group(3))]
            for i in ids:
                res.setdefault(i, section)
    return res


def render(questions, st, baseline, skipped) -> str:
    byid = {q["id"]: q for q in questions}
    lines = ["# Вопросы без картинки (needs_image: true)", "",
             "Файл создаёт `python scripts/images_todo.py` (проверка в CI: `--check`). Правило «есть картинка» то же,",
             "что в приложении: проверенный знак или разметка из `sign_codes`, проверенная схема или все нумерованные",
             "рисунки (`figures`). Исходный список — вопросы без картинки на момент 0.5.0-pre3",
             "(`scripts/images_todo_baseline.json`).", ""]
    left = [i for i in baseline if i in st and not st[i][0]]
    closed = [i for i in baseline if i in st and st[i][0]]
    new_left = sorted(i for i, (ok, _) in st.items() if not ok and i not in baseline)
    lines += [f"**Итог:** в исходном списке {len(baseline)}, закрыто {len(closed)}, осталось {len(left)}"
              + (f", новых без картинки {len(new_left)}" if new_left else "") + ".", ""]
    lines += ["| Категория | Этап | Всего | Закрыто | Осталось |", "|---|---|---|---|---|"]
    for key, (name, stage) in CATEGORIES.items():
        ids = [i for i in baseline if category(byid[i]) == key]
        c = sum(1 for i in ids if st.get(i, (False,))[0])
        lines.append(f"| {name} | {stage} | {len(ids)} | {c} | {len(ids) - c} |")
    lines.append("")
    for key, (name, stage) in CATEGORIES.items():
        ids = [i for i in baseline if category(byid[i]) == key]
        if not ids:
            continue
        lines += [f"## {name} (этап {stage})", "", "| Вопрос | Тема | Картинка | О чём |", "|---|---|---|---|"]
        for i in ids:
            q = byid[i]
            how = st[i][1] if i in st else "needs_image снят"
            mark = " ★" if i in skipped else ""
            text = q["question"].replace("|", "/")
            text = text if len(text) <= 110 else text[:107].rstrip() + "…"
            lines.append(f"| {i}{mark} | {q['topic']} | {how} | {text} |")
        lines.append("")
    lines += ["## Ранее пропущенные (`docs/SCENES_SKIPPED.md`)", "",
              "Отмечены ★ в таблицах выше. Причина — раздел, в котором вопрос был указан.", "",
              "| Вопрос | Раздел SCENES_SKIPPED.md | Картинка сейчас |", "|---|---|---|"]
    for i in baseline:
        if i in skipped:
            lines.append(f"| {i} | {skipped[i]} | {st[i][1] if i in st else 'needs_image снят'} |")
    lines.append("")
    others = [i for i in skipped if i not in baseline and i in byid and st.get(i, (False, ""))[1] != "схема"]
    if others:
        lines += ["Пропущенные ранее вопросы, которых нет в исходном списке (у них уже есть картинка знака или",
                  "needs_image: false). Этап F пробует нарисовать схему и для них.", "",
                  "| Вопрос | Раздел SCENES_SKIPPED.md | needs_image | Картинка сейчас |", "|---|---|---|---|"]
        for i in others:
            ni = bool(byid[i].get("needs_image"))
            lines.append(f"| {i} | {skipped[i]} | {'да' if ni else 'нет'} | {st[i][1] if i in st else '—'} |")
        lines.append("")
    if new_left:
        lines += ["## Новые вопросы без картинки (нет в исходном списке)", ""] + [f"- {i}" for i in new_left] + [""]
    return "\n".join(lines)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--init", action="store_true")
    a = ap.parse_args()
    questions = load_json(DATA / "questions.json")["questions"]
    signs = load_json(DATA / "signs.json")["signs"]
    index = load_json(DATA / "scenes" / "index.json")["scenes"]
    st = state(questions, signs, index)
    if a.init:
        ids = [q["id"] for q in questions if q["id"] in st and not st[q["id"]][0]]
        BASELINE.write_text(json.dumps({"since": "0.5.0-pre3", "questions": ids}, ensure_ascii=False, indent=1) + "\n",
                            encoding="utf-8")
        print(f"Baseline: {len(ids)} questions")
        return 0
    baseline = load_json(BASELINE)["questions"]
    text = render(questions, st, baseline, skipped_before())
    if a.check:
        if not OUT.exists() or OUT.read_text(encoding="utf-8") != text:
            print("docs/IMAGES_TODO.md is out of date: run python scripts/images_todo.py")
            return 1
        print("docs/IMAGES_TODO.md is up to date")
        return 0
    OUT.write_text(text, encoding="utf-8")
    left = sum(1 for i in baseline if i in st and not st[i][0])
    print(f"Wrote {OUT.relative_to(ROOT)}: baseline {len(baseline)}, left {left}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
