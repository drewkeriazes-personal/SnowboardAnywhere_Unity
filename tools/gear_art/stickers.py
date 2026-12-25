"""Stickers for the moon board's nose: resorts nobody has been to, with names and pictures of our own."""
import numpy as np

from canvas import curve, ring, star


def tree(b, x, y, tall, colour):
    for k in (0, .28, .56):
        w = tall * (.14 + .12 * k)
        b.fill([(x, y - tall * (1 - k)), (x + w, y - tall * (.62 - k)), (x - w, y - tall * (.62 - k))], colour)


def badge(b, x, y, r, rim, inside):
    b.fill(ring(x, y, r + 1.6), "#f2efe6")
    b.fill(ring(x, y, r), rim)
    b.fill(ring(x, y, r * .82), inside)
    return b.mask(ring(x, y, r * .82))


def grumpy_goat(b, x, y):
    """a goat's face over a sunrise"""
    m = badge(b, x, y, 37, "#23324a", "#f3b562")
    b.fill(ring(x, y + 8, 21), "#ef7f4d", m)
    b.fill([(x - 40, y + 34), (x - 14, y + 4), (x, y + 17), (x + 17, y - 2), (x + 42, y + 34)], "#2f5d73", m)
    b.fill([(x - 21, y + 12), (x - 14, y + 4), (x - 7, y + 10.5), (x - 14, y + 13)], "#f2efe6", m)
    white = "#f6f2e8"
    for s in (-1, 1):
        b.fill(curve([(x + s * 5, y - 8), (x + s * 10, y - 26), (x + s * 15, y - 19), (x + s * 10, y - 6)]), "#6b5a4a")
        b.fill(ring(x + s * 14, y - 3, 6, 2.6, s * .35), white)
    b.fill(curve([(x - 11, y - 9), (x, y - 13), (x + 11, y - 9), (x + 8, y + 6), (x + 5, y + 15), (x, y + 25), (x - 5, y + 15), (x - 8, y + 6)]), white)
    for s in (-1, 1):
        b.fill(ring(x + s * 5, y - 2, 1.8), "#23324a")
        b.line([(x + s * 9, y - 7), (x + s * 2, y - 3.6)], 1.8, "#23324a")
    b.line([(x - 3.4, y + 10), (x, y + 8), (x + 3.4, y + 10)], 1.4, "#23324a")


def yeti_hollow(b, x, y):
    """our yeti waving, in a rounded frame"""
    for grow, c in ((2, "#f2efe6"), (0, "#1d2433")):
        b.fill(curve([(x - 28 - grow, y - 40 - grow), (x + 28 + grow, y - 40 - grow), (x + 28 + grow, y + 40 + grow), (x - 28 - grow, y + 40 + grow)], steps=10), c)
    b.fill(ring(x, y - 9, 24), "#3f8f8a")
    fur, face = "#eef3f6", "#7f97ad"
    b.line([(x + 11, y - 2), (x + 21, y - 13), (x + 19, y - 29)], [9, 8, 7], fur, round_ends=True)
    b.line([(x - 11, y - 2), (x - 19, y + 6), (x - 17, y + 17)], [9, 8, 7], fur, round_ends=True)
    b.fill(curve([(x - 13, y - 24), (x, y - 31), (x + 13, y - 24), (x + 16, y), (x + 15, y + 19), (x + 5, y + 21), (x, y + 15), (x - 5, y + 21), (x - 15, y + 19), (x - 16, y)]), fur)
    b.fill(ring(x, y - 16, 8.6, 7), face)
    for s in (-1, 1):
        b.fill(ring(x + s * 3.2, y - 18, 1.5), "#1d2433")
    b.line([(x - 4, y - 13.4), (x, y - 11.8), (x + 4, y - 13.4)], 1.3, "#1d2433")
    b.text(x, y + 30, "YETI HOLLOW", 6.4, "#f3b562")


def moonbeam(b, x, y):
    """pines under a crescent"""
    m = badge(b, x, y, 34, "#8fd3d1", "#20445c")
    b.fill(ring(x + 8, y - 11, 10), "#f6e6a8", m)
    b.fill(ring(x + 12.5, y - 13, 9), "#20445c", m)
    for a, c, k in ((-17, -14, 2.6), (-7, -20, 1.8), (22, 2, 1.8)):
        b.fill(star(x + a, y + c, k), "#f6e6a8", m)
    b.fill(curve([(x - 36, y + 16), (x - 10, y + 9), (x + 12, y + 15), (x + 36, y + 10), (x + 36, y + 40), (x - 36, y + 40)]), "#8fd3d1", m)
    for dx, t in ((-18, 22), (-9, 30), (3, 24), (13, 33), (22, 20)):
        tree(b, x + dx, y + 18, t, "#0f2836")


def wobble_peak(b, x, y):
    """a leaning mountain in a tilted oval"""
    b.fill(ring(x, y, 43, 27, -.18), "#f2efe6")
    o = ring(x, y, 41, 25, -.18)
    b.fill(o, "#7566b8")
    m = b.mask(o)
    b.fill([(x - 34, y + 20), (x - 10, y - 14), (x - 3, y - 6), (x + 8, y - 21), (x + 14, y - 2), (x + 33, y + 16)], "#352d63", m)
    b.fill([(x + 1.5, y - 12.5), (x + 8, y - 21), (x + 11, y - 11), (x + 6.5, y - 13.5), (x + 4, y - 9.5)], "#f2efe6", m)
    b.text(x, y + 12, "WOBBLE PEAK", 6.6, "#f7c35a", turn=10)


def powder_moose(b, x, y):
    """antlers and goggles, cut round its own outline"""
    dark, tan = "#4b3527", "#8a6446"
    for grow, c in ((2.4, "#f2efe6"), (0, dark)):
        for s in (-1, 1):
            b.line([(x + s * 6, y - 10), (x + s * 17, y - 16), (x + s * 30, y - 14)], 7 + 2 * grow, c, round_ends=True)
            for u, v in ((15, -28), (24, -29), (32, -25)):
                b.line([(x + s * (u - 1), y - 15), (x + s * u, y + v)], 5 + 2 * grow, c, round_ends=True)
        b.fill(curve([(x - 11 - grow, y - 14 - grow), (x + 11 + grow, y - 14 - grow), (x + 12 + grow, y + 6), (x + 14 + grow, y + 24), (x, y + 33 + grow), (x - 14 - grow, y + 24), (x - 12 - grow, y + 6)]), c)
    b.fill(curve([(x - 11, y + 13), (x, y + 9), (x + 11, y + 13), (x + 12, y + 23), (x, y + 30), (x - 12, y + 23)]), tan)
    for s in (-1, 1):
        b.fill(ring(x + s * 5, y + 20, 2, 2.6), dark)
    b.inked(curve([(x - 13, y - 9), (x + 13, y - 9), (x + 14, y + 1), (x + 5, y + 4), (x, y + 1), (x - 5, y + 4), (x - 14, y + 1)]), "#f08a3c", "#17181c", 2)
    b.line([(x - 8, y - 5), (x - 3, y - 6)], 1.8, "#ffd9a8")


def first_chair(b, x, y):
    """a chair on its cable, white on red"""
    for grow, c in ((2, "#f2efe6"), (0, "#c9382f")):
        b.fill([(x - 30 - grow, y - 26 - grow), (x + 30 + grow, y - 26 - grow), (x + 30 + grow, y + 26 + grow), (x - 30 - grow, y + 26 + grow)], c)
    w = "#f2efe6"
    b.line([(x - 27, y - 14), (x + 27, y - 20)], 1.8, w)
    b.line([(x + 2, y - 17), (x + 2, y - 8), (x - 8, y - 5), (x - 8, y + 6), (x + 12, y + 6)], 2.4, w)
    b.line([(x - 8, y - 1), (x + 9, y - 1)], 2.4, w)
    b.line([(x + 12, y + 6), (x + 13, y + 11)], 2.4, w)
    b.text(x, y + 18, "FIRST CHAIR CLUB", 5.4, w)


def stick(b):
    grumpy_goat(b, 128, -72)
    yeti_hollow(b, 212, -92)
    powder_moose(b, 292, -78)
    moonbeam(b, 168, 14)
    wobble_peak(b, 268, 22)
    first_chair(b, 118, 78)
    b.fill([(182, 60), (252, 60), (252, 86), (182, 86)], "#f2efe6")
    b.text(217, 73, "EARN YOUR TURNS", 6.4, "#2e7d4f")
    # a black mount for a camera, stuck on first and never moved
    b.fill(curve([(60, -16), (92, -16), (92, 16), (60, 16)], steps=8), "#1d1e21")
    b.fill(curve([(66, -7), (86, -7), (86, 7), (66, 7)], steps=8), "#34363b")
