"""Every runtime C# file under unity/Assets with no UnityEngine reference is compiled by some dotnet/ project, so GitHub
CI (dotnet test only, no Unity license) catches a compile break in it; and no engine-free file holds a mutable static
(docs/dev/csharp-conventions.md, rule 16)."""
import glob
import os
import re
import unittest

ROOT = os.path.join(os.path.dirname(__file__), "..")

# Engine-free files that can't compile without the Unity side, each with why.
EXEMPT = {
    "unity/Assets/Game/App/GearCameraPaths.cs": "walks GearShots, which places its shots with UnityEngine vectors",
    "unity/Assets/Game/App/OutOfBoundsYeti.cs": "uses Monster, which needs UnityEngine",
    "unity/Assets/Game/App/RideFlow.Replay.cs": "part of RideFlow, whose other parts use UnityEngine",
    "unity/Assets/Game/Riding/RideScene.Forest.cs": "part of RideScene, whose other parts use UnityEngine",
    "unity/Assets/Game/Riding/RideScene.Mountains.cs": "part of RideScene, whose other parts use UnityEngine",
    "unity/Assets/Game/Riding/RideScene.Streaming.cs": "part of RideScene, whose other parts use UnityEngine",
    "unity/Assets/Game/UI/Hud/KeyLabels.Unity.cs": "KeyLabels' pad from MenuNav, which reads the Input System",
    "unity/Assets/Game/UI/Settings/SettingsScreen.Outfit.cs": "part of SettingsScreen, whose other parts use UnityEngine",
}
# Engine-free files that still hold a mutable static, each with the card that removes it.
KNOWN_STATICS = {}
SKIP_DIRS = ("/Tests/", "/Editor/", "/PlayModeTests/", "/EditModeTests/")
COMMENT = re.compile(r"//[^\n]*|/\*.*?\*/", re.S)
# a static field that is not readonly or const, a static event, or a static property with a setter;
# [ThreadStatic] scratch buffers are allowed
MUTABLE_STATIC = re.compile(
    r"^[ \t]*(?:(?:public|private|protected|internal|new)\s+)*static\s+(?:volatile\s+)?"
    r"(?:event\b|(?!readonly\b|const\b|class\b|partial\b|extern\b|void\b|async\b)"
    r"(?:\([^()]*\)|[\w<>\[\],.? ]+?)\s+\w+\s*(?:(?:=[^>;][^;]*)?;|\{[^{}]*\bset\b))",
    re.M)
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


def package_runtime_files():
    for f in glob.glob(os.path.join(ROOT, "unity", "Packages", "com.snowboardanywhere.*", "Runtime", "**", "*.cs"), recursive=True):
        yield rel(f)


def mutable_statics(path):
    with open(os.path.join(ROOT, path), encoding="utf-8", errors="ignore") as fh:
        text = COMMENT.sub("", fh.read())
    return [f"{path}:{text.count(chr(10), 0, m.start()) + 1}: {m.group(0).strip()[:80]}" for m in MUTABLE_STATIC.finditer(text)]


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

    def test_no_mutable_statics(self):
        files = sorted(set(engine_free_runtime_files()) | set(package_runtime_files()))
        found = [hit for f in files if f not in KNOWN_STATICS for hit in mutable_statics(f)]
        self.assertEqual(found, [], "engine-free code holds no mutable static or static event: pass the state in, or "
                                    "let an instance the shell creates own it (docs/dev/csharp-conventions.md, rule 16)")

    def test_known_statics_still_need_it(self):
        for path in KNOWN_STATICS:
            self.assertTrue(os.path.exists(os.path.join(ROOT, path)), f"{path} is gone: drop it from KNOWN_STATICS")
            self.assertNotEqual(mutable_statics(path), [], f"{path} has no mutable static now: drop it from KNOWN_STATICS")


if __name__ == "__main__":
    unittest.main()
