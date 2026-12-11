"""FEAT-465 (U-91): TS above, Unity below, for every Unity eye still that has a TS twin.

python tools/side_stacks.py <unity pack dir> <ts pack dir>
  <unity pack dir>  docs/compare/unity/<pack> (tools/unity_spots.mjs output: <spot>/eye-<view>.jpg)
  <ts pack dir>     a TS shoot_spots.mjs folder: <spot>/ts-eye-<view>.jpg (unity_spots.mjs --ts-shoot), else <spot>/eye-<view>.jpg
Writes <unity pack dir>/<spot>/side-<view>.jpg (each still at half the TS still's size, quality 90, as the Phase 4 PRs
made them by hand) and <unity pack dir>/diff.json, and prints one line per view. The difference is the mean absolute
RGB difference (0 to 255) of the two half-size stills, the PNGs when both are there (lossless), else the JPEGs: one
number to see which views moved between runs, not a likeness score (TS has trees, sky and snow Unity does not yet).
Each diff.json row names the pack build each game shot, from <unity pack dir>/pack.json (unity_spots.mjs writes it when
it shoots); a side it has no record of reads "not recorded", as with TS stills shot elsewhere.
"""
import json
import os
import sys

from PIL import Image, ImageChops, ImageStat


def still(folder, names):
    """the first of names in folder, PNG before JPEG; None if none is there"""
    for n in names:
        for ext in (".png", ".jpg"):
            p = os.path.join(folder, n + ext)
            if os.path.isfile(p):
                return p
    return None


def main(unity_dir, ts_dir):
    rows = []
    shot = {}
    if os.path.isfile(os.path.join(unity_dir, "pack.json")):
        with open(os.path.join(unity_dir, "pack.json"), encoding="utf-8") as fh:
            shot = json.load(fh)
    for spot in sorted(os.listdir(unity_dir)):
        sd = os.path.join(unity_dir, spot)
        if not os.path.isdir(sd):
            continue
        for f in sorted(os.listdir(sd)):
            if not (f.startswith("eye-") and f.endswith(".jpg")):
                continue
            view = f[len("eye-"):-len(".jpg")]
            mine = still(sd, ["eye-" + view])
            ts = still(os.path.join(ts_dir, spot), ["ts-eye-" + view, "eye-" + view])
            if ts is None or os.path.samefile(ts, mine):
                print(f"{spot}/{view}: no TS still in {os.path.join(ts_dir, spot)}, skipped")
                continue
            a = Image.open(ts).convert("RGB")
            w, h = a.width // 2, a.height // 2
            a = a.resize((w, h), Image.LANCZOS)
            b = Image.open(mine).convert("RGB").resize((w, h), Image.LANCZOS)
            side = Image.new("RGB", (w, h * 2))
            side.paste(a, (0, 0))
            side.paste(b, (0, h))
            side.save(os.path.join(sd, f"side-{view}.jpg"), quality=90)
            diff = round(sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3, 2)
            pack = {side: shot.get(spot, {}).get(side, "not recorded") for side in ("unity", "ts")}
            rows.append({"spot": spot, "view": view, "diff": diff, "ts": os.path.relpath(ts, ts_dir).replace("\\", "/"),
                         "pack": pack})
            print(f"{spot}/{view}: diff {diff}")
    with open(os.path.join(unity_dir, "diff.json"), "w", encoding="utf-8") as fh:
        json.dump({"metric": "mean absolute RGB difference, 0 to 255, half size", "views": rows}, fh, indent=1)
    print(f"{len(rows)} side stacks; {os.path.join(unity_dir, 'diff.json')}")
    return 0 if rows else 1


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    sys.exit(main(sys.argv[1], sys.argv[2]))
