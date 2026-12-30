"""Builds the island: heights, ground masks, paths, river, and where everything stands.

    python3 tools/world/build_island.py            # full build into Assets/Art/World
    python3 tools/world/build_island.py --preview  # also writes map previews to tools/art/previews/World
Run dress_island.py afterwards.

World space is Unity's: x = east, z = north, metres, sea level at y = 0. Arrays are indexed [z, x].
The Unity side (WorldBuilder.Assets, then WorldBuilder.Scene) turns these files into the terrain and the scene.
"""
import json
import math
import os
import sys
import time

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from scipy.spatial import cKDTree

from layout import *  # noqa: F403  (places, paths and rules live there)
from models import model

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "World")
PREV = os.path.join(ROOT, "tools", "art", "previews", "World")
CELL = SIZE / (N - 1)
AX = np.linspace(-HALF, HALF, N)
X, Z = np.meshgrid(AX, AX)


# ------------------------------------------------------------------ maths
def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * np.clip(t, 0, 1)


class Noise:
    def __init__(self, seed):
        r = np.random.default_rng(seed)
        p = r.permutation(256)
        self.p = np.concatenate([p, p, p])
        a = r.random(256) * 2 * math.pi
        self.gx, self.gy = np.cos(a), np.sin(a)

    def __call__(self, x, y):
        xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
        xf, yf = x - xi, y - yi
        xi &= 255
        yi &= 255
        u, v = xf ** 3 * (xf * (xf * 6 - 15) + 10), yf ** 3 * (yf * (yf * 6 - 15) + 10)

        def g(ix, iy, dx, dy):
            h = self.p[self.p[ix] + iy]
            return self.gx[h] * dx + self.gy[h] * dy

        a = g(xi, yi, xf, yf)
        b = g(xi + 1, yi, xf - 1, yf)
        c = g(xi, yi + 1, xf, yf - 1)
        d = g(xi + 1, yi + 1, xf - 1, yf - 1)
        return 1.45 * lerp(lerp(a, b, u), lerp(c, d, u), v)

    def fbm(self, x, y, octaves=5, gain=0.5, lac=2.03):
        s, a, t = 0, 1.0, 0
        for _ in range(octaves):
            s = s + self(x, y) * a
            t += a
            a *= gain
            x, y = x * lac + 17.1, y * lac + 9.7
        return s / t

    def ridged(self, x, y, octaves=5, gain=0.52, lac=2.07):
        s, a, t, w = 0, 1.0, 0, 1.0
        for _ in range(octaves):
            r = (1 - np.abs(self(x, y))) ** 2 * w
            w = np.clip(r * 1.6, 0, 1)
            s = s + r * a
            t += a
            a *= gain
            x, y = x * lac + 31.7, y * lac + 5.3
        return s / t


def sample(field, x, z):
    """Bilinear lookup of a [z, x] field at world positions."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    gx = (np.atleast_1d(x) + HALF) / SIZE * (field.shape[1] - 1)
    gz = (np.atleast_1d(z) + HALF) / SIZE * (field.shape[0] - 1)
    out = ndi.map_coordinates(np.asarray(field, float), [gz, gx], order=1, mode="nearest")
    return out if x.ndim else out[0]


def catmull(pts, step=1.0):
    p = np.asarray(pts, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(1, len(p) - 2):
        a, b, c, d = p[i - 1:i + 3]
        n = max(int(np.linalg.norm(c[:2] - b[:2]) / step), 1)
        t = (np.arange(n) / n)[:, None]
        out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    out.append(p[-2][None])
    return np.vstack(out)


def slope_of(h):
    gz, gx = np.gradient(h, CELL)
    return np.hypot(gx, gz)


# ------------------------------------------------------------------ base shape
def coast_distance(n):
    """Metres to the coast, positive on land."""
    d = np.full(X.shape, -1e3)
    k = 26.0
    for cx, cz, rx, rz in LAND:
        e = (1 - np.hypot((X - cx) / rx, (Z - cz) / rz)) * min(rx, rz)
        t = np.clip(0.5 + 0.5 * (d - e) / k, 0, 1)
        d = lerp(e, d, t) + k * t * (1 - t)
    for cx, cz, rx, rz in BAYS:
        e = (np.hypot((X - cx) / rx, (Z - cz) / rz) - 1) * min(rx, rz)
        t = np.clip(0.5 - 0.5 * (d - e) / 18.0, 0, 1)
        d = lerp(e, d, t) - 18.0 * t * (1 - t)
    calm = 1 - np.exp(-((X - 5) ** 2 + (Z + 236) ** 2) / (2 * 55.0 ** 2)) * 0.8
    return d + (n.fbm(X * 0.0125, Z * 0.0125, 3) * 24 + n.fbm(X * 0.05 + 40, Z * 0.05, 3) * 6) * calm


def cliffness(n):
    c = np.zeros(X.shape)
    for cx, cz, r, w in CLIFFS:
        c = np.maximum(c, w * (1 - smooth(r * 0.6, r, np.hypot(X - cx, Z - cz))))
    return np.clip(c + n.fbm(X * 0.02, Z * 0.02, 2) * 0.25 * (c > 0.05), 0, 1)


def macro_height():
    num, den = np.zeros(X.shape), np.full(X.shape, 1e-9)
    for x, z, h, s in CONTROL:
        w = np.exp(-((X - x) ** 2 + (Z - z) ** 2) / (2 * s * s))
        num += w * h
        den += w
    return num / den


def mountain(n):
    best = np.zeros(X.shape)
    wx = X + n.fbm(X * 0.012, Z * 0.012, 3) * 22
    wz = Z + n.fbm(X * 0.012 + 50, Z * 0.012, 3) * 22
    for (x0, z0, h0), (x1, z1, h1), w in RIDGES:
        dx, dz = x1 - x0, z1 - z0
        t = np.clip(((wx - x0) * dx + (wz - z0) * dz) / (dx * dx + dz * dz), 0, 1)
        d = np.hypot(wx - x0 - dx * t, wz - z0 - dz * t)
        m = lerp(h0, h1, t) * np.exp(-(d / w) ** 1.22)
        best = best + m ** 9
    crag = n.ridged(X * 0.016, Z * 0.016, 5)
    return best ** (1 / 9) * (0.80 + 0.40 * crag)


def ledges():
    """Rocky steps across open ground: high on the left side of a->b, fading toward b."""
    out = np.zeros(X.shape)
    for ax, az, bx, bz, height, reach in LEDGES:
        dx, dz = bx - ax, bz - az
        ln = math.hypot(dx, dz)
        t = ((X - ax) * dx + (Z - az) * dz) / (ln * ln)
        side = ((Z - az) * dx - (X - ax) * dz) / ln + np.sin(t * 9) * 5 + np.sin(t * 23) * 2
        ends = smooth(-0.10, 0.06, t) * (1 - smooth(0.62, 1.05, t))
        out += height / 2 * np.tanh(side / 1.7) * np.exp(-np.abs(side) / reach) * ends
    return out


def erode(h, strength, rng, batches=16, drops=16000, steps=70):
    """Rain droplets that carve gullies and drop scree. Runs on a half-size grid."""
    n = h.shape[0]
    cell = SIZE / (n - 1)
    h = h.copy()
    for _ in range(batches):
        x, z = rng.random(drops) * (n - 3) + 1, rng.random(drops) * (n - 3) + 1
        keep = rng.random(drops) < sample_idx(strength, x, z) + 0.05
        x, z = x[keep], z[keep]
        dx = np.zeros(len(x))
        dz, sed, vel, water = dx.copy(), dx.copy(), dx + 1.0, dx + 1.0
        for _ in range(steps):
            i, j = x.astype(int), z.astype(int)
            u, v = x - i, z - j
            k = j * n + i
            f = h.ravel()
            a, b, c, d = f[k], f[k + 1], f[k + n], f[k + n + 1]
            gx = (b - a) * (1 - v) + (d - c) * v
            gz = (c - a) * (1 - u) + (d - b) * u
            here = a * (1 - u) * (1 - v) + b * u * (1 - v) + c * (1 - u) * v + d * u * v
            dx = dx * 0.08 - gx * 0.92
            dz = dz * 0.08 - gz * 0.92
            ln = np.maximum(np.hypot(dx, dz), 1e-6)
            dx, dz = dx / ln, dz / ln
            nx, nz = np.clip(x + dx, 1, n - 2.01), np.clip(z + dz, 1, n - 2.01)
            new = sample_idx(h, nx, nz)
            drop = new - here
            cap = np.maximum(-drop / cell, 0.02) * vel * water * 2.6
            up = drop > 0
            dep = np.where(up, np.minimum(drop, sed), np.maximum(sed - cap, 0) * 0.22)
            ero = np.where(up | (sed > cap), 0, np.minimum((cap - sed) * 0.24, np.maximum(-drop, 0) * 0.55))
            ero *= sample_idx(strength, x, z)
            ch = dep - ero
            for off, w in ((0, (1 - u) * (1 - v)), (1, u * (1 - v)), (n, (1 - u) * v), (n + 1, u * v)):
                h += np.bincount(k + off, ch * w, n * n).reshape(n, n)
            sed = sed - ch
            vel = np.sqrt(np.maximum(vel * vel - drop * 1.6, 0.05)).clip(0, 5)
            water *= 0.975
            x, z = nx, nz
    return h


def sample_idx(f, x, z):
    n = f.shape[1]
    i, j = np.minimum(x.astype(int), n - 2), np.minimum(z.astype(int), f.shape[0] - 2)
    u, v = x - i, z - j
    k = j * n + i
    r = f.ravel()
    return r[k] * (1 - u) * (1 - v) + r[k + 1] * u * (1 - v) + r[k + n] * (1 - u) * v + r[k + n + 1] * u * v


# ------------------------------------------------------------------ water
def carve_lake(h):
    cx, cz, rx, rz = LAKE
    n = Noise(77)
    e = (np.hypot((X - cx) / rx, (Z - cz) / rz) - 1) * min(rx, rz) + n.fbm(X * 0.022, Z * 0.022, 3) * 24
    (ax, az), (bx, bz), half = LAKE_ARM
    t = np.clip(((X - ax) * (bx - ax) + (Z - az) * (bz - az)) / ((bx - ax) ** 2 + (bz - az) ** 2), 0, 1)
    arm = np.hypot(X - ax - (bx - ax) * t, Z - az - (bz - az) * t) - half
    e = np.minimum(e, np.where(Z > bz, arm, np.maximum(arm, 1.0)))  # its water stops dead at the dam
    bed = LAKE_LEVEL - 6.5 * smooth(0, -26, e) - 0.55 * np.clip(-e, 0, 1.5)
    shore = LAKE_LEVEL + 0.10 * np.clip(e, 0, 50) + 0.5 * smooth(0, 6, e)
    out = lerp(shore, np.maximum(h, LAKE_LEVEL + 1.2), smooth(4, 40, e))
    return np.where(e < 0, bed, np.where(e < 60, lerp(out, h, smooth(40, 60, e)), h)), e


def carve_river(h, d_coast):
    r = catmull(RIVER, 0.6)
    r[:, 2] = np.minimum.accumulate(r[:, 2])  # the curve overshoots a little, water does not
    tree = cKDTree(r[:, :2])
    d, i = tree.query(np.stack([X.ravel(), Z.ravel()], 1), distance_upper_bound=34)
    d = d.reshape(X.shape)
    lvl = np.where(np.isfinite(d), r[np.minimum(i, len(r) - 1), 2].reshape(X.shape), 0)
    lvl = np.where(np.isfinite(d), ndi.gaussian_filter(lvl, 0.6), 0)
    half = np.where(np.isfinite(d), np.interp(np.minimum(i, len(r) - 1), np.arange(len(r)), r[:, 3]).reshape(X.shape), 3) / 2
    d = np.where(np.isfinite(d), d, 99)
    wob = Noise(5).fbm(X * 0.09, Z * 0.09, 2) * 1.1
    e = d - half + wob
    bed = lvl - 1.35 * smooth(0.4, -1.8, e)
    bank = lvl + 0.35 + 0.16 * np.clip(e, 0, 30)
    inland = smooth(-4, 14, d_coast)
    bed = lerp(np.minimum(h, bed), bed, inland)
    high = lerp(h, np.maximum(h, lvl + 0.45), inland)
    bank = lerp(np.maximum(bank, h), bank, inland)
    out = np.where(e < 0.4, bed, lerp(np.minimum(bank + 2.4 * smooth(1, 9, e), high), high, smooth(2, 13, e)))
    return np.where(d < 33, lerp(out, h, smooth(18, 33, d)), h), r, e


# ------------------------------------------------------------------ stamps and paths
def flatten(h, x, z, r0, r1, y=None):
    d = np.hypot(X - x, Z - z)
    if y is None:
        y = float(h[d < r0].mean())
    return lerp(y, h, smooth(r0, r1, d)), y


def route(h, block, pts, g=3, margin=70):
    """Cheapest walk through the waypoints: hates slopes, so it finds switchbacks on its own.
    Only looks at the land around the waypoints, which is five times faster than the whole island."""
    c = CELL * g
    raw, pts = pts, [q[:2] for q in pts]
    at = np.asarray(pts, float)
    last = (N - 1) // g + 1
    i0, j0 = np.maximum(((at.min(0) - margin + HALF) / c).astype(int), 0)
    i1, j1 = np.minimum(((at.max(0) + margin + HALF) / c).astype(int) + 2, last)
    hs = ndi.gaussian_filter(h, 2)[::g, ::g][j0:j1, i0:i1]
    bl = block[::g, ::g][j0:j1, i0:i1]
    nz, nx = hs.shape
    ids = np.arange(nz * nx).reshape(nz, nx)
    rows, cols, w = [], [], []
    for dz, dx in [(0, 1), (1, 0), (1, 1), (1, -1), (1, 2), (2, 1), (2, -1), (1, -2)]:
        a = ids[:nz - dz, max(0, -dx):nx - max(0, dx)]
        b = ids[dz:, max(0, dx):nx + min(0, dx)]
        ln = math.hypot(dx, dz) * c
        s = np.abs(hs.ravel()[a] - hs.ravel()[b]) / ln
        cost = ln * (1 + (s / 0.20) ** 2.6 * 2.2 + 40 * np.maximum(bl.ravel()[a], bl.ravel()[b]))
        rows += [a.ravel(), b.ravel()]
        cols += [b.ravel(), a.ravel()]
        w += [cost.ravel(), cost.ravel()]
    m = coo_matrix((np.concatenate(w), (np.concatenate(rows), np.concatenate(cols))), shape=(nz * nx, nz * nx)).tocsr()

    def node(p):
        return (int(round((p[1] + HALF) / c)) - j0) * nx + int(round((p[0] + HALF) / c)) - i0

    out, fixed = [], []
    for a, b, straight in zip(pts, pts[1:], [len(q) > 2 for q in raw]):
        if straight:  # across a bridge
            xy = np.linspace(a, b, max(int(math.dist(a, b) / c), 2) + 1)
            out.append(xy if not out else xy[1:])
            fixed.append(np.ones(len(out[-1]), bool))
            if len(fixed) > 1:
                fixed[-2][-1] = True
            continue
        _, pred = dijkstra(m, indices=node(a), return_predecessors=True)
        k, leg = node(b), []
        while k >= 0 and k != node(a):
            leg.append(k)
            k = pred[k]
        leg = np.array(leg[::-1])
        xy = np.stack([(leg % nx + i0) * c - HALF, (leg // nx + j0) * c - HALF], 1)
        xy = np.vstack([a, xy[:-1], b]) if len(xy) > 1 else np.array([a, b], float)
        out.append(xy if not out else xy[1:])
        fixed.append(np.zeros(len(out[-1]), bool))
    q = np.vstack(out)
    free = ~np.concatenate(fixed)[1:-1, None]
    for _ in range(14):
        q[1:-1] = np.where(free, q[1:-1] * 0.5 + (q[:-2] + q[2:]) * 0.25, q[1:-1])
    keep = np.arange(len(q)) % 2 == 0
    keep[-1] = True
    keep[1:-1] |= ~free[:, 0]
    return catmull(q[keep] if len(q) > 8 else q, 1.0)[:, :2]


def path_profile(h, p, level=(), max_slope=0.40):
    """Height along a road: smooth, never steeper than max_slope, and exactly right at both ends and on level places (x, z, radius, y)."""
    y0 = sample(h, p[:, 0], p[:, 1])
    pin = np.full(len(p), np.nan)
    pin[0], pin[-1] = y0[0], y0[-1]
    for x, z, r, top in level:
        pin[np.hypot(p[:, 0] - x, p[:, 1] - z) < r * 0.8] = top
    held = ~np.isnan(pin)
    y = np.where(held, pin, ndi.gaussian_filter1d(y0, 7, mode="nearest")).tolist()
    step = (np.hypot(*np.diff(p, axis=0).T) * max_slope).tolist()
    n = len(y)
    for _ in range(60):  # spreads a climb along the way until every part of it can be walked
        for i in range(1, n):
            if not held[i]:
                y[i] = min(max(y[i], y[i - 1] - step[i - 1]), y[i - 1] + step[i - 1])
        for i in range(n - 2, -1, -1):
            if not held[i]:
                y[i] = min(max(y[i], y[i + 1] - step[i]), y[i + 1] + step[i])
    return np.where(held, pin, ndi.gaussian_filter1d(np.array(y), 2, mode="nearest"))


def stamp_path(h, p, y, width):
    tree = cKDTree(p)
    d, i = tree.query(np.stack([X.ravel(), Z.ravel()], 1), distance_upper_bound=16)
    ok = np.isfinite(d)
    flat = h.ravel().copy()
    t = y[i[ok]]
    gap = np.abs(flat[ok] - t)
    w = 1 - smooth(width * 0.5, width * 0.5 + 1.6 + gap * 0.95, d[ok])
    flat[ok] = lerp(flat[ok], t, w)
    dist = np.full(X.size, 99.0)
    dist[ok] = d[ok]
    return flat.reshape(X.shape), dist.reshape(X.shape)


# ------------------------------------------------------------------ scatter
def bed(h, paths, free):
    """The last hand on every way. The stamps know one height per metre, which makes stairs where it is steep, and right beside them the land
    may be steeper than anyone can walk. Here every way gets an even bed and shoulders on which one can cut a corner.
    free: 1 where the ground may change, 0 where water or a bridge needs it as it is."""
    gap, level = np.full(h.shape, 99.0), h.copy()
    for _, width, p, _ in paths:
        s = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
        at = np.arange(0, s[-1], 0.25)
        q = np.stack([np.interp(at, s, p[:, 0]), np.interp(at, s, p[:, 1])], 1)
        here, sure = sample(h, q[:, 0], q[:, 1]), sample(free, q[:, 0], q[:, 1]) + 1e-3
        even = ndi.gaussian_filter1d(here * sure, 6.4, mode="nearest") / ndi.gaussian_filter1d(sure, 6.4, mode="nearest")
        even = lerp(here, even, smooth(0, 3, np.minimum(at, at[-1] - at)))
        near = np.flatnonzero((X.ravel() > q[:, 0].min() - 12) & (X.ravel() < q[:, 0].max() + 12) & (Z.ravel() > q[:, 1].min() - 12) & (Z.ravel() < q[:, 1].max() + 12))
        tree, cells = cKDTree(q), np.stack([X.ravel()[near], Z.ravel()[near]], 1)
        ok = np.isfinite(tree.query(cells, distance_upper_bound=11)[0])
        d, i = tree.query(cells[ok], k=min(64, len(q)))
        near = near[ok]
        # where the way turns back on itself, two parts of it at different heights are equally near: they share the ground between them
        w = np.exp((d[:, :1] ** 2 - d ** 2) / (2 * 1.4 ** 2))
        mean = (w * even[i]).sum(1) / w.sum(1)
        side = d[:, 0] - width * 0.5
        closer = side < gap.ravel()[near]
        gap.ravel()[near[closer]] = side[closer]
        level.ravel()[near[closer]] = mean[closer]
    beside = np.maximum(gap, 0)
    most = 0.05 + 0.60 * beside + 2.4 * np.maximum(beside - 2.6, 0)
    new = np.clip(lerp(level, h, smooth(-0.2, 1.0, gap)), level - most, level + most)
    new = np.where(gap < 9, new, h)
    new = lerp(ndi.gaussian_filter(new, 0.75), new, smooth(1.2, 3.2, gap))
    return lerp(h, new, free)


def shoreline(h, e, free):
    """The lake was cut out of the land cell by cell, and a step from one cell to the next leaves a saw blade where water meets grass. Here the
    ground rises out of the water on an even slope, so the edge of the water runs smoothly between the cells, with little bays.
    e: metres from the lake. free: 0 where a wall or a building stands at the water."""
    e = e - 0.5 + Noise(31).fbm(X * 0.21, Z * 0.21, 2) * 0.55
    beach = LAKE_LEVEL + np.where(e > 0, 0.21, 0.36) * e
    new = lerp(h, beach, (1 - smooth(1.0, 3.6, np.abs(e))) * free)
    return np.clip(new, h - 0.45, h + 0.45)


def soften(h, free, times=3, most=1.0):
    """There is one height every 0.75 m. A sharp edge that runs askew over that grid becomes a staircase, so it is rubbed down until it is round."""
    line, was = [(0, 1), (1, 0), (1, 1), (1, -1)], h
    for _ in range(times):
        fold = np.max([np.abs(np.roll(h, (a, b), (0, 1)) + np.roll(h, (-a, -b), (0, 1)) - 2 * h) for a, b in line], axis=0)
        w = ndi.gaussian_filter(ndi.maximum_filter(smooth(0.45, 0.95, fold), 3), 1.0) * free
        h = lerp(h, ndi.gaussian_filter(h, 1.15), np.clip(w * 1.3, 0, 1))
    return np.clip(h, was - most, was + most)


# x, z, radius: a gully below the summit that people slide down, between stones they would get stuck there; the smooth wall beside the waterfall;
# and a split stone beside the birch below the windmill, which stood on its tip on the way everybody takes first
SLIDES = [(26.0, 188.7, 5.0), (151.6, -67.0, 2.0), (-53.6, -198.7, 0.6)]


def settle(items, h, pdist):
    """Stones lie in the ground, not on it. Each leans with the slope and sinks until its outline meets the ground on every side and nobody can
    look at its underside. A crag on a wall slides down until its foot is in the rock, and becomes a ledge. What would vanish that way, or hang
    all the same, goes. Nothing leaves its place on the map and nothing changes its size."""
    gz, gx = np.gradient(ndi.gaussian_filter(h, 1.2), CELL)
    low_h = (h + ndi.minimum_filter(h, 3)) / 2  # on a knife edge the drawn ground is a little off, feet of crags need the margin
    out, sunk, gone, left = [], [], 0, []
    for it in items:
        n, x, y, z, yaw, sc, tilt = it
        if not n.startswith(("rock_", "boulder_", "cliff_")):
            out.append(it)
            continue
        if any(math.hypot(x - a, z - b) < r for a, b, r in SLIDES):
            gone += 1
            continue
        m, crag = model(n), n.startswith("cliff_")
        dx, dz = float(sample(gx, x, z)), float(sample(gz, x, z))
        steep = math.hypot(dx, dz)
        long = math.sqrt(1 + steep * steep)  # straight up is so much longer than the way out of the ground
        if not crag and steep > (1.1 if float(sample(pdist, x, z)) < 16 else 1.5):  # nothing loose lies on a wall, least of all where people come past
            gone += 1
            continue
        fair = (0.7 if crag else 0.12 if n.startswith("boulder_") else 0.05) * sc * sc
        step = (0.12 if crag else 0.05) * sc * long

        def whole(p, size, drop):
            """How much of what shows is one piece, looking at the slope from in front."""
            px, py, pz = p
            seen = (y + py - drop - sample(h, x + px, z + pz)) / long > 0.12 * sc + 0.05
            if not seen.any():
                return 0.0
            ax, az = (dx / steep, dz / steep) if steep > 0.01 else (0.0, 1.0)
            u, v = px * -az + pz * ax, (px * ax + pz * az) / long + py * steep / long
            u, v = ((q - q.min()) / (0.40 * sc) for q in (u, v))
            grid = np.zeros((int(v.max()) + 1, int(u.max()) + 1))
            np.add.at(grid, (v[seen].astype(int), u[seen].astype(int)), size[seen])
            blob, n = ndi.label(grid > 0)
            parts = ndi.sum(grid, blob, range(1, n + 1))
            return float(parts.max() / parts.sum())

        def lay(yaw, tilt):
            a, b = math.radians(tilt), math.radians(yaw)

            def turned(p):
                py, pz = p[..., 1] * math.cos(a) - p[..., 2] * math.sin(a), p[..., 1] * math.sin(a) + p[..., 2] * math.cos(a)
                return p[..., 0] * math.cos(b) + pz * math.sin(b), py, -p[..., 0] * math.sin(b) + pz * math.cos(b)

            wx, py, wz = turned(m.points * sc)
            gap, tall = y + py - sample(h, x + wx, z + wz), float(py.max() - py.min())
            feet = y + py - sample(low_h, x + wx, z + wz) if crag else gap
            side, r = np.floor((np.arctan2(wz, wx) / math.pi + 1) * 6 - 1e-6).astype(int), np.hypot(wx, wz)
            hang = []
            for k in range(12):
                rim = side == k
                if rim.any():
                    rim &= r > 0.6 * r[rim].max()
                    low = np.flatnonzero(rim)[int(py[rim].argmin())]
                    if py[low] < py.min() + 0.4 * tall:  # else only a bulge higher up
                        hang.append(float(feet[low]))
            need = max(hang)
            drop = max(need + (0.15 if crag else 0.07) * sc, 0.0)
            # the faces that look down, all but what overhangs high up on the stone even where the ground is flat
            mid, face, size_all = m.faces
            tips = turned(face)[1]
            low = tips < -0.10
            own = ((face[:, 1] < -0.25) & (mid[:, 1] > lerp(m.lo[1], m.hi[1], 0.42)))[low]
            size, tips, (ux, uy, uz) = size_all[low] * sc * sc, tips[low], turned(mid[low] * sc)
            over = y + uy - sample(h, x + ux, z + uz)
            every, size = size, np.where(own, 0.0, size)

            def under(d):
                return float(size[(tips < -0.25) & (over - d > (0.06 + 0.03 * sc) * long)].sum())

            def shown(d):
                return float((gap - d > 0.13 * tall * long).mean())

            while under(drop) > fair and shown(drop + step) > 0.12:
                drop += step
            # a crag of which little is left falls apart into single blocks, and on smooth snow the eye sees that at once
            bits = crag and ((gap - drop > 0.25 * sc).mean() < (0.40 if y > 95 else 0.28) or whole(turned(mid * sc), size_all, drop) < 0.62)
            good = not (bits or shown(drop) < 0.08 or under(drop) > 2.5 * fair)
            # where enough stays in sight it goes in up to its widest part, as stones do that have lain there for ever
            taper = lambda d: float(size[over - d > (0.03 + 0.01 * sc) * long].sum())
            while not crag and good and taper(drop) > 0.3 * fair and shown(drop + step) > 0.34:
                drop += step
            # upright splinters would stand out of a slope like a finger, there only their heads look out
            while not crag and good and steep > 0.6 and float(gap.max()) - drop > 0.6 * sc * long and shown(drop + step) > (0.09 if n == "rock_f" else 0.2):
                drop += step
            return good, drop, under(drop), float(every[(tips < -0.25) & (over - drop > 0.10 * long)].sum()) + taper(drop), yaw, tilt

        if steep > 0.2 and not crag:
            share, most = (0.35, 14.0) if n in ("rock_c", "rock_f", "boulder_c") else (0.80, 34.0) if n == "rock_b" else (0.60, 28.0)  # tall ones lean less
            lean = min(math.degrees(math.atan(steep)) * share, most)
            fall = math.degrees(math.atan2(-dx, -dz))
            ways = [lay(fall, lean), lay(fall + 180, -lean)]
            if n == "boulder_c":  # leans over by itself: let it lean uphill
                ways += [lay(fall + q, 0.0) for q in range(0, 360, 30)]
            best = min(ways if yaw < 180 else ways[::-1], key=lambda w: (not w[0], round(w[3] / fair, 1)))
        else:
            best = lay(yaw, tilt)
        good, drop, bare, _, yaw, tilt = best
        if not good:
            gone += 1
            continue
        sunk.append(drop)
        left.append(bare)
        out.append((n, x, y - drop, z, yaw % 360, sc, round(tilt, 1)))
    sunk = np.array(sunk)
    return out, f"stones sunk by {np.median(sunk):.2f} m, one in twenty by more than {np.quantile(sunk, 0.95):.1f} m, {gone} that would vanish or hang are gone, at most {max(left):.1f} m2 of one underside shows"


def scatter_points(density, spacing, rng, tries=60000, taken=None, own=1.0):
    """Random points whose spacing grows where density falls. density is a 0..1 field."""
    pts = np.stack([rng.random(tries) * SIZE - HALF, rng.random(tries) * SIZE - HALF], 1)
    den = sample(density, pts[:, 0], pts[:, 1])
    ok = rng.random(tries) < den
    pts, den = pts[ok], den[ok]
    cell = max(spacing * 0.9, 4.2)
    grid, out = {}, []
    if taken is not None:
        for x, z, r in taken:
            grid.setdefault((int(x // cell), int(z // cell)), []).append((x, z, -(r + own)))
    for (x, z), q in zip(pts, den):
        r = spacing * (1.75 - 0.75 * q)
        cx, cz = int(x // cell), int(z // cell)
        bad = False
        for a in range(cx - 2, cx + 3):
            for b in range(cz - 2, cz + 3):
                for ox, oz, orad in grid.get((a, b), ()):
                    if (ox - x) ** 2 + (oz - z) ** 2 < (max(r, orad) if orad > 0 else -orad) ** 2:
                        bad = True
                        break
                if bad:
                    break
            if bad:
                break
        if not bad:
            grid.setdefault((cx, cz), []).append((x, z, r))
            out.append((x, z, q))
    return out


def along(points, x, z):
    """Distance from every x, z to a line through points."""
    best = np.full(np.shape(x), 1e9)
    for (ax, az), (bx, bz) in zip(points, points[1:]):
        dx, dz = bx - ax, bz - az
        t = np.clip(((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz), 0, 1)
        best = np.minimum(best, np.hypot(x - ax - t * dx, z - az - t * dz))
    return best


def root(items, h):
    """A trunk stands in the ground all round: on a slope it goes down until nothing of its lowest ring shows. A bush may show a little of it."""
    rings, sunk, low, out = {}, [], 0, []
    for n, x, y, z, yaw, sc, *rest in items:
        if n.startswith(("tree_", "bush_")):
            if n not in rings:
                v = model(n).corners.reshape(-1, 3)
                v = v[np.hypot(v[:, 0], v[:, 2]) < 1.6]
                rings[n] = v[v[:, 1] < v[:, 1].min() + 0.16]
            p, a = rings[n] * sc, math.radians(yaw)
            gap = float((p[:, 1] + y - sample(h, x + p[:, 0] * math.cos(a) + p[:, 2] * math.sin(a), z - p[:, 0] * math.sin(a) + p[:, 2] * math.cos(a))).max())
            if n.startswith("bush_"):
                low += gap > 0.10
                y -= min(max(gap - 0.10, 0), 0.4)
            elif gap > -0.05:
                sunk.append(gap + 0.05)
                y -= sunk[-1]
        out.append((n, x, y, z, yaw, sc, *rest))
    return out, f"{len(sunk)} trunks on steep ground set deeper, by at most {max(sunk, default=0):.2f} m, and {low} bushes"


def lay(items, h):
    """A fallen trunk lies along a slope, not out over it. What was gathered around one turns with it."""
    logs, items = [], [list(it) for it in items]
    for it in [it for it in items if it[0] in ("fallen_log", "driftwood_a", "driftwood_b")]:
        x, z, yaw = it[1], it[3], math.radians(it[4])
        gx, gz = (float(sample(h, x + 1.5, z) - sample(h, x - 1.5, z)) / 3, float(sample(h, x, z + 1.5) - sample(h, x, z - 1.5)) / 3)
        off = (yaw - math.atan2(gx, gz) + math.pi / 2) % math.pi - math.pi / 2  # its long axis against the line of equal height
        most = math.asin(min(0.05 / max(math.hypot(gx, gz), 0.05), 1))
        if abs(off) > most:
            logs.append((x, z, math.copysign(most, off) - off, it[5]))
            it[4] = (it[4] + math.degrees(logs[-1][2])) % 360
        c, q, half = math.cos(math.radians(it[4])), -math.sin(math.radians(it[4])), (1.9 if it[0] == "fallen_log" else 0.8) * it[5]
        it[2] -= min(max(it[2] - min(float(sample(h, x + k * half * c, z + k * half * q)) for k in (-1, 1)) - 0.05, 0), 0.16)
    for x, z, turn, sc in logs:
        for it in items:
            if it[0].startswith(("mushroom", "fern")) and math.hypot(it[1] - x, it[3] - z) < 2.6 * sc:
                u, v = it[1] - x, it[3] - z
                a, b = x + u * math.cos(turn) + v * math.sin(turn), z - u * math.sin(turn) + v * math.cos(turn)
                it[1], it[2], it[3] = a, it[2] + float(sample(h, a, b)) - float(sample(h, it[1], it[3])), b
    return [tuple(it) for it in items], f"{len(logs)} fallen trunks turned along the slope"


def compose(items, h, free, deep, slope, pdist, gaps):
    """The scatter above spreads things evenly, nature stands in groups. Bushes and stones of the open land move to the foot of a tree or a boulder, most small trees
    move up to a neighbour so that big oaks stand alone, clearings and views open up, and old trunks lie near the ways through the woods.
    It has its own random numbers: the land and everything it does not touch stay as they were."""
    rng = np.random.default_rng(518)
    glade = [(x, z, r) for x, z, r in GLADES]

    def cleared(it):
        n, x, z = it[0], it[1], it[3]
        room = 0.6 if n.startswith("tree_") else -0.8 if n.startswith(("bush", "rock", "boulder", "stump", "fallen")) else -2.2 if n.startswith(("fern", "mushroom")) else None
        return room is not None and any(math.hypot(x - a, z - b) < r + room for a, b, r in glade)

    def in_the_way(it):
        if not it[0].startswith("tree_") or it[0].startswith("tree_cherry"):
            return False
        for x, z, tx, tz, half, far in VISTAS:
            dx, dz = it[1] - x, it[3] - z
            a = (math.atan2(dx, dz) - math.atan2(tx - x, tz - z) + math.pi) % (2 * math.pi) - math.pi
            if abs(a) < math.radians(half) and 1 < math.hypot(dx, dz) < far:
                return True
        return False

    def thinned(it):  # the woods get lighter in patches, so that the rest feels dense
        return it[0].startswith("tree_") and not it[0].startswith(("tree_cherry", "tree_palm", "tree_apple")) and rng.random() < 0.85 * float(sample(gaps, it[1], it[3]))

    before = len(items)
    items = [it for it in items if not cleared(it) and not in_the_way(it) and not thinned(it)]
    cut = before - len(items)
    at = np.array([[it[1], it[3]] for it in items])
    names = np.array([it[0] for it in items])
    size = np.array([it[5] for it in items])
    tree, boulder = np.char.startswith(names, "tree_"), np.char.startswith(names, "boulder")
    small = np.char.startswith(names, "bush") | np.char.startswith(names, "rock_")
    wide = np.where(tree, 1.5, np.where(boulder, 2.1, np.where(np.char.startswith(names, "bush"), 1.0, np.where(np.char.startswith(names, "rock_"), 0.7, 0.2)))) * size
    wild = sample(deep, at[:, 0], at[:, 1])
    level = sample(h, at[:, 0], at[:, 1])
    meadow = (wild < 0.25) & (level > 3.5) & (level < 62) & (sample(slope, at[:, 0], at[:, 1]) < 0.7)

    def fits(i, x, z, room=0.8):
        if not (abs(x) < HALF - 9 and abs(z) < HALF - 9) or sample(free, x, z) < 0.6 or sample(slope, x, z) > 0.6 or any(math.hypot(x - a, z - b) < r + wide[i] for a, b, r in BARE):
            return False
        d = np.hypot(at[:, 0] - x, at[:, 1] - z)
        d[i] = 99
        return bool((d > (wide + wide[i]) * room).all())

    def move(i, x, z):
        n, _, y, _, yaw, sc, tilt = items[i]
        items[i] = (n, x, float(sample(h, x, z)) + (y - float(sample(h, *at[i]))), z, yaw, sc, tilt)
        at[i] = x, z

    moved = [0, 0]
    trees = np.flatnonzero(tree & (wild < 0.25) & (level > 3.5) & ~np.char.startswith(names, "tree_palm") & ~np.char.startswith(names, "tree_cherry"))
    still = set(trees[names[trees] == "tree_oak_big"].tolist())
    for i in rng.permutation(trees):
        d = np.hypot(at[trees, 0] - at[i, 0], at[trees, 1] - at[i, 1])
        d[trees == i] = 99
        if i in still or d.min() < 9 or d.min() > 38 or rng.random() < 0.2:
            continue
        j = trees[int(d.argmin())]
        for k in range(24):
            a, r = rng.uniform(0, 2 * math.pi), rng.uniform(4.2, 6.5) + k * 0.12 + (3.0 if names[j] == "tree_oak_big" else 0)
            x, z = at[j, 0] + math.cos(a) * r, at[j, 1] + math.sin(a) * r
            if fits(i, x, z, 1.3) and sample(pdist, x, z) > 2.6 and all(math.hypot(x - a, z - b) > q for a, b, q in KEEP_OPEN):
                move(i, x, z)
                still.update((int(i), int(j)))
                moved[0] += 1
                break
    anchors = np.flatnonzero((tree | (boulder & (size > 0.8))) & (wild < 0.35))
    side = rng.uniform(0, 2 * math.pi, len(items))  # every group has its own favourite side
    for i in np.flatnonzero(small & meadow):
        d = np.hypot(at[anchors, 0] - at[i, 0], at[anchors, 1] - at[i, 1])
        k = int(d.argmin())
        if d[k] < 3.5 or d[k] > 30 or rng.random() < 0.2:
            continue
        j = anchors[k]
        for t in range(20):
            a, r = side[j] + rng.normal(0, 0.75 + t * 0.06), (wide[j] + wide[i]) * 0.85 + rng.exponential(1.5) + t * 0.12
            x, z = at[j, 0] + math.cos(a) * r, at[j, 1] + math.sin(a) * r
            if fits(i, x, z) and all(math.hypot(x - a, z - b) > q * 0.45 for a, b, q in KEEP_OPEN):
                move(i, x, z)
                moved[1] += 1
                break

    # old trunks and stumps, with the mushrooms and ferns of the neighbourhood around them
    logs = []
    for x, z, r in glade:
        a = rng.uniform(0, 2 * math.pi)
        for n, turn in (("fallen_log", 0.0), ("stump", 0.6)):
            logs.append((n, x + math.cos(a + turn) * r * 0.93, z + math.sin(a + turn) * r * 0.93))
    near_way = deep * (pdist > 3.4) * (pdist < 11) * free * (slope < 0.33)
    for x, z, q in scatter_points(near_way * 0.7, 26, rng, 26000):
        if any(math.hypot(x - a, z - b) < r + 4 for a, b, r in glade) or math.hypot(x + 215, z - 40) < 20:
            continue
        logs.append(("fallen_log" if rng.random() < 0.62 else "stump", x, z))
    low = np.char.startswith(names, "mushroom") | np.char.startswith(names, "fern")
    solid = tree | boulder
    used, added = set(), 0
    for n, x, z in logs:
        reach = 2.6 if n == "fallen_log" else 1.5
        d = np.hypot(at[:, 0] - x, at[:, 1] - z)
        if (solid & (d < reach)).any() or sample(free, x, z) < 0.6 or sample(slope, x, z) > 0.4 or sample(pdist, x, z) < 2.0 or any(math.hypot(x - a, z - b) < r + 1 for a, b, r in BARE):
            continue
        sc, yaw = rng.uniform(0.85, 1.25), rng.uniform(0, 360)
        items.append((n, float(x), float(sample(h, x, z)) - 0.07 * sc, float(z), yaw, sc, 1.0))
        added += 1
        for i in np.flatnonzero(low & (d < 13))[:9]:
            if i in used or rng.random() < 0.35:
                continue
            a = math.radians(yaw) + rng.uniform(0, 2 * math.pi)
            u, v = math.cos(a) * (reach * 0.8 * sc), math.sin(a) * (0.95 * sc)  # the trunk lies along its own x axis
            c, q = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
            nx, nz = x + u * c + v * q, z - u * q + v * c
            if sample(free, nx, nz) > 0.6:
                move(i, nx, nz)
                used.add(i)
    return items, f"{cut} things made room for clearings and views, {moved[0]} trees and {moved[1]} bushes and stones moved into groups, {added} trunks and stumps, {len(used)} mushrooms and ferns gathered around them"


# ------------------------------------------------------------------ build
def build():
    t0 = time.time()

    def log(m):
        print(f"[{time.time() - t0:5.1f}s] {m}", flush=True)

    rng = np.random.default_rng(20261227)
    n = Noise(11)
    d = coast_distance(n)
    cl = cliffness(n)
    E = macro_height()
    M = mountain(n)
    roll = n.fbm(X * 0.010, Z * 0.010, 4) * 5.5 + n.fbm(X * 0.035, Z * 0.035, 3) * 1.3
    E = E + M + roll * np.clip(E / 14, 0.15, 1) + ledges()
    L = lerp(88.0, 13.0, cl)
    land = smooth(-3, L, d) ** lerp(1.25, 0.9, cl)
    sea = np.where(d < 0, -(1 - np.exp(np.minimum(d, 0) / lerp(46, 20, cl))) * lerp(17, 24, cl), 0)
    beach = sea + np.clip(d, 0, 40) * 0.075 * (1 - cl)
    h = lerp(beach, np.maximum(E, beach), land)
    log("base shape")

    half = h[::2, ::2]
    st = np.clip(M[::2, ::2] / 26, 0, 1) * 0.95 + cl[::2, ::2] * 0.35 * (half > 2) + 0.10 * (half > 9)
    er = erode(half, np.clip(st, 0, 1), rng)
    er = ndi.gaussian_filter(er, 0.55)
    delta = ndi.zoom(er - half, (N) / er.shape[0], order=1)[:N, :N]
    h = h + delta
    h += n.fbm(X * 0.11, Z * 0.11, 3) * 0.55 * np.clip(M / 20 + cl * (h > 1), 0, 1)
    log("erosion")

    h, lake_e = carve_lake(h)
    h, river, river_e = carve_river(h, d)
    log("lake and river")

    places = {}
    for name, (x, z, r0, r1, y) in PLACES.items():
        if r0 > 0:
            h, y = flatten(h, x, z, r0, r1, y)
        else:
            y = float(sample(h, x, z)) if y is None else y
        places[name] = (x, y, z)

    pads = []
    for x, z, r0, r1, y in PADS:
        h, y = flatten(h, x, z, r0, r1, y)
        pads.append((x, z, r0, y))
    block = ((h < 0.6) | (lake_e < 2) | (river_e < 1.5)).astype(float)
    pdist = np.full(X.shape, 99.0)
    pwidth = np.zeros(X.shape)
    paths = []
    level = [(x, z, r0, places[k][1]) for k, (x, z, r0, r1, _) in PLACES.items() if r0 > 0] + [(x, z, r0, y) for x, z, r0, y in pads if y > 0]
    for name, width, pts in PATHS:
        p = route(h, block * (0 if name in FORDS else 1), pts)
        y = path_profile(h, p, level)
        h, dist = stamp_path(h, p, y, width)
        closer = dist - width / 2 < pdist
        pwidth = np.where(closer, width, pwidth)
        pdist = np.minimum(pdist, dist - width / 2)
        paths.append((name, width, p, y))
    log("paths")
    h, _, _ = carve_river(h, d)
    for name, (x, z, r0, r1, y) in PLACES.items():
        if r0 > 0:
            again, _ = flatten(h, x, z, r0, r0 + 4, places[name][1])
            h = lerp(h, again, smooth(-0.5, 2.5, pdist) + (np.hypot(X - x, Z - z) < r0 * 0.8))
    for x, z, r0, y in pads:
        h = lerp(h, flatten(h, x, z, r0, r0 + 3, y)[0], smooth(-0.5, 2.5, pdist))
    h = h.clip(-31, 175)
    h = np.where(lake_e < 0.5, np.minimum(h, LAKE_LEVEL - 0.05 - 6.5 * smooth(0, -26, lake_e)), h)

    s = slope_of(ndi.gaussian_filter(h, 0.8))
    wob = n.fbm(X * 0.06, Z * 0.06, 4)
    fine = n.fbm(X * 0.22, Z * 0.22, 3)
    # --- ground masks
    vil = 1 - smooth(34, 58, np.hypot(X - VILLAGE[0], (Z - VILLAGE[1]) * 1.05))
    road = 1 - smooth(-0.5, 0.9, pdist + fine * 1.1)
    plaza = 1 - smooth(14.5, 16.5, np.hypot(X - VILLAGE[0], Z - VILLAGE[1]) + fine * 1.2)
    cobble = np.clip(road * vil * 1.2 + plaza, 0, 1)
    dirt = np.clip(road * (1 - cobble), 0, 1)
    for x, z, r in DIRT_SPOTS:
        dirt = np.maximum(dirt, (1 - smooth(r * 0.6, r, np.hypot(X - x, Z - z) + wob * 2.4)) * (1 - cobble))
    beachy = (1 - smooth(1.5, 3.1, h + wob * 1.1)) * (1 - smooth(0.45, 0.8, s))
    sand = np.clip(beachy * (1 - 0.85 * cl) * (d < 90), 0, 1) * (lake_e > 30)
    wetline = np.maximum(1 - smooth(0.6, 3.2, river_e + fine), (1 - smooth(-3, 2.6, lake_e + wob * 1.5)))
    pebble = np.clip(np.maximum(wetline * (river_e < 5) + wetline * (lake_e < 6), beachy * cl * 1.2), 0, 1)
    forest = np.zeros(X.shape)
    for x, z, r, w in FOREST:
        forest = np.maximum(forest, w * (1 - smooth(r * 0.62, r, np.hypot(X - x, Z - z) + wob * 16)))
    pine = smooth(26, 40, h) * (1 - smooth(82, 104, h + wob * 10)) * (M > 5) * (1 - smooth(0.75, 1.15, s))
    dry = np.zeros(X.shape)
    for x, z, r, w in DRY:
        dry = np.maximum(dry, w * (1 - smooth(r * 0.4, r, np.hypot(X - x, Z - z) + wob * 14)))
    dry = np.clip(dry + smooth(40, 78, h) * 0.65 + wob * 0.22, 0, 1)
    # Snow: patches first, then a cover, and feet wear it thin on the way. It slides off walls and off the ribs between the gullies,
    # the more so the lower they are: from afar a white cap that runs out downwards in the gullies.
    snow = smooth(0.42, 0.80, smooth(72, 104, h) * 1.5 + wob * 0.75 + fine * 0.35 - 0.30 * road * (1 - smooth(94, 110, h)))
    near = lambda a, metres: ndi.gaussian_filter(a, metres / CELL)
    gully = near(h, 4) - h
    gully = gully - near(gully, 11)
    gully = np.clip(gully / (0.4 + 1.2 * np.sqrt(near(gully * gully, 14))), -1, 1)
    top = smooth(92, 132, h)
    steep = 1 - 1 / np.sqrt(1 + s * s) - 0.28 * gully * (0.35 + 0.65 * top) + 0.10 * wob + 0.05 * fine
    snow = snow * (1 - smooth(0.23, 0.43, steep - 0.55 * top))
    snow = snow * smooth(60, 72, h)  # the noise alone would leave patches in the lowlands, even in the river bed
    moss = np.clip(forest * 0.9 + smooth(6, 0, lake_e) * 0.4 + (1 - smooth(2, 10, river_e)) * 0.6 + wob * 0.3, 0, 1)
    rock = smooth(0.78, 1.12, s + fine * 0.10)

    # --- grass: density, height, kind, flowers
    keep = (1 - np.clip(road * 1.15 + plaza, 0, 1)) * (1 - rock) * (1 - np.clip(sand * 1.5, 0, 1)) * (1 - pebble * 0.95) * (1 - smooth(0.25, 0.6, snow)) * (h > 0.9) * (lake_e > 0.2) * (river_e > 0.4)
    for x, z, r in BARE:
        keep = keep * smooth(r * 0.8, r + 0.6, np.hypot(X - x, Z - z))
    density = keep * lerp(1, 0.62, forest) * lerp(1, 0.75, vil) * lerp(1, 0.6, smooth(60, 90, h))
    tall = np.clip(0.52 + wob * 0.38 + 0.16 * dry - 0.22 * vil - 0.12 * forest - 0.25 * smooth(55, 90, h) + 0.18 * (1 - smooth(0, 6, pdist)) * -1, 0.12, 1)
    kind = np.zeros(X.shape, np.uint8)
    for k, x, z, rx, rz, a in FIELDS:
        ca, sa = math.cos(a), math.sin(a)
        u, v = (X - x) * ca + (Z - z) * sa, -(X - x) * sa + (Z - z) * ca
        inside = (np.abs(u) < rx) & (np.abs(v) < rz) & (keep > 0.4)
        rows = (np.mod(v, 1.9) < 1.05) if k == 3 else np.ones(X.shape, bool)
        kind[inside & rows] = k
        density = np.where(inside, np.where(rows, 1.0, 0.12) * (keep > 0.4), density)
        tall = np.where(inside & rows, 0.72, tall)
    reed = (lake_e > -2.2) & (lake_e < 1.4) & (n.fbm(X * 0.05 + 9, Z * 0.05, 2) > 0.10) & (pdist > 5) & (np.hypot(X - 147, Z + 26) > 14)
    kind[reed] = 4
    density = np.where(reed, 0.75, density)
    tall = np.where(reed, 0.9, tall)
    patch = smooth(0.02, 0.42, n.fbm(X * 0.028 + 70, Z * 0.028, 3))
    flowers = keep * patch * (kind == 0) * lerp(1, 0.35, forest) * (1 - smooth(70, 92, h))
    for x, z, r, w in FLOWER_SPOTS:
        flowers = np.maximum(flowers, keep * w * (1 - smooth(r * 0.5, r, np.hypot(X - x, Z - z) + wob * 7)) * (kind == 0))
    for half_width, w, pts in DRIFTS:
        flowers = np.maximum(flowers, keep * w * (1 - smooth(half_width * 0.55, half_width, along(pts, X, Z) + wob * 1.6)) * (kind == 0))
    light = np.zeros(X.shape)
    for x, z, r in GLADES:
        light = np.maximum(light, 1 - smooth(r * 0.55, r + 1.5, np.hypot(X - x, Z - z) + wob * 2.2))
    gaps = smooth(0.16, 0.34, n.fbm(X * 0.024 + 31, Z * 0.024 + 17, 3)) * np.maximum(forest, pine) * (np.hypot(X + 215, Z - 40) > 26)
    light = np.maximum(light, gaps * 0.7)
    flowers = np.maximum(flowers, keep * light * 0.7 * (kind == 0) * (1 - smooth(70, 92, h)))
    log("masks")

    # --- things
    items, taken = [], [(x, z, r) for x, z, r in BARE]
    open_ground = (pdist > 1.6) & (h > 1.6) & (lake_e > 2.5) & (river_e > 2.0) & (cobble < 0.15)

    def put(density_field, spacing, choose, scale, sink=0.0, tilt=0.0, tries=60000, block_r=None, maxslope=0.75, area=None):
        ok = (open_ground if area is None else area) & (s < maxslope)
        got = scatter_points(np.clip(density_field, 0, 1) * ok, spacing, rng, tries, taken if block_r is not None else None, (block_r or 0) * 0.6)
        for x, z, q in got:
            name = choose(rng, x, z, q)
            if name is None:
                continue
            sc = rng.uniform(*scale)
            items.append((name, x, float(sample(h, x, z)) - sink * sc, z, rng.uniform(0, 360), sc, tilt))
            if block_r:
                taken.append((x, z, block_r * sc))
        return len(got)

    def pick(table):
        names, w = zip(*table)
        w = np.array(w, float) / sum(w)
        return lambda r, x, z, q: names[r.choice(len(names), p=w)]

    cherry = 1 - smooth(34, 62, np.hypot(X - CHERRY[0], Z - CHERRY[1]) + wob * 10)
    grove = smooth(0.30, 0.52, n.fbm(X * 0.017 + 5, Z * 0.017 + 80, 3)) * (h > 4) * (h < 62) * (1 - vil) * (kind == 0)
    counts = {}
    counts["forest"] = put(forest * (1 - rock), 4.6, pick([("tree_oak_a", 4), ("tree_oak_b", 3), ("tree_maple", 1.3), ("tree_birch", 1.6), ("tree_pine_a", 1.6), ("tree_oak_big", 0.8)]), (0.8, 1.25), 0.15, block_r=2.6)
    counts["pine"] = put(pine * 0.95, 4.4, pick([("tree_pine_a", 5), ("tree_pine_b", 4), ("tree_birch", 0.7)]), (0.7, 1.3), 0.2, block_r=2.0, maxslope=0.95)
    counts["cherry"] = put(cherry * 0.75, 6.2, pick([("tree_cherry_a", 1), ("tree_cherry_b", 1)]), (0.85, 1.2), 0.15, block_r=3.2)
    counts["grove"] = put(grove * 0.55 * (1 - forest) * (1 - cherry) * (1 - pine), 7.5, pick([("tree_oak_a", 3), ("tree_birch", 4), ("tree_oak_big", 1.2), ("tree_maple", 0.8), ("tree_apple", 1.0)]), (0.85, 1.25), 0.15, block_r=3.0)
    counts["lonely"] = put((1 - forest) * (1 - pine) * 0.10 * (1 - vil) * (h > 5) * (h < 66) * (kind == 0), 24, pick([("tree_oak_big", 2), ("tree_oak_a", 2), ("tree_birch", 1.5), ("tree_apple", 1)]), (0.95, 1.35), 0.15, tries=9000, block_r=4)
    counts["palm"] = put(smooth(1.0, 2.0, h) * (1 - smooth(3.0, 5.2, h)) * (1 - cl) * (d < 70) * 0.35, 9.5, pick([("tree_palm_a", 1), ("tree_palm_b", 1)]), (0.85, 1.25), 0.2, tries=30000, block_r=2.0)
    edge = np.clip(forest * (1 - forest) * 4, 0, 1)
    counts["bush"] = put(np.clip(edge * 0.8 + grove * 0.35 + forest * 0.25 + pine * 0.18 + 0.035 * (h > 4) * (h < 60) * (1 - 0.6 * vil) + cherry * 0.2, 0, 1) * (kind == 0), 3.1, pick([("bush_round", 4), ("bush_wide", 3), ("bush_flower", 1.6), ("bush_berry", 1)]), (0.7, 1.35), 0.08, block_r=1.0)
    counts["fern"] = put(np.clip(forest * 0.95 + (1 - smooth(2, 9, river_e)) * 0.35 * (h > 5), 0, 1), 2.0, pick([("fern_a", 1), ("fern_b", 1)]), (0.7, 1.35), 0.03, tries=60000)
    counts["rock"] = put(np.clip(0.05 * (h > 3) * (1 - 0.9 * vil) + rock * 0.35 + smooth(50, 90, h) * 0.22 + pebble * 0.35 + forest * 0.10, 0, 1), 3.0, pick([(f"rock_{c}", 1) for c in "abcdef"]), (0.6, 1.5), 0.14, 0.7, tries=36000, maxslope=1.4, block_r=0.8)
    counts["shore_rock"] = put((h > -2.2) * (h < 1.4) * np.clip(cl + 0.12, 0, 1) * (d < 40) * 0.7, 3.4, pick([("rock_a", 1), ("rock_b", 1), ("rock_c", 1), ("rock_d", 1), ("rock_f", 1), ("boulder_a", 0.7), ("boulder_b", 0.6)]), (0.8, 2.0), 0.3, 0.6, tries=60000, area=(lake_e > 6) & (np.hypot(X - 5, Z + 262) > 46), maxslope=2.5, block_r=1.0)
    counts["boulder"] = put(np.clip(rock * 0.4 + smooth(35, 80, h) * 0.12 + forest * 0.05 + 0.008 * (1 - vil), 0, 1), 9.0, pick([("boulder_a", 1), ("boulder_b", 1), ("boulder_c", 1)]), (0.7, 1.5), 0.6, 0.6, tries=20000, maxslope=1.5, block_r=2.4)
    counts["mushroom"] = put(forest * 0.6, 4.2, pick([("mushroom_a", 1), ("mushroom_b", 1), ("mushroom_c", 1)]), (0.8, 1.6), 0.02, tries=14000)
    counts["log"] = put(forest * 0.22, 17, pick([("fallen_log", 1), ("stump", 1.6)]), (0.8, 1.15), 0.06, 1.0, tries=8000, block_r=2.0, maxslope=0.35)
    counts["shell"] = put(sand * (h > 0.35) * (h < 1.9) * 0.5, 7.0, pick([("shell_a", 2), ("shell_b", 2), ("starfish", 1.5), ("driftwood_a", 0.6), ("driftwood_b", 0.6), ("pebble_cluster", 1)]), (0.8, 1.4), 0.01, 1.0, tries=16000, area=(h > 0.35))
    counts["lily"] = put((lake_e < -3) * (lake_e > -13) * smooth(0.02, 0.2, n.fbm(X * 0.05 + 9, Z * 0.05, 2)) * 0.8, 1.9, pick([("lily_pad_a", 3), ("lily_pad_b", 1.4)]), (0.7, 1.3), 0, tries=60000, area=(lake_e < 0), maxslope=9)
    for i, it in enumerate(items):
        if it[0].startswith("lily"):
            items[i] = (it[0], it[1], LAKE_LEVEL + 0.02, *it[3:])

    items, told = compose(items, h, open_ground.astype(float), np.maximum(forest, pine), s, pdist, gaps)
    log(told)
    # the skirts of a fir reach the ground: right beside a way they would stand between the eye and the explorer
    items = [it for it in items if not (it[0].startswith("tree_pine") and sample(pdist, it[1], it[3]) < 2.6)]

    # cliffs: chunky rock pieces pushed into steep ground, facing downhill
    gz, gx = np.gradient(ndi.gaussian_filter(h, 3), CELL)
    steep = smooth(1.0, 1.6, slope_of(ndi.gaussian_filter(h, 1.5))) * (h > -3) * (pdist > 3.2) * (river_e > 3)
    ncl = 0
    for x, z, q in scatter_points(steep, 6.6, rng, 90000):
        yaw = math.degrees(math.atan2(-float(sample(gx, x, z)), -float(sample(gz, x, z))))
        sc = rng.uniform(0.55, 1.0) * (1.0 if q > 0.7 else 0.7)
        items.append((f"cliff_{'abcd'[rng.integers(4)]}", x, float(sample(h, x, z)) - 5.2 * sc, z, yaw + rng.uniform(-16, 16), sc, 0.0))
        ncl += 1
    # there are more than one can tell apart: where three or more lean on each other and no way comes near, the smallest go
    rocks = np.array([(it[1], it[3], it[5]) for it in items[-ncl:]])
    near, stay = cKDTree(rocks[:, :2]), np.ones(ncl, bool)
    for k in np.argsort(rocks[:, 2], kind="stable"):
        if sample(pdist, *rocks[k, :2]) > 16 and sum(stay[q] for q in near.query_ball_point(rocks[k, :2], 8.5) if q != k) >= 2:
            stay[k] = False
    items = items[:-ncl] + [it for it, keep_it in zip(items[-ncl:], stay) if keep_it]
    counts["cliff"] = int(stay.sum())
    log("scatter " + ", ".join(f"{k} {v}" for k, v in counts.items()))

    # --- the last hand on the ways. It comes this late so that no tree has to look for a new place; everything just goes up or down with the ground
    dry_land = smooth(1.6, 3.6, river_e) * smooth(0.9, 1.6, h)
    even = bed(h, paths, dry_land * smooth(0.8, 2.8, lake_e))
    log(f"ways evened out, by at most {np.abs(even - h).max():.1f} m")
    calm = soften(even, dry_land * smooth(3, 5, lake_e) * smooth(1.0, 2.4, pdist) * (1 - smooth(12, 18, pdist)))
    log(f"edges rounded off, by at most {np.abs(calm - even).max():.1f} m, {(np.abs(calm - even) > 0.1).sum()} cells by more than 0.1 m")
    # off the ways too, wherever somebody can still climb: there such an edge is a row of green pyramids. Real walls keep their corners
    climbs = 1 - smooth(1.15, 1.75, slope_of(ndi.gaussian_filter(calm, 2.5)))
    round_ = soften(calm, dry_land * smooth(3, 5, lake_e) * smooth(12, 18, pdist) * climbs, 7, 2.2)
    log(f"ledges off the ways rounded off, by at most {np.abs(round_ - calm).max():.1f} m, {(np.abs(round_ - calm) > 0.1).sum()} cells by more than 0.1 m")
    calm = round_
    even = shoreline(calm, lake_e, smooth(-24, -19, Z) * smooth(1.0, 3.0, river_e))
    log(f"shore of the lake evened out, by at most {np.abs(even - calm).max():.2f} m")
    summit = smooth(11, 18, np.hypot(X - PLACES["summit"][0], Z - PLACES["summit"][1]))
    even = even - 0.11 * (1 - smooth(-0.3, 1.0, pdist)) * smooth(0.45, 0.8, snow) * summit  # feet have pressed the snow down
    for x, z, r0, r1, y in SPOTS:
        even, _ = flatten(even, x, z, r0, r1, y)
    items = [(a, x, y if a.startswith("lily") else y + float(sample(even, x, z)) - float(sample(h, x, z)), z, *rest) for a, x, y, z, *rest in items]
    h = even
    s = slope_of(ndi.gaussian_filter(h, 0.8))
    items, told = settle(items, h, pdist)
    log(told)
    items, told = root(items, h)
    log(told)
    items, told = lay(items, h)
    log(told)

    # --- what is only drawn. The masks above decided where every tree and stone stands, so these changes come after them
    # shingle runs out of the lake and up the bank, here a narrow strip, there a small beach, and the grass thins out over it
    strip = lake_e + fine * 1.1
    reach = lerp(1.3, 4.6, smooth(-0.35, 0.45, n.fbm(X * 0.035 + 40, Z * 0.035 + 9, 3)))
    shingle = (1 - smooth(0.45 * reach, reach, strip)) * (lake_e < 8)
    pebble = np.maximum(pebble, shingle)
    bare_bank = 1 - 0.97 * smooth(0.30, 0.85, shingle)
    density = np.where(kind == 4, density, density * bare_bank)
    tall = np.where(kind == 4, tall, tall * lerp(0.62, 1.0, smooth(0.6, 5.5, strip)))
    flowers = flowers * bare_bank
    # the sea leaves no grass standing: where a beach breaks off steeply, sand runs down the bank and stones lie at its foot
    washed = (1 - smooth(1.2, 2.1, h + fine * 0.55 + wob * 0.5)) * (d < 90) * (lake_e > 30) * smooth(2.0, 5.0, river_e)
    stones = washed * np.clip(cl * 1.2 + smooth(0.60, 1.0, s) * smooth(1.1, 0.3, h) * smooth(-4.0, -1.5, h), 0, 1)
    sand, pebble = np.maximum(sand, washed), np.maximum(pebble, stones)
    density, flowers = density * (1 - washed), flowers * (1 - washed)
    # where a way climbs into the snow it is worn through to the earth in patches, fewer and smaller the higher one gets. Up to the top there are
    # enough of them to see from one to the next: beside the way it goes down steeply, and white on white nobody finds the edge
    rub = n.fbm(X * 0.30 + 70, Z * 0.30 + 20, 2) - lerp(-0.06, 0.09, smooth(90, 104, h))
    snow = snow * (1 - 0.8 * smooth(0.0, 0.16, rub) * (1 - smooth(-0.55, 0.05, pdist + fine * 0.5)) * summit)
    # wheat does not end at a ruler: the border swings, and over its last metres the stalks are short, thin and still green
    sway = n.fbm(X * 0.13 + 3, Z * 0.13, 3) * 2.6 + fine * 1.5
    wheat = np.zeros(X.shape)
    for k, x, z, rx, rz, a in FIELDS:
        if k == 2:
            u, v = (X - x) * math.cos(a) + (Z - z) * math.sin(a), -(X - x) * math.sin(a) + (Z - z) * math.cos(a)
            corner = np.hypot(np.maximum(np.abs(u) - rx + 6, 0), np.maximum(np.abs(v) - rz + 6, 0)) - 6  # metres outside the field, round at the corners
            corner = np.where((np.abs(u) < rx - 6) & (np.abs(v) < rz - 6), -6, corner)
            wheat = np.maximum(wheat, smooth(1.2, -4.6, corner + sway) * (keep > 0.4))
    grown = wheat > 0.02
    was_wheat = (kind == 2) & ~grown  # meadow comes back where the border swings in
    kind = np.where(grown, 2, np.where(was_wheat, 0, kind)).astype(np.uint8)
    density = np.where(grown, lerp(0.62, 1.0, wheat) * bare_bank, np.where(was_wheat, keep * lerp(1, 0.75, vil), density))
    tall = np.where(grown, wheat, np.where(was_wheat, 0.55, tall))
    flowers = np.where(grown, flowers * 0, flowers)

    # an open place is no disc cut out of the meadow: its border swings, and the grass grows up over some metres. Round the houses of the village it stays neat
    swing = n.fbm(X * 0.15 + 21, Z * 0.15 + 5, 3) * 5.5 + fine * 1.0
    for x, z, r in BARE:
        if float(sample(vil, x, z)) < 0.3:
            ring = np.hypot(X - x, Z - z) - r + swing
            density, flowers = density * smooth(-1.4, 1.9, ring), flowers * smooth(-0.5, 2.5, ring)
            tall = tall * lerp(0.25, 1.0, smooth(-1.5, 5.0, ring))

    for x, z, r in FLOORS:
        ring = smooth(r, r + 1.0, np.hypot(X - x, Z - z))
        density, flowers = density * ring, flowers * ring

    # The Singing Stones stand on an old paved ring. It lies half under the grass, and from the air it shows where they are
    round_, sx, sz = 9.0, places["stones"][0], places["stones"][2]
    worn = smooth(-0.42, 0.02, n.fbm(X * 0.21 + 11, Z * 0.21 + 47, 2))
    laid = (1 - smooth(0.75, 1.55, np.abs(np.hypot(X - sx, Z - sz) - round_) + fine * 0.5)) * worn
    cobble = np.maximum(cobble, laid * 0.95)
    density, flowers = density * (1 - 0.92 * laid), flowers * (1 - laid)

    # --- ground one can walk on. Trunks and houses are not in here: walkers feel for real colliders.
    walk = (h > 0.7) & (s < 0.7) & (lake_e > 1.5) & (river_e > 1.2)
    os.makedirs(OUT, exist_ok=True)
    np.clip((h - BASE_Y) / HEIGHT_RANGE * 65535 + 0.5, 0, 65535).astype("<u2").tofile(os.path.join(OUT, "height.bytes"))
    res = 1024

    def pack(name, *ch, order=1):
        g = (np.arange(res) + 0.5) / res * (N - 1)
        gg = np.meshgrid(g, g, indexing="ij")
        a = np.stack([ndi.map_coordinates(np.asarray(c, np.float32), gg, order=o, mode="nearest") for c, o in zip(ch, order if isinstance(order, tuple) else (order,) * 4)], -1)
        Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1], "RGBA").save(os.path.join(OUT, name + ".png"))

    coastal = np.clip(d / 96 + 0.5, 0, 1)
    pack("ground_a", dirt, cobble, forest * (1 - 0.8 * light), dry)
    pack("ground_b", sand, pebble, snow, moss)
    pack("grass", density, tall, kind / 8, flowers, order=(1, 1, 0, 1))
    pack("extra", coastal, walk, np.clip(lake_e / 32 + 0.5, 0, 1), np.clip(1 - pdist / 12, 0, 1))

    def r3(v):
        return round(float(v), 3)

    data = {
        "size": SIZE, "baseY": BASE_Y, "heightRange": HEIGHT_RANGE, "lakeLevel": LAKE_LEVEL,
        "places": [{"name": k, "x": r3(v[0]), "y": r3(sample(h, v[0], v[2])), "z": r3(v[2])} for k, v in places.items()],
        "paths": [{"name": a, "width": w, "points": [{"x": r3(q[0]), "y": r3(sample(h, q[0], q[1])), "z": r3(q[1])} for q in p[::2]]} for a, w, p, y in paths],
        "river": [{"x": r3(q[0]), "y": r3(q[2]), "z": r3(q[1]), "w": r3(q[3])} for q in river[::2]],
        "items": [{"n": a, "x": r3(x), "y": r3(y), "z": r3(z), "r": round(yaw, 1), "s": r3(sc), "t": tl} for a, x, y, z, yaw, sc, tl in items],
    }
    with open(os.path.join(OUT, "island.json"), "w") as f:
        json.dump(data, f, separators=(",", ":"))
    log(f"saved: height {h.min():.1f}..{h.max():.1f} m, land {100 * (h > 0).mean():.0f}%, {len(items)} items")
    for nme, w, p, y in paths:
        g = np.abs(np.diff(sample(h, p[:, 0], p[:, 1]))) / np.maximum(np.hypot(*np.diff(p, axis=0).T), 1e-3)
        log(f"  path {nme}: {len(p)} m, steepest {math.degrees(math.atan(g.max())):.0f} deg at {np.round(p[int(g.argmax())]).tolist()}")
    return dict(h=h, s=s, dirt=dirt, cobble=cobble, sand=sand, pebble=pebble, forest=forest, pine=pine, dry=dry, snow=snow, rock=rock, moss=moss, density=density, kind=kind, flowers=flowers, lake=lake_e, river=river_e, items=items, places=places, cherry=cherry)


def preview(m):
    os.makedirs(PREV, exist_ok=True)
    h = m["h"]
    gz, gx = np.gradient(h, CELL)
    nrm = np.stack([-gx, np.ones_like(h), -gz], -1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    sun = np.array([-0.55, 0.62, -0.45])
    sun /= np.linalg.norm(sun)
    lit = np.clip((nrm * sun).sum(-1), 0, 1)

    def c(v):
        return np.array([int(v[i:i + 2], 16) for i in (1, 3, 5)]) / 255.0

    def mix(a, b, w):
        return a + (b - a) * np.clip(w, 0, 1)[..., None]

    col = np.ones(h.shape + (3,)) * c("#86B049")
    col = mix(col, c("#C6B456"), m["dry"] * 0.8)
    col = mix(col, c("#5F7A3A"), m["forest"])
    col = mix(col, c("#E3A93B"), (m["kind"] == 2) * 0.9)
    col = mix(col, c("#8C72C0"), (m["kind"] == 3) * 0.9)
    col = mix(col, c("#7A9A40"), (m["kind"] == 4) * 0.9)
    col = mix(col, c("#E8779A"), m["flowers"] * 0.35)
    col = mix(col, c("#8E8A82"), m["rock"])
    col = mix(col, c("#A98A60"), m["dirt"])
    col = mix(col, c("#C2B8A4"), m["cobble"])
    col = mix(col, c("#E9D3A1"), m["sand"])
    col = mix(col, c("#A9A08F"), m["pebble"])
    col = mix(col, c("#F4F8FC"), m["snow"])
    out = col * (0.42 + 0.85 * lit)[..., None]
    sea = h < 0
    depth = np.clip(-h / 14, 0, 1)
    out[sea] = (c("#6FD8CB") * (1 - depth[..., None]) + c("#1B5F80") * depth[..., None])[sea]
    lk = (m["lake"] < 0)
    out[lk] = c("#4FB6C4")
    out[(m["river"] < 0) & ~sea] = c("#5FC5CC")
    img = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)[::-1]).resize((1536, 1536), Image.LANCZOS)
    from PIL import ImageDraw
    dr = ImageDraw.Draw(img)

    def px(x, z):
        return (x + HALF) / SIZE * 1536, (HALF - z) / SIZE * 1536

    tints = {"tree_oak": "#2F5D2A", "tree_birch": "#6E9A3A", "tree_maple": "#C8642F", "tree_pine": "#234A34", "tree_cherry": "#F2A0BC", "tree_palm": "#3F8A4A", "tree_apple": "#4F8A32", "bush": "#4E7A32", "cliff": "#6B6862", "boulder": "#777", "rock": "#8a8a84"}
    for it in m["items"]:
        for k, t in tints.items():
            if it[0].startswith(k):
                a, b = px(it[1], it[3])
                r = {"tree": 4.2, "clif": 5, "boul": 3}.get(k[:4], 1.5) * it[5]
                dr.ellipse((a - r, b - r, a + r, b + r), fill=t)
                break
    for k, (x, y, z) in m["places"].items():
        a, b = px(x, z)
        dr.ellipse((a - 3, b - 3, a + 3, b + 3), fill="#fff", outline="#000")
        dr.text((a + 6, b - 6), k, fill="#000")
    img.save(os.path.join(PREV, "map.png"))
    np.save(os.path.join(PREV, "col.npy"), np.clip(col, 0, 1).astype(np.float32)[::2, ::2])
    np.save(os.path.join(PREV, "h.npy"), h.astype(np.float32)[::2, ::2])


if __name__ == "__main__":
    options(__doc__, "--preview")
    maps = build()
    if "--preview" in sys.argv:
        preview(maps)
