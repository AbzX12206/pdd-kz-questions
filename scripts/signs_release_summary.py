"""Writes the signs section of .github/release/notes.md (between the SIGNS markers) from data/signs.json.
Run after build_signs.py whenever data/signs/verification.json changes."""
import json
import re
from signs_common import ROOT, load_questions, load_signs, kinds_by_code, resolve_kind

NOTES = ROOT / ".github" / "release" / "notes.md"


def code_key(c):
    return [int(x) for x in c.split(".") if x.isdigit()]


def main():
    signs = load_signs()
    qs = [q for q in load_questions()]
    kinds = kinds_by_code(signs)
    rec = {(s["kind"], s["code"]): s for s in signs}
    used = set()
    for q in qs:
        for c in q.get("sign_codes") or []:
            k = resolve_kind(q, c, kinds)
            if k:
                used.add((k, c))
    verified = [s for s in signs if s.get("verified")]
    official = [s for s in verified if s.get("image_format") != "svg"]
    official_kinds = {s["kind"] for s in official}
    srt = lambda items: sorted(items, key=lambda u: (u[0], code_key(u[1])))
    no_drawing = srt(u for u in used if not rec[u].get("verified") and not rec[u].get("svg"))
    drawn_unverified = srt(u for u in used if rec[u].get("svg") and not rec[u].get("verified"))

    # Signs of the catalogue whose picture is doubtful or missing (not only the codes used by questions).
    signs_no_picture = [x["code"] for x in sorted(signs, key=lambda x: code_key(x["code"])) if x["kind"] == "sign" and not x.get("verified")]
    index = json.loads((ROOT / "data" / "signs" / "official" / "index.json").read_text(encoding="utf-8"))
    doubtful_blocks = list(index.get("doubtful") or {})

    def fmt(items, kind):
        return ", ".join(c for k, c in items if k == kind) or "—"

    n_signs = sum(1 for s in signs if s["kind"] == "sign")
    n_mark = len(signs) - n_signs
    nv = len(verified)
    nvq = sum(1 for u in used if rec[u].get("verified"))
    no = len(official)
    src = (official[0]["source"] if official else "")
    if nv:
        kk_state = (f"Олар қолданбада суретімен көрсетіледі, «Белгіні тап» жаттығуына қатысады және сұрақ жанында "
                    f"автоматты түрде шығады (сұрақтардағы кодтардың {nvq}-і).")
        ru_state = (f"Только они показываются в приложении с рисунком, участвуют в «Белгіні тап» и появляются рядом с вопросом "
                    f"(из кодов, встречающихся в вопросах, — {nvq}).")
    else:
        kk_state = "Сондықтан бұл нұсқада суреттер қолданбада әлі көрсетілмейді және «Белгіні тап» тапсырмалары жоқ."
        ru_state = "Поэтому в этой версии рисунки в приложении ещё не показываются, а в «Белгіні тап» нет заданий."
    kk_doubt = (f" Суреті күмәнді болғандықтан көрсетілмейтін белгілер ({len(signs_no_picture)}): {', '.join(signs_no_picture)}."
                if signs_no_picture else "")
    kk = f"""**Белгілер:** «Белгілер» анықтамалығы ({n_signs} белгі, {n_mark} таңба; атаулары мен сипаттамалары ресми мәтіннен) және
«Белгіні тап» жаттығуы. Ресми суретпен салыстырылған (`verified`) белгілер: **{nv}** (оның ішінде ПДД-ның ресми
қосымшасынан алынған суреттер: {no}; қалғаны — ресми суретпен салыстырылған сызба таңбалар). {kk_state}{kk_doubt}"""
    ru = f"""**Знаки:** справочник «Белгілер» ({n_signs} знаков, {n_mark} элементов разметки; названия и описания дословно из
официального текста) и режим «Белгіні тап». Сверено с официальным изображением (`verified: true`): **{nv}**. Рисунков, взятых
без изменений из официального приложения к ПДД РК ({src.split("редакция ")[-1] if src else "—"}, источник — adilet.zan.kz): {no}; остальные {nv - no} —
нарисованная разметка, сверенная с официальным рисунком. {ru_state}

Что осталось без картинки (коды из вопросов базы, {len(used)} всего, без картинки — {len(used) - nvq}):
- нарисованы кодом, но ещё не сверены: знаки {fmt(drawn_unverified, 'sign')}; разметка {fmt(drawn_unverified, 'marking')};
- нет ни официального рисунка с однозначным кодом, ни нарисованного: знаки {fmt(no_drawing, 'sign')}; разметка {fmt(no_drawing, 'marking')}
  (в приложении 2 к ПДД у разметки нет отдельных рисунков по кодам; сомнительные сопоставления знаков не помечены verified).

Знаки справочника без проверенного рисунка (всего {len(signs_no_picture)}): {", ".join(signs_no_picture) or "—"}. Причина — сомнительное
сопоставление в официальном рисунке 2: в блоках {"; ".join(doubtful_blocks) or "—"} картинок больше, чем подписей, и ни
казахская, ни русская версия PDF не говорит однозначно, какая картинка чья. Они ждут решения и показываются без рисунка.

Подробно: `docs/SIGNS_OFFICIAL.md`, `docs/SIGNS_INVENTORY.md`."""
    text = NOTES.read_text(encoding="utf-8")
    text = re.sub(r"<!-- SIGNS-KK -->.*?<!-- /SIGNS-KK -->", lambda m: "<!-- SIGNS-KK -->\n" + kk + "\n<!-- /SIGNS-KK -->", text, flags=re.S)
    text = re.sub(r"<!-- SIGNS-RU -->.*?<!-- /SIGNS-RU -->", lambda m: "<!-- SIGNS-RU -->\n" + ru + "\n<!-- /SIGNS-RU -->", text, flags=re.S)
    NOTES.write_text(text, encoding="utf-8")
    print(f"verified {len(verified)}, used {len(used)}, drawn unverified {len(drawn_unverified)}, not drawn {len(no_drawing)}")


if __name__ == "__main__":
    main()
