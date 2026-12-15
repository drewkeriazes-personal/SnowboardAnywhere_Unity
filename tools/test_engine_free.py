"""Every runtime C# file under unity/Assets with no UnityEngine reference is compiled by some dotnet/ project, so GitHub
CI (dotnet test only, no Unity license) catches a compile break in it."""
import glob
import os
import re
import unittest

ROOT = os.path.join(os.path.dirname(__file__), "..")

# Engine-free files that can't compile without the Unity side, each with why.
EXEMPT = {
    "unity/Assets/Game/App/MusicFlow.cs": "uses the Picker UI, which needs UnityEngine",
    "unity/Assets/Game/App/OutOfBoundsYeti.cs": "uses Monster, which needs UnityEngine",
    "unity/Assets/Game/App/RideFlow.Keys.cs": "part of the RideFlow MonoBehaviour",
    "unity/Assets/Game/Riding/RideScene.Conditions.cs": "part of RideScene, which needs UnityEngine",
    "unity/Assets/Game/Rider/GhostPatch.cs": "reads GhostTrail's points, which needs UnityEngine",
    "unity/Assets/Game/Trees/TreeRenderer.Stats.cs": "part of the TreeRenderer MonoBehaviour",
    "unity/Assets/Game/Rider/GhostPatch.cs": "uses GhostTrail and GhostAbility, declared beside UnityEngine code",
    "unity/Assets/Game/UI/Hud/KeyLabels.Unity.cs": "KeyLabels' pad from MenuNav, which reads the Input System",
}
SKIP_DIRS = ("/Tests/", "/Editor/", "/PlayModeTests/", "/EditModeTests/", "/Spike/")
COMMENT = re.compile(r"//[^\n]*|/\*.*?\*/", re.S)
ENGINE = re.compile(r"\busing\s+Unity(Engine|Editor)\b|\bUnity(Engine|Editor)\.|\bMonoBehaviour\b|\bScriptableObject\b")


def rel(path):
    return os.path.relpath(path, ROOT).replace("\\", "/")


def compiled_by_dotnet():
    files = set()
    for proj in glob.glob(os.path.join(ROOT, "dotnet", "*", "*.csproj")):
        with open(proj, encoding="utf-8") as fh:
            text = fh.read()
        for pattern in re.findall(r'Compile Include="([^"]+)"', text):
            for f in glob.glob(os.path.join(os.path.dirname(proj), pattern), recursive=True):
                files.add(rel(f))
    return files


def engine_free_runtime_files():
    for f in glob.glob(os.path.join(ROOT, "unity", "Assets", "**", "*.cs"), recursive=True):
        path = rel(f)
        if any(d in "/" + path for d in SKIP_DIRS):
            continue
        with open(f, encoding="utf-8", errors="ignore") as fh:
            if not ENGINE.search(COMMENT.sub("", fh.read())):
                yield path


class EngineFreeTests(unittest.TestCase):
    def test_every_engine_free_file_is_compiled_in_ci(self):
        compiled = compiled_by_dotnet()
        missing = sorted(f for f in engine_free_runtime_files() if f not in compiled and f not in EXEMPT)
        self.assertEqual(missing, [], "add these to dotnet/SnowboardAnywhere.EngineFree.Tests (or their area's "
                                      "project), or to EXEMPT with the reason")

    def test_exempt_files_still_exist_and_still_need_it(self):
        compiled = compiled_by_dotnet()
        for path in EXEMPT:
            self.assertTrue(os.path.exists(os.path.join(ROOT, path)), f"{path} is gone: drop it from EXEMPT")
            self.assertNotIn(path, compiled, f"{path} is compiled now: drop it from EXEMPT")


if __name__ == "__main__":
    unittest.main()
