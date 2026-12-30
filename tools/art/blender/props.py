"""Props: furniture, containers, garden, harbour, play and music things.

    blender -b --factory-startup -t 4 -P tools/art/blender/props.py -- bench crate

Everything is put together the way a village carpenter would: board() for sawn timber, log() and stick() for round wood,
rope() with knots, cloth from sheets that sag, and the chiselled stones and leaves of nature.py.
_l is the left side when you look toward the front (-Y), so +X in Blender.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import swlib
from swlib import *  # noqa: F401,F403
from swlib import _face_attr, _fix_normals  # noqa: F401
from nature import (LOW, ball, block, chunk, coat, cut_face, finish, finish_solid, frame, fuse, leaf, loft, nugget, paint, petal, root, shift, shroom_cap, shroom_stem,  # noqa: F401
                    spline, tree_of, tufts)

G = "Props"
TAU = 2 * math.pi
# painted wood and clear glass are the buildings' slots, canvas and leather come from the people; only the two glazes and the salt-bleached wood are new
PALETTE.update({"paint_teal": "#3F9490", "paint_coral": "#E0694C", "glass_clear": "#CDEBEA", "canvas": "#DDC28E", "leather_tan": "#B9804D", "leather_dark": "#6A4432"})
PALETTE.update({"glaze_teal": "#2F8F8C", "glaze_cream": "#F2E6CC", "wood_grey": "#A3937D"})
PALETTE.update({"petal_rust": "#C4602E", "cloth_wine": "#8E2B36"})  # heart of the yellow flowers, the same as in landmarks.py
PALETTE.update({"water_lid": "#7FC4C0"})  # never seen: the game draws it with Stillwind/WaterLid, which keeps the sea out of the boats


def V(*p):
    return Vector(p)


def rad(*deg):
    return tuple(math.radians(d) for d in deg) if len(deg) > 1 else math.radians(deg[0])


# ================================================================== timber, rope, iron
def board(a, b, w, t, material="plank", up=(0, 0, 1), bev=0.010, cuts=1, warp=1.0, w2=None, t2=None, rnd=None, plain=False):
    """A sawn board from a to b, w wide and t thick (t runs along `up`). Edges are chamfered, and it is never quite straight.
    plain leaves out the chamfer at the two ends, for ends nobody can see."""
    a, b = V(*a), V(*b)
    x = (b - a)
    L = x.length
    x = x / L
    side = V(*up).cross(x)
    side = (side if side.length > 1e-3 else V(0, 1, 0).cross(x)).normalized()
    n = x.cross(side).normalized()
    w2, t2 = w if w2 is None else w2, t if t2 is None else t2
    bev = min(bev, min(t, t2) * 0.35, min(w, w2) * 0.35)
    q = random.uniform
    amp = warp * min(0.012, L * 0.008)
    k1, k2, k3 = q(-1, 1) * amp, q(-1, 1) * amp, q(0, 6)
    stops = [(bev, 0.0)] + [(L * i / (cuts + 1), 0.0) for i in range(1, cuts + 1)] + [(L - bev, 0.0)]
    if not plain:
        stops = [(0.0, bev)] + stops + [(L, bev)]
    else:
        stops[0], stops[-1] = (0.0, 0.0), (L, 0.0)
    verts, faces, uvs, edge = [], [], [], []
    run = []
    for s, inset in stops:
        f = s / L
        hw, ht = (w + (w2 - w) * f) / 2 * (1 + warp * q(-0.025, 0.025)) - inset, (t + (t2 - t) * f) / 2 - inset
        c = a + x * s + n * (k1 * math.sin(math.pi * f) + 0.3 * k2 * math.sin(k3 + 5 * f)) + side * k2 * math.sin(math.pi * f)
        e = min(bev * 0.9 if inset == 0 else bev * 0.6, ht * 0.75, hw * 0.75)
        ring = [(-hw + e, -ht), (hw - e, -ht), (hw, -ht + e), (hw, ht - e), (hw - e, ht), (-hw + e, ht), (-hw, ht - e), (-hw, -ht + e)]
        verts += [c + side * u + n * v for u, v in ring]
        run.append(s)
    per = [0.0]
    base = [(-w / 2, -t / 2), (w / 2, -t / 2), (w / 2, -t / 2), (w / 2, t / 2), (w / 2, t / 2), (-w / 2, t / 2), (-w / 2, t / 2), (-w / 2, -t / 2), (-w / 2, -t / 2)]
    for p, r in zip(base, base[1:]):
        per.append(per[-1] + max(math.dist(p, r), bev * 1.4))
    ou, ov = q(0, 9), q(0, 9)
    m = len(stops)
    for j in range(m - 1):
        for i in range(8):
            k = (i + 1) % 8
            faces.append((j * 8 + i, j * 8 + k, (j + 1) * 8 + k, (j + 1) * 8 + i))
            uvs += [(run[j] + ou, per[i] + ov), (run[j] + ou, per[i + 1] + ov), (run[j + 1] + ou, per[i + 1] + ov), (run[j + 1] + ou, per[i] + ov)]
            edge.append(1.0 if i % 2 or (not plain and j in (0, m - 2)) else 0.0)
    for j, flip in ((0, True), (m - 1, False)):
        ids = [j * 8 + i for i in range(8)]
        faces.append(tuple(reversed(ids)) if flip else tuple(ids))
        uvs += [((verts[i] - a).dot(side) + ou, (verts[i] - a).dot(n) + ov) for i in faces[-1]]
        edge.append(0.15)
    ob = from_mesh("board", verts, faces, material, uvs)
    _fix_normals(ob)
    if rnd is not None:
        _face_attr(ob.data, "rnd", rnd)
    _face_attr(ob.data, "edge", 0.0).data.foreach_set("value", np.array(edge, dtype=np.float32))
    return ob


def stick(points, r, material="wood", sides=8, r2=None, bump=0.0, seed=0, ends=None):
    """Round timber through the points, a little knobbly. ends = slot of the sawn ends."""
    pts = [V(*p) for p in points]
    n = len(pts)
    F = frame(pts)
    rows = []
    for k, (c, t, u, w) in enumerate(F):
        rr = r + ((r if r2 is None else r2) - r) * k / (n - 1)
        rows.append([c + (u * math.cos(a) + w * math.sin(a)) * rr * (1 + bump * noise.noise(V(math.cos(a) * 1.5 + seed * 3.1, math.sin(a) * 1.5, k * 1.3 + seed)))
                     for a in [TAU * i / sides for i in range(sides)]])
    q = loft(rows, material)
    if ends:
        paint(q, ends, lambda c, i: i >= sides * (n - 1))
    return q


def log(a, b, r, r2=None, sides=11, material="bark", bend=0.0, seed=0, rings=(1.0, 0.70, 0.36), cuts=2):
    """A sawn log with bark ridges and pale ends with growth rings."""
    a, b = V(*a), V(*b)
    r2 = r if r2 is None else r2
    d = (b - a)
    off = d.cross(V(0, 0, 1) if abs(d.normalized().z) < 0.9 else V(1, 0, 0)).normalized() * bend
    pts = [a.lerp(b, k / (cuts + 1)) + off * math.sin(math.pi * k / (cuts + 1)) for k in range(cuts + 2)]
    rows = []
    for k, (c, t, u, w) in enumerate(frame(pts)):
        rr = r + (r2 - r) * k / (cuts + 1)
        rows.append([c + (u * math.cos(q) + w * math.sin(q)) * rr * (1 + 0.05 * (1 if i % 2 else -1) + 0.07 * noise.noise(V(math.cos(q) + seed, math.sin(q), k * 0.9 + seed * 2)))
                     for i, q in enumerate([TAU * i / sides for i in range(sides)])])
    skin = loft(rows, material, caps=(False, False))
    mid = (a + b) / 2
    if sum(p.normal.dot((p.center - mid) - d * ((p.center - mid).dot(d) / d.length_squared)) for p in skin.data.polygons) < 0:
        skin.data.flip_normals()
    skin["convex_edge"] = True
    e = d.normalized()
    return [skin] + cut_face(rows[0], pts[0], -e, rings=rings, dish=r * 0.03) + cut_face(rows[-1], pts[-1], e, rings=rings, dish=r2 * 0.03)


def rope(points, r=0.012, sides=5, material="rope", steps=1, sway=None):
    pts = [p[:3] for p in spline(points, steps)] if steps > 1 else points
    q = tube(pts, r, sides, material)
    if sway:
        set_sway(q, sway)
    return q


def coil(c, r, thick=0.012, turns=2, axis="z", sides=10, material="rope", tilt=0.0):
    """Rope wound round a post: a short stack of rings."""
    out = []
    for k in range(turns):
        q = lathe([(r, -thick), (r + thick * 1.15, 0), (r, thick), (r, -thick)], sides, material)
        q.matrix_world = Matrix.Translation(V(*c)) @ Euler({"z": (tilt, 0, 0), "x": (0, math.pi / 2, 0), "y": (math.pi / 2, 0, 0)}[axis]).to_matrix().to_4x4() @ Matrix.Translation((0, 0, (k - (turns - 1) / 2) * thick * 1.75)) @ Matrix.Rotation(0.4 * k, 4, "Z")
        out.append(q)
    return out


def knot(c, r=0.022, material="rope"):
    return ball(r, c, (1.0, 1.0, 1.15), material, 1, 0.3, 2.0, int(abs(c[0]) * 100))


def peg(c, d, r=0.014, h=0.02, material="wood_dark", sides=6):
    """Wooden peg or nail head standing out of a surface."""
    q = lathe([(r, -h * 0.4), (r * 0.78, h), (0, h * 1.12)] if r < 0.0135 else [(r, -h), (r, h * 0.55), (r * 0.55, h), (0, h)], sides, material)
    q.matrix_world = Matrix.Translation(V(*c)) @ V(0, 0, 1).rotation_difference(V(*d).normalized()).to_matrix().to_4x4()
    return q


def hoop(r, z, h=0.04, t=0.008, r2=None, sides=20, material="metal_iron", c=(0, 0)):
    """Iron band round a barrel."""
    r2 = r if r2 is None else r2
    q = lathe([(r * 0.982 - t * 0.3, z - h / 2), (r + t, z - h / 2 + t * 0.5), (r2 + t, z + h / 2 - t * 0.5), (r2 * 0.982 - t * 0.3, z + h / 2)], sides, material)
    q.matrix_world = Matrix.Translation((c[0], c[1], 0))
    return q


def staves(profile, count, t=0.02, material="wood", gap=0.05, per=2):
    """The wall of a barrel or bucket from single staves. profile = [(radius, z)]."""
    out = []
    for i in range(count):
        a0, a1 = TAU * (i + gap / 2) / count, TAU * (i + 1 - gap / 2) / count
        lift = random.uniform(-0.004, 0.004)
        rows = []
        for r, z in profile:
            outer = [V(math.cos(a), math.sin(a), 0) * (r + lift) + V(0, 0, z) for a in [a0 + (a1 - a0) * k / per for k in range(per + 1)]]
            inner = [V(math.cos(a), math.sin(a), 0) * (r - t) + V(0, 0, z) for a in (TAU * (i + 1.03) / count, TAU * (i - 0.03) / count)]  # closed on the inside, no light slits
            rows.append(outer + inner)
        q = loft(rows, material)
        q["convex_edge"] = True
        out.append(q)
    return out


def disc_boards(r, z, t, count, material="plank", turn=0.0, c=(0, 0), sides=26, gap=0.006, bev=0.006):
    """A round top glued up from straight boards."""
    out = []
    ring = [(math.cos(TAU * i / sides) * r, math.sin(TAU * i / sides) * r) for i in range(sides)]
    w = 2 * r / count
    for k in range(count):
        lo, hi = -r + k * w + gap / 2, -r + (k + 1) * w - gap / 2
        poly = ring
        for lim, s in ((lo, 1), (hi, -1)):
            new = []
            for p, q in zip(poly, poly[1:] + poly[:1]):
                dp, dq = (p[1] - lim) * s, (q[1] - lim) * s
                if dp >= 0:
                    new.append(p)
                if dp * dq < 0:
                    f = dp / (dp - dq)
                    new.append((p[0] + (q[0] - p[0]) * f, p[1] + (q[1] - p[1]) * f))
            poly = new
        if len(poly) > 2:
            q = prism(poly, t, (0, 0, 0), (0, 0, 0), material, bev, 1)
            q.matrix_world = Matrix.Translation((c[0], c[1], z + random.uniform(-0.002, 0.002))) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(math.pi / 2, 4, "X")
            out.append(q)
    return out


def arch(x0, x1, z0, h, n=8, power=1.0):
    """Points of a flat arch from (x0, z0) over the middle to (x1, z0)."""
    return [(x0 + (x1 - x0) * k / n, z0 + h * math.sin(math.pi * k / n) ** power) for k in range(n + 1)]


def stone(c, size, seed, material="stone", w=0.03, round_=False, turn=None, flat=0.0):
    rng = random.Random(seed)
    P = nugget((c[0], c[1], c[2] + size[2] / 2), size, rng, 14, flat) if round_ else block(c, size, rng, yaw=turn, sides=4, jit=12, lean=(0.0, 0.18), crown=1, chips=3, chip=0.12)
    return chunk(P, w, material, seed=seed)


# ================================================================== furniture and containers
def bench():
    """The bench with the view: one board of the seat is new and not quite long enough, and one foot stands on a wedge."""
    parts = []
    for sx in (-1, 1):  # trestle ends sawn from thick planks
        x = sx * 0.66
        foot = [(-0.235, 0.0), (-0.12, 0.0), (-0.085, 0.10), (0.085, 0.10), (0.12, 0.0), (0.235, 0.0), (0.205, 0.17), (0.215, 0.40), (-0.215, 0.40), (-0.205, 0.17)]
        q = prism(foot if sx < 0 else [(-0.200, 0.022), (-0.12, 0.022)] + foot[2:9] + [(-0.205, 0.17), (-0.215, 0.075)], 0.075, (x, 0.0, 0), (0, 0, math.pi / 2), "wood_dark", 0.012, 1)
        parts.append(q)
        parts.append(board((x, 0.185, 0.30), (x, 0.315, 0.92), 0.075, 0.065, "wood_dark", up=(0, -1, 0.2), cuts=1))
        parts += [peg((x + sx * 0.0375, y, 0.36), (sx, 0, 0), 0.0134, 0.013, "plank") for y in (-0.12, 0.12)]
    for i, y in enumerate((-0.165, -0.005, 0.155)):  # seat, worn hollow in the middle
        new = i == 1
        q = board((-0.85, y, 0.425), (0.785 if new else 0.85, y + random.uniform(-0.006, 0.006), 0.425), 0.148 if new else 0.152, 0.05, "wood" if new else "plank", cuts=3, bev=0.013)
        deform(q, lambda p: V(p.x, p.y, p.z - 0.010 * max(0, 1 - (p.x / 0.6) ** 2)))
        parts.append(q)
    parts.append(board((-0.64, 0, 0.17), (0.64, 0, 0.17), 0.09, 0.045, "wood", up=(0, 1, 0)))
    parts.append(board((-0.80, 0.262, 0.60), (0.80, 0.262, 0.60), 0.125, 0.036, "plank", up=(0, -1, 0.2), cuts=2))
    top = [(-0.84, 0.0)] + [(0.84, 0.0)] + [(x, z) for x, z in reversed(arch(-0.84, 0.84, 0.115, 0.085, 8))]
    q = prism(top, 0.038, (0, 0.292, 0.735), rad(-11.5, 0, 0), "plank", 0.011, 1)
    parts.append(q)
    lean = lambda x, z: V(x, 0.2905 + (z - 0.83) * 0.203, z)  # the face of the top board
    for x0, z0, r, m in ((-0.03, 0.824, 0.046, 15), (0.235, 0.808, 0.027, 11)):  # two breaths of wind, cut with a pocket knife
        curl = [(x0 - r * 4.6, z0 - r * 0.70), (x0 - r * 2.6, z0 - r * 1.02), (x0 - r * 1.0, z0 - r * 1.10)]
        curl += [(x0 + math.cos(a) * r * (1 - 0.66 * t), z0 + math.sin(a) * r * (1 - 0.66 * t)) for t, a in ((k / m, -math.pi / 2 + 1.5 * TAU * k / m) for k in range(m + 1))]
        vs = []
        for k, (x, z) in enumerate(curl):
            (xa, za), (xb, zb) = curl[max(k - 1, 0)], curl[min(k + 1, len(curl) - 1)]
            d, w = math.hypot(xb - xa, zb - za), 0.0055 * min(1.0, 0.25 + k * 0.3, 0.4 + (len(curl) - 1 - k) * 0.3)
            vs += [lean(x - (zb - za) / d * w, z + (xb - xa) / d * w), lean(x + (zb - za) / d * w, z - (xb - xa) / d * w)]
        parts.append(from_mesh("cut", vs, [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(len(curl) - 1)], "wood_dark"))
    parts.append(prism([(-0.075, 0.0), (0.075, 0.0), (0.075, 0.030), (-0.075, 0.012)], 0.085, (0.66, -0.165, 0.0), (0, 0, math.pi / 2), "plank", 0))
    finish("bench", G, parts, ao_dist=0.6)


def table_round():
    """The garden table: it wobbles, so there is a wedge under one foot, and somebody was called away from their tea."""
    parts = disc_boards(0.555, 0.735, 0.05, 5, "plank", 0.25, bev=0.012, gap=0.010)
    for x, y in ((-0.13, 0.075), (0.21, -0.145)):  # keys that hold a crack together
        parts.append(prism([(-0.030, -0.040), (0.030, -0.040), (0.011, 0.0), (0.030, 0.040), (-0.030, 0.040), (-0.011, 0.0)], 0.012, (x, y, 0.7605), (math.pi / 2, 0, 0.25), "wood_dark", 0))
    parts.append(lathe([(0.0, 0.66), (0.46, 0.66), (0.485, 0.672), (0.485, 0.706), (0.0, 0.708)], 20, "wood_dark"))
    parts.append(lathe([(0.0, 0.13), (0.085, 0.13), (0.10, 0.17), (0.075, 0.22), (0.060, 0.27), (0.085, 0.34), (0.105, 0.42), (0.092, 0.50), (0.062, 0.56), (0.075, 0.60), (0.12, 0.665), (0, 0.67)], 14, "wood_dark", wobble=0.04))
    foot = [(0.03, 0.13), (0.03, 0.30), (0.10, 0.285), (0.19, 0.19), (0.30, 0.105), (0.38, 0.085), (0.415, 0.05), (0.41, 0.0), (0.33, 0.0), (0.27, 0.035), (0.16, 0.085)]
    for k in range(4):
        q = prism(foot, 0.075, (0, 0, 0), (0, 0, 0), "wood_dark", 0.013, 1)
        parts.append(move(q, by=(0, 0, 0.016 if k == 3 else 0), rot=(0, 0, TAU * k / 4 + 0.6)))
    a = TAU * 3 / 4 + 0.6
    parts.append(prism([(-0.075, 0.0), (0.075, 0.0), (0.075, 0.034), (-0.075, 0.004)], 0.070, (math.cos(a) * 0.40, math.sin(a) * 0.40, 0.0), (0, 0, a + math.pi), "plank", 0.004, 1))
    top = 0.762
    parts += place(teapot(), (-0.17, 0.17, top), (0, 0, 2.5))
    parts += place(cup("glaze_teal"), (0.17, -0.27, top + 0.004), (0, 0, -0.9))
    bun = ball(0.040, (-0.085, -0.330, top + 0.028), (1.25, 1, 0.70), "leather_tan", 1, 0.08, 2, 3)
    bun["convex_edge"] = True
    parts += [lathe([(0, 0.004), (0.050, 0.004), (0.086, 0.016), (0.090, 0.014), (0.060, -0.004), (0, -0.004)], 14, "glaze_cream", at=(-0.080, -0.325, top + 0.004)), bun]
    finish("table_round", G, parts, ao_dist=0.7)


def stool():
    """A slab of tree on three legs. The third leg is a mend: a crooked branch, a little longer than it should be."""
    n = 14
    rim = [1 + 0.055 * noise.noise(V(math.cos(TAU * i / n) * 1.4, math.sin(TAU * i / n) * 1.4, 3.7)) for i in range(n)]
    rows = [[(math.cos(TAU * i / n) * r * rim[i], math.sin(TAU * i / n) * r * rim[i], z + 0.004 * math.sin(TAU * i / n + 1)) for i in range(n)]
            for r, z in ((0.150, 0.374), (0.184, 0.392), (0.194, 0.424), (0.178, 0.446), (0.110, 0.436))]
    seat = loft(rows, "plank")
    seat["convex_edge"] = True
    parts = [seat]
    parts.append(prism([(-0.024, -0.030), (0.024, -0.030), (0.008, 0.0), (0.024, 0.030), (-0.024, 0.030), (-0.008, 0.0)], 0.012, (0.052, -0.040, 0.4365), (math.pi / 2, 0, 0.5), "wood_dark", 0))
    feet = []
    for k in range(3):
        a = TAU * k / 3 + math.pi / 2
        d, s = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        if k == 1:
            leg = stick([d * 0.105 + V(0, 0, 0.40), d * 0.128 + s * 0.026 + V(0, 0, 0.27), d * 0.176 - s * 0.010 + V(0, 0, 0.14), d * 0.200 + V(0, 0, -0.005)], 0.023, "plank", 7, 0.026, 0.28, 4)
        else:
            leg = stick([d * 0.105 + V(0, 0, 0.40), d * 0.155 + V(0, 0, 0.19), d * 0.202 + V(0, 0, -0.005)], 0.030, "wood_dark", 7, 0.023, 0.12, k)
        parts.append(leg)
        feet.append(d * 0.163)
        parts.append(peg(d * 0.098 + V(0, 0, 0.434), (0, 0, 1), 0.021, 0.010, "wood_dark" if k != 1 else "plank", 6))
    for k in (0, 2):  # two rungs, the third one went for firewood
        a, b = feet[k], feet[(k + 1) % 3]
        z = 0.150 + 0.022 * k
        parts.append(stick([a + V(0, 0, z), (a + b) / 2 + V(0, 0, z), b + V(0, 0, z)], 0.015, "wood_dark", 5))
    finish("stool", G, parts, ao_dist=0.4)


def crate():
    """Pale boards in a dark frame. The lid was opened in a hurry: one board sits askew, one has lost a corner."""
    s, h = 0.36, 0.62
    dark = "wood_dark"
    parts = [box((2 * s - 0.060, 2 * s - 0.060, h - 0.004), at=(0, 0, h / 2), material=dark, bev=0)]
    for k in range(4):
        R = Matrix.Rotation(math.pi / 2 * k, 4, "Z")
        row = []
        for j in range(3):
            z = 0.115 + j * 0.198
            slip = 0.030 if (k, j) == (3, 1) else 0.0
            row.append(board((-s + 0.070, -s + 0.005 - slip * 0.4, z - slip), (s - 0.070, -s + 0.005, z + slip), 0.178 if j != 1 else 0.186, 0.026, "plank", up=(0, -1, 0), cuts=0, plain=True))
        for x in (-s + 0.036, s - 0.036):
            row.append(board((x, -s - 0.016, 0.0), (x, -s - 0.016, h + random.uniform(-0.012, 0.004)), 0.092, 0.030, dark, up=(0, -1, 0), cuts=0))
        if k % 2 == 0:
            row.append(board((-s + 0.085, -s - 0.019, 0.075), (s - 0.085, -s - 0.019, h - 0.08), 0.082, 0.026, dark, up=(0, -1, 0), cuts=0, plain=True))
        else:  # rope grip
            row.append(rope([(-0.13, -s - 0.01, 0.44), (-0.115, -s - 0.055, 0.410), (0.0, -s - 0.075, 0.375), (0.115, -s - 0.055, 0.410), (0.13, -s - 0.01, 0.44)], 0.017, 6, steps=3))
            row += [knot((x, -s - 0.022, 0.445), 0.030) for x in (-0.13, 0.13)]
        row += [peg((x, -s - 0.031, z), (0, -1, 0), 0.012, 0.007, "plank", 5) for x in (-s + 0.036, s - 0.036) for z in (0.12, 0.51)]
        for q in row:
            q.matrix_world = R @ q.matrix_world
        parts += row
    for j in range(4):
        y = -0.272 + j * 0.181
        if j == 1:  # broken corner
            q = prism([(-s - 0.005, -0.084), (s - 0.140, -0.084), (s - 0.115, -0.040), (s - 0.055, -0.022), (s - 0.030, 0.030), (s + 0.008, 0.046), (s + 0.008, 0.084), (-s - 0.005, 0.084)], 0.028, (0, y, h + 0.012), (math.pi / 2, 0, 0), "plank", 0.008, 1)
            parts.append(q)
        else:
            skew = 0.022 if j == 2 else random.uniform(-0.004, 0.004)
            parts.append(board((-s - 0.005 + skew, y - skew, h + 0.012 + abs(skew) * 0.2), (s + 0.005 + skew * 2, y + skew, h + 0.012), 0.168, 0.028, "plank", cuts=0))
    for x in (-s + 0.09, s - 0.09):
        parts.append(board((x + 0.006, -s + 0.004, h + 0.036), (x - 0.006, s - 0.004, h + 0.036), 0.085, 0.022, dark, cuts=0))
    finish("crate", G, parts, ao_dist=0.5)


def barrel():
    """Rounder than a cooper would like. One stave is newer than the others and the second hoop has slipped."""
    prof = [(0.268, 0.0), (0.322, 0.15), (0.350, 0.44), (0.322, 0.73), (0.268, 0.88)]
    parts = staves(prof, 12, 0.028, "wood", 0.045)
    rng = random.Random(4)
    for i, q in enumerate(parts):  # the ends were never sawn level
        a, b = rng.uniform(-0.018, 0.0), rng.uniform(0.0, 0.010)
        deform(q, lambda p, a=a, b=b: V(p.x, p.y, p.z + (a if p.z > 0.8 else b if p.z < 0.05 else 0)))
    parts[8].data.materials[0] = mat("plank")
    _face_attr(parts[8].data, "rnd", 0.85)
    parts += disc_boards(0.248, 0.832, 0.024, 4, "plank", 0.5, sides=16)
    parts += disc_boards(0.248, 0.04, 0.02, 2, "wood", 0.5, sides=12)
    for z, r, r2, w, t in ((0.050, 0.277, 0.297, 0.060, 0.0), (0.240, 0.334, 0.341, 0.042, 0.0), (0.610, 0.342, 0.334, 0.042, 0.055), (0.830, 0.297, 0.277, 0.060, 0.0)):
        q = hoop(r, 0, w, 0.012, r2, 24)
        q.matrix_world = Matrix.Translation((0, 0, z)) @ Euler((t, t * 0.6, 0)).to_matrix().to_4x4()
        parts.append(q)
    parts += [peg((math.cos(a) * 0.348, math.sin(a) * 0.348, z), (math.cos(a), math.sin(a), 0), 0.012, 0.008, "metal_iron", 5) for a, z in ((-1.4, 0.240), (-1.4, 0.606))]
    parts += [lathe([(0.032, -0.01), (0.037, 0.022), (0.022, 0.034), (0, 0.034)], 8, "plank", at=(0.348 * math.cos(-1.9), 0.348 * math.sin(-1.9), 0.44), rot=(math.pi / 2, 0, -1.9 + math.pi / 2))]
    finish("barrel", G, parts, ao_dist=0.5)


def weave(profile, n, material="straw", bulge=0.006, over=1):
    """Basket wall: every strand goes over and under the uprights in turn. profile = [(radius, z)] of the strand rows."""
    rows = []
    for k, (r, z) in enumerate(profile):
        for dz, f in ((-0.42, 0.35), (0.0, 1.0), (0.42, 0.35)):
            step = (profile[min(k + 1, len(profile) - 1)][1] - profile[max(k - 1, 0)][1]) / 2
            row = []
            for i in range(n):
                a = TAU * i / n
                s = 1 if (i // over + k) % 2 else -1
                row.append((math.cos(a) * (r + s * bulge * f), math.sin(a) * (r + s * bulge * f), z + dz * step))
            rows.append(row)
    q = loft(rows, material, caps=(False, False))
    if sum(p.normal.dot(V(p.center.x, p.center.y, 0)) for p in q.data.polygons) < 0:
        q.data.flip_normals()
    q["convex_edge"] = True
    vals = [((i % n) // over * 5 + i // (3 * n) * 3) % 7 / 7 for i in range(len(q.data.polygons))]
    _face_attr(q.data, "rnd", 0.0).data.foreach_set("value", np.array(vals, dtype=np.float32))
    return q


def fruit(c, r, material, seed=0, stem=True):
    """Small round fruit for baskets."""
    prof = [(0, 0.16), (0.45, 0.02), (0.86, 0.38), (1.0, 0.95), (0.88, 1.48), (0.52, 1.78), (0.18, 1.72), (0, 1.52)]
    q = lathe([(a * r, b * r) for a, b in prof], 10, material, wobble=0.05)
    rng = random.Random(seed)
    parts = [q]
    if stem:
        parts.append(tube([(0, 0, 1.5 * r), (0.05 * r, 0, 1.85 * r), (0.2 * r, 0, 2.15 * r)], 0.09 * r, 5, "wood_dark"))
        if seed % 2:
            parts.append(leaf(r * 1.1, r * 0.6, (0.05 * r, 0, 1.85 * r), rng.uniform(0, 6), 0.5, 1.0, 0.3, 2, 2, thick=0.003))
    M = Matrix.Translation(V(*c)) @ Euler((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(0, 6))).to_matrix().to_4x4() @ Matrix.Translation((0, 0, -r * 0.9))
    for p in parts:
        p.matrix_world = M @ p.matrix_world
    return parts


def basket(c, r, h, n=20, rows=5, material="straw", handle=True, sx=1.0):
    """Woven basket with a plaited rim. Returns parts; the floor is dark so gaps read as shade."""
    prof = [(r * (0.72 + 0.28 * ((k + 0.5) / rows) ** 0.7), h * (k + 0.5) / rows) for k in range(rows)]
    parts = [weave(prof, n, material, r * 0.040)]
    parts.append(lathe([(0, 0.012), (r * 0.70, 0.012), (r * 0.74, 0.0), (r * 0.70, -0.004), (0, -0.004)], n // 2, "rope"))
    parts.append(lathe([(0, h * 0.62), (r * 0.90, h * 0.62)], n // 2, "wood_dark"))
    lining = lathe([(r * 0.875, h * 0.58), (r * 0.950, h * 0.99)], n, material)
    if lining.data.polygons[0].normal.dot(lining.data.polygons[0].center) > 0:
        lining.data.flip_normals()
    parts.append(lining)
    ring = [(math.cos(TAU * i / n) * r * 1.02, math.sin(TAU * i / n) * r * 1.02, h + 0.006 * (1 if i % 2 else -0.6)) for i in range(n + 1)]
    parts.append(tube(ring, r * 0.075, 6, "rope", caps=False))
    if handle:
        pts = [(math.cos(t) * r * 1.0, 0.0, h * 0.75 + math.sin(t) * h * 1.35) for t in [math.pi * k / 10 for k in range(11)]]
        parts.append(tube(pts, r * 0.060, 6, "rope", flat=0.7))
        parts += [knot((s * r * 1.03, 0, h * 0.80), r * 0.10) for s in (-1, 1)]
    for q in parts:
        q.matrix_world = Matrix.Translation(V(*c)) @ Matrix.Diagonal((sx, 1, 1, 1)) @ q.matrix_world
    return parts


def basket_fruit():
    parts = basket((0, 0, 0.004), 0.235, 0.20, 22, 5)
    spec = [(-0.10, -0.07, 0.205, 0.066, "fruit_red"), (0.07, -0.105, 0.205, 0.064, "fruit_orange"), (0.125, 0.045, 0.205, 0.066, "fruit_red"), (-0.02, 0.115, 0.205, 0.064, "fruit_orange"),
            (-0.145, 0.055, 0.200, 0.058, "leaf_prop"), (0.005, 0.0, 0.285, 0.066, "fruit_red"), (-0.075, 0.035, 0.275, 0.052, "petal_pink"), (0.085, -0.02, 0.268, 0.050, "fruit_orange")]
    for i, (x, y, z, r, m) in enumerate(spec):
        parts += fruit((x, y, z), r, m, i + 1, stem=m in ("fruit_red", "leaf_prop"))
    for i in range(4):  # vine leaves over the rim
        a = -1.2 + i * 1.75
        parts.append(leaf(0.13, 0.12, (math.cos(a) * 0.15, math.sin(a) * 0.15, 0.225), a, 0.35, 1.5, 0.25, 2, 4, thick=0.004, ruffle=0.06, sway=0.4, seed=i))
    finish("basket_fruit", G, parts, smooth=55, ao_dist=0.25)


def sack_body(r, h, neck, seed=0, n=24, material="canvas", lean=0.0):
    """Filled sack: below it is tight, toward the string the cloth lies in gathers, above it the hem falls open in soft waves."""
    prof = [(0.60, 0.0), (0.93, 0.045), (1.05, 0.14), (1.07, 0.27), (1.02, 0.42), (0.92, 0.55), (0.78, 0.66), (0.57, 0.76), (neck, 0.84), (neck * 0.92, 0.865), (neck * 1.35, 0.905), (neck * 1.72, 0.950), (neck * 1.98, 0.968), (neck * 1.90, 0.955)]
    deep = [0.0, 0.004, 0.008, 0.012, 0.018, 0.030, 0.050, 0.085, 0.150, 0.150, 0.150, 0.130, 0.110, 0.110]
    rng = random.Random(seed)
    off = rng.random() * 20
    rows, shade = [], []
    for k, (rr, z) in enumerate(prof):
        row = []
        for i in range(n):
            a = TAU * i / n
            u = noise.noise(V(math.cos(a) * 1.1 + off, math.sin(a) * 1.1, 2.0))
            wave = math.sin(8 * a + 2.6 * u + 0.5 * z)                                                     # eight gathers, none like the next
            lump = 0.10 * noise.noise(V(math.cos(a) * 1.3, math.sin(a) * 1.3, z * 2.2 + off))
            f = 1 + deep[k] * wave * (0.75 + 0.8 * u) + lump
            rise = (0.022 * math.sin(3 * a + 1.0) + 0.010 * math.sin(5 * a)) if k > 10 else 0.0
            row.append((math.cos(a) * r * rr * f + lean * z * z, math.sin(a) * r * rr * f * 0.92, z * h + rise))
            shade.append(min(0.75, deep[k] * 5.5) * max(0.0, -wave) + (0.35 if k in (8, 9) else 0.0))
        rows.append(row)
    lid = [(p[0] * 0.50 + lean * 0.4, p[1] * 0.50, h * 0.915) for p in rows[-3]]
    q = loft(rows + [lid], material)
    q["convex_edge"] = True
    dusk = np.zeros(len(q.data.vertices), dtype=np.float32)
    dusk[:len(shade)] = shade
    dusk[len(shade):] = 0.85                                                                                # the dark mouth
    q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", dusk)
    return q


def sack():
    """Full of something heavy: it has sat down, one shoulder hangs, and the two lower corners stick out like ears."""
    body = sack_body(0.255, 0.72, 0.30, 3, lean=0.02)

    def slump(p):
        a = math.atan2(p.y, p.x)
        belly = max(0.0, 1 - ((p.z - 0.17) / 0.20) ** 2)
        k = 1 + 0.07 * belly * (1 + 0.5 * math.cos(a - 0.6))
        ear = max(0.0, 1 - p.z / 0.10) * max(0.0, abs(math.cos(a)) - 0.72) / 0.28
        fold = 0.030 * max(0.0, 1 - abs(p.z - 0.335) / 0.07) * max(0.0, math.cos(a - 0.4))  # the crease where it bends
        q = V(p.x * (k + 0.30 * ear) - math.cos(a) * fold, p.y * k * (1 - 0.10 * ear) - math.sin(a) * fold, p.z)
        bend = max(0.0, p.z - 0.30)
        if p.z > 0.63:  # the collar flops over to one side
            r = 0.55 * 0.140 * (0.75 + (p.z - 0.63) * 2.6) + 0.45 * math.hypot(p.x - 0.02, p.y)
            return V(0.055 + math.cos(a) * r + 0.030 * (p.z - 0.63) * 10, -0.012 + math.sin(a) * r, p.z - (0.045 * math.cos(a - 0.5) + 0.02) * (p.z - 0.63) * 10)
        return V(q.x + 0.12 * bend, q.y - 0.03 * bend, q.z - 0.05 * bend * math.cos(a) * 2 * math.hypot(p.x, p.y) / 0.2 if p.z < 0.60 else q.z)
    deform(body, slump)
    parts = [body]
    parts += coil((0.052, -0.010, 0.612), 0.082, 0.017, 2, sides=10)
    parts += [knot((0.050, -0.104, 0.612), 0.030), rope([(0.05, -0.105, 0.61), (0.070, -0.160, 0.575), (0.062, -0.205, 0.47)], 0.011, 5), rope([(0.045, -0.105, 0.61), (-0.000, -0.155, 0.590), (-0.030, -0.205, 0.52)], 0.011, 5)]
    t = surf(parts[:1])
    parts += sewn(t, -math.pi / 2 - 0.42, 0.215, 0.165, 0.150, "cloth_teal", "rope", 0.10)
    finish("sack", G, parts, smooth=70, ao_dist=0.35)


def bucket():
    parts = staves([(0.132, 0.0), (0.172, 0.30)], 12, 0.018, "plank", 0.04)
    parts += disc_boards(0.128, 0.035, 0.016, 2, "wood", sides=14, bev=0)
    parts += [hoop(0.140, 0.052, 0.028, 0.006, 0.144, 24), hoop(0.160, 0.215, 0.028, 0.006, 0.164, 24)]
    for s in (-1, 1):  # two long ears carry the handle
        parts.append(board((s * 0.166, 0, 0.19), (s * 0.186, 0, 0.365), 0.062, 0.018, "wood", up=(s, 0, 0), cuts=0))
        parts.append(peg((s * 0.190, 0, 0.335), (s, 0, 0), 0.015, 0.012, "metal_iron", 7))
    arc = [(math.cos(t) * 0.196, -math.sin(t) * 0.115, 0.335 + math.sin(t) * 0.115) for t in [math.pi * k / 10 for k in range(11)]]
    parts.append(tube(arc, 0.0085, 6, "metal_iron"))
    parts.append(tube(arc[4:7], 0.019, 8, "wood"))
    finish("bucket", G, parts, ao_dist=0.25)


def bristles(z0, z1, r0, r1, n=18, material="straw", squash=0.55, seed=0, sway=0.25):
    """A bound head of straw: a flared tuft with deep grooves and a ragged lower edge."""
    rng = random.Random(seed)
    jag = [rng.uniform(-0.03, 0.03) for _ in range(n)]
    rows = []
    for f in (0.0, 0.18, 0.42, 0.72, 1.0):
        r = r0 + (r1 - r0) * (f ** 0.8) + 0.02 * math.sin(math.pi * f)
        rows.append([(math.cos(a) * r * (1 + (0.12 if i % 2 else -0.12) * (0.4 + f)), math.sin(a) * r * squash * (1 + (0.12 if i % 2 else -0.12) * (0.4 + f)), z0 + (z1 - z0) * f + (jag[i] if f == 1 else 0))
                     for i, a in enumerate([TAU * i / n for i in range(n)])])
    q = loft(rows, material)
    q["convex_edge"] = True
    _face_attr(q.data, "rnd", 0.0).data.foreach_set("value", np.array([((i % n) * 5 % 7) / 7 for i in range(len(q.data.polygons))], dtype=np.float32))
    if sway:
        set_sway(q, lambda w: sway * max(0, (z0 - w.z) / (z0 - z1)))
    return q


def broom():
    parts = [stick([(0.0, 0, 0.30), (0.012, 0.006, 0.65), (-0.006, 0, 1.0), (0.006, 0.004, 1.38)], 0.018, "wood", 8, 0.015, 0.15, 2, "wood_dark"),
             bristles(0.42, 0.015, 0.040, 0.155, 20, seed=3)]
    parts += coil((0.003, 0, 0.415), 0.036, 0.011, 3, sides=10)
    parts.append(lathe([(0.052, 0.345), (0.066, 0.352), (0.068, 0.372), (0.056, 0.380)], 12, "cloth_coral"))
    parts[-1].matrix_world = Matrix.Diagonal((1, 0.72, 1, 1))
    parts.append(rope([(0.004, 0, 1.33), (0.035, 0, 1.40), (0.010, 0, 1.47), (-0.025, 0, 1.41), (0.004, 0, 1.33)], 0.006, 5, steps=2))
    finish("broom", G, parts, ao_dist=0.25)


# ================================================================== flowers, cloth, wheels
def rosette(at, r, n=5, material="petal_pink", eye="cloth_mustard", normal=(0, 0, 1), cup=0.35, turn=0.0, eye_r=0.27, sway=0.0):
    """Flower cut from tin or paper: n notched petals in one piece and a round eye. What grows is a bloom()."""
    rng = random.Random(int(abs(at[0] * 971 + at[1] * 577 + at[2] * 331) * 100))
    ring = []
    for i in range(n):
        for f, rr in ((0.0, 0.40), (0.24, 0.90), (0.5, 1.0), (0.76, 0.88)):
            a = TAU * (i + f) / n
            rr *= rng.uniform(0.94, 1.04)
            ring.append((math.cos(a) * r * rr, math.sin(a) * r * rr, cup * r * rr ** 1.6 - (0.10 * r if f == 0.5 else 0)))
    m = len(ring)
    verts = ring + [(0, 0, 0.02 * r), (0, 0, -0.24 * r)]
    faces = [(i, (i + 1) % m, m) for i in range(m)] + [((i + 1) % m, i, m + 1) for i in range(m)]
    q = from_mesh("bloom", verts, faces, material)
    metric_uv(q)
    q["convex_edge"] = True
    e = lathe([(eye_r * r, 0.0), (eye_r * r * 0.9, 0.16 * r), (0, 0.24 * r)], 7, eye)
    out = [q, e]
    M = Matrix.Translation(V(*at)) @ V(0, 0, 1).rotation_difference(V(*normal).normalized()).to_matrix().to_4x4() @ Matrix.Rotation(turn or rng.random() * 6, 4, "Z")
    for p in out:
        p.matrix_world = M @ p.matrix_world
        if sway:
            set_sway(p, lambda w: sway)
    return out


def bits(made, scale=0.22):
    """What swlib's flower(), flower_bud(), flower_stalk() and flower_leaf() give, as pieces of this workshop. The picture of leaves
    shows a whole bush: on one single leaf only a corner of it is wanted."""
    out = []
    for slot, verts, faces, kw in made:
        q = from_mesh("bit", verts, faces, slot)
        metric_uv(q)
        if slot.startswith("leaf_"):
            uv = q.data.uv_layers["UVMap"].data
            for d in uv:
                d.uv = d.uv * scale
        _face_attr(q.data, "rnd", kw["rnd"])
        _face_attr(q.data, "edge", kw["edge"])
        if kw.get("sway"):
            q.data.attributes["sway"].data.foreach_set("value", np.array(kw["sway"], dtype=np.float32))
        if any(kw.get("dusk", ())):
            q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(kw["dusk"], dtype=np.float32))
        out.append(q)
    return out


def bloom(at, r, n=5, material="petal_pink", eye="petal_gold", normal=(0, 0, 1), cup=0.35, turn=0.0, sway=0.0, calyx=True, foot=None):
    """A small flower that grows: separate rounded petals, a domed heart, a green cup behind. Cloth flies far in the wind and petals do not, so all of it is petal.
    foot: where its stem leaves the vine."""
    for q in rosette(at, r, n, normal=normal, cup=cup, turn=turn):            # that is what stood here before; its dice are still thrown, so everything after it stays as it was
        bpy.data.objects.remove(q)
    state = random.getstate()
    rng = random.Random(int(abs(at[0] * 971 + at[1] * 577 + at[2] * 331) * 100))
    material = "petal_gold" if material == "cloth_mustard" else material
    made = flower(at, normal, r, rng, material, eye, n, cup, sway, calyx, turn=turn or None)
    if foot is not None:
        made += flower_stalk(foot, V(*at) - V(*normal).normalized() * r * 0.4, rng, 0.0035, 0.12, (sway * 0.6, sway))
    made = bits(made)
    random.setstate(state)
    return made


def planted(c, rim, R, H, leaves, heads, blooms, seed, r=(0.029, 0.036), L=(0.11, 0.17), sway=0.5, low=0.62, buds=0.22, petals=5, wide=0.60):
    """A small plant in a pot: a mound of little leaves that laps over the rim, and small flowers on stems between and above them.
    c: middle of the earth, rim: how wide it is, R, H: how far and how high the flowers reach. low: how steeply the lowest leaves rise, to clear the rim."""
    rng, out = random.Random(seed), []
    for i in range(leaves):
        f = (i + 0.5) / leaves
        a = i * 2.39996 + rng.uniform(-0.25, 0.25)
        rise = 1.38 - (1.38 - low) * f ** 0.8 + rng.uniform(-0.06, 0.12)
        d = V(math.cos(a) * math.cos(rise), math.sin(a) * math.cos(rise), math.sin(rise))
        k = (L[0] + (L[1] - L[0]) * f) * rng.uniform(0.86, 1.12)
        q = rim * (0.12 + 0.60 * f)
        out += flower_leaf((c[0] + math.cos(a) * q, c[1] + math.sin(a) * q, c[2]), d, k, k * wide, rng, V(0, 0, 1), 0.26, 0.10 + 0.42 * f * rng.uniform(0.7, 1.2), (0.0, sway * 0.8))
    for i in range(heads):
        a, q = i * 2.39996 + 0.9, math.sqrt((i + 0.45) / heads)
        look = V(math.cos(a) * q, math.sin(a) * q, 1.05 - 0.72 * q * q).normalized()
        head = V(*c) + V(math.cos(a) * q * R * rng.uniform(0.86, 1.05), math.sin(a) * q * R * rng.uniform(0.86, 1.05), H * (1.02 - 0.62 * q * q) * rng.uniform(0.92, 1.10))
        foot = V(c[0] + math.cos(a) * q * R * 0.30, c[1] + math.sin(a) * q * R * 0.30, c[2])
        size = rng.uniform(*r)
        slot = blooms[0] if len(blooms) == 1 or i % 5 in (0, 2, 3) else blooms[1 + (i // 5) % (len(blooms) - 1)]
        if rng.random() < buds:
            out += flower_bud(head + V(0, 0, 0.012), look + V(0, 0, 0.5), size * 0.75, rng, slot, sway) + flower_stalk(foot, head + V(0, 0, 0.012), rng, 0.0040, 0.10, (0.0, sway))
        else:
            out += flower(head, look, size, rng, slot, "petal_rust" if slot == "petal_gold" else "petal_gold", petals, 0.30, sway, tint=(0.08, 0.92, 0.5)[i % 3])
            out += flower_stalk(foot, head - look * size * 0.40, rng, 0.0045, 0.12, (0.0, sway))
    return bits(out)


def cloth(nx, ny, shape, material="cloth_cream", thick=0.012, sway=None, size=(1, 1), pattern=None):
    """Cloth from shape(u, v). pattern(i, j) -> slot of that cell, for stripes and checks."""
    q = sheet(size[0], size[1], nx, ny, shape, material, 0, sway)
    if pattern:
        cells = [pattern(k % nx, k // nx) for k in range(nx * ny)]
        for m in {c for c in cells if c and c != material}:
            paint(q, m, lambda c, i, m=m: cells[i] == m)
    if thick:
        m = q.modifiers.new("solid", "SOLIDIFY")
        m.thickness, m.offset = thick, 0
        apply(q)
    q["convex_edge"] = True
    return q


def place(parts, at=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    M = Matrix.Translation(V(*at)) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Scale(scale, 4)
    for q in parts:
        q.matrix_world = M @ q.matrix_world
    return parts


def aim(parts, at, d, turn=0.0):
    """Turn parts that were built along +Z so they point along d, and put their origin at `at`."""
    M = Matrix.Translation(V(*at)) @ V(0, 0, 1).rotation_difference(V(*d).normalized()).to_matrix().to_4x4() @ Matrix.Rotation(turn, 4, "Z")
    for q in parts:
        q.matrix_world = M @ q.matrix_world
    return parts


def fewer(parts, **slots):
    """Every slot of a model is one more draw. Pieces too small to miss their own colour borrow a slot the model has anyway:
    fewer(parts, metal_iron="wood_dark")."""
    for q in parts:
        for i, m in enumerate(q.data.materials):
            if m and m.name in slots:
                q.data.materials[i] = mat(slots[m.name])
    return parts


def surf(obs):
    bpy.context.view_layer.update()
    return tree_of(obs)


def patch(t, a, z, w, h, material="cloth_mustard", thread="cloth_cream", axis=(0, 0), far=1.5, stitch=4, lift=0.008, cells=(3, 3)):
    """Patch sewn on a round body that stands around `axis`. a = direction it faces, z = height of its middle."""
    c = V(axis[0], axis[1], 0)

    def on(x, y, out, r=None):
        d = V(math.cos(a + x / R), math.sin(a + x / R), 0)
        return t.ray_cast(c + d * far + V(0, 0, z + y), -d)[0] + d * out
    R = 1.0
    R = (on(0, 0, 0) - c - V(0, 0, z)).length
    q = sheet(w, h, *cells, lambda u, v: on((u - 0.5) * w, (v - 0.5) * h, lift if 0 < u < 1 and 0 < v < 1 else lift * 0.7), material)
    verts, faces = [], []
    for s in range(4):
        for i in range(stitch):
            f = (i + 0.5) / stitch - 0.5
            m = 0.30 / stitch
            for df, dn in ((-m, -0.006), (m, -0.006), (m, 0.006), (-m, 0.006)):
                x, y = (((f + df) * w, -h / 2 + 0.004 + dn), (w / 2 - 0.004 - dn, (f + df) * h), (-(f + df) * w, h / 2 - 0.004 - dn), (-w / 2 + 0.004 + dn, -(f + df) * h))[s]
                verts.append(on(x, y, lift + 0.004))
            faces.append((len(verts) - 4, len(verts) - 3, len(verts) - 2, len(verts) - 1))
    st = from_mesh("stitch", verts, faces, thread)
    metric_uv(st)
    return [q, st]


def sewn(t, a, z, w, h, material="cloth_teal", thread="rope", turn=0.0, far=1.5, stitches=15, seed=4):
    """Patch with rounded corners on a round body, sewn on by hand: every stitch crosses the edge, and no two are alike."""
    rng = random.Random(seed)

    def on(x, y, out):
        x, y = x * math.cos(turn) - y * math.sin(turn), x * math.sin(turn) + y * math.cos(turn)
        d = V(math.cos(a + x / R), math.sin(a + x / R), 0)
        return t.ray_cast(d * far + V(0, 0, z + y), -d)[0] + d * out
    R = 1.0
    R = (on(0, 0, 0) - V(0, 0, z)).length
    edge = lambda f, q=1.0: (q * w / 2 * math.copysign(abs(math.cos(f)) ** 0.42, math.cos(f)), q * h / 2 * math.copysign(abs(math.sin(f)) ** 0.42, math.sin(f)))
    n = 20
    ring = lambda q, out: [on(*edge(TAU * i / n, q), out * (1 + 0.25 * math.sin(i * 2.1))) for i in range(n)]
    verts = ring(1.0, 0.0015) + ring(0.95, 0.0085) + ring(0.55, 0.0110) + [on(0, 0, 0.0115)]
    faces = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(2) for i in range(n)] + [(2 * n + i, 2 * n + (i + 1) % n, 3 * n) for i in range(n)]
    q = from_mesh("patch", verts, faces, material)
    metric_uv(q)
    q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array([0.5] * n + [0.0] * (2 * n + 1), dtype=np.float32))
    verts, faces, line, way = [], [], [V(*edge(TAU * i / 240), 0) for i in range(241)], [0.0]
    for p, r in zip(line, line[1:]):
        way.append(way[-1] + (r - p).length)
    for i in range(stitches):
        f = TAU * float(np.interp(way[-1] * ((i + 0.5 + rng.uniform(-0.2, 0.2)) / stitches), way, range(241))) / 240
        x, y = edge(f)
        e = V(*edge(f + 0.02), 0) - V(*edge(f - 0.02), 0)
        d = V(e.y, -e.x, 0).normalized()                                                                   # straight out over the edge, wherever it is
        d = V(d.x * math.cos(0.45) - d.y * math.sin(0.45), d.x * math.sin(0.45) + d.y * math.cos(0.45), 0) if rng.random() < 0.8 else d
        s, l0, l1, b = V(-d.y, d.x, 0), rng.uniform(0.013, 0.018), rng.uniform(0.010, 0.015), len(verts)
        for l, out in ((-l0, 0.0075), (0.0, 0.0145), (l1, 0.0005)):                                        # in, over the edge, out
            for k in (-1, 0, 1):
                verts.append(on(x + d.x * l + s.x * 0.0042 * k, y + d.y * l + s.y * 0.0042 * k, out + (0.0035 if k == 0 else 0.0)))
        faces += [(b + 3 * k + j, b + 3 * k + 3 + j, b + 3 * k + 4 + j, b + 3 * k + 1 + j) for k in range(2) for j in range(2)]
    st = from_mesh("stitch", verts, faces, thread)
    metric_uv(st)
    return [q, st]


def leaflet(L, W, at=(0, 0, 0), turn=0.0, lift=0.4, droop=0.8, fold=0.25, material="leaf_prop", sway=0.0, wide=(1.0, 0.74), rnd=None):
    """Light leaf for bushes: folded along its middle, both sides, 16 triangles."""
    verts, along = [], []

    def add(v, s, w=0.0, dz=0.0):
        a = lift - droop * v * 0.5
        x, z, y = L * v * math.cos(a), L * v * math.sin(a) + fold * abs(s) * w + dz, s * w * math.cos(fold)
        verts.append((at[0] + x * math.cos(turn) - y * math.sin(turn), at[1] + x * math.sin(turn) + y * math.cos(turn), at[2] + z))
        along.append(v)
    a, b, h = W / 2 * wide[0], W / 2 * wide[1], 0.03 * W + 0.0015
    for v, s, w, dz in ((0, 0, 0, 0), (0.36, 1, a, 0), (0.72, 1, b, 0), (1, 0, 0, 0), (0.72, -1, b, 0), (0.36, -1, a, 0), (0.36, 0, 0, h), (0.72, 0, 0, h), (0.36, 0, 0, -h), (0.72, 0, 0, -h)):
        add(v, s, w, dz)
    q = from_mesh("leaf", verts, [(0, 5, 6), (5, 4, 7, 6), (4, 3, 7), (0, 6, 1), (6, 7, 2, 1), (7, 3, 2), (0, 8, 5), (5, 8, 9, 4), (4, 9, 3), (0, 1, 8), (8, 1, 2, 9), (9, 2, 3)], material)
    metric_uv(q)
    if material.startswith("leaf_"):                                          # the picture shows a whole bush: on one single leaf only a corner of it is wanted
        for d in q.data.uv_layers["UVMap"].data:
            d.uv = d.uv * 0.22
    q["convex_edge"] = True
    if rnd is not None:
        _face_attr(q.data, "rnd", rnd)
    if sway:
        q.data.attributes["sway"].data.foreach_set("value", np.array([sway * v for v in along], dtype=np.float32))
    return q


def rays(r0, r1, n, width, up, material, seed=0, bend=0.0, turn=0.0):
    """A ring of pointed petals in one piece, 6 triangles each."""
    rng = random.Random(seed)
    verts, faces = [], []
    for i in range(n):
        a = TAU * (i + turn) / n + rng.uniform(-0.06, 0.06)
        k = rng.uniform(0.92, 1.08)
        L = (r1 - r0) * k
        d, s = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        z = lambda f: up * L * f - bend * L * f * f
        b = len(verts)
        verts += [d * r0, d * (r0 + L * 0.45) - s * width / 2 + V(0, 0, z(0.45) + 0.12 * width), d * (r0 + L) + V(0, 0, z(1)), d * (r0 + L * 0.45) + s * width / 2 + V(0, 0, z(0.45) + 0.12 * width), d * (r0 + L * 0.5) + V(0, 0, z(0.5))]
        faces += [(b, b + 1, b + 4), (b + 1, b + 2, b + 4), (b + 2, b + 3, b + 4), (b + 3, b, b + 4), (b, b + 3, b + 2, b + 1)]
    q = from_mesh("rays", verts, faces, material)
    metric_uv(q)
    q["convex_edge"] = True
    _face_attr(q.data, "rnd", 0.0).data.foreach_set("value", np.repeat([rng.random() for _ in range(n)], 5).astype(np.float32))
    return q


def grass(spots, seed=0, size=0.16):
    return [tufts(spots, seed, size, 5)]


def wheel(r, width=0.075, spokes=8, felloes=4, seg=5, hub=0.080, hub_w=0.17, deep=0.075, tyre="metal_iron"):
    """Wooden wheel with an iron tyre. Axle along X, centre at the origin."""
    parts = []
    n = felloes * seg
    for f in range(felloes):  # the rim is made of curved pieces, each with its own tint
        rows = []
        for k in range(seg + 1):
            a = TAU * (f * seg + k + (0.06 if k == 0 else -0.06 if k == seg else 0)) / n
            d = V(math.cos(a), math.sin(a), 0)
            z = width / 2
            b = 0.010
            rows.append([d * p + V(0, 0, q) for p, q in ((r - 0.008, -z), (r - 0.008, z), (r - deep + b, z), (r - deep, z - b), (r - deep, -z + b), (r - deep + b, -z))])
        q = loft(rows, "wood")
        q["convex_edge"] = True
        parts.append(q)
    parts.append(hoop(r - 0.006, 0, width * 0.84, 0.012, sides=n, material=tyre))
    for k in range(spokes):
        a = TAU * (k + 0.5) / spokes
        d = V(math.cos(a), math.sin(a), 0)
        parts.append(board(d * hub * 0.7, d * (r - deep + 0.012), 0.052, 0.040, "plank", up=(0, 0, 1), cuts=0, plain=True, w2=0.036, t2=0.032, warp=0.4))
    h = hub_w / 2
    parts.append(lathe([(0, -h), (hub * 0.62, -h), (hub * 0.78, -h * 0.72), (hub, -h * 0.40), (hub, h * 0.40), (hub * 0.78, h * 0.72), (hub * 0.62, h), (0, h)], 12, "wood_dark"))
    parts += [hoop(hub * 0.80, z, 0.022, 0.006, sides=12) for z in (-h * 0.70, h * 0.70)]
    parts.append(lathe([(0.024, h - 0.01), (0.024, h + 0.022), (0, h + 0.030)], 6, "metal_iron"))
    parts.append(lathe([(0.024, -h + 0.01), (0.024, -h - 0.022), (0, -h - 0.030)], 6, "metal_iron"))
    return place(parts, rot=(0, math.pi / 2, 0))


def pot(r, h, material="clay", sides=18, foot=0.64, rim=0.20, wobble=0.02, belly=0.0):
    """Flower pot with a thick rolled rim and earth in it."""
    prof = [(0, 0), (foot * r * 0.94, 0), (foot * r, 0.02 * h)]
    prof += [(r * (foot + (0.93 - foot) * f + belly * math.sin(math.pi * f)), h * (0.02 + (0.98 - rim) * f)) for f in (0.35, 0.70, 1.0)]
    prof += [(r * 1.03, h * (1 - rim)), (r * 1.07, h * (1 - rim * 0.72)), (r * 1.05, h * 0.985), (r * 1.0, h), (r * 0.90, h * 0.985), (r * 0.86, h * 0.86)]
    q = lathe(prof, sides, material, wobble=wobble)
    q["convex_edge"] = True
    return [q, lathe([(r * 0.90, h * 0.87), (r * 0.55, h * 0.915), (0, h * 0.94)], 12, "dirt", wobble=0.12)]


# ================================================================== garden and farm
def teapot(material="glaze_teal"):
    body = lathe([(0, 0.004), (0.055, 0.0), (0.066, 0.006), (0.094, 0.040), (0.101, 0.074), (0.088, 0.112), (0.056, 0.134), (0.050, 0.140), (0, 0.140)], 16, material)
    body["convex_edge"] = True
    lid = lathe([(0.054, 0.136), (0.058, 0.144), (0.040, 0.158), (0.014, 0.166), (0.010, 0.176), (0.018, 0.186), (0.013, 0.198), (0, 0.202)], 14, "glaze_cream")
    spout = tube([p[:3] for p in spline([(0.080, 0, 0.050), (0.128, 0, 0.066), (0.146, 0, 0.108), (0.176, 0, 0.140)], 3)], [0.026 - 0.0016 * k for k in range(10)], 8, material)
    grip = tube([p[:3] for p in spline([(-0.082, 0, 0.108), (-0.130, 0, 0.128), (-0.160, 0, 0.090), (-0.138, 0, 0.044), (-0.088, 0, 0.040)], 3)], 0.0105, 7, material)
    band = lathe([(0.1005, 0.060), (0.1045, 0.067), (0.1045, 0.079), (0.1000, 0.086)], 16, "glaze_cream")
    return [body, lid, spout, grip, band]


def cup(material="glaze_cream"):
    q = lathe([(0, 0.003), (0.024, 0), (0.028, 0.005), (0.040, 0.030), (0.043, 0.062), (0.038, 0.062), (0.034, 0.046)], 12, material)
    q["convex_edge"] = True
    return [q, lathe([(0.0350, 0.050), (0, 0.050)], 12, "leather_tan"), tube([p[:3] for p in spline([(0.038, 0, 0.050), (0.062, 0, 0.050), (0.060, 0, 0.022), (0.034, 0, 0.018)], 3)], 0.0055, 6, material),
            lathe([(0, -0.004), (0.050, -0.002), (0.066, 0.008), (0.060, 0.010), (0, 0.003)], 14, "glaze_teal" if material == "glaze_cream" else "glaze_cream")]


def picnic_set():
    nx, ny, W, D = 14, 12, 1.75, 1.42

    def lay(u, v):
        x, y = (u - 0.5) * W, (v - 0.5) * D
        z = 0.012 + 0.016 * max(0, noise.noise(V(x * 2.6, y * 2.2, 1.3))) + 0.022 * max(0, abs(u - 0.5) * 2 - 0.86) / 0.14 * abs(math.sin(y * 9))
        x += 0.02 * math.sin(y * 5)
        y += 0.02 * math.sin(x * 4.2)
        k = max(0, (u + v) - 1.76) / 0.24  # one corner flipped back
        if k > 0:
            n = V(-W, -D, 0).normalized()
            q = V(x, y, 0) + n * (k * 0.30)
            return (q.x, q.y, z + 0.055 * math.sin(math.pi * min(1, k * 0.85)))
        return (x, y, z)

    def gingham(i, j):
        a, b = i % 4 < 2, j % 4 < 2
        return "cloth_coral" if a and b else "petal_pink" if a or b else "cloth_cream"

    parts = [cloth(nx, ny, lay, "cloth_cream", 0.010, size=(W, D), pattern=gingham)]
    rng = random.Random(4)
    verts, faces = [], []
    for u in (0, 1):  # fringe
        for i in range(14):
            v = 0.035 + 0.93 * i / 13
            if u and v > 0.72:
                continue
            a, c = V(*lay(u, v - 0.016)), V(*lay(u, v + 0.016))
            o = V(-1 if u == 0 else 1, rng.uniform(-0.25, 0.25), 0) * 0.058
            low = V(0, 0, 0.005)
            q = [a, c, V(c.x, c.y, 0) + o * 1.05 + low - V(0, 0.004, 0), V(a.x, a.y, 0) + o + low + V(0, 0.004, 0)]
            k = len(verts)
            verts += [p + V(0, 0, 0.004) for p in q] + [p - V(0, 0, 0.004) for p in q]
            f = [(0, 1, 2, 3), (7, 6, 5, 4), (1, 0, 4, 5), (2, 1, 5, 6), (3, 2, 6, 7)]
            faces += [tuple(k + j for j in (t if u == 0 else reversed(t))) for t in f]
    q = from_mesh("fringe", verts, faces, "cloth_cream")
    metric_uv(q)
    parts.append(q)
    b = basket((0, 0, 0), 0.205, 0.20, 18, 4, sx=1.35)
    loaf = ball(0.085, (0.06, 0.02, 0.225), (1.9, 0.85, 0.75), "roof_straw", 2, 0.10, 3.0, 3, rot=(0, -0.25, 0.4))
    t = surf([loaf])
    cuts = []
    for d in (-0.082, -0.028, 0.026, 0.080):  # slashes in the crust
        c, e = V(0.06 + math.cos(0.4) * d, 0.02 + math.sin(0.4) * d, 0), V(math.cos(1.25), math.sin(1.25), 0) * 0.036
        line = [t.ray_cast(c + e * k + V(0, 0, 1), V(0, 0, -1))[0] + V(0, 0, 0.001) for k in (-1, -0.4, 0.4, 1)]
        cuts.append(tube(line, [0.003, 0.009, 0.009, 0.003], 5, "cloth_cream", flat=0.6))

    def napkin(u, v):  # hangs over the front rim
        x, t = (u - 0.5) * 0.30, v
        over = max(0, t - 0.42)
        y = -0.02 - 0.42 * min(t, 0.50) - 0.025 * math.sin(u * 9) * over * 2
        return (x * (1 + 0.25 * over) - 0.06, y - 0.03 * min(1, over * 8), 0.226 + 0.025 * math.sin(u * 7) * (1 - t) - 0.30 * over + 0.012)
    b += [loaf] + cuts + [cloth(6, 7, napkin, "cloth_mustard", 0.007, pattern=lambda i, j: "cloth_cream" if j in (5,) else None)]
    b += fruit((-0.15, 0.05, 0.215), 0.052, "fruit_red", 1) + fruit((-0.13, -0.06, 0.210), 0.050, "leaf_prop", 3)
    parts += place(b, (-0.36, 0.26, 0.028), (0, 0, 0.25))
    parts += place(teapot(), (0.24, 0.10, 0.028), (0, 0, -0.5))
    parts += place(cup(), (0.06, -0.24, 0.032), (0, 0, 2.2)) + place(cup("glaze_teal"), (0.45, -0.20, 0.032), (0, 0, -0.7))
    plate = lathe([(0, 0.004), (0.060, 0.004), (0.098, 0.018), (0.104, 0.016), (0.070, -0.004), (0, -0.004)], 18, "glaze_cream")
    buns = [ball(0.036, (math.cos(a) * 0.036, math.sin(a) * 0.036, 0.026), (1, 1, 0.66), "roof_straw", 2, 0.06, 2, i) for i, a in enumerate((0.4, 2.5, 4.6))]
    for q in buns:
        q["convex_edge"] = True
    parts += place([plate] + buns, (-0.36, -0.30, 0.032))
    finish("picnic_set", G, parts, smooth=50, ao_dist=0.35, views=[(-32, 30), (0, 20), (90, 20), (148, 48)], person=False)


def flower_pot_a():  # terracotta, a round bush of small pink and white flowers
    parts = pot(0.170, 0.30, "clay", 18)
    parts += [lathe([(0.129, 0.095), (0.136, 0.100), (0.141, 0.118), (0.136, 0.125)], 18, "glaze_cream")]
    parts += planted((0, 0, 0.270), 0.146, 0.200, 0.215, 54, 19, ("petal_pink", "petal_white"), 5)
    finish("flower_pot_a", G, parts, smooth=55, ao_dist=0.25)


def flower_pot_b():  # wide glazed bowl, trailing plant with small yellow flowers
    parts = pot(0.255, 0.215, "glaze_teal", 20, foot=0.55, rim=0.17, belly=0.06)
    parts += planted((0, 0, 0.190), 0.222, 0.265, 0.160, 72, 16, ("petal_gold",), 7, L=(0.10, 0.155), low=0.50, buds=0.15)
    rng, made = random.Random(2), []
    for i in range(6):  # shoots that hang over the rim
        a = i * TAU / 6 + 0.35 + rng.uniform(-0.25, 0.25)
        d = V(math.cos(a), math.sin(a), 0)
        drop = rng.uniform(0.02, 0.16)
        pts = [V(*p[:3]) for p in spline([d * 0.10 + V(0, 0, 0.20), d * 0.22 + V(0, 0, 0.262), d * 0.315 + V(0, 0, 0.215), d * 0.330 + V(0, 0, 0.215 - drop * 0.7)], 2)]
        shoot = tube(pts, [0.0060, 0.0058, 0.0055, 0.0052, 0.0048, 0.0042, 0.0036][:len(pts)] if len(pts) <= 7 else 0.005, 4, "leaf_prop")
        set_sway(shoot, lambda w, d=d: 0.32 * max(0.0, min(1.0, (w.dot(d) - 0.20) / 0.13)))
        parts.append(shoot)
        for k in range(5):  # leaves left and right of it, smaller toward its end
            f = 0.30 + 0.16 * k
            i0 = min(len(pts) - 2, int(f * (len(pts) - 1)))
            p = pts[i0].lerp(pts[i0 + 1], f * (len(pts) - 1) - i0)
            out = 0.32 * max(0.0, min(1.0, (p.dot(d) - 0.20) / 0.13))
            b = a + (1.15 if k % 2 else -1.15) + rng.uniform(-0.2, 0.2)
            made += flower_leaf(p, (math.cos(b), math.sin(b), 0.30), 0.078 - 0.006 * k, 0.046 - 0.003 * k, rng, V(0, 0, 1), 0.25, 0.30, (out / LEAF_SWAY, out / LEAF_SWAY + 0.1))
        made += flower(pts[-1] + d * 0.014 + V(0, 0, 0.002), d + V(0, 0, 0.45), rng.uniform(0.028, 0.034), rng, "petal_gold", "petal_rust", 5, 0.35, 0.32 / LEAF_SWAY, tint=rng.random())
        p = pts[len(pts) // 2 + 1]
        made += flower(p + V(0, 0, 0.022), d * 0.5 + V(0, 0, 1), rng.uniform(0.026, 0.031), rng, "petal_gold", "petal_rust", 5, 0.32, 0.25, tint=rng.random())
    parts += bits(made)
    finish("flower_pot_b", G, parts, smooth=55, ao_dist=0.25)


def sunflower(at, h, lean, r, seed, face):
    """One stalk with its head turned toward `face`."""
    rng = random.Random(seed)
    c = V(*at)
    tip = c + V(lean[0], lean[1], h)
    n = V(*face).normalized()
    neck = tip - n * 0.035 + V(0, 0, 0.012)
    pts = [p[:3] for p in spline([c, c.lerp(tip, 0.5) + V(-lean[0] * 0.25, 0.012, 0), tip + V(0, 0.02, -0.055), neck], 3)]
    parts = [tube(pts, [0.017 - 0.0006 * k for k in range(len(pts))], 6, "leaf_prop")]
    metric_uv(parts[0])
    for d in parts[0].data.uv_layers["UVMap"].data:
        d.uv = d.uv * 0.22
    for i, f in enumerate((0.26, 0.42, 0.58, 0.72)):
        p = c.lerp(tip, f)
        parts.append(leaflet(0.215 - 0.11 * f, 0.150 - 0.07 * f, p, seed * 1.7 + i * 2.5, 0.60, 1.4, 0.25, sway=0.30))
    head, eye = [], []
    for ring, (many, r1, up, w) in enumerate(((15, 1.04, 0.10, 0.155), (13, 0.88, 0.30, 0.150))):    # two rows of petals, each one hollow along its middle and bent at its tip
        verts, faces, dusk = [], [], []
        for i in range(many):
            a = TAU * (i + 0.5 * ring) / many + rng.uniform(-0.07, 0.07)
            k, tilt = rng.uniform(0.90, 1.07) * r, rng.uniform(-0.05, 0.07)
            d, q = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
            at = lambda f, side, dz: d * (k * f) + q * (k * w * side) + V(0, 0, k * (up * (f - 0.4) / 0.6 + tilt * f * f + dz))
            m = len(verts)
            verts += [at(0.40, 0, 0), at(0.62, 1, 0.045), at(0.62, 0, 0), at(0.62, -1, 0.045), at(0.82, 0.66, 0.03), at(0.82, -0.66, 0.03), at(r1 * 1.06, 0, -0.05)]
            faces += [(m, m + 1, m + 2), (m, m + 2, m + 3), (m + 2, m + 1, m + 4, m + 6), (m + 3, m + 2, m + 6, m + 5)]
            dusk += [0.62, 0.25, 0.32, 0.25, 0.05, 0.05, 0.0]
        head += [("petal_gold", verts, faces, dict(rnd=0.35 + 0.5 * ring, edge=0.7, sway=[0.0, 0.05, 0.05, 0.05, 0.10, 0.10, 0.14] * many, dusk=dusk))]
    n_ = 14                                                                # the disc: a dark ring of seeds, a paler middle, knobbly
    prof = [(0.45, 0.02, 0.55), (0.47, 0.10, 0.35), (0.38, 0.185, 0.15), (0.24, 0.20, 0.72), (0.12, 0.165, 0.60)]
    for q_, z, dk in prof:
        for i in range(n_):
            a = TAU * (i + 0.5 * (prof.index((q_, z, dk)) % 2)) / n_
            bump = 1 + (0.035 if i % 2 else -0.035)
            eye.append((V(math.cos(a) * r * q_ * bump, math.sin(a) * r * q_ * bump, r * z), dk + (0.14 if i % 2 else 0.0)))
    eye.append((V(0, 0, r * 0.15), 0.5))
    faces = [(j * n_ + i, j * n_ + (i + 1) % n_, (j + 1) * n_ + (i + 1) % n_, (j + 1) * n_ + i) for j in range(len(prof) - 1) for i in range(n_)]
    faces += [((len(prof) - 1) * n_ + i, (len(prof) - 1) * n_ + (i + 1) % n_, len(prof) * n_) for i in range(n_)]
    head += [("bark", [v for v, _ in eye], faces, dict(rnd=0.2, edge=0.0, dusk=[min(0.9, e) for _, e in eye]))]
    head = bits(head)
    cup = lathe([(r * 0.54, 0.004), (r * 0.30, -0.030), (0, -0.040)], 9, "leaf_prop")
    M = Matrix.Translation(tip) @ V(0, 0, 1).rotation_difference(n).to_matrix().to_4x4()
    for q in head + [cup]:
        q.matrix_world = M @ q.matrix_world
    return parts + head + [cup]


def flower_pot_c():  # half barrel with three sunflowers
    parts = staves([(0.165, 0.0), (0.198, 0.13), (0.205, 0.27)], 12, 0.020, "wood", 0.04)
    parts += [hoop(0.174, 0.045, 0.030, 0.007, 0.182, 24), hoop(0.2025, 0.205, 0.030, 0.007, 0.2045, 24)]
    parts.append(lathe([(0.187, 0.235), (0.10, 0.250), (0, 0.255)], 12, "dirt", wobble=0.12))
    parts += sunflower((0.02, 0.05, 0.24), 0.86, (0.03, 0.02), 0.150, 1, (0.15, -1, 0.38))
    parts += sunflower((-0.09, -0.02, 0.24), 0.60, (-0.10, -0.03), 0.128, 2, (-0.45, -1, 0.45))
    parts += sunflower((0.09, -0.05, 0.24), 0.40, (0.10, -0.05), 0.115, 3, (0.50, -1, 0.60))
    finish("flower_pot_c", G, parts, smooth=55, ao_dist=0.25)


def cart():
    R = 0.46
    parts = [board((-0.60, 0, R), (0.60, 0, R), 0.10, 0.10, "wood_dark", cuts=0)]
    for s in (-1, 1):  # long shafts sweep up to the grips
        x = s * 0.40
        q = board((x, 0.86, 0.565), (x, -1.70, 0.565), 0.075, 0.085, "wood_dark", cuts=7, w2=0.060, t2=0.060, warp=0.3)
        deform(q, lambda p: V(p.x * (1 - 0.10 * max(0, (-p.y - 0.85) / 0.85)), p.y, p.z + 0.16 * max(0, (-p.y - 0.70)) ** 1.5))
        parts.append(q)
        parts.append(stick([(s * 0.363, -1.66, 0.722), (s * 0.360, -1.76, 0.742), (s * 0.360, -1.86, 0.752)], 0.030, "wood", 8, 0.034))
        for y in (-0.70, 0.0, 0.70):  # stakes
            parts.append(board((s * 0.500, y, 0.53), (s * 0.565, y, 1.02), 0.060, 0.045, "wood_dark", up=(1, 0, 0), cuts=0))
        for k, z in enumerate((0.735, 0.895)):
            off = 0.500 + (z - 0.60) * 0.135
            parts.append(board((s * (off - 0.036), -0.80, z), (s * (off - 0.036), 0.80, z), 0.145, 0.028, "plank", up=(1, 0, 0.13 * s), cuts=2))
        parts.append(peg((s * 0.40, -0.02, 0.62), (0, 0, 1), 0.016, 0.012, "metal_iron"))
        parts.append(box((0.10, 0.20, 0.075), at=(s * 0.40, 0, 0.510), material="wood", bev=0.012, seg=1))
    for i in range(6):
        x = -0.41 + i * 0.164
        parts.append(board((x, -0.82, 0.622), (x, 0.82, 0.622), 0.156, 0.030, "plank", cuts=1))
    for y in (-0.62, 0.62):
        parts.append(board((-0.50, y, 0.580), (0.50, y, 0.580), 0.075, 0.050, "wood", cuts=0))
    for y, tilt in ((-0.795, -0.10), (0.795, 0.10)):  # front and tail board
        for z in (0.735, 0.885):
            parts.append(board((-0.475, y + tilt * (z - 0.6), z), (0.475, y + tilt * (z - 0.6), z), 0.140, 0.028, "plank", up=(0, 1, 0), cuts=1))
    parts.append(stick([(0.0, -0.92, 0.58), (0.0, -0.98, 0.30), (0.0, -1.03, 0.0)], 0.030, "wood", 7, 0.026))
    parts.append(stick([(-0.40, -0.92, 0.585), (0, -0.92, 0.590), (0.40, -0.92, 0.585)], 0.026, "wood", 7))
    parts += coil((-0.40, -0.92, 0.585), 0.062, 0.014, 2, "y", 6) + coil((0.40, -0.92, 0.585), 0.062, 0.014, 2, "y", 6)
    hay = ball(0.46, (0.02, 0.22, 0.66), (0.92, 1.10, 0.42), "straw", 3, 0.28, 2.4, 5)
    deform(hay, lambda p: V(max(-0.46, min(0.46, p.x)), max(-0.74, min(0.74, p.y)), max(0.63, p.z)))
    parts.append(hay)
    rng = random.Random(3)
    for i in range(16):  # loose stalks
        a, q = rng.uniform(0, 6), rng.uniform(0.05, 0.36)
        p = V(math.cos(a) * q, 0.22 + math.sin(a) * q * 1.3, 0.80 - q * 0.30)
        d = V(math.cos(a + 0.6), math.sin(a + 0.6), rng.uniform(0.1, 0.9)).normalized() * rng.uniform(0.08, 0.16)
        parts.append(tube([p - d * 0.4, p + d * 0.5, p + d + V(0, 0, -0.02)], [0.009, 0.007, 0.003], 4, "straw"))
    kids = {}
    for s, nm in ((1, "wheel_l"), (-1, "wheel_r")):
        kids[nm] = dict(parts=fewer(place(wheel(R, 0.080, 8), (s * 0.68, 0, R)), plank="wood", wood_dark="wood"), pivot=(s * 0.68, 0, R))
    finish("cart", G, fewer(parts, metal_iron="wood_dark"), children=kids, ao_dist=0.8)


def wheelbarrow():
    parts = []
    for s in (-1, 1):  # two long poles carry everything
        q = stick([(s * 0.085, -0.74, 0.235), (s * 0.170, -0.30, 0.335), (s * 0.235, 0.15, 0.430), (s * 0.275, 0.52, 0.520), (s * 0.285, 0.80, 0.565)], 0.032, "wood_dark", 8, 0.030, 0.10, s)
        parts.append(q)
        parts.append(stick([(s * 0.283, 0.72, 0.556), (s * 0.288, 0.90, 0.575)], 0.037, "leather_tan", 8, 0.035))
        parts.append(board((s * 0.232, 0.26, 0.47), (s * 0.275, 0.33, 0.0), 0.065, 0.050, "wood", up=(0, 1, 0), cuts=0))
        parts.append(board((s * 0.175, -0.20, 0.365), (s * 0.268, 0.300, 0.115), 0.045, 0.030, "wood", up=(1, 0, 0), cuts=0))
    parts.append(board((-0.275, 0.315, 0.14), (0.275, 0.315, 0.14), 0.050, 0.035, "wood", up=(0, 1, 0), cuts=0))
    parts.append(stick([(-0.12, -0.70, 0.225), (0.12, -0.70, 0.225)], 0.022, "metal_iron", 7))
    parts += place(wheel(0.225, 0.055, 6, 3, 5, 0.050, 0.11, 0.050), (0, -0.70, 0.225))

    def side(x0, y0, z0, x1, y1, z1, n):  # one wall of the tray from three boards lying on each other
        out = []
        for k in range(3):
            f = (k + 0.5) / 3
            a, b = V(*x0).lerp(V(*x1), f), V(*y0).lerp(V(*y1), f)
            out.append(board(a, b, (V(*x1) - V(*x0)).length / 3 - 0.004, 0.026, "plank", up=n, cuts=0))
        return out

    B = [(-0.165, -0.28, 0.375), (0.165, -0.28, 0.375), (0.225, 0.36, 0.500), (-0.225, 0.36, 0.500)]
    T = [(-0.270, -0.50, 0.640), (0.270, -0.50, 0.640), (0.330, 0.46, 0.745), (-0.330, 0.46, 0.745)]
    for i, n in enumerate(((0, -1, -0.8), (1, 0, -0.4), (0, 1, -0.4), (-1, 0, -0.4))):
        j = (i + 1) % 4
        out = []
        for k in range(3):
            lo, hi = (k + 0.0) / 3, (k + 1.0) / 3
            f = (lo + hi) / 2
            a, b = V(*B[i]).lerp(V(*T[i]), f), V(*B[j]).lerp(V(*T[j]), f)
            w = (V(*T[i]) - V(*B[i])).length / 3
            e = (b - a).normalized() * 0.012
            up = (V(*T[i]) + V(*T[j]) - V(*B[i]) - V(*B[j])).cross(b - a)
            up = up if up.dot(V(*n)) > 0 else -up
            out.append(board(a - e, b + e, w * 0.93, 0.026, "plank", up=up, cuts=0))
        parts += out
    parts.append(prism([(-0.19, -0.30), (0.19, -0.30), (0.25, 0.37), (-0.25, 0.37)], 0.026, (0, 0, 0.42), (math.radians(-79), 0, 0), "plank", 0.006, 1))
    soil = ball(0.30, (0, -0.02, 0.595), (0.95, 1.40, 0.48), "dirt", 3, 0.22, 3.0, 2, rot=(0.11, 0, 0))

    def fit(p):  # stay inside the sloping walls
        y = max(-0.40, min(0.37, p.y))
        lo, hi = 0.375 + 0.195 * (y + 0.28), 0.640 + 0.109 * (y + 0.50)
        z = max(lo + 0.06, p.z)
        f = min(1.0, (z - lo) / (hi - lo))
        half = (0.165 + 0.094 * (y + 0.28)) * (1 - f) + (0.270 + 0.0625 * (y + 0.50)) * f - 0.022
        front = -0.28 - 0.22 * f + 0.02
        return V(max(-half, min(half, p.x)), max(front, y), z)
    deform(soil, fit)
    parts.append(soil)
    for i, (x, y, z) in enumerate(((-0.12, -0.20, 0.705), (0.10, -0.12, 0.722), (-0.06, 0.12, 0.735))):  # seedlings
        for k in range(4):
            parts.append(leaflet(0.135, 0.075, (x, y, z), k * TAU / 4 + i, 1.0, 1.1, 0.3, sway=0.3))
        parts.append(leaflet(0.10, 0.055, (x, y, z), i * 2, 1.45, 0.4, 0.3, sway=0.3))
    spade = [stick([(0, 0, 0.16), (0, 0, 0.42)], 0.015, "wood", 7, 0.014), stick([(-0.055, 0, 0.43), (0.055, 0, 0.43)], 0.016, "leather_tan", 7),
             prism([(-0.052, 0.17), (0.052, 0.17), (0.056, 0.04), (0, -0.05), (-0.056, 0.04)], 0.012, (0, 0, 0), (0, 0, 0), "metal_iron", 0.003, 1)]
    parts += place(spade, (0.13, 0.19, 0.685), (-0.35, 0.30, 0.5))
    finish("wheelbarrow", G, parts, ao_dist=0.5)


def thatch(rows, n, seed, material="straw", jag=0.07, groove=0.05, tint=7):
    """Skirts of straw lying on each other like tiles. rows = [(r_top, z_top, r_low, z_low)]."""
    out = []
    rng = random.Random(seed)
    for k, (r0, z0, r1, z1) in enumerate(rows):
        sect = []
        cut = [rng.uniform(-jag, jag) for _ in range(n)]
        turn = rng.random()
        for f, bulge in ((0.0, 0.0), (0.55, 0.05), (1.0, 0.0), (1.02, -0.09)):
            ring = []
            for i in range(n):
                a = TAU * (i + turn) / n
                r = (r0 + (r1 - r0) * f + bulge * r1) * (1 + (groove if i % 2 else -groove) * (0.3 + 0.7 * min(1, f)) + 0.05 * noise.noise(V(math.cos(a) * 1.4 + k, math.sin(a) * 1.4, seed)))
                ring.append((math.cos(a) * r, math.sin(a) * r, max(0.0, z0 + (z1 - z0) * f + (cut[i] if f >= 1 else 0) + (0.03 if f > 1 else 0))))
            sect.append(ring)
        q = loft(sect, material, caps=(False, False))
        if sum(p.normal.dot(V(p.center.x, p.center.y, 0.2)) for p in list(q.data.polygons)[:2 * n]) < 0:
            q.data.flip_normals()
        q["convex_edge"] = True
        _face_attr(q.data, "rnd", 0.0).data.foreach_set("value", np.array([((i % n) * 3 + k * 2) % tint / tint for i in range(len(q.data.polygons))], dtype=np.float32))
        out.append(q)
    return out


def pitchfork(L=1.35):
    parts = [stick([(0, 0, 0.30), (0.008, 0, 0.75), (0, 0.006, L)], 0.017, "wood", 7, 0.015, 0.1, 4)]
    parts.append(stick([(0, 0, 0.27), (0, 0, 0.40)], 0.021, "metal_iron", 7, 0.020))
    parts.append(tube([p[:3] for p in spline([(-0.10, -0.045, 0.0), (-0.105, 0.0, 0.16), (-0.07, 0, 0.255), (0, 0, 0.28), (0.07, 0, 0.255), (0.105, 0.0, 0.16), (0.10, -0.045, 0.0)], 2)], [0.006, 0.008, 0.010, 0.011, 0.012, 0.012, 0.012, 0.012, 0.012, 0.011, 0.010, 0.008, 0.006], 6, "metal_iron"))
    parts.append(tube([(0, 0, 0.28), (0, 0.0, 0.16), (0, -0.045, 0.0)], [0.012, 0.010, 0.006], 6, "metal_iron"))
    return parts


class Locks:
    """Wisps of hay in one mesh. Every one grows out of the heap, lifts off a little and ends in one or two points; the picture of the straw runs down
    along it, and its own layer of stalks ends where the wisp ends."""
    ENDS = (0.733 / 0.9, 0.482 / 0.9, 0.226 / 0.9)                                                         # where the layers of the straw picture have their lower edge

    def __init__(self, seed):
        self.rng = random.Random(seed)
        self.v, self.f, self.uv, self.rnd, self.dusk, self.edge, self.sway = [], [], [], [], [], [], []

    def lock(self, put, W, L, lift=0.05, root=-0.012, dark=0.10, sway=0.10, tone=None, turn=0.45, fork=None):
        """put(across in metres, 0..1 from root to end, height above the heap) -> point. fork: two ends of different length instead of one."""
        rng, b = self.rng, len(self.v)
        lean, u0, v0 = rng.uniform(-turn, turn) * L, rng.uniform(0, 5), rng.choice(self.ENDS)
        fork = rng.random() < 0.6 if fork is None else fork
        up, m = lift * rng.uniform(0.7, 1.35), rng.uniform(0.40, 0.55)
        if fork:
            ends = [(-rng.uniform(0.18, 0.42), rng.uniform(0.80, 1.0)), (rng.uniform(0.18, 0.42), rng.uniform(0.80, 1.0))]
        else:
            ends = [(rng.uniform(-0.18, 0.18), 1.0)]
        pts = [(-0.34, 0.0, root), (0.34, 0.0, root), (-0.50, m, up * 0.18), (0.0, m + 0.06, up * 0.45 + W * 0.10), (0.50, m, up * 0.18)] + [(x, t, up) for x, t in ends]
        for i, (x, t, h) in enumerate(pts):
            self.v.append(put(x * W + lean * t * t, t, h))
            self.uv.append((u0 + x * W, v0 + (1 - t) * L))
            self.dusk.append(dark if i < 2 else 0.0)
            self.sway.append(sway if i > 4 else 0.0)
        f = [(0, 2, 3), (0, 3, 1), (1, 3, 4)] + ([(2, 5, 3), (3, 6, 4)] if fork else [(2, 5, 3), (3, 5, 4)])
        self.f += [tuple(b + i for i in q) for q in f]
        tone = rng.uniform(0.30, 0.90) if tone is None else tone
        self.rnd += [tone] * len(f)
        self.edge += [0.0] * 3 + [0.30] * 2

    def done(self, material="straw", both=False):
        if both:                                                                                          # they stand free: straw is drawn from the front only, so they get a back of their own
            n = len(self.v)
            self.f += [tuple(n + i for i in f[::-1]) for f in self.f]
            for q in (self.v, self.uv, self.dusk, self.sway, self.rnd, self.edge):
                q += list(q)
        q = from_mesh("locks", self.v, self.f, material, [self.uv[i] for f in self.f for i in f])
        me = q.data
        half = list(me.polygons)[:len(me.polygons) // 2] if both else me.polygons
        out = sum(p.normal.dot(p.center - V(0, 0, 0.5)) * p.area for p in half)
        if out < 0:
            me.flip_normals()
        me.attributes["rnd"].data.foreach_set("value", np.array(self.rnd, dtype=np.float32))
        me.attributes["edge"].data.foreach_set("value", np.array(self.edge, dtype=np.float32))
        me.attributes["sway"].data.foreach_set("value", np.array(self.sway, dtype=np.float32))
        me.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(self.dusk, dtype=np.float32))
        return q


def stalk(a, d, L, r=0.0055, bend=0.0, tone=0.8, sway=0.2):
    """One loose straw, thick enough to be seen from a few steps away."""
    d = V(*d).normalized()
    line = [V(*a), V(*a) + d * L * 0.55 + V(0, 0, bend * 0.4), V(*a) + d * L + V(0, 0, -bend)]
    q = tube(line if bend > 0.02 else line[::2], [r, r * 0.9, r * 0.45] if bend > 0.02 else [r, r * 0.6], 3, "straw", caps=False)
    _face_attr(q.data, "rnd", tone)
    set_sway(q, lambda w: sway * min(1.0, (w - V(*a)).length / L))
    return q


def haystack():
    """Hay heaped round a pole and combed down with a rake, bound under the tip of the pole. The goats have eaten the foot away, and somebody has pulled
    an armful out of the front, just about as wide as a person who wants a nap. The fork leans where it was left."""
    prof = [(0.0, 0.745), (0.14, 0.795), (0.38, 0.848), (0.66, 0.795), (0.94, 0.680), (1.20, 0.530), (1.42, 0.375), (1.60, 0.225), (1.74, 0.110), (1.81, 0.048)]
    zs, rs = [p[0] for p in prof], [p[1] for p in prof]

    def heap(a, z, h=0.0):
        r = float(np.interp(z, zs, rs))
        r *= 1 + 0.13 * noise.noise(V(math.cos(a) * 1.25 + 3, math.sin(a) * 1.25, z * 1.5 + 4)) * min(1.0, r / 0.3)
        w = abs((a + 1.95 + math.pi) % TAU - math.pi)                                                      # the hollow in front
        r *= 1 - 0.30 * max(0.0, 1 - (w / 0.72) ** 2) * max(0.0, 1 - ((z - 0.42) / 0.52) ** 2)
        slope = (float(np.interp(z + 0.05, zs, rs)) - float(np.interp(z - 0.05, zs, rs))) / 0.10
        n = V(math.cos(a), math.sin(a), -slope).normalized()
        p = V(math.cos(a) * r, math.sin(a) * r, z) + n * h
        return V(p.x + 0.030 * p.z ** 2, p.y + 0.02 * p.z, max(0.0, p.z))
    n, tall = 24, [0.0, 0.10, 0.24, 0.42, 0.62, 0.82, 1.02, 1.22, 1.42, 1.60, 1.74, 1.81]
    verts, uv, long = [], [], [0.0]
    for z0, z1 in zip(tall, tall[1:]):
        long.append(long[-1] + math.hypot(z1 - z0, float(np.interp(z1, zs, rs)) - float(np.interp(z0, zs, rs))))
    for z in tall:
        verts += [heap(TAU * i / n, z) for i in range(n)]
    faces = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(len(tall) - 1) for i in range(n)]
    for k in range(len(tall) - 1):
        for i in range(n):
            uv += [(4 / 0.9 * u / n, long[q]) for u, q in ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))]
    body = from_mesh("heap", verts, faces, "straw", uv)
    body.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array([0.45 * max(0.0, 1 - tall[i // n] / 0.24) for i in range(len(verts))], dtype=np.float32))
    parts = [body]
    rng, hay = random.Random(8), Locks(17)
    ends, count = np.linspace(0.03, 1.56, 60), 290                                                        # combed down, lock over lock, from the foot to the tip; no rows
    share = np.cumsum([float(np.interp(z + 0.12, zs, rs)) for z in ends])
    for i in range(count):
        z0 = float(np.interp((i + 0.5) / count, share / share[-1], ends)) + rng.uniform(-0.06, 0.06)
        a = i * 2.39996 + rng.uniform(-0.20, 0.20)
        r, L = float(np.interp(z0 + 0.12, zs, rs)), rng.uniform(0.30, 0.58)
        rise = L * (0.94 if z0 < 0.6 else 0.80)

        def put(x, t, h, a=a, z0=z0, rise=rise):
            z = max(0.012, z0) + rise * (1 - t)
            return heap(a + x / max(0.11, float(np.interp(z, zs, rs))), min(1.80, z), h)
        hay.lock(put, rng.uniform(0.075, 0.150) * min(1.0, 0.55 + r), L, rng.uniform(0.016, 0.046), turn=0.22)
    for i in range(72):                                                                                   # what has slipped down lies round the foot
        a = TAU * (i + rng.uniform(-0.45, 0.45)) / 36
        r0, L = 0.71 + rng.uniform(-0.03, 0.03), rng.uniform(0.17, 0.32) if i < 36 else rng.uniform(0.10, 0.21)

        def flat(x, t, h, a=a, r0=r0, L=L):
            c = V(math.cos(a), math.sin(a), 0)
            return c * (r0 + L * t) + V(-c.y, c.x, 0) * x + V(0, 0, max(0.004, 0.085 * max(0.0, 1 - t) ** 1.5 + h * 0.55))
        hay.lock(flat, rng.uniform(0.11, 0.19), L, 0.040, 0.01, dark=0.35, sway=0.0, turn=0.8)
    c = V(math.cos(-1.95), math.sin(-1.95), 0) * 0.83                                                      # the armful somebody has pulled out
    for i in range(34):
        a = TAU * (i + rng.uniform(-0.45, 0.45)) / 17
        far = rng.uniform(0.82, 1.0) if i < 17 else rng.uniform(0.55, 0.78)

        def pile(x, t, h, a=a, far=far):
            d = V(math.cos(a), math.sin(a), 0)
            return c + d * (0.265 * t * far - 0.030) + V(-d.y, d.x, 0) * x * (0.45 + 0.55 * t) + V(0, 0, max(0.004, 0.130 * (1 - max(0.0, t * far) ** 1.6) + h * 0.6 + (0.0 if far > 0.8 else 0.018)))
        hay.lock(pile, rng.uniform(0.11, 0.17), 0.24, 0.034, 0.0, dark=0.05, sway=0.0, turn=0.8)
    parts.append(hay.done())
    parts.append(stick([(0.092, 0.034, 1.62), (0.104, 0.036, 1.80), (0.112, 0.040, 1.98)], 0.027, "wood", 7, 0.019, 0.15, 2))
    tip = heap(0.0, 1.81) - V(0.048, 0, 0)
    parts += coil((tip.x, tip.y, 1.800), 0.060, 0.020, 2, sides=9, material="straw", tilt=0.10)            # a twist of straw holds it together
    top = Locks(23)                                                                                       # above it the ends stand up like a tuft of hair
    for i in range(12):
        a, wide, high = TAU * (i + rng.uniform(-0.25, 0.25)) / (7 if i < 7 else 5), rng.uniform(0.75, 1.2) * (1.0 if i < 7 else 0.45), rng.uniform(0.10, 0.17) + (0.0 if i < 7 else 0.035)

        def up(x, t, h, a=a, wide=wide, high=high):
            d = V(math.cos(a), math.sin(a), 0)
            return tip + V(0, 0, -0.018 + high * t * (1.15 - 0.25 * t * wide)) + d * (0.040 + 0.080 * wide * t ** 1.5 + h * 0.4) + V(-d.y, d.x, 0) * x * (0.7 + 0.5 * t)
        top.lock(up, 0.095, 0.17, 0.02, 0.0, dark=0.45, sway=0.30, turn=0.25)
    parts.append(top.done(both=True))
    for i in range(11):                                                                                   # loose straws: at the top,
        a = TAU * (i + rng.uniform(-0.3, 0.3)) / 11
        parts.append(stalk((tip.x + 0.045 * math.cos(a), tip.y + 0.045 * math.sin(a), 1.82), (math.cos(a) * 0.75, math.sin(a) * 0.75, rng.uniform(0.35, 1.3)), rng.uniform(0.13, 0.21), 0.0050, 0.03, rng.uniform(0.5, 1), 0.35))
    for i in range(16):                                                                                   # out of the sides,
        a, z = rng.uniform(0, TAU), (0.30, 0.62, 0.95, 1.25)[i % 4] + rng.uniform(-0.08, 0.08)
        out = V(math.cos(a), math.sin(a), 0)
        parts.append(stalk(heap(a, z, 0.02), out * 0.8 + V(-out.y, out.x, 0) * rng.uniform(-0.8, 0.8) + V(0, 0, rng.uniform(-1.1, 0.2)), rng.uniform(0.13, 0.22), 0.0055, 0.035, rng.uniform(0.4, 1)))
    for i in range(18):                                                                                   # and on the ground
        a, r = rng.uniform(0, TAU), rng.uniform(0.80, 0.90)
        if i > 11:
            a, r = -1.95 + rng.uniform(-0.35, 0.35), rng.uniform(0.86, 1.00)
        t = rng.uniform(0, TAU)
        parts.append(stalk((math.cos(a) * r, math.sin(a) * r, 0.007), (math.cos(t), math.sin(t), rng.uniform(0.0, 0.03)), rng.uniform(0.10, 0.17), 0.0050, 0.0, rng.uniform(0.4, 1), 0.0))
    t, foot = surf(parts[:2]), V(0.48, -1.03, 0.0)                                                        # the fork leans on the hay, whole from the tines to the end of the handle
    into = V(0.06 - foot.x, 0.02 - foot.y, 0).normalized()
    for k in range(40, 0, -1):
        d = (into * k * 0.0125 + V(0, 0, 1)).normalized()
        free = [t.ray_cast(foot + d * q * 0.05 + V(-into.y, into.x, 0) * w - into * 1.0, into)[3] for q in range(5, 29) for w in (-0.017, 0.0, 0.017)]
        if min(f for f in free if f is not None) > 1.0 + 0.019:
            break
    print(f"FORK leans {math.degrees(math.atan(k * 0.0125)):.0f} degrees")
    parts += aim(pitchfork(1.45), foot, d, 0.35)
    finish("haystack", G, parts, smooth=60, ao_dist=0.55)


def scarecrow():
    parts = [stick([(0, 0, 0), (0.012, 0.01, 0.7), (-0.01, 0, 1.3), (0, 0, 1.55)], 0.036, "wood_dark", 8, 0.032, 0.15, 2)]
    parts.append(stick([(-0.72, 0.01, 1.215), (0, 0.005, 1.270), (0.74, -0.01, 1.300)], 0.027, "wood_dark", 7, 0.024, 0.15, 5))
    n = 20
    rng = random.Random(6)
    jag = [rng.uniform(-0.05, 0.045) for _ in range(n)]
    rows = []
    for k, (z, rx, ry, f) in enumerate(((1.415, 0.070, 0.062, 0.0), (1.385, 0.150, 0.092, 0.0), (1.310, 0.215, 0.122, 0.01), (1.130, 0.190, 0.130, 0.02), (0.960, 0.205, 0.145, 0.05), (0.780, 0.265, 0.185, 0.08), (0.590, 0.325, 0.225, 0.10), (0.600, 0.290, 0.195, 0.10), (0.800, 0.15, 0.11, 0.0))):
        rows.append([(math.cos(a) * rx * (1 + (f if i % 2 else -f)), math.sin(a) * ry * (1 + (f if i % 2 else -f)), z + (jag[i] if k in (6, 7) else 0)) for i, a in enumerate([TAU * i / n for i in range(n)])])
    coat_ = loft(rows, "cloth_teal", caps=(True, False))
    coat_["convex_edge"] = True
    set_sway(coat_, lambda w: 0.55 * max(0, (1.0 - w.z) / 0.45) ** 1.3)
    sleeves = []
    for s, z1 in ((-1, 1.222), (1, 1.296)):
        rows = []
        m = 12
        cuff = [rng.uniform(-0.02, 0.02) for _ in range(m)]
        for k, (x, r) in enumerate(((0.10, 0.082), (0.26, 0.086), (0.42, 0.080), (0.565, 0.108), (0.560, 0.085), (0.45, 0.03))):
            zc = 1.285 + (z1 - 1.285) * max(0, (x - 0.1) / 0.62) - (0.030 if k in (2, 3, 4) else 0)
            rows.append([(s * (x + (cuff[i] if k in (3, 4) else 0)), math.cos(a) * r * 0.92, zc + math.sin(a) * r * (1.25 if math.sin(a) < 0 and k in (2, 3, 4) else 1)) for i, a in enumerate([TAU * i / m for i in range(m)])])
        q = loft(rows, "cloth_teal", caps=(False, False), flip=s < 0)
        q["convex_edge"] = True
        if sum(p.normal.dot(p.center - V(p.center.x, 0, 1.27)) for p in list(q.data.polygons)[:3 * m]) < 0:
            q.data.flip_normals()
        set_sway(q, lambda w: 0.35 * max(0, (abs(w.x) - 0.35) / 0.25) * max(0, min(1, (1.30 - w.z) / 0.12)))
        sleeves.append(q)
        hand = bristles(0.0, -0.19, 0.030, 0.085, 14, squash=0.7, seed=3 + s, sway=0.3)
        parts += place([hand] + coil((0, 0, -0.012), 0.032, 0.015, 1, sides=8), (s * 0.60, 0, 1.275 + (z1 - 1.285) * 0.80), (0, -s * (math.pi / 2 - 0.12), 0))
    parts += [coat_] + sleeves
    parts += [bristles(0.80, 0.475, 0.10, 0.21, 20, squash=0.72, seed=9, sway=0.3), place([bristles(0.0, -0.12, 0.055, 0.165, 18, squash=0.78, seed=4, sway=0.1)], (0, 0, 1.475))[0]]
    # head
    c = V(0, -0.012, 1.605)
    head = ball(0.155, c, (1.0, 0.94, 1.06), "canvas", 3, 0.10, 1.6, 4)
    head["convex_edge"] = True
    parts.append(head)
    parts.append(lathe([(0.045, 1.43), (0.075, 1.455), (0.060, 1.48)], 12, "canvas"))
    t = surf([head])

    def on(d, out=0.0):
        d = V(*d).normalized()
        hit = t.ray_cast(c + d * 0.6, -d)
        return hit[0] + hit[1] * out, hit[1]
    for s in (-1, 1):
        p, m = on((s * 0.37, -1, 0.07))
        parts += aim([lathe([(0.027, -0.006), (0.031, 0.006), (0.026, 0.013), (0.018, 0.009), (0, 0.009)], 10, "cloth_indigo")], p, m)
        p, m = on((s * 0.66, -1, -0.30))
        parts += aim([lathe([(0.026, -0.004), (0.020, 0.004), (0, 0.005)], 9, "cloth_coral")], p, m)
    smile = [on((x, -1, -0.62 + 1.05 * x * x), 0.003)[0] for x in [-0.46 + 0.92 * k / 8 for k in range(9)]]
    parts.append(tube(smile, 0.0062, 5, "wood_dark"))
    for k in (1, 3, 5, 7):
        p = smile[k]
        m = (p - c).normalized()
        d = m.cross(smile[k + 1] - smile[k - 1]).normalized() * 0.017
        parts.append(tube([p - d, p + m * 0.004, p + d], 0.0050, 4, "wood_dark"))
    p, m = on((0, -1, -0.10))
    parts += aim([lathe([(0.022, -0.004), (0.017, 0.022), (0.008, 0.058), (0, 0.070)], 8, "fruit_orange")], p, m)
    # hat with a dent and a tired brim
    hat = lathe([(0.105, 0.0), (0.225, -0.012), (0.305, -0.035), (0.300, -0.020), (0.220, 0.006), (0.140, 0.018), (0.132, 0.060), (0.118, 0.125), (0.085, 0.160), (0.035, 0.150), (0, 0.142)], 20, "roof_straw", wobble=0.05)
    deform(hat, lambda p: V(p.x, p.y, p.z + (0.055 * noise.noise(V(p.x * 4, p.y * 4, 2.2)) + 0.03 * p.x) * min(1, max(0, (p.length - 0.14) / 0.12))))
    hat["convex_edge"] = True
    band = lathe([(0.141, 0.020), (0.146, 0.030), (0.142, 0.056), (0.135, 0.060)], 20, "cloth_coral", wobble=0.05)
    feather = leaflet(0.17, 0.045, (0.13, -0.03, 0.045), -0.4, 1.15, 0.5, 0.2, "cloth_mustard", 0.3)
    parts += place([hat, band, feather], (0.0, 0.022, 1.700), (-0.13, 0.12, 0.4))
    # scarf
    ring = [(math.cos(a) * (0.098 + 0.008 * math.sin(3 * a)), math.sin(a) * 0.092 - 0.004, 1.448 + 0.012 * math.sin(2 * a + 1)) for a in [TAU * k / 14 for k in range(15)]]
    parts.append(tube(ring, 0.034, 7, "cloth_coral", flat=1.25, caps=False))
    parts.append(ball(0.038, (0.045, -0.115, 1.435), (1, 0.8, 1), "cloth_coral", 1, 0.2, 2, 3))
    for L, x0, dx, k in ((0.42, 0.050, 0.10, 1), (0.31, 0.035, -0.06, 2)):
        def tail(u, v, L=L, x0=x0, dx=dx, k=k):
            y = -0.125 - 0.075 * v - 0.022 * math.sin(v * 6 + k)
            return (x0 + dx * v + (0.5 - u) * (0.060 + 0.035 * v), y - 0.008 * math.sin(u * 6), 1.435 - L * v)
        parts.append(cloth(2, 8, tail, "cloth_coral", 0.010, sway=lambda u, v: v, pattern=lambda i, j: "cloth_cream" if j in (5, 7) else None))
    # patches and buttons
    t = surf([coat_])
    parts += patch(t, -math.pi / 2 + 0.62, 0.85, 0.12, 0.12, "cloth_mustard") + patch(t, -math.pi / 2 - 0.72, 1.02, 0.09, 0.10, "cloth_coral") + patch(t, 1.9, 0.86, 0.13, 0.12, "cloth_mustard")
    for z in (1.24, 1.12, 1.00):
        hit = t.ray_cast(V(0, -1, z), V(0, 1, 0))
        parts += aim([lathe([(0.020, -0.010), (0.023, 0.008), (0.015, 0.014), (0, 0.011)], 8, "wood")], hit[0] + V(0, -0.004, 0), (0, -1, 0.1))
    parts += grass([(0.09, -0.05, 0), (-0.08, 0.06, 0)], 3, 0.17)
    finish("scarecrow", G, fewer(parts, wood="wood_dark", cloth_mustard="straw"), smooth=50, ao_dist=0.3)


def arched(w, h, n=8):
    """Outline of a round-topped box: w wide, h tall."""
    r = w / 2
    return [(-r, 0), (r, 0)] + [(math.cos(a) * r, h - r + math.sin(a) * r) for a in [math.pi * k / n for k in range(n + 1)]]


def mailbox():
    parts = [board((0, 0.02, 0), (0, 0.02, 1.00), 0.105, 0.105, "wood", up=(0, 1, 0), cuts=2, bev=0.014)]
    parts += [board((0, -0.20, 1.005), (0, 0.24, 1.005), 0.235, 0.035, "wood_dark", cuts=0), board((0, -0.02, 0.76), (0, -0.175, 0.985), 0.060, 0.045, "wood_dark", up=(0, -1, 1), cuts=0)]
    z = 1.022
    body = loft([[(x, y, z + h) for x, h in arched(0.270, 0.275, 10)] for y in (-0.172, -0.150, -0.02, 0.09, 0.212, 0.234)], "paint_coral")
    _fix_normals(body)
    body["convex_edge"] = True
    parts.append(body)
    for y in (0.232, -0.170):
        parts.append(prism(arched(0.296, 0.292), 0.032, (0, y, z - 0.004), (0, 0, 0), "plank_white", 0.008, 1))
    parts.append(prism(arched(0.225, 0.245), 0.010, (0, -0.189, z + 0.012), (0, 0, 0), "hair_dark", 0))
    # letters looking out over the open door
    parts.append(box((0.165, 0.006, 0.120), at=(-0.012, -0.205, z + 0.155), rot=(0.16, 0.12, 0), material="paper", bev=0))
    parts.append(box((0.150, 0.006, 0.105), at=(0.022, -0.217, z + 0.135), rot=(0.22, -0.20, 0), material="glaze_cream", bev=0))
    parts += aim([lathe([(0.017, -0.002), (0.015, 0.006), (0, 0.007)], 7, "cloth_coral")], (0.040, -0.224, z + 0.160), (0, -1, 0.2))
    door = [prism(arched(0.262, 0.262), 0.026, (0, -0.013, 0), (0, 0, 0), "paint_coral", 0.007, 1), prism(arched(0.175, 0.190), 0.008, (0, -0.028, 0.030), (0, 0, 0), "plank_white", 0.003, 1)]
    door += aim([lathe([(0.012, 0), (0.009, 0.016), (0.019, 0.026), (0.016, 0.040), (0, 0.044)], 9, "metal_brass")], (0, -0.026, 0.208), (0, -1, 0))
    door += rosette((0, -0.033, 0.112), 0.046, 5, "paint_coral", "metal_brass", (0, -1, 0), cup=0.12, turn=0.32)
    parts += place(door, (0, -0.186, z + 0.004), (0.42, 0, 0))
    # flag
    parts += [board((0.148, 0.10, z + 0.075), (0.148, 0.10, z + 0.330), 0.026, 0.012, "metal_iron", up=(1, 0, 0), cuts=0), prism([(0, 0), (0.115, 0.012), (0.090, 0.045), (0.115, 0.080), (0, 0.090)], 0.012, (0.150, 0.098, z + 0.242), (0, 0, math.pi / 2), "cloth_mustard", 0.003, 1),
              peg((0.140, 0.10, z + 0.088), (1, 0, 0), 0.014, 0.018, "metal_brass", 8)]
    # a climber round the post, a stone or two and grass at the foot
    pts = []
    for k in range(15):
        f = k / 14
        a = -2.0 + f * 7.4
        r = 0.083 + 0.010 * math.sin(k)
        pts.append((math.cos(a) * r * 1.02, 0.02 + math.sin(a) * r, 0.0 + 0.80 * f))
    parts.append(tube(pts, [0.012 - 0.0005 * k for k in range(15)], 5, "leaf_prop"))
    rng = random.Random(3)
    for k in range(2, 15):
        p = V(*pts[k])
        d = math.atan2(p.y - 0.02, p.x) + rng.uniform(-0.5, 0.5)
        parts.append(leaflet(0.095, 0.075, p, d, 0.35, 1.2, 0.3, sway=0.25))
        if k in (5, 9, 12):
            n = V(math.cos(d), math.sin(d) , 0.35)
            parts += bloom(p + n * 0.045, 0.034, 5, "petal_white", normal=n, sway=0.25, foot=p)
    parts += [stone((x, y, -0.03), sz, i + 3, w=0.018) for i, (x, y, sz) in enumerate(((0.13, -0.05, (0.17, 0.14, 0.12)), (-0.10, 0.12, (0.14, 0.15, 0.10)), (-0.11, -0.08, (0.12, 0.10, 0.08))))]
    parts += grass([(0.05, -0.14, 0), (-0.17, 0.03, 0), (0.11, 0.13, 0)], 5, 0.15)
    finish("mailbox", G, parts, smooth=50, ao_dist=0.4)


def bee(at, d, turn=0.0, size=0.017):
    b = [ball(size, (0, 0, 0), (0.78, 1.15, 0.80), "cloth_mustard", 2), lathe([(size * 0.80, -size * 0.18), (size * 0.86, 0), (size * 0.80, size * 0.18)], 9, "hair_dark"), ball(size * 0.58, (0, -size * 1.20, size * 0.08), (1, 0.9, 0.9), "hair_dark", 1)]
    b[1].matrix_world = Matrix.Translation((0, size * 0.28, 0)) @ Matrix.Rotation(math.pi / 2, 4, "X")
    for s in (-1, 1):
        b.append(leaflet(size * 1.7, size * 1.05, (s * size * 0.2, 0, size * 0.62), math.pi / 2 - s * 0.75, 0.50, 0.2, 0.1, "petal_white"))
    return aim(b, V(*at) + V(*d).normalized() * size * 0.55, d, turn)


def beehive():
    parts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            parts.append(board((sx * 0.25, sy * 0.215, 0.0), (sx * 0.20, sy * 0.175, 0.50), 0.062, 0.062, "wood_dark", up=(0, 1, 0), cuts=0))
        parts.append(board((sx * 0.225, -0.20, 0.20), (sx * 0.225, 0.20, 0.20), 0.050, 0.030, "wood_dark", up=(1, 0, 0), cuts=0))
        parts.append(board((-0.27, sx * 0.185, 0.475), (0.27, sx * 0.185, 0.475), 0.060, 0.032, "wood", up=(0, 1, 0), cuts=0))
    parts += [board((-0.33, y, 0.520), (0.33, y, 0.520), 0.150, 0.036, "plank", cuts=1) for y in (-0.255, -0.100, 0.055, 0.210)]
    z0, n = 0.538, 9
    H, R = 0.45, 0.262
    prof = []
    for k in range(n):
        for f, out in ((0.02, -0.013), (0.28, 0.006), (0.72, 0.006), (0.98, -0.013)):
            z = (k + f) / n * H
            prof.append((max(0.012, R * (1 - (z / (H * 1.02)) ** 2.7) ** 0.62) + out * (1 if k < n - 1 else 0.4), z0 + z))
    skep = lathe(prof + [(0, z0 + H * 1.01)], 20, "straw", wobble=0.035)
    skep["convex_edge"] = True
    _face_attr(skep.data, "rnd", 0.0).data.foreach_set("value", np.array([((i // 20 // 4) * 5 + (i % 20) // 3 * 2) % 7 / 7 for i in range(len(skep.data.polygons))], dtype=np.float32))
    parts.append(skep)
    ring = [(math.cos(a) * 0.042, 0, z0 + H + 0.028 + math.sin(a) * 0.042) for a in [-0.5 + 4.14 * k / 9 for k in range(10)]]
    parts.append(tube(ring, 0.013, 6, "rope"))
    parts += coil((0, 0, z0 + H - 0.004), 0.050, 0.022, 1, sides=10)
    t = surf([skep])
    y = t.ray_cast(V(0, -1, z0 + 0.05), V(0, 1, 0))[0].y
    parts.append(prism(arched(0.110, 0.092, 6), 0.05, (0, y + 0.004, z0), (0, 0, 0), "hair_dark", 0))
    parts.append(tube([(x * 1.16, y - 0.018, z0 + z * 1.12) for x, z in ([(0.055, 0)] + arched(0.110, 0.092, 6)[2:] + [(-0.055, 0)])], 0.015, 6, "rope"))
    for a, h, turn in ((-2.0, 0.27, 0.6), (-1.05, 0.17, -0.8), (-1.50, 0.36, 2.4)):
        hit = t.ray_cast(V(math.cos(a), math.sin(a), z0 + h), V(-math.cos(a), -math.sin(a), 0))
        parts += bee(hit[0], hit[1], turn)
    parts += bee((0.115, -0.275, 0.538), (0, 0, 1), 2.5)
    rng = random.Random(1)
    for x, y, h, m in ((-0.30, -0.27, 0.27, "petal_white"), (-0.21, -0.33, 0.20, "cloth_mustard"), (-0.36, -0.16, 0.19, "petal_white"), (0.31, -0.22, 0.24, "petal_pink"), (0.36, -0.30, 0.17, "petal_white")):
        top = V(x + rng.uniform(-0.03, 0.03), y - 0.03, h)
        q = tube([(x, y, -0.01), V(x, y, h * 0.5) + V(0.008, 0, 0), top], 0.0055, 4, "leaf_prop")
        set_sway(q, lambda w, h=h: 0.4 * LEAF_SWAY * max(0, w.z / h))
        parts += [q] + bloom(top, 0.032, 7, m, normal=(rng.uniform(-0.3, 0.3), -0.6, 1), cup=0.2, sway=0.4)
    parts += grass([(-0.28, -0.24, 0), (0.33, -0.24, 0), (-0.26, 0.24, 0), (0.27, 0.22, 0)], 8, 0.15)
    finish("beehive", G, fewer(parts, wood="wood_dark", petal_pink="petal_white", clay="rope"), smooth=50, ao_dist=0.4)


def arrow(L, w, t, material, seed=0):
    """Painted arrow board pointing along +X from a little behind the post. No text."""
    rng = random.Random(seed)
    q = lambda k=0.012: rng.uniform(-k, k)
    poly = [(-0.13 + q(), -w / 2 + q()), (L - w * 0.55, -w / 2 + q()), (L, q()), (L - w * 0.55, w / 2 + q()), (-0.13 + q(), w / 2 + q()), (-0.13 + w * 0.26, q())]
    parts = [prism(poly, t, material="plank", bev=0.009, seg=1)]
    k = 0.030
    inner = [(-0.13 + k * 1.2, -w / 2 + k), (L - w * 0.55 - k * 0.4, -w / 2 + k), (L - k * 1.5, 0), (L - w * 0.55 - k * 0.4, w / 2 - k), (-0.13 + k * 1.2, w / 2 - k), (-0.13 + w * 0.26 + k, 0)]
    parts += [prism(inner, 0.008, (0, s * (t / 2 + 0.001), 0), material=material, bev=0.003, seg=1) for s in (-1, 1)]
    return parts


def signpost():
    """Three painted arrows, one of them mended with a batten, and the straw hat somebody will come back for."""
    parts = [board((0, 0, -0.05), (0.012, 0.0, 2.16), 0.125, 0.125, "wood_dark", up=(0, 1, 0), cuts=2, bev=0.018, w2=0.110, t2=0.110)]
    for z, L, w, yaw, m, tilt, sd in ((1.900, 0.76, 0.225, -0.22, "paint_teal", 0.05, 1), (1.605, 0.62, 0.200, 2.62, "plank_white", -0.07, 2), (1.310, 0.72, 0.235, 0.62, "paint_coral", 0.13, 3)):
        a = arrow(L, w, 0.040, m, sd)
        a += [peg((x, -0.024, y), (0, -1, 0), 0.013, 0.008, "wood_dark", 5) for x, y in ((0, 0.055), (0, -0.055))]
        if sd == 3:  # it broke once
            a.append(board((0.078, -0.030, -0.112), (0.098, -0.030, 0.108), 0.050, 0.020, "wood_dark", up=(0, 1, 0), cuts=0, plain=True))
        d = V(math.cos(yaw), math.sin(yaw), 0)
        side = V(d.y, -d.x, 0) * 0.090  # the board sits against the front of the post, seen from where it is read
        parts += place(a, V(0.008, 0, z) + side, (0, tilt, yaw))
    for s in (-1, 1):  # a little roof
        parts.append(board((s * 0.205, 0, 2.112), (s * -0.012, 0, 2.264), 0.34, 0.034, "plank", up=(s, 0, 1), cuts=0))
    parts.append(board((0, -0.185, 2.270), (0, 0.185, 2.270), 0.060, 0.034, "wood_dark", cuts=0))
    hat = lathe([(0, 0.118), (0.058, 0.108), (0.086, 0.070), (0.090, 0.010), (0.190, 0.002), (0.086, -0.012), (0, 0.055)], 10, "rope", wobble=0.10)
    hat["convex_edge"] = True
    band = lathe([(0.0935, 0.010), (0.0915, 0.044)], 10, "paint_coral", wobble=0.10)
    parts += aim([hat, band], (-0.012, 0.088, 0.930), (0.10, 1.0, 0.28), 0.4)
    parts.append(peg((-0.004, 0.066, 1.085), (0, 1, 0.3), 0.014, 0.075, "wood_dark", 5))
    parts += [stone((x, y, -0.05), sz, i + 11, w=0.022) for i, (x, y, sz) in enumerate(((0.15, -0.09, (0.26, 0.22, 0.23)), (-0.14, -0.10, (0.23, 0.21, 0.18)), (-0.03, 0.17, (0.28, 0.21, 0.19))))]
    parts += grass([(0.02, -0.21, 0), (-0.27, 0.04, 0), (0.24, 0.08, 0)], 5, 0.20)
    parts += coil((0.006, 0, 1.115), 0.086, 0.018, 2, sides=8)
    finish("signpost", G, parts, smooth=50, ao_dist=0.5)


def picket(x, z0, z1, w=0.118, t=0.028, y=0.0, lean=0.0, material="plank", tip=0):
    """Fence board. tip: 0 clipped corners, 1 point, 2 snapped off at a slant."""
    h = z1 - z0
    top = {0: [(w / 2, h - 0.055), (w * 0.20, h), (-w * 0.20, h), (-w / 2, h - 0.055)],
           1: [(w / 2, h - 0.075), (0.0, h), (-w / 2, h - 0.065)],
           2: [(w / 2, h - 0.100), (w * 0.12, h - 0.055), (-w * 0.10, h - 0.066), (-w * 0.42, h), (-w / 2, h - 0.030)]}[tip]
    return prism([(-w / 2 * 0.96, 0), (w / 2, 0)] + top, t, (x, y, z0), (0, lean, 0), material, 0.007, 1)


def fence_post(x, h=1.08, w=0.125, seed=0):
    rng = random.Random(seed)
    q = board((x, 0, -0.06), (x + rng.uniform(-0.012, 0.012), rng.uniform(-0.01, 0.01), h), w, w, "wood_dark", up=(0, 1, 0), cuts=1, bev=0.018)
    cap = lathe([(w * 0.66, 0), (w * 0.72, 0.022), (w * 0.34, 0.068), (0, 0.082)], 4, "wood_dark", at=(x, 0, h - 0.008), rot=(0, 0, math.pi / 4))
    return [q, cap]


def fence(name="fence", deep=0.0):
    """Every village fence is made of these, so nothing here may catch the eye twice: the tops dip between the posts like a
    hanging rope, the boards are split and not sawn, and the rails have sagged a little."""
    parts = [] if deep else fence_post(-1.0, 1.06, seed=1) + fence_post(1.0, 1.09, seed=2)
    for z, d, w in ((0.315, 0.014, 0.100), (0.700, -0.018, 0.086)):
        q = board((-0.98, 0.014, z + d), (0.98, 0.014, z - d), w, 0.046, "wood_dark", up=(0, 1, 0), cuts=2, plain=True, w2=w * 0.84)
        deform(q, lambda p: V(p.x, p.y, p.z - 0.020 * (1 - p.x ** 2)))
        parts.append(q)
    rng = random.Random(12)
    for x, w, top, lean, tip in ((-0.772, 0.150, 0.985, 0.020, 1), (-0.548, 0.172, 0.925, -0.012, 1), (-0.300, 0.128, 0.900, 0.045, 1), (-0.062, 0.176, 0.868, -0.018, 1),
                                 (0.196, 0.140, 0.850, 0.010, 2), (0.462, 0.166, 0.915, -0.040, 1), (0.738, 0.146, 0.980, 0.014, 1)):
        low = 0.075 + rng.uniform(-0.025, 0.035)
        q = picket(x + deep * math.sin(-lean), low - deep, top, w, 0.030, -0.028, lean, "plank", tip)
        deform(q, lambda p, x=x, k=rng.uniform(-0.016, 0.004): V(p.x, p.y + k * max(0, (p.z - 0.70) / 0.25) ** 2, p.z))  # the tips curl a little
        parts.append(q)
        parts += [peg((x + rng.uniform(-0.02, 0.02) + lean * (z - 0.3), -0.044, z), (0, -1, 0), 0.011, 0.006, "wood_dark", 5) for z in (0.312, 0.690)]
    if not deep:
        parts += grass([(-0.93, -0.12, 0), (1.06, 0.12, 0), (0.33, 0.06, 0)], 4, 0.17)
        finish(name, G, parts, ao_dist=0.5)
        return
    solid = [box((2.04, 0.075, 0.905 + deep), (0, -0.008, (0.905 - deep) / 2), (0, 0, 0), "wood_dark", 0)]
    finish_solid(name, G, parts, {"col_rail": dict(parts=solid)}, ao_dist=0.5, ground=False)


def fence_rail():
    """A fence for the edge of a drop. The land falls away right behind the way, so it stands level with the way and its boards reach
    half a metre further down. Set into the slope like the others it was so low, seen from the way, that one ran up its boards and over.
    Its posts are a model of their own: on a slope the boards lean, the posts do not."""
    fence("fence_rail", 0.55)


def rail_post():
    rng = random.Random(5)
    q = board((0, 0, -0.70), (rng.uniform(-0.012, 0.012), rng.uniform(-0.01, 0.01), 1.10), 0.145, 0.145, "wood_dark", up=(0, 1, 0), cuts=2, bev=0.020)
    cap = lathe([(0.096, 0), (0.104, 0.024), (0.050, 0.074), (0, 0.090)], 4, "wood_dark", at=(0, 0, 1.092), rot=(0, 0, math.pi / 4))
    finish_solid("fence_post", G, [q, cap], {"col_rail_post": dict(parts=[box((0.15, 0.15, 1.85), (0, 0, 0.225), (0, 0, 0), "wood_dark", 0)])}, ao_dist=0.5, ground=False)


def fence_gate():
    parts = []
    for s, sd in ((-1, 1), (1, 2)):
        x = s * 1.0
        parts.append(board((x, 0, -0.06), (x, 0, 1.26), 0.150, 0.150, "wood_dark", up=(0, 1, 0), cuts=1, bev=0.020))
        parts.append(lathe([(0.098, 0), (0.106, 0.026), (0.060, 0.056), (0.050, 0.068)], 4, "wood", at=(x, 0, 1.252), rot=(0, 0, math.pi / 4)))
        parts.append(ball(0.066, (x, 0, 1.372), (1, 1, 1), "wood", 2, 0.05, 2, sd))
        parts += [stone((x + dx, dy, -0.05), sz, 20 + sd * 3 + i, w=0.02) for i, (dx, dy, sz) in enumerate(((s * 0.10, -0.10, (0.20, 0.17, 0.16)), (s * 0.05, 0.13, (0.22, 0.16, 0.13))))]
    parts.append(board((0.915, 0.045, 0.40), (0.915, 0.045, 0.72), 0.035, 0.040, "wood", up=(0, 1, 0), cuts=0))  # stop
    parts += grass([(-1.13, 0.03, 0), (1.14, -0.02, 0)], 6, 0.17)
    gate = []
    x0, x1 = -0.895, 0.885
    top = lambda x: 0.985 - 0.155 * math.sin(math.pi * (x - x0) / (x1 - x0)) ** 0.9
    for x in (x0 + 0.045, x1 - 0.045):
        gate.append(board((x, 0, 0.10), (x, 0, 1.03), 0.090, 0.050, "wood", up=(0, 1, 0), cuts=1))
    for z in (0.225, 0.665):
        gate.append(board((x0 + 0.06, 0, z), (x1 - 0.06, 0, z), 0.090, 0.040, "wood", up=(0, 1, 0), cuts=2, plain=True))
    gate.append(board((x0 + 0.10, 0.008, 0.265), (x1 - 0.10, 0.008, 0.625), 0.075, 0.030, "wood", up=(0, 1, 0), cuts=1, plain=True))
    rng = random.Random(5)
    for i in range(7):
        x = -0.672 + i * 0.2225
        gate.append(picket(x, 0.125 + rng.uniform(-0.012, 0.012), top(x), 0.140 + rng.uniform(-0.008, 0.008), 0.026, -0.034, rng.uniform(-0.012, 0.012), "plank" if i != 4 else "wood", 0))
    for z in (0.225, 0.665):  # strap hinges
        gate.append(prism([(0, -0.030), (0.30, -0.018), (0.345, 0), (0.30, 0.018), (0, 0.030)], 0.012, (x0 - 0.005, -0.053, z), (0, 0, 0), "metal_iron", 0.003, 1))
        gate.append(lathe([(0, z - 0.045), (0.020, z - 0.045), (0.020, z + 0.045), (0, z + 0.045)], 8, "metal_iron", at=(-0.910, -0.050, 0)))
        parts.append(board((-1.0, -0.062, z), (-0.905, -0.062, z), 0.050, 0.018, "metal_iron", up=(0, 1, 0), cuts=0))
    ring = lathe([(0.030, -0.006), (0.041, 0), (0.030, 0.006)], 12, "metal_iron", at=(x1 - 0.045, -0.040, 0.625), rot=(math.pi / 2 - 0.15, 0, 0))
    gate += [ring, peg((x1 - 0.045, -0.028, 0.660), (0, -1, 0), 0.016, 0.016, "metal_iron", 8)]
    finish("fence_gate", G, parts, children={"gate": dict(parts=gate, pivot=(-0.910, 0, 0))}, ao_dist=0.5)


def stone_wall():
    """Dry stone. Two stones have come down in the middle, one leans against the foot, and the gap is just right to look over."""
    rng = random.Random(21)
    parts = []
    z = -0.10
    for row, (cnt, h, deep) in enumerate(((6, 0.335, 0.47), (7, 0.235, 0.42), (6, 0.200, 0.38))):
        cutx = [-1.5] + [-1.5 + 3.0 * (i + rng.uniform(-0.22, 0.22)) / cnt for i in range(1, cnt)] + [1.5]
        for i in range(cnt):
            a, b = cutx[i], cutx[i + 1]
            hh = h * rng.uniform(1.0, 1.10)
            P = block(((a + b) / 2, rng.uniform(-0.035, 0.035), z), (b - a + 0.085, deep * rng.uniform(0.92, 1.08), hh), rng, yaw=rng.uniform(-0.05, 0.05), sides=4, jit=6, lean=(-0.03, 0.05), tilt=0.06, crown=0, chips=2, chip=0.13, corner=0.30)
            if (row, i) != (2, 3):
                parts.append(chunk(P, 0.030, "stone", seed=row * 20 + i))
        z += h - 0.012
    caps = {}
    edges = [-1.52, -0.98, -0.35, 0.22, 0.80, 1.52]
    for i, (a, b) in enumerate(zip(edges, edges[1:])):  # flat stones on top
        P = block(((a + b) / 2, 0.0, z - 0.02), (b - a + 0.02, 0.52 * rng.uniform(0.94, 1.04), 0.145 * rng.uniform(0.92, 1.12)), rng, yaw=rng.uniform(-0.07, 0.07), sides=4, jit=7, lean=(-0.05, 0.12), tilt=0.06, crown=1, chips=3, chip=0.18, corner=0.6)
        if i == 2:  # this one slid down
            P = shift(P, by=(0.16, -0.355, -z + 0.235), rot=(1.13, 0.0, 0.10), about=((a + b) / 2, 0.0, z + 0.05))
        elif i == 3:  # and this one is about to
            P = shift(P, by=(0.02, -0.05, -0.045), rot=(0.05, -0.17, 0.10), about=(b, 0.0, z))
        caps[i] = chunk(P, 0.028, "stone", seed=70 + i)
    parts += list(caps.values())
    parts.append(box((2.66, 0.33, 0.44), at=(0, 0, 0.22), material="stone", bev=0))
    for i, q in enumerate((caps[0], caps[1], caps[4])):
        parts.append(coat(q, lambda p, n, i=i: n.z - 0.45 + 0.9 * noise.noise(p * 3.4 + V(i * 3.0, 7.7, 0)) - 0.15 + 0.5 * p.y, 0.030, sub=1, seed=i))
    parts += grass([(-1.1, -0.27, -0.01), (0.62, -0.30, -0.01), (1.25, 0.26, -0.01), (-0.4, 0.27, -0.01), (-1.36, 0.1, z + 0.12), (0.10, 0.02, z - 0.13)], 7, 0.18)
    for x, y, zz, m in ((-1.22, -0.29, -0.02, "petal_white"), (-0.98, -0.30, -0.02, "cloth_mustard"), (0.13, -0.02, z - 0.14, "petal_white")):
        top_ = V(x, y - 0.03, zz + 0.19)
        q = tube([(x, y, zz), top_], 0.0045, 4, "leaf_prop")
        set_sway(q, lambda w, zz=zz: 0.3 * LEAF_SWAY * max(0, min(1, (w.z - zz) / 0.19)))
        parts += [q] + bloom(top_, 0.033, 7, m, normal=(0, -0.7, 1), cup=0.2, sway=0.3)
    finish("stone_wall", G, parts, smooth=50, ao_dist=0.5)


def log_seat():
    """A fallen log, flattened with an axe. It kept the stub of a branch, and it lies on two short logs that do not match."""
    L, R, cz, flat = 1.62, 0.225, 0.235, 0.430
    n = 18
    a1 = math.asin(min(1, (flat - cz) / R))
    angs = [a1 - (math.pi + 2 * a1) * k / n for k in range(n + 1)]  # round part, from the right edge under to the left edge
    rows, seat = [], []
    m = 8
    for j in range(m + 1):
        x = -L / 2 + L * j / m
        w = 1 + 0.10 * noise.noise(V(x * 1.9, 3.3, 0)) - 0.09 * (j / m)
        row = []
        for i, a in enumerate(angs):
            k = R * w * (1 + ((0.070 if i % 2 else -0.055) * (0.6 + 0.8 * noise.noise(V(i * 1.7, x * 1.3, 1.1)) ** 2 * 2) if 0 < i < n else 0) + 0.08 * noise.noise(V(i * 0.9, x * 1.9, 8)))
            zz = cz + math.sin(a) * k
            slant = (0.10 * (flat - zz) / 0.4 if j == 0 else -0.07 * (zz - 0.03) / 0.4 if j == m else 0)  # nobody saws straight
            row.append((x + slant, math.cos(a) * k, zz))
        rows.append(row)
    skin = loft([list(r) for r in rows], "bark", caps=(False, False), closed=False)
    if sum(p.normal.dot(p.center - V(p.center.x, 0, cz)) for p in skin.data.polygons) < 0:
        skin.data.flip_normals()
    skin["convex_edge"] = True
    q = 4
    seat = [[V(*r[0]).lerp(V(*r[-1]), k / q) + V(0, 0, -0.012 * math.sin(math.pi * k / q) - 0.007 * math.sin(r[0][0] * 7 + k * 2)) for k in range(q + 1)] for r in rows]
    top = loft(seat, "plank", caps=(False, False), closed=False)
    if sum(p.normal.z for p in top.data.polygons) < 0:
        top.data.flip_normals()
    parts = [skin, top]
    for r, st, s in ((rows[0], seat[0], -1), (rows[-1], seat[-1], 1)):
        out = [V(*p) for p in r] + [V(*p) for p in reversed(st[1:-1])]
        mid = sum(out, V(0, 0, 0)) / len(out)
        parts += cut_face(out, mid, (s, 0, 0), rings=(1.0, 0.64, 0.56, 0.27), dish=0.006, slots=("plank", "bark"))
    parts += log((0.30, 0.13, 0.285), (0.40, 0.335, 0.375), 0.070, 0.056, 7, "bark", rings=(1.0,), cuts=0, seed=5)  # the branch
    for x, y0, y1, r in ((-0.50, -0.28, 0.25, 0.120), (0.50, -0.25, 0.29, 0.104)):  # two short logs carry it
        parts += log((x - 0.03, y0, r - 0.012), (x + 0.03, y1, r - 0.012), r, r * 0.92, 9, "bark", rings=(1.0,), cuts=0, seed=x)
    parts.append(coat(skin, lambda p, n: (0.50 if p.y > 0 else 0.16) * abs(n.y) + 0.30 * n.z - 0.30 - 0.22 * p.x + 1.4 * noise.noise(V(p.x * 2.6, p.y * 5 + 3.3, p.z * 4.2)) - 14 * max(0, p.z - 0.388), 0.040, sub=1, seed=2))
    parts += shroom_stem((0.700, -0.235, 0.0), (0.715, -0.262, 0.125), 0.019, sides=6) + shroom_cap((0.715, -0.262, 0.112), 0.070, 0.055, spots=4, seed=2, tilt=(0.12, 0.1), sides=10, gills=0, spot_mat="mushroom_stem")
    parts += shroom_stem((0.640, -0.250, 0.0), (0.628, -0.268, 0.060), 0.013, 2, sides=5) + shroom_cap((0.628, -0.268, 0.053), 0.040, 0.036, spots=0, seed=3, tilt=(0.2, -0.2), sides=8, gills=0)
    parts += grass([(-0.72, 0.20, 0), (0.36, -0.28, 0), (0.78, 0.10, 0), (-0.36, -0.26, 0)], 5, 0.17)
    moss = next(q for q in parts if q.data.materials[0].name == "moss")
    t, rng, cushions = surf([skin, moss]), random.Random(31), []                                          # and small cushions of moss at the rims of the large ones
    for x, a, r in ((-0.70, -3.50, 0.075), (-0.52, 0.95, 0.062), (-0.42, 0.30, 0.055), (-0.70, 0.05, 0.050), (0.16, -3.62, 0.056), (0.02, -2.95, 0.050), (0.30, -2.85, 0.040), (-0.66, 2.05, 0.060), (0.52, -3.75, 0.050)):
        d = V(0, math.cos(a), math.sin(a) * 0.85).normalized()
        hit = t.ray_cast(V(x, 0, cz) + d * 1.0, -d)[0]
        if hit:
            cushions.append(ball(r, hit - d * r * 0.10, (1.35, 1.0, 0.42), "moss", 2, 0.22, 9.0, int(r * 1000), rot=(a - math.pi / 2, 0, rng.uniform(-0.3, 0.3))))
    for q in [moss] + cushions:                                                                           # the picture runs round the log in one piece: with a side of its own for every face it looked like patchwork
        apply(q)
        layer = q.data.uv_layers.get("UVMap") or q.data.uv_layers.new(name="UVMap")
        for f in q.data.polygons:
            g = math.atan2(f.center.z - cz, f.center.y)
            for li in f.loop_indices:
                w = q.data.vertices[q.data.loops[li].vertex_index].co
                b = math.atan2(w.z - cz, w.y)
                layer.data[li].uv = (w.x + 0.35 * (w.yz - V(0, 0, cz).yz).length, (b + TAU * round((g - b) / TAU)) * R)
        q["has_uv"] = True
    parts += cushions
    finish("log_seat", G, parts, smooth=38, ao_dist=0.4)


# ================================================================== camp, stone and light
def tent():
    W, D, H = 1.18, 1.28, 1.98  # half width, half depth, ridge
    parts = []
    for y, k in ((-D - 0.02, 1), (D - 0.02, -1)):  # crossed poles at both ends
        for s in (-1, 1):
            off = 0.028 * s * k
            parts.append(stick([(s * (W - 0.035), y + off, -0.03), (s * (W * 0.46 - 0.065), y + off, H * 0.56), (-s * 0.17, y + off, H + 0.215)], 0.036, "wood", 8, 0.028, 0.12, s + 3, "plank"))
        parts += coil((0, y, H - 0.018), 0.062, 0.021, 2, "y", 8)
    parts.append(stick([(0, -D - 0.16, H - 0.055), (0.01, 0, H - 0.075), (0, D + 0.12, H - 0.055)], 0.032, "wood", 8, 0.030, 0.1, 9, "plank"))

    def wall(s):
        def shape(u, v):
            y = -D - 0.10 + (2 * D + 0.16) * u
            sag = math.sin(math.pi * v) * (0.055 + 0.045 * math.sin(math.pi * u))
            x = 0.045 + (W + 0.10) * v - sag * 0.8
            z = (H - 0.02 - 0.030 * math.sin(math.pi * u)) * (1 - v) - sag * 0.5 + 0.018 + (0.045 * abs(math.sin(math.pi * 3 * u)) if v == 1 else 0)
            return (s * x, y, z)
        return shape
    cols = ["cloth_cream", "cloth_coral", "cloth_cream", "cloth_cream", "cloth_coral", "cloth_cream", "cloth_cream", "cloth_coral", "cloth_cream"]
    for s in (-1, 1):
        q = cloth(9, 7, wall(s), "cloth_cream", 0.018, sway=lambda u, v: 0.10 * math.sin(math.pi * v) * math.sin(math.pi * u), size=(2.7, 2.2), pattern=lambda i, j: "cloth_mustard" if j == 6 else cols[i])
        parts.append(q)
        for u in (0.02, 0.34, 0.66, 0.98):  # pegs with their loops
            p = V(*wall(s)(u, 1.0))
            out = V(s, 0, 0)
            parts.append(rope([p + V(0, -0.03, 0.035), p + out * 0.085 + V(0, 0, 0.055), p + V(0, 0.03, 0.035)], 0.009, 5, steps=2))
            parts.append(board(p + out * 0.055 + V(0, 0, -0.05), p + out * 0.105 + V(0, 0, 0.125), 0.036, 0.030, "wood_dark", up=(0, 1, 0), cuts=0))
        parts.append(tube([V(*wall(s)(u, 0.0)) for u in (0, 0.25, 0.5, 0.75, 1)], 0.022, 6, "cloth_mustard"))
        for j in range(5):  # scallops along the front edge
            a, b = V(*wall(s)(0.0, j / 5 + 0.01)), V(*wall(s)(0.0, (j + 1) / 5 - 0.01))
            m = a.lerp(b, 0.5) + V(-s * 0.125, 0, -0.105)
            verts = [a, a.lerp(m, 0.62) + (m - a.lerp(b, 0.5)) * 0.25, m, b.lerp(m, 0.62) + (m - a.lerp(b, 0.5)) * 0.25, b]
            verts = [q + V(0, -0.006, 0) for q in verts] + [q + V(0, 0.006, 0) for q in verts]
            f = [(0, 1, 2, 3, 4), (9, 8, 7, 6, 5)] + [((i + 1) % 5, i, i + 5, (i + 1) % 5 + 5) for i in range(5)]
            q = from_mesh("scallop", verts, f, "cloth_coral" if j % 2 else "cloth_mustard")
            _fix_normals(q)
            metric_uv(q)
            ref = (a + b) / 2
            set_sway(q, lambda w, ref=ref: min(0.8, (w - ref).length * 5) if w.z < ref.z + 0.05 else 0.1)
            parts.append(q)

    def back(u, v):
        x = (u - 0.5) * 2 * (W + 0.02) * (1 - v)
        return (x, D - 0.09 + 0.06 * math.sin(math.pi * v) * math.sin(math.pi * u), 0.02 + (H - 0.09) * v)
    parts.append(cloth(6, 6, back, "cloth_cream", 0.016, size=(2.3, 1.9)))
    for s in (-1, 1):  # door flaps, tied back
        def flap(u, v, s=s):
            f = 0.10 + 0.88 * v
            edge = V(s * (W * f - 0.02), -D + 0.055, (H - 0.05) * (1 - f) + 0.03)
            tie = math.exp(-((v - 0.52) / 0.16) ** 2)
            w = (0.10 + 0.34 * v) * (1 - 0.66 * tie)
            return (edge.x - s * w * u, edge.y - 0.055 * math.sin(u * 3 * math.pi) * (0.35 + 0.65 * v) * (1 - 0.4 * tie) - 0.03 * u, edge.z + 0.05 * u * (1 - v))
        parts.append(cloth(6, 9, flap, "cloth_cream", 0.012, sway=lambda u, v: 0.75 * u * min(1, abs(v - 0.52) * 2.4), pattern=lambda i, j: "cloth_coral" if j == 8 else None))
        f = 0.10 + 0.88 * 0.52
        c = V(s * (W * f - 0.055), -D + 0.030, (H - 0.05) * (1 - f) + 0.045)
        parts += place(coil((0, 0, 0), 0.062, 0.014, 2, sides=7), c, (0, s * 0.35, 0))
        parts.append(rope([c + V(-s * 0.03, -0.065, 0), c + V(-s * 0.045, -0.085, -0.10), c + V(-s * 0.03, -0.080, -0.17)], 0.008, 5))
        set_sway(parts[-1], lambda w, c=c: min(0.6, max(0, c.z - w.z) * 4))
    # rug, bed roll, pillow
    def rug(u, v):
        x, y = (u - 0.5) * 1.62, -1.42 + 2.35 * v
        return (x, y, 0.014 + 0.010 * max(0, noise.noise(V(x * 3, y * 3, 0.4))))
    parts.append(cloth(9, 11, rug, "cloth_indigo", 0.012, size=(1.6, 2.3), pattern=lambda i, j: "cloth_mustard" if i in (1, 7) and 0 < j < 10 or j in (1, 9) and 0 < i < 8 else None))

    def bed(u, v):
        x, y = -0.40 + (u - 0.5) * 0.66, -0.60 + 1.55 * v
        return (x, y, 0.035 + 0.075 * (1 - abs(2 * u - 1) ** 4) * (1 - max(0, abs(2 * v - 1) - 0.8) * 4) + 0.012 * noise.noise(V(x * 5, y * 4, 0)))
    parts.append(cloth(6, 9, bed, "cloth_teal", 0.014, size=(0.66, 1.55), pattern=lambda i, j: "cloth_cream" if j in (0, 1) and False else "cloth_cream" if j == 6 else None))
    parts.append(ball(0.20, (-0.40, 0.80, 0.165), (1.35, 0.82, 0.44), "cloth_mustard", 2, 0.10, 2.0, 2))
    roll = lathe([(0, -0.27), (0.075, -0.27), (0.108, -0.25), (0.112, 0), (0.108, 0.25), (0.075, 0.27), (0, 0.27)], 12, "cloth_moss")
    parts += place([roll] + [hoop(0.112, z, 0.030, 0.007, sides=12, material="leather_tan") for z in (-0.13, 0.13)], (0.48, 0.70, 0.135), (0, math.pi / 2, 0.35))
    # a pennant on top
    a = V(0.17 + 0.012, -D - 0.045, H + 0.20)
    parts.append(stick([a - V(0, 0, 0.06), a + V(0.03, 0, 0.36)], 0.013, "wood_dark", 6))

    def flag(u, v):
        h = 0.17 * (1 - 0.72 * u)
        return (a.x + 0.03 + 0.34 * u, a.y + 0.035 * math.sin(u * 5) * u, a.z + 0.26 + (v - 0.5) * h)
    parts.append(cloth(5, 2, flag, "cloth_teal", 0.010, sway=lambda u, v: u))
    finish("tent", G, fewer(parts, wood="wood_dark", plank="wood_dark"), smooth=50, ao_dist=0.9)


def cairn():
    rng = random.Random(9)
    parts = []
    spec = [(0.64, 0.56, 0.27, "stone"), (0.50, 0.46, 0.21, "cobble"), (0.42, 0.36, 0.18, "stone_dark"), (0.31, 0.30, 0.16, "stone"), (0.235, 0.21, 0.13, "cobble"), (0.150, 0.14, 0.12, "stone_dark"), (0.085, 0.08, 0.085, "stone")]
    z = -0.05
    x = y = 0.0
    for i, (sx, sy, h, m) in enumerate(spec):
        P = nugget((0, 0, 0), (sx, sy, h), rng, 16, 0.80)
        P = P + [((0, 0, -1.0), h * 0.40)]
        P = shift(P, (x, y, z + h * 0.42), (rng.uniform(-0.09, 0.09), rng.uniform(-0.09, 0.09), rng.uniform(0, 6)))
        parts.append(chunk(P, 0.022 if sx > 0.2 else 0.012, m, seed=40 + i))
        z += h * 0.785
        x += rng.uniform(-0.05, 0.05) * sx
        y += rng.uniform(-0.05, 0.05) * sx
    for i, (a, r, s) in enumerate(((0.5, 0.40, 0.24), (2.2, 0.42, 0.20), (3.7, 0.38, 0.27), (5.1, 0.43, 0.18))):
        parts.append(stone((math.cos(a) * r, math.sin(a) * r, -0.05), (s, s * 0.85, s * 0.72), 60 + i, "stone" if i % 2 else "cobble", 0.018, round_=True))
    parts.append(coat(parts[0], lambda p, n: 0.9 * n.z - 0.62 + 0.9 * noise.noise(p * 4 + V(1, 2, 3)), 0.022, sub=2, seed=4))
    parts.append(coat(parts[1], lambda p, n: 0.9 * n.z - 0.80 + 1.0 * noise.noise(p * 5 + V(4, 2, 1)), 0.018, sub=2, seed=5))
    parts += grass([(0.33, -0.29, 0), (-0.50, -0.02, 0), (0.12, 0.40, 0)], 6, 0.17)
    finish("cairn", G, fewer(parts, cobble="stone"), smooth=48, ao_dist=0.35)


def trail_stick():
    """Shows where the way runs under the snow: a grey pole, crooked from the wind, with a red rag, wedged between a few stones."""
    parts = [stick([(0.030, 0, -0.30), (0.012, 0.008, 0.45), (-0.012, 0, 1.15), (-0.050, 0.006, 1.78)], 0.036, "wood_grey", 8, 0.025, 0.12, 5, ends="plank")]
    parts += coil((-0.030, 0.003, 1.500), 0.031, 0.010, 3, sides=9)

    def rag(length, wide, drop, lift, wave):
        def shape(u, v):
            narrow = 1 - 0.45 * v * abs(2 * u - 1)
            return (-0.028 + 0.028 + length * v, 0.022 * math.sin(v * 6 + wave) * v + 0.004, 1.505 + lift - (u - 0.5) * wide * narrow - drop * v * v)
        return cloth(2, 6, shape, "cloth_coral", 0.007, sway=lambda u, v: v)
    parts += [rag(0.46, 0.125, 0.12, 0.010, 0.4), rag(0.30, 0.085, 0.17, -0.018, 2.2)]
    for i, (a, r, s) in enumerate(((0.4, 0.13, 0.20), (2.0, 0.12, 0.25), (3.6, 0.14, 0.18), (5.2, 0.12, 0.23))):
        parts.append(stone((math.cos(a) * r, math.sin(a) * r, -0.07), (s, s * 0.85, s * 0.80), 90 + i, "stone" if i % 2 else "cobble", 0.016, round_=True))
    finish("trail_stick", G, fewer(parts, cobble="stone"), smooth=50, ao_dist=0.3)


def hewn(profile, sides, material="stone", seed=0, jit=0.010, bev=0.012, wobble=0.02):
    """Turned stone: a lathe with few sides, chipped and uneven."""
    q = lathe(profile, sides, material, bev=bev, seg=1, wobble=wobble)
    return jitter(q, jit, 4.0, seed)


def little_bird(at, turn, body="stone", scale=1.0):
    """Carved garden bird."""
    q = [ball(0.052, (0, 0, 0.050), (0.84, 1.18, 0.88), body, 2), ball(0.034, (0, -0.050, 0.094), (0.95, 1.0, 0.95), body, 2), lathe([(0.011, 0), (0, 0.026)], 5, "metal_brass", at=(0, -0.080, 0.092), rot=(math.pi / 2, 0, 0)),
         prism([(-0.017, 0), (0.017, 0), (0.024, 0.075), (-0.024, 0.075)], 0.012, (0, 0.045, 0.052), (-1.15, 0, 0), body, 0.003, 1)]
    q += [ball(0.036, (s * 0.034, 0.008, 0.054), (0.36, 1.25, 0.72), body, 1, rot=(0.25, 0, 0)) for s in (-1, 1)]
    q += [ball(0.0052, (s * 0.021, -0.072, 0.102), (1, 1, 1), "eye_dark", 1) for s in (-1, 1)]
    for o in q[:2]:
        o["convex_edge"] = True
    return place(q, at, (0, 0, turn), scale)


def bird_bath():
    parts = [chunk(block((0, 0, -0.05), (0.52, 0.52, 0.17), random.Random(3), yaw=0.1, sides=4, jit=3, lean=(0.02, 0.08), tilt=0.02, crown=0, chips=3, chip=0.16, corner=1.0), 0.022, "stone", seed=3)]
    parts.append(hewn([(0, 0.10), (0.185, 0.10), (0.190, 0.145), (0.135, 0.185), (0.098, 0.27), (0.085, 0.40), (0.092, 0.52), (0.130, 0.60), (0.180, 0.645), (0, 0.65)], 10, "stone", 1))
    parts.append(lathe([(0.128, 0.565), (0.152, 0.582), (0.152, 0.603), (0.128, 0.620)], 14, "cobble", wobble=0.03))
    for k in range(7):  # carved leaves round the foot
        a = TAU * k / 7
        parts.append(leaf(0.150, 0.085, (math.cos(a) * 0.150, math.sin(a) * 0.150, 0.135), a + math.pi, 1.30, -0.35, 0.18, 2, 3, "stone", 0.014))
    basin = hewn([(0, 0.630), (0.170, 0.632), (0.330, 0.690), (0.425, 0.770), (0.440, 0.812), (0.425, 0.838), (0.385, 0.842), (0.362, 0.815), (0.300, 0.765), (0, 0.740)], 16, "stone", 2, 0.012, 0.0, 0.03)
    basin["convex_edge"] = True
    parts.append(basin)
    parts.append(lathe([(0.372, 0.806), (0, 0.806)], 16, "glass_clear", wobble=0.02))
    parts += [lathe([(r, 0.806), (r + 0.006, 0.811), (r + 0.013, 0.806)], 14, "glass_clear", at=(-0.10, 0.04, 0)) for r in (0.06, 0.125)]
    parts += [leaflet(0.095, 0.065, (0.12, 0.12, 0.812), 0.8, 0.05, 0.1, 0.10, "leaf_prop"), leaflet(0.075, 0.05, (-0.17, -0.12, 0.812), 2.6, 0.05, 0.1, 0.10, "fruit_orange")]
    parts += little_bird((0.325, -0.235, 0.832), -0.95 - 0.4, "cobble", 1.25)
    parts.append(coat(basin, lambda p, n: (0.75 * n.z + 0.35 * (p.xy.length > 0.38) - 0.70 + 0.95 * noise.noise(p * 4.2 + V(0.3, 8.0, 2.0))) if p.xy.length > 0.375 else -1.0, 0.018, sub=1, seed=3))
    for a0, L in ((-2.2, 0.55), (0.9, 0.42)):  # ivy up the stem
        pts = [(math.cos(a0 + 0.9 * f) * r, math.sin(a0 + 0.9 * f) * r, 0.02 + L * f) for f, r in ((0, 0.29), (0.2, 0.22), (0.42, 0.140), (0.68, 0.107), (1.0, 0.112))]
        parts.append(tube([q[:3] for q in spline(pts, 2)], 0.0065, 4, "leaf_prop"))
        for i, p in enumerate(q[:3] for q in spline(pts, 2)):
            if i:
                parts.append(leaflet(0.082, 0.072, p, a0 + 0.12 * i + (0.7 if i % 2 else -0.7), 0.30, 1.1, 0.3, sway=0.2))
    parts += grass([(0.30, -0.18, 0), (-0.25, 0.27, 0)], 9, 0.16)
    finish("bird_bath", G, parts, smooth=45, ao_dist=0.35)


def shingles(a0, a1, b0, b1, rows, cols, seed, material="roof_teal", t=0.022):
    """Rows of wooden shingles between the eave a0-a1 and the ridge b0-b1."""
    rng = random.Random(seed)
    a0, a1, b0, b1 = V(*a0), V(*a1), V(*b0), V(*b1)
    n = (a1 - a0).cross(b0 - a0).normalized()
    n = n if n.z > 0 else -n
    u, v = (a1 - a0).normalized() * 0.018, (b0 - a0).normalized() * 0.018
    lay = [p + q for q in (n * (-0.15 * t - 0.001), n * (-0.15 * t - 0.015)) for p in (a0 + u + v, a1 - u + v, b1 - u, b0 + u)]
    under = from_mesh("underlay", lay, [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], "plank")
    _fix_normals(under)
    metric_uv(under)
    out = [under]
    for r in range(rows):
        f0, f1 = r / rows, min(1.0, (r + 1.28) / rows)
        cut = [0.0] + [(i + (0.5 if r % 2 else 0) + rng.uniform(-0.1, 0.1)) / cols for i in range(0 if r % 2 else 1, cols)] + [1.0]
        for u, v in zip(cut, cut[1:]):
            if v - u < 0.04:
                continue
            m = (u + v) / 2
            lo, hi = a0.lerp(a1, m).lerp(b0.lerp(b1, m), f0), a0.lerp(a1, m).lerp(b0.lerp(b1, m), f1)
            lo = lo + (lo - hi) * rng.uniform(0.0, 0.06)
            w = (a1 - a0).length * (v - u) - 0.006
            out.append(board(lo + n * (t * 1.35), hi + n * t * 0.35, w, t, material, up=n, cuts=0, plain=True, bev=0.006, warp=0.3))
    return out


def notice_board():
    parts = []
    for s in (-1, 1):
        parts.append(board((s * 0.72, 0, -0.06), (s * 0.70, 0, 1.92), 0.115, 0.115, "wood_dark", up=(0, 1, 0), cuts=2, bev=0.018))
        parts.append(board((s * 0.69, 0, 1.46), (s * 0.44, 0, 1.80), 0.065, 0.055, "wood_dark", up=(0, 1, 0), cuts=0))
        parts += [stone((s * (0.72 + dx), dy, -0.05), sz, 80 + i + s, w=0.02) for i, (dx, dy, sz) in enumerate(((0.13, -0.05, (0.21, 0.19, 0.17)), (-0.06, 0.14, (0.22, 0.16, 0.14))))]
    for i in range(5):
        z = 0.765 + i * 0.180
        parts.append(board((-0.655, 0.018, z), (0.655, 0.018, z), 0.174, 0.030, "plank", up=(0, 1, 0), cuts=2, plain=True))
    parts.append(box((1.30, 0.012, 0.92), at=(0, 0.041, 1.12), material="wood_dark", bev=0))
    parts += [board((x, 0.050, 0.67), (x, 0.050, 1.59), 0.085, 0.022, "wood", up=(0, 1, 0), cuts=0) for x in (-0.40, 0.40)]
    for z in (0.655, 1.605):
        parts.append(board((-0.70, -0.006, z), (0.70, -0.006, z), 0.070, 0.075, "wood", up=(0, 1, 0), cuts=1))
    for s in (-1, 1):  # roof
        parts.append(board((s * 0.70, -0.36, 1.765), (s * 0.70, 0.0, 1.965), 0.055, 0.055, "wood_dark", up=(1, 0, 0), cuts=0))
        parts.append(board((s * 0.70, 0.36, 1.765), (s * 0.70, 0.0, 1.965), 0.055, 0.055, "wood_dark", up=(1, 0, 0), cuts=0))
    parts += shingles((-0.90, -0.41, 1.755), (0.90, -0.41, 1.755), (-0.90, 0.0, 1.985), (0.90, 0.0, 1.985), 3, 7, 1)
    parts += shingles((0.90, 0.41, 1.755), (-0.90, 0.41, 1.755), (0.90, 0.0, 1.985), (-0.90, 0.0, 1.985), 3, 7, 2)
    parts.append(board((-0.92, 0, 2.026), (0.92, 0, 2.026), 0.085, 0.040, "wood_dark", cuts=2))
    rng = random.Random(14)

    def note(x, z, w, h, tilt, material, pin, kind):
        y = -0.002
        curl = lambda u, v: (x + (u - 0.5) * w, y - 0.004 - 0.030 * max(0, 0.32 - v) ** 1.4 * (1.2 + math.sin(u * 5 + x * 9)), z + (v - 0.5) * h)
        q = [cloth(3, 4, curl, material, 0.004, sway=lambda u, v: 0.35 * (1 - v) ** 2)]
        fy = y - 0.0075
        if kind == "lines":
            for k in range(4):
                L = w * rng.uniform(0.45, 0.72)
                q.append(box((L, 0.002, 0.009), at=(x - w * 0.36 + L / 2, fy, z + h * (0.24 - 0.15 * k)), material="leather_dark", bev=0))
        elif kind == "fish":
            q.append(prism([(-0.055, 0), (-0.02, -0.026), (0.03, -0.017), (0.045, 0), (0.030, 0.017), (-0.02, 0.026)], 0.003, (x - 0.005, fy, z), material="cloth_teal", bev=0))
            q.append(prism([(0.035, 0), (0.070, -0.022), (0.062, 0), (0.070, 0.022)], 0.003, (x - 0.005, fy, z), material="cloth_teal", bev=0))
        elif kind == "sun":
            q += aim([lathe([(0.030, 0), (0, 0.002)], 10, "cloth_mustard"), rays(0.036, 0.060, 8, 0.013, 0, "cloth_mustard")], (x, fy, z + 0.01), (0, -1, 0))
        elif kind == "bloom":
            q += rosette((x, fy, z + 0.015), 0.046, 5, "cloth_coral", "cloth_mustard", (0, -1, 0), cup=0.03, turn=0.3)
            q.append(prism([(-0.004, -0.085), (0.004, -0.085), (0.004, -0.02), (-0.004, -0.02)], 0.003, (x, fy, z + 0.01), material="cloth_moss", bev=0))
        q += aim([lathe([(0.013, -0.002), (0.015, 0.008), (0, 0.013)], 8, pin)], (x, y - 0.006, z + h * 0.42), (0, -1, 0))
        for o in q:
            o.matrix_world = Matrix.Translation((x, 0, z)) @ Matrix.Rotation(tilt, 4, "Y") @ Matrix.Translation((-x, 0, -z)) @ o.matrix_world
        return q
    for n in ((-0.455, 1.315, 0.27, 0.35, 0.05, "paper", "cloth_coral", "lines"), (-0.125, 1.395, 0.24, 0.22, -0.07, "cloth_cream", "cloth_teal", "fish"), (0.185, 1.270, 0.25, 0.33, 0.04, "paper", "cloth_mustard", "bloom"),
              (0.485, 1.375, 0.21, 0.26, -0.05, "paper", "cloth_indigo", "lines"), (-0.420, 0.905, 0.25, 0.25, -0.06, "cloth_cream", "cloth_mustard", "sun"), (-0.085, 0.985, 0.25, 0.31, 0.06, "paper", "cloth_indigo", "lines"), (0.485, 0.945, 0.24, 0.32, 0.03, "paper", "cloth_coral", "lines")):
        parts += note(*n)
    parts += grass([(-0.86, -0.13, 0), (0.60, -0.16, 0), (0.88, 0.10, 0), (-0.60, 0.16, 0)], 5, 0.18)
    finish("notice_board", G, parts, smooth=45, ao_dist=0.35)


def lantern(r=0.105, h=0.215, sides=6, metal="metal_iron", roof="metal_iron", trim="metal_brass"):
    """Hanging lantern, built downward from its hook ring at the origin. Total drop = h + 0.21."""
    top = -0.135
    parts = [tube([(math.cos(a) * 0.026, 0, -0.028 + math.sin(a) * 0.028) for a in [TAU * k / 10 for k in range(11)]], 0.0065, 5, metal, caps=False),
             lathe([(0, -0.050), (0.017, -0.052), (0.021, -0.066), (0.015, -0.078), (0.028, -0.090), (r * 0.72, top + 0.018), (r * 1.34, top - 0.008), (r * 1.36, top - 0.022), (r * 0.9, top - 0.024), (0, top - 0.024)], sides, roof)]
    parts[-1]["convex_edge"] = True
    z1, z0 = top - 0.022, top - 0.022 - h
    core = lathe([(r * 0.50, z0 + 0.012), (r * 0.70, z0 + h * 0.18), (r * 0.76, z0 + h * 0.48), (r * 0.62, z0 + h * 0.80), (r * 0.44, z1 - 0.004)], 12, "lamp_glow")
    parts.append(core)
    for k in range(sides):
        a = TAU * k / sides
        d, s = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        parts.append(tube([d * r * 0.93 + V(0, 0, z0), d * r * 1.03 + V(0, 0, z0 + h * 0.45), d * r * 0.93 + V(0, 0, z1)], 0.0085, 5, metal))
    parts.append(lathe([(0, z0 - 0.030), (r * 0.50, z0 - 0.030), (r * 1.02, z0 - 0.012), (r * 1.12, z0 + 0.002), (r * 1.08, z0 + 0.014), (0, z0 + 0.014)], sides, metal))
    parts.append(lathe([(0, z0 - 0.066), (0.014, z0 - 0.054), (0.018, z0 - 0.040), (0.010, z0 - 0.028)], 8, trim))
    parts.append(lathe([(r * 1.00, z0 + h * 0.43), (r * 1.09, z0 + h * 0.45), (r * 1.00, z0 + h * 0.47)], sides * 2, trim))
    return parts


def lantern_post():
    parts = [board((0, 0, -0.06), (0.0, 0.0, 2.56), 0.160, 0.160, "wood_dark", up=(0, 1, 0), cuts=4, bev=0.024, w2=0.105, t2=0.105)]
    parts.append(lathe([(0.082, 0), (0.096, 0.024), (0.050, 0.064), (0, 0.082)], 4, "wood_dark", at=(0, 0, 2.545), rot=(0, 0, math.pi / 4)))
    # the arm grew this way: a thick root behind the post, a long bow, a curled tip that keeps the ring from slipping off
    arm = [(0, 0.20, 2.150), (0, -0.05, 2.290), (0, -0.28, 2.392), (0, -0.50, 2.408), (0, -0.625, 2.372), (0, -0.665, 2.440)]
    parts.append(stick([q[:3] for q in spline(arm, 2)], 0.048, "wood_dark", 8, 0.020, 0.14, 3))
    parts.append(stick([(0, -0.030, 1.800), (0, -0.115, 2.02), (0, -0.235, 2.225), (0, -0.400, 2.392)], 0.031, "wood_dark", 7, 0.020, 0.12, 5))
    parts += coil((0, -0.02, 2.292), 0.104, 0.018, 2, sides=10, tilt=-0.45) + coil((0, 0, 1.835), 0.096, 0.020, 2, sides=10)
    parts.append(tube([(0, -0.560, 2.400), (0, -0.560, 2.350), (0, -0.575, 2.332), (0, -0.562, 2.316), (0, -0.545, 2.328)], 0.0085, 5, "wood_dark"))
    parts += coil((0, -0.560, 2.392), 0.033, 0.014, 1, "y", 8)
    parts += [stone((x, y, -0.06), sz, i + 31, "stone", 0.024) for i, (x, y, sz) in enumerate(((0.14, -0.10, (0.29, 0.24, 0.27)), (-0.14, -0.10, (0.24, 0.22, 0.19)), (-0.08, 0.15, (0.28, 0.21, 0.22)), (0.14, 0.13, (0.20, 0.18, 0.14))))]
    pts = []
    for k in range(17):
        f = k / 16
        a = -1.2 + f * 8.6
        r = 0.112 - 0.020 * f + 0.006 * math.sin(k * 1.3)
        pts.append((math.cos(a) * r, math.sin(a) * r, 0.05 + 1.45 * f ** 1.1))
    parts.append(tube(pts, [0.014 - 0.0005 * k for k in range(17)], 5, "leaf_prop"))
    rng = random.Random(6)
    for k in range(1, 17):
        p = V(*pts[k])
        out = math.atan2(p.y, p.x)
        d = out + rng.uniform(-0.6, 0.6)
        for j in range(rng.choice((2, 2, 3, 3, 4)) if k < 15 else 1):  # small bunches, no two leaves alike
            size = (0.150 - 0.0040 * k) * (rng.uniform(0.85, 1.12) if j == 0 else rng.uniform(0.42, 0.80))
            at = p + V(math.cos(out), math.sin(out), 0) * rng.uniform(0.0, 0.014) + V(0, 0, rng.uniform(-0.035, 0.035) if j else 0)
            parts.append(leaflet(size, size * rng.uniform(0.62, 0.84), at, out + rng.uniform(-1.3, 1.3), rng.uniform(-0.35, 0.70), rng.uniform(0.9, 1.7), rng.uniform(0.18, 0.5), sway=0.25,
                                 wide=(1.0, rng.uniform(0.40, 0.64)), rnd=rng.random()))
        if k in (4, 9, 14):
            n = V(math.cos(d), math.sin(d), 0.35)
            parts += bloom(p + n * 0.050, 0.037, 5, "petal_white", normal=n, sway=0.25, foot=p)
    parts += grass([(0.02, -0.24, 0), (0.28, 0.03, 0), (-0.28, 0.04, 0)], 4, 0.19)
    piv = (0, -0.562, 2.322)
    finish("lantern_post", G, parts, children={"lamp": dict(parts=place(lantern(trim="metal_iron"), piv), pivot=piv)}, smooth=50, ao_dist=0.5)


def lantern_stone():
    """A small stone lantern by the road. Six sided hat with lifted corners, one of them knocked off long ago, and three
    pebbles that a passer-by has piled up on the foot."""
    parts = [chunk(block((0, 0, -0.05), (0.47, 0.47, 0.150), random.Random(5), yaw=0.2, sides=4, jit=4, lean=(0.02, 0.10), tilt=0.02, crown=0, chips=4, chip=0.18, corner=1.0), 0.022, "stone", seed=5)]
    parts.append(hewn([(0, 0.08), (0.142, 0.08), (0.128, 0.135), (0.092, 0.20), (0.088, 0.29), (0.122, 0.345), (0.188, 0.372), (0.196, 0.410), (0.176, 0.425), (0, 0.425)], 6, "stone", 6, 0.008, 0.012))
    for k in range(3):  # little pillars hold the hat
        a = 0.52 + TAU * k / 3
        parts.append(chunk(block((math.cos(a) * 0.122, math.sin(a) * 0.122, 0.405), (0.066, 0.070, 0.205), random.Random(k + 2), yaw=a, sides=4, jit=5, lean=(-0.03, 0.05), tilt=0.02, crown=0, chips=1, chip=0.2, corner=0.8), 0.010, "stone", seed=k))
    core = lathe([(0.052, 0.420), (0.082, 0.455), (0.090, 0.510), (0.074, 0.570), (0.045, 0.610)], 10, "lamp_glow")
    parts.append(core)
    rows = []
    for r, z, lift in ((0.150, 0.592, 0.0), (0.272, 0.568, 0.030), (0.304, 0.596, 0.044), (0.212, 0.668, 0.014), (0.122, 0.738, 0.0), (0.060, 0.772, 0.0)):
        row = []
        for i in range(12):
            a = TAU * i / 12 + 0.26
            edge = i % 2 == 0
            rr = r * (1.0 if edge else 0.845) * (1 + 0.05 * noise.noise(V(math.cos(a) * 1.4, math.sin(a) * 1.4, z * 3)))
            if i == 8 and r > 0.25:  # the lost corner
                rr *= 0.86
            row.append((math.cos(a) * rr, math.sin(a) * rr, z + (lift if edge and i != 8 else 0.0)))
        rows.append(row)
    hat = metric_uv(bevel(loft(rows, "stone"), 0.012, 1, 32))
    parts.append(hat)
    parts.append(lathe([(0, 0.765), (0.046, 0.772), (0.056, 0.796), (0.034, 0.830), (0, 0.854)], 7, "stone", wobble=0.1))
    plain = loft(rows, "stone")  # moss on the hat without its bevels: a third of the triangles
    parts.append(coat(plain, lambda p, n: 0.85 * n.z - 0.66 + 1.9 * (p.y - 0.4 * p.x) + 0.7 * noise.noise(p * 5.0 + V(3.0, 1.0, 6.0)) + 0.55 * noise.noise(p * 15.0), 0.016, "nest_moss", sub=2, seed=6))
    bpy.data.objects.remove(plain)
    _face_attr(parts[-1].data, "rnd", 0.6)
    for i, (x, y, z, s) in enumerate(((0.165, -0.150, 0.088, 0.120), (0.160, -0.146, 0.138, 0.088), (0.166, -0.150, 0.176, 0.058))):
        parts.append(stone((x, y, z), (s, s * 0.9, s * 0.52), 90 + i, "stone", 0.10 * s, round_=True))
    parts.append(stone((-0.285, 0.075, -0.03), (0.130, 0.110, 0.085), 95, "stone", 0.014))  # and the corner still lies there
    parts += grass([(-0.24, -0.19, 0), (0.25, 0.17, 0), (0.02, 0.29, 0)], 3, 0.18)
    finish("lantern_stone", G, parts, smooth=48, ao_dist=0.3)


def charred(a, b, r, seed, sides=9):
    """Firewood: a short log whose upper end is burnt black."""
    q = log(a, b, r, r * 0.86, sides, "bark", rings=(1.0, 0.55), cuts=3, seed=seed)
    n = sides
    paint(q[0], "hair_dark", lambda c, i: i >= 2 * n + (seed * 3 % 5))
    for o in q[-2:]:
        o.data.materials.clear()
        o.data.materials.append(mat("hair_dark"))
    return q


def campfire():
    rng = random.Random(17)
    parts = []
    n = 11
    for i in range(n):
        a = TAU * i / n + rng.uniform(-0.05, 0.05)
        k = rng.uniform(0.86, 1.16)
        parts.append(stone((math.cos(a) * 0.560, math.sin(a) * 0.560, -0.045), (0.285 * k, 0.250 * k, 0.250 * k * rng.uniform(0.85, 1.1)), 100 + i, ("stone", "cobble", "stone_dark")[i % 3 if i != 4 else 0], 0.022, round_=i % 2 == 0, turn=a))
    ash = lathe([(0.50, 0.004), (0.42, 0.030), (0.28, 0.050), (0.12, 0.075), (0, 0.080)], 16, "stone_dark", wobble=0.16)
    jitter(ash, 0.018, 7, 2)
    ash["convex_edge"] = True
    parts.append(ash)
    for i in range(9):  # dead coals
        a, r = i * 2.4, 0.10 + 0.032 * i
        parts.append(stone((math.cos(a) * r, math.sin(a) * r, 0.030), (0.085, 0.075, 0.065), 130 + i, "hair_dark", 0.010, round_=True))
    for i in range(5):  # logs leaning on each other
        a = TAU * i / 5 + 0.35
        d = V(math.cos(a), math.sin(a), 0)
        s = V(-d.y, d.x, 0) * 0.055
        parts += charred(d * 0.400 + V(0, 0, 0.055), -d * 0.050 + s + V(0, 0, 0.465 + 0.03 * (i % 2)), 0.054 + 0.006 * (i % 3), i)
    # a stick with something sweet on it
    a, b = V(0.92, -0.62, 0.02), V(0.19, -0.13, 0.47)
    parts.append(stick([a, a.lerp(b, 0.5) + V(0, 0, 0.01), b], 0.013, "wood", 6, 0.007))
    parts += aim([lathe([(0, -0.035), (0.026, -0.034), (0.034, -0.024), (0.035, 0.022), (0.027, 0.033), (0, 0.035)], 10, "petal_white")], a.lerp(b, 0.93), b - a)
    parts += grass([(0.76, 0.20, 0), (-0.70, -0.30, 0), (-0.42, 0.66, 0)], 4, 0.16)
    finish("campfire", G, fewer(parts, cobble="stone", wood="plank"), smooth=48, ao_dist=0.4, views=[(-32, 28), (0, 12), (90, 12), (148, 48)])


def brazier():
    parts = []
    z = 0.62
    parts.append(lathe([(0, z - 0.020), (0.120, z - 0.012), (0.215, z + 0.030), (0.268, z + 0.095), (0.262, z + 0.105), (0.205, z + 0.050), (0, z + 0.020)], 16, "metal_iron", wobble=0.02))
    parts[-1]["convex_edge"] = True
    for k in range(3):  # legs sweep out to flat feet
        a = TAU * k / 3 + math.pi / 2
        d = V(math.cos(a), math.sin(a), 0)
        pts = [d * 0.268 + V(0, 0, z + 0.275), d * 0.300 + V(0, 0, z + 0.10), d * 0.215 + V(0, 0, z - 0.08), d * 0.180 + V(0, 0, 0.30), d * 0.290 + V(0, 0, 0.035), d * 0.360 + V(0, 0, 0.016)]
        parts.append(tube([q[:3] for q in spline(pts, 2)], [0.017, 0.018, 0.019, 0.020, 0.021, 0.021, 0.021, 0.021, 0.022, 0.024, 0.026], 6, "metal_iron"))
        parts.append(ball(0.028, pts[0] + V(0, 0, 0.022), (1, 1, 1), "metal_brass", 1))
    parts.append(lathe([(0.180, 0.300), (0.196, 0.306), (0.196, 0.326), (0.180, 0.332), (0.180, 0.300)], 18, "metal_iron"))
    for k in range(12):  # basket straps
        if k % 4 == 3:
            continue
        a = TAU * k / 12
        d = V(math.cos(a), math.sin(a), 0)
        parts.append(board(d * 0.262 + V(0, 0, z + 0.085), d * 0.302 + V(0, 0, z + 0.262), 0.034, 0.010, "metal_iron", up=d, cuts=0, plain=True))
    for r0, r1, z0, h in ((0.294, 0.310, z + 0.250, 0.034), (0.270, 0.286, z + 0.105, 0.030)):
        parts.append(lathe([(r0, z0 - h / 2), (r1, z0 - h / 2 + 0.005), (r1, z0 + h / 2 - 0.005), (r0, z0 + h / 2), (r0, z0 - h / 2)], 20, "metal_iron"))
    rng = random.Random(4)
    for i in range(13):
        a, r = i * 2.4, 0.062 * math.sqrt(i + 0.3)
        parts.append(stone((math.cos(a) * r, math.sin(a) * r, z + 0.075 - 0.10 * r + 0.012 * (i % 3)), (0.115, 0.105, 0.095), 150 + i, "hair_dark" if i % 4 else "stone_dark", 0.012, round_=True))
    parts += charred((-0.19, -0.11, z + 0.135), (0.175, 0.080, z + 0.285), 0.042, 2) + charred((0.16, -0.13, z + 0.150), (-0.10, 0.14, z + 0.270), 0.040, 5) + charred((-0.03, 0.19, z + 0.140), (0.02, -0.155, z + 0.300), 0.038, 8)
    finish("brazier", G, parts, smooth=48, ao_dist=0.4)


# ================================================================== harbour
class Hull:
    """Clinker built boat, bow toward -Y, z = 0 is the waterline. point(s, t): s 0 bow .. 1 stern, t 0 keel .. 1 rail."""

    def __init__(self, L, half, stern, rail, bow, aft, keel, rake=0.36, wide=0.55, lap=0.016, thick=0.022):
        self.L, self.half, self.stern, self.rail, self.bow, self.aft, self.keel, self.rake, self.wide, self.lap, self.thick = L, half, stern, rail, bow, aft, keel, rake, wide, lap, thick
        self.S = (0.0, 0.05, 0.13, 0.25, 0.40, 0.55, 0.70, 0.85, 1.0)

    def breadth(self, s):
        w = self.wide
        return self.half * math.sin(math.pi / 2 * (s / w) ** 0.72) if s < w else self.half - (self.half - self.stern) * ((s - w) / (1 - w)) ** 2

    def sheer(self, s):
        w = self.wide
        return self.rail + (self.bow - self.rail) * (1 - s / w) ** 2 if s < w else self.rail + (self.aft - self.rail) * ((s - w) / (1 - w)) ** 2

    def point(self, s, t, side=1):
        th = t * math.pi / 2
        x = self.breadth(s) * (0.80 * math.sin(th) ** 0.85 + 0.20 * t)
        zk = self.keel * (1 - 0.35 * max(0, (s - 0.6) / 0.4) ** 2)
        z = zk + (self.sheer(s) - zk) * (0.62 * (1 - math.cos(th)) + 0.38 * t ** 1.5)
        y0, y1 = -self.L / 2 + self.rake * (1 - t) ** 1.7, self.L / 2 - 0.10 * (1 - t)
        return V(side * x, y0 + (y1 - y0) * s, z)

    def s_at(self, y, t):
        y0, y1 = -self.L / 2 + self.rake * (1 - t) ** 1.7, self.L / 2 - 0.10 * (1 - t)
        return max(0.0, min(1.0, (y - y0) / (y1 - y0)))

    def inside(self, y, z):
        """Half width of the inside at (y, z)."""
        lo, hi = 0.0, 1.0
        for _ in range(24):
            m = (lo + hi) / 2
            if self.point(self.s_at(y, m), m).z < z:
                lo = m
            else:
                hi = m
        return self.point(self.s_at(y, lo), lo).x - self.thick

    def out(self, s, t, side):
        a, b = self.point(s, max(0, t - 0.04), side), self.point(s, min(1, t + 0.04), side)
        d = b - a
        return V(side * d.z, 0, -side * d.x).normalized() if d.length > 1e-5 else V(side, 0, 0)

    def planks(self, slots, inner="wood"):
        parts = []
        n = len(slots)
        for side in (-1, 1):
            for k, slot in enumerate(slots):
                t0, t1 = k / n, (k + 1) / n
                rows = []
                for s in self.S:
                    a, b = self.point(s, t0, side), self.point(s, t1, side)
                    na, nb = self.out(s, (t0 + t1) / 2, side), self.out(s, (t0 + t1) / 2, side)
                    fade = min(1.0, s / 0.10)
                    if s == 0:
                        a.x = b.x = side * 0.012
                    lap = self.lap * (0.3 + 0.7 * fade) if k else 0
                    drop = (a - b).normalized() * (0.016 if k else 0)
                    rows.append([a + drop + na * lap, b + nb * 0.002, b - nb * self.thick * (0.35 + 0.65 * fade), a + drop - na * (self.thick - lap) * (0.35 + 0.65 * fade)])
                q = loft(rows, slot)
                _fix_normals(q)
                q["convex_edge"] = True
                if inner:
                    paint(q, inner, lambda c, i: i < 4 * (len(self.S) - 1) and i % 4 in (1, 2))
                parts.append(q)
        return parts

    def rails(self, w=0.050, h=0.045, material="wood_dark"):
        parts = []
        for side in (-1, 1):
            rows = []
            for s in self.S:
                c = self.point(s, 1.0, side)
                if s == 0:
                    c.x = side * 0.02
                o = V(side, -0.35 if s < 0.2 else 0, 0).normalized()
                rows.append([c + o * u + V(0, 0, v) for u, v in ((-w * 0.52, -0.006), (w * 0.52, -0.012), (w * 0.52, h * 0.7), (w * 0.34, h), (-w * 0.34, h), (-w * 0.52, h * 0.7))])
            q = loft(rows, material)
            _fix_normals(q)
            q["convex_edge"] = True
            parts.append(q)
        return parts

    def stem(self, w=0.060, d=0.085, head=0.12, material="wood_dark"):
        """Stem post and keel in one sweep, with a rounded head above the rail."""
        line = [self.point(0, t) for t in (1.0, 0.8, 0.6, 0.42, 0.26, 0.12)]
        for q in line:
            q.x = 0
        d0 = (line[0] - line[1]).normalized()
        pts = [line[0] + d0 * head, line[0] + d0 * head * 0.45] + line
        pts += [V(0, self.point(s, 0).y, self.point(s, 0).z) for s in (0.10, 0.35, 0.65, 0.88, 1.0)]
        rows = []
        for i, c in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            o = V(0, t.z, -t.y)  # away from the boat
            o = o if (o.y < 0 or o.z < 0) else -o
            k = 0.72 if i == 0 else 1.0
            ww, dd = w * k / 2, d * (0.8 if i == 0 else 1.0)
            rows.append([c + V(x, 0, 0) + o * v for x, v in ((-ww, -0.02), (-ww, dd * 0.75), (-ww * 0.5, dd), (ww * 0.5, dd), (ww, dd * 0.75), (ww, -0.02))])
        q = loft(rows, material)
        _fix_normals(q)
        q["convex_edge"] = True
        return [q]

    def transom(self, slot="wood", trim="wood_dark", t=0.040):
        pts = [self.point(1.0, k / 6, 1) for k in range(7)]
        outline = [(p.x - 0.004, p.z) for p in pts]
        mid = max(p.z for p in pts)
        top = [(outline[-1][0] * f, mid + 0.075 * (1 - f * f)) for f in (0.6, 0.2, -0.2, -0.6)]
        poly = outline + top + [(-x, z) for x, z in reversed(outline)][:-1]
        q = prism(poly, t, (0, 0, 0), (0, 0, 0), slot, 0.008, 1)
        for v in q.data.vertices:  # follow the rake of the stern
            f = (v.co.z - pts[0].z) / (mid - pts[0].z)
            v.co.y += self.L / 2 - 0.10 * (1 - min(1, f)) - 0.012
        return [q]

    def ribs(self, at, w=0.040, d=0.030, top=0.93, material="wood_dark"):
        parts = []
        for s in at:
            for side in (-1, 1):
                rows = []
                for t in (0.04, 0.25, 0.45, 0.65, 0.82, top):
                    p, n = self.point(s, t, side), self.out(s, t, side)
                    p = p - n * (self.thick * 0.6)
                    rows.append([p + V(0, -w / 2, 0), p - n * d + V(0, -w / 2, 0), p - n * d + V(0, w / 2, 0), p + V(0, w / 2, 0)])
                q = loft(rows, material)
                _fix_normals(q)
                parts.append(q)
        return parts

    def seat(self, y, z, w, t=0.038, material="plank", n=1):
        """Bench across the boat, top at z."""
        out = []
        for i in range(n):
            yy = y + (i - (n - 1) / 2) * (w / n)
            hx = min(self.inside(yy - w / n / 2, z - t / 2), self.inside(yy + w / n / 2, z - t / 2)) + 0.010
            out.append(board((-hx, yy, z - t / 2), (hx, yy, z - t / 2), w / n - 0.006, t, material, cuts=2, bev=0.011, warp=0.5))
        return out

    def bench(self, y, z, w, low):
        """The solid shape of a seat, down to the floor."""
        hx = min(self.inside(yy, z - 0.02) for yy in (y - w / 2, y + w / 2)) + 0.02
        return [box((2 * hx, w, z - low), at=(0, y, (z + low) / 2), material="wood", bev=0.0)]

    def floor(self, y0, y1, z, count, w, material="plank"):
        out = []
        for i in range(count):
            x = (i - (count - 1) / 2) * w
            ys = [y0 + (y1 - y0) * k / 60 for k in range(61)]
            ys = [y for y in ys if self.inside(y, z - 0.011) > abs(x) + w / 2 - 0.022]
            if len(ys) < 9:
                continue
            out.append(board((x, ys[0], z), (x, ys[-1], z), w - 0.008, 0.022, material, cuts=3, warp=0.4))
        return out

    def collider(self, floor_z, wall=0.05):
        rows = []
        for s, open_ in ((0.0, 0), (0.14, 0), (0.15, 1), (0.40, 1), (0.70, 1), (0.955, 1), (0.96, 0), (1.0, 0)):
            pts = [self.point(s, t) for t in (0.0, 0.42, 0.74, 1.0)]
            top = pts[3].z + 0.045
            ox = [max(p.x, 0.03) for p in pts]
            fz = floor_z if open_ else top - 0.004
            bx = max(0.03, self.inside(pts[2].y, max(floor_z, pts[0].z + 0.02)) - 0.02) if open_ else max(0.02, ox[3] - wall)
            y = [p.y for p in pts]
            ring = [(ox[3], y[3], top), (ox[2], y[2], pts[2].z), (ox[1], y[1], pts[1].z), (0, y[0], pts[0].z - 0.05), (-ox[1], y[1], pts[1].z), (-ox[2], y[2], pts[2].z), (-ox[3], y[3], top),
                    (-max(0.02, ox[3] - wall), y[3], top), (-bx, y[3], fz), (bx, y[3], fz), (max(0.02, ox[3] - wall), y[3], top)]
            rows.append(ring)
        q = loft(rows, "wood")
        _fix_normals(q)
        return q


def finish_boat(name, h, parts, kids, **kw):
    """finish_solid() for a hull: adds the invisible lid that lies in the opening, level with the rail, and lets the light into the bow."""
    import nature
    import swlib
    keep, close = swlib.bake, nature.airtight
    rows = [[h.point(s, 1.0, side) for side in (-1, 1)] for s in h.S]
    for k, row in enumerate(rows):
        for p in row:
            p.x *= 1.0 if k else 0.0
            p.z += 0.012
    verts = [p for row in rows for p in row]
    lid = from_mesh("lid", verts, [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(len(rows) - 1)], "water_lid")
    if lid.data.polygons[-1].normal.z < 0:
        lid.data.flip_normals()

    def bake_hull(objs, *a, **k):
        for o in objs:
            if o.name.startswith("water_lid"):
                o.hide_render = True
                for key in ("rnd", "edge", "sway"):
                    if key in o.data.attributes:
                        o.data.attributes.remove(o.data.attributes[key])
        seen = [o for o in objs if not o.name.startswith("water_lid")]
        keep(seen, *a, **k)
        for o in seen:  # planks meet in the bow, where no ray gets out: that must not turn black
            col = o.data.color_attributes["Col"]
            v = np.zeros(len(col.data) * 4, dtype=np.float32)
            col.data.foreach_get("color", v)
            v[0::4] = np.maximum(v[0::4], 0.34)
            col.data.foreach_set("color", v)

    # the lid needs no second side, and thin things in the rigging would cost too many triangles
    def close_hull(ps, *a, **k):
        return {} if lid in ps or ps is kids.get("sail", {}).get("parts") else close(ps, *a, **k)

    swlib.bake, nature.airtight = bake_hull, close_hull
    try:
        return finish_solid(name, G, parts, dict(kids, water_lid=dict(parts=[lid], pivot=(0, 0, 0))), **kw)
    finally:
        swlib.bake, nature.airtight = keep, close


def oar(L_in, L_out, tilt, side, blade="paint_coral"):
    """Oar along +X/-X from its lock at the origin. The handle points inboard."""
    d = V(side * math.cos(tilt), 0, -math.sin(tilt))
    up = V(0, 0, 1)
    parts = [stick([-d * (L_in - 0.10), d * 0.2, d * (L_out - 0.46)], 0.0225, "wood", 8, 0.0185),
             stick([-d * L_in, -d * (L_in - 0.12)], 0.0165, "leather_tan", 8, 0.0185),
             stick([-d * 0.075, d * 0.075], 0.0275, "leather_dark", 8, 0.0275)]
    n = d.cross(V(0, 1, 0)).normalized()
    n = n if n.z > 0 else -n

    def slab(f0, f1, slot):
        rows = []
        for f in [f0 + (f1 - f0) * k / 3 for k in range(4)]:
            x = L_out - 0.52 + 0.52 * f
            h = 0.020 + 0.056 * math.sin(math.pi / 2 * min(1, max(0, f - 0.05) / 0.45)) ** 1.2
            h *= 1 - 0.30 * max(0, (f - 0.86) / 0.14) ** 2
            t = 0.018 - 0.009 * f
            c = d * x
            rows.append([c + n * h * a + V(0, t * b, 0) for a, b in ((-1, -0.35), (-0.0, -1), (1, -0.35), (1, 0.35), (0, 1), (-1, 0.35))])
        q = loft(rows, slot)
        _fix_normals(q)
        q["convex_edge"] = True
        return q
    return parts + [slab(0.0, 0.72, "plank"), slab(0.72, 1.0, blade)]


def rope_coil(at, r, turns=3, thick=0.016, seed=0, tail=None):
    """Loose coil of rope lying flat."""
    rng = random.Random(seed)
    pts = []
    m = 11
    for k in range(turns * m + 1):
        a = TAU * k / m
        rr = r * (1 - 0.13 * (k // m) + 0.05 * math.sin(a * 1.5 + seed))
        pts.append(V(at[0] + math.cos(a) * rr, at[1] + math.sin(a) * rr, at[2] + thick + (k / m) * thick * 1.15 * (1 if turns > 1 else 0)))
    if tail:
        pts = [V(*t) for t in tail] + pts
    return tube(pts, thick, 5, "rope")


def rowboat():
    h = Hull(3.8, 0.70, 0.46, 0.40, 0.66, 0.50, -0.20)
    parts = h.planks(["plank_white", "plank_white", "plank_white", "plank_white", "paint_teal"])
    parts += h.rails() + h.stem() + h.transom("paint_teal") + h.ribs((0.22, 0.38, 0.62, 0.80))
    parts += h.floor(-1.05, 1.62, -0.095, 5, 0.142)
    parts += h.seat(-0.98, 0.215, 0.26, n=2) + h.seat(-0.06, 0.195, 0.27, n=2) + h.seat(1.42, 0.225, 0.52, n=3)
    for y, z in ((-0.06, 0.155), (-0.98, 0.175)):  # knee under each bench
        parts.append(board((0, y, -0.09), (0, y, z), 0.075, 0.055, "wood_dark", up=(0, 1, 0), cuts=0))
    lock = {}
    for side in (-1, 1):
        y = 0.26
        c = h.point(h.s_at(y, 1), 1, side)
        parts.append(box((0.085, 0.20, 0.035), at=(c.x - side * 0.004, y, c.z + 0.055), material="wood", bev=0.010, seg=1))
        p = V(c.x, y, c.z + 0.118)
        parts.append(tube([p + V(0, -0.034, 0.045), p + V(0, -0.036, 0.0), p + V(0, -0.022, -0.030), p + V(0, 0.022, -0.030), p + V(0, 0.036, 0.0), p + V(0, 0.034, 0.045)], 0.0085, 6, "metal_iron"))
        parts.append(tube([p + V(0, 0, -0.055), p + V(0, 0, -0.030)], 0.010, 6, "metal_iron"))
        lock[side] = p
    # ring and mooring line at the bow, a cushion for the passenger
    b = h.point(0.0, 1.0)
    parts.append(rope_coil((0.03, -1.36, -0.02 + 0.16), 0.115, 3, 0.017, 2, tail=[(0.0, b.y + 0.065, b.z + 0.055), (0.03, -1.70, 0.30), (0.12, -1.50, 0.19)]))
    parts.append(board((-0.20, -1.36, 0.125), (0.20, -1.36, 0.125), 0.34, 0.03, "plank", cuts=0))
    cush = box((0.46, 0.36, 0.085), at=(0.0, 1.42, 0.262), rot=(0, 0, 0.06), material="cloth_coral", bev=0.034, seg=2)
    deform(cush, lambda p: V(p.x, p.y, p.z + (0.016 if p.z > 0.26 else 0) * math.cos(min(1.5, abs(p.x) * 5)) * math.cos(min(1.5, abs(p.y - 1.42) * 6))))
    parts += [cush, lathe([(0.018, 0), (0, 0.006)], 7, "cloth_cream", at=(0, 1.42, 0.318))]
    # with its benches: whoever jumps in stands on them, not with the legs through them
    kids = {"col_hull": dict(parts=[h.collider(-0.08)] + h.bench(-0.98, 0.215, 0.26, -0.08) + h.bench(-0.06, 0.195, 0.27, -0.08) + h.bench(1.42, 0.245, 0.52, -0.08), pivot=(0, 0, 0))}
    for side, nm in ((1, "oar_l"), (-1, "oar_r")):
        p = lock[side]
        kids[nm] = dict(parts=fewer(place(oar(0.60, 1.85, math.asin((p.z - 0.030) / 1.85), side), p), wood="plank", leather_tan="leather_dark"), pivot=tuple(p))
    print("ROWBOAT", {k: [round(x, 3) for x in v["pivot"]] for k, v in kids.items()}, "rail mid", round(h.sheer(0.5), 3), "floor -0.084")
    finish_boat("rowboat", h, fewer(parts, cloth_cream="plank_white", metal_iron="wood_dark"), kids, smooth=45, ao_dist=0.7, ground=False, person=False, views=[(-32, 24), (0, 10), (90, 10), (148, 42)])


def grainy(points, radii, sides=9, seed=0, twist=1.2, ridge=0.13, lump=0.20, material="wood_grey", tips=(True, True), steps=1):
    """Weathered branch: the grain runs round it in a slow spiral and the ends are broken off to splinters."""
    pts = spline([tuple(V(*p)) + (r,) for p, r in zip(points, radii)], steps) if steps > 1 else [tuple(V(*p)) + (r,) for p, r in zip(points, radii)]
    P, R = [V(*p[:3]) for p in pts], [p[3] for p in pts]
    F = frame(P)
    rng = random.Random(seed)
    rows, s = [], 0.0
    for k, (c, t, u, w) in enumerate(F):
        if k:
            s += (P[k] - P[k - 1]).length
        ring = []
        for i in range(sides):
            a = TAU * i / sides + twist * s
            rr = R[k] * (1 + ridge * (1 if i % 2 else -1) * (0.6 + 0.8 * abs(noise.noise(V(i * 1.9, s * 2, seed)))) + lump * noise.noise(V(math.cos(a) * 1.2 + seed, math.sin(a) * 1.2, s * 2.4)))
            ring.append(c + (u * math.cos(a) + w * math.sin(a)) * rr)
        rows.append(ring)
    if tips[0]:
        c, t = P[0], F[0][1]
        rows.insert(0, [q.lerp(c, 0.55) - t * R[0] * rng.uniform(0.2, 1.5) for q in rows[0]])
    if tips[1]:
        c, t = P[-1], F[-1][1]
        rows.append([q.lerp(c, 0.55) + t * R[-1] * rng.uniform(0.2, 1.6) for q in rows[-1]])
    q = loft(rows, material)
    q["convex_edge"] = True
    return q


def driftwood_a():  # a long bleached trunk half sunk in the sand
    parts = [grainy([(-0.95, 0.10, 0.06), (-0.55, 0.02, 0.13), (-0.10, -0.05, 0.12), (0.35, 0.02, 0.15), (0.72, 0.12, 0.23), (0.98, 0.16, 0.38)], [0.125, 0.150, 0.135, 0.125, 0.095, 0.060], 13, 3, 1.6, 0.085, 0.20, steps=2)]
    parts.append(grainy([(-0.28, -0.05, 0.14), (-0.20, -0.20, 0.27), (-0.22, -0.33, 0.44), (-0.12, -0.42, 0.56)], [0.070, 0.056, 0.042, 0.026], 8, 5, 2.5, 0.13, 0.22, tips=(False, True), steps=2))
    parts.append(grainy([(0.32, 0.03, 0.16), (0.42, 0.22, 0.20), (0.58, 0.38, 0.16), (0.70, 0.52, 0.05)], [0.062, 0.050, 0.038, 0.028], 8, 6, 2.5, 0.13, 0.22, tips=(False, True), steps=2))
    parts.append(grainy([(-0.68, 0.05, 0.16), (-0.76, 0.12, 0.30), (-0.88, 0.14, 0.38)], [0.055, 0.042, 0.026], 7, 7, 2.5, 0.13, 0.22, tips=(False, True)))
    finish("driftwood_a", G, parts, smooth=36, ao_dist=0.35, views=LOW)


def driftwood_b():  # a root crown the sea has washed clean, standing on its arms
    c = V(0.0, 0.02, 0.42)
    parts = [grainy([(0.10, 0.10, 0.36), (0.02, 0.03, 0.52), (-0.10, -0.02, 0.72), (-0.13, 0.0, 0.95), (-0.02, 0.05, 1.16), (0.12, 0.05, 1.27)], [0.150, 0.150, 0.110, 0.082, 0.056, 0.032], 12, 11, 2.6, 0.11, 0.24, steps=2)]
    arms = (((0.30, -0.24, 0.30), (0.52, -0.42, -0.02), 0.080), ((-0.28, -0.22, 0.34), (-0.50, -0.30, -0.02), 0.085), ((-0.20, 0.30, 0.30), (-0.34, 0.50, -0.02), 0.072), ((0.36, 0.20, 0.36), (0.60, 0.26, -0.02), 0.078), ((0.02, -0.34, 0.42), (0.06, -0.56, 0.24), 0.055))
    for i, (m, e, r) in enumerate(arms):
        parts.append(grainy([c + V(0, 0, 0.02), c.lerp(V(*m), 0.55) + V(0, 0, 0.06), m, V(*m).lerp(V(*e), 0.55) + V(0.02, 0.0, 0.03), e], [0.125, r * 1.25, r, r * 0.72, r * 0.45], 8, 20 + i, 2.4, 0.13, 0.26, tips=(False, True), steps=2))
    parts.append(grainy([(-0.12, -0.01, 0.78), (-0.26, -0.06, 0.90), (-0.34, -0.05, 1.05)], [0.050, 0.036, 0.022], 7, 31, 2.5, 0.13, 0.22, tips=(False, True), steps=2))
    parts.append(grainy([(-0.08, 0.01, 0.98), (0.02, -0.10, 1.05), (0.13, -0.16, 1.03)], [0.040, 0.028, 0.017], 7, 32, 2.5, 0.13, 0.22, tips=(False, True), steps=2))
    finish("driftwood_b", G, parts, smooth=36, ao_dist=0.35)


def bell(r, h, material="metal_brass", clapper=True, sides=18):
    """Bell hanging from the origin; total drop about 1.25 h."""
    k = 0.30 * h
    prof = [(0, -0.10 * h), (0.30 * r, -0.10 * h), (0.46 * r, -0.14 * h), (0.56 * r, -0.26 * h), (0.62 * r, -0.52 * h), (0.74 * r, -0.80 * h), (0.93 * r, -1.00 * h), (1.0 * r, -1.10 * h), (0.965 * r, -1.13 * h), (0.86 * r, -1.09 * h), (0.60 * r, -0.76 * h), (0.42 * r, -0.30 * h), (0, -0.24 * h)]
    q = lathe(prof, sides, material)
    q["convex_edge"] = True
    parts = [q, lathe([(0.625 * r, -0.50 * h), (0.665 * r, -0.525 * h), (0.655 * r, -0.565 * h)], sides, material), lathe([(0.80 * r, -0.86 * h), (0.86 * r, -0.885 * h), (0.86 * r, -0.92 * h)], sides, material)]
    parts.append(tube([(math.cos(a) * 0.20 * r, 0, -0.06 * h + math.sin(a) * 0.09 * h) for a in [TAU * i / 9 for i in range(10)]], 0.055 * r, 5, "metal_iron", caps=False))
    if clapper:
        parts.append(tube([(0, 0, -0.24 * h), (0, 0, -1.10 * h)], 0.045 * r, 5, "metal_iron"))
        parts.append(ball(0.17 * r, (0, 0, -1.14 * h), (1, 1, 1.1), "metal_iron", 2))
    return parts


def buoy():
    parts = []
    prof = [(0, -0.46), (0.16, -0.46), (0.30, -0.34), (0.50, -0.14), (0.565, 0.02), (0.565, 0.13), (0.50, 0.24), (0.40, 0.32), (0.34, 0.345), (0, 0.345)]
    q = lathe(prof, 20, "paint_coral", wobble=0.01)
    q["convex_edge"] = True
    paint(q, "plank_white", lambda c, i: 0.02 < c.z < 0.13)
    paint(q, "metal_iron", lambda c, i: c.z < -0.30)
    parts.append(q)
    for a0 in range(4):  # hanging ropes to hold on to
        a = TAU * a0 / 4 + 0.4
        pts = [(math.cos(a + TAU / 4 * f) * (0.590 + 0.02 * math.sin(math.pi * f)), math.sin(a + TAU / 4 * f) * (0.590 + 0.02 * math.sin(math.pi * f)), 0.150 - 0.105 * math.sin(math.pi * f)) for f in [k / 6 for k in range(7)]]
        parts.append(tube(pts, 0.015, 5, "rope"))
        parts.append(ball(0.034, pts[0], (1, 1, 1), "metal_iron", 1))
    parts.append(coat(q, lambda p, n: 0.55 * noise.noise(p * 5) + 0.26 - abs(p.z + 0.02) * 6, 0.014, sub=1, seed=2))
    top = 1.42
    for k in range(4):
        a = TAU * k / 4 + math.pi / 4
        d = V(math.cos(a), math.sin(a), 0)
        parts.append(tube([d * 0.375 + V(0, 0, 0.30), d * 0.305 + V(0, 0, 0.72), d * 0.215 + V(0, 0, 1.18), d * 0.10 + V(0, 0, top)], [0.024, 0.022, 0.020, 0.019], 6, "metal_iron"))
        parts.append(lathe([(0.050, 0.335), (0.050, 0.352), (0.026, 0.366), (0, 0.366)], 8, "metal_iron", at=(d.x * 0.373, d.y * 0.373, 0)))
    for z, r in ((0.72, 0.305), (1.13, 0.226)):
        parts.append(lathe([(r - 0.012, z - 0.016), (r + 0.010, z - 0.014), (r + 0.010, z + 0.014), (r - 0.012, z + 0.016), (r - 0.012, z - 0.016)], 20, "metal_iron"))
    parts.append(lathe([(0, top - 0.03), (0.150, top - 0.022), (0.158, top + 0.006), (0.110, top + 0.032), (0, top + 0.036)], 12, "paint_coral"))
    parts.append(tube([(0, 0, top - 0.02), (0, 0, top - 0.075)], 0.016, 6, "metal_iron"))
    parts.append(lathe([(0.058, top + 0.030), (0.074, top + 0.070), (0.070, top + 0.120), (0.040, top + 0.160)], 12, "lamp_glow"))
    for k in range(4):
        a = TAU * k / 4
        d = V(math.cos(a), math.sin(a), 0)
        parts.append(tube([d * 0.074 + V(0, 0, top + 0.026), d * 0.090 + V(0, 0, top + 0.085), d * 0.050 + V(0, 0, top + 0.165)], 0.0075, 5, "metal_iron"))
    parts.append(lathe([(0, top + 0.158), (0.076, top + 0.156), (0.082, top + 0.166), (0.030, top + 0.196), (0.012, top + 0.215), (0, top + 0.230)], 10, "paint_coral"))
    piv = (0, 0, top - 0.060)
    finish("buoy", G, parts, children={"bell": dict(parts=place(bell(0.165, 0.265), piv), pivot=piv)}, smooth=48, ao_dist=0.4, ground=False, person=False, views=[(-32, 20), (0, 5), (90, 5), (148, 35)])


def sailboat():
    h = Hull(6.1, 1.00, 0.66, 0.62, 1.12, 0.80, -0.42, rake=0.62, wide=0.56, lap=0.022, thick=0.030)
    parts = h.planks(["wood_dark", "plank_white", "plank_white", "plank_white", "plank_white", "paint_coral"])
    parts += h.rails(0.075, 0.062) + h.stem(0.095, 0.13, 0.16) + h.transom("paint_coral", t=0.055) + h.ribs((0.42, 0.56, 0.70, 0.84), 0.055, 0.040)
    fz = -0.16
    parts += h.floor(-1.05, 2.55, fz - 0.011, 7, 0.180)
    # fore deck of straight boards, closed by a bulkhead with a round hatch
    y1 = -0.98
    zd = lambda y: h.sheer(h.s_at(y, 1.0)) - 0.030
    n = 9
    for i in range(n):
        x = (i - (n - 1) / 2) * 0.205
        a = -2.95
        while a < y1 - 0.1 and h.inside(a, zd(a) - 0.02) < abs(x) + 0.09:
            a += 0.02
        if a > y1 - 0.14:
            continue
        ys = [a + (y1 - a) * k / 3 for k in range(4)]
        q = board((x, ys[0], zd(ys[0])), (x, y1, zd(ys[0])), 0.198, 0.034, "plank", cuts=3, warp=0.3)
        deform(q, lambda p: V(p.x, p.y, p.z - zd(ys[0]) + zd(p.y) + 0.030 * (1 - (p.x / 0.95) ** 2)))
        parts.append(q)
    for side in (-1, 1):
        rows = []
        for k in range(7):
            y = -2.88 + (y1 + 2.88) * k / 6
            z = zd(y)
            o = max(0.012, h.inside(y, z - 0.01) + 0.012)
            i_ = max(0.004, o - 0.05 - 0.16 * min(1, k / 3))
            up = 0.040
            rows.append([(side * o, y, z + 0.012), (side * i_, y, z + up), (side * i_, y, z + 0.004), (side * o, y, z - 0.012)])
        q = loft(rows, "wood")
        _fix_normals(q)
        q["convex_edge"] = True
        parts.append(q)
    b = [h.point(h.s_at(y1, t), t) for t in (0.18, 0.35, 0.5, 0.65, 0.8, 0.96)]
    out = [(p.x - 0.02, p.z) for p in b]
    parts.append(prism(out + [(-x, z) for x, z in reversed(out)], 0.036, (0, y1 - 0.03, 0), (0, 0, 0), "plank_white", 0.004, 1))
    parts.append(lathe([(0.125, -0.012), (0.165, -0.012), (0.172, 0.012), (0.150, 0.024), (0.128, 0.020), (0.122, 0.0)], 16, "metal_brass", at=(0.0, y1 + 0.012, 0.30), rot=(-math.pi / 2, 0, 0)))
    parts.append(lathe([(0.128, 0.004), (0, 0.004)], 16, "glass_warm", at=(0.0, y1 + 0.010, 0.30), rot=(-math.pi / 2, 0, 0)))
    parts.append(board((-0.90, y1 + 0.01, zd(y1) + 0.030), (0.90, y1 + 0.01, zd(y1) + 0.030), 0.085, 0.055, "wood_dark", cuts=3))
    # benches along both sides and across the stern
    zs = 0.20
    for side in (-1, 1):
        for k in range(2):
            q = board((side * 0.62, -0.92, zs - 0.02), (side * 0.62, 1.72, zs - 0.02), 0.150, 0.036, "plank", cuts=5, warp=0.3)
            deform(q, lambda p, k=k: V(side * (h.inside(p.y, zs) - 0.075 - 0.155 * k) + (p.x - side * 0.62), p.y, p.z))
            parts.append(q)
        for y in (-0.55, 0.35, 1.25):
            x = h.inside(y, zs) - 0.26
            parts.append(board((side * x, y, fz), (side * x, y, zs - 0.03), 0.060, 0.045, "wood_dark", up=(0, 1, 0), cuts=0))
    parts += h.seat(2.13, zs + 0.012, 0.66, 0.040, n=4)
    parts += h.seat(-0.62, zs + 0.012, 0.26, 0.040, n=2)
    # rudder and tiller
    yt = 3.05
    parts.append(prism([(-0.05, -0.62), (0.30, -0.56), (0.36, -0.30), (0.24, 0.05), (0.13, 0.50), (0.11, 0.98), (-0.03, 0.98), (-0.03, 0.10)], 0.055, (0, yt + 0.045, 0), (0, 0, math.pi / 2), "wood", 0.012, 1))
    parts += [box((0.085, 0.13, 0.050), at=(0, yt + 0.03, z), material="metal_iron", bev=0.008, seg=1) for z in (0.02, 0.56)]
    parts.append(stick([(0, yt + 0.12, 0.93), (0, 2.75, 0.985), (0, 2.30, 0.925), (0, 1.92, 0.885)], 0.032, "wood_dark", 8, 0.024))
    parts.append(stick([(0, 2.02, 0.893), (0, 1.86, 0.878)], 0.030, "leather_tan", 8, 0.030))
    # mast, sprit, shrouds
    my, top = -0.72, 6.05
    parts.append(stick([(0, my, -0.18), (0, my, 1.5), (0, my, 3.6), (0, my, top)], 0.085, "wood", 10, 0.046, 0.04, 2))
    parts += [hoop(0.092, zd(my) + 0.13, 0.05, 0.010, sides=12, material="metal_brass", c=(0, my)), box((0.36, 0.30, 0.075), at=(0, my, 0.225), material="wood_dark", bev=0.012, seg=1)]
    parts.append(ball(0.066, (0, my, top + 0.030), (1, 1, 0.9), "metal_brass", 2))
    nose = h.point(0.0, 1.0)
    parts.append(stick([(0, -2.05, zd(-2.05) + 0.075), (0, nose.y, nose.z + 0.13), (0, nose.y - 0.42, nose.z + 0.24)], 0.050, "wood", 8, 0.034, 0.05, 4, "plank"))
    parts += coil((0, nose.y - 0.30, nose.z + 0.208), 0.043, 0.013, 2, "y", 9)
    tipz = nose.z + 0.225
    for side in (-1, 1):
        c = h.point(h.s_at(-0.35, 1.0), 1.0, side)
        parts.append(tube([(side * 0.05, my + 0.01, 5.20), (c.x - side * 0.02, -0.35, c.z + 0.10)], 0.011, 5, "rope"))
        parts.append(ball(0.038, (c.x - side * 0.02, -0.35, c.z + 0.11), (0.8, 1, 1.2), "wood_dark", 1))
    parts.append(tube([(0, my - 0.05, 5.30), (0, nose.y - 0.31, tipz + 0.02)], 0.011, 5, "rope"))
    # jib on the stay
    A, B, C = V(0, my - 0.13, 5.02), V(0, nose.y - 0.20, tipz + 0.20), V(0.16, my - 0.42, 1.52)

    def jib(u, v):  # u from the stay to the leech, v upward
        lo = B.lerp(C, u)
        p = lo.lerp(A, v)
        belly = math.sin(math.pi * u) * math.sin(math.pi * min(1, v * 0.9 + 0.12)) * 0.30
        return (p.x + belly, p.y, p.z - 0.10 * math.sin(math.pi * u) * (1 - v))
    parts.append(cloth(6, 10, jib, "cloth_coral", 0.014, sway=lambda u, v: 0.45 * u * (1 - v) + 0.12 * math.sin(math.pi * u), size=(2.1, 3.6), pattern=lambda i, j: "cloth_cream" if j in (2, 5, 8) else None))
    parts.append(tube([C, (0.34, my + 0.2, 0.88), (h.point(h.s_at(0.35, 1), 1).x - 0.06, 0.35, h.sheer(h.s_at(0.35, 1)) + 0.06)], 0.009, 5, "rope"))
    # pennant
    def flag(u, v):
        hh = 0.24 * (1 - 0.75 * u)
        return (0.05 * math.sin(u * 5.5) * u, my + 0.06 + 0.85 * u, top - 0.18 + (v - 0.5) * hh - 0.10 * u)
    parts.append(cloth(6, 2, flag, "cloth_teal", 0.012, sway=lambda u, v: u))
    # gear: rope on the fore deck, a barrel, a stern lantern
    parts.append(rope_coil((0.42, -1.55, zd(-1.55) + 0.035), 0.17, 3, 0.022, 3))
    parts += [box((0.10, 0.24, 0.05), at=(-0.40, -1.62, zd(-1.62) + 0.065), material="wood_dark", bev=0.010, seg=1), stick([(-0.40, -1.80, zd(-1.62) + 0.112), (-0.40, -1.44, zd(-1.62) + 0.112)], 0.026, "metal_iron", 8)]
    lp = V(0.42, 2.93, h.sheer(1.0) + 0.05)
    parts.append(tube([lp, lp + V(0, 0.02, 0.34), lp + V(0, -0.02, 0.44), lp + V(0, -0.12, 0.46)], 0.014, 6, "metal_iron"))
    parts += place(lantern(0.075, 0.15), lp + V(0, -0.12, 0.455))
    # ---- the sail with its boom and gaff, all one child that swings round the mast
    zb, zg = 1.42, 4.05
    boom0, boom1 = V(0, my + 0.10, zb), V(0, my + 3.20, zb + 0.20)
    gaff0, gaff1 = V(0, my + 0.10, zg), V(0, my + 1.75, zg + 1.55)
    sail = [stick([boom0, boom0.lerp(boom1, 0.5), boom1 + V(0, 0.14, 0.008)], 0.043, "wood", 8, 0.034, 0.05, 3, "plank"), stick([gaff0, gaff0.lerp(gaff1, 0.5), gaff1 + V(0, 0.10, 0.09)], 0.036, "wood", 8, 0.026, 0.05, 5, "plank")]
    for z in (zb, zg):  # jaws
        sail.append(lathe([(0.100, -0.035), (0.128, -0.030), (0.128, 0.030), (0.100, 0.035)], 14, "wood_dark", at=(0, my, z)))

    def main(u, v):  # u luff to leech, v foot to head
        a = boom0.lerp(boom1, u) + V(0, 0.03, 0.075 - 0.14 * math.sin(math.pi * u))
        b = gaff0.lerp(gaff1, u) + V(0, 0.03, -0.055)
        p = a.lerp(b, v)
        belly = 0.46 * math.sin(math.pi * u ** 0.8) * math.sin(math.pi * (0.10 + 0.80 * v)) ** 0.8
        p.y += 0.12 * math.sin(math.pi * v) * u
        return (p.x + belly, p.y, p.z)
    tone = {0: "cloth_mustard", 3: "cloth_coral", 4: "cloth_coral", 8: "cloth_coral"}
    q = cloth(9, 11, main, "cloth_cream", 0.016, sway=lambda u, v: 0.55 * u * math.sin(math.pi * v) + 0.15 * math.sin(math.pi * u) * math.sin(math.pi * v), size=(3.1, 3.4), pattern=lambda i, j: tone.get(j))
    sail.append(q)
    for k in range(6):  # hoops on the mast
        z = zb + 0.32 + k * 0.44
        sail.append(lathe([(0.076 + 0.03, z - 0.012), (0.122, z), (0.106, z + 0.012)], 12, "wood", at=(0, my + 0.012, 0)))
    for k in range(5):  # reef points
        u = (k + 0.7) / 5.4
        p = V(*main(u, 0.235))
        sail.append(tube([p + V(0.012, 0, 0.02), p + V(0.03, 0.01, -0.07), p + V(0.02, 0.0, -0.17)], 0.0085, 5, "rope"))
        set_sway(sail[-1], lambda w, p=p: 0.2 + 0.5 * max(0, min(1, (p.z - w.z) / 0.17)))
    for k in range(6):  # lacing at boom and gaff
        for A_, B_, off in ((boom0, boom1, 0.035), (gaff0, gaff1, -0.02)):
            c = A_.lerp(B_, (k + 0.6) / 6.2)
            t = lathe([(0.050, -0.010), (0.060, 0), (0.050, 0.010)], 9, "rope")
            t.matrix_world = Matrix.Translation(c + V(0, 0, off)) @ V(0, 0, 1).rotation_difference((B_ - A_).normalized()).to_matrix().to_4x4()
            sail.append(t)
    # one honest patch
    P0, P1 = (0.60, 0.545), (0.755, 0.665)
    sail.append(cloth(2, 2, lambda u, v: V(*main(P0[0] + (P1[0] - P0[0]) * u, P0[1] + (P1[1] - P0[1]) * v)) + V(0.013, 0, 0), "cloth_mustard", 0.008))
    set_sway(sail[-1], lambda w: 0.40)
    sail.append(tube([boom1 + V(0, -0.10, -0.03), (0.0, 2.55, 1.15), (0.0, 2.40, zs + 0.06)], 0.012, 5, "rope"))
    # one can jump over to it: benches, fore deck and mast are solid as well
    solid = [h.collider(fz, 0.07)] + h.bench(2.13, zs + 0.012, 0.66, fz) + h.bench(-0.62, zs + 0.012, 0.26, fz) + [box((0.17, 0.17, 3.2), at=(0, my, 1.45), material="wood", bev=0.0)]
    for a, b in zip(np.linspace(-0.92, 1.72, 6), np.linspace(-0.92, 1.72, 6)[1:]):
        for side in (-1, 1):
            solid.append(box((0.31, b - a, zs - fz), at=(side * (h.inside((a + b) / 2, zs) - 0.15), (a + b) / 2, (zs + fz) / 2), material="wood", bev=0.0))
    for a in np.arange(-2.86, y1 - 0.1, 0.235):
        y = a + 0.1175
        solid.append(box((2 * max(0.05, h.inside(y, zd(y) - 0.02)), 0.235, 0.12), at=(0, y, zd(y) - 0.03), material="wood", bev=0.0))
    kids = {"sail": dict(parts=sail, pivot=(0, my, zb)), "col_hull": dict(parts=solid, pivot=(0, 0, 0))}
    print("SAILBOAT mast", my, "boom", zb, "floor", fz, "bench", zs, "stern bench y 2.13", "tiller end (0,1.86,0.88)", "rail mid", round(h.sheer(0.55), 2))
    finish_boat("sailboat", h, parts, kids, smooth=45, ao_dist=1.0, ground=False, views=[(-32, 16), (0, 5), (90, 5), (148, 35)])


def crab_pot():
    L, W, H = 0.86, 0.52, 0.40
    parts = []
    for y in (-W / 2 + 0.03, 0, W / 2 - 0.03):
        parts.append(board((-L / 2, y, 0.022), (L / 2, y, 0.022), 0.060, 0.026, "wood_grey", cuts=0))
    arcs = [(math.cos(a) * W / 2 * 0.96, 0.045 + math.sin(a) ** 0.85 * (H - 0.05)) for a in [math.pi * k / 8 for k in range(9)]]
    for x in (-L / 2 + 0.035, 0.0, L / 2 - 0.035):  # bent hoops
        parts.append(board((x, -W / 2, 0.050), (x, W / 2, 0.050), 0.050, 0.030, "wood", cuts=0))
        parts.append(tube([(x, y, z) for y, z in arcs], 0.0165, 6, "wood"))
    for k in range(9):  # laths over the hoops, with gaps
        a = math.pi * (k + 0.4) / 8.8
        n = V(0, math.cos(a), math.sin(a))
        p = V(0, math.cos(a) * W / 2 * 0.96, 0.045 + math.sin(a) ** 0.85 * (H - 0.05)) + n * 0.021
        half = L / 2 + 0.02 + random.uniform(-0.02, 0.02)
        parts.append(board((-half, p.y, p.z), (half, p.y, p.z), 0.040, 0.015, "wood_grey", up=n, cuts=1, warp=0.6))
    for s in (-1, 1):  # netted ends with a round way in
        x = s * (L / 2 - 0.035)
        c = V(x, 0, 0.205)
        parts.append(tube([c + V(0, math.cos(a) * 0.082, math.sin(a) * 0.082) for a in [TAU * k / 12 for k in range(13)]], 0.012, 5, "wood", caps=False))
        for k in range(9):
            a = TAU * (k + 0.5) / 9
            d = V(0, math.cos(a), math.sin(a))
            r = 0.09
            while r < 0.5:  # out to the hoop
                q = c + d * r
                f = max(-1, min(1, q.y / (W / 2 * 0.96)))
                if abs(q.y) >= W / 2 * 0.95 or q.z > 0.045 + math.sin(math.acos(f)) ** 0.85 * (H - 0.05) or q.z < 0.05:
                    break
                r += 0.01
            parts.append(tube([c + d * 0.082, c + d * r], 0.0060, 4, "rope"))
        parts.append(tube([c + V(0, math.cos(a) * 0.135, math.sin(a) * 0.128) for a in [TAU * k / 9 for k in range(10)]], 0.0055, 4, "rope", caps=False))
    parts.append(tube([(-0.12, 0, H + 0.012), (-0.07, 0.0, H + 0.075), (0.07, 0.0, H + 0.075), (0.12, 0, H + 0.012)], 0.014, 6, "rope"))
    # its line and float
    parts.append(rope_coil((0.12, -0.50, 0.0), 0.150, 3, 0.015, 4, tail=[(0.40, -0.27, 0.10), (0.42, -0.36, 0.03), (0.34, -0.47, 0.016)]))
    f = lathe([(0, -0.115), (0.035, -0.112), (0.068, -0.075), (0.076, -0.01), (0.072, 0.05), (0.048, 0.098), (0.020, 0.112), (0, 0.112)], 14, "paint_coral")
    f["convex_edge"] = True
    paint(f, "plank_white", lambda c, i: -0.045 < c.z < 0.030)
    parts += aim([f, stick([(0, 0, 0.09), (0, 0, 0.21)], 0.011, "wood", 6)], (-0.27, -0.44, 0.072), (1, -0.35, 0.12))
    parts.append(tube([(-0.04, -0.50, 0.03), (-0.10, -0.52, 0.02), (-0.16, -0.50, 0.05)], 0.012, 5, "rope"))
    finish("crab_pot", G, parts, smooth=48, ao_dist=0.3, views=[(-32, 28), (0, 14), (90, 14), (148, 48)])


def net_rack():
    W, H = 2.7, 1.86
    parts = []
    for s in (-1, 1):  # forked posts
        x = s * W / 2
        parts.append(stick([(x + s * 0.05, 0.0, -0.05), (x + s * 0.015, 0.02, 0.8), (x, 0, H - 0.10)], 0.052, "wood_grey", 9, 0.042, 0.14, s + 4))
        for d in (-1, 1):
            parts.append(stick([(x, 0, H - 0.17), (x, d * 0.050, H - 0.04), (x, d * 0.080, H + 0.12)], 0.030, "wood_grey", 7, 0.022, 0.12, d + 6, "plank"))
        parts.append(stick([(x + s * 0.02, 0.42, -0.02), (x + s * 0.01, 0.20, 0.62), (x, 0.035, 1.16)], 0.034, "wood_grey", 7, 0.028, 0.12, s + 9))
        parts += coil((x, 0.02, 1.12), 0.056, 0.012, 3, sides=9)
        parts += [stone((x + dx, dy, -0.05), sz, 170 + i + s, "cobble", 0.02) for i, (dx, dy, sz) in enumerate(((0.12, -0.08, (0.22, 0.20, 0.16)), (-0.11, -0.07, (0.18, 0.17, 0.12))))]
    parts.append(stick([(-W / 2 - 0.24, 0, H + 0.035), (-0.5, 0.004, H + 0.010), (0.4, 0, H + 0.004), (W / 2 + 0.22, 0, H + 0.030)], 0.040, "wood_grey", 8, 0.034, 0.12, 3, "plank"))

    def net(u, v):  # hangs from the pole in loose swags, u may pass a little over the ends
        x = (u - 0.5) * 2.34
        drop = 1.32 + 0.13 * math.sin(u * 7.0 + 0.6) - 0.12 * math.cos(u * TAU)
        z = H - 0.055 - 0.085 * abs(math.sin(math.pi * 3 * u)) * (1 - v) - drop * v
        y = -0.045 - 0.10 * math.sin(math.pi * v) - 0.055 * math.sin(u * 13 + v * 2.5) * v - 0.05 * v
        return V(x * (1 - 0.06 * math.sin(math.pi * v)), y, z)
    sw = lambda w: max(0.0, min(1.0, (H - 0.12 - w.z) / 1.25)) * 0.85
    nu, nv = 11, 6
    for sgn in (1, -1):  # both diagonals
        for i in range(-nv, nu + 1):
            line = []
            for k in range(nv * 2 + 1):
                j = i + k / 2 if sgn > 0 else i + nv - k / 2
                if -1e-6 <= j <= nu + 1e-6:
                    line.append(net(j / nu, k / 2 / nv))
            if len(line) > 1:
                q = tube(line, 0.0078, 3, "rope", caps=False)
                set_sway(q, sw)
                parts.append(q)
    for v, r in ((0.0, 0.013), (1.0, 0.014)):
        q = tube([net(k / 16, v) for k in range(17)], r, 5, "rope")
        set_sway(q, sw)
        parts.append(q)
    for u in (0.0, 1.0):
        q = tube([net(u, k / 6) for k in range(7)], 0.011, 5, "rope")
        set_sway(q, sw)
        parts.append(q)
    for k in range(7):  # ties to the pole
        p = net(k / 6, 0.0)
        parts += coil((p.x, 0, H + 0.010), 0.048, 0.010, 1, "x", 9)
        parts.append(tube([(p.x, -0.030, H - 0.025), p], 0.010, 5, "rope"))
    for k in range(7):  # corks on the lower edge
        p = net((k + 0.5) / 7, 1.0)
        q = lathe([(0, -0.040), (0.040, -0.040), (0.046, -0.028), (0.046, 0.028), (0.040, 0.040), (0, 0.040)], 9, "cloth_mustard" if k % 3 == 1 else "paint_coral", at=p, rot=(0, math.pi / 2, 0.1 * k))
        q["convex_edge"] = True
        set_sway(q, lambda w, p=p: sw(p))
        parts.append(q)
    for x, y, r, m in ((0.62, -0.16, 0.082, "glaze_teal"), (0.80, -0.13, 0.066, "glass_warm")):  # glass floats in a net bag
        c = V(x, y, H - 0.34 if r > 0.07 else H - 0.42)
        parts.append(ball(r, c, (1, 1, 1), m, 2))
        for k in range(3):
            a = math.pi * k / 3
            parts.append(tube([c + V(math.cos(a) * math.sin(t) * r * 1.05, math.sin(a) * math.sin(t) * r * 1.05, math.cos(t) * r * 1.05) for t in [TAU * i / 10 for i in range(11)]], 0.0055, 4, "rope", caps=False))
        parts.append(tube([c + V(0, 0, r), (x, -0.045, H + 0.0)], 0.008, 5, "rope"))
    parts += grass([(-W / 2 - 0.16, -0.05, 0), (W / 2 + 0.02, -0.21, 0)], 3, 0.18)
    finish("net_rack", G, parts, smooth=48, ao_dist=0.5)


def fishing_rod():
    """Stands on its butt so it can lean on things; the grip is at z = 0.30."""
    tip = V(0.0, -0.16, 2.05)
    pts = [(0, 0, 0.44), (0, -0.004, 0.85), (0, -0.030, 1.30), (0, -0.082, 1.70), tip]
    parts = [stick([p[:3] for p in spline(pts, 2)], 0.0165, "wood", 7, 0.0070)]
    parts.append(lathe([(0, 0.0), (0.020, 0.0), (0.026, 0.012), (0.026, 0.035), (0.021, 0.048), (0.0215, 0.12), (0.024, 0.20), (0.0225, 0.34), (0.0195, 0.42), (0.0165, 0.455), (0, 0.46)], 10, "leather_tan"))
    parts += [hoop(0.0235, z, 0.018, 0.0045, sides=10, material="metal_brass") for z in (0.052, 0.445)]
    parts += [hoop(0.0140 - 0.0022 * i, z, 0.026, 0.0045, sides=8, material="cloth_coral", c=(0, y)) for i, (z, y) in enumerate(((0.80, -0.003), (1.25, -0.026), (1.66, -0.076)))]
    # reel
    c = V(0, -0.062, 0.500)
    parts.append(tube([(0, -0.012, 0.50), (0, -0.040, 0.50)], 0.010, 6, "metal_iron"))
    drum = lathe([(0, -0.030), (0.044, -0.030), (0.047, -0.024), (0.044, -0.018), (0.026, -0.016), (0.026, 0.016), (0.044, 0.018), (0.047, 0.024), (0.044, 0.030), (0, 0.030)], 14, "metal_brass", at=c, rot=(0, math.pi / 2, 0))
    paint(drum, "cloth_cream", lambda q, i: abs(q.z) < 0.0165 and 0.02 < q.xy.length < 0.04)
    parts.append(drum)
    parts += [tube([c + V(0.028, 0, 0), c + V(0.044, 0, 0), c + V(0.046, -0.022, 0.024)], 0.0055, 5, "metal_iron"), ball(0.011, c + V(0.054, -0.024, 0.026), (1.3, 1, 1), "wood_dark", 1)]
    # line guides, line, float and a hook parked in a ring
    guides = []
    for z, y, r in ((0.98, -0.010, 0.017), (1.44, -0.046, 0.014), (1.80, -0.105, 0.011)):
        g = V(0, y - 0.014 - r, z)
        parts.append(tube([g + V(math.cos(a) * r, math.sin(a) * r, 0) for a in [TAU * k / 8 for k in range(9)]], 0.0035, 4, "metal_iron", caps=False))
        guides.append(g)
    top = tip + V(0, -0.004, 0.004)
    parts.append(tube([c + V(0, -0.026, 0.01)] + guides + [top], 0.0028, 3, "cloth_cream", caps=False))
    low = V(0, -0.330, 1.10)
    parts.append(tube([top, V(0, -0.235, 1.62), low + V(0, 0, 0.10)], 0.0028, 3, "cloth_cream", caps=False))
    fl = lathe([(0, -0.062), (0.007, -0.058), (0.026, -0.018), (0.029, 0.004), (0.022, 0.028), (0.008, 0.046), (0.006, 0.085), (0, 0.087)], 10, "plank_white", at=low)
    paint(fl, "paint_coral", lambda q, i: q.z > 0.004)
    hook = [low + V(0, 0, -0.06), low + V(0, 0.002, -0.17), low + V(0, 0.0, -0.225), low + V(0, 0.012, -0.246), low + V(0, 0.028, -0.236), low + V(0, 0.030, -0.212)]
    hk = tube(hook, [0.0028, 0.0030, 0.0040, 0.0042, 0.0040, 0.0020], 4, "metal_iron")
    for q in (fl, hk):
        set_sway(q, lambda w: 0.6)
    set_sway(parts[-1], lambda w: 0.6 * max(0, min(1, (2.0 - w.z) / 0.8)))
    parts += [fl, hk]
    finish("fishing_rod", G, parts, smooth=48, ao_dist=0.12)


# ================================================================== play and wind
def footing(x, y, seed, n=3, size=0.2, r=0.15, grass_=True, slots=("cobble", "stone")):
    """A few stones and a tuft of grass round the foot of a post."""
    rng = random.Random(seed)
    out = []
    a0 = rng.uniform(0, 6)
    for i in range(n):
        a = a0 + TAU * i / (n + 0.6)
        k = size * rng.uniform(0.8, 1.15)
        out.append(stone((x + math.cos(a) * r, y + math.sin(a) * r, -0.05), (k, k * 0.86, k * 0.80), 200 + seed * 7 + i, slots[i % 2], 0.10 * size))
    if grass_:
        a = a0 + TAU * (n - 0.1) / (n + 0.6)
        out += grass([(x + math.cos(a) * r * 1.15, y + math.sin(a) * r * 1.15, 0)], seed, 0.18)
    return out


def garland(line, seed, every=1, L=0.10, W=0.08, blooms=("petal_white", "petal_pink"), step=4, r=0.010):
    """Leafy vine along a list of points with a flower here and there."""
    rng = random.Random(seed)
    P = [V(*q) for q in line]
    parts = [tube(P, r, 5, "leaf_prop")]
    F = frame(P)
    for k in range(1, len(P)):
        if k % every:
            continue
        c, t, u, w = F[k]
        a = k * 2.4 + rng.uniform(-0.4, 0.4)
        d = u * math.cos(a) + w * math.sin(a)
        parts += aim([leaflet(L, W, (0, 0, 0), 0, 0.5, 1.0, 0.3, sway=0.25)], c, d, rng.uniform(0, 6))
        if k % step == step // 2:
            parts += bloom(c + d * 0.040, 0.034, 5, blooms[(k // step) % len(blooms)], normal=d, sway=0.25, foot=c)
    return parts


def swing():
    zb = 3.27
    parts = [stick([(-1.86, 0.01, zb + 0.015), (-0.7, -0.01, zb - 0.004), (0.7, 0.0, zb - 0.004), (1.84, 0.01, zb + 0.010)], 0.088, "wood", 11, 0.080, 0.07, 2, "plank")]
    for s in (-1, 1):
        x = s * 1.46
        for d in (-1, 1):  # legs cross over the beam's ends
            foot, head = V(x + s * 0.12, d * 0.98, -0.05), V(x - s * 0.02 + d * 0.055, -d * 0.105, 3.44)
            parts.append(stick([foot, foot.lerp(head, 0.5) + V(s * 0.02, 0, 0), head], 0.076, "wood_dark", 9, 0.060, 0.09, s * 2 + d + 5, "plank"))
            parts += footing(foot.x + s * 0.02, foot.y, 3 + s + 2 * d, 2, 0.25, 0.15)
        f = 0.36
        a, b = V(x + s * 0.12, 0.98, -0.05).lerp(V(x - s * 0.02, -0.105, 3.44), f), V(x + s * 0.12, -0.98, -0.05).lerp(V(x - s * 0.02, 0.105, 3.44), f)
        parts.append(stick([a + V(0, 0.12, 0), b - V(0, 0.12, 0)], 0.048, "wood", 8, 0.044, 0.08, 4, "plank"))
        for c in (a, b):
            parts += coil(c, 0.080, 0.016, 2, "z", 7, tilt=0.30 * (1 if c.y > 0 else -1))
        for k, t in ((-1, 0.5), (0, -0.5), (1, 0.5)):  # lashing of the crossing
            q = coil((0, 0, 0), 0.118, 0.019, 2, "z", 8)
            parts += place(q, (x, 0, zb + 0.005 + 0.012 * k), (t, 0.0 + 0.55 * k, 0))
        parts.append(stick([(s * 1.41, 0, 2.56), (s * 0.98, 0, zb - 0.055)], 0.042, "wood", 8, 0.038, 0.06, 7))
        parts.append(stick([(s * 1.50, 0.30, 2.565), (s * 1.50, -0.30, 2.565)], 0.040, "wood", 8, 0.040, 0.06, 8, "plank"))
    line = [(-1.62 + 0.20 * k, math.cos(k * 1.35) * 0.108, zb + 0.006 + math.sin(k * 1.35) * 0.108) for k in range(11)]
    parts += garland([q[:3] for q in spline(line, 2)], 4, 1, 0.12, 0.095, step=5)
    # seat with its ropes and the loops round the beam
    seat = []
    for s in (-1, 1):
        x = s * 0.29
        seat += coil((x, 0, zb), 0.104, 0.024, 2, "x", 10)
        seat.append(rope([(x, -0.01, zb - 0.09), (x + s * 0.006, 0.0, 2.2), (x, 0.0, 1.2), (x, 0.0, 0.46)], 0.0185, 7))
        seat += [knot((x, 0, zb - 0.150), 0.038), knot((x, 0, 0.445), 0.036), ball(0.030, (x, 0, 0.560), (1, 1, 0.8), "rope", 1)]
    q = board((-0.40, 0, 0.500), (0.40, 0, 0.500), 0.265, 0.050, "plank", cuts=5, bev=0.014)
    deform(q, lambda p: V(p.x, p.y, p.z - 0.016 * max(0, 1 - (p.x / 0.30) ** 2)))
    seat.append(q)
    seat += [board((s * 0.33, -0.11, 0.468), (s * 0.33, 0.11, 0.468), 0.055, 0.026, "wood_dark", cuts=0) for s in (-1, 1)]
    vine = [(-0.29 + math.cos(k * 1.25) * 0.030, math.sin(k * 1.25) * 0.030, 1.10 + 0.115 * k) for k in range(12)]
    seat += garland(vine, 7, 1, 0.095, 0.075, step=4, r=0.008)
    finish("swing", G, fewer(parts, cobble="stone", plank="wood", petal_pink="petal_white"), children={"seat": dict(parts=fewer(seat, petal_pink="petal_white"), pivot=(0, 0, zb))}, smooth=48, ao_dist=0.7)


def cushion(at, size, rot=(0, 0, 0), material="cloth_mustard", button="cloth_cream"):
    """Plump pillow with pinched corners."""
    w, d, h = size
    n = 6

    def shape(sign):
        def f(u, v):
            a, b = 2 * u - 1, 2 * v - 1
            puff = (max(0, 1 - abs(a) ** 2.6) * max(0, 1 - abs(b) ** 2.6)) ** 0.55
            return (a * w / 2 * (1 - 0.09 * (1 - b * b)), b * d / 2 * (1 - 0.09 * (1 - a * a)), sign * h / 2 * puff)
        return f
    top = sheet(w, d, n, n, shape(1), material)
    low = sheet(w, d, n, n, shape(-1), material)
    low.data.flip_normals()
    parts = [top, low]
    if button:
        parts.append(lathe([(0.017, 0), (0, 0.007)], 7, button, at=(0, 0, h / 2 - 0.001)))
    for q in parts:
        q["convex_edge"] = True
    return place(parts, at, rot)


def hammock():
    X, top = 1.72, 1.86
    parts = []
    for s in (-1, 1):
        parts.append(stick([(s * (X - 0.05), 0, -0.08), (s * (X + 0.01), 0.01, 0.8), (s * (X + 0.10), 0, top)], 0.088, "wood_dark", 10, 0.072, 0.10, s + 3, "plank"))
        parts += coil((s * (X + 0.05), 0, 1.36), 0.088, 0.022, 3, sides=10)
        parts += footing(s * (X - 0.02), 0, 6 + s, 4, 0.26, 0.17)
        parts.append(tube([(s * (X - 0.04), 0, 1.36), (s * 1.52, 0, 1.305)], 0.018, 6, "rope"))
        parts.append(tube([(s * 1.50 + math.cos(a) * 0.030, 0, 1.300 + math.sin(a) * 0.030) for a in [TAU * k / 9 for k in range(10)]], 0.009, 5, "metal_iron", caps=False))

    def bed(u, v):
        a, b = 2 * u - 1, 2 * v - 1
        w = 0.40 + 0.075 * (1 - a * a)
        x = a * 1.10
        z = 0.565 + 0.415 * a * a + 0.155 * b * b * (1 - 0.72 * a * a) + 0.010 * math.sin(u * 9 + v * 4)
        return (x, b * w, z)
    tone = ("cloth_coral", "cloth_cream", "cloth_mustard", "cloth_cream", "cloth_teal", "cloth_cream", "cloth_mustard", "cloth_cream", "cloth_coral")
    sw = lambda u, v: 0.55 * math.sin(math.pi * u) * (0.55 + 0.45 * abs(2 * v - 1))
    parts.append(cloth(14, 9, bed, "cloth_cream", 0.016, sway=sw, size=(2.4, 1.0), pattern=lambda i, j: tone[j]))
    for s in (-1, 1):
        x, z = s * 1.12, 0.565 + 0.415 + 0.055
        parts.append(stick([(x, -0.47, z), (x + s * 0.008, 0, z), (x, 0.47, z)], 0.023, "wood", 8, 0.023, 0.05, s, "plank"))
        for k in range(7):  # cords fan in to the ring
            b = 2 * k / 6 - 1
            zz = 0.565 + 0.415 + 0.155 * b * b * 0.28
            parts.append(tube([(s * 1.085, b * 0.395, zz), (x, b * 0.395, z + 0.006), (s * 1.475, b * 0.022, 1.292)], 0.0072, 4, "rope"))
        for k in range(12):  # tassels along the long edges
            u = (k + 0.5) / 12
            c = V(*bed(u, 0.0 if s < 0 else 1.0))
            q = leaflet(0.105, 0.052, c + V(0, 0, 0.004), s * math.pi / 2, -1.05, 0.6, 0.15, "cloth_cream" if k % 2 else "cloth_coral", 0.0)
            set_sway(q, lambda w, c=c, u=u: min(1, 0.55 * math.sin(math.pi * u) + max(0, c.z - w.z) * 4))
            parts.append(q)
    for q in cushion((0, 0, 0), (0.42, 0.34, 0.15), material="cloth_mustard"):
        q.matrix_world = Matrix.Translation((-0.74, 0.0, 0.885)) @ Matrix.Rotation(0.52, 4, "Y") @ Matrix.Rotation(0.15, 4, "Z") @ q.matrix_world
        set_sway(q, lambda w: 0.35)
        parts.append(q)
    finish("hammock", G, fewer(parts, cobble="stone", plank="wood_dark", wood="wood_dark"), smooth=50, ao_dist=0.5)


def laundry_line():
    X, top = 2.45, 2.02
    parts = []
    for s in (-1, 1):
        parts.append(stick([(s * (X + 0.03), 0, -0.06), (s * X, 0.01, 1.0), (s * (X - 0.02), 0, top + 0.10)], 0.056, "wood_dark", 9, 0.046, 0.10, s + 8, "plank"))
        parts.append(stick([(s * (X - 0.02), -0.33, top - 0.01), (s * (X - 0.02), 0, top + 0.015), (s * (X - 0.02), 0.33, top - 0.005)], 0.034, "wood", 8, 0.030, 0.08, s + 5, "plank"))
        parts += coil((s * (X - 0.02), 0, top - 0.075), 0.062, 0.013, 3, sides=10)
        parts.append(stick([(s * (X + 0.42), 0.0, -0.03), (s * (X + 0.20), 0, 0.62), (s * (X + 0.02), 0, 1.22)], 0.032, "wood", 7, 0.027, 0.08, s + 2))
        parts += footing(s * (X + 0.02), 0, 9 + s, 3, 0.21, 0.14)
    zl = lambda x: top + 0.035 - 0.21 * (1 - (x / X) ** 2)
    parts.append(tube([(x, 0, zl(x)) for x in [-X + 2 * X * k / 24 for k in range(25)]], 0.0125, 5, "rope"))
    rng = random.Random(5)

    def pegs(x0, x1, n):
        out = []
        for k in range(n):
            x = x0 + (x1 - x0) * k / max(1, n - 1)
            out.append(board((x, -0.016, zl(x) - 0.052), (x, -0.012, zl(x) + 0.050), 0.026, 0.017, "plank", up=(0, 1, 0), cuts=0, plain=True))
            out.append(board((x + 0.004, 0.016, zl(x) - 0.050), (x + 0.004, 0.012, zl(x) + 0.050), 0.026, 0.017, "plank", up=(0, 1, 0), cuts=0, plain=True))
        return out

    def hang(x0, x1, drop, nx, ny, base, pat, phase, puff=0.10, n=3, taper=0.0):
        def shape(u, v):
            x = x0 + (x1 - x0) * u
            q = math.sin(u * math.pi * 2.5 + phase + v * 1.3)
            c = (x0 + x1) / 2
            dip = 0.030 * math.sin(math.pi * u * (n - 1)) ** 2 * (1 - v)
            return (c + (x - c) * (1 - taper * v) + 0.03 * math.sin(v * 4 + phase) * v, q * puff * v ** 0.7 - 0.05 * v, zl(x) - 0.004 - dip - drop * v)
        return [cloth(nx, ny, shape, base, 0, sway=lambda u, v: min(1.0, 0.06 + 0.94 * v ** 1.15), size=(x1 - x0, drop), pattern=pat)] + pegs(x0 + 0.05, x1 - 0.05, n)
    parts += hang(-2.05, -0.98, 1.12, 9, 10, "cloth_cream", lambda i, j: "cloth_teal" if j in (7, 9) else None, 0.4, 0.11, 4)
    # a shirt hung by its shoulders: front and back sewn together, the wind stands in it
    cx = -0.38
    zt = zl(cx) - 0.004

    def sewn_up(rows, material, trim=None):
        q = loft(rows, material, caps=(False, False))
        f, mid = q.data.polygons[0], sum((V(*w) for w in list(rows[0]) + list(rows[1])), V(0, 0, 0)) / (2 * len(rows[0]))
        if f.normal.dot(f.center - mid) < 0:
            q.data.flip_normals()
        if trim is not None:                                                                              # the hem in another colour
            n = len(rows[0])
            paint(q, "cloth_cream", lambda c, i: i >= trim * n)
        q["convex_edge"] = True
        return q

    def shirt(t, v):
        a, front = math.cos(t), math.sin(t) < 0
        w = 0.245 + 0.05 * v ** 2 - 0.02 * math.sin(math.pi * v)
        deep = 0.012 + 0.058 * math.sin(min(1.0, v * 1.2) * math.pi / 2) + 0.012 * v * math.sin(4 * t + 0.8)
        neck = 0.075 * max(0, 1 - (a / 0.42) ** 2) * (1 - v) ** 3 * (1.35 if front else 0.55)
        return (cx + a * w, deep * math.sin(t) + 0.030 * math.sin(a * 4 + v * 2) * v - 0.03 * v, zt + 0.008 - 0.03 * abs(a) - neck - 0.69 * v)
    n, blow = 18, lambda w: max(0.05, min(1.0, 0.06 + 0.8 * (zt - w.z) / 0.69))
    cut = (0.0, 0.05, 0.13, 0.25, 0.40, 0.56, 0.72, 0.87, 0.885, 1.0)
    shirt_ = [sewn_up([[shirt(TAU * i / n, v) for i in range(n)] for v in cut], "cloth_mustard", 8)]
    for s in (-1, 1):
        line = [(0.185, -0.108, 0.094, 0.022), (0.250, -0.122, 0.093, 0.034), (0.312, -0.180, 0.084, 0.040), (0.350, -0.268, 0.079, 0.042), (0.372, -0.362, 0.077, 0.044), (0.374, -0.372, 0.081, 0.047), (0.388, -0.440, 0.084, 0.052)]
        rows = []
        for k, (x, z, w, deep) in enumerate(line):
            p, q = line[max(0, k - 1)], line[min(len(line) - 1, k + 1)]
            d = V(q[0] - p[0], 0, q[1] - p[1]).normalized()
            o, f = V(-d.z, 0, d.x), k / (len(line) - 1)
            y = 0.045 * math.sin(f * 3 + s) * f - 0.05 * f
            rows.append([(cx + s * (x + o.x * w * math.cos(t)), y + deep * math.sin(t) * (1 + 0.18 * math.sin(3 * t + k)), zt + z + o.z * w * math.cos(t)) for t in [TAU * i / 10 for i in range(10)]])
        shirt_.append(sewn_up(rows, "cloth_mustard", 5))
    neck = [shirt(t, 0.0) for t in [math.pi * (1.36 + 0.28 * k / 6) for k in range(7)]] + [shirt(t, 0.0) for t in [math.pi * (0.36 + 0.28 * k / 6) for k in range(7)]]
    shirt_.append(tube([V(*q) for q in neck + neck[:1]], 0.0095, 4, "cloth_cream", caps=False))
    for z in (0.17, 0.30, 0.43):
        shirt_ += aim([lathe([(0.014, -0.002), (0.012, 0.006), (0, 0.007)], 7, "wood")], V(*shirt(-math.pi / 2, z / 0.69)) - V(0, 0.001, 0), (0, -1, 0))
    for q in shirt_:
        set_sway(q, blow)
    parts += shirt_ + pegs(cx - 0.20, cx + 0.20, 2)
    # trousers with one patched knee: a waistband, a seat, two legs
    tx = 0.48
    ztr = zl(tx) - 0.004
    blow = lambda w: max(0.05, min(1.0, 0.06 + 0.85 * (ztr - w.z) / 0.86))
    wear, n = [], 12

    def leg(t, z, s, out=0.0):
        v = max(0.0, z - 0.195) / 0.665
        w, deep = 0.107 - 0.020 * v, 0.046 + 0.006 * v + 0.005 * math.sin(3 * t + 5 * v + s)
        return V(tx + s * (0.107 + 0.050 * v) + s * (w + out) * math.cos(t), (deep + out) * math.sin(t) + 0.05 * math.sin(v * 3.4 + s * 0.8) * v - 0.003, ztr - z)
    for s in (-1, 1):                                                                                     # each half in one piece, from the band to the hem; the two meet in the seam in the middle
        rows = []
        for z, W, D in ((0.0, 0.188, 0.015), (0.042, 0.192, 0.025), (0.046, 0.186, 0.022), (0.105, 0.198, 0.037), (0.17, 0.210, 0.046), (0.215, 0.215, 0.049), (0.265, 0.216, 0.050), (0.33, 0, 0), (0.46, 0, 0), (0.60, 0, 0), (0.75, 0, 0), (0.762, 0, 0), (0.86, 0, 0)):
            f, row = min(1.0, max(0.0, (z - 0.185) / 0.13)), []
            f = f * f * (3 - 2 * f)
            for i in range(n):
                t = -math.pi / 2 - 0.6 + (i * (math.pi + 1.2) / 8 if i < 9 else math.pi + 1.2 + (i - 8) * (math.pi - 1.2) / 4)
                h = i * math.pi / 8
                seat = V(tx + s * W * math.sin(h), -D * math.cos(h) - 0.003, ztr - z) if i < 9 else V(tx, D * (1 - (i - 8) / 2) - 0.003, ztr - z)
                row.append(leg(t, z, s) if f >= 1 else seat.lerp(leg(t, z, s), f))
            rows.append(row)
        wear.append(sewn_up(rows, "cloth_indigo", 11))
    knee = cloth(4, 2, lambda u, v: leg(-math.pi / 2 + 0.62 * (2 * u - 1) + 0.06 * (2 * v - 1), 0.47 + 0.125 * v, 1, 0.0055), "cloth_coral", 0)
    wear.append(knee)
    for q in wear:
        set_sway(q, blow)
    parts += wear + pegs(tx - 0.17, tx + 0.17, 2)
    parts += hang(1.02, 1.98, 0.86, 8, 9, "cloth_coral", lambda i, j: "cloth_cream" if i in (1, 3, 4, 6) else None, 2.2, 0.10, 3, 0.03)
    # the basket below with what is still to come
    b = basket((0, 0, 0), 0.225, 0.20, 18, 4, sx=1.25, handle=False)
    heap = ball(0.20, (0, 0, 0.20), (1.15, 0.95, 0.46), "cloth_cream", 3, 0.55, 2.6, 7)
    heap["convex_edge"] = True
    paint(heap, "cloth_teal", lambda c, i: c.x > 0.055 + 0.05 * math.sin(c.y * 20))
    paint(heap, "cloth_mustard", lambda c, i: c.x < -0.075 and c.y < 0.03)
    parts += place(b + [heap], (-0.55, -0.40, 0), (0, 0, 0.3))
    finish("laundry_line", G, parts, smooth=55, ao_dist=0.5)


def bunting():
    """Hangs between two points 5 m apart: the origin is the middle of the straight line between its ends."""
    X, sag = 2.5, 0.52
    z = lambda x: -sag * (1 - (x / X) ** 2)
    parts = [tube([(x, 0, z(x)) for x in [-X + 2 * X * k / 24 for k in range(25)]], 0.013, 5, "rope")]
    set_sway(parts[0], lambda w: 0.30 * (1 - (w.x / X) ** 2))
    for s in (-1, 1):  # end loops
        parts.append(tube([(s * X + s * 0.028 + math.cos(a) * 0.028, 0, 0.0 + math.sin(a) * 0.028) for a in [TAU * k / 8 for k in range(9)]], 0.009, 5, "rope", caps=False))
        parts.append(knot((s * X, 0, 0), 0.022))
    tone = ("cloth_coral", "cloth_cream", "cloth_teal", "cloth_mustard", "cloth_cream", "cloth_indigo")
    n = 13
    for k in range(n):
        x = -X + 0.20 + (2 * X - 0.40) * (k + 0.5) / n
        lean = 2 * sag * x / X ** 2
        base = 0.30 * (1 - (x / X) ** 2)
        curl = random.uniform(-1, 1)

        def flag(u, v, x=x, lean=lean, curl=curl):
            a = 2 * u - 1
            w = 0.150 * (1 - v * 0.94)
            xx = x + a * w - lean * 0.30 * v * 0.4
            return (xx, 0.050 * v * math.sin(a * 2.0 + curl * 2) + 0.040 * curl * v * v, z(x) + lean * a * w * (1 - v) + 0.014 - 0.345 * v)
        q = cloth(2, 4, flag, tone[k % 6], 0.009, sway=lambda u, v, base=base: min(1, base + 0.75 * v), size=(0.3, 0.34), pattern=lambda i, j, k=k: ("cloth_cream" if tone[k % 6] != "cloth_cream" else "cloth_coral") if j == 0 and k % 2 else None)
        parts.append(q)
        xb = x + (2 * X - 0.40) / n / 2
        if k < n - 1:
            q = ball(0.026, (xb, 0, z(xb)), (1, 1, 1), "rope" if k % 2 else "cloth_mustard", 1)
            set_sway(q, lambda w, xb=xb: 0.30 * (1 - (xb / X) ** 2))
            parts.append(q)
    # The rope that carries it all runs straight from knot to knot. Several pieces hang end to end over the square, and without it their knots float in the
    # empty air between the lamp posts. It comes last: nothing above draws another random number than before.
    parts.append(tube([(X * k / 3, 0, 0) for k in range(-3, 4)], 0.010, 6, "rope"))
    set_sway(parts[-1], lambda w: 0.03 * (1 - (w.x / X) ** 2))
    finish("bunting", G, parts, smooth=55, ao_dist=0.2, ground=False, person=False, views=[(-32, 8), (0, 0), (90, 5), (148, 20)])


def wind_chime():
    """A crooked branch planted in stones carries five long tubes at the height of a walking child or grown-up."""
    line = [(-0.86, 0.02, -0.08), (-0.90, 0.0, 0.55), (-0.94, 0.0, 1.25), (-0.80, 0.0, 1.90), (-0.36, 0.0, 2.26), (0.22, 0.0, 2.33), (0.70, 0.0, 2.22), (0.98, 0.0, 2.00), (0.95, 0.0, 1.82), (0.82, 0.0, 1.80)]
    radii = [0.098, 0.090, 0.084, 0.078, 0.068, 0.058, 0.048, 0.038, 0.028, 0.018]
    parts = [grainy(line, radii, 10, 5, 1.3, 0.07, 0.12, "wood_dark", (False, True), steps=2)]
    parts += footing(-0.86, 0.02, 21, 4, 0.35, 0.18, slots=("stone", "stone"))
    parts.append(grainy([(-0.93, 0.0, 1.10), (-1.04, 0.03, 1.32), (-1.20, 0.05, 1.46)], [0.040, 0.030, 0.018], 7, 8, 2.0, 0.08, 0.12, "wood_dark", (False, True), steps=2))
    S = [V(*p[:3]) for p in spline(line, 8)]
    R = [p[3] for p in spline([tuple(a) + (b,) for a, b in zip(line, radii)], 8)]
    vine = [p[:3] for p in spline([(-0.86 + math.cos(1.3 * k) * 0.105, math.sin(1.3 * k) * 0.105, 0.10 + 0.13 * k) if k < 5 else (-0.92 + math.cos(1.3 * k) * 0.098, math.sin(1.3 * k) * 0.098, 0.10 + 0.13 * k) for k in range(10)], 2)]
    parts += garland(vine, 5, 1, 0.12, 0.095, blooms=("petal_white",), step=5)
    kids, note = {}, {}
    for i, (x, L) in enumerate(zip((-0.44, -0.20, 0.04, 0.28, 0.52), (1.02, 0.93, 0.85, 0.78, 0.72))):
        k = min(range(len(S) // 2 - 8, len(S)), key=lambda j: abs(S[j].x - x) + (9 if S[j].z < 2.1 else 0))
        c, r = S[k], R[k]
        parts += coil((x, 0, c.z), r * 1.10, 0.012, 2, "x", 8)
        piv = V(x, 0, c.z - r - 0.012)
        t0 = -0.310  # low enough for the hand of somebody of a metre and a half
        q = [tube([(0, 0, 0.012), (0, 0, t0 + 0.012)], 0.0075, 5, "rope"), tube([(-0.026, 0, t0 - 0.045), (-0.018, 0, t0 - 0.006), (0, 0, t0 + 0.016), (0.018, 0, t0 - 0.006), (0.026, 0, t0 - 0.045)], 0.006, 4, "rope")]
        rr = 0.049 - 0.0030 * i
        body = lathe([(rr * 0.74, t0 - 0.045), (rr * 0.74, t0 - 0.018), (rr, t0 - 0.018), (rr * 1.06, t0 - 0.026), (rr * 1.06, t0 - 0.052), (rr, t0 - 0.060), (rr, t0 - L + 0.050), (rr * 1.05, t0 - L + 0.044), (rr * 1.05, t0 - L + 0.004), (rr * 0.74, t0 - L), (rr * 0.74, t0 - L + 0.07)], 10, "metal_brass")
        body["convex_edge"] = True
        q += [body, lathe([(rr * 0.76, t0 - 0.044), (0, t0 - 0.044)], 10, "rope"), lathe([(0, t0 - L + 0.06), (rr * 0.76, t0 - L + 0.06)], 10, "rope")]
        q.append(lathe([(rr * 1.01, t0 - L * 0.30), (rr * 1.10, t0 - L * 0.30 - 0.010), (rr * 1.10, t0 - L * 0.30 - 0.050), (rr * 1.01, t0 - L * 0.30 - 0.060)], 12, ("cloth_coral", "cloth_mustard", "cloth_teal", "cloth_cream", "cloth_indigo")[i]))
        kids[f"tube_{i + 1}"] = dict(parts=place(fewer(q, rope="metal_brass"), piv), pivot=tuple(piv))
        note[i + 1] = ([round(v, 3) for v in piv], round(piv.z + t0 - L, 2))
    for k, (dx, m, L) in enumerate(((0.0, "cloth_coral", 0.42), (0.035, "cloth_mustard", 0.34))):  # ribbons at the curled tip
        def rib(u, v, dx=dx, L=L, k=k):
            return (0.83 + dx + 0.05 * v + 0.018 * math.sin(v * 7 + k * 2), 0.022 * (2 * u - 1) + 0.03 * math.sin(v * 5 + k), 1.80 - L * v)
        parts.append(cloth(1, 7, rib, m, 0.008, sway=lambda u, v: v))
    print("CHIME", note)
    finish("wind_chime", G, parts, children=kids, smooth=48, ao_dist=0.4)


def vane(R, front, back, lat=0.42, deep=0.26, nx=5, ny=8, thick=0.006, hub=0.0, sag=0.0):
    """One sail of a folded pinwheel in the XZ plane, seen from -Y. The straight edge runs up +Z from the hub, the free
    corner of the paper is rolled over to the front and pinned on the hub, so its back shows there."""
    def shape(u, v):
        a = u * (1 - v)
        side = lat * R * math.sin(math.pi * v) ** 0.9 * (1 - 0.18 * u)
        return (side + hub * 0.4, -deep * R * (1 - math.cos(math.pi * v)) / 2 + sag * R * math.sin(math.pi * u) * (1 - v), hub + (R - hub) * a + 0.05 * R * math.sin(math.pi * v) * (1 - u))
    q = cloth(nx, ny, shape, front, thick, size=(R, R))
    n = nx * ny
    flip = sum(p.normal.y for p in list(q.data.polygons)[:n // 2]) > 0
    paint(q, back, lambda cc, i: (n <= i < 2 * n) != flip)
    return q


def spin(q, a):
    q.matrix_world = Matrix.Rotation(a, 4, "Y") @ q.matrix_world
    return q


def pinwheel():
    zc, R = 1.130, 0.268
    parts = [stick([(0.004, 0.012, -0.05), (-0.004, 0.010, 0.55), (0, 0.010, zc + 0.045)], 0.0165, "plank", 8, 0.0135, 0.10, 3)]
    rotor = []
    for k, (f, b) in enumerate((("cloth_coral", "cloth_cream"), ("cloth_mustard", "cloth_cream"), ("cloth_teal", "cloth_cream"), ("cloth_coral", "cloth_mustard"))):
        rotor.append(spin(vane(R, f, b), TAU * k / 4))
    rotor += aim([lathe([(0.030, -0.014), (0.035, 0.004), (0.025, 0.018), (0.012, 0.024), (0, 0.026)], 12, "metal_brass")], (0, -0.074, 0), (0, -1, 0))
    rotor.append(tube([(0, 0.0, 0), (0, -0.074, 0)], 0.009, 6, "metal_brass"))
    piv = (0, -0.012, zc)
    # a bow on the stick, a tuft at its foot
    for s in (-1, 1):
        parts.append(leaflet(0.085, 0.055, (0, -0.008, 0.86), 0 if s > 0 else math.pi, 0.45, 0.5, 0.35, "cloth_teal", 0.4))
        def tail(u, v, s=s):
            return (s * (0.012 + 0.045 * v) + 0.013 * (2 * u - 1), -0.014 - 0.012 * math.sin(v * 5), 0.858 - 0.16 * v)
        parts.append(cloth(1, 4, tail, "cloth_teal", 0.006, sway=lambda u, v: v))
    parts.append(ball(0.017, (0, -0.014, 0.862), (1, 1, 1), "cloth_teal", 1))
    parts += grass([(-0.07, -0.05, 0), (0.05, 0.08, 0), (0.07, -0.04, 0)], 6, 0.15)
    finish("pinwheel", G, parts, children={"rotor": dict(parts=place(rotor, piv), pivot=piv)}, smooth=60, ao_dist=0.25)


def pinwheel_big():
    zc, R = 2.300, 0.90
    parts = [board((0, 0.12, -0.08), (0, 0.12, zc + 0.20), 0.150, 0.150, "wood_dark", up=(0, 1, 0), cuts=4, bev=0.022, w2=0.115, t2=0.115)]
    parts.append(lathe([(0.088, 0), (0.098, 0.022), (0.050, 0.070), (0, 0.090)], 4, "wood_dark", at=(0, 0.12, zc + 0.190), rot=(0, 0, math.pi / 4)))
    for k in range(4):  # braces
        a = TAU * k / 4
        d = V(math.cos(a), math.sin(a), 0)
        parts.append(board(V(0, 0.12, 0) + d * 0.56 + V(0, 0, 0.02), V(0, 0.12, 0) + d * 0.055 + V(0, 0, 0.72), 0.082, 0.062, "wood_dark", up=(-d.y, d.x, 0), cuts=0))
        parts.append(board(V(0, 0.12, 0) + d * 0.64 + V(0, 0, 0.035), V(0, 0.12, 0) - d * 0.02 + V(0, 0, 0.035), 0.100, 0.070, "wood_dark", cuts=0))
        parts.append(peg(V(0, 0.12, 0) + d * 0.094 + V(0, 0, 0.665), d, 0.016, 0.014, "rope"))
    parts += aim([lathe([(0.105, 0), (0.112, 0.02), (0.088, 0.055), (0.060, 0.10), (0, 0.10)], 14, "wood_dark")], (0, 0.125, zc), (0, -1, 0))
    parts += coil((0, 0.12, 1.62), 0.106, 0.022, 2, sides=12)
    # tail fin behind
    parts.append(stick([(0, 0.15, zc), (0, 0.60, zc + 0.02), (0, 0.98, zc + 0.03)], 0.030, "wood_dark", 8, 0.024))
    fin = [(0.0, -0.05), (0.42, -0.20), (0.36, 0.0), (0.42, 0.24), (0.0, 0.10)]
    parts.append(prism(fin, 0.022, (0, 0.80, zc + 0.01), (0, 0, math.pi / 2), "paint_teal", 0.007, 1))
    parts.append(prism([(0.06, -0.022), (0.30, -0.085), (0.27, 0.0), (0.30, 0.125), (0.06, 0.062)], 0.030, (0, 0.80, zc + 0.01), (0, 0, math.pi / 2), "plank_white", 0.005, 1))
    rotor = []
    tones = ("cloth_coral", "cloth_mustard", "cloth_cream", "cloth_teal")
    for k in range(8):
        a = TAU * k / 8
        f = tones[k % 4]
        rotor.append(spin(vane(R, f, "cloth_cream" if f != "cloth_cream" else "cloth_coral", lat=0.30, deep=0.24, nx=5, ny=8, thick=0.014, hub=0.06), a))
        rotor.append(spin(stick([(0, 0.004, 0.05), (0, 0.004, R * 0.5), (0, 0.006, R + 0.012)], 0.020, "wood_dark", 7, 0.014, 0.05, k), a))
        rotor.append(spin(ball(0.026, (0, 0.006, R + 0.022), (1, 1, 1), "metal_brass", 1), a))
    rotor += aim([lathe([(0, -0.06), (0.080, -0.060), (0.094, -0.040), (0.094, 0.14), (0.080, 0.190), (0, 0.190)], 14, "wood_dark")], (0, -0.02, 0), (0, -1, 0))
    rotor += aim([lathe([(0.088, -0.02), (0.112, 0.0), (0.116, 0.018), (0.090, 0.050), (0.040, 0.072), (0, 0.076)], 14, "metal_brass")], (0, -0.220, 0), (0, -1, 0))
    rotor[0]["convex_edge"] = True
    for x, y, k in ((0.32, -0.24, 0.27), (-0.30, -0.14, 0.23), (-0.24, 0.48, 0.28)):
        parts.append(stone((x, y, -0.05), (k, k * 0.86, k * 0.72), int(x * 100) + 260, "stone", 0.022))
    parts += grass([(0.16, -0.30, 0), (-0.42, 0.10, 0), (0.44, 0.10, 0), (0.05, 0.62, 0)], 8, 0.19)
    piv = (0, -0.045, zc)
    finish("pinwheel_big", G, parts, children={"rotor": dict(parts=place(rotor, piv), pivot=piv)}, smooth=55, ao_dist=0.5)


def kite():
    """Origin at the knot where the flying line is tied. The kite's face looks toward -Y and down at whoever holds it."""
    H, W, k = 1.18, 0.98, 0.32
    tilt = math.radians(24)  # top leans away
    M = Matrix.Translation((0, 0.40, 0.10)) @ Matrix.Rotation(-tilt, 4, "X")
    T, B, Lf, Rt = V(0, 0, H * k), V(0, 0, -H * (1 - k)), V(W / 2, 0, 0), V(-W / 2, 0, 0)
    parts = []
    for a, b, m in ((T, Lf, "cloth_coral"), (Lf, B, "cloth_mustard"), (B, Rt, "cloth_teal"), (Rt, T, "cloth_cream")):
        def panel(u, v, a=a, b=b):  # from the crossing out to the edge a-b, bellied by the wind
            e = a.lerp(b, u)
            p = e * v
            return (p.x, 0.085 * math.sin(math.pi * u) * math.sin(math.pi * min(1, v)) + 0.055 * v * (1 - (2 * u - 1) ** 2) * 0.6 + 0.045 * (1 - v) * 0, p.z * (1 - 0.035 * math.sin(math.pi * u) * v))
        q = cloth(6, 5, panel, m, 0.008, sway=lambda u, v: 0.10 * math.sin(math.pi * u) * v)
        parts.append(q)
    for a, b in ((T, Lf), (Lf, B), (B, Rt), (Rt, T)):  # hem cord
        parts.append(tube([V(*[(a.lerp(b, f)).x, 0.033 * math.sin(math.pi * f), (a.lerp(b, f)).z * (1 - 0.035 * math.sin(math.pi * f))]) for f in [j / 6 for j in range(7)]], 0.0085, 5, "cloth_indigo"))
    parts.append(stick([T + V(0, 0.012, 0.025), V(0, 0.018, 0), B + V(0, 0.012, -0.02)], 0.0125, "wood", 7))
    parts.append(stick([Lf + V(0.02, 0.012, 0), V(0, 0.034, 0), Rt + V(-0.02, 0.012, 0)], 0.0115, "wood", 7))
    parts += [ball(0.024, V(0, 0.026, 0), (1, 1, 1), "rope", 1)] + [ball(0.018, q, (1, 1, 1), "wood_dark", 1) for q in (T + V(0, 0, 0.022), B + V(0, 0, -0.018), Lf + V(0.018, 0, 0), Rt + V(-0.018, 0, 0))]
    # a sun in the middle

    sail = surf(parts[:4])

    def on(x, z, out):  # a point on the bellied cloth, a little in front of it
        hits = [sail.ray_cast(V(x + a, -1, z + b), V(0, 1, 0))[0] for a, b in ((0.0003, 0.0003), (0.0032, 0.0003), (-0.0032, 0.0003), (0.0003, 0.0032), (0.0003, -0.0032), (0.006, 0.0003), (-0.006, 0.0003), (0.0003, 0.006), (0.0003, -0.006))]
        return V(x, min(h.y for h in hits if h) - out, z)
    round_ = lambda r, n, z=0.0: [(r * math.cos(TAU * i / n + z), r * math.sin(TAU * i / n + z)) for i in range(n)]
    for r, n, out, m in ((0.176, 24, 0.0055, "cloth_indigo"), (0.080, 16, 0.0110, "cloth_mustard")):         # a round patch, and the disc of the sun on it
        rings = [round_(r * f, n) for f in (1.0, 0.72, 0.42)]
        verts = [on(x, z, out) for k, ring in enumerate(rings) for x, z in ring] + [on(0, 0, out)]
        faces = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(2) for i in range(n)] + [(2 * n + i, 2 * n + (i + 1) % n, 3 * n) for i in range(n)]
        parts.append(from_mesh("sun", verts, faces, m))
    verts, faces = [], []
    for i in range(12):                                                                                   # its rays, long and short by turns
        a, far, b = TAU * (i + 0.5) / 12, 0.162 if i % 2 else 0.142, len(verts)
        c, d, w = V(math.cos(a), 0, math.sin(a)), V(-math.sin(a), 0, math.cos(a)), 0.0175
        for q in (c * 0.092 - d * w, c * 0.092 + d * w, c * 0.120 + d * w * 0.75, c * far, c * 0.120 - d * w * 0.75):
            verts.append(on(q.x, q.z, 0.0110))
        faces.append((b, b + 1, b + 2, b + 3, b + 4))
    parts.append(from_mesh("rays", verts, faces, "cloth_mustard"))
    for q in parts[-3:]:
        metric_uv(q)
        if q.data.polygons[0].normal.y > 0:
            q.data.flip_normals()
        set_sway(q, lambda w: 0.10 * math.sin(math.pi * min(1.0, abs(w.x) / (W / 2) / max(1e-6, abs(w.x) / (W / 2) + (w.z / T.z if w.z > 0 else w.z / B.z)))) * min(1.0, abs(w.x) / (W / 2) + (w.z / T.z if w.z > 0 else w.z / B.z)))
    for q in parts:
        q.matrix_world = M @ q.matrix_world
    bpy.context.view_layer.update()
    for q in (V(0, 0, H * k * 0.62), V(W * 0.27, 0.02, 0), V(-W * 0.27, 0.02, 0), V(0, 0, -H * 0.36)):  # bridle
        parts.append(tube([M @ q, V(0, 0, 0)], 0.0045, 4, "rope"))
    parts.append(ball(0.016, (0, 0, 0), (1, 1, 1.2), "rope", 1))
    # ribbon tail
    t0 = M @ (B + V(0, 0, -0.02))
    LT = 2.7

    def path(f):
        return t0 + V(0.20 * math.sin(f * 8.5) * f ** 0.7, 0.16 + 0.95 * f ** 1.4 - 0.16 * (1 - f), -LT * 0.86 * f + 0.10 * math.sin(f * 6.5) * f)

    def tail(u, v):
        c = path(v)
        tw = 0.9 * math.sin(v * 9 + 0.6)
        w = 0.036 * (1 - 0.35 * v)
        return c + V(math.cos(tw), math.sin(tw), 0) * w * (2 * u - 1)
    parts.append(cloth(1, 30, tail, "cloth_coral", 0.007, sway=lambda u, v: v, pattern=lambda i, j: "cloth_cream" if j % 6 in (4, 5) else None))
    for i, m in enumerate(("cloth_mustard", "cloth_teal", "cloth_cream", "cloth_indigo", "cloth_mustard")):
        f = 0.16 + 0.175 * i
        c = path(f)
        a = 0.9 * math.sin(f * 9 + 0.6)
        k_ = 1 - 0.25 * f
        for s in (0, math.pi):
            q = place([leaflet(0.135 * k_, 0.120 * k_, (0, 0, 0), s, 0.10, 0.1, 0.22, m, 0.0, wide=(0.55, 1.0))], c, (math.pi / 2, 0, 0.25 * math.sin(a)))[0]
            set_sway(q, lambda w, f=f: f)
            parts.append(q)
        q = ball(0.020 * k_, c, (1, 1, 1), m, 1)
        set_sway(q, lambda w, f=f: f)
        parts.append(q)
    finish("kite", G, parts, smooth=58, ao_dist=0.25, ground=False, person=False, views=[(-32, 5), (0, 0), (90, 0), (148, 20)])


# ================================================================== music, tools, treasure
def bell_small():
    zb, y0 = 1.585, -0.40
    parts = [board((0, 0, -0.08), (0, 0, 1.98), 0.140, 0.140, "wood_dark", up=(0, 1, 0), cuts=3, bev=0.022, w2=0.115, t2=0.115)]
    parts.append(board((0, 0.20, 1.700), (0, -0.62, 1.700), 0.095, 0.105, "wood", cuts=2, bev=0.016))
    parts.append(board((0, -0.05, 1.28), (0, -0.33, 1.655), 0.070, 0.070, "wood", up=(0, -1, -1), cuts=0, bev=0.012))
    parts.append(board((0, 0.05, 1.40), (0, 0.17, 1.655), 0.060, 0.060, "wood", up=(0, 1, -1), cuts=0, bev=0.012))
    parts += [peg((s * 0.062, 0, 1.70), (s, 0, 0), 0.020, 0.016, "plank", 7) for s in (-1, 1)]
    lo, hi = 1.870, 2.080  # a small shingled roof keeps the rain off
    parts += shingles((0.33, -0.72, lo), (0.33, 0.28, lo), (0, -0.72, hi), (0, 0.28, hi), 3, 5, 4, "roof_red")
    parts += shingles((-0.33, 0.28, lo), (-0.33, -0.72, lo), (0, 0.28, hi), (0, -0.72, hi), 3, 5, 5, "roof_red")
    parts.append(board((0, -0.76, hi + 0.035), (0, 0.32, hi + 0.035), 0.075, 0.040, "wood_dark", cuts=1))
    for y in (-0.60, 0.17):
        for s in (-1, 1):
            parts.append(board((s * 0.30, y, lo - 0.005), (0, y, hi - 0.010), 0.055, 0.045, "wood_dark", up=(0, 1, 0), cuts=0))
        if y < 0:
            parts.append(board((0, y + 0.01, 1.74), (0, y + 0.01, hi - 0.02), 0.070, 0.055, "wood_dark", up=(0, 1, 0), cuts=0))
    parts.append(tube([(0, y0 + 0.030, 1.655), (0, y0 + 0.030, 1.615), (0, y0 + 0.012, 1.592), (0, y0 - 0.012, 1.592), (0, y0 - 0.030, 1.615), (0, y0 - 0.030, 1.655)], 0.012, 6, "metal_iron"))
    parts += footing(0, 0, 31, 4, 0.26, 0.17)
    piv = (0, y0, zb)
    b = bell(0.175, 0.255, sides=20)
    b.append(rope([(0, 0, -0.300), (0.004, 0, -0.42), (-0.004, 0, -0.56), (0, 0, -0.66)], 0.0095, 5))
    b.append(ball(0.024, (0, 0, -0.66), (1, 1, 1), "cloth_mustard", 1))
    b.append(bristles(-0.665, -0.775, 0.012, 0.030, 10, "cloth_coral", 1.0, 5, 0.0))
    for q in b[-3:]:
        set_sway(q, lambda w: 0.5 * max(0, min(1, (-0.30 - w.z) / 0.45)))
    vine = [(math.cos(1.2 * k + 0.5) * 0.098, math.sin(1.2 * k + 0.5) * 0.098, 0.08 + 0.105 * k) for k in range(11)]
    parts += garland(vine, 9, 1, 0.115, 0.09, step=5)
    finish("bell_small", G, parts, children={"bell": dict(parts=place(b, piv), pivot=piv)}, smooth=48, ao_dist=0.5)


def quilt(P, m, n, puff=0.020, slot="cloth_wine", stud="metal_brass", r=0.011):
    """Buttoned padding over a surface P(u, v, out): u and v run from 0 to 1, out is how far a point stands off the wood. Between the buttons the
    stuffing swells; the seams from button to button are dark. m, n: half cushions along u and v."""
    verts, dusk = [], []
    for j in range(n + 1):
        for i in range(m + 1):
            rim, button = i in (0, m) or j in (0, n), (i + j) % 2 == 0
            verts.append(P(i / m, j / n, 0.40 * puff if rim else 0.0 if button else puff))
            dusk.append((0.55 if button else 0.18) if rim else 0.70 if button else 0.0)
    faces = []
    for j in range(n):
        for i in range(m):
            a = j * (m + 1) + i
            a, b, c, d = a, a + 1, a + m + 2, a + m + 1
            faces += [(a, b, c), (a, c, d)] if (i + j) % 2 == 0 else [(a, b, d), (b, c, d)]
    q = from_mesh("quilt", verts, faces, slot)
    metric_uv(q)
    _face_attr(q.data, "rnd", 0.5)
    q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(dusk, dtype=np.float32))
    q["convex_edge"] = False
    room = P(0.5, 0.5, 0.2) - P(0.5, 0.5, 0.0)
    f = min(q.data.polygons, key=lambda f: (f.center - P(0.5, 0.5, 0.0)).length)
    if f.normal.dot(room) < 0:
        q.data.flip_normals()
    vs, fs = [], []                                                        # the buttons, small gilt nails
    for j in range(1, n):
        for i in range(1, m):
            if (i + j) % 2 == 0:
                o, e = P(i / m, j / n, 0.004), 1e-3
                x, y = (P(i / m + e, j / n, 0.004) - o).normalized(), (P(i / m, j / n + e, 0.004) - o).normalized()
                up = x.cross(y).normalized()
                if up.dot(P(i / m, j / n, 0.1) - o) < 0:
                    up.negate()
                    x = -x
                b = len(vs)
                vs += [o + x * r, o + y * r, o - x * r, o - y * r, o + up * (r * 0.9)]
                fs += [(b + k, b + (k + 1) % 4, b + 4) for k in range(4)]
    studs = from_mesh("studs", vs, fs, stud)
    metric_uv(studs)
    _face_attr(studs.data, "rnd", 0.6)
    studs["convex_edge"] = False
    return [q, studs]


def straw_nest(c, rx, ry, h, rng, stalks=22):
    """A nest of straw with a hollow in the middle: the picture of the straw runs round it, and loose stalks stick out."""
    c, n = V(*c), 13
    verts, uv = [], []
    jit = [rng.uniform(-1, 1) for _ in range(4 * n)]
    for k, (f, z) in enumerate(((1.0, 0.0), (0.88, 0.72), (0.70, 1.0), (0.42, 0.34))):
        for i in range(n):
            a = TAU * i / n
            g = f * (1 + 0.07 * jit[k * n + i])
            verts.append(c + V(math.cos(a) * rx * g, math.sin(a) * ry * g, h * z * (1 + 0.20 * jit[(k * n + 5 * i) % (4 * n)])))
    verts.append(c + V(0, 0, h * 0.16))
    faces = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(3) for i in range(n)] + [(3 * n + i, 3 * n + (i + 1) % n, 4 * n) for i in range(n)]
    q = from_mesh("nest", verts, faces, "straw")
    q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array([0.75] * n + [0.25] * n + [0.0] * n + [0.55] * n + [0.80], dtype=np.float32))
    layer = q.data.uv_layers.get("UVMap") or q.data.uv_layers.new(name="UVMap")
    for f in q.data.polygons:
        g = math.atan2(f.center.y - c.y, f.center.x - c.x)
        for li in f.loop_indices:
            w = q.data.vertices[q.data.loops[li].vertex_index].co - c
            a = math.atan2(w.y, w.x) if w.xy.length > 1e-4 else g
            a += TAU * round((g - a) / TAU)
            layer.data[li].uv = (w.xy.length * 2.6 + w.z * 2.0, a * (rx + ry) * 1.1)
    if q.data.polygons[-1].normal.z < 0:
        q.data.flip_normals()
    q["has_uv"], q["convex_edge"] = True, True
    parts = [q]
    for i in range(stalks):
        a = TAU * (i + rng.uniform(-0.3, 0.3)) / stalks
        f = rng.uniform(0.58, 0.94)
        o = c + V(math.cos(a) * rx * f, math.sin(a) * ry * f, h * rng.uniform(0.80, 1.14))
        d = (V(-math.sin(a) * rx, math.cos(a) * ry, 0).normalized() * rng.choice((-1, 1)) + V(math.cos(a), math.sin(a), 0) * rng.uniform(-0.1, 0.75) + V(0, 0, rng.uniform(-0.10, 0.45))).normalized()
        L = rng.uniform(0.07, 0.15)
        q = tube([o - d * L * 0.6, o + d * L * 0.6], [0.0042, 0.0034], 3, "straw")
        _face_attr(q.data, "rnd", rng.uniform(0.45, 1.0))
        parts.append(q)
    return parts


def chest():
    W, D, H, t = 0.94, 0.58, 0.44, 0.036
    parts = []
    y0, y1 = -D / 2, D / 2
    for sy in (-1, 1):  # front and back boards
        for k in range(3):
            z = 0.075 + (H - 0.055) * (k + 0.5) / 3 * 0.955
            parts.append(board((-W / 2 + 0.02, sy * (D / 2 - t / 2), z), (W / 2 - 0.02, sy * (D / 2 - t / 2), z), 0.128, t, "wood", up=(0, sy, 0), cuts=5, plain=True, warp=0.3))
    for sx in (-1, 1):
        for k in range(3):
            z = 0.075 + (H - 0.055) * (k + 0.5) / 3 * 0.955
            parts.append(board((sx * (W / 2 - t / 2), y0 + 0.02, z), (sx * (W / 2 - t / 2), y1 - 0.02, z), 0.128, t, "wood", up=(sx, 0, 0), cuts=3, plain=True, warp=0.3))
        for sy in (-1, 1):
            parts.append(board((sx * (W / 2 - 0.030), sy * (D / 2 - 0.030), 0.0), (sx * (W / 2 - 0.030), sy * (D / 2 - 0.030), H + 0.012), 0.088, 0.088, "wood_dark", up=(0, 1, 0), cuts=1, bev=0.016))
            parts.append(ball(0.052, (sx * (W / 2 - 0.030), sy * (D / 2 - 0.030), 0.016), (1, 1, 0.75), "metal_brass", 2))
    parts += [board((-W / 2 + 0.03, sy * (D / 2 - 0.012), z), (W / 2 - 0.03, sy * (D / 2 - 0.012), z), 0.050, 0.050, "wood_dark", up=(0, 1, 0), cuts=4, bev=0.012) for sy in (-1, 1) for z in (0.080, H - 0.010)]
    parts += [board((sx * (W / 2 - 0.012), y0 + 0.04, z), (sx * (W / 2 - 0.012), y1 - 0.04, z), 0.050, 0.050, "wood_dark", up=(1, 0, 0), cuts=2, bev=0.012) for sx in (-1, 1) for z in (0.080, H - 0.010)]
    # padded lining, buttoned like a good armchair, with a cord along its upper edge and a nest of straw on its floor
    a, b, zf, zt = W / 2 - t - 0.004, D / 2 - t - 0.004, 0.118, H - 0.006
    up = lambda v: zf + (zt - zf) * v
    soft = quilt(lambda u, v, o: V(-a + 2 * a * u, -b + o, up(v)), 10, 4) + quilt(lambda u, v, o: V(-a + 2 * a * u, b - o, up(v)), 10, 4)
    soft += quilt(lambda u, v, o: V(-a + o, -b + 2 * b * u, up(v)), 6, 4) + quilt(lambda u, v, o: V(a - o, -b + 2 * b * u, up(v)), 6, 4)
    q = from_mesh("floor", [(-a, -b, zf + 0.002), (a, -b, zf + 0.002), (a, b, zf + 0.002), (-a, b, zf + 0.002)], [(0, 1, 2, 3)], "cloth_wine")
    metric_uv(q)
    soft.append(q)
    e, c = 0.030, 0.004
    soft.append(tube([(-a + e, -b + c, zt), (a - e, -b + c, zt), (a - c, -b + e, zt), (a - c, b - e, zt), (a - e, b - c, zt), (-a + e, b - c, zt), (-a + c, b - e, zt), (-a + c, -b + e, zt), (-a + e, -b + c, zt)], 0.0105, 5, "rope", caps=False))
    soft += straw_nest((0.0, 0.0, zf + 0.004), 0.36, 0.205, 0.108, random.Random(41))
    for x in (-0.25, 0.25):  # iron straps with rivets
        parts.append(board((x, y0 - 0.004, 0.060), (x, y0 - 0.004, H + 0.012), 0.062, 0.016, "metal_iron", up=(0, -1, 0), cuts=1, plain=True, warp=0))
        parts.append(board((x, y1 + 0.004, 0.060), (x, y1 + 0.004, H + 0.012), 0.062, 0.016, "metal_iron", up=(0, 1, 0), cuts=1, plain=True, warp=0))
        parts += [peg((x, y0 - 0.014, z), (0, -1, 0), 0.011, 0.007, "metal_brass", 6) for z in (0.15, 0.26, 0.37)]
    parts.append(prism([(-0.075, 0.075), (0.075, 0.075), (0.082, 0.0), (0.045, -0.078), (0, -0.098), (-0.045, -0.078), (-0.082, 0.0)], 0.022, (0, y0 - 0.014, H - 0.068), (0, 0, 0), "metal_brass", 0.006, 1))
    parts.append(prism([(0.012, 0.012), (0.012, -0.030), (-0.012, -0.030), (-0.012, 0.012), (-0.009, 0.022), (0, 0.027), (0.009, 0.022)], 0.006, (0, y0 - 0.026, H - 0.088), (0, 0, 0), "hair_dark", 0))
    for s in (-1, 1):  # rope handles
        x = s * (W / 2 + 0.016)
        parts.append(rope([(x, -0.125, 0.315), (x + s * 0.034, -0.108, 0.290), (x + s * 0.050, 0.0, 0.240), (x + s * 0.034, 0.108, 0.290), (x, 0.125, 0.315)], 0.0165, 6, steps=3))
        parts += [knot((x, y, 0.318), 0.030) for y in (-0.125, 0.125)]
    # ---- the lid: a barrel top of staves, hinged at the back top edge
    zh = H + 0.018
    R = D / 2 + 0.004
    rise = 0.205
    arc = lambda a, o=0.0: (math.cos(a) * (R + o), zh + 0.030 + math.sin(a) * (rise + o))
    lid = []
    n = 8
    for k in range(n):
        a0, a1 = math.pi * k / n, math.pi * (k + 1) / n
        rows = []
        dl = random.uniform(-0.003, 0.003)
        for x in (-W / 2 + 0.028, -0.30, -0.20, 0.0, 0.20, 0.30, W / 2 - 0.028):
            p, q, pi_, qi = arc(a0 + 0.012, dl), arc(a1 - 0.012, dl), arc(a0 - 0.01, -0.034), arc(a1 + 0.01, -0.034)
            rows.append([(x, *p), (x, *q), (x, *qi), (x, *pi_)])
        q = loft(rows, "plank" if k % 3 == 1 else "wood")
        _fix_normals(q)
        q["convex_edge"] = True
        lid.append(q)
    for s in (-1, 1):  # end pieces
        outline = [arc(math.pi * k / 10, -0.012) for k in range(11)]
        poly = [(y, z - zh) for y, z in outline] + [(-R + 0.012, 0.0), (R - 0.012, 0.0)]
        lid.append(prism(poly, 0.044, (s * (W / 2 - 0.024), 0, zh), (0, 0, math.pi / 2), "wood_dark", 0.010, 1))
    for x in (-0.25, 0.25):  # straps go over the lid
        rows = []
        for k in range(13):
            a = math.pi * k / 12
            p, q = arc(a, 0.013), arc(a, -0.002)
            rows.append([(x - 0.031, *q), (x - 0.031, *p), (x + 0.031, *p), (x + 0.031, *q)])
        q = loft(rows, "metal_iron")
        _fix_normals(q)
        q["convex_edge"] = True
        lid.append(q)
        for a in (0.42, 1.0, math.pi - 1.0, math.pi - 0.42):
            y, z = arc(a, 0.013)
            lid.append(peg((x, y, z), (0, math.cos(a), math.sin(a)), 0.011, 0.007, "metal_brass", 6))
    lid += [board((-W / 2 + 0.004, sy * (D / 2 - 0.012), zh + 0.016), (W / 2 - 0.004, sy * (D / 2 - 0.012), zh + 0.016), 0.040, 0.050, "wood_dark", up=(0, 1, 0), cuts=4, bev=0.011) for sy in (-1, 1)]
    lid.append(prism([(-0.040, 0.10), (0.040, 0.10), (0.036, -0.022), (0.018, -0.048), (-0.018, -0.048), (-0.036, -0.022)], 0.016, (0, y0 - 0.030, zh + 0.012), (0, 0, 0), "metal_brass", 0.005, 1))
    lid.append(leaflet(0.070, 0.050, (0, y0 - 0.0385, zh + 0.035), 0, 0, 0, 0.12, "metal_brass"))
    q = lid[-1]
    q.matrix_world = Matrix.Translation((0, y0 - 0.0400, zh + 0.032)) @ Matrix.Rotation(-math.pi / 2, 4, "Y") @ Matrix.Rotation(-math.pi / 2, 4, "X") @ Matrix.Translation(-V(0, y0 - 0.0385, zh + 0.035))
    piv = (0, D / 2, zh)
    parts += [lathe([(0.016, -0.045), (0.016, 0.045), (0, 0.045)], 7, "metal_iron", at=(x, D / 2 + 0.010, zh), rot=(0, math.pi / 2, 0)) for x in (-0.25, 0.25)]
    lid += quilt(lambda u, v, o: V((W / 2 - 0.046) * (2 * u - 1), *arc(math.pi * (0.035 + 0.93 * v), -0.037 - o)), 10, 6, 0.018)
    parts += soft
    for q in parts + lid:
        apply(q)
    lie, stand = Matrix.Identity(4), Matrix.Translation(piv) @ Matrix.Rotation(-math.radians(104), 4, "X") @ Matrix.Translation(-V(*piv))
    gone = unseen([[(q, lie) for q in parts] + [(q, lie) for q in lid], [(q, lie) for q in parts] + [(q, stand) for q in lid]], rays=220)
    print(f"UNSEEN chest {gone} triangles taken away")
    # Only an open chest shows its lining, so the shade is taken with the lid away. With the lid on everything in there would be black.
    shade = swlib.bake
    swlib.bake = lambda objs, *a, **k: [shade([o], *a, **k) for o in objs]
    try:
        finish("chest", G, fewer(parts, hair_dark="metal_iron"), children={"lid": dict(parts=fewer(lid, plank="wood"), pivot=piv)}, smooth=45, ao_dist=0.35, person=False)
    finally:
        swlib.bake = shade


def telescope():
    zp = 1.360
    parts = []
    hub = V(0, 0, 1.130)
    for k in range(3):
        a = TAU * k / 3 + math.pi / 2
        d, sd = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        foot = d * 0.520 + V(0, 0, 0.0)
        knee = hub + d * 0.075 + V(0, 0, -0.02)
        mid = knee.lerp(foot, 0.56)
        for s in (-1, 1):  # double upper leg, single lower leg
            parts.append(board(knee + sd * s * 0.030, mid + sd * s * 0.018, 0.034, 0.022, "wood", up=sd, cuts=0, bev=0.006))
        parts.append(board(knee.lerp(foot, 0.40), knee.lerp(foot, 0.965), 0.038, 0.026, "plank", up=sd, cuts=0, bev=0.007, w2=0.030, t2=0.022))
        parts += aim([lathe([(0.0, 0), (0.006, 0.0), (0.021, 0.060), (0.021, 0.085), (0, 0.085)], 8, "metal_brass")], foot + V(0, 0, -0.012), knee - foot)
        q = box((0.080, 0.050, 0.036), material="metal_brass", bev=0.007, seg=1)
        parts += aim([q], mid, foot - knee, 0)
        q.matrix_world = Matrix.Translation(mid) @ Matrix((sd, d.cross(sd) * -1, d)).transposed().to_4x4() @ Matrix.Rotation(0, 4, "Z")
        parts.append(tube([hub + d * 0.02 + V(0, 0, -0.33), knee.lerp(foot, 0.36)], 0.0075, 5, "metal_brass"))
        parts += [peg(knee + sd * s * 0.045, sd * s, 0.014, 0.010, "metal_brass", 7) for s in (-1, 1)]
    parts.append(lathe([(0, 1.075), (0.050, 1.075), (0.078, 1.095), (0.092, 1.120), (0.092, 1.150), (0.060, 1.166), (0.030, 1.178), (0.026, 1.215), (0.034, 1.228), (0, 1.230)], 16, "metal_brass"))
    parts.append(lathe([(0, 0.780), (0.022, 0.782), (0.030, 0.800), (0.022, 0.820), (0.010, 0.830), (0.010, 1.08), (0, 1.08)], 10, "metal_brass"))
    # yoke
    parts.append(tube([p[:3] for p in spline([(-0.098, 0, zp), (-0.096, 0, zp - 0.075), (-0.055, 0, zp - 0.128), (0, 0, zp - 0.140), (0.055, 0, zp - 0.128), (0.096, 0, zp - 0.075), (0.098, 0, zp)], 2)], 0.0155, 7, "metal_brass"))
    parts += aim([lathe([(0.024, -0.010), (0.028, 0.006), (0.012, 0.012), (0.012, 0.030), (0.027, 0.034), (0.027, 0.048), (0, 0.050)], 9, "metal_iron")], (0.104, 0, zp), (1, 0, 0)) + aim([lathe([(0.024, -0.010), (0.028, 0.006), (0, 0.014)], 9, "metal_iron")], (-0.104, 0, zp), (-1, 0, 0))
    # tube: built along +Z = toward the front, then laid level
    prof = [(0.046, -0.20), (0.050, -0.19), (0.050, 0.02), (0.054, 0.06), (0.062, 0.36), (0.064, 0.50)]
    tb = [lathe([(0, -0.200)] + [(r, z) for r, z in prof] + [(0, 0.500)], 16, "leather_dark")]
    tb.append(lathe([(0.0655, 0.440), (0.082, 0.446), (0.086, 0.458), (0.086, 0.606), (0.092, 0.612), (0.092, 0.634), (0.084, 0.640), (0.076, 0.636), (0.074, 0.585), (0, 0.585)], 18, "metal_brass"))
    tb.append(lathe([(0.0745, 0.589), (0.045, 0.600), (0, 0.604)], 16, "glass_clear"))
    for z, r, h_ in ((0.215, 0.0585, 0.030), (0.020, 0.052, 0.036), (-0.190, 0.050, 0.030)):
        tb.append(lathe([(r - 0.002, z - h_ / 2), (r + 0.008, z - h_ / 2 + 0.004), (r + 0.008, z + h_ / 2 - 0.004), (r - 0.002, z + h_ / 2)], 16, "metal_brass"))
    tb.append(lathe([(0, -0.440), (0.026, -0.440), (0.034, -0.432), (0.034, -0.405), (0.024, -0.395), (0.024, -0.350), (0.033, -0.345), (0.033, -0.205), (0.040, -0.200), (0, -0.20)], 14, "metal_brass"))
    tb.append(lathe([(0, -0.443), (0.017, -0.4425), (0, -0.4400)], 8, "leather_dark"))
    tb += aim([lathe([(0, -0.09), (0.012, -0.09), (0.014, -0.06), (0.012, -0.04), (0.012, 0.05), (0.018, 0.065), (0.018, 0.115), (0, 0.112)], 10, "metal_iron")], (0, -0.082, 0.06), (0, 0, 1))
    tb += [box((0.014, 0.030, 0.020), at=(0, -0.062, z), material="metal_brass", bev=0, seg=1) for z in (0.02, 0.10)]
    tb += aim([lathe([(0.012, 0), (0.012, 0.018), (0.022, 0.022), (0.022, 0.036), (0, 0.038)], 9, "metal_iron")], (0.030, 0, -0.27), (1, 0, 0))
    M = Matrix.Translation((0, 0, zp)) @ Matrix.Rotation(math.pi / 2, 4, "X")
    for q in tb:
        q.matrix_world = M @ q.matrix_world
    finish("telescope", G, parts, children={"tube": dict(parts=tb, pivot=(0, 0, zp))}, smooth=48, ao_dist=0.3)


def easel():
    parts = []
    top = V(0, 0.155, 1.74)
    lean = math.atan2(0.325, 1.74)  # the canvas leans back just as far as the front legs
    for s in (-1, 1):
        parts.append(board((s * 0.365, -0.17, 0.0), top + V(s * 0.045, 0, 0), 0.052, 0.034, "wood", up=(0, -1, 0.2), cuts=2, bev=0.009))
    parts.append(board((0, 0.72, 0.0), top + V(0, 0.030, -0.03), 0.050, 0.036, "wood", up=(0, 1, 0.3), cuts=1, bev=0.009))
    parts.append(board((-0.17, 0.115, 1.500), (0.17, 0.115, 1.500), 0.050, 0.030, "wood_dark", up=(0, -1, 0.2), cuts=0))
    parts.append(board((-0.055, 0.137, top.z - 0.01), (0.055, 0.137, top.z - 0.01), 0.070, 0.050, "wood_dark", up=(0, -1, 0.2), cuts=0))
    parts += [peg((0, 0.112, top.z - 0.01), (0, -1, 0.1), 0.016, 0.014, "metal_brass", 8)]
    zt = 0.715
    yt = -0.17 + 0.325 * zt / 1.74 - 0.046
    parts.append(board((-0.44, yt - 0.055, zt), (0.44, yt - 0.055, zt), 0.120, 0.030, "wood_dark", cuts=1, bev=0.009))
    parts.append(board((-0.44, yt - 0.112, zt + 0.022), (0.44, yt - 0.112, zt + 0.022), 0.034, 0.016, "wood_dark", up=(0, 1, 0), cuts=0))
    # painting in relief: every shape is its own piece of colour
    W, H = 0.76, 0.58
    art = [box((W, 0.030, H), at=(0, 0.010, H / 2), material="paper", bev=0.006, seg=1)]
    w, h0, e = W / 2 - 0.022, 0.022, H - 0.022
    hx = lambda x, b, a, f, ph: b + a * math.sin(x * f + ph)
    xs = [-w + 2 * w * k / 14 for k in range(15)]

    def layer(low, high, y, m):  # a strip of paint between two outlines
        pts = [(x, max(h0, min(e, low(x)))) for x in xs] + [(x, max(h0, min(e, high(x)))) for x in reversed(xs)]
        n = len(xs)
        verts = [(x, y, z) for x, z in pts]
        faces = [(i, i + 1, 2 * n - 2 - i, 2 * n - 1 - i) for i in range(n - 1)]
        q = from_mesh("paint", verts, faces, m)
        if sum(p.normal.y for p in q.data.polygons) > 0:
            q.data.flip_normals()
        metric_uv(q)
        return q
    Y = -0.0065
    art.append(layer(lambda x: h0, lambda x: e, Y, "glass_clear"))
    art.append(layer(lambda x: 0.235 + 0.02 * math.sin(x * 9), lambda x: 0.330 + 0.03 * math.sin(x * 7 + 1), Y - 0.0015, "petal_pink"))
    art += [q for q in aim([lathe([(0.062, 0), (0, 0.001)], 16, "cloth_mustard")], (0.170, Y - 0.0025, 0.360), (0, -1, 0))]
    art.append(layer(lambda x: 0.12, lambda x: 0.268 + 0.002 * math.sin(x * 30), Y - 0.004, "cloth_teal"))
    art.append(layer(lambda x: 0.03, lambda x: hx(x, 0.250, 0.085, 6.2, 2.4) if x < 0.12 else 0.0, Y - 0.0055, "cloth_moss"))
    art.append(layer(lambda x: h0, lambda x: hx(x, 0.135, 0.045, 7.0, 0.2), Y - 0.0070, "leaf_prop"))
    for x0, z0, L in ((0.10, 0.232, 0.08), (0.235, 0.210, 0.10), (0.16, 0.190, 0.06)):
        art.append(prism([(-L / 2, 0), (0, -0.005), (L / 2, 0), (0, 0.005)], 0.002, (x0, Y - 0.0052, z0), material="cloth_cream", bev=0))
    art.append(prism([(0.0, 0.0), (0.050, 0.004), (0.004, 0.088)], 0.003, (0.205, Y - 0.0060, 0.238), material="cloth_coral", bev=0))
    art.append(prism([(-0.004, 0.004), (-0.030, 0.006), (-0.004, 0.066)], 0.003, (0.205, Y - 0.0060, 0.238), material="cloth_cream", bev=0))
    art.append(prism([(-0.040, 0.0), (0.058, 0.0), (0.042, -0.018), (-0.026, -0.018)], 0.003, (0.205, Y - 0.0060, 0.238), material="wood_dark", bev=0))
    for x0, z0, r in ((-0.200, 0.440, 0.040), (-0.150, 0.452, 0.050), (-0.095, 0.438, 0.036), (0.020, 0.500, 0.026), (0.052, 0.506, 0.032)):  # clouds
        art += aim([lathe([(r, 0), (0, 0.001)], 10, "petal_white")], (x0, Y - 0.0030 - 0.0004 * r * 100, z0), (0, -1, 0))
    for x0, z0, m in ((-0.30, 0.085, "cloth_coral"), (-0.22, 0.062, "cloth_mustard"), (-0.10, 0.075, "petal_pink"), (0.02, 0.050, "cloth_coral"), (0.12, 0.070, "petal_white"), (0.27, 0.055, "cloth_mustard"), (0.31, 0.090, "cloth_coral")):
        art += aim([lathe([(0.012, 0), (0, 0.002)], 6, m)], (x0, Y - 0.0085, z0), (0, -1, 0))
    for q in art:
        q.matrix_world = Matrix.Translation((0, yt, zt + 0.016)) @ Matrix.Rotation(-lean, 4, "X") @ q.matrix_world
    parts += art
    # jar of brushes, tubes of paint, a rag; the palette hangs on a peg
    jar = [lathe([(0, 0), (0.032, 0), (0.036, 0.010), (0.036, 0.070), (0.032, 0.076), (0.028, 0.072), (0, 0.060)], 12, "glaze_teal")]
    for k, (dx, dy, m) in enumerate(((0.018, -0.006, "cloth_coral"), (-0.016, 0.004, "cloth_mustard"), (0.004, 0.012, "cloth_indigo"), (-0.004, -0.014, "cloth_cream"))):
        a, b = V(dx * 0.4, dy * 0.4, 0.02), V(dx * 2.6, dy * 1.2, 0.175 + 0.012 * k)
        jar.append(tube([a, b], [0.0040, 0.0055], 5, "plank"))
        jar.append(tube([b, b + (b - a).normalized() * 0.014, b + (b - a).normalized() * 0.040], [0.0070, 0.0095, 0.0020], 6, m))
    parts += place(jar, (0.375, yt - 0.060, zt + 0.015))
    for k, m in enumerate(("cloth_coral", "cloth_teal", "cloth_mustard")):
        parts += place([box((0.060, 0.022, 0.018), material="metal_iron", bev=0.004, seg=1), box((0.014, 0.018, 0.018), at=(0.036, 0, 0), material=m, bev=0.003, seg=1)], (-0.36 + 0.085 * k, yt - 0.078, zt + 0.025), (0, 0, 0.4 - 0.5 * k))
    pal = []
    for k in range(24):  # a kidney shape with a bite for the thumb
        a = TAU * k / 24
        r = 1 + 0.07 * math.sin(2 * a + 0.5) - 0.34 * math.exp(-((a - 3.75) / 0.30) ** 2)
        pal.append((math.cos(a) * 0.128 * r, math.sin(a) * 0.098 * r))
    pl = [prism(pal, 0.012, material="plank", bev=0.003, seg=1), lathe([(0.017, -0.0065), (0.017, 0.0065)], 9, "hair_dark", rot=(math.pi / 2, 0, 0), at=(-0.055, 0, -0.01))]
    pl += aim([lathe([(0.0165, 0), (0, 0.0005)], 9, "hair_dark")], (-0.055, -0.0066, -0.01), (0, -1, 0))
    for k, m in enumerate(("cloth_coral", "cloth_mustard", "cloth_teal", "cloth_indigo", "petal_white", "leaf_prop")):
        a = -0.75 + 0.52 * k
        pl += [ball(0.017, (math.cos(a) * 0.082 + 0.012, -0.007, math.sin(a) * 0.060), (1, 0.42, 0.9), m, 1, 0.3, 3, k)]
    parts += place(pl, (-0.335, -0.150, 0.560), (0.10, 0.45, 0.10))
    parts.append(tube([(-0.335, -0.118, 0.700), (-0.352, -0.140, 0.660), (-0.386, -0.150, 0.600)], 0.004, 4, "rope"))
    finish("easel", G, parts, smooth=48, ao_dist=0.25)


def handpan():
    zr = 0.800
    parts = []
    for k in range(3):  # three crossing legs
        a = TAU * k / 3 + math.pi / 2
        d, sd = V(math.cos(a), math.sin(a), 0), V(-math.sin(a), math.cos(a), 0)
        foot, top = d * 0.315 + sd * 0.05, -d * 0.215 + sd * 0.05 + V(0, 0, 0.735)
        parts.append(stick([foot, foot.lerp(top, 0.5), top], 0.026, "wood", 8, 0.023, 0.06, k, "wood"))
        parts.append(ball(0.029, top + V(0, 0, 0.006), (1, 1, 0.8), "leather_dark", 1))
        parts.append(ball(0.028, foot + V(0, 0, 0.004), (1, 1, 0.6), "leather_dark", 1))
    parts += coil((0, 0, 0.432), 0.074, 0.016, 3, sides=12)
    parts.append(lathe([(0.226, 0.716), (0.244, 0.724), (0.244, 0.742), (0.226, 0.750), (0.214, 0.733), (0.226, 0.716)], 22, "wood_dark"))
    R = 0.300
    rise = 0.118
    dome = lambda r: rise * math.sqrt(max(0, 1 - (r / R) ** 2)) ** 0.92
    prof = [(0.070, zr - 0.112), (0.115, zr - 0.106), (0.20, zr - 0.080), (0.270, zr - 0.040), (R, zr - 0.006), (R + 0.012, zr - 0.004), (R + 0.012, zr + 0.006), (R, zr + 0.008)] + [(r, zr + dome(r)) for r in (0.285, 0.255, 0.205, 0.150, 0.100, 0.074)]
    pan = lathe(prof + [(0.060, zr + dome(0.06) - 0.004), (0.036, zr + dome(0.036) + 0.012), (0, zr + dome(0) + 0.020)], 28, "metal_iron")
    pan["convex_edge"] = True
    parts.append(pan)
    paint(pan, "metal_brass", lambda c, i: c.z > zr + 0.05 and c.xy.length < 0.062 or abs(c.z - zr) < 0.007 and c.xy.length > R)
    for k in range(8):  # tone fields: oval rings with a dimple, big and low at the front
        a = -math.pi / 2 + (k + 1) // 2 * (TAU / 8) * (1 if k % 2 else -1)
        size = 0.062 - 0.0026 * k
        r = 0.194
        d = V(math.cos(a), math.sin(a), 0)
        zc = zr + dome(r)
        slope = (dome(r + 0.02) - dome(r - 0.02)) / 0.04
        n = V(-slope * d.x, -slope * d.y, 1).normalized()
        q = lathe([(size, -0.002), (size * 0.97, 0.0075), (size * 0.84, 0.0085), (size * 0.78, 0.0030), (size * 0.40, 0.0020), (size * 0.32, 0.0065), (0, 0.0095)], 16, "metal_brass")
        q["convex_edge"] = True
        q.matrix_world = Matrix.Translation(V(d.x * r, d.y * r, zc - 0.001)) @ V(0, 0, 1).rotation_difference(n).to_matrix().to_4x4() @ Matrix.Rotation(a, 4, "Z") @ Matrix.Diagonal((1.12, 0.92, 1, 1))
        parts.append(q)
    finish("handpan", G, parts, smooth=55, ao_dist=0.25)


def marimba():
    n = 8
    pitch, zt = 0.152, 0.800
    X = lambda i: (i - (n - 1) / 2) * pitch
    Ls = [0.600 - 0.036 * i for i in range(n)]
    parts, kids, note = [], {}, []
    x0, x1 = X(0) - 0.135, X(n - 1) + 0.135
    node = lambda i: Ls[i] * 0.275  # rails run under the still points of the bars
    ra, rb = node(-0) + 0.0, node(n - 1)
    for s in (-1, 1):
        a, b = V(x0, s * (ra + 0.010), zt - 0.062), V(x1, s * (rb - 0.010), zt - 0.062)
        parts.append(board(a, b, 0.046, 0.060, "wood_dark", up=(0, 0, 1), cuts=3, bev=0.012, warp=0.3))
        cord = [a.lerp(b, k / 24) + V(0, 0, 0.040 + (0.006 if k % 3 == 1 else 0.0)) for k in range(25)]
        parts.append(tube(cord, 0.0080, 5, "cloth_coral"))
    for x, half in ((x0 + 0.02, ra), (x1 - 0.02, rb)):  # crossed legs at both ends
        for s in (-1, 1):
            foot, head = V(x, s * (half + 0.13), 0.0), V(x, -s * (half - 0.015), zt - 0.090)
            q = board(foot, head, 0.058, 0.036, "wood", up=(1, 0, 0), cuts=1, bev=0.010)
            q.matrix_world = Matrix.Translation((s * 0.020, 0, 0)) @ q.matrix_world
            parts.append(q)
            parts.append(ball(0.032, foot + V(s * 0.020, 0, 0.012), (0.9, 1.1, 0.7), "leather_dark", 1))
        zc = (zt - 0.09) * (half + 0.13) / (2 * half + 0.115)
        parts.append(peg((x + (0.042 if x > 0 else -0.042), 0, zc), (1 if x > 0 else -1, 0, 0), 0.022, 0.014, "metal_brass", 8))
        parts.append(board((x, -half - 0.02, zt - 0.100), (x, half + 0.02, zt - 0.100), 0.050, 0.040, "wood_dark", cuts=0, bev=0.010))
    parts.append(board((x0 + 0.05, 0, 0.300), (x1 - 0.05, 0, 0.300), 0.060, 0.034, "wood", up=(0, 1, 0), cuts=1, bev=0.009))
    tone = ("cloth_coral", "fruit_orange", "cloth_mustard", "leaf_prop", "cloth_teal", "crystal", "cloth_indigo", "petal_pink")
    for i in range(n):
        x, L = X(i), Ls[i]
        w = 0.128
        rows = []
        for f in (-1, -0.985, -0.80, -0.70, -0.42, 0, 0.42, 0.70, 0.80, 0.985, 1):  # hollowed underneath like the real thing
            y = f * L / 2
            thin = 0.012 * math.cos(math.pi / 2 * min(1, abs(f) / 0.55)) if abs(f) < 0.55 else 0
            ins = 0.006 if abs(f) == 1 else 0
            hw, up, lo = w / 2 - ins, 0.020 - ins, -0.016 + thin + ins
            rows.append([(x - hw + 0.007, y, zt + lo), (x + hw - 0.007, y, zt + lo), (x + hw, y, zt + lo + 0.007), (x + hw, y, zt + up - 0.008), (x + hw - 0.008, y, zt + up), (x - hw + 0.008, y, zt + up), (x - hw, y, zt + up - 0.008), (x - hw, y, zt + lo + 0.007)])
        q = loft(rows, "plank")
        _fix_normals(q)
        q["convex_edge"] = True
        paint(q, tone[i], lambda c, k, L=L: abs(c.y) > L / 2 * 0.80)
        b = [q]
        b += [lathe([(0.0125, zt + 0.018), (0.0125, zt + 0.026), (0, zt + 0.029)], 7, "metal_brass", at=(x, s * node(i), 0)) for s in (-1, 1)]
        kids[f"bar_{i + 1}"] = dict(parts=fewer(b, metal_brass="plank"), pivot=(x, 0, zt))
        note.append((round(x, 3), round(L, 2)))
        # sounding pipes of bamboo
        ln = 0.420 - 0.040 * i
        r = 0.052 - 0.0015 * i
        zp = zt - 0.050
        pipe = lathe([(r * 0.86, zp - 0.03), (r * 0.86, zp), (r, zp), (r, zp - ln * 0.46), (r * 1.10, zp - ln * 0.495), (r, zp - ln * 0.53), (r * 0.98, zp - ln), (0, zp - ln - 0.006)], 10, "roof_straw")
        pipe["convex_edge"] = True
        parts.append(place([pipe], (x, 0, 0))[0])
        parts.append(lathe([(r * 0.87, zp - 0.028), (0, zp - 0.028)], 10, "hair_dark", at=(x, 0, 0)))
    for s, dx, ang in ((-1, -0.17, 0.10), (1, 0.13, -0.16)):  # a pair of mallets resting on the bars
        a = V(dx - math.sin(ang) * 0.30, -0.255, zt + 0.045)
        d = V(math.sin(ang), math.cos(ang), 0.02)
        parts.append(tube([a, a + d * 0.34], [0.0095, 0.0070], 6, "plank"))
        parts.append(ball(0.034, a + d * 0.352, (1, 1, 1), "cloth_coral" if s < 0 else "cloth_teal", 2))
    print("MARIMBA bars (x, length)", note, "z", zt)
    finish("marimba", G, fewer(parts, hair_dark="leather_dark", plank="wood"), children=kids, smooth=48, ao_dist=0.3)


# ================================================================== the glider
def glider():
    """Origin = centre of the grip bar. Nose toward -Y, the keel is 0.78 m above the bar."""
    parts = []
    X = 1.70
    nose = V(0, -1.06, 0.880)

    def lead(f):  # leading edge, f 0 nose .. 1 wing tip
        return V(X * f, -1.06 + 0.30 * f + 0.86 * f ** 2.2, 0.880 - 0.085 * f - 0.175 * f * f)

    def trail(f):
        k = f * 4
        scallop = 0.115 * math.sin(math.pi * (k % 1.0 if f < 1 else 0)) ** 0.8 if 0 < f < 1 else 0
        return V(X * f * 1.0, 0.46 - 0.10 * f + 0.02 * math.cos(f * 6) - scallop, 0.735 - 0.035 * f - 0.050 * f * f)

    def wing(s):
        def shape(u, v):
            a, b = lead(u), trail(u)
            if u == 1:
                b = a + V(0.02, 0.16, -0.02)
            p = a.lerp(b, v)
            camber = 0.135 * (1 - 0.65 * u) * math.sin(math.pi * v ** 0.72)
            puff = 0.050 * abs(math.sin(math.pi * 4 * u)) * math.sin(math.pi * v ** 0.8)
            return (s * p.x, p.y, p.z + camber + puff + 0.012)
        return shape
    nu, nv = 16, 8
    tone = ("cloth_coral", "cloth_cream", "cloth_coral", "cloth_cream")
    for s in (-1, 1):
        q = cloth(nu, nv, wing(s), "cloth_cream", 0.014, sway=lambda u, v: 0.80 * max(0, (v - 0.55) / 0.45) ** 1.3 * (0.35 + 0.65 * abs(math.sin(math.pi * 4 * u))), size=(1.7, 1.4),
                  pattern=lambda i, j: "cloth_coral" if j == 0 or (tone[i // 4] == "cloth_coral") != (j == nv - 1) else None)
        parts.append(q)
        # leading spar, battens, hem
        line = [V(s * lead(f).x, lead(f).y, lead(f).z) for f in [k / 8 for k in range(9)]]
        parts.append(tube(line, [0.027 - 0.0017 * k for k in range(9)], 8, "wood"))
        parts.append(ball(0.026, line[-1], (1, 1, 1), "metal_brass", 1))
        parts += [q_ for f in (0.25, 0.5, 0.75) for q_ in aim([lathe([(0.026, -0.022), (0.032, -0.014), (0.032, 0.014), (0.026, 0.022)], 9, "leather_dark")], V(s * lead(f).x, lead(f).y, lead(f).z), line[int(f * 8) + 1 if f < 1 else 8] - line[int(f * 8) - 1])]
        for f in (0.25, 0.50, 0.75):
            pts = [V(*wing(s)(f, v)) + V(0, 0, -0.016) for v in (0.0, 0.2, 0.42, 0.64, 0.84, 0.99)]
            parts.append(tube(pts, [0.0135, 0.013, 0.012, 0.011, 0.010, 0.008], 6, "wood"))
            e = pts[-1]
            q = ball(0.016, e + V(0, 0.010, 0), (1, 1, 1), "metal_brass", 1)
            parts.append(q)
    # keel, cross spar, king bolt
    parts.append(stick([nose + V(0, -0.045, 0.010), (0, -0.55, 0.905), (0, 0.0, 0.860), (0, 0.50, 0.770), (0, 0.86, 0.715)], 0.026, "wood", 8, 0.017, 0.0, 2, "plank"))
    parts.append(ball(0.040, nose + V(0, -0.045, 0.010), (1, 1.15, 0.9), "metal_brass", 2))
    cx = 0.60
    c = lead(cx)
    parts.append(stick([(-c.x, c.y, c.z - 0.010), (-0.5, c.y - 0.02, 0.842), (0, c.y - 0.03, 0.852), (0.5, c.y - 0.02, 0.842), (c.x, c.y, c.z - 0.010)], 0.0205, "wood", 7, 0.0205))
    parts.append(box((0.070, 0.062, 0.116), at=(0, c.y - 0.03, 0.880), material="leather_dark", bev=0.014, seg=1))
    # tail: a small fan of cloth
    def fan(u, v):
        a = (u - 0.5) * 1.75
        r = 0.02 + (0.46 - 0.05 * abs(2 * u - 1) - 0.055 * (1 - abs(math.sin(math.pi * 3 * u)))) * v
        return (math.sin(a) * r, 0.545 + math.cos(a) * r, 0.768 - 0.035 * v - 0.10 * v * (u - 0.5) ** 2 + 0.022 * abs(math.sin(math.pi * 3 * u)) * v)
    parts.append(cloth(12, 4, fan, "cloth_cream", 0.012, sway=lambda u, v: 0.65 * v ** 1.5, size=(0.5, 0.45), pattern=lambda i, j: "cloth_coral" if (4 <= i < 8) != (j == 3) else None))
    for u in (0.0, 1 / 3, 2 / 3, 1.0):
        parts.append(tube([V(*fan(u, v)) + V(0, 0, -0.012) for v in (0.02, 0.5, 0.97)], [0.011, 0.009, 0.007], 5, "wood"))
    # control frame down to the grip bar
    yk = -0.080
    for s in (-1, 1):
        parts.append(stick([(s * 0.030, yk, 0.855), (s * 0.235, yk * 0.5, 0.43), (s * 0.405, 0.0, 0.004)], 0.0205, "wood", 8, 0.0205, 0.0, s))
        parts += aim([lathe([(0.026, -0.030), (0.031, -0.022), (0.031, 0.022), (0.026, 0.030)], 9, "metal_brass")], (s * 0.392, 0.001, 0.028), V(s * 0.17, 0, -0.43))
        for a, b in (((s * 0.402, 0.0, 0.03), V(s * c.x * 0.985, c.y, c.z - 0.02)), ((s * 0.402, 0.0, 0.03), (0, 0.60, 0.755)), ((s * 0.402, 0.0, 0.03), V(0, nose.y + 0.03, 0.870))):
            parts.append(tube([a, b], 0.0055, 4, "rope"))
        parts.append(stick([(s * 0.085, 0, 0), (s * 0.315, 0, 0)], 0.0245, "leather_tan", 8, 0.0245))
        parts += aim([hoop(0.0245, 0, 0.016, 0.005, sides=9, material="metal_brass")], (s * 0.085, 0, 0), (1, 0, 0)) + aim([hoop(0.0245, 0, 0.016, 0.005, sides=9, material="metal_brass")], (s * 0.315, 0, 0), (1, 0, 0))
    parts.append(stick([(-0.440, 0, 0), (0, 0, 0), (0.440, 0, 0)], 0.0195, "wood_dark", 8, 0.0195))
    parts += [ball(0.026, (s * 0.445, 0, 0), (0.8, 1, 1), "metal_brass", 1) for s in (-1, 1)]
    for s in (-1, 1):  # streamers at the wing tips
        e = V(s * (lead(1).x + 0.01), lead(1).y + 0.15, lead(1).z - 0.02)

        def rib(u, v, s=s, e=e):
            return (e.x + 0.03 * s * v + 0.014 * (2 * u - 1), e.y + 0.42 * v, e.z - 0.06 * v + 0.022 * math.sin(v * 8 + s) + 0.012 * (2 * u - 1))
        parts.append(cloth(1, 7, rib, "cloth_mustard", 0.006, sway=lambda u, v: 0.25 + 0.75 * v))
    print("GLIDER grip (0,0,0) bar r 0.0195, hands x +-0.20 (leather grips x 0.085..0.315), keel over the bar z 0.86, wing tip", [round(v, 2) for v in lead(1)])
    finish("glider", G, parts, smooth=50, ao_dist=0.5, ground=False, person=False, views=[(-32, 24), (0, 5), (90, 5), (148, 38)])


def backpack_glider():
    """The wing folded away. Origin = middle of the pad that rests on the back; the bundle hangs behind it toward +Y."""
    parts = []
    yb = 0.135
    # the rolled cloth, fuller in the middle, coral outside with cream folds
    n = 18
    prof = ((-0.375, 0.052), (-0.350, 0.082), (-0.250, 0.108), (-0.165, 0.098), (-0.080, 0.118), (0.060, 0.124), (0.150, 0.103), (0.235, 0.112), (0.330, 0.088), (0.362, 0.062))
    rows = []
    for k, (z, r) in enumerate(prof):
        tight = 0.55 if k in (3, 6) else 1.0
        rows.append([(math.cos(a) * r * 1.10 * (1 + 0.075 * tight * (1 if i % 3 == 0 else -0.45)), yb + math.sin(a) * r * 0.92 * (1 + 0.075 * tight * (1 if i % 3 == 0 else -0.45)), z + 0.012 * math.sin(a * 3 + k)) for i, a in enumerate([TAU * i / n + 0.05 * k for i in range(n)])])
    q = loft(rows, "cloth_coral")
    _fix_normals(q)
    q["convex_edge"] = True
    paint(q, "cloth_cream", lambda c, i: i < n * 9 and (i % n) in (1, 2, 7, 8, 13, 14))
    parts.append(q)
    # folded spars stick out at both ends
    for k, (x, y, z0, z1) in enumerate(((0.030, 0.012, -0.455, 0.430), (-0.032, 0.020, -0.440, 0.455), (0.004, -0.030, -0.425, 0.405), (0.048, -0.022, -0.400, 0.380), (-0.050, -0.018, -0.410, 0.395))):
        parts.append(tube([(x * 0.9, yb + y, z0), (x, yb + y, z1)], 0.0150, 7, "wood"))
        parts.append(ball(0.0185, (x, yb + y, z1 + 0.004), (1, 1, 0.9), "metal_brass", 1))
        parts.append(ball(0.0165, (x * 0.9, yb + y, z0), (1, 1, 0.8), "metal_brass" if k < 2 else "wood_dark", 1))
    parts.append(tube([(-0.105, yb + 0.030, 0.418), (0.105, yb + 0.030, 0.418)], 0.0165, 8, "wood_dark"))  # the grip bar, packed on top
    parts += [tube([(s * 0.045, yb + 0.030, 0.418), (s * 0.098, yb + 0.030, 0.418)], 0.0205, 8, "leather_tan") for s in (-1, 1)]
    # belts with buckles
    for z, r in ((-0.165, 0.103), (0.150, 0.108)):
        b = lathe([(r - 0.004, z - 0.024), (r + 0.008, z - 0.020), (r + 0.008, z + 0.020), (r - 0.004, z + 0.024)], 18, "leather_dark")
        b.matrix_world = Matrix.Translation((0, yb, 0)) @ Matrix.Diagonal((1.10, 0.92, 1, 1))
        parts.append(b)
        parts.append(box((0.056, 0.014, 0.060), at=(0.028, yb + r * 0.92 + 0.008, z), rot=(0, 0, -0.16), material="metal_brass", bev=0.005, seg=1))
        parts.append(box((0.028, 0.018, 0.030), at=(0.028, yb + r * 0.92 + 0.009, z), rot=(0, 0, -0.16), material="leather_dark", bev=0, seg=1))

        def end(u, v, z=z, r=r):
            return (0.055 + 0.075 * v, yb + r * 0.92 + 0.012 - 0.040 * v * v + 0.004, z + 0.036 * (u - 0.5) - 0.020 * v)
        parts.append(cloth(1, 3, end, "leather_dark", 0.008))
    # loose corner of the wing
    def corner(u, v):
        a = 0.95 + 0.55 * u
        r = 0.118 + 0.018 * v
        return (math.cos(a) * r * 1.1, yb + math.sin(a) * r * 0.95 + 0.012 * v, 0.120 - 0.215 * v * (1 - 0.65 * abs(2 * u - 1)))
    parts.append(cloth(4, 4, corner, "cloth_mustard", 0.007, sway=lambda u, v: 0.5 * v))
    # leather pad against the back
    parts.append(box((0.216, 0.020, 0.420), at=(0, 0.036, -0.010), material="leather_dark", bev=0.007, seg=1))
    for k in range(3):
        def puff(co):
            f = max(0, 1 - (co.x / 0.098) ** 2) * max(0, 1 - ((co.z - (0.121 - 0.131 * k)) / 0.064) ** 2)
            return V(co.x, co.y - 0.016 * f if co.y < 0.02 else co.y, co.z)
        parts.append(deform(box((0.196, 0.030, 0.128), at=(0, 0.021, 0.121 - 0.131 * k), material="leather_tan", bev=0.012, seg=2), puff))
    for s in (-1, 1):  # stubs of the shoulder straps
        parts.append(rope([(s * 0.075, 0.030, 0.185), (s * 0.085, 0.020, 0.245), (s * 0.080, 0.055, 0.285), (s * 0.055, yb - 0.02, 0.300)], 0.0125, 6, "leather_dark", steps=2))
    finish("backpack_glider", G, parts, smooth=50, ao_dist=0.2, ground=False, person=False, views=[(148, 12), (180, 0), (90, 0), (-32, 20)])


REG = {"bench": bench, "table_round": table_round, "stool": stool, "crate": crate, "barrel": barrel, "basket_fruit": basket_fruit, "sack": sack, "bucket": bucket, "broom": broom,
       "picnic_set": picnic_set, "flower_pot_a": flower_pot_a, "flower_pot_b": flower_pot_b, "flower_pot_c": flower_pot_c, "cart": cart, "wheelbarrow": wheelbarrow, "haystack": haystack,
       "scarecrow": scarecrow, "mailbox": mailbox, "beehive": beehive, "signpost": signpost, "fence": fence, "fence_rail": fence_rail, "fence_post": rail_post, "fence_gate": fence_gate, "stone_wall": stone_wall, "log_seat": log_seat,
       "tent": tent, "cairn": cairn, "trail_stick": trail_stick, "bird_bath": bird_bath, "notice_board": notice_board, "lantern_post": lantern_post, "lantern_stone": lantern_stone, "campfire": campfire, "brazier": brazier,
       "rowboat": rowboat, "driftwood_a": driftwood_a, "driftwood_b": driftwood_b, "buoy": buoy,
       "sailboat": sailboat, "crab_pot": crab_pot, "net_rack": net_rack, "fishing_rod": fishing_rod,
       "swing": swing, "hammock": hammock, "laundry_line": laundry_line, "bunting": bunting, "wind_chime": wind_chime, "pinwheel": pinwheel, "pinwheel_big": pinwheel_big, "kite": kite,
       "bell_small": bell_small, "chest": chest, "telescope": telescope, "easel": easel, "handpan": handpan, "marimba": marimba, "glider": glider, "backpack_glider": backpack_glider}

if __name__ == "__main__":
    build(REG)
