"""Homes from the inside: the shell of every village house, the furniture all homes share, the spots the game asks for and
pictures taken from inside.

    from home_shell import *

    def home_wren():
        H = Home("home_wren", "a", curtain="cloth_plum")     # house type a, b, c or d: floor, walls, windows, beams, col_ boxes, spots
        k = H.k                                               # the fixed model, a Kit of arch_parts
        with k.at(M=H.wall("back", x=0.4)):                   # frame on a wall: x to the right seen from the room, z up from the floor, -Y into the room
            shelf(k, 1.2, 1.9)
        cup = H.part("cup", (1.0, 0.3, H.F + 0.62))           # a moving child, modelled in place, with its pivot
        H.spot("cup", (1.0, 0.3, H.F + 0.62), facing=(0, -1))
        H.solid((1.2, 0.3, 1.9), (0.4, 2.1, 0))               # col_ box: size, middle of its underside, heights from the floor
        H.done(views=[("fire", eye, target, lens)])

One home is one model with the origin and the axes of its house (door toward -Y). Heights in frames and in solid() count
from the floor, everything else is in the axes of the house, where the floor lies at H.F.
"""
import math
import os
import random
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
import numpy as np
from mathutils import Matrix, Vector

import swlib as sw
from arch_parts import *
from arch_parts import noise

GROUP = "Buildings"
SPOTS = os.path.join(sw.ROOT, "Assets", "UI", "Resources", "Stillwind", "homes.txt")
SHOTS = os.path.abspath(os.path.join(sw.ROOT, "..", "shots"))
if not os.path.isdir(SHOTS):
    SHOTS = os.path.join(sw.PREVIEWS, "Homes")
NICHE = 0.15

_export = sw.export


def _export_nested(name, group, objs, rigged=False):
    """Blender's exporter, baking the axes, counts the turn of the axes twice for a part that hangs on another part (kettle_lid on kettle,
    mobile_1 on mobile): it writes G K' G' K X G' instead of G X G' (K the parent's place, ' the inverse). Handing it X = K' G K L brings L out right."""
    turn = Matrix.Rotation(-math.pi / 2, 4, "X")
    keep = [(o, o.matrix_local.copy()) for o in objs if not rigged and o.parent and o.parent.parent]
    for o, own in keep:
        assert o.parent.parent.parent is None, f"{o.name} hangs too deep, one part on another part is the limit"
        base = o.parent.matrix_local.copy()
        o.matrix_local = base.inverted() @ turn @ base @ own
    bpy.context.view_layer.update()
    path = _export(name, group, objs, rigged)
    for o, own in keep:
        o.matrix_local = own
    bpy.context.view_layer.update()
    return path


sw.export = _export_nested

# What the outside of each house says (buildings.py): F floor, T ceiling, room inside the walls, door opening, windows of the
# ground floor as (x, y on the outer wall, sill, width, height, panes, arch) and the wobble that shifts them a little.
HOUSES = {
    "a": dict(F=0.34, T=2.70, room=(-2.82, 2.82, -2.30, 2.30), door=(-1.85, -0.90, -2.60, 0.16), wobble=(0.14, 0.32, 2, 0.8, 2.6, -1.845, -2.53, 0.5),
              windows=[("front", 1.35, -2.6, 1.28, 1.3, 1.02, (3, 2), 0.09), ("left", -3.1, 0.0, 1.2, 0.95, 1.06, (2, 2), 0.07),
                       ("back", -1.85, 2.6, 1.2, 0.85, 1.0, (2, 2), 0.07), ("back", 1.75, 2.6, 1.2, 0.85, 1.0, (2, 2), 0.07)]),
    "b": dict(F=0.36, T=2.90, room=(0.08, 3.52, -0.90, 3.12), door=(0.50, 1.45, -1.20, 0.16), wobble=(0.13, 0.30, 4, 0.9, 2.8, 0.505, -1.13, 0.5),
              windows=[("front", 2.75, -1.2, 1.25, 1.0, 1.0, (2, 2), 0.07), ("right", 3.8, 1.1, 1.3, 0.95, 1.1, (2, 2), 0.07), ("back", 2.5, 3.4, 1.3, 0.9, 1.0, (2, 2), 0.07)]),
    "c": dict(F=0.34, T=2.88, room=(-1.85, 1.85, -1.85, 1.85), door=(-0.475, 0.475, -2.15, 0.18), wobble=(0.15, 0.30, 6, 0.9, 2.8, -0.47, -2.10, 0.5),
              windows=[("front", -1.31, -2.15, 1.32, 0.46, 0.78, (1, 2), 0.1), ("front", 1.31, -2.15, 1.32, 0.46, 0.78, (1, 2), 0.1), ("left", -2.15, 0.0, 1.3, 0.86, 0.95, (2, 2), 0.1),
                       ("back", 0.80, 2.15, 1.3, 0.86, 0.95, (2, 2), 0.1), ("right", 2.15, 0.0, 1.3, 0.86, 0.95, (2, 2), 0.1)]),
    "d": dict(F=0.30, T=2.50, r=1.94, door=(-0.475, 0.475, -2.149, 0.20), wobble=(0.12, 0.35, 8, 0.9, 2.6, 0.0, -2.089, 0.0),
              windows=[("round", *(2.2 * math.cos(a), 2.2 * math.sin(a)), 1.12, 0.72, 0.78, (2, 2), 0.16) for a in (-math.pi / 2 - 1.12, math.pi / 2 + 0.35, -math.pi / 2 + 1.12)]),
}


# ------------------------------------------------------------------ spots
_spots = {}


def yaw_of(dx, dy):
    """Unity's yaw in degrees of a direction given in Blender's axes. (0, -1) looks out of the door and gives 0."""
    y = round(math.degrees(math.atan2(-dx, -dy)), 1) + 0.0
    return 180.0 if y == -180.0 else y


def spot(model, name, at, yaw=0.0, *more, facing=None):
    """Remember a point for the game. at: Blender coordinates, written as Unity's (-x, z, -y). facing: (dx, dy) in Blender's axes instead of yaw."""
    if facing is not None:
        yaw = yaw_of(*facing[:2])
    n = lambda v: f"{v + 0.0:.3f}".rstrip("0").rstrip(".").replace("-0.000", "0") if isinstance(v, (int, float)) else str(v)
    x, y, z = at
    _spots.setdefault(model, []).append(" ".join([model, name, *(n(round(v, 4) + 0.0) for v in (-x, z, -y)), n(round(yaw, 1) + 0.0), *(n(v) for v in more)]))


def save_spots(model):
    """Replace the lines of this model in homes.txt and leave all others as they are."""
    os.makedirs(os.path.dirname(SPOTS), exist_ok=True)
    old = open(SPOTS).read().splitlines() if os.path.exists(SPOTS) else []
    keep = [s for s in old if s.strip() and s.split()[0] != model]
    with open(SPOTS + ".new", "w") as f:
        f.write("\n".join(keep + _spots.get(model, [])) + "\n")
    os.replace(SPOTS + ".new", SPOTS)
    print(f"SPOTS {model}: {len(_spots.get(model, []))}")


# ------------------------------------------------------------------ helpers
def fill(vals, step, inside=()):
    """Cuts through all of vals, no further apart than step. inside: (a, b, n) spans that need at least n parts."""
    out, vals = [], sorted(vals)
    for a, b in zip(vals, vals[1:]):
        if b - a < 1e-4:
            continue
        n = max(1, math.ceil((b - a) / step - 0.2))
        for lo, hi, m in inside:
            if lo - 1e-4 <= a and b <= hi + 1e-4:
                n = max(n, m)
        out += [lerp(a, b, i / n) for i in range(n)]
    return out + [vals[-1]]


def patch(k, mat, verts, faces, **kw):
    """Kit.poly with only the corners that the faces use."""
    used = sorted({i for f in faces for i in f})
    index = {v: i for i, v in enumerate(used)}
    if faces:
        k.poly(mat, [verts[i] for i in used], [[index[i] for i in f] for f in faces], **kw)


class Wall:
    """One inner wall. P(u, z, d): u metres to the right seen from the room, z above the floor, d out of the wall."""

    def __init__(self, name, P, L, way):
        self.name, self.P, self.L, self.way, self.holes = name, P, L, way, []

    def frame(self, u, z=0.0, d=0.0):
        x = self.way(u)
        M = Matrix((x, Z.cross(x), Z)).transposed().to_4x4()
        M.translation = self.P(u, z, d)
        return M


class Hole:
    """Opening in a wall skin: z1 is the height of its upper corners, the middle rises by arch."""

    def __init__(self, u0, u1, z0, z1, arch, n):
        self.u0, self.u1, self.z0, self.z1, self.arch, self.n = u0, u1, z0, z1, arch, n

    def top(self, u):
        return self.z1 + self.arch * (1 - (2 * (u - (self.u0 + self.u1) / 2) / (self.u1 - self.u0)) ** 2)


# ------------------------------------------------------------------ the shell
class Home:
    def __init__(self, name, house, floor="plank", wall="plaster", timber="wood_dark", frame="wood", bar=None, ceiling="plaster", curtain="cloth_cream", tie=None, rod=None, dado=None,
                 rail="wood", joists=5, girder=True, posts=True, curtains="tied", skirting=True, boards=0.44, peak=3.55, thatch="straw"):
        """house: a, b, c or d. dado: (slot, height) paints the lower part of the walls and puts a rail on top. curtains: 'tied', 'short', None, or a dict
        {number of the window: style}. joists: beams under the ceiling, girder: one thick beam along the room below them."""
        s = HOUSES[house]
        self.name, self.house, self.s, self.F, self.T = name, house, s, s["F"], s["T"]
        self.k, self.kids, self.lamps, self.glows, self.windows, self.walls, self.outer = Kit(), {}, [], [], [], {}, {}
        self.col = {c: Kit() for c in ("col_floor", "col_walls", "col_ceiling", "col_things")}
        self.timber, self.wood, self.beams = timber, frame, []
        _spots.pop(name, None)
        self.round = "r" in s
        self._walls()
        self._openings()
        (self._round_floor if self.round else self._floor)(floor, boards)
        self.k.tally("floor")
        for w in self.walls.values():
            self._skin(w, wall, dado, rail)
            if skirting:
                self._skirting(w)
        self.k.tally("walls")
        for i, (w, f, spec) in enumerate(self.windows):
            style = curtains.get(i + 1) if isinstance(curtains, dict) else curtains
            self._window(w, f, spec, wall, frame, bar or frame, curtain, tie or curtain, rod or timber, style)
        self.k.tally("windows")
        self._door(frame if self.round else timber)
        if self.round:
            self._cone(peak, thatch, timber, posts)
        else:
            self._ceiling(ceiling, timber, joists, girder, posts)
        self._solids()
        self.k.tally("beams")

    # -------------------------------------------------------------- places
    def wall(self, name="round", x=None, y=None, z=0.0, d=0.0, u=None, a=None):
        """Frame on a wall ('front' has the door, 'left' is -X, 'back' +Y, 'right' +X): x or y is the place in the axes of the house. On the round wall a is
        the angle. Inside the frame x runs to the right as seen from the room, z up from the floor + z, -Y into the room."""
        w = self.walls["round" if self.round else name]
        if u is None:
            if a is not None:
                u = w.r * ((w.a0 - a) % TAU)
            else:
                o = w.P(0, 0)
                u = (Vector((o.x if x is None else x, o.y if y is None else y, 0)) - Vector((o.x, o.y, 0))).dot(w.way(0))
        return w.frame(u, z, d)

    def floor(self, x, y, turn=0.0, z=0.0):
        """Frame that stands on the floor. turn in radians, counter-clockwise from above."""
        return Matrix.Translation((x, y, self.F + z)) @ Matrix.Rotation(turn, 4, "Z")

    def hook(self, i, x=None, y=None):
        """Point on the underside of joist i (counted from 0) at x or y, to hang something from."""
        a, m, b = self.beams[i]
        q = 0 if abs(b.x - a.x) > abs(b.y - a.y) else 1
        v = x if q == 0 else y
        a, b = (a, m) if v < m[q] else (m, b)
        return a.lerp(b, (v - a[q]) / (b[q] - a[q])) - Z * 0.112

    def part(self, name, pivot, parent=None):
        """A child that moves: returns its Kit. Model it in place, in the axes of the house."""
        kit = Kit()
        self.kids[name] = (kit, Vector(pivot), parent)
        return kit

    def spot(self, name, at, yaw=0.0, *more, facing=None):
        spot(self.name, name, at, yaw, *more, facing=facing)

    def lamp(self, at, watts=30.0):
        """Tell the game (and the pictures) where a lamp glows."""
        self.lamps.append(Vector(at))
        self.spot(f"lamp_{len(self.lamps)}", at)
        self.glows.append((Vector(at), (1.0, 0.72, 0.42), watts))

    def solid(self, size, at, turn=0.0, M=None, tilt=(0, 0)):
        """Box nobody walks through. at: middle of its underside, height from the floor. M: a frame (wall, floor) in which at and turn count."""
        kit = self.col["col_things"]
        base = M if M is not None else Matrix.Translation((0, 0, self.F))
        with kit.at(M=base):
            col_box(kit, size, (at[0], at[1], at[2] + size[2] / 2), (*tilt, turn))

    # -------------------------------------------------------------- walls
    def _walls(self):
        F, s = self.F, self.s
        if self.round:
            r, half = s["r"], math.asin(0.64 / s["r"])                 # its ends hide in the door posts
            a0 = -math.pi / 2 - half
            P = lambda u, z, d=0.0: pol(r - d, a0 - u / r, F + z)
            way = lambda u: Vector((math.sin(a0 - u / r), -math.cos(a0 - u / r), 0))
            w = self.walls["round"] = Wall("round", P, r * (TAU - 2 * half), way)
            w.r, w.a0, w.half = r, a0, half
            return
        x0, x1, y0, y1 = s["room"]
        for name, a, b in (("back", (x0, y1), (x1, y1)), ("right", (x1, y1), (x1, y0)), ("front", (x1, y0), (x0, y0)), ("left", (x0, y0), (x0, y1))):
            a, b = Vector((*a, F)), Vector((*b, F))
            t = (b - a).normalized()
            n = t.cross(Z)
            self.walls[name] = Wall(name, lambda u, z, d=0.0, a=a, t=t, n=n: a + t * u + Z * z + n * d, (b - a).length, lambda u, t=t: t)

    def _openings(self):
        """Where the windows really are, wobble of the house included, and the hole for the door."""
        s = self.s
        amount, freq, seed, k0, k1, hx, hy, dx = s["wobble"]
        off = Vector((seed * 13.7 + 3.1, seed * 5.1, seed * 9.3))
        noise.seed_set(abs(sw.hash_name("house_" + self.house)) % 9973)                              # the noise that bent the house when it was built
        for i, (wall, x, y, sill, w, h, panes, arch) in enumerate(s["windows"]):
            c = Vector((x, y, sill + h / 2))
            keep = smooth(k0, k1, math.hypot(c.x - hx - dx, c.y - hy, (c.z - 1.3) * 0.7))
            c += noise.noise_vector(c * freq + off) * amount * keep
            W = self.walls[wall]
            u = W.r * ((W.a0 - math.atan2(c.y, c.x)) % TAU) if self.round else (c - W.P(0, 0)).dot(W.way(0))
            z = c.z - h / 2 - self.F
            deep = 0.10 if self.round else NICHE
            f = W.frame(u, z, -deep)
            q = w / 2 + 0.12
            W.holes.append(Hole(u - q, u + q, z - 0.02, z + h - arch + 0.07, arch, 4 if w > 0.6 else 3))
            self.windows.append((W, f, (w, h, panes, arch, u, z, deep)))
            self.outer[W.name, round(u, 4)] = (f.inverted() @ c).y                                    # from the pane to the outside of the wall
            self.spot(f"window_{i + 1}", f @ Vector((0, -0.02, h / 2)), 0, round(w, 3), round(h, 3), facing=(f.to_3x3() @ FRONT))
        noise.seed_set(abs(sw.hash_name(self.name)) % 9973)
        a, b, y, arch = s["door"]
        self.door = ((a + b) / 2, y)
        if self.round:
            self.spot("door", (0, y, self.F), 0, 0.95, 2.0, facing=(0, 1))
            self.spot("room", (0, 0, self.F), 0, s["r"], s["r"], self.T - self.F)
        else:
            W, x1 = self.walls["front"], s["room"][1]
            W.holes.insert(0, Hole(x1 - b - 0.09, x1 - a + 0.15, -1.0, 1.98, 0.10, 4))                    # its edge hides inside the posts and the lintel
            self.spot("door", ((a + b) / 2, y, self.F), 0, 0.95, 2.0, facing=(0, 1))
            x0, x1, y0, y1 = s["room"]
            self.spot("room", ((x0 + x1) / 2, (y0 + y1) / 2, self.F), 0, (x1 - x0) / 2, (y1 - y0) / 2, self.T - self.F)

    def _skin(self, W, mat, dado, rail):
        """Plaster with real holes for the windows and the door. The rows above an arch bend round it."""
        top = self.T - self.F + 0.03
        us = fill({0.0, W.L} | ({0.075, W.L - 0.075} if self.round else set()) | {v for h in W.holes for v in (h.u0, h.u1)}, 0.42 if self.round else 0.66, [(h.u0, h.u1, h.n) for h in W.holes])
        # in a crooked house no two windows sit at the same height: rows closer than 10 cm become one row that bends to each window,
        # otherwise slivers of plaster with a shade of their own would run round the room
        row, group = {}, []
        for v in sorted([v for h in W.holes for v in (h.z0, h.z1) if v > 0] + ([dado[1]] if dado else [])):
            group = group + [v] if group and v - group[0] < 0.10 else [v]
            for q in group:
                row[q] = dado[1] if dado and dado[1] in group else sum(group) / len(group)
        span = [(h, row.get(h.z0, h.z0), row[h.z1]) for h in W.holes]
        zs = fill({-0.03, top} | set(row.values()), 0.7)
        nu, off = len(us), sum(map(ord, W.name)) * 0.37
        vs = []
        for z in zs:
            for u in us:
                zz = z
                for h, lo, hi in span:
                    if h.u0 - 1e-4 <= u <= h.u1 + 1e-4 and z >= hi - 1e-4:
                        zz = h.top(u) + (z - hi) * (top - h.top(u)) / (top - hi)
                    elif h.u0 - 1e-4 <= u <= h.u1 + 1e-4 and abs(z - lo) < 1e-4:
                        zz = h.z0
                e = min([1.0, u / 0.4, (W.L - u) / 0.4, z / 0.3, (top - z) / 0.3] + [max(h.u0 - u, u - h.u1, h.z0 - zz, zz - h.top(clamp(u, h.u0, h.u1))) / 0.3 for h in W.holes])
                vs.append(W.P(u, zz, -0.022 * clamp(e) * clamp(0.5 + noise.noise(Vector((u * 0.9 + off, z * 0.9, off))))))
        low, high = [], []
        for j in range(len(zs) - 1):
            for i in range(nu - 1):
                u, z = (us[i] + us[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2
                if any(h.u0 < u < h.u1 and lo < z < hi for h, lo, hi in span):
                    continue
                a = j * nu + i
                (low if dado and z < dado[1] else high).append((a, a + 1, a + nu + 1, a + nu))
        patch(self.k, mat, vs, high, grain=X, rnd=0.5)
        if dado:
            patch(self.k, dado[0], vs, low, grain=Z, rnd=0.5)
            for a, b in self._gaps(W, dado[1]):
                self._strip(W, rail, a, b, dado[1] + 0.02, 0.06, 0.035)

    def _gaps(self, W, z):
        """Parts of a wall at height z that no opening interrupts."""
        spans = [(0.0, W.L)]
        for h in W.holes:
            if h.z0 - 0.06 < z < h.z1 + 0.03:
                g = 0.08 if h.z0 < 0 else 0.0
                spans = [q for a, b in spans for q in ((a, min(b, h.u0 - g)), (max(a, h.u1 + g), b)) if q[1] - q[0] > 0.05]
        return spans

    def _strip(self, W, mat, a, b, z, w, d, c=0.014):
        n = max(1, round((b - a) / (0.45 if self.round else 2.4)))
        pts = [W.P(lerp(a, b, i / n), z, -0.004) for i in range(n + 1)]
        nrm = [W.frame(lerp(a, b, i / n)).to_3x3() @ FRONT for i in range(n + 1)]
        x = w / 2
        self.k.sweep(mat, pts, [(x, 0), (x, d - c), (x - c, d), (-x + c, d), (-x, d - c), (-x, 0)], nrm, None, True, open_back=True)

    def _skirting(self, W):
        for a, b in self._gaps(W, 0.07):
            self._strip(W, self.timber, a, b, 0.065, 0.13, 0.03)

    # -------------------------------------------------------------- windows and door
    def _lining(self, mat, w, h, arch, n, out):
        """The way through the wall, from the pane to the outer window. The outer walls show nobody their back: without it one would see the
        slats of the outer frame hang in the air. It ends behind the outer glass, so that nothing of it shows from the village."""
        k, state = self.k, random.getstate()                                                         # what is built after it must not move
        q, a, b, low = w / 2 - 0.006, -0.03, out + 0.035, 0.004
        top = [(lerp(-q, q, i / n), h - arch * (2 * lerp(-q, q, i / n) / w) ** 2 - 0.010) for i in range(n + 1)]
        for grain, line in ((Z, [(-q, low), top[0]]), (X, top), (Z, [top[-1], (q, low)]), (X, [(q, low), (-q, low)])):
            vs = [Vector((x, y, z)) for x, z in line for y in (a, b)]
            fs = []
            for i in range(len(line) - 1):
                c = [2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2]
                turn = (vs[c[1]] - vs[c[0]]).cross(vs[c[2]] - vs[c[1]]).dot(Vector((0, (a + b) / 2, h / 2)) - sum((vs[j] for j in c), Vector()) / 4)
                fs.append(c if turn > 0 else c[::-1])                                                # they face the middle of the window
            k.poly(mat, vs, fs, grain, 0.5)
        random.setstate(state)

    def _window(self, W, f, spec, wall, frame, bar, curtain, tie, rod, style):
        """Niche, frame, panes, sill and curtains. f: frame on the deep plane, middle of the pane's lower edge."""
        k, (w, h, panes, arch, u, z, deep) = self.k, spec
        hole = next(q for q in W.holes if q.u0 < u < q.u1 and q.z0 < z + h / 2 < q.z1)
        n, q = hole.n, w / 2 + 0.05
        curve = lambda x: h - arch * (2 * x / w) ** 2
        us = [lerp(hole.u0, hole.u1, i / n) for i in range(n + 1)]
        xs = [lerp(-q, q, i / n) for i in range(n + 1)]
        room = [W.P(hole.u0, hole.z0, 0.004)] + [W.P(v, hole.top(v), 0.004) for v in us] + [W.P(hole.u1, hole.z0, 0.004)]
        back = [f @ Vector((-q, 0, -0.01))] + [f @ Vector((x, 0, curve(clamp(x, -w / 2, w / 2)) + 0.045)) for x in xs] + [f @ Vector((q, 0, -0.01))]
        m = len(room)
        k.poly(wall, room + back, [(i, m + i, m + i + 1, i + 1) for i in range(m - 1)], X, 0.5)
        wide = w / 2 + (0.34 if style == "tied" else 0.27)
        room_l = u if self.round else u - 0.24                                                      # corner posts and the door leave less room for cloth
        room_r = (W.L - u) if self.round else W.L - u - 0.24
        for q in W.holes:
            if q.z0 < 0:
                room_l, room_r = (min(room_l, u - q.u1 - 0.18), room_r) if q.u1 < u else (room_l, min(room_r, q.u0 - u - 0.18))
        wide = max(min(wide, room_l, room_r), w / 2 + 0.05)
        near = max(-(f.inverted() @ W.P(u - wide, z)).y - deep, 0.0) if self.round else 0.0          # a round wall comes closer beside its window
        with k.at(M=f):
            k.grid("window_sky", lambda u, v: (lerp(-w / 2, w / 2, u), -0.02, curve(lerp(-w / 2, w / 2, u)) * v), n, 1, Z, rnd=0.5)
            self._lining(frame, w, h, arch, n, self.outer[W.name, round(u, 4)])
            for s in (-1, 1):
                k.wplate(frame, *sorted((s * (w / 2 - 0.012), s * (w / 2 + 0.07))), -0.02, h - arch + 0.03, 0.055, 0.014, sides=False, jit=0.003)
            pts = [Vector((x, 0, curve(x) + 0.028)) for x in np.linspace(-w / 2 - 0.05, w / 2 + 0.05, n + 1)]
            k.sweep(frame, pts, [(0.045, 0), (0.045, 0.045), (0.03, 0.058), (-0.03, 0.058), (-0.045, 0.045), (-0.045, 0)], FRONT, caps=False, open_back=True)
            for i in range(1, panes[0]):
                x = -w / 2 + w * i / panes[0]
                k.wplate(bar, x - 0.019, x + 0.019, 0, curve(x), 0.048, 0.010, sides=False)
            for j in range(1, panes[1]):
                zz = (h - arch) * j / panes[1]
                k.wplate(bar, -w / 2, w / 2, zz - 0.018, zz + 0.018, 0.044, 0.010, sides=False)
            out = deep + 0.10 + near * 0.6
            k.box(frame, (w + 0.40, out, 0.05), (rr(-0.01, 0.01), -out / 2 + 0.01, -0.033), (0, 0, rr(-0.008, 0.008)), 0.014, ("+y",), jit=0.003)
            if style:
                y, top = -deep - near - (0.075 if not self.round else 0.05), h + 0.17
                k.tube(rod, [(-wide - 0.06, y, top + rr(-0.012, 0.012)), (wide + 0.06, y, top + rr(-0.012, 0.012))], 0.014, 5, caps=False)
                for s in (-1, 1):
                    k.ball(rod, 0.030, (s * (wide + 0.07), y, top), sides=4, rings=2)
                    curtain_half(k, s, wide, top, w, h, y, curtain, tie, style)

    def _door(self, mat):
        """Posts and a curved lintel round the opening, and the threshold down to the step outside."""
        k, (a, b, y, arch) = self.k, self.s["door"]
        F, h, arch = self.F, 2.05, min(arch, 0.16)          # the curve is wide and flat enough for the corner of the open leaf (98 degrees, 1.95 m high at the hinge)
        if self.round:
            x0, x1, y0 = -0.59, 0.53, -1.80                    # more room on the side of the hinge
            depth = 0.30
            g = self.walls["round"].half + 0.04
            low = lambda u: h + 0.05 - arch * ((2 * u - 1) * 0.88) ** 2
            k.grid("plaster", lambda u, v: pol(self.s["r"], -math.pi / 2 + lerp(g, -g, u), F + lerp(low(u), self.T - F + 0.03, v)), 6, 1, X, rnd=0.5)
        else:
            x0, x1, y0 = a - 0.11, b + 0.04, self.s["room"][2]
            depth = 0.095
        yc = y0 + 0.045 - depth / 2
        m, half = (x0 + x1) / 2, (x1 - x0) / 2
        drop = lambda x: arch * ((x - m) / (half + 0.22)) ** 2
        tall = h + 0.03 - drop(x0)
        for s, x in ((-1, x0), (1, x1)):
            k.box(mat, (0.135, depth, tall), (x + s * 0.0675, yc + rr(-0.004, 0.004), F + tall / 2), (0, rr(-0.006, 0.006), 0), 0.018, ("-z",), jit=0.004, grain=Z)
        pts = [Vector((x, yc, F + h + 0.065 - drop(x))) for x in np.linspace(x0 - 0.17, x1 + 0.17, 8)]
        k.sweep(mat, pts, rect(depth + 0.03, 0.15, 0.02), Z)
        yb = y - 0.045
        k.box(self.timber, (x1 - x0 + 0.02, y0 + 0.02 - yb, 0.09), (m, (y0 + 0.02 + yb) / 2, F - 0.0445), bev=0.012, skip=("-z",), jit=0.0)

    # -------------------------------------------------------------- floor and ceiling
    def _boards(self, mat, x0, x1, ya, yb):
        """One row of floor boards along Y from ya to yb, cut once or not at all, with a soft edge on both sides."""
        cuts = [ya, yb] if yb - ya < 2.2 or random.random() < 0.25 else [ya, lerp(ya, yb, rr(0.25, 0.75)), yb]
        for a, b in zip(cuts, cuts[1:]):
            a, b, F = a + 0.003, b - 0.003, self.F
            n = max(1, round((b - a) / 1.0))
            sect = [(x0 + 0.004, -0.007), (x0 + 0.017, 0.0), (x1 - 0.017, 0.0), (x1 - 0.004, -0.007)]
            vs = [(x, lerp(a, b, i / n), F + z) for i in range(n + 1) for x, z in sect]
            self.k.poly(mat, vs, [(4 * i + j, 4 * i + j + 1, 4 * i + j + 5, 4 * i + j + 4) for i in range(n) for j in range(3)], Y, edge=[0.75, 0, 0.75] * n)

    def _floor(self, mat, wide):
        x0, x1, y0, y1 = self.s["room"]
        n = max(4, round((x1 - x0) / wide))
        xs = [x0 - 0.03] + [lerp(x0, x1, (i + rr(-0.16, 0.16)) / n) for i in range(1, n)] + [x1 + 0.03]
        for a, b in zip(xs, xs[1:]):
            self._boards(mat, a, b, y0 - 0.03, y1 + 0.03)
        self.k.poly("wood_dark" if self.timber == "wood_dark" else self.timber, [(x0, y0, self.F - 0.012), (x1, y0, self.F - 0.012), (x1, y1, self.F - 0.012), (x0, y1, self.F - 0.012)], [(0, 1, 2, 3)], X)

    def _round_floor(self, mat, wide):
        r, F = self.s["r"] + 0.04, self.F
        n = max(5, round(2 * r / wide))
        xs = [-r + 0.02] + [lerp(-r, r, (i + rr(-0.14, 0.14)) / n) for i in range(1, n)] + [r - 0.02]
        for a, b in zip(xs, xs[1:]):
            ends = [math.sqrt(max(r * r - x * x, 0.0)) for x in (a, (a + b) / 2, b)]
            m = max(1, round(sum(ends) * 2 / 3 / 0.7))
            cols = list(zip((a + 0.004, a + 0.017, b - 0.017, b - 0.004), (-0.007, 0, 0, -0.007)))
            at = lambda x, v: lerp(-1, 1, v) * math.sqrt(max(r * r - x * x, 0.0))
            vs = [(x, at(x, i / m), F + z) for i in range(m + 1) for x, z in cols]
            self.k.poly(mat, vs, [(4 * i + j, 4 * i + j + 1, 4 * i + j + 5, 4 * i + j + 4) for i in range(m) for j in range(3)], Y, edge=[0.75, 0, 0.75] * m)
        self.k.poly("wood_dark", [pol(r, TAU * i / 20, F - 0.012) for i in range(20)], [tuple(range(20))], X)

    def _ceiling(self, mat, timber, joists, girder, posts):
        k, T, (x0, x1, y0, y1) = self.k, self.T, self.s["room"]
        along = x1 - x0 >= y1 - y0                                       # the joists span the short way
        if mat == "plaster":
            nx, ny = max(2, round((x1 - x0) / 0.9)), max(2, round((y1 - y0) / 0.9))
            k.grid(mat, lambda u, v: (lerp(x0 - 0.02, x1 + 0.02, u), lerp(y0 - 0.02, y1 + 0.02, v), T), nx, ny, flip=True, rnd=0.5)
        else:
            a0, a1, b0, b1 = (y0, y1, x0, x1) if along else (x0, x1, y0, y1)
            n = max(5, round((a1 - a0) / 0.42))
            for i in range(n):
                p, q = lerp(a0 - 0.02, a1 + 0.02, i / n), lerp(a0 - 0.02, a1 + 0.02, (i + 1) / n)
                f = (lambda u, v: (lerp(b0 - 0.02, b1 + 0.02, u), lerp(p, q, v), T)) if along else (lambda u, v: (lerp(p, q, u), lerp(b0 - 0.02, b1 + 0.02, v), T))
                k.grid(mat, f, *((4, 1) if along else (1, 4)), grain=X if along else Y, flip=True)
        sect = [(-0.055, 0.02), (-0.055, -0.095), (-0.038, -0.112), (0.038, -0.112), (0.055, -0.095), (0.055, 0.02)]
        for i in range(joists):
            v = lerp(x0, x1, (i + 0.5) / joists) if along else lerp(y0, y1, (i + 0.5) / joists)
            v += rr(-0.03, 0.03)
            a, b = ((v, y0 - 0.02, T), (v + rr(-0.04, 0.04), y1 + 0.02, T)) if along else ((x0 - 0.02, v, T), (x1 + 0.02, v + rr(-0.04, 0.04), T))
            a, b = Vector(a), Vector(b)
            line = [a, a.lerp(b, 0.5) - Z * rr(0.006, 0.022), b]
            self.beams.append(line)
            k.sweep(timber, line, sect, Z, open_back=True, caps=False)
        if girder:
            c = (y0 + y1) / 2 + 0.05 if along else (x0 + x1) / 2 - 0.05
            a, b = ((x0 - 0.02, c, T), (x1 + 0.02, c - 0.05, T)) if along else ((c, y0 - 0.02, T), (c + 0.05, y1 + 0.02, T))
            a, b = Vector(a), Vector(b)
            big = [(-0.095, 0.0), (-0.095, -0.205), (-0.068, -0.235), (0.068, -0.235), (0.095, -0.205), (0.095, 0.0)]
            k.sweep(timber, [a.lerp(b, i / 4) - Z * 0.035 * math.sin(math.pi * i / 4) for i in range(5)], big, Z, open_back=True, caps=False)
            for p, s in ((a, 1), (b, -1)):                               # a carved block carries each end
                d = (b - a).normalized() * s
                with k.at(p + d * 0.02 - Z * 0.235, (0, 0, math.atan2(d.y, d.x))):
                    k.hexa(timber, [(0, -0.075, -0.13), (0.07, -0.075, -0.13), (0, 0.075, -0.13), (0.07, 0.075, -0.13), (0, -0.075, 0), (0.24, -0.075, 0), (0, 0.075, 0), (0.24, 0.075, 0)], 0.018, ("-x", "+z"), Z)
        if posts:
            for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1)):
                sx, sy = (1 if x == x0 else -1), (1 if y == y0 else -1)
                hide = ("-z", "+z", "-x" if sx > 0 else "+x", "-y" if sy > 0 else "+y")
                k.box(timber, (0.15, 0.15, T - self.F + 0.02), (x + sx * 0.065, y + sy * 0.065, (T + self.F) / 2), bev=0.02, skip=hide, jit=0.01, grain=Z)

    def _cone(self, peak, thatch, timber, posts):
        """The round house is open up to its thatch: rafters rise from a ring beam to a boss under the tip."""
        k, r, T = self.k, self.s["r"], self.T
        r1 = 0.26
        n = 24
        k.grid(thatch, lambda u, v: pol(lerp(r + 0.06, 0.05, v), -u * TAU, lerp(T - 0.02, peak + 0.10, v)) , n, 4, grain=Z, flip=False, rnd=0.5)
        for v in (0.34, 0.66):                                           # battens
            k.sweep("wood", [pol(lerp(r, r1, v) - 0.02, TAU * i / 16, lerp(T, peak, v) - 0.03) for i in range(16)], [(-0.025, 0.018), (-0.025, -0.018), (0.025, -0.018), (0.025, 0.018)], Z, closed=True, open_back=True, chamfers=False)
        sect = [(-0.05, 0.03), (-0.05, -0.085), (-0.034, -0.10), (0.034, -0.10), (0.05, -0.085), (0.05, 0.03)]
        for i in range(8):
            a = TAU * (i + 0.5) / 8 + rr(-0.03, 0.03)
            p, q = pol(r + 0.02, a, T - 0.05), pol(r1 - 0.06, a, peak - 0.02)
            k.sweep(timber, [p, p.lerp(q, 0.5) - Z * rr(0.0, 0.03), q], sect, Z, open_back=True, caps=False)
        k.lathe(timber, [(0.0, peak - 0.24), (0.07, peak - 0.21), (0.05, peak - 0.15), (r1 - 0.06, peak - 0.10), (r1, peak - 0.02), (r1 - 0.02, peak + 0.06)], 9, edge=[0.3, 0.3, 0.5, 0.8, 0])
        m = 24
        ring = [pol(r + 0.02, TAU * i / m, T - 0.04) for i in range(m)]
        k.sweep(timber, ring, [(0.0, 0.08), (-0.075, 0.08), (-0.095, 0.06), (-0.095, -0.06), (-0.075, -0.08), (0.0, -0.08)], Z, closed=True, open_back=True)
        if posts:
            for a in (0.56, 1.67, 2.3, 2.95, 4.05, 4.62, 5.72) if posts is True else posts:
                c = a - math.pi / 2
                with k.at(pol(r, c, self.F), (0, 0, c - math.pi / 2)):   # -Y looks into the room
                    k.box(timber, (0.15, 0.12, T - self.F - 0.1), (0, -0.01, (T - self.F - 0.1) / 2), (0, rr(-0.012, 0.012), 0), 0.02, ("-z", "+z", "+y"), jit=0.006, grain=Z)

    # -------------------------------------------------------------- collision
    def _solids(self):
        F, T, (da, db, dy, _), t = self.F, self.T, self.s["door"], 0.2
        flo, wal, cei = (self.col[c] for c in ("col_floor", "col_walls", "col_ceiling"))
        if self.round:
            r, W = self.s["r"], self.walls["round"]
            flo.lathe("stone", [(0, F - 0.2), (r + 0.1, F - 0.2), (r + 0.1, F), (0, F)], 16, rnd=0.5)
            col_box(flo, (1.06, 0.6, 0.2), (0, dy + 0.2, F - 0.1))
            col_wall(wal, [pol(r + 0.1, W.a0 - W.L / r * i / 18, F - 0.1) for i in range(19)], T - F + 0.4, t)
            col_box(wal, (1.4, 0.4, 0.8), (0, dy + 0.12, F + 2.0 + 0.4))
            cei.lathe("stone", [(0.0, T + 1.05), (0.2, T + 1.02), (r + 0.15, T)], 12, rnd=0.5)                       # seen from below
            cei.lathe("stone", [(r + 0.15, T), (r + 0.4, T + 0.12), (0.2, T + 1.27), (0.0, T + 1.3)], 12, rnd=0.5)
            return
        x0, x1, y0, y1 = self.s["room"]
        w, d, mx, my, h = x1 - x0, y1 - y0, (x0 + x1) / 2, (y0 + y1) / 2, T - F + 0.3
        col_box(flo, (w + 0.3, d + 0.2, 0.2), (mx, my + 0.05, F - 0.1))
        col_box(flo, (db - da + 0.14, y0 + 0.1 - dy + 0.06, 0.2), ((da + db) / 2 - 0.03, (y0 + 0.1 + dy - 0.06) / 2, F - 0.1))
        zc = F - 0.1 + h / 2
        col_box(wal, (w + 2 * t, t, h), (mx, y1 + t / 2, zc))
        for x, s in ((x0, -1), (x1, 1)):
            col_box(wal, (t, d + 0.02, h), (x + s * t / 2, my, zc))
        a, b = da - 0.11, db + 0.04
        col_box(wal, (a - x0 + t, t, h), ((x0 - t + a) / 2, y0 - t / 2, zc))
        col_box(wal, (x1 + t - b, t, h), ((x1 + t + b) / 2, y0 - t / 2, zc))
        col_box(wal, (b - a, t, T - F - 1.9), ((a + b) / 2, y0 - t / 2, (F + 2.0 + T + 0.1) / 2))
        col_box(cei, (w + 0.4, d + 0.4, 0.2), (mx, my, T + 0.1))

    # -------------------------------------------------------------- output
    def done(self, views=(), pictures=True, ao_dist=1.25, rays=24, smooth=50, eyes=None, cut=2.02, lean=False):
        """Bake, export Assets/Art/Models/Buildings/<name>.fbx, write the spots, count, and take pictures from inside.
        views: extra pictures (tag, eye, target, lens in mm) in the axes of the house, with an optional fifth: {part: (rx, ry, rz)} turns parts for this picture.
        cut: height above the floor at which the picture from above is cut open.
        eyes: {"back": (x, y)} moves the eye of the picture that looks at that wall.
        lean: take away the faces nobody can see, such as the sides of books that stand cover to cover."""
        kids = {n: dict(parts=c.parts(), pivot=p, parent=q) for n, (c, p, q) in self.kids.items()}
        for n, c in self.col.items():
            if c.bag:
                kids[n] = dict(parts=c.parts(), pivot=Vector())
        self.k.tally("things")
        still = self.k.parts()
        if lean:
            for q in still:
                sw.apply(q)
            print(f"UNSEEN {self.name} {sw.unseen([[(q, Matrix.Identity(4)) for q in still]], 0.35, 40, False)} triangles taken away")
        path = sw.finish(self.name, GROUP, still, kids, ao_dist=ao_dist, rays=rays, ground=False, smooth=smooth, preview=False)
        save_spots(self.name)
        shown = [bpy.data.objects[self.name]] + [bpy.data.objects[n] for n in self.kids]
        slots = sorted({m.name for o in shown for m in o.data.materials if m})
        print(f"HOME {self.name} tris={sw.tri_count(shown)} slots={len(slots)} {' '.join(self.k.log)}\n  slots: {' '.join(slots)}")
        print("  parts: " + ", ".join(f"{o.name}={sw.tri_count([o])}" for o in shown[1:]))
        if len(slots) > 14 or sw.tri_count(shown) > 14000:
            print(f"  OVER BUDGET: {self.name}")
        if pictures:
            self.pictures(views, eyes=eyes or {}, cut=cut)
        return path

    def pictures(self, views=(), size=(900, 600), ambient=0.42, eyes=None, cut=2.02):
        """Four directions at eye height, one from above without ceiling, and the extra views. Written to shots/<name>_<tag>.jpg."""
        sc = bpy.context.scene
        for o in bpy.data.objects:
            o.hide_render = is_col(o)
        for m in bpy.data.materials:
            dress(m)
        sc.render.engine = "BLENDER_EEVEE"
        sc.eevee.taa_render_samples = 24
        sc.view_settings.view_transform = "Standard"
        sc.render.image_settings.file_format = "JPEG"
        sc.render.image_settings.quality = 90
        w = bpy.data.worlds.new("home")
        sc.world, w.use_nodes = w, True
        bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
        bg.inputs[0].default_value = (0.80, 0.84, 0.92, 1)
        link = sc.collection.objects.link

        def light(name, kind, at, colour, watts, **kw):
            d = bpy.data.lights.new(name, kind)
            d.energy, d.color = watts, colour
            for key, v in kw.items():
                setattr(d, key, v)
            o = bpy.data.objects.new(name, d)
            o.location = at
            link(o)
            return o
        for W, f, spec in self.windows:
            o = light("sky", "AREA", f @ Vector((0, -0.09, spec[1] / 2)), (0.86, 0.94, 1.0), 26 * spec[0] * spec[1], shape="RECTANGLE", size=spec[0], size_y=spec[1])
            o.matrix_world = f @ Matrix.Translation((0, -0.09, spec[1] / 2)) @ Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Rotation(math.pi, 4, "X")
            o.rotation_mode = "XYZ"
            n = f.to_3x3() @ FRONT
            o.rotation_euler = n.to_track_quat("-Z", "Y").to_euler()
        a, b, y, arch = self.s["door"]
        leaf = Kit()
        with leaf.at((a + 0.005, y + (0.07 if not self.round else 0.06), self.F)):
            door_leaf(leaf, 0.94, 1.985, "paint_coral" if self.house in "bd" else "paint_teal", arch)
        with leaf.at((a, y, self.F)):
            door_frame(leaf, arch=arch)
        for o in leaf.parts():
            c = o.data.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
            c.data.foreach_set("color", np.tile(np.array([0.75, 0.5, 0.0, 0.0], np.float32), len(o.data.loops)))
            dress(o.data.materials[0])
        for p, c, e in self.glows:
            light("glow", "POINT", p, c, e, shadow_soft_size=0.12)
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        link(cam)
        sc.camera = cam
        F, eye = self.F, self.F + 1.5
        if self.round:
            q = self.s["r"] - 0.2
            x0, x1, y0, y1 = -q, q, -q, q
            cx, cy = 0.0, 0.0
        else:
            x0, x1, y0, y1 = self.s["room"]
            cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
            x0, x1, y0, y1 = x0 + 0.12, x1 - 0.12, y0 + 0.12, y1 - 0.12
        way = {"back": ((cx, y0), (cx, y1)), "right": ((x0, cy), (x1, cy)), "front": ((cx, y1), (cx, y0)), "left": ((x1, cy), (x0, cy))}
        around = []
        for i, (tag, (a, b)) in enumerate(way.items()):
            a = Vector((*(eyes or {}).get(tag, Vector(a).lerp(Vector(b), 0.12)), eye))
            around.append((f"{i + 1}_{tag}", a, (*b, F + 1.0), 16))
        os.makedirs(SHOTS, exist_ok=True)

        def shoot(tag, res, shift=1.0):
            bg.inputs[1].default_value = ambient * shift
            sc.render.resolution_x, sc.render.resolution_y = res
            sc.render.filepath = os.path.join(SHOTS, f"{self.name}_{tag}.jpg")
            bpy.ops.render.render(write_still=True)
            return sc.render.filepath
        files = []
        for tag, at, to, lens, *pose in around + list(views):
            for name, turn in (pose[0] if pose else {}).items():
                bpy.data.objects[name].rotation_euler = turn
            cam.data.type, cam.data.lens, cam.data.clip_start = "PERSP", lens, 0.03
            cam.location = at
            cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
            files.append(shoot(tag, size))
            for name in (pose[0] if pose else {}):
                bpy.data.objects[name].rotation_euler = (0, 0, 0)
        cam.data.type, cam.data.ortho_scale = "ORTHO", max(x1 - x0, y1 - y0) + 0.9
        cam.location, cam.rotation_euler = (cx, cy, 12), (0, 0, 0)
        cam.data.clip_start = 12 - (F + cut)
        shoot("top", (900, 900), 1.6)
        sheet = [pixels(f) for f in files[:4]]
        save_pixels(np.concatenate([np.concatenate(sheet[2:], 1), np.concatenate(sheet[:2], 1)], 0), os.path.join(SHOTS, f"{self.name}_around.jpg"))
        print(f"PICTURES {SHOTS}/{self.name}_*.jpg")


def pixels(path):
    img = bpy.data.images.load(path)
    a = np.zeros(img.size[0] * img.size[1] * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    a = a.reshape(img.size[1], img.size[0], 4)
    bpy.data.images.remove(img)
    return a


def save_pixels(a, path):
    img = bpy.data.images.new("sheet", a.shape[1], a.shape[0])
    img.pixels.foreach_set(a.ravel())
    img.filepath_raw, img.file_format = path, "JPEG"
    img.save()
    bpy.data.images.remove(img)


# ------------------------------------------------------------------ pictures that look like the game
def _game_slots():
    """Texture, tiling and strength of every slot, read from the table the game itself uses."""
    table, path = {}, os.path.join(sw.ROOT, "Assets", "Game", "Editor", "Stillwind", "MaterialLibrary.cs")
    for line in open(path, encoding="utf-8"):
        m = re.search(r'Set\(s, "(\w+)", ([\d.]+)f, ([\d.]+)f(.*)', line)
        if not m:
            continue
        get = lambda key, d, rest=m.group(4): float((re.search(key + r": ([\d.]+)f", rest) or [0, d])[1])
        spec = dict(tex=m.group(1), tile=float(m.group(2)), smooth=float(m.group(3)), strength=get("strength", 0.85), vary=get("vary", 0.5), edge=get("edge", 0.3), metal=get("metal", 0.0), group="Terrain" if '"Terrain"' in line else "Materials")
        for slot in re.findall(r'case "(\w+)"', line):
            table[slot] = spec
        for start in re.findall(r'StartsWith\("(\w+)"\)', line):
            table.setdefault(start + "*", spec)
    return table


_table, _average = {}, {}
OPEN_BACKS = ("cloth_", "petal_", "leaf_prop")      # the game draws these from both sides, everything else shows only its front


def dress(m):
    """Give a preview material the texture, tiling, tint and shade rules of the game."""
    if m.get("dressed") or m.name.startswith("__") or m.name not in sw.PALETTE:
        return
    m["dressed"] = True
    _table.update(_table or _game_slots())
    slot, rgb = m.name, sw._hex(sw.PALETTE[m.name])
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    m.use_backface_culling = not slot.startswith(OPEN_BACKS)
    if slot == "glass_clear":
        return
    if slot == "window_sky":
        bsdf.inputs["Emission Color"].default_value, bsdf.inputs["Emission Strength"].default_value = (*rgb, 1), 1.0
        return
    find = [os.path.join(d, f) for d, _, fs in os.walk(os.path.join(sw.ROOT, "Assets", "Art", "Textures")) for f in fs if f == slot + "_a.png"]
    spec = _table.get(slot) or next((v for q, v in _table.items() if q.endswith("*") and slot.startswith(q[:-1])), None)
    spec = spec or dict(tex="stone_smooth", tile=1.0, smooth=0.25, strength=0.8, vary=0.5, edge=0.3, metal=0.0, group="Materials")
    if slot in ("drawings_kid", "paintings_ines") and find:            # picture sheets lie on their planes with UV 0..1
        spec, rgb = dict(spec, tile=1.0, strength=1.0, vary=0.1, edge=0.0), None
        file = find[0]
    else:
        file = os.path.join(sw.ROOT, "Assets", "Art", "Textures", spec["group"], spec["tex"] + "_a.png")
    if not os.path.exists(file):
        return
    img = bpy.data.images.get(os.path.basename(file)) or bpy.data.images.load(file)
    img.alpha_mode = "CHANNEL_PACKED"                                  # alpha is the height of the picture
    if file not in _average:
        a = np.zeros(img.size[0] * img.size[1] * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        c = a.reshape(-1, 4)[::37, :3]
        _average[file] = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).mean(0)
    tint = [1, 1, 1] if rgb is None else [min(w / max(lerp(1.0, a, spec["strength"]), 0.05), 1.6) for w, a in zip(rgb, _average[file])]
    new, link = nt.nodes.new, nt.links.new
    uv, mul, tex = new("ShaderNodeUVMap"), new("ShaderNodeVectorMath"), new("ShaderNodeTexImage")
    uv.uv_map = "UVMap"
    mul.operation = "SCALE"
    mul.inputs["Scale"].default_value = spec["tile"]
    tex.image = img
    link(uv.outputs[0], mul.inputs[0])
    link(mul.outputs[0], tex.inputs[0])
    vc, sep = new("ShaderNodeVertexColor"), new("ShaderNodeSeparateColor")
    vc.layer_name = "Col"
    link(vc.outputs[0], sep.inputs[0])

    def op(kind, a, b, c=None):
        n = new("ShaderNodeMath")
        n.operation = kind
        for i, v in enumerate((a, b, c)):
            if v is not None:
                if isinstance(v, (int, float)):
                    n.inputs[i].default_value = v
                else:
                    link(v, n.inputs[i])
        return n.outputs[0]
    mix = new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.inputs["Factor"].default_value = spec["strength"]
    mix.inputs[6].default_value = (1, 1, 1, 1)
    link(tex.outputs["Color"], mix.inputs[7])
    vary = op("MULTIPLY_ADD", sep.outputs[1], 0.42 * spec["vary"], 1 - 0.21 * spec["vary"])
    worn = op("MULTIPLY_ADD", sep.outputs[2], 0.32 * spec["edge"], 1.0)
    shade = op("MULTIPLY_ADD", sep.outputs[0], 0.62, 0.38)
    k = op("MULTIPLY", op("MULTIPLY", vary, worn), shade)
    a, b = new("ShaderNodeVectorMath"), new("ShaderNodeVectorMath")
    a.operation, b.operation = "MULTIPLY", "SCALE"
    a.inputs[1].default_value = tint
    link(mix.outputs[2], a.inputs[0])
    link(a.outputs[0], b.inputs[0])
    link(k, b.inputs["Scale"])
    link(b.outputs[0], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value, bsdf.inputs["Metallic"].default_value = 1 - spec["smooth"] * 0.9, spec["metal"] * 0.8


# ------------------------------------------------------------------ soft things
def soft(k, mat, size, at=(0, 0, 0), rot=(0, 0, 0), cells=(3, 3, 2), e=5.0, wob=0.0, seed=0, shape=None, base=False, rnd=None, sway=None):
    """Stuffed box: mattress, pillow, loaf, dough. e: 2 is a ball, 8 nearly a box. shape(p) bends the finished points. base: stands on `at`."""
    nx, ny, nz = cells
    half = Vector(size) / 2
    faces, vs, seen = [], [], {}

    def vert(p):
        key = tuple(round(c, 4) for c in p)
        if key not in seen:
            seen[key] = len(vs)
            q = Vector(p) / (abs(p[0]) ** e + abs(p[1]) ** e + abs(p[2]) ** e) ** (1 / e)
            if wob:
                q *= 1 + wob * noise.noise(q * 1.3 + Vector((seed * 3.7, seed * 1.9, seed)))
            q = Vector((q.x * half.x, q.y * half.y, q.z * half.z + (half.z if base else 0)))
            vs.append(Vector(shape(q)) if shape else q)
        return seen[key]
    ease = lambda t: math.sin(t * math.pi / 2) if e < 3 else math.copysign(abs(t) ** 0.8, t)
    for axis, (n1, n2) in ((0, (ny, nz)), (1, (nz, nx)), (2, (nx, ny))):
        for s in (-1, 1):
            for i in range(n1):
                for j in range(n2):
                    quad = []
                    for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                        p = [0.0, 0.0, 0.0]
                        p[axis], p[(axis + 1) % 3], p[(axis + 2) % 3] = s, ease(2 * a / n1 - 1), ease(2 * b / n2 - 1)
                        quad.append(vert(p))
                    faces.append(quad if s > 0 else quad[::-1])
    with k.at(at, rot):
        k.poly(mat, vs, faces, X, rnd, 0.0, [sway(v) for v in vs] if sway else None)


def pillow(k, mat, size=(0.52, 0.34, 0.15), at=(0, 0, 0), rot=(0, 0, 0), seed=0, dent=0.0, rnd=None, cells=(4, 3, 2)):
    """Stuffed pillow with four drawn corners. dent presses a hollow into its top."""
    w, d, h = size

    def shape(p):
        x, y = 2 * p.x / w, 2 * p.y / d
        r = 1 + 0.10 * (abs(x) * abs(y)) ** 1.5 - 0.05 * (1 - abs(x * y))
        z = p.z * (1 - 0.72 * max(abs(x), abs(y)) ** 3.2)
        if dent and z > 0:
            z -= dent * math.exp(-((x * x + y * y) * 3.0))
        return p.x * r, p.y * r, z
    soft(k, mat, size, at, rot, cells, 4.0, 0.05, seed, shape, rnd=rnd)


def cloth_over(k, mat, f, nu, nv, sway=None, rnd=None, grain=X):
    """Single sheet of cloth f(u, v). Cloth slots are drawn from both sides."""
    k.grid(mat, f, nu, nv, grain, rnd=rnd, sway=sway)


def curtain_half(k, s, wide, top, w, h, y, mat, tie, style):
    """One curtain beside a window, in the frame of its panes. s: -1 left, 1 right. Tied back it swings out below the band."""
    tied = style == "tied"
    bottom, band, nu, nv = (-0.36, 0.50, 8, 4) if tied else (-0.02, 0.0, 8, 2)
    full = min(0.42 + w * 0.10, wide * 0.64) if tied else wide * 0.5
    skew = [rr(-0.25, 0.25) for _ in range(nu + 1)]

    def f(u, v):
        if not tied:
            g = 1.0 - 0.08 * (1 - v)
        elif v < band:
            g = lerp(0.56, 0.30, smooth(0.0, 1.0, v / band))
        else:
            g = lerp(0.30, 1.0, smooth(0.0, 1.0, (v - band) / (1 - band)) ** 0.8)
        i = round(u * nu)
        x = full * g * (1 - (i + (skew[i] if 0 < i < nu else 0)) / nu if s > 0 else (i + (skew[i] if 0 < i < nu else 0)) / nu)
        z = lerp(bottom, top - 0.012, v) + (0.012 * math.sin(i * 2.1) if v == 0 else 0)
        out = 0.045 * (1 - smooth(0.30, 0.50, v)) if tied else 0.0                                       # below the band the cloth hangs in front of the sill
        return Vector((s * (wide - x), y - 0.004 - out + (0.030 if i % 2 else -0.030) * (0.5 + 0.5 * g) * (0.7 if v == 1 else 1), z))
    low = 0.24
    k.grid(mat, f, nu, nv, Z, sway=(lambda u, v: low * max(0.0, 1 - v / band) ** 1.3) if tied else (lambda u, v: low * (1 - v) ** 1.5))
    if tied:
        a, b = f(0, band), f(1, band)
        m, q = (a + b) / 2, (b - a).length / 2 + 0.008
        k.grid(tie, lambda u, v: m + Vector((q * math.cos(TAU * u), 0.036 * math.sin(TAU * u), (v - 0.5) * 0.05 + 0.02 * s * math.cos(TAU * u))), 8, 1, X)


# ------------------------------------------------------------------ furniture. Everything stands on z = 0 and looks toward -Y
def turned(k, mat, a, b, r, n=6, foot=0.72, belly=1.12):
    """Turned leg from a (floor) to b with a swelling and a waist."""
    a, b = Vector(a), Vector(b)
    k.tube(mat, [a.lerp(b, t) for t in (0, 0.13, 0.45, 0.83, 1.0)], [r * foot, r * 0.92, r * belly, r * 0.82, r], n)


def bed(k, w=0.95, l=1.9, top=0.48, wood="wood", cloth="cloth_teal", sheet="cloth_cream", trim=None, head=0.98, foot=0.66, mattress=None, cushion=None, blanket=None, cover=0.62):
    """Bed with its middle on the origin, head toward +Y. mattress, cushion, blanket: other Kits (with the same frame) for the parts that move.
    cover: share of the length under the blanket, 0 for none. Returns the places of mattress and pillow."""
    fr = top - 0.21
    for x in (-1, 1):
        for y, hh in ((l / 2, head), (-l / 2, foot)):
            with k.at((x * (w / 2 - 0.02), y, 0), (rr(-0.012, 0.012), rr(-0.012, 0.012), 0)):
                k.box(wood, (0.085, 0.085, hh - 0.06), (0, 0, (hh - 0.06) / 2), bev=0.016, skip=("-z",), grain=Z)
                k.ball(wood, (0.056, 0.056, 0.05), (0, 0, hh - 0.025), sides=6, rings=4)
        k.box(wood, (0.045, l - 0.05, 0.17), (x * (w / 2 - 0.01), 0, fr - 0.02), (rr(-0.004, 0.004), 0, 0), 0.014, ("-x" if x > 0 else "+x",), grain=Y)
    for y, hh in ((l / 2, head - 0.10), (-l / 2, foot - 0.12)):
        n = 3
        for i in range(n):
            a, b = lerp(-w / 2 + 0.03, w / 2 - 0.03, i / n) + 0.004, lerp(-w / 2 + 0.03, w / 2 - 0.03, (i + 1) / n) - 0.004
            tz = lambda x: hh + 0.10 * (1 - (2 * x / w) ** 2) - 0.03
            q = 0.017
            k.hexa(wood, [(x, y + yy, z) for z, yy, x in ((fr - 0.1, -q, a), (fr - 0.1, -q, b), (fr - 0.1, q, a), (fr - 0.1, q, b), (tz(a), -q, a), (tz(b), -q, b), (tz(a), q, a), (tz(b), q, b))], 0.007, ("-z", "+z"), Z)
        pts = [Vector((x, y, hh + 0.10 * (1 - (2 * x / w) ** 2) - 0.01)) for x in np.linspace(-w / 2, w / 2, 6)]
        k.sweep(wood, pts, [(-0.03, -0.032), (0.03, -0.032), (0.03, 0.014), (0.014, 0.032), (-0.014, 0.032), (-0.03, 0.014)], Z, chamfers=False)
    k.poly(wood, [(-w / 2, -l / 2, fr - 0.05), (w / 2, -l / 2, fr - 0.05), (w / 2, l / 2, fr - 0.05), (-w / 2, l / 2, fr - 0.05)], [(0, 1, 2, 3)], X)
    mw, ml, mh = w - 0.09, l - 0.09, top - fr + 0.05
    soft(mattress or k, sheet, (mw, ml, mh), (0, 0, fr - 0.05), cells=(2, 4, 2), e=9, wob=0.008, base=True)
    pp = Vector((rr(-0.02, 0.02), l / 2 - 0.27, top + 0.055))
    pillow(cushion or k, sheet if cushion is None else (trim or sheet), (w * 0.62, 0.36, 0.15), pp, (0.10, 0, rr(-0.06, 0.06)), dent=0.02)
    if cover:
        b = blanket or k
        y0, y1, drop = -l / 2 + 0.05, -l / 2 + l * cover, 0.16

        def f(u, v):
            x, y = lerp(-1, 1, u) * (mw / 2 + 0.022 + drop), lerp(y0, y1, v) + 0.02 * math.sin(u * 9 + 1)
            over = max(0.0, abs(x) - mw / 2 + 0.015)
            zz = top + 0.026 + 0.010 * noise.noise(Vector((x * 5, y * 5, 1.7)))
            if over:
                x = math.copysign(mw / 2 + 0.024 + 0.010 * math.sin(y * 14), x)
                zz -= over
            return x, y, zz + 0.012 * smooth(0.86, 1.0, v)
        b.grid(cloth, f, 9, 4, Y)
        fold = [Vector((x, y1 - 0.02 + 0.008 * math.sin(x * 9), top + 0.036)) for x in np.linspace(-mw / 2 - 0.02, mw / 2 + 0.02, 5)]
        b.sweep(trim or sheet, [Vector((-mw / 2 - 0.03, y1 - 0.02, top - drop + 0.03))] + fold + [Vector((mw / 2 + 0.03, y1 - 0.02, top - drop + 0.03))], [(-0.09, -0.010), (0.09, -0.010), (0.085, 0.014), (-0.085, 0.014)],
                [Vector((-1, 0, 0.2))] + [Z] * 5 + [Vector((1, 0, 0.2))], chamfers=False)
    return dict(mattress=Vector((0, 0, fr - 0.05)), pillow=pp, top=top)


def chair(k, wood="wood", cloth=None, seat=0.45, w=0.42, d=0.40, back=0.92, mended=None, slats=3):
    """Farmhouse chair, the sitter looks toward -Y. cloth: slot of a tied-on cushion. mended: slot of a splint round the front left leg."""
    for x in (-1, 1):
        turned(k, wood, (x * (w / 2 + 0.01), -d / 2 - 0.015, 0), (x * (w / 2 - 0.05), -d / 2 + 0.045, seat - 0.02), 0.022)
        k.beam(wood, (x * (w / 2 - 0.01), d / 2 + 0.03, 0), (x * (w / 2 - 0.045), d / 2 - 0.03, seat), 0.036, 0.036, c=0.008, caps=False)
        k.beam(wood, (x * (w / 2 - 0.045), d / 2 - 0.03, seat - 0.02), (x * (w / 2 - 0.03), d / 2 + 0.06, back - 0.02), 0.036, 0.036, c=0.008, n=2, bow=-0.012, taper=0.85, caps=False)
        k.tube(wood, [(x * (w / 2 - 0.01), -d / 2 + 0.0, 0.17), (x * (w / 2 - 0.02), d / 2 + 0.01, 0.19)], 0.011, 5, caps=False)
    k.tube(wood, [(-w / 2 + 0.0, -0.02, 0.18), (w / 2 - 0.0, 0.0, 0.18)], 0.011, 5, caps=False)
    k.box(wood, (w, d, 0.035), (0, 0, seat - 0.0175), (0.02, 0, 0), 0.012, ("-z",), jit=0.004, taper=1.03, grain=X)
    pts = [Vector((x, d / 2 + 0.06 + 0.03 * (1 - (2 * x / w) ** 2), back + 0.03 * (1 - (2 * x / w) ** 2))) for x in np.linspace(-w / 2 - 0.02, w / 2 + 0.02, 5)]
    k.sweep(wood, pts, rect(0.028, 0.085, 0.010), Z)
    for i in range(slats):
        x = lerp(-w / 2 + 0.10, w / 2 - 0.10, i / max(slats - 1, 1))
        k.bar(wood, [(x, d / 2 - 0.035, seat), (x * 1.05, d / 2 + 0.03, (seat + back) / 2), (x * 1.08, d / 2 + 0.075, back)], 0.034, 0.014, up=Y, caps=False)
    if cloth:
        pillow(k, cloth, (w - 0.02, d - 0.02, 0.075), (0, -0.005, seat + 0.035), (0.02, 0, rr(-0.05, 0.05)), cells=(4, 4, 2))
    if mended:
        a, b = Vector((-w / 2 - 0.01, -d / 2 - 0.015, 0)), Vector((-w / 2 + 0.05, -d / 2 + 0.045, seat - 0.02))
        k.beam(wood, a.lerp(b, 0.22) + Vector((-0.02, -0.016, 0)), a.lerp(b, 0.62) + Vector((-0.02, -0.016, 0)), 0.02, 0.014, c=0.004)
        for t in (0.32, 0.52):
            k.ring(mended, 0.034, 0.010, a.lerp(b, t) + Vector((-0.008, -0.006, 0)), (rr(-0.1, 0.1), rr(-0.1, 0.1), 0), 6, 3)


def stool(k, h=0.45, r=0.17, wood="wood", cloth=None, legs=3):
    """Milking stool with splayed legs."""
    k.lathe(wood, [(0, h - 0.05), (r * 0.9, h - 0.05), (r, h - 0.035), (r, h - 0.012), (r * 0.93, h), (0, h - 0.006)], 11, edge=[0, 0.4, 0, 0.9, 0], grain=X)
    for i in range(legs):
        a = TAU * i / legs + 0.4
        k.tube(wood, [pol(r * 1.05, a, 0), pol(r * 0.58, a, h - 0.03)], [0.017, 0.022], 6)
    if cloth:
        k.lathe(cloth, [(r * 0.95, h - 0.004), (r * 1.0, h + 0.02), (r * 0.8, h + 0.045), (0, h + 0.05)], 11)


def table(k, w=1.2, d=0.7, h=0.72, wood="wood", top=None, thick=0.055, boards=3, leg=0.036):
    """Heavy table with turned legs; boards run along x."""
    for i in range(boards):
        a, b = lerp(-d / 2, d / 2, i / boards) + 0.003, lerp(-d / 2, d / 2, (i + 1) / boards) - 0.003
        k.box(top or wood, (w + rr(-0.025, 0.02), b - a, thick), (rr(-0.01, 0.01), (a + b) / 2, h - thick / 2), (0, 0, rr(-0.004, 0.004)), 0.013, ("-z",), jit=0.002, grain=X)
    for x in (-1, 1):
        k.box(wood, (0.035, d - 0.16, 0.09), (x * (w / 2 - 0.10), 0, h - thick - 0.045), bev=0.0, skip=("+z",), grain=Y)
        for y in (-1, 1):
            turned(k, wood, (x * (w / 2 - 0.07), y * (d / 2 - 0.06), 0), (x * (w / 2 - 0.10), y * (d / 2 - 0.09), h - thick), leg, 6)
    for y in (-1, 1):
        k.box(wood, (w - 0.24, 0.03, 0.09), (0, y * (d / 2 - 0.09), h - thick - 0.045), bev=0.0, skip=("+z",), grain=X)


def shelf(k, w=1.0, h=1.8, d=0.28, levels=(0.08, 0.5, 0.9, 1.3), wood="wood", back="wood_dark", t=0.032, crown=True, sag=0.012, feet=True):
    """Standing shelf on a wall frame: middle of its back on the origin. levels: heights of the upper side of each board. Returns the clear width."""
    for x in (-1, 1):
        k.box(wood, (t, d, h), (x * (w / 2 - t / 2), -d / 2, h / 2), (0, rr(-0.004, 0.004), 0), 0.010, ("+y", "-z"), jit=0.002, grain=Z)
    for z in levels:
        pts = [Vector((x, -d / 2 + 0.006, z - t / 2 - sag * (1 - (2 * x / w) ** 2))) for x in np.linspace(-w / 2 + t * 0.6, w / 2 - t * 0.6, 3)]
        k.sweep(wood, pts, [(-d / 2 + 0.014, -t / 2), (d / 2 - 0.014, -t / 2), (d / 2 - 0.006, t / 2 - 0.007), (d / 2 - 0.014, t / 2), (-d / 2 + 0.014, t / 2)], Z, caps=False, chamfers=False)
    if back:
        n = max(2, round(w / 0.3))
        for i in range(n):
            a, b = lerp(-w / 2, w / 2, i / n), lerp(-w / 2, w / 2, (i + 1) / n)
            k.poly(back, [(a, -0.006, 0.02), (b, -0.006, 0.02), (b, -0.006, h - 0.02), (a, -0.006, h - 0.02)], [(0, 1, 2, 3)], Z)
    if crown:
        pts = [Vector((x, -d / 2 - 0.008, h + 0.018 + 0.05 * (1 - (2 * x / w) ** 2))) for x in np.linspace(-w / 2 - 0.05, w / 2 + 0.05, 5)]
        k.sweep(wood, pts, rect(d + 0.05, 0.06, 0.016), Z)
        k.poly(back or wood, [(x, -0.004, h - 0.03 if i < 4 else h + 0.02 + 0.05 * (1 - (2 * x / w) ** 2)) for i, x in enumerate((-w / 2, -w / 6, w / 6, w / 2, w / 2, w / 6, -w / 6, -w / 2))], [(0, 1, 6, 7), (1, 2, 5, 6), (2, 3, 4, 5)], X)
    return w - 2 * t


def board_on_wall(k, w=0.9, d=0.2, wood="wood", t=0.035, brackets="wood_dark"):
    """Single shelf board with two brackets, upper side at z = 0, back at y = 0."""
    k.box(wood, (w, d, t), (0, -d / 2, -t / 2), (0, rr(-0.008, 0.008), 0), 0.010, ("+y",), jit=0.002, grain=X)
    for x in (-1, 1):
        k.bar(brackets, [(x * w * 0.34, -0.012, -0.20), (x * w * 0.34, -d * 0.45, -0.10), (x * w * 0.34, -d * 0.86, -t + 0.004)], 0.026, 0.03, up=X)
        k.bar(brackets, [(x * w * 0.34, -0.012, -0.23), (x * w * 0.34, -0.012, -t)], 0.026, 0.024, up=X)


def books(k, x0, x1, z=0.0, depth=0.28, mats=("cloth_teal", "cloth_mustard", "wood_dark"), pages="paper", size=(0.17, 0.27), lean=0.3, seed=0, skip=(), bands="metal_brass", back=0.04):
    """Row of books on a board (wall frame): spines toward -Y at -depth + a little. skip: (a, b) spans left empty. lean: chance that a book leans on its neighbour.
    Returns the free spans it left."""
    rng = random.Random(seed * 7919 + 13)
    x, tilt = x0, 0.0
    while x < x1 - 0.022:
        t, h, d = rng.uniform(0.027, 0.064), rng.uniform(*size), rng.uniform(0.13, 0.18)
        hit = next((s for s in skip if x + t > s[0] and x < s[1]), None)
        if hit:
            x = hit[1]
            continue
        t = min(t, x1 - x)
        a = 0.0
        if rng.random() < lean and x + t + h * 0.22 < x1 and not any(x + t + h * 0.25 > s[0] and x < s[1] for s in skip):
            a = rng.uniform(0.10, 0.22)
        front = -depth + rng.uniform(0.02, 0.06)
        m = rng.choice(mats)
        sn, cs = math.sin(a), math.cos(a)
        at = lambda u, y, v: (x + u * cs + v * sn, y, z + v * cs + (t - u) * sn)
        c = 0.006
        line = [(0, front + d), (0, front + c), (c, front), (t - c, front), (t, front + c), (t, front + d)]
        k.poly(m, [at(u, y, v) for v in (0, h) for u, y in line], [(i, i + 1, i + 7, i + 6) for i in range(5)] + [(6, 7, 8, 9, 10, 11)], Z, rng.random(), [0.15, 0.9, 0.1, 0.9, 0.15, 0.6])
        k.poly(pages, [at(u, y, h + 0.0012) for u, y in ((0.007, front + 0.012), (t - 0.007, front + 0.012), (t - 0.007, front + d), (0.007, front + d))], [(0, 1, 2, 3)], Y)
        if bands and rng.random() < 0.45:
            for v in (0.18, 0.78):
                k.poly(bands, [at(u, front - 0.0025, v * h + w) for w in (-0.008, 0.008) for u in (0.003, t - 0.003)], [(0, 1, 3, 2)], X)
        x += t * cs + h * sn + 0.002


def book(k, mat, size=(0.15, 0.035, 0.22), at=(0, 0, 0), rot=(0, 0, 0), pages="paper", band=None):
    """Closed book lying on z = 0 when size is (width, thickness, height): spine toward -X, cover up."""
    w, t, h = size
    with k.at(at, rot):
        c = 0.006
        k.hexa(pages, [(x, y, z) for z in (c, t - c) for y in (-h / 2 + 0.006, h / 2 - 0.006) for x in (-w / 2 + 0.005, w / 2 - 0.007)], 0.0, ("-x",), Y, worn=0)
        for z0, z1 in ((0, c), (t - c, t)):
            k.hexa(mat, [(x, y, z) for z in (z0, z1) for y in (-h / 2, h / 2) for x in (-w / 2, w / 2)], 0.0, (), Y, worn=0.8)
        k.hexa(mat, [(x, y, z) for z in (0, t) for y in (-h / 2, h / 2) for x in (-w / 2 - 0.004, -w / 2 + 0.004)], 0.0, ("+x",), Y)
        if band:
            for y in (-0.28, 0.28):
                k.hexa(band, [(x, y * h + yy, z) for z in (-0.001, t + 0.001) for yy in (-0.008, 0.008) for x in (-w / 2 - 0.006, -w / 2 + 0.012)], 0.0, ("+x",), Y)


def hanging_lamp(k, at, drop=0.35, shade="cloth_cream", metal="metal_iron", glow="lamp_glow", r=0.19, cord="rope"):
    """Lamp hanging from `at` (a beam): cord, shade and a glowing ball. Returns the middle of the glow."""
    at = Vector(at)
    c = at - Z * drop
    k.tube(cord, [at + Z * 0.02, at.lerp(c, 0.5) + X * 0.004, c + Z * 0.07], 0.007, 4, caps=False)
    with k.at(c):
        k.lathe(metal, [(0.045, 0.045), (0.05, 0.06), (0.018, 0.085), (0, 0.09)], 8, edge=[0.4, 0.5, 0])
        k.lathe(shade, [(r, -0.075), (r * 0.93, -0.02), (r * 0.62, 0.035), (0.045, 0.062)], 11, edge=[0.5, 0, 0])
        k.lathe(shade, [(0.045, 0.054), (r * 0.60, 0.027), (r, -0.075)], 11)
        k.lathe(glow, [(0, -0.072), (0.050, -0.050), (0.058, -0.005), (0.02, 0.05)], 7)
    return c - Z * 0.012


def standing_lamp(k, h=1.5, shade="cloth_cream", wood="wood", glow="lamp_glow", metal="metal_brass", r=0.21):
    """Floor lamp with a cloth shade. Returns the middle of the glow in its frame."""
    k.lathe(wood, [(0.15, 0.0), (0.155, 0.02), (0.13, 0.04), (0.04, 0.06), (0.022, 0.12), (0.018, h * 0.45), (0.028, h * 0.47), (0.018, h * 0.49), (0.015, h - 0.26)], 9, edge=[0.3, 0.7, 0, 0, 0, 0.4, 0.4, 0])
    k.lathe(metal, [(0.015, h - 0.27), (0.032, h - 0.255), (0.022, h - 0.225)], 7)
    z = h - 0.15
    k.lathe(glow, [(0, z - 0.075), (0.04, z - 0.05), (0.05, z), (0.03, z + 0.05), (0, z + 0.065)], 7)
    prof = [(r, h - 0.25), (r * 0.80, h - 0.12), (r * 0.56, h)]
    k.lathe(shade, prof, 12, edge=[0.2, 0.2], sway=None)
    k.lathe(shade, [(q - 0.006, zz) for q, zz in prof[::-1]], 12)
    for i in range(3):
        a = TAU * i / 3
        k.bar(metal, [pol(0.015, a, h - 0.02), pol(r * 0.56, a, h - 0.008)], 0.008)
    return Vector((0, 0, z))


def candle(k, at, metal="metal_brass", wax="cloth_cream", glow="lamp_glow", h=0.10):
    """Candle in a saucer with a glowing flame. Returns the middle of the flame."""
    with k.at(at):
        k.lathe(metal, [(0.04, 0.0), (0.060, 0.018), (0.050, 0.013), (0.0, 0.011)], 8, edge=[0.2, 0.6, 0])
        k.lathe(wax, [(0.017, 0.01), (0.016, h), (0.0, h - 0.004)], 6, edge=[0, 0.5])
        k.lathe(glow, [(0, h + 0.004), (0.011, h + 0.020), (0, h + 0.05)], 5)
        return k.M @ Vector((0, 0, h + 0.025))


def framed(k, w, h, mat="wood", wide=0.045, d=0.028, back="paper", picture=None, turn=0.0, fill_=True):
    """Picture frame on a wall frame, middle on the origin, inner size w x h. picture: (slot, (u0, v0, u1, v1)) shows that part of a sheet."""
    with k.at(rot=(0, turn, 0)):
        o = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
        g = [(x + math.copysign(wide, x), z + math.copysign(wide, z)) for x, z in o]
        c = 0.010
        for i in range(4):
            j = (i + 1) % 4
            (a, b), (p, q) = (o[i], o[j]), (g[i], g[j])
            mid = lambda s, t, f: (lerp(s[0], t[0], f), lerp(s[1], t[1], f))
            f = c / wide
            ring = [(g[i], g[j], 0.0), (g[i], g[j], d - c), (mid(g[i], o[i], f), mid(g[j], o[j], f), d), (mid(o[i], g[i], f), mid(o[j], g[j], f), d - 0.003), (o[i], o[j], d - 0.014), (o[i], o[j], 0.004)]
            vs = [(p_[0], -y, p_[1]) for s, t, y in ring for p_ in (s, t)]
            k.poly(mat, vs, [(2 * m + 1, 2 * m, 2 * m + 2, 2 * m + 3)[::-1] for m in range(5)], Vector((b[0] - a[0], 0, b[1] - a[1])), edge=[0, 0.9, 0, 0.6, 0])
        if picture:
            sheet_part(k, picture[0], picture[1], w, h, (0, -0.006, 0))
        elif fill_:
            k.poly(back, [(-w / 2, -0.006, -h / 2), (w / 2, -0.006, -h / 2), (w / 2, -0.006, h / 2), (-w / 2, -0.006, h / 2)], [(0, 1, 2, 3)], X)


def sheet_part(k, slot, uv, w, h, at=(0, 0, 0), rot=(0, 0, 0), curl=0.0, n=1, back=None):
    """Flat or curled leaf that shows the part (u0, v0, u1, v1) of a picture sheet, upright in the XZ plane, looking toward -Y."""
    u0, v0, u1, v1 = uv
    pts = lambda y: [Vector(((i / n - 0.5) * w, -curl * ((2 * i / n - 1) ** 2 if n > 1 else 0) * (1 - 0.7 * j) + y, (j - 0.5) * h)) for j in (0, 1) for i in range(n + 1)]
    faces = [(i, i + 1, i + n + 2, i + n + 1) for i in range(n)]
    uvs = [(lerp(u0, u1, a), lerp(v0, v1, b)) for i in range(n) for a, b in ((i / n, 0), ((i + 1) / n, 0), ((i + 1) / n, 1), (i / n, 1))]
    with k.at(at, rot):
        k.add(sw.from_mesh("leaf", pts(0.0), faces, slot, uvs))
        if back:
            patch(k, back, pts(0.0015), [f[::-1] for f in faces], grain=X)


def field(col, row, cols=4, rows=2, inset=0.004):
    """UV rectangle of one picture in a sheet: col from the left, row from the top."""
    return (col / cols + inset, 1 - (row + 1) / rows + inset, (col + 1) / cols - inset, 1 - row / rows - inset)


def rug(k, w=1.6, d=None, mats=("cloth_coral", "cloth_cream", "cloth_mustard"), shape="round", t=0.012, fringe=True, sides=20, bands=(1.0, 0.82, 0.55, 0.28), wob=0.02):
    """Woven rug on the floor, middle on the origin. shape: 'round', 'oval' or 'rect'. bands: outer edge of every ring as a share, one slot after the other."""
    d = d or w
    if shape == "rect":
        n = len(bands) * 2 - 1
        cuts = [-1.0] + [-b for b in bands[1:]] + [b for b in bands[1:]][::-1] + [1.0]
        bend = lambda x, y: (x + wob * math.sin(y * 4.1), y + wob * 0.6 * math.sin(x * 3.0 + 1), t + 0.004 * noise.noise(Vector((x * 3, y * 3, 5))))
        for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
            m = mats[min(i, n - 1 - i) % len(mats)]
            k.grid(m, lambda u, v: bend(lerp(a, b, u) * w / 2, lerp(-1, 1, v) * d / 2), 1, 4, Y)
        for s in (-1, 1):
            k.grid(mats[0], lambda u, v: Vector(bend(s * w / 2, lerp(-1, 1, u if s > 0 else 1 - u) * d / 2)) - Z * t * (1 - v) * 1.4, 4, 1, Y)
            k.grid(mats[0], lambda u, v: Vector(bend(lerp(-1, 1, 1 - u if s > 0 else u) * w / 2, s * d / 2)) - Z * t * (1 - v) * 1.4, 4, 1, X)
            if fringe:
                m = round(w / 0.085)
                for i in range(m):
                    x = lerp(-w / 2 + 0.02, w / 2 - 0.02, i / (m - 1)) + rr(-0.008, 0.008)
                    p = Vector(bend(x, s * d / 2))
                    q = p + Vector((rr(-0.012, 0.012), s * rr(0.045, 0.065), -t + 0.002))
                    k.poly(mats[1 % len(mats)], [p - X * 0.014, p + X * 0.014, q + X * 0.018, q - X * 0.018], [(0, 1, 2, 3) if s < 0 else (3, 2, 1, 0)], Y)
        return
    pt = lambda q, a, z: Vector((math.cos(a) * w / 2 * q * (1 + wob * math.sin(3 * a + 1)), math.sin(a) * d / 2 * q * (1 + wob * math.sin(2 * a)), z))
    edges = list(bands) + [0.0]
    for i, (q0, q1) in enumerate(zip(edges, edges[1:])):
        m, z0, z1 = mats[i % len(mats)], t + 0.0035 * i, t + 0.0035 * i
        rings = [[pt(q0, TAU * j / sides, z0) for j in range(sides)]]
        if q1 > 0:
            rings.append([pt(q1, TAU * j / sides, z1) for j in range(sides)])
            vs = rings[0] + rings[1]
            f = [(j, (j + 1) % sides, sides + (j + 1) % sides, sides + j) for j in range(sides)]
        else:
            vs, f = rings[0], [tuple(range(sides))]
        k.poly(m, vs, f, X)
    vs = [pt(1.015, TAU * j / sides, 0.0) for j in range(sides)] + [pt(1.0, TAU * j / sides, t) for j in range(sides)]
    k.poly(mats[0], vs, [(j, (j + 1) % sides, sides + (j + 1) % sides, sides + j) for j in range(sides)], X, edge=0.5)
    if fringe:
        m = round(TAU * (w + d) / 4 / 0.13)
        for i in range(m):
            a = TAU * i / m + rr(-0.02, 0.02)
            p, q = pt(1.0, a, t * 0.8), pt(1.0, a, 0.002) + Vector((math.cos(a), math.sin(a), 0)) * rr(0.04, 0.06)
            s = Vector((-math.sin(a), math.cos(a), 0)) * 0.014
            k.poly(mats[1 % len(mats)], [p - s, q - s * 1.3, q + s * 1.3, p + s], [(0, 1, 2, 3)], pol(1, a))


def boot(k, s=1.0, mat="wood_dark", sole="wood_dark", cuff=None, left=False, h=0.30, flop=0.0):
    """One boot, toe toward -Y, standing on the origin. flop lets the shaft sink to one side."""
    m = -1 if left else 1
    with k.at(scale=(s * m, s, s)):
        rings = [((0.0, -0.045, 0.010), 0.047, 0.152, 0.0), ((0.004, -0.050, 0.050), 0.050, 0.155, 0.0), ((0.002, -0.020, 0.095), 0.046, 0.112, 0.10), ((0.004 * flop, 0.028, 0.150), 0.046, 0.058, 0.10),
                 ((0.05 * flop, 0.036, h - 0.03 - 0.03 * flop), 0.053, 0.060, 0.0), ((0.055 * flop, 0.036, h - 0.006 - 0.03 * flop), 0.060, 0.067, 0.0), ((0.055 * flop, 0.036, h - 0.03 * flop), 0.050, 0.056, 0.0)]
        n, vs = 7, []
        for (x, y, z), a, b, slope in rings:                              # sole, instep, ankle and shaft as rings that lean forward
            for i in range(n):
                t = TAU * i / n
                q = 0.80 if math.sin(t) < -0.5 and b > 0.1 else 1.0
                vs.append(Vector((x + math.cos(t) * a * (0.92 if math.sin(t) > 0 else 1.0), y + math.sin(t) * b * q, z + slope * math.sin(t) * b)))
        fs = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(rings) - 1) for i in range(n)]
        patch(k, mat, vs, fs[:4 * n], grain=Z)
        patch(k, cuff or mat, vs, fs[4 * n:], grain=X, edge=0.6)
        last = vs[-n:]
        k.poly(sole, [Vector((p.x * 1.02, 0.036 + (p.y - 0.036) * 1.02, p.z - 0.012)) for p in last], [tuple(range(n))], X, rnd=0.0)
        base = [Vector((p.x * 1.10, -0.045 + (p.y + 0.045) * 1.06, 0.0)) for p in vs[:n]]
        k.poly(sole, base + [p + Z * 0.018 for p in base], [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)] + [tuple(range(n, 2 * n))], Y, rnd=0.0, edge=0.3)


def boots(k, at=(0, 0, 0), turn=0.0, s=1.0, mat="wood_dark", sole="wood_dark", cuff=None, gap=0.14, fallen=False):
    """A pair of boots, toes toward -Y. fallen: one lies on its side."""
    with k.at(at, (0, 0, turn)):
        with k.at((-gap / 2 * s, 0, 0), (0, 0, 0.12)):
            boot(k, s, mat, sole, cuff, True)
        if fallen:
            with k.at((gap * 0.9 * s, -0.03, 0.055 * s), (0, math.pi / 2 - 0.1, -0.5)):
                boot(k, s, mat, sole, cuff)
        else:
            with k.at((gap / 2 * s, 0.03, 0), (0, 0, -0.22)):
                boot(k, s, mat, sole, cuff, flop=0.4)


def cup(k, mat="clay", r=0.042, h=0.078, drink=None, handle=1, at=(0, 0, 0), turn=0.0, chip=False):
    """Stoneware cup, handle toward +X. chip: a bite out of the rim."""
    with k.at(at, (0, 0, turn)):
        n, prof = 10, [(r * 0.74, 0.0), (r * 1.00, h * 0.24), (r * 1.01, h * 0.6), (r * 1.0, h - 0.004), (r * 0.93, h), (r * 0.86, h - 0.008), (r * 0.84, h * 0.22), (0.0, h * 0.16)]
        vs = []
        for j, (q, z) in enumerate(prof[:-1]):
            for i in range(n):
                dz = -0.016 if chip and j in (3, 4, 5) and i == 7 else 0.0
                vs.append(pol(q, TAU * i / n, z + dz))
        vs.append(Vector((0, 0, prof[-1][1])))
        m = len(prof) - 1
        fs = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(m - 1) for i in range(n)] + [((m - 1) * n + i, (m - 1) * n + (i + 1) % n, len(vs) - 1) for i in range(n)] + [tuple(range(n))[::-1]]
        k.poly(mat, vs, fs, Z, edge=[0.0] * (n * 3) + [0.9] * (n * 2) + [0.0] * (n * (m - 6)) + [0.0] * n + [0.0])
        if drink:
            k.poly(drink, [pol(r * 0.87, TAU * i / n, h * 0.80) for i in range(n)], [tuple(range(n))], X)
        if handle:
            k.tube(mat, [(r * 0.96, 0, h * 0.80), (r * 1.5, 0, h * 0.82), (r * 1.72, 0, h * 0.52), (r * 1.42, 0, h * 0.24), (r * 0.98, 0, h * 0.26)], [0.007, 0.0075, 0.007, 0.0065, 0.006], 4, up=Y, caps=False)


def jug(k, mat="clay", s=1.0, at=(0, 0, 0), turn=0.0, inside=True):
    """Bulbous jug, 0.24 m tall, spout toward -X."""
    with k.at(at, (0, 0, turn), s):
        prof = [(0.055, 0), (0.085, 0.05), (0.088, 0.10), (0.058, 0.165), (0.05, 0.20), (0.062, 0.235), (0.054, 0.232), (0.043, 0.20)]
        k.lathe(mat, prof + ([(0.0, 0.17)] if inside else []), 11, edge=[0.2, 0, 0, 0, 0, 0.9, 0, 0][:len(prof) - (0 if inside else 1)])
        k.tube(mat, [(0.052, 0, 0.215), (0.105, 0, 0.225), (0.125, 0, 0.16), (0.088, 0, 0.09)], [0.010, 0.011, 0.010, 0.008], 5, up=Y, caps=False)
        k.poly(mat, [(-0.040, -0.037, 0.2345), (-0.102, 0, 0.247), (-0.040, 0.037, 0.2345), (-0.043, -0.018, 0.198), (-0.043, 0.018, 0.198), (-0.044, 0, 0.226), (-0.056, 0, 0.196)],
               [(0, 3, 1), (3, 6, 1), (6, 4, 1), (4, 2, 1), (0, 1, 5), (5, 1, 2)], X, edge=[0.0, 0.0, 0.0, 0.0, 0.6, 0.6])                                  # a beak drawn out of the rim
