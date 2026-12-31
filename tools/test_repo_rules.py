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

    def commit(self, files):
        for path, data in files.items():
            os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
            with open(path, "wb") as f:
                f.write(data if isinstance(data, bytes) else data.encode("utf-8"))
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "change")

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


if __name__ == "__main__":
    unittest.main()
