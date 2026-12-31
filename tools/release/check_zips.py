"""Checks a release's zips before anything is published (.github/workflows/release-build.yml, jobs check and publish).

Usage: python check_zips.py <folder with the two zips and SHA256SUMS.txt> <version X.Y.Z> <the built commit>

Prints every failed check as an Actions error and exits 1 when there is any. A zip must be named for Unity and the
version and hold one folder of that name, so it can't unpack into the browser game's folder or another version's. The
Mac app must also run once unpacked: its binary executable, arm64 only, and its signature intact. The menu
pictures in each must have been shot from the built commit (tools/menu_stills.mjs), and the What's new page written for the
version."""
import hashlib
import json
import os
import plistlib
import struct
import sys
import zipfile

from mac_signature import signature_failures

SUMS = "SHA256SUMS.txt"
# per OS: the player's files, relative to the zip's folder
PLAYERS = {
    "win": ["SnowboardAnywhere.exe", "UnityPlayer.dll"],
    "mac": ["SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere", "SnowboardAnywhere.app/Contents/Frameworks/UnityPlayer.dylib"],
}

# the Windows game updates itself with these (tools/release/updater.mjs)
UPDATER, UPDATE_LIST = "SnowboardAnywhere_Data/update/updater.exe", "SnowboardAnywhere_Data/update/files.txt"
# only a build made to test the updater reads this, to ask a server on the same PC for its updates; C# keeps strings as UTF-16
UPDATE_TEST = "SBA_UPDATE_FEED".encode("utf-16-le")

DATA = {"win": "SnowboardAnywhere_Data", "mac": "SnowboardAnywhere.app/Contents/Resources/Data"}


def zip_name(version, platform):
    return f"SnowboardAnywhere-Unity-{version}-{platform}.zip"


def sums_failures(folder, version):
    path = os.path.join(folder, SUMS)
    if not os.path.isfile(path):
        return [f"No {SUMS}."]
    with open(path, encoding="utf-8") as f:
        listed = dict(reversed(line.split()) for line in f if line.strip())
    wanted = sorted(zip_name(version, p) for p in PLAYERS)
    if sorted(listed) != wanted:
        return [f"{SUMS} lists {sorted(listed)}, not {wanted}."]
    fails = []
    for name, digest in listed.items():
        zip_path = os.path.join(folder, name)
        if not os.path.isfile(zip_path):
            continue  # zip_failures reports the missing zip
        with open(zip_path, "rb") as f:
            if hashlib.file_digest(f, "sha256").hexdigest() != digest:
                fails.append(f"{name} does not match its sum in {SUMS}.")
    return fails


def built_as(z, top, platform, version):
    """Whether the player carries the version: the Mac app's Info.plist, the Windows player's settings file."""
    if platform == "mac":
        plist = plistlib.loads(z.read(f"{top}/SnowboardAnywhere.app/Contents/Info.plist"))
        return plist.get("CFBundleShortVersionString") == version
    # Unity serializes the string as its byte length (int32) and then its bytes
    return struct.pack("<i", len(version)) + version.encode() in z.read(f"{top}/SnowboardAnywhere_Data/globalgamemanagers")


def mac_app_failures(z, top):
    """Why the zip's app would not start on an Apple Silicon Mac, which runs an arm64 binary only with a valid
    signature: Unity signs the app (ad hoc, also when it builds on Windows) and the zip must keep that and the mode."""
    app = f"{top}/SnowboardAnywhere.app/"
    files = {n[len(app):]: z.read(n) for n in z.namelist() if n.startswith(app) and not n.endswith("/")}
    fails = signature_failures(files)
    if not z.getinfo(f"{top}/{PLAYERS['mac'][0]}").external_attr >> 16 & 0o100:
        fails.append("The Mac app's binary lost its exec bit.")
    return fails


def menu_failures(z, name, data, commit):
    """The game's own menu pictures that were not shot from this commit; `data`: the player's data folder in the zip."""
    attract = f"{data}/StreamingAssets/attract"
    fails = []
    for slug, entry in json.loads(z.read(f"{attract}/index.json")).items():
        for shot, look in entry["engines"]["unity"]["looks"].items():
            z.getinfo(f"{attract}/{slug}/unity/{shot}.jpg")
            if not look["code"] or not commit.startswith(look["code"]):
                fails.append(f"{name}'s menu picture {slug}/{shot} was shot from {look['code']}, not {commit[:7]}.")
    return fails


def news_failures(z, name, data, version):
    """A What's new page that is not this release's (tools/release/whats_new.mjs)."""
    built = json.loads(z.read(f"{data}/StreamingAssets/whats-new.json"))["version"]
    return [] if built == version else [f"{name}'s What's new page was written for {built}, not {version}."]


def update_failures(z, top, platform):
    """What would keep the game from updating itself, or let something else than a release into it."""
    names = [n[len(top) + 1:] for n in z.namelist() if not n.endswith("/")]
    fails = [f"{n} looks for updates on its own PC: an update test build." for n in names
             if n.endswith(".dll") and "/Managed/" in n and UPDATE_TEST in z.read(f"{top}/{n}")]
    if platform == "win":
        if UPDATER not in names:
            fails.append(f"The Windows zip has no {UPDATER}.")
        listed = z.read(f"{top}/{UPDATE_LIST}").decode("utf-8").split("\n")[:-1]
        if sorted(listed) != sorted(names):
            fails.append(f"{UPDATE_LIST} is not the zip's files: {sorted(set(listed) ^ set(names))[:5]}.")
    return fails


def zip_failures(folder, version, commit, platform):
    name = zip_name(version, platform)
    top = name[:-len(".zip")]
    path = os.path.join(folder, name)
    if not os.path.isfile(path):
        return [f"No {name}."]
    fails = []
    with zipfile.ZipFile(path) as z:
        names = set(z.namelist())
        tops = sorted({n.split("/")[0] for n in names})
        if tops != [top]:
            return [f"{name} holds {tops[:5]} at its top, not the one folder {top}."]
        for file in PLAYERS[platform]:
            if f"{top}/{file}" not in names:
                fails.append(f"{name} has no {file}: not the Unity player.")
        if f"{top}/THIRD-PARTY-NOTICES.txt" not in names:
            fails.append(f"{name} has no THIRD-PARTY-NOTICES.txt.")
        first = f"SnowboardAnywhere {version} (Unity build, from commit {commit[:7]})"
        readme = z.read(f"{top}/README.txt").decode("utf-8").splitlines()[0] if f"{top}/README.txt" in names else None
        if readme != first:
            fails.append(f"{name}'s README.txt starts '{readme}', not '{first}'.")
        try:
            if not built_as(z, top, platform, version):
                fails.append(f"The player in {name} was not built as version {version}.")
            if f"{top}/{PLAYERS['mac'][0]}" in names:
                fails += mac_app_failures(z, top)
            fails += update_failures(z, top, platform)
            fails += menu_failures(z, name, f"{top}/{DATA[platform]}", commit)
            fails += news_failures(z, name, f"{top}/{DATA[platform]}", version)
        except KeyError as e:
            fails.append(f"{name}: {e.args[0]}")
    return fails


def failures(folder, version, commit):
    fails = sums_failures(folder, version)
    for platform in PLAYERS:
        fails += zip_failures(folder, version, commit, platform)
    return fails


if __name__ == "__main__":
    found = failures(*sys.argv[1:])
    for failure in found:
        print(f"::error::{failure}")
    if not found:
        print(f"The zips are the Unity players of {sys.argv[2]} at {sys.argv[3][:7]}.")
    sys.exit(1 if found else 0)
