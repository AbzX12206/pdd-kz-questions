# Өзгерістер журналы / Changelog

## Unreleased

- `data/signs.json`: 307 жол белгісі (5.19.2, 5.19.3, 5.20.2 қосылды — `build_signs.py` код соңындағы нүктені танымайтын) және 35 жол таңбасы.
- `docs/SIGNS_INVENTORY.md`, `scripts/signs_inventory.py`: сұрақтардағы белгі кодтарының тізімдемесі.
- `data/signs.json` кеңейтілді (ескі өрістер сақталды, `schema_version: 2`): `group`, `group_name_kk`, `svg`, `source`,
  `verified`, `related_rule_ref`. Таңба атауы мәтінде жоқ болса — «<код> таңбасы» (`name_from_code: true`).
- `data/signs/svg/`: кодпен салынған 49 белгі және 13 таңба (`scripts/draw_signs.py`), бөгде суреттер жоқ.
- `scripts/validate_signs.py` және CI қадамы; `data/signs/no_record.txt`, `data/signs/verification.json`.
- `scripts/common.py`: «5.19.1. - 5.19.3.» сияқты нүктемен аяқталған кодтар дұрыс танылады.

## 0.1.0 — 2026-12-17

- Алғашқы нұсқа: 1357 түпнұсқа сұрақ (1349 `ok`, 8 `needs_review`), 22 тақырып.
- Дереккөз: ҚР ІІМ 2023 жылғы 30 маусымдағы № 534 бұйрығымен бекітілген Жол жүрісі қағидалары,
  ҚР ІІМ 03.11.2026 № 832 бұйрығымен енгізілген өзгерістерді қоса алғанда (`pdd_edition: 2026-11-03`).
- `data/signs.json`: 304 жол белгісі және 35 жол таңбасы ресми мәтіннен.
- `data/glossary_kk.json`: Қағидалардың 2-тармағындағы 72 ұғым.
- Скрипттер: `validate.py`, `stats.py`, `similarity.py`, `export_csv.py`, `build.py`, `build_signs.py`.
- Тәуелсіз екінші тексеру: 798 сұрақ (барлық нормалар мен сандар сұрақтары және қалғандарының 35%).
- Ана тілінде сөйлейтін адамның тексеруі әлі жасалмаған (`native_reviewed: false`).
