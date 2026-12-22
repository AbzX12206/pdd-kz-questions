"""Official sign images from Appendix 1 of the Rules (2-сурет «Жол белгілері» / Рис. 2 «Дорожные знаки»).

Usage: python scripts/extract_official_signs.py <Kazakh PDF> <Russian PDF>
(both printed from adilet.zan.kz, V2300033003; the PDFs are not kept in the repository: data/sources/official/)

What it does:
- both PDFs draw each table as all its text (codes and names) followed by all its pictures in the same order;
  the «Әділет» watermark is a separate image and is skipped;
- Kazakh PDF: pictures are matched to the codes of the Kazakh text independently (one picture per code label in order;
  blocks where the labels do not give one picture per code are listed in KK_BLOCKS);
- Russian PDF: matched as before (text order plus MANUAL, checked by eye);
- the two matchings are compared code by code (same position in the picture sequence and the same code). A code
  gets a picture only if both matchings agree; anything else goes to `doubtful` and gets no picture;
- the picture is written from the Kazakh PDF (the app is Kazakh): JPEG stream exactly as stored, no re-encoding.
  334 of the 337 pictures are byte-identical in both files; the differences are listed in the report;
- writes data/signs/official/<code>.jpg, data/signs/official/index.json and docs/SIGNS_OFFICIAL.md.

The indices are tied to the files downloaded on 2026-12-20 (KK 169 pages, RU 174 pages, edition 03.11.2026 № 832).
For any other file the structure checks fail: look at the contact sheets again and extend the tables below.
"""
from __future__ import annotations

import hashlib
import json
import re
import sys
from pathlib import Path

import pypdf

sys.path.insert(0, str(Path(__file__).resolve().parent))
from signs_common import DATA, ROOT, SIGNS_DIR, load_questions, load_signs, kinds_by_code, resolve_kind  # noqa: E402

OUT = SIGNS_DIR / "official"
REPORT = ROOT / "docs" / "SIGNS_OFFICIAL.md"
EDITION = "03.11.2026"
SOURCE = (f"Официальное приложение 1 к ПДД РК (2-сурет «Жол белгілері», казахская версия; сверено с русской), "
          f"редакция {EDITION}")
KK_PAGES, KK_WATERMARK, KK_TOTAL = (62, 144), (932, 740), 169
FIRST_PAGE, LAST_PAGE = 65, 158
EXPECTED_GROUPS = [4, 6, 253, 74]  # pictures per table: 1.1-1.3.2, 1.4.x, 1.5-6.20, 7.x
WATERMARK = (905, 721)

TOKEN = re.compile(r"(?<![\d.])(\d{1,2}(?:\.\d{1,2}){1,2}[а-я]?)\*?(?!\d)")
LEADING = re.compile(r"^((?:\d{1,2}(?:\.\d{1,2}){1,2}[а-я]?\*?\.?\s*)+)")

# Joined table 1.5-6.20: picture index -> code, checked by eye against the names (pictures 0-122 follow the text order).
MANUAL = {
    145: "5.9", 146: "5.9.1", 147: "5.9.2", 148: "5.9.3", 149: "5.9.4", 150: "5.10.1", 151: "5.10.2", 152: "5.10.3",
    153: "5.10.4", 154: "5.10.5", 155: "5.10.7", 156: "5.10.8", 157: "5.10.9", 158: "5.11.1", 159: "5.11.2", 160: "5.12",
    161: "5.13", 162: "5.14", 163: "5.15", 164: "5.16.1", 165: "5.16.2", 166: "5.16.3", 167: "5.17.1", 168: "5.17.2",
    169: "5.17.3", 170: "5.17.4", 171: "5.18.1", 172: "5.18.2", 173: "5.19.1", 174: "5.19.2", 175: "5.19.3", 182: "5.20.3",
    187: "5.22", 188: "5.23", 189: "5.22а", 190: "5.23а", 191: "5.24", 192: "5.25", 195: "5.27", 196: "5.28",
    202: "5.30.1", 203: "5.30.2", 204: "5.30.3", 205: "5.30.4", 206: "5.30.5", 207: "5.31", 208: "5.32.1", 209: "5.32.2",
    210: "5.32.3", 211: "5.33", 212: "5.34.1", 213: "5.34.2", 214: "5.35", 215: "5.36", 216: "5.37", 217: "5.38",
    218: "5.39", 219: "5.40", 220: "5.41", 221: "5.42", 222: "5.43", 223: "5.44", 224: "5.45", 225: "5.46", 226: "5.47",
    227: "5.48", 228: "5.49", 229: "5.50", 230: "5.51", 231: "6.1", 232: "6.2", 233: "6.3", 234: "6.3а", 235: "6.3б",
    236: "6.4", 237: "6.5", 238: "6.6", 239: "6.7", 240: "6.8", 241: "6.9", 242: "6.10", 243: "6.11", 244: "6.12",
    245: "6.13", 246: "6.14", 247: "6.15", 248: "6.16", 249: "6.17", 250: "6.18", 251: "6.19", 252: "6.20",
}
DOUBTFUL = {
    "5.8.2": ("две картинки на код; подписи «5.8.2 / 5.8.2 5.8.2а» не привязаны к картинкам однозначно", [123, 124]),
    "5.8.2а": ("порядок подписей «5.8.2 / 5.8.2 5.8.2а» неоднозначен (в signs.json кода нет)", [125]),
    "5.8.3 … 5.8.9": ("19 картинок на 15 кодов (5.8.3–5.8.9 с буквенными вариантами), порядок не совпадает с подписями",
                      list(range(126, 145))),
    "5.20.1": ("четыре картинки на код (варианты предварительного указателя)", [176, 177, 178, 179]),
    "5.20.2": ("две картинки на код (синий и зелёный варианты)", [180, 181]),
    "5.21.1, 5.21.2": ("4 картинки на 2 кода", [183, 184, 185, 186]),
    "5.26": ("две картинки на код", [193, 194]),
    "5.29.1, 5.29.2": ("5 картинок на 2 кода (номера маршрутов разных видов)", [197, 198, 199, 200, 201]),
}
# Kazakh PDF, whole figure (1.1-6.20 and 7.x are two tables): picture index -> how it is matched.
# Outside these ranges every code label of the Kazakh text gets the next picture.
# (first, last, codes, rule): codes listed get pictures first..last; rule says why that is unambiguous, or None = doubtful.
# A second official picture of the same code: code -> [(picture number, id, what is different)]. Saved as <code>-<n>.jpg;
# data/signs/variants.json says which questions show it instead of the main one.
VARIANTS = {"5.8.7": [(151, "truck_ban", "на одной полосе изображён знак, запрещающий движение грузовых автомобилей")]}
BY_ORDER = "вывод из порядка картинок, а не прямая подпись в PDF"
# Signs whose picture the owner confirmed (docs/SIGNS_5_8_PROPOSAL.md).
CONFIRMED = {c: ("подтверждено владельцем 22.12.2026 по выводу из порядка картинок, а не по прямой подписи в PDF; "
                 "позже совпало с подписью на веб-странице adilet.zan.kz, см. docs/SIGNS_5_8_PROPOSAL.md")
             for c in ("5.8.3", "5.8.4", "5.8.5", "5.8.6", "5.8.7", "5.8.8")}
KK_BLOCKS = [
    (133, 133, ["5.8.2"], "первая картинка после 5.8.1; первая подпись после 5.8.1 в обоих файлах — 5.8.2"),
    (134, 137, ["5.8.2а"], None),
    (138, 139, ["5.8.3"], BY_ORDER + "; две картинки, взята первая (вторая — с числом 40)"),
    (140, 140, ["5.8.3а"], BY_ORDER),
    (141, 141, ["5.8.4"], BY_ORDER),
    (142, 142, ["5.8.4а"], BY_ORDER),
    (143, 143, ["5.8.5"], BY_ORDER),
    (144, 144, ["5.8.6"], BY_ORDER),
    (145, 145, ["5.8.6а"], BY_ORDER),
    (146, 146, ["5.8.6б"], BY_ORDER),
    (147, 147, ["5.8.6в"], BY_ORDER),
    (148, 148, ["5.8.6г"], BY_ORDER),
    (149, 149, ["5.8.6д"], BY_ORDER),
    (150, 151, ["5.8.7"], BY_ORDER + "; две картинки, взята первая (вторая — с запретом грузовикам на полосе)"),
    (152, 152, ["5.8.8"], BY_ORDER),
    (153, 153, ["5.8.8а"], BY_ORDER),
    (154, 154, ["5.8.9"], "последняя картинка перед 5.9; последняя подпись блока в обоих файлах — 5.8.9"),
    (186, 189, ["5.20.1"], "в обоих файлах каждая из 4 картинок подписана 5.20.1*; взята первая"),
    (190, 191, ["5.20.2"], "между последней 5.20.1 и 5.20.3 одна подпись 5.20.2* на 2 картинки; взята первая"),
    (193, 193, ["5.21.1"], "первая картинка после 5.20.3; первая подпись — 5.21.1* в обоих файлах"),
    (194, 196, ["5.21.1", "5.21.2"], None),
    (203, 204, ["5.26"], "между 5.25 и 5.27 одна подпись 5.26* на 2 картинки; взята первая"),
    (206, 211, ["5.28", "5.29.1", "5.29.2"], None),
]
KK_DOUBT_REASONS = {
    134: "4 картинки на 2 подписи (5.8.2, 5.8.2а) после первой картинки 5.8.2: по подписям PDF не разделяются",
    194: "3 картинки на 2 подписи (5.21.1, 5.21.2); первая картинка блока (5.21.1) определена по порядку, остальные — нет",
    206: "6 картинок на 3 подписи (5.28, 5.29.1, 5.29.2): «1205» и «65» оба похожи на километровый знак; 5.28 раньше "
         "был сопоставлен по виду, теперь снят до решения",
}
SECTION7_KK = 263  # pictures of the first table (1.1-6.20) in the Kazakh PDF

# Code in the figure differs from the code in the Kazakh text: not matched automatically.
RENAMED = {"3.17.1": "3.17"}
RENAMED_RULE = ("в рисунке (оба файла) код 3.17.1 «Кеден» / «Таможня», в казахском тексте — 3.17 «Кеден»; название и "
                "место (между 3.16 и 3.17.2) совпадают в обоих файлах")
KK_CODE = re.compile(r"^(\d{1,2}(?:\.\d{1,2}){1,2}[а-яәі]?)\*?\.?$")


def scan(reader, first=FIRST_PAGE, last=LAST_PAGE, watermark=WATERMARK, total=174):
    events = []
    for pi in range(first - 1, last):
        page = reader.pages[pi]
        xo = dict(page["/Resources"].get("/XObject", {}))

        def before(op, args, cm, tm, page_no=pi + 1, xo=xo):
            if op == b"Do":
                ref = xo[args[0]]
                o = ref.get_object()
                if o.get("/Subtype") == "/Image" and (o["/Width"], o["/Height"]) != watermark:
                    events.append(("img", page_no, ref.idnum))

        def text(t, cm, tm, fd, fs, page_no=pi + 1):
            t = t.strip()
            if t and not re.match(rf"^\d+ / {total}$", t):
                events.append(("txt", page_no, t))

        page.extract_text(visitor_operand_before=before, visitor_text=text)
    return events


def tables(events):
    """Runs of text followed by runs of pictures."""
    out, cur, mode = [], None, "txt"
    for kind, page, val in events:
        if kind == "img":
            if cur is None:
                cur = {"texts": [], "imgs": []}
                out.append(cur)
            cur["imgs"].append((page, val))
            mode = "img"
        else:
            if mode == "img" or cur is None:
                cur = {"texts": [], "imgs": []}
                out.append(cur)
                mode = "txt"
            cur["texts"].append(val)
    return [t for t in out if t["imgs"]]


def codes_of(texts, after=None):
    out, on = [], after is None
    for t in texts:
        if not on:
            on = after in t
            continue
        m = LEADING.match(t)
        if m:
            out += TOKEN.findall(m.group(1))
    return out


def ru_mapping(reader):
    """code -> position in the whole picture sequence (Russian PDF), as matched in version 0.2.1."""
    if len(reader.pages) != 174:
        sys.exit(f"Unexpected Russian PDF: {len(reader.pages)} pages, this script was checked on the 174-page print")
    tbl = tables(scan(reader))
    tbl = [tbl[0], tbl[1], {"texts": tbl[2]["texts"] + tbl[3]["texts"], "imgs": tbl[2]["imgs"] + tbl[3]["imgs"]}, tbl[4]]
    sizes = [len(t["imgs"]) for t in tbl]
    if sizes != EXPECTED_GROUPS:
        sys.exit(f"Unexpected structure {sizes}, expected {EXPECTED_GROUPS}: look at the pictures again")
    off = [0, 4, 10, 263]
    mapping = {}
    for code, k in zip(codes_of(tbl[0]["texts"], after="ДОРОЖНЫЕ ЗНАКИ"), range(len(tbl[0]["imgs"]))):
        mapping[code] = k
    for ti in (1, 3):
        codes = codes_of(tbl[ti]["texts"])
        assert len(codes) == len(tbl[ti]["imgs"]), (codes, len(tbl[ti]["imgs"]))
        mapping.update({c: off[ti] + k for k, c in enumerate(codes)})
    codes = codes_of(tbl[2]["texts"])
    assert codes[122] == "5.8.1" and len(codes) >= 123
    for i in range(123):
        mapping[codes[i]] = off[2] + i
    for i, code in MANUAL.items():
        mapping[code] = off[2] + i
    imgs = [im for t in tbl for im in t["imgs"]]
    return mapping, imgs


def kk_mapping(reader):
    """code -> position in the whole picture sequence (Kazakh PDF), from the Kazakh labels only."""
    if len(reader.pages) != KK_TOTAL:
        sys.exit(f"Unexpected Kazakh PDF: {len(reader.pages)} pages, this script was checked on the {KK_TOTAL}-page print")
    events = scan(reader, *KK_PAGES, watermark=KK_WATERMARK, total=KK_TOTAL)
    imgs = [(p, v) for kind, p, v in events if kind == "img"]
    texts = [v for kind, p, v in events if kind == "txt"]
    start = next(i for i, t in enumerate(texts) if "2-сурет. ЖОЛ БЕЛГІЛЕРІ" in t)
    labels = []
    for t in texts[start:]:
        parts = t.split()
        if parts and all(KK_CODE.match(x) for x in parts):
            labels += [KK_CODE.match(x).group(1) for x in parts]
    if len(imgs) != 337 or labels.index("7.1.1") != 252:
        sys.exit(f"Unexpected Kazakh structure: {len(imgs)} pictures, 7.1.1 at label {labels.index('7.1.1')}")
    blocks = {i: b for b in KK_BLOCKS for i in range(b[0], b[1] + 1)}
    block_codes = {c for b in KK_BLOCKS for c in b[2]}
    rest = [c for c in labels if c not in block_codes]
    mapping, doubt, rules, li = {}, {}, {}, 0
    for i in range(len(imgs)):
        b = blocks.get(i)
        if b is None:
            mapping[rest[li]] = i
            li += 1
        elif b[3] and i == b[0]:
            mapping[b[2][0]] = i
            rules[b[2][0]] = b[3]
        elif not b[3]:
            doubt.setdefault(b[0], set()).add(i)
    if li != len(rest):
        sys.exit(f"Kazakh labels left over: {rest[li:]}")
    return mapping, imgs, doubt, rules


def main(kk_pdf: Path, ru_pdf: Path):
    kk, ru = pypdf.PdfReader(str(kk_pdf)), pypdf.PdfReader(str(ru_pdf))
    kk_map, kk_imgs, kk_doubt, rules = kk_mapping(kk)
    ru_map, ru_imgs = ru_mapping(ru)
    sha = lambda r, ref: hashlib.sha256(r.get_object(ref)._data).hexdigest()  # noqa: E731
    kk_sha = [sha(kk, ref) for _, ref in kk_imgs]
    ru_sha = [sha(ru, ref) for _, ref in ru_imgs]
    if len(kk_sha) != len(ru_sha):
        sys.exit("Different number of pictures in the two files")
    differs = [i for i in range(len(kk_sha)) if kk_sha[i] != ru_sha[i]]

    signs = load_signs()
    sign_codes = {s["code"] for s in signs if s["kind"] == "sign"}
    for fig, kz in RENAMED.items():
        if fig in kk_map:
            kk_map[kz] = kk_map.pop(fig)
            rules[kz] = RENAMED_RULE
        if fig in ru_map:
            ru_map[kz] = ru_map.pop(fig)

    doubt, conflicts = {}, []
    for start, idx in kk_doubt.items():
        b = next(b for b in KK_BLOCKS if b[0] == start)
        doubt[", ".join(c for c in b[2] if c not in kk_map)] = {"reason": KK_DOUBT_REASONS[start],
                                  "pdf_pages_kk": sorted({kk_imgs[i][0] for i in idx}),
                                  "pdf_pages_ru": sorted({ru_imgs[i][0] for i in idx})}
    agreed = {}
    for code in sorted(set(kk_map) | set(ru_map)):
        k, r = kk_map.get(code), ru_map.get(code)
        if k is not None and r is not None and k == r:
            agreed[code] = k
        elif k is not None and r is None and code in rules:
            agreed[code] = k  # closed by the Kazakh labels; the Russian file has the same picture at the same place
        elif code in sign_codes or k is not None or r is not None:
            if any(code in d for d in doubt):
                continue
            conflicts.append((code, f"казахский файл: {k if k is None else 'картинка ' + str(k)}, "
                                    f"русский: {r if r is None else 'картинка ' + str(r)}"))
    for code, why in conflicts:
        doubt[code] = {"reason": "сопоставления по двум файлам расходятся: " + why, "pdf_pages_kk": [], "pdf_pages_ru": []}

    OUT.mkdir(parents=True, exist_ok=True)
    for f in OUT.glob("*.jpg"):
        f.unlink()
    index, extra = {}, []
    for code, i in sorted(agreed.items(), key=lambda x: x[1]):
        if code not in sign_codes:
            extra.append((code, kk_imgs[i][0]))
            continue
        o = kk.get_object(kk_imgs[i][1])
        raw = o._data
        if o.get("/Filter") != "/DCTDecode" or not raw.startswith(b"\xff\xd8"):
            sys.exit(f"{code}: not a JPEG stream")
        (OUT / f"{code}.jpg").write_bytes(raw)
        e = {"file": f"signs/official/{code}.jpg", "format": "jpeg", "width": int(o["/Width"]),
             "height": int(o["/Height"]), "group": "sign-" + code.split(".")[0], "position": i,
             "pdf_page": kk_imgs[i][0], "pdf_page_ru": ru_imgs[i][0], "kk_code": code, "ru_code": code,
             "same_as_ru": kk_sha[i] == ru_sha[i], "sha256": hashlib.sha256(raw).hexdigest()}
        if code in rules:
            e["rule"] = rules[code]
        if code in CONFIRMED:
            e["confirmed"] = CONFIRMED[code]
        for n, (pos, vid, what) in enumerate(VARIANTS.get(code, []), start=2):
            if not any(b[0] <= pos <= b[1] and b[2] == [code] for b in KK_BLOCKS):
                sys.exit(f"{code}: picture {pos} is not in the block of this code")
            vo = kk.get_object(kk_imgs[pos][1])
            vraw = vo._data
            if vo.get("/Filter") != "/DCTDecode" or not vraw.startswith(b"\xff\xd8"):
                sys.exit(f"{code}, variant {vid}: not a JPEG stream")
            (OUT / f"{code}-{n}.jpg").write_bytes(vraw)
            e.setdefault("variants", []).append({
                "id": vid, "file": f"signs/official/{code}-{n}.jpg", "format": "jpeg", "width": int(vo["/Width"]),
                "height": int(vo["/Height"]), "position": pos, "pdf_page": kk_imgs[pos][0], "pdf_page_ru": ru_imgs[pos][0],
                "same_as_ru": kk_sha[pos] == ru_sha[pos], "what": what, "sha256": hashlib.sha256(vraw).hexdigest()})
        index[code] = e
    files = [x["sha256"] for e in index.values() for x in [e, *e.get("variants", [])]]
    if len(files) != len(set(files)):
        sys.exit("Two codes got the same picture")
    (OUT / "index.json").write_text(json.dumps({
        "source": SOURCE,
        "files": {
            "kk": f"PDF с adilet.zan.kz (V2300033003, казахский текст), {KK_TOTAL} стр., сохранён 2026-12-20; в репозиторий не входит",
            "ru": "PDF с adilet.zan.kz (V2300033003, русский текст), 174 стр., сохранён 2026-12-20; в репозиторий не входит",
        },
        "edition": EDITION,
        "note": ("JPEG-потоки из казахского PDF сохранены побайтно. Код назначен, только если сопоставления по казахскому и "
                 "русскому файлам совпадают. position — номер картинки в рисунке 2 (одинаков в обоих файлах)."),
        "images": index,
        "doubtful": doubt,
        "not_in_signs_json": [c for c, _ in extra],
        "differs_from_ru": [{"position": i, "code": next((c for c, k in agreed.items() if k == i), None),
                             "pdf_page": kk_imgs[i][0]} for i in differs],
    }, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    write_report(signs, index, doubt, extra, differs, conflicts)
    print(f"official pictures: {len(index)}, doubtful: {list(doubt)}, conflicts: {conflicts}, "
          f"differ from RU: {differs}, not in signs.json: {[c for c, _ in extra]}")


def write_report(signs, index, doubt, extra, differs, conflicts):
    qs = load_questions()
    kinds = kinds_by_code(signs)
    used = set()
    for q in qs:
        for c in q.get("sign_codes") or []:
            k = resolve_kind(q, c, kinds)
            if k:
                used.add((k, c))
    n_sign = sum(1 for s in signs if s["kind"] == "sign")
    n_mark = len(signs) - n_sign
    no_off = [s["code"] for s in signs if s["kind"] == "sign" and s["code"] not in index]
    used_sign = [c for (k, c) in used if k == "sign"]
    used_mark = [c for (k, c) in used if k == "marking"]
    by_pos = {e["position"]: c for c, e in index.items()}

    def key(c):
        return [int(x) for x in re.findall(r"\d+", c)]

    lines = [
        "# Официальные рисунки знаков: отчёт сопоставления",
        "",
        f"Источник: {SOURCE}. Файлы: PDF документа V2300033003 с adilet.zan.kz на казахском ({KK_TOTAL} стр.) и русском",
        "(174 стр.) языках, сохранены из браузера 20.12.2026. Сами файлы в репозиторий не входят (`data/sources/official/`",
        "в `.gitignore`). Скрипт: `scripts/extract_official_signs.py <казахский PDF> <русский PDF>`.",
        "",
        "## Итог",
        "",
        "| | Всего в signs.json | Официальный рисунок | Без официального рисунка |",
        "|---|---|---|---|",
        f"| Знаки (приложение 1) | {n_sign} | {len(index)} | {len(no_off)} |",
        f"| Разметка (приложение 2) | {n_mark} | 0 | {n_mark} |",
        "",
        f"Коды из вопросов базы: знаков {len(used_sign)}, из них с официальным рисунком "
        f"{sum(1 for c in used_sign if c in index)}; разметки {len(used_mark)}, с официальным рисунком 0.",
        "",
        "**Разметка.** В приложении 2 нет отдельного рисунка на каждый код: там общие схемы дороги с подписями кодов",
        "(казахский PDF — стр. 147, русский — стр. 145 и 149). Вырезать из них фрагменты по коду — это сопоставление без явного",
        "кода рядом, поэтому официальных рисунков разметки нет; используются нарисованные кодом SVG, сверенные человеком.",
        "",
        "## Как сопоставлялось",
        "",
        "- В обоих PDF каждая таблица рисунка 2 выводится так: сначала весь текст ячеек (коды и названия), затем все картинки",
        "  в том же порядке. Водяной знак «Әділет» — отдельное изображение поверх страницы, в рисунки не входит.",
        "- **Казахский файл** сопоставлен независимо: каждой подписи-коду казахского текста — следующая картинка. Блоки, где",
        "  подписей меньше, чем картинок, разобраны отдельно (таблица ниже) или оставлены сомнительными.",
        "- **Русский файл** — сопоставление версии 0.2.1 (порядок текста плюс ручная проверка по названиям).",
        "- Код получает рисунок, только если оба сопоставления дают одну и ту же картинку (номер в рисунке 2). Порядок картинок",
        "  в двух файлах одинаков: 337 картинок, из них 334 побайтно совпадают.",
        f"- Расхождений между двумя сопоставлениями: {len(conflicts)}"
        + ("." if not conflicts else ": " + "; ".join(f"{c} ({w})" for c, w in conflicts) + " — verified снят до решения."),
        "- Рисунок берётся из казахского файла (JPEG-поток побайтно, около 230×200 px).",
        "",
        "## Картинки, которые в двух файлах различаются",
        "",
        "| Номер в рисунке 2 | Код | Стр. KK | Чем отличается |",
        "|---|---|---|---|",
    ]
    notes = {62: "в русском файле под знаком напечатан код «2.6», в казахском — нет; изображение то же",
             136: "размер и рамка (вариант 5.8.2, блок сомнительный)",
             258: "в русском файле красное подчёркивание проверки орфографии под «МГц»/«MHz»; в казахском чисто"}
    for i in differs:
        lines.append(f"| {i} | {by_pos.get(i, '— (сомнительный блок)')} | {index[by_pos[i]]['pdf_page'] if i in by_pos else ''} | "
                     f"{notes.get(i, '')} |")
    lines += [
        "",
        "Надписи на остальных знаках и табличках (например, «ҚАУІПТІ ЖҮК / ОПАСНЫЙ ГРУЗ», «басқа», названия пунктов на 5.x)",
        "в обоих файлах одинаковые — это одни и те же картинки, двуязычные или казахские.",
        "",
        "## Закрыто в 0.3.0 по казахскому файлу (было сомнительным)",
        "",
        "| Код | Основание | Стр. KK / RU |",
        "|---|---|---|",
    ]
    for c, e in sorted(index.items(), key=lambda x: key(x[0])):
        if "rule" in e and "confirmed" not in e:
            lines.append(f"| {c} | {e['rule']} | {e['pdf_page']} / {e['pdf_page_ru']} |")
    lines += ["", "## Подтверждено владельцем (0.5.0-pre12)", "",
              "Подробно: [SIGNS_5_8_PROPOSAL.md](SIGNS_5_8_PROPOSAL.md).", "",
              "| Код | Основание | Подтверждение | Стр. KK / RU |", "|---|---|---|---|"]
    for c, e in sorted(index.items(), key=lambda x: key(x[0])):
        if "confirmed" in e:
            lines.append(f"| {c} | {e['rule']} | {e['confirmed']} | {e['pdf_page']} / {e['pdf_page_ru']} |")
    lines += ["", "## Второй рисунок того же кода", "",
              "Показывается только в вопросах из `data/signs/variants.json`; в справочнике и остальных вопросах — основной рисунок.", "",
              "| Код | Файл | Номер в рисунке 2 | Чем отличается | Стр. KK / RU |", "|---|---|---|---|---|"]
    for c, e in sorted(index.items(), key=lambda x: key(x[0])):
        for v in e.get("variants", []):
            lines.append(f"| {c} | {Path(v['file']).name} | {v['position']} | {v['what']} | {v['pdf_page']} / {v['pdf_page_ru']} |")
    lines += [
        "",
        "## Сомнительные сопоставления (рисунка нет, verified не ставится)",
        "",
        "| Коды | Причина | Стр. KK | Стр. RU |",
        "|---|---|---|---|",
    ]
    for k, v in doubt.items():
        lines.append(f"| {k} | {v['reason']} | {', '.join(map(str, v['pdf_pages_kk']))} | {', '.join(map(str, v['pdf_pages_ru']))} |")
    lines += ["", "## Официальные коды, которых нет в signs.json (не сохранены)", "",
              ", ".join(sorted((c for c, _ in extra), key=key)) or "—", "",
              "## Знаки без официального рисунка", "",
              ", ".join(sorted(no_off, key=key)) or "—", "",
              "Из них в вопросах базы: " + (", ".join(sorted((c for c in no_off if c in used_sign), key=key)) or "—"), ""]
    REPORT.write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(Path(sys.argv[1]), Path(sys.argv[2]))
