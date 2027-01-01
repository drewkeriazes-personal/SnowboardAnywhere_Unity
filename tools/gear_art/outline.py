"""
The boards' shapes, from above and from the side, and the mesh of each. A real board's section: a base, a steel edge, a
sidewall and a rounded top edge, about a centimetre thick and thinner at the tips. It is made as it lies under a rider, flat
between its tips; the game adds the camber of one with no weight on it (BoardFlex.cs). numpy only:
canvas.py draws to the same outline, build_gear.py puts the mesh in the game's file.
"""
import os
import re

import numpy as np

# length, width where the nose begins, at the waist and where the tail begins, the lengths of the tips (mm), and how blunt
# each is (2 round, 3 square). Between the tips is the effective edge: 1165, 1130, 1170, 1210 and 1172 mm on the five below the plain
# one. The mountain's and the retro's are published. The other three's published edges (1215 or 1235, 1256, and 1230) do not go with
# their widths and sidecuts (edge^2 / (4 * (tip - waist)) is the radius), so theirs are what those give. Other estimates: how each
# pair of tips shares what is left, the retro's nose and tail (its 7.5 m sidecut gives their mean), the moon's tail (a true twin,
# so its nose again), how much longer the ridgeline's nose is than its tail, the plain board, and the teal and the mini one's lengths
OUTLINES = {
    "Plain": (1560, 297, 253, 290, 215, 200, 2.15, 2.25),
    "MountainRepair": (1580, 305, 262, 305, 215, 200, 2.5, 2.6),
    "RetroStripes": (1550, 300, 252, 290, 250, 170, 2.0, 2.4),
    "NightMoon": (1580, 295, 251, 295, 205, 205, 2.2, 2.2),
    "TwinSuns": (1580, 300, 254, 300, 185, 185, 2.3, 2.3),
    "Ridgeline": (1590, 304, 261, 304, 219, 199, 2.35, 2.35),
    "TealLeaves": (1480, 283, 240, 283, 200, 190, 2.3, 2.3),
    "Mini": (900, 205, 183, 205, 170, 170, 2.0, 2.0),
}
THICK, THIN = 12.0, 6.0  # mm, in the middle and at the ends of the tips
REST = 3.0  # the base over the deck's origin: puts the top at the bindings' underside (RiderRig: 25 - 10 mm)
STEEL, ROUND = 2.0, 2.6  # the edge's height and width, and the top edge's rounding
KICK = 46.0  # how far the tips turn up
# early rise, at the nose and at the tail: how far inside the edge's end the base starts to lift, and how high it is there (mm).
# Estimates: the retro's nose, and both ends of the moon, the suns and the ridgeline outside the bindings, are published as having it, with no sizes
RISE = {"RetroStripes": ((230, 5), (0, 0)), "NightMoon": ((130, 3), (130, 3)), "TwinSuns": ((110, 3), (110, 3)),
        "Ridgeline": ((170, 5), (170, 5))}
# how far behind the board's middle the bindings are (mm), the game's own (BoardPlan.cs)
SETBACK = {"MountainRepair": 20, "RetroStripes": 65, "Ridgeline": 10}

# the picture (canvas.py), top to bottom: the top, the base, the sidewall, the steel; its rows of 1024
TOP, BASE, WALL, EDGE = 448, 448, 96, 32
ACROSS = 320.0  # mm the top's and the base's rows span


class Shape:
    def __init__(self, art):
        (self.mm, self.nose, self.waist, self.tail, self.nose_long, self.tail_long, self.nose_blunt,
         self.tail_blunt) = OUTLINES[art]
        self.rise = RISE.get(art, ((0, 0), (0, 0)))
        self.stance = self.mm / 2 + SETBACK.get(art, 0)

    def half(self, x):
        """half the width at x mm from the nose"""
        x = np.asarray(x, float)
        middle = (self.nose_long + self.mm - self.tail_long) / 2
        back = x > middle
        wide = np.where(back, self.tail, self.nose) / 2
        r = np.clip(np.abs(x - middle) / (middle - self.nose_long), 0, 1)
        w = self.waist / 2 + (wide - self.waist / 2) * r * r * (3 - 2 * r)
        tip = np.clip(np.where(back, (x - (self.mm - self.tail_long)) / self.tail_long, (self.nose_long - x) / self.nose_long), 0, 1)
        k = np.where(back, self.tail_blunt, self.nose_blunt)
        return w * (1 - tip ** k) ** (1 / k)

    def lift(self, x):
        """how high the base is: flat, then the early rise a board has, then the kick"""
        x = np.asarray(x, float)
        a, b = self.nose_long * .92, self.mm - self.tail_long * .92
        over = np.clip(np.where(x < a, (a - x) / a, (x - b) / (self.mm - b)), 0, 1)
        y = REST + KICK * min(1, self.mm / 1300) * over ** 1.9
        for (long, high), edge in zip(self.rise, (self.nose_long - x, x - (self.mm - self.tail_long))):
            if high:
                y = y + high * np.clip(1 + edge / long, 0, None) ** 2
        return y

    def thick(self, x):
        end = np.minimum(np.asarray(x, float), self.mm - x) / (self.nose_long * 1.1)
        t = np.clip(end, 0, 1)
        return THIN + (THICK - THIN) * t * t * (3 - 2 * t)


def mesh(art, rows, fine=True):
    """(vertices, normals, triangles, uv per vertex) in metres in the deck's frame in Unity: the toe edge +x, y up, the nose
    +z; its triangles wound the right way round for x to the left (Blender's, after build_gear.py's turn)"""
    s = Shape(art)
    x = s.mm * (.5 - .5 * np.cos(np.linspace(0, np.pi, rows)))
    half, lift, thick = np.maximum(s.half(x), .05), s.lift(x), s.thick(x)
    slope = np.gradient(half, x)
    away = np.stack([np.ones(rows), slope], axis=1)  # out from the edge, seen from above: (across, toward the nose)
    away /= np.linalg.norm(away, axis=1)[:, None]
    rise = np.gradient(lift + thick, x)
    # the half section from the top's middle round to the base's: (mm in from the edge, from the top or the base, mm, how much
    # its normal looks out, up), the parts of the picture they are in
    bend = [(ROUND, 1, 0, 0, 1), (ROUND * .3, 1, ROUND * .3, .7, .7), (0, 1, ROUND, 1, 0)] if fine else [(0, 1, 0, .7, .7)]
    strips = [("top", [(None, 1, 0, 0, 1)] + bend), ("wall", [(0, 1, ROUND if fine else 0, 1, 0), (0, 0, STEEL, 1, 0)]),
              ("edge", [(0, 0, STEEL, 1, 0), (0, 0, 0, 1, 0)]), ("under", [(0, 0, 0, 0, -1), (STEEL, 0, 0, 0, -1)]),
              ("base", [(STEEL, 0, 0, 0, -1), (None, 0, 0, 0, -1)])]
    V, N, F, T, at = [], [], [], [], 0
    total = TOP + BASE + WALL + EDGE
    for side in (1, -1):
        for part, points in strips:
            for inset, top, off, out, up in points:
                a = np.zeros(rows) if inset is None else np.maximum(half - inset, 0)
                off = np.minimum(off, thick * .45)
                y = lift + (thick - off if top else off)
                V.append(np.stack([side * a, y, s.mm / 2 - x], axis=1) / 1000)
                n = np.stack([side * away[:, 0] * out, np.full(rows, float(up)), away[:, 1] * out], axis=1)
                n[:, 2] += up * rise  # the kick
                N.append(n / np.linalg.norm(n, axis=1)[:, None])
                u, across = x / s.mm, side * a
                if part == "top":
                    row = TOP * (.5 - across / ACROSS)
                elif part == "base":
                    row = TOP + BASE * (.5 + across / ACROSS)
                elif part == "wall":
                    row = np.full(rows, TOP + BASE + (10. if top else WALL - 6.))
                else:
                    row = np.full(rows, TOP + BASE + WALL + (6. if part == "edge" else 24.) + (off if np.isscalar(off) else 0))
                T.append(np.stack([u, 1 - row / total], axis=1))
            for k in range(len(points) - 1):
                p, q = at + k * rows, at + (k + 1) * rows
                i = np.arange(rows - 1)
                quads = np.stack([p + i, p + i + 1, q + i + 1, q + i], axis=1)
                if side < 0:
                    quads = quads[:, ::-1]
                F += [quads[:, [0, 1, 2]], quads[:, [0, 2, 3]]]
            at += len(points) * rows
    v, f = np.concatenate(V), np.concatenate(F)
    p = v[f]
    area = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1)
    return v, np.concatenate(N), f[area > 1e-10], np.concatenate(T)


def check():
    """the game's own list of sizes and setbacks (BoardPlan.cs) says the same"""
    here = os.path.dirname(os.path.abspath(__file__))
    text = open(os.path.join(here, "..", "..", "unity", "Assets", "Game", "Rider", "BoardPlan.cs"), encoding="utf-8").read()
    rows = re.findall(r"\[BoardArt\.(\w+)\] = new BoardPlan\(([\d., f]+)", text)
    game = {art: [float(n.strip(" f")) for n in row.split(",")[:7]] for art, row in rows}
    assert game == {a: [*o[:6], SETBACK.get(a, 0)] for a, o in OUTLINES.items()}, game


if __name__ == "__main__":
    check()
    for name in OUTLINES:
        for rows, fine in ((73, True), (19, False)):
            v, n, f, uv = mesh(name, rows, fine)
            p = v[f]
            face = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
            along = (face * n[f].mean(axis=1)).sum(1)
            print(name, len(v), len(f), v.min(0).round(4), v.max(0).round(4), "same way round:", (along > 0).mean().round(3), uv.min(0), uv.max(0))
