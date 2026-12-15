"""
The renders' stand-in board (never exported: the game builds its deck in code, its outline following the picked board
and BoardFlex bending it). RiderRig's outline (1.56 m long, 0.13 m half-width at the nose and 0.92 of that at the
tail, 0.12 m rounded tips, 0.022 m thick), with what the game's deck would want to look as good: a rounded edge, a
nose and tail kick, a thin dark sidewall, a glossy topsheet and a base in another colour. The two Binding meshes sit
where RiderRig puts its bindings.
"""
import math

import bpy
import numpy as np

import poses

L, WIDTH, TIP, THICK, EDGE_R = 0.78, 0.13, 0.12, 0.022, 0.006
KICK_LEN, KICK_RISE = 0.24, 0.055  # the last 24 cm of each end turn up 5.5 cm
TOPSHEET, SIDEWALL, BASE = (0.86, 0.87, 0.88), (0.02, 0.02, 0.022), (0.85, 0.62, 0.12)
# RiderRig.Snowboard, regular: (z along the board, three.js; yaw in degrees), the binding 2.5 cm above the deck origin
BINDINGS = ((-0.28, 15.0), (0.30, -6.0))
BINDING_Y = 0.025


def outline(y):
    """the half-width at `y` along the board (Blender -y is the nose)"""
    t = np.clip((y + L - TIP) / (2 * (L - TIP)), 0, 1)
    w = WIDTH * (1 - 0.08 * t)
    e = np.abs(y) - (L - TIP)
    return np.maximum(np.where(e <= 0, w, w * np.sqrt(np.maximum(0.0, 1 - (e / TIP) ** 2))), 0.003)


def kick(y):
    e = np.maximum(np.abs(y) - (L - KICK_LEN), 0) / KICK_LEN
    return KICK_RISE * e * e


def _section(w, n_arc=5):
    """a rounded-rectangle cross section, counter-clockwise from the top's right end: (x, z) pairs"""
    r = min(EDGE_R, w * 0.9)
    pts = []
    for cx, cz, a0, a1 in ((w - r, THICK - r, 90, 0), (w - r, r, 0, -90), (-(w - r), r, -90, -180),
                           (-(w - r), THICK - r, 180, 90)):
        for a in np.linspace(math.radians(a0), math.radians(a1), n_arc):
            pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    return pts


def deck(coll, mat):
    ys = np.linspace(-L, L, 121)
    rings = [[(x, y, z + kick(y)) for x, z in _section(outline(y))] for y in ys]
    m = len(rings[0])
    verts = [v for ring in rings for v in ring]
    faces = [(i * m + j, i * m + (j + 1) % m, (i + 1) * m + (j + 1) % m, (i + 1) * m + j)
             for i in range(len(ys) - 1) for j in range(m)]
    faces += [tuple(range(m)), tuple(range((len(ys) - 1) * m, len(ys) * m))[::-1]]
    me = bpy.data.meshes.new("board")
    me.from_pydata(verts, [], faces)
    me.validate()
    for name, rgb, rough in (("topsheet", TOPSHEET, 0.18), ("sidewall", SIDEWALL, 0.5), ("base", BASE, 0.35)):
        me.materials.append(mat(name, rgb, rough))
    section_z = np.array([z for _, z in _section(WIDTH)])
    kinds = np.where(section_z > THICK - 0.002, 0, np.where(section_z < 0.002, 2, 1))
    idx = [int(min(kinds[f[0] % m], kinds[f[1] % m])) if n < len(faces) - 2 else 1 for n, f in enumerate(faces)]
    me.polygons.foreach_set("material_index", idx)
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(40))
    ob = bpy.data.objects.new("board", me)
    coll.objects.link(ob)
    return ob


def board(coll, mat):
    """the deck with the two bindings on it (linked copies of the Binding mesh), parented so they move with it"""
    ob = deck(coll, mat)
    src = bpy.data.objects["Binding"]
    for z3, ang in BINDINGS:
        b = bpy.data.objects.new("binding", src.data)
        coll.objects.link(b)
        b.parent = ob
        b.location = poses.three_point(0, BINDING_Y, z3)
        b.rotation_euler = (0, 0, math.radians(ang))
    return ob
