"""Three homes from the inside: the house the village lends to the player, the house of Juno the musician and the winter studio
of Ines the painter. The shell and the plain furniture come from home_shell.py, everything a home is known for is made here.

    Blender -b --factory-startup -P tools/art/blender/homes_b.py -- home_yours home_juno home_ines
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import home_shell
import swlib as sw
from home_shell import *

UPRIGHT = (math.pi / 2, 0, 0)                                               # turns the axis of a lathe toward -Y, out of a wall


# ------------------------------------------------------------------ small things for all three
def disc(k, mat, r, at, n=12, rot=UPRIGHT, squash=1.0, rnd=None):
    """Flat round face. As it stands it looks toward -Y."""
    with k.at(at, rot):
        k.poly(mat, [(math.cos(TAU * i / n) * r, math.sin(TAU * i / n) * r * squash, 0) for i in range(n)], [tuple(range(n))], X, rnd)


def flat(k, mat, pts, y=0.0, grain=X, rnd=None):
    """Flat shape (x, z) on a wall frame, counter-clockwise seen from the room."""
    k.poly(mat, [(x, y, z) for x, z in pts], [tuple(range(len(pts)))], grain, rnd)


def ribbon(k, mat, pts, w, y=0.0):
    """Flat painted line along (x, z) points on a wall frame."""
    pts = [Vector((x, y, z)) for x, z in pts]
    side = [((pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized().cross(FRONT)) for i in range(len(pts))]
    vs = [p + s * w / 2 * q for p, s in zip(pts, side) for q in (1, -1)]
    k.poly(mat, vs, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2)[::-1] for i in range(len(pts) - 1)], X)


def curl_line(x, z, r, turns=1.6, n=11, a0=0.0, way=1):
    """(x, z) points of a little wind curl."""
    return [(x + math.cos(a0 + way * TAU * turns * i / n) * r * (1 - 0.86 * i / n), z + math.sin(a0 + way * TAU * turns * i / n) * r * (1 - 0.86 * i / n)) for i in range(n + 1)]


def over_the_sill(H, slot):
    """Tied curtains hang in front of the window sill instead of being pierced by its corners."""
    vs = H.k.bag[slot]["v"]
    for _, f, (w, h, panes, arch, u, z, deep) in H.windows:
        inv = f.inverted()
        near = [(i, inv @ Vector(v)) for i, v in enumerate(vs)]
        low = [(i, q) for i, q in near if abs(q.x) < w and -0.45 < q.z < 0.06 and -deep - 0.35 < q.y < -deep + 0.05]
        if low and min(q.z for _, q in low) < -0.2:
            push = max(0.0, max(q.y for _, q in low) + deep + 0.100)
            for i, q in low:
                vs[i] = f @ (q - Y * push)


def slipper(k, mat, lining="cloth_teal", dot="paint_teal", sole="wood_dark", s=1.0, left=False):
    """Soft house shoe with a ball of wool on it, toe toward -Y."""
    m = -1 if left else 1
    out = [(0.030, 0.112), (0.041, 0.055), (0.038, -0.010), (0.047, -0.070), (0.041, -0.118), (0.016, -0.148), (-0.018, -0.146), (-0.041, -0.110), (-0.045, -0.050), (-0.036, 0.020), (-0.037, 0.078), (-0.021, 0.118), (0.008, 0.128)]
    ring = [(x * m, y) for x, y in out][::m]

    def upper(u, v, more=0.0):
        y = -0.002 - 0.146 * math.sin(v * math.pi / 2)
        side = 0.047 * math.sqrt(max(0.0, 1 - (max(0.0, -y - 0.062) / 0.090) ** 2)) * (0.92 + 0.08 * smooth(0, 0.4, v))
        h = 0.056 * max(0.0, 1 - v ** 2.6) ** 0.7 + 0.003
        a = math.pi * u
        return Vector((m * (0.001 - (side + more) * math.cos(a)), y, 0.013 + (h + more) * math.sin(a) ** 0.75))
    with k.at(scale=s):
        k.plate(sole, [(x, y, 0) for x, y in ring], Z, 0.015, 0.003, grain=Y)
        k.poly(lining, [(x * 0.92, y * 0.94, 0.0158) for x, y in ring], [tuple(range(len(ring)))], Y, rnd=0.2)
        k.grid(mat, lambda u, v: upper(u, v), 6, 4, X, flip=m > 0, edge=0.1)
        rim = lambda u, v: upper(u, 0, 0.005 if 0.2 < v < 0.9 else 0.0) + Vector((0, (0.004, 0.006, -0.006, -0.012)[round(v * 3)], 0))
        k.grid(lining, rim, 6, 3, X, flip=m > 0)
        k.ball(dot, 0.0135, upper(0.5, 0.36) + Vector((0, 0, 0.007)), sides=7, rings=4)


def _flat_flower(k, at, h, petal, eye, leaf="leaf_prop", lean=(0.0, 0.0), r=0.032, n=7):
    """The flower that stood here before. It is still counted out, so that everything after it keeps its random numbers."""
    at = Vector(at)
    top = at + Vector((lean[0], lean[1], h))
    k.tube(leaf, [at, at.lerp(top, 0.55) + Vector((-lean[0], -lean[1], 0)) * 0.18, top], 0.0035, 4, caps=False)
    for i, t in enumerate((0.42, 0.62)):
        k.leaf(leaf, at.lerp(top, t), (math.cos(i * 2.6 + 0.4), math.sin(i * 2.6 + 0.4), 0.7), Z, 0.06, 0.026, sway=(0, 0.2))
    n_ = (top - at).normalized() * 0.5 + Vector((0, -0.75, 0.25))
    n_.normalize()
    s = n_.orthogonal().normalized()
    t = n_.cross(s)
    for i in range(n):
        a = TAU * i / n
        d, q = s * math.cos(a) + t * math.sin(a), s * math.cos(a + math.pi / 2) + t * math.sin(a + math.pi / 2)
        k.poly(petal, [top + d * r * 0.2, top + d * r * 0.75 - q * r * 0.36 + n_ * r * 0.12, top + d * r * 1.35 + n_ * r * 0.05, top + d * r * 0.75 + q * r * 0.36 + n_ * r * 0.12], [(0, 1, 2, 3), (3, 2, 1, 0)], d, sway=[0.1] * 4)
    with k.at(top + n_ * 0.004, n_.to_track_quat("Z", "Y").to_euler()):
        k.lathe(eye, [(r * 0.40, 0.0), (r * 0.30, r * 0.22), (0, r * 0.30)], 7)


def flower(k, at, h, petal, eye, leaf="leaf_prop", lean=(0.0, 0.0), r=0.032, n=7):
    """Fresh from the garden: one large blossom, a smaller one and a bud, on stems that bend, with leaves."""
    _flat_flower(Kit(), at, h, petal, eye, leaf, lean, r, n)
    at = Vector(at)
    made = []
    with own_dice(h, r, n) as rng:
        for (x, y, z), look, size, open_ in (((lean[0], lean[1], h), (0.10, -0.85, 0.45), 1.45, True), ((0.052, -0.022, h * 0.74), (0.55, -0.75, 0.30), 1.15, True), ((-0.066, 0.004, h * 0.70), (-0.75, -0.30, 0.55), 0.55, False)):
            head, d = at + Vector((x, y, z)), Vector(look).normalized()
            foot = at + Vector((x * 0.18, y * 0.18, 0.0))
            back = head - d * r * size * (0.40 if open_ else 0.10)
            made += sw.flower(head, d, r * size, rng, petal, eye, 7 if size > 1.3 else 6, cup=0.34, sway=0.1, tint=0.35 + 0.3 * (size > 1.3), wide=1.16) if open_ else sw.flower_bud(head, d, r * size, rng, petal, sway=0.1)
            made += sw.flower_stalk(foot, back, rng, 0.0034, 0.10, (0.0, 0.1))
            knee = foot + (back - foot) * 0.55 + Z * (0.10 * (back - foot).length)
            for q, side in (((0.42, 1), (0.95, -1)) if size > 1.3 else ((0.70, 1),)):
                out = Vector((math.cos(rng.uniform(-0.5, 0.5)) * side, rng.uniform(-0.7, 0.1), 0.55))
                made += sw.flower_leaf(foot.lerp(knee, q), out, rng.uniform(0.058, 0.074), 0.030, rng, sway=(0.0, 0.1))
        for mat, vs, fs, kw in list(made):
            if not mat.startswith(("petal_", "cloth_", "leaf_")) and mat == petal:                         # paint is drawn from one side only
                made.append((mat, vs, [f[::-1] for f in fs], kw))
        k.pieces(made)


# ------------------------------------------------------------------ home_yours: the table with the island
def island_table(k, R=0.875, r=0.80, h=0.70):
    """Round table. Inside its rim lies an empty dark sea, on which the game puts the living island."""
    n = 32
    k.poly("paint_sea", [pol(r + 0.006, TAU * i / n, h) for i in range(n)], [tuple(range(n))], X, rnd=0.5)
    k.poly("wood_dark", [pol(R - 0.03, TAU * i / 16, h - 0.06) for i in range(16)][::-1], [tuple(range(16))], X)
    q, c = (R - r) / 2, (R + r) / 2
    sect = [(-q, -0.066), (q - 0.018, -0.062), (q, -0.040), (q, 0.028), (q - 0.012, 0.040), (-q + 0.010, 0.040), (-q, 0.031), (-q, -0.003)]
    for i in range(8):                                                      # eight curved boards, joined between the notches
        a0 = TAU * (i + 0.5) / 8
        arc = [a0 - 0.0055 + (TAU / 8 + 0.011) * j / 4 for j in range(5)]
        lift = rr(-0.0015, 0.0015)
        k.sweep("wood", [pol(c, a, h + lift) for a in arc], sect, Z, open_back=True, caps=False)
        arc = [a0 - TAU / 16 + 0.040 + (TAU / 8 - 0.08) * j / 4 for j in range(5)]
        k.sweep("metal_brass", [pol(c + 0.004, a, h + 0.0405) for a in arc], [(0.015, 0), (0.0135, 0.0035), (-0.0135, 0.0035), (-0.015, 0)], Z, open_back=True, caps=False, chamfers=False)
        a = TAU * i / 8                                                      # the notch itself: a small dart, long for the four winds, longest for north
        big = i % 2 == 0
        tip, back, w = c - (0.036 if big else 0.022), c + (0.031 if big else 0.020), 0.026 if big else 0.015
        k.poly("wood_dark" if i != 2 else "paint_coral", [pol(tip, a, h + 0.0435), pol(back, a - w / c, h + 0.0435), pol(back - 0.010, a, h + 0.0435), pol(back, a + w / c, h + 0.0435)], [(0, 1, 2, 3)], X)
    k.lathe("wood", [(0.70, h - 0.150), (0.715, h - 0.155), (0.735, h - 0.062)], 20, edge=[0.8, 0])
    k.lathe("wood", [(0.150, 0.075), (0.165, 0.10), (0.120, 0.155), (0.085, 0.24), (0.105, 0.33), (0.150, 0.40), (0.110, 0.47), (0.135, 0.56), (0.24, h - 0.06)], 10, edge=[0.5, 0.3, 0, 0, 0.4, 0.2, 0.2, 0.2])
    for i in range(4):
        a = TAU * (i + 0.5) / 4
        P = lambda q, z: pol(q, a, z)
        k.sweep("wood", [P(0.09, 0.185), P(0.24, 0.175), P(0.40, 0.095), P(0.53, 0.040), P(0.62, 0.050)], rect(0.085, 0.075, 0.018), Z, [1.15, 1.05, 0.9, 0.85, 0.75])
        k.bar("wood", [P(0.10, 0.42), P(0.27, 0.46), P(0.46, 0.545), P(0.60, h - 0.075)], 0.05, 0.045, up=Z, caps=False)


# ------------------------------------------------------------------ home_yours: seven keepsakes, about 0.16 m tall, front toward -Y
def keep_windmill(a, s):
    a.lathe("wood", [(0.046, 0), (0.047, 0.010), (0.036, 0.055), (0.030, 0.094)], 8, edge=[0.7, 0, 0])
    a.lathe("wood_dark", [(0.041, 0.025), (0.053, 0.028), (0.052, 0.034), (0.038, 0.035)], 8, edge=[0, 0.8, 0])
    a.lathe("paint_coral", [(0.036, 0.091), (0.037, 0.098), (0.027, 0.117), (0.0, 0.130)], 8, edge=[0.8, 0, 0])
    flat(a, "paint_teal", [(-0.011, 0.0), (0.011, 0.0), (0.011, 0.020), (0.006, 0.027), (-0.006, 0.027), (-0.011, 0.020)], -0.0475)
    flat(a, "wood_dark", [(-0.006, 0.062), (0.006, 0.062), (0.006, 0.075), (-0.006, 0.075)], -0.0365)
    a.bar("wood_dark", [(0, -0.02, 0.104), (0, -0.048, 0.104)], 0.010)
    with s.at((0, -0.050, 0.104)):
        s.ball("metal_brass", (0.008, 0.007, 0.008), (0, -0.002, 0), sides=6, rings=4)
        for i in range(4):
            with s.at(rot=(0, 0.42 + math.pi / 2 * i, 0)):
                s.bar("wood_dark", [(0, 0, 0.003), (0, 0, 0.066)], 0.0045, up=Y)
                s.hexa("paper", [(x, y, z) for z in (0.018, 0.064) for y in (-0.0012, 0.0012) for x in (0.002, 0.021 if z > 0.03 else 0.017)], 0.0, (), Z, worn=0)
                for z in (0.030, 0.042, 0.054):
                    s.bar("wood_dark", [(0.001, -0.002, z), (0.021, -0.002, z)], 0.0022, up=Y, caps=False)


def keep_stones(a):
    a.lathe("leaf_prop", [(0.060, 0), (0.059, 0.008), (0.044, 0.014), (0, 0.016)], 9, wob=0.12)
    for x, y, h, r, lean, turn in ((0.004, 0.018, 0.158, 0.019, 0.05, 0.2), (-0.032, 0.006, 0.112, 0.016, -0.12, -0.3), (0.036, 0.004, 0.126, 0.016, 0.14, 0.5), (-0.020, -0.026, 0.066, 0.013, -0.08, 0.1), (0.022, -0.030, 0.050, 0.012, 0.10, -0.2)):
        with a.at((x, y, 0.004), (0, lean, turn), (1, 0.72, 1)):
            a.lathe("wood", [(r, 0), (r * 1.10, h * 0.32), (r * 0.94, h * 0.78), (r * 0.52, h * 0.965), (0, h)], 7, wob=0.10, edge=[0, 0, 0.5, 0.3])
            ribbon(a, "paint_teal", curl_line(0, h * 0.62, r * 0.62, 1.4, 8, 1.2), 0.0032, -r * 1.12)
    a.ball("leaf_prop", (0.012, 0.010, 0.006), (0.0125, 0.016, 0.1575), sides=6, rings=3)


def keep_sluice(a, w):
    for s in (-1, 1):
        a.box("wood", (0.036, 0.044, 0.060), (s * 0.045, 0.006, 0.030), (0, s * 0.03, 0), 0.007, ("-z",), jit=0.002)
        a.bar("wood_dark", [(s * 0.024, 0.0, 0.0), (s * 0.022, 0.0, 0.112)], 0.012, up=Y)
    a.bar("wood_dark", [(-0.040, 0.0, 0.106), (0.040, 0.0, 0.108)], 0.015, 0.012)
    a.bar("wood_dark", [(-0.030, 0.0, 0.066), (0.030, 0.0, 0.065)], 0.009)
    a.box("paint_teal", (0.036, 0.008, 0.044), (0, 0.004, 0.038), bev=0.002)
    a.bar("metal_brass", [(0, 0.004, 0.058), (0, 0.004, 0.120)], 0.005, up=Y, caps=False)
    a.poly("paint_sea", [(-0.040, -0.052, 0.004), (0.040, -0.052, 0.004), (0.024, -0.004, 0.012), (0.024, 0.0, 0.020), (-0.024, 0.0, 0.020), (-0.024, -0.004, 0.012)], [(0, 1, 2, 5), (5, 2, 3, 4)], Y)
    a.poly("paint_sea", [(-0.040, -0.052, 0.0), (0.040, -0.052, 0.0), (0.040, -0.052, 0.004), (-0.040, -0.052, 0.004), (0.024, -0.004, 0.0), (0.024, -0.004, 0.012), (-0.024, -0.004, 0.0), (-0.024, -0.004, 0.012)], [(0, 1, 2, 3), (1, 4, 5, 2), (6, 0, 3, 7)], X)
    for i, (x, r) in enumerate(((-0.014, 0.008), (0.002, 0.010), (0.016, 0.007))):
        a.ball("paper", (r, r * 0.8, r * 0.7), (x, -0.012 - 0.003 * (i % 2), 0.013), sides=6, rings=4)
    for s in (-1, 1):
        a.ball("leaf_prop", (0.016, 0.016, 0.007), (s * 0.048, 0.006, 0.061), sides=6, rings=4)
    with w.at((0, -0.014, 0.126)):
        w.ring("paint_coral", 0.032, 0.0042, rot=UPRIGHT, n=12, sides=4)
        for i in range(3):
            t = math.pi * i / 3
            w.bar("paint_coral", [(math.cos(t) * -0.031, 0, math.sin(t) * -0.031), (math.cos(t) * 0.031, 0, math.sin(t) * 0.031)], 0.0045, up=Y, caps=False)
        w.lathe("metal_brass", [(0.008, -0.004), (0.008, 0.004), (0, 0.007)], 6, rot=UPRIGHT)
        w.bar("wood_dark", [(0, 0.002, 0), (0, 0.016, 0)], 0.006)


def keep_tree(a):
    a.lathe("leaf_prop", [(0.052, 0), (0.050, 0.006), (0, 0.010)], 8, wob=0.10)
    a.tube("wood", [(0.0, 0.0, 0.002), (0.004, 0.0, 0.028), (-0.004, 0.0, 0.058), (0.002, 0.0, 0.094)], [0.022, 0.0145, 0.0135, 0.019], 7, caps=False)
    for i in range(5):
        t = TAU * i / 5 + 0.5
        a.bar("wood", [pol(0.012, t, 0.018), pol(0.028, t + 0.2, 0.009), pol(0.044, t + 0.1, 0.004)], 0.009, 0.008)
    for s in (-1, 1):
        a.bar("wood", [(s * 0.006, 0, 0.070), (s * 0.026, 0.0, 0.098)], 0.009, up=Y, caps=False)
    disc(a, "wood_dark", 0.0085, (-0.001, -0.0165, 0.044), 8, squash=1.35)
    a.ball("metal_brass", (0.0055, 0.004, 0.007), (-0.001, -0.0165, 0.042), sides=6, rings=4)
    for x, y, z, r in ((0.0, 0.0, 0.128, 0.034), (-0.032, -0.004, 0.110, 0.026), (0.033, 0.002, 0.112, 0.027), (0.006, -0.022, 0.108, 0.022), (-0.004, 0.024, 0.112, 0.024)):
        a.ball("leaf_prop", (r, r * 0.95, r * 0.80), (x, y, z), (0, 0, x * 40), sides=7, rings=4, wob=0.10)
    for x, y, z in ((-0.020, -0.028, 0.120), (0.022, -0.026, 0.128), (0.040, -0.014, 0.106)):
        a.ball("paint_coral", 0.005, (x, y, z), sides=5, rings=3)


def keep_lighthouse(a, l):
    a.lathe("wood", [(0.054, 0), (0.050, 0.012), (0.036, 0.017), (0.0, 0.018)], 8, wob=0.20, edge=[0, 0.5, 0])
    cuts = ((0.0335, 0.012), (0.0300, 0.040), (0.0268, 0.066), (0.0235, 0.092))
    for i, m in enumerate(("paper", "paint_coral", "paper")):
        a.lathe(m, [cuts[i], cuts[i + 1]], 10)
    a.lathe("wood_dark", [(0.0235, 0.090), (0.0345, 0.096), (0.0345, 0.101), (0.0, 0.101)], 10, edge=[0, 0.8, 0])
    for i in range(5):
        a.bar("wood_dark", [pol(0.018, TAU * (i + 0.5) / 5, 0.101), pol(0.018, TAU * (i + 0.5) / 5, 0.130)], 0.0035, up=X, caps=False)
    a.lathe("paint_coral", [(0.0, 0.127), (0.0275, 0.128), (0.0285, 0.131), (0.012, 0.147), (0.0, 0.152)], 10, edge=[0, 0.9, 0, 0])
    a.ball("metal_brass", 0.0055, (0, 0, 0.156), sides=6, rings=4)
    flat(a, "paint_teal", [(-0.009, 0.016), (0.009, 0.016), (0.009, 0.034), (0.0, 0.041), (-0.009, 0.034)], -0.0340)
    for x, z, y in ((0.004, 0.056, -0.0288), (-0.003, 0.080, -0.0258)):
        flat(a, "wood_dark", [(x - 0.004, z - 0.005), (x + 0.004, z - 0.005), (x + 0.004, z + 0.006), (x - 0.004, z + 0.006)], y)
    with l.at((0, 0, 0.1155), (0, 0, 0.5), (1.45, 0.75, 1.0)):
        l.lathe("lamp_glow", [(0, -0.0115), (0.0085, -0.008), (0.0105, 0.0), (0.0085, 0.008), (0, 0.0115)], 8)


def keep_bell(a, c):
    a.box("wood", (0.104, 0.104, 0.009), bev=0.003, skip=("-z",), base=True)
    a.box("wood", (0.084, 0.084, 0.008), (0, 0, 0.009), bev=0.003, skip=("-z",), base=True)
    for x in (-1, 1):
        for y in (-1, 1):
            a.bar("paint_coral", [(x * 0.032, y * 0.032, 0.016), (x * 0.029, y * 0.029, 0.110)], 0.009, up=X, caps=False)
        a.bar("wood_dark", [(x * 0.029, -0.044, 0.103), (x * 0.029, 0.044, 0.103)], 0.008)
        a.bar("wood_dark", [(-0.044, x * 0.029, 0.108), (0.044, x * 0.029, 0.108)], 0.008)
    rings = ((0.0735, 0.108, 0.014), (0.048, 0.120, 0.004), (0.024, 0.136, 0.0), (0.006, 0.150, 0.0))
    P = lambda r, z, up, i: Vector((math.cos(TAU * i / 8) * r * (1.0 if i % 2 == 0 else 0.745), math.sin(TAU * i / 8) * r * (1.0 if i % 2 == 0 else 0.745), z + (up if i % 2 == 0 else 0)))
    with a.at(rot=(0, 0, math.pi / 4)):                                     # roof with four corners that curl up
        vs = [P(r, z, up, i) for r, z, up in rings for i in range(8)]
        a.poly("paint_teal", vs, [(8 * j + i, 8 * j + (i + 1) % 8, 8 * j + 8 + (i + 1) % 8, 8 * j + 8 + i) for j in range(3) for i in range(8)], Z, edge=[0.6] * 8 + [0.0] * 16)
        under = [P(0.0735, 0.108, 0.014, i) for i in range(8)] + [Vector((0, 0, 0.112))]
        a.poly("wood_dark", under, [((i + 1) % 8, i, 8) for i in range(8)], X)
    a.ball("metal_brass", (0.007, 0.007, 0.010), (0, 0, 0.156), sides=6, rings=4)
    a.lathe("metal_brass", [(0.0225, 0.040), (0.0230, 0.044), (0.0170, 0.056), (0.0145, 0.076), (0.007, 0.087), (0.004, 0.100)], 10, edge=[0.9, 0, 0, 0, 0])
    a.lathe("metal_brass", [(0.0, 0.080), (0.012, 0.074), (0.0145, 0.056), (0.0225, 0.040)], 10)
    c.tube("wood_dark", [(0, 0, 0.081), (0, 0, 0.040)], 0.0022, 4)
    c.ball("metal_brass", (0.0068, 0.0068, 0.0075), (0, 0, 0.036), sides=7, rings=4)


def keep_whale(a):
    """Head toward -X, floating. Its middle is the origin."""
    prof = ((0.0, 0.0), (0.42, 0.0), (0.74, 0.002), (0.95, 0.002), (1.0, 0.001), (0.95, 0.0), (0.80, 0.0), (0.58, 0.004), (0.36, 0.011), (0.19, 0.020))
    xs = (-0.082, -0.078, -0.066, -0.046, -0.022, 0.002, 0.024, 0.044, 0.060, 0.074)
    m, R, sides = len(prof), 0.036, 10

    def P(i, j, out=0.0):
        t = TAU * j / sides + TAU / sides / 2
        r = R * max(prof[i][0], 0.02) + out
        up = math.sin(t)
        return Vector((xs[i] - out * (1 if i < 3 else 0), math.cos(t) * r * 0.96, prof[i][1] + up * r * (0.98 if up > 0 else 0.84)))
    vs = [P(i, j) for i in range(m) for j in range(sides)]
    back, belly = [], []
    for i in range(m - 1):
        for j in range(sides):
            f = (i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j)[::-1]
            (belly if 5 <= j <= 8 and i < 7 else back).append(f)
    patch(a, "paint_teal", vs, back, grain=X, rnd=0.6)
    patch(a, "paper", vs, belly, grain=X, rnd=0.6)
    for y in (-1, 1):                                                       # flippers and fluke
        root, tip = Vector((-0.030, y * 0.030, -0.014)), Vector((-0.004, y * 0.066, -0.032))
        a.hexa("paint_teal", [root + Vector((-0.012, 0, 0)), root + Vector((0.014, 0, 0)), tip + Vector((-0.002, 0, 0)), tip + Vector((0.012, 0, 0)), root + Vector((-0.012, 0, 0.006)), root + Vector((0.014, 0, 0.006)), tip + Vector((-0.002, 0, 0.003)), tip + Vector((0.012, 0, 0.003))][::1 if y > 0 else 1], 0.001, (), Y) if y > 0 else \
            a.hexa("paint_teal", [tip + Vector((-0.002, 0, 0)), tip + Vector((0.012, 0, 0)), root + Vector((-0.012, 0, 0)), root + Vector((0.014, 0, 0)), tip + Vector((-0.002, 0, 0.003)), tip + Vector((0.012, 0, 0.003)), root + Vector((-0.012, 0, 0.006)), root + Vector((0.014, 0, 0.006))], 0.001, (), Y)
        c, q = Vector((0.072, 0, 0.021)), y
        lobe = [c + Vector((0, 0, 0)), c + Vector((0.012, q * 0.020, 0.006)), c + Vector((0.034, q * 0.042, 0.013)), c + Vector((0.030, q * 0.018, 0.010)), c + Vector((0.020, 0, 0.005))]
        h = Vector((0, 0, 0.0035))
        k_ = lobe if q > 0 else lobe[::-1]
        a.poly("paint_teal", [p + h for p in k_] + [p - h for p in k_], [(4, 3, 2, 1, 0), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)], X)
        a.ball("wood_dark", 0.0040, (-0.0590, y * 0.0268, 0.0045), sides=6, rings=4)
        a.ball("paper", 0.0016, (-0.0615, y * 0.0300, 0.0065), sides=4, rings=3)
    moss = [P(i, j, 0.0016) for i in (3, 4, 5, 6) for j in (1, 2, 3)]        # the garden on its back
    a.poly("leaf_prop", moss, [(3 * i + j, 3 * i + 3 + j, 3 * i + 4 + j, 3 * i + 1 + j) for i in range(3) for j in range(2)], X, convex=False)
    a.poly("leaf_prop", moss, [(3 * i + j, 3 * i + 3 + j, 3 * i + 4 + j, 3 * i + 1 + j)[::-1] for i in range(3) for j in range(2)], X)
    a.bar("wood", [(-0.012, 0.004, 0.034), (-0.011, 0.004, 0.050)], 0.004, up=X, caps=False)
    a.ball("leaf_prop", (0.012, 0.012, 0.010), (-0.011, 0.004, 0.056), sides=6, rings=4, wob=0.1)
    a.ball("leaf_prop", (0.007, 0.007, 0.006), (0.010, -0.006, 0.037), sides=5, rings=3)


KEEP = ("windmill", "stones", "sluice", "tree", "lighthouse", "bell", "whale")


def keep_shelf(H, x, z=1.12, step=0.280, depth=0.262):
    """Long wall shelf: seven arches, seven plinths with a brass button, and what stands on them."""
    k, M, w, top = H.k, H.wall("back", x=x), 7 * step + 0.07, 0.044
    mid = -0.147                                                            # the whale swims in circles of 0.13 m over its plinth, that needs room at the back
    with k.at(M=M):
        k.box("wood", (w, depth, 0.042), (0, -depth / 2, z - 0.021), (0, 0.003, 0), 0.012, ("+y",), jit=0.002, grain=X)
        k.wbeam("wood_dark", (-w / 2 + 0.02, z - 0.075), (w / 2 - 0.02, z - 0.078), 0.055, 0.026, n=3)
        for i in range(4):
            q = lerp(-w / 2 + 0.13, w / 2 - 0.13, i / 3)
            k.sweep("wood_dark", [(q, -0.018, z - 0.25), (q, -0.050, z - 0.17), (q, -0.115, z - 0.10), (q, -depth + 0.035, z - 0.050)], [(-0.017, -0.017), (0.017, -0.017), (0.017, 0.017), (-0.017, 0.017)], X, [0.9, 1.15, 1.1, 0.8], chamfers=False)
        for i in range(7):
            c, half, hh = (i - 3) * step, step / 2 - 0.004, 0.215 + (0.006, -0.008, 0.012, 0.0, 0.016, -0.004, 0.008)[i]
            arch = [(c + half * math.cos(t), 0, z + hh * 0.60 + math.sin(t) * hh * 0.52) for t in np.linspace(0, math.pi, 8)]
            k.plate("paint_teal", [(c - half, 0, z - 0.01), (c + half, 0, z - 0.01)] + arch, FRONT, 0.014, 0.006, grain=Z)
            if i < 6:
                k.ball("metal_brass", (0.010, 0.006, 0.010), (c + step / 2, -0.016, z + hh * 0.60 - 0.006), sides=6, rings=4)
            k.box("wood_dark", (0.126, 0.122, top), (c, mid, z), (0, 0, rr(-0.03, 0.03)), 0.009, ("-z",), base=True, jit=0.0015, grain=X)
            k.lathe("metal_brass", [(0.0165, 0.0), (0.0165, 0.004), (0.011, 0.009), (0, 0.011)], 9, (c, mid - 0.060, z + top * 0.52), UPRIGHT, edge=[0, 0.6, 0])
    make = dict(windmill=keep_windmill, stones=keep_stones, sluice=keep_sluice, tree=keep_tree, lighthouse=keep_lighthouse, bell=keep_bell, whale=keep_whale)
    more = dict(windmill=("sails", (0, -0.050, 0.104)), sluice=("wheel", (0, -0.014, 0.126)), lighthouse=("lamp", (0, 0, 0.1155)), bell=("clapper", (0, 0, 0.081)))
    for i, name in enumerate(KEEP):
        P = M @ Matrix.Translation(((i - 3) * step, mid, z + top))
        H.spot("keep_" + name, P @ Vector(), facing=(0, -1))
        Q = P @ Matrix.Translation((0, 0, 0.05 + 0.034)) if name == "whale" else P
        kits = [H.part("keep_" + name, Q @ Vector())]
        if name in more:
            kits.append(H.part(f"keep_{name}_{more[name][0]}", Q @ Vector(more[name][1])))
        for c in kits:
            c.M = Q @ Matrix.Scale(0.93, 4) if name == "whale" else Q
        make[name](*kits)
        for c in kits:
            c.M = Matrix.Identity(4)
    H.solid((w, depth, 0.42), (0, -depth / 2, z - 0.10), M=M)


# ------------------------------------------------------------------ home_yours: frames, barometer
def picture_wall(H, y, z=1.50):
    """Six empty frames around the biggest one. Their paper waits for the photographs of the player."""
    k = H.k
    big, mid, small = (0.72, 0.48), (0.54, 0.36), (0.42, 0.28)
    # number, inner size, place of the middle (to the right, up), slot, width of the frame, depth
    six = ((1, small, (-0.765, 0.250), "wood_dark", 0.050, 0.030), (2, mid, (-0.830, -0.215), "wood", 0.058, 0.036), (3, big, (0.0, 0.215), "wood", 0.072, 0.044),
           (4, mid, (-0.030, -0.345), "paint_teal", 0.046, 0.028), (5, mid, (0.830, 0.240), "wood_dark", 0.060, 0.034), (6, small, (0.735, -0.200), "metal_brass", 0.034, 0.026))
    for i, (w, h), (dx, dz), mat, wide, d in six:
        M = H.wall("right", y=y, z=z) @ Matrix.Translation((dx, 0, dz))
        with k.at(M=M):
            framed(k, w, h, mat, wide, d)
            top, q = h / 2 + wide, w * 0.28
            k.ball("metal_brass", (0.009, 0.012, 0.009), (0, -0.010, top + 0.075), sides=6, rings=4)
            for s in (-1, 1):                                               # the string it hangs from
                k.bar("wood_dark", [(s * q, -0.008, top - 0.012), (0, -0.010, top + 0.075)], 0.005, up=FRONT, caps=False)
            for sx in (-1, 1):                                              # corners as in an album, for a picture that will come
                for sz in (-1, 1):
                    c = [(sx * w / 2, sz * h / 2), (sx * (w / 2 - 0.045), sz * h / 2), (sx * w / 2, sz * (h / 2 - 0.045))]
                    flat(k, "cloth_teal", c if sx * sz > 0 else c[::-1], -0.0118)          # 1.8 mm in front of the photograph, as if they held it
        H.spot(f"frame_{i}", M @ Vector((0, -0.010, 0)), 0, w, h, facing=(-1, 0))


def barometer(H, x, z):
    """Brass barometer: sun at the top, then clockwise cloud, rain, fog, snow, 72 degrees apart. The hand points up, at the sun."""
    k, M = H.k, H.wall("front", x=x, z=z)
    face = -0.030
    with k.at(M=M):
        k.lathe("wood", [(0.185, 0.0), (0.185, 0.016), (0.168, 0.026), (0.150, 0.026)], 18, rot=UPRIGHT, edge=[0, 0.8, 0])
        k.lathe("metal_brass", [(0.158, 0.020), (0.156, 0.044), (0.146, 0.052), (0.136, 0.046), (0.130, 0.030)], 20, rot=UPRIGHT, edge=[0, 0.8, 0.8, 0])
        disc(k, "paper", 0.133, (0, face, 0), 20)
        with k.at((0, 0, 0.185)):                                           # a small brass wave crowns it
            k.ring("metal_brass", 0.020, 0.0055, (0, -0.012, 0.016), UPRIGHT, 10, 5)
        y, R = face - 0.0012, 0.092
        for i in range(5):
            a = math.pi / 2 - TAU * i / 5
            with k.at((math.cos(a) * R, y, math.sin(a) * R)):
                [sun_mark, cloud_mark, rain_mark, fog_mark, snow_mark][i](k)
            for j in range(1, 4):
                b = a - TAU / 5 * j / 4
                with k.at(rot=(0, math.pi / 2 - b, 0)):
                    flat(k, "wood_dark", [(-0.0016, 0.116), (0.0016, 0.116), (0.0016, 0.126), (-0.0016, 0.126)], y)
        k.lathe("metal_brass", [(0.010, 0.026), (0.010, 0.044), (0.006, 0.050), (0, 0.051)], 8, rot=UPRIGHT)
    hand = H.part("barometer_hand", M @ Vector((0, -0.040, 0)))
    with hand.at(M=M):
        k_ = hand
        pts = [(-0.0045, -0.034), (0.0045, -0.034), (0.0060, -0.010), (0.0035, 0.052), (0.0105, 0.052), (0.0, 0.082), (-0.0105, 0.052), (-0.0035, 0.052), (-0.0060, -0.010)]
        a, b = [(x_, -0.0375, z_) for x_, z_ in pts], [(x_, -0.0405, z_) for x_, z_ in pts]
        n = len(pts)
        k_.poly("wood_dark", a + b, [tuple(range(n))[::-1], tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], Z)
        k_.lathe("wood_dark", [(0.012, 0.0372), (0.012, 0.0408)], 9, (0, 0, -0.036), UPRIGHT)
        disc(k_, "wood_dark", 0.012, (0, -0.0408, -0.036), 9)
    H.spot("barometer", M @ Vector((0, -0.040, 0)), facing=(0, 1))


def cloud_at(k, mat, x, z, s, y=0.0):
    out = [(-0.024, -0.010), (0.024, -0.010), (0.029, -0.003), (0.026, 0.005), (0.018, 0.007), (0.014, 0.014), (0.004, 0.018), (-0.006, 0.015), (-0.011, 0.009), (-0.019, 0.010), (-0.027, 0.004), (-0.029, -0.004)]
    flat(k, mat, [(x + a * s, z + b * s) for a, b in out], y)


def sun_mark(k):
    flat(k, "paint_coral", [(math.cos(TAU * i / 12) * 0.0125, math.sin(TAU * i / 12) * 0.0125) for i in range(12)])
    for i in range(8):
        a, w = TAU * i / 8, 0.20
        flat(k, "metal_brass", [(math.cos(a - w) * 0.016, math.sin(a - w) * 0.016), (math.cos(a) * 0.025, math.sin(a) * 0.025), (math.cos(a + w) * 0.016, math.sin(a + w) * 0.016)])


def cloud_mark(k):
    cloud_at(k, "cloth_teal", 0, 0, 0.92)


def rain_mark(k):
    cloud_at(k, "paint_sea", 0, 0.008, 0.80)
    for x, z in ((-0.013, -0.008), (0.001, -0.013), (0.014, -0.008)):
        flat(k, "paint_teal", [(x - 0.0032, z - 0.006), (x, z - 0.010), (x + 0.0032, z - 0.006), (x + 0.001, z + 0.004)])


def fog_mark(k):
    for j in range(3):
        ribbon(k, "cloth_teal", [(-0.024 + 0.008 * i + 0.004 * (j % 2), (j - 1) * 0.0105 + 0.0030 * math.sin(i * 1.7 + j)) for i in range(7 - (j % 2))], 0.0050)


def snow_mark(k):
    for i in range(3):
        a = math.pi * i / 3 + math.pi / 6
        ribbon(k, "paint_sea", [(math.cos(a) * -0.022, math.sin(a) * -0.022), (math.cos(a) * 0.022, math.sin(a) * 0.022)], 0.0042, -0.0003 * i)
    for i in range(6):
        a = math.pi * i / 3 + math.pi / 6
        for s in (-1, 1):
            p, q = (math.cos(a) * 0.013, math.sin(a) * 0.013), (math.cos(a + s * 0.42) * 0.021, math.sin(a + s * 0.42) * 0.021)
            ribbon(k, "paint_sea", [p, q], 0.0030)


# ------------------------------------------------------------------ home_yours: what else stands around
def trunk(k, w=0.80, d=0.42, h=0.31):
    """Travelling chest with a round lid, two brass bands and a latch."""
    k.box("wood", (w, d, h), (0, 0, 0.02), bev=0.014, skip=("-z", "+z"), base=True, jit=0.004, grain=X)
    arc = [(-d / 2 - 0.008, 0.0), (-d / 2 - 0.008, 0.035)] + [(-math.cos(t) * (d / 2 + 0.006), 0.035 + math.sin(t) * 0.105) for t in np.linspace(0.35, math.pi - 0.35, 5)] + [(d / 2 + 0.008, 0.035), (d / 2 + 0.008, 0.0)]
    k.sweep("wood", [(-w / 2 - 0.008, 0, h + 0.024), (w / 2 + 0.008, 0, h + 0.024)], [(-y, z) for y, z in arc], Z, chamfers=False)
    for x in (-0.27, 0.27):
        pts = [(x, -d / 2 - 0.006, 0.03), (x, -d / 2 - 0.008, h + 0.02)] + [(x, y * 1.02 - 0.0, h + 0.026 + z * 1.03) for y, z in arc[1:-1]] + [(x, d / 2 + 0.010, h + 0.02)]
        ups = [FRONT, FRONT] + [Vector((0, y, z + 0.06)).normalized() for y, z in arc[1:-1]] + [Y]
        k.sweep("metal_brass", pts, [(0.019, 0.0), (0.017, 0.006), (-0.017, 0.006), (-0.019, 0.0)], ups, open_back=True, caps=False, chamfers=False)
        k.box("wood_dark", (0.09, d + 0.02, 0.03), (x, 0, 0.015), bev=0.006, skip=("-z", "+z"))
    k.box("metal_brass", (0.07, 0.016, 0.085), (0, -d / 2 - 0.010, h + 0.012), bev=0.005, skip=("+y",))
    k.ring("metal_brass", 0.020, 0.0045, (0, -d / 2 - 0.022, h - 0.035), (math.pi / 2 - 0.2, 0, 0), 8, 4)


def window_seat(k, w=1.36, d=0.40, h=0.42, cloth="cloth_teal", other="cloth_cream"):
    """Bench below a window with a long cushion and two small ones."""
    k.box("wood", (w, d, 0.045), (0, -d / 2, h - 0.0225), (0, 0.004, 0), 0.013, ("+y",), jit=0.003, grain=X)
    for x in (-1, 1):
        k.box("wood", (0.045, d - 0.05, h - 0.045), (x * (w / 2 - 0.10), -d / 2, 0), bev=0.010, skip=("-z", "+z", "+y"), base=True, grain=Z)
    k.box("wood", (w - 0.16, 0.024, 0.10), (0, -d + 0.045, h - 0.095), bev=0.007, skip=("+z", "+y"), grain=X)
    soft(k, cloth, (w - 0.05, d - 0.03, 0.075), (0, -d / 2, h), cells=(5, 2, 1), e=7, wob=0.012, base=True, seed=3)
    pillow(k, other, (0.33, 0.31, 0.11), (-w / 2 + 0.24, -d / 2 + 0.085, h + 0.200), (1.20, 0.08, 0.22), seed=1, cells=(4, 4, 2))
    pillow(k, cloth, (0.30, 0.28, 0.12), (w / 2 - 0.20, -d / 2 + 0.06, h + 0.185), (1.15, -0.25, -0.40), seed=2, cells=(4, 3, 2))


def pegs(k, w=0.52, n=4):
    """Row of pegs on a wall frame."""
    k.box("wood", (w, 0.024, 0.095), (0, -0.012, 0), (0, 0.012, 0), 0.009, ("+y",), jit=0.002, grain=X)
    out = [lerp(-w / 2 + 0.07, w / 2 - 0.07, i / (n - 1)) for i in range(n)]
    for x in out:
        k.tube("wood_dark", [(x, -0.020, -0.008), (x, -0.070, 0.006), (x, -0.084, 0.012)], [0.010, 0.0085, 0.015], 6)
    return out


def seashell(k, r, at, turn=0.0, tilt=0.5, mat="paper"):
    """Scallop lying on its rim."""
    with k.at(at, (tilt, 0, turn)):
        ribs = [(math.sin(a) * r * (1 + 0.05 * (i % 2)), math.cos(a) * r * (1 + 0.05 * (i % 2)), 0.10 * r if i % 2 else 0.0) for i, a in enumerate(np.linspace(-1.25, 1.25, 7))]
        vs = ribs + [(0, -r * 0.18, 0.0), (0, r * 0.45, r * 0.42)]
        k.poly(mat, vs, [(i + 1, i, 8) for i in range(6)] + [(0, 7, 8), (7, 6, 8)] + [(i, i + 1, 7) for i in range(6)], Y, edge=0.3)


# ------------------------------------------------------------------ home_yours
QUILT = ("TTCT", "TSTC", "CTTT", "TCTS", "STCT")                              # from the foot to the head


def quilt(b, w=0.98, l=1.95, top=0.50, y1=0.234):
    """Thick patched quilt in the frame of bed(): middle on the origin, head toward +Y. High enough for somebody below it, open at the bottom."""
    slot = dict(T="cloth_teal", C="cloth_cream", S="paint_sea")
    edge, y0, rows = w / 2 - 0.044, -l / 2 + 0.05, 2 * len(QUILT)
    xs = [-w / 2 + 0.014, -w / 2 - 0.010] + [edge * (i / 4 - 1) for i in range(9)] + [w / 2 + 0.010, w / 2 - 0.014]

    def P(i, j, more=0.0):
        v, x = j / rows, xs[i]
        y = lerp(y0, y1, v) + 0.010 * math.sin(x * 9 + 1) * v
        if i in (0, 1, 11, 12):                                             # hangs down between mattress and bed
            wave = 0.008 * math.sin(y * 13 + i)
            return Vector((x + math.copysign(wave * 0.5 + more, x), y, top + (-0.066 if i in (1, 11) else -0.134 + wave)))
        puff = (0.0, 0.007, 0.024)[(i - 2) % 2 + j % 2]                      # low where it is stitched, high in the middle of a patch
        high = 0.024 + 0.074 * (1 - abs(x / edge) ** 2.3) + puff
        return Vector((x, y, top + lerp(0.012, high, smooth(0.0, 0.17, v)) + more))
    vs = [P(i, j) for j in range(rows + 1) for i in range(13)]
    for r, line in enumerate(QUILT):
        for c, m in enumerate(line):
            a, e = (0, 4, 6, 8)[c], (4, 6, 8, 12)[c]
            fs = [(j * 13 + i, j * 13 + i + 1, j * 13 + i + 14, j * 13 + i + 13) for j in (2 * r, 2 * r + 1) for i in range(a, e)]
            patch(b, slot[m], vs, fs, grain=Y if (r + c) % 2 else X, edge=0.25)
            if m == "S":                                                   # paint is drawn from one side only: a lining for the moment when the quilt is lifted
                q = [vs[j * 13 + i] - Z * 0.006 for i, j in ((a, 2 * r), (e, 2 * r), (e, 2 * r + 2), (a, 2 * r + 2))]
                b.poly("cloth_teal", q, [(3, 2, 1, 0)], Y)
    lip = [(-0.115, 0.010), (-0.020, 0.024), (0.052, 0.012), (0.078, None)]     # the sheet is turned over the upper edge and closes it down to the mattress
    ws = []
    for dy, up in lip:
        for i in range(13):
            q = P(i, rows, 0.012)
            z = q.z - (0.010 if i % 2 else 0.0)
            ws.append(Vector((q.x + math.copysign(0.004, q.x) * (i in (0, 1, 11, 12)), q.y + dy + 0.006 * math.sin(q.x * 11), z + up if up is not None else min(z, top + 0.004))))
    b.poly("cloth_cream", ws, [(j * 13 + i, j * 13 + i + 1, j * 13 + i + 14, j * 13 + i + 13) for j in range(3) for i in range(12)], X, edge=0.2)


def home_yours():
    H = Home("home_yours", "a", curtain="cloth_teal", tie="cloth_cream", timber="wood", frame="wood", curtains={1: "tied", 2: "short", 3: "short", 4: "tied"})
    over_the_sill(H, "cloth_teal")
    k = H.k

    # the table with the island, right where one looks when the door opens
    tx, ty = -0.12, 0.16
    with k.at(M=H.floor(tx, ty)):
        rug(k, 2.75, mats=("cloth_teal", "cloth_cream", "cloth_teal"), bands=(1.0, 0.90, 0.80), sides=28)
        island_table(k)
    for i in range(4):
        H.solid((1.62, 0.67, 0.74), (tx, ty, 0), math.pi / 4 * i)
    H.spot("relief", (tx, ty, H.F + 0.70), 180, 0.80, 180)

    # a wall for what will be kept
    keep_shelf(H, -0.075)
    picture_wall(H, -0.78)

    # the bed, its foot toward the front window
    B = H.floor(2.285, 1.120)
    pillow_, blanket = Kit(), Kit()
    for c in (k, pillow_, blanket):
        c.M = B
    place = bed(k, 0.98, 1.95, 0.50, "wood", "cloth_teal", "cloth_cream", "cloth_cream", cushion=pillow_, cover=0)
    quilt(blanket)
    for c in (k, pillow_, blanket):
        c.M = Matrix.Identity(4)
    H.kids["bed_blanket"] = (blanket, B @ Vector((0, -1.95 / 2 + 0.05, 0.525)), None)
    H.kids["bed_pillow"] = (pillow_, B @ place["pillow"], None)
    H.spot("bed_lie", B @ Vector((0, 0.13, 0.50)), facing=(0, -1))
    H.solid((1.0, 2.02, 0.55), (2.30, 1.13, 0))

    barometer(H, -0.42, 1.50)

    # beside the door: pegs with room for a scarf, slippers for two
    with k.at(M=H.wall("front", x=0.11, z=1.52)):
        out = pegs(k)
        with k.at((out[-1], -0.080, 0.0)):                                  # the key of the house hangs there for whoever comes
            for q in (-1, 1):
                k.bar("cloth_teal", [(0, 0, 0.016), (q * 0.014, 0, -0.045), (q * 0.004, 0, -0.118)], 0.010, 0.002, up=FRONT, caps=False)
            k.ring("metal_brass", 0.024, 0.0055, (0, 0, -0.138), UPRIGHT, 11, 5)
            k.bar("metal_brass", [(0, 0, -0.160), (0, 0, -0.246)], 0.010, 0.008, up=FRONT)
            for z, w_ in ((-0.214, 0.018), (-0.234, 0.026)):
                k.box("metal_brass", (w_, 0.006, 0.012), (w_ / 2 + 0.003, 0, z), bev=0.002)
    with k.at(M=H.floor(-0.12, -2.07, math.pi)):
        rug(k, 0.86, 0.36, ("cloth_cream", "cloth_teal"), "rect", 0.008, False, bands=(1.0, 0.88))
        for x, turn, dot, s in ((-0.285, 0.05, "paint_teal", 1.0), (-0.170, -0.04, "paint_teal", 1.0), (0.105, 0.16, "paint_coral", 0.92), (0.225, -0.10, "paint_coral", 0.92)):
            with k.at((x, 0.0, 0.010), (0, 0, turn)):
                slipper(k, "cloth_cream", dot=dot, s=s, left=turn > 0)

    # a seat in the sun, and a low bookcase with more room than books
    with k.at(M=H.wall("left", y=-0.04, d=0.01)):
        window_seat(k)
    H.solid((1.40, 0.42, 0.50), (0, -0.21, 0), M=H.wall("left", y=-0.04))
    B = H.wall("back", x=-1.86, d=0.01)
    with k.at(M=B):
        shelf(k, 1.02, 0.70, 0.29, (0.07, 0.37), crown=False)
        k.box("wood", (1.10, 0.33, 0.035), (0, -0.160, 0.7175), (0, -0.004, 0), 0.011, ("+y",), jit=0.002, grain=X)
        books(k, -0.46, -0.24, 0.37, 0.27, ("cloth_teal", "paint_coral", "wood_dark"), lean=0.5, seed=4, bands=None)
        books(k, 0.14, 0.30, 0.07, 0.27, ("cloth_cream", "cloth_teal", "wood_dark"), lean=0.0, seed=9, bands=None)
        jar = (0.27, -0.16, 0.735)
        k.lathe("paint_teal", [(0.052, 0), (0.074, 0.030), (0.078, 0.085), (0.056, 0.125), (0.060, 0.140), (0.052, 0.138), (0.048, 0.120)], 11, jar, edge=[0, 0, 0, 0, 0.9, 0])
        disc(k, "wood_dark", 0.052, (jar[0], jar[1], jar[2] + 0.122), 9, (0, 0, 0))
        seashell(k, 0.036, (0.15, -0.20, 0.740), 0.6, 0.35)
        seashell(k, 0.028, (0.265, -0.165, 0.868), -0.5, 0.9, "paint_coral")
        lamp = candle(k, (-0.33, -0.17, 0.735))
    H.lamp(lamp)
    H.solid((1.12, 0.34, 0.74), (0, -0.17, 0), M=B)

    # a trunk that has not been unpacked, a fresh flower that somebody put on the sill
    with k.at(M=H.floor(2.42, -0.13, -math.pi / 2 + 0.05)):
        trunk(k)
    H.solid((0.50, 0.84, 0.44), (2.44, -0.13, 0), 0.05)
    w1 = H.windows[0][1]
    with k.at(M=w1):
        jug(k, "paper", 0.72, (0.40, -0.13, -0.008), 2.6)
        flower(k, (0.400, -0.130, 0.13), 0.185, "paint_coral", "metal_brass", lean=(-0.05, -0.02), r=0.034)
    c = hanging_lamp(k, H.wall("back", x=1.02, d=0.62).to_translation() + Z * 2.27, 0.20, metal="metal_brass", cord="wood_dark", r=0.17)
    H.lamp(c)
    H.done(views=[("door", (-1.38, -2.0, 1.95), (0.3, 1.4, 1.0), 18), ("shelf", (-0.075, 0.75, 1.75), (-0.075, 2.3, 1.55), 26), ("keep_a", (-0.60, 1.52, 1.66), (-0.60, 2.2, 1.56), 34), ("keep_b", (0.42, 1.52, 1.66), (0.42, 2.2, 1.56), 34),
                  ("table", (-1.3, -1.1, 2.1), (-0.12, 0.16, 0.95), 26), ("frames", (0.9, -0.78, 1.85), (2.8, -0.78, 1.8), 20), ("bed", (0.7, -0.4, 2.0), (2.3, 1.2, 0.8), 24), ("barometer", (-0.42, -1.55, 1.84), (-0.42, -2.3, 1.84), 50), ("hall", (-0.1, -0.75, 1.85), (-0.1, -2.3, 1.35), 22), ("sill", (1.45, -1.25, 1.75), (1.45, -2.4, 1.45), 28), ("mat", (-0.12, -1.30, 1.45), (-0.12, -2.05, 0.35), 30), ("seat", (-1.0, -0.6, 1.9), (-2.7, 0.6, 0.8), 22)])


# ------------------------------------------------------------------ home_juno: the piano with eight keys
def piano(H, M, W=1.15, kw=0.115, kl=0.20, top=0.66):
    """Small coral piano against a wall. M: frame on the floor, middle of its back, -Y toward the player."""
    k, n = H.k, 8
    back, yk = -0.355, -0.355                                               # front of the upper case, back edge of the keys
    front = yk - kl
    with k.at(M=M):
        k.box("paint_coral", (W, 0.24, 0.60), (0, -0.13, 0.03), bev=0.014, skip=("+y", "+z"), base=True, grain=X)
        k.box("wood_dark", (W + 0.03, 0.28, 0.05), (0, -0.14, 0.0), bev=0.010, skip=("+y", "-z"), base=True)
        k.box("paint_coral", (W, 0.33, 0.44), (0, -0.175, 0.62), bev=0.016, skip=("+y", "-z"), base=True, grain=X)
        k.box("wood", (W + 0.07, 0.40, 0.034), (0, -0.19, 1.077), (0.0, 0.004, 0), 0.013, ("+y",), jit=0.003, grain=X)
        k.box("wood", (W + 0.02, 0.27, 0.055), (0, front + 0.110, 0.5975), bev=0.014, jit=0.002, grain=X)            # the key bed
        k.box("wood_dark", (n * kw + 0.008, kl + 0.01, 0.008), (0, yk - kl / 2, 0.629), bev=0.0, skip=("-z",), worn=0)
        for x in (-1, 1):
            k.box("paint_coral", (0.105, kl + 0.045, 0.092), (x * (n * kw / 2 + 0.058), yk - kl / 2 - 0.004, 0.670), bev=0.018, jit=0.002, grain=Y)
            turned(k, "wood", (x * (W / 2 - 0.055), front + 0.030, 0.0), (x * (W / 2 - 0.055), front + 0.030, 0.575), 0.030, 7, foot=0.62)
            k.ball("metal_brass", (0.014, 0.014, 0.012), (x * (n * kw / 2 + 0.058), front + 0.020, 0.722), sides=6, rings=3)
        k.box("cloth_indigo", (n * kw, 0.012, 0.030), (0, yk + 0.004, 0.672), bev=0.0, skip=("+y",), worn=0)
        for i in (1, 2, 4, 5, 6):                                          # black keys, fixed, only for the look
            k.hexa("eye_dark", [(x * (0.027 if z else 0.030) - n * kw / 2 + i * kw, y + (0.010 if z and y < yk - 0.05 else 0), 0.6605 + z * 0.020) for z in (0, 1) for y in (yk - 0.118, yk - 0.001) for x in (-1, 1)], 0.004, ("-z", "+y"), Y, worn=0.5)
        # a panel with the wind curl, two candle arms, two pedals
        k.wplate("wood", -W / 2 + 0.07, W / 2 - 0.07, 0.755, 1.025, 0.012, 0.008, y=-0.338, jit=0.002)
        k.wplate("cloth_indigo", -W / 2 + 0.10, W / 2 - 0.10, 0.782, 0.998, 0.004, 0.002, y=-0.350, sides=False)
        for x in (-1, 1):
            ribbon(k, "metal_brass", [(x * 0.02, 0.835)] + [(x * a, b) for a, b in curl_line(0.215, 0.890, 0.088, 1.5, 15, math.pi * 1.12, -1)], 0.0135, -0.3560)
            ribbon(k, "metal_brass", [(x * (0.12 + 0.05 * i), 0.822 + 0.012 * math.sin(i * 1.3)) for i in range(7)], 0.0075, -0.3560)
            k.bar("metal_brass", [(x * 0.07, -0.250, 0.055), (x * 0.07, -0.330, 0.050), (x * 0.075, -0.385, 0.032)], 0.040, 0.012, caps=True)
        disc(k, "metal_brass", 0.018, (0, -0.3562, 0.845), 9)
    for i in range(n):
        x = (i + 0.5) * kw - n * kw / 2
        key = H.part(f"key_{i + 1}", M @ Vector((x, yk, top - 0.012)))
        with key.at(M=M):
            g = 0.0018
            key.hexa("paper", [(x + sx * (kw / 2 - g), y, z) for z in (top - 0.024, top) for y in (front, yk) for sx in (-1, 1)], 0.0045, ("-z",), Y, rnd=0.5 + 0.12 * (i % 3), worn=0.6)
    H.spot("piano", M @ Vector((0, front, top)), facing=M.to_3x3() @ FRONT)
    H.solid((W + 0.04, 0.40, 1.08), (0, -0.20, 0), M=M)
    H.solid((W + 0.02, 0.24, 0.20), (0, front + 0.11, 0.52), M=M)
    return M @ Matrix.Translation((0, -0.19, 1.094))


def metronome(H, M):
    """Wooden pyramid with an open face. The needle swings about its lower end."""
    k, h = H.k, 0.30
    with k.at(M=M):
        k.box("wood_dark", (0.170, 0.150, 0.022), (0, 0, 0), bev=0.006, skip=("-z",), base=True)
        w = lambda z: lerp(0.070, 0.028, z / 0.262)
        k.hexa("wood", [(x * w(z), y * w(z) * 0.86, 0.022 + z) for z in (0, 0.262) for y in (-1, 1) for x in (-1, 1)], 0.007, ("-z",), Z)
        k.box("wood_dark", (0.064, 0.056, 0.014), (0, 0, 0.283), bev=0.005, base=True)
        k.ball("metal_brass", (0.008, 0.008, 0.007), (0, 0, 0.300), sides=6, rings=4)
        F = lambda x, z, d=0.0015: (x, -w(z) * 0.86 - d, 0.022 + z)
        k.poly("paper", [F(-0.040, 0.030), F(0.040, 0.030), F(0.022, 0.240), F(-0.022, 0.240)], [(0, 1, 2, 3)], Z)
        for j in range(6):
            z = 0.095 + j * 0.026
            a = 0.012 if j % 2 else 0.018
            k.poly("cloth_indigo", [F(-a, z, 0.0022), F(a, z, 0.0022), F(a, z + 0.004, 0.0022), F(-a, z + 0.004, 0.0022)], [(0, 1, 2, 3)], X)
        k.lathe("metal_brass", [(0.010, 0), (0.010, 0.006), (0, 0.009)], 8, (0, -w(0.045) * 0.86 - 0.001, 0.067), UPRIGHT)
    P = M @ Vector((0, -0.066, 0.067))
    needle = H.part("metronome_needle", P)
    with needle.at(M=M @ Matrix.Translation((0, -0.066, 0.067))):
        needle.bar("metal_brass", [(0, 0, -0.012), (0, 0.004, 0.205)], 0.0055, 0.003, up=Y)
        needle.hexa("paint_coral", [(x * (0.013 if z else 0.017), y * 0.006 + 0.003, 0.118 + 0.026 * z) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.003, (), Z)
    H.spot("metronome", M @ Vector((0, -0.075, 0.15)), facing=M.to_3x3() @ FRONT)


# ------------------------------------------------------------------ home_juno: the gramophone
def gramophone(H, M, w=0.66, d=0.46, h=0.66):
    """Cabinet full of records, the box on top of it and a horn like a big flower. M: frame on the floor, middle of the cabinet, -Y toward the listener."""
    k = H.k
    with k.at(M=M):
        for x in (-1, 1):
            k.box("wood", (0.036, d, h - 0.03), (x * (w / 2 - 0.018), 0, 0.0), bev=0.010, skip=("-z", "+z"), base=True, grain=Z)
        k.box("wood", (w + 0.05, d + 0.04, 0.036), (0, 0, h - 0.018), (0, 0.004, 0), 0.013, jit=0.003, grain=X)
        k.box("wood", (w - 0.07, d - 0.02, 0.030), (0, 0.01, 0.085), bev=0.006, skip=("-x", "+x", "-z"), grain=X)
        k.box("wood_dark", (w - 0.07, 0.030, 0.07), (0, -d / 2 + 0.035, 0.035), bev=0.006, skip=("-x", "+x", "-z"), grain=X)
        k.poly("wood_dark", [(-w / 2 + 0.03, d / 2 - 0.02, 0.09), (w / 2 - 0.03, d / 2 - 0.02, 0.09), (w / 2 - 0.03, d / 2 - 0.02, h - 0.03), (-w / 2 + 0.03, d / 2 - 0.02, h - 0.03)], [(0, 1, 2, 3)], X)
        for x in (-1, 1):
            k.poly("wood", [(x * (w / 2 - 0.036), -d / 2 + 0.01, 0.09), (x * (w / 2 - 0.036), d / 2 - 0.02, 0.09), (x * (w / 2 - 0.036), d / 2 - 0.02, h - 0.03), (x * (w / 2 - 0.036), -d / 2 + 0.01, h - 0.03)], [(3, 2, 1, 0) if x < 0 else (0, 1, 2, 3)], Z)
        x, i, mats = -w / 2 + 0.050, 0, ("cloth_coral", "paper", "cloth_indigo", "wood_dark", "paint_coral", "cloth_cream", "cloth_indigo")
        while x < w / 2 - 0.13:                                            # sleeves, one of them pulled out a little
            t, lean, out = rr(0.009, 0.017), rr(0.02, 0.10), (-0.075 if i == 6 else rr(-0.012, 0.012))
            s = rr(0.300, 0.325)
            k.hexa(mats[i % 7], [(x + (zz * s) * lean + sx * t, -d / 2 + 0.055 + out + yy * s, 0.101 + zz * s) for zz in (0, 1) for yy in (0, 1) for sx in (0, 1)], 0.0, ("-z", "+y"), Z, worn=0.4)
            x, i = x + t + rr(0.012, 0.030), i + 1
    top = h
    B = M @ Matrix.Translation((0, 0.015, top))
    bw, bd, bh = 0.50, 0.40, 0.15
    C, rr_, zr = Vector((0.015, -0.030, bh + 0.022)), 0.140, bh + 0.022
    with k.at(M=B):
        k.box("wood_dark", (bw + 0.03, bd + 0.03, 0.026), bev=0.008, skip=("-z",), base=True)
        k.box("wood", (bw, bd, bh - 0.02), (0, 0, 0.02), bev=0.014, skip=("-z",), base=True, jit=0.002, grain=X)
        k.wplate("paint_coral", -bw / 2 + 0.05, bw / 2 - 0.05, 0.045, bh - 0.030, 0.006, 0.004, y=-bd / 2 + 0.001)
        for x in (-1, 1):
            ribbon(k, "metal_brass", [(x * a, b) for a, b in curl_line(0.080, 0.080, 0.024, 1.4, 10, math.pi * 1.1, -1)], 0.006, -bd / 2 - 0.0062)
        k.lathe("metal_brass", [(rr_ + 0.010, bh), (rr_ + 0.010, bh + 0.013), (rr_ + 0.004, bh + 0.016)], 20, (C.x, C.y, 0), edge=[0, 0.8])
        disc(k, "cloth_indigo", rr_ + 0.005, (C.x, C.y, bh + 0.0160), 20, (0, 0, 0))
        k.lathe("metal_brass", [(0.0045, bh), (0.0045, zr + 0.012), (0, zr + 0.015)], 6, (C.x, C.y, 0))
        P = Vector((0.205, 0.140, 0))                                       # the post of the arm
        k.lathe("metal_brass", [(0.022, bh), (0.020, bh + 0.008), (0.010, bh + 0.014), (0.009, bh + 0.036)], 9, P, edge=[0.5, 0, 0])
        rest = Vector((0.212, -0.055, 0))
        k.lathe("wood_dark", [(0.012, bh), (0.007, bh + 0.010), (0.007, bh + 0.028)], 7, rest)
        S = Vector((-0.150, 0.110, 0))                                      # the seat of the horn
        k.lathe("metal_brass", [(0.040, bh - 0.002), (0.038, bh + 0.010), (0.026, bh + 0.016)], 10, S, edge=[0, 0.7])
        k.lathe("metal_brass", [(0.013, 0.0), (0.013, 0.012), (0.0, 0.012)], 7, (bw / 2 - 0.002, -0.02, 0.085), (0, math.pi / 2, 0))
    rec = H.part("gramophone_record", B @ C)
    with rec.at(M=B @ Matrix.Translation(C)):
        rec.lathe("eye_dark", [(rr_ - 0.004, -0.0048), (rr_, -0.0024), (rr_ - 0.003, 0.0), (0.052, -0.0008), (0.050, 0.0004)], 22, edge=0)
        disc(rec, "paint_coral", 0.050, (0, 0, 0.0005), 14, (0, 0, 0))
        disc(rec, "eye_dark", rr_ - 0.004, (0, 0, -0.0048), 22, (math.pi, 0, 0))
        disc(rec, "cloth_cream", 0.0105, (0.030, 0, 0.0012), 7, (0, 0, 0))
        rec.poly("cloth_cream", [(-0.012, -0.012, 0.0011), (-0.044, -0.008, 0.0011), (-0.044, 0.008, 0.0011), (-0.012, 0.012, 0.0011)], [(3, 2, 1, 0)], X)
        for r0, a0, a1 in ((0.118, 0.3, 1.25), (0.092, 3.3, 4.3)):         # two shiny grooves that turn with it
            rec.poly("cloth_indigo", [pol(q, lerp(a0, a1, i / 5), 0.0006) for q in (r0, r0 + 0.0022) for i in range(6)], [(i, 6 + i, 7 + i, i + 1) for i in range(5)], X)
    arm = H.part("gramophone_arm", B @ (P + Z * (bh + 0.036)))
    La = 0.205
    with arm.at(M=B @ Matrix.Translation(P + Z * (bh + 0.036))):
        arm.ball("metal_brass", (0.013, 0.013, 0.011), (0, 0, 0.004), sides=8, rings=5)
        arm.tube("metal_brass", [(0, 0.030, 0.004), (0, 0.0, 0.007), (0.004, -0.090, 0.012), (0.0, -0.165, 0.006), (0, -La + 0.012, 0.0)], [0.0085, 0.0065, 0.0058, 0.0058, 0.0062], 6)
        arm.ball("metal_brass", (0.012, 0.014, 0.012), (0, 0.034, 0.004), sides=6, rings=4)
        arm.lathe("wood_dark", [(0, -0.012), (0.017, -0.010), (0.019, 0.004), (0.010, 0.012), (0, 0.013)], 9, (0, -La + 0.004, 0.0), edge=[0, 0, 0.6, 0])
        arm.bar("metal_brass", [(0, -La, -0.006), (0, -La - 0.002, -0.0125)], 0.0025, up=X)
    dist = (P - C.to_3d()).to_2d().length                                    # angles for the game, from the pose of rest (straight toward the listener)
    away = math.degrees(math.atan2(P.x - C.x, P.y - C.y))
    ang = lambda rho: away - math.degrees(math.acos((dist * dist + La * La - rho * rho) / (2 * dist * La)))
    print(f"  ARM clockwise from above: rim {ang(rr_ - 0.008):.1f} deg, inner end {ang(0.056):.1f} deg")
    crank = H.part("gramophone_crank", B @ Vector((bw / 2 + 0.010, -0.02, 0.085)))
    with crank.at(M=B @ Matrix.Translation((bw / 2 + 0.010, -0.02, 0.085))):
        crank.tube("metal_brass", [(-0.004, 0, 0), (0.030, 0, 0), (0.036, -0.008, -0.005), (0.038, -0.048, -0.031), (0.046, -0.055, -0.036), (0.054, -0.055, -0.036)], 0.0055, 6, up=Z)
        crank.lathe("wood_dark", [(0.0, 0.0), (0.009, 0.003), (0.012, 0.024), (0.009, 0.046), (0, 0.050)], 8, (0.052, -0.055, -0.036), (0, math.pi / 2, 0))
    axis = B.to_3x3() @ X
    print(f"  CRANK axis Blender ({axis.x:.3f}, {axis.y:.3f}, 0) = Unity ({-axis.x:.3f}, 0, {-axis.y:.3f})")
    H.spot("gramophone_crank", B @ Vector((bw / 2 + 0.010 + 0.077, -0.02 - 0.055, 0.085 - 0.036)), facing=axis)     # middle of the grip at rest, looking out along the shaft
    horn(H, B, S, bh)
    H.spot("gramophone", B @ C, facing=M.to_3x3() @ FRONT)
    H.solid((w + 0.04, d + 0.03, h + bh), (0, 0, 0), M=M)
    return B


def horn(H, B, S, bh):
    """Brass flower with eight petals. It sits on the back of the box, rises and looks at the listener."""
    seat = B @ (S + Z * (bh + 0.012))
    g = H.part("gramophone_horn", seat)
    pts = [Vector(p) for p in ((0, 0, 0), (0, 0.004, 0.060), (0, 0.018, 0.125), (0.004, 0.022, 0.200), (0.010, 0.002, 0.275), (0.018, -0.042, 0.335), (0.026, -0.098, 0.378), (0.034, -0.158, 0.410), (0.040, -0.200, 0.428), (0.043, -0.222, 0.438))]
    rad = (0.024, 0.021, 0.024, 0.031, 0.044, 0.066, 0.100, 0.150, 0.208, 0.262)
    sides = 24
    rings = []
    for i, (p, r) in enumerate(zip(pts, rad)):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        s = X - t * t.x
        s.normalize()
        u = s.cross(t)
        q = smooth(5.5, 9.0, i)
        ring = []
        for j in range(sides):
            a = TAU * (j + 0.5) / sides
            petal = abs(math.cos(4 * a))                                    # 1 in the middle of a petal, 0 between two
            rr2 = r * (1 + q * (0.20 * petal - 0.15))
            ring.append(p + s * math.cos(a) * rr2 + u * math.sin(a) * rr2 - t * q * q * (0.050 * petal - 0.030 + 0.020 * q))
        rings.append(ring)
    m, vs = len(rings), [v for r in rings for v in r]
    quad = lambda i, j: (i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j)
    with g.at(M=B @ Matrix.Translation(S + Z * (bh + 0.012))):
        a = Vector(vs[quad(0, 0)[1]]) - Vector(vs[quad(0, 0)[0]])
        n = a.cross(Vector(vs[quad(0, 0)[3]]) - Vector(vs[quad(0, 0)[0]]))
        out = n.dot(Vector(vs[0]) - pts[0]) > 0
        # eight sides are enough for the pipe, the flower gets all of them
        o = lambda f: f if out else f[::-1]
        thin = [(i * sides + j, i * sides + (j + 3) % sides, (i + 1) * sides + (j + 3) % sides, (i + 1) * sides + j) for i in range(4) for j in range(0, sides, 3)]
        join = [(4 * sides + j, 4 * sides + (j + 3) % sides, 5 * sides + (j + 3) % sides, 5 * sides + (j + 2) % sides, 5 * sides + (j + 1) % sides, 5 * sides + j) for j in range(0, sides, 3)]
        patch(g, "metal_brass", vs, [o(f) for f in thin + join + [quad(i, j) for i in range(5, m - 1) for j in range(sides)]], grain=Z, rnd=0.6, edge=[0.0] * (len(thin) + len(join) + (m - 7) * sides) + [0.7] * sides)
        ahead = [(pts[min(i + 1, m - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(m)]
        inner = [v + ((pts[i // sides] - v).normalized() + ahead[i // sides] * (0.4 + 1.6 * smooth(5, 8, i // sides))).normalized() * 0.0045 for i, v in enumerate(vs)]
        patch(g, "metal_brass", inner, [o(quad(i, j))[::-1] for i in range(5, m - 1) for j in range(sides)], grain=Z, rnd=0.5, edge=[0.0] * ((m - 7) * sides) + [0.35] * sides + [0.9] * sides)
        for j in range(8):                                                  # a coral star in the throat
            c = 3 * j
            mid = lambda i, f: (inner[i * sides + (c - 1) % sides].lerp(inner[i * sides + c], f)) + (pts[i] - inner[i * sides + c]).normalized() * 0.002
            g.poly("cloth_coral", [mid(5, 0.02), mid(5, 0.98), mid(6, 0.16), mid(6, 0.84), mid(7, 0.32), mid(7, 0.68), mid(8, 0.5)], [o((0, 1, 3, 2))[::-1], o((2, 3, 5, 4))[::-1], o((4, 5, 6))[::-1]], Z, rnd=0.6)
        g.lathe("metal_brass", [(0.030, 0.0), (0.031, 0.010), (0.024, 0.014)], 8, edge=[0, 0.7])
        disc(g, "eye_dark", 0.064, tuple(pts[5]), 12, (pts[6] - pts[4]).to_track_quat("Z", "Y").to_euler())
    look = (pts[-1] - pts[-3]).normalized()
    mouth = B @ (S + Z * (bh + 0.012) + pts[-1])
    H.spot("gramophone_horn", mouth, facing=(B.to_3x3() @ look))


# ------------------------------------------------------------------ home_juno: what hangs on the walls
def lute(H, M):
    """Round-bellied lute hanging from a nail. M: wall frame at the nail."""
    k = H.k
    with k.at(M=M):
        k.lathe("metal_brass", [(0.006, 0.0), (0.005, 0.040), (0.011, 0.042), (0, 0.050)], 7, rot=UPRIGHT)
    g = H.part("lute", M @ Vector((0, -0.030, 0)))
    zc, rx, rz = -0.640, 0.165, 0.205                                       # middle of the belly, half width, half height
    def rim(a):
        x, z = math.cos(a), math.sin(a)
        return x * rx * (1 - 0.34 * max(0.0, z) ** 1.5), z * rz * (1.32 if z > 0 else 0.92)
    n, face = 16, -0.150
    out = [rim(TAU * i / n) for i in range(n)]
    with g.at(M=M):
        g.poly("wood", [(x, face, zc + z) for x, z in out], [tuple(range(n))], Z, rnd=0.85)
        rings = [(1.0, 0.0), (0.93, 0.055), (0.70, 0.105), (0.36, 0.130), (0.0, 0.136)]
        for i in range(n):                                                  # staves of two woods
            (x0, z0), (x1, z1) = out[i], out[(i + 1) % n]
            vs = [(x * s, face + dd, zc + z * s) for s, dd in rings[:-1] for x, z in ((x0, z0), (x1, z1))] + [(0, face + rings[-1][1], zc)]
            g.poly("wood" if i % 2 else "wood_dark", vs, [(2 * j + 1, 2 * j, 2 * j + 2, 2 * j + 3) for j in range(3)] + [(7, 6, 8)], Z)
        edge = [Vector((x, face - 0.002, zc + z)) for x, z in out]
        for i in range(n):
            p, q = edge[i], edge[(i + 1) % n]
            m = Vector((0, face - 0.002, zc))
            g.poly("wood_dark", [p, q, q.lerp(m, 0.055), p.lerp(m, 0.055)], [(0, 1, 2, 3)], q - p)
        disc(g, "eye_dark", 0.036, (0, face - 0.0015, zc + 0.045), 12)
        g.lathe("metal_brass", [(0.045, 0), (0.044, 0.003), (0.036, 0.003)], 12, (0, face, zc + 0.045), UPRIGHT)
        for i in range(6):
            a = TAU * i / 6
            ribbon(g, "metal_brass", [(math.cos(a) * 0.036, zc + 0.045 + math.sin(a) * 0.036), (math.cos(a + 2.2) * 0.036, zc + 0.045 + math.sin(a + 2.2) * 0.036)], 0.0035, face - 0.0022)
        g.box("wood_dark", (0.105, 0.012, 0.014), (0, face - 0.006, zc - 0.105), bev=0.003, skip=("+y",))
        g.hexa("wood_dark", [(x * (0.024 if z else 0.030), face + y, lerp(-0.425, -0.135, z)) for z in (0, 1) for y in (-0.010, 0.022) for x in (-1, 1)], 0.005, (), Z)
        for j in range(5):
            z = -0.390 + j * 0.045
            g.poly("metal_brass", [(x, face - 0.0108, z + q) for x, q in ((-0.026, -0.0015), (0.026, -0.0015), (0.026, 0.0015), (-0.026, 0.0015))], [(0, 1, 2, 3)], X)
        g.hexa("wood", [(x * (0.021 if z else 0.026), face + 0.004 + y + 0.060 * z, lerp(-0.140, -0.040, z)) for z in (0, 1) for y in (-0.012, 0.016) for x in (-1, 1)], 0.005, (), Z)
        for j in range(3):
            for s in (-1, 1):
                z, y = -0.120 + 0.028 * j, face + 0.018 + 0.017 * j
                g.bar("wood_dark", [(s * 0.020, y, z), (s * 0.050, y, z + 0.004)], 0.008, up=Y)
        for j in range(5):
            x = (j - 2) / 2
            g.bar("metal_brass", [(x * 0.036, face - 0.014, zc - 0.103), (x * 0.018, face - 0.013, -0.140)], 0.0020, up=FRONT, caps=False)
        for s in (-1, 1):                                                   # a coral ribbon holds it
            g.bar("cloth_coral", [(s * 0.016, face + 0.045, -0.060), (s * 0.012, -0.050, -0.012), (0, -0.030, 0.007)], 0.016, 0.003, up=FRONT)
        g.sweep("cloth_coral", [(0.014, face + 0.040, -0.075), (0.030, face + 0.030, -0.140), (0.036, face + 0.032, -0.230)], [(-0.012, -0.0015), (0.012, -0.0015), (0.012, 0.0015), (-0.012, 0.0015)], FRONT, [0.7, 1.0, 1.3], chamfers=False, sway=lambda t: 0.25 * t)
    H.spot("lute", M @ Vector((0, face - 0.014, zc + 0.06)), facing=M.to_3x3() @ FRONT)


def frame_drum(k, r, at, side="wood", paint="cloth_indigo", sign="curl", turn=0.0, depth=0.055):
    """Flat hand drum on a wall frame, with something painted on its skin."""
    n = 14 if r > 0.14 else 12
    with k.at(at, (0, turn, 0)):
        k.lathe(side, [(r, 0.0), (r, depth - 0.012), (r - 0.010, depth)], n, rot=UPRIGHT, edge=[0, 0.9])
        disc(k, "paper", r - 0.009, (0, -depth + 0.001, 0), n)
        y = -depth - 0.0012
        if sign == "curl":
            ribbon(k, paint, curl_line(0, 0, r * 0.62, 1.7, 15, 0.8), r * 0.085, y)
        elif sign == "sun":
            disc(k, paint, r * 0.30, (0, y, 0), 10)
            for i in range(9):
                a = TAU * i / 9
                flat(k, paint, [(math.cos(a - 0.16) * r * 0.42, math.sin(a - 0.16) * r * 0.42), (math.cos(a) * r * 0.74, math.sin(a) * r * 0.74), (math.cos(a + 0.16) * r * 0.42, math.sin(a + 0.16) * r * 0.42)], y)
        elif sign == "wave":
            for j in range(3):
                ribbon(k, paint, [(lerp(-0.66, 0.66, i / 8) * r * (1 - 0.18 * abs(j - 1)), (j - 1) * r * 0.36 + math.sin(i * 1.57) * r * 0.10) for i in range(9)], r * 0.075, y)
        else:
            for i in range(7):
                a = TAU * i / 7
                disc(k, paint, r * 0.10, (math.cos(a) * r * 0.62, y, math.sin(a) * r * 0.62), 6)
            disc(k, paint, r * 0.20, (0, y, 0), 8)
        for i in range(0, n, 2):                                            # pegs that hold the skin
            a = TAU * (i + 0.5) / n
            k.bar("metal_brass", [(math.cos(a) * (r + 0.002), -depth * 0.80, math.sin(a) * (r + 0.002)), (math.cos(a) * (r + 0.002), -depth * 0.30, math.sin(a) * (r + 0.002))], 0.010, 0.008, up=Vector((math.cos(a), 0, math.sin(a))), caps=False)


def flutes(k, w=0.62):
    """Flutes in a rack, from the long one with the deep voice to the short one."""
    for z in (0.0, -0.30):
        k.box("wood_dark", (w, 0.045, 0.035), (0, -0.0225, z), (0, 0.01 if z else -0.008, 0), 0.008, ("+y",), jit=0.002, grain=X)
    mats = ("wood", "metal_brass", "paper", "paint_coral", "wood", "cloth_indigo", "metal_brass")
    for i, m in enumerate(mats):
        x, L, r = lerp(-w / 2 + 0.055, w / 2 - 0.055, i / 6), lerp(0.66, 0.36, i / 6) + rr(-0.012, 0.012), lerp(0.017, 0.011, i / 6)
        with k.at((x, -0.045 - r, 0.075), (0, rr(-0.02, 0.02), 0)):
            k.lathe(m, [(r * 0.75, -L), (r, -L + 0.006), (r, -0.02), (r * 1.25, -0.018), (r * 1.25, 0.0), (r * 0.6, 0.002)], 7, edge=[0.5, 0, 0, 0.5, 0.5])
            k.lathe("eye_dark", [(r * 0.6, 0.0022), (0, 0.0022)], 7)
            for j in range(4):
                disc(k, "eye_dark", r * 0.40, (0, -r - 0.0006, -0.10 - (L - 0.16) * j / 4), 5)


def cello(k):
    """Big string instrument for the corner, standing on its spike, belly toward -Y."""
    half = [(0.000, 0.100), (0.110, 0.108), (0.190, 0.155), (0.215, 0.235), (0.190, 0.320), (0.142, 0.385), (0.128, 0.440), (0.140, 0.500), (0.166, 0.560), (0.160, 0.640), (0.105, 0.705), (0.035, 0.735)]
    out = half + [(-x, z) for x, z in half[1:]][::-1]
    n = len(out)
    y0, y1 = -0.065, 0.055
    dome = [(x * 0.80, z * 0.80 + 0.420 * 0.20) for x, z in out]
    k.poly("wood", [(x, y0, z) for x, z in out] + [(x, y0 - 0.014, z) for x, z in dome], [tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], Z, rnd=0.35, edge=[0] + [0.7] * n)
    k.poly("wood_dark", [(x * 0.975, y, 0.42 + (z - 0.42) * 0.985) for y in (y0, y1) for x, z in out], [((i + 1) % n, i, n + i, n + (i + 1) % n) for i in range(n)] + [tuple(range(n, 2 * n))[::-1]], Y)
    for s in (-1, 1):                                                       # sound holes
        ribbon(k, "eye_dark", [(s * a, b) for a, b in ((0.092, 0.345), (0.100, 0.330), (0.108, 0.342), (0.088, 0.420), (0.072, 0.495), (0.080, 0.508), (0.088, 0.494))], 0.0085, y0 - 0.0150)
        k.tube("wood_dark", [(s * 0.052, -0.004, 1.250), (s * 0.018, 0.006, 1.246)], [0.014, 0.007], 5)
        k.tube("wood_dark", [(s * 0.052, 0.008, 1.200), (s * 0.018, 0.006, 1.204)], [0.014, 0.007], 5)
    k.hexa("wood_dark", [(x * (0.017 if z else 0.026), y0 - (0.060 if y < 0 else 0.020) + 0.045 * z, lerp(0.500, 1.180, z)) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.005, (), Z)
    k.hexa("wood", [(x * 0.020, y * 0.022 - 0.050 + 0.030 * z, lerp(0.700, 1.190, z)) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.006, (), Z)
    k.hexa("wood", [(x * 0.018, y * 0.018 - 0.018 + 0.022 * z, lerp(1.180, 1.290, z)) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.005, ("+z",), Z)
    with k.at((0, 0.004, 1.285), (0, 0, math.pi / 2)):
        k.sweep("wood", [(math.cos(a) * r - 0.030, 0, math.sin(a) * r + 0.012) for a, r in ((TAU * t * 1.25, lerp(0.034, 0.010, t)) for t in np.linspace(0, 1, 10))], rect(0.030, 0.016, 0.004), Y, chamfers=False)
    k.box("wood", (0.094, 0.010, 0.060), (0, y0 - 0.034, 0.400), bev=0.003, taper=0.86)
    k.hexa("wood_dark", [(x * lerp(0.016, 0.030, z), y0 - 0.026 - 0.024 * z + y * 0.005, lerp(0.135, 0.300, z)) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.003, (), Z)
    for i in range(4):
        x = (i - 1.5) * 0.011
        k.sweep("metal_brass", [(x * 1.4, y0 - 0.054, 0.290), (x * 1.5, y0 - 0.068, 0.432), (x * 0.8, -0.054, 1.185)], [(-0.0012, 0), (0.0012, 0), (0, 0.002)], FRONT, chamfers=False, caps=False)
    k.tube("metal_brass", [(0, 0, 0.0), (0, 0, 0.105)], [0.005, 0.008], 5, caps=False)


def goblet_drum(k, h=0.50, r=0.155, side="paint_coral", cord="cloth_cream"):
    """Standing drum shaped like a cup, its skin pulled tight by a zigzag of cord."""
    n = 14
    k.lathe(side, [(r * 0.72, 0.0), (r * 0.74, 0.014), (r * 0.52, h * 0.24), (r * 0.50, h * 0.40), (r * 0.90, h * 0.66), (r * 1.0, h * 0.80), (r * 1.0, h - 0.035)], n, edge=[0.8, 0, 0, 0, 0, 0])
    k.lathe("wood_dark", [(r * 1.03, h - 0.060), (r * 1.07, h - 0.050), (r * 1.07, h - 0.030), (r * 1.02, h - 0.020)], n, edge=[0, 0.6, 0])
    k.lathe("paper", [(r * 1.02, h - 0.028), (r * 1.02, h - 0.006), (r * 0.94, h), (0, h + 0.002)], n)
    k.lathe("wood_dark", [(r * 0.53, h * 0.36), (r * 0.60, h * 0.385), (r * 0.62, h * 0.42)], n)
    for i in range(n):
        a, b = TAU * i / n, TAU * (i + 0.5) / n
        for p, q in ((a, b), (b + TAU / n * 0.5, b)):
            k.bar(cord, [pol(r * 1.05, p, h - 0.055), pol(r * 1.02, (p + q) / 2, h * 0.74), pol(r * 0.66, q, h * 0.42)], 0.0055, up=Z, caps=False) if i % 2 == 0 else None
    disc(k, "cloth_indigo", r * 0.30, (0, 0, h + 0.0030), 9, (0, 0, 0))


def gong(k, w=0.43, h=0.94):
    """Brass gong in a wooden frame, the mallet hangs on its post. Floor frame, looks to -Y."""
    for s in (-1, 1):
        k.beam("wood_dark", (s * w / 2, 0, 0.02), (s * (w / 2 - 0.012), 0, h), 0.036, 0.036, c=0.008)
        k.beam("wood_dark", (s * w / 2, -0.150, 0.022), (s * w / 2, 0.110, 0.022), 0.044, 0.044, c=0.010)
    k.sweep("wood_dark", [(-w / 2 - 0.055, 0, h + 0.030), (-w / 2, 0, h - 0.004), (0, 0, h + 0.020), (w / 2, 0, h - 0.004), (w / 2 + 0.055, 0, h + 0.030)], rect(0.044, 0.044, 0.008), Z, [0.75, 1.0, 1.1, 1.0, 0.75])
    c, n = Vector((0, 0, 0.555)), 18
    k.lathe("metal_brass", [(0.158, -0.016), (0.171, -0.004), (0.164, 0.008), (0.086, 0.012), (0.066, 0.026), (0, 0.032)], n, c, UPRIGHT, edge=[0.6, 0.8, 0, 0.5, 0.2])
    k.lathe("metal_brass", [(0, -0.004), (0.158, -0.016)], n, c, UPRIGHT)
    k.lathe("cloth_coral", [(0.120, 0.0118), (0.108, 0.0128)], n, c, UPRIGHT)
    for s in (-1, 1):
        k.bar("cloth_indigo", [c + Vector((s * 0.085, 0, 0.140)), (s * 0.095, 0, h + 0.004)], 0.010, 0.006, up=FRONT, caps=False)
    with k.at((w / 2 + 0.004, -0.034, 0.80), (0, 0.10, 0)):
        k.tube("wood", [(0, 0, 0.0), (0, 0, -0.250)], [0.007, 0.009], 6)
        k.ball("cloth_cream", (0.032, 0.032, 0.036), (0, 0, -0.268), sides=8, rings=5)
        k.ring("cloth_indigo", 0.010, 0.0025, (0, 0, 0.010), (math.pi / 2, 0, 0), 7, 3)


def cat_cushion(k, r=0.30):
    """Round cushion with the hollow of a cat that has just left, one of its toys beside it."""
    n = 18
    low = lambda a: 1 - 0.42 * math.exp(-((a - 0.9) / 0.55) ** 2)           # the side over which the cat climbs in
    shift = lambda q: Vector((0.030 * (1 - q), 0.020 * (1 - q), 0))
    def ring_(q, z, soft_=0.0):
        return [pol(r * q * (1 + 0.04 * noise.noise(Vector((math.cos(TAU * i / n) * 1.7, math.sin(TAU * i / n) * 1.7, 0.1)))), TAU * i / n, (z + soft_ * math.sin(TAU * i / n * 3 + 0.6)) * low(TAU * i / n)) + shift(q) for i in range(n)]
    outer = [ring_(*c) for c in ((0.84, 0.0), (1.0, 0.030), (1.05, 0.080), (0.99, 0.132, 0.006), (0.86, 0.150, 0.008), (0.75, 0.120, 0.006))]
    band = lambda m, rs, rnd=0.6: k.poly(m, [v for q in rs for v in q], [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(rs) - 1) for i in range(n)], X, rnd=rnd)
    band("cloth_coral", outer)
    inner = [outer[-1], [pol(r * 0.62, TAU * i / n, 0.074) + shift(0.62) for i in range(n)], [pol(r * 0.36, TAU * i / n, 0.046 + 0.006 * math.sin(TAU * i / n * 2)) + shift(0.36) for i in range(n)]]
    band("cloth_cream", inner[:2], 0.9)
    band("cloth_cream", inner[1:], 0.35)
    k.poly("cloth_cream", inner[-1], [tuple(range(n))], X, rnd=0.05)
    band("cloth_indigo", [ring_(1.025, 0.046), ring_(1.075, 0.058), ring_(1.070, 0.072), ring_(1.030, 0.084)])
    with k.at((r + 0.12, -0.16, 0.034)):                                    # a ball of wool that has rolled away
        k.ball("cloth_indigo", 0.040, (0, 0, 0.004), sides=9, rings=6)
        for t in (0.3, 1.4, 2.3):
            k.ring("cloth_indigo", 0.0405, 0.0026, (0, 0, 0.004), (t, t * 1.7, 0), 9, 3)
        k.tube("cloth_indigo", [(0.02, -0.02, -0.030), (0.08, -0.05, -0.031), (0.11, 0.00, -0.031), (0.17, -0.03, -0.031), (0.20, -0.09, -0.031)], 0.0026, 3, caps=False)


def armchair(k, cloth="cloth_indigo", other="cloth_coral", wood="wood_dark", w=0.80, d=0.72, seat=0.43):
    """Deep chair with round arms. Its back is at y = 0, the sitter looks toward -Y. Returns the middle of the seat."""
    for x in (-1, 1):
        for y in (-0.08, -d + 0.09):
            k.tube(wood, [(x * (w / 2 - 0.09), y, 0.0), (x * (w / 2 - 0.10), y, 0.12)], [0.018, 0.028], 6, caps=False)
    soft(k, cloth, (w - 0.10, d - 0.08, 0.23), (0, -d / 2, 0.10), cells=(3, 2, 1), e=8, base=True, seed=5)
    soft(k, cloth, (w - 0.24, d - 0.16, 0.15), (0, -d / 2 - 0.045, 0.30), cells=(3, 3, 2), e=6, base=True, seed=6, wob=0.02, shape=lambda p: (p.x, p.y, p.z - (0.018 * math.exp(-(p.x ** 2 + p.y ** 2) * 28) if p.z > 0.1 else 0)))
    soft(k, cloth, (w - 0.06, 0.20, 0.62), (0, -0.115, 0.30), (-0.13, 0, 0), cells=(4, 2, 3), e=5, base=True, seed=7, wob=0.02, shape=lambda p: (p.x * (1 - 0.10 * smooth(0.35, 0.62, p.z)), p.y, p.z + 0.035 * (1 - (2 * p.x / w) ** 2) * (p.z > 0.4)))
    for x in (-1, 1):
        soft(k, cloth, (0.17, d - 0.08, 0.36), (x * (w / 2 - 0.085), -d / 2 - 0.02, 0.24), (0, x * 0.03, 0), cells=(2, 3, 3), e=4.5, base=True, seed=8 + x, wob=0.02)
        disc(k, wood, 0.036, (x * (w / 2 - 0.085), -d + 0.012, 0.50), 9)
    pillow(k, other, (0.36, 0.34, 0.13), (0.10, -0.285, 0.605), (1.12, 0.12, 0.10), seed=4, cells=(4, 3, 2))
    return Vector((0, -d / 2 - 0.045, seat + 0.012))


def drum_lamp(k, at, drop=0.26, r=0.20, h=0.17):
    """Somebody hung a light into an old drum. Returns the middle of the glow."""
    at = Vector(at)
    c = at - Z * (drop + h / 2)
    for i in range(3):
        a = TAU * i / 3 + 0.4
        k.bar("cloth_cream", [at + Z * 0.02, c + pol(r * 0.97, a, h / 2)], 0.006, up=X, caps=False)
    n = 14
    with k.at(c, (0.03, -0.02, 0)):
        k.lathe("paper", [(r * 0.97, -h / 2), (r, 0.0), (r * 0.97, h / 2)], n)
        k.lathe("paper", [(r * 0.95, h / 2), (r * 0.98, 0.0), (r * 0.95, -h / 2)], n)
        for z in (-1, 1):
            k.lathe("paint_coral", [(r * 0.95, z * h / 2 - 0.013), (r * 1.05, z * h / 2 - 0.011), (r * 1.05, z * h / 2 + 0.011), (r * 0.95, z * h / 2 + 0.013), (r * 0.95, z * h / 2 - 0.013)], n, edge=[0, 0.6, 0, 0])
        for i in range(n):
            a, b, q = TAU * i / n, TAU * (i + 1) / n, r * 1.025
            k.bar("cloth_indigo", [pol(q, a, -h / 2), pol(q, b, h / 2)] if i % 2 else [pol(q, a, h / 2), pol(q, b, -h / 2)], 0.006, up=Z, caps=False)
        k.lathe("lamp_glow", [(0, -0.055), (0.040, -0.040), (0.052, 0.0), (0.030, 0.045), (0, 0.055)], 8)
        k.bar("metal_brass", [(-r * 0.95, 0, 0.060), (r * 0.95, 0, 0.060)], 0.012, 0.008, caps=False)
    return c


def harp(k, s=1.0):
    """Small harp hanging on a wall frame, 0.62 m tall."""
    with k.at(scale=s):
        low, high, top = Vector((-0.10, -0.045, -0.30)), Vector((-0.17, -0.045, 0.27)), Vector((0.17, -0.045, 0.22))
        k.sweep("wood", [top + Vector((0.0, 0, 0.01)), top.lerp(low, 0.33) + Vector((0.050, 0, 0)), top.lerp(low, 0.70) + Vector((0.045, 0, -0.02)), low + Vector((0, 0, -0.02))], rect(0.050, 0.075, 0.012), FRONT, [0.7, 0.9, 1.15, 1.3])
        k.sweep("wood_dark", [low + Vector((-0.01, 0, 0.0)), low.lerp(high, 0.5) + Vector((-0.045, 0, 0)), high], rect(0.034, 0.040, 0.010), FRONT, [1.1, 1.0, 0.9])
        k.sweep("wood", [high + Vector((-0.02, 0, -0.01)), high.lerp(top, 0.3) + Vector((0, 0, 0.055)), high.lerp(top, 0.65) + Vector((0, 0, -0.030)), top + Vector((0.02, 0, 0.0))], rect(0.036, 0.044, 0.010), FRONT, [0.9, 1.1, 1.0, 0.8])
        with k.at((-0.185, -0.045, 0.285)):
            k.sweep("wood", [(math.cos(a) * r - 0.010, 0, math.sin(a) * r + 0.010) for a, r in ((TAU * t * 1.2 - 0.6, lerp(0.034, 0.008, t)) for t in np.linspace(0, 1, 9))], rect(0.036, 0.013, 0.003), FRONT, chamfers=False)
        for i in range(8):
            t = i / 7
            a = high.lerp(top, 0.10 + 0.80 * t) + Vector((0, -0.004, 0.030 * math.cos(t * 4.2) - 0.005))
            b = low.lerp(top, 0.10 + 0.76 * t) + Vector((0.030, -0.004, 0))
            k.bar("metal_brass", [a, b], 0.0024, up=FRONT, caps=False)


def broom_fiddle(k):
    """A broom that has become an instrument: a box, a bridge and one string. Stands on z = 0 and leans back against a wall at y = 0."""
    with k.at((0, -0.30, 0.0), (-0.185, 0.05, 0.12)):
        k.tube("wood", [(0, 0, 0.24), (0.004, 0, 0.8), (0, 0, 1.44)], [0.015, 0.014, 0.013], 7)
        for i in range(7):                                                  # the bristles, a little bent by many years
            a = (i - 3) / 3
            k.hexa("cloth_cream", [(a * lerp(0.115, 0.050, z) + x * 0.021, y * lerp(0.026, 0.030, z) + 0.004 * (i % 2), lerp(0.0 + 0.008 * (i % 3), 0.225, z)) for z in (0, 1) for y in (-1, 1) for x in (-1, 1)], 0.0, ("+z",), Z, rnd=0.2 + 0.12 * i, worn=0.6)
        k.box("wood_dark", (0.150, 0.060, 0.050), (0, 0, 0.225), bev=0.012, base=True)
        k.box("paint_coral", (0.215, 0.075, 0.255), (0, -0.030, 0.42), (0, 0.03, 0), 0.012, jit=0.003, grain=Z)
        disc(k, "eye_dark", 0.036, (0.0, -0.0690, 0.455), 11)
        k.box("wood", (0.060, 0.020, 0.012), (0, -0.075, 0.355), bev=0.003)
        k.bar("metal_brass", [(0, -0.060, 0.305), (0, -0.088, 0.356), (0, -0.020, 1.375)], 0.0026, up=FRONT, caps=False)
        k.tube("wood_dark", [(-0.045, -0.004, 1.385), (0.045, -0.004, 1.392)], [0.011, 0.007], 6)


# ------------------------------------------------------------------ home_juno
def home_juno():
    H = Home("home_juno", "c", curtain="cloth_coral", tie="cloth_indigo", ceiling="plank", joists=4, girder=False)
    over_the_sill(H, "cloth_coral")
    k = H.k
    with k.at(M=H.floor(0.12, 0.12)):
        rug(k, 1.95, mats=("cloth_indigo", "cloth_coral", "cloth_cream", "cloth_indigo", "cloth_coral"), t=0.026, bands=(1.0, 0.86, 0.74, 0.66, 0.30), sides=26, wob=0.03)

    P = H.wall("back", x=-0.72, d=0.012)
    top = piano(H, P)
    metronome(H, top @ Matrix.Translation((0.36, 0.0, 0)) @ Matrix.Rotation(-0.10, 4, "Z"))
    with k.at(M=top):
        lamp = candle(k, (-0.44, -0.02, 0.0))
        # the ninth key: somebody decided that eight were enough
        with k.at((-0.18, -0.06, 0.0), (0, 0, 0.9)):
            k.hexa("paper", [(x, y, z) for z in (0, 0.022) for y in (-0.10, 0.10) for x in (-0.056, 0.056)], 0.0045, ("-z",), Y)
    H.lamp(lamp)
    S = H.floor(-0.72, 0.86)
    with k.at(M=S):
        stool(k, 0.45, 0.185, "wood", "cloth_indigo")
    H.spot("piano_stool", S @ Vector((0, 0, 0.497)), facing=(0, 1))
    H.solid((0.32, 0.32, 0.46), (-0.72, 0.86, 0), 0.4)

    G = H.floor(1.405, 1.390, -math.pi / 4)
    gramophone(H, G)

    lute(H, H.wall("left", y=1.12, z=2.02))
    with k.at(M=H.floor(-1.590, 1.655, 0.10)):
        gong(k)
    H.solid((0.54, 0.52, 0.98), (-1.59, 1.59, 0))
    N = H.floor(1.600, 0.720)
    with k.at(M=N):
        glow = standing_lamp(k, 1.52, "cloth_cream", "wood_dark", r=0.19)
    H.lamp(N @ glow)
    H.solid((0.46, 0.54, 1.40), (1.62, 0.70, 0))
    with k.at(M=H.wall("back", x=-0.72, z=1.72)):
        frame_drum(k, 0.215, (-0.02, 0, 0.18), "paint_coral", "cloth_indigo", "curl", 0.3)
        frame_drum(k, 0.150, (-0.44, 0, 0.02), "wood", "paint_coral", "sun")
        frame_drum(k, 0.120, (-0.42, 0, 0.36), "cloth_indigo", "cloth_coral", "dots")
        frame_drum(k, 0.165, (0.43, 0, 0.28), "wood_dark", "cloth_coral", "wave", 0.2)
    with k.at(M=H.wall("left", y=-1.15, z=1.74)):
        flutes(k)
    with k.at(M=H.floor(1.52, -1.52, -math.pi * 0.72) @ Matrix.Rotation(0.13, 4, "X")):
        cello(k)
    H.solid((0.50, 0.36, 1.30), (1.56, -1.56, 0), -math.pi * 0.72)
    with k.at(M=H.floor(1.52, -0.80, 0.3)):                                 # a drum on duty as a little table
        goblet_drum(k)
        cup(k, "clay", 0.038, 0.068, "wood_dark", 1, (0.035, 0.045, 0.503), 1.1)
    with k.at(M=H.wall("left", y=-1.58)):
        broom_fiddle(k)
    H.solid((0.34, 0.36, 1.20), (0, -0.18, 0), M=H.wall("left", y=-1.58))
    H.solid((0.50, 0.68, 0.48), (1.60, -0.80, 0))
    with k.at(M=H.floor(1.02, -1.60, 0.0)):
        goblet_drum(k, 0.38, 0.125, "wood", "cloth_coral")
    H.solid((0.24, 0.24, 0.37), (1.02, -1.60, 0))
    with k.at(M=H.wall("right", y=-1.22, z=1.62)):
        harp(k, 1.05)

    # where Juno sits when somebody comes to visit in the evening
    A = H.wall("right", y=0.02, d=0.035)
    with k.at(M=A):
        seat = armchair(k)
    H.spot("rest", A @ seat, facing=(-1, 0))
    H.solid((0.82, 0.72, 0.42), (0, -0.36, 0), M=A)
    H.solid((0.82, 0.24, 0.92), (0, -0.12, 0), M=A)
    with k.at(M=H.floor(-1.42, -0.10, 0.4)):
        cat_cushion(k)
    H.solid((0.50, 0.50, 0.07), (-1.42, -0.10, 0), 0.4)
    c = drum_lamp(k, (0.14, 0.10, H.T))
    H.lamp(c)
    H.done(views=[("door", (0.0, -1.75, 1.95), (0.1, 1.2, 1.15), 16), ("piano", (-0.72, -0.35, 1.95), (-0.72, 1.6, 1.10), 20), ("keys", (-0.72, 0.82, 1.62), (-0.72, 1.45, 1.05), 26), ("gramophone", (0.35, 0.30, 1.90), (1.42, 1.40, 1.35), 24),
                  ("record", (0.95, 0.80, 1.85), (1.42, 1.38, 1.22), 34), ("lute", (-0.55, 0.60, 1.85), (-1.85, 1.15, 1.75), 26), ("right", (-0.9, 0.3, 1.8), (1.7, -1.2, 1.0), 20), ("left", (0.9, -0.2, 1.8), (-1.8, -0.7, 1.1), 20), ("cat", (-0.55, -0.55, 1.75), (-1.45, -0.30, 0.55), 26), ("rest", (-0.35, 0.05, 1.75), (1.5, -0.25, 0.85), 24), ("horn", (0.75, 0.62, 1.95), (1.33, 1.42, 1.62), 38), ("needle", (-0.36, 0.95, 1.80), (-0.36, 1.7, 1.55), 45), ("gong", (-0.75, 0.55, 1.75), (-1.7, 1.55, 1.05), 26)])


# ------------------------------------------------------------------ home_ines: everything that is made of paint
_X, _S = (0, 683, 1365, 2048), (0, 341, 683, 1024, 1365, 1707, 2048)        # the fields of paintings_ines, as in tools/art/textures/homes.py
INES = {"lanterns": (_X[0], 0, _X[1], 455), "windmill": (_X[1], 0, _X[2], 455), "lighthouse": (_X[2], 0, _X[3], 455),
        "heart_tree": (_X[0], 455, _X[1], 910), "harbour": (_X[1], 455, _X[2], 910), "falls": (_X[2], 455, _X[3], 910),
        "whale_island": (0, 910, 1365, 1820), "gate": (1365, 910, 2048, 1365), "whale_face": (1365, 1365, 2048, 1820),
        "beach": (_S[0], 1820, _S[1], 2048), "meadow": (_S[1], 1820, _S[2], 2048), "spring": (_S[2], 1820, _S[3], 2048),
        "lake": (_S[3], 1820, _S[4], 2048), "bell": (_S[4], 1820, _S[5], 2048), "colours": (_S[5], 1820, _S[6], 2048)}
CHART = {"coral": (0, 0, "#E8694A"), "mustard": (1, 0, "#E9AE3A"), "teal": (2, 0, "#23807F"), "plum": (0, 1, "#85466A"), "white": (1, 1, "#F6EFDF"), "turquoise": (2, 1, "#3FB9B4")}


def ines(name, ratio=None):
    """UV rectangle of a painting. ratio (width / height) cuts a little off its sides."""
    x0, y0, x1, y1 = INES[name]
    x0, y0, x1, y1 = x0 + 3, y0 + 3, x1 - 3, y1 - 3
    if ratio:
        w, h = x1 - x0, y1 - y0
        cut = max(0.0, w - h * ratio) / 2
        x0, x1 = x0 + cut, x1 - cut
        cut = max(0.0, h - (x1 - x0) / ratio) / 2
        y0, y1 = y0 + cut, y1 - cut
    return x0 / 2048, 1 - y1 / 2048, x1 / 2048, 1 - y0 / 2048


def paint(k, colour, pts, faces, slot="paintings_ines", zoom=1.0):
    """Wet paint of one colour: the faces take their brush strokes from the colour chart of Ines."""
    i, j, _ = CHART[colour]
    pts = [Vector(p) for p in pts]
    x0, y0 = INES["colours"][:2]
    cw, ch = 341 / 3, 114
    lo = [min(p[a] for p in pts) for a in range(3)]
    size = [max(p[a] for p in pts) - lo[a] for a in range(3)]
    a, b = sorted(sorted(range(3), key=lambda q: -size[q])[:2])
    m = max(size[a], size[b], 1e-6) * zoom
    uv = [((x0 + (i + 0.12 + 0.76 * (pts[v][a] - lo[a]) / m) * cw) / 2048, 1 - (y0 + (j + 0.12 + 0.76 * (pts[v][b] - lo[b]) / m) * ch) / 2048) for f in faces for v in f]
    return k.add(sw.from_mesh("paint", pts, faces, slot, uv))


def splash(k, colour, x, y, r, z=0.0022, n=9, drops=2):
    """Dried drop of paint on a floor (or a seat), with a few small ones around it."""
    a0 = rr(0, 6)
    edge = [r * (1 + 0.16 * math.sin(2 * TAU * i / n + a0) + rr(-0.10, 0.10)) for i in range(n)]
    paint(k, colour, [(x + math.cos(a0 + TAU * i / n) * e, y + math.sin(a0 + TAU * i / n) * e, z) for i, e in enumerate(edge)], [tuple(range(n))])
    for _ in range(drops):
        a, d, q = rr(0, TAU), r * rr(1.4, 2.6), r * rr(0.14, 0.32)
        paint(k, colour, [(x + math.cos(a) * d + math.cos(TAU * i / 5) * q, y + math.sin(a) * d + math.sin(TAU * i / 5) * q, z) for i in range(5)], [tuple(range(5))])


def puddle(k, colour, x, y, r, z):
    """Wet paint with a soft raised edge and three fingers."""
    n, a0 = 18, rr(0, 6)
    edge = [r * (1 + 0.10 * math.sin(3 * TAU * i / n + a0) + 0.06 * math.sin(5 * TAU * i / n + a0 * 2)) for i in range(n)]
    ring = lambda q, h: [(x + math.cos(TAU * i / n) * e * q, y + math.sin(TAU * i / n) * e * q, z + h) for i, e in enumerate(edge)]
    vs = ring(1.0, 0.0005) + ring(0.965, 0.0050) + ring(0.86, 0.0042)
    paint(k, colour, vs, [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(2) for i in range(n)] + [tuple(range(2 * n, 3 * n))])


def brush(k, at, d, colour, L=0.24, r=0.0052, handle="wood"):
    """Paint brush from its lower end `at` along d, the hair at the far end."""
    at, d = Vector(at), Vector(d).normalized()
    k.tube(handle, [at, at + d * L * 0.40, at + d * L * 0.74], [r * 0.6, r * 1.15, r * 0.85], 5)
    k.tube("metal_brass", [at + d * L * 0.74, at + d * L * 0.85], [r * 0.95, r * 1.2], 5, caps=False)
    s = d.orthogonal().normalized()
    t = d.cross(s)
    a, b, tip = at + d * L * 0.85, at + d * L * 0.93, at + d * L * 1.03
    vs = [a + (s * math.cos(TAU * i / 5) + t * math.sin(TAU * i / 5)) * r * 1.2 for i in range(5)] + [b + (s * math.cos(TAU * i / 5) + t * math.sin(TAU * i / 5)) * r * 1.7 for i in range(5)] + [tip]
    paint(k, colour, vs, [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)] + [(5 + i, 5 + (i + 1) % 5, 10) for i in range(5)])


def jar(k, at, r=0.045, h=0.10, mat="clay", brushes=()):
    """Jar with brushes in it: (angle, lean, length, colour)."""
    k.lathe(mat, [(r * 0.86, 0.0), (r, h * 0.12), (r, h * 0.80), (r * 0.88, h * 0.88), (r * 0.98, h), (r * 0.86, h), (r * 0.80, h * 0.70)], 9, at, edge=[0, 0, 0, 0, 0.9, 0])
    disc(k, "wood_dark", r * 0.84, (at[0], at[1], at[2] + h * 0.72), 8, (0, 0, 0))
    for a, lean, L, c in brushes:
        brush(k, Vector(at) + pol(r * 0.35, a + math.pi, h * 0.55), pol(math.sin(lean), a, math.cos(lean)), c, L)


def paint_pot(kit, colour, tin="metal_iron", r=0.066, h=0.105, stick=None):
    """Tin of paint: full to the brim, run over on one side. Pivot in the middle of its bottom."""
    n = 11
    kit.lathe(tin, [(r * 0.98, 0.0), (r, 0.004), (r, h * 0.94), (r * 1.06, h * 0.96), (r * 1.06, h), (r * 0.97, h), (r * 0.96, h * 0.80)], n, edge=[0.6, 0, 0, 0.8, 0.8, 0])
    kit.poly(tin, [pol(r * 0.98, TAU * i / n, 0) for i in range(n)], [tuple(range(n))[::-1]], X)
    z = h * 0.90
    paint(kit, colour, [pol(r * 0.97, TAU * i / n, z) for i in range(n)], [tuple(range(n))])
    for a, w, low in ((-1.9, 0.30, 0.10), (-1.35, 0.20, 0.42), (0.7, 0.26, 0.30)):
        q = r * 1.075
        rows = [(r * 0.96, z, w), (q, h + 0.002, w), (q, h * 0.80, w * 0.9), (r * 1.02, h * lerp(0.80, low, 0.55), w * 0.5), (r * 1.035, h * low, w * 0.75), (r * 1.01, h * low - 0.006, w * 0.25)]
        vs = [pol(rad, a + s * ww / 2, zz) for rad, zz, ww in rows for s in (-1, 1)]
        paint(kit, colour, vs, [(2 * i + 1, 2 * i, 2 * i + 2, 2 * i + 3) for i in range(len(rows) - 1)][::1], zoom=1.4)
    for x in (-1, 1):
        kit.ball("metal_brass", 0.006, (x * r * 1.05, 0, h * 0.82), sides=5, rings=3)
    kit.tube("wood_dark", [(-r * 1.08, 0, h * 0.82), (-r * 0.95, -0.030, h * 0.62), (0, -r * 1.18, h * 0.42), (r * 0.95, -0.030, h * 0.62), (r * 1.08, 0, h * 0.82)], 0.0024, 3, caps=False)
    if stick:
        kit.beam("wood", (0.012, 0.0, h * 0.5), Vector((0.012, 0.0, h * 0.5)) + Vector(stick), 0.016, 0.006, c=0.002)


def canvas(k, name, w, h, t=0.022, back=True, ratio=None):
    """Stretched canvas standing on z = 0, its back at y = 0, the picture toward -Y."""
    sheet_part(k, "paintings_ines", ines(name, w / h), w, h, (0, -t, h / 2))
    x = w / 2
    k.poly("cloth_cream", [(-x, 0, 0), (x, 0, 0), (x, 0, h), (-x, 0, h), (-x, -t, 0), (x, -t, 0), (x, -t, h), (-x, -t, h)], [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], X, edge=0.3)
    if back:                                                                # stretcher frame and the bare back of the cloth
        q = 0.045
        k.poly("cloth_cream", [(-x + q, -0.008, q), (x - q, -0.008, q), (x - q, -0.008, h - q), (-x + q, -0.008, h - q)], [(3, 2, 1, 0)], X)
        o, i = [(-x, 0), (x, 0), (x, h), (-x, h)], [(-x + q, q), (x - q, q), (x - q, h - q), (-x + q, h - q)]
        k.poly("wood", [(a, 0, b) for a, b in o] + [(a, 0, b) for a, b in i] + [(a, -0.008, b) for a, b in i], [((j + 1) % 4, j, 4 + j, 4 + (j + 1) % 4) for j in range(4)] + [(4 + (j + 1) % 4, 4 + j, 8 + j, 8 + (j + 1) % 4) for j in range(4)], X)


def easel(H, x, y, turn, w=1.2, h=0.8, z=0.82, tilt=0.13):
    """Big easel with the unfinished picture. Its lower left corner is still bare."""
    k, E = H.k, H.floor(x, y, turn)
    with k.at(M=E):
        for s in (-1, 1):
            k.beam("wood", (s * 0.47, -0.045, 0.0), (s * 0.108, 0.247, 1.90 if s < 0 else 1.84), 0.060, 0.036, n=2, c=0.010, wob=0.004)
        k.beam("wood", (0.02, 0.268, 1.74), (0.0, 0.560, 0.0), 0.050, 0.034, c=0.010)
        k.beam("wood", (-0.37, 0.022, 0.36), (0.37, 0.022, 0.375), 0.028, 0.050, c=0.008)
        k.beam("wood", (-0.17, 0.205, 1.725), (0.17, 0.205, 1.720), 0.030, 0.055, c=0.008)
        k.beam("wood", (0, 0.050, 0.62), (0, 0.234, 1.80), 0.050, 0.028, c=0.008)
        k.box("wood", (1.10, 0.100, 0.034), (0, -0.030, z - 0.020), (0, 0.004, 0), 0.010, jit=0.003, grain=X)
        k.box("wood", (1.10, 0.014, 0.026), (0, -0.076, z + 0.006), (0, 0.004, 0), 0.005, jit=0.002, grain=X)
        for s in (-1, 1):                                                   # wing screws
            k.lathe("metal_brass", [(0.016, 0), (0.014, 0.018), (0, 0.024)], 7, (s * 0.335, -0.002 + 0.05, z - 0.075), UPRIGHT)
        C = Matrix.Translation((0, 0.004, z)) @ Matrix.Rotation(-tilt, 4, "X")
        straw_hat(k, (-0.106, 0.246, 1.905), (0.20, -0.26, 0.5))
        brush(k, (0.300, -0.062, z + 0.004), (1, 0.06, 0.02), "turquoise", 0.25)            # lying on the ledge
        brush(k, (0.10, -0.066, z + 0.004), (-1, 0.05, 0.02), "mustard", 0.21)
        rag = [((0.470, -0.030, z + 0.001), 0.7), ((0.470, -0.086, z + 0.010), 0.9), ((0.468, -0.094, z - 0.060), 1.0), ((0.474, -0.088, z - 0.150), 1.15), ((0.466, -0.092, z - 0.215), 1.2)]
        k.grid("cloth_turquoise", lambda u, v: Vector(rag[round(v * 4)][0]) + Vector(((u - 0.5) * 0.105 * rag[round(v * 4)][1], -0.010 * math.sin(u * 9.4 + v * 2) * v, 0.018 * math.sin(u * 7 + 1) * (v == 1))), 5, 4, Z, flip=True, sway=lambda u, v: 0.18 * v)
    with k.at(M=E @ C):
        canvas(k, "whale_island", w, h, 0.030, back=False)
        k.poly("cloth_cream", [(-w / 2, 0, 0), (w / 2, 0, 0), (w / 2, 0, h), (-w / 2, 0, h)], [(3, 2, 1, 0)], X)
        k.box("wood", (0.075, 0.060, 0.050), (0, -0.014, h + 0.022), bev=0.010, grain=X)
        for c, x_, w_, l in (("mustard", 0.36, 0.030, 0.10), ("teal", 0.42, 0.018, 0.06), ("coral", -0.10, 0.022, 0.05)):
            paint(k, c, [(x_ - w_ / 2, -0.031, 0.004), (x_ - w_ / 2, -0.012, -0.0005), (x_ + w_ / 2, -0.012, -0.0005), (x_ + w_ / 2, -0.031, 0.004)], [(0, 1, 2, 3)])
    face = E @ C
    out = face.to_3x3() @ FRONT
    cw, ch = 0.42, 0.30                                                     # the bare corner
    H.spot("easel", face @ Vector((-w / 2 + 0.008 + cw / 2, -0.031, 0.006 + ch / 2)), 0, cw, ch, facing=out)
    H.spot("easel_middle", face @ Vector((0, -0.031, h / 2)), 0, w, h, facing=out)
    H.solid((1.16, 0.40, 1.70), (0, 0.13, 0), M=E)
    return E


def stove(k):
    """Little iron stove on three legs with a pipe into the wall. Its back is at y = 0. Returns the middle of the glow."""
    y = -0.27
    k.box("clay", (0.66, 0.62, 0.022), (0, -0.30, 0), bev=0.008, skip=("-z",), base=True, jit=0.003)
    for i in range(3):
        a = TAU * i / 3 + math.pi / 2
        k.tube("metal_iron", [pol(0.215, a, 0.02) + Y * y, pol(0.185, a, 0.09) + Y * y, pol(0.13, a, 0.17) + Y * y], [0.022, 0.016, 0.026], 6, caps=False)
    k.lathe("metal_iron", [(0.05, 0.145), (0.165, 0.150), (0.200, 0.185), (0.208, 0.340), (0.198, 0.500), (0.170, 0.530)], 14, (0, y, 0), edge=[0, 0.4, 0, 0, 0.6])
    k.lathe("metal_iron", [(0.170, 0.528), (0.232, 0.532), (0.236, 0.548), (0.226, 0.558), (0.0, 0.560)], 14, (0, y, 0), edge=[0, 0.5, 1, 0])
    for z in (0.225, 0.455):
        k.lathe("metal_iron", [(0.200, z - 0.012), (0.216, z - 0.007), (0.216, z + 0.007), (0.200, z + 0.012)], 14, (0, y, 0), edge=[0, 0.8, 0])
    f = y - 0.206
    k.box("metal_iron", (0.215, 0.030, 0.175), (0, f + 0.008, 0.340), bev=0.010, skip=("+y",))
    flat(k, "lamp_glow", [(-0.074, 0.285), (0.074, 0.285), (0.074, 0.365), (0.048, 0.398), (-0.048, 0.398), (-0.074, 0.365)], f - 0.0085)
    for i in range(5):
        x = (i - 2) * 0.030
        k.bar("metal_iron", [(x, f - 0.012, 0.280), (x, f - 0.012, 0.402)], 0.008, 0.006, up=FRONT, caps=False)
    k.bar("metal_iron", [(-0.080, f - 0.013, 0.335), (0.080, f - 0.013, 0.335)], 0.008, 0.008, up=FRONT, caps=False)
    k.tube("metal_brass", [(0.093, f - 0.008, 0.320), (0.093, f - 0.040, 0.325), (0.093, f - 0.042, 0.365)], [0.006, 0.006, 0.010], 6)
    px = y + 0.05
    k.tube("metal_iron", [(0, px, 0.55), (0, px, 1.90), (0, px + 0.03, 1.985), (0, px + 0.09, 2.03), (0, 0.02, 2.035)], 0.055, 9, caps=False, up=X)
    for z in (0.62, 1.25, 1.86):
        k.lathe("metal_iron", [(0.055, z - 0.022), (0.063, z - 0.014), (0.063, z + 0.014), (0.055, z + 0.022)], 9, (0.0, px, 0), edge=[0, 0.7, 0])
    k.lathe("metal_iron", [(0.095, 0.0), (0.095, 0.012), (0.060, 0.020)], 12, (0, -0.004, 2.035), UPRIGHT, edge=[0.6, 0])
    return Vector((0, f - 0.05, 0.34))


def palette(k):
    """Painter's palette lying on z = 0 with heaps of every colour."""
    out = [(0.150, -0.030), (0.165, 0.040), (0.120, 0.100), (0.030, 0.118), (-0.080, 0.100), (-0.150, 0.045), (-0.160, -0.030), (-0.110, -0.090), (-0.045, -0.080), (-0.015, -0.040), (0.030, -0.045), (0.075, -0.085)]
    k.plate("wood_dark", [(x, y, 0) for x, y in out], Z, 0.009, 0.003, grain=X)
    disc(k, "wood", 0.016, (0.092, -0.030, 0.0097), 9, (0, 0, 0))
    for (x, y), c in zip(((0.115, 0.040), (0.050, 0.078), (-0.025, 0.080), (-0.092, 0.055), (-0.122, 0.000), (-0.090, -0.050)), ("white", "mustard", "coral", "plum", "teal", "turquoise")):
        r = rr(0.017, 0.023)
        vs = [(x + math.cos(TAU * i / 7) * r * rr(0.85, 1.2), y + math.sin(TAU * i / 7) * r * rr(0.85, 1.2), 0.0095) for i in range(7)] + [(x + rr(-0.005, 0.005), y, 0.0095 + r * 0.55)]
        paint(k, c, vs, [(i, (i + 1) % 7, 7) for i in range(7)])
    paint(k, "turquoise", [(-0.030 + math.cos(TAU * i / 8) * 0.036, 0.018 + math.sin(TAU * i / 8) * 0.024, 0.0096) for i in range(8)], [tuple(range(8))])


def suncatcher(H, W):
    """Driftwood on two threads in front of the window that has no curtains, five pieces of coloured glass below it. W: frame of the window's panes."""
    k, h = H.k, H.windows[3][2][1]
    hook = Vector((0.015, -0.255, h + 0.200))
    with k.at(M=W):
        k.tube("metal_iron", [(0.015, -0.150, h + 0.215), (0.015, -0.225, h + 0.212), (0.015, -0.262, h + 0.198), (0.015, -0.268, h + 0.214)], 0.0055, 5)
    base = H.part("suncatcher", W @ hook)
    ends = (Vector((-0.315, -0.255, h + 0.000)), Vector((0.330, -0.255, h + 0.030)))
    with base.at(M=W):
        base.ring("wood_dark", 0.012, 0.0024, hook - Z * 0.010, (0, math.pi / 2, 0), 8, 3)
        for e in ends:
            base.bar("wood_dark", [hook - Z * 0.020, e + (ends[1 if e is ends[0] else 0] - e) * 0.10 + Z * 0.012], 0.0032, up=FRONT, caps=False)
        pts = [ends[0].lerp(ends[1], t) + Vector((0, 0.010 * math.sin(t * 7), 0.014 * math.sin(t * 5.2 + 0.6))) for t in (0, 0.12, 0.34, 0.58, 0.80, 1.0)]
        base.tube("wood", pts, [0.009, 0.015, 0.0175, 0.015, 0.013, 0.006], 7)
        base.tube("wood", [pts[4], pts[4] + Vector((0.040, 0.004, 0.048))], [0.009, 0.004], 5)
        for t in (0.105, 0.89):
            c = ends[0].lerp(ends[1], t) + Z * 0.004
            base.ring("wood_dark", 0.017, 0.0032, c, (0, math.pi / 2, 0), 7, 3)
    # place on the stick, length of the thread, shape, colour
    five = ((0.15, 0.215, "drop", "coral"), (0.33, 0.345, "disc", "mustard"), (0.52, 0.250, "whale", "turquoise"), (0.70, 0.375, "ring", "teal"), (0.86, 0.205, "long", "plum"))
    for i, (t, L, kind, c) in enumerate(five):
        q = ends[0].lerp(ends[1], t) + Z * (-0.012 + 0.014 * math.sin(t * 5.2 + 0.6))
        g = H.part(f"suncatcher_{i + 1}", W @ q)
        with g.at(M=W @ Matrix.Translation(q)):
            g.bar("wood_dark", [(0, 0, 0.004), (0, 0, -L)], 0.0026, up=FRONT, caps=False)
            g.ball("metal_brass", 0.0065, (0, 0, -L * 0.62), sides=6, rings=4)
            g.ball("metal_brass", 0.0050, (0, 0, -L - 0.002), sides=5, rings=3)
            with g.at((0, 0, -L - 0.004), scale=1.18 if kind == "whale" else 1.40):
                glass_piece(g, kind, c)


def glass_piece(k, kind, colour):
    """Thick coloured glass hanging down from the origin."""
    G = lambda vs, fs: paint(k, colour, vs, fs, "glass_colour")
    if kind in ("drop", "long"):
        prof = [(0.0, 0.0), (0.010, -0.018), (0.024, -0.046), (0.029, -0.064), (0.022, -0.082), (0.0, -0.092)] if kind == "drop" else [(0.0, 0.0), (0.016, -0.022), (0.019, -0.040), (0.013, -0.080), (0.0, -0.112)]
        n = 8 if kind == "drop" else 6
        vs = [prof[0]] + prof[1:-1] + [prof[-1]]
        pts = [Vector((0, 0, vs[0][1]))] + [pol(r, TAU * i / n, z) for r, z in vs[1:-1] for i in range(n)] + [Vector((0, 0, vs[-1][1]))]
        m = len(vs) - 2
        fs = [(0, 1 + (i + 1) % n, 1 + i)[::-1] for i in range(n)] + [(1 + j * n + i, 1 + (j + 1) * n + i, 1 + (j + 1) * n + (i + 1) % n, 1 + j * n + (i + 1) % n) for j in range(m - 1) for i in range(n)] + [(1 + (m - 1) * n + i, len(pts) - 1, 1 + (m - 1) * n + (i + 1) % n) for i in range(n)]
        return G(pts, fs)
    if kind == "ring":
        n, R, q = 14, 0.040, 0.013
        rows = [(R, 0), (R - q, -0.006), (R - 2 * q, 0), (R - q, 0.006)]
        pts = [Vector((math.cos(TAU * i / n) * r, y, math.sin(TAU * i / n) * r - R)) for r, y in rows for i in range(n)]
        return G(pts, [(j * n + i, j * n + (i + 1) % n, (j + 1) % 4 * n + (i + 1) % n, (j + 1) % 4 * n + i) for j in range(4) for i in range(n)])
    if kind == "disc":
        out = [(math.cos(TAU * i / 14 + math.pi / 2) * 0.040, math.sin(TAU * i / 14 + math.pi / 2) * 0.040 - 0.040) for i in range(14)]
    else:                                                                   # a small whale, of course
        out = [(0.000, 0.000), (-0.026, -0.004), (-0.048, -0.018), (-0.055, -0.036), (-0.044, -0.050), (-0.018, -0.056), (0.012, -0.050), (0.036, -0.034), (0.052, -0.020), (0.072, -0.026), (0.066, -0.010), (0.074, 0.008), (0.054, 0.000), (0.040, -0.012), (0.022, -0.004)]
    n = len(out)
    cx, cz = sum(a for a, _ in out) / n, sum(b for _, b in out) / n
    inner = [(lerp(a, cx, 0.14), lerp(b, cz, 0.14)) for a, b in out]
    pts = [Vector((a, 0, b)) for a, b in out] + [Vector((a, -0.007, b)) for a, b in inner] + [Vector((a, 0.007, b)) for a, b in inner]
    way = 1 if sum(a[0] * b[1] - a[1] * b[0] for a, b in zip(out, out[1:] + out[:1])) > 0 else -1      # counter-clockwise seen from the room
    fs = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)] + [((i + 1) % n, i, 2 * n + i, 2 * n + (i + 1) % n) for i in range(n)] + [tuple(range(n, 2 * n)), tuple(range(2 * n, 3 * n))[::-1]]
    return G(pts, [f[::way] for f in fs])


def print_of_shoe(k, colour, x, y, turn, left, s=1.0, part=1.0):
    """Coloured footprint, 0.2 m long, toe toward the angle turn. part below 0.5: only the ball of the foot was still wet."""
    m = -1 if left else 1
    c, q = math.cos(turn), math.sin(turn)
    P = lambda a, b: (x + (a * m * q + b * c) * s, y + (-a * m * c + b * q) * s, 0.0024)
    whole = ((0.000, 0.125), (0.024, 0.116), (0.038, 0.085), (0.037, 0.045), (0.026, 0.005), (0.023, -0.030), (0.027, -0.060), (0.018, -0.088), (-0.002, -0.097), (-0.021, -0.087), (-0.026, -0.058), (-0.013, -0.028), (-0.011, 0.002), (-0.030, 0.042), (-0.034, 0.082), (-0.022, 0.113))
    sole = ((0.004, 0.120), (0.028, 0.108), (0.042, 0.074), (0.040, 0.034), (0.027, 0.002), (-0.020, 0.002), (-0.030, 0.036), (-0.034, 0.076), (-0.021, 0.108))
    heel = ((0.025, -0.014), (0.029, -0.046), (0.019, -0.080), (-0.003, -0.090), (-0.022, -0.080), (-0.028, -0.046), (-0.022, -0.014))
    for shape in ([whole] if part > 0.8 else [[(a, max(b, 0.028)) for a, b in sole], [(a * 0.8, min(b, -0.040) if b > -0.03 else b) for a, b in heel]] if part > 0.5 else [[(a * 0.85, max(b, 0.050)) for a, b in sole]]):
        vs = [P(a, b) for a, b in shape]
        f = tuple(range(len(vs)))
        area = sum(vs[i][0] * vs[(i + 1) % len(vs)][1] - vs[i][1] * vs[(i + 1) % len(vs)][0] for i in range(len(vs)))
        paint(k, colour, vs, [f if area > 0 else f[::-1]])


def glass_lathe(k, colour, prof, at, n=8):
    """Turned glass of one colour, profile (radius, height) from the bottom to the top."""
    vs = [Vector(at) + pol(r, TAU * i / n, z) for r, z in prof for i in range(n)]
    paint(k, colour, vs, [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(prof) - 1) for i in range(n)] + [tuple(range((len(prof) - 1) * n, len(prof) * n))], "glass_colour")


def pigments(k, w=0.60):
    """Board with jars of ground colour, corks on them, one of them open and nearly empty."""
    board_on_wall(k, w, 0.165)
    x = -w / 2 + 0.050
    for c, r, h, cork in (("coral", 0.043, 0.110, True), ("mustard", 0.036, 0.145, True), ("turquoise", 0.046, 0.090, True), ("white", 0.034, 0.120, True), ("plum", 0.040, 0.135, True), ("teal", 0.044, 0.105, False)):
        y = -0.085 + rr(-0.015, 0.015)
        glass_lathe(k, c, [(r * 0.90, 0.0), (r, 0.008), (r, h * 0.80), (r * 0.74, h * 0.93), (r * 0.78, h)], (x, y, 0), 9)
        if cork:
            k.lathe("wood", [(r * 0.66, h - 0.002), (r * 0.72, h + 0.018), (r * 0.60, h + 0.023), (0, h + 0.023)], 7, (x, y, 0), edge=[0, 0.8, 0])
        else:
            k.lathe("wood", [(r * 0.62, 0.0), (r * 0.72, 0.021), (0, 0.021)], 7, (x + 0.052, -0.128, 0.0), edge=[0.6, 0])
        x += r + 0.055 + rr(-0.004, 0.006)


def smock(k, h=0.70):
    """Painter's smock on a peg (wall frame, peg at the origin). It has seen every colour of the island."""
    k.box("wood_dark", (0.075, 0.020, 0.110), (0, -0.010, 0), bev=0.007, skip=("+y",))
    k.tube("wood_dark", [(0, -0.018, -0.004), (0, -0.072, 0.008), (0, -0.088, 0.016)], [0.011, 0.009, 0.015], 6)
    rows = ((0.012, 0.030, 0.070), (-0.030, 0.075, 0.064), (-0.085, 0.140, 0.056), (-0.200, 0.140, 0.060), (-0.360, 0.150, 0.068), (-0.540, 0.168, 0.074), (-h, 0.186, 0.078))
    nu = 9
    def f(u, j):
        z, half, y = rows[j]
        t = u / nu * 2 - 1
        fold = math.sin(t * 7.5 + 0.4) * 0.016 * smooth(0, 3, j) + 0.018 * (1 - t * t)
        return Vector((t * half + 0.006 * math.sin(j * 1.7), -y - fold, z - 0.030 * t * t * (j < 3) + 0.010 * math.sin(t * 9) * (j == len(rows) - 1)))
    vs = [f(u, j) for j in range(len(rows)) for u in range(nu + 1)]
    k.poly("cloth_cream", vs, [(j * (nu + 1) + u, (j + 1) * (nu + 1) + u, (j + 1) * (nu + 1) + u + 1, j * (nu + 1) + u + 1) for j in range(len(rows) - 1) for u in range(nu)], Z, sway=[0.12 * j / 6 for j in range(len(rows)) for _ in range(nu + 1)])
    for s in (-1, 1):                                                       # sleeves
        k.sweep("cloth_cream", [(s * 0.110, -0.055, -0.070), (s * 0.172, -0.050, -0.200), (s * 0.178, -0.056, -0.360), (s * 0.186, -0.060, -0.470)], [(math.cos(a) * 0.036, math.sin(a) * 0.024) for a in (TAU * i / 6 for i in range(6))], FRONT, [0.9, 1.05, 0.95, 1.1], chamfers=False, caps=False)
    def dab(c, u, j, r):
        i = int(j)
        p = f(u, i).lerp(f(u, min(i + 1, len(rows) - 1)), j - i) + Vector((0, -0.0065, 0))
        a0, n = rr(0, 6), 7
        paint(k, c, [(p.x + math.cos(a0 - TAU * q / n) * r * rr(0.7, 1.2), p.y - 0.10 * abs(math.cos(a0 - TAU * q / n)) * r, p.z + math.sin(a0 - TAU * q / n) * r * rr(0.8, 1.3)) for q in range(n)][::-1], [tuple(range(n))])
    for c, u, j, r in (("coral", 3.2, 3.4, 0.026), ("teal", 5.6, 4.2, 0.030), ("mustard", 4.2, 4.9, 0.020), ("plum", 6.6, 3.3, 0.018), ("turquoise", 2.6, 4.7, 0.022), ("coral", 6.3, 5.2, 0.016), ("mustard", 5.4, 2.7, 0.014)):
        dab(c, u, j, r)


def drop_cloth(k, w=1.36, d=0.86):
    """Old sheet on the floor under the easel, creased and covered with drops. Middle on the origin."""
    crease = ((0.9, 0.35, 0.10), (-0.45, 0.9, -0.16), (0.98, -0.2, -0.27))  # normal of the line, distance
    def z(x, y):
        e = min(1.0, (w / 2 - abs(x)) / 0.05, (d / 2 - abs(y)) / 0.05)
        return 0.0014 + max(0.0, e) * smooth(-0.02, 0.16, y) * sum(0.012 * math.exp(-(((x * a + y * b) - c) / 0.035) ** 2) for a, b, c in crease)      # flat in front, where wet shoes leave their prints
    nx, ny = 13, 8
    vs = []
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = (i / nx - 0.5) * w, (j / ny - 0.5) * d
            q = Vector((x + 0.022 * math.sin(y * 9 + 1) + 0.010 * math.sin(y * 23), y + 0.020 * math.sin(x * 7) + 0.010 * math.sin(x * 19 + 2), 0))
            vs.append(Vector((q.x, q.y, z(x, y))))
    k.poly("cloth_cream", vs, [(j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i) for j in range(ny) for i in range(nx)], X)
    for c, x, y, r in (("turquoise", -0.42, -0.24, 0.060), ("coral", 0.10, -0.31, 0.040), ("mustard", 0.31, -0.16, 0.048), ("teal", -0.10, -0.18, 0.034), ("plum", -0.58, 0.02, 0.034), ("white", 0.50, -0.30, 0.030), ("coral", -0.24, -0.36, 0.024), ("mustard", -0.56, -0.34, 0.026), ("turquoise", 0.55, 0.10, 0.036), ("plum", 0.22, -0.02, 0.022)):
        splash(k, c, x, y, r, 0.0030, 8, 2)


def stroke(k, colour, x, z, L, w, a, y=-0.0025, bend=0.10):
    """One brush stroke on a wall frame: a round start, a dry ragged end."""
    c, q = math.cos(a), math.sin(a)
    P = lambda u, v: (x + u * c - v * q, y, z + u * q + v * c)
    arc = lambda t: bend * L * (1 - (2 * t - 1) ** 2)
    half = ((0.0, 0.34), (0.06, 0.46), (0.35, 0.52), (0.70, 0.47))
    low = [P((t - 0.5) * L, arc(t) - h * w) for t, h in half]
    high = [P((t - 0.5) * L, arc(t) + h * w) for t, h in half]
    end = [P(0.50 * L, arc(1) - 0.40 * w), P(0.40 * L, arc(0.9) - 0.20 * w), P(0.56 * L, arc(1) - 0.05 * w), P(0.43 * L, arc(0.93) + 0.12 * w), P(0.49 * L, arc(1) + 0.34 * w)]
    vs = low + end + high[::-1]
    paint(k, colour, vs, [tuple(range(len(vs)))])


def straw_hat(k, at, rot):
    """Wide hat against the sun, turquoise ribbon. Origin: the inside of its top."""
    with k.at(at, rot), k.at((0, 0, -0.094)):
        k.lathe("cloth_cream", [(0.172, 0.000), (0.178, 0.006), (0.135, -0.004), (0.090, 0.006), (0.087, 0.060), (0.068, 0.090), (0.0, 0.098)], 16, wob=0.03, edge=[0.8, 0, 0, 0, 0.3, 0])
        k.lathe("cloth_turquoise", [(0.0945, 0.006), (0.0945, 0.034), (0.088, 0.036)], 16, wob=0.03)
        k.sweep("cloth_turquoise", [(0.070, 0.066, 0.020), (0.110, 0.105, 0.012), (0.150, 0.150, -0.030), (0.158, 0.168, -0.100)], [(-0.011, -0.001), (0.011, -0.001), (0.011, 0.001), (-0.011, 0.001)], Z, [0.8, 1.0, 1.1, 1.2], chamfers=False)


def sunflower(k, foot, head, look, r=0.068):
    """One flower of the still life: mustard petals, a dark heart, a teal stem."""
    foot, head, look = Vector(foot), Vector(head), Vector(look).normalized()
    k.tube("paint_teal", [foot, foot.lerp(head, 0.6) + Vector((0, 0.006, 0.008)), head - look * 0.004], [0.0045, 0.004, 0.0035], 4, caps=False)
    n = 11
    with k.at(M=Matrix.Translation(head) @ look.to_track_quat("Z", "Y").to_matrix().to_4x4()):
        star = [((r * rr(0.92, 1.10) if i % 2 == 0 else r * 0.60) * math.cos(TAU * i / (2 * n)), (r * rr(0.92, 1.10) if i % 2 == 0 else r * 0.60) * math.sin(TAU * i / (2 * n)), 0.010 if i % 2 == 0 else 0.0) for i in range(2 * n)]
        for _ in range(2):                                                    # the flat star that was here before: whatever comes after it keeps its random numbers
            paint(Kit(), "mustard", star + [(0, 0, 0.0)], [(0, 1, 2 * n)])
        with own_dice(foot.x, foot.y, head.z) as dice:                        # two rounds of petals, rounded, each for itself, the inner ones standing up
            for m, far, up, tilt in ((11, 1.06, 0.004, 0.0), (9, 0.82, 0.010, 0.5)):
                vs, fs = [], []
                for i in range(m):
                    a, w, q, b = TAU * (i + tilt + dice.uniform(-0.12, 0.12)) / m, math.pi / m * 1.08, r * far * dice.uniform(0.90, 1.06), len(vs)
                    h = up + dice.uniform(-0.003, 0.004)
                    vs += [pol(r * 0.30, a - w * 0.7, up), pol(r * 0.30, a + w * 0.7, up), pol(q * 0.72, a - w, h + 0.003), pol(q * 0.70, a, h + 0.0075), pol(q * 0.72, a + w, h + 0.003), pol(q * 1.02, a - w * 0.15, h + 0.001), pol(q * 1.02, a + w * 0.15, h + 0.001)]
                    fs += [(b, b + 3, b + 2), (b, b + 1, b + 3), (b + 1, b + 4, b + 3), (b + 2, b + 3, b + 5), (b + 3, b + 6, b + 5), (b + 3, b + 4, b + 6)]
                bright = [paint(k, "mustard", vs, fs)]
                if tilt == 0.0:
                    bright.append(paint(k, "mustard", [Vector(p) - Z * 0.0012 for p in vs], [f[::-1] for f in fs]))
                for q in bright:                                              # thin petals: they never lie in the full shade of each other
                    q.data.attributes.new("lift", "FLOAT", "POINT").data.foreach_set("value", np.array([0.62, 0.62, 0.85, 0.85, 0.85, 1.0, 1.0] * m, dtype=np.float32))
        k.lathe("wood_dark", [(r * 0.40, 0.001), (r * 0.40, 0.010), (r * 0.30, 0.0165), (0, 0.0145)], 10, edge=[0, 0.7, 0.2])


# ------------------------------------------------------------------ home_ines
def home_ines():
    H = Home("home_ines", "c", curtain="cloth_turquoise", tie="cloth_cream", timber="paint_teal", frame="wood", rod="wood_dark", joists=4, girder=False, curtains={1: "short", 2: "short", 3: "tied", 4: None, 5: "short"})
    over_the_sill(H, "cloth_turquoise")
    k, F = H.k, H.F
    easel(H, -0.80, 1.18, 0.16)
    with k.at(M=H.floor(-0.88, 1.13, 0.10)):
        drop_cloth(k)
    W = H.windows[3][1]
    suncatcher(H, W)
    H.spot("suncatcher", W @ Vector((0.0, -0.255, H.windows[3][2][1] - 0.33)), facing=(0, -1))
    with k.at(M=W):                                                         # three bottles that drink the light
        glass_lathe(k, "turquoise", [(0.036, 0.0), (0.042, 0.010), (0.042, 0.095), (0.020, 0.130), (0.014, 0.185), (0.018, 0.192)], (-0.300, -0.120, -0.008), 9)
        glass_lathe(k, "coral", [(0.030, 0.0), (0.050, 0.030), (0.046, 0.062), (0.016, 0.092), (0.014, 0.125), (0.019, 0.132)], (-0.195, -0.150, -0.008), 9)
        glass_lathe(k, "mustard", [(0.030, 0.0), (0.033, 0.008), (0.033, 0.135), (0.013, 0.162), (0.013, 0.215), (0.017, 0.221)], (0.310, -0.115, -0.008), 9)

    # canvases on a low bench, one behind the other
    B, bh = H.wall("right", y=-0.10), 0.42
    with k.at(M=B):
        k.box("wood", (1.16, 0.40, 0.045), (0, -0.20, bh - 0.0225), (0, 0.004, 0), 0.012, ("+y",), jit=0.004, grain=X)
        for x in (-1, 1):
            k.box("wood", (0.050, 0.34, bh - 0.045), (x * 0.49, -0.19, 0), (0, x * 0.04, 0), 0.010, ("-z", "+z"), base=True, jit=0.004, grain=Z)
        k.beam("wood", (-0.47, -0.19, 0.325), (0.47, -0.19, 0.330), 0.035, 0.060, c=0.008, caps=False)
        for j, row in enumerate(((0.05, 0.145, 0.235, 0.330, 0.425), (0.100, 0.192, 0.285, 0.375), (0.150, 0.240))):          # wood for the stove, kept dry below the pictures
            for x in row:
                r = rr(0.040, 0.047)
                p, q = Vector((x, rr(-0.375, -0.350), 0.046 + j * 0.079)), Vector((x + rr(-0.01, 0.01), -0.045, 0.046 + j * 0.079))
                k.tube("wood_dark", [p, q], r, 7, caps=False)
                disc(k, "wood", r * 0.98, tuple(p - Y * 0.001), 7)
        for x, to in ((-0.425, -0.300), (0.415, 0.240)):                    # two posts with pegs: a canvas that is tipped forward 44 degrees comes to lie on them
            k.beam("wood", (x, -0.366, bh - 0.01), (x, -0.424, bh + 0.262), 0.036, 0.036, up=X, c=0.007, taper=0.86)
            p, q = Vector((x, -0.417, bh + 0.214)), Vector((to, -0.415, bh + 0.210))
            k.tube("wood_dark", [p, q], [0.0105, 0.0090], 6)
    H.solid((1.18, 0.42, 0.46), (0, -0.21, 0), M=B)
    tilt = 0.25
    for i, (name, dx, turn) in enumerate((("lanterns", -0.030, 0.012), ("windmill", 0.035, -0.020), ("lighthouse", -0.045, 0.016), ("heart_tree", 0.020, 0.0))):
        Q = B @ Matrix.Translation((dx, -0.255 + 0.040 * i, bh + 0.001)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(-tilt, 4, "X")
        c = H.part(f"canvas_{i + 1}", Q @ Vector())
        with c.at(M=Q):
            canvas(c, name, 0.62, 0.44)
        if i == 0:
            H.spot("canvases", Q @ Vector((0, -0.022, 0.22)), facing=Q.to_3x3() @ FRONT)

    # the paint: three pots on the floor, two on the stool
    S = H.floor(0.18, 1.18, 0.3)
    with k.at(M=S):
        stool(k, 0.50, 0.205, "wood")
        for i, (c, x, y, r) in enumerate((("teal", 0.02, 0.02, 0.070), ("coral", 0.105, -0.095, 0.052), ("mustard", -0.125, -0.055, 0.050), ("plum", 0.035, 0.135, 0.044), ("turquoise", -0.035, -0.135, 0.046), ("teal", 0.158, 0.035, 0.028), ("white", 0.035, -0.055, 0.034), ("coral", -0.150, 0.045, 0.026),
                                          ("mustard", 0.120, 0.105, 0.030), ("turquoise", -0.050, 0.150, 0.026), ("plum", -0.095, -0.120, 0.020), ("coral", -0.055, -0.030, 0.026), ("white", -0.110, 0.100, 0.018))):
            splash(k, c, x, y, r, 0.5010 + 0.0006 * i, 8, 1 if i > 4 else 0)
        for c, a, z0, L in (("coral", -0.75, 0.482, 0.105), ("teal", -1.9, 0.480, 0.070), ("mustard", -2.7, 0.481, 0.090), ("turquoise", -1.25, 0.481, 0.050)):      # it ran over the edge
            q = 0.2085
            paint(k, c, [pol(q, a - 0.075, z0 + 0.016), pol(q, a + 0.075, z0 + 0.016), pol(q, a + 0.045, z0 - L * 0.6), pol(q, a + 0.055, z0 - L * 0.9), pol(q, a, z0 - L), pol(q, a - 0.055, z0 - L * 0.9), pol(q, a - 0.045, z0 - L * 0.6)][::-1], [tuple(range(7))[::-1]])
    H.solid((0.36, 0.36, 0.50), (0.18, 1.18, 0), 0.3)
    where = {"coral": (-0.20, 0.80, F), "mustard": (-0.02, 0.70, F), "teal": (1.40, 0.72, F), "plum": S @ Vector((-0.07, 0.075, 0.502)), "white": S @ Vector((0.085, 0.03, 0.502))}
    for i, (c, at) in enumerate(where.items()):
        pot = H.part(f"paint_pot_{i + 1}", at)
        with pot.at(at, (0, 0, (0.3, 1.2, -0.6, 2.0, 0.1)[i]), (1.0, 0.92, 1.08, 0.86, 0.94)[i]):
            paint_pot(pot, c, "metal_iron" if i % 2 == 0 else "clay", stick=(0.05, 0.03, 0.15) if i == 2 else None)
            if i == 1:
                brush(pot, (-0.060, 0.0, 0.112), (1, 0.15, 0.03), "mustard", 0.22, 0.006)
    for i, (c, x, y, r) in enumerate((("coral", -0.26, 0.42, 0.215), ("teal", 1.10, 0.55, 0.185))):
        puddle(k, c, x, y, r, F)
        h = CHART[c][2]
        H.spot(f"puddle_{i + 1}", (x, y, F + 0.005), 0, r, *(round(int(h[q:q + 2], 16) / 255, 3) for q in (1, 3, 5)))
    with k.at(M=H.floor(0, 0)):
        for c, x, y, r in (("mustard", 0.12, 0.36, 0.034), ("plum", -1.28, 0.42, 0.030), ("white", -0.72, 0.16, 0.036), ("coral", 0.06, 0.18, 0.026), ("mustard", -0.98, 0.50, 0.026), ("teal", 0.78, 0.30, 0.030),
                            ("turquoise", 0.55, 0.88, 0.040), ("plum", 0.52, 0.10, 0.022), ("white", 0.90, 1.10, 0.030), ("coral", 0.86, 0.80, 0.020), ("turquoise", -1.10, 0.10, 0.020)):
            splash(k, c, x, y, r)
        way = [Vector(p) for p in ((-0.95, 0.56), (-0.85, -0.42), (0.42, -0.62), (0.78, 1.12))]       # somebody went from the easel to the window without looking down
        at = lambda t: way[0] * (1 - t) ** 3 + way[1] * 3 * t * (1 - t) ** 2 + way[2] * 3 * t * t * (1 - t) + way[3] * t ** 3
        line, L = [at(i / 80) for i in range(81)], [0.0]
        for p, q in zip(line, line[1:]):
            L.append(L[-1] + (q - p).length)
        steps = int(L[-1] / 0.27)
        for i in range(steps):
            j = next(n for n, v in enumerate(L) if v >= i * 0.27)
            d = (line[min(j + 1, 80)] - line[max(j - 1, 0)]).normalized()
            p = line[j] + Vector((-d.y, d.x)) * (0.070 if i % 2 else -0.070)
            print_of_shoe(k, "turquoise", p.x, p.y, math.atan2(d.y, d.x), i % 2 == 1, 0.95, 1.0 if i < 5 else 0.6 if i < 8 else 0.3)
    with k.at(M=H.wall("back", x=0.060)):                                   # where a colour is tried before it may go on the canvas
        for c, x, z, L, w, a in (("coral", -0.050, 1.60, 0.150, 0.032, 0.16), ("mustard", 0.085, 1.555, 0.110, 0.028, -0.20), ("teal", -0.045, 1.510, 0.165, 0.034, 0.06), ("turquoise", 0.075, 1.445, 0.120, 0.030, 0.22), ("plum", -0.070, 1.420, 0.105, 0.032, -0.12),
                                  ("white", 0.030, 1.350, 0.140, 0.028, 0.10), ("coral", -0.085, 1.290, 0.080, 0.024, 0.30), ("mustard", 0.070, 1.265, 0.095, 0.026, -0.08)):
            stroke(k, c, x, z, L, w, a)

    # work table under the left window: brushes, palette, two cups, one of them is the tea
    T_ = H.wall("left", y=-0.17)
    with k.at(M=T_):
        with k.at((0, -0.235, 0)):
            table(k, 0.92, 0.42, 0.74, "wood", boards=2, leg=0.030)
            jar(k, (-0.31, 0.03, 0.74), 0.050, 0.125, "clay", ((0.4, 0.22, 0.25, "coral"), (2.2, 0.30, 0.23, "teal"), (3.9, 0.25, 0.27, "mustard"), (5.2, 0.34, 0.24, "white")))
            jar(k, (-0.19, 0.10, 0.74), 0.040, 0.095, "metal_brass", ((1.0, 0.28, 0.22, "plum"), (4.0, 0.22, 0.24, "turquoise")))
            with k.at((0.04, -0.05, 0.7405), (0, 0, 0.35)):
                palette(k)
            for x, y, c, t in ((0.29, 0.07, "plum", 0.5), (0.375, -0.07, "turquoise", 2.4)):
                cup(k, "clay", 0.040, 0.074, None, 1, (x, y, 0.74), t, chip=x > 0.3)
                paint(k, c, [(x + math.cos(TAU * i / 10) * 0.034, y + math.sin(TAU * i / 10) * 0.034, 0.74 + 0.058) for i in range(10)], [tuple(range(10))])
            splash(k, "coral", -0.12, -0.13, 0.026, 0.7412)
            splash(k, "mustard", 0.21, -0.13, 0.020, 0.7412)
    H.solid((0.94, 0.46, 0.74), (0, -0.235, 0), M=T_)

    with k.at(M=H.windows[4][1]):                                           # and a still life that waits for its turn
        jug(k, "clay", 0.78, (0.150, -0.130, -0.008), 0.5)
        for foot, head, look in (((0.150, -0.130, 0.10), (0.085, -0.165, 0.330), (-0.3, -1.0, 0.25)), ((0.155, -0.125, 0.10), (0.205, -0.180, 0.285), (0.45, -1.0, 0.10)), ((0.150, -0.130, 0.10), (0.170, -0.120, 0.400), (0.1, -1.0, 0.45))):
            sunflower(k, foot, head, look)

    # the stove for the winter
    V = H.wall("right", y=-1.26)
    with k.at(M=V):
        glow = stove(k)
        cup(k, "clay", 0.042, 0.078, None, 1, (0.09, -0.36, 0.560), 0.8)
    H.lamp(V @ glow)
    H.solid((0.62, 0.58, 1.00), (0, -0.29, 0), M=V)

    # the boots that made those footprints dry beside the stove
    with k.at(M=H.floor(1.33, -0.80, -math.pi / 2 + 0.25)):
        boots(k, s=0.86, mat="clay", sole="cloth_turquoise", cuff="cloth_cream", fallen=True)
    H.solid((0.34, 0.30, 0.38), (1.36, -0.80, 0))   # higher than it looks: it was a step up to the bench

    # rolled canvases in a crate behind the door
    with k.at(M=H.floor(-1.63, -1.60, 0.12)):
        crate(k, (0.34, 0.34, 0.36), (0, 0, 0), mat="wood")
        for x, y, L, r, lean, a in ((-0.08, 0.06, 0.86, 0.036, 0.10, 2.5), (0.07, 0.07, 0.74, 0.030, 0.13, 0.7), (-0.05, -0.07, 0.66, 0.033, 0.12, 4.0), (0.08, -0.05, 0.94, 0.028, 0.07, 1.2)):
            d = pol(math.sin(lean), a, math.cos(lean))
            p = Vector((x, y, 0.03))
            k.tube("cloth_cream", [p, p + d * L], r, 9, caps=False)
            k.tube("cloth_cream", [p + d * L, p + d * (L - 0.10)], r * 0.86, 9, caps=False)
            m = p + d * L * 0.62
            k.tube(("cloth_turquoise"), [m - d * 0.012, m + d * 0.012], r * 1.06, 9, caps=False)
    H.solid((0.38, 0.38, 0.80), (-1.63, -1.60, 0), 0.12)

    with k.at(M=H.wall("left", y=-0.985, z=1.66)):
        smock(k)
    with k.at(M=H.wall("left", y=-1.50, z=1.24)):
        pigments(k)
    R = H.wall("right", y=1.30)
    for i, (w, h, x, foot, turn) in enumerate(((0.74, 0.92, -0.03, 0.215, 0.02), (0.56, 0.66, 0.14, 0.300, -0.03))):
        with k.at(M=R @ Matrix.Translation((x, -foot, 0.002)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation((-0.205, -0.240)[i], 4, "X") @ Matrix.Rotation(math.pi, 4, "Z")):
            canvas(k, "colours", w, h, 0.026)
            k.beam("wood", (-w / 2 + 0.03, 0.004, h * 0.52), (w / 2 - 0.03, 0.004, h * 0.52), 0.040, 0.012, c=0.003, caps=False)
    H.solid((0.90, 0.32, 0.92), (0.03, -0.16, 0), M=R)

    # pictures on the walls
    def hang(wall, name, w, h, z, frame=None, wide=0.040, turn=0.0, **at):
        M = H.wall(wall, z=z, **at)
        with k.at(M=M):
            if frame:
                framed(k, w, h, frame, wide, 0.030, picture=("paintings_ines", ines(name, w / h)), turn=turn)
            else:
                with k.at((0, -0.004, 0), (0, turn, 0)), k.at((0, 0, -h / 2)):
                    canvas(k, name, w, h, 0.026, back=False)
    hang("back", "whale_face", 0.62, 0.413, 2.08, "wood_dark", 0.045, 0.012, x=-1.28)
    hang("back", "falls", 0.62, 0.413, 2.10, None, turn=-0.015, x=-0.28)
    hang("right", "gate", 0.62, 0.413, 1.66, "wood", 0.050, -0.012, y=1.28)
    hang("right", "beach", 0.30, 0.20, 1.27, None, turn=0.03, y=1.46)
    hang("right", "bell", 0.30, 0.20, 1.28, "metal_brass", 0.024, 0.0, y=1.08)
    hang("left", "harbour", 0.62, 0.413, 1.87, "wood_dark", 0.045, 0.010, y=-1.42)
    hang("left", "meadow", 0.30, 0.20, 1.80, "wood", 0.028, -0.02, y=1.22)
    hang("left", "colours", 0.30, 0.20, 1.50, None, turn=0.04, y=1.18)
    hang("left", "lake", 0.30, 0.20, 1.20, "wood", 0.026, 0.02, y=1.24)
    hang("front", "spring", 0.30, 0.20, 1.62, "metal_brass", 0.022, 0.02, x=0.78)
    c = hanging_lamp(k, (0.20, -0.10, H.T), 0.26, shade="metal_iron", metal="metal_brass", cord="wood_dark", r=0.20)
    H.lamp(c)
    H.done(views=[("door", (0.0, -1.75, 1.95), (0.0, 1.2, 1.20), 16), ("easel", (-0.45, -0.30, 1.90), (-0.80, 1.2, 1.45), 22), ("corner", (-1.05, 0.35, 1.75), (-1.15, 1.2, 1.30), 26), ("sun", (0.70, 0.35, 1.95), (0.86, 1.85, 1.85), 26),
                  ("canvases", (0.45, -0.10, 1.75), (1.75, -0.10, 0.95), 24), ("floor", (0.35, -0.75, 2.05), (0.0, 0.75, 0.45), 22), ("table", (-0.75, 0.10, 1.75), (-1.75, -0.05, 1.05), 24), ("stove", (0.0, -0.45, 1.75), (1.65, -1.35, 1.0), 22), ("right", (-0.9, 0.0, 1.8), (1.8, 0.8, 1.2), 20), ("left", (0.6, -0.5, 1.8), (-1.8, -1.0, 1.4), 24), ("hat", (0.20, 0.10, 1.95), (-0.55, 1.6, 1.95), 30), ("boots", (0.35, -0.35, 1.45), (1.45, -0.85, 0.45), 32), ("ledge", (-0.25, 0.35, 1.60), (-0.45, 1.15, 1.15), 32)])


# ------------------------------------------------------------------ preview of the coloured glass: paint of the chart that lets light through
_dress = home_shell.dress


def dress(m):
    if m.name != "glass_colour" or m.get("dressed"):
        return _dress(m)
    m["dressed"] = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    file = os.path.join(sw.ROOT, "Assets", "Art", "Textures", "Materials", "paintings_ines_a.png")
    if os.path.exists(file):
        uv, tex = nt.nodes.new("ShaderNodeUVMap"), nt.nodes.new("ShaderNodeTexImage")
        uv.uv_map, tex.image = "UVMap", bpy.data.images.load(file, check_existing=True)
        tex.image.alpha_mode = "CHANNEL_PACKED"
        nt.links.new(uv.outputs[0], tex.inputs[0])
        nt.links.new(tex.outputs[0], bsdf.inputs["Base Color"])
        nt.links.new(tex.outputs[0], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 0.45
    bsdf.inputs["Roughness"].default_value = 0.08


home_shell.dress = dress


# ------------------------------------------------------------------ soft shadows of things that will be gone
_shade = sw.bake


def shade(objs, *a, **k):
    """The keepsakes are hidden until the player has earned them and the bed gets unmade: what stands below them must not keep their shadow."""
    leaving = [o for o in objs if o.name.startswith(("keep_", "bed_"))]
    _shade([o for o in objs if o not in leaving], *a, **k)
    if leaving:
        _shade(leaving, *a, **k)


sw.bake = shade

HOMES = {f.__name__: f for f in (home_yours, home_juno, home_ines)}
if __name__ == "__main__":
    sw.build(HOMES)
