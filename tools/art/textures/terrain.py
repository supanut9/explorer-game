"""Terrain set: tileable 1024 x 1024 textures, each about 4 m of ground."""
import numpy as np

import leaves
import swtex as T
from swtex import (F, TAU, Buf, arc_spines, blur, canvas, cell_edge, cells, curvature, fbm, hx, kuwahara, lerp, normal,
                   norm01, occlusion, pack, paint, perlin, pick, ramp, rng, samp, sat, save, scatter, shift, smooth,
                   spectral, streaks, warp, white, wrapd)

GROUP = "Terrain"


def G_x():
    return T.G.x


def G_y():
    return T.G.y


def slope(a, dist, steps=5):
    """Noise chiselled into little planes, -1..1."""
    v = T.slope_blur(a, a, dist, steps, "min")
    return (v - v.mean()) / (v.std() * 2.2)


# ------------------------------------------------------------------ grass
def blade_profile(s, base=0.62, sharp=1.7):
    """Half width along a blade: narrow foot, belly at a third, pointed tip."""
    return (base + (1 - base) * smooth(0, 0.32, s)) * np.maximum(1 - s ** sharp, 0) ** 0.85


def tufts(b, r, n, blades, length, width, z0, spread=1.1, bend=0.75, rise=11.0, seed=0, flow=None, tag=0, sharp=1.7, M=9, **extra):
    """Fans of blades that share a foot. Every blade knows its tuft, its place in the fan and its own dice."""
    P = scatter(n, seed, 8)
    phi = r.random(n) * TAU if flow is None else samp(flow, P[:, 0], P[:, 1]) + r.normal(0, 0.7, n)
    k = np.maximum(3, np.round(blades * np.exp(r.normal(0, 0.18, n)))).astype(int)
    size = np.exp(r.normal(0, 0.17, n))
    tid = np.repeat(np.arange(n), k)
    N = len(tid)
    order = np.arange(N) - np.repeat(np.cumsum(k) - k, k)
    u = (order + 0.5) / k[tid] * 2 - 1 + r.normal(0, 0.10, N)
    ang = phi[tid] + u * spread + r.normal(0, 0.10, N)
    L = length * size[tid] * (1 - 0.30 * np.abs(u)) * np.exp(r.normal(0, 0.16, N))
    foot = P[tid] + np.stack([np.cos(phi[tid] + 1.57), np.sin(phi[tid] + 1.57)], 1) * (u * width * 1.7)[:, None] + r.normal(0, width * 0.35, (N, 2))
    bd = np.sign(u) * np.abs(u) ** 0.7 * bend * r.uniform(0.35, 1.15, N) + r.normal(0, 0.18, N)
    s = np.linspace(0, 1, M)
    W = width * 0.5 * np.exp(r.normal(0, 0.16, N))[:, None] * blade_profile(s, sharp=sharp)[None]
    zt = r.random(n)
    lay = z0 + zt[tid] * 9 + r.random(N) * 3.5 + (1 - np.abs(u)) * 1.5
    z = lay[:, None] + rise * np.sin(s * 1.9)[None] * r.uniform(0.7, 1.2, N)[:, None]
    b.ribbons(arc_spines(foot[:, 0], foot[:, 1], ang, L, bd, M), W, z, arch=width * 0.16, tz=r.normal(0, 0.5, N),
              ang=ang, bend=bd, val=r.normal(0, 1, N), hue=r.normal(0, 1, N), tval=r.normal(0, 1, n)[tid],
              thue=r.normal(0, 1, n)[tid], lay=(lay - z0) / 14, tag=np.full(N, tag), px=foot[:, 0], py=foot[:, 1], **extra)
    return tid


def clover(b, r, x, y, size, z, tag):
    """Little three-leaved clovers seen from above. s = leaf number * 2 + place along the leaf, t = side."""
    n = len(x)
    rot, sz = r.random(n) * TAU, size * np.exp(r.normal(0, 0.16, n))

    def fn(i, dx, dy):
        best = None
        for leaf in range(3):
            a = rot[i] + leaf * TAU / 3
            c, s = np.cos(a), np.sin(a)
            u, v = (dx * c + dy * s) / sz[i], (-dx * s + dy * c) / sz[i]
            w = 0.47 * np.sin(np.pi * np.clip(u, 0, 1) ** 1.45) ** 0.62
            tip = 0.98 - 0.16 * np.exp(-(v / 0.11) ** 2)
            ok = (u > 0) & (u < tip) & (np.abs(v) < w)
            q = v / np.maximum(w, 1e-3)
            zz = np.where(ok, z[i] + leaf * 0.7 + 4.0 * (1 - q * q) * np.sin(np.pi * np.clip(u, 0, 1)) - 1.4 * np.exp(-(v / 0.05) ** 2), -np.inf)
            new = (zz, u + leaf * 2, v)
            if best is None:
                best = new
            else:
                m = zz > best[0]
                best = tuple(np.where(m, p, o) for p, o in zip(new, best))
        return best
    b.patches(x, y, sz * 1.02, fn, val=r.normal(0, 1, n), hue=r.normal(0, 1, n), tag=np.full(n, tag), ang=rot)


def meadow_layers(b, r, flow):
    # as wide as the real blades that grow on it: about 3 cm
    tufts(b, r, 2300, 9, 42, 7.6, 0, spread=1.5, rise=4, seed="g0", flow=flow, tag=0, sharp=2.3)
    tufts(b, r, 1100, 10, 52, 7.8, 12, spread=1.3, rise=7, seed="g1", flow=flow, tag=1, sharp=2.3)
    tufts(b, r, 520, 11, 58, 8.2, 25, spread=1.15, rise=8, seed="g2", flow=flow, tag=2, sharp=2.3)


def grass_meadow(ss=3):
    canvas(1024, ss=ss)
    r = rng("meadow", 2)
    b = Buf()
    flow = fbm(3, 2, seed="flow") * 5.0
    meadow_layers(b, r, flow)
    # clover in a few loose colonies
    k, m = 14, 9
    c = scatter(k, "clov", 10)
    a, d = r.random((k, m)) * TAU, np.abs(r.normal(0, 22, (k, m))) + 3
    q = pack(np.stack([(c[:, :1] + np.cos(a) * d).ravel(), (c[:, 1:] + np.sin(a) * d).ravel()], 1), np.full(k * m, 10.5), 16)
    clover(b, r, q[:, 0], q[:, 1], 12.5, 39 + r.random(k * m) * 5, 5)

    tag, s, t = b.at("tag", -1), b.s, b.t
    z = np.maximum(np.where(b.hit, b.z, -4), blur(np.where(b.hit, b.z, 0), 14) - 17)
    ao = occlusion(z, ((1.6, 0.6), (5, 1.0), (15, 0.8)), 0.42)
    patch, warmth = fbm(3, 3, seed="patch"), fbm(4, 3, seed="warm")

    # a blade runs from cool deep green at the foot to a warm light tip; blades of one tuft stay together in tone
    lay = b.at("lay") + tag.clip(0, 2) * 0.55
    v = 0.12 + 0.56 * s ** 0.8 + 0.18 * lay + 0.026 * b.at("val") + 0.060 * b.at("tval") + 0.03 * patch
    v = v + 0.10 * streaks(b.id, s, t, 3)
    lab = ramp(v, [(0.0, "#2F5736"), (0.25, "#437638"), (0.50, "#5F953B"), (0.78, "#82B244"), (1.05, "#A6C852"), (1.3, "#C6D86C")])
    hue = 0.25 * b.at("hue") + 1.0 * b.at("thue") + 0.8 * warmth
    hue = np.where(hue < 0, hue * 0.45, hue)
    lab = shift(lab, da=0.0070 * hue, db=0.0075 * hue)
    dry = smooth(1.2, 2.3, 0.75 * b.at("thue") + 0.75 * b.at("hue")) * smooth(0.1, 0.8, s)
    lab = lerp(lab, hx("#CDC862"), 0.38 * dry)
    # two painted halves, a light rib and a bright tip
    half = np.tanh(t * 9) * np.sign(b.at("val") + 1e-3)
    lab[..., 0] += 0.024 * half - 0.030 * smooth(0.70, 1.0, np.abs(t)) + 0.022 * np.exp(-(t / 0.13) ** 2) * smooth(0.05, 0.3, s) * (1 - smooth(0.7, 1, s))
    lab[..., 0] += 0.040 * smooth(0.74, 1.0, s)
    ang = b.at("ang") + b.at("bend") * s

    cl = tag == 5
    u = np.mod(s, 2.0)
    cc = ramp(0.22 + 0.62 * u + 0.05 * b.at("val"), [(0.2, "#356F33"), (0.55, "#569A3A"), (0.85, "#7DBB4C")])
    cc = lerp(cc, hx("#CFE59A"), 0.70 * np.exp(-((u - 0.66 + 0.85 * np.abs(t)) / 0.055) ** 2) * (np.abs(t) < 0.27))
    cc[..., 0] -= 0.045 * np.exp(-(t / 0.024) ** 2)
    lab = np.where(cl[..., None], shift(cc, da=0.004 * b.at("hue")), lab)
    lab = np.where(b.hit[..., None], lab, hx("#33502F"))

    k = 1 - ao
    lab = shift(lab, dl=-0.19 * k, da=-0.002 * k, db=-0.026 * k)
    lab = T.down(lab, ss)
    lab = paint(lab, T.down(np.where(b.hit, ang, 0), ss), 20, 4.5, cover=2.2, seed=1, jl=0.012, jc=0.005, amount=0.6, edge=0.065, streak=0.018)

    h = norm01(blur(z, 0.7), 0.5, 99.8)
    n = normal(blur(z, 0.9), 0.30, limit=0.9)
    sm = 0.20 + 0.16 * smooth(0.3, 1.0, s) * b.hit
    return save(GROUP, "grass_meadow", lab, h, n, sm, 0.25 + 0.75 * ao)


def grass_dry(ss=3):
    canvas(1024, ss=ss)
    r = rng("dry")
    b = Buf()
    flow = fbm(2, 2, seed="dflow") * 3.2 + 0.6
    # matted straw lying down, then long arching blades that lean the same way, then a few seed heads
    n = 9000
    P = scatter(n, "mat", 4)
    a = samp(flow, P[:, 0], P[:, 1]) + r.normal(0, 0.95, n)
    s9 = np.linspace(0, 1, 9)
    L = 44 * np.exp(r.normal(0, 0.25, n))
    b.ribbons(arc_spines(P[:, 0], P[:, 1], a, L, r.normal(0, 0.5, n)), 2.5 * np.exp(r.normal(0, 0.2, n))[:, None] * blade_profile(s9, 0.8, 3.0),
              r.random(n) * 7, arch=1.2, ang=a, bend=0, val=r.normal(0, 1, n), hue=r.normal(0, 1, n), tval=0, thue=r.normal(0, 0.6, n),
              lay=r.random(n) * 0.6, tag=0, px=P[:, 0], py=P[:, 1])
    tufts(b, r, 1500, 9, 50, 4.6, 9, spread=0.95, bend=0.9, rise=6, seed="d1", flow=flow, tag=1, sharp=2.0)
    tufts(b, r, 850, 10, 58, 4.9, 21, spread=0.85, bend=1.0, rise=7, seed="d2", flow=flow, tag=2, sharp=2.0)
    # seed heads: a stalk with plump grains in pairs
    m = 110
    P = scatter(m, "heads", 8)
    a = samp(flow, P[:, 0], P[:, 1]) + r.normal(0, 0.6, m)
    bend = r.normal(0, 0.45, m)
    L = r.uniform(54, 74, m)
    Q = arc_spines(P[:, 0], P[:, 1], a, L, bend, 13)
    zt = 42 + r.random(m) * 5
    b.ribbons(Q, 1.1, zt - 2, arch=1.0, ang=a, bend=bend, val=0.8, hue=0, tval=0, thue=0.5, lay=1, tag=3)
    g = 11
    f = np.linspace(0.52, 1.02, g)
    gi = np.repeat(np.arange(m), g * 2)
    gs, side = np.tile(np.repeat(f, 2), m), np.tile([-1.0, 1.0], m * g)
    th = a[gi] + bend[gi] * gs
    kx = P[gi, 0] + L[gi] / bend[gi] * (np.sin(th) - np.sin(a[gi]))
    ky = P[gi, 1] - L[gi] / bend[gi] * (np.cos(th) - np.cos(a[gi]))
    ga = th + side * r.uniform(0.5, 0.75, len(gi))
    s7 = np.linspace(0, 1, 7)
    b.ribbons(arc_spines(kx, ky, ga, 7 * (1.12 - 0.5 * (gs - 0.5) * 2 * 0.6), -side * 0.5, 7), 1.8 * np.sin(np.pi * np.clip(s7 * 0.92 + 0.06, 0, 1)) ** 0.7,
              zt[gi] + gs * 3 + r.random(len(gi)), arch=2.2, ang=ga, bend=0, val=r.normal(0, 1, len(gi)), hue=0, tval=0, thue=0, lay=1, tag=4)

    tag, s, t = b.at("tag", -1), b.s, b.t
    base = norm01(fbm(9, 5, seed="dsoil"))
    z = np.maximum(np.where(b.hit, b.z, -4), blur(np.where(b.hit, b.z, 0), 12) - 17)
    ao = occlusion(z, ((1.4, 0.6), (4, 1.0), (12, 0.7)), 0.38)
    patch, warmth = fbm(3, 3, seed="dpatch"), fbm(4, 3, seed="dwarm")
    lay = b.at("lay") * 0.9 + tag.clip(0, 2) * 0.42
    v = 0.16 + 0.50 * s ** 0.8 + 0.17 * lay + 0.038 * b.at("val") + 0.055 * b.at("tval") + 0.03 * patch + 0.11 * streaks(b.id, s, t, 5)
    lab = ramp(v, [(0.0, "#7A6330"), (0.25, "#9C7F3B"), (0.5, "#BE9E4B"), (0.78, "#D9BE63"), (1.05, "#EBD685"), (1.3, "#F6E8AA")])
    hue = 0.35 * b.at("hue") + 0.9 * b.at("thue") + 0.8 * warmth
    lab = shift(lab, da=0.0065 * hue, db=0.004 * hue)
    green = smooth(0.5, 2.2, -0.7 * b.at("thue") - 0.7 * b.at("hue")) * (1 - 0.55 * s)
    lab = lerp(lab, shift(lab, dl=-0.015, da=-0.026, db=0.010), green * 0.8)
    half = np.tanh(t * 9) * np.sign(b.at("val") + 1e-3)
    lab[..., 0] += 0.022 * half - 0.030 * smooth(0.70, 1.0, np.abs(t)) + 0.020 * np.exp(-(t / 0.14) ** 2) * smooth(0.05, 0.3, s) * (1 - smooth(0.7, 1, s))
    lab[..., 0] += 0.030 * smooth(0.76, 1.0, s)
    grain = ramp(0.35 + 0.6 * s + 0.06 * b.at("val"), [(0.2, "#A8833F"), (0.6, "#D8B25E"), (0.95, "#F3DC98")])
    lab = np.where((tag == 4)[..., None], grain, lab)
    lab = np.where(b.hit[..., None], lab, ramp(base, [(0, "#5E4A2A"), (1, "#8A7142")]))
    k = 1 - ao
    lab = shift(lab, dl=-0.17 * k, da=0.006 * k, db=-0.022 * k)
    lab = T.down(lab, ss)
    ang = b.at("ang") + b.at("bend") * s
    lab = paint(lab, T.down(np.where(b.hit, ang, 0), ss), 18, 3.6, cover=2.2, seed=2, jl=0.012, jc=0.004, amount=0.55, edge=0.065, streak=0.018)
    h = norm01(blur(z, 0.7), 0.5, 99.8)
    n = normal(blur(z, 0.9), 0.26, limit=0.8)
    return save(GROUP, "grass_dry", lab, h, n, 0.24 + 0.14 * smooth(0.3, 1.0, s) * b.hit, 0.25 + 0.75 * ao)


# ------------------------------------------------------------------ forest floor
LITTER = ("oak", "beech", "maple")


def twig_lines(r, n, lmin, lmax, seed, wobble=0.16, M=9):
    """Crooked sticks, each with one or two side shoots. Returns spines, half widths and which stick they belong to."""
    P = scatter(n, seed, 10)
    a, L = r.random(n) * TAU, r.uniform(lmin, lmax, n)
    s = np.linspace(0, 1, M)

    def crooked(p, ang, length):
        d = ang[:, None] + np.cumsum(r.normal(0, wobble, (len(ang), M - 1)), 1)
        step = np.stack([np.cos(d), np.sin(d)], -1) * (length / (M - 1))[:, None, None]
        return np.concatenate([p[:, None], p[:, None] + np.cumsum(step, 1)], 1), d
    Q, d = crooked(P, a, L)
    out, wid, own = [Q], [np.repeat((1 - 0.62 * s)[None], n, 0)], [np.arange(n)]
    for at in (3, 5):
        side = r.choice([-1, 1], n)
        S, _ = crooked(Q[:, at], d[:, at - 1] + side * r.uniform(0.5, 0.95, n), L * r.uniform(0.25, 0.45, n))
        out.append(S)
        wid.append(np.repeat((0.55 - 0.4 * s)[None], n, 0))
        own.append(np.arange(n))
    return np.concatenate(out), np.concatenate(wid), np.concatenate(own)


def moss_tufts(b, r, mask, n, size, z, tag, seed):
    """Tiny pointed moss leaves in stars; dense where mask is high. z is a map the moss sits on."""
    P = scatter(n, seed, 6)
    m = samp(mask, P[:, 0], P[:, 1])
    P, m = P[m > 0.06], m[m > 0.06]
    n, k = len(P), 7
    i = np.repeat(np.arange(n), k)
    ang = r.random(n)[i] * TAU + np.tile(np.arange(k), n) * TAU / k + r.normal(0, 0.22, n * k)
    L = size * (0.55 + 0.45 * m[i]) * np.exp(r.normal(0, 0.18, n * k))
    s = np.linspace(0, 1, 5)
    base = samp(z, P[:, 0], P[:, 1])[i] + r.random(n)[i] * 2.5 + r.random(n * k) * 1.2
    b.ribbons(arc_spines(P[i, 0], P[i, 1], ang, L, r.normal(0, 0.4, n * k), 5), size * 0.17 * (1 - s ** 2.2) ** 0.7,
              base[:, None] + 2.4 * np.sin(s * 2.2)[None], arch=0.8, tag=tag, val=r.normal(0, 1, n)[i], hue=r.normal(0, 1, n)[i],
              ang=ang, own=r.random(n * k), m=m[i])


def forest_floor(ss=3):
    canvas(1024, ss=ss)
    r = rng("litter")
    b = Buf()
    mound = fbm(4, 3, seed="mound")
    for layer, (n, z0, sz) in enumerate(((5200, 0, 29), (4400, 5, 31), (1900, 10, 33))):
        P = scatter(n, ("litter", layer), 4)
        kind = np.searchsorted(np.cumsum([0.40, 0.36]), r.random(n))
        for k, name in enumerate(LITTER):
            m = kind == k
            c = m.sum()
            size = sz * {"oak": 1.05, "beech": 0.84, "maple": 0.98}[name] * np.exp(r.normal(0, 0.16, c))
            a = r.random(c) * TAU
            q = P[m] - np.stack([np.cos(a), np.sin(a)], 1) * (size * 0.5)[:, None]
            leaves.stamp(b, name, q[:, 0], q[:, 1], a, size, z0 + r.random(c) * 4.5 + samp(mound, q[:, 0], q[:, 1]) * 4, r,
                         bend=r.normal(0, 0.35, c), roll=np.clip(r.normal(0.12, 0.16, c), 0, 0.62), fold=r.normal(0.02, 0.10, c),
                         curl=r.uniform(-0.4, 1.0, c), lift=r.uniform(0, 2.5, c), thick=0.035, stalk=0.13,
                         tag=k, val=r.normal(0, 1, c), hue=r.random(c), layer=layer, spot=r.random(c), own=0, m=0)
    # sticks
    Q, W, own = twig_lines(r, 26, 60, 150, "twigs")
    zt = 14 + r.random(26) * 4
    b.ribbons(Q, W * r.uniform(1.7, 2.9, 26)[own][:, None], zt[own] + (np.arange(len(Q)) >= 26) * -0.8, arch=1.7, ang=0, bend=0, tag=8,
              val=r.normal(0, 1, 26)[own], hue=r.random(26)[own], layer=3, spot=0, own=0, m=0)
    # moss in ragged islands that the top leaves partly cover
    q = spectral("mossy", lambda fx, fy: np.exp(-((np.hypot(fx, fy) - 5.0) / 1.6) ** 2) + 0.20 * np.exp(-((np.hypot(fx, fy) - 16) / 7) ** 2))
    mm = smooth(1.25, 2.0, q)
    lumps = fbm(16, 3, seed="mosslump", kind="billow")
    zm = 8 + 6 * mm - 3 * lumps
    moss_tufts(b, r, mm, 16000, 7.6, zm, 9, "moss")

    tag, s, t = b.at("tag", -1), b.s, b.t
    z = np.where(b.hit, b.z, -3)
    f = leaves.paint_field(b, dict(enumerate(LITTER)))
    leaf = (tag >= 0) & (tag < 3)
    z = np.where(leaf, z + leaves.relief(b, f), z)
    ao = occlusion(z, ((1.6, 0.7), (4.5, 1.0), (14, 0.7)), 0.5)
    # dry leaf colours, older layers darker and greyer
    cols = np.stack([hx(c) for c in ("#8E5F38", "#A5743D", "#B98B48", "#7B4E32", "#AF7842", "#977046", "#C39C58", "#97573A", "#87784A", "#6B4B38")])
    wts = np.cumsum([.15, .16, .14, .11, .12, .11, .08, .05, .05, .03])
    lab = cols[np.minimum(np.searchsorted(wts, b.at("hue") * 0.9999), 9)]
    lay = b.at("layer")
    lab = shift(lab, dl=-0.062 * (2 - lay.clip(0, 2)) + 0.026 * b.at("val"))
    lab[..., 1:] *= (0.80 + 0.10 * lay.clip(0, 2))[..., None]
    q = np.minimum(f["q"], 1)
    rot = smooth(0.35, 1.05, b.at("spot") + 0.55 * fbm(26, 3, seed="rot")) * smooth(0.25, 1.0, q)
    d = (0.026 * f["side"] + 0.075 * f["rib"] + 0.045 * f["vein"] + 0.030 * (f["bulge"] - 0.6) - 0.055 * smooth(0.62, 0.97, q)
         + 0.045 * smooth(0.93, 1.0, q) + 0.05 * (s - 0.5) + 0.075 * streaks(b.id, s, t * 2.4, 4) - 0.07 * rot)
    d = np.where((s < 0.02) & (np.abs(t) < 0.02), -0.05, d)
    lab = np.where(leaf[..., None], shift(lab, dl=d, da=0.010 * rot, db=0.020 * f["rib"] - 0.012 * rot), lab)
    bark = ramp(0.45 + 0.35 * (1 - t * t) + 0.10 * b.at("val") + 0.5 * streaks(b.id, s, t, 9), [(0, "#4A3527"), (0.5, "#77583E"), (1, "#A98A66")])
    lab = np.where((tag == 8)[..., None], bark, lab)
    mv = 0.18 + 0.50 * s + 0.20 * norm01(-lumps) + 0.07 * b.at("val")
    mc = ramp(mv, [(0, "#474E28"), (0.35, "#6C7336"), (0.65, "#929545"), (1.0, "#BDBB66")])
    lab = np.where((tag == 9)[..., None], shift(mc, da=0.006 * b.at("hue")), lab)
    lab = np.where(b.hit[..., None], lab, hx("#4A3626"))
    k = 1 - ao
    lab = shift(lab, dl=-0.19 * k, da=0.004 * k, db=-0.022 * k)
    lab = T.down(lab, ss)
    ang = b.at("ang") + b.at("bend") * s
    lab = paint(lab, T.down(np.where(b.hit, ang, 0), ss), 14, 4.0, cover=2.0, seed=3, jl=0.013, jc=0.006, amount=0.5, edge=0.06, streak=0.018)
    h = norm01(blur(z, 0.8), 0.5, 99.8)
    n = normal(blur(z, 0.9), 0.40, limit=1.1)
    sm = np.where(tag == 9, 0.12, 0.26 + 0.10 * (lay > 1)) * np.ones_like(z)
    return save(GROUP, "forest_floor", lab, h, n, sm, 0.25 + 0.75 * ao)


# ------------------------------------------------------------------ stones
def stone_dice(r, n, rough=1.0):
    return dict(p_asp=r.uniform(0.66, 1.0, n), p_rot=r.random(n) * TAU, p_a2=r.normal(0, 0.035 * rough, n), p_a3=r.normal(0, 0.045 * rough, n),
                p_a5=r.normal(0, 0.022 * rough, n), p_p2=r.random(n) * TAU, p_p3=r.random(n) * TAU, p_p5=r.random(n) * TAU, p_sq=r.uniform(2.0, 2.9, n))


def stone_q(u, v, p):
    """1 on the outline of a water-worn stone, 0 in its middle."""
    th = np.arctan2(v, u)
    wob = 1 + p["p_a2"] * np.cos(2 * th + p["p_p2"]) + p["p_a3"] * np.cos(3 * th + p["p_p3"]) + p["p_a5"] * np.cos(5 * th + p["p_p5"])
    e = p["p_sq"]
    return (np.abs(u) ** e + np.abs(v) ** e) ** (1 / e) / wob


def stones(b, r, P, rad, z, tag, tall=0.55, dome=2.6, rough=1.0, wob=None, **extra):
    n = len(P)
    p = {k: v.astype(F) for k, v in stone_dice(r, n, rough).items()}
    rad, z, tall = (np.broadcast_to(np.asarray(v, F), (n,)) for v in (rad, z, tall))
    k = np.sqrt(p["p_asp"])

    def fn(i, dx, dy):
        c, s = np.cos(p["p_rot"][i]), np.sin(p["p_rot"][i])
        u, v = (dx * c + dy * s) / (rad[i] / k[i]), (-dx * s + dy * c) / (rad[i] * k[i])
        q = stone_q(u, v, {m: w[i] for m, w in p.items()})
        return np.where(q < 1, z[i] + rad[i] * tall[i] * np.sqrt(np.maximum(1 - q ** dome, 0)), -np.inf), u, v
    b.patches(P[:, 0], P[:, 1], rad * 1.42, fn, wob=wob, tag=tag, rad=rad, **{**dict(val=r.normal(0, 1, n), hue=r.random(n), die=r.random(n)), **p, **extra})


def stone_field(b):
    p = {k: b.at(k, 1.0) for k in ("p_asp", "p_a2", "p_a3", "p_a5", "p_p2", "p_p3", "p_p5", "p_sq")}
    return np.minimum(stone_q(b.s, b.t, p), 1.0)


PEBBLES = ("#A9A399", "#8E949B", "#C9BFA9", "#6F757E", "#B59A7E", "#DAD4C6", "#9B7F6B", "#7F8A86", "#B08A78", "#5D636D")


def paint_stones(b, cols, weights, seed, speck=1.0, bands=1.0):
    """Body colour, a lighter crown, bands, freckles and a worn rim for every stone."""
    q, u, v = stone_field(b), b.s, b.t
    cs = np.stack([hx(c) for c in cols])
    edges = np.cumsum(np.asarray(weights, float) / np.sum(weights))
    lab = cs[np.minimum(np.searchsorted(edges, b.at("hue") * 0.9999), len(cols) - 1)]
    die = b.at("die")
    a = die * 40
    line = u * np.cos(a) + v * np.sin(a) + 0.10 * np.sin(3 * (u * np.sin(a) - v * np.cos(a)) + die * 90)
    band = np.exp(-((line - (die * 13 % 1 - 0.5) * 0.9) / 0.085) ** 2) + 0.7 * np.exp(-((line - (die * 29 % 1 - 0.5) * 1.3) / 0.045) ** 2)
    band = band * (die < 0.26) * bands
    soft = 0.5 + 0.5 * np.sin(line * (7 + 9 * (die * 7 % 1)) + die * 60)
    soft = soft * ((die > 0.26) & (die < 0.45)) * bands
    fr = smooth(1.15, 1.9, white((seed, "speck"), 0.75)) * (die > 0.55) * speck
    grain = fbm(22, 4, seed=(seed, "g"))
    lab = shift(lab, dl=0.032 * b.at("val") + 0.050 * (0.62 - q ** 2) + 0.022 * grain - 0.050 * soft - 0.10 * fr + 0.030 * np.exp(-((q - 0.86) / 0.07) ** 2),
                db=0.004 * grain - 0.006 * (q - 0.5))
    return lerp(lab, hx("#EDE8DC"), 0.75 * band)


def pebble_shore(ss=3):
    canvas(1024, ss=ss)
    r = rng("pebble")
    # one packed layer of mixed sizes over two layers of gravel over coarse sand
    rad = np.concatenate([r.uniform(36, 47, 16), r.uniform(24, 34, 62), r.uniform(16, 24, 200), r.uniform(9, 15, 640)])
    P = pack(np.concatenate([scatter(16, "peb0", 20), scatter(62, "peb1", 12), scatter(200, "peb2", 4), scatter(640, "peb3", 2)]), rad * 0.93, 80, gap=0.5)
    b = Buf()
    # the biggest stones stay in quiet greys: a bright one would be the thing you notice repeating
    calm = dict(hue=np.where(rad > 34, r.random(len(rad)) * 0.32, r.random(len(rad))), die=np.where(rad > 30, 0.27 + 0.73 * r.random(len(rad)), r.random(len(rad))))
    stones(b, r, P, rad, 12 - rad * 0.12, 2, tall=r.uniform(0.42, 0.62, len(rad)), **calm)
    n1 = 2600
    r1 = r.uniform(6, 13, n1)
    stones(b, r, pack(scatter(n1, "gravel", 2), r1 * 0.9, 14), r1, r.uniform(0, 6, n1), 1, tall=0.6)
    n0 = 5200
    r0 = r.uniform(3, 6.5, n0)
    stones(b, r, scatter(n0, "grit", 2), r0, r.uniform(-3, 2, n0), 0, tall=0.6)
    tag = b.at("tag", -1)
    z = np.where(b.hit, b.z, -3 + fbm(40, 3, seed="ps"))
    ao = occlusion(z, ((3, 0.7), (9, 1.0), (24, 0.9)), 0.62)
    lab = paint_stones(b, PEBBLES, (.17, .15, .14, .10, .11, .08, .07, .07, .06, .05), "pb")
    lab = shift(lab, dl=-0.030 * (tag == 1) - 0.045 * (tag == 0), chroma=0.86)
    lab[..., 0] = np.where(lab[..., 0] > 0.76, 0.76 + (lab[..., 0] - 0.76) * 0.45, lab[..., 0])
    sand = ramp(norm01(white("sg", 1.0)), [(0, "#8B7759"), (0.5, "#AE9873"), (1, "#CDBB95")])
    lab = np.where((tag < 0)[..., None], sand, lab)
    k = 1 - ao
    lab = shift(lab, dl=-0.27 * k, da=0.004 * k, db=-0.010 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.4, keep=0.35)
    ang = fbm(7, 2, seed="pang") * 4
    lab = paint(lab, ang, 22, 7, cover=1.8, seed=4, jl=0.012, jc=0.005, amount=0.55, edge=0.055, streak=0.016)
    h = norm01(blur(z, 0.6), 0.3, 99.9)
    q = stone_field(b)
    n = normal(blur(z, 0.8), 0.62, limit=1.5)
    sm = np.where(tag >= 0, 0.42 + 0.16 * (1 - q) + 0.05 * b.at("val"), 0.2)
    return save(GROUP, "pebble_shore", lab, h, n, sm, 0.22 + 0.78 * ao)


def cobble_village(ss=3):
    canvas(1024, ss=ss)
    r = rng("cobble")
    # courses of setts laid by hand: rows with wandering lines, stones of different length, joints that never line up
    rows, P, wide = 13, [], []
    rh = 1024 / rows
    for j in range(rows):
        k = r.integers(9, 12)
        w = r.uniform(0.75, 1.3, k)
        e = np.cumsum(w) / w.sum() * 1024 + r.random() * 1024
        c = e - w / w.sum() * 512
        P.append(np.stack([c, np.full(k, (j + 0.5) * rh) + r.normal(0, rh * 0.075, k)], 1))
    P = np.concatenate(P)
    n = len(P)
    wx, wy = 13 * fbm(3, 3, seed="cwx"), 15 * fbm(3, 3, seed="cwy")
    fx, fy = 2.6 * fbm(22, 3, seed="cfx"), 2.6 * fbm(22, 3, seed="cfy")
    d, i = cells(P, 7, wx + fx, wy + fy, 1.0, 1.12)
    e = cell_edge(P, d, i, 1.0, 1.12, round_=5.0)
    i0 = i[..., 0]
    joint = r.uniform(5.0, 8.5, n)[i0] + 1.6 * fbm(9, 2, seed="jw")
    x = np.clip((e - joint) / r.uniform(17, 26, n)[i0], 0, 1)
    body = np.sqrt(np.maximum(1 - (1 - x) ** 2.3, 0))
    # every stone tilts, sits higher or lower, and is worn unevenly
    v = P[i0]
    dx = wrapd(G_x() + wx - v[..., 0], 1024).astype(F)
    dy = wrapd(G_y() + wy - v[..., 1], 1024).astype(F)
    tilt = dx * r.normal(0, 0.055, n)[i0].astype(F) + dy * r.normal(0, 0.055, n)[i0].astype(F)
    top = r.normal(0, 2.3, n)[i0].astype(F) + tilt
    dents = fbm(11, 4, seed="cdent")
    chip = slope(fbm(16, 4, seed="cchip"), 7)
    # hairline cracks on every fourth stone, small pits everywhere
    CP = scatter(190, "ccr", 4)
    d2, i2 = cells(CP, 2, 16 * fbm(9, 3, seed="ck1"), 16 * fbm(9, 3, seed="ck2"))
    crack = np.exp(-((d2[..., 1] - d2[..., 0]) / 1.5) ** 2) * (r.random(n)[i0] < 0.27) * smooth(0.10, 0.5, x) * smooth(-0.15, 0.25, fbm(7, 2, seed="ckm"))
    pits = smooth(1.5, 2.3, white("pit", 1.5)) * x
    zs = body * (22 + top) + x * (1.9 * dents + 1.9 * chip) - 2.2 * crack - 1.5 * pits
    # joints: sand, grit and moss cushions
    b = Buf()
    ng = 5200
    PG = scatter(ng, "cgrit", 2)
    rg = r.uniform(1.8, 5.0, ng)
    stones(b, r, PG, rg, 2.2 + r.uniform(-1, 1.5, ng), 1, tall=0.7)
    zj = np.where(b.hit, b.z, 2.0 + 1.2 * fbm(48, 3, seed="csand"))
    zj = np.where(zj > 7.5, 7.5, zj)
    mossy = smooth(0.95, 1.7, spectral("cmoss", lambda fx, fy: np.exp(-((np.hypot(fx, fy) - 5.5) / 2.0) ** 2) + 0.15 * np.exp(-((np.hypot(fx, fy) - 20) / 8) ** 2)))
    mz = 4.5 + 6.5 * mossy + 2.5 * fbm(30, 3, seed="cmz", kind="billow")
    m = Buf()
    near = smooth(9, 1, e - joint) * mossy
    moss_tufts(m, r, near, 26000, 6.4, mz, 1, "cm")
    z = np.maximum(zs, zj)
    is_stone = zs > zj
    zm = np.where(m.hit, m.z, -99)
    is_moss = zm > z
    z = np.maximum(z, zm)
    ao = occlusion(z, ((3, 0.6), (9, 1.0), (22, 0.9)), 0.55)

    cols = np.stack([hx(c) for c in ("#B5AC9C", "#A79F92", "#BFB49F", "#98938A", "#B7A48C", "#948F88", "#C4B8A3", "#AA9985")])
    lab = cols[r.integers(0, 8, n)][i0]
    grain = fbm(20, 4, seed="cg")
    blot = fbm(6, 3, seed="cb")
    cv = curvature(blur(zs, 0.8), 2.4)
    lab = shift(lab, dl=r.normal(0, 0.026, n)[i0].astype(F) + 0.055 * (body - 0.75) + 0.020 * grain + 0.018 * blot + 0.030 * cv + 0.022 * chip,
                da=0.003 * blot, db=0.005 * grain + np.abs(r.normal(0, 0.006, n))[i0].astype(F))
    freck = smooth(1.3, 2.0, white("cfr", 0.8))
    lab[..., 0] -= 0.06 * freck * is_stone + 0.13 * crack
    sand = shift(ramp(norm01(white("cs", 1.1)), [(0, "#9A8460"), (0.5, "#BFA67C"), (1, "#D9C49C")]), dl=0.05 * (b.at("hue") - 0.5) * b.hit)
    lab = np.where(is_stone[..., None], lab, sand)
    mv = 0.15 + 0.6 * m.s + 0.08 * m.at("val")
    mc = shift(ramp(mv, [(0, "#4C5A2C"), (0.4, "#728039"), (0.75, "#98A24A"), (1.1, "#C0C46C")]), da=0.005 * m.at("hue"))
    lab = np.where(is_moss[..., None], mc, lab)
    k = 1 - ao
    lab = shift(lab, dl=-0.24 * k, da=0.004 * k, db=-0.012 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.6, keep=0.4)
    ang = T.down(r.random(n)[i0].astype(F), ss) * 3.1 + 0.5 * fbm(5, 2, seed="ca", W=1024, H=1024)
    lab = paint(lab, ang, 34, 10, cover=2.2, seed=5, jl=0.013, jc=0.005, amount=0.65, edge=0.055, streak=0.020)
    h = norm01(blur(z, 0.7), 0.2, 99.9)
    nr = normal(blur(z, 1.0), 0.62, limit=1.5)
    sm = np.where(is_moss, 0.12, np.where(is_stone, 0.34 + 0.14 * body + 0.05 * grain, 0.16))
    return save(GROUP, "cobble_village", lab, h, nr, sm, 0.22 + 0.78 * ao)


# ------------------------------------------------------------------ rock
def polytopes(b, P, GX, GY, C, depth, z, wob=None, **attrs):
    """Convex hewn lumps: height = the lowest of K planes C - GX * dx - GY * dy (true px slopes), cut off `depth` below
    the top. Afterwards t holds the number of the plane, so every facet can get its own paint."""
    GX, GY, C = (v.astype(F) for v in (GX, GY, C))
    depth, z = (np.broadcast_to(np.asarray(v, F), (len(P),)) for v in (depth, z))
    # exact window: the corners of the outline at `depth` below the top are where two planes meet and no third one cuts
    D, far = C + depth[:, None], np.full(len(P), 0.0)
    K = C.shape[1]
    for k in range(K):
        for q in range(k + 1, K):
            det = GX[:, k] * GY[:, q] - GX[:, q] * GY[:, k]
            det = np.where(np.abs(det) < 1e-7, 1e-7, det)
            vx, vy = (D[:, k] * GY[:, q] - D[:, q] * GY[:, k]) / det, (GX[:, k] * D[:, q] - GX[:, q] * D[:, k]) / det
            real = np.all(GX * vx[:, None] + GY * vy[:, None] <= D + 1e-3 * np.abs(D) + 1e-3, axis=1)
            far = np.maximum(far, np.where(real, np.maximum(np.abs(vx), np.abs(vy)), 0))
    pad = 3 if wob is None else 4 + max(float(np.abs(w).max()) for w in wob)
    reach = np.minimum(far + pad, 508)

    def fn(i, dx, dy):
        best, who = C[i, 0] - GX[i, 0] * dx - GY[i, 0] * dy, np.zeros(np.broadcast(i, dx, dy).shape, F)
        for k in range(1, C.shape[1]):
            h = C[i, k] - GX[i, k] * dx - GY[i, k] * dy
            m = h < best
            best, who = np.where(m, h, best), np.where(m, F(k), who)
        return np.where(best > -depth[i], z[i] + best, -np.inf), dx, who
    b.patches(P[:, 0], P[:, 1], reach, fn, wob=wob, **attrs)


def slab_planes(r, half, cuts=3, face=0.10, cut=(0.30, 0.80), sides=(1.4, 3.0), top=(0.8, 1.7), under=(2.4, 4.0), turn=0.10, skew=0.16, lay=None, reach=(0.15, 0.85)):
    """Planes of a slab: tilted front, a few hewn corners, steep sides, a sloping ledge on top, an undercut below."""
    n = len(half)
    rot = r.normal(0, turn, n)
    fx, fy = r.normal(0, face, n), r.normal(0, face, n)
    gx, gy, c = [fx], [fy], [np.zeros(n)]

    def add(a, slope_, dist):
        gx.append(fx + slope_ * np.cos(a))
        gy.append(fy + slope_ * np.sin(a))
        c.append(slope_ * dist)
    for _ in range(cuts):
        a = r.random(n) * TAU
        ext = 1 / np.sqrt((np.cos(a) / half[:, 0]) ** 2 + (np.sin(a) / half[:, 1]) ** 2)
        add(a, r.uniform(*cut, n), ext * r.uniform(*reach, n))
    for a0, sl, h in ((0, sides, 0), (np.pi, sides, 0), (np.pi / 2, under, 1), (-np.pi / 2, top, 1)):
        add(a0 + rot + np.clip(r.normal(0, 1, n), -1.3, 1.3) * (skew if lay is None or not h else lay), r.uniform(*sl, n), half[:, h] * r.uniform(0.72, 1.0, n))
    return tuple(np.stack(v, 1) for v in (gx, gy, c))


def chips(seed, n, size, slope_=0.5, depth=0.55):
    """Planar noise made of overlapping hewn flakes, in px. Also returns a number per little plane."""
    r = rng("chips", seed)
    b = Buf(-1e9)
    P = scatter(n, ("chips", seed), 4)
    sz = size * np.exp(r.normal(0, 0.28, n))
    half = np.stack([sz * r.uniform(1.0, 1.8, n), sz * r.uniform(0.7, 1.1, n)], 1)
    GX, GY, C = slab_planes(r, half, 3, 0.10, (0.2, 0.5), (0.5, 1.0), (0.5, 1.0), (0.5, 1.0), turn=0.6, skew=0.34)
    d = size * depth * min(1.0, slope_ / 0.4)                       # shallow flakes end early, so no window cuts them off
    low, turn = np.full(n, d * 0.8), np.linspace(0, TAU, 120, endpoint=False)
    for _ in range(14):                                             # a face steeper than its own sides never ends, and the
        g = (GX[..., None] * np.cos(turn) + GY[..., None] * np.sin(turn)) * slope_ * 2      # window would show as a dead straight step
        far = np.where(g > 1e-5, (C * slope_ * 2 + low[:, None])[..., None] / np.maximum(g, 1e-5), 1e9).min(1)
        open_ = (far * np.maximum(np.abs(np.cos(turn)), np.abs(np.sin(turn)))).max(1) > 490
        if not open_.any():
            break
        GX[open_], GY[open_], low[open_] = GX[open_] - 0.2 * GX[open_, :1], GY[open_] - 0.2 * GY[open_, :1], low[open_] * 0.88
    polytopes(b, P, GX * slope_ * 2, GY * slope_ * 2, C * slope_ * 2, low, r.uniform(0, 0.35, n) * d, die=r.random(n) * 1000)
    z = np.where(b.hit, b.z, 0)
    lo = np.percentile(z, 2)
    return np.maximum(z, lo) - np.median(z), b.at("die") + b.t * 17.31


def jagged(r, n, lo, hi, seed, width, upright=0.62, segs=6, turn=0.34):
    """Fractures made of straight pieces: 0..1 depth map."""
    P = scatter(n, seed, 8)
    a = np.where(r.random(n) < upright, np.pi / 2, 0.0) + r.normal(0, 0.35, n)
    L = r.uniform(lo, hi, n)
    d = a[:, None] + r.normal(0, turn, (n, segs))
    st = np.stack([np.cos(d), np.sin(d)], -1) * (L / segs)[:, None, None]
    Q = np.concatenate([P[:, None], P[:, None] + np.cumsum(st, 1)], 1)
    t = np.linspace(0, segs, 8 * segs + 1)
    i = np.minimum(t.astype(int), segs - 1)
    Q = Q[:, i] + (Q[:, i + 1] - Q[:, i]) * (t - i)[None, :, None]
    b, u = Buf(), t / segs
    b.ribbons(Q, width * (np.sin(np.pi * np.clip(u * 0.9 + 0.08, 0, 1)) ** 0.6)[None] * np.exp(r.normal(0, 0.3, (n, 1))), 0.0, arch=1.0)
    return np.where(b.hit, 1 - np.abs(b.t) ** 1.4, 0).astype(F)


def dice(q, k=0.0):
    """A steady random number 0..1 for every distinct value of q."""
    return np.modf(np.abs(np.sin(q * (12.9898 + k))) * 437.58547)[0].astype(F)


BEDS = (168, 24, 30, 92, 26, 150, 58, 22, 28, 124, 34, 196, 30, 24)


def cliff_shape(seed, beds=BEDS, small=560):
    """A natural stratified face: rigid slabs lie in swaying beds, some beds stand out as ledges, a few big slabs lie
    across two beds and broken stone fills the gaps. Returns the Buf and the height in px."""
    r = rng("cliff", seed)
    k1, _ = chips((seed, "k"), 260, 46, 0.5)
    k2, _ = chips((seed, "k2"), 260, 46, 0.5)
    wob = (0.36 * k1, 0.30 * k2)
    sway = 30 * perlin(2, 1, seed=(seed, "sway")) + 15 * perlin(4, 3, seed=(seed, "sway2"))
    b = Buf()
    # massive beds stand out, thin laminated beds sit back between them
    th = np.array(beds, float) * np.exp(r.normal(0, 0.08, len(beds)))
    rows = len(th)
    thin = th < 48
    e = np.concatenate([[0], np.cumsum(th) / th.sum() * 1024])
    P, half, zz, row = [], [], [], []
    for j in range(rows):
        t = e[j + 1] - e[j]
        out = r.normal(-15, 6) if thin[j] else r.normal(9, 8)
        w = []
        while sum(w) < 1024:
            w.append(r.uniform(150, 520) if thin[j] else np.clip(t * r.lognormal(0.72, 0.55), 80, 560))
        w = np.array(w) * 1024 / sum(w)
        k = len(w)
        P.append(np.stack([np.cumsum(w) - w / 2 + r.random() * 1024, np.full(k, (e[j] + e[j + 1]) / 2) + r.normal(0, t * 0.08, k)], 1))
        half.append(np.stack([w * r.uniform(0.52, 0.64, k), t * (0.78 if thin[j] else 0.60) * r.uniform(0.92, 1.25, k)], 1))
        zz.append(out + r.normal(0, 7, k))
        row.append(np.full(k, j))
    k = 5
    q = scatter(k, (seed, "big"), 10)
    P.append(q)
    half.append(np.stack([r.uniform(60, 105, k), r.uniform(45, 80, k)], 1))
    zz.append(r.normal(8, 6, k))
    row.append(np.floor(np.interp(q[:, 1], e, np.arange(rows + 1))).clip(0, rows - 1))
    P, half, zz, row = np.concatenate(P), np.concatenate(half), np.concatenate(zz), np.concatenate(row)
    P[:, 1] -= samp(sway, P[:, 0], P[:, 1])
    P = np.mod(P, 1024)
    n = len(P)
    GX, GY, C = slab_planes(r, half, 5, face=0.10, cut=(0.28, 0.75), sides=(1.0, 2.6), top=(0.6, 1.4), turn=0.035, skew=0.36, lay=0.045, reach=(0.40, 0.95))
    polytopes(b, P, GX, GY, C, 58, 60 + zz, wob, die=r.random(n) * 1000, row=row, gen=0)
    for g, (n, lo, hi, z0) in enumerate(((190, 26, 62, 14), (small, 11, 27, 5)), 1):
        q = scatter(n, (seed, "rubble", g), 6)
        sz = np.exp(r.uniform(np.log(lo), np.log(hi), n))
        half = np.stack([sz * r.uniform(1.0, 1.9, n), sz * r.uniform(0.55, 0.9, n)], 1)
        GX, GY, C = slab_planes(r, half, 3, 0.16, (0.3, 0.9))
        bedy = np.mod(q[:, 1] + samp(sway, q[:, 0], q[:, 1]), 1024)
        polytopes(b, q, GX, GY, C, sz * 0.8, z0 + r.normal(0, 9, n), wob, die=r.random(n) * 1000,
                  row=np.floor(np.interp(bedy, e, np.arange(rows + 1))).clip(0, rows - 1), gen=g)
    return b, np.maximum(np.where(b.hit, b.z, -8), -8), sway


def rock_cliff(ss=2):
    canvas(1024, ss=ss)
    r = rng("cliffpaint")
    b, z0, sway = cliff_shape("c1")
    c2, id2 = chips("fl", 1500, 21, 0.42)
    edge = smooth(0.15, 0.75, curvature(blur(z0, 1.0), 7))
    fine = slope(fbm(30, 4, 0.55, seed="rf", sy=1.3), 5, 5)
    worn = slope(fbm(12, 4, 0.55, seed="rw", sy=1.6), 12, 6)
    sp = np.maximum(jagged(r, 9, 120, 260, "sp0", 3.8, upright=0.9), 0.7 * jagged(r, 16, 50, 130, "sp1", 2.3))
    # bedding: a few beds show thin parallel grooves
    gid = b.at("die")
    v = G_y() + sway + 0.25 * z0
    line = samp(np.repeat(perlin(1, 52, seed="bed1")[:, :1], T.G.W, 1), G_x(), v)
    bed = smooth(0.30, 0.85, line) * (dice(b.at("row") + 5.5, 1.0) < 0.45) * (b.at("gen") == 0) * smooth(-0.2, 0.4, fbm(6, 3, seed="bedm"))
    z = z0 + (0.10 + 0.55 * edge) * np.minimum(c2, 1.5) + 0.55 * fine + 1.1 * worn - 5.5 * sp - 2.0 * bed
    ao = occlusion(z, ((4, 0.6), (12, 0.8), (30, 0.6)), 0.34)

    pid = gid + b.t * 17.31
    p1, p2, q2 = dice(pid), dice(pid, 3.7), dice(id2, 5.1)
    blk, lay = dice(gid, 2.2), dice(b.at("row") + 31.7, 8.8)
    warm = 0.52 + 0.22 * (blk - 0.5) + 0.26 * (lay - 0.5) + 0.22 * fbm(3, 3, seed="rwarm")
    lab = lerp(hx("#7F8286"), hx("#B9AF9C"), sat(warm))
    lab = shift(lab, dl=0.082 * (p1 - 0.5) + 0.026 * (q2 - 0.5) + 0.028 * (blk - 0.5) + 0.024 * (lay - 0.5) + 0.010 * fine + 0.014 * worn - 0.03 * (b.at("gen") > 0) - 0.028 * bed,
                da=0.004 * (p2 - 0.5), db=0.010 * (dice(pid, 6.1) - 0.5))
    cv = curvature(blur(z, 0.9), 3.4)
    lab[..., 0] += 0.070 * np.maximum(cv, 0) - 0.030 * np.maximum(-cv, 0)
    stain = smooth(0.15, 0.9, fbm(12, 4, seed="stain", sy=0.2)) * smooth(-0.2, 0.5, fbm(3, 2, seed="stainm"))
    lab = shift(lab, dl=-0.028 * stain, da=0.002 * stain, db=0.008 * stain)
    k = 1 - ao
    lab = shift(lab, dl=-0.32 * k - 0.07 * sp, da=0.006 * k, db=0.006 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.6, keep=0.3)
    ang = T.down(np.where(p2 < 0.45, 0.12 + 0.5 * (p1 - 0.5), 1.2 + 0.7 * (p1 - 0.5)).astype(F), ss)
    lab = paint(lab, ang, 46, 13, cover=2.0, seed=6, jl=0.014, jc=0.0032, amount=0.6, edge=0.06, streak=0.022)
    lab, rel = paint(lab, ang, 26, 7, cover=1.4, seed=7, jl=0.012, jc=0.003, amount=0.5, edge=0.05, streak=0.022, relief=True)
    z = z + 0.5 * T.up(rel, ss)
    h = norm01(blur(z, 0.7), 0.2, 99.9)
    n = normal(blur(z, 0.9), 0.72, limit=1.4)
    return save(GROUP, "rock_cliff", lab, h, n, 0.22 + 0.07 * p1 + 0.05 * np.maximum(cv, 0), 0.20 + 0.80 * ao)


# ------------------------------------------------------------------ moss on rock
def moss_rock(ss=2):
    canvas(1024, ss=ss)
    r = rng("mossrock")
    b, z0, sway = cliff_shape("m1", (210, 130, 170, 96, 190, 120, 160), small=300)
    z0 = 0.5 * blur(z0, 1.0) + 0.5 * blur(z0, 3.0)
    fine = slope(fbm(26, 4, 0.55, seed="mrf"), 6, 5)
    # cushions: round moss pads of many sizes that merge, thick on flat tops and in hollows, thin on sharp edges
    n = 760
    rad = np.exp(r.uniform(np.log(17), np.log(62), n))
    P = scatter(n, "pads", 5)
    keep = samp(fbm(3, 4, 0.55, seed="padm"), P[:, 0], P[:, 1]) - 0.30 * samp(curvature(z0, 14), P[:, 0], P[:, 1]) + r.normal(0, 0.07, n) > -0.02
    P, rad = P[keep], rad[keep]
    c = Buf()
    base = samp(blur(z0, 9), P[:, 0], P[:, 1])
    stones(c, r, P, rad, base - 2 + 0.05 * rad, 1, tall=0.40, dome=2.0, rough=1.8, wob=(4 * fbm(22, 3, seed="pw1"), 4 * fbm(22, 3, seed="pw2")))
    pad = np.where(c.hit, c.z, -99)
    q = stone_field(c)
    over = pad - z0
    is_moss = over > 0
    # moss sprigs all over the pads, longer at the rim so the edge is ragged
    mask = smooth(-3.5, 1.5, over) * c.hit
    m = Buf()
    moss_tufts(m, r, mask, 52000, 7.4, np.maximum(pad, z0) - 1.5, 1, "mr")
    zm = np.where(m.hit, m.z, -99)
    z = np.maximum(z0 + 1.0 * fine, zm)
    green = zm > z0 + 1.0 * fine
    ao = occlusion(z, ((3, 0.6), (10, 0.9), (28, 0.9)), 0.40)

    pid = b.at("die") + b.t * 17.31
    p1, blk = dice(pid), dice(b.at("die"), 2.2)
    lab = lerp(hx("#8B8C88"), hx("#B9AF9B"), sat(0.50 + 0.4 * (blk - 0.5) + 0.25 * fbm(3, 3, seed="mrw")))
    cv = curvature(blur(z0, 0.9), 3.4)
    lab = shift(lab, dl=0.09 * (p1 - 0.5) + 0.03 * (blk - 0.5) + 0.014 * fine + 0.055 * np.maximum(cv, 0) - 0.03 * np.maximum(-cv, 0))
    algae = smooth(16, 0, -over) * (1 - green) * smooth(-0.4, 0.5, fbm(7, 3, seed="alg"))
    lab = lerp(lab, hx("#7F8453"), 0.45 * algae)
    crown = np.where(c.hit, 1 - q ** 1.6, 0)
    die = c.at("die")
    t = 0.14 + 0.40 * m.s + 0.34 * crown + 0.05 * m.at("val") + 0.10 * (die - 0.5) + 0.05 * fbm(4, 3, seed="mrt")
    mc = ramp(t, [(0, "#3F4F27"), (0.28, "#5C7230"), (0.55, "#82943F"), (0.80, "#A9B455"), (1.05, "#CBCF7E")])
    hue = 1.1 * (dice(die * 91, 1.0) - 0.5) + 0.35 * m.at("hue") + 0.5 * fbm(3, 3, seed="mrh")
    mc = shift(mc, da=0.016 * hue, db=0.008 * hue)
    lab = np.where(green[..., None], mc, lab)
    k = 1 - ao
    lab = shift(lab, dl=-0.27 * k, da=0.002 * k, db=-0.014 * k)
    lab = T.down(lab, ss)
    g = T.down(green.astype(F), ss)
    lab = lerp(lab, kuwahara(lab, 2.6), 0.75 * (1 - g))
    ang = T.down(np.where(green, m.at("ang"), 0.2 + 1.2 * p1).astype(F), ss)
    lab = paint(lab, ang, 26, 8, cover=1.8, seed=8, jl=0.013, jc=0.005, amount=0.5, edge=0.06, streak=0.018)
    h = norm01(blur(z, 0.7), 0.2, 99.9)
    nr = normal(blur(z, 1.0), 0.62, limit=1.3)
    return save(GROUP, "moss_rock", lab, h, nr, np.where(green, 0.10 + 0.06 * m.s, 0.26 + 0.06 * p1), 0.20 + 0.80 * ao)


# ------------------------------------------------------------------ moss alone, for trunks, roots, posts and stones that wear it as a coat
def moss_cushion(ss=2):
    canvas(1024, ss=ss)
    r = rng("mosscushion")
    lie = 9 * fbm(3, 4, 0.5, seed="mcl")  # the bark below it
    n = 1500
    rad = np.exp(r.uniform(np.log(15), np.log(66), n))
    P = scatter(n, "mcp", 5)
    c = Buf()
    base = samp(lie, P[:, 0], P[:, 1])
    stones(c, r, P, rad, base - 3 + 0.05 * rad, 1, tall=0.42, dome=2.0, rough=1.8, wob=(4 * fbm(22, 3, seed="mcw1"), 4 * fbm(22, 3, seed="mcw2")))
    pad = np.where(c.hit, c.z, lie - 6)
    q = stone_field(c)
    m = Buf()
    moss_tufts(m, r, np.ones_like(lie), 90000, 7.0, pad - 1.5, 1, "mc")
    z = np.maximum(pad, np.where(m.hit, m.z, -99))
    ao = occlusion(z, ((3, 0.6), (10, 0.9), (28, 0.9)), 0.40)
    crown = np.where(c.hit, 1 - q ** 1.6, 0)
    die = c.at("die")
    t = 0.02 + 0.46 * m.s + 0.46 * crown + 0.05 * m.at("val") + 0.10 * (die - 0.5) + 0.05 * fbm(4, 3, seed="mct")
    lab = ramp(t, [(0, "#3F4F27"), (0.28, "#5C7230"), (0.55, "#82943F"), (0.80, "#A9B455"), (1.05, "#CBCF7E")])
    hue = 1.1 * (dice(die * 91, 1.0) - 0.5) + 0.35 * m.at("hue") + 0.5 * fbm(3, 3, seed="mch")
    lab = shift(lab, da=0.011 * hue, db=0.008 * hue)
    k = 1 - ao
    lab = shift(lab, dl=-0.42 * k, da=0.002 * k, db=-0.014 * k)
    lab = T.down(lab, ss)
    lab = paint(lab, T.down(m.at("ang").astype(F), ss), 26, 8, cover=1.8, seed=9, jl=0.013, jc=0.005, amount=0.5, edge=0.06, streak=0.018)
    h = norm01(blur(z, 0.7), 0.2, 99.9)
    return save("Materials", "moss_cushion", lab, h, normal(blur(z, 1.0), 0.62, limit=1.3), 0.10 + 0.06 * m.s, 0.20 + 0.80 * ao)


# ------------------------------------------------------------------ earth, sand, snow
def dirt_path(ss=3):
    canvas(1024, ss=ss)
    r = rng("dirt")
    # trodden crust: flat plates separated by shallow worn hollows, with two faint wandering wheel lines
    lowf = fbm(3, 4, 0.5, seed="dl")
    mid = fbm(9, 5, 0.55, seed="dm")
    crust = slope(fbm(11, 5, 0.55, seed="dc"), 11, 6)
    flat = np.minimum(0.62 * lowf + 0.55 * mid + 0.35 * crust, 0.16)
    x = G_x() + 26 * perlin(1, 2, seed="rutw") + 9 * perlin(3, 5, seed="rutw2")
    ruts = sum(np.exp(-(wrapd(x - c, 1024) / w) ** 2) for c, w in ((300, 44), (735, 40)))
    ruts = ruts * (0.65 + 0.35 * fbm(5, 3, seed="rutm"))
    z = 8.0 * flat - 9.5 * ruts + 0.8 * crust * (1 - 0.6 * ruts)
    # dry cracks in the flat parts
    CP = scatter(420, "dcr", 5)
    d, i = cells(CP, 3, 12 * fbm(8, 3, seed="dk1"), 12 * fbm(8, 3, seed="dk2"))
    ce = cell_edge(CP, d, i)
    crack = np.exp(-(ce / 1.5) ** 2) * smooth(0.02, 0.5, fbm(5, 3, seed="dkm")) * smooth(-0.1, 0.12, flat)
    z = z - 2.4 * crack
    # crumbs, grit and half-buried stones
    b = Buf()
    # crumbs gather beside the wheel lines and in the hollows, not where wheels and feet pass
    n = 7600
    P = scatter(n, "crumb", 2)
    loose = np.clip(0.55 - 0.9 * samp(ruts, P[:, 0], P[:, 1]) + 0.9 * samp(fbm(5, 4, seed="loose"), P[:, 0], P[:, 1]), 0.04, 1)
    P = P[r.random(n) < loose]
    n = len(P)
    rad = np.exp(r.uniform(np.log(1.7), np.log(6.5), n))
    stones(b, r, P, rad, samp(z, P[:, 0], P[:, 1]) - rad * 0.22, 0, tall=0.62, rough=1.5)
    n = 128
    rad = np.exp(r.uniform(np.log(6), np.log(24), n) - 0.25 * (r.random(n) < 0.5))
    P = pack(scatter(n, "dstone", 1), rad * 1.3, 8)
    stones(b, r, P, rad, samp(z, P[:, 0], P[:, 1]) - rad * r.uniform(0.22, 0.50, n), 1, tall=0.56, rough=1.6)
    # a little straw trodden in
    n = 120
    P = scatter(n, "dstraw", 3)
    s7 = np.linspace(0, 1, 7)
    a = r.random(n) * TAU
    b.ribbons(arc_spines(P[:, 0], P[:, 1], a, r.uniform(16, 46, n), r.normal(0, 0.5, n), 7), 1.7 * (1 - 0.5 * s7), samp(z, P[:, 0], P[:, 1]) + 1.6, arch=1.0,
              tag=2, val=r.normal(0, 1, n), hue=r.random(n), die=r.random(n))
    sunk = z + 1.2 * fbm(30, 3, seed="sunk")
    tag = np.where(b.hit & (b.z > sunk), b.at("tag"), -1)
    z = np.where(tag >= 0, np.maximum(b.z, sunk), z)
    grit = white("dg", 0.9)
    ao = occlusion(z, ((2.5, 0.7), (8, 0.8), (30, 0.22)), 0.72)

    v = 0.55 + 0.13 * np.maximum(flat, -0.6) + 0.06 * crust + 0.17 * ruts + 0.026 * grit + 0.09 * fbm(3, 3, 0.4, seed="dv")
    lab = ramp(v, [(0.0, "#715640"), (0.3, "#856749"), (0.55, "#967853"), (0.8, "#A98B62"), (1.0, "#BBA077")])
    tone = fbm(6, 4, seed="dtone")
    lab = shift(lab, dl=-0.09 * crack, da=0.007 * tone, db=0.006 * fbm(5, 3, seed="dtone2"))
    crumb = shift(lab, dl=0.045 + 0.030 * b.at("val"), da=0.004 * b.at("val"))
    lab = np.where((tag == 0)[..., None], crumb, lab)
    st = paint_stones(b, ("#9E9180", "#8E8272", "#AB9C84", "#82776A", "#A08567", "#B3A58D"), (.22, .2, .18, .14, .14, .12), "dp", bands=0.4)
    q = stone_field(b)
    st = lerp(st, lab, 0.16 + 0.70 * smooth(0.62, 1.0, q))
    lab = np.where((tag == 1)[..., None], st, lab)
    lab = np.where((tag == 2)[..., None], ramp(0.5 + 0.18 * b.at("val"), [(0, "#A98A52"), (1, "#DEC78C")]), lab)
    k = 1 - ao
    lab = shift(lab, dl=-0.26 * k, da=0.004 * k, db=-0.006 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 3.0, keep=0.35)
    ang = 1.57 + 0.9 * fbm(4, 2, seed="dang", W=1024, H=1024)
    lab = paint(lab, ang, 44, 12, cover=2.0, seed=9, jl=0.015, jc=0.0045, amount=0.6, edge=0.055, streak=0.022)
    lab = paint(lab, ang, 20, 6, cover=1.2, seed=10, jl=0.012, jc=0.004, amount=0.45, edge=0.05, streak=0.020)
    h = norm01(blur(z, 0.7), 0.1, 99.9)
    nr = normal(blur(z, 0.8), 0.85, limit=1.3)
    sm = np.where(tag == 1, 0.36, 0.16 + 0.10 * smooth(-0.2, 0.2, flat))
    return save(GROUP, "dirt_path", lab, h, nr, sm, 0.25 + 0.75 * ao)


def ripple_phase(seed, waves, spread=0.30, band=0.16, across=(0, 1)):
    """Phase and strength of natural ripples: a narrow band of waves gives lines that wander, fork and end."""
    k0 = np.array(across, float) * waves

    def amp(fx, fy):
        f = np.hypot(fx, fy) + 1e-6
        a = np.arctan2(fx * across[1] - fy * across[0], fx * across[0] + fy * across[1])
        return np.exp(-((f / waves - 1) / band) ** 2) * (np.exp(-(a / spread) ** 2) + np.exp(-((np.abs(a) - np.pi) / spread) ** 2))
    s = spectral(seed, amp, analytic=across)
    return np.angle(s).astype(F), np.abs(s).astype(F)


def shells(b, r, n, tag, z):
    """Little fan shells: s = distance from the hinge, t = angle across the fan."""
    P = scatter(n, "shells", 12)
    rot, sz = r.random(n) * TAU, r.uniform(12, 21, n)

    def local(i, dx, dy):
        c, s = np.cos(rot[i]), np.sin(rot[i])
        u, v = (dx * c + dy * s) / sz[i] + 0.55, (-dx * s + dy * c) / sz[i]
        return np.hypot(u, v) < 1.25, u, v

    def inside(i, u, v):
        rr, a = np.hypot(u, v), np.arctan2(v, u)
        rim = (1.0 - 0.10 * (a / 0.95) ** 2) * (1 + 0.025 * np.cos(a * 17))
        return np.where((np.abs(a) < 0.98) & (rr < rim), z[i] + sz[i] * 0.34 * np.sqrt(np.maximum(1 - (rr / rim * 1.35 - 0.62) ** 2, 0)) + 0.9 * np.cos(a * 17) * rr, -np.inf)
    T.shapes(b, P[:, 0], P[:, 1], sz * 1.3, local, inside, tag=tag, die=r.random(n), val=r.normal(0, 1, n))
    return P


def sand_beach(ss=3):
    canvas(1024, ss=ss)
    r = rng("sand")
    ph, am = ripple_phase("ripple", 25, 0.34, 0.20, (0.0, 1.0))
    dx, dy = 34 * perlin(3, 2, seed="srwx"), 40 * perlin(2, 2, seed="srwy") + 10 * perlin(5, 5, seed="srwz")
    ph = np.angle(warp(np.cos(ph), dx, dy) + 1j * warp(np.sin(ph), dx, dy)).astype(F)
    am = warp(am, dx, dy)
    ph = ph + 0.4 * fbm(9, 3, seed="srw")
    # sharp crest, long back: asymmetric like wind ripples
    c = ph / np.pi
    prof = np.where(c < 0.36, (c + 1) / 1.36, (1 - c) / 0.64)
    prof = smooth(0, 1, prof) ** 0.9
    st = np.tanh(am * 0.9) * smooth(-0.55, 0.35, fbm(4, 3, seed="srm"))
    dune = fbm(2, 3, seed="sdune")
    grain = white("sgr", 0.55)
    z = 6.0 * dune + 4.6 * prof * st + 0.8 * fbm(14, 4, seed="sf") + 0.28 * grain
    b = Buf()
    zz = lambda P: samp(z, P[:, 0], P[:, 1])
    n = 1500
    P = scatter(n, "sgrit", 2)
    rad = np.exp(r.uniform(np.log(1.2), np.log(3.4), n))
    stones(b, r, P, rad, zz(P) - rad * 0.2, 0, tall=0.6)
    # shell flecks: small flat splinters
    n = 230
    P = scatter(n, "sfleck", 1)
    rad = np.exp(r.uniform(np.log(2.4), np.log(8.0), n))
    stones(b, r, P, rad, zz(P) + 0.4, 1, tall=0.18, rough=3.2)
    SP_ = scatter(12, "shells", 12)
    shells(b, r, 12, 2, zz(SP_) - 0.5)
    tag = np.where(b.hit & (b.z > z), b.at("tag"), -1)
    z1 = np.where(tag >= 0, b.z, z)
    ao = occlusion(z1, ((3, 0.6), (9, 0.9), (24, 0.5)), 0.75)
    v = 0.46 + 0.27 * (prof - 0.45) * st + 0.10 * dune + 0.030 * grain + 0.09 * fbm(7, 4, seed="sv")
    lab = ramp(v, [(0.0, "#C9A874"), (0.3, "#DBC08D"), (0.55, "#E9D3A1"), (0.8, "#F2E1B8"), (1.0, "#F9EED2")])
    tone = fbm(4, 4, seed="st")
    lab = shift(lab, da=0.004 * tone, db=0.005 * tone)
    dark = smooth(1.9, 2.8, white("sdk", 0.6))
    lab = shift(lab, dl=-0.10 * dark, db=-0.01 * dark)
    die = b.at("die")
    gcol = np.stack([hx(c) for c in ("#B79A74", "#F4E8CB", "#9C8469", "#D9B58C", "#C9BBA3")])[(die * 4.999).astype(int)]
    fcol = np.stack([hx(c) for c in ("#FFF6E6", "#F6D8C6", "#E9B79E", "#F3E3C6", "#D8C7B4", "#C9A7A0")])[(die * 5.999).astype(int)]
    lab = np.where((tag == 0)[..., None], gcol, lab)
    lab = np.where((tag == 1)[..., None], shift(fcol, dl=0.03 * b.at("val") * 0.5), lab)
    rr, a = np.hypot(b.s, b.t), np.arctan2(b.t, b.s)
    scol = np.stack([hx(c) for c in ("#F7E4D0", "#F0C3AE", "#FAEFDC", "#E8B9A0")])[(die * 3.999).astype(int)]
    scol = shift(scol, dl=0.035 * np.cos(a * 17) - 0.06 * smooth(0.5, 0.0, rr) + 0.03 * np.cos(rr * 26), da=0.018 * np.cos(rr * 13))
    lab = np.where((tag == 2)[..., None], scol, lab)
    k = 1 - ao
    lab = shift(lab, dl=-0.24 * k, da=0.010 * k, db=0.016 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.2, keep=0.45)
    ang = 0.35 * fbm(5, 2, seed="sang", W=1024, H=1024)
    lab = paint(lab, ang, 52, 9, cover=2.0, seed=11, jl=0.011, jc=0.0035, amount=0.6, edge=0.05, streak=0.016)
    h = norm01(blur(z1, 0.6), 0.1, 99.9)
    nr = normal(blur(z1, 0.7), 0.95, limit=1.2)
    glint = smooth(2.3, 3.0, white("sgl", 0.45))
    sm = np.where(tag >= 1, 0.55, 0.20 + 0.45 * glint)
    return save(GROUP, "sand_beach", lab, h, nr, sm, 0.30 + 0.70 * ao)


def snow_fresh(ss=2):
    canvas(1024, ss=ss)
    r = rng("snow")
    # wind-laid drifts: each climbs slowly to a curved lip and drops off behind it; they overlap like soft scales
    b = Buf()
    for g, (n, lo, hi, tall, z0) in enumerate(((15, 120, 210, 21, 0), (12, 70, 130, 10, 8))):
        P = scatter(n, ("drift", g), 9)
        a = 0.36 + r.normal(0, 0.16, n)
        L = r.uniform(lo, hi, n)
        W = L * r.uniform(1.7, 2.7, n)
        H, zb = tall * np.exp(r.normal(0, 0.2, n)), z0 + r.normal(0, 4, n)
        ca, sa, ph = np.cos(a + np.pi / 2), np.sin(a + np.pi / 2), r.random(n) * TAU

        def fn(i, dx, dy, ca=ca, sa=sa, L=L, W=W, H=H, zb=zb, ph=ph):
            u, v = (dx * ca[i] + dy * sa[i]) / L[i], (-dx * sa[i] + dy * ca[i]) / W[i]
            front = 0.95 - 0.95 * v * v + 0.10 * np.sin(v * 5 + ph[i])
            k = (u + 1) / (front + 1)
            side = np.maximum(1 - v * v, 0)
            h = H[i] * side ** 1.6 * np.where(k < 1, np.clip(k, 0, 1) ** 1.6, 1 - (k - 1) * 6.0) - 6 * (1 - side)
            return np.where((k > 0) & (k < 1.25) & (side > 0), zb[i] + h, -np.inf), u, v
        b.patches(P[:, 0], P[:, 1], np.maximum(L, W) * 1.12, fn, wob=(30 * fbm(3, 3, seed="dw1"), 34 * fbm(3, 3, seed="dw2")), tone=r.normal(0, 1, n))
    z = np.maximum(np.where(b.hit, b.z, -4), -4)
    z = 0.42 * blur(z, 4.5) + 0.58 * blur(z, 17) + 11 * fbm(2, 3, 0.42, seed="sn1") + 0.9 * fbm(5, 3, seed="sn2", sy=5)
    puff = fbm(15, 4, 0.5, seed="sn3")
    z = z + 1.0 * puff + 0.16 * white("sng", 0.8)
    # crumbs that rolled off the lips
    c = Buf()
    n = 520
    P = scatter(n, "sncr", 2)
    n = len(P := P[samp(blur(z, 20) - blur(z, 4), P[:, 0], P[:, 1]) + r.normal(0, 1.2, n) > 2.2])
    rad = np.exp(r.uniform(np.log(1.8), np.log(6.5), n))
    stones(c, r, P, rad, samp(z, P[:, 0], P[:, 1]) - rad * 0.3, 0, tall=0.6, rough=1.4)
    z = np.maximum(z, np.where(c.hit, blur(np.where(c.hit, c.z, z), 0.7), -99))
    ao = occlusion(z, ((5, 0.6), (16, 1.0), (46, 0.9)), 0.62)
    hol = sat((blur(z, 40) - z) / 13 + 0.36)
    v = 0.98 - 0.98 * hol + 0.05 * puff - 0.16 * (1 - ao)
    lab = ramp(v, [(0.0, "#B4CBE6"), (0.25, "#CBDCEF"), (0.52, "#E1EBF6"), (0.80, "#F1F6FB"), (1.0, "#FBFCFC")])
    lab = T.down(lab, ss)
    gx, gy = grad_xy(blur(z, 9))
    ang = T.down((np.arctan2(gy, gx) + np.pi / 2).astype(F), ss)
    ang = np.where(np.hypot(*[T.down(q, ss) for q in (gx, gy)]) < 0.05, 0.42, ang)
    lab = paint(lab, ang, 70, 17, cover=2.4, seed=12, jl=0.0065, jc=0.0016, amount=0.8, edge=0.07, streak=0.009)
    lab, rel = paint(lab, ang, 34, 8, cover=1.0, seed=13, jl=0.006, jc=0.0014, amount=0.5, edge=0.05, streak=0.009, relief=True)
    h = norm01(blur(z, 0.8), 0.1, 99.9)
    nr = normal(blur(z + 0.2 * T.up(rel, ss), 0.9), 0.60, limit=1.1)
    # sparkle: single final pixels, brighter in loose clusters
    fl = rng("flake").random((1024, 1024), dtype=F)
    near = 0.35 + 0.65 * smooth(-0.3, 0.5, fbm(12, 3, seed="flk", W=1024, H=1024))
    sm = T.down(0.34 + 0.05 * puff, ss)
    sm = np.where(fl < 0.011 * near, 0.72 + 0.28 * rng("flake2").random((1024, 1024), dtype=F), sm)
    lab[..., 0] += 0.010 * (fl < 0.011 * near)
    return save(GROUP, "snow_fresh", lab, h, nr, sm, 0.45 + 0.55 * ao)


def grad_xy(a):
    return T.grad(a)


BUILD = {f.__name__: f for f in (grass_meadow, grass_dry, forest_floor, dirt_path, sand_beach, rock_cliff, snow_fresh, pebble_shore, cobble_village, moss_rock, moss_cushion)}
