"""Tests for .claude/skills/pr-shepherd/survey.sh: agent-team drafts are marked so dispatch skips them."""
import os
import shutil
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SURVEY = os.path.join(REPO, ".claude", "skills", "pr-shepherd", "survey.sh")

# Rows as survey.sh's jq query shapes them: number, mergeable, draft, branch, failed checks.
PR_ROWS = "\n".join([
    "1\tMERGEABLE\tdraft\tissue-1-office\t-",
    "2\tMERGEABLE\t-\tissue-2-office\t-",
    "3\tMERGEABLE\tdraft\tissue-3-docs\t-",
    "4\tMERGEABLE\tdraft\tissue-4-office-extra\t-",
])

# A fake gh: `pr list` prints the rows above, every other call prints nothing (no comments).
FAKE_GH = "#!/usr/bin/env bash\nif [ \"$1 $2\" = \"pr list\" ]; then printf '%s\\n' \"$ROWS\"; fi\nexit 0\n"


@unittest.skipUnless(shutil.which("bash"), "needs bash")
class SurveyTests(unittest.TestCase):
    def survey(self):
        with tempfile.TemporaryDirectory() as d:
            gh = os.path.join(d, "gh")
            with open(gh, "w", newline="\n") as f:
                f.write(FAKE_GH)
            os.chmod(gh, 0o755)
            env = dict(os.environ, ROWS=PR_ROWS, SHEPHERD_REPOS=f"T|o/r|{d}")
            path = subprocess.run(["bash", "-c", "cygpath -u \"$0\" 2>/dev/null || echo \"$0\"", d],
                                  capture_output=True, text=True).stdout.strip()
            out = subprocess.run(["bash", "-c", f'PATH="{path}:$PATH" bash "$0" 1 0', SURVEY.replace("\\", "/")],
                                 capture_output=True, text=True, env=env, check=True).stdout
        return {r[1]: r for r in (line.split("\t") for line in out.splitlines()) if r[0] == "T"}

    def test_only_an_office_branch_draft_is_marked(self):
        rows = self.survey()
        self.assertEqual(rows["1"][3], "office-draft")
        self.assertEqual(rows["1"][6], "-")  # no review count: its lead answers its own review
        self.assertEqual(rows["2"][3], "-")  # ready office PR: shepherded like any other
        self.assertEqual(rows["3"][3], "draft")
        self.assertEqual(rows["4"][3], "draft")
        self.assertEqual(rows["3"][6], "0")


if __name__ == "__main__":
    unittest.main()
