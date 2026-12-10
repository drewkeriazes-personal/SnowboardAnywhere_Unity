"""Tests for testsFor in tools/office/check.mjs: which gate-1 checks a list of changed paths needs."""
import json
import os
import subprocess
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


if __name__ == "__main__":
    unittest.main()
