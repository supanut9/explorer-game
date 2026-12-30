"""Modelling kit for people.py: numpy pieces, lofts, skin weights, assembly and previews.

A Piece is one bit of anatomy or costume: vertices, faces, a material slot, skin weights and a tint. Pieces are built
at their final density instead of through modifiers, so edge loops sit exactly where elbows and knees need them.
Everything is in model space: metres, Z up, facing -Y, the character's own left is +X.
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import swlib as sw  # noqa: E402

FRONT, UP, LEFT = np.array([0.0, -1, 0]), np.array([0.0, 0, 1]), np.array([1.0, 0, 0])


# ------------------------------------------------------------------ maths
def vec(*a):
    return np.array(a, dtype=float)


def unit(a):
    a = np.asarray(a, dtype=float)
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-12)


def smooth(a, b, x):
    t = np.clip((np.asarray(x, dtype=float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def spow(x, e):
    return np.sign(x) * np.abs(x) ** e


def gauss(x, s):
    return np.exp(-np.asarray(x) ** 2 / (2 * s * s))


def curve(keys, x):
    """Smooth curve without overshoot through [(x, value or tuple), ...] (PCHIP)."""
    xs = np.array([k[0] for k in keys], dtype=float)
    ys = np.array([np.atleast_1d(k[1]) for k in keys], dtype=float)
    x = np.asarray(x, dtype=float)
    h, d = np.diff(xs), np.diff(ys, axis=0) / np.diff(xs)[:, None]
    m = np.zeros_like(ys)
    m[0], m[-1] = d[0], d[-1]
    for i in range(1, len(xs) - 1):
        ok = d[i - 1] * d[i] > 0
        a, b = np.where(ok, d[i - 1], 1), np.where(ok, d[i], 1)
        w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
        m[i] = np.where(ok, (w1 + w2) / (w1 / a + w2 / b), 0)
    q = np.clip(x, xs[0], xs[-1]).ravel()
    i = np.clip(np.searchsorted(xs, q, side="right") - 1, 0, len(xs) - 2)
    t, hh = ((q - xs[i]) / h[i])[:, None], h[i][:, None]
    out = ((2 * t ** 3 - 3 * t ** 2 + 1) * ys[i] + (t ** 3 - 2 * t ** 2 + t) * hh * m[i]
           + (3 * t ** 2 - 2 * t ** 3) * ys[i + 1] + (t ** 3 - t ** 2) * hh * m[i + 1])
    return out.reshape(x.shape) if ys.shape[1] == 1 else out.reshape(x.shape + (ys.shape[1],))


def spline(pts, n, ease=None):
    """n points evenly spaced on a smooth curve through pts. ease(t) remaps the spacing."""
    P = np.asarray(pts, dtype=float)
    if len(P) == 2:
        fine = P[0] + (P[1] - P[0]) * np.linspace(0, 1, 50)[:, None]
    else:
        t = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1) ** 0.6)])
        m = np.zeros_like(P)
        m[1:-1] = (P[2:] - P[:-2]) / (t[2:] - t[:-2])[:, None]
        m[0], m[-1] = 2 * (P[1] - P[0]) / t[1] - m[1], 2 * (P[-1] - P[-2]) / (t[-1] - t[-2]) - m[-2]
        q = np.linspace(0, t[-1], 40 * len(P))
        i = np.clip(np.searchsorted(t, q, side="right") - 1, 0, len(P) - 2)
        h = (t[i + 1] - t[i])[:, None]
        s = ((q - t[i])[:, None]) / h
        fine = ((2 * s ** 3 - 3 * s ** 2 + 1) * P[i] + (s ** 3 - 2 * s ** 2 + s) * h * m[i]
                + (3 * s ** 2 - 2 * s ** 3) * P[i + 1] + (s ** 3 - s ** 2) * h * m[i + 1])
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(fine, axis=0), axis=1))])
    u = np.linspace(0, 1, n) if ease is None else np.array([ease(k / (n - 1)) for k in range(n)])
    return np.stack([np.interp(u * L[-1], L, fine[:, k]) for k in range(3)], axis=1)


def tangents(P):
    P = np.asarray(P, dtype=float)
    d = np.zeros_like(P)
    d[1:-1] = unit(P[2:] - P[1:-1]) + unit(P[1:-1] - P[:-2])
    d[0], d[-1] = P[1] - P[0], P[-1] - P[-2]
    return unit(d)


# ------------------------------------------------------------------ pieces
class Piece:
    def __init__(self, v, f, mat, uv=None, rnd=None):
        self.v = np.asarray(v, dtype=float).reshape(-1, 3)
        self.f = [tuple(int(i) for i in q) for q in f]
        self.mat = [mat] * len(self.f) if isinstance(mat, str) else list(mat)
        self.uv = uv
        self.rnd = random.random() if rnd is None else rnd
        self.w = {}
        self.sway = np.zeros(len(self.v))
        self.shade = None  # one value per vertex: used instead of baked shade
        self.tone = None  # one painted shade per vertex, multiplied into the baked one (grooves, roots)
        self.keep = 1.0  # how much of the baked shade survives (1 = all, 0 = none)
        self.calm = None  # one value per vertex, multiplied into keep: places where the baked shade would only look like dirt
        self.nrm = None  # one normal per vertex: used instead of computed ones (zero = compute it)
        self.wear = 0.0  # strength of the light worn edge
        self.crease = (180, 180)  # angles above which (concave, convex) edges turn sharp
        self.hide = 0.10  # reach used when looking for faces that can never be seen; 0 = keep every face
        self.ring = np.zeros(len(self.v), dtype=int)
        self.loose = False  # swings about: no contact shade on whatever is behind it

    def copy(self):
        p = Piece(self.v.copy(), self.f, self.mat, None if self.uv is None else [list(u) for u in self.uv], self.rnd)
        p.w = {k: a.copy() for k, a in self.w.items()}
        p.sway, p.keep, p.wear, p.crease, p.ring, p.hide = self.sway.copy(), self.keep, self.wear, self.crease, self.ring.copy(), self.hide
        p.loose = self.loose
        p.shade = None if self.shade is None else self.shade.copy()
        p.tone = None if self.tone is None else self.tone.copy()
        p.calm = None if self.calm is None else self.calm.copy()
        p.nrm = None if self.nrm is None else self.nrm.copy()
        return p

    def flip(self):
        self.f = [q[::-1] for q in self.f]
        if self.uv is not None:
            self.uv = [u[::-1] for u in self.uv]
        return self

    def mirror(self):
        """The same piece on the other side of the body."""
        p = self.copy()
        p.v[:, 0] *= -1
        if p.nrm is not None:
            p.nrm[:, 0] *= -1
        swap = {"_l": "_r", "_r": "_l"}
        p.w = {(k[:-2] + swap[k[-2:]] if k[-2:] in swap else k): a for k, a in p.w.items()}
        return p.flip()

    def both(self):
        return [self, self.mirror()]

    def map(self, fn):
        self.v = np.asarray(fn(self.v), dtype=float)
        return self

    def move(self, by=(0, 0, 0), rot=(0, 0, 0), about=(0, 0, 0), scale=1.0):
        m = rot_matrix(rot)
        s = np.broadcast_to(np.asarray(scale, dtype=float), (3,))
        about = np.asarray(about, dtype=float)
        self.v = ((self.v - about) * s) @ m.T + about + np.asarray(by, dtype=float)
        if self.nrm is not None:
            self.nrm = unit(self.nrm / s) @ m.T
        return self

    def frame(self, origin, x, y, z):
        """Place a piece built around 0 so its axes point along x, y, z at origin."""
        self.v = np.asarray(origin) + self.v @ np.stack([x, y, z])
        if np.linalg.det(np.stack([x, y, z])) < 0:
            self.flip()
        return self

    def rigid(self, bone):
        self.w = {bone: np.ones(len(self.v))}
        return self

    def skin(self, weights):
        """weights: {bone: array} or a function of the vertex array returning that."""
        w = weights(self.v) if callable(weights) else weights
        self.w = {k: np.broadcast_to(np.asarray(a, dtype=float), (len(self.v),)).copy() for k, a in w.items()}
        return self

    def tris(self):
        return sum(len(q) - 2 for q in self.f)

    def neighbours(self):
        nb = [set() for _ in self.v]
        for q in self.f:
            for a, b in zip(q, q[1:] + q[:1]):
                nb[a].add(b)
                nb[b].add(a)
        return [list(s) for s in nb]

    def relax(self, mask, it=4, lam=0.5, keep=0.0):
        """Smooth vertex positions where mask (0..1 per vertex) is set. keep>0 pushes back to hold volume."""
        nb = self.neighbours()
        m = np.asarray(mask, dtype=float)
        ids = [i for i in range(len(self.v)) if m[i] > 0 and nb[i]]
        for step in range(it * (2 if keep else 1)):
            k = lam if step % 2 == 0 or not keep else -lam * keep
            new = self.v.copy()
            for i in ids:
                new[i] += (self.v[nb[i]].mean(0) - self.v[i]) * k * m[i]
            self.v = new
        return self

    def relax_weights(self, it=2, lam=0.5):
        nb = self.neighbours()
        for _ in range(it):
            for k, a in self.w.items():
                self.w[k] = np.array([a[i] + (a[n].mean() - a[i]) * lam if n else a[i] for i, n in enumerate(nb)])
        return self

    def normals(self):
        n = np.zeros_like(self.v)
        for q in self.f:
            a = face_area(self.v, q)
            for i in q:
                n[i] += a
        return unit(n)

    def bvh(self):
        tri = [(q[0], q[i], q[i + 1]) for q in self.f for i in range(1, len(q) - 1)]
        return BVHTree.FromPolygons([tuple(p) for p in self.v], tri), tri

    def weights_from(self, src):
        """Copy skin weights from the closest point of another piece, so belts and straps stick to the cloth below, also when the wind lifts it."""
        tree, tri = src.bvh()
        out, lifted = {k: np.zeros(len(self.v)) for k in src.w}, np.zeros(len(self.v))
        for i, p in enumerate(self.v):
            loc, _, idx, _ = tree.find_nearest(Vector(p))
            t = tri[idx]
            b = barycentric(np.array(loc), *src.v[list(t)])
            for k, a in src.w.items():
                out[k][i] = max(0.0, float(b @ a[list(t)]))
            lifted[i] = max(0.0, float(b @ src.sway[list(t)]))
        self.w, self.sway = out, np.maximum(self.sway, lifted)
        return self

    def drop(self, test):
        """Delete faces whose vertices all pass test(v array) -> bool array, then unused vertices."""
        bad = np.asarray(test(self.v), dtype=bool)
        keep = [i for i, q in enumerate(self.f) if not all(bad[k] for k in q)]
        return self.only(keep)

    def only(self, keep):
        self.f = [self.f[i] for i in keep]
        self.mat = [self.mat[i] for i in keep]
        if self.uv is not None:
            self.uv = [self.uv[i] for i in keep]
        if not np.isscalar(self.rnd):
            self.rnd = [self.rnd[i] for i in keep]
        used = sorted({i for q in self.f for i in q})
        new = {o: n for n, o in enumerate(used)}
        self.f = [tuple(new[i] for i in q) for q in self.f]
        self.v, self.sway, self.ring = self.v[used], self.sway[used], self.ring[used]
        self.w = {k: a[used] for k, a in self.w.items()}
        self.shade = None if self.shade is None else self.shade[used]
        self.tone = None if self.tone is None else self.tone[used]
        self.calm = None if self.calm is None else self.calm[used]
        self.nrm = None if self.nrm is None else self.nrm[used]
        return self


def rot_matrix(rot):
    """Euler XYZ in degrees -> 3x3."""
    from mathutils import Euler
    return np.array(Euler([math.radians(a) for a in rot]).to_matrix())


def face_area(v, q):
    n = np.zeros(3)
    for i in range(1, len(q) - 1):
        n += np.cross(v[q[i]] - v[q[0]], v[q[i + 1]] - v[q[0]])
    return n / 2


def barycentric(p, a, b, c):
    v0, v1, v2 = b - a, c - a, p - a
    d00, d01, d11, d20, d21 = v0 @ v0, v0 @ v1, v1 @ v1, v2 @ v0, v2 @ v1
    den = d00 * d11 - d01 * d01
    if abs(den) < 1e-16:
        return np.array([1.0, 0, 0])
    v, w = (d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den
    b = np.clip([1 - v - w, v, w], 0, 1)
    return b / b.sum()


def merge(pieces, rnd=None):
    """Join pieces into one (they keep their own materials and weights)."""
    v, f, m, uv, w, sway, base = [], [], [], [], {}, [], 0
    total = sum(len(p.v) for p in pieces)
    rn = []
    for p in pieces:
        v.append(p.v)
        f += [tuple(i + base for i in q) for q in p.f]
        m += p.mat
        uv += p.uv if p.uv is not None else box_uv(p)
        rn += [p.rnd] * len(p.f) if np.isscalar(p.rnd) else list(p.rnd)
        for k, a in p.w.items():
            w.setdefault(k, np.zeros(total))[base:base + len(p.v)] = a
        sway.append(p.sway)
        base += len(p.v)
    out = Piece(np.concatenate(v), f, m, uv, rn if rnd is None else rnd)
    out.w, out.sway = w, np.concatenate(sway)
    if any(p.nrm is not None for p in pieces):
        out.nrm = np.concatenate([np.zeros((len(p.v), 3)) if p.nrm is None else p.nrm for p in pieces])
    out.keep, out.wear, out.crease, out.hide = pieces[0].keep, pieces[0].wear, pieces[0].crease, pieces[0].hide
    return out


def box_uv(p):
    """1 UV = 1 metre, projected along each face's own normal."""
    ext = p.v.max(0) - p.v.min(0)
    axes = np.eye(3)[np.argsort(-ext)]
    ou, ov = random.random() * 7, random.random() * 7
    out = []
    for q in p.f:
        n = unit(face_area(p.v, q))
        t = next((a for a in axes if abs(a @ n) < 0.75), axes[-1])
        t = unit(t - n * (t @ n))
        b = np.cross(n, t)
        out.append([(p.v[i] @ t + ou, p.v[i] @ b + ov) for i in q])
    return out


def loft(rings, mat, cap0=None, cap1=None, loop=True, rnd=None, out=None):
    """Skin a list of equally long point rings. cap: None = open, a number = pole pushed out that far, or a 3D point."""
    R = [np.asarray(r, dtype=float) for r in rings]
    n, m = len(R[0]), len(R)
    v = np.concatenate(R)
    U = np.concatenate([[0], np.cumsum([np.linalg.norm(R[i + 1] - R[i], axis=1).mean() for i in range(m - 1)])])
    per = np.mean([np.linalg.norm(np.roll(r, -1, axis=0) - r, axis=1)[:n if loop else n - 1].sum() for r in R])
    cols = n if loop else n - 1
    ou, ov = random.random() * 5, random.random() * 5
    f, uv = [], []
    for i in range(m - 1):
        for k in range(cols):
            k2 = (k + 1) % n
            f.append((i * n + k, i * n + k2, (i + 1) * n + k2, (i + 1) * n + k))
            a, b = ov + per * k / cols, ov + per * (k + 1) / cols
            uv.append([(ou + U[i], a), (ou + U[i], b), (ou + U[i + 1], b), (ou + U[i + 1], a)])
    s = 0.0
    for j, q in enumerate(f):
        i = j // cols
        c = (R[i].mean(0) + R[i + 1].mean(0)) / 2
        a = face_area(v, q)
        s += a @ (np.asarray(out) if out is not None else (v[list(q)].mean(0) - c))
    ring = np.repeat(np.arange(m), n)
    for cap, i, sgn in ((cap0, 0, 1), (cap1, m - 1, -1)):
        if cap is None:
            continue
        c = R[i].mean(0)
        if np.isscalar(cap):
            inner = R[1 if i == 0 else m - 2].mean(0)
            d = c - inner
            ax = unit(d) if np.linalg.norm(d) > 1e-6 else unit(face_area(R[i], range(n)))
            tip = c + ax * cap
        else:
            tip = np.asarray(cap, dtype=float)
        k0 = len(v)
        v = np.concatenate([v, [tip]])
        ring = np.append(ring, i)
        rr = np.linalg.norm(R[i] - c, axis=1).mean()
        for k in range(cols):
            k2 = (k + 1) % n
            f.append((k0, i * n + k2, i * n + k) if sgn > 0 else (k0, i * n + k, i * n + k2))
            a, b = ov + per * k / cols, ov + per * (k + 1) / cols
            e = U[i] - rr * sgn
            uv.append([(ou + e, (a + b) / 2), (ou + U[i], b), (ou + U[i], a)] if sgn > 0 else [(ou + e, (a + b) / 2), (ou + U[i], a), (ou + U[i], b)])
    p = Piece(v, f, mat, uv, rnd)
    p.ring = ring
    if s < 0:
        p.flip()
    return p


def circle(n, phase=0.0):
    t = 2 * math.pi * np.arange(n) / n + phase
    return np.cos(t), np.sin(t)


def hring(z, rx, front, back=None, cy=0.0, cx=0.0, n=16, p=2.2, dz=0.0, angles=None):
    """Horizontal body section, starting at the front and going round by the character's left.
    front/back: depth to either side of cy. dz: number or function(angle) added to z."""
    t = 2 * math.pi * np.arange(n) / n if angles is None else np.asarray(angles)
    back = front if back is None else back
    s, c = spow(np.sin(t), 2 / p), spow(np.cos(t), 2 / p)
    zz = z + (dz(t) if callable(dz) else dz)
    return np.stack([cx + rx * s, cy - np.where(c > 0, front, back) * c, np.broadcast_to(zz, t.shape)], axis=1)


def limb_rings(path, radii, n, ref, p=2.0, phase=0.0):
    """Sections across a path. radii: per point r or (r along ref, r across). Vertex 0 points along ref."""
    P = np.asarray(path, dtype=float)
    T = tangents(P)
    refs = np.asarray([ref(q) for q in P]) if callable(ref) else np.broadcast_to(np.asarray(ref, dtype=float), P.shape)
    N = unit(refs - T * (refs * T).sum(1)[:, None])
    B = np.cross(T, N)
    c, s = circle(n, phase)
    c, s = spow(c, 2 / p), spow(s, 2 / p)
    rad = np.array([(r, r) if np.isscalar(r) else tuple(r) for r in radii], dtype=float)
    return [P[i] + np.outer(c, N[i]) * rad[i, 0] + np.outer(s, B[i]) * rad[i, 1] for i in range(len(P))]


def ball(c, r, mat, n=10, m=6, p=2.0, rnd=None):
    """Rounded blob: r = (x, y, z) radii, p>2 makes it boxier."""
    r = np.broadcast_to(np.asarray(r, dtype=float), (3,))
    rings = []
    for j in range(1, m):
        a = -math.pi / 2 + math.pi * j / m
        rings.append(hring(c[2] + r[2] * float(spow(np.sin(a), 2 / p)), r[0] * float(np.cos(a) ** (2 / p)), r[1] * float(np.cos(a) ** (2 / p)), cx=c[0], cy=c[1], n=n, p=p))
    return loft(rings, mat, cap0=vec(c[0], c[1], c[2] - r[2]), cap1=vec(c[0], c[1], c[2] + r[2]), rnd=rnd)


def rounded_box(size, mat, bev=0.02, n=2, taper=1.0, rnd=None):
    """Soft box around 0 with n-segment rounded corners. taper scales the top."""
    x, y, z = (s / 2 for s in size)
    b = min(bev, x * 0.95, y * 0.95, z * 0.95)
    plan = []
    for q in range(4):
        cx, cy = ((x - b), -(x - b), -(x - b), (x - b))[q], ((y - b), (y - b), -(y - b), -(y - b))[q]
        for k in range(n + 1):
            a = math.pi / 2 * (q + k / n)
            plan.append((cx, cy, math.cos(a), math.sin(a)))
    plan = np.array(plan)
    rings = []
    for side in (-1, 1):
        for k in (range(n, -1, -1) if side < 0 else range(n + 1)):
            a = math.pi / 2 * k / n
            zz, rr = side * (z - b + b * math.sin(a)), b * math.cos(a)
            s = lerp(1.0, taper, (zz + z) / (2 * z))
            rings.append(np.stack([(plan[:, 0] + plan[:, 2] * rr) * s, (plan[:, 1] + plan[:, 3] * rr) * s, np.full(len(plan), zz)], axis=1))
    return loft(rings, mat, cap0=0.0, cap1=0.0, rnd=rnd)


def torus(c, r, tube, mat, n=16, m=6, axis=(0, 0, 1), rnd=None):
    """Ring around an axis. r: number or (a, b) half sizes, tube: number or (radial, along axis)."""
    ax = unit(axis)
    u = unit(np.cross(ax, FRONT if abs(ax @ FRONT) < 0.9 else UP))
    w = np.cross(ax, u)
    ra, rb = (r, r) if np.isscalar(r) else r
    ta, tb = (tube, tube) if np.isscalar(tube) else tube
    cs, sn = circle(n)
    rings = []
    for k in range(n):
        o = u * cs[k] * ra + w * sn[k] * rb
        d = unit(u * cs[k] / ra + w * sn[k] / rb)
        a, b = circle(m)
        rings.append(np.asarray(c) + o + np.outer(a, d) * ta + np.outer(b, ax) * tb)
    p = loft(rings + [rings[0]], mat, rnd=rnd)
    N = n * m
    p.f = [tuple(i % N for i in q) for q in p.f]
    p.v, p.sway, p.ring = p.v[:N], p.sway[:N], p.ring[:N]
    return p


def strip(guide, src, width, thick, mat, n=12, lift=0.001, edge=0.35, rnd=None, taper=None, project=True):
    """Flat band that lies on another piece: guide points are pulled onto its surface and lifted clear of it.
    Returns the band, skinned like src."""
    path = spline(guide, n)
    tree, _ = src.bvh()
    if project:
        P, N = [], []
        for q in path:
            loc, nor, _, _ = tree.find_nearest(Vector(q))
            P.append(np.array(loc))
            N.append(np.array(nor))
        P, N = np.array(P), np.array(N)
        for _ in range(2):
            N[1:-1] = unit(N[:-2] + 2 * N[1:-1] + N[2:])
        P[1:-1] = (P[:-2] + 2 * P[1:-1] + P[2:]) / 4
    else:
        P, N = path, np.array([np.array(tree.find_nearest(Vector(q))[1]) for q in path])
    T = tangents(P)
    N = unit(N - T * (N * T).sum(1)[:, None])
    B = np.cross(T, N)
    half = np.array([width / 2 * (1.0 if taper is None else taper(i / (n - 1))) for i in range(n)])
    up = np.zeros(n)
    for i in range(n):  # highest cloth under this section
        h = [-0.02]
        for k in (-0.9, -0.45, 0, 0.45, 0.9):
            hit = tree.ray_cast(Vector(P[i] + B[i] * half[i] * k + N[i] * 0.045), Vector(-N[i]), 0.09)
            if hit[0] is not None:
                h.append(0.045 - hit[3])
        up[i] = max(h)
    up = np.maximum(up, np.convolve(np.pad(up, 1, mode="edge"), [0.25, 0.5, 0.25], "valid")) + lift
    rings = []
    e = thick * edge
    for i in range(n):
        w, o = half[i], P[i] + N[i] * up[i]
        rings.append(np.array([o - B[i] * w - N[i] * thick * 0.5, o - B[i] * (w - e) + N[i] * thick, o + B[i] * (w - e) + N[i] * thick, o + B[i] * w - N[i] * thick * 0.5]))
    p = loft(rings, mat, loop=False, out=N[n // 2], rnd=rnd)
    f0 = p.f[3 * (n // 2) + 1]
    if unit(face_area(p.v, f0)) @ N[n // 2] < 0:
        p.flip()
    p.crease = (180, 50)
    return p.weights_from(src) if src.w else p


def trim(src, loop, mat, out=0.004, over=0.010, thick=0.007, closed=False, rnd=None, facing=0.0):
    """Bound edge: a soft piping along a chain of src's border vertices. It copies their weights, so it never comes loose.
    facing: how far the edge turns inwards, which hides the unlined inside of an open jacket."""
    P = src.v[loop]
    N = src.normals()[loop]
    if closed:
        T = unit(np.roll(P, -1, axis=0) - np.roll(P, 1, axis=0))
    else:
        T = tangents(P)
    N = unit(N - T * (N * T).sum(1)[:, None])
    B = np.cross(T, N)
    nb = src.neighbours()
    inside = set(loop)
    away = np.array([(src.v[[j for j in nb[i] if j not in inside]].mean(0) - src.v[i]) if any(j not in inside for j in nb[i]) else np.zeros(3) for i in loop])
    if (away * B).sum() > 0:
        B = -B  # B now points off the cloth
    rings = [np.array([P[i] - B[i] * over - N[i] * 0.002, P[i] - B[i] * over * 0.45 + N[i] * thick, P[i] + B[i] * out - N[i] * 0.003] + ([P[i] - B[i] * 0.004 - N[i] * facing] if facing else [])) for i in range(len(P))]
    if closed:
        rings.append(rings[0])
    p = loft(rings, mat, loop=False, out=None if closed else N.mean(0), rnd=rnd)
    f0 = p.f[len(p.f) // 2]
    if unit(face_area(p.v, f0)) @ N[p.ring[f0[0]] % len(P)] < 0:
        p.flip()
    p.w = {k: np.repeat(np.append(a[loop], a[loop][:1]) if closed else a[loop], len(rings[0])) for k, a in src.w.items()}
    p.crease = (180, 180)
    return p


def patch(src, at, out, w, h, mat, thick=0.006, nx=4, ny=4, shape=None, up=UP, rnd=None):
    """Sewn-on patch, pocket flap or badge that hugs src around the point `at`. shape(u, v) -> (u, v) bends the -1..1 square."""
    tree, _ = src.bvh()
    out = unit(out)
    side = unit(np.cross(up, out))
    upv = np.cross(out, side)
    at = np.asarray(at, dtype=float)

    def drop(u, v, lift):
        u, v = shape(u, v) if shape else (u, v)
        o = at + side * u * w / 2 + upv * v * h / 2 + out * 0.08
        loc, nor, _, _ = tree.ray_cast(Vector(o), Vector(-out), 0.25)
        if loc is None:
            loc, nor, _, _ = tree.find_nearest(Vector(at + side * u * w / 2 + upv * v * h / 2))
        nor = np.array(nor)
        return np.array(loc) + (nor if nor @ out > 0 else -nor) * lift
    V = [drop(-1 + 2 * i / nx, -1 + 2 * j / ny, thick) for j in range(ny + 1) for i in range(nx + 1)]
    F = [(j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i) for j in range(ny) for i in range(nx)]
    rim = [(i, 0) for i in range(nx)] + [(nx, j) for j in range(ny)] + [(i, ny) for i in range(nx, 0, -1)] + [(0, j) for j in range(ny, 0, -1)]
    base = len(V)
    V += [drop((-1 + 2 * i / nx) * 1.05, (-1 + 2 * j / ny) * 1.05, -0.002) for i, j in rim]
    m = len(rim)
    for k in range(m):
        a, b = rim[k], rim[(k + 1) % m]
        F.append((a[1] * (nx + 1) + a[0], base + k, base + (k + 1) % m, b[1] * (nx + 1) + b[0]))
    p = Piece(V, F, mat, rnd=rnd)
    if sum(face_area(p.v, q) @ out for q in p.f) < 0:
        p.flip()
    return p.weights_from(src) if src.w else p


def round_corners(k=0.75):
    """Shape for patch(): a square with soft corners."""
    def f(u, v):
        q = max(abs(u), abs(v), 1e-6)
        r = max(math.hypot(u, v), 1e-6)
        return lerp(u, u * q / r, k), lerp(v, v * q / r, k)
    return f


def thin(piece, tris, protect=None):
    """Collapse edges until about `tris` triangles are left. protect(v) -> 0..1 keeps important areas dense.
    Skin weights are re-read from the original."""
    me = bpy.data.meshes.new("thin")
    me.from_pydata([tuple(v) for v in piece.v], [], piece.f)
    ob = bpy.data.objects.new("thin", me)
    bpy.context.collection.objects.link(ob)
    m = ob.modifiers.new("d", "DECIMATE")
    m.ratio = min(1.0, tris / piece.tris())
    if protect is not None:
        g = ob.vertex_groups.new(name="w")
        for i, w in enumerate(np.clip(protect(piece.v), 0, 1)):
            g.add([i], float(1 - w), "REPLACE")
        m.vertex_group, m.vertex_group_factor = "w", 1.0
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg).data
    q = Piece([tuple(v.co) for v in ev.vertices], [tuple(f.vertices) for f in ev.polygons], piece.mat[0], rnd=piece.rnd if np.isscalar(piece.rnd) else 0.5)
    bpy.data.objects.remove(ob, do_unlink=True)
    q.weights_from(piece)
    q.keep, q.wear, q.crease, q.hide = piece.keep, piece.wear, piece.crease, piece.hide
    return q


def face_samples(v, q, step=0.016):
    """Points all over a face, 1.6 cm apart, so that a big one that only peeps out under the hair counts as visible."""
    c = v[list(q)].mean(0)
    out = [c]
    for a, b in zip(q, q[1:] + q[:1]):
        A, B = lerp(v[a], c, 0.10), lerp(v[b], c, 0.10)
        m = max(1, int(np.linalg.norm(B - A) / step))
        rim = [lerp(A, B, k / m) for k in range(m)]
        out += rim + ([lerp(o, c, 0.45) for o in rim] if m > 1 else [])
    return out


def cull(pieces, rays=26):
    """Remove faces that nobody can ever see: every ray leaving them is stopped by another surface close by."""
    V, F, base = [], [], 0
    for p in pieces:
        V += [tuple(q) for q in p.v]
        F += [tuple(i + base for i in q) for q in p.f]
        base += len(p.v)
    tree = BVHTree.FromPolygons(V, F)
    dirs = [np.array(d) for d in sw._hemisphere(rays)]
    dirs = [dirs[i] for i in np.random.RandomState(2).permutation(rays)]
    before = sum(p.tris() for p in pieces)
    for p in pieces:
        if not p.hide:
            continue
        keep = []
        for i, q in enumerate(p.f):
            n = unit(face_area(p.v, q))
            u = unit(np.cross(n, vec(0.31, 0.77, 0.55)))
            w = np.cross(n, u)
            seen = False
            for pt in face_samples(p.v, q):
                o = Vector(pt + n * 0.0015)
                for d in dirs:
                    if tree.ray_cast(o, Vector(u * d[0] + w * d[1] + n * d[2]), p.hide)[0] is None:
                        seen = True
                        break
                if seen:
                    break
            if seen:
                keep.append(i)
        if len(keep) < len(p.f):
            p.only(keep)
    pieces[:] = [p for p in pieces if p.f]
    print(f"CULL {before} -> {sum(p.tris() for p in pieces)} tris")
    return pieces


# ------------------------------------------------------------------ assembly
def _sharp_edges(v, faces, crease):
    """Edges that fold more than the (concave, convex) limits in degrees."""
    fn, fc, ef = [], [], {}
    for i, q in enumerate(faces):
        fn.append(unit(face_area(v, q)))
        fc.append(v[list(q)].mean(0))
        for a, b in zip(q, q[1:] + q[:1]):
            ef.setdefault((min(a, b), max(a, b)), []).append(i)
    out = []
    for e, fs in ef.items():
        if len(fs) != 2:
            continue
        a, b = fs
        ang = math.degrees(math.acos(max(-1, min(1, fn[a] @ fn[b]))))
        concave = fn[a] @ (fc[b] - fc[a]) > 0
        if ang > crease[0 if concave else 1]:
            out.append(e)
    return out


def prune(weights, n, limit=4, floor=0.02):
    """Keep the four strongest bones per vertex and make them add up to one."""
    names = list(weights)
    W = np.stack([np.asarray(weights[k], dtype=float) for k in names], axis=1)
    W[W < floor * np.maximum(W.max(1, keepdims=True), 1e-9)] = 0
    if W.shape[1] > limit:
        cut = np.sort(W, axis=1)[:, -limit][:, None]
        W[W < cut] = 0
    s = W.sum(1)
    if (s < 1e-6).any():
        raise ValueError(f"{int((s < 1e-6).sum())} of {n} vertices have no weight")
    return names, W / s[:, None]


def to_object(name, pieces):
    """One Blender mesh from many pieces, with swlib's piece attributes, UVs, vertex groups and sharp edges."""
    V = np.concatenate([p.v for p in pieces])
    F, M, UV, RND, sharp, base = [], [], [], [], [], 0
    for p in pieces:
        F += [tuple(i + base for i in q) for q in p.f]
        M += p.mat
        UV += p.uv if p.uv is not None else box_uv(p)
        RND += [p.rnd] * len(p.f) if np.isscalar(p.rnd) else list(p.rnd)
        if min(p.crease) < 180:
            sharp += [(a + base, b + base) for a, b in _sharp_edges(p.v, p.f, p.crease)]
        base += len(p.v)
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in V], [], F)
    slots = sorted(set(M))
    for s in slots:
        me.materials.append(sw.mat(s))
    me.polygons.foreach_set("material_index", np.array([slots.index(m) for m in M], dtype=np.int32))
    me.update()
    layer = me.uv_layers.new(name="UVMap")
    layer.data.foreach_set("uv", np.array([c for u in UV for c in u], dtype=np.float32).ravel())
    a = me.attributes.new("rnd", "FLOAT", "FACE")
    a.data.foreach_set("value", np.array(RND, dtype=np.float32))
    sw._face_attr(me, "edge", 0.0)
    a = me.attributes.new("sway", "FLOAT", "POINT")
    a.data.foreach_set("value", np.concatenate([p.sway for p in pieces]).astype(np.float32))
    me.shade_smooth()
    if sharp:
        want = {(min(a, b), max(a, b)) for a, b in sharp}
        flag = [tuple(sorted(e.vertices)) in want for e in me.edges]
        me.edges.foreach_set("use_edge_sharp", flag)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    base = 0
    for p in pieces:
        names, W = prune(p.w, len(p.v))
        for j, bone in enumerate(names):
            g = ob.vertex_groups.get(bone) or ob.vertex_groups.new(name=bone)
            for i in np.nonzero(W[:, j] > 0)[0]:
                g.add([int(base + i)], float(W[i, j]), "REPLACE")
        base += len(p.v)
    return ob


def set_normals(ob, pieces, weighted=True):
    """Area-weighted normals (flat panels stay flat), except where a piece brings its own."""
    if weighted:
        m = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
        m.keep_sharp, m.weight, m.mode = True, 50, "FACE_AREA_WITH_ANGLE"
        dg = bpy.context.evaluated_depsgraph_get()
        n = len(ob.data.loops) * 3
        src = np.zeros(n, dtype=np.float32)
        ev = ob.evaluated_get(dg).data
        ev.corner_normals.foreach_get("vector", src)
        ob.modifiers.clear()
    else:
        src = np.zeros(len(ob.data.loops) * 3, dtype=np.float32)
        ob.data.corner_normals.foreach_get("vector", src)
    N = src.reshape(-1, 3)
    base = li = 0
    for p in pieces:
        for q in p.f:
            if p.nrm is not None:
                own = p.nrm[list(q)]
                N[li:li + len(q)] = np.where(np.abs(own).sum(1)[:, None] > 0, own, N[li:li + len(q)])
            li += len(q)
        base += len(p.v)
    ob.data.normals_split_custom_set([tuple(x) for x in N])


def finish_shade(ob, pieces, lo=0.0):
    """Average the baked shade per vertex, then apply each piece's own shade, keep and wear settings."""
    me = ob.data
    col = np.zeros(len(me.loops) * 4, dtype=np.float32)
    a = me.color_attributes["Col"]
    a.data.foreach_get("color", col)
    col = col.reshape(-1, 4)
    vi = np.zeros(len(me.loops), dtype=np.int32)
    me.loops.foreach_get("vertex_index", vi)
    s, c = np.zeros(len(me.vertices)), np.zeros(len(me.vertices))
    np.add.at(s, vi, col[:, 0])
    np.add.at(c, vi, 1)
    s /= np.maximum(c, 1)
    loose = [q for p in pieces if p.loose for q in p.v]
    if loose:
        from mathutils.kdtree import KDTree
        tree = KDTree(len(loose))
        for i, q in enumerate(loose):
            tree.insert(q, i)
        tree.balance()
        base = 0
        for p in pieces:
            if not p.loose and p.w.get("head", np.zeros(1)).max() < 0.5:
                d = np.array([tree.find(q)[2] for q in p.v])
                s[base:base + len(p.v)] = 1 - (1 - s[base:base + len(p.v)]) * smooth(0.02, 0.16, d)
            base += len(p.v)
    base = 0
    wear = np.zeros(len(me.vertices))
    for p in pieces:
        r = slice(base, base + len(p.v))
        s[r] = p.shade if p.shade is not None else 1 - (1 - s[r]) * p.keep * (1.0 if p.calm is None else p.calm)
        if p.tone is not None:
            s[r] *= p.tone
        if p.wear:
            nb, n = p.neighbours(), p.normals()
            cv = np.array([-(unit(p.v[k] - p.v[i]) @ n[i]).mean() if k else 0 for i, k in enumerate(nb)])
            wear[r] = np.clip((cv - 0.10) * 3.2, 0, 1) * p.wear
        base += len(p.v)
    col[:, 0] = np.clip(lo + (1 - lo) * s[vi], 0, 1)
    col[:, 2] = wear[vi]
    a.data.foreach_set("color", col.ravel())


def bind(ob, arm):
    ob.parent = arm
    m = ob.modifiers.new("arm", "ARMATURE")
    m.object = arm
    return ob


def see_through(objs, label="", step=0.007, pitches=(-30, 0, 35), yaws=8, near=0.015):
    """The game does not draw back faces. Look at the posed model from all around and report where a back face comes first
    and nothing else follows within `near`: there the player would see right through it. Returns the share of rays in percent."""
    dg = bpy.context.evaluated_depsgraph_get()
    V, F, M, base = [], [], [], 0
    for o in objs:
        me = o.evaluated_get(dg).data
        co = np.zeros(len(me.vertices) * 3, dtype=np.float32)
        me.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3) @ np.array(o.matrix_world)[:3, :3].T + np.array(o.matrix_world)[:3, 3]
        V.append(co)
        for q in me.polygons:
            F.append(tuple(i + base for i in q.vertices))
            M.append(me.materials[q.material_index].name)
        base += len(co)
    V = np.concatenate(V)
    tree = BVHTree.FromPolygons([tuple(p) for p in V], F)
    c, r = (V.max(0) + V.min(0)) / 2, float(np.linalg.norm(V.max(0) - V.min(0)) / 2)
    hits, bad, where = 0, 0, {}
    for pitch in pitches:
        for k in range(yaws):
            y, p = 2 * math.pi * (k + 0.3) / yaws, math.radians(pitch)
            d = -vec(math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p))
            u = unit(np.cross(d, UP))
            w = np.cross(u, d)
            U, W = (V - c) @ u, (V - c) @ w
            for a in np.arange(U.min(), U.max(), step):
                for b in np.arange(W.min(), W.max(), step):
                    loc, nor, i, _ = tree.ray_cast(Vector(c + u * a + w * b - d * r * 1.5), Vector(d))
                    if loc is None:
                        continue
                    hits += 1
                    if nor.dot(Vector(d)) > 0.02:
                        o, back = loc, True
                        while back and (loc - o).length < near:  # another skin right behind it closes the view
                            nxt = tree.ray_cast(loc + Vector(d) * 1e-4, Vector(d), near)
                            if nxt[0] is None:
                                break
                            loc, back = nxt[0], nxt[1].dot(Vector(d)) > 0
                        if not back:
                            continue
                        loc = o
                        bad += 1
                        key = (M[i], round(loc.x / 0.06), round(loc.y / 0.06), round(loc.z / 0.06))
                        n, s0, dd = where.get(key, (0, np.zeros(3), {}))
                        dd[(round(math.degrees(y)), pitch)] = dd.get((round(math.degrees(y)), pitch), 0) + 1
                        where[key] = (n + 1, s0 + np.array(loc), dd)
    print(f"HOLES {label} {100 * bad / max(hits, 1):.2f}% of {hits} rays")
    for (m, *_), (n, s0, dd) in sorted(where.items(), key=lambda q: -q[1][0])[:9]:
        if n >= 6:
            v = max(dd, key=dd.get)
            print(f"      {n:4d} {m:14s} at {np.round(s0 / n, 3)} seen from yaw {v[0]} pitch {v[1]}")
    return 100 * bad / max(hits, 1)


# ------------------------------------------------------------------ previews
def studio():
    """Game-like light: warm sun from the front left, blue sky fill, soft ground."""
    sc = bpy.context.scene
    made = []
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.data.angle, sun.data.color = 3.3, 0.12, (1.0, 0.94, 0.83)
    sun.rotation_euler = (math.radians(46), math.radians(6), math.radians(-36))
    rim = bpy.data.objects.new("rim", bpy.data.lights.new("rim", "SUN"))
    rim.data.energy, rim.data.color, rim.data.use_shadow = 0.9, (0.75, 0.88, 1.0), False
    rim.rotation_euler = (math.radians(58), 0, math.radians(140))
    for o in (sun, rim):
        sc.collection.objects.link(o)
        made.append(o)
    w = bpy.data.worlds.get("studio") or bpy.data.worlds.new("studio")
    sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (0.60, 0.74, 0.90, 1), 0.80
    gp = sw.from_mesh("ground", [(-40, -40, 0), (40, -40, 0), (40, 40, 0), (-40, 40, 0)], [(0, 1, 2, 3)], None)
    gm = bpy.data.materials.new("ground")
    gm.use_nodes = True
    gb = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    gb.inputs["Base Color"].default_value, gb.inputs["Roughness"].default_value = (0.36, 0.42, 0.26, 1), 1.0
    gb.inputs["Specular IOR Level"].default_value = 0.0
    gp.data.materials.append(gm)
    made.append(gp)
    for name in ("eye_dark", "eye_white", "eye_shine"):
        m = bpy.data.materials.get(name)
        if m:
            b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
            b.inputs["Roughness"].default_value = 0.25
    for m in bpy.data.materials:
        if m.name.startswith("eye_iris") and m.use_nodes:
            next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Roughness"].default_value = 0.25
    for m in bpy.data.materials:  # the game does not draw back faces, so holes must show here too
        m.use_backface_culling = m.name != "ground"
    shine = bpy.data.materials.get("eye_shine")
    if shine:
        b = next(n for n in shine.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (1, 1, 1, 1), 0.6
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    made.append(cam)
    sc.camera = cam
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 24
    sc.view_settings.view_transform = "Standard"
    sc.render.image_settings.file_format = "PNG"
    return cam, made


def shoot(path, cams, size=(440, 620), cols=4, lens=70):
    """Contact sheet. cams: dicts with yaw, pitch (degrees), at (x, y, z), span (metres seen vertically), before (function)."""
    sc = bpy.context.scene
    cam, made = studio()
    cam.data.lens = lens
    cam.data.sensor_fit = "VERTICAL"
    sc.render.resolution_x, sc.render.resolution_y = size
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tiles = []
    for i, c in enumerate(cams):
        if c.get("before"):
            c["before"]()
            bpy.context.view_layer.update()
        y, p = math.radians(c.get("yaw", 0)), math.radians(c.get("pitch", 0))
        d = Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
        at = Vector(c.get("at", (0, 0, 0.78)))
        dist = c.get("span", 1.75) / (cam.data.sensor_height / lens)
        cam.location = at + d * dist
        cam.rotation_euler = (at - cam.location).to_track_quat("-Z", "Y").to_euler()
        tmp = path[:-4] + f".tmp{i}.png"
        sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(tmp)
        a = np.zeros(size[0] * size[1] * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        tiles.append(a.reshape(size[1], size[0], 4))
        bpy.data.images.remove(img)
        os.remove(tmp)
    while len(tiles) % cols:
        tiles.append(np.ones_like(tiles[0]))
    rows = [np.concatenate(tiles[i:i + cols], axis=1) for i in range(0, len(tiles), cols)]
    full = np.concatenate(rows[::-1], axis=0)
    img = bpy.data.images.new("sheet", full.shape[1], full.shape[0])
    img.pixels.foreach_set(full.ravel())
    img.filepath_raw, img.file_format = path, "PNG"
    img.save()
    bpy.data.images.remove(img)
    for o in made:
        bpy.data.objects.remove(o, do_unlink=True)
    print("SHEET", path)


def pose(arm, rots):
    """rots: {bone: (axis, degrees) or [(axis, degrees), ...]} about model axes, on top of the parent's motion."""
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        q = Quaternion()
        spec = rots.get(pb.name, [])
        for ax, deg in ([spec] if spec and not isinstance(spec, list) else spec):
            q = Quaternion(Vector(ax).normalized(), math.radians(deg)) @ q
        pb.rotation_quaternion = q
    bpy.context.view_layer.update()
