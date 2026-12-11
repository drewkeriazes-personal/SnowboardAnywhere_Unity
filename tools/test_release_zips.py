"""Tests for tools/release/check_zips.py: each check on the release zips fails for its own fault and no other."""
import hashlib
import os
import plistlib
import struct
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "release"))
from check_zips import failures  # noqa: E402

VERSION, COMMIT = "0.2.2", "c371531167db4770c01c2226b2e6d11821dbaadd"
README = "SnowboardAnywhere {version} (Unity build, from commit {commit})\r\n====\r\n"


def player(platform, version=VERSION, commit=COMMIT[:7], top=None):
    """The files of one good zip, as {name in the zip: bytes}."""
    top = top or f"SnowboardAnywhere-Unity-{VERSION}-{platform}"
    files = {"README.txt": README.format(version=version, commit=commit).encode(), "THIRD-PARTY-NOTICES.txt": b"notices"}
    if platform == "win":
        settings = b"\x00" * 9 + struct.pack("<i", len(version)) + version.encode() + b"\x00" * 3
        files.update({"SnowboardAnywhere.exe": b"MZ", "UnityPlayer.dll": b"MZ", "SnowboardAnywhere_Data/globalgamemanagers": settings})
    else:
        app = "SnowboardAnywhere.app/Contents/"
        files.update({app + "MacOS/SnowboardAnywhere": b"\xcf\xfa\xed\xfe", app + "Frameworks/UnityPlayer.dylib": b"\xcf\xfa\xed\xfe",
                      app + "Info.plist": plistlib.dumps({"CFBundleShortVersionString": version})})
    return {f"{top}/{name}": data for name, data in files.items()}


class CheckZipsTests(unittest.TestCase):
    def check(self, win=None, mac=None, names=None, sums=None):
        """The failures for a release folder holding these zips (good ones by default) and the sums of what it holds."""
        zips = {"win": player("win") if win is None else win, "mac": player("mac") if mac is None else mac}
        names = names or {p: f"SnowboardAnywhere-Unity-{VERSION}-{p}.zip" for p in zips}
        with tempfile.TemporaryDirectory() as folder:
            lines = []
            for platform, files in zips.items():
                path = os.path.join(folder, names[platform])
                with zipfile.ZipFile(path, "w") as z:
                    for name, data in files.items():
                        z.writestr(name, data)
                with open(path, "rb") as f:
                    lines.append(f"{hashlib.sha256(f.read()).hexdigest()}  {names[platform]}\n")
            with open(os.path.join(folder, "SHA256SUMS.txt"), "w", encoding="utf-8") as f:
                f.write("".join(lines) if sums is None else sums)
            return failures(folder, VERSION, COMMIT)

    def one(self, fails, text):
        self.assertEqual(len(fails), 1, fails)
        self.assertIn(text, fails[0])

    def test_a_good_pair_passes(self):
        self.assertEqual(self.check(), [])

    def test_a_zip_that_is_not_the_one_summed(self):
        bad = "0" * 64
        sums = "".join(f"{bad}  SnowboardAnywhere-Unity-{VERSION}-{p}.zip\n" for p in ("win", "mac"))
        fails = self.check(sums=sums)
        self.assertEqual(len(fails), 2, fails)
        self.assertIn("does not match its sum", fails[0])

    def test_names_without_unity_and_the_version(self):
        old = {"win": "SnowboardAnywhere-win.zip", "mac": "SnowboardAnywhere-mac.zip"}
        fails = self.check(names=old)
        self.assertIn("SHA256SUMS.txt lists", fails[0])
        self.assertIn(f"No SnowboardAnywhere-Unity-{VERSION}-win.zip.", fails)
        self.assertIn(f"No SnowboardAnywhere-Unity-{VERSION}-mac.zip.", fails)

    def test_a_folder_name_another_download_could_share(self):
        self.one(self.check(win=player("win", top="SnowboardAnywhere-win")), "not the one folder")

    def test_files_at_the_top_of_the_zip_as_the_browser_game_has(self):
        loose = {"SnowboardAnywhere.exe": b"MZ", "README.txt": b"", "game/index.html": b""}
        self.one(self.check(win=loose), "not the one folder")

    def test_a_readme_of_another_version(self):
        win = player("win")
        win.update({k: v for k, v in player("win", version="0.2.1").items() if k.endswith("README.txt")})
        self.one(self.check(win=win), "README.txt starts")

    def test_a_readme_of_another_commit(self):
        self.one(self.check(mac=player("mac", commit="ce6506f")), "README.txt starts")

    def test_no_notices(self):
        win = {k: v for k, v in player("win").items() if not k.endswith("NOTICES.txt")}
        self.one(self.check(win=win), "no THIRD-PARTY-NOTICES.txt")

    def test_no_unity_player(self):
        win = {k: v for k, v in player("win").items() if not k.endswith("UnityPlayer.dll")}
        self.one(self.check(win=win), "no UnityPlayer.dll")

    def test_no_mac_binary(self):
        mac = {k: v for k, v in player("mac").items() if not k.endswith("MacOS/SnowboardAnywhere")}
        self.one(self.check(mac=mac), "no SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere")

    def test_a_windows_player_built_as_another_version(self):
        win = player("win")
        win.update({k: v for k, v in player("win", version="0.2.1").items() if k.endswith("globalgamemanagers")})
        self.one(self.check(win=win), "was not built as version 0.2.2")

    def test_a_mac_player_built_as_another_version(self):
        mac = player("mac")
        mac.update({k: v for k, v in player("mac", version="0.2.1").items() if k.endswith("Info.plist")})
        self.one(self.check(mac=mac), "was not built as version 0.2.2")


if __name__ == "__main__":
    unittest.main()
