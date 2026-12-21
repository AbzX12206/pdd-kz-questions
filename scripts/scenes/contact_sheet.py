"""Contact sheets for a person to check scenes by eye: one PNG per topic, 8-10 scenes each.

Each card shows the picture, the question, the options with the correct one marked, and scene_check.
Scenes for the sheets are drawn at random (fixed seed, so the choice can be repeated) from the verified scenes of
the given stage: at least 30% of them in total, and every topic gets at least one sheet.

    python scripts/scenes/contact_sheet.py --out docs/scenes_review --seed 20261221 ID [ID ...]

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
    ap.add_argument("--seed", type=int, required=True)
    ap.add_argument("ids", nargs="+")
    a = ap.parse_args()
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    questions = {q["id"]: q for q in json.loads((ROOT / "data" / "questions.json").read_text(encoding="utf-8"))["questions"]}
    chosen = choose(a.ids, a.seed)
    sheets = []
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
    (out / "sample.json").write_text(json.dumps({"seed": a.seed, "total": len(a.ids), "chosen": chosen}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    js = ("const {chromium}=require('playwright');(async()=>{const b=await chromium.launch();"
          "for(const f of process.argv.slice(1)){const p=await b.newPage({viewport:{width:1912,height:400}});"
          "await p.goto('file://'+f+'.html');await p.screenshot({path:f+'.png',fullPage:true});await p.close();}"
          "await b.close();})();")
    r = subprocess.run(["node", "-e", js, *[str((out / s).resolve()) for s in sheets]])
    for name in sheets:   # the HTML embeds the fonts (about 800 KB each); only the PNG is kept
        if r.returncode == 0:
            (out / f"{name}.html").unlink()
    print(f"Sheets: {', '.join(sheets)}; chosen {sum(map(len, chosen.values()))} of {len(a.ids)}.")
    return r.returncode


if __name__ == "__main__":
    sys.exit(main())
