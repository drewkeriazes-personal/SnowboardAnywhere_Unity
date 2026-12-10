"""Tests for tools/office/check.mjs: which gate-1 checks a list of changed paths needs, and the machine-wide Unity lock."""
import json
import os
import subprocess
import sys
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CHECK = os.path.join(REPO, "tools", "office", "check.mjs").replace("\\", "/")


def tests_for(*changed):
    script = (f"import {{ testsFor }} from 'file:///{CHECK.lstrip('/')}';"
              f"console.log(JSON.stringify(testsFor({json.dumps(REPO)}, {json.dumps(list(changed))})));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
    return json.loads(out.stdout)


class TestsForTests(unittest.TestCase):
    def test_sim_runtime_runs_its_dotnet_tests_and_the_unity_tests(self):
        cs = "unity/Packages/com.snowboardanywhere.sim/Runtime/Rng.cs"
        got = tests_for(cs, cs + ".meta")
        self.assertIn("SnowboardAnywhere.Sim.Tests", got["dotnet"])
        self.assertEqual(got["unity"], [cs, cs + ".meta"])

    def test_any_unity_path_runs_the_unity_tests(self):
        for f in ["unity/Assets/Game/Sky/SkyRig.cs", "unity/Assets/Scenes/Main.unity",
                  "unity/Packages/com.snowboardanywhere.sim/Runtime/SnowboardAnywhere.Sim.asmdef"]:
            self.assertEqual(tests_for(f)["unity"], [f], f)

    def test_tools_scripts_run_the_tools_tests(self):
        self.assertTrue(tests_for("tools/office/guard.mjs")["tools"])
        self.assertTrue(tests_for("tools/ci/repo_rules.py")["tools"])

    def test_docs_only_needs_no_tests(self):
        self.assertEqual(tests_for("docs/dev/agent-team.md", "README.md"), {"dotnet": [], "tools": False, "unity": []})


def with_lock(lock_dir):
    """withUnityLock with no wait: (status, whether fn ran, whether the lock folder is left)"""
    script = (f"import fs from 'node:fs'; import {{ withUnityLock }} from 'file:///{CHECK.lstrip('/')}';"
              f"let ran = false; const r = withUnityLock({json.dumps(lock_dir)}, () => {{ ran = true; return {{ status: 0 }}; }}, 0, 0);"
              f"console.log(JSON.stringify([r.status, ran, fs.existsSync({json.dumps(lock_dir)})]));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
    return tuple(json.loads(out.stdout))


def make_lock(lock_dir, pid):
    os.makedirs(lock_dir)
    if pid is not None:
        with open(os.path.join(lock_dir, "pid"), "w") as f:
            f.write(str(pid))


class UnityLockTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.lock = os.path.join(self.tmp.name, "unity.lock")

    def tearDown(self):
        self.tmp.cleanup()

    def test_a_free_lock_is_taken_and_released(self):
        self.assertEqual(with_lock(self.lock), (0, True, False))

    def test_a_live_owner_keeps_it(self):
        make_lock(self.lock, os.getpid())
        self.assertEqual(with_lock(self.lock), (1, False, True))

    def test_a_dead_owner_is_taken_over(self):
        done = subprocess.run([sys.executable, "-c", "import os; print(os.getpid())"], capture_output=True, text=True)
        make_lock(self.lock, int(done.stdout))
        self.assertEqual(with_lock(self.lock), (0, True, False))

    def test_a_lock_being_made_counts_as_live(self):
        make_lock(self.lock, None)
        self.assertEqual(with_lock(self.lock), (1, False, True))

    def test_an_empty_lock_older_than_a_minute_is_taken_over(self):
        make_lock(self.lock, None)
        old = os.path.getmtime(self.lock) - 120
        os.utime(self.lock, (old, old))
        self.assertEqual(with_lock(self.lock), (0, True, False))


if __name__ == "__main__":
    unittest.main()
