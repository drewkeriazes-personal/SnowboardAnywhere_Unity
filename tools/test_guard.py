"""Tests for tools/office/guard.mjs, the builder's PreToolUse hook: each case pipes the hook's JSON into node."""
import json
import os
import subprocess
import unittest

GUARD = os.path.join(os.path.dirname(__file__), "office", "guard.mjs")
WT = "C:/Users/x/wt12/"
MAIN = "C:/Users/x/SnowboardAnywhere_Unity/"


def run(tool, **tool_input):
    """Exit code of the guard: 0 allows the call, 2 blocks it"""
    payload = json.dumps({"tool_name": tool, "tool_input": tool_input})
    return subprocess.run(["node", GUARD], input=payload, capture_output=True, text=True).returncode


class GuardTests(unittest.TestCase):
    def test_build_x_commands_pass(self):
        for cmd in ["git commit -m x", "git -C ../wt12 push", "gh pr create --fill", "dotnet test dotnet/SnowboardAnywhere.Sim.Tests"]:
            self.assertEqual(run("Bash", command=cmd), 0, cmd)

    def test_edits_stay_in_a_worktree_or_temp(self):
        for path in [WT + "unity/Assets/X.cs", "C:\\Users\\x\\wt323a\\docs\\BOARD.md", "C:/Users/x/AppData/Local/Temp/pr.md",
                     "C:/Users/x/wt556-foot/unity/X.cs"]:  # a worker's worktree beside its PR's
            self.assertEqual(run("Write", file_path=path), 0, path)
        self.assertEqual(run("Edit", file_path=MAIN + "unity/Assets/X.cs"), 2)
        self.assertEqual(run("Write", file_path=MAIN + "unity/Temp/X.cs"), 2)
        self.assertEqual(run("Write", file_path=WT + "../SnowboardAnywhere_Unity/X.cs"), 2)  # ../ out of a worktree  # Unity's Temp, not the user temp folder

    def test_secret_files_are_blocked(self):
        self.assertEqual(run("Read", file_path="C:/x/.env.local"), 2)
        self.assertEqual(run("Bash", command="cat .env"), 2)
        self.assertEqual(run("Bash", command="cat secrets.prod.json"), 2)


if __name__ == "__main__":
    unittest.main()
