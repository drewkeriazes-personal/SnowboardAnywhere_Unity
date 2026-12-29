"""Draw a resort's trail signs over its forest, runs and lifts.
    dotnet run --project dotnet/SnowboardAnywhere.BuiltPreview -- <packs> <out> --signs vail
    python tools/signs/map.py <packs>/vail <out>/signs-vail.tsv <map.jpg>"""
import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

METRES = 4  # a pixel
RUN = {"novice": "#2f9e4f", "easy": "#2f9e4f", "intermediate": "#2f6fd0", "advanced": "#222222", "expert": "#222222"}
SIGN = {"LiftTop": "#7a2fd0", "Split": "#e2701a", "RunTop": "#d02f6f", "None": "#888888"}
SAYS = {"LiftTop": "at a lift's top", "Split": "above a split", "RunTop": "at a run's top", "None": "no clear place, so not stood"}


def main(pack, listing, out):
    pack = Path(pack)
    meta = json.loads((pack / "meta.json").read_text())
    runs = json.loads((pack / "features.json").read_text(encoding="utf-8"))
    rows = [line.split("\t") for line in Path(listing).read_text(encoding="utf-8").splitlines()]
    rows = [r for r in rows if r[0] != "OffMap"]
    area, c = meta["bounds"], meta["canopy"]
    xs = [p[0] for r in runs["runs"] for p in r["points"]]
    ys = [p[1] for r in runs["runs"] for p in r["points"]]
    west, east = max(area["minX"], min(xs) - 200), min(area["maxX"], max(xs) + 200)
    south, north = max(area["minY"], min(ys) - 200), min(area["maxY"], max(ys) + 200)
    at = lambda x, y: ((x - west) / METRES, (north - y) / METRES)
    size = (int((east - west) / METRES), int((north - south) / METRES))
    trees = Image.open(pack / c["file"]).convert("L")
    top = c["minY"] + c["h"] * c["res"]
    box = ((west - c["minX"]) / c["res"], (top - north) / c["res"], (east - c["minX"]) / c["res"], (top - south) / c["res"])
    shade = trees.resize(size, Image.BILINEAR, box=box)
    img = Image.composite(Image.new("RGB", size, "#c3d3c5"), Image.new("RGB", size, "#fbfcfd"), shade)
    d = ImageDraw.Draw(img)
    for r in runs["runs"]:
        if not r.get("area"):
            d.line([at(p[0], p[1]) for p in r["points"]], fill=RUN.get(r.get("difficulty"), "#999999"), width=2)
    for lift in runs["lifts"]:
        d.line([at(p[0], p[1]) for p in lift["stations"]], fill="#a08030", width=1)
    for kind, x, y, *_ in rows:
        u, v = at(float(x), float(y))
        d.ellipse((u - 6, v - 6, u + 6, v + 6), fill=SIGN[kind], outline="white", width=2)
    font = ImageFont.load_default(26)
    lines = [(None, f"{meta['name']}: {len(rows)} trail signs by the rule")]
    lines += [(k, f"{sum(r[0] == k for r in rows)} {SAYS[k]}") for k in SIGN]
    under = size[1] - 60 - 40 * len(lines)  # bottom left: Vail has no runs there
    d.rectangle((16, under, 560, under + 20 + 40 * len(lines)), fill="white", outline="#444444")
    for i, (kind, text) in enumerate(lines):
        y = under + 10 + 40 * i
        if kind:
            d.ellipse((32, y + 6, 52, y + 26), fill=SIGN[kind])
        d.text((64 if kind else 32, y), text, fill="#111111", font=font)
    img.save(out, quality=82)
    print(f"{out}: {size[0]}x{size[1]}")


if __name__ == "__main__":
    main(*sys.argv[1:4])
