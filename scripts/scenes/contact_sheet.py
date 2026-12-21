"""Contact sheets for a person to check scenes by eye: one PNG per topic, 8-10 scenes each.

Each card shows the picture, the question, the options with the correct one marked, and scene_check.
Scenes for the sheets are drawn at random (fixed seed, so the choice can be repeated) from the verified scenes of
the given stage: at least 30% of them in total, and every topic gets at least one sheet.

    python scripts/scenes/contact_sheet.py --out docs/scenes_review --seed 20261221 ID [ID ...]
    python scripts/scenes/contact_sheet.py --out docs/scenes_review --figures ID [ID ...]

--figures: every given «Қай суретте…» question (numbered panels or figures), not a sample: the pictures with
their numbers, the question, the options in their fixed order with the correct one marked, the rule_ref with
the text of the definition from data/sources/pdd_text_kk.md, and what each picture shows and does not show.
Writes OUT/figures-<N>.png, 6 questions per sheet.

    python scripts/scenes/contact_sheet.py --out docs/scenes_review --stage stage-a ID [ID ...]

--stage NAME: every given question of a picture stage (any kind of picture), not a sample, in the same layout as
--figures, with the official text of every rule_ref and the review status of each picture
(scene_verified, or "needs_review"). Writes OUT/NAME-<N>.png, 6 questions per sheet.

Writes OUT/<topic>.png (through a temporary OUT/<topic>.html; needs Node with Playwright and Chromium) and
OUT/sample.json with the seed and the chosen ids. Not run in CI.
"""
from __future__ import annotations

import argparse
import base64
import html
import json
import math
import random
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
FONTS = ROOT / "app" / "src" / "PddTest.App" / "Assets" / "Fonts"
PER_SHEET = (8, 10)


def font_face(name: str, weight: int) -> str:
    data = base64.b64encode((FONTS / name).read_bytes()).decode()
    return f"@font-face{{font-family:'Noto Sans';font-weight:{weight};src:url(data:font/ttf;base64,{data})}}"


def card(q: dict, scene: dict, svg: str) -> str:
    img = base64.b64encode(svg.encode("utf-8")).decode()
    opts = "".join(
        f"<li class='{'ok' if i == q['correct'] else ''}'>{'✔ ' if i == q['correct'] else ''}{html.escape(o)}</li>"
        for i, o in enumerate(q["options"]))
    return (f"<div class='card'><div class='pic'><img src='data:image/svg+xml;base64,{img}'></div><div class='txt'>"
            f"<div class='id'>{q['id']}</div><div class='q'>{html.escape(q['question'])}</div><ol>{opts}</ol>"
            f"<div class='chk'><b>Сцена:</b> {html.escape(scene['scene_check'])}</div></div></div>")


def definition(ref: str, lines: list[str]) -> str:
    """The official text of one rule_ref (common.rule_text): a definition, a point, a sign or a marking."""
    sys.path.insert(0, str(ROOT / "scripts"))
    from common import rule_text
    text = rule_text(ref)
    return text if len(text) <= 1500 else text[:1500].rsplit(" ", 1)[0] + " …"


def figures_card(q: dict, pictures: list[tuple[str, str]], checks: list[tuple[str, str]], lines: list[str],
                 status: str = "") -> str:
    """pictures: (number or "", svg); checks: (number, what the picture shows and does not show)."""
    imgs = "".join(
        f"<figure><img src='data:image/svg+xml;base64,{base64.b64encode(svg.encode('utf-8')).decode()}'>"
        f"{f'<figcaption>{n}</figcaption>' if n else ''}</figure>" for n, svg in pictures)
    opts = "".join(
        f"<li class='{'ok' if i == q['correct'] else ''}'>{'✔ ' if i == q['correct'] else ''}{html.escape(o)}</li>"
        for i, o in enumerate(q["options"]))
    import re
    refs = "".join(f"<div class='def'><b>{html.escape(r)}</b> {html.escape(re.sub(r'^[0-9.]+\)? ?(- )?', '', definition(r, lines)))}</div>"
                   for r in (x.strip() for x in q["rule_ref"].split(";")))
    stat = f"<div class='st'>{html.escape(status)}</div>" if status else ""
    chk = "".join(f"<div><b>{n}:</b> {html.escape(t)}</div>" for n, t in checks)
    return (f"<div class='fcard'><div class='pics'>{imgs}</div><div class='txt'>"
            f"<div class='id'>{q['id']} · {q['topic']}</div><div class='q'>{html.escape(q['question'])}</div>"
            f"<ol>{opts}</ol><div class='ans'>Верный ответ: {html.escape(q['options'][q['correct']])}</div>{stat}{refs}"
            f"<div class='chk'>{chk}</div></div></div>")


def figures_page(title: str, cards: list[str]) -> str:
    css = (font_face("NotoSans-Regular.ttf", 400) + font_face("NotoSans-Bold.ttf", 700) +
           "body{margin:0;padding:16px;background:#E8E8E8;font-family:'Noto Sans';color:#1A1A1A;width:1880px}"
           "h1{font-size:22px;margin:0 0 12px}"
           ".fcard{background:#fff;border-radius:6px;padding:10px;display:flex;gap:14px;margin-bottom:14px}"
           ".pics{width:900px;display:flex;gap:8px;align-items:flex-start}"
           "figure{margin:0;flex:1;text-align:center}figure img{width:100%;max-height:420px;object-fit:contain;border:1px solid #CCC}"
           "figcaption{font-weight:700;font-size:18px}"
           ".txt{width:940px;font-size:14px;line-height:1.4}"
           ".id{font-weight:700;color:#555}.q{margin:4px 0 6px;font-weight:700;font-size:15px}"
           "ol{margin:0 0 6px;padding-left:22px}li.ok{color:#1B5E20;font-weight:700}"
           ".ans{font-weight:700;color:#1B5E20;margin-bottom:6px}"
           ".st{font-weight:700;margin-bottom:6px}.st.bad{color:#B71C1C}"
           ".def{background:#F3F6FA;border-left:3px solid #1E63D6;padding:4px 8px;margin:4px 0;font-size:13px}"
           ".chk{color:#333;font-size:12.5px;border-top:1px solid #DDD;padding-top:4px;margin-top:6px}")
    return (f"<!DOCTYPE html><html><head><meta charset='utf-8'><style>{css}</style></head><body>"
            f"<h1>{html.escape(title)}</h1>{''.join(cards)}</body></html>")


def figures_sheets(ids: list[str], questions: dict, out: Path) -> list[str]:
    lines = (ROOT / "data" / "sources" / "pdd_text_kk.md").read_text(encoding="utf-8").splitlines()
    cards = []
    for i in ids:
        q = questions[i]
        if q.get("figures"):
            pictures, checks = [], []
            for fg in q["figures"]:
                if fg["kind"] == "scene":
                    sc = json.loads((ROOT / "data" / "scenes" / f"{fg['ref']}.json").read_text(encoding="utf-8"))
                    pictures.append((fg["label"], (ROOT / "data" / "scenes" / "svg" / f"{fg['ref']}.svg").read_text(encoding="utf-8")))
                    checks.append((f"{fg['label']}-сурет", sc["scene_check"]))
                else:
                    sign = ROOT / "data" / "signs" / "svg" / f"{'m' if fg['kind'] == 'marking' else ''}{fg['ref']}.svg"
                    pictures.append((fg["label"], sign.read_text(encoding="utf-8")))
                    checks.append((f"{fg['label']}-сурет", f"{fg['kind']} {fg['ref']}"))
        else:
            sc = json.loads((ROOT / "data" / "scenes" / f"{i}.json").read_text(encoding="utf-8"))
            pictures = [("", (ROOT / "data" / "scenes" / "svg" / f"{i}.svg").read_text(encoding="utf-8"))]
            checks = [(f"{p['label']}-сурет", p["scene_check"]) for p in sc.get("panels", [])]
        cards.append(figures_card(q, pictures, checks, lines))
    names = []
    for k in range(0, len(cards), 6):
        name = f"figures-{k // 6 + 1}"
        (out / f"{name}.html").write_text(figures_page(f"«Қай суретте…» сұрақтары, {k + 1}–{min(k + 6, len(cards))} из {len(cards)}", cards[k:k + 6]), encoding="utf-8")
        names.append(name)
    return names


def stage_sheets(name: str, ids: list[str], questions: dict, out: Path) -> list[str]:
    """Every given question of a picture stage, any kind of picture, with its review status."""
    cards = []
    for i in ids:
        q = questions[i]
        refs = [fg["ref"] for fg in q.get("figures", []) if fg["kind"] == "scene"] or [i]
        scenes = {n: json.loads((ROOT / "data" / "scenes" / f"{n}.json").read_text(encoding="utf-8")) for n in refs}
        if q.get("figures"):
            pictures, checks = [], []
            for fg in q["figures"]:
                if fg["kind"] == "scene":
                    pictures.append((fg["label"], (ROOT / "data" / "scenes" / "svg" / f"{fg['ref']}.svg").read_text(encoding="utf-8")))
                    checks.append((f"{fg['label']}-сурет", scenes[fg["ref"]]["scene_check"]))
                else:
                    sign = ROOT / "data" / "signs" / "svg" / f"{'m' if fg['kind'] == 'marking' else ''}{fg['ref']}.svg"
                    pictures.append((fg["label"], sign.read_text(encoding="utf-8")))
                    checks.append((f"{fg['label']}-сурет", f"{fg['kind']} {fg['ref']}"))
        else:
            sc = scenes[i]
            pictures = [("", (ROOT / "data" / "scenes" / "svg" / f"{i}.svg").read_text(encoding="utf-8"))]
            checks = [(f"{p['label']}-сурет", p["scene_check"]) for p in sc.get("panels", [])] or [("Сцена", sc["scene_check"])]
        ok = q["status"] == "ok" and all(sc.get("scene_verified") for sc in scenes.values())
        status = ("Статус: ok, рисунок проверен" if ok else
                  f"Статус: {q['status']}, рисунок {'проверен' if all(sc.get('scene_verified') for sc in scenes.values()) else 'НЕ проверен (scene_verified: false)'}")
        cards.append(figures_card(q, pictures, checks, [], status).replace("<div class='st'>Статус: needs", "<div class='st bad'>Статус: needs"))
    names = []
    for k in range(0, len(cards), 6):
        sheet = f"{name}-{k // 6 + 1}"
        (out / f"{sheet}.html").write_text(figures_page(f"{name}: {k + 1}–{min(k + 6, len(cards))} из {len(cards)}", cards[k:k + 6]), encoding="utf-8")
        names.append(sheet)
    return names


def page(title: str, cards: list[str]) -> str:
    css = (font_face("NotoSans-Regular.ttf", 400) + font_face("NotoSans-Bold.ttf", 700) +
           "body{margin:0;padding:16px;background:#E8E8E8;font-family:'Noto Sans';color:#1A1A1A;width:1880px}"
           "h1{font-size:22px;margin:0 0 12px}"
           ".grid{display:grid;grid-template-columns:repeat(2,920px);gap:16px}"
           ".card{background:#fff;border-radius:6px;padding:10px;display:flex;gap:12px}"
           ".pic img{width:440px;height:275px;display:block;border:1px solid #CCC}"
           ".txt{width:440px;font-size:13px;line-height:1.35}"
           ".id{font-weight:700;color:#555}.q{margin:4px 0 6px;font-weight:700}"
           "ol{margin:0 0 6px;padding-left:20px}li.ok{color:#1B5E20;font-weight:700}"
           ".chk{color:#333;font-size:12px;border-top:1px solid #DDD;padding-top:4px}")
    return (f"<!DOCTYPE html><html><head><meta charset='utf-8'><style>{css}</style></head><body>"
            f"<h1>{html.escape(title)}</h1><div class='grid'>{''.join(cards)}</div></body></html>")


def choose(ids: list[str], seed: int) -> dict[str, list[str]]:
    by_topic: dict[str, list[str]] = {}
    for i in sorted(ids):
        by_topic.setdefault(i.rsplit("-", 1)[0], []).append(i)
    rng = random.Random(seed)
    out = {}
    for topic, items in sorted(by_topic.items()):
        # At least 30% of the topic and at least one full sheet (or the whole topic if it is smaller).
        n = min(len(items), max(PER_SHEET[0], math.ceil(0.3 * len(items))))
        out[topic] = sorted(rng.sample(items, n))
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--seed", type=int)
    ap.add_argument("--figures", action="store_true", help="all given «Қай суретте…» questions, with definitions")
    ap.add_argument("--stage", help="every given question of a picture stage, sheets OUT/STAGE-<N>.png")
    ap.add_argument("ids", nargs="+")
    a = ap.parse_args()
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    questions = {q["id"]: q for q in json.loads((ROOT / "data" / "questions.json").read_text(encoding="utf-8"))["questions"]}
    if a.stage:
        chosen, sheets = {}, stage_sheets(a.stage, a.ids, questions, out)
    elif a.figures:
        chosen, sheets = {}, figures_sheets(a.ids, questions, out)
    elif a.seed is None:
        ap.error("--seed is needed for a sample")
    else:
        chosen, sheets = choose(a.ids, a.seed), []
    for topic, ids in chosen.items():
        # More than 10 chosen scenes in one topic go to several sheets of the topic.
        parts = math.ceil(len(ids) / PER_SHEET[1])
        size = math.ceil(len(ids) / parts)
        for k in range(parts):
            part = ids[k * size:(k + 1) * size]
            name = topic if parts == 1 else f"{topic}-{k + 1}"
            cards = []
            for i in part:
                scene = json.loads((ROOT / "data" / "scenes" / f"{i}.json").read_text(encoding="utf-8"))
                svg = (ROOT / "data" / "scenes" / "svg" / f"{i}.svg").read_text(encoding="utf-8")
                cards.append(card(questions[i], scene, svg))
            (out / f"{name}.html").write_text(page(f"{name}: {len(part)} сцен(ы) для ручной проверки", cards), encoding="utf-8")
            sheets.append(name)
    if not a.figures and not a.stage:
        (out / "sample.json").write_text(json.dumps({"seed": a.seed, "total": len(a.ids), "chosen": chosen}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    js = ("const {chromium}=require('playwright');(async()=>{const b=await chromium.launch();"
          "for(const f of process.argv.slice(1)){const p=await b.newPage({viewport:{width:1912,height:400}});"
          "await p.goto('file://'+f+'.html');await p.screenshot({path:f+'.png',fullPage:true});await p.close();}"
          "await b.close();})();")
    r = subprocess.run(["node", "-e", js, *[str((out / s).resolve()) for s in sheets]])
    for name in sheets:   # the HTML embeds the fonts (about 800 KB each); only the PNG is kept
        if r.returncode == 0:
            (out / f"{name}.html").unlink()
    print(f"Sheets: {', '.join(sheets)}; chosen {sum(map(len, chosen.values())) if chosen else len(a.ids)} of {len(a.ids)}.")
    return r.returncode


if __name__ == "__main__":
    sys.exit(main())
