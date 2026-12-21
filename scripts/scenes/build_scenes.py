"""Check every data/scenes/<id>.json and write data/scenes/svg/<id>.svg and data/scenes/index.json.

  python scripts/scenes/build_scenes.py            # check and write
  python scripts/scenes/build_scenes.py --check    # check only; fail if a written file would change (CI)
  python scripts/scenes/build_scenes.py --hash ID  # print the verification hash of one scene (for the reviewer)

index.json lists every scene with its picture and whether it is verified; the app shows verified ones only.
A figure scene (<question>-<N>.json, "figure": "N") is listed with its id and figure number.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE.parent))
from render import render  # noqa: E402
from schema import check_scene, scene_hash  # noqa: E402

ROOT = HERE.parent.parent
SCENES = ROOT / "data" / "scenes"
SVG_DIR = SCENES / "svg"
INDEX = SCENES / "index.json"


def load_questions() -> dict:
    data = json.loads((ROOT / "data" / "questions.json").read_text(encoding="utf-8"))
    return {q["id"]: q for q in data["questions"]}


def build(check_only: bool) -> int:
    questions = load_questions()
    errors, outputs, index = [], {}, []
    files = sorted(SCENES.glob("*.json"))
    for fp in files:
        if fp.name == "index.json":
            continue
        try:
            scene = json.loads(fp.read_text(encoding="utf-8"))
        except json.JSONDecodeError as ex:
            errors.append(f"{fp.name}: {ex}")
            continue
        errs = check_scene(scene, fp.stem, questions)
        errors += [f"{fp.name}: {e}" for e in errs]
        if errs:
            continue
        svg_text = render(scene)
        outputs[SVG_DIR / f"{fp.stem}.svg"] = svg_text
        q = questions[scene["question"]]
        entry = {"question": scene["question"]}
        if scene.get("figure"):   # figure N of its question, shown next to the others, not as the question's scene
            entry.update({"id": fp.stem, "figure": scene["figure"]})
        entry.update({"svg": f"scenes/svg/{fp.stem}.svg", "verified": bool(scene.get("scene_verified")),
                      "needs_image": bool(q.get("needs_image"))})
        index.append(entry)
    index_text = json.dumps({"schema_version": 1, "scenes": index}, ensure_ascii=False, indent=1) + "\n"
    outputs[INDEX] = index_text
    expected = set(outputs)
    stale = [p for p in SVG_DIR.glob("*.svg") if p not in expected] if SVG_DIR.exists() else []
    changed = [p for p, text in outputs.items() if not p.exists() or p.read_text(encoding="utf-8") != text]
    for e in errors:
        print("ERROR:", e)
    if check_only:
        for p in changed:
            print("OUT OF DATE:", p.relative_to(ROOT))
        for p in stale:
            print("NO SCENE FOR:", p.relative_to(ROOT))
        bad = bool(errors or changed or stale)
    else:
        SVG_DIR.mkdir(parents=True, exist_ok=True)
        for p in changed:
            p.write_text(outputs[p], encoding="utf-8", newline="\n")
        for p in stale:
            p.unlink()
        bad = bool(errors)
    print(f"Scenes: {len(index)} (verified: {sum(1 for i in index if i['verified'])}). Errors: {len(errors)}. "
          f"{'Out of date' if check_only else 'Written'}: {len(changed) + len(stale)}.")
    return 1 if bad else 0


def main(argv):
    if len(argv) >= 2 and argv[0] == "--hash":
        name = argv[1]
        scene = json.loads((SCENES / f"{name}.json").read_text(encoding="utf-8"))
        print(scene_hash(scene, load_questions()[scene["question"]]))
        return 0
    return build("--check" in argv)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
