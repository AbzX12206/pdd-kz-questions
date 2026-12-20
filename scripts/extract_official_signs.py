"""Official sign images from Appendix 1 of the Rules (Рис. 2 «Дорожные знаки») in the PDF printed from adilet.zan.kz.

Usage: python scripts/extract_official_signs.py <path to the PDF>   (the PDF itself is not kept in the repository)

What it does:
- walks pages 65-158 in drawing order (pypdf), skipping the «НЦПС «Әділет»» watermark images;
- the PDF draws each table as all its text (codes and names) followed by all its pictures, in the same order:
  pictures are matched to codes by that order;
- where the number of pictures does not match the codes (letter variants, several pictures for one code) the match
  was checked by eye against the names; those ranges are written below as MANUAL and DOUBTFUL. Doubtful codes get
  no picture;
- writes each picture's JPEG stream exactly as stored in the PDF (no re-encoding) to data/signs/official/<code>.jpg
  for codes that have a record in data/signs.json, plus data/signs/official/index.json and docs/SIGNS_OFFICIAL.md.

The table indices are tied to the layout of the PDF downloaded on 2026-12-20 (174 pages, edition 03.11.2026 № 832).
For any other file the structure check fails: extend the script after looking at the contact sheets again.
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
SOURCE = f"Официальное приложение 1 к ПДД РК (рис. 2 «Дорожные знаки»), редакция {EDITION}"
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
# Code in the figure differs from the code in the Kazakh text: not matched automatically.
RENAMED = {"3.17.1": "3.17"}


def scan(reader):
    events = []
    for pi in range(FIRST_PAGE - 1, LAST_PAGE):
        page = reader.pages[pi]
        xo = dict(page["/Resources"].get("/XObject", {}))

        def before(op, args, cm, tm, page_no=pi + 1, xo=xo):
            if op == b"Do":
                ref = xo[args[0]]
                o = ref.get_object()
                if o.get("/Subtype") == "/Image" and (o["/Width"], o["/Height"]) != WATERMARK:
                    events.append(("img", page_no, ref.idnum))

        def text(t, cm, tm, fd, fs, page_no=pi + 1):
            t = t.strip()
            if t and not re.match(r"^\d+ / 174$", t):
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


def main(pdf: Path):
    reader = pypdf.PdfReader(str(pdf))
    if len(reader.pages) != 174:
        sys.exit(f"Unexpected PDF: {len(reader.pages)} pages, this script was checked on the 174-page print")
    tbl = tables(scan(reader))
    # tables 2 and 3 are one table split by the page flow: join them
    tbl = [tbl[0], tbl[1], {"texts": tbl[2]["texts"] + tbl[3]["texts"], "imgs": tbl[2]["imgs"] + tbl[3]["imgs"]}, tbl[4]]
    sizes = [len(t["imgs"]) for t in tbl]
    if sizes != EXPECTED_GROUPS:
        sys.exit(f"Unexpected structure {sizes}, expected {EXPECTED_GROUPS}: look at the pictures again")

    mapping: dict[str, tuple[int, int]] = {}
    for code, im in zip(codes_of(tbl[0]["texts"], after="ДОРОЖНЫЕ ЗНАКИ"), tbl[0]["imgs"]):
        mapping[code] = im
    for t in (tbl[1], tbl[3]):
        codes = codes_of(t["texts"])
        assert len(codes) == len(t["imgs"]), (codes, len(t["imgs"]))
        mapping.update(zip(codes, t["imgs"]))
    big = tbl[2]
    codes = codes_of(big["texts"])
    assert codes[122] == "5.8.1" and len(codes) >= 123
    for i in range(123):
        mapping[codes[i]] = big["imgs"][i]
    for i, code in MANUAL.items():
        mapping[code] = big["imgs"][i]
    covered = set(range(123)) | set(MANUAL) | {i for _, ix in DOUBTFUL.values() for i in ix}
    assert covered == set(range(len(big["imgs"]))), sorted(set(range(len(big["imgs"]))) - covered)

    signs = load_signs()
    sign_codes = {s["code"] for s in signs if s["kind"] == "sign"}
    OUT.mkdir(parents=True, exist_ok=True)
    for f in OUT.glob("*.jpg"):
        f.unlink()
    index, extra = {}, []
    for code, (page, ref) in sorted(mapping.items()):
        if code not in sign_codes:
            extra.append((code, page))
            continue
        o = reader.get_object(ref)
        raw = o._data
        if o.get("/Filter") != "/DCTDecode" or not raw.startswith(b"\xff\xd8"):
            sys.exit(f"{code}: not a JPEG stream")
        (OUT / f"{code}.jpg").write_bytes(raw)
        index[code] = {"file": f"signs/official/{code}.jpg", "format": "jpeg", "width": int(o["/Width"]),
                       "height": int(o["/Height"]), "pdf_page": page, "sha256": hashlib.sha256(raw).hexdigest()}
    doubt = {k: {"reason": r, "pdf_pages": sorted({big["imgs"][i][0] for i in ix})} for k, (r, ix) in DOUBTFUL.items()}
    for fig, kz in RENAMED.items():
        page = mapping[fig][0]
        doubt[kz] = {"reason": f"в рисунке код {fig}, в казахском тексте {kz}: сопоставление не подтверждено кодом",
                     "pdf_pages": [page]}
    (OUT / "index.json").write_text(json.dumps({
        "source": SOURCE,
        "file": "PDF, сохранённый из браузера с adilet.zan.kz (V2300033003, русский текст), 174 стр., 2026-12-20; в репозиторий не входит",
        "edition": EDITION,
        "note": "JPEG-потоки сохранены побайтно, как в официальном файле. Сомнительные сопоставления не включены.",
        "images": index,
        "doubtful": doubt,
        "not_in_signs_json": [c for c, _ in extra],
    }, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    write_report(signs, index, doubt, extra)
    print(f"official pictures: {len(index)}, doubtful: {len(doubt)}, not in signs.json: {[c for c, _ in extra]}")


def write_report(signs, index, doubt, extra):
    qs = load_questions()
    kinds = kinds_by_code(signs)
    used = {}
    for q in qs:
        for c in q.get("sign_codes") or []:
            k = resolve_kind(q, c, kinds)
            if k:
                used[(k, c)] = used.get((k, c), 0) + 1
    rec = {(s["kind"], s["code"]): s for s in signs}
    n_sign = sum(1 for s in signs if s["kind"] == "sign")
    n_mark = len(signs) - n_sign
    no_off = [s["code"] for s in signs if s["kind"] == "sign" and s["code"] not in index]
    used_sign = [c for (k, c) in used if k == "sign"]
    used_mark = [c for (k, c) in used if k == "marking"]

    def key(c):
        return [int(x) for x in re.findall(r"\d+", c)]

    lines = [
        "# Официальные рисунки знаков: отчёт сопоставления",
        "",
        f"Источник: {SOURCE}. Файл: PDF, сохранённый из браузера с adilet.zan.kz 20.12.2026 (русский текст, 174 стр.). Сам файл в",
        "репозиторий не входит (`data/sources/official/` в `.gitignore`). Скрипт: `scripts/extract_official_signs.py`.",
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
        "**Разметка.** В приложении 2 нет отдельного рисунка на каждый код: там две общие схемы дороги с подписями кодов",
        "(стр. 145 и 149 PDF). Вырезать из них фрагменты по коду — это сопоставление без явного кода рядом, поэтому",
        "официальных рисунков разметки нет; используются нарисованные кодом SVG, сверенные человеком (`verification.json`).",
        "",
        "## Как сопоставлялось",
        "",
        "- В PDF каждая таблица рисунка 2 выводится так: сначала весь текст ячеек (коды и названия), затем все картинки в том же",
        "  порядке. Картинки сопоставлены с кодами по порядку; где число картинок и кодов совпадает (1.1–5.8.1, 7.1.1–7.27),",
        "  сопоставление проверено ещё и глазами по названию.",
        "- Где число не совпадает (буквенные варианты, несколько картинок на код), каждая картинка проверена по названию;",
        "  неоднозначные случаи ниже — им рисунок не назначен и `verified` не ставится.",
        "- Картинки сохранены байт в байт, как JPEG-потоки в PDF (около 230×200 px, 96 dpi). Водяной знак «НЦПС «Әділет»»",
        "  в PDF — отдельное изображение поверх страницы; в сами рисунки он не входит.",
        "",
        "## Сомнительные сопоставления (не помечены verified)",
        "",
        "| Код | Причина | Стр. PDF |",
        "|---|---|---|",
    ]
    for k, v in doubt.items():
        lines.append(f"| {k} | {v['reason']} | {', '.join(map(str, v['pdf_pages']))} |")
    lines += ["", "## Официальные коды, которых нет в signs.json (не сохранены)", "",
              ", ".join(sorted((c for c, _ in extra), key=key)) or "—", "",
              "## Знаки без официального рисунка", "",
              ", ".join(sorted(no_off, key=key)) or "—", "",
              "Из них в вопросах базы: " + (", ".join(sorted((c for c in no_off if c in used_sign), key=key)) or "—"), ""]
    REPORT.write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(Path(sys.argv[1]))
