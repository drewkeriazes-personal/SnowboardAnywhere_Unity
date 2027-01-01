"""The full-size boards' art, each drawn from shapes written here (canvas.py's millimetres)."""
import numpy as np
from PIL import Image

import stickers
import bases
from dog import dog
from canvas import MARK, Board, curve, noise, ribbon, ring


def peaks(x, y, size):
    """our mark standing on a board hung on its side"""
    return [(x + u * size, y - v * size) for u, v in MARK]


def mountain_repair():
    """white, the tail repaired in black as a range of peaks pointing up the board"""
    board = Board("MountainRepair", "#e4e9ea", "#15171c", wall="#d8dcdd")
    b = board.top
    end = b.mm
    # the range as (mm from the tail's end, mm across), measured: a long low ridge, a notch, three teeth, a last long slope
    ridge = [(157, -160), (157, -152), (197, -120), (106, -100), (105, -92), (83, -90), (122, -57), (52, -55), (119, 17), (76, 23),
             (152, 105), (75, 126), (60, 160), (-5, 160), (-5, -160)]
    b.fill([(end - a, y) for a, y in ridge], "#15171c")
    scratch = np.random.default_rng(4)
    for _ in range(26):
        x, y, t, n = scratch.uniform(60, end - 40), scratch.uniform(-120, 120), scratch.uniform(-.5, .5), scratch.uniform(8, 60)
        b.line([(x, y), (x + n * np.cos(t), y + n * np.sin(t))], .35, "#b9c2c6" if x < end - 160 else "#4a4e57")
    # a round of laminated wood in the middle
    x, disc = 762, ring(762, 0, 27)
    b.fill(disc, "#c98f4f")
    inside = b.mask(disc)
    for i, c in enumerate(("#b87b3c", "#d9a566", "#a96d33", "#cf9a5b")):
        b.lay(inside & (b.y > -20 + i * 12) & (b.y < -14 + i * 12), c)
    b.lay(inside & (noise(b.x / 9, b.y, 1.6, 8) > .62), "#a5692f", .35)
    b.fill(peaks(x, 1, 13), "#2a2017")
    b.slots()
    b.worn("#c9ced0", .55, 7)
    bases.range_at_night(board.base)
    return board


INK, GREY = "#191a20", "#3b3c45"
TEAL, RED, PINK, PURPLE, ORANGE = "#5fd3c8", "#f2545f", "#ec3d94", "#7564c4", "#f5b54e"


def retro_stripes():
    """black, five colours running from the nose and fanning out to the edges at the tail"""
    board = Board("RetroStripes", INK, INK, wall="#ec3d94")
    b = board.top
    fan, end = 1185, b.mm
    # thin grey lines, on the tail's cone and under the nose's low side
    for y in np.arange(-150, 151, 19.5):
        b.line([(fan + 40 + 1.25 * abs(y), y), (end + 5, y)], 4.5, GREY)
        if y < -45:
            b.line([(-5, y), (590 - 1.2 * (150 + y) if y < -100 else 560, y)], 4.5, GREY)
    b.line([(1115, 128), (1165, 128)], 7, GREY)
    # (colour, mm across, where the stripe ends toward the nose, whether it bends at the tail)
    rows = [(ORANGE, -22, -5, True), (TEAL, -54, 607, True), (RED, -85, 773, True), (PINK, -114, 965, True),
            (PURPLE, 22, -5, True), (PINK, 55, -5, True), (RED, 87, -5, True), (TEAL, 121, -5, False), (ORANGE, 153, -5, False)]
    for colour, y, nose, bends in rows:
        out = np.sign(y)
        bend = fan - .85 * (abs(y) - 22)
        if not bends:
            b.line([(nose, y), (1075 if colour == TEAL else 520, y)], 24.5, colour)
            continue
        run = 170 - abs(y)
        b.line([(nose, y), (bend, y), (bend + run * 1.41, y + out * run)], 24.5, colour)
    b.inserts((b.shape.stance - 285, b.shape.stance + 285))
    b.worn("#555862", .15, 3)
    bases.rainbow(board.base, (ORANGE, RED, PINK, PURPLE, TEAL))
    return board


# ---------------------------------------------------------------- the engraving

PAPER, LINE = "#bdbdb2", "#8d8d84"


def hatch(b, outline, angle, gap, dark, colour, seed=0):
    """an engraver's lines in a shape: `dark` (0..1, of x and y) is how much of each gap the line takes"""
    corner, x, y, mask = b.window(outline)
    a = np.radians(angle)
    d = -x * np.sin(a) + y * np.cos(a) + 2.2 * (noise(x, y, 38, seed) - .5) * 2
    along = x * np.cos(a) + y * np.sin(a)
    band = np.floor(d / gap)
    broken = noise(along, band * 50, 26, seed + 5)
    width = dark(x, y) * (.55 + .9 * broken)
    b.lay(mask & (np.abs((d / gap) % 1 - .5) * 2 < width) & (broken > .13), colour, at=corner)


def even(x, y):
    return 1.0


class Upright:
    """a scene standing up on the board: r to the right and h up from the ground line, the sky toward the nose"""

    def __init__(self, board, ground):
        self.b, self.ground = board, ground

    def at(self, points):
        p = np.asarray(points, float)
        return np.stack([self.ground - p[:, 1], -p[:, 0]], axis=1)

    def shape(self, points, dark, angle, seed, paper=PAPER, line=LINE, edge=1.7, gap=3.0, light=None):
        """a shape in the engraving: paper, its shadow lines (heavier to its right), a wavering outline"""
        o = self.at(points)
        self.b.inked(o, paper, line, edge)
        lo, hi = o[:, 1].min(), o[:, 1].max()
        light = light or (lambda x, y: np.clip((hi - y) / (hi - lo), 0, 1) ** 1.4)
        hatch(self.b, o, angle, gap, lambda x, y: dark * light(x, y), line, seed)

    def cloud(self, r, h, size, seed, paper=PAPER, line=LINE, dark=.75):
        """round puffs piled up, the low ones in front, each scalloped along its edge and shaded underneath"""
        rnd = np.random.default_rng(seed)
        puffs = [(r, h, size * .52)] + [(r + size * x, h + size * (.34 * np.cos(x * 1.5) - .22 + y), size * k) for x, y, k in zip(
            np.linspace(-1, 1, 7), rnd.uniform(-.1, .1, 7), rnd.uniform(.30, .42, 7))]
        for x, y, k in sorted(puffs, key=lambda q: -q[1]):
            a = np.linspace(0, 2 * np.pi, 90, endpoint=False) + rnd.uniform(0, 1)
            wob = k * (.93 + .13 * np.abs(np.sin(a * 4)) ** .7)
            lump = np.stack([x + wob * np.cos(a), y + wob * np.sin(a) * .9], axis=1)
            self.shape(lump, dark, 90, seed, paper, line, 1.3, light=lambda bx, by, y=y, k=k: np.clip(.25 - (self.ground - bx - y) / k, 0, 1) ** 1.2)

    def googly(self, r, h, size):
        for s in (-1, 1):
            q = self.at([(r + s * size * 1.05, h)])[0]
            self.b.inked(ring(q[0], q[1], size, n=32), "#eeeee8", "#17181c", .8)
            self.b.fill(ring(q[0] + size * .25, q[1] - size * .2 * s, size * .52, n=24), "#17181c")


def pine(up, r, h, tall, seed, paper=PAPER, line=LINE):
    rnd = np.random.default_rng(seed)
    left, right = [], []
    for i in range(7):
        k = i / 6
        w = tall * (.05 + .20 * k)
        y = h + tall * (1 - .86 * k)
        left += [(r - w, y - tall * .07 + rnd.uniform(-1, 1)), (r - w * .55, y - tall * .04)]
        right += [(r + w, y - tall * .07 + rnd.uniform(-1, 1)), (r + w * .55, y - tall * .04)]
    up.shape([(r, h + tall)] + right + [(r + 2, h + tall * .08), (r + 2, h), (r - 2, h), (r - 2, h + tall * .08)] + left[::-1],
             .95, 0, seed, paper, line, 1.1, 2.4)


def wing(up, r, h, side, size, seed):
    """a raised wing, three rows of feathers"""
    for row, (long, n) in enumerate(((1.0, 11), (.66, 9), (.36, 7))):
        for i in range(n):
            k = i / (n - 1)
            a = np.radians(88 - 78 * k)
            root = np.array([r + side * size * .10 * (1 + 4.2 * k), h + size * (.05 + .22 * k)])
            tip = root + size * long * (1 - .25 * k) * np.array([side * np.cos(a), np.sin(a)])
            n1 = np.array([-(tip - root)[1], (tip - root)[0]]) * .055 / max(long, .5)
            up.shape(curve([root - n1, (root + tip) / 2 - n1 * 1.2, tip, (root + tip) / 2 + n1 * 1.2, root + n1], steps=6),
                     .6, 90 + side * np.degrees(a), seed + row * 20 + i, edge=1.2, gap=2.4)


def owl(up, r, h):
    """an owl with its wings up"""
    wing(up, r + 7, h, 1, 92, 200)
    wing(up, r - 7, h, -1, 92, 300)
    up.shape(curve([(r + x, h + y) for x, y in ((-15, 72), (0, 92), (15, 72), (20, 36), (14, 0), (0, -28), (-14, 0), (-20, 36))]), .8, 90, 41)
    for s in (-1, 1):
        up.shape([(r + s * 5, h + 86), (r + s * 16, h + 104), (r + s * 15, h + 76)], .9, 90, 43, edge=1.1)
    up.shape([(r - 4, h + 64), (r + 4, h + 64), (r, h + 52)], .9, 90, 44, edge=1)
    up.googly(r, h + 74, 6)


def goat(up, r, h, size):
    """a mountain goat on a ledge, more surprised than noble"""
    p = lambda pts: curve([(r + x * size, h + y * size) for x, y in pts], steps=8)
    for x in (-.34, -.22, .20, .33):
        up.shape(p([(x - .045, .42), (x + .06, .42), (x + .045, .06), (x + .06, 0), (x - .06, 0), (x - .035, .08)]), .7, 90, int(x * 90) + 60)
    up.shape(p([(-.46, .52), (-.42, .74), (-.2, .82), (.1, .80), (.33, .92), (.45, .78), (.42, .5), (.3, .36), (.1, .40), (-.1, .34),
                (-.3, .38)]), .8, 70, 31, gap=2.6)
    for x in np.linspace(-.38, .34, 13):  # the shaggy belly
        up.shape(p([(x - .035, .44), (x + .035, .44), (x + .01, .27 + .04 * np.sin(x * 40))]), .5, 90, int(x * 50) + 90, edge=1)
    up.shape(p([(.30, .88), (.36, 1.08), (.50, 1.12), (.66, .98), (.70, .90), (.62, .86), (.48, .84), (.44, .70), (.36, .74)]), .5, 60, 33)
    up.shape(p([(.50, .84), (.58, .84), (.55, .66)]), .7, 90, 35, edge=1)
    for x in (.38, .45):
        up.shape(p([(x, 1.08), (x + .05, 1.09), (x - .01, 1.26), (x - .10, 1.34), (x - .05, 1.22)]), .9, 60, 37, edge=1.2)
    up.googly(r + .52 * size, h + 1.03 * size, .048 * size)


def night_moon():
    """grey, engraved like an old book: a range under clouds, wings, a goat; a night sky and a pale moon at the tail"""
    board = Board("NightMoon", PAPER, "#1a1c22", wall="#23252c")
    b = board.top
    up = Upright(b, 1200)
    hatch(b, [(345, -160), (1200, -160), (1200, 160), (345, 160)], 0, 3.4, lambda x, y: .62 * noise(x, y, 150, 2) + .28, LINE, 9)
    for i, (r, h, s) in enumerate(((-105, 770, 62), (70, 805, 70), (150, 660, 58), (-150, 590, 66), (20, 690, 46), (-60, 505, 50),
                                   (120, 480, 60))):
        up.cloud(r, h, s, 11 + i)
    owl(up, -72, 560)
    # the range: each face lit from the left
    for i, (r, h, w) in enumerate(((-95, 440, 120), (95, 420, 130), (0, 360, 105), (-150, 330, 90), (150, 300, 90))):
        rnd = np.random.default_rng(70 + i)
        lit = [(r, h)] + [(r - w * k + rnd.uniform(-5, 5), h - (h - 90) * k + rnd.uniform(-9, 9)) for k in (.2, .4, .6, .8, 1)]
        ridge = [(r + w * .16 * np.sin(k * 5 + i), h - (h - 90) * k) for k in (1, .8, .6, .4, .2)]
        dark = [(r, h)] + [(r + w * k + rnd.uniform(-5, 5), h - (h - 90) * k + rnd.uniform(-9, 9)) for k in (.2, .4, .6, .8, 1)]
        up.shape(lit + ridge, .32, 125, 80 + i, light=even)
        up.shape(dark + ridge, .95, 60, 90 + i, light=even, gap=2.7)
    up.cloud(-20, 205, 58, 29)
    up.shape(curve([(-160, 150), (-90, 168), (-20, 140), (40, 158), (110, 176), (165, 150), (165, -8), (-165, -8)], steps=8), .35, 8, 50)
    goat(up, 34, 128, 112)
    for i, r in enumerate((-142, -118, -92, -66, -44, -18, 10, 38, 66, 94, 118, 142)):
        pine(up, r, 6 + 18 * np.sin(i * 2.3) ** 2, (80 if r < -40 or r > 100 else 62) + 34 * abs(np.sin(i * 1.7)), 400 + i)
    for r, h in ((-92, 455), (118, 520), (-125, 700), (96, 300)):  # small yellow crosses, as if corrected
        q = up.at([(r, h)])[0]
        for t in (0, np.pi / 2):
            d = 6 * np.array([np.cos(t + .4), np.sin(t + .4)])
            b.line([q - d, q + d], 1.5, "#e3d93a")

    # the plain nose, where the stickers go
    b.fill([(-5, -165), (345, -165), (345, 165), (-5, 165)], "#c5c8bf")
    b.lay((b.x < 345) & (noise(b.x, b.y, 2.5, 5) > .80) & (noise(b.x, b.y, 60, 6) > .55), "#9b9d95")
    b.line([(345, -165), (345, 165)], 2, "#6d6e69")

    # the night
    night, cloud, black = "#1a1c22", "#3a4050", "#101115"
    dark = [(1200, -165), (1585, -165), (1585, 165), (1200, 165)]
    b.fill(dark, night)
    hatch(b, dark, 0, 3.6, lambda x, y: .55, black, 21)
    sky = Upright(b, 1590)
    for i, (r, h, s) in enumerate(((100, 300, 66), (-40, 335, 60), (-115, 290, 62), (120, 170, 66), (45, 100, 60), (-70, 120, 62),
                                   (-130, 190, 40), (0, 48, 50))):
        sky.cloud(r, h, s, 50 + i, cloud, black, .8)
    moon = ring(1347, -4, 37)
    b.inked(moon, "#d3cdb1", black, 1.5)
    hatch(b, moon, 0, 3.0, lambda x, y: .8 * np.clip((x - 1345) / 40, 0, 1), black, 23)
    for i in range(16):  # rays from the moon, down past the clouds
        a = np.radians(-38 + i * 5.2)
        c = np.array([1347 + 60 * np.cos(a), -4 + 60 * np.sin(a)])
        b.line([c, c + (150 + 40 * np.sin(i * 7)) * np.array([np.cos(a), np.sin(a)])], .9, "#4b5262")
    b.slots("#1b1c1f")
    stomp_pads(b)
    stickers.stick(b)
    b.worn("#8f918b", .35, 9)
    big_moon(board.base)
    return board


def big_moon(b):
    """the base: the moon again, as large as it goes, clouds across it and the pines under it"""
    hatch(b, [(-5, -165), (b.mm + 5, -165), (b.mm + 5, 165), (-5, 165)], 0, 4.4, lambda x, y: .55, "#101115", 31)
    up = Upright(b, 1590)
    for i, (r, h, s) in enumerate(((-110, 1420, 60), (90, 1330, 70), (-60, 1200, 66), (120, 1120, 60))):
        up.cloud(r, h, s, 90 + i, "#3a4050", "#101115", .8)
    moon = ring(790, 0, 118, n=120)
    b.inked(moon, "#d3cdb1", "#101115", 2)
    hatch(b, moon, 0, 4.2, lambda x, y: .85 * np.clip((x - 760) / 130, 0, 1), "#6d6a5c", 33)
    for x, y, r in ((745, -40, 17), (800, 30, 24), (735, 45, 10), (850, -35, 14), (775, -80, 9)):
        b.inked(ring(x, y, r, r * .9), "#bfb99c", "#8f8a74", 1.4)
    for i, (r, h, s) in enumerate(((-105, 880, 66), (80, 720, 74), (-40, 640, 62), (125, 560, 58), (-120, 500, 66))):
        up.cloud(r, h, s, 70 + i, "#3a4050", "#101115", .8)
    for i, r in enumerate((-140, -112, -84, -58, -30, -4, 24, 52, 80, 106, 134)):
        pine(up, r, 60 + 40 * np.sin(i * 2.1) ** 2, 190 + 110 * abs(np.sin(i * 1.7)), 600 + i, "#23262f", "#0c0d10")
    b.fill([(1520, -165), (1590, -165), (1590, 165), (1520, 165)], "#0f1014")


def stomp_pads(b):
    """the black studded pads between the feet: a waisted one down the middle and two lozenges"""
    x = 857
    for y, o in ((0, [(-41, -27), (-12, -36), (12, -26), (38, -35), (46, 0), (38, 35), (12, 26), (-12, 36), (-41, 27), (-46, 0)]),
                 (-82, [(-42, 0), (-26, -15), (4, -18), (38, -8), (42, 2), (22, 15), (-6, 18), (-34, 9)]),
                 (82, [(-42, 0), (-26, -15), (4, -18), (38, -8), (42, 2), (22, 15), (-6, 18), (-34, 9)])):
        pad = [(x + u, y + v) for u, v in o]
        b.inked(pad, "#17181b", "#2c2e33", 1.6)
        if y == 0:
            b.line([(x - 40, 0), (x + 40, 0)], 3, "#33363c")
        inner = b.mask([(x + u * .8, y + v * .8) for u, v in o])
        on = lambda q: inner[int((q[1] / 320 + .5) * b.h), int(q[0] / b.mm * b.w)]
        b.studs(pad, [q for q in ((x + u, y + v) for u in range(-32, 40, 16) for v in range(-27, 28, 13)) if on(q)])


# ---------------------------------------------------------------- the teal board

CREAM, SEA, CORAL, NIGHT, SAND = "#ece8da", "#74cfc4", "#f07b49", "#17181c", "#d6cbb8"


def brush(b, points, width, colour, seed, dry=.5, within=None):
    """a dry brush's stroke: its hairs run out along it"""
    p = np.asarray(points, float)
    at, x, y, m = b.window(ribbon(p, width))
    if within is not None:
        m = m & within[at[1]:at[1] + m.shape[0], at[0]:at[0] + m.shape[1]]
    d = p[-1] - p[0]
    d /= np.linalg.norm(d)
    along, across = x * d[0] + y * d[1], -x * d[1] + y * d[0]
    hairs = noise(along / 16, across, 1.7, seed) * .7 + noise(along / 5, across, .9, seed + 3) * .3
    b.lay(m & (hairs > .30 + .22 * dry), colour, at=at)


def leaf(b, fingers, colour, shade, within=None):
    """the fingers of a big split leaf, each with a sliver of shade along one side"""
    for f in fingers:
        o = curve(f, steps=8)
        b.fill(o + [3, -4], shade, within)
        b.fill(o, colour, within)


def teal_leaves():
    """cream and teal ends, cut-paper leaves between them in coral, black, teal and cream"""
    board = Board("TealLeaves", CREAM, SEA, wall="#f07b49")
    b = board.top
    b.lay((b.x < 330) & (noise(b.x / 9, b.y, 24, 2) > .55), "#e3ead9", .5)
    # the first leaf: a teal quarter round at the toe edge, brushed black, then the black field
    b.fill(ring(362, -148, 104), SEA)
    dark = b.mask(ring(366, -152, 82))
    for i in range(6):
        t = np.radians(118 + 13 * i)
        c = np.array([372, -158])
        brush(b, [c, c + 96 * np.array([np.cos(t), np.sin(t)])], 13, NIGHT, 20 + i, .3, dark)
    b.fill([(345, -165), (530, -165), (530, 165), (318, 165)], NIGHT)
    for i, (x, w, low) in enumerate(((374, 24, -57), (443, 17, -52), (470, 10, -64), (500, 9, -76))):
        brush(b, [(x, -160), (x + 3, low)], w, SEA, 30 + i, .35)
    b.line([(372, -160), (373, -60)], 5, NIGHT)
    left = b.x < 530
    leaf(b, [[(540, -70), (498, -50), (456, -28), (486, -19), (540, -14)],
             [(540, -12), (484, -14), (446, -8), (418, 2), (450, 18), (486, 32), (540, 52)],
             [(395, 36), (408, 26), (440, 30), (482, 46), (528, 70), (505, 73), (462, 63), (420, 53)],
             [(362, 95), (380, 74), (412, 73), (452, 85), (490, 104), (478, 112), (440, 107), (398, 100)],
             [(348, 140), (362, 112), (398, 102), (436, 109), (463, 123), (440, 134), (392, 150)]], CREAM, SAND, left)
    b.fill(ring(478, 128, 8, 5, .5), NIGHT)
    b.fill(ring(497, 117, 10, 6, .6), NIGHT)
    # coral, over it the big teal round
    b.fill([(530, -165), (628, -165), (645, -80), (652, -30), (612, 84), (530, 84)], CORAL)
    b.fill([(508, 46), (530, 26), (530, 84), (612, 84), (650, 165), (508, 165)], SEA)
    b.fill([(628, -165), (905, -165), (905, 165), (640, 165), (640, -85)], NIGHT)
    b.fill(curve([(560, 84), (560, 36), (586, -10), (618, -36), (648, -46), (650, 22), (680, 36), (712, 64), (736, 100), (748, 165),
                  (650, 170), (600, 120)], steps=10), SEA)
    b.fill([(530, -40), (556, -40), (556, 84), (530, 84)], CORAL)
    foot = b.mask(curve([(535, 84), (590, 82), (640, 112), (668, 170), (535, 170)]))
    for i in range(7):
        brush(b, [(545 + i * 17, 70), (543 + i * 18, 165)], 13, NIGHT, 50 + i, .45, foot)
    # seeds, and a frond's two blades
    for x, y, r, k, t in ((709, -110, 31, 9, .33), (774, -92, 17, 8, .7), (751, -67, 11, 8, .1), (662, -70, 23, 9, .5), (711, -46, 12, 8, .25)):
        b.fill(ring(x + 2, y + 2, r, k, t), SAND)
        b.fill(ring(x, y, r, k, t), CREAM)
    b.fill([(715, 66), (758, 18), (766, 46), (731, 80)], CREAM)
    b.fill([(798, 165), (822, 58), (858, 44), (812, 165)], CREAM)
    b.fill(curve([(780, -168), (882, -168), (896, -24), (858, -34), (834, -44), (826, -92), (798, -104)], steps=8), SEA)
    b.fill([(848, -40), (894, -30), (920, 165), (862, 165)], CREAM)
    # the coral fern, slashed black
    b.fill([(880, -165), (1018, -165), (1078, 165), (922, 165), (894, -30)], NIGHT)
    fern = b.mask([(880, -165), (1018, -165), (1078, 165), (922, 165), (894, -30)])
    b.fill(curve([(870, -132), (912, -128), (950, -98), (976, -40), (980, 6), (940, 6), (892, -8)], steps=8), CORAL, fern)
    b.fill(curve([(894, 6), (944, 22), (978, 62), (992, 120), (988, 172), (915, 172)], steps=8), CORAL, fern)
    for x, y in ((905, -112), (902, -86), (905, -60), (908, -34)):
        b.fill(curve([(x - 20, y - 8), (x + 26, y + 4), (x + 78, y + 38), (x + 74, y + 46), (x + 22, y + 16), (x - 20, y + 2)], steps=8), NIGHT, fern)
    for x, y in ((912, 40), (914, 74), (922, 108)):
        b.fill([(x - 18, y - 10), (x + 52, y + 24), (x + 46, y + 38), (x - 18, y + 6)], NIGHT, fern)
    # sand, the second quarter round, coral below
    b.fill(curve([(1012, -170), (1060, -170), (1064, -80), (1090, -34), (1130, -10), (1205, -8), (1235, 120), (1190, 66), (1128, 16),
                  (1050, 5), (1040, -60)], steps=8), SAND)
    b.fill([(1040, -165), (1146, -165), (1172, -100), (1182, -68), (1048, -68)], NIGHT)
    for i, (x, w) in enumerate(((1046, 9), (1072, 13), (1090, 8), (1112, 11), (1136, 7))):
        brush(b, [(x, -160), (x - 9 + 5 * i, -84)], w, SEA, 70 + i, .5)
    b.fill(curve([(1050, -68), (1182, -68), (1204, -6), (1140, -7), (1092, -26)], steps=6), CORAL)
    low = curve([(1048, 5), (1126, 16), (1182, 54), (1222, 104), (1250, 170), (1072, 170)], steps=8)
    b.fill(low, CORAL)
    m = b.mask(low)
    for i in range(7):
        brush(b, [(1066 + 24 * i, -6 + i * 7), (1078 + 27 * i, 165)], 3.5 + 5 * (i % 3 == 1), NIGHT, 90 + i, .3, m)
    b.fill([(1146, -165), (1182, -68), (1226, 95), (1252, 165), (1485, 165), (1485, -165)], SEA)
    b.lay((b.x > 1200) & (noise(b.x / 9, b.y, 26, 6) > .58) & b.mask([(1160, -165), (1255, 165), (1485, 165), (1485, -165)]), "#6ac5bb", .6)
    b.fill(ring(1277, 94, 21), NIGHT)
    b.fill(peaks(1277, 96, 10), CORAL)
    b.fill(ring(772, 64, 23), CORAL)
    b.fill(peaks(772, 66, 10), NIGHT)
    b.fill(ring(803, -7, 90), "#cfd3c4")
    dog(b, 803, -7, 84)
    b.slots("#4a4c50")
    b.worn("#c9c6ba", .2, 11)
    bases.leaves(board.base, CREAM, CORAL, NIGHT)
    return board


COBALT, DEEP, FLAME, SUN, SNOW = "#1d4ed0", "#122a78", "#f25c45", "#ffc93c", "#f6efe0"


def rising_sun(b, x, way, r):
    """half a sun standing on the line across the board at x, its rays out to the tip (`way` -1 the nose, 1 the tail)"""
    for i in range(9):
        a = np.pi * (i + .5) / 9
        for wide, colour in ((.105, FLAME), (.04, SNOW)):
            b.fill([(x, 0), *((x + way * 330 * np.sin(a + d), 330 * np.cos(a + d)) for d in (-wide, wide))], colour)
    for size, colour in ((r + 13, DEEP), (r, SUN), (r * .68, "#ffb02e"), (r * .36, FLAME)):
        a = np.linspace(0, np.pi, 40)
        b.fill(np.stack([x + way * size * np.sin(a), size * np.cos(a)], axis=1), colour)


def zigzag(b, x, width, colour, deep=46, teeth=4):
    """a band of points across the board"""
    y = np.linspace(-170, 170, 2 * teeth + 1)
    b.line(np.stack([x + np.where(np.arange(len(y)) % 2, deep, -deep) / 2, y], axis=1), width, colour)


def twin_suns():
    """cobalt, a sun coming up at each tip and bands of peaks between them, the same from either end"""
    board = Board("TwinSuns", COBALT, DEEP, wall=FLAME)
    b = board.top
    mid = b.mm / 2
    for way in (-1, 1):
        horizon = mid + way * 520
        b.fill([(horizon, -170), (mid + way * 800, -170), (mid + way * 800, 170), (horizon, 170)], DEEP)
        rising_sun(b, horizon, way, 92)
        b.fill([(horizon - 9, -170), (horizon + 9, -170), (horizon + 9, 170), (horizon - 9, 170)], SNOW)
        for off, width, colour in ((468, 30, FLAME), (424, 20, SUN), (388, 11, SNOW), (176, 11, SNOW), (140, 20, SUN), (96, 30, FLAME)):
            zigzag(b, mid + way * off, width, colour)
    b.fill(ring(mid, 0, 40), SNOW)
    b.fill(ring(mid, 0, 34), DEEP)
    b.fill(peaks(mid, 2, 17), SUN)
    b.inserts((b.shape.stance - 285, b.shape.stance + 285))
    b.worn("#a9bdf0", .15, 17)
    b = board.base
    for i, colour in enumerate((FLAME, SUN, SNOW, COBALT) * 5):
        zigzag(b, 60 + i * 82, 34, colour, deep=120, teeth=2)
    b.fill(ring(mid, 0, 118, n=96), DEEP)
    b.fill(ring(mid, 0, 104, n=96), SUN)
    b.fill(peaks(mid, 4, 56), DEEP)
    return board


COAL = "#101116"
# the light along the range, nose to tail: (share of the board, colour)
DUSK = ((0, "#5d4a7c"), (.16, "#8d5a86"), (.30, "#c8452f"), (.44, "#9a948e"), (.58, "#6f8f92"), (.72, "#1f9a98"), (.86, "#8a6a58"), (1, "#c07a52"))


def dusk(along, share):
    """DUSK's colour at each share of the way along the board, `share` of its brightness"""
    at = [k for k, _ in DUSK]
    return np.stack([np.interp(along, at, [int(c[i:i + 2], 16) for _, c in DUSK]) for i in (1, 3, 5)], axis=2) * np.asarray(share)[..., None]


def ranges(x, y, mm):
    """ranges one behind another up a strip of the board, peaks toward the nose, lit from the toe edge: colours at (x, y)"""
    k = x / mm
    picture = dusk(k, .34 + .22 * noise(x, y, 46, 3) + .10 * noise(x, y, 2.2, 4))  # the sky, sprayed on
    for cx, cy, r in ((120, -4, 40), (835, 6, 38), (1415, 0, 42)):  # a moon at each end and one between
        disc = np.hypot(x - cx, y - cy) < r
        picture[disc] = dusk(k, 1.05 + .35 * np.clip((x - cx) / r, -1, 1) + .3 * (noise(x, y, 3, 7) - .5))[disc]
    sky, rnd = picture.copy(), np.random.default_rng(12)
    for i, top in enumerate((165, 262, 352, 455, 560, 880, 985, 1085, 1200, 1450)):
        tips = [(rnd.uniform(-46, -20), rnd.uniform(4, 34)), (rnd.uniform(-9, 9), rnd.uniform(-26, -8)), (rnd.uniform(20, 46), rnd.uniform(4, 38))]
        rough = 9 * (noise(y, 0, 9, i) - .5) + 4 * (noise(y, 0, 3, i + 30) - .5)
        each = np.stack([x - (top + low + 1.3 * np.abs(y - at)) for at, low in tips]) + rough  # mm under each peak's own sides
        down, peak = each.max(0), each.argmax(0)
        side = y - np.array([at for at, _ in tips])[peak]
        far = x - np.array([top + low for _, low in tips])[peak]  # mm below its peak
        spine = 7 * np.sin(far / 13 + peak * 2 + i) * np.clip(far / 30, 0, 1)
        # gullies run down from the peak and open out as they go
        run = np.arctan2(side - spine, far + 9) + .16 * (noise(x, y, 11, i + 50) - .5)
        gully = .65 * noise(run * 30, far * .09, 2.6, i + 70) + .35 * noise(run * 30, far * .3, 1.1, i + 90)
        lit = np.clip(.5 - (side - spine) / 3, 0, 1)  # the sun is at the toe edge
        light = (.34 + .80 * lit) * np.clip(.1 + 1.9 * (gully - .12), .25, 1.35) * np.clip(1.15 - far / 190, .2, 1)
        face = dusk(k, np.maximum(light, .16))
        snow = np.clip((gully - .46) * 9, 0, 1) * np.clip(1.3 - far / 62, 0, 1) * (.3 + .7 * lit)
        face += (np.array((232, 232, 236)) - face) * snow[..., None] * .8
        face[down < 1.1] = face[down < 1.1] * .5 + 105 * .5
        face += (sky - face) * np.clip((far - 95) / 130, 0, .85)[..., None]  # mist between the ranges
        picture[down > 0] = face[down > 0]
    return np.clip(picture, 0, 255).astype(np.uint8)


def ridgeline():
    """black, a strip of ranges down its middle from dusk at the nose to ice and late sun at the tail"""
    board = Board("Ridgeline", COAL, COAL, wall="#1b6f72")
    b = board.top
    wide = 49
    rows = np.flatnonzero(np.abs(b.y[:, 0]) < wide)
    rows = slice(rows[0], rows[-1] + 1)
    b.im.paste(Image.fromarray(ranges(b.x[rows], b.y[rows], b.mm)), (0, rows.start))
    for y in (-wide, wide):
        b.line([(-5, y), (b.mm + 5, y)], 1.6, "#34363f")
    mid = b.shape.stance
    for r, colour in ((36, "#d8d5cc"), (33, COAL)):
        b.fill(ring(mid, 0, r), colour)
    b.fill([(mid - v * 17, -u * 17) for u, v in MARK], "#d8d5cc")  # upright, as the ranges are
    b.inserts((mid - 285, mid + 285))
    b.worn("#4a4d57", .15, 19)
    b = board.base
    glow = np.clip((np.abs(b.y) - 78) / 64, 0, 1) ** 1.3
    ink = np.asarray(b.im).astype(float)
    b.im.paste(Image.fromarray((ink + (dusk(b.x / b.mm, 1 + 0 * b.x) - ink) * glow[..., None]).astype(np.uint8)))
    for x, colour in ((330, "#c8452f"), (1240, "#1f9a98")):
        b.fill(peaks(x, 4, 50), colour)
    return board


def plain():
    """the board in the outfit's colour: tone on tone, with lines and our mark in the gloves' colour"""
    board = Board("Plain", "#000000", "#000000", wall="#17181b")
    for b, tone in ((board.top, .92), (board.base, .66)):
        b.dye[:] = tone
    b = board.top
    x, y, end = b.x, b.y, b.mm
    grain = noise(x / 18, y, 3, 5)
    b.dye *= .97 + .05 * grain
    for i in range(9):  # slats across the nose and the tail, closing up toward the middle
        at, w = 40 + 46 * i, 40 - 4 * i
        for m in (np.abs(x + .45 * y - at - w / 2) < w / 2, np.abs(end - x + .45 * y - at - w / 2) < w / 2):
            b.dye[m] *= .72
    for off, w in ((0, 9), (15, 3.5), (23, 1.6)):
        line = np.abs(y - 62 - off + .00016 * (x - end / 2) ** 2) < w / 2
        b.accent[line], b.dye[line] = 1, .92
    mark = peaks(end / 2 + 10, 8, 30)
    b.set("dye", mark, .06)
    b.slots()
    b.worn("#9aa0a6", .12, 13)
    b = board.base
    for i, (at, size) in enumerate(((330, 118), (780, 128), (1230, 118))):
        b.set("dye", [(at + (u + .16) * size * 1.05, 34 + v * -size * 1.1) for u, v in MARK], .36 if i % 2 else 1.0)
    for off, w in ((0, 14), (24, 6)):
        line = np.abs(b.y - 112 - off + .00005 * (b.x - end / 2) ** 2) < w / 2
        b.accent[line], b.dye[line] = 1, .85
    return board


BOARDS = {"Plain": plain, "MountainRepair": mountain_repair, "RetroStripes": retro_stripes, "NightMoon": night_moon, "TealLeaves": teal_leaves,
          "TwinSuns": twin_suns, "Ridgeline": ridgeline}
