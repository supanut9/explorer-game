"""Stillwind buildings: cottages, mills, lighthouse, stalls.

    blender -b --factory-startup -t 4 -P tools/art/blender/buildings.py -- house_a house_b
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import numpy as np
from mathutils import Vector

import swlib as sw
from arch_parts import *
from arch_parts import noise

GROUP = "Buildings"


def corner_posts(k, w, d, z0, z1, s=0.26, mat="wood_dark", out=0.06):
    for x in (-1, 1):
        for y in (-1, 1):
            k.box(mat, (s, s, z1 - z0), (x * (w / 2 + out - s / 2), y * (d / 2 + out - s / 2), (z0 + z1) / 2), bev=0.03, skip=("-z", "+z"), jit=0.012, grain=Z)


def foundation(k, w, d, z, mat="stone_dark", deep=0.5):
    """Plain skirt that keeps the building planted on uneven ground."""
    k.box(mat, (w, d, z + deep), (0, 0, (z - deep) / 2), bev=0.0, skip=("-z", "+z"))


def hollow(k, z, rects, *old, **kw):
    """The inside of a village house belongs to its home (homes_a.py, homes_b.py), which brings floor, walls, ceiling and the windows from inside.
    Here a dark board at height z closes the plinth below that floor; rects: (x0, x1, y0, y1). The plain room that used to stand here is still rolled
    into the void, so that every plank, stone and petal outside stays exactly where it was."""
    dice = random.getstate()
    for x0, x1, y0, y1 in rects:
        k.poly("stone_dark", [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], [(0, 1, 2, 3)], X, rnd=0.5)
    random.setstate(dice)
    room(Kit(), *old, **kw)


def pot(k, at, r=0.17, blooms=("petal_pink",), n=7, many=1.4):
    with k.at(at):
        k.lathe("clay", [(r * 0.62, 0), (r * 0.92, r * 1.25), (r * 1.1, r * 1.3), (r * 1.1, r * 1.62), (r * 0.86, r * 1.62), (r * 0.80, r * 1.42)], 9, edge=[0, 0.2, 0.2, 0.9, 0])
        void = Kit()                                                              # the plants from before still throw their dice: what comes after them stays where it was
        for i in range(n + 4):
            a = rr(0, TAU)
            void.leaf("leaf_prop", pol(r * 0.4, a, r * 1.45), pol(1, a, rr(0.5, 1.7)), Z, rr(0.18, 0.3), rr(0.1, 0.14))
        for i in range(n):
            a = TAU * i / n + rr(-0.3, 0.3)
            void.bloom(random.choice(blooms[:1]), pol(r * rr(0.1, 1.0), a, r * 1.6 + rr(0.08, 0.24)), pol(0.6, a, 1), rr(0.055, 0.08))
        with own_dice(r, *k.M.translation):
            k.lathe("wood_dark", [(r * 0.84, r * 1.50), (0, r * 1.54)], 7)
            m, spots = round(n * many), []
            for i in range(m):
                a, q = i * 2.39996 + rr(-0.2, 0.2), math.sqrt((i + 0.5) / m)     # a round bush, the outer ones lean over the rim
                d = pol(q, a)
                head = d * (r * 1.32) + Z * (r * 1.55 + lerp(0.21, 0.05, q * q) + rr(-0.015, 0.03))
                spots.append((d * (r * 0.42) + Z * (r * 1.56), head, d * 1.1 + Z * lerp(1.3, 0.5, q), lerp(0.6, 0.4, q), 0.18))
            flowers(k, spots, blooms, leaves=2.2, leaf=(0.11, 0.16), rise=(0.55, 1.6))


# ------------------------------------------------------------------ house_a
def bricks(k, x, z, rows=4, w=0.24, h=0.115, mat="clay", y=0.0, spread=(3, 4, 3, 2), wall=None, bed="stone"):
    """Patch where the plaster has come off and the brick shows. The plaster round it has lifted and ends in a torn lip, and
    the courses run on under it, so it looks like a hole although it lies on the wall.
    wall(u, v) -> how far the wall is behind the frame at that place."""
    back = lambda u, v: y + (wall(u, v) if wall else 0.0)

    def torn(cx, cz, a, b, m, lip, seed):
        far = [(cx + math.cos(t) * a * q, cz + math.sin(t) * b * q) for t, q in ((TAU * (i + rr(-0.28, 0.28)) / m + seed, rr(0.80, 1.18)) for i in range(m))]

        def ring(scale, grow, out):
            pts = []
            for u, v in far:
                g = scale * (1 + grow() / math.hypot(u - cx, v - cz))
                p = cx + (u - cx) * g, cz + (v - cz) * g
                pts.append(Vector((p[0], back(*p) + out(), p[1])))
            return pts
        none = lambda: 0.0
        inner, crest = ring(1, none, none), ring(1, lambda: rr(0.004, 0.034), lambda: -lip * rr(0.65, 1.15))
        outer = ring(1, lambda: rr(0.10, 0.26) * lip / 0.055, lambda: 0.014)
        loop = [(i, (i + 1) % m) for i in range(m)]
        band = [(i, j, m + j, m + i) for i, j in loop]
        k.poly("plaster", outer + crest, band, X)
        k.poly("plaster", crest + inner, band, X, edge=0.8)
        floor = lambda: -0.020
        k.poly(bed, ring(1, none, floor) + ring(0.5, none, floor) + [Vector((cx, back(cx, cz) - 0.020, cz))], band + [(m + i, m + j, 2 * m) for i, j in loop], X)
        return far

    half = rows * h / 2
    far = torn(x, z + half, max(spread) * w * 0.62, half * 1.24, 15, 0.060, 0.0)
    a = rr(0.4, 1.2) + rr(0, 1) * 2.4  # a small one has started beside it
    torn(x + math.cos(a) * (max(spread) * w * 0.62 + 0.30), z + half + math.sin(a) * (half * 1.24 + 0.22), rr(0.07, 0.11), rr(0.05, 0.08), 7, 0.024, a)

    def span(v):
        """Left and right end of the hole at height v."""
        cut = [p[0] + (q[0] - p[0]) * (v - p[1]) / (q[1] - p[1]) for p, q in zip(far, far[1:] + far[:1]) if (p[1] - v) * (q[1] - v) < 0]
        return (min(cut), max(cut)) if len(cut) > 1 else (1.0, 0.0)
    gone = random.randrange(3)  # one has fallen out
    for r in range(-1, rows + 1):
        lo, hi = z + r * h + 0.008, z + (r + 1) * h - 0.008
        (a0, b0), (a1, b1) = span(lerp(lo, hi, 0.1)), span(lerp(lo, hi, 0.9))
        left, right = max(a0, a1) + 0.006, min(b0, b1) - 0.006
        for i in range(-4, 5):
            u = x + (i + (r % 2) / 2) * w + rr(-0.012, 0.012)
            u0, u1 = max(left, u - w / 2 + 0.01), min(right, u + w / 2 - 0.01)
            if u1 - u0 > 0.22 * w and (r, i) != (1, gone - 1):
                k.wplate(mat, u0, u1, lo, hi, rr(0.022, 0.040), 0.016, back((u0 + u1) / 2, (lo + hi) / 2) - 0.010, 0.006, sides=False, grain=X)


def house_a():
    k, door = Kit(), Kit()
    W, D, F, T = 6.2, 5.2, 0.34, 2.86
    w, d = W / 2, D / 2
    dx = 1.25  # door opening, from the left end of the front wall
    G = Gable(7.05, D / 2, 0.6, 6.02, T + 0.1, flare=0.6, sag=0.24, prow=0.24, wob=0.07, seed=3, brow=(0, dx - w + 0.48, 0.95, 0.42))
    edge = lambda x, y, t=0.12: G.under(x, y, t)

    foundation(k, W, D, 0.3)
    for a, b, L, hole in (((-w, -d), (w, -d), W, (dx - 0.2, dx + 1.15)), ((w, -d), (w, d), D, (1.75, 3.45)), ((w, d), (-w, d), W, None), ((-w, d), (-w, -d), D, None)):
        with k.wall(a, b):
            stones(k, "stone", 0.12, L - 0.12, 0, 0.42, d=0.16, w=0.58, bev=0.06, sides=False, ragged=0.05, jit=0.025, holes=[(*hole, -1, 1)] if hole else ())
    for x in (-1, 1):
        for y in (-1, 1):
            k.box("stone", (0.56, 0.56, 0.5), (x * (w - 0.08), y * (d - 0.08), 0.23), (0, 0, rr(-0.08, 0.08)), 0.08, jit=0.035, skip=("-z",), grain=X)
    k.tally("plinth")

    # front
    with k.wall((-w, -d), (w, -d)):
        # the hole is wider than the door: its edge hides inside the posts of the frame, not in front of them
        k.panel("plaster", [0, 0.6, dx - 0.06, dx + 0.48, dx + 1.01, 2.8, 3.6, 4.45, 5.3, W], F, lambda x: edge(x - w, -d), 5, (dx - 0.06, dx + 1.01, F + 2.0), seed=1)
        for a, b in ((0.1, dx - 0.16), (dx + 1.11, W - 0.1)):
            k.wbeam("wood_dark", (a, F + 0.12), (b, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (0.1, 2.74), (W - 0.1, 2.74), 0.24, 0.11, 4)
        k.wbeam("wood_dark", (2.74, F + 0.2), (2.74, 2.64), 0.22, 0.085, caps=False)
        k.wbeam("wood_dark", (0.26, 0.62), (0.98, 2.62), 0.19, 0.07, 3, bow=0.1, caps=False)
        k.wbeam("wood_dark", (3.0, F + 0.2), (3.55, 1.1), 0.17, 0.06, 1, caps=False)
        k.wbeam("wood_dark", (5.92, F + 0.2), (5.35, 1.1), 0.17, 0.06, 1, caps=False)
        k.wbeam("wood_dark", (2.85, 1.08), (W - 0.12, 1.08), 0.17, 0.075)
        bricks(k, 0.42, 1.75, 4, spread=(1, 2, 2, 1))
        with k.at((4.45, 0, 1.28)):
            window(k, 1.3, 1.02, (3, 2), shutters="paint_teal", box="wood", arch=0.09, blooms=("petal_pink", "petal_white"), many=1.25)
        with k.at((dx, 0, F)):
            door_frame(k, arch=0.16, leaf=0.07)
        with k.at((2.5, -0.02, F + 1.62)):
            wall_lantern(k, 0.85)
        with k.at((dx + 0.35, -0.05, 2.86)):
            curl(k, "wood", 0.42, 0.075, 0.09, flat=True)
    k.tally("front")

    # left gable, chimney gable, back
    for side in (-1, 1):
        a, b = ((-w, d), (-w, -d)) if side < 0 else ((w, -d), (w, d))
        y_at = lambda x, s=side: (d - x) if s < 0 else (x - d)
        with k.wall(a, b):
            k.panel("plaster", [0, 0.65, 1.3, 1.95, 2.6, 3.25, 3.9, 4.55, D], F, lambda x, s=side: edge(s * (w - 0.05), y_at(x)), 6, seed=4 + side)
            k.wbeam("wood_dark", (0.1, F + 0.12), (D - 0.1, F + 0.12), 0.24, 0.10)
            k.wbeam("wood_dark", (-0.04, 2.8), (D + 0.04, 2.8), 0.28, 0.13, 4)
            if side < 0:
                with k.at((D / 2, 0, 1.2)):
                    window(k, 0.95, 1.06, (2, 2), shutters="paint_teal", arch=0.07)
                with k.at((D / 2, 0, 3.4)):
                    window(k, 0.62, 0.74, (2, 1), arch=0.1)
                for q, s in ((0, 1), (D, -1)):
                    k.wbeam("wood_dark", (q + s * 0.26, 0.6), (q + s * 1.0, 2.68), 0.19, 0.07, 3, bow=s * 0.1, caps=False)
                    k.wbeam("wood_dark", (q + s * 0.62, 2.92), (q + s * 1.72, 4.3), 0.17, 0.065, 2, bow=s * 0.1, caps=False)
                k.wbeam("wood_dark", (1.52, 4.38), (D - 1.52, 4.38), 0.22, 0.10)
                k.wbeam("wood_dark", (D / 2, 4.46), (D / 2, 5.6), 0.2, 0.08, 1, caps=False)
            else:
                for q, s in ((0, 1), (D, -1)):
                    k.wbeam("wood_dark", (q + s * 0.26, 0.6), (q + s * 1.35, 2.68), 0.19, 0.07, 3, bow=s * 0.12, caps=False)
                    k.wbeam("wood_dark", (q + s * 0.72, 2.92), (q + s * 1.9, 4.3), 0.17, 0.065, 2, bow=s * 0.08, caps=False)
                bricks(k, 4.45, 1.0, 4, spread=(2, 3, 2, 1))
    with k.wall((w, d), (-w, d)):
        k.panel("plaster", [0, 0.7, 1.4, 2.1, 2.8, 3.5, 4.2, 4.9, 5.5, W], F, lambda x: edge(w - x, d), 5, seed=7)
        k.wbeam("wood_dark", (0.1, F + 0.12), (W - 0.1, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (0.1, 2.74), (W - 0.1, 2.74), 0.24, 0.11, 4)
        for x in (2.5, 3.8):
            k.wbeam("wood_dark", (x, F + 0.2), (x, 2.64), 0.21, 0.085, caps=False)
        k.wbeam("wood_dark", (2.62, 0.62), (3.7, 2.62), 0.18, 0.065, 3, bow=0.06, caps=False)
        for x in (1.35, 4.95):
            with k.at((x, 0, 1.2)):
                window(k, 0.85, 1.0, (2, 2), shutters="paint_teal" if x > 3 else None, arch=0.07)
    corner_posts(k, W, D, F, T, 0.3, out=0.07)
    k.tally("walls")

    stack = lambda z: (lerp(1.0, 0.92, smooth(1.6, 2.9, z)), lerp(1.0, 0.58, smooth(1.6, 2.9, z)))
    chimney(k, 0.92, 1.5, 0, 6.95, course=0.56, base=(w + 0.4, 0), taper=stack, lean=(0.004, 0.012))
    k.tally("chimney")

    in_stack = lambda p: p.x > w - 0.02 and abs(p.y - 0.06) < 0.42
    gable_roof(k, G, "roof_red", 0.74, 0.66, 0.07, skip=in_stack, alt=("clay", 0.035), curls=0.95, ends=(0, 0.66), cap_range=(-G.L / 2 - 0.05, w - 0.05))
    moss(k, lambda u, v, h: G.p(0, u, v, h), [(-2.85, G.V - 0.5, 0.4), (-2.35, G.V - 0.36, 0.26), (-2.6, G.V - 0.95, 0.2), (2.85, 1.0, 0.3), (2.62, 1.4, 0.2)])
    k.tally("roof")

    hollow(k, 0.30, [(-w + 0.01, w - 0.01, -d + 0.01, d - 0.01)], -w + 0.2, w - 0.2, -d + 0.2, d - 0.2, F, 2.7, (dx - w, dx - w + 0.95, F + 2.0))
    step(k, 1.25, 0.42, F - 0.01, (dx - w + 0.475, -d - 0.02), n=2, rise=0.17)
    logs(k, 4, 3, 0.11, 0.5, (w + 0.36, -1.62, 0), (0, 0, math.pi / 2))
    pot(k, (-w + 0.35, -d - 0.45, 0))
    k.tally("extras")

    hinge = Vector((dx - w + 0.005, -d + 0.07, F))
    with door.at(hinge):
        door_leaf(door, 0.94, 1.985, "paint_teal", 0.16)
    k.wobble(0.14, 0.32, 2, keep=lambda p: smooth(0.8, 2.6, math.hypot(p.x - hinge.x - 0.5, p.y - hinge.y, (p.z - 1.3) * 0.7)))
    done("house_a", GROUP, k, {"door": (door, hinge)}, ao_dist=1.6)


# ------------------------------------------------------------------ house_b
def bench(k, w=1.3, at=(0, 0, 0), rot=(0, 0, 0), mat="wood"):
    with k.at(at, rot):
        for y in (-0.13, 0.09):
            k.box(mat, (w, 0.2, 0.055), (0, y, 0.43), (rr(-0.02, 0.02), 0, 0), 0.018)
        for x in (-1, 1):
            k.box("wood_dark", (0.09, 0.36, 0.41), (x * (w / 2 - 0.16), -0.02, 0.205), (0, 0, rr(-0.05, 0.05)), 0.02, ("-z", "+z"), taper=0.82, grain=Z)


def house_b():
    k, door = Kit(), Kit()
    F, T = 0.36, 3.2
    w, y0, y1, yf = 3.8, -1.2, 3.4, -3.4       # main block x = -w..w, y = y0..y1; wing reaches out to yf
    xw, cy = -0.2, 1.1                          # right wall of the wing, middle of the main block
    G = Gable(8.5, 2.3, 0.5, 6.1, T + 0.1, flare=0.55, sag=0.2, prow=0.22, wob=0.06, seed=5, slide=(0, 2.2, 0.37))
    Wg = Gable(4.95, 1.8, 0.45, 5.35, T + 0.1, flare=0.6, sag=0.08, prow=0.16, wob=0.05, seed=9)
    wc = Vector((-2.0, -1.375, 0))              # middle of the wing roof, its ridge runs along Y
    main_z = lambda x, y: G.under(x, y - cy, 0)
    wing_z = lambda x, y: Wg.under(y - wc.y, wc.x - x, 0) if abs(x - wc.x) < 2.2 else -9
    wing_y = lambda y: clamp(y, wc.y - 2.4, wc.y + 2.4)

    # base
    for a, b in (((-w, yf), (xw, yf)), ((w, y0), (w, y1)), ((w, y1), (-w, y1)), ((-w, y1), (-w, yf))):
        with k.wall(a, b):
            L = (Vector(b) - Vector(a)).length
            stones(k, "stone", 0.1, L - 0.1, 0, 0.42, d=0.15, w=0.62, bev=0.06, sides=False, ragged=0.05, jit=0.025)
    k.box("stone_dark", (2 * w, y1 - y0, 0.8), (0, cy, -0.1), bev=0, skip=("-z", "+z"))
    k.box("stone_dark", (xw + w, y0 - yf, 0.8), ((xw - w) / 2, (y0 + yf) / 2, -0.1), bev=0, skip=("-z", "+z"))
    for x, y in ((-w, yf), (xw, yf), (w, y1), (-w, y1)):
        k.box("stone", (0.54, 0.54, 0.5), (x + (0.08 if x < 0 and x != xw else -0.08), y + (0.08 if y < 0 else -0.08), 0.23), (0, 0, rr(-0.08, 0.08)), 0.08, jit=0.03, skip=("-z",), grain=X)
    k.tally("plinth")

    # wing front: the big gable
    with k.wall((-w, yf), (xw, yf)):
        L = xw + w
        k.panel("plaster", [0, 0.6, 1.2, 1.8, 2.4, 3.0, L], F, lambda x: wing_z(-w + x, yf) - 0.12, 6, seed=2)
        k.wbeam("wood_dark", (0.05, F + 0.12), (L - 0.05, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (-0.05, T - 0.04), (L + 0.05, T - 0.04), 0.27, 0.13, 3)
        k.wbeam("wood_dark", (L / 2, 4.42), (L / 2, 5.05), 0.2, 0.08, 1, caps=False)
        k.wbeam("wood_dark", (0.92, 4.3), (L - 0.92, 4.3), 0.2, 0.10)
        for q, s in ((0, 1), (L, -1)):
            k.wbeam("wood_dark", (q + s * 0.5, 3.3), (q + s * 1.28, 4.24), 0.17, 0.065, 2, bow=s * 0.08, caps=False)
            k.wbeam("wood_dark", (q + s * 0.22, 0.6), (q + s * 0.72, 1.2), 0.17, 0.06, 1, caps=False)
        k.wbeam("wood_dark", (0.1, 1.16), (L - 0.1, 1.16), 0.17, 0.08)
        with k.at((L / 2, 0, 1.36)):
            window(k, 1.5, 1.18, (3, 2), shutters="paint_coral", box="wood", arch=0.1, blooms=("petal_white", "petal_pink"), many=0.92)
        with k.at((L / 2, 0, 3.5)):
            window(k, 0.56, 0.58, (2, 1), arch=0.12)
    k.tally("wing")

    # porch wall with the door
    dx = 0.7
    with k.wall((xw, y0), (w, y0)):
        L = w - xw
        k.panel("plaster", [0, dx - 0.06, dx + 0.48, dx + 1.01, 2.4, 3.2, L], F, T + 0.08, 4, (dx - 0.06, dx + 1.01, F + 2.0), seed=6)
        k.wbeam("wood_dark", (0, 2.86), (L, 2.86), 0.22, 0.1)
        k.wbeam("wood_dark", (2.0, F), (2.0, 2.76), 0.2, 0.08, 1, caps=False)
        with k.at((dx, 0, F)):
            door_frame(k, arch=0.16, leaf=0.07)
        with k.at((2.95, 0, 1.25)):
            window(k, 1.0, 1.0, (2, 2), arch=0.07)
        with k.at((2.95, -0.26, F)):
            bench(k, 1.35)
    k.tally("porch wall")

    # sides and back
    with k.wall((xw, yf), (xw, y0)):
        L = y0 - yf
        k.panel("plaster", [0, 0.7, 1.45, L], F, lambda x: wing_z(xw - 0.05, yf + x) - 0.12, 3, seed=8)
        k.wbeam("wood_dark", (0.1, 2.86), (L, 2.86), 0.2, 0.09, 1)
        k.wbeam("wood_dark", (0.24, 0.5), (1.2, 2.78), 0.17, 0.065, 2, bow=0.1, caps=False)
    with k.wall((-w, y1), (-w, yf)):
        L = y1 - yf
        top = lambda x: (main_z(-w + 0.05, y1 - x) if y1 - x > y0 + 0.02 else wing_z(-w + 0.05, y1 - x)) - 0.12
        k.panel("plaster", [0, 0.75, 1.5, 2.3, 3.1, 3.85, 4.58, 5.3, 6.05, L], F, top, 6, seed=3)
        k.wbeam("wood_dark", (0.1, F + 0.12), (L - 0.1, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (-0.04, T - 0.04), (L + 0.04, T - 0.04), 0.25, 0.12, 3)
        k.wbeam("wood_dark", (4.6, F + 0.2), (4.6, T - 0.1), 0.22, 0.085, caps=False)
        k.wbeam("wood_dark", (0.24, 0.6), (1.1, 3.05), 0.18, 0.065, 3, bow=0.1, caps=False)
        k.wbeam("wood_dark", (4.38, 0.6), (3.5, 3.05), 0.18, 0.065, 3, bow=-0.1, caps=False)
        k.wbeam("wood_dark", (1.25, 4.5), (3.35, 4.5), 0.2, 0.09)
        k.wbeam("wood_dark", (2.3, 4.6), (2.3, 5.7), 0.19, 0.08, 1, caps=False)
        k.wbeam("wood_dark", (0.7, 3.3), (1.5, 4.42), 0.17, 0.065, 2, bow=0.06, caps=False)
        k.wbeam("wood_dark", (3.9, 3.3), (3.1, 4.42), 0.17, 0.065, 2, bow=-0.06, caps=False)
        with k.at((2.3, 0, 1.3)):
            window(k, 0.95, 1.1, (2, 2), shutters="paint_coral", arch=0.07)
        with k.at((5.7, 0, 1.4)):
            window(k, 0.6, 0.95, (1, 2), arch=0.07)
    with k.wall((w, y0), (w, y1)):
        L = y1 - y0
        k.panel("plaster", [0, 0.75, 1.5, 2.3, 3.1, 3.85, L], F, lambda x: main_z(w - 0.05, y0 + x) - 0.12, 6, seed=11)
        k.wbeam("wood_dark", (0.1, F + 0.12), (L - 0.1, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (-0.04, T - 0.04), (L + 0.04, T - 0.04), 0.25, 0.12, 3)
        for q, s in ((0, 1), (L, -1)):
            k.wbeam("wood_dark", (q + s * 0.24, 0.6), (q + s * 1.1, 3.05), 0.18, 0.065, 3, bow=s * 0.1, caps=False)
            k.wbeam("wood_dark", (q + s * 0.7, 3.3), (q + s * 1.5, 4.42), 0.17, 0.065, 2, bow=s * 0.06, caps=False)
        k.wbeam("wood_dark", (1.25, 4.5), (3.35, 4.5), 0.2, 0.09)
        with k.at((2.3, 0, 1.3)):
            window(k, 0.95, 1.1, (2, 2), shutters="paint_coral", arch=0.07, box="wood", blooms=("petal_white", "petal_pink"), many=0.92)
    with k.wall((w, y1), (-w, y1)):
        L = 2 * w
        k.panel("plaster", [i * L / 8 for i in range(9)], F, lambda x: main_z(w - x, y1 - 0.05) - 0.12, 4, seed=13)
        k.wbeam("wood_dark", (0.1, F + 0.12), (L - 0.1, F + 0.12), 0.24, 0.10)
        k.wbeam("wood_dark", (0.1, T - 0.12), (L - 0.1, T - 0.12), 0.24, 0.11, 3)
        for x in (2.6, 5.0):
            k.wbeam("wood_dark", (x, F + 0.2), (x, T - 0.2), 0.21, 0.085, caps=False)
        k.wbeam("wood_dark", (2.75, 0.62), (4.85, 3.0), 0.18, 0.065, 3, bow=0.1, caps=False)
        for x in (1.3, 6.3):
            with k.at((x, 0, 1.3)):
                window(k, 0.9, 1.0, (2, 2), arch=0.07)
    for x, y in ((-w, yf), (xw, yf), (w, y0), (w, y1), (-w, y1)):
        sx, sy = -1 if x in (-w,) else 1, -1 if y < 0 else 1
        k.box("wood_dark", (0.3, 0.3, T - F), (x + sx * 0.07 - sx * 0.15, y + sy * 0.07 - sy * 0.15, (T + F) / 2), bev=0.03, skip=("-z", "+z"), jit=0.012, grain=Z)
    k.tally("walls")

    # roofs: the front slope runs on over the porch right of the wing
    tiles = ("roof_teal", 0.74, 0.66, 0.07)
    under_wing = lambda p: p.x < xw and p.y < cy and p.z < wing_z(p.x, wing_y(p.y)) - 0.36
    under_main = lambda p: p.z < main_z(p.x, max(p.y, y0)) - 0.36 and p.y > y0 - 0.3
    with k.at((0, cy, 0)):
        rows = round(G.Vs[0] / 0.66)
        split = G.Vs[0] / rows * round(G.v_at(0, 2.3) / G.Vs[0] * rows)   # the row nearest the wall line
        roof_side(k, G, 1, *tiles)
        roof_side(k, G, 0, *tiles, V=split, skip=under_wing, rafters=0, deck=(6, 3), eave=False)
        roof_side(k, G, 0, *tiles, u0=xw + 0.02, top=split, deck=(4, 3))
        ridge(k, G, "roof_teal")
        for end in (-1, 1):
            barge(k, G, 1, end)
            finial(k, G, end, 0.85)
        barge(k, G, 0, 1)
        barge(k, G, 0, -1, v1=G.v_at(0, 2.3))
    with k.at(wc, (0, 0, math.pi / 2)):
        meet, wall_v = 0.55 - wc.y, Wg.v_at(0, 1.8)      # where the wing ridge dives into the main roof
        valley = lambda end: (lambda v: (-Wg.L / 2, lerp(meet, y0 - wc.y, clamp(v / wall_v)) + (0.2 if v < wall_v - 0.05 else end)))
        for side, end in ((0, -0.45), (1, -0.06)):
            roof_side(k, Wg, side, *tiles, skip=lambda p: under_main(p) or (p.y > y0 - 0.15 and p.x < -w + 0.2), deck=(4, 5), trim=valley(end))
        ridge(k, Wg, "roof_teal", b=1.75)
        barge(k, Wg, 0, -1)
        barge(k, Wg, 1, -1)
        finial(k, Wg, -1, 0.85)
    with k.at((1.75, cy + 0.62, 0)):
        chimney(k, 0.8, 0.72, 4.7, 7.15, course=0.45, pots=2, lean=(0.012, -0.01))
    k.tally("roof")

    # porch
    pf = -3.05
    n = 9
    for i in range(n):
        a, b = lerp(xw, w + 0.08, i / n), lerp(xw, w + 0.08, (i + 1) / n)
        k.plate("plank", [(a, pf, F - 0.07), (b, pf, F - 0.07), (b, y0, F - 0.07), (a, y0, F - 0.07)], Z, 0.07, 0.014, grain=Y)
    for a, b in (((xw, pf + 0.12), (w, pf + 0.12)), ((w, pf + 0.12), (w, y0))):
        with k.wall(a, b):
            L = (Vector(b) - Vector(a)).length
            stones(k, "stone", 0.05, L - 0.05, 0, F - 0.07, d=0.09, w=0.6, bev=0.05, sides=False, ragged=0)
            k.grid("stone_dark", lambda u, v: (u * L, 0, lerp(-0.5, F - 0.07, v)), 1, 1)
    k.box("stone", (0.4, 0.4, F), (w - 0.1, pf + 0.24, F / 2 - 0.08), bev=0.06, skip=("-z", "+z"), jit=0.02)
    py = pf + 0.2
    posts = (0.02, 1.72, w - 0.1)
    zb = main_z(1.8, py) - 0.33
    for x in posts:
        z = main_z(x, py) - 0.3
        k.beam("wood_dark", (x, py, F), (x + rr(-0.02, 0.02), py, z), 0.2, n=2, wob=0.012, caps=False)
        for s in (-1, 1):
            if posts[0] < x + s * 0.1 < posts[-1]:
                k.beam("wood_dark", (x, py, z - 0.55), (x + s * 0.5, py, z + 0.02), 0.12, n=2, bow=-0.05, caps=False)
    k.beam("wood_dark", (xw, py, main_z(xw + 0.6, py) - 0.24), (w + 0.12, py, main_z(w, py) - 0.24), 0.2, 0.22, n=2, ends=0.03)
    k.beam("wood_dark", (w - 0.1, py, main_z(w, py) - 0.24), (w - 0.1, y0, main_z(w, y0) - 0.32), 0.16, 0.2, caps=False)
    for a, b in (((posts[1], py), (posts[2], py)), ((posts[2], py), (posts[2], y0))):
        a, b = Vector((*a, F)), Vector((*b, F))
        for h, s in ((0.88, 0.11), (0.2, 0.08)):
            k.beam("wood", a + Z * h, b + Z * h, s, 0.075, caps=False)
        m = round((b - a).length / 0.3)
        for i in range(1, m):
            p = a.lerp(b, i / m)
            k.box("wood", (0.075, 0.075, 0.66), p + Z * 0.54, (0, 0, math.atan2(b.y - a.y, b.x - a.x)), 0.0, ("-z", "+z"), grain=Z)
    step(k, 1.45, 0.4, F - 0.01, (0.87, pf + 0.02), n=2, rise=0.18)
    with k.at((1.72, py - 0.12, zb - 0.02)):
        lantern(k, 0.9)
    pot(k, (2.15, pf - 0.3, 0), 0.2)
    k.tally("porch")

    hollow(k, 0.30, [(-w + 0.01, w - 0.01, y0 + 0.01, y1 - 0.01), (-w + 0.01, xw - 0.01, yf + 0.01, y0 + 0.01)], xw + 0.2, w - 0.2, y0 + 0.2, y1 - 0.2, F, 2.9, (xw + dx, xw + dx + 0.95, F + 2.0), rug="paint_coral")
    hinge = Vector((xw + dx + 0.005, y0 + 0.07, F))
    with door.at(hinge):
        door_leaf(door, 0.94, 1.985, "paint_coral", 0.16)
    k.wobble(0.13, 0.3, 4, keep=lambda p: smooth(0.9, 2.8, math.hypot(p.x - hinge.x - 0.5, p.y - hinge.y, (p.z - 1.3) * 0.7)))
    done("house_b", GROUP, k, {"door": (door, hinge)}, ao_dist=1.6)


# ------------------------------------------------------------------ house_c
def house_c():
    k, door = Kit(), Kit()
    F, J, T = 0.34, 2.98, 5.05          # ground floor, jetty, wall top
    g, u = 2.15, 2.46                   # half widths below and above the jetty
    G = Gable(5.85, u, 0.5, 7.95, T + 0.1, flare=0.55, sag=0.13, prow=0.26, wob=0.06, seed=12)
    skin = lambda x, y: G.under(y, -x, 0)       # the ridge runs along Y: local x = world y, local y = -world x
    corners = lambda r: ((-r, -r), (r, -r), (r, r), (-r, r))

    # ground floor: rough masonry
    dx, L = g - 0.475, 2 * g
    small = lambda x: (x - 0.34, x + 0.34, 1.24, 2.15)
    big = lambda x: (x - 0.54, x + 0.54, 1.22, 2.3)
    holes = {0: [(dx - 0.16, dx + 1.11, -1, F + 2.12), small(0.84), small(L - 0.84)], 1: [big(2.15)], 2: [big(1.35)], 3: [big(2.15)]}
    c = corners(g)
    for i in range(4):
        with k.wall(c[i], c[(i + 1) % 4]):
            stones(k, "stone", 0.2, L - 0.2, 0, J - 0.1, d=0.10, w=0.66, rows=6, bev=0.065, sides=False, ragged=0, jit=0.028, holes=holes[i])
            if i == 0:
                for x0, x1, z0 in ((0, dx - 0.06, -0.5), (dx + 1.01, L, -0.5), (dx - 0.06, dx + 1.01, F + 2.0)):
                    k.grid("stone_dark", lambda a, b: (lerp(x0, x1, a), 0.02, lerp(z0, J, b)), 2, 2)
            else:
                k.grid("stone_dark", lambda a, b: (a * L, 0.02, lerp(-0.5, J, b)), 3, 3)
    for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        z = -0.3
        for i in range(4):
            h = (J + 0.22) / 4 * rr(0.97, 1.03)
            along = 0.6 if (i + (sx * sy > 0)) % 2 else 0.42
            k.box("stone", (along, 1.02 - along, h), (sx * (g + 0.12 - along / 2), sy * (g + 0.12 - (1.02 - along) / 2), z + h / 2), bev=0.055, jit=0.025, skip=("-z",), grain=X)
            z += h - 0.004
    k.tally("masonry")
    with k.wall(c[0], c[1]):
        with k.at((dx, 0, F)):
            door_frame(k, arch=0.18, d=0.16, leaf=0.05)
        for x in (0.84, L - 0.84):
            with k.at((x, -0.02, 1.32)):
                window(k, 0.46, 0.78, (1, 2), arch=0.1, box="wood", blooms=("petal_pink", "petal_white"), many=0.8)
    for i, (x, sh) in {1: (2.15, "paint_teal"), 2: (1.35, None), 3: (2.15, None)}.items():
        with k.wall(c[i], c[(i + 1) % 4]):
            with k.at((x, -0.02, 1.3)):
                window(k, 0.86, 0.95, (2, 2), arch=0.1, shutters=sh)
    k.tally("ground openings")

    # jetty: floor beams poking out, thick bressummer
    for i in range(6):
        x = lerp(-g + 0.1, g - 0.1, i / 5)
        k.box("wood_dark", (0.17, 0.62, 0.2), (x, u - 0.2, J - 0.12), bev=0.025, skip=("-y",), jit=0.006, grain=Y)
        if abs(x) > 1.2:
            k.box("wood_dark", (0.17, 0.62, 0.2), (x, 0.2 - u, J - 0.12), bev=0.025, skip=("+y",), jit=0.006, grain=Y)
    c = corners(u + 0.03)
    for i in range(4):
        with k.wall(c[i], c[(i + 1) % 4]):
            k.box("wood_dark", (2 * u + 0.16, 0.3, 0.27), (u + 0.03, 0.1, J + 0.12), bev=0.03, jit=0.008, skip=("+y",), grain=X)
    k.poly("plank", [(-u, -u, J), (u, -u, J), (u, u, J), (-u, u, J)], [(3, 2, 1, 0)], X)

    # upper floor
    c, L, fd = corners(u), 2 * u, 0.62           # fd: half width of the balcony door
    for i in range(4):
        gable = i in (0, 2)
        top = {0: lambda x: skin(-u + x, -u + 0.05), 1: lambda x: skin(u - 0.05, -u + x), 2: lambda x: skin(u - x, u - 0.05), 3: lambda x: skin(-u + 0.05, u - x)}[i]
        with k.wall(c[i], c[(i + 1) % 4]):
            k.panel("plaster", [0, 0.65, 1.3, 1.85, L / 2, L - 1.85, L - 1.3, L - 0.65, L], J + 0.2, lambda x: top(x) - 0.12, 6 if gable else 3, seed=20 + i)
            k.wbeam("wood_dark", (-0.03, T - 0.02), (L + 0.03, T - 0.02), 0.25, 0.12, 3)
            for q, s in ((0, 1), (L, -1)):
                k.wbeam("wood_dark", (q + s * 0.24, J + 0.3), (q + s * (0.86 if gable else 1.0), T - 0.12), 0.18, 0.07, 2, bow=s * 0.09, caps=False)
                if gable:
                    k.wbeam("wood_dark", (q + s * 0.72, T + 0.1), (q + s * 1.62, 6.42), 0.17, 0.065, 2, bow=s * 0.08, caps=False)
                    k.wbeam("wood_dark", (q + s * 1.2, J + 0.2), (q + s * 1.2, T - 0.1), 0.18, 0.08, 1, caps=False)
            if gable:
                k.wbeam("wood_dark", (1.42, 6.52), (L - 1.42, 6.52), 0.2, 0.09)
                k.wbeam("wood_dark", (L / 2, 6.6), (L / 2, 7.5), 0.18, 0.075, 1, caps=False)
            if i == 0:
                with k.at((L / 2, 0, 5.42)):
                    window(k, 0.58, 0.66, (2, 1), arch=0.12)
                with k.at((L / 2, 0, J + 0.28)):
                    glass(k, 2 * fd, 1.62, 4, 3, -0.04, arch=0.12)
                    for s in (-1, 1):
                        k.wplate("wood", *sorted((s * fd, s * (fd + 0.12))), 0, 1.54, 0.13, 0.022)
                        k.wplate("plank_white", *sorted((s * 0.012, s * 0.09)), 0, 1.6, 0.085, 0.015, sides=False)
                    pts = [Vector((x, 0, 1.68 - 0.12 * (x / fd) ** 2)) for x in np.linspace(-fd - 0.14, fd + 0.14, 6)]
                    k.sweep("wood", pts, [(0.07, 0), (0.07, 0.12), (0.05, 0.145), (-0.05, 0.145), (-0.07, 0.12), (-0.07, 0)], FRONT, open_back=True)
                    for x in (-0.34, 0.34):
                        k.wplate("plank_white", x - 0.022, x + 0.022, 0.4, 1.56, 0.075, 0.012, sides=False)
                    for z in (0.4, 1.0):
                        k.wplate("plank_white", -fd, fd, z - 0.03, z + 0.03, 0.08, 0.012, sides=False)
            else:
                with k.at((L / 2, 0, J + 0.72)):
                    window(k, 0.9, 0.98, (2, 2), arch=0.07, shutters="paint_teal" if i != 3 else None)
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box("wood_dark", (0.29, 0.29, T - J), (sx * (u + 0.07 - 0.145), sy * (u + 0.07 - 0.145), (T + J) / 2 + 0.1), bev=0.03, skip=("-z", "+z"), jit=0.012, grain=Z)
    k.tally("upper floor")

    # balcony: a roof for the front door
    bw, bd, bz = 1.2, 1.0, J + 0.1
    y = -u - 0.05
    for i in range(6):
        a, b = lerp(-bw, bw, i / 6), lerp(-bw, bw, (i + 1) / 6)
        k.hexa("plank", [(p, q, r) for r in (bz, bz + 0.07) for q in (y - bd, y) for p in (a, b)], 0.014, skip=("+y",), grain=Y)
    for s in (-1, 1):
        x = s * 0.86
        k.beam("wood_dark", (x, y + 0.1, bz - 0.09), (x, y - bd - 0.08, bz - 0.09), 0.17, 0.18, ends=0.03)
        k.beam("wood_dark", (x, -g - 0.05, bz - 1.2), (x, y - bd + 0.2, bz - 0.12), 0.17, 0.17, up=(0, -1, 1), n=3, bow=-0.13, caps=False)
        k.box("stone", (0.3, 0.24, 0.24), (x, -g - 0.1, bz - 1.28), bev=0.05, skip=("+y",), jit=0.015)
        for yy in (y - bd + 0.07, y - 0.06):
            k.beam("wood_dark", (s * (bw - 0.07), yy, bz + 0.05), (s * (bw - 0.07), yy, bz + 0.95), 0.13, ends=0.025)
    fr = y - bd + 0.07
    for a, b in (((-bw + 0.07, fr), (bw - 0.07, fr)), ((-bw + 0.07, y), (-bw + 0.07, fr)), ((bw - 0.07, fr), (bw - 0.07, y))):
        with k.wall(a, b, bz):
            M = (Vector(b) - Vector(a)).length
            k.box("wood", (M + 0.1, 0.13, 0.075), (M / 2, 0, 0.86), bev=0.02, grain=X)
            k.box("wood", (M, 0.07, 0.07), (M / 2, 0, 0.2), bev=0.0, grain=X)
            n = max(3, round(M / 0.25))
            for i in range(n):
                k.box("wood", (0.15, 0.035, 0.62), ((i + 0.5) * M / n, 0, 0.52), bev=0.0, skip=("-z", "+z"), grain=Z)
    with k.at((0, fr - 0.06, bz + 0.74)):
        flower_box(k, 1.9, "wood", ("petal_pink", "petal_white"), 10, many=0.68, thrifty=True)
    with k.at((0, y - bd + 0.2, bz - 0.03)):
        lantern(k, 0.95)
    k.tally("balcony")

    # roof, dormer and chimney
    tiles = ("roof_red", 0.74, 0.66, 0.07)
    D = Gable(1.75, 0.68, 0.22, 7.16, 6.34, flare=0.5, sag=0.03, prow=0.08, wob=0.02, seed=4)
    dc = Vector((1.78, 0.1, 0))                # the dormer's ridge runs along X out of the right-hand slope
    df = 2.2                                   # its front wall
    in_dormer = lambda p: 0.7 < p.x < df + 0.3 and abs(p.y - dc.y) < 0.6 and p.z < D.under(0, p.y - dc.y, 0) - 0.1
    in_main = lambda p: p.z < skin(p.x, p.y) - 0.22
    with k.at(rot=(0, 0, math.pi / 2)):
        gable_roof(k, G, *tiles, skip=in_dormer, alt=("clay", 0.03), curls=0.95)
    with k.at(dc):
        for side in (0, 1):
            roof_side(k, D, side, "roof_red", 0.5, 0.45, 0.055, skip=in_main, rafters=0, deck=(2, 3))
            barge(k, D, side, 1)
        ridge(k, D, "roof_red", a=-0.75, r=0.14)
    with k.wall((df, dc.y - 0.62), (df, dc.y + 0.62)):
        k.panel("plaster", [0, 0.31, 0.62, 0.93, 1.24], 5.2, lambda x: D.under(0, x - 0.62, 0.08), 3, bulge=0.0)
        with k.at((0.62, 0, 5.74)):
            window(k, 0.66, 0.7, (2, 2), arch=0.1)
        for x in (0.06, 1.18):
            k.wbeam("wood_dark", (x, 5.2), (x, 6.35), 0.15, 0.06, 1, caps=False)
    for s in (-1, 1):
        yy = dc.y + s * 0.62
        z = lambda x: skin(x, yy) - 0.1
        k.poly("plaster", [(df, yy, z(df)), (df, yy, 6.38), (1.2, yy, 6.38), (1.2, yy, z(1.2))], [(0, 1, 2, 3) if s < 0 else (3, 2, 1, 0)], X)
    with k.at((-1.12, 1.15, 0)):
        chimney(k, 0.72, 0.8, 6.2, 8.75, course=0.5, pots=2, lean=(-0.01, 0.012))
    k.tally("roof")

    hollow(k, F - 0.045, [(-g + 0.03, g - 0.03, -g + 0.03, g - 0.03), (dx - g - 0.03, dx - g + 0.98, -g - 0.10, -g + 0.03)], -g + 0.2, g - 0.2, -g + 0.2, g - 0.2, F, J - 0.1, (dx - g, dx - g + 0.95, F + 2.0), rug="paint_teal")
    step(k, 1.35, 0.42, F - 0.01, (0, -g - 0.1), n=2, rise=0.17)
    barrel(k, 0.31, 0.8, (g + 0.5, -1.5, 0))
    for x in (-1, 1):
        pot(k, (x * 1.18, -g - 0.42, 0), 0.19, n=5, many=1.2)
    k.tally("extras")
    hinge = Vector((dx - g + 0.005, -g + 0.05, F))
    with door.at(hinge):
        door_leaf(door, 0.94, 1.985, "paint_teal", 0.18)
    k.wobble(0.15, 0.3, 6, keep=lambda p: smooth(0.9, 2.8, math.hypot(p.x - hinge.x - 0.5, p.y - hinge.y, (p.z - 1.3) * 0.7)))
    done("house_c", GROUP, k, {"door": (door, hinge)}, ao_dist=1.6)


# ------------------------------------------------------------------ house_d
def house_d():
    k, door = Kit(), Kit()
    F, R, T = 0.3, 2.2, 2.25
    da = -math.pi / 2                                    # the door looks toward -Y
    eave = lambda a: 0.50 * math.exp(-(((a - da + math.pi) % TAU - math.pi) / 0.42) ** 2)     # brow over the door
    prof = [(0.0, 5.55), (0.24, 5.15), (0.62, 4.6), (1.18, 3.95), (1.82, 3.32), (2.42, 2.74), (2.9, 2.16)]
    pr, pz = zip(*prof)
    pv = [0.0]
    for a, b in zip(prof, prof[1:]):
        pv.append(pv[-1] + math.dist(a, b))
    V = pv[-1]

    def S(a, v, h=0.0):
        r, z = float(np.interp(v, pv, pr)), float(np.interp(v, pv, pz))
        f = clamp(v / V)
        z += eave(a) * smooth(0.35, 1.0, f) + 0.05 * noise(a, v)
        r += (v - V) * 0.6 if v > V else 0
        z -= (v - V) * 0.8 if v > V else 0
        return Vector((math.cos(a) * (r + h * 0.62), math.sin(a) * (r + h * 0.62), z + h * 0.78))
    from mathutils import noise as mn
    noise = lambda a, v: mn.noise(Vector((math.cos(a) * 1.6, math.sin(a) * 1.6, v * 0.7)))

    # plinth, wall, posts
    hw = 0.475 / R
    round_stones(k, "stone", lambda z: R + 0.05, 0, 0.44, 0.44, 0.6, 0.12, 0.05, a0=da + hw * 1.45, a1=da + TAU - hw * 1.45, back=None)
    k.lathe("stone_dark", [(R + 0.04, -0.5), (R + 0.04, 0.4), (R - 0.2, 0.4)], 24)
    top, hq = 2.55, hw * 1.13  # its edge hides inside the door posts
    cols = [da + hq] + [lerp(da + hq, da + TAU - hq, i / 22) for i in range(1, 22)] + [da + TAU - hq]
    rows = [0.3, 0.9, 1.5, 2.1, top]
    vs = [pol(R + 0.03 * mn.noise(Vector((math.cos(a) * 2, math.sin(a) * 2, z))), a, z) for a in cols for z in rows]
    m = len(rows)
    k.poly("plaster", vs, [(i * m + j, (i + 1) * m + j, (i + 1) * m + j + 1, i * m + j + 1) for i in range(len(cols) - 1) for j in range(m - 1)], X)
    with k.spoke(R * math.cos(hw), da, F):
        k.grid("plaster", lambda u, v: (lerp(-0.6, 0.6, u), 0.02, lerp(2.0, 2.6, v)), 2, 1)
        with k.at((-0.475, 0, 0)):
            door_frame(k, arch=0.2, d=0.16, back=0.24, leaf=0.06)
    win = (da - 1.12, da + 1.12, da + math.pi + 0.35)
    for a in (0.56, 1.67, 2.3, 2.95, 4.05, 4.62, 5.72):
        a += da
        k.beam("wood_dark", pol(R + 0.02, a, F), pol(R + 0.03, a + rr(-0.02, 0.02), 2.5), 0.2, 0.18, up=pol(1, a), n=2, wob=0.015, caps=False)
    for z, d in ((0.52, 0.08), (2.22, 0.08)):
        arc = [da + hw + 0.12 + (TAU - 2 * hw - 0.24) * i / 24 for i in range(25)]
        k.sweep("wood_dark", [pol(R + 0.02, a, z) for a in arc], rect(0.17, 0.17, 0.025), Z)
    for i, a in enumerate(win):
        with k.spoke(R + 0.02, a, 1.12):
            window(k, 0.72, 0.78, (2, 2), arch=0.16, shutters="paint_coral" if i < 2 else None, box="wood" if i == 1 else None, blooms=("petal_white", "petal_pink"), d=0.13, back=0.12, many=1.2)
    k.tally("walls")

    # thatch
    k.grid("straw", lambda u, v: S(-u * TAU, V * v, 0.0), 24, 7, grain=Z)
    k.grid("straw", lambda u, v: S(-u * TAU, lerp(V, V - 0.1, v), lerp(0.05, -0.34, v)), 24, 1)
    k.grid("straw", lambda u, v: S(-u * TAU, lerp(V - 0.1, V - 0.9, v), -0.34), 24, 1)
    thatch(k, S, V, lambda v: (0.0, TAU), lambda v: float(np.interp(v, pv, pr)), closed=True)
    k.lathe("straw", [(0.42, 5.0), (0.34, 5.32), (0.2, 5.52), (0.17, 5.62), (0.3, 5.92), (0.2, 6.0), (0, 5.94)], 9, wob=0.25, edge=[0, 0, 0, 0, 0.6, 0.4])
    for z, r in ((5.57, 0.215), (5.02, 0.46)):
        k.ring("rope", r, 0.042, (0, 0, z), n=12, sides=5)
    with k.at((0, 0, 5.8), (0, 0, 0.5)):
        curl(k, "wood", 0.95, 0.12, 0.12, n=11)
    k.tally("thatch")

    # crooked stove pipe
    a = math.pi / 2 - 0.75
    p = [pol(1.35, a, 3.3), pol(1.38, a, 4.3), pol(1.52, a, 4.85), pol(1.46, a, 5.4)]
    k.tube("metal_iron", p, [0.14, 0.14, 0.135, 0.13], 8)
    k.lathe("metal_iron", [(0.17, 0), (0.17, 0.08), (0.13, 0.08)], 8, pol(1.375, a, 4.12), edge=[0.3, 0.6])
    k.lathe("metal_iron", [(0.27, 0.0), (0.24, 0.05), (0.0, 0.2)], 8, pol(1.46, a, 5.5), edge=[1, 0.2])
    k.lathe("metal_iron", [(0.0, -0.001), (0.27, 0.0)], 8, pol(1.46, a, 5.5))
    for i in range(3):
        k.beam("metal_iron", pol(1.46, a, 5.35) + pol(0.115, i * 2.1), pol(1.46, a, 5.54) + pol(0.13, i * 2.1), 0.03, caps=False)

    # yard
    dice = random.getstate()                                                             # the inside belongs to home_bram, see hollow()
    k.poly("stone_dark", [pol(R - 0.02, TAU * i / 24, F - 0.04) for i in range(24)], [tuple(range(24))], X, rnd=0.5)
    random.setstate(dice)
    for _ in range(12):                                                                  # the floor, wall, ceiling and rug that stood here rolled three dice each
        random.random()
    step(k, 1.3, 0.6, F - 0.01, (0, -R + 0.14), n=2, rise=0.15)
    with k.spoke(R + 0.62, da - 0.43, 2.35):
        lantern(k, 0.9)
        k.tube("rope", [(0, 0, 0.35), (0, 0, -0.02)], 0.014, 4)
    with k.spoke(R + 0.42, da + 1.95):
        logs(k, 4, 3, 0.1, 0.5)

    # the back: a trellis that has lost a slat, and the broom that is always looked for at the front
    bend = lambda x: x * x / (2 * R)
    with k.spoke(R + 0.06, da + 2.625):
        for x, z in ((-0.45, 1.94), (-0.15, 2.05), (0.15, 1.60), (0.45, 2.00)):
            k.beam("wood", (x, bend(x) - 0.03, 0.12), (x + rr(-0.025, 0.025), bend(x) - 0.03, z), 0.055, 0.035, up=(0, -1, 0), ends=0.01)
        for z, x0, x1 in ((0.72, -0.54, 0.54), (1.10, -0.53, 0.20), (1.48, -0.54, 0.53), (1.84, -0.52, 0.52)):
            k.bar("wood", [(lerp(x0, x1, i / 3), bend(lerp(x0, x1, i / 3)) - 0.065, z + rr(-0.02, 0.02)) for i in range(4)], 0.045, 0.03)
        ivy(k, [(-0.36, -0.12, 0.05), (-0.26, -0.10, 0.62), (0.02, -0.09, 1.06), (-0.10, -0.09, 1.48), (0.18, -0.08, 1.86), (0.30, -0.06, 2.12)], 30, 0.25, (0.14, 0.21), blooms="petal_white")
        ivy(k, [(0.34, -0.12, 0.05), (0.40, -0.09, 0.6), (0.28, -0.08, 1.0)], 9, 0.18, (0.12, 0.18))
    with k.spoke(R + 0.05, da + 4.36):
        k.tube("wood", [(0.16, -0.40, 0.30), (0.08, -0.22, 0.95), (0.0, -0.05, 1.62)], [0.022, 0.020, 0.018], 6)
        with k.at((0.20, -0.48, 0.02), (-0.25, -0.12, 0.2)):
            k.lathe("straw", [(0.0, -0.01), (0.165, 0.0), (0.135, 0.16), (0.055, 0.36), (0.032, 0.40), (0, 0.41)], 9, edge=[0, 0.6, 0, 0, 0], wob=0.25)
            k.ring("rope", 0.050, 0.014, (0, 0, 0.34), n=8, sides=4)
    pot(k, pol(R + 0.42, da + 0.5), 0.2, ("petal_white", "petal_pink"))
    bench(k, 1.15, pol(R + 0.45, da - 1.12), (0, 0, da - 1.12 + math.pi / 2))
    k.tally("yard")

    hinge = Vector((-0.47, -R * math.cos(hw) + 0.06, F))
    with door.at(hinge):
        door_leaf(door, 0.94, 1.985, "paint_coral", 0.2)
    k.wobble(0.12, 0.35, 8, keep=lambda q: smooth(0.9, 2.6, math.hypot(q.x, q.y - hinge.y, (q.z - 1.3) * 0.7)))
    done("house_d", GROUP, k, {"door": (door, hinge)}, ao_dist=1.6)


# ------------------------------------------------------------------ boathouse
def oar(k, a, b, blade=0.55, mat="wood", tip="paint_teal"):
    """Oar from grip a to blade end b, blade flat toward -Y of the frame."""
    a, b = Vector(a), Vector(b)
    t = (b - a).normalized()
    k.tube(mat, [a, a + t * 0.16, a + t * 0.17, b - t * blade], [0.026, 0.026, 0.034, 0.034], 6, up=Y)
    s = t.cross(Y).normalized()
    c = b - t * blade
    pts = [c - s * 0.045, c + t * 0.14 - s * 0.1, b - t * 0.03 - s * 0.105, b + t * 0.0 - s * 0.05, b + s * 0.05, b - t * 0.03 + s * 0.105, c + t * 0.14 + s * 0.1, c + s * 0.045]
    vs = [p + Y * q for q in (-0.022, 0.022) for p in pts]
    n = len(pts)
    k.poly(tip, vs, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], t, edge=[0, 0] + [0.7] * n, convex=True)


def boathouse():
    k = Kit()
    w, y0, y1, T = 2.9, -2.35, 2.35, 2.85
    G = Gable(6.0, w, 0.55, 5.3, T + 0.12, flare=0.5, sag=0.2, prow=0.38, wob=0.07, seed=21)
    skin = lambda x, y: G.under(y, -x, 0)
    P = lambda x, y: (x, y)
    base = 0.52

    # footings, sills and boarded walls, outside and inside
    runs = [(P(w, y0), P(w, y1)), (P(w, y1), P(-w, y1)), (P(-w, y1), P(-w, y0))]
    tops = [lambda x: skin(w, y0 + x), lambda x: skin(w - x, y1), lambda x: skin(-w, y1 - x)]
    L = (y1 - y0, 2 * w, y1 - y0)
    holes = ([(1.95, 2.95, 1.25, 2.2)], [(2.35, 3.45, 1.35, 2.35)], [(1.75, 2.75, 1.25, 2.2)])
    for i, (a, b) in enumerate(runs):
        top = lambda x, f=tops[i]: f(x) - 0.13
        with k.wall(a, b):
            stones(k, "stone", 0, L[i], 0, base, d=0.17, w=0.62, bev=0.065, sides=False, ragged=0.04, jit=0.03)
            k.grid("stone_dark", lambda u, v: (u * L[i], 0.01, lerp(-0.5, base, v)), 1, 1)
            k.box("wood_dark", (L[i] + 0.1, 0.34, 0.2), (L[i] / 2, 0.07, base + 0.08), bev=0.03, jit=0.008, grain=X)
            boards(k, "wood", 0.08, L[i] - 0.08, base + 0.12, top, 0.4, 0.05, holes=holes[i], alt=("plank", 0.16))
            hx = holes[i][0]
            with k.at(((hx[0] + hx[1]) / 2, 0.02, hx[2] + 0.06)):
                window(k, hx[1] - hx[0] - 0.14, hx[3] - hx[2] - 0.14, (2, 2), "wood_dark", d=0.11, shutters="paint_coral" if i == 0 else None)
        with k.wall(b, a):
            q = [(L[i] - h[1], L[i] - h[0], h[2], h[3]) for h in holes[i]]
            with k.at((0, -0.13, 0)):
                k.grid("stone", lambda u, v: (u * L[i], -0.08, lerp(-0.1, base, v)), 4, 1)
                boards(k, "plank", 0.0, L[i], base + 0.1, lambda x, t=top: t(L[i] - x) - 0.03, 0.46, 0.03, holes=q, alt=("wood", 0.2))
                with k.at(((q[0][0] + q[0][1]) / 2, 0.04, q[0][2] + 0.06)):
                    window(k, q[0][1] - q[0][0] - 0.14, q[0][3] - q[0][2] - 0.14, (2, 2), "wood_dark", d=0.1)
    for s in (-1, 1):
        for y in (y0, y1):
            k.box("stone", (0.6, 0.6, base + 0.1), (s * (w - 0.02), y, base / 2 - 0.05), (0, 0, rr(-0.1, 0.1)), 0.09, jit=0.035, skip=("-z",), grain=X)
            k.beam("wood_dark", (s * (w - 0.02), y, base), (s * (w - 0.02), y, T + 0.02), 0.32, n=2, wob=0.012, caps=False)
        k.beam("wood_dark", (s * (w - 0.02), y0 - 0.5, T - 0.02), (s * (w - 0.02), y1 + 0.3, T - 0.02), 0.28, 0.26, n=3, wob=0.012, ends=0.04)
    k.tally("walls")

    # three trusses, the front one with big curved braces
    for j, y in enumerate((y0, 0.0, y1 - 0.25)):
        k.beam("wood_dark", (-w + 0.05, y, T + 0.02), (w - 0.05, y, T + 0.02), 0.26, 0.3, n=4, bow=0.06, caps=False)
        zr = skin(0, y)
        k.beam("wood_dark", (0, y, T + 0.3), (0, y, zr - 0.2), 0.2, up=Y, caps=False)
        for s in (-1, 1):
            k.beam("wood_dark", (s * 0.08, y, T + 0.62), (s * 1.35, y, skin(s * 1.35, y) - 0.2), 0.16, up=(0, 1, 0), n=2, bow=0.0, caps=False)
            if j < 2:
                k.beam("wood_dark", (s * (w - 0.1), y, T - 1.15), (s * (w - 1.25), y, T - 0.05), 0.2, 0.2, up=(s, 0, 1), n=4, bow=-0.16, caps=False)
            if j == 1:
                k.beam("wood_dark", (s * (w - 0.24), y, 0.1), (s * (w - 0.24), y, T + 0.1), 0.24, caps=False)
    # the boarded gable over the opening
    with k.wall((-w, y0), (w, y0)):
        boards(k, "wood", 0.2, 2 * w - 0.2, T + 0.12, lambda x: skin(x - w, y0) - 0.16, 0.4, 0.05, y=0.02, alt=("plank", 0.16))
    with k.wall((w, y0 + 0.1), (-w, y0 + 0.1)):
        boards(k, "plank", 0.2, 2 * w - 0.2, T + 0.12, lambda x: skin(w - x, y0) - 0.18, 0.5, 0.02)
    k.tally("frame")

    # little sail boat sign
    with k.at((0, y0 - 0.13, T + 0.92)):
        hull = [(-0.62, 0, 0.0), (-0.42, 0, -0.27), (0.4, 0, -0.27), (0.66, 0, 0.04)]
        k.plate("paint_coral", hull, FRONT, 0.075, 0.025)
        k.wplate("wood", -0.03, 0.03, 0.0, 0.95, 0.06, 0.012)
        k.plate("cloth_cream", [(0.06, 0, 0.12), (0.56, 0, 0.16), (0.06, 0, 0.92)], FRONT, 0.05, 0.02)
        k.plate("cloth_mustard", [(-0.06, 0, 0.14), (-0.06, 0, 0.78), (-0.42, 0, 0.16)], FRONT, 0.05, 0.02)
        k.wplate("wood_dark", -0.5, 0.5, -0.2, -0.13, 0.095, 0.015)
    with k.at(rot=(0, 0, math.pi / 2)):
        gable_roof(k, G, "roof_teal", 0.74, 0.66, 0.07, curls=0.95)
        moss(k, lambda u, v, h: G.p(0, u, v, h), [(2.2, G.V - 0.5, 0.36), (1.75, G.V - 0.34, 0.22)])
        moss(k, lambda u, v, h: G.p(1, u, v, h), [(-2.3, 1.2, 0.3), (-1.95, 1.55, 0.2)])
    k.tally("roof")

    # floor and boat skids
    k.poly("sand", [(-w, y0 - 0.1, 0.03), (w, y0 - 0.1, 0.03), (w, y1, 0.03), (-w, y1, 0.03)], [(0, 1, 2, 3)], X)
    for x in (-1.15, 0.05):
        k.beam("wood_dark", (x, y0 - 1.1, 0.02), (x, y1 - 0.7, 0.13), 0.2, 0.16, n=2, ends=0.04)
    for i in range(5):
        y = lerp(y0 - 0.8, y1 - 1.1, i / 4)
        k.beam("wood", (-1.45, y, 0.05), (0.35, y + rr(-0.05, 0.05), 0.05), 0.17, 0.13, ends=0.03)

    # workbench along the right wall
    bx, zt = 2.28, 0.88
    for i in range(2):
        k.box("plank", (0.36, 2.9, 0.09), (bx - 0.18 + i * 0.37, 0.25, zt - 0.045), (0, 0, rr(-0.008, 0.008)), 0.02)
    for y in (-1.0, 1.5):
        for x in (bx - 0.26, bx + 0.26):
            k.box("wood_dark", (0.13, 0.13, zt - 0.08), (x, y, (zt - 0.08) / 2), bev=0.02, skip=("-z", "+z"), taper=0.92)
        k.beam("wood_dark", (bx - 0.26, y, 0.3), (bx + 0.26, y, 0.3), 0.1, caps=False)
    k.box("wood", (0.5, 2.4, 0.05), (bx, 0.25, 0.36), bev=0.014)
    k.box("wood_dark", (0.12, 0.3, 0.22), (bx - 0.42, -0.72, zt - 0.09), bev=0.025)
    k.tube("metal_iron", [(bx - 0.5, -0.72, zt - 0.12), (bx - 0.62, -0.72, zt - 0.12)], 0.03, 6)
    k.tube("metal_iron", [(bx - 0.6, -0.72, zt - 0.28), (bx - 0.6, -0.72, zt + 0.04)], 0.016, 5)
    with k.at((bx, 0.45, zt), (0, 0, 0.5)):                               # block plane
        k.box("wood", (0.12, 0.42, 0.1), (0, 0, 0.05), bev=0.02)
        k.box("metal_iron", (0.08, 0.02, 0.16), (0, 0.04, 0.14), (-0.5, 0, 0), 0.0)
        k.box("wood_dark", (0.06, 0.07, 0.1), (0, 0.15, 0.13), (-0.2, 0, 0), 0.02)
    with k.at((bx - 0.12, -0.25, zt + 0.045), (0, 0, 0.9)):               # mallet
        k.tube("wood", [(0, -0.2, 0), (0, 0.16, 0)], 0.02, 6)
        k.box("wood_dark", (0.24, 0.12, 0.12), (0, 0.2, 0.015), bev=0.025)
    for x, y, m in ((bx + 0.16, 1.05, "paint_teal"), (bx - 0.06, 1.28, "paint_coral"), (bx + 0.2, 1.42, "cloth_cream")):
        k.lathe("clay", [(0.07, 0), (0.09, 0.15), (0.1, 0.16), (0.1, 0.19), (0.078, 0.19), (0.072, 0.15)], 8, (x, y, zt), edge=[0, 0, 0, 0.6, 0])
        k.lathe(m, [(0.08, 0.165), (0, 0.17)], 8, (x, y, zt))
    crate(k, (0.42, 0.55, 0.28), (bx, -0.35, 0.385), mat="plank", slats=1)
    coil(k, (bx, 0.85, 0.385), 0.17)
    with k.wall((w - 0.18, y1), (w - 0.18, y0)):                           # tools on the wall over the bench
        for x, z in ((1.0, 1.78), (3.2, 1.75)):
            with k.at((x, -0.06, z)):
                if x < 2:
                    k.plate("metal_iron", [(-0.3, 0, -0.05), (0.24, 0, -0.1), (0.24, 0, 0.08), (-0.3, 0, 0.03)], FRONT, 0.02, 0.004)
                    k.plate("wood_dark", [(0.22, 0, -0.13), (0.42, 0, -0.1), (0.42, 0, 0.1), (0.22, 0, 0.12)], FRONT, 0.045, 0.015)
                else:
                    k.wplate("wood", -0.02, 0.02, -0.28, 0.14, 0.035, 0.008)
                    k.wplate("metal_iron", -0.11, 0.09, 0.08, 0.17, 0.06, 0.015)
    with k.at((1.75, -0.6, T + 0.1)):
        rope(k, (0, 0.6, 0.15), (0, 0, -0.02), 0.014, 0.05, 3, 4)
        lantern(k, 1.0)
    k.tally("bench")

    # gear: oars, ring, net, floats, barrel
    with k.wall((-w + 0.25, y0), (-w + 0.25, y1)):
        for i, x in enumerate((3.55, 3.85, 4.15)):
            oar(k, (x + 0.05, 0.02, 0.12 + 0.06), (x - 0.12 + i * 0.08, 0.11, 2.62 + i * 0.05), tip=("paint_teal", "paint_coral", "cloth_mustard")[i])
    life_ring(k, (-w - 0.02, y0 - 0.24, 1.72), rot=(math.pi / 2, 0, 0))
    with k.wall((-w - 0.22, y1), (-w - 0.22, y0)):
        zn, x0, x1 = 2.42, 3.05, 4.45
        k.beam("wood", (x0 - 0.12, 0.06, zn), (x1 + 0.12, 0.06, zn + 0.02), 0.07, ends=0.015)
        f = lambda u, v: Vector((lerp(x0, x1, u) + (u - 0.5) * 0.25 * v, -0.05 - 0.1 * math.sin(u * 9 + 1) * v, zn - v * (1.25 + 0.16 * math.sin(u * 6.5))))
        for i in range(8):
            k.tube("rope", [f(i / 7, v / 4) for v in range(5)], 0.012, 3, sway=lambda t: t * 0.5)
        for j in range(1, 6):
            k.tube("rope", [f(u / 7, j / 5) for u in range(8)], 0.012, 3, sway=lambda t, j=j: j / 5 * 0.5)
        for u, m in ((0.02, "cloth_coral"), (0.45, "cloth_mustard"), (0.98, "cloth_coral")):
            buoy(k, f(u, 1.0) + Z * 0.02, 0.12, m)
    barrel(k, 0.31, 0.82, (w + 0.55, y0 + 0.35, 0))
    with k.at((w + 0.55, y0 + 0.35, 0.8)):
        coil(k, (0, 0, 0), 0.19, 0.03, 3)
    crate(k, (0.7, 0.55, 0.42), (-w + 0.75, y1 - 0.75, 0.04), (0, 0, 0.12))
    with k.at((-w + 0.75, y1 - 0.75, 0.04), (0, 0, 0.12)):
        k.poly("cloth_indigo", [(-0.36, -0.29, 0.44), (0.36, -0.29, 0.43), (0.36, 0.29, 0.44), (-0.36, 0.29, 0.45), (0.05, 0, 0.55)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], X)
    k.tally("gear")

    # behind the house: what is too good to throw away
    with k.wall((w, y1 + 0.02), (-w, y1 + 0.02)):
        for a, b, z in ((4.02, 5.10, 2.42), (5.14, 4.10, 2.30)):
            oar(k, (a, -0.13 if a < 5 else -0.20, 0.78), (b, -0.17 if a < 5 else -0.13, z), tip="paint_teal" if a < 5 else "paint_coral")
        for x, z in ((4.36, 1.20), (4.84, 1.20), (1.02, 1.885), (1.52, 1.86)):
            k.beam("wood_dark", (x, 0.02, z), (x, -0.26, z + 0.03), 0.055, ends=0.01)
        coil(k, (1.02, -0.12, 1.74), 0.25, 0.034, 3, (math.pi / 2, 0, 0))
        k.tube("rope", [(1.52, -0.18, 1.90), (1.54, -0.18, 1.55), (1.50, -0.18, 1.22)], 0.016, 4)
        for z, m in ((1.66, "cloth_mustard"), (1.32, "cloth_coral")):
            buoy(k, (1.52, -0.19, z + 0.1), 0.115, m)
        for i, (x, L, t) in enumerate(((1.45, 2.3, "wood"), (1.35, 2.1, "plank"), (1.62, 1.7, "wood"), (1.30, 1.9, "plank"))):  # boards for the next boat
            k.box(t, (L, 0.24, 0.055), (x, -0.36 + 0.02 * (i % 2), 0.09 + 0.062 * i), (0, 0, rr(-0.05, 0.05)), 0.012, jit=0.006)
        for x in (0.75, 2.1):
            k.box("wood_dark", (0.12, 0.34, 0.12), (x, -0.35, 0.01), bev=0.015, skip=("-z",))
    k.tally("back")
    k.wobble(0.12, 0.3, 10)
    done("boathouse", GROUP, k, ao_dist=1.6)


# ------------------------------------------------------------------ watermill
def watermill():
    k, wheel, door = Kit(), Kit(), Kit()
    W, D, F, S, T = 5.8, 4.8, 0.36, 1.62, 3.05       # S: top of the stone storey
    w, d = W / 2, D / 2
    dx, hx = 0.85, 3.95                              # door and hatch along the front wall
    G = Gable(6.9, d, 0.62, 6.15, T + 0.1, flare=0.5, sag=0.2, prow=0.12, wob=0.05, seed=31, brow=(0, hx - w, 0.85, 1.05))
    edge = lambda x, y, t=0.34: G.under(x, y, t)
    c = ((-w, -d), (w, -d), (w, d), (-w, d))

    # stone storey
    holes = {0: [(dx - 0.17, dx + 1.12, -1, F + 2.4), (2.35, 3.15, 0.75, 1.62)], 1: [], 2: [(2.3, 3.4, 0.62, 1.62)], 3: []}
    for i in range(4):
        a, b = c[i], c[(i + 1) % 4]
        L = W if i % 2 == 0 else D
        with k.wall(a, b):
            stones(k, "stone", 0.2, L - 0.2, 0, S, d=0.12, w=0.68, rows=3, bev=0.07, sides=False, ragged=0, jit=0.03, holes=holes[i])
            for x0, x1, z0 in (((0, dx - 0.06, -0.5), (dx + 1.01, L, -0.5)) if i == 0 else ((0, L, -0.5),)):
                k.grid("stone_dark", lambda u, v: (lerp(x0, x1, u), 0.02, lerp(z0, S, v)), 1, 1)
    for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        z = -0.3
        for i in range(2):
            h = (S + 0.3) / 2
            along = 0.66 if (i + (sx * sy > 0)) % 2 else 0.44
            k.box("stone", (along, 1.1 - along, h), (sx * (w + 0.14 - along / 2), sy * (d + 0.14 - (1.1 - along) / 2), z + h / 2), bev=0.065, jit=0.03, skip=("-z",), grain=X)
            z += h - 0.004
    k.tally("masonry")

    # timber storey
    for i in range(4):
        a, b = c[i], c[(i + 1) % 4]
        L = W if i % 2 == 0 else D
        top = {0: lambda x: edge(x - w, -d), 1: lambda x: edge(w, x - d), 2: lambda x: edge(w - x, d), 3: lambda x: edge(-w, d - x)}[i]
        with k.wall(a, b):
            xs = [0, 0.6, 1.2, 1.9, 2.6, 3.0, 3.4, hx, 4.5, 4.9, L] if i == 0 else [j * L / 8 for j in range(9)]
            if i == 0:
                k.panel("plaster", [0, 0.4, dx - 0.06, dx + 0.48, dx + 1.01] + xs[4:], S - 0.1, top, 4, (dx - 0.06, dx + 1.01, F + 2.0), seed=31)
                k.wbeam("wood_dark", (-0.1, S + 0.08), (dx - 0.16, S + 0.08), 0.26, 0.17, 1)
                k.wbeam("wood_dark", (dx + 1.12, S + 0.08), (L + 0.1, S + 0.08), 0.26, 0.17, 2)
                k.wbeam("wood_dark", (dx + 1.22, S + 0.2), (dx + 1.22, 2.8), 0.2, 0.085, 1, caps=False)
                for x, s in ((hx - 0.8, -1), (hx + 0.8, 1)):
                    k.wbeam("wood_dark", (x, S + 0.2), (x, 3.25), 0.19, 0.085, 1, caps=False)
                    k.wbeam("wood_dark", (x + s * 0.12, S + 0.25), (x + s * 0.82 if s > 0 else x - 0.6, 2.8), 0.16, 0.065, 2, caps=False)
            else:
                k.panel("plaster", xs, S - 0.1, top, 6 if i % 2 else 3, seed=31 + i)
                k.wbeam("wood_dark", (-0.1, S + 0.08), (L + 0.1, S + 0.08), 0.26, 0.17, 2)
                if i % 2:
                    k.wbeam("wood_dark", (0, T - 0.02), (L, T - 0.02), 0.25, 0.11, 3)
                    k.wbeam("wood_dark", (1.4, 4.5), (L - 1.4, 4.5), 0.2, 0.09)
                    k.wbeam("wood_dark", (L / 2, 4.6), (L / 2, 5.6), 0.18, 0.08, 1, caps=False)
                    for q, s in ((0, 1), (L, -1)):
                        k.wbeam("wood_dark", (q + s * 0.66, T + 0.1), (q + s * 1.62, 4.4), 0.17, 0.065, 2, bow=s * 0.08, caps=False)
                        k.wbeam("wood_dark", (q + s * 0.24, S + 0.24), (q + s * 0.95, T - 0.1), 0.18, 0.07, 2, bow=s * 0.06, caps=False)
                else:
                    for x in (0.95, 1.9, 3.8, 4.85):
                        k.wbeam("wood_dark", (x, S + 0.2), (x, T - 0.1), 0.19, 0.08, 1, caps=False)
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box("wood_dark", (0.28, 0.28, T - S), (sx * (w + 0.06 - 0.14), sy * (d + 0.06 - 0.14), (T + S) / 2 + 0.05), bev=0.03, skip=("-z", "+z"), jit=0.012, grain=Z)

    # openings
    with k.wall(c[0], c[1]):
        with k.at((dx, 0, F)):
            door_frame(k, arch=0.18, d=0.19, leaf=0.05)
        with k.at((2.75, -0.03, 0.83)):
            window(k, 0.55, 0.62, (2, 1), arch=0.08)
        with k.at((hx, 0, 2.2)):                                         # loading hatch
            for s in (-1, 1):
                k.wplate("wood", *sorted((s * 0.46, s * 0.62)), -0.05, 1.16, 0.15, 0.025)
            pts = [Vector((x, 0, 1.36 - 0.2 * (x / 0.56) ** 2)) for x in np.linspace(-0.68, 0.68, 7)]
            k.sweep("wood", pts, [(0.08, 0), (0.08, 0.14), (0.055, 0.17), (-0.055, 0.17), (-0.08, 0.14), (-0.08, 0)], FRONT, open_back=True)
            k.box("wood", (1.44, 0.3, 0.09), (0, -0.12, -0.08), bev=0.025, skip=("+y",))
            for i in range(4):
                a, b = -0.46 + 0.23 * i, -0.23 + 0.23 * i
                k.plate("paint_teal", [(a, 0, 0), (b, 0, 0), (b, 0, 1.3 - 0.2 * (b / 0.5) ** 2), (a, 0, 1.3 - 0.2 * (a / 0.5) ** 2)], FRONT, 0.06, 0.02, grain=Z)
            for z in (0.25, 0.85):
                k.wplate("metal_iron", -0.44, 0.1, z - 0.035, z + 0.035, 0.085, 0.012)
        with k.at((dx + 1.24, -0.06, 2.42)):
            wall_lantern(k, 0.85)
    with k.wall(c[2], c[3]):
        with k.at((2.85, 0, S + 0.42)):
            window(k, 0.9, 0.82, (2, 2), shutters="paint_teal", arch=0.07)
        with k.at((2.85, -0.03, 0.72)):
            window(k, 0.85, 0.75, (2, 2), arch=0.08)
    with k.wall(c[3], c[0]):
        with k.at((D / 2, 0, S + 0.36)):
            window(k, 0.95, 0.86, (2, 2), shutters="paint_teal", arch=0.07, box="wood", blooms=("petal_white", "petal_pink"), many=0.92)
        with k.at((D / 2, 0, 3.4)):
            window(k, 0.6, 0.7, (2, 1), arch=0.12)
    with k.wall(c[1], c[2]):
        with k.at((D / 2, 0, 3.5)):
            window(k, 0.6, 0.66, (2, 1), arch=0.12)
    k.tally("timber")

    # hoist
    hy = -d - 1.15
    k.beam("wood_dark", (hx - w, -d + 0.2, 3.86), (hx - w, hy - 0.15, 3.9), 0.17, 0.2, ends=0.03)
    k.lathe("wood", [(0, -0.06), (0.15, -0.06), (0.1, 0), (0.15, 0.06), (0, 0.06)], 10, (hx - w, hy, 3.66), (0, math.pi / 2, 0), edge=[0, 0.8, 0.8, 0])
    for s in (-1, 1):
        k.box("metal_iron", (0.025, 0.07, 0.3), (hx - w + s * 0.08, hy, 3.72), bev=0.0)
    k.tube("rope", [(hx - w, hy - 0.13, 3.66), (hx - w, hy - 0.13, 2.78)], 0.02, 5)
    k.tube("rope", [(hx - w, hy + 0.13, 3.66), (hx - w, -d - 0.05, 2.5)], 0.018, 5)
    sack(k, (hx - w, hy - 0.13, 2.28), 1.0)
    k.tally("hoist")

    thatch_roof(k, G, curls=0.9)
    with k.at((-1.55, 0.75, 0)):
        chimney(k, 0.72, 0.7, 4.6, 7.05, course=0.46, pots=1, lean=(-0.012, 0.01))
    k.tally("roof")

    # wheel bearings: a stone eye in the wall, a trestle on the bank and one in the river. The wheel stands out over the stream,
    # low enough for its paddles to dip into it: the water lies 1.15 below the floor of the yard, its bed 2.5
    ax = Vector((5.32, 0.0, 1.17))
    with k.wall(c[1], c[2]):
        with k.at((D / 2, -0.12, ax.z)):
            ring = [Vector((math.cos(TAU * i / 9) * 0.36, 0, math.sin(TAU * i / 9) * 0.36)) for i in range(9)]
            k.sweep("stone", ring, rect(0.24, 0.2, 0.05), FRONT, closed=True)
            k.poly("stone_dark", [Vector((math.cos(TAU * i / 9) * 0.3, -0.02, math.sin(TAU * i / 9) * 0.3)) for i in range(9)], [tuple(range(9))], X)
    for tx, foot, bed, spread in ((4.12, -2.0, -1.25, 1.05), (6.40, -2.9, -2.35, 1.35)):
        for s in (-1, 1):
            k.beam("wood_dark", (tx, s * spread, foot), (tx, s * 0.16, ax.z - 0.02), 0.22, 0.24, up=X, n=3, wob=0.012, ends=0.02)
            k.box("stone", (0.66, 0.60, 0.62), (tx + 0.03 * s, s * (spread - 0.10), bed), (0, 0, rr(-0.2, 0.2)), 0.09, jit=0.04, skip=("-z",))
        half = lerp(0.16, spread, (ax.z + 0.62) / (ax.z - foot))
        k.beam("wood_dark", (tx, -half - 0.22, -0.62), (tx, half + 0.22, -0.62), 0.16, 0.18, ends=0.03)
        k.box("wood_dark", (0.3, 0.62, 0.26), (tx, 0, ax.z - 0.2), bev=0.04)
        for s in (-1, 1):
            k.box("wood_dark", (0.3, 0.17, 0.34), (tx, s * 0.25, ax.z + 0.05), bev=0.035)
    k.tally("trestle")

    # the wheel
    R, hw = 2.75, 0.50
    n = 18
    for s in (-1, 1):
        x = s * hw
        for r0, h in ((R - 0.3, 0.3), ):
            pts = [Vector((x, math.cos(TAU * i / 27) * r0, math.sin(TAU * i / 27) * r0)) for i in range(27)]
            wheel.sweep("wood_dark", pts, [(-0.055, -h / 2), (0.055, -h / 2), (0.055, h / 2 - 0.03), (0.03, h / 2), (-0.03, h / 2), (-0.055, h / 2 - 0.03)], [p - X * x for p in pts], closed=True, chamfers=False)
        for i in range(8):
            a = TAU * (i + 0.5) / 8
            q = Vector((0, math.cos(a), math.sin(a)))
            wheel.beam("wood", X * x + q * 0.2, X * x + q * (R - 0.34), 0.13, 0.17, up=X, caps=False)
            wheel.lathe("metal_iron", [(0.05, 0), (0.035, 0.03), (0, 0.035)], 5, X * (x + s * 0.055) + q * (R - 0.3), (0, s * math.pi / 2, 0))
    for i in range(n):
        a = TAU * i / n
        q, t = Vector((0, math.cos(a), math.sin(a))), Vector((0, -math.sin(a), math.cos(a)))
        e = (q * 0.94 + t * 0.34).normalized()                                # paddles lean into the stream
        nrm = e.cross(X)
        c0 = q * (R - 0.58)
        lo, hi, th = c0, c0 + e * 0.64, 0.035
        cs = [X * sx * (hw - 0.05) + p + nrm * sy * th for p in (lo, hi) for sy in (-1, 1) for sx in (-1, 1)]
        wheel.hexa("plank", cs, 0.018, (), X, flat=("-x", "+x"))
    wheel.lathe("wood_dark", [(0.0, -hw - 0.1), (0.2, -hw - 0.1), (0.31, -hw - 0.06), (0.31, hw + 0.06), (0.2, hw + 0.1), (0.0, hw + 0.1)], 12, rot=(0, math.pi / 2, 0), edge=[0, 0.8, 0, 0.8, 0], grain=Z)
    for x in (-hw - 0.02, hw + 0.02, 0):
        wheel.lathe("metal_iron", [(0.3, -0.045), (0.335, -0.04), (0.335, 0.04), (0.3, 0.045)], 12, (x, 0, 0), (0, math.pi / 2, 0), edge=[0.3, 0, 0.3])
    wheel.lathe("wood_dark", [(0.13, w - 0.05 - ax.x), (0.13, 1.30), (0, 1.30)], 9, rot=(0, math.pi / 2, 0), grain=Z)
    for x in (-1.42, -0.98, 0.90):
        wheel.lathe("metal_iron", [(0.145, x - 0.045), (0.155, x - 0.035), (0.155, x + 0.035), (0.145, x + 0.045)], 9, rot=(0, math.pi / 2, 0))

    # yard
    room(k, -w + 0.22, w - 0.22, -d + 0.22, d - 0.22, F, 2.75, (dx - w, dx - w + 0.95, F + 2.0), rug="cloth_indigo")
    step(k, 1.3, 0.42, F - 0.01, (dx - w + 0.475, -d - 0.05), n=2, rise=0.18)
    millstone(k, 0.56, 0.2, (0.92, -d - 0.5, 0.54), (-1.25, 0, 0.15))
    for x, y, s, m, r in ((1.85, -d - 0.5, 1.05, "cloth_cream", 0.3), (2.4, -d - 0.42, 0.95, "cloth_cream", 1.7), (2.15, -d - 0.88, 0.85, "cloth_mustard", 2.9)):
        sack(k, (x, y, 0), s, m, r)
    pot(k, (-w + 0.3, -d - 0.45, 0), 0.2)
    ivy(k, [(-w + 0.25, -d - 0.16, 0.0), (-w + 0.2, -d - 0.17, 0.9), (-w + 0.32, -d - 0.15, 1.7), (-w + 0.22, -d - 0.1, 2.5)], 34, 0.26)
    k.tally("yard")
    door = Kit()
    hinge = Vector((dx - w + 0.005, -d + 0.05, F))
    with door.at(hinge):
        door_leaf(door, 0.94, 1.985, "paint_teal", 0.18)
    k.wobble(0.13, 0.3, 12, keep=lambda p: min(smooth(0.9, 2.8, math.hypot(p.x - hinge.x - 0.5, p.y - hinge.y, (p.z - 1.3) * 0.7)), smooth(0.3, 2.2, w + 0.5 - p.x)))
    rot = Kit()
    with rot.at(ax):
        for m, b in wheel.bag.items():
            rot.bag[m] = dict(b, v=[p + ax for p in b["v"]])
    done("watermill", GROUP, k, {"wheel": (rot, ax), "door": (door, hinge)}, ao_dist=1.6)


# ------------------------------------------------------------------ windmill
def on_tower(k, rad, a, z, out=0.0):
    """Frame on a tapering round wall, leaning with it. a in radians."""
    lean = math.atan((rad(z + 0.1) - rad(z - 0.1)) / 0.2)
    return k.at(pol(rad(z) + out, a, z), (lean, 0, a + math.pi / 2))


def blade(k, R, seed):
    """One lattice sail along +Z, cloth side +X, front -Y. It leans about 13 degrees at the root and 6 at the tip."""
    ang = lambda z: math.radians(lerp(13, 6, clamp(z / R)))
    P = lambda x, z, y=0.0: Vector((x * math.cos(ang(z)), -x * math.sin(ang(z)) + y, z))
    k.beam("wood_dark", (0, 0, 0.1), (0, 0, R), 0.27, 0.24, up=Y, n=3, wob=0.012, taper=0.55, ends=0.03)
    z0, z1, w = 1.45, R - 0.16, 1.45
    for i in range(8):
        z = lerp(z0, z1, i / 7) + rr(-0.03, 0.03)
        k.bar("wood", [P(-0.36, z, -0.02), P(w + 0.08 + rr(-0.03, 0.05), z + rr(-0.03, 0.03), -0.02)], 0.1, 0.075, Y)
    for x in (0.74, w):
        k.bar("wood", [P(x, lerp(z0 - 0.1, z1 + 0.1, i / 3), -0.075) for i in range(4)], 0.085, 0.06, Y)
    k.bar("plank", [P(-0.24, lerp(z0, z1, i / 3), -0.075) for i in range(4)], 0.24, 0.04, Y)
    # cloth behind the lattice, puffing out between the bars and reefed at the root
    c0, c1 = z0 + 0.3, z1 - 0.1
    puff = lambda u, v: 0.13 + 0.07 * math.sin(math.pi * clamp(u)) * (0.4 + 0.6 * abs(math.sin(v * math.pi * 4))) + 0.012 * math.sin(u * 9 + seed)
    f = lambda y: (lambda u, v: P(lerp(0.06, w + 0.03, u), lerp(c0 - 0.12 * math.sin(math.pi * u), c1, v), puff(u, v) + y))
    sway = lambda u, v: 0.3 * math.sin(math.pi * u) * math.sin(math.pi * v)
    k.grid("cloth_cream", f(0.0), 4, 8, Z, sway=sway)
    k.grid("cloth_cream", f(0.03), 4, 8, Z, flip=True, sway=sway)
    k.tube("cloth_cream", [P(lerp(0.08, w, i / 4), c0 - 0.03 - 0.12 * math.sin(math.pi * i / 4), 0.05) for i in range(5)], [0.06, 0.09, 0.1, 0.09, 0.06], 6, up=Y)
    if seed % 2 == 0:
        g, u0, v0 = f(-0.014), 0.1 if seed else 0.42, 0.36 if seed else 0.62
        k.grid("cloth_mustard" if seed else "cloth_coral", lambda u, v: g(u0 + u * 0.4 + v * 0.06, v0 + v * 0.14 + u * 0.01), 2, 2, X)


def windmill():
    k, sails, lever = Kit(), Kit(), Kit()
    F, H, zd, Rd = 0.3, 11.0, 4.0, 3.9
    rad = lambda z: 2.0 + (1 - clamp(z / H)) ** 1.35             # 3 m at the ground, 2 m at the top
    da, hw = -math.pi / 2, 0.66 / 3.0
    # tower
    round_stones(k, "stone", rad, 0, 2.62, 0.66, 1.22, 0.10, 0.08, a0=da + hw, a1=da + TAU - hw, back=None, jit=0.03)
    round_stones(k, "stone", rad, 2.62, 10.75, 0.72, 1.22, 0.09, 0.08, grow=0.82, back=None, jit=0.03)
    k.lathe("stone_dark", [(rad(0) - 0.05, -0.6), (rad(0) - 0.05, 0), (rad(2.6) - 0.05, 2.6)], 20, a0=da + hw, a1=da + TAU - hw)
    k.lathe("stone_dark", [(rad(z) - 0.05, z) for z in (2.55, 4.5, 6.5, 8.6, 10.8)], 20)
    k.tally("stones")
    with k.spoke(3.0, da, 0):
        k.box("stone", (1.8, 0.44, 0.56), (0, 0.1, 2.56), bev=0.07, jit=0.03, skip=("+y",), grain=X)
        with k.at((-0.475, 0, F)):
            door_frame(k, arch=0.18, d=0.17, back=0.3, leaf=0.07)
            with k.at((0.005, 0.07, 0)):
                door_leaf(k, 0.94, 1.985, "paint_teal", 0.18)
        k.grid("stone_dark", lambda u, v: (lerp(-0.7, 0.7, u), 0.2, lerp(-0.4, 2.6, v)), 1, 1)
        for s in (-1, 1):
            with k.at((s * 1.02, -0.16, F + 1.9)):
                if s > 0:
                    wall_lantern(k, 0.9)
    step(k, 1.5, 0.45, F - 0.01, (0, -3.02), n=2, rise=0.15)
    deg = math.radians
    for a, z, w, h, sh, box in ((-158, 1.35, 0.72, 0.85, "paint_coral", None), (-28, 1.35, 0.72, 0.85, "paint_coral", "wood"), (-122, 6.7, 0.66, 0.9, None, None), (-52, 8.4, 0.6, 0.8, None, None),
                                (25, 6.4, 0.66, 0.9, "paint_coral", None), (130, 7.6, 0.66, 0.9, None, None), (80, 1.5, 0.72, 0.85, None, None)):
        with on_tower(k, rad, deg(a), z, 0.09):
            window(k, w, h, (2, 2), arch=0.14, shutters=sh, box=box, blooms=("petal_white", "petal_pink"), back=0.2)
    with on_tower(k, rad, deg(-38), zd, 0.1):                             # door to the gallery
        with k.at((-0.42, 0, 0.02)):
            door_frame(k, 0.84, 1.9, arch=0.18, d=0.13, back=0.2, leaf=-0.03)
            with k.at((0.005, -0.03, 0)):
                door_leaf(k, 0.83, 1.885, "paint_teal", 0.18, port=False)
    k.tally("openings")

    # gallery
    ri, n = rad(zd) - 0.1, 26
    for i in range(n):
        a, b = TAU * i / n + 0.004, TAU * (i + 1) / n - 0.004
        e = Rd + rr(-0.03, 0.05)
        z = zd + rr(-0.006, 0.006)
        k.hexa("plank", [pol(ri, b, z - 0.1), pol(ri, a, z - 0.1), pol(e, b, z - 0.1), pol(e, a, z - 0.1), pol(ri, b, z), pol(ri, a, z), pol(e, b, z), pol(e, a, z)], 0.018, ("-y",), pol(1, a))
    m = 13
    for i in range(m):
        a = TAU * (i + 0.5) / m
        k.beam("wood_dark", pol(ri, a, zd - 0.2), pol(Rd + 0.1, a, zd - 0.2), 0.2, 0.2)
        k.beam("wood_dark", pol(rad(2.75) - 0.02, a, 2.75), pol(Rd - 0.35, a, zd - 0.26), 0.2, 0.2, up=Z, n=2, bow=-0.12, caps=False)
    for r, z, w, h in ((Rd - 0.42, zd - 0.36, 0.16, 0.14), (rad(2.72) + 0.06, 2.72, 0.28, 0.2)):
        k.bar("wood_dark", [pol(r, TAU * i / 26, z) for i in range(26)], w, h, closed=True)
    rail(k, [pol(Rd - 0.12, TAU * i / 26, zd) for i in range(26)], 0.95, "wood", 0.12, 2, 0.13, closed=True)
    k.tally("gallery")

    # cap: shingled hood over a timber ring
    prof = [(0.0, 14.1), (0.34, 13.92), (0.9, 13.5), (1.5, 12.88), (1.98, 12.1), (2.3, 11.25), (2.55, 10.72)]
    pr, pz = zip(*prof)
    pv = [0.0]
    for p, q in zip(prof, prof[1:]):
        pv.append(pv[-1] + math.dist(p, q))
    V = pv[-1]
    R_ = lambda v: float(np.interp(v, pv, pr))

    def S(a, v, h=0.0):
        t = clamp(v, 0.06, V - 0.06)
        dr, dz = R_(t + 0.06) - R_(t - 0.06), float(np.interp(t + 0.06, pv, pz) - np.interp(t - 0.06, pv, pz))
        q = math.hypot(dr, dz)
        o = v - clamp(v, 0, V)
        r, z = R_(v) + o * dr / q - dz / q * h, float(np.interp(v, pv, pz)) + o * dz / q + dr / q * h
        return Vector((math.cos(a) * r, math.sin(a) * r * 1.06, z + 0.03 * math.sin(a * 3 + 1)))
    hub = Vector((0, -3.35, 12.4))
    house = lambda p: abs(p.x) < 0.56 and p.y < -1.0 and 11.6 < p.z < 13.2
    k.grid("wood_dark", lambda u, v: S(-u * TAU, V * v, -0.03), 24, 7, Z)
    k.grid("wood_dark", lambda u, v: S(-u * TAU, V, 0.0).lerp(pol(1.7, -u * TAU, 10.62), v), 24, 1, Z)
    round_tiles(k, "wood", S, V, R_, 0.7, 0.66, 0.05, top=0.25, skip=house, alt=("plank", 0.12), crown=0.055)
    k.bar("wood_dark", [pol(2.1, TAU * i / 24, 10.7) for i in range(24)], 0.34, 0.3, closed=True)
    k.lathe("wood_dark", [(0.36, 13.85), (0.3, 14.05), (0.16, 14.16), (0.12, 14.3), (0, 14.32)], 10, edge=[0.4, 0.4, 0, 0.6])
    with k.at((0, 0, 14.2)):
        curl(k, "wood", 1.15, 0.15, 0.15, n=12)
    # shaft housing with its own little roof
    D = Gable(2.1, 0.62, 0.2, 13.62, 12.92, flare=0.4, sag=0.02, prow=0.1, wob=0.01, seed=6)
    with k.at((0, -1.72, 0), (0, 0, math.pi / 2)):
        for side in (0, 1):
            roof_side(k, D, side, "wood", 0.5, 0.42, 0.055, rafters=0, deck=(2, 2), alt=("plank", 0.15))
            barge(k, D, side, -1, mat="paint_coral")
        ridge(k, D, "wood", r=0.12)
    for s in (-1, 1):
        k.grid("wood", lambda u, v: (s * 0.56, lerp(-0.9, -2.56, u), lerp(11.55, 12.95, v)), 1, 1, Y, flip=s > 0)
    with k.wall((-0.56, -2.56), (0.56, -2.56)):
        boards(k, "wood", 0, 1.12, 11.55, lambda x: D.under(0, x - 0.56, 0.08), 0.28, 0.05, alt=("plank", 0.3))
        with k.at((0.56, -0.05, 12.4)):
            k.lathe("wood_dark", [(0.36, 0), (0.36, 0.08), (0.24, 0.1), (0.24, 0.02)], 12, rot=(math.pi / 2, 0, 0), edge=[0, 0.8, 0])
    k.poly("wood_dark", [(-0.56, -2.56, 11.55), (0.56, -2.56, 11.55), (0.56, -1.6, 11.55), (-0.56, -1.6, 11.55)], [(3, 2, 1, 0)], X)
    # pennant at the back of the cap
    k.beam("wood_dark", (0, 1.9, 12.3), (0, 2.75, 13.7), 0.1, caps=True)
    f = lambda y: (lambda u, v: Vector((y + 0.1 * math.sin(u * 5) * u, 2.72 + u * 1.3, 13.62 - v * 0.5 * (1 - u * 0.75) - u * 0.18)))
    for y, flip in ((0.01, False), (-0.01, True)):
        k.grid("cloth_coral", f(y), 5, 2, Y, flip=not flip, sway=lambda u, v: u)
    k.tally("cap")

    # sails
    with sails.at(hub):
        for i in range(4):
            with sails.at(rot=(0, TAU * i / 4 + math.radians(28), 0)):
                blade(sails, 6.5, i)
        with sails.at(rot=(math.pi / 2, 0, 0)):                              # hub axis: local z looks to -Y
            sails.lathe("wood_dark", [(0.17, -0.95), (0.17, -0.3), (0.34, -0.26), (0.44, -0.18), (0.44, 0.2), (0.34, 0.27)], 12, edge=[0, 0, 0.7, 0, 0.7])
            sails.lathe("metal_iron", [(0.42, -0.17), (0.465, -0.15), (0.465, -0.05), (0.42, -0.03)], 12, edge=[0.5, 0, 0.5])
            sails.lathe("metal_iron", [(0.42, 0.06), (0.465, 0.08), (0.465, 0.17), (0.42, 0.19)], 12, edge=[0.5, 0, 0.5])
            sails.lathe("metal_brass", [(0.33, 0.25), (0.33, 0.3), (0.24, 0.42), (0.1, 0.5), (0, 0.52)], 12, edge=[0.8, 0, 0, 0])

    # brake lever between two cheeks
    foot = Vector((1.6, -3.4, 0.0))
    for s in (-1, 1):
        k.hexa("wood_dark", [foot + Vector((s * 0.15 + x, y, z)) for z, q in ((-0.25, 0.42), (0.34, 0.26)) for y in (-q, q) for x in (-0.055, 0.055)], 0.025, ("-z",), Y)
        k.lathe("metal_iron", [(0.07, 0), (0.05, 0.03), (0, 0.035)], 7, foot + Vector((s * 0.205, 0, 0.12)), (0, s * math.pi / 2, 0))
    k.box("stone", (0.66, 1.06, 0.3), foot + Z * -0.08, bev=0.05, jit=0.025, skip=("-z",))
    with lever.at(foot):
        lever.beam("wood", (0, 0, 0.0), (0, 0, 1.02), 0.12, 0.15, up=Y, n=3, wob=0.006, taper=0.8)
        lever.tube("paint_coral", [(0, 0, 0.98), (0, 0, 1.02), (0, 0, 1.24)], [0.04, 0.052, 0.046], 8, caps=False)
        lever.ball("metal_brass", 0.065, (0, 0, 1.25), sides=8, rings=5)
        lever.lathe("metal_brass", [(0.075, 0.96), (0.082, 0.97), (0.082, 1.03), (0.06, 1.05)], 8, edge=[0.5, 0, 0.5])
        lever.box("metal_iron", (0.13, 0.16, 0.06), (0, 0, 0.42), bev=0.01)

    # yard
    for a, r, s, m in ((-118, 3.62, 1.1, "cloth_cream"), (-126, 3.5, 1.0, "cloth_cream"), (-121, 4.05, 0.9, "cloth_mustard")):
        sack(k, pol(r, deg(a), 0), s, m, a)
    with k.spoke(3.42, deg(-141), 0.6):
        millstone(k, 0.62, 0.22, (0, 0, 0), (-1.3, 0, 0))
    barrel(k, 0.33, 0.85, pol(3.55, deg(-40), 0))
    pot(k, pol(3.6, deg(-74), 0), 0.2)
    for a, top in ((172, 3.4), (182, 2.4)):
        aa = deg(a)
        path = [pol(rad(z) + 0.1, aa + 0.05 * math.sin(z * 2.2 + a), z) for z in np.linspace(0, top, 6)]
        ivy(k, path, 28, 0.36, (0.2, 0.3), normal=pol(1, aa))
    for a, z, r in ((-100, 0.12, 0.3), (-66, 0.1, 0.24), (-12, 0.14, 0.36), (40, 0.12, 0.4), (120, 0.12, 0.42), (-170, 0.1, 0.3)):
        k.ball("moss", (r, r * 0.6, r * 0.5), pol(rad(0) + 0.05, deg(a), z - 0.05), (0, 0, deg(a) + math.pi / 2), 7, 3, wob=0.5)
    k.tally("yard")
    k.deform(lambda p: p + Vector((0.05 * math.sin(p.z * 0.45), 0.0, 0.0)) * smooth(0.5, 3.0, p.z) * (1 - smooth(9.5, 10.8, p.z)))
    done("windmill", GROUP, k, {"sails": (sails, hub), "brake_lever": (lever, foot)}, ao_dist=2.0, views=[(-32, 14), (60, 10)])


# ------------------------------------------------------------------ lighthouse
def lighthouse():
    k, lamp, ignite, crank = Kit(), Kit(), Kit(), None
    deg = math.radians
    H, F, Rd, wide = 20.0, 0.32, 4.0, 1.5                       # gallery height, door sill, gallery radius, stair width
    rad = lambda z: 2.5 + (1 - clamp(z / H)) ** 1.25             # 3.5 m at the ground, 2.5 m at the gallery
    a0, turn, N = deg(-90), deg(690), 104                        # stair: start angle, sweep (counter-clockwise from above), rises
    rise, da = H / N, turn / N
    a_end = a0 + turn - TAU                                      # 240 degrees: the stair meets the gallery here
    a_gap = a_end - deg(84)                                      # the gallery stops here to leave headroom over the stair
    arc = TAU - deg(84)

    # tower: plaster over stone, coral band, stone foot
    zs = [1.15, 2.6, 4.2, 5.8, 7.4, 8.9]
    ring = lambda zz, out=0.0: [(rad(z) + out, z) for z in zz]
    k.lathe("plaster", ring(zs), 28, wob=0.016)
    k.lathe("paint_coral", [(rad(8.9) - 0.02, 8.86)] + ring([8.9, 10.4, 11.9, 13.0], 0.045) + [(rad(13) - 0.02, 13.04)], 28, wob=0.016, edge=[0.8, 0, 0, 0, 0.8])
    k.lathe("plaster", ring([13.0, 14.6, 16.2, 17.8, 19.0, 19.75]), 28, wob=0.016)
    k.lathe("paint_coral", [(rad(18.5), 18.42)] + ring([18.5, 18.74], 0.06) + [(rad(18.8), 18.82)], 28, edge=[0.8, 0, 0.8])
    k.lathe("stone_dark", ring([-0.7, 0, 1.2], -0.02), 24)
    dw = 0.68 / 3.5
    ad = deg(-137)                                               # tower door, left of the stair foot
    round_stones(k, "stone", rad, 0, 1.3, 0.62, 1.15, 0.12, 0.085, a0=ad + dw, a1=ad + TAU - dw, back=None, jit=0.03)
    k.tally("tower")

    def skin(a, z):
        """Radius of the plaster at angle a: its rings wobble and are flat between their 28 corners."""
        rows = [q for q in zs + [13.0, 14.6, 16.2, 17.8, 19.0, 19.75]]
        z0 = max((q for q in rows if q <= z), default=rows[0])
        z1 = min((q for q in rows if q > z), default=rows[-1])
        i = math.floor((a % TAU) / TAU * 28)
        at = lambda c, q: pol(rad(q) * (1 + 0.016 * noise.noise(Vector((math.cos(c) * 1.7, math.sin(c) * 1.7, q * 1.3)))), c, 0)
        c0, c1 = TAU * i / 28, TAU * (i + 1) / 28
        f, g = ((a % TAU) - c0) / (c1 - c0), clamp((z - z0) / max(z1 - z0, 1e-6))
        return at(c0, z0).lerp(at(c1, z0), f).lerp(at(c0, z1).lerp(at(c1, z1), f), g).length

    # patches where the plaster has worn off
    for a, z, n in ((-62, 3.4, 5), (-118, 6.6, 4), (-20, 9.0, 0), (-95, 14.6, 5), (30, 3.0, 5), (150, 4.4, 5), (70, 15.4, 4), (-170, 8.0, 4), (-45, 16.4, 4)):
        if n:
            tilt = (rad(z + 0.1) - rad(z - 0.1)) / 0.2

            def wall(u, v, a=deg(a), z=z, tilt=tilt):
                b = math.asin(u / rad(z + v))
                return rad(z) - skin(a + b, z + v) * math.cos(b) + v * tilt
            with on_tower(k, rad, deg(a), z):
                bricks(k, 0, 0, n - 1, 0.42, 0.24, "stone", spread=(1, 2, 2, 1), wall=wall, bed="stone_dark")

    # windows sit half way between two turns of the stair
    climb = lambda a: (a % 360) / 690 * H                        # stair height above the start, first turn, a in degrees from the start
    for a, z, w, h, sh in ((2, 5.1, 0.72, 1.05, "paint_teal"), (38, 6.4, 0.66, 0.95, None), (12, 15.6, 0.66, 0.95, None), (-52, 13.95, 0.66, 0.95, None), (118, 8.6, 0.66, 0.95, None),
                           (200, 11.2, 0.66, 0.95, None), (268, 13.2, 0.66, 0.95, None), (180, 1.75, 0.72, 0.95, "paint_teal"), (75, 17.0, 0.6, 0.85, None)):
        with on_tower(k, rad, a0 + deg(a), z, 0.03):
            window(k, w, h, (2, 2), "stone", arch=0.17, shutters=sh, back=0.2, d=0.15)
    k.tally("windows")

    # ground door with a small tiled hood
    with k.spoke(3.5, ad, 0):
        with k.at((-0.475, 0, F)):
            door_frame(k, arch=0.18, d=0.17, back=0.32, leaf=0.06)
            with k.at((0.005, 0.06, 0)):
                door_leaf(k, 0.94, 1.985, "paint_teal", 0.18)
        k.grid("stone_dark", lambda u, v: (lerp(-0.75, 0.75, u), 0.22, lerp(-0.4, 1.4, v)), 1, 1)
        with k.at((1.0, -0.02, F + 1.75)):
            wall_lantern(k, 0.95)
        with k.at((0, -0.02, 0)):
            step(k, 1.45, 0.45, F - 0.01, (0, -0.05), n=2, rise=0.16)
        D = Gable(1.5, 0.86, 0.14, 3.5, 2.92, flare=0.4, sag=0.02, prow=0.08, wob=0.01, seed=3)
        with k.at((0, -0.12, 0), (0, 0, math.pi / 2)):
            for side in (0, 1):
                roof_side(k, D, side, "roof_teal", 0.5, 0.44, 0.055, rafters=0, deck=(2, 2))
                barge(k, D, side, -1)
            ridge(k, D, "roof_teal", r=0.12)
        for s in (-1, 1):
            k.beam("wood_dark", (s * 0.78, 0.1, 2.86), (s * 0.78, -0.8, 2.86), 0.13, 0.14)
            k.beam("wood_dark", (s * 0.78, 0.05, 2.2), (s * 0.78, -0.66, 2.8), 0.12, 0.12, up=(0, -1, 1), n=2, bow=-0.07, caps=False)
        k.beam("wood_dark", (-0.86, -0.72, 2.98), (0.86, -0.72, 2.98), 0.13, 0.15)
    k.tally("door")

    # spiral stair: step i has its nosing at a0 + i * da, height i * rise; the last rise is the edge of the gallery
    solid = 9                                                    # the first steps stand on the ground
    for i in range(1, N):
        z, t0, t1 = i * rise, a0 + i * da, a0 + (i + 1) * da + 0.004
        ri, ro = rad(z) - 0.12, rad(z) + wide
        zb = -0.4 if i <= solid else z - 0.44
        lip, c = 0.03 / ro, 0.035
        tw = rr(-0.012, 0.012)
        vs = [pol(ri, t0 - lip, z - c), pol(ro, t0 - lip, z - c), pol(ro - c, t0 - lip + c / ro, z), pol(ri, t0 - lip + c / ro, z),        # nose
              pol(ro - c, t1, z), pol(ri, t1, z), pol(ro + tw, t1, z - c), pol(ro + tw, t1, zb), pol(ro + tw, t0, zb), pol(ri, t0, zb), pol(ri, t1, zb)]
        fs = [(3, 2, 4, 5), (0, 1, 2, 3), (9, 8, 1, 0), (2, 1, 6, 4), (1, 8, 7, 6), (5, 4, 6, 7, 10)]
        ed = [0, 1, 0, 0.8, 0, 0]
        if i > solid:
            fs.append((9, 10, 7, 8))
            ed.append(0)
        k.poly("stone", vs, fs, pol(1, t0), edge=ed)
    k.tally("stair")
    # outer rail
    out = lambda z: rad(z) + wide - 0.09
    line = lambda a, h: pol(out((a - a0) / turn * H), a, max((a - a0) / turn * H, 0) + h)
    for i in range(4, N - 1, 4):
        a = a0 + (i + 0.45) * da
        k.beam("plank_white", line(a, -0.12), line(a, 0.95), 0.115, caps=False)
    seg = [a0 + da * (0.9 + (N - 0.9) * i / 60) for i in range(61)]
    k.sweep("wood", [line(a, 0.95) for a in seg], rect(0.13, 0.09, 0.02), Z)
    k.bar("plank_white", [line(a, 0.5) for a in seg], 0.05, 0.085)
    with k.at(line(a0 + da * 0.9, 0) * 1.0):                        # newel post with a curl at the foot of the stair
        k.box("plank_white", (0.2, 0.2, 1.24), (0, 0, 0.5), bev=0.03, skip=("-z",))
        with k.at((0, 0, 1.1), (0, 0, 0.5)):
            curl(k, "metal_brass", 0.5, 0.075, 0.08)
    k.tally("stair rail")

    # gallery
    n = 22
    for i in range(n):
        a, b = a_end + arc * i / n + 0.003, a_end + arc * (i + 1) / n - 0.003
        e = Rd + (rr(-0.01, 0.04) if 0 < i < n - 1 else 0)
        z = H
        k.hexa("plank", [pol(1.7, b, z - 0.16), pol(1.7, a, z - 0.16), pol(e, b, z - 0.16), pol(e, a, z - 0.16), pol(1.7, b, z), pol(1.7, a, z), pol(e, b, z), pol(e, a, z)], 0.02, ("-y",), pol(1, a))
    for z, o in ((H - 0.15, 1), (H - 0.156, -1)):                                                               # dark boards below the gaps
        k.poly("wood_dark", [pol(r, a_end + arc * i / 22, z) for r in (1.9, 2.75) for i in range(23)], [(i, i + 23, i + 24, i + 1)[::o] for i in range(22)], X)
    k.lathe("stone", [(2.42, H - 0.3), (2.6, H - 0.28), (2.6, H + 0.015), (1.85, H + 0.02)], 24, a0=a_gap, a1=a_end, edge=[0, 0.6, 0])      # kerb beside the opening
    for a, o in ((a_gap, 1), (a_end, -1)):
        k.poly("stone", [pol(r, a, z) for r, z in ((2.42, H - 0.3), (2.6, H - 0.28), (2.6, H + 0.015), (1.85, H + 0.02), (1.85, H - 0.3))], [(0, 1, 2, 3, 4)[::o]], Z)
    m = 12
    for i in range(m):
        a = a_end + deg(8) + (arc - deg(36)) * i / (m - 1)
        k.beam("wood_dark", pol(2.4, a, H - 0.27), pol(Rd - 0.02, a, H - 0.27), 0.2, 0.22)
        k.beam("wood_dark", pol(rad(18.9) - 0.02, a, 18.86), pol(Rd - 0.4, a, H - 0.29), 0.19, 0.2, up=Z, n=2, bow=-0.11, caps=False)
    pts = [pol(Rd - 0.1, a_end + arc * i / 22, H) for i in range(23)]
    for i in range(0, 23, 2):
        k.box("plank_white", (0.12, 0.12, 0.92), pts[i] + Z * 0.46, (0, 0, a_end + arc * i / 22), 0.02, ("+z",), grain=Z, flat=("-z",))
    k.sweep("wood", [p + Z * 0.95 for p in pts], rect(0.15, 0.09, 0.02), Z)
    k.bar("plank_white", [p + Z * 0.5 for p in pts], 0.05, 0.085)
    g0, g1 = pol(2.05, a_gap, H), pol(Rd - 0.1, a_gap, H)           # rail across the far edge of the stair opening
    for t in (0.03, 0.5):
        k.box("plank_white", (0.12, 0.12, 0.92), g0.lerp(g1, t) + Z * 0.46, (0, 0, a_gap), 0.02, ("-z", "+z"), grain=Z)
    k.beam("wood", g0 + Z * 0.95, g1 + Z * 0.95, 0.15, 0.09, c=0.02)
    k.bar("plank_white", [g0 + Z * 0.5, g1 + Z * 0.5], 0.05, 0.085)
    k.tally("gallery")

    # lantern room
    Rl, nl, z0, z1 = 1.82, 12, H + 0.95, H + 3.05
    ph = math.pi / nl
    k.lathe("plaster", [(Rl + 0.05, H - 0.1), (Rl + 0.02, z0 - 0.12)], nl, rot=(0, 0, ph))
    k.lathe("paint_coral", [(Rl, z0 - 0.14), (Rl + 0.12, z0 - 0.12), (Rl + 0.12, z0), (Rl - 0.15, z0 + 0.02), (Rl - 0.15, z0 - 0.06)], nl, rot=(0, 0, ph), edge=[0.2, 1, 0.5, 0])
    for i in range(nl):
        a, b = ph + TAU * i / nl, ph + TAU * (i + 1) / nl
        k.beam("metal_brass", pol(Rl, a, z0), pol(Rl, a, z1), 0.1, 0.1, up=pol(1, a), caps=False)
        k.poly("glass_clear", [pol(Rl - 0.01, a, z0), pol(Rl - 0.01, b, z0), pol(Rl - 0.01, b, z1), pol(Rl - 0.01, a, z1)], [(0, 1, 2, 3)], Z)
    for z in ((z0 + z1) / 2,):
        k.bar("metal_brass", [pol(Rl, ph + TAU * i / nl, z) for i in range(nl)], 0.06, 0.07, closed=True)
    k.lathe("paint_coral", [(Rl - 0.2, z1 + 0.2), (Rl - 0.2, z1 - 0.02), (Rl + 0.1, z1 - 0.02), (Rl + 0.13, z1 + 0.16), (Rl + 0.0, z1 + 0.2)], nl, rot=(0, 0, ph), edge=[0, 0, 0.6, 0.4])
    k.poly("plank", [pol(Rl, TAU * i / 16, H + 0.02) for i in range(16)], [tuple(range(16))], X)
    prof = [(0.0, H + 5.05), (0.3, H + 4.72), (0.95, H + 4.12), (1.6, H + 3.58), (2.12, H + 3.24), (2.42, H + 3.1)]
    pr, pz = zip(*prof)
    pv = [0.0]
    for p, q in zip(prof, prof[1:]):
        pv.append(pv[-1] + math.dist(p, q))
    V = pv[-1]
    R_ = lambda v: float(np.interp(v, pv, pr))

    def S(a, v, h=0.0):
        t = clamp(v, 0.06, V - 0.06)
        dr, dz = R_(t + 0.06) - R_(t - 0.06), float(np.interp(t + 0.06, pv, pz) - np.interp(t - 0.06, pv, pz))
        q, o = math.hypot(dr, dz), v - clamp(v, 0, V)
        return pol(R_(v) + o * dr / q - dz / q * h, a, float(np.interp(v, pv, pz)) + o * dz / q + dr / q * h)
    k.grid("wood_dark", lambda u, v: S(-u * TAU, V * v, -0.03), 20, 5, Z)
    k.grid("plank", lambda u, v: S(-u * TAU, V, -0.02).lerp(pol(Rl - 0.1, -u * TAU, z1 + 0.18), v), 20, 1, Z, flip=False)
    k.lathe("paint_coral", [(2.26, H + 3.115), (2.33, H + 3.02), (2.45, H + 3.02), (2.475, H + 3.07), (2.38, H + 3.125)], 20, edge=[0, 0.6, 0.6, 0])      # eaves ring
    k.lathe("plaster", [(Rl - 0.14, z0 - 0.03), (Rl - 0.14, H)], nl, rot=(0, 0, ph))
    k.poly("plank", [pol(Rl - 0.05, TAU * i / 16, z1 + 0.17) for i in range(16)], [tuple(range(16))[::-1]], X)
    round_tiles(k, "roof_red", S, V, R_, 0.62, 0.56, 0.05, top=0.2, crown=0.05)
    k.lathe("metal_brass", [(0.34, H + 4.66), (0.3, H + 4.86), (0.12, H + 5.0), (0.1, H + 5.16), (0.24, H + 5.28), (0.27, H + 5.42), (0.2, H + 5.56), (0.05, H + 5.64), (0.04, H + 5.75)], 12, edge=[0.5] + [0] * 7)
    with k.at((0, 0, H + 5.6), (0, 0, 0.6)):
        curl(k, "metal_brass", 1.05, 0.1, 0.09, n=13)
    k.lathe("stone", [(0.6, H), (0.55, H + 0.5), (0.42, H + 0.62), (0.42, H + 0.78), (0, H + 0.78)], 12, edge=[0, 0.3, 0.8, 0.8])
    k.tally("lantern room")

    # the lamp: brass cage round a faceted lens, two bull's-eyes
    lc = Vector((0, 0, H + 1.95))
    with lamp.at(lc):
        lamp.lathe("metal_brass", [(0.0, -1.18), (0.34, -1.18), (0.34, -1.08), (0.2, -1.02), (0.2, -0.94), (0.62, -0.86), (0.66, -0.78), (0.5, -0.74), (0.38, -0.75)], 14, edge=[0, 0.5, 0.5, 0, 0, 1, 0, 0])
        lamp.lathe("lamp_glow", [(0.16, -0.76), (0.2, 0), (0.16, 0.76)], 8)
        lens, belly = [], lambda z: 0.68 * math.sqrt(1 - (z / 1.02) ** 2)   # a round belly of soft ribs: few sides and deep teeth looked like torn glass
        for i in range(9):
            z0, z1 = -0.76 + 1.52 * i / 9, -0.76 + 1.52 * (i + 1) / 9
            lens += [(belly(z0), z0 + 0.006), ((belly(z0) + belly(z1)) / 2 + 0.016, (z0 + z1) / 2), (belly(z1), z1 - 0.006)]
        lamp.lathe("glass_warm", lens, 28)
        for z in (-0.55, 0.55):
            lamp.ring("metal_brass", 0.6, 0.035, (0, 0, z), n=28, sides=5)
        for i in range(4):
            a = TAU * i / 4 + TAU / 8
            lamp.bar("metal_brass", [pol(0.6, a, -0.8), pol(0.72, a, 0), pol(0.6, a, 0.8)], 0.06, 0.06, up=pol(1, a))
        for s in (-1, 1):
            with lamp.at((0, s * 0.62, 0), (-s * math.pi / 2, 0, 0)):
                lamp.lathe("metal_brass", [(0.4, -0.17), (0.42, 0.04), (0.36, 0.09), (0.33, 0.06)], 24, edge=[0, 0.8, 0.4])
                lamp.lathe("glass_warm", [(0.34, 0.05), (0.29, 0.10), (0.235, 0.145), (0.225, 0.14), (0.16, 0.185), (0.15, 0.18), (0.08, 0.208), (0.0, 0.215)], 24)
        lamp.lathe("metal_brass", [(0.38, 0.75), (0.5, 0.74), (0.62, 0.78), (0.58, 0.87), (0.2, 1.0), (0.1, 1.1), (0, 1.12)], 14, edge=[0, 0.4, 0.8, 0, 0, 0])

    # the hand wheel that lights it: brass, on the front of the lantern room
    ip = Vector((0, -2.32, H + 1.12))
    k.box("metal_brass", (0.42, 0.34, 0.5), (0, -1.98, H + 1.02), bev=0.05, skip=("+y",))
    k.lathe("metal_brass", [(0.19, 0), (0.17, 0.05), (0.09, 0.07)], 12, (0, -2.15, ip.z), (math.pi / 2, 0, 0), edge=[0.6, 0.3])
    k.lathe("metal_iron", [(0.12, H), (0.09, H + 0.05), (0.07, H + 0.8)], 8, (0, -2.0, 0))
    with ignite.at(ip):
        pts = [Vector((math.cos(TAU * i / 18) * 0.42, 0, math.sin(TAU * i / 18) * 0.42)) for i in range(18)]
        ignite.tube("metal_brass", pts, 0.042, 6, closed=True, up=Y)
        for i in range(6):
            a = TAU * i / 6 + 0.26
            q = Vector((math.cos(a), 0, math.sin(a)))
            ignite.tube("metal_brass", [q * 0.08, q * 0.41], [0.034, 0.026], 5, caps=False, up=Y)
            ignite.tube("wood", [q * 0.44, q * 0.47, q * 0.6, q * 0.62], [0.026, 0.036, 0.042, 0.026], 6, up=Y)
        ignite.lathe("metal_brass", [(0.0, -0.19), (0.05, -0.19), (0.05, -0.06), (0.13, -0.05), (0.14, 0.03), (0.09, 0.08), (0, 0.1)], 10, rot=(math.pi / 2, 0, 0), edge=[0, 0, 0, 0.6, 0.6, 0])

    # around the foot
    with k.spoke(3.95, deg(-168), 0):
        crate(k, (0.75, 0.55, 0.42), (0, 0, 0), (0, 0, 0.12))
        coil(k, (0, 0, 0.42), 0.2, 0.03)
    barrel(k, 0.32, 0.82, pol(4.05, deg(172), 0))
    with on_tower(k, rad, deg(-112), 1.72, 0.0):
        life_ring(k, (0, -0.07, 0.0), 0.3, 0.08, (math.pi / 2, 0, 0))
    for a, m in ((-108, "petal_white"), (-160.5, "petal_white")):
        pot(k, pol(4.0 if a > -120 else 4.1, deg(a), 0), 0.2, (m,), 5)
    for a, z, r in ((-150, 0.1, 0.24), (-122, 0.08, 0.26), (150, 0.12, 0.4), (95, 0.1, 0.3)):
        k.ball("moss", (r, r * 0.6, r * 0.5), pol(rad(0) + 0.1, deg(a), z - 0.05), (0, 0, deg(a) + math.pi / 2), 7, 3, wob=0.5)
    k.tally("foot")

    # collision
    cs, ct, cd, cr = Kit(), Kit(), Kit(), Kit()
    for i in range(1, N):                                          # real steps: on a smooth ramp the feet hung in the air above every tread
        z, t1 = i * rise, a0 + (i + 1) * da + 0.004
        ri, ro = rad(z) - 0.15, rad(z) + wide
        t0 = a0 + i * da - 0.03 / ro                               # up to the nose of the visible step
        vs = [pol(r, t, h) for h in (z - 0.44, z) for r, t in ((ri, t0), (ro, t0), (ro, t1), (ri, t1))]
        cs.poly("stone", vs, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], rnd=0.5, convex=True)
    ct.lathe("stone", [(rad(z) + (0.13 if z < 1.32 else 0.02), z) for z in (-0.7, 0.0, 1.3, 1.34, 2.5, 5, 7.5, 10, 12.5, 15, 17.5, H - 0.1)] + [(Rl + 0.05, H - 0.1), (Rl + 0.05, H + 3.1), (2.4, H + 3.15), (0, H + 5)], 20, rnd=0.5)
    with ct.spoke(3.5, ad, 0):
        col_box(ct, (1.5, 0.5, F + 0.2), (0, -0.2, F / 2 - 0.1))
        col_box(ct, (1.8, 0.95, F - 0.02), (0, -0.4, F / 2 - 0.17))
        col_box(ct, (1.36, 0.4, 2.3), (0, 0.02, F + 1.1))                  # frame and leaf of the door
    ct.lathe("stone", [(0.31, 0.0), (0.33, 0.4), (0.31, 0.82), (0.0, 0.82)], 9, pol(4.05, deg(172), 0), rnd=0.5)   # barrel and crate: somebody stood in the middle of them
    with ct.spoke(3.95, deg(-168), 0):
        col_box(ct, (0.75, 0.55, 0.42), (0, 0, 0.21), (0, 0, 0.12))
    col_box(ct, (0.44, 0.4, 0.85), (0, -2.0, H + 0.87))
    ta = [a_end + arc * i / 24 for i in range(25)]
    col_strip(cd, [pol(1.7, a, H) for a in ta], [pol(Rd, a, H) for a in ta], 0.2)
    ta = [a_gap + deg(84) * i / 8 for i in range(9)]
    col_strip(cd, [pol(1.7, a, H) for a in ta], [pol(2.5, a, H) for a in ta], 0.2)
    col_wall(cr, [pol(Rd - 0.08, a_end + arc * i / 24, H) for i in range(25)], 1.0)            # as high as one sees them: people do stand on them
    col_wall(cr, [pol(1.9, a_gap, H), pol(Rd - 0.08, a_gap, H)], 1.0)
    col_wall(cr, [line(a, -0.1) for a in [a0 + da + (turn - da) * i / 70 for i in range(71)]], 1.1)
    print(f"LIGHTHOUSE rise={rise:.4f} step_angle={math.degrees(da):.3f} start=({0:.2f},{-(rad(0) + wide / 2):.2f},0) end_angle={math.degrees(a_end):.1f} end_r={rad(H):.2f}-{rad(H) + wide:.2f} gap=({math.degrees(a_gap):.0f}..{math.degrees(a_end):.0f})")
    done("lighthouse", GROUP, k, {"lamp": (lamp, lc), "ignite": (ignite, ip), "col_stairs": (cs, Vector()), "col_tower": (ct, Vector()), "col_deck": (cd, Vector()), "col_rail": (cr, Vector())},
         ao_dist=2.0, views=[(-32, 10), (120, 24)])


# ------------------------------------------------------------------ market stalls
def market_stall_a():
    """Fixed stall: coral and cream awning, stepped crates of fruit."""
    k = Kit()
    w, y0, y1, zf, zb = 1.45, -0.62, 0.85, 2.32, 2.92
    for s in (-1, 1):
        k.beam("wood_dark", (s * w, y0, 0), (s * (w + 0.02), y0, zf - 0.13), 0.13, n=2, wob=0.012, ends=0.02)
        k.beam("wood_dark", (s * w, y1, 0), (s * (w - 0.02), y1, zb - 0.13), 0.13, n=2, wob=0.012, ends=0.02)
        k.beam("wood", (s * w, y1 + 0.12, zb - 0.15), (s * w, y0 - 0.62, zf - 0.39), 0.09, 0.1, ends=0.02)
        k.beam("wood", (s * w, y0 + 0.04, 1.75), (s * w, y0 - 0.45, zf - 0.28), 0.08, 0.08, up=X, caps=False)
        k.box("stone", (0.3, 0.3, 0.16), (s * w, y0, 0.05), bev=0.05, jit=0.02, skip=("-z",))
        k.box("stone", (0.3, 0.3, 0.16), (s * w, y1, 0.05), bev=0.05, jit=0.02, skip=("-z",))
    k.beam("wood", (-w - 0.12, y1, zb - 0.17), (w + 0.12, y1, zb - 0.17), 0.1, 0.11, ends=0.02)
    k.beam("wood", (-w - 0.2, y0 - 0.6, zf - 0.4), (w + 0.2, y0 - 0.6, zf - 0.4), 0.08, 0.09, ends=0.02)
    slope = lambda u, v: Vector((lerp(-w - 0.28, w + 0.28, u), lerp(y1 + 0.2, y0 - 0.72, v), lerp(zb + 0.05, zf - 0.28, v) - 0.07 * math.sin(math.pi * v) * (0.6 + 0.4 * math.sin(u * math.pi * 3) ** 2) + 0.03 * math.sin(u * 7)))
    awning(k, slope, 10, 5, "cloth_coral", "cloth_cream", 0.3, ends=(True, True))
    k.tally("awning")

    # counter: boarded front, plank top
    zt = 0.82
    with k.wall((-w, y0 - 0.02), (w, y0 - 0.02)):
        boards(k, "plank", 0.06, 2 * w - 0.06, 0.1, zt - 0.06, 0.36, 0.045, ragged=0.02, alt=("wood", 0.25))
        k.wbeam("wood_dark", (0, 0.62), (2 * w, 0.62), 0.09, 0.075, 1)
        with k.at((w, -0.06, 0.38)):
            curl(k, "paint_teal", 0.36, 0.06, 0.05, n=11, stem=0.1)
    for s in (-1, 1):
        a, b = ((s * w, y0), (s * w, y1)) if s > 0 else ((s * w, y1), (s * w, y0))
        with k.wall(a, b):
            boards(k, "plank", 0.06, y1 - y0 - 0.06, 0.1, zt - 0.06, 0.36, 0.035, ragged=0.02)
        with k.wall(b, a):
            k.grid("wood_dark", lambda u, v: (lerp(-0.03, y1 - y0 + 0.02, u), -0.012, lerp(0.1, zt - 0.08, v)), 1, 1)
        k.box("wood", (0.085, y1 - y0 - 0.1, 0.07), (s * w, (y0 + y1) / 2, zt - 0.065), bev=0.014)
    with k.wall((w, y0 + 0.02), (-w, y0 + 0.02)):
        k.grid("wood_dark", lambda u, v: (u * 2 * w, 0, lerp(0.1, zt - 0.03, v)), 1, 1)
    for i in range(3):
        k.box("plank", (2 * w + 0.22, 0.25, 0.065), (0, y0 - 0.02 + i * 0.255, zt), (0, 0, rr(-0.006, 0.006)), 0.018)
    k.box("plank", (2 * w, 0.55, 0.06), (0, 0.34, 1.12), bev=0.018)                     # raised shelf behind
    k.box("wood_dark", (2 * w - 0.1, 0.05, 0.3), (0, 0.1, 0.98), bev=0)
    k.tally("counter")

    # crates lean toward the customer
    size = (0.62, 0.46, 0.2)
    for i, what in enumerate(("fruit_red", "fruit_orange", cabbage, ("fruit_red", "petal_gold"))):
        at, rot = (-1.05 + i * 0.7, y0 + 0.16, zt + 0.1), (0.3, 0, rr(-0.04, 0.04))
        crate(k, size, at, rot, "wood", 1)
        heap(k, (0.58, 0.42), 0.17, what, 0.088 if what != cabbage else 0.125, 0.06, at, rot)
    for x, what, r in ((-0.95, carrot, 0.1), (0.95, "petal_pink", 0.075)):
        at, rot = (x, 0.36, 1.15), (0.2, 0, rr(-0.05, 0.05))
        crate(k, (0.7, 0.46, 0.2), at, rot, "wood", 1)
        heap(k, (0.66, 0.42), 0.17, what, r, 0.07, at, rot)
    # brass scale on the shelf
    with k.at((0, 0.34, 1.15)):
        k.lathe("metal_brass", [(0.14, 0), (0.12, 0.03), (0.03, 0.06), (0.025, 0.42), (0.05, 0.46), (0, 0.48)], 9, edge=[0.5, 0, 0, 0, 0])
        k.bar("metal_brass", [(-0.26, 0, 0.4), (0, 0, 0.44), (0.26, 0, 0.42)], 0.03, 0.03, Y)
        for s in (-1, 1):
            c = Vector((s * 0.25, 0, 0.41))
            for a in (0.4, 2.5, 4.6):
                k.bar("metal_brass", [c, c + pol(0.11, a, -0.22)], 0.01, 0.01, Y, caps=False)
            k.lathe("metal_brass", [(0, -0.26), (0.08, -0.25), (0.13, -0.21), (0.11, -0.21), (0, -0.235)], 9, c, edge=[0, 0, 0.6, 0])
    with k.at((-w - 0.02, y0 - 0.58, zf - 0.4)):
        lantern(k, 0.8)
    # on the ground
    with k.at((w + 0.42, y0 - 0.2, 0)):
        basket(k, 0.3, 0.3)
        for x, y, r in ((-0.13, 0.05, 0.18), (0.14, -0.05, 0.165)):
            with k.at((x, y, 0.32), (rr(-0.2, 0.2), rr(-0.2, 0.2), rr(0, 6))):
                pumpkin(k, r)
    with k.at((-w - 0.46, y0 + 0.05, 0), (0, 0, 0.25)):
        crate(k, (0.6, 0.46, 0.34), slats=2)
        heap(k, (0.56, 0.42), 0.3, cabbage, 0.12, 0.08)
    k.tally("goods")
    k.wobble(0.05, 0.5, 3)
    done("market_stall_a", GROUP, k, ao_dist=0.9)


def market_stall_b():
    """Barrow stall on two big wheels: gabled teal and cream canopy, vegetables, flowers."""
    k = Kit()
    w, d, zt, ze, zr = 1.25, 0.62, 0.86, 2.2, 2.72
    # chassis
    for s in (-1, 1):
        k.beam("wood_dark", (-w - 0.75, s * 0.42, zt - 0.13), (w + 0.1, s * 0.42, zt - 0.1), 0.1, 0.13, n=2, wob=0.008, ends=0.03)
        k.beam("wood", (w - 0.08, s * 0.45, 0), (w - 0.06, s * 0.45, zt - 0.1), 0.11, ends=0.015)
        for x in (-w, w):
            k.beam("wood_dark", (x * 0.97, s * d * 0.92, zt - 0.02), (x, s * d * 0.95, ze + 0.02), 0.1, n=2, wob=0.01)
    k.beam("wood", (-w - 0.62, -0.5, zt - 0.1), (-w - 0.62, 0.5, zt - 0.1), 0.075, ends=0.02)
    for s in (-1, 1):
        wagon_wheel(k, 0.52, (-0.55, s * (d + 0.14), 0.52), (0, 0, math.pi / 2), 8, "paint_coral", 0.09)
    k.tube("metal_iron", [(-0.55, -d - 0.1, 0.52), (-0.55, d + 0.1, 0.52)], 0.035, 6)
    k.box("wood_dark", (0.22, 0.9, 0.26), (-0.55, 0, 0.64), bev=0.02)
    # tray
    for i in range(5):
        a = lerp(-d, d, (i + 0.5) / 5)
        k.box("plank", (2 * w + 0.12, 2 * d / 5 - 0.012, 0.055), (0, a, zt - 0.02), bev=0.014)
    for s in (-1, 1):
        k.box("plank", (2 * w + 0.18, 0.05, 0.17), (0, s * (d + 0.03), zt + 0.05), bev=0.016)
        k.box("plank", (0.05, 2 * d + 0.04, 0.17), (s * (w + 0.07), 0, zt + 0.05), bev=0.016)
    for x in (-0.55, 0.22, 0.98):                                          # three breaths of wind on the front board
        relief(k, "paint_teal", [Vector((x + a, -d - 0.055, zt + 0.0 + b)) for a, b in breeze(0.05, 0.42, 1.25, n=10)], FRONT, 0.032, 0.014, 0.65)
    k.tally("barrow")
    # canopy: ridge along X, both edges scalloped
    for s in (-1, 1):
        k.beam("wood", (-w - 0.1, s * d * 0.95, ze), (w + 0.1, s * d * 0.95, ze), 0.08, 0.09, ends=0.02)
    for x in (-w, w):
        for s in (-1, 1):
            k.beam("wood", (x, 0, zr - 0.1), (x, s * (d + 0.42), ze - 0.3), 0.07, 0.08, up=X)
    k.beam("wood", (-w - 0.28, 0, zr - 0.07), (w + 0.28, 0, zr - 0.07), 0.085, 0.09, ends=0.02)
    for s in (-1, 1):
        f = lambda u, v: Vector((lerp(-w - 0.22, w + 0.22, u), s * lerp(0.0, d + 0.5, v), lerp(zr + 0.045, ze - 0.2, v) - 0.06 * math.sin(math.pi * v) - 0.03 * (1 - (2 * u - 1) ** 2)))
        awning(k, f, 9, 4, "cloth_teal", "cloth_cream", 0.27)
    for s in (-1, 1):
        with k.at((s * (w + 0.26), 0, zr - 0.02), (0, 0, 0), (s, 1, 1)):
            curl(k, "wood", 0.42, 0.07, 0.07, n=10)
    k.tally("canopy")
    # vegetables
    for i, (what, r, x, y, sx) in enumerate(((carrot, 0.1, -0.9, -0.3, 0.6), ("fruit_red", 0.085, -0.25, -0.3, 0.55), (cabbage, 0.125, 0.38, -0.3, 0.6), ("fruit_orange", 0.085, 0.95, -0.3, 0.45),
                                            ("petal_gold", 0.092, -0.7, 0.28, 0.8))):
        at, rot = (x, y, zt + 0.04 + (0.14 if y > 0 else 0)), (0.24 if y < 0 else 0.1, 0, rr(-0.04, 0.04))
        crate(k, (sx, 0.5, 0.2), at, rot, "wood", 1)
        heap(k, (sx - 0.04, 0.46), 0.17, what, r, 0.06, at, rot)
    for x, m in ((0.05, "petal_white"), (0.42, "petal_pink"), (0.8, "petal_gold")):          # flower pails at the back
        with k.at((x, 0.32, zt)):
            k.lathe("metal_iron", [(0.1, 0), (0.135, 0.26), (0.15, 0.27), (0.13, 0.27), (0, 0.22)], 9, edge=[0, 0.8, 0.5, 0])
            void = Kit()
            for i in range(6):
                void.leaf("leaf_prop", pol(0.07, i * 1.1, 0.24), pol(0.5, i * 1.1, 1.1), Z, rr(0.24, 0.36), 0.12)
            for i in range(5):
                a = i * 1.3 + x
                void.tube("leaf_prop", [pol(0.04, a, 0.22), pol(0.13, a, 0.45)], 0.01, 3, caps=False)
                void.bloom(m, pol(0.14, a, 0.47 + 0.06 * (i % 3)), pol(0.6, a, 1), 0.085)
            with own_dice(x, 0.32):
                many, spots = 11, []
                for i in range(many):                                             # a round bunch: the middle ones stand highest
                    a, q = i * 2.39996 + x, math.sqrt((i + 0.4) / many)
                    spots.append((pol(0.05 * q, a, 0.22), pol(0.165 * q, a, 0.51 - 0.12 * q * q + rr(-0.02, 0.02)), pol(1.0 * q, a, 1.05 - 0.45 * q) + FRONT * 0.25, 0.55, 0.0 if q < 0.6 else 0.08))
                flowers(k, spots, (m,), r=(0.040, 0.048), leaves=1.6, leaf=(0.16, 0.25), buds=0.15, petals=8 if m == "petal_gold" else 5, stem=0.005, rise=(1.0, 3.0), spread=0.04)
    with k.at((w + 0.02, -d - 0.4, ze - 0.24)):
        lantern(k, 0.75)
    with k.at((0.45, -d - 0.32, 0), (0, 0, 0.2)):
        basket(k, 0.27, 0.26, handle=True)
        heap(k, (0.36, 0.36), 0.24, "fruit_red", 0.072, 0.07)
    with k.at((1.05, -d - 0.3, 0.14), (0, 0, -0.2)):
        pumpkin(k, 0.23)
    with k.at((1.42, -d - 0.12, 0.1), (0.12, 0, 0.9)):
        pumpkin(k, 0.17, "petal_gold")
    sack(k, (-w - 0.25, -d + 0.1, 0), 0.95, "cloth_cream", 0.4)
    k.tally("goods")
    k.wobble(0.05, 0.5, 5)
    done("market_stall_b", GROUP, k, ao_dist=0.9)


# ------------------------------------------------------------------ well
def well():
    k, bucket, crank = Kit(), Kit(), Kit()
    R, h, zx = 1.02, 0.78, 1.2                                              # the axle is low and a step stands under the crank: the explorer is 1.5 m tall
    for i in range(12):                                                    # flagstones
        a, b = TAU * i / 12 + 0.01, TAU * (i + 1) / 12 - 0.01
        o = 1.62 + rr(-0.08, 0.1)
        k.plate("stone", [pol(R - 0.1, a, 0), pol(o, a, 0), pol(o + rr(0, 0.05), (a + b) / 2, 0), pol(o, b, 0), pol(R - 0.1, b, 0)], Z, 0.07 + rr(-0.015, 0.02), 0.03)
    round_stones(k, "stone", lambda z: R - 0.05 * z, 0.0, h - 0.12, 0.27, 0.5, 0.07, 0.05, jit=0.02)
    k.lathe("stone_dark", [(R + 0.04, h - 0.14), (R + 0.04, h - 0.035), (0.67, h - 0.035), (0.67, 0.18)], 16)      # core
    k.poly("cloth_indigo", [pol(0.7, TAU * i / 16, 0.2) for i in range(16)], [tuple(range(16))], X, rnd=0.2)
    for i in range(9):                                                      # coping
        a, b = TAU * i / 9 + 0.012, TAU * (i + 1) / 9 - 0.012
        z0, z1 = h - 0.14, h + rr(-0.012, 0.018)
        m = (a + b) / 2
        for p, q in ((a, m), (m, b)):
            k.hexa("stone", [pol(r, t, z) for z in (z0, z1) for r in (R + 0.1, 0.64) for t in (p, q)], 0.035, ("+x",) if p == a else ("-x",), pol(1, m + math.pi / 2))
    k.tally("stone")
    # posts and roof
    for s in (-1, 1):
        k.beam("wood_dark", (s * 0.98, 0, 0.02), (s * 0.98, 0, 2.5), 0.2, 0.24, n=2, wob=0.01, caps=False)
        for t in (-1, 1):
            k.beam("wood_dark", (s * 0.98, 0, 1.92), (s * 0.98, t * 0.72, 2.42), 0.12, 0.12, up=X, n=2, caps=False)
        k.beam("wood_dark", (s * 0.98, -0.98, 2.42), (s * 0.98, 0.98, 2.42), 0.16, 0.15, ends=0.03)
        k.box("wood", (0.3, 0.3, 0.2), (s * 0.98, 0, zx), bev=0.03)
        k.box("stone", (0.42, 0.44, 0.3), (s * 1.02, 0, 0.1), bev=0.06, jit=0.025, skip=("-z",))
        k.box("stone", (0.62, 0.74, 0.3), (1.49, s * 0.385, 0.07), (0, 0, s * 0.02), 0.045, ("-z",), jit=0.015)     # step: its top is at 0.22
    G = Gable(2.75, 0.98, 0.34, 3.42, 2.55, flare=0.5, sag=0.1, prow=0.14, wob=0.03, seed=4)
    gable_roof(k, G, "roof_teal", 0.56, 0.5, 0.06, rafters=0.7, curls=0.6, deck=(4, 4), alt=("clay", 0.03))
    for s in (-1, 1):
        with k.wall((s * 1.1, -s * 0.98), (s * 1.1, s * 0.98)):
            boards(k, "wood", 0.1, 1.86, 2.44, lambda x: G.under(s * 1.1, x - 0.98, 0.12), 0.3, 0.04, ragged=0.0)
        with k.wall((s * 1.04, s * 0.98), (s * 1.04, -s * 0.98)):
            boards(k, "wood_dark", 0.1, 1.86, 2.44, lambda x: G.under(s * 1.04, x - 0.98, 0.12), 0.62, 0.02, ragged=0.0)
    moss(k, lambda u, v, q: G.p(0, u, v, q), [(-0.95, G.V - 0.3, 0.2), (-0.7, G.V - 0.2, 0.13)])
    k.tally("roof")
    # windlass, crank
    axis = Vector((0, 0, zx))
    with crank.at(axis):
        crank.lathe("wood", [(0, -0.8), (0.07, -0.8), (0.07, -0.62), (0.14, -0.6), (0.14, 0.6), (0.07, 0.62), (0.07, 1.22), (0, 1.22)], 10, rot=(0, math.pi / 2, 0), edge=[0, 0, 0.8, 0, 0.8, 0, 0])
        for i in range(5):
            crank.ring("rope", 0.165, 0.042, (-0.15 + i * 0.075, 0, 0), (rr(-0.04, 0.04), math.pi / 2, 0), 9, 4)
        for x in (-0.55, 0.55):
            crank.lathe("metal_iron", [(0.14, -0.035), (0.158, -0.03), (0.158, 0.03), (0.14, 0.035)], 10, (x, 0, 0), (0, math.pi / 2, 0))
        crank.beam("metal_iron", (1.2, 0, 0.05), (1.2, 0, -0.21), 0.055, 0.08, up=Y, ends=0.015)
        crank.tube("metal_iron", [(1.2, 0, -0.17), (1.62, 0, -0.17)], 0.016, 6)
        crank.tube("wood", [(1.235, 0, -0.17), (1.26, 0, -0.17), (1.42, 0, -0.17), (1.58, 0, -0.17), (1.605, 0, -0.17)], [0.026, 0.036, 0.04, 0.036, 0.026], 8)   # long enough for two hands
    top = Vector((0, -0.16, zx - 0.02))                                     # where the rope leaves the drum
    with bucket.at(top):
        L = 0.06
        bucket.tube("rope", [(0, 0, 0.02), (0, 0, -L)], 0.024, 6, caps=False)
        bucket.ball("rope", 0.05, (0, 0, -L), sides=6, rings=4)
        arc = [(math.cos(math.pi * i / 8) * 0.19, 0, -L - 0.3 + math.sin(math.pi * i / 8) * 0.29) for i in range(9)]
        bucket.tube("metal_iron", arc, 0.015, 5, up=Y)
        with bucket.at((0, 0, -L - 0.62)):
            for i in range(9):
                a, b = TAU * i / 9, TAU * (i + 1) / 9
                bucket.poly("wood", [pol(r, t, z) for r, z in ((0.145, 0), (0.2, 0.34)) for t in (a, b)] + [pol(r, t, z) for r, z in ((0.17, 0.34), (0.13, 0.05)) for t in (a, b)], [(0, 1, 3, 2), (2, 3, 5, 4), (4, 5, 7, 6)], Z, edge=[0, 0.9, 0])
            bucket.poly("wood_dark", [pol(0.15, TAU * i / 9, 0.0) for i in range(9)], [tuple(range(9))[::-1]], X)
            bucket.poly("cloth_indigo", [pol(0.158, TAU * i / 9, 0.24) for i in range(9)], [tuple(range(9))], X, rnd=0.7)
            for z, r in ((0.07, 0.158), (0.26, 0.19)):
                bucket.lathe("metal_iron", [(r - 0.012, z - 0.022), (r + 0.008, z - 0.02), (r + 0.012, z + 0.02), (r - 0.008, z + 0.022)], 9)
    k.tally("windlass")
    pot(k, (-1.32, -0.92, 0.05), 0.19, ("petal_pink",), 6)
    ivy(k, [pol(R + 0.08, -2.35 + 0.1 * math.sin(i), i * 0.2) for i in range(5)], 22, 0.24, (0.14, 0.22), normal=pol(1, -2.35))
    for a, r in ((-0.6, 0.2), (0.9, 0.26), (2.4, 0.24)):
        k.ball("moss", (r, r * 0.6, r * 0.45), pol(R + 0.1, a, 0.08), (0, 0, a + math.pi / 2), 7, 3, wob=0.5)
    with k.at((-0.98, -0.62, 2.36)):
        lantern(k, 0.72)
    k.tally("extras")
    done("well", GROUP, k, {"bucket": (bucket, top), "crank": (crank, axis)}, ao_dist=0.9)


# ------------------------------------------------------------------ gate_arch
def gate_arch():
    k = Kit()
    px, zb = 2.42, 3.62                                                    # post centres, middle of the tie beam
    for s in (-1, 1):
        k.box("stone", (0.84, 0.92, 0.5), (s * px, 0, 0.17), (0, 0, rr(-0.03, 0.03)), 0.09, jit=0.03, skip=("-z",))
        k.box("stone", (0.68, 0.76, 0.36), (s * px, 0, 0.56), (0, 0, rr(-0.04, 0.04)), 0.07, jit=0.025, skip=("-z",))
        k.beam("wood_dark", (s * px, 0, 0.6), (s * (px + 0.03), 0, 4.24), 0.4, 0.4, n=3, wob=0.015, taper=0.92)
        for z in (0.98, 3.0):
            k.box("metal_iron", (0.43 - 0.01 * z, 0.43 - 0.01 * z, 0.1), (s * px, 0, z), bev=0.014)
        k.beam("wood_dark", (s * (px - 0.12), 0, 2.5), (s * 1.46, 0, zb - 0.04), 0.24, 0.24, up=(s, 0, 1), n=5, bow=-0.17, caps=False)     # curved brace
        k.beam("wood_dark", (s * (px + 0.12), 0, 2.75), (s * (px + 0.86), 0, zb - 0.02), 0.2, 0.2, up=(-s, 0, 1), n=3, bow=-0.1, caps=False)
        for t in (-1, 1):
            k.beam("wood_dark", (s * px, t * 0.1, 3.3), (s * px, t * 0.72, 4.18), 0.15, 0.15, up=X, n=2, caps=False)
        k.beam("wood_dark", (s * px, -0.86, 4.24), (s * px, 0.86, 4.24), 0.22, 0.22, ends=0.04)
    k.beam("wood_dark", (-px - 1.05, 0, zb), (px + 1.05, 0, zb), 0.32, 0.36, n=6, bow=0.1, ends=0.05)
    k.tally("frame")
    G = Gable(6.2, 0.86, 0.34, 5.22, 4.36, flare=0.5, sag=0.2, prow=0.3, wob=0.05, seed=8)
    gable_roof(k, G, "roof_red", 0.62, 0.56, 0.065, rafters=0.9, curls=0.95, deck=(7, 4), alt=("clay", 0.03))
    for s in (-1, 1):
        with k.wall((s * 2.75, -s * 0.8), (s * 2.75, s * 0.8)):
            boards(k, "wood", 0.06, 1.54, 4.3, lambda x: G.under(s * 2.75, x - 0.8, 0.12), 0.3, 0.05, ragged=0.0)
        with k.wall((s * 2.68, s * 0.8), (s * 2.68, -s * 0.8)):
            boards(k, "wood_dark", 0.06, 1.54, 4.3, lambda x: G.under(s * 2.68, x - 0.8, 0.12), 0.5, 0.02, ragged=0.0)
    for x in (-1.45, 0, 1.45):
        k.beam("wood_dark", (x, 0, zb + 0.2), (x, 0, 5.1), 0.17, caps=False)
    moss(k, lambda u, v, h: G.p(0, u, v, h), [(-2.6, G.V - 0.35, 0.28), (-2.2, G.V - 0.22, 0.17), (2.5, 0.5, 0.2)])
    k.tally("roof")
    # carved sign with the wind curl, on the beam
    for t, r in ((-1, 0), (1, math.pi)):
        with k.at((0, t * 0.17, zb - 0.03), (0, 0, r)):
            out = [(-0.95, 0, -0.16), (-0.6, 0, -0.29), (0.6, 0, -0.29), (0.95, 0, -0.16), (0.95, 0, 0.17), (0.55, 0, 0.36), (-0.55, 0, 0.36), (-0.95, 0, 0.17)]
            k.plate("plank", out, FRONT, 0.1, 0.035, back=True)
            for R, tail, x, z, w in ((0.17, 1.0, 0.4, -0.17, 0.075), (0.095, 0.62, -0.22, 0.05, 0.055)):               # two breaths of wind and the sun
                relief(k, "paint_teal", [Vector((x + a, -0.098, z + b)) for a, b in breeze(R, tail, 1.4, n=14)], FRONT, w, 0.03, 0.65)
            k.ball("paint_coral", (0.075, 0.04, 0.075), (0.7, -0.1, 0.12), sides=9, rings=5)
    # bunting on both faces and lanterns on brackets
    for y in (-0.24, 0.24):
        for s in (-1, 1):
            bunting(k, (s * 0.1, y, zb - 0.1), (s * (px - 0.02), y * 1.05, zb - 0.02), 0.24, 7, 0.26, out=(0, -1 if y < 0 else 1, 0))
    for s in (-1, 1):
        with k.at((s * px, -0.18, 2.42)):
            wall_lantern(k, 1.15, out=0.46)
    k.tally("trim")
    # planters and a bit of fence on both sides
    for s in (-1, 1):
        with k.at((s * px, -0.44, 0.5)):
            flower_box(k, 0.8, "wood", ("petal_pink", "petal_white"), 7, back=True, was=2)
        x0, x1 = s * (px + 0.36), s * (px + 1.5)
        k.box("wood_dark", (0.17, 0.17, 1.2), (x1, 0, 0.5), bev=0.025, skip=("-z",), jit=0.008)
        for z in (0.36, 0.82):
            k.beam("wood", (x0 - s * 0.1, 0.0, z), (x1, 0.0, z + 0.02), 0.07, 0.11, caps=False)
        for i in range(4):
            x = lerp(x0, x1, (i + 0.6) / 4.4)
            c = [(x - 0.09, 0, 0.06), (x + 0.09, 0, 0.06), (x + 0.09, 0, 0.98), (x, 0, 1.1), (x - 0.09, 0, 0.98)]
            with k.at((0, -0.035, rr(-0.03, 0.03))):
                k.plate("plank_white", c, FRONT, 0.045, 0.012, back=True)
    ivy_bunches(k, [(px + 0.02 + 0.08 * math.sin(i * 1.3), -0.23, 0.72 + i * 0.42) for i in range(7)], 22, 0.20, (0.13, 0.21), "petal_white")
    ivy_bunches(k, [(-px - 0.24, 0.02 + 0.07 * math.sin(i * 1.6), 0.70 + i * 0.36) for i in range(4)], 9, 0.16, (0.12, 0.19), None, (-1, 0, 0))
    k.tally("green")
    k.deform(lambda p: p + Z * 0.13 * smooth(1.2, 2.4, p.z))               # head room: 3.4 m below the sign
    k.wobble(0.09, 0.35, 7)
    done("gate_arch", GROUP, k, ao_dist=1.3)


# ------------------------------------------------------------------ gazebo
def gazebo():
    k = Kit()
    n, R, F, T = 6, 2.36, 0.34, 2.62
    ph = math.radians(0)                                                   # corners at 0, 60, 120 ... so a flat side faces -Y
    corner = lambda i, r=R, z=0.0: pol(r, ph + TAU * i / n, z)
    # stone foot, plank floor
    for i in range(n):
        a, b = corner(i, 2.62), corner(i + 1, 2.62)
        with k.wall(a, b):
            L = (b - a).length
            stones(k, "stone", 0, L, 0, F - 0.05, d=0.1, w=0.62, bev=0.055, sides=False, ragged=0.0, jit=0.02)
            k.grid("stone_dark", lambda u, v: (u * L, 0.01, lerp(-0.5, F - 0.05, v)), 1, 1)
        k.box("stone", (0.42, 0.42, F + 0.06), corner(i, 2.6, F / 2 - 0.03), (0, 0, ph + TAU * i / n), 0.07, jit=0.02, skip=("-z",))
        m = 6
        for j in range(m):                                                 # boards run around the middle
            r0, r1 = 0.35 + (2.72 - 0.35) * j / m, 0.35 + (2.72 - 0.35) * (j + 1) / m - 0.012
            k.plate("plank", [corner(i, r0, F - 0.07), corner(i, r1, F - 0.07), corner(i + 1, r1, F - 0.07), corner(i + 1, r0, F - 0.07)], Z, 0.07 + rr(-0.004, 0.004), 0.012, sides=j == m - 1, grain=corner(i + 1) - corner(i))
    k.plate("paint_teal", [corner(i, 0.345, F - 0.07) for i in range(n)], Z, 0.075, 0.02)
    step(k, 1.7, 0.42, F / 2, (0, -2.24), n=1)
    k.tally("floor")
    # posts, brackets, ring beam
    for i in range(n):
        p = corner(i, 2.3, F)
        a = ph + TAU * i / n
        k.box("plank_white", (0.26, 0.26, 0.34), p + Z * 0.17, (0, 0, a), 0.03, skip=("-z",))
        k.beam("plank_white", p + Z * 0.3, corner(i, 2.3, T), 0.17, up=pol(1, a), caps=False)
        for t in (-1, 1):
            q = corner(i + t, 2.3, T)
            c = corner(i, 2.3, T)
            d = (q - c).normalized()
            k.beam("plank_white", c + d * 0.05 - Z * 0.62, c + d * 0.62 - Z * 0.02, 0.1, 0.1, up=Z - d, n=3, bow=0.08, caps=False)
        k.beam("plank_white", corner(i, 2.3, T + 0.06), corner(i + 1, 2.3, T + 0.06), 0.17, 0.2, caps=False)
    # lattice balustrade on five sides, open to the front
    for i in range(n):
        if i == 4:                                                         # corners 240 and 300 degrees: the entrance
            continue
        a, b = corner(i, 2.3), corner(i + 1, 2.3)
        with k.wall(a, b, F):
            L = (b - a).length
            k.box("plank_white", (L, 0.13, 0.08), (L / 2, 0, 0.9), bev=0.02, grain=X)
            k.box("plank_white", (L, 0.08, 0.07), (L / 2, 0, 0.14), bev=0.0, grain=X)
            m = 7
            for j in range(m):
                x0, x1 = lerp(0.12, L - 0.12, j / m), lerp(0.12, L - 0.12, (j + 1) / m)
                for u0, u1, y in ((x0, x1, -0.012), (x1, x0, 0.012)):
                    k.bar("plank_white", [(u0, y, 0.16), (u1, y, 0.88)], 0.045, 0.022, Y, caps=False)
    k.tally("frame")
    # round bench with a back
    seg = 20
    aa = [math.radians(-52 + 284 * i / seg) for i in range(seg + 1)]
    for i in range(seg):
        a, b = aa[i] + 0.006, aa[i + 1] - 0.006
        k.hexa("wood", [pol(r, t, z) for z in (F + 0.42, F + 0.48) for r in (1.86, 1.4) for t in (a, b)], 0.014, ("-z",), pol(1, a + math.pi / 2))
        if i % 2 == 0:
            k.box("wood_dark", (0.09, 0.4, 0.42), pol(1.63, aa[i] + 0.07, F + 0.21), (0, 0, aa[i] + 0.07 + math.pi / 2), 0.0, ("-z", "+z"), grain=Z)
            k.beam("wood", pol(1.86, aa[i] + 0.07, F + 0.42), pol(1.94, aa[i] + 0.07, F + 0.9), 0.07, 0.05, up=pol(1, aa[i]), caps=False)
    k.bar("wood_dark", [pol(1.63, a, F + 0.405) for a in aa], 0.36, 0.03)
    for z, r, h in ((F + 0.68, 1.885, 0.11), (F + 0.87, 1.92, 0.12)):
        k.sweep("wood", [pol(r, a, z) for a in aa], [(-0.022, -h / 2), (0.022, -h / 2), (0.022, h / 2), (-0.022, h / 2)], Z, chamfers=False)
    for a, m in ((40, "cloth_coral"), (62, "cloth_mustard"), (150, "cloth_teal"), (205, "cloth_coral")):        # cushions
        a = math.radians(a)
        with k.at(pol(1.72, a, F + 0.66), (0.28, 0, a - math.pi / 2)):
            k.lathe(m, [(0, -0.055), (0.17, -0.045), (0.235, 0), (0.17, 0.045), (0, 0.055)], 4, rot=(math.pi / 2, math.pi / 4, 0))
    k.tally("bench")
    # roof
    H = Hip(n, [(0.0, 4.75), (0.18, 4.42), (0.6, 3.9), (1.2, 3.38), (1.9, 2.98), (2.55, 2.72)], phase=ph + math.pi / n, lift=0.12, wob=0.02, seed=5)
    hip_roof(k, H, "roof_teal", 0.56, 0.52, 0.06, top=0.3, cap=0.12, nu=4, nv=5, under="plank_white", board="plank_white")
    k.lathe("wood", [(0.24, 4.5), (0.2, 4.72), (0.1, 4.8), (0.16, 4.92), (0.13, 5.04), (0, 5.08)], 9, edge=[0, 0.4, 0, 0, 0.6])
    with k.at((0, 0, 5.0)):
        curl(k, "wood", 0.85, 0.11, 0.11, n=12)
    with k.at((0, 0, 3.2)):
        rope(k, (0, 0, 1.2), (0, 0, -0.02), 0.016, 0, 1, 4)
        lantern(k, 1.15)
    k.tally("roof")
    # vines climb two posts and run along the eaves
    for i, blooms in ((5, "petal_pink"), (2, "petal_pink"), (3, None)):
        a = ph + TAU * i / n
        o = pol(1, a)
        path = [corner(i, 2.42, 0.1 + z) + Vector((0.07 * math.sin(z * 4), 0.07 * math.cos(z * 4), 0)) for z in np.linspace(0, T - 0.1, 7)]
        ivy(k, path, 26, 0.2, (0.15, 0.25), blooms=blooms, normal=o)
        side = i if i != 5 else 5
        for s in ((-1, 1) if i == 2 else (1,)):
            path = [corner(i, 2.42, T + 0.02).lerp(corner(i + s, 2.42, T + 0.02), t) + Z * (0.05 * math.sin(t * 9) - 0.12 * t) for t in np.linspace(0, 0.8, 6)]
            nr = pol(1, a + s * math.pi / n)
            ivy(k, path, 16, 0.17, (0.14, 0.23), blooms=blooms, normal=nr)
    for a, r in ((20, 0.3), (100, 0.26), (200, 0.32)):
        k.ball("moss", (r, r * 0.6, r * 0.5), pol(2.55, math.radians(a), 0.03), (0, 0, math.radians(a) + math.pi / 2), 7, 3, wob=0.5)
    for s in (-1, 1):
        pot(k, (s * 1.12, -2.55, 0), 0.2, ("petal_white",), 6)
    k.tally("green")
    done("gazebo", GROUP, k, ao_dist=1.3)


REGISTRY = {f.__name__: f for f in (house_a, house_b, house_c, house_d, boathouse, watermill, windmill, lighthouse, market_stall_a, market_stall_b, well, gate_arch, gazebo)}

if __name__ == "__main__":
    sw.build(REGISTRY)
