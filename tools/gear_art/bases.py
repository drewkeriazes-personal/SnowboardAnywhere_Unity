"""The boards' bases: what a rider shows the camera when he holds one, drawn large and in few colours."""
import numpy as np

from canvas import curve, noise, ring


def range_at_night(b):
    """the black base of the repaired board: a white range the board's whole length, a wooden sun behind it"""
    end = b.mm
    b.fill(ring(1010, -18, 74, n=96), "#c98f4f")
    sun = b.mask(ring(1010, -18, 74, n=96))
    for i, c in enumerate(("#b87b3c", "#d9a566", "#a96d33")):
        b.lay(sun & (np.abs((b.y + 90) % 54 - 9 - 18 * i) < 6), c)
    back = [(-5, 170), (-5, 60), (150, -30), (260, 40), (420, -70), (560, 20), (700, -40), (850, 60), (1000, 10), (1120, 70), (1290, -20), (1420, 50),
            (end + 5, 0), (end + 5, 170)]
    b.fill(back, "#4a5058")
    front = [(-5, 170), (-5, 120), (120, 40), (170, 72), (300, -14), (352, 34), (390, 14), (520, 104), (640, 34), (690, 62), (800, -48), (880, 30),
             (930, 6), (1060, 112), (1190, 60), (1240, 84), (1350, 20), (1430, 92), (end + 5, 40), (end + 5, 170)]
    b.fill(front, "#e4e9ea")
    snow = b.mask(front)
    for x, y, w, h in ((300, -14, 60, 150), (800, -48, 90, 190), (1350, 20, 60, 120), (120, 40, 46, 110), (640, 34, 44, 110)):  # each peak's far side
        b.fill([(x, y), (x + w * .4, y + h * .35), (x + w * .1, y + h * .5), (x + w * .7, y + h * .8), (x + w * .3, y + h * 1.3), (x + w * 2.4, y + h * 1.3)],
               "#aab4ba", snow)


def rainbow(b, colours):
    """arches in the board's colours rising out of the tail, their stripes running to the nose"""
    c, w = np.array([1130.0, 0.0]), 25.0
    for i, colour in enumerate(colours):
        r = 150 - i * (w + 4)
        away = np.hypot(b.x - c[0], b.y - c[1])
        arch = (np.abs(away - r + w / 2) < w / 2) & (b.x > c[0])
        legs = (np.abs(np.abs(b.y) - r + w / 2) < w / 2) & (b.x <= c[0]) & (b.x > 90 + 118 * i)
        b.lay(arch | legs, colour)
    for y in np.arange(-150, 151, 19.5):
        b.line([(1300 + .1 * abs(y), y), (b.mm + 5, y)], 4.5, "#3b3c45")


def leaves(b, cream, coral, night):
    """big cut-paper leaves crossing the base, black, coral and cream on the teal"""
    wash = noise(b.x / 9, b.y, 26, 6) > .58
    b.lay(wash, "#6ac5bb", .6)

    def frond(root, turn, size, colour, shade, count=5):
        """a stem with pairs of blades, each blade a leaf shape split off its neighbour"""
        c, s = np.cos(turn), np.sin(turn)
        put = lambda p: np.stack([root[0] + p[:, 0] * c - p[:, 1] * s, root[1] + p[:, 0] * s + p[:, 1] * c], axis=1)
        for i in range(count):
            k = i / (count - 1)
            at, long = size * (.12 + .74 * k), size * (.62 - .34 * k)
            for side in (-1, 1):
                a = side * (1.15 - .75 * k)
                u, v = np.array([np.cos(a), np.sin(a)]), np.array([-np.sin(a), np.cos(a)])
                o = np.array([[0, 0] - v * .02 * size, u * long * .5 - v * long * .17, u * long, u * long * .5 + v * long * .17]) + [at, 0]
                o = put(curve(o, steps=14))
                b.fill(o + [4, 5], shade)
                b.fill(o, colour)
        b.line(put(np.array([[0, 0], [size * .5, 0], [size * .92, 0]])), 5, shade)

    frond((250, 170), -1.05, 400, night, "#3f9c93")
    frond((560, -175), .75, 420, coral, "#3f9c93")
    frond((760, 175), -.62, 430, cream, "#3f9c93")
    frond((1090, -170), .95, 380, night, "#3f9c93")
    frond((1500, 120), 3.35, 330, coral, "#3f9c93", 4)
    for x, y, r, t in ((150, -60, 13, .4), (118, 20, 9, 1.2), (190, 10, 7, .2), (640, 70, 10, .9), (1010, 90, 12, .3), (1330, -70, 11, 1.0)):
        b.fill(ring(x, y, r * 1.7, r * .6, t), cream)
