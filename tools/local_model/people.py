"""
The three people of the gear room as riders: what of each is his own on the modelled rider's body (tools/rider_model), which
wears everything below the neck. Each has his own face, hair, goggles, helmet and neck tube; build_heads.py makes them.

Hair here is solid, not the room's cards: the head swollen where hair grows, with pointed locks laid over it. It needs no cut
out material, and reads the same on a ghost, in a crowd and from the chase camera.
"""
import numpy as np

import head_shape as H  # first: it puts rider_model on the path
import clothes as G
import face
import hair as A
import kit_paint as K
import kit_shapes as S
import skin
from kit_bake import unit
from sdf import smoothstep

HAIR_Z = 1.555  # no skin is drawn under this height (m): it is down in the neck tube


def strands(p, seed, across=.0016, along=.022):
    """0..1: streaks that run down the hair"""
    turn = np.arctan2(p[:, 0], -(p[:, 1] - .01)) * .085
    q = np.column_stack([turn / across, p[:, 2] / along, 0 * turn]) * .01
    return .5 + .5 * np.clip(K.noise(q, .010, seed) + .45 * K.noise(q * [2.3, 1, 1], .010, seed + 1), -1, 1)


class Person:
    """
    smile: how far the corners of his mouth are up (face.smiling), the lips always shut; hair, beard: their colours and how far
    they stand off the skin (m)
    """
    smile, stubble = .5, .5
    hair, hair_off = A.BROWN, .0045
    beard, beard_off = None, .007
    moles = ()

    def __init__(self):
        self.at_rest = face.smiling(self.smile)
        self.skin = H.near(self.swollen, (-.115, -.145, 1.44), (.115, .135, 1.86), .005)

    # ---------------------------------------------------------------- his head

    def head(self, p):
        return H.head(self.at_rest(p))

    def hair_share(self, p):
        side = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
        return smoothstep(-.001, .010, A.hairline(p)) * smoothstep(.001, .008, H.ear(side))

    def beard_share(self, p):
        return skin.full(self.at_rest(p)) if self.beard is not None else np.zeros(len(p))

    def swollen(self, p):
        """his head with the mass of his hair and his beard on it"""
        k, b = self.hair_share(p), self.beard_share(p)
        chin = np.exp(-(p[:, 0] / .034) ** 2) * smoothstep(1.640, 1.612, p[:, 2])
        ridge = .0012 * strands(p, 3)
        return self.head(p) - k * (self.hair_off + ridge) - b * (self.beard_off * (.8 + .6 * chin) + ridge)

    def face_paint(self, p, n):
        rest = self.at_rest(p)
        skin.MOLES = list(self.moles)
        c = G.fleshed(lambda q: skin.head(rest, self.stubble))(p, n)
        c.weave[:], c.accent[:] = 0, 0  # the rider's grain would be pores a centimetre wide
        streak = strands(p, 3)[:, None]
        for share, colour in ((self.hair_share(p), self.hair), (self.beard_share(p), self.beard)):
            if colour is not None:
                c.own += (colour * (.42 + .75 * streak) - c.own) * smoothstep(.10, .55, share)[:, None]
                c.smooth += (.30 - c.smooth) * share
        return c

    def strands(self):
        """{swatch: (its colour at the root, at the tips)}: the head's hair, then the face's"""
        other = self.hair if self.beard is None else self.beard
        return {"hair": (self.hair, self.hair * 1.25), "whiskers": (other, other * 1.3)}

    def locks(self, v, f, rnd):
        """[(Locks, segments, how far they fall, which of the two swatches)]"""
        return []

    def under(self, p):
        """the roots that show under the helmet"""
        edge = S.helmet_edge(p) - p[:, 2]
        return (edge > -.012) & (p[:, 1] > -.045)

    def nape(self, v, f, rnd, length, width, out, back=1.0):
        """locks from under the helmet's edge, down over the ears' tops and the neck, `length` at the sides and `back` times that behind"""
        p = A.scatter(v, f, 40000, rnd)
        side = np.column_stack([np.abs(p[:, 0]), p[:, 1:]])
        p = p[self.under(p) & (A.hairline(p) > 0) & (H.ear(side) > .002)]
        p = p[A.thinned(p, np.full(len(p), width * .55))]
        n = A.normals(H.head, p, .003)
        behind = smoothstep(.02, .08, p[:, 1])
        comb = np.column_stack([p[:, 0] * 2, .55 - .35 * behind, 0 * behind - 1])
        size = length * (1 + (back - 1) * behind)
        return A.Locks(p, n, size, np.full(len(p), width), comb, np.full(len(p), out), np.tile(self.hair, (len(p), 1)), rnd,
                       .22, .16, shape=(.8, 1, .12))

    # ---------------------------------------------------------------- what is on it

    def tube(self, p, n):
        """the knit round his neck"""
        return K.gaiter(p, n)


def plain(paint, accent=.03):
    """a rider's paint whose marks are always this grey, not the gloves' colour: his helmet is one colour all over"""
    def f(p, n):
        c = paint(p, n)
        a = np.clip(c.accent, 0, 1)
        c.own = c.own + (c.dye * a)[:, None] * accent
        c.dye, c.accent = c.dye * (1 - a), 0 * a
        return c
    return f


class Local(Person):
    """a full moustache over light stubble, short brown hair, a helmet of one colour with the goggles down"""
    stubble, moles = .55, skin.MOLES

    def strands(self):
        return {**super().strands(), "whiskers": (A.DARK * 1.3, A.GINGER * 1.1)}

    def tube(self, p, n):
        return G.gaiter(p, n)

    def locks(self, v, f, rnd):
        lip = A.moustache(rnd, 900)[0]
        lip.width = lip.width * 2.1
        lip.root = lip.root + lip.n * .0012
        return [(self.nape(v, f, rnd, .016, .0052, .12), 2, .1, 0), (lip, 2, .1, 1)]


class Friend(Person):
    """a dark helmet, goggles down and a full dark beard"""
    stubble, smile = .95, .35
    beard, hair = A.DARK * .80, A.DARK * .95

    def tube(self, p, n):
        """plain green"""
        c = K.gaiter(p, n)
        c.own[:], c.dye[:] = np.array([.022, .120, .050]), 0
        return c

    def locks(self, v, f, rnd):
        beard = A.full_beard(v, f, rnd, lambda p: self.beard_share(p))
        keep = A.thinned(beard.root, np.full(len(beard.root), .0031))
        beard = beard.kept(keep)
        beard = beard.kept(H.near(S.gaiter(), (-.13, -.14, 1.44), (.13, .14, 1.66), .005)(beard.root) > .010)  # its tips lie on the knit
        beard.root = beard.root + beard.n * self.beard_off * .6
        beard.width, beard.length, beard.lift = beard.width * .8, beard.length * 1.5, beard.lift * .6
        return [(self.nape(v, f, rnd, .018, .0056, .12), 2, .1, 0), (beard, 2, .25, 1)]


class Mate(Person):
    """blond hair out from under a black helmet, clean shaven, with a shut smile"""
    smile, stubble = .6, .16
    hair, hair_off = np.array([.430, .270, .125]), .0075

    def tube(self, p, n):
        c = K.gaiter(p, n)
        c.own[:], c.dye[:] = np.array([.52, .44, .32]) * (.9 + .1 * K.noise(p, .004, 2))[:, None], 0
        return c

    def locks(self, v, f, rnd):
        return [(self.nape(v, f, rnd, .052, .0090, .20, 1.35), 3, .22, 0)]


PEOPLE = {"Local": Local, "Friend": Friend, "Mate": Mate}


def swatch(colour, tips):
    """the strands the locks are cut from: eight across (Locks' columns), the root at v 0; each column a shade of its own"""
    def f(p, n):
        c = K.Coat(len(p), tint=0, smooth=.18, weave=0)
        u, v = p[:, 0] / SWATCH, p[:, 2] / SWATCH
        col = np.floor(np.clip(u, 0, .999) * A.COLUMNS)
        shade = .80 + .40 * ((col * .618) % 1)
        fine = .5 + .5 * np.sin(u * 2 * np.pi * 52 + 2.2 * np.sin(v * 3 + col * 1.7))
        fine = .6 * fine + .4 * (.5 + .5 * np.sin(u * 2 * np.pi * 23 + 1.3 * np.sin(v * 4 + col)))
        c.own[:] = (colour + (tips - colour) * np.clip(v, 0, 1)[:, None]) * (shade * (.45 + .55 * v ** .6) * (.55 + .65 * fine))[:, None]
        c.h += .0003 * fine
        return c
    return f


SWATCH = .030  # m across


def flat_swatch():
    """a square of plain surface facing forward: (vertices, faces)"""
    return np.array([[0, 0, 0], [SWATCH, 0, 0], [SWATCH, 0, SWATCH], [0, 0, SWATCH]], float), np.array([[0, 1, 2], [0, 2, 3]])


def grown(locks, dist, segs, fall):
    """a set of locks as triangles that face out: (vertices, normals, (column, height) uv, faces, roots)"""
    v, n, uv, _, _, quads, root = locks.grow(dist, segs, .0009, fall, 2)
    f = np.concatenate([quads[:, [0, 1, 2]], quads[:, [0, 2, 3]]])
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    face_n = np.cross(b - a, c - a)
    flip = (face_n * n[f].sum(1)).sum(1) < 0
    f[flip] = f[flip][:, ::-1]
    return v, unit(n), uv, f[np.linalg.norm(face_n, axis=1) > 1e-10], root


def clear_of(person):
    """what his locks lie on: his head, its hair and beard, the neck tube, and the helmet's pads and strap"""
    tube, hat = H.near(S.gaiter(), (-.13, -.14, 1.44), (.13, .14, 1.66), .005), soft_hat(person)
    return lambda p: np.minimum(np.minimum(person.skin(p), tube(p)), hat(p) + .0005)


def soft_hat(person):
    """the helmet's pads and strap, which press the hair and the beard flat"""
    return H.near(S.helmet_soft(person.skin), (-.13, -.14, 1.55), (.13, .12, 1.80), .005)


def not_pressed(person, locks):
    """a set of locks without those that grow under the pads and the strap"""
    return locks.kept(soft_hat(person)(locks.root + locks.n * .004) > .0035)


def hidden():
    """the head nobody sees: under the helmet, behind the goggles, or in the neck tube"""
    def eyes(p):
        a, rho, dz = S.goggle_space(p)
        return (S.goggle_outline(a, dz) < -.013) & (p[:, 1] < 0) & (rho < S.GOG_R - .008)
    return lambda p: (S._shell(p) < -.012) & (p[:, 2] > S.helmet_edge(p) + .014) | eyes(p) | (p[:, 2] < HAIR_Z)
