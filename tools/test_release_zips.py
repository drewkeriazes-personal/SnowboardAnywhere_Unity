"""Tests for tools/release/check_zips.py: each check on the release zips fails for its own fault and no other."""
import hashlib
import json
import os
import plistlib
import struct
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "release"))
from check_zips import UPDATE_LIST, failures  # noqa: E402
from mac_signature import sha256  # noqa: E402

VERSION, COMMIT = "0.2.2", "c371531167db4770c01c2226b2e6d11821dbaadd"
README = "SnowboardAnywhere {version} (Unity build, from commit {commit})\r\n====\r\n"

APP = f"SnowboardAnywhere-Unity-{VERSION}-mac/SnowboardAnywhere.app/Contents/"
MAIN, DYLIB, DATA = APP + "MacOS/SnowboardAnywhere", APP + "Frameworks/UnityPlayer.dylib", APP + "Resources/Data/level0"
INFO, SEALS = APP + "Info.plist", APP + "_CodeSignature/CodeResources"
PAGE = 4096
ATTRACT = "StreamingAssets/attract/"
NEWS = "StreamingAssets/whats-new.json"


def pictures(code=COMMIT[:16]):
    """The player's own menu picture and its record, in its data folder."""
    looks = {"back-bowls": {"code": code}}
    return {ATTRACT + "index.json": json.dumps({"vail": {"engines": {"unity": {"looks": looks}}}}).encode(),
            ATTRACT + "vail/unity/back-bowls.jpg": b"jpg", NEWS: json.dumps({"version": VERSION, "releases": []}).encode()}


def signed(sealed=(), text=b"code", cpu=0x0100000C, flags=2, hash_type=2, covers=None, pages=None):
    """A small Mach-O signed ad hoc as Unity's are, and its cdhash. `sealed`: what special slots 1, 2, ... cover."""
    code = struct.pack("<8I", 0xFEEDFACF, cpu, 0, 2, 1, 16, 0, 0)
    start = 2 * PAGE + 16
    covers = start if covers is None else covers
    pages = -(-covers // PAGE) if pages is None else pages
    size = 20 + 44 + 32 * (len(sealed) + pages)
    code = (code + struct.pack("<4I", 0x1D, 16, start, size) + text).ljust(start, b"\0")
    hashes = [sha256(data) if data else bytes(32) for data in reversed(sealed)]
    hashes += [sha256(code[i * PAGE:min((i + 1) * PAGE, covers)]) for i in range(pages)]
    directory = struct.pack(">9I4BI", 0xFADE0C02, size - 20, 0x20001, flags, 44 + 32 * len(sealed), 44, len(sealed), pages,
                            covers, 32, hash_type, 0, 12, 0) + b"".join(hashes)
    return code + struct.pack(">5I", 0xFADE0CC0, size, 1, 0, 20) + directory, sha256(directory)[:20]


def mac_app(info, main=None, **dylib):
    """The files of a signed app: a library and a data file listed in CodeResources, which the binary seals."""
    library, cdhash = signed(**dylib)
    data = {"Resources/Data/" + name: held for name, held in {"level0": b"terrain", **pictures()}.items()}
    seals = plistlib.dumps({"files2": {"Frameworks/UnityPlayer.dylib": {"cdhash": cdhash},
                                       **{name: {"hash2": sha256(held)} for name, held in data.items()}}})
    return {MAIN: signed([info, None, seals], **(main or {}))[0], DYLIB: library, INFO: info, SEALS: seals,
            **{APP + name: held for name, held in data.items()}}


def player(platform, version=VERSION, commit=COMMIT[:7], top=None):
    """The files of one good zip, as {name in the zip: bytes}."""
    top = top or f"SnowboardAnywhere-Unity-{VERSION}-{platform}"
    files = {"README.txt": README.format(version=version, commit=commit).encode(), "THIRD-PARTY-NOTICES.txt": b"notices"}
    if platform == "win":
        app = {}
        settings = b"\x00" * 9 + struct.pack("<i", len(version)) + version.encode() + b"\x00" * 3
        files.update({"SnowboardAnywhere.exe": b"MZ", "UnityPlayer.dll": b"MZ", "SnowboardAnywhere_Data/globalgamemanagers": settings})
        files.update({"SnowboardAnywhere_Data/" + name: data for name, data in pictures().items()})
        files.update({"SnowboardAnywhere_Data/Managed/Game.dll": b"MZ", "SnowboardAnywhere_Data/update/updater.exe": b"MZ"})
        files[UPDATE_LIST] = "".join(f"{name}\n" for name in [*files, UPDATE_LIST]).encode()
    else:
        app = mac_app(plistlib.dumps({"CFBundleShortVersionString": version}))
    return {f"{top}/{name}": data for name, data in files.items()} | app


def without(files, ending):
    """The Windows zip's files less the ones with this ending, its update list too."""
    left = {name: data for name, data in files.items() if not name.endswith(ending)}
    listed = next(name for name in left if name.endswith(UPDATE_LIST))
    left[listed] = "".join(f"{name.split('/', 1)[1]}\n" for name in left).encode()
    return left


class CheckZipsTests(unittest.TestCase):
    def check(self, win=None, mac=None, names=None, sums=None, mode=0o100755):
        """The failures for a release folder holding these zips (good ones by default) and the sums of what it holds."""
        zips = {"win": player("win") if win is None else win, "mac": player("mac") if mac is None else mac}
        names = names or {p: f"SnowboardAnywhere-Unity-{VERSION}-{p}.zip" for p in zips}
        with tempfile.TemporaryDirectory() as folder:
            lines = []
            for platform, files in zips.items():
                path = os.path.join(folder, names[platform])
                with zipfile.ZipFile(path, "w") as z:
                    for name, data in files.items():
                        entry = zipfile.ZipInfo(name)
                        entry.external_attr = mode << 16
                        z.writestr(entry, data)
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

    def test_a_windows_zip_that_cannot_update_itself(self):
        self.one(self.check(win=without(player("win"), "updater.exe")), "has no SnowboardAnywhere_Data/update/updater.exe")

    def test_a_file_missing_from_the_update_list(self):
        win = player("win")
        win[f"SnowboardAnywhere-Unity-{VERSION}-win/D3D12/D3D12Core.dll"] = b"MZ"
        self.one(self.check(win=win), "D3D12/D3D12Core.dll")

    def test_an_update_test_build(self):
        win = player("win")
        win[f"SnowboardAnywhere-Unity-{VERSION}-win/SnowboardAnywhere_Data/Managed/Game.dll"] = "SBA_UPDATE_FEED".encode("utf-16-le")
        self.one(self.check(win=win), "an update test build")

    def test_a_whats_new_page_of_another_build(self):
        win = player("win")
        page = f"SnowboardAnywhere-Unity-{VERSION}-win/SnowboardAnywhere_Data/{NEWS}"
        win[page] = b'{"version": null, "releases": []}'
        self.one(self.check(win=win), "What's new page was written for None, not 0.2.2")
        self.one(self.check(win=without(player("win"), NEWS)), NEWS)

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

    def test_a_menu_picture_of_an_older_commit(self):
        win = player("win")
        win.update({f"SnowboardAnywhere-Unity-{VERSION}-win/SnowboardAnywhere_Data/{n}": d for n, d in pictures("dc500e77fc8fab66").items()})
        self.one(self.check(win=win), "vail/back-bowls was shot from dc500e77fc8fab66, not c371531")

    def test_no_menu_picture(self):
        win = without(player("win"), f"{ATTRACT}vail/unity/back-bowls.jpg")
        self.one(self.check(win=win), "back-bowls.jpg")

    def test_no_notices(self):
        win = without(player("win"), "NOTICES.txt")
        self.one(self.check(win=win), "no THIRD-PARTY-NOTICES.txt")

    def test_no_unity_player(self):
        win = without(player("win"), "UnityPlayer.dll")
        self.one(self.check(win=win), "no UnityPlayer.dll")

    def test_no_mac_binary(self):
        mac = {k: v for k, v in player("mac").items() if k != MAIN}
        self.one(self.check(mac=mac), "no SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere")

    def test_a_windows_player_built_as_another_version(self):
        win = player("win")
        win.update({k: v for k, v in player("win", version="0.2.1").items() if k.endswith("globalgamemanagers")})
        self.one(self.check(win=win), "was not built as version 0.2.2")

    def test_a_mac_player_built_as_another_version(self):
        mac = player("mac") | mac_app(plistlib.dumps({"CFBundleShortVersionString": "0.2.1"}))
        self.one(self.check(mac=mac), "was not built as version 0.2.2")

    def broken(self, name, data, text):
        """The good Mac zip with one file's bytes replaced fails with only this message."""
        self.one(self.check(mac=player("mac") | {name: data}), text)

    def app(self, text, **parts):
        """An app signed another way fails with only this message."""
        info = player("mac")[INFO]
        self.one(self.check(mac=player("mac") | mac_app(info, **parts)), text)

    def test_a_mac_binary_without_its_exec_bit(self):
        self.one(self.check(mode=0o100644), "lost its exec bit")

    def test_changed_code(self):
        for name in (MAIN, DYLIB):
            for at in (100, 2 * PAGE + 8):   # the first page and the last, partial one
                code = bytearray(player("mac")[name])
                code[at] ^= 1
                self.broken(name, bytes(code), f"{name[len(APP):]} was changed after it was signed")

    def test_a_changed_info_plist(self):
        info = plistlib.dumps({"CFBundleShortVersionString": VERSION, "LSMinimumSystemVersion": "99"})
        self.broken(INFO, info, "does not match what it seals (slot 1)")

    def test_a_changed_seal_list(self):
        self.broken(SEALS, plistlib.dumps({"files2": {}}), "does not match what it seals (slot 3)")

    def test_a_changed_data_file(self):
        self.broken(DATA, b"other", "level0 is not the one that was signed")

    def test_a_library_swapped_for_another_signed_one(self):
        self.broken(DYLIB, signed(text=b"other")[0], "UnityPlayer.dylib is not the one that was signed")

    def test_a_missing_file(self):
        for name in (DATA, SEALS):
            mac = {k: v for k, v in player("mac").items() if k != name}
            self.one(self.check(mac=mac), f"has no Contents/{name[len(APP):]}")

    def test_a_file_the_signature_does_not_list(self):
        for name in (APP + "Resources/extra", APP.replace("Contents/", "") + "extra"):
            self.broken(name, b"", "which its signature does not list")

    def test_an_unsigned_or_unreadable_binary(self):
        code = player("mac")[MAIN]
        self.broken(MAIN, code[:32] + struct.pack("<I", 0x26) + code[36:], "is not signed.")
        self.broken(MAIN, code + b"\0", "does not end with its signature")
        self.broken(MAIN, code.replace(struct.pack(">I", 0xFADE0CC0), bytes(4)), "no readable signature")
        self.broken(MAIN, code[:20], "requires a buffer")

    def test_a_binary_that_is_not_arm64_only(self):
        self.app("MacOS/SnowboardAnywhere is not arm64 only", main={"cpu": 0x01000007})
        self.broken(MAIN, struct.pack(">I", 0xCAFEBABE) + player("mac")[MAIN][4:], "is not arm64 only")

    def test_a_signature_that_is_not_ad_hoc(self):
        for main in ({"flags": 0}, {"hash_type": 1}):
            self.app("MacOS/SnowboardAnywhere is not signed ad hoc", main=main)

    def test_code_past_what_the_signature_covers(self):
        self.app("MacOS/SnowboardAnywhere has code its signature does not cover", main={"covers": 2 * PAGE})
        self.app("MacOS/SnowboardAnywhere was changed after it was signed", main={"pages": 0})
        code = bytearray(player("mac")[MAIN])
        struct.pack_into(">I", code, 2 * PAGE + 16 + 20 + 28, 4)  # the page count, one more than there are hashes
        self.broken(MAIN, bytes(code), "MacOS/SnowboardAnywhere was changed after it was signed")

    def test_a_binary_that_does_not_seal_the_app(self):
        self.broken(MAIN, signed()[0], "leaves slots [1, 3] unsealed")


if __name__ == "__main__":
    unittest.main()
