"""Effect sprites, RGBA: painted colour in RGB, coverage in alpha (the Fx shader multiplies the two).

Particles spawn at any roll angle, so puffs and splashes get their shape from folds and thickness with only a hint of light
from above. Colours are pale because the particle system tints them. Nothing touches the border of its cell, and flipbooks
run left to right, top to bottom (frame 0 is the top left cell).
"""
import numpy as np
from scipy.ndimage import gaussian_filter, map_coordinates

import leaves
import swtex as T
from swtex import F, TAU, Buf, arc_spines, canvas, hx, lerp, normal, occlusion, paint, ramp, rng, sat, shift, smooth, streaks

GROUP = "Fx"
WHITE = hx("#FFFFFF")


# ------------------------------------------------------------------ helpers
def save(name, lab, alpha):
    """Keeps the colour wherever there is any paint and carries it outwards beyond that. Inputs may be supersampled."""
    a = T.fin(alpha.astype(F))
    lab = np.broadcast_to(np.asarray(lab, F), alpha.shape + (3,))
    if lab.shape[1] > T.G.w:
        lab = T.down(lab * (alpha[..., None].astype(F) + F(1e-5))) / (a + F(1e-5))[..., None]
    rgb, on = T.lab2srgb(lab), a > 0.012
    rgb = np.where(on[..., None], rgb, T.bleed(rgb, on.astype(F)))
    T.write(GROUP, name, np.concatenate([T.to8(rgb, (name, 1)), np.round(sat(a) * 255).astype(np.uint8)[..., None]], -1))


def grid(w, h=None, ss=1):
    """Cell coordinates -1..1 (x right, y up) of a w x h px picture; the longer side of a wide cell stays in proportion to itself."""
    h = h or w
    return ((np.arange(w * ss, dtype=F) + 0.5) / (w * ss) * 2 - 1)[None, :], -((np.arange(h * ss, dtype=F) + 0.5) / (h * ss) * 2 - 1)[:, None]


def balls(X, Y, x, y, z, r, k=16.0):
    """Smooth union of spheres seen from above: height of the surface (0 outside) and thickness of the whole heap."""
    acc, thick = np.zeros(np.broadcast_shapes(X.shape, Y.shape), F), 0
    for x_, y_, z_, r_ in zip(x, y, z, r):
        h = F(r_) * np.sqrt(np.maximum(1 - ((X - F(x_)) ** 2 + (Y - F(y_)) ** 2) / F(r_ * r_), 0))
        acc += np.where(h > 0, np.exp(F(k) * (F(z_) + h)) - 1, 0)
        thick = thick + h
    return np.log1p(acc) / F(k), thick


def slopes(H, per):
    """d/dx (right) and d/dy (up) of a cell-space height; per = pixels per cell unit."""
    gy, gx = np.gradient(H)
    return gx * F(per), -gy * F(per)


def wrapped(a, u, v):
    """Look up a tileable picture at (u, v) in tiles."""
    h, w = a.shape
    u, v = np.broadcast_arrays(u, v)
    return map_coordinates(a, [np.mod(v, 1) * h, np.mod(u, 1) * w], order=1, mode="grid-wrap").astype(F)


def sheet(cells, cols):
    """Join equally sized cells row by row."""
    return np.concatenate([np.concatenate(cells[i:i + cols], 1) for i in range(0, len(cells), cols)], 0)


def tangent(H):
    gy, gx = np.gradient(gaussian_filter(H, 3))
    return (np.arctan2(gy, gx) + np.pi / 2).astype(F)


# ------------------------------------------------------------------ light
def soft_dot(ss=4):
    canvas(256, ss=ss, tile=False)
    X, Y = grid(256, ss=ss)
    q = sat(1 - (X * X + Y * Y) / 0.94 ** 2)
    save("soft_dot", WHITE, q ** 2 * (0.55 + 0.45 * q ** 3))


def spark(ss=4):
    """A hot ember: small uneven core, short rays, glow."""
    canvas(256, ss=ss, tile=False)
    X, Y = grid(256, ss=ss)
    R, th = np.hypot(X, Y), np.arctan2(Y, X)
    r = rng("spark")
    ray = sum(w * np.exp(-(np.abs(T.wrapd(th - a, TAU)) * (R + 0.05) / 0.030) ** 2) * np.exp(-R / l) for a, w, l in zip(np.arange(7) / 7 * TAU + r.normal(0, 0.24, 7), r.uniform(0.5, 1.0, 7), r.uniform(0.10, 0.24, 7)))
    edge = 0.17 * (1 + 0.10 * np.sin(3 * th + 1) + 0.07 * np.sin(5 * th + 4))
    a = np.maximum(smooth(edge * 1.35, edge * 0.55, R), 0)
    a = 1 - (1 - a) * (1 - 0.85 * sat(ray)) * (1 - 0.55 * np.exp(-(R / 0.30) ** 1.5))
    save("spark", lerp(hx("#FFE2A6"), WHITE, smooth(0.32, 0.10, R)), a * smooth(0.96, 0.62, R))


def star4(ss=4):
    """Four long points, four short ones between them, a round heart."""
    canvas(256, ss=ss, tile=False)
    X, Y = grid(256, ss=ss)
    x, y = np.abs(X), np.abs(Y)
    R = np.hypot(X, Y)

    def points(x, y, reach, fat):
        q = np.sqrt(x / reach) + np.sqrt(y / reach)
        return smooth(1.0, 1.0 - fat, q)
    u, v = np.abs(X + Y) * F(0.7071), np.abs(X - Y) * F(0.7071)
    a = np.maximum(points(x, y, 0.95, 0.30), points(u, v, 0.46, 0.34) * 0.8)
    a = 1 - (1 - a) * (1 - np.exp(-(R / 0.115) ** 2)) * (1 - 0.42 * np.exp(-(R / 0.26) ** 1.4) * smooth(0.95, 0.5, R))
    save("star4", lerp(hx("#FFF1CC"), WHITE, smooth(0.55, 0.12, R)), a)


def ring_soft(ss=3):
    """Ripple: brushy strands round a clear outer edge, a fainter echo inside."""
    canvas(512, ss=ss, tile=False)
    X, Y = grid(512, ss=ss)
    R, th = np.hypot(X, Y), (np.arctan2(Y, X) / TAU).astype(F)
    n = T.fbm(5, 3, seed="ringA", W=512, H=512), T.fbm(4, 4, 0.6, seed="ringB", sx=1, sy=12, W=512, H=512)
    wob = wrapped(n[0], th * 1.0, 0.31 + 0 * R) * 0.012
    q = R + wob
    hair = wrapped(n[1], th * 2, R * 0.9)
    main = smooth(0.915, 0.875, q) * smooth(0.60, 0.865, q) ** 1.6
    echo = smooth(0.655, 0.615, q) * smooth(0.44, 0.60, q) ** 1.6 * 0.42
    a = main * (0.86 + 0.40 * hair) + echo * (0.9 + 0.7 * hair)
    a = a * (0.86 + 0.24 * wrapped(n[0], th * 1.0 + 0.4, 0.77 + 0 * R))
    save("ring_soft", lerp(hx("#DDF3F4"), WHITE, smooth(0.80, 0.88, q)), sat(a))


def firefly(ss=4):
    canvas(256, ss=ss, tile=False)
    X, Y = grid(256, ss=ss)
    R = np.hypot(X, Y)
    lab = ramp(R, [(0.0, "#FFFFF2"), (0.12, "#FFFBC4"), (0.24, "#F6EE7C"), (0.5, "#CFE964"), (1.0, "#9ED45C")])
    a = 1 - (1 - smooth(0.20, 0.06, R)) * (1 - 0.60 * np.exp(-(R / 0.20) ** 1.6)) * (1 - 0.30 * np.exp(-(R / 0.42) ** 2))
    save("firefly", lab, a * smooth(0.95, 0.45, R))


def light_shaft(ss=2):
    """Fades towards both sides and the lower end; a few inner rays."""
    canvas(128, 512, ss=ss, tile=False)
    X, Y = grid(128, 512, ss)
    v = (1 - Y) / 2                                                       # 0 at the top
    x = X / (0.74 + 0.20 * v)
    side = sat(1 - x * x) ** 1.7
    r = rng("shaft")
    rays = sum(w * np.exp(-((x - c) / s) ** 2) for c, s, w in zip(r.uniform(-0.6, 0.6, 7), r.uniform(0.05, 0.20, 7), r.uniform(0.3, 1, 7)))
    a = side * (0.52 + 0.40 * np.minimum(rays, 1.2)) * smooth(0.0, 0.10, v) * (1 - smooth(0.10, 0.985, v)) ** 1.15
    save("light_shaft", ramp(v, [(0, "#FFF9E6"), (1, "#FFEDBE")]) + 0 * x[..., None], a)


def wind_streak(ss=4):
    """A few strands of drawn air that swell and thin out along U."""
    canvas(256, 64, ss=ss, tile=False)
    b = Buf()
    r = rng("streak")
    s = np.linspace(0, 1, 25)
    y0, amp, ph, x0, x1, w, z = (np.array(q, float) for q in zip((30, 7, 0.2, 8, 246, 4.6, 5), (19, 6, 0.6, 40, 214, 2.8, 4), (41, 7, -0.2, 62, 250, 3.0, 3), (50, 5, 0.3, 24, 168, 1.7, 2), (11, 4, 1.0, 92, 236, 1.6, 1), (35, 6, 0.9, 118, 250, 1.6, 6)))
    P = np.stack([x0[:, None] + (x1 - x0)[:, None] * s, y0[:, None] + amp[:, None] * np.sin(ph[:, None] + s * 3.3) * (0.5 + 0.5 * s)], -1)
    prof = np.sin(np.pi * s ** 0.72) ** 1.3
    b.ribbons(P, w[:, None] * prof[None] + 0.25, z, cut=None, w=w)
    a = np.where(b.hit, (1 - np.abs(b.t) ** 1.5) * np.sin(np.pi * np.clip(b.s, 0, 1) ** 0.72) ** 0.7 * (0.92 + 0.9 * streaks(b.id, b.s, b.t, 1)) * (0.50 + 0.12 * b.at("w")), 0).astype(F)
    a = sat(gaussian_filter(a, 0.8 * ss) + 0.30 * gaussian_filter(a, 4.5 * ss))
    x = T.G.x / 256
    save("wind_streak", WHITE, a * smooth(0, 0.08, x) * smooth(1, 0.92, x) * smooth(0, 8, T.G.y) * smooth(64, 56, T.G.y))


# ------------------------------------------------------------------ puffs
PUFF = [(0.0, "#8F8DA8"), (0.25, "#B3B0C2"), (0.50, "#D9D5DB"), (0.72, "#F3EEEA"), (0.88, "#FFFCF6"), (1.0, "#FFFFFF")]


def billow(X, Y, x, y, z, r, k):
    """Heap of soft lobes: height with creases between the lobes, and a smooth density for the outline."""
    top, dens = np.zeros(np.broadcast_shapes(X.shape, Y.shape), F), 0
    for x_, y_, z_, r_ in zip(x, y, z, r):
        q = ((X - F(x_)) ** 2 + (Y - F(y_)) ** 2) / F(r_ * r_)
        g = np.exp(-q * F(1.15))
        top += np.exp(F(k) * (F(z_) + F(r_) * g) * np.minimum(g * 3, 1)) - 1
        dens = dens + g * g
    return np.log1p(top) / F(k), dens


def puff_colour(H, per, size=1.0, lift=0.0, light=0.24, crease=1.0):
    """Painted value of a heap of lobes: cool dark creases, light crowns, a little more light from above. size: lobe scale."""
    gx, gy = slopes(gaussian_filter(H, per * 0.010), per)
    m = 1 / np.sqrt(1 + 0.8 * (gx * gx + gy * gy))
    fold = sum(w * np.maximum(gaussian_filter(H, per * q * size) - H, 0) / (q * size) for q, w in ((0.03, 0.35), (0.07, 0.50), (0.15, 0.40)))
    crown = sum(w * np.maximum(H - gaussian_filter(H, per * q * size), 0) / (q * size) for q, w in ((0.05, 0.25), (0.14, 0.35)))
    v = 0.64 + lift - light * gy * m + 0.55 * crown - 1.25 * crease * fold
    return ramp(v, PUFF)


def lobes(r, rows, limit=0.74, squash=0.12, way=0.0):
    """rows: (count, inner, outer, smallest, largest, height). Every lobe touches the heap."""
    out = [[], [], [], []]
    for n, lo, hi, r0, r1, z in rows:
        a = (np.arange(n) + r.normal(0, 0.30, n)) / n * TAU + r.random() * TAU
        s = r.uniform(r0, r1, n)
        q = np.minimum(r.uniform(lo, hi, n) * (1 + squash * np.cos(2 * (a - way))), limit - s * 0.8)
        for k, v in zip(out, (np.cos(a) * q, np.sin(a) * q, z * (1 - q) + r.uniform(0, 0.06, n), s)):
            k.append(v)
    return [np.concatenate(k) for k in out]


def dust_atlas(ss=2):
    """Four puffs of dust. Alpha is how much dust there is, not an outline: thickest off the middle, thin for a long way and torn into wisps.
    The shader lets the thin parts go first while a puff ages."""
    cells = []
    for c in range(4):
        r = rng("dust", c, 9)
        X, Y = grid(256, ss=ss)
        n = [T.fbm(f, 5, 0.55, seed=("dustn", c, i), W=256 * ss, H=256 * ss) for i, f in enumerate((2, 2, 3, 7))]
        x, y = X + 0.30 * n[0], Y + 0.30 * n[1]
        D = 0
        for k in range(8):
            a, q = k * 2.399963 + r.normal(0, 0.4), 0.42 * np.sqrt((k + 0.4) / 8)
            D = D + r.uniform(0.55, 1.0) * np.exp(-((x - F(np.cos(a) * q)) ** 2 + (y - F(np.sin(a) * q)) ** 2) / F(r.uniform(0.17, 0.27) ** 2))
        D = D / np.percentile(D, 99.5)
        R = np.hypot(X, Y)
        body = sat(D * (0.86 + 0.75 * n[2] + 0.38 * n[3]))
        a = body ** 1.25 * smooth(0.97, 0.42, R)
        gx, gy = slopes(gaussian_filter(D, 9 * ss), 128 * ss)
        light = 0.80 - 0.055 * gy / np.sqrt(1 + 0.05 * (gx * gx + gy * gy)) + 0.10 * n[2] + 0.07 * n[3]
        cells.append((ramp(light, PUFF), a.astype(F)))
    lab, a = (T.down(sheet([q[i] for q in cells], 2), ss) for i in range(2))
    canvas(512, ss=1, tile=False)
    save("dust_atlas", lab, np.clip(a, 0, 0.92))


def foam_patch(ss=2):
    """Four patches of sea foam seen from above. The alpha is not cover but how long a spot lasts: holes open where it is low, threads stay last."""
    from scipy.spatial import cKDTree
    cells = []
    n = 256 * ss
    for c in range(4):
        r = rng("foam", c, 5)
        X, Y = grid(256, ss=ss)
        q = [T.fbm(f, 5, 0.55, seed=("foamn", c, i), W=n, H=n) for i, f in enumerate((2, 3, 5, 4, 9))]
        x, y = X + 0.10 * q[1] + 0.03 * q[4], Y + 0.10 * q[2] - 0.03 * q[4]
        at = np.stack(np.broadcast_arrays(x, y), -1).reshape(-1, 2)
        f = 1.0
        for count, wide, power in ((75, 0.215, 0.85), (400, 0.095, 0.62)):       # large holes and small ones between them
            d, _ = cKDTree(r.uniform(-1.2, 1.2, (count, 2))).query(at)
            f = f * (1.0 - power + power * sat(d.reshape(n, n) / wide) ** 0.75)
        R = np.hypot(X * (1.0 + 0.18 * (c % 2)), Y * (1.18 - 0.18 * (c % 2))) + 0.22 * q[0]
        f = 1.22 * f * sat(1.10 - 1.05 * np.abs(R) ** 1.8) + 0.14 * q[3]
        cells.append((sat(f) * smooth(0.99, 0.80, np.hypot(X, Y))).astype(F))
    a = T.down(sheet(cells, 2), ss)
    canvas(512, ss=1, tile=False)
    save("foam_patch", WHITE, sat(a))


def spray_atlas(ss=2):
    """Four throws of fine white spray, from the foot of the picture upward: thousands of small drops on their arcs, thick at the start and torn at the end."""
    cells = []
    n = 256 * ss
    for c in range(4):
        r = rng("spray", c, 5)
        img, soft = np.zeros((n, n), F), np.zeros((n, n), F)
        wide = (0.52, 0.80, 0.42, 0.66)[c]
        fingers = r.normal(0, wide, 9)                                      # water leaves in ropes, not evenly
        k = 5200
        a = np.where(r.random(k) < 0.84, fingers[r.integers(0, 9, k)] + r.normal(0, 0.045, k), r.normal(0, wide, k))
        v = (0.35 + 0.65 * r.random(k) ** 0.8) * (1 - 0.30 * np.abs(a)) * 2.02
        t = r.random(k) ** 0.85
        x = np.sin(a) * v * t * 0.98
        y = -0.78 + np.cos(a) * v * t * 1.32 - 1.18 * t * t
        d = np.clip(t, 0, 1)
        rad = (0.008 + 0.030 * r.random(k) ** 5) * (1.25 - 0.50 * d)
        power = (1.0 - 0.35 * d) * r.uniform(0.55, 1.0, k)
        px, py = (x * 0.5 + 0.5) * n, (0.5 - y * 0.5) * n
        for i in range(k):
            q = max(rad[i] * n * 0.5, 0.8)
            w = int(q * 2.6) + 1
            x0, y0 = int(px[i]), int(py[i])
            if x0 - w < 0 or y0 - w < 0 or x0 + w >= n or y0 + w >= n:
                continue
            yy, xx = np.mgrid[y0 - w: y0 + w + 1, x0 - w: x0 + w + 1]
            g = np.exp(-(((xx - px[i]) ** 2 + (yy - py[i]) ** 2) / (q * q)))
            img[y0 - w: y0 + w + 1, x0 - w: x0 + w + 1] = np.maximum(img[y0 - w: y0 + w + 1, x0 - w: x0 + w + 1], g * power[i])
            soft[y0, x0] += power[i]
        mist = T.blur(soft, 9 * ss) * 26 + T.blur(soft, 3.2 * ss) * 16
        X, Y = grid(256, ss=ss)
        foot = smooth(0.0, 0.42, Y + 0.95 - 0.30 * X * X + 0.10 * T.fbm(3, 3, seed=("sprayn", c), W=n, H=n))   # no straight line where it leaves the water
        edge = smooth(0.99, 0.80, np.maximum(np.abs(X), np.abs(Y))) * foot
        cells.append((sat(np.maximum(img, 0.92 * mist / (0.8 + mist))) * edge).astype(F))
    a = T.down(sheet(cells, 2), ss)
    canvas(512, ss=1, tile=False)
    save("spray_atlas", WHITE, sat(a))


def smoke_atlas(ss=3):
    """One dense puff that rolls outwards, grows, tears open and thins out over 16 frames."""
    r = rng("smoke", 4)
    X, Y = grid(128, ss=ss)
    per = 64 * ss
    k = 40
    a = np.arange(k) * 2.399963 + r.normal(0, 0.25, k)
    d = np.sqrt((np.arange(k) + 0.6) / k)
    turn, size, z = r.uniform(0.3, 1.1, k) * r.choice([-1, 1], k), np.exp(r.normal(0, 0.15, k)), r.uniform(0, 0.20, k)
    swell, ph = r.uniform(0.06, 0.16, k), r.random(k) * TAU               # lobes well up one after the other: the rolling
    N = [T.fbm(3, 4, 0.55, seed=("smoke", i), W=256, H=256) for i in range(4)]
    cells = []
    for i in range(16):
        t = i / 15
        g = 1 - (1 - t) ** 1.7
        R = 0.34 + 0.44 * g
        ang = a + turn * g * (0.4 + 0.6 * d)
        rad = R * (0.50 - 0.20 * d) * size * (1 + swell * np.sin(ph + 7.5 * t))
        q = np.minimum(d * R * 0.86, 0.80 - rad * 0.8)
        amp = 0.020 + 0.060 * t
        dx = wrapped(N[0], X * 0.50 + 0.10 * t, Y * 0.50 - 0.16 * t) * amp
        dy = wrapped(N[1], X * 0.50 - 0.13 * t, Y * 0.50 - 0.10 * t) * amp
        H, D = billow(X + dx, Y + dy, np.cos(ang) * q, np.sin(ang) * q, (z * 1.5 + 0.22 * (1 - d)) * R, rad, k=19 / R)
        n = wrapped(N[2], X * 0.55 - 0.05 * t, Y * 0.55 - 0.22 * t) * 0.62 + wrapped(N[3], X * 1.30, Y * 1.30 - 0.35 * t) * 0.38
        body = sat(D / np.percentile(D, 99.0) * (1.02 + 0.62 * n)) ** (1.15 + 0.35 * t)                 # thick in the middle, thin for a long way
        tear = smooth(0.30, 1.0, t)
        al = body * (1 - tear + tear * smooth(-0.10 + 0.42 * tear, 0.40 + 0.42 * tear, 0.42 + 0.95 * n + 0.10 * D))
        al = al * (0.96 - 0.74 * t ** 1.8) * smooth(0.965, 0.80, np.hypot(X, Y))
        cells.append((puff_colour(H, per, size=0.35 + 0.6 * R, lift=0.02 + 0.10 * t, light=0.26, crease=1.15 - 0.45 * t), sat(al), H))
    lab, al, H = (T.down(sheet([q[i] for q in cells], 4), ss) for i in range(3))
    canvas(512, ss=1, tile=False)
    lab = paint(lab, tangent(H), 13, 4.5, cover=1.8, seed=12, jl=0.009, jc=0.002, edge=0.12, amount=0.6)
    save("smoke_atlas", lab, al)


# ------------------------------------------------------------------ flame
FLAME = [(0.0, "#C2302C"), (0.10, "#E04A29"), (0.20, "#F5752A"), (0.34, "#FF9E34"), (0.36, "#FFB23F"), (0.52, "#FFD25A"), (0.56, "#FFE07A"), (0.74, "#FFF2B0"), (1.0, "#FFFDEC")]


def flame_atlas(ss=4):
    """Several tongues from one root. Frame 16 runs into frame 0: the bending noise climbs by whole tiles and every
    tongue breathes a whole number of times during the loop."""
    X, Y = grid(128, ss=ss)
    V = (Y + 1) / 2
    N = [T.fbm(3, 3, 0.45, seed=("flame", i), W=256, H=256) for i in range(3)]
    base = 0.045
    v = np.clip((V - base) / 0.92, 0, 1)
    #         side, height, half width, breaths per loop, phase
    tongues = ((0.00, 0.95, 0.30, 1, 0.00), (-0.27, 0.66, 0.21, 2, 0.35), (0.29, 0.72, 0.22, 2, 0.80), (-0.45, 0.42, 0.15, 3, 0.10), (0.47, 0.40, 0.15, 3, 0.55), (0.10, 0.80, 0.22, 2, 0.15))
    cells = []
    for i in range(16):
        t = i / 16
        slow = wrapped(N[0], X * 0.22 + 0.2, V * 0.55 - t)
        quick = wrapped(N[1], X * 0.50 + 0.7, V * 1.00 - 2 * t)
        fine = wrapped(N[2], X * 1.00, V * 1.60 - 3 * t)
        x = X + (0.55 * slow + 0.20 * quick + 0.05 * fine) * v ** 0.9
        foot = np.sqrt(np.maximum(1 - (1 - np.minimum(v / 0.17, 1)) ** 2, 0))
        soft = 0
        for sx, h, w, beats, ph in tongues:
            tall = h * (1 + 0.13 * np.sin(TAU * (beats * t + ph)))
            q = v / tall
            lean = sx * smooth(-0.05, 0.42, v) * (1 - 0.35 * smooth(0.35, 1.0, q))
            half = w * (0.62 + 0.38 * smooth(0.0, 0.34, q)) * foot * sat(1 - q) ** 0.82 * 1.22 + 1e-3
            soft = soft + np.exp(9.0 * np.where(q < 1, 1 - np.abs(x - lean) / half, -3).clip(-3, 1))
        d, loose = np.log(soft) / 9.0, -1
        for k in range(2):                                                # licks that come loose and burn up on the way
            p = (t + k / 2 + 0.1) % 1
            cx, cy, sz = (0.19, -0.17)[k] * (1 + 0.5 * p), 0.56 + 0.38 * p, 0.115 * np.sin(np.pi * p) ** 0.8 + 1e-3
            yy = np.clip((V - cy) / sz, -1.5, 1.5)
            loose = np.maximum(loose, 1 - np.hypot((x - cx) / (sz * 0.62 * (1.0 - 0.55 * yy)), yy))
        d = np.where(v > 0, np.maximum(d, loose * (loose > 0) - (loose <= 0)), -1)
        heat = d * 0.98 - 0.50 * smooth(0.15, 1.0, v) + 0.10 * fine + 0.06 + 0.26 * (loose > 0)
        cells.append((ramp(heat, FLAME), smooth(0.0, 0.10, d) * smooth(0.99, 0.94, np.abs(X)) * smooth(0.995, 0.965, V) * smooth(0.012, 0.03, V)))
    lab, a = (T.down(sheet([q[i] for q in cells], 4), ss) for i in range(2))
    canvas(512, ss=1, tile=False)
    save("flame_atlas", lab, a)


# ------------------------------------------------------------------ water
def liquid(H, per, thin=0.52, rim=0.10, gloss=1.0, lift=0.0):
    """Clear water: bright rim, see-through body, crisp window highlight and a crescent of light on the far side."""
    on = smooth(0.0, 0.020, H)
    gx, gy = slopes(gaussian_filter(H, per * 0.010), per)
    m = 1 / np.sqrt(1 + gx * gx + gy * gy)
    nx, ny = -gx * m, -gy * m
    edge = smooth(rim, 0.0, H)
    flat = np.maximum(nx * -0.42 + ny * 0.56 + m * 0.71, 0)
    spot = smooth(0.962, 0.984, flat) * gloss
    under = smooth(0.10, 0.95, nx * 0.50 - ny * 0.80) * smooth(0.10, 0.62, 1 - m)
    v = 0.40 + lift + 0.42 * edge - 0.10 * ny + 0.46 * under + 0.7 * spot + 0.10 * (1 - m)
    lab = ramp(v, [(0.0, "#5FA6C4"), (0.35, "#98CFE2"), (0.6, "#C8E9F2"), (0.85, "#F1FBFE"), (1.0, "#FFFFFF")])
    return lab, on * sat(thin + (1 - thin) * edge + 0.36 * under + spot)


def droplet(ss=4):
    """A plump bead, nearly round, so it still reads when the particle system stretches it along its path."""
    canvas(256, ss=ss, tile=False)
    X, Y = grid(256, ss=ss)
    H = 0.80 * np.sqrt(sat(1 - (X / (0.74 - 0.07 * Y)) ** 2 - (Y / 0.80) ** 2))
    lab, a = liquid(H, 128 * ss, thin=0.58, rim=0.34)
    save("droplet", lab, a)


def splash_atlas(ss=2):
    """Crown from above, fan, chunky burst, sideways sweep. Drawn as strings of beads that melt together."""
    cells = []
    X, Y = grid(256, ss=ss)
    plan = (dict(n=12, spread=TAU, mid=0.0, r0=0.36, r1=0.80, fat=0.074, at=(0, 0), ring=34, body=(0.022, 0.090)),
            dict(n=8, spread=2.3, mid=np.pi / 2, r0=0.12, r1=1.42, fat=0.092, at=(0, -0.62), ring=16, body=(0.05, 0.145)),
            dict(n=13, spread=TAU, mid=0.4, r0=0.14, r1=0.80, fat=0.100, at=(0, 0), ring=16, body=(0.05, 0.150)),
            dict(n=9, spread=3.5, mid=0.35, r0=0.14, r1=1.12, fat=0.088, at=(-0.34, -0.12), ring=18, body=(0.05, 0.150)))
    for c, p in enumerate(plan):
        r = rng("splash", c, 7)
        out = [[], [], [], []]

        def put(x, y, z, rad):
            for q, v in zip(out, np.broadcast_arrays(x, y, z, rad)):
                q.append(np.atleast_1d(v).astype(float))
        n, (ox, oy) = p["n"], p["at"]
        full = p["spread"] > 6
        a = p["mid"] + ((np.arange(n) + 0.5) / n - 0.5) * p["spread"] + r.normal(0, 0.16, n)
        for j in range(n):
            far = p["r1"] * r.uniform(0.52, 1.0) * (1 if full else 1 - 0.36 * abs((a[j] - p["mid"]) / p["spread"] * 2) ** 1.5)
            fat = p["fat"] * r.uniform(0.75, 1.25)
            bead = 0.58 * (r.random() < (0.6, 0.5, 0.3, 0.4)[c])                              # some fingers end in a drop, some in a point
            s, q, th, xs, ys, rs = 0.0, p["r0"], a[j], [], [], []
            bend = r.normal(0, 0.55)
            x_, y_ = ox + np.cos(th) * q, oy + np.sin(th) * q
            while s < 1:
                rad = fat * ((1 - 0.80 * s ** 0.75) + bead * np.exp(-((s - 0.95) / 0.09) ** 2))
                xs.append(x_); ys.append(y_); rs.append(rad)
                step = max(rad * 0.42, 0.006)
                th += bend * step / (far - p["r0"] + 0.05)
                x_, y_ = x_ + np.cos(th) * step, y_ + np.sin(th) * step
                s += step / max(far - p["r0"], 0.05)
            put(np.array(xs), np.array(ys), 0.02, np.array(rs))
            for g in range(r.integers(1, 4)):                             # drops that have left the finger
                e = 0.07 + 0.085 * g + r.random() * 0.03
                w = th + r.normal(0, 0.25)
                put(x_ + np.cos(w) * e, y_ + np.sin(w) * e, 0.0, fat * r.uniform(0.22, 0.46))
        m = p["ring"]                                                      # the sheet the fingers grow from
        b = np.arange(m) / m * TAU if full else p["mid"] + (r.random(m) - 0.5) * p["spread"]
        q = r.normal(p["r0"], p["body"][0], m) * (1 if c == 0 else r.uniform(0.2, 1.1, m))
        put(ox + np.cos(b) * q, oy + np.sin(b) * q, r.uniform(0, 0.06, m), p["body"][1] * r.uniform(0.75, 1.15, m))
        x, y, z, rad = (np.concatenate(q) for q in out)
        ok = np.maximum(np.abs(x), np.abs(y)) + rad < 0.95
        x, y, z, rad = (q[ok] for q in (x, y, z, rad))
        wob = [T.fbm(4, 3, seed=("splash", c, i), W=256 * ss, H=256 * ss) * 0.016 for i in range(2)]
        H, _ = balls(X + wob[0], Y + wob[1], x, y, z, rad, k=30)
        lab, al = liquid(H, 128 * ss, thin=0.62, rim=0.075, lift=0.16)
        # a thin film hangs in bows between neighbouring fingers: wherever the blurred shape is still dense
        web = gaussian_filter(al, 128 * ss * 0.060)
        rim = smooth(0.52, 0.36, web)
        comb = 0.5 + 0.5 * wrapped(T.fbm(5, 3, 0.6, seed=("film", c), sx=5, sy=1, W=256, H=256), np.arctan2(Y - oy, X - ox) / 2.2, np.hypot(X - ox, Y - oy) * 0.35)
        film = smooth(0.335, 0.385, web) * (0.24 + 0.24 * comb + 0.40 * rim)
        cover = al + film * (1 - al)
        lab = lerp(ramp(0.60 + 0.28 * comb + 0.3 * rim, [(0.0, "#8CC8DC"), (0.6, "#D4EFF6"), (1.0, "#FFFFFF")]), lab, al / np.maximum(cover, 1e-4))
        cells.append((lab, cover))
    lab, a = (sheet([q[i] for q in cells], 2) for i in range(2))
    canvas(512, ss=ss, tile=False)
    save("splash_atlas", lab, a)


# ------------------------------------------------------------------ snow
def snowflake_atlas(ss=4):
    """Four six-armed crystals, chunky enough to read when small."""
    X, Y = grid(256, ss=ss)
    R, th = np.hypot(X, Y), np.arctan2(Y, X) + np.pi / 6
    a = np.abs(np.mod(th + np.pi / 6, np.pi / 3) - np.pi / 6)
    x, y = R * np.cos(a), R * np.sin(a)                                    # folded: one half arm lies along +x

    def bar(x0, y0, x1, y1, w0, w1):
        dx, dy = x1 - x0, y1 - y0
        t = sat(((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy))
        return np.hypot(x - x0 - dx * t, y - y0 - dy * t) - (w0 + (w1 - w0) * t)

    def twig(at, l, w):
        return bar(at, 0, at + l * 0.5, l * 0.866, w, w * 0.62)

    def plate(rad, at=0.0):                                                # hexagon with corners on the arms
        return (np.abs(x - at) * 0.866 + np.abs(y) * 0.5 - rad * 0.866) if at else (x * 0.866 + y * 0.5 - rad * 0.866)
    ridge = lambda d, at, w: np.exp(-((d - at) / w) ** 2)
    designs = (
        [bar(0, 0, 0.86, 0, 0.052, 0.040), twig(0.30, 0.20, 0.040), twig(0.48, 0.27, 0.040), twig(0.66, 0.17, 0.036), plate(0.20)],
        [plate(0.42), bar(0, 0, 0.84, 0, 0.056, 0.046), plate(0.15, 0.76), twig(0.52, 0.15, 0.040)],
        [bar(0, 0, 0.87, 0, 0.046, 0.034)] + [twig(p, l, 0.031) for p, l in ((0.20, 0.13), (0.32, 0.24), (0.44, 0.30), (0.56, 0.24), (0.68, 0.16), (0.78, 0.08))],
        [bar(0, 0, 0.80, 0, 0.060, 0.060), twig(0.44, 0.24, 0.054), bar(0.82, 0, 0.83, 0, 0.088, 0.088), plate(0.27)],
    )
    cells = []
    for i, parts in enumerate(designs):
        d = np.min(np.stack([np.broadcast_to(p, R.shape) for p in parts]), 0)
        light = 0.55 + 0.45 * smooth(0.0, -0.045, d) - 0.22 * ridge(np.abs(y), 0.0, 0.010) * (x > 0.05) + 0.16 * Y / (R + 0.2)
        light = light - 0.18 * ridge(R, 0.13, 0.014)
        lab = ramp(light, [(0.0, "#8FB6DC"), (0.45, "#C3DCF2"), (0.8, "#F0F7FD"), (1.0, "#FFFFFF")])
        solid = smooth(0.008, -0.008, d)
        halo = 0.28 * np.exp(-np.maximum(d, 0) / 0.040) * smooth(0.97, 0.80, R)
        cells.append((lab, np.maximum(solid * 0.97, halo)))
    lab, al = (sheet([q[i] for q in cells], 2) for i in range(2))
    canvas(512, ss=ss, tile=False)
    save("snowflake_atlas", lab, al)


# ------------------------------------------------------------------ things that drift on the wind
def card(name, lab, z, hit, ang, stroke=(22, 6), amount=0.4, shade=0.24, up=0.07, ao_r=((2, 0.6), (8, 1.0), (20, 0.7)), strength=0.6):
    """Cut-out sprite: creases a little darker, soft light from above, brush finish."""
    n = normal(T.blur(np.where(hit, z, 0).astype(F), 1.2), strength, limit=1.0)
    ao = occlusion(np.where(hit, z, z[hit].min()).astype(F), ao_r, 0.4)
    lab = shift(lab, dl=up * n[..., 1] - shade * (1 - ao))
    hf = hit.astype(F)
    a = T.down(hf)
    col = T.down(lab * hf[..., None]) / np.maximum(a, 1e-4)[..., None]
    col = T.bleed(col, (a > 0.4).astype(F))
    an = 0.5 * np.arctan2(T.down((np.sin(2 * ang) * hf).astype(F)), T.down((np.cos(2 * ang) * hf).astype(F)))
    col = paint(col, an.astype(F), stroke[0], stroke[1], cover=2.0, seed=sum(map(ord, name)), jl=0.014, jc=0.005, amount=amount, edge=0.055)
    save(name, col, a)


LEAF = {"green": ("beech", ("#2F5A2C", "#568A35", "#86B348", "#B4D163", "#E0EE9A")), "gold": ("birch", ("#8A5A17", "#C98A20", "#EDB535", "#FAD564", "#FFF0AE")),
        "red": ("maple", ("#6E1D1F", "#A9322A", "#D9532F", "#F2814A", "#FFC08A")), "brown": ("oak", ("#46301F", "#74502F", "#A07442", "#C79C63", "#EBCF9B"))}


def leaf_fall_atlas(ss=3):
    canvas(512, ss=ss, tile=False)
    b = Buf()
    r = rng("leaffall")
    #        cell centre, angle, size, sideways bend, roll
    spot = {"green": (120, 134, -0.95, 196, 0.35, 0.10), "gold": (382, 126, -2.25, 186, -0.30, 0.05), "red": (140, 384, -1.25, 150, 0.12, 0.04), "brown": (383, 388, -2.35, 204, 0.32, 0.06)}
    kinds = {}
    for k, (name, (kind, _)) in enumerate(LEAF.items()):
        x, y, a, size, bend, roll = spot[name]
        am, back = a + bend / 2, 0.42 if kind != "maple" else 0.22
        leaves.stamp(b, kind, np.array([x - np.cos(am) * size * back]), np.array([y - np.sin(am) * size * back]), a, size, 1.0, r, bend=bend, roll=np.array([roll]), fold=0.07, curl=-0.5, lift=5.0, thick=0.026,
                     stalk=0.20 if kind != "maple" else 0.42, stalk_w=0.016, tag=k, val=0.0, hue=0.0, layer=1)
        kinds[k] = kind
    f = leaves.paint_field(b, kinds)
    z = np.where(b.hit, b.z + leaves.relief(b, f), 0)
    s, t, q = b.s, b.t, np.minimum(f["q"], 1)
    blot = T.fbm(6, 4, 0.55, seed="leafblot")
    v = 0.50 + 0.10 * (s - 0.45) + 0.055 * f["side"] + 0.17 * f["rib"] + 0.085 * f["vein"] + 0.06 * (f["bulge"] - 0.6) - 0.06 * smooth(0.6, 0.95, q) + 0.08 * smooth(0.94, 1, q) + 0.16 * streaks(b.id, s, t * 2, 3) + 0.10 * blot
    lab = np.zeros(z.shape + (3,), F)
    tag = b.at("tag", -1)
    for k, (kind, cols) in enumerate(LEAF.values()):
        lab = np.where((tag == k)[..., None], ramp(v, list(zip((0, 0.25, 0.5, 0.75, 1), cols))), lab)
    # autumn: warmer rims, a few spots
    warm = smooth(0.35, 1.0, q) * (tag > 0)
    lab = shift(lab, da=0.022 * warm, dl=-0.02 * warm)
    spots = smooth(0.42, 0.50, T.fbm(22, 2, seed="leafspots")) * (tag > 0) * (q < 0.9)
    lab = shift(lab, dl=-0.10 * spots, da=0.012 * spots)
    card("leaf_fall_atlas", lab, z, b.hit, b.at("ang") + b.at("bend") * s, amount=0.45)


def petal_atlas(ss=3):
    from flowers import Kit
    canvas(512, ss=ss, tile=False)
    k = Kit()
    k.r = rng("petals")
    UP = -np.pi / 2
    for cell, dx, dy, a, L, w, c, kw in (
            (0, -6, 96, UP + 0.08, 196, 0.40, ("#F49CB8", "#FBC6D6", "#FFEAF0"), dict(belly=0.66, blunt=0.42, notch=0.12, bend=0.10)),
            (1, 40, 92, UP - 0.42, 200, 0.33, ("#F7D9E0", "#FFF4F4", "#FFFFFF"), dict(belly=0.64, blunt=0.46, notch=0.07, bend=0.22)),
            (4, -44, 90, UP + 0.50, 200, 0.29, ("#E46F9A", "#F39DBC", "#FBC9DA"), dict(belly=0.60, blunt=0.52, notch=0.04, bend=-0.30)),
            (5, 6, 94, UP - 0.05, 190, 0.45, ("#F8C9D2", "#FFE9E6", "#FFFAF4"), dict(belly=0.68, blunt=0.40, notch=0.05, bend=-0.08, frill=0.012))):
        k.cell(cell)
        k.petal(dx, dy, a, L, w, c, 0, cup=1.0, pleat=0.9, npleat=3, streak=0.13, edge=0.05, tone=0.0, rib=0.03, **kw)
    lab, z, hit, ang = k.render()
    card("petal_atlas", lab, z, hit, ang, amount=0.35, shade=0.10, up=0.0)


def feather(ss=3):
    """Curved vane of overlapping barbs with a few splits, down at the foot, a pale quill."""
    canvas(512, ss=ss, tile=False)
    b = Buf()
    r = rng("feather")
    M = 41
    sp = arc_spines(176.0, 492.0, -np.pi / 2 - 0.02, 482.0, 0.78, M)[0]
    s = np.linspace(0, 1, M)
    d = np.gradient(sp, axis=0)
    head = np.arctan2(d[:, 1], d[:, 0])
    n = 150
    for sd in (-1, 1):
        u = np.linspace(0.23, 0.985, n) + r.normal(0, 0.0015, n)
        px, py, h = (np.interp(u, s, q) for q in (sp[:, 0], sp[:, 1], head))
        wide = (92 if sd < 0 else 74) * np.sin(np.pi * ((u - 0.20) / 0.80) ** 0.82) ** 0.50 + 9
        # barbs clump: the vane is split in a few places
        clump = np.interp(u, np.linspace(0, 1, 15), r.normal(0, 0.05, 15))
        split = np.zeros(n)
        for at in ((0.40, 0.71) if sd < 0 else (0.55,)):
            split += np.sign(u - at) * 0.13 * np.exp(-np.abs(u - at) / 0.035)
        a = h + sd * (0.98 - 0.42 * u) + clump - sd * split
        L = wide * np.exp(r.normal(0, 0.018, n)) / 0.80
        Q = arc_spines(px, py, a, L, -sd * (0.55 + 0.1 * r.normal(0, 1, n)), 9)
        w = np.linspace(1, 0.42, 9)
        b.ribbons(Q, (2.7 * np.ones(n))[:, None] * w[None], 2 + (u if sd < 0 else u + 0.002) * 3, arch=1.0, tag=0, val=r.normal(0, 1, n), at=u, ang=a, side=sd)
    m = 74                                                                  # down
    u = r.uniform(0.13, 0.32, m)
    sd = r.choice([-1.0, 1.0], m)
    px, py, h = (np.interp(u, s, q) for q in (sp[:, 0], sp[:, 1], head))
    a = h + sd * r.uniform(0.7, 1.75, m)
    Q = arc_spines(px, py, a, r.uniform(34, 74, m) * smooth(0.08, 0.20, u), r.normal(0, 1.3, m), 9)
    b.ribbons(Q, np.linspace(1.7, 0.7, 9)[None] * np.ones((m, 1)), 1 + r.random(m), arch=0.8, tag=1, val=r.normal(0, 1, m), at=u, ang=a, side=sd)
    w = np.interp(s, (0, 0.2, 1), (3.6, 3.2, 0.8))
    b.ribbons(sp[None], w[None], 9.0, arch=2.5, tag=2, val=0, at=0.5, ang=-1.2, side=0)
    tag, at = b.at("tag", -1), b.at("at")
    v = 0.70 + 0.035 * b.at("val") + 0.10 * (b.s - 0.4) + 0.20 * streaks(b.id, b.s, b.t, 2) - 0.05 * (b.at("side") > 0)
    band = np.interp(at, (0, 0.52, 0.60, 0.68, 0.80, 0.86, 1), (0, 0, 0.6, 0.15, 0.2, 0.8, 1))
    v = v - 0.20 * band * smooth(0.1, 0.8, b.s)
    lab = ramp(v, [(0.0, "#6B6675"), (0.3, "#A8A2A8"), (0.55, "#D9D2CC"), (0.8, "#F8F3EA"), (1.0, "#FFFFFF")])
    lab = np.where((tag == 1)[..., None], ramp(0.82 + 0.05 * b.at("val"), [(0, "#BDB6B4"), (1, "#FFFFFF")]), lab)
    lab = np.where((tag == 2)[..., None], ramp(0.5 + 0.5 * (1 - b.t ** 2), [(0, "#A58F74"), (1, "#FFF6E2")]), lab)
    card("feather", lab, np.where(b.hit, b.z, 0), b.hit, b.at("ang"), stroke=(18, 4), amount=0.25, shade=0.30, up=0.05, ao_r=((2, 0.7), (6, 1.0)))


def seed_fluff(ss=4):
    """One dandelion seed under its parachute."""
    canvas(256, ss=ss, tile=False)
    b = Buf()
    r = rng("fluff")
    hub = np.array([126.0, 118.0])
    stalk = np.array([[132, 226], [130, 200], [127, 170], [126, 144], hub], float)
    for layer, (n, lo, hi, L, z) in enumerate(((31, -1.70, 1.70, 100, 1.0), (21, -1.25, 1.25, 95, 3.0))):
        a = np.linspace(lo, hi, n) + r.normal(0, 0.035, n) - np.pi / 2
        ln = L * (1 - 0.07 * np.abs(a + np.pi / 2)) * np.exp(r.normal(0, 0.05, n))
        Q = arc_spines(np.full(n, hub[0]), np.full(n, hub[1]), a, ln, np.sign(a + np.pi / 2) * r.uniform(0.05, 0.40, n), 17)
        b.ribbons(Q, np.linspace(0.95, 0.50, 17)[None] * np.ones((n, 1)), z + r.random(n), arch=0.5, tag=0, val=r.normal(0, 1, n) + 1.0 * layer, ang=a)
        m = 26                                                              # short hairs that lie close to their thread
        i, j = np.repeat(np.arange(n), m), np.tile(np.arange(m), n)
        s = 0.40 + 0.60 * (j + r.random(n * m)) / m
        q = s * 16
        k = np.minimum(q.astype(int), 15)
        p = Q[i, k] + (Q[i, k + 1] - Q[i, k]) * (q - k)[:, None]
        t = Q[i, k + 1] - Q[i, k]
        sd = np.where(j % 2, 1.0, -1.0)
        ha = np.arctan2(t[:, 1], t[:, 0]) + sd * r.uniform(0.35, 0.95, n * m)
        b.ribbons(arc_spines(p[:, 0], p[:, 1], ha, r.uniform(4, 9, n * m) * (0.4 + 0.8 * s), -sd * 0.3, 5), np.linspace(0.42, 0.26, 5)[None] * np.ones((n * m, 1)), z - 0.6 + r.random(n * m), arch=0.3, tag=0, val=r.normal(0, 1, n * m) + layer, ang=ha)
    path = np.stack([np.interp(np.linspace(0, 4, 17), np.arange(5), stalk[:, k]) for k in (0, 1)], 1)
    b.ribbons(path[None], np.linspace(1.5, 1.2, 17)[None], 5.0, arch=1.0, tag=1, val=0, ang=-1.5)
    sd = np.linspace(0, 1, 17)
    body = np.stack([132 + 1.5 * sd, 214 + 34 * sd], 1)
    b.ribbons(body[None], (6.2 * np.sin(np.pi * sd ** 0.8) ** 0.7 + 0.4)[None], 7.0, arch=4.0, tag=2, val=0, ang=1.5)
    tag = b.at("tag", -1)
    lab = ramp(0.80 + 0.07 * b.at("val"), [(0.0, "#A9A7B5"), (0.5, "#DAD8DC"), (0.8, "#F8F6F0"), (1.0, "#FFFFFF")])
    lab = np.where((tag == 1)[..., None], ramp(0.5 + 0.5 * (1 - b.t ** 2), [(0, "#A89C78"), (1, "#EFE8CC")]), lab)
    lab = np.where((tag == 2)[..., None], ramp(0.35 + 0.5 * (1 - b.t ** 2) - 0.25 * np.abs(np.sin(b.t * 7)) + 0.2 * (1 - b.s), [(0, "#4A3420"), (0.5, "#8E6A40"), (1, "#D9B983")]), lab)
    a = b.hit.astype(F)
    X, Y = T.G.x - hub[0], hub[1] - T.G.y                                # finest hairs, too thin to draw one by one
    q, off = np.hypot(X, Y) / 100, np.abs(np.arctan2(X, Y))
    mist = (0.34 * smooth(1.10, 0.62, q) * smooth(0.10, 0.70, q) * smooth(2.05, 1.45, off)).astype(F)
    lab = np.where(b.hit[..., None], lab, hx("#F4F2EE"))
    save("seed_fluff", lab, np.maximum(a, mist))


BUILD = {f.__name__: f for f in (soft_dot, spark, star4, ring_soft, dust_atlas, foam_patch, spray_atlas, smoke_atlas, flame_atlas, splash_atlas, droplet, snowflake_atlas, leaf_fall_atlas, petal_atlas, feather, seed_fluff, wind_streak, light_shaft, firefly)}


def show(name, pv):
    """The sprite over night, meadow and sky."""
    from PIL import Image
    a = pv.load(GROUP, name).astype(F) / 255
    h, w = a.shape[:2]
    k = max(1, int(round(640 / max(h, w))))
    parts = []
    for bg in ((0.07, 0.10, 0.14), (0.36, 0.50, 0.24), (0.66, 0.83, 0.95)):
        im = a[..., :3] * a[..., 3:] + np.array(bg, F) * (1 - a[..., 3:])
        parts.append(np.repeat(np.repeat(im, k, 0), k, 1))
    im = np.concatenate(parts, 0 if w > 2 * h else 1)
    Image.fromarray((np.clip(im, 0, 1) * 255).astype(np.uint8)).save(pv.out_path(name))


PREVIEW = {k: show for k in BUILD}
