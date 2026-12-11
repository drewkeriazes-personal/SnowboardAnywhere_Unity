"""Checks a release's zips before anything is published (.github/workflows/release-build.yml, jobs check and publish).

Usage: python check_zips.py <folder with the two zips and SHA256SUMS.txt> <version X.Y.Z> <the built commit>

Every failed check is printed as an Actions error naming it, and the exit code is 1 when there is any. The checks: the
sums file lists the two zips and matches them; each zip is named SnowboardAnywhere-Unity-<version>-<os>.zip and holds
one folder of that name (so it can't unpack into the browser game's folder or another version's); that folder has the
Unity player, a README.txt of this version and commit, and THIRD-PARTY-NOTICES.txt; and the players themselves carry
the version, which package.mjs writes into the build."""
import hashlib
import os
import plistlib
import struct
import sys
import zipfile

SUMS = "SHA256SUMS.txt"
# per OS: the player's files, relative to the zip's folder
PLAYERS = {
    "win": ["SnowboardAnywhere.exe", "UnityPlayer.dll"],
    "mac": ["SnowboardAnywhere.app/Contents/MacOS/SnowboardAnywhere", "SnowboardAnywhere.app/Contents/Frameworks/UnityPlayer.dylib"],
}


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
