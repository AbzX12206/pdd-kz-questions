# Өзгерістер журналы / Changelog

## Unreleased

- Ресми белгі суреттері: ҚЖЖ 1-қосымшасынан (03.11.2026 редакциясы) 291 сурет өзгеріссіз алынды (`data/signs/official/`,
  `scripts/extract_official_signs.py`, есеп — `docs/SIGNS_OFFICIAL.md`). `signs.json` `schema_version: 3`: `image`,
  `image_format` өрістері, `svg` — қосалқы сурет. `verified: true` — 304 (291 ресми сурет, 13 таңба). Күмәнді 16 белгі
  `verified` емес. Таңбалардың ресми суреттері кодтар бойынша жоқ.
- Белгілерді салыстыру (2026-12-20): 54 сурет ресми суретпен сәйкес (`verified: true`), 8 сурет ескертулер бойынша
  түзетілді және қайта салыстыруды күтеді. `verification.json` тексерілген файлдың `svg_sha256` хэшін сақтайды.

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
