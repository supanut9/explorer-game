"""Tileable data maps for shaders. Linear values, no colour. Row 0 is V = 1, normals are OpenGL (+Y up).

noise_fbm_rgba     four soft fractal noises, mean 0.5: R broad, G finer, B folded clouds (domain warped), A soft ridges
noise_worley_rgba  R distance to the nearest point, G edge distance (F2 - F1), B the same as R but small, A round smooth cells
wind_gust          bands along U that travel towards +V: a steep front, a long soft tail
water_normal_a/b   RG normal, B height. A broad crossing waves, B finer chop
foam               R lace, G bubbles, B streaks along V. Graded, so a threshold grows it from threads to solid white
caustics           R and G two different webs of light (photon mapped), B a soft glow of both
blue_noise         void-and-cluster ranks, 128 px
cloud_shape        R soft billows, G fine erosion, B both together
brush_strokes      R large diagonal strokes, G smaller strokes at another angle, B bristle grain
scratches          R long hairlines, G short nicks, B rubbed patches
"""
import numpy as np
from scipy import fft as sfft
from scipy.ndimage import gaussian_filter

import swtex as T
from swtex import F, TAU, Buf, blur, brush_cut, canvas, cell_edge, cells, down, fbm, flow_spines, norm01, pack, rng, sat, scatter, smooth, spectral, streaks, warp

GROUP = "Noise"


def put(name, *ch):
    """Write one to four channels, each 0..1."""
    ch = [T.to8(sat(T.fin(np.asarray(c, F))), (name, i)) for i, c in enumerate(ch)]
    T.write(GROUP, name, ch[0] if len(ch) == 1 else np.stack(ch, -1))


def centred(a, spread=2.75):
    """Mean 0.5, `spread` standard deviations reach the ends."""
    a = (a - a.mean()) / a.std()
    return sat(0.5 + 0.5 * a / spread)


def power(beta, low, high=1e9, sx=1.0, sy=1.0):
    """Spectrum that falls with frequency; `low` is the broadest shape in cycles per tile."""
    def amp(fx, fy):
        f = np.sqrt((fx * sx) ** 2 + (fy * sy) ** 2)
        return np.where(f > 0, (f * f + low * low) ** (-beta / 2) * np.exp(-(f / high) ** 2) * (1 - np.exp(-(f / (0.55 * low)) ** 4)), 0)
    return amp


def swirl(seed, f0, px):
    """Two smooth displacement fields with shapes of about 1/f0 of the tile and no fine grain, `px` strong."""
    return [spectral((seed, i), lambda fx, fy: np.exp(-((np.hypot(fx, fy) - f0) / (0.45 * f0)) ** 2) * (np.hypot(fx, fy) > 0)) * F(px) for i in range(2)]


def lattice(n, seed, jitter=0.86):
    """n x n points, each somewhere in its own square: even, but never regular."""
    r = rng("lattice", seed, n)
    j, i = np.mgrid[0:n, 0:n]
    return (np.stack([i.ravel(), j.ravel()], 1) + 0.5 + (r.random((n * n, 2)) - 0.5) * jitter) / n * T.G.w


# ------------------------------------------------------------------ noises
def noise_fbm_rgba(ss=1):
    canvas(512, ss=1)
    r = spectral("fbmR", power(2.35, 3.2))
    g = spectral("fbmG", power(2.05, 7.0))
    q = swirl("fbmW", 4.0, 13.0)
    b = blur(warp(spectral("fbmB", power(2.5, 4.5)), q[0], q[1]), 0.8)
    q = swirl("fbmV", 5.0, 8.0)
    a = warp(sum(w * (1 - np.sqrt(spectral(("fbmA", f), power(3.4, f, f * 2.2)) ** 2 + 0.03)) for f, w in ((4, 1.0), (8, 0.55), (16, 0.30), (32, 0.16))), q[0], q[1])
    put("noise_fbm_rgba", centred(r), centred(g), centred(b), centred(blur(a, 0.6), 2.9))


def noise_worley_rgba(ss=2):
    canvas(512, ss=ss)
    P, Q, S = lattice(8, "worleyA"), lattice(22, "worleyB"), lattice(10, "worleyC", 0.7)
    d, i = cells(P, 3)
    e, _ = cells(Q, 1)
    s, _ = cells(S, 6)
    k = 9.0
    soft = -np.log(np.exp(-(s / k) ** 1.6).sum(-1) + 1e-9)
    put("noise_worley_rgba", norm01(d[..., 0], 0.1, 99.9), norm01(d[..., 1] - d[..., 0], 0.1, 99.7), norm01(e, 0.1, 99.9), 1 - norm01(blur(soft, 1.0), 0.2, 99.8))


def wind_gust(ss=1):
    canvas(512, ss=1)
    # travelling waves with natural forks: the angle of an analytic signal is the wave phase
    z = spectral("gust", lambda fx, fy: np.exp(-((fy - 5.0) / 1.7) ** 2) * np.exp(-(fx / 1.5) ** 2), analytic=(0, 1))
    y = spectral("gust2", lambda fx, fy: np.exp(-((fy - 11.0) / 3.0) ** 2) * np.exp(-(fx / 3.0) ** 2), analytic=(0, 1))

    def front(z):
        p = np.angle(z) / TAU % 1                                          # 0..1 along the image's downward axis
        rise = smooth(0.0, 0.26, p)                                        # the front faces +V, which is up in the image
        fall = 1 - smooth(0.16, 1.0, p)
        return rise * fall * sat(np.abs(z) / 1.5) ** 0.8
    a = front(z) + 0.34 * front(y) + 0.10 * centred(spectral("gust3", power(2.4, 4, sx=2.4, sy=1.0)))
    a = blur(a.astype(F), 5.0, 2.6)
    put("wind_gust", norm01(a, 0.3, 99.7) ** 0.86)


# ------------------------------------------------------------------ water
def waves(seed, band, spread, n=46, heading=0.6):
    """Sum of whole-number waves with peaked crests, spread round a heading. Returns a height with unit deviation."""
    r = rng("waves", seed)
    x, y = T.G.x / T.G.w * TAU, T.G.y / T.G.h * TAU
    h = 0
    for _ in range(n):
        f = np.exp(r.uniform(np.log(band[0]), np.log(band[1])))
        a = heading + np.clip(r.normal(0, spread), -1.5, 1.5) + (np.pi if r.random() < 0.18 else 0)
        kx, ky = int(round(f * np.cos(a))), int(round(f * np.sin(a)))
        if kx == ky == 0:
            continue
        p = kx * x + ky * y + r.random() * TAU
        h = h + (np.exp(1.1 * (np.sin(p) - 1)) - 0.45) / np.hypot(kx, ky) ** 1.25
    return ((h - h.mean()) / h.std()).astype(F)


def water(name, h, slope):
    """slope: root mean square rise per run stored in the map."""
    gx, gy = T.grad(h)
    k = slope / np.sqrt((gx * gx + gy * gy).mean())
    gx, gy = gx * k, gy * k
    m = 1 / np.sqrt(1 + gx * gx + gy * gy)
    put(name, 0.5 - 0.5 * gx * m, 0.5 + 0.5 * gy * m, norm01(h, 0.1, 99.9))


def water_normal_a(ss=2):
    canvas(512, ss=ss)
    h = waves("a", (2.6, 7.5), 0.34, 26) + 0.55 * waves("a1", (4, 10), 0.42, 26, heading=-0.75) + 0.13 * waves("a2", (13, 24), 1.0, 50, heading=0.2)
    q = swirl("wa", 4.0, 7.0)
    water("water_normal_a", blur(warp(h, q[0], q[1]), 1.2), 0.27)


def water_normal_b(ss=2):
    canvas(512, ss=ss)
    h = waves("b", (6, 14), 0.55, 40, heading=2.1) + 0.62 * waves("b1", (8, 17), 0.55, 40, heading=0.55) + 0.12 * waves("b2", (24, 40), 1.2, 60, heading=1.2)
    q = swirl("wb", 6.0, 5.0)
    water("water_normal_b", blur(warp(h, q[0], q[1]), 1.0), 0.27)


def web(sizes, seed, gap=0.0, wx=None, wy=None, iters=60, sx=1.0):
    """Froth: discs of many sizes packed together. Returns distance to the film between bubbles, bubble radius and id."""
    r = rng("web", seed)
    rad = np.concatenate([r.uniform(lo, hi, n) for n, lo, hi in sizes])
    P = pack(scatter(len(rad), ("web", seed), 3)[r.permutation(len(rad))], rad, iters, gap)
    x, y = T.G.x + (0 if wx is None else wx), T.G.y + (0 if wy is None else wy)
    # power diagram: bubbles keep their own size, films are straight between two neighbours
    from scipy.spatial import cKDTree
    X, Y = np.broadcast_arrays(np.mod(x, T.G.w), np.mod(y, T.G.h))
    q = np.minimum(np.stack([X.ravel(), Y.ravel()], 1).astype(np.float64), np.nextafter(float(T.G.w), 0))
    d, i = cKDTree(P, boxsize=[T.G.w, T.G.h]).query(q, k=12, workers=T.WORKERS)
    g = d * d - rad[i] ** 2
    o = np.argsort(g, 1)[:, :6]
    g, i = np.take_along_axis(g, o, 1), np.take_along_axis(i, o, 1)
    v = P[i[:, 1:]] - P[i[:, :1]]
    v -= T.G.w * np.round(v / T.G.w)
    e = ((g[:, 1:] - g[:, :1]) / (2 * np.maximum(np.hypot(v[..., 0], v[..., 1]), 1e-6))).min(1)
    shp = X.shape
    return e.reshape(shp).astype(F), rad[i[:, 0]].reshape(shp).astype(F), i[:, 0].reshape(shp)


def foam(ss=2):
    canvas(512, ss=ss)
    q = [spectral(("foam", i), power(2.6, 5.0)) * 5.5 for i in range(4)]
    clots = centred(spectral("clots", power(2.2, 3.5)))
    # lace: froth of very different holes. 1 on the threads, falling towards the middle of each hole
    e, rad, _ = web(((26, 26, 40), (70, 13, 24), (330, 4.5, 11)), "lace", wx=q[0], wy=q[1])
    thread = np.exp(-e / (1.6 + 1.8 * clots))
    lace = 0.42 * thread + 0.50 * (1 - sat(e / 26)) ** 1.5 + 0.20 * (clots - 0.5) + 0.05 * centred(spectral("grain", power(1.2, 30)))
    lace = norm01(blur(lace, 0.7), 0.5, 99.6)
    # bubbles: a bright rim, a faint film, a small highlight
    e2, r2, k = web(((16, 26, 38), (52, 14, 23), (150, 6, 11)), "bubbles", wx=q[2] * 0.25, wy=q[3] * 0.25)
    rr = rng("bub").random(4096).astype(F)
    rim = np.exp(-(e2 / (1.2 + r2 * 0.05)) ** 1.2)
    bub = 0.10 + 0.72 * rim + 0.30 * np.exp(-e2 / (r2 * 0.30)) * (0.5 + rr[k]) + 0.16 * rr[k]
    bub = sat(blur(bub, 0.7) / 1.05)
    # streaks: the lace pulled out along V, forked and broken
    w = spectral("pull", power(2.2, 6.0, sx=1.0, sy=3.2)) * 9.0
    s = spectral("strands", lambda fx, fy: np.exp(-((np.abs(fx) - 15) / 8.0) ** 2) * np.exp(-(fy / 3.2) ** 2))
    f = spectral("hairs", lambda fx, fy: np.exp(-((np.abs(fx) - 42) / 18.0) ** 2) * np.exp(-(fy / 6.0) ** 2))
    s, f = (warp(v, w, 0 * w) for v in (s, f))
    st = norm01(s + 0.45 * f + 0.6 * spectral("lumps", power(2.2, 5, sx=1.0, sy=1.8)), 0.5, 99.7) ** 1.35
    put("foam", lace, bub, st)


def photons(seed, band, depth, blur_px=0.55, n=1536):
    """Light through a rippled surface: every sample is bent by the slope and lands on the bed."""
    h = waves(seed, band, 1.6, 40)
    q = swirl(seed, 4.0, 7.0)
    h = blur(warp(h, q[0], q[1]), 5.0)
    gx, gy = T.grad(h)
    k = depth / np.sqrt((gx * gx + gy * gy).mean())
    r = rng("photons", seed)
    g = (np.arange(n) + 0.5) / n * T.G.w
    X, Y = np.meshgrid(g, g)
    X = (X + r.uniform(-0.5, 0.5, X.shape) * T.G.w / n).astype(F)
    Y = (Y + r.uniform(-0.5, 0.5, Y.shape) * T.G.w / n).astype(F)
    out = 0
    for m in (0.93, 1.0, 1.07):                                            # a little spread of colour softens the threads
        x, y = np.mod(X - T.samp(gx, X, Y) * F(k * m), T.G.w), np.mod(Y - T.samp(gy, X, Y) * F(k * m), T.G.h)
        i0, j0 = np.floor(x).astype(np.int32), np.floor(y).astype(np.int32)
        fx, fy = x - i0, y - j0
        for di, dj, w in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
            out = out + np.bincount((((j0 + dj) % 512) * 512 + (i0 + di) % 512).ravel(), w.ravel(), 512 * 512)
    out = out.reshape(512, 512).astype(F)
    return gaussian_filter(out / out.mean(), blur_px, mode="wrap")


def caustics(ss=1):
    canvas(512, ss=1)
    ch = []
    for seed, band, depth in (("ca", (3.0, 8.5), 17.0), ("cb", (3.5, 10.0), 14.0)):
        c = photons(seed, band, depth)
        c = 1 - np.exp(-np.maximum(c - 0.34, 0) * 0.62)                    # bright threads keep detail, pools stay dark
        ch.append(sat(c / np.percentile(c, 99.6)) ** 1.12)
    put("caustics", ch[0], ch[1], blur(ch[0] + ch[1], 7) * 0.9)


# ------------------------------------------------------------------ dither
def blue_noise(ss=1):
    """Void-and-cluster (Ulichney): every rank is placed in the largest gap, so any threshold gives an even spread."""
    n, sigma = 128, 1.9
    d = np.minimum(np.arange(n), n - np.arange(n)).astype(np.float64)
    g = np.exp(-(d[:, None] ** 2 + d[None] ** 2) / (2 * sigma * sigma))
    tile = np.tile(g, (2, 2))

    def at(i):
        y, x = divmod(int(i), n)
        return tile[n - y:2 * n - y, n - x:2 * n - x]
    r = np.random.default_rng(7)
    ones = np.zeros(n * n, bool)
    ones[r.choice(n * n, n * n // 10, replace=False)] = True
    e = sfft.ifft2(sfft.fft2(ones.reshape(n, n).astype(float)) * sfft.fft2(g)).real
    while True:                                                            # even out the first tenth
        c = np.argmax(np.where(ones, e.ravel(), -np.inf))
        ones[c] = False
        e = e - at(c)
        v = np.argmin(np.where(ones, np.inf, e.ravel()))
        ones[v] = True
        e = e + at(v)
        if v == c:
            break
    rank = np.zeros(n * n, int)
    o, f, k = ones.copy(), e.copy(), ones.sum()
    while k > 0:
        c = np.argmax(np.where(o, f.ravel(), -np.inf))
        o[c] = False
        f = f - at(c)
        k -= 1
        rank[c] = k
    o, f, k = ones.copy(), e.copy(), ones.sum()
    while k < n * n:
        v = np.argmin(np.where(o, np.inf, f.ravel()))
        o[v] = True
        f = f + at(v)
        rank[v] = k
        k += 1
    canvas(n, ss=1)
    T.write(GROUP, "blue_noise", (rank.reshape(n, n) * 256 // (n * n)).astype(np.uint8))


# ------------------------------------------------------------------ sky and paint
def cloud_shape(ss=1):
    canvas(512, ss=ss)
    r = rng("cloudshape")
    q = [spectral(("cs", i), power(2.6, 5.0)) * 9.0 for i in range(2)]
    base = centred(spectral("csbase", power(2.6, 3.0)))
    out, amp = 0, 0
    for i, (n, size, w) in enumerate(((60, 62, 1.0), (240, 31, 0.55), (950, 15.5, 0.30), (3800, 7.8, 0.15))):
        d, _ = cells(scatter(n, ("cs", i), 3), 4, q[0], q[1])
        lump = -np.log(np.exp(-7 * (d / size) ** 2 + 0).sum(-1) + np.exp(-7 * 2.2)) / 7   # round, softly joined
        out, amp = out + w * (1 - sat(lump / 1.1)), amp + w
    billow = blur(out / amp * (0.45 + 0.75 * base), 1.0)
    fine = 0
    for i, (n, w) in enumerate(((900, 1.0), (3600, 0.6), (12000, 0.35))):
        d, _ = cells(scatter(n, ("cf", i), 2), 1, q[0] * 0.6, q[1] * 0.6)
        fine = fine + w * (1 - sat(d / np.sqrt(512 * 512 / n) / 0.80))
    fine = blur(fine, 0.6)
    R, E = norm01(billow, 0.3, 99.7), centred(fine, 2.7)
    put("cloud_shape", R, E, sat(R - (1 - R) * E * 0.55))


def stroke_layer(seed, ang, length, width, cover, wander=0.30):
    r = rng("strokes", seed)
    n = int(cover * 512 * 512 / (length * width * 1.4))
    P = scatter(n, ("strokes", seed), 3)
    field = ang + wander * T.fbm(2, 2, seed=("strokeang", seed))
    L, wd = length * np.exp(r.normal(0, 0.30, n)), width * 0.5 * np.exp(r.normal(0, 0.25, n))
    s = np.linspace(0, 1, 11)
    prof = np.minimum(1, s * 7 + 0.4) * (1 - 0.5 * smooth(0.5, 1.0, s))
    b = Buf()
    tone = centred(spectral(("tone", seed), power(2.4, 3.0)))
    b.ribbons(flow_spines(P, field, L, 11, sign=r.choice([-1.0, 1.0], n)), wd[:, None] * prof[None], r.random(n), cut=brush_cut(seed, 0.55), v=T.samp(tone, P[:, 0], P[:, 1]) * 0.45 + r.normal(0.275, 0.15, n))
    hair = streaks(b.id, b.s, b.t, seed)
    v = np.where(b.hit, b.at("v") + 0.30 * hair + 0.07 * (0.5 - b.s) + 0.05 * smooth(0.6, 0.95, np.abs(b.t)), 0.5)
    return blur(v.astype(F), 0.55), np.where(b.hit, hair + 0.5, 0.5).astype(F)


def brush_strokes(ss=2):
    canvas(512, ss=ss)
    a, h = stroke_layer(3, -0.72, 104, 25, 4.2)
    b, h2 = stroke_layer(8, 0.42, 46, 11, 3.6, 0.45)
    put("brush_strokes", centred(a, 2.6), centred(b, 2.6), centred(blur(0.6 * h + 0.4 * h2, 0.4), 2.8))


def scratches(ss=3):
    canvas(512, ss=ss)
    r = rng("scratches")
    out = []
    for n, lo, hi, w0, w1, bend, clump in ((64, 90, 330, 0.30, 0.85, 0.22, 0), (240, 8, 34, 0.35, 1.05, 0.5, 1)):
        b = Buf()
        if clump:                                                          # nicks come in small groups with a common direction
            c = scatter(34, "nicks", 4)
            k = r.integers(0, 34, n)
            P, a = c[k] + r.normal(0, 17, (n, 2)), (r.random(34) * np.pi)[k] + r.normal(0, 0.22, n)
        else:
            P, a = r.random((n, 2)) * 512, np.where(r.random(n) < 0.72, r.normal(0.5, 0.32, n), r.random(n) * np.pi)
        L = np.exp(r.uniform(np.log(lo), np.log(hi), n))
        s = np.linspace(0, 1, 25)
        prof = np.sin(np.pi * np.clip(s, 0.02, 0.98)) ** 0.6
        Q = T.arc_spines(P[:, 0] - np.cos(a) * L / 2, P[:, 1] - np.sin(a) * L / 2, a, L, r.normal(0, bend, n), 25)
        deep = r.uniform(0.35, 1.0, n)
        b.ribbons(Q, (r.uniform(w0, w1, n) * (0.6 + 0.6 * deep))[:, None] * prof[None], deep, deep=deep)
        skip = 0.72 + 0.9 * streaks(b.id, b.s, 0 * b.t, 5)
        out.append(blur(np.where(b.hit, b.at("deep") * sat(skip) * np.sin(np.pi * np.clip(b.s, 0, 1)) ** 0.4, 0).astype(F), 0.38) * 1.15)
    v, _ = stroke_layer(21, 0.5, 60, 9, 1.4, 0.9)
    rub = smooth(0.42, 0.95, centred(spectral("rub", power(2.6, 3.5)))) * (0.35 + 0.9 * centred(v))
    put("scratches", out[0], out[1], rub)


BUILD = {f.__name__: f for f in (noise_fbm_rgba, noise_worley_rgba, wind_gust, water_normal_a, water_normal_b, foam, caustics, blue_noise, cloud_shape, brush_strokes, scratches)}


def show(name, pv):
    """Each channel tiled 2 x 2; water normals also lit."""
    from PIL import Image
    a = pv.load(GROUP, name)
    a = a[..., None] if a.ndim == 2 else a
    parts = [np.repeat(np.tile(a[..., i], (2, 2))[..., None], 3, 2) for i in range(a.shape[2])]
    if name.startswith("water"):
        n = a[..., :2].astype(F) / 127.5 - 1
        nz = np.sqrt(np.maximum(1 - (n * n).sum(-1), 0.02))
        lit = 0.32 + 0.42 * (n[..., 0] * -0.6 + n[..., 1] * 0.6) + 0.9 * np.maximum(n[..., 0] * -0.30 + n[..., 1] * 0.34 + nz * 0.89, 0) ** 60
        lit = sat(np.stack([lit * 0.75, lit * 1.0, lit * 1.08], -1))
        parts = [np.tile((lit * 255).astype(np.uint8), (2, 2, 1))] + parts[:1] + parts[2:]
    im = Image.fromarray(np.concatenate(parts, 1))
    k = min(1.0, 2100 / im.width)
    im.resize((int(im.width * k), int(im.height * k)), Image.LANCZOS).save(pv.out_path(name))


PREVIEW = {k: show for k in BUILD}
