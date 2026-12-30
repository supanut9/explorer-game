"""Living surfaces of the Materials group: barks (trunk axis along V), leaf mass, fur and whale skin.
Tileable 1024 x 1024, about 1 m, light and close to neutral so the engine can tint them."""
import numpy as np

import leaves
import swtex as T
from materials import X, Y
from swtex import (F, TAU, Buf, arc_spines, blur, brush_cut, canvas, cell_edge, cells, curvature, fbm, grad, hx, kuwahara, lerp, normal, norm01,
                   occlusion, paint, perlin, ramp, rng, samp, sat, save, scatter, shift, slope_blur, smooth, streaks, warp, white)
from terrain import chips, dice, slope

GROUP = "Materials"
UP = np.pi / 2


# ------------------------------------------------------------------ oak
def upright(seed, n, size, slope_=0.42):
    """Hewn flakes that stand upright (the cliff flakes, turned by a quarter)."""
    a, i = chips(seed, n, size, slope_)
    return a.T.copy(), i.T.copy()


def ridges(r, lanes, lo, hi, width, join=0.62, sway=16, seed="r"):
    """Long ridges in side-by-side lanes along V. Many lean over and run into the neighbouring lane, which gives the
    braided net of old bark. Every lane closes exactly over the tile border."""
    lane = 1024 / lanes
    P, W, L_ = [], [], []
    s = np.linspace(0, 1, 13)
    for k in range(lanes):
        cuts = []
        while sum(cuts) < 1024 - lo * 0.6:
            cuts.append(r.uniform(lo, hi))
        cuts = np.array(cuts) * 1024 / sum(cuts)
        y0 = r.random() * 1024 + np.concatenate([[0], np.cumsum(cuts)[:-1]])
        for y, L in zip(y0, cuts):
            a, b = (r.choice([-1, 1]) * lane * r.uniform(0.35, 0.62) * (r.random() < join) for _ in range(2))
            x = (k + 0.5) * lane + r.normal(0, lane * 0.07) + a * (1 - s / 0.30).clip(0, 1) ** 1.3 + b * ((s - 0.70) / 0.30).clip(0, 1) ** 1.3
            P.append(np.stack([x + np.cumsum(r.normal(0, 1.6, 13)), y + (s - 0.5) * L * 1.10 + L / 2], 1))
            W.append(width * r.uniform(0.74, 1.20) * (0.30 + 0.70 * np.minimum(1, np.minimum(s, 1 - s) * 5.0) ** 0.8))
            L_.append(L)
    P, W, L_ = np.array(P), np.array(W), np.array(L_)
    P[..., 0] += sway * samp(perlin(2, 2, seed=(seed, "sway")) + 0.5 * perlin(4, 3, seed=(seed, "sway2")), P[..., 0], P[..., 1])
    n = len(P)
    b = Buf()
    b.ribbons(P, W, r.normal(0, 4, n), arch=26, die=np.floor(r.random(n) * 4000), val=r.normal(0, 1, n), L=L_ * 1.1, hw=W.max(1))
    return b


def bark_oak(ss=2):
    canvas(1024, ss=ss)
    r = rng("oak")
    k1, _ = upright("oakw1", 420, 27, 0.5)
    k2, _ = upright("oakw2", 420, 27, 0.5)
    c2, id2 = upright("oakfl", 1300, 21, 0.45)
    b = ridges(r, 13, 260, 620, 47, seed="oak")
    # look the ridges up through a chipped warp, so their edges break in corners instead of running smooth
    x, y = np.broadcast_to(X(), b.z.shape) + 0.62 * k1 + 5 * fbm(7, 3, seed="ow1", sy=0.6), np.broadcast_to(Y(), b.z.shape) + 0.5 * k2
    iy, ix = (y * ss).astype(int) % T.G.H, (x * ss).astype(int) % T.G.W
    pull = lambda a: a[iy, ix]
    hit, t, s, die, L, val, hw = pull(b.hit), pull(b.t), pull(b.s), pull(b.at("die")), pull(b.at("L", 300.0)), pull(b.at("val")), pull(b.at("hw", 40.0))
    # each ridge is broken across into blocks; a block tilts and sits a little higher or lower than the next one
    every = 62 + 74 * dice(die, 3.6)
    g = s * L / every + 0.42 * t * (dice(die, 6.0) - 0.5) * 2 + 0.34 * fbm(7, 3, 0.5, seed="ocr") + 0.012 * k1 + dice(die, 2.0) * 5
    cell = np.floor(g)
    blk = np.mod(cell, 997) + die * 1.37
    gap = np.minimum(g - cell, 1 - (g - cell)) * every
    deep = dice(np.floor(g + 0.5) + die * 1.91, 4.4)
    side = (1 - np.abs(t)) * hw
    fade = smooth(-0.9, 0.3, np.where(dice(np.floor(g + 0.5) + die * 2.3, 1.7) < 0.5, t, -t) + 1.2 * (deep - 0.4))
    notch = np.maximum(1 - gap / (3.0 + 5.0 * deep), 0) * (deep > 0.30) * fade
    bevel = np.minimum(side / (10 + 9 * dice(blk, 3.1)), 1)
    lev = 4.4 * (dice(blk, 1.1) - 0.5) * 2 + 9.0 * (dice(blk, 5.1) - 0.5) * t + 8.0 * (dice(blk, 8.1) - 0.5) * (g - cell - 0.5)
    lay = slope(fbm(9, 5, 0.58, seed="olay", sx=2.0, sy=0.40), 11, 7)
    fine = slope(fbm(26, 4, 0.55, seed="ofine", sx=1.8, sy=0.30), 5, 5)
    top = np.where(hit, bevel, 0).astype(F)
    floor_ = 3.4 * lay + 1.4 * fine + 0.5 * np.minimum(c2, 3)
    z = np.where(hit, top * (31 + 3 * val + lev) - 11 * notch * top, 0) + top * (0.95 * np.minimum(c2, 3) + 2.9 * lay + 1.1 * fine) + (1 - top) * floor_
    split = smooth(0.84, 0.99, 1 - np.abs(warp(perlin(24, 4, seed="osp"), 0.35 * k1, 0 * k1))) * smooth(0.05, 0.5, fbm(6, 3, seed="ospm", sy=0.6)) * top
    z = z - 4.0 * split
    z = 0.7 * z + 0.3 * blur(z, 1.4)
    ao = occlusion(z, ((3, 0.6), (10, 0.9), (28, 0.8)), 0.27)
    cv = curvature(blur(z, 0.9), 3.4)
    p1, q2 = dice(blk, 2.9), dice(id2, 5.1)
    v = 0.17 + 0.42 * smooth(0, 36, z) + 0.11 * (p1 - 0.5) + 0.075 * (q2 - 0.5) + 0.05 * fine + 0.07 * lay + 0.10 * np.maximum(cv, 0) - 0.03 * np.maximum(-cv, 0) + 0.05 * fbm(4, 4, seed="ov")
    lab = ramp(v, [(0.0, "#4A3E33"), (0.20, "#6E5F51"), (0.42, "#9A8B7A"), (0.64, "#BAAC9A"), (0.85, "#D3C7B6"), (1.0, "#E6DDCF")])
    lab = shift(lab, da=0.006 * (dice(blk, 7.7) - 0.5), db=0.013 * (dice(blk, 9.2) - 0.5) + 0.006 * fbm(5, 4, seed="oh"))
    lich = smooth(0.62, 1.10, fbm(7, 5, 0.6, seed="olich") + 0.25 * cv) * top
    lab = lerp(lab, hx("#BEC2AB"), 0.38 * lich)
    k = 1 - ao
    lab = shift(lab, dl=-0.24 * k - 0.05 * split, da=0.004 * k, db=0.003 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.2, keep=0.35)
    a = T.down((UP + 0.5 * (p1 - 0.5) + 0.25 * fbm(5, 3, seed="oa")).astype(F), ss)
    lab, rel = paint(lab, a, 52, 10, cover=2.1, seed=41, jl=0.018, jc=0.0045, amount=0.58, edge=0.075, streak=0.030, relief=True)
    lab = paint(lab, a, 28, 5, cover=1.3, seed=42, jl=0.015, jc=0.004, amount=0.45, edge=0.06, streak=0.026)
    z = z + 0.6 * T.up(rel, ss)
    n = normal(blur(z, 0.9), 0.58, limit=1.4)
    return save(GROUP, "bark_oak", lab, norm01(blur(z, 0.7), 0.3, 99.8), n, 0.18 + 0.06 * top, 0.18 + 0.82 * ao)


# ------------------------------------------------------------------ pine
def bark_pine(ss=2):
    canvas(1024, ss=ss)
    r = rng("pine")
    k1, _ = upright("pinew1", 420, 28, 0.5)
    k2, _ = upright("pinew2", 420, 28, 0.5)
    # tall plates, close together, with angular outlines
    P = scatter(46, "pplate", 7, ay=0.42)
    d, i = cells(P, 5, 0.75 * k1 + 11 * fbm(5, 3, seed="pw1"), 0.75 * k2 + 11 * fbm(5, 3, seed="pw2"), 1.0, 0.42)
    e = cell_edge(P, d, i, 1.0, 0.42, round_=2.5) + 0.35 * np.minimum(k2, 4) + 3.0 * fbm(18, 3, seed="pj")
    who = i[..., 0]
    # the thin scales that build a plate, like a jigsaw; each one is a rough polygon lying on the ones below, and the
    # higher it lies the further it stays away from the joint, so plates end in broken steps
    n = 2100
    q = scatter(n, "pscale", 3)
    sz = np.exp(r.uniform(np.log(14), np.log(46), n))
    m = 7
    a = np.sort(r.random((n, m)), 1) * TAU
    c = sz[:, None] * r.uniform(0.55, 1.0, (n, m))
    ca, sa = np.cos(a).astype(F), np.sin(a).astype(F) * 0.58
    lvl = r.random(n) * 9
    f = Buf()

    def fn(j, dx, dy):
        w = c[j, 0] - dx * ca[j, 0] - dy * sa[j, 0]
        for k in range(1, m):
            w = np.minimum(w, c[j, k] - dx * ca[j, k] - dy * sa[j, k])
        E = e[((q[j, 1] + dy) * ss).astype(int) % T.G.H, ((q[j, 0] + dx) * ss).astype(int) % T.G.W]
        return np.where((w > 0) & (E > 2 + lvl[j] * 2.3), lvl[j] + np.minimum(w, 5) * 0.12, -np.inf), w, dy
    f.patches(q[:, 0], q[:, 1], sz * 1.8, fn, wob=(6 * fbm(16, 4, 0.6, seed="ps1"), 6 * fbm(16, 4, 0.6, seed="ps2")), die=r.random(n) * 1000, val=r.normal(0, 1, n))
    rim = np.exp(-np.maximum(f.s, 0) / 2.2)
    die, fz = f.at("die"), np.where(f.hit, f.z, 0)
    fine = slope(fbm(24, 4, 0.55, seed="pfine", sy=0.6), 5, 5)
    terr = 17 * (1 - np.exp(-np.maximum(e - 0.5, 0) / 5.5))
    top = smooth(5, 14, terr)
    split = smooth(0.88, 0.99, 1 - np.abs(warp(perlin(14, 4, seed="psp"), 0.5 * k1, 0 * k1))) * smooth(0.10, 0.5, fbm(6, 3, seed="pspm")) * top
    z = terr + top * (1.05 * fz + 4.0 * (dice(who + 3.1, 1.0) - 0.5) + 0.8 * fine - 4.0 * split) + (1 - top) * (1.6 * fine + 2.4 * fbm(9, 4, seed="pdeep"))
    ao = occlusion(z, ((2.5, 0.8), (8, 0.8), (24, 0.8)), 0.32)
    cv = curvature(blur(z, 0.9), 3.2)
    cols = np.stack([hx(x) for x in ("#C39A83", "#B78C74", "#D2B29C", "#AB8775", "#C9A692", "#B69789", "#D8BFAE", "#BE917C")])
    wts = np.cumsum([.18, .14, .14, .12, .14, .12, .08, .08])
    lab = cols[np.minimum(np.searchsorted(wts, dice(die, 3.3) * 0.9999), 7)]
    lab = shift(lab, dl=0.020 * f.at("val") + 0.055 * (dice(who + 3.1, 5.0) - 0.5) + 0.012 * (fz - 5) + 0.014 * fine
                + 0.035 * rim * (f.t < 0) - 0.030 * rim * (f.t > 0) + 0.045 * np.maximum(cv, 0))
    grey = smooth(-0.1, 0.8, fbm(5, 4, 0.55, seed="pgrey"))
    lab = lerp(lab, hx("#B7A9A0"), 0.42 * grey)
    dark = ramp(0.35 + 0.3 * fine + 0.3 * fbm(8, 3, seed="pdk"), [(0, "#4C372E"), (0.5, "#6F5244"), (1, "#93705F")])
    lab = lerp(dark, lab, top)
    k = 1 - ao
    lab = shift(lab, dl=-0.24 * k - 0.05 * split, da=0.005 * k, db=0.002 * k)
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.0, keep=0.35)
    a = UP + 0.9 * fbm(6, 3, seed="pa", W=1024, H=1024)
    lab = paint(lab, a, 40, 11, cover=2.0, seed=43, jl=0.015, jc=0.005, amount=0.56, edge=0.07, streak=0.022)
    lab, rel = paint(lab, a, 24, 5, cover=1.2, seed=44, jl=0.014, jc=0.004, amount=0.45, edge=0.055, streak=0.022, relief=True)
    z = z + 0.5 * T.up(rel, ss)
    n = normal(blur(z, 0.8), 0.62, limit=1.4)
    return save(GROUP, "bark_pine", lab, norm01(blur(z, 0.7), 0.3, 99.8), n, 0.20 + 0.08 * top, 0.20 + 0.80 * ao)


# ------------------------------------------------------------------ birch and cherry
def lenticels(r, n, lo, hi, thick, seed, rows=0, tilt=0.05):
    """Short lens-shaped marks across the trunk (along U), alone or in loose rows. Returns the Buf and a 0..1 lens."""
    P = scatter(n, seed, 3)
    if rows:
        ry = r.random(rows) * 1024
        k = r.integers(0, rows, n)
        near = r.random(n) < 0.72
        P[:, 1] = np.where(near, ry[k] + r.normal(0, 7, n) + 14 * samp(perlin(3, 3, seed=(seed, "row")), P[:, 0], ry[k]), P[:, 1])
    L = np.exp(r.uniform(np.log(lo), np.log(hi), n))
    a = r.normal(0, tilt, n)
    s = np.linspace(0, 1, 9)
    W = thick * (L / hi)[:, None] ** 0.45 * np.sin(np.pi * np.clip(s, 0.015, 0.985))[None] ** 0.75 * np.exp(r.normal(0, 0.24, (n, 1)))
    b = Buf()
    b.ribbons(arc_spines(P[:, 0] - np.cos(a) * L / 2, P[:, 1] - np.sin(a) * L / 2, a, L, r.normal(0, 0.10, n)), W, 0.0, arch=1.0, val=r.normal(0, 1, n))
    return b, np.where(b.hit, 1 - b.t ** 2, 0).astype(F)


def bark_birch(ss=2):
    canvas(1024, ss=ss)
    r = rng("birch")
    wob = 5 * fbm(4, 3, seed="bwob", sx=0.8, sy=2)
    band = fbm(3, 5, 0.55, seed="bband", sx=0.7, sy=5)
    hair = blur(white("bhair"), 40, 0.7)
    hair = samp(hair / hair.std(), np.broadcast_to(X(), wob.shape), np.mod(Y() + wob, 1024))
    z = 0.9 * fbm(3, 3, seed="bz") * 3 + 0.8 * band + 0.14 * hair
    # paper layers: strips have peeled off and show the peach coloured skin below
    n = 7
    P = scatter(n, "peel", 12)
    L, H = r.uniform(150, 430, n), r.uniform(5, 13, n)
    s = np.linspace(0, 1, 25)
    b = Buf()
    env = np.sin(np.pi * s) ** 0.8
    W = H[:, None] * env[None] * np.clip(1 + np.cumsum(r.normal(0, 0.30, (n, 25)), 1) * 0.6, 0.12, 2.2)
    b.ribbons(arc_spines(P[:, 0] - L / 2, P[:, 1], r.normal(0, 0.05, n), L, r.normal(0, 0.10, n), 25), W, 0.0, arch=1.0, hw=H)
    ex, ey = 5 * fbm(20, 4, 0.6, seed="pe1"), 4 * fbm(20, 4, 0.6, seed="pe2")
    e = samp(np.where(b.hit, (1 - np.abs(b.t)) * b.at("hw"), -1.5).astype(F), np.broadcast_to(X(), z.shape) + ex, np.broadcast_to(Y(), z.shape) + ey)
    tt = samp(np.where(b.hit, b.t, 0).astype(F), np.broadcast_to(X(), z.shape) + ex, np.broadcast_to(Y(), z.shape) + ey)
    skin = smooth(-0.4, 1.0, e)
    curl = np.exp(-((e + 0.2) / 2.6) ** 2) * (e < 1.2)
    # the curled-up lip of paper along the lower edge of a peel
    z = z - 3.0 * skin + 2.2 * blur(curl * (tt >= 0), 1.0)
    lb, lens = lenticels(r, 340, 9, 96, 3.1, "blen", rows=16)
    lb2, lens2 = lenticels(r, 420, 4, 20, 1.3, "blen2")
    mark = np.maximum(smooth(0.10, 0.75, lens), 0.6 * smooth(0.2, 0.8, lens2))
    rim = np.maximum(blur(lens, 2.2) - lens * 0.7, 0)
    z = z + 1.6 * rim - 1.5 * mark
    # old branch scars: a rough dark eye with two drooping brows
    m = 3
    c = scatter(m, "scar", 16)
    R = np.array([50.0, 28, 38])
    u = np.linspace(-1, 1, 21)
    lean = np.array([0.16, -0.22, 0.10])[:, None] * R[:, None] * u
    eye = np.stack([c[:, None, 0] + u * R[:, None] * 0.95, c[:, None, 1] + 0.10 * R[:, None] * (u * u) + lean], -1)
    brow = np.stack([c[:, None, 0] + u * R[:, None] * 2.1, c[:, None, 1] + R[:, None] * (-0.60 + 1.15 * np.abs(u) ** 1.35) + lean * 1.6], -1)
    we, wb = R[:, None] * 0.40 * np.cos(u * np.pi / 2)[None] ** 0.8, R[:, None] * 0.085 * (1 - np.abs(u) ** 2.4)[None] * np.exp(r.normal(0, 0.35, (m, 21)))
    d = Buf()
    d.ribbons(np.concatenate([eye, brow]), np.concatenate([we, wb]) + 7, 0.0, arch=1.0, step=0.5, hw=np.concatenate([we, wb]).max(1) + 7)
    dist = np.where(d.hit, (1 - np.abs(d.t)) * d.at("hw") - 7, -8).astype(F)
    f = samp(dist, np.broadcast_to(X(), z.shape) + 9 * fbm(18, 4, 0.65, seed="sc1"), np.broadcast_to(Y(), z.shape) + 9 * fbm(18, 4, 0.65, seed="sc2"))
    scar = smooth(-1.5, 2.5, f)
    halo = np.exp(-np.maximum(-f, 0) / 4.0) * (f > -7.9) * (1 - scar)
    rough = slope(fbm(26, 4, 0.6, seed="bro", sx=1.4, sy=0.8), 5, 5)
    z = z * (1 - scar) + scar * (2.4 + 2.6 * rough) + 1.6 * halo
    ao = occlusion(z, ((2.5, 0.9), (8, 0.7)), 0.55)
    v = 0.66 + 0.10 * band + 0.035 * hair + 0.06 * fbm(4, 4, seed="bv")
    lab = ramp(v, [(0.0, "#C9BDAE"), (0.35, "#DED5C8"), (0.62, "#ECE6DB"), (0.85, "#F6F2EA"), (1.0, "#FCFAF5")])
    blush = smooth(0.1, 0.9, fbm(4, 4, seed="bbl", sx=0.7, sy=2.2))
    lab = shift(lab, dl=-0.012 * blush, da=0.007 * blush, db=0.010 * blush)
    ash = smooth(0.2, 1.0, fbm(3, 4, seed="bash", sx=0.6, sy=2.0))
    lab = shift(lab, dl=-0.045 * ash, db=-0.006 * ash)
    under = ramp(0.5 + 0.10 * hair + 0.25 * band, [(0, "#C99E7B"), (0.5, "#DDB996"), (1, "#EBD0B3")])
    lab = lerp(lab, under, skin)
    lab = shift(lab, dl=0.035 * curl * (tt >= 0) - 0.10 * np.exp(-np.maximum(e, 0) / 2.0) * skin * (tt > 0))
    ink = ramp(0.45 + 0.35 * rough + 0.08 * lb.at("val"), [(0, "#2F2A28"), (0.5, "#4A423D"), (1, "#75695F")])
    lab = shift(lab, dl=0.020 * np.minimum(rim * 3, 1))
    lab = lerp(lab, ink, np.maximum(0.88 * mark, 0.94 * scar))
    lab = shift(lab, dl=-0.09 * halo, da=0.004 * halo, db=0.010 * halo)
    lab = shift(lab, dl=-0.18 * (1 - ao))
    lab = T.down(lab, ss)
    a = 0.10 * fbm(4, 2, seed="ba", W=1024, H=1024)
    lab, rel = paint(lab, a, 74, 11, cover=2.0, seed=45, jl=0.010, jc=0.0035, amount=0.60, edge=0.055, streak=0.017, relief=True)
    z = z + 0.35 * T.up(rel, ss)
    n = normal(blur(z, 0.8), 0.80, limit=1.2)
    return save(GROUP, "bark_birch", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.34 - 0.14 * np.maximum(mark, scar), 0.35 + 0.65 * ao)


def bark_cherry(ss=2):
    canvas(1024, ss=ss)
    r = rng("cherry")
    wob = 9 * fbm(3, 3, seed="cwob", sx=0.8, sy=1.6)
    y = np.mod(Y() + wob, 1024)
    x = np.broadcast_to(X(), y.shape)
    # satin bands of uneven width; each band has its own tone and swells a little
    edges = np.sort(np.concatenate([r.uniform(0, 1024, 17)]))
    edges = np.unique(np.round(edges))
    j = np.searchsorted(edges, y) % len(edges)
    lo = edges[(j - 1) % len(edges)]
    wide = np.mod(edges[j] - lo, 1024)
    u = np.mod(y - lo, 1024) / np.maximum(wide, 1)
    swell = np.sin(np.pi * np.clip(u, 0, 1)) ** 0.7
    tone = r.normal(0, 1, len(edges))[j]
    silk = blur(white("silk"), 60, 0.9)
    silk = samp(silk / silk.std(), x, y)
    wr = blur(white("cwr"), 26, 2.4)
    wr = samp(wr / wr.std(), x, y)
    lb, lens = lenticels(r, 210, 26, 150, 6.6, "clen", rows=15, tilt=0.03)
    lb2, lens2 = lenticels(r, 460, 5, 24, 2.0, "clen2")
    corky = slope(fbm(30, 4, 0.6, seed="cork", sx=0.8, sy=1.2), 4, 4)
    split = smooth(0.80, 1.0, lens) * smooth(-0.2, 0.3, blur(white("csp"), 9, 0.8) * 14)
    # loose papery strips curling away
    n = 10
    P = scatter(n, "cpeel", 12)
    L = r.uniform(110, 300, n)
    s = np.linspace(0, 1, 21)
    env = np.minimum(1, np.minimum(s, 1 - s) * 6) ** 0.6
    W = r.uniform(5, 13, n)[:, None] * env[None] * np.clip(1 + np.cumsum(r.normal(0, 0.15, (n, 21)), 1) * 0.5, 0.5, 1.5)
    b = Buf()
    b.ribbons(arc_spines(P[:, 0] - L / 2, P[:, 1], r.normal(0, 0.03, n), L, r.normal(0, 0.06, n), 21), W, 0.0, arch=0.0)
    strip = np.where(b.hit, 0.5 + 0.5 * b.t, 0).astype(F)
    z = 1.8 * swell * np.minimum(wide / 60, 1.4) + 0.50 * wr + 0.20 * silk + 2.2 * fbm(3, 3, seed="cz")
    z = z + 4.4 * lens ** 0.7 * (1 + 0.16 * corky) - 2.4 * split + 1.3 * lens2 + 2.6 * strip * b.hit
    ao = occlusion(z, ((2.5, 0.8), (8, 0.8), (22, 0.4)), 0.50)
    v = 0.52 + 0.055 * tone + 0.10 * swell + 0.035 * silk + 0.030 * wr + 0.07 * fbm(4, 4, seed="cv")
    lab = ramp(v, [(0.0, "#8C776C"), (0.28, "#A99487"), (0.52, "#C1AE9F"), (0.76, "#D7C8BA"), (1.0, "#EADFD3")])
    lab = shift(lab, da=0.003 * tone, db=0.005 * fbm(4, 3, seed="ch"))
    cork = ramp(0.5 + 0.22 * corky + 0.06 * lb.at("val") + 0.25 * (lens - 0.5), [(0, "#A07C60"), (0.5, "#C9A683"), (1, "#E6CDAE")])
    lab = lerp(lab, cork, 0.92 * smooth(0.05, 0.45, lens))
    lab = lerp(lab, hx("#D9C0A4"), 0.7 * smooth(0.2, 0.7, lens2))
    lab = shift(lab, dl=-0.16 * split - 0.05 * np.exp(-((lens - 0.02) / 0.10) ** 2) * (blur(lens, 1.5) > 0.03))
    lab = shift(lab, dl=0.05 * strip * b.hit, da=0.003 * b.hit, db=0.008 * b.hit)
    k = 1 - ao
    lab = shift(lab, dl=-0.22 * k, da=0.006 * k)
    lab = T.down(lab, ss)
    a = 0.06 * fbm(4, 2, seed="ca", W=1024, H=1024)
    lab, rel = paint(lab, a, 92, 11, cover=2.0, seed=46, jl=0.012, jc=0.004, amount=0.60, edge=0.06, streak=0.020, relief=True)
    z = z + 0.35 * T.up(rel, ss)
    n = normal(blur(z, 0.8), 0.80, limit=1.2)
    return save(GROUP, "bark_cherry", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.46 + 0.05 * silk - 0.26 * smooth(0.05, 0.4, lens), 0.30 + 0.70 * ao)


# ------------------------------------------------------------------ leaf mass
def leaf_mass(ss=3):
    canvas(1024, ss=ss)
    r = rng("mass")
    kinds = ("bush", "cherry", "lance")
    b = Buf()
    # little sprays: a handful of leaves round a shared growing point, tips outwards, inner leaves on top
    for layer, (n, z0) in enumerate(((190, 0), (190, 16), (150, 32))):
        c = scatter(n, ("spray", layer), 6)
        k = r.integers(7, 11, n)
        who = np.repeat(np.arange(n), k)
        m = len(who)
        j = np.arange(m) - np.repeat(np.cumsum(k) - k, k)
        a = r.random(n)[who] * TAU + j * 2.39996 + r.normal(0, 0.22, m)
        size = (60 - 3.4 * j) * np.exp(r.normal(0, 0.10, m)) * np.exp(r.normal(0, 0.10, n))[who]
        off = 5 + 1.2 * (8 - j).clip(0, 8)
        x, y = c[who, 0] + np.cos(a) * off, c[who, 1] + np.sin(a) * off
        z = z0 + j * 1.5 + r.random(n)[who] * 9
        kd = np.where(r.random(n)[who] < 0.62, 0, 1)
        val, hue = r.normal(0, 1, n)[who] * 0.6 + r.normal(0, 1, m) * 0.8, r.normal(0, 1, n)[who] * 0.7 + r.normal(0, 1, m) * 0.7
        for g in (0, 1):
            q = kd == g
            leaves.stamp(b, kinds[g], x[q], y[q], a[q], size[q] * (1.0 if g == 0 else 1.05), z[q], r, bend=r.normal(0, 0.30, q.sum()), roll=np.clip(r.normal(0.06, 0.13, q.sum()), 0, 0.5),
                         fold=r.uniform(-0.02, 0.10, q.sum()), curl=r.uniform(-1.0, 0.1, q.sum()), lift=r.uniform(3, 9, q.sum()), thick=0.040, stalk=0.14, stalk_w=0.022,
                         tag=g, val=val[q], hue=hue[q], layer=layer, j=j[q])
    s, t = b.s, b.t
    f = leaves.paint_field(b, {0: kinds[0], 1: kinds[1]})
    z = np.where(b.hit, b.z + leaves.relief(b, f), -10)
    z = np.maximum(z, -10)
    ao = occlusion(z, ((3, 0.6), (10, 1.0), (28, 0.8)), 0.36)
    q = np.minimum(f["q"], 1)
    v = 0.36 + 0.115 * b.at("layer") + 0.055 * b.at("val") + 0.10 * (s - 0.4) + 0.012 * b.at("j")
    v = v + 0.045 * f["side"] + 0.13 * f["rib"] + 0.06 * f["vein"] + 0.05 * (f["bulge"] - 0.6) - 0.05 * smooth(0.65, 0.97, q) + 0.08 * smooth(0.94, 1.0, q) + 0.16 * streaks(b.id, s, t * 2.2, 3)
    lab = ramp(v, [(0.0, "#5C6650"), (0.25, "#808C6C"), (0.5, "#A4AF8A"), (0.75, "#C5CDA9"), (1.0, "#E3E7CD")])
    lab = shift(lab, da=-0.004 * b.at("hue"), db=0.010 * b.at("hue"))
    lab = np.where(b.hit[..., None], lab, hx("#4E5744"))
    k = 1 - ao
    lab = shift(lab, dl=-0.25 * k, da=-0.002 * k, db=-0.008 * k)
    lab = T.down(lab, ss)
    lab = paint(lab, T.down(np.where(b.hit, b.at("ang") + b.at("bend") * s, 0), ss), 22, 6, cover=1.8, seed=47, jl=0.012, jc=0.004, amount=0.45, edge=0.055, streak=0.018)
    n = normal(blur(z, 0.8), 0.42, limit=1.1)
    return save(GROUP, "leaf_mass", lab, norm01(blur(z, 0.7), 0.5, 99.8), n, 0.34 + 0.10 * (1 - q ** 2), 0.18 + 0.82 * ao)


# ------------------------------------------------------------------ fur and skin
def fur_soft(ss=2):
    canvas(1024, ss=ss)
    r = rng("fur")
    flow = (UP + 0.34 * perlin(3, 2, seed="fl1") + 0.20 * perlin(6, 5, seed="fl2")).astype(F)
    b = Buf()
    s = np.linspace(0, 1, 11)
    soft = brush_cut(5, dry=0.62, tail=0.55)
    # soft pointed tufts that overlap like shingles: roots tucked under, tips lifted and frayed into hairs
    for layer, (n, L0, w0, z0) in enumerate(((1500, 150, 17, 0), (1700, 124, 13, 3), (1500, 92, 8.5, 6), (2600, 66, 3.6, 8))):
        P = scatter(n, ("tuft", layer), 5 if layer < 3 else 2)
        a = samp(flow, P[:, 0], P[:, 1]) + r.normal(0, 0.10, n)
        L = L0 * np.exp(r.normal(0, 0.15, n))
        W = w0 * np.exp(r.normal(0, 0.16, n))[:, None] * (np.minimum(1, s * 2.4 + 0.35) * (1 - s ** 1.7) ** 0.85)[None]
        z = (z0 + r.random(n) * 4)[:, None] + 9 * s[None]
        b.ribbons(arc_spines(P[:, 0] - np.cos(a) * L / 2, P[:, 1] - np.sin(a) * L / 2, a, L, r.normal(0, 0.24, n), 11), W, z, arch=2.6 if layer < 3 else 0.8, cut=soft,
                  val=r.normal(0, 1, n), hue=r.normal(0, 1, n), layer=layer)
    hair = streaks(b.id, b.s, b.t, 4)
    z = np.where(b.hit, b.z, 0) + 1.5 * hair
    z = 0.7 * z + 0.3 * blur(z, 1.6)
    ao = occlusion(z, ((3, 0.6), (9, 0.8), (24, 0.6)), 0.34)
    big = fbm(5, 3, seed="fv", sy=0.7)
    v = 0.46 + 0.20 * b.s ** 1.3 + 0.026 * b.at("val") + 0.30 * hair + 0.05 * (1 - b.t ** 2) + 0.085 * big
    lab = ramp(v, [(0.0, "#A39686"), (0.28, "#BFB3A3"), (0.52, "#D5CBBC"), (0.76, "#E8E0D4"), (1.0, "#F7F2EA")])
    lab = shift(lab, da=0.0012 * b.at("hue"), db=0.0030 * b.at("hue") + 0.004 * big)
    k = 1 - ao
    lab = shift(lab, dl=-0.18 * k, da=0.003 * k, db=0.004 * k)
    lab = T.down(lab, ss)
    lab = paint(lab, T.down(flow, ss), 56, 5, cover=1.8, seed=48, jl=0.014, jc=0.0028, amount=0.50, edge=0.06, streak=0.026)
    n = normal(blur(z, 0.9), 0.42, limit=1.0)
    return save(GROUP, "fur_soft", lab, norm01(blur(z, 0.7), 0.3, 99.8), n, 0.22 + 0.10 * b.s, 0.40 + 0.60 * ao)


def whale_skin(ss=2):
    canvas(1024, ss=ss)
    r = rng("whale")
    # soft cloudy mottling pulled along the body (U), then a scatter of round freckles
    m1 = slope_blur(fbm(4, 5, 0.5, seed="wm1", sx=0.7, sy=1.5), fbm(4, 3, seed="wm2"), 38, 8, "avg")
    m2 = slope(fbm(9, 4, 0.5, seed="wm3", sx=0.7, sy=1.2), 14, 7)
    n = 1100
    P = scatter(n, "freckle", 2)
    dens = smooth(-0.35, 0.55, samp(fbm(4, 3, seed="wfd"), P[:, 0], P[:, 1]))
    P = P[r.random(n) < 0.12 + 0.88 * dens]
    n = len(P)
    R = np.exp(r.uniform(np.log(1.8), np.log(10), n))
    b = Buf()
    b.patches(P[:, 0], P[:, 1], R * 1.6 + 3, lambda i, dx, dy: (np.where((q := (dx / R[i] / 1.25) ** 2 + (dy / R[i]) ** 2) < 1.6, 1 - q, -np.inf), q, 0),
              wob=(2.4 * fbm(22, 3, seed="wf1"), 2.4 * fbm(22, 3, seed="wf2")), val=r.random(n))
    spot = np.where(b.hit, smooth(-0.35, 0.45, b.z), 0) * (0.35 + 0.65 * b.at("val"))
    # long healed scratches, some in parallel pairs
    k = 40
    q = scatter(k, "wscr", 6)
    a, L, bd = r.normal(0, 0.55, k), r.uniform(120, 460, k), r.normal(0, 0.5, k)
    off = np.concatenate([np.zeros(k), r.uniform(7, 13, k)])
    both = np.concatenate([np.ones(k, bool), r.random(k) < 0.45])
    ii = np.tile(np.arange(k), 2)[both]
    off = off[both]
    s = np.linspace(0, 1, 13)
    Q = arc_spines(q[ii, 0] - np.sin(a[ii]) * off, q[ii, 1] + np.cos(a[ii]) * off, a[ii] + r.normal(0, 0.012, len(ii)), L[ii] * r.uniform(0.7, 1.0, len(ii)), bd[ii], 13)
    c = Buf()
    c.ribbons(Q, r.uniform(1.0, 2.5, len(ii))[:, None] * np.sin(np.pi * np.clip(s, 0.02, 0.98))[None] ** 0.6 + 0.2, 0.0, arch=1.0, val=r.random(len(ii)))
    scr = np.where(c.hit, 1 - c.t ** 2, 0) * (0.45 + 0.55 * c.at("val")) * smooth(-0.9, 0.1, fbm(9, 3, seed="wsm"))
    # shallow creases along the body
    cr = 1 - np.abs(warp(perlin(3, 15, seed="wcr"), 24 * fbm(4, 3, seed="wc1"), 24 * fbm(4, 3, seed="wc2")))
    cr = smooth(0.90, 1.0, cr) * smooth(-0.1, 0.5, fbm(4, 3, seed="wcm"))
    pore = smooth(2.0, 3.0, white("wpo", 1.0))
    z = 3.0 * m1 + 1.0 * m2 + 0.55 * spot + 0.75 * scr - 1.9 * cr - 0.5 * pore + 0.10 * white("wg", 0.9)
    ao = occlusion(z, ((3, 0.7), (12, 0.6)), 0.6)
    v = 0.50 + 0.22 * m1 + 0.12 * m2 + 0.15 * spot + 0.24 * scr - 0.10 * cr - 0.05 * pore
    lab = ramp(v, [(0.0, "#8794A0"), (0.3, "#A3AFB9"), (0.55, "#BCC6CD"), (0.8, "#D5DCDF"), (1.0, "#ECEFEE")])
    lab = shift(lab, da=0.003 * m2, db=0.006 * fbm(4, 4, seed="wh") + 0.008 * spot)
    lab = shift(lab, dl=-0.17 * (1 - ao))
    lab = T.down(lab, ss)
    lab = kuwahara(lab, 2.6, keep=0.5)
    a = 0.55 * fbm(3, 2, seed="wa", W=1024, H=1024)
    lab, rel = paint(lab, a, 78, 17, cover=2.2, seed=49, jl=0.010, jc=0.003, amount=0.58, edge=0.050, streak=0.015, relief=True)
    n = normal(blur(z + 0.3 * T.up(rel, ss), 0.9), 0.75, limit=1.0)
    return save(GROUP, "whale_skin", lab, norm01(blur(z, 0.8), 0.2, 99.8), n, 0.62 + 0.06 * m2 - 0.12 * scr - 0.10 * cr, 0.45 + 0.55 * ao)


BUILD = {f.__name__: f for f in (bark_oak, bark_pine, bark_birch, bark_cherry, leaf_mass, fur_soft, whale_skin)}
