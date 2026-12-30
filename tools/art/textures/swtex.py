"""Shared toolkit for Stillwind's generated textures (numpy, scipy and Pillow only).

Works like a small Substance Designer:
  * Buf is a z-buffer for stamps. Thousands of blades, leaves, pebbles or strokes are rasterised at once and every
    pixel remembers WHICH stamp won and WHERE on it the pixel lies (s along, t across). Colour, height and veins are
    then painted per pixel from those coordinates, so each stamp keeps its own identity.
  * Everything wraps: stamps are written modulo the canvas, noise uses whole-number frequencies, blurs are FFT based.
  * paint() repaints a picture with bristly strokes that pick up the colour below them: the hand-painted finish.

Units: lengths are FINAL pixels (a 1024 texture is 1024 wide whatever the supersampling), so a draft at ss=1 and a
final at ss=2 give the same picture. Arrays are [row, column] and row 0 is the top of the image (V = 1).
Colours are Oklab while working: L 0..1, a green-red, b blue-yellow.
"""
import math
import os
import zlib

import numpy as np
from PIL import Image
from scipy import fft as sfft
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "Textures")
PREV = os.path.join(ROOT, "tools", "art", "previews", "Textures")
F = np.float32
WORKERS = 2
TAU = 2 * math.pi


class _Canvas:
    w = h = 1024
    ss = 2
    tile = True


G = _Canvas()


def canvas(w=1024, h=None, ss=2, tile=True):
    """Start a new picture. G.x and G.y are pixel centres in final pixels, shaped to broadcast."""
    G.w, G.h, G.ss, G.tile = w, h or w, ss, tile
    G.W, G.H = G.w * ss, G.h * ss
    G.x = ((np.arange(G.W, dtype=F) + 0.5) / ss)[None, :]
    G.y = ((np.arange(G.H, dtype=F) + 0.5) / ss)[:, None]
    return G


def rng(*key):
    return np.random.default_rng(zlib.crc32(repr(key).encode()))


# ------------------------------------------------------------------ small maths
def sat(a):
    return np.clip(a, 0, 1)


def lerp(a, b, t):
    if getattr(a, "ndim", 0) == 3 or getattr(b, "ndim", 0) == 3 or (np.ndim(a) == 1 and np.shape(a) == (3,)):
        if np.ndim(t) == 2:
            t = t[..., None]
    return a + (b - a) * t


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def norm01(a, lo=0.5, hi=99.5):
    """Stretch to 0..1 using percentiles, so one freak pixel cannot flatten the rest."""
    p, q = np.percentile(a[::3, ::3], (lo, hi))
    return np.clip((a - p) / max(q - p, 1e-9), 0, 1).astype(F)


def wrapd(d, size):
    return d - size * np.round(d / size)


def down(a, k=None):
    """Box-average a supersampled picture down to final size."""
    k = k or a.shape[1] // G.w
    if k == 1:
        return a
    h, w = a.shape[0] // k, a.shape[1] // k
    return a.reshape(h, k, w, k, *a.shape[2:]).mean((1, 3), dtype=F)


def up(a, k=None):
    k = k or G.W // a.shape[1]
    return a if k == 1 else np.repeat(np.repeat(a, k, 0), k, 1)


# ------------------------------------------------------------------ colour
def to_lin(c):
    c = np.asarray(c, F)
    return np.where(c <= 0.04045, c / 12.92, ((np.maximum(c, 0) + 0.055) / 1.055) ** 2.4).astype(F)


def to_srgb(c):
    c = np.maximum(c, 0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055).astype(F)


_M1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566],
                [0.0883024619, 0.2817188376, 0.6299787005]], F)
_M2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099],
                [0.0259040371, 0.7827717662, -0.8086757660]], F)
_M1I, _M2I = np.linalg.inv(_M1).astype(F), np.linalg.inv(_M2).astype(F)


def lin2lab(c):
    return (np.cbrt(np.maximum(c @ _M1.T, 0)) @ _M2.T).astype(F)


def lab2lin(c):
    return ((c @ _M2I.T) ** 3 @ _M1I.T).astype(F)


def lab2srgb(c):
    return np.clip(to_srgb(lab2lin(c)), 0, 1)


def hx(h):
    """Hex colour to Oklab."""
    h = h.lstrip("#")
    return lin2lab(to_lin(np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)))


def hexof(lab_mean_lin):
    c = np.clip(np.round(to_srgb(np.asarray(lab_mean_lin, F)) * 255), 0, 255).astype(int)
    return "#%02X%02X%02X" % tuple(c)


def ramp(t, stops):
    """stops: [(position, '#hex' or lab)]. Interpolated in Oklab, so mixes stay clean."""
    xs = np.array([s[0] for s in stops], F)
    cs = np.stack([hx(s[1]) if isinstance(s[1], str) else np.asarray(s[1], F) for s in stops])
    return np.stack([np.interp(t, xs, cs[:, k]).astype(F) for k in range(3)], -1)


def pick(ids_rand, cols, weights=None):
    """Give every stamp one colour of a palette. ids_rand in 0..1."""
    cs = np.stack([hx(c) if isinstance(c, str) else c for c in cols])
    w = np.ones(len(cols)) if weights is None else np.asarray(weights, float)
    edges = np.cumsum(w / w.sum())
    return cs[np.minimum(np.searchsorted(edges, ids_rand), len(cols) - 1)].astype(F)


def shift(lab, dl=0, da=0, db=0, chroma=1.0):
    out = lab.copy()
    out[..., 0] += dl
    out[..., 1] = out[..., 1] * chroma + da
    out[..., 2] = out[..., 2] * chroma + db
    return out


# ------------------------------------------------------------------ noise (all tileable)
def _lattice(n, f):
    u = (np.arange(n, dtype=np.float64) + 0.5) / n * f
    i = np.floor(u).astype(int)
    fr = (u - i).astype(F)
    w = fr * fr * fr * (fr * (fr * 6 - 15) + 10)
    return i % f, (i + 1) % f, fr, w


def perlin(fx, fy=None, seed=0, W=None, H=None):
    """Periodic gradient noise with fx by fy cells, about -1..1."""
    W, H = W or G.W, H or G.H
    fx = max(1, int(round(fx)))
    fy = max(1, int(round(fy if fy else fx * H / W)))
    a = rng("perlin", seed, fx, fy).random((fy, fx)) * TAU
    gx, gy = np.cos(a).astype(F), np.sin(a).astype(F)
    i0, i1, f, w = _lattice(W, fx)
    A = gx[:, i0] * (f * (1 - w)) + gx[:, i1] * ((f - 1) * w)
    B = gy[:, i0] * (1 - w) + gy[:, i1] * w
    j0, j1, g, v = _lattice(H, fy)
    g, v = g[:, None], v[:, None]
    return ((A[j0] + B[j0] * g) * (1 - v) + (A[j1] + B[j1] * (g - 1)) * v) * F(1.5)


def fbm(f, octaves=4, gain=0.5, seed=0, sx=1.0, sy=1.0, kind="fbm", lac=2, W=None, H=None):
    """Fractal noise. kind: fbm, ridge (sharp crests), billow (round lumps). sx/sy scale the frequency per axis."""
    W, H = W or G.W, H or G.H
    out, amp, tot = 0, 1.0, 0.0
    for o in range(octaves):
        k = lac ** o
        n = perlin(f * sx * k, f * sy * k * H / W, (seed, o), W, H)
        if kind == "ridge":
            n = 1 - 2 * np.abs(n)
        elif kind == "billow":
            n = 2 * np.abs(n) - 1
        out = out + n * F(amp)
        tot += amp
        amp *= gain
    return out / F(tot)


def spectral(seed, amp, W=None, H=None, analytic=None):
    """Noise from a painted spectrum. amp(fx, fy) in cycles per tile. analytic=(ax, ay) returns the complex signal for
    waves travelling that way, whose angle is a wave phase: it gives ripples with natural forks."""
    W, H = W or G.W, H or G.H
    r = rng("spec", seed)
    fx = (sfft.fftfreq(W) * W).astype(F)[None, :]
    fy = (sfft.fftfreq(H) * H).astype(F)[:, None]
    n = r.standard_normal((H, W), dtype=F)
    s = sfft.fft2(n, workers=WORKERS) * amp(fx, fy).astype(F)
    if analytic is not None:
        s = s * ((fx * analytic[0] + fy * analytic[1]) > 0)
        z = sfft.ifft2(s, workers=WORKERS)
        return (z / np.abs(z).std()).astype(np.complex64)
    z = sfft.ifft2(s, workers=WORKERS).real.astype(F)
    return (z - z.mean()) / z.std()


def white(seed, sigma=0.0, sx=None, sy=None):
    """Gaussian grain with unit deviation, optionally blurred (sigma in final pixels, sx/sy for streaks)."""
    n = rng("white", seed).standard_normal((G.H, G.W), dtype=F)
    if sigma or sx or sy:
        n = blur(n, sx if sx is not None else sigma, sy if sy is not None else sigma)
        n /= n.std()
    return n


def cells(P, k=3, wx=None, wy=None, ax=1.0, ay=1.0):
    """Voronoi lookup around points P (final pixels). Returns distances and indices of the k nearest.
    wx, wy: domain warp in final pixels. ax, ay squash space (ay=2 makes cells half as tall)."""
    x = G.x + (0 if wx is None else wx)
    y = G.y + (0 if wy is None else wy)
    x, y = np.broadcast_arrays(np.mod(x, G.w) * ax, np.mod(y, G.h) * ay)
    box = [G.w * ax, G.h * ay]
    q = np.stack([x.ravel(), y.ravel()], 1).astype(np.float64)
    q = np.minimum(q, np.nextafter(np.array(box), 0))
    pts = np.mod(np.asarray(P, float) * [ax, ay], box)
    d, i = cKDTree(pts, boxsize=box).query(q, k=k, workers=WORKERS)
    shp = (G.H, G.W, k) if k > 1 else (G.H, G.W)
    return d.reshape(shp).astype(F), i.reshape(shp).astype(np.int32)


def cell_edge(P, d, i, ax=1.0, ay=1.0, round_=0.0):
    """Distance to the border between the nearest cell and its neighbours; round_ (px) softens the corners."""
    pts = np.asarray(P, float) * [ax, ay]
    box = np.array([G.w * ax, G.h * ay])
    out = None
    for n in range(1, d.shape[2]):
        v = pts[i[..., n]] - pts[i[..., 0]]
        v -= box * np.round(v / box)
        e = ((d[..., n] ** 2 - d[..., 0] ** 2) / (2 * np.maximum(np.hypot(v[..., 0], v[..., 1]), 1e-6))).astype(F)
        if round_ > 0:
            e = np.exp(-e / F(round_))
            out = e if out is None else out + e
        else:
            out = e if out is None else np.minimum(out, e)
    return -np.log(np.maximum(out, 1e-30)) * F(round_) if round_ > 0 else out


# ------------------------------------------------------------------ filters
def blur(a, sx, sy=None, ang=None, tile=None):
    """Gaussian blur, sigma in final pixels. ang rotates the (sx, sy) ellipse. Wraps on tiles."""
    if a.ndim == 3:
        return np.stack([blur(a[..., k], sx, sy, ang, tile) for k in range(a.shape[2])], -1)
    sy = sx if sy is None else sy
    if max(sx, sy) <= 0:
        return a
    tile = G.tile if tile is None else tile
    k = a.shape[1] / G.w
    pad = 0 if tile else int(math.ceil(max(sx, sy) * k * 3))
    if pad:
        a = np.pad(a, pad, mode="edge")
    H, W = a.shape
    fx = sfft.rfftfreq(W).astype(F)[None, :] * (TAU * k)
    fy = sfft.fftfreq(H).astype(F)[:, None] * (TAU * k)
    if ang is None:
        g = np.exp(-0.5 * (sx * fx) ** 2) * np.exp(-0.5 * (sy * fy) ** 2)
    else:
        c, s = math.cos(ang), math.sin(ang)
        g = np.exp(-0.5 * ((sx * (fx * c + fy * s)) ** 2 + (sy * (-fx * s + fy * c)) ** 2))
    out = sfft.irfft2(sfft.rfft2(a.astype(F), workers=WORKERS) * g, s=(H, W), workers=WORKERS).astype(F)
    return out[pad:H - pad, pad:W - pad] if pad else out


def samp(a, x, y):
    """Bilinear lookup of a at final-pixel positions, wrapping (tiles) or clamping."""
    k = a.shape[1] / G.w
    x, y = np.broadcast_arrays(np.asarray(x, F) * F(k) - F(0.5), np.asarray(y, F) * F(k) - F(0.5))
    x0, y0 = np.floor(x), np.floor(y)
    fx, fy = (x - x0), (y - y0)
    x0, y0 = x0.astype(np.int32), y0.astype(np.int32)
    H, W = a.shape[:2]
    if G.tile:
        xa, xb, ya, yb = x0 % W, (x0 + 1) % W, y0 % H, (y0 + 1) % H
    else:
        xa, xb, ya, yb = x0.clip(0, W - 1), (x0 + 1).clip(0, W - 1), y0.clip(0, H - 1), (y0 + 1).clip(0, H - 1)
    if a.ndim == 3:
        fx, fy = fx[..., None], fy[..., None]
    return (a[ya, xa] * (1 - fx) + a[ya, xb] * fx) * (1 - fy) + (a[yb, xa] * (1 - fx) + a[yb, xb] * fx) * fy


def warp(a, dx, dy):
    return samp(a, G.x + dx, G.y + dy)


def grad(a):
    """Central differences in px per final px. Wraps on tiles, stops at the border on everything else."""
    k = F(a.shape[1] / G.w * 0.5)
    if G.tile:
        return (np.roll(a, -1, 1) - np.roll(a, 1, 1)) * k, (np.roll(a, -1, 0) - np.roll(a, 1, 0)) * k
    p = np.pad(a, 1, mode="edge")
    return (p[1:-1, 2:] - p[1:-1, :-2]) * k, (p[2:, 1:-1] - p[:-2, 1:-1]) * k


def slope_blur(a, by, dist, steps=6, mode="min"):
    """Substance-style slope blur: drag the picture down the slope of `by`. Turns soft noise into chiselled planes."""
    gx, gy = grad(by)
    m = np.sqrt(gx * gx + gy * gy).mean() * 1.5 + 1e-9
    gx, gy = np.clip(gx / m, -2, 2), np.clip(gy / m, -2, 2)
    out = a
    for i in range(1, steps + 1):
        v = warp(a, gx * F(dist * i / steps), gy * F(dist * i / steps))
        out = np.minimum(out, v) if mode == "min" else np.maximum(out, v) if mode == "max" else out + v
    return out if mode in ("min", "max") else out / (steps + 1)


def kuwahara(lab, r=4.0, q=6.0, keep=0.0):
    """Generalised Kuwahara filter: flattens grain into small brush-like patches and keeps edges crisp."""
    H, W = lab.shape[:2]
    k = W / G.w
    pad = 0 if G.tile else int(4 * r * k)
    a = np.pad(lab, ((pad, pad), (pad, pad), (0, 0)), mode="edge") if pad else lab
    h, w = a.shape[:2]
    yy = (np.arange(h) + h // 2) % h - h // 2
    xx = (np.arange(w) + w // 2) % w - w // 2
    d2 = (xx[None, :] ** 2 + yy[:, None] ** 2) / (r * k) ** 2
    g = np.exp(-0.5 * d2 * 1.4)
    th = np.arctan2(yy[:, None], xx[None, :])
    ch = [sfft.rfft2(a[..., c], workers=WORKERS) for c in range(3)]
    l2 = sfft.rfft2(a[..., 0] ** 2 + a[..., 1] ** 2 + a[..., 2] ** 2, workers=WORKERS)
    num, den = 0, 0
    for s in range(8):
        dth = np.abs(np.angle(np.exp(1j * (th - s * TAU / 8))))
        win = g * np.clip(1.25 - dth / (TAU / 8), 0, 1)
        win[0, 0] = g[0, 0] / 8
        K = sfft.rfft2((win / win.sum()).astype(F), workers=WORKERS)
        m = np.stack([sfft.irfft2(c * K, s=(h, w), workers=WORKERS) for c in ch], -1).astype(F)
        v = sfft.irfft2(l2 * K, s=(h, w), workers=WORKERS).astype(F) - (m * m).sum(-1)
        wt = 1 / (1 + (np.sqrt(np.maximum(v, 0)) * 255 / 4) ** q)
        num, den = num + m * wt[..., None], den + wt
    out = num / den[..., None]
    out = out[pad:h - pad, pad:w - pad] if pad else out
    return (out + (lab - out) * keep).astype(F)


# ------------------------------------------------------------------ placement
def scatter(n, seed=0, relax=12, ax=1.0, ay=1.0):
    """Blue-noise points over the wrapped canvas (final pixels)."""
    r = rng("scatter", seed, n)
    box = np.array([G.w * ax, G.h * ay], float)
    P = r.random((n, 2)) * box
    r0 = math.sqrt(box[0] * box[1] / n)
    for _ in range(relax):
        d, i = cKDTree(P, boxsize=box).query(P, k=min(8, n))
        v = P[:, None] - P[i[:, 1:]]
        v -= box * np.round(v / box)
        push = np.clip(1.12 - d[:, 1:] / r0, 0, 1)[..., None] * v / np.maximum(d[:, 1:, None], 1e-6)
        P = np.mod(P + push.sum(1) * r0 * 0.32, box)
        P = np.minimum(P, np.nextafter(box, 0))
    return P / [ax, ay]


def pack(P, rad, iters=40, gap=0.0, hold=None):
    """Push discs of different radius apart until they mostly just touch. hold: 0..1 how fixed each one is."""
    P = np.asarray(P, float).copy()
    rad = np.asarray(rad, float)
    box = np.array([G.w, G.h], float)
    mv = np.ones(len(P)) if hold is None else 1 - np.asarray(hold, float)
    for _ in range(iters):
        P = np.minimum(np.mod(P, box), np.nextafter(box, 0))
        pairs = cKDTree(P, boxsize=box).query_pairs(2 * rad.max() + gap, output_type="ndarray")
        v = P[pairs[:, 0]] - P[pairs[:, 1]]
        v -= box * np.round(v / box)
        d = np.maximum(np.hypot(v[:, 0], v[:, 1]), 1e-6)
        over = rad[pairs[:, 0]] + rad[pairs[:, 1]] + gap - d
        m = over > 0
        pairs, v, d, over = pairs[m], v[m], d[m], over[m]
        ma, mb = rad[pairs[:, 1]] ** 2 * mv[pairs[:, 0]], rad[pairs[:, 0]] ** 2 * mv[pairs[:, 1]]
        tot = np.maximum(ma + mb, 1e-9)
        step = v / d[:, None] * (over * 0.55)[:, None]
        np.add.at(P, pairs[:, 0], step * (ma / tot)[:, None])
        np.add.at(P, pairs[:, 1], -step * (mb / tot)[:, None])
    return np.mod(P, box)


# ------------------------------------------------------------------ stamping
def arc_local(a, b, k):
    """Point (a along, b across) seen from a spine that bends with curvature k: returns (s along arc, t across)."""
    k = np.where(np.abs(k) < 1e-5, 1e-5, k).astype(F)
    u, v = 1 - k * b, k * a
    return np.arctan2(v, u) / k, (2 * b - k * (a * a + b * b)) / (1 + np.sqrt(u * u + v * v))


_basis = {}


def _spline(ns, M):
    """Catmull-Rom weights from M spine points to ns samples, plus the derivative."""
    if (ns, M) not in _basis:
        u = np.linspace(0, M - 1, ns)
        i = np.minimum(u.astype(int), M - 2)
        f = u - i
        w = np.stack([-f + 2 * f**2 - f**3, 2 - 5 * f**2 + 3 * f**3, f + 4 * f**2 - 3 * f**3, -f**2 + f**3], 1) / 2
        d = np.stack([-1 + 4 * f - 3 * f**2, -10 * f + 9 * f**2, 1 + 8 * f - 9 * f**2, -2 * f + 3 * f**2], 1) / 2
        B, D = np.zeros((ns, M)), np.zeros((ns, M))
        rows = np.arange(ns)
        for c in range(4):
            j = i + c - 1
            for J, mul in ((np.clip(j, 0, M - 1), 1.0),):
                np.add.at(B, (rows, J), w[:, c] * mul)
                np.add.at(D, (rows, J), d[:, c] * mul)
        if len(_basis) > 200:
            _basis.clear()
        _basis[ns, M] = (B.astype(F), D.astype(F))
    return _basis[ns, M]


class Buf:
    """Z-buffer of stamps. After drawing: id (-1 = empty), z, s, t per pixel; at(name) maps a per-stamp value to pixels."""

    def __init__(self, floor=-1e9):
        n = G.W * G.H
        self._z = np.full(n, floor, F)
        self._id = np.full(n, -1, np.int32)
        self._s, self._t = np.zeros(n, F), np.zeros(n, F)
        self.n, self.attr, self.sizes = 0, {}, []

    z = property(lambda b: b._z.reshape(G.H, G.W))
    id = property(lambda b: b._id.reshape(G.H, G.W))
    s = property(lambda b: b._s.reshape(G.H, G.W))
    t = property(lambda b: b._t.reshape(G.H, G.W))
    hit = property(lambda b: b.id >= 0)

    def _register(self, n, attrs):
        first = self.n
        self.sizes.append(n)
        for k in set(attrs) | set(self.attr):
            have = self.attr.setdefault(k, [])
            if k in attrs:
                v = np.asarray(attrs[k], F)
                v = np.broadcast_to(v, (n,) + v.shape[1:]) if v.ndim else np.full(n, v, F)
            else:
                v = np.zeros((n,) + have[0].shape[1:], F)
            while len(have) < len(self.sizes) - 1:
                have.append(np.zeros((self.sizes[len(have)],) + v.shape[1:], F))
            have.append(v)
        self.n += n
        return first

    def at(self, name, fill=0.0):
        a = np.concatenate(self.attr[name])
        a = np.concatenate([a, np.full((1,) + a.shape[1:], fill, F)])
        return a[self.id]

    def _write(self, idx, z, ids, s, t):
        np.maximum.at(self._z, idx, z)
        win = z >= self._z[idx]
        idx = idx[win]
        self._id[idx], self._s[idx], self._t[idx] = ids[win], s[win], t[win]

    def _index(self, X, Y):
        ix, iy = np.floor(X * F(G.ss)).astype(np.int32), np.floor(Y * F(G.ss)).astype(np.int32)
        if G.tile:
            return (iy % G.H) * G.W + ix % G.W, None
        ok = (ix >= 0) & (iy >= 0) & (ix < G.W) & (iy < G.H)
        return iy * G.W + ix, ok

    def ribbons(self, P, W, z, arch=0.0, cut=None, step=0.7, tz=0.0, **attrs):
        """N curved ribbons. P [N, M, 2] spine, W [N, M] half width, z [N] or [N, M] height along the spine,
        arch lifts the middle of the cross-section, tz tilts it. cut(i, s, t) -> bool keeps or drops samples."""
        P = np.asarray(P, F)
        N, M = P.shape[:2]
        W = np.broadcast_to(np.asarray(W, F), (N, M))
        z = np.asarray(z, F)
        z = np.broadcast_to(z[:, None] if z.ndim == 1 else z, (N, M))
        arch, tz = np.broadcast_to(np.asarray(arch, F), (N,)), np.broadcast_to(np.asarray(tz, F), (N,))
        first = self._register(N, attrs)
        L = np.hypot(*(np.diff(P, axis=1).transpose(2, 0, 1))).sum(1) * G.ss
        nt = np.maximum(np.ceil(2 * W.max(1) * G.ss / step), 1).astype(int) + 1
        ns = np.maximum(np.ceil(L * 1.08 / step), 2).astype(int) + 1
        order = np.lexsort((ns, (np.log2(nt) * 3).astype(int)))
        a = 0
        while a < N:
            b, mt, ms = a, 0, 0
            while b < N:
                j = order[b]
                t2, s2 = max(mt, nt[j]), max(ms, ns[j])
                if b > a and (t2 * s2 * (b - a + 1) > 3_000_000 or s2 > 1.6 * ns[order[a]] + 8 or t2 > 1.5 * nt[order[a]] + 3):
                    break
                mt, ms, b = t2, s2, b + 1
            j = order[a:b]
            B, D = _spline(ms, M)
            C, T = np.einsum("sm,nmd->nsd", B, P[j]), np.einsum("sm,nmd->nsd", D, P[j])
            T /= np.maximum(np.hypot(T[..., 0], T[..., 1]), 1e-6)[..., None]
            w, zz = np.maximum(W[j] @ B.T, 0), z[j] @ B.T
            tt = np.linspace(-1, 1, mt, dtype=F)[None, None, :]
            X = C[..., 0, None] - T[..., 1, None] * w[..., None] * tt
            Y = C[..., 1, None] + T[..., 0, None] * w[..., None] * tt
            Z = zz[..., None] + arch[j][:, None, None] * (1 - tt * tt) + tz[j][:, None, None] * tt
            Z, S_, T_ = np.broadcast_arrays(Z, np.linspace(0, 1, ms, dtype=F)[None, :, None], tt)
            idx, ok = self._index(X, Y)
            I = np.broadcast_to(j[:, None, None], idx.shape)
            keep = np.broadcast_to((w > 0.02)[..., None], idx.shape)
            if ok is not None:
                keep = keep & ok
            if cut is not None:
                keep = keep & cut(j[:, None, None], S_, T_)
            self._write(idx[keep], Z[keep], (I[keep] + first).astype(np.int32), S_[keep], T_[keep])
            a = b
        return first

    def patches(self, x, y, r, fn, budget=3_000_000, wob=None, **attrs):
        """N stamps in square windows of half size r. fn(i, dx, dy) gets stamp numbers [n,1,1] and offsets in final
        pixels, and returns (z, s, t) with z = -inf outside the shape. wob = (dx, dy) maps make outlines wobble."""
        x, y = np.asarray(x, float), np.asarray(y, float)
        N = len(x)
        first = self._register(N, attrs)
        R = np.ceil(np.broadcast_to(np.asarray(r, float), (N,)) * G.ss).astype(int) + 1
        order = np.argsort(R, kind="stable")
        cx, cy = np.floor(x * G.ss).astype(int), np.floor(y * G.ss).astype(int)
        a = 0
        while a < N:
            b = a + 1
            while b < N and (b - a + 1) * (2 * R[order[b]] + 1) ** 2 < budget and R[order[b]] <= 1.35 * R[order[a]] + 2:
                b += 1
            j = order[a:b]
            m = R[j].max()
            o = np.arange(-m, m + 1)
            gx, gy = cx[j][:, None, None] + o[None, None, :], cy[j][:, None, None] + o[None, :, None]
            dx = ((gx + 0.5) / G.ss - x[j][:, None, None]).astype(F)
            dy = ((gy + 0.5) / G.ss - y[j][:, None, None]).astype(F)
            if wob is not None:
                wi = (gy % G.H, gx % G.W)
                dx, dy = dx + wob[0][wi], dy + wob[1][wi]
            Z, S_, T_ = np.broadcast_arrays(*fn(j[:, None, None], dx, dy), np.zeros((len(j), len(o), len(o)), F))[:3]
            keep = np.isfinite(Z)
            if G.tile:
                gx, gy = gx % G.W, gy % G.H
            else:
                keep = keep & (gx >= 0) & (gx < G.W) & (gy >= 0) & (gy < G.H)
            idx = np.broadcast_to(gy * G.W + gx, Z.shape)[keep]
            I = np.broadcast_to(j[:, None, None], Z.shape)[keep]
            self._write(idx, Z[keep].astype(F), (I + first).astype(np.int32), S_[keep].astype(F), T_[keep].astype(F))
            a = b
        return first


def shapes(b, x, y, r, local, inside, budget=6_000_000, **attrs):
    """Like Buf.patches for costly outlines: local(i, dx, dy) -> (rough mask, s, t) is cheap and runs on whole windows,
    inside(i, s, t) -> z (or -inf) runs only on the pixels that passed. All arrays given to inside are flat."""
    x, y = np.asarray(x, float), np.asarray(y, float)
    N = len(x)
    first = b._register(N, attrs)
    R = np.ceil(np.broadcast_to(np.asarray(r, float), (N,)) * G.ss).astype(int) + 1
    order = np.argsort(R, kind="stable")
    cx, cy = np.floor(x * G.ss).astype(int), np.floor(y * G.ss).astype(int)
    a = 0
    while a < N:
        e = a + 1
        while e < N and (e - a + 1) * (2 * R[order[e]] + 1) ** 2 < budget and R[order[e]] <= 1.25 * R[order[a]] + 2:
            e += 1
        j = order[a:e]
        m = R[j].max()
        o = np.arange(-m, m + 1)
        gx, gy = cx[j][:, None, None] + o[None, None, :], cy[j][:, None, None] + o[None, :, None]
        dx = ((gx + 0.5) / G.ss - x[j][:, None, None]).astype(F)
        dy = ((gy + 0.5) / G.ss - y[j][:, None, None]).astype(F)
        keep, s, t = local(j[:, None, None], dx, dy)
        if G.tile:
            gx, gy = gx % G.W, gy % G.H
        else:
            keep = keep & (gx >= 0) & (gx < G.W) & (gy >= 0) & (gy < G.H)
        n, v, u = np.nonzero(keep)
        I, s, t = j[n], s[keep], t[keep]
        z = inside(I, s, t)
        ok = np.isfinite(z)
        idx = gy[n, v, 0] * G.W + gx[n, 0, u]
        b._write(idx[ok], z[ok].astype(F), (I[ok] + first).astype(np.int32), s[ok], t[ok])
        a = e
    return first


def arc_spines(x, y, ang, length, bend, M=9, start=0.0):
    """Spines [N, M, 2] that leave (x, y) at angle ang and turn by `bend` radians over their length."""
    s = np.linspace(start, 1, M)[None, :]
    ang, length, bend = (np.asarray(v, float).reshape(-1, 1) for v in (ang, length, bend))
    n = max(len(ang), len(np.atleast_1d(x)))
    bend = np.where(np.abs(bend) < 1e-4, 1e-4, bend)
    th = ang + bend * s
    px = np.asarray(x, float).reshape(-1, 1) + length / bend * (np.sin(th) - np.sin(ang))
    py = np.asarray(y, float).reshape(-1, 1) - length / bend * (np.cos(th) - np.cos(ang))
    return np.stack(np.broadcast_arrays(px, py, np.zeros((n, M)))[:2], -1)


def flow_spines(P, ang, length, M=9, both=True, sign=None):
    """Spines that follow an angle field (radians, array over the canvas or a function of x, y)."""
    P = np.asarray(P, float)
    length = np.broadcast_to(np.asarray(length, float), (len(P),))
    c, s = (np.cos(ang).astype(F), np.sin(ang).astype(F)) if not callable(ang) else (None, None)
    sg = np.ones(len(P)) if sign is None else sign

    def walk(direction, steps, h):
        q, out = P.copy(), []
        for _ in range(steps):
            if callable(ang):
                a = ang(q[:, 0], q[:, 1])
                v = np.stack([np.cos(a), np.sin(a)], 1)
            else:
                v = np.stack([samp(c, q[:, 0], q[:, 1]), samp(s, q[:, 0], q[:, 1])], 1)
                v /= np.maximum(np.hypot(v[:, 0], v[:, 1]), 1e-6)[:, None]
            q = q + v * (direction * h * sg)[:, None]
            out.append(q)
        return out

    if both:
        m = M // 2
        h = length / (2 * m)
        pts = walk(-1, m, h)[::-1] + [P] + walk(1, m, h)
    else:
        pts = [P] + walk(1, M - 1, length / (M - 1))
    return np.stack(pts, 1)


# ------------------------------------------------------------------ paint
_bristle = None


def bristles():
    """64 brush footprints, [variant, across 48, along 128], values 0..1, streaky along the stroke."""
    global _bristle
    if _bristle is None:
        r = rng("bristle")
        a = r.standard_normal((64, 48, 128))
        f = np.abs(sfft.fftfreq(128))[None, None, :]
        g = np.abs(sfft.fftfreq(48))[None, :, None]
        a = sfft.ifft2(sfft.fft2(a) * np.exp(-(f * 34) ** 2) * np.exp(-(g * 4.2) ** 2)).real
        a -= a.mean((1, 2), keepdims=True)
        a /= a.std((1, 2), keepdims=True)
        _bristle = sat(a * 0.24 + 0.5).astype(F)
    return _bristle


def brush_cut(seed, dry=0.5, tail=0.35):
    """Dry-brush break-up for ribbons: ragged ends and gaps between bristles."""
    b = bristles()

    def cut(i, s, t):
        v = b[(i * 7 + seed) % 64, ((t + 1) * 23.4).astype(np.int32), (s * 127).astype(np.int32)]
        end = np.maximum(smooth(1 - tail, 1.0, s), smooth(tail * 0.4, 0.0, s))
        side = smooth(0.55, 1.0, np.abs(t))
        return v > dry * (0.95 * end + 0.55 * side) * 0.9
    return cut


def streaks(ids, s, t, seed=0):
    """Brush hairs inside a stamp: -0.5..0.5, running along s. Different for every stamp."""
    return bristles()[(np.maximum(ids, 0) * 7 + seed) % 64, ((np.clip(t, -1, 1) + 1) * 23.4).astype(np.int32),
                      (np.clip(s, 0, 1) * 127).astype(np.int32)] - F(0.5)


def paint(lab, ang, length=44, width=7, cover=2.4, seed=0, jl=0.016, jc=0.007, edge=0.09, amount=0.85, dry=0.6,
          streak=0.020, where=None, long_jit=0.35, src_blur=0.45, relief=False, along=0.35, q=None):
    """Repaint an Oklab picture with brush strokes that follow the angle field `ang`.
    Each stroke takes the colour under it (jl, jc: lightness and tint wander). Pixels whose own colour differs by more
    than `edge` keep it, so silhouettes stay crisp. where: 0..1 map of how many strokes to lay. The strokes are drawn at
    q times the resolution of `lab` and averaged down."""
    k = lab.shape[1] // G.w
    q = q or (2 if k == 1 else 1)
    old = (G.ss, G.W, G.H, G.x, G.y)
    canvas(G.w, G.h, k * q, G.tile)
    try:
        r = rng("paint", seed)
        n = int(cover * G.w * G.h / (length * width * 1.5))
        P = scatter(n, ("paint", seed), 3)
        if where is not None:
            P = P[r.random(n) < samp(where.astype(F), P[:, 0], P[:, 1])]
            n = len(P)
        if n < 2:
            return (lab, np.zeros(lab.shape[:2], F)) if relief else lab
        L = length * np.exp(r.normal(0, long_jit, n))
        wd = width * 0.5 * np.exp(r.normal(0, 0.28, n))
        if np.ndim(ang) == 0:
            ang = np.full((8, 8), ang, F)
        Q = flow_spines(P, ang, L, 9, sign=r.choice([-1.0, 1.0], n))
        s = np.linspace(0, 1, 9)
        prof = np.minimum(1, (s * 6 + 0.45)) * (1 - 0.55 * smooth(0.45, 1.0, s))
        b = Buf()
        src = blur(lab, width * src_blur)
        c0, c1, c2 = (samp(src, Q[:, j, 0], Q[:, j, 1]) for j in (2, 4, 6))
        cm = (c0 + c1 * 2 + c2) / 4
        jit = np.stack([r.normal(0, jl, n), r.normal(0, jc, n), r.normal(0, jc, n)], 1)
        accent = (r.random(n) < 0.12)[:, None] * 1.4 + 1
        b.ribbons(Q, wd[:, None] * prof[None], r.random(n), cut=brush_cut(seed, dry), c=(cm + jit * accent), d=(c2 - c0) * along)
        out = b.at("c") + b.at("d") * (b.s - 0.5)[..., None]
        bv = streaks(b.id, b.s, b.t, seed)
        out[..., 0] += bv * F(2 * streak)
        ref = up(lab, q)
        d = np.sqrt(((out - ref) ** 2).sum(-1))
        w = np.where(b.hit, F(amount) * np.exp(-(d / F(edge)) ** 2), 0)
        res = down(ref + (out - ref) * w[..., None], q).astype(F)
        if relief:
            return res, down(np.where(b.hit, bv + 0.5 * (1 - b.t ** 2), 0) * w, q).astype(F)
        return res
    finally:
        G.ss, G.W, G.H, G.x, G.y = old


# ------------------------------------------------------------------ maps from height
def normal(h, strength=1.0, limit=2.2):
    """Normal XY (OpenGL, +Y up) from a height in final pixels. limit softly caps cliffs so steps do not go black."""
    gx, gy = grad(h)
    gx, gy = gx * F(strength), gy * F(strength)
    m = 1 / np.sqrt(1 + (gx * gx + gy * gy) / F(limit * limit))
    n = np.stack([-gx * m, gy * m, np.ones_like(gx)], -1)
    return n / np.sqrt((n * n).sum(-1, keepdims=True))


def occlusion(h, radii=((3, 1.0), (9, 0.8), (26, 0.5)), strength=1.0):
    """Occlusion from blurred height differences: (radius, weight) pairs, all in final pixels."""
    occ = 0
    for r, w in radii:
        occ = occ + F(w) * np.maximum(blur(h, r) - h, 0) / F(r)
    return np.exp(-occ * F(strength * 1.6)).astype(F)


def curvature(h, r=1.6):
    """Positive on worn edges and ridges, negative in creases. Roughly -1..1."""
    c = h - blur(h, r)
    return np.tanh(c / (c.std() * 2.2 + 1e-9)).astype(F)


# ------------------------------------------------------------------ output
def _folder(group):
    d = os.path.join(OUT, group)
    os.makedirs(d, exist_ok=True)
    return d


def to8(a, seed=0):
    """Quantise with a whisper of dither so slow gradients do not band."""
    d = rng("dither", seed).random(a.shape, dtype=F) - F(0.5)
    if G.tile is None:
        d = 0
    return np.clip(np.round(a * 255 + d * F(0.9)), 0, 255).astype(np.uint8)


def write(group, name, arr8):
    mode = {2: "L"}.get(arr8.ndim) or {3: "RGB", 4: "RGBA"}[arr8.shape[2]]
    path = os.path.join(_folder(group), name + ".png")
    Image.fromarray(arr8, mode).save(path, compress_level=7)
    return path


def fin(a):
    """To final size if still supersampled."""
    return down(a) if a.shape[1] > G.w else a


def save(group, name, lab, height, nrm, smoothness, ao):
    """Write <name>_a (colour + height) and <name>_n (normal XY, smoothness, occlusion)."""
    lab, height, nrm, ao = fin(lab), fin(height), fin(nrm), fin(ao)
    smoothness = fin(np.broadcast_to(np.asarray(smoothness, F), (G.H, G.W)) if np.ndim(smoothness) == 0 else smoothness)
    nrm = nrm / np.sqrt((nrm * nrm).sum(-1, keepdims=True))
    a = np.concatenate([to8(lab2srgb(lab), (name, 1)), to8(sat(height), (name, 2))[..., None]], -1)
    n = np.stack([to8(nrm[..., 0] * 0.5 + 0.5, (name, 3)), to8(nrm[..., 1] * 0.5 + 0.5, (name, 4)),
                  to8(sat(smoothness), (name, 5)), to8(sat(ao), (name, 6))], -1)
    write(group, name + "_a", a)
    write(group, name + "_n", n)
    return a, n


def bleed(rgb, alpha, levels=10):
    """Fill transparent pixels with the colours next to them (pull-push), so mips never pick up a fringe."""
    cov = (alpha > 0.5).astype(F)
    pyr, c, w = [], rgb * cov[..., None], cov
    for _ in range(levels):
        pyr.append((c, w))
        if min(w.shape) <= 1:
            break
        c = (c[0::2, 0::2] + c[1::2, 0::2] + c[0::2, 1::2] + c[1::2, 1::2])
        w = (w[0::2, 0::2] + w[1::2, 0::2] + w[0::2, 1::2] + w[1::2, 1::2])
        k = 1 / np.maximum(w, 1)
        c, w = c * k[..., None], np.minimum(w, 1)
    c, w = pyr[-1]
    col = c / np.maximum(w, 1e-6)[..., None]
    for c, w in pyr[-2::-1]:
        u = np.repeat(np.repeat(col, 2, 0), 2, 1)
        p = np.pad(u, ((1, 1), (1, 1), (0, 0)), mode="edge")
        u = (p[1:-1, 1:-1] * 4 + p[:-2, 1:-1] * 2 + p[2:, 1:-1] * 2 + p[1:-1, :-2] * 2 + p[1:-1, 2:] * 2
             + p[:-2, :-2] + p[2:, 2:] + p[:-2, 2:] + p[2:, :-2]) / 16
        col = np.where(w[..., None] > 0, c / np.maximum(w, 1e-6)[..., None], u)
    return col


def save_rgba(group, name, lab, alpha):
    """Colour with clean alpha; lab and alpha may still be supersampled (colour is averaged by coverage)."""
    a = fin(alpha.astype(F))
    if lab.shape[1] > G.w:
        lab = down(lab * alpha[..., None].astype(F)) / np.maximum(a, 1e-4)[..., None]
    rgb = bleed(lab2srgb(lab), a)
    keep = a[..., None] > 0.5
    rgb = np.where(keep, lab2srgb(lab), rgb)
    out = np.concatenate([to8(rgb, (name, 1)), np.round(sat(a) * 255).astype(np.uint8)[..., None]], -1)
    write(group, name, out)
    return out
