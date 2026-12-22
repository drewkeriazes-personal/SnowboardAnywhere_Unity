"""Temporary: breaks the published Mac zip one way at a time and compares check_zips.py with Apple's codesign (on a Mac)."""
import os
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile

from check_zips import zip_failures

SRC, COMMIT = sys.argv[1:]
TOP = "SnowboardAnywhere-Unity-0.3.31-mac"
APP = TOP + "/SnowboardAnywhere.app/"
C = APP + "Contents/"
MAIN, LIB, MONO = C + "MacOS/SnowboardAnywhere", C + "Frameworks/UnityPlayer.dylib", C + "Frameworks/libmono-native.dylib"
BURST, DLL = C + "PlugIns/lib_burst_generated.bundle", C + "Resources/Data/Managed/Assembly-CSharp.dll"
INFO, SEALS = C + "Info.plist", C + "_CodeSignature/CodeResources"
with zipfile.ZipFile(SRC) as z:
    GOOD = {i.filename: (z.read(i), i.external_attr) for i in z.infolist()}


def flip(name, at):
    def change(f):
        data = bytearray(f[name][0])
        data[at] ^= 1
        f[name] = (bytes(data), f[name][1])
    return change


def put(name, make):
    def change(f):
        old = f.get(name, (b"", 0o100644 << 16))
        f[name] = (make(old[0]), old[1])
    return change


def mode(f):
    f[MAIN] = (f[MAIN][0], 0o100644 << 16)


def unsigned(data):
    at = data.index(struct.pack("<2I", 0x1D, 16))
    return data[:at] + struct.pack("<I", 0x26) + data[at + 4:]


CASES = {
    "as published": (lambda f: None, True),
    "main binary, a code byte": (flip(MAIN, 0x4000), False),
    "main binary, a header byte": (flip(MAIN, 0x300), False),
    "UnityPlayer.dylib, a code byte": (flip(LIB, 0x100000), False),
    "burst bundle, a code byte": (flip(BURST, 0x8000), False),
    "main binary's signature stripped": (put(MAIN, unsigned), False),
    "a byte after the main binary's signature": (put(MAIN, lambda d: d + b"\0"), False),
    "UnityPlayer.dylib truncated": (put(LIB, lambda d: d[:-4096]), False),
    "a library swapped for another signed one": (lambda f: f.update({LIB: (f[MONO][0], f[LIB][1])}), False),
    "a managed DLL's byte": (flip(DLL, 0x400), False),
    "a DLL missing": (lambda f: f.pop(DLL), False),
    "Info.plist edited": (put(INFO, lambda d: d.replace(b"0.3.31", b"0.3.32")), False),
    "CodeResources edited": (put(SEALS, lambda d: d.replace(b"level0", b"level9")), False),
    "CodeResources missing": (lambda f: f.pop(SEALS), False),
    "an extra file in Resources": (put(C + "Resources/extra.txt", lambda d: b"x"), False),
    "an extra file in Frameworks": (put(C + "Frameworks/extra.txt", lambda d: b"x"), False),
    "an extra file beside Contents": (put(APP + "extra.txt", lambda d: b"x"), False),
    "exec bit lost": (mode, False),
}


def apple(path, folder):
    """The deleted mac-check job's step."""
    subprocess.run(["ditto", "-x", "-k", path, folder], check=True)
    app, main = os.path.join(folder, APP), os.path.join(folder, MAIN)
    if not os.access(main, os.X_OK):
        return ["exec bit"]
    archs = subprocess.run(["lipo", "-archs", main], capture_output=True, text=True).stdout.strip()
    if archs != "arm64":
        return [f"archs {archs}"]
    r = subprocess.run(["codesign", "--verify", "--deep", "--strict", "--verbose=2", app], capture_output=True, text=True)
    lines = [re.sub(r"\S*/SnowboardAnywhere\.app", "app", x) for x in r.stderr.splitlines() if not x.startswith("--")]
    return lines if r.returncode else []


bad = 0
for name, (change, good) in CASES.items():
    files = dict(GOOD)
    change(files)
    work = tempfile.mkdtemp()
    path = os.path.join(work, TOP + ".zip")
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=1) as z:
        for n, (data, attr) in files.items():
            info = zipfile.ZipInfo(n)
            info.external_attr, info.create_system = attr, 3
            z.writestr(info, data, zipfile.ZIP_DEFLATED, 1)
    ours = zip_failures(work, "0.3.31", COMMIT, "mac")
    agree = (not ours) == good
    print(f"{name}\n  ours:  {'PASS' if not ours else 'FAIL ' + ' | '.join(ours)}")
    if sys.platform == "darwin":
        theirs = apple(path, os.path.join(work, "out"))
        print(f"  apple: {'PASS' if not theirs else 'FAIL ' + ' | '.join(theirs)}")
        agree = agree and bool(ours) == bool(theirs)
    print(f"  {'as expected' if agree else 'MISMATCH'}", flush=True)
    bad += not agree
    shutil.rmtree(work)
print(f"{len(CASES)} cases, {bad} mismatches")
sys.exit(bool(bad))
