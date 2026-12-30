"""Building parts shared by buildings.py and landmarks.py.

A Kit collects thousands of small pieces (tiles, stones, planks) in one mesh per material slot. Every piece keeps its
own tint, grain direction and worn-edge faces, which is what swlib.finish() bakes into the vertex colours.

Inside `with k.wall(a, b):` the local frame is x along the wall, z up and -Y toward the viewer, so every window, beam
and stone course is written once and fits any wall. Walls run counter-clockwise seen from above.
"""
import math
import random
from contextlib import contextmanager

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector, noise

import swlib as sw

TAU = math.tau
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
FRONT = Vector((0, -1, 0))

# slots the shared palette does not have: painted wood or plaster, and see-through glass for the lighthouse lantern
sw.PALETTE.update({"paint_teal": "#3F9490", "paint_coral": "#E0694C", "glass_clear": "#CDEBEA"})


# ------------------------------------------------------------------ swlib work-arounds
# swlib bakes and renders col_* children like visible ones: they would darken the shade bake and cover the model.
_bake, _sheet, _mat = sw.bake, sw.sheet_png, sw.mat
FLOOR = {"z": 0.0}  # previews hide foundations below this height; None shows everything (piers, dam)


def is_col(o):
    return o.name.startswith("col_")


def _unbury(o, area=0.04, dark=0.10):
    """Wall corners hidden behind a beam bake black and smear over the whole panel: give them their neighbours' shade."""
    me = o.data
    nl, np_ = len(me.loops), len(me.polygons)
    col, vi, start, total, big = np.zeros(nl * 4, np.float32), np.zeros(nl, np.int32), np.zeros(np_, np.int32), np.zeros(np_, np.int32), np.zeros(np_, np.float32)
    me.color_attributes["Col"].data.foreach_get("color", col)
    me.loops.foreach_get("vertex_index", vi)
    me.polygons.foreach_get("loop_start", start)
    me.polygons.foreach_get("loop_total", total)
    me.polygons.foreach_get("area", big)
    col = col.reshape(-1, 4)
    poly = np.empty(nl, np.int32)
    for p in range(np_):
        poly[start[p]:start[p] + total[p]] = p
    use = big[poly] > area
    for _ in range(3):
        r = col[:, 0]
        bad = use & (r < dark)
        if not bad.any():
            break
        good = use & ~bad
        sp, cp = np.bincount(poly[good], r[good], np_), np.bincount(poly[good], minlength=np_)
        sv, cv = np.bincount(vi[use], sp[poly[use]], len(me.vertices)), np.bincount(vi[use], cp[poly[use]], len(me.vertices))
        fix = bad & (cv[vi] > 0)
        col[fix, 0] = (sv / np.maximum(cv, 1))[vi[fix]] * 0.85
    me.color_attributes["Col"].data.foreach_set("color", col.ravel())


def _bake_visible(objs, *a, **k):
    _bake([o for o in objs if not is_col(o)], *a, **k)
    for o in objs:
        if not is_col(o):
            _unbury(o)
    for o in objs:
        for key in ("rnd", "edge", "sway", "dusk"):
            if is_col(o) and key in o.data.attributes:
                o.data.attributes.remove(o.data.attributes[key])


def _sheet_visible(name, group, objs, views=None, person=True, size=440, out=None):
    shown = [o for o in objs if not is_col(o)]
    for o in objs:
        o.hide_render = is_col(o)
    plane = None
    if FLOOR["z"] is not None and sw.bounds(shown)[0].z < FLOOR["z"] - 1e-3:
        z = FLOOR["z"]
        plane = sw.from_mesh("floor0", [(-80, -80, z), (80, -80, z), (80, 80, z), (-80, 80, z)], [(0, 1, 2, 3)], None)
        gm = bpy.data.materials.new("floor0")
        gm.use_nodes = True
        b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value, b.inputs["Roughness"].default_value = (0.30, 0.36, 0.22, 1), 1.0
        b.inputs["Specular IOR Level"].default_value = 0.0
        plane.data.materials.append(gm)
    _sheet(name, group, shown, views, person, size, out)
    if plane:
        bpy.data.objects.remove(plane, do_unlink=True)


def _mat_glass(name):
    known = bpy.data.materials.get(name)
    m = _mat(name)
    if name == "glass_clear" and not known:
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Alpha"].default_value, b.inputs["Roughness"].default_value = 0.25, 0.08
        m.surface_render_method = "BLENDED"
    return m


sw.bake, sw.sheet_png, sw.mat = _bake_visible, _sheet_visible, _mat_glass


# ------------------------------------------------------------------ small maths
def rr(a, b):
    return random.uniform(a, b)


def lerp(a, b, t):
    return a + (b - a) * t


def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


def smooth(a, b, x):
    t = clamp((x - a) / (b - a))
    return t * t * (3 - 2 * t)


def pol(r, a, z=0.0):
    """Point at radius r and angle a (radians, 0 = +X, counter-clockwise from above)."""
    return Vector((math.cos(a) * r, math.sin(a) * r, z))


def rect(w, h, c=0.02):
    """Chamfered rectangle section as (side, up) points. Odd edges are the chamfers."""
    x, y = w / 2, h / 2
    c = min(c, x * 0.8, y * 0.8)
    return [(-x + c, -y), (x - c, -y), (x, -y + c), (x, y - c), (x - c, y), (-x + c, y), (-x, y - c), (-x, -y + c)]


# ------------------------------------------------------------------ chamfered boxes
_FACES = {"-x": (0, 0, (0, 4, 6, 2)), "+x": (0, 1, (1, 3, 7, 5)), "-y": (1, 0, (0, 1, 5, 4)),
          "+y": (1, 1, (2, 6, 7, 3)), "-z": (2, 0, (0, 2, 3, 1)), "+z": (2, 1, (4, 5, 7, 6))}
_UNIT = [Vector((c & 1, c >> 1 & 1, c >> 2 & 1)) for c in range(8)]
_topo = {}


def _hexa_topology(skip):
    """Faces of a chamfered box as (face, corner) keys, for one set of skipped sides."""
    if skip in _topo:
        return _topo[skip]
    use = [f for f in _FACES if f not in skip]
    pos = {}
    for f in use:
        ax = _FACES[f][0]
        for c in _FACES[f][2]:
            p = _UNIT[c].copy()
            for b in range(3):
                side = "-+"[c >> b & 1] + "xyz"[b]
                if b != ax and side in use:
                    p += (_UNIT[c ^ (1 << b)] - _UNIT[c]) * 0.2
            pos[f, c] = p
    faces, worn = [[(f, c) for c in _FACES[f][2]] for f in use], [0.0] * len(use)

    def put(keys):
        a, b, c = (pos[k] for k in keys[:3])
        mid = sum((pos[k] for k in keys), Vector()) / len(keys)
        if (b - a).cross(c - b).dot(mid - Vector((0.5, 0.5, 0.5))) < 0:
            keys = keys[::-1]
        faces.append(keys)
        worn.append(1.0)

    for i, f in enumerate(use):
        for g in use[i + 1:]:
            if _FACES[f][0] == _FACES[g][0]:
                continue
            c1, c2 = [c for c in range(8) if c in _FACES[f][2] and c in _FACES[g][2]]
            put([(f, c1), (f, c2), (g, c2), (g, c1)])
    for c in range(8):
        fs = [f for f in use if c in _FACES[f][2]]
        if len(fs) == 3:
            put([(f, c) for f in fs])
    keys = sorted(pos)
    index = {k: i for i, k in enumerate(keys)}
    _topo[skip] = (keys, [[index[k] for k in f] for f in faces], worn)
    return _topo[skip]


# ------------------------------------------------------------------ the kit
@contextmanager
def own_dice(*seed):
    """What is built in here throws its own dice, and nothing after it notices."""
    state = random.getstate()
    random.seed(hash(tuple(round(float(q) * 4096) for q in seed)))
    try:
        yield random
    finally:
        random.setstate(state)


class Kit:
    def __init__(self):
        self.bag, self.objs, self.M, self.log, self._seen = {}, [], Matrix.Identity(4), [], 0

    # -------------------------------------------------------------- frames
    @contextmanager
    def at(self, pos=(0, 0, 0), rot=(0, 0, 0), scale=1.0, M=None):
        old = self.M
        if M is None:
            s = Matrix.Scale(scale, 4) if isinstance(scale, (int, float)) else Matrix.Diagonal((*scale, 1))
            M = Matrix.Translation(Vector(pos)) @ Euler(rot).to_matrix().to_4x4() @ s
        self.M = old @ M
        try:
            yield self
        finally:
            self.M = old

    def wall(self, a, b, z=0.0):
        """Wall frame from a to b (x, y): origin at a, x along the wall, -Y out of the house."""
        a, b = Vector((a[0], a[1], z)), Vector((b[0], b[1], z))
        x = (b - a).normalized()
        M = Matrix((x, Z.cross(x), Z)).transposed().to_4x4()
        M.translation = a
        return self.at(M=M)

    def spoke(self, r, a, z=0.0):
        """Frame on a round wall: -Y looks away from the centre at angle a."""
        return self.at(pol(r, a, z), (0, 0, a + math.pi / 2))

    # -------------------------------------------------------------- raw geometry
    def poly(self, mat, verts, faces, grain=(1, 0, 0), rnd=None, edge=0.0, sway=None, convex=False, dusk=None, scale=1.0, uv=None):
        """One piece: its own tint, UV offset and grain. convex=True turns every face away from the middle.
        dusk: how much darker each corner is than its place makes it. scale: of the picture on it. uv: where each corner of
        each face lies on the picture, for pieces whose picture has to follow them (ropes, knitting)."""
        b = self.bag.setdefault(mat, dict(v=[], f=[], uv=[], rnd=[], edge=[], sway=[], dusk=[]))
        b.setdefault("dusk", [0.0] * len(b["v"]))                                                      # homes_a.loaf opens a bag of its own
        base, vs = len(b["v"]), [Vector(p) for p in verts]
        M, g = self.M, Vector(grain).normalized()
        r = random.random() if rnd is None else rnd
        ou, ov = random.random() * 7, random.random() * 7
        k = abs(M.to_3x3().determinant()) ** (1 / 3) * scale
        flip = M.determinant() < 0
        mid = sum(vs, Vector()) / len(vs) if convex else None
        for i, f in enumerate(faces):
            f = list(f)
            n = Vector((0, 0, 0))
            for j, q in zip(f, f[1:] + f[:1]):
                n += vs[j].cross(vs[q])
            if n.length < 1e-10:
                continue
            n.normalize()
            if convex and n.dot(sum((vs[j] for j in f), Vector()) / len(f) - mid) < 0:
                f.reverse()
                n = -n
            t = g - n * g.dot(n)
            if t.length < 0.35:
                o = min((X, Y, Z), key=lambda e: abs(e.dot(n)) + 0.5 * abs(e.dot(g)))
                t = o - n * o.dot(n)
            t.normalize()
            bt = n.cross(t)
            if uv is not None:
                spot = dict(zip(faces[i], uv[i]))
                if flip:
                    f.reverse()
                b["uv"] += [spot[j] for j in f]
                b["f"].append([base + j for j in f])
                b["rnd"].append(r)
                b["edge"].append(edge[i] if isinstance(edge, (list, tuple)) else edge)
                continue
            if flip:
                f.reverse()
            b["uv"] += [(vs[j].dot(t) * k + ou, vs[j].dot(bt) * k + ov) for j in f]
            b["f"].append([base + j for j in f])
            b["rnd"].append(r)
            b["edge"].append(edge[i] if isinstance(edge, (list, tuple)) else edge)
        b["v"] += [M @ p for p in vs]
        b["sway"] += [0.0] * len(vs) if sway is None else list(sway)
        b["dusk"] += [0.0] * len(vs) if dusk is None else list(dusk)

    def pieces(self, made, scale=0.22):
        """What sw.flower() and its like give. The picture of leaves shows a whole bush: on one single leaf only a corner of it is wanted."""
        for mat, vs, fs, kw in made:
            self.poly(mat, vs, fs, X, scale=scale if mat.startswith("leaf_") else 1.0, **kw)

    def add(self, ob):
        """Take a swlib object into the kit, moved by the current frame."""
        ob.matrix_world = self.M @ ob.matrix_world
        self.objs.append(ob)
        return ob

    def tris(self):
        return (sum(len(f) - 2 for b in self.bag.values() for f in b["f"])
                + sum(len(p.vertices) - 2 for o in self.objs for p in o.data.polygons))

    def tally(self, what):
        n = self.tris()
        self.log.append(f"{what}={n - self._seen}")
        self._seen = n

    def deform(self, fn):
        """fn(Vector) -> Vector on every vertex collected so far."""
        for b in self.bag.values():
            b["v"] = [Vector(fn(p)) for p in b["v"]]
        for o in self.objs:
            sw.apply(o)
            sw.deform(o, fn)

    def wobble(self, amount=0.05, freq=0.4, seed=0, keep=None):
        """Slow hand-made lean of the whole building. keep(p) -> 0..1 scales it down, for doors and pivots."""
        off = Vector((seed * 13.7 + 3.1, seed * 5.1, seed * 9.3))

        def fn(p):
            k = amount * (keep(p) if keep else 1.0) * clamp(p.z / 0.6)
            return p + noise.noise_vector(p * freq + off) * k
        self.deform(fn)

    def parts(self):
        out = list(self.objs)
        for mat, b in self.bag.items():
            ob = sw.from_mesh(mat, b["v"], b["f"], mat, b["uv"])
            for key in ("rnd", "edge", "sway"):
                a = ob.data.attributes[key]
                a.data.foreach_set("value", np.array(b[key], dtype=np.float32))
            if any(b.get("dusk", ())):
                ob.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(b["dusk"], dtype=np.float32))
            out.append(ob)
        return out

    # -------------------------------------------------------------- pieces
    def hexa(self, mat, c, bev=0.02, skip=(), grain=(1, 0, 0), rnd=None, worn=1.0, sway=None, flat=()):
        """Chamfered block from 8 corners, corner index = x + 2y + 4z. skip: hidden sides such as ('+y',), flat: sides
        kept as one plain face without chamfers."""
        c = [Vector(p) for p in c]
        skip = tuple(skip) + tuple(flat)
        keys, faces, edge = _hexa_topology(tuple(sorted(skip)))
        vs = []
        for f, i in keys:
            p = c[i].copy()
            for b in range(3):
                if b != _FACES[f][0] and "-+"[i >> b & 1] + "xyz"[b] not in skip:
                    d = c[i ^ (1 << b)] - c[i]
                    p += d * min(bev / max(d.length, 1e-6), 0.45)
            vs.append(p)
        faces, edge = list(faces), [e * worn for e in edge]
        at = {key: i for i, key in enumerate(keys)}
        for f in flat:
            loop, ring = _FACES[f][2], []
            for i in range(4):
                for j in (loop[i - 1], loop[(i + 1) % 4]):
                    side = next((g for g in _FACES if g != f and loop[i] in _FACES[g][2] and j in _FACES[g][2]), None)
                    if (side, loop[i]) in at:
                        ring.append(at[side, loop[i]])
            faces.append(ring)
            edge.append(0.0)
        self.poly(mat, vs, faces, grain, rnd, edge, None if sway is None else [sway(v) for v in vs])

    def box(self, mat, size, at=(0, 0, 0), rot=(0, 0, 0), bev=0.02, skip=(), taper=1.0, base=False, jit=0.0, grain=None, rnd=None, worn=1.0, flat=()):
        x, y, z = (s / 2 for s in size)
        o = z if base else 0
        c = []
        for i in range(8):
            t = taper if i & 4 else 1.0
            c.append(Vector(((x if i & 1 else -x) * t, (y if i & 2 else -y) * t, (z if i & 4 else -z) + o))
                     + Vector((rr(-jit, jit), rr(-jit, jit), rr(-jit, jit))))
        if grain is None:
            grain = [(1, 0, 0), (0, 1, 0), (0, 0, 1)][int(np.argmax(size))]
        with self.at(at, rot):
            self.hexa(mat, c, bev, skip, grain, rnd, worn, flat=flat)

    def plate(self, mat, pts, n, h, bev=0.02, sides=True, grain=(1, 0, 0), rnd=None, worn=1.0, dome=0.0, back=False):
        """Raised convex tile, stone or board on a surface: outline pts counter-clockwise seen from outside, open back
        unless back=True. sides=False slopes the chamfer straight down to the outline (a pillow stone)."""
        pts, n, k = [Vector(p) for p in pts], Vector(n).normalized(), len(pts)
        if back:
            self.poly(mat, pts, [tuple(range(k))[::-1]], grain, rnd)
        top = []
        for i in range(k):
            a, b = pts[i - 1] - pts[i], pts[(i + 1) % k] - pts[i]
            la, lb = a.length, b.length
            a, b = a / max(la, 1e-6), b / max(lb, 1e-6)
            s, u, v = a.cross(b).length, min(bev, lb * 0.45), min(bev, la * 0.45)
            if s < 0.5:                                                    # nearly straight corner: move straight inwards
                u = v = min(u, v)
            top.append(pts[i] + (a * u + b * v) / max(s, 0.35) + n * h)
        rings = [pts, [p + n * (h - bev * 0.8) for p in pts], top] if sides else [pts, top]
        vs = [p for r in rings for p in r]
        faces, edge = [], []
        for j in range(len(rings) - 1):
            for i in range(k):
                i2 = (i + 1) % k
                faces.append((j * k + i, j * k + i2, (j + 1) * k + i2, (j + 1) * k + i))
                edge.append(worn if j == len(rings) - 2 else 0.0)
        o = (len(rings) - 1) * k
        if dome:
            vs.append(sum(top, Vector()) / k + n * dome)
            faces += [(o + i, o + (i + 1) % k, len(vs) - 1) for i in range(k)]
            edge += [0.0] * k
        else:
            faces.append(tuple(range(o, o + k)))
            edge.append(0.0)
        self.poly(mat, vs, faces, grain, rnd, edge)

    def wplate(self, mat, x0, x1, z0, z1, d=0.08, bev=0.02, y=0.0, jit=0.0, sides=True, grain=None, rnd=None, worn=1.0, back=False):
        """Rectangular plate on a wall frame, front face at y - d. back=True closes it for loose boards."""
        j = lambda: rr(-jit, jit)
        pts = [(x0 + j(), y, z0 + j()), (x1 + j(), y, z0 + j()), (x1 + j(), y, z1 + j()), (x0 + j(), y, z1 + j())]
        if back:
            self.poly(mat, pts, [(3, 2, 1, 0)], (0, 0, 1), rnd)
        self.plate(mat, pts, FRONT, d, bev, sides, grain or ((1, 0, 0) if x1 - x0 > z1 - z0 else (0, 0, 1)), rnd, worn)

    def sweep(self, mat, pts, sect, up=(0, 0, 1), scale=None, caps=True, closed=False, open_back=False, chamfers=True, rnd=None, sway=None, worn=1.0, grain=None):
        """Carry a section of (side, up) points along a path. up: one vector or one per point. open_back leaves out the
        face between the last and first section point."""
        pts = [Vector(p) for p in pts]
        n, m = len(pts), len(sect)
        ups = [Vector(u) for u in up] if isinstance(up, list) else [Vector(up)] * n
        vs, sw_, dist = [], [], 0.0
        for i, p in enumerate(pts):
            t = pts[(i + 1) % n] - pts[i - 1] if closed else pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
            t.normalize()
            s = t.cross(ups[i]).normalized()
            u = s.cross(t)
            k = scale[i] if scale else 1.0
            ka, kb = k if isinstance(k, (tuple, list)) else (k, k)
            vs += [p + s * a * ka + u * b * kb for a, b in sect]
            sw_ += [sway(i / (n - 1))] * m if sway else [0.0] * m
        faces, edge = [], []
        for i in range(n if closed else n - 1):
            a, b = i * m, (i + 1) % n * m
            for k in range(m - 1 if open_back else m):
                k2 = (k + 1) % m
                faces.append((a + k, b + k, b + k2, a + k2))
                edge.append(worn if chamfers and k % 2 else 0.0)
        if caps and not closed:
            faces += [tuple(range(m)), tuple(range((n - 1) * m, n * m))[::-1]]
            edge += [0.0, 0.0]
        self.poly(mat, vs, faces, grain or (pts[-1] - pts[0] if (pts[-1] - pts[0]).length > 1e-3 else X), rnd, edge, sw_ if sway else None)

    def beam(self, mat, a, b, w=0.2, h=None, up=None, n=1, c=0.025, bow=0.0, wob=0.0, taper=1.0, ends=0.0, caps=True, rnd=None):
        """Free timber from a to b. ends > 0 rounds off both end grains by that much."""
        a, b, h = Vector(a), Vector(b), h or w
        t = (b - a).normalized()
        up = Vector(up) if up else (Z if abs(t.z) < 0.9 else Y)
        s = t.cross(up).normalized()
        u = s.cross(t)
        fr = [i / n for i in range(n + 1)]
        sc = [lerp(1.0, taper, f) for f in fr]
        if ends:
            e = min(ends / (b - a).length, 0.3)
            k = 1 - 2 * ends * 0.8 / max(w, h)
            fr = [0.0, e] + fr[1:-1] + [1 - e, 1.0]
            sc = [k] + [lerp(1.0, taper, f) for f in fr[1:-1]] + [k * taper]
        pts = []
        for f in fr:
            j = Vector((0, 0, 0)) if f in (0.0, 1.0) else s * rr(-wob, wob) + u * rr(-wob, wob)
            pts.append(a.lerp(b, f) + u * bow * 4 * f * (1 - f) + j)
        self.sweep(mat, pts, rect(w, h, c), u, sc, caps, rnd=rnd)

    def bar(self, mat, pts, w, h=None, up=(0, 0, 1), caps=True, closed=False, worn=0.0, sway=None):
        """Cheap square-edged batten along two or more points, for the many small sticks."""
        w, h = w / 2, (h or w) / 2
        self.sweep(mat, pts, [(-w, -h), (w, -h), (w, h), (-w, h)], up, None, caps, closed, chamfers=False, sway=sway)

    def wbeam(self, mat, p, q, w=0.18, d=0.07, n=2, c=0.022, y=0.0, bow=0.0, wob=0.008, caps=True, rnd=None):
        """Timber lying on a wall frame from p to q, both (x, z). Open at the back."""
        a, b = Vector((p[0], y, p[1])), Vector((q[0], y, q[1]))
        s = (b - a).normalized().cross(FRONT)
        pts = []
        for i in range(n + 1):
            f = i / n
            pts.append(a.lerp(b, f) + s * (bow * 4 * f * (1 - f) + (rr(-wob, wob) if 0 < i < n else 0)))
        x = w / 2
        self.sweep(mat, pts, [(x, 0), (x, d - c), (x - c, d), (-x + c, d), (-x, d - c), (-x, 0)], FRONT, None, caps, open_back=True, rnd=rnd)

    def grid(self, mat, f, nu, nv, grain=(1, 0, 0), flip=False, rnd=None, sway=None, hole=None, edge=0.0):
        """Surface f(u, v) with u, v in 0..1. With u to the right and v up it faces the viewer."""
        vs = [f(i / nu, j / nv) for j in range(nv + 1) for i in range(nu + 1)]
        fs = []
        for j in range(nv):
            for i in range(nu):
                if hole and hole(i, j):
                    continue
                a = j * (nu + 1) + i
                q = (a, a + 1, a + nu + 2, a + nu + 1)
                fs.append(q[::-1] if flip else q)
        s = [sway(i / nu, j / nv) for j in range(nv + 1) for i in range(nu + 1)] if sway else None
        self.poly(mat, vs, fs, grain, rnd, edge, s)

    def panel(self, mat, xs, z0, top, nz=4, hole=None, y=0.0, bulge=0.025, seed=0, rnd=None):
        """Plaster skin of one wall frame. xs: columns, top(x): height, hole: (x0, x1, z1) door opening from the floor."""
        zs = []
        for x in xs:
            zt = top(x) if callable(top) else top
            if hole:
                n1 = max(2, round(nz * 0.7))
                zs.append([lerp(z0, hole[2], j / n1) for j in range(n1 + 1)] + [lerp(hole[2], zt, (j + 1) / 2) for j in range(2)])
            else:
                zs.append([lerp(z0, zt, j / nz) for j in range(nz + 1)])
        n1 = max(2, round(nz * 0.7)) if hole else 0
        vs, fs, rows = [], [], len(zs[0])
        for i, x in enumerate(xs):
            for z in zs[i]:
                e = min(clamp((x - xs[0]) / 0.3), clamp((xs[-1] - x) / 0.3))
                if hole:
                    e *= clamp(max(hole[0] - x, x - hole[1], z - hole[2]) / 0.4)
                vs.append((x, y - bulge * e * (0.6 + noise.noise(Vector((x * 0.8 + seed, z * 0.8, seed * 3.3)))), z))
        for i in range(len(xs) - 1):
            for j in range(rows - 1):
                if hole and j < n1 and xs[i] >= hole[0] - 1e-4 and xs[i + 1] <= hole[1] + 1e-4:
                    continue
                a = i * rows + j
                fs.append((a, a + rows, a + rows + 1, a + 1))
        self.poly(mat, vs, fs, X, rnd)

    def lathe(self, mat, prof, sides=12, at=(0, 0, 0), rot=(0, 0, 0), a0=0.0, a1=TAU, rnd=None, edge=0.0, grain=(0, 0, 1), sway=None, wob=0.0):
        """Spin (radius, z) points, listed bottom to top on the outside. edge: number or one per profile segment."""
        full = abs(a1 - a0 - TAU) < 1e-4
        cols = sides if full else sides + 1
        vs, idx, fs, ed = [], [], [], []
        for r, z in prof:
            if r < 1e-5:
                idx.append([len(vs)] * cols)
                vs.append(Vector((0, 0, z)))
            else:
                idx.append(list(range(len(vs), len(vs) + cols)))
                for i in range(cols):
                    a = lerp(a0, a1, i / sides)
                    k = 1 + wob * noise.noise(Vector((math.cos(a) * 1.7, math.sin(a) * 1.7, z * 1.3)))
                    vs.append(pol(r * k, a, z))
        for j in range(len(prof) - 1):
            lo, hi = idx[j], idx[j + 1]
            for i in range(sides):
                i2 = (i + 1) % cols
                f = [lo[i], lo[i2], hi[i2], hi[i]]
                f = [v for q, v in enumerate(f) if v != f[q - 1]]
                if len(f) > 2:
                    fs.append(f)
                    ed.append(edge[j] if isinstance(edge, (list, tuple)) else edge)
        with self.at(at, rot):
            self.poly(mat, vs, fs, grain, rnd, ed, [sway(v) for v in vs] if sway else None)

    def ball(self, mat, r, at=(0, 0, 0), rot=(0, 0, 0), sides=8, rings=5, rnd=None, wob=0.0):
        r = (r, r, r) if isinstance(r, (int, float)) else r
        prof = [(math.sin(math.pi * j / rings), -math.cos(math.pi * j / rings)) for j in range(rings + 1)]
        prof[0], prof[-1] = (0, -1), (0, 1)
        with self.at(at, rot, r):
            self.lathe(mat, prof, sides, rnd=rnd, wob=wob)

    def laid(self, pts, r, sides=6, caps=True, sway=None, closed=False, rnd=None, up=None, relief=0.0, strands=3, lay=2.2, mat="rope"):
        """A laid rope: its strands wind round it the way the picture of a twisted rope shows them, with no seam (nine grooves of
        that picture cross its width, thirteen its height). relief: how far the strands stand out, for ropes seen from close by; the
        path then needs a point every 0.7 r, see `line`. lay: from one strand to the next, in radii."""
        pts = [Vector(p) for p in pts]
        n, r = len(pts), r if isinstance(r, list) else [r] * len(pts)
        go = [(pts[(i + 1) % n] - pts[i - 1] if closed else pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
        side = up.cross(go[0]) if up is not None and up.cross(go[0]).length > 0.1 else go[0].orthogonal()
        side.normalize()
        runs = [0.0]
        for a, b in zip(pts, pts[1:] + (pts[:1] if closed else [])):
            runs.append(runs[-1] + (b - a).length)
        turns = runs[n if closed else n - 1] / (lay * max(sum(r) / n, 1e-6))
        if closed:
            turns = max(round(turns), 1)
        whole = max(runs[n if closed else n - 1], 1e-6)
        vs, sw_, spin = [], [], []
        for i in range(n):
            if i:
                side = (go[i - 1].rotation_difference(go[i]) @ side).normalized()
            if closed and up is not None:
                side = up.cross(go[i]).normalized()
            other, far = go[i].cross(side), turns * runs[i] / whole
            spin.append(far)
            for j in range(sides):
                a = TAU * j / sides + (TAU * far / strands if relief else 0.0)
                q = r[i] * (1 + relief * math.cos(TAU * strands * j / sides) if relief else 1.0)
                vs.append(pts[i] + (side * math.cos(a) + other * math.sin(a)) * q)
            sw_ += [sway(i / max(n - 1, 1)) if sway else 0.0] * sides
        faces, uv = [], []

        def spot(i, j):                                                    # j may be one more than there are sides: the picture runs on
            far = spin[i] if i < n else turns
            across = strands * j / sides + 0.5                             # half way from groove to groove at the first corner
            return (far / 63.0, ((far if relief else 0.0) - across) / 91.0)
        for i in range(n if closed else n - 1):
            a, b = i * sides, (i + 1) % n * sides
            for j in range(sides):
                j2 = (j + 1) % sides
                faces.append((a + j, a + j2, b + j2, b + j))
                uv.append((spot(i, j), spot(i, j + 1), spot(i + 1, j + 1), spot(i + 1, j)))
        if caps and not closed:
            for i in (0, n - 1):
                ring = [i * sides + j for j in range(sides)]
                faces.append(tuple(ring[::-1] if i == 0 else ring))
                dots = [(math.cos(TAU * j / sides) * 0.004, math.sin(TAU * j / sides) * 0.004) for j in range(sides)]
                uv.append(tuple(dots[::-1] if i == 0 else dots))
        self.poly(mat, vs, faces, X, rnd, 0.0, sw_ if sway else None, uv=uv)

    def tube(self, mat, pts, r, sides=6, caps=True, sway=None, closed=False, rnd=None, up=None, plain=False):
        """plain: a rope nobody sees (a solid) needs no strands."""
        if mat == "rope" and sides > 3 and not plain:
            thick = max(r) if isinstance(r, list) else r
            return self.laid(pts, r, max(sides, 6 if thick >= 0.03 else 5), caps, sway, closed, rnd, None if up is None else Vector(up))
        sect = [(math.cos(TAU * i / sides), math.sin(TAU * i / sides)) for i in range(sides)]
        pts = [Vector(p) for p in pts]
        if up is None:
            d = (pts[-1] - pts[0]) if not closed else (pts[1] - pts[0]).cross(pts[2] - pts[1])
            up = min((X, Y, Z), key=lambda e: abs(e.dot(d.normalized()))) if not closed else d
        self.sweep(mat, pts, sect, up, r if isinstance(r, list) else [r] * len(pts), caps, closed, chamfers=False, sway=sway, rnd=rnd)

    def ring(self, mat, R, r, at=(0, 0, 0), rot=(0, 0, 0), n=10, sides=5):
        with self.at(at, rot):
            self.tube(mat, [pol(R, TAU * i / n) for i in range(n)], r, sides, closed=True, up=Z)

    # -------------------------------------------------------------- plants
    def leaf(self, mat, at, d, up, l, w, sway=(0.1, 0.8)):
        at, d = Vector(at), Vector(d).normalized()
        s = d.cross(Vector(up))
        s = s.normalized() if s.length > 1e-3 else d.orthogonal().normalized()
        n = s.cross(d)
        vs = [at, at + d * l * 0.45 + s * w / 2, at + d * l - n * l * 0.18, at + d * l * 0.45 - s * w / 2, at + d * l * 0.42 + n * w * 0.28]
        a, b = sway
        self.poly(mat, vs, [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)] + ([] if mat.startswith(("leaf_", "petal_")) else [(0, 3, 2, 1)]), d, edge=[0.3, 0.6, 0.6, 0.3, 0], sway=[a, (a + b) / 2, b, (a + b) / 2, a],
                  scale=0.25 if mat == "leaf_prop" else 1.0)                      # the picture shows a whole bush: on one single leaf only a corner of it is wanted

    def bloom(self, mat, at, n, r, eye="petal_gold", sway=0.6, petals=5, calyx=False):
        """Small open flower that looks toward n. Throws seven dice, as it always did: whatever is built after it stays where it was."""
        dice = [random.random() for _ in range(7)]
        with own_dice(*dice):
            self.pieces(sw.flower(at, n, r, random, mat, eye, petals, sway=sway, calyx=calyx, tint=dice[1]))


# ------------------------------------------------------------------ the wind curl, Stillwind's own ornament
def spiral(size, turns=1.35, n=16, stem=0.35, tight=0.22):
    """(x, z) points: a stem rising from the origin that curls over to +x and rolls up."""
    R = size * 0.32
    pts = [(0.0, 0.0), (-0.02 * size, size * stem * 0.55)]
    for i in range(n + 1):
        f = i / n
        a = math.pi - f * turns * TAU
        r = R * lerp(1.0, tight, f ** 0.85)
        pts.append((R * lerp(1.0, 0.94, f) + r * math.cos(a) - 0.02 * size, size * stem + R * 0.1 * f + r * math.sin(a)))
    return pts


def curl(k, mat, size=0.6, w=0.09, d=0.08, turns=1.35, n=13, stem=0.35, flat=False):
    """Carved spiral standing in the XZ plane, foot at the origin."""
    p = spiral(size, turns, n, stem)
    pts = [Vector((x, 0, z)) for x, z in p]
    m = len(pts)
    sc = [(lerp(1.0, 0.6, i / (m - 1)), 1.0) for i in range(m)]
    s = [(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)]
    if not flat:
        s = [(-w * 0.5, -d * 0.28), (0, -d * 0.5), (w * 0.5, -d * 0.28), (w * 0.5, d * 0.28), (0, d * 0.5), (-w * 0.5, d * 0.28)]
    k.sweep(mat, pts, s, Y, sc, chamfers=False)


# ------------------------------------------------------------------ roofs
class Gable:
    """Sway-backed gable roof skin. Ridge along X above y = 0; side 0 falls toward -Y, side 1 toward +Y."""

    def __init__(self, L, half, over, ridge, wall_z, flare=0.5, sag=0.16, prow=0.18, wob=0.05, seed=0, brow=None, slide=None):
        """brow: (side, u, width, height) lifts the eave in a soft arch, over a door for instance.
        slide: (side, run, slope) carries one slope past the wall line at a gentler pitch, over a porch."""
        self.L, self.half, self.over, self.sag, self.prow, self.wob, self.seed, self.brow = L, half, over, sag, prow, wob, seed, brow
        self.tab = []
        for side in (0, 1):
            run = slide[1] if slide and slide[0] == side else over
            s = np.linspace(0, half + run, 81)
            if run != over:
                t = np.clip((s - half + 0.35) / 0.7, 0, 1)
                steep = (ridge - wall_z) / half
                dz = steep + (slide[2] - steep) * t * t * (3 - 2 * t)
            else:
                t = np.clip((s - half + 0.9) / (over + 0.9), 0, 1)
                dz = 1 - flare * t * t * (3 - 2 * t)
            drop = np.concatenate([[0], np.cumsum((dz[1:] + dz[:-1]) / 2 * np.diff(s))])
            z = ridge - drop * (ridge - wall_z) / np.interp(half, s, drop)
            a = np.concatenate([[0], np.cumsum(np.hypot(np.diff(s), np.diff(z)))])
            self.tab.append((s, z, a))
        self.Vs = [float(t[2][-1]) for t in self.tab]
        self.V = self.Vs[0]

    def v_at(self, side, y):
        """Slope distance of the point y metres out from the ridge."""
        return float(np.interp(y, self.tab[side][0], self.tab[side][2]))

    def p(self, side, u, v, h=0.0):
        """Point u metres along the ridge from its middle, v metres down the slope, h metres off the skin."""
        S, H, A = self.tab[side]
        V = self.Vs[side]
        t = clamp(v, 0.05, V - 0.05)
        ds = float(np.interp(t + 0.05, A, S) - np.interp(t - 0.05, A, S))
        dz = float(np.interp(t + 0.05, A, H) - np.interp(t - 0.05, A, H))
        q, on = math.hypot(ds, dz), clamp(v, 0, V)
        s = float(np.interp(on, A, S)) + (v - on) * ds / q
        z = float(np.interp(on, A, H)) + (v - on) * dz / q
        g, f = (1 if side else -1), v / V
        x = u * (1 + self.prow * (1 - f) / (self.L / 2))
        z -= self.sag * (1 - (2 * u / self.L) ** 2) * (1 - 0.6 * f)
        z += self.wob * noise.noise(Vector((u * 0.55 + self.seed, v * 0.55 + side * 7.7, self.seed * 1.7)))
        if self.brow and self.brow[0] == side:
            z += self.brow[3] * math.exp(-((u - self.brow[1]) / self.brow[2]) ** 2) * smooth(0.45, 1.0, f)
        return Vector((x, g * (s - dz / q * h), z + ds / q * h))

    def under(self, x, y, t=0.1):
        """Height of the roof's underside above (x, y), for wall tops."""
        side = 1 if y > 0 else 0
        return self.p(side, x, self.v_at(side, abs(y))).z - t


def tile(k, mat, P, u0, u1, low, L, th, rnd=None, round_=0.3, crown=0.02, lift=0.0, turn=0.0, left=False, right=False, bottom=False):
    """One chunky clay tile. P(u, v, h) is the roof skin, `low` the v of its lower lip. left/right close the side that
    shows at a gable end, bottom closes the underside where the eave row hangs over."""
    w, um = (u1 - u0) / 2, (u0 + u1) / 2
    c = min(round_ * w * 2, L * 0.4)
    ca, sa = math.cos(turn), math.sin(turn)

    def at(s, t, h):
        x, y = s * w, t - L
        return P(um + x * ca - y * sa, low + x * sa + y * ca, h)
    H = lambda t: 0.012 + (th * 1.05 + lift) * t / L
    out = [(-1, 0), (0, 0), (1, 0), (1, L - c), (0.52, L), (-0.52, L), (-1, L - c)]
    vs = [at(s, t, H(t) + th + crown * (1 - 0.75 * abs(s) if t else 1 - abs(s))) for s, t in out]
    vs += [at(s * 1.012, t + (0.012 if t > L * 0.5 else 0), -0.012 if abs(s) == 1 and (left or right) and not bottom else H(t) - 0.012) for s, t in out]
    faces = [(0, 6, 5, 1), (1, 5, 4), (1, 4, 3, 2)] + [(i, i + 1, i + 8, i + 7) for i in range(3, 6)]
    edge = [0.0] * 3 + [0.55] * 3
    if right:
        faces.append((2, 3, 10, 9))
    if left:
        faces.append((6, 0, 7, 13))
    if bottom:
        faces += [(8, 12, 13, 7), (8, 11, 12), (9, 10, 11, 8)]
    k.poly(mat, vs, faces, P(um, low, 0) - P(um, low - L, 0), rnd, edge + [0.0] * (len(faces) - 6))


def tile_field(k, mat, P, V, half, w=0.55, e=0.48, th=0.055, over=0.08, skip=None, alt=None, crown=0.022, round_=0.28, slip=0.02, close=True, top=0.0, eave=True):
    """Rows of tiles from the eave (v = V) up to v = top. half: number or fn(v) for the half width of the row.
    skip(Vector) -> True drops tiles that would sit inside another roof. alt: (slot, share) for odd coloured tiles."""
    rows = max(1, round((V - top) / e))
    e = (V - top) / rows
    L = e * 1.42
    skin = P
    for r in range(rows):
        low = V + over - r * e
        hw = half(low - e * 0.5) if callable(half) else half
        if callable(half):
            P = lambda u, v, h, hw=hw: skin(u * half(v) / hw, v, h)
        n = max(1, round(2 * hw / w))
        tw = 2 * hw / n
        cuts = [-hw + i * tw for i in range(n + 1)]
        if r % 2:
            cuts = [-hw] + [-hw + tw * (i + 0.5) for i in range(n)] + [hw]
        for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
            mid = P((a + b) / 2, low - e * 0.45, 0.0)
            if skip and skip(k.M @ mid):
                continue
            g = rr(0.004, 0.012)
            m = alt[0] if alt and random.random() < alt[1] else mat
            drop = rr(-0.018, 0.018) + (rr(0.03, 0.08) if random.random() < slip else 0)
            tile(k, m, P, a + g, b - g, low + drop, min(L, low + drop - 0.005), th * rr(0.88, 1.14), None, round_, crown, rr(-0.004, 0.014),
                 random.gauss(0, 0.018), (close and i == 0) or (eave and r == 0), (close and i == len(cuts) - 2) or (eave and r == 0), eave and r == 0)


def round_tiles(k, mat, S, V, radius, w=0.6, e=0.55, th=0.06, top=0.0, skip=None, alt=None, round_=0.3, crown=0.03, over=0.08):
    """Tiles or shingles on a round roof. S(a, v, h): skin at angle a, v metres down from the tip. radius(v): its radius."""
    rows = max(1, round((V - top) / e))
    e = (V - top) / rows
    for r in range(rows):
        low = V + over - r * e
        q = max(radius(low - e * 0.4), 0.05)
        n = max(5, round(TAU * q / w))
        for i in range(n):
            a = (i + 0.5 * (r % 2)) * TAU / n
            if skip and skip(k.M @ S(a + math.pi / n, low - e * 0.45, 0)):
                continue
            m = alt[0] if alt and random.random() < alt[1] else mat
            tile(k, m, lambda u, v, h: S(u / q, v, h), a * q + 0.006, (a + TAU / n) * q - 0.006, low + rr(-0.018, 0.018), min(e * 1.42, low - 0.01), th * rr(0.88, 1.14), None,
                 round_, crown, rr(-0.004, 0.014), random.gauss(0, 0.012), r == 0, r == 0, r == 0)


def roof_deck(k, P, V, half, nu=5, nv=6, t=0.10, top="wood_dark", under="plank", ends=True, sink=0.045):
    """The boards the tiles lie on: top skin, underside and the edges between. The skin sinks a little so that its
    coarse grid never pokes through the tiles; rows crowd toward the eave, where the roof flares."""
    hw = half if callable(half) else (lambda v: half)
    row = lambda v: V * (1 - v ** 1.5)
    f = lambda h: (lambda u, v: P((u * 2 - 1) * hw(row(v)), row(v), h - (sink if h == 0 and 0 < v < 1 else 0)))
    k.grid(top, f(0.0), nu, nv)
    k.grid(under, f(-t), nu, nv, flip=True)
    k.grid(under, lambda u, v: P((u * 2 - 1) * hw(V), V, -t * (1 - v)), nu, 1)
    if ends:
        for s in (-1, 1):
            k.grid(under, lambda u, v: P(s * hw(row(u)), row(u), -t * (1 - v)), nv, 1, flip=s < 0)


def ridge_caps(k, mat, pts, r=0.17, n=None, w=0.64, up=None, th=0.05):
    """Half-round tiles lapped along a ridge or hip."""
    pts = [Vector(p) for p in pts]
    d = [0.0]
    for a, b in zip(pts, pts[1:]):
        d.append(d[-1] + (b - a).length)
    n = n or max(2, round(d[-1] / w))

    def on(x):
        x = clamp(x, 0, d[-1])
        i = min(max(int(np.searchsorted(d, x)) - 1, 0), len(pts) - 2)
        return pts[i].lerp(pts[i + 1], (x - d[i]) / (d[i + 1] - d[i]))
    step = d[-1] / n
    for i in range(n):
        a, b = on(i * step), on((i + 1.22) * step)
        t = (b - a).normalized()
        u = Vector(up(a) if callable(up) else (up or Z))
        s = t.cross(u).normalized()
        u = s.cross(t)
        a, b = a + s * rr(-0.012, 0.012), b + s * rr(-0.012, 0.012)
        k0, k1 = r * rr(0.92, 1.0), r * rr(1.2, 1.3)
        arc = [(math.cos(q), math.sin(q)) for q in (math.radians(x) for x in (-24, 20, 65, 115, 160, 204))]
        ra = [a + (s * x + u * y) * k0 for x, y in arc]
        rb = [b + (s * x + u * y) * k1 for x, y in arc]
        rc = [b + (s * x + u * y) * (k1 - th) - t * 0.01 for x, y in arc]
        faces = [(j, 6 + j, 7 + j, 1 + j) for j in range(5)] + [(6 + j, 12 + j, 13 + j, 7 + j) for j in range(5)]
        faces.append(tuple(range(17, 11, -1)))
        if i == 0:
            faces.append((0, 1, 2, 3, 4, 5))
        k.poly(mat, ra + rb + rc, faces, t, edge=[0] * 5 + [0.6] * 5 + [0, 0])


def roof_side(k, G, side, mat, w=0.55, e=0.48, th=0.055, u0=None, u1=None, V=None, top=0.0, rafters=0.85, skip=None, alt=None, deck=(5, 6), eave=True, trim=None):
    """Tiles, boards and rafter tails on one slope of a Gable, or on the part between u0 and u1, top and V.
    trim(v) -> (u0, u1) cuts the boards along a valley; use skip for the tiles there."""
    H, V, g = G.L / 2, V or G.Vs[side], 1 if side == 0 else -1
    u0, u1 = -H if u0 is None else u0, H if u1 is None else u1
    m, half = (u0 + u1) / 2, (u1 - u0) / 2
    tile_field(k, mat, lambda u, v, h: G.p(side, m + g * u, v, h), V, half, w, e, th, skip=skip, alt=alt, top=top, eave=eave)
    lim = trim or (lambda v: (u0, u1))
    mid = lambda v: sum(lim(top + v)) / 2
    roof_deck(k, lambda u, v, h: G.p(side, mid(v) + g * u, top + v, h), V - top, lambda v: (lim(top + v)[1] - lim(top + v)[0]) / 2,
              9 if G.brow and G.brow[0] == side else deck[0], deck[1])
    if rafters:
        a0, a1 = lim(V)
        n = max(1, round((a1 - a0 - 0.7) / rafters))
        va, vb = G.v_at(side, G.half - 0.12), V - 0.1
        for i in range(n + 1):
            u = lerp(a0 + 0.32, a1 - 0.32, i / n)
            a, b = G.p(side, u, va, -0.15), G.p(side, u, vb, -0.145)
            k.sweep("wood_dark", [a, b], [(-0.055, 0.07), (-0.055, -0.07), (0.055, -0.07), (0.055, 0.07)], Z, open_back=True, chamfers=False)


def barge(k, G, side, end, v0=0.0, v1=None, mat="wood"):
    """Gable board along the edge of one slope. end: -1 or +1 along the ridge."""
    pts, ups, V, H = [], [], v1 or G.Vs[side] + 0.05, G.L / 2
    for i in range(7):
        v = max(lerp(v0 - 0.02, V, i / 6), 0)
        p = G.p(side, end * H, v, 0)
        n = G.p(side, end * H, v, 1) - p
        pts.append(p - n * 0.09 + X * end * 0.045)
        ups.append(n)
    k.sweep(mat, pts, [(-0.043, 0.135), (-0.043, -0.11), (-0.018, -0.135), (0.018, -0.135), (0.043, -0.11), (0.043, 0.135)], ups)


def finial(k, G, end, size, mat="wood"):
    """Wind curl rising from the end of a ridge."""
    with k.at(G.p(0, end * G.L / 2, 0, 0) + X * end * 0.03 - Z * 0.1, (0, end * 0.55, 0), (-end, 1, 1)):
        curl(k, mat, size, 0.13, 0.13, n=11)


class Hip:
    """Many-sided roof with curved slopes and lifted corners. prof: (apothem, z) from the tip to the eave.
    p(i, u, v, h): u metres along side i, v metres down from the tip, h off the skin."""

    def __init__(self, n, prof, phase=-math.pi / 2, lift=0.0, wob=0.03, seed=0):
        self.n, self.phase, self.lift, self.wob, self.seed, self.tan = n, phase, lift, wob, seed, math.tan(math.pi / n)
        a, z = np.array([p[0] for p in prof], float), np.array([p[1] for p in prof], float)
        t = np.concatenate([[0], np.cumsum(np.hypot(np.diff(a), np.diff(z)))])
        self.V, self.t, self.a, self.z = float(t[-1]), t, a, z

    def _on(self, tab, v):
        """Smooth profile: a few averaged samples round off the corners of the polyline."""
        v = clamp(v, 0, self.V)
        q = min(0.22, v, self.V - v)
        return float(np.mean([np.interp(v + q * o, self.t, tab) for o in (-1, -0.5, 0, 0.5, 1)]))

    def half(self, v):
        return max(self._on(self.a, v) * self.tan, 0.02) + max(v - self.V, 0) * self.tan * 0.8

    def p(self, i, u, v, h=0.0):
        t = clamp(v, 0.05, self.V - 0.05)
        da, dz = self._on(self.a, t + 0.05) - self._on(self.a, t - 0.05), self._on(self.z, t + 0.05) - self._on(self.z, t - 0.05)
        q, o = math.hypot(da, dz), v - clamp(v, 0, self.V)
        ap, z = self._on(self.a, v) + o * da / q, self._on(self.z, v) + o * dz / q
        g = self.phase + TAU * i / self.n
        m, s = pol(1, g), pol(1, g + math.pi / 2)
        e = clamp(abs(u) / max(self.half(v), 0.05), 0, 1.1)
        f = smooth(0.35, 1.0, v / self.V)
        z += self.lift * e ** 3 * f
        w = m * ap + s * u
        z += self.wob * noise.noise(Vector((w.x * 0.6 + self.seed, w.y * 0.6, self.seed)))
        return m * (ap - dz / q * h + self.lift * 0.35 * e ** 4 * f) + s * u + Z * (z + da / q * h)

    def hip(self, i, v, h=0.0):
        """Point on the hip between side i and side i + 1."""
        a, b = self.p(i, self.half(v), v, h), self.p(i + 1, -self.half(v), v, h)
        return (a + b) / 2


def hip_roof(k, H, mat, w=0.6, e=0.55, th=0.06, top=0.3, t=0.12, cap=0.15, nu=5, nv=6, under="plank", board="wood", rafters=True, alt=None):
    for i in range(H.n):
        P = lambda u, v, h: H.p(i, u, v, h)
        tile_field(k, mat, P, H.V, H.half, w, e, th, top=top, close=False, alt=alt)
        roof_deck(k, P, H.V, H.half, nu, nv, t, "wood_dark", under, ends=False)
        if board:
            pts = [H.p(i, u * H.half(H.V), H.V + 0.01, -t * 0.55) for u in np.linspace(-1, 1, nu + 1)]
            k.sweep(board, pts, rect(0.08, 0.17, 0.02), Z)
        ridge_caps(k, mat, [H.hip(i, lerp(H.V + 0.06, top * 0.6, j / 9), 0.02) for j in range(10)][::-1], cap, w=0.55, up=pol(0.7, H.phase + TAU * (i + 0.5) / H.n, 1), th=th)


def ridge(k, G, mat, a=None, b=None, th=0.055, r=0.18):
    H = G.L / 2
    a, b = -H - 0.05 if a is None else a, H + 0.02 if b is None else b
    ridge_caps(k, mat, [G.p(0, lerp(a, b, i / 12), 0.0, 0) + Z * 0.05 for i in range(13)], r, th=th)


def gable_roof(k, G, mat, w=0.55, e=0.48, th=0.055, board="wood", rafters=0.85, skip=None, alt=None, ends=(0, 0), curls=0.0, deck=(5, 6), cap_range=(None, None)):
    """A whole gable roof in the current frame. ends: how far below the ridge the bargeboards start at the -X and +X
    gable, or None for no boards. curls: size of the wind-curl finials, 0 for none."""
    for side in (0, 1):
        roof_side(k, G, side, mat, w, e, th, rafters=rafters, skip=skip, alt=alt, deck=deck)
    ridge(k, G, mat, *cap_range, th=th)
    for end, v0 in zip((-1, 1), ends):
        if v0 is not None:
            barge(k, G, 0, end, v0, mat=board)
            barge(k, G, 1, end, v0, mat=board)
            if curls and v0 < 0.1:
                finial(k, G, end, curls, board)


def thatch(k, P, V, span, metric=1.0, closed=False, mat="roof_straw", dark="straw", w=0.46, e=0.8, th=0.13, skip=None, lip=1.6, top=0.0):
    """Combed straw bundles pressed into each other. P(u, v, h): roof skin. span(v): (u0, u1) of the row at v.
    metric(v): metres per unit of u, for round roofs. closed: the row runs all the way round."""
    metric = metric if callable(metric) else (lambda v, m=metric: m)
    rows = max(2, round((V - top) / e))
    e = (V - top) / rows
    for r in range(rows):
        low = V + 0.05 - r * e
        u0, u1 = span(low - e * 0.4)
        n = max(5, round((u1 - u0) * metric(low - e * 0.4) / w))
        step, L = (u1 - u0) / n, min(e * 1.5, low - 0.02)
        for i in range(n if closed or r % 2 == 0 else n + 1):
            c = u0 + step * (i + (0.5 if r % 2 == 0 else 0)) + rr(-0.05, 0.05) * step
            hw = step * rr(0.56, 0.64)
            a, b = c - hw, c + hw
            if not closed:
                a, b = max(a, u0), min(b, u1)
            m, h2 = (a + b) / 2, (b - a) / 2
            if skip and skip(k.M @ P(m, low - e / 2, 0)):
                continue
            t, dl = th * rr(0.8, 1.2) * (lip if r == 0 else 1), rr(-0.1, 0.1)
            H = lambda q: 0.01 + t * 0.55 * q / L
            tip = [(-1.0, L * 0.9), (-0.66, L * rr(0.98, 1.06)), (-0.3, L * rr(0.9, 0.97)), (0.15, L * rr(1.0, 1.09)), (0.6, L * rr(0.92, 0.99)), (1.0, L * 0.92)]
            wave = [rr(0.0, 0.3) for _ in range(6)]
            left, right = not closed and a <= u0 + 1e-5, not closed and b >= u1 - 1e-5
            crown = lambda q: t * (1 - 0.95 * q * q * (0.35 if (left and q < 0) or (right and q > 0) else 1))
            vs = [P(m + q * h2, low - L + dl, H(0) + crown(q) * 0.6) for q in (-1, 0, 1)]
            vs += [P(m + q * h2, low - L + z + dl, H(z) + crown(q) * (1 - x)) for (q, z), x in zip(tip, wave)]
            vs += [P(m + q * h2, low - L + z * 0.97 + dl, H(z) - (0.03 if r == 0 else 0.09)) for q, z in tip]
            f = [(0, 3, 4, 5, 1), (1, 5, 6), (1, 6, 7, 8, 2)] + [(3 + j, 9 + j, 10 + j, 4 + j) for j in range(5)]
            edge = [0, 0, 0] + [0.35] * 5
            for on, q, tri in ((left, -1, (0, -1, 9, 3)), (right, 1, (2, 8, 14, -1))):
                if on:
                    vs.append(P(m + q * h2, low - L + dl, -0.03))
                    f.append(tuple(len(vs) - 1 if j < 0 else j for j in tri))
                    edge.append(0.0)
            if r == 0:
                o = len(vs)
                vs += [P(m + q * h2, V - 0.12, -0.04) for q, z in tip]
                f += [(9 + j, o + j, o + j + 1, 10 + j) for j in range(5)]
                edge += [0.0] * 5
            k.poly(mat if rr(0, 1) > 0.18 else dark, vs, f, P(m, low, 0) - P(m, low - e, 0), edge=edge)


def thatch_roof(k, G, w=0.6, e=0.86, th=0.15, t=0.3, skip=None, curls=0.9, spars=True):
    """Thick thatched gable roof: straw body, combed bundles and a bound ridge roll."""
    H = G.L / 2
    for side in (0, 1):
        g = 1 if side == 0 else -1
        P = lambda u, v, h: G.p(side, g * u, v, h)
        roof_deck(k, P, G.Vs[side], H, 11 if G.brow and G.brow[0] == side else 5, 6, t, "straw", "straw")
        thatch(k, P, G.Vs[side], lambda v: (-H, H), w=w, e=e, th=th, skip=skip)
    pts = [G.p(0, lerp(-H - 0.06, H + 0.06, i / 10), 0, 0) + Z * 0.1 for i in range(11)]
    sect = [(-0.62, -0.62), (-0.2, -0.3), (0.2, -0.3), (0.62, -0.62), (0.5, -0.2), (0.22, 0.12), (-0.22, 0.12), (-0.5, -0.2)]
    k.sweep("straw", pts, sect, Z, [rr(0.94, 1.08) for _ in pts], chamfers=False)
    n = max(3, round(G.L / 1.15))
    for i in range(n if spars else 0):
        c = G.p(0, lerp(-H + 0.35, H - 0.35, i / (n - 1)), 0, 0)
        for s in (-1, 1):
            q = Vector((s * 0.09, 0, 0))
            k.beam("wood", c + q + Vector((0, s * 0.62, -0.42)), c - q + Vector((0, -s * 0.2, 0.46)), 0.085, 0.085, n=1, ends=0.015)
    for end in (-1, 1) if curls else ():
        with k.at(G.p(0, end * H, 0, 0) + X * end * 0.02 + Z * 0.05, (0, end * 0.45, 0), (-end, 1, 1)):
            curl(k, "wood", curls, 0.12, 0.13, n=11)


# ------------------------------------------------------------------ stone
def stones(k, mat, x0, x1, z0, z1, d=0.13, w=0.5, rows=1, y=0.0, bev=0.045, jit=0.018, sides=True, ragged=0.03, holes=(), rnd=None):
    """Hand-laid courses on a wall frame. holes: (x0, x1, z0, z1) openings; the courses stop at them and a sill or
    lintel stone fills what is left of a course above or below."""
    h = (z1 - z0) / rows
    lay = lambda a, b, lo, hi, q=1.0: k.wplate(mat, a + 0.006, b - 0.006, lo, hi, d * rr(0.8, 1.25) * q, min(bev * rr(0.8, 1.2), (hi - lo) * 0.3), y,
                                               min(jit, (b - a) * 0.1, (hi - lo) * 0.12), sides, X, rnd)
    for r in range(rows):
        lo, hi, spans = z0 + r * h, z0 + (r + 1) * h, [(x0, x1)]
        for a, b, za, zb in holes:
            if za < hi - 0.05 and zb > lo + 0.05:
                spans = [q for p, e in spans for q in ((p, min(e, a)), (max(p, b), e)) if q[1] - q[0] > 0.08]
                if za > lo + 0.07:
                    lay(a, b, lo + (0.006 if r else 0), za)
                if zb < hi - 0.07:
                    lay(a - 0.03, b + 0.03, zb, hi - 0.006, 1.15)
        for p, e in spans:
            x, first = p, True
            while x < e - 1e-3:
                ww = w * rr(0.72, 1.35) * (0.6 if first and r % 2 else 1)
                first = False
                if e - x - ww < w * 0.45:
                    ww = e - x
                top = hi + rr(-ragged, ragged) if r == rows - 1 else hi - 0.006
                lay(x, x + ww, lo + (0.006 if r else 0), top)
                x += ww


def boards(k, mat, x0, x1, z0, top, w=0.36, d=0.045, y=0.0, holes=(), alt=None, ragged=0.04, sides=False, back="wood_dark"):
    """Upright planks on a wall frame. top: height or fn(x). holes: (x0, x1, z0, z1). alt: (slot, share) for patched boards.
    back: slot of the skin that shows in the joints."""
    top = top if callable(top) else (lambda x, t=top: t)
    n = max(1, round((x1 - x0) / w))
    xs = [x0] + [x0 + (x1 - x0) * (i + rr(-0.22, 0.22)) / n for i in range(1, n)] + [x1]
    for h in holes:                                # board joints snap to the sides of an opening
        for e in h[:2]:
            j = min(range(1, len(xs) - 1), key=lambda i: abs(xs[i] - e))
            xs[j] = e
    for a, b in zip(xs, xs[1:]):
        m, za, zb = (a + b) / 2, z0 + rr(-ragged, ragged), 0
        slot = alt[0] if alt and random.random() < alt[1] else mat
        seg = [(za, None)]
        for ha, hb, h0, h1 in holes:
            if ha < m < hb:
                seg = [(za, h0), (h1, None)]
        for lo, hi in seg:
            ta, tb = (top(a), top(b)) if hi is None else (hi, hi)
            if max(ta, tb) - lo < 0.06:
                continue
            if back:
                k.poly(back, [(a, y + 0.008, lo - 0.02), (b, y + 0.008, lo - 0.02), (b, y + 0.008, max(tb, lo)), (a, y + 0.008, max(ta, lo))], [(0, 1, 2, 3)], Z)
            q = 0.004
            k.plate(slot, [(a + q, y, lo), (b - q, y, lo), (b - q, y, max(tb, lo + 0.01)), (a + q, y, max(ta, lo + 0.01))], FRONT, d * rr(0.7, 1.35), 0.016, sides, Z)


def round_stones(k, mat, r, z0, z1, h=0.45, w=0.8, d=0.07, bev=0.06, skip=None, a0=0.0, a1=TAU, back="stone_dark", grow=1.0, jit=0.02):
    """Pillow stones around a tower. r(z): radius of the joints. grow < 1 makes higher courses flatter."""
    span, z, row = a1 - a0, z0, 0
    zs = [z0]
    while z < z1 - 1e-3:
        hh = h * lerp(1.0, grow, (z - z0) / (z1 - z0)) * rr(0.86, 1.16)
        if z1 - z - hh < h * 0.4 * grow:
            hh = z1 - z
        z += hh
        zs.append(z)
    for z, zt in zip(zs, zs[1:]):
        rm = r((z + zt) / 2)
        n = max(3, round(rm * span / w))
        cuts = [(i + rr(-0.2, 0.2) + (row % 2) * 0.5) / n for i in range(n)]
        row += 1
        if abs(span - TAU) < 1e-4:
            cuts = [a0 + c * span for c in cuts] + [a0 + (cuts[0] + 1) * span]
        else:
            cuts = [a0] + [a0 + c * span for c in cuts if 0.35 / n < c < 1 - 0.35 / n] + [a1]
        for a, b in zip(cuts, cuts[1:]):
            m = (a + b) / 2
            if skip and skip(m, (z + zt) / 2, (b - a) / 2):
                continue
            q, o, hi = 0.004, bev / rm, d * rr(0.75, 1.3)
            j = lambda: rr(-jit, jit)
            base = [pol(r(z), a, z + q), pol(r(z), m, z + q), pol(r(z), b, z + q), pol(r(zt), b, zt - q), pol(r(zt), m, zt - q), pol(r(zt), a, zt - q)]
            t0, t1 = z + bev, zt - bev
            top = [pol(r(t0) + hi, a + o, t0 + j()), pol(r(t0) + hi, m, t0 + j()), pol(r(t0) + hi, b - o, t0 + j()),
                   pol(r(t1) + hi, b - o, t1 + j()), pol(r(t1) + hi, m, t1 + j()), pol(r(t1) + hi, a + o, t1 + j())]
            faces = [(6, 7, 10, 11), (7, 8, 9, 10)] + [(i, (i + 1) % 6, 6 + (i + 1) % 6, 6 + i) for i in range(6)]
            k.poly(mat, base + top, faces, pol(1, m + math.pi / 2), edge=[0, 0] + [0.8] * 6)
    if back:
        n = max(3, round((z1 - z0) / 1.6))
        k.lathe(back, [(r(lerp(z0, z1, i / n)) - 0.05, lerp(z0, z1, i / n)) for i in range(n + 1)], 24, a0=a0, a1=a1)


def chimney(k, w, d, z0, z1, mat="stone", course=0.36, pots=1, lean=(0.0, 0.0), taper=None, cap=True, base=(0, 0), odd=None):
    """Stacked courses of one or two big stones, a cap slab and clay pots. taper(z) -> scales of width and depth."""
    n = max(2, round((z1 - z0) / course))
    h = (z1 - z0) / n
    ctr = lambda z: Vector((base[0] + lean[0] * (z - z0), base[1] + lean[1] * (z - z0), z))
    for i in range(n):
        z = z0 + i * h
        tx, ty = taper(z + h / 2) if taper else (1.0, 1.0)
        ww, dd = w * tx * rr(0.97, 1.05), d * ty * rr(0.96, 1.06)
        along = ww > dd if max(ww, dd) > 1.3 * min(ww, dd) else i % 2
        L, S = (ww, dd) if along else (dd, ww)
        cuts = [-0.5, 0.5] if L < 1.0 and i % 2 else [-0.5, rr(-0.2, 0.2), 0.5]
        with k.at(ctr(z), (0, 0, rr(-0.03, 0.03) + (0 if along else math.pi / 2))):
            for a, b in zip(cuts, cuts[1:]):
                m = odd[0] if odd and random.random() < odd[1] else mat
                k.box(m, ((b - a) * L - 0.01, S, h + 0.01), ((a + b) / 2 * L, 0, h / 2), bev=0.05, flat=("-z",), jit=0.02, grain=X)
    tx, ty = taper(z1) if taper else (1.0, 1.0)
    c = ctr(z1)
    if cap:
        k.box(mat, (w * tx + 0.22, d * ty + 0.22, 0.17), c + Z * 0.08, (rr(-0.02, 0.02), rr(-0.02, 0.02), 0.02), 0.045, jit=0.012, grain=X)
        c = c + Z * 0.16
    for i in range(pots):
        o = (i - (pots - 1) / 2) * max(w * tx, d * ty) * 0.5
        r, hh = 0.13 * rr(0.92, 1.08), rr(0.3, 0.42)
        k.lathe("clay", [(r * 1.12, 0), (r * 0.92, 0.08), (r * 0.9, hh * 0.7), (r * 1.2, hh * 0.78), (r * 1.2, hh), (r * 0.8, hh), (0, hh * 0.6)], 9,
                c + (X if w > d else Y) * o, (rr(-0.04, 0.04), rr(-0.04, 0.04), 0), edge=[0, 0, 0.3, 0.3, 0.8, 0])


# ------------------------------------------------------------------ openings
def glass(k, w, h, nx=2, nz=2, y=-0.05, mat="glass_warm_room", arch=0.0):
    """Hand-blown panes: each one tilts a very little differently.
    uv: the whole part is the size of the window in steps of 2.5 cm, the rest is the place on it. SwWindow.shader draws a room behind it from that.
    All panes of one window share their random number: it is one room. y: plaster bulges up to 4 cm, and must not come through the glass."""
    room = None
    top = lambda x: h - arch * (2 * x / w) ** 2
    for i in range(nx):
        for j in range(nz):
            # They meet behind the bars and overlap a little there, or one would see hairlines of darkness between them.
            x0, x1 = -w / 2 + w * i / nx - (0.014 if i else 0), -w / 2 + w * (i + 1) / nx + (0.014 if i < nx - 1 else 0)
            z0, z1 = (h - arch) * j / nz - (0.014 if j else 0), (h - arch) * (j + 1) / nz + 0.014
            hi = (lambda x: z1) if j < nz - 1 else top
            a, b = rr(-0.012, 0.012) * 0.1, rr(-0.012, 0.012) * 0.1 # any more, and the room behind it jumps from pane to pane
            pts = [(x0, y + a, z0), (x1, y + b, z0), (x1, y - a, hi(x1)), (x0, y - b, hi(x0))]
            own = random.random()
            room = own if room is None else room
            k.poly(mat, pts, [(0, 1, 2, 3)], Z, room)
            order = [vi for vi in k.bag[mat]["f"][-1]]
            first = min(order)
            k.bag[mat]["uv"][-4:] = [(round(w * 40) + 0.02 + 0.96 * (pts[vi - first][0] / w + 0.5), round(h * 40) + 0.02 + 0.96 * pts[vi - first][2] / h) for vi in order]


def shutter(k, w, h, mat, side, ajar=0.1):
    """Two-batten plank shutter folded back on the wall. side -1 or 1; origin on the hinge at sill height."""
    n = 3 if w > 0.36 else 2
    with k.at(rot=(0, 0, -side * ajar), pos=(0, -0.045, 0)):
        for i in range(n):
            a, b = w * i / n, w * (i + 1) / n
            x0, x1 = (a, b) if side > 0 else (-b, -a)
            k.wplate(mat, x0, x1, rr(-0.012, 0.012), h + rr(-0.012, 0.012), 0.05, 0.018, sides=False, back=True)
        x0, x1 = (0, w) if side > 0 else (-w, 0)
        for z in (0.2, 0.8):
            k.wplate(mat, x0 + 0.03, x1 - 0.03, z * h - 0.045, z * h + 0.045, 0.035, 0.016, y=-0.048, sides=False)


def flowers(k, spots, blooms, r=(0.036, 0.045), leaves=3.0, leaf=(0.12, 0.18), buds=0.12, calyx=True, petals=5, stem=0.0045, rise=(0.25, 1.3), spread=0.05, thrifty=False):
    """Small flowers on visible stems between small leaves. spots: (foot, head, way it looks, sway, bend of the stem or the point it goes across). blooms: slots, the first one is the most frequent.
    thrifty: for flowers nobody comes near, high up on a wall: 29 triangles each instead of 39."""
    tones, whole = len(blooms), 0.0
    for i, (foot, head, look, sway, bend) in enumerate(spots):
        mat = blooms[0] if tones == 1 or i % 5 in (0, 2, 3) else blooms[1 + (i // 5) % (tones - 1)]
        foot, head, look = Vector(foot), Vector(head), Vector(look).normalized()
        over = bend if isinstance(bend, (tuple, Vector)) else None                     # hangs over a rim: the stem goes across that point
        q, bend = rr(*r), 0.0 if thrifty or over else bend
        if random.random() < buds and 0 < bend < 0.3:
            k.pieces(sw.flower_bud(head, look + Z * 0.8, q * 0.75, random, mat, sway))
            k.pieces(sw.flower_stalk(foot, head, random, stem * 0.9, bend, (0.0, sway)))
        else:
            k.pieces(sw.flower(head, look, q, random, mat, petals=petals, sway=sway, calyx=calyx and not thrifty, tint=(0.05, 0.95, 0.5)[i % 3]))
            k.pieces(sw.flower_stalk(foot, head - look * (q * (0.40 if calyx else 0.05)), random, stem, bend, (0.0, sway), over))
        whole += leaves
        j = 0
        while whole >= 1:
            whole -= 1
            j += 1
            a, out = rr(0, TAU), Vector((look.x, look.y, 0)) * (0.1 if over else 0.6)    # not into the face of a flower that hangs below them
            k.pieces(sw.flower_leaf(foot + Vector((rr(-spread, spread), rr(-0.02, 0.02), 0)), pol(1, a, rr(*rise)) + out, rr(*leaf), rr(*leaf) * 0.54, random, sway=(0.0, sway * 0.8), plain=thrifty or j % 2 == 0))


def flower_box(k, w, mat="wood", blooms=("petal_pink",), n=None, d=0.24, back=False, many=1.0, was=1, thrifty=False):
    """Planter hanging under a sill, centred on x = 0, rim at z = 0. Flowers lean over its front, stand up out of it, and some look back at the window.
    n, was: how many flowers of how many colours stood here before (see void). many: 1 is one flower to every hand's breadth."""
    h = 0.24
    k.box(mat, (w, d, h), (0, -d / 2 - 0.01, -h / 2), bev=0.025, skip=() if back else ("+y",), jit=0.008, taper=1.04)
    k.grid("wood_dark", lambda u, v: ((u - 0.5) * (w - 0.06), -0.02 - v * (d - 0.05), 0.003), 1, 1, flip=True)
    n, void = n or max(5, round(w * 7)), Kit()                                  # the plants that stood here before still throw their dice, so that every plank after them stays where it was
    for i in range(round(n * 1.7)):
        x, y = rr(-w / 2 + 0.05, w / 2 - 0.05), rr(-d + 0.02, -0.05)
        a = Vector((x * 0.9 + rr(-0.5, 0.5), rr(-1.0, 0.35), rr(0.15, 1.1)))
        void.leaf("leaf_prop", (x, y, 0.0), a, Z, rr(0.2, 0.32), rr(0.12, 0.17))
    for i in range(n):
        x = lerp(-w / 2 + 0.07, w / 2 - 0.07, (i + 0.5) / n) + rr(-0.03, 0.03)
        y, z = rr(-d - 0.03, -0.07), rr(0.06, 0.21)
        void.bloom(random.choice(blooms[:was]), (x, y, z), (rr(-0.4, 0.4), -1, rr(0.3, 1.0)), rr(0.07, 0.1))
    at = k.M.translation
    with own_dice(w, at.x, at.y, at.z):
        m, spots = max(5, round((w * 10.5 + 1) * many)), []
        for i in range(m):
            x = lerp(-w / 2 + 0.05, w / 2 - 0.05, (i + 0.5) / m) + rr(-0.03, 0.03)
            row = ("front", "tall", "mid", "back")[(i * 3 + i // 4) % 4]
            if row == "front":                                                    # hangs over the rim, a finger's breadth clear of the board
                y, z, look, foot, sway = -d - rr(0.060, 0.085), rr(-0.060, 0.0), (rr(-0.5, 0.5), -1, rr(-0.05, 0.5)), -d + 0.07, 0.28
                bend = (x + rr(-0.008, 0.008), -d - rr(0.012, 0.022), rr(0.032, 0.048))
            elif row == "mid":
                y, z, look, foot, sway, bend = rr(-d - 0.01, -d + 0.05), rr(0.07, 0.13), (rr(-0.6, 0.6), -1, rr(0.4, 1.3)), -d + 0.06, 0.45, 0.0
            elif row == "tall":
                y, z, look, foot, sway, bend = rr(-0.19, -0.12), rr(0.15, 0.23), (rr(-0.6, 0.6), rr(-1, -0.4), rr(0.3, 1.1)), -d + 0.08, 0.6, 0.15
            else:                                                                 # looks in at the window
                y, z, look, foot, sway, bend = rr(-0.13, -0.09), rr(0.12, 0.20), (rr(-0.6, 0.6), 1, rr(0.1, 0.8)), -d + 0.12, 0.55, 0.0
            for _ in range(3):                                                    # no blossom sits in another one
                near = [q for q in spots if (Vector(q[1]) - Vector((x, y, z))).length < 0.085]
                if near:
                    x += 0.085 * (1 if x >= near[0][1][0] else -1) if abs(x) < w / 2 - 0.09 else -0.085 * math.copysign(1, x)
            if row == "front":
                bend = (x + rr(-0.008, 0.008), *bend[1:])
            spots.append(((x + rr(-0.03, 0.03), foot, -0.01), (x, y, z), look, sway, bend))
        flowers(k, spots, blooms, thrifty=thrifty)


def window(k, w, h, panes=(2, 2), frame="wood", bar="plank_white", shutters=None, box=None, sill=True, d=0.12, arch=0.0, hood=False, ajar=None, blooms=("petal_pink",), back=0.0, many=1.0):
    """Window on a wall frame: centred on x = 0, sill at z = 0. shutters: slot or None. box: planter slot or None.
    back: how far the frame reaches into a curved wall."""
    f = 0.115
    glass(k, w, h, *panes, arch=arch)
    top = h - arch
    count = lambda: {m: len(k.bag[m]["v"]) if m in k.bag else 0 for m in {frame, bar}}

    def outside(since):
        """Alpha 1 on wood, which never sways, means: not drawn for whoever looks out of this window (SwPropGone in SwProp.shader)."""
        for m, n in since.items():
            if m in k.bag:
                k.bag[m]["sway"][n:] = [1.0] * (len(k.bag[m]["v"]) - n)

    since = count()
    for s in (-1, 1):
        k.wplate(frame, *sorted((s * w / 2, s * (w / 2 + f))), -0.03, top + 0.03, d + back, 0.022, back, jit=0.004)
    if arch:
        pts = [Vector((x, 0, h + f / 2 - arch * (2 * x / w) ** 2)) for x in np.linspace(-w / 2 - f * 0.9, w / 2 + f * 0.9, 6)]
        q = f / 2 + 0.01
        k.sweep(frame, pts, [(q, -back), (q, d - 0.01), (q - 0.022, d + 0.012), (-q + 0.022, d + 0.012), (-q, d - 0.01), (-q, -back)], FRONT, open_back=True)
    else:
        k.wbeam(frame, (-w / 2 - f - 0.05, h + f / 2), (w / 2 + f + 0.05, h + f / 2), f + 0.04, d + 0.02, 2, bow=-0.012)
    outside(since)
    if sill:
        deep = 0.13 if box else 0.24                                              # above a planter it is narrow, or the flowers would grow through a board
        k.box(frame, (w + 2 * f + 0.14, deep + back, 0.075), (0, 0.02 - deep / 2 + back / 2, -0.045), (0.05, 0, rr(-0.01, 0.01)), 0.02, ("+y",), jit=0.004)
    since = count()
    for i in range(1, panes[0]):
        x = -w / 2 + w * i / panes[0]
        k.wplate(bar, x - 0.024, x + 0.024, 0, h - arch * (2 * x / w) ** 2, 0.075, 0.012, sides=False)
    for j in range(1, panes[1]):
        z = top * j / panes[1]
        k.wplate(bar, -w / 2, w / 2, z - 0.022, z + 0.022, 0.07, 0.012, sides=False)
    outside(since)
    if shutters:
        for s in (-1, 1):
            with k.at((s * (w / 2 + f + 0.005), 0, 0.0)):
                shutter(k, w * 0.54, top + 0.02, shutters, s, ajar if ajar is not None else rr(0.07, 0.24))
    if hood:
        for s in (-1, 1):
            k.box(frame, (0.07, 0.26, 0.10), (s * (w / 2 + f * 0.6), -0.14, h + f + 0.05), bev=0.015, skip=("+y",))
    if box:
        with k.at((0, -0.03, -0.1)):
            flower_box(k, w + 0.16, box, blooms, back=back > 0, many=many)


def door_leaf(k, w=0.95, h=2.0, mat="paint_teal", arch=0.16, planks=4, port=True, t=0.075, iron="metal_iron"):
    """Plank door with its hinge edge on the origin, opening from x = 0 to w. Front looks toward -Y."""
    top = lambda x: h - arch * (2 * x / w - 1) ** 2
    for i in range(planks):
        a, b = w * i / planks, w * (i + 1) / planks
        y = rr(-0.006, 0.006)
        c = [(x, yy + y, z) for z in (0, 1) for yy in (-t / 2, t / 2) for x in (a, b)]
        k.hexa(mat, [(x, yy, top(x) - 0.012 if z else 0.012) for x, yy, z in c], 0.02, grain=Z, flat=("-z", "+z"))
    for z in (0.34, (h - arch) * 0.6 if port else h - arch - 0.3):
        q = -t / 2 + 0.014
        k.plate(iron, [(0.01, q, z - 0.05), (w * 0.62, q, z - 0.032), (w * 0.72, q, z), (w * 0.62, q, z + 0.032), (0.01, q, z + 0.05)], FRONT, 0.036, 0.01)
        k.box("wood_dark", (w * 0.9, 0.035, 0.13), (w / 2, t / 2 + 0.014, z), bev=0.012, skip=("-y",))
        k.lathe(iron, [(0, -0.075), (0.042, -0.07), (0.042, 0.07), (0, 0.075)], 6, (0.0, -t / 2 - 0.008, z))
    for y, s in ((-t / 2, 1), (t / 2, -1)):
        k.lathe(iron, [(0.055, 0), (0.045, 0.02), (0.028, 0.06), (0.0, 0.06)], 6, (w - 0.13, y, 0.98), (math.pi / 2 * s, 0, 0))
        if s > 0:
            k.ring(iron, 0.055, 0.014, (w - 0.13, y - s * 0.05, 0.94), (math.pi / 2, 0, 0), 8, 3)
    if port:
        r, z = 0.15, h - arch - 0.33
        for y, s in ((-t / 2 - 0.012, 1), (t / 2 + 0.012, -1)):
            pts = [Vector((w / 2 + r * math.cos(TAU * i / 10), y, z + r * math.sin(TAU * i / 10))) for i in range(10)]
            k.poly("glass_warm" if s > 0 else "glass_port", pts, [tuple(range(10))[::s]], X) # lit for whoever stands outside, thick old glass for whoever is in
        k.ring("wood_dark", r + 0.02, 0.036, (w / 2, -t / 2 - 0.01, z), (math.pi / 2, 0, 0), 10, 4)


def door_frame(k, w=0.95, h=2.0, arch=0.16, mat="wood_dark", f=0.17, d=0.13, back=0.26, leaf=None):
    """Jambs and curved lintel around a w x h opening whose lower left corner is the frame origin. leaf: how deep the middle of the door hangs in it."""
    for x in (-f / 2 - 0.008, w + f / 2 + 0.008):
        k.box(mat, (f, d + back, h - arch + 0.02), (x, (back - d) / 2, (h - arch) / 2), bev=0.025, jit=0.004, skip=("-z",), grain=Z)
    xs = np.linspace(-f - 0.05, w + f + 0.05, 8)
    pts = [Vector((x, (back - d) / 2, h + f / 2 + 0.01 - arch * (2 * x / w - 1) ** 2 * 0.86)) for x in xs]
    k.sweep(mat, pts, rect(d + back + 0.04, f + 0.03, 0.028), Z)
    if leaf is None:
        return
    # A ledge for the leaf to close against. Without it the garden, or the lamp in the room, shone in white dots through the gap beside the door.
    state = random.getstate()  # what is built after it must not move
    y1 = leaf - 0.046
    y0 = y1 - 0.03
    for x0, x1 in ((-0.03, 0.021), (w - 0.021, w + 0.03)):
        k.box(mat, (x1 - x0, y1 - y0, h - arch + 0.02), ((x0 + x1) / 2, (y0 + y1) / 2, (h - arch + 0.02) / 2), bev=0.005, skip=("-z", "+z"), grain=Z)
    low = lambda x: h - 0.043 - arch * (2 * x / w - 1) ** 2
    us = [w * i / 10 for i in range(11)]
    vs = [Vector((x, y, low(x) + up)) for x in us for y, up in ((y0, 0.10), (y0, 0.0), (y1, 0.0), (y1, 0.10))]
    fs = []
    for i in range(10):
        for j in range(3):
            fs.append((4 * i + j + 1, 4 * i + 5 + j, 4 * i + 4 + j, 4 * i + j))
    k.poly(mat, vs, fs, X)
    random.setstate(state)


def step(k, w, d, z, at=(0, 0), mat="stone", n=1, rise=0.17):
    """Door steps: n slabs, the top one level with z."""
    for i in range(n):
        h, dd = z - i * rise, d * (i + 1)
        k.box(mat, (w + i * 0.35, dd, max(h, 0.1) + 0.2), (at[0], at[1] - dd / 2, h - (max(h, 0.1) + 0.2) / 2), bev=0.04, jit=0.02, skip=("-z", "+y"), grain=X)


def room(k, x0, x1, y0, y1, z0, z1, door=None, wall=0.2, plaster="plaster", floor="plank", rug="cloth_coral"):
    """Simple inside of a house: boards, inner walls, ceiling. door: (x0, x1, z1) opening in the -Y wall."""
    n = max(4, round((x1 - x0) / 0.55))
    for i in range(n):
        a, b = lerp(x0 - 0.1, x1 + 0.1, i / n), lerp(x0 - 0.1, x1 + 0.1, (i + 1) / n)
        k.poly(floor, [(a, y0, z0), (b, y0, z0), (b, y1 + 0.1, z0), (a, y1 + 0.1, z0)], [(0, 1, 2, 3)], Y)
    k.poly("wood_dark", [(x0 - 0.1, y0 - 0.1, z1), (x1 + 0.1, y0 - 0.1, z1), (x1 + 0.1, y1 + 0.1, z1), (x0 - 0.1, y1 + 0.1, z1)], [(3, 2, 1, 0)], X)
    z0, z1, z2 = z0 - 0.08, z1 + 0.05, z0
    q = lambda a, b, za, zb: k.poly(plaster, [(*a, za), (*b, za), (*b, zb), (*a, zb)], [(0, 1, 2, 3)], X, rnd=0.4)
    q((x0, y1), (x1, y1), z0, z1)
    q((x0, y0), (x0, y1), z0, z1)
    q((x1, y1), (x1, y0), z0, z1)
    if door:
        a, b, zt = door[0] - 0.03, door[1] + 0.03, door[2] + 0.03
        q((x1, y0), (b, y0), z0, z1)
        q((a, y0), (x0, y0), z0, z1)
        q((b, y0), (a, y0), zt, z1)
        ya = y0 - wall
        k.poly(floor, [(a, ya, z2), (b, ya, z2), (b, y0, z2), (a, y0, z2)], [(0, 1, 2, 3)], X)
        if rug:
            c = Vector(((a + b) / 2, y0 + 1.1, z2))
            for r, z, t in ((0.85, 0.012, 0.0), (0.62, 0.02, 1.0), (0.42, 0.028, 0.3)):
                k.poly(rug, [c + pol(r, TAU * i / 14, z) for i in range(14)], [tuple(range(14))], X, rnd=t)


# ------------------------------------------------------------------ fittings
def lantern(k, s=1.0, metal="metal_iron", glow="lamp_glow"):
    """Hanging lantern, origin at its ring, 0.55 m tall at s = 1."""
    with k.at(scale=s):
        k.ring(metal, 0.04, 0.012, (0, 0, -0.03), (math.pi / 2, 0, 0), 6, 3)
        k.lathe(metal, [(0, -0.21), (0.17, -0.21), (0.175, -0.185), (0.10, -0.12), (0.035, -0.085), (0.0, -0.07)], 6, edge=[0, 0.9, 0.2, 0.2, 0.6])
        k.lathe(glow, [(0.085, -0.44), (0.115, -0.21)], 6)
        for i in range(6):
            a = TAU * i / 6
            k.tube(metal, [pol(0.095, a, -0.45), pol(0.125, a, -0.2)], 0.015, 3, caps=False, up=pol(1, a))
        k.lathe(metal, [(0, -0.53), (0.04, -0.51), (0.115, -0.475), (0.12, -0.44), (0.0, -0.435)], 6, edge=[0.5, 0.1, 0.9, 0])


def wall_lantern(k, s=1.0, metal="metal_iron", out=0.36):
    """Lantern on a curled bracket. Wall frame, origin at the bracket plate."""
    k.wplate(metal, -0.045, 0.045, -0.15, 0.13, 0.03, 0.01)
    pts = [(0, -0.02, -0.1), (0, -0.12, 0.03), (0, -out * 0.62, 0.115), (0, -out, 0.09), (0, -out - 0.06, 0.13), (0, -out - 0.02, 0.17)]
    k.tube(metal, pts, [0.022, 0.022, 0.02, 0.018, 0.016, 0.01], 5, up=X)
    k.tube(metal, [(0, -0.02, 0.09), (0, -out * 0.62, 0.115)], 0.013, 4, caps=False, up=X)
    with k.at((0, -out, 0.085)):
        lantern(k, s, metal)


def barrel(k, r=0.3, h=0.78, at=(0, 0, 0), rot=(0, 0, 0), staves=11, mat="wood", hoop="metal_iron", lid=True):
    with k.at(at, rot):
        for i in range(staves):
            a, b, q = TAU * i / staves, TAU * (i + 1) / staves, r
            prof = [(q * 0.84, 0), (q, h * 0.35), (q, h * 0.65), (q * 0.84, h)]
            vs = [pol(q, t, z) for q, z in prof for t in (a, b)]
            k.poly(mat, vs, [(2 * j, 2 * j + 1, 2 * j + 3, 2 * j + 2) for j in range(3)], Z, edge=[0.3, 0, 0.3])
        for z, q in ((0.14, 0.93), (0.86, 0.93)):
            k.lathe(hoop, [(r * (q - 0.06), h * z - 0.035), (r * (q + 0.05), h * z - 0.03), (r * (q + 0.05), h * z + 0.03), (r * (q - 0.06), h * z + 0.035)], staves, edge=[0.5, 0, 0.5])
        k.lathe(mat, [(r * 0.84, h), (r * 0.76, h), (r * 0.76, h - 0.05), (0, h - 0.05)] if lid else [(r * 0.84, h), (r * 0.74, h), (r * 0.72, h * 0.4), (0, h * 0.4)], staves, edge=[0.8, 0, 0])


def crate(k, size=(0.62, 0.46, 0.34), at=(0, 0, 0), rot=(0, 0, 0), mat="plank", slats=2):
    """Open slatted crate standing on `at`."""
    x, y, z = size
    with k.at(at, rot):
        for sx in (-1, 1):
            for sy in (-1, 1):
                k.box(mat, (0.06, 0.06, z + 0.03), (sx * (x / 2 - 0.045), sy * (y / 2 - 0.045), z / 2 + 0.015), bev=0.0, skip=("-z",))
        for i in range(slats):
            h = z / slats
            zc = h * (i + 0.5)
            for s in (-1, 1):
                k.box(mat, (x, 0.03, h - 0.035), (0, s * y / 2, zc), (0, rr(-0.012, 0.012), 0), 0.0)
                k.box(mat, (0.03, y - 0.03, h - 0.035), (s * x / 2, 0, zc), (rr(-0.012, 0.012), 0, 0), 0.0)
        k.poly(mat, [(sx * x / 2, sy * y / 2, h) for h in (0.03, 0.025) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [(0, 1, 2, 3), (7, 6, 5, 4)], X)


def pile(k, size, z, items, n, r=0.075, seed=0, sides=7, rings=4, stem=True):
    """Fruit heaped in a crate of `size` with its rim at z. items: slot or list of slots."""
    x, y = size[0] / 2 - r * 0.9, size[1] / 2 - r * 0.9
    k.grid("dirt", lambda u, v: ((u - 0.5) * 2 * (x + r * 0.5), (v - 0.5) * 2 * (y + r * 0.5), z - r * 0.6), 1, 1)
    nx = max(2, round(2 * x / (r * 1.85)))
    ny = max(2, round(2 * y / (r * 1.85)))
    spots = [(lerp(-x, x, i / (nx - 1)), lerp(-y, y, j / (ny - 1)), 0) for i in range(nx) for j in range(ny)]
    spots += [(lerp(-x, x, (i + 0.5) / (nx - 1)), lerp(-y, y, (j + 0.5) / (ny - 1)), r * 1.15) for i in range(nx - 1) for j in range(ny - 1)]
    for px, py, pz in spots[:n] if n else spots:
        m = random.choice(items) if isinstance(items, (list, tuple)) else items
        q = r * rr(0.9, 1.1)
        c = (px + rr(-0.01, 0.01), py + rr(-0.01, 0.01), z + pz + rr(-0.01, 0.02))
        k.ball(m, (q, q, q * 0.9), c, (rr(-0.4, 0.4), rr(-0.4, 0.4), rr(0, 3)), sides, rings)


def heap(k, size, z, kind, r=0.08, mound=0.12, at=(0, 0, 0), rot=(0, 0, 0)):
    """Fruit or vegetables mounded in a crate with its rim at z. kind: slot name(s) or a builder fn(k, r)."""
    with k.at(at, rot):
        x, y = size[0] / 2 - r * 0.75, size[1] / 2 - r * 0.75
        k.poly("dirt", [(-size[0] / 2, -size[1] / 2, z - r * 0.5), (size[0] / 2, -size[1] / 2, z - r * 0.5), (size[0] / 2, size[1] / 2, z - r * 0.5), (-size[0] / 2, size[1] / 2, z - r * 0.5)], [(0, 1, 2, 3)], X)
        ny, nx = max(2, round(2 * y / (r * 1.7)) + 1), max(2, round(2 * x / (r * 1.95)) + 1)
        for j in range(ny):
            for i in range(nx - j % 2):
                px = lerp(-x, x, (i + 0.5 * (j % 2)) / (nx - 1))
                py = lerp(-y, y, j / (ny - 1))
                pz = z + mound * (1 - (px / (x + r)) ** 2) * (1 - (py / (y + r)) ** 2)
                if abs(px) > x * 0.98 and abs(py) > y * 0.98:              # the crate's posts stand in its corners
                    px, py, pz = px - math.copysign(r * 0.38, px), py - math.copysign(r * 0.38, py), pz + r * 0.14
                with k.at((px + rr(-0.01, 0.01), py + rr(-0.01, 0.01), pz + rr(-0.012, 0.012)), (rr(-0.35, 0.35), rr(-0.35, 0.35), math.pi + rr(-1.1, 1.1) if callable(kind) else rr(0, TAU))):
                    if callable(kind):
                        kind(k, r * rr(0.9, 1.1))
                    else:
                        fruit(k, r * rr(0.9, 1.1), random.choice(kind) if isinstance(kind, (tuple, list)) else kind)


def fruit(k, r, mat="fruit_red", stem=True):
    """Apple, orange or peach as it lies in a crate: dimple, stem and leaf on top, open below where nobody looks."""
    void = Kit()                                                           # the dice of the six-cornered fruit that lay here before
    void.lathe(mat, [(1, 0), (0, 1)], 3)
    leaf = stem and random.random() < 0.6
    if leaf:
        void.poly("leaf_prop", [(0, 0, 0), (1, 0, 0), (0, 1, 0)], [(0, 1, 2)], X)
    apple = mat in ("fruit_red", "petal_gold")
    with own_dice(*k.M.translation, r):
        n = 10
        prof = [(0.80, -0.50), (1.0, 0.04), (0.85, 0.58), (0.47, 0.86), (0, 0.56)] if apple else [(0.82, -0.52), (1.0, 0.02), (0.82, 0.56), (0.40, 0.88), (0, 0.93)]
        vs, fs, last = [], [], len(prof) - 1
        for q, z in prof[:-1]:
            for i in range(n):
                a = TAU * i / n
                knob = 0.045 * math.cos(5 * a + 1) if apple else 0.0
                vs.append(pol(r * q * (1 + knob * (1 if z > 0.5 else 0.4) + rr(-0.012, 0.012)), a, r * (z + (knob if z > 0.5 else 0))))
        vs.append(Vector((0, 0, r * prof[-1][1])))
        for j in range(last - 1):
            fs += [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for i in range(n)]
        fs += [((last - 1) * n + i, (last - 1) * n + (i + 1) % n, last * n) for i in range(n)]
        k.poly(mat, vs, fs, Z, edge=[0.0] * n + [0.2] * n + [0.3] * n + [0.0] * n, dusk=[0.35] * n + [0.0] * (2 * n) + [0.05 if apple else 0.0] * n + [0.62 if apple else 0.15])
        if mat == "fruit_orange":
            return
        a, foot = rr(0, TAU), prof[-1][1] * r
        tip = pol(r * 0.20, a, r * 1.18)
        k.poly("wood_dark", [pol(r * 0.07, TAU * i / 3, foot) for i in range(3)] + [tip + pol(r * 0.045, TAU * i / 3) for i in range(3)],
               [(i, (i + 1) % 3, 3 + (i + 1) % 3, 3 + i) for i in range(3)] + [(3, 4, 5)], Z)
        if leaf:
            d = pol(1, a + rr(1.2, 2.4))
            k.pieces(sw.flower_leaf(tip.lerp(Vector((0, 0, foot)), 0.35), (d + Z * 0.35).normalized(), r * 1.15, r * 0.62, random, Z, 0.25, 0.22, (0, 0)))


def cabbage(k, r):
    k.lathe("leaf_prop", [(r * 0.8, -r * 0.4), (r * 0.92, r * 0.15), (r * 0.6, r * 0.66), (0, r * 0.78)], 7, wob=0.4)
    for i in range(3):
        a = TAU * i / 3 + rr(-0.2, 0.2)
        p = lambda q, t, z: pol(r * q, a + t, r * z)
        k.poly("cloth_moss", [p(0.5, 0, -0.65), p(1.12, -0.55, -0.1), p(1.32, 0, 0.35), p(1.12, 0.55, -0.1), p(0.95, 0, 0.05)], [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (0, 3, 2, 1)], pol(1, a))


def carrot(k, r):
    with k.at(rot=(math.pi / 2, 0, 0)):
        k.lathe("fruit_orange", [(0, -r * 1.7), (r * 0.42, -r * 0.6), (r * 0.62, r * 0.9), (0.0, r * 1.15)], 5)
        for i in range(2):
            a = TAU * i / 2
            k.leaf("leaf_prop", (0, 0, r), pol(0.5, a, 1), pol(-1, a), r * 1.9, r * 0.7, (0, 0.2))


def breeze(R=0.3, tail=0.9, turns=1.4, tight=0.22, n=18, dip=0.12):
    """(x, z) points of the wind swirl: a long breath of air along z = 0 that rolls up at its end."""
    pts = [(-tail * (1 - i / 5), -dip * R * math.sin(math.pi * i / 5)) for i in range(5)]
    for i in range(n + 1):
        f = i / n
        a, r = -math.pi / 2 + f * turns * TAU, R * lerp(1.0, tight, f ** 0.8)
        pts.append((r * math.cos(a), R + r * math.sin(a)))
    return pts


def relief(k, mat, pts, ups, w, h, taper=0.6, closed=False, start=1.0):
    """Low raised band on a surface. ups: one normal or one per point."""
    m = len(pts)
    sc = [(lerp(start, 1.0, min(i / 4, 1)) * lerp(1.0, taper, i / (m - 1)), 1.0) for i in range(m)]
    k.sweep(mat, pts, [(w / 2, 0), (w * 0.3, h), (-w * 0.3, h), (-w / 2, 0)], ups, None if closed else sc, not closed, closed, open_back=True, chamfers=False)


def pumpkin(k, r, mat="fruit_orange"):
    n, vs, fs = 6, [], []
    prof = [(0.25, -0.62), (0.86, -0.42), (1.0, 0.06), (0.74, 0.52), (0.16, 0.56)]
    for q, z in prof:
        for i in range(2 * n):
            vs.append(pol(r * q * (1.0 if i % 2 else 0.87), math.pi * i / n, r * z))
    m = 2 * n
    for j in range(len(prof) - 1):
        fs += [(j * m + i, j * m + (i + 1) % m, (j + 1) * m + (i + 1) % m, (j + 1) * m + i) for i in range(m)]
    fs += [tuple(range((len(prof) - 1) * m, len(prof) * m)), tuple(range(m))[::-1]]
    k.poly(mat, vs, fs, Z)
    k.tube("cloth_moss", [(0, 0, r * 0.5), (r * 0.05, 0, r * 0.75), (r * 0.25, 0, r * 0.9)], [r * 0.16, r * 0.1, r * 0.12], 5, up=Y)


def basket(k, r=0.26, h=0.26, at=(0, 0, 0), mat="straw", handle=False):
    with k.at(at):
        k.lathe(mat, [(0, 0), (r * 0.72, 0.0), (r * 0.94, h * 0.5), (r, h * 0.93), (r * 1.06, h * 0.96), (r * 1.06, h), (r * 0.92, h), (r * 0.86, h * 0.7)], 11, edge=[0, 0, 0, 0.6, 0.9, 0.6, 0])
        k.lathe(mat, [(r * 0.86, h * 0.7), (r * 0.7, 0.03), (0, 0.03)], 11)
        if handle:
            k.tube(mat, [(math.cos(math.pi * i / 6) * r, 0, h + math.sin(math.pi * i / 6) * r * 1.1) for i in range(7)], 0.022, 5, caps=False, up=Y)


def wagon_wheel(k, R=0.42, at=(0, 0, 0), rot=(0, 0, 0), spokes=8, mat="wood", w=0.075):
    """Spoked wheel in the YZ plane, axle along X."""
    with k.at(at, rot):
        ring = [Vector((0, math.cos(TAU * i / 16), math.sin(TAU * i / 16))) for i in range(16)]
        k.bar("wood_dark", [p * (R - 0.045) for p in ring], w, 0.09, ring, closed=True)
        k.bar("metal_iron", [p * (R + 0.006) for p in ring], w * 0.8, 0.025, ring, closed=True)
        for i in range(spokes):
            q = Vector((0, math.cos(TAU * i / spokes + 0.2), math.sin(TAU * i / spokes + 0.2)))
            k.bar(mat, [q * 0.05, q * (R - 0.07)], 0.045, 0.045, X, caps=False)
        k.lathe("wood_dark", [(0, -w * 0.95), (0.065, -w * 0.95), (0.09, -w * 0.4), (0.09, w * 0.4), (0.065, w * 0.95), (0, w * 0.95)], 9, rot=(0, math.pi / 2, 0), edge=[0, 0.6, 0, 0.6, 0])


def awning(k, P, n, nv, a, b, drop=0.24, front=0.22, back=0.0, t=0.014, ends=(False, True)):
    """Striped cloth P(u, v), u and v in 0..1 with v = 1 at the front edge, and a scalloped border hanging there.
    Sway grows from `back` at v = 0 to `front` at the edge and 1 at the border tips. ends: border at v = 0 and v = 1."""
    nrm = lambda u, v: (P(min(u + 0.01, 1), v) - P(max(u - 0.01, 0), v)).cross(P(u, min(v + 0.01, 1)) - P(u, max(v - 0.01, 0))).normalized()
    up = 1 if nrm(0.5, 0.5).z > 0 else -1
    for i in range(n):
        m, u0, u1 = (b if i % 2 else a), i / n, (i + 1) / n
        sway = lambda u, v: lerp(back, front, v ** 2)
        for h, flip in ((t, up < 0), (0.0, up > 0)):
            k.grid(m, lambda u, v: P(lerp(u0, u1, u), v) + nrm(lerp(u0, u1, u), v) * up * h, 1, nv, Y, flip=flip, sway=sway)
        for on, v in zip(ends, (0.0, 1.0)):
            if not on:
                continue
            c, d = P(u0, v), P(u1, v)
            o = (P(u0, v) - P(u0, 0.9 if v else 0.1))
            o.z = 0
            o = o.normalized() * 0.03
            s0 = front if v else back
            for g in (1, 0):
                e = lambda u: nrm(clamp(u, 0.01, 0.99), clamp(v, 0.02, 0.98)) * up * t * g
                q = o * (0.7 + 0.25 * g)
                j = o * (0.4 * (1 - g))                                    # the inner sheet stays inside the outer one
                pts = [c + e(u0) - j, c + q - Z * drop * 0.55, c.lerp(d, 0.5) + q + o - Z * drop, d + q - Z * drop * 0.55, d + e(u1) - j]
                f = (0, 1, 2, 3, 4) if ((pts[1] - pts[0]).cross(pts[3] - pts[1]).dot(o) > 0) == bool(g) else (4, 3, 2, 1, 0)
                k.poly(m, pts, [f], X, sway=[s0, 0.8, 1.0, 0.8, s0])


def logs(k, n=5, rows=3, r=0.1, L=0.55, at=(0, 0, 0), rot=(0, 0, 0)):
    """Stacked firewood, cut ends toward -Y."""
    with k.at(at, rot):
        for j in range(rows):
            for i in range(n - j % 2):
                x = (i - (n - 1 - j % 2) / 2) * r * 1.98
                q, y = r * rr(0.88, 1.06), rr(-0.04, 0.04)
                c = Vector((x, y, r + j * r * 1.72))
                a0 = rr(0, 1)
                ring = lambda yy, s: [c + Vector((math.cos(a0 + TAU * t / 7) * q * s, yy, math.sin(a0 + TAU * t / 7) * q * s)) for t in range(7)]
                k.poly("bark", ring(-L / 2, 1) + ring(L / 2, 1), [(t, t + 7, (t + 1) % 7 + 7, (t + 1) % 7) for t in range(7)], Y)
                k.poly("plank", ring(-L / 2, 1), [tuple(range(7))], X)
                k.poly("plank", ring(L / 2, 1), [tuple(range(7))[::-1]], X)


def sack(k, at, s=1.0, mat="cloth_cream", rot=0.0, lean=0.0, tie=True):
    """Tied grain sack, 0.62 m tall at s = 1."""
    prof = [(0.0, 0.0), (0.19, 0.0), (0.24, 0.1), (0.23, 0.28), (0.17, 0.42), (0.065, 0.485), (0.1, 0.56), (0.12, 0.62), (0.0, 0.57)]
    with k.at(at, (lean, 0, rot), s):
        k.lathe(mat, prof, 9, wob=0.35, edge=[0, 0.3, 0, 0, 0, 0, 0.3, 0.6])
        if tie:
            k.ring("rope", 0.07, 0.022, (0, 0, 0.485), n=8, sides=4)


def millstone(k, r=0.55, t=0.2, at=(0, 0, 0), rot=(0, 0, 0), mat="stone"):
    """Grinding stone lying flat at `at`, eye in the middle."""
    with k.at(at, rot):
        k.lathe(mat, [(0.13, 0.02), (r - 0.04, 0.0), (r, 0.04), (r, t - 0.04), (r - 0.04, t), (0.13, t), (0.13, 0.02)], 16, edge=[0, 1, 0, 1, 0, 0])
        for i in range(8):
            a = TAU * i / 8
            k.plate("stone_dark", [pol(0.2, a, t), pol(r - 0.08, a - 0.05, t), pol(r - 0.08, a + 0.05, t)], Z, 0.006, 0.004, sides=False)


def line(pts, step, closed=False):
    """A smooth line through the points, cut into equal pieces of about `step`."""
    p = [Vector(q) for q in pts]
    n, fine = len(p), []
    for i in range(n if closed else n - 1):
        a, b, c, d = (p[(i - 1) % n], p[i], p[(i + 1) % n], p[(i + 2) % n]) if closed else (p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, n - 1)])
        for j in range(16):
            t = j / 16
            fine.append(((b * 2) + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t * t + (b * 3 - a - c * 3 + d) * t * t * t) * 0.5)
    fine.append(p[0].copy() if closed else p[-1].copy())
    far = [0.0]
    for a, b in zip(fine, fine[1:]):
        far.append(far[-1] + (b - a).length)
    m = max(round(far[-1] / step), 2)
    out, j = [], 0
    for i in range(m if closed else m + 1):
        want = far[-1] * i / m
        while j < len(far) - 2 and far[j + 1] < want:
            j += 1
        out.append(fine[j].lerp(fine[j + 1], clamp((want - far[j]) / max(far[j + 1] - far[j], 1e-9))))
    return out


def coil(k, at, R=0.2, r=0.028, turns=3, rot=(0, 0, 0), mat="rope", tail=None, per=12, sides=6):
    """Coil of rope lying flat: one single rope, round after round, its end tucked in. tail: points (x, y, z) the rope comes from."""
    void = Kit()
    for i in range(turns):                                                 # the dice three separate rings threw once
        void.ring("wood", 1, 0.1, (rr(-0.008, 0.008), rr(-0.008, 0.008), 0), n=3, sides=3)
    with k.at(at, rot), own_dice(*k.M.translation, R, r):
        lean = [Vector((rr(-0.35, 0.35), rr(-0.35, 0.35), 0)) * r for _ in range(turns + 2)]
        pts = []
        for i in range(turns * per + 1):
            t = i / per
            j, f = min(int(t), turns - 1), t - min(int(t), turns - 1)
            up = clamp((f - 0.72) / 0.28)
            up = up * up * (3 - 2 * up) if j < turns - 1 else 0.0
            q = lerp(R - (j % 2) * r * 1.15, R - ((j + 1) % 2) * r * 1.15, up)
            pts.append(pol(q, TAU * t, r * (1 + 1.62 * (j + up))) + lean[j].lerp(lean[j + 1], up))
        end = pts[-1]                                                      # the last hand's breadth dives into the middle
        pts += [end * 0.80 + pol(r * 2.5, TAU * (turns + 0.09)) - Z * r * 0.6, Vector((end.x * 0.55, end.y * 0.55 + r * 3.0, max(end.z - r * 2.4, r)))]
        if tail:
            pts = [Vector(q) for q in tail] + pts
        k.laid(pts, r, sides, mat=mat)


def wound(k, R, r, z0, turns=3, per=10, sides=6, step=None, a0=0.0, tilt=0.0, mat="rope"):
    """One rope wound round a post of radius R, both ends tucked under."""
    step, last = step or r * 1.9, round(turns * per)
    pts = []
    for i in range(last + 1):
        a, t, out, z = a0 + TAU * i / per, i / per, 0.92, 0.0
        if i in (0, last):                                                 # the ends slip in behind the round beside them
            out, z = -0.35, r * (1.1 if i == 0 else -1.1)
        pts.append(pol(R + r * out, a, z0 + step * t + z + tilt * R * math.sin(a)))
    k.laid(pts, r, sides, mat=mat)


def life_ring(k, at, R=0.27, r=0.075, rot=(0, 0, 0), a="cloth_coral", b="cloth_cream"):
    with k.at(at, rot):
        for i in range(8):
            pts = [pol(R, TAU * (i - 0.08 + j * 0.58) / 8) for j in range(3)]
            k.tube(b if i % 2 else a, pts, r, 7, caps=False, up=Z)


def buoy(k, at, r=0.15, a="cloth_coral", b="cloth_cream"):
    """Painted float hanging from its eye at `at`."""
    with k.at(at):
        k.lathe(a, [(0, -r * 2.7), (r * 0.62, -r * 2.45), (r * 0.98, -r * 1.75)], 9)
        k.lathe(b, [(r * 0.98, -r * 1.75), (r, -r * 1.2)], 9)
        k.lathe(a, [(r, -r * 1.2), (r * 0.66, -r * 0.5), (r * 0.18, -r * 0.22), (r * 0.18, 0), (0, 0)], 9)


def ivy(k, path, n, spread=0.2, size=(0.13, 0.2), mat="leaf_prop", blooms=None, normal=(0, -1, 0)):
    """Ivy along a path of points on a surface facing `normal`: a thin stem that winds, two side shoots, about 2 n leaves."""
    pts, nr = [Vector(p) for p in path], Vector(normal)
    side, way = nr.cross(Z).normalized(), [Vector(path[0])]
    for a, b in zip(pts, pts[1:]):
        way += [a.lerp(b, 0.36) + side * rr(-0.07, 0.07), a.lerp(b, 0.70) + side * rr(-0.05, 0.05), b]
    ivy_bunches(k, way, max(n * 2 // 5, 2), spread, size, blooms, normal, mat, 0.013)
    for f in (0.3, 0.62):
        c, s = way[int(f * (len(way) - 1))], random.choice((-1, 1))
        shoot = [c, c + side * s * spread * 0.55 + Z * 0.10, c + side * s * spread * 1.05 + Z * 0.14, c + side * s * spread * 1.35 + Z * 0.05]
        ivy_bunches(k, shoot, max(n // 9, 2), spread * 0.35, (size[0] * 0.75, size[1] * 0.8), None, normal, mat, 0.008)


def ivy_bunches(k, path, n, spread, size, blooms=None, normal=(0, -1, 0), mat="leaf_prop", stem=0.030):
    """Ivy up close: lobed leaves in bunches that overlap, big ones low on the stem, small ones where it still grows."""
    path, nr = [Vector(p) for p in path], Vector(normal)
    side, last = nr.cross(Z).normalized(), len(path) - 1
    k.tube("bark", [p + nr * 0.02 for p in path], [stem * lerp(1, 0.33, i / last) for i in range(last + 1)], 5, up=nr)
    for i in range(n):
        f = (i + rr(0, 1)) / n
        j = min(int(f * last), last - 1)
        a = rr(0, TAU)
        c = path[j].lerp(path[j + 1], f * last - j) + (side * math.cos(a) + Z * math.sin(a)) * spread * rr(0, 1) * (1 - 0.75 * f)
        grow = (1.1 - 0.5 * f) * rr(0.75, 1.15)
        many = random.choice((3, 4, 5, 6)) if f < 0.85 else 2
        for q in range(many):
            t = a + TAU * (q + rr(-0.35, 0.35)) / many
            d = side * math.cos(t) + Z * (0.75 * math.sin(t) - 0.55) + nr * rr(0.10, 0.45)
            at = c + (side * math.cos(t) + Z * math.sin(t)) * rr(0.01, 0.05) + nr * (0.025 + 0.016 * q + rr(0, 0.02))
            l = rr(*size) * grow * (1.0 if q == 0 else rr(0.45, 0.85))
            d, w = d.normalized(), l * rr(0.72, 0.98)
            s = d.cross(nr + (side * rr(-0.4, 0.4) + Z * rr(-0.3, 0.3))).normalized()
            up, low = s.cross(d), rr(0.10, 0.22)
            out = [at, at + d * l * 0.14 + s * w * 0.50 - up * w * low, at + d * l * 0.46 + s * w * 0.27, at + d * l - up * l * low, at + d * l * 0.46 - s * w * 0.27, at + d * l * 0.14 - s * w * 0.50 - up * w * low,
                   at + d * l * 0.36 + up * w * 0.12]
            k.poly(mat, out, [(0, 1, 6), (1, 2, 6), (2, 3, 6), (3, 4, 6), (4, 5, 6), (5, 0, 6)] + ([] if mat.startswith("leaf_") else [(0, 5, 4), (0, 4, 3), (0, 3, 2), (0, 2, 1)]), d,    # leaves are drawn from both sides: no backs
                   edge=[0.3, 0.5, 0.6, 0.6, 0.5, 0.3, 0, 0, 0, 0], sway=[0.05, 0.2, 0.2, 0.4, 0.2, 0.2, 0.15], scale=0.25 if mat == "leaf_prop" else 1.0)
        if blooms and i % 4 == 1:
            look, r = nr + Vector((rr(-0.4, 0.4), 0, rr(-0.2, 0.6))), rr(0.045, 0.07) * 0.72
            k.bloom(blooms, c + nr * 0.13, look, r, sway=0.3)
            with own_dice(*c):                                                    # and a smaller one beside it
                a = rr(0, TAU)
                k.pieces(sw.flower(c + nr * rr(0.10, 0.12) + (side * math.cos(a) + Z * math.sin(a)) * r * 2.1, look + side * rr(-0.5, 0.5), r * 0.78, random, blooms, sway=0.3, calyx=False))


def moss(k, P, spots, mat="moss", h=0.09):
    """Moss cushions creeping over a roof skin: spots of (u, v, radius)."""
    for u, v, r in spots:
        c, up = P(u, v, h), (P(u, v, 1) - P(u, v, 0)).normalized()
        with k.at(c, up.to_track_quat("Z", "Y").to_euler(), (r * rr(0.9, 1.25), r * rr(0.85, 1.1), r * 0.42)):
            k.lathe(mat, [(1.0, -0.3), (0.9, 0.45), (0.5, 0.88), (0, 1)], 9, wob=0.55)


def rope(k, a, b, r=0.022, sag=0.0, n=6, sides=5, sway=None, mat="rope", plain=False):
    a, b = Vector(a), Vector(b)
    pts = [a.lerp(b, i / n) - Z * sag * 4 * (i / n) * (1 - i / n) for i in range(n + 1)]
    k.tube(mat, pts, r, sides, sway=sway, plain=plain)


def bunting(k, a, b, sag=0.35, n=9, size=0.3, slots=("cloth_coral", "cloth_cream", "cloth_teal", "cloth_mustard"), out=(0, -1, 0)):
    """String of little pennants between two points, free tips swaying."""
    a, b, out = Vector(a), Vector(b), Vector(out)
    if (b - a).cross(Z).dot(out) < 0:
        a, b = b, a
    on = lambda f: a.lerp(b, f) - Z * sag * 4 * f * (1 - f)
    k.tube("rope", [on(i / 10) for i in range(11)], 0.014, 4, sway=lambda f: 0.5 * math.sin(math.pi * f))
    for i in range(n):
        f0, f1 = (i + 0.12) / n, (i + 0.88) / n
        p, q = on(f0), on(f1)
        t = (p + q) / 2 - Z * size * rr(0.9, 1.1) + out * rr(-0.03, 0.06)
        m = (p + q) / 2 + out * 0.02
        s0, base = 0.5 * math.sin(math.pi * (f0 + f1) / 2), 0.012
        vs = [p + out * base, m + out * base, q + out * base, t + out * base, p - out * base, m - out * base, q - out * base, t - out * base]
        k.poly(slots[i % len(slots)], vs, [(0, 3, 1), (1, 3, 2), (5, 7, 4), (6, 7, 5), (0, 4, 7, 3), (3, 7, 6, 2)], Z, sway=[s0, s0, s0, 1, s0, s0, s0, 1])


def rail(k, pts, h=0.95, mat="wood", post=0.1, every=1, top=0.11, mid=True, closed=False, ups=None, skip_first=False, skip_last=False):
    """Posts, handrail and mid rail along points on the floor."""
    pts = [Vector(p) for p in pts]
    n = len(pts)
    for i, p in enumerate(pts):
        if i % every or (skip_first and i == 0) or (skip_last and i == n - 1):
            continue
        k.box(mat, (post, post, h - 0.04), p + Z * (h - 0.04) / 2, (rr(-0.012, 0.012), rr(-0.012, 0.012), rr(-0.1, 0.1)), 0.018, ("-z", "+z"), grain=Z)
    line = list(pts)
    if not closed:                                 # the handrail runs a little past the end posts and hides their tops
        for i, j in ((0, 1), (-1, -2)):
            line[i] = pts[i] + (pts[i] - pts[j]).normalized() * (post / 2 + 0.03)
    k.sweep(mat, [p + Z * (h - 0.03) for p in line], rect(max(top, post + 0.015), 0.075, 0.018), Z, closed=closed)
    if mid:
        k.bar(mat, [p + Z * h * 0.5 for p in pts], 0.045, 0.075, closed=closed)


# ------------------------------------------------------------------ collision
def col_box(k, size, at, rot=(0, 0, 0)):
    x, y, z = (s / 2 for s in size)
    vs = [((x if i & 1 else -x), (y if i & 2 else -y), (z if i & 4 else -z)) for i in range(8)]
    with k.at(at, rot):
        k.poly("stone", vs, [f[2] for f in _FACES.values()], rnd=0.5)


def col_strip(k, left, right, depth):
    """Closed walkable band between two edge lines (left and right seen while walking), `depth` thick."""
    n = len(left)
    vs = [Vector(p) for p in left] + [Vector(p) for p in right]
    vs += [p - Z * depth for p in vs[:2 * n]]
    f = []
    for i in range(n - 1):
        l, r, d = i, n + i, 2 * n
        f += [(l, r, r + 1, l + 1), (l + d, l + 1 + d, r + 1 + d, r + d), (l, l + 1, l + 1 + d, l + d), (r, r + d, r + 1 + d, r + 1)]
    f += [(0, 2 * n, 3 * n, n), (n - 1, 2 * n - 1, 4 * n - 1, 3 * n - 1)]
    k.poly("stone", vs, f, rnd=0.5)


def col_wall(k, pts, h, t=0.12, closed=False):
    """Upright collision band standing on a line of points."""
    pts = [Vector(p) + Z * h / 2 for p in pts]
    k.sweep("stone", pts, [(-t / 2, -h / 2), (t / 2, -h / 2), (t / 2, h / 2), (-t / 2, h / 2)], Z, closed=closed, chamfers=False, rnd=0.5)


# ------------------------------------------------------------------ output
def done(name, group, kit, children=None, floor=0.0, **kw):
    """kit: Kit. children: {name: (Kit, pivot)}. Bakes, exports and previews through swlib.finish()."""
    kids = {c: dict(parts=ck.parts(), pivot=pv) for c, (ck, pv) in (children or {}).items()}
    n = kit.tris() + sum(ck.tris() for c, (ck, pv) in (children or {}).items() if not c.startswith("col_"))
    print(f"VISIBLE {name} tris={n} {' '.join(kit.log)}")
    FLOOR["z"] = floor
    kw.setdefault("smooth", 50)
    kw.setdefault("rays", 28)
    return sw.finish(name, group, kit.parts(), kids, **kw)
