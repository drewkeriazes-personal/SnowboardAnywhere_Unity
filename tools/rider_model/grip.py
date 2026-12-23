"""
The hand opened to hold a board: the gloves' and mitts' shape keys Grip_L and Grip_R.

The modelled hand is a loose fist, right round a ski pole. A board is 2.2 cm thick and comes out of the hand past the
fingertips, so the key opens the fingers into a hook and lays the thumb along the palm. Each vertex goes with the parts
of the fist it is nearest (the palm, a finger's bone, the thumb's), each part from its place in the fist to its place in
the hook. The hook holds a board two ways, both used by GearCarry.cs:
    hooked: the edge in the crook of the fingers (EDGE), the board running up from it past the palm, HOOK_LEAN off the
            hand's own line, the palm on one face and the fingertips on the other
    cupped: the edge on the palm (CUP) with the fingers up one face

Frame: the left hand's, from its joint: (off the back of the hand, toward the wrist's back, up the arm); the palm is -x,
the thumb -y, the fingers down.
"""
import numpy as np

import kit_shapes as K

EDGE, HOOK_LEAN = (-0.022, -0.108), 20.0  # the board's middle at its edge (across, up); degrees
CUP = (-0.019, -0.075)
HOOK = [(0.0030, -0.1155), (-0.0275, -0.1235), (-0.0500, -0.1015)]  # each finger's last three joints (across, up)
THUMB = [(-0.006, -0.032, -0.030), (-0.0035, -0.0530, -0.054), (-0.0030, -0.0740, -0.076), (-0.0060, -0.0880, -0.0960)]
SOFT = 0.0025  # m: how far a crease between two parts is shared


def _bones(mitt):
    """[(a, b, radius, a opened, b opened)] of the parts that move"""
    out = []
    for y, r, k in ([K.MITTEN] if mitt else K.FINGERS):
        pts, rs = K.finger_line(y, r, k)
        to = pts[:2] + [(x, p[1], z) for p, (x, z) in zip(pts[2:], HOOK)]
        out += [(pts[i], pts[i + 1], rs[i], to[i], to[i + 1]) for i in (1, 2, 3)]
    th, to = (K.MITTEN_THUMB, [THUMB[0], THUMB[1], THUMB[3]]) if mitt else (K.THUMB, THUMB)
    out += [(th[i], th[i + 1], 0.0165 if mitt else 0.0138, to[i], to[i + 1]) for i in range(len(th) - 1)]
    return [tuple(np.array(x, float) if np.ndim(x) else x for x in b) for b in out]


def _frame(a, b):
    """a part's axes: along it, across the hand, and off both"""
    d = (b - a) / np.linalg.norm(b - a)
    s = np.array([0.0, 1.0, 0.0]) - d * d[1]
    s /= np.linalg.norm(s)
    return np.stack([d, s, np.cross(d, s)], axis=1)


def opened(q, mitt=False):
    """the points `q` of the fist's surface with the hand opened"""
    flat = np.column_stack([q[:, 0], q[:, 1] - np.clip(q[:, 1], -K.MITTEN_HALF, K.MITTEN_HALF), q[:, 2]]) if mitt else q
    palm = np.maximum(np.abs(q[:, 0]) - 0.0205, 0) ** 2 + np.maximum(-0.0965 - q[:, 2], 0) ** 2
    near, to = [np.sqrt(palm) + np.where(q[:, 1] < -0.046, 0.02, 0)], [q]
    bones = _bones(mitt)
    fingers = 3 if mitt else 12
    for i, (a, b, r, a1, b1) in enumerate(bones):
        p = flat if i < fingers else q
        t = np.clip((p - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
        near.append(np.abs(np.linalg.norm(p - a - t[:, None] * (b - a), axis=1) - r))
        own, new = _frame(a, b), _frame(a1, b1)
        c = (q - a) @ own
        c[:, 0] *= np.where(np.abs(c[:, 0] / np.linalg.norm(b - a) - .5) < .5, np.linalg.norm(b1 - a1) / np.linalg.norm(b - a), 1)
        to.append(a1 + c @ new.T)
    near = np.stack(near, axis=1)
    w = np.exp(-(near - near.min(1, keepdims=True)) / (SOFT * (1.6 if mitt else 1)))
    w[w < .02] = 0
    w /= w.sum(1, keepdims=True)
    return np.einsum("nk,nkj->nj", w, np.stack(to, axis=1))


def hooked(edge, inward, far):
    """
    (the board's middle at its edge, the fingers' direction, the palm's, the hand's place that is on the edge) for the edge in
    the crook of the fingers: `inward` from the edge into the board, `far` the face the fingertips are on
    """
    c, s = np.cos(np.radians(HOOK_LEAN)), np.sin(np.radians(HOOK_LEAN))
    u, n = np.array(inward, float), np.array(far, float)
    return np.array(edge, float), n * s - u * c, u * s + n * c, EDGE


def cupped(edge, inward, far):
    """the same with the edge on the palm and the fingers up the face `far`"""
    return np.array(edge, float), np.array(far, float), np.array(inward, float), CUP


def add_keys(objects):
    """the shape keys Grip_L and Grip_R on the gloves and the mitts (Blender objects)"""
    for ob in objects:
        co = np.empty(len(ob.data.vertices) * 3)
        ob.data.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3)
        side = np.sign(co[:, 0])
        q = co * np.stack([side, np.ones(len(co)), np.ones(len(co))], axis=1)
        q = opened(q - K.HAND, "Mitt" in ob.name) + K.HAND
        q[:, 0] *= side
        if ob.data.shape_keys is None:
            ob.shape_key_add(name="Basis", from_mix=False)
        for key, s in (("Grip_L", 1), ("Grip_R", -1)):
            ob.shape_key_add(name=key, from_mix=False).data.foreach_set("co", np.where((side == s)[:, None], q, co).ravel())


def drive(objects, gripping):
    """the right hand's key set to how far it is on something it holds"""
    for ob in objects:
        if ob.data.shape_keys:
            ob.data.shape_keys.key_blocks["Grip_R"].value = gripping
