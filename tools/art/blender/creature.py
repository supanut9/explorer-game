"""Creature toolkit for Stillwind: sculpt with soft distance fields, then turn the sculpt into game geometry.

How a creature is made
  1. Field      a list of balls, tapered limbs and ears that melt into each other (smooth union).
  2. skin()     the field becomes triangles whose size follows the curvature, so ears and paws stay crisp and the
                belly stays cheap. The result is exactly symmetric.
  3. Paint      colour areas are fields too. The mesh is cut along their border, so borders are clean curves.
  4. weights()  every ball and limb knows its bone. Skin weights come from the distance to those parts and are then
                relaxed over the surface, so joints bend softly and the left leg never pulls the right one.
  5. finish_rig() joins skin + eyes + hooves, bakes shade, exports, renders the preview and the pose test.

Axes are swlib's: metres, Z up, front faces -Y, the animal's own left is +X.
"""
import math
import os
import random

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

import swlib as sw

GROUP = "Animals"
VERBOSE = True
FLIP = np.array([-1.0, 1.0, 1.0])


def V(*p):
    return np.array(p, dtype=np.float64)


def unit(v):
    v = np.asarray(v, dtype=np.float64)
    return v / max(np.linalg.norm(v), 1e-12)


def smin(a, b, k):
    if k <= 0:
        return np.minimum(a, b)
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k * 0.25


def smax(a, b, k):
    return -smin(-a, -b, k)


def step(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def tri(x):
    """Triangle wave 0..1..0 with period 1, for zigzag fur borders."""
    return 1 - np.abs((x % 1.0) * 2 - 1)


def shifted(d):
    """Shorthand for building a head around another centre: h(x, y, z) -> moved point."""
    return lambda x, y, z: (x + d[0], y + d[1], z + d[2])


def near(points, r):
    """Region function: closer than r to any of the points (left side, mirrored)."""
    C = np.array(points, float).reshape(-1, 3)

    def f(P):
        Q = np.abs(P * V(1, 0, 0)) + P * V(0, 1, 1)
        return np.min([np.linalg.norm(Q - c, axis=1) for c in C], axis=0) - r
    return f


def flip_name(b):
    if b is None:
        return None
    for a, c in (("_fl", "_fr"), ("_bl", "_br"), ("_l", "_r")):
        i = b.find(a)
        if i >= 0 and (i + len(a) == len(b) or b[i + len(a)] == "_"):
            return b[:i] + c + b[i + len(a):]
    return b


# ------------------------------------------------------------------ distance functions
def d_ball(c, r, rot=None):
    c = np.asarray(c, float)
    r = np.full(3, float(r)) if np.isscalar(r) else np.asarray(r, float)
    R = np.array(Euler(rot).to_matrix()) if rot else None

    def f(P):
        q = P - c
        if R is not None:
            q = q @ R
        k0 = np.sqrt(((q / r) ** 2).sum(1))
        k1 = np.sqrt(((q / (r * r)) ** 2).sum(1))
        return np.where(k0 < 1e-6, -r.min(), k0 * (k0 - 1) / np.maximum(k1, 1e-9))
    return f


def d_cone(a, b, ra, rb, flat=None):
    """Tapered limb with round ends. flat = (axis, factor) squashes the section along that axis."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    ba = b - a
    l2 = max(ba @ ba, 1e-12)
    rr = ra - rb
    a2 = l2 - rr * rr
    if a2 <= 1e-10:
        return d_ball(a if ra > rb else b, max(ra, rb))
    if flat is not None:
        n, k = unit(flat[0]), flat[1]

    def f(P):
        pa = P - a
        if flat is not None:
            t = np.clip((pa @ ba) / l2, 0, 1)
            s = pa @ n - t * (ba @ n)
            pa = pa + (s * (1 / k - 1))[:, None] * n
        y = pa @ ba
        z = y - l2
        x2 = ((pa * l2 - ba * y[:, None]) ** 2).sum(1)
        y2, z2 = y * y * l2, z * z * l2
        kk = np.sign(rr) * rr * rr * x2
        d = (np.sqrt(np.maximum(x2 * a2 / l2, 0)) + y * rr) / l2 - ra
        d = np.where(np.sign(y) * a2 * y2 < kk, np.sqrt(x2 + y2) / l2 - ra, d)
        d = np.where(np.sign(z) * a2 * z2 > kk, np.sqrt(x2 + z2) / l2 - rb, d)
        if flat is not None:
            c = np.clip(y / l2, 0, 1)[:, None] * ba
            q = pa - c
            m = np.maximum(np.linalg.norm(q, axis=1), 1e-9)
            un = np.abs(s) / k / m
            d = d / np.sqrt(np.maximum(1 - un * un, 0) + (un / k) ** 2)
        return d
    return f


def resample(pts, radii, n):
    """Catmull-Rom through the points (and radii), n pieces per span. Returns points, radii, source span."""
    pts = [np.asarray(p, float) for p in pts]
    rad = [radii] * len(pts) if np.isscalar(radii) else list(radii)
    if n <= 1 or len(pts) < 3:
        return pts, rad, list(range(len(pts) - 1))
    Q = [np.append(p, r) for p, r in zip(pts, rad)]
    Q = [2 * Q[0] - Q[1]] + Q + [2 * Q[-1] - Q[-2]]
    out, span = [], []
    for i in range(1, len(Q) - 2):
        p0, p1, p2, p3 = Q[i - 1:i + 3]
        for j in range(n):
            t = j / n
            out.append(0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3))
            span.append(i - 1)
    out.append(Q[-2])
    lo = min(rad) * 0.6
    return [q[:3] for q in out], [max(float(q[3]), lo) for q in out], span


def d_chain(pts, radii, n=3, flat=None):
    P2, R2, span = resample(pts, radii, n)
    segs = [d_cone(P2[i], P2[i + 1], R2[i], R2[i + 1], flat) for i in range(len(P2) - 1)]

    def f(P):
        d = segs[0](P)
        for s in segs[1:]:
            d = np.minimum(d, s(P))
        return d
    f.segs, f.span = segs, span
    return f


def d_fluff(pts, radii, lobes=5, amp=0.10, twist=0.35, hems=(), n=4, fade=(0.12, 0.35)):
    """A bushy tail: a tapered chain whose surface swells into twisting locks. hems = [(where 0..1, zigzag points, zigzag depth, step)]
    lets a layer of fur end in a zigzag skirt over the next one. f.hem(i) is the distance along the tail to that border (< 0 beyond it)."""
    P2, R2, _ = resample(pts, radii, n)
    P2, R2 = np.array(P2), np.array(R2)
    A, B = P2[:-1], P2[1:]
    ln = np.linalg.norm(B - A, axis=1)
    L = np.concatenate([[0], np.cumsum(ln)])
    G = (B - A) / ln[:, None]
    X = np.array([unit(V(1, 0, 0) - g * g[0]) for g in G])
    U = np.cross(X, G)
    segs = [d_cone(A[i], B[i], R2[i], R2[i + 1]) for i in range(len(A))]

    def coords(P):
        D = np.stack([s(P) for s in segs], 1)
        i = D.argmin(1)
        q = P - A[i]
        t = np.clip((q * G[i]).sum(1) / ln[i], -0.5, 1.5)
        s = (L[i] + t * ln[i]) / L[-1]
        # frames are blended between segments, otherwise the locks would break at the joints
        phi = np.arctan2((q * X[i]).sum(1), (q * U[i]).sum(1)) / (2 * math.pi)
        return D.min(1), s, phi, np.interp(np.clip(s, 0, 1) * L[-1], L, R2)

    def zig(s, phi, h):
        at, pts_, deep, _ = h
        return at + deep * (tri(phi * pts_) - 0.5) - s

    def f(P):
        d, s, phi, r = coords(P)
        k = step(fade[0], fade[1], s)
        w = np.sqrt(np.cos(math.pi * (lobes * phi + twist * lobes * s)) ** 2 + 0.05)
        out = amp * r * k * (w - 0.6)
        for h in hems:
            z = zig(s, phi, h)
            out += h[3] * r * (np.exp(-np.maximum(z, 0) / 0.16) * step(-0.02, 0.012, z))
        return d - out

    def hem(i, shift=0.0):
        def g(P):
            _, s, phi, _ = coords(P)
            return (zig(s, phi, hems[i]) + shift) * L[-1]
        return g
    f.hem, f.segs, f.span = hem, segs, list(range(len(segs)))
    return f


# ------------------------------------------------------------------ field
class Field:
    """Parts melt into each other in the order they are added; k is the width of the melt in metres."""

    def __init__(self):
        self.items, self.parts = [], []

    def add(self, fn, k=0.0, bone=None, op="add", mirror=False):
        todo = [(fn, bone)]
        if mirror:
            todo.append((lambda P, g=fn: g(P * FLIP), flip_name(bone)))
        for g, b in todo:
            self.items.append((g, k, op))
            if op == "add" and b:
                self.parts.append((b, g))
        return self

    def ball(self, c, r, k=0.0, bone=None, rot=None, mirror=False, op="add"):
        return self.add(d_ball(c, r, rot), k, bone, op, mirror)

    def cone(self, a, b, ra, rb, k=0.0, bone=None, mirror=False, op="add", flat=None):
        return self.add(d_cone(a, b, ra, rb, flat), k, bone, op, mirror)

    def chain(self, pts, radii, k=0.0, bone=None, mirror=False, op="add", n=3, flat=None):
        """bone may be one name or one per span of pts."""
        f = d_chain(pts, radii, n, flat)
        for g, m in ((f, False), (lambda P: f(P * FLIP), True)):
            if m and not mirror:
                continue
            self.items.append((g, k, op))
            if op != "add" or bone is None:
                continue
            names = [bone] * (len(pts) - 1) if isinstance(bone, str) else list(bone)
            for s, i in zip(f.segs, f.span):
                self.parts.append((flip_name(names[i]) if m else names[i], (lambda P, s=s: s(P * FLIP)) if m else s))
        return self

    def locks(self, rows, k=0.02, bone=None, tip=0.004, flat=None):
        """Pointed fur locks fused into the sculpt. rows = [(start, tip, radius)] on the left side or on x = 0; mirrored when off centre.
        Returns the tips: hand them to skin(pins=..) so they stay sharp."""
        for a, b, r in rows:
            self.cone(a, b, r, tip, k, bone, mirror=abs(a[0]) + abs(b[0]) > 1e-6, flat=flat)
        return [b for _, b, _ in rows]

    def lobes(self, rows, k=0.024, bone=None, flat=None):
        """Round clumps of a soft coat. rows = [(start, end, radius at the start, radius at the end)] on the left side or on x = 0; mirrored when
        off centre. bone may be a tuple: then the clump follows these bones in equal shares. Returns the ends, for zones of finer triangles."""
        for a, b, r, q in rows:
            names = [bone] if bone is None or isinstance(bone, str) else list(bone)
            mirror = abs(a[0]) + abs(b[0]) > 1e-6
            self.cone(a, b, r, q, k, names[0], mirror=mirror, flat=flat)
            made = self.parts[-2 if mirror else -1:]
            for n in names[1:]:
                self.parts += [(flip_name(n) if i else n, fn) for i, (_, fn) in enumerate(made)]
        return [b for _, b, _, _ in rows]

    def group(self, other, k=0.0, op="add"):
        self.items.append((other, k, op))
        self.parts += other.parts
        return self

    def __call__(self, P):
        P = np.asarray(P, float).reshape(-1, 3)
        d = None
        for fn, k, op in self.items:
            e = fn(P)
            if d is None:
                d = e
            elif op == "add":
                d = smin(d, e, k)
            elif op == "sub":
                d = smax(d, -e, k)
            else:
                d = smax(d, e, k)
        return d

    def grad(self, P, h=1e-3):
        P = np.asarray(P, float).reshape(-1, 3)
        T = np.array([[1, -1, -1], [-1, -1, 1], [-1, 1, -1], [1, 1, 1]], float)
        d = self(np.concatenate([P + t * h for t in T])).reshape(4, -1)
        return (d[..., None] * T[:, None]).sum(0) / (4 * h)

    def normal(self, P, h=1e-3):
        g = self.grad(P, h)
        return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)

    def snap(self, P, h=1e-3, it=6, cap=None):
        """Move points to the surface along the gradient."""
        P = np.array(P, float).reshape(-1, 3)
        for _ in range(it):
            g = self.grad(P, h)
            s = (self(P) / np.maximum((g ** 2).sum(1), 0.05))[:, None] * g
            if cap is not None:
                m = np.maximum(np.linalg.norm(s, axis=1, keepdims=True), 1e-12)
                s *= np.minimum(1, cap / m)
            P -= s
        return P

    def hit(self, origin, direction, far=10.0):
        """First surface point met when walking from `origin` along `direction` (start outside)."""
        o, d = np.asarray(origin, float), unit(direction)
        t = 0.0
        for _ in range(200):
            s = float(self((o + d * t)[None])[0])
            if s < 1e-5:
                break
            t += s * 0.7
            if t > far:
                break
        return o + d * t


# ------------------------------------------------------------------ field -> dense mesh
def _dense(field, lo, hi, h, half=True, block=8):
    lo, hi = np.array(lo, float), np.array(hi, float)
    if half:
        lo[0] = -3.0 * h
    nb = np.ceil((hi - lo) / h / block).astype(int) + 1
    ax = [lo[i] + (np.arange(nb[i]) * block + (block - 1) / 2) * h for i in range(3)]
    C = np.stack(np.meshgrid(*ax, indexing="ij"), -1).reshape(-1, 3)
    dc = field(C)
    keep = np.abs(dc) < block * h * 0.87 * 1.9
    D = np.repeat(np.repeat(np.repeat(dc.reshape(nb), block, 0), block, 1), block, 2)
    off = np.stack(np.meshgrid(*[np.arange(block)] * 3, indexing="ij"), -1).reshape(-1, 3)
    ids = np.stack(np.unravel_index(np.nonzero(keep)[0], nb), 1)
    for s in range(0, len(ids), 700):
        b = ids[s:s + 700]
        G = (b[:, None] * block + off[None]).reshape(-1, 3)
        D[G[:, 0], G[:, 1], G[:, 2]] = field(lo + G * h)
    return _nets(D, lo, h)


def _nets(D, lo, h):
    S = D < 0
    c = np.zeros(tuple(n - 1 for n in S.shape), np.int8)
    cor = [(i, j, k) for i in (0, 1) for j in (0, 1) for k in (0, 1)]
    nx, ny, nz = c.shape
    for i, j, k in cor:
        c += S[i:i + nx, j:j + ny, k:k + nz]
    act = (c > 0) & (c < 8)
    ids = np.full(act.shape, -1, np.int64)
    ci = np.argwhere(act)
    ids[act] = np.arange(len(ci))
    acc, cnt = np.zeros((len(ci), 3)), np.zeros(len(ci))
    for o1 in cor:
        for a in range(3):
            if o1[a]:
                continue
            o2 = list(o1)
            o2[a] = 1
            q1, q2 = ci + np.array(o1), ci + np.array(o2)
            d1, d2 = D[q1[:, 0], q1[:, 1], q1[:, 2]], D[q2[:, 0], q2[:, 1], q2[:, 2]]
            m = (d1 < 0) != (d2 < 0)
            t = d1[m] / (d1[m] - d2[m])
            acc[m] += np.array(o1) + t[:, None] * (np.array(o2) - np.array(o1))
            cnt[m] += 1
    P = lo + (ci + acc / cnt[:, None]) * h
    quads = []
    for a in range(3):
        b, d = (a + 1) % 3, (a + 2) % 3
        s0 = np.take(S, range(S.shape[a] - 1), a)
        s1 = np.take(S, range(1, S.shape[a]), a)
        e = np.argwhere(s0 != s1)
        e = e[(e[:, b] > 0) & (e[:, d] > 0) & (e[:, b] < S.shape[b] - 1) & (e[:, d] < S.shape[d] - 1)]
        up = s0[e[:, 0], e[:, 1], e[:, 2]]
        ring = []
        for db, dd in ((1, 1), (0, 1), (0, 0), (1, 0)):
            q = e.copy()
            q[:, b] -= db
            q[:, d] -= dd
            ring.append(ids[q[:, 0], q[:, 1], q[:, 2]])
        q = np.stack(ring, 1)
        quads.append(np.where(up[:, None], q, q[:, ::-1]))
    return P, np.concatenate(quads)


def _bm(P, F):
    me = bpy.data.meshes.new("t")
    me.from_pydata(P.tolist(), [], F.tolist())
    bm = bmesh.new()
    bm.from_mesh(me)
    bpy.data.meshes.remove(me)
    return bm


def _triangulate(bm):
    f = [f for f in bm.faces if len(f.verts) > 3]
    if f:
        bmesh.ops.triangulate(bm, faces=f, quad_method="SHORT_EDGE", ngon_method="BEAUTY")


def _co(bm):
    return np.array([v.co[:] for v in bm.verts], dtype=np.float64).reshape(-1, 3)


def _edges(bm):
    bm.verts.index_update()
    return np.array([(e.verts[0].index, e.verts[1].index) for e in bm.edges], dtype=np.int64).reshape(-1, 2)


# ------------------------------------------------------------------ dense mesh -> game triangles
class _Size:
    """Target edge length everywhere on the sculpt, scaled so the triangle count meets the budget."""

    def __init__(self, field, bm, budget, lmin, lmax, borders, h, grade=0.35, round_=0.95, zones=()):
        P, E = _co(bm), _edges(bm)
        N = field.normal(P, h * 0.6)
        ln = np.maximum(np.linalg.norm(P[E[:, 0]] - P[E[:, 1]], axis=1), 1e-9)
        k = np.linalg.norm(N[E[:, 0]] - N[E[:, 1]], axis=1) / ln
        K = np.full(len(P), 1e-3)
        np.maximum.at(K, E[:, 0], k)
        np.maximum.at(K, E[:, 1], k)
        for _ in range(2):
            s, c = K.copy(), np.ones(len(P))
            np.add.at(s, E[:, 0], K[E[:, 1]])
            np.add.at(s, E[:, 1], K[E[:, 0]])
            np.add.at(c, E[:, 0], 1)
            np.add.at(c, E[:, 1], 1)
            K = np.maximum(K * 0.75, s / c)
        cap = np.clip(round_ / K, lmin, lmax)
        low = np.full(len(P), lmin)
        for fn, l0, l1 in zones:
            m = fn(P) < 0
            low = np.where(m, l0, low)
            cap = np.where(m, np.clip(cap, l0, l1), cap)
        for fn, l, w in borders:
            d = np.abs(fn(P))
            cap = np.minimum(cap, np.where(d < w, l, lmax))
        self.K = K
        tri_ = np.array([[v.index for v in f.verts] for f in bm.faces])
        A = 0.5 * np.linalg.norm(np.cross(P[tri_[:, 1]] - P[tri_[:, 0]], P[tri_[:, 2]] - P[tri_[:, 0]]), axis=1)

        def sizes(tol):
            L = np.clip(np.sqrt(8 * tol / K), low, np.maximum(cap, low))
            for _ in range(14):
                M = L.copy()
                np.minimum.at(M, E[:, 0], L[E[:, 1]] + grade * ln)
                np.minimum.at(M, E[:, 1], L[E[:, 0]] + grade * ln)
                L = M
            return L
        count = lambda L: (A / (0.433 * L[tri_].mean(1) ** 2)).sum() * 1.06
        want = budget * 0.94
        # when the asked detail does not fit the budget, everything gets coarser together
        self.scale = 1.0
        while count(sizes(0.5 * lmax)) > want and self.scale < 2.5:
            self.scale *= 1.05
            cap, low = cap * 1.05, low * 1.05
        a, b = 1e-7 * lmax, 0.5 * lmax
        for _ in range(22):
            m = math.sqrt(a * b)
            a, b = (m, b) if count(sizes(m)) > want else (a, m)
        self.L = sizes(b)
        self.kd = KDTree(len(P))
        for i, p in enumerate(P):
            self.kd.insert(p, i)
        self.kd.balance()

    def __call__(self, P):
        return np.array([self.L[self.kd.find(p)[1]] for p in P])


def _remesh(bm, field, size, h, iters=7, half=True):
    """Even, well shaped triangles of the wanted size, all vertices on the sculpt."""
    for it in range(iters):
        P, E = _co(bm), _edges(bm)
        L = size(P)
        ln = np.linalg.norm(P[E[:, 0]] - P[E[:, 1]], axis=1)
        le = np.minimum(L[E[:, 0]], L[E[:, 1]]) * 0.5 + 0.25 * (L[E[:, 0]] + L[E[:, 1]])
        bm.edges.ensure_lookup_table()
        long = [bm.edges[i] for i in np.nonzero(ln > 1.38 * le)[0]]
        if long:
            bmesh.ops.subdivide_edges(bm, edges=long, cuts=1)
            _triangulate(bm)
        for _ in range(3):
            if not _collapse(bm, size):
                break
        _flip(bm)
        for _ in range(3):
            _relax(bm, field, h, half)
    _flip(bm)
    _relax(bm, field, h, half, 0.3)
    return bm


def _collapse(bm, size):
    P, E = _co(bm), _edges(bm)
    L = size(P)
    ln = np.linalg.norm(P[E[:, 0]] - P[E[:, 1]], axis=1)
    le = 0.5 * (L[E[:, 0]] + L[E[:, 1]])
    ratio = ln / le
    bm.edges.ensure_lookup_table()
    edges = list(bm.edges)
    locked, target = set(), {}
    for i in np.argsort(ratio):
        if ratio[i] >= 0.70:
            break
        e = edges[i]
        a, b = e.verts
        if a in locked or b in locked:
            continue
        ba, bb = a.is_boundary, b.is_boundary
        if ba and bb and not e.is_boundary:
            continue
        na = {x.other_vert(a) for x in a.link_edges}
        nb = {x.other_vert(b) for x in b.link_edges}
        com = na & nb
        if len(com) != (1 if e.is_boundary else 2) or any(len(c.link_edges) <= 4 and not c.is_boundary for c in com):
            continue
        p = a.co.copy() if ba and not bb else b.co.copy() if bb and not ba else (a.co + b.co) / 2
        lim = 1.45 * le[i]
        if any((n.co - p).length > lim for n in (na | nb) - {a, b}):
            continue
        ok = True
        for v in (a, b):
            for f in v.link_faces:
                if a in f.verts and b in f.verts:
                    continue
                q = [p if x is v else x.co for x in f.verts]
                n = (q[1] - q[0]).cross(q[2] - q[0])
                if n.length < 1e-14 or n.normalized().dot(f.normal) < 0.35:
                    ok = False
                    break
            if not ok:
                break
        if not ok:
            continue
        keep, drop = (a, b) if ba or not bb else (b, a)
        keep.co = p
        target[drop] = keep
        locked |= na | nb | {a, b}
    if target:
        bmesh.ops.weld_verts(bm, targetmap=target)
        bm.normal_update()
    return len(target)


def _angle(p, q, r):
    a, b = q - p, r - p
    m = a.length * b.length
    return a.dot(b) / m if m > 1e-16 else 1.0


def _flip(bm):
    bm.normal_update()
    val = {v: len(v.link_edges) for v in bm.verts}
    bd = {v: v.is_boundary for v in bm.verts}
    for e in list(bm.edges):
        if not e.is_valid or len(e.link_faces) != 2:
            continue
        f1, f2 = e.link_faces
        a, b = e.verts
        c = next(v for v in f1.verts if v is not a and v is not b)
        d = next(v for v in f2.verts if v is not a and v is not b)
        if c is d or (bd[c] and bd[d]) or bm.edges.get((c, d)):
            continue

        def dev(v, k):
            return (val[v] + k - (4 if bd[v] else 6)) ** 2
        gain = dev(a, 0) + dev(b, 0) + dev(c, 0) + dev(d, 0) - dev(a, -1) - dev(b, -1) - dev(c, 1) - dev(d, 1)
        # worst corner before and after (cosine: bigger = sharper)
        w0 = max(_angle(a.co, b.co, c.co), _angle(b.co, a.co, c.co), _angle(c.co, a.co, b.co), _angle(a.co, b.co, d.co), _angle(b.co, a.co, d.co), _angle(d.co, a.co, b.co))
        w1 = max(_angle(c.co, d.co, a.co), _angle(d.co, c.co, a.co), _angle(a.co, c.co, d.co), _angle(c.co, d.co, b.co), _angle(d.co, c.co, b.co), _angle(b.co, c.co, d.co))
        if gain * 0.05 + (w0 - w1) <= 0.02 or w1 > 0.97:
            continue
        n0 = (f1.normal + f2.normal).normalized()
        n1, n2 = (d.co - c.co).cross(a.co - c.co), (b.co - c.co).cross(d.co - c.co)
        if n1.length < 1e-14 or n2.length < 1e-14:
            continue
        n1.normalize()
        n2.normalize()
        if n1.dot(n0) < 0:
            n1, n2 = -n1, -n2
        lim = min(f1.normal.dot(n0), 0.95) - 0.12
        if n1.dot(n0) < lim or n2.dot(n0) < lim:
            continue
        ne = bmesh.utils.edge_rotate(e, True)
        if ne is None:
            continue
        val[a] -= 1
        val[b] -= 1
        val[c] += 1
        val[d] += 1
        for f in ne.link_faces:
            f.normal_update()


def _relax(bm, field, h, half, lam=0.6):
    P, E = _co(bm), _edges(bm)
    bd = np.array([v.is_boundary for v in bm.verts])
    be = np.array([e.is_boundary for e in bm.edges])
    acc, cnt = np.zeros_like(P), np.zeros(len(P))
    for i, j in ((0, 1), (1, 0)):
        use = ~bd[E[:, i]] | be
        np.add.at(acc, E[use, i], P[E[use, j]])
        np.add.at(cnt, E[use, i], 1)
    d = acc / np.maximum(cnt, 1)[:, None] - P
    n = field.normal(P, h * 0.5)
    d -= (d * n).sum(1, keepdims=True) * n
    Q = P + d * lam
    if half:
        Q[bd, 0] = 0
    Q = field.snap(Q, h * 0.25, 2, h * 3)
    if half:
        Q[bd, 0] = 0
        Q[~bd, 0] = np.maximum(Q[~bd, 0], h * 0.12)
    for v, q in zip(bm.verts, Q):
        v.co = q
    bm.normal_update()


def _outward(bm, field, h):
    """Turn every separate island so that its faces look out of the sculpt; returns how many faces still look in."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    C = np.array([f.calc_center_median()[:] for f in bm.faces])
    G = field.normal(C, h * 0.5)
    bm.faces.index_update()
    seen, back = set(), 0
    for f0 in bm.faces:
        if f0.index in seen:
            continue
        isle, todo = [], [f0]
        seen.add(f0.index)
        while todo:
            f = todo.pop()
            isle.append(f)
            for e in f.edges:
                for q in e.link_faces:
                    if q.index not in seen:
                        seen.add(q.index)
                        todo.append(q)
        bad = sum(1 for f in isle if f.normal.dot(Vector(G[f.index])) < 0)
        if bad > len(isle) * 0.5:
            for f in isle:
                f.normal_flip()
            bad = len(isle) - bad
        back += bad
    return back


def _heal(bm, field, h, layers=(), passes=10):
    """Weld doubled edges and collapse triangles that fold over, so no face looks into the body. Returns (found, left)."""
    first = None
    if os.environ.get('NOHEAL'):
        return 0, 0
    for step_ in range(passes + 1):
        bm.normal_update()
        fs = list(bm.faces)
        bm.verts.index_update()
        T = np.array([[v.index for v in f.verts] for f in fs])
        F = np.array([f.normal[:] for f in fs])
        d = (F * field.normal(_co(bm), h * 0.5)[T].mean(1)).sum(1)
        c = (F * field.normal(np.array([f.calc_center_median()[:] for f in fs]), h * 0.5)).sum(1)
        way = np.sign(d.sum())
        d = np.maximum(d * way, c * way)                 # at a thin tip one of the two may be mistaken
        back = [fs[i] for i in np.argsort(d) if d[i] < 0]
        twin = [e for e in bm.edges if len(e.link_faces) > 2]
        n = len(back) + len(twin)
        first = n if first is None else first
        if not n or step_ == passes:
            return first, n
        locked, target = set(), {}
        for e in twin + [min(f.edges, key=lambda e: e.calc_length()) for f in back]:
            a, b = e.verts
            ring = {v for x in (a, b) for k in x.link_edges for v in k.verts}
            if ring & locked:
                continue
            ba, bb = a.is_boundary, b.is_boundary
            if ba and bb and not e.is_boundary:
                continue
            za, zb = (sum(1 for l in layers if v[l] == 0.0) + 10 * v.is_boundary for v in (a, b))
            keep, drop = (a, b) if za >= zb else (b, a)
            if za == zb:
                keep.co = (a.co + b.co) / 2
            target[drop] = keep
            locked |= ring
        if not target:
            return first, n
        bmesh.ops.weld_verts(bm, targetmap=target)
        loose = [v for v in bm.verts if not v.link_faces]
        if loose:
            bmesh.ops.delete(bm, geom=loose, context="VERTS")


# ------------------------------------------------------------------ colour borders
def _cut(bm, vals, layer, others, field, h, snap=0.24):
    """Split faces along vals == 0. Vertices close to the border slide onto it, so no slivers appear."""
    for v, x in zip(bm.verts, vals):
        v[layer] = float(x)
    moved = set()
    for e in sorted((e for e in bm.edges if e.verts[0][layer] * e.verts[1][layer] < 0), key=lambda e: min(abs(e.verts[0][layer]), abs(e.verts[1][layer]))):
        a, b = e.verts
        fa, fb = a[layer], b[layer]
        if fa * fb >= 0:
            continue
        t = fa / (fa - fb)
        v, o, s = (a, b, t) if t < 0.5 else (b, a, 1 - t)
        if s < snap and v not in moved and all(abs(v[l]) > 1e-9 for l in others) and not v.is_boundary:
            v.co = v.co.lerp(o.co, s)
            for l in others:
                v[l] = v[l] * (1 - s) + o[l] * s
            v[layer] = 0.0
            moved.add(v)
    new = []
    for e in [e for e in bm.edges if e.verts[0][layer] * e.verts[1][layer] < 0]:
        a, b = e.verts
        fa, fb = a[layer], b[layer]
        t = fa / (fa - fb)
        keep = [(l, a[l] * (1 - t) + b[l] * t) for l in others]
        _, v = bmesh.utils.edge_split(e, a, t)
        for l, x in keep:
            v[l] = x
        v[layer] = 0.0
        new.append(v)
    for f in list(bm.faces):
        z = [v for v in f.verts if v[layer] == 0.0]
        if len(z) == 2 and len(f.verts) > 3 or (len(z) == 2 and any(v[layer] < 0 for v in f.verts) and any(v[layer] > 0 for v in f.verts)):
            if not any(set(e.verts) == set(z) for e in f.edges):
                try:
                    bmesh.utils.face_split(f, z[0], z[1])
                except ValueError:
                    pass
    _triangulate(bm)
    if new or moved:
        vs = [v for v in list(moved) + new if v.is_valid]
        Q = field.snap(np.array([v.co[:] for v in vs]), h * 0.3, 2, h)
        for v, q in zip(vs, Q):
            v.co = q
    bm.normal_update()


class Paint:
    """A colour area: `fn(P) < 0` inside. `fine` is the edge length near its border, 0 keeps the sculpt's own size."""

    def __init__(self, material, fn, fine=0.0, width=0.0):
        self.material, self.fn, self.fine, self.width = material, fn, fine, width


def skin(name, field, box, voxel, budget, base, paints=(), lmin=None, lmax=None, half=True, nstep=None, iters=7, zones=(), round_=0.95, pins=()):
    """Sculpt -> mesh object with clean colour borders. box = (lo, hi) around the sculpt.
    zones = [(fn, shortest, longest edge)] steers the triangle size where fn(P) < 0. pins = tips that must stay sharp."""
    paints = list(paints)
    P, Q = _dense(field, box[0], box[1], voxel, half)
    bm = _bm(P, Q)
    _triangulate(bm)
    if half:
        for v in bm.verts:
            if abs(v.co.x) < voxel * 0.3:
                v.co.x = 0
        g = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=g, dist=voxel * 1e-3, plane_co=(0, 0, 0), plane_no=(1, 0, 0), clear_inner=True)
        lie = [f for f in bm.faces if all(abs(v.co.x) < voxel * 2e-3 for v in f.verts)]
        if lie:
            bmesh.ops.delete(bm, geom=lie, context="FACES")
        _triangulate(bm)
    lmin, lmax = lmin or voxel * 1.6, lmax or voxel * 9
    want = budget / (2 if half else 1)
    size = _Size(field, bm, want, lmin, lmax, [(p.fn, p.fine, p.width or p.fine * 0.9) for p in paints if p.fine], voxel, zones=zones, round_=round_)
    n = len(bm.faces)
    if n > want * 3.0:
        me = bpy.data.meshes.new("d")
        bm.to_mesh(me)
        ob = bpy.data.objects.new("d", me)
        bpy.context.collection.objects.link(ob)
        m = ob.modifiers.new("dec", "DECIMATE")
        m.ratio = want * 3.0 / n
        sw.apply(ob)
        bm.free()
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bpy.data.objects.remove(ob, do_unlink=True)
        if half:
            for v in bm.verts:
                if v.is_boundary:
                    v.co.x = 0
    _remesh(bm, field, size, voxel, iters, half)
    fold = [_heal(bm, field, voxel)]
    for q in pins:
        v = min(bm.verts, key=lambda v: (v.co - Vector(q)).length_squared)
        if not (half and v.is_boundary and abs(q[0]) > 1e-6):
            v.co = q
    sized = len(bm.faces) * (2 if half else 1)
    if half:
        g = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.mirror(bm, geom=g, matrix=Matrix.Identity(4), merge_dist=voxel * 0.02, axis="X")
        loose = [v for v in bm.verts if not v.link_faces]
        if loose:
            bmesh.ops.delete(bm, geom=loose, context="VERTS")
    layers = [bm.verts.layers.float.new(f"p{i}") for i in range(len(paints))]
    layers = [bm.verts.layers.float[f"p{i}"] for i in range(len(paints))]
    for i, p in enumerate(paints):
        _cut(bm, p.fn(_co(bm)), layers[i], layers[:i], field, voxel)
    _outward(bm, field, voxel)
    fold.append(_heal(bm, field, voxel, layers))
    back = _outward(bm, field, voxel)
    if VERBOSE:
        print(f"  skin {name}: dense {n} -> {sized} -> cut {len(bm.faces)} tris (wanted {budget}, detail x{size.scale:.2f}), folds {fold[0][0]}+{fold[1][0]}, still inward {back}")
    mats = [base] + [p.material for p in paints]
    slots = list(dict.fromkeys(mats))
    for f in bm.faces:
        m = base
        for i, p in enumerate(paints):
            if sum(v[layers[i]] for v in f.verts) < 0:
                m = p.material
        f.material_index = slots.index(m)
        f.smooth = True
    for i in range(len(paints)):
        bm.verts.layers.float.remove(bm.verts.layers.float[f"p{i}"])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for s in slots:
        me.materials.append(sw.mat(s))
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    sw._tag(ob, None, 0.5)
    co = verts_of(ob)
    set_vec(ob, field.normal(co, nstep or voxel * 0.7))
    return ob


def verts_of(ob):
    a = np.zeros(len(ob.data.vertices) * 3, dtype=np.float32)
    ob.data.vertices.foreach_get("co", a)
    return a.reshape(-1, 3).astype(np.float64)


def set_vec(ob, N):
    """Remember exact sculpt normals (per vertex) for the final custom normals."""
    me = ob.data
    a = me.attributes.get("snrm") or me.attributes.new("snrm", "FLOAT_VECTOR", "POINT")
    a.data.foreach_set("vector", np.asarray(N, dtype=np.float32).ravel())


# ------------------------------------------------------------------ skin weights
def weights(ob, field, bones, blend=0.02, relax=4, limit=4, extra=None, soft=None, firm=()):
    """Weights from the distance to each bone's own parts, softened over the surface. soft = (fn(P) -> 0..1, rounds): softened further where fn
    says so, for a coat that has to stretch and fold without tearing. firm = [(fn(P) -> 0..1, left bone)]: where a paw must not bend at all."""
    P = verts_of(ob)
    names = [b[0] for b in bones]
    D = np.full((len(P), len(names)), 1e3)
    for b, fn in field.parts + list(extra or []):
        if b in names:
            i = names.index(b)
            D[:, i] = np.minimum(D[:, i], fn(P))
    bl = np.array([blend.get(n, blend.get("*", 0.02)) if isinstance(blend, dict) else blend for n in names])
    m = D.min(1, keepdims=True)
    W = np.exp(-np.clip((D - m) / bl[None], 0, 40))
    W /= W.sum(1, keepdims=True)
    E = np.array([e.vertices[:] for e in ob.data.edges])
    _SKIN.clear()
    for _ in range(relax):
        S, c = W.copy(), np.ones(len(P))
        np.add.at(S, E[:, 0], W[E[:, 1]])
        np.add.at(S, E[:, 1], W[E[:, 0]])
        np.add.at(c, E[:, 0], 1)
        np.add.at(c, E[:, 1], 1)
        W = 0.35 * W + 0.65 * S / c[:, None]
    if soft:
        # over lengths, not over edges: small triangles must not make a hard joint
        k = np.clip(soft[0](P), 0, 1)[:, None]
        ln = np.maximum(np.linalg.norm(P[E[:, 0]] - P[E[:, 1]], axis=1), 1e-4)[:, None]
        for _ in range(soft[1]):
            S, c = np.zeros_like(W), np.zeros((len(P), 1))
            np.add.at(S, E[:, 0], W[E[:, 1]] * ln)
            np.add.at(S, E[:, 1], W[E[:, 0]] * ln)
            np.add.at(c, E[:, 0], ln)
            np.add.at(c, E[:, 1], ln)
            W = W + (S / c - W) * 0.7 * k
    for fn, bone in firm:
        k = np.clip(fn(P), 0, 1)
        for side, b in ((P[:, 0] >= 0, bone), (P[:, 0] < 0, flip_name(bone))):
            one = np.zeros(len(names))
            one[names.index(b)] = 1
            W = np.where(side[:, None], W + (one - W) * k[:, None], W)
    return put_weights(ob, names, W, limit)


def put_weights(ob, names, W, limit=4):
    W = W.copy()
    drop = np.argsort(-W, axis=1)[:, limit:]
    np.put_along_axis(W, drop, 0, 1)
    W[W < 0.015] = 0
    W /= np.maximum(W.sum(1, keepdims=True), 1e-9)
    for i, n in enumerate(names):
        idx = np.nonzero(W[:, i] > 0)[0]
        if len(idx) == 0:
            continue
        g = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
        for v in idx:
            g.add([int(v)], float(W[v, i]), "REPLACE")
    return ob


def hold(ob, bone):
    """Whole piece follows one bone."""
    g = ob.vertex_groups.get(bone) or ob.vertex_groups.new(name=bone)
    g.add(list(range(len(ob.data.vertices))), 1.0, "REPLACE")
    return ob


def along(pts, radii, t, phi, reach=1.0, n=4):
    """Point on a limb or tail: t = 0..1 along it, phi in degrees around it (0 = up/front side, 90 = left). Returns point, direction."""
    P2, R2, _ = resample(pts, radii, n)
    P2 = np.array(P2)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P2, axis=0), axis=1))])
    x = t * L[-1]
    p = np.array([np.interp(x, L, P2[:, i]) for i in range(3)])
    r = float(np.interp(x, L, R2))
    g = unit(np.array([np.interp(min(x + L[-1] * 0.03, L[-1]), L, P2[:, i]) - np.interp(max(x - L[-1] * 0.03, 0), L, P2[:, i]) for i in range(3)]))
    side = unit(V(1, 0, 0) - g * g[0])
    up = np.cross(side, g)
    up = up if up[2] >= 0 else -up
    a = math.radians(phi)
    return p + (up * math.cos(a) + side * math.sin(a)) * r * reach, g


_SKIN = {}


def follow(ob, src):
    """Copy skin weights from the nearest point of another mesh (spots), or from one anchor point (tufts)."""
    if src.name not in _SKIN:
        me = src.data
        me.calc_loop_triangles()
        vs = [v.co.copy() for v in me.vertices]
        tris = [tuple(t.vertices) for t in me.loop_triangles]
        W = np.zeros((len(vs), len(src.vertex_groups)))
        for v in me.vertices:
            for g in v.groups:
                W[v.index, g.group] = g.weight
        _SKIN.clear()
        _SKIN[src.name] = vs, tris, BVHTree.FromPolygons(vs, tris), [g.name for g in src.vertex_groups], W
    vs, tris, tree, names, W = _SKIN[src.name]
    out = np.zeros((len(ob.data.vertices), len(names)))
    anchor = ob.get("anchor")
    for v in ob.data.vertices:
        if anchor is not None and v.index:
            out[v.index] = out[0]
            continue
        p, _, i, _ = tree.find_nearest(Vector(anchor) if anchor is not None else ob.matrix_world @ v.co)
        t = tris[i]
        d = np.array([1 / max((vs[k] - p).length, 1e-6) for k in t])
        out[v.index] = (W[list(t)] * (d / d.sum())[:, None]).sum(0)
    return put_weights(ob, names, out)


def settle(ob, field, src):
    """A thin line was drawn on the sculpt; lay it down on the triangles of src, which cut the corners of the sculpt."""
    me = src.data
    me.calc_loop_triangles()
    tree = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(t.vertices) for t in me.loop_triangles])
    P = verts_of(ob)
    H = field(P)
    for v, p, h in zip(ob.data.vertices, P, H):
        q, n, _, _ = tree.find_nearest(Vector(p))
        v.co = q + n * float(h)
    return ob


def keep_clear(V_, F_, src, way, gap, rounds=12, n=4):
    """Push the points of a cloth (list V_, faces F_) along `way` until every spot of every face keeps `gap` from the triangles of src."""
    me = src.data
    me.calc_loop_triangles()
    tree = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(t.vertices) for t in me.loop_triangles])
    P, w = np.array(V_, float), unit(way)
    tris = [t for f in F_ for t in ([f] if len(f) == 3 else [(f[0], f[1], f[2]), (f[0], f[2], f[3]), (f[0], f[1], f[3]), (f[1], f[2], f[3])])]
    bary = [(i / n, j / n, 1 - (i + j) / n) for i in range(n + 1) for j in range(n + 1 - i)]
    for _ in range(rounds):
        push = np.zeros(len(P))
        for t in tris:
            for b in bary:
                q = P[list(t)].T @ np.array(b)
                hit = tree.ray_cast(Vector(q + w * 0.5), Vector(-w))[0]
                if hit is not None:
                    short = gap - ((Vector(q + w * 0.5) - hit).length - 0.5)
                    if short > 0:
                        for i, k in zip(t, b):
                            push[i] = max(push[i], short * min(1.0, k * 2))
        if push.max() < 2e-4:
            break
        P += np.outer(push, w)
    V_[:] = [tuple(p) for p in P]


# ------------------------------------------------------------------ small pieces
def frame(n, up=(0, 0, 1)):
    """Matrix whose Z looks along n and whose Y is as close to `up` as possible."""
    n = Vector(n).normalized()
    u = Vector(up)
    x = u.cross(n)
    if x.length < 1e-4:
        x = Vector((1, 0, 0))
    x.normalize()
    y = n.cross(x)
    return Matrix((x, y, n)).transposed()


def ear(base, tip, facing, width, thick=0.3, cup=0.5, shape=(0.72, 0.97, 1.0, 0.86, 0.62, 0.33), bend=0.0, rim=0.26, mats=("fur_main", "inner_ear"),
        tipmat=None, tipfrom=0.6, sink=0.10, tilt=0.0):
    """Cupped leaf with a round rim: closed crescent sections along base -> tip. facing = where the opening looks.
    width = half width, thick and cup in units of the width, bend curls the tip backward (+) in units of the length."""
    base, tip, facing = Vector(base), Vector(tip), Vector(facing)
    u = tip - base
    ln = u.length
    u.normalize()
    w = (facing - u * facing.dot(u)).normalized()
    v = w.cross(u)
    if tilt:
        w, v = w * math.cos(tilt) + v * math.sin(tilt), v * math.cos(tilt) - w * math.sin(tilt)
    m = len(shape)
    # one section: (across, depth) for the back shell, the rim and the recessed front
    back = [(-1.0, 0.02), (-0.80, -0.62), (-0.30, -1.0), (0.30, -1.0), (0.80, -0.62), (1.0, 0.02)]
    fr = [(1.0 - rim * 0.45, 0.30), (1.0 - rim * 1.25, -0.05), (0.32, -0.42), (-0.32, -0.42), (-1.0 + rim * 1.25, -0.05), (-1.0 + rim * 0.45, 0.30)]
    sec = back + fr
    k = len(sec)
    verts, faces, mi = [], [], []
    slots = list(dict.fromkeys([*mats, tipmat or mats[0]]))
    for j, sh in enumerate(shape):
        t = j / (m - 0.35)
        c = base + u * ln * (t * (1 + sink) - sink) - w * bend * ln * t * t
        for x, z in sec:
            q = x * sh * width
            verts.append(c + v * q + w * (z * thick * width * (0.55 + 0.45 * sh) + cup * width * sh * (abs(x) ** 2.2) * 0.9))
    for j in range(m - 1):
        for i in range(k):
            a, b = j * k + i, j * k + (i + 1) % k
            faces.append((a, b, b + k, a + k))
            inner = 6 <= i <= 10 and i != 6 + 5 and j >= 0
            tipy = (j + 0.5) / (m - 0.35) > tipfrom and tipmat
            front = i in (7, 8, 9)
            mi.append(slots.index(mats[1] if front and j < m - 1 else (tipmat if tipy else mats[0])))
    faces.append(tuple(range(k - 1, -1, -1)))
    mi.append(0)
    n = len(verts)
    verts.append(tip - w * bend * ln)
    for i in range(k):
        a, b = (m - 1) * k + i, (m - 1) * k + (i + 1) % k
        faces.append((a, b, n))
        mi.append(slots.index(tipmat or mats[0]))
    ob = sw.from_mesh("ear", verts, faces, mats[0])
    for s in slots[1:]:
        ob.data.materials.append(sw.mat(s))
    ob.data.polygons.foreach_set("material_index", mi)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    me = ob.data
    me.shade_smooth()
    set_vec(ob, np.array([x.normal[:] for x in me.vertices]))
    return ob


def tuft(field, at, direction, length, width, lift=0.35, curl=-0.25, flat=0.55, sides=5, rings=4, material="fur_main", h=1e-3, sink=0.62, rnd=None, soft=0.6, side=0.0):
    """A pointed lock of fur growing out of the sculpt along `direction`. lift = how much it stands off in the middle, curl moves the tip
    away from (+) or back to (-) the skin, side swings the tip sideways. soft = how long it keeps the shading of the skin (1 = all the way)."""
    q = field.snap(np.asarray(at, float)[None], h)[0]
    n = field.normal(q[None], h * 3)[0]
    d = unit(np.asarray(direction, float) - n * (np.asarray(direction, float) @ n))
    s = np.cross(n, d)
    p0 = q - n * width * sink - d * length * 0.12
    p1 = q + d * length * 0.50 + n * length * lift
    p2 = q + d * length + n * length * (lift + curl) + s * length * side
    verts, vn, faces = [], [], []
    for j in range(rings):
        t = j / rings
        c = p0 * (1 - t) ** 2 + 2 * p1 * t * (1 - t) + p2 * t * t
        g = unit(2 * (p1 - p0) * (1 - t) + 2 * (p2 - p1) * t)
        up = unit(np.cross(g, s))
        up = up if up @ n > 0 else -up
        x = 0.14 + 0.86 * t
        w = width * (4.1 * x * (1 - x)) ** 0.85
        for i in range(sides):
            a = 2 * math.pi * (i + 0.5) / sides
            off = s * math.cos(a) * w + up * math.sin(a) * w * flat
            verts.append(c + off)
            own = unit(s * math.cos(a) * flat + up * math.sin(a))
            vn.append((own, t))
    verts.append(p2)
    vn.append((unit(p2 - p1) * 0.4 + n * 0.6, 1.0))
    A = np.array(verts)
    fn = field.normal(A, h * 4)
    N = np.array([unit(fn[i] * (1 - (1 - soft) * step(0.0, 0.5, t)) + own * (1 - soft) * step(0.0, 0.5, t)) for i, (own, t) in enumerate(vn)])
    for j in range(rings - 1):
        for i in range(sides):
            a, b = j * sides + i, j * sides + (i + 1) % sides
            faces.append((a, b, b + sides, a + sides))
    e = len(verts) - 1
    for i in range(sides):
        faces.append(((rings - 1) * sides + i, (rings - 1) * sides + (i + 1) % sides, e))
    ob = sw.from_mesh("tuft", verts, faces, material)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", random.uniform(0.35, 0.65) if rnd is None else rnd)
    sw.metric_uv(ob)
    set_vec(ob, N)
    ob["anchor"] = tuple(float(x) for x in q)
    return ob


def tufts(field, rows, material="fur_main", mirror=True, **kw):
    """rows = [(at, direction, length, width) or with a dict of extra options]. Mirrored to the other side unless on x = 0."""
    out = []
    for r in rows:
        at, d, ln, w = r[:4]
        o = {**kw, **(r[4] if len(r) > 4 else {})}
        m = o.pop("material", material)
        for s in ((1, -1) if mirror and abs(at[0]) > 1e-4 else (1,)):
            out.append(tuft(field, (at[0] * s, at[1], at[2]), (d[0] * s, d[1], d[2]), ln, w, material=m, **o))
    return out


def dome(r, depth, cover=0.62, sides=14, rings=4, material="eye_dark"):
    """Front part of a ball, pole on +Z. r = (rx, ry) or number. cover = fraction of a half turn that is modelled."""
    rx, ry = (r, r) if np.isscalar(r) else r
    verts, faces = [(0, 0, depth)], []
    for j in range(1, rings + 1):
        a = math.pi * cover * j / rings
        for i in range(sides):
            t = 2 * math.pi * i / sides
            verts.append((rx * math.sin(a) * math.cos(t), ry * math.sin(a) * math.sin(t), depth * math.cos(a)))
    for i in range(sides):
        faces.append((0, 1 + i, 1 + (i + 1) % sides))
    for j in range(rings - 1):
        for i in range(sides):
            a, b = 1 + j * sides + i, 1 + j * sides + (i + 1) % sides
            faces.append((a, a + sides, b + sides, b))
    ob = sw.from_mesh("dome", verts, faces, material)
    sw.metric_uv(ob)
    return ob


def ball_eye(r, depth, sides=12, pupil=0.0, shift=0.10, mats=("iris_amber", "eye_dark")):
    """Eyeball in one piece. pupil = radius of the dark centre in units of the eye, 0 = the whole eye is dark."""
    rx, ry = r
    rings = [0.45, 0.80, 0.97, 0.99] if not pupil else [pupil * 0.60, pupil, 0.965, 0.99]
    verts, faces, mi = [], [], []
    z0 = lambda x, y: math.sqrt(max(1 - x * x - y * y, 0.0))
    verts.append((0, shift * ry, z0(0, shift) * depth))
    for j, s in enumerate(rings):
        for i in range(sides):
            t = 2 * math.pi * (i + 0.5) / sides
            x, y = s * math.cos(t), s * math.sin(t) + shift * max(1 - s, 0)
            z = z0(x, y) if j < 3 else -0.20
            verts.append((x * rx, y * ry, z * depth))
    for i in range(sides):
        faces.append((0, 1 + i, 1 + (i + 1) % sides))
        mi.append(0)
    for j in range(len(rings) - 1):
        for i in range(sides):
            a, b = 1 + j * sides + i, 1 + j * sides + (i + 1) % sides
            faces.append((a, a + sides, b + sides, b))
            mi.append(0 if not pupil or j < 1 else 1)
    ob = sw.from_mesh("eyeball", verts, faces, mats[1])
    if pupil:
        ob.data.materials.append(sw.mat(mats[0]))
        ob.data.polygons.foreach_set("material_index", mi)
    N = np.array([unit((x / rx ** 2, y / ry ** 2, z / depth ** 2)) for x, y, z in verts])
    set_vec(ob, N)
    sw.metric_uv(ob)
    return ob


def put(ob, at, basis):
    ob.matrix_world = Matrix.Translation(Vector(at)) @ basis.to_4x4()
    return ob


def lid(r, depth, cover, sides=9, rings=2, thick=1.07, material="fur_main", lash=None, lower=False, slant=0.0):
    """Eyelid: a shell over the top (or bottom) of the eyeball. cover = how far it comes down in half turns (0.25 = a relaxed eye,
    0.5 = half closed). lash = material of the lip. slant lowers the outer (+) or inner (-) corner."""
    rx, ry = (r, r) if np.isscalar(r) else r
    verts, faces, mi = [], [], []
    sg = -1 if lower else 1
    for j in range(rings + 3):
        for i in range(sides + 1):
            s = math.pi * (0.015 + 0.97 * i / sides)
            end = math.pi * (cover + slant * math.cos(s))
            k = min(j, rings) / rings
            t = -0.30 + (end + 0.30) * k
            sc = thick
            if j == rings + 1:
                t, sc = end + 0.05, thick * 0.995
            elif j == rings + 2:
                t, sc = end + 0.02, 0.985
            x, y, z = math.cos(s), math.sin(s) * math.cos(t), math.sin(s) * math.sin(t)
            verts.append((x * rx * sc, y * ry * sc * sg, z * depth * sc))
    w = sides + 1
    slots = [material] + ([lash] if lash and lash != material else [])
    for j in range(rings + 2):
        for i in range(sides):
            a = j * w + i
            q = (a, a + 1, a + w + 1, a + w)
            faces.append(q if lower else q[::-1])
            mi.append(len(slots) - 1 if j >= rings else 0)
    ob = sw.from_mesh("lid", verts, faces, material)
    for m in slots[1:]:
        ob.data.materials.append(sw.mat(m))
    ob.data.polygons.foreach_set("material_index", mi)
    if sum(p.normal.dot(p.center) for p in ob.data.polygons) < 0:
        ob.data.flip_normals()
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    return ob


def eye(field, at, look, r, depth=0.80, show=0.42, up=(0, 0, 1), roll=0.0, liner=0.13, liner_mat="nose_dark", wing=0.0, glint=(0.34, 0.40, 0.29),
        glint2=(-0.36, -0.40, 0.13), iris=None, top=None, top_mat="fur_main", bottom=None, sides=12, side=1, slant=0.0, h=1e-3,
        ball_mat="eye_dark", pupil=0.74, under=0.35, lash="*"):
    """One glossy eye on the sculpt near `at`, looking along `look`. side=-1 builds the mirrored right eye.
    show = height of the face around the eyeball in units of its depth (0 = half a ball stands out).
    liner = width of the dark rim above the eye, under = how much of it remains below, wing = flick at the outer corner.
    iris = material of a coloured ring; the pupil then covers `pupil` half turns and looks up by `tip` degrees.
    Highlights stay on the same screen side for both eyes, as from one sun. Returns the pieces."""
    m = np.array([side, 1, 1.0])
    p = field.snap(np.asarray(at, float)[None] * m, h)[0]
    n = unit(np.asarray(look, float) * m)
    B = frame(n, up) @ Matrix.Rotation(roll * side, 3, "Z")
    rx, ry = (r, r) if np.isscalar(r) else r
    rs = min(rx, ry)
    dz = rs * depth
    c = p - n * dz * show
    out = []

    def on(x, y):
        """Point and normal on the eyeball, x to the right and y up in units of the radius."""
        z = math.sqrt(max(1 - x * x - y * y, 0.02))
        return Vector(c) + B @ Vector((x * rx, y * ry, z * dz)), B @ Vector((x / rx, y / ry, z / dz)).normalized()
    out.append(put(ball_eye((rx, ry), dz, sides, pupil if iris else 0.0, mats=(iris or ball_mat, ball_mat)), c, B))
    if liner:
        # a band that hugs the face, thicker above and drawn out at the outer corner
        k = 14
        flat = []
        for w0, up_ in ((0.80, 0.0), (1.0, 1.0), (1.0, 1.35)):
            for i in range(k):
                t = 2 * math.pi * i / k
                cs, sn = math.cos(t) * side, math.sin(t)
                grow = liner * (under + (1.25 - under) * step(-0.5, 0.8, sn)) * up_
                wg = wing * max(cs, 0) ** 6 * (up_ > 0)
                rr = w0 * 0.93 + grow + wg
                flat.append((math.cos(t) * rx * rr, math.sin(t) * ry * rr + wg * ry * 0.45, 0))
        Q = np.array([(Vector(c) + B @ Vector(q))[:] for q in flat]) + n * dz * show
        S = field.snap(Q, h)
        N = field.normal(S, h * 3)
        lifts = np.concatenate([np.full(k, rs * 0.16), np.full(k, rs * 0.11), np.full(k, -rs * 0.12)])
        S = S + N * lifts[:, None]
        faces = []
        for j in range(2):
            for i in range(k):
                a, b = j * k + i, j * k + (i + 1) % k
                faces.append((a, a + k, b + k, b))
        g = sw.from_mesh("liner", S, faces, liner_mat)
        sw.metric_uv(g)
        set_vec(g, N)
        out.append(g)
    for gl in (glint, glint2):
        if gl:
            x, y, s = gl
            q, nn = on(x, y)
            g = dome((rs * s, rs * s * 1.12), rs * s * 0.34, 0.5, 9 if s > 0.2 else 7, 2 if s > 0.2 else 1, "eye_white")
            out.append(put(g, q, frame(nn, B @ Vector((0, 1, 0)))))
    if top is not None:
        out.append(put(lid((rx, ry), dz, top, material=top_mat, lash=liner_mat if lash == "*" else lash, slant=slant * side), c, B))
    if bottom is not None:
        out.append(put(lid((rx, ry), dz, bottom, material=top_mat, lower=True), c, B))
    return out


def line_on(field, pts, r, material="nose_dark", n=4, sides=5, lift=0.25, h=1e-3, taper=True, mirror=False):
    """A thin rounded line drawn on the sculpt: smiles, brows, stripes."""
    P2, _, _ = resample(pts, 1.0, n)
    P2 = field.snap(np.array(P2), h)
    N = field.normal(P2, h)
    m = len(P2)
    rad = [r * (0.35 + 0.65 * math.sin(math.pi * min(max((i + 0.35) / (m - 0.3), 0), 1)) ** 0.6 if taper else 1.0) for i in range(m)]
    P2 = P2 + N * (np.array(rad) * lift)[:, None]
    out = [sw.tube([tuple(p) for p in P2], rad, sides, material)]
    if mirror:
        out.append(sw.tube([tuple(p * FLIP) for p in P2], rad, sides, material))
    return out


def spots(ob, field, centres, material, sides=8, puff=0.14, h=1e-3, rings=1):
    """Soft round patches lying on the skin. centres = [(point, radius, stretch, angle)]."""
    me = ob.data
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
    out = []
    for p, r, st, ang in centres:
        q = field.snap(np.asarray(p, float)[None], h)[0]
        n = field.normal(q[None], h * 4)[0]
        B = np.array(frame(n, (0, 1, 0.001)))
        verts, faces = [], []

        def drop(x, y, lift):
            s = Vector(q + B @ V(x, y, 0) + n * r)
            hit = tree.ray_cast(s, Vector(-n), r * 4)
            w = hit[0] if hit[0] is not None else Vector(field.snap(np.array(s)[None], h)[0])
            return w + Vector(n) * lift
        ca, sa = math.cos(ang), math.sin(ang)

        def ring(k, lift):
            for i in range(sides):
                t = 2 * math.pi * i / sides
                x, y = r * k * math.cos(t) * st, r * k * math.sin(t)
                verts.append(drop(x * ca - y * sa, x * sa + y * ca, lift))
        need = r * puff
        for i in range(sides):
            t = 2 * math.pi * i / sides
            for k in (0.3, 0.55, 0.8):
                x, y = r * k * math.cos(t) * st, r * k * math.sin(t)
                w = np.array(drop(x * ca - y * sa, x * sa + y * ca, 0)[:]) - q
                e = np.array(drop((x * ca - y * sa) / k, (x * sa + y * ca) / k, 0)[:]) - q
                need = max(need, ((w @ n) + r * 0.03 - k * (e @ n)) / (1 - k) - (np.array(drop(0, 0, 0)[:]) - q) @ n)
        verts.append(drop(0, 0, min(need, r * 0.35)))
        if rings > 1:
            ring(0.62, r * puff * 0.85)
        ring(1.0, r * 0.035)
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((0, 1 + i, 1 + j))
            if rings > 1:
                faces.append((1 + i, 1 + sides + i, 1 + sides + j, 1 + j))
        s = sw.from_mesh("spot", verts, faces, material)
        sw.metric_uv(s)
        N = np.repeat(field.normal(np.array([v[:] for v in verts]), h * 4), 1, 0)
        set_vec(s, N)
        out.append(s)
    return out


def cell(i, seeds, outline, gap):
    """Voronoi cell of seed i inside a convex outline, borders pulled back by `gap`. 2D points."""
    poly = [np.asarray(q, float) for q in outline]
    for j, q in enumerate(seeds):
        if j == i:
            continue
        n = unit(q - seeds[i])
        d = (seeds[i] + q) @ n / 2 - gap
        out = []
        for a, b in zip(poly, poly[1:] + poly[:1]):
            da, db = a @ n - d, b @ n - d
            if da <= 0:
                out.append(a)
            if (da < 0) != (db < 0):
                out.append(a + (b - a) * da / (da - db))
        poly = out
        if len(poly) < 3:
            return []
    return poly


def round_poly(poly, n, cuts=2):
    """Round the corners of a closed 2D outline and return n evenly spread points."""
    q = [np.asarray(p, float) for p in poly]
    for _ in range(cuts):
        q = [r for a, b in zip(q, q[1:] + q[:1]) for r in (a * 0.75 + b * 0.25, a * 0.25 + b * 0.75)]
    q = np.array(q + q[:1])
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))])
    t = np.linspace(0, L[-1], n, endpoint=False)
    return [np.array([np.interp(x, L, q[:, 0]), np.interp(x, L, q[:, 1])]) for x in t]


def plate(field, poly, material, lift, puff=0.0, rings=(1.0, 0.92, 0.5), top=10.0, h=1e-3, rnd=None, sink=0.4):
    """Raised plate (scute, scale, paving) with outline `poly` (x, y) laid on top of the sculpt."""
    c = np.mean(poly, axis=0)
    n = len(poly)
    flat = [(c + (np.asarray(q) - c) * k, j) for j, k in enumerate(rings) for q in poly] + [(c, len(rings))]
    S = np.array([field.hit((q[0], q[1], top), (0, 0, -1), top * 3) for q, _ in flat])
    N = field.normal(S, h * 3)
    up = np.array([-lift * sink, lift] + [lift + puff * (0.65 if len(rings) > 2 else 1)] * (len(rings) - 2) + [lift + puff])
    P = S + N * up[[j for _, j in flat]][:, None]
    faces = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(rings) - 1) for i in range(n)]
    e = len(flat) - 1
    faces += [((len(rings) - 1) * n + i, (len(rings) - 1) * n + (i + 1) % n, e) for i in range(n)]
    ob = sw.from_mesh("plate", P, faces, material)
    out = P - P[-1]
    out /= np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-9)
    k = np.array([1.3, 0.35] + [0.0] * len(rings))[[j for _, j in flat]]
    M = N + out * k[:, None]
    M /= np.linalg.norm(M, axis=1, keepdims=True)
    if sum(p.normal.dot(Vector(N[p.vertices[0]])) for p in ob.data.polygons) < 0:
        ob.data.flip_normals()
    set_vec(ob, M)
    sw._face_attr(ob.data, "rnd", random.uniform(0.2, 0.9) if rnd is None else rnd)
    sw.metric_uv(ob)
    return ob


def mirrored(ob):
    """Copy of a piece on the other side of x = 0."""
    n = ob.copy()
    n.data = ob.data.copy()
    bpy.context.collection.objects.link(n)
    M = Matrix.Diagonal((-1, 1, 1, 1))
    sw.apply(n)
    n.data.transform(M)
    n.data.flip_normals()
    if "snrm" in n.data.attributes:
        a = np.zeros(len(n.data.vertices) * 3, dtype=np.float32)
        n.data.attributes["snrm"].data.foreach_get("vector", a)
        set_vec(n, a.reshape(-1, 3) * FLIP)
    if "cn" in n.data.attributes:
        a = np.zeros(len(n.data.loops) * 3, dtype=np.float32)
        n.data.attributes["cn"].data.foreach_get("vector", a)
        a = a.reshape(-1, 3) * FLIP
        n.data.attributes["cn"].data.foreach_set("vector", a.astype(np.float32).ravel())
    n.vertex_groups.clear()
    return n


def hoof(at, w, ln, ht, lean=0.35, material="hoof", gap=0.12, sides=7):
    """Cloven hoof standing on the ground under `at` (x, y), pointing to -Y."""
    out = []
    for s in (-1, 1):
        prof = [(0.0, 0.0), (0.94, 0.0), (1.0, 0.16), (0.72, 1.0), (0.0, 1.08)]
        o = sw.lathe(prof, sides, material)
        cx = s * w * (0.5 + gap * 0.5)

        def f(p, cx=cx, s=s):
            y = p.y * ln * 0.5 * (1.10 if p.y < 0 else 0.92)
            x = p.x * w * 0.5 * (1.0 - 0.32 * max(-p.y, 0))
            z = p.z * ht
            return Vector((at[0] + cx + x + s * w * 0.10 * max(-p.y, 0), at[1] + y + z * lean, z))
        sw.deform(o, f)
        sw._face_attr(o.data, "rnd", 0.5)
        out.append(o)
    return out


def pod(field, box, voxel, tris, material, half=False, paints=(), lmin=None, lmax=None):
    """Small sculpted piece (nose, hoof, beak, antler) with its own few triangles."""
    return skin("pod", field, box, voxel, tris, material, paints, lmin, lmax, half, iters=5, round_=1.6)


def loft(rings, material, sides=8, power=0.85, other=None, under=None):
    """Bill, claw or horn from clean rounded sections. rings = [((x, y, z), half width, up, down)], the last one is a point (use zeros).
    other = {ring index: material} colours the band after that ring, under = material of the lower half."""
    P2 = [V(*r[0]) for r in rings]
    m = len(rings)
    verts, faces, mi = [], [], []
    slots = [material] + list(dict.fromkeys((other or {}).values()))
    if under:
        slots.append(under)
    low = lambda i: math.sin(2 * math.pi * (i + 1) / sides) < -1e-6
    for j in range(m - 1):
        g = unit(P2[min(j + 1, m - 1)] - P2[max(j - 1, 0)])
        x = unit(np.cross(g, V(0, 0, 1)) if abs(g[2]) < 0.98 else V(1, 0, 0))
        x = x if (x[0] if j == 0 else x @ last) > 0 else -x
        last = x
        u = np.cross(x, g)
        u = u if (u[2] if abs(g[2]) < 0.98 else -u[1]) > 0 else -u
        _, w, hu, hd = rings[j]
        for i in range(sides):
            t = 2 * math.pi * (i + 0.5) / sides
            c, s = math.cos(t), math.sin(t)
            c, s = math.copysign(abs(c) ** power, c), math.copysign(abs(s) ** power, s)
            verts.append(P2[j] + x * w * c + u * (hu if s > 0 else hd) * s)
    for j in range(m - 2):
        for i in range(sides):
            a, b = j * sides + i, j * sides + (i + 1) % sides
            faces.append((a, b, b + sides, a + sides))
            mi.append(len(slots) - 1 if under and low(i) else slots.index((other or {}).get(j, material)))
    e = len(verts)
    verts.append(P2[-1])
    for i in range(sides):
        faces.append(((m - 2) * sides + i, (m - 2) * sides + (i + 1) % sides, e))
        mi.append(len(slots) - 1 if under and low(i) else slots.index((other or {}).get(m - 2, material)))
    faces.append(tuple(range(sides)))
    mi.append(0)
    ob = sw.from_mesh("loft", verts, faces, material)
    for x in slots[1:]:
        ob.data.materials.append(sw.mat(x))
    ob.data.polygons.foreach_set("material_index", mi)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    return ob


# ------------------------------------------------------------------ feathers and wings
def rot_about(v, axis, deg):
    return np.array(Matrix.Rotation(math.radians(deg), 3, Vector(axis)) @ Vector(v))


def blade(base, d, up, length, width, material, tipmat=None, tipfrom=0.6, thick=0.16, droop=0.0, shape=(0.55, 0.95, 1.0, 0.72), rnd=None, bow=0.10):
    """One chunky feather: a flat rounded leaf with a raised middle. d = direction, up = the side that faces the sky."""
    d = unit(d)
    up = unit(np.asarray(up, float) - d * (np.asarray(up, float) @ d))
    s = np.cross(d, up)
    base = np.asarray(base, float)
    m = len(shape)
    verts, faces, mi = [], [], []
    for j, w in enumerate(shape):
        t = j / (m - 0.55)
        c = base + d * length * t - up * droop * length * t * t
        h = width * thick * (1 - 0.65 * t)
        verts += [c - s * width * w - up * bow * width * w, c + up * h, c + s * width * w - up * bow * width * w, c - up * h * 0.9]
    slots = [material] + ([tipmat] if tipmat and tipmat != material else [])
    for j in range(m - 1):
        for i in range(4):
            a, b = j * 4 + i, j * 4 + (i + 1) % 4
            faces.append((a, b, b + 4, a + 4))
            mi.append(len(slots) - 1 if (j + 0.5) / (m - 0.55) > tipfrom else 0)
    faces.append((3, 2, 1, 0))
    mi.append(0)
    e = len(verts)
    verts.append(base + d * length - up * droop * length)
    for i in range(4):
        faces.append(((m - 1) * 4 + i, (m - 1) * 4 + (i + 1) % 4, e))
        mi.append(len(slots) - 1)
    ob = sw.from_mesh("feather", verts, faces, material)
    for x in slots[1:]:
        ob.data.materials.append(sw.mat(x))
    ob.data.polygons.foreach_set("material_index", mi)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", random.uniform(0.25, 0.75) if rnd is None else rnd)
    sw.metric_uv(ob)
    # soft on the flat side, crisp at the edge
    N = []
    for j in range(m):
        for k in (-0.35 * s + up, up, 0.35 * s + up, -up):
            N.append(unit(k))
    N.append(unit(up + d * 0.4))
    me = ob.data
    cn = np.zeros((len(me.loops), 3), dtype=np.float32)
    for p in me.polygons:
        low = np.array(p.normal[:]) @ up < 0
        for li, vi in zip(p.loop_indices, p.vertices):
            n = N[vi]
            if low:
                n = n - 2 * up * (n @ up) if n @ up > 0 else n
            cn[li] = n
    a = me.attributes.new("cn", "FLOAT_VECTOR", "CORNER")
    a.data.foreach_set("vector", cn.ravel())
    return ob


def pad(path, ups, chords, thick, material, sides=((0, 0.0), (0.10, 0.62), (0.38, 0.95), (0.74, 0.55), (1.0, 0.0), (0.62, -0.42), (0.22, -0.55)), lead=0.12, back=None, n=3):
    """Padded wing arm: rounded sections along `path`, chord pointing backward. Returns the object and the 0..1 station of every vertex."""
    P2, C2, span = resample(path, chords, n)
    P2 = np.array(P2)
    m = len(P2)
    verts, faces, st = [], [], []
    k = len(sides)
    for j in range(m):
        g = unit(P2[min(j + 1, m - 1)] - P2[max(j - 1, 0)])
        up = unit(np.asarray(ups, float) - g * (np.asarray(ups, float) @ g))
        bk = np.cross(up, g)
        bk = bk if bk[1] > 0 else -bk
        if back is not None:
            bk = unit(bk * 0.5 + np.asarray(back, float) * 0.5)
        for c, z in sides:
            verts.append(P2[j] + bk * (c - lead) * C2[j] + up * z * thick * C2[j])
            st.append(j / (m - 1))
    for j in range(m - 1):
        for i in range(k):
            a, b = j * k + i, j * k + (i + 1) % k
            faces.append((a, b, b + k, a + k))
    faces += [tuple(range(k)), tuple(range((m - 1) * k, m * k))]
    ob = sw.from_mesh("pad", verts, faces, material)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    ob.data.shade_smooth()
    set_vec(ob, np.array([v.normal[:] for v in ob.data.vertices]))
    return ob, np.array(st)


class Wing:
    """Half-open wing: an arm out to the wrist, a hand swept backward, feathers in two rows.

    fold: lean the arm bone down (Blender +Y on the left, -Y on the right), then swing it back (+X on both)."""

    def __init__(self, shoulder, arm, hand, sweep, chord, dihedral=8, forward=6, tip_lift=4):
        self.S = np.asarray(shoulder, float)
        d = V(1, 0, 0)
        d = rot_about(d, (0, 1, 0), -dihedral)
        self.d1 = rot_about(d, (0, 0, 1), -forward)
        e = rot_about(V(1, 0, 0), (0, 1, 0), -(dihedral + tip_lift))
        self.d2 = rot_about(e, (0, 0, 1), sweep)
        self.W = self.S + self.d1 * arm
        self.T = self.W + self.d2 * hand
        self.up1 = unit(np.cross(self.d1, V(0, 1, 0)))
        self.up2 = unit(np.cross(self.d2, unit(np.cross(V(0, 0, 1), self.d2))))
        self.up1 = self.up1 if self.up1[2] > 0 else -self.up1
        self.up2 = self.up2 if self.up2[2] > 0 else -self.up2
        self.arm, self.hand, self.chord = arm, hand, chord

    def bones(self):
        out = []
        for s, m in (("l", 1), ("r", -1)):
            out += [(f"wing_{s}_1", "body", tuple(self.S * V(m, 1, 1))), (f"wing_{s}_2", f"wing_{s}_1", tuple(self.W * V(m, 1, 1)))]
        return out

    def folded(self, tilt=32, taper=0.18, arm_down=20, hand_up=6, tilt2=None, taper2=None):
        """Rest against the body: the wing plane leans `tilt` degrees over the back, the arm points backward and `arm_down` degrees down,
        the hand backward and `hand_up` degrees up. Returns {bone: 3x3} for both wings (right = mirrored)."""
        def frame_(n, a):
            n = unit(n)
            a = unit(np.asarray(a, float) - n * (np.asarray(a, float) @ n))
            return np.stack([a, np.cross(n, a), n], 1)
        rad = math.radians
        t2, p2 = tilt if tilt2 is None else tilt2, taper if taper2 is None else taper2
        F1 = frame_((math.cos(rad(tilt)), taper, math.sin(rad(tilt))), (0, math.cos(rad(arm_down)), -math.sin(rad(arm_down))))
        F2 = frame_((math.cos(rad(t2)), p2, math.sin(rad(t2))), (0, math.cos(rad(hand_up)), math.sin(rad(hand_up))))
        R1 = F1 @ frame_(self.up1, self.d1).T
        R2 = R1.T @ (F2 @ frame_(self.up2, self.d2).T)
        M = np.diag(FLIP)
        return {"wing_l_1": R1, "wing_l_2": R2, "wing_r_1": M @ R1 @ M, "wing_r_2": M @ R2 @ M}

    def fit(self, field, arm_down=20, hand_up=6, gap=0.10, out=0.20, tilt=30, taper=0.15):
        """Find the shoulder offset and the wing planes that hug the sculpt best when folded. Call before bones() and build()."""
        c = self.chord
        b1, b2 = np.cross(self.up1, self.d1), np.cross(self.up2, self.d2)
        A = np.array([self.d1 * self.arm * t + b1 * c * u - self.up1 * c * 0.03 for t in (0.1, 0.4, 0.7, 1.0) for u in (0.05, 0.35, 0.65, 0.9)])
        H = np.array([self.d2 * self.hand * t + b2 * c * u * (1 - 0.6 * t) - self.up2 * c * 0.03 for t in (0.15, 0.4, 0.65, 0.9) for u in (0.05, 0.4, 0.8)])

        def cost(q):
            dx, t1, p1, t2, p2 = q
            R = self.folded(t1, p1, arm_down, hand_up, t2, p2)
            S = self.S + V(dx, 0, 0)
            X = S + (R["wing_l_1"] @ A.T).T
            Y = S + (R["wing_l_1"] @ (self.W - self.S)[:, None]).T + (R["wing_l_1"] @ R["wing_l_2"] @ H.T).T
            P = np.concatenate([X, Y])
            d = field(P) - gap * c
            d = np.minimum(d, c * 0.8)
            over = np.maximum(c * 0.02 - P[:, 0], 0)
            return (np.where(d < 0, 9.0, 1.0) * d * d).sum() + 9 * (over ** 2).sum() + 0.02 * c * c * (((t2 - t1) / 12) ** 2 + ((p2 - p1) / 0.2) ** 2) + 0.3 * dx * dx
        q = np.array([0.0, tilt, taper, tilt, taper])
        st = np.array([c * 0.08, 8.0, 0.10, 8.0, 0.10])
        lo, hi = np.array([-c * 0.05, -15, -0.2, -15, -0.2]), np.array([c * out, 65, 0.6, 65, 0.6])
        best = cost(q)
        for _ in range(60):
            moved = False
            for i in range(5):
                for sg in (1, -1):
                    r = q.copy()
                    r[i] = np.clip(r[i] + sg * st[i], lo[i], hi[i])
                    e = cost(r)
                    if e < best - 1e-12:
                        q, best, moved = r, e, True
            if not moved:
                st *= 0.5
                if st[1] < 0.3:
                    break
        d = V(q[0], 0, 0)
        self.S, self.W, self.T = self.S + d, self.W + d, self.T + d
        print(f"  wing fold: shoulder out {q[0] * 1000:.0f} mm, tilt {q[1]:.0f}/{q[3]:.0f}, taper {q[2]:.2f}/{q[4]:.2f}")
        self.rest = self.folded(q[1], q[2], arm_down, hand_up, q[3], q[4])
        return self

    def build(self, mats, secondaries=5, primaries=6, coverts=0, round_tip=0.0, thick=0.17, sec_len=1.0, width=1.0, tipfrom=0.6, sec_tip=None, inset=0.5, camber=0.10, cov_len=0.64, root=0.36):
        """mats = dict(pad, sec, prim, tip, cov). Returns pieces for both wings, already bound to their bones."""
        c = self.chord
        out = []
        pieces = []
        back1 = unit(np.cross(self.up1, self.d1))
        back1 = back1 if back1[1] > 0 else -back1
        # arm pad, a little inside the body at the shoulder
        path = [self.S - self.d1 * self.arm * root, self.S - self.d1 * self.arm * root * 0.55, self.S + self.d1 * self.arm * 0.30, self.W, self.W + self.d2 * self.hand * 0.34, self.W + self.d2 * self.hand * 0.62]
        o, st = pad(path, V(0, 0, 1), [c * 0.20, c * 0.54, c * 0.64, c * 0.52, c * 0.36, c * 0.13], thick, mats["pad"])
        ln = [0]
        P2, _, _ = resample(path, 1.0, 3)
        for a, b in zip(P2, P2[1:]):
            ln.append(ln[-1] + np.linalg.norm(b - a))
        w0 = self.arm * (1 + root)
        x = np.interp(st, np.linspace(0, 1, len(ln)), ln)
        k = step(w0 - self.arm * 0.22, w0 + self.arm * 0.22, x)
        pieces.append((o, k))
        # flight feathers of the arm
        for i in range(secondaries):
            t = (i + 0.35) / secondaries
            b = self.S + self.d1 * self.arm * t + back1 * c * 0.20 - self.up1 * c * (0.030 + 0.010 * i)
            d = rot_about(back1, self.up1, -(4 + 16 * t) if np.cross(back1, self.up1) @ self.d1 > 0 else (4 + 16 * t))
            pieces.append((blade(b, d, self.up1, c * 0.86 * sec_len * (0.94 + 0.06 * math.sin(i * 2.4)), c * 0.165 * 5 / secondaries * (self.arm / c) ** 0.35 * width, mats["sec"], sec_tip, tipfrom, droop=camber), 0.0))
        # hand feathers fan from the back to the tip
        out_ang = math.degrees(math.acos(np.clip(unit(self.d2 * V(1, 1, 0)) @ unit(back1 * V(1, 1, 0)), -1, 1)))
        for i in range(primaries):
            t = i / max(primaries - 1, 1)
            b = self.W + self.d2 * self.hand * inset * t ** 0.9 + unit(np.cross(V(0, 0, 1), self.d2)) * c * 0.10 * (1 - t) - self.up2 * c * (0.028 + 0.012 * (primaries - i))
            a = (out_ang * 0.86) * (1 - t) ** 0.80 + 2
            d = rot_about(self.d2, self.up2, a)
            L = c * 0.90 * sec_len * (1 - t) + self.hand * (1 - inset * 0.98) * t
            L *= 1 + 0.10 * math.sin(math.pi * t) - round_tip * t * t
            pieces.append((blade(b, d, self.up2, L, c * 0.150 * width * (1 - 0.18 * t), mats["prim"], mats.get("tip"), tipfrom if t < 0.5 else tipfrom * 0.75, droop=0.03 + camber * (1 - t) * 0.8), 1.0))
        for i in range(coverts):
            t = (i + 0.4) / coverts
            b = self.S + self.d1 * self.arm * (0.02 + 0.98 * t) + back1 * c * 0.02 + self.up1 * c * thick * 0.10
            pieces.append((blade(b, back1 + self.up1 * 0.16 + self.d1 * (0.05 + 0.22 * t), self.up1, c * cov_len, c * 0.150 * 5 / coverts * (self.arm / c) ** 0.35 * width, mats.get("cov", mats["pad"]), None, droop=0.20), 0.0 if t < 0.85 else 0.35))
        for o, k in pieces:
            n = len(o.data.vertices)
            k = np.full(n, float(k)) if np.isscalar(k) else k
            for s in ("l", "r"):
                q = o if s == "l" else mirrored(o)
                put_weights(q, [f"wing_{s}_1", f"wing_{s}_2"], np.stack([1 - k, k], 1))
                out.append(q)
        return out


# ------------------------------------------------------------------ finish
def soft_uv(ob, N, grain=None):
    """1 UV = 1 metre, box projected with large calm charts, U along the grain. grain(P) -> 0 X, 1 Y, 2 Z per point."""
    me = ob.data
    P = verts_of(ob)
    nf = len(me.polygons)
    C = np.array([p.center[:] for p in me.polygons]).reshape(-1, 3)
    FN = np.array([p.normal[:] for p in me.polygons]).reshape(-1, 3)
    g = np.full(nf, 1) if grain is None else np.asarray(grain(C)).astype(int)
    # neighbours vote, so charts have few borders
    A = np.abs(FN)
    ed = {}
    for p in me.polygons:
        for k in p.edge_keys:
            ed.setdefault(k, []).append(p.index)
    pair = np.array([v for v in ed.values() if len(v) == 2]).reshape(-1, 2)
    for _ in range(3):
        S = A * 2
        if len(pair):
            np.add.at(S, pair[:, 0], A[pair[:, 1]])
            np.add.at(S, pair[:, 1], A[pair[:, 0]])
        A = S / S.sum(1, keepdims=True)
    ax = A.argmax(1)
    layer = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    uv = np.zeros((len(me.loops), 2), dtype=np.float32)
    for p in me.polygons:
        a = ax[p.index]
        u = g[p.index]
        if u == a:
            u = (a + 1) % 3 if a != 1 else 2
        v = 3 - a - u
        for li, vi in zip(p.loop_indices, p.vertices):
            uv[li] = (P[vi][u], P[vi][v])
    layer.data.foreach_set("uv", uv.ravel())
    ob["has_uv"] = True


def _join(objs, name):
    """Join pieces and keep vertex groups, sculpt normals and swlib's face data."""
    for o in objs:
        me = o.data
        if "snrm" in me.attributes and o.matrix_world != Matrix.Identity(4):
            a = np.zeros(len(me.vertices) * 3, dtype=np.float32)
            me.attributes["snrm"].data.foreach_get("vector", a)
            R = np.array(o.matrix_world.to_3x3().inverted_safe())
            set_vec(o, np.array([unit(v) for v in a.reshape(-1, 3) @ R]))
        sw.apply(o)
        me = o.data
        if "snrm" not in me.attributes:
            me.shade_smooth()
            me.set_sharp_from_angle(angle=math.radians(48))
        if "cn" not in me.attributes:
            cn = np.zeros(len(me.loops) * 3, dtype=np.float32)
            if "snrm" in me.attributes:
                s = np.zeros(len(me.vertices) * 3, dtype=np.float32)
                me.attributes["snrm"].data.foreach_get("vector", s)
                li = np.zeros(len(me.loops), dtype=np.int32)
                me.loops.foreach_get("vertex_index", li)
                cn = s.reshape(-1, 3)[li].ravel()
                me.attributes.remove(me.attributes["snrm"])
            else:
                me.corner_normals.foreach_get("vector", cn)
            a = me.attributes.new("cn", "FLOAT_VECTOR", "CORNER")
            a.data.foreach_set("vector", cn.astype(np.float32))
    ob = sw.join(objs, name)
    return ob


def bake_soft(objs, reach, rays=40, ground=True, power=1.1, floor=0.0):
    """Vertex colour with shade per vertex and smooth normals, so rounded skins shade without facets."""
    vs, fs = [], []
    for o in objs:
        base = len(vs)
        vs += [o.matrix_world @ v.co for v in o.data.vertices]
        fs += [tuple(base + i for i in p.vertices) for p in o.data.polygons]
    tree = BVHTree.FromPolygons(vs, fs)
    dirs = sw._hemisphere(rays)
    zmin = min(v.z for v in vs)
    for o in objs:
        me, mw = o.data, o.matrix_world
        nl = len(me.loops)
        li = np.zeros(nl, dtype=np.int32)
        me.loops.foreach_get("vertex_index", li)
        if "cn" in me.attributes:
            cn = np.zeros(nl * 3, dtype=np.float32)
            me.attributes["cn"].data.foreach_get("vector", cn)
            cn = cn.reshape(-1, 3)
        else:
            cn = np.zeros(nl * 3, dtype=np.float32)
            me.corner_normals.foreach_get("vector", cn)
            cn = cn.reshape(-1, 3)
        N = np.zeros((len(me.vertices), 3))
        np.add.at(N, li, cn)
        N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-9)
        ao = np.ones(len(me.vertices))
        off = reach * 0.02
        for v in me.vertices:
            n = Vector(N[v.index])
            s = mw @ v.co + n * off
            q = Vector((0, 0, 1)).rotation_difference(n)
            occ = 0.0
            for d in dirs:
                r = q @ d
                hit = tree.ray_cast(s, r, reach)[3]
                if ground and r.z < -1e-4 and s.z > zmin:
                    g = (zmin - s.z) / r.z
                    if g < reach and (hit is None or g < hit):
                        hit = g
                if hit is not None:
                    occ += (1 - hit / reach)
            ao[v.index] = 1 - occ / rays
        # one light blur removes speckle
        E = np.array([e.vertices[:] for e in me.edges])
        S, c = ao * 2, np.full(len(ao), 2.0)
        np.add.at(S, E[:, 0], ao[E[:, 1]])
        np.add.at(S, E[:, 1], ao[E[:, 0]])
        np.add.at(c, E[:, 0], 1)
        np.add.at(c, E[:, 1], 1)
        ao = floor + (1 - floor) * (S / c) ** power
        if "lit" in me.attributes:                      # parts that move out of the dark (eyelids) carry their own shade
            lit = np.zeros(len(ao), dtype=np.float32)
            me.attributes["lit"].data.foreach_get("value", lit)
            ao = np.where(lit > 0, lit, ao)
            me.attributes.remove(me.attributes["lit"])
        rnd = np.zeros(len(me.polygons), dtype=np.float32)
        edge = np.zeros(len(me.polygons), dtype=np.float32)
        sway = np.zeros(len(me.vertices), dtype=np.float32)
        for arr, key in ((rnd, "rnd"), (edge, "edge"), (sway, "sway")):
            if key in me.attributes:
                me.attributes[key].data.foreach_get("value", arr)
        # soft lift on outward curves (ear rims, tufts)
        P = verts_of(o)
        cv, cc = np.zeros(len(P)), np.zeros(len(P))
        d = P[E[:, 1]] - P[E[:, 0]]
        d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
        np.add.at(cv, E[:, 0], -(N[E[:, 0]] * d).sum(1))
        np.add.at(cv, E[:, 1], (N[E[:, 1]] * d).sum(1))
        np.add.at(cc, E[:, 0], 1)
        np.add.at(cc, E[:, 1], 1)
        conv = np.clip((cv / np.maximum(cc, 1) - 0.22) * 1.6, 0, 0.6)
        fl = np.zeros(nl, dtype=np.int64)
        for p in me.polygons:
            fl[p.loop_start:p.loop_start + p.loop_total] = p.index
        col = np.stack([ao[li], rnd[fl], np.maximum(edge[fl], conv[li]), sway[li]], 1).astype(np.float32)
        a = me.color_attributes.get("Col") or me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        a.data.foreach_set("color", col.ravel())
        me.color_attributes.active_color = a
        for key in ("rnd", "edge", "sway"):
            if key in me.attributes:
                me.attributes.remove(me.attributes[key])


def _normals(ob):
    me = ob.data
    cn = np.zeros(len(me.loops) * 3, dtype=np.float32)
    me.attributes["cn"].data.foreach_get("vector", cn)
    me.attributes.remove(me.attributes["cn"])
    if "sharp_edge" in me.attributes:
        me.attributes.remove(me.attributes["sharp_edge"])
    me.shade_smooth()
    me.normals_split_custom_set(cn.reshape(-1, 3).tolist())


def bone_line(bones):
    return "; ".join(f"{n}({p[0]:.3f},{p[1]:.3f},{p[2]:.3f})" for n, _, p in bones)


def finish_rig(name, pieces, bones, reach=None, ground=True, views=None, poses=None, shots=None, rays=40, tricount=True):
    """Join, bake, export `rig` + `body`, render the preview, then the pose test. Returns (rig, body)."""
    body = _join(pieces, "body")
    lo, hi = sw.bounds([body])
    size = (hi - lo).length
    bake_soft([body], reach or size * 0.22, rays, ground)
    _normals(body)
    rig = sw.armature("rig", bones)
    body.parent = rig
    m = body.modifiers.new("arm", "ARMATURE")
    m.object = rig
    known = {b[0] for b in bones}
    for g in list(body.vertex_groups):
        if g.name not in known:
            print("WARN weight group without bone", g.name)
    bare = sum(1 for v in body.data.vertices if not v.groups)
    bpy.context.view_layer.update()
    sw.export(name, GROUP, [rig, body], rigged=True)
    print(f"ASSET {GROUP}/{name} tris={sw.tri_count([body])} verts={len(body.data.vertices)} size=({hi.x - lo.x:.2f},{hi.y - lo.y:.2f},{hi.z - lo.z:.2f}) "
          f"minz={lo.z:.3f} bones={len(bones)} unweighted={bare} mats={sorted(s.name for s in body.data.materials if s)}")
    print(f"BONES {name}: {bone_line(bones)}")
    if views is not False:
        sw.sheet_png(name, GROUP, [body], views, person=False)
    if shots:
        photo(os.path.join(sw.PREVIEWS, GROUP, name + "_face.png"), shots, ground=ground)
    if poses:
        photo(os.path.join(sw.PREVIEWS, GROUP, name + "_pose.png"), poses, rig=rig, ground=ground)
    return rig, body


def unity_euler(R):
    """Blender rotation matrix (model axes) -> the three numbers for Unity's Quaternion.Euler."""
    M = np.array([[-1.0, 0, 0], [0, 0, 1], [0, -1, 0]])
    Q = M @ np.asarray(R, float) @ M.T
    x = math.asin(max(-1, min(1, -Q[1, 2])))
    return tuple(round(math.degrees(a)) for a in (x, math.atan2(Q[0, 2], Q[2, 2]), math.atan2(Q[1, 0], Q[1, 1])))


def turn(axis, deg):
    return np.array(Matrix.Rotation(math.radians(deg), 3, axis))


def finish_still(name, pieces, sway, reach=None, rays=40, views=None, shots=None, ground=False):
    """Unrigged animal: join, sway into the vertex colour alpha, bake, export one mesh called `name`, render. sway(P) -> 0..1 per point."""
    ob = _join(pieces, name)
    P = verts_of(ob)
    ob.data.attributes["sway"].data.foreach_set("value", np.clip(sway(P), 0, 1).astype(np.float32))
    lo, hi = sw.bounds([ob])
    bake_soft([ob], reach or (hi - lo).length * 0.22, rays, ground)
    _normals(ob)
    bpy.context.view_layer.update()
    sw.export(name, GROUP, [ob])
    print(f"ASSET {GROUP}/{name} tris={sw.tri_count([ob])} verts={len(ob.data.vertices)} size=({hi.x - lo.x:.2f},{hi.y - lo.y:.2f},{hi.z - lo.z:.2f}) minz={lo.z:.3f} mats={sorted(s.name for s in ob.data.materials if s)}")
    sw.sheet_png(name, GROUP, [ob], views, person=False)
    if shots:
        photo(os.path.join(sw.PREVIEWS, GROUP, name + "_face.png"), shots, ground=ground)
    return ob


def fin(root, tip, material, thick, n=6, rows=3, edge=None, edge_from=0.7, scallop=0.0, side=None, cup=0.0, fan=0.0):
    """Fin between two curves. fan > 0 rounds the outer corners. thick at the root, thin at the rim. edge = material of the outer part, scallop = notches between the fin rays."""
    R, _, _ = resample(root, 1.0, 6)
    T, _, _ = resample(tip, 1.0, 6)

    def spread(Q, t):
        Q = np.array(Q)
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(Q, axis=0), axis=1))])
        return np.stack([np.interp(t * L[-1], L, Q[:, k]) for k in range(3)], 1)
    t = np.linspace(0, 1, n + 1)
    A, B = spread(R, t), spread(T, t)
    if fan:
        B = B + (A - B) * (fan * np.abs(2 * t - 1) ** 2.4)[:, None]
    if scallop:
        B = B + (A - B) * (scallop * (np.arange(n + 1) % 2))[:, None]
    G = np.stack([A + (B - A) * (j / rows) for j in range(rows + 1)])
    d1, d2 = np.gradient(G, axis=1), np.gradient(G, axis=0)
    N = np.cross(d1, d2)
    N /= np.maximum(np.linalg.norm(N, axis=2, keepdims=True), 1e-9)
    if side is not None and (N.reshape(-1, 3) @ V(*side)).sum() < 0:
        N = -N
    if cup:
        k = (np.arange(rows + 1) / rows)[:, None, None]
        G = G + N * cup * np.sin(k * math.pi * 0.9)
    half = thick * 0.5 * (1 - 0.72 * np.arange(rows + 1) / rows)[:, None, None]
    m = (rows + 1) * (n + 1)
    P = np.concatenate([(G + N * half).reshape(-1, 3), (G - N * half).reshape(-1, 3)])
    ix = lambda j, i: j * (n + 1) + i
    faces, mi = [], []
    for j in range(rows):
        for i in range(n):
            q = (ix(j, i), ix(j, i + 1), ix(j + 1, i + 1), ix(j + 1, i))
            faces += [q, tuple(m + a for a in q[::-1])]
            mi += [int((j + 0.5) / rows > edge_from)] * 2
    rim = [ix(0, i) for i in range(n + 1)] + [ix(j, n) for j in range(1, rows + 1)] + [ix(rows, i) for i in range(n - 1, -1, -1)] + [ix(j, 0) for j in range(rows - 1, 0, -1)]
    for a, b in zip(rim, rim[1:] + rim[:1]):
        faces.append((a, m + a, m + b, b))
        mi.append(int(min(a, b) // (n + 1) / rows > edge_from))
    ob = sw.from_mesh("fin", P, faces, material)
    if edge:
        ob.data.materials.append(sw.mat(edge))
        ob.data.polygons.foreach_set("material_index", mi)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    return ob


def flat(poly, thick, material, place=None, rnd=0.5):
    """Thin closed plate from a 2D outline; place(x, y, z) -> 3D bends it into position."""
    n = len(poly)
    c = np.mean(poly, axis=0)
    P = [(*q, thick / 2) for q in poly] + [(*c, thick / 2)] + [(*q, -thick / 2) for q in poly] + [(*c, -thick / 2)]
    P = [place(*q) for q in P] if place else P
    F = [(i, (i + 1) % n, n) for i in range(n)] + [(n + 1 + (i + 1) % n, n + 1 + i, 2 * n + 1) for i in range(n)]
    F += [(i, n + 1 + i, n + 1 + (i + 1) % n, (i + 1) % n) for i in range(n)]
    ob = sw.from_mesh("flat", P, F, material)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", rnd)
    sw.metric_uv(ob)
    return ob


def pose(rig, angles):
    """angles = {bone: (x, y, z) degrees} about the model axes, X first, then Y, then Z (or a Matrix/Quaternion)."""
    for b in rig.pose.bones:
        b.rotation_mode = "QUATERNION"
        b.rotation_quaternion = (1, 0, 0, 0)
        b.location = (0, 0, 0)
    for n, a in (angles or {}).items():
        if n not in rig.pose.bones:
            if not n.startswith("tail"):
                print("WARN no bone", n)
            continue
        b = rig.pose.bones[n]
        if len(a) == 3 and hasattr(a[0], "__len__"):
            b.rotation_quaternion = Matrix(np.asarray(a).tolist()).to_quaternion()
            continue
        if len(a) == 6:
            b.location = a[3:]
        e = Euler([math.radians(x) for x in a[:3]], "XYZ")
        b.rotation_quaternion = e.to_quaternion()
    bpy.context.view_layer.update()


# ------------------------------------------------------------------ review renders
def photo(out, shots, size=520, rig=None, cols=4, ground=True, sun=(48, 8, -38), zmin=0.0, wire=None):
    """Contact sheet. shot = dict(at=(x,y,z), r=radius shown, yaw, pitch, pose=None). wire = object whose triangles are drawn."""
    sc = bpy.context.scene
    extra = []
    if wire is not None:
        wo = wire.copy()
        wo.data = wire.data.copy()
        sc.collection.objects.link(wo)
        m = wo.modifiers.new("w", "WIREFRAME")
        m.thickness = min(s["r"] for s in shots) * 0.006
        m.use_replace, m.offset = True, 1.0
        wo.data.materials.clear()
        wo.data.materials.append(sw.mat("eye_dark"))
        extra.append(wo)
    if ground:
        gp = sw.from_mesh("ground", [(-400, -400, zmin), (400, -400, zmin), (400, 400, zmin), (-400, 400, zmin)], [(0, 1, 2, 3)], None)
        gm = bpy.data.materials.new("gp2")
        gm.use_nodes = True
        gb = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        gb.inputs["Base Color"].default_value, gb.inputs["Roughness"].default_value = (0.30, 0.36, 0.22, 1), 1.0
        gp.data.materials.append(gm)
        extra.append(gp)
    s = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    s.data.energy, s.data.angle, s.data.color = 3.6, 0.05, (1.0, 0.93, 0.80)
    s.rotation_euler = [math.radians(a) for a in sun]
    sc.collection.objects.link(s)
    extra.append(s)
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (0.52, 0.70, 0.92, 1), 0.75
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    extra.append(cam)
    sc.camera = cam
    cam.data.lens = 70
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 12
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x = sc.render.resolution_y = size
    sc.render.image_settings.file_format = "PNG"
    for m in ("eye_dark",):
        if m in bpy.data.materials:
            b = next(n for n in bpy.data.materials[m].node_tree.nodes if n.type == "BSDF_PRINCIPLED")
            b.inputs["Roughness"].default_value = 0.22
    os.makedirs(os.path.dirname(out), exist_ok=True)
    tiles = []
    for i, sh in enumerate(shots):
        if rig is not None:
            pose(rig, sh.get("pose"))
        c = Vector(sh["at"])
        y, p = math.radians(sh.get("yaw", -32)), math.radians(sh.get("pitch", 12))
        d = Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
        dist = sh["r"] * 4.4
        cam.location = c + d * dist
        cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
        cam.data.clip_start, cam.data.clip_end = dist * 0.02, dist * 20 + 100
        tmp = out[:-4] + f".tmp{i}.png"
        sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(tmp)
        a = np.zeros(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        tiles.append(a.reshape(size, size, 4))
        bpy.data.images.remove(img)
        os.remove(tmp)
    while len(tiles) % cols and len(tiles) > cols:
        tiles.append(np.ones_like(tiles[0]))
    rows = [np.concatenate(tiles[i:i + cols], axis=1) for i in range(0, len(tiles), cols)]
    full = np.concatenate(rows[::-1], axis=0)
    img = bpy.data.images.new("sheet2", full.shape[1], full.shape[0])
    img.pixels.foreach_set(full.ravel())
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    for e in extra:
        bpy.data.objects.remove(e, do_unlink=True)
    if rig is not None:
        pose(rig, None)
