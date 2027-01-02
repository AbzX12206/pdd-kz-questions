"""Tests for scripts/check_kk_edit.py. Run: python -m unittest discover -s scripts/tests"""
from __future__ import annotations

import copy
import json
import sys
import unittest
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(SCRIPTS))
import check_kk_edit as ck  # noqa: E402
from common import load_config  # noqa: E402

CFG = load_config()
TERMS = ck.load_terms()
PINS = ck.load_pins(CFG)


def q(qid="obshchie-001", question="Елді мекенде жүргізуші қандай жылдамдықтан асырмауы тиіс?",
      options=None, explanation="56-тармаққа сәйкес елді мекендерде 60 км/сағ-тан аспайтын жылдамдыққа рұқсат етіледі.",
      correct=1):
    return {
        "id": qid, "topic": qid.split("-")[0], "qtype": "norm", "question": question,
        "options": options or ["50 км/сағ", "60 км/сағ", "70 км/сағ", "Барлығы дұрыс"],
        "correct": correct, "explanation": explanation, "rule_ref": "п. 56", "difficulty": 1, "sign_codes": [],
        "needs_image": False, "applies_to": ["all"], "lang": "kk", "origin": "original",
        "pdd_edition": "2026-11-03", "status": "ok", "native_reviewed": False,
    }


def doc(*questions):
    return {"schema_version": 1, "lang": "kk", "count": len(questions), "questions": list(questions)}


def run(old, new):
    errors, warnings, changed = ck.check(old, new, TERMS, PINS, 0.85)
    return errors, warnings, changed


class Unchanged(unittest.TestCase):
    def test_identical_files_pass(self):
        d = doc(q(), q("obshchie-002", question="Жол жиегімен жүруге бола ма?", options=["Иә", "Жоқ", "Тек күндіз"]))
        errors, warnings, changed = run(d, copy.deepcopy(d))
        self.assertEqual((errors, warnings, changed), ([], [], []))

    def test_real_base_against_itself(self):
        path = SCRIPTS.parent / "data" / "questions.json"
        d = json.loads(path.read_text(encoding="utf-8"))
        errors, _, changed = run(d, copy.deepcopy(d))
        self.assertEqual(errors, [])
        self.assertEqual(changed, [])


class WordingEdits(unittest.TestCase):
    def test_pure_rewording_passes(self):
        old = doc(q(question="Елді мекенде жүргізушінің жылдамдығы қандай мәннен аспауы тиіс болып табылады?"))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Елді мекенде жүргізуші қандай жылдамдықтан асырмауы тиіс?"
        errors, _, changed = run(old, new)
        self.assertEqual(errors, [])
        self.assertEqual(changed, ["obshchie-001"])

    def test_protected_field(self):
        old = doc(q())
        for field, value in [("correct", 0), ("rule_ref", "п. 57"), ("difficulty", 2), ("native_reviewed", True),
                             ("sign_codes", ["3.24"]), ("status", "needs_review")]:
            new = copy.deepcopy(old)
            new["questions"][0][field] = value
            errors, _, _ = run(old, new)
            self.assertTrue(any(f"protected field '{field}'" in e for e in errors), field)

    def test_ids_and_order(self):
        old = doc(q("obshchie-001"), q("obshchie-002", question="Басқа сұрақ: жол жиегі деген не?"))
        new = doc(old["questions"][1], old["questions"][0])
        errors, _, _ = run(old, new)
        self.assertTrue(any("order changed" in e for e in errors))

    def test_new_topic_appended_is_a_warning(self):
        old = doc(q("obshchie-001"))
        new = doc(q("obshchie-001"), q("pervaya_pomosch-001", question="Алғашқы көмек дегеніміз не?"))
        errors, warnings, changed = run(old, new)
        self.assertEqual(errors, [])
        self.assertEqual(changed, [])
        self.assertTrue(any("new topic" in w and "pervaya_pomosch (1 questions)" in w for w in warnings))

    def test_new_question_of_an_old_topic_is_a_warning(self):
        old = doc(q("obshchie-001"), q("perekrestki-001", question="Жол қиылысы деген не?"))
        new = doc(q("obshchie-001"), q("obshchie-002", question="Басқа сұрақ: жол жиегі деген не?"),
                  q("perekrestki-001", question="Жол қиылысы деген не?"))
        errors, warnings, changed = run(old, new)
        self.assertEqual(errors, [])
        self.assertEqual(changed, [])
        self.assertTrue(any("existing topics" in w and "obshchie (1 questions)" in w for w in warnings))

    def test_added_question_does_not_hide_a_removed_one(self):
        old = doc(q("obshchie-001"), q("obshchie-002", question="Басқа сұрақ: жол жиегі деген не?"))
        new = doc(q("obshchie-001"), q("obshchie-003", question="Үшінші сұрақ: тротуар деген не?"))
        errors, _, _ = run(old, new)
        self.assertTrue(any("order changed" in e for e in errors))

    def test_listed_removed_question_is_a_warning(self):
        old = doc(q("obshchie-001"), q("obshchie-002", question="Басқа сұрақ: жол жиегі деген не?"))
        new = doc(q("obshchie-001"))
        errors, warnings, changed = ck.check(old, new, TERMS, PINS, 0.85, removed={"obshchie-002"})
        self.assertEqual(errors, [])
        self.assertEqual(changed, [])
        self.assertTrue(any("1 questions removed" in w for w in warnings))

    def test_unlisted_removed_question_is_an_error(self):
        old = doc(q("obshchie-001"), q("obshchie-002", question="Басқа сұрақ: жол жиегі деген не?"))
        new = doc(q("obshchie-001"))
        errors, _, _ = ck.check(old, new, TERMS, PINS, 0.85, removed={"obshchie-003"})
        self.assertTrue(any("order changed" in e for e in errors))

    def test_option_count(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["options"].insert(0, "40 км/сағ")
        errors, _, _ = run(old, new)
        self.assertTrue(any("number of options" in e for e in errors))

    def test_options_swapped(self):
        old = doc(q(options=["Жылдамдықты азайтып, тоқтауға дайын болуы", "Дыбыстық сигнал беріп, жүрісін жалғастыруы",
                             "Жаяу жүргіншіні айналып өтуі"], explanation="Жүргізуші жылдамдықты азайтып, тоқтауға дайын болуы тиіс.",
                    correct=0))
        new = copy.deepcopy(old)
        o = new["questions"][0]["options"]
        o[0], o[1] = o[1], o[0]
        errors, _, _ = run(old, new)
        self.assertTrue(any("reordered" in e for e in errors), errors)

    def test_number_changed(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["explanation"] = "56-тармаққа сәйкес елді мекендерде 50 км/сағ-тан аспайтын жылдамдыққа рұқсат етіледі."
        errors, _, _ = run(old, new)
        self.assertTrue(any("explanation: numbers/units changed" in e for e in errors), errors)

    def test_unit_changed(self):
        old = doc(q(explanation="Көріну кемінде 150 м болса, белгі орнатылмайды."))
        new = copy.deepcopy(old)
        new["questions"][0]["explanation"] = "Көріну кемінде 150 км болса, белгі орнатылмайды."
        errors, _, _ = run(old, new)
        self.assertTrue(any("numbers/units changed" in e for e in errors), errors)

    def test_case_ending_on_unit_is_fine(self):
        old = doc(q(explanation="Жылдамдық 60 км/сағ-тан аспауы тиіс, ал массасы 3,5 тонна."))
        new = copy.deepcopy(old)
        new["questions"][0]["explanation"] = "Жылдамдық 60 км/сағ-тан аспауға тиіс, массасы 3,5 тоннадан аспайды."
        errors, _, _ = run(old, new)
        self.assertEqual([e for e in errors if "numbers" in e], [])

    def test_number_word_changed(self):
        old = doc(q(explanation="Кемінде үш жыл жүргізуші жұмыс өтілі бар адамдар жіберіледі."))
        new = copy.deepcopy(old)
        new["questions"][0]["explanation"] = "Кемінде екі жыл жүргізуші жұмыс өтілі бар адамдар жіберіледі."
        errors, _, _ = run(old, new)
        self.assertTrue(any("number words changed" in e for e in errors), errors)

    def test_digits_for_words_is_a_change(self):
        old = doc(q(explanation="Кемінде үш жыл жүргізуші жұмыс өтілі керек."))
        new = copy.deepcopy(old)
        new["questions"][0]["explanation"] = "Кемінде 3 жыл жүргізуші жұмыс өтілі керек."
        errors, _, _ = run(old, new)
        self.assertTrue(any("numbers/units" in e for e in errors) and any("number words" in e for e in errors))

    def test_word_ushin_is_not_a_number(self):
        self.assertEqual(ck.number_words("Жаяу жүргіншілер үшін оның жетіп жүзеге асыру"), {})

    def test_term_lost_with_case_endings(self):
        old = doc(q(question="Жүргізуші жолдың жүру бөлігінің шетіне қалай шығады?"))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Жүргізуші жолдың шетіне қалай шығады?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("жолдың жүру бөлігі" in e for e in errors), errors)
        # the same term in another case is still the term
        new["questions"][0]["question"] = "Жүргізуші жолдың жүру бөлігіне қалай шығады?"
        errors, _, _ = run(old, new)
        self.assertFalse(any("жолдың жүру бөлігі" in e for e in errors), errors)

    def test_stem_alternation(self):
        rx = [t for t in TERMS if t["stem"] == "жолақ"][0]["re"]
        self.assertTrue(rx.search("жүру жолағымен"))
        self.assertTrue(rx.search("жолақта"))
        self.assertFalse(rx.search("жолаушылар"))

    def test_stem_with_excluded_next_letter(self):
        rx = [t for t in TERMS if t["stem"] == "өтпе!к"][0]["re"]
        self.assertTrue(rx.search("Теміржол өтпесінде"))
        self.assertTrue(rx.search("өтпеде тұрып қалды"))
        self.assertFalse(rx.search("Ол жолды кесіп өтпек"))

    def test_regulated_vs_unregulated(self):
        old = doc(q(question="Реттелетін жол қиылысында кім бірінші өтеді?"))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Реттелмейтін жол қиылысында кім бірінші өтеді?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("реттелетін" in e for e in errors), errors)

    def test_forbidden_synonym(self):
        old = doc(q(question="Бағдаршам жұмыс істемейтін жол қиылысында тоқтап тұруға бола ма?", options=["Иә", "Жоқ", "Тек күндіз"], correct=0))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Бағдаршам (светофор) жұмыс істемейтін жол қиылысында тоқтап тұруға бола ма?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("«светофор»" in e for e in errors), errors)

    def test_pinned_option_changed(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["options"][3] = "Аталғандардың бәрі дұрыс"
        errors, _, _ = run(old, new)
        self.assertTrue(any("pinned option" in e for e in errors), errors)

    def test_option_becomes_pinned(self):
        old = doc(q(options=["50 км/сағ", "60 км/сағ", "70 км/сағ", "Тек 90 км/сағ"]))
        new = copy.deepcopy(old)
        new["questions"][0]["options"][3] = "Дұрыс жауап жоқ"
        errors, _, _ = run(old, new)
        self.assertTrue(any("became a pinned option" in e for e in errors), errors)

    def test_pins_follow_the_app(self):
        for text, pinned in [("Барлығы дұрыс", True), ("«Барлығы дұрыс»", True), ("Жоғарыда аталғандардың барлығына", True),
                             ("Ешқайсысы дұрыс емес.", True), ("Ешқайсысында қосылмайды", False), ("300 метрден кем", False)]:
            self.assertEqual(PINS.is_pinned(text), pinned, text)

    def test_question_growth(self):
        old = doc(q(question="Жүргізуші не істеуі тиіс?"))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Бұл жағдайда жүргізуші міндетті түрде не істеуі тиіс?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("question grew" in e for e in errors), errors)

    def test_near_duplicates(self):
        a = q("obshchie-001", question="Жүргізуші реттелмейтін жол қиылысында трамвайға жол бере ме?", options=["Иә", "Жоқ", "Кейде"], correct=0)
        b = q("obshchie-002", question="Жүргізуші реттелмейтін жол қиылысында велосипедшіге жол бере ме, ол сол жақта болса?", options=["Иә", "Жоқ", "Кейде"], correct=0)
        old = doc(a, b)
        new = copy.deepcopy(old)
        new["questions"][1]["question"] = "Жүргізуші реттелмейтін жол қиылысында трамвайға жол бере ме?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("near-duplicates" in e for e in errors), errors)

    def test_russian_words_warn(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Елді мекенде водитель қандай жылдамдықтан асырмауы тиіс?"
        errors, warnings, _ = run(old, new)
        self.assertTrue(any("Russian-looking" in w for w in warnings), warnings)

    def test_semantic_marker_warns(self):
        old = doc(q(question="Елді мекенде жүргізуші қандай жылдамдықтан асырмауы тиіс емес?"))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Елді мекенде жүргізуші қандай жылдамдықтан асырмауы тиіс?"
        _, warnings, _ = run(old, new)
        self.assertTrue(any("«емес…»" in w for w in warnings), warnings)


class TermTable(unittest.TestCase):
    def test_table_is_read(self):
        self.assertGreaterEqual(len(TERMS), 40)
        self.assertTrue(all(t["stem"] for t in TERMS))

    def test_terms_exist_in_the_official_text(self):
        text = (SCRIPTS.parent / "data" / "sources" / "pdd_text_kk.md").read_text(encoding="utf-8")
        missing = [t["term"] for t in TERMS if not t["re"].search(text)]
        self.assertEqual(missing, [])

    def test_forbidden_synonyms_are_not_official_wording(self):
        text = (SCRIPTS.parent / "data" / "sources" / "pdd_text_kk.md").read_text(encoding="utf-8")
        used = [w for t in TERMS for w, rx in t["avoid"] if rx.search(text)]
        self.assertEqual(used, [])


class Cli(unittest.TestCase):
    def test_cli_exit_codes(self, tmp=None):
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            old, new = Path(d, "old.json"), Path(d, "new.json")
            base = doc(q())
            old.write_text(json.dumps(base, ensure_ascii=False), encoding="utf-8")
            new.write_text(json.dumps(base, ensure_ascii=False), encoding="utf-8")
            self.assertEqual(ck.main(["--old", str(old), "--new", str(new), "-q"]), 0)
            bad = copy.deepcopy(base)
            bad["questions"][0]["correct"] = 0
            new.write_text(json.dumps(bad, ensure_ascii=False), encoding="utf-8")
            self.assertEqual(ck.main(["--old", str(old), "--new", str(new), "-q", "--json", str(Path(d, "r.json"))]), 1)
            self.assertTrue(json.loads(Path(d, "r.json").read_text(encoding="utf-8"))["errors"])


class ContentFixesAndBalancing(unittest.TestCase):
    """0.3.3: reviewed content fixes, decision R2 («жол беріледі» → «рұқсат етіледі»), option-length balancing."""

    def test_listed_content_fix_is_a_warning(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["correct"] = 0
        new["questions"][0]["explanation"] = "Елді мекендерде 50 км/сағ-тан аспайтын жылдамдыққа рұқсат етіледі."
        errors, _, _ = run(old, new)
        self.assertTrue(errors)
        errors, warnings, _ = ck.check(old, new, TERMS, PINS, 0.85, {"obshchie-001": {"correct", "explanation"}})
        self.assertEqual(errors, [])
        self.assertTrue(any("content fix" in w for w in warnings))

    def test_content_fix_covers_only_listed_fields(self):
        old = doc(q())
        new = copy.deepcopy(old)
        new["questions"][0]["correct"] = 0
        errors, _, _ = ck.check(old, new, TERMS, PINS, 0.85, {"obshchie-001": {"explanation"}})
        self.assertTrue(any("protected field 'correct'" in e for e in errors))

    def test_fixes_table_is_read(self):
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            f = Path(d, "fixes.md")
            f.write_text("x\n<!-- FIXES:BEGIN -->\n| id | поля |\n|---|---|\n| znaki-001 | question, options[2] |\n"
                         "<!-- FIXES:END -->\n", encoding="utf-8")
            self.assertEqual(ck.load_fixes(f), {"znaki-001": {"question", "options[2]"}})
            self.assertEqual(ck.load_fixes(Path(d, "missing.md")), {})

    def test_repo_fixes_file_parses(self):
        fixes = ck.load_fixes()
        ids = {x["id"] for x in json.loads((SCRIPTS.parent / "data" / "questions.json").read_text(encoding="utf-8"))["questions"]}
        self.assertTrue(set(fixes) <= ids)

    def test_permitted_sense_swap_is_a_warning(self):
        old = doc(q(question="Бұл жерде аялдауға жол беріле ме?", options=["Иә", "Жоқ", "Тек күндіз"], correct=0))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Бұл жерде аялдауға рұқсат етіле ме?"
        errors, warnings, _ = run(old, new)
        self.assertEqual(errors, [])
        self.assertTrue(any("рұқсат ет" in w for w in warnings))

    def test_give_way_lost_without_swap_is_an_error(self):
        old = doc(q(question="Жүргізуші жаяу жүргіншіге жол бере ме?", options=["Иә", "Жоқ", "Тек күндіз"], correct=0))
        new = copy.deepcopy(old)
        new["questions"][0]["question"] = "Жүргізуші жаяу жүргіншіні өткізе ме?"
        errors, _, _ = run(old, new)
        self.assertTrue(any("жол бер" in e for e in errors))

    def test_balancing_wrong_option_is_quiet(self):
        opts = ["Жоқ", "Иә, егер жол бос болса және жүргізуші барлық қауіпсіздік шараларын сақтаса", "Тек күндіз"]
        old = doc(q(question="Жол жиегімен жүруге бола ма?", options=opts, correct=1))
        new = copy.deepcopy(old)
        new["questions"][0]["options"][2] = "Тек күндіз, егер жол жиегі жеткілікті кең болса"
        errors, warnings, _ = run(old, new)
        self.assertEqual(errors, [])
        self.assertFalse(any("grew" in w for w in warnings))

    def test_wrong_option_longer_than_correct_warns(self):
        opts = ["Жоқ", "Иә, жол бос болса", "Тек күндіз"]
        old = doc(q(question="Жол жиегімен жүруге бола ма?", options=opts, correct=1))
        new = copy.deepcopy(old)
        new["questions"][0]["options"][2] = "Тек күндіз, егер жол жиегі жеткілікті кең әрі таза болса"
        _, warnings, _ = run(old, new)
        self.assertTrue(any("longer than the correct one" in w for w in warnings))


if __name__ == "__main__":
    unittest.main()
