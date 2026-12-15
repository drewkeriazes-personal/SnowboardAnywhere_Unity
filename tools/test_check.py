"""Tests for tools/office/check.mjs: which checks a list of changed paths needs, and the machine-wide Unity lock."""
import json
import os
import subprocess
import sys
import tempfile
import unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CHECK = os.path.join(REPO, "tools", "office", "check.mjs").replace("\\", "/")
LOCK = os.path.join(REPO, "tools", "unity_lock.mjs").replace("\\", "/")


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

    def test_tools_and_rule_files_are_left_to_ci(self):
        self.assertEqual(tests_for("tools/office/guard.mjs", "tools/ci/repo_rules.py", ".claude/agents/builder.md"),
                         {"dotnet": [], "unity": []})

    def test_docs_only_needs_no_tests(self):
        self.assertEqual(tests_for("docs/dev/agent-team.md", "README.md"), {"dotnet": [], "unity": []})


def call(fn, *args):
    script = (f"import {{ {fn} }} from 'file:///{CHECK.lstrip('/')}';"
              f"console.log(JSON.stringify({fn}(...{json.dumps(list(args))})));")
    out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
    return json.loads(out.stdout)


class PackEnvTests(unittest.TestCase):
    def test_defaults_beside_the_checkout_and_lists_missing_packs(self):
        with tempfile.TemporaryDirectory() as tmp:
            got = call("packEnv", {}, os.path.join(tmp, "checkout"))
            packs = os.path.join(tmp, "packs")
            self.assertEqual((got["SBA_PACKS"], got["SBA_SYNTH_PACK"]), (packs, os.path.join(packs, "synth")))
            self.assertEqual(got["missing"], [os.path.join(packs, "synth"), os.path.join(packs, "vail")])

    def test_the_environment_wins_and_present_packs_are_not_missing(self):
        with tempfile.TemporaryDirectory() as tmp:
            for d in ["p/vail", "s"]:
                os.makedirs(os.path.join(tmp, d))
                open(os.path.join(tmp, d, "meta.json"), "w").close()
            env = {"SBA_PACKS": os.path.join(tmp, "p"), "SBA_SYNTH_PACK": os.path.join(tmp, "s")}
            self.assertEqual(call("packEnv", env, tmp), {**env, "missing": []})


class SkipAndPacksTests(unittest.TestCase):
    def test_dotnet_skips_are_summed_over_suites(self):
        out = "Passed!  - Failed: 0, Passed: 40, Skipped: 3, Total: 43\nPassed!  - Failed: 0, Passed: 9, Skipped: 2, Total: 11"
        self.assertEqual(call("skippedCount", out), 5)

    def test_unity_counts_the_total_line_not_the_assembly_lines(self):
        out = ("  12 tests: 8 passed, 0 failed, 4 skipped (Unity exit 0, 90s)\n"
               "  Game.Tests: 5/9 passed, 4 skipped\n  Pack.Tests: 3/3 passed")
        self.assertEqual(call("skippedCount", out), 4)

    def test_a_clean_run_skips_nothing(self):
        self.assertEqual(call("skippedCount", "  7 tests: 7 passed, 0 failed, 0 skipped (Unity exit 0, 60s)"), 0)

    def test_missing_packs_fail_only_when_a_pack_backed_suite_runs(self):
        none = {"dotnet": [], "unity": []}
        self.assertFalse(call("packsFail", ["packs/vail"], none))
        self.assertTrue(call("packsFail", ["packs/vail"], {**none, "dotnet": ["SnowboardAnywhere.Sim.Tests"]}))
        self.assertTrue(call("packsFail", ["packs/vail"], {**none, "unity": ["unity/Assets/A.cs"]}))
        self.assertFalse(call("packsFail", [], {**none, "unity": ["unity/Assets/A.cs"]}))


class PassedAtTests(unittest.TestCase):
    LOG = "check 273 at 746f2b70 on issue-273-office\npacks: SBA_PACKS=p\n\ncheck 273: {}\n"

    def test_a_pass_at_the_same_commit_is_not_rerun(self):
        self.assertTrue(call("passedAt", self.LOG.format("PASS"), "746f2b70"))

    def test_a_new_commit_or_a_failed_run_is_run_again(self):
        self.assertFalse(call("passedAt", self.LOG.format("PASS"), "0e775cb6"))
        self.assertFalse(call("passedAt", self.LOG.format("FAIL (1)"), "746f2b70"))
        self.assertFalse(call("passedAt", "", "746f2b70"))


def with_lock(lock_dir):
    """withUnitySlot with one slot and no wait: (status, whether fn ran, whether the slot's lock folder is left)"""
    office = os.path.dirname(lock_dir)
    script = (f"import fs from 'node:fs'; import {{ withUnitySlot }} from 'file:///{LOCK.lstrip('/')}';"
              f"let ran = false; const r = withUnitySlot({json.dumps(office)}, () => {{ ran = true; return {{ status: 0 }}; }},"
              f" {{ slots: 1, waitMs: 0, pollMs: 0 }});"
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
        self.lock = os.path.join(self.tmp.name, "unity-slot-0.lock")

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

    def test_a_second_slot_runs_beside_a_held_first(self):
        make_lock(self.lock, os.getpid())
        script = (f"import fs from 'node:fs'; import {{ withUnitySlot }} from 'file:///{LOCK.lstrip('/')}';"
                  f"let inside = false; const r = withUnitySlot({json.dumps(self.tmp.name)},"
                  f" () => {{ inside = fs.existsSync({json.dumps(self.lock.replace('-0.', '-1.'))}); return {{ status: 0 }}; }},"
                  f" {{ slots: 2, waitMs: 0, pollMs: 0 }});"
                  f"console.log(JSON.stringify([r.status, inside]));")
        out = subprocess.run(["node", "--input-type=module", "-e", script], capture_output=True, text=True, check=True)
        self.assertEqual(json.loads(out.stdout), [0, True])

    def test_an_empty_lock_older_than_a_minute_is_taken_over(self):
        make_lock(self.lock, None)
        old = os.path.getmtime(self.lock) - 120
        os.utime(self.lock, (old, old))
        self.assertEqual(with_lock(self.lock), (0, True, False))


if __name__ == "__main__":
    unittest.main()
