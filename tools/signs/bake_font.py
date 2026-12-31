"""Bake the signs' lettering: Barlow SemiBold and the trail symbols as one distance-field atlas.

    python tools/signs/bake_font.py            (Pillow and numpy)

Writes SignFont.png (one channel, 0.5 on a shape's edge) and SignFont.json (where each glyph is, in ems, y up from the
baseline) into unity/Assets/Game/Props/Resources/. The font is the menus' own file (UI/Fonts, SIL Open Font License).
A new glyph: add it here, run, commit both files.
"""
import json
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = pathlib.Path(__file__).resolve().parents[2]
FONT = ROOT / "unity/Assets/Game/UI/Fonts/barlow-600.ttf"
OUT = ROOT / "unity/Assets/Game/Props/Resources"
EM = 64  # texels an em
FINE = 6  # how much finer a shape is drawn before its distances are measured
SPREAD = 8  # texels from an edge to the field's end
SIDE = 1024
LETTERS = "".join(chr(c) for c in [*range(0x21, 0x7F), *range(0xC0, 0x180)]) + "\u2019\u2018\u201c\u201d\u2013\u2014"
BOX = 1.0  # the symbols' own square, ems


def nearest(inside):
    """each cell's distance (cells) to the nearest one that is `inside`"""
    big = 1e9
    f = np.where(inside, 0.0, big)
    for _ in range(2):
        n = f.shape[1]
        gap = (np.arange(n)[:, None] - np.arange(n)[None, :]) ** 2
        f = np.stack([(row[None, :] + gap).min(1) for row in f]).T
    return np.sqrt(np.minimum(f, big))


def field(shape):
    """a shape drawn FINE times too large, as a distance field at the atlas's own size"""
    on = np.asarray(shape) > 127
    d = nearest(~on) - nearest(on)
    d = (d - np.sign(d) * 0.5) / FINE
    h, w = d.shape
    d = d.reshape(h // FINE, FINE, w // FINE, FINE).mean((1, 3))
    return np.clip(np.round((d / (2 * SPREAD) + 0.5) * 255), 0, 255).astype(np.uint8)


def canvas(w, h):
    return Image.new("L", ((w + 2 * SPREAD) * FINE, (h + 2 * SPREAD) * FINE), 0)


def letter(font, c):
    x0, y0, x1, y1 = font.getbbox(c, anchor="ls")
    left, top = int(np.floor(x0 / FINE)), int(np.floor(y0 / FINE))
    w, h = int(np.ceil(x1 / FINE)) - left, int(np.ceil(y1 / FINE)) - top
    im = canvas(w, h)
    ImageDraw.Draw(im).text(((SPREAD - left) * FINE, (SPREAD - top) * FINE), c, 255, font, anchor="ls")
    return field(im), left - SPREAD, -(top + h) - SPREAD


def symbols():
    """name to polygons in a unit square, y up"""
    def ring(cx, cy, r, n=96):
        a = np.linspace(0, 2 * np.pi, n, endpoint=False)
        return [(cx + r * np.cos(t), cy + r * np.sin(t)) for t in a]

    def rounded(lo, hi, r):
        out = []
        for cx, cy, q in ((hi - r, hi - r, 0), (lo + r, hi - r, 1), (lo + r, lo + r, 2), (hi - r, lo + r, 3)):
            a = np.linspace(q, q + 1, 13) * np.pi / 2
            out += [(cx + r * np.cos(t), cy + r * np.sin(t)) for t in a]
        return out

    def pill(x0, x1, cy, r):
        a = np.linspace(-0.5, 0.5, 49) * np.pi
        right = [(x1 - r + r * np.cos(t), cy + r * np.sin(t)) for t in a]
        return right + [(x0 + x1 - x, 2 * cy - y) for x, y in right]

    def diamond(cx, cy, wide, high):
        return [(cx, cy + high), (cx + wide, cy), (cx, cy - high), (cx - wide, cy)]

    def mark():
        """the gateway's own mark: a diamond with a mountain cut out of it"""
        above = [(0, 1), (1, 0), (.778, -.222), (.36, .3), (.12, .06), (-.18, .42), (-.744, -.256), (-1, 0)]
        below = [(-.7, -.3), (.7, -.3), (0, -1)]
        return [[(0.5 + 0.5 * x, 0.5 + 0.5 * y) for x, y in p] for p in (above, below)]

    def stroke(points, wide):
        """a line of round-ended bars through `points`"""
        out, r = [], wide / 2
        for (x0, y0), (x1, y1) in zip(points, points[1:]):
            a = np.arctan2(y1 - y0, x1 - x0) + np.linspace(-0.5, 0.5, 25) * np.pi
            out.append([(x1 + r * np.cos(t), y1 + r * np.sin(t)) for t in a] + [(x0 - r * np.cos(t), y0 - r * np.sin(t)) for t in a])
        return out

    def point(x, y, degrees, size):
        """an arrow's head, `size` from its back to its point"""
        a = np.radians(degrees)
        (fx, fy), half = (np.cos(a) * size, np.sin(a) * size), 0.85
        return [(x + fx, y + fy), (x - fy * half, y + fx * half), (x + fy * half, y - fx * half)]

    def seated():
        """a rider on a chair, facing right"""
        return [*stroke([(.14, .98), (.14, .36), (.5, .36)], .05), ring(.33, .8, .095), *stroke([(.3, .62), (.3, .48)], .15),
                *stroke([(.3, .46), (.55, .46)], .12), *stroke([(.55, .46), (.57, .24)], .1)]

    def raise_bar():
        a = np.radians(np.linspace(-14, 9, 17))
        sweep = [(.17 + .68 * np.cos(t), .6 + .68 * np.sin(t)) for t in a]
        return [*seated(), *stroke([(.33, .62), (.52, .7)], .07), *stroke([(.17, .6), (.7, .8)], .05), *stroke(sweep, .06),
                point(*sweep[-1], 104, .12)]

    def tips_up():
        return [*seated(), *stroke([(.36, .12), (.78, .17), (.93, .27)], .06), *stroke([(.8, .42), (.8, .6)], .09), point(.8, .58, 90, .17)]

    def stand_up():
        return [ring(.3, .88, .09), *stroke([(.28, .7), (.31, .52)], .15), *stroke([(.31, .5), (.42, .34), (.36, .15)], .11),
                *stroke([(.32, .7), (.5, .6)], .07), *stroke([(.14, .08), (.6, .08), (.72, .16)], .06), *stroke([(.62, .42), (.8, .42)], .09),
                point(.79, .42, 0, .17)]

    def outline(outer, inner):
        """one shape with the other cut out of it, joined by a cut of no width"""
        return [[*outer, outer[0], inner[0], *inner[:0:-1], inner[0]]]

    return {
        "raisebar": raise_bar(), "tipsup": tips_up(), "standup": stand_up(),
        "ring": outline(ring(.5, .5, .5), ring(.5, .5, .445)),
        "frame": outline(rounded(0, 1, .16), rounded(.05, .95, .11)),
        "mark": mark(),
        "tile": [rounded(0, 1, 0.16)],
        "arrow": [[(0.5, 0.96), (0.9, 0.52), (0.62, 0.52), (0.62, 0.06), (0.38, 0.06), (0.38, 0.52), (0.1, 0.52)]],
        "oval": [pill(0.02, 0.98, 0.5, 0.24)],
        "circle": [ring(0.5, 0.5, 0.42)],
        "square": [rounded(0.12, 0.88, 0.02)],
        "diamond": [diamond(0.5, 0.5, 0.36, 0.48)],
        "diamonds": [diamond(0.26, 0.5, 0.24, 0.4), diamond(0.74, 0.5, 0.24, 0.4)],
    }


def drawn(polygons):
    n = int(EM * BOX)
    im = canvas(n, n)
    pen = ImageDraw.Draw(im)
    for p in polygons:
        pen.polygon([((SPREAD + x * n) * FINE, (SPREAD + (1 - y) * n) * FINE) for x, y in p], fill=255)
    return field(im), -SPREAD, -SPREAD


def pack(glyphs):
    """the glyphs in rows, tallest first; name to its corner"""
    atlas = np.zeros((SIDE, SIDE), np.uint8)
    at, x, y, row = {}, 0, 0, 0
    for name, (px, _, _) in sorted(glyphs.items(), key=lambda g: (-g[1][0].shape[0], g[0])):
        h, w = px.shape
        if x + w > SIDE:
            x, y, row = 0, y + row, 0
        if y + h > SIDE:
            raise SystemExit("the atlas is full: a larger SIDE or fewer letters")
        atlas[y:y + h, x:x + w] = px
        at[name] = (x, y)
        x, row = x + w, max(row, h)
    return atlas, at, y + row


def main():
    font = ImageFont.truetype(str(FONT), EM * FINE)
    em = EM * FINE
    none = bytes(font.getmask("\uffff"))
    have = [c for c in LETTERS if bytes(font.getmask(c)) != none]
    glyphs = {c: letter(font, c) for c in have}
    glyphs.update({n: drawn(p) for n, p in symbols().items()})
    atlas, at, used = pack(glyphs)
    advance = {c: font.getlength(c) / em for c in [" ", *have]}
    out = {
        "side": SIDE, "em": EM, "spread": SPREAD, "capHeight": round(-font.getbbox("H", anchor="ls")[1] / em, 4),
        "space": round(advance[" "], 4),
        "glyphs": {n: [*at[n], px.shape[1], px.shape[0], left, low, round(advance.get(n, BOX), 4)]
                   for n, (px, left, low) in sorted(glyphs.items())},
    }
    OUT.mkdir(parents=True, exist_ok=True)
    Image.fromarray(atlas).save(OUT / "SignFont.png", optimize=True)
    (OUT / "SignFont.json").write_text(json.dumps(out, separators=(",", ":"), ensure_ascii=True) + "\n", encoding="utf-8")
    print(f"{len(have)} letters, {used} of {SIDE} rows used")


if __name__ == "__main__":
    main()
