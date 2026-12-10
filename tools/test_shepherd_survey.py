"""Tests for tools/pr-shepherd: survey.sh marks agent-team drafts, and repos.sh finds Drew's repos from gh search."""
import os
import shutil
import subprocess
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SURVEY = os.path.join(REPO, "tools", "pr-shepherd", "survey.sh")
REPOS = os.path.join(REPO, "tools", "pr-shepherd", "repos.sh")

# Rows as survey.sh's jq query shapes them: number, mergeable, draft, branch, failed checks.
PR_ROWS = "\n".join([
    "1\tMERGEABLE\tdraft\tissue-1-office\t-",
    "2\tMERGEABLE\t-\tissue-2-office\t-",
    "3\tMERGEABLE\tdraft\tissue-3-docs\t-",
    "4\tMERGEABLE\tdraft\tissue-4-office-extra\t-",
])

# A fake gh: `pr list` prints the rows above, every other call prints nothing (no comments).
FAKE_GH = "#!/usr/bin/env bash\nif [ \"$1 $2\" = \"pr list\" ]; then printf '%s\\n' \"$ROWS\"; fi\nexit 0\n"

# A fake gh for repos.sh: `search prs` prints $SEARCH (repo names, one per line, duplicates kept), or fails if unset.
FAKE_SEARCH = "#!/usr/bin/env bash\n[ -n \"$SEARCH\" ] || exit 1\nprintf '%s\\n' \"$SEARCH\"\n"


@unittest.skipUnless(shutil.which("bash"), "needs bash")
class SurveyTests(unittest.TestCase):
    def survey(self):
        with tempfile.TemporaryDirectory() as d:
            gh = os.path.join(d, "gh")
            with open(gh, "w", newline="\n") as f:
                f.write(FAKE_GH)
            os.chmod(gh, 0o755)
            env = dict(os.environ, ROWS=PR_ROWS, SHEPHERD_REPOS=f"T|o/r|{d}", FAKE_DIR=d)
            # cygpath: Git Bash on Windows needs a POSIX path on PATH.
            run = 'PATH="$(cygpath -u "$FAKE_DIR" 2>/dev/null || echo "$FAKE_DIR"):$PATH" bash "$0" 1 0'
            out = subprocess.run(["bash", "-c", run, SURVEY.replace("\\", "/")],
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


@unittest.skipUnless(shutil.which("bash"), "needs bash")
class RepoListTests(unittest.TestCase):
    def repo_lines(self, search):
        with tempfile.TemporaryDirectory() as d:
            gh = os.path.join(d, "gh")
            with open(gh, "w", newline="\n") as f:
                f.write(FAKE_SEARCH)
            os.chmod(gh, 0o755)
            env = dict(os.environ, SEARCH=search, FAKE_DIR=d, HOME=d)
            env.pop("SHEPHERD_REPOS", None)
            run = 'PATH="$(cygpath -u "$FAKE_DIR" 2>/dev/null || echo "$FAKE_DIR"):$PATH"; . "$0"; repo_lines'
            out = subprocess.run(["bash", "-c", run, REPOS.replace("\\", "/")],
                                 capture_output=True, text=True, env=env, check=True).stdout
        return out.splitlines()

    def test_repos_come_from_search_with_known_tags(self):
        lines = self.repo_lines("drewkeriazes-personal/SnowboardAnywhere_Unity\ndrewkeriazes-personal/SnowboardAnywhere_Unity\nx/other")
        self.assertEqual(len(lines), 2)
        self.assertTrue(lines[0].startswith("UN|drewkeriazes-personal/SnowboardAnywhere_Unity|"))
        self.assertEqual(lines[1], "other|x/other|-")  # unknown repo, no clone: tagged by name, no checkout

    def test_a_failed_search_falls_back_to_the_known_repos(self):
        self.assertEqual([line.split("|")[0] for line in self.repo_lines("")], ["SA", "UN", "MP", "RL"])


if __name__ == "__main__":
    unittest.main()
