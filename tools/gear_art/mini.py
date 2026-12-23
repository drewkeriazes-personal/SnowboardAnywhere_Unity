"""The mini board: sage green, covered in doodles of our own in black, coral and sky blue."""
import numpy as np

from canvas import Board, curve, ring, star

SAGE, INK, CORAL, SKY, PALE = "#8ba59b", "#15171a", "#f2693c", "#5cc0dc", "#dfe9e4"
FEET = (275, 625)  # the middle of each black round, under a binding


def bolt(b, x, y, size, colour, turn=0.0):
    p = np.array([(.1, -1), (-.42, .12), (-.04, .08), (-.22, 1), (.42, -.22), (.05, -.16), (.38, -1)]) * size
    c, s = np.cos(turn), np.sin(turn)
    b.fill(np.stack([x + p[:, 0] * c - p[:, 1] * s, y + p[:, 0] * s + p[:, 1] * c], axis=1), colour)


def arm(b, points, width, colour, hand):
    """a rubbery arm with an ink edge; `hand` its fingers as (angle, length)"""
    b.line(curve(points, closed=False), width + 2.6, INK, round_ends=True)
    x, y = points[-1]
    tips = [np.array([(x, y), (x + n * np.cos(a), y + n * np.sin(a))]) for a, n in hand]
    b.fill(ring(x, y, width * .72 + 1.3), INK)
    for t in tips:
        b.line(t, width * .5 + 2.6, INK, round_ends=True)
    b.line(curve(points, closed=False), width, colour, round_ends=True)
    b.fill(ring(x, y, width * .72), colour)
    for t in tips:
        b.line(t, width * .5, colour, round_ends=True)


def mug(b, x, y):
    """a mug of cocoa out for a walk"""
    for s in (-1, 1):
        b.line(curve([(x + s * 8, y + 17), (x + s * 12, y + 25), (x + s * 8, y + 32)], closed=False), 2.8, INK, round_ends=True)
        b.inked(curve([(x + s * 8 - 5, y + 30), (x + s * 8 + 5, y + 30), (x + s * 8 + s * 9, y + 35), (x + s * 8, y + 38), (x + s * 8 - s * 6, y + 36)]),
                CORAL, INK, 1.3)
    b.line(ring(x + 19, y + 1, 9, 10), 8.4, INK)
    b.line(ring(x + 19, y + 1, 9, 10), 4.6, SKY)
    b.line(curve([(x - 18, y + 2), (x - 27, y - 3), (x - 30, y - 13)], closed=False), 2.8, INK, round_ends=True)
    b.inked(ring(x - 30, y - 16, 4.4), CORAL, INK, 1.3)
    b.inked(curve([(x - 19, y - 16), (x + 19, y - 16), (x + 18, y + 8), (x + 12, y + 18), (x - 12, y + 18), (x - 18, y + 8)], steps=8), SKY, INK, 1.8)
    b.inked(ring(x, y - 17, 18.5, 5), "#5a3524", INK, 1.6)
    for u, v in ((-7, -19), (3, -21), (8, -17)):
        b.inked([(x + u - 4, y + v - 4), (x + u + 4, y + v - 3), (x + u + 3.4, y + v + 3), (x + u - 4, y + v + 2.4)], PALE, INK, 1.1)
    for s in (-1, 1):
        b.fill(ring(x + s * 6, y, 2), INK)
        b.fill(ring(x + s * 11, y + 4, 2.4, 1.5), CORAL)
    b.line(curve([(x - 4, y + 5), (x, y + 8), (x + 4, y + 5)], closed=False), 1.6, INK, round_ends=True)


def pine(b, x, y, tall):
    b.fill([(x - tall * .04, y), (x + tall * .04, y), (x + tall * .04, y - tall * .2), (x - tall * .04, y - tall * .2)], INK)
    for k in (.12, .36, .60):
        w = tall * (.30 - .28 * k)
        b.fill([(x, y - tall * min(1, k + .44)), (x + w, y - tall * k), (x + w * .4, y - tall * (k + .06)), (x - w * .4, y - tall * (k + .06)), (x - w, y - tall * k)], INK)


def marshmallow(b, x, y):
    """a marshmallow on a stick, a little toasted and not sorry"""
    b.line([(x, y + 8), (x + 5, y + 27)], 5.4, INK, round_ends=True)
    b.line([(x, y + 8), (x + 5, y + 27)], 2.6, "#c98f4f", round_ends=True)
    b.inked(curve([(x - 11, y - 14), (x + 11, y - 14), (x + 12, y + 8), (x - 12, y + 8)], steps=8), PALE, INK, 1.7)
    b.fill(curve([(x - 9, y - 14.5), (x + 9, y - 14.5), (x + 7, y - 10), (x + 2, y - 8), (x - 3, y - 11)]), CORAL)
    for s in (-1, 1):
        b.fill(ring(x + s * 4.4, y - 3, 1.4), INK)
    b.line(curve([(x - 3, y + 1), (x, y + 2.6), (x + 3, y + 1)], closed=False), 1.2, INK)


def flake(b, x, y, r, colour):
    """a fat snowflake with its shadow"""
    for d, c, w in ((2.4, INK, 5.6), (0, INK, 6.4), (0, colour, 3.4)):
        for i in range(6):
            t = np.radians(60 * i + 12)
            u, v = np.array([np.cos(t), np.sin(t)]), np.array([-np.sin(t), np.cos(t)])
            at = np.array([x + d, y + d])
            b.line([at, at + u * r], w, c, round_ends=True)
            for s in (-1, 1):
                b.line([at + u * r * .52, at + u * r * .82 + v * s * r * .28], w * .8, c, round_ends=True)


def mountains(b, x, y, size):
    b.inked([(x - size, y), (x - size * .35, y - size * .8), (x, y - size * .3), (x + size * .4, y - size * 1.05), (x + size * 1.1, y)], SKY, INK, 1.7)
    b.fill([(x + size * .4, y - size), (x + size * .62, y - size * .62), (x + size * .45, y - size * .7), (x + size * .3, y - size * .55),
            (x + size * .2, y - size * .66)], PALE)


def gem(b, x, y, r):
    a = np.radians(np.arange(6) * 60 + 30)
    o = np.stack([x + r * np.cos(a), y + r * np.sin(a)], axis=1)
    b.inked(o, CORAL, INK, 1.5)
    for p in o[::2]:
        b.line([(x, y), p], 1.1, INK)


def mitten(b, x, y):
    b.inked(curve([(x - 8, y + 10), (x - 9, y - 6), (x - 3, y - 14), (x + 5, y - 12), (x + 7, y - 3), (x + 13, y - 7), (x + 15, y - 1), (x + 7, y + 8), (x + 6, y + 11)]), CORAL, INK, 1.6)
    b.inked([(x - 9, y + 9), (x + 7, y + 9), (x + 7, y + 15), (x - 9, y + 15)], PALE, INK, 1.4)


def night(b, x, y):
    """a puddle of night sky"""
    b.fill(curve([(x - 20, y - 10), (x - 6, y - 21), (x + 7, y - 14), (x + 16, y - 18), (x + 21, y - 4), (x + 10, y + 5), (x + 13, y + 20), (x - 2, y + 24), (x - 9, y + 10), (x - 19, y + 6)]), INK)
    for u, v, r in ((-10, -8, 4), (8, -8, 3), (2, 10, 4.4), (14, -3, 2)):
        b.fill(star(x + u, y + v, r), PALE)


def mini():
    board = Board("Mini", SAGE, CORAL, wall="#c9c8b4")
    b = board.top
    night(b, 52, -28)
    mug(b, 118, 38)
    flake(b, 122, -44, 24, SKY)
    bolt(b, 84, -2, 17, PALE, .3)
    gem(b, 62, 26, 9)
    for x, y, t in ((168, 76, 30), (182, 82, 42), (199, 76, 28)):
        pine(b, x, y, t)
    mountains(b, 182, -66, 19)
    b.fill(star(164, 12, 9), CORAL)
    bolt(b, 173, -18, 12, INK, -.35)
    # the middle
    arm(b, [(386, -98), (384, -74), (394, -56), (410, -60)], 11, SKY, [(a, 13) for a in (-2.0, -1.5, -1.0, -.4)])
    marshmallow(b, 452, -58)
    for x, y, r, c in ((490, -66, 11, INK), (507, -44, 6, INK), (424, -30, 5, PALE), (398, 0, 6, PALE), (478, -16, 7, CORAL)):
        b.fill(star(x, y, r), c)
    for x, y, t in ((398, 40, 34), (412, 46, 48), (428, 42, 32)):
        pine(b, x, y, t)
    mountains(b, 446, 14, 20)
    mitten(b, 494, 14)
    bolt(b, 382, 66, 17, INK, .4)
    bolt(b, 402, 74, 12, INK, .4)
    arm(b, [(452, 104), (450, 76), (462, 60), (478, 62)], 11, CORAL, [(a, 14) for a in (-1.9, -1.25)] + [(-.3, 5)])
    b.fill(star(510, 54, 10), INK)
    b.fill(star(500, 78, 6), PALE)
    # the tail
    mountains(b, 716, 62, 20)
    marshmallow(b, 726, -48)
    bolt(b, 756, 6, 17, PALE, -.3)
    flake(b, 792, -36, 17, SKY)
    pine(b, 772, 74, 40)
    pine(b, 788, 70, 28)
    b.fill(star(758, -74, 9), INK)
    b.fill(star(720, 6, 7), INK)
    for x in FEET:
        b.fill(ring(x, 0, 98), "#1b1c1f")
    pad = ring(822, 0, 33)
    b.fill(pad, "#1b1c1f")
    b.studs(pad, [(822 + 11 * i, 11 * j) for i in (-1, 0, 1) for j in (-1, 0, 1)], 2.4)
    b.inserts(FEET, count=4, gap=16)
    edge = -b.edge
    b.lay(edge < 3.4, "#2a3330")
    b.lay(edge < 1.6, "#c9c8b4")
    b = board.base
    flake(b, 450, 0, 78, PALE)
    for x, y, s in ((150, 30, 44), (735, -20, 48)):
        mountains(b, x, y, s)
    for x, y, r, c in ((250, -50, 20, INK), (300, 50, 13, PALE), (610, 52, 18, INK), (625, -56, 12, PALE), (840, 30, 14, INK), (70, -25, 13, INK)):
        b.fill(star(x, y, r), c)
    for x, t in ((205, .3), (560, -.3)):
        bolt(b, x, -10 if t > 0 else 70, 26, INK, t)
    return board
