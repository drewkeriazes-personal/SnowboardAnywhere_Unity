"""Tests for tools/ci/repo_rules.py (run by CI's tools tests). The C# text rules are in test_csharp_rules.py."""
import contextlib
import io
import os
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "ci"))
import news_rule  # noqa: E402
import repo_rules  # noqa: E402


class WikiMapTests(unittest.TestCase):
    def check(self, map_text):
        with tempfile.TemporaryDirectory() as root:
            os.makedirs(os.path.join(root, "docs"))
            os.makedirs(os.path.join(root, "src", "sim"))
            with open(os.path.join(root, "src", "sim", "Rider.cs"), "w", encoding="utf-8") as f:
                f.write("public sealed class Rider { public void update() {} }\n")
            with open(os.path.join(root, repo_rules.WIKI_MAP), "w", encoding="utf-8") as f:
                f.write(map_text)
            return repo_rules.wiki_map_breaks(root)

    def test_resolving_pointers_pass(self):
        self.assertEqual(self.check("- `src/sim/` and `src/sim/Rider.cs#update`, run `dotnet test src`\n"), [])

    def test_missing_path_fails(self):
        self.assertEqual(self.check("x\n- `src/sim/Board.cs`\n"), [(2, "src/sim/Board.cs does not exist")])

    def test_missing_symbol_fails(self):
        self.assertEqual(self.check("- `src/sim/Rider.cs#step`\n"), [(1, "step is not in src/sim/Rider.cs")])

    def test_a_target_that_is_not_utf8_is_read(self):
        with tempfile.TemporaryDirectory() as root:
            os.makedirs(os.path.join(root, "docs"))
            for name, data in ((repo_rules.WIKI_MAP, b"\xb7 `docs/old.txt#Rider`\n"), ("docs/old.txt", b"\xb7 Rider\n")):
                with open(os.path.join(root, name), "wb") as f:
                    f.write(data)
            self.assertEqual(repo_rules.wiki_map_breaks(root), [])

    def test_no_map_passes(self):
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual(repo_rules.wiki_map_breaks(root), [])


LAMPS, RIDER = "unity/Assets/Game/Props/Lamps.cs", "unity/Packages/com.snowboardanywhere.sim/Runtime/Rider.cs"


class PullRequestTests(unittest.TestCase):
    """main() on a real repository: one commit tagged `base`, then the PR's commit"""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.addCleanup(os.chdir, os.getcwd())
        os.chdir(folder.name)
        self.git("init", "-q")
        self.base({RIDER: "class Rider\n{\n}\n", "README.md": "hello\n"})

    def git(self, *args):
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "core.autocrlf=false",
                        "-c", "commit.gpgsign=false", *args], check=True, capture_output=True)

    def commit(self, files, message="change\n\nNews: none, a test"):
        for path, data in files.items():
            os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
            with open(path, "wb") as f:
                f.write(data if isinstance(data, bytes) else data.encode("utf-8"))
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def base(self, files):
        self.commit(files)
        self.git("tag", "-f", "base")

    def run_rules(self):
        """(exit code, the annotations)"""
        out = io.StringIO()
        with mock.patch.object(sys, "argv", ["repo_rules.py", "--base", "base"]), contextlib.redirect_stdout(out):
            code = repo_rules.main()
        return code, [line for line in out.getvalue().splitlines() if line.startswith("::")]

    def assert_one(self, code, start):
        got, notes = self.run_rules()
        self.assertEqual((got, len(notes)), (code, 1), notes)
        self.assertTrue(notes[0].startswith(start), notes[0])

    def test_an_idiom_in_a_new_file_fails(self):
        self.commit({LAMPS: "class Lamps\n{\n    public double speed;\n}\n"})
        self.assert_one(1, f"::error file={LAMPS},line=3::Lowercase public member `speed`")

    def test_the_same_line_in_an_existing_file_warns(self):
        self.commit({RIDER: "class Rider\n{\n    public double speed;\n}\n"})
        self.assert_one(0, f"::warning file={RIDER},line=3::Lowercase public member `speed`")

    def test_a_renamed_file_is_not_new(self):
        body = "class Rider\n{\n" + "".join(f"    int _a{i};\n" for i in range(20))
        self.base({RIDER: body + "}\n"})
        os.remove(RIDER)
        self.commit({LAMPS: body + "    public double speed;\n}\n"})
        self.assert_one(0, f"::warning file={LAMPS},line=23::")

    def test_a_line_moved_into_a_new_file_warns_and_one_added_beside_it_fails(self):
        self.base({RIDER: "class Rider\n{\n    public double speed;\n" + "    int _a;\n" * 20 + "}\n"})
        self.commit({RIDER: "class Rider\n{\n" + "    int _a;\n" * 20 + "}\n",
                     LAMPS: "class Pace\n{\n        public double speed;\n        public double turn;\n}\n"})
        code, notes = self.run_rules()
        self.assertEqual(code, 1)
        self.assertEqual([n.split("::")[1] for n in notes], [f"warning file={LAMPS},line=3", f"error file={LAMPS},line=4"])

    def test_lines_the_pr_did_not_add_are_silent(self):
        old = "class Rider\n{\n    public double speed;\n" + "x" * 141 + "\n"
        self.base({RIDER: old})
        self.commit({RIDER: old + "}\n"})
        self.assertEqual(self.run_rules(), (0, []))

    def test_an_interface_excuses_its_names_only_from_the_base(self):
        ground = {"Ground.cs": "interface IGround\n{\n    double groundHeight(double x);\n}\n"}
        fake = {LAMPS: "class Flat : IGround { public double groundHeight(double x) => 0; }\n"}
        self.commit({**ground, **fake})
        code, notes = self.run_rules()
        self.assertEqual(code, 1)
        self.assertEqual([n.split("::")[1] for n in notes], ["error file=Ground.cs,line=3", f"error file={LAMPS},line=1"])
        self.git("reset", "-q", "--hard", "base")
        self.base(ground)
        self.commit(fake)
        self.assertEqual(self.run_rules(), (0, []))

    def test_warnings_print_before_failures_and_idioms_before_long_lines(self):
        self.commit({LAMPS: "class Lamps { public double speed; }\n",
                     RIDER: "class Rider\n{\n" + "x" * 141 + "\n    public double turn;\n}\n"})
        code, notes = self.run_rules()
        self.assertEqual(code, 1)
        self.assertEqual([n.split("::")[1] for n in notes], [f"warning file={RIDER},line=4", f"warning file={RIDER},line=3",
                                                             f"error file={LAMPS},line=1"])

    def test_a_byte_that_is_not_utf8_fails_on_its_line_and_the_other_rules_still_run(self):
        self.commit({"docs/guide.md": "a \u00b7 b\n".encode("utf-8") + b"a \xb7 b\n" + "a \u2014 b\n".encode("utf-8")})
        code, notes = self.run_rules()
        self.assertEqual(code, 1)
        self.assertEqual([n.split("::")[1] for n in notes], ["error file=docs/guide.md,line=2", "error file=docs/guide.md,line=3"])

    def test_a_binary_file_diffed_as_text_passes(self):
        self.commit({".gitattributes": "*.asset -text diff\n", "Light.asset": b"\x00\x01\n\xb7\xff\n"})
        self.assertEqual(self.run_rules(), (0, []))

    def test_paths_with_a_space_or_an_accent(self):
        for path in ("docs/a guide.md", "docs/caf\u00e9.md"):
            with self.subTest(path):
                self.git("reset", "-q", "--hard", "base")
                self.commit({path: "a \u2014 b\n"})
                self.assert_one(1, f"::error file={path},line=1::Em dash")

    def test_an_added_line_that_looks_like_a_file_header(self):
        self.commit({"docs/guide.md": "++ b/other.md\na \u2014 b\n"})
        self.assert_one(1, "::error file=docs/guide.md,line=2::Em dash")

    def test_a_change_to_the_game_needs_a_line_of_news(self):
        self.commit({RIDER: "class Rider\n{\n    int _a;\n}\n"}, "change")
        self.assert_one(1, f"::error file={RIDER}::This PR changes the game and brings no line")

    def test_a_line_or_a_word_that_there_is_none_passes(self):
        change = {RIDER: "class Rider\n{\n    int _a;\n}\n"}
        for files, message in (({"news/FEAT-9.json": "{}\n"}, "change"), ({}, "FEAT-9: tidy\n\nNews: none, only names change"),
                               ({"news/2027/FEAT-9.json": "{}\n"}, "change")):
            with self.subTest(message=message, files=list(files)):
                self.git("reset", "-q", "--hard", "base")
                self.commit({**change, **files}, message)
                self.assertEqual(self.run_rules(), (0, []))

    def edit_a_line_already_on_the_base(self):
        self.commit({RIDER: "class Rider\n{\n    int _a;\n}\n", "news/FEAT-9.json": "[]\n"}, "change")
        self.assert_one(1, f"::error file={RIDER}::This PR changes the game")

    def test_an_edit_of_a_line_a_release_holds_is_not_news(self):
        self.base({"news/FEAT-9.json": "{}\n"})
        self.git("tag", "0.4.6")
        self.edit_a_line_already_on_the_base()

    def test_an_edit_of_a_line_from_before_the_news_files_is_not_news(self):
        self.base({"news/FEAT-9.json": "{}\n", news_rule.SHIPPED_BEFORE: '{"0.4.5": ["FEAT-9"]}'})
        self.edit_a_line_already_on_the_base()

    def test_an_edit_of_a_line_that_is_not_out_yet_is_news(self):
        self.git("tag", "0.4.6")
        self.base({"news/FEAT-9.json": "{}\n"})
        self.commit({RIDER: "class Rider\n{\n    int _a;\n}\n", "news/FEAT-9.json": "[]\n"}, "change")
        self.assertEqual(self.run_rules(), (0, []))

    def test_what_does_not_ship_needs_no_news(self):
        self.commit({"unity/Assets/Game/Props/Tests/LampsTests.cs": "class LampsTests\n{\n}\n", "unity/Assets/Editor/Build.cs": "class Build\n{\n}\n",
                     "unity/Assets/Game/Props/Lamps.cs.meta": "guid: 1\n", "tools/x.py": "x = 1\n"}, "change")
        self.assertEqual(self.run_rules(), (0, []))

    def card(self, name, files, message=None, start="base"):
        """a card branch off `start`: its claim, then one commit"""
        self.git("checkout", "-q", "-b", name, start)
        self.git("commit", "-q", "--allow-empty", "-m", f"{name}: claimed by the agent team")
        self.commit(files, message or f"{name}: build it")

    def batch(self, *cards):
        self.git("checkout", "-q", "-b", "batch", "base")
        for n, name in enumerate(cards):
            self.git("merge", "-q", "--no-ff", "-m", f"Merge #{n} into the batch", name)

    def missing(self):
        """who the news rule names"""
        code, notes = self.run_rules()
        self.assertEqual(code, 1 if notes else 0, notes)
        return [n.split("::")[2].split(" changes the game")[0] for n in notes]

    def test_each_card_of_a_batch_answers_for_itself(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n", "news/FEAT-1.json": "{}\n"})
        self.card("FEAT-2", {"unity/Assets/Game/B.cs": "class B { }\n"})
        self.card("FEAT-3", {"unity/Assets/Game/C.cs": "class C { }\n"}, "FEAT-3: build it\n\nNews: none, a rename")
        self.card("BUG-4", {"tools/x.py": "x = 1\n"})
        self.batch("FEAT-1", "FEAT-2", "FEAT-3", "BUG-4")
        self.assert_one(1, "::error file=unity/Assets/Game/B.cs::FEAT-2 changes the game and brings no line")

    def test_the_batch_may_bring_a_cards_line_or_its_none(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n"})
        self.card("FEAT-2", {"unity/Assets/Game/B.cs": "class B { }\n"})
        self.card("FEAT-3", {"unity/Assets/Game/C.cs": "class C { }\n"})
        self.batch("FEAT-1", "FEAT-2", "FEAT-3")
        self.assertEqual(self.missing(), ["FEAT-1", "FEAT-2", "FEAT-3"])
        self.commit({"news/FEAT-1.json": "{}\n"}, "The cards' lines\n\nNews: none for FEAT-2, a rename")
        self.assertEqual(self.missing(), ["FEAT-3"])
        self.commit({RIDER: "class Rider\n{\n    int _a;\n}\n"}, "End pass: a fix")
        self.assertEqual(self.missing(), ["This branch's own commits", "FEAT-3"], "another card's line is not its own")

    def test_a_card_the_batch_was_fast_forwarded_to_answers_too(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n"})
        self.card("FEAT-2", {"unity/Assets/Game/B.cs": "class B { }\n", "news/FEAT-2.json": "{}\n"})
        self.card("FEAT-3", {"unity/Assets/Game/C.cs": "class C { }\n", "news/FEAT-3.json": "{}\n"}, start="FEAT-1")
        self.git("checkout", "-q", "-b", "batch")
        self.git("merge", "-q", "-m", "Merge FEAT-2", "FEAT-2")
        self.assertEqual(self.missing(), ["FEAT-1"])

    def test_a_card_stacked_on_one_merged_before_it_answers_for_its_own_commits(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n", "news/FEAT-1.json": "{}\n"})
        self.card("FEAT-2", {"unity/Assets/Game/B.cs": "class B { }\n"}, start="FEAT-1")
        self.batch("FEAT-1", "FEAT-2")
        self.assertEqual(self.missing(), ["FEAT-2"])

    def test_a_card_stacked_on_the_batch_answers_for_its_own_commits(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n", "news/FEAT-1.json": "{}\n"})
        self.batch("FEAT-1")
        self.card("FEAT-2", {"unity/Assets/Game/B.cs": "class B { }\n"})
        self.git("merge", "-q", "-m", "Merge batch (stacked)", "batch")
        self.git("checkout", "-q", "batch")
        self.git("merge", "-q", "--no-ff", "-m", "Merge FEAT-2", "FEAT-2")
        self.assertEqual(self.missing(), ["FEAT-2"])

    def test_a_merge_of_main_brings_nothing_and_asks_nothing(self):
        self.card("FEAT-1", {"unity/Assets/Game/A.cs": "class A { }\n"})
        self.git("checkout", "-q", "-b", "trunk", "base")
        self.commit({"unity/Assets/Game/B.cs": "class B { }\n", "news/FEAT-2.json": "{}\n"}, "FEAT-2: x\n\nNews: none, x")
        self.git("checkout", "-q", "FEAT-1")
        self.git("merge", "-q", "-m", "Merge main", "trunk")
        for main in ("base", "refs/remotes/origin/main"):  # the PR's base is the new main, or still the old one
            self.git("update-ref", f"refs/tags/{main}" if main == "base" else main, "trunk")
            self.assertEqual(self.missing(), ["This PR"])
            self.git("tag", "-f", "base", "trunk~1")

    def test_a_line_any_release_holds_is_out(self):
        change = {RIDER: "class Rider\n{\n    int _a;\n}\n", "news/FEAT-9.json": "[]\n"}
        self.git("checkout", "-q", "-b", "trunk")
        self.commit({"news/FEAT-9.json": "{}\n"})
        self.git("tag", "0.4.6")
        with self.subTest("a branch from before the release"):
            self.git("checkout", "-q", "-b", "old", "base")
            self.commit(change, "change")
            self.assertEqual(self.missing(), ["This PR"])
        with self.subTest("reverted, released without it, and landed again"):
            self.git("checkout", "-q", "trunk")
            self.git("rm", "-q", "news/FEAT-9.json")
            self.base({"README.md": "hi\n"})
            self.git("tag", "0.4.7")
            self.commit(change, "change")
            self.assertEqual(self.missing(), ["This PR"])

    def test_a_deleted_line_is_not_news(self):
        self.base({"news/FEAT-9.json": "{}\n"})
        self.git("rm", "-q", "news/FEAT-9.json")
        self.commit({RIDER: "class Rider\n{\n    int _a;\n}\n"}, "Revert")
        self.assertEqual(self.missing(), ["This PR"])


if __name__ == "__main__":
    unittest.main()
