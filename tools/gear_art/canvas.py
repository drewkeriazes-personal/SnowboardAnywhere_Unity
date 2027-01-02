"""
A board to draw on, in millimetres: x from the nose to the tail, y from the middle line. Its top is seen from above (minus y
the toe edge of a regular board), its base from below (minus y the heel edge). Each side has its colour, how much of the
outfit's colour is laid over it, how smooth it is and its relief; save() writes the three pictures RiderKit.hlsl reads, laid
out as outline.py's mesh is mapped.
"""
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from outline import ACROSS, BASE, EDGE, TOP, WALL, Shape

WIDE = 2048
FONT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "unity", "Assets", "Game", "UI", "Fonts", "barlow-condensed-700.ttf")
OVER = 3  # drawn this many times larger, then brought down
# our mark, two peaks, in units of its own height
MARK = [(-1, -1), (-.35, .75), (-.05, .05), (.25, .95), (1, -1)]


def rgb(c):
    return tuple(int(c[i:i + 2], 16) for i in (1, 3, 5)) if isinstance(c, str) else c


def curve(points, closed=True, steps=12):
    """a smooth line through the points (Catmull-Rom)"""
    p = np.asarray(points, float)
    n, out = len(p), []
    for i in range(n if closed else n - 1):
        a, b, c, d = (p[k % n] if closed else p[min(max(k, 0), n - 1)] for k in (i - 1, i, i + 1, i + 2))
        for t in np.linspace(0, 1, steps, endpoint=False):
            out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    if not closed:
        out.append(p[-1])
    return np.array(out)


def ring(x, y, r, ry=None, turn=0.0, n=64):
    a = np.linspace(0, 2 * math.pi, n, endpoint=False)
    u, v = r * np.cos(a), (ry or r) * np.sin(a)
    c, s = math.cos(turn), math.sin(turn)
    return np.stack([x + u * c - v * s, y + u * s + v * c], axis=1)


def star(x, y, r, inner=.28, points=4, turn=math.pi / 2):
    a = turn + np.arange(points * 2) * math.pi / points
    k = np.where(np.arange(points * 2) % 2 == 0, r, r * inner)
    return np.stack([x + k * np.cos(a), y - k * np.sin(a)], axis=1)


def ribbon(points, width):
    """a line of a width (one number, or one per point) as an outline, its corners mitred"""
    p = np.asarray(points, float)
    d = np.diff(p, axis=0)
    d /= np.maximum(np.linalg.norm(d, axis=1), 1e-9)[:, None]
    n = np.stack([-d[:, 1], d[:, 0]], axis=1)
    at = np.vstack([n[:1], n[:-1] + n[1:], n[-1:]])
    at /= np.maximum(np.linalg.norm(at, axis=1), 1e-9)[:, None]
    grow = 1 / np.clip((at * np.vstack([n[:1], n])).sum(1), .4, 1)
    off = at * (np.broadcast_to(width, len(p)) / 2 * grow)[:, None]
    return np.vstack([p + off, (p - off)[::-1]])


class Side:
    def __init__(self, shape, colour, smooth):
        self.shape, self.mm = shape, shape.mm
        self.w, self.h = WIDE * OVER, TOP * OVER
        self.im = Image.new("RGB", (self.w, self.h), rgb(colour))
        x = (np.arange(self.w) + .5) / self.w * self.mm
        y = ((np.arange(self.h) + .5) / self.h - .5) * ACROSS
        self.x, self.y = np.meshgrid(x, y)
        self.edge = np.abs(self.y) - self.shape.half(x)[None, :]  # mm outside the outline, along y
        flat = lambda v: np.full((self.h, self.w), v, np.float32)
        self.smooth, self.high, self.dye, self.accent = flat(smooth), flat(0), flat(0), flat(0)

    def px(self, points):
        p = np.asarray(points, float)
        return list(zip(p[:, 0] / self.mm * self.w, (p[:, 1] / ACROSS + .5) * self.h))

    def mask(self, outline):
        """True inside the outline"""
        m = Image.new("L", (self.w, self.h))
        ImageDraw.Draw(m).polygon(self.px(outline), fill=255)
        return np.asarray(m) > 0

    def lay(self, mask, colour, k=1.0, at=(0, 0)):
        """a colour over the share k of a mask, the mask's corner at the pixel `at`"""
        mask = np.asarray(mask, np.float32)
        box = (*at, at[0] + mask.shape[1], at[1] + mask.shape[0])
        a = np.asarray(self.im.crop(box)).astype(np.float32)
        a += (np.array(rgb(colour), np.float32) - a) * (mask * k)[..., None]
        self.im.paste(Image.fromarray((a + .5).astype(np.uint8)), at)

    def window(self, outline):
        """the part of the board round an outline: (its corner in pixels, x, y, the mask), for a shape shaded on its own"""
        p = np.array(self.px(outline))
        lo = np.clip(np.floor(p.min(0)).astype(int) - 2, 0, (self.w - 1, self.h - 1))
        hi = np.clip(np.ceil(p.max(0)).astype(int) + 2, lo + 1, (self.w, self.h))
        m = Image.new("L", tuple(int(v) for v in hi - lo))
        ImageDraw.Draw(m).polygon([tuple(v) for v in p - lo], fill=255)
        s = (slice(lo[1], hi[1]), slice(lo[0], hi[0]))
        return (int(lo[0]), int(lo[1])), self.x[s], self.y[s], np.asarray(m) > 0

    def fill(self, outline, colour, within=None):
        if within is None:
            ImageDraw.Draw(self.im).polygon(self.px(outline), fill=rgb(colour))
        else:
            at, _, _, m = self.window(outline)
            self.lay(m & within[at[1]:at[1] + m.shape[0], at[0]:at[0] + m.shape[1]], colour, at=at)

    def line(self, points, width, colour, within=None, round_ends=False):
        self.fill(ribbon(points, width), colour, within)
        if round_ends:
            for i in (0, -1):
                w = np.broadcast_to(width, len(points))[i]
                self.fill(ring(points[i][0], points[i][1], w / 2, n=24), colour, within)

    def inked(self, outline, colour, ink, width):
        """a filled shape with a line round it"""
        o = np.asarray(outline, float)
        self.fill(o, colour)
        for a, b in zip(o, np.roll(o, -1, axis=0)):
            if np.linalg.norm(b - a) > 1e-6:
                self.line([a, b], width, ink)
            self.fill(ring(a[0], a[1], width / 2, n=12), ink)

    def text(self, x, y, words, size, colour, turn=0):
        """words centred at (x, y), `size` mm high, turned by degrees"""
        up = self.h / ACROSS
        f = ImageFont.truetype(FONT, int(size * up * 1.35))
        l, t, r, b = f.getbbox(words)
        im = Image.new("L", (r - l + 8, b - t + 8))
        ImageDraw.Draw(im).text((4 - l, 4 - t), words, font=f, fill=255)
        im = im.resize((max(1, int(im.width * self.w / self.mm / up)), im.height)).rotate(turn, expand=True)
        cx, cy = self.px([(x, y)])[0]
        self.im.paste(rgb(colour), (int(cx - im.width / 2), int(cy - im.height / 2)), im)

    def set(self, what, outline, value):
        """one of the side's other maps, inside an outline: smooth (0..1), high (mm), dye and accent (0..1)"""
        at, _, _, m = self.window(outline)
        getattr(self, what)[at[1]:at[1] + m.shape[0], at[0]:at[0] + m.shape[1]][m] = value

    def slots(self, colour="#26282c", at=None):
        """the two channels the bindings slide in, sunk with a steel lip"""
        for x in at or (self.shape.stance - 285, self.shape.stance + 285):
            for w, c, deep, smooth in ((8.5, "#8b9096", 0, .75), (6.5, colour, -1.6, .3)):
                o = np.vstack([ribbon([(x - 125, 0), (x + 125, 0)], w)])
                self.fill(o, c)
                self.set("high", o, deep)
                self.set("smooth", o, smooth)
                self.set("dye", o, 0)
                self.line([(x - 125, 0), (x + 125, 0)], w, c, round_ends=True)
                for end in (x - 125, x + 125):
                    self.set("dye", ring(end, 0, w / 2 + .4, n=16), 0)

    def inserts(self, middles, rows=(-20, 20), count=6, gap=20):
        """threaded holes for the bindings' screws"""
        for x in middles:
            for i in range(count):
                for y in rows:
                    at = x + (i - (count - 1) / 2) * gap
                    for r, c, deep, smooth in ((4.2, "#c3c7cb", 0, .78), (2.7, "#17181a", -1.8, .3)):
                        o = ring(at, y, r, n=24)
                        self.fill(o, c)
                        self.set("high", o, deep)
                        self.set("smooth", o, smooth)
                        self.set("dye", o, 0)

    def studs(self, outline, points, r=2.0):
        """a rubber pad stuck on, with studs"""
        self.set("high", outline, 1.6)
        self.set("smooth", outline, .22)
        self.set("dye", outline, 0)
        for x, y in points:
            self.fill(ring(x, y, r, n=16), "#4c5058")
            self.set("high", ring(x, y, r, n=16), 2.8)
            self.fill(ring(x - r * .25, y - r * .25, r * .45, n=10), "#8d939c")

    def worn(self, colour, amount=.5, seed=1):
        """the top sheet chipped along its edge, most at the tips"""
        n = noise(self.x, self.y, 9, seed) * .6 + noise(self.x, self.y, 3, seed + 1) * .4
        tips = np.clip(1 - np.minimum(self.x, self.mm - self.x) / 170, 0, 1)
        m = -self.edge < 1.6 + 5 * amount * (.25 + tips) * np.clip(n - .25, 0, 1)
        self.lay(m, colour)
        self.high[m], self.smooth[m], self.dye[m] = -.25, .35, 0

    def maps(self):
        """(colour with the outfit's share, normal, mask), brought down to the picture's size, 0..1"""
        small = lambda a: a.reshape(TOP, OVER, WIDE, OVER, -1).mean(axis=(1, 3))
        colour = small(np.asarray(self.im, np.float32) / 255)
        down, along = np.gradient(self.high, ACROSS / self.h, self.mm / self.w)
        n = np.stack([-along, down, np.ones_like(down)], axis=2)
        n = small(n / np.linalg.norm(n, axis=2, keepdims=True))
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        ones = np.ones_like(self.smooth)
        mask = small(np.stack([np.where(self.high < -1, .45, ones), self.smooth, ones * .5, self.accent], axis=2))
        return np.dstack([colour, small(self.dye)]), n * .5 + .5, mask


class Board:
    def __init__(self, art, top, base, wall="#141518", ply="#8a6a45"):
        self.art, self.wall, self.ply = art, wall, ply
        self.shape = Shape(art)
        self.top, self.base = Side(self.shape, top, .66), Side(self.shape, base, .5)

    def save(self, folder):
        self._structure()
        parts = [np.concatenate(p) for p in zip(self.top.maps(), self.base.maps(), self._sides())]
        os.makedirs(folder, exist_ok=True)
        for kind, a in zip(("Color", "Normal", "Mask"), parts):
            im = Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8))
            im.save(os.path.join(folder, f"Board_{self.art}_{kind}.png"))

    def _structure(self):
        """the base's grind: hair lines along it, and wax brushed on in streaks"""
        b = self.base
        wander = .6 * noise(b.x, b.y, 260, 4)
        b.high += .035 * np.sin((b.y + wander) * 2 * np.pi / 2.5) + .02 * np.sin((b.y + .02 * b.x) * 2 * np.pi / 3.7)
        b.smooth += .12 * (noise(b.x / 14, b.y, 7, 6) - .5) + .06 * (noise(b.x / 5, b.y, 2, 8) - .5)
        dull = np.clip(1 + b.edge / 14, 0, 1)  # dry beside the edges, where the wax goes first
        b.smooth -= .16 * dull

    def _sides(self):
        """the sidewall, a line of the wood core in it, and the steel"""
        rows = WALL + EDGE
        colour = np.zeros((rows, WIDE, 4), np.float32)
        colour[:WALL, :, :3] = np.array(rgb(self.wall)) / 255
        colour[int(WALL * .38):int(WALL * .5), :, :3] = np.array(rgb(self.ply)) / 255
        colour[WALL:, :, :3] = np.array(rgb("#b9bec4")) / 255
        colour[WALL:, :, :3] *= .9 + .2 * noise(np.arange(WIDE), 0, 5, 3)[None, :, None]
        normal = np.zeros((rows, WIDE, 3), np.float32) + (.5, .5, 1)
        mask = np.zeros((rows, WIDE, 4), np.float32) + (1, .42, .5, 0)
        mask[WALL:, :, 1] = .8
        return colour, normal, mask


def noise(x, y, size, seed=0):
    """smooth noise 0..1, its cells `size` mm"""
    def at(i, j):
        k = np.sin(i * 127.1 + j * 311.7 + seed * 74.7) * 43758.5453
        return k - np.floor(k)
    u, v = x / size, y / size
    i, j = np.floor(u), np.floor(v)
    f, g = u - i, v - j
    f, g = f * f * (3 - 2 * f), g * g * (3 - 2 * g)
    return (at(i, j) * (1 - f) + at(i + 1, j) * f) * (1 - g) + (at(i, j + 1) * (1 - f) + at(i + 1, j + 1) * f) * g
