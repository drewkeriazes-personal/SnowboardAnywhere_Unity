"""Tests for tools/office/guard.mjs, the agent team's PreToolUse hook: each case pipes the hook's JSON into node."""
import json
import os
import subprocess
import tempfile
import unittest

GUARD = os.path.join(os.path.dirname(__file__), "office", "guard.mjs")
WT = "C:/Users/x/wt12/"
WT_BACK = "C:\\Users\\x\\wt12\\"
MAIN = "C:/Users/x/SnowboardAnywhere_Unity/"


def run(tool, curator=False, **tool_input):
    """Exit code of the guard: 0 allows the call, 2 blocks it"""
    args = ["node", GUARD] + (["--rules-only"] if curator else [])
    payload = json.dumps({"tool_name": tool, "tool_input": tool_input})
    return subprocess.run(args, input=payload, capture_output=True, text=True).returncode


class EveryWorkerTests(unittest.TestCase):
    def test_git_writes_gh_and_installs_are_blocked(self):
        for cmd in ["git commit -m x", "git -C ../wt12 push", "git branch -D x", "gh pr list", "npm ci", "cat .env"]:
            self.assertEqual(run("Bash", command=cmd), 2, cmd)

    def test_reads_and_tests_pass(self):
        for cmd in ["git diff origin/main...HEAD", "git branch --show-current", "grep -rn process.env src",
                    "dotnet test dotnet/SnowboardAnywhere.Sim.Tests"]:
            self.assertEqual(run("Bash", command=cmd), 0, cmd)

    def test_writes_stay_in_a_worktree_or_the_job_folder(self):
        self.assertEqual(run("Write", file_path=WT + "unity/Assets/X.cs"), 0)
        self.assertEqual(run("Write", file_path=MAIN + "office/jobs/12/job.md"), 0)
        self.assertEqual(run("Write", file_path=MAIN + "unity/Assets/X.cs"), 2)
        self.assertEqual(run("Read", file_path="C:/x/.env.local"), 2)


class CuratorTests(unittest.TestCase):
    def test_rule_files_are_writable_with_either_slash(self):
        for path in [WT + ".claude/agents/x.md", WT + "docs/dev/agent-team.md", WT_BACK + "tools\\office\\check.mjs",
                     WT_BACK + "docs\\BOARD.md", MAIN + "office/jobs/curate-2026-12-10.md"]:
            self.assertEqual(run("Write", curator=True, file_path=path), 0, path)

    def test_other_files_are_not(self):
        for path in [WT + "unity/Assets/X.cs", WT_BACK + "unity\\Assets\\X.cs", WT + "docs/dev/ride.md"]:
            self.assertEqual(run("Write", curator=True, file_path=path), 2, path)

    def test_its_own_fence_settings_and_claude_md_are_suggestion_only(self):
        for path in [WT + "tools/office/guard.mjs", WT_BACK + ".claude\\agents\\curator.md", WT + ".claude/settings.json",
                     WT + ".claude/settings.local.json", WT + "CLAUDE.md"]:
            self.assertEqual(run("Edit", curator=True, file_path=path), 2, path)

    def test_shell_runs_reads_and_tests(self):
        for cmd in ["git log --format=%h -- .claude", "cd C:/x/wt12 && git diff origin/main...HEAD 2>&1 | head -50",
                    "python -m unittest discover -s tools -p test_*.py", "node tools/office/check.mjs 12",
                    "grep -rn RULE_PATHS tools > /dev/null", "find .claude -name '*.md'"]:
            self.assertEqual(run("Bash", curator=True, command=cmd), 0, cmd)

    def test_shell_cannot_write_files(self):
        for cmd in ["sed -i s/a/b/ tools/office/guard.mjs", "echo x > CLAUDE.md", "cat a >> .claude/settings.json",
                    "git log | tee CLAUDE.md", "node -e \"require('fs').writeFileSync('CLAUDE.md','')\"",
                    "python -c \"open('CLAUDE.md','w')\"", "cp a CLAUDE.md", "git log; rm CLAUDE.md",
                    "cat $(echo CLAUDE.md)", "find . -name x -delete"]:
            self.assertEqual(run("Bash", curator=True, command=cmd), 2, cmd)
        self.assertEqual(run("PowerShell", curator=True, command="Get-ChildItem"), 2)

    def test_read_commands_cannot_write_through_their_flags(self):
        for cmd in ["git diff --output=.claude/agents/curator.md", "git log --output=x.md", "git -C ../wt12 show --output x HEAD",
                    "git grep -Ovim x", "git grep --open-files-in-pager=sh x", "git diff --ext-diff",
                    "find . -fls .claude/agents/curator.md", "find . -fprintf CLAUDE.md %p", "find . -okdir rm {} ;",
                    "rg --pre sh foo", "rg foo"]:
            self.assertEqual(run("Bash", curator=True, command=cmd), 2, cmd)


class CuratorDiffTests(unittest.TestCase):
    def diff_check(self, edit):
        with tempfile.TemporaryDirectory() as repo:
            git = lambda *a: subprocess.run(["git", "-C", repo, *a], capture_output=True, check=True)  # noqa: E731
            git("init", "-q")
            git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "--allow-empty", "-m", "base")
            git("update-ref", "refs/remotes/origin/main", "HEAD")
            os.makedirs(os.path.join(repo, os.path.dirname(edit)), exist_ok=True)
            with open(os.path.join(repo, edit), "w") as f:
                f.write("x")
            return subprocess.run(["node", GUARD, "--curator-diff"], cwd=repo, capture_output=True, text=True).returncode

    def test_fenced_files_in_the_diff_fail(self):
        for edit in ["CLAUDE.md", "tools/office/guard.mjs", ".claude/agents/curator.md", ".claude/settings.json"]:
            self.assertEqual(self.diff_check(edit), 1, edit)

    def test_other_rule_files_pass(self):
        self.assertEqual(self.diff_check(".claude/agents/gatekeeper.md"), 0)


if __name__ == "__main__":
    unittest.main()
