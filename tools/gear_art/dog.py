"""A dog for the teal board's disc, in the board's own cut paper: a brown, grey and white face with a red bandana."""
import numpy as np

from canvas import curve, ring

BROWN, DARK, GREY, SPOT, WHITE, INK, TAN = "#8a5a3a", "#5e3a26", "#8f979f", "#5b636c", "#f4efe4", "#17181c", "#c08552"
PINK, RED, REDDER, SKY = "#e88f8a", "#d8412f", "#a92c20", "#74cfc4"


def dog(b, cx, cy, radius):
    """his face looking out of a round window, his ears toward the nose of the board"""
    k = radius / 100
    at = lambda points: [(cx - h * k, cy - r * k) for r, h in points]
    window = b.mask(ring(cx, cy, radius, n=120))

    def cut(points, colour, smooth=True):
        o = np.array(at(points))
        b.fill(curve(o, steps=14) if smooth else o, colour, window)

    def both(points, colour, smooth=True):
        for side in (1, -1):
            cut([(r * side, h) for r, h in points], colour, smooth)

    def dot(r, h, size, colour, tall=1.0):
        b.fill(ring(cx - h * k, cy - r * k, size * tall * k, size * k), colour, window)

    b.fill(ring(cx, cy, radius, n=120), SKY)
    # chest and bandana
    cut([(-62, -120), (-58, -52), (0, -38), (58, -52), (62, -120)], WHITE)
    cut([(-60, -46), (0, -62), (60, -46), (54, -68), (14, -84), (2, -112), (-12, -84), (-54, -68)], RED)
    cut([(-60, -46), (0, -62), (60, -46), (56, -56), (0, -72), (-56, -56)], REDDER)
    for r, h in ((-34, -68), (-8, -84), (22, -76), (42, -64), (4, -98)):
        dot(r, h, 3, WHITE)
    # ears up and folded over at the tips, one brown, one grey
    cut([(24, 44), (36, 88), (58, 84), (66, 40), (50, 22)], DARK)
    cut([(36, 88), (62, 88), (82, 52), (66, 50), (52, 66)], BROWN)
    cut([(-24, 44), (-36, 88), (-58, 84), (-66, 40), (-50, 22)], SPOT)
    cut([(-36, 88), (-62, 88), (-82, 52), (-66, 50), (-52, 66)], GREY)
    # head: brown on one side, dappled grey on the other, a white blaze widening to the muzzle
    cut([(0, 62), (34, 56), (56, 28), (55, -8), (34, -38), (0, -50), (-34, -38), (-55, -8), (-56, 28), (-34, 56)], BROWN)
    cut([(0, 62), (-34, 56), (-56, 28), (-55, -8), (-34, -38), (0, -50), (4, 0)], GREY)
    for r, h, s, tall in ((-40, 40, 8, .7), (-24, 48, 5, .8), (-50, 12, 6, 1.3), (-42, -14, 7, .7), (-20, 30, 4, 1), (-34, 0, 3, 1)):
        dot(r, h, s, SPOT, tall)
    both([(26, -30), (46, -22), (52, -2), (38, -10)], TAN)
    cut([(-5, 62), (5, 62), (10, 22), (26, 2), (32, -24), (16, -46), (-16, -46), (-32, -24), (-26, 2), (-10, 22)], WHITE)
    # brows, eyes
    both([(16, 32), (24, 37), (33, 33), (25, 32)], TAN)
    for side, iris in ((1, "#7a4a22"), (-1, "#6fb3d9")):
        dot(24 * side, 17, 10.5, INK, .95)
        dot(24 * side, 17, 7.6, iris)
        dot(24 * side, 17, 4.6, INK)
        dot(24 * side + 3, 20.5, 2.4, WHITE)
    # tongue, mouth, nose
    cut([(-9, -34), (9, -34), (10, -52), (0, -60), (-10, -52)], PINK)
    b.line(at([(0, -36), (0, -52)]), 1.6 * k, "#c86a68")
    for side in (1, -1):
        b.line(curve(np.array(at([(0, -22), (4 * side, -33), (16 * side, -36), (25 * side, -29)])), closed=False, steps=10), 2.6 * k, INK)
    b.line(at([(0, -14), (0, -25)]), 2.6 * k, INK)
    cut([(-13, -3), (0, 1), (13, -3), (9, -14), (0, -18), (-9, -14)], INK)
    cut([(-7, -4), (0, -2), (7, -4), (0, -6)], "#5a5d66")
    for r, h in ((-20, -20), (-24, -26), (-17, -28), (20, -20), (24, -26), (17, -28)):
        dot(r, h, 1.3, SPOT)
