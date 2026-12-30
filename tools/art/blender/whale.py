"""The sky whale: `whale` (rigged, about 90 m) and the rock crust `whale_crust_1..8` that disguises it as a floating island.

Run:  blender -b --factory-startup -t 4 -P tools/art/blender/whale.py -- whale
      blender -b --factory-startup -t 4 -P tools/art/blender/whale.py -- crust          (all eight pieces, or one: whale_crust_3)
      blender -b --factory-startup -t 4 -P tools/art/blender/whale.py -- scene          (reads the exported files: review renders, and a check
                                                                                        that nothing of the sleeping whale shows)

Space: metres, front -Y, up +Z, origin = centre of the top of the back. The crust uses the same origin.
The body is a sculpt driven by curves along its length (half width, top, widest height, bottom), so its silhouette is edited as numbers.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

import creature as cr  # noqa: E402
import swlib as sw  # noqa: E402
from creature import FLIP, V, Field, Paint, smax, step, unit  # noqa: E402

sw.PALETTE.update({"iris_whale": "#E39B36", "iris_amber": "#9A5A24", "whale_rune": "#8FF0E0"})


# ------------------------------------------------------------------ curves along the body
def curve(*rows):
    """Smooth monotone curve through (y, value) pairs (no overshoot)."""
    x, v = np.array(rows, float).T
    h, d = np.diff(x), np.diff(v) / np.diff(x)
    m = np.zeros(len(x))
    m[0], m[-1] = d[0], d[-1]
    for i in range(1, len(x) - 1):
        if d[i - 1] * d[i] > 0:
            a, b = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (a + b) / (a / d[i - 1] + b / d[i])

    def f(y):
        y = np.clip(np.asarray(y, float), x[0], x[-1])
        i = np.clip(np.searchsorted(x, y) - 1, 0, len(h) - 1)
        t = (y - x[i]) / h[i]
        return (v[i] * (1 + 2 * t) * (1 - t) ** 2 + m[i] * h[i] * t * (1 - t) ** 2 + v[i + 1] * t * t * (3 - 2 * t) + m[i + 1] * h[i] * t * t * (t - 1))
    return f


FRONT, REAR = -41.0, 42.7
WIDTH = curve((-41, 0.8), (-40.6, 4.6), (-39.8, 7.8), (-38, 11.0), (-35, 13.6), (-31, 15.4), (-26, 16.4), (-20, 16.9), (-10, 17.0), (0, 16.7), (8, 15.4), (14, 13.3), (20, 10.4), (26, 7.1), (32, 4.4), (37, 2.8), (40, 2.2), (42.7, 1.3))
TOP = curve((-41, -10.0), (-40.6, -8.0), (-39.8, -6.3), (-38, -4.2), (-35, -2.35), (-31, -1.15), (-26, -0.56), (-20, -0.45), (6, -0.45), (12, -0.75), (18, -1.65), (24, -3.0), (30, -4.4), (36, -5.5), (40, -6.15), (42.7, -6.78))
MID = curve((-41, -10.4), (-38, -9.7), (-31, -9.3), (-20, -9.6), (0, -9.7), (14, -9.1), (26, -8.0), (36, -7.2), (40, -7.0), (42.7, -6.95))
LIP = curve((-42.5, -11.3), (-38, -11.8), (-33, -11.6), (-29.5, -10.6), (-26.5, -8.9), (-24.5, -8.7), (-22, -10.0), (-18, -13.0), (-14.5, -15.6), (-10, -16.7), (-4, -17.0), (3, -17.2), (10, -16.6))
LOW = curve((-41, -11.6), (-31, -12.3), (-27, -13.4), (-22, -17.2), (-16, -19.5), (-8, -20.0), (0, -19.3), (8, -17.7), (14, -15.9), (20, -13.8), (26, -11.8), (32, -10.1), (37, -8.7), (40, -7.8), (42.7, -7.12))
POUCH = curve((-42.0, -14.0), (-41.5, -15.0), (-40.6, -16.0), (-39.0, -17.4), (-36.5, -18.9), (-32, -20.5), (-26, -21.5), (-20, -21.7), (-13, -21.25), (-6, -20.6), (0, -19.65), (6, -18.35), (10.5, -16.75))
FLAT = curve((-41, 2.4), (-36, 3.2), (-30, 4.0), (6, 4.1), (14, 3.4), (22, 2.7), (32, 2.2), (45.5, 2.0))

EYE_R = 2.8
EYE_C = V(14.05, -31.0, -6.6)
EYE_L = unit(V(0.70, -0.71, -0.07))
BLOW = V(0.0, -26.5)


def ball_dir(psi, beta, B):
    """Direction psi degrees away from the look axis, beta around it (0 = local right, 90 = up)."""
    p, b = math.radians(psi), math.radians(beta)
    return B @ V(math.sin(p) * math.cos(b), math.sin(p) * math.sin(b), math.cos(p))


def ring_at(b):
    """Fold around the left eye at angle b: (middle, half width) in degrees from the look axis, thickness in metres. Heavy brow on top, light lid below."""
    up, out = math.sin(math.radians(b)), max(math.cos(math.radians(b)), 0)
    t = 0.60 + 0.42 * max(up, 0) ** 0.8
    hw = math.degrees(t / (1.1 * EYE_R))
    return 43.0 - 3.5 * out - 3.0 * max(up, 0) + 1.0 * max(-up, 0) + hw, hw, t


def ring_out(b):
    """Distances from the look axis: edge of the fold's crest and the steps of its foot (first, second, rim)."""
    c, hw, t = ring_at(b)
    up = max(math.sin(math.radians(b)), 0)
    return (EYE_R * (1.10 + 0.07 * up) + 0.70 * t) * math.sin(math.radians(c + 0.60 * hw)), 0.50 - 0.12 * up, 1.05 - 0.25 * up, 1.65 - 0.45 * up


def body_shape(P):
    """Super-elliptic sections, distance measured outward from the middle of each section."""
    x, y, z = np.abs(P[:, 0]), P[:, 1], P[:, 2]
    w, t, c, b = WIDTH(y), TOP(y), MID(y), LOW(y)
    up = z > c
    h = np.where(up, t - c, c - b)
    n = np.where(up, FLAT(y), 2.5)
    r = ((x / w) ** n + (np.abs(z - c) / h) ** n) ** (1 / n)
    s = np.sqrt(x * x + (z - c) ** 2)
    d = np.where(r < 1e-3, -np.minimum(w, h), s - s / np.maximum(r, 1e-3))
    return np.maximum(d, np.maximum(-40.2 - y, y - REAR))


_LATTICE = np.random.RandomState(11).uniform(-1, 1, (64, 64))


def blotch(x, y, size, seed=0):
    """Soft random hills, about -1..1, `size` metres apart."""
    u, v = x / size + 17.3 * seed + 200, y / size + 9.1 * seed + 200
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    a, b = u - i, v - j
    a, b = a * a * a * (a * (a * 6 - 15) + 10), b * b * b * (b * (b * 6 - 15) + 10)
    g = lambda p, q: _LATTICE[p % 64, q % 64]
    return (g(i, j) * (1 - a) + g(i + 1, j) * a) * (1 - b) + (g(i, j + 1) * (1 - a) + g(i + 1, j + 1) * a) * b


def wave(a, seed=0.0):
    return 0.80 * blotch(a, a * 0 + 3.7 * seed, 3.6, 1) + 0.35 * blotch(a, a * 0 + 5.1 * seed, 1.9, 2)


def moss_edge(P):
    """< 0 on the mossy top: from the brow to two thirds of the length, rounded at the tail, with an uneven hanging border."""
    x, y, z = P[:, 0], P[:, 1], P[:, 2]
    side = TOP(y) - 2.6 + 1.05 * wave(y + 40 * (x > 0)) - z
    r = ((np.abs(x) / (1.32 * WIDTH(y))) ** 2.5 + (np.maximum(y + 5, 0) / 25.5) ** 2.5) ** 0.4
    rear = (r - 1) * 19 + 1.1 * wave(x, 1.0)
    front = -38.3 + 1.0 * wave(x, 2.0) - y
    eye = 4.80 - np.sqrt((np.abs(x) - EYE_C[0]) ** 2 + (y - EYE_C[1]) ** 2 + (z - EYE_C[2]) ** 2)
    return smax(smax(smax(side, rear, 1.6), front, 1.6), eye, 1.0)


def plan(x, y):
    """0 in the middle of the mossy field, 1 along its edge, seen from above."""
    return ((np.abs(x) / (0.93 * WIDTH(y))) ** 3 + (np.maximum(y + 5, 0) / 25.0) ** 3 + (np.maximum(-13 - y, 0) / 25.0) ** 3) ** (1 / 3)


KNOLLS = ((6.5, 4.0, 0.80, 3.9), (-8.4, 2.4, 0.60, 3.4), (-4.9, 13.2, 0.55, 3.2), (6.8, -13.0, 0.45, 3.6))   # x, y, height, radius: a hill for each tree, one for the stones


def bumps(x, y):
    """Low waves and a few knolls. The way to the head stays flat."""
    h = 0.28 * blotch(x, y, 9.0, 3) + 0.10 * blotch(x, y, 4.2, 4)
    for x0, y0, up, r in KNOLLS:
        h = h + up * np.exp(-((x - x0) ** 2 + (y - y0) ** 2) / (r * r))
    return h


def relief(P):
    """Height of the moss carpet over the skin: a soft lip, low bumps and a raised rim like a shallow bowl."""
    x, y = P[:, 0], P[:, 1]
    m = moss_edge(P)
    top = step(-6.5, -2.0, P[:, 2] - TOP(y))
    q = plan(x, y)
    rim = 1.40 * np.exp(-((q - 0.85) / 0.105) ** 2) * (0.85 + 0.35 * blotch(x, y, 11.0, 5))
    zero = bumps(np.zeros(1), np.zeros(1))[0]
    return step(0.30, -0.30, m) * 0.45 + top * step(0.0, -2.0, m) * (rim + bumps(x, y) - zero)


def whale_field():
    f = Field()
    f.add(lambda P: body_shape(P) - relief(P))
    f.ball((0, -33.6, -7.9), (12.4, 7.55, 4.0), 1.6)                                          # round snout
    f.ball(EYE_C - EYE_L * 1.5, 4.2, 3.0, mirror=True)                                        # brow and cheekbone
    f.ball((12.8, -12.2, -13.0), (4.4, 5.4, 3.0), 3.5, mirror=True)                           # shoulder of the fin
    f.ball((0, BLOW[1], float(TOP(BLOW[1])) - 0.05), (2.5, 2.7, 0.85), 0.9)                     # blowholes
    f.ball(EYE_C, EYE_R * 1.085, 0.15, op="sub", mirror=True)                                 # the eye sits in here
    f.cone(EYE_C + EYE_L * 1.2, EYE_C + EYE_L * 7, 2.55, 2.75, 0.15, op="sub", mirror=True)
    f.ball((0, 40.9, -6.95), (4.2, 3.0, 0.78), 1.2)                                           # flat root of the fluke
    for y, r in ((23.5, 1.0), (27.4, 0.95), (31.0, 0.85), (34.3, 0.75), (37.2, 0.62)):        # knuckles on the tail
        f.ball((0, y, float(TOP(y)) - 0.15), (r * 0.9, r * 1.35, r), 1.0)
    return f


# ------------------------------------------------------------------ skeleton
JOINTS = dict(body=(0, 0, -9.5), head=(0, -19.0, -8.5), jaw=(0, -24.0, -10.5), spine_1=(0, 11.0, -8.6), spine_2=(0, 19.0, -7.8), spine_3=(0, 27.0, -7.3), spine_4=(0, 34.0, -7.1), fluke=(0, 41.0, -7.0),
              fin_l_1=(16.6, -11.1, -15.1), fin_l_2=(24.6, -6.6, -17.2))


def whale_bones():
    j = JOINTS
    b = [("root", None, (0, 0, 0)), ("body", "root", j["body"]), ("head", "body", j["head"]), ("jaw", "head", j["jaw"])]
    parent = "body"
    for n in ("spine_1", "spine_2", "spine_3", "spine_4", "fluke"):
        b.append((n, parent, j[n]))
        parent = n
    for s, m in (("l", 1), ("r", -1)):
        b += [(f"fin_{s}_1", "body", tuple(V(*j["fin_l_1"]) * V(m, 1, 1))), (f"fin_{s}_2", f"fin_{s}_1", tuple(V(*j["fin_l_2"]) * V(m, 1, 1)))]
    return b


CHAIN = [("head", None, 0), ("body", -19.0, 6.0), ("spine_1", 11.0, 5.0), ("spine_2", 19.0, 4.6), ("spine_3", 27.0, 4.2), ("spine_4", 34.0, 3.6), ("fluke", 41.0, 2.6)]


def spine_weights(ob, jaw=None):
    """Bend smoothly along the body. jaw(P) -> 0..1 takes its share first."""
    P = cr.verts_of(ob)
    y = P[:, 1]
    names = [c[0] for c in CHAIN]
    W = np.ones((len(P), len(names)))
    for i, (_, at, soft) in enumerate(CHAIN):
        if at is not None:
            t = step(at - soft, at + soft, y)
            W[:, i] *= t
            W[:, i - 1] *= 1 - t
            for k in range(i - 1):
                W[:, k] *= 1 - t
    W /= W.sum(1, keepdims=True)
    if jaw is not None:
        k = jaw(P)
        W = np.concatenate([W * (1 - k)[:, None], k[:, None]], 1)
        names = names + ["jaw"]
    return cr.put_weights(ob, names, W)


# ------------------------------------------------------------------ parts
def grid_mesh(name, G, mats, slots, close=None):
    """Mesh from a grid of points G[row][col]; slots(row, col) -> index into mats."""
    G = np.asarray(G, float)
    r, c = G.shape[:2]
    faces, mi = [], []
    for j in range(r - 1):
        for i in range(c - 1):
            faces.append((j * c + i, j * c + i + 1, (j + 1) * c + i + 1, (j + 1) * c + i))
            mi.append(slots(j, i))
    ob = sw.from_mesh(name, G.reshape(-1, 3), faces, mats[0])
    for m in mats[1:]:
        ob.data.materials.append(sw.mat(m))
    ob.data.polygons.foreach_set("material_index", mi)
    return ob


def weld(ob, dist=1e-3, outward=None):
    """Merge equal points, drop zero faces, make the normals point away from `outward`."""
    bm = sw.bmesh.new()
    bm.from_mesh(ob.data)
    sw.bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist)
    sw.bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=dist)
    bm.normal_update()
    if outward is not None and sum((f.calc_center_median() - Vector(outward(f.calc_center_median()))).dot(f.normal) * f.calc_area() for f in bm.faces) < 0:
        sw.bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()
    return ob


PLEATS = 7.5


LIPS = ((-1.95, -0.75), (-1.75, 0.50), (-1.05, 0.98), (-0.25, 0.72), (0.22, -0.15), (0.27, -1.15), (0.06, -2.0))      # section of the lower lip: outward, up


def pouch(f):
    """Lower lip, pleated throat and the dark mouth floor: one shell that opens with the jaw and stretches into the belly."""
    rows = [-42.0, -41.8, -41.2, -40.1, -38.4, -36.0, -33.0, -30.0, -27.2, -24.6, -21.8, -19.0, -16.2, -13.2, -9.6, -5.4, -0.8, 4.4, 10.0]
    cols_per = 4
    np_ = int(PLEATS * cols_per)
    lip_w = lambda y: float(WIDTH(min(y + 1.0, 44)) + 0.55) * float(np.clip((y + 42.0) / 0.25, 0, 1)) ** 0.5
    G = []
    for y in rows:
        w = lip_w(y)
        lip, low = float(LIP(y)), float(POUCH(y))
        roll = float(step(-17.0, -27.0, y))
        tuck = float(step(-26.0, -20.5, y))
        # outward direction of the lip seen from above: sideways along the cheeks, forward at the chin
        e = 0.12
        tx, ty = lip_w(y + e) - lip_w(max(y - e, -42.0)), e + min(e, y + 42.0)
        ox, oy = unit(V(ty, -tx, 0))[:2] if y > -41.99 else (0.0, -1.0)
        x0 = w - 1.15 * tuck
        deep = min(3.3, 0.42 * (lip - low))
        z1 = lip - 2.5 * roll
        if tuck > 0:                                                                    # the lip melts into the belly's section
            u = min(max((float(MID(y)) - lip) / max(float(MID(y)) - low, 0.1), 0), 0.95)
            x0 = x0 * (1 - tuck) + tuck * (float(WIDTH(y)) * (1 - u ** 2.35) ** (1 / 2.35) - 0.9)
        line = [(0.0, y + 1.9 * (y < -41), lip - deep - 0.3), (max(x0 - 4.5, 0) * 0.8, y + 1.9 * (y < -41), lip - deep * 0.8 - 0.2)]
        for off, dz in LIPS:
            line.append((max(x0 + ox * off * roll - 0.3 * tuck * (off < -1.8), 0.0), y + oy * off * roll, lip + dz * roll))
        # from the crease under the lip down to the keel; behind the mouth the section is the belly's own
        n = 2.35
        k = float(step(-26.0, -15.0, y))
        W = (w - 0.35 * roll) * (1 - k) + (float(WIDTH(y)) + 0.10) * k
        M = lip * (1 - k) + float(MID(y)) * k
        s1 = min(max((M - (lip - 2.5 * roll)) / max(M - low, 0.1), 0), 0.9)
        f0 = math.asin(s1 ** (n / 2))
        ph = np.linspace(f0, math.pi / 2, 160)
        X = np.maximum(W * np.cos(ph) ** (2 / n) - 0.65 * tuck * np.linspace(1, 0, 160) ** 3, 0)
        Z = M - (M - low) * np.sin(ph) ** (2 / n)
        L = np.concatenate([[0], np.cumsum(np.hypot(np.diff(X), np.diff(Z)))])
        gap = L[-1] / PLEATS
        amp = min(0.70, gap * 0.36) * float(step(9.5, -8.0, y)) * float(step(-42.0, -38.6, y))
        for i in range(np_ + 1):
            u = i / cols_per
            t = u / PLEATS * L[-1]
            q = V(np.interp(t, L, X), np.interp(t, L, Z))
            a, b = min(t + 0.05, L[-1]), max(t - 0.05, 0)
            d = V(np.interp(a, L, X) - np.interp(b, L, X), np.interp(a, L, Z) - np.interp(b, L, Z))
            d /= max(np.linalg.norm(d), 1e-9)
            nrm = V(-d[1], d[0])
            nrm = nrm if nrm[0] - nrm[1] > 0 else -nrm
            q = q + nrm * amp * (abs(math.sin(math.pi * u)) ** 0.55 * 1.35 - 0.95)
            if y < -41.99:
                q = V(0, z1)
            line.append((max(q[0], 0.0) if i < np_ else 0.0, y, q[1]))
        G.append(line)
    G = np.array(G)
    G[0, :, 0] = 0
    # behind the mouth the shell lies on the belly: never under the skin, its rim tucked in
    for j, y in enumerate(rows):
        if y < -25.5:
            continue
        k = float(step(-25.5, -22.5, y))
        first = 2 + len(LIPS)
        for i in range(2, G.shape[1]):
            q = G[j, i][None]
            want = -0.70 if i <= first else 0.18
            if y > 9.9:
                want = -0.35
            for _ in range(4):
                d = float(f(q)[0])
                miss = want - d
                if (miss > 0 or i <= first or y > 9.9) and abs(miss) < 3.5:
                    q = q + f.normal(q, 0.05) * np.clip(miss, -1.2, 1.2) * k
            q[0, 0] = max(q[0, 0], 0) if i < G.shape[1] - 1 else 0
            G[j, i] = q[0]
    slot = lambda j, i: 2 if i < 2 else (0 if i < 2 + len(LIPS) else 1)
    parts = []
    for s in (1, -1):
        o = grid_mesh("pouch", G * V(s, 1, 1), ["whale_back", "whale_belly", "nose_dark"], slot)
        if s == -1:
            o.data.flip_normals()
        parts.append(o)
    ob = weld(sw.join(parts, "pouch"), 2e-3, lambda p: (0, p.y, -12.5))
    bm = sw.bmesh.new()
    bm.from_mesh(ob.data)
    sw.bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == 2 and f.calc_center_median().y > -25.5], context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.shade_smooth()
    ob.data.update()
    P, N = cr.verts_of(ob), np.array([v.normal[:] for v in ob.data.vertices])
    k = step(-3.0, 4.0, P[:, 1])[:, None]
    N = N * (1 - k) + f.normal(P, 0.3) * k
    cr.set_vec(ob, N / np.linalg.norm(N, axis=1, keepdims=True))
    ob.data.attributes.new("lit", "FLOAT", "POINT").data.foreach_set("value", np.where((f(P) < 0.03) & (P[:, 1] > -21), 0.90, 0).astype(np.float32))
    sw._face_attr(ob.data, "rnd", 0.5)
    sw._face_attr(ob.data, "edge", 0.0)
    sw.metric_uv(ob)
    return ob


def smooth(ob, centre, rnd):
    """Finish a small curved shell: welded, facing away from `centre`, smooth."""
    weld(ob, 1e-3, lambda p: centre)
    ob.data.shade_smooth()
    ob.data.update()
    cr.set_vec(ob, np.array([v.normal[:] for v in ob.data.vertices]))
    sw._face_attr(ob.data, "rnd", rnd)
    sw.metric_uv(ob)
    return ob


def rim_at(b):
    """Inner rim of the socket at angle b around the left eye, in degrees from the look axis: an almond, longer toward its corners. 0 is the corner toward the tail."""
    side = abs(math.cos(math.radians(b)))
    return 40.0 + 15.0 * side ** 2.4 + (2.0 if 200 < b < 340 else 0.0)


def folds(q, b):
    """Creases in the swollen skin around the eye. q runs from the rim (0) to where the plain skin begins (1). Two deep lines over the eye, one bag below, crow's feet in the corners."""
    r = math.radians(b)
    up, low = max(math.sin(r), 0) ** 0.5, max(-math.sin(r), 0) ** 0.5
    side = abs(math.cos(r)) ** 5
    wob = 0.030 * math.sin(2 * r + 0.7) + 0.018 * math.sin(5 * r + 2.1)
    h = 0.0
    for at, wide, brow, bag in ((0.15, 0.040, 0.20, 0.13), (0.36, 0.045, 0.24, 0.17), (0.60, 0.050, 0.15, 0.07), (0.80, 0.045, 0.07, 0.0)):
        h -= (brow * up + bag * low) * (1 + 0.3 * math.sin(3 * r + 9 * at)) * math.exp(-((q - at - wob) / wide) ** 2)
    return h - side * 0.10 * (0.5 + 0.5 * math.cos(7.5 * r + 3 * q)) * math.sin(math.pi * min(q * 1.25, 1))


def socket(f, skin):
    """Folded skin around the left eye. Its outer rim lies on the plain skin, its inner rim tucks in over the lids, which the game draws itself (SkyWhaleEye.cs)."""
    B, n, R = np.array(cr.frame(EYE_L)), 48, EYE_R
    G = []
    for i in range(n):
        b = 360 * i / n
        e = B[:, 0] * math.cos(math.radians(b)) + B[:, 1] * math.sin(math.radians(b))
        psi = math.radians(rim_at(b))
        last, steps = ring_out(b)[0], ring_out(b)
        r0, r1 = 1.075 * R * math.sin(psi), last + steps[3]

        def surf(rho):
            q = skin.cast(EYE_C + e * rho + EYE_L * 14, -EYE_L, 26)
            return (q[0] - EYE_C) @ EYE_L if q else -9.0

        def ball(k, rho):
            return math.sqrt(max((k * R) ** 2 - rho * rho, 0.0))
        row = [EYE_C + e * (r0 + 0.16) + EYE_L * (ball(0.99, r0 + 0.16) - 0.05), EYE_C + e * (r0 + 0.02) + EYE_L * ball(1.062, r0 + 0.02), EYE_C + e * r0 + EYE_L * (ball(1.075, r0) + 0.06)]
        h0, h1 = ball(1.075, r0) + 0.10, surf(r1) + 0.05
        for j in range(1, 23):                                                           # one soft swelling from the lids to the plain skin, so that no ditch runs around the eye
            q = j / 23
            rho = r0 + (r1 - r0) * q
            h = h0 + (h1 - h0) * float(step(0, 1, q)) * 0.6 + (h1 - h0) * q * 0.4 + 0.30 * math.sin(math.pi * q ** 0.8)
            row.append(EYE_C + e * rho + EYE_L * max(h + folds(q, b), surf(rho) + 0.04))
        row.append(EYE_C + e * r1 + EYE_L * (surf(r1) - 0.16))
        G.append(row)
    G.append(G[0])
    o = grid_mesh("socket", np.array(G), ["whale_back"], lambda j, i: 0)
    weld(o, 1e-3, lambda p: EYE_C)
    o.data.shade_smooth()
    o.data.update()
    P = cr.verts_of(o)
    N = np.array([v.normal[:] for v in o.data.vertices])
    L = (P - EYE_C) - np.outer((P - EYE_C) @ EYE_L, EYE_L)
    out = np.array([ring_out(math.degrees(math.atan2(l @ B[:, 1], l @ B[:, 0])) % 360) for l in L], dtype=object)
    rim = np.linalg.norm(L, axis=1) > np.array([o_[0] + o_[3] for o_ in out], float) - 0.12        # only the outermost row takes the light of the plain skin
    N[rim] = f.normal(P[rim], 0.2)
    cr.set_vec(o, N)
    sw._face_attr(o.data, "rnd", 0.5)
    sw.metric_uv(o)
    uv = o.data.uv_layers.active.data                                                  # one flat map over all of it: a box map shows as tiles in the close-up
    for l in o.data.loops:
        p = P[l.vertex_index] - EYE_C
        uv[l.index].uv = (p @ B[:, 0], p @ B[:, 1])
    return [cr.hold(o, "head"), cr.hold(cr.mirrored(o), "head")]


def baleen():
    """Pleated curtain behind the upper lip, seen when the mouth opens."""
    G, n = [], 30
    for i in range(n + 1):
        t = i / n
        y = -39.6 + 14.0 * t
        fold = 0.17 * (-1) ** i
        z, deep = float(LIP(y)), 2.0 * math.sin(math.pi * min(t * 1.25 + 0.10, 1 - 0.55 * max(t - 0.5, 0))) ** 0.6
        x = float(WIDTH(y)) * 0.93 - 1.35
        G.append([(x + fold, y, z + 0.9), (x + fold - 0.10, y, z + 0.3 - deep), (x + fold - 0.45, y, z + 0.3 - deep * 0.93)])
    o = grid_mesh("baleen", G, ["whale_belly"], lambda j, i: 0)
    smooth(o, V(0, -30, -11), 0.4)
    return [cr.hold(o, "head"), cr.hold(cr.mirrored(o), "head")]


# ------------------------------------------------------------------ decoration
class Skin:
    """The finished surface, for laying things on it."""

    def __init__(self, obs):
        vs, fs, self.src = [], [], []
        for o in obs:
            b = len(vs)
            vs += [v.co.copy() for v in o.data.vertices]
            fs += [tuple(b + i for i in p.vertices) for p in o.data.polygons]
            self.src += [o] * len(o.data.polygons)
        self.tree = BVHTree.FromPolygons(vs, fs)

    def cast(self, origin, direction, far=80.0):
        p, n, i, _ = self.tree.ray_cast(Vector(origin), Vector(direction).normalized(), far)
        if p is None:
            return None
        n = np.array(n[:])
        return np.array(p[:]), n if n @ np.asarray(direction, float) < 0 else -n, self.src[i]


def ribbon(skin, path, width, along, place, lift, material):
    """Flat painted stroke. path = 2D points, width = half width per point, place(2D) -> ray origin, along = ray direction."""
    path, m = np.array(path, float)[:, :2], len(path)
    T = np.gradient(path, axis=0)
    T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
    S = np.stack([-T[:, 1], T[:, 0]], 1)
    rows, N, src = [], [], None
    for i in range(m):
        hits = [skin.cast(place(path[i] + S[i] * width[i] * k), along) for k in (1, -1)]
        if any(h is None for h in hits):
            if len(rows) > 2:
                break
            rows, N = [], []
            continue
        n = unit(hits[0][1] + hits[1][1])
        rows.append([h[0] + n * lift for h in hits])
        N += [n, n]
        src = src or hits[0][2]
    if len(rows) < 3:
        return None
    o = grid_mesh("rune", rows, [material], lambda j, i: 0)
    if np.mean([f.normal.dot(Vector(-np.asarray(along, float))) for f in o.data.polygons]) < 0:
        o.data.flip_normals()
    cr.set_vec(o, np.array(N))
    sw._face_attr(o.data, "rnd", 0.5)
    sw.metric_uv(o)
    o["on"] = src.name
    return o


GLOW, REACH = "whale_rune", 2.5                                                             # the strip is this much wider than the light in its middle


def smoothed(path, width, bend=14.0, longest=1.7):
    """The same stroke with its points where it bends. Returns points, half widths and how far along each one lies (0..1)."""
    P, R, _ = cr.resample([(q[0], q[1], 0) for q in path], list(width), 6)
    P, R = np.array(P)[:, :2], np.array(R)
    D = np.diff(P, axis=0)
    L = np.append(0, np.cumsum(np.linalg.norm(D, axis=1)))
    A = np.unwrap(np.arctan2(D[:, 1], D[:, 0]))
    keep = [0]
    for i in range(1, len(P) - 1):
        if abs(A[i] - A[keep[-1]]) > math.radians(bend) or L[i + 1] - L[keep[-1]] > longest:
            keep.append(i)
    keep.append(len(P) - 1)
    return P[keep], R[keep], L[keep] / L[-1]


def stroke(skin, path, width, along, place, lift=0.05):
    """A line of light under the skin: a strip laid close on it, wider than the light itself. The shader SwWhaleRune draws the light and its soft rim.
    uv: x across (0.5 is the middle, 0 and 1 the rim), y along the line (0..1)."""
    P, R, L = smoothed(path, width)
    T = np.gradient(P, axis=0)
    T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
    S = np.stack([-T[:, 1], T[:, 0]], 1)
    rows, N, uv, src, ray = [], [], [], None, unit(np.asarray(along, float))
    for p, s, r, l in zip(P, S, R, L):
        mid = skin.cast(place(p), along)
        row = None
        if mid is not None:
            row = [(mid[0], mid[1], 0.5)]
            for side in (1, -1):
                for k in (1.0, 0.8, 0.6, 0.4):                                             # narrower where the body ends or another part stands in front
                    h = skin.cast(place(p + s * side * r * REACH * k), along)
                    if h is not None and abs((h[0] - mid[0]) @ ray) < 0.25 + 1.2 * r * REACH * k:
                        row.insert(0 if side > 0 else len(row), (h[0], h[1], 0.5 + 0.5 * side * k))
                        break
        if row is None or len(row) < 3:
            if len(rows) > 2:
                break
            rows, N, uv = [], [], []
            continue
        n = unit(sum(h[1] for h in row))
        rows.append([h[0] + n * lift for h in row])
        N += [n] * 3
        uv += [(h[2], l) for h in row]
        src = src or mid[2]
    if len(rows) < 3:
        return None
    return glowing(grid_mesh("rune", rows, [GLOW], lambda j, i: 0), N, uv, along, src)


def glowing(o, N, uv, along, src):
    if np.mean([f.normal.dot(Vector(-np.asarray(along, float))) for f in o.data.polygons]) < 0:
        o.data.flip_normals()
    cr.set_vec(o, np.array(N))
    sw._face_attr(o.data, "rnd", 0.5)
    sw.metric_uv(o)
    layer = o.data.uv_layers.active.data
    for l in o.data.loops:
        layer[l.index].uv = uv[l.vertex_index]
    o["on"] = src.name
    return o


def lips(skin, path):
    """Two swollen edges along a slit it breathes through. They sink into the skin at both ends."""
    P = cr.resample([(q[0], q[1], 0) for q in path], 1.0, 2)[0]
    P = np.array(P, float)[:, :2]
    T = np.gradient(P, axis=0)
    T /= np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-9)
    S, m, out = np.stack([-T[:, 1], T[:, 0]], 1), len(P), []
    for side in (1, -1):
        rows, N = [], []
        for i in range(m):
            q = i / (m - 1)
            k = math.sin(math.pi * min(max(q * 0.96 + 0.02, 0), 1)) ** 0.7
            wide, high, off = 0.24 * k + 0.02, 0.20 * k - 0.05, 0.30 * k + 0.02
            row = []
            for j in range(7):                                                              # a low arch from the slit outward
                a = j / 6
                at = P[i] + S[i] * side * (off - wide * 0.85 + a * wide * 2.3)
                h = skin.cast((at[0], at[1], 20.0), (0, 0, -1))
                if h is None:
                    return out
                row.append(h[0] + unit(h[1]) * (high * math.sin(math.pi * min(a * 0.9 + 0.14, 1.0)) ** 1.3 - 0.03 * (j in (0, 6))))
            rows.append(row)
        o = grid_mesh("lip", rows, ["whale_back"], lambda j, i: 0)
        if np.mean([f.normal.z for f in o.data.polygons]) < 0:
            o.data.flip_normals()
        o.data.shade_smooth()
        o.data.update()
        sw._face_attr(o.data, "rnd", 0.5)
        sw.metric_uv(o)
        out.append(o)
    return out


def scroll(start, heading, length, k0, k1, n, w0, w1, power=1.6):
    """Curl whose bend tightens from k0 to k1 (1 / metre, sign = turning side). Returns points and half widths."""
    p, h, pts, wid = np.array(start, float), math.radians(heading), [], []
    sub = 6
    for i in range((n - 1) * sub + 1):
        t = i / ((n - 1) * sub)
        if i % sub == 0:
            pts.append(p.copy())
            wid.append(w0 + (w1 - w0) * t)
        p = p + V(math.cos(h), math.sin(h)) * length / ((n - 1) * sub)
        h += (k0 + (k1 - k0) * t ** power) * length / ((n - 1) * sub)
    return pts, wid, p


def dot(skin, c, r, along, place, sides=8):
    """A drop of light. Its uv is a round map around (0.5, 2.5), which tells the shader that it is no line."""
    ring = [(math.cos(a), math.sin(a)) for a in np.linspace(0, 2 * math.pi, sides, endpoint=False)] + [(0.0, 0.0)]
    pts = [skin.cast(place(V(*c) + r * REACH * V(*q)), along) for q in ring]
    if any(q is None for q in pts):
        return None
    n = unit(sum(q[1] for q in pts))
    o = sw.from_mesh("dot", [q[0] + n * 0.05 for q in pts], [(sides, i, (i + 1) % sides) for i in range(sides)], GLOW)
    return glowing(o, np.repeat(n[None], sides + 1, 0), [(0.5 + 0.5 * x, 2.5 + 0.5 * y) for x, y in ring], along, pts[-1][2])


def runes(skin):
    """Swirls along the flank: one long wave whose crests roll up into curls, with drops of light; smaller strokes on cheek, fins and fluke. Left side."""
    side, into = (lambda q: (40.0, q[0], q[1])), (-1.0, 0.0, 0.0)
    above, down = (lambda q: (q[0], q[1], 20.0)), (0.0, 0.0, -1.0)
    mid = curve((-20, -8.7), (-8, -8.0), (6, -8.0), (18, -7.8), (30, -7.0), (42, -6.8))
    amp = curve((-20, 1.4), (0, 1.6), (14, 1.2), (26, 0.65), (36, 0.28), (42, 0.1))
    wavelen = 21.0
    height = lambda y: float(mid(y)) + float(amp(y)) * math.sin(2 * math.pi * (y + 14.0) / wavelen)
    out = []
    ys = np.linspace(-19.0, 39.5, 46)
    out.append(stroke(skin, [(y, height(y)) for y in ys], [0.42 * min(1, (i + 1) / 7, (len(ys) - i) / 18) + 0.05 for i in range(len(ys))], into, side))
    for i in range(6):
        y = -14.0 + wavelen * (0.25 + 0.5 * i)
        if y > 36:
            break
        sgn = -1 if i % 2 == 0 else 1
        s = max(0.36, float(amp(y)) / 1.6)
        y0 = y - 3.0 * s
        head = math.degrees(math.atan2(height(y0 + 0.2) - height(y0 - 0.2), 0.4))
        # the curl leaves the wave on the outer side of the crest and rolls back over it
        pts, wid, _ = scroll((y0, height(y0)), head - sgn * 20, 17.5 * s, sgn * 0.085 / s, sgn * 0.85 / s, 26, 0.40 * s + 0.05, 0.13 * s + 0.06, 1.25)
        out.append(stroke(skin, pts, wid, into, side))
        for dy, dz, r in ((6.6, -0.6, 0.46), (8.3, -0.2, 0.30)):
            out.append(dot(skin, (y + dy * s, height(y + dy * s) - sgn * (1.5 + dz * 0.4) * s), r * s + 0.07, into, side))
    # freckles of light behind the eye
    for a, r in ((-52, 0.40), (-34, 0.33), (-17, 0.27)):
        out.append(dot(skin, (EYE_C[1] + 6.1 * math.cos(math.radians(a)), EYE_C[2] + 5.0 * math.sin(math.radians(a))), r, into, side))
    # fin: two strokes with a curl
    a, b, c = V(*FIN_PATH[1])[:2], V(*FIN_PATH[3])[:2], V(*FIN_PATH[5])[:2]
    line = [(1 - t) ** 2 * a + 2 * t * (1 - t) * (2 * b - (a + c) / 2) + t * t * c for t in np.linspace(0.16, 0.95, 17)]
    out.append(stroke(skin, line, [0.34 * math.sin(math.pi * min((i + 1) / 12, 0.5 + (i - 5) / 24 if i > 5 else 1)) + 0.05 for i in range(17)], down, above))
    pts, wid, _ = scroll(line[4], math.degrees(math.atan2(*(line[5] - line[4])[::-1])) + 14, 9.5, -0.02, -1.25, 18, 0.26, 0.10, 1.5)
    wid[0], wid[1] = 0.05, 0.16
    out.append(stroke(skin, pts, wid, down, above))
    # fluke
    out.append(stroke(skin, [(2.6 + 13.2 * t, 42.0 + 7.0 * t ** 1.6 + 0.9 * math.sin(t * math.pi)) for t in np.linspace(0, 1, 11)], [0.30 * math.sin(math.pi * (0.12 + 0.80 * i / 10)) + 0.04 for i in range(11)], down, above))
    pts, wid, _ = scroll((4.2, 43.4), 14, 8.0, 0.03, 1.45, 17, 0.24, 0.09, 1.5)
    wid[0], wid[1] = 0.05, 0.15
    out.append(stroke(skin, pts, wid, down, above))
    return [o for o in out if o]


def barnacle(skin, origin, along, r, seed, tall=1.0):
    """One barnacle: a ribbed cone of chalk with a deep hole. Large ones have ribs, small ones are plain."""
    hit = skin.cast(origin, along)
    if hit is None:
        return None
    p, n, src = hit
    rnd = random.Random(seed)
    B = np.array(cr.frame(n, (0.2, 1, 0.1)))
    large = r > 0.42
    k = 12 if large else 7
    verts = []
    a0 = rnd.uniform(0, 6)
    h = r * tall * rnd.uniform(0.75, 1.15)
    tilt = V(rnd.uniform(-0.25, 0.25), rnd.uniform(-0.25, 0.25), 0)
    wob = [1 + rnd.uniform(-0.07, 0.07) + (0.10 if large and i % 2 else 0) for i in range(k)]
    rings = ((1.10, -0.30), (0.86, 0.34), (0.60, 1.0), (0.42, 0.92), (0.26, 0.30)) if large else ((1.06, -0.30), (0.60, 1.0), (0.34, 0.45))
    for rad, z in rings:
        for i in range(k):
            a = a0 + 2 * math.pi * i / k
            w = r * rad * (wob[i] if rad > 0.5 else 1)
            verts.append(p + B @ (V(w * math.cos(a), w * math.sin(a), z * h * (1 + (rnd.uniform(-0.09, 0.09) if rad > 0.5 else 0))) + tilt * z * h))
    verts.append(p + B @ (V(0, 0, h * rings[-1][1]) + tilt * h * 0.3))
    m = len(rings)
    faces = [(j * k + i, j * k + (i + 1) % k, (j + 1) * k + (i + 1) % k, (j + 1) * k + i) for j in range(m - 1) for i in range(k)] + [((m - 1) * k + i, (m - 1) * k + (i + 1) % k, m * k) for i in range(k)]
    o = sw.from_mesh("barnacle", verts, faces, "plaster")
    o.data.materials.append(sw.mat("nose_dark"))
    for f_ in o.data.polygons[-k * (2 if large else 1):]:
        f_.material_index = 1
    if (np.array(o.data.polygons[0].center[:]) - p) @ np.array(o.data.polygons[0].normal[:]) < 0:
        o.data.flip_normals()
    sw._face_attr(o.data, "rnd", rnd.random())
    sw.metric_uv(o)
    o["anchor"] = tuple(p)
    return cr.follow(o, src)


def blade_loft(path, widths, thick, bumps=0.0, count=9, sides=10, n=3, top="whale_back", under="whale_belly", sharp=0.92):
    """Long fin: flat rounded sections, knobs along the leading edge."""
    P2, W2, _ = cr.resample(path, widths, n)
    P2 = np.array(P2)
    m = len(P2)
    rings = []
    for j in range(m):
        g = unit(P2[min(j + 1, m - 1)] - P2[max(j - 1, 0)])
        lead = unit(np.cross(g, V(0, 0, 1)))
        lead = lead if lead[1] < 0 else -lead
        t = j / (m - 1)
        k = bumps * abs(math.sin(math.pi * count * t)) * step(0.12, 0.30, np.array([t]))[0] * W2[j]
        h = thick * W2[j] * (1 - 0.25 * t)
        rings.append((tuple(P2[j] + lead * k * 0.5), W2[j] + k * 0.5, h * 0.62 + 0.05, h * 0.38 + 0.05))
    rings.append((tuple(P2[-1] + (P2[-1] - P2[-2]) * 0.30), 0, 0, 0))
    return cr.loft(rings, top, sides, sharp, under=under), P2, W2


FIN_PATH = [(9.5, -14.4, -12.8), (15.0, -11.9, -14.6), (20.5, -9.2, -16.3), (27.0, -4.9, -17.8), (33.5, 1.2, -18.9), (38.6, 8.6, -19.4), (41.2, 15.5, -19.3)]
FIN_WIDE = [3.8, 4.5, 4.7, 4.5, 3.9, 2.8, 0.9]


def fins():
    """Long pectoral fins, bending at fin_2. Returns pieces for both sides and the left one for decoration."""
    o, P2, W2 = blade_loft(FIN_PATH, FIN_WIDE, 0.36, 0.17, 7, 10, 5)
    P = cr.verts_of(o)
    d = unit(V(*FIN_PATH[4]) - V(*FIN_PATH[2]))
    k = step(-4.2, 4.2, (P - V(*JOINTS["fin_l_2"])) @ d)
    d = unit(V(*FIN_PATH[2]) - V(*FIN_PATH[0]))
    b = step(1.8, -3.0, (P - V(*JOINTS["fin_l_1"])) @ d)
    out = []
    for s in ("l", "r"):
        q = o if s == "l" else cr.mirrored(o)
        out.append(cr.put_weights(q, ["body", f"fin_{s}_1", f"fin_{s}_2"], np.stack([b, (1 - k) * (1 - b), k * (1 - b)], 1)))
    return out


def fin_fold():
    """Rotations (model axes) that lay the fins back along the flanks: {bone: 3x3}."""
    def basis(s, n):
        s = unit(s)
        n = unit(np.asarray(n, float) - s * (np.asarray(n, float) @ s))
        return np.stack([s, n, np.cross(s, n)], 1)
    a, b, c = V(*JOINTS["fin_l_1"]), V(*JOINTS["fin_l_2"]), V(*FIN_PATH[6])
    rest1, rest2 = basis(b - a, (0, 0, 1)), basis(c - b, (0, 0, 1))
    r1 = basis(FOLD[0], FOLD[1]) @ rest1.T
    r2 = basis(FOLD[2], FOLD[3]) @ rest2.T
    out = {"fin_l_1": r1, "fin_l_2": r1.T @ r2}
    M = np.diag([-1.0, 1, 1])
    out.update({k.replace("_l_", "_r_"): M @ v @ M for k, v in list(out.items())})
    return out


FOLD = ((-0.196, 0.979, 0.049), (0.996, 0.0, 0.087), (-0.385, 0.916, 0.11), (0.921, 0.387, 0.035))          # arm direction, outward side, hand direction, outward side
SWIM = {"head": (4, 0, 0), "spine_1": (5, 0, 0), "spine_2": (8, 0, 0), "spine_3": (10, 0, 0), "spine_4": (8, 0, 0), "fluke": (-24, 0, 0), "fin_l_1": (0, 14, 0), "fin_r_1": (0, -14, 0), "fin_l_2": (0, 16, 0), "fin_r_2": (0, -16, 0), "jaw": (3, 0, 0)}
SWIM_UP = {"head": (-5, 0, 0), "spine_1": (-5, 0, 0), "spine_2": (-8, 0, 0), "spine_3": (-10, 0, 0), "spine_4": (-8, 0, 0), "fluke": (22, 0, 0), "fin_l_1": (0, -20, 0), "fin_r_1": (0, 20, 0), "fin_l_2": (0, -22, 0), "fin_r_2": (0, 22, 0)}


def flukes():
    path = [(0.0, 40.6, -6.95), (3.4, 42.0, -6.95), (8.0, 43.8, -6.85), (12.6, 46.4, -6.6), (16.4, 49.4, -6.25), (18.4, 52.0, -5.95)]
    o, _, _ = blade_loft(path, [2.7, 3.6, 3.9, 3.3, 2.1, 0.6], 0.32, 0.0, 0, 10, 3)
    return [cr.hold(o, "fluke"), cr.hold(cr.mirrored(o), "fluke")]


def stones(skin):
    """Colonies of barnacles: chin, cheeks, behind the brow, leading edges of the fins, tail. A few large ones, many small ones that thin out toward the edge."""
    out = []
    rnd = random.Random(5)

    def cluster(origin, along, largest, count, spread, seed):
        d = unit(along)
        B = np.array(cr.frame(-d, (0.1, 0.2, 1)))
        dice = random.Random(seed * 77 + 3)
        taken = []
        for i in range(int(count * 1.6)):
            r = largest * (1.0 if i == 0 else dice.uniform(0.6, 0.85) if i < 4 else dice.uniform(0.28, 0.55))
            for _ in range(60):                                                          # every new one touches an older one and none sits inside another
                if i == 0:
                    u = v = 0.0
                else:
                    x, y, s_ = taken[min(int(dice.random() ** 1.5 * len(taken)), len(taken) - 1)]
                    a = dice.uniform(0, 2 * math.pi)
                    u, v = x + 0.86 * (r + s_) * math.cos(a), y + 0.86 * (r + s_) * math.sin(a)
                    if math.hypot(u / 1.4, v / 0.8) > spread:
                        continue
                if all(math.hypot(u - x, v - y) > 0.84 * (r + s_) for x, y, s_ in taken):
                    taken.append((u, v, r))
                    o = barnacle(skin, V(*origin) + B[:, 0] * u + B[:, 1] * v, d, r, seed * 100 + i)
                    if o:
                        out.append(o)
                    break
    cluster((9.6, -60, -13.6), (0, 1, 0), 0.62, 11, 1.9, 1)
    cluster((-6.4, -60, -13.9), (0, 1, 0), 0.55, 8, 1.6, 2)
    cluster((-10.6, -60, -12.6), (0, 1, 0), 0.42, 5, 1.1, 3)
    cluster((40, -34.4, -13.4), (-1, 0, 0), 0.48, 6, 1.3, 4)
    cluster((-40, -25.4, -3.4), (1, 0, 0), 0.44, 6, 1.2, 5)
    cluster((40, -22.6, -4.2), (-1, 0, 0), 0.60, 13, 2.2, 6)
    cluster((-40, -21.6, -6.2), (1, 0, 0), 0.58, 12, 2.0, 7)
    cluster((40, 9.0, -11.4), (-1, 0, 0), 0.55, 7, 1.6, 8)
    cluster((-40, 14.5, -5.2), (1, 0, 0), 0.52, 7, 1.5, 9)
    cluster((40, -7.0, -4.6), (-1, 0, 0), 0.50, 8, 1.8, 10)
    cluster((-40, -2.0, -4.4), (1, 0, 0), 0.50, 8, 1.8, 11)
    cluster((3.2, 27.0, 20), (0, 0, -1), 0.5, 6, 1.3, 12)
    cluster((-2.2, 33.2, 20), (0, 0, -1), 0.42, 4, 1.0, 13)
    for s in (1, -1):
        for i, (t, r) in enumerate(((0.30, 0.42), (0.46, 0.55), (0.60, 0.38), (0.78, 0.42))):
            path = np.array(FIN_PATH) * V(s, 1, 1)
            L = np.linspace(0, 1, len(path))
            q = V(*[np.interp(t, L, path[:, k]) for k in range(3)])
            lead = unit(np.cross(path[min(int(t * 6) + 1, 6)] - path[int(t * 6)], V(0, 0, 1)))
            lead = lead if lead[1] < 0 else -lead
            cluster(q + lead * 14 + V(0, 0, 5.0), -lead - V(0, 0, 0.36), r, 5 if i % 2 == (s > 0) else 3, 1.0, 20 + i + 5 * s)
    return out


def hollow(ob):
    """Drop the faces that lie hidden behind the eyeballs and under the folds around the eyes."""
    B = np.array(cr.frame(EYE_L))

    def hidden(co):
        q = np.array(co[:]) * V(1 if co.x > 0 else -1, 1, 1) - EYE_C
        x, y, h = q @ B[:, 0], q @ B[:, 1], q @ EYE_L
        rho, b = math.hypot(x, y), math.degrees(math.atan2(y, x)) % 360
        return h > -EYE_R * 1.1 and np.linalg.norm(q) < 8 and rho < ring_out(b)[0] + ring_out(b)[2] - 0.12
    bm = sw.bmesh.new()
    bm.from_mesh(ob.data)
    dead = [f for f in bm.faces if all(hidden(v.co) for v in f.verts)]
    sw.bmesh.ops.delete(bm, geom=dead, context="FACES")
    bm.to_mesh(ob.data)
    bm.free()
    return len(dead)


def build_whale():
    """All pieces of the whale with weights, before joining."""
    f = whale_field()
    print(f"INFO back height at the origin {f.hit((0, 0, 20), (0, 0, -1), 100)[2]:.3f}")

    def palate(P):
        return np.maximum(P[:, 2] - (LIP(P[:, 1]) + 0.35), P[:, 1] + 26.5)

    def under(P):
        y = P[:, 1]
        line = MID(y) - (MID(y) - LOW(y)) * (0.50 + 0.05 * wave(y * 1.6, 3.0))
        k = step(-9.0, -1.0, y)
        rim = 0.9 + 1.2 * step(-25.0, -21.5, y)                                          # stays hidden under the throat's rim
        return np.maximum(P[:, 2] - ((LIP(y) - rim) * (1 - k) + line * k), -21.0 - y)
    body = cr.skin("whale", f, ((-20, -44, -24), (20, 48, 3.5)), 0.50, 6650, "whale_back", [Paint("whale_belly", under), Paint("nose_dark", palate), Paint("moss", moss_edge, 1.1, 0.7)], lmin=0.75, lmax=3.4, round_=0.85, iters=6,
                   zones=[(lambda P: moss_edge(P) + 0.8, 0.9, 2.1), (cr.near([EYE_C + EYE_L * 1.5], 5.2), 0.75, 1.4)])
    ring = socket(f, Skin([body]))
    print("INFO hidden socket faces removed", hollow(body))
    cr.soft_uv(body, None)
    spine_weights(body)
    p = pouch(f)
    spine_weights(p, lambda P: step(-13.5, -27.5, P[:, 1]))
    fin, tail = fins(), flukes()
    skin = Skin([body, p] + fin + tail)
    other = {fin[0].name: fin[1], tail[0].name: tail[1]}
    marks = sorted(runes(skin), key=lambda o: o["on"])
    both = []
    for right in (False, True):
        for o in marks:
            src = bpy.data.objects[o["on"]]
            q = cr.mirrored(o) if right else o
            both.append(cr.follow(q, other.get(src.name, src) if right else src))
    parts = [body, p] + fin + tail + ring + baleen() + both + stones(skin)
    for s in (1, -1):
        path = [V(s * 0.42, BLOW[1] - 1.45), V(s * 0.66, BLOW[1] - 0.55), V(s * 1.10, BLOW[1] + 0.40), V(s * 1.85, BLOW[1] + 1.15)]
        o = ribbon(skin, cr.resample([(q[0], q[1], 0) for q in path], 1.0, 3)[0], np.array([0.05, 0.16, 0.25, 0.31, 0.33, 0.33, 0.29, 0.22, 0.13, 0.04]) * 0.85, (0, 0, -1), lambda q: (q[0], q[1], 20.0), 0.06, "nose_dark")
        parts.append(cr.hold(o, "head"))
        parts += [cr.hold(o, "head") for o in lips(skin, path)]
    return f, parts


def whale(render=True):
    f, parts = build_whale()
    rig, mesh = cr.finish_rig("whale", parts, whale_bones(), reach=9.0, ground=False, views=False, rays=36)
    if render:
        views = [dict(at=(0, 5, -9), r=r, yaw=y, pitch=p) for y, p, r in ((-38, 14, 44), (90, 0, 50), (0, 4, 44), (-150, 30, 46), (0, 89, 50), (30, -40, 46), (-60, -14, 46), (180, 8, 44))]
        cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale.png"), views, size=620, rig=rig, ground=False)
        face = [dict(at=(4, -34, -9), r=13, yaw=y, pitch=p) for y, p in ((0, 2), (38, 6), (78, 0), (40, -28))]
        face += [dict(at=EYE_C, r=5.5, yaw=45, pitch=4), dict(at=EYE_C, r=8, yaw=62, pitch=10), dict(at=(14, -22, -6), r=6, yaw=80, pitch=6), dict(at=(4, -34, -10), r=13, yaw=40, pitch=2, pose={"jaw": (16, 0, 0)})]
        cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale_face.png"), face, size=620, rig=rig, ground=False)
        fold = fin_fold()
        for k in ("fin_l_1", "fin_l_2"):
            print(f"fold {k}: Unity Euler {cr.unity_euler(fold[k])}")
        poses = [dict(at=(0, 5, -9), r=r, yaw=y, pitch=p, pose=q) for y, p, r, q in ((-38, 12, 46, SWIM), (90, 2, 50, SWIM), (150, 28, 46, SWIM_UP), (90, 2, 50, SWIM_UP), (75, 2, 48, fold), (40, -32, 46, fold), (180, 10, 40, fold), (0, -89, 50, fold))]
        cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale_pose.png"), poses, size=620, rig=rig, ground=False)


# ------------------------------------------------------------------ the crust: a rock island around the sleeping whale
CRUST_W, CRUST_CELL = 0.38, 11.0


def slab(nt, rng, x, y, sx, sy, top, h, yaw=None, lean=(0.08, 0.34), sides=5, tilt=0.05, facet=0.6):
    """Plate with a level top at height `top`; its walls lean in towards the bottom."""
    P = nt.flip(nt.block((x, y, 0), (sx, sy, h), rng, yaw=rng.uniform(-0.25, 0.25) if yaw is None else yaw, sides=sides, jit=10, lean=lean, crown=0, chips=3, chip=0.08, corner=0.9, facet=facet, tilt=tilt))
    return nt.shift(P, by=(0, 0, top))


def spike(nt, rng, x, y, sx, sy, top, h, tip=(0, 0), lean=(0.12, 0.30), yaw=None):
    """Hanging stone root: a tapering block with broken off corners. tip = sideways drift of the lower end in metres per metre."""
    P = nt.flip(nt.block((x, y, 0), (sx, sy, h), rng, yaw=rng.uniform(-0.5, 0.5) if yaw is None else yaw, sides=4, jit=12, lean=lean, crown=2, chips=3, chip=0.10, corner=0.9, facet=0.7, steep=(20, 55)))
    out = []
    for n, d in P:                                      # shear, so the root points somewhere
        n = np.array(n, float)
        m = np.array([n[0], n[1], n[2] + n[0] * tip[0] + n[1] * tip[1]])
        out.append((m, float(d)))
    return nt.shift(out, by=(0, 0, top))


def crust_plan():
    """All stones of the eight pieces: {piece: [(kind, x, y, width, depth, top, height)]}. Left side is +X.
    Slabs carry moss: benches level with the back that overhang the walls. Walls cover eyes, flanks and folded fins, roots hang from the plates under the belly.
    Boulders stand on the benches and break up the skyline. A vine is a thin hanging stone root: (kind, x, y, length, thickness, top, drift)."""
    S, W, P, R, T, B = "slab", "wall", "plate", "root", "vine", "boulder"
    return {
        1: [(S, 0.4, -43.6, 20.0, 12.5, -1.1, 8.0), (S, -11.6, -39.2, 14.5, 14.0, -1.9, 8.0), (S, 12.0, -39.6, 14.5, 13.5, -0.5, 8.5), (S, -5.6, -47.0, 8.4, 6.4, -10.0, 3.6),
            (W, -5.4, -42.3, 13.0, 9.6, -3.5, 17.0), (W, 5.8, -42.6, 12.5, 9.8, -4.0, 23.0), (W, -13.0, -37.8, 11.6, 12.4, -3.5, 21.0), (W, 13.4, -38.2, 11.6, 12.4, -3.5, 17.5),
            (P, 0.0, -37.8, 23.0, 13.0, -12.5, 13.0), (R, 2.0, -40.0, 8.0, 7.5, -21.0, 12.5), (T, -6.5, -39.0, 11.0, 0.95, -23.0, 1), (W, 0.4, -40.6, 12.0, 8.0, -4.5, 17.0), (P, 9.4, -39.4, 10.0, 8.4, -7.0, 16.0),
            (B, -13.8, -40.4, 7.8, 6.4, 1.5, 5.6), (B, -9.2, -43.2, 4.4, 4.0, 0.0, 3.6), (B, 15.0, -42.4, 7.0, 5.8, 1.6, 4.8)],
        2: [(S, 17.0, -29.8, 15.0, 15.4, -0.4, 8.0), (S, 18.0, -16.6, 14.6, 15.4, 0.2, 8.4), (S, 21.0, -25.0, 7.4, 8.4, -9.0, 3.8),
            (W, 15.6, -32.4, 11.4, 12.0, -3.5, 22.0), (W, 16.6, -22.8, 11.2, 12.2, -4.0, 18.5), (W, 16.2, -13.8, 11.4, 11.4, -3.5, 21.5),
            (R, 14.8, -28.0, 7.0, 7.0, -20.5, 10.5), (R, 15.6, -17.0, 6.4, 6.4, -21.0, 8.5), (B, 20.0, -20.0, 6.0, 7.8, 2.7, 5.2), (B, 18.6, -25.2, 4.0, 3.8, 0.8, 3.4)],
        3: [(S, -17.4, -31.0, 14.6, 13.4, -0.9, 8.4), (S, -17.8, -18.4, 15.0, 15.8, 0.0, 8.0), (S, -21.0, -14.2, 7.4, 7.8, -11.5, 3.8),
            (W, -15.8, -32.0, 11.4, 12.4, -3.5, 18.5), (W, -16.6, -21.8, 11.4, 12.4, -4.0, 23.5), (W, -16.2, -12.8, 11.2, 11.0, -3.5, 18.0),
            (R, -15.0, -25.6, 7.4, 7.0, -20.0, 9.5), (T, -14.8, -33.4, 9.0, 0.8, -20.0, -1), (B, -20.2, -27.6, 6.0, 7.4, 1.6, 4.8), (W, -18.2, -17.2, 6.2, 5.6, -5.0, 14.5)],
        4: [(S, 18.0, -2.6, 14.4, 15.0, -0.8, 8.0), (S, 17.0, 10.4, 15.0, 15.0, -0.2, 8.6), (S, 21.2, 2.6, 7.0, 8.8, -10.0, 3.6),
            (W, 16.4, -4.6, 11.4, 12.0, -3.5, 18.5), (W, 16.2, 5.0, 11.4, 12.2, -4.0, 22.5), (W, 13.8, 14.0, 13.4, 11.4, -3.5, 17.0),
            (R, 15.6, -0.4, 7.0, 7.0, -20.0, 11.5), (R, 13.0, 9.8, 6.0, 6.0, -19.0, 8.5), (B, 18.6, 13.0, 8.0, 7.0, 3.8, 6.6), (B, 20.2, 7.6, 4.2, 4.4, 1.3, 3.8), (W, 18.3, -9.3, 6.2, 5.6, -6.0, 13.5), (S, 9.6, 16.4, 8.0, 6.6, -1.0, 4.6)],
        5: [(S, -17.8, -3.8, 14.6, 14.8, -0.2, 8.4), (S, -16.8, 9.6, 15.2, 15.4, -1.1, 8.0), (S, -20.8, 8.4, 7.2, 7.8, -8.6, 3.6),
            (W, -16.4, -4.0, 11.4, 12.0, -3.5, 22.0), (W, -16.2, 5.4, 11.6, 12.2, -4.0, 18.0), (W, -14.0, 13.8, 13.2, 11.8, -3.5, 18.5),
            (R, -15.2, 1.2, 6.6, 7.0, -20.0, 9.0), (R, -13.0, 11.2, 6.6, 6.4, -18.5, 10.0), (B, -20.2, 1.2, 6.2, 7.2, 2.1, 5.2), (B, -18.6, -4.0, 3.8, 4.0, 0.8, 3.2)],
        6: [(P, -9.0, -30.4, 22.0, 18.0, -13.0, 13.5), (P, 9.0, -29.6, 22.0, 18.5, -13.0, 12.5), (P, -9.0, -15.6, 22.0, 18.5, -13.0, 12.8), (P, 9.0, -14.4, 22.0, 18.5, -13.0, 14.0),
            (P, -9.0, -0.8, 22.0, 18.0, -12.5, 13.0), (P, 9.0, 0.0, 22.0, 18.0, -12.5, 12.4), (P, 0.0, 11.4, 31.0, 16.5, -10.5, 11.5), (P, 0.6, -8.2, 15.0, 12.0, -15.0, 11.5), (P, 0.4, -22.6, 13.0, 13.0, -15.0, 11.0), (P, -0.4, 4.6, 26.0, 10.0, -13.0, 11.6), (P, 0.2, 16.8, 22.0, 10.0, -10.0, 10.5),
            (R, -3.0, -24.0, 12.0, 11.0, -22.5, 14.0), (R, 5.6, -12.4, 13.0, 12.0, -22.5, 17.5), (R, -7.0, -7.4, 10.0, 10.5, -22.5, 13.0), (R, 2.0, 0.6, 9.0, 9.0, -21.5, 11.5),
            (R, 10.6, -26.0, 8.0, 8.0, -22.5, 9.5), (T, -11.6, -18.6, 12.0, 1.1, -24.0, 1), (T, 11.0, -3.6, 11.0, 1.0, -23.0, -1), (T, -3.4, 8.6, 11.0, 0.9, -20.0, 1), (T, 1.0, -30.0, 10.0, 0.9, -24.0, -1)],
        7: [(S, -14.0, 22.4, 16.5, 14.4, -1.4, 8.2), (S, 13.8, 23.8, 16.5, 14.9, -0.6, 8.8), (S, 0.2, 25.6, 19.0, 19.0, -2.0, 8.4), (S, -11.2, 34.6, 18.6, 13.8, -2.7, 9.2), (S, 11.4, 35.4, 18.6, 13.4, -1.9, 9.8),
            (S, 0.0, 39.2, 12.0, 9.0, -3.3, 7.0), (S, 0.0, 18.4, 26.0, 7.0, -1.5, 5.0),
            (P, -7.8, 20.6, 18.0, 16.0, -6.5, 14.5), (P, 7.8, 21.8, 18.0, 16.5, -6.5, 15.5), (P, 0.0, 34.2, 26.0, 18.0, -6.0, 11.5), (P, 0.0, 25.4, 24.0, 11.0, -8.0, 10.5),
            (R, -4.6, 22.6, 10.0, 9.5, -17.5, 12.0), (R, 6.8, 28.6, 8.0, 8.0, -16.0, 9.5), (T, -2.0, 34.0, 9.5, 0.85, -15.5, 1), (T, 11.0, 19.0, 9.0, 0.8, -19.5, -1), (B, -17.4, 25.2, 7.8, 7.8, 2.4, 6.4), (B, -14.0, 20.4, 4.4, 4.2, 0.5, 4.0), (P, -13.4, 40.4, 13.5, 8.6, -6.0, 6.6)],
        8: [(S, -13.2, 46.6, 18.6, 16.4, -3.0, 9.4), (S, 13.4, 47.0, 18.6, 16.4, -2.2, 10.0), (S, 0.0, 47.6, 18.0, 17.5, -3.7, 9.0), (S, -5.8, 54.4, 14.0, 7.6, -7.0, 5.5),
            (R, -9.4, 46.4, 11.0, 10.0, -9.5, 11.0), (R, 8.8, 47.6, 12.0, 11.0, -9.5, 13.5), (R, 0.4, 44.0, 9.0, 9.0, -10.5, 9.0), (T, 1.0, 51.0, 8.0, 0.8, -11.0, 1), (B, 15.6, 48.8, 8.0, 7.0, 1.2, 6.0), (B, 10.6, 50.8, 4.4, 4.0, -0.6, 3.8)],
    }


def vine(rng, x, y, length, r, top, turn):
    """Thin twisting root of stone that hangs from `top`."""
    a, pts = rng.uniform(0, 6.28), []
    for i in range(8):
        t = i / 7
        w = 1.1 * math.sin(t * 2.6) * (0.5 + t)
        pts.append((x + w * math.cos(a + turn * t * 2.4), y + w * math.sin(a + turn * t * 2.4), top + 1.2 - (length + 1.2) * t))
    o = sw.tube(pts, [r * k for k in (1.25, 1.05, 0.95, 0.86, 0.70, 0.55, 0.36, 0.10)], 6, "stone")
    sw._face_attr(o.data, "rnd", rng.random())
    return o


def crust_piece(k):
    """Fused stones with moss blankets for one piece, in whale space."""
    import nature as nt                                  # the nature artist's stone kit, so the island matches the other rocks
    rng = random.Random(400 + k)
    stones, greens, vines = [], [], []
    for i, (kind, x, y, sx, sy, top, h) in enumerate(crust_plan()[k]):
        seed = k * 100 + i
        dark = "stone_dark" if (i + k) % 3 == 0 else "stone"
        if kind == "slab":
            Q = slab(nt, rng, x, y, sx, sy, top - 0.5, h)
            greens.append(nt.moss(Q, 0.50, (0.35, 3.2) if sx > 9 else (0.25, 1.6), wave=4.0 if sx > 9 else 2.6, seed=seed, dome=1.0))
            stones.append(nt.chunk(Q, CRUST_W, "stone", seed=seed))
        elif kind in ("wall", "plate"):                  # hanging blocks with broken lower ends
            plate = kind == "plate"
            lean = (0.05, 0.22) if plate else ((0.08, 0.20) if k == 1 else (0.02, 0.12))
            Q = nt.flip(nt.block((x, y, 0), (sx, sy, h), rng, yaw=rng.uniform(-0.12, 0.12) if plate else rng.uniform(-0.2, 0.2), sides=4, jit=6 if plate else 10, lean=lean, crown=1 if plate else 2, chips=1 if plate else 2, chip=0.10,
                                 corner=0.45 if plate else 0.9, facet=0.6, steep=(36, 62), tilt=0.12))
            stones.append(nt.chunk(nt.shift(Q, by=(0, 0, top)), CRUST_W, dark, seed=seed))
        elif kind == "boulder":                          # bare stone, top = height of its crown, the foot is sunk into the bench
            Q = nt.block((x, y, top - h), (sx, sy, h), rng, sides=4, jit=16, lean=(0.05, 0.38), crown=2, chips=2, chip=0.12, corner=0.8, tilt=0.30, facet=0.5, steep=(34, 58))
            stones.append(nt.chunk(Q, CRUST_W * 0.8, "stone", seed=seed))
        elif kind == "vine":
            vines.append(vine(rng, x, y, sx, sy, top, h))
        else:
            Q = spike(nt, rng, x, y, sx, sy, top, h, (rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12)))
            stones.append(nt.chunk(Q, CRUST_W * 0.9, "stone_dark" if i % 2 else "stone", seed=seed))
    solids = [nt.SOLID[o.name] for o in stones]
    greens = [nt.trim(g, solids, 0.05) for g in greens]
    body = nt.fuse(stones, CRUST_W, CRUST_CELL, 0.16, seed=k)
    nt.settle(body, greens, CRUST_W * 2.2)
    parts = [body] + greens + vines
    for o in parts:
        assert all(math.isfinite(c) for v in o.data.vertices for c in v.co), f"{o.name}: a moss slope reaches the foot of its stone, sink the stone deeper"
    return parts


def crust(k):
    name = f"whale_crust_{k}"
    sw.finish(name, "Animals", crust_piece(k), ground=False, person=False, ao_dist=7.0, smooth=46, preview=False)


def crust_all():
    for k in range(1, 9):
        sw.reset(400 + k)
        crust(k)


# ------------------------------------------------------------------ review with the exported files
def load(name):
    """Import an exported model and give it the palette colours again."""
    had, mats = set(bpy.data.objects), set(bpy.data.materials)
    bpy.ops.import_scene.fbx(filepath=os.path.join(sw.MODELS, "Animals", name + ".fbx"))
    new = [o for o in bpy.data.objects if o not in had]
    base = {m: m.name.split(".")[0] for m in bpy.data.materials if m not in mats}
    for m in list(base):
        m.name = "file_" + base[m]
    for o in new:
        if o.type == "MESH":
            o.data.color_attributes[0].name = "Col"
            for s in o.material_slots:
                s.material = sw.mat(base[s.material])
    return new


def leaks(whale_ob, crust_obs):
    """How much of the sleeping whale can still be seen from the side and from below."""
    dg = bpy.context.evaluated_depsgraph_get()
    ev = whale_ob.evaluated_get(dg)
    me = ev.to_mesh()
    mw = whale_ob.matrix_world
    vs = [mw @ v.co for v in me.vertices]
    own = BVHTree.FromPolygons(vs, [tuple(p.vertices) for p in me.polygons])
    names = [s.material.name for s in whale_ob.material_slots]
    cv, cf = [], []
    for o in crust_obs:
        b = len(cv)
        cv += [o.matrix_world @ v.co for v in o.data.vertices]
        cf += [tuple(b + i for i in p.vertices) for p in o.data.polygons]
    tree = BVHTree.FromPolygons(cv, cf)
    dirs = [Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))) for e in (math.radians(x) for x in (6, -6, -20, -40, -65)) for a in np.linspace(0, 2 * math.pi, 14, endpoint=False)] + [Vector((0, 0, -1))]
    seen, open_, where = 0.0, 0.0, {}
    for p in me.polygons:
        if names[p.material_index] == "moss":
            continue
        q = [vs[i] for i in p.vertices]
        c = sum(q, Vector()) / len(q)
        n = (q[1] - q[0]).cross(q[2] - q[0])
        area = n.length / 2
        if area < 1e-6:
            continue
        n.normalize()
        for d in dirs:
            if d.dot(n) < 0.1 or own.ray_cast(c + n * 0.05, d, 120)[0] is not None:
                continue
            seen += area
            if tree.ray_cast(c + n * 0.02, d, 200)[0] is None:
                open_ += area
                key = (int(c.y // 6) * 6, "L" if c.x > 6 else ("R" if c.x < -6 else "M"), int(c.z // 5) * 5)
                where[key] = where.get(key, 0) + area
    ev.to_mesh_clear()
    print(f"INFO leak {100 * open_ / max(seen, 1e-9):.2f}% of the lines of sight; worst:", sorted(((round(v), k) for k, v in where.items()), reverse=True)[:14])
    # nothing may stand in the way on the back
    bad = []
    for x in range(-12, 13, 3):
        for y in range(-34, 17, 3):
            hit = tree.ray_cast(Vector((x, y, 30)), Vector((0, 0, -1)), 60)
            mine = own.ray_cast(Vector((x, y, 30)), Vector((0, 0, -1)), 60)
            if hit[0] is not None and (mine[0] is None or hit[0].z > mine[0].z + 0.05):
                bad.append((x, y, round(hit[0].z, 1)))
    print("INFO crust above the back at", bad)


def scene():
    """Contact sheets: the sleeping island, the pieces, and the crust breaking away."""
    new = load("whale")
    rig = next(o for o in new if o.type == "ARMATURE")
    body = next(o for o in new if o.type == "MESH")
    crust_obs = [o for k in range(1, 9) for o in load(f"whale_crust_{k}")]
    print("INFO crust tris", [sw.tri_count([o]) for o in crust_obs])
    asleep = fin_fold()
    cr.pose(rig, asleep)
    leaks(body, crust_obs)
    c = (0, 4, -13)
    views = [dict(at=(0, 4, z), r=r, yaw=y, pitch=p, pose=asleep) for y, p, r, z in ((-38, 14, 46, -13), (90, 0, 53, -13), (0, 2, 40, -13), (-140, 20, 46, -13), (30, -30, 48, -14), (150, -22, 48, -14), (0, -89, 53, -13), (0, 89, 53, -13))]
    cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale_island.png"), views, size=620, rig=rig, ground=False, sun=(66, 6, -38))
    near = [dict(at=(0, -40, -10), r=17, yaw=-24, pitch=4, pose=asleep), dict(at=(18, 0, -8), r=17, yaw=64, pitch=18, pose=asleep), dict(at=(-14, 30, -10), r=17, yaw=-120, pitch=-12, pose=asleep),
            dict(at=(0, -25, 0), r=8, yaw=20, pitch=28, pose=asleep), dict(at=(0, 14, 0), r=16, yaw=20, pitch=24, pose=asleep), dict(at=(0, -10, -24), r=18, yaw=30, pitch=-40, pose=asleep)]
    cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale_island_near.png"), near, size=800, rig=rig, ground=False, sun=(66, 6, -38), cols=3)
    drift = [(0, -12, -9, 14, 0, 6), (15, -7, -10, 5, 18, 0), (-15, -7, -8, 6, -16, 4), (16, 5, -12, -4, 20, 0), (-16, 5, -10, -6, -18, 0), (0, 0, -22, 5, 3, 8), (3, 9, -14, -14, 5, 0), (-2, 15, -10, -18, -6, 5)]
    for o, (x, y, z, a, b, c) in zip(crust_obs, drift):    # the shell breaks away: every piece turns about its own middle
        mid = sum((Vector(v) for v in o.bound_box), Vector()) / 8
        R = (Matrix.Rotation(math.radians(a), 4, "X") @ Matrix.Rotation(math.radians(b), 4, "Y") @ Matrix.Rotation(math.radians(c), 4, "Z"))
        o.matrix_world = Matrix.Translation(Vector((x, y, z)) + o.matrix_world @ mid) @ R @ o.matrix_world.to_3x3().to_4x4() @ Matrix.Translation(-mid)
    wake = dict(SWIM_UP)
    cr.photo(os.path.join(sw.PREVIEWS, "Animals", "whale_wakes.png"), [dict(at=(0, 0, -16), r=50, yaw=-34, pitch=6, pose=wake), dict(at=(0, 2, -16), r=56, yaw=78, pitch=4, pose=wake)], size=1000, rig=rig, ground=False, sun=(66, 6, -38), cols=2)


REGISTRY = {"whale": whale, "crust": crust_all, "scene": scene}
REGISTRY.update({f"whale_crust_{k}": (lambda k=k: crust(k)) for k in range(1, 9)})

if __name__ == "__main__":
    sw.build(REGISTRY)
