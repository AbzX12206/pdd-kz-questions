#!/usr/bin/env python3
"""Build docs/BLIND_AUDIT.md from docs/blind_audit/{compare,adjudication,duplicates}.json."""
import json, re
from collections import Counter, defaultdict
from pathlib import Path
R = Path(__file__).resolve().parents[2]
D = R / 'docs/blind_audit'
qs = {q['id']: q for q in json.load(open(R / 'data/questions.json', encoding='utf-8'))['questions']}
cmp_ = {o['id']: o for o in json.load(open(D / 'compare.json', encoding='utf-8'))}
adj = {o['id']: o for o in json.load(open(D / 'adjudication.json', encoding='utf-8'))}
dups = json.load(open(D / 'duplicates.json', encoding='utf-8'))
prog = json.load(open(D / 'progress.json', encoding='utf-8'))
NEW_NR = ['znaki-038', 'znaki-125', 'manevrirovanie-066', 'skorost-008', 'skorost-009', 'avtomagistrali-034']
OLD_NR = ['obshchie-021', 'svetofor-010', 'svetofor-071', 'manevrirovanie-019', 'skorost-010', 'perekrestki-085', 'perekhody-024',
          'svet_buksirovka-061', 'znaki-042', 'razmetka-016', 'razmetka-036', 'pervaya_pomosch-021', 'pervaya_pomosch-033', 'pervaya_pomosch-095']

def cell(s, n=None):
    s = (s or '').replace('|', '\\|').replace('\n', ' ').strip()
    if n and len(s) > n: s = s[:n - 1].rstrip() + '…'
    return s

def opt(q, i): return f"{i} — {q['options'][i]}"
def blind_ans(i):
    o = cmp_[i]; q = qs[i]
    return '; '.join(opt(q, a) for a in o['answer']) or 'нет верного'
def quote(i):
    o = cmp_[i]; return f"{o['ref']}: «{cell(o['quote'], 300)}»"

def row(i, fix):
    q = qs[i]
    return f"| {i} | {cell(q['question'])} | {opt(q, q['correct'])} | {cell(blind_ans(i))} | {cell(quote(i))} | {cell(fix)} |"

H = '| id | вопрос | отмеченный ответ | ответ проверяющего | цитата | предлагаемая правка |\n|---|---|---|---|---|---|'
total = len(cmp_)
mism = [i for i, o in cmp_.items() if 'mismatch' in o['flags']]
several = [i for i, o in cmp_.items() if 'several' in o['flags'] or 'several_correct' in adj.get(i, {}).get('issues', [])]
none_ = [i for i, o in cmp_.items() if 'none' in o['flags'] or 'none_correct' in adj.get(i, {}).get('issues', [])]
issues = Counter(x for o in adj.values() for x in o['issues'])
by = defaultdict(list)
for i, o in adj.items():
    for x in o['issues']: by[x].append(i)
order = list(qs)
srt = lambda L: sorted(set(L), key=order.index)

P832 = {'p1': 'п. 1', 'p2': 'п. 2', 'p5-1': 'п. 5-1', 'p9': 'п. 9', 'p73': 'п. 73', 'p88': 'п. 88', 'p166': 'п. 166',
        'p168-1': 'п. 168-1', 'p172-1': 'п. 172-1'}
import importlib.util
spec = importlib.util.spec_from_file_location('cmpmod', R / 'scripts/blind_audit/compare.py'); cm = importlib.util.module_from_spec(spec); spec.loader.exec_module(cm)
cnt832 = Counter(); ids832 = []
for i, o in cmp_.items():
    if 'p832' not in o['flags']: continue
    ids832.append(i)
    keys = (cm.ref_keys(qs[i]['rule_ref']) | cm.ref_keys(o['ref'])) & cm.P832
    for k in keys: cnt832[P832.get(k, 'глава 27 (пп. 190–199)')] += 1

L = []
w = L.append
w('# Слепая проверка ответов базы (декабрь 2026)\n')
w('Задача владельца от 22.12.2026: заново ответить на каждый вопрос, не видя отмеченного ответа, и сравнить. '
  'Сырые данные — `docs/blind_audit/` (ответы проверяющих по пакетам — `raw/`, сравнение — `compare.json`, разбор спорных '
  'мест — `adjudication.json`, дубли — `duplicates.json`, прогресс — `progress.json`), скрипты — `scripts/blind_audit/`.\n')
w('## Итог\n')
w(f'- Проверено **{total} из {len(qs)}** вопросов, все 23 темы, в порядке веса темы в экзамене (`data/config.json` → `topics`): '
  + ', '.join(prog['order_by_exam_weight']) + '.')
w(f'- Расхождений отмеченного ответа с ответом проверяющего: **{len(mism)}**. Отмеченный ответ подтверждён цитатой во всех вопросах.')
w(f'- Два верных варианта: **{len(several)}** ({", ".join(several)}); ни одного верного: **{len(none_)}**.')
w(f'- Неверный `rule_ref`: **{issues["rule_ref_wrong"]}** (ответ при этом верен).')
w(f'- Ответ не подтверждён источником: **{issues["unsupported"]}**; несколько ответов держатся на выводе из текста, а не на прямой цитате — они перечислены ниже.')
w(f'- Картинка противоречит условию: **{issues["image_mismatch"]}**; из них в {len(NEW_NR)+1} вопросах по картинке выходит другой ответ.')
w(f'- Нормы, изменённые приказом № 832: затронуто **{len(ids832)}** вопросов; расхождений с нынешним текстом нет.')
w(f'- Переведено в `needs_review`: **{len(NEW_NR)}** ({", ".join(NEW_NR)}); skorost-010 с той же ошибкой уже был в `needs_review`. Теперь `needs_review` у 20 вопросов, `ok` у 1463.')
nd = Counter(o['class'] for o in dups)
w(f'- Дубли: **{nd["duplicate"]}** пар, почти дубли: **{nd["near_duplicate"]}** пар (из {len(dups)} пар-кандидатов). Ничего не удалено.')
w('- Сами вопросы, ответы и `rule_ref` не исправлялись: ниже только предложения.\n')

w('## Как проверяли\n')
w('1. Для каждого вопроса собран «слепой» листок: текст вопроса, варианты и картинки ровно так, как их показывает приложение '
  '(сверенные рисунки знаков по `sign_codes` с выбором знак/разметка, как в `SignCatalog.Resolve`, второй рисунок из '
  '`data/signs/variants.json`, сверенные сцены и пронумерованные рисунки). Без `correct`, `explanation`, `rule_ref`, `status` и прежних вердиктов. '
  'Листки и копия источников лежали в отдельном каталоге; проверяющим запрещено было открывать репозиторий (инструкция — `scripts/blind_audit/INSTRUCTIONS.md`).')
w('2. Проверяющие (отдельные субагенты Claude, пакеты по ~30 вопросов, 49 пакетов) отвечали только по `data/sources/pdd_text_kk.md`, для первой помощи — по '
  '`data/sources/first_aid/`, отмечали все верные варианты и давали дословную цитату. Цитаты проверены поиском по файлу: '
  f'{sum(o["quote_check"]=="exact" for o in cmp_.values())} найдены целиком, {sum(o["quote_check"]=="partial" for o in cmp_.values())} — с небольшими отличиями в разметке (такие вопросы тоже разобраны вручную).')
w('3. `scripts/blind_audit/compare.py` сравнил ответы с `correct`, ссылки проверяющих с `rule_ref` и отметил пункты, изменённые приказом № 832.')
w(f'4. {len(adj)} вопросов с любым замечанием (расхождение, низкая уверенность, другая ссылка, замечание о картинке или формулировке, № 832, неполная цитата) '
  'разобрали уже не вслепую: отдельный проверяющий видел отмеченный ответ и `rule_ref` и сверял их с текстом (`scripts/blind_audit/ADJ_INSTRUCTIONS.md`).')
w('5. Дубли: `scripts/blind_audit/dups.py` отобрал пары по сходству текста и по общей картинке-схеме, проверяющий разделил их на классы.\n')
w('**Ограничения.** Проверяющие — модели, а не эксперты по ПДД и не носители казахского языка. Слепой ответ зависит от вариантов: '
  'если неверные варианты явно слабые, совпадение с `correct` ожидаемо и ошибку в самой норме можно не заметить. '
  'Русский текст ПДД для сверки не использовался. Приказ № 832 сам по себе не читался: что именно он изменил внутри п. 2 и п. 9, '
  'из сносок не видно, поэтому вопросы сверены только с нынешним текстом.\n')

w('## 1. Явно неверные вопросы → `needs_review`\n')
w('Во всех случаях причина одна: приложение показывает официальный рисунок кода знака, а на нём другое значение, чем в условии '
  '(3.24 — «50», 3.4 — «8 т», 5.8.2 — только «прямо», 5.21.1 — синее поле). Текст и отмеченный ответ верны, но по картинке выходит другой ответ.\n')
w(H)
for i in NEW_NR + ['skorost-010']:
    w(row(i, adj[i]['fix']))
w('')
w('Общая правка: для таких вопросов нужен свой рисунок с нужным числом или стрелкой (нарисованный, через механизм `variants.json` или '
  'отдельный рисунок вопроса), либо убрать код из `sign_codes`, чтобы рисунок не показывался. Тот же недостаток без смены ответа — '
  'в разделе 4.\n')

w('## 2. Расхождения, два верных варианта, ни одного верного\n')
w(f'Прямых расхождений нет. Два верных варианта — только znaki-038 (раздел 1). Ни одного верного — нет.\n')
w('Вопросы, где проверяющий отметил, что отдельные варианты тоже верны, а верным считается обобщающий «Барлығы дұрыс» '
  '(manevrirovanie-021, perekhody-017, raspolozhenie-002, raspolozhenie-020): это замысел вопроса, не ошибка.\n')

w('## 3. Неверный `rule_ref`\n')
w('Ответ верен, но указанный пункт не содержит нормы. Почти всегда норма записана в общей части главы приложения 1 или 2 '
  '(расстояния установки, зона действия, исключения для маршрутных ТС и такси, цвет линий), а ссылка ведёт на описание отдельного знака.\n')
w('| id | вопрос | `rule_ref` сейчас | предлагаемый `rule_ref` | цитата | комментарий |\n|---|---|---|---|---|---|')
for i in srt(by['rule_ref_wrong']):
    a = adj[i]; q = qs[i]
    qt = a.get('quote') or cmp_[i]['quote']
    w(f"| {i} | {cell(q['question'], 160)} | {cell(q['rule_ref'])} | {cell(a.get('suggested_rule_ref'))} | «{cell(qt, 220)}» | {cell(a['comment'], 220)} |")
w('')

w('## 4. Картинка не совпадает с условием (ответ не меняется)\n')
w(H)
for i in srt(by['image_mismatch']):
    if i in NEW_NR or i == 'skorost-010': continue
    w(row(i, adj[i]['fix']))
w('')

w('## 5. Ответ держится на выводе из текста или на прочтении картинки\n')
w('Проверяющий выбрал тот же ответ, но прямой нормы нет: ответ выведен из соседних пунктов или из смысла. При разборе ответ признан '
  'подтверждённым (`unsupported` — 0), но формулировку условия стоит уточнить.\n')
w(H)
inf = [i for i, o in cmp_.items() if o['confidence'] != 'high' and i not in NEW_NR and i != 'skorost-010' and 'image_mismatch' not in adj.get(i, {}).get('issues', [])]
for i in srt(inf):
    a = adj.get(i, {})
    w(row(i, a.get('fix') or cmp_[i]['note']))
w('')

w('## 6. Нормы, изменённые приказом № 832\n')
w('По сноскам «Ескерту» приказ № 832 от 03.11.2026 изменил пп. 1, 2, 9, 88 (исключён пп. 5), 166, 168-1, изложил в новой редакции '
  'пп. 73 и 172-1, добавил п. 5-1 и главу 27 (пп. 190–199). Вопросы, у которых `rule_ref` или ссылка проверяющего попадает в эти пункты:\n')
w('| пункт | вопросов |\n|---|---|')
for k, v in sorted(cnt832.items(), key=lambda kv: -kv[1]): w(f'| {k} | {v} |')
w('')
w(f'Во всех {len(ids832)} вопросах слепой ответ совпал с отмеченным и подтверждён нынешним текстом. Отдельно:')
w('- **zhilye_zony-008, zhilye_zony-009:** п. 122 4) по-прежнему ссылается на п. 88 5), который приказ № 832 исключил. Сам запрет '
  'и исключение для электромобилей в п. 122 4) остались, ответы верны. Это недочёт официального текста; в вопросах ссылки на 88 5) нет.')
w('- **ostanovka-050:** держится на п. 88 3), который не менялся; исключённый пп. 5) на ответ не влияет.')
w('- **skorost-***, **zhilye_zony-023:** п. 73 в новой редакции; числа в вопросах совпадают с нынешней редакцией.')
w('- **spec_uchastniki-040–045, dtp_pomosch-034–038:** глава 27 (ТС без водителя) — новая; вопросы соответствуют тексту.\n')

w('## 7. Прочее (не ошибки ответа)\n')
w('**Верный вариант неполон** (остальные варианты явно неверны):\n')
for i in srt(by['incomplete_correct']):
    w(f"- {i}: {cell(adj[i]['fix'] or adj[i]['comment'], 300)}")
w('\n**Формулировка:**\n')
for i in srt(by['wording']):
    w(f"- {i}: {cell(adj[i]['fix'] or adj[i]['comment'], 300)}")
w('\n**Опечатки и неточности самого официального текста** (на ответы не влияют):\n')
for i in srt(by['source_issue']):
    w(f"- {i}: {cell(adj[i]['comment'], 300)}")
w('')

w('## 8. Вопросы, которые уже были в `needs_review`\n')
w('Слепой ответ совпал с отмеченным у всех. Решение о возврате в `ok` за владельцем.\n')
w('| id | ответ проверяющего | замечание |\n|---|---|---|')
for i in OLD_NR:
    a = adj.get(i, {}); note = a.get('comment') or cmp_[i]['note'] or 'замечаний нет'
    w(f"| {i} | {cell(blind_ans(i), 120)} | {cell(note, 300)} |")
w('')

w('## 9. Дубли и почти одинаковые вопросы\n')
w(f'Кандидатов {len(dups)}: {nd["duplicate"]} дублей, {nd["near_duplicate"]} почти дублей, {nd["reverse"]} пар «одна норма или схема с разных сторон» '
  f'(допустимо), {nd["distinct"]} разных вопросов. Большинство дублей — в разных темах (например, «Скорость» и «Автомагистрали»), '
  'поэтому в одном билете встречаются редко. Ничего не удалено; столбец «оставить» — предложение.\n')
w('| класс | вопрос A | вопрос B | оставить | комментарий |\n|---|---|---|---|---|')
for o in dups:
    if o['class'] not in ('duplicate', 'near_duplicate'): continue
    a, b = o['pair']
    cls = 'дубль' if o['class'] == 'duplicate' else 'почти дубль'
    w(f"| {cls} | {a}: {cell(qs[a]['question'], 110)} | {b}: {cell(qs[b]['question'], 110)} | {o['keep']} | {cell(o['comment'], 160)} |")
w('')
w('## 10. Что сделано в этой ветке\n')
w(f'- {len(NEW_NR)} вопросов переведены в `needs_review` (`data/parts/*.json`, разрешение в `docs/KK_CONTENT_FIXES.md`).')
w('- znaki-109 добавлен в `data/signs/variants.json`: в нём, как и в raspolozhenie-058, показывается второй официальный рисунок 5.8.7 '
  '(с запретом грузовикам на полосе); `data/signs.json` пересобран, тест `SignTests` обновлён.')
w('- Остальные находки не исправлялись.')
(R / 'docs/BLIND_AUDIT.md').write_text('\n'.join(L) + '\n', encoding='utf-8')
print('ok', len(L))
