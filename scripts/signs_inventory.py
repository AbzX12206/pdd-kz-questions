#!/usr/bin/env python3
"""Write docs/SIGNS_INVENTORY.md: which sign/marking codes the question bank uses and how hard each is to draw.

Usage: python scripts/signs_inventory.py
"""
from __future__ import annotations

import collections
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from signs_common import ROOT, group_key, kinds_by_code, load_questions, load_signs, resolve_kind  # noqa: E402


def expand(spec: str):
    out = []
    for part in spec.split():
        if "-" in part:
            a, b = part.split("-")
            pa, pb = a.split("."), b.split(".")
            for n in range(int(pa[-1]), int(pb[-1]) + 1):
                out.append(".".join(pa[:-1] + [str(n)]))
        else:
            out.append(part)
    return set(out)


# Complexity of a sign's picture (estimate, before comparing with the official images).
# A: shapes, digits, letters and straight arrows only.
# B: curved arrows, road schemes, simple objects (traffic light, chevrons, slope).
# C: pictograms of people, animals, vehicles and other objects; not drawn "approximately".
TIER_A = expand(
    "1.3.1-1.3.2 1.4.1-1.4.6 1.30 1.31.1-1.31.5 2.1 2.2 2.3.1-2.3.7 2.4 2.5 "
    "3.1 3.2 3.11 3.13 3.14 3.18.1-3.18.2 3.19 3.24 3.25 3.27 3.28 3.29 3.30 3.31 "
    "4.1.1-4.1.6 4.2.1-4.2.3 4.7 4.8 5.5 5.6 5.7.1-5.7.2 5.15 5.18.1-5.18.2 "
    "7.1.1-7.1.4 7.2.1-7.2.6 7.3.1-7.3.3 7.5.4-7.5.7 7.11 7.13")
TIER_B = expand(
    "1.6 1.7 1.8 1.11.1-1.11.2 1.12.1-1.12.2 1.13 1.14 1.18.1-1.18.3 1.19 1.32.1-1.32.3 "
    "2.6 2.7 3.12 3.15 3.16 3.17 3.17.2 3.17.3 4.3 5.8.1-5.8.9 5.11.1-5.11.2 5.19.1-5.19.3 "
    "5.34.1-5.34.2 5.35 5.36 5.37 7.6.1-7.6.18 7.9 7.14")


def tier(kind, code):
    if kind == "marking":
        return "M"
    return "A" if code in TIER_A else "B" if code in TIER_B else "C"


def main():
    qs = load_questions()
    signs = load_signs()
    kinds = kinds_by_code(signs)
    by_key = {(s["kind"], s["code"]): s for s in signs}

    used = collections.Counter()          # (kind, code) -> questions
    unknown = collections.Counter()
    q_any = q_sign = q_mark = q_img = 0
    for q in qs:
        codes = q.get("sign_codes") or []
        if not codes:
            continue
        q_any += 1
        ks = set()
        for c in codes:
            k = resolve_kind(q, c, kinds)
            if k is None:
                unknown[c] += 1
                continue
            used[(k, c)] += 1
            ks.add(k)
        q_sign += "sign" in ks
        q_mark += "marking" in ks
        q_img += bool(q.get("needs_image"))
    raw_codes = {c for q in qs for c in (q.get("sign_codes") or [])}
    needs_image = sum(bool(q.get("needs_image")) for q in qs)

    groups = collections.OrderedDict()
    for s in signs:
        groups.setdefault((s["kind"], s["group"]), []).append(s)

    L = []
    w = L.append
    w("# Жол белгілері мен таңбаларының тізімдемесі / Инвентаризация знаков и разметки")
    w("")
    w("Сгенерировано `scripts/signs_inventory.py` из `data/questions.json` (не изменялся), `data/signs.json` "
      "и `data/sources/pdd_text_kk.md` (официальный текст ПДД РК, приказ МВД № 534 от 30.06.2023, "
      "приложение 1 «Жол белгілері» и приложение 2 «Жол таңбасы»).")
    w("")
    w("## Итоги")
    w("")
    n_sign = sum(1 for s in signs if s["kind"] == "sign")
    n_mark = sum(1 for s in signs if s["kind"] == "marking")
    used_sign = sorted((c for k, c in used if k == "sign"), key=_key)
    used_mark = sorted((c for k, c in used if k == "marking"), key=_key)
    w("| Показатель | Значение |")
    w("|---|---|")
    w(f"| Уникальных кодов в `sign_codes` | {len(raw_codes)} |")
    w(f"| из них знаки (приложение 1, группы 1–7) | {len(used_sign)} |")
    w(f"| из них разметка (приложение 2) | {len(used_mark)} |")
    w(f"| пар «вид + код» всего (один код бывает и знаком, и разметкой в разных вопросах) | {len(used)} |")
    w(f"| Кодов, которых нет в приложениях | {len(unknown)} |")
    w(f"| Вопросов с `sign_codes` | {q_any} из {len(qs)} |")
    w(f"| … со знаками / с разметкой | {q_sign} / {q_mark} |")
    w(f"| … из них с `needs_image: true` | {q_img} (всего `needs_image`: {needs_image}) |")
    w(f"| Знаков в приложении 1 | {n_sign} |")
    w(f"| Видов разметки в приложении 2 | {n_mark} |")
    w("")
    w("Примечания:")
    w("")
    w("- В ПДД РК семь групп знаков (1-тарау … 7-тарау), а не восемь: «8» в задании не соответствует тексту.")
    w("- Коды 1.1–1.23 и 2.1–2.7 есть и среди знаков, и среди разметки. Вид в вопросе определяется по "
      "`rule_ref` («1-қосымша» = знак, «2-қосымша» = разметка), затем по теме `razmetka`; иначе это знак "
      "(в тексте вопроса стоит «белгі»). Правило в `scripts/signs_common.py`, оно же в приложении.")
    w("- При инвентаризации найдены и исправлены пропуски парсера `build_signs.py`: в официальном тексте "
      "после кода стоит точка («5.19.1. - 5.19.3.», «5.20.2.»), из-за чего 5.19.2, 5.19.3 и 5.20.2 "
      "не попадали в `signs.json`. Теперь знаков 307 (было 304).")
    w("- В официальном казахском тексте название знака 3.7 дано по-русски: «Движение транспортных средств "
      "с прицепом». Сохранено дословно, отмечено в `app/I18N_REVIEW.md`.")
    w("- У части разметки в приложении 2 нет отдельного названия (только описание после кода). Такие "
      "записи получают имя вида «1.1 таңбасы», это отмечено полем `name_from_code`.")
    w("")
    w("## Коды, которых нет в приложениях")
    w("")
    if unknown:
        for c, n in sorted(unknown.items(), key=lambda x: _key(x[0])):
            w(f"- `{c}` — вопросов: {n}")
    else:
        w("Нет: каждый код из `sign_codes` найден в приложении 1 или 2.")
    w("")
    w("## По группам")
    w("")
    w("Сложность рисунка (оценка): **A** — фигуры, цифры, буквы, прямые стрелки; **B** — изогнутые стрелки, "
      "схемы дорог, простые предметы; **C** — пиктограммы людей, животных, транспорта и предметов; "
      "**M** — разметка (линии, описанные текстом приложения 2).")
    w("")
    w("| Группа | Всего | В вопросах | A | B | C | M |")
    w("|---|---|---|---|---|---|---|")
    for (kind, g), items in groups.items():
        t = collections.Counter(tier(kind, s["code"]) for s in items)
        u = sum(1 for s in items if (kind, s["code"]) in used)
        w(f"| {g} | {len(items)} | {u} | {t['A']} | {t['B']} | {t['C']} | {t['M']} |")
    w("")
    w("## Коды из вопросов")
    w("")
    w("Сурет: «бар» — есть рисунок в `data/signs/svg`, «✓» — сверен (`verified: true`), «—» — рисунка нет.")
    w("")
    w("| Код | Вид | Название (дословно) | Вопросов | Сложность | Сурет |")
    w("|---|---|---|---|---|---|")
    for (kind, code), n in sorted(used.items(), key=lambda x: (x[0][0] != "sign", _key(x[0][1]))):
        s = by_key[(kind, code)]
        name = s["name_kk"] or "—"
        pic = "✓" if s.get("verified") else "бар" if s.get("svg") else "—"
        w(f"| {code} | {'белгі' if kind == 'sign' else 'таңба'} | {name} | {n} | {tier(kind, code)} | {pic} |")
    w("")
    ta = sum(1 for s in signs if tier(s["kind"], s["code"]) == "A")
    tb = sum(1 for s in signs if tier(s["kind"], s["code"]) == "B")
    tc = sum(1 for s in signs if tier(s["kind"], s["code"]) == "C")
    ua = sum(1 for (k, c) in used if tier(k, c) == "A")
    ub = sum(1 for (k, c) in used if tier(k, c) == "B")
    uc = sum(1 for (k, c) in used if tier(k, c) == "C")
    um = sum(1 for (k, c) in used if k == "marking")
    w("## Способ получения рисунков")
    w("")
    w("Исходный текст приложения 1 содержит только коды, названия и правила действия знаков; внешний вид "
      "(цвет, форма, пиктограмма) задан рисунками приложения и стандартом СТ РК 1125, которых в "
      "`pdd_text_kk.md` нет (в шапке файла: «2-сурет … суреттер кестесі … енгізілмеген»). Поэтому:")
    w("")
    w("1. **SVG, нарисованные кодом** (`scripts/draw_signs.py`) — основной способ. Никаких сторонних файлов, "
      "лицензия та же, что у проекта. Каждый рисунок строится из примитивов (круг, треугольник, ромб, "
      "прямоугольник, стрелка, цифры шрифтом без засечек).")
    w("2. **Сверка с официальными рисунками** приложения 1 и 2 на adilet.zan.kz (документ V2300033003). "
      "Официальные нормативные акты и их приложения в РК не являются объектами авторского права "
      "(Закон РК «Об авторском праве и смежных правах», ст. 8), поэтому их можно использовать как эталон. "
      "Сейчас сеть окружения этот сайт не пропускает; доступ запрошен отдельно. Пока сверки нет, "
      "у рисунков ставится `verified: false`: они видны в справочнике и отчёте, но не попадают "
      "в «Белгіні тап» и в показ у вопроса.")
    w("3. Разметку (приложение 2) можно сверить с текстовым описанием самого приложения: там указаны тип линии "
      "(«жалпақ тұтас сызық», «штрихтарының ұзындығы олардың арасындағы аралықтан 3 есе артық үзік сызық»), "
      "цвет («1.4, 1.10 және 1.17 сызықтар тек сары түсті»). Там, где описание полное, `verified: true` "
      "ставится по описанию; где описание неполное — `false`.")
    w("4. Wikimedia Commons и другие сторонние изображения не используются.")
    w("")
    w("### Оценка")
    w("")
    w(f"- Всего знаков: A — {ta}, B — {tb}, C — {tc}; разметка — {n_mark}.")
    w(f"- Из используемых в вопросах: A — {ua}, B — {ub}, C — {uc}, разметка — {um}.")
    w(f"- Надёжно нарисовать кодом можно группу A (≈{ta}) и часть B (≈{tb // 2}): там нет мелких "
      "пиктограмм, а отличие от эталона легко увидеть при сверке. Группа C (пиктограммы) кодом "
      "«примерно» не рисуется: для неё нужен официальный рисунок как основа.")
    w("- Порядок работ: сначала коды из вопросов группы A (запреты, приоритеты, предписывающие стрелки, "
      "ограничения скорости), затем B, затем остальные знаки по группам.")
    w("")
    (ROOT / "docs").mkdir(exist_ok=True)
    (ROOT / "docs" / "SIGNS_INVENTORY.md").write_text("\n".join(L), encoding="utf-8")
    print(f"codes {len(raw_codes)}: signs {len(used_sign)}, markings {len(used_mark)}, unknown {len(unknown)}; "
          f"questions {q_any}; tiers used A{ua} B{ub} C{uc} M{um}; all A{ta} B{tb} C{tc}")


def _key(code):
    return [int(x) for x in code.split(".")]


if __name__ == "__main__":
    main()
