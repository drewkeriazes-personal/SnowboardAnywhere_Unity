"""Tests for the wiki map pointer rule in tools/ci/repo_rules.py (run by CI's tools tests)."""
import os
import sys
import tempfile
import unittest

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

    def test_no_map_passes(self):
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual(repo_rules.wiki_map_breaks(root), [])


if __name__ == "__main__":
    unittest.main()
