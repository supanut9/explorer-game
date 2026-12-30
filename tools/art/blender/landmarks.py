"""Stillwind landmarks: bell shrine, sluice, capstan, chime stones, wind compass, piers, bridges, ruins, hot spring.

    blender -b --factory-startup -t 4 -P tools/art/blender/landmarks.py -- bell_shrine sluice
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import swlib as sw
from arch_parts import *
from arch_parts import done as finish_kit
from arch_parts import noise

GROUP = "Landmarks"
sw.PALETTE.update({"nest_floor": "#8E6A42", "nest_moss": "#5E7D34", "petal_gold": "#E6B23C", "petal_rust": "#C4602E", "petal_leaf": "#A9B84A"})  # the balcony of the Heart Tree


# ------------------------------------------------------------------ shared by the landmarks
def corner(ap, i, n=8, z=0.0, face=-math.pi / 2):
    """Corner i of an n-sided platform whose side i looks along face + i * 360 / n. ap: distance of the flat sides."""
    return pol(ap / math.cos(math.pi / n), face + TAU * (i - 0.5) / n, z)


def tier(k, mat, ap0, ap1, z0, z1, n=8, per=4, bev=0.05, jit=0.012, skip=("-z", "+y"), flat=()):
    """One step of a many-sided platform: a ring of blocks from the outer face at ap0 in to ap1."""
    for i in range(n):
        a, b, c, d = corner(ap0, i, n), corner(ap0, i + 1, n), corner(ap1, i, n), corner(ap1, i + 1, n)
        cuts = [0.0] + [(j + rr(-0.17, 0.17)) / per for j in range(1, per)] + [1.0]
        for s, t in zip(cuts, cuts[1:]):
            top, out, cs = z1 + rr(-jit, jit), 1 + rr(-0.003, 0.003), []
            for e in range(8):
                f = t - 0.002 if e & 1 else s + 0.002
                p = c.lerp(d, f) if e & 2 else a.lerp(b, f) * out
                cs.append(Vector((p.x, p.y, top if e & 4 else z0)))
            k.hexa(mat, cs, bev * rr(0.8, 1.2), skip, b - a, flat=flat)


def wedge(k, mat, r0, r1, a0, a1, z0, z1, bev=0.035, skip=("-z",), jit=0.0, rnd=None, flat=()):
    """Block of a round ring between radius r0 and r1 and angles a0 < a1."""
    cs = []
    for e in range(8):
        cs.append(pol((r0 if e & 2 else r1) + rr(-jit, jit), a1 if e & 1 else a0, (z1 if e & 4 else z0) + (rr(-jit, jit) * 0.6 if e & 4 else 0)))
    k.hexa(mat, cs, bev, skip, pol(1, (a0 + a1) / 2 + math.pi / 2), rnd, flat=flat)


def paving(k, mat, r0, r1, n, z, h=0.05, bev=0.03, shift=0.0, jit=0.012, gap=0.008, rnd=None):
    """Ring of flat slabs."""
    cuts = [TAU * (i + shift + rr(-0.1, 0.1)) / n for i in range(n)]
    cuts.append(cuts[0] + TAU)
    for a, b in zip(cuts, cuts[1:]):
        m, g = (a + b) / 2, gap / max(r0, 0.2)
        arc = [a + g, m, b - gap / r1] if (b - a) * r1 > 0.6 else [a + g, b - gap / r1]
        inner = [pol(r0 + gap, b - g, z), pol(r0 + gap, a + g, z)] if r0 > 0.05 else [Vector((0, 0, z))]
        k.plate(mat, [pol(r1 - gap, q, z) for q in arc] + inner, Z, h + rr(-jit, jit), bev, False, pol(1, m + math.pi / 2), rnd)


def streamer(k, at, w, L, mat, out=(0, -1, 0), tail=0.22, wave=0.05, stick="wood_dark", n=6):
    """Long swallow-tailed pennant hanging from a short stick, free end swaying."""
    at, out = Vector(at), Vector(out).normalized()
    right, ph = Z.cross(out), rr(0, 6)

    def f(h):
        def g(u, v):
            d = 1 - v
            s = u * 2 - 1
            return at + right * s * w / 2 * (1 - 0.12 * d) - Z * (L * d - tail * (1 - abs(s)) * d ** 4) + out * (h + wave * d * math.sin(d * 5 + ph + s * 0.5))
        return g
    sway = lambda u, v: (1 - v) ** 1.4
    k.grid(mat, f(0.003), 2, n, Z, sway=sway)
    k.grid(mat, f(0.0), 2, n, Z, flip=True, sway=sway)
    if stick:
        k.beam(stick, at - right * (w / 2 + 0.07) + Z * 0.015, at + right * (w / 2 + 0.07) + Z * 0.015, 0.05, ends=0.01)


def wind_chime(k, at, s=1.0, tail="cloth_coral"):
    """Brass tubes under a wooden disc, with a cloth tag that catches the wind."""
    with k.at(at, (0, 0, rr(0, 1)), s):
        k.tube("rope", [(0, 0, 0.02), (0, 0, -0.2)], 0.014, 4, caps=False)
        k.lathe("wood", [(0, -0.245), (0.13, -0.24), (0.14, -0.21), (0.03, -0.185), (0, -0.18)], 8, edge=[0, 0.8, 0.2, 0])
        for i in range(4):
            a, L = TAU * i / 4, 0.26 + 0.09 * i
            p = pol(0.088, a)
            k.tube("metal_brass", [p - Z * 0.235, p - Z * (0.255 + L)], 0.036, 6, sway=lambda f: 0.12 + 0.2 * f)
        k.tube("rope", [(0, 0, -0.24), (0, 0, -0.8)], 0.009, 3, caps=False, sway=lambda f: 0.12 + 0.4 * f)
        a, b = Vector((-0.11, 0, 0)), Vector((0.11, 0, 0))
        vs = [a - Z * 0.78, b - Z * 0.78, b - Z * 1.02, -Z * 1.1, a - Z * 1.02]
        for y, o in ((-0.001, 1), (0.001, -1)):
            k.poly(tail, [v + Y * y for v in vs], [(4, 3, 2, 1, 0)[::o]], Z, sway=[0.5, 0.5, 0.95, 1, 0.95])


def cushion(k, at, r, up=(0, 0, 1), flat=0.42, mat="moss", n=8):
    """Moss pad."""
    with k.at(at, Vector(up).normalized().to_track_quat("Z", "Y").to_euler(), (r * rr(0.9, 1.25), r * rr(0.8, 1.1), r * flat)):
        k.lathe(mat, [(0, -0.75), (1.0, -0.4), (0.92, 0.4), (0.52, 0.86), (0, 1)], n, wob=0.55)


def skin(k):
    """Ray-cast surface of everything that is in the kit so far."""
    vs, fs = [], []
    for o in k.objs:
        n = len(vs)
        vs += [o.matrix_world @ v.co for v in o.data.vertices]
        fs += [[n + i for i in p.vertices] for p in o.data.polygons]
    for b in k.bag.values():
        n = len(vs)
        vs += [Vector(v) for v in b["v"]]
        fs += [[n + i for i in f] for f in b["f"]]
    return BVHTree.FromPolygons(vs, fs)


def pad(k, at, r):
    """Order a moss pad. It is laid over whatever is there once everything else is built."""
    k.__dict__.setdefault("pads", []).append((k.M @ Vector(at), r))


def drape(k, n=9):
    """Lay the ordered moss pads: they follow the stone below them and hang down over its edges."""
    pads = k.__dict__.pop("pads", [])
    if not pads:
        return
    stone = skin(k)

    def height(p, top):
        hit = stone.ray_cast(Vector((p.x, p.y, top)), -Z)
        return hit[0].z if hit[0] is not None else -99.0

    for c, r in pads:
        z0, t = height(c, c.z + 0.45), min(0.3 * r, 0.085)
        if z0 < c.z - 0.7:
            continue
        turn, sx, sy, rows = rr(0, TAU), rr(0.95, 1.25), rr(0.8, 1.05), ([], [], [])
        for i in range(n):
            a = turn + TAU * i / n
            d = Vector((math.cos(a) * sx, math.sin(a) * sy, 0))
            reach = r * d.length * rr(0.75, 1.15)
            d.normalize()
            line, step, edge = [z0], reach / 12, None
            for j in range(1, 13):                                         # walk outwards until the stone ends or rises
                h = height(c + d * step * j, line[-1] + 0.45)
                if h > line[-1] + 0.1:
                    reach = step * (j - 0.5)
                    break
                if h < line[-1] - max(0.09, step * 2):
                    edge = step * (j - 0.5)
                    break
                line.append(h)
            for row, q, up in zip(rows, (0.55, 0.92, 1.0), (0.85, 0.5, -0.3)):
                q *= reach
                if edge is not None and q > edge:
                    v = c + d * (edge + t * (0.5 if up > 0 else -0.35))
                    v.z = line[-1] - (q - edge) * 0.85
                else:
                    f = min(q / step, len(line) - 1)
                    v = c + d * q
                    v.z = lerp(line[int(f)], line[min(int(f) + 1, len(line) - 1)], f % 1) + t * up
                row.append(v)
        crown = c.copy()
        crown.z = z0 + t
        vs = [crown] + rows[0] + rows[1] + rows[2]
        fs = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
        fs += [(1 + j * n + i, 1 + (j + 1) * n + i, 1 + (j + 1) * n + (i + 1) % n, 1 + j * n + (i + 1) % n) for j in range(2) for i in range(n)]
        k.poly("moss", vs, fs)


def done(name, group, kit, children=None, **kw):
    drape(kit)
    return finish_kit(name, group, kit, children, **kw)


def tuft(k, at, n=5, L=0.3, mat="leaf_prop"):
    """A few broad blades growing out of a joint."""
    at = Vector(at)
    for i in range(n):
        a = TAU * i / n + rr(-0.4, 0.4)
        k.leaf(mat, at, pol(0.55, a, 1), pol(-1, a, 0.6), L * rr(0.7, 1.15), L * 0.3, (0.0, 0.7))


# ------------------------------------------------------------------ bell_shrine
def bell_shrine():
    k, bell, strike = Kit(), Kit(), Kit()
    F, P = 0.6, 2.35                                                       # platform height, post offset
    # platform: three steps all the way round
    for i, (a, b) in enumerate(((5.0, 4.5), (4.62, 4.1), (4.24, 3.62))):
        tier(k, "stone", a, b, -0.5 if i == 0 else 0.2 * i - 0.12, 0.2 * (i + 1), per=(5, 4, 4)[i], bev=0.045, skip=("-z", "+y") if i < 2 else ("-z",), flat=() if i < 2 else ("+y",))
    k.poly("stone_dark", [corner(3.66, i, z=F - 0.05) for i in range(8)], [tuple(range(8))], X)
    for i in range(8):                                                     # floor: dark band, two rings of slabs
        q = lambda ap, f: corner(ap, i, z=F - 0.055).lerp(corner(ap, i + 1, z=F - 0.055), f)
        for r0, r1, n, m in ((3.44, 3.62, 2, "stone_dark"), (2.4, 3.44, 3, "stone"), (1.3, 2.4, 2, "stone")):
            for j in range(n):
                a, b = j / n + 0.004, (j + 1) / n - 0.004
                k.plate(m, [q(r1 - 0.006, a), q(r1 - 0.006, b), q(r0 + 0.006, b), q(r0 + 0.006, a)], Z, 0.055 + rr(-0.008, 0.008), 0.025, False, q(1, 1) - q(1, 0))
    k.plate("stone", [corner(1.29, i, z=F - 0.055) for i in range(8)], Z, 0.06, 0.03, False)
    for i in range(4):                                                     # wind swirls set into the floor around the bell
        with k.at((0, 0, F + 0.006), (0, 0, TAU * i / 4 + 0.25)):
            relief(k, "stone_dark", [Vector((x + 0.3, -1.95 + z, 0)) for x, z in breeze(0.3, 1.15, 1.35, n=14)], Z, 0.1, 0.012)
    k.tally("platform")

    # posts, two levels of beams
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = Vector((sx * P, sy * P, F))
            k.box("stone", (1.0, 1.0, 0.24), p + Z * 0.1, (0, 0, rr(-0.03, 0.03)), 0.06, ("-z",), jit=0.015)
            k.lathe("stone", [(0.47, 0.2), (0.47, 0.3), (0.38, 0.42), (0.28, 0.43)], 12, p, edge=[0, 0.9, 0.2])
            k.lathe("wood", [(0.315, 0.4), (0.295, 1.3), (0.28, 2.3), (0.265, 3.62)], 12, p, wob=0.05)
            for z, m, r in ((0.52, "metal_brass", 0.33), (2.42, "metal_brass", 0.292)):
                k.lathe(m, [(r - 0.02, z - 0.07), (r + 0.012, z - 0.06), (r + 0.012, z + 0.06), (r - 0.02, z + 0.07)], 12, p, edge=[0.7, 0, 0.7])
            for j in range(3):
                k.ring("rope", 0.315, 0.05, p + Vector((0, 0, 1.42 + j * 0.092)), (rr(-0.03, 0.03), rr(-0.03, 0.03), 0), 10, 4)
            for d in (Vector((-sx, 0, 0)), Vector((0, -sy, 0))):           # knee braces
                h = 3.28 if d.x else 3.5
                a, b = p + d * 0.2 + Z * 1.95, Vector((p.x, p.y, h)) + d * 1.08
                k.beam("wood_dark", a, b, 0.19, 0.2, up=Z - d, n=4, bow=0.13)
    for s in (-1, 1):
        k.beam("wood_dark", (-P - 0.62, s * P, 3.42), (P + 0.62, s * P, 3.42), 0.27, 0.36, n=3, wob=0.01, ends=0.06)
        k.beam("wood_dark", (s * P, -P - 0.62, 3.66), (s * P, P + 0.62, 3.66), 0.27, 0.34, n=3, wob=0.01, ends=0.06)
        k.beam("wood", (-P - 0.95, s * P, 4.15), (P + 0.95, s * P, 4.15), 0.24, 0.24, ends=0.05)
        k.beam("wood", (s * P, -P - 0.95, 4.28), (s * P, P + 0.95, 4.28), 0.24, 0.2, ends=0.05)
        for x in (-1.45, 0, 1.45):                                         # short studs carry the upper ring
            k.box("wood", (0.24, 0.24, 0.5), (x, s * P, 3.82), bev=0.03, skip=("-z", "+z"))
            k.box("wood", (0.24, 0.24, 0.42), (s * P, x, 4.0), bev=0.03, skip=("-z", "+z"))
        for t in (-1, 1):                                                  # carved curls between the beams
            with k.at((t * 0.42, s * P, 3.6), scale=(t, 1, 1)):
                curl(k, "paint_teal", 0.5, 0.085, 0.09, n=10, stem=0.12, flat=True)
            with k.at((s * P, t * 0.42, 3.83), (0, 0, math.pi / 2), (t, 1, 1)):
                curl(k, "paint_teal", 0.36, 0.07, 0.09, n=9, stem=0.12, flat=True)
    k.beam("wood_dark", (-P - 0.42, 0, 3.62), (P + 0.42, 0, 3.62), 0.36, 0.44, n=4, bow=0.03, ends=0.07)
    for s in (-1, 1):
        k.box("wood", (0.09, 0.56, 0.12), (s * (P + 0.28), 0, 3.62), bev=0.02)                                      # wedges
        k.lathe("metal_iron", [(0.29, -0.06), (0.305, -0.05), (0.305, 0.05), (0.29, 0.06)], 4, (s * 0.34, 0, 3.635), (0, math.pi / 2, 0), math.pi / 4, math.pi / 4 + TAU, edge=[0.6, 0, 0.6])
    k.ring("metal_iron", 0.1, 0.034, (0, 0, 3.345), (math.pi / 2, 0, 0), 10, 6)
    k.ring("metal_iron", 0.075, 0.026, (0, -P, 3.23), (0, math.pi / 2, 0), 9, 6)
    k.tally("frame")

    # sweeping roof
    H = Hip(4, [(0.0, 6.2), (0.3, 5.88), (0.8, 5.36), (1.6, 4.86), (2.5, 4.47), (3.4, 4.18), (4.3, 4.02)], lift=0.62, wob=0.05, seed=3)
    hip_roof(k, H, "roof_teal", 0.8, 0.72, 0.08, top=0.35, t=0.13, cap=0.18, nu=8, nv=6)
    for i in range(4):
        for u in np.linspace(-0.84, 0.84, 7):                              # rafters fan out toward the corners
            vs = [lerp(H.V * 0.5, H.V - 0.07, j / 4) for j in range(5)]
            k.sweep("wood_dark", [H.p(i, u * H.half(v), v, -0.17) for v in vs], [(-0.055, 0.07), (-0.055, -0.06), (0.055, -0.06), (0.055, 0.07)], Z, open_back=True, chamfers=False)
        k.sweep("wood", [H.hip(i, lerp(H.V * 0.35, H.V + 0.12, j / 6), -0.21) for j in range(7)], [(-0.085, -0.1), (0.085, -0.1), (0.085, 0.1), (-0.085, 0.1)], Z, chamfers=False)
        g = -math.pi / 2 + TAU * (i + 0.5) / 4
        with k.at(H.hip(i, H.V + 0.02, 0.0), (0, 0, g)):
            with k.at((-0.05, 0, 0.0), (0, 0.72, 0), (-1, 1, 1)):
                curl(k, "wood", 0.95, 0.15, 0.13, n=12, stem=0.42)
        wind_chime(k, H.hip(i, H.V - 0.35, -0.3), 0.95, ("cloth_coral", "cloth_mustard", "cloth_coral", "cloth_mustard")[i])
    k.lathe("wood", [(0.42, 5.72), (0.36, 6.05), (0.2, 6.2), (0.26, 6.3), (0.17, 6.42), (0.1, 6.44)], 10, edge=[0, 0.6, 0, 0.6, 0.3])
    k.ball("metal_brass", 0.19, (0, 0, 6.56), sides=10, rings=7)
    with k.at((0, 0, 6.68)):
        curl(k, "metal_brass", 0.72, 0.09, 0.1, n=12)
    moss(k, lambda u, v, h: H.p(0, u, v, h), [(-3.0, H.V - 0.5, 0.34), (-2.55, H.V - 0.32, 0.2), (1.2, 2.6, 0.24)])
    moss(k, lambda u, v, h: H.p(1, u, v, h), [(2.2, H.V - 0.45, 0.3), (1.8, H.V - 0.3, 0.18)])
    k.tally("roof")

    # bell: origin at the hanging point
    hang = Vector((0, 0, 3.28))
    out = [(0.79, -1.99), (0.86, -1.94), (0.855, -1.84), (0.745, -1.62), (0.668, -1.3), (0.62, -0.95), (0.575, -0.64), (0.49, -0.44), (0.3, -0.33), (0.0, -0.29)]
    zs, rs = [p[1] for p in out], [p[0] for p in out]
    rb = lambda z: float(np.interp(z, zs, rs))
    with bell.at(hang):
        m = "metal_brass"
        bell.lathe(m, out, 26, edge=[0.9, 0.6] + [0] * 7, rnd=0.45)
        bell.lathe(m, [(0, -0.46), (0.36, -0.52), (0.48, -0.85), (0.55, -1.3), (0.66, -1.72), (0.79, -1.99)], 26, rnd=0.2)
        for z, d, h in ((-1.74, 0.03, 0.035), (-1.62, 0.022, 0.022), (-0.74, 0.03, 0.035), (-0.63, 0.02, 0.02)):
            bell.lathe(m, [(rb(z - h) - 0.004, z - h * 1.5), (rb(z - h) + d, z - h), (rb(z + h) + d, z + h), (rb(z + h) - 0.004, z + h * 1.5)], 26, edge=[0.7, 0, 0.7], rnd=0.5)
        for i in range(8):                                                 # studs on the shoulder
            bell.ball(m, 0.045, pol(rb(-0.52) + 0.01, TAU * i / 8, -0.52), sides=6, rings=4)
        for i in range(4):                                                 # wind swirls around the waist
            a0 = -math.pi / 2 + TAU * i / 4 + (0.0 if i else 0.0)
            for R, tail, dx, dz, w in ((0.2, 0.72, 0.24, -1.5, 0.075), (0.115, 0.42, -0.12, -1.18, 0.055)):
                pts, ups = [], []
                for x, z in breeze(R, tail, 1.45, n=15):
                    z += dz
                    a = a0 + math.pi / 4 + (x + dx) / rb(z)
                    pts.append(pol(rb(z) - 0.004, a, z))
                    ups.append(pol(1, a, 0.2))
                relief(bell, m, pts, ups, w, 0.032, 0.6, start=0.3)
        bell.lathe(m, [(0.2, 0.0), (0.17, 0.035), (0, 0.05)], 14, pol(rb(-1.4) - 0.012, -math.pi / 2, -1.4), (math.pi / 2 + 0.2, 0, 0), edge=[0.8, 0])     # where the log strikes
        bell.tube(m, [(0, math.cos(q) * 0.15, -0.16 + math.sin(q) * 0.165) for q in np.linspace(-0.9, math.pi + 0.9, 11)], 0.052, 7, up=X)
    # striker: log on a rope sling, origin at the top of the ropes
    top, zl = Vector((0, -P, 3.2)), -1.52
    with strike.at(top):
        y0, y1, r = -1.2, 1.33, 0.17
        strike.lathe("plank", [(0, y0), (r * 0.84, y0)], 11, (0, 0, zl), (-math.pi / 2, 0, 0))
        strike.lathe("bark_pale", [(r * 0.84, y0), (r, y0 + 0.05), (r * 1.03, 0.0), (r * 0.98, y1 - 0.3)], 11, (0, 0, zl), (-math.pi / 2, 0, 0), wob=0.12, edge=[0.8, 0, 0])
        strike.lathe("cloth_coral", [(r * 0.98, y1 - 0.3), (r * 1.08, y1 - 0.28), (r * 1.06, y1 - 0.05), (r * 0.8, y1), (0, y1 + 0.02)], 11, (0, 0, zl), (-math.pi / 2, 0, 0), edge=[0.4, 0, 0.6, 0])
        for y in (y1 - 0.31, y0 + 0.16):
            strike.lathe("metal_brass", [(r * 0.98, -0.045), (r * 1.13, -0.035), (r * 1.13, 0.035), (r * 0.98, 0.045)], 11, (0, y, zl), (-math.pi / 2, 0, 0), edge=[0.6, 0, 0.6])
        for y in (-0.66, 0.72):
            for d in (-0.035, 0.035):
                strike.ring("rope", r * 1.12, 0.034, (0, y + d, zl), (math.pi / 2, 0, 0), 10, 5)
            strike.tube("rope", [(0, y * 0.05, 0.02), (0, y * 0.5, zl * 0.47), (0, y, zl + r)], 0.032, 6, caps=False, up=X)
        strike.ball("rope", 0.065, (0, 0, -0.06), sides=7, rings=5)
        a = Vector((0, y0 + 0.16, zl - r))                                 # pull rope with a tassel
        strike.tube("rope", [a + Z * 0.05, a - Z * 0.3], 0.026, 5, caps=False, sway=lambda f: 0.5 * f)
        strike.lathe("cloth_mustard", [(0.0, -0.62), (0.075, -0.6), (0.055, -0.36), (0.05, -0.29), (0, -0.27)], 7, a, sway=lambda p: clamp(-p.z - 0.05) * 1.4, edge=[0, 0, 0.6, 0])
    k.tally("bell")

    # cloth, lamps, green
    for s in (-1, 1):
        streamer(k, (s * (P + 0.5), -P - 0.15, 3.24), 0.36, 1.35, "cloth_teal", wave=0.06)
        streamer(k, (s * (P + 0.5), P + 0.15, 3.24), 0.36, 1.2, "cloth_mustard", (0, 1, 0), wave=0.06)
        with k.at((s * P, -P - 0.27, 2.62)):
            wall_lantern(k, 1.1, out=0.4)
    for a, z in ((0.5, 0.2), (1.9, 0.4), (3.4, 0.2), (4.0, 0.6), (5.35, 0.4)):
        p = pol(4.62 - z * 1.9 + 0.35, a, z)
        cushion(k, p, rr(0.2, 0.32))
        cushion(k, p + pol(0.3, a + 1.6), rr(0.12, 0.18))
    for a in (0.25, 2.2, 3.9, 5.6):
        tuft(k, pol(5.05, a, -0.02), 5, 0.34)
    k.tally("trim")
    k.wobble(0.05, 0.35, 4, keep=lambda p: smooth(1.1, 2.4, abs(p.x)) * smooth(0.7, 1.5, p.z))
    done("bell_shrine", GROUP, k, {"bell": (bell, hang), "striker": (strike, top)}, ao_dist=1.8, views=[(-32, 12), (0, 3), (90, 6), (145, 24)])


# ------------------------------------------------------------------ sluice
def sluice():
    k, gate, shaft = Kit(), Kit(), Kit()
    W, T, D, top, ox = 6.0, 0.8, 0.8, 4.76, 1.75                           # half width, half thickness, depth, wall top, half opening
    for s in (-1, 1):                                                      # wings
        x0, x1 = (-W, -ox - 0.86) if s < 0 else (ox + 0.86, W)
        k.box("stone_dark", (x1 - x0 + 0.4, 2 * T - 0.18, top + D), ((x0 + x1) / 2 - s * 0.2, 0, (top - D) / 2), bev=0, skip=("-z",))
        with k.wall((x0, -T + 0.09), (x1, -T + 0.09)):
            stones(k, "stone", 0, x1 - x0, -D, top, 0.1, 0.95, 10, bev=0.055, sides=False)
        with k.wall((x1, T - 0.09), (x0, T - 0.09)):
            stones(k, "stone", 0, x1 - x0, -D, top, 0.1, 0.95, 10, bev=0.055, sides=False)
        e = s * W
        with k.wall((e, (0.09 - T) * s), (e, (T - 0.09) * s)):
            stones(k, "stone", 0, 2 * T - 0.18, -D, top, 0.08, 0.8, 10, bev=0.05, sides=False)
        # pier beside the opening, slightly proud, one big stone per course
        n, z = 9, -D
        for i in range(n):
            h = (top + D) / n
            d = 2 * T + 0.36 - 0.02 * i
            q = 0.5 if i % 2 else 0.36
            with k.at((s * (ox + 0.44), 0, z + h / 2), (0, 0, rr(-0.008, 0.008))):
                k.box("stone", (0.9, d * q - 0.012, h - 0.004), (0, -d / 2 + d * q / 2, 0), bev=0.055, flat=("-z", "+y"), jit=0.012)
                k.box("stone", (0.9, d * (1 - q) - 0.012, h - 0.004), (0, d / 2 - d * (1 - q) / 2, 0), bev=0.055, flat=("-z", "-y"), jit=0.012)
            z += h
    k.tally("wings")
    # arch and bridge over the opening, set back so that the gate can pass in front of it
    yb, rise = -0.4, 0.8
    R = (ox ** 2 + rise ** 2) / (2 * rise)
    zc, a0 = 3.1 - R, math.asin((R - rise) / R)
    n = 9
    for i in range(n):
        a, b = lerp(math.pi - a0, a0, i / n), lerp(math.pi - a0, a0, (i + 1) / n)
        for y0, y1, sk in ((yb, 0.2, ("+y",)), (0.2, T + 0.03, ("-y",))):
            cs = [Vector((math.cos(b if c & 1 else a) * (R + (0.5 if c & 4 else 0)), y1 if c & 2 else y0 - rr(0, 0.03), zc + math.sin(b if c & 1 else a) * (R + (0.5 if c & 4 else 0)))) for c in range(8)]
            k.hexa("stone", cs, 0.04, sk, Y, flat=("+z",))
    ext = lambda x: zc + math.sqrt(max((R + 0.46) ** 2 - x * x, 0))
    k.box("stone_dark", (2 * ox + 0.1, T - yb - 0.1, 1.5), (0, (T + yb) / 2, top - 0.72), bev=0, skip=("-z",))
    for s in (-1, 1):
        k.box("stone_dark", (0.8, T - yb - 0.1, 0.5), (s * 1.42, (T + yb) / 2, 3.16), bev=0)
    for y, f in ((yb + 0.03, 1), (T - 0.03, -1)):
        with k.wall((-ox * f, y), (ox * f, y)):
            fill(k, "stone", 0, 2 * ox, lambda x: ext(x - ox), lambda x: top, 2.8, (top - 2.8) / 4, 0.86, 0.1)
    for i in range(4):                                                     # sill and apron
        x = lerp(-ox, ox, (i + 0.5) / 4)
        k.box("stone", (2 * ox / 4 - 0.01, 2.5, 0.5), (x, -0.25, -0.21), bev=0.04, skip=("-z",), jit=0.012, grain=Y)
        k.box("stone", (2 * ox / 4 + 0.14, 1.0, 0.5), (x * 1.15, -1.95, -0.29), (0.1, 0, rr(-0.03, 0.03)), 0.06, ("-z",), jit=0.03)
    # coping: the walkway
    x = -W - 0.06
    while x < W:
        w = min(rr(0.85, 1.2), W + 0.06 - x)
        if W + 0.06 - x - w < 0.5:
            w = W + 0.06 - x
        for lim in (-ox - 0.86, ox + 0.86):                                # joints meet the piers
            if x < lim - 0.3 < x + w and abs(lim - x - w) < 0.6:
                w = lim - x
        m = x + w / 2
        y0, y1 = (yb - 0.06 if abs(m) < ox else -T - (0.2 if abs(m) < ox + 0.9 else 0.08)), T + (0.2 if ox < abs(m) < ox + 0.9 else 0.08)
        j = lerp(y0, y1, rr(0.38, 0.62))
        for a, b in ((y0, j), (j, y1)):
            k.box("stone", (w - 0.012, b - a - 0.012, 0.26), (m, (a + b) / 2, top + 0.11), (rr(-0.006, 0.006), rr(-0.006, 0.006), 0), 0.05, ("-z",) if abs(m) > ox else (), jit=0.01)
        x += w
    k.tally("arch")
    # gantry: posts, twin head beams that leave a slot for the stems
    yg, zh = -0.7, 6.62
    for s in (-1, 1):
        k.box("stone", (0.62, 0.62, 0.26), (s * 2.12, yg, 5.08), bev=0.05, skip=("-z",), jit=0.012)
        k.beam("wood_dark", (s * 2.12, yg, 5.15), (s * 2.08, yg, zh + 0.24), 0.34, 0.34, n=2, wob=0.01, ends=0.03)
        k.beam("wood_dark", (s * 2.08, yg + 0.12, 5.9), (s * 2.12, yg + 1.32, 4.98), 0.18, 0.2, up=X, n=3, bow=0.0)
        for y in (yg - 0.27, yg + 0.27):
            k.beam("wood_dark", (s * 1.98, y, 5.72), (s * 1.24, y, zh - 0.1), 0.15, 0.17, up=(s, 0, 1), n=3, bow=-0.07, caps=False)
        with k.at((s * 2.72, yg, zh - 0.04), (0, s * 0.75, 0), (-s, 1, 1)):
            curl(k, "paint_teal", 0.62, 0.12, 0.16, n=11, stem=0.3)
        # guide timbers hold the gate edges, with iron straps into the pier
        k.beam("wood_dark", (s * (ox - 0.08), -0.94, -0.1), (s * (ox - 0.08), -0.94, top - 0.05), 0.2, 0.2, n=3, wob=0.004)
        for z in (0.7, 2.2, 3.8):
            k.box("metal_iron", (0.36, 0.05, 0.1), (s * (ox + 0.05), -1.04, z), bev=0.012, skip=("+y",))
    for y in (yg - 0.27, yg + 0.27):
        k.beam("wood", (-2.75, y, zh), (2.75, y, zh), 0.22, 0.36, n=4, bow=0.03, ends=0.05)
    for x in (-1.45, 0, 1.45):
        k.box("wood_dark", (0.16, 0.86, 0.1), (x, yg, zh + 0.22), bev=0.02, skip=("-z",))
    for s in (-1, 1):                                                      # bearings of the lifting shaft
        k.box("metal_iron", (0.13, 0.2, 0.3), (s * 1.24, yg + 0.27, zh + 0.32), bev=0.025, skip=("-z",))
    with k.at((-2.12, yg - 0.18, 6.05)):
        wall_lantern(k, 1.0, out=0.36)
    # rails stand on the outside of the wall, so the whole top stays free
    rail(k, [(x, T + 0.16, 4.98) for x in (-5.8, -4.6, -3.4, -2.62)], mat="wood", post=0.14)
    rail(k, [(x, T + 0.16, 4.98) for x in (2.62, 3.4, 4.6, 5.8)], mat="wood", post=0.14)
    rail(k, [(x, T - 0.0, 4.98) for x in (-1.62, -0.55, 0.55, 1.62)], mat="wood", post=0.13)
    rail(k, [(x, yb + 0.02, 4.98) for x in (-1.7, -0.6, 0.6, 1.7)], mat="wood", post=0.13)
    for s in (-1, 1):
        rail(k, [(s * x, -T - 0.16, 4.98) for x in ((5.8, 4.6, 3.4, 2.62) if s < 0 else (2.62, 3.4, 4.6, 5.8))], mat="wood", post=0.14)
        for x in (3.4, 4.6, 5.8):
            for t in (-1, 1):
                k.box("wood_dark", (0.17, 0.16, 0.5), (s * x, t * (T + 0.15), 4.72), bev=0.025)
    k.tally("timber")

    # gate: planks in a timber frame, two notched stems that rise through the head beams
    zg = 3.2
    n, xs = 9, 1.72
    for i in range(n):
        a, b = lerp(-xs, xs, i / n), lerp(-xs, xs, (i + 1) / n)
        gate.box("plank", (b - a - 0.006, 0.1, zg + rr(-0.03, 0.03)), ((a + b) / 2, -0.565, 0.03 + zg / 2), bev=0.018, grain=Z, jit=0.004)
    for z in (0.34, 1.62, 2.9):
        gate.box("wood_dark", (2 * xs - 0.36, 0.13, 0.24), (0, -0.67, z), bev=0.025, skip=("+y",), jit=0.006)
        gate.box("wood_dark", (2 * xs - 0.02, 0.08, 0.2), (0, -0.48, z), bev=0.02, skip=("-y",), jit=0.006)
        for x in (-1.32, -0.42, 0.42, 1.32):
            gate.lathe("metal_iron", [(0.055, 0), (0.045, 0.03), (0, 0.04)], 6, (x, -0.735, z), (math.pi / 2, 0, 0), edge=0.4)
    for s in (-1, 1):
        gate.beam("wood", (s * 0.85, -0.7, 0.12), (s * 0.85, -0.7, 7.42), 0.2, 0.17, up=Y, n=1, ends=0.02)
        for i in range(17):
            z = 3.42 + i * 0.235
            gate.box("metal_iron", (0.13, 0.05, 0.1), (s * 0.85, -0.6, z), bev=0.0, skip=("-y",))
        gate.box("metal_iron", (0.27, 0.2, 0.12), (s * 0.85, -0.7, 0.34), bev=0.015)
        gate.box("metal_iron", (0.27, 0.2, 0.12), (s * 0.85, -0.7, 2.9), bev=0.015)
    for R, tail, x0, z0 in ((0.36, 1.15, 0.12, 1.86), (0.17, 0.62, -0.42, 2.16)):       # painted wind swirl on the upper field
        relief(gate, "paint_teal", [Vector((x + x0, -0.62, z + z0)) for x, z in breeze(R, tail, 1.45, n=16)], FRONT, 0.12 * (R / 0.36) ** 0.4, 0.035, 0.6)
    gate.box("wood", (2 * xs, 0.2, 0.12), (0, -0.59, zg + 0.07), bev=0.03)
    k.tally("gate")
    # lifting shaft with pinions and a spoked wheel, turns about X
    ax = Vector((0, yg + 0.27, zh + 0.4))
    with shaft.at(ax):
        shaft.tube("metal_iron", [(-1.45, 0, 0), (1.5, 0, 0)], 0.045, 7, up=Z)
        for x in (-0.85, 0.85):
            shaft.lathe("metal_iron", [(0, -0.06), (0.1, -0.06), (0.1, 0.06), (0, 0.06)], 8, (x, 0, 0), (0, math.pi / 2, 0), edge=[0, 0.3, 0])
            for i in range(8):
                a = TAU * i / 8
                shaft.box("metal_iron", (0.11, 0.055, 0.07), (x, math.cos(a) * 0.12, math.sin(a) * 0.12), (a - math.pi / 2, 0, 0), 0.0)
        wagon_wheel(shaft, 0.5, (1.46, 0, 0), spokes=6, mat="wood", w=0.08)
    # moss, ivy
    for x, y, z, r in ((-5.2, -T - 0.02, 0.5, 0.34), (-4.6, -T - 0.02, 0.32, 0.24), (3.4, -T - 0.02, 0.4, 0.3), (5.1, -T - 0.02, 0.9, 0.26), (-3.4, -T - 0.02, 1.1, 0.2), (4.2, -T - 0.02, 0.2, 0.24)):
        cushion(k, (x, y, z), r, (0, -1, 0.35), 0.35)
        cushion(k, (-x, -y, z + 0.1), r, (0, 1, 0.35), 0.35)
    for x, y in ((-4.9, -0.66), (-3.6, 0.6), (3.1, 0.62), (5.3, -0.6)):
        pad(k, (x, y, 5.0), rr(0.16, 0.24))
    ivy(k, [(-4.15 + 0.16 * math.sin(i * 1.4), -T - 0.05, 4.7 - i * 0.42) for i in range(8)], 60, 0.3, (0.17, 0.27), blooms="petal_white")
    ivy(k, [(4.75 + 0.14 * math.sin(i * 1.7), -T - 0.05, 4.7 - i * 0.4) for i in range(5)], 34, 0.26, (0.16, 0.25))
    k.tally("green")
    done("sluice", GROUP, k, {"gate": (gate, Vector((0, -0.6, 0))), "shaft": (shaft, ax)}, ao_dist=1.4)


# ------------------------------------------------------------------ capstan
def capstan():
    k, w = Kit(), Kit()
    n = 11
    for i in range(n):                                                     # base slabs
        a, b = TAU * i / n + 0.004, TAU * (i + 1) / n - 0.004
        wedge(k, "stone", 1.0, 1.5, a, b, -0.3, 0.2, 0.045, ("-z",), 0.014, flat=("+y",))
    k.lathe("stone_dark", [(1.03, 0.145), (0.5, 0.145), (0, 0.145)], 22)
    paving(k, "stone_dark", 0.9, 1.01, 11, 0.14, 0.055, 0.015, 0.5, jit=0.004)
    paving(k, "stone", 0.3, 0.9, 7, 0.14, 0.055, 0.03, 0.3)
    k.lathe("metal_iron", [(0.62, 0.15), (0.62, 0.225), (0.56, 0.235), (0.3, 0.235)], 16, edge=[0, 0.8, 0])
    # rope runs off the drum through an iron eye and down into the stone
    k.box("stone", (0.52, 0.46, 0.5), (0.4, 1.18, 0.36), (0, 0, 0.08), 0.06, ("-z",), jit=0.02)
    k.ring("metal_iron", 0.095, 0.03, (0.4, 0.93, 0.5), (math.pi / 2, 0, 0), 10, 6)
    k.tube("rope", [(0.41, -0.02, 0.5), (0.405, 0.5, 0.485), (0.4, 0.93, 0.5), (0.4, 1.02, 0.5)], 0.04, 7, caps=False, up=Z)
    k.box("wood_dark", (0.1, 0.1, 0.5), (-1.12, 0.72, 0.42), (0, 0.06, 0.4), 0.02, ("-z",))
    coil(k, (-1.0, 0.2, 0.2), 0.24, 0.036, 3)
    for a, r in ((3.6, 0.22), (3.95, 0.14), (1.2, 0.2), (5.5, 0.16)):
        cushion(k, pol(1.44, a, 0.16), r)
    for a in (0.6, 2.7, 4.6):
        tuft(k, pol(1.54, a, -0.02), 5, 0.28)
    k.tally("base")
    # drum
    prof = [(0.5, 0.24), (0.52, 0.27), (0.52, 0.30), (0.38, 0.34), (0.33, 0.46), (0.36, 0.61), (0.5, 0.69), (0.53, 0.73), (0.53, 1.03), (0.49, 1.08), (0.3, 1.15), (0.0, 1.18)]
    w.lathe("wood", prof, 14, edge=[0.4, 0, 0.7, 0, 0, 0, 0.5, 0, 0.9, 0, 0], wob=0.03)
    for i in range(5):
        w.ring("rope", 0.42, 0.038, (0, 0, 0.385 + i * 0.062), (rr(-0.02, 0.02), rr(-0.02, 0.02), 0), 14, 6)
    for z in (0.755, 1.005):
        w.lathe("metal_iron", [(0.52, z - 0.035), (0.545, z - 0.028), (0.545, z + 0.028), (0.52, z + 0.035)], 14, edge=[0.6, 0, 0.6])
    for i in range(4):
        a = TAU * i / 4 + math.pi / 4
        with w.at((0, 0, 0.88), (0, 0, a)):                                # chest height for somebody of 1.5 m
            w.box("metal_iron", (0.06, 0.21, 0.2), (0.545, 0, 0), bev=0.02, skip=("-x",))
            w.lathe("wood", [(0.068, 0.5), (0.068, 0.62), (0.06, 1.3), (0.05, 1.34), (0.05, 1.74), (0.066, 1.78), (0.072, 1.85), (0.05, 1.9), (0, 1.9)], 8, rot=(0, math.pi / 2, 0), edge=[0, 0, 0, 0, 0, 0, 0.6, 0])
            w.lathe("cloth_coral" if i % 2 else "cloth_teal", [(0.05, 1.33), (0.064, 1.35), (0.064, 1.72), (0.05, 1.745)], 8, rot=(0, math.pi / 2, 0), edge=[0.4, 0, 0.4])
    with w.at((0, 0, 1.13)):
        w.lathe("metal_brass", [(0.2, 0.0), (0.21, 0.05), (0.12, 0.09), (0.05, 0.13), (0.045, 0.2), (0, 0.21)], 10, edge=[0.3, 0.7, 0, 0, 0])
        with w.at((-0.02, 0, 0.17)):
            curl(w, "metal_brass", 0.42, 0.07, 0.07, n=11, stem=0.25)
    k.tally("drum")
    done("capstan", GROUP, k, {"wheel": (w, Vector((0, 0, 0.24)))}, ao_dist=0.9)


# ------------------------------------------------------------------ wind_compass
def wind_compass():
    k, arrow = Kit(), Kit()
    kids = {}
    n = 24
    for i in range(n):                                                     # rim
        wedge(k, "stone", 2.07, 2.5, TAU * i / n + 0.003, TAU * (i + 1) / n - 0.003, -0.3, 0.115, 0.032, ("-z",), 0.006)
    k.lathe("stone_dark", [(2.12, 0.07), (0.3, 0.07)], 36)
    paving(k, "stone_dark", 1.94, 2.08, 12, 0.055, 0.05, 0.015, jit=0.004)
    paving(k, "stone", 1.2, 1.94, 18, 0.045, 0.06, 0.022, 0.5, jit=0.006)
    paving(k, "stone", 0.5, 1.2, 12, 0.045, 0.06, 0.022, jit=0.006)
    # six wind petals like a slow pinwheel; clockwise from the front
    for i in range(6):
        c = Kit()
        g = -math.pi / 2 - TAU * i / 6
        mid = lambda t: (lerp(0.66, 1.84, t), g + 0.34 * (0.55 - t) + 0.05 * math.sin(math.pi * t))
        half = lambda t: 0.045 + 0.235 * math.sin(math.pi * clamp(t) ** 0.72) ** 1.1

        def on(t, s, z, grow=0.0):
            r, a = mid(t)
            return pol(r, a + s * (half(t) + grow) / r, z)
        c.grid("rune_glow", lambda u, v: on(v, u * 2 - 1, 0.108 + 0.026 * (1 - (2 * u - 1) ** 2) * math.sin(math.pi * v) ** 0.5), 4, 9, flip=True)
        ts = np.linspace(0, 1, 9)
        loop = [on(t, 1, 0.095, 0.025) for t in ts] + [on(1.03, 0, 0.095)] + [on(t, -1, 0.095, 0.025) for t in ts[::-1]] + [on(-0.03, 0, 0.095)]
        relief(k, "stone", loop, Z, 0.1, 0.058, closed=True)
        r, a = mid(0.5)
        kids[f"petal_{i + 1}"] = (c, pol(r, a, 0.1))
        k.lathe("metal_brass", [(0.085, 0.1), (0.075, 0.13), (0, 0.142)], 10, pol(2.285, g), edge=[0.7, 0])
        for s in (-1, 1):
            k.lathe("metal_brass", [(0.036, 0.1), (0.03, 0.122), (0, 0.13)], 7, pol(2.285, g + s * TAU / 24), edge=[0.6, 0])
        with k.at(pol(2.285, g + TAU / 12), (0, 0, g + TAU / 12 + math.pi / 2)):                     # little breeze carved between
            relief(k, "stone_dark", [Vector((x + 0.08, -z + 0.09, 0.112)) for x, z in breeze(0.085, 0.3, 1.2, n=10)], Z, 0.04, 0.012)
    k.lathe("stone", [(0.52, 0.06), (0.52, 0.13), (0.47, 0.165), (0.12, 0.17), (0, 0.17)], 20, edge=[0, 0.9, 0, 0])
    k.lathe("metal_brass", [(0.4, 0.165), (0.395, 0.178), (0.355, 0.178), (0.35, 0.165)], 20, edge=0.4)
    k.tally("dial")
    with arrow.at((0, 0, 0.17)):
        arrow.lathe("metal_brass", [(0.1, 0.0), (0.105, 0.02), (0.07, 0.035), (0.07, 0.085), (0.05, 0.105), (0, 0.112)], 12, edge=[0.5, 0, 0, 0.7, 0])
        arrow.plate("metal_brass", [(-0.03, -0.05, 0.03), (0.03, -0.05, 0.03), (0.024, 0.0 - 0.36, 0.03), (-0.024, -0.36, 0.03)][::-1], Z, 0.045, 0.01, back=True)
        head = [(0.0, -0.64, 0.028), (0.15, -0.33, 0.028), (0.0, -0.38, 0.028), (-0.15, -0.33, 0.028)]
        for t in (1, -1):
            v = [Vector(head[0]), Vector(head[1] if t > 0 else head[3]), Vector(head[2])]
            arrow.plate("metal_brass", v if t > 0 else v[::-1], Z, 0.052, 0.012, back=True, dome=0.0)
        for t in (-1, 1):                                                  # tail: two breaths of wind
            pts = [Vector((t * (0.02 + z), 0.02 + (x + 0.34), 0.03)) for x, z in breeze(0.085 if t > 0 else 0.06, 0.3, 1.25, n=12)]
            arrow.sweep("metal_brass", pts, [(-0.024, 0), (0.024, 0), (0.015, 0.05), (-0.015, 0.05)], Z, chamfers=False)
    k.tally("arrow")
    done("wind_compass", GROUP, k, {**kids, "arrow": (arrow, Vector((0, 0, 0.17)))}, ao_dist=0.5, views=[(-32, 30), (0, 12), (0, 80)])


# ------------------------------------------------------------------ chime stones
def monolith(h, table, front, seed, tris=950, cuts=(), planes=46, sunk=0.45):
    """Standing stone. table: rows of (t, centre x, half width, half depth) from the ground (t = 0) to the tip (t = 1).
    cuts: swlib solids to take away. front: y of the dressed face that carries the carving."""
    rng = random.Random(seed)
    T, C, W, D = (np.array([r[i] for r in table], float) for i in range(4))
    nz, na, vs, fs = 34, 36, [], []
    for j in range(nz + 1):
        z = lerp(-sunk, h, j / nz)
        t = clamp(z / h)
        for i in range(na):
            c, s = math.cos(TAU * i / na), math.sin(TAU * i / na)
            q = lambda v: math.copysign(abs(v) ** 0.62, v)
            vs.append((np.interp(t, T, C) + np.interp(t, T, W) * q(c), np.interp(t, T, D) * q(s), z))
    for j in range(nz):
        fs += [(j * na + i, j * na + (i + 1) % na, (j + 1) * na + (i + 1) % na, (j + 1) * na + i) for i in range(na)]
    fs += [tuple(range(na))[::-1], tuple(range(nz * na, (nz + 1) * na))]
    ob = sw.from_mesh("stone", vs, fs, "stone")
    for c in cuts:
        sw.boolean(ob, sw.apply(c))
    ob = sw.remesh(ob, 0.065, 4)
    me = ob.data
    n = len(me.vertices)
    co, no = np.zeros(n * 3, np.float32), np.zeros(n * 3, np.float32)
    me.vertices.foreach_get("co", co)
    me.vertices.foreach_get("normal", no)
    co, no = co.reshape(-1, 3), no.reshape(-1, 3)
    off = seed * 3.7
    face = np.clip((-no[:, 1] - 0.55) / 0.3, 0, 1) * (co[:, 1] < 0)         # how much a point belongs to the front
    dressed = np.maximum(co[:, 1], front)
    co += np.array([noise.noise_vector(Vector(p) * 0.9 + Vector((off, 0, 0))) for p in co]) * 0.05
    raw = co.copy()
    for _ in range(planes):                                                # chisel: flatten random facets
        i = rng.randrange(n)
        nr = no[i] + np.array([rng.gauss(0, 0.16) for _ in range(3)])
        nr /= np.linalg.norm(nr)
        dist = np.linalg.norm(co - co[i], axis=1)
        over = (co - co[i]) @ nr + rng.uniform(0.015, 0.055)
        w = np.clip((0.8 - dist) / 0.25, 0, 1) * (over > 0) * over
        co -= nr[None, :] * w[:, None] * 0.95
        move = co - raw                                                    # never eat more than 9 cm off the shape
        co = raw + move * np.minimum(1, 0.09 / np.maximum(np.linalg.norm(move, axis=1), 1e-6))[:, None]
    rough = np.array([noise.noise(Vector(p) * 2.3 + Vector((0, off, 0))) for p in co]) * 0.008
    co[:, 1] = co[:, 1] * (1 - face) + (dressed + rough) * face
    me.vertices.foreach_set("co", co.astype(np.float32).ravel())
    me.update()
    m = ob.modifiers.new("dec", "DECIMATE")
    m.ratio = min(1.0, tris / (2 * len(me.polygons)))
    return sw.apply(ob)


def carve(ob, rune, pts, y, w=0.11, d=0.075, taper=0.62):
    """Cut a groove along (x, z) points into the flat face at y and lay a glowing ribbon on its floor."""
    c, path, m = Kit(), [Vector((x, y, z)) for x, z in pts], len(pts)
    sc = [(lerp(0.45, 1.0, min(i / 4, 1)) * lerp(1.0, taper, i / (m - 1)), 1.0) for i in range(m)]
    c.sweep("stone_dark", path, [(-w * 0.36, -d), (w * 0.36, -d), (w * 0.5, 0.0), (w * 0.5, 0.14), (-w * 0.5, 0.14), (-w * 0.5, 0.0)], FRONT, sc, chamfers=False)
    sw.boolean(ob, c.parts()[0])
    rune.sweep("rune_glow", path, [(w * 0.36, -d - 0.01), (w * 0.33, -d + 0.034), (-w * 0.33, -d + 0.034), (-w * 0.36, -d - 0.01)], FRONT, sc, open_back=True, chamfers=False)


def strip(k, body, top, out, L, w, mat, sway):
    """Strip of cloth hanging from `top`. It stays clear of the stone behind it and ends in a slanting tear."""
    s, slant, ph = Z.cross(out).normalized(), rr(-0.05, 0.05), rr(0, 6)
    rows = []
    for j in range(6):
        t = j / 5
        p = top + out * (0.012 + 0.012 * math.sin(4 * t + ph)) + s * 0.02 * math.sin(3 * t + ph) - Z * L * t
        hit = body.ray_cast(p + out * 1.5, -out, 1.5 + 0.3)
        if hit[0] is not None:
            p += out * max(0.0, (hit[0] - p).dot(out) + 0.03 + 0.02 * t)
        rows.append(p)
    at = lambda u, v: rows[5 - round(v * 5)] + s * (u - 0.5) * w * (0.45 if v == 1 else 1.0) + out * (u - 0.5) * 0.03 - Z * (slant * (u - 0.5) * 2 if v == 0 else 0)
    k.grid(mat, at, 1, 5, grain=Z, sway=lambda u, v: sway * (1 - v) ** 1.3)


def wind_rope(k, body, z, tilt, cloth, strips, cx=0.0, r=0.027, n=20):
    """Rope tied tight round a standing stone. strips: rows of (angle, length, width, sway), -pi/2 is the front."""
    ring = []
    for i in range(72):
        d = Vector((math.cos(TAU * i / 72), math.sin(TAU * i / 72), 0))
        hit = body.ray_cast(Vector((cx, 0, z + tilt * d.x)) + d * 3, -d)
        if hit[0] is not None:
            ring.append((hit[0].x, hit[0].y))
    hull = []                                                              # a tight rope spans every hollow
    for pts in (sorted(ring), sorted(ring, reverse=True)):
        half = []
        for q in pts:
            while len(half) > 1 and (half[-1][0] - half[-2][0]) * (q[1] - half[-2][1]) - (half[-1][1] - half[-2][1]) * (q[0] - half[-2][0]) <= 0:
                half.pop()
            half.append(q)
        hull += half[:-1]
    m, step = len(hull), [0.0]
    for a, b in zip(hull, hull[1:] + hull[:1]):
        step.append(step[-1] + math.dist(a, b))
    xs, ys = [q[0] for q in hull + hull[:1]], [q[1] for q in hull + hull[:1]]

    def on(f, dz=0.0, off=0.0):
        x, y = np.interp((f % 1) * step[-1], step, xs), np.interp((f % 1) * step[-1], step, ys)
        i = min(int(np.searchsorted(step, (f % 1) * step[-1], "right")) - 1, m - 1)
        o = Vector((ys[i + 1] - ys[i], xs[i] - xs[i + 1], 0)).normalized()
        return Vector((x, y, z + tilt * (x - cx) + dz)) + o * off, o

    for w in range(2):
        k.tube("rope", [on(i / n, w * r * 1.9 + rr(-0.004, 0.004), r * (0.75 - 0.2 * w))[0] for i in range(n)], r, 5, closed=True, up=Z)
    where = [(math.atan2(on(i / 200)[0].y, on(i / 200)[0].x - cx), i / 200) for i in range(200)]
    for j, (a, L, w, sway) in enumerate(strips):
        f = min(where, key=lambda q: abs((q[0] - a + math.pi) % TAU - math.pi))[1]
        p, o = on(f, 0.02, r * 2.1)
        k.ball("rope", 0.042, p - o * 0.012, sides=6, rings=4)
        if j == 0:                                                         # the loose end of the knot
            k.tube("rope", [p, p + o * 0.05 - Z * 0.05, p + o * 0.045 - Z * 0.2 + Z.cross(o) * 0.05], [0.02, 0.02, 0.026], 5)
        strip(k, body, p, o, L, w, cloth, sway)


def creeper(k, body, path, n, size=(0.11, 0.17)):
    """Ivy up the back of a stone. path: (x, z) from the ground up."""
    pts = []
    for x, z in path:
        hit = body.ray_cast(Vector((x, 3, z)), -Y)
        if hit[0] is not None:
            pts.append(hit[0] + Y * 0.012)
    k.tube("moss", pts, [lerp(0.024, 0.009, i / (len(pts) - 1)) for i in range(len(pts))], 4, up=Y)
    for i in range(n):
        f = (i + rr(0, 1)) / n * (len(pts) - 1)
        j = min(int(f), len(pts) - 2)
        c, sp = pts[j].lerp(pts[j + 1], f - j), 0.17 * (1.2 - 0.7 * f / (len(pts) - 1))
        p = c + X * rr(-sp, sp) + Z * rr(-0.05, 0.05)
        hit = body.ray_cast(Vector((p.x, 3, p.z)), -Y)
        if hit[0] is not None:
            q = rr(*size)
            k.leaf("leaf_prop", hit[0] + Y * rr(0.02, 0.05), X * rr(-0.9, 0.9) - Z * rr(0.2, 1.0) + Y * rr(0.25, 0.6), Y, q, q * 0.85, (0.02, 0.3))


def tally(k, body, x, z, groups):
    """Somebody has counted something on the back. Moss has filled the scratches."""
    for g in range(groups):
        for i in range(5 if g < groups - 1 else 2):
            u = x + g * 0.23 + i * 0.035
            a, b = ((u, z + rr(-0.01, 0.01)), (u + rr(-0.012, 0.012), z + 0.13 + rr(-0.012, 0.012))) if i < 4 else ((x + g * 0.23 - 0.03, z + 0.03), (x + g * 0.23 + 0.135, z + 0.10))
            ends = [body.ray_cast(Vector((q[0], 3, q[1])), -Y)[0] for q in (a, b)]
            if None not in ends:
                k.tube("moss", ends, [0.0075, 0.0055], 4, up=Y)


def chime_stone(name, h, table, front, runes, seed, cuts=(), tops=(), pivot=None, tale=None):
    k, rune = Kit(), Kit()
    ob = monolith(h, table, front, seed, cuts=cuts)
    for pts, w in runes:
        carve(ob, rune, pts, front, w)
    sw.metric_uv(ob)
    ob["convex_edge"] = True
    k.add(ob)
    surface = skin(k)
    wide = max(r[2] for r in table[:2])
    deep = table[0][3]
    for i in range(5):                                                     # packing stones, moss and grass at the foot
        a = TAU * i / 5 + 0.5 + rr(-0.25, 0.25)
        p = Vector((math.cos(a) * (wide + 0.12), math.sin(a) * (deep + 0.12), -0.06))
        r = rr(0.26, 0.44)
        k.add(sw.move(sw.rock((r, r * 0.8, r * rr(0.5, 0.8)), seed * 10 + i, "stone", 2, 12, tris=56), p, (0, 0, a)))
    for i in range(4):
        a = TAU * i / 4 + 1.0 + rr(-0.3, 0.3)
        p = Vector((math.cos(a) * (wide + 0.1), math.sin(a) * (deep + 0.14), 0.0))
        cushion(k, p, rr(0.14, 0.24), n=7)
        if i % 2:
            tuft(k, p * 1.15, 5, 0.24)
    for (x, y, r) in tops:                                                 # moss sits where rain collects
        hit = surface.ray_cast(Vector((x, y, h + 1)), -Z)
        if hit[0]:
            pad(k, hit[0], r)
    drape(k)
    if tale:                                                               # after the moss, or it would grow over the knots
        tale(k, surface)
    zs = [p[1] for pts, w in runes for p in pts]
    xs = [p[0] for pts, w in runes for p in pts]
    done(name, GROUP, k, {"rune": (rune, Vector(((min(xs) + max(xs)) / 2, front, (min(zs) + max(zs)) / 2)))}, ao_dist=0.7, smooth=34)


def shift(pts, x, z, rot=0.0, mirror=False):
    c, s = math.cos(rot), math.sin(rot)
    return [(x + (-1 if mirror else 1) * (a * c - b * s), z + a * s + b * c) for a, b in pts]


def chime_stone_a():
    """Squat thumb with a shoulder."""
    def tale(k, body):
        wind_rope(k, body, 1.68, 0.10, "cloth_coral", [(-2.45, 0.44, 0.11, 0.14), (-0.45, 0.30, 0.09, 0.16), (1.9, 0.46, 0.12, 0.14), (1.25, 0.32, 0.09, 0.16)], 0.08)
        creeper(k, body, [(0.42, 0.0), (0.36, 0.35), (0.42, 0.7), (0.28, 1.0), (0.30, 1.3)], 20)
    t = [(0, 0, 0.66, 0.44), (0.35, 0.0, 0.69, 0.43), (0.65, 0.05, 0.63, 0.39), (0.86, 0.13, 0.48, 0.32), (1.0, 0.2, 0.2, 0.16)]
    chime_stone("chime_stone_a", 2.2, t, -0.33, [(shift(breeze(0.31, 0.62, 1.45), 0.1, 0.84), 0.125)], 11, tops=[(0.18, 0.02, 0.16), (-0.32, 0.05, 0.16)], tale=tale)


def chime_stone_b():
    """Leaf with its tip bent over by the wind."""
    def tale(k, body):
        wind_rope(k, body, 1.84, -0.12, "cloth_mustard", [(-2.62, 0.50, 0.11, 0.16), (-0.62, 0.24, 0.09, 0.16), (1.2, 0.40, 0.11, 0.14)], -0.06)
        tally(k, body, -0.12, 1.12, 3)
    t = [(0, 0, 0.44, 0.38), (0.3, 0.03, 0.62, 0.38), (0.52, 0.02, 0.66, 0.35), (0.78, -0.1, 0.46, 0.28), (0.92, -0.26, 0.22, 0.18), (1.0, -0.4, 0.07, 0.07)]
    chime_stone("chime_stone_b", 2.6, t, -0.28, [(shift(spiral(1.25, 1.45, 18, 0.5, 0.2), -0.32, 0.56), 0.115)], 23, tops=[(0.16, 0.05, 0.15)], tale=tale)


def chime_stone_c():
    """Ring stone: the wind blows through its eye."""
    t = [(0, 0, 0.52, 0.42), (0.28, 0, 0.46, 0.4), (0.52, 0, 0.62, 0.38), (0.72, 0, 0.8, 0.35), (0.88, 0, 0.68, 0.3), (1.0, 0.04, 0.3, 0.16)]
    eye = sw.cyl(0.3, 2.0, (0.0, 1.0, 2.16), (math.pi / 2, 0, 0), "stone", 20, bev=0)
    ring = [(math.cos(a) * 0.485, 2.16 + math.sin(a) * 0.485) for a in np.linspace(-math.pi / 2 + 0.12, math.pi * 1.33, 20)]
    stem = [(-0.3, 0.62), (-0.29, 0.95), (-0.22, 1.28), (-0.1, 1.55)]

    def tale(k, body):
        line = lambda f: Vector((lerp(-0.33, 0.33, f), 0.04 * math.sin(3 * f), 2.30 + 0.05 * f - 0.09 * math.sin(math.pi * f)))
        k.tube("rope", [line(i / 6) for i in range(7)], 0.018, 5)          # a cord across the eye, to see the wind go through
        for f, L, w in ((0.24, 0.25, 0.095), (0.50, 0.33, 0.11), (0.77, 0.22, 0.09)):
            k.ball("rope", 0.030, line(f), sides=6, rings=4)
            strip(k, body, line(f) - Z * 0.01, Vector((rr(-0.3, 0.3), -1, 0)).normalized(), L, w, "cloth_moss", 0.55)
        back = lambda x, z: body.ray_cast(Vector((x, 3, z)), -Y)[0] + Y * 0.03
        k.tube("rope", [line(0.4), Vector((-0.06, 0.16, 1.95)), Vector((-0.07, 0.34, 1.90)), back(-0.08, 1.78), back(-0.07, 1.56)], 0.018, 5)
        k.ball("rope", 0.042, back(-0.07, 1.56), sides=6, rings=4)
        for x, L, w in ((-0.12, 0.48, 0.11), (-0.02, 0.35, 0.10)):
            strip(k, body, back(x, 1.55) + Y * 0.01, Vector((x * 2, 1, 0)).normalized(), L, w, "cloth_moss", 0.2)
        creeper(k, body, [(-0.40, 0.0), (-0.34, 0.4), (-0.38, 0.8), (-0.24, 1.15), (-0.34, 1.5), (-0.46, 1.8)], 24)
        for i, (r, z) in enumerate(((0.17, 0.05), (0.125, 0.14), (0.08, 0.215))):       # three flat stones, somebody's good wishes
            k.add(sw.move(sw.rock((r, r * 0.85, 0.055), 370 + i, "stone", 2, 10, tris=44), Vector((0.40 + 0.01 * i, -0.55, z)), (0, 0, i * 1.3)))
    chime_stone("chime_stone_c", 3.0, t, -0.27, [(stem + ring, 0.115)], 37, [eye], [(-0.12, 0.04, 0.24), (0.42, 0.04, 0.17)], tale=tale)


def chime_stone_d():
    """Tuning fork with one prong worn shorter."""
    def tale(k, body):
        wind_rope(k, body, 2.62, 0.05, "cloth_teal", [(-1.75, 0.36, 0.10, 0.5), (-1.42, 0.27, 0.085, 0.5), (-2.75, 0.42, 0.11, 0.14), (1.6, 0.33, 0.10, 0.5), (0.35, 0.36, 0.10, 0.14)])
        creeper(k, body, [(0.30, 0.0), (0.34, 0.45), (0.20, 0.85), (0.30, 1.3), (0.18, 1.7), (0.34, 2.05)], 30)
    t = [(0, 0, 0.6, 0.44), (0.3, 0, 0.55, 0.42), (0.6, 0, 0.64, 0.38), (0.82, 0, 0.7, 0.33), (0.94, 0, 0.62, 0.27), (1.0, 0.0, 0.5, 0.18)]
    slot = sw.prism([(-0.1, 2.18), (0.1, 2.18), (0.2, 2.5), (0.25, 3.7), (-0.22, 3.7), (-0.18, 2.5)], 2.0, (0, 0, 0), (0, 0, 0), "stone", 0)
    worn = sw.box((1.2, 2.0, 0.8), (0.78, 0, 3.24), (0, 0.42, 0), "stone", 0)
    chime_stone("chime_stone_d", 3.4, t, -0.29, [(shift(breeze(0.26, 0.5, 1.45), 0.08, 1.36), 0.115), (shift(breeze(0.17, 0.44, 1.3), 0.0, 0.8), 0.09)], 41, [slot, worn], [(-0.42, 0.02, 0.17), (0.44, 0.02, 0.15)], tale=tale)


def chime_stone_e():
    """Tall sail leaning into the wind."""
    def tale(k, body):
        wind_rope(k, body, 3.12, 0.22, "cloth_indigo", [(-0.12, 0.56, 0.11, 0.4), (-2.75, 0.42, 0.10, 0.2), (1.35, 0.62, 0.12, 0.2), (1.95, 0.44, 0.10, 0.2)], 0.17)
        creeper(k, body, [(-0.28, 0.0), (-0.36, 0.5), (-0.22, 0.9), (-0.32, 1.35), (-0.20, 1.75)], 24)
    t = [(0, 0, 0.66, 0.46), (0.22, -0.05, 0.63, 0.44), (0.48, -0.06, 0.54, 0.39), (0.7, 0.06, 0.41, 0.33), (0.88, 0.3, 0.24, 0.22), (1.0, 0.56, 0.07, 0.08)]
    chime_stone("chime_stone_e", 3.8, t, -0.3, [(shift(breeze(0.27, 0.58, 1.45), 0.08, 0.9), 0.12), (shift(breeze(0.2, 0.56, 1.4), 0.08, 1.64), 0.1), (shift(breeze(0.14, 0.4, 1.3), 0.12, 2.24), 0.08)], 59, tops=[(-0.2, 0.06, 0.16)], tale=tale)


# ------------------------------------------------------------------ bridges
def along(f, y0, y1, step):
    """Split a curve z = f(y) into pieces of equal length: list of y."""
    ys = np.linspace(y0, y1, 400)
    zs = np.array([f(y) for y in ys])
    d = np.concatenate([[0], np.cumsum(np.hypot(np.diff(ys), np.diff(zs)))])
    n = round(d[-1] / step)
    return [float(np.interp(d[-1] * i / n, d, ys)) for i in range(n + 1)]


def clip(poly, a, b):
    """Part of a convex (x, z) polygon on the left of the line from a to b."""
    side = lambda p: (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0])
    out = []
    for p, q in zip(poly, poly[1:] + poly[:1]):
        s, t = side(p), side(q)
        if s >= 0:
            out.append(p)
        if s * t < 0:
            f = s / (s - t)
            out.append((lerp(p[0], q[0], f), lerp(p[1], q[1], f)))
    return out


def arch(k, mat, cx, zc, R, T, a0, a1, n, y0, y1, bev=0.04, skip=(), jit=0.0, miss=(), key=0.0, flat=()):
    """Wedge stones in the XZ plane of the current frame, from angle a0 on the left to a1 on the right."""
    for i in range(n):
        if i in miss:
            continue
        a, b = lerp(a0, a1, i / n), lerp(a0, a1, (i + 1) / n)
        big = key if i == n // 2 else 0.0
        t, o, dx, dz = T + big + rr(-jit, jit), big * 0.4 + rr(0, jit), rr(-jit, jit) * 0.4, rr(-jit, jit) * 0.4
        cs = []
        for c in range(8):
            q, r = b if c & 1 else a, R - big * 0.4 + (t + big * 0.4 if c & 4 else 0)
            cs.append(Vector((cx + dx + math.cos(q) * r, (y1 + o) if c & 2 else (y0 - o), zc + dz + math.sin(q) * r)))
        k.hexa(mat, cs, bev * rr(0.85, 1.2), skip, Y, flat=flat)


def fill(k, mat, x0, x1, lo, hi, z0, h=0.4, w=0.8, d=0.1, y=0.0, bev=0.045, back="stone_dark", n=28):
    """Stone courses between two curves lo(x) and hi(x) on a wall frame."""
    z, r, top = z0, 0, max(hi(x) for x in np.linspace(x0, x1, 40))
    while z < top - 0.03:
        x, first = x0, True
        while x < x1 - 1e-3:
            ww = w * rr(0.75, 1.3) * (0.6 if first and r % 2 else 1)
            first = False
            if x1 - x - ww < w * 0.45:
                ww = x1 - x
            a, b = x + 0.006, x + ww - 0.006
            cell = [(a, z + 0.005), (b, z + 0.005), (b, z + h - 0.005), (a, z + h - 0.005)]
            cell = clip(clip(cell, (a, lo(a)), (b, lo(b))), (b, hi(b)), (a, hi(a)))
            area = abs(sum(p[0] * q[1] - q[0] * p[1] for p, q in zip(cell, cell[1:] + cell[:1]))) / 2
            if area > 0.03:
                ring = [p for i, p in enumerate(cell) if math.dist(p, cell[i - 1]) > 0.06]
                k.plate(mat, [(p[0], y, p[1]) for p in ring], FRONT, d * rr(0.8, 1.2), min(bev, area * 0.35), False)
            x += ww
        z += h
        r += 1
    if back:
        k.grid(back, lambda u, v: Vector((lerp(x0, x1, u), y + 0.004, lerp(lo(lerp(x0, x1, u)), hi(lerp(x0, x1, u)), v))), n, 1, X)


def bridge_wood():
    k, deck, left, right = Kit(), Kit(), Kit(), Kit()
    L, H, W = 5.0, 1.2, 1.1
    z = lambda y: H * (1 - (y / L) ** 2)
    slope = lambda y: math.atan(-2 * H * y / L ** 2)
    up = lambda y: Vector((0, math.sin(-slope(y)), math.cos(slope(y))))
    ys = along(z, -L, L, 0.3)
    for i, (a, b) in enumerate(zip(ys, ys[1:])):                           # deck
        m = (a + b) / 2
        w = 2 * W + rr(-0.05, 0.06)
        k.box("plank", (w, math.hypot(b - a, z(b) - z(a)) - 0.014, 0.08), Vector((rr(-0.02, 0.02), m, (z(a) + z(b)) / 2)) - up(m) * 0.04, (slope(m), 0, rr(-0.006, 0.006)), 0.018, jit=0.004, grain=X)
    k.tally("deck")
    arc = np.linspace(-L - 0.1, L + 0.1, 15)
    for s in (-1, 1):                                                      # main beams, cross beams, struts
        pts = [Vector((s * 0.82, y, z(y))) - up(y) * 0.27 for y in arc]
        k.sweep("wood_dark", pts, rect(0.26, 0.36, 0.035), [up(y) for y in arc])
        for t in (-1, 1):
            a, b = Vector((s * 0.82, t * (L - 0.05), -1.25)), Vector((s * 0.82, t * 2.1, z(2.1) - 0.42))
            k.beam("wood_dark", a, b, 0.22, 0.24, up=X, n=4, bow=-0.12 * s * t, wob=0.008)
            c = Vector((s * 0.82, t * 3.55, z(3.55) - 0.4))
            k.beam("wood_dark", a.lerp(b, 0.52), c, 0.16, 0.16, up=X, n=1, caps=False)
    posts = [-3.9, -2.6, -1.3, 0.0, 1.3, 2.6, 3.9]
    for y in posts:
        k.beam("wood_dark", Vector((-W - 0.24, y, z(y))) - up(y) * 0.19, Vector((W + 0.24, y, z(y))) - up(y) * 0.19, 0.17, 0.18, up=up(y), ends=0.03)
    for t in (-1, 1):
        k.beam("wood_dark", (-1.08, t * 2.2, z(2.2) - 0.53), (1.08, t * 2.2, z(2.2) - 0.53), 0.18, 0.18, ends=0.03)
    k.tally("frame")
    for s in (-1, 1):                                                      # railing
        x = s * (W + 0.1)
        for y in posts:
            k.beam("wood", (x, y, z(y) - 0.32), (x + s * 0.02, y, z(y) + 0.92), 0.14, 0.14, n=2, wob=0.01, ends=0.02)
            k.lathe("metal_iron", [(0.04, 0), (0.03, 0.025), (0, 0.03)], 6, (x + s * 0.07, y, z(y) - 0.18), (0, s * math.pi / 2, 0), edge=0.4)
        line = np.linspace(-L + 0.08, L - 0.08, 17)
        k.sweep("wood", [Vector((x + s * 0.015, y, z(y) + 0.93 + 0.012 * math.sin(y * 3))) for y in line], rect(0.17, 0.09, 0.022), Z)
        k.bar("wood", [Vector((x, y, z(y) + 0.13)) for y in line], 0.06, 0.12)
        for a, b in zip([-L + 0.1] + posts, posts + [L - 0.1]):            # a row of wind curls rolls toward the middle of the span
            m, g = (a + b) / 2, 1 if a + b < 0 else -1
            y = m - g * 0.3
            with k.at((x, y, z(y) + 0.15), (0, 0, math.pi / 2), (g, 1, 1)):
                with k.at(rot=(0, -g * slope(m), 0)):
                    curl(k, "paint_teal", 0.94, 0.1, 0.055, n=12, stem=0.2, flat=True)
        for t in (-1, 1):                                                  # end posts
            y = t * (L + 0.0)
            k.box("stone", (0.44, 0.44, 0.4), (s * (W + 0.16), y, -0.06), bev=0.05, skip=("-z",), jit=0.015)
            k.beam("wood_dark", (s * (W + 0.16), y, 0.0), (s * (W + 0.17), y, 1.24), 0.25, 0.25, n=2, wob=0.008, ends=0.02)
            k.box("wood", (0.36, 0.36, 0.09), (s * (W + 0.17), y, 1.27), bev=0.03)
            with k.at((s * (W + 0.17), y, 1.28), (0, 0, math.pi / 2), (-t, 1, 1)):
                curl(k, "wood", 0.5, 0.09, 0.1, n=11, stem=0.3)
            k.ring("rope", 0.155, 0.036, (s * (W + 0.165), y, 0.92), n=8, sides=4)
            k.ring("rope", 0.155, 0.036, (s * (W + 0.165), y, 0.985), n=8, sides=4)
    k.tally("rail")
    for t in (-1, 1):                                                      # stone footings and landing slabs
        with k.at(rot=(0, 0, 0 if t < 0 else math.pi)):
            for r in range(3):
                h, zt = 0.5, -0.12 - r * 0.5
                cuts = [-1.55, -0.55 + rr(-0.2, 0.2), 0.5 + rr(-0.2, 0.2), 1.55] if r % 2 else [-1.6, -0.1 + rr(-0.2, 0.2), 1.6]
                for a, b in zip(cuts, cuts[1:]):
                    k.box("stone", (b - a - 0.012, 1.0 + 0.12 * r, h - 0.006), ((a + b) / 2, -L - 0.3 + 0.06 * r, zt - h / 2), bev=0.055, skip=("-z",), jit=0.018, grain=X)
            for a, b in ((-1.12, -0.35), (-0.35, 0.42), (0.42, 1.12)):
                k.box("stone", (b - a - 0.012, 0.62, 0.22), ((a + b) / 2, -L - 0.32, -0.115), bev=0.035, skip=("-z",), jit=0.006)
            cushion(k, (1.5, -L - 0.62, -0.5), 0.26, (0, -1, 0.6))
            cushion(k, (-1.45, -L + 0.12, -0.3), 0.2, (0, 1, 0.6))
            tuft(k, (-1.4, -L - 0.75, -0.03), 5, 0.34)
            tuft(k, (1.45, -L - 0.7, -0.03), 5, 0.3)
    for s, t in ((-1, -1), (1, 1)):                                        # lanterns on opposite corners
        with k.at((s * (W + 0.17), t * (L + 0.12), 1.0), (0, 0, 0 if t < 0 else math.pi)):
            wall_lantern(k, 0.95, out=0.32)
    k.tally("ends")
    line = [-L - 0.62] + list(np.linspace(-L, L, 25)) + [L + 0.62]
    zz = lambda y: max(z(y), 0.0)
    col_strip(deck, [(-W - 0.02, y, zz(y)) for y in line], [(W + 0.02, y, zz(y)) for y in line], 0.4)
    for t in (-1, 1):
        col_box(deck, (3.1, 1.1, 1.5), (0, t * (L + 0.27), -0.9))
        for s in (-1, 1):                                                  # the struts below: people stood with their heads in them
            deck.beam("stone", (s * 0.82, t * (L - 0.05), -1.25), (s * 0.82, t * 2.1, z(2.1) - 0.42), 0.24, 0.26, up=X, caps=False, rnd=0.5)
    for c, s in ((left, -1), (right, 1)):
        col_wall(c, [(s * (W + 0.1), y, zz(y) - 0.1) for y in np.linspace(-L - 0.12, L + 0.12, 21)], 1.08, 0.16)
        for t in (-1, 1):
            col_box(c, (0.34, 0.34, 1.7), (s * (W + 0.17), t * L, 0.65))   # end posts with their curls
    done("bridge_wood", GROUP, k, {"col_deck": (deck, Vector()), "col_rail_l": (left, Vector()), "col_rail_r": (right, Vector())}, floor=None, ao_dist=1.0, views=[(-50, 10), (90, 2), (0, 5), (130, 26)])


def bridge_stone():
    k, deck, left, right = Kit(), Kit(), Kit(), Kit()
    L, H, W, low = 6.0, 1.35, 1.5, -2.5
    z = lambda y: H * (1 - (y / L) ** 2)
    up = lambda y: Vector((0, 2 * H * y / L ** 2, 1)).normalized()
    # arch: springs at y = +-3.7, z = -2.2 and peaks at z = 0.72
    hs, zs, zk = 3.7, -2.2, 0.72
    R = (hs ** 2 + (zk - zs) ** 2) / (2 * (zk - zs))
    zc = zk - R
    a0 = math.asin((zs - zc) / R)
    ext = lambda y: zc + math.sqrt((R + 0.44) ** 2 - y * y) if abs(y) < (R + 0.44) * math.cos(a0) else low
    for a, b in (((W, -L), (W, L)), ((-W, L), (-W, -L))):
        with k.wall(a, b):
            fill(k, "stone", 0, 2 * L, lambda x: ext(x - L), lambda x: z(x - L) - 0.02, low, 0.42, 0.85, 0.1)
            arch(k, "stone", L, zc, R, 0.5, math.pi - a0, a0, 15, -0.15, 0.55, 0.045, (), 0.012, key=0.12, flat=("+y",))
            for s in (-1, 1):                                              # impost stones where the arch lands
                k.box("stone", (0.95, 0.75, 0.3), (L + s * (hs + 0.34), 0.18, zs - 0.12), bev=0.05, jit=0.015)
                k.box("stone", (1.2, 0.85, 0.5), (L + s * (hs + 0.42), 0.18, zs - 0.45), bev=0.07, jit=0.02)
            with k.at((L, -0.2, zk + 0.13)):                               # wind swirl on the key stone
                relief(k, "stone_dark", [Vector((x * 0.95 + 0.04, 0, zz)) for x, zz in breeze(0.135, 0.22, 1.3, n=12)], FRONT, 0.065, 0.025, 0.6)
    for i in range(15):                                                    # courses of the barrel
        q = [lerp(a0, math.pi - a0, (i + e) / 15) for e in (0, 1)]
        for x0, x1 in ((1.0, 0.25 if i % 2 else -0.3), (0.25 if i % 2 else -0.3, -1.0)):
            k.poly("stone", [(x, math.cos(e) * R, zc + math.sin(e) * R) for e in q for x in (x0, x1)], [(2, 3, 1, 0)], X)
    for t in (-1, 1):                                                      # inner faces of the piers, ends
        k.poly("stone_dark", [(-W, t * hs, low), (W, t * hs, low), (W, t * hs, zs + 0.02), (-W, t * hs, zs + 0.02)], [(3, 2, 1, 0) if t < 0 else (0, 1, 2, 3)], X)
        with k.wall((-W * -t, t * L), (W * -t, t * L)) if t > 0 else k.wall((-W, -L), (W, -L)):
            stones(k, "stone", 0, 2 * W, low, -0.02, 0.09, 0.9, 6, bev=0.05, sides=False)
        k.poly("stone_dark", [(-W, t * (L - 0.012), low), (W, t * (L - 0.012), low), (W, t * (L - 0.012), -0.04), (-W, t * (L - 0.012), -0.04)], [(0, 1, 2, 3) if t < 0 else (3, 2, 1, 0)], X)
        for x in (-W, W):                                                  # fills the seam in the corners
            k.box("stone", (0.1, 0.1, 0.06 - low), (x - 0.02 * x / W, t * (L - 0.02), low / 2 + 0.03), bev=0, skip=("-z", "+z"))
    k.tally("body")
    # flagstones
    ys = along(z, -L, L, 0.44)
    P = lambda x, y, h=0.0: Vector((x, y, z(y))) + up(y) * h
    k.grid("stone_dark", lambda u, v: P(lerp(-1.2, 1.2, u), lerp(-L, L, v), -0.055), 1, 22, X)
    for i, (a, b) in enumerate(zip(ys, ys[1:])):
        cuts = [-1.19] + sorted(x + rr(-0.12, 0.12) for x in ((-0.45, 0.35) if i % 2 else (-0.75, 0.05, 0.7))) + [1.19]
        for c, d in zip(cuts, cuts[1:]):
            g = 0.012
            k.plate("stone", [P(c + g, a + g, -0.055), P(d - g, a + g, -0.055), P(d - g, b - g, -0.055), P(c + g, b - g, -0.055)], up((a + b) / 2), 0.055 + rr(-0.012, 0.008), 0.028, False)
    k.tally("deck")
    # parapets follow the hump
    ps = along(z, -L + 0.32, L - 0.32, 0.88)
    for s in (-1, 1):
        for a, b in zip(ps, ps[1:]):
            for x0, x1, h0, h1, sk, bev in ((1.18, 1.56, -0.06, 0.48, ("-z",), 0.045), (1.1, 1.64, 0.475, 0.63, (), 0.045)):
                cs = []
                for c in range(8):
                    y = (b - 0.006) if c & 2 else (a + 0.006)
                    cs.append(Vector((s * (x1 if (c & 1) == (s > 0) else x0), y, z(y) + (h1 + rr(-0.012, 0.012) if c & 4 else h0))))
                k.hexa("stone", cs, bev, sk, Y, flat=("+z",) if sk else ())
        for t in (-1, 1):                                                  # end pillars
            p = Vector((s * 1.37, t * (L - 0.02), 0))
            k.box("stone", (0.66, 0.66, 0.5), p + Z * 0.12, (0, 0, rr(-0.03, 0.03)), 0.06, ("-z",), jit=0.02)
            k.box("stone", (0.58, 0.58, 0.5), p + Z * 0.6, (0, 0, rr(-0.04, 0.04)), 0.06, ("-z",), jit=0.018)
            k.box("stone", (0.74, 0.74, 0.16), p + Z * 0.92, (rr(-0.01, 0.01), rr(-0.01, 0.01), rr(-0.03, 0.03)), 0.045, jit=0.012)
            if s == t:
                with k.at(p + Vector((0, 0, 1.62))):
                    lantern(k, 1.15)
                with k.at(p + Z * 0.98, (0, 0, math.pi / 2), (-t, 1, 1)):
                    k.tube("metal_iron", [(-0.16, 0, 0), (-0.17, 0, 0.4), (-0.1, 0, 0.62), (0.0, 0, 0.655), (0.05, 0, 0.6)], [0.035, 0.03, 0.026, 0.022, 0.014], 6, up=Y)
            else:
                k.ball("stone", (0.24, 0.24, 0.22), p + Z * 1.17, sides=9, rings=6, wob=0.12)
    k.tally("parapet")
    for s, y, zz, r in ((1, -3.0, 0.62, 0.28), (1, 2.2, 1.0, 0.2), (-1, 1.0, 1.3, 0.24), (-1, 3.6, 0.4, 0.3)):          # moss, grass, hanging green
        pad(k, (s * 1.62, y, zz + 0.38), r)
    for s, t in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
        cushion(k, (s * 1.62, t * 4.6, -1.9 + rr(-0.2, 0.2)), rr(0.26, 0.36), (s, 0, 0.5))
        cushion(k, (s * 1.62, t * 4.1, -2.2), rr(0.2, 0.28), (s, 0, 0.5))
        tuft(k, (s * 1.78, t * 6.1, -0.02), 5, 0.36)
    ivy(k, [(1.62, -4.75 + 0.14 * math.sin(i * 1.5), 0.95 - i * 0.34) for i in range(8)], 56, 0.3, (0.17, 0.27), blooms="petal_white", normal=(1, 0, 0))
    ivy(k, [(-1.62, 4.4 + 0.14 * math.sin(i * 1.5), 1.05 - i * 0.34) for i in range(7)], 44, 0.28, (0.17, 0.26), normal=(-1, 0, 0))
    k.tally("green")
    line = np.linspace(-L, L, 27)
    col_strip(deck, [(-W, y, z(y)) for y in line], [(W, y, z(y)) for y in line], 0.5)
    for t in (-1, 1):
        col_box(deck, (2 * W + 0.1, L - hs, -low - 0.2), (0, t * (L + hs) / 2, (low - 0.2) / 2))
    under = lambda y: zc + math.sqrt(max(R * R - y * y, 0))                # and the vault, for whoever wades below it
    line = np.linspace(-hs, hs, 13)
    for a, b in zip(line, line[1:]):
        vs = [(s * (W + 0.05), y, h) for low_, high_ in ((0, 1), ) for e in (low_, high_) for y in (a, b) for h in (under(y) if e == 0 else max(under(y) + 0.05, z(y) - 0.4), ) for s in (-1, 1)]
        deck.poly("stone", vs, [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)], rnd=0.5, convex=True)
    for c, s in ((left, -1), (right, 1)):
        col_wall(c, [(s * 1.38, y, z(y) - 0.1) for y in np.linspace(-L - 0.3, L + 0.3, 23)], 0.74, 0.44)
        for t in (-1, 1):
            col_box(c, (0.6, 0.6, 1.9 if s == t else 1.3), (s * 1.37, t * (L - 0.02), 0.95 if s == t else 0.65))   # end pillars, two of them with a lantern
    done("bridge_stone", GROUP, k, {"col_deck": (deck, Vector()), "col_rail_l": (left, Vector()), "col_rail_r": (right, Vector())}, floor=None, ao_dist=1.2, views=[(-50, 10), (90, 2), (0, 6), (130, 26)])


# ------------------------------------------------------------------ piers
def pile_post(k, x, y, top, r=0.14, bottom=-4.0, wrap=True, band=True):
    """Weathered log driven into the sea bed, mossy at the water line."""
    lean = rr(-0.05, 0.05), rr(-0.05, 0.05)
    n = 5
    pts = [Vector((x + lean[0] * (1 - i / n), y + lean[1] * (1 - i / n), lerp(bottom, top, i / n))) for i in range(n + 1)]
    k.tube("wood_dark", pts + [pts[-1] + Z * 0.03], [r * 1.12, r * 1.08, r * 1.05, r * 1.02, r, r * 0.98, r * 0.8], 9, up=Y)
    if band:
        k.lathe("moss", [(r * 0.85, -1.06), (r * 1.2, -0.95), (r * 1.22, -0.72), (r * 0.85, -0.58)], 9, (x, y, 0), wob=0.35)
    if wrap and top > 0.3:
        void = Kit()                                                       # the dice of the three separate rings that sat here once
        for i in range(3):
            void.ring("wood", 1, 0.1, (rr(-0.04, 0.04), rr(-0.04, 0.04), 0), n=3, sides=3)
        with k.at((x, y, 0)), own_dice(x, y, top):
            wound(k, r * 1.0, 0.034, top - 0.25, 3.15, 11, 6, 0.064, rr(0, TAU), rr(-0.05, 0.05))


def planking(k, x0, x1, y0, y1, w, joint=False):
    """Deck boards across X, tops at z = 0."""
    n = round((y1 - y0) / w)
    for i in range(n):
        a, b = lerp(y0, y1, i / n), lerp(y0, y1, (i + 1) / n)
        cuts = [x0 + rr(-0.05, 0.05), x1 + rr(-0.05, 0.05)]
        if joint:
            cuts.insert(1, (x0 + x1) / 2 + (0.85 if i % 2 else -0.85) + rr(-0.1, 0.1))
        for c, d in zip(cuts, cuts[1:]):
            k.box("plank", (d - c - 0.012, b - a - 0.016, 0.085), ((c + d) / 2, (a + b) / 2, -0.045 + rr(-0.007, 0.002)), (rr(-0.006, 0.006), 0, rr(-0.004, 0.004)), 0.02, jit=0.004, grain=X)


def pier_solids(w, l, long, cross, posts, braces, ropes):
    """What one stands on and bumps into, in pieces: the camera stays below the deck, but it may pass behind the slim posts and look between braces and ropes
    (col_rail). When the pier was one single solid, the lens was pushed into the head of everybody who swam below it."""
    deck, rails, kids = Kit(), Kit(), {}
    col_box(deck, (w, l, 0.1), (0, 0, -0.05))
    for x in long:
        col_box(deck, (0.17, l - 0.02, 0.22), (x, 0, -0.2))
    for y, half in cross:
        col_box(deck, (half * 2, 0.2, 0.22), (0, y, -0.41))
    for i, (x, y, top, r) in enumerate(posts):
        post = Kit()
        post.tube("stone", [(x, y, -4.0), (x, y, top + 0.03)], r * 1.04, 8, up=Y)
        kids[f"col_post_{i + 1}"] = (post, Vector())
    for a, b, up in braces:
        rails.bar("stone", [a, b], 0.13, 0.15, up=up)
    for a, b, sag in ropes:
        rope(rails, a, b, 0.034, sag, 8, 5, plain=True)
    return deck, {"col_deck": (deck, Vector()), "col_rail": (rails, Vector()), **kids}


def pier_straight():
    k = Kit()
    planking(k, -1.2, 1.2, -2.0, 2.0, 0.29)
    for x in (-0.92, 0, 0.92):
        k.beam("wood_dark", (x, -2.0, -0.2), (x, 2.0, -0.2), 0.17, 0.22, caps=True)
    for y in (-1.0, 1.0):
        k.beam("wood_dark", (-1.55, y, -0.41), (1.55, y, -0.41), 0.2, 0.22, n=2, wob=0.01, ends=0.03)
        for s in (-1, 1):
            pile_post(k, s * 1.32, y, 0.62 if y < 0 else 0.5)
        k.beam("wood_dark", (-1.3, y + 0.12, -0.75), (1.3, y + 0.12, -2.6), 0.13, 0.15, up=Y, ends=0.02)
        k.beam("wood_dark", (1.3, y - 0.12, -0.75), (-1.3, y - 0.12, -2.6), 0.13, 0.15, up=Y, ends=0.02)
    for s in (-1, 1):
        rope(k, (s * 1.32, -1.0, 0.43), (s * 1.32, 1.0, 0.33), 0.034, 0.2, 8, 6, sway=lambda f: 0.35 * math.sin(math.pi * f))
    buoy(k, (1.5, -1.0, 0.1), 0.13)
    rope(k, (1.34, -1.0, 0.38), (1.5, -1.0, 0.1), 0.018, 0, 1, 4)
    for x, y in ((-0.92, -1.45), (0.0, -0.4), (0.92, 1.4), (-0.92, 0.6)):
        cushion(k, (x * 1.32, y, -0.1), 0.13, (x, 0, 0.6), n=7)
    dice = random.getstate()
    _, solids = pier_solids(2.42, 4.0, (-0.92, 0, 0.92), [(y, 1.55) for y in (-1.0, 1.0)], [(s * 1.32, y, 0.62 if y < 0 else 0.5, 0.14) for y in (-1.0, 1.0) for s in (-1, 1)],
                            [((s * 1.3, y - s * 0.12, -0.75), (-s * 1.3, y - s * 0.12, -2.6), Y) for y in (-1.0, 1.0) for s in (-1, 1)],
                            [((s * 1.32, -1.0, 0.43), (s * 1.32, 1.0, 0.33), 0.2) for s in (-1, 1)])
    random.setstate(dice)
    done("pier_straight", GROUP, k, solids, floor=None, ao_dist=0.9)


def pier_end():
    k = Kit()
    planking(k, -3.0, 3.0, -2.0, 2.0, 0.29, True)
    for x in (-2.7, -1.35, 0, 1.35, 2.7):
        k.beam("wood_dark", (x, -1.98, -0.2), (x, 1.98, -0.2), 0.17, 0.22)
    for y in (-1.6, 1.6):
        k.beam("wood_dark", (-3.3, y, -0.41), (3.3, y, -0.41), 0.2, 0.22, n=3, wob=0.01, ends=0.03)
        for x in (-3.12, -1.05, 1.05, 3.12):
            edge = abs(x) > 2
            pile_post(k, x, y - 0.13 if not edge and y < 0 else y, (0.85 if y < 0 else 0.62) if edge else (-0.3 if y > 0 else -0.28), 0.15 if edge else 0.13, wrap=edge)
        for x0, x1 in ((-3.0, -1.1), (1.1, 3.0)):
            k.beam("wood_dark", (x0, y + 0.13, -0.8), (x1, y + 0.13, -2.7), 0.13, 0.15, up=Y, ends=0.02)
    for s in (-1, 1):
        k.beam("wood_dark", (s * 3.0, -1.5, -0.8), (s * 3.0, 1.5, -2.5), 0.13, 0.15, up=X, ends=0.02)
        k.beam("wood", (s * 3.0, -2.0, 0.045), (s * 3.0, 2.0 if s < 0 else -0.35, 0.045), 0.13, 0.11, ends=0.02)       # kerbs; open at the ladder
    k.beam("wood", (3.0, 0.62, 0.045), (3.0, 2.0, 0.045), 0.13, 0.11, ends=0.02)
    k.beam("wood", (-3.0, -1.97, 0.045), (3.0, -1.97, 0.045), 0.13, 0.11, ends=0.02)
    k.tally("deck")
    for x, y in ((-2.0, -1.55), (2.0, -1.55)):                             # bollards
        with k.at((x, y, 0)):
            k.lathe("metal_iron", [(0.23, 0), (0.23, 0.035), (0.13, 0.06), (0.115, 0.3), (0.2, 0.36), (0.215, 0.43), (0.16, 0.49), (0, 0.5)], 12, edge=[0.3, 0.8, 0, 0, 0.6, 0.6, 0])
            void = Kit()                                                   # the dice of the rings that sat here once
            for i in range(3):
                void.ring("wood", 1, 0.1, (rr(-0.06, 0.06), rr(-0.06, 0.06), 0), n=3, sides=3)
    void = Kit()
    rope(void, (0, 0, 0), (1, 0, 0), 0.036, 0.0, 3, 5)
    # The mooring ropes, each one single rope: three turns round the bollard, then on its way.
    r = 0.034
    turn = lambda x, a0, a1, n, z0, z1: [Vector((x, -1.55, 0)) + pol(0.115 + r * 0.95 + 0.010 * math.sin(3 * lerp(a0, a1, i / n)), lerp(a0, a1, i / n), lerp(z0, z1, i / n)) for i in range(n + 1)]
    way = turn(2.0, 0.4, 0.4 - TAU * 3.05, 36, 0.27, 0.075) + [Vector(q) for q in ((1.80, -1.21, r + 0.004), (1.62, -1.20, r), (1.50, -1.32, r), (1.34, -1.33, r), (1.27, -1.05, r))]
    coil(k, (0.95, -0.78, 0.0), 0.3, 0.036, 4, per=16, sides=7, tail=[q - Vector((0.95, -0.78, 0)) for q in line(way, r * 2.3)])
    for i in range(2):
        rope(void, (0, 0, 0), (1, 0, 0), 0.036, 0.0, 3, 5)
    way = turn(-2.0, 1.2, 1.2 + TAU * 2.42, 30, 0.27, 0.10) + [Vector(q) for q in ((-2.10, -1.78, 0.125), (-2.10, -1.93, 0.135), (-2.10, -2.03, 0.120), (-2.105, -2.085, 0.04), (-2.11, -2.10, -0.10),
                                                            (-2.13, -2.13, -0.45), (-2.17, -2.18, -0.9), (-2.2, -2.2, -1.3))]
    k.laid(line(way, r * 2.0), r, 7, sway=lambda f: 0.6 * clamp((f - 0.68) / 0.32))
    for s in (-1, 1):
        rope(k, (s * 3.12, -1.6, 0.62), (s * 3.12, 1.6, 0.42), 0.034, 0.24, 9, 6, sway=lambda f: 0.35 * math.sin(math.pi * f)) if s < 0 else None
    # ladder on the +X side, wide enough for a body with a backpack: 0.44 m between the rails held everybody back who swam straight at it
    for y in (-0.22, 0.52):
        k.tube("wood", [(3.17, y, -2.4), (3.17, y, 0.72), (3.12, y, 0.86), (2.98, y, 0.92)], 0.05, 7, up=Y)
    for i in range(8):
        k.tube("wood", [(3.17, -0.23, 0.12 - i * 0.32), (3.17, 0.53, 0.12 - i * 0.32)], 0.036, 6, caps=False)
    # lamp post at the seaward corner
    k.beam("wood_dark", (-2.62, 1.35, 0.0), (-2.6, 1.35, 2.5), 0.17, 0.17, n=3, wob=0.012, taper=0.85, ends=0.02)
    k.box("wood", (0.34, 0.34, 0.12), (-2.62, 1.35, 0.05), bev=0.025, skip=("-z",))
    with k.at((-2.6, 1.35, 2.4), (0, 0, 0), (1, 1, 1)):
        curl(k, "wood", 0.62, 0.09, 0.09, n=12, stem=0.3)
    k.beam("wood", (-2.6, 1.35, 1.95), (-2.3, 1.35, 2.32), 0.07, 0.07, up=Y, caps=False)
    k.beam("wood", (-2.66, 1.35, 2.32), (-2.02, 1.35, 2.35), 0.09, 0.09, up=Y, ends=0.015)
    with k.at((-2.12, 1.35, 2.3)):
        lantern(k, 1.1)
    # goods and gear
    barrel(k, 0.29, 0.76, (-2.45, 0.55, 0))
    crate(k, (0.62, 0.5, 0.36), (-1.75, 1.3, 0), (0, 0, 0.12), slats=2)
    for i in range(6):                                                     # a net spills out of the crate
        k.ball("rope", (0.17, 0.13, 0.08), (-1.75 + rr(-0.16, 0.16), 1.3 + rr(-0.1, 0.1), 0.34), (0, 0, rr(0, 3)), 7, 4, wob=0.5)
    for i, x in enumerate((-1.62, -1.86)):
        k.ball("cloth_coral" if i else "cloth_cream", 0.085, (x, 1.22 + i * 0.13, 0.44), sides=8, rings=5)
    life_ring(k, (-3.31, 1.6, 0.2), rot=(math.pi / 2, 0, math.pi / 2))
    buoy(k, (3.33, -1.62, 0.3), 0.14, "paint_teal", "cloth_cream")
    buoy(k, (3.27, -1.78, 0.12), 0.12)
    for p in ((-3.05, -0.8, -0.1), (3.05, -1.0, -0.12), (0.6, -2.02, -0.12), (-1.4, -2.02, -0.1)):
        cushion(k, p, 0.14, (p[0] if abs(p[0]) > 3 else 0, p[1] if p[1] < -2 else 0, 0.8), n=7)
    k.tally("gear")
    dice = random.getstate()
    deck, solids = pier_solids(6.04, 4.0, (-2.7, -1.35, 0, 1.35, 2.7), [(y, 3.3) for y in (-1.6, 1.6)],
                               [(x, y - 0.13 if abs(x) < 2 and y < 0 else y, (0.85 if y < 0 else 0.62) if abs(x) > 2 else -0.3, 0.15 if abs(x) > 2 else 0.13) for y in (-1.6, 1.6) for x in (-3.12, -1.05, 1.05, 3.12)],
                               [((x0, y + 0.13, -0.8), (x1, y + 0.13, -2.7), Y) for y in (-1.6, 1.6) for x0, x1 in ((-3.0, -1.1), (1.1, 3.0))] + [((s * 3.0, -1.5, -0.8), (s * 3.0, 1.5, -2.5), X) for s in (-1, 1)],
                               [((-3.12, -1.6, 0.62), (-3.12, 1.6, 0.42), 0.24)])
    for size, at in (((0.13, 4.0, 0.11), (-3.0, 0, 0.045)), ((0.13, 1.65, 0.11), (3.0, -1.175, 0.045)), ((0.13, 1.38, 0.11), (3.0, 1.31, 0.045)), ((6.0, 0.13, 0.11), (0, -1.97, 0.045))):
        col_box(deck, size, at)                                            # kerbs
    ladder, lamp, crates = Kit(), Kit(), Kit()
    for y in (-0.22, 0.52):
        ladder.tube("stone", [(3.17, y, -2.4), (3.17, y, 0.72), (3.12, y, 0.86), (2.98, y, 0.92)], 0.05, 7, up=Y)
    for i in range(8):
        ladder.tube("stone", [(3.17, -0.23, 0.12 - i * 0.32), (3.17, 0.53, 0.12 - i * 0.32)], 0.036, 6, caps=False)
    col_box(lamp, (0.17, 0.17, 2.5), (-2.61, 1.35, 1.25))
    col_box(lamp, (0.34, 0.34, 0.12), (-2.62, 1.35, 0.05))
    col_box(crates, (0.62, 0.5, 0.38), (-1.75, 1.3, 0.19), (0, 0, 0.12))
    solids.update(col_rail_ladder=(ladder, Vector()), col_lamp=(lamp, Vector()), col_crate=(crates, Vector()))
    for name, at, r, h in (("col_bollard_1", (-2.0, -1.55, 0), 0.215, 0.5), ("col_bollard_2", (2.0, -1.55, 0), 0.215, 0.5), ("col_barrel", (-2.45, 0.55, 0), 0.29, 0.76), ("col_coil", (0.95, -0.78, 0), 0.335, 0.22)):
        round_ = Kit()
        round_.lathe("stone", [(r, -0.02), (r, h), (0, h)], 10, at)
        solids[name] = (round_, Vector())
    random.setstate(dice)
    done("pier_end", GROUP, k, solids, floor=None, ao_dist=0.9)


# ------------------------------------------------------------------ stairs_stone
def stairs_stone():
    k, ramp = Kit(), Kit()
    for i in range(1, 11):                                                 # nosings lie on z = (y + 2) / 2
        y0, zt = -2.0 + 0.4 * i, 0.2 * i
        cuts = [-1.5] + sorted(x + rr(-0.14, 0.14) for x in ((-0.5, 0.5) if i % 2 else (-0.8, 0.1, 0.85))) + [1.5]
        for j, (a, b) in enumerate(zip(cuts, cuts[1:])):
            if (i, j) in ((4, 1), (8, 2)):                                     # cracked through, one half has settled
                m = lerp(a, b, 0.42)
                k.box("stone", (m - a - 0.02, 0.5, 0.26), ((a + m) / 2, y0 + 0.25, zt - 0.13), (0.0, 0.012, 0.015), 0.04, ("-z", "+y"), jit=0.012, grain=X)
                k.box("stone", (b - m - 0.02, 0.5, 0.26), ((m + b) / 2, y0 + 0.235, zt - 0.158), (0.035, 0.030, -0.03), 0.04, ("-z", "+y"), jit=0.012, grain=X)
                continue
            k.box("stone", (b - a - 0.01, 0.5, 0.26), ((a + b) / 2, y0 + 0.25 + rr(-0.006, 0.01), zt - 0.13 + rr(-0.006, 0.004)), (0, 0, rr(-0.005, 0.005)), 0.04, ("-z", "+y"), jit=0.007, grain=X)
    k.deform(lambda p: p - Z * 0.028 * smooth(1.2, 0.15, abs(p.x)))         # worn hollow where everybody walks
    for a, b in ((-1.5, -0.6), (-0.6, 0.55), (0.55, 1.5)):                 # flat stone before the first step
        k.box("stone", (b - a - 0.012, 0.52, 0.24), ((a + b) / 2, -1.85, -0.09), bev=0.04, skip=("-z",), jit=0.01)
    top = lambda y: clamp((y + 2) / 2, 0.0, 2.0)
    for s in (-1, 1):                                                      # sloping kerbs on low walls of field stone
        ys = [-2.2, -1.42, -0.55, 0.3, 1.15, 1.92, 2.5]
        for i, (a, b) in enumerate(zip(ys, ys[1:])):
            za, zb, cs = top(a) + rr(-0.012, 0.012), top(b) + rr(-0.012, 0.012), []
            for c in range(8):
                y, zz = (b - 0.007, zb) if c & 2 else (a + 0.007, za)
                low = -0.4 if i == 0 else zz - 0.34
                cs.append(Vector((s * (1.5 if (c & 1) == (s < 0) else 1.9) + rr(-0.012, 0.012), y, zz + 0.2 if c & 4 else low)))
            k.hexa("stone", cs, 0.055, (), Y)
        with k.wall((1.76, -2.15), (1.76, 2.44)) if s > 0 else k.wall((-1.76, 2.44), (-1.76, -2.15)):
            fill(k, "stone", 0, 4.59, lambda x: -0.4, lambda x: top(x - 2.15 if s > 0 else 2.44 - x) - 0.06, -0.4, 0.42, 0.72, 0.09)
    with k.wall((1.82, 2.42), (-1.82, 2.42)):
        fill(k, "stone", 0, 3.64, lambda x: -0.4, lambda x: 1.94, -0.4, 0.47, 0.8, 0.09)
    k.poly("stone_dark", [(-1.52, -2.0, -0.25), (1.52, -2.0, -0.25), (1.52, 2.3, 1.9), (-1.52, 2.3, 1.9)], [(0, 1, 2, 3)], X)      # dark core: no light through the joints
    for s in (-1, 1):
        k.sweep("stone_dark", [(s * 1.7, -2.05, -0.07), (s * 1.7, 2.0, 1.93), (s * 1.7, 2.44, 1.93)], rect(0.3, 0.36, 0), Z, chamfers=False)
    for x in (-1.8, 1.8):                                                  # fills the seam in the back corners
        k.box("stone", (0.1, 0.1, 2.3), (x, 2.44, 0.75), bev=0, skip=("-z", "+z"))
    k.box("stone", (3.0, 0.3, 0.3), (0, 2.4, 1.84), bev=0.03, skip=("-z", "-y"), jit=0.004)
    for s, y, r in ((-1, -1.0, 0.2), (1, 0.7, 0.24), (-1, 1.5, 0.18), (1, -1.7, 0.2)):
        pad(k, (s * 1.7, y, (y + 2) / 2 + 0.17), r)
        cushion(k, (s * 1.93, y + 0.3, 0.06), r * 1.1, (s, 0, 1), 0.5)
    for x, i, r in ((-1.36, 2, 0.17), (-1.30, 3, 0.12), (1.36, 5, 0.18), (-1.38, 8, 0.20), (1.38, 10, 0.13)):      # and moss where nobody does
        pad(k, (x, -2.0 + 0.4 * i - 0.09, 0.2 * (i - 1) + 0.01), r)
    for x, i, n, L in ((-1.2, 3, 5, 0.26), (0.72, 6, 4, 0.20), (1.22, 6, 5, 0.28), (1.25, 8, 4, 0.24), (-0.3, 9, 4, 0.20), (-1.28, 9, 5, 0.27)):
        tuft(k, (x, -2.0 + 0.4 * i - 0.02, 0.2 * (i - 1) - 0.02), n, L)
    side = [(-2.2, 0.2), (-2.0, 0.2), (2.0, 2.2), (2.5, 2.2), (2.5, -0.4), (-2.2, -0.4)]
    # Real steps. On a smooth ramp the feet hung in the air above the back of every tread.
    for i in range(0, 11):
        y0, z0, z1 = -2.0 + 0.4 * i + 0.01, 0.2 * i - 0.24 if i else -0.4, 0.2 * i - (0.014 if i else 0.0)
        col_box(ramp, (3.0, 2.5 - y0, z1 - z0), (0, (y0 + 2.5) / 2, (z0 + z1) / 2))
    for p, x0, x1 in ((side, -1.9, -1.5), (side, 1.5, 1.9)):
        n = len(p)
        vs = [(x, y, z) for x in (x0, x1) for y, z in p]
        ramp.poly("stone", vs, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], rnd=0.5, convex=True)
    done("stairs_stone", GROUP, k, {"col_ramp": (ramp, Vector())}, ao_dist=0.8)


# ------------------------------------------------------------------ ruins
def chunk(k, mat, poly, y0, y1, bev=0.055, d=0.0):
    """Squared stone through the whole wall. poly: convex (x, z) outline, counter-clockwise seen from the front."""
    if len(poly) == 4:                                                     # the usual case: chamfered all round
        return k.hexa(mat, [(*poly[i][:1], y, poly[i][1]) for i, y in ((0, y0 - d), (1, y0 - d), (0, y1 + d), (1, y1 + d), (3, y0 - d), (2, y0 - d), (3, y1 + d), (2, y1 + d))], bev, (), X)
    m = (y0 + y1) / 2
    ring = list(zip(poly, poly[1:] + poly[:1]))
    area = abs(sum(a[0] * b[1] - b[0] * a[1] for a, b in ring)) / 2
    bev = min(bev, 1.1 * area / sum(math.dist(a, b) for a, b in ring))     # at most 0.55 of the inner radius
    P = [Vector((x, m, z)) for x, z in poly]
    r = random.random()
    k.plate(mat, P, FRONT, m - y0 + d, bev, True, X, r)
    k.plate(mat, P[::-1], -FRONT, y1 - m + d, bev, True, X, r)


def broken_wall(k, x0, x1, top, T=0.6, h=0.42, w=0.78, z0=-0.35, H=9.0, holes=(), ring=None, mossy=0.55, lean=0.0):
    """Courses of through stones under a ragged line top(x). holes: (x0, x1, z0, z1). ring: (x, z, radius) of an arch the
    stones have to stop at. Moss grows on stones with nothing on them."""
    z, r, below = z0, 0, [(-99, 99)]
    while z < H:
        hh, kept = h * rr(0.88, 1.14), []
        x, first = x0 + rr(-0.05, 0.05), True
        end = x1 + rr(-0.05, 0.05)
        while x < end - 1e-3:
            ww = w * rr(0.72, 1.32) * (0.6 if first and r % 2 else 1)
            first = False
            if end - x - ww < w * 0.45:
                ww = end - x
            for a, b, za, zb in holes:                                     # joints snap to openings
                if za < z + hh / 2 < zb:
                    if x < a - 0.1 < x + ww or x < a < x + ww:
                        ww = a - x
                    elif a - 1e-3 <= x < b:
                        ww = b - x
            m, zm = x + ww / 2, z + hh / 2
            inside = any(a - 1e-3 < m < b + 1e-3 and za < zm < zb for a, b, za, zb in holes)
            held = sum(max(0, min(x + ww, b) - max(x, a)) for a, b in below) / ww
            if ring and math.hypot(m - ring[0], zm - ring[1]) < ring[2] + 0.35 or any(abs(zm - zb) < h for a, b, za, zb in holes if a - 0.2 < m < b + 0.2):
                held = 1                                                   # carried by the arch or by a lintel
            if z + hh * 0.55 < top(m) and not inside and held > 0.7:
                kept.append((x, x + ww))
                j = lambda: rr(-0.012, 0.012)
                cell = [(x + 0.004 + j() * 0.3, z + 0.002), (x + ww - 0.004 + j() * 0.3, z + 0.002), (x + ww - 0.004 + j() * 0.3, z + hh - 0.002 + j() * 0.4), (x + 0.004 + j() * 0.3, z + hh - 0.002 + j() * 0.4)]
                if ring:
                    d = Vector((m - ring[0], zm - ring[1]))
                    if d.length < ring[2] - 0.12:
                        x += ww
                        continue
                    d.normalize()
                    q = Vector((ring[0], ring[1])) + d * ring[2]
                    t = Vector((-d.y, d.x))
                    cell = clip(cell, tuple(q + t), tuple(q - t))
                area = abs(sum(p[0] * q[1] - q[0] * p[1] for p, q in zip(cell, cell[1:] + cell[:1]))) / 2 if len(cell) > 2 else 0
                if area > 0.035:
                    o = rr(-0.025, 0.025)
                    chunk(k, "stone", [p for i, p in enumerate(cell) if math.dist(p, cell[i - 1]) > 0.03], -T / 2 + o, T / 2 + o, 0.05 * rr(0.8, 1.3), rr(-0.012, 0.02))
                    if z + hh * 1.6 >= top(m) and random.random() < mossy:
                        pad(k, (m + rr(-0.12, 0.12), o + rr(-0.12, 0.12), z + hh), min(ww * 0.5, T * 0.55) * rr(0.8, 1.2))
            x += ww
        z += hh
        r += 1
        below = kept


def rubble(k, spots, mat="stone"):
    """Fallen blocks: (x, y, size)."""
    for x, y, q in spots:
        k.box(mat, (q * rr(1.1, 1.5), q * rr(0.8, 1.0), q * rr(0.65, 0.85)), (x, y, q * 0.27), (rr(-0.3, 0.3), rr(-0.3, 0.3), rr(0, 3.1)), 0.05, jit=q * 0.06)
        if q > 0.42:
            pad(k, (x + rr(-0.1, 0.1), y + rr(-0.1, 0.1), q * 0.62), q * 0.42)


def drum(k, r0, r1, z0, z1, flutes=12, broken=0.0, seed=0, bev=0.035):
    """Fluted column drum standing at the origin of the current frame. broken: how far the top is torn down."""
    n = flutes * 2
    g = lambda i: 1.0 if i % 2 else 0.885
    tear = lambda i: broken * max(0, 0.5 + 0.42 * math.cos(TAU * i / n - seed) + 0.45 * noise.noise(Vector((math.cos(TAU * i / n) * 1.6 + seed, math.sin(TAU * i / n) * 1.6, 1.0)))) if broken else 0.0
    rows = [(r0 - bev, z0), (r0, z0 + bev), (r1, z1 - bev), (r1 - bev, z1)]
    vs = [pol(r * g(i), TAU * i / n, z - (tear(i) if j > 1 else 0)) for j, (r, z) in enumerate(rows) for i in range(n)]
    fs = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(3) for i in range(n)]
    edge = [0.7] * n + [0.0] * n + [0.7] * n
    fs.append(tuple(range(n))[::-1])
    if broken:
        vs.append(Vector((r1 * 0.15 * math.cos(seed), r1 * 0.15 * math.sin(seed), z1 - broken * 0.62)))
        fs += [(3 * n + i, 3 * n + (i + 1) % n, 4 * n) for i in range(n)]
        edge += [0.0] * (n + 1)
    else:
        fs.append(tuple(range(3 * n, 4 * n)))
        edge += [0.0, 0.0]
    k.poly("stone", vs, fs, Z, edge=edge)


def column_base(k, s=1.0):
    k.box("stone", (1.16 * s, 1.16 * s, 0.62), (0, 0, -0.03), bev=0.055, skip=("-z",), jit=0.018)
    k.lathe("stone", [(0.55 * s, 0.27), (0.58 * s, 0.33), (0.55 * s, 0.41), (0.47 * s, 0.44), (0.47 * s, 0.48), (0.3 * s, 0.5)], 18, edge=[0, 0.8, 0.4, 0, 0.5], wob=0.04)


def ruin_arch():
    k = Kit()
    zc, R, T, D = 2.92, 1.25, 0.6, 0.46
    for s, H in ((-1, 2.92), (1, 2.92)):                                   # piers
        z, i = -0.35, 0
        while z < H - 0.01:
            h = min(rr(0.4, 0.52), H - z)
            if H - z - h < 0.25:
                h = H - z
            for a, b in (((0, 0.88),) if i % 3 == 1 else ((0, 0.5), (0.5, 0.88)) if i % 2 else ((0, 0.36), (0.36, 0.88))):
                xa, xb = s * (R + a), s * (R + b)
                xa, xb = min(xa, xb) + 0.004, max(xa, xb) - 0.004
                o = rr(-0.02, 0.02)
                chunk(k, "stone", [(xa, z), (xb, z), (xb, z + h - 0.004), (xa, z + h - 0.004)], -D + o, D + o, 0.055, rr(-0.01, 0.02))
            z += h
            i += 1
        k.box("stone", (1.12, 1.16, 0.4), (s * (R + 0.44), 0, 0.06), (0, 0, rr(-0.03, 0.03)), 0.07, ("-z",), jit=0.02)
        k.box("stone", (1.06, 1.1, 0.2), (s * (R + 0.42), 0, zc - 0.08), (0, rr(-0.01, 0.01), rr(-0.02, 0.02)), 0.05, jit=0.015)       # impost
    arch(k, "stone", 0, zc, R, T, math.pi, 0, 11, -D + 0.03, D - 0.03, 0.05, (), 0.02, key=0.14)
    with k.at((0, -D - 0.035, zc + R + 0.05)):
        relief(k, "stone_dark", [Vector((x + 0.03, 0, z)) for x, z in breeze(0.15, 0.22, 1.35, n=13)], FRONT, 0.075, 0.03, 0.6)
    # what is left of the wall above: high on the left, almost gone on the right
    broken_wall(k, -2.17, 0.3, lambda x: 4.8 - 0.75 * smooth(-1.75, -2.1, x) - 1.6 * smooth(-0.75, 0.25, x), 2 * D - 0.14, 0.42, 0.74, zc + 0.02, 5.2, ring=(0, zc, R + T + 0.03))
    broken_wall(k, 0.9, 2.2, lambda x: 3.75 - 0.5 * smooth(1.6, 2.3, x), 2 * D - 0.14, 0.42, 0.74, zc + 0.02, 5.0, ring=(0, zc, R + T + 0.03))
    broken_wall(k, -3.15, -R - 0.86, lambda x: 3.4 - 2.2 * smooth(-2.35, -3.1, x), 2 * D - 0.2, 0.45, 0.7, H=2.9)
    broken_wall(k, R + 0.86, 3.3, lambda x: 1.75 - 1.5 * smooth(2.3, 3.2, x), 2 * D - 0.2, 0.45, 0.7, H=2.9)
    k.tally("stones")
    rubble(k, [(2.75, -0.9, 0.55), (3.45, -0.35, 0.4), (1.9, -1.15, 0.36), (-2.6, -0.95, 0.42), (0.55, 0.95, 0.38), (3.0, 0.85, 0.5)])
    for a, r in ((0.95, 0.3), (1.35, 0.22), (2.3, 0.26)):
        pad(k, (math.cos(a) * (R + T), rr(-0.15, 0.15), zc + math.sin(a) * (R + T)), r)
    walls = skin(k)
    for x, y, r in ((-1.72, -0.1, 0.36), (2.0, 0.05, 0.32), (-2.75, -0.1, 0.32), (2.6, -0.05, 0.3)):
        pad(k, walls.ray_cast(Vector((x, y, 9)), -Z)[0], r)
    ivy(k, [(-1.72 + 0.15 * math.sin(i * 1.3), -D - 0.05, 4.05 - i * 0.44) for i in range(9)], 70, 0.32, (0.17, 0.28), blooms="petal_white")
    ivy(k, [(2.0 + 0.1 * math.sin(i * 1.7), -D - 0.05, 3.1 - i * 0.4) for i in range(5)], 30, 0.24, (0.16, 0.24))
    for x, y in ((-1.1, -0.75), (1.2, 0.8), (2.4, -1.1), (-3.2, 0.5)):
        tuft(k, (x, y, -0.02), 5, 0.32)
    k.tally("green")
    done("ruin_arch", GROUP, k, ao_dist=1.0)


def ruin_column_a():
    k = Kit()
    column_base(k)
    z, r = 0.49, 0.43
    for i, h in enumerate((0.66, 0.6, 0.62, 0.55, 0.5)):
        with k.at((rr(-0.025, 0.025), rr(-0.025, 0.025), 0), (rr(-0.008, 0.008), rr(-0.008, 0.008), rr(0, 0.5))):
            drum(k, r, r - 0.014, z, z + h, seed=i)
        z += h
        r -= 0.014
    k.lathe("stone", [(0.27, z - 0.012), (0.41, z + 0.03), (0.41, z + 0.09), (0.36, z + 0.12), (0.4, z + 0.2), (0.5, z + 0.33), (0.3, z + 0.345)], 18, edge=[0, 0.6, 0.4, 0, 0.3, 0.3])
    for i in range(4):                                                     # curling leaves carry the top slab
        a = TAU * i / 4 + math.pi / 4
        with k.at(pol(0.36, a, z + 0.05), (0, 0, a)):
            with k.at((0, 0, 0), (0, 0.35, 0)):
                curl(k, "stone", 0.52, 0.12, 0.2, n=11, stem=0.34)
    q = 0.52
    top = [(-q, -q), (q * 0.35, -q), (q * 0.62, -q * 0.6), (q, -q * 0.42), (q, q), (-q, q)]            # one corner is gone
    k.box("stone", (0.92, 0.92, 0.1), (0, 0, z + 0.37), bev=0.03, jit=0.01)
    k.plate("stone", [(x, y, z + 0.41) for x, y in top], Z, 0.17, 0.045, back=True)
    k.tally("column")
    pad(k, (-0.2, 0.0, z + 0.58), 0.42)
    pad(k, (0.25, -0.2, z + 0.58), 0.2)
    pad(k, (-0.46, -0.46, 0.28), 0.22)
    ivy(k, [pol(0.445 - 0.011 * i, -2.0 + i * 0.09, 0.45 + i * 0.36) for i in range(8)], 46, 0.17, (0.14, 0.22), normal=pol(1, -1.7))
    rubble(k, [(0.85, -0.55, 0.3), (-0.8, 0.5, 0.26)])
    for x, y in ((-0.75, -0.45), (0.7, 0.5)):
        tuft(k, (x, y, -0.02), 5, 0.28)
    k.wobble(0.05, 0.4, 2)
    done("ruin_column_a", GROUP, k, ao_dist=0.7)


def ruin_column_b():
    k = Kit()
    column_base(k)
    with k.at(rot=(0, 0, 0.2)):
        drum(k, 0.43, 0.416, 0.49, 1.13)
    with k.at((0.03, -0.02, 0), (0.012, -0.01, 0.5)):
        drum(k, 0.416, 0.405, 1.13, 1.82, broken=0.42, seed=5)
    with k.at((1.2, -0.42, 0.36), (math.pi / 2 - 0.05, 0.1, 0.85)):        # fallen drum
        drum(k, 0.41, 0.4, -0.32, 0.3, seed=8)
    with k.at((-0.95, -0.62, 0.2), (0.12, 0.62, 2.7)):                     # corner of the capital leans on the plinth
        k.box("stone", (0.74, 0.56, 0.17), bev=0.045, jit=0.03)
        with k.at((-0.18, 0, -0.06), (math.pi, 0, 0)):
            curl(k, "stone", 0.42, 0.12, 0.2, n=11, stem=0.2)
    rubble(k, [(0.62, 0.72, 0.32), (-0.75, 0.5, 0.26), (1.75, 0.25, 0.28)])
    pad(k, (0.05, 0.05, 1.5), 0.25)
    pad(k, (1.12, -0.36, 0.76), 0.27)
    pad(k, (0.46, -0.44, 0.28), 0.2)
    ivy(k, [pol(0.46, -2.4 + i * 0.2, 0.4 + i * 0.26) for i in range(5)], 26, 0.18, (0.14, 0.21), normal=pol(1, -2.0))
    for x, y in ((0.72, -0.8), (-0.7, 0.75), (1.65, -0.75)):
        tuft(k, (x, y, -0.02), 5, 0.28)
    done("ruin_column_b", GROUP, k, ao_dist=0.7)


def ruin_wall_a():
    k = Kit()
    prof = lambda x: 2.75 - 0.75 * smooth(-0.5, 0.35, x) - 1.35 * smooth(0.75, 1.75, x)
    broken_wall(k, -2.0, 2.0, prof, 0.62, 0.43, 0.8, holes=[(-0.72, 0.1, 0.95, 1.86)])
    chunk(k, "stone", [(-1.0, 1.84), (0.4, 1.84), (0.38, 2.14), (-0.97, 2.16)], -0.36, 0.36, 0.05)                    # lintel
    k.box("stone", (1.06, 0.8, 0.14), (-0.31, 0, 0.93), (0, 0.01, 0.01), 0.04, jit=0.01)                                # sill
    for i, z in enumerate((-0.3, 0.2, 0.68, 1.16, 1.62, 2.1)):                                                            # corner pier
        k.box("stone", (0.8 if i % 2 else 0.7, 0.82 if i % 2 else 0.92, 0.485), (-1.98, 0, z + 0.24), (0, 0, rr(-0.02, 0.02)), 0.06, flat=("-z",), jit=0.02)
    k.box("stone", (0.72, 0.84, 0.32), (-1.95, 0.02, 2.72), (0.03, -0.05, 0.1), 0.06, flat=("-z",), jit=0.03)
    with k.at((-0.3, -0.385, 1.94)):
        relief(k, "stone_dark", [Vector((x + 0.1, 0, z)) for x, z in breeze(0.07, 0.42, 1.2, n=11)], FRONT, 0.045, 0.025, 0.6)
    k.tally("stones")
    rubble(k, [(1.75, -0.7, 0.5), (2.35, -0.2, 0.42), (1.3, 0.75, 0.4), (0.75, -0.62, 0.28)])
    pad(k, (-1.98, -0.1, 2.9), 0.4)
    pad(k, (0.05, -0.2, 2.14), 0.24)
    ivy(k, [(-1.2 + 0.12 * math.sin(i * 1.4), -0.36, 2.45 - i * 0.36) for i in range(7)], 48, 0.26, (0.16, 0.25), blooms="petal_white")
    for x, y in ((-1.3, -0.5), (0.3, -0.5), (1.6, 0.45), (-2.2, 0.65)):
        tuft(k, (x, y, -0.02), 5, 0.3)
    k.tally("green")
    k.wobble(0.05, 0.4, 3)
    done("ruin_wall_a", GROUP, k, ao_dist=0.8)


def ruin_wall_b():
    k = Kit()
    prof = lambda x: 0.75 + 1.5 * smooth(-0.55, -1.35, x) + 0.95 * smooth(0.75, 1.3, x) - 0.5 * smooth(1.6, 2.0, x)
    broken_wall(k, -2.0, 2.0, prof, 0.62, 0.43, 0.8, z0=0.12)
    for a, b in ((-2.1, -0.9), (-0.9, 0.35), (0.35, 1.2), (1.2, 2.12)):                                                  # plinth
        k.box("stone", (b - a - 0.01, 0.86, 0.5), ((a + b) / 2, 0, -0.1), bev=0.055, skip=("-z",), jit=0.015, grain=X)
    # half column built into the higher end
    with k.at((-1.22, -0.34, 0)):
        k.box("stone", (0.78, 0.5, 0.5), (0, -0.04, 0.02), bev=0.05, skip=("-z",), jit=0.012)
        with k.at(rot=(0, 0, 0.1)):
            drum(k, 0.31, 0.3, 0.26, 0.98, 10)
        with k.at((0.02, -0.01, 0), (0, 0, 0.45)):
            drum(k, 0.3, 0.29, 0.98, 1.72, 10, broken=0.3, seed=3)
    with k.at((0.72, -0.445, -0.02)):                                      # wind frieze on the plinth
        for i in range(2):
            relief(k, "stone_dark", [Vector((x + i * 0.62 - 0.1, 0, z)) for x, z in breeze(0.06, 0.4, 1.2, n=11)], FRONT, 0.04, 0.022, 0.6)
    k.tally("stones")
    rubble(k, [(0.1, -0.78, 0.46), (-0.42, 0.72, 0.42), (0.75, 0.8, 0.34), (2.3, -0.45, 0.36)])
    ivy(k, [(1.5 + 0.1 * math.sin(i * 1.4), -0.36, 1.55 - i * 0.32) for i in range(5)], 30, 0.24, (0.16, 0.24))
    for x, y in ((-1.9, -0.6), (1.0, -0.62), (-1.0, 0.55), (1.8, 0.6)):
        tuft(k, (x, y, -0.02), 5, 0.3)
    k.tally("green")
    k.wobble(0.05, 0.4, 6)
    done("ruin_wall_b", GROUP, k, ao_dist=0.8)


def ruin_floor():
    k = Kit()
    n, S = 5, 3.0
    P = {(i, j): Vector((lerp(-S, S, i / n) + (rr(-0.07, 0.07) if 0 < i < n else rr(-0.05, 0.02) * (1 if i else -1)),
                         lerp(-S, S, j / n) + (rr(-0.07, 0.07) if 0 < j < n else rr(-0.05, 0.02) * (1 if j else -1)), 0)) for i in range(n + 1) for j in range(n + 1)}
    k.box("dirt", (5.86, 5.86, 0.4), (0, 0, -0.165), bev=0.03, skip=("-z",))
    gone, split = {(0, 4), (4, 1), (4, 0), (1, 0)}, {(2, 4), (0, 1), (3, 0), (4, 3), (0, 3), (3, 3), (1, 1)}
    for i in range(n):
        for j in range(n):
            c = [P[i, j], P[i + 1, j], P[i + 1, j + 1], P[i, j + 1]]
            m = sum(c, Vector()) / 4
            if (i, j) in gone:
                tuft(k, (m.x + rr(-0.25, 0.25), m.y + rr(-0.25, 0.25), 0.02), 6, 0.3)
                pad(k, (m.x + rr(-0.2, 0.2), m.y + rr(-0.2, 0.2), 0.035), 0.32)
                a = [m + (p - m) * 0.42 + Vector((0.22, -0.18, 0)) for p in c[:3]]                                       # a last splinter
                k.plate("stone", [p + Z * 0.03 for p in a], Z, 0.05, 0.02)
                continue
            c = [(p + (m - p).normalized() * 0.02) for p in c]
            mid = 1 <= i <= 3 and 1 <= j <= 3
            h = 0.105 if mid else rr(0.075, 0.125)
            pieces = [[(p.x, p.y) for p in c]]
            if (i, j) in split:
                for _ in range(1 if (i + j) % 2 else 2):
                    q, a = (m.x + rr(-0.18, 0.18), m.y + rr(-0.18, 0.18)), rr(0, math.pi)
                    d, g = (math.cos(a), math.sin(a)), 0.014
                    nx, ny = -d[1] * g, d[0] * g
                    pieces = [r for t in pieces for r in (clip(t, (q[0] + nx, q[1] + ny), (q[0] + nx + d[0], q[1] + ny + d[1])), clip(t, (q[0] - nx + d[0], q[1] - ny + d[1]), (q[0] - nx, q[1] - ny))) if len(r) > 2]
            for t in pieces:
                t = [p for a, p in enumerate(t) if math.dist(p, t[a - 1]) > 0.05]
                if len(t) < 3:
                    continue
                hh = h + (rr(-0.03, 0.01) if len(pieces) > 1 and not mid else 0)
                tilt = Vector((rr(-0.012, 0.012), rr(-0.012, 0.012))) if not mid else Vector((0, 0))
                k.plate("stone", [Vector((x, y, hh - 0.075 + (x - m.x) * tilt.x + (y - m.y) * tilt.y)) for x, y in t], Z, 0.075, 0.03)
    for R, tail, x0, y0, w in ((0.78, 2.0, 0.55, -0.95, 0.15), (0.4, 1.3, -0.62, 0.25, 0.115)):                          # faded wind swirl inlay
        relief(k, "stone_dark", [Vector((x + x0, z + y0, 0.103)) for x, z in breeze(R, tail, 1.45, n=20)], Z, w, 0.014, 0.6)
    for x, y, r in ((-1.8, -2.9, 0.26), (2.9, 1.9, 0.3), (-2.95, 0.7, 0.24), (1.2, 2.95, 0.28), (0.62, 1.83, 0.15), (-1.8, -0.6, 0.13), (1.8, -1.75, 0.17)):
        pad(k, (x, y, 0.06), r)
    for x, y in ((-0.62, 1.8), (1.82, 0.6), (-1.8, 1.75), (0.6, -1.82), (2.95, -2.6), (-2.9, -2.2)):
        tuft(k, (x, y, 0.03), 4, 0.22)
    done("ruin_floor", GROUP, k, ao_dist=0.4, views=[(-32, 24), (0, 10), (0, 75)])


def ruin_tower():
    k = Kit()
    Ro, Ri = 3.5, 2.82
    gap = lambda a: abs((a + math.pi / 2 + math.pi) % TAU - math.pi)       # distance from the middle of the breach
    ragged = lambda a: 0.75 * noise.noise(Vector((math.cos(a) * 2.2 + 4, math.sin(a) * 2.2, 1.7))) + 0.4 * noise.noise(Vector((math.cos(a) * 6, math.sin(a) * 6, 5)))
    top = lambda a: 0.9 + 5.95 * smooth(0.5, 2.3, gap(a)) ** 0.85 + ragged(a) * smooth(3.1, 2.4, gap(a) + 0.2) if gap(a) < 2.6 else 6.95 - 0.35 * abs(noise.noise(Vector((a * 3, 0, 2))))
    breach = lambda a, z: gap(a) < 0.5 + 0.05 * z + 0.12 * noise.noise(Vector((z * 1.4, a * 0.1, 7)))
    slits, w = [(math.radians(18), 2.9, 4.1), (math.radians(158), 2.4, 3.6), (math.radians(88), 4.4, 5.55)], 0.085
    away = lambda a, b: abs((a - b + math.pi) % TAU - math.pi)
    z, row, below, crown = -0.4, 0, None, [0.0] * 120
    while z < 7.0:
        h, kept = rr(0.42, 0.52), []
        if 7.0 - z - h < 0.25:
            h = 7.0 - z
        n, zm = 22, z + h / 2
        cuts = [TAU * (i + rr(-0.16, 0.16) + 0.5 * (row % 2)) / n for i in range(n)]
        holes = [c for c, za, zb in slits if za < zm < zb]
        for c in holes:                                                    # stones end exactly at the window jambs
            cuts = [q for q in cuts if not c - w - 0.1 < q < c + w + 0.1] + [c - w, c + w]
        cuts.sort()
        cuts.append(cuts[0] + TAU)
        for a, b in zip(cuts, cuts[1:]):
            m = (a + b) / 2
            if z + h * 0.6 > top(m) or breach(m, zm) or any(away(m, c) < w * 0.9 for c in holes):
                continue
            held = 1.0
            if below is not None:                                          # nothing floats: each stone needs one below it
                held = sum(max(0, min(b, q + t) - max(a, p + t)) for p, q in below for t in (-TAU, 0, TAU)) / (b - a)
                if held < 0.6 and not any(zb - 0.3 < z < zb + 0.5 and away(m, c) < 0.24 for c, za, zb in slits):
                    continue
            kept.append((a, b))
            for i in range(120):
                if a <= TAU * i / 120 <= b or a <= TAU * i / 120 + TAU <= b:
                    crown[i] = z + h
            wedge(k, "stone", Ri + rr(-0.03, 0.03), Ro + 0.02 * max(3 - z, 0) + rr(-0.03, 0.05), a + 0.002, b - 0.002, z - 0.012, z + h - 0.002 + rr(-0.008, 0.008), 0.055,
                  ("-z",) if z < 1.2 and held > 0.95 else (), flat=() if z < 1.2 and held > 0.95 else ("-z",))
            if z + h * 1.6 > top(m) and random.random() < 0.6:
                pad(k, pol((Ri + Ro) / 2 + rr(-0.12, 0.2), m, z + h), rr(0.3, 0.44))
        z += h
        row += 1
        below = kept
    for c, za, zb in slits:
        for zz, hh in ((za - 0.02, 0.16), (zb + 0.1, 0.3)):
            with k.spoke(3.17, c, zz):
                k.box("stone", (0.95, 0.86, hh), (0, 0, 0), bev=0.045, jit=0.012)
    k.tally("wall")
    # stair along the inner wall up to a ledge: a small reward for climbing in
    n, rise, a0, da = 13, 0.2, math.radians(-38), math.radians(10.4)
    for i in range(n):
        a = a0 + i * da
        wedge(k, "stone", 1.86 + rr(-0.03, 0.03), Ri + 0.12, a, a + da + 0.05, rise * (i + 1) - (0.5 if i > 2 else rise * (i + 1) + 0.2), rise * (i + 1), 0.045, (), 0.01)
    a1 = a0 + n * da
    for i in range(5):
        a = a1 + i * math.radians(13)
        wedge(k, "stone", (1.75, 1.6, 1.7, 1.95, 2.3)[i], Ri + 0.12, a, a + math.radians(12.8), rise * n - 0.42 + 0.03 * i, rise * n + 0.002, 0.05, (), 0.012)
    for i in range(5):                                                     # corbels below the ledge
        with k.spoke(Ri - 0.18, a1 + math.radians(6 + i * 13), rise * n - 0.6):
            k.box("stone", (0.36, 0.7, 0.4), bev=0.05, jit=0.015)
    # rotten floor beams still stick out of the wall
    for a, L in ((2.5, 1.15), (2.85, 0.75), (3.2, 1.35)):
        p = pol(Ri + 0.1, a, 4.35)
        k.beam("wood_dark", p, p - pol(L, a) - Z * rr(0.02, 0.09), 0.2, 0.22, n=2, wob=0.02, ends=0.05)
    k.tally("stair")
    k.lathe("dirt", [(Ri + 0.2, 0.03), (0, 0.05)], 20)
    paving(k, "stone", 1.65, 2.5, 13, 0.03, 0.05, 0.03, 0.2)
    paving(k, "stone", 0.75, 1.63, 8, 0.03, 0.05, 0.03)
    paving(k, "stone", 0.0, 0.73, 5, 0.03, 0.055, 0.03)
    rubble(k, [(-1.25, -3.35, 0.62), (-1.95, -3.9, 0.46), (1.35, -3.5, 0.55), (2.1, -4.0, 0.4), (-0.85, -4.1, 0.34), (-1.35, -2.4, 0.42), (0.95, -4.35, 0.32)])
    for deg, dens, spread, blooms in ((203, 18, 0.34, "petal_white"), (343, 15, 0.28, None), (120, 13, 0.34, None)):     # ivy ends where the wall ends
        c = math.radians(deg)
        zt = min(crown[i] for i in range(120) if away(TAU * i / 120, c) < 0.12) - 0.2
        path = [pol(Ro + 0.02 * max(3 - z, 0) + 0.03, c + 0.045 * math.sin(z * 2.9), z) for z in np.linspace(zt, 0.12, max(3, int(zt / 0.45)))]
        ivy(k, path, int(zt * dens), spread, (0.2, 0.31), blooms=blooms, normal=pol(1, c))
    for a in (0.3, 1.2, 2.6, 3.7, 5.3):
        p = pol(Ro + 0.12, a, 0)
        cushion(k, p + Z * 0.05, rr(0.26, 0.4))
        tuft(k, pol(Ro + 0.35, a + 0.12, -0.02), 6, 0.38)
    for a, r in ((0.5, 1.2), (2.2, 1.5), (4.0, 1.9)):
        pad(k, pol(r, a, 0.08), 0.3)
        tuft(k, pol(r + 0.3, a, 0.05), 5, 0.3)
    k.tally("green")
    done("ruin_tower", GROUP, k, ao_dist=1.6, views=[(-28, 12), (0, 6), (90, 8), (20, 48)])


# ------------------------------------------------------------------ hot_spring
def hot_spring():
    sw.PALETTE["rock"] = "#A9A399"                                         # as in nature.py, SwRock.shader paints it
    k = Kit()
    R = 3.5
    k.lathe("sand", [(R + 0.7, 0.02), (R * 0.6, 0.035), (0, 0.04)], 28)
    for i in range(16):                                                    # flat pebbles on the pool floor
        a, r = rr(0, TAU), R * math.sqrt(rr(0.02, 0.8))
        q, s = rr(0.16, 0.34), rr(0, 1)
        k.plate("stone_dark", [pol(r, a, 0.03) + pol(q * rr(0.8, 1.15), s + TAU * j / 6) for j in range(6)], Z, 0.05, 0.035, dome=0.015)
    # ring of boulders with a gap for the deck at the front. Wild stone, the shader paints the moss
    seed, a = 0, math.radians(-90 + 29)
    end = math.radians(270 - 29)
    while a < end:
        w = rr(1.05, 1.75)
        da = w * 0.86 / (R + 0.5)
        if end - a - da < 0.12:
            da = end - a
            w = da * (R + 0.5) / 0.86
        m, d, h = a + da / 2, rr(1.0, 1.35), rr(0.62, 0.95) + 0.5 * smooth(1.0, 0.0, abs((a + da / 2 - math.pi / 2) / 1.6))
        k.add(sw.move(sw.rock((w * 1.06, d, h + 0.25), 300 + seed, "rock", 3, 15, 0.12, tris=190), pol(R + d * 0.42, m, -0.25), (0, 0, m + math.pi / 2)))
        a += da
        seed += 1
    for i in range(13):                                                    # smaller stones outside, seats inside
        q = math.radians(-48 + 276 * (i + rr(0.2, 0.8)) / 13)
        s = rr(0.42, 0.72)
        k.add(sw.move(sw.rock((s, s * 0.85, s * 0.72), 340 + i, "rock", 2, 12, tris=72), pol(R + 1.42 + rr(-0.1, 0.16), q, -0.08), (0, 0, rr(0, 3))))
        if i % 2:
            tuft(k, pol(R + 1.62, q + 0.1, -0.02), 6, 0.38)
    for q, s, h in ((0.35, 0.95, 0.34), (1.35, 1.1, 0.3), (2.5, 0.9, 0.36), (3.3, 1.05, 0.28)):
        k.add(sw.move(sw.rock((s, s * 0.7, h), 380 + int(q * 10), "stone_dark", 3, 10, 0.06, 0.2, 110), pol(R - 0.38, q, 0.0), (0, 0, q + math.pi / 2)))
    for i, q in enumerate(np.linspace(-128, -52, 6)):                       # low stones under the deck keep the water in
        s = 1.0 if 0 < i < 5 else 1.15
        k.add(sw.move(sw.rock((s, 0.75, 0.62 if 0 < i < 5 else 0.85), 400 + i, "rock", 2, 12, tris=80), pol(R + 0.22, math.radians(q), -0.25), (0, 0, math.radians(q) + math.pi / 2)))
    for x, y, a, b, c, i in ((-0.45, R + 1.35, 2.0, 1.6, 2.35, 0), (1.55, R + 1.2, 1.7, 1.5, 1.75, 1), (0.6, R + 1.95, 1.7, 1.3, 2.0, 2)):
        k.add(sw.move(sw.rock((a, b, c), 420 + i, "rock", 3, 17, 0.12, tris=230), (x, y, -0.3), (0, 0, i * 1.3)))
    k.tally("rocks")
    # deck: planks on posts, steps outside and into the water
    zt, x0, x1, y0, y1 = 0.54, -1.62, 1.62, -5.0, -3.08
    n = 7
    for i in range(n):
        p, q = lerp(y0, y1, i / n), lerp(y0, y1, (i + 1) / n)
        k.box("plank", (x1 - x0 + rr(-0.06, 0.08), q - p - 0.014, 0.08), (rr(-0.02, 0.02), (p + q) / 2, zt - 0.04 + rr(-0.005, 0.003)), (0, 0, rr(-0.004, 0.004)), 0.02, jit=0.004, grain=X)
    for x in (-1.35, 0, 1.35):
        k.beam("wood_dark", (x, y0 + 0.05, zt - 0.17), (x, y1 - 0.05, zt - 0.17), 0.14, 0.18, ends=0.02)
    for x in (-1.45, 1.45):
        for y in (y0 + 0.14, y1 - 0.16):
            k.tube("wood_dark", [(x, y, -0.3), (x, y, zt - 0.1)], 0.1, 8)
    for i, (y, z) in enumerate(((y0 - 0.2, zt - 0.18), (y0 - 0.56, zt - 0.36))):
        k.box("plank", (1.7, 0.4, 0.085), (0.25, y, z - 0.04), bev=0.02, jit=0.004)
        for s in (-1, 1):
            k.box("wood_dark", (0.12, 0.32, z - 0.05), (0.25 + s * 0.68, y, (z - 0.08) / 2), bev=0.0, skip=("-z", "+z"))
    for y, z in ((y1 + 0.2, zt - 0.2), (y1 + 0.55, zt - 0.38)):
        k.box("plank", (1.5, 0.4, 0.085), (-0.2, y, z - 0.04), bev=0.02, jit=0.004)
        for s in (-1, 1):
            k.box("wood_dark", (0.12, 0.32, max(z - 0.05, 0.08)), (-0.2 + s * 0.58, y, (z - 0.08) / 2), bev=0.0, skip=("-z", "+z"))
    # slatted wind screen, lantern, hook with towels
    for y in (y0 + 0.1, y1 - 0.1):
        k.beam("wood_dark", (-1.72, y, -0.1), (-1.72, y, 2.28), 0.13, 0.13, n=2, wob=0.01, ends=0.02)
    for i in range(9):
        y = lerp(y0 + 0.22, y1 - 0.22, i / 8)
        k.beam("straw", (-1.72, y, zt - 0.05), (-1.72 + rr(-0.01, 0.01), y, 1.98 + rr(-0.05, 0.05)), 0.15, 0.06, up=X, c=0.02)
    for z in (0.86, 1.72):
        k.beam("wood_dark", (-1.72, y0 + 0.02, z), (-1.72, y1 - 0.02, z), 0.11, 0.08, ends=0.015)
    k.beam("wood", (-1.72, y0 - 0.22, 2.24), (-1.72, y1 + 0.22, 2.24), 0.12, 0.12, ends=0.03)
    with k.at((-1.72, y0 - 0.16, 2.2)):
        lantern(k, 1.0)
    for y, m in ((-4.45, "cloth_cream"), (-3.85, "cloth_teal")):
        f = lambda g: (lambda u, v: Vector((-1.655 + g + (0.035 if v > 0.98 else 0.06 + 0.012 * math.sin(u * 6)), y + (u - 0.5) * 0.42, 1.83 - 0.72 * (1 - v))))
        k.grid(m, f(0.004), 3, 4, Z, sway=lambda u, v: 0.7 * (1 - v))
        k.grid(m, f(0.0), 3, 4, Z, flip=True, sway=lambda u, v: 0.7 * (1 - v))
    # wooden spout pours into the pool from the tallest rock at the back
    k.beam("wood_dark", (0.5, R - 0.05, -0.1), (0.5, R - 0.05, 1.42), 0.14, 0.14, n=2, wob=0.01, ends=0.02)
    s0 = [(-0.15, 0.1), (-0.15, -0.09), (0.15, -0.09), (0.15, 0.1), (0.105, 0.1), (0.105, -0.045), (-0.105, -0.045), (-0.105, 0.1)]
    k.sweep("plank", [(0.5, R + 1.35, 1.82), (0.5, R - 0.62, 1.52)], s0, Z, chamfers=False)
    k.poly("cloth_indigo", [(0.395, R + 1.34, 1.83), (0.605, R + 1.34, 1.83), (0.605, R - 0.62, 1.53), (0.395, R - 0.62, 1.53)], [(3, 2, 1, 0)], Y)
    # bucket, stool, folded towels
    with k.at((1.18, -4.55, zt)):
        k.lathe("plank", [(0.15, 0), (0.19, 0.24), (0.165, 0.24), (0.14, 0.05), (0, 0.05)], 10, edge=[0, 0.9, 0, 0])
        for z, r in ((0.05, 0.162), (0.18, 0.183)):
            k.lathe("metal_brass", [(r - 0.01, z - 0.018), (r + 0.008, z), (r - 0.004, z + 0.02)], 10)
        k.poly("cloth_indigo", [pol(0.17, TAU * i / 10, 0.17) for i in range(10)], [tuple(range(10))], X)
        k.beam("wood", (-0.19, 0.02, 0.27), (0.2, -0.03, 0.27), 0.05, ends=0.01)
    with k.at((1.12, -3.75, zt), (0, 0, 0.15)):
        k.box("wood", (0.5, 0.34, 0.06), (0, 0, 0.27), bev=0.02)
        for s in (-1, 1):
            k.box("wood", (0.06, 0.28, 0.25), (s * 0.17, 0, 0.12), bev=0.012, skip=("-z", "+z"))
        for i, m in enumerate(("cloth_cream", "cloth_coral", "cloth_cream")):
            k.box(m, (0.34 - i * 0.02, 0.24, 0.07), (0.0, 0, 0.335 + i * 0.066), (0, 0, rr(-0.08, 0.08)), 0.024, jit=0.005)
    k.tally("deck")
    for q, r in ((0.2, R + 1.0), (2.0, R + 1.15), (3.4, R + 1.05)):         # flowers between the rocks
        p = pol(r, q, 0.05)
        for i in range(6):
            t = i * 1.05
            k.leaf("leaf_prop", p, pol(0.7, t, 1), Z, rr(0.3, 0.46), 0.16)
        for i in range(4):                                                        # these only throw their dice
            Kit().bloom("petal_pink", p, Z, 0.1)
        with own_dice(q, r):
            many, spots = 9, []
            for i in range(many):
                t, f = i * 2.39996 + q, math.sqrt((i + 0.4) / many)
                spots.append((p + pol(0.06 * f, t), p + pol(0.25 * f, t, 0.46 - 0.16 * f * f + rr(-0.03, 0.03)), pol(1.0 * f, t, 1.1 - 0.4 * f), 0.5, 0.10))
            flowers(k, spots, ("petal_pink",), r=(0.040, 0.050), leaves=0.8, leaf=(0.14, 0.22), stem=0.006, rise=(0.8, 2.0))
    k.tally("green")
    done("hot_spring", GROUP, k, ao_dist=0.9, views=[(-32, 18), (0, 8), (120, 16), (0, 60)])


# ------------------------------------------------------------------ the balcony of the Heart Tree
def heart_nest():
    """What has gathered on the great bracket in front of the hollow: leaf litter, moss that hangs over its pale lip, roots, a few flowers.
    Same axes and origin as heart_tree (nature.py), whose bracket it covers: centre (0, -1.75, 9.0), turned to -Y."""
    k = Kit()
    R, W, C, rng, n = 4.75, 3.55, Vector((0, -1.75, 9.0)), random.Random(2), 17
    wob = [1 + rng.uniform(-0.05, 0.05) + (0.05 if i % 3 == 1 else 0) for i in range(n + 1)]      # the bracket's own outline

    def at(t, r, h):
        """t: 0..1 along the lip, r: 0 in the hollow .. 1 on the lip, h: metres above the top."""
        i = min(int(t * n), n - 1)
        def rim(j):
            a = -math.pi / 2 - 0.30 + (math.pi + 0.60) * j / n
            return Vector((math.sin(a) * W * wob[j] * r, -(math.cos(a) * R * wob[j] * r - 0.18 * R), 0))
        return C + rim(i).lerp(rim(i + 1), t * n - i) + Z * h

    lumps = lambda p, f, seed: noise.noise(Vector((p.x * f, p.y * f, seed)))
    # leaf litter from the hollow to near the lip: low drifts, nothing one would stumble over
    def litter(u, v):
        p = at(1 - u, 0.02 + 0.95 * v, 0)
        p.z += 0.035 + 0.030 * lumps(p, 1.1, 3) + 0.016 * lumps(p, 3.1, 7) - 0.05 * smooth(0.90, 1.0, v)
        return p
    k.grid("nest_floor", litter, 34, 13, X)
    # moss: a thick soft edge that hangs over the lip in tongues
    prof = [(-0.16, -0.06), (-0.10, 0.030), (-0.05, 0.085), (0.0, 0.115), (0.035, 0.075), (0.058, -0.03)]
    def edge(u, v):
        t = 1 - u
        q = v * 9
        inner = 0.90 + 0.085 * lumps(Vector((t * 9, 0, 0)), 1.0, 11) + 0.05 * lumps(Vector((t * 23, 0, 0)), 1.0, 12)
        long_ = 0.20 + 0.36 * smooth(-0.15, 0.45, lumps(Vector((t * 13, 0, 0)), 1.0, 21)) + 0.10 * lumps(Vector((t * 37, 0, 0)), 1.0, 22)
        if q <= 5:
            i = min(int(q), 4)
            (r0, h0), (r1, h1) = prof[i], prof[i + 1]
            r, h = lerp(r0, r1, q - i), lerp(h0, h1, q - i)
            r = lerp(inner - 0.02, 1.0, clamp((r + 0.16) / 0.16)) if r < 0 else 1.0 + r
        else:
            f = (q - 5) / 4
            r, h = 1.058 - 0.022 * f * f, -0.03 - long_ * f
        p = at(t, r, h)
        d = 0.028 * lumps(p, 2.7, 5) + 0.014 * lumps(p, 6.3, 6)
        return p + Vector((0, 0, d if q <= 5 else 0)) + (p - C).normalized() * (d * 1.3 if q > 4 else 0)
    k.grid("nest_moss", edge, 76, 9, X)
    k.grid("nest_moss", lambda u, v: at(u, 1.040 - 0.022 * v * v, 0) + Z * (edge(1 - u, 5 / 9 + 4 / 9 * v).z - 9.0 - 0.004), 76, 3, X)    # its back
    k.tally("floor")

    def cushions(spots):
        for x, y, r, flat in spots:
            with k.at((x, y, 9.0), (0, 0, rr(0, 6)), (r * rr(1.0, 1.3), r * rr(0.85, 1.05), r * flat)):
                sides, prof_ = 14, [(1.02, -0.2), (1.0, 0.18), (0.88, 0.52), (0.66, 0.80), (0.36, 0.96), (0.0, 1.0)]
                sd = rr(0, 50)
                vs, fs = [], []
                for pr, pz in prof_[:-1]:
                    for i in range(sides):
                        a = TAU * i / sides
                        b = 1 + 0.16 * noise.noise(Vector((math.cos(a) * 1.3, math.sin(a) * 1.3, sd))) + 0.05 * noise.noise(Vector((math.cos(a) * 3, math.sin(a) * 3, sd + pz * 2)))
                        vs.append(Vector((math.cos(a) * pr * b, math.sin(a) * pr * b, pz * (0.92 + 0.16 * noise.noise(Vector((math.cos(a) * pr * 2, math.sin(a) * pr * 2, sd + 9)))))))
                vs.append(Vector((0, 0, 1.0)))
                m = len(prof_) - 1
                for j in range(m - 1):
                    fs += [(j * sides + i, j * sides + (i + 1) % sides, (j + 1) * sides + (i + 1) % sides, (j + 1) * sides + i) for i in range(sides)]
                fs += [((m - 1) * sides + i, (m - 1) * sides + (i + 1) % sides, len(vs) - 1) for i in range(sides)]
                k.poly("nest_moss", vs, fs, X)
    # they cover the hard green balls of the old model at the door and gather near the lip
    cushions([(-1.80, -2.30, 0.78, 0.62), (1.85, -2.25, 0.72, 0.62), (-2.45, -2.10, 0.66, 0.60), (2.42, -2.02, 0.70, 0.60), (-2.75, -2.95, 0.42, 0.55), (2.95, -2.95, 0.48, 0.52),
              (-2.95, -3.75, 0.36, 0.5), (2.55, -4.45, 0.40, 0.5), (-2.10, -4.95, 0.44, 0.46), (0.95, -5.45, 0.36, 0.42), (-0.75, -5.55, 0.26, 0.42), (3.05, -3.65, 0.27, 0.5), (-1.45, -3.05, 0.17, 0.4), (1.62, -2.95, 0.20, 0.4)])
    k.tally("moss")

    # roots creep out from both sides of the door, half sunk in the litter, and two find their way over the lip
    def root(pts, r0, r1):
        pts = [Vector(p) for p in pts]
        line = []
        for i in range(len(pts) - 1):
            a, b, c, d = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, len(pts) - 1)]
            for j in range(4):
                f = j / 4
                line.append(0.5 * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * f * f + (3 * b - a - 3 * c + d) * f ** 3))
        line.append(pts[-1])
        m = len(line) - 1
        k.tube("bark", line, [lerp(r0, r1, (i / m) ** 0.8) * (1 + 0.14 * noise.noise(Vector((i * 0.6, r0 * 40, 0)))) for i in range(m + 1)], 7, up=Z)
    root([(-1.75, -1.35, 9.75), (-2.05, -2.0, 9.30), (-2.10, -2.75, 9.06), (-2.45, -3.45, 9.05), (-2.35, -4.2, 9.04), (-2.75, -4.55, 9.10), (-3.05, -4.80, 8.85), (-3.05, -4.85, 8.40)], 0.24, 0.055)
    root([(-2.10, -2.75, 9.04), (-1.70, -3.35, 9.05), (-1.62, -3.95, 9.02), (-1.25, -4.45, 8.98)], 0.115, 0.035)
    root([(1.75, -1.35, 9.80), (2.10, -1.95, 9.30), (2.25, -2.65, 9.07), (2.05, -3.35, 9.05), (2.30, -4.05, 9.05), (1.95, -4.75, 9.05), (2.05, -5.25, 9.10), (2.12, -5.55, 8.80), (2.05, -5.55, 8.30)], 0.23, 0.05)
    root([(2.25, -2.65, 9.05), (2.75, -3.20, 9.06), (3.20, -3.40, 9.06), (3.62, -3.55, 9.02), (3.80, -3.60, 8.72), (3.74, -3.60, 8.40)], 0.12, 0.04)
    root([(2.05, -3.35, 9.03), (1.45, -3.80, 9.04), (1.15, -4.35, 8.97)], 0.10, 0.03)
    k.tally("roots")

    # leaves that have not lain here long, and flowers in the moss
    i = 0
    while i < 58:
        x, y = rr(-3.1, 3.1), rr(-5.6, -1.7)
        e = math.hypot(x / W, (y + 0.9) / R)
        if e > 0.95 or (abs(x) < 0.8 and y > -3.6 and rr(0, 1) < 0.7):
            continue
        i += 1
        a, l = rr(0, TAU), rr(0.09, 0.17)
        p = Vector((x, y, 9.052 + 0.035 * lumps(Vector((x, y, 0)), 1.1, 3) + rr(0, 0.02) + (0.10 if e > 0.86 else 0)))
        k.leaf(("petal_gold", "petal_gold", "petal_rust", "petal_leaf")[i % 4], p, pol(1, a, rr(-0.05, 0.42)), Vector((rr(-0.5, 0.5), rr(-0.5, 0.5), 1)), l, l * rr(0.5, 0.68), (0, 0.1))
    for x, y, h in ((-2.62, -2.55, 0.50), (-2.92, -2.80, 0.36), (2.60, -2.55, 0.52), (2.95, -2.72, 0.36), (-2.02, -5.05, 0.30), (-2.32, -4.86, 0.27), (2.62, -4.42, 0.28), (2.42, -4.62, 0.29), (0.98, -5.52, 0.24), (-2.98, -3.72, 0.27)):
        p = Vector((x, y, 9.0))
        q = p + Vector((rr(-0.05, 0.05), rr(-0.05, 0.05), h + rr(0.05, 0.12)))
        k.tube("leaf_prop", [p + Z * h * 0.5, q], 0.010, 4, caps=False, sway=lambda f: 0.4 * sw.LEAF_SWAY * f)
        k.bloom("petal_white", q, (rr(-0.4, 0.4), rr(-0.6, 0.2), 1), rr(0.055, 0.080) * 0.75, sway=0.4, calyx=True)
    k.tally("leaves")
    done("heart_nest", GROUP, k, ao_dist=0.9, floor=8.4, views=[(-20, 40), (0, 70), (40, 25), (0, 12)])


REGISTRY = {f.__name__: f for f in (bell_shrine, sluice, capstan, wind_compass, chime_stone_a, chime_stone_b, chime_stone_c, chime_stone_d, chime_stone_e, bridge_wood, bridge_stone,
                                    pier_straight, pier_end, stairs_stone, ruin_arch, ruin_column_a, ruin_column_b, ruin_wall_a, ruin_wall_b, ruin_floor, ruin_tower, hot_spring, heart_nest)}

if __name__ == "__main__":
    sw.build(REGISTRY)
