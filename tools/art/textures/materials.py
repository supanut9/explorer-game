"""Material set: tileable 1024 x 1024, each about 1 m, light and close to neutral so the engine can tint them."""
import numpy as np

import leaves
import swtex as T
from swtex import (F, TAU, Buf, arc_spines, blur, canvas, cell_edge, cells, curvature, fbm, flow_spines, grad, hx, kuwahara, lerp,
                   normal, norm01, occlusion, pack, paint, perlin, ramp, rng, samp, sat, save, scatter, shift, slope_blur, smooth,
                   spectral, streaks, warp, white, wrapd)
from terrain import chips, dice, jagged, paint_stones, polytopes, slab_planes, slope, stone_field, stones

GROUP = "Materials"


def X():
    return T.G.x


def Y():
    return T.G.y


def down(a):
    return T.down(a) if a.shape[1] > T.G.w else a


def flakes(r, P, R, seed, wob=5.0, more=(3, 7)):
    """Places where a skin broke away: each is a union of a few rough polygons, so outlines have corners and bays.
    Returns the distance to the broken edge in px (positive inside, -8 far outside)."""
    k = r.integers(more[0], more[1], len(P))
    who = np.repeat(np.arange(len(P)), k)
    n = len(who)
    off = r.normal(0, 0.52, (n, 2)) * R[who][:, None] * np.array([1.25, 0.8])
    rad = R[who] * r.uniform(0.30, 0.85, n)
    m = 7
    a = np.sort(r.random((n, m)), 1) * TAU
    c = rad[:, None] * r.uniform(0.62, 1.0, (n, m))
    ca, sa = np.cos(a).astype(F), np.sin(a).astype(F)
    b = Buf(-8.0)

    def fn(i, dx, dy):
        e = np.minimum(c[i, 0] - dx * ca[i, 0] - dy * sa[i, 0], 1.25 * rad[i] - np.hypot(dx, dy))
        for q in range(1, m):
            e = np.minimum(e, c[i, q] - dx * ca[i, q] - dy * sa[i, q])
        return np.where(e > -8, e, -np.inf), 0, 0
    w = (wob * fbm(14, 4, 0.6, seed=(seed, "a")), wob * fbm(14, 4, 0.6, seed=(seed, "b")))
    q = P[who] + off
    b.patches(q[:, 0], q[:, 1], 1.25 * rad + 9 + 2 * wob, fn, wob=w)
    return b.z.copy()


# ------------------------------------------------------------------ wood
def grain(seed, knots, spacing=26, sway=26):
    """Long grain along U that flows around knots. Returns f (px across the grain, wraps with V), knot data and flow angle."""
    r = rng("grain", seed)
    n = len(knots)
    y = Y() + sway * fbm(1, 3, 0.42, seed=(seed, "sw"), sx=1, sy=3) + 5 * fbm(3, 3, seed=(seed, "sw2"), sx=1, sy=3)
    x = np.broadcast_to(X(), y.shape)
    P = scatter(n, (seed, "knots"), 14, ay=1.6)
    P[:, 1] = np.mod(P[:, 1], 1024)
    f, near, kid, ang = y.copy(), np.full(y.shape, 9.0, F), np.zeros(y.shape, np.int32), np.zeros(y.shape, F)
    for k, R in enumerate(knots):
        dx, dy = wrapd(x - P[k, 0], 1024), wrapd(y - P[k, 1], 1024)
        q = np.sqrt((dx / 1.35) ** 2 + dy ** 2) / R
        far = np.sqrt((dx / 3.2) ** 2 + dy ** 2) / R
        f = f - dy * 0.92 / (1 + far ** 2.2) * smooth(9, 3, far)
        m = q < near
        near, kid = np.where(m, q, near), np.where(m, k, kid)
        ang = np.where(m, np.arctan2(dy, dx / 1.35), ang)
    return f.astype(F), near.astype(F), kid, ang.astype(F)


def along(n, x, f):
    """Look a streaky picture up in grain space, so its streaks follow the grain around the knots."""
    return samp(n, x, np.mod(f, 1024))


def wood(seed, knots, cols, dark, relief, ringn=38, sway=26):
    x = np.broadcast_to(X(), (T.G.H, T.G.W))
    f, near, kid, kang = grain(seed, knots, sway=sway)
    # growth rings: uneven spacing, soft on one side and sharp on the other
    pace = f / 1024 * ringn + 1.5 * samp(np.repeat(perlin(1, 7, seed=(seed, "pace"))[:, :1], T.G.W, 1), x, np.mod(f, 1024)) + 0.22 * fbm(2, 4, seed=(seed, "pw"), sx=1, sy=5)
    ring = np.floor(pace)
    fr = pace - ring
    late = fr ** 2.6 * smooth(1.0, 0.90, fr)
    tone = dice(np.mod(ring, ringn) + 3.3, 1.7) - 0.5
    fibre = along(white((seed, "fib"), sx=46, sy=0.75), x, f)
    fibre2 = along(white((seed, "fib2"), sx=16, sy=0.5), x, f)
    broad = along(fbm(2, 4, seed=(seed, "broad"), sx=1, sy=9), x, f)
    pore = smooth(1.75, 2.6, along(white((seed, "pore"), sx=9, sy=0.55), x, f)) * smooth(-0.3, 0.6, broad)
    # knots: tight rings, a dark rim, star cracks
    k = near < 1
    rr = near * 5.2 + 0.35 * np.sin(kang * 3 + kid) + 0.4 * fbm(20, 3, seed=(seed, "kr"))
    kr = rr - np.floor(rr)
    kfade = smooth(1.0, 0.86, near)
    halo = np.exp(-((near - 1.0) / 0.16) ** 2)
    star = np.exp(-(np.abs(np.sin(kang * 2 + kid * 1.3 + 0.5 * near)) * near / 0.045) ** 2) * smooth(0.95, 0.4, near)
    v = 0.62 - 0.40 * late + 0.16 * tone + 0.060 * fibre + 0.030 * fibre2 + 0.11 * broad - 0.20 * pore
    v = v - 0.10 * np.exp(-((near - 1) / 1.1) ** 2) * (near > 1)
    kv = 0.24 + 0.20 * kr ** 1.5 + 0.12 * near + 0.03 * fibre2 - 0.25 * star
    v = np.where(k, v + (kv - v) * kfade, v) - 0.16 * halo
    lab = ramp(v, cols)
    warm = kfade * 0.8 + 0.5 * halo
    lab = lerp(lab, lerp(lab, hx(dark), 0.5), warm * 0.55)
    z = relief * (0.9 * (0.55 - late) + 0.28 * fibre + 0.16 * fibre2 + 0.35 * tone - 0.9 * pore) + 1.4 * relief * (kfade * (0.6 + 0.35 * kr) - 0.7 * star) - 0.6 * relief * halo
    gx, gy = grad(blur(np.where(k, blur(f, 2), f), 2.5))
    ang = np.arctan2(-gx, gy)
    ang = np.arctan(np.tan(ang))
    return lab, z, ang.astype(F), f, dict(late=late, near=near, fibre=fibre, broad=broad)


def wood_grain(ss=2):
    canvas(1024, ss=ss)
    lab, z, ang, f, w = wood("wg", (40, 14, 26, 18), [(0, "#8F7354"), (0.25, "#B2987A"), (0.5, "#CDB899"), (0.72, "#DFCFB4"), (1.0, "#F0E5CF")], "#8A6143", 1.3, sway=62)
    ao = occlusion(z, ((2, 0.7), (6, 0.6)), 0.8)
    lab = shift(lab, dl=-0.12 * (1 - ao))
    lab = T.down(lab, ss)
    a = T.down(ang, ss)
    lab, rel = paint(lab, a, 120, 11, cover=2.4, seed=21, jl=0.016, jc=0.004, amount=0.62, edge=0.075, streak=0.026, relief=True)
    lab = paint(lab, a, 60, 5, cover=1.5, seed=22, jl=0.016, jc=0.004, amount=0.5, edge=0.065, streak=0.024)
    z = z + 0.35 * T.up(rel, ss)
    n = normal(blur(z, 0.7), 0.85, limit=1.0)
    return save(GROUP, "wood_grain", lab, norm01(blur(z, 0.6), 0.2, 99.8), n, 0.36 + 0.10 * w["late"], 0.35 + 0.65 * ao)


def splits(r, ang, n, lo, hi, width, seed):
    """Drying cracks that follow the grain: 0..1 depth."""
    P = scatter(n, seed, 6, ay=2.0)
    L = np.exp(r.uniform(np.log(lo), np.log(hi), n))
    Q = flow_spines(P, ang, L, 17)
    s = np.linspace(0, 1, 17)
    wob = np.cumsum(r.normal(0, 0.55, (n, 17)), 1)
    Q[:, :, 1] += wob - wob.mean(1, keepdims=True)
    W = width * (L / hi)[:, None] ** 0.6 * np.sin(np.pi * np.clip(s * 0.96 + 0.02, 0, 1))[None] ** 0.8 * np.exp(r.normal(0, 0.25, (n, 17)))
    b = Buf()
    b.ribbons(Q, W + 0.25, 0.0, arch=1.0)
    return np.where(b.hit, 1 - np.abs(b.t) ** 1.7, 0).astype(F)


def wood_weathered(ss=2):
    canvas(1024, ss=ss)
    r = rng("ww")
    lab, z, ang, f, w = wood("ww", (30, 21, 36, 16), [(0, "#7E776B"), (0.25, "#A39B8D"), (0.5, "#BFB7A8"), (0.72, "#D3CCBE"), (1.0, "#E8E3D8")], "#7A6A58", 2.3, ringn=30)
    c = np.maximum(splits(r, ang, 34, 120, 520, 4.4, "wsp"), 0.75 * splits(r, ang, 120, 30, 130, 2.0, "wsp2"))
    # softwood eroded between hard rings, splinters lifted beside the cracks
    lip = np.maximum(blur(c, 3.0) - c * 0.6, 0)
    x = np.broadcast_to(X(), z.shape)
    silver = along(fbm(2, 4, seed="silver", sx=1.5, sy=8), x, f)
    z = z + 1.5 * lip - 9.0 * c
    ao = occlusion(z, ((2.5, 0.8), (8, 0.7)), 0.55)
    lab = shift(lab, dl=0.030 * silver + 0.045 * lip - 0.20 * c, da=0.004 * c, db=-0.006 * silver + 0.010 * c)
    grey = smooth(0.0, 0.8, fbm(4, 4, seed="lich", sx=0.6))
    lab = shift(lab, da=-0.006 * grey, db=0.004 * grey)
    lab = shift(lab, dl=-0.20 * (1 - ao), db=0.004 * (1 - ao))
    lab = T.down(lab, ss)
    a = T.down(ang, ss)
    lab, rel = paint(lab, a, 110, 10, cover=2.2, seed=23, jl=0.017, jc=0.003, amount=0.58, edge=0.07, streak=0.028, relief=True)
    lab = paint(lab, a, 52, 4.5, cover=1.5, seed=24, jl=0.017, jc=0.003, amount=0.5, edge=0.06, streak=0.026)
    z = z + 0.4 * T.up(rel, ss)
    n = normal(blur(z, 0.7), 0.80, limit=1.2)
    return save(GROUP, "wood_weathered", lab, norm01(blur(z, 0.6), 0.2, 99.8), n, 0.18 + 0.06 * w["late"], 0.28 + 0.72 * ao)


# ------------------------------------------------------------------ plaster, stone, clay
def plaster(ss=2):
    canvas(1024, ss=ss)
    r = rng("plaster")
    # overlapping trowel sweeps: each is a shallow plane with a small ridge of pushed-up lime at its edge
    n = 170
    P = scatter(n, "trowel", 6)
    base = 0.5 * fbm(2, 2, seed="tra") * TAU
    a = samp(base.astype(F), P[:, 0], P[:, 1]) + r.normal(0, 0.55, n)
    b = Buf()
    s = np.linspace(0, 1, 9)
    W = r.uniform(38, 84, n)[:, None] * (np.sin(np.pi * np.clip(s * 0.90 + 0.05, 0, 1)) ** 0.35)[None]
    b.ribbons(arc_spines(P[:, 0], P[:, 1], a, r.uniform(240, 470, n), r.normal(0, 1.0, n)), W, r.random(n) * 1.0, tz=r.normal(0, 0.5, n),
              val=r.normal(0, 1, n), hue=r.normal(0, 1, n), ang=a, step=0.9)
    t = b.t
    sweep = blur(streaks(b.id, b.s * 0.7 + 0.15, t * 0.42, 2), 1.2) * 1.6
    ridge = np.exp(-((np.abs(t) - 0.95) / 0.04) ** 2) * smooth(-0.1, 0.5, streaks(b.id, b.s * 0.5, t * 0.05, 7) + 0.1)
    z = 0.8 * np.where(b.hit, b.z, 0.4) + 0.9 * sweep + 0.75 * ridge
    z = 0.45 * blur(z, 0.9) + 0.55 * blur(z, 4.0) + 2.6 * fbm(3, 3, seed="pl") + 0.14 * white("pg", 0.7)
    # No chips in here: the picture repeats every two metres, and on a tower the same chip sat there forty times over.
    # Places where the coat has come off are modelled (bricks() in the building script), hairlines stay short and faint.
    hair = jagged(r, 7, 90, 210, "phair", 0.9, upright=0.5, segs=9, turn=0.5) * smooth(-0.35, 0.2, fbm(5, 3, seed="phm"))
    z = z - 1.5 * hair
    pits = smooth(2.0, 2.8, white("ppit", 1.3))
    z = z - 1.3 * pits
    ao = occlusion(z, ((2.5, 0.7), (8, 0.8), (24, 0.4)), 0.75)
    cloud = fbm(3, 4, seed="pcl")
    v = 0.66 + 0.036 * b.at("val") + 0.10 * sweep + 0.09 * cloud + 0.08 * ridge
    lab = ramp(v, [(0.0, "#D3C7B3"), (0.35, "#E2D8C7"), (0.62, "#EDE6D8"), (0.85, "#F5F0E5"), (1.0, "#FAF7F0")])
    tone = np.clip(b.at("hue"), -1.2, 1.2)
    lab = shift(lab, da=0.0006 * tone, db=0.0014 * tone + 0.004 * cloud)
    lab = shift(lab, dl=-0.045 * hair - 0.045 * pits)
    lab = shift(lab, dl=-0.20 * (1 - ao), da=0.003 * (1 - ao), db=0.010 * (1 - ao))
    lab = T.down(lab, ss)
    a = T.down(b.at("ang"), ss)
    lab, rel = paint(lab, a, 90, 22, cover=1.8, seed=25, jl=0.008, jc=0.0022, amount=0.65, edge=0.05, streak=0.014, relief=True)
    z = z + 0.35 * T.up(rel, ss)
    n = normal(blur(z, 0.8), 0.85, limit=1.2)
    return save(GROUP, "plaster", lab, norm01(blur(z, 0.7), 0.1, 99.8), n, 0.30 + 0.05 * sweep, 0.35 + 0.65 * ao)


def stone_hewn(ss=2):
    canvas(1024, ss=ss)
    r = rng("hewn")
    # broad flats split off with the hammer, then rows of short parallel chisel strokes over about half of them
    flat, fid = chips("hewnflat", 210, 92, 0.21)
    m = 16
    pp = scatter(m, "patch", 12)
    d, i = cells(pp, 2, 24 * fbm(5, 3, seed="hp1"), 24 * fbm(5, 3, seed="hp2"))
    pa = 0.85 + r.normal(0, 0.30, m) + (r.random(m) < 0.25) * 1.5
    # strokes sit on a slanted lattice inside every patch: row after row, side by side
    gx, gy = np.meshgrid(np.arange(0, 1024, 14.6) + 7, np.arange(0, 1024, 14.6) + 7)
    q = np.stack([gx.ravel(), gy.ravel()], 1)
    ii = i[(q[:, 1] * ss).astype(int) % T.G.H, (q[:, 0] * ss).astype(int) % T.G.W, 0]
    c, s_ = np.cos(pa[ii]), np.sin(pa[ii])
    u, v = q[:, 0] * c + q[:, 1] * s_, -q[:, 0] * s_ + q[:, 1] * c
    row = 84.0
    uu = (np.floor(u / row) + 0.5) * row + r.normal(0, 13, len(u))
    vv = np.round(v / 14.6) * 14.6 + r.normal(0, 2.6, len(v))
    _, one_ = np.unique(np.floor(u / row) * 100003 + np.round(v / 14.6) + ii * 1e9, return_index=True)
    P = np.stack([uu * c - vv * s_, uu * s_ + vv * c], 1)[one_]
    a = pa[ii][one_] + r.normal(0, 0.085, len(one_))
    n = len(P)
    keep = samp(fbm(4, 3, seed="hkeep"), P[:, 0], P[:, 1]) + r.normal(0, 0.16, n) > -0.02
    P, a, n = P[keep], a[keep], int(keep.sum())
    # a chisel bites at one end and skims out at the other
    L = r.uniform(58, 118, n)
    s = np.linspace(0, 1, 9)
    prof = np.minimum(1, s * 9 + 0.45) * (1 - 0.72 * s ** 1.5)
    b = Buf()
    b.ribbons(arc_spines(P[:, 0] - np.cos(a) * L / 2, P[:, 1] - np.sin(a) * L / 2, a, L, r.normal(0, 0.10, n)), r.uniform(5.0, 8.6, n)[:, None] * prof[None],
              r.uniform(1.2, 3.4, n)[:, None] * (np.minimum(1, s * 7 + 0.5) * (1 - s) ** 0.8)[None] - 1.4, arch=1.5, val=r.normal(0, 1, n), ang=a)
    cut = np.where(b.hit, np.maximum(b.z, 0), 0)
    rough = slope(fbm(24, 4, 0.55, seed="hr"), 6, 5)
    pits = smooth(1.9, 2.7, white("hpit", 1.5))
    z = 1.15 * flat - 1.0 * blur(cut, 0.8) + 0.65 * rough - 1.6 * pits
    ao = occlusion(z, ((3, 0.8), (9, 0.8), (24, 0.4)), 0.62)
    cv = curvature(blur(z, 0.8), 3.0)
    v = 0.60 + 0.20 * (dice(fid, 2.0) - 0.5) + 0.030 * b.at("val") * b.hit - 0.012 * smooth(0, 3, cut) + 0.040 * rough + 0.13 * np.maximum(cv, 0) - 0.05 * np.maximum(-cv, 0)
    lab = ramp(v, [(0.0, "#A29C91"), (0.35, "#BDB7AB"), (0.6, "#CFCABF"), (0.85, "#E0DCD3"), (1.0, "#EEEBE4")])
    tone = fbm(3, 4, seed="ht")
    lab = shift(lab, dl=-0.07 * pits - 0.24 * (1 - ao), da=0.002 * tone, db=0.007 * tone + 0.006 * (1 - ao) + 0.008 * (dice(fid, 5.0) - 0.5))
    lab = T.down(lab, ss)
    a = T.down(np.where(b.hit, b.at("ang"), 0.4 + 2.2 * dice(fid, 3.0)).astype(F), ss)
    lab = kuwahara(lab, 2.2, keep=0.4)
    lab = paint(lab, a, 56, 12, cover=2.0, seed=26, jl=0.014, jc=0.0028, amount=0.55, edge=0.06, streak=0.022)
    n = normal(blur(z, 0.8), 0.90, limit=1.3)
    return save(GROUP, "stone_hewn", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.24 + 0.08 * np.maximum(cv, 0), 0.30 + 0.70 * ao)


def stone_smooth(ss=2):
    canvas(1024, ss=ss)
    r = rng("smooth")
    broad = slope_blur(fbm(3, 5, 0.52, seed="ss1"), fbm(5, 3, seed="ss2"), 34, 8, "avg")
    cloud = slope(fbm(7, 5, 0.55, seed="ss3"), 18, 7)
    vein = 1 - np.abs(warp(perlin(3, 3, seed="ssv"), 46 * fbm(4, 4, seed="sv1"), 46 * fbm(4, 4, seed="sv2")))
    vein = smooth(0.955, 1.0, vein) * smooth(-0.1, 0.5, fbm(3, 3, seed="svm"))
    pits = smooth(2.1, 3.0, white("spit", 1.2))
    sc = jagged(r, 46, 40, 170, "sscr", 0.75, upright=0.35, segs=2, turn=0.05)
    n0 = 700
    P = scatter(n0, "sfl", 2)
    fl = Buf()
    stones(fl, r, P, np.exp(r.uniform(np.log(1.6), np.log(6), n0)), r.random(n0), 0, tall=0.1, rough=2.4)
    z = 3.4 * broad + 1.1 * cloud - 1.5 * pits - 0.7 * sc + 0.25 * vein + 0.10 * white("ssg", 0.8)
    ao = occlusion(z, ((3, 0.7), (12, 0.6)), 0.7)
    v = 0.60 + 0.20 * broad + 0.13 * cloud + 0.15 * vein - 0.12 * pits + 0.05 * sc + 0.05 * (fl.at("val") * fl.hit)
    lab = ramp(v, [(0.0, "#ACA79D"), (0.35, "#C4BFB5"), (0.6, "#D5D1C8"), (0.85, "#E4E1DA"), (1.0, "#F0EEE9")])
    tone = fbm(4, 4, seed="sst")
    lab = shift(lab, da=0.0022 * tone, db=0.0060 * fbm(3, 4, seed="sst2"))
    lab = shift(lab, dl=-0.18 * (1 - ao))
    lab = T.down(lab, ss)
    a = 0.55 + 1.3 * fbm(3, 2, seed="ssa", W=1024, H=1024)
    lab = kuwahara(lab, 3.4, keep=0.3)
    lab, rel = paint(lab, a, 74, 19, cover=2.2, seed=27, jl=0.012, jc=0.0026, amount=0.66, edge=0.05, streak=0.016, relief=True)
    lab = paint(lab, a, 34, 8, cover=1.1, seed=28, jl=0.010, jc=0.0024, amount=0.45, edge=0.045, streak=0.016)
    n = normal(blur(z + 0.3 * T.up(rel, ss), 0.8), 0.80, limit=1.0)
    return save(GROUP, "stone_smooth", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.44 + 0.08 * cloud - 0.15 * pits, 0.40 + 0.60 * ao)


def clay_tile(ss=2):
    canvas(1024, ss=ss)
    r = rng("clay")
    # wiped lengthwise with a wet hand, then fired: soft lines along U, flashing, pinholes, sandy grit
    wipe = blur(white("cw"), 90, 1.6)
    wipe = wipe / wipe.std()
    wipe2 = blur(white("cw2"), 34, 0.8)
    wipe2 = wipe2 / wipe2.std()
    y = Y() + 9 * fbm(3, 3, seed="cwy")
    x = np.broadcast_to(X(), y.shape)
    wipe, wipe2 = samp(wipe, x, y), samp(wipe2, x, y)
    fire = slope_blur(fbm(3, 5, 0.5, seed="fire"), fbm(4, 3, seed="fire2"), 40, 7, "avg")
    lump = slope(fbm(8, 4, 0.5, seed="clump"), 16, 6)
    pits = smooth(1.8, 2.6, white("cpit", 1.1))
    b = Buf()
    n = 1500
    P = scatter(n, "cgrog", 2)
    stones(b, r, P, np.exp(r.uniform(np.log(1.1), np.log(4.2), n)), 0.1, 0, tall=0.16, rough=2.6)
    # a few places where a flake came off
    e = flakes(r, scatter(7, "cflake", 10), np.array([19.0, 11, 7, 14, 5, 9, 6]), "cfw", 4.0)
    flake = smooth(-1, 1.5, e)
    wm = smooth(-0.7, 0.6, fbm(3, 4, seed="wipem"))
    wipe, wipe2 = wipe * (0.25 + 0.75 * wm), wipe2 * (0.3 + 0.7 * wm)
    z = 0.36 * wipe + 0.17 * wipe2 + 2.4 * lump + 2.4 * fire - 1.4 * pits + 0.10 * white("csg", 0.7)
    z = np.maximum(z, np.where(b.hit, z + b.z, -99)) - flake * (3.0 + 0.8 * fbm(30, 3, seed="cfr"))
    ao = occlusion(z, ((2.5, 0.8), (8, 0.7), (22, 0.4)), 0.75)
    v = 0.58 + 0.034 * wipe + 0.022 * wipe2 + 0.20 * fire + 0.08 * lump - 0.14 * pits
    lab = ramp(v, [(0.0, "#A79983"), (0.3, "#C2B49D"), (0.55, "#D7CBB6"), (0.8, "#E7DECD"), (1.0, "#F3ECDF")])
    lab = shift(lab, da=0.006 * fire, db=0.007 * fbm(4, 4, seed="ch"))
    grog = np.stack([hx(c) for c in ("#F2EADF", "#B29C86", "#E4D5C1", "#A08E7C")])[(b.at("die") * 3.999).astype(int)]
    lab = lerp(lab, grog, 0.75 * b.hit)
    lab = lerp(lab, hx("#C9A68A"), 0.45 * flake)
    bloom = smooth(0.35, 0.95, fbm(5, 5, 0.6, seed="bloom"))
    lab = shift(lab, dl=0.030 * bloom, chroma=1.0) * 1.0
    lab = shift(lab, dl=-0.20 * (1 - ao), da=0.006 * (1 - ao))
    lab = T.down(lab, ss)
    a = 0.12 * fbm(4, 2, seed="cla", W=1024, H=1024)
    lab, rel = paint(lab, a, 96, 13, cover=2.2, seed=31, jl=0.014, jc=0.0042, amount=0.62, edge=0.055, streak=0.020, relief=True)
    lab = paint(lab, a, 40, 6, cover=1.0, seed=32, jl=0.012, jc=0.004, amount=0.45, edge=0.05, streak=0.018)
    n = normal(blur(z + 0.35 * T.up(rel, ss), 0.8), 0.80, limit=1.2)
    return save(GROUP, "clay_tile", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.28 + 0.05 * wipe - 0.10 * pits, 0.35 + 0.65 * ao)


def thatch(ss=2):
    canvas(1024, ss=ss)
    r = rng("thatch")
    # straw laid in bundles along V. A straw is tucked under at its top (low z) and lifts towards its cut end, so
    # every course covers the one below it, also across the border of the tile
    courses = 4
    b = Buf()
    s = np.linspace(0, 1, 9)
    for layer, (n, w0) in enumerate(((3600, 3.6), (3900, 3.3))):
        k = r.integers(0, 70, n)
        x = (k + 0.5) / 70 * 1024 + r.normal(0, 9, n)
        c = r.integers(0, courses, n)
        edge = 26 * samp(perlin(5, courses, seed="tedge"), x, (c + 0.5) / courses * 1024) + r.normal(0, 8, 70 * courses)[k + 70 * c]
        tip = (c + 1) / courses * 1024 + edge + r.normal(0, 13, n) - layer * r.uniform(0, 120, n)
        L = r.uniform(290, 400, n)
        lean = r.normal(0, 0.07, 70 * courses)[k + 70 * c] + r.normal(0, 0.035, n)
        a = np.pi / 2 + lean
        foot = np.stack([x - np.cos(a) * L, tip - np.sin(a) * L], 1)
        z = (r.random(n) * 7 + layer * 2.0)[:, None] + 27 * s[None] ** 1.15 + 3.0 * r.normal(0, 1, 70 * courses)[k + 70 * c][:, None] * s[None]
        W = w0 * np.exp(r.normal(0, 0.22, n))[:, None] * (1 - 0.22 * s)[None]
        b.ribbons(arc_spines(foot[:, 0], foot[:, 1], a, L, r.normal(0, 0.07, n)), W, z, arch=2.4, val=r.normal(0, 1, n), hue=r.normal(0, 1, n),
                  bun=r.random(70 * courses)[k + 70 * c], L=L)
    # a few stray stalks across the lay
    n = 90
    P = scatter(n, "stray", 3)
    a = np.pi / 2 + r.normal(0, 0.5, n)
    b.ribbons(arc_spines(P[:, 0], P[:, 1], a, r.uniform(60, 170, n), r.normal(0, 0.25, n)), 2.4 * (1 - 0.35 * s), 34 + r.random(n) * 6, arch=1.8, val=0.8, hue=0, bun=0.7, L=110)
    z = np.where(b.hit, b.z, 0)
    ao = occlusion(z, ((2.5, 0.7), (8, 0.9), (24, 0.8)), 0.50)
    sx, t = b.s, b.t
    cutend = smooth(1 - 5.0 / np.maximum(b.at("L", 100.0), 1), 1.0, sx)
    v = 0.40 + 0.30 * sx ** 1.4 + 0.060 * b.at("val") + 0.13 * (b.at("bun") - 0.5) + 0.12 * (1 - t * t) + 0.16 * streaks(b.id, sx, t, 3)
    node = np.exp(-((np.mod(sx * 2.6 + b.at("bun") * 3 + b.at("hue") * 0.3, 1) - 0.5) / 0.012) ** 2)
    lab = ramp(v - 0.10 * node, [(0.0, "#8E7852"), (0.25, "#B39C70"), (0.5, "#D0BC8F"), (0.75, "#E4D5AE"), (1.0, "#F4EACC")])
    lab = shift(lab, da=0.0035 * b.at("hue"), db=0.006 * b.at("hue"))
    grey = smooth(0.55, 1.0, b.at("bun")) * 0.5
    lab = lerp(lab, shift(lab, dl=-0.01, chroma=0.55), grey)
    lab = lerp(lab, hx("#EADDB8"), 0.55 * cutend * (np.abs(t) < 0.75))
    lab[..., 0] -= 0.12 * cutend * (np.abs(t) < 0.45)
    lab = shift(lab, dl=-0.27 * (1 - ao), da=0.004 * (1 - ao), db=-0.010 * (1 - ao))
    lab = T.down(lab, ss)
    lab = paint(lab, np.pi / 2, 90, 7, cover=1.6, seed=33, jl=0.013, jc=0.004, amount=0.42, edge=0.06, streak=0.020)
    n = normal(blur(z, 0.7), 0.50, limit=1.2)
    return save(GROUP, "thatch", lab, norm01(blur(z, 0.6), 0.3, 99.8), n, 0.24 + 0.10 * (1 - t * t), 0.22 + 0.78 * ao)


# ------------------------------------------------------------------ cloth, metal, rope, paper
def cloth_weave(ss=3):
    canvas(1024, ss=ss)
    r = rng("cloth")
    N, p = 60, 1024 / 60
    # soft folds first: they bend the threads a little and carry the big light and shade
    sx_, sy_ = 70 * perlin(2, 2, seed="fo3") + 24 * perlin(4, 5, seed="fo5"), 40 * perlin(2, 2, seed="fo4")
    ph = (X() * 4 + Y() * 1) / 1024 * TAU
    soft = np.broadcast_to(np.sin(ph) + 0.55 * np.sin(2 * ph + 1.3 - (Y() * 1) / 1024 * TAU) + 0.35 * np.sin(3 * ph + 4.0 + (Y() * 2) / 1024 * TAU), (T.G.H, T.G.W)).astype(F)
    fold = blur(warp(soft, sx_, sy_) * (0.45 + 0.55 * smooth(-0.5, 0.5, perlin(2, 3, seed="fo6"))), 8)
    wx, wy = 5.0 * fbm(3, 3, seed="cx") + 1.5 * fbm(16, 2, seed="cx2"), 5.0 * fbm(3, 3, seed="cy") + 1.5 * fbm(16, 2, seed="cy2")
    x, y = X() + wx, Y() + wy
    def yarns(u, v, turn):
        """Threads that run along u, side by side in v. Returns height, thread number and position across."""
        j = np.floor(v / p)
        t = (v / p - j) * 2 - 1
        jj = np.mod(j, N).astype(int)
        fat = 0.84 + 0.045 * r.normal(0, 1, N)[jj] + 0.10 * samp(slub, np.mod(u + r.random(N)[jj] * 1024, 1024), (jj + 0.5) * p)
        q = t / np.clip(fat, 0.60, 1.05)
        up_ = np.tanh(2.0 * np.cos(np.pi * (u / p + 0.5) + np.pi * (j + turn))) / 0.964   # flat over one thread, then under the next
        body = np.sqrt(np.maximum(1 - q * q, 0))
        return np.where(np.abs(q) < 1, 2.2 * up_ + 3.6 * body - 1.4, -9), jj, q, fat
    slub = blur(white("slub"), 30, 5)
    slub = (slub / slub.std()).astype(F)
    slub = np.maximum(slub - 0.9, 0) * 1.1 + 0.25 * slub
    h1, j1, q1, f1 = yarns(x, y, 0)
    h2, j2, q2, f2 = yarns(y, x, 1)
    top = h1 > h2
    z0 = np.maximum(np.maximum(h1, h2), -3.4)
    hole = np.maximum(h1, h2) < -5
    u, q, j, fat = np.where(top, x, y), np.where(top, q1, q2), np.where(top, j1, j2 + N), np.where(top, f1, f2)
    # twist of the thread: fine slanted fibres
    tw = np.sin((u * 0.62 + q * 3.4) + 5 * dice(j + 2.2, 1.0) * TAU)
    z = z0 + 0.42 * tw * np.sqrt(np.maximum(1 - q * q, 0)) + 0.25 * white("cfz", 0.7)
    ao = occlusion(z, ((2.2, 0.8), (6, 0.8)), 0.50) * (0.90 + 0.10 * smooth(0.1, 0.7, norm01(fold)))
    fibre = blur(white("cl1"), 24, 0.55), blur(white("cl2"), 0.55, 24)
    fibre = np.where(top, samp(fibre[0] / fibre[0].std(), np.mod(x, 1024), np.mod(y, 1024)), samp(fibre[1] / fibre[1].std(), np.mod(x, 1024), np.mod(y, 1024)))
    tone = r.normal(0, 1, 2 * N)[j.astype(int)]
    v = 0.62 + 0.055 * tone + 0.030 * tw + 0.050 * fibre + 0.07 * np.sqrt(np.maximum(1 - q * q, 0)) + 0.20 * (fat - 0.86) + 0.05 * (norm01(fold) - 0.5) + 0.030 * top + 0.05 * fbm(4, 4, seed="ctone")
    lab = ramp(v, [(0.0, "#B3AA9B"), (0.35, "#D0C8BA"), (0.6, "#E2DBCF"), (0.85, "#F0EBE1"), (1.0, "#FAF7F0")])
    lab = shift(lab, da=0.0014 * tone, db=0.0035 * tone)
    lab = shift(lab, dl=-0.24 * (1 - ao) - 0.10 * hole, da=0.003 * (1 - ao), db=0.004 * (1 - ao))
    # loose hairs
    n = 260
    P = scatter(n, "chair", 2)
    s = np.linspace(0, 1, 9)
    b = Buf()
    b.ribbons(arc_spines(P[:, 0], P[:, 1], r.random(n) * TAU, r.uniform(18, 60, n), r.normal(0, 1.6, n)), 0.55, 0.0, arch=1.0)
    hair = down(np.where(b.hit, 1 - b.t ** 2, 0).astype(F))
    lab = T.down(lab, ss)
    lab[..., 0] += 0.030 * hair
    lab = paint(lab, 0.7 + 0.8 * fbm(3, 2, seed="cba", W=1024, H=1024), 80, 26, cover=1.6, seed=34, jl=0.010, jc=0.0025, amount=0.32, edge=0.10, streak=0.012, src_blur=0.9)
    big = 5.5 * fold
    n = normal(blur(z, 0.6) * 0.55 + big, 0.80, limit=1.2)
    return save(GROUP, "cloth_weave", lab, 0.55 * norm01(blur(z, 0.6)) + 0.45 * norm01(fold), n, 0.14 + 0.05 * np.sqrt(np.maximum(1 - q * q, 0)), 0.35 + 0.65 * ao)


def metal_hammered(ss=2):
    canvas(1024, ss=ss)
    r = rng("metal")
    # every hammer blow leaves a shallow oval bowl with its own direction; where bowls meet the metal keeps a soft ridge
    n = 430
    P = scatter(n, "blows", 3)
    K = 6
    d, i = cells(P, K, 3 * fbm(9, 3, seed="mw1"), 3 * fbm(9, 3, seed="mw2"))
    a, asp = r.random(n) * TAU, np.exp(r.normal(0, 0.12, n))
    D, lv = 3.3 * np.exp(r.normal(0, 0.12, n)), r.normal(0, 0.42, n)
    xx, yy = np.broadcast_to(X(), d.shape[:2]), np.broadcast_to(Y(), d.shape[:2])
    acc, best, who = np.zeros(d.shape[:2], F), np.full(d.shape[:2], 1e9, F), np.zeros(d.shape[:2], np.int32)
    for q in range(K):
        j = i[..., q]
        dx, dy = wrapd(xx - P[j, 0], 1024), wrapd(yy - P[j, 1], 1024)
        u, w_ = dx * np.cos(a[j]) + dy * np.sin(a[j]), -dx * np.sin(a[j]) + dy * np.cos(a[j])
        h = (D[j] * ((u * asp[j]) ** 2 + (w_ / asp[j]) ** 2) / 34.0 ** 2 + lv[j]).astype(F)
        acc += np.exp(-h * 2.2)
        m = h < best
        best, who = np.where(m, h, best), np.where(m, j, who)
    z = -np.log(acc) / 2.2
    z = 0.6 * blur(z, 1.5) + 0.4 * blur(z, 5.0)
    z = z * 1.15 + 1.6 * fbm(4, 3, seed="mz") + 0.08 * fbm(60, 2, seed="mz2")
    sc = jagged(r, 130, 50, 260, "mscr", 0.6, upright=0.5, segs=2, turn=0.04)
    dents = smooth(2.3, 3.0, white("mdent", 2.0))
    z = z - 0.55 * sc - 1.2 * dents
    ao = occlusion(z, ((4, 0.7), (14, 1.0)), 0.55)
    cv = curvature(blur(z, 1.2), 5.0)
    pat = smooth(-0.1, 0.9, fbm(4, 5, 0.55, seed="patina") - 0.8 * cv)
    tone = dice(who + 7.7, 2.0) - 0.5
    v = 0.60 + 0.045 * np.maximum(cv, 0) - 0.03 * np.maximum(-cv, 0) + 0.11 * tone + 0.08 * fbm(3, 4, seed="mv") + 0.07 * sc
    lab = ramp(v, [(0.0, "#9A9C9E"), (0.35, "#BABBBB"), (0.6, "#CFCFCD"), (0.85, "#E3E2DE"), (1.0, "#F4F2ED")])
    lab = shift(lab, dl=-0.055 * pat, da=0.0025 * pat, db=0.011 * pat + 0.004 * tone)
    lab = shift(lab, dl=-0.20 * (1 - ao))
    lab = T.down(lab, ss)
    gx, gy = grad(blur(z, 3))
    a = T.down((np.arctan2(gy, gx) + np.pi / 2).astype(F), ss)
    lab = paint(lab, a, 34, 9, cover=2.2, seed=35, jl=0.012, jc=0.0025, amount=0.60, edge=0.055, streak=0.020)
    n = normal(blur(z, 1.0), 0.95, limit=1.2)
    sm = 0.66 + 0.12 * np.maximum(cv, 0) - 0.16 * pat - 0.05 * sc + 0.04 * tone
    return save(GROUP, "metal_hammered", lab, norm01(blur(z, 0.8), 0.2, 99.8), n, sm, 0.45 + 0.55 * ao)


def rope_twist(ss=2):
    canvas(1024, ss=ss)
    r = rng("rope")
    # strands slant across the length (U); whole numbers of strands along both sides keep the tile closed
    A, B = 9, 13
    wob = 0.05 * fbm(5, 3, seed="rwob")
    ph = (X() * A + Y() * B) / 1024 + wob
    ph = np.broadcast_to(ph, (T.G.H, T.G.W))
    k = np.floor(ph)
    t = (ph - k) * 2 - 1                                             # across one strand, -1..1
    L = np.hypot(A, B)
    body = np.sqrt(np.maximum(1 - (np.abs(t) * 0.985) ** 2.2, 0))
    # the yarns inside a strand lie almost along the rope and bend round the strand at its edges
    nx, ny = A / L, B / L
    x_, y_ = np.broadcast_to(X(), t.shape), np.broadcast_to(Y(), t.shape)
    yp = (y_ * 54 - x_ * 7) / 1024 + 0.55 * t ** 3 + 0.10 * fbm(6, 3, seed="ryw")
    yt = (yp - np.floor(yp)) * 2 - 1
    yarn = np.sqrt(np.maximum(1 - (np.abs(yt) * 0.97) ** 2, 0))
    fibre = blur(white("rfib"), 17, 0.6, ang=np.arctan2(7, 54))
    fibre = fibre / fibre.std()
    fib = 0.6 * samp(fibre, x_, np.mod(y_ + t ** 3 * 9, 1024)) + 0.5 * np.sin(yp * TAU * 3 + 2.0 * fbm(12, 3, seed="rfib"))
    z = 24 * body + 4.6 * yarn * (0.35 + 0.65 * body) + 0.55 * fib
    # one tone per strand and per yarn: look a soft noise up on their centre lines
    hs, hy = t * 512 / L, yt * 512 / 54.0
    stone_ = samp(fbm(5, 3, seed="rs1"), np.mod(x_ - hs * nx, 1024), np.mod(y_ - hs * ny, 1024))
    ytone = samp(white("rs2", sx=60, sy=2.2), x_, np.mod(y_ - hy, 1024))
    # hairs that worked loose
    n = 520
    P = scatter(n, "rhair", 2)
    s = np.linspace(0, 1, 9)
    b = Buf()
    b.ribbons(arc_spines(P[:, 0], P[:, 1], r.normal(0.1, 0.35, n) + (r.random(n) < 0.5) * np.pi, r.uniform(20, 64, n), r.normal(0, 0.8, n)), 0.8 * (1 - 0.5 * s), 0.0, arch=1.0, val=r.normal(0, 1, n))
    hair = np.where(b.hit, 1 - b.t ** 2, 0).astype(F)
    ao = occlusion(z, ((3, 0.6), (9, 0.9), (24, 1.0)), 0.42)
    v = 0.40 + 0.20 * body + 0.17 * yarn + 0.040 * fib + 0.045 * ytone + 0.13 * stone_ + 0.05 * fbm(4, 4, seed="rv")
    lab = ramp(v, [(0.0, "#8F7F62"), (0.3, "#B5A483"), (0.55, "#CFC0A0"), (0.8, "#E3D8BD"), (1.0, "#F3ECD8")])
    lab = shift(lab, da=0.0012 * np.abs(ytone), db=0.006 * stone_ + 0.002 * ytone)
    lab = shift(lab, dl=-0.27 * (1 - ao), da=0.004 * (1 - ao))
    lab = lerp(lab, hx("#EFE5CB"), 0.45 * hair)
    z = z + 1.6 * hair
    lab = T.down(lab, ss)
    lab = paint(lab, np.arctan2(7, 54), 40, 6, cover=1.8, seed=36, jl=0.014, jc=0.0035, amount=0.45, edge=0.06, streak=0.022)
    n = normal(blur(z, 0.8), 0.55, limit=1.4)
    return save(GROUP, "rope_twist", lab, norm01(blur(z, 0.7), 0.2, 99.8), n, 0.18 + 0.05 * yarn, 0.25 + 0.75 * ao)


def paper_fibre(ss=2):
    canvas(1024, ss=ss)
    r = rng("paper")
    # hand-made sheet: pulp clouds, long silky fibres above and below, a few petals of bark, faint creases
    def threads(n, lo, hi, w, seed):
        P = scatter(n, seed, 2)
        Q = arc_spines(P[:, 0], P[:, 1], r.random(n) * TAU, r.uniform(lo, hi, n), r.normal(0, 1.5, n), 13)
        Q = Q + np.cumsum(r.normal(0, 1.1, Q.shape), 1)
        b = Buf()
        s = np.linspace(0, 1, 13)
        b.ribbons(Q, w * np.exp(r.normal(0, 0.35, n))[:, None] * (0.45 + 0.55 * np.sin(np.pi * s))[None], r.random(n), arch=0.8, val=r.normal(0, 1, n), hue=r.random(n))
        return b, np.where(b.hit, 1 - b.t ** 2, 0).astype(F)
    b1, f1 = threads(420, 90, 330, 1.7, "pf1")
    b2, f2 = threads(1500, 30, 120, 1.0, "pf2")
    b3, f3 = threads(300, 60, 240, 2.4, "pf3")
    pulp = 0.6 * fbm(16, 5, 0.6, seed="pulp") + 0.4 * fbm(5, 3, seed="pulp2")
    crease, cid = chips("crease", 60, 120, 0.045)
    fl = Buf()
    n = 90
    P = scatter(n, "pfl", 4)
    stones(fl, r, P, np.exp(r.uniform(np.log(1.6), np.log(5.5), n)), 0, 0, tall=0.05, rough=3.5)
    z = 1.2 * pulp + 1.0 * f1 + 0.6 * f2 - 0.7 * f3 + 1.0 * blur(crease, 2.0) + 0.12 * white("pw", 0.7)
    ao = occlusion(z, ((2.5, 0.7), (9, 0.6)), 0.55)
    v = 0.62 + 0.11 * pulp + 0.16 * f1 * (0.7 + 0.3 * b1.at("val")) + 0.09 * f2 - 0.10 * f3 + 0.05 * (dice(cid, 1.0) - 0.5)
    lab = ramp(v, [(0.0, "#DACFB9"), (0.35, "#E9E0CD"), (0.6, "#F3ECDD"), (0.85, "#FAF6EC"), (1.0, "#FEFCF7")])
    lab = shift(lab, db=0.005 * fbm(3, 3, seed="ph"))
    gold = f1 * (b1.at("hue") > 0.86)
    lab = lerp(lab, hx("#C8A873"), 0.45 * gold)
    lab = lerp(lab, np.stack([hx(c) for c in ("#B99A72", "#A9B08A", "#C98F78")])[(fl.at("die") * 2.999).astype(int)], 0.60 * fl.hit)
    lab = shift(lab, dl=-0.14 * (1 - ao), db=0.006 * (1 - ao))
    lab = T.down(lab, ss)
    lab = paint(lab, 1.2 + 1.8 * fbm(3, 2, seed="pba", W=1024, H=1024), 70, 24, cover=1.6, seed=37, jl=0.007, jc=0.002, amount=0.40, edge=0.045, streak=0.010)
    n = normal(blur(z, 0.7), 0.75, limit=1.0)
    return save(GROUP, "paper_fibre", lab, norm01(blur(z, 0.6), 0.2, 99.8), n, 0.18 + 0.06 * f1, 0.55 + 0.45 * ao)


BUILD = {f.__name__: f for f in (wood_grain, wood_weathered, plaster, stone_hewn, stone_smooth, clay_tile, thatch, cloth_weave,
                                 metal_hammered, rope_twist, paper_fibre)}
